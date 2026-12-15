using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Shared per-species upgrade tree controller. Unlocking a node immediately strengthens
    /// every current and future shrimp of that species.
    /// </summary>
    public class UpgradeTreeSystem
    {
        public readonly HashSet<string> UnlockedIds = new HashSet<string>();
        private readonly Dictionary<string, SpeciesUpgradeModifiers> _cachedBySpecies =
            new Dictionary<string, SpeciesUpgradeModifiers>();

        public void ClearAll()
        {
            UnlockedIds.Clear();
            _cachedBySpecies.Clear();
        }

        public void RestoreUnlocked(IEnumerable<string> ids, GameConfigDatabase config)
        {
            UnlockedIds.Clear();
            if (ids != null)
            {
                foreach (string id in ids)
                {
                    if (!string.IsNullOrEmpty(id))
                        UnlockedIds.Add(id);
                }
            }
            RebuildCache(config);
        }

        public bool IsUnlocked(string upgradeId) => !string.IsNullOrEmpty(upgradeId) && UnlockedIds.Contains(upgradeId);

        public SpeciesUpgradeModifiers GetModifiers(string speciesId)
        {
            if (string.IsNullOrEmpty(speciesId))
                return SpeciesUpgradeModifiers.Identity;
            return _cachedBySpecies.TryGetValue(speciesId, out var mods)
                ? mods
                : SpeciesUpgradeModifiers.Identity;
        }

        public bool CanUnlock(SimulationEngine sim, string upgradeId, out string reason)
        {
            reason = string.Empty;
            if (sim == null || string.IsNullOrEmpty(upgradeId) ||
                !sim.Config.Upgrades.TryGetValue(upgradeId, out var node))
            {
                reason = "未定義の強化項目です。";
                return false;
            }
            if (UnlockedIds.Contains(upgradeId))
            {
                reason = "すでに解放済みです。";
                return false;
            }
            if (!string.IsNullOrEmpty(node.prerequisiteId) && !UnlockedIds.Contains(node.prerequisiteId))
            {
                string preName = sim.Config.Upgrades.TryGetValue(node.prerequisiteId, out var pre) ? pre.name : node.prerequisiteId;
                reason = $"前提強化「{preName}」が未解放です。";
                return false;
            }

            if (node.costs != null)
            {
                for (int i = 0; i < node.costs.Count; i++)
                {
                    var c = node.costs[i];
                    int held = sim.GetTotalStock(c.resourceId);
                    if (held < c.amount)
                    {
                        reason = $"{sim.Config.GetResourceName(c.resourceId)} が不足 ({held}/{c.amount})";
                        return false;
                    }
                }
            }
            return true;
        }

        public bool TryUnlock(SimulationEngine sim, string upgradeId, out string reason)
        {
            if (!CanUnlock(sim, upgradeId, out reason))
                return false;

            var node = sim.Config.Upgrades[upgradeId];
            var deducted = new List<ResourceAmount>();
            if (node.costs != null)
            {
                for (int i = 0; i < node.costs.Count; i++)
                {
                    var c = node.costs[i];
                    int take = sim.ConsumeFromColonyStock(c.resourceId, c.amount);
                    if (take < c.amount)
                    {
                        sim.AddToAnyWarehouse(c.resourceId, take);
                        for (int j = 0; j < deducted.Count; j++)
                            sim.AddToAnyWarehouse(deducted[j].resourceId, deducted[j].amount);
                        reason = "倉庫在庫の整合エラー";
                        return false;
                    }
                    deducted.Add(new ResourceAmount(c.resourceId, take));
                }
            }

            UnlockedIds.Add(upgradeId);
            RebuildCache(sim.Config);
            sim.AddEventLog($"種族強化「{node.name}」を解放！");
            return true;
        }

        public void RebuildCache(GameConfigDatabase config)
        {
            _cachedBySpecies.Clear();
            if (config == null) return;

            foreach (var sp in config.SpeciesOrder)
            {
                var mods = SpeciesUpgradeModifiers.Identity;
                float movePct = 0f;
                float workPct = 0f;
                float staminaRedPct = 0f;
                float autoRedPct = 0f;
                float congPct = 0f;

                for (int i = 0; i < config.UpgradeOrder.Count; i++)
                {
                    var up = config.UpgradeOrder[i];
                    if (up.speciesId != sp.id || !UnlockedIds.Contains(up.id)) continue;

                    movePct += up.moveSpeedBonusPct;
                    workPct += up.workSpeedBonusPct;
                    mods.CarryCapacityBonus += up.carryCapacityBonus;
                    staminaRedPct += up.staminaDrainReductionPct;
                    mods.SatisfactionBonus += up.satisfactionBonus;
                    autoRedPct += up.autoCooldownReductionPct;
                    congPct += up.congestionResistancePct;
                    mods.BuildSpeedBonusPct += up.buildSpeedBonusPct;
                    mods.ExpeditionTimeReductionPct += up.expeditionTimeReductionPct;
                    mods.ExpeditionLoadBonus += up.expeditionLoadBonus;
                    mods.SpecialtyBonus += up.specialtyBonus;
                }

                mods.MoveSpeedMultiplier = 1f + movePct * 0.01f;
                mods.WorkSpeedMultiplier = 1f + workPct * 0.01f;
                mods.StaminaDrainMultiplier = Mathf.Clamp(1f - staminaRedPct * 0.01f, 0.25f, 1.0f);
                mods.AutoCooldownMultiplier = Mathf.Clamp(1f - autoRedPct * 0.01f, 0.25f, 1.0f);
                mods.CongestionResistance = Mathf.Clamp01(congPct * 0.01f);
                _cachedBySpecies[sp.id] = mods;
            }
        }
    }
}
