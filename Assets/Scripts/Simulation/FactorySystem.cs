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
            if (sim == null) return FactoryVisualState.Idle;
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

        public bool TryEnqueueShrimp(
            SimulationEngine sim,
            int factoryBuildingId,
            string speciesId,
            out string failureReason)
        {
            failureReason = string.Empty;
            var factory = sim.GetBuilding(factoryBuildingId);
            if (factory == null || factory.DefId != "factory")
            {
                failureReason = "稼働中のえび生産工場が見つかりません。";
                return false;
            }
            if (factory.State != BuildingState.Active)
            {
                failureReason = "えび生産工場が稼働状態ではありません。";
                return false;
            }
            if (!sim.Config.Recipes.TryGetValue(speciesId, out var recipe))
            {
                failureReason = $"未登録の生産レシピです: {speciesId}";
                return false;
            }

            // Check all ingredients first (atomic verification before any deduction)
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

            var activeOrder = Queue[0];
            var factory = sim.GetBuilding(activeOrder.FactoryBuildingId);
            if (factory == null || factory.State != BuildingState.Active)
                return;

            activeOrder.ProgressSec += dt * sim.DebugSettings.WorkSpeedMultiplier;
            if (activeOrder.ProgressSec >= activeOrder.DurationSec)
            {
                Queue.RemoveAt(0);
                if (activeOrder.MaterialsCommitted)
                {
                    var born = sim.SpawnProducedShrimp(activeOrder.SpeciesId, factory);
                    TotalProducedCount++;
                    LastBirthSimTime = sim.TotalSimSeconds;
                    LastBornShrimpId = born != null ? born.Id : -1;
                }
            }
        }
    }
}
