using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using EbiHakoniwa.Simulation;
using EbiHakoniwa.Presentation;
using NUnit.Framework;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace EbiHakoniwa.Tests
{
    public class SimulationTests
    {
        [Test]
        public void Slots_RestoreLatestRetainsThreePairsAndIsolatesSlots()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ebi-history-"+System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path=SaveManager.SlotPath(1,dir);
                string other=SaveManager.SlotPath(2,dir);
                string unrelated=path+".notes.archive";
                File.WriteAllText(unrelated,"keep");
                var sim=new SimulationEngine(_config,1001,true);
                Assert.True(SaveManager.SaveAtomic(sim,other));
                Assert.True(VillageSlots.Archive(2,null,dir));
                for (int i=0; i<5; i++)
                {
                    Assert.True(SaveManager.SaveAtomic(sim,path));
                    Assert.True(SaveManager.SaveAtomic(sim,path));
                    Assert.True(VillageSlots.Archive(1,null,dir));
                    sim.CreateShrimp("ebifly",new Vector2(31,31));
                }
                Assert.AreEqual(3,Directory.GetFiles(dir,Path.GetFileName(path)+".*.archive.bak").Length);
                Assert.AreEqual(5,Directory.GetFiles(dir,"*.archive").Length);
                Assert.True(File.Exists(unrelated));
                Assert.True(VillageSlots.CanRestore(2,dir));
                var candidate=new SimulationEngine(_config,1001,true);
                Assert.True(VillageSlots.RestoreLatest(1,candidate,dir));
                Assert.AreEqual(7,VillageSlots.Inspect(1,dir).population);
                Assert.True(SaveManager.SaveAtomic(sim,path));
                Assert.True(VillageSlots.RestoreLatest(1,candidate,dir));
                Assert.AreEqual(7,VillageSlots.Inspect(1,dir).population);
                Assert.True(VillageSlots.RestoreLatest(1,candidate,dir));
                Assert.AreEqual(8,VillageSlots.Inspect(1,dir).population);
            }
            finally { foreach(var file in Directory.GetFiles(dir)) File.Delete(file); Directory.Delete(dir); }
        }

        [Test]
        public void Slots_InvalidArchiveNeverReplacesCurrentSave()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ebi-invalid-"+System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path=SaveManager.SlotPath(1,dir);
                var sim=new SimulationEngine(_config,1001,true);
                Assert.True(SaveManager.SaveAtomic(sim,path));
                var original=File.ReadAllText(path);
                File.WriteAllText(path+"."+System.Guid.NewGuid().ToString("N")+".archive","{}");
                Assert.False(VillageSlots.CanRestore(1,dir));
                Assert.False(VillageSlots.RestoreLatest(1,sim,dir));
                Assert.AreEqual(original, File.ReadAllText(path));
            }
            finally { foreach(var file in Directory.GetFiles(dir)) File.Delete(file); Directory.Delete(dir); }
        }

        [Test]
        public void Slots_ArchiveOrderAndPreviewFollowValidatedGenerations()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ebi-order-"+System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path=SaveManager.SlotPath(1,dir);
                var sim=new SimulationEngine(_config,1001,true);
                Assert.True(SaveManager.SaveAtomic(sim,path));
                string legacy=path+"."+System.Guid.NewGuid().ToString("N")+".archive";
                File.Move(path,legacy);
                File.SetLastWriteTimeUtc(legacy,System.DateTime.UtcNow.AddDays(-1));
                sim.CreateShrimp("ebifly",new Vector2(31,31));
                Assert.True(SaveManager.SaveAtomic(sim,path));
                Assert.True(SaveManager.SaveAtomic(sim,path));
                File.SetLastWriteTimeUtc(path,System.DateTime.UtcNow.AddYears(-3));
                Assert.True(VillageSlots.Archive(1,null,dir));
                string recent=Directory.GetFiles(dir,"*-*.archive")[0];
                File.SetLastWriteTimeUtc(recent,System.DateTime.UtcNow.AddYears(-2));
                var preview=VillageSlots.InspectArchive(1,dir);
                Assert.AreEqual(4,preview.population);
                Assert.AreEqual(1,preview.DisplayDays);
                Assert.IsNotEmpty(preview.savedAtIso);
                File.WriteAllText(recent,"{}");
                Assert.True(VillageSlots.InspectArchive(1,dir).backup);
                File.WriteAllText(recent+".bak","{}");
                Assert.AreEqual(2,VillageSlots.InspectArchive(1,dir).generation);
                Assert.AreEqual(3,VillageSlots.InspectArchive(1,dir).population);
                Assert.True(VillageSlots.CanRestore(1,dir));
                var candidate=new SimulationEngine(_config,1001,true);
                Assert.False(VillageSlots.RestoreLatest(1,candidate,dir,preview));
                Assert.False(File.Exists(path));
                Assert.True(VillageSlots.RestoreLatest(1,candidate,dir));
                Assert.AreEqual(3,VillageSlots.Inspect(1,dir).population);
            }
            finally { foreach(var file in Directory.GetFiles(dir)) File.Delete(file); Directory.Delete(dir); }
        }

        [Test]
        public void VillageDays_UsesElapsedDaysForHudAndSaveSummary()
        {
            var header=new VillageSlots.Header { day=14401, villageSeconds=2592000 };
            Assert.AreEqual(30,header.ElapsedDays);
            Assert.AreEqual(31,header.DisplayDays);
            Assert.AreEqual(0,SimulationEngine.ElapsedDays(86399));
            header.villageSeconds=0;
            header.totalSimSeconds=86400;
            Assert.AreEqual(1,header.ElapsedDays);
        }

        [Test]
        public void VillageDays_ConvertLegacyHistoryOnceAndKeepTheCycleClock()
        {
            var sim=new SimulationEngine(_config,1001,true);
            Assert.AreEqual(1,sim.DisplayDays);
            var data=sim.CaptureSaveData();
            data.day=481;
            data.villageSeconds=86400;
            data.hasVillageDates=false;
            data.shrimp[0].memories.Add("21日目: first");
            data.shrimp[0].milestoneEntries.Add(new SavedMilestoneEntry { key="trip",text="481日目: visit" });
            data.expeditionHistory.Add("481日目 return");
            data.villageNews="Latest\n481日目 return";
            data.eventLog.Add("[21日] early");
            sim.RestoreFromSaveData(data);
            Assert.AreEqual(481,sim.Day);
            Assert.AreEqual(2,sim.DisplayDays);
            CollectionAssert.Contains(sim.Shrimp[0].Memories,"1日目: first");
            CollectionAssert.Contains(sim.Shrimp[0].MilestoneMemories,"2日目: visit");
            CollectionAssert.Contains(sim.EventLog,"[1日目] early");
            StringAssert.Contains("2日目 return",sim.Newspaper());
            sim.AddEventLog("today");
            sim.RestoreFromSaveData(sim.CaptureSaveData());
            CollectionAssert.Contains(sim.EventLog,"[2日目] today");
            CollectionAssert.Contains(sim.Expeditions.History,"2日目 return");
            sim.InitializeNewWorld(1001);
            StringAssert.StartsWith("[1日目]",sim.EventLog[0]);
        }

        [Test]
        public void Routing_SamplesOncePerSecondAndSurvivesReload()
        {
            var sim=new SimulationEngine(_config,1001,true);
            var net=sim.Map.Waterways;
            net.SetWaterway(23,23,WaterwayLayer.Surface,true);
            net.BeginOccupancyFrame(.1f);
            for(int i=0;i<4;i++) net.RecordAgentPresence(23,23,WaterwayLayer.Surface,.1f);
            ulong key=net.CongestionKey;
            Assert.AreNotEqual(0UL,key);
            net.BeginOccupancyFrame(.4f);
            Assert.Zero(net.GetOccupancy(23,23,WaterwayLayer.Surface));
            Assert.AreEqual(key,net.CongestionKey);
            var copy=new SimulationEngine(_config,1001,true);
            copy.RestoreFromSaveData(sim.CaptureSaveData());
            foreach (var n in new[]{net,copy.Map.Waterways})
            {
                n.BeginOccupancyFrame(.5f);
                Assert.AreEqual(key,n.CongestionKey);
                n.BeginOccupancyFrame(.1f);
                Assert.Zero(n.CongestionKey);
            }
        }

        [Test]
        public void CrowdSpacing_IsBoundedAndKeepsFirstResidentInPlace()
        {
            Assert.AreEqual(Vector2.zero,IsoMapRenderer.CrowdOffset(0));
            var positions = new HashSet<Vector2>();
            for(int i=0;i<100;i++)
            {
                var offset=IsoMapRenderer.CrowdOffset(i);
                Assert.True(positions.Add(offset));
                Assert.Less(offset.magnitude,.54f);
            }
        }

        [Test]
        public void Automation_ReportsPolicyAndSupplyStatusByKey()
        {
            var sim=new SimulationEngine(_config,1001);
            foreach (var id in new[]{"commander_ebi","traffic_ebi","mama_ebi"})
                sim.CreateShrimp(id,new Vector2(31,31));
            sim.Policy.AllowAutoBuild=sim.Policy.AllowAutoProduce=sim.Policy.AllowAutoWaterway=false;
            sim.Automation.Tick(sim,60f);
            Assert.AreEqual("auto.buildOff",sim.Automation.CommanderStatus.Key);
            Assert.AreEqual("auto.canalOff",sim.Automation.TrafficStatus.Key);
            Assert.AreEqual("auto.hatchOff",sim.Automation.MamaStatus.Key);
            foreach(var language in new[]{"ja","en"})
                foreach(var row in VillageStrings.Load(language))
                    if (row.key.StartsWith("auto.")) Assert.IsNotEmpty(string.Format(row.text,1,2,"Wood"));
        }

        [Test]
        public void Slots_SummaryArchiveAndRestartPreserveOtherWorlds()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ebi-slots-"+System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var sim=new SimulationEngine(_config,1001);
                string path=SaveManager.SlotPath(2,dir);
                Assert.IsTrue(SaveManager.SaveAtomic(sim,path));
                Assert.IsTrue(SaveManager.SaveAtomic(sim,SaveManager.SlotPath(3,dir)));
                Assert.AreEqual(sim.Day,VillageSlots.Inspect(2,dir).day);
                File.Move(path,path+".bak");
                Assert.IsTrue(VillageSlots.Inspect(2,dir).backup);
                Assert.True(VillageSlots.Archive(2,null,dir));
                Assert.False(SaveManager.SlotExists(2,dir));
                Assert.True(SaveManager.SlotExists(3,dir));
                Assert.True(SaveManager.SaveAtomic(sim,path));
                sim.CreateShrimp("ebifly",new Vector2(31,31));
                Assert.True(VillageSlots.Archive(2,sim,dir));
                Assert.AreEqual(sim.Shrimp.Count,VillageSlots.Inspect(2,dir).population);
                Assert.AreEqual(3,VillageSlots.Inspect(3,dir).population);
                Assert.AreEqual(2,Directory.GetFiles(dir,"*.archive*").Length);
            }
            finally { foreach(var file in Directory.GetFiles(dir)) File.Delete(file); Directory.Delete(dir); }
        }

        [Test]
        public void SaveLoad_KeepsSharedWorkerAndHaulerSlots()
        {
            var sim=new SimulationEngine(_config,1001);
            for(int x=19;x<=22;x++)
                for(int y=19;y<=22;y++) sim.Map.SetTerrain(x,y,TerrainType.Grass,0);
            var mill=sim.PlaceBuildingImmediate("mill",20,20,BuildingState.Active);
            Assert.NotNull(mill);
            var worker=sim.Shrimp[0];
            var hauler=sim.Shrimp[1];
            worker.ActivityState=ShrimpActivityState.Processing;
            worker.TargetBuildingId=mill.InstanceId;
            hauler.ActivityState=ShrimpActivityState.MovingToPickup;
            hauler.TargetBuildingId=mill.InstanceId;
            hauler.PendingResourceId="koromo_flour";
            hauler.Path.Add(new Vector2Int(19,20));
            Assert.True(sim.Reservations.TryReserveBuildingSlot(mill.InstanceId,hauler.Id,1));
            Assert.True(sim.Reservations.TryReserveBuildingSlot(mill.InstanceId,worker.Id,2));
            var loaded=new SimulationEngine(_config,999);
            loaded.RestoreFromSaveData(JsonUtility.FromJson<SaveDataV1>(JsonUtility.ToJson(sim.CaptureSaveData())));
            Assert.True(loaded.Reservations.OwnsSlot(mill.InstanceId,worker.Id));
            Assert.True(loaded.Reservations.OwnsSlot(mill.InstanceId,hauler.Id));
        }

        [Test]
        public void RouteCache_WrapsAndEvictsWithoutChangingPaths()
        {
            var map = new WorldMap(64,64,1001);
            for (int y=0;y<64;y++)
            for (int x=0;x<64;x++)
                map.GetTileRef(x,y).Terrain = TerrainType.Grass;
            var finder = new Pathfinder(map);
            var fresh = new List<Vector2Int>();
            var cached = new List<Vector2Int>();
            for (int i=0;i<1100;i++)
            {
                var start = new Vector2Int(0,i%64);
                var goal = new Vector2Int(63,i/64);
                Assert.True(finder.FindPath(start,goal,fresh,ignoreBudget:true));
                Assert.True(finder.FindPath(start,goal,cached));
                CollectionAssert.AreEqual(fresh,cached);
            }
            Assert.AreEqual(1100,finder.CacheHitsThisTick);
            Assert.True(finder.FindPath(Vector2Int.zero,new Vector2Int(63,0),cached,ignoreBudget:true));
            Assert.AreEqual(1101,finder.SearchesThisTick);
        }

        [Test]
        public void RouteCache_ChangesOnlyWhenCanalOverflows()
        {
            var net=new WaterwayNetwork(5,5);
            net.SetWaterway(2,2,WaterwayLayer.Surface,true);
            for (int i=0;i<2;i++) net.RecordAgentPresence(2,2,WaterwayLayer.Surface,.1f);
            Assert.Zero(net.CongestionKey);
            net.RecordAgentPresence(2,2,WaterwayLayer.Surface,.1f);
            Assert.AreNotEqual(0UL,net.CongestionKey);
            net.BeginOccupancyFrame(.1f);
            Assert.Zero(net.CongestionKey);
        }

        [Test]
        public void CanalPlanner_RejectsSquaresInEveryOrientation()
        {
            for(int x=-1;x<=1;x+=2)
                for(int y=-1;y<=1;y+=2)
                {
                    var net=new WaterwayNetwork(5,5);
                    net.SetWaterway(2+x,2,WaterwayLayer.Surface,true);
                    net.SetWaterway(2,2+y,WaterwayLayer.Surface,true);
                    Assert.False(AutomationSystem.WouldFillSquare(net,2,2));
                    net.SetWaterway(2+x,2+y,WaterwayLayer.Surface,true);
                    Assert.True(AutomationSystem.WouldFillSquare(net,2,2));
                }
        }

        [Test]
        public void SaveSlots_KeepLegacyPathAndProtectBackup()
        {
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),System.Guid.NewGuid().ToString())).FullName;
            var bak=SaveManager.BackupPathFor(SaveManager.SlotPath(2,dir));
            try
            {
                Assert.AreEqual("ebi_hakoniwa_save_v1.json",Path.GetFileName(SaveManager.SlotPath(1,dir)));
                File.WriteAllText(bak,"{}");
                Assert.IsTrue(SaveManager.SlotExists(2,dir));
                Assert.IsFalse(SaveManager.SlotExists(1,dir));
                Assert.IsFalse(SaveManager.SlotExists(3,dir));
                Assert.Throws<System.ArgumentOutOfRangeException>(()=>SaveManager.SlotPath(4,dir));
            }
            finally { File.Delete(bak); Directory.Delete(dir); }
        }

        [Test]
        public void LanguageTables_KeysMatchAndLabelsAreNonempty()
        {
            HashSet<string> Keys(string lang)
            {
                var set=new HashSet<string>();
                foreach(var row in VillageStrings.Load(lang))
                {
                    Assert.IsTrue(set.Add(row.key),row.key);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(row.text),row.key);
                }
                return set;
            }
            var ja=Keys("ja");
            Assert.Contains("prefs",new List<string>(ja));
            CollectionAssert.AreEquivalent(ja,Keys("en"));
            foreach(var node in _config.UpgradeOrder)
            {
                Assert.True(ja.Contains("skill."+node.id));
                Assert.True(ja.Contains("effect."+node.id));
            }
        }

        [Test]
        public void Cargo_HasIconsForAllSuppliesAndRecycling()
        {
            var catalog=new SpriteCatalog();
            catalog.Load();
            foreach(var row in _config.ResourceOrder) Assert.IsNotNull(catalog.GetEntry("res_"+row.id),row.id);
            foreach(var id in new[]{"organic_waste","compost","wild_herb","sea_salt"})
            {
                var entry=catalog.GetEntry("res_"+id);
                Assert.IsNotNull(entry,id);
                Assert.IsNotNull(Resources.Load<Texture2D>(entry.resource_path),id);
                Assert.AreEqual(16,entry.frame_width);
            }
        }

        [Test]
        public void Audio_ScoreIsAudibleWithoutClipping()
        {
            float peak=0;
            CollectionAssert.AreNotEqual(VillageAudio.Score(),VillageAudio.Score(true));
            foreach(float v in VillageAudio.Score()) peak=Mathf.Max(peak,Mathf.Abs(v));
            Assert.That(peak,Is.InRange(.01f,.99f));
        }

        [Test]
        public void SaveLoad_TickAfterPathAssignmentKeepsMotionAndTrainSpeed()
        {
            var a = new SimulationEngine(_config,1001);
            var id = a.Buildings.Find(b=>b.DefId=="factory").InstanceId;
            foreach (string kind in new[]{"commander_ebi","mama_ebi"})
                Assert.IsTrue(a.Factory.TryEnqueueShrimp(a,id,kind,out _));
            for (int i=0;i<6600;i++) a.Tick(.1f);
            var b = new SimulationEngine(_config,999);
            b.RestoreFromSaveData(JsonUtility.FromJson<SaveDataV1>(JsonUtility.ToJson(a.CaptureSaveData())));
            for(int tick=0;tick<20;tick++)
            {
                Assert.AreEqual(a.Shrimp.Count,b.Shrimp.Count);
                for (int i=0;i<a.Shrimp.Count;i++)
                {
                    var x=a.Shrimp[i]; var y=b.Shrimp[i];
                    Assert.AreEqual(x.LastPresenceTile,y.LastPresenceTile);
                    Assert.AreEqual(x.Motion,y.Motion);
                    Assert.AreEqual(x.PathIndex,y.PathIndex);
                    Assert.AreEqual(x.IsInShrimpTrain,y.IsInShrimpTrain);
                    Assert.AreEqual(x.GridPos,y.GridPos);
                }
                a.Tick(.1f); b.Tick(.1f);
            }
        }

        private GameConfigDatabase _config;

        [TestCase(82)]
        [TestCase(120)]
        public void PortraitCameraControls_ClearGuideAndToast(float height)
        {
            float top = Presentation.HakoniwaUIManager.PortraitControlsTop(height);
            Assert.That(top,Is.GreaterThanOrEqualTo(119 + height + 8));
            Assert.That(top + 40, Is.LessThan(320));
        }

        [Test]
        public void Economy_StageOwnsProductionCarryAndCostsWithoutMutatingSharedData()
        {
            var stage = _config.StageOrder[0];
            Assert.AreEqual((2,2,125,125),(stage.outputMultiplier,stage.carryMultiplier,stage.constructionCostPercent,stage.recipeCostPercent));
            var profile = JsonUtility.FromJson<StageDef>(JsonUtility.ToJson(stage));
            profile.id = "alternate";
            profile.outputMultiplier = 3;
            profile.carryMultiplier = 4;
            profile.constructionCostPercent = 150;
            profile.recipeCostPercent = 200;
            _config.Stages.Add(profile.id,profile);
            _config.StageOrder.Add(profile);
            var sim = new SimulationEngine(_config,1001,true);
            var sp = _config.SpeciesOrder[0];
            int carry = sp.carryCapacity;
            Assert.AreEqual(carry * 2, sim.Config.Species[sp.id].carryCapacity);
            for (int i=0; i<2; i++)
            {
                sim.InitializeNewWorld(1001,profile.id);
                Assert.AreEqual(carry * 4,sim.Config.Species[sp.id].carryCapacity);
                Assert.AreEqual(3*_config.Buildings["lumbermill"].outputAmount,sim.Config.Buildings["lumbermill"].outputAmount);
                var original = _config.Buildings["farm"].buildCost.Find(c=>c.resourceId=="lumber");
                Assert.AreEqual(original.amount*150/100,sim.Config.Buildings["farm"].buildCost.Find(c=>c.resourceId=="lumber").amount);
                var recipe = _config.RecipeOrder[0];
                Assert.AreEqual(recipe.ingredients[0].amount*2,sim.Config.Recipes[recipe.speciesId].ingredients[0].amount);
            }
            Assert.AreEqual(carry,sp.carryCapacity);
            Assert.AreSame(_config,new SimulationEngine(_config,1001,false).Config);
        }

        [Test]
        public void Motion_InterpolatesSixFramesButSnapsOnTeleport()
        {
            Vector2 start = new Vector2(22,15);
            for (int i=0; i<=6; i++)
            {
                var p = Presentation.IsoMapRenderer.BlendPosition(start,start + Vector2.right * .3f,i / 6f);
                Assert.AreEqual(start.x + .05f*i,p.x,.00001f);
            }
            Assert.AreEqual(Vector2.zero,Presentation.IsoMapRenderer.BlendPosition(start,Vector2.zero,.2f));
        }

        [Test]
        public void Cargo_MirrorsTheFourDirectionalSprites()
        {
            foreach (IsoDirection d in System.Enum.GetValues(typeof(IsoDirection)))
            {
                var offset = Presentation.IsoMapRenderer.MouthOffset(d);
                bool left = d == IsoDirection.SW || d == IsoDirection.S || d == IsoDirection.NW || d == IsoDirection.W;
                Assert.AreEqual(left,offset.x < 0);
                Assert.That(offset.y,Is.InRange(.15f,.36f));
            }
        }

        [Test]
        public void Care_PreviewMatchesCappedRecoveryAndRevival()
        {
            var sim = new SimulationEngine(_config,1001);
            var s = sim.Shrimp[0];
            s.Stamina = 0;
            s.Dissatisfaction = 100;
            s.Fatigue = 13;
            s.Hunger = 20;
            s.IsImmobilized = true;
            Assert.AreEqual((40f,30f,-13f,-15f),SimulationEngine.CareChanges(s));
            sim.CareForShrimp(s.Id);
            Assert.IsFalse(s.IsImmobilized);
            Assert.AreEqual(new Vector4(40,30,0,5), new Vector4(s.Stamina,s.Satisfaction,s.Fatigue,s.Hunger));
            for(int i=0;i<3;i++) sim.CareForShrimp(s.Id);
            Assert.AreEqual((0f,0f,0f,0f),SimulationEngine.CareChanges(s));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void Projection_ContinuousTurnMatchesCompassAndTilePicking(int sign)
        {
            var view=new Presentation.VillageProjection(64,64);
            Vector2 focus=new Vector2(8.75f,43.5f);
            for(int i=0;i<4;i++)
            {
                Vector2 north=view.Bearing(Vector2.down);
                for(int j=1;j<=12;j++)
                {
                    view.SetTurnOffset(sign*j*7.5f);
                    Assert.Less(Vector2.Distance(focus,view.WorldToGrid(view.GridToWorld(focus))),.0001f);
                    var next=view.Bearing(Vector2.down);
                    Assert.AreEqual(-sign,Mathf.Sign(north.x*next.y-north.y*next.x));
                    north=next;
                }
                var end=view.GridToWorld(focus);
                view.Rotate(sign);
                Assert.Less(Vector2.Distance(end,view.GridToWorld(focus)),.0001f);
                Assert.Less(Vector2.Distance(north,view.Bearing(Vector2.down)),.0001f);
            }
            Assert.AreEqual(new Vector2(.5f,.25f),view.Bearing(Vector2.down));
        }

        [Test]
        public void Introduction_GatesThenRestoresBuildingAndProduction()
        {
            var sim=new SimulationEngine(_config,1001,true);
            sim.BeginIntroduction();
            Assert.IsFalse(sim.TryPlacePlannedBuilding("farm",24,24,out _,out _));
            Assert.IsFalse(sim.Factory.TryEnqueueShrimpAutoFactory(sim,"commander_ebi",out _));
            Assert.IsTrue(sim.InspectStock());
            Assert.IsFalse(sim.InspectStock());
            Assert.IsTrue(sim.TryPlacePlannedBuilding("farm",24,24,out _,out var reason),reason);
            var saved=JsonUtility.FromJson<SaveDataV1>(JsonUtility.ToJson(sim.CaptureSaveData()));
            sim.RestoreFromSaveData(saved);
            Assert.AreEqual(VillageMission.FinishFarm,sim.Mission);
            Assert.IsFalse(sim.Factory.TryEnqueueShrimpAutoFactory(sim,"commander_ebi",out _));
            for (int i=0;i<1800 && !sim.CanProduce;i++) sim.Tick(.1f);
            Assert.AreEqual(VillageMission.ProduceShrimp,sim.Mission);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim,"commander_ebi",out reason),reason);
            for (int i=0;i<120;i++) sim.Tick(.1f);
            Assert.AreEqual(VillageMission.Complete,sim.Mission);
            sim.RestoreFromSaveData(sim.CaptureSaveData());
            Assert.AreEqual(VillageMission.Complete,sim.Mission);
        }

        [Test]
        public void LegacyVillage_RecoversEvenWithoutProcessors()
        {
            var sim=new SimulationEngine(_config,1001,true);
            var mill=sim.Buildings.Find(b=>b.DefId=="lumbermill");
            Assert.IsTrue(sim.TryDemolishBuilding(mill.InstanceId,out _,out _));
            var wh=sim.Buildings.Find(b=>b.DefId=="warehouse");
            wh.LocalStorage.Clear();
            wh.AddStored("raw_wood",130);
            wh.AddStored("raw_water",154);
            wh.AddStored("raw_stone",158);
            wh.AddStored("lumber",2);
            wh.AddStored("purupuru_water",3);
            var legacy=sim.CaptureSaveData();
            sim.BeginIntroduction();
            sim.RestoreFromSaveData(legacy);
            Assert.IsTrue(sim.CanBuild && sim.CanProduce);
            for(int i=0;i<3600;i++) sim.Tick(.1f);
            Assert.AreEqual(36,sim.GetTotalStock("lumber"));
            Assert.AreEqual(113,sim.GetTotalStock("raw_wood"));
            Assert.AreEqual(30,sim.GetTotalStock("purupuru_water"));
            Assert.AreEqual(8,sim.GetTotalStock("life_crystal"));
            Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim,"commander_ebi",out var reason),reason);
        }

        [Test]
        public void HandProcessing_RespectsReservationsAndPausedWorkshop()
        {
            var sim=new SimulationEngine(_config,1001,true);
            var mill=sim.Buildings.Find(b=>b.DefId=="lumbermill");
            sim.SetBuildingEnabled(mill,false);
            var wh=sim.Buildings.Find(b=>b.DefId=="warehouse");
            wh.LocalStorage.Clear();
            wh.AddStored("raw_wood",1);
            sim.Tick(10);
            Assert.AreEqual(0,sim.GetTotalStock("lumber"));
            Assert.IsTrue(sim.TryDemolishBuilding(mill.InstanceId,out _,out _));
            int stock=sim.GetTotalStock("lumber");
            Assert.IsTrue(sim.Reservations.TryReserveStock(wh.InstanceId,"raw_wood",999,1,1));
            sim.Tick(10);
            Assert.AreEqual(stock,sim.GetTotalStock("lumber"));
        }

        [TestCase("explorer_ebi", 240, 12, 2)]
        [TestCase("carrier_ebi", 300, 36, 3)]
        public void RoleUpgrades_AffectVoyageAndReward(string species,int seconds,int water,int salt)
        {
            var sim = new SimulationEngine(_config,1001);
            sim.Upgrades.RestoreUnlocked(new[]{species+"_stride",species+"_rest",species+"_pack"},_config);
            Assert.NotNull(sim.PlaceBuildingImmediate("expedition_port",31,4,BuildingState.Active));
            Assert.IsTrue(sim.TryPlaceWaterway(33,4,WaterwayLayer.Surface,out var reason),reason);
            var agent = sim.CreateShrimp(species,new Vector2(32,31));
            int originalWater = sim.GetTotalStock("purupuru_water");
            int originalSalt = sim.GetTotalStock("sea_salt");
            Assert.IsTrue(sim.Expeditions.TryDispatchExpedition(sim,agent.Id,ExpeditionDirection.North,
                ExpeditionScale.Short,out reason),reason);
            Assert.AreEqual(seconds,sim.Expeditions.ActiveExpeditions[0].DurationSec);
            sim.Expeditions.Tick(sim,seconds-1);
            Assert.AreEqual(0,sim.Expeditions.CompletedExpeditionsCount);
            sim.Expeditions.Tick(sim,1);
            Assert.AreEqual(water,sim.GetTotalStock("purupuru_water")-originalWater);
            Assert.AreEqual(salt,sim.GetTotalStock("sea_salt")-originalSalt);
        }

        [Test]
        public void RoleUpgrades_CommanderBonusAppliesOnlyToBuilding()
        {
            var sim = new SimulationEngine(_config,1001);
            var commander = sim.CreateShrimp("commander_ebi",new Vector2(31,31));
            var site = sim.PlaceBuildingImmediate("house",31,30,BuildingState.UnderConstruction);
            sim.Upgrades.RestoreUnlocked(new[]{"commander_t1_plan","commander_ebi_rest"},_config);
            commander.ActivityState = ShrimpActivityState.Building;
            commander.TargetBuildingId = site.InstanceId;
            commander.RoleActionCooldown = 10;
            sim.Tick(.1f);
            Assert.AreEqual(sim.GetEffectiveWorkSpeed(commander)*.14f,site.BuildProgress,.0001f);
            Assert.AreEqual(0,sim.Upgrades.GetModifiers("ebifly").BuildSpeedBonusPct);
        }

        [Test]
        public void Work_SealedTileCannotBeBuiltOnAndTrappedCarrierRecovers()
        {
            var sim=new SimulationEngine(_config,1001);
            foreach(var delta in new[]{Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down})
                Assert.NotNull(sim.PlaceBuildingImmediate("house",31+delta.x,31+delta.y,BuildingState.Active));
            Assert.IsFalse(sim.Map.CanPlaceBuilding(31,31,1,1));
            var a=sim.Shrimp[0];
            a.GridPos=new Vector2(31,31);
            a.Hunger=85;
            a.CarriedResourceId="lumber";
            a.CarriedAmount=2;
            bool delivered=false;
            sim.Delivered+=p=>delivered |= p.AgentId==a.Id && p.Resource=="lumber" && p.Count==2;
            for(int i=0;i<300 && !delivered;i++) sim.Tick(.1f);
            Assert.Less(a.Hunger,65);
            Assert.IsTrue(delivered);
        }

        [Test]
        public void VillageView_QuarterTurnsKeepTilePickingAndConnectionsAligned()
        {
            var view = new Presentation.VillageProjection(64,64);
            var point = new Vector2(29.25f,34.75f);
            var start = view.GridToWorld(point);
            for (int i=0;i<4;i++)
            {
                Assert.AreEqual(point,view.WorldToGrid(view.GridToWorld(point)));
                Assert.AreEqual(new Vector2Int(29,35),view.WorldToGridTile(view.GridToWorld(point)));
                Assert.AreEqual(1<<i,view.Mask(1));
                view.Rotate(1);
            }
            Assert.AreEqual(start,view.GridToWorld(point));
            view.Rotate(-1);
            Assert.AreEqual(IsoDirection.NW,view.Facing(IsoDirection.NE));
        }

        [Test]
        public void VillageWork_BothShiftsDeliverAndSleepAtHome()
        {
            var sim=new SimulationEngine(_config,1001,useStagePace:true);
            var workers=new HashSet<string>();
            var sleepers=new HashSet<string>();
            sim.Delivered+=p=>{
                var agent=sim.GetShrimp(p.AgentId);
                Assert.AreEqual(agent.CarriedAmount,p.Count);
                Assert.Greater(p.Count,0);
                if(!sim.OffDuty(agent)) workers.Add(sim.ShiftLabel(agent));
            };
            int start=sim.GetTotalStock("lumber");
            for(int i=0;i<3600;i++)
            {
                sim.Tick(.1f);
                foreach(var a in sim.Shrimp)
                {
                    if(!sim.SleepingAtHome(a) || !sim.OffDuty(a)) continue;
                    Assert.IsFalse(a.IsCarrying);
                    sleepers.Add(sim.ShiftLabel(a));
                }
            }
            Assert.AreEqual(2,workers.Count,"deliveries across shifts");
            Assert.AreEqual(2,sleepers.Count,"sleep across shifts");
            Assert.Greater(sim.GetTotalStock("lumber"),start);
            Assert.Greater(sim.Config.Recipes["mama_ebi"].ingredients[0].amount,
                _config.Recipes["mama_ebi"].ingredients[0].amount);
        }

        [Test]
        public void VillageUpgrades_EverySpeciesHasIndependentBranches()
        {
            foreach(var sp in _config.SpeciesOrder)
            {
                var sim=new SimulationEngine(_config,1001,useStagePace:true);
                var wh=sim.Buildings.Find(b=>b.DefId=="warehouse");
                foreach(var r in _config.ResourceOrder) wh.AddStored(r.id,200);
                var root=_config.UpgradeOrder.Find(n=>n.speciesId==sp.id && n.tier==1);
                Assert.NotNull(root,sp.id);
                var branches=_config.UpgradeOrder.FindAll(n=>n.prerequisiteId==root.id);
                Assert.AreEqual(2,branches.Count);
                Assert.IsFalse(sim.Upgrades.CanUnlock(sim,branches[1].id,out _));
                Assert.IsTrue(sim.Upgrades.TryUnlock(sim,root.id,out var reason),reason);
                Assert.IsTrue(sim.Upgrades.TryUnlock(sim,branches[1].id,out reason),reason);
                Assert.IsTrue(sim.Upgrades.CanUnlock(sim,branches[0].id,out reason),reason);
            }
        }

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

        [TestCase(872, 117, false, 0, 960, 540)]
        [TestCase(1280, 180, false, 0, 1280, 540)]
        [TestCase(1440, 900, false, 0, 1440, 900)]
        [TestCase(1920, 1040, true, 0, 540, 180)]
        [TestCase(1920, 1040, true, 1, 960, 220)]
        [TestCase(1920, 1040, true, 2, 1920, 260)]
        [TestCase(800, 600, true, 1, 800, 220)]
        public void WindowSize_RespectsModeAndWorkArea(int w, int h, bool dock, int preset, int expectedW, int expectedH)
        {
            Assert.AreEqual(new Vector2Int(expectedW, expectedH),
                EbiHakoniwa.Presentation.TaskbarOverlayController.WindowSize(w, h, preset, dock));
        }

        [TestCase(-1920, 0, 1920, 1040, 1, -960, 820, 960, 220)]
        [TestCase(1920, -200, 1280, 960, 2, 1920, 500, 1280, 260)]
        [TestCase(48, 40, 1232, 680, 0, 740, 540, 540, 180)]
        public void DockBounds_AnchorToSelectedMonitor(int x, int y, int w, int h, int preset,
            int left, int top, int width, int height)
        {
            var work = new RectInt(x, y, w, h);
            Assert.AreEqual(new RectInt(left, top, width, height),
                EbiHakoniwa.Presentation.TaskbarOverlayController.DockBounds(work, preset));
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
            string logPath = Path.Combine(projectRoot, "Logs", "growth_3_to_10_log.txt");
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
        public void Stage1_ClearCondition_FullPlaythrough_NoCheats()
        {
            // Strict no-cheat playthrough: zero resource injection, zero instant buildings, zero auto-upgrades.
            // Player only uses normal factory orders to produce Commander + Mama, then lets Stage 1 run autonomously.
            var sim = new SimulationEngine(_config, 1001);
            Assert.AreEqual("stage1_koromo_canal", sim.CurrentStage.id);
            Assert.IsFalse(sim.IsStageCleared);

            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsNotNull(factory);

            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "commander_ebi", out string e1), e1);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "mama_ebi", out string e2), e2);

            const float dt = 0.25f;
            for (int step = 0; step < 14400 && !sim.IsStageCleared; step++) // up to 3600s (1 hour)
                sim.Tick(dt);

            Assert.IsTrue(sim.IsStageCleared,
                $"Expected strict no-cheat Stage 1 clear within 3600s! Time={sim.TotalSimSeconds:F1}s, " +
                $"Pop={sim.Shrimp.Count}/{sim.CurrentStage.clearTargetPopulation}, " +
                $"Housing={sim.GetTotalHousingCapacity()}, Buildings={sim.Buildings.Count}, " +
                $"AvgSat={sim.AverageSatisfaction:F1}/{sim.CurrentStage.clearTargetSatisfaction}, " +
                $"Immobilized={sim.ImmobilizedCount}, Hold={sim.ClearHoldProgressSec:F1}/{sim.CurrentStage.clearHoldSeconds}, " +
                $"Flour={sim.GetTotalStock("koromo_flour")}, Water={sim.GetTotalStock("purupuru_water")}, Crystal={sim.GetTotalStock("life_crystal")}, Lumber={sim.GetTotalStock("lumber")}");
            Assert.GreaterOrEqual(sim.Shrimp.Count, sim.CurrentStage.clearTargetPopulation);
            Assert.GreaterOrEqual(sim.AverageSatisfaction, sim.CurrentStage.clearTargetSatisfaction);
            Assert.AreEqual(0, sim.ImmobilizedCount);
        }

        [Test]
        public void IdleSimulation_OneHour_StarterPatterns_NoStallNoHoarding()
        {
            // 1. Pure idle (no specialist queued): wild forage caps comfort ~64%, stays healthy without starving or hitting fake 100%
            var idleSim = new SimulationEngine(_config, 1001);
            for (int s = 0; s < 3600; s++) idleSim.Tick(1.0f);
            Assert.GreaterOrEqual(idleSim.AverageSatisfaction, 55f, $"Pure idle satisfaction collapsed: {idleSim.AverageSatisfaction:F1}%");
            Assert.LessOrEqual(idleSim.AverageSatisfaction, 76f, $"Wild forage diet without amenities should not reach 100% comfort: {idleSim.AverageSatisfaction:F1}%");
            Assert.AreEqual(0, idleSim.ImmobilizedCount, "Pure idle should recover any temporary fatigue cleanly.");

            // 2. Commander only: builds core infrastructure without hoarding 1000+ koromo_flour
            var cmdSim = new SimulationEngine(_config, 1001);
            var fCmd = cmdSim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(cmdSim.Factory.TryEnqueueShrimp(cmdSim, fCmd.InstanceId, "commander_ebi", out string ce), ce);
            for (int s = 0; s < 3600; s++) cmdSim.Tick(1.0f);
            Assert.GreaterOrEqual(cmdSim.Buildings.Count, 8);
            Assert.GreaterOrEqual(cmdSim.AverageSatisfaction, 75f);
            Assert.Less(cmdSim.GetTotalStock("koromo_flour"), 200, "Production cap must prevent extreme 1,000+ flour hoarding.");

            // 3. Commander + Mama & Mama + Commander: both must reach Stage 1 clear without external cheats
            foreach (var pair in new[] { new[] { "commander_ebi", "mama_ebi" }, new[] { "mama_ebi", "commander_ebi" } })
            {
                var sim = new SimulationEngine(_config, 1001);
                var factory = sim.Buildings.Find(b => b.DefId == "factory");
                Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, pair[0], out string errA), errA);
                Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, pair[1], out string errB), errB);
                for (int s = 0; s < 14400 && !sim.IsStageCleared; s++)
                    sim.Tick(0.25f);
                Assert.IsTrue(sim.IsStageCleared,
                    $"Pattern {pair[0]}+{pair[1]} failed to clear! Pop={sim.Shrimp.Count}, Housing={sim.GetTotalHousingCapacity()}, Sat={sim.AverageSatisfaction:F1}, Bldgs={sim.Buildings.Count}, Time={sim.TotalSimSeconds:F1}s");
            }
        }

        [Test]
        public void OfflineProgress_ScalesUpTo24Hours_AndRespectsPause()
        {
            double[] realDurations = { 600.0, 3600.0, 28800.0, 86400.0 };
            foreach (double sec in realDurations)
            {
                var sim = new SimulationEngine(_config, 1001);
                int steps = sim.ApplyOfflineProgress(sec);
                Assert.Greater(steps, 0);
                Assert.AreEqual((float)sec, sim.TotalSimSeconds, 5.0f, $"Offline catch-up {sec}s failed to advance proportionally.");
                Assert.IsNotNull(sim.LastOfflineSummary);
                Assert.AreEqual((float)sec, sim.LastOfflineSummary.SimulatedSeconds, 5.0f);
            }

            // Over 24h caps safely at 86400s
            var capped = new SimulationEngine(_config, 1001);
            capped.ApplyOfflineProgress(172800.0);
            Assert.AreEqual(86400f, capped.TotalSimSeconds, 5.0f);

            // Paused world (SimSpeed == 0) advances 0s during offline catch-up
            var paused = new SimulationEngine(_config, 1001) { SimSpeed = 0f };
            int pausedSteps = paused.ApplyOfflineProgress(3600.0);
            Assert.AreEqual(0, pausedSteps);
            Assert.AreEqual(0f, paused.TotalSimSeconds, 0.001f);
        }

        [Test]
        public void SaveLoad_ZeroWaterways_PauseState_AndActiveWorkState_Preserved()
        {
            var sim = new SimulationEngine(_config, 1001);

            // Remove all starter waterways so active count == 0
            for (int y = 0; y < sim.Map.Height; y++)
                for (int x = 0; x < sim.Map.Width; x++)
                    sim.TryRemoveWaterway(x, y, WaterwayLayer.Surface);
            Assert.AreEqual(0, sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface));

            // Pause simulation (SimSpeed == 0) and give shrimp active work/carrying state
            sim.SimSpeed = 0f;
            var worker = sim.Shrimp[0];
            worker.CarriedResourceId = "lumber";
            worker.CarriedAmount = 2;
            worker.ActivityState = ShrimpActivityState.MovingToDeliver;
            worker.TargetBuildingId = sim.Buildings.Find(b => b.DefId == "warehouse").InstanceId;
            worker.StatusText = "木材運搬中";

            string path = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_v3_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, path));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, path, out var status, out string msg), msg);
                Assert.AreEqual(SaveLoadStatus.Loaded, status);
                Assert.AreEqual(0, loaded.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface), "Removed waterways must stay 0 after reload.");
                Assert.AreEqual(0f, loaded.SimSpeed, 0.001f, "Paused speed (0x) must remain paused after reload.");

                var reloadedWorker = loaded.GetShrimp(worker.Id);
                Assert.IsNotNull(reloadedWorker);
                Assert.AreEqual(ShrimpActivityState.MovingToDeliver, reloadedWorker.ActivityState, "Active moving state should resume instead of resetting to Idle.");
                Assert.AreEqual(2, reloadedWorker.CarriedAmount);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                string bak = SaveManager.BackupPathFor(path);
                if (File.Exists(bak)) File.Delete(bak);
            }
        }

        [Test]
        public void SaveManager_CorruptAndNewerVersion_ReturnsFailureAndQuarantines()
        {
            string basePath = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_corrupt_{System.Guid.NewGuid():N}.json");
            string qCopied = null;
            try
            {
                // 1. Corrupt primary & no backup -> FailedCorrupt
                string badPayload = "{ CORRUPT_SAVE_DATA !!! }";
                File.WriteAllText(basePath, badPayload);
                var sim = new SimulationEngine(_config, 1001);
                Assert.IsFalse(SaveManager.TryLoadWithStatus(sim, basePath, out var corruptStatus, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, corruptStatus);

                qCopied = SaveManager.QuarantineCorruptFile(basePath);
                Assert.IsTrue(File.Exists(qCopied));
                Assert.AreEqual(badPayload, File.ReadAllText(qCopied));

                // 2. Unsupported future version -> FailedUnsupportedVersion
                File.WriteAllText(basePath, "{\"schemaVersion\":99,\"buildings\":[],\"shrimp\":[]}");
                Assert.IsFalse(SaveManager.TryLoadWithStatus(sim, basePath, out var verStatus, out _));
                Assert.AreEqual(SaveLoadStatus.FailedUnsupportedVersion, verStatus);
            }
            finally
            {
                if (File.Exists(basePath)) File.Delete(basePath);
                if (!string.IsNullOrEmpty(qCopied) && File.Exists(qCopied)) File.Delete(qCopied);
            }
        }

        [Test]
        public void StageClear_RequiresContinuousHold_AndDayTimeSynced()
        {
            var sim = new SimulationEngine(_config, 1001);

            // Check exact Day & TimeOfDay synchronization at rollover boundary
            int prevDay = sim.Day;
            for (int i = 0; i < 400; i++)
            {
                sim.Tick(0.5f);
                if (sim.Day > prevDay)
                {
                    Assert.Less(sim.TimeOfDay, 0.05f, $"Day incremented while TimeOfDay={sim.TimeOfDay}");
                    prevDay = sim.Day;
                }
            }
            Assert.GreaterOrEqual(sim.Day, 2);

            // Verify continuous clear hold resets to 0 immediately when condition drops
            while (sim.Shrimp.Count < sim.CurrentStage.clearTargetPopulation)
            {
                var sh = sim.CreateShrimp("ebifly", new Vector2(31f, 31f));
                sh.Dissatisfaction = 0f;
                sh.Happiness = 100f;
            }
            foreach (var sh in sim.Shrimp)
            {
                sh.Dissatisfaction = 0f;
                sh.Happiness = 100f;
                sh.Stamina = 100f;
                sh.IsImmobilized = false;
            }
            sim.Tick(2.0f);
            Assert.Greater(sim.ClearHoldProgressSec, 1.5f);

            // Drop condition (immobilize 1 shrimp) -> hold progress must snap back to 0 immediately
            sim.Shrimp[0].Stamina = 0f;
            sim.Tick(0.2f);
            Assert.IsFalse(sim.IsStageCleared);
            Assert.AreEqual(0f, sim.ClearHoldProgressSec, 0.001f, "Hold progress must reset immediately on drop.");
        }

        [Test]
        public void Factory_UnifiedHousingCap_FoodReserve_AndMultiFactoryParallel()
        {
            var sim = new SimulationEngine(_config, 1001);
            var f1 = sim.Buildings.Find(b => b.DefId == "factory");
            var f2 = sim.PlaceBuildingImmediate("factory", 24, 24, BuildingState.Active);
            Assert.IsNotNull(f1);
            Assert.IsNotNull(f2);

            // Starter house cap=6, initial shrimp=3 -> 3 free slots; 4th manual order blocked by unified housing cap
            sim.AddToAnyWarehouse("koromo_flour", 100);
            sim.AddToAnyWarehouse("purupuru_water", 100);
            sim.AddToAnyWarehouse("life_crystal", 30);

            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, f1.InstanceId, "ebifly", out string e1), e1);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, f2.InstanceId, "ebifly", out string e2), e2);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, f1.InstanceId, "ebifly", out string e3), e3);
            Assert.IsFalse(sim.Factory.TryEnqueueShrimp(sim, f2.InstanceId, "ebifly", out string capErr));
            StringAssert.Contains("住居", capErr);

            // Tick 8.5s -> BOTH factories complete 1 each in parallel (pop 3 -> 5, 1 remaining on f1)
            for (int i = 0; i < 85; i++) sim.Tick(0.1f);
            Assert.AreEqual(5, sim.Shrimp.Count, "Both factories should advance queued orders in parallel.");
            Assert.AreEqual(1, sim.Factory.Queue.Count);

            // Expand housing -> test edible food reserve protection
            sim.PlaceBuildingImmediate("house", 36, 33, BuildingState.Active);
            for (int i = 0; i < 85; i++) sim.Tick(0.1f); // flush remaining order
            while (sim.GetTotalStock("koromo_flour") > 12)
                sim.ConsumeFromColonyStock("koromo_flour", 1);
            while (sim.GetTotalStock("koromo_wheat") > 0)
                sim.ConsumeFromColonyStock("koromo_wheat", 1);
            Assert.IsFalse(sim.Factory.TryEnqueueShrimp(sim, f1.InstanceId, "ebifly", out string foodErr));
            StringAssert.Contains("食料", foodErr);
        }

        [Test]
        public void TrafficShrimp_BuildsWaterwaysOnlyOnDemand()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.AddToAnyWarehouse("lumber", 50);

            // Isolate only Traffic Shrimp standing on an existing waterway (zero off-road heat, zero isolated buildings)
            sim.Shrimp.Clear();
            var trf = sim.CreateShrimp("traffic_ebi", new Vector2(32f, 30f));
            trf.IdleWaitTimer = 999f;
            int initialWaterways = sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface);

            // 1. With no walking heat, no congestion, and all starter buildings connected, Traffic must NOT blindly extend neighbors
            for (int i = 0; i < 12; i++) sim.Tick(0.5f);
            Assert.AreEqual(initialWaterways, sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface),
                "Traffic shrimp must not blindly build waterways when no congestion, off-road heat, or isolated building exists.");

            // 2. Inject real off-road walking heat at a walkable grass tile (26, 26) -> Traffic detects demand and builds there
            sim.Map.SetTerrain(26, 26, TerrainType.Grass, 0);
            sim.Map.Waterways.RecordAgentPresence(26, 26, WaterwayLayer.Surface, 1.0f);
            for (int i = 0; i < 12; i++) sim.Tick(0.5f);
            Assert.IsTrue(sim.Map.Waterways.HasWaterway(26, 26, WaterwayLayer.Surface),
                "Traffic shrimp should lay a waterway on hot off-road corridor when demand exists.");
        }

        [Test]
        public void SaveManager_UnsupportedPrimaryWithValidBackup_DoesNotFallbackOrOverwrite()
        {
            string basePath = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_v99bak_{System.Guid.NewGuid():N}.json");
            string bakPath = SaveManager.BackupPathFor(basePath);
            string qCopied = null;
            try
            {
                // 1. Write valid v3 save into .bak
                var validSim = new SimulationEngine(_config, 1001);
                Assert.IsTrue(SaveManager.SaveAtomic(validSim, basePath));
                File.Move(basePath, bakPath);

                // 2. Write future unsupported v99 save into primary
                string futurePayload = "{\"schemaVersion\":99,\"buildings\":[],\"shrimp\":[]}";
                File.WriteAllText(basePath, futurePayload);

                // 3. Must return FailedUnsupportedVersion and NEVER silently load v3 .bak
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsFalse(SaveManager.TryLoadWithStatus(loaded, basePath, out var status, out _));
                Assert.AreEqual(SaveLoadStatus.FailedUnsupportedVersion, status);

                // 4. Quarantine preserves future payload intact
                qCopied = SaveManager.QuarantineCorruptFile(basePath);
                Assert.IsTrue(File.Exists(qCopied));
                Assert.AreEqual(futurePayload, File.ReadAllText(qCopied));
            }
            finally
            {
                if (File.Exists(basePath)) File.Delete(basePath);
                if (File.Exists(bakPath)) File.Delete(bakPath);
                if (!string.IsNullOrEmpty(qCopied) && File.Exists(qCopied)) File.Delete(qCopied);
            }
        }

        [Test]
        public void Satisfaction_ReflectsFoodAndAmenities_WildForageCapsAround65()
        {
            // 1. Pure wild_forage diet + no dining/rest/recreation caps comfort ~64% (< 80% clear requirement)
            var bareSim = new SimulationEngine(_config, 1001);
            bareSim.ConsumeFromColonyStock("koromo_flour", bareSim.GetTotalStock("koromo_flour"));
            bareSim.ConsumeFromColonyStock("koromo_wheat", bareSim.GetTotalStock("koromo_wheat"));
            bareSim.ConsumeFromColonyStock("purupuru_water", bareSim.GetTotalStock("purupuru_water"));
            for (int i = 0; i < 600; i++) bareSim.Tick(1.0f); // 10m of foraging
            Assert.GreaterOrEqual(bareSim.AverageSatisfaction, 55f);
            Assert.LessOrEqual(bareSim.AverageSatisfaction, 72f,
                $"Wild forage colony stayed unrealistically high at {bareSim.AverageSatisfaction:F1}%");

            // 2. Well-fed flour + dining/rest/recreation village climbs >= 85%
            var lushSim = new SimulationEngine(_config, 1001);
            lushSim.PlaceBuildingImmediate("dining", 35, 30, BuildingState.Active);
            lushSim.PlaceBuildingImmediate("rest", 36, 32, BuildingState.Active);
            lushSim.PlaceBuildingImmediate("recreation", 36, 35, BuildingState.Active);
            for (int i = 0; i < 600; i++) lushSim.Tick(1.0f);
            Assert.GreaterOrEqual(lushSim.AverageSatisfaction, 85f,
                $"Flour + amenities colony satisfaction too low: {lushSim.AverageSatisfaction:F1}%");
        }

        [Test]
        public void SpecialistOrder_TrafficPlusMama_AutoRecoversAndClears()
        {
            var sim = new SimulationEngine(_config, 1001);
            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsNotNull(factory);

            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "traffic_ebi", out string e1), e1);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "mama_ebi", out string e2), e2);

            // 1. Without Commander or manual supply buildings, colony stays healthy at 5 shrimp and exposes beginner guidance
            for (int step = 0; step < 1200; step++)
                sim.Tick(0.25f);
            Assert.AreEqual(5, sim.Shrimp.Count);
            Assert.AreEqual(0, sim.ImmobilizedCount);
            Assert.IsFalse(string.IsNullOrEmpty(sim.GetColonyGuidanceHint()), "Expected helpful beginner guidance when stalled without Commander/farm.");

            // 2. Manual beginner intervention: plan supply chain buildings (lumbermill/farm/mill/waterworks/refinery + house) with ZERO cheats
            void PlanNearCenter(string defId)
            {
                if (!_config.Buildings.TryGetValue(defId, out var def)) return;
                for (int r = 3; r <= 16; r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (sim.TryPlacePlannedBuilding(defId, 32 + dx, 32 + dy, out _, out _))
                                return;
            }
            PlanNearCenter("lumbermill");
            PlanNearCenter("farm");
            PlanNearCenter("mill");
            PlanNearCenter("waterworks");
            PlanNearCenter("refinery");

            // Once manual farms/refinery supply flour/water/crystals, Mama spawns Commander into the 6th starter bed and Stage 1 clears!
            for (int step = 0; step < 14400 && !sim.IsStageCleared; step++)
                sim.Tick(0.25f);

            Assert.IsTrue(sim.IsStageCleared,
                $"Traffic + Mama failed to recover after manual supply-chain buildings! Pop={sim.Shrimp.Count}/{sim.GetTotalHousingCapacity()}, Bldgs={sim.Buildings.Count}, Sat={sim.AverageSatisfaction:F1}%");
        }

        [Test]
        public void OfflineProgress_1hVs24h_ContinuesGrowingAndMatchesNormal()
        {
            var active = new SimulationEngine(_config, 1001);
            var factory = active.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(active.Factory.TryEnqueueShrimp(active, factory.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(active.Factory.TryEnqueueShrimp(active, factory.InstanceId, "mama_ebi", out _));
            for (int i = 0; i < 36000; i++) active.Tick(0.1f);
            Debug.Log($"[ACTIVE_1H] pop={active.Shrimp.Count} sat={active.AverageSatisfaction:F1} water={active.WaterFlow.AverageWaterQuality:F1}");
            Assert.Greater(active.Shrimp.Count, 46, active.Automation.LastMamaNote);
            Assert.GreaterOrEqual(active.WaterFlow.AverageWaterQuality, 55f);

            var sim1h = new SimulationEngine(_config, 1001);
            var f1 = sim1h.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(sim1h.Factory.TryEnqueueShrimp(sim1h, f1.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(sim1h.Factory.TryEnqueueShrimp(sim1h, f1.InstanceId, "mama_ebi", out _));

            var sim24h = new SimulationEngine(_config, 1001);
            var f24 = sim24h.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(sim24h.Factory.TryEnqueueShrimp(sim24h, f24.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(sim24h.Factory.TryEnqueueShrimp(sim24h, f24.InstanceId, "mama_ebi", out _));

            var sw1 = Stopwatch.StartNew();
            int steps1h = sim1h.ApplyOfflineProgress(3600.0);
            sw1.Stop();
            var sw = Stopwatch.StartNew();
            int steps24h = sim24h.ApplyOfflineProgress(86400.0);
            sw.Stop();
            int f1h = sim1h.GetTotalStock("koromo_flour");
            int w1h = sim1h.GetTotalStock("purupuru_water");
            int c1h = sim1h.GetTotalStock("life_crystal");
            Debug.Log($"[OFFLINE_PROF] steps1h={steps1h} t1h={sw1.Elapsed.TotalSeconds:F2}s pop1h={sim1h.Shrimp.Count} bldg1h={sim1h.Buildings.Count} flour1h={f1h} water1h={w1h} crystal1h={c1h} | steps24h={steps24h} t24h={sw.Elapsed.TotalSeconds:F2}s pop24h={sim24h.Shrimp.Count} bldg24h={sim24h.Buildings.Count} day24h={sim24h.Day}");

            Assert.IsTrue(sim1h.IsStageCleared,
                $"1h offline should clear cleanly! Pop={sim1h.Shrimp.Count}, Sat={sim1h.AverageSatisfaction:F1}%, Bldgs={sim1h.Buildings.Count}");
            Assert.Greater(sim1h.Shrimp.Count, 46, sim1h.Automation.LastMamaNote);
            Assert.LessOrEqual(Mathf.Abs(sim1h.Shrimp.Count - active.Shrimp.Count), 5);
            Assert.GreaterOrEqual(f1h + w1h, 40, $"1h offline should maintain active food+water stock like normal play (flour={f1h}, water={w1h}).");
            Assert.Greater(sim24h.Day, sim1h.Day + 300, "24h offline must advance many days past 1h offline.");
            Assert.GreaterOrEqual(sim24h.Shrimp.Count, sim1h.Shrimp.Count, "24h offline should sustain full 1h growth up to soft cap.");
            Assert.GreaterOrEqual(sim24h.Buildings.Count, sim1h.Buildings.Count);
            Assert.Greater(sim24h.GetTotalStock("koromo_flour") + sim24h.GetTotalStock("purupuru_water"), 0,
                "24h offline should maintain active food & water stock rather than collapsing to zero.");
            Assert.Less(sw.Elapsed.TotalSeconds, 10.0, $"24h offline took too long: {sw.Elapsed.TotalSeconds:F2}s");
        }

        [Test]
        public void Factory_AutoFactoryRouting_DistributesAcrossParallelFactories()
        {
            var sim = new SimulationEngine(_config, 1001);
            var f1 = sim.Buildings.Find(b => b.DefId == "factory");
            var f2 = sim.PlaceBuildingImmediate("factory", 24, 24, BuildingState.Active);
            Assert.IsNotNull(f1);
            Assert.IsNotNull(f2);

            sim.AddToAnyWarehouse("koromo_flour", 80);
            sim.AddToAnyWarehouse("purupuru_water", 80);
            sim.AddToAnyWarehouse("life_crystal", 20);

            Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim, "ebifly", out string e1), e1);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim, "ebifly", out string e2), e2);
            Assert.AreEqual(2, sim.Factory.Queue.Count);
            Assert.AreNotEqual(sim.Factory.Queue[0].FactoryBuildingId, sim.Factory.Queue[1].FactoryBuildingId,
                "Auto factory routing must distribute consecutive orders across distinct active factories.");
        }

        [Test]
        public void SaveManager_EmptyWorldV3_RejectedAsCorrupt_AndFallsBackToBackup()
        {
            string basePath = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_emptyv3_{System.Guid.NewGuid():N}.json");
            string bakPath = SaveManager.BackupPathFor(basePath);
            try
            {
                // 1. Valid backup
                var validSim = new SimulationEngine(_config, 1001);
                Assert.IsTrue(SaveManager.SaveAtomic(validSim, basePath));
                File.Move(basePath, bakPath);

                // 2. Empty v3 save (0 buildings, 0 shrimp) in primary -> must fail semantic check and restore valid backup
                File.WriteAllText(basePath, "{\"schemaVersion\":3,\"mapWidth\":64,\"mapHeight\":64,\"buildings\":[],\"shrimp\":[]}");
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, basePath, out var status, out string msg), msg);
                Assert.AreEqual(SaveLoadStatus.LoadedFromBackup, status);
                Assert.GreaterOrEqual(loaded.Shrimp.Count, 3);
                Assert.IsNotNull(loaded.Buildings.Find(b => b.DefId == "factory"));

                // 3. Without backup, empty v3 (or v3 without factory) must return FailedCorrupt
                File.Delete(bakPath);
                var loadedNoBak = new SimulationEngine(_config, 999);
                Assert.IsFalse(SaveManager.TryLoadWithStatus(loadedNoBak, basePath, out var status2, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, status2);

                File.WriteAllText(basePath, "{\"schemaVersion\":3,\"mapWidth\":64,\"mapHeight\":64,\"buildings\":[{\"instanceId\":1,\"defId\":\"house\",\"gridX\":30,\"gridY\":30,\"state\":3}],\"shrimp\":[{\"id\":1,\"speciesId\":\"ebifly\",\"name\":\"えび#1\"}]}");
                Assert.IsFalse(SaveManager.TryLoadWithStatus(loadedNoBak, basePath, out var status3, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, status3);
            }
            finally
            {
                if (File.Exists(basePath)) File.Delete(basePath);
                if (File.Exists(bakPath)) File.Delete(bakPath);
            }
        }

        [Test]
        public void OfflineProgress_PureIdleWithoutLumbermill_DoesNotGeneratePhantomLumber()
        {
            var sim1h = new SimulationEngine(_config, 1001);
            int startLumber = sim1h.GetTotalStock("lumber");
            int startFlour = sim1h.GetTotalStock("koromo_flour");
            int startWater = sim1h.GetTotalStock("purupuru_water");
            int startCrystal = sim1h.GetTotalStock("life_crystal");

            sim1h.ApplyOfflineProgress(3600.0);
            Assert.LessOrEqual(sim1h.GetTotalStock("lumber"), startLumber,
                "Pure idle without lumbermill must never conjure phantom lumber over 1h offline.");
            Assert.LessOrEqual(sim1h.GetTotalStock("koromo_flour"), startFlour);
            Assert.LessOrEqual(sim1h.GetTotalStock("purupuru_water"), startWater);
            Assert.LessOrEqual(sim1h.GetTotalStock("life_crystal"), startCrystal);

            var sim24h = new SimulationEngine(_config, 1001);
            sim24h.ApplyOfflineProgress(86400.0);
            Assert.LessOrEqual(sim24h.GetTotalStock("lumber"), startLumber,
                "Pure idle without lumbermill must never conjure phantom lumber over 24h offline.");
            Assert.LessOrEqual(sim24h.GetTotalStock("life_crystal"), startCrystal);
        }

        [Test]
        public void CommanderOnly_DoesNotOverbuildEmptyHouses()
        {
            var sim = new SimulationEngine(_config, 1001);
            var f = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsNotNull(f);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, f.InstanceId, "commander_ebi", out string err), err);

            // Simulate 1 real-equivalent hour at normal 0.1s ticks without mama_ebi
            for (int i = 0; i < 36000; i++)
                sim.Tick(0.1f);

            int housingCap = sim.GetTotalHousingCapacity();
            Assert.AreEqual(4, sim.Shrimp.Count, "Commander alone does not auto-spawn shrimp.");
            Assert.LessOrEqual(housingCap, 9,
                $"Commander-only must not overbuild empty houses for pop=4 (got cap={housingCap}).");
        }

        [Test]
        public void Personalities_AffectBehavior_AndGenerateMemoriesAndSocializing()
        {
            var sim = new SimulationEngine(_config, 1001);
            // Spawn enough shrimp to cover all 6 deterministic personalities
            ShrimpAgent relaxed = null, hardworker = null, foodie = null, waterwayLover = null, caretaker = null, explorer = null;
            for (int i = 0; i < 24; i++)
            {
                var a = sim.CreateShrimp("ebifly", new Vector2(31f, 31f));
                switch (a.Personality)
                {
                    case ShrimpPersonality.Relaxed: relaxed ??= a; break;
                    case ShrimpPersonality.Hardworker: hardworker ??= a; break;
                    case ShrimpPersonality.Foodie: foodie ??= a; break;
                    case ShrimpPersonality.WaterwayLover: waterwayLover ??= a; break;
                    case ShrimpPersonality.Caretaker: caretaker ??= a; break;
                    case ShrimpPersonality.Explorer: explorer ??= a; break;
                }
            }
            Assert.IsNotNull(relaxed);
            Assert.IsNotNull(hardworker);
            Assert.IsNotNull(foodie);
            Assert.IsNotNull(waterwayLover);
            Assert.IsNotNull(caretaker);
            Assert.IsNotNull(explorer);

            // Hardworker has strictly higher work speed than Relaxed/Explorer at equal skill
            relaxed.WorkSkill = 1.0f;
            hardworker.WorkSkill = 1.0f;
            Assert.Greater(sim.GetEffectiveWorkSpeed(hardworker), sim.GetEffectiveWorkSpeed(relaxed));

            // WaterwayLover moves faster on waterways than normal personalities
            Assert.IsTrue(sim.Map.Waterways.HasWaterway(32, 30, WaterwayLayer.Surface));
            waterwayLover.GridPos = new Vector2(32f, 30f);
            hardworker.GridPos = new Vector2(32f, 30f);
            Assert.Greater(sim.GetEffectiveMoveSpeed(waterwayLover), sim.GetEffectiveMoveSpeed(hardworker));

            // Caretaker can help an exhausted nearby peer
            explorer.Fatigue = 85f;
            explorer.Dissatisfaction = 60f;
            explorer.GridPos = new Vector2(31f, 31f);
            caretaker.Fatigue = 5f;
            caretaker.Hunger = 5f;
            caretaker.IdleWaitTimer = 0f;
            caretaker.ActivityState = ShrimpActivityState.Idle;
            caretaker.GridPos = new Vector2(32f, 31f);
            for (int i = 0; i < 20; i++) sim.Tick(0.1f);
            Assert.Less(explorer.Fatigue, 85f, "Caretaker should relieve a fatigued nearby peer.");
            Assert.GreaterOrEqual(caretaker.Memories.Count, 1);
            Assert.GreaterOrEqual(explorer.Memories.Count, 1);

            // Memories persist through save/load
            relaxed.AddMemory(sim.Day, "テストの思い出");
            string tmpPath = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_mem_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmpPath));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmpPath, out _, out _));
                var loadedRelaxed = loaded.GetShrimp(relaxed.Id);
                Assert.IsNotNull(loadedRelaxed);
                CollectionAssert.Contains(loadedRelaxed.Memories, "1日目: テストの思い出");
            }
            finally
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
        }

        [Test]
        public void GuidanceHint_NamesMissingSupplyBuildings_WhenTrafficPlusMamaStalls()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.CreateShrimp("traffic_ebi", new Vector2(30f, 30f));
            sim.CreateShrimp("mama_ebi", new Vector2(32f, 30f));

            string hint = sim.GetColonyGuidanceHint();
            StringAssert.Contains("木材加工所", hint);
            StringAssert.Contains("農地", hint);
            StringAssert.Contains("粉ひき小屋", hint);
            StringAssert.Contains("水加工施設", hint);
            StringAssert.Contains("結晶精製所", hint);
            StringAssert.Contains("指揮官えび", hint);

            // Once commander arrives (or supply chain is placed), the stall hint clears
            sim.CreateShrimp("commander_ebi", new Vector2(31f, 30f));
            string postCmdHint = sim.GetColonyGuidanceHint();
            Assert.IsFalse(postCmdHint.Contains("自動発展に必要"),
                $"Hint should no longer nag about missing supply buildings once Commander exists: {postCmdHint}");
        }

        [Test]
        public void PeerChat_DoesNotInflatePureIdleSatisfactionToClearThreshold()
        {
            var sim = new SimulationEngine(_config, 1001);
            double satSumSecondHalf = 0.0;
            int samplesSecondHalf = 0;
            int above80Count = 0;
            float peakSecondHalf = 0f;

            // Simulate 1h (36000 ticks at 0.1s) in starter village without farms/dining/recreation
            for (int i = 0; i < 36000; i++)
            {
                sim.Tick(0.1f);
                if (i >= 18000)
                {
                    float sat = sim.AverageSatisfaction;
                    satSumSecondHalf += sat;
                    samplesSecondHalf++;
                    if (sat >= 80f) above80Count++;
                    if (sat > peakSecondHalf) peakSecondHalf = sat;
                }
            }

            float avgSecondHalf = (float)(satSumSecondHalf / samplesSecondHalf);
            float above80Ratio = above80Count / (float)samplesSecondHalf;
            Debug.Log($"[PURE_IDLE_SAT] avg2ndHalf={avgSecondHalf:F1}% peak2ndHalf={peakSecondHalf:F1}% above80Ratio={above80Ratio * 100f:F1}%");

            Assert.Less(avgSecondHalf, 74f,
                $"Peer chat must not inflate pure-idle starter colony satisfaction (got avg={avgSecondHalf:F1}%).");
            Assert.Less(above80Ratio, 0.05f,
                $"Pure-idle colony without food/amenities should rarely or never hit 80%+ satisfaction (ratio={above80Ratio * 100f:F1}%).");
        }

        [Test]
        public void SaveManager_RejectsMissingWarehouse_DuplicateIds_UnknownSpecies_AndStaleNextIds()
        {
            string basePath = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_strict_{System.Guid.NewGuid():N}.json");
            string bakPath = SaveManager.BackupPathFor(basePath);
            try
            {
                var validSim = new SimulationEngine(_config, 1001);
                string baseJson = JsonUtility.ToJson(validSim.CaptureSaveData());
                Assert.IsTrue(SaveManager.SaveAtomic(validSim, basePath));
                File.Move(basePath, bakPath);

                SaveDataV1 MakeClone() => JsonUtility.FromJson<SaveDataV1>(baseJson);

                // 1. Missing warehouse -> Rejected as corrupt & recovers from .bak
                var noWarehouse = MakeClone();
                noWarehouse.buildings.RemoveAll(b => b.defId == "warehouse");
                File.WriteAllText(basePath, JsonUtility.ToJson(noWarehouse));
                var loaded1 = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded1, basePath, out var st1, out _));
                Assert.AreEqual(SaveLoadStatus.LoadedFromBackup, st1);

                // 2. Without .bak, verify all 4 corruption vectors return FailedCorrupt directly
                File.Delete(bakPath);
                var target = new SimulationEngine(_config, 999);

                // 2a. Missing warehouse
                Assert.IsFalse(SaveManager.TryLoadWithStatus(target, basePath, out var stMissingWh, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, stMissingWh);

                // 2b. Duplicate shrimp ID
                var dupShrimp = MakeClone();
                dupShrimp.shrimp[1].id = dupShrimp.shrimp[0].id;
                File.WriteAllText(basePath, JsonUtility.ToJson(dupShrimp));
                Assert.IsFalse(SaveManager.TryLoadWithStatus(target, basePath, out var stDupId, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, stDupId);

                // 2c. Unregistered shrimp speciesId
                var badSpecies = MakeClone();
                badSpecies.shrimp[0].speciesId = "unknown_ghost_shrimp";
                File.WriteAllText(basePath, JsonUtility.ToJson(badSpecies));
                Assert.IsFalse(SaveManager.TryLoadWithStatus(target, basePath, out var stBadSp, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, stBadSp);

                // 2d. Stale nextShrimpId (nextShrimpId <= existing max id)
                var staleShrimpNext = MakeClone();
                staleShrimpNext.nextShrimpId = staleShrimpNext.shrimp[0].id;
                File.WriteAllText(basePath, JsonUtility.ToJson(staleShrimpNext));
                Assert.IsFalse(SaveManager.TryLoadWithStatus(target, basePath, out var stStaleS, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, stStaleS);

                // 2e. Stale nextBuildingId
                var staleBldgNext = MakeClone();
                staleBldgNext.nextBuildingId = staleBldgNext.buildings[0].instanceId;
                File.WriteAllText(basePath, JsonUtility.ToJson(staleBldgNext));
                Assert.IsFalse(SaveManager.TryLoadWithStatus(target, basePath, out var stStaleB, out _));
                Assert.AreEqual(SaveLoadStatus.FailedCorrupt, stStaleB);
            }
            finally
            {
                if (File.Exists(basePath)) File.Delete(basePath);
                if (File.Exists(bakPath)) File.Delete(bakPath);
            }
        }

        [Test]
        public void Socializing_ApproachesPhysically_BeforeChattingAndCaretakerHelp()
        {
            var sim = new SimulationEngine(_config, 1001);
            // Clear natural resource nodes so idle shrimp choose peer socializing cleanly
            for (int y = 0; y < sim.Map.Height; y++)
            {
                for (int x = 0; x < sim.Map.Width; x++)
                {
                    var t = sim.Map.GetTile(x, y);
                    if (t.ResourceRemaining > 0 || t.Terrain == TerrainType.Forest || t.Terrain == TerrainType.Water || t.Terrain == TerrainType.Rock)
                        sim.Map.SetTerrain(x, y, TerrainType.Grass, 0);
                }
            }
            sim.Map.ForestNodes.Clear();
            sim.Map.WaterNodes.Clear();
            sim.Map.RockNodes.Clear();

            var s0 = sim.Shrimp[0];
            var s1 = sim.Shrimp[1];
            sim.Shrimp[2].IdleWaitTimer = 999f;

            s0.GridPos = new Vector2(28f, 32f);
            s1.GridPos = new Vector2(32f, 32f); // 4.0 tiles apart -> requires physical approach
            s0.IdleWaitTimer = 0f;
            s1.IdleWaitTimer = 5f;
            s0.SocialCooldown = 0f;
            s1.SocialCooldown = 0f;

            bool sawApproaching = false;
            bool sawChattingClose = false;
            for (int i = 0; i < 60; i++)
            {
                sim.Tick(0.1f);
                if (s0.ActivityState == ShrimpActivityState.MovingToSocial && s0.CurrentSocialKind == SocialActivityKind.PeerChat)
                    sawApproaching = true;
                if (s0.ActivityState == ShrimpActivityState.Recreating && s0.CurrentSocialKind == SocialActivityKind.PeerChat)
                {
                    Assert.LessOrEqual(Vector2.Distance(s0.GridPos, s1.GridPos), 2.5f,
                        "Peer chat must start only after physically approaching within ~2 tiles.");
                    sawChattingClose = true;
                    break;
                }
            }
            Assert.IsTrue(sawApproaching, "Shrimp 4 tiles apart must enter MovingToSocial before chatting.");
            Assert.IsTrue(sawChattingClose, "Shrimp must arrive close together and start PeerChat.");
            Assert.Greater(s0.GetAffinity(s1.Id), 0);

            // Caretaker physically walks 5 tiles to rescue an immobilized shrimp
            ShrimpAgent caretaker = null;
            for (int i = 0; i < 12 && caretaker == null; i++)
            {
                var c = sim.CreateShrimp("ebifly", new Vector2(26f, 28f));
                if (c.Personality == ShrimpPersonality.Caretaker) caretaker = c;
                else c.IdleWaitTimer = 999f;
            }
            Assert.IsNotNull(caretaker);
            var needy = sim.Shrimp[2];
            needy.GridPos = new Vector2(31f, 28f); // 5 tiles away
            needy.IsImmobilized = true;
            needy.ActivityState = ShrimpActivityState.Immobilized;
            needy.Stamina = 15f;
            needy.Dissatisfaction = 70f;
            caretaker.GridPos = new Vector2(26f, 28f);
            caretaker.IdleWaitTimer = 0f;
            caretaker.SocialCooldown = 0f;

            bool sawCaretakerWalk = false;
            bool sawCaretakerRescue = false;
            for (int i = 0; i < 80; i++)
            {
                sim.Tick(0.1f);
                if (caretaker.ActivityState == ShrimpActivityState.MovingToSocial &&
                    caretaker.CurrentSocialKind == SocialActivityKind.CaretakerHelp)
                    sawCaretakerWalk = true;
                if (caretaker.ActivityState == ShrimpActivityState.Recreating &&
                    caretaker.CurrentSocialKind == SocialActivityKind.CaretakerHelp)
                {
                    Assert.LessOrEqual(Vector2.Distance(caretaker.GridPos, needy.GridPos), 2.5f,
                        "Caretaker must walk close to needy peer before cheering/rescuing.");
                    sawCaretakerRescue = true;
                    break;
                }
            }
            Assert.IsTrue(sawCaretakerWalk, "Distant Caretaker must physically walk toward needy teammate.");
            Assert.IsTrue(sawCaretakerRescue, "Caretaker must reach and comfort needy teammate.");
            Assert.Greater(caretaker.GetAffinity(needy.Id), 0);
        }

        [Test]
        public void MilestoneMemories_PersistSeparatelyFromDailyLog_AndTrackFriendships()
        {
            var sim = new SimulationEngine(_config, 1001);
            var a = sim.Shrimp[0]; // Already has "origin" milestone
            var b = sim.Shrimp[1];
            Assert.GreaterOrEqual(a.MilestoneMemories.Count, 1);

            // Trigger 25 daily memories (> 12 limit) and make sure origin milestone survives
            for (int i = 0; i < 25; i++)
                a.AddMemory(sim.Day, $"おしゃべり #{i}");
            Assert.AreEqual(12, a.Memories.Count);
            Assert.IsTrue(a.HasMilestoneKey("origin"));

            // Gain enough affinity across repeated chats/help to reach CloseFriendThreshold (30) -> permanent milestone
            a.AddAffinity(b.Id, 12);
            int prevA = a.GetAffinity(b.Id);
            int nextA = a.AddAffinity(b.Id, 20);
            Assert.GreaterOrEqual(nextA, ShrimpAgent.CloseFriendThreshold);
            if (prevA < ShrimpAgent.CloseFriendThreshold && nextA >= ShrimpAgent.CloseFriendThreshold)
                a.AddMilestoneMemory(sim.Day, "first_friend", $"{b.Name}と初めての仲良しになった");
            Assert.IsTrue(a.HasMilestoneKey("first_friend"));
            Assert.GreaterOrEqual(a.MilestoneMemories.Count, 2);

            string tmpPath = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_milestones_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmpPath));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmpPath, out _, out _));

                var la = loaded.GetShrimp(a.Id);
                Assert.IsNotNull(la);
                Assert.AreEqual(12, la.Memories.Count);
                Assert.IsTrue(la.HasMilestoneKey("origin"));
                Assert.IsTrue(la.HasMilestoneKey("first_friend"));
                Assert.GreaterOrEqual(la.MilestoneMemories.Count, 2);
                Assert.AreEqual(32, la.GetAffinity(b.Id));
            }
            finally
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
        }

        [Test]
        public void SaveLoad_Repeated60sReloads_PreservesGrowthTrajectoryAndSocialTimers()
        {
            var simContinuous = new SimulationEngine(_config, 1001);
            var fc = simContinuous.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(simContinuous.Factory.TryEnqueueShrimp(simContinuous, fc.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(simContinuous.Factory.TryEnqueueShrimp(simContinuous, fc.InstanceId, "mama_ebi", out _));

            var simReloaded = new SimulationEngine(_config, 1001);
            var fr = simReloaded.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(simReloaded.Factory.TryEnqueueShrimp(simReloaded, fr.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(simReloaded.Factory.TryEnqueueShrimp(simReloaded, fr.InstanceId, "mama_ebi", out _));

            for (int i = 0; i < 12000; i++)
                simContinuous.Tick(0.1f);

            for (int block = 0; block < 20; block++)
            {
                for (int t = 0; t < 600; t++)
                    simReloaded.Tick(0.1f);
                string json = JsonUtility.ToJson(simReloaded.CaptureSaveData());
                var data = JsonUtility.FromJson<SaveDataV1>(json);
                var next = new SimulationEngine(_config, 999);
                next.RestoreFromSaveData(data);
                simReloaded = next;
            }

            Debug.Log($"[RELOAD_PARITY] continuous pop={simContinuous.Shrimp.Count} bldg={simContinuous.Buildings.Count} flour={simContinuous.GetTotalStock("koromo_flour")} | reloaded pop={simReloaded.Shrimp.Count} bldg={simReloaded.Buildings.Count} flour={simReloaded.GetTotalStock("koromo_flour")}");
            Assert.LessOrEqual(Mathf.Abs(simReloaded.Shrimp.Count - simContinuous.Shrimp.Count), 5,
                $"Repeated 60s reloads drifted too far in population (cont={simContinuous.Shrimp.Count}, rel={simReloaded.Shrimp.Count}).");
            Assert.LessOrEqual(Mathf.Abs(simReloaded.Buildings.Count - simContinuous.Buildings.Count), 4,
                $"Repeated 60s reloads drifted too far in buildings (cont={simContinuous.Buildings.Count}, rel={simReloaded.Buildings.Count}).");

            foreach (var resource in _config.ResourceOrder)
                Assert.AreEqual(simContinuous.GetTotalStock(resource.id),simReloaded.GetTotalStock(resource.id),resource.id);
            Assert.AreEqual(simContinuous.Shrimp.Count,simReloaded.Shrimp.Count);
            Assert.AreEqual(simContinuous.Buildings.Count,simReloaded.Buildings.Count);

            // Also verify mid-chat SocialTargetShrimpId, SocialCooldown, CurrentSocialKind, RoleActionCooldown survive save/load
            var shA = simReloaded.Shrimp[0];
            var shB = simReloaded.Shrimp[1];
            shA.ActivityState = ShrimpActivityState.Recreating;
            shA.CurrentSocialKind = SocialActivityKind.PeerChat;
            shA.SocialTargetShrimpId = shB.Id;
            shA.SocialCooldown = 65f;
            shA.RoleActionCooldown = 2.4f;
            string snap = JsonUtility.ToJson(simReloaded.CaptureSaveData());
            var restored = new SimulationEngine(_config, 999);
            restored.RestoreFromSaveData(JsonUtility.FromJson<SaveDataV1>(snap));
            var rA = restored.GetShrimp(shA.Id);
            Assert.AreEqual(SocialActivityKind.PeerChat, rA.CurrentSocialKind);
            Assert.AreEqual(shB.Id, rA.SocialTargetShrimpId);
            Assert.AreEqual(65f, rA.SocialCooldown, 0.01f);
            Assert.AreEqual(2.4f, rA.RoleActionCooldown, 0.01f);
        }

        [Test]
        public void MilestoneMemories_KeyPersistedAcrossReload_AndRescuesNeverBlockCoreMilestones()
        {
            var sim = new SimulationEngine(_config, 1001);
            var a = sim.Shrimp[0];

            // Even with arbitrary custom name in milestone text, explicit key is preserved
            Assert.IsTrue(a.AddMilestoneMemory(2, "first_help", "特製えび丸#99を励ました"));
            for (int r = 1; r <= 12; r++)
                Assert.IsTrue(a.AddMilestoneMemory(r + 2, $"rescue_2_{r}", $"仲間のピンチ #{r} を救出した"));
            Assert.IsTrue(a.AddMilestoneMemory(20, "stage_clear", "ステージ目標達成を祝福した"));

            Assert.IsTrue(a.HasMilestoneKey("origin"));
            Assert.IsTrue(a.HasMilestoneKey("first_help"));
            Assert.IsTrue(a.HasMilestoneKey("stage_clear"));

            string tmp = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_mskey_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmp));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmp, out _, out _));
                var la = loaded.GetShrimp(a.Id);
                Assert.IsTrue(la.HasMilestoneKey("origin"));
                Assert.IsTrue(la.HasMilestoneKey("first_help"), "first_help key must persist across reload without text matching.");
                Assert.IsTrue(la.HasMilestoneKey("stage_clear"));
                Assert.IsFalse(la.AddMilestoneMemory(21, "first_help", "別メッセージでの重複登録テスト"));
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void OfflineProgress_ChunkedStepping_MatchesSynchronousAndReportsProgress()
        {
            var syncSim = new SimulationEngine(_config, 1001);
            var fs = syncSim.Buildings.Find(b => b.DefId == "factory");
            syncSim.Factory.TryEnqueueShrimp(syncSim, fs.InstanceId, "commander_ebi", out _);
            syncSim.Factory.TryEnqueueShrimp(syncSim, fs.InstanceId, "mama_ebi", out _);
            syncSim.ApplyOfflineProgress(3600.0);

            var chunkSim = new SimulationEngine(_config, 1001);
            var fc = chunkSim.Buildings.Find(b => b.DefId == "factory");
            chunkSim.Factory.TryEnqueueShrimp(chunkSim, fc.InstanceId, "commander_ebi", out _);
            chunkSim.Factory.TryEnqueueShrimp(chunkSim, fc.InstanceId, "mama_ebi", out _);
            chunkSim.BeginOfflineProgress(3600.0);

            Assert.IsTrue(chunkSim.IsOfflineProgressRunning);
            float prevProg = 0f;
            int slices = 0;
            while (!chunkSim.StepOfflineProgress(600))
            {
                Assert.GreaterOrEqual(chunkSim.OfflineProgress01, prevProg);
                prevProg = chunkSim.OfflineProgress01;
                slices++;
                Assert.Less(slices, 100, "Chunked stepping must finish cleanly.");
            }
            Assert.IsFalse(chunkSim.IsOfflineProgressRunning);
            Assert.AreEqual(1f, chunkSim.OfflineProgress01, 0.001f);
            Assert.AreEqual(syncSim.Shrimp.Count, chunkSim.Shrimp.Count);
            Assert.AreEqual(syncSim.Buildings.Count, chunkSim.Buildings.Count);
            Assert.AreEqual(syncSim.Day, chunkSim.Day);
        }

        [Test]
        public void Buildings_Relocate_DemolishProtection_AndDecorationsComfortBonus()
        {
            var sim = new SimulationEngine(_config, 1001);
            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            var warehouse = sim.Buildings.Find(b => b.DefId == "warehouse");
            Assert.IsFalse(sim.TryDemolishBuilding(factory.InstanceId, out _, out _), "Last factory cannot be demolished.");
            Assert.IsFalse(sim.TryDemolishBuilding(warehouse.InstanceId, out _, out _), "Last warehouse cannot be demolished.");

            int startLumber = sim.GetTotalStock("lumber");
            var lantern = sim.PlaceBuildingImmediate("decor_lantern", 27, 33, BuildingState.Active);
            var flower = sim.PlaceBuildingImmediate("decor_flowerbed", 28, 33, BuildingState.Active);
            var statue = sim.PlaceBuildingImmediate("decor_statue", 29, 33, BuildingState.Active);
            Assert.IsNotNull(lantern);
            Assert.IsNotNull(flower);
            Assert.IsNotNull(statue);
            Assert.AreEqual(3, sim.CountActiveDecorations());

            // Relocate lantern to nearby grass tile (allowing non-overlapping move)
            int lid = lantern.InstanceId;
            Assert.IsTrue(sim.TryRelocateBuilding(lid, 36, 33, out string relErr), relErr);
            Assert.AreEqual(36, lantern.GridX);
            Assert.AreEqual(33, lantern.GridY);
            Assert.IsFalse(sim.Map.GetTile(27, 33).HasBuilding, "Old footprint must be cleared after relocate.");
            Assert.AreEqual(lid, sim.Map.GetTile(36, 33).OccupyingBuildingId);

            // Demolish statue -> refunds 50% of build cost (lumber+2, raw_stone+2) and frees tile
            int beforeDemolishLumber = sim.GetTotalStock("lumber");
            Assert.IsTrue(sim.TryDemolishBuilding(statue.InstanceId, out string demErr, out string refund), demErr);
            Assert.Greater(sim.GetTotalStock("lumber"), beforeDemolishLumber);
            Assert.IsFalse(sim.Map.GetTile(29, 33).HasBuilding);
            Assert.AreEqual(2, sim.CountActiveDecorations());
            StringAssert.Contains("木材", refund);
            Assert.GreaterOrEqual(startLumber, 0);
        }

        [Test]
        public void PostClearMilestones_ExpandSoftPopCap_AndPersistFavoritesAndWeather()
        {
            var sim = new SimulationEngine(_config, 1001);
            Assert.AreEqual(40, sim.GetCurrentSoftPopCap());
            Assert.IsNotEmpty(sim.GetTimeOfDayLabel());
            Assert.IsNotEmpty(sim.GetWeatherLabel());

            // Simulate stage clear + sufficient housing, population, satisfaction, waterways, close friends & decorations
            sim.PlaceBuildingImmediate("dining", 25, 31, BuildingState.Active);
            sim.PlaceBuildingImmediate("recreation", 25, 33, BuildingState.Active);
            var extraHouses = new List<BuildingInstance>();
            for (int hy = 26; hy <= 27; hy++)
            {
                for (int hx = 35; hx <= 37; hx++)
                {
                    var hb = sim.PlaceBuildingImmediate("house", hx, hy, BuildingState.Active);
                    if (hb != null) extraHouses.Add(hb);
                }
            }
            sim.AddToAnyWarehouse("koromo_flour", 100);
            for (int x = 22; x < 62; x++)
            {
                if (sim.Map.CanPlaceWaterway(x, 26, WaterwayLayer.Surface))
                    sim.Map.SetWaterway(x, 26, WaterwayLayer.Surface, true);
            }
            for (int i = 0; i < 34; i++)
            {
                var added = sim.CreateShrimp("ebifly", new Vector2(30f + (i % 4), 31f + (i / 10)));
                if (extraHouses.Count > 0)
                    added.HomeBuildingId = extraHouses[Mathf.Min(extraHouses.Count - 1, i / 6)].InstanceId;
            }
            for (int i = 0; i < sim.Shrimp.Count; i++)
            {
                sim.Shrimp[i].Dissatisfaction = 5f;
                sim.Shrimp[i].Happiness = 95f;
                sim.Shrimp[i].Stamina = 100f;
            }
            // Build 5 close-friend pairs & 3 active decorations
            for (int k = 0; k < 5; k++)
            {
                sim.Shrimp[k * 2].AddAffinity(sim.Shrimp[k * 2 + 1].Id, 35);
                sim.Shrimp[k * 2 + 1].AddAffinity(sim.Shrimp[k * 2].Id, 35);
            }
            Assert.IsNotNull(sim.PlaceBuildingImmediate("decor_lantern", 35, 30, BuildingState.Active));
            Assert.IsNotNull(sim.PlaceBuildingImmediate("decor_flowerbed", 35, 31, BuildingState.Active));
            Assert.IsNotNull(sim.PlaceBuildingImmediate("decor_statue", 35, 33, BuildingState.Active));
            sim.Shrimp[0].IsFavorite = true;

            for (int i = 0; i < 95; i++) sim.Tick(0.1f);
            Assert.IsTrue(sim.IsStageCleared);
            Assert.IsTrue(sim.ClaimedColonyMilestones.Contains("rank_canal_town"));
            Assert.IsTrue(sim.ClaimedColonyMilestones.Contains("rank_harmony_village"));
            Assert.AreEqual(60, sim.GetCurrentSoftPopCap());

            string tmp = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_rank_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmp));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmp, out _, out _));
                Assert.IsTrue(loaded.GetShrimp(sim.Shrimp[0].Id).IsFavorite);
                Assert.IsTrue(loaded.ClaimedColonyMilestones.Contains("rank_canal_town"));
                Assert.IsTrue(loaded.ClaimedColonyMilestones.Contains("rank_harmony_village"));
                Assert.AreEqual(60, loaded.GetCurrentSoftPopCap());
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void Population100_StressAndPerformance_RunsSmoothlyWithoutDeadlocks()
        {
            var sim = new SimulationEngine(_config, 1001);
            // Prepare cleared grass pads & lifelines for 100 shrimp
            for (int y = 24; y <= 38; y++)
                for (int x = 24; x <= 40; x++)
                    if (!sim.Map.GetTile(x, y).HasBuilding && sim.Map.GetTile(x, y).Terrain != TerrainType.Road)
                        sim.Map.SetTerrain(x, y, TerrainType.Grass, 0);
            sim.Map.RebuildNodeIndices();

            sim.PlaceBuildingImmediate("dining", 25, 25, BuildingState.Active);
            sim.PlaceBuildingImmediate("dining", 35, 25, BuildingState.Active);
            sim.PlaceBuildingImmediate("recreation", 25, 34, BuildingState.Active);
            sim.PlaceBuildingImmediate("bathhouse", 35, 34, BuildingState.Active);
            sim.PlaceBuildingImmediate("waste_station", 26, 28, BuildingState.Active);
            sim.PlaceBuildingImmediate("water_purifier", 30, 26, BuildingState.Active);
            sim.PlaceBuildingImmediate("clinic", 35, 30, BuildingState.Active);
            sim.AddToAnyWarehouse("koromo_flour", 300);
            sim.AddToAnyWarehouse("purupuru_water", 300);

            sim.SetPopulationForBenchmark(100);
            Assert.AreEqual(100, sim.Shrimp.Count);

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 600; i++)
                sim.Tick(0.1f);
            sw.Stop();

            double msPerTick = sw.Elapsed.TotalMilliseconds / 600.0;
            Debug.Log($"[POP100_PERF] ticks=600 totalMs={sw.Elapsed.TotalMilliseconds:F1} msPerTick={msPerTick:F3}ms avgSat={sim.AverageSatisfaction:F1}% imm={sim.ImmobilizedCount}");
            Assert.Less(msPerTick, 10.0, $"100 shrimp simulation tick should stay under 10ms/tick (got {msPerTick:F2}ms).");
            Assert.AreEqual(100, sim.Shrimp.Count, "Residents must never die at 100 population.");
        }

        [Test]
        public void WaterFlow_TemperatureQualityMist_GreenhouseAndWaterwheelPower()
        {
            var sim = new SimulationEngine(_config, 1001);
            // Build a canal line with warm bath on west and cold bath + purifier + waterwheel + mill + farm
            for (int x = 24; x <= 38; x++)
            {
                if (!sim.Map.GetTile(x, 26).HasBuilding)
                    sim.Map.SetTerrain(x, 26, TerrainType.Grass, 0);
                sim.Map.SetWaterway(x, 26, WaterwayLayer.Surface, true);
                sim.Map.Waterways.SetFlowDirection(x, 26, 1, 0, WaterwayLayer.Surface);
            }
            for (int x = 24; x <= 38; x++)
            {
                sim.Map.SetTerrain(x, 24, TerrainType.Grass, 0);
                sim.Map.SetTerrain(x, 25, TerrainType.Grass, 0);
                sim.Map.SetTerrain(x, 27, TerrainType.Grass, 0);
            }
            sim.Map.RebuildNodeIndices();

            var bath = sim.PlaceBuildingImmediate("bathhouse", 25, 25, BuildingState.Active);      // warms (25..26, 26)
            var farm = sim.PlaceBuildingImmediate("farm", 27, 24, BuildingState.Active);           // touches (27..28, 26) warm clean -> greenhouse
            var purifier = sim.PlaceBuildingImmediate("water_purifier", 27, 27, BuildingState.Active);
            var cold = sim.PlaceBuildingImmediate("cold_bath", 30, 25, BuildingState.Active);      // cools (30, 26) -> meets warm -> mist!
            var wheel = sim.PlaceBuildingImmediate("waterwheel", 34, 25, BuildingState.Active);    // touches (34, 26) -> powers mill
            var mill = sim.PlaceBuildingImmediate("mill", 35, 25, BuildingState.Active);

            Assert.IsNotNull(bath);
            Assert.IsNotNull(farm);
            Assert.IsNotNull(purifier);
            Assert.IsNotNull(cold);
            Assert.IsNotNull(wheel);
            Assert.IsNotNull(mill);

            for (int i = 0; i < 4; i++)
                sim.WaterFlow.ForceEvaluate(sim);

            Assert.GreaterOrEqual(sim.Map.Waterways.GetCell(26, 26).WaterTemp, 65f, "Bathhouse must heat adjacent/downstream canal.");
            Assert.LessOrEqual(sim.Map.Waterways.GetCell(30, 26).WaterTemp, 35f, "Cold bath must cool adjacent canal.");
            Assert.IsTrue(sim.WaterFlow.IsMistDetected, "Warm and cold water confluence should create Mist.");
            Assert.IsTrue(sim.WaterFlow.GreenhouseFarmIds.Contains(farm.InstanceId), "Warm clean canal adjacent to farm should activate greenhouse.");
            Assert.IsTrue(sim.WaterFlow.PoweredBuildingIds.Contains(mill.InstanceId), "Waterwheel on canal should power adjacent mill.");
            Assert.GreaterOrEqual(sim.Map.Waterways.GetCell(28, 26).WaterQuality, 80f, "Purifier must sustain clean canal quality.");
        }

        [Test]
        public void FacilityChains_SaunaTotonou_WasteCompostCycle_AndCanalLoopDiscovery()
        {
            var sim = new SimulationEngine(_config, 1001);
            for (int y = 24; y <= 30; y++)
                for (int x = 24; x <= 32; x++)
                    if (!sim.Map.GetTile(x, y).HasBuilding && sim.Map.GetTile(x, y).Terrain != TerrainType.Road)
                        sim.Map.SetTerrain(x, y, TerrainType.Grass, 0);
            sim.Map.RebuildNodeIndices();

            // Closed rectangular canal loop (3x4 perimeter = 10 tiles >= 8)
            for (int x = 25; x <= 28; x++)
            {
                sim.Map.SetWaterway(x, 25, WaterwayLayer.Surface, true);
                sim.Map.SetWaterway(x, 27, WaterwayLayer.Surface, true);
            }
            sim.Map.SetWaterway(25, 26, WaterwayLayer.Surface, true);
            sim.Map.SetWaterway(28, 26, WaterwayLayer.Surface, true);

            Assert.IsNotNull(sim.PlaceBuildingImmediate("bathhouse", 24, 24, BuildingState.Active));
            var cold = sim.PlaceBuildingImmediate("cold_bath", 26, 24, BuildingState.Active);
            Assert.IsNotNull(cold);
            var dining = sim.PlaceBuildingImmediate("dining", 29, 25, BuildingState.Active);
            Assert.IsNotNull(dining);
            Assert.IsNotNull(sim.PlaceBuildingImmediate("waste_station", 29, 27, BuildingState.Active));
            Assert.IsNotNull(sim.PlaceBuildingImmediate("compost_works", 30, 27, BuildingState.Active));
            var farm = sim.PlaceBuildingImmediate("farm", 25, 28, BuildingState.Active);
            Assert.IsNotNull(farm);

            // Mere building existence MUST NOT activate compost cycle before physical delivery
            for (int i = 0; i < 15; i++) sim.Tick(0.1f);
            Assert.IsTrue(sim.WaterFlow.IsCanalLoopDetected);
            Assert.IsTrue(sim.Map.Waterways.GetCell(25, 25).IsLoopTile);
            Assert.IsTrue(sim.Ecosystem.DiscoveredCodex.Contains("chain_sauna"));
            Assert.IsTrue(sim.Ecosystem.DiscoveredCodex.Contains("pattern_canal_loop"));
            Assert.IsFalse(sim.Ecosystem.IsWasteCycleActive, "Waste cycle must require physical waste/compost transport to a farm.");
            Assert.IsFalse(sim.Ecosystem.DiscoveredCodex.Contains("chain_waste_cycle"));

            // Generate organic waste at dining and run simulation so shrimp haul waste -> process compost -> fertilize farm
            dining.OrganicWasteBuffer = 3;
            sim.Ecosystem.ColonyWaste = 25f;
            for (int i = 0; i < 600 && !sim.Ecosystem.IsWasteCycleActive; i++)
                sim.Tick(0.1f);

            Assert.Greater(farm.CompostBoostTimer, 0f, "Farm must receive physical compost boost after hauling.");
            Assert.GreaterOrEqual(sim.Ecosystem.CompostDeliveriesCount, 1);
            Assert.IsTrue(sim.Ecosystem.IsWasteCycleActive);
            Assert.IsTrue(sim.Ecosystem.DiscoveredCodex.Contains("chain_waste_cycle"));

            // Verify alternating hot -> cold bath finishes with TotonouBuffTimer > 0
            var sh = sim.Shrimp[0];
            sh.VisitedHotBathRecently = true;
            sh.TargetBuildingId = cold.InstanceId;
            sh.ActivityState = ShrimpActivityState.Sleeping;
            sh.ActionTimer = 0.2f;
            for (int i = 0; i < 5; i++) sim.Tick(0.1f);
            Assert.Greater(sh.TotonouBuffTimer, 60f, "Alternating hot + cold bath should grant Totonou buff.");
            Assert.IsFalse(sh.VisitedHotBathRecently);

            // Persist Codex, compost farm boost, deliveries & Totonou across save/load
            string tmp = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_codex_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmp));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmp, out _, out _));
                Assert.IsTrue(loaded.Ecosystem.DiscoveredCodex.Contains("pattern_canal_loop"));
                Assert.IsTrue(loaded.Ecosystem.DiscoveredCodex.Contains("chain_waste_cycle"));
                Assert.IsTrue(loaded.Ecosystem.IsWasteCycleActive);
                Assert.Greater(loaded.GetBuilding(farm.InstanceId).CompostBoostTimer, 0f);
                Assert.Greater(loaded.GetShrimp(sh.Id).TotonouBuffTimer, 60f);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void MapEdgeExpedition_DispatchLetterReturn_AndWarmWaterNorthThaw()
        {
            var sim = new SimulationEngine(_config, 1001);
            // Connect surface waterway along North branch (x=32, y=1..28) and warm it via bathhouse at y=3,
            // initially DISCONNECTED from expedition_port at (38, 29).
            for (int y = 1; y <= 28; y++)
            {
                sim.Map.SetTerrain(32, y, TerrainType.Grass, 0);
                sim.Map.SetWaterway(32, y, WaterwayLayer.Surface, true);
                sim.Map.Waterways.SetFlowDirection(32, y, 0, -1, WaterwayLayer.Surface);
            }
            sim.Map.SetTerrain(30, 3, TerrainType.Grass, 0);
            sim.Map.SetTerrain(31, 3, TerrainType.Grass, 0);
            sim.Map.SetTerrain(38, 29, TerrainType.Grass, 0);
            sim.Map.SetTerrain(39, 29, TerrainType.Grass, 0);
            sim.Map.SetTerrain(38, 30, TerrainType.Grass, 0);
            sim.Map.SetTerrain(39, 30, TerrainType.Grass, 0);
            sim.Map.RebuildNodeIndices();

            Assert.IsNotNull(sim.PlaceBuildingImmediate("bathhouse", 30, 3, BuildingState.Active));
            Assert.IsNotNull(sim.PlaceBuildingImmediate("expedition_port", 38, 29, BuildingState.Active));

            var explorer = sim.CreateShrimp("explorer_ebi", new Vector2(38f, 31f));
            for (int i = 0; i < 6; i++)
                sim.WaterFlow.ForceEvaluate(sim);
            Assert.IsFalse(sim.WaterFlow.ConnectedEdges.Contains(ExpeditionDirection.North),
                "Shoreline canal disconnected from expedition_port must not unlock North route.");
            Assert.IsFalse(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id, ExpeditionDirection.North, ExpeditionScale.Short, out _));

            // Connect (37, 30) between expedition_port (38..39, 29..30) and starter central canal (x=27..36, y=30)
            sim.Map.SetTerrain(37, 30, TerrainType.Grass, 0);
            sim.Map.SetWaterway(37, 30, WaterwayLayer.Surface, true);
            sim.Map.RebuildNodeIndices();

            for (int i = 0; i < 6; i++)
                sim.WaterFlow.ForceEvaluate(sim);
            sim.Ecosystem.Tick(sim, 1.1f);

            Assert.IsTrue(sim.WaterFlow.ConnectedEdges.Contains(ExpeditionDirection.North));
            Assert.IsTrue(sim.WaterFlow.IsNorthRouteThawed, "Warm canal reaching North edge should thaw North route.");
            Assert.IsTrue(sim.Ecosystem.DiscoveredCodex.Contains("edge_north_thaw"));

            // Worker shrimp cannot go on expedition; explorer_ebi can once continuously connected
            Assert.IsFalse(sim.Expeditions.TryDispatchExpedition(sim, sim.Shrimp[0].Id, ExpeditionDirection.North, ExpeditionScale.Short, out _));
            Assert.IsTrue(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id, ExpeditionDirection.North, ExpeditionScale.Short, out string expErr), expErr);
            Assert.AreEqual(ShrimpActivityState.OnExpedition, explorer.ActivityState);

            int startCrystal = sim.GetTotalStock("life_crystal");

            // Advance 160s -> halfway letter + test save/load mid-expedition
            for (int i = 0; i < 320; i++) sim.Tick(0.5f);
            Assert.IsTrue(sim.EventLog.Exists(e => e.Contains("手紙")), "Mid-expedition letter should appear in EventLog.");

            string tmp = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_exp_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmp));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmp, out _, out _));
                Assert.AreEqual(1, loaded.Expeditions.ActiveExpeditions.Count);
                Assert.AreEqual(ShrimpActivityState.OnExpedition, loaded.GetShrimp(explorer.Id).ActivityState);

                // Finish remaining expedition time -> safe return with thawed bonus resources
                for (int i = 0; i < 320; i++) loaded.Tick(0.5f);
                Assert.AreEqual(0, loaded.Expeditions.ActiveExpeditions.Count);
                Assert.AreEqual(1, loaded.Expeditions.CompletedExpeditionsCount);
                Assert.AreNotEqual(ShrimpActivityState.OnExpedition, loaded.GetShrimp(explorer.Id).ActivityState);
                Assert.Greater(loaded.GetTotalStock("life_crystal"), startCrystal);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void Pathfinder_SkipsSealedEntranceUntilMapChanges()
        {
            var map = new WorldMap(64, 64, 1001);
            var pf = new Pathfinder(map);
            var start = new Vector2Int(29, 32);
            for (int y = 29; y <= 35; y++)
                for (int x = 28; x <= 35; x++)
                    map.SetTerrain(x, y, TerrainType.Grass, 0);
            map.SetBuildingFootprint(32, 32, 1, 1, 1);
            map.SetTerrain(30, 32, TerrainType.Rock, 1);
            map.SetTerrain(31, 31, TerrainType.Rock, 1);
            map.SetTerrain(31, 33, TerrainType.Rock, 1);
            var entrance = pf.FindNearestWalkableAroundFootprint(32, 32, 1, 1, start);
            Assert.IsTrue(entrance.HasValue);
            Assert.IsTrue(pf.FindPath(start, entrance.Value, new List<Vector2Int>()));
            map.SetTerrain(30, 32, TerrainType.Grass, 0);
            Assert.AreEqual(new Vector2Int(31, 32), pf.FindNearestWalkableAroundFootprint(32, 32, 1, 1, start));
        }

        [Test]
        public void Mama_SelectsAffordableRecipeAfterReservingMeals()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.Policy.AllowAutoBuild = false;
            sim.Policy.AllowAutoWaterway = false;
            sim.SetPopulationForBenchmark(13);
            foreach (var species in new[] { "commander_ebi", "traffic_ebi", "mama_ebi" })
                sim.CreateShrimp(species, new Vector2(30, 31));
            for (int x = 25; x < 38 && sim.GetTotalHousingCapacity() < 18; x++)
                sim.PlaceBuildingImmediate("house", x, 26, BuildingState.Active);
            Assert.GreaterOrEqual(sim.GetTotalHousingCapacity(), 18);
            sim.ConsumeFromColonyStock("koromo_wheat", sim.GetTotalStock("koromo_wheat"));
            sim.AddToAnyWarehouse("koromo_flour", 26 - sim.GetTotalStock("koromo_flour"));
            sim.AddToAnyWarehouse("purupuru_water", 20);
            sim.AddToAnyWarehouse("life_crystal", 10);
            sim.Automation.Tick(sim, 10f);
            Assert.AreEqual(1, sim.Factory.Queue.Count, sim.Automation.LastMamaNote);
            Assert.AreEqual("ebifly", sim.Factory.Queue[0].SpeciesId);
            Assert.AreEqual(16, sim.GetTotalStock("koromo_flour"));
        }

        [Test]
        public void Village_RenovationUsesSpecialtiesOnceAndSurvivesReload()
        {
            var sim = new SimulationEngine(_config);
            var home = sim.Buildings.Find(b => b.DefId == "house");
            int beds = sim.GetTotalHousingCapacity();
            Assert.IsFalse(sim.TryRenovate(home.InstanceId, out _));
            sim.AddToAnyWarehouse("sea_salt", 3);
            Assert.IsTrue(sim.TryRenovate(home.InstanceId, out var msg), msg);
            Assert.IsFalse(sim.TryRenovate(home.InstanceId, out _));
            var other = new SimulationEngine(_config);
            other.RestoreFromSaveData(sim.CaptureSaveData());
            Assert.AreEqual(beds + 3, other.GetTotalHousingCapacity());
            Assert.AreEqual(1, other.GetTotalStock("sea_salt"));
            Assert.IsTrue(other.GetBuilding(home.InstanceId).Renovated);
        }

        [Test]
        public void Village_BridgeFreightAndGateSurviveReload()
        {
            var sim = new SimulationEngine(_config);
            var data = sim.CaptureSaveData();
            data.isStageCleared = true;
            sim.RestoreFromSaveData(data);
            sim.Map.SetTerrain(25, 26, TerrainType.Water);
            var path = new System.Collections.Generic.List<Vector2Int>();
            var start = new Vector2Int(24, 26);
            var end = new Vector2Int(26, 26);
            sim.Map.SetTerrain(24, 26, TerrainType.Grass);
            sim.Map.SetTerrain(26, 26, TerrainType.Grass);
            Assert.IsTrue(sim.TryPlaceWaterway(25, 26, WaterwayLayer.Elevated, out var err), err);
            Assert.IsTrue(sim.Pathfinder.FindPath(start, end, path));
            Assert.Contains(new Vector2Int(25, 26), path);
            Assert.IsTrue(sim.TryPlaceWaterway(24, 26, WaterwayLayer.Underground, out err), err);
            Assert.IsTrue(sim.ToggleGate(24, 26, WaterwayLayer.Underground, out err), err);
            sim.RestoreFromSaveData(sim.CaptureSaveData());
            Assert.IsTrue(sim.Map.Waterways.GetCell(24, 26, WaterwayLayer.Underground).HasGate);
            var carrier = sim.Shrimp[0];
            carrier.GridPos = start;
            carrier.CarriedResourceId = "lumber";
            carrier.CarriedAmount = 1;
            sim.Shrimp[1].GridPos = start;
            sim.Tick(0.1f);
            Assert.AreEqual(WaterwayLayer.Underground, carrier.CurrentLayer);
            Assert.AreEqual(WaterwayLayer.Surface, sim.Shrimp[1].CurrentLayer);
        }

        [Test, Timeout(600000), Explicit("Runs thirty offline days with the player growth profile")]
        public void Village_StandardMonth()
        {
            var sim = new SimulationEngine(_config, 1001, useStagePace: true);
            Assert.IsTrue(sim.StandardGrowth);
            foreach (var species in new[] { "commander_ebi", "mama_ebi" })
                Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim, species, out var err), err);
            sim.ApplyOfflineProgress(3600);
            Debug.Log($"[MONTH] hour1 pop={sim.Shrimp.Count}");
            Assert.That(sim.Shrimp.Count, Is.InRange(8, 12));
            for (int day = 1; day <= 30; day++)
            {
                sim.ApplyOfflineProgress(day == 1 ? 82800 : 86400);
                if (day == 3 || day == 10 || day == 21)
                    Assert.That(sim.Shrimp.Count, Is.InRange(SimulationEngine.GrowthTarget(day * 86400) - 2, SimulationEngine.GrowthTarget(day * 86400)));
                Debug.Log($"[MONTH] day={day} pop={sim.Shrimp.Count}/{sim.GetCurrentSoftPopCap()} sat={sim.AverageSatisfaction:F1} water={sim.WaterFlow.AverageWaterQuality:F1} imm={sim.ImmobilizedCount} codex={sim.Ecosystem.DiscoveredCodex.Count} gardens={sim.CountActiveDecorations()} {sim.Automation.LastMamaNote} {sim.Automation.LastCommanderNote}");
            }
            Assert.AreEqual(100, sim.Shrimp.Count);
            Assert.AreEqual(0, sim.ImmobilizedCount);
            Assert.GreaterOrEqual(sim.AverageSatisfaction, 85f);
            Assert.GreaterOrEqual(sim.Buildings.Count,80);
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/month-village.json",JsonUtility.ToJson(sim.CaptureSaveData()));
            Assert.GreaterOrEqual(sim.WaterFlow.AverageWaterQuality, 90f);
            Assert.GreaterOrEqual(sim.Ecosystem.DiscoveredCodex.Count, 10);
            Assert.AreEqual(31,sim.DisplayDays);
        }

        [Test]
        public void Village_StandardLifeServicesAndPlayerOrdersRespectCapacity()
        {
            var sim = new SimulationEngine(_config, useStagePace: true);
            Assert.IsTrue(sim.StandardGrowth);
            Assert.AreEqual(10, sim.GetCurrentSoftPopCap());
            var state = sim.CaptureSaveData();
            state.settlementSeconds = 30 * 86400;
            sim.RestoreFromSaveData(state);
            Assert.AreEqual(12, sim.GetCurrentSoftPopCap());
            sim.SetPopulationForBenchmark(12);
            Assert.IsFalse(sim.Factory.TryEnqueueShrimpAutoFactory(sim, "ebifly", out var reason));
            StringAssert.Contains("食堂", reason);
            Assert.AreEqual(25, SimulationEngine.GrowthTarget(3 * 86400));
            Assert.AreEqual(50, SimulationEngine.GrowthTarget(10 * 86400));
            Assert.AreEqual(80, SimulationEngine.GrowthTarget(21 * 86400));
            Assert.AreEqual(100, SimulationEngine.GrowthTarget(30 * 86400));
        }

        [Test]
        public void Village_NewsGrowthAndRenovationRoundTrip()
        {
            var sim = new SimulationEngine(_config, useStagePace: true);
            var rest = sim.PlaceBuildingImmediate("rest", 24, 24, BuildingState.Active);
            Assert.IsNotNull(rest);
            sim.AddToAnyWarehouse("wild_herb", 2);
            Assert.IsTrue(sim.TryRenovate(rest.InstanceId, out _));
            sim.ApplyOfflineProgress(120);
            Assert.AreEqual(180, sim.SettlementSeconds, 0.1);
            StringAssert.Contains("留守", sim.VillageNews);
            var saved = UnityEngine.JsonUtility.ToJson(sim.CaptureSaveData());
            var other = new SimulationEngine(_config, useStagePace: true);
            other.RestoreFromSaveData(UnityEngine.JsonUtility.FromJson<SaveDataV1>(saved));
            Assert.AreEqual(sim.VillageNews, other.VillageNews);
            Assert.AreEqual(sim.SettlementSeconds, other.SettlementSeconds, 0.001);
            Assert.AreEqual(0, other.GetTotalStock("wild_herb"));
            other.SetBuildingEnabled(other.GetBuilding(rest.InstanceId), false);
            other.ApplyOfflineProgress(120);
            Assert.AreEqual(300, other.SettlementSeconds, 0.1);
        }

        [Test, Timeout(600000), Explicit("Uses player actions to compare expedition and renovation growth")]
        public void Village_ManagedCoast()
        {
            var sim = new SimulationEngine(_config, 1001, useStagePace: true);
            foreach (var species in new[] { "commander_ebi", "mama_ebi" })
                Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim, species, out var err), err);
            sim.ApplyOfflineProgress(3600);
            Assert.IsTrue(sim.TryPlacePlannedBuilding("expedition_port", 31, 4, out var port, out var reason), reason);
            Assert.IsTrue(sim.TryPlaceWaterway(33, 4, WaterwayLayer.Surface, out reason), reason);
            sim.ApplyOfflineProgress(3600);
            Assert.AreEqual(BuildingState.Active, port.State);
            var explorer = sim.Shrimp.Find(sh => sh.SpeciesId == "explorer_ebi");
            Assert.IsNotNull(explorer);
            Assert.IsTrue(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id, ExpeditionDirection.North,
                ExpeditionScale.Short, "auto", true, out reason), reason);
            Debug.Log($"[COAST] salt before sailing={sim.GetTotalStock("sea_salt")}");
            sim.ApplyOfflineProgress(3600);
            Debug.Log($"[COAST] salt after sailing={sim.GetTotalStock("sea_salt")} returns={sim.Expeditions.CompletedExpeditionsCount}");
            Assert.IsEmpty(sim.Expeditions.ActiveExpeditions);
            Assert.GreaterOrEqual(sim.GetTotalStock("sea_salt"),ExpeditionSystem.SpecialtyReserve);
            int improved = 0;
            foreach (var b in sim.Buildings)
            {
                if (b.DefId != "house" && b.DefId != "dining") continue;
                if (sim.TryRenovate(b.InstanceId, out _) && ++improved == 3) break;
            }
            Assert.AreEqual(3, improved);
            // Drift bottles can fill the salt reserve early. Continue the managed route after spending it.
            int extraSeconds = 0;
            while (sim.Expeditions.CompletedExpeditionsCount < 6 && extraSeconds < 3600)
            {
                if (sim.Expeditions.ActiveExpeditions.Count == 0)
                    Assert.IsTrue(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id, ExpeditionDirection.North,
                        ExpeditionScale.Short, "auto", true, out reason), reason);
                sim.ApplyOfflineProgress(600);
                extraSeconds += 600;
            }
            Assert.GreaterOrEqual(sim.Expeditions.CompletedExpeditionsCount, 6);
            for (int day = 1; day <= 10; day++)
            {
                sim.ApplyOfflineProgress(day == 1 ? 75600 - extraSeconds : 86400);
                Assert.IsEmpty(sim.Expeditions.ActiveExpeditions);
                Debug.Log($"[MANAGED] day={day} pop={sim.Shrimp.Count}/{sim.GetCurrentSoftPopCap()} sat={sim.AverageSatisfaction:F1} water={sim.WaterFlow.AverageWaterQuality:F1} imm={sim.ImmobilizedCount} codex={sim.Ecosystem.DiscoveredCodex.Count} trips={sim.Expeditions.CompletedExpeditionsCount}");
            }
            Assert.AreEqual(100, sim.Shrimp.Count);
            Assert.AreEqual(0, sim.ImmobilizedCount);
            Assert.GreaterOrEqual(sim.WaterFlow.AverageWaterQuality,90f);
        }

        [TestCase(3540, "59分")]
        [TestCase(3600, "1時間")]
        [TestCase(3900, "1時間5分")]
        [TestCase(86400, "24時間")]
        public void Village_AbsenceUsesHours(int seconds, string label)
        {
            Assert.AreEqual(label, SimulationEngine.FormatAbsence(seconds));
        }

        [Test]
        public void Village_InviteIsAtomicAndHonorsServices()
        {
            var sim = new SimulationEngine(_config, useStagePace: true);
            sim.SetPopulationForBenchmark(10);
            sim.AddToAnyWarehouse("sea_salt", 6);
            sim.AddToAnyWarehouse("wild_herb", 6);
            Assert.IsFalse(sim.TryInvite("ebifly", out _));
            Assert.AreEqual(0, sim.SettlementSeconds);
            Assert.AreEqual(6, sim.GetTotalStock("sea_salt"));
            Assert.IsNotNull(sim.PlaceBuildingImmediate("house", 24, 24, BuildingState.Active));
            Assert.IsFalse(sim.TryInvite("unknown", out _));
            Assert.AreEqual(0, sim.SettlementSeconds);
            Assert.AreEqual(6, sim.GetTotalStock("wild_herb"));
            Assert.IsTrue(sim.TryInvite("ebifly", out var reason), reason);
            Assert.AreEqual(11, sim.GetCurrentSoftPopCap());
            Assert.AreEqual(1, sim.Factory.Queue.Count);
            Assert.AreEqual(4, sim.GetTotalStock("sea_salt"));
            Assert.AreEqual(4, sim.GetTotalStock("wild_herb"));
            var loaded = new SimulationEngine(_config, useStagePace: true);
            loaded.RestoreFromSaveData(sim.CaptureSaveData());
            Assert.AreEqual(11, loaded.GetCurrentSoftPopCap());
            loaded.SetPopulationForBenchmark(11);
            Assert.IsFalse(loaded.TryInvite("ebifly", out reason));
            StringAssert.Contains("食堂", reason);
            Assert.AreEqual(4, loaded.GetTotalStock("sea_salt"));
        }

        [TestCase(WaterwayLayer.Underground, true, true)]
        [TestCase(WaterwayLayer.Underground, false, false)]
        [TestCase(WaterwayLayer.Elevated, false, true)]
        public void Village_RoutesPreferFasterBypass(WaterwayLayer layer, bool cargo, bool detour)
        {
            var sim = new SimulationEngine(_config);
            var path = new List<Vector2Int>();
            for (int x = 20; x <= 36; x++)
            {
                sim.Map.SetTerrain(x, 17, TerrainType.Grass);
                sim.Map.SetTerrain(x, 18, TerrainType.Grass);
                sim.Map.SetWaterway(x, 17, layer, true);
                sim.Map.SetWaterway(x, 18, WaterwayLayer.Surface, true);
            }
            Assert.IsTrue(sim.Pathfinder.FindPath(new Vector2Int(20, 18), new Vector2Int(36, 18), path, carrying: cargo));
            Assert.AreEqual(detour, path.Contains(new Vector2Int(28, 17)));
        }

        [Test]
        public void Village_GateFlowInvalidatesCachedRoute()
        {
            var sim = new SimulationEngine(_config);
            var path = new List<Vector2Int>();
            var start = new Vector2Int(20, 18);
            var end = new Vector2Int(26, 18);
            for (int x = 20; x <= 26; x++)
            {
                sim.Map.SetTerrain(x, 17, TerrainType.Grass);
                sim.Map.SetTerrain(x, 18, TerrainType.Grass);
                sim.Map.SetWaterway(x, 17, WaterwayLayer.Elevated, true);
                sim.Map.SetWaterway(x, 18, WaterwayLayer.Surface, true);
            }
            Assert.IsTrue(sim.Pathfinder.FindPath(start, end, path));
            Assert.AreEqual(7, path.Count);
            for (int x = 20; x < 26; x++)
            {
                sim.Map.Waterways.SetGate(x, 17, WaterwayLayer.Elevated, true);
                sim.Map.Waterways.SetFlowDirection(x, 17, 1, 0, WaterwayLayer.Elevated);
            }
            Assert.IsTrue(sim.Pathfinder.FindPath(start, end, path));
            Assert.Contains(new Vector2Int(23, 17), path);
            for (int x = 20; x < 26; x++)
                sim.Map.Waterways.SetFlowDirection(x, 17, -1, 0, WaterwayLayer.Elevated);
            Assert.IsTrue(sim.Pathfinder.FindPath(start, end, path));
            Assert.AreEqual(7, path.Count);
        }

        [Test]
        public void OfflineMacro_SettlesReservedAndCarriedMaterialsOnce()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.BeginOfflineProgress(3600);
            // Stop after the first 1800 seconds and 30-second sample, before the first macro chunk.
            Assert.IsFalse(sim.StepOfflineProgress(18000 + 60));
            var site = sim.PlaceBuildingImmediate("house", 31, 28, BuildingState.UnderConstruction);
            var wh = sim.Buildings.Find(b => b.DefId == "warehouse");
            var pickup = sim.Shrimp[0];
            var carrier = sim.Shrimp[1];
            int before = wh.GetStored("lumber");
            int consumed = sim.FlowStats["lumber"].Consumed;
            Assert.AreEqual(3, wh.RemoveStored("lumber", 3));
            carrier.ActivityState = ShrimpActivityState.MovingToDeliver;
            carrier.TargetBuildingId = site.InstanceId;
            carrier.CarriedResourceId = "lumber";
            carrier.CarriedAmount = 3;
            Assert.IsTrue(sim.Reservations.TryReserveStock(wh.InstanceId, "lumber", pickup.Id, 3, wh.GetStored("lumber")));
            pickup.ActivityState = ShrimpActivityState.MovingToPickup;
            pickup.TargetBuildingId = wh.InstanceId;
            pickup.PendingAmount = site.InstanceId;
            pickup.PendingResourceId = "lumber";

            Assert.IsFalse(sim.StepOfflineProgress(1));
            Assert.AreEqual(BuildingState.Active, site.State);
            Assert.AreEqual(6, site.GetDelivered("lumber"));
            Assert.AreEqual(before - 6, wh.GetStored("lumber"));
            Assert.AreEqual(consumed + 6, sim.FlowStats["lumber"].Consumed);
            Assert.AreEqual(0, sim.Reservations.GetReservedStock(wh.InstanceId, "lumber"));
            Assert.IsFalse(carrier.IsCarrying);
            Assert.AreEqual(ShrimpActivityState.Idle, pickup.ActivityState);
        }

        [Test]
        public void Construction_ReservesStoneWhileLastLumberIsInTransit()
        {
            var sim = new SimulationEngine(_config, 1001);
            var site = sim.PlaceBuildingImmediate("factory", 24, 24, BuildingState.UnderConstruction);
            Assert.IsNotNull(site);
            site.AddDelivered("lumber", 15);
            foreach (var sh in sim.Shrimp)
            {
                sh.IdleWaitTimer = 0;
                sh.AssignedJob = JobType.Build;
            }
            sim.Tick(0.1f);
            var wh = sim.Buildings.Find(b => b.DefId == "warehouse");
            Assert.AreEqual(1, sim.Reservations.GetReservedStock(wh.InstanceId, "lumber"));
            Assert.Greater(sim.Reservations.GetReservedStock(wh.InstanceId, "raw_stone"), 0);
            Assert.AreEqual(0f, site.BuildProgress);
        }

        [Test]
        public void Factory_PausePreservesQueueAndRejectsNewOrders()
        {
            var sim = new SimulationEngine(_config, 1001);
            var factory = sim.Factory.FindBestActiveFactory(sim);
            Assert.IsTrue(sim.Factory.TryEnqueueShrimpAutoFactory(sim, "ebifly", out var error), error);
            sim.Factory.Tick(sim, 1f);
            var order = sim.Factory.Queue[0];
            float elapsed = order.ProgressSec;
            Assert.AreEqual(1, sim.CountActiveBuildingsByDef("factory"));
            sim.SetBuildingEnabled(null, false);
            sim.SetBuildingEnabled(factory, false);
            Assert.AreEqual(0, sim.CountActiveBuildingsByDef("factory"));
            Assert.IsNull(sim.Factory.FindBestActiveFactory(sim));
            Assert.IsFalse(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "ebifly", out _));
            sim.Factory.Tick(sim, order.DurationSec);
            Assert.AreEqual(elapsed, order.ProgressSec);
            Assert.AreEqual(1, sim.Factory.Queue.Count);
            sim.SetBuildingEnabled(factory, true);
            Assert.AreEqual(1, sim.CountActiveBuildingsByDef("factory"));
            sim.Factory.Tick(sim, order.DurationSec - elapsed);
            Assert.AreEqual(1, sim.Factory.TotalProducedCount);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CoastalPort_OpensInEitherConstructionOrder(bool canalFirst)
        {
            var sim = new SimulationEngine(_config, 1001);
            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "explorer_ebi", out var err), err);
            Assert.IsTrue(sim.TryPlacePlannedBuilding("expedition_port", 31, 4, out var port, out err), err);
            void ExtendCanal()
            {
                for (int y = 4; y >= 1; y--)
                    Assert.IsTrue(sim.TryPlaceWaterway(33, y, WaterwayLayer.Surface, out var reason), reason);
            }
            if (canalFirst) ExtendCanal();
            for (int i = 0; i < 18000 && port.State != BuildingState.Active; i++) sim.Tick(0.1f);
            Assert.AreEqual(BuildingState.Active, port.State);
            if (!canalFirst) ExtendCanal();
            for (int i = 0; i < 20; i++) sim.Tick(0.1f);
            var explorer = sim.Shrimp.Find(a => a.SpeciesId == "explorer_ebi");
            Assert.IsNotNull(explorer);
            Assert.IsTrue(sim.WaterFlow.ConnectedEdges.Contains(ExpeditionDirection.North));
            sim.SetBuildingEnabled(port, false);
            Assert.IsFalse(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id,
                ExpeditionDirection.North, ExpeditionScale.Short, out _));
            sim.SetBuildingEnabled(port, true);
            // y=4 is already coastal. Remove the segment touching the port.
            Assert.IsTrue(sim.TryRemoveWaterway(33, 4, WaterwayLayer.Surface));
            Assert.IsFalse(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id,
                ExpeditionDirection.North, ExpeditionScale.Short, out _));
            Assert.IsTrue(sim.TryPlaceWaterway(33, 4, WaterwayLayer.Surface, out err), err);
            Assert.IsTrue(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id,
                ExpeditionDirection.North, ExpeditionScale.Short, out err), err);
            for (int i = 0; i < 3100; i++) sim.Tick(0.1f);
            Assert.AreEqual(1, sim.Expeditions.CompletedExpeditionsCount);
            Assert.Greater(sim.GetTotalStock("sea_salt"), 0);
            Assert.AreEqual(0, sim.GetTotalStock("wild_herb"));
        }

        [Test]
        public void DefaultMap_CoastalExpedition_NoTerrainCheats_RequiresContinuousPortConnection()
        {
            // Zero SetTerrain calls: verify coastal expedition opens on the unmodified default 64x64 map!
            var sim = new SimulationEngine(_config, 1001);
            int portX = -1, portY = -1;
            for (int y = 6; y <= 14 && portX < 0; y++)
            {
                for (int x = 28; x <= 35; x++)
                {
                    if (sim.Map.CanPlaceBuilding(x, y, 2, 2))
                    {
                        portX = x;
                        portY = y;
                        break;
                    }
                }
            }
            Assert.Greater(portX, 0, "Default map must offer a natural 2x2 shoreline pad for expedition_port.");
            var port = sim.PlaceBuildingImmediate("expedition_port", portX, portY, BuildingState.Active);
            Assert.IsNotNull(port);

            var explorer = sim.CreateShrimp("explorer_ebi", new Vector2(portX, portY + 2));
            sim.WaterFlow.ForceEvaluate(sim);
            Assert.AreEqual(0, sim.WaterFlow.ConnectedEdges.Count);
            Assert.IsFalse(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id, ExpeditionDirection.North, ExpeditionScale.Short, out _));

            // Connect from port west/east into x=32 North coastal landing approach and out to North coastal border (y=0..5)
            int minX = Mathf.Min(32, portX - 1);
            int maxX = Mathf.Max(32, portX - 1);
            for (int x = minX; x <= maxX; x++)
            {
                if (!sim.Map.GetTile(x, portY).HasBuilding && !sim.Map.Waterways.HasWaterway(x, portY, WaterwayLayer.Surface))
                {
                    Assert.IsTrue(sim.Map.CanPlaceWaterway(x, portY, WaterwayLayer.Surface), $"Expected walkable tile ({x},{portY}) to accept waterway.");
                    sim.Map.SetWaterway(x, portY, WaterwayLayer.Surface, true);
                }
            }
            for (int y = portY; y >= 1; y--)
            {
                if (!sim.Map.Waterways.HasWaterway(32, y, WaterwayLayer.Surface))
                {
                    Assert.IsTrue(sim.Map.CanPlaceWaterway(32, y, WaterwayLayer.Surface),
                        $"Default map coastal approach at (32,{y}) must allow waterway placement without SetTerrain cheats.");
                    sim.Map.SetWaterway(32, y, WaterwayLayer.Surface, true);
                }
            }
            sim.WaterFlow.ForceEvaluate(sim);

            Assert.IsTrue(sim.WaterFlow.ConnectedEdges.Contains(ExpeditionDirection.North),
                "Continuous canal from expedition_port through default coastal landing to North water edge must open North route.");

            // Test ResourceFocus + AutoRedispatch + History
            int crystalBefore = sim.GetTotalStock("life_crystal");
            Assert.IsTrue(sim.Expeditions.TryDispatchExpedition(sim, explorer.Id, ExpeditionDirection.North, ExpeditionScale.Short, "crystal", true, out string err), err);
            for (int i = 0; i < 610; i++) sim.Tick(0.5f);

            Assert.AreEqual(1, sim.Expeditions.CompletedExpeditionsCount);
            Assert.AreEqual(1, sim.Expeditions.History.Count);
            Assert.Greater(sim.GetTotalStock("life_crystal"), crystalBefore);
            Assert.AreEqual(1, sim.Expeditions.ActiveExpeditions.Count, "AutoRedispatch should launch next expedition automatically.");
        }

        [Test]
        public void HighPop_AutoPurifier_PreventsPop42WaterDeadlock()
        {
            var sim = new SimulationEngine(_config, 1001);
            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "mama_ebi", out _));

            // Advance naturally via offline macro+tick progression for 90 minutes (5400s) with ZERO manual intervention
            sim.ApplyOfflineProgress(5400.0);

            bool hasPurifier = sim.Buildings.Exists(b => b.DefId == "water_purifier" && b.State == BuildingState.Active);
            Assert.IsTrue(hasPurifier, $"Commander must build canal-adjacent water_purifier automatically to avoid pop-42 deadlock (pop={sim.Shrimp.Count}, qual={sim.WaterFlow.AverageWaterQuality:F1}%).");
            Assert.GreaterOrEqual(sim.WaterFlow.AverageWaterQuality, 55f,
                $"Auto-built water_purifier must keep water quality >= 55% (got {sim.WaterFlow.AverageWaterQuality:F1}%).");
            Assert.GreaterOrEqual(sim.Shrimp.Count, 45,
                $"Colony should progress cleanly past the old 42-shrimp water deadlock (got {sim.Shrimp.Count}).");
        }

        [Test]
        public void SaveLoad_PreservesWaterQualityAndTemp_PreventsReloadCheese()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.Map.Waterways.SetWaterProperties(32, 30, 15f, 80f, true, false, 1.15f, WaterwayLayer.Surface);
            sim.WaterFlow.RestoreDerivedState(sim);
            float avgBefore = sim.WaterFlow.AverageWaterQuality;
            Assert.Less(avgBefore, 83f);

            string tmp = Path.Combine(Path.GetTempPath(), $"ebihakoniwa_water_{System.Guid.NewGuid():N}.json");
            try
            {
                Assert.IsTrue(SaveManager.SaveAtomic(sim, tmp));
                var loaded = new SimulationEngine(_config, 999);
                Assert.IsTrue(SaveManager.TryLoadWithStatus(loaded, tmp, out _, out _));

                var cell = loaded.Map.Waterways.GetCell(32, 30, WaterwayLayer.Surface);
                Assert.AreEqual(15f, cell.WaterQuality, 0.05f, "WaterQuality must persist across Save/Load without resetting to 85%.");
                Assert.AreEqual(80f, cell.WaterTemp, 0.05f, "WaterTemp must persist across Save/Load without resetting to 50.");
                Assert.IsTrue(cell.HasMist);
                Assert.AreEqual(avgBefore, loaded.WaterFlow.AverageWaterQuality, 0.05f);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        [Test]
        public void NaturalPlay_GrowsFromStarterTo100Shrimp_HealthyEcosystem()
        {
            var sim = new SimulationEngine(_config, 1001);
            var factory = sim.Buildings.Find(b => b.DefId == "factory");
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "commander_ebi", out _));
            Assert.IsTrue(sim.Factory.TryEnqueueShrimp(sim, factory.InstanceId, "mama_ebi", out _));

            // Phase 1: Natural starter growth through Stage 1 + initial rank (~65 min)
            sim.ApplyOfflineProgress(3900.0);
            Assert.IsTrue(sim.IsStageCleared);

            // Use the same construction and canal commands as the player.
            void TryPlanNear(string defId, int cx, int cy)
            {
                for (int r = 1; r <= 12; r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (sim.TryPlacePlannedBuilding(defId, cx + dx, cy + dy, out _, out _))
                                return;
                Assert.Fail($"No build site for {defId}");
            }
            TryPlanNear("decor_lantern", 32, 27);
            TryPlanNear("decor_flowerbed", 34, 27);
            TryPlanNear("decor_statue", 31, 27);
            TryPlanNear("bathhouse", 26, 29);
            TryPlanNear("cold_bath", 29, 29);
            TryPlanNear("waterwheel", 32, 31);
            TryPlanNear("waste_station", 26, 33);
            TryPlanNear("compost_works", 28, 34);
            TryPlanNear("water_purifier", 33, 30);
            TryPlanNear("factory", 24, 29);

            // Extend the existing network where terrain permits. Discoveries must come from simulation.
            void Extend(int x, int y)
            {
                if (sim.Map.CanPlaceWaterway(x, y, WaterwayLayer.Surface))
                    Assert.IsTrue(sim.TryPlaceWaterway(x, y, WaterwayLayer.Surface, out var error), error);
            }
            for (int x = 26; x <= 29; x++)
            {
                Extend(x, 24);
                Extend(x, 26);
            }
            Extend(26, 25);
            Extend(29, 25);

            sim.ApplyOfflineProgress(86400.0);
            if (sim.Shrimp.Count < 100)
                sim.ApplyOfflineProgress(86400.0);

            Debug.Log($"[NATURAL100] pop={sim.Shrimp.Count}/{sim.GetCurrentSoftPopCap()} bldgs={sim.Buildings.Count} codex={sim.Ecosystem.DiscoveredCodex.Count} qual={sim.WaterFlow.AverageWaterQuality:F1}% sat={sim.AverageSatisfaction:F1}% imm={sim.ImmobilizedCount}");
            Assert.AreEqual(100, sim.Shrimp.Count, $"Natural play colony should reach 100 shrimp cleanly (got {sim.Shrimp.Count}, cap={sim.GetCurrentSoftPopCap()}, mama='{sim.Automation.LastMamaNote}').");
            Assert.AreEqual(0, sim.ImmobilizedCount);
            Assert.GreaterOrEqual(sim.WaterFlow.AverageWaterQuality, 55f);
            Assert.GreaterOrEqual(sim.AverageSatisfaction, 75f);
            // Resume normal work after the offline catch-up, then leave the same village for another day.
            for (int i = 0; i < 6000; i++) sim.Tick(0.1f);
            Assert.AreEqual(0, sim.ImmobilizedCount);
            Assert.GreaterOrEqual(sim.AverageSatisfaction, 75f);
            sim.ApplyOfflineProgress(86400);
            Debug.Log($"[SUSTAIN100] pop={sim.Shrimp.Count} sat={sim.AverageSatisfaction:F1} water={sim.WaterFlow.AverageWaterQuality:F1} imm={sim.ImmobilizedCount}");
            Assert.AreEqual(100, sim.Shrimp.Count);
            Assert.AreEqual(0, sim.ImmobilizedCount);
            Assert.GreaterOrEqual(sim.WaterFlow.AverageWaterQuality, 55f);
            Assert.GreaterOrEqual(sim.AverageSatisfaction, 75f);
        }

        [Test]
        public void MamaReadiness_GatesHighPopGrowthOnWaterQualityAndWaste()
        {
            var sim = new SimulationEngine(_config, 1001);
            for (int i = 0; i < 40; i++)
                sim.CreateShrimp("ebifly", new Vector2(30f + (i % 4), 31f));
            for (int h = 0; h < 9; h++)
                sim.PlaceBuildingImmediate("house", 25 + h, 25, BuildingState.Active);

            // Simulate high colony waste > 75 -> Mama pauses expansion
            sim.Ecosystem.ColonyWaste = 82f;
            Assert.IsFalse(sim.Ecosystem.EvaluateMamaReadiness(sim, out string reason));
            StringAssert.Contains("衛生", reason);

            // Clean waste & ensure high water quality + satisfaction -> ready again
            sim.Ecosystem.ColonyWaste = 10f;
            sim.WaterFlow.ForceEvaluate(sim);
            for (int i = 0; i < sim.Shrimp.Count; i++) sim.Shrimp[i].Dissatisfaction = 5f;
            sim.Tick(0.1f);
            Assert.IsTrue(sim.Ecosystem.EvaluateMamaReadiness(sim, out string okMsg), okMsg);
        }

        [Test]
        public void EcosystemSoftPopCap_ExpandsUpTo100WithDiscoveriesAndRanks()
        {
            var sim = new SimulationEngine(_config, 1001);
            Assert.AreEqual(40, sim.GetCurrentSoftPopCap());
            sim.ClaimedColonyMilestones.Add("rank_canal_town");
            sim.ClaimedColonyMilestones.Add("rank_harmony_village");
            Assert.AreEqual(60, sim.GetCurrentSoftPopCap());

            for (int i = 0; i < 8; i++)
                sim.Ecosystem.UnlockDiscovery(sim, EcosystemDiscoverySystem.CodexCatalog[i].Id);

            Assert.AreEqual(100, sim.GetCurrentSoftPopCap(),
                "Post-clear ranks + 8 codex discoveries must expand autonomous soft cap to 100.");
        }

        [Test]
        public void VillageDrama_DesirePathFormsFromTrafficAndAllowsBuilding()
        {
            var sim = new SimulationEngine(_config, 1001);
            sim.Map.SetTerrain(30, 25, TerrainType.Grass);
            for (int i = 0; i < sim.Shrimp.Count; i++)
            {
                sim.Shrimp[i].GridPos = i == 0 ? new Vector2(30, 25) : new Vector2(31, 31);
                sim.Shrimp[i].ActivityState = ShrimpActivityState.Idle;
                sim.Shrimp[i].Motion = ShrimpMotion.Idle;
                sim.Shrimp[i].IdleWaitTimer = 999f;
                sim.Shrimp[i].Hunger = 0f;
                sim.Shrimp[i].Fatigue = 0f;
            }
            for (int t = 0; t < 120; t++)
                sim.Tick(0.1f);

            Assert.AreEqual(0f, sim.Map.Waterways.GetOffRoadHeat(30, 25), 0.001f);
            Assert.AreEqual(0, sim.Map.Waterways.GetOffRoadFootsteps(30, 25));
            Assert.IsFalse(sim.TryFormDesirePathNow(), "Standing idle must not wear a desire path.");

            sim.Map.Waterways.RecordOffRoadFootstep(30, 25, 8);
            Assert.IsTrue(sim.TryFormDesirePathNow());
            Assert.AreEqual(TerrainType.Road, sim.Map.GetTile(30, 25).Terrain);
            Assert.AreEqual(1, sim.NaturalPathsFormedCount);
            Assert.IsTrue(sim.Map.CanPlaceBuilding(30, 25, 1, 1),
                "Natural desire path tiles (Road) must remain buildable for future expansion.");
        }

        [Test]
        public void VillageDrama_ShrimpTrainIsOrderIndependentAndIgnoresSleeping()
        {
            var sim = new SimulationEngine(_config, 1001);
            for (int x = 26; x <= 30; x++)
            {
                sim.Map.SetTerrain(x, 25, TerrainType.Grass);
                sim.Map.SetWaterway(x, 25, WaterwayLayer.Surface, true);
            }
            for (int x = 26; x <= 27; x++)
            {
                sim.Map.SetTerrain(x, 27, TerrainType.Grass);
                sim.Map.SetWaterway(x, 27, WaterwayLayer.Surface, true);
            }

            // Order [left, right, center] reproduced the old single-pass neighbor exclusion bug.
            var left = sim.Shrimp[0];
            var right = sim.Shrimp[1];
            var center = sim.Shrimp[2];
            left.GridPos = new Vector2(26, 25);
            right.GridPos = new Vector2(28, 25);
            center.GridPos = new Vector2(27, 25);
            foreach (var sh in new[] { left, right, center })
            {
                sh.ActivityState = ShrimpActivityState.Wandering;
                sh.Motion = ShrimpMotion.Walk;
                sh.Path.Clear();
                sh.Path.Add(new Vector2Int(30, 25));
                sh.PathIndex = 0;
            }

            var sleeperA = sim.CreateShrimp("ebifly", new Vector2(26, 27));
            var sleeperB = sim.CreateShrimp("ebifly", new Vector2(27, 27));
            foreach (var sl in new[] { sleeperA, sleeperB })
            {
                sl.ActivityState = ShrimpActivityState.Sleeping;
                sl.Motion = ShrimpMotion.Sleep;
                sl.ActionTimer = 10f;
            }

            sim.Tick(0.1f);

            Assert.IsTrue(left.IsInShrimpTrain);
            Assert.IsTrue(center.IsInShrimpTrain);
            Assert.IsTrue(right.IsInShrimpTrain);
            Assert.IsFalse(sleeperA.IsInShrimpTrain);
            Assert.IsFalse(sleeperB.IsInShrimpTrain);
        }

        [Test]
        public void VillageDrama_StandardGrowthSeasonCyclesWeeklyOverMonth()
        {
            var sim = new SimulationEngine(_config, 1001, useStagePace: true);
            Assert.IsTrue(sim.StandardGrowth);
            var d = sim.CaptureSaveData();

            d.villageSeconds = 0.0; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Spring, sim.CurrentSeason);
            d.villageSeconds = 7.0 * 86400.0; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Summer, sim.CurrentSeason);
            d.villageSeconds = 14.0 * 86400.0; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Autumn, sim.CurrentSeason);
            d.villageSeconds = 21.0 * 86400.0; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Winter, sim.CurrentSeason);
            d.villageSeconds = 28.0 * 86400.0; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Spring, sim.CurrentSeason);
        }

        [Test]
        public void VillageDrama_CloseFriendMigratesToPartnersHouse()
        {
            var sim = new SimulationEngine(_config, 1001);
            var h1 = sim.Buildings.Find(b => b.DefId == "house");
            var h2 = sim.PlaceBuildingImmediate("house", 24, 24, BuildingState.Active);
            Assert.IsNotNull(h1);
            Assert.IsNotNull(h2);

            var s1 = sim.Shrimp[0];
            var s2 = sim.Shrimp[1];
            s1.HomeBuildingId = h1.InstanceId;
            s2.HomeBuildingId = h2.InstanceId;
            s1.AddAffinity(s2.Id, ShrimpAgent.CloseFriendThreshold + 5);
            s2.AddAffinity(s1.Id, ShrimpAgent.CloseFriendThreshold + 5);

            Assert.IsTrue(sim.TryMigrateCloseFriendNow());
            Assert.AreEqual(s2.HomeBuildingId, s1.HomeBuildingId);
            Assert.AreEqual(1, sim.FriendMovesCount);

            var reloaded = new SimulationEngine(_config, 1001);
            reloaded.RestoreFromSaveData(sim.CaptureSaveData());
            Assert.AreEqual(1, reloaded.FriendMovesCount);
        }

        [Test]
        public void VillageDrama_ShrimpTrainDetectsCanalBuddyAndBoostsSpeed()
        {
            var sim = new SimulationEngine(_config, 1001);
            for (int x = 26; x <= 30; x++)
            {
                sim.Map.SetTerrain(x, 25, TerrainType.Grass);
                sim.Map.SetWaterway(x, 25, WaterwayLayer.Surface, true);
            }

            var s0 = sim.Shrimp[0];
            var s1 = sim.Shrimp[1];
            s0.GridPos = new Vector2(26, 25);
            s0.ActivityState = ShrimpActivityState.Wandering;
            s0.Motion = ShrimpMotion.Walk;
            s0.Path.Clear();
            s0.Path.Add(new Vector2Int(30, 25));
            s0.PathIndex = 0;

            float soloSpeed = sim.GetEffectiveMoveSpeed(s0);

            s1.GridPos = new Vector2(27, 25);
            s1.ActivityState = ShrimpActivityState.Wandering;
            s1.Motion = ShrimpMotion.Walk;
            s1.Path.Clear();
            s1.Path.Add(new Vector2Int(30, 25));
            s1.PathIndex = 0;

            sim.Tick(0.1f);

            Assert.IsTrue(s0.IsInShrimpTrain);
            Assert.IsTrue(s1.IsInShrimpTrain);
            Assert.Greater(sim.GetEffectiveMoveSpeed(s0), soloSpeed * 1.08f);
            Assert.GreaterOrEqual(sim.ShrimpTrainsFormedCount, 1);
        }

        [Test]
        public void VillageDrama_SeasonsCozyEventsAndSpotlightPersist()
        {
            var sim = new SimulationEngine(_config, 1001);
            var d = sim.CaptureSaveData();
            d.day = 1; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Spring, sim.CurrentSeason);
            d.day = 8; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Summer, sim.CurrentSeason);
            d.day = 15; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Autumn, sim.CurrentSeason);
            d.day = 22; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Winter, sim.CurrentSeason);
            d.day = 29; sim.RestoreFromSaveData(d); Assert.AreEqual(SeasonKind.Spring, sim.CurrentSeason);

            sim.TriggerCozyVillageEvent();
            Assert.AreEqual(1, sim.DriftBottlesFoundCount);
            Assert.IsFalse(string.IsNullOrEmpty(sim.ActiveEventHeadline));
            Assert.Greater(sim.ActiveEventTimer, 0f);
            Assert.IsFalse(string.IsNullOrEmpty(sim.ActiveEventKind));
            Assert.GreaterOrEqual(sim.PickNextSpotlightShrimpId(-1), 0);

            var reloaded = new SimulationEngine(_config, 1001);
            reloaded.RestoreFromSaveData(sim.CaptureSaveData());
            Assert.AreEqual(sim.DriftBottlesFoundCount, reloaded.DriftBottlesFoundCount);
            Assert.AreEqual(sim.ActiveEventKind, reloaded.ActiveEventKind);
            Assert.AreEqual(sim.ActiveEventHeadline, reloaded.ActiveEventHeadline);
            Assert.AreEqual(sim.ActiveEventTimer, reloaded.ActiveEventTimer, 0.01f);
        }

        [Test]
        public void Dock_MessagesSwitchLanguagesAndKeepEventAfterReload()
        {
            var sim = new SimulationEngine(_config,1001,true);
            sim.TriggerCozyVillageEvent();
            sim.RestoreFromSaveData(sim.CaptureSaveData());
            bool original = VillageStrings.English;
            try
            {
                VillageStrings.SetLanguage(true);
                StringAssert.Contains("shrimp", DockMessages.Summary(sim));
                sim.SimSpeed = 0;
                StringAssert.EndsWith("Paused", DockMessages.Summary(sim,true));
                StringAssert.Contains("bottle", DockMessages.Highlight(sim));
                string followed = DockMessages.Highlight(sim,sim.Shrimp[0].Id);
                StringAssert.Contains("Happy", followed);
                StringAssert.DoesNotMatch(@"[ぁ-ヿ一-鿿]", followed);
                VillageStrings.SetLanguage(false);
                StringAssert.Contains("漂流瓶", DockMessages.Highlight(sim));
                StringAssert.Contains("体", DockMessages.Summary(sim));
            }
            finally { VillageStrings.SetLanguage(original); }
        }

        [Test]
        public void Pathfinder_UnreachableGoalExitsEarly()
        {
            var map = new WorldMap(64, 64, 1001);
            var pf = new Pathfinder(map);
            for (int y = 34; y <= 36; y++)
                for (int x = 34; x <= 36; x++)
                    map.SetTerrain(x, y, TerrainType.Grass);

            map.SetTerrain(34, 35, TerrainType.Rock, 1);
            map.SetTerrain(36, 35, TerrainType.Rock, 1);
            map.SetTerrain(35, 34, TerrainType.Rock, 1);
            map.SetTerrain(35, 36, TerrainType.Rock, 1);

            pf.BeginTick();
            var path = new List<Vector2Int>();
            Assert.IsFalse(pf.FindPath(new Vector2Int(30, 30), new Vector2Int(35, 35), path));
            Assert.AreEqual(0, pf.SearchesThisTick, "Disconnected goals must exit via region check before spending A* budget.");
        }
    }
}
