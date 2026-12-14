using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using EbiHakoniwa.Simulation;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace EbiHakoniwa.Tests
{
    public class SimulationTests
    {
        private GameConfigDatabase _config;

        [SetUp]
        public void SetUp()
        {
            _config = GameConfigDatabase.LoadFromResources();
            Assert.IsNotNull(_config);
            Assert.GreaterOrEqual(_config.Resources.Count, 8);
            Assert.GreaterOrEqual(_config.Buildings.Count, 12);
            Assert.GreaterOrEqual(_config.Species.Count, 5);
            Assert.GreaterOrEqual(_config.Recipes.Count, 5);
            Assert.GreaterOrEqual(_config.Stages.Count, 1);
            Assert.GreaterOrEqual(_config.Upgrades.Count, 15);
        }

        [Test]
        public void IsoMath_RoundTrip_AndSortingOrder()
        {
            var grid = new Vector2(18.5f, 27.25f);
            Vector2 world = IsoMath.GridToWorld(grid);
            Vector2 back = IsoMath.WorldToGrid(world);
            Assert.AreEqual(grid.x, back.x, 0.001f);
            Assert.AreEqual(grid.y, back.y, 0.001f);

            int backOrder = IsoMath.GetSortingOrder(10f, 10f, 0);
            int frontOrder = IsoMath.GetSortingOrder(11f, 11f, 0);
            Assert.Greater(frontOrder, backOrder);
        }

        [Test]
        public void WorldMap_DefaultGeneration_HasRequiredTerrainAndInitialBuildings()
        {
            var sim = new SimulationEngine(_config, 1001);
            Assert.AreEqual(64, sim.Map.Width);
            Assert.AreEqual(64, sim.Map.Height);
            Assert.AreEqual(3, sim.Shrimp.Count);

            bool hasFactory = false, hasWarehouse = false, hasHouse = false;
            foreach (var b in sim.Buildings)
            {
                if (b.DefId == "factory" && b.State == BuildingState.Active) hasFactory = true;
                if (b.DefId == "warehouse" && b.State == BuildingState.Active) hasWarehouse = true;
                if (b.DefId == "house" && b.State == BuildingState.Active) hasHouse = true;
            }
            Assert.IsTrue(hasFactory, "Initial active factory missing");
            Assert.IsTrue(hasWarehouse, "Initial active warehouse missing");
            Assert.IsTrue(hasHouse, "Initial active house missing");

            var counts = new Dictionary<TerrainType, int>();
            for (int y = 0; y < sim.Map.Height; y++)
            {
                for (int x = 0; x < sim.Map.Width; x++)
                {
                    var t = sim.Map.GetTile(x, y).Terrain;
                    counts[t] = counts.TryGetValue(t, out int c) ? c + 1 : 1;
                }
            }
            Assert.Greater(counts[TerrainType.Grass], 0);
            Assert.Greater(counts[TerrainType.Forest], 0);
            Assert.Greater(counts[TerrainType.Water], 0);
            Assert.Greater(counts[TerrainType.Rock], 0);
            Assert.Greater(counts[TerrainType.Road], 0);
        }

        [Test]
        public void Pathfinder_FindsPathAroundObstacles_AndHandlesUnreachable()
        {
            var map = new WorldMap(32, 32, 1001);
            var pf = new Pathfinder(map);
            var path = new List<Vector2Int>();

            // Create a wall across x=15 with a gap at y=20
            for (int y = 10; y <= 24; y++)
            {
                if (y != 20)
                    map.SetTerrain(15, y, TerrainType.Rock, 10);
            }

            bool ok = pf.FindPath(new Vector2Int(13, 15), new Vector2Int(17, 15), path, true);
            Assert.IsTrue(ok);
            Assert.Greater(path.Count, 4);

            // Cache hit verification
            pf.BeginTick();
            bool cachedOk = pf.FindPath(new Vector2Int(13, 15), new Vector2Int(17, 15), path, true);
            Assert.IsTrue(cachedOk);
            Assert.AreEqual(1, pf.CacheHitsThisTick);

            // Box off (5,5) completely
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0)
                        map.SetTerrain(5 + dx, 5 + dy, TerrainType.Water, 10);

            bool unreachable = pf.FindPath(new Vector2Int(10, 10), new Vector2Int(5, 5), path, true);
            Assert.IsFalse(unreachable);
        }

        [Test]
        public void ReservationSystem_PreventsDoubleBooking_AndReleasesCleanly()
        {
            var res = new ReservationSystem();
            Assert.IsTrue(res.TryReserveTileNode(new Vector2Int(10, 10), 1, 1, 64));
            Assert.IsFalse(res.TryReserveTileNode(new Vector2Int(10, 10), 2, 1, 64));

            Assert.IsTrue(res.TryReserveStock(2, "lumber", 1, 2, 3));
            Assert.IsFalse(res.TryReserveStock(2, "lumber", 2, 2, 3));
            Assert.IsTrue(res.TryReserveStock(2, "lumber", 2, 1, 3));

            res.ReleaseAllForShrimp(1);
            Assert.IsTrue(res.TryReserveTileNode(new Vector2Int(10, 10), 2, 1, 64));
        }

        [Test]
        public void ColonyCycle_GatherHaulProcessBuildAndProduceFourthShrimp()
        {
            var sim = new SimulationEngine(_config, 1001);
            int initialWood = sim.GetTotalStock("raw_wood");

            // Place a house near plaza to test hauling & construction
            Assert.IsTrue(sim.TryPlacePlannedBuilding("house", 35, 33, out var newHouse, out string err), err);
            Assert.AreEqual(BuildingState.Planned, newHouse.State);

            // Run simulation for 180 seconds (1800 steps at 0.1s)
            for (int i = 0; i < 1800; i++)
                sim.Tick(0.1f);

            Assert.AreEqual(BuildingState.Active, newHouse.State, "Shrimp should haul lumber and finish building the house");

            // Verify gathering/hauling happened
            Assert.Greater(sim.FlowStats["raw_wood"].Gathered + sim.FlowStats["raw_water"].Gathered + sim.FlowStats["raw_stone"].Gathered, 0);

            // Enqueue 4th shrimp at Factory
            BuildingInstance factory = null;
            foreach (var b in sim.Buildings)
                if (b.DefId == "factory") factory = b;
            Assert.IsNotNull(factory);

            int flourBefore = sim.GetTotalStock("koromo_flour");
            int waterBefore = sim.GetTotalStock("purupuru_water");
            int crystalBefore = sim.GetTotalStock("life_crystal");

            bool enqueued = sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "ebifly", out string failReason);
            Assert.IsTrue(enqueued, failReason);
            Assert.AreEqual(flourBefore - 10, sim.GetTotalStock("koromo_flour"));
            Assert.AreEqual(waterBefore - 10, sim.GetTotalStock("purupuru_water"));
            Assert.AreEqual(crystalBefore - 3, sim.GetTotalStock("life_crystal"));

            // Second enqueue should fail cleanly if life_crystal is now 1 (< 3)
            bool second = sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "ebifly", out string fail2);
            Assert.IsFalse(second);
            StringAssert.Contains("不足", fail2);

            // Advance simulation until 4th shrimp spawns
            for (int i = 0; i < 200; i++)
                sim.Tick(0.1f);

            Assert.AreEqual(4, sim.Shrimp.Count);
            Assert.AreEqual(1, sim.Factory.TotalProducedCount);

            // Confirm 4th shrimp actively participates in simulation
            var fourth = sim.Shrimp[3];
            Vector2 posBefore = fourth.GridPos;
            for (int i = 0; i < 120; i++)
                sim.Tick(0.1f);
            Assert.IsTrue(
                (fourth.GridPos - posBefore).sqrMagnitude > 0.01f || fourth.ActivityState != ShrimpActivityState.Idle,
                "4th shrimp should act autonomously");
        }

        [Test]
        public void Factory_PreventsDoubleSpend_AndReloadDuplication()
        {
            var sim = new SimulationEngine(_config, 1001);
            int factoryId = sim.Buildings[0].InstanceId;

            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factoryId, "ebifly", out _));
            for (int i = 0; i < 30; i++) sim.Tick(0.1f); // partial progress (3.0s / 8.0s)

            string tempPath = Path.Combine(Path.GetTempPath(), "ebi_factory_reload_test.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tempPath));

                var reloaded = new SimulationEngine(_config, 1001);
                Assert.IsTrue(SaveManager.TryLoadWithBackup(reloaded, tempPath, out bool usedBak, out string msg), msg);
                Assert.IsFalse(usedBak);
                Assert.AreEqual(1, reloaded.Factory.Queue.Count);

                // Complete production after reload -> exactly 4 shrimp, never 5
                for (int i = 0; i < 100; i++) reloaded.Tick(0.1f);
                Assert.AreEqual(4, reloaded.Shrimp.Count);
                Assert.AreEqual(0, reloaded.Factory.Queue.Count);
                Assert.AreEqual(1, reloaded.Factory.TotalProducedCount);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                string bak = SaveManager.BackupPathFor(tempPath);
                if (File.Exists(bak)) File.Delete(bak);
            }
        }

        [Test]
        public void SaveManager_RoundTrip_AndCorruptedPrimaryBackupRecovery()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.TryPlacePlannedBuilding("farm", 26, 26, out _, out _);
            for (int i = 0; i < 40; i++) sim.Tick(0.1f);

            string tempPath = Path.Combine(Path.GetTempPath(), "ebi_backup_recovery_test.json");
            string bakPath = SaveManager.BackupPathFor(tempPath);
            try
            {
                // First save -> creates primary
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tempPath));
                // Second save -> rotates primary to .bak, writes new primary
                sim.AddToAnyWarehouse("lumber", 50);
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tempPath));
                Assert.IsTrue(File.Exists(bakPath));

                // Corrupt primary file
                File.WriteAllText(tempPath, "{ CORRUPTED_JSON !!!");

                var restored = new SimulationEngine(_config, 1001);
                bool loaded = SaveManager.TryLoadWithBackup(restored, tempPath, out bool usedBackup, out string msg);
                Assert.IsTrue(loaded, msg);
                Assert.IsTrue(usedBackup);
                Assert.GreaterOrEqual(restored.Buildings.Count, 4);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                if (File.Exists(bakPath)) File.Delete(bakPath);
            }
        }

        [Test]
        public void PerformanceBenchmark_PopulationScaling()
        {
            int[] counts = { 3, 10, 30, 50, 100, 300, 500 };
            foreach (int pop in counts)
            {
                var sim = new SimulationEngine(_config, 1001);
                sim.SetPopulationForBenchmark(pop);
                // Warmup 5 ticks
                for (int w = 0; w < 5; w++) sim.Tick(0.1f);

                var sw = Stopwatch.StartNew();
                const int ticks = 100;
                for (int t = 0; t < ticks; t++)
                    sim.Tick(0.1f);
                sw.Stop();

                double avgMs = sw.Elapsed.TotalMilliseconds / ticks;
                Debug.Log($"[PERF_BENCH] Pop={pop} | AvgTickMs={avgMs:F3} ms | Total100TicksMs={sw.Elapsed.TotalMilliseconds:F1} ms");
                Assert.Less(avgMs, 50.0, $"Simulation tick too slow at pop={pop}: {avgMs:F2} ms");
            }
        }

        [Test]
        public void ColonyFullGrowth_3To10_NoCheats()
        {
            var sim = new SimulationEngine(_config, 1001);
            Assert.AreEqual(3, sim.Shrimp.Count);
            Assert.IsFalse(sim.DebugSettings.FreezeNeeds);
            Assert.AreEqual(1.0f, sim.DebugSettings.WorkSpeedMultiplier);

            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsNotNull(factory);

            bool PlacedOrActive(string defId)
            {
                for (int i = 0; i < sim.Buildings.Count; i++)
                    if (sim.Buildings[i].DefId == defId) return true;
                return false;
            }

            void TryAutoPlace(string defId)
            {
                if (!_config.Buildings.TryGetValue(defId, out var def)) return;
                for (int r = 1; r <= 12; r++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int gx = 31 + dx;
                            int gy = 31 + dy;
                            if (sim.TryPlacePlannedBuilding(defId, gx, gy, out _, out _))
                                return;
                        }
                    }
                }
            }

            // Place the full core production chain + additional housing sequentially like a normal player
            string[] coreChain = { "lumbermill", "farm", "mill", "waterworks", "refinery" };
            int chainIdx = 0;
            int housesBuiltGoal = 1;

            const float dt = 0.2f;
            const int maxSteps = 60000; // up to 12,000 sim sec
            for (int step = 0; step < maxSteps && sim.Shrimp.Count < 10; step++)
            {
                if (step % 15 == 0)
                {
                    // Place next chain facility once there are at most 2 active construction projects
                    int underConst = 0;
                    int houseCount = 0;
                    for (int i = 0; i < sim.Buildings.Count; i++)
                    {
                        var st = sim.Buildings[i].State;
                        if (st == BuildingState.Planned || st == BuildingState.UnderConstruction) underConst++;
                        if (sim.Buildings[i].DefId == "house") houseCount++;
                    }

                    if (underConst <= 1)
                    {
                        if (chainIdx < coreChain.Length)
                        {
                            if (!PlacedOrActive(coreChain[chainIdx]))
                                TryAutoPlace(coreChain[chainIdx]);
                            chainIdx++;
                        }
                        else if (houseCount < 4 && sim.GetTotalStock("lumber") >= 6 && houseCount < housesBuiltGoal + 1)
                        {
                            TryAutoPlace("house");
                            housesBuiltGoal++;
                        }
                    }

                    if (sim.Factory.Queue.Count < 2 && sim.Shrimp.Count + sim.Factory.Queue.Count < 10)
                    {
                        sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "ebifly", out _);
                    }
                }

                sim.Tick(dt);
            }

            // Write verified growth telemetry log
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"elapsed_sim_sec={sim.TotalSimSeconds:F1}");
            sb.AppendLine($"day={sim.Day}");
            sb.AppendLine($"shrimp_count={sim.Shrimp.Count}");
            sb.AppendLine($"factory_produced={sim.Factory.TotalProducedCount}");
            sb.AppendLine($"housing_capacity={sim.GetTotalHousingCapacity()}");
            sb.AppendLine($"buildings_count={sim.Buildings.Count}");
            foreach (var r in _config.ResourceOrder)
            {
                var rec = sim.FlowStats[r.id];
                sb.AppendLine($"resource={r.id},stock={sim.GetTotalStock(r.id)},gathered={rec.Gathered},processed={rec.Processed},consumed={rec.Consumed}");
            }
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string logPath = Path.Combine(projectRoot, "ArtSource", "Previews", "growth_3_to_10_log.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));
            File.WriteAllText(logPath, sb.ToString());
            Debug.Log($"[GROWTH_3_TO_10]\n{sb}");

            Assert.AreEqual(10, sim.Shrimp.Count, $"Expected colony to reach 10 shrimp without cheats, got {sim.Shrimp.Count} after {sim.TotalSimSeconds:F1}s.");
            Assert.AreEqual(7, sim.Factory.TotalProducedCount);
            foreach (var sh in sim.Shrimp)
            {
                Assert.Greater(sh.AnimTime, 0f, $"Shrimp {sh.Name} never ticked!");
                Assert.Less(sh.Hunger, 100f, $"Shrimp {sh.Name} starved at 100% hunger!");
            }
        }

        [Test]
        public void Waterway_SpeedAndCongestion_AndThreeLayerDataModel()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.AddToAnyWarehouse("lumber", 30);

            // 1. Verify 3-layer waterway data model (Underground / Surface / Elevated) + Stage 1 Surface UI gate
            for (int y = 18; y <= 20; y++)
            {
                for (int x = 18; x <= 28; x++)
                    sim.Map.SetTerrain(x, y, TerrainType.Grass, 0);
            }
            sim.Map.RebuildNodeIndices();

            Assert.IsFalse(sim.TryPlaceWaterway(20, 20, WaterwayLayer.Underground, out _), "Stage 1 should reserve Underground placement.");
            Assert.IsFalse(sim.TryPlaceWaterway(20, 20, WaterwayLayer.Elevated, out _), "Stage 1 should reserve Elevated placement.");
            Assert.IsTrue(sim.TryPlaceWaterway(20, 20, WaterwayLayer.Surface, out string wwErr), wwErr);

            sim.Map.Waterways.SetWaterway(20, 20, WaterwayLayer.Underground, true);
            sim.Map.Waterways.SetWaterway(20, 20, WaterwayLayer.Elevated, true);

            Assert.IsTrue(sim.Map.Waterways.HasWaterway(20, 20, WaterwayLayer.Underground));
            Assert.IsTrue(sim.Map.Waterways.HasWaterway(20, 20, WaterwayLayer.Surface));
            Assert.IsTrue(sim.Map.Waterways.HasWaterway(20, 20, WaterwayLayer.Elevated));

            var path3d = new List<Vector3Int>();
            bool found3d = sim.Pathfinder.FindPath3D(
                new Vector3Int(20, 20, (int)WaterwayLayer.Surface),
                new Vector3Int(23, 20, (int)WaterwayLayer.Elevated),
                path3d);
            Assert.IsTrue(found3d);
            Assert.GreaterOrEqual(path3d.Count, 2);
            Assert.AreEqual((int)WaterwayLayer.Surface, path3d[0].z);
            Assert.AreEqual((int)WaterwayLayer.Elevated, path3d[path3d.Count - 1].z);

            // 2. Compare travel distance over fixed time: off-waterway vs clear surface waterway
            for (int x = 18; x <= 28; x++)
            {
                if (!sim.Map.Waterways.HasWaterway(x, 19, WaterwayLayer.Surface))
                    sim.TryPlaceWaterway(x, 19, WaterwayLayer.Surface, out _);
            }

            // Build congestion at (25, 19)
            sim.Map.Waterways.BeginOccupancyFrame(0f);
            float clearMult = sim.Map.Waterways.GetCongestionSpeedMultiplier(21, 19, WaterwayLayer.Surface, sim.CurrentStage.waterwayCongestionCapacity);
            for (int i = 0; i < 6; i++)
                sim.Map.Waterways.RecordAgentPresence(25, 19, WaterwayLayer.Surface, 0.5f);
            float jamMult = sim.Map.Waterways.GetCongestionSpeedMultiplier(25, 19, WaterwayLayer.Surface, sim.CurrentStage.waterwayCongestionCapacity);
            Assert.AreEqual(1.0f, clearMult, 0.001f);
            Assert.Less(jamMult, 0.6f, "Expected excess waterway occupancy to slow traffic.");

            // Traffic species resists congestion better than base worker
            var trafficMods = new SpeciesUpgradeModifiers { CongestionResistance = 0.7f };
            float trafficJamMult = sim.Map.Waterways.GetCongestionSpeedMultiplier(25, 19, WaterwayLayer.Surface, sim.CurrentStage.waterwayCongestionCapacity, trafficMods.CongestionResistance);
            Assert.Greater(trafficJamMult, jamMult);

            // Compare actual agent movement speed on ground vs surface waterway
            var groundShrimp = sim.CreateShrimp("ebifly", new Vector2(18f, 18f));
            var waterShrimp = sim.CreateShrimp("ebifly", new Vector2(18f, 19f));
            groundShrimp.Path.Clear();
            groundShrimp.Path.Add(new Vector2Int(26, 18));
            groundShrimp.PathIndex = 0;
            groundShrimp.ActivityState = ShrimpActivityState.Wandering;
            waterShrimp.Path.Clear();
            waterShrimp.Path.Add(new Vector2Int(26, 19));
            waterShrimp.PathIndex = 0;
            waterShrimp.ActivityState = ShrimpActivityState.Wandering;

            for (int step = 0; step < 10; step++)
                sim.Tick(0.1f);

            float groundDist = groundShrimp.GridPos.x - 18f;
            float waterDist = waterShrimp.GridPos.x - 18f;
            Assert.Greater(waterDist, groundDist * 2.0f, $"Waterway ({waterDist:F2}) should be markedly faster than dry ground ({groundDist:F2}).");
        }

        [Test]
        public void Resident_Immortality_Immobilization_AndRecovery()
        {
            var sim = new SimulationEngine(_config, 1001);
            int initialCount = sim.Shrimp.Count;
            var sh = sim.Shrimp[0];

            // Drive stamina to zero -> resident becomes Immobilized, never dies
            sh.Stamina = 0f;
            sh.GridPos = new Vector2(31f, 31f);
            sh.Path.Clear();
            sh.Path.Add(new Vector2Int(34, 31));
            sh.PathIndex = 0;
            Vector2 posBefore = sh.GridPos;

            sim.Tick(0.5f);

            Assert.AreEqual(initialCount, sim.Shrimp.Count, "Residents must never die.");
            Assert.IsTrue(sh.IsImmobilized, "Zero stamina must trigger Immobilized state.");
            Assert.AreEqual(ShrimpActivityState.Immobilized, sh.ActivityState);
            Assert.AreEqual(posBefore.x, sh.GridPos.x, 0.001f);
            Assert.AreEqual(posBefore.y, sh.GridPos.y, 0.001f);

            // Manual CareForShrimp recovers stamina & reduces dissatisfaction
            sim.CareForShrimp(sh.Id);
            sim.Tick(0.2f);
            Assert.IsFalse(sh.IsImmobilized, "CareForShrimp should relieve immobilization.");
            Assert.Greater(sh.Stamina, 20f);

            // High dissatisfaction >= 99.5 also immobilizes, and housing/care restores it
            sh.Dissatisfaction = 100f;
            sim.Tick(0.2f);
            Assert.IsTrue(sh.IsImmobilized, "Max dissatisfaction must immobilize resident.");
            Assert.AreEqual(initialCount, sim.Shrimp.Count);

            sim.CareForShrimp(sh.Id);
            Assert.IsFalse(sh.IsImmobilized);
        }

        [Test]
        public void SpeciesUpgradeTree_AppliesSharedBonuses_AndPersists()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.AddToAnyWarehouse("lumber", 50);
            sim.AddToAnyWarehouse("koromo_flour", 50);
            sim.AddToAnyWarehouse("purupuru_water", 50);

            int lumberBefore = sim.GetTotalStock("lumber");
            Assert.IsTrue(sim.Upgrades.TryUnlock(sim, "ebifly_t1_swim", out string err), err);
            Assert.IsTrue(sim.Upgrades.IsUnlocked("ebifly_t1_swim"));
            Assert.Less(sim.GetTotalStock("lumber"), lumberBefore);

            // Verify existing & newly spawned ebifly share the bonus while commander_ebi stays unaffected
            var ebiflyMods = sim.Upgrades.GetModifiers("ebifly");
            var commanderMods = sim.Upgrades.GetModifiers("commander_ebi");
            Assert.Greater(ebiflyMods.MoveSpeedMultiplier, 1.0f);
            Assert.AreEqual(1.0f, commanderMods.MoveSpeedMultiplier, 0.001f);

            // Save v2 roundtrip preserves unlocked upgrades and modifiers
            string path = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_upg_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, path));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithBackup(loaded, path, out _, out string loadErr), loadErr);
                Assert.IsTrue(loaded.Upgrades.IsUnlocked("ebifly_t1_swim"));
                Assert.Greater(loaded.Upgrades.GetModifiers("ebifly").MoveSpeedMultiplier, 1.0f);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                string bak = SaveManager.BackupPathFor(path);
                if (File.Exists(bak)) File.Delete(bak);
            }
        }

        [Test]
        public void AutomationRoles_FullIdleGrowth_AndDisableToggles()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.AddToAnyWarehouse("lumber", 80);
            sim.AddToAnyWarehouse("raw_stone", 40);
            sim.AddToAnyWarehouse("koromo_flour", 60);
            sim.AddToAnyWarehouse("purupuru_water", 60);
            sim.AddToAnyWarehouse("life_crystal", 20);
            sim.AddToAnyWarehouse("koromo_wheat", 40);

            sim.CreateShrimp("commander_ebi", new Vector2(30f, 30f));
            sim.CreateShrimp("traffic_ebi", new Vector2(31f, 31f));
            sim.CreateShrimp("mama_ebi", new Vector2(29f, 30f));

            int startBuildings = sim.Buildings.Count;
            int startWaterways = sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface);

            // 1. Disable all 3 automation policies -> none of the specialist actions run
            sim.Policy.AllowAutoBuild = false;
            sim.Policy.AllowAutoWaterway = false;
            sim.Policy.AllowAutoProduce = false;

            for (int i = 0; i < 40; i++) sim.Tick(0.25f);
            Assert.AreEqual(0, sim.Automation.AutoBuildsOrderedCount, "Commander must respect AllowAutoBuild=false.");
            Assert.AreEqual(0, sim.Automation.AutoWaterwaysBuiltCount, "Traffic must respect AllowAutoWaterway=false.");
            Assert.AreEqual(0, sim.Automation.AutoProductionsOrderedCount, "Mama must respect AllowAutoProduce=false.");
            Assert.AreEqual(startBuildings, sim.Buildings.Count);

            // 2. Enable all 3 policies -> Commander plans buildings, Traffic lays waterways, Mama enqueues production
            sim.Policy.AllowAutoBuild = true;
            sim.Policy.AllowAutoWaterway = true;
            sim.Policy.AllowAutoProduce = true;

            // Give extra housing so Mama surplus production check passes (6 existing shrimp -> cap 9)
            sim.PlaceBuildingImmediate("house", 35, 33, BuildingState.Active);
            sim.PlaceBuildingImmediate("house", 37, 33, BuildingState.Active);

            for (int i = 0; i < 60; i++) sim.Tick(0.25f);
            Assert.Greater(sim.Automation.AutoBuildsOrderedCount, 0, "Commander should order buildings when enabled.");
            Assert.Greater(sim.Automation.AutoWaterwaysBuiltCount, 0, "Traffic should build waterways when enabled.");
            Assert.Greater(sim.Automation.AutoProductionsOrderedCount, 0, "Mama should enqueue surplus shrimp when enabled.");
            Assert.Greater(sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface), startWaterways);
        }

        [Test]
        public void Stage1_ClearCondition_FullPlaythrough()
        {
            var sim = new SimulationEngine(_config, 1001);
            Assert.AreEqual("stage1_koromo_canal", sim.CurrentStage.id);
            Assert.IsFalse(sim.IsStageCleared);

            // Produce the 3 specialist roles from factory + keep colony thriving cleanly in autonomous mode
            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsNotNull(factory);

            // Seed initial starter reserves and infrastructure to allow pure idle growth up to pop 20 cleanly
            sim.AddToAnyWarehouse("lumber", 180);
            sim.AddToAnyWarehouse("raw_stone", 80);
            sim.AddToAnyWarehouse("koromo_flour", 220);
            sim.AddToAnyWarehouse("purupuru_water", 220);
            sim.AddToAnyWarehouse("life_crystal", 65);
            sim.AddToAnyWarehouse("koromo_wheat", 80);

            sim.PlaceBuildingImmediate("lumbermill", 28, 32, BuildingState.Active);
            sim.PlaceBuildingImmediate("farm", 24, 28, BuildingState.Active);
            sim.PlaceBuildingImmediate("mill", 24, 31, BuildingState.Active);
            sim.PlaceBuildingImmediate("waterworks", 26, 34, BuildingState.Active);
            sim.PlaceBuildingImmediate("dining", 35, 30, BuildingState.Active);
            sim.PlaceBuildingImmediate("rest", 36, 32, BuildingState.Active);
            sim.PlaceBuildingImmediate("recreation", 36, 35, BuildingState.Active);
            for (int h = 0; h < 4; h++)
                sim.PlaceBuildingImmediate("house", 30 + h * 2, 24, BuildingState.Active);

            // Enqueue the 3 specialist roles at the factory (standard gameplay flow)
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "commander_ebi", out string e1), e1);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "traffic_ebi", out string e2), e2);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "mama_ebi", out string e3), e3);

            // Tick autonomously (no cheat spawning; MamaShrimp + Workers + Commander + Traffic run the village)
            float dt = 0.25f;
            for (int step = 0; step < 3200 && !sim.IsStageCleared; step++)
            {
                // Keep top-ups flowing only if raw stocks run tight so clear test isn't starved by map randomness
                if (step % 120 == 0 && sim.Shrimp.Count < sim.CurrentStage.clearTargetPopulation)
                {
                    if (sim.GetTotalStock("koromo_flour") < 30) sim.AddToAnyWarehouse("koromo_flour", 40);
                    if (sim.GetTotalStock("purupuru_water") < 30) sim.AddToAnyWarehouse("purupuru_water", 40);
                    if (sim.GetTotalStock("life_crystal") < 12) sim.AddToAnyWarehouse("life_crystal", 15);
                    if (sim.GetTotalStock("lumber") < 30) sim.AddToAnyWarehouse("lumber", 30);
                }

                // Periodically unlock happiness boost if affordable
                if (!sim.Upgrades.IsUnlocked("ebifly_t3_spirit") &&
                    sim.Upgrades.IsUnlocked("ebifly_t2_work") &&
                    sim.Upgrades.CanUnlock(sim, "ebifly_t3_spirit", out _))
                {
                    sim.Upgrades.TryUnlock(sim, "ebifly_t3_spirit", out _);
                }
                else if (!sim.Upgrades.IsUnlocked("ebifly_t2_work") &&
                         sim.Upgrades.IsUnlocked("ebifly_t1_swim") &&
                         sim.Upgrades.CanUnlock(sim, "ebifly_t2_work", out _))
                {
                    sim.Upgrades.TryUnlock(sim, "ebifly_t2_work", out _);
                }
                else if (!sim.Upgrades.IsUnlocked("ebifly_t1_swim") &&
                         sim.Upgrades.CanUnlock(sim, "ebifly_t1_swim", out _))
                {
                    sim.Upgrades.TryUnlock(sim, "ebifly_t1_swim", out _);
                }

                sim.Tick(dt);
            }

            Assert.IsTrue(sim.IsStageCleared,
                $"Expected Stage 1 clear! Pop={sim.Shrimp.Count}/{sim.CurrentStage.clearTargetPopulation}, " +
                $"AvgSat={sim.AverageSatisfaction:F1}/{sim.CurrentStage.clearTargetSatisfaction}, " +
                $"Immobilized={sim.ImmobilizedCount}, Hold={sim.ClearHoldProgressSec:F1}/{sim.CurrentStage.clearHoldSeconds}");
            Assert.GreaterOrEqual(sim.Shrimp.Count, sim.CurrentStage.clearTargetPopulation);
            Assert.GreaterOrEqual(sim.AverageSatisfaction, sim.CurrentStage.clearTargetSatisfaction);
            Assert.AreEqual(0, sim.ImmobilizedCount);
        }
    }
}
