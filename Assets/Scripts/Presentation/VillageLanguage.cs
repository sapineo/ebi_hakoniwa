using System.Collections.Generic;
using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        const string LanguageKey = "Village.Language";
        private static bool English;
        private bool _preview;

        private void SwitchLanguage()
        {
            if (_cameraCtrl.IsBuildMode || _cameraCtrl.IsWaterwayMode)
            {
                ShowToast(English?"Finish placement before switching languages.":"配置を終了してから言語を変更してください");
                return;
            }
            English = !English;
            if (!_preview)
            {
                PlayerPrefs.SetString(LanguageKey,English?"en":"ja");
                PlayerPrefs.Save();
            }
            _sim.Delivered-=RecordShipment;
            _canvasScaler.gameObject.SetActive(false);
            Destroy(_canvasScaler.gameObject);
            _speedButtons.Clear();
            _refreshRecipes.Clear();
            _actionsKey=default;
            _shipmentUntil=0;
            BuildCanvas();
            RefreshAllUI();
            ShowToast(English?"English preview • Some menus and story text are in Japanese.":"日本語に切り替えました");
        }

        static readonly Dictionary<string,string> Labels = new Dictionary<string,string> {
            {"保存","Save"},{"読込","Load"},{"停止","Ⅱ"},{"再開","Run"},{"常駐","Dock"},{"建築","Build"},
            {"水路敷設","Canals"},{"生産工場","Hatchery"},{"強化ツリー","Skills"},{"自動管理","Auto"},
            {"えび一覧","Shrimp"},{"かわら版","News"},{"ガイド","Guide"},{"閉じる","Close"},{"確定","Confirm"},
            {"キャンセル","Cancel"},{"生産","Hatch"},{"生産指示","Hatch"},{"左回転 Q","Left Q"},{"右回転 E","Right E"},
            {"追跡解除 F","Unfollow F"},{"追跡","Follow"},{"解除","Stop"},{"担当","Job"},{"ケア","Care"},
            {"移設","Move"},{"撤去","Remove"},{"水門","Gate"},{"敷設","Place"},{"層切替","Layer"},{"水流","Flow"},
            {"渋滞色","Traffic"},{"家を建てる","Build home"},{"改築","Upgrade"},{"通常","Return"},{"注目","Focus"},
            {"えび生産工場 — 新たなえびを生産","Hatchery  /  Choose a shrimp"},
            {"資材在庫・生産チェーン診断","Stock and production"},
            {"建築メニュー（施設を選んでマップ上に配置）","Build  /  Select a building, then choose a tile"},
            {"えび村かわら版","Village news"},{"遠征司令","Voyages"}
        };
        private static string Local(string key) => English && key!=null && Labels.TryGetValue(key,out var value)?value:key;

        private string ResourceName(string id) => !English ? _sim.Config.GetResourceName(id) : id switch {
            "raw_wood"=>"Logs","lumber"=>"Wood","raw_water"=>"Spring water","purupuru_water"=>"Water",
            "raw_stone"=>"Stone","life_crystal"=>"Crystal","koromo_wheat"=>"Grain","koromo_flour"=>"Flour",
            "sea_salt"=>"Sea salt","wild_herb"=>"Herbs","compost"=>"Compost","organic_waste"=>"Waste",_=>id
        };
        private static string SiteName(BuildingDef b) => !English ? b.name : b.id switch {
            "factory"=>"Hatchery","house"=>"Home","warehouse"=>"Warehouse","lumbermill"=>"Sawmill",
            "farm"=>"Farm","mill"=>"Flour mill","waterworks"=>"Waterworks","quarry"=>"Quarry",
            "refinery"=>"Crystal refinery","dining"=>"Canteen","rest"=>"Lounge","recreation"=>"Playground",
            "decor_lantern"=>"Lantern","decor_flowerbed"=>"Flower bed","decor_statue"=>"Shrimp statue",
            "bathhouse"=>"Hot bath","cold_bath"=>"Cold bath","water_purifier"=>"Water filter",
            "waste_station"=>"Waste station","compost_works"=>"Composter","clinic"=>"Clinic",
            "waterwheel"=>"Waterwheel","expedition_port"=>"Harbor",_=>b.id
        };
        private static string BuildingHelp(BuildingDef b) => !English ? b.description : b.id switch {
            "farm"=>"Grow grain for flour.","mill"=>"Turn grain into flour for food and hatching.",
            "waterworks"=>"Filter spring water for the hatchery.","refinery"=>"Turn stone into crystals.",
            "lumbermill"=>"Saw logs into building timber.","quarry"=>"Mine stone.",
            "house"=>$"Beds for {b.housingCapacity} shrimp.","factory"=>"Hatch new shrimp.",
            "warehouse"=>"Store materials and handcraft basic supplies.",
            "expedition_port"=>"Connect a canal to the coast to send expeditions.",
            "dining"=>"Serve meals.","rest"=>"Restore stamina.","recreation"=>"Raise happiness.",
            "bathhouse"=>"Warm up before a cold bath.","cold_bath"=>"Cool down after a hot bath.",
            "water_purifier"=>"Improve water quality.","waste_station"=>"Collect waste.",
            "compost_works"=>"Turn waste into compost.","clinic"=>"Help tired shrimp recover.",
            "waterwheel"=>"Power nearby facilities.",_=>"Decorate the village."
        };
        static (string name,string role) EnglishSpecies(string id) => id switch {
            "commander_ebi"=>("Commander","Plans buildings automatically."),
            "traffic_ebi"=>("Canal keeper","Builds canals to ease congestion."),
            "mama_ebi"=>("Mother","Queues new shrimp when supplies allow."),
            "sakuraebi"=>("Cherry","Moves quickly between jobs."),
            "black_tiger"=>("Black tiger","Hauls materials and builds at night."),
            "kurumaebi"=>("Tiger prawn","Specializes in farming and processing."),
            "ise_ebi"=>("Spiny lobster","Strong night worker with a heavy load."),
            "explorer_ebi"=>("Explorer","Sails to distant shores for rare goods."),
            "carrier_ebi"=>("Carrier","Hauls large loads on land and at sea."),
            _=>("Breaded shrimp","An all-round worker. Every third ID works nights.")
        };
    }
}
