using System.Collections.Generic;
using CSE377.RTS.Buildings;
using CSE377.RTS.Core;
using CSE377.RTS.Units;
using UnityEngine;

namespace CSE377.RTS.Combat
{
    public class FogOfWarManager : MonoBehaviour
    {
        public static FogOfWarManager Instance { get; private set; }

        public bool enableFogOfWar = true;
        private float _refreshTimer;
        private const float RefreshInterval = 0.12f;

        private void Awake()
        {
            Instance = this;
        }

        private void Update()
        {
            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = RefreshInterval;
                RefreshVisualVisibility();
            }
        }

        public void RefreshVisualVisibility()
        {
            if (RtsGameManager.Instance == null) return;
            int localPlayerId = RtsGameManager.Instance.LocalPlayerId;

            foreach (RtsUnit unit in RtsGameManager.Instance.AllUnits)
            {
                if (unit == null || unit.IsDead) continue;
                if (!enableFogOfWar || unit.ownerPlayerId == localPlayerId)
                {
                    unit.SetVisibleToLocalPlayer(true);
                }
                else
                {
                    bool visible = IsPositionVisibleToPlayer(localPlayerId, unit.transform.position);
                    unit.SetVisibleToLocalPlayer(visible);
                }
            }

            foreach (RtsBuilding building in RtsGameManager.Instance.AllBuildings)
            {
                if (building == null || building.IsDead) continue;
                if (!enableFogOfWar || building.ownerPlayerId == localPlayerId)
                {
                    building.SetVisibleToLocalPlayer(true);
                }
                else
                {
                    bool visible = IsPositionVisibleToPlayer(localPlayerId, building.transform.position);
                    building.SetVisibleToLocalPlayer(visible);
                }
            }
        }

        public bool IsPositionVisibleToPlayer(int viewerPlayerId, Vector3 worldPosition)
        {
            if (RtsGameManager.Instance == null) return false;

            foreach (RtsUnit ownUnit in RtsGameManager.Instance.AllUnits)
            {
                if (ownUnit == null || ownUnit.IsDead || ownUnit.ownerPlayerId != viewerPlayerId) continue;
                float dist = Vector3.Distance(
                    new Vector3(ownUnit.transform.position.x, 0f, ownUnit.transform.position.z),
                    new Vector3(worldPosition.x, 0f, worldPosition.z));
                if (dist <= ownUnit.visionRadius)
                {
                    return true;
                }
            }

            foreach (RtsBuilding ownBuilding in RtsGameManager.Instance.AllBuildings)
            {
                if (ownBuilding == null || ownBuilding.IsDead || ownBuilding.ownerPlayerId != viewerPlayerId) continue;
                float dist = Vector3.Distance(
                    new Vector3(ownBuilding.transform.position.x, 0f, ownBuilding.transform.position.z),
                    new Vector3(worldPosition.x, 0f, worldPosition.z));
                if (dist <= ownBuilding.visionRadius)
                {
                    return true;
                }
            }

            return false;
        }

        public List<RtsUnit> GetVisibleEnemyUnitsForPlayer(int viewerPlayerId)
        {
            List<RtsUnit> visibleEnemies = new List<RtsUnit>();
            if (RtsGameManager.Instance == null) return visibleEnemies;

            foreach (RtsUnit unit in RtsGameManager.Instance.AllUnits)
            {
                if (unit == null || unit.IsDead || unit.ownerPlayerId == viewerPlayerId) continue;
                if (IsPositionVisibleToPlayer(viewerPlayerId, unit.transform.position))
                {
                    visibleEnemies.Add(unit);
                }
            }

            return visibleEnemies;
        }

        public List<RtsBuilding> GetVisibleEnemyBuildingsForPlayer(int viewerPlayerId)
        {
            List<RtsBuilding> visibleBuildings = new List<RtsBuilding>();
            if (RtsGameManager.Instance == null) return visibleBuildings;

            foreach (RtsBuilding building in RtsGameManager.Instance.AllBuildings)
            {
                if (building == null || building.IsDead || building.ownerPlayerId == viewerPlayerId) continue;
                if (IsPositionVisibleToPlayer(viewerPlayerId, building.transform.position))
                {
                    visibleBuildings.Add(building);
                }
            }

            return visibleBuildings;
        }
    }
}
