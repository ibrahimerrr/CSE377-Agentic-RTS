using System.Collections.Generic;
using CSE377.RTS.Buildings;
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
        public float panSpeed = 24f;
        public float zoomSpeed = 2.5f;
        public float minHeight = 12f;
        public float maxHeight = 42f;
        public Vector2 xBounds = new Vector2(-38f, 38f);
        public Vector2 zBounds = new Vector2(-46f, 36f);

        private readonly List<RtsUnit> _selectedUnits = new List<RtsUnit>();
        private RtsBuilding _selectedBuilding;

        private bool _isDraggingBox;
        private Vector2 _dragStartScreenPos;
        private Vector2 _dragCurrentScreenPos;
        private Camera _mainCam;

        public IReadOnlyList<RtsUnit> SelectedUnits => _selectedUnits;
        public RtsBuilding SelectedBuilding => _selectedBuilding;
        public bool IsDraggingSelectionBox => _isDraggingBox && Vector2.Distance(_dragStartScreenPos, _dragCurrentScreenPos) > 8f;
        public Vector2 DragStartScreenPos => _dragStartScreenPos;
        public Vector2 DragCurrentScreenPos => _dragCurrentScreenPos;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            _mainCam = Camera.main;
            PositionCameraOverBase(0);
        }

        public void PositionCameraOverBase(int playerId)
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            float zPos = playerId == 0 ? -36f : 12f;
            _mainCam.transform.position = new Vector3(0f, 24f, zPos);
            _mainCam.transform.rotation = Quaternion.Euler(52f, 0f, 0f);
        }

        private void Update()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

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
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null) return;

            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.z += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.z -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

            Vector3 pos = _mainCam.transform.position;
            if (move.sqrMagnitude > 0.001f)
            {
                pos += move.normalized * (panSpeed * Time.deltaTime);
            }

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    pos.y = Mathf.Clamp(pos.y - Mathf.Sign(scroll) * zoomSpeed, minHeight, maxHeight);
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
            // Top bar (top 48px) or bottom HUD bar (bottom 155px) or right debug panel
            float guiY = Screen.height - screenPos.y;
            if (guiY < 52f) return true;
            if (guiY > Screen.height - 155f) return true;
            if (screenPos.x > Screen.width - 310f && guiY < 260f) return true;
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

            // 1. Check if clicked on a ResourceNode
            ResourceNode resource = hit.collider.GetComponentInParent<ResourceNode>();
            if (resource != null && !resource.IsDepleted)
            {
                int workerCount = 0;
                foreach (RtsUnit u in _selectedUnits)
                {
                    if (u != null && !u.IsDead)
                    {
                        if (u.unitType == UnitType.Worker)
                        {
                            u.CommandGather(resource);
                            workerCount++;
                        }
                        else
                        {
                            u.CommandMove(resource.transform.position);
                        }
                    }
                }
                if (workerCount > 0)
                {
                    RtsGameManager.Instance.SetNotification($"Commanded {workerCount} Worker(s) to gather {resource.resourceType}.");
                }
                return;
            }

            // 2. Check if clicked on an Enemy Unit
            RtsUnit targetUnit = hit.collider.GetComponentInParent<RtsUnit>();
            if (targetUnit != null && !targetUnit.IsDead && targetUnit.ownerPlayerId != localPlayer && targetUnit.isVisibleToLocalPlayer)
            {
                foreach (RtsUnit u in _selectedUnits)
                {
                    if (u != null && !u.IsDead) u.CommandAttackUnit(targetUnit);
                }
                RtsGameManager.Instance.SetNotification($"Attacking enemy {targetUnit.unitType}!");
                return;
            }

            // 3. Check if clicked on an Enemy Building
            RtsBuilding targetBuilding = hit.collider.GetComponentInParent<RtsBuilding>();
            if (targetBuilding != null && !targetBuilding.IsDead && targetBuilding.ownerPlayerId != localPlayer && targetBuilding.isVisibleToLocalPlayer)
            {
                foreach (RtsUnit u in _selectedUnits)
                {
                    if (u != null && !u.IsDead) u.CommandAttackBuilding(targetBuilding);
                }
                RtsGameManager.Instance.SetNotification($"Attacking enemy {targetBuilding.buildingType}!");
                return;
            }

            // 4. Otherwise Move in Formation to ground hit point
            Vector3 groundPoint = new Vector3(hit.point.x, 0f, hit.point.z);
            RtsGameManager.Instance.CommandUnitsMoveInFormation(_selectedUnits, groundPoint);
        }
    }
}
