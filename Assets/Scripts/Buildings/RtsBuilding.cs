using System.Collections.Generic;
using CSE377.RTS.Core;
using UnityEngine;

namespace CSE377.RTS.Buildings
{
    public class RtsBuilding : MonoBehaviour
    {
        public int buildingId;
        public int ownerPlayerId;
        public BuildingType buildingType;
        public float currentHp;
        public float maxHp;
        public float visionRadius = 16f;
        public MapZone mapZone = MapZone.SouthBase;
        public bool isSelected;
        public bool isVisibleToLocalPlayer = true;

        private readonly Queue<UnitType> _productionQueue = new Queue<UnitType>();
        private float _currentTrainTimer;
        private float _currentTrainDuration;
        private Renderer[] _renderers;
        private GameObject _selectionHighlight;

        public IReadOnlyCollection<UnitType> ProductionQueue => _productionQueue;
        public float TrainProgress => _currentTrainDuration > 0f ? Mathf.Clamp01(1f - (_currentTrainTimer / _currentTrainDuration)) : 0f;
        public bool IsDead => currentHp <= 0f;

        public void Initialize(int id, int playerId, BuildingType type, MapZone zone, Color teamColor)
        {
            buildingId = id;
            ownerPlayerId = playerId;
            buildingType = type;
            mapZone = zone;

            BuildingStatsDef def = RtsCatalog.GetBuilding(type);
            maxHp = def.maxHp;
            currentHp = maxHp;
            visionRadius = def.visionRadius;

            _renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in _renderers)
            {
                if (r.gameObject.name == "SelectionRing") continue;
                RtsCatalog.ApplyColor(r, teamColor);
            }

            CreateSelectionRing();
            _renderers = GetComponentsInChildren<Renderer>(true);
            SetSelected(false);
        }

        private void CreateSelectionRing()
        {
            Transform existing = transform.Find("SelectionRing");
            if (existing != null)
            {
                _selectionHighlight = existing.gameObject;
                return;
            }

            _selectionHighlight = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _selectionHighlight.name = "SelectionRing";
            _selectionHighlight.transform.SetParent(transform, false);
            _selectionHighlight.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            _selectionHighlight.transform.localScale = new Vector3(4.5f, 0.02f, 4.5f);
            Collider col = _selectionHighlight.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = _selectionHighlight.GetComponent<Renderer>();
            RtsCatalog.ApplyColor(r, new Color(0.2f, 1f, 0.35f, 1f));
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            if (_selectionHighlight != null)
            {
                _selectionHighlight.SetActive(selected && isVisibleToLocalPlayer);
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
                if (_selectionHighlight != null && r.gameObject == _selectionHighlight)
                {
                    r.gameObject.SetActive(visible && isSelected);
                }
                else
                {
                    r.enabled = visible;
                }
            }
        }

        public void EnqueueUnit(UnitType unitType)
        {
            bool wasEmpty = _productionQueue.Count == 0;
            _productionQueue.Enqueue(unitType);
            if (wasEmpty)
            {
                StartNextUnitTimer();
            }
        }

        private void StartNextUnitTimer()
        {
            if (_productionQueue.Count == 0)
            {
                _currentTrainTimer = 0f;
                _currentTrainDuration = 0f;
                return;
            }

            UnitType next = _productionQueue.Peek();
            UnitStatsDef def = RtsCatalog.GetUnit(next);
            _currentTrainDuration = def.trainTime;
            _currentTrainTimer = def.trainTime;
        }

        private void Update()
        {
            if (RtsGameManager.Instance != null && !RtsGameManager.Instance.IsAuthoritativeHost) return;
            if (IsDead || _productionQueue.Count == 0) return;

            _currentTrainTimer -= Time.deltaTime;
            if (_currentTrainTimer <= 0f)
            {
                UnitType finishedUnit = _productionQueue.Dequeue();
                if (RtsGameManager.Instance != null)
                {
                    float angle = Random.Range(-65f, 65f) * Mathf.Deg2Rad;
                    float dist = 3.6f;
                    Vector3 spawnDir = ownerPlayerId == 0 ? Vector3.forward : Vector3.back;
                    Vector3 offset = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f) * spawnDir * dist;
                    Vector3 spawnPos = transform.position + offset;
                    spawnPos.y = 0f;

                    RtsGameManager.Instance.SpawnUnit(ownerPlayerId, finishedUnit, spawnPos);
                }

                StartNextUnitTimer();
            }
        }

        public void TakeDamage(float rawDamage, int attackerPlayerId)
        {
            if (IsDead) return;

            currentHp = Mathf.Max(0f, currentHp - Mathf.Max(1f, rawDamage));
            if (RtsGameManager.Instance != null)
            {
                RtsGameManager.Instance.NotifyUnderAttack(ownerPlayerId, transform.position);
            }

            if (currentHp <= 0f)
            {
                if (RtsGameManager.Instance != null)
                {
                    RtsGameManager.Instance.OnBuildingDestroyed(this, attackerPlayerId);
                }
                Destroy(gameObject);
            }
        }
    }
}
