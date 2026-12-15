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
    }

    /// <summary>
    /// Dispatches expedition-capable shrimp past map-edge connected waterways cleanly off-screen
    /// (including safe offline advancement), posts letters, and returns with regional resources.
    /// Residents never die on expedition.
    /// </summary>
    public class ExpeditionSystem
    {
        public readonly List<ExpeditionRecord> ActiveExpeditions = new List<ExpeditionRecord>();
        public int NextExpeditionId = 1;
        public int CompletedExpeditionsCount;

        public void Reset()
        {
            ActiveExpeditions.Clear();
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
            if (!sim.WaterFlow.ConnectedEdges.Contains(direction))
            {
                error = $"マップ端まで水路がつながっていないため {GetDirectionLabel(direction)} へ出発できません。";
                return false;
            }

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
                DurationSec = GetScaleDurationSeconds(scale),
                MidLetterSent = false,
                IsThawedBonus = thawedBonus
            });

            string note = thawedBonus ? "（温水で雪解け航路ボーナス！）" : "";
            sim.AddEventLog($"{s.Name} が「{GetDirectionLabel(direction)}」へ遠征に出発しました！{note}");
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
                    sim.AddEventLog($"✉ {sName}から手紙「{GetDirectionLabel(dir)}でおおきなお土産を見つけたよ！」");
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
            int gainFactor = mult * carryMult;

            string rewardText;
            switch (dir)
            {
                case ExpeditionDirection.North:
                case ExpeditionDirection.NorthEast:
                    sim.AddToAnyWarehouse("purupuru_water", 10 * gainFactor);
                    sim.AddToAnyWarehouse("life_crystal", 3 * gainFactor);
                    rewardText = $"ぷるぷる水+{10 * gainFactor}, 生命結晶+{3 * gainFactor}";
                    break;
                case ExpeditionDirection.South:
                case ExpeditionDirection.SouthEast:
                    sim.AddToAnyWarehouse("life_crystal", 4 * gainFactor);
                    sim.AddToAnyWarehouse("koromo_flour", 6 * gainFactor);
                    rewardText = $"生命結晶+{4 * gainFactor}, ころも粉+{6 * gainFactor}";
                    break;
                case ExpeditionDirection.West:
                case ExpeditionDirection.SouthWest:
                    sim.AddToAnyWarehouse("lumber", 12 * gainFactor);
                    sim.AddToAnyWarehouse("koromo_flour", 8 * gainFactor);
                    rewardText = $"木材+{12 * gainFactor}, ころも粉+{8 * gainFactor}";
                    break;
                default:
                    sim.AddToAnyWarehouse("raw_stone", 10 * gainFactor);
                    sim.AddToAnyWarehouse("lumber", 8 * gainFactor);
                    sim.AddToAnyWarehouse("life_crystal", 2 * gainFactor);
                    rewardText = $"木材+{8 * gainFactor}, 原石+{10 * gainFactor}, 生命結晶+{2 * gainFactor}";
                    break;
            }

            if (s != null)
            {
                var port = FindActivePort(sim);
                if (port != null)
                    s.GridPos = port.FootprintCenterGrid + new Vector2(0f, 1.2f);
                s.IsImmobilized = false;
                s.ActivityState = ShrimpActivityState.Idle;
                s.Motion = ShrimpMotion.Idle;
                s.IdleWaitTimer = 0.5f;
                s.Hunger = Mathf.Min(65f, s.Hunger);
                s.Fatigue = Mathf.Min(50f, s.Fatigue);
                s.Dissatisfaction = Mathf.Max(0f, s.Dissatisfaction - 12f);
                s.Happiness = s.Satisfaction;
                s.StatusText = "遠征から元気よく帰還！";
                s.AddMilestoneMemory(sim.Day, $"exp_{dir}_{CompletedExpeditionsCount}", $"{GetDirectionLabel(dir)}の遠征から元気に帰還した");
                sim.AddEventLog($"⚓ {s.Name} が「{GetDirectionLabel(dir)}」から安全に帰還！（{rewardText}）");
            }
        }

        private static BuildingInstance FindActivePort(SimulationEngine sim)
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
