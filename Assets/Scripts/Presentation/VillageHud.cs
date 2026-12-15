using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        RectTransform _viewBar;
        Text _workStatus, _visionLabel;
        Button _release;
        string _shipment;
        float _shipmentUntil;

        static void At(Component element,float x,float y)
        {
            var r=(RectTransform)element.transform;
            r.anchorMin=r.anchorMax=r.pivot=Vector2.up;
            r.anchoredPosition=new Vector2(x,-y);
        }

        void BuildWorkHud()
        {
            _viewBar=new GameObject("ViewControls",typeof(RectTransform)).GetComponent<RectTransform>();
            _viewBar.SetParent(_normalHudGroup.transform,false);
            _viewBar.anchorMin=_viewBar.anchorMax=_viewBar.pivot=Vector2.one;
            _viewBar.sizeDelta=new Vector2(396,40);
            Color blue=new Color(.2f,.45f,.66f);
            At(CreateButton(_viewBar,"左回転 Q",blue,92,()=>_cameraCtrl.Rotate(-1),40),108,0);
            At(CreateButton(_viewBar,"右回転 E",blue,92,()=>_cameraCtrl.Rotate(1),40),205,0);
            var vision=CreateButton(_viewBar,"建物透視",blue,94,()=>{
                _renderer.SeeThrough=!_renderer.SeeThrough;
                RefreshWorkHud();
            },40);
            At(vision,302,0);
            _visionLabel=vision.GetComponentInChildren<Text>();
            _release=CreateButton(_viewBar,"追跡解除 F",new Color(.8f,.35f,.35f),103,()=>{
                _cameraCtrl.ClearFollowShrimp();
                RefreshWorkHud();
            },40);
            At(_release,0,0);
            var report=CreatePanel(_normalHudGroup.transform,"WorkReport",new Color(.1f,.18f,.2f,.94f));
            var rt=(RectTransform)report.transform;
            rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.zero;
            rt.anchoredPosition=new Vector2(12,80);
            rt.sizeDelta=new Vector2(410,94);
            report.GetComponent<Image>().raycastTarget=false;
            _workStatus=CreateText(rt,"Work","",17,Color.white,388,84);
            Fit(_workStatus);
            _workStatus.raycastTarget=false;
            _sim.Delivered+=RecordShipment;
        }

        void OnDestroy()
        {
            if (_sim!=null) _sim.Delivered-=RecordShipment;
        }

        void RecordShipment(SimulationEngine.Shipment parcel)
        {
            if (_sim.IsOfflineProgressRunning || Time.unscaledTime < _shipmentUntil-4f) return;
            var s=_sim.GetShrimp(parcel.AgentId);
            if (s==null || !_sim.Config.Buildings.TryGetValue(parcel.Destination,out var dest)) return;
            _shipment=$"{s.Name} → {dest.name}　{_sim.Config.GetResourceName(parcel.Resource)} +{parcel.Count}";
            if (English) _shipment=$"#{s.Id} → {SiteName(dest)}   {ResourceName(parcel.Resource)} +{parcel.Count}";
            _shipmentUntil=Time.unscaledTime+6;
        }

        void RefreshWorkHud()
        {
            if (_workStatus==null) return;
            _release.gameObject.SetActive(_cameraCtrl.FollowShrimpId>=0);
            _visionLabel.text=English?(_renderer.SeeThrough?"Solid":"X-ray"):_renderer.SeeThrough?"透視解除":"建物透視";
            bool visible=!_buildDrawer.activeSelf && !_cameraCtrl.IsBuildMode && !_cameraCtrl.IsWaterwayMode &&
                !(Screen.height>Screen.width && _inspectorPanel.activeSelf);
            _workStatus.transform.parent.gameObject.SetActive(visible);
            if (!visible || !_normalHudGroup.activeSelf) return;
            int sleeping=0,carrying=0;
            string activity=null, cargo=null;
            foreach(var s in _sim.Shrimp)
            {
                if (_sim.SleepingAtHome(s)) sleeping++;
                else if(s.IsCarrying)
                {
                    carrying++;
                    cargo ??= $"{s.Name}　{_sim.Config.GetResourceName(s.CarriedResourceId)} ×{s.CarriedAmount} を運搬中";
                }
                else if (!_sim.OffDuty(s) && activity==null) activity=$"{s.Name}　{s.StatusText}";
            }
            string shift=_sim.IsNight?"夜勤":"日勤";
            string line=Time.unscaledTime<_shipmentUntil?_shipment:cargo??activity;
            if (_sim.VillageSeconds-_sim.LastHandProcess < 4)
                line=English?"Warehouse: handcrafting supplies":"倉庫で少量加工中　上部の資材で詳細";
            else if (English && Time.unscaledTime>=_shipmentUntil)
                line=carrying>0?"Delivering supplies":"Select a shrimp to follow it";
            if (English)
            {
                _workStatus.text=$"{(_sim.IsNight?"Night":"Day")} shift   Hauling {carrying}   Asleep {sleeping}\nLogs {_sim.GetTotalStock("raw_wood")}   Spring water {_sim.GetTotalStock("raw_water")}   Stone {_sim.GetTotalStock("raw_stone")}\n<color=#9fffe0>{line}</color>";
                return;
            }
            _workStatus.text=$"<color=#ffdf8b>{shift}の時間</color>　運搬中 {carrying}体　自宅で睡眠 {sleeping}体\n"+
                $"原木 {_sim.GetTotalStock("raw_wood")}　原水 {_sim.GetTotalStock("raw_water")}　原石 {_sim.GetTotalStock("raw_stone")}\n"+
                $"<color=#9fffe0>{line}</color>";
        }
    }
}
