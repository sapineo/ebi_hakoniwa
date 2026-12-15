using System;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public partial class SimulationEngine
    {
        public readonly struct Shipment
        {
            public readonly int AgentId, Count;
            public readonly string Resource, Destination;
            public Shipment(int id, string resource, int count, string destination)
            {
                AgentId = id;
                Resource = resource;
                Count = count;
                Destination = destination;
            }
        }

        public event Action<Shipment> Delivered;
        public bool IsNight => TimeOfDay < .20f || TimeOfDay >= .80f;
        public static bool NightWorker(string species, int id) =>
            species == "black_tiger" || species == "ise_ebi" ||
            (species == "ebifly" && id % 3 == 0);

        public bool OffDuty(ShrimpAgent s) => StandardGrowth && NightWorker(s.SpeciesId,s.Id) != IsNight;
        public bool SleepingAtHome(ShrimpAgent s) => s.ActivityState == ShrimpActivityState.Sleeping &&
            s.HomeBuildingId > 0 && s.TargetBuildingId == s.HomeBuildingId;

        public string ShiftLabel(ShrimpAgent s) => NightWorker(s.SpeciesId,s.Id) ? "夜勤" : "日勤";

        // Recover occupants trapped by an old footprint or by construction during a trip.
        private void EscapeSealedTile(ShrimpAgent s)
        {
            var p = Vector2Int.RoundToInt(s.GridPos);
            bool Open(int x,int y) => Map.InBounds(x,y) && Map.CanTraverse(x,y);
            bool Exit(int x,int y) => Open(x-1,y) || Open(x+1,y) || Open(x,y-1) || Open(x,y+1);
            if (Exit(p.x,p.y)) return;
            for (int r=2; r<=Math.Max(Map.Width,Map.Height); r++)
            for (int dy=-r; dy<=r; dy++)
            for (int dx=-r; dx<=r; dx++)
            {
                if (Math.Max(Math.Abs(dx),Math.Abs(dy))!=r && r!=2) continue;
                int x=p.x+dx, y=p.y+dy;
                if (!Open(x,y) || !Exit(x,y)) continue;
                s.GridPos = new Vector2(x,y);
                return;
            }
        }

        private bool ReturnForShift(ShrimpAgent s)
        {
            if (!OffDuty(s) || s.IsCarrying || s.Hunger >= 80) return false;
            AssignHomeIfAvailable(s);
            var home = GetBuilding(s.HomeBuildingId);
            if (home == null || !home.IsEnabled || home.State != BuildingState.Active) return false;
            if (TryStartPathToBuilding(s, home, ShrimpActivityState.MovingToSleep, ShiftLabel(s)+"明け・帰宅中"))
                return true;
            return false;
        }

        private static int ScaleCost(int amount, int percent) =>
            amount <= 0 || percent <= 0 ? amount : Math.Max(1, amount * percent / 100);

        // Each engine owns its scaled definitions. Shared test data and existing recipes remain immutable.
        private static GameConfigDatabase WorkEconomy(GameConfigDatabase source, StageDef stage)
        {
            var db = new GameConfigDatabase();
            foreach (var r in source.ResourceOrder) { db.Resources.Add(r.id,r); db.ResourceOrder.Add(r); }
            foreach (var species in source.SpeciesOrder)
            {
                var sp = JsonUtility.FromJson<SpeciesDef>(JsonUtility.ToJson(species));
                sp.carryCapacity *= Math.Max(1, stage.carryMultiplier);
                db.Species.Add(sp.id,sp);
                db.SpeciesOrder.Add(sp);
            }
            foreach (var st in source.StageOrder) { db.Stages.Add(st.id,st); db.StageOrder.Add(st); }
            foreach (var n in source.UpgradeOrder) { db.Upgrades.Add(n.id,n); db.UpgradeOrder.Add(n); }
            foreach (var def in source.BuildingOrder)
            {
                var b = JsonUtility.FromJson<BuildingDef>(JsonUtility.ToJson(def));
                if (b.category == "process" || b.category == "gather") b.outputAmount *= Math.Max(1, stage.outputMultiplier);
                if (b.buildCost != null)
                    foreach (var c in b.buildCost)
                        if (c.resourceId == "lumber" || c.resourceId == "raw_stone")
                            c.amount = ScaleCost(c.amount, stage.constructionCostPercent);
                db.Buildings.Add(b.id,b);
                db.BuildingOrder.Add(b);
            }
            foreach (var recipe in source.RecipeOrder)
            {
                var r = JsonUtility.FromJson<FactoryRecipeDef>(JsonUtility.ToJson(recipe));
                foreach (var c in r.ingredients) c.amount = ScaleCost(c.amount, stage.recipeCostPercent);
                db.Recipes.Add(r.speciesId,r);
                db.RecipeOrder.Add(r);
            }
            return db;
        }
    }
}
