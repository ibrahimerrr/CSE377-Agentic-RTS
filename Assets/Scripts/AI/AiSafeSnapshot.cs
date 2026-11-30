using System;
using System.Collections.Generic;
using System.Linq;
using CSE377.RTS.Buildings;
using CSE377.RTS.Combat;
using CSE377.RTS.Core;
using CSE377.RTS.Units;
using UnityEngine;

namespace CSE377.RTS.AI
{
    [Serializable]
    public class AiResourceSummaryDto
    {
        public int wood;
        public int food;
        public int gold;
        public int population;
        public int population_cap;
    }

    [Serializable]
    public class AiUnitGroupDto
    {
        public string unit_type;
        public int count;
        public string zone;
    }

    [Serializable]
    public class AiBuildingSummaryDto
    {
        public string building_type;
        public int hp;
        public int max_hp;
        public string zone;
        public int queue_count;
    }

    [Serializable]
    public class AiVisibleEnemyGroupDto
    {
        public string unit_type;
        public int count;
        public string zone;
        public float approx_hp_ratio;
    }

    [Serializable]
    public class AiEventDto
    {
        public string event_type;
        public string zone;
        public string message;
        public float timestamp;
        public float seconds_ago;
    }

    [Serializable]
    public class AiSemanticStateDto
    {
        public string phase;
        public int my_military_count;
        public int visible_enemy_military_count;
        public int visible_enemy_workers;
        public string army_ratio;
        public string resource_surplus;
        public bool population_at_cap;
        public bool enemy_town_center_visible;
        public float enemy_town_center_hp_ratio;
    }

    [Serializable]
    public class AiSafeSnapshotDto
    {
        public string session_id;
        public int player_id;
        public string player_name;
        public int current_age;
        public bool visibility_filtered = true;
        public AiResourceSummaryDto resources;
        public AiSemanticStateDto semantic_state = new AiSemanticStateDto();
        public List<AiUnitGroupDto> own_units = new List<AiUnitGroupDto>();
        public List<AiBuildingSummaryDto> own_buildings = new List<AiBuildingSummaryDto>();
        public List<string> unlocked_technologies = new List<string>();
        public List<AiVisibleEnemyGroupDto> visible_enemies = new List<AiVisibleEnemyGroupDto>();
        public List<AiBuildingSummaryDto> visible_enemy_buildings = new List<AiBuildingSummaryDto>();
        public List<AiEventDto> recent_events = new List<AiEventDto>();
    }

    [Serializable]
    public class AiActionItemDto
    {
        public string action_type;
        public string unit_type;
        public string building_type;
        public string tech_type;
        public int count;
        public string target_zone;
        public string reason;
    }

    [Serializable]
    public class AiActionPlanDto
    {
        public string summary;
        public float confidence;
        public List<AiActionItemDto> actions = new List<AiActionItemDto>();
    }

    [Serializable]
    public class AiToolCallDto
    {
        public string tool;
        public float duration_ms;
        public string status;
        public string summary;
    }

    [Serializable]
    public class AiRetrievedSourceDto
    {
        public string source_id;
        public string category;
        public string title;
        public float score;
    }

    [Serializable]
    public class AiPlanCostDto
    {
        public int wood;
        public int food;
        public int gold;
        public int population;
    }

    [Serializable]
    public class AiAskRequestDto
    {
        public string session_id;
        public string prompt;
        public string model = "qwen2.5:7b";
        public AiSafeSnapshotDto snapshot;
    }

    [Serializable]
    public class AiAskResponseDto
    {
        public string session_id;
        public string prompt;
        public string intent;
        public string model;
        public bool ollama_connected;
        public bool security_alert;
        public bool visibility_filtered;
        public bool schema_valid;
        public List<string> validation_errors = new List<string>();
        public float latency_ms;
        public int tool_call_count;
        public List<AiToolCallDto> tool_calls = new List<AiToolCallDto>();
        public List<AiRetrievedSourceDto> retrieved_sources = new List<AiRetrievedSourceDto>();
        public AiPlanCostDto plan_total_cost = new AiPlanCostDto();
        public AiActionPlanDto action_plan = new AiActionPlanDto();
    }

