using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public class BuildingInstance
    {
        public int InstanceId;
        public string DefId;
        public int GridX;
        public int GridY;
        public int Width;
        public int Height;
        public BuildingState State;
        public float BuildProgress;
        public float BuildTimeSec;
        public float ProductionProgress;
        public bool IsEnabled = true;
        public bool Renovated;
        public float CompletedAtSimTime = -999f;

        public readonly Dictionary<string, int> DeliveredMaterials = new Dictionary<string, int>();
        public readonly Dictionary<string, int> LocalStorage = new Dictionary<string, int>();

        public int InputBufferCount;
        public int OutputBufferCount;
        public int OrganicWasteBuffer;
        public int CompostReadyBuffer;
        public float CompostBoostTimer;

        public Vector2 FootprintCenterGrid =>
            new Vector2(GridX + (Width - 1) * 0.5f, GridY + (Height - 1) * 0.5f);

        public bool ContainsTile(int tx, int ty) =>
            tx >= GridX && tx < GridX + Width && ty >= GridY && ty < GridY + Height;

        public int GetDelivered(string resourceId) =>
            DeliveredMaterials.TryGetValue(resourceId, out int val) ? val : 0;

        public void AddDelivered(string resourceId, int amount)
        {
            DeliveredMaterials[resourceId] = GetDelivered(resourceId) + amount;
        }

        public int GetStored(string resourceId) =>
            LocalStorage.TryGetValue(resourceId, out int val) ? val : 0;

        public void AddStored(string resourceId, int amount)
        {
            if (amount <= 0) return;
            LocalStorage[resourceId] = GetStored(resourceId) + amount;
        }

        public int RemoveStored(string resourceId, int amount)
        {
            int cur = GetStored(resourceId);
            int taken = Math.Min(cur, Math.Max(0, amount));
            if (taken > 0)
            {
                LocalStorage[resourceId] = cur - taken;
            }
            return taken;
        }

        public int GetTotalStored()
        {
            int total = 0;
            foreach (var kv in LocalStorage) total += kv.Value;
            return total;
        }

        public bool HasAllConstructionMaterials(BuildingDef def)
        {
            if (def?.buildCost == null) return true;
            for (int i = 0; i < def.buildCost.Count; i++)
            {
                var c = def.buildCost[i];
                if (GetDelivered(c.resourceId) < c.amount)
                    return false;
            }
            return true;
        }

        public ResourceAmount GetNextNeededConstructionMaterial(BuildingDef def)
        {
            if (def?.buildCost == null) return null;
            for (int i = 0; i < def.buildCost.Count; i++)
            {
                var c = def.buildCost[i];
                int rem = c.amount - GetDelivered(c.resourceId);
                if (rem > 0)
                    return new ResourceAmount(c.resourceId, rem);
            }
            return null;
        }
    }
}
