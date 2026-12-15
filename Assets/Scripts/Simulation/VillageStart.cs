using System;

namespace EbiHakoniwa.Simulation
{
    // Zero is intentional: villages saved before missions retain all controls.
    public enum VillageMission { Free, InspectStock, FinishFarm, ProduceShrimp, Complete }

    public partial class SimulationEngine
    {
        public VillageMission Mission { get; private set; }
        public bool CanBuild => Mission != VillageMission.InspectStock;
        public bool CanProduce => CanBuild && Mission != VillageMission.FinishFarm;

        public void BeginIntroduction()
        {
            if (StandardGrowth && Mission == VillageMission.Free && TotalSimSeconds == 0)
                Mission = VillageMission.InspectStock;
        }

        public bool InspectStock()
        {
            if (Mission != VillageMission.InspectStock) return false;
            Mission = VillageMission.FinishFarm;
            return true;
        }

        internal void OnFirstProduction()
        {
            if (Mission == VillageMission.ProduceShrimp) Mission = VillageMission.Complete;
        }

        private void CheckFarm()
        {
            if (Mission == VillageMission.FinishFarm && HasActiveBuilding("farm"))
                Mission = VillageMission.ProduceShrimp;
        }

        public bool NeedsWorkshop(string id) =>
            StandardGrowth && !Buildings.Exists(b => b.DefId == id && b.State == BuildingState.Active);

        // The warehouse can bootstrap missing chains, but cannot substitute for industrial production.
        private void HandProcess(double before)
        {
            int batches = (int)(VillageSeconds / 10) - (int)(before / 10);
            if (batches <= 0 || !HasActiveBuilding("warehouse") || Shrimp.Count <= ImmobilizedCount) return;
            int made = 0;
            void Process(string facility, string raw, string product, int limit, int yield)
            {
                int need = limit - GetTotalStock(product);
                if (need <= 0 || !NeedsWorkshop(facility)) return;
                int left = Math.Min(batches, (need + yield - 1) / yield);
                foreach (var wh in _activeWarehouses)
                {
                    if (!wh.IsEnabled) continue;
                    int available = wh.GetStored(raw) - Reservations.GetReservedStock(wh.InstanceId,raw);
                    if (raw == "raw_stone") available -= 8;
                    int taken = Math.Min(left, available);
                    if (taken <= 0) continue;
                    int count = Math.Min(need, taken * yield);
                    wh.RemoveStored(raw,taken);
                    wh.AddStored(product,count);
                    RecordFlow(raw,0,0,taken);
                    RecordFlow(product,0,count,0);
                    need -= count;
                    made += count;
                    left -= taken;
                    if (left == 0) break;
                }
            }

            Process("lumbermill","raw_wood","lumber",36,2);
            Process("waterworks","raw_water","purupuru_water",30,2);
            Process("refinery","raw_stone","life_crystal",8,1);
            Process("mill","koromo_wheat","koromo_flour",30,2);
            // Without a farm, the same wild grain used for emergency meals is ground by hand.
            if (NeedsWorkshop("farm") && GetTotalStock("koromo_wheat") == 0)
            {
                int flour = Math.Min(batches, 24 - GetTotalStock("koromo_flour"));
                if (flour > 0)
                {
                    _activeWarehouses.Find(w => w.IsEnabled).AddStored("koromo_flour",flour);
                    RecordFlow("koromo_flour",0,flour,0);
                    made += flour;
                }
            }
            if (made > 0) LastHandProcess = VillageSeconds;
        }

        public double LastHandProcess { get; private set; }
    }
}
