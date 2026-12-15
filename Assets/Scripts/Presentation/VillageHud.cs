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

        private RectTransform _compass;
        private readonly RectTransform[] _directions = new RectTransform[4];
        private readonly RectTransform[] _spokes = new RectTransform[4];
        private static readonly Vector2[] Bearings = {Vector2.down,Vector2.right,Vector2.up,Vector2.left};
        private float _lastBearing;

        void BuildCompass()
        {
            var panel=CreatePanel(_normalHudGroup.transform,"Compass",Color.white);
            panel.GetComponent<Image>().raycastTarget=false;
            _compass=(RectTransform)panel.transform;
            _compass.anchorMin=_compass.anchorMax=_compass.pivot=Vector2.one;
            _compass.sizeDelta=new Vector2(118,82);
            string points=English?"NESW":"北東南西";
            for (int i=0;i<4;i++)
            {
                var line=new GameObject("Spoke",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                line.transform.SetParent(_compass,false);
                line.raycastTarget=false;
                line.color=i==0?new Color(1,.68f,.31f):new Color(.49f,.77f,.82f);
                _spokes[i]=line.rectTransform;
                _spokes[i].pivot=new Vector2(0,.5f);
                var label=CreateText(_compass,"Bearing",points[i].ToString(),16,i==0?new Color(1,.80f,.38f):Color.white,24,26);
                label.alignment=TextAnchor.MiddleCenter;
                label.raycastTarget=false;
                label.fontStyle=FontStyle.Bold;
                _directions[i]=label.rectTransform;
            }
            var hub=new GameObject("Center",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            hub.transform.SetParent(_compass,false);
            hub.raycastTarget=false;
            hub.rectTransform.sizeDelta=new Vector2(7,7);
            hub.rectTransform.localRotation=Quaternion.Euler(0,0,45);
            hub.color=new Color(1,.87f,.53f);
            _lastBearing=float.NaN;
            RefreshCompass();
        }

        void RefreshCompass()
        {
            if (_compass==null || !_normalHudGroup.activeSelf) return;
            var view=_renderer.Projection;
            float angle=view.Turns*90+view.OffsetDegrees;
            if (_lastBearing==angle) return;
            _lastBearing=angle;
            for(int i=0;i<4;i++)
            {
                var v=view.Bearing(Bearings[i])*63f;
                _directions[i].anchoredPosition=v;
                _spokes[i].sizeDelta=new Vector2(v.magnitude-12,i==0?4:2);
                _spokes[i].localRotation=Quaternion.Euler(0,0,Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg);
            }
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
            rt.sizeDelta=new Vector2(410,64);
            report.GetComponent<Image>().raycastTarget=false;
            _workStatus=CreateText(rt,"Work","",17,Color.white,388,52);
            Fit(_workStatus);
            _workStatus.raycastTarget=false;
            _sim.Delivered+=RecordShipment;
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

        private (bool night,int sleeping,int carrying,string shipment,int agent,string task,int amount,bool manual) _workKey;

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
            ShrimpAgent active=null, carrier=null;
            foreach(var s in _sim.Shrimp)
            {
                if (_sim.SleepingAtHome(s)) sleeping++;
                else if (s.IsCarrying) { carrying++; carrier ??= s; }
                else if (active == null && !_sim.OffDuty(s)) active=s;
            }
            var shipment = Time.unscaledTime < _shipmentUntil ? _shipment : null;
            var key = (_sim.IsNight,sleeping,carrying,shipment,carrier?.Id ?? active?.Id ?? -1,
                carrier?.CarriedResourceId ?? active?.StatusText,carrier?.CarriedAmount ?? 0,_sim.VillageSeconds-_sim.LastHandProcess < 4);
            if (_workKey == key && !string.IsNullOrEmpty(_workStatus.text)) return;
            _workKey = key;
            string shift=_sim.IsNight?"夜勤":"日勤";
            string line = shipment;
            if (line == null && !English)
            {
                if (carrier != null) line = $"{carrier.Name}　{_sim.Config.GetResourceName(carrier.CarriedResourceId)} ×{carrier.CarriedAmount} を運搬中";
                else if (active != null) line = $"{active.Name}　{active.StatusText}";
            }
            if (_sim.VillageSeconds-_sim.LastHandProcess < 4)
                line=English?"Warehouse: handcrafting supplies":"倉庫で少量加工中　上部の資材で詳細";
            else if (English && Time.unscaledTime>=_shipmentUntil)
                line=carrying>0?"Delivering supplies":"Select a shrimp to follow it";
            if (English)
            {
                _workStatus.text=$"{(_sim.IsNight?"Night":"Day")} shift   Hauling {carrying}   Asleep {sleeping}\n<color=#9fffe0>{line}</color>";
                return;
            }
            _workStatus.text=$"<color=#ffdf8b>{shift}の時間</color>　運搬中 {carrying}体　自宅で睡眠 {sleeping}体\n"+
                $"<color=#9fffe0>{line}</color>";
        }
    }
}
