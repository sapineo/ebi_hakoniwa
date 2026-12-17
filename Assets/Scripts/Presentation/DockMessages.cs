using EbiHakoniwa.Simulation;
using UnityEngine;
using static EbiHakoniwa.Presentation.HakoniwaUIManager;
using static EbiHakoniwa.Presentation.VillageStrings;

namespace EbiHakoniwa.Presentation
{
    public static class DockMessages
    {
        static string Activity(ShrimpAgent s) => English ? Get("act."+(int)s.ActivityState) : s.StatusText;

        public static string Summary(SimulationEngine sim, bool compact = false)
        {
            string speed = sim.SimSpeed <= 0 ? Get("dock.pause") : $"{sim.SimSpeed:F0}x";
            string goal = sim.IsStageCleared ? Get(compact ? "dock.smallClear" : "dock.cleared") :
                string.Format(Get(compact ? "dock.smallGoal" : "dock.goal"),sim.CurrentStage.clearTargetPopulation);
            return string.Format(Get(compact ? "dock.small" : "dock.summary"),sim.Shrimp.Count,Mathf.RoundToInt(sim.AverageSatisfaction),
                sim.GetTotalStock("lumber"),goal,speed);
        }

        public static string Highlight(SimulationEngine sim, int followed = -1)
        {
            var target = sim.GetShrimp(followed);
            if (target != null && target.ActivityState != ShrimpActivityState.OnExpedition)
                return string.Format(Get("dock.tracked"),ResidentName(target),Activity(target),Mathf.RoundToInt(target.Satisfaction));

            if (sim.ActiveEventTimer > 0f)
            {
                if (sim.ActiveEventKind == "move")
                {
                    var sh = sim.GetShrimp(sim.EventResidentId);
                    var friend = sim.GetShrimp(sim.EventFriendId);
                    if (sh != null && friend != null)
                        return string.Format(Get("event.move"),ResidentName(sh),ResidentName(friend));
                }
                else if (!string.IsNullOrEmpty(sim.ActiveEventKind))
                    return Get("event."+sim.ActiveEventKind);
                else if (!English && !string.IsNullOrEmpty(sim.ActiveEventHeadline))
                    return sim.ActiveEventHeadline;
            }

            ShrimpAgent favorite = null;
            int train = 0;
            foreach (var sh in sim.Shrimp)
            {
                if (sh.IsInShrimpTrain && ++train >= 2) return Get("dock.train");
                if (favorite == null && sh.IsFavorite) favorite = sh;
            }
            if (favorite != null) return string.Format(Get("dock.friend"),ResidentName(favorite),Activity(favorite));
            int crews = sim.Expeditions.ActiveExpeditions.Count;
            if (crews > 0) return string.Format(Get("dock.voyage"),crews);
            return string.Format(Get("dock.village"),Get("season."+sim.CurrentSeason),
                sim.CountCloseFriendPairs(),sim.Ecosystem.DiscoveredCodex.Count);
        }
    }
}
