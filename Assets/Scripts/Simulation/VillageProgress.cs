using System;
using System.Text;

namespace EbiHakoniwa.Simulation
{
    public partial class SimulationEngine
    {
        private readonly bool _useStagePace;
        public bool StandardGrowth => _useStagePace && CurrentStage.growthProfile == "standard_30day";
        public double VillageSeconds { get; private set; }
        public double SettlementSeconds { get; private set; }
        public string VillageNews { get; private set; }
        public string GardenStory { get; private set; }
        private const double DaySeconds = 86400;
        public static int ElapsedDays(double seconds) => Math.Max(0, (int)(seconds / DaySeconds));
        public int DisplayDays => ElapsedDays(VillageSeconds) + 1;

        // Legacy text only stored a cycle number. Bound the estimate by the save's own date.
        private static string VillageDate(string line, SaveDataV1 data)
        {
            if (data.hasVillageDates || string.IsNullOrEmpty(line)) return line;
            bool log = line[0] == '[';
            int start = log ? 1 : 0;
            int marker = line.IndexOf('日');
            if (marker <= start || marker + 1 >= line.Length || line[marker+1] != (log ? ']' : '目') ||
                !int.TryParse(line.Substring(start, marker-start), out int cycle) || cycle < 1) return line;
            int last = ElapsedDays(data.villageSeconds > 0 ? data.villageSeconds : data.totalSimSeconds) + 1;
            int day = Math.Min(last, (cycle - 1) / 480 + 1);
            return (log ? "[" : "") + day + "日目" + line.Substring(marker + (log ? 1 : 2));
        }

        private static string RestoreNews(SaveDataV1 data)
        {
            if (data.hasVillageDates || string.IsNullOrEmpty(data.villageNews)) return data.villageNews ?? "";
            string[] lines = data.villageNews.Split('\n');
            for (int i = 0; i < lines.Length; i++) lines[i] = VillageDate(lines[i], data);
            return string.Join("\n", lines);
        }
        private static readonly double[] Days = { 0, 1.0 / 24, 1, 3, 10, 21, 29.5 };
        private static readonly int[] Residents = { 10, 12, 15, 25, 50, 80, 100 };

        public static double TimeForPopulation(int population)
        {
            for (int i = 1; i < Residents.Length; i++)
                if (population <= Residents[i])
                    return DaySeconds * (Days[i - 1] + (Days[i] - Days[i - 1]) *
                        Math.Max(0, population - Residents[i - 1]) / (Residents[i] - Residents[i - 1]));
            return Days[Days.Length - 1] * DaySeconds;
        }

        public static int GrowthTarget(double seconds)
        {
            double days = Math.Max(0, seconds / DaySeconds);
            for (int i = 1; i < Days.Length; i++)
                if (days < Days[i])
                {
                    double ratio = (days - Days[i - 1]) / (Days[i] - Days[i - 1]);
                    return Residents[i - 1] + (int)(ratio * (Residents[i] - Residents[i - 1]));
                }
            return 100;
        }

        public int SettlementCapacity(out string reason) =>
            CheckServices(GrowthTarget(SettlementSeconds), out reason);

        private int CheckServices(int limit, out string reason)
        {
            reason = "次の定住枠を準備中";
            if (limit > 12 && (!HasActiveBuilding("waterworks") || !HasActiveBuilding("dining")))
            {
                reason = "水加工施設と食堂を稼働させよう";
                return 12;
            }
            if (limit > 25 && (!HasActiveBuilding("rest") || !HasActiveBuilding("recreation")))
            {
                reason = "休憩所と娯楽施設を稼働させよう";
                return 25;
            }
            if (limit > 50 && (!HasActiveBuilding("waste_station") || !HasActiveBuilding("bathhouse")))
            {
                reason = "ごみ集積所とお風呂を稼働させよう";
                return 50;
            }
            if (limit > 80 && (!HasActiveBuilding("clinic") || CountActiveDecorations() < 3))
            {
                reason = "診療所と装飾3つを整えよう";
                return 80;
            }
            if (limit == 100) reason = "百えびの村。水質と満足度を維持しよう";
            return limit;
        }

        public const int InvitationCost = 2;

        public bool TryInvite(string speciesId, out string reason)
        {
            int occupied = Shrimp.Count + Factory.Queue.Count;
            if (!StandardGrowth || occupied >= Residents[Residents.Length - 1])
            {
                reason = "特別招致の対象外です";
                return false;
            }
            if (occupied < SettlementCapacity(out reason))
            {
                reason = "空き枠があります。通常の生産指示を使えます";
                return false;
            }
            if (CheckServices(occupied + 1, out reason) <= occupied) return false;
            if (GetTotalStock("sea_salt") < InvitationCost || GetTotalStock("wild_herb") < InvitationCost)
            {
                reason = $"特別招致には海塩と薬草が各{InvitationCost}個必要です";
                return false;
            }

            // Reserve the new place and the requested species in the same operation.
            double previous = SettlementSeconds;
            SettlementSeconds = Math.Max(previous, TimeForPopulation(occupied + 1) + 0.001);
            if (!Factory.TryEnqueueShrimpAutoFactory(this, speciesId, out reason))
            {
                SettlementSeconds = previous;
                return false;
            }
            ConsumeFromColonyStock("sea_salt", InvitationCost);
            ConsumeFromColonyStock("wild_herb", InvitationCost);
            AddEventLog($"特別招致で定住枠が{occupied + 1}体に増えました");
            return true;
        }

