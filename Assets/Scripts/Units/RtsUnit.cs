using System.Linq;
using CSE377.RTS.Buildings;
using CSE377.RTS.Core;
using CSE377.RTS.Resources;
using UnityEngine;

namespace CSE377.RTS.Units
{
    public enum UnitActionState
    {
        Idle,
        Moving,
        Gathering,
        ReturningResource,
        AttackingUnit,
        AttackingBuilding
    }

    public class RtsUnit : MonoBehaviour
    {
        public int unitId;
        public int ownerPlayerId;
        public UnitType unitType;
        public UnitActionState currentState = UnitActionState.Idle;

        public float currentHp;
        public float maxHp;
        public float baseAttackDamage;
        public float baseArmor;
        public float baseAttackRange;
        public float attackCooldown;
        public float moveSpeed;
        public float visionRadius;

        public bool isSelected;
        public bool isVisibleToLocalPlayer = true;

        // Movement & Targets
        private Vector3 _moveTarget;
        private ResourceNode _targetResource;
        private RtsUnit _targetEnemyUnit;
        private RtsBuilding _targetEnemyBuilding;

        // Worker gathering state
        private ResourceType _carriedResourceType;
        private int _carriedResourceAmount;
        private float _gatherTimer;
        private const float GatherInterval = 1.6f;
        private const int MaxCarryCapacity = 10;

        // Combat state
        private float _attackTimer;
        private float _autoTargetCheckTimer;
        private Renderer[] _renderers;
        private GameObject _selectionRing;
        private Transform _visualModelRoot;
        private Vector3 _lastFramePos;
        private float _clientVisualArrowTimer;

        // Client-side network interpolation state
        private Vector3 _netTargetPos;
        private float _netTargetRotY;
        private bool _hasNetTarget;

        public bool IsDead => currentHp <= 0f;
        public int CarriedAmount => _carriedResourceAmount;
        public ResourceType CarriedType => _carriedResourceType;

        public void ApplyNetworkState(float x, float z, float rotY, float hp, float max, int carriedAmt, ResourceType carriedType)
        {
            _netTargetPos = new Vector3(x, 0f, z);
            _netTargetRotY = rotY;
            _hasNetTarget = true;
            currentHp = hp;
            maxHp = max;
            _carriedResourceAmount = carriedAmt;
            _carriedResourceType = carriedType;
        }

        public void Initialize(int id, int playerId, UnitType type, Color teamColor)
        {
            unitId = id;
            ownerPlayerId = playerId;
            unitType = type;

            UnitStatsDef def = RtsCatalog.GetUnit(type);
            maxHp = def.maxHp;
            currentHp = maxHp;
            baseAttackDamage = def.attackDamage;
            baseArmor = def.armor;
            baseAttackRange = def.attackRange;
            attackCooldown = def.attackCooldown;
            moveSpeed = def.moveSpeed;
            visionRadius = def.visionRadius;

            _moveTarget = transform.position;
            _lastFramePos = transform.position;
            _visualModelRoot = transform.Find("VisualModelRoot");

            CreateSelectionRing();
            _renderers = GetComponentsInChildren<Renderer>(true);
            SetSelected(false);
        }

        private void CreateSelectionRing()
        {
            Transform existing = transform.Find("SelectionRing");
            if (existing != null)
            {
                _selectionRing = existing.gameObject;
                return;
            }

            _selectionRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _selectionRing.name = "SelectionRing";
            _selectionRing.transform.SetParent(transform, false);
            _selectionRing.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            _selectionRing.transform.localScale = new Vector3(1.3f, 0.02f, 1.3f);
            Collider col = _selectionRing.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = _selectionRing.GetComponent<Renderer>();
            RtsCatalog.ApplyColor(r, new Color(0.15f, 1f, 0.3f, 1f));
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            if (_selectionRing != null)
            {
                _selectionRing.SetActive(selected && isVisibleToLocalPlayer);
            }
        }

        public void SetVisibleToLocalPlayer(bool visible)
        {
            if (isVisibleToLocalPlayer == visible) return;
            isVisibleToLocalPlayer = visible;

            if (_renderers == null) _renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                if (_selectionRing != null && r.gameObject == _selectionRing)
                {
                    r.gameObject.SetActive(visible && isSelected);
                }
                else
                {
                    r.enabled = visible;
                }
            }
        }

        public void CommandMove(Vector3 targetPos)
        {
            targetPos.y = 0f;
            _moveTarget = targetPos;
            _targetResource = null;
            _targetEnemyUnit = null;
            _targetEnemyBuilding = null;
            currentState = UnitActionState.Moving;
        }

