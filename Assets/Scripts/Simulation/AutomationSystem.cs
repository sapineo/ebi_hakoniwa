using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Executes autonomous colony management actions performed by specialist shrimp roles:
    /// - Commander (指揮官えび): plans buildings automatically when AllowAutoBuild is enabled
    /// - Traffic (交通えび): lays and expands Surface Waterways when AllowAutoWaterway is enabled
    /// - Mama (ままえび): enqueues new shrimp from surplus stock when AllowAutoProduce is enabled
    /// Each can be disabled cleanly by the player via AutomationPolicy.
    /// </summary>
    public class AutomationSystem
    {
        public int AutoBuildsOrderedCount { get; private set; }
        public int AutoWaterwaysBuiltCount { get; private set; }
        public int AutoProductionsOrderedCount { get; private set; }

        public string LastCommanderNote { get; private set; } = "未実行";
        public string LastTrafficNote { get; private set; } = "未実行";
        public string LastMamaNote { get; private set; } = "未実行";

        public void ResetStats()
        {
            AutoBuildsOrderedCount = 0;
            AutoWaterwaysBuiltCount = 0;
            AutoProductionsOrderedCount = 0;
            LastCommanderNote = "待機中";
            LastTrafficNote = "待機中";
            LastMamaNote = "待機中";
        }

        public void Tick(SimulationEngine sim, float dt)
        {
            if (sim == null) return;

            for (int i = 0; i < sim.Shrimp.Count; i++)
            {
                var agent = sim.Shrimp[i];
                if (agent.IsImmobilized) continue;
                if (!sim.Config.Species.TryGetValue(agent.SpeciesId, out var spDef)) continue;

                var role = spDef.ParsedRole;
                if (role == SpeciesRole.Worker) continue;

                agent.RoleActionCooldown -= dt;
                if (agent.RoleActionCooldown > 0f) continue;

                var mods = sim.Upgrades.GetModifiers(agent.SpeciesId);
                float pace = Math.Max(0.1f, sim.CurrentStage.progressionPaceScale);

                switch (role)
                {
                    case SpeciesRole.Commander:
                        agent.RoleActionCooldown = 3.2f * mods.AutoCooldownMultiplier / pace;
                        RunCommanderStep(sim, agent);
                        break;

                    case SpeciesRole.Traffic:
                        agent.RoleActionCooldown = 2.4f * mods.AutoCooldownMultiplier / pace;
                        RunTrafficStep(sim, agent);
                        break;

                    case SpeciesRole.Mama:
                        agent.RoleActionCooldown = 2.8f * mods.AutoCooldownMultiplier / pace;
                        RunMamaStep(sim, agent);
                        break;
                }
            }
        }

        private void RunCommanderStep(SimulationEngine sim, ShrimpAgent commander)
        {
            if (!sim.Policy.AllowAutoBuild)
            {
                LastCommanderNote = "プレイヤー設定により自動建築禁止";
                return;
            }

            int underConst = 0;
            int lumbermills = 0, farms = 0, mills = 0, waterworks = 0, refineries = 0, quarries = 0;
            int dining = 0, rest = 0, recreation = 0;

            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.State == BuildingState.Planned || b.State == BuildingState.UnderConstruction)
                    underConst++;
                switch (b.DefId)
                {
                    case "lumbermill": lumbermills++; break;
                    case "farm": farms++; break;
                    case "mill": mills++; break;
                    case "waterworks": waterworks++; break;
                    case "refinery": refineries++; break;
                    case "quarry": quarries++; break;
                    case "dining": dining++; break;
                    case "rest": rest++; break;
                    case "recreation": recreation++; break;
                }
            }

            if (underConst >= 2)
            {
                LastCommanderNote = "建築現場の完了を待機中";
                return;
            }

            string pickDefId = null;
            int housingCap = sim.GetTotalHousingCapacity();
            int pendingQueued = sim.Factory.Queue.Count;
            if (housingCap < sim.Shrimp.Count + pendingQueued + 2 && sim.GetTotalStock("lumber") >= 4)
            {
                pickDefId = "house";
            }
            else if (lumbermills == 0) pickDefId = "lumbermill";
            else if (farms == 0) pickDefId = "farm";
            else if (mills == 0) pickDefId = "mill";
            else if (waterworks == 0) pickDefId = "waterworks";
            else if (refineries == 0) pickDefId = "refinery";
            else if (dining == 0 && sim.Shrimp.Count >= 4) pickDefId = "dining";
            else if (rest == 0 && sim.Shrimp.Count >= 5) pickDefId = "rest";
            else if (recreation == 0 && sim.Shrimp.Count >= 7) pickDefId = "recreation";
            else if (quarries == 0 && sim.Shrimp.Count >= 8) pickDefId = "quarry";
            else if (farms < 2 && sim.Shrimp.Count >= 10) pickDefId = "farm";
            else if (housingCap < sim.CurrentStage.clearTargetPopulation && sim.GetTotalStock("lumber") >= 6)
            {
                pickDefId = "house";
            }

            if (string.IsNullOrEmpty(pickDefId))
            {
                LastCommanderNote = "施設バランス良好";
                return;
            }

            if (TryFindBuildSpotNearCenter(sim, pickDefId, out int gx, out int gy) &&
                sim.TryPlacePlannedBuilding(pickDefId, gx, gy, out var bldg, out _))
            {
                AutoBuildsOrderedCount++;
                string bName = sim.Config.Buildings[pickDefId].name;
                LastCommanderNote = $"{bName} ({gx},{gy}) を建築指示";
                commander.StatusText = $"{bName}の建築を指示！";
            }
            else
            {
                LastCommanderNote = $"{pickDefId}の配置候補地を探索中";
            }
        }

        private void RunTrafficStep(SimulationEngine sim, ShrimpAgent traffic)
        {
            if (!sim.Policy.AllowAutoWaterway)
            {
                LastTrafficNote = "プレイヤー設定により自動水路禁止";
                return;
            }

            int cost = Math.Max(0, sim.CurrentStage.waterwayCostLumber);
            // Keep a modest lumber reserve so construction doesn't stall
            if (sim.GetTotalStock("lumber") < cost + 4)
            {
                LastTrafficNote = "木材の余剰確保を待機中";
                return;
            }

            Vector2Int bestTile = new Vector2Int(-1, -1);
            float bestScore = 0.05f;

            // 1. Score hot off-waterway walking corridors and congested bypass tiles
            int minC = 18;
            int maxC = Math.Min(sim.Map.Width - 4, 46);
            for (int y = minC; y <= maxC; y++)
            {
                for (int x = minC; x <= maxC; x++)
                {
                    if (!sim.Map.CanPlaceWaterway(x, y, WaterwayLayer.Surface)) continue;

                    float heat = sim.Map.Waterways.GetOffRoadHeat(x, y);
                    int wwNeighbors = CountSurfaceWaterwayNeighbors(sim.Map, x, y);
                    int congestedNeighbor = HasCongestedWaterwayNeighbor(sim, x, y) ? 1 : 0;
                    int nearBldg = HasAdjacentBuilding(sim.Map, x, y) ? 1 : 0;

                    float score = heat * 2.0f + congestedNeighbor * 4.5f + nearBldg * 1.6f + (wwNeighbors > 0 ? 0.8f : 0f);
                    if (wwNeighbors == 0 && heat < 0.3f && nearBldg == 0) continue;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestTile = new Vector2Int(x, y);
                    }
                }
            }

            if (bestTile.x >= 0 && sim.TryPlaceWaterway(bestTile.x, bestTile.y, WaterwayLayer.Surface, out _))
            {
                AutoWaterwaysBuiltCount++;
                LastTrafficNote = $"({bestTile.x},{bestTile.y}) に水路を自動敷設";
                traffic.StatusText = $"({bestTile.x},{bestTile.y}) に水路を敷設！";
            }
            else
            {
                LastTrafficNote = "水路網は順調";
            }
        }

        private void RunMamaStep(SimulationEngine sim, ShrimpAgent mama)
        {
            if (!sim.Policy.AllowAutoProduce)
            {
                LastMamaNote = "プレイヤー設定により自動生産禁止";
                return;
            }

            if (sim.Factory.Queue.Count >= 2)
            {
                LastMamaNote = "工場生産中のため待機";
                return;
            }

            int cap = sim.GetTotalHousingCapacity();
            if (sim.Shrimp.Count + sim.Factory.Queue.Count >= cap)
            {
                LastMamaNote = "住居枠空き待ち";
                return;
            }

            var factory = sim.Buildings.Find(b => b.DefId == "factory" && b.State == BuildingState.Active);
            if (factory == null)
            {
                LastMamaNote = "稼働中の工場なし";
                return;
            }

            string targetSpecies = PickNextMamaSpecies(sim);
            if (!sim.Config.Recipes.TryGetValue(targetSpecies, out var rec))
                return;

            // Require surplus buffer (+4 flour & +4 water beyond recipe cost) so living residents stay fed
            for (int i = 0; i < rec.ingredients.Count; i++)
            {
                var ing = rec.ingredients[i];
                int safety = (ing.resourceId == "koromo_flour" || ing.resourceId == "purupuru_water") ? 4 : 0;
                if (sim.GetTotalStock(ing.resourceId) < ing.amount + safety)
                {
                    LastMamaNote = $"余剰資材待ち ({sim.Config.GetResourceName(ing.resourceId)})";
                    return;
                }
            }

            if (sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, targetSpecies, out _))
            {
                AutoProductionsOrderedCount++;
                string spName = sim.Config.Species.TryGetValue(targetSpecies, out var sp) ? sp.name : targetSpecies;
                LastMamaNote = $"余剰資材で「{spName}」を生産予約";
                mama.StatusText = $"{spName}の誕生を手配！";
            }
        }

        private static string PickNextMamaSpecies(SimulationEngine sim)
        {
            int cmdCount = CountSpeciesAndQueued(sim, "commander_ebi");
            int trfCount = CountSpeciesAndQueued(sim, "traffic_ebi");
            int mamaCount = CountSpeciesAndQueued(sim, "mama_ebi");

            if (cmdCount == 0) return "commander_ebi";
            if (trfCount == 0) return "traffic_ebi";
            if (mamaCount == 0) return "mama_ebi";

            string[] workers = { "ebifly", "sakuraebi", "black_tiger", "kurumaebi", "ise_ebi" };
            int idx = (sim.Shrimp.Count + sim.Factory.TotalProducedCount) % workers.Length;
            string candidate = workers[idx];
            if (CanAffordWithSafety(sim, candidate)) return candidate;
            return "ebifly";
        }

        private static bool CanAffordWithSafety(SimulationEngine sim, string speciesId)
        {
            if (!sim.Config.Recipes.TryGetValue(speciesId, out var rec)) return false;
            for (int i = 0; i < rec.ingredients.Count; i++)
            {
                var ing = rec.ingredients[i];
                int safety = (ing.resourceId == "koromo_flour" || ing.resourceId == "purupuru_water") ? 4 : 0;
                if (sim.GetTotalStock(ing.resourceId) < ing.amount + safety)
                    return false;
            }
            return true;
        }

        private static int CountSpeciesAndQueued(SimulationEngine sim, string speciesId)
        {
            int c = 0;
            for (int i = 0; i < sim.Shrimp.Count; i++)
                if (sim.Shrimp[i].SpeciesId == speciesId) c++;
            for (int i = 0; i < sim.Factory.Queue.Count; i++)
                if (sim.Factory.Queue[i].SpeciesId == speciesId) c++;
            return c;
        }

        private static bool TryFindBuildSpotNearCenter(SimulationEngine sim, string defId, out int outX, out int outY)
        {
            outX = 0;
            outY = 0;
            if (!sim.Config.Buildings.TryGetValue(defId, out var def)) return false;

            int cx = sim.Map.Width / 2;
            int cy = sim.Map.Height / 2;
            for (int r = 1; r <= 14; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int gx = cx + dx;
                        int gy = cy + dy;
                        if (sim.Map.CanPlaceBuilding(gx, gy, def.width, def.height))
                        {
                            outX = gx;
                            outY = gy;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static int CountSurfaceWaterwayNeighbors(WorldMap map, int x, int y)
        {
            int c = 0;
            if (map.Waterways.HasWaterway(x, y - 1, WaterwayLayer.Surface)) c++;
            if (map.Waterways.HasWaterway(x + 1, y, WaterwayLayer.Surface)) c++;
            if (map.Waterways.HasWaterway(x, y + 1, WaterwayLayer.Surface)) c++;
            if (map.Waterways.HasWaterway(x - 1, y, WaterwayLayer.Surface)) c++;
            return c;
        }

        private static bool HasCongestedWaterwayNeighbor(SimulationEngine sim, int x, int y)
        {
            int cap = Math.Max(1, sim.CurrentStage.waterwayCongestionCapacity);
            return sim.Map.Waterways.GetOccupancy(x, y - 1, WaterwayLayer.Surface) > cap ||
                   sim.Map.Waterways.GetOccupancy(x + 1, y, WaterwayLayer.Surface) > cap ||
                   sim.Map.Waterways.GetOccupancy(x, y + 1, WaterwayLayer.Surface) > cap ||
                   sim.Map.Waterways.GetOccupancy(x - 1, y, WaterwayLayer.Surface) > cap;
        }

        private static bool HasAdjacentBuilding(WorldMap map, int x, int y)
        {
            return (map.InBounds(x, y - 1) && map.GetTile(x, y - 1).HasBuilding) ||
                   (map.InBounds(x + 1, y) && map.GetTile(x + 1, y).HasBuilding) ||
                   (map.InBounds(x, y + 1) && map.GetTile(x, y + 1).HasBuilding) ||
                   (map.InBounds(x - 1, y) && map.GetTile(x - 1, y).HasBuilding);
        }
    }
}
