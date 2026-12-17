using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public struct WaterwayCell
    {
        public bool HasWaterway;
        public bool HasGate;
        public bool IsRampUp;
        public bool IsRampDown;
        public sbyte FlowDirX;
        public sbyte FlowDirY;
        public float FlowSpeed;
        public float WaterQuality;
        public float WaterTemp;
        public bool HasMist;
        public bool IsLoopTile;
    }

    /// <summary>
    /// 3-layer isometric waterway network (Underground / Surface / Elevated) with per-tile live occupancy
    /// and rolling traffic heat for congestion slowdown and Traffic Shrimp placement decisions.
    /// </summary>
    public class WaterwayNetwork
    {
        public const int LayerCount = 3; // 0: Underground(-1), 1: Surface(0), 2: Elevated(+1)

        public ulong CongestionKey { get; private set; }
        private readonly int[,] _routeOverflow;
        private bool _sampling = true;
        internal float RouteSampleRemaining { get; private set; }

        internal int RouteOverflow(int x, int y, WaterwayLayer layer) =>
            _routeOverflow[LayerToIndex(layer), y * Width + x];

        private void AddRouteOverflow(int li, int index, int amount)
        {
            _routeOverflow[li,index] += amount;
            ulong seed = (ulong)(li * Width * Height + index + 1);
            CongestionKey = unchecked(CongestionKey + (ulong)amount *
                ((seed * 11400714819323198485UL) ^ (seed * seed * 14029467366897019727UL)));
        }

        internal void RestoreRouteSample(float remaining, System.Collections.Generic.List<SavedWaterwayTile> tiles)
        {
            if (remaining <= 0 || remaining > 1 || tiles == null) return;
            RouteSampleRemaining = remaining;
            foreach (var tile in tiles)
                if (tile.routeOverflow > 0 && InBounds(tile.x, tile.y))
                    AddRouteOverflow(tile.layer + 1, tile.y * Width + tile.x, Mathf.Min(10000,tile.routeOverflow));
        }

        public int RoutingVersion { get; private set; }
        private int _gateCount;
        private int _elevatedCount;
        private int _freightCount;

        public int MinimumStepCost(bool carrying)
        {
            int cost = carrying && _freightCount > 0 ? 3 : _elevatedCount > 0 ? 4 : 5;
            return _gateCount > 0 ? cost - 1 : cost;
        }

        public readonly int Width;
        public readonly int Height;

        private readonly WaterwayCell[,] _cells;
        private readonly int[,] _occupancy;
        private readonly float[] _surfaceOffRoadHeat;
        private readonly int[] _surfaceFootsteps;

        public WaterwayNetwork(int width, int height)
        {
            Width = width;
            Height = height;
            int total = width * height;
            _cells = new WaterwayCell[LayerCount, total];
            _occupancy = new int[LayerCount, total];
            _routeOverflow = new int[LayerCount, total];
            _surfaceOffRoadHeat = new float[total];
            _surfaceFootsteps = new int[total];
        }

        public WaterwayLayer TravelLayer(int x, int y, bool carrying)
        {
            if (carrying && HasWaterway(x, y, WaterwayLayer.Underground)) return WaterwayLayer.Underground;
            return HasWaterway(x, y, WaterwayLayer.Elevated) ? WaterwayLayer.Elevated : WaterwayLayer.Surface;
        }

        public static int LayerToIndex(WaterwayLayer layer) => (int)layer + 1;

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public WaterwayCell GetCell(int x, int y, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!InBounds(x, y)) return default;
            return _cells[LayerToIndex(layer), y * Width + x];
        }

        public bool HasWaterway(int x, int y, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!InBounds(x, y)) return false;
            return _cells[LayerToIndex(layer), y * Width + x].HasWaterway;
        }

        public void SetWaterway(int x, int y, WaterwayLayer layer, bool active, bool isRampUp = false, bool isRampDown = false)
        {
            if (!InBounds(x, y)) return;
            int li = LayerToIndex(layer);
            int idx = y * Width + x;
            bool wasActive = _cells[li, idx].HasWaterway;
            if (wasActive != active)
            {
                RoutingVersion++;
                RouteSampleRemaining = 0f;
                if (layer == WaterwayLayer.Elevated) _elevatedCount += active ? 1 : -1;
                if (layer == WaterwayLayer.Underground) _freightCount += active ? 1 : -1;
                if (!active && _cells[li, idx].HasGate) _gateCount--;
            }
            _cells[li, idx].HasWaterway = active;
            _cells[li, idx].IsRampUp = active && isRampUp;
            _cells[li, idx].IsRampDown = active && isRampDown;
            if (active && !wasActive)
            {
                _cells[li, idx].FlowSpeed = 1.0f;
                _cells[li, idx].WaterQuality = 85f;
                _cells[li, idx].WaterTemp = 50f;
                _cells[li, idx].HasMist = false;
                _cells[li, idx].IsLoopTile = false;
            }
            else if (!active)
            {
                _cells[li, idx].HasGate = false;
                _cells[li, idx].FlowDirX = 0;
                _cells[li, idx].FlowDirY = 0;
                _cells[li, idx].FlowSpeed = 0f;
                _cells[li, idx].WaterQuality = 0f;
                _cells[li, idx].WaterTemp = 0f;
                _cells[li, idx].HasMist = false;
                _cells[li, idx].IsLoopTile = false;
            }
        }

        public void SetGate(int x, int y, WaterwayLayer layer, bool enabled)
        {
            if (!HasWaterway(x, y, layer)) return;
            ref var cell = ref _cells[LayerToIndex(layer), y * Width + x];
            if (cell.HasGate == enabled) return;
            cell.HasGate = enabled;
            _gateCount += enabled ? 1 : -1;
            RoutingVersion++;
            RouteSampleRemaining = 0f;
        }

        public void SetFlowDirection(int x, int y, sbyte dx, sbyte dy, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!InBounds(x, y)) return;
            int li = LayerToIndex(layer);
            int idx = y * Width + x;
            if (!_cells[li, idx].HasWaterway) return;
            if (_cells[li, idx].HasGate && (_cells[li, idx].FlowDirX != dx || _cells[li, idx].FlowDirY != dy))
            {
                RoutingVersion++;
                RouteSampleRemaining = 0f;
            }
            _cells[li, idx].FlowDirX = dx;
            _cells[li, idx].FlowDirY = dy;
        }

        public void SetWaterProperties(int x, int y, float quality, float temp, bool hasMist, bool isLoop, float flowSpeed, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!InBounds(x, y)) return;
            int li = LayerToIndex(layer);
            int idx = y * Width + x;
            if (!_cells[li, idx].HasWaterway) return;
            _cells[li, idx].WaterQuality = Mathf.Clamp(quality, 0f, 100f);
            _cells[li, idx].WaterTemp = Mathf.Clamp(temp, 0f, 100f);
            _cells[li, idx].HasMist = hasMist;
            _cells[li, idx].IsLoopTile = isLoop;
            _cells[li, idx].FlowSpeed = Mathf.Max(0.25f, flowSpeed);
        }

        public float GetAverageWaterQuality(WaterwayLayer layer = WaterwayLayer.Surface)
        {
            int li = LayerToIndex(layer);
            int len = Width * Height;
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < len; i++)
            {
                if (_cells[li, i].HasWaterway)
                {
                    sum += _cells[li, i].WaterQuality;
                    count++;
                }
            }
            return count > 0 ? sum / count : 85f;
        }

        public void BeginOccupancyFrame(float decayDt)
        {
            // Routing costs and the cache key must refer to the same sample.
            RouteSampleRemaining -= decayDt;
            _sampling = decayDt <= 0 || RouteSampleRemaining <= .00001f;
            if (_sampling)
            {
                RouteSampleRemaining = decayDt > 0 ? 1f : 0f;
                CongestionKey = 0;
                Array.Clear(_routeOverflow, 0, _routeOverflow.Length);
            }
            Array.Clear(_occupancy, 0, _occupancy.Length);
            float decay = Mathf.Max(0f, 1f - decayDt * 0.25f);
            for (int i = 0; i < _surfaceOffRoadHeat.Length; i++)
            {
                if (_surfaceOffRoadHeat[i] > 0.001f)
                    _surfaceOffRoadHeat[i] *= decay;
                else
                    _surfaceOffRoadHeat[i] = 0f;
            }
        }

        public void RecordAgentPresence(int x, int y, WaterwayLayer layer, float dt, bool isMoving = true)
        {
            if (!InBounds(x, y)) return;
            int li = LayerToIndex(layer);
            int idx = y * Width + x;
            int count=++_occupancy[li, idx];
            var cell=_cells[li,idx];
            if (_sampling && cell.HasWaterway && count > (cell.HasGate ? 4 : 2))
                AddRouteOverflow(li, idx, 1);
            if (isMoving && layer == WaterwayLayer.Surface && !_cells[li, idx].HasWaterway)
            {
                _surfaceOffRoadHeat[idx] = Mathf.Min(20f, _surfaceOffRoadHeat[idx] + dt * 2.5f);
            }
        }

        public void RecordOffRoadFootstep(int x, int y, int steps = 1)
        {
            if (steps <= 0 || !InBounds(x, y)) return;
            if (HasWaterway(x, y, WaterwayLayer.Surface)) return;
            int idx = y * Width + x;
            _surfaceFootsteps[idx] = Math.Min(1000, _surfaceFootsteps[idx] + steps);
        }

        public int GetOffRoadFootsteps(int x, int y)
        {
            if (!InBounds(x, y)) return 0;
            return _surfaceFootsteps[y * Width + x];
        }

        public void ClearOffRoadFootsteps(int x, int y)
        {
            if (!InBounds(x, y)) return;
            _surfaceFootsteps[y * Width + x] = 0;
        }

        public void SetOffRoadFootsteps(int x, int y, int steps)
        {
            if (!InBounds(x, y)) return;
            _surfaceFootsteps[y * Width + x] = Mathf.Clamp(steps, 0, 1000);
        }

        public int GetOccupancy(int x, int y, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!InBounds(x, y)) return 0;
            return _occupancy[LayerToIndex(layer), y * Width + x];
        }

        public float GetOffRoadHeat(int x, int y)
        {
            if (!InBounds(x, y)) return 0f;
            return _surfaceOffRoadHeat[y * Width + x];
        }

        public void SetOffRoadHeat(int x, int y, float heat)
        {
            if (!InBounds(x, y)) return;
            _surfaceOffRoadHeat[y * Width + x] = Mathf.Clamp(heat, 0f, 20f);
        }

        /// <summary>
        /// Returns 1.0 when occupancy &lt;= capacity, scaling down smoothly under heavy congestion.
        /// Traffic Shrimp with CongestionResistance lose less speed in jams.
        /// </summary>
        public float GetCongestionSpeedMultiplier(int x, int y, WaterwayLayer layer, int capacity, float resistance = 0f)
        {
            int occ = GetOccupancy(x, y, layer);
            if (occ <= capacity) return 1.0f;
            int excess = occ - capacity;
            float basePenalty = Mathf.Max(0.28f, 1.0f / (1.0f + 0.45f * excess));
            return Mathf.Lerp(basePenalty, 1.0f, Mathf.Clamp01(resistance));
        }

        public int CountActiveWaterways(WaterwayLayer layer = WaterwayLayer.Surface)
        {
            int li = LayerToIndex(layer);
            int count = 0;
            int len = Width * Height;
            for (int i = 0; i < len; i++)
                if (_cells[li, i].HasWaterway) count++;
            return count;
        }
    }
}
