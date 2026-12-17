using System;
using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.EventSystems;

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Cross-platform camera and pointer/touch controller for PC mouse/keyboard and mobile touch.
    /// Prevents camera pan from conflicting with UI or accidental building placement.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class CameraController : MonoBehaviour
    {
        public float MinOrthoSize = 1.6f;
        public float MaxOrthoSize = 14.0f;
        public float KeyboardPanSpeed = 7.0f;

        private Camera _cam;
        private SimulationEngine _sim;
        private IsoMapRenderer _renderer;

        private bool _isDragging;
        private Vector2 _dragStartScreen;
        private Vector3 _dragStartWorld;
        private bool _dragMovedBeyondTap;
        private const float TapThresholdPx = 12f;

        public string ActiveBuildDefId { get; private set; }
        public int ActiveRelocateBuildingId { get; private set; } = -1;
        public bool IsRelocateMode => ActiveRelocateBuildingId >= 0;
        public int FollowShrimpId { get; private set; } = -1;
        public Vector2Int PreviewTile { get; private set; } = new Vector2Int(32, 32);
        public bool IsBuildMode => !string.IsNullOrEmpty(ActiveBuildDefId);
        public bool IsWaterwayMode { get; private set; }
        public WaterwayLayer SelectedLayer { get; set; }
        public bool IsWaterwayRemoveMode { get; private set; }

        public event Action<int> OnShrimpSelected;
        public event Action<int> OnBuildingSelected;
        public event Action OnSelectionCleared;
        public event Action OnBuildPreviewMoved;
        public event Action<Vector2Int> OnWaterwayTileClicked;

        public void Initialize(Camera cam, SimulationEngine sim, IsoMapRenderer renderer)
        {
            _cam = cam;
            _sim = sim;
            _renderer = renderer;
            CenterOnGrid(31.5f, 30.5f, 6.0f);
        }

        public void CenterOnGrid(float gx, float gy, float orthoSize = -1f)
        {
            Vector2 wp = _renderer.Projection.GridToWorld(gx, gy);
            _cam.transform.position = new Vector3(wp.x, wp.y, -10f);
            if (orthoSize > 0f)
                _cam.orthographicSize = Mathf.Clamp(orthoSize, MinOrthoSize, MaxOrthoSize);
            ClampCameraToMap();
        }

        public const float TurnSeconds = .48f;
        private float _turnTime;
        private int _queuedTurns;
        public int TurnDirection { get; private set; }

        public void Rotate(int delta)
        {
            _queuedTurns = Mathf.Clamp(_queuedTurns + delta, -3, 3);
        }

        internal void AdvanceRotation(float dt)
        {
            if (TurnDirection == 0)
            {
                if (_queuedTurns == 0) return;
                TurnDirection = _queuedTurns > 0 ? 1 : -1;
                _queuedTurns -= TurnDirection;
                _turnTime = 0;
            }
            var center = _renderer.Projection.WorldToGrid(_cam.transform.position);
            _turnTime += dt;
            if (_turnTime >= TurnSeconds)
            {
                _renderer.Rotate(TurnDirection);
                TurnDirection = 0;
            }
            else
                _renderer.SetTurnOffset(TurnDirection * Mathf.SmoothStep(0,90,_turnTime / TurnSeconds));

            var wp = _renderer.Projection.GridToWorld(center);
            _cam.transform.position = new Vector3(wp.x,wp.y,-10);
            if (TurnDirection == 0) ClampCameraToMap();
            if (IsBuildMode) UpdateBuildPreviewVisual();
            if (IsWaterwayMode) UpdateWaterwayPreviewVisual();
        }

        private void ClearForPlacement()
        {
            ClearFollowShrimp();
            _renderer.SelectedShrimpId = _renderer.SelectedBuildingId = -1;
            OnSelectionCleared?.Invoke();
        }

        public void EnterBuildMode(string buildingDefId)
        {
            ClearForPlacement();
            ExitWaterwayMode();
            ActiveRelocateBuildingId = -1;
            ActiveBuildDefId = buildingDefId;
            Vector2 centerGrid = _renderer.Projection.WorldToGrid(_cam.transform.position);
            PreviewTile = new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(centerGrid.x), 2, _sim.Map.Width - 4),
                Mathf.Clamp(Mathf.RoundToInt(centerGrid.y), 2, _sim.Map.Height - 4));
            UpdateBuildPreviewVisual();
        }

        public void EnterRelocateMode(int buildingId)
        {
            var b = _sim.GetBuilding(buildingId);
            if (b == null || b.State != BuildingState.Active) return;
            ClearForPlacement();
            ExitWaterwayMode();
            ActiveRelocateBuildingId = buildingId;
            ActiveBuildDefId = b.DefId;
            PreviewTile = new Vector2Int(b.GridX, b.GridY);
            UpdateBuildPreviewVisual();
        }

        public void ExitBuildMode()
        {
            ActiveBuildDefId = null;
            ActiveRelocateBuildingId = -1;
            _renderer.SetBuildPreview(null, 0, 0, false, false);
        }

        public void SetFollowShrimp(int shrimpId)
        {
            FollowShrimpId = shrimpId;
        }

        public void ClearFollowShrimp()
        {
            FollowShrimpId = -1;
        }

        public void EnterWaterwayMode(bool removeMode = false)
        {
            ClearForPlacement();
            ExitBuildMode();
            IsWaterwayMode = true;
            IsWaterwayRemoveMode = removeMode;
            Vector2 centerGrid = _renderer.Projection.WorldToGrid(_cam.transform.position);
            PreviewTile = new Vector2Int(
                Mathf.Clamp(Mathf.RoundToInt(centerGrid.x), 1, _sim.Map.Width - 2),
                Mathf.Clamp(Mathf.RoundToInt(centerGrid.y), 1, _sim.Map.Height - 2));
            UpdateWaterwayPreviewVisual();
        }

        public void ExitWaterwayMode()
        {
            IsWaterwayMode = false;
            IsWaterwayRemoveMode = false;
            _renderer.ShowWaterwayLayer(null);
            _renderer.SetWaterwayPreview(0, 0, false, false, false);
        }

        public bool CanPlaceAtPreview()
        {
            if (!IsBuildMode) return false;
            if (!_sim.Config.Buildings.TryGetValue(ActiveBuildDefId, out var def)) return false;
            return IsRelocateMode
                ? _sim.Map.CanPlaceBuildingIgnoring(PreviewTile.x, PreviewTile.y, def.width, def.height, ActiveRelocateBuildingId)
                : _sim.Map.CanPlaceBuilding(PreviewTile.x, PreviewTile.y, def.width, def.height);
        }

        private void Update()
        {
            if (_cam == null || _sim == null) return;

            if (Input.GetKeyDown(KeyCode.Q)) Rotate(-1);
            if (Input.GetKeyDown(KeyCode.E)) Rotate(1);
            if (Input.GetKeyDown(KeyCode.F)) ClearFollowShrimp();
            if (TurnDirection != 0 || _queuedTurns != 0)
            {
                _isDragging = false;
                AdvanceRotation(Mathf.Min(Time.unscaledDeltaTime,.05f));
                return;
            }
            HandleKeyboardPanAndZoom();

            if (Input.touchCount >= 2)
            {
                HandlePinchZoom();
                _isDragging = false;
                return;
            }

            if (Input.touchCount == 1)
            {
                HandleSingleTouch(Input.GetTouch(0));
            }
            else
            {
                HandleMouseInput();
            }

            if (FollowShrimpId >= 0)
            {
                var target = _sim.GetShrimp(FollowShrimpId);
                if (target != null)
                {
                    Vector2 wp = _renderer.ResidentWorldPosition(target);
                    Vector3 cur = _cam.transform.position;
                    Vector3 next = Vector3.Lerp(cur, new Vector3(wp.x, wp.y, -10f), Mathf.Min(1f, Time.unscaledDeltaTime * 8f));
                    _cam.transform.position = next;
                    ClampCameraToMap();
                }
                else
                {
                    FollowShrimpId = -1;
                }
            }
        }

        private void HandleKeyboardPanAndZoom()
        {
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(h) > 0.01f || Mathf.Abs(v) > 0.01f)
            {
                FollowShrimpId = -1;
                float spd = KeyboardPanSpeed * (_cam.orthographicSize / 6f) * Time.unscaledDeltaTime;
                _cam.transform.position += new Vector3(h * spd, v * spd, 0f);
                ClampCameraToMap();
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f && !IsPointerOverUI(-1))
            {
                _cam.orthographicSize = Mathf.Clamp(_cam.orthographicSize - scroll * 0.65f, MinOrthoSize, MaxOrthoSize);
            }
        }

        private void HandlePinchZoom()
        {
            Touch t0 = Input.GetTouch(0);
            Touch t1 = Input.GetTouch(1);
            Vector2 prev0 = t0.position - t0.deltaPosition;
            Vector2 prev1 = t1.position - t1.deltaPosition;
            float prevMag = (prev0 - prev1).magnitude;
            float curMag = (t0.position - t1.position).magnitude;
            float diff = curMag - prevMag;
            _cam.orthographicSize = Mathf.Clamp(_cam.orthographicSize - diff * 0.015f, MinOrthoSize, MaxOrthoSize);
        }

        private void HandleSingleTouch(Touch t)
        {
            if (t.phase == TouchPhase.Began)
            {
                if (IsPointerOverUI(t.fingerId)) return;
                _isDragging = true;
                _dragMovedBeyondTap = false;
                _dragStartScreen = t.position;
                _dragStartWorld = _cam.ScreenToWorldPoint(t.position);
            }
            else if (t.phase == TouchPhase.Moved && _isDragging)
            {
                if ((t.position - _dragStartScreen).magnitude > TapThresholdPx)
                    _dragMovedBeyondTap = true;
                if (_dragMovedBeyondTap)
                {
                    FollowShrimpId = -1;
                    Vector3 curWorld = _cam.ScreenToWorldPoint(t.position);
                    _cam.transform.position += (_dragStartWorld - curWorld);
                    ClampCameraToMap();
                }
            }
            else if ((t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) && _isDragging)
            {
                _isDragging = false;
                if (!_dragMovedBeyondTap && !IsPointerOverUI(t.fingerId))
                    HandleWorldTap(t.position);
            }
        }

        private void HandleMouseInput()
        {
            if (Input.GetMouseButtonDown(1) && (IsBuildMode || IsWaterwayMode))
            {
                ExitBuildMode();
                ExitWaterwayMode();
                return;
            }

            if (Input.GetMouseButtonDown(0))
            {
                if (IsPointerOverUI(-1)) return;
                _isDragging = true;
                _dragMovedBeyondTap = false;
                _dragStartScreen = Input.mousePosition;
                _dragStartWorld = _cam.ScreenToWorldPoint(Input.mousePosition);
            }
            else if (Input.GetMouseButton(0) && _isDragging)
            {
                Vector2 mp = Input.mousePosition;
                if ((mp - _dragStartScreen).magnitude > TapThresholdPx)
                    _dragMovedBeyondTap = true;
                if (_dragMovedBeyondTap)
                {
                    FollowShrimpId = -1;
                    Vector3 curWorld = _cam.ScreenToWorldPoint(mp);
                    _cam.transform.position += (_dragStartWorld - curWorld);
                    ClampCameraToMap();
                }
            }
            else if (Input.GetMouseButtonUp(0) && _isDragging)
            {
                _isDragging = false;
                if (!_dragMovedBeyondTap && !IsPointerOverUI(-1))
                    HandleWorldTap(Input.mousePosition);
            }
            else if ((IsBuildMode || IsWaterwayMode) && !IsPointerOverUI(-1))
            {
                // Desktop hover preview follows cursor
                Vector3 wp = _cam.ScreenToWorldPoint(Input.mousePosition);
                Vector2Int tile = _renderer.Projection.WorldToGridTile(wp);
                if (tile != PreviewTile)
                {
                    PreviewTile = IsBuildMode ? ClampBuildTile(tile) : ClampWaterwayTile(tile);
                    if (IsBuildMode)
                    {
                        UpdateBuildPreviewVisual();
                        OnBuildPreviewMoved?.Invoke();
                    }
                    else
                    {
                        UpdateWaterwayPreviewVisual();
                    }
                }
            }
        }

        internal void HandleWorldTap(Vector2 screenPos)
        {
            Vector3 wp = _cam.ScreenToWorldPoint(screenPos);
            Vector2Int tile = _renderer.Projection.WorldToGridTile(wp);

            if (IsWaterwayMode)
            {
                PreviewTile = ClampWaterwayTile(tile);
                OnWaterwayTileClicked?.Invoke(PreviewTile);
                UpdateWaterwayPreviewVisual();
                return;
            }

            if (IsBuildMode)
            {
                PreviewTile = ClampBuildTile(tile);
                UpdateBuildPreviewVisual();
                OnBuildPreviewMoved?.Invoke();
                return;
            }

            // Compare against the same world-space anchors as the sprites and selection ring.
            ShrimpAgent closestShrimp = null;
            const float radius = .44f;
            float bestD2 = radius * radius;
            for (int i = 0; i < _sim.Shrimp.Count; i++)
            {
                var resident = _sim.Shrimp[i];
                if (resident.ActivityState == ShrimpActivityState.OnExpedition || _sim.SleepingAtHome(resident)) continue;
                float d2 = (_renderer.ResidentWorldPosition(resident) - (Vector2)wp).sqrMagnitude;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    closestShrimp = _sim.Shrimp[i];
                }
            }

            if (closestShrimp != null)
            {
                _renderer.SelectedShrimpId = closestShrimp.Id;
                _renderer.SelectedBuildingId = -1;
                OnShrimpSelected?.Invoke(closestShrimp.Id);
                return;
            }

            // Check building footprint
            for (int i = 0; i < _sim.Buildings.Count; i++)
            {
                var b = _sim.Buildings[i];
                if (b.ContainsTile(tile.x, tile.y))
                {
                    _renderer.SelectedBuildingId = b.InstanceId;
                    _renderer.SelectedShrimpId = -1;
                    OnBuildingSelected?.Invoke(b.InstanceId);
                    return;
                }
            }

            _renderer.SelectedBuildingId = -1;
            _renderer.SelectedShrimpId = -1;
            OnSelectionCleared?.Invoke();
        }

        private Vector2Int ClampBuildTile(Vector2Int t)
        {
            return new Vector2Int(
                Mathf.Clamp(t.x, 1, _sim.Map.Width - 3),
                Mathf.Clamp(t.y, 1, _sim.Map.Height - 3));
        }

        private Vector2Int ClampWaterwayTile(Vector2Int t)
        {
            return new Vector2Int(
                Mathf.Clamp(t.x, 1, _sim.Map.Width - 2),
                Mathf.Clamp(t.y, 1, _sim.Map.Height - 2));
        }

        private void UpdateBuildPreviewVisual()
        {
            if (!IsBuildMode) return;
            _renderer.SetBuildPreview(ActiveBuildDefId, PreviewTile.x, PreviewTile.y, true, CanPlaceAtPreview());
        }

        public bool GateMode { get; set; }

        public void UpdateWaterwayPreviewVisual()
        {
            if (!IsWaterwayMode) return;
            bool canAct = IsWaterwayRemoveMode || GateMode
                ? _sim.Map.Waterways.HasWaterway(PreviewTile.x, PreviewTile.y, SelectedLayer)
                : _sim.Map.CanPlaceWaterway(PreviewTile.x, PreviewTile.y, SelectedLayer);
            _renderer.SetWaterwayPreview(PreviewTile.x, PreviewTile.y, true, canAct, IsWaterwayRemoveMode);
        }

        private void ClampCameraToMap()
        {
            Vector2 top = IsoMath.GridToWorld(0, 0);
            Vector2 bottom = IsoMath.GridToWorld(_sim.Map.Width - 1, _sim.Map.Height - 1);
            Vector2 left = IsoMath.GridToWorld(0, _sim.Map.Height - 1);
            Vector2 right = IsoMath.GridToWorld(_sim.Map.Width - 1, 0);

            Vector3 p = _cam.transform.position;
            p.x = Mathf.Clamp(p.x, left.x, right.x);
            p.y = Mathf.Clamp(p.y, bottom.y, top.y);
            p.z = -10f;
            _cam.transform.position = p;
        }

        private static bool IsPointerOverUI(int fingerId)
        {
            if (EventSystem.current == null) return false;
            return fingerId >= 0
                ? EventSystem.current.IsPointerOverGameObject(fingerId)
                : EventSystem.current.IsPointerOverGameObject();
        }
    }
}