        public void CommandGather(ResourceNode node)
        {
            if (unitType != UnitType.Worker || node == null || node.IsDepleted)
            {
                if (node != null) CommandMove(node.transform.position);
                return;
            }

            _targetResource = node;
            _targetEnemyUnit = null;
            _targetEnemyBuilding = null;
            currentState = UnitActionState.Gathering;
        }

        public void CommandAttackUnit(RtsUnit enemyUnit)
        {
            if (enemyUnit == null || enemyUnit.ownerPlayerId == ownerPlayerId) return;
            _targetEnemyUnit = enemyUnit;
            _targetEnemyBuilding = null;
            _targetResource = null;
            currentState = UnitActionState.AttackingUnit;
        }

        public void CommandAttackBuilding(RtsBuilding enemyBuilding)
        {
            if (enemyBuilding == null || enemyBuilding.ownerPlayerId == ownerPlayerId) return;
            _targetEnemyBuilding = enemyBuilding;
            _targetEnemyUnit = null;
            _targetResource = null;
            currentState = UnitActionState.AttackingBuilding;
        }

        public float GetEffectiveAttackRange()
        {
            float range = baseAttackRange;
            if (unitType == UnitType.Archer && RtsGameManager.Instance != null)
            {
                PlayerFactionState state = RtsGameManager.Instance.GetPlayerState(ownerPlayerId);
                if (state != null && state.HasTech(TechType.Fletching))
                {
                    range += 1.5f;
                }
            }
            return range;
        }

        public float GetEffectiveArmor()
        {
            float armor = baseArmor;
            if (unitType != UnitType.Worker && RtsGameManager.Instance != null)
            {
                PlayerFactionState state = RtsGameManager.Instance.GetPlayerState(ownerPlayerId);
                if (state != null && state.HasTech(TechType.ScaleArmor))
                {
                    armor += 2f;
                }
            }
            return armor;
        }

        public float CalculateAttackDamageAgainst(UnitType? defenderUnitType)
        {
            float dmg = baseAttackDamage;

            if (RtsGameManager.Instance != null)
            {
                PlayerFactionState state = RtsGameManager.Instance.GetPlayerState(ownerPlayerId);
                if (state != null)
                {
                    if (unitType == UnitType.Archer && state.HasTech(TechType.Fletching))
                    {
                        dmg += 2f;
                    }
                    else if (unitType != UnitType.Archer && unitType != UnitType.Worker && state.HasTech(TechType.IronWeapons))
                    {
                        dmg += 3f;
                    }
                }
            }

            if (defenderUnitType.HasValue)
            {
                UnitStatsDef def = RtsCatalog.GetUnit(unitType);
                if (def.bonusAgainst != null && def.bonusAgainst.Contains(defenderUnitType.Value))
                {
                    dmg += def.bonusDamage;
                }
            }

            return dmg;
        }

        private void Update()
        {
            if (IsDead) return;

            if (RtsGameManager.Instance != null && !RtsGameManager.Instance.IsAuthoritativeHost)
            {
                if (_hasNetTarget)
                {
                    transform.position = Vector3.Lerp(transform.position, _netTargetPos, Time.deltaTime * 15f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _netTargetRotY, 0f), Time.deltaTime * 15f);
                }
                UpdateClientArcherVisualFX();
                UpdateVisualAnimation();
                return;
            }

            if (_attackTimer > 0f)
            {
                _attackTimer -= Time.deltaTime;
            }

            switch (currentState)
            {
                case UnitActionState.Idle:
                    UpdateAutoAcquireEnemy();
                    ApplySoftSeparation();
                    break;

                case UnitActionState.Moving:
                    if (MoveTowardsPoint(_moveTarget, 0.35f))
                    {
                        currentState = UnitActionState.Idle;
                    }
                    break;

                case UnitActionState.Gathering:
                    UpdateGathering();
                    break;

                case UnitActionState.ReturningResource:
                    UpdateReturningResource();
                    break;

                case UnitActionState.AttackingUnit:
                    UpdateAttackingUnit();
                    break;

                case UnitActionState.AttackingBuilding:
                    UpdateAttackingBuilding();
                    break;
            }

