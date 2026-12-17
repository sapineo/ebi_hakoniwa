using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public class CodexEntryDef
    {
        public string Id;
        public string Title;
        public string Description;
    }

    /// <summary>
    /// Tracks high-population urban lifelines (water quality, hygiene, waste recycling),
    /// emergent facility-chain discoveries ("えびの知恵ぶくろ"), and Mama Shrimp colony readiness checks.
    /// </summary>
    public class EcosystemDiscoverySystem
    {
        public static readonly CodexEntryDef[] CodexCatalog =
        {
            new CodexEntryDef { Id = "chain_sauna", Title = "ととのう温冷浴", Description = "えびのお風呂と冷たい水風呂が揃い、えびが疲労耐性バフを得られるようになった！" },
            new CodexEntryDef { Id = "chain_greenhouse", Title = "温室水耕栽培", Description = "温かくて綺麗な水が農地に届き、ころも麦の生育速度が+35%上昇！" },
            new CodexEntryDef { Id = "chain_waterwheel_mill", Title = "水車動力連携", Description = "水車小屋が水路から動力を得て隣接加工施設を+40%加速！" },
            new CodexEntryDef { Id = "chain_waste_cycle", Title = "堆肥エコ循環", Description = "食堂・ごみ集積所・堆肥施設・農地が連動し、農地効率と衛生が向上！" },
            new CodexEntryDef { Id = "chain_water_cycle", Title = "清浄水郷サイクル", Description = "浄水施設で水路が潤い、40体以上の村でも清らかな水質を維持！" },
            new CodexEntryDef { Id = "pattern_canal_loop", Title = "癒やしの環状水路", Description = "ぐるっと一周する水路が完成！乗っているえびが高速移動＆少し元気回復！" },
            new CodexEntryDef { Id = "pattern_floating_dining", Title = "回転ころも寿司", Description = "水路に囲まれた食事施設が名物「回転ころも寿司」になった！" },
            new CodexEntryDef { Id = "pattern_island_village", Title = "水上えびの島", Description = "水路に囲まれた陸地に住宅街ができ、独自の島集落が誕生！" },
            new CodexEntryDef { Id = "pattern_mist_spring", Title = "湯けむり霧の泉", Description = "温水路と冷水路が出会い、幻想的な霧が水路に立ちこめた！" },
            new CodexEntryDef { Id = "edge_north_thaw", Title = "北の雪解け航路開通", Description = "温かい水が北端の水路へ届き、凍っていた北の遠征航路が開通した！" },
            new CodexEntryDef { Id = "edge_expedition_network", Title = "えび世界交易網", Description = "遠征港から複数方面の外の世界とつながり、村が賑わい始めた！" },
            new CodexEntryDef { Id = "milestone_100_utopia", Title = "百えびの理想生態系", Description = "100体のえびたちが快適に支え合って暮らす奇跡の生態系が達成された！" }
        };

        public float ColonyWaste { get; set; }
        public float AverageHygiene { get; private set; } = 100f;
        public bool IsWasteCycleActive { get; private set; }
        public int CompostDeliveriesCount { get; set; }
        public float EvalAccum
        {
            get => _evalAccum;
            set => _evalAccum = Mathf.Max(0f, value);
        }
        public readonly HashSet<string> DiscoveredCodex = new HashSet<string>();

        private float _evalAccum;

        public void Reset()
        {
            ColonyWaste = 0f;
            AverageHygiene = 100f;
            IsWasteCycleActive = false;
            CompostDeliveriesCount = 0;
            DiscoveredCodex.Clear();
            _evalAccum = 0f;
        }

        public void RecomputeDerivedFlags(SimulationEngine sim)
        {
            if (sim == null) return;
            int dining = 0, composts = 0, farms = 0;
            bool hasFertilizedFarm = false;
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                switch (b.DefId)
                {
                    case "dining": dining++; break;
                    case "compost_works": composts++; break;
                    case "farm":
                        farms++;
                        if (b.CompostBoostTimer > 0f) hasFertilizedFarm = true;
                        break;
                }
            }
            IsWasteCycleActive = CompostDeliveriesCount > 0 && hasFertilizedFarm && dining > 0 && composts > 0 && farms > 0;

            int pop = sim.Shrimp.Count;
            if (pop > 0)
            {
                float hSum = 0f;
                for (int i = 0; i < pop; i++)
                    hSum += sim.Shrimp[i].Hygiene;
                AverageHygiene = hSum / pop;
            }
            else
            {
                AverageHygiene = 100f;
            }
        }

        public void Tick(SimulationEngine sim, float dt)
        {
            if (sim == null) return;

            int pop = sim.Shrimp.Count;
            int wasteStations = 0;
            int composts = 0;
            int dining = 0;
            int farms = 0;
            int bathhouses = 0;
            int coldBaths = 0;
            bool hasFertilizedFarm = false;

            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.State != BuildingState.Active || !b.IsEnabled) continue;
                switch (b.DefId)
                {
                    case "waste_station": wasteStations++; break;
                    case "compost_works": composts++; break;
                    case "dining": dining++; break;
                    case "farm":
                        farms++;
                        if (b.CompostBoostTimer > 0f) hasFertilizedFarm = true;
                        break;
                    case "bathhouse": bathhouses++; break;
                    case "cold_bath": coldBaths++; break;
                }
            }

            IsWasteCycleActive = CompostDeliveriesCount > 0 && hasFertilizedFarm && dining > 0 && composts > 0 && farms > 0;

            // Colony waste accumulates gently when population > 22 without enough waste stations
            float wasteGen = Math.Max(0, pop - 22) * 0.032f;
            float wasteClean = (wasteStations * 1.15f) + (composts * 0.90f);
            ColonyWaste = Mathf.Clamp(ColonyWaste + (wasteGen - wasteClean) * dt, 0f, 100f);

            // Compute average hygiene
            if (pop > 0)
            {
                float hSum = 0f;
                for (int i = 0; i < pop; i++)
                    hSum += sim.Shrimp[i].Hygiene;
                AverageHygiene = hSum / pop;
            }
            else
            {
                AverageHygiene = 100f;
            }

            _evalAccum += dt;
            if (_evalAccum < 1.0f) return;
            _evalAccum = 0f;

            EvaluateDiscoveries(sim, bathhouses, coldBaths);
        }

        private void EvaluateDiscoveries(SimulationEngine sim, int bathhouses, int coldBaths)
        {
            var wf = sim.WaterFlow;
            if (bathhouses > 0 && coldBaths > 0)
                UnlockDiscovery(sim, "chain_sauna");
            if (wf.GreenhouseFarmIds.Count > 0)
                UnlockDiscovery(sim, "chain_greenhouse");
            if (wf.PoweredBuildingIds.Count > 0)
                UnlockDiscovery(sim, "chain_waterwheel_mill");
            if (IsWasteCycleActive)
                UnlockDiscovery(sim, "chain_waste_cycle");
            if (wf.HasWaterPurifierOnCanal && wf.AverageWaterQuality >= 80f)
                UnlockDiscovery(sim, "chain_water_cycle");
            if (wf.IsCanalLoopDetected)
                UnlockDiscovery(sim, "pattern_canal_loop");
            if (wf.IsFloatingDiningDetected)
                UnlockDiscovery(sim, "pattern_floating_dining");
            if (wf.IsIslandDetected)
                UnlockDiscovery(sim, "pattern_island_village");
            if (wf.IsMistDetected)
                UnlockDiscovery(sim, "pattern_mist_spring");
            if (wf.IsNorthRouteThawed)
                UnlockDiscovery(sim, "edge_north_thaw");
            if (wf.ConnectedEdges.Count >= 4 && sim.Expeditions.CompletedExpeditionsCount >= 2)
                UnlockDiscovery(sim, "edge_expedition_network");
            if (sim.Shrimp.Count >= 100 && sim.AverageSatisfaction >= 85f && sim.ImmobilizedCount == 0)
                UnlockDiscovery(sim, "milestone_100_utopia");
        }

        public bool UnlockDiscovery(SimulationEngine sim, string id)
        {
            if (string.IsNullOrEmpty(id) || !DiscoveredCodex.Add(id)) return false;
            CodexEntryDef found = null;
            for (int i = 0; i < CodexCatalog.Length; i++)
            {
                if (CodexCatalog[i].Id == id) { found = CodexCatalog[i]; break; }
            }
            if (found != null && sim != null)
            {
                sim.AddEventLog($"💡 知恵ぶくろ発見「{found.Title}」: {found.Description}");
                for (int i = 0; i < sim.Shrimp.Count; i++)
                    sim.Shrimp[i].AddMilestoneMemory(sim.DisplayDays, $"codex_{id}", $"知恵「{found.Title}」を発見した");
            }
            return true;
        }

        public bool EvaluateMamaReadiness(SimulationEngine sim, out string blockingReason)
        {
            bool ready = CheckReadiness(sim, out var status);
            blockingReason = status.Key switch
            {
                "auto.housing" => $"空き住宅待ち ({status.A}/{status.B})",
                "auto.health" => $"行動不能者の回復待ち ({status.A}体)",
                "auto.quality" => $"水質改善待ち（水質 {status.A}% < 55%、浄水施設推奨）",
                "auto.waste" => $"衛生改善待ち（ごみ {status.A}% > 75%、ごみ集積所推奨）",
                "auto.mood" => $"生活満足度回復待ち ({status.A}% < 70%)",
                _ => string.Empty
            };
            return ready;
        }

        internal bool CheckReadiness(SimulationEngine sim, out AutomationStatus blockingReason)
        {
            int housingCap = sim.GetTotalHousingCapacity();
            int effectivePop = sim.Shrimp.Count + sim.Factory.Queue.Count;
            if (effectivePop >= housingCap)
            {
                blockingReason = new("auto.housing", effectivePop, housingCap);
                return false;
            }
            // For larger populations (>= 42), Mama checks lifelines (immobilized, water quality, waste, satisfaction)
            if (sim.Shrimp.Count >= 42)
            {
                if (sim.ImmobilizedCount > 0)
                {
                    blockingReason = new("auto.health", sim.ImmobilizedCount);
                    return false;
                }
                if (sim.WaterFlow.AverageWaterQuality < 55f)
                {
                    blockingReason = new("auto.quality", Mathf.RoundToInt(sim.WaterFlow.AverageWaterQuality));
                    return false;
                }
                if (ColonyWaste > 75f)
                {
                    blockingReason = new("auto.waste", Mathf.RoundToInt(ColonyWaste));
                    return false;
                }
                if (sim.AverageSatisfaction < 70f)
                {
                    blockingReason = new("auto.mood", Mathf.RoundToInt(sim.AverageSatisfaction));
                    return false;
                }
            }

            blockingReason = default;
            return true;
        }
    }
}
