using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public readonly struct AutomationStatus
    {
        public readonly string Key, Id;
        public readonly int A, B;
        public AutomationStatus(string key, int a = 0, int b = 0, string id = null)
        {
            Key = key;
            A = a;
            B = b;
            Id = id;
        }
    }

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

        public AutomationStatus CommanderStatus { get; private set; } = new("auto.waiting");
        public string LastCommanderNote => CommanderStatus.Key;
        public AutomationStatus TrafficStatus { get; private set; } = new("auto.waiting");
        public string LastTrafficNote => TrafficStatus.Key;
        public AutomationStatus MamaStatus { get; private set; } = new("auto.waiting");
        public string LastMamaNote => MamaStatus.Key;

        public void ResetStats()
        {
            AutoBuildsOrderedCount = 0;
            AutoWaterwaysBuiltCount = 0;
            AutoProductionsOrderedCount = 0;
            CommanderStatus = new("auto.waiting");
            TrafficStatus = new("auto.waiting");
            MamaStatus = new("auto.waiting");
        }

        public void Tick(SimulationEngine sim, float dt, bool allowTraffic = true)
        {
            if (sim == null) return;

            for (int i = 0; i < sim.Shrimp.Count; i++)
            {
                var agent = sim.Shrimp[i];
                if (agent.IsImmobilized || sim.OffDuty(agent)) continue;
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
                        if (allowTraffic)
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
                CommanderStatus = new("auto.buildOff");
                return;
            }

            int underConst = 0;
            int lumbermills = 0, farms = 0, mills = 0, waterworks = 0, refineries = 0, quarries = 0;
            int dining = 0, rest = 0, recreation = 0, warehouses = 0;
            int bathhouses = 0, coldBaths = 0, wasteStations = 0, purifiers = 0, clinics = 0, composts = 0, waterwheels = 0;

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
                    case "cold_bath": coldBaths++; break;
                    case "waste_station": wasteStations++; break;
                    case "water_purifier": purifiers++; break;
                    case "clinic": clinics++; break;
                    case "compost_works": composts++; break;
                    case "waterwheel": waterwheels++; break;
                }
            }

            string pickDefId = null;
            int housingCap = sim.GetTotalHousingCapacity();
            int pendingQueued = sim.Factory.Queue.Count;
            int lumberStock = sim.GetTotalStock("lumber");
            int stoneStock = sim.GetTotalStock("raw_stone");
            int flourStock = sim.GetTotalStock("koromo_flour");
            float waterQual = sim.WaterFlow.AverageWaterQuality;
            float waste = sim.Ecosystem.ColonyWaste;

            int targetFarms = Math.Min(8, 1 + sim.Shrimp.Count / 10);
            int targetMills = Math.Min(6, 1 + sim.Shrimp.Count / 14);
            int targetWaterworks = Math.Min(8, 1 + sim.Shrimp.Count / 10);
            int targetLumbermills = Math.Min(4, 1 + sim.Shrimp.Count / 14);
            int targetRefineries = Math.Min(5, 1 + sim.Shrimp.Count / 14);
            int targetWarehouses = Math.Min(8, 1 + sim.GetTotalColonyStoredItems() / 220);
            int targetDining = Math.Min(5, 1 + sim.Shrimp.Count / 16);
            int targetRecreation = Math.Min(4, 1 + sim.Shrimp.Count / 18);
            int targetPurifiers = Math.Min(4, 1 + sim.Shrimp.Count / 28);
            int targetWaste = Math.Min(3, 1 + sim.Shrimp.Count / 32);
            int targetBaths = Math.Min(3, 1 + sim.Shrimp.Count / 36);
            bool hasMama = CountSpeciesAndQueued(sim, "mama_ebi") > 0;
            int softPopCap = sim.GetCurrentSoftPopCap();
            int demandHousingCap = Math.Min(softPopCap, sim.Shrimp.Count + pendingQueued + (hasMama ? 6 : 2));
            bool baseSupplyReady = lumbermills > 0 && farms > 0 && mills > 0 && waterworks > 0 && refineries > 0 &&
                                   dining > 0 && rest > 0 && recreation > 0;

            // Prioritize essential supply chain and emergency water-quality recovery before surplus expansion
            if (lumbermills == 0) pickDefId = "lumbermill";
            else if (housingCap <= sim.Shrimp.Count && lumberStock >= 6) pickDefId = "house";
            else if (farms == 0) pickDefId = "farm";
            else if (mills == 0) pickDefId = "mill";
            else if (waterworks == 0) pickDefId = "waterworks";
            else if (baseSupplyReady && waterQual < 65f && purifiers < targetPurifiers && lumberStock >= 6 && stoneStock >= 6) pickDefId = "water_purifier";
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
            else if (baseSupplyReady && waterQual < (sim.Shrimp.Count >= 80 ? 91f : 75f) && sim.Shrimp.Count >= 36 && purifiers < targetPurifiers && lumberStock >= 8 && stoneStock >= 8) pickDefId = "water_purifier";
            else if (wasteStations < targetWaste && (waste >= 35f || sim.Shrimp.Count >= 40) && lumberStock >= 5) pickDefId = "waste_station";
            else if (dining < targetDining && lumberStock >= 8 && (flourStock >= 20 || sim.Shrimp.Count < 36)) pickDefId = "dining";
            else if (recreation < targetRecreation && lumberStock >= 10 && (flourStock >= 20 || sim.Shrimp.Count < 36)) pickDefId = "recreation";
            else if (bathhouses < targetBaths && (sim.Ecosystem.AverageHygiene < 70f || sim.Shrimp.Count >= 42) && (flourStock >= 20 || sim.Shrimp.Count < 36) && lumberStock >= 8 && stoneStock >= 6) pickDefId = "bathhouse";
            else if (clinics == 0 && (sim.ImmobilizedCount > 0 || sim.Shrimp.Count >= 44) && (flourStock >= 20 || sim.Shrimp.Count < 36) && lumberStock >= 9 && stoneStock >= 4) pickDefId = "clinic";
            else if (composts < Math.Min(2, Math.Max(1, wasteStations)) && (waste >= 45f || sim.Shrimp.Count >= 46) && (flourStock >= 20 || sim.Shrimp.Count < 36) && lumberStock >= 7 && stoneStock >= 3) pickDefId = "compost_works";
            else if (coldBaths == 0 && bathhouses > 0 && sim.Shrimp.Count >= 48 && flourStock >= 20 && lumberStock >= 4 && stoneStock >= 5) pickDefId = "cold_bath";
            else if (waterwheels == 0 && mills > 0 && sim.Shrimp.Count >= 52 && flourStock >= 20 && lumberStock >= 8 && stoneStock >= 4) pickDefId = "waterwheel";
            else if (housingCap < demandHousingCap && lumberStock >= 6)
                pickDefId = "house";

            if (string.IsNullOrEmpty(pickDefId))
            {
                CommanderStatus = new("auto.balanced");
                return;
            }

            bool isUrgentBottleneck = pickDefId == "lumbermill" ||
                                      (pickDefId == "house" && housingCap <= sim.Shrimp.Count) ||
                                      (pickDefId == "water_purifier" && waterQual < 65f);
            if (sim.StandardGrowth && !isUrgentBottleneck && lumbermills > 0 &&
                sim.Config.Buildings.TryGetValue(pickDefId, out var planned))
            {
                int reserve = 10;
                foreach (var item in planned.buildCost)
                    if (item.resourceId == "lumber") reserve += item.amount;
                if (lumberStock < reserve)
                {
                    CommanderStatus = new("auto.reserve", lumberStock, reserve);
                    return;
                }
            }
            if (underConst >= (isUrgentBottleneck ? 3 : 2))
            {
                CommanderStatus = new("auto.building");
                return;
            }

            // Avoid stalling queue with unaffordable projects when at least 1 construction is already queued
            if (underConst >= 1 && !CanMostlyAffordSoon(sim, pickDefId))
            {
                CommanderStatus = new("auto.materials", id: pickDefId);
                return;
            }

            if (TryFindDistributedBuildSpot(sim, pickDefId, sim.Buildings.Count, out int gx, out int gy) &&
                sim.TryPlacePlannedBuilding(pickDefId, gx, gy, out _, out _))
            {
                AutoBuildsOrderedCount++;
                string bName = sim.Config.Buildings[pickDefId].name;
                CommanderStatus = new("auto.planned", gx, gy, pickDefId);
                commander.StatusText = $"{bName}の建築を指示！";
            }
            else
            {
                CommanderStatus = new("auto.site", id: pickDefId);
            }
        }

        private void RunTrafficStep(SimulationEngine sim, ShrimpAgent traffic)
        {
            if (!sim.Policy.AllowAutoWaterway)
            {
                TrafficStatus = new("auto.canalOff");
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
                TrafficStatus = new("auto.wood");
                return;
            }

            // Scale the public canal network with the number of destinations. Manual placement stays unrestricted.
            if (sim.Map.Waterways.CountActiveWaterways() >= 32 + sim.Buildings.Count * 3)
            {
                TrafficStatus = new("auto.enough");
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
                    if (wwNeighbors >= 3 || (wwNeighbors == 2 && WouldFillSquare(sim.Map.Waterways,x,y))) continue;
                    int congestedNeighbor = HasCongestedWaterwayNeighbor(sim, x, y) ? 1 : 0;
                    int nearBldg = HasAdjacentBuilding(sim.Map, x, y) ? 1 : 0;

                    bool needsBldgLink = nearBldg > 0 && BuildingNeedsWaterwayConnector(sim.Map, x, y);
                    if (!needsBldgLink && heat < (congestedNeighbor > 0 ? .45f : wwNeighbors > 0 ? .8f : .9f)) continue;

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
                TrafficStatus = new("auto.laid", bestTile.x, bestTile.y);
                traffic.StatusText = $"({bestTile.x},{bestTile.y}) に水路を敷設！";
            }
            else
            {
                TrafficStatus = new("auto.flow");
            }
        }

        private void RunMamaStep(SimulationEngine sim, ShrimpAgent mama)
        {
            if (!sim.Policy.AllowAutoProduce)
            {
                MamaStatus = new("auto.hatchOff");
                return;
            }

            int baseStageCap = Math.Max(sim.CurrentStage.clearTargetPopulation + 16, 40);
            int softColonyCap = sim.StandardGrowth || HasEcosystemEngagement(sim) ? sim.GetCurrentSoftPopCap() : baseStageCap;
            if (sim.Shrimp.Count + sim.Factory.Queue.Count >= softColonyCap)
            {
                MamaStatus = new("auto.capacity");
                return;
            }

            if (!sim.Ecosystem.CheckReadiness(sim, out var blockReason))
            {
                MamaStatus = blockReason;
                return;
            }

            BuildingInstance factory = sim.Factory.FindBestActiveFactory(sim);
            int activeFactories = sim.CountActiveBuildingsByDef("factory");
            if (factory == null)
            {
                MamaStatus = new("auto.factory");
                return;
            }

            int maxQueue = Math.Max(2, activeFactories * 2);
            if (sim.Factory.Queue.Count >= maxQueue)
            {
                MamaStatus = new("auto.queue");
                return;
            }

            string targetSpecies = PickNextMamaSpecies(sim);
            if (string.IsNullOrEmpty(targetSpecies) || !sim.Config.Recipes.ContainsKey(targetSpecies))
                return;

            if (!CanAffordWithSafety(sim, targetSpecies, out string shortage))
            {
                MamaStatus = new("auto.stock", id: shortage);
                return;
            }

            if (sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, targetSpecies, out _))
            {
                AutoProductionsOrderedCount++;
                string spName = sim.Config.Species.TryGetValue(targetSpecies, out var sp) ? sp.name : targetSpecies;
                MamaStatus = new("auto.ordered", id: targetSpecies);
                mama.StatusText = $"{spName}の誕生を手配！";
            }
            else MamaStatus = new(sim.CanProduce ? "auto.retry" : "auto.locked");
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

            if (sim.StandardGrowth && sim.Shrimp.Count >= 9 && CountSpeciesAndQueued(sim, "explorer_ebi") == 0 &&
                CanAffordWithSafety(sim, "explorer_ebi")) return "explorer_ebi";

            string[] workers = { "ebifly", "sakuraebi", "black_tiger", "kurumaebi", "ise_ebi" };
            int startIdx = (sim.Shrimp.Count + sim.Factory.TotalProducedCount) % workers.Length;
            for (int off = 0; off < workers.Length; off++)
            {
                string candidate = workers[(startIdx + off) % workers.Length];
                if (CanAffordWithSafety(sim, candidate)) return candidate;
            }
            return "ebifly";
        }

        private static bool CanAffordWithSafety(SimulationEngine sim, string speciesId) =>
            CanAffordWithSafety(sim, speciesId, out _);

        private static bool CanAffordWithSafety(SimulationEngine sim, string speciesId, out string shortage)
        {
            shortage = null;
            if (!sim.Config.Recipes.TryGetValue(speciesId, out var rec)) return false;
            int pop = sim.Shrimp.Count;
            for (int i = 0; i < rec.ingredients.Count; i++)
            {
                var ing = rec.ingredients[i];
                int safety = 0;
                if (ing.resourceId == "koromo_flour")
                    safety = pop >= 40 ? pop : Math.Max(4, pop - sim.GetTotalStock("koromo_wheat"));
                else if (ing.resourceId == "purupuru_water")
                    safety = pop >= 40 ? Math.Max(25, pop / 2) : 4;
                if (sim.GetTotalStock(ing.resourceId) < ing.amount + safety)
                {
                    shortage = ing.resourceId;
                    return false;
                }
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

        internal static bool TryFindDistributedBuildSpot(SimulationEngine sim, string defId, int buildingCount, out int outX, out int outY)
        {
            outX = 0;
            outY = 0;
            if (!sim.Config.Buildings.TryGetValue(defId, out var def)) return false;

            int cx = sim.Map.Width / 2;
            int cy = sim.Map.Height / 2;
            float sectorAngle = ((buildingCount * 137.5f) % 360f) * Mathf.Deg2Rad;
            Vector2 preferredDir = new Vector2(Mathf.Cos(sectorAngle), Mathf.Sin(sectorAngle));

            bool preferCanalAdjacent = defId == "water_purifier" || defId == "bathhouse" || defId == "cold_bath" ||
                                       defId == "waterwheel" || defId == "expedition_port";
            bool seekChain = defId == "waterwheel" || defId == "cold_bath" ||
                (defId == "bathhouse" && sim.WaterFlow.GreenhouseFarmIds.Count == 0);
            int maxR = (preferCanalAdjacent || sim.Shrimp.Count >= 45) ? 26 : 18;

            float bestScore = float.MaxValue;
            bool found = false;

            for (int r = 3; r <= maxR; r++)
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

                        float canalBonus = (preferCanalAdjacent && HasCardinalSurfaceWaterwayNeighbor(sim.Map, gx, gy, def.width, def.height))
                            ? -22f
                            : 0f;
                        if (canalBonus < 0 && seekChain && EnablesChain(sim, defId, gx, gy, def.width, def.height))
                            canalBonus -= 40f;
                        float score = r + (crowded ? 12f : 0f) + sectorAlign * 3.5f + canalBonus;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            outX = gx;
                            outY = gy;
                            found = true;
                        }
                    }
                }
                // Keep searching while a less crowded site can still beat the current candidate.
                if (found && r + 1 - (seekChain ? 62f : preferCanalAdjacent ? 22f : 0f) >= bestScore) return true;
            }
            return found;
        }

        private static bool EnablesChain(SimulationEngine sim, string id, int x, int y, int w, int h)
        {
            if (id == "waterwheel")
            {
                foreach (var b in sim.Buildings)
                    if (b.IsEnabled && (b.DefId == "mill" || b.DefId == "lumbermill" || b.DefId == "refinery") &&
                        WaterFlowSystem.InWheelRange(x, y, b)) return true;
                return false;
            }

            var network = sim.Map.Waterways;
            for (int cy = y - 1; cy <= y + h; cy++)
            for (int cx = x - 1; cx <= x + w; cx++)
            {
                if ((cx >= x && cx < x + w) == (cy >= y && cy < y + h)) continue;
                if (!network.HasWaterway(cx, cy, WaterwayLayer.Surface)) continue;
                if (id == "bathhouse")
                {
                    foreach (var b in sim.Buildings)
                        if (b.IsEnabled && b.DefId == "farm" &&
                            cx >= b.GridX-1 && cx <= b.GridX+b.Width &&
                            cy >= b.GridY-1 && cy <= b.GridY+b.Height) return true;
                    continue;
                }
                if (Warm(cx + 1, cy) || Warm(cx - 1, cy) || Warm(cx, cy + 1) || Warm(cx, cy - 1)) return true;
            }
            return false;

            bool Warm(int tx, int ty) => network.HasWaterway(tx, ty, WaterwayLayer.Surface) &&
                network.GetCell(tx, ty).WaterTemp >= 62f;
        }

        private static bool HasCardinalSurfaceWaterwayNeighbor(WorldMap map, int gx, int gy, int w, int h)
        {
            for (int ty = gy - 1; ty <= gy + h; ty++)
            {
                for (int tx = gx - 1; tx <= gx + w; tx++)
                {
                    if (!map.InBounds(tx, ty)) continue;
                    if (tx >= gx && tx < gx + w && ty >= gy && ty < gy + h) continue;
                    bool isCardinalAdj =
                        ((tx >= gx && tx < gx + w) && (ty == gy - 1 || ty == gy + h)) ||
                        ((ty >= gy && ty < gy + h) && (tx == gx - 1 || tx == gx + w));
                    if (isCardinalAdj && map.Waterways.HasWaterway(tx, ty, WaterwayLayer.Surface))
                        return true;
                }
            }
            return false;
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

        public static bool WouldFillSquare(WaterwayNetwork net,int x,int y)
        {
            for (int dx=-1;dx<=1;dx+=2)
                if (net.HasWaterway(x+dx,y))
                    for (int dy=-1;dy<=1;dy+=2)
                        if (net.HasWaterway(x,y+dy) && net.HasWaterway(x+dx,y+dy)) return true;
            return false;
        }

        private static readonly int[] nx = { 0, 1, 0, -1 };
        private static readonly int[] ny = { -1, 0, 1, 0 };
        private static bool BuildingNeedsWaterwayConnector(WorldMap map, int x, int y)
        {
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
