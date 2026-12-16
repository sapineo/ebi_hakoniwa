using System;
using UnityEngine;
using UnityEngine.UI;
using EbiHakoniwa.Simulation;
using static EbiHakoniwa.Presentation.HakoniwaUIManager;
using Note = System.ValueTuple<string,string,int,int>;

namespace EbiHakoniwa.Presentation
{
    internal sealed class AutomationPanel
    {
        readonly Transform _automationContent;
        readonly SimulationEngine _sim;
        readonly IsoMapRenderer _renderer;
        readonly Action<string> ShowToast;
        static bool English => VillageStrings.English;
        static string T(string key) => VillageStrings.Get(key);
        static string Local(string text) => VillageStrings.Key(text) is string key ? T(key) : text;
        (bool,int,int,int,int,int,int,int,int,bool,bool,bool,bool,Note,Note,Note) _last;

        static Note Signature(AutomationStatus status) => (status.Key,status.Id,status.A,status.B);

        string Explain(AutomationStatus status)
        {
            string id = status.Id;
            if (status.Key=="auto.ordered") id=T("species."+id);
            else if (status.Key=="auto.stock") id=English ? EnglishResource(id) : _sim.Config.GetResourceName(id);
            else if (id!=null && _sim.Config.Buildings.TryGetValue(id,out var def)) id=SiteName(def);
            return string.Format(T(status.Key),status.A,status.B,id);
        }
        public AutomationPanel(Transform body,SimulationEngine sim,IsoMapRenderer renderer,Action<string> toast)
        {
            _automationContent=body;
            _sim=sim;
            _renderer=renderer;
            ShowToast=toast;
        }

        public void Refresh()
        {
            if (_automationContent == null) return;


            int cmdCnt = 0, trfCnt = 0, mamaCnt = 0;
            foreach (var s in _sim.Shrimp)
            {
                if (_sim.Config.Species.TryGetValue(s.SpeciesId, out var sp))
                {
                    if (sp.ParsedRole == SpeciesRole.Commander) cmdCnt++;
                    else if (sp.ParsedRole == SpeciesRole.Traffic) trfCnt++;
                    else if (sp.ParsedRole == SpeciesRole.Mama) mamaCnt++;
                }
            }

            var auto=_sim.Automation;
            var state=(English,cmdCnt,trfCnt,mamaCnt,auto.AutoBuildsOrderedCount,auto.AutoWaterwaysBuiltCount,
                auto.AutoProductionsOrderedCount,_sim.WaterwayVersion,_sim.ImmobilizedCount,_sim.Policy.AllowAutoBuild,
                _sim.Policy.AllowAutoWaterway,_sim.Policy.AllowAutoProduce,_renderer.ShowWaterwayCongestion,
                Signature(auto.CommanderStatus),Signature(auto.TrafficStatus),Signature(auto.MamaStatus));
            if (_last==state && _automationContent.childCount>0) return;
            _last=state;
            for (int i = _automationContent.childCount - 1; i >= 0; i--)
            {
                var old=_automationContent.GetChild(i).gameObject;
                old.SetActive(false);
                UnityEngine.Object.Destroy(old);
            }

            AddAutomationRow(
                string.Format(T("plans"),cmdCnt),
                (English?$"Plans placed: {_sim.Automation.AutoBuildsOrderedCount}":$"累計指示: {_sim.Automation.AutoBuildsOrderedCount}件") + "\n" +
                    (_sim.Policy.AllowAutoBuild ? Explain(auto.CommanderStatus) : T("auto.buildOff")),
                _sim.Policy.AllowAutoBuild,
                "自動建築",
                () =>
                {
                    _sim.Policy.AllowAutoBuild = !_sim.Policy.AllowAutoBuild;
                    ShowToast(English?"Automation updated":_sim.Policy.AllowAutoBuild ? "指揮官えびの自動建築: 許可" : "指揮官えびの自動建築: 禁止（手動専用）");
                    Refresh();
                });

            AddAutomationRow(
                string.Format(T("canalPlan"),trfCnt),
                (English?$"Canal tiles placed: {_sim.Automation.AutoWaterwaysBuiltCount}":$"累計敷設: {_sim.Automation.AutoWaterwaysBuiltCount}マス") + "\n" +
                    (_sim.Policy.AllowAutoWaterway ? Explain(auto.TrafficStatus) : T("auto.canalOff")),
                _sim.Policy.AllowAutoWaterway,
                "自動水路",
                () =>
                {
                    _sim.Policy.AllowAutoWaterway = !_sim.Policy.AllowAutoWaterway;
                    ShowToast(English?"Automation updated":_sim.Policy.AllowAutoWaterway ? "交通えびの自動水路敷設: 許可" : "交通えびの自動水路敷設: 禁止（手動専用）");
                    Refresh();
                });

            AddAutomationRow(
                string.Format(T("babies"),mamaCnt),
                (English?$"Orders placed: {_sim.Automation.AutoProductionsOrderedCount}":$"累計手配: {_sim.Automation.AutoProductionsOrderedCount}体") + "\n" +
                    (_sim.Policy.AllowAutoProduce ? Explain(auto.MamaStatus) : T("auto.hatchOff")),
                _sim.Policy.AllowAutoProduce,
                "自動生産",
                () =>
                {
                    _sim.Policy.AllowAutoProduce = !_sim.Policy.AllowAutoProduce;
                    ShowToast(English?"Automation updated":_sim.Policy.AllowAutoProduce ? "ままえびの自動生産: 許可" : "ままえびの自動生産: 禁止（手動専用）");
                    Refresh();
                });

            AddAutomationRow(
                "水路ネットワーク・渋滞可視化",
                English?$"Canal tiles: {_sim.Map.Waterways.CountActiveWaterways()} • Stranded: {_sim.ImmobilizedCount}":$"地上水路マス数: {_sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface)} | 行動不能えび: {_sim.ImmobilizedCount}体",
                _renderer.ShowWaterwayCongestion,
                "渋滞表示",
                () =>
                {
                    _renderer.ShowWaterwayCongestion = !_renderer.ShowWaterwayCongestion;
                    Refresh();
                });
        }

        private void AddAutomationRow(string title, string detail, bool enabled, string btnPrefix, Action onToggle)
        {
            var row = CreatePanel(_automationContent, $"AutoRow_{btnPrefix}", new Color(0.18f, 0.23f, 0.30f, 0.95f));
            ((RectTransform)row.transform).sizeDelta = new Vector2(0,86);
            row.AddComponent<LayoutElement>().preferredHeight = 86f;
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 6, 6);
            hlg.spacing = 8;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            var txt = CreateText(row.transform, "Txt", $"{Local(title)}\n{detail}", 13, Color.white, 430);
            txt.GetComponent<LayoutElement>().flexibleWidth = 1f;
            CreateButton(row.transform,  $"{Local(btnPrefix)}: {(enabled ? "ON" : "OFF")}",
                enabled ? new Color(0.22f, 0.58f, 0.38f) : new Color(0.58f, 0.28f, 0.28f), 125, onToggle);
        }

    }
}
