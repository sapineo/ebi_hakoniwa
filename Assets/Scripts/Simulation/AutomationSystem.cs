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
            int dining = 0, rest = 0, recreation = 0, warehouses = 0;
            int bathhouses = 0, wasteStations = 0, purifiers = 0, clinics = 0, composts = 0;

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
                    case "warehouse": warehouses++; break;
                    case "bathhouse": bathhouses++; break;
                    case "waste_station": wasteStations++; break;
                    case "water_purifier": purifiers++; break;
                    case "clinic": clinics++; break;
                    case "compost_works": composts++; break;
                }
            }

            string pickDefId = null;
            int housingCap = sim.GetTotalHousingCapacity();
            int pendingQueued = sim.Factory.Queue.Count;
            int lumberStock = sim.GetTotalStock("lumber");
            int stoneStock = sim.GetTotalStock("raw_stone");

            int targetFarms = Math.Min(4, 1 + sim.Shrimp.Count / 10);
            int targetMills = Math.Min(3, 1 + sim.Shrimp.Count / 14);
            int targetWaterworks = Math.Min(4, 1 + sim.Shrimp.Count / 10);
            int targetLumbermills = Math.Min(3, 1 + sim.Shrimp.Count / 14);
            int targetRefineries = Math.Min(3, 1 + sim.Shrimp.Count / 14);
            int targetWarehouses = Math.Min(4, 1 + sim.GetTotalColonyStoredItems() / 220);
            int targetDining = Math.Min(3, 1 + sim.Shrimp.Count / 16);
            int targetRecreation = Math.Min(3, 1 + sim.Shrimp.Count / 18);
            bool hasMama = CountSpeciesAndQueued(sim, "mama_ebi") > 0;
            int softPopCap = sim.GetCurrentSoftPopCap();
            int demandHousingCap = Math.Min(softPopCap, sim.Shrimp.Count + pendingQueued + (hasMama ? 6 : 2));

            // Prioritize essential supply chain before burning lumber on surplus houses
            if (lumbermills == 0) pickDefId = "lumbermill";
            else if (housingCap <= sim.Shrimp.Count && lumberStock >= 6) pickDefId = "house";
            else if (farms == 0) pickDefId = "farm";
            else if (mills == 0) pickDefId = "mill";
            else if (waterworks == 0) pickDefId = "waterworks";
            else if (housingCap < demandHousingCap && lumberStock >= 6) pickDefId = "house";
            else if (quarries == 0) pickDefId = "quarry";
            else if (refineries == 0) pickDefId = "refinery";
            else if (dining == 0 && sim.Shrimp.Count >= 4) pickDefId = "dining";
            else if (rest == 0 && sim.Shrimp.Count >= 5) pickDefId = "rest";
            else if (recreation == 0 && sim.Shrimp.Count >= 6) pickDefId = "recreation";
            else if (warehouses < targetWarehouses && lumberStock >= 8) pickDefId = "warehouse";
            else if (farms < targetFarms && sim.Shrimp.Count >= 9) pickDefId = "farm";
            else if (waterworks < targetWaterworks && sim.Shrimp.Count >= 10) pickDefId = "waterworks";
            else if (mills < targetMills && sim.Shrimp.Count >= 12) pickDefId = "mill";
            else if (lumbermills < targetLumbermills && sim.Shrimp.Count >= 12) pickDefId = "lumbermill";
            else if (refineries < targetRefineries && sim.Shrimp.Count >= 13 && stoneStock >= 6) pickDefId = "refinery";
            else if (dining < targetDining && lumberStock >= 8) pickDefId = "dining";
            else if (recreation < targetRecreation && lumberStock >= 10) pickDefId = "recreation";
            else if (wasteStations == 0 && sim.Shrimp.Count >= 42 && lumberStock >= 6) pickDefId = "waste_station";
            else if (bathhouses == 0 && sim.Shrimp.Count >= 44 && lumberStock >= 8 && stoneStock >= 6) pickDefId = "bathhouse";
            else if (purifiers == 0 && sim.Shrimp.Count >= 46 && lumberStock >= 8 && stoneStock >= 8) pickDefId = "water_purifier";
            else if (clinics == 0 && sim.Shrimp.Count >= 48 && lumberStock >= 9 && stoneStock >= 4) pickDefId = "clinic";
            else if (composts == 0 && sim.Shrimp.Count >= 50 && lumberStock >= 7 && stoneStock >= 3) pickDefId = "compost_works";
            else if (housingCap < demandHousingCap && lumberStock >= 6)
                pickDefId = "house";

            if (string.IsNullOrEmpty(pickDefId))
            {
                LastCommanderNote = "施設バランス良好";
                return;
            }

            bool isUrgentBottleneck = pickDefId == "lumbermill" || (pickDefId == "house" && housingCap <= sim.Shrimp.Count);
            if (underConst >= (isUrgentBottleneck ? 3 : 2))
            {
                LastCommanderNote = "建築現場の完了を待機中";
                return;
            }

            // Avoid stalling queue with unaffordable projects when at least 1 construction is already queued
            if (underConst >= 1 && !CanMostlyAffordSoon(sim, pickDefId))
            {
                LastCommanderNote = $"{pickDefId}の資材確保を待機中";
                return;
            }

            if (TryFindDistributedBuildSpot(sim, pickDefId, sim.Buildings.Count, out int gx, out int gy) &&
                sim.TryPlacePlannedBuilding(pickDefId, gx, gy, out _, out _))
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
            bool hasLumbermill = false;
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                if (sim.Buildings[i].DefId == "lumbermill" && sim.Buildings[i].State == BuildingState.Active)
                {
                    hasLumbermill = true;
                    break;
                }
            }
            // Keep enough starter lumber to build lumbermill/farms before automating waterways
            int reserve = hasLumbermill ? (cost + 8) : Math.Max(cost + 14, 15);
            if (sim.GetTotalStock("lumber") < reserve)
            {
                LastTrafficNote = "建築用の木材確保を優先中";
                return;
            }

            Vector2Int bestTile = new Vector2Int(-1, -1);
            float bestScore = 0.05f;

            // Only build waterways where real pedestrian/congestion demand exists (never endlessly extend idle neighbors)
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

                    bool needsBldgLink = nearBldg > 0 && BuildingNeedsWaterwayConnector(sim.Map, x, y);
                    if (heat < 0.45f && congestedNeighbor == 0 && !needsBldgLink) continue;

                    float score = heat * 2.2f + congestedNeighbor * 4.5f + (needsBldgLink ? 1.8f : 0f) + (wwNeighbors > 0 ? 0.6f : 0f);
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

            int baseStageCap = Math.Max(sim.CurrentStage.clearTargetPopulation + 16, 40);
            int softColonyCap = HasEcosystemEngagement(sim) ? sim.GetCurrentSoftPopCap() : baseStageCap;
            if (sim.Shrimp.Count + sim.Factory.Queue.Count >= softColonyCap)
            {
                LastMamaNote = "村の定住規模に到達（維持中）";
                return;
            }

            if (!sim.Ecosystem.EvaluateMamaReadiness(sim, out string blockReason))
            {
                LastMamaNote = blockReason;
                return;
            }

            BuildingInstance factory = sim.Factory.FindBestActiveFactory(sim);
            int activeFactories = 0;
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                if (sim.Buildings[i].DefId == "factory" && sim.Buildings[i].State == BuildingState.Active)
                    activeFactories++;
            }
            if (factory == null)
            {
                LastMamaNote = "稼働中の工場なし";
                return;
            }

            int maxQueue = Math.Max(2, activeFactories * 2);
            if (sim.Factory.Queue.Count >= maxQueue)
            {
                LastMamaNote = "工場生産中のため待機";
                return;
            }

            string targetSpecies = PickNextMamaSpecies(sim);
            if (string.IsNullOrEmpty(targetSpecies) || !sim.Config.Recipes.TryGetValue(targetSpecies, out var rec))
                return;

            // Require surplus buffer (+4 early, +16 at pop >= 40) so living residents stay fed
            int stapleSafety = sim.Shrimp.Count >= 40 ? 16 : 4;
            for (int i = 0; i < rec.ingredients.Count; i++)
            {
                var ing = rec.ingredients[i];
                int safety = (ing.resourceId == "koromo_flour" || ing.resourceId == "purupuru_water") ? stapleSafety : 0;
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

        private static bool HasEcosystemEngagement(SimulationEngine sim)
        {
            if (sim.Ecosystem.DiscoveredCodex.Count >= 2)
                return true;
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.State != BuildingState.Active) continue;
                switch (b.DefId)
                {
                    case "bathhouse":
                    case "cold_bath":
                    case "water_purifier":
                    case "waste_station":
                    case "compost_works":
                    case "clinic":
                    case "waterwheel":
                    case "expedition_port":
                        return true;
                }
            }
            return false;
        }

        private static string PickNextMamaSpecies(SimulationEngine sim)
        {
            int cmdCount = CountSpeciesAndQueued(sim, "commander_ebi");
            int trfCount = CountSpeciesAndQueued(sim, "traffic_ebi");
            int mamaCount = CountSpeciesAndQueued(sim, "mama_ebi");

            if (cmdCount == 0 && CanAffordWithSafety(sim, "commander_ebi")) return "commander_ebi";
            if (trfCount == 0 && CanAffordWithSafety(sim, "traffic_ebi")) return "traffic_ebi";
            if (mamaCount == 0 && CanAffordWithSafety(sim, "mama_ebi")) return "mama_ebi";
            if (cmdCount == 0) return "commander_ebi";
            if (trfCount == 0) return "traffic_ebi";
            if (mamaCount == 0) return "mama_ebi";

            string[] workers = { "ebifly", "sakuraebi", "black_tiger", "kurumaebi", "ise_ebi" };
            int startIdx = (sim.Shrimp.Count + sim.Factory.TotalProducedCount) % workers.Length;
            for (int off = 0; off < workers.Length; off++)
            {
                string candidate = workers[(startIdx + off) % workers.Length];
                if (CanAffordWithSafety(sim, candidate)) return candidate;
            }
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

        private static bool CanMostlyAffordSoon(SimulationEngine sim, string defId)
        {
            if (!sim.Config.Buildings.TryGetValue(defId, out var def) || def.buildCost == null) return true;
            for (int i = 0; i < def.buildCost.Count; i++)
            {
                var c = def.buildCost[i];
                if (sim.GetTotalStock(c.resourceId) < Math.Max(1, c.amount / 2))
                    return false;
            }
            return true;
        }

        private static bool TryFindDistributedBuildSpot(SimulationEngine sim, string defId, int buildingCount, out int outX, out int outY)
        {
            outX = 0;
            outY = 0;
            if (!sim.Config.Buildings.TryGetValue(defId, out var def)) return false;

            int cx = sim.Map.Width / 2;
            int cy = sim.Map.Height / 2;
            float sectorAngle = ((buildingCount * 137.5f) % 360f) * Mathf.Deg2Rad;
            Vector2 preferredDir = new Vector2(Mathf.Cos(sectorAngle), Mathf.Sin(sectorAngle));

            float bestScore = float.MaxValue;
            bool found = false;

            for (int r = 3; r <= 18; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int gx = cx + dx;
                        int gy = cy + dy;
                        if (!sim.Map.CanPlaceBuilding(gx, gy, def.width, def.height)) continue;

                        bool crowded = HasBuildingWithinMargin(sim.Map, gx, gy, def.width, def.height);
                        Vector2 offset = new Vector2(dx, dy);
                        float sectorAlign = offset.sqrMagnitude > 0.01f
                            ? 1f - Vector2.Dot(offset.normalized, preferredDir)
                            : 0f;

                        float score = r + (crowded ? 12f : 0f) + sectorAlign * 3.5f;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            outX = gx;
                            outY = gy;
                            found = true;
                        }
                    }
                }
                if (found && r >= 5) return true;
            }
            return found;
        }

        private static bool HasBuildingWithinMargin(WorldMap map, int gx, int gy, int w, int h)
        {
            for (int y = gy - 1; y <= gy + h; y++)
            {
                for (int x = gx - 1; x <= gx + w; x++)
                {
                    if (!map.InBounds(x, y)) continue;
                    if (map.GetTile(x, y).HasBuilding) return true;
                }
            }
            return false;
        }

        private static bool BuildingNeedsWaterwayConnector(WorldMap map, int x, int y)
        {
            int[] nx = { 0, 1, 0, -1 };
            int[] ny = { -1, 0, 1, 0 };
            for (int i = 0; i < 4; i++)
            {
                int bx = x + nx[i];
                int by = y + ny[i];
                if (!map.InBounds(bx, by) || !map.GetTile(bx, by).HasBuilding) continue;
                int bId = map.GetTile(bx, by).OccupyingBuildingId;
                // Check if this building already touches an existing surface waterway nearby
                bool hasLink = false;
                for (int oy = by - 2; oy <= by + 2 && !hasLink; oy++)
                {
                    for (int ox = bx - 2; ox <= bx + 2; ox++)
                    {
                        if (map.InBounds(ox, oy) &&
                            map.Waterways.HasWaterway(ox, oy, WaterwayLayer.Surface))
                        {
                            // Only count waterways next to this building's own tiles
                            if ((map.InBounds(ox - 1, oy) && map.GetTile(ox - 1, oy).OccupyingBuildingId == bId) ||
                                (map.InBounds(ox + 1, oy) && map.GetTile(ox + 1, oy).OccupyingBuildingId == bId) ||
                                (map.InBounds(ox, oy - 1) && map.GetTile(ox, oy - 1).OccupyingBuildingId == bId) ||
                                (map.InBounds(ox, oy + 1) && map.GetTile(ox, oy + 1).OccupyingBuildingId == bId))
                            {
                                hasLink = true;
                                break;
                            }
                        }
                    }
                }
                if (!hasLink) return true;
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
