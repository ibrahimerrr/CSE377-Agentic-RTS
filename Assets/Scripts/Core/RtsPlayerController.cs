using System.Collections.Generic;
using System.Linq;
using CSE377.RTS.AI;
using CSE377.RTS.Buildings;
using CSE377.RTS.Networking;
using CSE377.RTS.Resources;
using CSE377.RTS.Units;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CSE377.RTS.Core
{
    public class RtsPlayerController : MonoBehaviour
    {
        public static RtsPlayerController Instance { get; private set; }

        [Header("Camera Settings")]
        public float panSpeed = 26f;
        public float zoomSpeed = 3.2f;
        public float minHeight = 12f;
        public float maxHeight = 44f;
        public Vector2 xBounds = new Vector2(-55f, 55f);
        public Vector2 zBounds = new Vector2(-78f, 78f);

        private readonly List<RtsUnit> _selectedUnits = new List<RtsUnit>();
        private RtsBuilding _selectedBuilding;

        private bool _isDraggingBox;
        private Vector2 _dragStartScreenPos;
        private Vector2 _dragCurrentScreenPos;
        private Camera _mainCam;
        private int _lastAlignedPlayerId = -1;

        public IReadOnlyList<RtsUnit> SelectedUnits => _selectedUnits;
        public RtsBuilding SelectedBuilding => _selectedBuilding;
        public bool IsDraggingSelectionBox => _isDraggingBox && Vector2.Distance(_dragStartScreenPos, _dragCurrentScreenPos) > 8f;
        public Vector2 DragStartScreenPos => _dragStartScreenPos;
        public Vector2 DragCurrentScreenPos => _dragCurrentScreenPos;

        private void Awake()
        {
            Instance = this;

            // Ensure old Inspector-serialized scene values (e.g. zBounds.y = 36) never clamp North Base camera
            if (xBounds.x > -55f) xBounds.x = -55f;
            if (xBounds.y < 55f) xBounds.y = 55f;
            if (zBounds.x > -78f) zBounds.x = -78f;
            if (zBounds.y < 78f) zBounds.y = 78f;
            if (maxHeight < 44f) maxHeight = 44f;
        }

        private void Start()
        {
            _mainCam = Camera.main;
            int initialPlayerId = RtsGameManager.Instance != null ? RtsGameManager.Instance.LocalPlayerId : 0;
            PositionCameraOverBase(initialPlayerId);
        }

        public void PositionCameraOverBase(int playerId)
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            _lastAlignedPlayerId = playerId;

            if (playerId == 1)
            {
                // Player 2 (Red - North Base at Z=+26): Center base at Z=+23 in viewport (24 / tan(52°) = 18.8 offset -> Z=+42)
                _mainCam.transform.position = new Vector3(0f, 24f, 43f);
                _mainCam.transform.rotation = Quaternion.Euler(52f, 180f, 0f);
            }
            else
            {
                // Player 1 (Blue - South Base at Z=-26): Center base at Z=-23 in viewport (Z=-43)
                _mainCam.transform.position = new Vector3(0f, 24f, -43f);
                _mainCam.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
            }
        }

        private void Update()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            if (RtsGameManager.Instance != null && _lastAlignedPlayerId != RtsGameManager.Instance.LocalPlayerId)
            {
                PositionCameraOverBase(RtsGameManager.Instance.LocalPlayerId);
            }

            _selectedUnits.RemoveAll(u => u == null || u.IsDead);
            if (_selectedBuilding != null && _selectedBuilding.IsDead)
            {
                _selectedBuilding = null;
            }

            HandleCameraMovement();
            HandleMouseSelectionAndCommands();
        }

        private void HandleCameraMovement()
        {
            // Do not move camera with WASD/Space while the user is typing in the AI Commander prompt box
            if (AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsPromptInputFocused)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null) return;

            float inputZ = 0f;
            float inputX = 0f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) inputZ += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) inputZ -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) inputX += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) inputX -= 1f;

            Vector3 pos = _mainCam.transform.position;
            if (Mathf.Abs(inputX) > 0.001f || Mathf.Abs(inputZ) > 0.001f)
            {
                Vector3 flatForward = Vector3.ProjectOnPlane(_mainCam.transform.forward, Vector3.up).normalized;
                Vector3 flatRight = Vector3.ProjectOnPlane(_mainCam.transform.right, Vector3.up).normalized;
                Vector3 moveDir = (flatForward * inputZ + flatRight * inputX).normalized;
                pos += moveDir * (panSpeed * Time.deltaTime);
            }

            if (mouse != null && (AiCommanderPanel.Instance == null || !AiCommanderPanel.Instance.IsMouseOverPanel(mouse.position.ReadValue())))
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    // Zoom along the camera's forward ray so the ground focus point stays centered when zooming out
                    float targetY = Mathf.Clamp(pos.y - Mathf.Sign(scroll) * zoomSpeed, minHeight, maxHeight);
                    float deltaY = targetY - pos.y;
                    if (Mathf.Abs(deltaY) > 0.001f && Mathf.Abs(_mainCam.transform.forward.y) > 0.1f)
                    {
                        float rayStep = deltaY / _mainCam.transform.forward.y;
                        pos += _mainCam.transform.forward * rayStep;
                    }
                    else
                    {
                        pos.y = targetY;
                    }
                }
            }

            if (kb.spaceKey.wasPressedThisFrame && RtsGameManager.Instance != null)
            {
                PositionCameraOverBase(RtsGameManager.Instance.LocalPlayerId);
                return;
            }

            pos.x = Mathf.Clamp(pos.x, xBounds.x, xBounds.y);
            pos.z = Mathf.Clamp(pos.z, zBounds.x, zBounds.y);
            _mainCam.transform.position = pos;
        }

        private bool IsPointerOverHud(Vector2 screenPos)
        {
            // Top bar (top 48px) or bottom HUD bar (bottom 155px) or right debug panel or left AI Commander panel
            float guiY = Screen.height - screenPos.y;
            if (guiY < 52f) return true;
            if (guiY > Screen.height - 155f) return true;
            if (screenPos.x > Screen.width - 320f && guiY < 315f) return true;
            if (AiCommanderPanel.Instance != null && AiCommanderPanel.Instance.IsMouseOverPanel(screenPos)) return true;
            return false;
        }

        private void HandleMouseSelectionAndCommands()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || RtsGameManager.Instance == null) return;

            Vector2 mousePos = mouse.position.ReadValue();

            // Left Mouse Button: Single Select or Drag Box Select
            if (mouse.leftButton.wasPressedThisFrame && !IsPointerOverHud(mousePos))
            {
                _isDraggingBox = true;
                _dragStartScreenPos = mousePos;
                _dragCurrentScreenPos = mousePos;
            }

            if (_isDraggingBox && mouse.leftButton.isPressed)
            {
                _dragCurrentScreenPos = mousePos;
            }

            if (_isDraggingBox && mouse.leftButton.wasReleasedThisFrame)
            {
                _isDraggingBox = false;
                float dragDist = Vector2.Distance(_dragStartScreenPos, _dragCurrentScreenPos);
                if (dragDist > 10f)
                {
                    PerformBoxSelection(_dragStartScreenPos, _dragCurrentScreenPos);
                }
                else
                {
                    PerformSingleClickSelection(mousePos);
                }
            }

            // Right Mouse Button: Context Command (Move / Gather / Attack)
            if (mouse.rightButton.wasPressedThisFrame && !IsPointerOverHud(mousePos))
            {
                IssueRightClickCommand(mousePos);
            }
        }

        public void ClearSelection()
        {
            foreach (RtsUnit u in _selectedUnits)
            {
                if (u != null) u.SetSelected(false);
            }
            _selectedUnits.Clear();

            if (_selectedBuilding != null)
            {
                _selectedBuilding.SetSelected(false);
                _selectedBuilding = null;
            }
        }

        private void PerformSingleClickSelection(Vector2 screenPos)
        {
            bool shiftHeld = Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
            if (!shiftHeld)
            {
                ClearSelection();
            }

            Ray ray = _mainCam.ScreenPointToRay(screenPos);
            if (!Physics.Raycast(ray, out RaycastHit hit, 200f)) return;

            int localPlayer = RtsGameManager.Instance.LocalPlayerId;

            RtsUnit unit = hit.collider.GetComponentInParent<RtsUnit>();
            if (unit != null && !unit.IsDead && unit.ownerPlayerId == localPlayer)
            {
                if (!_selectedUnits.Contains(unit))
                {
                    _selectedUnits.Add(unit);
                    unit.SetSelected(true);
                }
                return;
            }

            RtsBuilding building = hit.collider.GetComponentInParent<RtsBuilding>();
            if (building != null && !building.IsDead && building.ownerPlayerId == localPlayer)
            {
                ClearSelection();
                _selectedBuilding = building;
                building.SetSelected(true);
            }
        }

        private void PerformBoxSelection(Vector2 startPos, Vector2 endPos)
        {
            ClearSelection();

            Vector2 min = Vector2.Min(startPos, endPos);
            Vector2 max = Vector2.Max(startPos, endPos);
            int localPlayer = RtsGameManager.Instance.LocalPlayerId;

            foreach (RtsUnit unit in RtsGameManager.Instance.AllUnits)
            {
                if (unit == null || unit.IsDead || unit.ownerPlayerId != localPlayer) continue;
                Vector3 screenPt = _mainCam.WorldToScreenPoint(unit.transform.position);
                if (screenPt.z > 0f &&
                    screenPt.x >= min.x && screenPt.x <= max.x &&
                    screenPt.y >= min.y && screenPt.y <= max.y)
                {
                    _selectedUnits.Add(unit);
                    unit.SetSelected(true);
                }
            }
        }

        private void IssueRightClickCommand(Vector2 screenPos)
        {
            if (_selectedUnits.Count == 0) return;

            Ray ray = _mainCam.ScreenPointToRay(screenPos);
            if (!Physics.Raycast(ray, out RaycastHit hit, 200f)) return;

            int localPlayer = RtsGameManager.Instance.LocalPlayerId;
            int[] unitIds = _selectedUnits.Where(u => u != null && !u.IsDead).Select(u => u.unitId).ToArray();

            // 1. Check if clicked on a ResourceNode
            ResourceNode resource = hit.collider.GetComponentInParent<ResourceNode>();
            if (resource != null && !resource.IsDepleted)
            {
                if (RtsNetworkManager.Instance != null)
                {
                    int resIndex = RtsGameManager.Instance.GetResourceIndex(resource);
                    RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                    {
                        commandType = "GATHER",
                        senderPlayerId = localPlayer,
                        targetEntityId = resIndex,
                        selectedUnitIds = unitIds
                    }, out _);
                }
                else
                {
                    foreach (RtsUnit u in _selectedUnits)
                    {
                        if (u != null && !u.IsDead)
                        {
                            if (u.unitType == UnitType.Worker) u.CommandGather(resource);
                            else u.CommandMove(resource.transform.position);
                        }
                    }
                }
                return;
            }

            // 2. Check if clicked on an Enemy Unit
            RtsUnit targetUnit = hit.collider.GetComponentInParent<RtsUnit>();
            if (targetUnit != null && !targetUnit.IsDead && targetUnit.ownerPlayerId != localPlayer && targetUnit.isVisibleToLocalPlayer)
            {
                if (RtsNetworkManager.Instance != null)
                {
                    RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                    {
                        commandType = "ATTACK_UNIT",
                        senderPlayerId = localPlayer,
                        targetEntityId = targetUnit.unitId,
                        selectedUnitIds = unitIds
                    }, out _);
                }
                else
                {
                    foreach (RtsUnit u in _selectedUnits)
                    {
                        if (u != null && !u.IsDead) u.CommandAttackUnit(targetUnit);
                    }
                }
                return;
            }

            // 3. Check if clicked on an Enemy Building
            RtsBuilding targetBuilding = hit.collider.GetComponentInParent<RtsBuilding>();
            if (targetBuilding != null && !targetBuilding.IsDead && targetBuilding.ownerPlayerId != localPlayer && targetBuilding.isVisibleToLocalPlayer)
            {
                if (RtsNetworkManager.Instance != null)
                {
                    RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                    {
                        commandType = "ATTACK_BUILDING",
                        senderPlayerId = localPlayer,
                        targetEntityId = targetBuilding.buildingId,
                        selectedUnitIds = unitIds
                    }, out _);
                }
                else
                {
                    foreach (RtsUnit u in _selectedUnits)
                    {
                        if (u != null && !u.IsDead) u.CommandAttackBuilding(targetBuilding);
                    }
                }
                return;
            }

            // 4. Otherwise Move in Formation to ground hit point
            Vector3 groundPoint = new Vector3(hit.point.x, 0f, hit.point.z);
            if (RtsNetworkManager.Instance != null)
            {
                RtsNetworkManager.Instance.SendOrExecuteCommand(new RtsNetworkCommand
                {
                    commandType = "MOVE_UNITS",
                    senderPlayerId = localPlayer,
                    selectedUnitIds = unitIds,
                    targetX = groundPoint.x,
                    targetZ = groundPoint.z
                }, out _);
            }
            else
            {
                RtsGameManager.Instance.CommandUnitsMoveInFormation(_selectedUnits, groundPoint);
            }
        }
    }
}
