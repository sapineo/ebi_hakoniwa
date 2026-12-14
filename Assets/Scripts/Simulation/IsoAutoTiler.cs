using System;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Isometric 4-neighbor bitmask auto-tiling helper usable across terrain and road networks.
    /// Bit layout aligns with isometric tile art masks:
    /// bit 0 (1) = NE (x, y - 1), bit 1 (2) = SE (x + 1, y),
    /// bit 2 (4) = SW (x, y + 1), bit 3 (8) = NW (x - 1, y).
    /// </summary>
    public static class IsoAutoTiler
    {
        public const int BitNorthEast = 1;
        public const int BitSouthEast = 2;
        public const int BitSouthWest = 4;
        public const int BitNorthWest = 8;

        /// <summary>
        /// Computes the 4-bit cardinal neighbor mask (0..15) using a custom connection predicate.
        /// </summary>
        public static int ComputeMask(int x, int y, int width, int height, Func<int, int, bool> shouldConnect)
        {
            if (shouldConnect == null) return 0;

            int mask = 0;
            if (y - 1 >= 0 && shouldConnect(x, y - 1)) mask |= BitNorthEast;
            if (x + 1 < width && shouldConnect(x + 1, y)) mask |= BitSouthEast;
            if (y + 1 < height && shouldConnect(x, y + 1)) mask |= BitSouthWest;
            if (x - 1 >= 0 && shouldConnect(x - 1, y)) mask |= BitNorthWest;
            return mask;
        }

        /// <summary>
        /// Computes a road auto-tiling bitmask (0..15) for a road tile on the simulation map,
        /// optionally treating walkable building entrances adjacent to the tile as connectors.
        /// </summary>
        public static int ComputeRoadMask(WorldMap map, int x, int y, bool connectAdjacentBuildings = true)
        {
            if (map == null || !map.InBounds(x, y)) return 0;

            return ComputeMask(x, y, map.Width, map.Height, (nx, ny) =>
            {
                var t = map.GetTile(nx, ny);
                if (t.Terrain == TerrainType.Road) return true;
                if (connectAdjacentBuildings && t.HasBuilding) return true;
                return false;
            });
        }

        /// <summary>
        /// Computes a waterway auto-tiling bitmask (0..15) for a given layer.
        /// </summary>
        public static int ComputeWaterwayMask(WorldMap map, int x, int y, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (map == null || map.Waterways == null || !map.InBounds(x, y)) return 0;

            return ComputeMask(x, y, map.Width, map.Height, (nx, ny) =>
                map.Waterways.HasWaterway(nx, ny, layer));
        }

        /// <summary>
        /// Resolves the logical sprite asset id for a waterway overlay tile.
        /// </summary>
        public static string ResolveWaterwaySpriteId(WorldMap map, int x, int y, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            return $"tile_waterway_mask_{ComputeWaterwayMask(map, x, y, layer):00}";
        }

        /// <summary>
        /// Resolves the logical sprite asset id for a tile coordinate on the map.
        /// </summary>
        public static string ResolveTerrainSpriteId(WorldMap map, int x, int y)
        {
            if (map == null || !map.InBounds(x, y)) return "tile_grass";
            var tile = map.GetTile(x, y);
            return tile.Terrain switch
            {
                TerrainType.Grass => "tile_grass",
                TerrainType.Dirt => "tile_dirt",
                TerrainType.Forest => "tile_forest",
                TerrainType.Water => "tile_water",
                TerrainType.Rock => "tile_rock",
                TerrainType.Road => $"tile_road_mask_{ComputeRoadMask(map, x, y):00}",
                _ => "tile_grass",
            };
        }
    }
}
