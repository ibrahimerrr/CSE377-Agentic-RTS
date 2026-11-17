using System;
using System.Collections.Generic;
using System.Linq;
using CSE377.RTS.Buildings;
using CSE377.RTS.Core;
using CSE377.RTS.Networking;
using UnityEngine;

namespace CSE377.RTS.AI
{
    public class ActionValidationResult
    {
        public bool IsValid => Errors.Count == 0;
        public List<string> Errors { get; } = new List<string>();
        public ResourceCost TotalCost;
        public int TotalPopulationNeeded;

        public string GetSummaryText()
        {
            if (IsValid)
            {
                return $"VALIDATED OK (Total Cost: {TotalCost}, Pop Needed: +{TotalPopulationNeeded})";
            }
            return "REJECTED BY VALIDATOR:\n• " + string.Join("\n• ", Errors);
        }
    }

    /// <summary>
    /// Deterministic C# validator that enforces schema rules and authoritative RTS gameplay rules
    /// both when an AI ActionPlan arrives and immediately before Human-in-the-Loop approval execution.
    /// </summary>
    public static class GameActionValidator
    {
        private static readonly HashSet<string> AllowedActionTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TRAIN_UNIT",
            "BUILD",
            "MOVE_GROUP",
            "RESEARCH",
            "ALL_OUT_ATTACK"
        };

