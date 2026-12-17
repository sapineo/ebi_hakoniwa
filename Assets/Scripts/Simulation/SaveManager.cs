using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    [Serializable]
    public class SavedResourceStack
    {
        public string resourceId;
        public int amount;
    }

    [Serializable]
    public class SavedTileOverride
    {
        public int x;
        public int y;
        public int terrain;
        public int remaining;
        public float regenTimer;
    }

    [Serializable]
    public class SavedBuildingData
    {
        public int instanceId;
        public string defId;
        public int gridX;
        public int gridY;
        public int state;
        public float buildProgress;
        public float completedAt;
        public float productionProgress;
        public bool isEnabled;
        public bool renovated;
        public int inputBufferCount;
        public int outputBufferCount;
        public int organicWasteBuffer;
        public int compostReadyBuffer;
        public float compostBoostTimer;
        public List<SavedResourceStack> deliveredMaterials = new List<SavedResourceStack>();
        public List<SavedResourceStack> localStorage = new List<SavedResourceStack>();
    }

    [Serializable]
    public class SavedWaterwayTile
    {
        public int x;
        public int y;
        public int layer;
        public bool hasGate;
        public int flowX;
        public int flowY;
        public bool hasWaterProps;
        public int routeOverflow;
        public float waterQuality = 85f;
        public float waterTemp = 50f;
        public bool hasMist;
        public bool isLoop;
        public float flowSpeed = 1f;
    }

    [Serializable]
    public class SavedMilestoneEntry
    {
        public string key;
        public string text;
    }

    [Serializable]
    public class SavedHeatTile
    {
        public int x;
        public int y;
        public float heat;
        public int footsteps;
    }

    [Serializable]
    public class SavedFriendshipData
    {
        public int partnerId;
        public int affinity;
    }

    [Serializable]
    public class SavedShrimpData
    {
        public int id;
        public string speciesId;
        public string name;
        public float gridX;
        public float gridY;
        public int facing;
        public int homeBuildingId;
        public int assignedJob;
        public int activityState;
        public int targetBuildingId = -1;
        public int targetTileX = -1;
        public int targetTileY = -1;
        public string pendingResourceId;
        public int pendingAmount;
        public int reservedStockAmount;
        public float actionTimer;
        public string statusText;
        public string carriedResourceId;
        public int carriedAmount;
        public int lastMealQuality = 2;
        public float hunger;
        public float fatigue;
        public float stamina = 100f;
        public float dissatisfaction;
        public bool isImmobilized;
        public int currentLayer;
        public float happiness;
        public float workSkill;
        public float hygiene = 100f;
        public float totonouBuffTimer;
        public bool visitedHotBathRecently;
        public int currentSocialKind;
        public int socialTargetShrimpId = -1;
        public float socialCooldown;
        public float roleActionCooldown;
        public float idleWaitTimer;
        public float stuckTimer;
        public int motion, presenceX, presenceY;
        public float animTime;
        public bool inTrain, reservedBuildingSlot;
        public bool isFavorite;
        public List<int> pathPacked = new List<int>();
        public int pathIndex;
        public List<string> memories = new List<string>();
        public List<string> milestoneMemories = new List<string>();
        public List<SavedMilestoneEntry> milestoneEntries = new List<SavedMilestoneEntry>();
        public List<SavedFriendshipData> friendships = new List<SavedFriendshipData>();
    }

    public enum SaveLoadStatus
    {
        Loaded = 0,
        LoadedFromBackup = 1,
        NotFound = 2,
        FailedCorrupt = 3,
        FailedUnsupportedVersion = 4
    }

    [Serializable]
    public class SavedFlowEntry
    {
        public string resourceId;
        public int gathered;
        public int processed;
        public int consumed;
    }

    [Serializable]
    public class SaveDataV1
    {
        public int schemaVersion = 3;
        public bool hasTickSnapshot;
        public double lastHandProcess;
        public float averageSatisfaction;
        public string savedAtIso;
        public int population;
        public bool hasSlotSnapshot;
        public string stageId = "stage1_koromo_canal";
        public bool isStageCleared;
        public float clearedAtSimSeconds;
        public float clearHoldProgressSec;
        public int mapWidth;
        public int mapHeight;
        public int mapSeed;
        public float totalSimSeconds;
        public double settlementSeconds;
        public double villageSeconds;
        public bool hasVillageDates;
        public int missionStep;
        public string villageNews;
        public string villageGarden;
        public int naturalPathsFormedCount;
        public int friendMovesCount;
        public int driftBottlesFoundCount;
        public int shrimpTrainsFormedCount;
        public string activeEventHeadline, activeEventKind;
        public int eventResidentId, eventFriendId;
        public float activeEventTimer;
        public float dramaEventCooldown;
        public float dramaAccum;
        public float friendMoveAccum;
        public float trainNoticeCooldown;
        public int day;
        public float timeOfDay;
        public float simSpeed;
        public bool hasSimSpeed;
        public int nextBuildingId;
        public int nextShrimpId;
        public int nextOrderId;
        public int totalProducedCount;
        public int aiStartCursor;
        public uint rngState = 2026u;
        public float colonyWaste;
        public float routeSampleRemaining;
        public float waterFlowAccum;
        public float ecosystemEvalAccum;
        public int compostDeliveriesCount;
        public int completedExpeditionsCount;
        public int nextExpeditionId = 1;
        public AutomationPolicy automationPolicy = new AutomationPolicy();

        public List<SavedTileOverride> tileOverrides = new List<SavedTileOverride>();
        public List<SavedWaterwayTile> waterways = new List<SavedWaterwayTile>();
        public List<SavedHeatTile> offRoadHeat = new List<SavedHeatTile>();
        public List<string> unlockedUpgrades = new List<string>();
        public List<string> claimedColonyMilestones = new List<string>();
        public List<string> discoveredCodex = new List<string>();
        public List<ExpeditionRecord> activeExpeditions = new List<ExpeditionRecord>();
        public List<string> expeditionHistory = new List<string>();
        public List<SavedBuildingData> buildings = new List<SavedBuildingData>();
        public List<SavedShrimpData> shrimp = new List<SavedShrimpData>();
        public List<FactoryOrder> factoryOrders = new List<FactoryOrder>();
        public List<SavedFlowEntry> flowStats = new List<SavedFlowEntry>();
        public List<string> eventLog = new List<string>();
    }

    public static class SaveManager
    {
        public const int CurrentSchemaVersion = 3;
        public static string LastLoadedSavedAtIso { get; private set; }

        public const int SlotCount = 3;
        public static int ActiveSlot { get; private set; } = 1;
        public static string DefaultSavePath => SlotPath(ActiveSlot);

        public static string SlotPath(int slot, string directory = null)
        {
            if (slot < 1 || slot > SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
            string file = slot == 1 ? "ebi_hakoniwa_save_v1.json" : $"ebi_hakoniwa_slot{slot}_v1.json";
            return Path.Combine(directory ?? Application.persistentDataPath,file);
        }

        public static bool SlotExists(int slot, string directory = null)
        {
            string path = SlotPath(slot,directory);
            return File.Exists(path) || File.Exists(BackupPathFor(path));
        }

        public static void SelectSlot(int slot)
        {
            SlotPath(slot);
            ActiveSlot = slot;
        }

        public static string BackupPathFor(string savePath) => savePath + ".bak";

        public static bool SaveAtomic(SimulationEngine sim, string path = null)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultSavePath : path;
            string tmp = target + ".tmp";
            string bak = BackupPathFor(target);

            try
            {
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                SaveDataV1 data = sim.CaptureSaveData();
                data.savedAtIso = DateTime.UtcNow.ToString("O");
                string json = JsonUtility.ToJson(data, true);

                File.WriteAllText(tmp, json, System.Text.Encoding.UTF8);

                if (File.Exists(target))
                {
                    if (File.Exists(bak))
                        File.Delete(bak);
                    File.Move(target, bak);
                }

                File.Move(tmp, target);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SaveManager] Save failed: {ex.Message}");
                if (File.Exists(tmp))
                {
                    try { File.Delete(tmp); } catch { /* ignore cleanup error */ }
                }
                return false;
            }
        }

        public static bool TryLoadWithBackup(SimulationEngine sim, string path, out bool usedBackup, out string message)
        {
            bool ok = TryLoadWithStatus(sim, path, out var status, out message);
            usedBackup = status == SaveLoadStatus.LoadedFromBackup;
            return ok;
        }

        public static bool TryLoadWithStatus(SimulationEngine sim, string path, out SaveLoadStatus status, out string message)
        {
            if (!TryLoadRecord(sim, path, out status, out message, out string savedAt)) return false;
            LastLoadedSavedAtIso = savedAt;
            return true;
        }

        internal static bool TryLoadRecord(SimulationEngine sim, string path, out SaveLoadStatus status, out string message, out string savedAt)
        {
            savedAt = null;
            string target = string.IsNullOrEmpty(path) ? DefaultSavePath : path;
            string bak = BackupPathFor(target);
            bool hasPrimary = File.Exists(target);
            bool hasBak = File.Exists(bak);
            message = string.Empty;

            if (!hasPrimary && !hasBak)
            {
                status = SaveLoadStatus.NotFound;
                message = "セーブファイルが存在しません。";
                return false;
            }

            SaveLoadStatus primaryErrStatus = SaveLoadStatus.NotFound;
            if (hasPrimary)
            {
                if (TryLoadFile(sim, target, out primaryErrStatus, out message, out savedAt))
                {
                    status = SaveLoadStatus.Loaded;
                    return true;
                }
                // Never silently downgrade a newer-format primary save by falling back to an older .bak
                if (primaryErrStatus == SaveLoadStatus.FailedUnsupportedVersion)
                {
                    status = SaveLoadStatus.FailedUnsupportedVersion;
                    return false;
                }
            }

            SaveLoadStatus bakErrStatus = SaveLoadStatus.NotFound;
            string bakMsg = string.Empty;
            if (hasBak && TryLoadFile(sim, bak, out bakErrStatus, out bakMsg, out savedAt))
            {
                status = SaveLoadStatus.LoadedFromBackup;
                message = $"メインセーブの読込に失敗したためバックアップから復元しました ({bakMsg})";
                return true;
            }
            else if (hasBak && string.IsNullOrEmpty(message))
            {
                message = bakMsg;
            }

            if (primaryErrStatus == SaveLoadStatus.FailedUnsupportedVersion || bakErrStatus == SaveLoadStatus.FailedUnsupportedVersion)
                status = SaveLoadStatus.FailedUnsupportedVersion;
            else
                status = SaveLoadStatus.FailedCorrupt;

            return false;
        }

        public static string QuarantineCorruptFile(string savePath = null)
        {
            string target = string.IsNullOrEmpty(savePath) ? DefaultSavePath : savePath;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
            string dest = string.Empty;
            try
            {
                if (File.Exists(target))
                {
                    dest = $"{target}.quarantine_{stamp}.bak";
                    File.Copy(target, dest, overwrite: false);
                }
                string bak = BackupPathFor(target);
                if (File.Exists(bak))
                {
                    string bakDest = $"{bak}.quarantine_{stamp}.bak";
                    File.Copy(bak, bakDest, overwrite: false);
                    if (string.IsNullOrEmpty(dest)) dest = bakDest;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Quarantine copy failed: {ex.Message}");
            }
            return dest;
        }

        private static bool TryLoadFile(SimulationEngine sim, string filePath, out SaveLoadStatus status, out string message, out string savedAt)
        {
            savedAt = null;
            message = string.Empty;
            if (!File.Exists(filePath))
            {
                status = SaveLoadStatus.NotFound;
                message = "セーブファイルが存在しません。";
                return false;
            }

            try
            {
                string json = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    status = SaveLoadStatus.FailedCorrupt;
                    message = "空のセーブファイルです。";
                    return false;
                }

                var data = JsonUtility.FromJson<SaveDataV1>(json);
                if (data == null || data.schemaVersion <= 0 || data.buildings == null || data.shrimp == null)
                {
                    status = SaveLoadStatus.FailedCorrupt;
                    message = "セーブデータの構造が不正です。";
                    return false;
                }

                if (data.schemaVersion > CurrentSchemaVersion)
                {
                    status = SaveLoadStatus.FailedUnsupportedVersion;
                    message = $"未対応のセーブバージョンです (v{data.schemaVersion})";
                    return false;
                }

                // Semantic playability validation: reject corrupt/unplayable saves so .bak / quarantine protects the player
                if (data.shrimp.Count == 0 || data.buildings.Count == 0 || data.mapWidth <= 0 || data.mapHeight <= 0)
                {
                    status = SaveLoadStatus.FailedCorrupt;
                    message = "セーブデータに住民・建物が含まれていないかマップ寸法が不正なため破損として扱いました。";
                    return false;
                }

                bool hasFactory = false;
                bool hasWarehouse = false;
                var buildingIds = new HashSet<int>();
                int maxBuildingId = 0;
                for (int i = 0; i < data.buildings.Count; i++)
                {
                    var sb = data.buildings[i];
                    if (sb == null || sb.instanceId <= 0 || !buildingIds.Add(sb.instanceId) ||
                        string.IsNullOrEmpty(sb.defId) || !sim.Config.Buildings.ContainsKey(sb.defId))
                    {
                        status = SaveLoadStatus.FailedCorrupt;
                        message = "セーブデータ内の建物定義または建物IDが不正なため破損として扱いました。";
                        return false;
                    }
                    if (sb.instanceId > maxBuildingId) maxBuildingId = sb.instanceId;
                    if (sb.defId == "factory") hasFactory = true;
                    if (sb.defId == "warehouse") hasWarehouse = true;
                }

                if (!hasFactory || !hasWarehouse || data.nextBuildingId <= maxBuildingId)
                {
                    status = SaveLoadStatus.FailedCorrupt;
                    message = "セーブデータに生産工場・倉庫が欠落しているか次回建物IDが不整合なため破損として扱いました。";
                    return false;
                }

                var shrimpIds = new HashSet<int>();
                int maxShrimpId = 0;
                for (int i = 0; i < data.shrimp.Count; i++)
                {
                    var ss = data.shrimp[i];
                    if (ss == null || ss.id <= 0 || !shrimpIds.Add(ss.id) ||
                        string.IsNullOrEmpty(ss.speciesId) || !sim.Config.Species.ContainsKey(ss.speciesId))
                    {
                        status = SaveLoadStatus.FailedCorrupt;
                        message = "セーブデータ内の住民IDまたは種族IDが不正なため破損として扱いました。";
                        return false;
                    }
                    if (ss.id > maxShrimpId) maxShrimpId = ss.id;
                }

                if (data.nextShrimpId <= maxShrimpId)
                {
                    status = SaveLoadStatus.FailedCorrupt;
                    message = "セーブデータの次回住民IDが既存IDと重複するため破損として扱いました。";
                    return false;
                }

                sim.RestoreFromSaveData(data);
                savedAt = data.savedAtIso;
                status = SaveLoadStatus.Loaded;
                message = $"ロード成功 (v{data.schemaVersion}, {sim.DisplayDays}日目)";
                return true;
            }
            catch (Exception ex)
            {
                status = SaveLoadStatus.FailedCorrupt;
                message = $"セーブ読み込み失敗: {ex.Message}";
                return false;
            }
        }
    }
}
