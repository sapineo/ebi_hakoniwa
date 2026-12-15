using System;
using UnityEngine;
using UnityEngine.UI;
using EbiHakoniwa.Simulation;
using static EbiHakoniwa.Presentation.HakoniwaUIManager;
using static EbiHakoniwa.Presentation.VillageStrings;

namespace EbiHakoniwa.Presentation
{
    internal sealed class VillageSettings
    {
        readonly GameObject _shade;
        readonly GameBootstrap _game;
        readonly VillageAudio _sound;
        readonly CameraController _camera;
        readonly bool _preview;
        readonly Text _title, _mute, _language, _display, _frames, _prompt, _back;
        readonly Text[] _levels = new Text[3];
        readonly Button[] _slots = new Button[SaveManager.SlotCount];
        readonly Button _confirm;
        bool _first, _create, _fullscreen;
        int _slot;
        internal RectTransform Panel { get; }
        internal bool IsOpen => _shade.activeSelf;
        internal static int FrameLimit => PlayerPrefs.GetInt("Village.FPS",60) switch { 30=>30, 120=>120, _=>60 };

        internal VillageSettings(RectTransform root,GameBootstrap game,VillageAudio sound,CameraController camera,Action language,bool preview)
        {
            _game=game;
            _sound=sound;
            _camera=camera;
            _preview=preview;
            _shade=CreatePanel(root,"LoadingOverlay",new Color(0,0,0,.56f));
            var rt=(RectTransform)_shade.transform;
            rt.anchorMin=Vector2.zero;
            rt.anchorMax=Vector2.one;
            rt.offsetMin=rt.offsetMax=Vector2.zero;
            _shade.GetComponent<Image>().raycastTarget=true;
            Panel=(RectTransform)CreatePanel(rt,"VillageSettings",new Color(.09f,.19f,.25f,.99f)).transform;
            Panel.sizeDelta=new Vector2(574,512);
            var teal=new Color(.22f,.52f,.60f);
            var gold=new Color(1,.80f,.44f);
            Text Label(string key,float y)
            {
                var t=CreateText(Panel,key,"@"+key,18,Color.white,248);
                t.rectTransform.anchoredPosition=new Vector2(-125,y);
                return t;
            }
            Button ButtonAt(string label,float x,float y,float width,Action click,bool accent=false)
            {
                var b=CreateButton(Panel,label,accent?gold:teal,width,click,38);
                ((RectTransform)b.transform).anchoredPosition=new Vector2(x,y);
                return b;
            }
            _title=CreateText(Panel,"Title","",24,gold,514);
            _title.alignment=TextAnchor.MiddleCenter;
            _title.rectTransform.anchoredPosition=new Vector2(0,221);
            for(int i=0;i<3;i++)
            {
                int row=i;
                float y=173-43*i;
                Label(new[]{"sound","music","effects"}[i],y);
                ButtonAt("-",55,y,60,()=>Adjust(row,-10));
                ButtonAt("+",221,y,60,()=>Adjust(row,10));
                var t=CreateText(Panel,"Level","",19,Color.white,96);
                t.alignment=TextAnchor.MiddleCenter;
                t.rectTransform.anchoredPosition=new Vector2(138,y);
                _levels[i]=t;
            }
            Label("silence",44);
            _mute=ButtonAt("",138,44,226,()=>Adjust(3,0)).GetComponentInChildren<Text>();
            Label("language",1);
            _language=ButtonAt("",138,1,226,()=>{language();Refresh();}).GetComponentInChildren<Text>();
            _display=ButtonAt("",-128,-44,242,ToggleDisplay).GetComponentInChildren<Text>();
            _frames=ButtonAt("",128,-44,244,ChangeLimit).GetComponentInChildren<Text>();
            _display.transform.parent.gameObject.SetActive(!Application.isMobilePlatform && !Application.isEditor);
            _prompt=CreateText(Panel,"Slots","",18,gold,534);
            _prompt.rectTransform.anchoredPosition=new Vector2(0,-91);
            _prompt.alignment=TextAnchor.MiddleCenter;
            for(int i=0;i<_slots.Length;i++)
            {
                int slot=i+1;
                _slots[i]=ButtonAt("",(i-1)*172,-134,166,()=>Select(slot));
            }
            _confirm=ButtonAt("",-125,-209,240,Confirm,true);
            _back=ButtonAt("",125,-209,240,Close,true).GetComponentInChildren<Text>();
            _shade.SetActive(false);
        }

        internal void Open(bool first)
        {
            _first=first;
            _slot=0;
            _fullscreen=Screen.fullScreen;
            _camera.enabled=false;
            _shade.transform.SetAsLastSibling();
            _shade.SetActive(true);
            Refresh();
        }

        internal void Close()
        {
            if (_slot!=0) { _slot=0; Refresh(); return; }
            _shade.SetActive(false);
            _camera.enabled=true;
            if (!_preview) PlayerPrefs.Save();
        }

        void Select(int slot)
        {
            _slot=slot;
            _create=!SaveManager.SlotExists(slot);
            Refresh();
        }

        void Confirm()
        {
            if (_preview || _slot==0) return;
            if (_game.SwitchSlot(_slot,_create)) return;
            _slot=0;
            Refresh();
            _prompt.text=Get("failure");
        }

        void Adjust(int row,int step)
        {
            _sound.Adjust(row,step);
            Refresh();
        }

        void ToggleDisplay()
        {
            if (_preview) return;
            _fullscreen=!_fullscreen;
            Screen.SetResolution(_fullscreen?Display.main.systemWidth:Mathf.Min(1280,Display.main.systemWidth),
                _fullscreen?Display.main.systemHeight:Mathf.Min(720,Display.main.systemHeight),
                _fullscreen?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed);
            Refresh();
        }

        void ChangeLimit()
        {
            if (_preview) return;
            int fps=FrameLimit==30?60:FrameLimit==60?120:30;
            PlayerPrefs.SetInt("Village.FPS",fps);
            Application.targetFrameRate=fps;
            Refresh();
        }

        void Refresh()
        {
            _title.text=Get(_first?"home":"prefs");
            _levels[0].text=_sound.Master+"%";
            _levels[1].text=_sound.Music+"%";
            _levels[2].text=_sound.Effects+"%";
            _mute.text=Get(_sound.MuteDock?"enabled":"disabled");
            _language.text=Get("langToggle");
            _display.text=Get("window")+"  "+Get(_fullscreen?"full":"windowed");
            _frames.text=Get("frames")+"  "+(_preview?60:FrameLimit);
            for(int i=0;i<_slots.Length;i++)
            {
                int slot=i+1;
                bool current=slot==SaveManager.ActiveSlot;
                bool exists=!_preview && SaveManager.SlotExists(slot);
                _slots[i].interactable=!current && !_preview;
                _slots[i].GetComponentInChildren<Text>().text=slot+"  "+Get(current?"current":exists?"continue":"newGame");
            }
            _prompt.text=_slot==0?Get("slots"):_slot+"  "+Get(_create?"selectPrompt":"openPrompt");
            _confirm.gameObject.SetActive(_slot!=0);
            if (_slot!=0) _confirm.GetComponentInChildren<Text>().text=Get(_create?"newGame":"continue");
            _back.text=Get(_first && _slot==0?"start":"back");
            ((RectTransform)_back.transform.parent).anchoredPosition=new Vector2(_slot==0?0:125,-209);
        }
    }
}
