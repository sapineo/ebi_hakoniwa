using System;
using System.Collections.Generic;

namespace EbiHakoniwa.Simulation
{
    [Serializable]
    public class FactoryOrder
    {
        public int OrderId;
        public int FactoryBuildingId;
        public string SpeciesId;
        public float ProgressSec;
        public float DurationSec;
        public bool MaterialsCommitted;
    }

    public class FactorySystem
    {
        public readonly List<FactoryOrder> Queue = new List<FactoryOrder>();
        public int NextOrderId = 1;
        public int TotalProducedCount;
        public float LastBirthSimTime = -999f;
        public int LastBornShrimpId = -1;

        public FactoryVisualState GetVisualState(SimulationEngine sim, int factoryBuildingId)
        {
            if (sim == null || sim.GetBuilding(factoryBuildingId)?.IsEnabled != true) return FactoryVisualState.Idle;
            for (int i = 0; i < Queue.Count; i++)
            {
                if (Queue[i].FactoryBuildingId == factoryBuildingId)
                    return FactoryVisualState.Producing;
            }
            if (sim.TotalSimSeconds - LastBirthSimTime <= 4.0f)
                return FactoryVisualState.JustCompleted;

            if (sim.Config.Recipes.TryGetValue("ebifly", out var recipe) && recipe.ingredients != null && recipe.ingredients.Count > 0)
            {
                bool allReady = true;
                bool anyPresent = false;
                for (int i = 0; i < recipe.ingredients.Count; i++)
                {
                    var ing = recipe.ingredients[i];
                    int held = sim.GetTotalStock(ing.resourceId);
                    if (held > 0) anyPresent = true;
                    if (held < ing.amount) allReady = false;
                }
                if (allReady) return FactoryVisualState.Ready;

                for (int i = 0; i < sim.Shrimp.Count; i++)
                {
                    var s = sim.Shrimp[i];
                    if (s.ActivityState == ShrimpActivityState.MovingToDeliver || s.IsCarrying)
                        return FactoryVisualState.ReceivingMaterials;
                }
                if (anyPresent) return FactoryVisualState.ReceivingMaterials;
            }

            return FactoryVisualState.Idle;
        }