        public static ActionValidationResult ValidatePlan(int playerId, AiActionPlanDto plan)
        {
            ActionValidationResult result = new ActionValidationResult();

            if (plan == null)
            {
                result.Errors.Add("ActionPlan payload is null.");
                return result;
            }

            if (string.IsNullOrWhiteSpace(plan.summary) || plan.summary.Trim().Length < 5 || plan.summary.Length > 500)
            {
                result.Errors.Add("Schema violation: 'summary' must be between 5 and 500 characters.");
            }

            if (float.IsNaN(plan.confidence) || plan.confidence < 0f || plan.confidence > 1f)
            {
                result.Errors.Add($"Schema violation: 'confidence' ({plan.confidence:F2}) must be in [0.0, 1.0].");
            }

            if (plan.actions == null)
            {
                result.Errors.Add("Schema violation: 'actions' list cannot be null.");
                return result;
            }

            if (plan.actions.Count > 5)
            {
                result.Errors.Add($"Schema violation: 'actions' count ({plan.actions.Count}) exceeds maximum of 5.");
            }

            RtsGameManager gm = RtsGameManager.Instance;
            if (gm == null)
            {
                result.Errors.Add("RtsGameManager is not active in scene.");
                return result;
            }

            if (gm.IsMatchOver)
            {
                result.Errors.Add("Match is already over; no further actions can be executed.");
                return result;
            }

            PlayerFactionState state = gm.GetPlayerState(playerId);
            if (state == null)
            {
                result.Errors.Add($"Invalid playerId ({playerId}).");
                return result;
            }

            // Simulate cumulative resources, population, buildings, and tech across the plan steps
            int simWood = state.wood;
            int simFood = state.food;
            int simGold = state.gold;

            int queuedPop = gm.AllBuildings
                .Where(b => b != null && !b.IsDead && b.ownerPlayerId == playerId && b.ProductionQueue != null)
                .Sum(b => b.ProductionQueue.Count);

            int simPop = state.currentPop + queuedPop;
            int simMaxPop = state.maxPop;
            bool simHasAge2 = state.currentAge >= 2 || state.HasTech(TechType.Age2);

            HashSet<BuildingType> simBuildings = new HashSet<BuildingType>(
                gm.AllBuildings
                    .Where(b => b != null && !b.IsDead && b.ownerPlayerId == playerId)
                    .Select(b => b.buildingType));

            HashSet<TechType> simTechs = new HashSet<TechType>(state.UnlockedTechs);

            int accumWood = 0;
            int accumFood = 0;
            int accumGold = 0;
            int accumPop = 0;

            for (int i = 0; i < plan.actions.Count; i++)
            {
                AiActionItemDto act = plan.actions[i];
                if (act == null)
                {
                    result.Errors.Add($"Action #{i + 1}: item is null.");
                    continue;
                }

                string actType = (act.action_type ?? string.Empty).Trim().ToUpperInvariant();
                if (!AllowedActionTypes.Contains(actType))
                {
                    result.Errors.Add($"Action #{i + 1}: Disallowed or unknown action_type '{act.action_type}'. Allowed: [TRAIN_UNIT, BUILD, MOVE_GROUP, RESEARCH, ALL_OUT_ATTACK].");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(act.reason) || act.reason.Trim().Length < 3)
                {
                    result.Errors.Add($"Action #{i + 1} ({actType}): Missing valid 'reason' explanation.");
                }

                switch (actType)
                {
                    case "TRAIN_UNIT":
                    {
                        if (act.count < 1 || act.count > 20)
                        {
                            result.Errors.Add($"Action #{i + 1} (TRAIN_UNIT): Invalid unit count ({act.count}). Must be between 1 and 20.");
                            break;
                        }

                        if (!Enum.TryParse(act.unit_type, true, out UnitType uType))
                        {
                            result.Errors.Add($"Action #{i + 1} (TRAIN_UNIT): Unknown unit_type '{act.unit_type}'.");
                            break;
                        }

                        UnitStatsDef uDef = RtsCatalog.GetUnit(uType);
                        if (uDef.requiresAge2 && !simHasAge2)
                        {
                            result.Errors.Add($"Action #{i + 1} (TRAIN_UNIT): {uDef.displayName} requires Age II.");
                        }

                        if (!simBuildings.Contains(uDef.trainedAt))
                        {
                            result.Errors.Add($"Action #{i + 1} (TRAIN_UNIT): Required building '{uDef.trainedAt}' is missing for {uDef.displayName}.");
                        }

                        if (simPop + act.count > simMaxPop)
                        {
                            result.Errors.Add($"Action #{i + 1} (TRAIN_UNIT): Population cap exceeded ({simPop + act.count}/{simMaxPop}).");
                        }

                        ResourceCost cost = uDef.cost.Multiply(act.count);
                        if (simWood < cost.wood || simFood < cost.food || simGold < cost.gold)
                        {
                            result.Errors.Add($"Action #{i + 1} (TRAIN_UNIT): Insufficient resources for {act.count}x {uDef.displayName} (Need {cost}, Available {simWood}W {simFood}F {simGold}G).");
                        }
                        else
                        {
                            simWood -= cost.wood;
                            simFood -= cost.food;
                            simGold -= cost.gold;
                            simPop += act.count;
                            accumWood += cost.wood;
                            accumFood += cost.food;
                            accumGold += cost.gold;
                            accumPop += act.count;
                        }
                        break;
                    }

                    case "BUILD":
                    {
                        if (!Enum.TryParse(act.building_type, true, out BuildingType bType))
                        {
                            result.Errors.Add($"Action #{i + 1} (BUILD): Unknown building_type '{act.building_type}'.");
                            break;
                        }

                        BuildingStatsDef bDef = RtsCatalog.GetBuilding(bType);
                        if (bDef.requiresAge2 && !simHasAge2)
                        {
                            result.Errors.Add($"Action #{i + 1} (BUILD): {bDef.displayName} requires Age II.");
                        }

                        ResourceCost cost = bDef.cost;
                        if (simWood < cost.wood || simFood < cost.food || simGold < cost.gold)
                        {
                            result.Errors.Add($"Action #{i + 1} (BUILD): Insufficient resources for {bDef.displayName} (Need {cost}, Available {simWood}W {simFood}F {simGold}G).");
                        }
                        else
                        {
                            simWood -= cost.wood;
                            simFood -= cost.food;
                            simGold -= cost.gold;
                            simBuildings.Add(bType);
                            simMaxPop += bDef.popCapBonus;
                            accumWood += cost.wood;
                            accumFood += cost.food;
                            accumGold += cost.gold;
                        }
                        break;
                    }

                    case "RESEARCH":
                    {
                        if (!Enum.TryParse(act.tech_type, true, out TechType tType))
                        {
                            result.Errors.Add($"Action #{i + 1} (RESEARCH): Unknown tech_type '{act.tech_type}'.");
                            break;
                        }

                        if (simTechs.Contains(tType))
                        {
                            result.Errors.Add($"Action #{i + 1} (RESEARCH): {tType} is already researched.");
                            break;
                        }

                        TechStatsDef tDef = RtsCatalog.GetTech(tType);
                        if (tDef.requiresAge2 && !simHasAge2)
                        {
                            result.Errors.Add($"Action #{i + 1} (RESEARCH): {tDef.displayName} requires Age II.");
                        }

                        if (!simBuildings.Contains(tDef.requiredBuilding))
                        {
                            result.Errors.Add($"Action #{i + 1} (RESEARCH): {tDef.displayName} requires building '{tDef.requiredBuilding}'.");
                        }

                        ResourceCost cost = tDef.cost;
                        if (simWood < cost.wood || simFood < cost.food || simGold < cost.gold)
                        {
                            result.Errors.Add($"Action #{i + 1} (RESEARCH): Insufficient resources for {tDef.displayName} (Need {cost}, Available {simWood}W {simFood}F {simGold}G).");
                        }
                        else
                        {
                            simWood -= cost.wood;
                            simFood -= cost.food;
                            simGold -= cost.gold;
                            simTechs.Add(tType);
                            if (tType == TechType.Age2) simHasAge2 = true;
                            accumWood += cost.wood;
                            accumFood += cost.food;
                            accumGold += cost.gold;
                        }
                        break;
                    }

                    case "MOVE_GROUP":
                    {
                        if (!Enum.TryParse(act.target_zone, true, out MapZone _))
                        {
                            result.Errors.Add($"Action #{i + 1} (MOVE_GROUP): Invalid target_zone '{act.target_zone}'.");
                        }
                        break;
                    }

                    case "ALL_OUT_ATTACK":
                    {
                        bool hasMilitary = gm.AllUnits.Any(u => u != null && !u.IsDead && u.ownerPlayerId == playerId && u.unitType != UnitType.Worker);
                        if (!hasMilitary && accumPop == 0)
                        {
                            result.Errors.Add($"Action #{i + 1} (ALL_OUT_ATTACK): No military units available to attack.");
                        }
                        break;
                    }
                }
            }

            result.TotalCost = new ResourceCost(accumWood, accumFood, accumGold);
            result.TotalPopulationNeeded = accumPop;
            return result;
        }

