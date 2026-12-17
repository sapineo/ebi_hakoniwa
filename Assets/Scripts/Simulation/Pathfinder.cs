using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Low-allocation A* grid pathfinder with LRU path cache and per-tick compute budget.
    /// </summary>
    public class Pathfinder
    {
        private readonly WorldMap _map;
        private readonly int[] _gScore;
        private readonly int[] _cameFrom;
        private readonly int[] _closedStamp;
        private readonly int[] _openStamp;
        private int _searchStamp = 1;

        private readonly List<(int node, int fScore)> _heap = new List<(int, int)>(256);

        private struct CacheKey : IEquatable<CacheKey>
        {
            public int StartIdx;
            public int GoalIdx;
            public int MapVersion;
            public ulong Congestion;

            public bool Equals(CacheKey other) =>
                StartIdx == other.StartIdx && GoalIdx == other.GoalIdx && MapVersion == other.MapVersion && Congestion==other.Congestion;

            public override int GetHashCode() =>
                ((StartIdx * 397) ^ GoalIdx) * 397 ^ MapVersion ^ Congestion.GetHashCode();
        }

        // FIFO paths share a circular step buffer. Count -1 caches an unreachable goal.
        private readonly Dictionary<CacheKey, (int Start, int Count)> _cache = new(MaxCacheEntries);
        private readonly Vector2Int[] _steps;
        private int _writeIndex, _usedSteps;
        private readonly List<Vector2Int> _path3D = new(32);
        private readonly Queue<CacheKey> _cacheOrder = new Queue<CacheKey>(MaxCacheEntries);
        private const int MaxCacheEntries = 2048;

        private static readonly Vector2Int[] CardinalDirs =
        {
            new Vector2Int(1, 0),
            new Vector2Int(-1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(0, -1),
        };

        public int SearchesThisTick { get; private set; }
        public int CacheHitsThisTick { get; private set; }
        public double LastSearchMs { get; private set; }
        public int MaxFreshSearchesPerTick { get; set; } = 24;
        public bool HasBudget => SearchesThisTick < MaxFreshSearchesPerTick;
        private readonly Stopwatch _pathWatch = new Stopwatch();
        private readonly int[] _regions;
        private readonly int[] _floodQueue;
        private int _regionVersion = -1;
        private int _routingVersion = -1;

        private void RefreshRouting()
        {
            if (_routingVersion == _map.Waterways.RoutingVersion) return;
            _routingVersion = _map.Waterways.RoutingVersion;
            _regionVersion = -1;
            _writeIndex = _usedSteps = 0;
            _cache.Clear();
            _cacheOrder.Clear();
        }

        public Pathfinder(WorldMap map)
        {
            _map = map;
            int total = map.Width * map.Height;
            _steps = new Vector2Int[Math.Min(32768, total * 8)];
            _regions = new int[total];
            _floodQueue = new int[total];
            _gScore = new int[total];
            _cameFrom = new int[total];
            _closedStamp = new int[total];
            _openStamp = new int[total];
        }

        public void BeginTick()
        {
            SearchesThisTick = 0;
            CacheHitsThisTick = 0;
            LastSearchMs = 0.0;
        }

        // Label walkable components once per map revision, without spending A* searches on sealed entrances.
        private void RefreshRegions()
        {
            RefreshRouting();
            if (_regionVersion == _map.MapVersion) return;
            _regionVersion = _map.MapVersion;
            int w = _map.Width;
            Array.Clear(_regions, 0, _regions.Length);
            for (int i = 0; i < _regions.Length; i++)
            {
                if (_regions[i] != 0 || !_map.CanTraverse(i % w, i / w)) continue;
                int region = i + 1;
                _regions[i] = region;
                _floodQueue[0] = i;
                int tail = 1;
                for (int head = 0; head < tail; head++)
                {
                    int cell = _floodQueue[head];
                    foreach (var dir in CardinalDirs)
                    {
                        int x = cell % w + dir.x, y = cell / w + dir.y;
                        if (!_map.InBounds(x, y)) continue;
                        int next = y * w + x;
                        if (_regions[next] != 0 || !_map.CanTraverse(x, y)) continue;
                        _regions[next] = region;
                        _floodQueue[tail++] = next;
                    }
                }
            }
        }

        private bool CanReach(Vector2Int start, int x, int y)
        {
            if (!_map.InBounds(start.x, start.y)) return false;
            RefreshRegions();
            int target = _regions[y * _map.Width + x];
            int source = _regions[start.y * _map.Width + start.x];
            if (source != 0) return source == target;
            // A new footprint can cover the starting tile. FindPath permits stepping out.
            foreach (var dir in CardinalDirs)
            {
                var n = start + dir;
                if (_map.InBounds(n.x, n.y) && _regions[n.y * _map.Width + n.x] == target) return true;
            }
            return false;
        }

        public Vector2Int? FindNearestWalkableAdjacent(Vector2Int targetTile, Vector2Int fromTile)
        {
            Vector2Int? best = null;
            int bestDist = int.MaxValue;
            for (int i = 0; i < CardinalDirs.Length; i++)
            {
                int nx = targetTile.x + CardinalDirs[i].x;
                int ny = targetTile.y + CardinalDirs[i].y;
                if (_map.InBounds(nx, ny) && _map.CanTraverse(nx, ny))
                {
                    int d = Math.Abs(nx - fromTile.x) + Math.Abs(ny - fromTile.y);
                    if (d < bestDist && CanReach(fromTile, nx, ny))
                    {
                        bestDist = d;
                        best = new Vector2Int(nx, ny);
                    }
                }
            }
            return best;
        }

        public Vector2Int? FindNearestWalkableAroundFootprint(int gx, int gy, int bw, int bh, Vector2Int fromTile)
        {
            Vector2Int? best = null;
            int bestDist = int.MaxValue;

            for (int x = gx - 1; x <= gx + bw; x++)
            {
                for (int y = gy - 1; y <= gy + bh; y++)
                {
                    bool inside = x >= gx && x < gx + bw && y >= gy && y < gy + bh;
                    if (inside) continue;
                    // Cardinal adjacency to footprint
                    bool adjX = (x >= gx && x < gx + bw) && (y == gy - 1 || y == gy + bh);
                    bool adjY = (y >= gy && y < gy + bh) && (x == gx - 1 || x == gx + bw);
                    if (!adjX && !adjY) continue;

                    if (_map.InBounds(x, y) && _map.CanTraverse(x, y))
                    {
                        int d = Math.Abs(x - fromTile.x) + Math.Abs(y - fromTile.y);
                        if (d < bestDist && CanReach(fromTile, x, y))
                        {
                            bestDist = d;
                            best = new Vector2Int(x, y);
                        }
                    }
                }
            }
            return best;
        }

        public bool FindPath(Vector2Int start, Vector2Int goal, List<Vector2Int> outPath, bool ignoreBudget = false, bool carrying = false)
        {
            outPath.Clear();
            if (!_map.InBounds(start.x, start.y) || !_map.InBounds(goal.x, goal.y))
                return false;

            if (!_map.CanTraverse(goal.x, goal.y))
                return false;

            if (start == goal)
            {
                outPath.Add(goal);
                return true;
            }

            if (!CanReach(start, goal.x, goal.y))
                return false;

            int w = _map.Width;
            int startIdx = start.y * w + start.x;
            int goalIdx = goal.y * w + goal.x;
            RefreshRouting();
            var key = new CacheKey { StartIdx = carrying ? ~startIdx : startIdx, GoalIdx = goalIdx, MapVersion = _map.MapVersion, Congestion=_map.Waterways.CongestionKey };

            if (_cache.TryGetValue(key, out var cached))
            {
                CacheHitsThisTick++;
                if (cached.Count < 0) return false;
                for (int i = 0; i < cached.Count; i++)
                    outPath.Add(_steps[(cached.Start + i) % _steps.Length]);
                return true;
            }

            if (!ignoreBudget && SearchesThisTick >= MaxFreshSearchesPerTick)
                return false;

            SearchesThisTick++;
            _pathWatch.Restart();

            _searchStamp++;
            if (_searchStamp == int.MaxValue)
            {
                Array.Clear(_closedStamp, 0, _closedStamp.Length);
                Array.Clear(_openStamp, 0, _openStamp.Length);
                _searchStamp = 1;
            }

            _heap.Clear();
            _gScore[startIdx] = 0;
            _cameFrom[startIdx] = -1;
            _openStamp[startIdx] = _searchStamp;
            // The heuristic must not overestimate travel along the fastest available lane.
            int minimum = _map.Waterways.MinimumStepCost(carrying);
            HeapPush(startIdx, Heuristic(start.x, start.y, goal.x, goal.y) * minimum);

            while (_heap.Count > 0)
            {
                int current = HeapPop();
                if (current == goalIdx)
                {
                    ReconstructPath(goalIdx, w, outPath);
                    StoreCache(key, outPath);
                    _pathWatch.Stop();
                    LastSearchMs += _pathWatch.Elapsed.TotalMilliseconds;
                    return true;
                }

                if (_closedStamp[current] == _searchStamp)
                    continue;
                _closedStamp[current] = _searchStamp;

                int cx = current % w;
                int cy = current / w;
                int currG = _gScore[current];

                for (int i = 0; i < 4; i++)
                {
                    int nx = cx + CardinalDirs[i].x;
                    int ny = cy + CardinalDirs[i].y;
                    if (!_map.InBounds(nx, ny)) continue;

                    int nIdx = ny * w + nx;
                    if (_closedStamp[nIdx] == _searchStamp) continue;
                    if (nIdx != startIdx && !_map.CanTraverse(nx, ny)) continue;

                    int stepCost;
                    var layer = _map.Waterways.TravelLayer(nx, ny, carrying);
                    if (_map.Waterways.HasWaterway(nx, ny, layer))
                    {
                        stepCost = layer == WaterwayLayer.Underground ? 3 : layer == WaterwayLayer.Elevated ? 4 : 5;
                        var from = _map.Waterways.GetCell(cx, cy, _map.Waterways.TravelLayer(cx, cy, carrying));
                        if (from.HasGate && from.FlowDirX == nx - cx && from.FlowDirY == ny - cy) stepCost--;
                        stepCost += _map.Waterways.RouteOverflow(nx, ny, layer) * 9;
                    }
                    else
                    {
                        stepCost = _map.GetTile(nx, ny).Terrain == TerrainType.Road ? 12 : 16;
                    }
                    int tentativeG = currG + stepCost;

                    if (_openStamp[nIdx] != _searchStamp || tentativeG < _gScore[nIdx])
                    {
                        _cameFrom[nIdx] = current;
                        _gScore[nIdx] = tentativeG;
                        _openStamp[nIdx] = _searchStamp;
                        int f = tentativeG + Heuristic(nx, ny, goal.x, goal.y) * minimum;
                        HeapPush(nIdx, f);
                    }
                }
            }

            StoreCache(key, null);
            _pathWatch.Stop();
            LastSearchMs += _pathWatch.Elapsed.TotalMilliseconds;
            return false;
        }

        /// <summary>
        /// Access points are implicit on each traversable tile.
        /// </summary>
        public bool FindPath3D(Vector3Int start, Vector3Int goal, List<Vector3Int> outPath)
        {
            outPath.Clear();
            var tmp = _path3D;
            if (!FindPath(new Vector2Int(start.x, start.y), new Vector2Int(goal.x, goal.y), tmp, carrying: start.z < 0 || goal.z < 0))
                return false;

            for (int i = 0; i < tmp.Count; i++)
                outPath.Add(new Vector3Int(tmp[i].x, tmp[i].y, i == tmp.Count - 1 ? goal.z : i == 0 ? start.z : (int)_map.Waterways.TravelLayer(tmp[i].x, tmp[i].y, start.z < 0 || goal.z < 0)));
            return true;
        }

        private static int Heuristic(int x0, int y0, int x1, int y1)
        {
            return Math.Abs(x0 - x1) + Math.Abs(y0 - y1);
        }

        private void ReconstructPath(int goalIdx, int width, List<Vector2Int> outPath)
        {
            int cur = goalIdx;
            while (cur >= 0)
            {
                outPath.Add(new Vector2Int(cur % width, cur / width));
                cur = _cameFrom[cur];
            }
            outPath.Reverse();
        }

        private void StoreCache(CacheKey key, List<Vector2Int> path)
        {
            int count = path?.Count ?? -1;
            if (count > _steps.Length || _cache.ContainsKey(key)) return;
            while (_cacheOrder.Count >= MaxCacheEntries || _usedSteps + count > _steps.Length)
            {
                var old = _cacheOrder.Dequeue();
                _usedSteps -= Math.Max(0, _cache[old].Count);
                _cache.Remove(old);
            }
            _cache[key] = (_writeIndex, count);
            _cacheOrder.Enqueue(key);
            if (count <= 0) return;
            int first = Math.Min(count, _steps.Length - _writeIndex);
            path.CopyTo(0, _steps, _writeIndex, first);
            if (count > first) path.CopyTo(first, _steps, 0, count - first);
            _writeIndex = (_writeIndex + count) % _steps.Length;
            _usedSteps += count;
        }

        private void HeapPush(int node, int fScore)
        {
            _heap.Add((node, fScore));
            int i = _heap.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_heap[parent].fScore <= _heap[i].fScore) break;
                (_heap[parent], _heap[i]) = (_heap[i], _heap[parent]);
                i = parent;
            }
        }

        private int HeapPop()
        {
            int root = _heap[0].node;
            int last = _heap.Count - 1;
            _heap[0] = _heap[last];
            _heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int left = (i << 1) + 1;
                int right = left + 1;
                int smallest = i;
                if (left < _heap.Count && _heap[left].fScore < _heap[smallest].fScore) smallest = left;
                if (right < _heap.Count && _heap[right].fScore < _heap[smallest].fScore) smallest = right;
                if (smallest == i) break;
                (_heap[i], _heap[smallest]) = (_heap[smallest], _heap[i]);
                i = smallest;
            }
            return root;
        }
    }
}
