using System.Collections.Generic;
using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    // The dock is a portrait strip of actual residents. It never moves simulation agents.
    internal sealed class DockVillage
    {
        private readonly SimulationEngine _sim;
        private readonly SpriteCatalog _catalog;
        private readonly RectTransform _area;
        private readonly Image _sky;
        private readonly List<Image> _scenery = new List<Image>();
        private readonly List<Image> _residents = new List<Image>();
        private readonly List<Image> _emotes = new List<Image>();
        private readonly List<Image> _cargo = new List<Image>();
        private readonly List<Text> _names = new List<Text>();
        private readonly List<(string name, bool favorite, bool english)> _nameKeys = new();
        private readonly List<ShrimpAgent> _visible = new List<ShrimpAgent>();
        private readonly System.Action<int> _select;
        private int _start;
        private int _focus = -1;
        private float _nextFrame;
        private static Sprite _shore;

        internal DockVillage(Transform root, SimulationEngine sim, SpriteCatalog catalog, System.Action<int> select)
        {
            _sim = sim;
            _catalog = catalog;
            _select = select;
            _sky = Picture(root, "Shore");
            _sky.raycastTarget = true;
            _area = _sky.rectTransform;
            _area.anchorMin = Vector2.zero;
            _area.anchorMax = Vector2.one;
            _area.offsetMin = new Vector2(0,36);
            _area.offsetMax = new Vector2(0,-28);
            if (_shore == null) _shore = Shore();
            _sky.sprite = _shore;
            _sky.type = Image.Type.Tiled;
            _sky.pixelsPerUnitMultiplier = .5f;
            _area.gameObject.AddComponent<RectMask2D>();
        }

        private static Sprite Shore()
        {
            var t = new Texture2D(192,128,TextureFormat.RGBA32,false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            for (int x=0; x<t.width; x++)
            for (int y=0; y<t.height; y++)
            {
                int hill = 33 + (int)(3*Mathf.Sin(x*Mathf.PI/24f) + 5*Mathf.Cos(x*Mathf.PI/48f));
                int rgb = y < 4 ? 0x29648a : y < 13 ? 0x368ca9 : y < 20 ? 0x4eb4c2 :
                    y == 20 ? 0xc6f3db : y < 24 ? 0xae7246 : y < 26 ? 0xe9ac62 :
                    y < 28 ? 0xd2e57b : y < hill ? 0x70b794 : y < hill+6 ? 0x9dd2b1 :
                    y < 55 ? 0xffeac1 : y < 75 ? 0xa7e3e4 : 0x87c9dc;
                if (y < 20 && (y+1)%4 == 0 && (x+7*y)%48 < 6) rgb = 0x99e4db;
                if (y > 44 && y < 70 && ((x-42)*(x-42)+8*(y-55)*(y-55)<310 ||
                    (x-59)*(x-59)+8*(y-53)*(y-53)<128)) rgb = 0xfff7dc;
                t.SetPixel(x,y,new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255));
            }
            t.Apply(false,true);
            return Sprite.Create(t,new Rect(0,0,t.width,t.height),Vector2.zero,100,0,SpriteMeshType.FullRect);
        }

        private static Image Picture(Transform parent, string name)
        {
            var img = new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent,false);
            img.raycastTarget = false;
            return img;
        }

        private static void Place(Image img, float x, float y, float size, Sprite sprite)
        {
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0,0);
            rt.pivot = new Vector2(.5f,0);
            rt.sizeDelta = new Vector2(size,size);
            rt.anchoredPosition = new Vector2(Mathf.Round(x),Mathf.Round(y));
            img.sprite = sprite;
            img.preserveAspect = true;
        }

        internal void Focus(int id)
        {
            _focus = id;
            _nextFrame = 0;
        }

        internal bool Refresh()
        {
            float scroll = Input.mouseScrollDelta.y;
            if (scroll == 0 && Time.unscaledTime < _nextFrame) return false;
            _nextFrame = Time.unscaledTime + .10f;
            float w = _area.rect.width, h = _area.rect.height;
            if (w < 100 || h < 40) return false;
            int count = Mathf.Max(3,Mathf.RoundToInt(w/110f));
            while (_scenery.Count < count)
            {
                var img = Picture(_area,"Bank");
                img.transform.SetAsFirstSibling();
                _scenery.Add(img);
            }
            _sky.color = _sim.CurrentSeason == SeasonKind.Autumn ? new Color(1,.83f,.68f) :
                _sim.CurrentSeason == SeasonKind.Winter ? new Color(.81f,.91f,1) : Color.white;
            float daylight = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.36f,Mathf.Min(_sim.TimeOfDay,1f-_sim.TimeOfDay)));
            var light = Color.Lerp(new Color(.39f,.50f,.80f), Color.white, daylight);
            if (_sim.CurrentWeather == WeatherKind.LightRain) light *= new Color(.79f,.88f,.97f);
            _sky.color *= light;
            for (int i=0;i<_scenery.Count;i++)
            {
                var img = _scenery[i];
                img.gameObject.SetActive(i<count);
                if (i>=count) continue;
                img.color = Color.Lerp(light,Color.white,.16f);
                string asset = "nat_tree";
                int index = i/2;
                if (i%2 == 1 && index < _sim.Buildings.Count)
                {
                    var b = _sim.Buildings[index];
                    if (b.State == BuildingState.Active && _sim.Config.Buildings.TryGetValue(b.DefId,out var def))
                        asset = def.assetId;
                    else asset = "stage_plot_frame";
                }
                Place(img,(i+.5f)*w/count,40,Mathf.Min(h-36,asset=="nat_tree" ? 76 : 112),_catalog.GetStaticSprite(asset));
            }
            _visible.Clear();
            int indexOfFocus = -1;
            foreach (var sh in _sim.Shrimp)
            {
                if (sh.ActivityState == ShrimpActivityState.OnExpedition) continue;
                if (sh.Id == _focus) indexOfFocus = _visible.Count;
                _visible.Add(sh);
            }
            int slots = Mathf.Min(_visible.Count, Mathf.Max(1,(int)(w/94)));
            bool scrolled = scroll != 0 && slots < _visible.Count;
            if (scrolled)
            {
                _start = (_start + (scroll < 0 ? 1 : -1) + _visible.Count) % _visible.Count;
                _focus = -1;
            }
            if (indexOfFocus >= 0 && _focus >= 0 && slots < _visible.Count)
                _start = (indexOfFocus + _visible.Count - slots/2) % _visible.Count;
            if (slots == _visible.Count) _start = 0;
            while (_residents.Count < slots)
            {
                var img = Picture(_area,"Resident");
                img.raycastTarget = true;
                var button = img.gameObject.AddComponent<Button>();
                button.targetGraphic = img;
                int slot = _residents.Count;
                button.onClick.AddListener(() =>
                {
                    if (_visible.Count > 0) _select(_visible[(_start + slot) % _visible.Count].Id);
                });
                _cargo.Add(Picture(img.transform,"Cargo"));
                _emotes.Add(Picture(img.transform,"Mood"));
                var badge = Picture(img.transform,"Nameplate");
                badge.sprite = VillageSkin.Frame(VillageSkin.Finish.Inset);
                badge.type = Image.Type.Sliced;
                badge.rectTransform.sizeDelta = new Vector2(88,22);
                badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(.5f,0);
                var name = new GameObject("Name",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
                name.transform.SetParent(badge.transform,false);
                name.rectTransform.sizeDelta = new Vector2(80,20);
                name.font = VillageSkin.Display;
                name.alignment = TextAnchor.MiddleCenter;
                name.fontSize = 12;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 9;
                name.resizeTextMaxSize = 12;
                name.raycastTarget = false;
                _names.Add(name);
                _nameKeys.Add(default);
                _residents.Add(img);
            }
            for (int i=0;i<_residents.Count;i++)
            {
                var img = _residents[i];
                img.gameObject.SetActive(i<slots);
                if (i>=slots) continue;
                var s = _visible[(_start+i)%_visible.Count];
                float time = Time.unscaledTime + s.Id;
                float bob = s.Motion == ShrimpMotion.Sleep ? 0 : Mathf.Sin(time*3)*3;
                float span = Mathf.Min(w,slots*184);
                float center = Mathf.Round((w-span)*.5f + (i+.5f)*span/slots);
                float x = center;
                if (s.Motion == ShrimpMotion.Walk || s.Motion == ShrimpMotion.Carry)
                    x += Mathf.Sin(time*1.5f)*Mathf.Clamp((span/slots-86)*.5f,0,10);
                var sprite = _catalog.GetShrimpFrame(s.SpeciesId,s.Facing,s.Motion,time);
                Place(img,x,19+bob,Mathf.Min(h-20,s.Id == _focus ? 106 : 86),sprite);
                var mood = _emotes[i];
                string symbol = IsoMapRenderer.Emote(s, out _, out _, out _);
                mood.enabled = symbol != null;
                if (mood.enabled)
                {
                    float size = Mathf.Min(23,h*.21f);
                    float y = Mathf.Min(h-21-bob-size,img.rectTransform.sizeDelta.y*.72f);
                    Place(mood,img.rectTransform.sizeDelta.x*.75f,y,size,_catalog.GetStaticSprite(symbol));
                }
                img.color = Color.Lerp(light,Color.white,.35f);
                var cargo = _cargo[i];
                cargo.color = img.color;
                cargo.enabled = s.IsCarrying && s.ActivityState != ShrimpActivityState.Eating;
                if (cargo.enabled)
                {
                    var offset = IsoMapRenderer.MouthOffset(s.Facing);
                    var rect = cargo.rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(.5f,0);
                    rect.anchoredPosition = new Vector2(offset.x * img.rectTransform.sizeDelta.x, (offset.y + sprite.pivot.y / sprite.rect.height) * img.rectTransform.sizeDelta.y);
                    rect.sizeDelta = new Vector2(32,32);
                    cargo.sprite = _catalog.GetItem(s.CarriedResourceId);
                }
                var name = _names[i];
                var key = (s.Name, s.IsFavorite, VillageStrings.English);
                if (_nameKeys[i] != key)
                {
                    _nameKeys[i] = key;
                    string resident = HakoniwaUIManager.ResidentName(s);
                    name.text = s.IsFavorite ? "★"+resident : resident;
                }
                name.color = s.Id == _focus ? new Color(1,.83f,.43f) : Color.white;
                // Counter both axes after Place rounds the sprite position to whole pixels.
                ((RectTransform)name.transform.parent).anchoredPosition =
                    new Vector2(center,14) - img.rectTransform.anchoredPosition;
            }
            return scrolled;
        }
    }
}
