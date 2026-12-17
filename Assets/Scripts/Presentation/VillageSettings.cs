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
        readonly Text _title, _delivery, _mute, _language, _display, _frames, _prompt, _back;
        readonly Text[] _levels = new Text[3];
        readonly Button[] _slots = new Button[SaveManager.SlotCount];
        readonly Button _confirm;
        readonly Text _restoreSummary;
        readonly VillageSlots.Header[] _archives=new VillageSlots.Header[SaveManager.SlotCount];
        readonly Button[] _restore=new Button[SaveManager.SlotCount];
        bool _restoring;
        readonly Button[] _reset=new Button[SaveManager.SlotCount];
        readonly VillageSlots.Header[] _headers=new VillageSlots.Header[SaveManager.SlotCount];
        int _warning;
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
            Panel.sizeDelta=new Vector2(574,540);
            var teal=new Color(.22f,.52f,.60f);
            var gold=new Color(1,.80f,.44f);
            Text Label(string key,float y)
            {
                var t=CreateText(Panel,key,"@"+key,18,Color.white,248);
                t.rectTransform.anchoredPosition=new Vector2(-125,y);
                return t;
            }
            Button ButtonAt(string label,float x,float y,float width,Action click,bool accent=false,float height=38)
            {
                var b=CreateButton(Panel,label,accent?gold:teal,width,click,height);
                ((RectTransform)b.transform).anchoredPosition=new Vector2(x,y);
                return b;
            }
            _title=CreateText(Panel,"Title","",24,gold,514);
            _title.alignment=TextAnchor.MiddleCenter;
            _title.rectTransform.anchoredPosition=new Vector2(0,235);
            for(int i=0;i<3;i++)
            {
                int row=i;
                float y=190-43*i;
                Label(new[]{"sound","music","effects"}[i],y);
                ButtonAt("-",55,y,60,()=>Adjust(row,-10));
                ButtonAt("+",221,y,60,()=>Adjust(row,10));
                var t=CreateText(Panel,"Level","",19,Color.white,96);
                t.alignment=TextAnchor.MiddleCenter;
                t.rectTransform.anchoredPosition=new Vector2(138,y);
                _levels[i]=t;
            }
            _delivery=ButtonAt("",-128,61,242,()=>Adjust(4,0)).GetComponentInChildren<Text>();
            _mute=ButtonAt("",138,61,226,()=>Adjust(3,0)).GetComponentInChildren<Text>();
            Label("language",18);
            _language=ButtonAt("",138,18,226,()=>{language();Refresh();}).GetComponentInChildren<Text>();
            _display=ButtonAt("",-128,-26,242,ToggleDisplay).GetComponentInChildren<Text>();
            _frames=ButtonAt("",128,-26,244,ChangeLimit).GetComponentInChildren<Text>();
            _display.transform.parent.gameObject.SetActive(!Application.isMobilePlatform && !Application.isEditor);
            _prompt=CreateText(Panel,"Slots","",18,gold,534);
            _prompt.rectTransform.anchoredPosition=new Vector2(0,-69);
            _prompt.alignment=TextAnchor.MiddleCenter;
            for(int i=0;i<_slots.Length;i++)
            {
                int slot=i+1;
                _slots[i]=ButtonAt("",(i-1)*178,-127,172,()=>Select(slot),false,78);
                _reset[i]=ButtonAt("",(i-1)*178-44,-186,84,()=>Warn(slot,false),false,34);
                _restore[i]=ButtonAt("@restore",(i-1)*178+44,-186,84,()=>Warn(slot,true),false,34);
            }
            _restoreSummary=CreateText(Panel,"ArchiveSummary","",18,Color.white,516,108);
            _restoreSummary.alignment=TextAnchor.MiddleCenter;
            _restoreSummary.rectTransform.anchoredPosition=new Vector2(0,-143);
            _confirm=ButtonAt("",-125,-231,240,Confirm,true);
            _back=ButtonAt("",125,-231,240,Close,true).GetComponentInChildren<Text>();
            _shade.SetActive(false);
        }

        internal void Open(bool first)
        {
            VillageAudio.Menu(true);
            _first=first;
            _warning=0;
            Inspect();
            _slot=0;
            _fullscreen=Screen.fullScreen;
            _camera.enabled=false;
            _shade.transform.SetAsLastSibling();
            _shade.SetActive(true);
            Refresh();
        }

        internal void Close()
        {
            if (_slot!=0) { _slot=0; _warning=0; Refresh(); return; }
            VillageAudio.Menu(false);
            _shade.SetActive(false);
            _camera.enabled=true;
            if (!_preview) PlayerPrefs.Save();
        }

        void Inspect()
        {
            for(int i=0;i<_headers.Length;i++)
            {
                _headers[i]=_preview ? null : VillageSlots.Inspect(i+1);
                _archives[i]=_preview ? null : VillageSlots.InspectArchive(i+1);
                bool hasArchive=_preview ? i==0 : _archives[i]!=null;
                var reset=(RectTransform)_reset[i].transform;
                reset.sizeDelta=new Vector2(hasArchive?84:172,34);
                reset.anchoredPosition=new Vector2((i-1)*178-(hasArchive?44:0),-186);
            }
        }

        void Warn(int slot,bool restoring)
        {
            _restoring=restoring;
            _slot=slot;
            _warning=1;
            Refresh();
        }

        void Select(int slot)
        {
            _warning=0;
            _slot=slot;
            _create=!SaveManager.SlotExists(slot);
            Refresh();
        }

        void Confirm()
        {
            if (_preview || _slot==0) return;
            if (_warning==1) { _warning=2; Refresh(); return; }
            if (_warning==2)
            {
                _warning=0;
                if (_restoring ? _game.RestoreSlot(_slot,_archives[_slot-1]) : _game.ResetSlot(_slot))
                {
                    _slot=0;
                    Inspect();
                    Refresh();
                    return;
                }
            }
            else if (_game.SwitchSlot(_slot,_create)) return;
            _slot=0;
            Inspect();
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
            var size=_game.GetComponent<TaskbarOverlayController>().MonitorSize();
            Screen.SetResolution(_fullscreen?size.x:Mathf.Min(1280,size.x),
                _fullscreen?size.y:Mathf.Min(720,size.y),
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
            _delivery.text=TLabel("parcel",_sound.DeliverySound);
            _mute.text=TLabel("silence",_sound.MuteDock);
            string TLabel(string key,bool enabled) => Get(key)+"  "+Get(enabled?"enabled":"disabled");
            _language.text=Get("langToggle");
            _display.text=Get("window")+"  "+Get(_fullscreen?"full":"windowed");
            _frames.text=Get("frames")+"  "+(_preview?60:FrameLimit);
            bool restoring=_warning>0 && _restoring;
            _restoreSummary.gameObject.SetActive(restoring);
            if (restoring)
            {
                var archive=_archives[_slot-1];
                string date=DateTimeOffset.TryParse(archive.savedAtIso,out var saved)
                    ? saved.LocalDateTime.ToString("yyyy/MM/dd HH:mm") : Get("unknownSave");
                string source=string.Format(Get("archiveSource"),archive.generation);
                if (archive.backup) source+="  "+Get("backupCopy");
                _restoreSummary.text=source+"\n"+string.Format(Get("stats"),archive.DisplayDays,archive.population)+
                    "\n"+string.Format(Get("archiveDate"),date);
            }
            for(int i=0;i<_slots.Length;i++)
            {
                int slot=i+1;
                _slots[i].gameObject.SetActive(!restoring);
                _restore[i].gameObject.SetActive(!restoring && (_preview ? i==0 : _archives[i]!=null));
                bool current=slot==SaveManager.ActiveSlot;
                bool exists=!_preview && SaveManager.SlotExists(slot);
                _slots[i].interactable=!current && !_preview && _warning==0;
                _reset[i].gameObject.SetActive(!restoring && (exists || current));
                _restore[i].interactable=!_preview && _warning==0;
                _reset[i].interactable=!_preview && _warning==0;
                _reset[i].GetComponentInChildren<Text>().text=Get(current?"restart":"delete");
                var info=_headers[i];
                string details=exists ? "\n"+Get("unknownSave") : "";
                if (info!=null || current)
                {
                    int day=current?_game.Sim.DisplayDays:info.DisplayDays;
                    int pop=current?_game.Sim.Shrimp.Count:info.population;
                    details="\n"+string.Format(Get("stats"),day,pop);
                    if (DateTimeOffset.TryParse(info?.savedAtIso,out var stamp))
                        details+="\n"+(info.backup?"* ":"")+stamp.LocalDateTime.ToString("yyyy/MM/dd HH:mm");
                }
                _slots[i].GetComponentInChildren<Text>().text=slot+"  "+Get(current?"current":exists?"continue":"newGame")+details;
            }
            _prompt.text=_slot==0?Get("slots"):_slot+"  "+Get(_create?"selectPrompt":"openPrompt");
            _confirm.gameObject.SetActive(_slot!=0);
            if (_slot!=0) _confirm.GetComponentInChildren<Text>().text=Get(_create?"newGame":"continue");
            if (_warning>0)
            {
                string action=Get(_restoring?"restore":_slot==SaveManager.ActiveSlot?"restart":"delete");
                _prompt.text=string.Format(Get(_warning==1?(_restoring?"restorePrompt":"archivePrompt"):"lastChance"),_slot,action);
                _confirm.GetComponentInChildren<Text>().text=_warning==1?Get("proceed"):action;
            }
            _back.text=Get(_first && _slot==0?"start":"back");
            ((RectTransform)_back.transform.parent).anchoredPosition=new Vector2(_slot==0?0:125,-231);
        }
    }
}
