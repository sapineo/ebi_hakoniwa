using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// 2:1 isometric projection helpers matching 64x32 pixel terrain tiles at 64 PPU.
    /// Grid +X goes down-right (SE), +Y goes down-left (SW).
    /// </summary>
    public static class IsoMath
    {
        public const float TileWidthWorld = 1.0f;   // 64 px / 64 PPU
        public const float TileHeightWorld = 0.5f;  // 32 px / 64 PPU

        public static Vector2 GridToWorld(float gx, float gy)
        {
            float wx = (gx - gy) * (TileWidthWorld * 0.5f);
            float wy = -(gx + gy) * (TileHeightWorld * 0.5f);
            return new Vector2(wx, wy);
        }

        public static Vector2 GridToWorld(Vector2 gridPos)
        {
            return GridToWorld(gridPos.x, gridPos.y);
        }

        public static Vector2 WorldToGrid(Vector2 worldPos)
        {
            float a = worldPos.x / (TileWidthWorld * 0.5f);   // gx - gy
            float b = -worldPos.y / (TileHeightWorld * 0.5f); // gx + gy
            float gx = (a + b) * 0.5f;
            float gy = (b - a) * 0.5f;
            return new Vector2(gx, gy);
        }

        public static Vector2Int WorldToGridTile(Vector2 worldPos)
        {
            Vector2 g = WorldToGrid(worldPos);
            return new Vector2Int(Mathf.RoundToInt(g.x), Mathf.RoundToInt(g.y));
        }

        /// <summary>
        /// Deterministic isometric depth sorting order. Larger (gx + gy) sits closer to screen bottom (higher sortingOrder).
        /// </summary>
        public static int GetSortingOrder(float gx, float gy, int layerOffset = 0)
        {
            return Mathf.RoundToInt((gx + gy) * 100f) + layerOffset;
        }

        public static IsoDirection VectorToIsoDirection4(Vector2 gridDelta, IsoDirection fallback = IsoDirection.SW)
        {
            if (gridDelta.sqrMagnitude < 0.0001f)
            {
                return fallback;
            }

            // Convert grid delta to screen-space velocity to pick clean screen facing
            Vector2 screenDelta = new Vector2(
                gridDelta.x - gridDelta.y,
                -(gridDelta.x + gridDelta.y) * 0.5f
            );

            bool right = screenDelta.x >= 0f;
            bool down = screenDelta.y <= 0f;

            if (down && !right) return IsoDirection.SW;
            if (down && right) return IsoDirection.SE;
            if (!down && !right) return IsoDirection.NW;
            return IsoDirection.NE;
        }

        public static IsoDirection VectorToIsoDirection8(Vector2 gridDelta, IsoDirection fallback = IsoDirection.SW)
        {
            if (gridDelta.sqrMagnitude < 0.0001f)
            {
                return fallback;
            }

            Vector2 screenDelta = new Vector2(
                gridDelta.x - gridDelta.y,
                -(gridDelta.x + gridDelta.y) * 0.5f
            );
            float angle = Mathf.Atan2(screenDelta.y, screenDelta.x) * Mathf.Rad2Deg;
            if (angle < 0f) angle += 360f;

            // 8 sectors starting from East (0 deg) counter-clockwise
            if (angle >= 337.5f || angle < 22.5f) return IsoDirection.E;
            if (angle < 67.5f) return IsoDirection.NE;
            if (angle < 112.5f) return IsoDirection.N;
            if (angle < 157.5f) return IsoDirection.NW;
            if (angle < 202.5f) return IsoDirection.W;
            if (angle < 247.5f) return IsoDirection.SW;
            if (angle < 292.5f) return IsoDirection.S;
            return IsoDirection.SE;
        }

        public static string DirectionToString(IsoDirection dir)
        {
            switch (dir)
            {
                case IsoDirection.SW: return "SW";
                case IsoDirection.SE: return "SE";
                case IsoDirection.NW: return "NW";
                case IsoDirection.NE: return "NE";
                case IsoDirection.S: return "S";
                case IsoDirection.E: return "E";
                case IsoDirection.N: return "N";
                case IsoDirection.W: return "W";
                default: return "SW";
            }
        }
    }
}