        private double SettlementRate()
        {
            RefreshBuildingIndex();
            double rate = 1;
            if (Expeditions.CompletedExpeditionsCount > 0) rate += 0.5;
            rate += Math.Min(3, RenovatedCount) * 0.5;
            if (RenovatedCount > 0 && (WaterFlow.PoweredBuildingIds.Count > 0 || WaterFlow.GreenhouseFarmIds.Count > 0)) rate += 0.5;
            if (RenovatedCount > 0 && Ecosystem.IsWasteCycleActive) rate += 0.5;
            return rate;
        }

        public string GrowthReport(bool compact = false)
        {
            int limit = SettlementCapacity(out string reason);
            if (limit < 100 && limit == GrowthTarget(SettlementSeconds))
            {
                double minutes = Math.Ceiling((TimeForPopulation(limit + 1) - SettlementSeconds) / (60 * SettlementRate()));
                reason = $"次の定住枠まであと約{(int)minutes / 60}時間{(int)minutes % 60}分（等速）";
            }
            if (compact)
                return $"定住枠 {Shrimp.Count}/{limit}体　村の成長 ×{SettlementRate():0.0}　詳しくはガイドへ\n{reason}";
            return $"定住枠 {Shrimp.Count}/{limit}体　村の成長 ×{SettlementRate():0.0}　季節 {GetSeasonLabel()}　{DisplayDays}日目\n" +
                $"{reason}\n遠征帰還＋0.5　改築1件＋0.5（3件まで）\n改築後は温室・水車と堆肥循環でさらに加速\n水質 {WaterFlow.AverageWaterQuality:F0}%　満足度 {AverageSatisfaction:F0}%";
        }

        private void AdvanceVillage(float dt)
        {
            int previousDay = (int)(VillageSeconds / DaySeconds);
            double before = VillageSeconds;
            VillageSeconds += dt;
            if (!StandardGrowth) return;
            HandProcess(before);
            CheckFarm();
            SettlementSeconds += dt * SettlementRate();
            if (previousDay == (int)(VillageSeconds / DaySeconds) || !Policy.AllowAutoBuild ||
                Shrimp.Count < 10 || CountActiveDecorations() >= 3 || GetTotalStock("lumber") < 12) return;
            foreach (var sh in Shrimp)
            {
                var friend = sh.GetBestFriend();
                if (friend == null || friend.Affinity < ShrimpAgent.CloseFriendThreshold) continue;
                var partner = GetShrimp(friend.PartnerId);
                if (partner == null) continue;
                const string flower = "decor_flowerbed";
                if (CountBuildingsByDefAnyState(flower) > CountActiveBuildingsByDef(flower)) return;
                if (AutomationSystem.TryFindDistributedBuildSpot(this, flower, Buildings.Count, out int x, out int y) &&
                    TryPlacePlannedBuilding(flower, x, y, out _, out _))
                {
                    GardenStory = $"{sh.Name}と{partner.Name}が花壇を計画しました（{x}, {y}）";
                    sh.AddMemory(DisplayDays, GardenStory);
                    partner.AddMemory(DisplayDays, GardenStory);
                    AddEventLog(GardenStory);
                }
                return;
            }
        }

        public static string FormatAbsence(double seconds)
        {
            int minutes = (int)Math.Round(seconds / 60, MidpointRounding.AwayFromZero);
            if (minutes < 60) return $"{minutes}分";
            return minutes % 60 == 0 ? $"{minutes / 60}時間" : $"{minutes / 60}時間{minutes % 60}分";
        }

        private void PublishNews(OfflineProgressSession session)
        {
            var summary = LastOfflineSummary;
            var text = new StringBuilder();
            text.AppendLine($"留守の間の{FormatAbsence(summary.SimulatedSeconds)}　誕生 {summary.ShrimpBorn}体　完成 {summary.BuildingsCompleted}棟　地上水路 ＋{summary.WaterwaysBuilt}");
            text.AppendLine($"仲良しペア ＋{Math.Max(0, CountCloseFriendPairs() - session.BeforeFriends)}組　知恵ぶくろ ＋{Ecosystem.DiscoveredCodex.Count - session.BeforeDiscoveries}件");
            int trips = Expeditions.CompletedExpeditionsCount - session.BeforeTrips;
            if (trips > 0 && Expeditions.History.Count > 0)
                text.AppendLine($"帰還 {trips}回　最新の便\n{Expeditions.History[Expeditions.History.Count - 1]}");
            if (GardenStory != session.BeforeGarden) text.AppendLine(GardenStory);
            VillageNews = text.ToString();
        }

        public string Newspaper()
        {
            var text = new StringBuilder();
            text.AppendLine($"【{GetSeasonLabel()}・{DisplayDays}日目】");
            text.AppendLine(string.IsNullOrEmpty(VillageNews) ? "次のお留守番から、村で起きたことをお届けします。" : VillageNews);
            text.AppendLine(StandardGrowth ? GrowthReport() : GetPopulationCapBreakdownText());
            if (NaturalPathsFormedCount > 0 || FriendMovesCount > 0 || DriftBottlesFoundCount > 0 || ShrimpTrainsFormedCount > 0)
                text.AppendLine($"\n村の暮らし　小道 {NaturalPathsFormedCount}マス　仲良し引っ越し {FriendMovesCount}回　漂流瓶 {DriftBottlesFoundCount}個　えび列車 {ShrimpTrainsFormedCount}回");
            text.AppendLine($"\n遠征のお土産　海塩 {GetTotalStock("sea_salt")}　薬草 {GetTotalStock("wild_herb")}");
            foreach (string type in new[] { "house", "dining", "rest" })
            {
                var b = Buildings.Find(item => item.DefId == type && item.State == BuildingState.Active && item.IsEnabled && !item.Renovated);
                if (b != null) text.AppendLine($"（{b.GridX},{b.GridY}）{GetRenovationProposal(b)}");
            }
            return text.ToString();
        }
    }
}
