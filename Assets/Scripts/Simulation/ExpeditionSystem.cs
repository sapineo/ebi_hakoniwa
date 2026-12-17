using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    [Serializable]
    public class ExpeditionRecord
    {
        public int ExpeditionId;
        public int ShrimpId;
        public int Direction;
        public int Scale;
        public float ElapsedSec;
        public float DurationSec;
        public bool MidLetterSent;
        public bool IsThawedBonus;
        public string ResourceFocus = "auto";
        public bool AutoRedispatch;
    }

    /// <summary>
    /// Dispatches expedition-capable shrimp past port-connected coastal waterways cleanly off-screen
    /// (including safe offline advancement), posts regional letters, and returns with region-specific rewards.
    /// Residents never die on expedition.
    /// </summary>
    public class ExpeditionSystem
    {
        public readonly List<ExpeditionRecord> ActiveExpeditions = new List<ExpeditionRecord>();
        public readonly List<string> History = new List<string>();
        public event Action Departed;
        public const int SpecialtyReserve = 12;
        public int NextExpeditionId = 1;
        public int CompletedExpeditionsCount;

        public void Reset()
        {
            ActiveExpeditions.Clear();
            History.Clear();
            NextExpeditionId = 1;
            CompletedExpeditionsCount = 0;
        }

        public static float GetScaleDurationSeconds(ExpeditionScale scale)
        {
            switch (scale)
            {
                case ExpeditionScale.Medium: return 1800f; // 30m
                case ExpeditionScale.Long: return 7200f;   // 2h
                default: return 300f;                      // 5m
            }
        }

        public static float TravelSeconds(ExpeditionScale scale, SpeciesUpgradeModifiers mods) =>
            GetScaleDurationSeconds(scale) * Math.Max(.25f, 1f - mods.ExpeditionTimeReductionPct / 100f);

        public static string GetScaleLabel(ExpeditionScale scale, SpeciesUpgradeModifiers mods = default)
        {
            if (mods.ExpeditionTimeReductionPct > 0)
            {
                string name = scale == ExpeditionScale.Short ? "近所" : scale == ExpeditionScale.Medium ? "近距離" : "中距離";
                return $"{name} ({TravelSeconds(scale, mods)/60:0.#}分)";
            }
            switch (scale)
            {
                case ExpeditionScale.Medium: return "近距離 (30分)";
                case ExpeditionScale.Long: return "中距離 (2時間)";
                default: return "近所 (5分)";
            }
        }

        public static string GetFocusLabel(string focus)
        {
            switch (focus)
            {
                case "lumber": return "木材重視";
                case "food": return "ころも粉重視";
                case "water": return "ぷるぷる水重視";
                case "crystal": return "生命結晶重視";
                default: return "おまかせ";
            }
        }

        public static string GetDirectionLabel(ExpeditionDirection dir)
        {
            switch (dir)
            {
                case ExpeditionDirection.North: return "北の雪解け川";
                case ExpeditionDirection.East: return "東の大海原";
                case ExpeditionDirection.South: return "南の温泉郷";
                case ExpeditionDirection.West: return "西の大森林";
                case ExpeditionDirection.NorthEast: return "北東の珊瑚礁";
                case ExpeditionDirection.SouthEast: return "南東の沈没船";
                case ExpeditionDirection.SouthWest: return "南西の湿地帯";
                case ExpeditionDirection.NorthWest: return "北西の山岳地帯";
                default: return "未知の水域";
            }
        }

        public static string Specialty(ExpeditionDirection direction) =>
            direction == ExpeditionDirection.North || direction == ExpeditionDirection.NorthEast ||
            direction == ExpeditionDirection.East || direction == ExpeditionDirection.NorthWest
                ? "sea_salt" : "wild_herb";

        public static string GetDirectionRewardSummary(ExpeditionDirection dir)
        {
            switch (dir)
            {
                case ExpeditionDirection.North: return "冷たい水・生命結晶（温水融雪ボーナス）";
                case ExpeditionDirection.East: return "真珠貝・生命結晶・ぷるぷる水";
                case ExpeditionDirection.South: return "温泉湯玉・ころも粉・生命結晶";
                case ExpeditionDirection.West: return "巨木の材・ころも粉";
                case ExpeditionDirection.NorthEast: return "珊瑚のかけら・ぷるぷる水・石材";
                case ExpeditionDirection.SouthEast: return "羅針盤・生命結晶・木材";
                case ExpeditionDirection.SouthWest: return "蓮の実・ころも粉・ぷるぷる水";
                case ExpeditionDirection.NorthWest: return "星屑鉱石・原石・生命結晶";
                default: return "特産資源";
            }
        }

        private static string GetRegionalSouvenirName(ExpeditionDirection dir)
        {
            switch (dir)
            {
                case ExpeditionDirection.North: return "氷雪結晶のしおり";
                case ExpeditionDirection.East: return "潮風の真珠貝";
                case ExpeditionDirection.South: return "ぽかぽか硫黄湯玉";
                case ExpeditionDirection.West: return "巨木の実の置物";
                case ExpeditionDirection.NorthEast: return "虹色サンゴ片";
                case ExpeditionDirection.SouthEast: return "古びた黄金羅針盤";
                case ExpeditionDirection.SouthWest: return "朝露の蓮の実";
                case ExpeditionDirection.NorthWest: return "山岳の星屑水晶";
                default: return "不思議な貝殻";
            }
        }

        public bool IsShrimpOnExpedition(int shrimpId)
        {
            for (int i = 0; i < ActiveExpeditions.Count; i++)
                if (ActiveExpeditions[i].ShrimpId == shrimpId)
                    return true;
            return false;
        }

        public bool TryDispatchExpedition(
            SimulationEngine sim,
            int shrimpId,
            ExpeditionDirection direction,
            ExpeditionScale scale,
            out string error)
        {
            return TryDispatchExpedition(sim, shrimpId, direction, scale, "auto", false, out error);
        }

        public bool TryDispatchExpedition(
            SimulationEngine sim,
            int shrimpId,
            ExpeditionDirection direction,
            ExpeditionScale scale,
            string resourceFocus,
            bool autoRedispatch,
            out string error)
        {
            var s = sim.GetShrimp(shrimpId);
            if (s == null)
            {
                error = "指定されたえびが見つかりません。";
                return false;
            }
            if (!sim.Config.Species.TryGetValue(s.SpeciesId, out var sp) || !sp.canExpedition)
            {
                error = "この種類のえびは遠征に出られません（探検えび・運搬えびが必要です）。";
                return false;
            }
            if (s.IsImmobilized || s.ActivityState == ShrimpActivityState.OnExpedition || IsShrimpOnExpedition(s.Id))
            {
                error = $"{s.Name} は現在遠征に出られる状態ではありません。";
                return false;
            }
            var port = FindActivePort(sim);
            if (port == null)
            {
                error = "稼働中の「遠征港」が必要です。";
                return false;
            }
            sim.WaterFlow.RefreshTopologyIfNeeded(sim);
            if (!sim.WaterFlow.ConnectedEdges.Contains(direction))
            {
                error = $"遠征港から {GetDirectionLabel(direction)} の海岸端まで水路が連続接続されていません。";
                return false;
            }

            string cleanFocus = string.IsNullOrEmpty(resourceFocus) ? "auto" : resourceFocus;

            sim.Reservations.ReleaseAllForShrimp(s.Id);
            s.ClearTargetAndPath();
            s.ActivityState = ShrimpActivityState.OnExpedition;
            s.Motion = ShrimpMotion.Idle;
            s.StatusText = $"{GetDirectionLabel(direction)}へ遠征中";

            bool thawedBonus = direction == ExpeditionDirection.North && sim.WaterFlow.IsNorthRouteThawed;
            ActiveExpeditions.Add(new ExpeditionRecord
            {
                ExpeditionId = NextExpeditionId++,
                ShrimpId = s.Id,
                Direction = (int)direction,
                Scale = (int)scale,
                ElapsedSec = 0f,
                DurationSec = TravelSeconds(scale, sim.Upgrades.GetModifiers(s.SpeciesId)),
                MidLetterSent = false,
                IsThawedBonus = thawedBonus,
                ResourceFocus = cleanFocus,
                AutoRedispatch = autoRedispatch
            });

            Departed?.Invoke();
            string note = thawedBonus ? "（温水で雪解け航路ボーナス！）" : "";
            string focusNote = cleanFocus != "auto" ? $" [{GetFocusLabel(cleanFocus)}]" : "";
            sim.AddEventLog($"{s.Name} が「{GetDirectionLabel(direction)}」へ遠征に出発しました！{focusNote}{note}");
            error = string.Empty;
            return true;
        }

        public void Tick(SimulationEngine sim, float dt)
        {
            if (ActiveExpeditions.Count == 0) return;

            for (int i = ActiveExpeditions.Count - 1; i >= 0; i--)
            {
                var exp = ActiveExpeditions[i];
                exp.ElapsedSec += dt;

                var s = sim.GetShrimp(exp.ShrimpId);
                var dir = (ExpeditionDirection)exp.Direction;
                if (!exp.MidLetterSent && exp.ElapsedSec >= exp.DurationSec * 0.5f)
                {
                    exp.MidLetterSent = true;
                    string sName = s != null ? s.Name : $"えび#{exp.ShrimpId}";
                    sim.AddEventLog($"✉ {sName}から手紙「{GetDirectionLabel(dir)}で「{GetRegionalSouvenirName(dir)}」を見つけたよ！」");
                }

                if (exp.ElapsedSec >= exp.DurationSec)
                {
                    ActiveExpeditions.RemoveAt(i);
                    CompleteExpedition(sim, exp, s, dir);
                }
            }
        }

        private void CompleteExpedition(SimulationEngine sim, ExpeditionRecord exp, ShrimpAgent s, ExpeditionDirection dir)
        {
            CompletedExpeditionsCount++;

            int mult = exp.Scale == (int)ExpeditionScale.Long ? 3 : (exp.Scale == (int)ExpeditionScale.Medium ? 2 : 1);
            if (exp.IsThawedBonus) mult += 1;
            int carryMult = (s != null && sim.Config.Species.TryGetValue(s.SpeciesId, out var sp)) ? Math.Max(1, sp.carryCapacity / 2) : 1;
            var mods = sim.Upgrades.GetModifiers(s?.SpeciesId);
            int gainFactor = mult * (carryMult + mods.ExpeditionLoadBonus);

            int lumber = 0, stone = 0, flour = 0, water = 0, crystal = 0;
            switch (dir)
            {
                case ExpeditionDirection.North:
                    water = 12 * gainFactor;
                    crystal = 3 * gainFactor;
                    break;
                case ExpeditionDirection.East:
                    water = 8 * gainFactor;
                    crystal = 3 * gainFactor;
                    flour = 4 * gainFactor;
                    break;
                case ExpeditionDirection.South:
                    crystal = 4 * gainFactor;
                    flour = 8 * gainFactor;
                    break;
                case ExpeditionDirection.West:
                    lumber = 14 * gainFactor;
                    flour = 8 * gainFactor;
                    break;
                case ExpeditionDirection.NorthEast:
                    water = 10 * gainFactor;
                    stone = 6 * gainFactor;
                    crystal = 2 * gainFactor;
                    break;
                case ExpeditionDirection.SouthEast:
                    lumber = 6 * gainFactor;
                    crystal = 5 * gainFactor;
                    break;
                case ExpeditionDirection.SouthWest:
                    flour = 10 * gainFactor;
                    water = 8 * gainFactor;
                    break;
                case ExpeditionDirection.NorthWest:
                    stone = 12 * gainFactor;
                    crystal = 4 * gainFactor;
                    break;
            }

            switch (exp.ResourceFocus)
            {
                case "lumber": lumber += 6 * gainFactor; break;
                case "food": flour += 5 * gainFactor; break;
                case "water": water += 6 * gainFactor; break;
                case "crystal": crystal += 2 * gainFactor; break;
            }

            if (lumber > 0) sim.AddToAnyWarehouse("lumber", lumber);
            if (stone > 0) sim.AddToAnyWarehouse("raw_stone", stone);
            if (flour > 0) sim.AddToAnyWarehouse("koromo_flour", flour);
            if (water > 0) sim.AddToAnyWarehouse("purupuru_water", water);
            if (crystal > 0) sim.AddToAnyWarehouse("life_crystal", crystal);

            string specialty = Specialty(dir);
            int specialtyCount = gainFactor + mods.SpecialtyBonus;
            sim.AddToAnyWarehouse(specialty, specialtyCount);
            var parts = new List<string>(6) { $"{sim.Config.GetResourceName(specialty)}+{specialtyCount}" };
            if (lumber > 0) parts.Add($"木材+{lumber}");
            if (stone > 0) parts.Add($"原石+{stone}");
            if (flour > 0) parts.Add($"ころも粉+{flour}");
            if (water > 0) parts.Add($"ぷるぷる水+{water}");
            if (crystal > 0) parts.Add($"生命結晶+{crystal}");
            string rewardText = string.Join(", ", parts);
            string souvenir = GetRegionalSouvenirName(dir);

            if (s != null)
            {
                var port = FindActivePort(sim);
                if (port != null)
                    s.GridPos = port.FootprintCenterGrid + new Vector2(0f, 1.2f);
                s.ClearTargetAndPath();
                s.ActivityState = ShrimpActivityState.Idle;
                s.Motion = ShrimpMotion.Idle;
                s.IdleWaitTimer = 0.25f;
                s.Dissatisfaction = Mathf.Max(0f, s.Dissatisfaction - 10f);
                s.Happiness = s.Satisfaction;
                s.StatusText = "遠征から無事帰還！";
                s.AddMemory(sim.DisplayDays, $"{GetDirectionLabel(dir)}の遠征から「{souvenir}」を持ち帰った");
                s.AddMilestoneMemory(sim.DisplayDays, "first_expedition", "マップ外への遠征から無事帰還した");
            }

            string who = s != null ? s.Name : $"えび#{exp.ShrimpId}";
            string histLine = $"{sim.DisplayDays}日目 {who}: {GetDirectionLabel(dir)} [{souvenir}] ({rewardText})";
            History.Add(histLine);
            if (History.Count > 20)
                History.RemoveAt(0);

            sim.AddEventLog($"⚓ {who} が「{GetDirectionLabel(dir)}」から帰還！「{souvenir}」＆ {rewardText}");

            if (exp.AutoRedispatch && s != null && !s.IsImmobilized)
            {
                if (sim.StandardGrowth && sim.GetTotalStock(specialty) >= SpecialtyReserve)
                {
                    string stop = $"自動再出発を停止　{sim.Config.GetResourceName(specialty)}の備蓄が{SpecialtyReserve}個に到達";
                    History[History.Count-1] += "\n" + stop;
                    sim.AddEventLog($"{s.Name}　{stop}");
                    return;
                }
                TryDispatchExpedition(sim, s.Id, dir, (ExpeditionScale)exp.Scale, exp.ResourceFocus, true, out _);
            }
        }

        public static BuildingInstance FindActivePort(SimulationEngine sim)
        {
            for (int i = 0; i < sim.Buildings.Count; i++)
            {
                var b = sim.Buildings[i];
                if (b.DefId == "expedition_port" && b.State == BuildingState.Active && b.IsEnabled)
                    return b;
            }
            return null;
        }
    }
}