    /// <summary>
    /// Builds a strict Fog-of-War filtered snapshot for the local player's AI Strategic Commander.
    /// Hidden enemy units, hidden enemy buildings, and opponent resource stockpiles are NEVER included.
    /// </summary>
    public static class AiSafeSnapshotBuilder
    {
        public static AiSafeSnapshotDto CaptureForLocalPlayer()
        {
            if (RtsGameManager.Instance == null)
            {
                return new AiSafeSnapshotDto { session_id = "player_1", visibility_filtered = true };
            }

            int localPlayerId = RtsGameManager.Instance.LocalPlayerId;
            return CaptureForPlayer(localPlayerId);
        }

        public static AiSafeSnapshotDto CaptureForPlayer(int viewerPlayerId)
        {
            RtsGameManager gm = RtsGameManager.Instance;
            PlayerFactionState pState = gm != null ? gm.GetPlayerState(viewerPlayerId) : null;

            string sessionId = viewerPlayerId == 1 ? "player_2" : "player_1";
            AiSafeSnapshotDto dto = new AiSafeSnapshotDto
            {
                session_id = sessionId,
                player_id = viewerPlayerId,
                player_name = pState != null ? pState.playerName : $"Player {viewerPlayerId + 1}",
                current_age = pState != null ? pState.currentAge : 1,
                visibility_filtered = true,
                resources = new AiResourceSummaryDto
                {
                    wood = pState != null ? pState.wood : 0,
                    food = pState != null ? pState.food : 0,
                    gold = pState != null ? pState.gold : 0,
                    population = pState != null ? pState.currentPop : 0,
                    population_cap = pState != null ? pState.maxPop : 15
                }
            };

            if (gm == null) return dto;

            // 1. Own units grouped by (UnitType, MapZone)
            var ownUnitGroups = gm.AllUnits
                .Where(u => u != null && !u.IsDead && u.ownerPlayerId == viewerPlayerId)
                .GroupBy(u => new
                {
                    Type = u.unitType.ToString(),
                    Zone = gm.GetNearestZone(u.transform.position).ToString()
                });

            foreach (var grp in ownUnitGroups)
            {
                dto.own_units.Add(new AiUnitGroupDto
                {
                    unit_type = grp.Key.Type,
                    zone = grp.Key.Zone,
                    count = grp.Count()
                });
            }

            // 2. Own buildings
            foreach (RtsBuilding b in gm.AllBuildings)
            {
                if (b == null || b.IsDead || b.ownerPlayerId != viewerPlayerId) continue;
                dto.own_buildings.Add(new AiBuildingSummaryDto
                {
                    building_type = b.buildingType.ToString(),
                    hp = Mathf.RoundToInt(b.currentHp),
                    max_hp = Mathf.RoundToInt(b.maxHp),
                    zone = b.mapZone.ToString(),
                    queue_count = b.ProductionQueue != null ? b.ProductionQueue.Count : 0
                });
            }

            // 3. Unlocked technologies
            if (pState != null)
            {
                foreach (TechType tech in pState.UnlockedTechs)
                {
                    dto.unlocked_technologies.Add(tech.ToString());
                }

                // 4. Recent tactical/economic events for this player only
                foreach (GameEventRecord ev in pState.RecentEvents)
                {
                    dto.recent_events.Add(new AiEventDto
                    {
                        event_type = ev.eventType,
                        zone = ev.zone,
                        message = ev.message,
                        timestamp = Mathf.Round(ev.timestamp * 10f) / 10f,
                        seconds_ago = Mathf.Max(0f, Mathf.Round((Time.time - ev.timestamp) * 10f) / 10f)
                    });
                }
            }

            // 5. Fog-of-War Filtered Enemy Units & Buildings ONLY
            List<RtsUnit> visibleEnemyUnits = FogOfWarManager.Instance != null
                ? FogOfWarManager.Instance.GetVisibleEnemyUnitsForPlayer(viewerPlayerId)
                : new List<RtsUnit>();

            var enemyGroups = visibleEnemyUnits
                .Where(u => u != null && !u.IsDead)
                .GroupBy(u => new
                {
                    Type = u.unitType.ToString(),
                    Zone = gm.GetNearestZone(u.transform.position).ToString()
                });

            foreach (var grp in enemyGroups)
            {
                float avgHpRatio = grp.Average(u => u.maxHp > 0f ? u.currentHp / u.maxHp : 1f);
                dto.visible_enemies.Add(new AiVisibleEnemyGroupDto
                {
                    unit_type = grp.Key.Type,
                    zone = grp.Key.Zone,
                    count = grp.Count(),
                    approx_hp_ratio = Mathf.Round(avgHpRatio * 100f) / 100f
                });
            }

            List<RtsBuilding> visibleEnemyBuildings = FogOfWarManager.Instance != null
                ? FogOfWarManager.Instance.GetVisibleEnemyBuildingsForPlayer(viewerPlayerId)
                : new List<RtsBuilding>();

            foreach (RtsBuilding eb in visibleEnemyBuildings)
            {
                if (eb == null || eb.IsDead) continue;
                dto.visible_enemy_buildings.Add(new AiBuildingSummaryDto
                {
                    building_type = eb.buildingType.ToString(),
                    hp = Mathf.RoundToInt(eb.currentHp),
                    max_hp = Mathf.RoundToInt(eb.maxHp),
                    zone = eb.mapZone.ToString(),
                    queue_count = 0
                });
            }

            // 6. Derived Semantic State & Game Phase (strictly from allowed & visible data)
            int myMilitary = dto.own_units.Where(u => u.unit_type != "Worker").Sum(u => u.count);
            int myWorkers = dto.own_units.Where(u => u.unit_type == "Worker").Sum(u => u.count);
            int visEnemyMilitary = dto.visible_enemies.Where(e => e.unit_type != "Worker").Sum(e => e.count);
            int visEnemyWorkers = dto.visible_enemies.Where(e => e.unit_type == "Worker").Sum(e => e.count);

            AiBuildingSummaryDto visEnemyTc = dto.visible_enemy_buildings.FirstOrDefault(b => b.building_type == "TownCenter");
            bool recentUnderAttack = dto.recent_events.Any(e => e.event_type == "UNDER_ATTACK" && e.seconds_ago <= 20f);
            bool recentEnemyArmyDestroyed = dto.recent_events.Any(e => e.event_type == "ENEMY_ARMY_DESTROYED" && e.seconds_ago <= 45f);

            string computedPhase;
            if (visEnemyMilitary > 0 && (recentUnderAttack || visEnemyMilitary >= myMilitary))
            {
                computedPhase = "UNDER_ATTACK";
            }
            else if (visEnemyMilitary == 0 && myMilitary >= 4 && (recentEnemyArmyDestroyed || visEnemyTc != null))
            {
                computedPhase = "ENEMY_ARMY_DESTROYED";
            }
            else if (myMilitary >= visEnemyMilitary + 4 && myMilitary >= 6)
            {
                computedPhase = "ARMY_ADVANTAGE";
            }
            else if (myWorkers <= 3 && visEnemyMilitary == 0 && dto.resources.food >= 100)
            {
                computedPhase = "EARLY_ECONOMY";
            }
            else if (dto.resources.food >= 250 && dto.resources.gold >= 120 && dto.current_age == 1)
            {
                computedPhase = "TECH_UPGRADE_WINDOW";
            }
            else
            {
                computedPhase = "BALANCED_BUILDUP";
            }

            string surplus = "BALANCED";
            if (dto.resources.wood >= dto.resources.food + 140 && dto.resources.wood >= dto.resources.gold + 140) surplus = "WOOD";
            else if (dto.resources.food >= dto.resources.wood + 140 && dto.resources.food >= dto.resources.gold + 140) surplus = "FOOD";
            else if (dto.resources.gold >= dto.resources.food + 140 && dto.resources.gold >= dto.resources.wood + 140) surplus = "GOLD";

            dto.semantic_state = new AiSemanticStateDto
            {
                phase = computedPhase,
                my_military_count = myMilitary,
                visible_enemy_military_count = visEnemyMilitary,
                visible_enemy_workers = visEnemyWorkers,
                army_ratio = $"{myMilitary}:{visEnemyMilitary}",
                resource_surplus = surplus,
                population_at_cap = dto.resources.population >= dto.resources.population_cap,
                enemy_town_center_visible = visEnemyTc != null,
                enemy_town_center_hp_ratio = visEnemyTc != null && visEnemyTc.max_hp > 0
                    ? Mathf.Round((visEnemyTc.hp / (float)visEnemyTc.max_hp) * 100f) / 100f
                    : -1f
            };

            return dto;
        }
    }
}
