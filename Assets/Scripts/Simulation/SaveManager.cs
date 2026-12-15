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
        public float productionProgress;
        public bool isEnabled;
        public int inputBufferCount;
        public int outputBufferCount;
        public List<SavedResourceStack> deliveredMaterials = new List<SavedResourceStack>();
        public List<SavedResourceStack> localStorage = new List<SavedResourceStack>();
    }

    [Serializable]
    public class SavedWaterwayTile
    {
        public int x;
        public int y;
        public int layer;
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
        public List<string> memories = new List<string>();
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
        public string savedAtIso;
        public string stageId = "stage1_koromo_canal";
        public bool isStageCleared;
        public float clearedAtSimSeconds;
        public float clearHoldProgressSec;
        public int mapWidth;
        public int mapHeight;
        public int mapSeed;
        public float totalSimSeconds;
        public int day;
        public float timeOfDay;
        public float simSpeed;
        public bool hasSimSpeed;
        public int nextBuildingId;
        public int nextShrimpId;
        public int nextOrderId;
        public int totalProducedCount;
        public AutomationPolicy automationPolicy = new AutomationPolicy();

        public List<SavedTileOverride> tileOverrides = new List<SavedTileOverride>();
        public List<SavedWaterwayTile> waterways = new List<SavedWaterwayTile>();
        public List<string> unlockedUpgrades = new List<string>();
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

        public static string DefaultSavePath =>
            Path.Combine(Application.persistentDataPath, "ebi_hakoniwa_save_v1.json");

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
                if (TryLoadFile(sim, target, out primaryErrStatus, out message))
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
            if (hasBak && TryLoadFile(sim, bak, out bakErrStatus, out bakMsg))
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

        private static bool TryLoadFile(SimulationEngine sim, string filePath, out SaveLoadStatus status, out string message)
        {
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

                // Semantic playability validation: reject unplayable empty saves so .bak / quarantine protects the player
                bool hasFactory = false;
                for (int i = 0; i < data.buildings.Count; i++)
                {
                    if (data.buildings[i] != null && data.buildings[i].defId == "factory")
                    {
                        hasFactory = true;
                        break;
                    }
                }
                if (data.shrimp.Count == 0 || data.buildings.Count == 0 || !hasFactory || data.mapWidth < 0 || data.mapHeight < 0)
                {
                    status = SaveLoadStatus.FailedCorrupt;
                    message = "セーブデータに住民または生産工場が含まれていないため破損として扱いました。";
                    return false;
                }

                LastLoadedSavedAtIso = data.savedAtIso;
                sim.RestoreFromSaveData(data);
                status = SaveLoadStatus.Loaded;
                message = $"ロード成功 (v{data.schemaVersion}, Day {data.day})";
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