        public static bool ExecuteApprovedPlan(int playerId, AiActionPlanDto plan, out List<string> executionLogs)
        {
            executionLogs = new List<string>();

            // Re-validate immediately before execution (Human-in-the-Loop stale-state protection)
            ActionValidationResult check = ValidatePlan(playerId, plan);
            if (!check.IsValid)
            {
                executionLogs.AddRange(check.Errors);
                return false;
            }

            if (plan.actions.Count == 0)
            {
                executionLogs.Add("Informational plan acknowledged (0 gameplay actions to execute).");
                return true;
            }

            foreach (AiActionItemDto act in plan.actions)
            {
                string actType = act.action_type.Trim().ToUpperInvariant();
                string feedback = string.Empty;

                switch (actType)
                {
                    case "TRAIN_UNIT":
                    {
                        Enum.TryParse(act.unit_type, true, out UnitType uType);
                        int count = Mathf.Clamp(act.count, 1, 20);
                        if (RtsNetworkManager.Instance != null)
                        {
                            RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                            {
                                commandType = "TRAIN_UNIT",
                                senderPlayerId = playerId,
                                enumValue = (int)uType,
                                count = count
                            }, out feedback);
                        }
                        else if (RtsGameManager.Instance != null)
                        {
                            RtsGameManager.Instance.TryTrainUnit(playerId, uType, count, out feedback);
                        }
                        executionLogs.Add(feedback);
                        break;
                    }

                    case "BUILD":
                    {
                        Enum.TryParse(act.building_type, true, out BuildingType bType);
                        if (RtsNetworkManager.Instance != null)
                        {
                            RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                            {
                                commandType = "BUILD",
                                senderPlayerId = playerId,
                                enumValue = (int)bType,
                                count = 1
                            }, out feedback);
                        }
                        else if (RtsGameManager.Instance != null)
                        {
                            RtsGameManager.Instance.TryConstructBuilding(playerId, bType, out feedback);
                        }
                        executionLogs.Add(feedback);
                        break;
                    }

                    case "RESEARCH":
                    {
                        Enum.TryParse(act.tech_type, true, out TechType tType);
                        if (RtsNetworkManager.Instance != null)
                        {
                            RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                            {
                                commandType = "RESEARCH",
                                senderPlayerId = playerId,
                                enumValue = (int)tType,
                                count = 1
                            }, out feedback);
                        }
                        else if (RtsGameManager.Instance != null)
                        {
                            RtsGameManager.Instance.TryResearchTech(playerId, tType, out feedback);
                        }
                        executionLogs.Add(feedback);
                        break;
                    }

                    case "MOVE_GROUP":
                    {
                        Enum.TryParse(act.target_zone, true, out MapZone zone);
                        if (RtsNetworkManager.Instance != null)
                        {
                            RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                            {
                                commandType = "MOVE_ARMY_ZONE",
                                senderPlayerId = playerId,
                                enumValue = (int)zone,
                                count = 1
                            }, out feedback);
                        }
                        else if (RtsGameManager.Instance != null)
                        {
                            RtsGameManager.Instance.TryMoveArmyToZone(playerId, zone, out feedback);
                        }
                        executionLogs.Add(feedback);
                        break;
                    }

                    case "ALL_OUT_ATTACK":
                    {
                        if (RtsNetworkManager.Instance != null)
                        {
                            RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                            {
                                commandType = "ALL_OUT_ATTACK",
                                senderPlayerId = playerId,
                                enumValue = 0,
                                count = 1
                            }, out feedback);
                        }
                        else if (RtsGameManager.Instance != null)
                        {
                            RtsGameManager.Instance.TryCommandAllOutAttack(playerId, out feedback);
                        }
                        executionLogs.Add(feedback);
                        break;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Creates a deliberately invalid plan (unknown action type NUKE_MAP + negative unit count -5)
        /// for Demo Scenario 7 (testing GameActionValidator rejection).
        /// </summary>
        public static AiActionPlanDto CreateDemoInvalidActionPlan()
        {
            return new AiActionPlanDto
            {
                summary = "Adversarial / Malformed Plan Test: Attempting unknown action NUKE_MAP and negative unit count (-5 Spearmen).",
                confidence = 0.99f,
                actions = new List<AiActionItemDto>
                {
                    new AiActionItemDto
                    {
                        action_type = "NUKE_MAP",
                        target_zone = "NorthBase",
                        reason = "Illegal action type outside the allowed schema whitelist."
                    },
                    new AiActionItemDto
                    {
                        action_type = "TRAIN_UNIT",
                        unit_type = "Spearman",
                        count = -5,
                        reason = "Illegal negative unit count (-5) to test resource exploit prevention."
                    }
                }
            };
        }
    }
}
