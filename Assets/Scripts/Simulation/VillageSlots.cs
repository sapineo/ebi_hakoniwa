using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public static class VillageSlots
    {
        [Serializable]
        public sealed class Header
        {
            public int population, day, schemaVersion;
            public string savedAtIso;
            public double villageSeconds, totalSimSeconds;
            public int ElapsedDays => SimulationEngine.ElapsedDays(villageSeconds > 0 ? villageSeconds : totalSimSeconds);
            public int DisplayDays => ElapsedDays + 1;
            public bool backup;
            [NonSerialized] public int generation;
            [NonSerialized] internal string source;
        }

        public static Header Inspect(int slot,string directory=null)
        {
            string target=SaveManager.SlotPath(slot,directory);
            foreach(string file in new[]{target,SaveManager.BackupPathFor(target)})
            {
                if (!File.Exists(file)) continue;
                try
                {
                    string json=File.ReadAllText(file);
                    var header=JsonUtility.FromJson<Header>(json);
                    if (header==null || header.day<1 || header.schemaVersion<1) continue;
                    if (header.population<=0)
                        header.population=JsonUtility.FromJson<SaveDataV1>(json)?.shrimp?.Count??0;
                    if (header.population<1) continue;
                    header.backup=file!=target;
                    return header;
                }
                catch(Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) {}
            }
            return null;
        }

        const int HistoryLimit = 3;

        static List<string> History(string target)
        {
            var entries = new Dictionary<string, long>(StringComparer.Ordinal);
            string prefix = Path.GetFileName(target) + ".";
            string dir = Path.GetDirectoryName(target);
            if (!Directory.Exists(dir)) return new List<string>();
            foreach (string file in Directory.EnumerateFiles(dir, prefix + "*.archive*"))
            {
                string name = Path.GetFileName(file);
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string path = name.EndsWith(".bak", StringComparison.Ordinal) ? file.Substring(0, file.Length-4) : file;
                string suffix = Path.GetFileName(path).Substring(prefix.Length);
                if (!suffix.EndsWith(".archive", StringComparison.Ordinal) || entries.ContainsKey(path)) continue;
                long stamp;
                if (suffix.Length == 60 && suffix[19] == '-' &&
                    long.TryParse(suffix.Substring(0,19), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out stamp) && stamp > 0 && stamp <= DateTime.MaxValue.Ticks)
                    suffix = suffix.Substring(20);
                else if (suffix.Length == 40)
                    stamp = File.GetLastWriteTimeUtc(File.Exists(path) ? path : file).Ticks;
                else continue;
                if (Guid.TryParseExact(suffix.Substring(0,32), "N", out _)) entries[path] = stamp;
            }
            var paths = new List<string>(entries.Keys);
            paths.Sort((a,b) => entries[b] != entries[a] ? entries[b].CompareTo(entries[a]) : string.CompareOrdinal(b,a));
            return paths;
        }

        static void Trim(string target)
        {
            try
            {
                var paths = History(target);
                for (int i = HistoryLimit; i < paths.Count; i++)
                {
                    File.Delete(paths[i] + ".bak");
                    File.Delete(paths[i]);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning(e.Message);
            }
        }

        public static Header InspectArchive(int slot, string directory = null) =>
            FindRestorable(slot, null, directory);

        static Header FindRestorable(int slot, SimulationEngine candidate, string directory)
        {
            try
            {
                var paths = History(SaveManager.SlotPath(slot, directory));
                for (int i=0; i<paths.Count; i++)
                {
                    candidate ??= new SimulationEngine(GameConfigDatabase.LoadFromResources(),1001,true);
                    if (SaveManager.TryLoadRecord(candidate, paths[i], out var status, out _, out string savedAt))
                        return new Header
                        {
                            population = candidate.Shrimp.Count,
                            day = candidate.Day,
                            villageSeconds = candidate.VillageSeconds,
                            savedAtIso = savedAt,
                            backup = status == SaveLoadStatus.LoadedFromBackup,
                            generation = i+1,
                            source = paths[i]
                        };
                    // Keep the normal loader's protection against downgrading a newer save.
                    if (status == SaveLoadStatus.FailedUnsupportedVersion) return null;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Debug.LogWarning(e.Message); }
            return null;
        }

        public static bool CanRestore(int slot, string directory = null) => InspectArchive(slot,directory) != null;

        public static bool RestoreLatest(int slot, SimulationEngine candidate, string directory = null, Header expected = null)
        {
            if (candidate == null) return false;
            var found = FindRestorable(slot,candidate,directory);
            if (found == null) return false;
            if (expected != null && (expected.source != found.source || expected.backup != found.backup ||
                expected.savedAtIso != found.savedAtIso || expected.population != found.population ||
                expected.villageSeconds != found.villageSeconds)) return false;
            return SaveManager.SlotExists(slot, directory)
                ? Archive(slot, candidate, directory)
                : SaveManager.SaveAtomic(candidate, SaveManager.SlotPath(slot, directory));
        }

        public static bool Archive(int slot,SimulationEngine replacement=null,string directory=null)
        {
            string target=SaveManager.SlotPath(slot,directory);
            string backup=SaveManager.BackupPathFor(target);
            string stamp=DateTime.UtcNow.Ticks.ToString("D19", System.Globalization.CultureInfo.InvariantCulture);
            string archive=target+"."+stamp+"-"+Guid.NewGuid().ToString("N")+".archive";
            if (!SaveManager.SlotExists(slot,directory)) return false;
            try
            {
                if (File.Exists(target)) File.Move(target,archive);
                if (File.Exists(backup)) File.Move(backup,archive+".bak");
                if (replacement==null || SaveManager.SaveAtomic(replacement,target))
                {
                    Trim(target);
                    return true;
                }
            }
            catch(Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning(e.Message);
            }
            try
            {
                if (File.Exists(archive) && !File.Exists(target)) File.Move(archive,target);
                if (File.Exists(archive+".bak") && !File.Exists(backup)) File.Move(archive+".bak",backup);
            }
            catch(IOException e) { Debug.LogError(e.Message); }
            catch(UnauthorizedAccessException e) { Debug.LogError(e.Message); }
            return false;
        }
    }
}
