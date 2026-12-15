using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public struct WaterwayCell
    {
        public bool HasWaterway;
        public bool IsRampUp;
        public bool IsRampDown;
    }

    /// <summary>
    /// 3-layer isometric waterway network (Underground / Surface / Elevated) with per-tile live occupancy
    /// and rolling traffic heat for congestion slowdown and Traffic Shrimp placement decisions.
    /// </summary>
    public class WaterwayNetwork
    {
        public const int LayerCount = 3; // 0: Underground(-1), 1: Surface(0), 2: Elevated(+1)

        public readonly int Width;
        public readonly int Height;

        private readonly WaterwayCell[,] _cells;
        private readonly int[,] _occupancy;
        private readonly float[] _surfaceOffRoadHeat;

        public WaterwayNetwork(int width, int height)
        {
            Width = width;
            Height = height;
            int total = width * height;
            _cells = new WaterwayCell[LayerCount, total];
            _occupancy = new int[LayerCount, total];
            _surfaceOffRoadHeat = new float[total];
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
            _cells[li, idx].HasWaterway = active;
            _cells[li, idx].IsRampUp = active && isRampUp;
            _cells[li, idx].IsRampDown = active && isRampDown;
        }

        public void BeginOccupancyFrame(float decayDt)
        {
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

        public void RecordAgentPresence(int x, int y, WaterwayLayer layer, float dt)
        {
            if (!InBounds(x, y)) return;
            int li = LayerToIndex(layer);
            int idx = y * Width + x;
            _occupancy[li, idx]++;
            if (layer == WaterwayLayer.Surface && !_cells[li, idx].HasWaterway)
            {
                _surfaceOffRoadHeat[idx] = Mathf.Min(20f, _surfaceOffRoadHeat[idx] + dt * 2.5f);
            }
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
