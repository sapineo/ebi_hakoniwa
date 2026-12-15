using System;
using System.IO;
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
                if (replacement==null || SaveManager.SaveAtomic(replacement,target)) return true;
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
