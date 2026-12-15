using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Simulates waterway temperature, water quality, mist confluence, closed canal loops,
    /// waterwheel hydro-power, warm-water greenhouses, and map-edge expedition connections.
    /// </summary>
    public class WaterFlowSystem
    {
        public readonly HashSet<int> PoweredBuildingIds = new HashSet<int>();
        public readonly HashSet<int> GreenhouseFarmIds = new HashSet<int>();
        public readonly HashSet<ExpeditionDirection> ConnectedEdges = new HashSet<ExpeditionDirection>();

        public float AverageWaterQuality { get; private set; } = 85f;
        public bool IsMistDetected { get; private set; }
        public bool IsCanalLoopDetected { get; private set; }
        public bool IsFloatingDiningDetected { get; private set; }
        public bool IsIslandDetected { get; private set; }
        public bool IsNorthRouteThawed { get; private set; }
        public bool HasWaterPurifierOnCanal { get; private set; }

        private float _accumSec;
        private float[] _tempA;
        private float[] _tempB;
        private float[] _qualA;
        private float[] _qualB;
        private int[] _deg;
        private bool[] _loopMask;
        private bool[] _visited;
        private readonly Queue<int> _queue = new Queue<int>(256);
        private readonly List<int> _hotTiles = new List<int>(64);
        private readonly List<int> _coldTiles = new List<int>(64);
        private readonly List<int> _purifierTiles = new List<int>(64);

        private static readonly int[] Dx4 = { 1, -1, 0, 0 };
        private static readonly int[] Dy4 = { 0, 0, 1, -1 };

        public void Reset()
        {
            _accumSec = 0f;
            PoweredBuildingIds.Clear();
            GreenhouseFarmIds.Clear();
            ConnectedEdges.Clear();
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
            Evaluate(sim);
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
        }

        private void Evaluate(SimulationEngine sim, bool applyAmbientDecay = true)
        {
            var map = sim.Map;
            var ww = map.Waterways;
            int w = map.Width;
            int h = map.Height;
            int len = w * h;
            EnsureBuffers(len);

            PoweredBuildingIds.Clear();
            GreenhouseFarmIds.Clear();
            ConnectedEdges.Clear();
            _hotTiles.Clear();
            _coldTiles.Clear();
            _purifierTiles.Clear();
            IsMistDetected = false;
            IsCanalLoopDetected = false;
            IsFloatingDiningDetected = false;
            IsIslandDetected = false;
            IsNorthRouteThawed = false;
            HasWaterPurifierOnCanal = false;

            // Load current temperature/quality baseline and gently relax toward natural ambient
            float popLoad = applyAmbientDecay ? Math.Max(0, sim.Shrimp.Count - 28) * 0.04f : 0f;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    var cell = ww.GetCell(x, y, WaterwayLayer.Surface);
                    if (!cell.HasWaterway)
                    {
                        _tempA[idx] = 50f;
                        _qualA[idx] = 85f;
                        continue;
                    }
                    _tempA[idx] = applyAmbientDecay ? Mathf.Lerp(cell.WaterTemp, 50f, 0.05f) : cell.WaterTemp;
                    float ambientQual = applyAmbientDecay ? Mathf.Clamp(cell.WaterQuality - popLoad, 15f, 100f) : cell.WaterQuality;
                    _qualA[idx] = ambientQual;
                }
            }

            // Facility emitters & adjacency detection
            var wheelPowerSourceTiles = new List<Vector2Int>();
            var activeFarms = new List<BuildingInstance>();
            var activeProcesses = new List<BuildingInstance>();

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
                        if (b.ContainsTile(tx, ty)) continue;
                        if (!map.InBounds(tx, ty)) continue;
                        // Orthogonal/perimeter ring check
                        bool isCardinalAdj =
                            ((tx >= b.GridX && tx < b.GridX + b.Width) && (ty == b.GridY - 1 || ty == b.GridY + b.Height)) ||
                            ((ty >= b.GridY && ty < b.GridY + b.Height) && (tx == b.GridX - 1 || tx == b.GridX + b.Width));
                        if (!isCardinalAdj) continue;

                        perimeterCount++;
                        if (!ww.HasWaterway(tx, ty, WaterwayLayer.Surface)) continue;

                        touchesCanal = true;
                        perimeterWaterCount++;
                        int cIdx = ty * w + tx;

                        switch (b.DefId)
                        {
                            case "bathhouse":
                                _tempA[cIdx] = Mathf.Max(_tempA[cIdx], 85f);
                                _qualA[cIdx] = Mathf.Max(30f, _qualA[cIdx] - 3f);
                                _hotTiles.Add(cIdx);
                                break;
                            case "cold_bath":
                                _tempA[cIdx] = Mathf.Min(_tempA[cIdx], 15f);
                                _coldTiles.Add(cIdx);
                                break;
                            case "water_purifier":
                                _qualA[cIdx] = 98f;
                                _purifierTiles.Add(cIdx);
                                HasWaterPurifierOnCanal = true;
                                break;
                        }
                    }
                }

                if (b.DefId == "waterwheel" && touchesCanal)
                    wheelPowerSourceTiles.Add(new Vector2Int(b.GridX, b.GridY));
                else if (b.DefId == "farm")
                    activeFarms.Add(b);
                else if (b.DefId == "mill" || b.DefId == "lumbermill" || b.DefId == "refinery")
                    activeProcesses.Add(b);
                else if (b.DefId == "dining" && perimeterCount > 0 && perimeterWaterCount * 10 >= perimeterCount * 6)
                    IsFloatingDiningDetected = true;
            }

            // Propagate temperature and water quality downstream (6 passes for responsive reach across mid-map canals)
            for (int pass = 0; pass < 6; pass++)
            {
                Array.Copy(_tempA, _tempB, len);
                Array.Copy(_qualA, _qualB, len);

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int idx = y * w + x;
                        var c = ww.GetCell(x, y, WaterwayLayer.Surface);
                        if (!c.HasWaterway) continue;

                        if (c.FlowDirX != 0 || c.FlowDirY != 0)
                        {
                            int nx = x + c.FlowDirX;
                            int ny = y + c.FlowDirY;
                            if (map.InBounds(nx, ny) && ww.HasWaterway(nx, ny, WaterwayLayer.Surface))
                            {
                                int nIdx = ny * w + nx;
                                _tempB[nIdx] = Mathf.Lerp(_tempB[nIdx], _tempA[idx], 0.62f);
                                _qualB[nIdx] = Mathf.Lerp(_qualB[nIdx], _qualA[idx], 0.55f);
                            }
                        }

                        // Gentle diffusion across connected neighbors
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + Dx4[k];
                            int ny = y + Dy4[k];
                            if (!map.InBounds(nx, ny) || !ww.HasWaterway(nx, ny, WaterwayLayer.Surface)) continue;
                            int nIdx = ny * w + nx;
                            _tempB[nIdx] = Mathf.Lerp(_tempB[nIdx], _tempA[idx], 0.24f);
                            _qualB[nIdx] = Mathf.Lerp(_qualB[nIdx], _qualA[idx], 0.20f);
                        }
                    }
                }

                Array.Copy(_tempB, _tempA, len);
                Array.Copy(_qualB, _qualA, len);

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

            // Detect closed loops (2-core cycle peeling >= 8 tiles)
            DetectClosedLoops(w, h, ww);

            // Commit water properties, mist detection, edge connections & North route thaw
            float qualSum = 0f;
            int canalCount = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    var cell = ww.GetCell(x, y, WaterwayLayer.Surface);
                    if (!cell.HasWaterway) continue;

                    float tHere = _tempA[idx];
                    float qHere = _qualA[idx];
                    bool hasMist = false;

                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + Dx4[k];
                        int ny = y + Dy4[k];
                        if (!map.InBounds(nx, ny) || !ww.HasWaterway(nx, ny, WaterwayLayer.Surface)) continue;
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

                    bool hasFlow = cell.FlowDirX != 0 || cell.FlowDirY != 0;
                    float spd = 1.0f;
                    if (hasFlow) spd = isLoop ? 1.25f : 1.15f;

                    ww.SetWaterProperties(x, y, qHere, tHere, hasMist, isLoop, spd, WaterwayLayer.Surface);
                    qualSum += qHere;
                    canalCount++;

                    // Map border edge detection
                    if (y <= 1)
                    {
                        ConnectedEdges.Add(ExpeditionDirection.North);
                        if (tHere >= 60f) IsNorthRouteThawed = true;
                    }
                    if (x >= w - 2) ConnectedEdges.Add(ExpeditionDirection.East);
                    if (y >= h - 2) ConnectedEdges.Add(ExpeditionDirection.South);
                    if (x <= 1) ConnectedEdges.Add(ExpeditionDirection.West);
                    if (x >= w - 3 && y <= 2) ConnectedEdges.Add(ExpeditionDirection.NorthEast);
                    if (x >= w - 3 && y >= h - 3) ConnectedEdges.Add(ExpeditionDirection.SouthEast);
                    if (x <= 2 && y >= h - 3) ConnectedEdges.Add(ExpeditionDirection.SouthWest);
                    if (x <= 2 && y <= 2) ConnectedEdges.Add(ExpeditionDirection.NorthWest);
                }
            }

            AverageWaterQuality = canalCount > 0 ? qualSum / canalCount : 85f;

            // Evaluate waterwheel-powered facilities & warm clean-water greenhouse farms
            for (int i = 0; i < activeProcesses.Count; i++)
            {
                var p = activeProcesses[i];
                for (int wi = 0; wi < wheelPowerSourceTiles.Count; wi++)
                {
                    var wt = wheelPowerSourceTiles[wi];
                    if (wt.x >= p.GridX - 2 && wt.x <= p.GridX + p.Width + 1 &&
                        wt.y >= p.GridY - 2 && wt.y <= p.GridY + p.Height + 1)
                    {
                        PoweredBuildingIds.Add(p.InstanceId);
                        break;
                    }
                }
            }

            for (int i = 0; i < activeFarms.Count; i++)
            {
                var f = activeFarms[i];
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

            // Detect surrounded island housing (house enclosed from border grass by water/waterways)
            DetectIslandHousing(sim, w, h, ww);
        }

        private void DetectClosedLoops(int w, int h, WaterwayNetwork ww)
        {
            int len = w * h;
            Array.Clear(_deg, 0, len);
            Array.Clear(_loopMask, 0, len);
            _queue.Clear();

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (!ww.HasWaterway(x, y, WaterwayLayer.Surface)) continue;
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
            }

            // Peel degree-1 spurs iteratively; surviving vertices form pure 2-core cycles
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

            // Require at least 8 cycle tiles in a single connected loop component
            Array.Clear(_visited, 0, len);
            var comp = new List<int>(32);
            for (int i = 0; i < len; i++)
            {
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
            // Fast check: is there any active house whose immediate walkable neighborhood is enclosed by water/waterways?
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

            // Seed BFS from outer rim non-waterway walkable tiles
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
                            IsIslandDetected = true;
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
