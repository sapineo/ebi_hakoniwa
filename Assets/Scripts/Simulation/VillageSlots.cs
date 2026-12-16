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
            public bool backup;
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
            var entries = new Dictionary<string, DateTime>(StringComparer.Ordinal);
            string prefix = Path.GetFileName(target) + ".";
            string dir = Path.GetDirectoryName(target);
            if (!Directory.Exists(dir)) return new List<string>();
            foreach (string file in Directory.EnumerateFiles(dir, prefix + "*.archive*"))
            {
                string name = Path.GetFileName(file);
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string path = name.EndsWith(".bak", StringComparison.Ordinal) ? file.Substring(0, file.Length-4) : file;
                string suffix = Path.GetFileName(path).Substring(prefix.Length);
                if (suffix.Length != 40 || !suffix.EndsWith(".archive", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(suffix.Substring(0,32), "N", out _)) continue;
                var stamp = File.GetLastWriteTimeUtc(file);
                if (!entries.TryGetValue(path, out var previous) || stamp > previous) entries[path] = stamp;
            }
            var paths = new List<string>(entries.Keys);
            paths.Sort((a,b) => entries[b].CompareTo(entries[a]));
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

        static string Latest(int slot, string directory)
        {
            try
            {
                var paths = History(SaveManager.SlotPath(slot, directory));
                return paths.Count > 0 ? paths[0] : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        public static bool CanRestore(int slot, string directory = null) => Latest(slot, directory) != null;

        public static bool RestoreLatest(int slot, SimulationEngine candidate, string directory = null)
        {
            string source = Latest(slot, directory);
            if (source == null || candidate == null ||
                !SaveManager.TryLoadWithStatus(candidate, source, out _, out _)) return false;
            return SaveManager.SlotExists(slot, directory)
                ? Archive(slot, candidate, directory)
                : SaveManager.SaveAtomic(candidate, SaveManager.SlotPath(slot, directory));
        }

        public static bool Archive(int slot,SimulationEngine replacement=null,string directory=null)
        {
            string target=SaveManager.SlotPath(slot,directory);
            string backup=SaveManager.BackupPathFor(target);
            string archive=target+"."+Guid.NewGuid().ToString("N")+".archive";
            if (!SaveManager.SlotExists(slot,directory)) return false;
            try
            {
                if (File.Exists(target)) File.Move(target,archive);
                if (File.Exists(backup)) File.Move(backup,archive+".bak");
                // Moves preserve old save timestamps. Order generations by retirement instead.
                File.SetLastWriteTimeUtc(File.Exists(archive) ? archive : archive+".bak", DateTime.UtcNow);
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
