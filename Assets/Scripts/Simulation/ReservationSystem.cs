using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    /// <summary>
    /// Prevents concurrent shrimp from double-claiming limited resource nodes, building slots, or warehouse stock.
    /// </summary>
    public class ReservationSystem
    {
        private readonly Dictionary<int, HashSet<int>> _tileNodeReservations = new Dictionary<int, HashSet<int>>();
        private readonly Dictionary<int, HashSet<int>> _buildingSlotReservations = new Dictionary<int, HashSet<int>>();
        private readonly Dictionary<(int buildingId, string resourceId), Dictionary<int, int>> _stockReservations =
            new Dictionary<(int, string), Dictionary<int, int>>();

        public int ActiveTileReservationCount
        {
            get
            {
                int total = 0;
                foreach (var kv in _tileNodeReservations) total += kv.Value.Count;
                return total;
            }
        }

        public int ActiveBuildingReservationCount
        {
            get
            {
                int total = 0;
                foreach (var kv in _buildingSlotReservations) total += kv.Value.Count;
                return total;
            }
        }

        public bool IsTileNodeReserved(Vector2Int tile, int maxConcurrent = 1, int mapWidth = 64)
        {
            int key = tile.y * mapWidth + tile.x;
            return _tileNodeReservations.TryGetValue(key, out var set) && set.Count >= maxConcurrent;
        }

        public bool TryReserveTileNode(Vector2Int tile, int shrimpId, int maxConcurrent = 1, int mapWidth = 64)
        {
            int key = tile.y * mapWidth + tile.x;
            if (!_tileNodeReservations.TryGetValue(key, out var set))
            {
                set = new HashSet<int>();
                _tileNodeReservations[key] = set;
            }
            if (set.Contains(shrimpId)) return true;
            if (set.Count >= maxConcurrent) return false;
            set.Add(shrimpId);
            return true;
        }

        public bool OwnsSlot(int buildingId,int shrimpId) =>
            _buildingSlotReservations.TryGetValue(buildingId,out var ids) && ids.Contains(shrimpId);

        public void RestoreSlot(int buildingId,int shrimpId,bool reserved)
        {
            if (reserved) TryReserveBuildingSlot(buildingId,shrimpId,int.MaxValue);
            else if (_buildingSlotReservations.TryGetValue(buildingId,out var ids)) ids.Remove(shrimpId);
        }

        public bool HasAvailableBuildingSlot(int buildingId, int maxCapacity)
        {
            if (maxCapacity <= 0) return false;
            return !_buildingSlotReservations.TryGetValue(buildingId, out var set) || set.Count < maxCapacity;
        }

        public bool TryReserveBuildingSlot(int buildingId, int shrimpId, int maxCapacity)
        {
            if (maxCapacity <= 0) return false;
            if (!_buildingSlotReservations.TryGetValue(buildingId, out var set))
            {
                set = new HashSet<int>();
                _buildingSlotReservations[buildingId] = set;
            }
            if (set.Contains(shrimpId)) return true;
            if (set.Count >= maxCapacity) return false;
            set.Add(shrimpId);
            return true;
        }

        public int GetReservedStock(int buildingId, string resourceId)
        {
            if (!_stockReservations.TryGetValue((buildingId, resourceId), out var map))
                return 0;
            int sum = 0;
            foreach (var kv in map) sum += kv.Value;
            return sum;
        }

        public int GetShrimpStockReservation(int buildingId, string resourceId, int shrimpId)
        {
            if (!_stockReservations.TryGetValue((buildingId, resourceId), out var map))
                return 0;
            return map.TryGetValue(shrimpId, out int amount) ? amount : 0;
        }

        public bool TryReserveStock(int buildingId, string resourceId, int shrimpId, int requestedAmount, int currentAvailable)
        {
            if (requestedAmount <= 0) return false;
            int alreadyReserved = GetReservedStock(buildingId, resourceId);
            int free = currentAvailable - alreadyReserved;
            if (free < requestedAmount) return false;

            var key = (buildingId, resourceId);
            if (!_stockReservations.TryGetValue(key, out var map))
            {
                map = new Dictionary<int, int>();
                _stockReservations[key] = map;
            }
            map[shrimpId] = requestedAmount;
            return true;
        }

        public int ConsumeStockReservation(int buildingId, string resourceId, int shrimpId)
        {
            var key = (buildingId, resourceId);
            if (!_stockReservations.TryGetValue(key, out var map))
                return 0;
            if (!map.TryGetValue(shrimpId, out int amount))
                return 0;
            map.Remove(shrimpId);
            return amount;
        }

        public void ReleaseAllForShrimp(int shrimpId)
        {
            foreach (var kv in _tileNodeReservations)
                kv.Value.Remove(shrimpId);
            foreach (var kv in _buildingSlotReservations)
                kv.Value.Remove(shrimpId);
            foreach (var kv in _stockReservations)
                kv.Value.Remove(shrimpId);
        }

        public void ReleaseAllForBuilding(int buildingId)
        {
            _buildingSlotReservations.Remove(buildingId);
            var keysToRemove = new List<(int buildingId, string resourceId)>();
            foreach (var kv in _stockReservations)
            {
                if (kv.Key.buildingId == buildingId)
                    keysToRemove.Add(kv.Key);
            }
            for (int i = 0; i < keysToRemove.Count; i++)
                _stockReservations.Remove(keysToRemove[i]);
        }

        public void ClearAll()
        {
            _tileNodeReservations.Clear();
            _buildingSlotReservations.Clear();
            _stockReservations.Clear();
        }
    }
}
