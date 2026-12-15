using System;
using System.Collections.Generic;
using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    [Serializable]
    public class RuntimeManifestEntry
    {
        public string logical_asset_id;
        public string resource_path;
        public string category;
        public string direction;
        public string motion;
        public int frame_count;
        public int frame_width;
        public int frame_height;
        public float pivot_x;
        public float pivot_y;
        public bool is_pixellab_generated;
        public string adoption_status;
        public string generator_tool;
    }

    [Serializable]
    public class RuntimeManifest
    {
        public int schema_version;
        public string updated_at;
        public bool has_only_placeholders;
        public List<RuntimeManifestEntry> entries = new List<RuntimeManifestEntry>();
    }

    /// <summary>
    /// Decouples logical asset IDs from sprite files via asset_manifest.json and slices animation sheets at runtime.
    /// </summary>
    public class SpriteCatalog
    {
        public RuntimeManifest Manifest { get; private set; }
        public bool IsPlaceholderMode => Manifest == null || Manifest.has_only_placeholders;
        public bool HasPixelLabAssets { get; private set; }
        public bool HasAnyPlaceholders { get; private set; }

        private readonly Dictionary<string, Sprite[]> _framesByLogicalId = new Dictionary<string, Sprite[]>();
        private readonly Dictionary<string, RuntimeManifestEntry> _entryByLogicalId = new Dictionary<string, RuntimeManifestEntry>();
        private readonly Dictionary<string, Sprite> _prototypeSprites = new Dictionary<string, Sprite>();
        private Sprite _whitePixelSprite;
        private readonly Dictionary<(string, IsoDirection, ShrimpMotion), Sprite[]> _poses = new();
        private readonly Dictionary<string,Sprite> _items = new();

        public Sprite GetItem(string resource)
        {
            if (!_items.TryGetValue(resource,out var sprite))
                _items[resource] = sprite = GetStaticSprite("res_" + resource);
            return sprite;
        }

        public void Load()
        {
            _poses.Clear();
            _items.Clear();
            _framesByLogicalId.Clear();
            _entryByLogicalId.Clear();
            HasPixelLabAssets = false;
            HasAnyPlaceholders = false;

            var manifestAsset = Resources.Load<TextAsset>("Data/asset_manifest");
            if (manifestAsset == null)
            {
                Debug.LogWarning("[SpriteCatalog] Data/asset_manifest.json not found.");
                Manifest = new RuntimeManifest { has_only_placeholders = true };
                HasAnyPlaceholders = true;
                return;
            }

            Manifest = JsonUtility.FromJson<RuntimeManifest>(manifestAsset.text);
            if (Manifest?.entries == null) return;

            foreach (var e in Manifest.entries)
            {
                if (string.IsNullOrEmpty(e.logical_asset_id)) continue;
                _entryByLogicalId[e.logical_asset_id] = e;
                if (e.is_pixellab_generated) HasPixelLabAssets = true;
                else HasAnyPlaceholders = true;
            }
        }

        public RuntimeManifestEntry GetEntry(string logicalId) =>
            _entryByLogicalId.TryGetValue(logicalId, out var e) ? e : null;

        public bool IsPixelLabGenerated(string logicalId) =>
            !string.IsNullOrEmpty(logicalId) &&
            _entryByLogicalId.TryGetValue(logicalId, out var e) &&
            e.is_pixellab_generated;

        public Sprite GetStaticSprite(string logicalId)
        {
            var frames = GetAnimationFrames(logicalId);
            return frames != null && frames.Length > 0 ? frames[0] : GetFallbackWhiteSprite();
        }

        public Sprite[] GetAnimationFrames(string logicalId)
        {
            if (string.IsNullOrEmpty(logicalId)) return null;
            if (_framesByLogicalId.TryGetValue(logicalId, out var cached))
                return cached;

            if (!_entryByLogicalId.TryGetValue(logicalId, out var entry))
                return null;

            Texture2D tex = Resources.Load<Texture2D>(entry.resource_path);
            if (tex == null)
                return null;

            tex.filterMode = FilterMode.Point;
            int count = Mathf.Max(1, entry.frame_count);
            int fw = entry.frame_width > 0 ? entry.frame_width : tex.width / count;
            int fh = entry.frame_height > 0 ? entry.frame_height : tex.height;
            Vector2 pivot = new Vector2(entry.pivot_x, entry.pivot_y);

            var sprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                int x = i * fw;
                if (x + fw > tex.width) x = 0;
                sprites[i] = Sprite.Create(
                    tex,
                    new Rect(x, 0, fw, fh),
                    pivot,
                    64f,
                    0,
                    SpriteMeshType.FullRect);
            }

            _framesByLogicalId[logicalId] = sprites;
            return sprites;
        }

        public Sprite GetShrimpFrame(string speciesId, IsoDirection dir, ShrimpMotion motion, float animTime, float fps = 6f)
        {
            // Map 8-direction enum to 4-direction fallback if 8-dir sheets are not yet generated
            IsoDirection d4 = dir;
            if (dir == IsoDirection.S) d4 = IsoDirection.SW;
            else if (dir == IsoDirection.E) d4 = IsoDirection.SE;
            else if (dir == IsoDirection.N) d4 = IsoDirection.NE;
            else if (dir == IsoDirection.W) d4 = IsoDirection.NW;

            var key = (speciesId, d4, motion);
            if (!_poses.TryGetValue(key,out var frames))
            {
                string dirStr = IsoMath.DirectionToString(d4);
                string motStr = MotionToString(motion);
                string lid = $"shrimp_{speciesId}_{dirStr}_{motStr}";
                if ((motion == ShrimpMotion.Eat || motion == ShrimpMotion.Sleep) && !IsPixelLabGenerated(lid))
                {
                    string idleLid = $"shrimp_{speciesId}_{dirStr}_idle";
                    if (IsPixelLabGenerated(idleLid))
                        lid = idleLid;
                }
                frames = GetAnimationFrames(lid) ?? GetAnimationFrames($"shrimp_ebifly_{dirStr}_{motStr}");
                _poses[key] = frames;
            }
            if (frames == null || frames.Length == 0)
                return GetFallbackWhiteSprite();

            int idx = Mathf.FloorToInt(animTime * fps) % frames.Length;
            if (idx < 0) idx += frames.Length;
            return frames[idx];
        }

        public Sprite GetPrototypeSprite(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (_prototypeSprites.TryGetValue(resourcePath, out var sp)) return sp;
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;
            sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            _prototypeSprites[resourcePath] = sp;
            return sp;
        }

        public static string MotionToString(ShrimpMotion m)
        {
            switch (m)
            {
                case ShrimpMotion.Idle: return "idle";
                case ShrimpMotion.Walk: return "walk";
                case ShrimpMotion.Gather: return "gather";
                case ShrimpMotion.Carry: return "carry";
                case ShrimpMotion.Build: return "build";
                case ShrimpMotion.Eat: return "eat";
                case ShrimpMotion.Sleep: return "sleep";
                default: return "idle";
            }
        }

        public Sprite GetFallbackWhiteSprite()
        {
            if (_whitePixelSprite != null) return _whitePixelSprite;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var cols = new Color32[16];
            for (int i = 0; i < 16; i++) cols[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(cols);
            tex.Apply();
            _whitePixelSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            return _whitePixelSprite;
        }
    }
}
