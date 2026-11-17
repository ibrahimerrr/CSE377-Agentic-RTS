using System.Collections.Generic;
using System.Linq;
using CSE377.RTS.Buildings;
using CSE377.RTS.Combat;
using CSE377.RTS.Networking;
using CSE377.RTS.Resources;
using CSE377.RTS.Units;
using UnityEngine;

namespace CSE377.RTS.Core
{
    public class RtsGameManager : MonoBehaviour
    {
        public static RtsGameManager Instance { get; private set; }

        [Header("Player Configuration")]
        public int LocalPlayerId = 0; // 0 = Player 1 (Blue), 1 = Player 2 (Red)
        public bool autoBootstrapMapOnStart = true;

        public bool IsAuthoritativeHost => RtsNetworkManager.Instance == null || RtsNetworkManager.Instance.IsHostAuthority;

        private readonly Dictionary<int, PlayerFactionState> _players = new Dictionary<int, PlayerFactionState>();
        private readonly List<RtsUnit> _allUnits = new List<RtsUnit>();
        private readonly List<RtsBuilding> _allBuildings = new List<RtsBuilding>();
        private readonly List<ResourceNode> _allResources = new List<ResourceNode>();

        private int _nextEntityId = 1;
        private float _lastUnderAttackLogTime = -10f;

        public bool IsMatchOver { get; private set; }
        public int WinnerPlayerId { get; private set; } = -1;
        public string MatchResultMessage { get; private set; } = string.Empty;
        public string LastStatusNotification { get; private set; } = "Welcome to CSE-377 Agentic RTS! Left-click/drag to select, Right-click to move/gather/attack.";

        public IReadOnlyList<RtsUnit> AllUnits => _allUnits;
        public IReadOnlyList<RtsBuilding> AllBuildings => _allBuildings;
        public IReadOnlyList<ResourceNode> AllResources => _allResources;

        private static readonly Dictionary<MapZone, Vector3> ZonePositions = new Dictionary<MapZone, Vector3>
        {
            { MapZone.SouthBase, new Vector3(0f, 0f, -24f) },
            { MapZone.NorthGate, new Vector3(0f, 0f, -6f) },
            { MapZone.CenterPlain, new Vector3(0f, 0f, 4f) },
            { MapZone.NorthBase, new Vector3(0f, 0f, 26f) },
            { MapZone.WestForest, new Vector3(-20f, 0f, -14f) },
            { MapZone.EastGoldMine, new Vector3(20f, 0f, -14f) }
        };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            InitializePlayers();
        }

        private void Start()
        {
            if (autoBootstrapMapOnStart && _allBuildings.Count == 0)
            {
                BootstrapDefaultMatch();
            }
        }

        private void InitializePlayers()
        {
            _players.Clear();
            _players[0] = new PlayerFactionState(0, "Player 1 (Blue)", new Color(0.18f, 0.48f, 0.92f));
            _players[1] = new PlayerFactionState(1, "Player 2 (Red)", new Color(0.88f, 0.22f, 0.22f));
        }

        public PlayerFactionState GetPlayerState(int playerId)
        {
            return _players.TryGetValue(playerId, out PlayerFactionState state) ? state : null;
        }

        public Vector3 GetZoneWorldPosition(MapZone zone)
        {
            return ZonePositions.TryGetValue(zone, out Vector3 pos) ? pos : Vector3.zero;
        }

