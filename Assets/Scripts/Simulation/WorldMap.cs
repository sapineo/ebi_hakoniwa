using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public struct TileData
    {
        public TerrainType Terrain;
        public int Elevation;
        public int OccupyingBuildingId;
        public int ResourceRemaining;
        public float ResourceRegenTimer;

        public bool HasBuilding => OccupyingBuildingId >= 0;

        public bool IsWalkable =>
            !HasBuilding &&
            (Terrain == TerrainType.Grass || Terrain == TerrainType.Dirt || Terrain == TerrainType.Road);

        public bool IsBuildable =>
            !HasBuilding &&
            (Terrain == TerrainType.Grass || Terrain == TerrainType.Dirt || Terrain == TerrainType.Road);

        public float MoveSpeedFactor => Terrain == TerrainType.Road ? 1.25f : 1.0f;
    }

    public class WorldMap
    {
        public const int DefaultSize = 64;

        public readonly int Width;
        public readonly int Height;
        public readonly int Seed;
        public int MapVersion { get; private set; } = 1;

        private readonly TileData[] _tiles;
        public readonly WaterwayNetwork Waterways;
        public readonly System.Collections.Generic.List<Vector2Int> ForestNodes = new System.Collections.Generic.List<Vector2Int>();
        public readonly System.Collections.Generic.List<Vector2Int> WaterNodes = new System.Collections.Generic.List<Vector2Int>();
        public readonly System.Collections.Generic.List<Vector2Int> RockNodes = new System.Collections.Generic.List<Vector2Int>();

        public WorldMap(int width = DefaultSize, int height = DefaultSize, int seed = 1001)
        {
            Width = width;
            Height = height;
            Seed = seed;
            _tiles = new TileData[width * height];
            Waterways = new WaterwayNetwork(width, height);
            GenerateDefaultMap(seed);
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public ref TileData GetTileRef(int x, int y) => ref _tiles[y * Width + x];

        public TileData GetTile(int x, int y) => _tiles[y * Width + x];

        public void SetTerrain(int x, int y, TerrainType terrain, int resourceAmount = 0, float regenTimer = 0f)
        {
            if (!InBounds(x, y)) return;
            ref var t = ref _tiles[y * Width + x];
            t.Terrain = terrain;
            t.ResourceRemaining = resourceAmount;
            t.ResourceRegenTimer = regenTimer;
            MapVersion++;
        }

        public void SetBuildingFootprint(int gx, int gy, int bw, int bh, int buildingId)
        {
            for (int dy = 0; dy < bh; dy++)
            {
                for (int dx = 0; dx < bw; dx++)
                {
                    int tx = gx + dx;
                    int ty = gy + dy;
                    if (InBounds(tx, ty))
                    {
                        _tiles[ty * Width + tx].OccupyingBuildingId = buildingId;
                        Waterways.SetWaterway(tx, ty, WaterwayLayer.Surface, false);
                    }
                }
            }
            MapVersion++;
        }

        public void ClearBuildingFootprint(int gx, int gy, int bw, int bh, int buildingId)
        {
            for (int dy = 0; dy < bh; dy++)
            {
                for (int dx = 0; dx < bw; dx++)
                {
                    int tx = gx + dx;
                    int ty = gy + dy;
                    if (InBounds(tx, ty) && _tiles[ty * Width + tx].OccupyingBuildingId == buildingId)
                    {
                        _tiles[ty * Width + tx].OccupyingBuildingId = -1;
                    }
                }
            }
            MapVersion++;
        }

        public bool CanPlaceBuilding(int gx, int gy, int bw, int bh) =>
            CanPlaceBuildingIgnoring(gx, gy, bw, bh, -1);

        public bool CanPlaceBuildingIgnoring(int gx, int gy, int bw, int bh, int ignoreBuildingId)
        {
            for (int dy = 0; dy < bh; dy++)
            {
                for (int dx = 0; dx < bw; dx++)
                {
                    int tx = gx + dx;
                    int ty = gy + dy;
                    if (!InBounds(tx, ty)) return false;
                    ref readonly var t = ref _tiles[ty * Width + tx];
                    if (t.Terrain != TerrainType.Grass && t.Terrain != TerrainType.Dirt && t.Terrain != TerrainType.Road) return false;
                    if (t.HasBuilding && t.OccupyingBuildingId != ignoreBuildingId) return false;
                    if (Waterways.HasWaterway(tx, ty, WaterwayLayer.Elevated) ||
                        Waterways.HasWaterway(tx, ty, WaterwayLayer.Underground)) return false;
                }
            }
            bool Door(int x,int y) => InBounds(x,y) && (CanTraverse(x,y) ||
                (ignoreBuildingId >= 0 && GetTile(x,y).OccupyingBuildingId == ignoreBuildingId));
            for (int x=gx; x<gx+bw; x++)
                if (Door(x,gy-1) || Door(x,gy+bh)) return true;
            for (int y=gy; y<gy+bh; y++)
                if (Door(gx-1,y) || Door(gx+bw,y)) return true;
            return false;
        }

        public const int CoastWidth = 4;
        public int EdgeDistance(int x, int y) => Math.Min(Math.Min(x,Width-1-x), Math.Min(y,Height-1-y));

        public bool CanPlaceWaterway(int gx, int gy, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!InBounds(gx, gy)) return false;
            if ((int)layer < -1 || (int)layer > 1 || Waterways.HasWaterway(gx, gy, layer)) return false;
            if (layer != WaterwayLayer.Surface)
            {
                var tile = GetTile(gx, gy);
                return tile.IsWalkable || (layer == WaterwayLayer.Elevated && !tile.HasBuilding && tile.Terrain == TerrainType.Water);
            }
            if (layer == WaterwayLayer.Surface)
            {
                ref readonly var t = ref _tiles[gy * Width + gx];
                if (t.HasBuilding) return false;
                if (t.IsWalkable) return true;

                // Allow extending Surface coastal canal piers/locks across outer-border Water tiles
                // when cardinally linked to walkable shore or an existing Surface waterway.
                bool isOuterCoast = EdgeDistance(gx,gy) < CoastWidth;
                if (isOuterCoast && t.Terrain == TerrainType.Water)
                {
                    int[] dx4 = { 1, -1, 0, 0 };
                    int[] dy4 = { 0, 0, 1, -1 };
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = gx + dx4[k];
                        int ny = gy + dy4[k];
                        if (!InBounds(nx, ny)) continue;
                        if (_tiles[ny * Width + nx].IsWalkable || Waterways.HasWaterway(nx, ny, WaterwayLayer.Surface))
                            return true;
                    }
                }
                return false;
            }
            return true;
        }

        public bool CanTraverse(int x, int y) =>
            GetTile(x, y).IsWalkable || Waterways.HasWaterway(x, y, WaterwayLayer.Elevated);

        public void SetWaterway(int gx, int gy, WaterwayLayer layer, bool active)
        {
            if (!InBounds(gx, gy)) return;
            Waterways.SetWaterway(gx, gy, layer, active);
            MapVersion++;
        }

        public int GatherFromNode(int x, int y, int maxAmount)
        {
            if (!InBounds(x, y)) return 0;
            ref var t = ref _tiles[y * Width + x];
            if (t.ResourceRemaining <= 0) return 0;
            int taken = Math.Min(maxAmount, t.ResourceRemaining);
            t.ResourceRemaining -= taken;
            return taken;
        }

        public void TickResourceRegeneration(float dt)
        {
            for (int i = 0; i < _tiles.Length; i++)
            {
                ref var t = ref _tiles[i];
                if (t.Terrain == TerrainType.Forest || t.Terrain == TerrainType.Water || t.Terrain == TerrainType.Rock)
                {
                    int cap = t.Terrain == TerrainType.Water ? 20 : 12;
                    if (t.ResourceRemaining < cap)
                    {
                        t.ResourceRegenTimer += dt;
                        float interval = t.Terrain == TerrainType.Water ? 4.0f : 12.0f;
                        while (t.ResourceRegenTimer >= interval && t.ResourceRemaining < cap)
                        {
                            t.ResourceRegenTimer -= interval;
                            t.ResourceRemaining++;
                        }
                        if (t.ResourceRemaining >= cap)
                            t.ResourceRegenTimer = 0f;
                    }
                }
            }
        }

        public static string GetGatherResourceForTerrain(TerrainType terrain)
        {
            switch (terrain)
            {
                case TerrainType.Forest: return "raw_wood";
                case TerrainType.Water: return "raw_water";
                case TerrainType.Rock: return "raw_stone";
                default: return string.Empty;
            }
        }

        public void GenerateDefaultMap(int seed)
        {
            var rng = new System.Random(seed);
            int cx = Width / 2;
            int cy = Height / 2;

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    ref var t = ref _tiles[y * Width + x];
                    t.OccupyingBuildingId = -1;
                    t.Elevation = 0;
                    t.ResourceRegenTimer = 0f;

                    float distFromCenter = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    float noise = Mathf.PerlinNoise((x + seed * 0.13f) * 0.12f, (y + seed * 0.27f) * 0.12f);

                    if (distFromCenter <= 12f)
                    {
                        t.Terrain = (rng.NextDouble() < 0.20) ? TerrainType.Dirt : TerrainType.Grass;
                        t.ResourceRemaining = 0;
                    }
                    else if (x >= 20 && x <= 26 && y >= 26 && y <= 38 && (noise > 0.35f || distFromCenter > 13f))
                    {
                        // Western forest grove
                        t.Terrain = TerrainType.Forest;
                        t.ResourceRemaining = 12;
                    }
                    else if (x >= 38 && x <= 44 && y >= 22 && y <= 30 && noise > 0.38f)
                    {
                        // Eastern forest grove
                        t.Terrain = TerrainType.Forest;
                        t.ResourceRemaining = 12;
                    }
                    else if (x >= 27 && x <= 36 && y >= 39 && y <= 44)
                    {
                        // Southern sparkling spring pond
                        t.Terrain = TerrainType.Water;
                        t.ResourceRemaining = 20;
                    }
                    else if (x >= 37 && x <= 44 && y >= 35 && y <= 41 && noise > 0.35f)
                    {
                        // Southeastern rocky outcrop
                        t.Terrain = TerrainType.Rock;
                        t.ResourceRemaining = 12;
                    }
                    else if (EdgeDistance(x,y) < CoastWidth)
                    {
                        t.Terrain = TerrainType.Water;
                        t.ResourceRemaining = 20;
                    }
                    else if (noise > 0.72f)
                    {
                        t.Terrain = TerrainType.Forest;
                        t.ResourceRemaining = 12;
                    }
                    else if (noise < 0.22f && distFromCenter > 16f)
                    {
                        t.Terrain = TerrainType.Rock;
                        t.ResourceRemaining = 12;
                    }
                    else
                    {
                        t.Terrain = (noise > 0.48f) ? TerrainType.Grass : TerrainType.Dirt;
                        t.ResourceRemaining = 0;
                    }
                }
            }

            // Central crossroads and paths toward groves/water/quarry (bounded for any map size)
            for (int x = cx - 7; x <= cx + 7; x++)
            {
                if (!InBounds(x, cy)) continue;
                _tiles[cy * Width + x].Terrain = TerrainType.Road;
                _tiles[cy * Width + x].ResourceRemaining = 0;
            }
            for (int y = cy - 7; y <= cy + 6; y++)
            {
                if (!InBounds(cx, y)) continue;
                _tiles[y * Width + cx].Terrain = TerrainType.Road;
                _tiles[y * Width + cx].ResourceRemaining = 0;
            }

            // Ensure walkable buffer rings around central resource groves so nodes are always reachable
            for (int y = cy - 7; y <= cy + 7; y++)
            {
                for (int x = cx - 6; x <= cx + 6; x++)
                {
                    if (!InBounds(x, y) || y == cy || x == cx) continue;
                    ref var tile = ref _tiles[y * Width + x];
                    if (tile.Terrain != TerrainType.Road)
                    {
                        tile.Terrain = TerrainType.Grass;
                        tile.ResourceRemaining = 0;
                    }
                }
            }

            // Coastal landing approaches (walkable Grass openings on the inner shoreline at 8 compass points)
            CarveCoastalApproach(cx - 1, cx + 1, 4, 5);
            CarveCoastalApproach(cx - 1, cx + 1, Height - 6, Height - 5);
            CarveCoastalApproach(4, 5, cy - 1, cy + 1);
            CarveCoastalApproach(Width - 6, Width - 5, cy - 1, cy + 1);
            CarveCoastalApproach(Width - 7, Width - 5, 4, 5);
            CarveCoastalApproach(Width - 7, Width - 5, Height - 6, Height - 5);
            CarveCoastalApproach(4, 6, Height - 6, Height - 5);
            CarveCoastalApproach(4, 6, 4, 5);

            // Starter Surface Waterway cross linking central Factory/Warehouse/House
            for (int x = cx - 5; x <= cx + 4; x++)
            {
                if (InBounds(x, cy - 2) && _tiles[(cy - 2) * Width + x].IsWalkable)
                    Waterways.SetWaterway(x, cy - 2, WaterwayLayer.Surface, true);
            }
            for (int y = cy - 4; y <= cy + 4; y++)
            {
                if (InBounds(cx, y) && _tiles[y * Width + cx].IsWalkable)
                    Waterways.SetWaterway(cx, y, WaterwayLayer.Surface, true);
            }

            RebuildNodeIndices();
            MapVersion++;
        }

        private void CarveCoastalApproach(int xMin, int xMax, int yMin, int yMax)
        {
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    if (!InBounds(x, y)) continue;
                    ref var tile = ref _tiles[y * Width + x];
                    if (tile.HasBuilding) continue;
                    tile.Terrain = TerrainType.Grass;
                    tile.ResourceRemaining = 0;
                    tile.ResourceRegenTimer = 0f;
                }
            }
        }

        public void RebuildNodeIndices()
        {
            ForestNodes.Clear();
            WaterNodes.Clear();
            RockNodes.Clear();
            for (int y = 2; y < Height - 2; y++)
            {
                for (int x = 2; x < Width - 2; x++)
                {
                    var t = _tiles[y * Width + x].Terrain;
                    if (t == TerrainType.Forest) ForestNodes.Add(new Vector2Int(x, y));
                    else if (t == TerrainType.Water) WaterNodes.Add(new Vector2Int(x, y));
                    else if (t == TerrainType.Rock) RockNodes.Add(new Vector2Int(x, y));
                }
            }
        }

        public System.Collections.Generic.List<Vector2Int> GetNodesForTerrain(TerrainType terrain)
        {
            switch (terrain)
            {
                case TerrainType.Forest: return ForestNodes;
                case TerrainType.Water: return WaterNodes;
                case TerrainType.Rock: return RockNodes;
                default: return null;
            }
        }
    }
}
