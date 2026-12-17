using System.Collections.Generic;
using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Renders isometric auto-tiled terrain, state-aware nature nodes, multi-stage buildings,
    /// special Shrimp Production Factory effects, and pooled shrimp with direction-aware carry overlays and emotes.
    /// </summary>
    public class IsoMapRenderer : MonoBehaviour
    {
        private class BuildingView
        {
            public SpriteRenderer Main;
            public SpriteRenderer Overlay;
            public SpriteRenderer Glow;
            public SpriteRenderer Particle;
            public SpriteRenderer ProgressBg;
            public SpriteRenderer ProgressFill;
        }

        private class ShrimpView
        {
            public SpriteRenderer Body;
            public SpriteRenderer CarryItem;
            public SpriteRenderer Emote;
        }

        private SimulationEngine _sim;
        private SpriteCatalog _catalog;
        private Camera _cam;
        private VillageSea _sea;
        private readonly Dictionary<ShrimpAgent, Vector2> _spacing = new Dictionary<ShrimpAgent, Vector2>(128);
        private readonly Dictionary<Vector3Int,int> _occupancy = new Dictionary<Vector3Int,int>(128);
        private Color[] _groundColors;

        private void OnDestroy() => _sea?.Dispose();

        private Transform _groundRotor;
        private Transform _terrainRoot;
        private Transform _waterwayRoot;
        private Transform _buildingRoot;
        private Transform _shrimpRoot;
        private Transform _overlayRoot;

        private SpriteRenderer[] _tileRenderers;
        private SpriteRenderer[] _waterwayRenderers;
        private SpriteRenderer[] _jamIconRenderers;
        private SpriteRenderer[] _natureRenderers;
        private readonly Dictionary<int, BuildingView> _buildingViews = new Dictionary<int, BuildingView>();
        private readonly List<ShrimpView> _shrimpPool = new List<ShrimpView>(128);
        private readonly List<LineRenderer> _pathLinePool = new List<LineRenderer>(32);

        private SpriteRenderer _buildPreviewRenderer;
        private SpriteRenderer _waterwayPreviewRenderer;
        private SpriteRenderer _selectionRing;
        private int _lastBuildingCount = -1;
        private int _lastWaterwayVersion = -1;
        private int _lastMapVersion = -1;
        private double _terrainTime = -1;
        private Vector4 _terrainBounds;
        private bool _showCongestion;
        private Color _terrainTint, _natureTint;
        private readonly List<int> _shakingNodes = new List<int>(32);

        public int SelectedBuildingId { get; set; } = -1;
        public int SelectedShrimpId { get; set; } = -1;
        public int VisibleShrimpCount { get; private set; }
        public int OffscreenShrimpCount { get; private set; }
        public int VisibleTileCount { get; private set; }
        public bool ShowWaterwayCongestion { get; set; } = true;

        /// <summary>
        /// Adopted visual scale for 64x64 PixelLab shrimp separated from sprite PPU (64) and tile metrics.
        /// 0.75 keeps ebifly crisp and readable on mobile while harmonizing with 1x1..2x2 PixelLab buildings.
        /// </summary>
        public float ShrimpVisualScale { get; set; } = 0.75f;
        public float BuildingVisualScale { get; set; } = 1.0f;

        public void Initialize(SimulationEngine sim, SpriteCatalog catalog, Camera cam)
        {
            _sim = sim;
            Projection = new VillageProjection(sim.Map.Width,sim.Map.Height);
            _catalog = catalog;
            _cam = cam;
            _groundColors = new Color[sim.Map.Width * sim.Map.Height];

            _terrainRoot = new GameObject("TerrainRoot").transform;
            _terrainRoot.SetParent(transform, false);
            _waterwayRoot = new GameObject("WaterwayRoot").transform;
            _waterwayRoot.SetParent(transform, false);
            _buildingRoot = new GameObject("BuildingRoot").transform;
            _buildingRoot.SetParent(transform, false);
            _shrimpRoot = new GameObject("ShrimpRoot").transform;
            _shrimpRoot.SetParent(transform, false);
            _overlayRoot = new GameObject("OverlayRoot").transform;
            _overlayRoot.SetParent(transform, false);

            // Undo the 2:1 projection before turning flat tiles. Keep standing sprites upright.
            var plane = new GameObject("IsometricPlane").transform;
            plane.SetParent(transform,false);
            plane.position = Projection.WorldCenter;
            plane.localScale = new Vector3(1,.5f,1);
            _groundRotor = new GameObject("GroundRotation").transform;
            _groundRotor.SetParent(plane,false);
            _sea = new VillageSea(_groundRotor,sim.Map.Width,sim.Map.Height);
            _terrainRoot.SetParent(_groundRotor,true);
            _waterwayRoot.SetParent(_groundRotor,true);
            BuildTileRenderers();
            CreatePreviewAndSelectionHelpers();
        }

        private readonly Dictionary<ShrimpAgent, Vector2> _previous = new Dictionary<ShrimpAgent, Vector2>(128);
        private float _phase = 1f;

        public void SnapshotResidents()
        {
            _previous.Clear();
            foreach (var s in _sim.Shrimp) _previous[s] = s.GridPos;
        }

        public static Vector2 BlendPosition(Vector2 prior, Vector2 current, float phase)
        {
            return (current - prior).sqrMagnitude > 2.25f ? current : Vector2.Lerp(prior, current, phase);
        }

        public Vector2 DisplayGrid(ShrimpAgent s)
        {
            return _phase < 1 && _previous.TryGetValue(s, out var prior)
                ? BlendPosition(prior, s.GridPos, _phase) : s.GridPos;
        }

        public void RefreshAfterWorldReset()
        {
            _previous.Clear();
            _spacing.Clear();
            foreach (var kv in _buildingViews)
            {
                if (kv.Value?.Main != null) Destroy(kv.Value.Main.gameObject);
            }
            _buildingViews.Clear();
            _lastBuildingCount = -1;
            _lastWaterwayVersion = -1;
            _lastMapVersion = -1;

            RefreshRoadNetwork();
            RefreshWaterwaySprites();
            SelectedBuildingId = -1;
            SelectedShrimpId = -1;
        }

        private WaterwayLayer? _editingLayer;

        public void ShowWaterwayLayer(WaterwayLayer? layer)
        {
            if (_editingLayer == layer) return;
            _editingLayer = layer;
            RefreshWaterwaySprites();
        }

        private WaterwayLayer VisibleLayer(int x, int y) => _editingLayer ?? _sim.Map.Waterways.TravelLayer(x, y, true);

        public VillageProjection Projection { get; private set; }
        public bool SeeThrough { get; set; }
        public void SetTurnOffset(float degrees)
        {
            _terrainTime = -1;
            Projection.SetTurnOffset(degrees);
            _groundRotor.localRotation = Quaternion.Euler(0,0,-degrees);
        }

        public void Rotate(int delta)
        {
            _groundRotor.localRotation = Quaternion.identity;
            Projection.Rotate(delta);
            _sea.SetQuarterTurn(Projection.Turns);
            int width = _sim.Map.Width;
            for (int i=0;i<_tileRenderers.Length;i++)
            {
                int x=i%width, y=i/width;
                Vector2 wp=Projection.GridToWorld(x,y);
                int order=Projection.GetSortingOrder(x,y,0);
                _tileRenderers[i].transform.position=wp;
                _tileRenderers[i].sortingOrder=order-5000;
                _waterwayRenderers[i].transform.position=wp;
                _waterwayRenderers[i].sortingOrder=order-4850;
                _jamIconRenderers[i].sortingOrder=order-4840;
                var nature=_natureRenderers[i];
                if (nature==null) continue;
                nature.transform.position=wp;
                nature.sortingOrder=order+(_sim.Map.GetTile(x,y).Terrain==TerrainType.Water ? -4900 : 5);
            }
            RefreshRoadNetwork();
            RefreshWaterwaySprites();
        }

        public void RefreshWaterwaySprites()
        {
            _terrainTime = -1;
            if (_sim == null || _waterwayRenderers == null) return;
            int w = _sim.Map.Width;
            int h = _sim.Map.Height;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    var wsr = _waterwayRenderers[idx];
                    if (wsr == null) continue;
                    bool has = _sim.Map.Waterways != null && _sim.Map.Waterways.HasWaterway(x, y, VisibleLayer(x, y));
                    if (has)
                    {
                        wsr.sprite = _catalog.GetStaticSprite($"tile_waterway_mask_{Projection.Mask(IsoAutoTiler.ComputeWaterwayMask(_sim.Map,x,y,VisibleLayer(x,y))):00}");
                    }
                    wsr.gameObject.SetActive(has);
                }
            }
        }

        public void RefreshRoadNetwork()
        {
            _terrainTime = -1;
            _terrainTint = default;
            if (_sim == null || _tileRenderers == null) return;
            int w = _sim.Map.Width;
            int h = _sim.Map.Height;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (_tileRenderers[idx] != null)
                        _tileRenderers[idx].sprite = GetTerrainSprite(x, y);
                }
            }
        }

        private void BuildTileRenderers()
        {
            int w = _sim.Map.Width;
            int h = _sim.Map.Height;
            _tileRenderers = new SpriteRenderer[w * h];
            _waterwayRenderers = new SpriteRenderer[w * h];
            _jamIconRenderers = new SpriteRenderer[w * h];
            _natureRenderers = new SpriteRenderer[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    var tile = _sim.Map.GetTile(x, y);
                    Vector2 wp = Projection.GridToWorld(x, y);

                    var go = new GameObject($"T_{x}_{y}");
                    go.transform.SetParent(_terrainRoot, false);
                    go.transform.position = new Vector3(wp.x, wp.y, 0f);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = GetTerrainSprite(x, y);
                    sr.sortingOrder = Projection.GetSortingOrder(x, y, -5000);
                    _tileRenderers[idx] = sr;

                    // Surface Waterway overlay renderer (activated cleanly when cell has waterway)
                    var wgo = new GameObject($"WW_{x}_{y}");
                    wgo.transform.SetParent(_waterwayRoot, false);
                    wgo.transform.position = new Vector3(wp.x, wp.y, 0f);
                    var wsr = wgo.AddComponent<SpriteRenderer>();
                    wsr.sortingOrder = Projection.GetSortingOrder(x, y, -4850);
                    _waterwayRenderers[idx] = wsr;

                    var jgo = new GameObject("JamIcon");
                    jgo.transform.SetParent(wgo.transform, false);
                    jgo.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                    jgo.transform.localScale = new Vector3(0.75f, 0.75f, 1f);
                    var jsr = jgo.AddComponent<SpriteRenderer>();
                    jsr.sprite = _catalog.GetStaticSprite("fx_jam");
                    jsr.sortingOrder = Projection.GetSortingOrder(x, y, -4840);
                    jsr.enabled = false;
                    _jamIconRenderers[idx] = jsr;

                    bool hasWw = _sim.Map.Waterways != null && _sim.Map.Waterways.HasWaterway(x, y, VisibleLayer(x, y));
                    if (hasWw)
                        wsr.sprite = _catalog.GetStaticSprite($"tile_waterway_mask_{Projection.Mask(IsoAutoTiler.ComputeWaterwayMask(_sim.Map,x,y,VisibleLayer(x,y))):00}");
                    wgo.SetActive(hasWw);

                    if (tile.Terrain == TerrainType.Forest || tile.Terrain == TerrainType.Rock ||
                        (tile.Terrain == TerrainType.Water && _sim.Map.EdgeDistance(x,y) >= WorldMap.CoastWidth))
                    {
                        var ngo = new GameObject($"N_{x}_{y}");
                        ngo.transform.SetParent(_buildingRoot, false);
                        ngo.transform.position = new Vector3(wp.x, wp.y, 0f);
                        var nsr = ngo.AddComponent<SpriteRenderer>();
                        int maxCap = tile.Terrain == TerrainType.Water ? 20 : 12;
                        nsr.sprite = GetNatureSprite(tile.Terrain, tile.ResourceRemaining, maxCap, false);
                        nsr.sortingOrder = tile.Terrain == TerrainType.Water
                            ? Projection.GetSortingOrder(x, y, -4900)
                            : Projection.GetSortingOrder(x, y, 5);
                        _natureRenderers[idx] = nsr;
                    }
                }
            }
        }

        private void CreatePreviewAndSelectionHelpers()
        {
            var prevGo = new GameObject("BuildPreview");
            prevGo.transform.SetParent(_overlayRoot, false);
            _buildPreviewRenderer = prevGo.AddComponent<SpriteRenderer>();
            _buildPreviewRenderer.sortingOrder = 25000;
            _buildPreviewRenderer.gameObject.SetActive(false);

            var wwPrevGo = new GameObject("WaterwayPreview");
            wwPrevGo.transform.SetParent(_overlayRoot, false);
            _waterwayPreviewRenderer = wwPrevGo.AddComponent<SpriteRenderer>();
            _waterwayPreviewRenderer.sprite = _catalog.GetStaticSprite("tile_waterway_mask_00");
            _waterwayPreviewRenderer.sortingOrder = 25010;
            _waterwayPreviewRenderer.gameObject.SetActive(false);

            var selGo = new GameObject("SelectionRing");
            selGo.transform.SetParent(_overlayRoot, false);
            _selectionRing = selGo.AddComponent<SpriteRenderer>();
            _selectionRing.sprite = _catalog.GetStaticSprite("tile_road");
            _selectionRing.color = new Color(1f, 0.92f, 0.35f, 0.65f);
            _selectionRing.sortingOrder = -4000;
            _selectionRing.gameObject.SetActive(false);
        }

        public void SetBuildPreview(string buildingDefId, int gx, int gy, bool visible, bool canPlace)
        {
            if (!visible || string.IsNullOrEmpty(buildingDefId) || !_sim.Config.Buildings.TryGetValue(buildingDefId, out var def))
            {
                _buildPreviewRenderer.gameObject.SetActive(false);
                return;
            }

            _buildPreviewRenderer.gameObject.SetActive(true);
            _buildPreviewRenderer.sprite = _catalog.GetStaticSprite(def.assetId);
            Vector2 centerGrid = new Vector2(gx + (def.width - 1) * 0.5f, gy + (def.height - 1) * 0.5f);
            Vector2 wp = Projection.GridToWorld(centerGrid);
            _buildPreviewRenderer.transform.position = new Vector3(wp.x, wp.y, 0f);
            _buildPreviewRenderer.transform.localScale = new Vector3(BuildingVisualScale, BuildingVisualScale, 1f);
            _buildPreviewRenderer.color = canPlace
                ? new Color(0.55f, 1f, 0.65f, 0.72f)
                : new Color(1f, 0.4f, 0.4f, 0.72f);
        }

        public void SetWaterwayPreview(int gx, int gy, bool visible, bool canAct, bool removeMode)
        {
            if (_waterwayPreviewRenderer == null) return;
            if (!visible)
            {
                _waterwayPreviewRenderer.gameObject.SetActive(false);
                return;
            }
            _waterwayPreviewRenderer.gameObject.SetActive(true);
            Vector2 wp = Projection.GridToWorld(gx, gy);
            _waterwayPreviewRenderer.transform.position = new Vector3(wp.x, wp.y, 0f);
            if (removeMode)
                _waterwayPreviewRenderer.color = canAct ? new Color(1f, 0.55f, 0.25f, 0.85f) : new Color(0.7f, 0.7f, 0.7f, 0.45f);
            else
                _waterwayPreviewRenderer.color = canAct ? new Color(0.45f, 0.92f, 1f, 0.85f) : new Color(1f, 0.35f, 0.35f, 0.75f);
        }

        public void SyncVisuals(float phase = 1f)
        {
            _phase = Mathf.Clamp01(phase);
            if (_phase == 1f && _previous.Count > 0) _previous.Clear();
            if (_sim == null || _cam == null) return;

            if (_lastBuildingCount != _sim.Buildings.Count || _lastMapVersion != _sim.Map.MapVersion)
            {
                _lastBuildingCount = _sim.Buildings.Count;
                _lastMapVersion = _sim.Map.MapVersion;
                RefreshRoadNetwork();
            }
            if (_lastWaterwayVersion != _sim.WaterwayVersion)
            {
                _lastWaterwayVersion = _sim.WaterwayVersion;
                RefreshWaterwaySprites();
            }

            float halfH = _cam.orthographicSize + 1.8f;
            float halfW = halfH * _cam.aspect + 2.0f;
            Vector3 cp = _cam.transform.position;
            float minX = cp.x - halfW, maxX = cp.x + halfW;
            float minY = cp.y - halfH, maxY = cp.y + halfH;

            SyncTerrainCullingAndNature(minX, maxX, minY, maxY);
            SyncBuildings(minX, maxX, minY, maxY);
            SyncShrimp(minX, maxX, minY, maxY);
            SyncSelectionHighlight();
            SyncDebugPaths();
            SyncAmbientTimeAndWeather();
        }

        private Color ComputeAmbientTint(out Color skyColor, out Color natureTint)
        {
            float tod = _sim.TimeOfDay;
            Color nightSky = new Color(0.10f, 0.14f, 0.24f, 1f);
            Color dawnSky = new Color(0.28f, 0.24f, 0.34f, 1f);
            Color daySky = new Color(0.16f, 0.23f, 0.30f, 1f);
            Color duskSky = new Color(0.32f, 0.21f, 0.26f, 1f);

            Color nightTint = new Color(0.76f, 0.82f, 0.96f, 1f);
            Color dawnTint = new Color(1.00f, 0.93f, 0.88f, 1f);
            Color dayTint = Color.white;
            Color duskTint = new Color(1.00f, 0.87f, 0.78f, 1f);

            Color baseTint;
            if (tod < 0.20f)
            {
                skyColor = nightSky;
                baseTint = nightTint;
            }
            else if (tod < 0.32f)
            {
                float k = (tod - 0.20f) / 0.12f;
                skyColor = Color.Lerp(nightSky, dawnSky, k);
                baseTint = Color.Lerp(nightTint, dawnTint, k);
            }
            else if (tod < 0.40f)
            {
                float k = (tod - 0.32f) / 0.08f;
                skyColor = Color.Lerp(dawnSky, daySky, k);
                baseTint = Color.Lerp(dawnTint, dayTint, k);
            }
            else if (tod < 0.68f)
            {
                skyColor = daySky;
                baseTint = dayTint;
            }
            else if (tod < 0.78f)
            {
                float k = (tod - 0.68f) / 0.10f;
                skyColor = Color.Lerp(daySky, duskSky, k);
                baseTint = Color.Lerp(dayTint, duskTint, k);
            }
            else if (tod < 0.86f)
            {
                float k = (tod - 0.78f) / 0.08f;
                skyColor = Color.Lerp(duskSky, nightSky, k);
                baseTint = Color.Lerp(duskTint, nightTint, k);
            }
            else
            {
                skyColor = nightSky;
                baseTint = nightTint;
            }

            if (_sim.CurrentWeather == WeatherKind.LightRain)
            {
                skyColor = Color.Lerp(skyColor, new Color(0.14f, 0.20f, 0.28f, 1f), 0.35f);
                baseTint = Color.Lerp(baseTint, new Color(0.84f, 0.90f, 0.98f, 1f), 0.25f);
            }

            Color terrainSeason = Color.white;
            Color natureSeason = Color.white;
            Color skySeason = skyColor;
            switch (_sim.CurrentSeason)
            {
                case SeasonKind.Spring:
                    terrainSeason = new Color(1.00f, 0.98f, 0.92f, 1f);
                    natureSeason = new Color(1.00f, 0.88f, 0.96f, 1f);
                    skySeason = new Color(0.24f, 0.30f, 0.40f, 1f);
                    break;
                case SeasonKind.Summer:
                    terrainSeason = new Color(0.95f, 1.00f, 0.86f, 1f);
                    natureSeason = new Color(0.86f, 1.00f, 0.80f, 1f);
                    skySeason = new Color(0.14f, 0.30f, 0.46f, 1f);
                    break;
                case SeasonKind.Autumn:
                    terrainSeason = new Color(1.00f, 0.78f, 0.56f, 1f);
                    natureSeason = new Color(1.00f, 0.62f, 0.36f, 1f);
                    skySeason = new Color(0.38f, 0.22f, 0.16f, 1f);
                    break;
                case SeasonKind.Winter:
                    terrainSeason = new Color(0.72f, 0.84f, 1.00f, 1f);
                    natureSeason = new Color(0.68f, 0.84f, 1.00f, 1f);
                    skySeason = new Color(0.16f, 0.24f, 0.38f, 1f);
                    break;
            }
            skyColor = Color.Lerp(skyColor, skySeason, 0.45f);
            Color terrainTint = baseTint * terrainSeason;
            natureTint = baseTint * natureSeason;
            return terrainTint;
        }

        private void SyncAmbientTimeAndWeather()
        {
            if (_cam == null || _sim == null) return;
            Color terrainTint = ComputeAmbientTint(out Color skyColor, out Color natureTint);
            _cam.backgroundColor = skyColor;
            _sea.Sync(_cam,terrainTint);

            // Tint hidden tiles too so moving the camera does not require a second color pass.
            if (!_terrainTint.Equals(terrainTint))
            {
                _terrainTint = terrainTint;
                for (int i = 0; i < _tileRenderers.Length; i++)
                    _tileRenderers[i].color = terrainTint * _groundColors[i];
            }
            if (!_natureTint.Equals(natureTint))
            {
                _natureTint = natureTint;
                foreach (var node in _natureRenderers)
                    if (node != null) node.color = natureTint;
            }
        }

        private void SyncTerrainCullingAndNature(float minX, float maxX, float minY, float maxY)
        {
            int w = _sim.Map.Width;
            float tNow = Time.unscaledTime;
            var bounds = new Vector4(minX, maxX, minY, maxY);
            // Gathering is the only terrain animation between ticks when the view is stationary.
            if (_terrainTime == _sim.VillageSeconds && _terrainBounds.Equals(bounds) &&
                _showCongestion == ShowWaterwayCongestion)
            {
                foreach (int idx in _shakingNodes)
                {
                    var p = _tileRenderers[idx].transform.position;
                    p.x += Mathf.Sin(tNow * 22f + idx % w + idx / w) * 0.03f;
                    _natureRenderers[idx].transform.position = p;
                }
                return;
            }
            _terrainTime = _sim.VillageSeconds;
            _showCongestion = ShowWaterwayCongestion;
            _terrainBounds = bounds;
            _shakingNodes.Clear();
            int visTiles = 0;
            int h = _sim.Map.Height;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    var sr = _tileRenderers[idx];
                    Vector3 p = sr.transform.position;
                    bool vis = p.x >= minX && p.x <= maxX && p.y >= minY && p.y <= maxY;
                    if (sr.enabled != vis) sr.enabled = vis;
                    if (vis) visTiles++;

                    var wsr = _waterwayRenderers[idx];
                    if (wsr != null && wsr.gameObject.activeSelf)
                    {
                        if (wsr.enabled != vis) wsr.enabled = vis;
                        var jsr = _jamIconRenderers[idx];
                        var layer = VisibleLayer(x, y);
                        bool congested = false;
                        if (vis && ShowWaterwayCongestion && _sim.Map.Waterways != null)
                        {
                            int cap = _sim.CurrentStage != null ? Mathf.Max(1, _sim.CurrentStage.waterwayCongestionCapacity) : 2;
                            if (_sim.Map.Waterways.GetCell(x, y, layer).HasGate) cap *= 2;
                            int occ = _sim.Map.Waterways.GetOccupancy(x, y, layer);
                            congested = occ > cap;
                            if (occ > cap + 1)
                            {
                                wsr.color = new Color(1f, 0.50f, 0.45f, 1f);
                                if (jsr != null) jsr.enabled = true;
                            }
                            else if (occ > cap)
                            {
                                wsr.color = new Color(1f, 0.85f, 0.48f, 1f);
                                if (jsr != null) jsr.enabled = false;
                            }
                            else
                            {
                                var wCell = _sim.Map.Waterways.GetCell(x, y, VisibleLayer(x, y));
                                if (wCell.HasMist)
                                    wsr.color = new Color(0.78f, 1.0f, 0.98f, 1f);
                                else if (wCell.WaterQuality < 50f)
                                    wsr.color = new Color(0.74f, 0.78f, 0.60f, 1f);
                                else if (wCell.WaterTemp >= 65f)
                                    wsr.color = new Color(1.0f, 0.87f, 0.70f, 1f);
                                else if (wCell.WaterTemp <= 35f)
                                    wsr.color = new Color(0.72f, 0.93f, 1.0f, 1f);
                                else
                                    wsr.color = Color.white;
                                if (jsr != null) jsr.enabled = false;
                            }
                        }
                        else
                        {
                            wsr.color = Color.white;
                            if (jsr != null) jsr.enabled = false;
                        }
                        if (!congested && _sim.Map.Waterways.GetCell(x, y, layer).HasGate)
                            wsr.color = new Color(1f, 0.76f, 0.29f);
                        else if (!congested && layer == WaterwayLayer.Underground) wsr.color = new Color(0.70f, 0.48f, 0.90f);
                        else if (!congested && layer == WaterwayLayer.Elevated) wsr.color = new Color(0.55f, 1f, 1f);
                    }

                    var nsr = _natureRenderers[idx];
                    if (nsr != null)
                    {
                        var tile = _sim.Map.GetTile(x, y);
                        bool showNat = vis && !tile.HasBuilding && !(tile.Terrain == TerrainType.Water &&
                            _sim.Map.Waterways.HasWaterway(x, y, VisibleLayer(x, y)));
                        if (nsr.enabled != showNat) nsr.enabled = showNat;
                        if (showNat)
                        {
                            if (Projection.OffsetDegrees != 0)
                                nsr.sortingOrder = Projection.GetSortingOrder(x,y,tile.Terrain == TerrainType.Water ? -4900 : 5);
                            bool beingGathered = _sim.IsNodeBeingGathered(x, y);
                            int maxCap = tile.Terrain == TerrainType.Water ? 20 : 12;
                            nsr.sprite = GetNatureSprite(tile.Terrain, tile.ResourceRemaining, maxCap, beingGathered);
                            if (beingGathered)
                            {
                                _shakingNodes.Add(idx);
                                float shake = Mathf.Sin(tNow * 22f + x + y) * 0.03f;
                                nsr.transform.position = new Vector3(p.x + shake, p.y, 0f);
                            }
                            else if (nsr.transform.position != p)
                            {
                                nsr.transform.position = p;
                            }
                        }
                    }
                }
            }
            VisibleTileCount = visTiles;
        }

        private BuildingView CreateBuildingView(BuildingInstance b)
        {
            var go = new GameObject($"Bldg_{b.InstanceId}_{b.DefId}");
            go.transform.SetParent(_buildingRoot, false);
            var mainSr = go.AddComponent<SpriteRenderer>();

            var overlayGo = new GameObject("StageOverlay");
            overlayGo.transform.SetParent(go.transform, false);
            var overlaySr = overlayGo.AddComponent<SpriteRenderer>();
            overlaySr.enabled = false;

            var glowGo = new GameObject("FactoryGlow");
            glowGo.transform.SetParent(go.transform, false);
            var glowSr = glowGo.AddComponent<SpriteRenderer>();
            glowSr.sprite = _catalog.GetStaticSprite("fx_sparkle");
            glowSr.enabled = false;

            var partGo = new GameObject("EffectParticle");
            partGo.transform.SetParent(go.transform, false);
            var partSr = partGo.AddComponent<SpriteRenderer>();
            partSr.enabled = false;

            var pbBgGo = new GameObject("ProgressBg");
            pbBgGo.transform.SetParent(go.transform, false);
            pbBgGo.transform.localPosition = new Vector3(0f, 1.38f, 0f);
            pbBgGo.transform.localScale = new Vector3(1.1f, 0.14f, 1f);
            var pbBgSr = pbBgGo.AddComponent<SpriteRenderer>();
            pbBgSr.sprite = _catalog.GetFallbackWhiteSprite();
            pbBgSr.color = new Color(0.08f, 0.10f, 0.14f, 0.85f);
            pbBgSr.enabled = false;

            var pbFillGo = new GameObject("ProgressFill");
            pbFillGo.transform.SetParent(go.transform, false);
            pbFillGo.transform.localPosition = new Vector3(0f, 1.38f, 0f);
            pbFillGo.transform.localScale = new Vector3(1.04f, 0.09f, 1f);
            var pbFillSr = pbFillGo.AddComponent<SpriteRenderer>();
            pbFillSr.sprite = _catalog.GetFallbackWhiteSprite();
            pbFillSr.enabled = false;

            var view = new BuildingView
            {
                Main = mainSr,
                Overlay = overlaySr,
                Glow = glowSr,
                Particle = partSr,
                ProgressBg = pbBgSr,
                ProgressFill = pbFillSr
            };
            _buildingViews[b.InstanceId] = view;
            return view;
        }

        private void SyncBuildings(float minX, float maxX, float minY, float maxY)
        {
            float tNow = Time.unscaledTime;

            // Remove visuals of demolished buildings
            List<int> staleIds = null;
            foreach (var kv in _buildingViews)
            {
                if (_sim.GetBuilding(kv.Key) == null)
                {
                    staleIds ??= new List<int>();
                    staleIds.Add(kv.Key);
                }
            }
            if (staleIds != null)
            {
                for (int i = 0; i < staleIds.Count; i++)
                {
                    int id = staleIds[i];
                    if (_buildingViews.TryGetValue(id, out var sv) && sv?.Main != null)
                        Destroy(sv.Main.gameObject);
                    _buildingViews.Remove(id);
                }
            }

            for (int i = 0; i < _sim.Buildings.Count; i++)
            {
                var b = _sim.Buildings[i];
                if (!_buildingViews.TryGetValue(b.InstanceId, out var view))
                    view = CreateBuildingView(b);

                Vector2 wp = Projection.GridToWorld(b.FootprintCenterGrid);
                view.Main.transform.position = new Vector3(wp.x, wp.y, 0f);

                bool vis = wp.x >= minX - 2.4f && wp.x <= maxX + 2.4f && wp.y >= minY - 2.4f && wp.y <= maxY + 2.4f;
                if (view.Main.gameObject.activeSelf != vis)
                    view.Main.gameObject.SetActive(vis);
                if (!vis) continue;

                _sim.Config.Buildings.TryGetValue(b.DefId, out var def);
                string assetId = def != null ? def.assetId : "bldg_house";
                var center = b.FootprintCenterGrid;
                int baseOrder = Projection.GetSortingOrder(center.x, center.y, 110);
                view.Main.sortingOrder = baseOrder;

                if (b.State == BuildingState.Planned || b.State == BuildingState.UnderConstruction)
                {
                    SyncConstructionStageVisuals(view, b, def, assetId, baseOrder);
                }
                else
                {
                    SyncActiveBuildingVisuals(view, b, assetId, baseOrder, tNow);
                }
                if (SeeThrough)
                {
                    view.Main.color *= new Color(1,1,1,.22f);
                    view.Overlay.enabled = view.Particle.enabled = view.Glow.enabled = false;
                }
            }
        }

        private void SyncConstructionStageVisuals(BuildingView view, BuildingInstance b, BuildingDef def, string assetId, int baseOrder)
        {
            view.Glow.enabled = false;
            view.Particle.enabled = false;

            int requiredTotal = 0;
            int deliveredTotal = 0;
            if (def?.buildCost != null)
            {
                for (int c = 0; c < def.buildCost.Count; c++)
                {
                    requiredTotal += def.buildCost[c].amount;
                    deliveredTotal += Mathf.Min(def.buildCost[c].amount, b.GetDelivered(def.buildCost[c].resourceId));
                }
            }
            bool materialsComplete = b.HasAllConstructionMaterials(def);
            float buildRatio = b.BuildTimeSec > 0.01f ? Mathf.Clamp01(b.BuildProgress / b.BuildTimeSec) : 0f;

            if (deliveredTotal == 0 && !materialsComplete)
            {
                // Stage 1: Planned plot marker
                view.Main.sprite = _catalog.GetStaticSprite("stage_plot_frame");
                view.Main.color = new Color(1f, 1f, 1f, 0.88f);
                view.Main.transform.localScale = new Vector3(BuildingVisualScale, BuildingVisualScale, 1f);
                view.Overlay.enabled = false;
                view.ProgressBg.enabled = false;
                view.ProgressFill.enabled = false;
            }
            else if (!materialsComplete)
            {
                // Stage 2: Receiving construction materials
                view.Main.sprite = _catalog.GetStaticSprite("stage_plot_frame");
                view.Main.color = Color.white;
                view.Main.transform.localScale = new Vector3(BuildingVisualScale, BuildingVisualScale, 1f);

                view.Overlay.enabled = true;
                view.Overlay.sprite = _catalog.GetStaticSprite("stage_material_pile");
                view.Overlay.transform.localPosition = new Vector3(0.05f, -0.05f, 0f);
                view.Overlay.transform.localScale = new Vector3(0.85f, 0.85f, 1f);
                view.Overlay.color = Color.white;
                view.Overlay.sortingOrder = baseOrder + 2;

                float matRatio = requiredTotal > 0 ? Mathf.Clamp01((float)deliveredTotal / requiredTotal) : 1f;
                SetBuildingProgressBar(view, matRatio, new Color(0.95f, 0.72f, 0.25f, 1f), baseOrder + 5);
            }
            else if (buildRatio < 0.5f)
            {
                // Stage 3: Construction started (low scaffold + ghosted structure)
                view.Main.sprite = _catalog.GetStaticSprite(assetId);
                view.Main.color = new Color(0.75f, 0.80f, 0.90f, 0.48f);
                view.Main.transform.localScale = new Vector3(BuildingVisualScale * 0.90f, BuildingVisualScale * 0.90f, 1f);

                view.Overlay.enabled = true;
                view.Overlay.sprite = _catalog.GetStaticSprite("stage_scaffold_low");
                view.Overlay.transform.localPosition = Vector3.zero;
                view.Overlay.transform.localScale = new Vector3(0.95f, 0.95f, 1f);
                view.Overlay.color = Color.white;
                view.Overlay.sortingOrder = baseOrder + 2;

                SetBuildingProgressBar(view, Mathf.Max(0.08f, buildRatio), new Color(0.42f, 0.85f, 1f, 1f), baseOrder + 5);
            }
            else
            {
                // Stage 4: Mid-late construction (mid scaffold + clearer building preview)
                view.Main.sprite = _catalog.GetStaticSprite(assetId);
                view.Main.color = new Color(0.96f, 0.96f, 0.92f, 0.84f);
                view.Main.transform.localScale = new Vector3(BuildingVisualScale * 0.96f, BuildingVisualScale * 0.96f, 1f);

                view.Overlay.enabled = true;
                view.Overlay.sprite = _catalog.GetStaticSprite("stage_scaffold_mid");
                view.Overlay.transform.localPosition = Vector3.zero;
                view.Overlay.transform.localScale = new Vector3(1.0f, 1.0f, 1f);
                view.Overlay.color = Color.white;
                view.Overlay.sortingOrder = baseOrder + 2;

                SetBuildingProgressBar(view, buildRatio, new Color(0.45f, 0.95f, 0.55f, 1f), baseOrder + 5);
            }
        }

        private void SyncActiveBuildingVisuals(BuildingView view, BuildingInstance b, string assetId, int baseOrder, float tNow)
        {
            view.Overlay.enabled = false;
            view.Main.sprite = _catalog.GetStaticSprite(assetId);
            view.Main.transform.localScale = new Vector3(BuildingVisualScale, BuildingVisualScale, 1f);

            bool occludingShrimp = IsAnyShrimpBehindBuilding(b);
            Color baseTint = b.IsEnabled ? Color.white : new Color(0.7f, 0.7f, 0.75f, 1f);
            baseTint.a = occludingShrimp ? 0.48f : 1.0f;
            view.Main.color = baseTint;

            // Default: hide progress bar and particles
            view.ProgressBg.enabled = false;
            view.ProgressFill.enabled = false;
            view.Glow.enabled = false;
            view.Particle.enabled = false;

            // Stage 5 completion sparkle burst
            float sinceComplete = _sim.TotalSimSeconds - b.CompletedAtSimTime;
            if (sinceComplete >= 0f && sinceComplete <= 2.5f)
            {
                view.Particle.enabled = true;
                view.Particle.sprite = _catalog.GetStaticSprite("fx_sparkle");
                view.Particle.transform.localPosition = new Vector3(0f, 0.4f + sinceComplete * 0.35f, 0f);
                view.Particle.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
                view.Particle.color = new Color(1f, 0.95f, 0.55f, Mathf.Clamp01(1f - sinceComplete / 2.5f));
                view.Particle.sortingOrder = baseOrder + 12;
            }

            if (b.DefId == "factory" && b.State == BuildingState.Active)
            {
                SyncFactorySpecialVisuals(view, b, baseOrder, tNow);
            }
            else if (b.Renovated)
            {
                view.Glow.enabled = true;
                view.Glow.sprite = _catalog.GetStaticSprite("fx_sparkle");
                view.Glow.transform.localPosition = new Vector3(0f, 0.65f, 0f);
                view.Glow.transform.localScale = new Vector3(0.65f, 0.65f, 1f);
                view.Glow.color = new Color(1f, 0.90f, 0.45f, 0.55f + 0.25f * Mathf.Sin(tNow * 3.5f));
                view.Glow.sortingOrder = baseOrder + 6;
            }
        }

        private void SyncFactorySpecialVisuals(BuildingView view, BuildingInstance b, int baseOrder, float tNow)
        {
            var fState = _sim.Factory.GetVisualState(_sim, b.InstanceId);

            // Indicator crystal orb near upper eaves of factory
            view.Glow.enabled = true;
            view.Glow.sprite = _catalog.GetStaticSprite("fx_sparkle");
            view.Glow.transform.localPosition = new Vector3(0.05f, 0.88f, 0f);
            view.Glow.sortingOrder = baseOrder + 6;
            float pulse = 0.55f + 0.45f * Mathf.Sin(tNow * 5.0f);

            switch (fState)
            {
                case FactoryVisualState.Producing:
                    view.Glow.color = new Color(0.35f, 0.95f, 1.0f, 0.85f * pulse);
                    view.Glow.transform.localScale = new Vector3(0.95f, 0.95f, 1f);

                    // Rising bubbles
                    float cycle = (tNow * 0.7f) % 1.0f;
                    view.Particle.enabled = true;
                    view.Particle.sprite = _catalog.GetStaticSprite("fx_bubble");
                    view.Particle.transform.localPosition = new Vector3(0.18f * Mathf.Sin(tNow * 4f), 0.75f + cycle * 0.75f, 0f);
                    view.Particle.transform.localScale = new Vector3(0.75f, 0.75f, 1f);
                    view.Particle.color = new Color(0.78f, 0.96f, 1f, Mathf.Clamp01(1f - cycle));
                    view.Particle.sortingOrder = baseOrder + 10;

                    if (_sim.Factory.Queue.Count > 0)
                    {
                        var ord = _sim.Factory.Queue[0];
                        float ratio = Mathf.Clamp01(ord.ProgressSec / Mathf.Max(0.1f, ord.DurationSec));
                        SetBuildingProgressBar(view, ratio, new Color(0.96f, 0.45f, 0.68f, 1f), baseOrder + 8);
                    }
                    break;

                case FactoryVisualState.JustCompleted:
                    view.Glow.color = new Color(1.0f, 0.88f, 0.25f, 1f);
                    view.Glow.transform.localScale = new Vector3(1.1f, 1.1f, 1f);

                    // SW doorway birth sparkle
                    float sinceBirth = Mathf.Clamp01((_sim.TotalSimSeconds - _sim.Factory.LastBirthSimTime) / 4.0f);
                    view.Particle.enabled = true;
                    view.Particle.sprite = _catalog.GetStaticSprite("fx_sparkle");
                    view.Particle.transform.localPosition = new Vector3(-0.32f, -0.18f + sinceBirth * 0.45f, 0f);
                    view.Particle.transform.localScale = new Vector3(0.95f, 0.95f, 1f);
                    view.Particle.color = new Color(1f, 0.92f, 0.35f, Mathf.Clamp01(1.1f - sinceBirth));
                    view.Particle.sortingOrder = baseOrder + 12;
                    break;

                case FactoryVisualState.Ready:
                    view.Glow.color = new Color(0.38f, 0.95f, 0.52f, 0.9f);
                    view.Glow.transform.localScale = new Vector3(0.72f, 0.72f, 1f);
                    break;

                case FactoryVisualState.ReceivingMaterials:
                    view.Glow.color = new Color(1.0f, 0.75f, 0.28f, 0.78f * pulse);
                    view.Glow.transform.localScale = new Vector3(0.68f, 0.68f, 1f);
                    break;

                default:
                    view.Glow.color = new Color(0.55f, 0.65f, 0.78f, 0.50f);
                    view.Glow.transform.localScale = new Vector3(0.55f, 0.55f, 1f);
                    break;
            }
        }

        private static void SetBuildingProgressBar(BuildingView view, float ratio, Color fillColor, int sortOrder)
        {
            view.ProgressBg.enabled = true;
            view.ProgressBg.sortingOrder = sortOrder;

            view.ProgressFill.enabled = true;
            view.ProgressFill.color = fillColor;
            view.ProgressFill.sortingOrder = sortOrder + 1;
            float w = Mathf.Max(0.05f, 1.04f * Mathf.Clamp01(ratio));
            view.ProgressFill.transform.localScale = new Vector3(w, 0.09f, 1f);
            view.ProgressFill.transform.localPosition = new Vector3(-(1.04f - w) * 0.5f, 1.38f, 0f);
        }

        private bool IsAnyShrimpBehindBuilding(BuildingInstance b)
        {
            var center = b.FootprintCenterGrid;
            int bDepth = Projection.GetSortingOrder(center.x,center.y,110);
            for (int i = 0; i < _sim.Shrimp.Count; i++)
            {
                var s = _sim.Shrimp[i];
                if (_sim.SleepingAtHome(s)) continue;
                if (Projection.GetSortingOrder(s.GridPos.x,s.GridPos.y,20) < bDepth &&
                    s.GridPos.x >= b.GridX - 1.5f && s.GridPos.x <= b.GridX + b.Width + 0.5f &&
                    s.GridPos.y >= b.GridY - 1.5f && s.GridPos.y <= b.GridY + b.Height + 0.5f)
                {
                    return true;
                }
            }
            return false;
        }

        private void SyncShrimp(float minX, float maxX, float minY, float maxY)
        {
            while (_shrimpPool.Count < _sim.Shrimp.Count)
            {
                var go = new GameObject($"ShrimpView_{_shrimpPool.Count}");
                go.transform.SetParent(_shrimpRoot, false);
                var bodySr = go.AddComponent<SpriteRenderer>();

                var carryGo = new GameObject("CarriedItem");
                carryGo.transform.SetParent(go.transform, false);
                var carrySr = carryGo.AddComponent<SpriteRenderer>();
                carrySr.enabled = false;

                var emoteGo = new GameObject("Emote");
                emoteGo.transform.SetParent(go.transform, false);
                var emoteSr = emoteGo.AddComponent<SpriteRenderer>();
                emoteSr.enabled = false;

                _shrimpPool.Add(new ShrimpView
                {
                    Body = bodySr,
                    CarryItem = carrySr,
                    Emote = emoteSr
                });
            }

            _occupancy.Clear();
            float ease = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            int visCount = 0;
            for (int i = 0; i < _shrimpPool.Count; i++)
            {
                var sv = _shrimpPool[i];
                if (i >= _sim.Shrimp.Count)
                {
                    if (sv.Body.gameObject.activeSelf) sv.Body.gameObject.SetActive(false);
                    continue;
                }

                var agent = _sim.Shrimp[i];
                if (agent.ActivityState == ShrimpActivityState.OnExpedition)
                {
                    if (sv.Body.gameObject.activeSelf) sv.Body.gameObject.SetActive(false);
                    continue;
                }
                var home = _sim.SleepingAtHome(agent) ? _sim.GetBuilding(agent.HomeBuildingId) : null;
                Vector2 grid = home != null ? home.FootprintCenterGrid : DisplayGrid(agent);
                Vector2 offset = Vector2.zero;
                if (home == null)
                {
                    var key = new Vector3Int(Mathf.RoundToInt(grid.x), Mathf.RoundToInt(grid.y), (int)agent.CurrentLayer);
                    _occupancy.TryGetValue(key, out int rank);
                    _occupancy[key] = rank + 1;
                    _spacing.TryGetValue(agent, out var prior);
                    offset = Vector2.Lerp(prior, CrowdOffset(rank), ease);
                }
                _spacing[agent] = offset;
                Vector2 wp = ResidentAnchor(agent, grid, offset);
                bool vis = wp.x >= minX && wp.x <= maxX && wp.y >= minY && wp.y <= maxY;
                if (sv.Body.gameObject.activeSelf != vis) sv.Body.gameObject.SetActive(vis);
                if (!vis) continue;

                visCount++;

                sv.Body.transform.position = wp;
                sv.Body.transform.localScale = new Vector3(ShrimpVisualScale, ShrimpVisualScale, 1f);
                sv.Body.sprite = _catalog.GetShrimpFrame(agent.SpeciesId, Projection.Facing(agent.Facing), agent.Motion, agent.AnimTime, 7f);
                sv.Body.sortingOrder = Projection.GetSortingOrder(grid.x, grid.y, SeeThrough ? 16000 : 20);
                if (agent.IsImmobilized)
                    sv.Body.color = new Color(0.62f, 0.62f, 0.72f, 0.9f);
                else if (agent.CurrentLayer == WaterwayLayer.Underground && agent.Id != SelectedShrimpId)
                    sv.Body.color = new Color(0.82f, 0.72f, 1f, 0.68f);
                else
                    sv.Body.color = agent.Id == SelectedShrimpId ? new Color(1f, 1f, 0.72f, 1f) : Color.white;

                sv.Body.enabled = home == null;
                SyncCarriedOverlay(sv, agent);
                SyncShrimpEmote(sv, agent);
                if (home != null)
                {
                    sv.Emote.transform.localPosition = new Vector3(.24f,.96f,0);
                    sv.Emote.sortingOrder = 18000;
                }
            }
            VisibleShrimpCount = visCount;
            OffscreenShrimpCount = Mathf.Max(0, _sim.Shrimp.Count - visCount);
        }

        private void SyncCarriedOverlay(ShrimpView sv, ShrimpAgent agent)
        {
            var bsr = sv.CarryItem;
            if (!sv.Body.enabled || !agent.IsCarrying || agent.ActivityState == ShrimpActivityState.Eating)
            {
                if (bsr.enabled) bsr.enabled = false;
                return;
            }

            if (!bsr.enabled) bsr.enabled = true;
            var propSprite = _catalog.GetItem(agent.CarriedResourceId);
            bsr.sprite = propSprite != null ? propSprite : _catalog.GetFallbackWhiteSprite();
            bsr.color = Color.white;

            bsr.transform.localPosition = MouthOffset(Projection.Facing(agent.Facing));
            bsr.transform.localScale = new Vector3(1.68f, 1.68f, 1f);
            bsr.sortingOrder = sv.Body.sortingOrder + 1;
        }

        public static Vector2 MouthOffset(IsoDirection facing)
        {
            switch (facing)
            {
                case IsoDirection.S:
                case IsoDirection.SW: return new Vector2(-.36f, .19f);
                case IsoDirection.E:
                case IsoDirection.SE: return new Vector2(.36f, .19f);
                case IsoDirection.W:
                case IsoDirection.NW: return new Vector2(-.40f, .34f);
                default: return new Vector2(.40f, .34f);
            }
        }

        private void SyncShrimpEmote(ShrimpView sv, ShrimpAgent agent)
        {
            var esr = sv.Emote;
            var emoteId = Emote(agent, out float floatAmp, out float bobSpeed, out float emoteScale);
            ApplyEmote(esr, sv, agent, emoteId, floatAmp, bobSpeed, emoteScale);
        }

        internal static string Emote(ShrimpAgent agent, out float floatAmp, out float bobSpeed, out float emoteScale)
        {
            string emoteId = null;
            floatAmp = 0.04f;
            bobSpeed = 4.5f;
            emoteScale = 0.8f;

            if (agent.IsImmobilized)
            {
                emoteId = "fx_immobilized";
                floatAmp = 0.03f;
            }
            else if (agent.ActivityState == ShrimpActivityState.Sleeping)
            {
                emoteId = "fx_zzz";
            }
            else if (agent.ActivityState == ShrimpActivityState.Eating)
            {
                emoteId = "fx_sparkle";
            }
            else if (agent.ActivityState == ShrimpActivityState.MovingToSocial)
            {
                emoteId = agent.CurrentSocialKind == SocialActivityKind.CaretakerHelp ? "fx_heart" : "fx_bubble";
                floatAmp = 0.05f;
                bobSpeed = 7.0f;
            }
            else if (agent.ActivityState == ShrimpActivityState.Recreating)
            {
                if (agent.CurrentSocialKind == SocialActivityKind.CaretakerHelp)
                {
                    emoteId = "fx_heart";
                    emoteScale = 0.9f;
                }
                else if (agent.CurrentSocialKind == SocialActivityKind.PeerChat)
                {
                    emoteId = agent.GetAffinity(agent.SocialTargetShrimpId) >= ShrimpAgent.CloseFriendThreshold
                        ? "fx_heart"
                        : "fx_bubble";
                }
                else
                {
                    emoteId = "fx_sparkle";
                }
            }
            else if (agent.Hunger >= 70f)
            {
                emoteId = "fx_hungry";
                floatAmp = 0.025f;
            }
            else if (agent.Fatigue >= 70f)
            {
                emoteId = "fx_sweat";
                floatAmp = 0.025f;
            }
            else if (agent.IsInShrimpTrain)
            {
                emoteId = "fx_sparkle";
                floatAmp = 0.03f;
                bobSpeed = 8.0f;
                emoteScale = 0.65f;
            }

            return emoteId;
        }

        private void ApplyEmote(SpriteRenderer esr, ShrimpView sv, ShrimpAgent agent, string emoteId, float floatAmp, float bobSpeed, float emoteScale)
        {
            if (string.IsNullOrEmpty(emoteId))
            {
                if (esr.enabled) esr.enabled = false;
                return;
            }

            if (!esr.enabled) esr.enabled = true;
            esr.sprite = _catalog.GetStaticSprite(emoteId);
            esr.transform.localPosition = new Vector3(0f, 0.56f + Mathf.Sin(agent.AnimTime * bobSpeed) * floatAmp, 0f);
            esr.transform.localScale = new Vector3(emoteScale, emoteScale, 1f);
            esr.sortingOrder = sv.Body.sortingOrder + 3;
        }

        public static Vector2 CrowdOffset(int rank)
        {
            if (rank <= 0) return Vector2.zero;
            float angle = (rank-1) * 2.399963f;
            float radius = Mathf.Min(.53f, .225f + .045f * rank);
            return new Vector2(Mathf.Cos(angle)*radius, Mathf.Sin(angle)*radius*.56f);
        }

        private Vector2 ResidentAnchor(ShrimpAgent agent, Vector2 grid, Vector2 spacing)
        {
            float lift = (int)agent.CurrentLayer * .10f;
            if (agent.ActivityState == ShrimpActivityState.Eating)
                lift += Mathf.Abs(Mathf.Sin(agent.AnimTime * 8f)) * .04f;
            return Projection.GridToWorld(grid) + spacing + new Vector2(0,lift);
        }

        public Vector2 ResidentWorldPosition(ShrimpAgent s)
        {
            var home = _sim.SleepingAtHome(s) ? _sim.GetBuilding(s.HomeBuildingId) : null;
            if (home != null) return Projection.GridToWorld(home.FootprintCenterGrid);
            _spacing.TryGetValue(s, out var offset);
            return ResidentAnchor(s, DisplayGrid(s), offset);
        }

        private void SyncSelectionHighlight()
        {
            if (SelectedShrimpId >= 0)
            {
                var s = _sim.GetShrimp(SelectedShrimpId);
                if (s != null)
                {
                    Vector2 wp = ResidentWorldPosition(s);
                    _selectionRing.gameObject.SetActive(true);
                    _selectionRing.transform.position = new Vector3(wp.x, wp.y, 0f);
                    _selectionRing.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
                    return;
                }
            }
            if (SelectedBuildingId >= 0)
            {
                var b = _sim.GetBuilding(SelectedBuildingId);
                if (b != null)
                {
                    Vector2 wp = Projection.GridToWorld(b.FootprintCenterGrid);
                    _selectionRing.gameObject.SetActive(true);
                    _selectionRing.transform.position = new Vector3(wp.x, wp.y, 0f);
                    _selectionRing.transform.localScale = new Vector3(b.Width, b.Height, 1f);
                    return;
                }
            }
            _selectionRing.gameObject.SetActive(false);
        }

        private void SyncDebugPaths()
        {
            bool show = _sim.DebugSettings.ShowPaths;
            int needed = show ? Mathf.Min(32, _sim.Shrimp.Count) : 0;
            while (_pathLinePool.Count < needed)
            {
                var go = new GameObject($"PathLine_{_pathLinePool.Count}");
                go.transform.SetParent(_overlayRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.startWidth = 0.03f;
                lr.endWidth = 0.03f;
                lr.material = new Material(Shader.Find("Sprites/Default"));
                lr.startColor = new Color(0.2f, 0.95f, 1f, 0.7f);
                lr.endColor = new Color(1f, 0.85f, 0.2f, 0.7f);
                lr.sortingOrder = 26000;
                _pathLinePool.Add(lr);
            }

            for (int i = 0; i < _pathLinePool.Count; i++)
            {
                var lr = _pathLinePool[i];
                if (!show || i >= needed || _sim.Shrimp[i].Path.Count == 0)
                {
                    lr.enabled = false;
                    continue;
                }
                var s = _sim.Shrimp[i];
                int remain = Mathf.Max(0, s.Path.Count - s.PathIndex);
                if (remain <= 0)
                {
                    lr.enabled = false;
                    continue;
                }
                lr.enabled = true;
                lr.positionCount = remain + 1;
                Vector2 wp0 = ResidentWorldPosition(s);
                lr.SetPosition(0, new Vector3(wp0.x, wp0.y, 0f));
                for (int p = 0; p < remain; p++)
                {
                    Vector2 wp = Projection.GridToWorld(s.Path[s.PathIndex + p]);
                    lr.SetPosition(p + 1, new Vector3(wp.x, wp.y, 0f));
                }
            }
        }

        private Sprite GetTerrainSprite(int x, int y)
        {
            var ground = _sim.Map.GetTile(x,y).Terrain;
            int patch = unchecked(((x/3)*73856093 ^ (y/3)*19349663 ^ (x+y)*17) >> 2) & 3;
            _groundColors[y*_sim.Map.Width+x] = ground != TerrainType.Grass ? Color.white : patch switch
            {
                0 => new Color(.92f,.97f,1f),
                1 => new Color(1f,.98f,.88f),
                2 => new Color(.96f,1f,.94f),
                _ => Color.white
            };
            if (ground == TerrainType.Water)
            {
                int depth = _sim.Map.EdgeDistance(x,y);
                if (depth < WorldMap.CoastWidth)
                    _groundColors[y*_sim.Map.Width+x].a = .12f + depth * .18f;
            }
            string lid = ground == TerrainType.Road ? $"tile_road_mask_{Projection.Mask(IsoAutoTiler.ComputeRoadMask(_sim.Map,x,y)):00}" : IsoAutoTiler.ResolveTerrainSpriteId(_sim.Map, x, y);
            return _catalog.GetStaticSprite(lid);
        }

        private Sprite GetNatureSprite(TerrainType terrain, int remaining, int maxAmount, bool beingGathered)
        {
            switch (terrain)
            {
                case TerrainType.Forest:
                    if (remaining <= 0) return _catalog.GetStaticSprite("nat_tree_depleted");
                    if (maxAmount > 0 && remaining < maxAmount / 2) return _catalog.GetStaticSprite("nat_tree_sprout");
                    return _catalog.GetStaticSprite("nat_tree");
                case TerrainType.Rock:
                    if (remaining <= 0) return _catalog.GetStaticSprite("nat_rock_depleted");
                    if (maxAmount > 0 && remaining < maxAmount / 2) return _catalog.GetStaticSprite("nat_rock_regen");
                    return _catalog.GetStaticSprite("nat_rock");
                case TerrainType.Water:
                    return _catalog.GetStaticSprite("nat_spring");
                default:
                    return null;
            }
        }
    }
}
