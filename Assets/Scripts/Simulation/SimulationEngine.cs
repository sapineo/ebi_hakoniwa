using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public class OfflineProgressSummary
    {
        public double ElapsedRealSeconds;
        public float SimulatedSeconds;
        public int ShrimpBorn;
        public int BuildingsCompleted;
        public int WaterwaysBuilt;
        public bool StageClearedDuringOffline;
    }

    /// <summary>
    /// Core colony simulation engine decoupled from Unity MonoBehaviours and rendering.
    /// </summary>
    public partial class SimulationEngine
    {
        private readonly GameConfigDatabase _baseConfig;
        public GameConfigDatabase Config { get; private set; }
        public StageDef CurrentStage { get; private set; }
        public WorldMap Map { get; private set; }
        public Pathfinder Pathfinder { get; private set; }
        public readonly ReservationSystem Reservations = new ReservationSystem();
        public readonly FactorySystem Factory = new FactorySystem();
        public readonly UpgradeTreeSystem Upgrades = new UpgradeTreeSystem();
        public readonly AutomationSystem Automation = new AutomationSystem();
        public readonly WaterFlowSystem WaterFlow = new WaterFlowSystem();
        public readonly EcosystemDiscoverySystem Ecosystem = new EcosystemDiscoverySystem();
        public readonly ExpeditionSystem Expeditions = new ExpeditionSystem();
        public AutomationPolicy Policy { get; set; } = new AutomationPolicy();
        public readonly SimDebugSettings DebugSettings = new SimDebugSettings();

        public readonly List<BuildingInstance> Buildings = new List<BuildingInstance>();
        public readonly List<ShrimpAgent> Shrimp = new List<ShrimpAgent>();
        public readonly Dictionary<string, ResourceFlowRecord> FlowStats = new Dictionary<string, ResourceFlowRecord>();
        public readonly List<string> EventLog = new List<string>();

        private readonly Dictionary<int, BuildingInstance> _buildingById = new Dictionary<int, BuildingInstance>();
        private readonly Dictionary<int, ShrimpAgent> _shrimpById = new Dictionary<int, ShrimpAgent>();
        private uint _rngState = 2026u;

        private int NextRngRange(int minInclusive, int maxExclusive)
        {
            uint x = _rngState == 0u ? 2026u : _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            int span = maxExclusive - minInclusive;
            return minInclusive + (int)(x % (uint)span);
        }

        public float TotalSimSeconds { get; private set; }
        public int Day { get; private set; } = 1;
        public float TimeOfDay { get; private set; } = 0.25f; // 0..1 (0.25 = morning)
        public float SimSpeed { get; set; } = 1.0f;

        public float AverageSatisfaction { get; private set; } = 85f;
        public int ImmobilizedCount { get; private set; }
        public float ClearHoldProgressSec { get; private set; }
        public bool IsStageCleared { get; private set; }
        public float ClearedAtSimSeconds { get; private set; }
        public int WaterwayVersion { get; private set; } = 1;
        public int BuildingLayoutVersion { get; private set; } = 1;
        private int _indexVersion = -1;
        private readonly Dictionary<string, int> _activeCounts = new Dictionary<string, int>();
        private readonly List<BuildingInstance> _activeWarehouses = new List<BuildingInstance>();
        private int _decorCount;
        public OfflineProgressSummary LastOfflineSummary { get; private set; }
        public readonly HashSet<string> ClaimedColonyMilestones = new HashSet<string>();
        private bool _hasActiveWasteInfra;
        private bool _hasActiveBathhouse;
        private bool _hasActiveColdBath;
        private bool _hasActiveClinic;

        public static readonly ColonyMilestoneDef[] PostClearMilestones =
        {
            new ColonyMilestoneDef
            {
                Id = "rank_canal_town",
                Title = "賑わいの水郷",
                Description = "人口35体・満足度85%以上・地上水路40マス達成",
                SoftPopCapBonus = 10
            },
            new ColonyMilestoneDef
            {
                Id = "rank_harmony_village",
                Title = "仲良しコロニー",
                Description = "仲良し5組・装飾3つ以上・満足度90%以上達成",
                SoftPopCapBonus = 10
            },
            new ColonyMilestoneDef
            {
                Id = "rank_shrimp_utopia",
                Title = "えびの理想郷",
                Description = "人口55体・種族強化10個・満足度92%以上達成",
                SoftPopCapBonus = 0
            }
        };

        private OfflineProgressSession _offlineSession;
        public bool IsOfflineProgressRunning => _offlineSession != null && !_offlineSession.Finished;
        public float OfflineProgress01 => _offlineSession != null
            ? Mathf.Clamp01((float)(_offlineSession.Simulated / Math.Max(1.0, _offlineSession.SimTarget)))
            : 1f;

        private sealed class OfflineProgressSession
        {
            public double ElapsedRealSeconds;
            public double SimTarget;
            public double MainTarget;
            public double SettleReserve;
            public double PhaseAEnd;
            public double Simulated;
            public int TotalSteps;
            public int OrigPathBudget;
            public int BeforeShrimp;
            public int BeforeActiveBldgs;
            public int BeforeWw;
            public int BeforeTrips, BeforeFriends, BeforeDiscoveries;
            public string BeforeGarden;
            public bool WasCleared;
            public bool InMacroBlock;
            public int MacroPhase; // 0=idle/PhaseA, 1=Sampling30s, 2=MacroChunks, 3=Settling
            public int SampleTicksLeft;
            public double BlockRemain;
            public float MacroRemain;
            public int MaxMacroChunks;
            public int SettleTicksLeft;
            public Dictionary<string, int> SampleStartProd;
            public Dictionary<string, int> SampleStartCons;
            public Dictionary<string, float> ProdRatesPerSec;
            public bool Finished;
        }

        private int _nextBuildingId = 1;
        private int _nextShrimpId = 1;
        private int _aiStartCursor;

        private static readonly string[] ShrimpNamePool =
        {
            "えびまる", "ぷりお", "ころも", "サクサク", "てんちゃん", "しっぽ",
            "あまえび", "こはく", "ひらり", "もぐもぐ", "ぴょん吉", "うみちゃん",
            "わかば", "あかね", "すみれ", "くるみ", "つばき", "なぎさ"
        };

        public SimulationEngine(GameConfigDatabase config, int mapSeed = 1001, bool useStagePace = false)
        {
            _baseConfig = Config = config ?? throw new ArgumentNullException(nameof(config));
            _useStagePace = useStagePace;
            InitializeNewWorld(mapSeed);
        }

        public void InitializeNewWorld(int mapSeed = 1001, string stageId = null)
        {
            Mission = VillageMission.Free;
            LastHandProcess = -100;
            SelectStage(stageId, mapSeed);
            Map = new WorldMap(CurrentStage.mapWidth > 0 ? CurrentStage.mapWidth : WorldMap.DefaultSize,
                               CurrentStage.mapHeight > 0 ? CurrentStage.mapHeight : WorldMap.DefaultSize,
                               mapSeed);
            Pathfinder = new Pathfinder(Map);
            Reservations.ClearAll();
            Factory.Queue.Clear();
            Factory.NextOrderId = 1;
            Factory.TotalProducedCount = 0;
            Upgrades.ClearAll();
            Automation.ResetStats();
            WaterFlow.Reset();
            Ecosystem.Reset();
            Expeditions.Reset();
            Policy = new AutomationPolicy();
            ResetVillageDrama();

            Buildings.Clear();
            _buildingById.Clear();
            Shrimp.Clear();
            _shrimpById.Clear();
            FlowStats.Clear();
            foreach (var r in Config.ResourceOrder)
                FlowStats[r.id] = new ResourceFlowRecord();
            EventLog.Clear();

            _nextBuildingId = 1;
            _nextShrimpId = 1;
            TotalSimSeconds = 0f;
            VillageSeconds = SettlementSeconds = 0;
            VillageNews = GardenStory = "";
            Day = 1;
            AddEventLog("ころも水郷の村の開拓がはじまりました！");
            TimeOfDay = 0.25f;
            AverageSatisfaction = 85f;
            ImmobilizedCount = 0;
            ClearHoldProgressSec = 0f;
            IsStageCleared = false;
            ClearedAtSimSeconds = 0f;
            ClaimedColonyMilestones.Clear();
            _offlineSession = null;
            _aiStartCursor = 0;
            _rngState = 2026u;
            WaterwayVersion++;
            BuildingLayoutVersion++;

            // Initial buildings on cleared central plaza
            var factory = PlaceBuildingImmediate("factory", 28, 28, BuildingState.Active);
            var warehouse = PlaceBuildingImmediate("warehouse", 33, 28, BuildingState.Active);
            var house = PlaceBuildingImmediate("house", 33, 33, BuildingState.Active);

            if (StandardGrowth)
                PlaceBuildingImmediate("lumbermill", 28, 34, BuildingState.Active);

            // Seed initial warehouse stockpile so initial colony cycle + 1st factory test work cleanly
            if (warehouse != null)
            {
                foreach (var r in Config.ResourceOrder)
                {
                    if (r.initialAmount > 0)
                        warehouse.AddStored(r.id, r.initialAmount);
                }
            }

            // Initial 3 basic shrimp ("ebifly")
            Vector2[] spawns =
            {
                new Vector2(30f, 31f),
                new Vector2(31f, 32f),
                new Vector2(32f, 31f),
            };
            for (int i = 0; i < 3; i++)
            {
                var agent = CreateShrimp("ebifly", spawns[i]);
                if (house != null) agent.HomeBuildingId = house.InstanceId;
                agent.AddMilestoneMemory(1, "origin", "ころも水郷の村へやってきた");
            }
        }

        public BuildingInstance GetBuilding(int id) =>
            _buildingById.TryGetValue(id, out var b) ? b : null;

        public ShrimpAgent GetShrimp(int id) =>
            _shrimpById.TryGetValue(id, out var s) ? s : null;

        public BuildingInstance PlaceBuildingImmediate(string defId, int gx, int gy, BuildingState initialState)
        {
            if (!Config.Buildings.TryGetValue(defId, out var def)) return null;
            if (!Map.CanPlaceBuilding(gx, gy, def.width, def.height)) return null;

            var b = new BuildingInstance
            {
                InstanceId = _nextBuildingId++,
                DefId = defId,
                GridX = gx,
                GridY = gy,
                Width = def.width,
                Height = def.height,
                State = initialState,
                BuildTimeSec = def.buildTimeSec,
                BuildProgress = initialState == BuildingState.Active ? def.buildTimeSec : 0f,
                IsEnabled = true
            };
            Buildings.Add(b);
            _buildingById[b.InstanceId] = b;
            Map.SetBuildingFootprint(gx, gy, def.width, def.height, b.InstanceId);
            BuildingLayoutVersion++;
            return b;
        }

        public bool TryPlacePlannedBuilding(string defId, int gx, int gy, out BuildingInstance created, out string error)
        {
            created = null;
            if (!CanBuild) { error = "上部の資材を押して建築を解放してください"; return false; }
            if (!Config.Buildings.TryGetValue(defId, out var def))
            {
                error = $"未定義の建物IDです: {defId}";
                return false;
            }
            if (!Map.CanPlaceBuilding(gx, gy, def.width, def.height))
            {
                error = "地形・建物の重なりと、搬入口の空きを確認してください。";
                return false;
            }

            created = PlaceBuildingImmediate(defId, gx, gy, BuildingState.Planned);
            error = string.Empty;
            return created != null;
        }

        public bool TryRelocateBuilding(int buildingId, int newGx, int newGy, out string error)
        {
            var b = GetBuilding(buildingId);
            if (b == null)
            {
                error = "指定された建物が見つかりません。";
                return false;
            }
            if (b.State != BuildingState.Active)
            {
                error = "稼働中の建物のみ移設できます。";
                return false;
            }
            if (!Map.CanPlaceBuildingIgnoring(newGx, newGy, b.Width, b.Height, b.InstanceId))
            {
                error = "移設先の地形・建物の重なりと、搬入口の空きを確認してください。";
                return false;
            }
            if (b.GridX == newGx && b.GridY == newGy)
            {
                error = string.Empty;
                return true;
            }

            Map.ClearBuildingFootprint(b.GridX, b.GridY, b.Width, b.Height, b.InstanceId);
            b.GridX = newGx;
            b.GridY = newGy;
            Map.SetBuildingFootprint(b.GridX, b.GridY, b.Width, b.Height, b.InstanceId);
            BuildingLayoutVersion++;
            WaterwayVersion++;

            string bName = Config.Buildings.TryGetValue(b.DefId, out var def) ? def.name : b.DefId;
            AddEventLog($"{bName} を ({newGx},{newGy}) へ移設しました");
            error = string.Empty;
            return true;
        }

        public bool TryDemolishBuilding(int buildingId, out string error, out string refundSummary)
        {
            refundSummary = string.Empty;
            var b = GetBuilding(buildingId);
            if (b == null)
            {
                error = "指定された建物が見つかりません。";
                return false;
            }
            if (b.DefId == "factory" && CountBuildingsByDefAnyState("factory") <= 1)
            {
                error = "最後のえび生産工場は撤去できません。";
                return false;
            }
            if (b.DefId == "warehouse" && CountBuildingsByDefAnyState("warehouse") <= 1)
            {
                error = "最後の倉庫は撤去できません。";
                return false;
            }

            Reservations.ReleaseAllForBuilding(b.InstanceId);
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var s = Shrimp[i];
                if (s.HomeBuildingId == b.InstanceId) s.HomeBuildingId = -1;
                if (s.TargetBuildingId == b.InstanceId) ResetToIdle(s, "施設撤去のため中断");
            }

            // Refund 50% of active cost or 100% of delivered construction materials
            var refunded = new List<string>();
            if (Config.Buildings.TryGetValue(b.DefId, out var def) && def.buildCost != null)
            {
                for (int i = 0; i < def.buildCost.Count; i++)
                {
                    var cost = def.buildCost[i];
                    int amt = b.State == BuildingState.Active
                        ? Math.Max(cost.amount >= 2 ? 1 : 0, cost.amount / 2)
                        : b.GetDelivered(cost.resourceId);
                    if (amt > 0)
                    {
                        AddToWarehouseExcluding(cost.resourceId, amt, b.InstanceId);
                        refunded.Add($"{Config.GetResourceName(cost.resourceId)}+{amt}");
                    }
                }
            }
            if (b.DefId == "warehouse")
            {
                foreach (var kv in b.LocalStorage)
                {
                    if (kv.Value > 0)
                        AddToWarehouseExcluding(kv.Key, kv.Value, b.InstanceId);
                }
            }

            Map.ClearBuildingFootprint(b.GridX, b.GridY, b.Width, b.Height, b.InstanceId);
            _buildingById.Remove(b.InstanceId);
            Buildings.Remove(b);
            AssignHomelessShrimp();
            BuildingLayoutVersion++;
            WaterwayVersion++;

            string bName = def != null ? def.name : b.DefId;
            refundSummary = refunded.Count > 0 ? $"資材返還: {string.Join(", ", refunded)}" : "返還資材なし";
            AddEventLog($"{bName} を撤去しました（{refundSummary}）");
            error = string.Empty;
            return true;
        }

        private int CountBuildingsByDefAnyState(string defId)
        {
            int c = 0;
            for (int i = 0; i < Buildings.Count; i++)
                if (Buildings[i].DefId == defId) c++;
            return c;
        }

        private void AddToWarehouseExcluding(string resourceId, int amount, int excludedBuildingId)
        {
            if (amount <= 0) return;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var w = Buildings[i];
                if (w.InstanceId != excludedBuildingId && w.State == BuildingState.Active && w.DefId == "warehouse")
                {
                    w.AddStored(resourceId, amount);
                    return;
                }
            }
        }

        public WeatherKind CurrentWeather
        {
            get
            {
                int m = Math.Abs(Day) % 7;
                if (m == 3) return WeatherKind.LightRain;
                if (m == 2 || m == 5) return WeatherKind.Breeze;
                if (TimeOfDay < 0.22f || TimeOfDay >= 0.80f) return WeatherKind.Starry;
                return WeatherKind.Sunny;
            }
        }

        public string GetTimeOfDayLabel()
        {
            if (TimeOfDay < 0.20f || TimeOfDay >= 0.80f) return "夜";
            if (TimeOfDay < 0.35f) return "朝";
            if (TimeOfDay < 0.68f) return "昼";
            return "夕";
        }

        public string GetWeatherLabel()
        {
            switch (CurrentWeather)
            {
                case WeatherKind.Breeze: return "そよ風";
                case WeatherKind.LightRain: return "小雨";
                case WeatherKind.Starry: return "星空";
                default: return "晴れ";
            }
        }

        public int GetCurrentSoftPopCap()
        {
            if (StandardGrowth) return SettlementCapacity(out _);
            int cap = CurrentStage != null ? Math.Max(CurrentStage.clearTargetPopulation + 16, 40) : 40;
            for (int i = 0; i < PostClearMilestones.Length; i++)
            {
                if (ClaimedColonyMilestones.Contains(PostClearMilestones[i].Id))
                    cap += PostClearMilestones[i].SoftPopCapBonus;
            }
            if (ClaimedColonyMilestones.Count > 0)
                cap += Math.Min(40, (Ecosystem.DiscoveredCodex.Count / 2) * 10);
            return cap;
        }

        public string GetPopulationCapBreakdownText()
        {
            if (StandardGrowth) return GrowthReport();
            int curCap = GetCurrentSoftPopCap();
            int baseCap = CurrentStage != null ? Math.Max(CurrentStage.clearTargetPopulation + 16, 40) : 40;
            bool rCanal = ClaimedColonyMilestones.Contains("rank_canal_town");
            bool rHarm = ClaimedColonyMilestones.Contains("rank_harmony_village");
            int codexBonus = ClaimedColonyMilestones.Count > 0 ? Math.Min(40, (Ecosystem.DiscoveredCodex.Count / 2) * 10) : 0;

            var sb = new System.Text.StringBuilder();
            sb.Append($"現在自動人口上限: {Shrimp.Count}/{curCap}体 (基本{baseCap}");
            if (rCanal) sb.Append(" +水郷10");
            if (rHarm) sb.Append(" +仲良し10");
            if (codexBonus > 0) sb.Append($" +知恵{codexBonus}");
            sb.AppendLine(")");

            sb.AppendLine($"・[{(rCanal ? "達成" : "未")}] 賑わいの水郷 (+10): 人口35体＆満足度85%＆水路40マス");
            sb.AppendLine($"・[{(rHarm ? "達成" : "未")}] 仲良しコロニー (+10): 仲良しペア5組＆装飾3個");
            if (ClaimedColonyMilestones.Count == 0)
            {
                sb.AppendLine("・知恵ぶくろボーナス (最大+40): 上記ランク1つ達成後に2種類発見ごとに+10");
            }
            else if (codexBonus < 40)
            {
                int nextTarget = ((codexBonus / 10) + 1) * 2;
                sb.AppendLine($"・次の知恵ぶくろ (+10): 発見 {Ecosystem.DiscoveredCodex.Count}/{nextTarget} 種類 (上限最大100)");
            }
            else
            {
                sb.AppendLine("・知恵ぶくろボーナス最大到達 (+40 → 自動上限100体)");
            }

            if (Shrimp.Count >= 42 && !Ecosystem.EvaluateMamaReadiness(this, out string blockReason))
                sb.Append($"・まま増産待機中: {blockReason}");
            else
                sb.Append($"・水質 {WaterFlow.AverageWaterQuality:F0}% / ごみ {Ecosystem.ColonyWaste:F0}%");
            return sb.ToString();
        }

        public bool TrySetWaterwayFlow(int gx, int gy, sbyte dx, sbyte dy, out string error, WaterwayLayer layer = WaterwayLayer.Surface)
        {
            if (!Map.InBounds(gx, gy) || !Map.Waterways.HasWaterway(gx, gy, layer))
            {
                error = "選んだ層に水路があるマスを指定してください。";
                return false;
            }
            Map.Waterways.SetFlowDirection(gx, gy, dx, dy, layer);
            WaterFlow.ForceEvaluate(this);
            WaterwayVersion++;
            error = string.Empty;
            return true;
        }

        public int CountCloseFriendPairs()
        {
            int pairs = 0;
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var a = Shrimp[i];
                for (int j = 0; j < a.Friendships.Count; j++)
                {
                    var f = a.Friendships[j];
                    if (f.PartnerId > a.Id && f.Affinity >= ShrimpAgent.CloseFriendThreshold)
                        pairs++;
                }
            }
            return pairs;
        }

        // Workers query these aggregates repeatedly. Stock itself changes during a tick, so only index warehouses.
        private void RefreshBuildingIndex()
        {
            if (_indexVersion == BuildingLayoutVersion) return;
            _activeCounts.Clear();
            _activeWarehouses.Clear();
            _decorCount = 0;
            RenovatedCount = 0;
            foreach (var b in Buildings)
            {
                if (b.State != BuildingState.Active) continue;
                if (b.DefId == "warehouse") _activeWarehouses.Add(b);
                if (!b.IsEnabled) continue;
                if (b.Renovated)
                {
                    RenovatedCount++;
                    _activeCounts.TryGetValue(b.DefId + "_plus", out int upgraded);
                    _activeCounts[b.DefId + "_plus"] = upgraded + 1;
                }
                _activeCounts.TryGetValue(b.DefId, out int count);
                _activeCounts[b.DefId] = count + 1;
                if (Config.Buildings.TryGetValue(b.DefId, out var def) && def.category == "decor")
                    _decorCount++;
            }
            _indexVersion = BuildingLayoutVersion;
        }

        public int CountActiveDecorations()
        {
            RefreshBuildingIndex();
            return _decorCount;
        }

        public string GetNextColonyGoalSummary()
        {
            if (StandardGrowth && IsStageCleared)
            {
                if (Shrimp.Count < 50) return "次は水郷の街（50体）";
                if (Shrimp.Count < 80) return "次は生活圏の充実（80体）";
                if (Shrimp.Count < 100 || AverageSatisfaction < 85 || ImmobilizedCount > 0) return "次は百えびの理想郷";
                return "百えびの理想郷";
            }
            if (!IsStageCleared && CurrentStage != null)
                return $"目標:{CurrentStage.clearTargetPopulation}体&{CurrentStage.clearTargetSatisfaction:F0}%";

            if (!ClaimedColonyMilestones.Contains("rank_canal_town"))
                return $"次:{Shrimp.Count}/35体&水路{Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface)}/40";
            if (!ClaimedColonyMilestones.Contains("rank_harmony_village"))
                return $"次:仲良し{CountCloseFriendPairs()}/5&装飾{CountActiveDecorations()}/3";
            if (!ClaimedColonyMilestones.Contains("rank_shrimp_utopia"))
                return $"次:{Shrimp.Count}/55体&強化{Upgrades.UnlockedIds.Count}/10";
            return "★理想郷達成!";
        }

        private void SelectStage(string stageId, int seed)
        {
            var stage = ResolveStage(stageId, seed);
            if (CurrentStage == stage) return;
            CurrentStage = stage;
            Config = StandardGrowth ? WorkEconomy(_baseConfig, stage) : _baseConfig;
        }

        private StageDef ResolveStage(string stageId, int fallbackSeed)
        {
            if (!string.IsNullOrEmpty(stageId) && _baseConfig.Stages.TryGetValue(stageId, out var found))
                return found;
            if (_baseConfig.StageOrder != null && _baseConfig.StageOrder.Count > 0)
                return _baseConfig.StageOrder[0];
            return new StageDef { id = "stage1_koromo_canal", name = "Stage 1: ころも水郷の村", mapSeed = fallbackSeed };
        }

        public bool ToggleGate(int x, int y, WaterwayLayer layer, out string message)
        {
            message = "ステージクリア後に水路のあるマスを選んでください";
            if (!IsStageCleared || !Map.Waterways.HasWaterway(x, y, layer)) return false;
            bool add = !Map.Waterways.GetCell(x, y, layer).HasGate;
            if (add && GetTotalStock("raw_stone") < 2)
            {
                message = "水門には原石が2個必要です";
                return false;
            }
            if (add) ConsumeFromColonyStock("raw_stone", 2);
            Map.Waterways.SetGate(x, y, layer, add);
            WaterwayVersion++;
            message = add ? "水門を設置。通行容量が倍になり、順流が加速します" : "水門を撤去しました";
            return true;
        }

        public int WaterwayCost(WaterwayLayer layer) =>
            Math.Max(0, CurrentStage.waterwayCostLumber) + (layer == WaterwayLayer.Surface ? 0 : 2);

        public bool TryPlaceWaterway(int gx, int gy, WaterwayLayer layer, out string error)
        {
            if (layer != WaterwayLayer.Surface && !IsStageCleared)
            {
                error = "高架と地下貨物水路はステージクリアで解放されます";
                return false;
            }
            if (!Map.CanPlaceWaterway(gx, gy, layer))
            {
                error = "ここには水路を設置できません（建物・資源・既存水路と重複）。";
                return false;
            }

            int cost = WaterwayCost(layer);
            if (cost > 0)
            {
                int held = GetTotalStock("lumber");
                if (held < cost)
                {
                    error = $"水路敷設に必要な木材が不足しています ({held}/{cost})";
                    return false;
                }
                ConsumeFromColonyStock("lumber", cost);
            }

            Map.SetWaterway(gx, gy, layer, true);
            WaterwayVersion++;
            error = string.Empty;
            return true;
        }

        public bool TryRemoveWaterway(int gx, int gy, WaterwayLayer layer)
        {
            if (!Map.InBounds(gx, gy) || !Map.Waterways.HasWaterway(gx, gy, layer))
                return false;
            if (layer == WaterwayLayer.Elevated && !Map.GetTile(gx, gy).IsWalkable)
            {
                foreach (var sh in Shrimp)
                {
                    if (Vector2Int.RoundToInt(sh.GridPos) == new Vector2Int(gx, gy)) return false;
                    for (int i = sh.PathIndex; i < sh.Path.Count; i++)
                        if (sh.Path[i].x == gx && sh.Path[i].y == gy) return false;
                }
            }
            Map.SetWaterway(gx, gy, layer, false);
            WaterwayVersion++;
            return true;
        }

        public static (float stamina, float satisfaction, float fatigue, float hunger) CareChanges(ShrimpAgent s)
        {
            return (Mathf.Min(40f, 100f - s.Stamina), Mathf.Min(30f, s.Dissatisfaction),
                -Mathf.Min(25f, s.Fatigue), -Mathf.Min(15f, s.Hunger));
        }

        public void CareForShrimp(int shrimpId)
        {
            var s = GetShrimp(shrimpId);
            if (s == null) return;
            var change = CareChanges(s);
            ResidentCaredFor?.Invoke();
            s.Stamina += change.stamina;
            s.Dissatisfaction -= change.satisfaction;
            s.Fatigue += change.fatigue;
            s.Hunger += change.hunger;
            s.Happiness = s.Satisfaction;
            if (s.IsImmobilized && s.Stamina >= 20f && s.Satisfaction >= 20f)
            {
                s.IsImmobilized = false;
                ResetToIdle(s, "管理者のケアで復活！");
            }
        }

        public void AddEventLog(string entry)
        {
            if (string.IsNullOrWhiteSpace(entry)) return;
            EventLog.Add($"[{DisplayDays}日目] {entry}");
            if (EventLog.Count > 40)
                EventLog.RemoveAt(0);
        }

        public string GetColonyGuidanceHint()
        {
            int housingCap = GetTotalHousingCapacity();
            bool hasCmd = false;
            for (int i = 0; i < Shrimp.Count; i++)
            {
                if (Shrimp[i].SpeciesId == "commander_ebi") { hasCmd = true; break; }
            }

            if (!hasCmd)
            {
                var missing = new List<string>(5);
                if (!HasActiveOrPlanned("lumbermill")) missing.Add("木材加工所");
                if (!HasActiveOrPlanned("farm")) missing.Add("農地");
                if (!HasActiveOrPlanned("mill")) missing.Add("粉ひき小屋");
                if (!HasActiveOrPlanned("waterworks")) missing.Add("水加工施設");
                if (!HasActiveOrPlanned("refinery")) missing.Add("結晶精製所");
                if (missing.Count > 0)
                    return $"自動発展に必要: 「建築」から {string.Join("・", missing)} を建てるか、工場で「指揮官えび」を生産してください。";
            }

            if (StandardGrowth && Shrimp.Count >= 9 && Expeditions.CompletedExpeditionsCount == 0 && !HasActiveOrPlanned("expedition_port"))
                return "海岸の近くに遠征港を建て、地上水路を海へつなぐと改築用の特産品を入手できます。";
            if (Shrimp.Count >= housingCap && !hasCmd)
                return "住居が満杯です。「建築」→「えびの家」を建てると新しいえびを生産できます。";
            if (GetTotalStock("koromo_flour") == 0 && (!HasActiveBuilding("farm") || !HasActiveBuilding("mill")))
                return "現在は野草で生活中です。農地＋粉ひき小屋を建てると満足度が大きく上昇します。";
            if (!IsStageCleared && AverageSatisfaction < CurrentStage.clearTargetSatisfaction && !HasActiveBuilding("dining") && !HasActiveBuilding("recreation"))
                return "満足度を80%以上に保つには、食事施設・娯楽施設の建設が効果的です。";
            return string.Empty;
        }

        private bool HasActiveOrPlanned(string defId)
        {
            for (int i = 0; i < Buildings.Count; i++)
                if (Buildings[i].DefId == defId) return true;
            return false;
        }

        public void BeginOfflineProgress(double elapsedRealSeconds)
        {
            if (elapsedRealSeconds <= 1.0 || SimSpeed <= 0f)
            {
                LastOfflineSummary = new OfflineProgressSummary { ElapsedRealSeconds = elapsedRealSeconds };
                _offlineSession = null;
                return;
            }

            double simTarget = Math.Min(86400.0, elapsedRealSeconds);
            double settleReserve = simTarget > 1800.0 ? 30.0 : 0.0;
            double mainTarget = simTarget - settleReserve;

            _offlineSession = new OfflineProgressSession
            {
                ElapsedRealSeconds = elapsedRealSeconds,
                SimTarget = simTarget,
                MainTarget = mainTarget,
                SettleReserve = settleReserve,
                PhaseAEnd = Math.Min(1800.0, mainTarget),
                Simulated = 0.0,
                OrigPathBudget = Pathfinder.MaxFreshSearchesPerTick,
                BeforeShrimp = Shrimp.Count,
                BeforeTrips = Expeditions.CompletedExpeditionsCount,
                BeforeFriends = CountCloseFriendPairs(),
                BeforeDiscoveries = Ecosystem.DiscoveredCodex.Count,
                BeforeGarden = GardenStory,
                BeforeActiveBldgs = CountActiveBuildings(),
                BeforeWw = Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface),
                WasCleared = IsStageCleared,
                MacroPhase = 0
            };
        }

        public bool StepOfflineProgress(int maxTicksThisSlice = 600)
        {
            var s = _offlineSession;
            if (s == null || s.Finished) return true;
            if (maxTicksThisSlice <= 0) maxTicksThisSlice = 1;

            int ticksUsed = 0;
            try
            {
                while (ticksUsed < maxTicksThisSlice)
                {
                    if (s.MacroPhase == 0)
                    {
                        if (s.Simulated + 0.001 < s.PhaseAEnd)
                        {
                            Pathfinder.MaxFreshSearchesPerTick = Math.Max(s.OrigPathBudget, s.OrigPathBudget * 2);
                            // Match normal simulation while early construction and routing decisions dominate growth.
                            float step = (float)Math.Min(0.10, s.PhaseAEnd - s.Simulated);
                            if (step < 0.001f) { s.Simulated = s.PhaseAEnd; continue; }
                            Tick(step);
                            s.Simulated += step;
                            s.TotalSteps++;
                            ticksUsed++;
                        }
                        else if (s.Simulated + 0.001 < s.MainTarget)
                        {
                            Pathfinder.MaxFreshSearchesPerTick = Math.Max(s.OrigPathBudget, s.OrigPathBudget * 5);
                            double blockTotal = Math.Min(3600.0, s.MainTarget - s.Simulated);
                            if (blockTotal <= 300.0)
                            {
                                float step = (float)Math.Min(0.5, s.MainTarget - s.Simulated);
                                if (step < 0.001f) { s.Simulated = s.MainTarget; continue; }
                                Tick(step);
                                s.Simulated += step;
                                s.TotalSteps++;
                                ticksUsed++;
                            }
                            else
                            {
                                s.SampleStartProd = new Dictionary<string, int>();
                                s.SampleStartCons = new Dictionary<string, int>();
                                foreach (var kv in FlowStats)
                                {
                                    s.SampleStartProd[kv.Key] = kv.Value.Gathered + kv.Value.Processed;
                                    s.SampleStartCons[kv.Key] = kv.Value.Consumed;
                                }
                                s.BlockRemain = blockTotal;
                                s.SampleTicksLeft = 60;
                                s.MacroPhase = 1;
                            }
                        }
                        else
                        {
                            s.SettleTicksLeft = s.SettleReserve > 0.0 ? 60 : 0;
                            s.MacroPhase = 3;
                        }
                    }
                    else if (s.MacroPhase == 1)
                    {
                        if (s.SampleTicksLeft > 0)
                        {
                            Pathfinder.MaxFreshSearchesPerTick = Math.Max(s.OrigPathBudget, s.OrigPathBudget * 5);
                            Tick(0.5f);
                            s.Simulated += 0.5;
                            s.TotalSteps++;
                            s.SampleTicksLeft--;
                            ticksUsed++;
                        }
                        else
                        {
                            const float sampleSec = 30f;
                            s.ProdRatesPerSec = new Dictionary<string, float>();
                            foreach (var r in Config.ResourceOrder)
                            {
                                FlowStats.TryGetValue(r.id, out var rec);
                                int p0 = s.SampleStartProd.TryGetValue(r.id, out int sp0) ? sp0 : 0;
                                int c0 = s.SampleStartCons.TryGetValue(r.id, out int sc0) ? sc0 : 0;
                                int produced = Math.Max(0, (rec != null ? rec.Gathered + rec.Processed : 0) - p0);
                                int consumed = Math.Max(0, (rec != null ? rec.Consumed : 0) - c0);
                                s.ProdRatesPerSec[r.id] = Math.Max(0f, (produced - consumed * 0.45f) / sampleSec);
                            }
                            s.MacroRemain = (float)(s.BlockRemain - sampleSec);
                            s.MaxMacroChunks = 64;
                            SettleConstructionHauls();
                            s.MacroPhase = 2;
                        }
                    }
                    else if (s.MacroPhase == 2)
                    {
                        if (s.MacroRemain > 0.01f && s.MaxMacroChunks-- > 0)
                        {
                            float curChunk = Math.Min(300f, s.MacroRemain);
                            AdvanceMacroChunk(curChunk, s.ProdRatesPerSec);
                            s.MacroRemain -= curChunk;
                            s.Simulated += curChunk;
                            s.TotalSteps++;
                            ticksUsed++;
                        }
                        else
                        {
                            s.MacroPhase = 0;
                        }
                    }
                    else if (s.MacroPhase == 3)
                    {
                        if (s.SettleTicksLeft > 0)
                        {
                            Pathfinder.MaxFreshSearchesPerTick = Math.Max(s.OrigPathBudget, s.OrigPathBudget * 5);
                            Tick(0.5f);
                            s.Simulated += 0.5;
                            s.TotalSteps++;
                            s.SettleTicksLeft--;
                            ticksUsed++;
                        }
                        else
                        {
                            FinalizeOfflineSession(s);
                            return true;
                        }
                    }
                }
            }
            catch
            {
                Pathfinder.MaxFreshSearchesPerTick = s.OrigPathBudget;
                s.Finished = true;
                throw;
            }

            return false;
        }

        private void FinalizeOfflineSession(OfflineProgressSession s)
        {
            Pathfinder.MaxFreshSearchesPerTick = s.OrigPathBudget;
            s.Finished = true;

            int bornDelta = Math.Max(0, Shrimp.Count - s.BeforeShrimp);
            int bldgDelta = Math.Max(0, CountActiveBuildings() - s.BeforeActiveBldgs);
            int wwDelta = Math.Max(0, Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface) - s.BeforeWw);

            LastOfflineSummary = new OfflineProgressSummary
            {
                ElapsedRealSeconds = s.ElapsedRealSeconds,
                SimulatedSeconds = (float)s.Simulated,
                ShrimpBorn = bornDelta,
                BuildingsCompleted = bldgDelta,
                WaterwaysBuilt = wwDelta,
                StageClearedDuringOffline = !s.WasCleared && IsStageCleared
            };

            if (s.Simulated >= 60f) PublishNews(s);
            if (s.Simulated >= 60f && (bornDelta > 0 || bldgDelta > 0 || wwDelta > 0))
                AddEventLog($"不在復帰 ({FormatAbsence(s.Simulated)}): 誕生+{bornDelta}, 建物+{bldgDelta}, 水路+{wwDelta}");
        }

        public int ApplyOfflineProgress(double elapsedRealSeconds)
        {
            BeginOfflineProgress(elapsedRealSeconds);
            if (_offlineSession == null) return 0;
            while (!StepOfflineProgress(int.MaxValue)) { }
            return _offlineSession.TotalSteps;
        }

        private void AdvanceSimClock(float dt)
        {
            AdvanceVillage(dt);
            TotalSimSeconds += dt;
            TimeOfDay += dt / 180f;
            while (TimeOfDay >= 1.0f)
            {
                TimeOfDay -= 1.0f;
                Day++;
            }
        }

        private void AdvanceMacroChunk(float chunkSec, Dictionary<string, float> sampleRates)
        {
            AdvanceSimClock(chunkSec);
            Map.TickResourceRegeneration(chunkSec);

            float pace = Math.Max(0.1f, CurrentStage != null ? CurrentStage.progressionPaceScale : 1.0f);

            // 1. Apply conservative net production up to colony resource caps (with fallback baseline by active buildings)
            foreach (var r in Config.ResourceOrder)
            {
                float rate = sampleRates.TryGetValue(r.id, out float measured) ? measured : 0f;
                float buildingBaseRate = EstimateMacroResourceRate(r.id) * (StandardGrowth ? 1.35f : 1f);
                if (StandardGrowth && buildingBaseRate == 0 && r.category == "processed") rate = 0;
                float effectiveRate = Math.Max(rate, buildingBaseRate) * pace;
                int add = Mathf.FloorToInt(effectiveRate * chunkSec);
                if (add > 0)
                {
                    int cap = GetResourceProductionCap(r.id);
                    int cur = GetTotalStock(r.id);
                    if (cur < cap)
                    {
                        int actual = Math.Min(add, cap - cur);
                        AddToAnyWarehouse(r.id, actual);
                        RecordFlow(r.id, r.category == "raw" ? actual : 0, r.category == "processed" ? actual : 0, 0);
                    }
                }
            }

            // 2. Deliver construction supplies from warehouse stock & advance active building sites
            int activeWorkers = Math.Max(1, Shrimp.Count - ImmobilizedCount);
            float buildWorkPower = Math.Min(4, activeWorkers) * pace * chunkSec * 0.35f;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Planned && b.State != BuildingState.UnderConstruction) continue;
                if (!Config.Buildings.TryGetValue(b.DefId, out var def)) continue;

                bool allDelivered = true;
                if (def.buildCost != null)
                {
                    for (int c = 0; c < def.buildCost.Count; c++)
                    {
                        var cost = def.buildCost[c];
                        int need = cost.amount - b.GetDelivered(cost.resourceId);
                        if (need > 0)
                        {
                            int took = ConsumeFromColonyStock(cost.resourceId, need);
                            if (took > 0)
                            {
                                b.AddDelivered(cost.resourceId, took);
                                b.State = BuildingState.UnderConstruction;
                            }
                            if (b.GetDelivered(cost.resourceId) < cost.amount)
                                allDelivered = false;
                        }
                    }
                }

                if (allDelivered)
                {
                    b.State = BuildingState.UnderConstruction;
                    b.BuildProgress += buildWorkPower;
                    if (b.BuildProgress >= b.BuildTimeSec)
                    {
                        CompleteBuilding(b, def);
                    }
                }
            }

            for (int bi = 0; bi < Buildings.Count; bi++)
            {
                if (Buildings[bi].CompostBoostTimer > 0f)
                    Buildings[bi].CompostBoostTimer = Mathf.Max(0f, Buildings[bi].CompostBoostTimer - chunkSec);
            }

            // 3. Advance queued factory births & specialist automation cycles (2 sub-slices per macro chunk)
            float subChunk = chunkSec / 2f;
            float autoSlice = Math.Max(4f, subChunk * 0.08f);
            for (int si = 0; si < 2; si++)
            {
                Factory.Tick(this, subChunk);
                Automation.Tick(this, autoSlice, si == 0);
            }
            Expeditions.Tick(this, chunkSec);
            WaterFlow.ForceEvaluate(this);
            Ecosystem.Tick(this, Math.Min(10f, chunkSec));

            // 4. Resident steady-state nutrition & comfort convergence
            bool hasFlour = GetTotalStock("koromo_flour") > 0;
            bool hasWheatOrWater = GetTotalStock("koromo_wheat") > 0 || GetTotalStock("purupuru_water") > 0;
            int meals = hasFlour ? Math.Min(GetTotalStock("koromo_flour"), Math.Max(1, Mathf.FloorToInt(Shrimp.Count * chunkSec * 0.005f))) : 0;
            if (meals > 0) ConsumeFromColonyStock("koromo_flour", meals);

            for (int i = 0; i < Shrimp.Count; i++)
            {
                var sh = Shrimp[i];
                sh.LastMealQuality = hasFlour ? 2 : (hasWheatOrWater ? 1 : 0);
                sh.Hunger = Mathf.Clamp(sh.Hunger, 15f, 48f);
                sh.Fatigue = Mathf.Clamp(sh.Fatigue, 10f, 52f);
                sh.Stamina = Mathf.Max(sh.Stamina, 70f);
                float ceiling = ComputeComfortCeiling(sh);
                float targetDis = 100f - ceiling;
                sh.Dissatisfaction = Mathf.MoveTowards(sh.Dissatisfaction, targetDis, chunkSec * 0.15f);
                sh.Happiness = sh.Satisfaction;
            }

            UpdateColonyMetricsAndClearCondition(chunkSec);
        }

        private float EstimateMacroResourceRate(string resourceId)
        {
            bool hasWorkers = (Shrimp.Count - ImmobilizedCount) > 0;
            if (!hasWorkers) return 0f;

            int workerScale = Math.Min(4, 1 + Shrimp.Count / 25);
            switch (resourceId)
            {
                // Strict chain parity: never fabricate processed resources without their required production building
                case "lumber": return CountActiveBuildingsByDef("lumbermill") * 0.06f;
                case "koromo_flour": return Math.Min(CountActiveBuildingsByDef("farm"), CountActiveBuildingsByDef("mill")) * 0.14f;
                case "purupuru_water": return CountActiveBuildingsByDef("waterworks") * 0.12f;
                case "life_crystal": return (HasActiveBuilding("quarry") || Shrimp.Count >= 4) ? CountActiveBuildingsByDef("refinery") * 0.035f : 0f;
                case "raw_wood": return 0.03f * workerScale;
                case "koromo_wheat": return CountActiveBuildingsByDef("farm") * 0.06f;
                case "raw_water": return 0.03f * workerScale;
                case "raw_stone": return (HasActiveBuilding("quarry") ? 0.04f : 0.02f) * workerScale;
                default: return 0f;
            }
        }

        private int CountActiveBuildings()
        {
            int c = 0;
            for (int i = 0; i < Buildings.Count; i++)
                if (Buildings[i].State == BuildingState.Active) c++;
            return c;
        }

        public ShrimpAgent CreateShrimp(string speciesId, Vector2 gridPos)
        {
            if (!Config.Species.ContainsKey(speciesId))
                speciesId = "ebifly";

            int id = _nextShrimpId++;
            string baseName = ShrimpNamePool[(id - 1) % ShrimpNamePool.Length];
            var agent = new ShrimpAgent
            {
                Id = id,
                SpeciesId = speciesId,
                Name = $"{baseName}{id}",
                GridPos = gridPos,
                Facing = IsoDirection.SW,
                Motion = ShrimpMotion.Idle,
                Happiness = 85f,
                WorkSkill = 1.0f
            };
            Shrimp.Add(agent);
            _shrimpById[id] = agent;
            AssignHomeIfAvailable(agent);
            return agent;
        }

        public ShrimpAgent SpawnProducedShrimp(string speciesId, BuildingInstance factory)
        {
            // Prefer SW doorway directly in front of the factory footprint (+Y in grid = SW in iso)
            int doorX = factory.GridX + Math.Max(0, (factory.Width - 1) / 2);
            int doorY = factory.GridY + factory.Height;
            Vector2 pos;
            if (Map.InBounds(doorX, doorY) && Map.GetTile(doorX, doorY).IsWalkable)
            {
                pos = new Vector2(doorX, doorY);
            }
            else if (Map.InBounds(factory.GridX, factory.GridY + factory.Height) && Map.GetTile(factory.GridX, factory.GridY + factory.Height).IsWalkable)
            {
                pos = new Vector2(factory.GridX, factory.GridY + factory.Height);
            }
            else
            {
                Vector2Int origin = new Vector2Int(factory.GridX, factory.GridY + factory.Height);
                Vector2Int? spawnTile = Pathfinder.FindNearestWalkableAroundFootprint(
                    factory.GridX, factory.GridY, factory.Width, factory.Height, origin);
                pos = spawnTile.HasValue ? (Vector2)spawnTile.Value : new Vector2(31f, 31f);
            }
            var agent = CreateShrimp(speciesId, pos);
            agent.Facing = IsoDirection.SW;
            agent.Motion = ShrimpMotion.Idle;
            agent.StatusText = "生産工場から誕生！";
            string spName = Config.Species.TryGetValue(speciesId, out var spDef) ? spDef.name : speciesId;
            agent.AddMilestoneMemory(DisplayDays, "birth", $"生産工場で誕生した（{agent.GetPersonalityLabel()}）");
            AddEventLog($"{agent.Name}（{spName}）が誕生しました");
            return agent;
        }

        public bool IsNodeBeingGathered(int gx, int gy)
        {
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var s = Shrimp[i];
                if (s.ActivityState == ShrimpActivityState.GatheringNode &&
                    s.TargetTile.x == gx && s.TargetTile.y == gy)
                    return true;
            }
            return false;
        }

        public void SetPopulationForBenchmark(int targetCount)
        {
            targetCount = Mathf.Clamp(targetCount, 1, 600);
            while (Shrimp.Count > targetCount)
            {
                var last = Shrimp[Shrimp.Count - 1];
                Reservations.ReleaseAllForShrimp(last.Id);
                _shrimpById.Remove(last.Id);
                Shrimp.RemoveAt(Shrimp.Count - 1);
            }

            int idx = 0;
            while (Shrimp.Count < targetCount)
            {
                int rx = 27 + (idx * 3) % 11;
                int ry = 27 + (idx * 5) % 11;
                if (!Map.GetTile(rx, ry).IsWalkable)
                {
                    rx = 32;
                    ry = 32;
                }
                CreateShrimp("ebifly", new Vector2(rx, ry));
                idx++;
            }
        }

        public int GetTotalStock(string resourceId)
        {
            RefreshBuildingIndex();
            int total = 0;
            foreach (var b in _activeWarehouses)
                total += b.GetStored(resourceId);
            return total;
        }

        public int GetTotalHousingCapacity()
        {
            int cap = 0;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State == BuildingState.Active && Config.Buildings.TryGetValue(b.DefId, out var def))
                    cap += def.housingCapacity + (b.Renovated && b.DefId == "house" ? 3 : 0);
            }
            return cap;
        }

        public int GetTotalColonyStoredItems()
        {
            int total = 0;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Active || b.DefId != "warehouse") continue;
                foreach (var kv in b.LocalStorage)
                    total += kv.Value;
            }
            return total;
        }

        public int GetResourceProductionCap(string resourceId)
        {
            int pop = Math.Max(3, Shrimp.Count);
            if (StandardGrowth) pop = Math.Max(20, pop * 2);
            switch (resourceId)
            {
                case "lumber": return Math.Max(50, pop * 4);
                case "koromo_flour":
                case "purupuru_water": return Math.Max(55, pop * 5);
                case "life_crystal": return Math.Max(22, pop * 2);
                case "raw_stone": return Math.Max(40, pop * 3);
                default: return Math.Max(45, pop * 4);
            }
        }

        public void AddToAnyWarehouse(string resourceId, int amount)
        {
            if (amount <= 0) return;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State == BuildingState.Active && b.DefId == "warehouse")
                {
                    b.AddStored(resourceId, amount);
                    return;
                }
            }
        }

        public int ConsumeFromColonyStock(string resourceId, int amount)
        {
            int remaining = amount;
            for (int i = 0; i < Buildings.Count && remaining > 0; i++)
            {
                var b = Buildings[i];
                if (b.State == BuildingState.Active && b.DefId == "warehouse")
                {
                    int taken = b.RemoveStored(resourceId, remaining);
                    remaining -= taken;
                }
            }
            int consumed = amount - remaining;
            RecordFlow(resourceId, 0, 0, consumed);
            return consumed;
        }

        public string GetShortageDiagnosis(string resourceId)
        {
            string rName = Config.GetResourceName(resourceId);
            int stock = GetTotalStock(resourceId);
            switch (resourceId)
            {
                case "lumber":
                    return stock == 0 && !HasActiveBuilding("lumbermill")
                        ? "木材加工所が未稼働のため木材が生産されていません"
                        : "原木または木材加工所での作業が不足しています";
                case "koromo_flour":
                    if (!HasActiveBuilding("farm")) return "農地が未稼働のためころも麦が不足しています";
                    if (!HasActiveBuilding("mill")) return "粉ひき小屋が未稼働のためころも粉を挽けません";
                    return "ころも麦の供給または粉ひき作業が追いついていません";
                case "purupuru_water":
                    return !HasActiveBuilding("waterworks")
                        ? "水加工施設が未稼働のためぷるぷる水が作れません"
                        : "原水の運搬または水加工が追いついていません";
                case "life_crystal":
                    return !HasActiveBuilding("refinery")
                        ? "結晶精製所が未稼働のため生命結晶を作れません"
                        : "原石の採掘または結晶精製が追いついていません";
                case "sea_salt": return "北・東・北東・北西へ遠征";
                case "wild_herb": return "南・西・南東・南西へ遠征";
                default: return $"{rName}の採集または運搬を待っています";
            }
        }

        private bool HasActiveBuilding(string defId) => CountActiveBuildingsByDef(defId) > 0;

        private void RecordFlow(string resourceId, int gathered, int processed, int consumed)
        {
            if (string.IsNullOrEmpty(resourceId)) return;
            if (!FlowStats.TryGetValue(resourceId, out var rec))
            {
                rec = new ResourceFlowRecord();
                FlowStats[resourceId] = rec;
            }
            rec.Gathered += gathered;
            rec.Processed += processed;
            rec.Consumed += consumed;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;

            AdvanceSimClock(dt);
            Pathfinder.BeginTick();
            Map.TickResourceRegeneration(dt);
            Factory.Tick(this, dt);
            Expeditions.Tick(this, dt);

            // Rebuild per-tile waterway occupancy counts & rolling off-road traffic heat
            Map.Waterways.BeginOccupancyFrame(dt);
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var sh = Shrimp[i];
                if (sh.ActivityState == ShrimpActivityState.OnExpedition) continue;
                int tx = Mathf.Clamp(Mathf.RoundToInt(sh.GridPos.x), 0, Map.Width - 1);
                int ty = Mathf.Clamp(Mathf.RoundToInt(sh.GridPos.y), 0, Map.Height - 1);
                sh.CurrentLayer = Map.Waterways.TravelLayer(tx, ty, sh.IsCarrying);
                bool isMoving = !sh.IsImmobilized && (sh.Motion == ShrimpMotion.Walk || sh.Motion == ShrimpMotion.Carry);
                bool steppedNewTile = isMoving && sh.LastPresenceTile.x >= 0 && (sh.LastPresenceTile.x != tx || sh.LastPresenceTile.y != ty);
                sh.LastPresenceTile = new Vector2Int(tx, ty);
                Map.Waterways.RecordAgentPresence(tx, ty, sh.CurrentLayer, dt, isMoving);
                if (steppedNewTile && sh.CurrentLayer == WaterwayLayer.Surface && !Map.Waterways.HasWaterway(tx, ty, WaterwayLayer.Surface))
                    Map.Waterways.RecordOffRoadFootstep(tx, ty);
            }
            UpdateShrimpTrains();

            WaterFlow.Tick(this, dt);
            RefreshCachedBuildingFlagsAndDecay(dt);
            Ecosystem.Tick(this, dt);
            Automation.Tick(this, dt);

            // Rotate starting cursor so large populations share pathfinding budget fairly
            int count = Shrimp.Count;
            for (int n = 0; n < count; n++)
            {
                int idx = (_aiStartCursor + n) % count;
                TickShrimp(Shrimp[idx], dt);
            }
            if (count > 0)
                _aiStartCursor = (_aiStartCursor + 1) % count;

            UpdateColonyMetricsAndClearCondition(dt);
            TickVillageDrama(dt);
        }

        private void UpdateColonyMetricsAndClearCondition(float dt)
        {
            if (Shrimp.Count == 0)
            {
                AverageSatisfaction = 0f;
                ImmobilizedCount = 0;
                ClearHoldProgressSec = 0f;
                return;
            }

            float satSum = 0f;
            int immCount = 0;
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var sh = Shrimp[i];
                satSum += sh.Satisfaction;
                if (sh.IsImmobilized) immCount++;
            }
            AverageSatisfaction = satSum / Shrimp.Count;
            ImmobilizedCount = immCount;

            if (!IsStageCleared && CurrentStage != null)
            {
                bool meetsPop = Shrimp.Count >= CurrentStage.clearTargetPopulation;
                bool meetsSat = AverageSatisfaction >= CurrentStage.clearTargetSatisfaction;
                if (meetsPop && meetsSat && immCount == 0)
                {
                    ClearHoldProgressSec += dt;
                    if (ClearHoldProgressSec >= Mathf.Max(1f, CurrentStage.clearHoldSeconds))
                    {
                        IsStageCleared = true;
                        ClearedAtSimSeconds = TotalSimSeconds;
                        AddEventLog($"★Stage 1「{CurrentStage.name}」クリア達成！（人口{Shrimp.Count}体 / 満足度{AverageSatisfaction:F0}%）");
                        for (int i = 0; i < Shrimp.Count; i++)
                            Shrimp[i].AddMilestoneMemory(DisplayDays, "stage_clear", $"「{CurrentStage.name}」の目標達成をみんなと祝った");
                    }
                }
                else
                {
                    ClearHoldProgressSec = 0f;
                }
            }

            if (IsStageCleared)
                EvaluatePostClearMilestones();
        }

        private void EvaluatePostClearMilestones()
        {
            if (!ClaimedColonyMilestones.Contains("rank_canal_town") &&
                Shrimp.Count >= 35 &&
                AverageSatisfaction >= 85f &&
                Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface) >= 40)
            {
                ClaimedColonyMilestones.Add("rank_canal_town");
                AddEventLog("★目標達成「賑わいの水郷」！");
            }

            if (!ClaimedColonyMilestones.Contains("rank_harmony_village") &&
                CountCloseFriendPairs() >= 5 &&
                CountActiveDecorations() >= 3 &&
                AverageSatisfaction >= 90f)
            {
                ClaimedColonyMilestones.Add("rank_harmony_village");
                AddEventLog("★目標達成「仲良しコロニー」！");
            }

            if (!ClaimedColonyMilestones.Contains("rank_shrimp_utopia") &&
                Shrimp.Count >= 55 &&
                Upgrades.UnlockedIds.Count >= 10 &&
                AverageSatisfaction >= 92f)
            {
                ClaimedColonyMilestones.Add("rank_shrimp_utopia");
                AddEventLog("★★最終称号「えびの理想郷」達成！ころも水郷の村は永遠の繁栄を迎えました");
                for (int i = 0; i < Shrimp.Count; i++)
                    Shrimp[i].AddMilestoneMemory(DisplayDays, "utopia", "えびの理想郷の仲間として祝福された");
            }
        }

        private float ComputeComfortCeiling(ShrimpAgent s) =>
            ComputeComfortCeiling(s, Upgrades.GetModifiers(s.SpeciesId));

        private float ComputeComfortCeiling(ShrimpAgent s, SpeciesUpgradeModifiers mods)
        {
            float baseComfort = 54f;
            bool hasHome = s.HomeBuildingId >= 0;
            float homePart = hasHome ? 6f : -20f;

            float mealPart;
            switch (s.LastMealQuality)
            {
                case 2: mealPart = 20f; break; // koromo_flour
                case 1: mealPart = 10f; break; // koromo_wheat / purupuru_water
                default: mealPart = 4f; break; // wild_forage -> ~64% cap in empty starter village
            }

            int pop = Math.Max(1, Shrimp.Count);
            int diningCnt = CountActiveBuildingsByDef("dining") + CountActiveBuildingsByDef("dining_plus");
            int restCnt = CountActiveBuildingsByDef("rest") + CountActiveBuildingsByDef("rest_plus");
            int recCnt = CountActiveBuildingsByDef("recreation");

            float diningBonus = (diningCnt > 0 && GetTotalStock("koromo_flour") > 0)
                ? 8f * Mathf.Clamp01((diningCnt * 18f) / pop)
                : 0f;
            float restBonus = restCnt > 0 ? 5f * Mathf.Clamp01((restCnt * 18f) / pop) : 0f;
            float recBonus = recCnt > 0 ? 8f * Mathf.Clamp01((recCnt * 18f) / pop) : 0f;
            float decorBonus = Mathf.Min(6f, CountActiveDecorations() * 1.0f);
            float totonouBonus = s.TotonouBuffTimer > 0f ? 8f : 0f;
            float upgBonus = mods.SatisfactionBonus;
            float traitBonus = 0f;
            if (s.Personality == ShrimpPersonality.Relaxed) traitBonus += 4f;
            if (s.Personality == ShrimpPersonality.Foodie && s.LastMealQuality == 2) traitBonus += 4f;

            return Mathf.Clamp(baseComfort + homePart + mealPart + diningBonus + restBonus + recBonus + decorBonus + totonouBonus + upgBonus + traitBonus, 25f, 100f);
        }

        public int CountActiveBuildingsByDef(string defId)
        {
            RefreshBuildingIndex();
            return _activeCounts.TryGetValue(defId, out int count) ? count : 0;
        }

        private void ImmobilizeShrimp(ShrimpAgent s)
        {
            s.IsImmobilized = true;
            Reservations.ReleaseAllForShrimp(s.Id);
            s.ClearTargetAndPath();
            s.ActivityState = ShrimpActivityState.Immobilized;
            s.Motion = ShrimpMotion.Idle;
            s.StatusText = s.Stamina <= 0.01f ? "体力切れで行動不能（休息中）" : "環境不満でストライキ中…";
        }

        private void TickShrimp(ShrimpAgent s, float dt)
        {
            s.AnimTime += dt;
            if (s.ActivityState == ShrimpActivityState.OnExpedition)
            {
                s.Motion = ShrimpMotion.Idle;
                return;
            }
            if (s.SocialCooldown > 0f)
                s.SocialCooldown = Mathf.Max(0f, s.SocialCooldown - dt);
            if (s.TotonouBuffTimer > 0f)
                s.TotonouBuffTimer = Mathf.Max(0f, s.TotonouBuffTimer - dt);
            var mods = Upgrades.GetModifiers(s.SpeciesId);

            if (!DebugSettings.FreezeNeeds)
            {
                bool isResting = s.ActivityState == ShrimpActivityState.Sleeping ||
                                 s.ActivityState == ShrimpActivityState.Recreating ||
                                 s.ActivityState == ShrimpActivityState.Eating;
                bool isWorking = s.ActivityState == ShrimpActivityState.GatheringNode ||
                                 s.ActivityState == ShrimpActivityState.Building ||
                                 s.ActivityState == ShrimpActivityState.Processing;

                // Trigger immobilization before passive idle recovery if already exhausted/discontent
                if (!s.IsImmobilized && (s.Stamina <= 0.01f || s.Dissatisfaction >= 99.9f))
                {
                    ImmobilizeShrimp(s);
                }

                float totonouDrainFactor = s.TotonouBuffTimer > 0f ? 0.5f : 1.0f;
                float hungerRate = s.Personality == ShrimpPersonality.Foodie ? 0.41f : 0.36f;
                s.Hunger = Mathf.Min(100f, s.Hunger + dt * hungerRate);
                if (!s.IsImmobilized && !isResting)
                {
                    s.Fatigue = Mathf.Min(100f, s.Fatigue + dt * 0.44f * totonouDrainFactor);
                    if (Map.Waterways != null)
                    {
                        int ftx = Mathf.Clamp(Mathf.RoundToInt(s.GridPos.x), 0, Map.Width - 1);
                        int fty = Mathf.Clamp(Mathf.RoundToInt(s.GridPos.y), 0, Map.Height - 1);
                        var fCell = Map.Waterways.GetCell(ftx, fty, s.CurrentLayer);
                        if (fCell.HasWaterway && fCell.IsLoopTile && (fCell.FlowDirX != 0 || fCell.FlowDirY != 0))
                            s.Fatigue = Mathf.Max(0f, s.Fatigue - dt * 0.25f);
                    }
                }

                float wasteHygieneLoss = (Ecosystem.ColonyWaste > 50f ? 0.20f : 0.08f) * dt;
                if (!s.IsImmobilized && !isResting)
                    s.Hygiene = Mathf.Max(15f, s.Hygiene - wasteHygieneLoss);

                if (s.IsImmobilized)
                {
                    float clinicBoost = _hasActiveClinic ? 2.0f : 1.0f;
                    s.Stamina = Mathf.Min(100f, s.Stamina + dt * 4.5f * clinicBoost);
                    s.Fatigue = Mathf.Max(0f, s.Fatigue - dt * 3.5f * clinicBoost);
                }
                else if (isResting)
                {
                    s.Stamina = Mathf.Min(100f, s.Stamina + dt * 5.5f);
                }
                else if (isWorking)
                {
                    float drainTrait = s.Personality == ShrimpPersonality.Relaxed ? 0.85f : 1.0f;
                    s.Stamina = Mathf.Max(0f, s.Stamina - dt * 0.45f * mods.StaminaDrainMultiplier * drainTrait * totonouDrainFactor);
                }
                else if (s.ActivityState == ShrimpActivityState.Idle || s.ActivityState == ShrimpActivityState.Wandering)
                {
                    s.Stamina = Mathf.Min(100f, s.Stamina + dt * 0.35f);
                }

                float disDelta = 0f;
                bool hasPersonalHome = s.HomeBuildingId >= 0;
                float comfortCeiling = ComputeComfortCeiling(s, mods);
                float minDisForEnv = Mathf.Clamp(100f - comfortCeiling, 0f, 75f);

                float disMult = s.Personality == ShrimpPersonality.Relaxed ? 0.72f : 1.0f;
                if (!hasPersonalHome) disDelta += 0.42f * disMult;
                if (s.Hunger >= 80f) disDelta += 1.05f * disMult;
                if (s.Fatigue >= 85f) disDelta += 0.90f * disMult;

                if (s.IsImmobilized)
                {
                    // Immobilized residents always cool off (faster when housed) so colonies never deadlock permanently
                    disDelta = hasPersonalHome ? -2.6f : -1.25f;
                }
                else
                {
                    if (s.Hunger < 65f && s.Fatigue < 75f)
                    {
                        if (s.Dissatisfaction > minDisForEnv)
                        {
                            float stepDown = -1.6f * dt;
                            s.Dissatisfaction = Mathf.Max(minDisForEnv, s.Dissatisfaction + stepDown);
                            disDelta = 0f;
                        }
                        else if (s.Dissatisfaction < minDisForEnv)
                        {
                            // Drifts gently up toward environmental dissatisfaction floor (e.g. prolonged wild_forage diet)
                            disDelta += 0.35f * disMult;
                        }
                    }
                }

                s.Dissatisfaction = Mathf.Clamp(s.Dissatisfaction + disDelta * dt, 0f, 100f);
                s.Happiness = s.Satisfaction;

                if (!s.IsImmobilized && (s.Stamina <= 0.01f || s.Dissatisfaction >= 99.9f))
                {
                    ImmobilizeShrimp(s);
                }
            }

            if (s.IsImmobilized)
            {
                s.ActivityState = ShrimpActivityState.Immobilized;
                s.Motion = ShrimpMotion.Idle;
                if (s.Stamina >= 30f && s.Satisfaction >= 25f)
                {
                    s.IsImmobilized = false;
                    s.Dissatisfaction = Mathf.Min(s.Dissatisfaction, 65f);
                    s.Happiness = s.Satisfaction;
                    ResetToIdle(s, "回復して復帰！");
                }
                return;
            }

            switch (s.ActivityState)
            {
                case ShrimpActivityState.Idle:
                    s.Motion = ShrimpMotion.Idle;
                    s.IdleWaitTimer -= dt;
                    if (s.IdleWaitTimer <= 0f)
                        DecideNextAction(s);
                    break;

                case ShrimpActivityState.Wandering:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.Idle;
                        s.IdleWaitTimer = 0.6f;
                        s.StatusText = "周囲を観察中";
                    }
                    break;

                case ShrimpActivityState.MovingToGatherNode:
                    if (ReachedDestination(s, dt, s.IsCarrying ? ShrimpMotion.Carry : ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.GatheringNode;
                        s.ActionTimer = 1.6f / GetEffectiveWorkSpeed(s);
                        s.Motion = ShrimpMotion.Gather;
                        s.StatusText = "資源を採集中";
                    }
                    break;

                case ShrimpActivityState.GatheringNode:
                    s.Motion = ShrimpMotion.Gather;
                    s.ActionTimer -= dt;
                    if (s.ActionTimer <= 0f)
                        FinishGatherNode(s);
                    break;

                case ShrimpActivityState.MovingToPickup:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk)) FinishPickup(s);
                    break;

                case ShrimpActivityState.MovingToDeliver:
                    if (ReachedDestination(s, dt, ShrimpMotion.Carry)) FinishDelivery(s);
                    break;

                case ShrimpActivityState.MovingToBuildSite:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.Building;
                        s.Motion = ShrimpMotion.Build;
                        s.StatusText = "建築作業中";
                    }
                    break;

                case ShrimpActivityState.Building:
                    TickBuildingWork(s, dt);
                    break;

                case ShrimpActivityState.MovingToProcess:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.Processing;
                        s.Motion = ShrimpMotion.Build;
                        s.StatusText = "施設で加工作業中";
                    }
                    break;

                case ShrimpActivityState.Processing:
                    TickProcessingWork(s, dt);
                    break;

                case ShrimpActivityState.MovingToEat:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.Eating;
                        s.ActionTimer = 1.8f;
                        s.Motion = ShrimpMotion.Eat;
                        s.StatusText = "食事中";
                    }
                    break;

                case ShrimpActivityState.Eating:
                    s.Motion = ShrimpMotion.Eat;
                    s.ActionTimer -= dt;
                    if (s.ActionTimer <= 0f)
                        FinishEating(s);
                    break;

                case ShrimpActivityState.MovingToSleep:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.Sleeping;
                        s.ActionTimer = s.Personality == ShrimpPersonality.Relaxed ? 3.25f : 2.6f;
                        s.Motion = ShrimpMotion.Sleep;
                        s.StatusText = SleepingAtHome(s) ? (NightWorker(s.SpeciesId,s.Id) ? "夜勤・自宅で睡眠中" : "日勤・自宅で睡眠中") : "睡眠・休憩中";
                    }
                    break;

                case ShrimpActivityState.Sleeping:
                    s.Motion = ShrimpMotion.Sleep;
                    if (SleepingAtHome(s) && OffDuty(s) && s.Hunger < 80f &&
                        GetBuilding(s.HomeBuildingId)?.IsEnabled == true)
                    {
                        s.StatusText = (NightWorker(s.SpeciesId,s.Id) ? "夜勤・自宅で睡眠中" : "日勤・自宅で睡眠中");
                        s.Fatigue = Mathf.Max(0f,s.Fatigue-dt*4);
                        s.Stamina = Mathf.Min(100f,s.Stamina+dt*4);
                        s.ActionTimer = .1f;
                        break;
                    }
                    s.ActionTimer -= dt;
                    if (s.ActionTimer <= 0f)
                    {
                        var sleptB = GetBuilding(s.TargetBuildingId);
                        if (sleptB != null)
                        {
                            if (sleptB.DefId == "bathhouse")
                            {
                                s.Hygiene = 100f;
                                s.VisitedHotBathRecently = true;
                            }
                            else if (sleptB.DefId == "cold_bath")
                            {
                                s.Hygiene = 100f;
                                if (s.VisitedHotBathRecently)
                                {
                                    s.VisitedHotBathRecently = false;
                                    s.TotonouBuffTimer = 180f;
                                    Ecosystem.UnlockDiscovery(this, "chain_sauna");
                                    s.AddMilestoneMemory(DisplayDays, "sauna_totonou", "温冷交代浴で「ととのう」を体験した");
                                }
                            }
                            else
                            {
                                s.Hygiene = Mathf.Min(100f, s.Hygiene + 20f);
                            }
                        }
                        s.Fatigue = 0f;
                        s.Stamina = Mathf.Min(100f, s.Stamina + 55f);
                        s.Dissatisfaction = Mathf.Max(0f, s.Dissatisfaction - 12f);
                        s.Happiness = s.Satisfaction;
                        ResetToIdle(s, "元気回復");
                    }
                    break;

                case ShrimpActivityState.MovingToRecreation:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk))
                    {
                        s.ActivityState = ShrimpActivityState.Recreating;
                        s.CurrentSocialKind = SocialActivityKind.FacilityRecreation;
                        s.SocialTargetShrimpId = -1;
                        s.ActionTimer = s.Personality == ShrimpPersonality.Relaxed ? 2.75f : 2.2f;
                        s.Motion = ShrimpMotion.Idle;
                        s.StatusText = "娯楽施設で交流中";
                    }
                    break;

                case ShrimpActivityState.MovingToSocial:
                    if (ReachedDestination(s, dt, ShrimpMotion.Walk)) OnArrivedAtSocialTarget(s);
                    break;

                case ShrimpActivityState.Recreating:
                    s.Motion = ShrimpMotion.Idle;
                    s.ActionTimer -= dt;
                    if (s.ActionTimer <= 0f)
                    {
                        if (s.CurrentSocialKind == SocialActivityKind.PeerChat)
                        {
                            float ceiling = ComputeComfortCeiling(s);
                            float minDisForEnv = Mathf.Clamp(100f - ceiling, 0f, 75f);
                            // Peer chat offers small warm relief (6 pts) without letting unequipped idle colonies inflate past comfort ceiling
                            float chatFloor = Mathf.Max(0f, minDisForEnv - 4f);
                            float targetDis = Mathf.Max(chatFloor, s.Dissatisfaction - 6f);
                            s.Dissatisfaction = Mathf.Min(s.Dissatisfaction, targetDis);
                            s.Stamina = Mathf.Min(100f, s.Stamina + 6f);
                            s.Fatigue = Mathf.Max(0f, s.Fatigue - 4f);
                            s.Happiness = s.Satisfaction;
                            ResetToIdle(s, "楽しくおしゃべりした");
                        }
                        else if (s.CurrentSocialKind == SocialActivityKind.CaretakerHelp)
                        {
                            s.Stamina = Mathf.Min(100f, s.Stamina + 10f);
                            s.Dissatisfaction = Mathf.Max(0f, s.Dissatisfaction - 12f);
                            s.Fatigue = Mathf.Max(0f, s.Fatigue - 6f);
                            s.Happiness = s.Satisfaction;
                            ResetToIdle(s, "仲間を励ました");
                        }
                        else
                        {
                            s.Stamina = Mathf.Min(100f, s.Stamina + 25f);
                            s.Dissatisfaction = Mathf.Max(0f, s.Dissatisfaction - 28f);
                            s.Happiness = s.Satisfaction;
                            s.Fatigue = Mathf.Max(0f, s.Fatigue - 15f);
                            ResetToIdle(s, "娯楽施設でリフレッシュした");
                        }
                    }
                    break;

                case ShrimpActivityState.Immobilized:
                    s.Motion = ShrimpMotion.Idle;
                    break;
            }

            // Enforce strict visual-to-state consistency
            if (s.Motion == ShrimpMotion.Carry && !s.IsCarrying)
                s.Motion = s.ActivityState == ShrimpActivityState.Idle ? ShrimpMotion.Idle : ShrimpMotion.Walk;
            else if (s.Motion == ShrimpMotion.Gather &&
                     s.ActivityState != ShrimpActivityState.GatheringNode &&
                     s.ActivityState != ShrimpActivityState.Processing)
                s.Motion = s.ActivityState == ShrimpActivityState.Idle ? ShrimpMotion.Idle : ShrimpMotion.Walk;
        }

        public float GetEffectiveWorkSpeed(ShrimpAgent s)
        {
            float baseSpd = Config.Species.TryGetValue(s.SpeciesId, out var sp) ? sp.workSpeed : 1.0f;
            var mods = Upgrades.GetModifiers(s.SpeciesId);
            float pace = Math.Max(0.1f, CurrentStage != null ? CurrentStage.progressionPaceScale : 1.0f);
            float traitWork = s.Personality == ShrimpPersonality.Hardworker ? 1.20f : 1.0f;
            return baseSpd * s.WorkSkill * mods.WorkSpeedMultiplier * DebugSettings.WorkSpeedMultiplier * pace * traitWork;
        }

        public float GetEffectiveMoveSpeed(ShrimpAgent s)
        {
            float baseSpd = Config.Species.TryGetValue(s.SpeciesId, out var sp) ? sp.moveSpeed : 2.4f;
            var mods = Upgrades.GetModifiers(s.SpeciesId);
            float fatigueFactor = s.Fatigue >= 70f ? 0.85f : 1.0f;
            int tx = Mathf.Clamp(Mathf.RoundToInt(s.GridPos.x), 0, Map.Width - 1);
            int ty = Mathf.Clamp(Mathf.RoundToInt(s.GridPos.y), 0, Map.Height - 1);

            float terrainMult;
            if (Map.Waterways != null && Map.Waterways.HasWaterway(tx, ty, s.CurrentLayer))
            {
                int cap = CurrentStage != null ? Math.Max(1, CurrentStage.waterwayCongestionCapacity) : 2;
                float congRes = mods.CongestionResistance + (s.Personality == ShrimpPersonality.WaterwayLover ? 0.25f : 0f);
                var wCell = Map.Waterways.GetCell(tx, ty, s.CurrentLayer);
                if (wCell.HasGate) cap *= 2;
                float congestion = Map.Waterways.GetCongestionSpeedMultiplier(tx, ty, s.CurrentLayer, cap, congRes);
                float baseWaterway = CurrentStage != null ? CurrentStage.waterwayBaseSpeedFactor : 1.65f;
                float loverBonus = s.Personality == ShrimpPersonality.WaterwayLover ? 1.18f : 1.0f;

                float flowMult = wCell.FlowSpeed > 0.2f ? wCell.FlowSpeed : 1.0f;
                if ((wCell.FlowDirX != 0 || wCell.FlowDirY != 0) && s.PathIndex < s.Path.Count)
                {
                    Vector2 stepDir = (Vector2)s.Path[s.PathIndex] - s.GridPos;
                    if (stepDir.sqrMagnitude > 0.001f)
                    {
                        float dot = stepDir.x * wCell.FlowDirX + stepDir.y * wCell.FlowDirY;
                        if (dot > 0f) flowMult *= wCell.HasGate ? 1.6f : 1.20f;
                    }
                }
                float express = s.CurrentLayer == WaterwayLayer.Underground ? 1.8f :
                    s.CurrentLayer == WaterwayLayer.Elevated ? 1.35f : 1f;
                float trainBonus = s.IsInShrimpTrain ? 1.12f : 1.0f;
                terrainMult = baseWaterway * congestion * loverBonus * flowMult * express * trainBonus;
            }
            else
            {
                float offFactor = CurrentStage != null ? CurrentStage.offWaterwaySpeedFactor : 0.40f;
                float roadNudge = Map.GetTile(tx, ty).Terrain == TerrainType.Road ? 1.25f : 1.0f;
                terrainMult = offFactor * roadNudge;
            }

            return baseSpd * mods.MoveSpeedMultiplier * fatigueFactor * terrainMult;
        }

        private int GetCarryCapacity(ShrimpAgent s)
        {
            int baseCap = Config.Species.TryGetValue(s.SpeciesId, out var sp) ? sp.carryCapacity : 2;
            var mods = Upgrades.GetModifiers(s.SpeciesId);
            return Math.Max(1, baseCap + mods.CarryCapacityBonus);
        }

        private void ResetToIdle(ShrimpAgent s, string reason)
        {
            Reservations.ReleaseAllForShrimp(s.Id);
            s.ClearTargetAndPath();
            s.ActivityState = ShrimpActivityState.Idle;
            s.Motion = ShrimpMotion.Idle;
            s.IdleWaitTimer = 0.2f;
            s.StatusText = reason;
        }

        private bool ReachedDestination(ShrimpAgent s, float dt, ShrimpMotion moveMotion)
        {
            if (s.Path.Count == 0 || s.PathIndex >= s.Path.Count)
            {
                return true;
            }

            s.Motion = moveMotion;
            float remaining = GetEffectiveMoveSpeed(s) * dt;
            int safetyIter = 0;

            while (remaining > 0.0001f && s.PathIndex < s.Path.Count && safetyIter++ < 32)
            {
                Vector2 target = s.Path[s.PathIndex];
                Vector2 delta = target - s.GridPos;
                float dist = delta.magnitude;

                if (dist <= remaining || dist < 0.02f)
                {
                    if (dist >= 0.02f)
                        s.Facing = IsoMath.VectorToIsoDirection4(delta / dist, s.Facing);
                    s.GridPos = target;
                    remaining -= dist;
                    s.PathIndex++;
                    s.StuckTimer = 0f;
                    if (s.PathIndex >= s.Path.Count)
                    {
                        return true;
                    }
                }
                else
                {
                    Vector2 dir = delta / dist;
                    s.GridPos += dir * remaining;
                    s.Facing = IsoMath.VectorToIsoDirection4(dir, s.Facing);
                    s.StuckTimer += dt;
                    remaining = 0f;
                    if (s.StuckTimer > 8.0f)
                    {
                        // Guard against infinite oscillation or stale targets
                        ResetToIdle(s, "経路再計算");
                    }
                    return false;
                }
            }
            return false;
        }

        private void DecideNextAction(ShrimpAgent s)
        {
            Reservations.ReleaseAllForShrimp(s.Id);
            s.ClearTargetAndPath();

            EscapeSealedTile(s);
            if (s.Hunger >= 65f && TryDispatchEat(s)) return;

            // Preserve interrupted cargo, including during meal breaks.
            if (s.IsCarrying)
            {
                if (!TryDispatchDeliverToWarehouse(s)) ResetToIdle(s, "倉庫へ運ぶ道を確認中");
                return;
            }

            if (ReturnForShift(s)) return;

            // 2. Survival: Fatigue / alternating sauna chain / Hygiene
            if (s.VisitedHotBathRecently && s.TotonouBuffTimer <= 0f && _hasActiveColdBath && TryDispatchBath(s, "cold_bath")) return;
            if (s.Fatigue >= 72f && TryDispatchSleep(s)) return;
            if (s.Hygiene <= 60f && _hasActiveBathhouse && TryDispatchBath(s, "bathhouse")) return;

            // 3. Happiness / Caretaker assistance / Recreation
            if (s.Personality == ShrimpPersonality.Caretaker && s.SocialCooldown <= 0f && TryDispatchCaretakerHelp(s)) return;
            if (s.Happiness <= 40f && TryDispatchRecreation(s)) return;

            // 4. Work choices honoring assigned job
            if (s.AssignedJob == JobType.Build || s.AssignedJob == JobType.Auto)
            {
                if (TryDispatchConstruction(s)) return;
            }

            if (StandardGrowth && s.AssignedJob == JobType.Auto && GetTotalStock("lumber") < 26 &&
                GetTotalStock("raw_wood") < 4 && HasActiveBuilding("lumbermill"))
            {
                bool incoming = Shrimp.Exists(a => a.CarriedResourceId == "raw_wood" ||
                    (a.PendingResourceId == "raw_wood" && (a.ActivityState == ShrimpActivityState.MovingToGatherNode ||
                     a.ActivityState == ShrimpActivityState.GatheringNode)));
                if (!incoming && TryDispatchNaturalGather(s, true)) return;
            }

            if (s.AssignedJob == JobType.Process || s.AssignedJob == JobType.Auto)
            {
                if (TryDispatchProcessInputSupply(s)) return;
                if (TryDispatchProcessWork(s)) return;
            }

            if (s.AssignedJob == JobType.Haul || s.AssignedJob == JobType.Auto)
            {
                if (TryDispatchWasteAndCompostCycle(s)) return;
                if (TryDispatchOutputHaul(s)) return;
            }

            if (s.AssignedJob == JobType.Farm || s.AssignedJob == JobType.Auto)
            {
                if (TryDispatchGatherBuildingWork(s)) return;
            }

            if (s.AssignedJob == JobType.Gather || s.AssignedJob == JobType.Auto)
            {
                if (TryDispatchNaturalGather(s)) return;
            }

            // Fallback across jobs if specialized job has no pending task
            if (s.AssignedJob != JobType.Auto)
            {
                if (TryDispatchConstruction(s)) return;
                if (TryDispatchProcessInputSupply(s)) return;
                if (TryDispatchProcessWork(s)) return;
                if (TryDispatchWasteAndCompostCycle(s)) return;
                if (TryDispatchOutputHaul(s)) return;
                if (TryDispatchGatherBuildingWork(s)) return;
                if (TryDispatchNaturalGather(s)) return;
            }

            // 5. Spontaneous socializing between nearby idle shrimp
            if (s.SocialCooldown <= 0f && TryDispatchPeerSocial(s)) return;

            // 6. Gentle wander around plaza so colony looks alive
            TryDispatchWander(s);
        }

        private bool TryDispatchCaretakerHelp(ShrimpAgent caretaker)
        {
            ShrimpAgent needy = null;
            float bestDistSq = 144f; // within 12 tiles
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var p = Shrimp[i];
                if (p.Id == caretaker.Id) continue;
                if (!p.IsImmobilized && p.Fatigue < 75f && p.Stamina > 30f) continue;
                float dSq = (p.GridPos - caretaker.GridPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    needy = p;
                }
            }
            if (needy == null) return false;

            if (bestDistSq <= 3.24f) // within 1.8 tiles -> cheer immediately
            {
                StartCaretakerCheer(caretaker, needy);
                return true;
            }

            Vector2Int start = new Vector2Int(Mathf.RoundToInt(caretaker.GridPos.x), Mathf.RoundToInt(caretaker.GridPos.y));
            Vector2Int needyTile = new Vector2Int(Mathf.RoundToInt(needy.GridPos.x), Mathf.RoundToInt(needy.GridPos.y));
            Vector2Int? goal = Pathfinder.FindNearestWalkableAdjacent(needyTile, start);
            if (goal.HasValue && Pathfinder.FindPath(start, goal.Value, caretaker.Path))
            {
                caretaker.PathIndex = 0;
                caretaker.ActivityState = ShrimpActivityState.MovingToSocial;
                caretaker.CurrentSocialKind = SocialActivityKind.CaretakerHelp;
                caretaker.SocialTargetShrimpId = needy.Id;
                caretaker.SocialCooldown = 12f;
                caretaker.StatusText = $"{needy.Name}のもとへ駆けつけ中";
                return true;
            }
            return false;
        }

        private bool TryDispatchPeerSocial(ShrimpAgent s)
        {
            ShrimpAgent partner = null;
            float bestScore = 42.25f; // within 6.5 tiles
            float bestDistSq = 0f;
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var p = Shrimp[i];
                if (p.Id == s.Id || p.IsImmobilized || p.SocialCooldown > 0f) continue;
                if (p.ActivityState != ShrimpActivityState.Idle && p.ActivityState != ShrimpActivityState.Wandering) continue;
                float dSq = (p.GridPos - s.GridPos).sqrMagnitude;
                if (dSq >= 42.25f) continue;
                // Prefer chatting with close friends
                float score = s.GetAffinity(p.Id) >= ShrimpAgent.CloseFriendThreshold ? dSq * 0.65f : dSq;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDistSq = dSq;
                    partner = p;
                }
            }
            if (partner == null) return false;

            if (bestDistSq <= 2.56f) // within 1.6 tiles -> chat immediately
            {
                StartPeerChatPair(s, partner);
                return true;
            }

            Vector2Int start = new Vector2Int(Mathf.RoundToInt(s.GridPos.x), Mathf.RoundToInt(s.GridPos.y));
            Vector2Int partnerTile = new Vector2Int(Mathf.RoundToInt(partner.GridPos.x), Mathf.RoundToInt(partner.GridPos.y));
            Vector2Int? goal = Pathfinder.FindNearestWalkableAdjacent(partnerTile, start);
            if (goal.HasValue && Pathfinder.FindPath(start, goal.Value, s.Path, carrying: s.IsCarrying))
            {
                s.PathIndex = 0;
                s.ActivityState = ShrimpActivityState.MovingToSocial;
                s.CurrentSocialKind = SocialActivityKind.PeerChat;
                s.SocialTargetShrimpId = partner.Id;
                s.SocialCooldown = 10f;
                s.StatusText = $"{partner.Name}のもとへ駆け寄り中";
                return true;
            }
            return false;
        }

        private void OnArrivedAtSocialTarget(ShrimpAgent s)
        {
            var target = GetShrimp(s.SocialTargetShrimpId);
            if (s.CurrentSocialKind == SocialActivityKind.CaretakerHelp)
            {
                if (target != null && (target.GridPos - s.GridPos).sqrMagnitude <= 7.84f)
                    StartCaretakerCheer(s, target);
                else
                    ResetToIdle(s, "仲間を見守った");
                return;
            }

            if (s.CurrentSocialKind == SocialActivityKind.PeerChat)
            {
                if (target != null && !target.IsImmobilized && target.SocialCooldown <= 0f &&
                    (target.ActivityState == ShrimpActivityState.Idle || target.ActivityState == ShrimpActivityState.Wandering) &&
                    (target.GridPos - s.GridPos).sqrMagnitude <= 7.84f)
                {
                    StartPeerChatPair(s, target);
                }
                else
                {
                    ResetToIdle(s, "また今度おしゃべりしよう");
                }
                return;
            }

            ResetToIdle(s, "待機中");
        }

        private void StartCaretakerCheer(ShrimpAgent caretaker, ShrimpAgent needy)
        {
            caretaker.ClearTargetAndPath();
            caretaker.Facing = IsoMath.VectorToIsoDirection4(needy.GridPos - caretaker.GridPos, caretaker.Facing);
            if (!needy.IsImmobilized)
                needy.Facing = IsoMath.VectorToIsoDirection4(caretaker.GridPos - needy.GridPos, needy.Facing);

            caretaker.ActivityState = ShrimpActivityState.Recreating;
            caretaker.CurrentSocialKind = SocialActivityKind.CaretakerHelp;
            caretaker.SocialTargetShrimpId = needy.Id;
            caretaker.ActionTimer = 2.2f;
            caretaker.Motion = ShrimpMotion.Idle;
            caretaker.SocialCooldown = 40f;
            caretaker.StatusText = $"{needy.Name}に寄り添って励まし中";

            bool wasImmobilized = needy.IsImmobilized;
            needy.Stamina = Mathf.Min(100f, needy.Stamina + 30f);
            needy.Fatigue = Mathf.Max(0f, needy.Fatigue - 22f);
            needy.Dissatisfaction = Mathf.Max(0f, needy.Dissatisfaction - 15f);
            needy.Happiness = needy.Satisfaction;
            if (wasImmobilized && needy.Stamina >= 20f && needy.Satisfaction >= 20f)
            {
                needy.IsImmobilized = false;
                ResetToIdle(needy, $"{caretaker.Name}の応援で復活！");
                caretaker.AddMilestoneMemory(DisplayDays, $"rescue_{needy.Id}_{Day}", $"倒れた{needy.Name}に寄り添って救出した");
                needy.AddMilestoneMemory(DisplayDays, $"rescued_{caretaker.Id}_{Day}", $"倒れた時に{caretaker.Name}が助けに来てくれた");
            }
            else
            {
                caretaker.AddMilestoneMemory(DisplayDays, "first_help", $"初めて仲間（{needy.Name}）を励ました");
            }

            ApplySocialAffinity(caretaker, needy, 20);
            caretaker.AddMemory(DisplayDays, $"{needy.Name}に寄り添って励ました");
            needy.AddMemory(DisplayDays, $"{caretaker.Name}に寄り添って励ましてもらった");
        }

        private void StartPeerChatPair(ShrimpAgent a, ShrimpAgent b)
        {
            a.ClearTargetAndPath();
            Reservations.ReleaseAllForShrimp(b.Id);
            b.ClearTargetAndPath();

            float chatDur = (a.Personality == ShrimpPersonality.Relaxed || b.Personality == ShrimpPersonality.Relaxed) ? 2.6f : 2.0f;
            a.Facing = IsoMath.VectorToIsoDirection4(b.GridPos - a.GridPos, a.Facing);
            b.Facing = IsoMath.VectorToIsoDirection4(a.GridPos - b.GridPos, b.Facing);

            a.ActivityState = ShrimpActivityState.Recreating;
            a.CurrentSocialKind = SocialActivityKind.PeerChat;
            a.SocialTargetShrimpId = b.Id;
            a.ActionTimer = chatDur;
            a.Motion = ShrimpMotion.Idle;
            a.SocialCooldown = 65f;
            a.StatusText = $"{b.Name}とおしゃべり中";

            b.ActivityState = ShrimpActivityState.Recreating;
            b.CurrentSocialKind = SocialActivityKind.PeerChat;
            b.SocialTargetShrimpId = a.Id;
            b.ActionTimer = chatDur;
            b.Motion = ShrimpMotion.Idle;
            b.SocialCooldown = 65f;
            b.StatusText = $"{a.Name}とおしゃべり中";

            ApplySocialAffinity(a, b, 12);
            a.AddMemory(DisplayDays, $"{b.Name}とおしゃべりした");
            b.AddMemory(DisplayDays, $"{a.Name}とおしゃべりした");
        }

        private void ApplySocialAffinity(ShrimpAgent a, ShrimpAgent b, int delta)
        {
            int prevA = a.GetAffinity(b.Id);
            int nextA = a.AddAffinity(b.Id, delta);
            int prevB = b.GetAffinity(a.Id);
            int nextB = b.AddAffinity(a.Id, delta);

            if (prevA < ShrimpAgent.CloseFriendThreshold && nextA >= ShrimpAgent.CloseFriendThreshold)
            {
                if (!a.AddMilestoneMemory(DisplayDays, "first_friend", $"{b.Name}と初めての仲良しになった"))
                    a.AddMemory(DisplayDays, $"{b.Name}と大の仲良しになった");
                else
                    AddEventLog($"{a.Name}と{b.Name}が仲良しになりました");
            }
            if (prevB < ShrimpAgent.CloseFriendThreshold && nextB >= ShrimpAgent.CloseFriendThreshold)
            {
                if (!b.AddMilestoneMemory(DisplayDays, "first_friend", $"{a.Name}と初めての仲良しになった"))
                    b.AddMemory(DisplayDays, $"{a.Name}と大の仲良しになった");
            }
        }

        private void RecordFirstJobMilestone(ShrimpAgent s, string workSummary)
        {
            if (s != null && !s.HasMilestoneKey("first_job"))
                s.AddMilestoneMemory(DisplayDays, "first_job", $"初めての仕事（{workSummary}）をやり遂げた");
        }

        private bool CanAccessBuilding(Vector2 from, BuildingInstance b) =>
            Pathfinder.FindNearestWalkableAroundFootprint(b.GridX, b.GridY, b.Width, b.Height,
                Vector2Int.RoundToInt(from)).HasValue;

        private bool TryStartPathToBuilding(ShrimpAgent s, BuildingInstance b, ShrimpActivityState nextState, string status)
        {
            Vector2Int start = new Vector2Int(Mathf.RoundToInt(s.GridPos.x), Mathf.RoundToInt(s.GridPos.y));
            Vector2Int? goal = Pathfinder.FindNearestWalkableAroundFootprint(b.GridX, b.GridY, b.Width, b.Height, start);
            if (!goal.HasValue) return false;
            if (!Pathfinder.FindPath(start, goal.Value, s.Path, carrying: s.IsCarrying)) return false;

            s.TargetBuildingId = b.InstanceId;
            s.PathIndex = 0;
            s.ActivityState = nextState;
            s.StatusText = status;
            return true;
        }

        private BuildingInstance FindNearestActiveBuilding(Vector2 fromPos, string defId = null,
            Func<BuildingInstance, bool> predicate = null, string stock = null, bool includeReserved = false)
        {
            BuildingInstance best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                if (defId != null && b.DefId != defId) continue;
                if (predicate != null && !predicate(b)) continue;
                if (stock != null && b.GetStored(stock) <= (includeReserved ? 0 : Reservations.GetReservedStock(b.InstanceId, stock))) continue;
                float d = (b.FootprintCenterGrid - fromPos).sqrMagnitude;
                if (d < bestDist && CanAccessBuilding(fromPos, b))
                {
                    bestDist = d;
                    best = b;
                }
            }
            return best;
        }

        private bool TryDispatchEat(ShrimpAgent s)
        {
            // Prefer dining building if warehouse food exists; fall back to hydration/wild foraging so idle colonies don't starve
            bool hasFlour = GetTotalStock("koromo_flour") > 0;
            bool hasWheat = GetTotalStock("koromo_wheat") > 0;
            bool hasWater = GetTotalStock("purupuru_water") > 4;
            string foodId = hasFlour ? "koromo_flour" : (hasWheat ? "koromo_wheat" : (hasWater ? "purupuru_water" : null));

            if (!string.IsNullOrEmpty(foodId))
            {
                var dining = FindNearestActiveBuilding(s.GridPos, "dining");
                var wh = FindNearestActiveBuilding(s.GridPos, "warehouse", stock: foodId);
                var target = dining ?? wh;
                if (target != null && wh != null && Reservations.TryReserveStock(wh.InstanceId, foodId, s.Id, 1, wh.GetStored(foodId)))
                {
                    s.PendingResourceId = foodId;
                    s.PendingAmount = wh.InstanceId;
                    if (TryStartPathToBuilding(s, target, ShrimpActivityState.MovingToEat, "食事へ向かっています"))
                        return true;
                    Reservations.ReleaseAllForShrimp(s.Id);
                }
            }

            // Wild foraging fallback when colony food stores are exhausted
            s.PendingResourceId = "wild_forage";
            s.PendingAmount = -1;
            s.ActivityState = ShrimpActivityState.Eating;
            s.ActionTimer = 2.2f;
            s.Motion = ShrimpMotion.Eat;
            s.StatusText = "野草をつまみ食い中";
            return true;
        }

        private void FinishEating(ShrimpAgent s)
        {
            string foodId = string.IsNullOrEmpty(s.PendingResourceId) ? "koromo_flour" : s.PendingResourceId;
            if (foodId == "wild_forage")
            {
                s.LastMealQuality = 0;
                s.Hunger = Mathf.Max(0f, s.Hunger - 38f);
                s.Stamina = Mathf.Min(100f, s.Stamina + 12f);
                float minDis = 100f - ComputeComfortCeiling(s);
                if (s.Dissatisfaction > minDis)
                    s.Dissatisfaction = Mathf.Max(minDis, s.Dissatisfaction - 6f);
                s.Happiness = s.Satisfaction;
                ResetToIdle(s, "軽食で元気回復");
                return;
            }

            int whId = s.PendingAmount;
            var wh = GetBuilding(whId) ?? FindNearestActiveBuilding(s.GridPos, "warehouse", stock: foodId, includeReserved: true);
            if (wh != null && wh.RemoveStored(foodId, 1) > 0)
            {
                RecordFlow(foodId, 0, 0, 1);
                s.LastMealQuality = foodId == "koromo_flour" ? 2 : 1;
                int gain = Config.Resources.TryGetValue(foodId, out var r) ? r.foodValue : 40;
                s.Hunger = Mathf.Max(0f, s.Hunger - gain);
                s.Stamina = Mathf.Min(100f, s.Stamina + 20f);
                float disRelief = s.Personality == ShrimpPersonality.Foodie ? 26f : 18f;
                float minDis = 100f - ComputeComfortCeiling(s);
                s.Dissatisfaction = Mathf.Max(minDis, s.Dissatisfaction - disRelief);
                s.Happiness = s.Satisfaction;
                if (s.Personality == ShrimpPersonality.Foodie && foodId == "koromo_flour" && s.Memories.Count < 6)
                    s.AddMemory(DisplayDays, "おいしいころも粉をお腹いっぱい食べた");

                var mealVenue = GetBuilding(s.TargetBuildingId);
                if (mealVenue != null && mealVenue.DefId == "dining")
                {
                    if (mealVenue.OrganicWasteBuffer < 12)
                        mealVenue.OrganicWasteBuffer++;
                    else
                        Ecosystem.ColonyWaste = Mathf.Min(100f, Ecosystem.ColonyWaste + 1.5f);
                }
            }
            else
            {
                s.Hunger = Mathf.Max(0f, s.Hunger - 20f);
            }
            ResetToIdle(s, "満腹！");
        }

        private void AssignHomeIfAvailable(ShrimpAgent s)
        {
            if (s.HomeBuildingId >= 0)
            {
                var cur = GetBuilding(s.HomeBuildingId);
                if (cur != null && cur.State == BuildingState.Active) return;
                s.HomeBuildingId = -1;
            }

            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.DefId != "house" || b.State != BuildingState.Active) continue;
                int cap = Config.Buildings.TryGetValue(b.DefId, out var def) ? Math.Max(1, def.housingCapacity + (b.Renovated ? 3 : 0)) : 4;
                int occ = 0;
                for (int k = 0; k < Shrimp.Count; k++)
                    if (Shrimp[k].HomeBuildingId == b.InstanceId) occ++;

                if (occ < cap)
                {
                    s.HomeBuildingId = b.InstanceId;
                    return;
                }
            }
        }

        private void AssignHomelessShrimp()
        {
            for (int i = 0; i < Shrimp.Count; i++)
            {
                if (Shrimp[i].HomeBuildingId < 0)
                    AssignHomeIfAvailable(Shrimp[i]);
            }
        }

        private bool TryDispatchBath(ShrimpAgent s, string bathDefId)
        {
            var bath = FindNearestActiveBuilding(s.GridPos, bathDefId);
            if (bath == null || !Config.Buildings.TryGetValue(bath.DefId, out var def)) return false;
            if (!Reservations.TryReserveBuildingSlot(bath.InstanceId, s.Id, Math.Max(1, def.userCapacity))) return false;
            if (TryStartPathToBuilding(s, bath, ShrimpActivityState.MovingToSleep, $"{def.name}へリフレッシュ"))
                return true;
            Reservations.ReleaseAllForShrimp(s.Id);
            return false;
        }

        private bool TryDispatchSleep(ShrimpAgent s)
        {
            AssignHomeIfAvailable(s);
            BuildingInstance target = GetBuilding(s.HomeBuildingId);
            if (target == null || target.State != BuildingState.Active)
                target = FindNearestActiveBuilding(s.GridPos, "house") ?? FindNearestActiveBuilding(s.GridPos, "bathhouse") ?? FindNearestActiveBuilding(s.GridPos, "rest");

            if (target != null && Config.Buildings.TryGetValue(target.DefId, out var def))
            {
                if (Reservations.TryReserveBuildingSlot(target.InstanceId, s.Id, Math.Max(1, def.userCapacity)))
                {
                    if (TryStartPathToBuilding(s, target, ShrimpActivityState.MovingToSleep, $"{def.name}へ休憩に"))
                        return true;
                    Reservations.ReleaseAllForShrimp(s.Id);
                }
            }

            // If no house/rest slot is free, rest on spot briefly
            s.ActivityState = ShrimpActivityState.Sleeping;
            s.ActionTimer = 2.0f;
            s.Motion = ShrimpMotion.Sleep;
            s.StatusText = "うたた寝中";
            return true;
        }

        private bool TryDispatchRecreation(ShrimpAgent s)
        {
            var rec = FindNearestActiveBuilding(s.GridPos, "recreation");
            if (rec == null || !Config.Buildings.TryGetValue(rec.DefId, out var def)) return false;
            if (!Reservations.TryReserveBuildingSlot(rec.InstanceId, s.Id, def.userCapacity)) return false;
            if (TryStartPathToBuilding(s, rec, ShrimpActivityState.MovingToRecreation, "娯楽施設へ"))
                return true;
            Reservations.ReleaseAllForShrimp(s.Id);
            return false;
        }

        // Count both legs of a delivery. A pickup reserves stock at the source, not at the destination.
        private int IncomingAmount(int destination, string resource)
        {
            int total = 0;
            foreach (var sh in Shrimp)
            {
                if (sh.ActivityState == ShrimpActivityState.MovingToPickup &&
                    sh.PendingAmount == destination && sh.PendingResourceId == resource)
                    total += Reservations.GetShrimpStockReservation(sh.TargetBuildingId, resource, sh.Id);
                else if (sh.ActivityState == ShrimpActivityState.MovingToDeliver &&
                         sh.TargetBuildingId == destination && sh.CarriedResourceId == resource)
                    total += sh.CarriedAmount;
            }
            return total;
        }

        private void SettleConstructionHauls()
        {
            foreach (var sh in Shrimp)
            {
                bool pickup = sh.ActivityState == ShrimpActivityState.MovingToPickup;
                if (!pickup && sh.ActivityState != ShrimpActivityState.MovingToDeliver) continue;
                var site = GetBuilding(pickup ? sh.PendingAmount : sh.TargetBuildingId);
                if (site == null || (site.State != BuildingState.Planned && site.State != BuildingState.UnderConstruction))
                    continue;

                // The macro pass draws uncollected stock itself. Carried stock has already left the warehouse.
                if (pickup) ResetToIdle(sh, "建築資材の予約を解除");
                else FinishDelivery(sh);
            }
        }

        private bool TryDispatchConstruction(ShrimpAgent s)
        {
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Planned && b.State != BuildingState.UnderConstruction)
                    continue;
                if (!Config.Buildings.TryGetValue(b.DefId, out var def)) continue;

                if (!CanAccessBuilding(s.GridPos, b)) continue;
                bool allDelivered = true;
                for (int c = 0; c < (def.buildCost?.Count ?? 0); c++)
                {
                    var needed = def.buildCost[c];
                    int missing = needed.amount - b.GetDelivered(needed.resourceId);
                    if (missing <= 0) continue;
                    allDelivered = false;
                    int remaining = missing - IncomingAmount(b.InstanceId, needed.resourceId);
                    if (remaining <= 0) continue;
                    int amount = Math.Min(GetCarryCapacity(s), remaining);
                    var wh = FindNearestActiveBuilding(s.GridPos, "warehouse", stock: needed.resourceId);
                    if (wh != null)
                    {
                        int available = wh.GetStored(needed.resourceId) - Reservations.GetReservedStock(wh.InstanceId, needed.resourceId);
                        int take = Math.Min(amount, available);
                        if (take > 0 && Reservations.TryReserveStock(wh.InstanceId, needed.resourceId, s.Id, take, wh.GetStored(needed.resourceId)))
                        {
                            s.PendingResourceId = needed.resourceId;
                            s.PendingAmount = b.InstanceId; // destination building
                            if (TryStartPathToBuilding(s, wh, ShrimpActivityState.MovingToPickup, $"建築資材({Config.GetResourceName(needed.resourceId)})を取りに"))
                            {
                                b.State = BuildingState.UnderConstruction;
                                return true;
                            }
                            Reservations.ReleaseAllForShrimp(s.Id);
                        }
                    }
                }
                if (allDelivered)
                {
                    // All materials delivered -> perform construction work
                    if (Reservations.TryReserveBuildingSlot(b.InstanceId, s.Id, 2))
                    {
                        b.State = BuildingState.UnderConstruction;
                        if (TryStartPathToBuilding(s, b, ShrimpActivityState.MovingToBuildSite, $"{def.name}の建築へ"))
                            return true;
                        Reservations.ReleaseAllForShrimp(s.Id);
                    }
                }
            }
            return false;
        }

        private void FinishPickup(ShrimpAgent s)
        {
            var srcBuilding = GetBuilding(s.TargetBuildingId);
            if (srcBuilding == null)
            {
                ResetToIdle(s, "受取先が消失");
                return;
            }

            string resId = s.PendingResourceId;
            int reserved = Reservations.ConsumeStockReservation(srcBuilding.InstanceId, resId, s.Id);
            int reqAmt = reserved > 0 ? reserved : GetCarryCapacity(s);
            int taken;
            if (resId == "organic_waste")
            {
                taken = Math.Min(reqAmt, srcBuilding.OrganicWasteBuffer);
                srcBuilding.OrganicWasteBuffer -= taken;
            }
            else if (resId == "compost")
            {
                taken = Math.Min(reqAmt, srcBuilding.CompostReadyBuffer);
                srcBuilding.CompostReadyBuffer -= taken;
            }
            else
            {
                taken = srcBuilding.RemoveStored(resId, reqAmt);
            }
            if (taken <= 0)
            {
                ResetToIdle(s, "在庫なし");
                return;
            }

            s.CarriedResourceId = resId;
            s.CarriedAmount = taken;
            int destBuildingId = s.PendingAmount;
            // A pickup slot belongs to the source and must not travel with the cargo.
            if (destBuildingId == 0) Reservations.ReleaseAllForShrimp(s.Id);
            s.PendingAmount = 0;

            var dest = GetBuilding(destBuildingId);
            if (dest != null && TryStartPathToBuilding(s, dest, ShrimpActivityState.MovingToDeliver, $"{Config.GetResourceName(resId)}を運搬中"))
                return;

            TryDispatchDeliverToWarehouse(s);
        }

        private bool TryDispatchDeliverToWarehouse(ShrimpAgent s)
        {
            var wh = FindNearestActiveBuilding(s.GridPos, "warehouse");
            if (wh == null)
            {
                ResetToIdle(s, "倉庫待ち");
                return false;
            }
            return TryStartPathToBuilding(s, wh, ShrimpActivityState.MovingToDeliver, $"倉庫へ{Config.GetResourceName(s.CarriedResourceId)}を運搬中");
        }

        private void FinishDelivery(ShrimpAgent s)
        {
            var dest = GetBuilding(s.TargetBuildingId);
            if (dest == null || !s.IsCarrying)
            {
                ResetToIdle(s, "運搬完了");
                return;
            }

            if (dest.State == BuildingState.Planned || dest.State == BuildingState.UnderConstruction)
            {
                dest.AddDelivered(s.CarriedResourceId, s.CarriedAmount);
                RecordFlow(s.CarriedResourceId, 0, 0, s.CarriedAmount);
            }
            else if (s.CarriedResourceId == "compost" && dest.DefId == "farm")
            {
                dest.CompostBoostTimer = Mathf.Min(360f, dest.CompostBoostTimer + 180f * s.CarriedAmount);
                Ecosystem.CompostDeliveriesCount++;
                Ecosystem.UnlockDiscovery(this, "chain_waste_cycle");
                Ecosystem.ColonyWaste = Mathf.Max(0f, Ecosystem.ColonyWaste - 3f * s.CarriedAmount);
            }
            else if (s.CarriedResourceId == "organic_waste" && (dest.DefId == "compost_works" || dest.DefId == "waste_station"))
            {
                dest.OrganicWasteBuffer += s.CarriedAmount;
                Ecosystem.ColonyWaste = Mathf.Max(0f, Ecosystem.ColonyWaste - 2f * s.CarriedAmount);
            }
            else if (Config.Buildings.TryGetValue(dest.DefId, out var def) &&
                     def.category == "process" &&
                     dest.DefId != "warehouse" &&
                     s.CarriedResourceId == def.inputResource)
            {
                dest.InputBufferCount += s.CarriedAmount;
            }
            else
            {
                dest.AddStored(s.CarriedResourceId, s.CarriedAmount);
            }

            Delivered?.Invoke(new Shipment(s.Id, s.CarriedResourceId, s.CarriedAmount, dest.DefId));
            s.CarriedResourceId = string.Empty;
            s.CarriedAmount = 0;
            ResetToIdle(s, "資材を搬入完了");
        }

        public void SetBuildingEnabled(BuildingInstance building, bool enabled)
        {
            if (building == null || building.IsEnabled == enabled) return;
            building.IsEnabled = enabled;
            BuildingLayoutVersion++;
        }

        public event System.Action BuildingCompleted;
        public event System.Action ResidentCaredFor;

        private void CompleteBuilding(BuildingInstance b, BuildingDef def)
        {
            b.BuildProgress = b.BuildTimeSec;
            b.State = BuildingState.Active;
            b.CompletedAtSimTime = TotalSimSeconds;
            BuildingLayoutVersion++;
            if (b.DefId == "house") AssignHomelessShrimp();
            if (b.DefId == "farm") CheckFarm();
            AddEventLog($"{def.name}が完成しました");
            BuildingCompleted?.Invoke();
        }

        private void TickBuildingWork(ShrimpAgent s, float dt)
        {
            var b = GetBuilding(s.TargetBuildingId);
            if (b == null || (b.State != BuildingState.UnderConstruction && b.State != BuildingState.Planned))
            {
                ResetToIdle(s, "建築終了");
                return;
            }
            if (!Config.Buildings.TryGetValue(b.DefId, out var def))
            {
                ResetToIdle(s, "定義なし");
                return;
            }

            s.Motion = ShrimpMotion.Build;
            float mult = GetEffectiveWorkSpeed(s) / Math.Max(0.1f, DebugSettings.BuildTimeMultiplier);
            b.BuildProgress += dt * mult * (1f + Upgrades.GetModifiers(s.SpeciesId).BuildSpeedBonusPct * .01f);
            if (b.BuildProgress >= b.BuildTimeSec)
            {
                CompleteBuilding(b, def);
                s.AddMemory(DisplayDays, $"{def.name}を建てた");
                RecordFirstJobMilestone(s, $"{def.name}の建築");
                s.WorkSkill = Mathf.Min(2.0f, s.WorkSkill + 0.02f);
                ResetToIdle(s, $"{def.name}が完成！");
            }
        }

        private bool TryDispatchProcessInputSupply(ShrimpAgent s)
        {
            BuildingInstance bestB = null;
            BuildingDef bestDef = null;
            BuildingInstance bestWh = null;
            int bestNeed = 0;
            float bestRatio = float.MaxValue;

            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                if (!Config.Buildings.TryGetValue(b.DefId, out var def)) continue;
                if (def.category != "process" || string.IsNullOrEmpty(def.inputResource)) continue;
                if (b.InputBufferCount >= def.inputAmount * 2) continue;

                if (!string.IsNullOrEmpty(def.outputResource))
                {
                    int cap = GetResourceProductionCap(def.outputResource);
                    int cur = GetTotalStock(def.outputResource);
                    if (cur >= cap) continue;
                    float ratio = cur / (float)cap;
                    if (ratio >= bestRatio || !CanAccessBuilding(s.GridPos, b)) continue;

                    int need = def.inputAmount * 2 - b.InputBufferCount - IncomingAmount(b.InstanceId, def.inputResource);
                    if (need <= 0) continue;
                    var wh = FindNearestActiveBuilding(s.GridPos, "warehouse", stock: def.inputResource);
                    if (wh == null) continue;

                    bestRatio = ratio;
                    bestB = b;
                    bestDef = def;
                    bestWh = wh;
                    bestNeed = need;
                }
            }

            if (bestB != null && bestWh != null && bestDef != null)
            {
                int avail = bestWh.GetStored(bestDef.inputResource) - Reservations.GetReservedStock(bestWh.InstanceId, bestDef.inputResource);
                int take = Math.Min(GetCarryCapacity(s), Math.Min(avail, bestNeed));
                if (take > 0 && Reservations.TryReserveStock(bestWh.InstanceId, bestDef.inputResource, s.Id, take, bestWh.GetStored(bestDef.inputResource)))
                {
                    s.PendingResourceId = bestDef.inputResource;
                    s.PendingAmount = bestB.InstanceId;
                    if (TryStartPathToBuilding(s, bestWh, ShrimpActivityState.MovingToPickup, $"{bestDef.name}へ原料搬入"))
                        return true;
                    Reservations.ReleaseAllForShrimp(s.Id);
                }
            }
            return false;
        }

        private bool TryDispatchProcessWork(ShrimpAgent s)
        {
            BuildingInstance bestB = null;
            BuildingDef bestDef = null;
            float bestRatio = float.MaxValue;

            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                if (!Config.Buildings.TryGetValue(b.DefId, out var def)) continue;
                if (def.category != "process") continue;
                if (b.InputBufferCount < def.inputAmount) continue;
                if (b.OutputBufferCount >= def.storageCapacity) continue;

                if (!string.IsNullOrEmpty(def.outputResource))
                {
                    int cap = GetResourceProductionCap(def.outputResource);
                    int cur = GetTotalStock(def.outputResource);
                    if (cur >= cap) continue;
                    float ratio = cur / (float)cap;
                    if (ratio >= bestRatio || !CanAccessBuilding(s.GridPos, b)) continue;

                    if (!Reservations.HasAvailableBuildingSlot(b.InstanceId, Math.Max(1, def.maxWorkers)))
                        continue;

                    bestRatio = ratio;
                    bestB = b;
                    bestDef = def;
                }
            }

            if (bestB != null && bestDef != null &&
                Reservations.TryReserveBuildingSlot(bestB.InstanceId, s.Id, Math.Max(1, bestDef.maxWorkers)))
            {
                if (TryStartPathToBuilding(s, bestB, ShrimpActivityState.MovingToProcess, $"{bestDef.name}で加工へ"))
                    return true;
                Reservations.ReleaseAllForShrimp(s.Id);
            }
            return false;
        }

        private void TickProcessingWork(ShrimpAgent s, float dt)
        {
            var b = GetBuilding(s.TargetBuildingId);
            if (b == null || b.State != BuildingState.Active || !b.IsEnabled ||
                !Config.Buildings.TryGetValue(b.DefId, out var def))
            {
                ResetToIdle(s, "作業終了");
                return;
            }

            if (def.category == "gather")
            {
                s.Motion = ShrimpMotion.Gather;
                float envMult = 1.0f;
                if (b.DefId == "farm")
                {
                    if (WaterFlow.GreenhouseFarmIds.Contains(b.InstanceId)) envMult += 0.35f;
                    if (b.CompostBoostTimer > 0f) envMult += 0.35f;
                }
                b.ProductionProgress += dt * GetEffectiveWorkSpeed(s) * envMult;
                if (b.ProductionProgress >= Math.Max(0.5f, def.processTimeSec))
                {
                    b.ProductionProgress = 0f;
                    b.OutputBufferCount += def.outputAmount;
                    RecordFlow(def.outputResource, def.outputAmount, 0, 0);
                    s.CarriedResourceId = def.outputResource;
                    int take = Math.Min(GetCarryCapacity(s), b.OutputBufferCount);
                    b.OutputBufferCount -= take;
                    s.CarriedAmount = take;
                    s.WorkSkill = Mathf.Min(2.0f, s.WorkSkill + 0.01f);
                    RecordFirstJobMilestone(s, $"{def.name}での収穫");
                    Reservations.ReleaseAllForShrimp(s.Id);
                    s.ClearTargetAndPath();
                    if (!TryDispatchDeliverToWarehouse(s))
                        ResetToIdle(s, "採集完了");
                }
                return;
            }

            if (b.DefId == "compost_works")
            {
                if (b.OrganicWasteBuffer < 1 || b.CompostReadyBuffer >= 12)
                {
                    ResetToIdle(s, "堆肥待機");
                    return;
                }
                s.Motion = ShrimpMotion.Build;
                b.ProductionProgress += dt * GetEffectiveWorkSpeed(s);
                if (b.ProductionProgress >= 3.0f)
                {
                    b.ProductionProgress = 0f;
                    b.OrganicWasteBuffer--;
                    b.CompostReadyBuffer = Math.Min(12, b.CompostReadyBuffer + 2);
                    Ecosystem.ColonyWaste = Mathf.Max(0f, Ecosystem.ColonyWaste - 6f);
                    s.WorkSkill = Mathf.Min(2.0f, s.WorkSkill + 0.01f);
                    RecordFirstJobMilestone(s, "堆肥づくり");

                    int take = Math.Min(GetCarryCapacity(s), b.CompostReadyBuffer);
                    var farm = FindFarmNeedingCompost(s.GridPos);
                    if (take > 0 && farm != null)
                    {
                        b.CompostReadyBuffer -= take;
                        s.CarriedResourceId = "compost";
                        s.CarriedAmount = take;
                        Reservations.ReleaseAllForShrimp(s.Id);
                        s.ClearTargetAndPath();
                        if (!TryStartPathToBuilding(s, farm, ShrimpActivityState.MovingToDeliver, "農地へたい肥を運搬中"))
                        {
                            b.CompostReadyBuffer += take;
                            s.CarriedResourceId = string.Empty;
                            s.CarriedAmount = 0;
                            ResetToIdle(s, "堆肥完了");
                        }
                        return;
                    }
                    ResetToIdle(s, "堆肥が完成！");
                }
                return;
            }

            // Process building
            if (b.InputBufferCount < def.inputAmount)
            {
                ResetToIdle(s, "原料待ち");
                return;
            }

            s.Motion = ShrimpMotion.Build;
            float procMult = WaterFlow.PoweredBuildingIds.Contains(b.InstanceId) ? 1.40f : 1.0f;
            b.ProductionProgress += dt * GetEffectiveWorkSpeed(s) * procMult;
            if (b.ProductionProgress >= Math.Max(0.5f, def.processTimeSec))
            {
                b.ProductionProgress = 0f;
                b.InputBufferCount -= def.inputAmount;
                RecordFlow(def.inputResource, 0, 0, def.inputAmount);
                b.OutputBufferCount += def.outputAmount;
                RecordFlow(def.outputResource, 0, def.outputAmount, 0);
                s.WorkSkill = Mathf.Min(2.0f, s.WorkSkill + 0.01f);
                RecordFirstJobMilestone(s, $"{def.name}での加工");

                int take = Math.Min(GetCarryCapacity(s), b.OutputBufferCount);
                if (take > 0)
                {
                    b.OutputBufferCount -= take;
                    s.CarriedResourceId = def.outputResource;
                    s.CarriedAmount = take;
                    Reservations.ReleaseAllForShrimp(s.Id);
                    s.ClearTargetAndPath();
                    if (!TryDispatchDeliverToWarehouse(s))
                        ResetToIdle(s, "加工完了");
                    return;
                }
                ResetToIdle(s, $"{def.name}加工完了");
            }
        }

        private BuildingInstance FindFarmNeedingCompost(Vector2 fromPos)
        {
            BuildingInstance best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var f = Buildings[i];
                if (f.DefId != "farm" || f.State != BuildingState.Active || !f.IsEnabled) continue;
                if (f.CompostBoostTimer >= 120f) continue;
                float score = f.CompostBoostTimer + (f.FootprintCenterGrid - fromPos).magnitude * 0.25f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = f;
                }
            }
            return best;
        }

        private void RefreshCachedBuildingFlagsAndDecay(float dt)
        {
            _hasActiveWasteInfra = false;
            _hasActiveBathhouse = false;
            _hasActiveColdBath = false;
            _hasActiveClinic = false;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.CompostBoostTimer > 0f)
                    b.CompostBoostTimer = Mathf.Max(0f, b.CompostBoostTimer - dt);
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                switch (b.DefId)
                {
                    case "compost_works":
                    case "waste_station":
                        _hasActiveWasteInfra = true;
                        break;
                    case "bathhouse":
                        _hasActiveBathhouse = true;
                        break;
                    case "cold_bath":
                        _hasActiveColdBath = true;
                        break;
                    case "clinic":
                        _hasActiveClinic = true;
                        break;
                }
            }
        }

        private bool TryDispatchWasteAndCompostCycle(ShrimpAgent s)
        {
            if (!_hasActiveWasteInfra) return false;
            // 1. Haul ready compost from compost_works to an active farm needing fertilization
            var targetFarm = FindFarmNeedingCompost(s.GridPos);
            if (targetFarm != null)
            {
                for (int i = 0; i < Buildings.Count; i++)
                {
                    var cw = Buildings[i];
                    if (cw.DefId != "compost_works" || cw.State != BuildingState.Active || !cw.IsEnabled) continue;
                    int avail = cw.CompostReadyBuffer - Reservations.GetReservedStock(cw.InstanceId, "compost");
                    if (avail <= 0) continue;

                    int take = Math.Min(GetCarryCapacity(s), avail);
                    if (Reservations.TryReserveStock(cw.InstanceId, "compost", s.Id, take, cw.CompostReadyBuffer))
                    {
                        s.PendingResourceId = "compost";
                        s.PendingAmount = targetFarm.InstanceId;
                        if (TryStartPathToBuilding(s, cw, ShrimpActivityState.MovingToPickup, "堆肥施設からたい肥を回収へ"))
                            return true;
                        Reservations.ReleaseAllForShrimp(s.Id);
                    }
                }
            }

            // 2. Process organic waste into compost at compost_works
            for (int i = 0; i < Buildings.Count; i++)
            {
                var cw = Buildings[i];
                if (cw.DefId != "compost_works" || cw.State != BuildingState.Active || !cw.IsEnabled) continue;
                if (cw.OrganicWasteBuffer < 1 || cw.CompostReadyBuffer >= 12) continue;
                if (Reservations.TryReserveBuildingSlot(cw.InstanceId, s.Id, 1))
                {
                    if (TryStartPathToBuilding(s, cw, ShrimpActivityState.MovingToProcess, "堆肥施設でたい肥づくり"))
                        return true;
                    Reservations.ReleaseAllForShrimp(s.Id);
                }
            }

            // 3. Collect organic waste from dining -> compost_works (preferred) or waste_station, and waste_station -> compost_works
            var compostDest = FindNearestActiveBuilding(s.GridPos, "compost_works", b => b.IsEnabled && b.OrganicWasteBuffer < 10);
            var stationDest = FindNearestActiveBuilding(s.GridPos, "waste_station", b => b.IsEnabled && b.OrganicWasteBuffer < 16);

            for (int i = 0; i < Buildings.Count; i++)
            {
                var src = Buildings[i];
                if (src.State != BuildingState.Active || !src.IsEnabled) continue;
                if (src.DefId != "dining" && src.DefId != "waste_station") continue;

                var dest = src.DefId == "dining" ? (compostDest ?? stationDest) : compostDest;
                if (dest == null) continue;

                int avail = src.OrganicWasteBuffer - Reservations.GetReservedStock(src.InstanceId, "organic_waste");
                if (avail <= 0) continue;

                int take = Math.Min(GetCarryCapacity(s), avail);
                if (Reservations.TryReserveStock(src.InstanceId, "organic_waste", s.Id, take, src.OrganicWasteBuffer))
                {
                    s.PendingResourceId = "organic_waste";
                    s.PendingAmount = dest.InstanceId;
                    string label = src.DefId == "dining" ? "食堂の生ごみを回収へ" : "ごみ集積所から堆肥施設へ";
                    if (TryStartPathToBuilding(s, src, ShrimpActivityState.MovingToPickup, label))
                        return true;
                    Reservations.ReleaseAllForShrimp(s.Id);
                }
            }

            return false;
        }

        private bool TryDispatchOutputHaul(ShrimpAgent s)
        {
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Active || b.DefId == "warehouse") continue;
                if (!Config.Buildings.TryGetValue(b.DefId, out var def)) continue;
                if (string.IsNullOrEmpty(def.outputResource)) continue;

                int storedOut = b.GetStored(def.outputResource);
                if (b.OutputBufferCount <= 0 && storedOut <= 0) continue;

                if (Reservations.TryReserveBuildingSlot(b.InstanceId, s.Id, 1))
                {
                    s.PendingResourceId = def.outputResource;
                    if (TryStartPathToBuilding(s, b, ShrimpActivityState.MovingToPickup, $"{def.name}の生産物を回収へ"))
                    {
                        if (storedOut <= 0 && b.OutputBufferCount > 0)
                        {
                            int take = Math.Min(GetCarryCapacity(s), b.OutputBufferCount);
                            b.OutputBufferCount -= take;
                            b.AddStored(def.outputResource, take);
                        }
                        return true;
                    }
                    Reservations.ReleaseAllForShrimp(s.Id);
                }
            }
            return false;
        }

        private bool TryDispatchGatherBuildingWork(ShrimpAgent s)
        {
            BuildingInstance bestB = null;
            BuildingDef bestDef = null;
            float bestRatio = float.MaxValue;

            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                if (!Config.Buildings.TryGetValue(b.DefId, out var def)) continue;
                if (def.category != "gather") continue;
                if (b.OutputBufferCount >= def.storageCapacity) continue;

                int cap = GetResourceProductionCap(def.outputResource);
                int cur = GetTotalStock(def.outputResource);
                if (!string.IsNullOrEmpty(def.outputResource) && cur >= cap)
                    continue;
                float ratio = cur / (float)Math.Max(1, cap);
                if (ratio >= bestRatio || !CanAccessBuilding(s.GridPos, b)) continue;

                if (!Reservations.HasAvailableBuildingSlot(b.InstanceId, Math.Max(1, def.maxWorkers)))
                    continue;

                bestRatio = ratio;
                bestB = b;
                bestDef = def;
            }

            if (bestB != null && bestDef != null &&
                Reservations.TryReserveBuildingSlot(bestB.InstanceId, s.Id, Math.Max(1, bestDef.maxWorkers)))
            {
                if (TryStartPathToBuilding(s, bestB, ShrimpActivityState.MovingToProcess, $"{bestDef.name}へ作業に"))
                    return true;
                Reservations.ReleaseAllForShrimp(s.Id);
            }
            return false;
        }

        private readonly List<(TerrainType t, int score)> _gatherPriorities = new(3);

        private bool TryDispatchNaturalGather(ShrimpAgent s, bool woodOnly = false)
        {
            if (!Pathfinder.HasBudget) return false;

            _gatherPriorities.Clear();
            if (woodOnly) _gatherPriorities.Add((TerrainType.Forest,0));
            else ChooseGatherPriority();
            Vector2Int start = new Vector2Int(Mathf.RoundToInt(s.GridPos.x), Mathf.RoundToInt(s.GridPos.y));

            for (int p = 0; p < _gatherPriorities.Count; p++)
            {
                TerrainType targetTerrain = _gatherPriorities[p].t;
                var nodes = Map.GetNodesForTerrain(targetTerrain);
                if (nodes == null || nodes.Count == 0) continue;

                // Explorer prefers farther unreserved nodes (>= 8 tiles) while standard workers take nearest
                bool isExplorer = s.Personality == ShrimpPersonality.Explorer;
                Vector2Int bestNode = new Vector2Int(-1, -1);
                Vector2Int bestAdj = new Vector2Int(-1, -1);
                int bestDist = isExplorer ? -1 : int.MaxValue;

                for (int i = 0; i < nodes.Count; i++)
                {
                    var node = nodes[i];
                    var t = Map.GetTile(node.x, node.y);
                    if (t.Terrain != targetTerrain || t.ResourceRemaining <= 0) continue;
                    if (Reservations.IsTileNodeReserved(node, 1, Map.Width)) continue;

                    int d = Math.Abs(node.x - start.x) + Math.Abs(node.y - start.y);
                    if (isExplorer)
                    {
                        if (d <= bestDist || d > 24) continue;
                    }
                    else
                    {
                        if (d >= bestDist) continue;
                    }

                    var adj = Pathfinder.FindNearestWalkableAdjacent(node, start);
                    if (!adj.HasValue) continue;

                    bestDist = d;
                    bestNode = node;
                    bestAdj = adj.Value;
                }

                if (bestNode.x >= 0 && Reservations.TryReserveTileNode(bestNode, s.Id, 1, Map.Width))
                {
                    if (Pathfinder.FindPath(start, bestAdj, s.Path))
                    {
                        s.TargetTile = bestNode;
                        s.PendingResourceId = WorldMap.GetGatherResourceForTerrain(targetTerrain);
                        s.PathIndex = 0;
                        s.ActivityState = ShrimpActivityState.MovingToGatherNode;
                        s.StatusText = $"{Config.GetResourceName(s.PendingResourceId)}を採集へ";
                        return true;
                    }
                    Reservations.ReleaseAllForShrimp(s.Id);
                    if (!Pathfinder.HasBudget) return false;
                }
            }
            return false;
        }

        private void ChooseGatherPriority()
        {
            // Prioritize raw materials directly required by pending construction sites (both stone and lumber)
            int neededStoneConst = 0;
            int neededLumberConst = 0;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if ((b.State == BuildingState.Planned || b.State == BuildingState.UnderConstruction) &&
                    Config.Buildings.TryGetValue(b.DefId, out var def))
                {
                    var rem = b.GetNextNeededConstructionMaterial(def);
                    if (rem != null)
                    {
                        if (rem.resourceId == "raw_stone") neededStoneConst += rem.amount;
                        else if (rem.resourceId == "lumber") neededLumberConst += rem.amount;
                    }
                }
            }

            // Score raw stocks alongside downstream processed stocks so one chain doesn't starve the factory
            int woodScore = GetTotalStock("raw_wood") + GetTotalStock("lumber") - neededLumberConst * 2;
            int waterScore = GetTotalStock("raw_water") + GetTotalStock("purupuru_water");
            int stoneScore = GetTotalStock("raw_stone") + GetTotalStock("life_crystal") * 3 - neededStoneConst * 4;

            var list = _gatherPriorities;
            if (GetTotalStock("raw_wood") < GetResourceProductionCap("raw_wood") || neededLumberConst > 0)
                list.Add((TerrainType.Forest, woodScore));
            if (GetTotalStock("raw_water") < GetResourceProductionCap("raw_water"))
                list.Add((TerrainType.Water, waterScore));
            if (GetTotalStock("raw_stone") < GetResourceProductionCap("raw_stone") || neededStoneConst > 0)
                list.Add((TerrainType.Rock, stoneScore));

            if (list.Count > 1) list.Sort((a, b) => a.score.CompareTo(b.score));
        }

        private void FinishGatherNode(ShrimpAgent s)
        {
            string resId = s.PendingResourceId;
            int taken = Map.GatherFromNode(s.TargetTile.x, s.TargetTile.y, GetCarryCapacity(s));
            if (taken <= 0 || string.IsNullOrEmpty(resId))
            {
                ResetToIdle(s, "資源が枯渇");
                return;
            }

            RecordFlow(resId, taken, 0, 0);
            s.CarriedResourceId = resId;
            s.CarriedAmount = taken;
            float skillGain = s.Personality == ShrimpPersonality.Explorer ? 0.0075f : 0.005f;
            s.WorkSkill = Mathf.Min(2.0f, s.WorkSkill + skillGain);
            RecordFirstJobMilestone(s, $"{Config.GetResourceName(resId)}の採集");
            Reservations.ReleaseAllForShrimp(s.Id);
            s.ClearTargetAndPath();

            if (!TryDispatchDeliverToWarehouse(s))
                ResetToIdle(s, "運搬先なし");
        }

        private void TryDispatchWander(ShrimpAgent s)
        {
            Vector2Int start = new Vector2Int(Mathf.RoundToInt(s.GridPos.x), Mathf.RoundToInt(s.GridPos.y));
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int gx = Mathf.Clamp(start.x + NextRngRange(-5, 6), 4, Map.Width - 5);
                int gy = Mathf.Clamp(start.y + NextRngRange(-5, 6), 4, Map.Height - 5);
                if (!Map.GetTile(gx, gy).IsWalkable) continue;
                if (Pathfinder.FindPath(start, new Vector2Int(gx, gy), s.Path))
                {
                    s.PathIndex = 0;
                    s.ActivityState = ShrimpActivityState.Wandering;
                    s.StatusText = "お散歩中";
                    return;
                }
            }
            s.IdleWaitTimer = 0.8f;
            s.StatusText = "のんびり待機中";
        }

        public SaveDataV1 CaptureSaveData()
        {
            var data = new SaveDataV1
            {
                schemaVersion = SaveManager.CurrentSchemaVersion,
                population = Shrimp.Count,
                hasSlotSnapshot = true,
                hasTickSnapshot = true,
                lastHandProcess = LastHandProcess,
                averageSatisfaction = AverageSatisfaction,
                stageId = CurrentStage != null ? CurrentStage.id : "stage1_koromo_canal",
                isStageCleared = IsStageCleared,
                clearedAtSimSeconds = ClearedAtSimSeconds,
                clearHoldProgressSec = ClearHoldProgressSec,
                mapWidth = Map.Width,
                mapHeight = Map.Height,
                mapSeed = Map.Seed,
                totalSimSeconds = TotalSimSeconds,
                villageSeconds = VillageSeconds,
                hasVillageDates = true,
                missionStep = (int)Mission,
                settlementSeconds = SettlementSeconds,
                villageNews = VillageNews,
                villageGarden = GardenStory,
                naturalPathsFormedCount = NaturalPathsFormedCount,
                friendMovesCount = FriendMovesCount,
                driftBottlesFoundCount = DriftBottlesFoundCount,
                shrimpTrainsFormedCount = ShrimpTrainsFormedCount,
                activeEventKind = ActiveEventKind,
                eventResidentId = EventResidentId,
                eventFriendId = EventFriendId,
                activeEventHeadline = ActiveEventHeadline,
                activeEventTimer = ActiveEventTimer,
                dramaEventCooldown = _dramaEventCooldown,
                dramaAccum = _dramaAccum,
                friendMoveAccum = _friendMoveAccum,
                trainNoticeCooldown = _trainNoticeCooldown,
                day = Day,
                timeOfDay = TimeOfDay,
                simSpeed = SimSpeed,
                hasSimSpeed = true,
                nextBuildingId = _nextBuildingId,
                nextShrimpId = _nextShrimpId,
                nextOrderId = Factory.NextOrderId,
                totalProducedCount = Factory.TotalProducedCount,
                aiStartCursor = _aiStartCursor,
                rngState = _rngState,
                colonyWaste = Ecosystem.ColonyWaste,
                routeSampleRemaining = Map.Waterways.RouteSampleRemaining,
                waterFlowAccum = WaterFlow.AccumSec,
                ecosystemEvalAccum = Ecosystem.EvalAccum,
                compostDeliveriesCount = Ecosystem.CompostDeliveriesCount,
                completedExpeditionsCount = Expeditions.CompletedExpeditionsCount,
                nextExpeditionId = Expeditions.NextExpeditionId,
                automationPolicy = new AutomationPolicy
                {
                    AllowAutoBuild = Policy.AllowAutoBuild,
                    AllowAutoWaterway = Policy.AllowAutoWaterway,
                    AllowAutoProduce = Policy.AllowAutoProduce
                }
            };

            // Save tile overrides and 3-layer waterway layout relative to seed
            var baseline = new WorldMap(Map.Width, Map.Height, Map.Seed);
            for (int y = 0; y < Map.Height; y++)
            {
                for (int x = 0; x < Map.Width; x++)
                {
                    var cur = Map.GetTile(x, y);
                    var bas = baseline.GetTile(x, y);
                    if (cur.Terrain != bas.Terrain || cur.ResourceRemaining != bas.ResourceRemaining || cur.ResourceRegenTimer > 0.01f)
                    {
                        data.tileOverrides.Add(new SavedTileOverride
                        {
                            x = x,
                            y = y,
                            terrain = (int)cur.Terrain,
                            remaining = cur.ResourceRemaining,
                            regenTimer = cur.ResourceRegenTimer
                        });
                    }
                    foreach (WaterwayLayer layer in new[] { WaterwayLayer.Underground, WaterwayLayer.Surface, WaterwayLayer.Elevated })
                    {
                        if (Map.Waterways.HasWaterway(x, y, layer))
                        {
                            var wc = Map.Waterways.GetCell(x, y, layer);
                            data.waterways.Add(new SavedWaterwayTile
                            {
                                x = x,
                                y = y,
                                layer = (int)layer,
                                routeOverflow = Map.Waterways.RouteOverflow(x, y, layer),
                                hasGate = wc.HasGate,
                                flowX = wc.FlowDirX,
                                flowY = wc.FlowDirY,
                                hasWaterProps = true,
                                waterQuality = wc.WaterQuality,
                                waterTemp = wc.WaterTemp,
                                hasMist = wc.HasMist,
                                isLoop = wc.IsLoopTile,
                                flowSpeed = wc.FlowSpeed
                            });
                        }
                    }
                    float heat = Map.Waterways.GetOffRoadHeat(x, y);
                    int steps = Map.Waterways.GetOffRoadFootsteps(x, y);
                    if (heat > 0.001f || steps > 0)
                        data.offRoadHeat.Add(new SavedHeatTile { x = x, y = y, heat = heat, footsteps = steps });
                }
            }

            foreach (string upgId in Upgrades.UnlockedIds)
                data.unlockedUpgrades.Add(upgId);
            foreach (string msId in ClaimedColonyMilestones)
                data.claimedColonyMilestones.Add(msId);
            foreach (string cid in Ecosystem.DiscoveredCodex)
                data.discoveredCodex.Add(cid);
            for (int ei = 0; ei < Expeditions.ActiveExpeditions.Count; ei++)
            {
                var ex = Expeditions.ActiveExpeditions[ei];
                data.activeExpeditions.Add(new ExpeditionRecord
                {
                    ExpeditionId = ex.ExpeditionId,
                    ShrimpId = ex.ShrimpId,
                    Direction = ex.Direction,
                    Scale = ex.Scale,
                    ElapsedSec = ex.ElapsedSec,
                    DurationSec = ex.DurationSec,
                    MidLetterSent = ex.MidLetterSent,
                    IsThawedBonus = ex.IsThawedBonus,
                    ResourceFocus = ex.ResourceFocus,
                    AutoRedispatch = ex.AutoRedispatch
                });
            }
            for (int hi = 0; hi < Expeditions.History.Count; hi++)
                data.expeditionHistory.Add(Expeditions.History[hi]);

            foreach (var b in Buildings)
            {
                var sb = new SavedBuildingData
                {
                    instanceId = b.InstanceId,
                    defId = b.DefId,
                    gridX = b.GridX,
                    gridY = b.GridY,
                    state = (int)b.State,
                    buildProgress = b.BuildProgress,
                    completedAt = b.CompletedAtSimTime,
                    productionProgress = b.ProductionProgress,
                    isEnabled = b.IsEnabled,
                    renovated = b.Renovated,
                    inputBufferCount = b.InputBufferCount,
                    outputBufferCount = b.OutputBufferCount,
                    organicWasteBuffer = b.OrganicWasteBuffer,
                    compostReadyBuffer = b.CompostReadyBuffer,
                    compostBoostTimer = b.CompostBoostTimer
                };
                foreach (var kv in b.DeliveredMaterials)
                    sb.deliveredMaterials.Add(new SavedResourceStack { resourceId = kv.Key, amount = kv.Value });
                foreach (var kv in b.LocalStorage)
                    sb.localStorage.Add(new SavedResourceStack { resourceId = kv.Key, amount = kv.Value });
                data.buildings.Add(sb);
            }

            foreach (var s in Shrimp)
            {
                var savedFriends = new List<SavedFriendshipData>();
                for (int fi = 0; fi < s.Friendships.Count; fi++)
                {
                    savedFriends.Add(new SavedFriendshipData
                    {
                        partnerId = s.Friendships[fi].PartnerId,
                        affinity = s.Friendships[fi].Affinity
                    });
                }
                var savedMilestones = new List<SavedMilestoneEntry>(s.MilestoneMemories.Count);
                for (int mi = 0; mi < s.MilestoneMemories.Count; mi++)
                {
                    string mKey = mi < s.MilestoneKeys.Count ? s.MilestoneKeys[mi] : string.Empty;
                    savedMilestones.Add(new SavedMilestoneEntry { key = mKey, text = s.MilestoneMemories[mi] });
                }
                var packedPath = new List<int>(s.Path.Count);
                for (int pi = 0; pi < s.Path.Count; pi++)
                    packedPath.Add(s.Path[pi].y * 1024 + s.Path[pi].x);
                int reservedAmt = 0;
                if (s.ActivityState == ShrimpActivityState.MovingToPickup && s.TargetBuildingId >= 0 && !string.IsNullOrEmpty(s.PendingResourceId))
                    reservedAmt = Reservations.GetShrimpStockReservation(s.TargetBuildingId, s.PendingResourceId, s.Id);
                else if (s.ActivityState == ShrimpActivityState.MovingToEat && s.PendingAmount > 0 && !string.IsNullOrEmpty(s.PendingResourceId))
                    reservedAmt = Reservations.GetShrimpStockReservation(s.PendingAmount, s.PendingResourceId, s.Id);

                data.shrimp.Add(new SavedShrimpData
                {
                    id = s.Id,
                    speciesId = s.SpeciesId,
                    name = s.Name,
                    gridX = s.GridPos.x,
                    gridY = s.GridPos.y,
                    facing = (int)s.Facing,
                    homeBuildingId = s.HomeBuildingId,
                    assignedJob = (int)s.AssignedJob,
                    activityState = (int)s.ActivityState,
                    targetBuildingId = s.TargetBuildingId,
                    targetTileX = s.TargetTile.x,
                    targetTileY = s.TargetTile.y,
                    pendingResourceId = s.PendingResourceId,
                    pendingAmount = s.PendingAmount,
                    reservedStockAmount = reservedAmt,
                    actionTimer = s.ActionTimer,
                    statusText = s.StatusText,
                    carriedResourceId = s.CarriedResourceId,
                    carriedAmount = s.CarriedAmount,
                    lastMealQuality = s.LastMealQuality,
                    hunger = s.Hunger,
                    fatigue = s.Fatigue,
                    stamina = s.Stamina,
                    dissatisfaction = s.Dissatisfaction,
                    isImmobilized = s.IsImmobilized,
                    currentLayer = (int)s.CurrentLayer,
                    happiness = s.Happiness,
                    workSkill = s.WorkSkill,
                    hygiene = s.Hygiene,
                    totonouBuffTimer = s.TotonouBuffTimer,
                    visitedHotBathRecently = s.VisitedHotBathRecently,
                    currentSocialKind = (int)s.CurrentSocialKind,
                    socialTargetShrimpId = s.SocialTargetShrimpId,
                    socialCooldown = s.SocialCooldown,
                    roleActionCooldown = s.RoleActionCooldown,
                    idleWaitTimer = s.IdleWaitTimer,
                    stuckTimer = s.StuckTimer,
                    presenceX = s.LastPresenceTile.x, presenceY = s.LastPresenceTile.y,
                    reservedBuildingSlot = Reservations.OwnsSlot(s.TargetBuildingId,s.Id),
                    inTrain = s.IsInShrimpTrain, motion = (int)s.Motion, animTime = s.AnimTime,
                    isFavorite = s.IsFavorite,
                    pathPacked = packedPath,
                    pathIndex = s.PathIndex,
                    memories = new List<string>(s.Memories),
                    milestoneMemories = new List<string>(s.MilestoneMemories),
                    milestoneEntries = savedMilestones,
                    friendships = savedFriends
                });
            }

            foreach (var o in Factory.Queue)
            {
                data.factoryOrders.Add(new FactoryOrder
                {
                    OrderId = o.OrderId,
                    FactoryBuildingId = o.FactoryBuildingId,
                    SpeciesId = o.SpeciesId,
                    ProgressSec = o.ProgressSec,
                    DurationSec = o.DurationSec,
                    MaterialsCommitted = o.MaterialsCommitted
                });
            }

            foreach (var kv in FlowStats)
            {
                data.flowStats.Add(new SavedFlowEntry
                {
                    resourceId = kv.Key,
                    gathered = kv.Value.Gathered,
                    processed = kv.Value.Processed,
                    consumed = kv.Value.Consumed
                });
            }

            foreach (var ev in EventLog)
                data.eventLog.Add(ev);

            return data;
        }

        public void RestoreFromSaveData(SaveDataV1 data)
        {
            Mission = Enum.IsDefined(typeof(VillageMission), data.missionStep) ? (VillageMission)data.missionStep : VillageMission.Free;
            LastHandProcess = data.hasTickSnapshot ? data.lastHandProcess : -100;
            if (data.hasTickSnapshot) AverageSatisfaction = data.averageSatisfaction;
            SelectStage(data.stageId, data.mapSeed);
            Map = new WorldMap(
                data.mapWidth > 0 ? data.mapWidth : WorldMap.DefaultSize,
                data.mapHeight > 0 ? data.mapHeight : WorldMap.DefaultSize,
                data.mapSeed);
            Pathfinder = new Pathfinder(Map);
            Reservations.ClearAll();
            Automation.ResetStats();
            WaterFlow.Reset();
            Ecosystem.Reset();
            Expeditions.Reset();

            if (data.tileOverrides != null)
            {
                foreach (var ov in data.tileOverrides)
                    Map.SetTerrain(ov.x, ov.y, (TerrainType)ov.terrain, ov.remaining, ov.regenTimer);
                Map.RebuildNodeIndices();
            }

            if (data.offRoadHeat != null)
            {
                for (int i = 0; i < data.offRoadHeat.Count; i++)
                {
                    var ht = data.offRoadHeat[i];
                    if (ht != null)
                    {
                        Map.Waterways.SetOffRoadHeat(ht.x, ht.y, ht.heat);
                        if (ht.footsteps > 0)
                            Map.Waterways.SetOffRoadFootsteps(ht.x, ht.y, ht.footsteps);
                    }
                }
            }

            ClaimedColonyMilestones.Clear();
            if (data.claimedColonyMilestones != null)
            {
                for (int i = 0; i < data.claimedColonyMilestones.Count; i++)
                {
                    if (!string.IsNullOrEmpty(data.claimedColonyMilestones[i]))
                        ClaimedColonyMilestones.Add(data.claimedColonyMilestones[i]);
                }
            }

            if (data.schemaVersion >= 2 && data.waterways != null)
            {
                for (int y = 0; y < Map.Height; y++)
                    for (int x = 0; x < Map.Width; x++)
                        foreach (WaterwayLayer l in new[] { WaterwayLayer.Underground, WaterwayLayer.Surface, WaterwayLayer.Elevated })
                            Map.Waterways.SetWaterway(x, y, l, false);

                foreach (var w in data.waterways)
                {
                    var wl = (WaterwayLayer)w.layer;
                    Map.SetWaterway(w.x, w.y, wl, true);
                    if (w.hasGate) Map.Waterways.SetGate(w.x, w.y, wl, true);
                    if (w.flowX != 0 || w.flowY != 0)
                        Map.Waterways.SetFlowDirection(w.x, w.y, (sbyte)w.flowX, (sbyte)w.flowY, wl);
                    if (w.hasWaterProps)
                    {
                        float spd = w.flowSpeed > 0.1f ? w.flowSpeed : 1.0f;
                        Map.Waterways.SetWaterProperties(w.x, w.y, w.waterQuality, w.waterTemp, w.hasMist, w.isLoop, spd, wl);
                    }
                }
            }
            Map.Waterways.RestoreRouteSample(data.routeSampleRemaining, data.waterways);
            WaterwayVersion++;

            Upgrades.RestoreUnlocked(data.unlockedUpgrades, Config);
            Policy = data.automationPolicy ?? new AutomationPolicy();
            IsStageCleared = data.isStageCleared;
            ClearedAtSimSeconds = data.clearedAtSimSeconds;
            ClearHoldProgressSec = data.clearHoldProgressSec;

            Buildings.Clear();
            _buildingById.Clear();
            foreach (var sb in data.buildings)
            {
                Config.Buildings.TryGetValue(sb.defId, out var def);
                int bw = def != null ? def.width : 1;
                int bh = def != null ? def.height : 1;
                var b = new BuildingInstance
                {
                    InstanceId = sb.instanceId,
                    DefId = sb.defId,
                    GridX = sb.gridX,
                    GridY = sb.gridY,
                    Width = bw,
                    Height = bh,
                    State = (BuildingState)sb.state,
                    BuildProgress = sb.buildProgress,
                    CompletedAtSimTime = data.hasTickSnapshot ? sb.completedAt : -999f,
                    BuildTimeSec = def != null ? def.buildTimeSec : 5f,
                    ProductionProgress = sb.productionProgress,
                    IsEnabled = sb.isEnabled,
                    Renovated = sb.renovated,
                    InputBufferCount = sb.inputBufferCount,
                    OutputBufferCount = sb.outputBufferCount,
                    OrganicWasteBuffer = sb.organicWasteBuffer,
                    CompostReadyBuffer = sb.compostReadyBuffer,
                    CompostBoostTimer = sb.compostBoostTimer
                };
                if (sb.deliveredMaterials != null)
                    foreach (var m in sb.deliveredMaterials)
                        b.DeliveredMaterials[m.resourceId] = m.amount;
                if (sb.localStorage != null)
                    foreach (var m in sb.localStorage)
                        b.LocalStorage[m.resourceId] = m.amount;
                Buildings.Add(b);
                _buildingById[b.InstanceId] = b;
                Map.SetBuildingFootprint(b.GridX, b.GridY, b.Width, b.Height, b.InstanceId);
            }

            Shrimp.Clear();
            _shrimpById.Clear();
            foreach (var ss in data.shrimp)
            {
                var agent = new ShrimpAgent
                {
                    Id = ss.id,
                    SpeciesId = ss.speciesId,
                    Name = ss.name,
                    GridPos = new Vector2(ss.gridX, ss.gridY),
                    Facing = (IsoDirection)ss.facing,
                    HomeBuildingId = ss.homeBuildingId,
                    AssignedJob = (JobType)ss.assignedJob,
                    TargetBuildingId = ss.targetBuildingId,
                    TargetTile = new Vector2Int(ss.targetTileX, ss.targetTileY),
                    PendingResourceId = ss.pendingResourceId ?? string.Empty,
                    PendingAmount = ss.pendingAmount,
                    ActionTimer = ss.actionTimer,
                    StatusText = string.IsNullOrEmpty(ss.statusText) ? "待機中" : ss.statusText,
                    CarriedResourceId = ss.carriedResourceId ?? string.Empty,
                    CarriedAmount = ss.carriedAmount,
                    LastMealQuality = Mathf.Clamp(ss.lastMealQuality, 0, 2),
                    Hunger = ss.hunger,
                    Fatigue = ss.fatigue,
                    Stamina = ss.stamina > 0f || ss.isImmobilized ? ss.stamina : 100f,
                    Dissatisfaction = ss.dissatisfaction,
                    IsImmobilized = ss.isImmobilized,
                    CurrentLayer = (WaterwayLayer)ss.currentLayer,
                    Happiness = ss.happiness,
                    WorkSkill = ss.workSkill > 0f ? ss.workSkill : 1.0f,
                    Hygiene = ss.hygiene > 0f ? ss.hygiene : 100f,
                    TotonouBuffTimer = ss.totonouBuffTimer,
                    VisitedHotBathRecently = ss.visitedHotBathRecently,
                    CurrentSocialKind = (SocialActivityKind)ss.currentSocialKind,
                    SocialTargetShrimpId = ss.socialTargetShrimpId,
                    SocialCooldown = ss.socialCooldown,
                    RoleActionCooldown = ss.roleActionCooldown,
                    IdleWaitTimer = ss.idleWaitTimer,
                    StuckTimer = ss.stuckTimer,
                    IsFavorite = ss.isFavorite,
                    AnimTime = ss.animTime,
                    IsInShrimpTrain = ss.inTrain,
                    LastPresenceTile = data.hasTickSnapshot ? new Vector2Int(ss.presenceX,ss.presenceY) : new Vector2Int(
                        Mathf.Clamp(Mathf.RoundToInt(ss.gridX), 0, Map.Width - 1),
                        Mathf.Clamp(Mathf.RoundToInt(ss.gridY), 0, Map.Height - 1)),
                    ActivityState = ss.isImmobilized ? ShrimpActivityState.Immobilized : (ShrimpActivityState)ss.activityState
                };
                if (ss.pathPacked != null && ss.pathPacked.Count > 0)
                {
                    for (int pi = 0; pi < ss.pathPacked.Count; pi++)
                    {
                        int packed = ss.pathPacked[pi];
                        int px = packed % 1024;
                        int py = packed / 1024;
                        agent.Path.Add(new Vector2Int(px, py));
                    }
                    agent.PathIndex = Mathf.Clamp(ss.pathIndex, 0, agent.Path.Count);
                }
                if (ss.memories != null)
                {
                    for (int m = 0; m < ss.memories.Count; m++)
                        agent.Memories.Add(VillageDate(ss.memories[m], data));
                }
                if (ss.milestoneEntries != null && ss.milestoneEntries.Count > 0)
                {
                    for (int m = 0; m < ss.milestoneEntries.Count; m++)
                    {
                        var me = ss.milestoneEntries[m];
                        if (me != null)
                            agent.RestoreMilestoneEntry(me.key, VillageDate(me.text, data));
                    }
                }
                else if (ss.milestoneMemories != null)
                {
                    for (int m = 0; m < ss.milestoneMemories.Count; m++)
                        agent.RestoreMilestoneMemory(VillageDate(ss.milestoneMemories[m], data));
                }
                if (ss.friendships != null)
                {
                    for (int fi = 0; fi < ss.friendships.Count; fi++)
                    {
                        var f = ss.friendships[fi];
                        if (f != null && f.partnerId > 0 && f.affinity > 0)
                            agent.Friendships.Add(new ShrimpFriendship { PartnerId = f.partnerId, Affinity = Mathf.Clamp(f.affinity, 0, 100) });
                    }
                }
                Shrimp.Add(agent);
                _shrimpById[agent.Id] = agent;
            }

            // Second pass: restore active reservations & fallback paths with full shrimp registry & boosted path budget
            int origBudget = Pathfinder.MaxFreshSearchesPerTick;
            try
            {
                Pathfinder.MaxFreshSearchesPerTick = Math.Max(origBudget, Math.Max(256, Shrimp.Count * 2));
                for (int i = 0; i < Shrimp.Count; i++)
                {
                    int resAmt = i < data.shrimp.Count && data.shrimp[i] != null ? data.shrimp[i].reservedStockAmount : 0;
                    RestoreShrimpStateAfterLoad(Shrimp[i], resAmt);
                    // A newly assigned path can still have Idle motion until its first movement tick.
                    var saved = data.shrimp[i];
                    // A worker and a hauler can share the same site. Restore ownership independent of list order.
                    if (data.hasSlotSnapshot && saved!=null && !Shrimp[i].IsImmobilized &&
                        saved.targetBuildingId==Shrimp[i].TargetBuildingId && GetBuilding(saved.targetBuildingId)!=null)
                        Reservations.RestoreSlot(saved.targetBuildingId,Shrimp[i].Id,saved.reservedBuildingSlot);
                    if (data.hasTickSnapshot && saved != null && saved.activityState == (int)Shrimp[i].ActivityState &&
                        Enum.IsDefined(typeof(ShrimpMotion),saved.motion))
                        Shrimp[i].Motion = (ShrimpMotion)saved.motion;
                }
            }
            finally
            {
                Pathfinder.MaxFreshSearchesPerTick = origBudget;
            }

            Factory.Queue.Clear();
            if (data.factoryOrders != null)
            {
                foreach (var o in data.factoryOrders)
                    Factory.Queue.Add(o);
            }
            Factory.NextOrderId = Math.Max(1, data.nextOrderId);
            Factory.TotalProducedCount = data.totalProducedCount;

            FlowStats.Clear();
            foreach (var r in Config.ResourceOrder)
                FlowStats[r.id] = new ResourceFlowRecord();
            if (data.flowStats != null)
            {
                foreach (var f in data.flowStats)
                {
                    FlowStats[f.resourceId] = new ResourceFlowRecord
                    {
                        Gathered = f.gathered,
                        Processed = f.processed,
                        Consumed = f.consumed
                    };
                }
            }

            TotalSimSeconds = data.totalSimSeconds;
            VillageSeconds = data.villageSeconds > 0 ? data.villageSeconds : Math.Max(0, data.totalSimSeconds);
            SettlementSeconds = data.hasTickSnapshot || data.settlementSeconds > 0 ? data.settlementSeconds : VillageSeconds;
            if (StandardGrowth && data.villageSeconds <= 0 && data.settlementSeconds <= 0)
                SettlementSeconds = Math.Max(SettlementSeconds, TimeForPopulation(Shrimp.Count + Factory.Queue.Count));
            VillageNews = RestoreNews(data);
            GardenStory = data.villageGarden ?? "";
            NaturalPathsFormedCount = Math.Max(0, data.naturalPathsFormedCount);
            FriendMovesCount = Math.Max(0, data.friendMovesCount);
            DriftBottlesFoundCount = Math.Max(0, data.driftBottlesFoundCount);
            ShrimpTrainsFormedCount = Math.Max(0, data.shrimpTrainsFormedCount);
            Announce(data.activeEventKind ?? "", data.activeEventHeadline ?? "", Math.Max(0f, data.activeEventTimer),
                data.eventResidentId, data.eventFriendId);
            _dramaEventCooldown = data.dramaEventCooldown > 0f ? data.dramaEventCooldown : 240f;
            _dramaAccum = Mathf.Max(0f, data.dramaAccum);
            _friendMoveAccum = Mathf.Max(0f, data.friendMoveAccum);
            _trainNoticeCooldown = Mathf.Max(0f, data.trainNoticeCooldown);
            Day = Math.Max(1, data.day);
            TimeOfDay = data.timeOfDay;
            SimSpeed = data.hasSimSpeed
                ? Mathf.Clamp(data.simSpeed, 0f, 8f)
                : (data.simSpeed > 0f ? data.simSpeed : 1.0f);
            _nextBuildingId = Math.Max(1, data.nextBuildingId);
            _nextShrimpId = Math.Max(1, data.nextShrimpId);
            _aiStartCursor = Shrimp.Count > 0 ? Mathf.Clamp(data.aiStartCursor, 0, Shrimp.Count - 1) : 0;
            _rngState = data.rngState != 0u ? data.rngState : 2026u;
            BuildingLayoutVersion++;

            EventLog.Clear();
            if (data.eventLog != null)
            {
                for (int i = 0; i < data.eventLog.Count; i++)
                    EventLog.Add(VillageDate(data.eventLog[i], data));
            }

            Ecosystem.ColonyWaste = data.colonyWaste;
            Ecosystem.EvalAccum = data.ecosystemEvalAccum;
            Ecosystem.CompostDeliveriesCount = data.compostDeliveriesCount;
            if (data.discoveredCodex != null)
            {
                for (int i = 0; i < data.discoveredCodex.Count; i++)
                    if (!string.IsNullOrEmpty(data.discoveredCodex[i]))
                        Ecosystem.DiscoveredCodex.Add(data.discoveredCodex[i]);
            }
            Expeditions.CompletedExpeditionsCount = data.completedExpeditionsCount;
            Expeditions.NextExpeditionId = Math.Max(1, data.nextExpeditionId);
            if (data.activeExpeditions != null)
            {
                for (int i = 0; i < data.activeExpeditions.Count; i++)
                    if (data.activeExpeditions[i] != null)
                        Expeditions.ActiveExpeditions.Add(data.activeExpeditions[i]);
            }
            if (data.expeditionHistory != null)
            {
                for (int i = 0; i < data.expeditionHistory.Count; i++)
                    if (!string.IsNullOrEmpty(data.expeditionHistory[i]))
                        Expeditions.History.Add(VillageDate(data.expeditionHistory[i], data));
            }
            WaterFlow.AccumSec = data.waterFlowAccum;
            WaterFlow.RestoreDerivedState(this);
            Ecosystem.RecomputeDerivedFlags(this);
            RefreshCachedBuildingFlagsAndDecay(0f);
            if (!data.hasTickSnapshot) UpdateShrimpTrains();
        }

        private void RestoreShrimpStateAfterLoad(ShrimpAgent s, int savedReservedStock = 0)
        {
            if (s.IsImmobilized)
            {
                s.ActivityState = ShrimpActivityState.Immobilized;
                s.Motion = ShrimpMotion.Idle;
                return;
            }

            switch (s.ActivityState)
            {
                case ShrimpActivityState.Idle:
                    s.Motion = ShrimpMotion.Idle;
                    break;

                case ShrimpActivityState.Wandering:
                    if (s.Path.Count > 0 && s.PathIndex < s.Path.Count)
                        s.Motion = ShrimpMotion.Walk;
                    else
                    {
                        s.ActivityState = ShrimpActivityState.Idle;
                        s.Motion = ShrimpMotion.Idle;
                    }
                    break;

                case ShrimpActivityState.MovingToGatherNode:
                    if (s.TargetTile.x >= 0 && Map.InBounds(s.TargetTile.x, s.TargetTile.y))
                    {
                        Reservations.TryReserveTileNode(s.TargetTile, s.Id, 1, Map.Width);
                        if (s.Path.Count > 0 && s.PathIndex < s.Path.Count)
                        {
                            s.Motion = s.IsCarrying ? ShrimpMotion.Carry : ShrimpMotion.Walk;
                            return;
                        }
                        Vector2Int start = new Vector2Int(Mathf.RoundToInt(s.GridPos.x), Mathf.RoundToInt(s.GridPos.y));
                        var adj = Pathfinder.FindNearestWalkableAdjacent(s.TargetTile, start);
                        if (adj.HasValue && Pathfinder.FindPath(start, adj.Value, s.Path))
                        {
                            s.PathIndex = 0;
                            s.Motion = s.IsCarrying ? ShrimpMotion.Carry : ShrimpMotion.Walk;
                            return;
                        }
                    }
                    ResetToIdle(s, s.StatusText);
                    break;

                case ShrimpActivityState.GatheringNode:
                    if (s.TargetTile.x >= 0 && Map.InBounds(s.TargetTile.x, s.TargetTile.y))
                    {
                        Reservations.TryReserveTileNode(s.TargetTile, s.Id, 1, Map.Width);
                        s.Motion = ShrimpMotion.Gather;
                    }
                    else ResetToIdle(s, "採集再開");
                    break;

                case ShrimpActivityState.MovingToPickup:
                case ShrimpActivityState.MovingToDeliver:
                case ShrimpActivityState.MovingToBuildSite:
                case ShrimpActivityState.MovingToProcess:
                case ShrimpActivityState.MovingToEat:
                case ShrimpActivityState.MovingToSleep:
                case ShrimpActivityState.MovingToRecreation:
                {
                    var b = GetBuilding(s.TargetBuildingId);
                    if (b == null)
                    {
                        ResetToIdle(s, "移動再開");
                        break;
                    }
                    // Re-establish target resource or slot reservation across save/load
                    if (s.ActivityState == ShrimpActivityState.MovingToPickup && !string.IsNullOrEmpty(s.PendingResourceId))
                    {
                        if (s.PendingAmount == 0)
                        {
                            Reservations.TryReserveBuildingSlot(b.InstanceId, s.Id, 1);
                        }
                        else
                        {
                            int desired = savedReservedStock > 0 ? savedReservedStock : GetCarryCapacity(s);
                            int availStock = s.PendingResourceId == "organic_waste"
                                ? b.OrganicWasteBuffer
                                : (s.PendingResourceId == "compost" ? b.CompostReadyBuffer : b.GetStored(s.PendingResourceId));
                            int take = Math.Min(desired, availStock);
                            if (take > 0) Reservations.TryReserveStock(b.InstanceId, s.PendingResourceId, s.Id, take, availStock);
                        }
                    }
                    else if (s.ActivityState == ShrimpActivityState.MovingToEat && s.PendingResourceId != "wild_forage" && s.PendingAmount > 0)
                    {
                        var wh = GetBuilding(s.PendingAmount);
                        if (wh != null && !string.IsNullOrEmpty(s.PendingResourceId))
                        {
                            int eatAmt = savedReservedStock > 0 ? savedReservedStock : 1;
                            Reservations.TryReserveStock(wh.InstanceId, s.PendingResourceId, s.Id, eatAmt, wh.GetStored(s.PendingResourceId));
                        }
                    }
                    else if (s.ActivityState == ShrimpActivityState.MovingToBuildSite)
                    {
                        Reservations.TryReserveBuildingSlot(b.InstanceId, s.Id, 2);
                    }
                    else if (s.ActivityState == ShrimpActivityState.MovingToProcess ||
                             s.ActivityState == ShrimpActivityState.MovingToSleep ||
                             s.ActivityState == ShrimpActivityState.MovingToRecreation)
                    {
                        int cap = Config.Buildings.TryGetValue(b.DefId, out var bdef)
                            ? Math.Max(1, s.ActivityState == ShrimpActivityState.MovingToProcess ? bdef.maxWorkers : bdef.userCapacity)
                            : 2;
                        Reservations.TryReserveBuildingSlot(b.InstanceId, s.Id, cap);
                    }

                    if (s.Path.Count > 0 && s.PathIndex < s.Path.Count)
                        s.Motion = s.IsCarrying ? ShrimpMotion.Carry : ShrimpMotion.Walk;
                    else if (TryStartPathToBuilding(s, b, s.ActivityState, s.StatusText))
                        s.Motion = s.IsCarrying ? ShrimpMotion.Carry : ShrimpMotion.Walk;
                    else
                        ResetToIdle(s, "移動再開");
                    break;
                }

                case ShrimpActivityState.Building:
                case ShrimpActivityState.Processing:
                {
                    var b = GetBuilding(s.TargetBuildingId);
                    if (b != null)
                    {
                        int cap = s.ActivityState == ShrimpActivityState.Building
                            ? 2
                            : (Config.Buildings.TryGetValue(b.DefId, out var bdef) ? Math.Max(1, bdef.maxWorkers) : 2);
                        Config.Buildings.TryGetValue(b.DefId, out var bdef2);
                        Reservations.TryReserveBuildingSlot(b.InstanceId, s.Id, cap);
                        s.Motion = s.ActivityState == ShrimpActivityState.Building ? ShrimpMotion.Build :
                                   (bdef2 != null && bdef2.category == "gather" ? ShrimpMotion.Gather : ShrimpMotion.Build);
                    }
                    else ResetToIdle(s, "作業再開");
                    break;
                }

                case ShrimpActivityState.Eating:
                    s.Motion = ShrimpMotion.Eat;
                    break;

                case ShrimpActivityState.Sleeping:
                    s.Motion = ShrimpMotion.Sleep;
                    break;

                case ShrimpActivityState.Recreating:
                    s.Motion = ShrimpMotion.Idle;
                    if (s.CurrentSocialKind == SocialActivityKind.None)
                    {
                        if (!string.IsNullOrEmpty(s.StatusText) && s.StatusText.Contains("娯楽"))
                            s.CurrentSocialKind = SocialActivityKind.FacilityRecreation;
                        else if (!string.IsNullOrEmpty(s.StatusText) && s.StatusText.Contains("励ま"))
                            s.CurrentSocialKind = SocialActivityKind.CaretakerHelp;
                        else
                            s.CurrentSocialKind = SocialActivityKind.PeerChat;
                    }
                    break;

                case ShrimpActivityState.MovingToSocial:
                {
                    var target = GetShrimp(s.SocialTargetShrimpId);
                    if (target != null && s.Path.Count > 0 && s.PathIndex < s.Path.Count)
                    {
                        s.Motion = ShrimpMotion.Walk;
                    }
                    else if (target != null)
                    {
                        Vector2Int start = new Vector2Int(Mathf.RoundToInt(s.GridPos.x), Mathf.RoundToInt(s.GridPos.y));
                        Vector2Int tgt = new Vector2Int(Mathf.RoundToInt(target.GridPos.x), Mathf.RoundToInt(target.GridPos.y));
                        var adj = Pathfinder.FindNearestWalkableAdjacent(tgt, start);
                        if (adj.HasValue && Pathfinder.FindPath(start, adj.Value, s.Path))
                        {
                            s.PathIndex = 0;
                            s.Motion = ShrimpMotion.Walk;
                        }
                        else ResetToIdle(s, "交流再開");
                    }
                    else
                    {
                        ResetToIdle(s, "交流再開");
                    }
                    break;
                }

                case ShrimpActivityState.OnExpedition:
                    s.Motion = ShrimpMotion.Idle;
                    break;

                default:
                    s.ActivityState = ShrimpActivityState.Idle;
                    s.Motion = ShrimpMotion.Idle;
                    break;
            }
        }
    }
}