        public MapZone GetNearestZone(Vector3 worldPos)
        {
            MapZone best = MapZone.CenterPlain;
            float bestDist = float.MaxValue;
            foreach (KeyValuePair<MapZone, Vector3> kv in ZonePositions)
            {
                float d = Vector3.Distance(new Vector3(worldPos.x, 0f, worldPos.z), kv.Value);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = kv.Key;
                }
            }
            return best;
        }

        public void SetNotification(string message)
        {
            LastStatusNotification = message;
            Debug.Log($"[RTS] {message}");
        }

        public void BootstrapDefaultMatch()
        {
            EnsureGroundAndZoneMarkers();

            // Spawn Resource Nodes (South / Player 1 and North / Player 2 + Contested Center)
            SpawnResourceCluster(ResourceType.Wood, new Vector3(-16f, 0f, -22f), 4, MapZone.WestForest);
            SpawnResourceCluster(ResourceType.Food, new Vector3(13f, 0f, -24f), 3, MapZone.SouthBase);
            SpawnResourceCluster(ResourceType.Gold, new Vector3(17f, 0f, -15f), 3, MapZone.EastGoldMine);

            SpawnResourceCluster(ResourceType.Wood, new Vector3(-16f, 0f, 24f), 4, MapZone.NorthBase);
            SpawnResourceCluster(ResourceType.Food, new Vector3(13f, 0f, 25f), 3, MapZone.NorthBase);
            SpawnResourceCluster(ResourceType.Gold, new Vector3(17f, 0f, 18f), 3, MapZone.NorthBase);

            // Player 1 (Blue - South Base) initial buildings & units
            SpawnBuilding(0, BuildingType.TownCenter, new Vector3(0f, 0f, -26f), MapZone.SouthBase);
            SpawnBuilding(0, BuildingType.Barracks, new Vector3(-8f, 0f, -20f), MapZone.SouthBase);
            SpawnBuilding(0, BuildingType.ArcheryRange, new Vector3(8f, 0f, -20f), MapZone.SouthBase);

            RtsUnit w1 = SpawnUnit(0, UnitType.Worker, new Vector3(-4f, 0f, -23f));
            RtsUnit w2 = SpawnUnit(0, UnitType.Worker, new Vector3(0f, 0f, -22f));
            RtsUnit w3 = SpawnUnit(0, UnitType.Worker, new Vector3(4f, 0f, -23f));

            SpawnUnit(0, UnitType.Spearman, new Vector3(-3f, 0f, -15f));
            SpawnUnit(0, UnitType.Spearman, new Vector3(0f, 0f, -15f));
            SpawnUnit(0, UnitType.Spearman, new Vector3(3f, 0f, -15f));
            SpawnUnit(0, UnitType.Archer, new Vector3(-4f, 0f, -17f));
            SpawnUnit(0, UnitType.Archer, new Vector3(-1.5f, 0f, -17f));
            SpawnUnit(0, UnitType.Archer, new Vector3(1.5f, 0f, -17f));
            SpawnUnit(0, UnitType.Archer, new Vector3(4f, 0f, -17f));

            // Assign two starting workers to gather automatically so economy is active
            ResourceNode nearestWood = FindNearestResource(ResourceType.Wood, w1.transform.position);
            if (nearestWood != null) w1.CommandGather(nearestWood);
            ResourceNode nearestFood = FindNearestResource(ResourceType.Food, w3.transform.position);
            if (nearestFood != null) w3.CommandGather(nearestFood);

            // Player 2 (Red - North Base, Hidden under Fog of War initially)
            SpawnBuilding(1, BuildingType.TownCenter, new Vector3(0f, 0f, 28f), MapZone.NorthBase);
            SpawnBuilding(1, BuildingType.Barracks, new Vector3(-8f, 0f, 22f), MapZone.NorthBase);
            SpawnBuilding(1, BuildingType.Stable, new Vector3(8f, 0f, 22f), MapZone.NorthBase);
            _players[1].UnlockTech(TechType.Age2);

            SpawnUnit(1, UnitType.Worker, new Vector3(-4f, 0f, 25f));
            SpawnUnit(1, UnitType.Worker, new Vector3(4f, 0f, 25f));
            SpawnUnit(1, UnitType.Spearman, new Vector3(-3f, 0f, 19f));
            SpawnUnit(1, UnitType.Spearman, new Vector3(3f, 0f, 19f));
            SpawnUnit(1, UnitType.Cavalry, new Vector3(-4f, 0f, 16f));
            SpawnUnit(1, UnitType.Cavalry, new Vector3(4f, 0f, 16f));

            RecalculatePopulations();
            if (FogOfWarManager.Instance != null)
            {
                FogOfWarManager.Instance.RefreshVisualVisibility();
            }
        }

        private void EnsureGroundAndZoneMarkers()
        {
            if (GameObject.Find("RTS_Ground") == null)
            {
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "RTS_Ground";
                ground.transform.position = Vector3.zero;
                ground.transform.localScale = new Vector3(9f, 1f, 9f);
                Renderer r = ground.GetComponent<Renderer>();
                RtsCatalog.ApplyColor(r, new Color(0.24f, 0.36f, 0.20f));
            }

            // Create North Gate visual pillars so the strategic chokepoint is clearly visible
            if (GameObject.Find("NorthGate_Markers") == null)
            {
                GameObject gateRoot = new GameObject("NorthGate_Markers");
                gateRoot.transform.position = ZonePositions[MapZone.NorthGate];

                GameObject leftWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                leftWall.name = "GateWall_West";
                leftWall.transform.SetParent(gateRoot.transform, false);
                leftWall.transform.localPosition = new Vector3(-11f, 1.2f, 0f);
                leftWall.transform.localScale = new Vector3(10f, 2.4f, 2.0f);
                RtsCatalog.ApplyColor(leftWall.GetComponent<Renderer>(), new Color(0.42f, 0.40f, 0.38f));

                GameObject rightWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rightWall.name = "GateWall_East";
                rightWall.transform.SetParent(gateRoot.transform, false);
                rightWall.transform.localPosition = new Vector3(11f, 1.2f, 0f);
                rightWall.transform.localScale = new Vector3(10f, 2.4f, 2.0f);
                RtsCatalog.ApplyColor(rightWall.GetComponent<Renderer>(), new Color(0.42f, 0.40f, 0.38f));
            }
        }

        public void SpawnResourceCluster(ResourceType type, Vector3 center, int count, MapZone zone)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                Vector3 pos = center + new Vector3(Mathf.Cos(angle) * 2.3f, 0f, Mathf.Sin(angle) * 2.3f);

                GameObject go;
                Color nodeColor;
                Vector3 scale;

                if (type == ResourceType.Wood)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    nodeColor = new Color(0.12f, 0.52f, 0.16f);
                    scale = new Vector3(1.2f, 1.6f, 1.2f);
                }
                else if (type == ResourceType.Food)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    nodeColor = new Color(0.85f, 0.25f, 0.35f);
                    scale = new Vector3(1.3f, 0.9f, 1.3f);
                }
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    nodeColor = new Color(0.95f, 0.78f, 0.15f);
                    scale = new Vector3(1.4f, 1.1f, 1.4f);
                }

                go.name = $"Resource_{type}_{_nextEntityId++}";
                go.transform.position = new Vector3(pos.x, scale.y * 0.5f, pos.z);
                go.transform.localScale = scale;
                RtsCatalog.ApplyColor(go.GetComponent<Renderer>(), nodeColor);

                ResourceNode node = go.AddComponent<ResourceNode>();
                node.resourceType = type;
                node.remainingAmount = 600;
                node.mapZone = zone;
                _allResources.Add(node);
            }
        }

        public RtsBuilding SpawnBuilding(int playerId, BuildingType type, Vector3 position, MapZone zone, int explicitId = -1)
        {
            int id = explicitId > 0 ? explicitId : _nextEntityId++;
            if (id >= _nextEntityId) _nextEntityId = id + 1;

            BuildingStatsDef def = RtsCatalog.GetBuilding(type);
            PlayerFactionState pState = GetPlayerState(playerId);
            Color teamColor = pState != null ? pState.factionColor : Color.white;

            GameObject root = new GameObject($"Building_P{playerId + 1}_{type}_{id}");
            root.transform.position = new Vector3(position.x, 0f, position.z);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, def.size.y * 0.5f, 0f);
            body.transform.localScale = def.size;

            // Add distinct roof/tower accent per building type
            GameObject accent = GameObject.CreatePrimitive(type == BuildingType.TownCenter ? PrimitiveType.Cylinder : PrimitiveType.Cube);
            accent.name = "RoofAccent";
            accent.transform.SetParent(root.transform, false);
            accent.transform.localPosition = new Vector3(0f, def.size.y + 0.45f, 0f);
            accent.transform.localScale = new Vector3(def.size.x * 0.65f, 0.8f, def.size.z * 0.65f);

            BoxCollider rootCol = root.AddComponent<BoxCollider>();
            rootCol.center = new Vector3(0f, def.size.y * 0.5f, 0f);
            rootCol.size = def.size;

            RtsBuilding building = root.AddComponent<RtsBuilding>();
            building.Initialize(id, playerId, type, zone, teamColor);
            _allBuildings.Add(building);

            RecalculatePopulations();
            return building;
        }

        public RtsUnit SpawnUnit(int playerId, UnitType type, Vector3 position, int explicitId = -1)
        {
            int id = explicitId > 0 ? explicitId : _nextEntityId++;
            if (id >= _nextEntityId) _nextEntityId = id + 1;

            PlayerFactionState pState = GetPlayerState(playerId);
            Color teamColor = pState != null ? pState.factionColor : Color.white;

            GameObject root = new GameObject($"Unit_P{playerId + 1}_{type}_{id}");
            root.transform.position = new Vector3(position.x, 0f, position.z);

            bool isMounted = type == UnitType.Cavalry || type == UnitType.HeavyKnight;
            GameObject body = GameObject.CreatePrimitive(isMounted ? PrimitiveType.Cube : PrimitiveType.Capsule);
            body.name = "UnitBody";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = isMounted ? new Vector3(0f, 0.75f, 0f) : new Vector3(0f, 0.8f, 0f);
            body.transform.localScale = isMounted ? new Vector3(0.85f, 0.85f, 1.45f) : new Vector3(0.75f, 0.8f, 0.75f);

            // Weapon / class visual indicator
            GameObject weapon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            weapon.name = "WeaponAccent";
            weapon.transform.SetParent(root.transform, false);
            weapon.transform.localPosition = new Vector3(0.42f, 1.0f, 0.35f);
            weapon.transform.localScale = type == UnitType.Spearman
                ? new Vector3(0.12f, 0.12f, 1.5f)
                : new Vector3(0.2f, 0.25f, 0.65f);
            Collider wCol = weapon.GetComponent<Collider>();
            if (wCol != null) Destroy(wCol);
            RtsCatalog.ApplyColor(weapon.GetComponent<Renderer>(), new Color(0.85f, 0.85f, 0.88f));

            CapsuleCollider rootCol = root.AddComponent<CapsuleCollider>();
            rootCol.center = new Vector3(0f, 0.85f, 0f);
            rootCol.radius = 0.55f;
            rootCol.height = 1.7f;

            RtsUnit unit = root.AddComponent<RtsUnit>();
            unit.Initialize(id, playerId, type, teamColor);
            _allUnits.Add(unit);

            RecalculatePopulations();
            return unit;
        }

        public void RecalculatePopulations()
        {
            _allUnits.RemoveAll(u => u == null || u.IsDead);
            _allBuildings.RemoveAll(b => b == null || b.IsDead);

            foreach (KeyValuePair<int, PlayerFactionState> kv in _players)
            {
                int pid = kv.Key;
                PlayerFactionState state = kv.Value;

                state.currentPop = _allUnits.Count(u => u.ownerPlayerId == pid);
                int maxPop = 5;
                foreach (RtsBuilding b in _allBuildings.Where(b => b.ownerPlayerId == pid))
                {
                    maxPop += RtsCatalog.GetBuilding(b.buildingType).popCapBonus;
                }
                state.maxPop = Mathf.Clamp(maxPop, 10, 50);
            }
        }

        public bool HasBuilding(int playerId, BuildingType type)
        {
            return _allBuildings.Any(b => b != null && !b.IsDead && b.ownerPlayerId == playerId && b.buildingType == type);
        }

        public RtsBuilding FindNearestOwnedBuilding(int playerId, BuildingType type, Vector3 fromPos)
        {
            RtsBuilding best = null;
            float bestDist = float.MaxValue;
            foreach (RtsBuilding b in _allBuildings)
            {
                if (b == null || b.IsDead || b.ownerPlayerId != playerId || b.buildingType != type) continue;
                float d = Vector3.Distance(fromPos, b.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = b;
                }
            }
            return best;
        }

        public ResourceNode FindNearestResource(ResourceType type, Vector3 fromPos)
        {
            ResourceNode best = null;
            float bestDist = float.MaxValue;
            foreach (ResourceNode r in _allResources)
            {
                if (r == null || r.IsDepleted || r.resourceType != type) continue;
                float d = Vector3.Distance(fromPos, r.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = r;
                }
            }
            return best;
        }

        public RtsUnit FindNearestEnemyUnit(int viewerPlayerId, Vector3 fromPos, float maxRadius)
        {
            RtsUnit best = null;
            float bestDist = maxRadius;
            foreach (RtsUnit u in _allUnits)
            {
                if (u == null || u.IsDead || u.ownerPlayerId == viewerPlayerId) continue;
                float d = Vector3.Distance(fromPos, u.transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = u;
                }
            }
            return best;
        }

        public RtsBuilding FindNearestEnemyBuilding(int viewerPlayerId, Vector3 fromPos, float maxRadius)
        {
            RtsBuilding best = null;
            float bestDist = maxRadius;
            foreach (RtsBuilding b in _allBuildings)
            {
                if (b == null || b.IsDead || b.ownerPlayerId == viewerPlayerId) continue;
                float d = Vector3.Distance(fromPos, b.transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = b;
                }
            }
            return best;
        }

        public bool TryTrainUnit(int playerId, UnitType unitType, int count, out string statusMessage)
        {
            if (IsMatchOver)
            {
                statusMessage = "Match is already over.";
                return false;
            }

            if (count < 1 || count > 20)
            {
                statusMessage = $"Invalid unit count ({count}). Must be between 1 and 20.";
                return false;
            }

            PlayerFactionState state = GetPlayerState(playerId);
            UnitStatsDef def = RtsCatalog.GetUnit(unitType);

            if (def.requiresAge2 && !state.HasTech(TechType.Age2))
            {
                statusMessage = $"{def.displayName} requires Age II.";
                SetNotification(statusMessage);
                return false;
            }

            RtsBuilding producer = FindNearestOwnedBuilding(playerId, def.trainedAt, GetZoneWorldPosition(playerId == 0 ? MapZone.SouthBase : MapZone.NorthBase));
            if (producer == null)
            {
                statusMessage = $"Required building ({RtsCatalog.GetBuilding(def.trainedAt).displayName}) is missing.";
                SetNotification(statusMessage);
                return false;
            }

            RecalculatePopulations();
            int queuedCount = _allBuildings.Where(b => b != null && !b.IsDead && b.ownerPlayerId == playerId).Sum(b => b.ProductionQueue.Count);
            if (state.currentPop + queuedCount + count > state.maxPop)
            {
                statusMessage = $"Population cap exceeded ({state.currentPop + queuedCount}/{state.maxPop}).";
                SetNotification(statusMessage);
                return false;
            }

            ResourceCost totalCost = def.cost.Multiply(count);
            if (!state.Spend(totalCost))
            {
                statusMessage = $"Insufficient resources for {count}x {def.displayName} (Need {totalCost}).";
                SetNotification(statusMessage);
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                producer.EnqueueUnit(unitType);
            }

            statusMessage = $"Queued {count}x {def.displayName} at {RtsCatalog.GetBuilding(def.trainedAt).displayName}.";
            SetNotification(statusMessage);
            return true;
        }

        public bool TryConstructBuilding(int playerId, BuildingType buildingType, out string statusMessage)
        {
            if (IsMatchOver)
            {
                statusMessage = "Match is already over.";
                return false;
            }

            PlayerFactionState state = GetPlayerState(playerId);
            BuildingStatsDef def = RtsCatalog.GetBuilding(buildingType);

            if (def.requiresAge2 && !state.HasTech(TechType.Age2))
            {
                statusMessage = $"{def.displayName} requires Age II.";
                SetNotification(statusMessage);
                return false;
            }

            if (!state.Spend(def.cost))
            {
                statusMessage = $"Insufficient resources to build {def.displayName} (Need {def.cost}).";
                SetNotification(statusMessage);
                return false;
            }

            MapZone baseZone = playerId == 0 ? MapZone.SouthBase : MapZone.NorthBase;
            Vector3 baseCenter = GetZoneWorldPosition(baseZone);
            int existingCount = _allBuildings.Count(b => b != null && !b.IsDead && b.ownerPlayerId == playerId);
            float angle = existingCount * 1.15f;
            Vector3 buildPos = baseCenter + new Vector3(Mathf.Cos(angle) * 10f, 0f, Mathf.Sin(angle) * 6f);

            SpawnBuilding(playerId, buildingType, buildPos, baseZone);
            statusMessage = $"Constructed {def.displayName} at {baseZone}.";
            SetNotification(statusMessage);
            return true;
        }

        public bool TryResearchTech(int playerId, TechType techType, out string statusMessage)
        {
            if (IsMatchOver)
            {
                statusMessage = "Match is already over.";
                return false;
            }

            PlayerFactionState state = GetPlayerState(playerId);
            if (state.HasTech(techType))
            {
                statusMessage = $"{RtsCatalog.GetTech(techType).displayName} is already researched.";
                SetNotification(statusMessage);
                return false;
            }

            TechStatsDef def = RtsCatalog.GetTech(techType);
            if (def.requiresAge2 && !state.HasTech(TechType.Age2))
            {
                statusMessage = $"{def.displayName} requires Age II.";
                SetNotification(statusMessage);
                return false;
            }

            if (!HasBuilding(playerId, def.requiredBuilding))
            {
                statusMessage = $"{def.displayName} requires {RtsCatalog.GetBuilding(def.requiredBuilding).displayName}.";
                SetNotification(statusMessage);
                return false;
            }

            if (!state.Spend(def.cost))
            {
                statusMessage = $"Insufficient resources for {def.displayName} (Need {def.cost}).";
                SetNotification(statusMessage);
                return false;
            }

            state.UnlockTech(techType);
            statusMessage = $"Researched {def.displayName}!";
            SetNotification(statusMessage);
            return true;
        }

        public bool TryMoveArmyToZone(int playerId, MapZone targetZone, out string statusMessage)
        {
            List<RtsUnit> militaryUnits = _allUnits
                .Where(u => u != null && !u.IsDead && u.ownerPlayerId == playerId && u.unitType != UnitType.Worker)
                .ToList();

            if (militaryUnits.Count == 0)
            {
                statusMessage = "No military units available to move.";
                SetNotification(statusMessage);
                return false;
            }

            Vector3 zonePos = GetZoneWorldPosition(targetZone);
            CommandUnitsMoveInFormation(militaryUnits, zonePos);
            statusMessage = $"Moved {militaryUnits.Count} military units to {targetZone}.";
            SetNotification(statusMessage);
            return true;
        }

        public void CommandUnitsMoveInFormation(List<RtsUnit> units, Vector3 targetCenter)
        {
            if (units == null || units.Count == 0) return;

            int cols = Mathf.CeilToInt(Mathf.Sqrt(units.Count));
            const float spacing = 1.85f;

            for (int i = 0; i < units.Count; i++)
            {
                RtsUnit u = units[i];
                if (u == null || u.IsDead) continue;

                int row = i / cols;
                int col = i % cols;
                float offsetX = (col - (cols - 1) * 0.5f) * spacing;
                float offsetZ = (row - (cols - 1) * 0.5f) * spacing;

                u.CommandMove(targetCenter + new Vector3(offsetX, 0f, offsetZ));
            }
        }

        public void SpawnEnemyCavalryRaidAtNorthGate()
        {
            Vector3 gatePos = GetZoneWorldPosition(MapZone.NorthGate);
            List<RtsUnit> raiders = new List<RtsUnit>();

            for (int i = 0; i < 4; i++)
            {
                Vector3 spawnPos = gatePos + new Vector3((i - 1.5f) * 2.1f, 0f, 2.0f);
                RtsUnit cav = SpawnUnit(1, UnitType.Cavalry, spawnPos);
                raiders.Add(cav);
            }

            // Advance raiders slightly toward Player 1's perimeter at North Gate so they enter vision
            CommandUnitsMoveInFormation(raiders, gatePos + new Vector3(0f, 0f, -4.5f));
            _players[0].RecordEvent("UNDER_ATTACK", "north_gate", "4 enemy Cavalry spotted approaching North Gate!");
            SetNotification("ALERT: 4 Enemy Cavalry spotted near North Gate!");
        }

        public void NotifyUnderAttack(int defenderPlayerId, Vector3 worldPos)
        {
            if (Time.time - _lastUnderAttackLogTime < 4f) return;
            _lastUnderAttackLogTime = Time.time;

            MapZone zone = GetNearestZone(worldPos);
            PlayerFactionState defender = GetPlayerState(defenderPlayerId);
            defender?.RecordEvent("UNDER_ATTACK", zone.ToString(), $"Forces under attack at {zone}");
        }

        public void OnUnitKilled(RtsUnit deadUnit, int killerPlayerId)
        {
            _allUnits.Remove(deadUnit);
            RecalculatePopulations();

            PlayerFactionState owner = GetPlayerState(deadUnit.ownerPlayerId);
            MapZone zone = GetNearestZone(deadUnit.transform.position);
            owner?.RecordEvent("UNIT_LOST", zone.ToString(), $"{deadUnit.unitType} lost at {zone}");
        }

        public void OnBuildingDestroyed(RtsBuilding deadBuilding, int attackerPlayerId)
        {
            _allBuildings.Remove(deadBuilding);
            RecalculatePopulations();

            if (deadBuilding.buildingType == BuildingType.TownCenter && !IsMatchOver)
            {
                IsMatchOver = true;
                WinnerPlayerId = attackerPlayerId;
                PlayerFactionState winner = GetPlayerState(attackerPlayerId);
                MatchResultMessage = $"MATCH OVER — {(winner != null ? winner.playerName : $"Player {attackerPlayerId + 1}")} WINS! (Opponent Town Center Destroyed)";
                SetNotification(MatchResultMessage);
            }
        }

        public bool TryCommandAllOutAttack(int playerId, out string statusMessage)
        {
            List<RtsUnit> militaryUnits = _allUnits
                .Where(u => u != null && !u.IsDead && u.ownerPlayerId == playerId && u.unitType != UnitType.Worker)
                .ToList();

            if (militaryUnits.Count == 0)
            {
                statusMessage = "No military units available for all-out attack.";
                SetNotification(statusMessage);
                return false;
            }

            int enemyPlayerId = playerId == 0 ? 1 : 0;
            RtsBuilding enemyTc = FindNearestOwnedBuilding(enemyPlayerId, BuildingType.TownCenter, Vector3.zero);
            Vector3 fallbackPos = GetZoneWorldPosition(enemyPlayerId == 0 ? MapZone.SouthBase : MapZone.NorthBase);

            foreach (RtsUnit u in militaryUnits)
            {
                RtsUnit nearEnemy = FindNearestEnemyUnit(playerId, u.transform.position, 22f);
                if (nearEnemy != null)
                {
                    u.CommandAttackUnit(nearEnemy);
                }
                else if (enemyTc != null)
                {
                    u.CommandAttackBuilding(enemyTc);
                }
                else
                {
                    u.CommandMove(fallbackPos);
                }
            }

            statusMessage = $"ALL-OUT ATTACK! Ordered {militaryUnits.Count} military units to assault Player {enemyPlayerId + 1}'s base!";
            SetNotification(statusMessage);
            return true;
        }

        public RtsUnit GetUnitById(int unitId)
        {
            return _allUnits.FirstOrDefault(u => u != null && !u.IsDead && u.unitId == unitId);
        }

        public List<RtsUnit> GetUnitsByIds(int ownerPlayerId, int[] unitIds)
        {
            if (unitIds == null || unitIds.Length == 0) return new List<RtsUnit>();
            HashSet<int> set = new HashSet<int>(unitIds);
            return _allUnits.Where(u => u != null && !u.IsDead && u.ownerPlayerId == ownerPlayerId && set.Contains(u.unitId)).ToList();
        }

        public RtsBuilding GetBuildingById(int buildingId)
        {
            return _allBuildings.FirstOrDefault(b => b != null && !b.IsDead && b.buildingId == buildingId);
        }

        public ResourceNode GetResourceByIndex(int index)
        {
            if (index < 0 || index >= _allResources.Count) return null;
            return _allResources[index];
        }

        public int GetResourceIndex(ResourceNode node)
        {
            return _allResources.IndexOf(node);
        }

        public RtsNetworkWorldSnapshot CaptureAuthoritativeSnapshot(int tick, string roomName)
        {
            RtsNetworkWorldSnapshot snap = new RtsNetworkWorldSnapshot
            {
                roomName = roomName,
                tick = tick,
                isMatchOver = IsMatchOver,
                winnerPlayerId = WinnerPlayerId,
                matchResultMessage = MatchResultMessage
            };

            foreach (KeyValuePair<int, PlayerFactionState> kv in _players)
            {
                PlayerFactionState p = kv.Value;
                snap.players.Add(new NetPlayerEconomyDto
                {
                    playerId = p.playerId,
                    wood = p.wood,
                    food = p.food,
                    gold = p.gold,
                    currentPop = p.currentPop,
                    maxPop = p.maxPop,
                    currentAge = p.currentAge,
                    unlockedTechs = p.UnlockedTechs.Select(t => (int)t).ToArray()
                });
            }

            foreach (RtsUnit u in _allUnits)
            {
                if (u == null || u.IsDead) continue;
                snap.units.Add(new NetUnitDto
                {
                    unitId = u.unitId,
                    ownerPlayerId = u.ownerPlayerId,
                    unitType = (int)u.unitType,
                    x = u.transform.position.x,
                    z = u.transform.position.z,
                    rotY = u.transform.eulerAngles.y,
                    currentHp = u.currentHp,
                    maxHp = u.maxHp,
                    carriedAmount = u.CarriedAmount,
                    carriedType = (int)u.CarriedType
                });
            }

            foreach (RtsBuilding b in _allBuildings)
            {
                if (b == null || b.IsDead) continue;
                snap.buildings.Add(new NetBuildingDto
                {
                    buildingId = b.buildingId,
                    ownerPlayerId = b.ownerPlayerId,
                    buildingType = (int)b.buildingType,
                    mapZone = (int)b.mapZone,
                    x = b.transform.position.x,
                    z = b.transform.position.z,
                    currentHp = b.currentHp,
                    maxHp = b.maxHp
                });
            }

            for (int i = 0; i < _allResources.Count; i++)
            {
                ResourceNode r = _allResources[i];
                if (r == null) continue;
                snap.resources.Add(new NetResourceDto
                {
                    index = i,
                    remainingAmount = r.remainingAmount
                });
            }

            return snap;
        }

        public void ApplyAuthoritativeSnapshot(RtsNetworkWorldSnapshot snap)
        {
            if (snap == null) return;

            IsMatchOver = snap.isMatchOver;
            WinnerPlayerId = snap.winnerPlayerId;
            if (!string.IsNullOrEmpty(snap.matchResultMessage))
            {
                MatchResultMessage = snap.matchResultMessage;
            }

            // 1. Sync player economies & unlocked technologies
            if (snap.players != null)
            {
                foreach (NetPlayerEconomyDto pd in snap.players)
                {
                    PlayerFactionState state = GetPlayerState(pd.playerId);
                    if (state == null) continue;
                    state.wood = pd.wood;
                    state.food = pd.food;
                    state.gold = pd.gold;
                    state.currentPop = pd.currentPop;
                    state.maxPop = pd.maxPop;
                    state.currentAge = pd.currentAge;
                    if (pd.unlockedTechs != null)
                    {
                        foreach (int tVal in pd.unlockedTechs)
                        {
                            state.UnlockTech((TechType)tVal);
                        }
                    }
                }
            }

            // 2. Sync buildings
            HashSet<int> liveBuildingIds = new HashSet<int>();
            if (snap.buildings != null)
            {
                foreach (NetBuildingDto bd in snap.buildings)
                {
                    liveBuildingIds.Add(bd.buildingId);
                    RtsBuilding existing = _allBuildings.FirstOrDefault(b => b != null && b.buildingId == bd.buildingId);
                    if (existing == null)
                    {
                        existing = SpawnBuilding(bd.ownerPlayerId, (BuildingType)bd.buildingType, new Vector3(bd.x, 0f, bd.z), (MapZone)bd.mapZone, bd.buildingId);
                    }
                    existing.currentHp = bd.currentHp;
                    existing.maxHp = bd.maxHp;
                }
            }

            for (int i = _allBuildings.Count - 1; i >= 0; i--)
            {
                RtsBuilding b = _allBuildings[i];
                if (b == null || !liveBuildingIds.Contains(b.buildingId))
                {
                    if (b != null) Destroy(b.gameObject);
                    _allBuildings.RemoveAt(i);
                }
            }

            // 3. Sync units
            HashSet<int> liveUnitIds = new HashSet<int>();
            if (snap.units != null)
            {
                foreach (NetUnitDto ud in snap.units)
                {
                    liveUnitIds.Add(ud.unitId);
                    RtsUnit existing = _allUnits.FirstOrDefault(u => u != null && u.unitId == ud.unitId);
                    if (existing == null)
                    {
                        existing = SpawnUnit(ud.ownerPlayerId, (UnitType)ud.unitType, new Vector3(ud.x, 0f, ud.z), ud.unitId);
                    }
                    existing.ApplyNetworkState(ud.x, ud.z, ud.rotY, ud.currentHp, ud.maxHp, ud.carriedAmount, (ResourceType)ud.carriedType);
                }
            }

            for (int i = _allUnits.Count - 1; i >= 0; i--)
            {
                RtsUnit u = _allUnits[i];
                if (u == null || !liveUnitIds.Contains(u.unitId))
                {
                    if (u != null) Destroy(u.gameObject);
                    _allUnits.RemoveAt(i);
                }
            }

            // 4. Sync resource nodes
            if (snap.resources != null)
            {
                foreach (NetResourceDto rd in snap.resources)
                {
                    if (rd.index >= 0 && rd.index < _allResources.Count && _allResources[rd.index] != null)
                    {
                        ResourceNode node = _allResources[rd.index];
                        node.remainingAmount = rd.remainingAmount;
                        node.gameObject.SetActive(rd.remainingAmount > 0);
                    }
                }
            }

            FogOfWarManager.Instance?.RefreshVisualVisibility();
        }
    }
}
