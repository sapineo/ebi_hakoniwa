using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public partial class SimulationEngine
    {
        public int NaturalPathsFormedCount { get; private set; }
        public int FriendMovesCount { get; private set; }
        public int DriftBottlesFoundCount { get; private set; }
        public int ShrimpTrainsFormedCount { get; private set; }
        public string ActiveEventHeadline { get; private set; } = string.Empty;
        public float ActiveEventTimer { get; private set; }

        private float _dramaAccum;
        private float _friendMoveAccum;
        private float _dramaEventCooldown = 240f;
        private float _trainNoticeCooldown;
        private int[] _canalTileMoveCount;

        private static readonly Vector2Int[] DramaCardinalDirs =
        {
            new Vector2Int(1, 0),
            new Vector2Int(-1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(0, -1),
        };

        public SeasonKind CurrentSeason => StandardGrowth
            ? (SeasonKind)((int)(Math.Max(0.0, VillageSeconds) / (7.0 * DaySeconds)) % 4)
            : (SeasonKind)(((Math.Max(1, Day) - 1) / 7) % 4);

        public string GetSeasonLabel()
        {
            switch (CurrentSeason)
            {
                case SeasonKind.Spring: return "春";
                case SeasonKind.Summer: return "夏";
                case SeasonKind.Autumn: return "秋";
                case SeasonKind.Winter: return "冬";
                default: return "春";
            }
        }

        private void ResetVillageDrama()
        {
            NaturalPathsFormedCount = 0;
            FriendMovesCount = 0;
            DriftBottlesFoundCount = 0;
            ShrimpTrainsFormedCount = 0;
            ActiveEventHeadline = string.Empty;
            ActiveEventTimer = 0f;
            _dramaAccum = 0f;
            _friendMoveAccum = 0f;
            _dramaEventCooldown = 240f;
            _trainNoticeCooldown = 0f;
        }

        private void TickVillageDrama(float dt)
        {
            if (ActiveEventTimer > 0f)
            {
                ActiveEventTimer -= dt;
                if (ActiveEventTimer <= 0f)
                {
                    ActiveEventTimer = 0f;
                    ActiveEventHeadline = string.Empty;
                }
            }

            if (_trainNoticeCooldown > 0f)
                _trainNoticeCooldown = Mathf.Max(0f, _trainNoticeCooldown - dt);

            _dramaAccum += dt;
            if (_dramaAccum >= 4.0f)
            {
                _dramaAccum = 0f;
                TryFormDesirePathNow();
            }

            _friendMoveAccum += dt;
            if (_friendMoveAccum >= 15.0f)
            {
                _friendMoveAccum = 0f;
                TryMigrateCloseFriendNow();
            }

            TickCozyVillageEvents(dt);
        }

        /// <summary>
        /// Converts the hottest heavily-walked off-road Grass/Dirt tile into a natural desire path (Road).
        /// </summary>
        public bool TryFormDesirePathNow()
        {
            const int DesirePathStepThreshold = 8;
            int w = Map.Width;
            int h = Map.Height;
            int bestX = -1;
            int bestY = -1;
            int bestSteps = DesirePathStepThreshold - 1;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var t = Map.GetTile(x, y);
                    if (t.HasBuilding || (t.Terrain != TerrainType.Grass && t.Terrain != TerrainType.Dirt))
                        continue;
                    if (Map.Waterways.HasWaterway(x, y, WaterwayLayer.Surface))
                        continue;
                    int steps = Map.Waterways.GetOffRoadFootsteps(x, y);
                    if (steps >= DesirePathStepThreshold && steps > bestSteps)
                    {
                        bestSteps = steps;
                        bestX = x;
                        bestY = y;
                    }
                }
            }

            if (bestX < 0) return false;

            Map.SetTerrain(bestX, bestY, TerrainType.Road, 0);
            Map.Waterways.ClearOffRoadFootsteps(bestX, bestY);
            Map.Waterways.SetOffRoadHeat(bestX, bestY, 0f);
            NaturalPathsFormedCount++;
            if (NaturalPathsFormedCount == 1)
            {
                AddEventLog("えびたちの足跡が自然な小道になりました！");
                ActiveEventHeadline = "えびたちの足跡が自然な小道になりました！";
                ActiveEventTimer = 18f;
            }
            return true;
        }

        /// <summary>
        /// Lets a close friend move spontaneously into an open bed in their best friend's house.
        /// </summary>
        public bool TryMigrateCloseFriendNow()
        {
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var s = Shrimp[i];
                if (s.IsImmobilized || s.ActivityState == ShrimpActivityState.OnExpedition) continue;

                var bf = s.GetBestFriend();
                if (bf == null || bf.Affinity < ShrimpAgent.CloseFriendThreshold) continue;

                var partner = GetShrimp(bf.PartnerId);
                if (partner == null || partner.IsImmobilized || partner.HomeBuildingId <= 0 || partner.HomeBuildingId == s.HomeBuildingId)
                    continue;

                var partnerHome = GetBuilding(partner.HomeBuildingId);
                if (partnerHome == null || partnerHome.State != BuildingState.Active || !partnerHome.IsEnabled || partnerHome.DefId != "house")
                    continue;

                int baseCap = Config.Buildings.TryGetValue(partnerHome.DefId, out var def) ? Math.Max(1, def.housingCapacity) : 6;
                int cap = baseCap + (partnerHome.Renovated ? 3 : 0);
                int occ = 0;
                for (int k = 0; k < Shrimp.Count; k++)
                {
                    if (Shrimp[k].HomeBuildingId == partnerHome.InstanceId) occ++;
                }
                if (occ >= cap) continue;

                s.HomeBuildingId = partnerHome.InstanceId;
                FriendMovesCount++;
                s.AddMemory(Day, $"{partner.Name}と同じ家へ引っ越した！");
                s.AddMilestoneMemory(Day, $"moved_friend_{partner.Id}", $"{partner.Name}とルームシェアを始めた");
                AddEventLog($"🏠 {s.Name} が親友 {partner.Name} の家へ引っ越しました！");
                ActiveEventHeadline = $"🏠 {s.Name}が{partner.Name}の家へ引っ越し！";
                ActiveEventTimer = 20f;
                return true;
            }
            return false;
        }

        private static bool IsMovingOnFoot(ShrimpAgent sh) =>
            !sh.IsImmobilized &&
            sh.ActivityState != ShrimpActivityState.OnExpedition &&
            (sh.Motion == ShrimpMotion.Walk || sh.Motion == ShrimpMotion.Carry);

        private void UpdateShrimpTrains()
        {
            int w = Map.Width;
            int h = Map.Height;
            int len = w * h;
            int totalSlots = WaterwayNetwork.LayerCount * len;
            if (_canalTileMoveCount == null || _canalTileMoveCount.Length != totalSlots)
                _canalTileMoveCount = new int[totalSlots];

            Array.Clear(_canalTileMoveCount, 0, _canalTileMoveCount.Length);

            for (int i = 0; i < Shrimp.Count; i++)
            {
                var sh = Shrimp[i];
                sh.IsInShrimpTrain = false;
                if (!IsMovingOnFoot(sh)) continue;

                int tx = Mathf.Clamp(Mathf.RoundToInt(sh.GridPos.x), 0, w - 1);
                int ty = Mathf.Clamp(Mathf.RoundToInt(sh.GridPos.y), 0, h - 1);
                if (!Map.Waterways.HasWaterway(tx, ty, sh.CurrentLayer))
                    continue;

                int layerBase = WaterwayNetwork.LayerToIndex(sh.CurrentLayer) * len;
                _canalTileMoveCount[layerBase + ty * w + tx]++;
            }

            bool hasTrain = false;
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var sh = Shrimp[i];
                if (!IsMovingOnFoot(sh)) continue;

                int tx = Mathf.Clamp(Mathf.RoundToInt(sh.GridPos.x), 0, w - 1);
                int ty = Mathf.Clamp(Mathf.RoundToInt(sh.GridPos.y), 0, h - 1);
                if (!Map.Waterways.HasWaterway(tx, ty, sh.CurrentLayer))
                    continue;

                int layerBase = WaterwayNetwork.LayerToIndex(sh.CurrentLayer) * len;
                bool hasBuddy = _canalTileMoveCount[layerBase + ty * w + tx] >= 2;
                if (!hasBuddy)
                {
                    for (int d = 0; d < DramaCardinalDirs.Length; d++)
                    {
                        int nx = tx + DramaCardinalDirs[d].x;
                        int ny = ty + DramaCardinalDirs[d].y;
                        if (Map.InBounds(nx, ny) && _canalTileMoveCount[layerBase + ny * w + nx] >= 1)
                        {
                            hasBuddy = true;
                            break;
                        }
                    }
                }

                if (hasBuddy)
                {
                    sh.IsInShrimpTrain = true;
                    hasTrain = true;
                }
            }

            if (hasTrain && _trainNoticeCooldown <= 0f)
            {
                ShrimpTrainsFormedCount++;
                _trainNoticeCooldown = 30f;
                if (ShrimpTrainsFormedCount == 1)
                {
                    AddEventLog("🚃 水路でえび列車が誕生しました！");
                    ActiveEventHeadline = "🚃 水路でえび列車が誕生しました！";
                    ActiveEventTimer = 18f;
                }
            }
        }

        private void TickCozyVillageEvents(float dt)
        {
            _dramaEventCooldown -= dt;
            if (_dramaEventCooldown > 0f) return;
            if (Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface) <= 0) return;
            // Pure-idle starter 3-shrimp/3-building settlements should not receive phantom resource gifts.
            if (Shrimp.Count < 4 && Buildings.Count <= 3 && WaterFlow.ConnectedEdges.Count == 0)
            {
                _dramaEventCooldown = 60f;
                return;
            }

            _dramaEventCooldown = 300f + NextRngRange(0, 121);
            TriggerCozyVillageEvent();
        }

        /// <summary>
        /// Triggers a cozy, non-punitive village event and publishes its highlight headline.
        /// </summary>
        public void TriggerCozyVillageEvent()
        {
            var eligible = new List<int>(4) { 0 }; // 0: Drift Bottle (always eligible)
            if (WaterFlow.AverageWaterQuality < 95f || Shrimp.Count >= 6)
                eligible.Add(1); // Spring Tide Blessing
            if (CountCloseFriendPairs() >= 2 && CountActiveDecorations() >= 1)
                eligible.Add(2); // Plaza Concert
            if (Shrimp.Count >= 20 && WaterFlow.ConnectedEdges.Count > 0)
                eligible.Add(3); // Giant Shrimp Sighting

            int chosen = DriftBottlesFoundCount == 0
                ? 0
                : eligible[NextRngRange(0, eligible.Count)];

            switch (chosen)
            {
                case 0:
                    string[] gifts = { "koromo_flour", "purupuru_water", "lumber" };
                    string gift = gifts[NextRngRange(0, gifts.Length)];
                    AddToAnyWarehouse(gift, 2);
                    if (WaterFlow.ConnectedEdges.Count > 0)
                        AddToAnyWarehouse("sea_salt", 1);
                    DriftBottlesFoundCount++;
                    AddEventLog("🍾 水路に漂流瓶が流れ着きました！お土産と手紙を発見！");
                    ActiveEventHeadline = "🍾 水路に漂流瓶が流れ着きました！";
                    ActiveEventTimer = 22f;
                    break;

                case 1:
                    for (int i = 0; i < Shrimp.Count; i++)
                    {
                        var sh = Shrimp[i];
                        if (!sh.IsImmobilized)
                            sh.Stamina = Mathf.Min(100f, sh.Stamina + 10f);
                    }
                    AddEventLog("🌊 爽やかな潮風が吹き、村のえびたちが元気になりました！");
                    ActiveEventHeadline = "🌊 大潮の恵み！えびたちが元気に！";
                    ActiveEventTimer = 20f;
                    break;

                case 2:
                    for (int i = 0; i < Shrimp.Count; i++)
                    {
                        var sh = Shrimp[i];
                        if (!sh.IsImmobilized)
                        {
                            sh.Dissatisfaction = Mathf.Max(0f, sh.Dissatisfaction - 8f);
                            sh.Happiness = sh.Satisfaction;
                        }
                    }
                    AddEventLog("🎵 広場でえびたちの小さな演奏会が開かれました！");
                    ActiveEventHeadline = "🎵 広場でえびたちの小さな演奏会！";
                    ActiveEventTimer = 20f;
                    break;

                case 3:
                    AddToAnyWarehouse("sea_salt", 1);
                    int witnesses = 0;
                    for (int i = 0; i < Shrimp.Count && witnesses < 5; i++)
                    {
                        var sh = Shrimp[i];
                        if (sh.ActivityState != ShrimpActivityState.OnExpedition)
                        {
                            sh.AddMilestoneMemory(Day, "saw_giant_shrimp", "沖合で伝説の巨大えびを目撃した");
                            witnesses++;
                        }
                    }
                    AddEventLog("🦐 沖合に伝説の巨大えびが姿を見せました！");
                    ActiveEventHeadline = "🦐 沖合に伝説の巨大えびが出現！";
                    ActiveEventTimer = 22f;
                    break;
            }
        }

        public string GetTaskbarHighlightLine()
        {
            if (ActiveEventTimer > 0f && !string.IsNullOrEmpty(ActiveEventHeadline))
                return ActiveEventHeadline;

            int trainCount = 0;
            ShrimpAgent fav = null;
            for (int i = 0; i < Shrimp.Count; i++)
            {
                var sh = Shrimp[i];
                if (sh.IsInShrimpTrain) trainCount++;
                if (fav == null && sh.IsFavorite) fav = sh;
            }

            if (trainCount >= 2)
                return "🚃 水路でえび列車が進行中！";
            if (fav != null)
                return $"★{fav.Name}: {fav.StatusText}";
            if (Expeditions.ActiveExpeditions.Count > 0)
                return $"⛵ 遠征中 {Expeditions.ActiveExpeditions.Count}組";

            return $"季節:{GetSeasonLabel()} | 仲良し:{CountCloseFriendPairs()}組 | 知恵:{Ecosystem.DiscoveredCodex.Count}/12";
        }

        public int PickNextSpotlightShrimpId(int currentFollowId)
        {
            var ordered = new List<int>(Shrimp.Count);
            void Collect(Func<ShrimpAgent, bool> pred)
            {
                for (int i = 0; i < Shrimp.Count; i++)
                {
                    var sh = Shrimp[i];
                    if (sh.ActivityState == ShrimpActivityState.OnExpedition) continue;
                    if (!ordered.Contains(sh.Id) && pred(sh))
                        ordered.Add(sh.Id);
                }
            }

            Collect(sh => sh.IsFavorite);
            Collect(sh => sh.IsInShrimpTrain);
            Collect(sh => sh.ActivityState == ShrimpActivityState.Recreating || sh.ActivityState == ShrimpActivityState.MovingToSocial);
            Collect(sh => sh.SpeciesId == "commander_ebi" || sh.SpeciesId == "traffic_ebi" ||
                          sh.SpeciesId == "mama_ebi" || sh.SpeciesId == "explorer_ebi" || sh.SpeciesId == "carrier_ebi");
            Collect(_ => true);

            if (ordered.Count == 0) return -1;
            int idx = ordered.IndexOf(currentFollowId);
            if (idx >= 0 && ordered.Count > 1)
                return ordered[(idx + 1) % ordered.Count];
            return ordered[0];
        }
    }
}