            UpdateVisualAnimation();
        }

        private void UpdateVisualAnimation()
        {
            if (_visualModelRoot == null) return;

            float speedMoved = (transform.position - _lastFramePos).magnitude / Mathf.Max(0.0001f, Time.deltaTime);
            _lastFramePos = transform.position;

            bool isWalking = speedMoved > 0.25f;
            float phase = (Time.time * 11f) + (unitId * 1.3f);

            if (isWalking)
            {
                float bobY = Mathf.Abs(Mathf.Sin(phase)) * 0.11f;
                float swayZ = Mathf.Sin(phase) * 4.5f;
                _visualModelRoot.localPosition = new Vector3(0f, bobY, 0f);
                _visualModelRoot.localRotation = Quaternion.Euler(4f, 0f, swayZ);
            }
            else if (currentState == UnitActionState.AttackingUnit || currentState == UnitActionState.AttackingBuilding || currentState == UnitActionState.Gathering)
            {
                float swing = Mathf.Sin(Time.time * 9f + unitId) * 10f;
                _visualModelRoot.localPosition = Vector3.zero;
                _visualModelRoot.localRotation = Quaternion.Euler(Mathf.Max(0f, swing), 0f, 0f);
            }
            else
            {
                _visualModelRoot.localPosition = Vector3.Lerp(_visualModelRoot.localPosition, Vector3.zero, Time.deltaTime * 10f);
                _visualModelRoot.localRotation = Quaternion.Slerp(_visualModelRoot.localRotation, Quaternion.identity, Time.deltaTime * 10f);
            }
        }

        private void UpdateAutoAcquireEnemy()
        {
            _autoTargetCheckTimer -= Time.deltaTime;
            if (_autoTargetCheckTimer > 0f || RtsGameManager.Instance == null) return;
            _autoTargetCheckTimer = 0.35f;

            // Workers do not auto-chase unless commanded
            if (unitType == UnitType.Worker) return;

            float aggroRadius = Mathf.Max(8.5f, GetEffectiveAttackRange() + 2.5f);
            RtsUnit nearestEnemy = RtsGameManager.Instance.FindNearestEnemyUnit(ownerPlayerId, transform.position, aggroRadius);
            if (nearestEnemy != null)
            {
                CommandAttackUnit(nearestEnemy);
                return;
            }

            RtsBuilding nearestBuilding = RtsGameManager.Instance.FindNearestEnemyBuilding(ownerPlayerId, transform.position, aggroRadius);
            if (nearestBuilding != null)
            {
                CommandAttackBuilding(nearestBuilding);
            }
        }

        private void UpdateGathering()
        {
            if (_targetResource == null || _targetResource.IsDepleted)
            {
                if (_carriedResourceAmount > 0)
                {
                    currentState = UnitActionState.ReturningResource;
                }
                else
                {
                    currentState = UnitActionState.Idle;
                }
                return;
            }

            if (!MoveTowardsPoint(_targetResource.transform.position, 2.0f))
            {
                return;
            }

            _gatherTimer += Time.deltaTime;
            if (_gatherTimer >= GatherInterval)
            {
                _gatherTimer = 0f;
                int spaceLeft = MaxCarryCapacity - _carriedResourceAmount;
                int harvested = _targetResource.Harvest(Mathf.Min(spaceLeft, _targetResource.harvestPerCycle));
                _carriedResourceType = _targetResource.resourceType;
                _carriedResourceAmount += harvested;

                if (_carriedResourceAmount >= MaxCarryCapacity || _targetResource.IsDepleted)
                {
                    currentState = UnitActionState.ReturningResource;
                }
            }
        }

        private void UpdateReturningResource()
        {
            if (RtsGameManager.Instance == null)
            {
                currentState = UnitActionState.Idle;
                return;
            }

            RtsBuilding townCenter = RtsGameManager.Instance.FindNearestOwnedBuilding(ownerPlayerId, BuildingType.TownCenter, transform.position);
            if (townCenter == null)
            {
                currentState = UnitActionState.Idle;
                return;
            }

            if (!MoveTowardsPoint(townCenter.transform.position, 3.2f))
            {
                return;
            }

            if (_carriedResourceAmount > 0)
            {
                PlayerFactionState playerState = RtsGameManager.Instance.GetPlayerState(ownerPlayerId);
                playerState?.AddResource(_carriedResourceType, _carriedResourceAmount);
                _carriedResourceAmount = 0;
            }

            if (_targetResource != null && !_targetResource.IsDepleted)
            {
                currentState = UnitActionState.Gathering;
            }
            else
            {
                currentState = UnitActionState.Idle;
            }
        }

        private void UpdateAttackingUnit()
        {
            if (_targetEnemyUnit == null || _targetEnemyUnit.IsDead)
            {
                _targetEnemyUnit = null;
                currentState = UnitActionState.Idle;
                return;
            }

            float range = GetEffectiveAttackRange();
            float dist = Vector3.Distance(transform.position, _targetEnemyUnit.transform.position);
            if (dist > range)
            {
                MoveTowardsPoint(_targetEnemyUnit.transform.position, range * 0.9f);
                return;
            }

            FaceTarget(_targetEnemyUnit.transform.position);
            ApplySoftSeparation();

            if (_attackTimer <= 0f)
            {
                _attackTimer = attackCooldown;
                if (unitType == UnitType.Archer && isVisibleToLocalPlayer)
                {
                    RtsVisualFactory.SpawnArrowProjectile(transform.position, _targetEnemyUnit.transform.position);
                }
                float dmg = CalculateAttackDamageAgainst(_targetEnemyUnit.unitType);
                _targetEnemyUnit.TakeDamage(dmg, ownerPlayerId);
            }
        }

        private void UpdateAttackingBuilding()
        {
            if (_targetEnemyBuilding == null || _targetEnemyBuilding.IsDead)
            {
                _targetEnemyBuilding = null;
                currentState = UnitActionState.Idle;
                return;
            }

            float range = GetEffectiveAttackRange() + 1.8f;
            float dist = Vector3.Distance(transform.position, _targetEnemyBuilding.transform.position);
            if (dist > range)
            {
                MoveTowardsPoint(_targetEnemyBuilding.transform.position, range * 0.9f);
                return;
            }

            FaceTarget(_targetEnemyBuilding.transform.position);
            ApplySoftSeparation();

            if (_attackTimer <= 0f)
            {
                _attackTimer = attackCooldown;
                if (unitType == UnitType.Archer && isVisibleToLocalPlayer)
                {
                    RtsVisualFactory.SpawnArrowProjectile(transform.position, _targetEnemyBuilding.transform.position);
                }
                float dmg = CalculateAttackDamageAgainst(null);
                _targetEnemyBuilding.TakeDamage(dmg, ownerPlayerId);
            }
        }

        private void UpdateClientArcherVisualFX()
        {
            if (unitType != UnitType.Archer || !isVisibleToLocalPlayer || RtsGameManager.Instance == null) return;
            _clientVisualArrowTimer -= Time.deltaTime;
            if (_clientVisualArrowTimer > 0f) return;

            float range = GetEffectiveAttackRange() + 0.6f;
            RtsUnit nearEnemy = RtsGameManager.Instance.FindNearestEnemyUnit(ownerPlayerId, transform.position, range);
            if (nearEnemy != null)
            {
                _clientVisualArrowTimer = attackCooldown;
                RtsVisualFactory.SpawnArrowProjectile(transform.position, nearEnemy.transform.position);
                return;
            }

            RtsBuilding nearBld = RtsGameManager.Instance.FindNearestEnemyBuilding(ownerPlayerId, transform.position, range + 1.8f);
            if (nearBld != null)
            {
                _clientVisualArrowTimer = attackCooldown;
                RtsVisualFactory.SpawnArrowProjectile(transform.position, nearBld.transform.position);
            }
        }

        private bool MoveTowardsPoint(Vector3 destination, float stopDistance)
        {
            Vector3 flatPos = new Vector3(transform.position.x, 0f, transform.position.z);
            Vector3 flatDest = new Vector3(destination.x, 0f, destination.z);
            Vector3 diff = flatDest - flatPos;
            float distance = diff.magnitude;

            if (distance <= stopDistance)
            {
                ApplySoftSeparation();
                return true;
            }

            Vector3 dir = diff / distance;
            transform.position = flatPos + dir * (moveSpeed * Time.deltaTime);
            FaceTarget(flatDest);
            ApplySoftSeparation();
            return false;
        }

        private void FaceTarget(Vector3 targetPos)
        {
            Vector3 look = targetPos - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 12f);
            }
        }

        private void ApplySoftSeparation()
        {
            if (RtsGameManager.Instance == null) return;

            Vector3 push = Vector3.zero;
            const float minSeparation = 1.15f;

            foreach (RtsUnit other in RtsGameManager.Instance.AllUnits)
            {
                if (other == null || other == this || other.IsDead) continue;
                Vector3 delta = transform.position - other.transform.position;
                delta.y = 0f;
                float dist = delta.magnitude;
                if (dist < minSeparation && dist > 0.001f)
                {
                    push += (delta / dist) * (minSeparation - dist);
                }
                else if (dist <= 0.001f)
                {
                    push += new Vector3(Random.Range(-0.5f, 0.5f), 0f, Random.Range(-0.5f, 0.5f));
                }
            }

            if (push.sqrMagnitude > 0.0001f)
            {
                Vector3 pos = transform.position + push * (Time.deltaTime * 3.5f);
                pos.y = 0f;
                transform.position = pos;
            }
        }

        public void TakeDamage(float rawDamage, int attackerPlayerId)
        {
            if (IsDead) return;

            float reduced = Mathf.Max(1f, rawDamage - GetEffectiveArmor());
            currentHp = Mathf.Max(0f, currentHp - reduced);

            if (RtsGameManager.Instance != null)
            {
                RtsGameManager.Instance.NotifyUnderAttack(ownerPlayerId, transform.position);
            }

            if (currentHp <= 0f)
            {
                if (RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.OnUnitKilled(this, attackerPlayerId);
                }
                Destroy(gameObject);
            }
        }
    }
}
