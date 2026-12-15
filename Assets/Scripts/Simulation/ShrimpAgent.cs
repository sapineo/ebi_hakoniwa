using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public enum ShrimpPersonality
    {
        Relaxed = 0,       // のんびり屋
        Hardworker = 1,    // 働き者
        Foodie = 2,        // 食いしん坊
        WaterwayLover = 3, // 水路マニア
        Caretaker = 4,     // お世話好き
        Explorer = 5       // 探検好き
    }

    public class ShrimpFriendship
    {
        public int PartnerId;
        public int Affinity;
    }

    public class ShrimpAgent
    {
        public int Id;
        public string SpeciesId;
        public string Name;
        public Vector2 GridPos;
        public IsoDirection Facing = IsoDirection.SW;
        public ShrimpMotion Motion = ShrimpMotion.Idle;
        public int HomeBuildingId = -1;
        public JobType AssignedJob = JobType.Auto;
        public ShrimpActivityState ActivityState = ShrimpActivityState.Idle;

        public int TargetBuildingId = -1;
        public Vector2Int TargetTile = new Vector2Int(-1, -1);
        public string PendingResourceId = string.Empty;
        public int PendingAmount;

        public string CarriedResourceId = string.Empty;
        public int CarriedAmount;
        public int LastMealQuality = 2; // 0=wild_forage, 1=wheat/water, 2=koromo_flour

        public float Hunger;          // 0 (full) -> 100 (starving)
        public float Fatigue;         // 0 (rested) -> 100 (exhausted)
        public float Stamina = 100f;  // 100 (energetic) -> 0 (exhausted -> immobilized, no death)
        public float Dissatisfaction; // 0 (happy) -> 100 (discontent -> immobilized, no death)
        public float Satisfaction => Mathf.Clamp(100f - Dissatisfaction, 0f, 100f);
        public bool IsImmobilized;
        public float Happiness = 85f;
        public float WorkSkill = 1.0f;
        public float Hygiene = 100f;
        public float TotonouBuffTimer;
        public bool VisitedHotBathRecently;
        public WaterwayLayer CurrentLayer = WaterwayLayer.Surface;
        public float RoleActionCooldown;
        public float SocialCooldown;
        public SocialActivityKind CurrentSocialKind = SocialActivityKind.None;
        public int SocialTargetShrimpId = -1;
        public bool IsFavorite;
        public bool IsInShrimpTrain;
        public Vector2Int LastPresenceTile = new Vector2Int(-1, -1);
        public readonly List<string> Memories = new List<string>();
        public readonly List<string> MilestoneMemories = new List<string>();
        public readonly List<string> MilestoneKeys = new List<string>();
        private readonly HashSet<string> _milestoneKeys = new HashSet<string>();
        public readonly List<ShrimpFriendship> Friendships = new List<ShrimpFriendship>();
        public const int CloseFriendThreshold = 30;
        public const int MaxRescueMilestoneHistory = 8;

        public readonly List<Vector2Int> Path = new List<Vector2Int>(64);
        public int PathIndex;
        public float StuckTimer;
        public float ActionTimer;
        public float IdleWaitTimer;
        public float AnimTime;
        public string StatusText = "待機中";

        public bool IsCarrying => !string.IsNullOrEmpty(CarriedResourceId) && CarriedAmount > 0;

        public ShrimpPersonality Personality
        {
            get
            {
                int hash = Id * 31 + (string.IsNullOrEmpty(SpeciesId) ? 0 : SpeciesId[0]);
                if (hash < 0) hash = -hash;
                return (ShrimpPersonality)(hash % 6);
            }
        }

        public string GetPersonalityLabel()
        {
            switch (Personality)
            {
                case ShrimpPersonality.Relaxed: return "のんびり屋";
                case ShrimpPersonality.Hardworker: return "働き者";
                case ShrimpPersonality.Foodie: return "食いしん坊";
                case ShrimpPersonality.WaterwayLover: return "水路マニア";
                case ShrimpPersonality.Caretaker: return "お世話好き";
                case ShrimpPersonality.Explorer: return "探検好き";
                default: return "のんびり屋";
            }
        }

        public string GetPersonalityEffectSummary()
        {
            switch (Personality)
            {
                case ShrimpPersonality.Relaxed: return "のんびり屋（休憩長め・不満溜まりにくい）";
                case ShrimpPersonality.Hardworker: return "働き者（作業速度+20%）";
                case ShrimpPersonality.Foodie: return "食いしん坊（食事回復＆満足UP）";
                case ShrimpPersonality.WaterwayLover: return "水路マニア（水路移動+18%・渋滞耐性）";
                case ShrimpPersonality.Caretaker: return "お世話好き（疲れた仲間を助ける）";
                case ShrimpPersonality.Explorer: return "探検好き（遠方採集・熟練+50%）";
                default: return "のんびり屋";
            }
        }

        public void AddMemory(int day, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Memories.Add($"{day}日目: {text}");
            if (Memories.Count > 12)
                Memories.RemoveAt(0);
        }

        public bool HasMilestoneKey(string key) => !string.IsNullOrEmpty(key) && _milestoneKeys.Contains(key);

        private static bool IsRescueMilestoneKey(string key) =>
            !string.IsNullOrEmpty(key) && (key.StartsWith("rescue_") || key.StartsWith("rescued_"));

        public bool AddMilestoneMemory(int day, string key, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            if (!string.IsNullOrEmpty(key) && _milestoneKeys.Contains(key)) return false;
            string entry = $"{day}日目: {text}";
            if (MilestoneMemories.Contains(entry)) return false;

            if (IsRescueMilestoneKey(key))
            {
                int rescueCount = 0;
                int oldestRescueIdx = -1;
                for (int i = 0; i < MilestoneKeys.Count; i++)
                {
                    if (IsRescueMilestoneKey(MilestoneKeys[i]))
                    {
                        if (oldestRescueIdx < 0) oldestRescueIdx = i;
                        rescueCount++;
                    }
                }
                if (rescueCount >= MaxRescueMilestoneHistory && oldestRescueIdx >= 0)
                {
                    string oldKey = MilestoneKeys[oldestRescueIdx];
                    MilestoneKeys.RemoveAt(oldestRescueIdx);
                    MilestoneMemories.RemoveAt(oldestRescueIdx);
                    if (!string.IsNullOrEmpty(oldKey))
                        _milestoneKeys.Remove(oldKey);
                }
            }

            if (!string.IsNullOrEmpty(key)) _milestoneKeys.Add(key);
            MilestoneKeys.Add(key ?? string.Empty);
            MilestoneMemories.Add(entry);
            return true;
        }

        public void RestoreMilestoneEntry(string key, string entry)
        {
            if (string.IsNullOrWhiteSpace(entry) || MilestoneMemories.Contains(entry)) return;
            string effectiveKey = key;
            if (string.IsNullOrEmpty(effectiveKey))
            {
                if (entry.Contains("やってきた")) effectiveKey = "origin";
                else if (entry.Contains("誕生した")) effectiveKey = "birth";
                else if (entry.Contains("初めての仕事")) effectiveKey = "first_job";
                else if (entry.Contains("初めての仲良し")) effectiveKey = "first_friend";
                else if (entry.Contains("初めて仲間")) effectiveKey = "first_help";
                else if (entry.Contains("目標達成")) effectiveKey = "stage_clear";
                else effectiveKey = string.Empty;
            }
            if (!string.IsNullOrEmpty(effectiveKey) && _milestoneKeys.Contains(effectiveKey)) return;
            if (!string.IsNullOrEmpty(effectiveKey)) _milestoneKeys.Add(effectiveKey);
            MilestoneKeys.Add(effectiveKey);
            MilestoneMemories.Add(entry);
        }

        public void RestoreMilestoneMemory(string entry) => RestoreMilestoneEntry(string.Empty, entry);

        public int GetAffinity(int partnerId)
        {
            for (int i = 0; i < Friendships.Count; i++)
                if (Friendships[i].PartnerId == partnerId)
                    return Friendships[i].Affinity;
            return 0;
        }

        public int AddAffinity(int partnerId, int delta)
        {
            if (partnerId <= 0 || partnerId == Id) return 0;
            for (int i = 0; i < Friendships.Count; i++)
            {
                if (Friendships[i].PartnerId == partnerId)
                {
                    Friendships[i].Affinity = Mathf.Clamp(Friendships[i].Affinity + delta, 0, 100);
                    return Friendships[i].Affinity;
                }
            }
            int nextVal = Mathf.Clamp(delta, 0, 100);
            if (nextVal > 0)
                Friendships.Add(new ShrimpFriendship { PartnerId = partnerId, Affinity = nextVal });
            return nextVal;
        }

        public ShrimpFriendship GetBestFriend()
        {
            ShrimpFriendship best = null;
            for (int i = 0; i < Friendships.Count; i++)
            {
                var f = Friendships[i];
                if (f.Affinity > 0 && (best == null || f.Affinity > best.Affinity))
                    best = f;
            }
            return best;
        }

        public string GetMealQualityLabel()
        {
            switch (LastMealQuality)
            {
                case 2: return "ころも粉（満足）";
                case 1: return "麦・水（普通）";
                default: return "野草（質素）";
            }
        }

        public void ClearTargetAndPath()
        {
            Path.Clear();
            PathIndex = 0;
            TargetBuildingId = -1;
            TargetTile = new Vector2Int(-1, -1);
            PendingResourceId = string.Empty;
            PendingAmount = 0;
            StuckTimer = 0f;
            ActionTimer = 0f;
            CurrentSocialKind = SocialActivityKind.None;
            SocialTargetShrimpId = -1;
        }
    }
}
