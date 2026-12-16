using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Simulates waterway temperature, water quality, mist confluence, closed canal loops,
    /// waterwheel hydro-power, warm-water greenhouses, purifier network restoration,
    /// and continuous port-to-coast expedition connections.
    /// </summary>
    public class WaterFlowSystem
    {
        public readonly HashSet<int> PoweredBuildingIds = new HashSet<int>();
        public readonly HashSet<int> GreenhouseFarmIds = new HashSet<int>();
        public readonly HashSet<ExpeditionDirection> ConnectedEdges = new HashSet<ExpeditionDirection>();
        public readonly HashSet<ExpeditionDirection> ShorelineEdges = new HashSet<ExpeditionDirection>();

        public float AverageWaterQuality { get; private set; } = 85f;
        public bool IsMistDetected { get; private set; }
        public bool IsCanalLoopDetected { get; private set; }
        public bool IsFloatingDiningDetected { get; private set; }
        public bool IsIslandDetected { get; private set; }
        public bool IsNorthRouteThawed { get; private set; }
        public bool HasWaterPurifierOnCanal { get; private set; }

        public float AccumSec
        {
            get => _accumSec;
            set => _accumSec = Mathf.Max(0f, value);
        }

        private float _accumSec;
        private int _cachedWwVersion = -1;
        private int _cachedMapVersion = -1;
        private int _cachedBldgVersion = -1;
        private float[] _tempA;
        private float[] _tempB;
        private float[] _qualA;
        private float[] _qualB;
        private int[] _deg;
        private bool[] _loopMask;
        private bool[] _visited;
        private bool[] _portReachableMask;
        private bool[] _purifierReachableMask;
        private bool _cachedIslandDetected;
        private bool _cachedFloatingDiningDetected;

        private readonly Queue<int> _queue = new Queue<int>(256);
        private readonly List<int> _activeCanals = new List<int>(256);
        private readonly List<int> _hotTiles = new List<int>(64);
        private readonly List<int> _coldTiles = new List<int>(64);
        private readonly List<int> _purifierTiles = new List<int>(64);
        private readonly List<Vector2Int> _wheelPowerSourceTiles = new List<Vector2Int>(16);
        private readonly List<BuildingInstance> _activeFarms = new List<BuildingInstance>(16);
        private readonly List<BuildingInstance> _activeProcesses = new List<BuildingInstance>(32);

        private static readonly int[] Dx4 = { 1, -1, 0, 0 };
        private static readonly int[] Dy4 = { 0, 0, 1, -1 };

        internal static bool InWheelRange(int x, int y, BuildingInstance p) =>
            x >= p.GridX - 2 && x <= p.GridX + p.Width + 1 &&
            y >= p.GridY - 2 && y <= p.GridY + p.Height + 1;

        public void Reset()
        {
            _accumSec = 0f;
            _cachedWwVersion = -1;
            _cachedMapVersion = -1;
            _cachedBldgVersion = -1;
            _cachedIslandDetected = false;
            _cachedFloatingDiningDetected = false;
            PoweredBuildingIds.Clear();
            GreenhouseFarmIds.Clear();
            ConnectedEdges.Clear();
            ShorelineEdges.Clear();
            _activeCanals.Clear();
            AverageWaterQuality = 85f;
            IsMistDetected = false;
            IsCanalLoopDetected = false;
            IsFloatingDiningDetected = false;
            IsIslandDetected = false;
            IsNorthRouteThawed = false;
            HasWaterPurifierOnCanal = false;
        }

        public void Tick(SimulationEngine sim, float dt)
        {
            if (sim == null) return;
            _accumSec += dt;
            if (_accumSec < 1.0f) return;
            _accumSec = 0f;
            Evaluate(sim, true);
        }

        public void ForceEvaluate(SimulationEngine sim)
        {
            if (sim == null) return;
            _accumSec = 0f;
            Evaluate(sim, true);
        }

        public void RestoreDerivedState(SimulationEngine sim)
        {
            if (sim == null) return;
            _cachedWwVersion = -1;
            _cachedMapVersion = -1;
            _cachedBldgVersion = -1;
            Evaluate(sim, false);
        }

        private void EnsureBuffers(int len)
        {
            if (_tempA != null && _tempA.Length == len) return;
            _tempA = new float[len];
            _tempB = new float[len];
            _qualA = new float[len];
            _qualB = new float[len];
            _deg = new int[len];
            _loopMask = new bool[len];
            _visited = new bool[len];
            _portReachableMask = new bool[len];
            _purifierReachableMask = new bool[len];
        }

        private bool TopologyIsCurrent(SimulationEngine sim) =>
            sim.WaterwayVersion == _cachedWwVersion &&
            sim.Map.MapVersion == _cachedMapVersion &&
            sim.BuildingLayoutVersion == _cachedBldgVersion;

        public void RefreshTopologyIfNeeded(SimulationEngine sim)
        {
            if (!TopologyIsCurrent(sim)) Evaluate(sim, false);
        }

        private void RebuildStaticTopologyIfNeeded(SimulationEngine sim)
        {
            if (TopologyIsCurrent(sim)) return;

            _cachedWwVersion = sim.WaterwayVersion;
            _cachedMapVersion = sim.Map.MapVersion;
            _cachedBldgVersion = sim.BuildingLayoutVersion;

            var map = sim.Map;
            var ww = map.Waterways;
            int w = map.Width;
            int h = map.Height;
            int len = w * h;

            _activeCanals.Clear();
            ShorelineEdges.Clear();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!ww.HasWaterway(x, y, WaterwayLayer.Surface)) continue;
                    _activeCanals.Add(y * w + x);
                    AddCoastalDirections(x, y, w, h, ShorelineEdges);
                }
            }

            DetectClosedLoops(w, h, ww);

            _cachedIslandDetected = false;
            DetectIslandHousing(sim, w, h, ww);

            _cachedFloatingDiningDetected = false;
            _wheelPowerSourceTiles.Clear();
            _activeFarms.Clear();
            _activeProcesses.Clear();
            PoweredBuildingIds.Clear();

            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;

                bool touchesCanal = false;
                int perimeterCount = 0;
                int perimeterWaterCount = 0;

                for (int ty = b.GridY - 1; ty <= b.GridY + b.Height; ty++)
                {
                    for (int tx = b.GridX - 1; tx <= b.GridX + b.Width; tx++)
                    {
                        if (b.ContainsTile(tx, ty) || !map.InBounds(tx, ty)) continue;
                        bool isCardinalAdj =
                            ((tx >= b.GridX && tx < b.GridX + b.Width) && (ty == b.GridY - 1 || ty == b.GridY + b.Height)) ||
                            ((ty >= b.GridY && ty < b.GridY + b.Height) && (tx == b.GridX - 1 || tx == b.GridX + b.Width));
                        if (!isCardinalAdj) continue;

                        perimeterCount++;
                        if (!ww.HasWaterway(tx, ty, WaterwayLayer.Surface)) continue;
                        touchesCanal = true;
                        perimeterWaterCount++;
                    }
                }

                if (b.DefId == "waterwheel" && touchesCanal)
                    _wheelPowerSourceTiles.Add(new Vector2Int(b.GridX, b.GridY));
                else if (b.DefId == "farm")
                    _activeFarms.Add(b);
                else if (b.DefId == "mill" || b.DefId == "lumbermill" || b.DefId == "refinery")
                    _activeProcesses.Add(b);
                else if (b.DefId == "dining" && perimeterCount > 0 && perimeterWaterCount * 10 >= perimeterCount * 6)
                    _cachedFloatingDiningDetected = true;
            }

            for (int i = 0; i < _activeProcesses.Count; i++)
            {
                var p = _activeProcesses[i];
                for (int wi = 0; wi < _wheelPowerSourceTiles.Count; wi++)
                {
                    var wt = _wheelPowerSourceTiles[wi];
                    if (InWheelRange(wt.x, wt.y, p))
                    {
                        PoweredBuildingIds.Add(p.InstanceId);
                        break;
                    }
                }
            }

            // Compute port-to-coast continuous canal BFS
            Array.Clear(_portReachableMask, 0, len);
            ConnectedEdges.Clear();
            _queue.Clear();

            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.DefId != "expedition_port" || b.State != BuildingState.Active || !b.IsEnabled) continue;

                for (int ty = b.GridY - 1; ty <= b.GridY + b.Height; ty++)
                {
                    for (int tx = b.GridX - 1; tx <= b.GridX + b.Width; tx++)
                    {
                        if (b.ContainsTile(tx, ty) || !map.InBounds(tx, ty)) continue;
                        bool isCardinalAdj =
                            ((tx >= b.GridX && tx < b.GridX + b.Width) && (ty == b.GridY - 1 || ty == b.GridY + b.Height)) ||
                            ((ty >= b.GridY && ty < b.GridY + b.Height) && (tx == b.GridX - 1 || tx == b.GridX + b.Width));
                        if (!isCardinalAdj || !ww.HasWaterway(tx, ty, WaterwayLayer.Surface)) continue;

                        int idx = ty * w + tx;
                        if (!_portReachableMask[idx])
                        {
                            _portReachableMask[idx] = true;
                            _queue.Enqueue(idx);
                        }
                    }
                }
            }

            while (_queue.Count > 0)
            {
                int cur = _queue.Dequeue();
                int cx = cur % w;
                int cy = cur / w;
                AddCoastalDirections(cx, cy, w, h, ConnectedEdges);

                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + Dx4[k];
                    int ny = cy + Dy4[k];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                    int nIdx = ny * w + nx;
                    if (_portReachableMask[nIdx] || !ww.HasWaterway(nx, ny, WaterwayLayer.Surface)) continue;
                    _portReachableMask[nIdx] = true;
                    _queue.Enqueue(nIdx);
                }
            }
        }

        private void Evaluate(SimulationEngine sim, bool applyAmbientDecay)
        {
            var map = sim.Map;
            var ww = map.Waterways;
            int w = map.Width;
            int h = map.Height;
            int len = w * h;
            EnsureBuffers(len);

            RebuildStaticTopologyIfNeeded(sim);

            GreenhouseFarmIds.Clear();
            _hotTiles.Clear();
            _coldTiles.Clear();
            _purifierTiles.Clear();
            IsMistDetected = false;
            IsCanalLoopDetected = false;
            IsFloatingDiningDetected = _cachedFloatingDiningDetected;
            IsIslandDetected = _cachedIslandDetected;
            IsNorthRouteThawed = false;
            HasWaterPurifierOnCanal = false;

            float popLoad = applyAmbientDecay ? Math.Max(0, sim.Shrimp.Count - 28) * 0.04f : 0f;
            for (int ci = 0; ci < _activeCanals.Count; ci++)
            {
                int idx = _activeCanals[ci];
                int x = idx % w;
                int y = idx / w;
                var cell = ww.GetCell(x, y, WaterwayLayer.Surface);
                _tempA[idx] = applyAmbientDecay ? Mathf.Lerp(cell.WaterTemp, 50f, 0.05f) : cell.WaterTemp;
                _qualA[idx] = applyAmbientDecay ? Mathf.Clamp(cell.WaterQuality - popLoad, 15f, 100f) : cell.WaterQuality;
            }

            // Facility emitters (bathhouse, cold_bath, water_purifier)
            int activePurifierCount = 0;
            int totalActivePurifiers = 0;
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                if (b.DefId != "bathhouse" && b.DefId != "cold_bath" && b.DefId != "water_purifier") continue;
                if (b.DefId == "water_purifier") totalActivePurifiers++;

                bool purifierTouched = false;
                for (int ty = b.GridY - 1; ty <= b.GridY + b.Height; ty++)
                {
                    for (int tx = b.GridX - 1; tx <= b.GridX + b.Width; tx++)
                    {
                        if (b.ContainsTile(tx, ty) || !map.InBounds(tx, ty)) continue;
                        bool isCardinalAdj =
                            ((tx >= b.GridX && tx < b.GridX + b.Width) && (ty == b.GridY - 1 || ty == b.GridY + b.Height)) ||
                            ((ty >= b.GridY && ty < b.GridY + b.Height) && (tx == b.GridX - 1 || tx == b.GridX + b.Width));
                        if (!isCardinalAdj || !ww.HasWaterway(tx, ty, WaterwayLayer.Surface)) continue;

                        int cIdx = ty * w + tx;
                        switch (b.DefId)
                        {
                            case "bathhouse":
                                if (applyAmbientDecay)
                                {
                                    _tempA[cIdx] = Mathf.Max(_tempA[cIdx], 85f);
                                    _qualA[cIdx] = Mathf.Max(30f, _qualA[cIdx] - 3f);
                                }
                                _hotTiles.Add(cIdx);
                                break;
                            case "cold_bath":
                                if (applyAmbientDecay)
                                    _tempA[cIdx] = Mathf.Min(_tempA[cIdx], 15f);
                                _coldTiles.Add(cIdx);
                                break;
                            case "water_purifier":
                                if (applyAmbientDecay)
                                    _qualA[cIdx] = 98f;
                                _purifierTiles.Add(cIdx);
                                HasWaterPurifierOnCanal = true;
                                purifierTouched = true;
                                break;
                        }
                    }
                }
                if (purifierTouched) activePurifierCount++;
            }

            if (applyAmbientDecay)
            {
                // Propagate purification reachability across connected canal network
                if (HasWaterPurifierOnCanal && _purifierTiles.Count > 0)
                {
                    Array.Clear(_purifierReachableMask, 0, len);
                    _queue.Clear();
                    for (int pi = 0; pi < _purifierTiles.Count; pi++)
                    {
                        int pIdx = _purifierTiles[pi];
                        if (!_purifierReachableMask[pIdx])
                        {
                            _purifierReachableMask[pIdx] = true;
                            _queue.Enqueue(pIdx);
                        }
                    }
                    while (_queue.Count > 0)
                    {
                        int cur = _queue.Dequeue();
                        int cx = cur % w;
                        int cy = cur / w;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = cx + Dx4[k];
                            int ny = cy + Dy4[k];
                            if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                            int nIdx = ny * w + nx;
                            if (!_purifierReachableMask[nIdx] && ww.HasWaterway(nx, ny, WaterwayLayer.Surface))
                            {
                                _purifierReachableMask[nIdx] = true;
                                _queue.Enqueue(nIdx);
                            }
                        }
                    }

                    // Additional canal-fed plants also improve runoff into isolated branches.
                    float runoffCap = 82f + 2f * Mathf.Min(4, activePurifierCount);
                    float networkLift = Mathf.Min(9.0f, activePurifierCount * 2.5f);
                    float watershedLift = totalActivePurifiers > 0 ? Mathf.Min(4.5f, totalActivePurifiers * 1.4f) : 0f;
                    for (int ci = 0; ci < _activeCanals.Count; ci++)
                    {
                        int idx = _activeCanals[ci];
                        if (_purifierReachableMask[idx])
                            _qualA[idx] = Mathf.Min(94f, _qualA[idx] + networkLift);
                        else if (watershedLift > 0f)
                            _qualA[idx] = Mathf.Min(runoffCap, _qualA[idx] + watershedLift);
                    }
                }
                else if (totalActivePurifiers > 0)
                {
                    float watershedLift = Mathf.Min(4.5f, totalActivePurifiers * 1.4f);
                    for (int ci = 0; ci < _activeCanals.Count; ci++)
                    {
                        int idx = _activeCanals[ci];
                        _qualA[idx] = Mathf.Min(82f, _qualA[idx] + watershedLift);
                    }
                }

                // Propagate temperature and water quality downstream strictly over active canal cells
                for (int pass = 0; pass < 6; pass++)
                {
                    for (int ci = 0; ci < _activeCanals.Count; ci++)
                    {
                        int idx = _activeCanals[ci];
                        _tempB[idx] = _tempA[idx];
                        _qualB[idx] = _qualA[idx];
                    }

                    for (int ci = 0; ci < _activeCanals.Count; ci++)
                    {
                        int idx = _activeCanals[ci];
                        int x = idx % w;
                        int y = idx / w;
                        var c = ww.GetCell(x, y, WaterwayLayer.Surface);

                        if (c.FlowDirX != 0 || c.FlowDirY != 0)
                        {
                            int nx = x + c.FlowDirX;
                            int ny = y + c.FlowDirY;
                            if (nx >= 0 && nx < w && ny >= 0 && ny < h && ww.HasWaterway(nx, ny, WaterwayLayer.Surface))
                            {
                                int nIdx = ny * w + nx;
                                _tempB[nIdx] = Mathf.Lerp(_tempB[nIdx], _tempA[idx], 0.62f);
                                _qualB[nIdx] = Mathf.Lerp(_qualB[nIdx], _qualA[idx], 0.55f);
                            }
                        }

                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + Dx4[k];
                            int ny = y + Dy4[k];
                            if (nx < 0 || nx >= w || ny < 0 || ny >= h || !ww.HasWaterway(nx, ny, WaterwayLayer.Surface)) continue;
                            int nIdx = ny * w + nx;
                            _tempB[nIdx] = Mathf.Lerp(_tempB[nIdx], _tempA[idx], 0.24f);
                            _qualB[nIdx] = Mathf.Lerp(_qualB[nIdx], _qualA[idx], 0.20f);
                        }
                    }

                    for (int ci = 0; ci < _activeCanals.Count; ci++)
                    {
                        int idx = _activeCanals[ci];
                        _tempA[idx] = _tempB[idx];
                        _qualA[idx] = _qualB[idx];
                    }

                    for (int i = 0; i < _hotTiles.Count; i++)
                    {
                        int idx = _hotTiles[i];
                        _tempA[idx] = Mathf.Max(_tempA[idx], 85f);
                    }
                    for (int i = 0; i < _coldTiles.Count; i++)
                    {
                        int idx = _coldTiles[i];
                        _tempA[idx] = Mathf.Min(_tempA[idx], 15f);
                    }
                    for (int i = 0; i < _purifierTiles.Count; i++)
                    {
                        int idx = _purifierTiles[i];
                        _qualA[idx] = 98f;
                    }
                }
            }

            // Commit water properties (or read back untouched saved values on load) & compute derived states
            float qualSum = 0f;
            int canalCount = _activeCanals.Count;
            bool northConnected = ConnectedEdges.Contains(ExpeditionDirection.North);

            for (int ci = 0; ci < canalCount; ci++)
            {
                int idx = _activeCanals[ci];
                int x = idx % w;
                int y = idx / w;
                var cell = ww.GetCell(x, y, WaterwayLayer.Surface);

                float tHere = _tempA[idx];
                float qHere = _qualA[idx];
                bool hasMist = false;

                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dx4[k];
                    int ny = y + Dy4[k];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h || !ww.HasWaterway(nx, ny, WaterwayLayer.Surface)) continue;
                    float nt = _tempA[ny * w + nx];
                    if ((nt >= 62f && tHere <= 48f) || (nt <= 38f && tHere >= 52f) || Math.Abs(nt - tHere) >= 24f)
                    {
                        hasMist = true;
                        IsMistDetected = true;
                        break;
                    }
                }

                bool isLoop = _loopMask[idx];
                if (isLoop) IsCanalLoopDetected = true;

                if (applyAmbientDecay)
                {
                    bool hasFlow = cell.FlowDirX != 0 || cell.FlowDirY != 0;
                    float spd = 1.0f;
                    if (hasFlow) spd = isLoop ? 1.25f : 1.15f;
                    ww.SetWaterProperties(x, y, qHere, tHere, hasMist, isLoop, spd, WaterwayLayer.Surface);
                }

                qualSum += qHere;

                if (northConnected && _portReachableMask[idx] && y <= 4 && tHere >= 60f)
                    IsNorthRouteThawed = true;
            }

            AverageWaterQuality = canalCount > 0 ? qualSum / canalCount : 85f;

            for (int i = 0; i < _activeFarms.Count; i++)
            {
                var f = _activeFarms[i];
                if (!f.IsEnabled) continue;
                bool hasWarmClean = false;
                for (int ty = f.GridY - 1; ty <= f.GridY + f.Height && !hasWarmClean; ty++)
                {
                    for (int tx = f.GridX - 1; tx <= f.GridX + f.Width; tx++)
                    {
                        if (f.ContainsTile(tx, ty) || !map.InBounds(tx, ty)) continue;
                        if (!ww.HasWaterway(tx, ty, WaterwayLayer.Surface)) continue;
                        int cIdx = ty * w + tx;
                        if (_tempA[cIdx] >= 65f && _qualA[cIdx] >= 60f)
                        {
                            hasWarmClean = true;
                            break;
                        }
                    }
                }
                if (hasWarmClean)
                    GreenhouseFarmIds.Add(f.InstanceId);
            }
        }

        private static void AddCoastalDirections(int x, int y, int w, int h, HashSet<ExpeditionDirection> dest)
        {
            if (y <= 4) dest.Add(ExpeditionDirection.North);
            if (x >= w - 5) dest.Add(ExpeditionDirection.East);
            if (y >= h - 5) dest.Add(ExpeditionDirection.South);
            if (x <= 4) dest.Add(ExpeditionDirection.West);
            if (x >= w - 6 && y <= 5) dest.Add(ExpeditionDirection.NorthEast);
            if (x >= w - 6 && y >= h - 6) dest.Add(ExpeditionDirection.SouthEast);
            if (x <= 5 && y >= h - 6) dest.Add(ExpeditionDirection.SouthWest);
            if (x <= 5 && y <= 5) dest.Add(ExpeditionDirection.NorthWest);
        }

        private void DetectClosedLoops(int w, int h, WaterwayNetwork ww)
        {
            int len = w * h;
            Array.Clear(_deg, 0, len);
            Array.Clear(_loopMask, 0, len);
            _queue.Clear();

            for (int ci = 0; ci < _activeCanals.Count; ci++)
            {
                int idx = _activeCanals[ci];
                int x = idx % w;
                int y = idx / w;
                int d = 0;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dx4[k];
                    int ny = y + Dy4[k];
                    if (nx >= 0 && nx < w && ny >= 0 && ny < h && ww.HasWaterway(nx, ny, WaterwayLayer.Surface))
                        d++;
                }
                _deg[idx] = d;
                _loopMask[idx] = d >= 2;
                if (d == 1) _queue.Enqueue(idx);
            }

            while (_queue.Count > 0)
            {
                int idx = _queue.Dequeue();
                int x = idx % w;
                int y = idx / w;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + Dx4[k];
                    int ny = y + Dy4[k];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                    int nIdx = ny * w + nx;
                    if (!_loopMask[nIdx]) continue;
                    _deg[nIdx]--;
                    if (_deg[nIdx] <= 1)
                    {
                        _loopMask[nIdx] = false;
                        _queue.Enqueue(nIdx);
                    }
                }
            }

            Array.Clear(_visited, 0, len);
            var comp = new List<int>(32);
            for (int ci = 0; ci < _activeCanals.Count; ci++)
            {
                int i = _activeCanals[ci];
                if (!_loopMask[i] || _visited[i]) continue;
                comp.Clear();
                _queue.Clear();
                _queue.Enqueue(i);
                _visited[i] = true;
                while (_queue.Count > 0)
                {
                    int cur = _queue.Dequeue();
                    comp.Add(cur);
                    int cx = cur % w;
                    int cy = cur / w;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = cx + Dx4[k];
                        int ny = cy + Dy4[k];
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        int nIdx = ny * w + nx;
                        if (_loopMask[nIdx] && !_visited[nIdx])
                        {
                            _visited[nIdx] = true;
                            _queue.Enqueue(nIdx);
                        }
                    }
                }

                bool validLoop = comp.Count >= 8;
                if (validLoop)
                {
                    int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                    int solid2x2 = 0;
                    for (int c = 0; c < comp.Count; c++)
                    {
                        int tx = comp[c] % w;
                        int ty = comp[c] / w;
                        if (tx < minX) minX = tx;
                        if (tx > maxX) maxX = tx;
                        if (ty < minY) minY = ty;
                        if (ty > maxY) maxY = ty;

                        if (IsPartOfSolid2x2Block(w, h, ww, tx, ty))
                            solid2x2++;
                    }

                    bool hasHollowInterior = false;
                    if (maxX - minX >= 2 && maxY - minY >= 2 && solid2x2 * 2 < comp.Count)
                    {
                        for (int ty = minY + 1; ty < maxY && !hasHollowInterior; ty++)
                        {
                            for (int tx = minX + 1; tx < maxX; tx++)
                            {
                                if (!ww.HasWaterway(tx, ty, WaterwayLayer.Surface))
                                {
                                    hasHollowInterior = true;
                                    break;
                                }
                            }
                        }
                    }
                    validLoop = hasHollowInterior;
                }

                if (!validLoop)
                {
                    for (int c = 0; c < comp.Count; c++)
                        _loopMask[comp[c]] = false;
                }
            }
        }

        private static bool IsPartOfSolid2x2Block(int w, int h, WaterwayNetwork ww, int x, int y)
        {
            for (int oy = -1; oy <= 0; oy++)
            {
                for (int ox = -1; ox <= 0; ox++)
                {
                    int bx = x + ox;
                    int by = y + oy;
                    if (bx < 0 || by < 0 || bx + 1 >= w || by + 1 >= h) continue;
                    if (ww.HasWaterway(bx, by, WaterwayLayer.Surface) &&
                        ww.HasWaterway(bx + 1, by, WaterwayLayer.Surface) &&
                        ww.HasWaterway(bx, by + 1, WaterwayLayer.Surface) &&
                        ww.HasWaterway(bx + 1, by + 1, WaterwayLayer.Surface))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void DetectIslandHousing(SimulationEngine sim, int w, int h, WaterwayNetwork ww)
        {
            var houses = new List<BuildingInstance>();
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.DefId == "house" && b.State == BuildingState.Active)
                    houses.Add(b);
            }
            if (houses.Count == 0) return;

            int len = w * h;
            Array.Clear(_visited, 0, len);
            _queue.Clear();

            for (int x = 0; x < w; x++)
            {
                TrySeedDryLand(sim.Map, ww, x, 0, w);
                TrySeedDryLand(sim.Map, ww, x, h - 1, w);
            }
            for (int y = 1; y < h - 1; y++)
            {
                TrySeedDryLand(sim.Map, ww, 0, y, w);
                TrySeedDryLand(sim.Map, ww, w - 1, y, w);
            }

            while (_queue.Count > 0)
            {
                int cur = _queue.Dequeue();
                int cx = cur % w;
                int cy = cur / w;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + Dx4[k];
                    int ny = cy + Dy4[k];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                    TrySeedDryLand(sim.Map, ww, nx, ny, w);
                }
            }

            for (int i = 0; i < houses.Count; i++)
            {
                var hb = houses[i];
                for (int ty = hb.GridY - 1; ty <= hb.GridY + hb.Height; ty++)
                {
                    for (int tx = hb.GridX - 1; tx <= hb.GridX + hb.Width; tx++)
                    {
                        if (!sim.Map.InBounds(tx, ty) || hb.ContainsTile(tx, ty)) continue;
                        var tile = sim.Map.GetTile(tx, ty);
                        if (tile.IsWalkable && !ww.HasWaterway(tx, ty, WaterwayLayer.Surface) && !_visited[ty * w + tx])
                        {
                            _cachedIslandDetected = true;
                            return;
                        }
                    }
                }
            }
        }

        private void TrySeedDryLand(WorldMap map, WaterwayNetwork ww, int x, int y, int w)
        {
            int idx = y * w + x;
            if (_visited[idx]) return;
            var t = map.GetTile(x, y);
            if (!t.IsWalkable || ww.HasWaterway(x, y, WaterwayLayer.Surface)) return;
            _visited[idx] = true;
            _queue.Enqueue(idx);
        }
    }
}
