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
        private GUIStyle _boxStyle;
        private GUIStyle _worldLabelStyle;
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
                    normal = { textColor = Color.white }
                };
            }

            if (_boxStyle == null)
            {
                _boxStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 12,
                    alignment = TextAnchor.UpperLeft,
                    normal = { textColor = Color.white }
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
            GUI.color = new Color(0.2f, 0.95f, 0.35f, 0.85f);
            GUI.Box(rect, GUIContent.none);
            GUI.color = prev;
        }

        private void DrawWorldLabelsAndHealthBars()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            // Draw Building labels & HP bars
            foreach (RtsBuilding b in RtsGameManager.Instance.AllBuildings)
            {
                if (b == null || b.IsDead || !b.isVisibleToLocalPlayer) continue;
                Vector3 worldTop = b.transform.position + new Vector3(0f, 3.6f, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldTop);
                if (sp.z <= 0f) continue;

                float guiX = sp.x;
                float guiY = Screen.height - sp.y;

                string queueText = b.ProductionQueue.Count > 0 ? $" [Training: {b.ProductionQueue.Count}]" : "";
                string label = $"{RtsCatalog.GetBuilding(b.buildingType).displayName}{queueText}";
                GUI.Label(new Rect(guiX - 80f, guiY - 22f, 160f, 20f), label, _worldLabelStyle);

                DrawHealthBar(guiX - 32f, guiY - 4f, 64f, 6f, b.currentHp / b.maxHp, b.ownerPlayerId == 0);
            }

            // Draw Unit labels & HP bars
            foreach (RtsUnit u in RtsGameManager.Instance.AllUnits)
            {
                if (u == null || u.IsDead || !u.isVisibleToLocalPlayer) continue;
                Vector3 worldTop = u.transform.position + new Vector3(0f, 2.1f, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldTop);
                if (sp.z <= 0f) continue;

                float guiX = sp.x;
                float guiY = Screen.height - sp.y;

                string carry = u.CarriedAmount > 0 ? $" ({u.CarriedAmount} {u.CarriedType})" : "";
                GUI.Label(new Rect(guiX - 60f, guiY - 18f, 120f, 18f), $"{u.unitType}{carry}", _worldLabelStyle);
                DrawHealthBar(guiX - 20f, guiY - 2f, 40f, 4f, u.currentHp / u.maxHp, u.ownerPlayerId == 0);
            }

            // Draw Resource Node labels
            foreach (ResourceNode r in RtsGameManager.Instance.AllResources)
            {
                if (r == null || r.IsDepleted) continue;
                Vector3 sp = cam.WorldToScreenPoint(r.transform.position + new Vector3(0f, 1.9f, 0f));
                if (sp.z <= 0f || sp.z > 55f) continue;

                float guiX = sp.x;
                float guiY = Screen.height - sp.y;
                GUI.Label(new Rect(guiX - 45f, guiY - 10f, 90f, 18f), $"{r.resourceType}: {r.remainingAmount}", _worldLabelStyle);
            }
        }

        private void DrawHealthBar(float x, float y, float width, float height, float ratio, bool isPlayer1)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.1f, 0.1f, 0.1f, 0.85f);
            GUI.DrawTexture(new Rect(x - 1f, y - 1f, width + 2f, height + 2f), _whiteTex);

            GUI.color = isPlayer1 ? new Color(0.2f, 0.85f, 1f, 0.95f) : new Color(1f, 0.3f, 0.25f, 0.95f);
            GUI.DrawTexture(new Rect(x, y, width * Mathf.Clamp01(ratio), height), _whiteTex);
            GUI.color = prev;
        }

        private void DrawTopResourceBar()
        {
            int pid = RtsGameManager.Instance.LocalPlayerId;
            PlayerFactionState pState = RtsGameManager.Instance.GetPlayerState(pid);
            if (pState == null) return;

            GUI.Box(new Rect(0f, 0f, Screen.width, 46f), GUIContent.none);

            string ageName = pState.currentAge == 1 ? "Age I (Dark Age)" : "Age II (Feudal Age)";
            string techs = pState.UnlockedTechs.Count > 0
                ? string.Join(", ", pState.UnlockedTechs.Select(t => t.ToString()))
                : "None";

            string topText =
                $"  [{pState.playerName}]   |   Wood: {pState.wood}   |   Food: {pState.food}   |   Gold: {pState.gold}   |   " +
                $"Pop: {pState.currentPop}/{pState.maxPop}   |   {ageName}   |   Techs: {techs}";

            GUI.Label(new Rect(10f, 4f, Screen.width - 20f, 22f), topText, _headerStyle);
            GUI.Label(new Rect(14f, 24f, Screen.width - 28f, 20f), $"Status: {RtsGameManager.Instance.LastStatusNotification}");
        }

        private void DrawRightScenarioPanel()
        {
            float panelWidth = 305f;
            Rect panelRect = new Rect(Screen.width - panelWidth - 10f, 54f, panelWidth, 255f);
            GUI.Box(panelRect, "M3 Multiplayer & Tactical Controls", _boxStyle);

            int localPid = RtsGameManager.Instance.LocalPlayerId;
            RtsNetworkManager net = RtsNetworkManager.Instance;
            string roleStr = net != null ? (net.IsHostAuthority ? "HOST (P1)" : "CLIENT (P2)") : "LOCAL";
            string peerStr = net != null && net.IsPeerConnected ? "CONNECTED (2 Players)" : "WAITING (1 Player)";

            GUI.Label(new Rect(panelRect.x + 12f, panelRect.y + 22f, panelWidth - 24f, 36f),
                $"Room: {(net != null ? net.roomName : "Local")} | Role: {roleStr}\nPeer Status: {peerStr}");

            string switchText = localPid == 0 ? "Switch POV -> Player 2 (Red)" : "Switch POV -> Player 1 (Blue)";
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 60f, panelWidth - 20f, 25f), switchText))
            {
                int nextPid = localPid == 0 ? 1 : 0;
                RtsGameManager.Instance.LocalPlayerId = nextPid;
                RtsPlayerController.Instance?.ClearSelection();
                RtsPlayerController.Instance?.PositionCameraOverBase(nextPid);
                FogOfWarManager.Instance?.RefreshVisualVisibility();
                RtsGameManager.Instance.SetNotification($"Switched local camera & Fog-of-War POV to Player {nextPid + 1}.");
            }

            bool fowOn = FogOfWarManager.Instance != null && FogOfWarManager.Instance.enableFogOfWar;
            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 88f, panelWidth - 20f, 25f), $"Fog of War: {(fowOn ? "ENABLED (Safe)" : "DISABLED (Debug)")}"))
            {
                if (FogOfWarManager.Instance != null)
                {
                    FogOfWarManager.Instance.enableFogOfWar = !FogOfWarManager.Instance.enableFogOfWar;
                    FogOfWarManager.Instance.RefreshVisualVisibility();
                }
            }

            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 116f, panelWidth - 20f, 26f), "Spawn 4 Enemy Cavalry @ North Gate"))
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

            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 145f, panelWidth - 20f, 26f), "Move My Army -> North Gate"))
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

            if (GUI.Button(new Rect(panelRect.x + 10f, panelRect.y + 174f, panelWidth - 20f, 28f), "ALL-OUT ATTACK -> Enemy Base!"))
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

            int visibleEnemyCount = FogOfWarManager.Instance != null
                ? FogOfWarManager.Instance.GetVisibleEnemyUnitsForPlayer(localPid).Count
                : 0;
            GUI.Label(new Rect(panelRect.x + 12f, panelRect.y + 206f, panelWidth - 24f, 44f),
                $"Visible Enemy Units (FoW Filtered): {visibleEnemyCount}\nSync Packets Sent/Recv: {(net != null ? $"{net.PacketsSent}/{net.PacketsReceived}" : "0/0")}");
        }

        private void DrawBottomCommandPanel()
        {
            float panelHeight = 145f;
            Rect barRect = new Rect(0f, Screen.height - panelHeight, Screen.width, panelHeight);
            GUI.Box(barRect, GUIContent.none);

            int pid = RtsGameManager.Instance.LocalPlayerId;
            RtsPlayerController pc = RtsPlayerController.Instance;
            RtsNetworkManager net = RtsNetworkManager.Instance;

            // 1. Selection Info Box (Left)
            Rect selRect = new Rect(10f, barRect.y + 8f, 240f, panelHeight - 16f);
            GUI.Box(selRect, "Selected Entities", _boxStyle);

            if (pc != null && pc.SelectedUnits.Count > 0)
            {
                var groups = pc.SelectedUnits.GroupBy(u => u.unitType).Select(g => $"{g.Count()}x {g.Key}");
                string summary = string.Join("\n", groups);
                GUI.Label(new Rect(selRect.x + 10f, selRect.y + 26f, selRect.width - 20f, 95f),
                    $"Units Selected ({pc.SelectedUnits.Count}):\n{summary}\n\nRight-click ground/resource/enemy.");
            }
            else if (pc != null && pc.SelectedBuilding != null)
            {
                RtsBuilding b = pc.SelectedBuilding;
                BuildingStatsDef bDef = RtsCatalog.GetBuilding(b.buildingType);
                GUI.Label(new Rect(selRect.x + 10f, selRect.y + 26f, selRect.width - 20f, 95f),
                    $"{bDef.displayName}\nHP: {b.currentHp:F0} / {b.maxHp:F0}\nQueue: {b.ProductionQueue.Count} unit(s)\nProgress: {(b.TrainProgress * 100f):F0}%");
            }
            else
            {
                GUI.Label(new Rect(selRect.x + 10f, selRect.y + 26f, selRect.width - 20f, 95f),
                    "Nothing selected.\nLeft-click or drag box to select units.\nUse buttons on the right to Train, Build, or Research.");
            }

            // 2. Train Units Box (Center-Left)
            Rect trainRect = new Rect(260f, barRect.y + 8f, 430f, panelHeight - 16f);
            GUI.Box(trainRect, "Train Units (Requires Producer Building & Resources)", _boxStyle);

            UnitType[] trainTypes =
            {
                UnitType.Worker, UnitType.Spearman, UnitType.Archer,
                UnitType.Swordsman, UnitType.Cavalry, UnitType.HeavyKnight
            };

            for (int i = 0; i < trainTypes.Length; i++)
            {
                UnitType ut = trainTypes[i];
                UnitStatsDef def = RtsCatalog.GetUnit(ut);
                int row = i / 3;
                int col = i % 3;
                Rect btnRect = new Rect(trainRect.x + 10f + col * 138f, trainRect.y + 26f + row * 48f, 132f, 42f);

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
            GUI.Box(buildRect, "Construct Buildings", _boxStyle);

            BuildingType[] buildTypes = { BuildingType.Barracks, BuildingType.ArcheryRange, BuildingType.Stable };
            for (int i = 0; i < buildTypes.Length; i++)
            {
                BuildingType bt = buildTypes[i];
                BuildingStatsDef def = RtsCatalog.GetBuilding(bt);
                Rect btnRect = new Rect(buildRect.x + 10f, buildRect.y + 26f + i * 33f, 240f, 29f);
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
            GUI.Box(techRect, "Technology & Age Progression", _boxStyle);

            TechType[] techTypes = { TechType.Age2, TechType.IronWeapons, TechType.Fletching, TechType.ScaleArmor };
            PlayerFactionState pState = RtsGameManager.Instance.GetPlayerState(pid);

            for (int i = 0; i < techTypes.Length; i++)
            {
                TechType tt = techTypes[i];
                TechStatsDef def = RtsCatalog.GetTech(tt);
                int row = i / 2;
                int col = i % 2;
                float btnW = (techWidth - 28f) * 0.5f;
                Rect btnRect = new Rect(techRect.x + 10f + col * (btnW + 8f), techRect.y + 26f + row * 48f, btnW, 42f);

                bool unlocked = pState != null && pState.HasTech(tt);
                GUI.enabled = !unlocked;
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
        }

        private void DrawMatchOverBanner()
        {
            if (!RtsGameManager.Instance.IsMatchOver) return;

            Rect banner = new Rect(Screen.width * 0.5f - 260f, Screen.height * 0.5f - 60f, 520f, 120f);
            GUI.Box(banner, "MATCH COMPLETED", _boxStyle);
            GUI.Label(new Rect(banner.x + 20f, banner.y + 35f, banner.width - 40f, 50f),
                RtsGameManager.Instance.MatchResultMessage, _headerStyle);
        }
    }
}