        public BuildingInstance FindBestActiveFactory(SimulationEngine sim)
        {
            if (sim == null) return null;
            BuildingInstance best = null;
            int bestQueueCount = int.MaxValue;
            float bestRemSec = float.MaxValue;

            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.DefId != "factory" || b.State != BuildingState.Active || !b.IsEnabled) continue;
                int qCount = 0;
                float rem = 0f;
                for (int q = 0; q < Queue.Count; q++)
                {
                    if (Queue[q].FactoryBuildingId == b.InstanceId)
                    {
                        qCount++;
                        rem += Math.Max(0f, Queue[q].DurationSec - Queue[q].ProgressSec);
                    }
                }
                if (qCount < bestQueueCount || (qCount == bestQueueCount && rem < bestRemSec))
                {
                    bestQueueCount = qCount;
                    bestRemSec = rem;
                    best = b;
                }
            }
            return best;
        }

        public bool TryEnqueueShrimpAutoFactory(SimulationEngine sim, string speciesId, out string failureReason)
        {
            var factory = FindBestActiveFactory(sim);
            if (factory == null)
            {
                failureReason = "稼働中のえび生産工場が見つかりません。";
                return false;
            }
            return TryEnqueueShrimp(sim, factory.InstanceId, speciesId, out failureReason);
        }

        public bool TryEnqueueShrimp(
            SimulationEngine sim,
            int factoryBuildingId,
            string speciesId,
            out string failureReason)
        {
            failureReason = string.Empty;
            if (!sim.CanProduce) { failureReason = "農地を完成させると生産が解放されます"; return false; }
            var factory = sim.GetBuilding(factoryBuildingId);
            if (factory == null || factory.DefId != "factory")
            {
                failureReason = "稼働中のえび生産工場が見つかりません。";
                return false;
            }
            if (factory.State != BuildingState.Active || !factory.IsEnabled)
            {
                failureReason = "えび生産工場が稼働状態ではありません。";
                return false;
            }
            if (sim.StandardGrowth && sim.Shrimp.Count + Queue.Count >= sim.GetCurrentSoftPopCap())
            {
                sim.SettlementCapacity(out failureReason);
                return false;
            }
            int housingCap = sim.GetTotalHousingCapacity();
            if (sim.Shrimp.Count + Queue.Count >= housingCap)
            {
                failureReason = $"住居の空きが足りません（{sim.Shrimp.Count + Queue.Count}/{housingCap}）。えびの家を建ててください。";
                return false;
            }
            if (!sim.Config.Recipes.TryGetValue(speciesId, out var recipe))
            {
                failureReason = $"未登録の生産レシピです: {speciesId}";
                return false;
            }

            // Check all ingredients first (atomic verification before any deduction)
            // Also keep a minimum food reserve so production cannot starve living shrimp
            int flourCount = sim.GetTotalStock("koromo_flour");
            int wheatCount = sim.GetTotalStock("koromo_wheat");
            int minFoodReserve = Math.Max(4, sim.Shrimp.Count);

            var shortages = new List<string>();
            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                var ing = recipe.ingredients[i];
                int held = sim.GetTotalStock(ing.resourceId);
                if (held < ing.amount)
                {
                    string rName = sim.Config.GetResourceName(ing.resourceId);
                    shortages.Add($"{rName} (保有 {held} / 必要 {ing.amount})");
                }
                else if (ing.resourceId == "koromo_flour")
                {
                    int remainingEdible = (flourCount - ing.amount) + wheatCount;
                    if (remainingEdible < minFoodReserve)
                    {
                        shortages.Add($"食料予備不足 (ころも粉+麦を生産後 {minFoodReserve} 以上残す必要があります)");
                    }
                }
            }

            if (shortages.Count > 0)
            {
                failureReason = "資材が不足しています: " + string.Join("、", shortages);
                return false;
            }

            // Atomic deduction across warehouses
            for (int i = 0; i < recipe.ingredients.Count; i++)
            {
                var ing = recipe.ingredients[i];
                int deducted = sim.ConsumeFromColonyStock(ing.resourceId, ing.amount);
                if (deducted < ing.amount)
                {
                    // Defensive rollback should never trigger due to pre-check
                    sim.AddToAnyWarehouse(ing.resourceId, deducted);
                    failureReason = "資材消費中に在庫整合エラーが発生しました。";
                    return false;
                }
            }

            Queue.Add(new FactoryOrder
            {
                OrderId = NextOrderId++,
                FactoryBuildingId = factoryBuildingId,
                SpeciesId = speciesId,
                ProgressSec = 0f,
                DurationSec = Math.Max(1f, recipe.productionTimeSec),
                MaterialsCommitted = true
            });

            return true;
        }

        public void Tick(SimulationEngine sim, float dt)
        {
            if (Queue.Count == 0) return;

            float paceScale = Math.Max(0.05f, sim.CurrentStage != null ? sim.CurrentStage.progressionPaceScale : 1.0f);
            float effectiveDt = dt * sim.DebugSettings.WorkSpeedMultiplier * paceScale;

            var tickedFactories = new HashSet<int>();
            for (int i = 0; i < Queue.Count; i++)
            {
                var order = Queue[i];
                if (!tickedFactories.Add(order.FactoryBuildingId))
                    continue;

                var factory = sim.GetBuilding(order.FactoryBuildingId);
                if (factory == null || factory.State != BuildingState.Active || !factory.IsEnabled)
                    continue;

                order.ProgressSec += effectiveDt;
                if (order.ProgressSec >= order.DurationSec)
                {
                    Queue.RemoveAt(i);
                    i--;
                    if (order.MaterialsCommitted)
                    {
                        var born = sim.SpawnProducedShrimp(order.SpeciesId, factory);
                        TotalProducedCount++;
                        sim.OnFirstProduction();
                        LastBirthSimTime = sim.TotalSimSeconds;
                        LastBornShrimpId = born != null ? born.Id : -1;
                    }
                }
            }
        }
    }
}
