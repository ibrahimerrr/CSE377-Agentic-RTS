using System.Linq;
using CSE377.RTS.Buildings;
using CSE377.RTS.Combat;
using CSE377.RTS.Core;
using CSE377.RTS.Networking;
using CSE377.RTS.Resources;
using CSE377.RTS.Units;
using UnityEngine;

namespace CSE377.RTS.UI
{
    public class RtsHudController : MonoBehaviour
    {
        private GUIStyle _headerStyle;
        private GUIStyle _subStatusStyle;
        private GUIStyle _panelTitleStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _worldLabelStyle;
        private GUIStyle _worldShadowStyle;
        private Texture2D _whiteTex;

        private void EnsureStyles()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }

            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    richText = true,
                    normal = { textColor = Color.white }
                };
            }

            if (_subStatusStyle == null)
            {
                _subStatusStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    richText = true,
                    normal = { textColor = new Color(0.82f, 0.90f, 1.0f) }
                };
            }

            if (_panelTitleStyle == null)
            {
                _panelTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.98f, 0.84f, 0.35f) }
                };
            }

            if (_bodyStyle == null)
            {
                _bodyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    wordWrap = true,
                    richText = true,
                    normal = { textColor = new Color(0.92f, 0.94f, 0.98f) }
                };
            }

            if (_worldLabelStyle == null)
            {
                _worldLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };

                _worldShadowStyle = new GUIStyle(_worldLabelStyle)
                {
                    normal = { textColor = new Color(0f, 0f, 0f, 0.88f) }
                };
            }
        }

        private void DrawStyledPanel(Rect rect, string title, Color bgColor, Color borderColor)
        {
            Color prev = GUI.color;

            // Outer Gold/Slate Border
            GUI.color = borderColor;
            GUI.DrawTexture(rect, _whiteTex);

            // Inner Dark Slate Fill
            Rect inner = new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 4f);
            GUI.color = bgColor;
            GUI.DrawTexture(inner, _whiteTex);

            if (!string.IsNullOrEmpty(title))
            {
                // Header Strip
                Rect headerBar = new Rect(inner.x, inner.y, inner.width, 22f);
                GUI.color = new Color(0.14f, 0.20f, 0.30f, 0.95f);
                GUI.DrawTexture(headerBar, _whiteTex);
                GUI.color = prev;
                GUI.Label(new Rect(inner.x + 8f, inner.y + 2f, inner.width - 16f, 20f), title, _panelTitleStyle);
            }
            else
            {
                GUI.color = prev;
            }
        }

        private void OnGUI()
        {
            if (RtsGameManager.Instance == null) return;
            EnsureStyles();

            DrawWorldLabelsAndHealthBars();
            DrawSelectionBox();
            DrawTopResourceBar();
            DrawRightScenarioPanel();
            DrawBottomCommandPanel();
            DrawMatchOverBanner();
        }

        private void DrawSelectionBox()
        {
            RtsPlayerController pc = RtsPlayerController.Instance;
            if (pc == null || !pc.IsDraggingSelectionBox) return;

            Vector2 s = pc.DragStartScreenPos;
            Vector2 c = pc.DragCurrentScreenPos;
            s.y = Screen.height - s.y;
            c.y = Screen.height - c.y;

            Vector2 min = Vector2.Min(s, c);
            Vector2 size = Vector2.Max(s, c) - min;
            Rect rect = new Rect(min.x, min.y, size.x, size.y);

            Color prev = GUI.color;
            GUI.color = new Color(0.2f, 0.95f, 0.35f, 0.22f);
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = new Color(0.2f, 0.95f, 0.35f, 0.90f);
            GUI.Box(rect, GUIContent.none);
            GUI.color = prev;
        }

        private void DrawShadowedWorldLabel(Rect rect, string text)
        {
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _worldShadowStyle);
            GUI.Label(rect, text, _worldLabelStyle);
        }

        private void DrawWorldLabelsAndHealthBars()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            // Draw Building labels, HP bars, and Production Progress Bars
            foreach (RtsBuilding b in RtsGameManager.Instance.AllBuildings)
            {
                if (b == null || b.IsDead || !b.isVisibleToLocalPlayer) continue;
                Vector3 worldTop = b.transform.position + new Vector3(0f, 3.8f, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldTop);
                if (sp.z <= 0f) continue;

                float guiX = sp.x;
                float guiY = Screen.height - sp.y;

                string queueText = b.ProductionQueue.Count > 0 ? $" [Queue: {b.ProductionQueue.Count}]" : "";
                string label = $"{RtsCatalog.GetBuilding(b.buildingType).displayName}{queueText}";
                DrawShadowedWorldLabel(new Rect(guiX - 90f, guiY - 24f, 180f, 20f), label);

                DrawHealthBar(guiX - 36f, guiY - 5f, 72f, 7f, b.currentHp / b.maxHp, b.ownerPlayerId == 0);

                if (b.ProductionQueue.Count > 0)
                {
                    DrawProgressBar(guiX - 36f, guiY + 4f, 72f, 5f, b.TrainProgress, new Color(0.98f, 0.82f, 0.20f, 0.95f));
                }
            }

            // Draw Unit labels & HP bars
            foreach (RtsUnit u in RtsGameManager.Instance.AllUnits)
            {
                if (u == null || u.IsDead || !u.isVisibleToLocalPlayer) continue;
                Vector3 worldTop = u.transform.position + new Vector3(0f, 2.25f, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldTop);
                if (sp.z <= 0f) continue;

                float guiX = sp.x;
                float guiY = Screen.height - sp.y;

                string carry = u.CarriedAmount > 0 ? $" ({u.CarriedAmount} {u.CarriedType})" : "";
                DrawShadowedWorldLabel(new Rect(guiX - 65f, guiY - 19f, 130f, 18f), $"{u.unitType}{carry}");
                DrawHealthBar(guiX - 22f, guiY - 2f, 44f, 5f, u.currentHp / u.maxHp, u.ownerPlayerId == 0);
            }

            // Draw Resource Node labels
            foreach (ResourceNode r in RtsGameManager.Instance.AllResources)
            {
                if (r == null || r.IsDepleted) continue;
                Vector3 sp = cam.WorldToScreenPoint(r.transform.position + new Vector3(0f, 2.2f, 0f));
                if (sp.z <= 0f || sp.z > 60f) continue;

                float guiX = sp.x;
                float guiY = Screen.height - sp.y;
                DrawShadowedWorldLabel(new Rect(guiX - 50f, guiY - 10f, 100f, 18f), $"{r.resourceType}: {r.remainingAmount}");
            }
        }

        private void DrawHealthBar(float x, float y, float width, float height, float ratio, bool isPlayer1)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.05f, 0.08f, 0.92f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, width + 2f, height + 2f), _whiteTex);

            GUI.color = isPlayer1 ? new Color(0.22f, 0.78f, 1.0f, 0.96f) : new Color(1.0f, 0.28f, 0.24f, 0.96f);
            GUI.DrawTexture(new Rect(x, y, width * Mathf.Clamp01(ratio), height), _whiteTex);
            GUI.color = prev;
        }

        private void DrawProgressBar(float x, float y, float width, float height, float ratio, Color fillColor)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.08f, 0.08f, 0.10f, 0.90f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, width + 2f, height + 2f), _whiteTex);

            GUI.color = fillColor;
            GUI.DrawTexture(new Rect(x, y, width * Mathf.Clamp01(ratio), height), _whiteTex);
            GUI.color = prev;
        }

        private void DrawTopResourceBar()
        {
            int pid = RtsGameManager.Instance.LocalPlayerId;
            PlayerFactionState pState = RtsGameManager.Instance.GetPlayerState(pid);
            if (pState == null) return;

            Color teamBorder = pid == 0 ? new Color(0.25f, 0.62f, 0.98f, 0.95f) : new Color(0.95f, 0.30f, 0.28f, 0.95f);
            DrawStyledPanel(new Rect(0f, 0f, Screen.width, 48f), null, new Color(0.06f, 0.09f, 0.14f, 0.96f), teamBorder);

            string ageName = pState.currentAge == 1 ? "Age I (Dark Age)" : "Age II (Feudal Age)";
            string techs = pState.UnlockedTechs.Count > 0
                ? string.Join(", ", pState.UnlockedTechs.Select(t => t.ToString()))
                : "None";

            string teamColorHex = pid == 0 ? "#4DB8FF" : "#FF5E5E";
            string topText =
                $"  <color={teamColorHex}>[{pState.playerName}]</color>   |   " +
                $"<color=#7CE87C>Wood: {pState.wood}</color>   |   " +
                $"<color=#FF8A8A>Food: {pState.food}</color>   |   " +
                $"<color=#FFD954>Gold: {pState.gold}</color>   |   " +
                $"<color=#99E6FF>Pop: {pState.currentPop}/{pState.maxPop}</color>   |   " +
                $"<color=#FFE082>{ageName}</color>   |   Techs: {techs}";

            GUI.Label(new Rect(10f, 4f, Screen.width - 20f, 22f), topText, _headerStyle);
            GUI.Label(new Rect(14f, 25f, Screen.width - 28f, 20f), $"<b>Commander Feed:</b> {RtsGameManager.Instance.LastStatusNotification}", _subStatusStyle);
        }

        private void DrawRightScenarioPanel()
        {
            float panelWidth = 315f;
            Rect panelRect = new Rect(Screen.width - panelWidth - 10f, 54f, panelWidth, 276f);
            DrawStyledPanel(panelRect, "PHOTON FUSION 2 & TACTICAL CONTROLS",
                new Color(0.07f, 0.10f, 0.16f, 0.94f),
                new Color(0.55f, 0.46f, 0.22f, 0.95f));

            int localPid = RtsGameManager.Instance.LocalPlayerId;
            RtsNetworkManager net = RtsNetworkManager.Instance;
            string roleStr = net != null ? (net.IsHostAuthority ? "HOST (P1)" : "CLIENT (P2)") : "LOCAL";
            string transportStr = net != null ? net.TransportModeLabel : "Offline";
            string statusColor = (net != null && net.IsPeerConnected) ? "#5CFF7A" : "#FFD166";

            GUI.Label(new Rect(panelRect.x + 12f, panelRect.y + 24f, panelWidth - 24f, 46f),
                $"<b>Session:</b> {(net != null ? net.roomName : "Local")} ({roleStr})\n<b>Photon:</b> <color={statusColor}>{transportStr}</color>", _bodyStyle);

            GUI.backgroundColor = new Color(0.25f, 0.52f, 0.85f);
            string switchText = localPid == 0 ? "Switch POV -> Player 2 (Red)" : "Switch POV -> Player 1 (Blue)";
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 72f, panelWidth - 20f, 25f), switchText))
            {
                int nextPid = localPid == 0 ? 1 : 0;
                RtsGameManager.Instance.LocalPlayerId = nextPid;
                RtsPlayerController.Instance?.ClearSelection();
                RtsPlayerController.Instance?.PositionCameraOverBase(nextPid);
                FogOfWarManager.Instance?.RefreshVisualVisibility();
                RtsGameManager.Instance.SetNotification($"Switched local camera & Fog-of-War POV to Player {nextPid + 1}.");
            }

            bool fowOn = FogOfWarManager.Instance != null && FogOfWarManager.Instance.enableFogOfWar;
            GUI.backgroundColor = fowOn ? new Color(0.20f, 0.65f, 0.42f) : new Color(0.75f, 0.45f, 0.20f);
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 100f, panelWidth - 20f, 25f), $"Fog of War: {(fowOn ? "ENABLED (Safe)" : "DISABLED (Debug)")}"))
            {
                if (FogOfWarManager.Instance != null)
                {
                    FogOfWarManager.Instance.enableFogOfWar = !FogOfWarManager.Instance.enableFogOfWar;
                    FogOfWarManager.Instance.RefreshVisualVisibility();
                }
            }

            GUI.backgroundColor = new Color(0.82f, 0.52f, 0.18f);
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 128f, panelWidth - 20f, 26f), "Spawn 4 Enemy Cavalry @ North Gate"))
            {
                if (net != null)
                {
                    net.SendOrExecuteCommand(new RtsNetworkCommand { commandType = "SPAWN_RAID", senderPlayerId = localPid }, out _);
                }
                else
                {
                    RtsGameManager.Instance.SpawnEnemyCavalryRaidAtNorthGate();
                }
            }

            GUI.backgroundColor = new Color(0.22f, 0.62f, 0.82f);
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 157f, panelWidth - 20f, 26f), "Move My Army -> North Gate"))
            {
                if (net != null)
                {
                    net.SendOrExecuteCommand(new RtsNetworkCommand
                    {
                        commandType = "MOVE_ARMY_ZONE",
                        senderPlayerId = localPid,
                        enumValue = (int)MapZone.NorthGate
                    }, out _);
                }
                else
                {
                    RtsGameManager.Instance.TryMoveArmyToZone(localPid, MapZone.NorthGate, out _);
                }
            }

            GUI.backgroundColor = new Color(0.88f, 0.26f, 0.26f);
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 186f, panelWidth - 20f, 28f), "ALL-OUT ATTACK -> Enemy Base!"))
            {
                if (net != null)
                {
                    net.SendOrExecuteCommand(new RtsNetworkCommand
                    {
                        commandType = "ALL_OUT_ATTACK",
                        senderPlayerId = localPid
                    }, out _);
                }
                else
                {
                    RtsGameManager.Instance.TryCommandAllOutAttack(localPid, out _);
                }
            }
            GUI.backgroundColor = Color.white;

            int visibleEnemyCount = FogOfWarManager.Instance != null
                ? FogOfWarManager.Instance.GetVisibleEnemyUnitsForPlayer(localPid).Count
                : 0;
            GUI.Label(new Rect(panelRect.x + 12f, panelRect.y + 218f, panelWidth - 24f, 44f),
                $"<b>Visible Enemy Units (FoW):</b> {visibleEnemyCount}\n<b>Sync Packets Sent/Recv:</b> {(net != null ? $"{net.PacketsSent}/{net.PacketsReceived}" : "0/0")}", _bodyStyle);
        }

        private void DrawBottomCommandPanel()
        {
            float panelHeight = 148f;
            Rect barRect = new Rect(0f, Screen.height - panelHeight, Screen.width, panelHeight);
            DrawStyledPanel(barRect, null, new Color(0.05f, 0.07f, 0.11f, 0.96f), new Color(0.50f, 0.42f, 0.20f, 0.95f));

            int pid = RtsGameManager.Instance.LocalPlayerId;
            RtsPlayerController pc = RtsPlayerController.Instance;
            RtsNetworkManager net = RtsNetworkManager.Instance;

            Color cardBg = new Color(0.09f, 0.12f, 0.19f, 0.96f);
            Color cardBorder = new Color(0.35f, 0.42f, 0.56f, 0.90f);

            // 1. Selection Info Box (Left)
            Rect selRect = new Rect(10f, barRect.y + 8f, 240f, panelHeight - 16f);
            DrawStyledPanel(selRect, "SELECTED ENTITIES", cardBg, cardBorder);

            if (pc != null && pc.SelectedUnits.Count > 0)
            {
                var groups = pc.SelectedUnits.GroupBy(u => u.unitType).Select(g => $"• <b>{g.Count()}x {g.Key}</b>");
                string summary = string.Join("\n", groups);
                GUI.Label(new Rect(selRect.x + 10f, selRect.y + 28f, selRect.width - 20f, 98f),
                    $"<b>Units Selected ({pc.SelectedUnits.Count}):</b>\n{summary}\n<i>Right-click to Move/Gather/Attack</i>", _bodyStyle);
            }
            else if (pc != null && pc.SelectedBuilding != null)
            {
                RtsBuilding b = pc.SelectedBuilding;
                BuildingStatsDef bDef = RtsCatalog.GetBuilding(b.buildingType);
                GUI.Label(new Rect(selRect.x + 10f, selRect.y + 28f, selRect.width - 20f, 98f),
                    $"<b>{bDef.displayName}</b>\nHP: {b.currentHp:F0} / {b.maxHp:F0}\nQueue: {b.ProductionQueue.Count} unit(s)\nProgress: {(b.TrainProgress * 100f):F0}%", _bodyStyle);
            }
            else
            {
                GUI.Label(new Rect(selRect.x + 10f, selRect.y + 28f, selRect.width - 20f, 98f),
                    "<i>No unit/building selected.</i>\nLeft-click or drag box to select.\nRight-click to issue orders.", _bodyStyle);
            }

            // 2. Train Units Box (Center-Left)
            Rect trainRect = new Rect(260f, barRect.y + 8f, 430f, panelHeight - 16f);
            DrawStyledPanel(trainRect, "TRAIN UNITS (PRODUCTION QUEUE)", cardBg, cardBorder);

            UnitType[] trainTypes =
            {
                UnitType.Worker, UnitType.Spearman, UnitType.Archer,
                UnitType.Swordsman, UnitType.Cavalry, UnitType.HeavyKnight
            };

            GUI.backgroundColor = new Color(0.20f, 0.56f, 0.86f);
            for (int i = 0; i < trainTypes.Length; i++)
            {
                UnitType ut = trainTypes[i];
                UnitStatsDef def = RtsCatalog.GetUnit(ut);
                int row = i / 3;
                int col = i % 3;
                Rect btnRect = new Rect(trainRect.x + 10f + col * 138f, trainRect.y + 28f + row * 48f, 132f, 42f);

                if (GUI.Button(btnRect, $"{def.displayName}\n({def.cost})"))
                {
                    if (net != null)
                    {
                        net.SendOrExecuteCommand(new RtsNetworkCommand
                        {
                            commandType = "TRAIN_UNIT",
                            senderPlayerId = pid,
                            enumValue = (int)ut,
                            count = 1
                        }, out _);
                    }
                    else
                    {
                        RtsGameManager.Instance.TryTrainUnit(pid, ut, 1, out _);
                    }
                }
            }

            // 3. Construct Buildings Box (Center-Right)
            Rect buildRect = new Rect(700f, barRect.y + 8f, 260f, panelHeight - 16f);
            DrawStyledPanel(buildRect, "CONSTRUCT BUILDINGS", cardBg, cardBorder);

            GUI.backgroundColor = new Color(0.25f, 0.68f, 0.42f);
            BuildingType[] buildTypes = { BuildingType.Barracks, BuildingType.ArcheryRange, BuildingType.Stable };
            for (int i = 0; i < buildTypes.Length; i++)
            {
                BuildingType bt = buildTypes[i];
                BuildingStatsDef def = RtsCatalog.GetBuilding(bt);
                Rect btnRect = new Rect(buildRect.x + 10f, buildRect.y + 28f + i * 33f, 240f, 29f);
                if (GUI.Button(btnRect, $"Build {def.displayName} ({def.cost})"))
                {
                    if (net != null)
                    {
                        net.SendOrExecuteCommand(new RtsNetworkCommand
                        {
                            commandType = "BUILD",
                            senderPlayerId = pid,
                            enumValue = (int)bt
                        }, out _);
                    }
                    else
                    {
                        RtsGameManager.Instance.TryConstructBuilding(pid, bt, out _);
                    }
                }
            }

            // 4. Research Technologies Box (Right)
            float techX = 970f;
            float techWidth = Mathf.Max(290f, Screen.width - techX - 10f);
            Rect techRect = new Rect(techX, barRect.y + 8f, techWidth, panelHeight - 16f);
            DrawStyledPanel(techRect, "TECHNOLOGY & AGE UPGRADES", cardBg, cardBorder);

            TechType[] techTypes = { TechType.Age2, TechType.IronWeapons, TechType.Fletching, TechType.ScaleArmor };
            PlayerFactionState pState = RtsGameManager.Instance.GetPlayerState(pid);

            for (int i = 0; i < techTypes.Length; i++)
            {
                TechType tt = techTypes[i];
                TechStatsDef def = RtsCatalog.GetTech(tt);
                int row = i / 2;
                int col = i % 2;
                float btnW = (techWidth - 28f) * 0.5f;
                Rect btnRect = new Rect(techRect.x + 10f + col * (btnW + 8f), techRect.y + 28f + row * 48f, btnW, 42f);

                bool unlocked = pState != null && pState.HasTech(tt);
                GUI.enabled = !unlocked;
                GUI.backgroundColor = unlocked ? new Color(0.25f, 0.30f, 0.25f) : new Color(0.82f, 0.62f, 0.18f);
                string label = unlocked ? $"{def.displayName}\n[UNLOCKED]" : $"{def.displayName}\n({def.cost})";
                if (GUI.Button(btnRect, label))
                {
                    if (net != null)
                    {
                        net.SendOrExecuteCommand(new RtsNetworkCommand
                        {
                            commandType = "RESEARCH",
                            senderPlayerId = pid,
                            enumValue = (int)tt
                        }, out _);
                    }
                    else
                    {
                        RtsGameManager.Instance.TryResearchTech(pid, tt, out _);
                    }
                }
                GUI.enabled = true;
            }
            GUI.backgroundColor = Color.white;
        }

        private void DrawMatchOverBanner()
        {
            if (!RtsGameManager.Instance.IsMatchOver) return;

            Rect banner = new Rect(Screen.width * 0.5f - 280f, Screen.height * 0.5f - 65f, 560f, 130f);
            DrawStyledPanel(banner, "VICTORY / MATCH COMPLETED",
                new Color(0.06f, 0.12f, 0.20f, 0.98f),
                new Color(1.0f, 0.84f, 0.22f, 1.0f));
            GUI.Label(new Rect(banner.x + 24f, banner.y + 42f, banner.width - 48f, 60f),
                RtsGameManager.Instance.MatchResultMessage, _headerStyle);
        }
    }
}
