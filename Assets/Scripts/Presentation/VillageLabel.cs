using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public static class VillageStrings
    {
        [Serializable] public class Entry { public string key, text; }
        [Serializable] public class Table { public Entry[] entries; }
        private static readonly Dictionary<string,string> Japanese = new();
        private static readonly Dictionary<string,string> Translated = new();
        private static readonly Dictionary<string,string> OriginalKeys = new();
        public static event Action Changed;
        public static bool English { get; private set; }

        public static void SetLanguage(bool english)
        {
            if (Japanese.Count == 0)
            {
                foreach (var row in Load("ja"))
                {
                    Japanese.Add(row.key,row.text);
                    if (!row.key.Contains(".") && !OriginalKeys.ContainsKey(row.text))
                        OriginalKeys[row.text] = row.key;
                }
                foreach (var row in Load("en")) Translated.Add(row.key,row.text);
            }
            English = english;
            Changed?.Invoke();
        }

        public static Entry[] Load(string locale) =>
            JsonUtility.FromJson<Table>(Resources.Load<TextAsset>("Data/i18n_"+locale).text).entries;

        internal static string Original(string key) => Japanese[key];
        public static string Get(string key)
        {
            if (English && Translated.TryGetValue(key,out string translated)) return translated;
            return Japanese.TryGetValue(key,out string text) ? text : key;
        }

        internal static string Key(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            if (value[0]=='@') return value.Substring(1);
            return OriginalKeys.TryGetValue(value,out var key) ? key : null;
        }
    }

    public sealed class VillageLabel : MonoBehaviour
    {
        private string _key;
        private Text _target;
        public static void Bind(Text target,string value)
        {
            string key = VillageStrings.Key(value);
            if (key == null) { target.text=value; return; }
            var binding = target.gameObject.AddComponent<VillageLabel>();
            binding._target=target;
            binding._key=key;
            binding.Refresh();
        }

        public void Refresh() => _target.text=VillageStrings.Get(_key);
    }
}
