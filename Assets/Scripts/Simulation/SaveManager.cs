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
        public string carriedResourceId;
        public int carriedAmount;
        public float hunger;
        public float fatigue;
        public float stamina = 100f;
        public float dissatisfaction;
        public bool isImmobilized;
        public int currentLayer;
        public float happiness;
        public float workSkill;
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
        public int schemaVersion = 2;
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
    }

    public static class SaveManager
    {
        public const int CurrentSchemaVersion = 2;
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
            usedBackup = false;
            string target = string.IsNullOrEmpty(path) ? DefaultSavePath : path;
            string bak = BackupPathFor(target);

            if (TryLoadFile(sim, target, out message))
                return true;

            if (File.Exists(bak) && TryLoadFile(sim, bak, out var bakMsg))
            {
                usedBackup = true;
                message = $"メインセーブが破損していたためバックアップから復元しました ({bakMsg})";
                return true;
            }

            return false;
        }

        private static bool TryLoadFile(SimulationEngine sim, string filePath, out string message)
        {
            message = string.Empty;
            if (!File.Exists(filePath))
            {
                message = "セーブファイルが存在しません。";
                return false;
            }

            try
            {
                string json = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    message = "空のセーブファイルです。";
                    return false;
                }

                var data = JsonUtility.FromJson<SaveDataV1>(json);
                if (data == null || data.schemaVersion <= 0 || data.buildings == null || data.shrimp == null)
                {
                    message = "セーブデータの構造が不正です。";
                    return false;
                }

                if (data.schemaVersion > CurrentSchemaVersion)
                {
                    message = $"未対応のセーブバージョンです (v{data.schemaVersion})";
                    return false;
                }

                LastLoadedSavedAtIso = data.savedAtIso;
                sim.RestoreFromSaveData(data);
                message = $"ロード成功 (v{data.schemaVersion}, Day {data.day})";
                return true;
            }
            catch (Exception ex)
            {
                message = $"セーブ読み込み失敗: {ex.Message}";
                return false;
            }
        }
    }
}
