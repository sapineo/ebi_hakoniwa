using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public partial class SimulationEngine
    {
        private int RenovatedCount;
        private const int RenovationCost = 2;

        private static string Renovation(string id, out string material)
        {
            material = "sea_salt";
            if (id == "house") return "潮風の長屋（定員＋3体）";
            if (id == "dining") return "海塩食堂（食事の快適さを支える人数が2倍）";
            material = "wild_herb";
            return id == "rest" ? "薬草の休み処（休息の快適さを支える人数が2倍）" : "";
        }

        public string GetRenovationProposal(BuildingInstance b)
        {
            if (b == null || b.State != BuildingState.Active || Shrimp.Count == 0) return "";
            string plan = Renovation(b.DefId, out string material);
            if (plan.Length == 0) return "";
            if (b.Renovated) return $"改築済み　{plan}";
            var proposer = Shrimp.Find(sh => sh.HomeBuildingId == b.InstanceId) ?? Shrimp[b.InstanceId % Shrimp.Count];
            string coast = material == "sea_salt" ? "北・東・北東・北西" : "南・西・南東・南西";
            return $"{proposer.Name}の提案　{plan}\n{coast}の遠征で入手　{Config.GetResourceName(material)} {GetTotalStock(material)}/{RenovationCost}";
        }

        public bool TryRenovate(int id, out string message)
        {
            var b = GetBuilding(id);
            message = "改築できる稼働施設を選んでください";
            if (b == null || b.State != BuildingState.Active || !b.IsEnabled || b.Renovated) return false;
            string plan = Renovation(b.DefId, out string material);
            if (plan.Length == 0) return false;
            if (GetTotalStock(material) < RenovationCost)
            {
                message = $"遠征で{Config.GetResourceName(material)}を{RenovationCost}個集めよう";
                return false;
            }
            ConsumeFromColonyStock(material, RenovationCost);
            b.Renovated = true;
            BuildingLayoutVersion++;
            if (b.DefId == "house") AssignHomelessShrimp();
            message = $"{plan}に改築しました";
            AddEventLog(message);
            return true;
        }
    }
}
