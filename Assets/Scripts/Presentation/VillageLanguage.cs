using System.Collections.Generic;
using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        static string T(string key) => VillageStrings.Get(key);
        const string LanguageKey = "Village.Language";
        private static bool English => VillageStrings.English;
        private readonly List<(Text label,BuildingDef site)> _buildDescriptions = new();
        private bool _preview;

        private void SwitchLanguage()
        {
            if (_cameraCtrl.IsBuildMode || _cameraCtrl.IsWaterwayMode)
            {
                ShowToast(English?"Finish placement before switching languages.":"配置を終了してから言語を変更してください");
                return;
            }
            VillageStrings.SetLanguage(!English);
            if (!_preview)
            {
                PlayerPrefs.SetString(LanguageKey,English?"en":"ja");
                PlayerPrefs.Save();
            }
            ShowToast(English?"English preview • Some menus and story text are in Japanese.":"日本語に切り替えました");
        }

        private void RefreshLanguage()
        {
            foreach (var binding in _safeAreaRoot.GetComponentsInChildren<VillageLabel>(true)) binding.Refresh();
            foreach (var (label,site) in _buildDescriptions)
                label.text = $"{SiteName(site)} ({site.width}x{site.height})  [{FormatCost(site.buildCost)}]\n{BuildingHelp(site)}";
            var points = VillageStrings.Get("compass");
            for (int i=0;i<4;i++) _directions[i].GetComponent<Text>().text=points[i].ToString();
            _summaryKey = default;
            _conditionsKey = (-1,-1);
            _workKey = default;
            _shipmentUntil = 0;
            _shipment = null;
            ApplyResponsiveLayout();
            RefreshAllUI();
            _actionsKey=default;
            RefreshInspector();
            if (_automationModal.activeSelf) RefreshAutomationContent();
            if (_expeditionModal.activeSelf) RefreshExpeditionModal();
            if (_helpModal.activeSelf) RefreshHelpModal();
            if (_factoryModal.activeSelf) RefreshFactoryContent();
            if (_resourceModal.activeSelf) RefreshResourceDetail();
            if (_upgradeModal.activeSelf) RefreshUpgradeContent();
            if (_jobModal.activeSelf && _sim.GetShrimp(_jobTarget) is ShrimpAgent target) OpenJobs(target);
        }

        private void OnDestroy()
        {
            VillageStrings.Changed -= RefreshLanguage;
            if (_sim != null) _sim.Delivered -= RecordShipment;
        }

        private static string Local(string value) => VillageStrings.Key(value) is string key ? VillageStrings.Get(key) : value;

        private string ResourceName(string id) => !English ? _sim.Config.GetResourceName(id) : EnglishResource(id);
        internal static string EnglishResource(string id) => id switch {
            "raw_wood"=>"Logs","lumber"=>"Wood","raw_water"=>"Spring water","purupuru_water"=>"Water",
            "raw_stone"=>"Stone","life_crystal"=>"Crystal","koromo_wheat"=>"Grain","koromo_flour"=>"Flour",
            "sea_salt"=>"Sea salt","wild_herb"=>"Herbs","compost"=>"Compost","organic_waste"=>"Waste",_=>id
        };
        internal static string SiteName(BuildingDef b) => !English ? b.name : b.id switch {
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
