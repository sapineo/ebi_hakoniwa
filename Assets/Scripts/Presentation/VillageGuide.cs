using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        private Button _missionAction;
        private RectTransform _languageButton;
        private string _suggestedSite;
        private VillageMission _lastMission;
        private enum GuideAction { None, Stock, Place, Factory, Locate }
        private GuideAction _nextAction;

        private void BuildGuideControls()
        {
            _missionAction = CreateButton(_guidanceBanner.transform, "", new Color(.22f,.62f,.35f),106,ActOnGuide,40);
            var rt = (RectTransform)_missionAction.transform;
            rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(1,.5f);
            rt.anchoredPosition=new Vector2(-9,0);
            Fit(_guidanceText);
            _languageButton = (RectTransform)CreateButton(_normalHudGroup.transform, "@langToggle",
                new Color(.25f,.48f,.6f),74,SwitchLanguage,35).transform;
            _languageButton.anchorMin=_languageButton.anchorMax=_languageButton.pivot=Vector2.one;
        }

        private static void Fit(Text label)
        {
            label.resizeTextForBestFit=true;
            label.resizeTextMaxSize=label.fontSize;
            label.resizeTextMinSize=12;
            label.verticalOverflow=VerticalWrapMode.Truncate;
        }

        private void ActOnGuide()
        {
            if (_nextAction==GuideAction.Stock) ToggleModal(_resourceModal);
            else if (_nextAction==GuideAction.Factory) OpenFactory();
            else if (_nextAction==GuideAction.Place)
            {
                CloseAllModals();
                _cameraCtrl.EnterBuildMode(_suggestedSite);
                _buildConfirmBar.SetActive(true);
                RefreshBuildConfirmLabel();
            }
            else if (_nextAction==GuideAction.Locate)
            {
                var b=_sim.Buildings.Find(site=>site.DefId==_suggestedSite);
                if (b==null) return;
                CloseAllModals();
                _cameraCtrl.ClearFollowShrimp();
                _cameraCtrl.CenterOnGrid(b.FootprintCenterGrid.x,b.FootprintCenterGrid.y,3.8f);
                _renderer.SelectedShrimpId=-1;
                _renderer.SelectedBuildingId=b.InstanceId;
                RefreshInspector();
            }
            RefreshTopBar();
        }

        private void OpenFactory()
        {
            if (!_sim.CanProduce)
            {
                ShowToast(English?"Finish the farm to unlock the hatchery.":"農地を完成させると生産工場が使えます");
                return;
            }
            RefreshFactoryContent();
            ToggleModal(_factoryModal);
        }

        private bool _longHint;
        internal void PreviewLongHint(bool show=true)
        {
            if (!_preview) return;
            _longHint=show;
            RefreshTopBar();
        }

        public static float PortraitControlsTop(float guideHeight) => Mathf.Max(208f, 119f + guideHeight + 8f);

        private void RefreshGuide()
        {
            var mission=_sim.Mission;
            if (_lastMission==VillageMission.FinishFarm && mission==VillageMission.ProduceShrimp)
                ShowToast(English?"Farm complete! Hatchery unlocked.":"農地が完成！ 生産工場を解放しました");
            if (_lastMission==VillageMission.ProduceShrimp && mission==VillageMission.Complete)
                ShowToast(English?"All three missions complete!":"えびが誕生！ 入門ミッションをすべて達成しました");
            _lastMission=mission;
            _nextAction=GuideAction.None;
            string message="", action="";
            void Place(string id,string prompt)
            {
                _suggestedSite=id;
                var site=_sim.Buildings.Find(b=>b.DefId==id);
                string name=SiteName(_sim.Config.Buildings[id]);
                if (site==null)
                {
                    _nextAction=GuideAction.Place;
                    action=English?"Place":"配置する";
                    message=prompt;
                }
                else
                {
                    _nextAction=GuideAction.Locate;
                    action=English?"Locate":"現場を見る";
                    message=site.State==BuildingState.Active ?
                        (English?$"{name} is paused. Select it and resume.":$"{name}が停止中です。現場で再開しましょう") :
                        (English?$"Building {name}. Check material deliveries.":$"{name}を建築中です。現場で搬入状況を確認できます");
                }
            }

            if (_longHint) message=_sim.GetColonyGuidanceHint();
            else if (_cameraCtrl.IsBuildMode || _cameraCtrl.IsWaterwayMode)
                message=_cameraCtrl.IsBuildMode ? (English?"Choose an empty tile, then press Confirm.":"空いている草地を選び、下の「確定」を押しましょう") : "";
            else if (mission==VillageMission.InspectStock)
            {
                message=English?"1/3  Check your supplies\nOpen Stock to unlock building.":"入門 1/3　倉庫の在庫を見よう\n右の「在庫を見る」で建築を解放";
                _nextAction=GuideAction.Stock;
                action=English?"Stock":"在庫を見る";
            }
            else if (!_sim.CanProduce)
                Place("farm",English?"2/3  Build a farm\nFinish it to unlock the hatchery.":"入門 2/3　農地を建てよう\n農地が完成するとえびの生産を解放");
            else if (mission==VillageMission.ProduceShrimp || (!_sim.Shrimp.Exists(a=>a.SpeciesId=="commander_ebi") &&
                _sim.CountActiveBuildingsByDef("lumbermill")>0 && _sim.CountActiveBuildingsByDef("farm")>0))
            {
                bool tutorial=mission==VillageMission.ProduceShrimp;
                if (_sim.Factory.Queue.Count>0)
                    message=English?"A new shrimp is growing in the hatchery.":"工場でえびを育てています。誕生を待ちましょう";
                else if (_sim.Shrimp.Count>=_sim.GetTotalHousingCapacity())
                    Place("house",English?"Build another home to make room.":"住居が満員です。えびの家を増やしましょう");
                else
                {
                    message=(tutorial?(English?"3/3  Hatch a shrimp":"入門 3/3　えびを1体生産しよう"):(English?"Recruit a commander":"指揮官えびを迎えよう"))+
                        (English?"\nA commander plans new buildings.":"\n指揮官えびなら建築を自動で進めます");
                    _nextAction=GuideAction.Factory;
                    action=English?"Hatchery":"工場を開く";
                }
            }
            else if (_sim.CountActiveBuildingsByDef("lumbermill")==0)
                Place("lumbermill",English?"Build a sawmill to turn logs into timber.":"原木を木材に加工しよう\nまずは木材加工所を1棟建てましょう");
            else if (_sim.CountActiveBuildingsByDef("farm")==0)
                Place("farm",English?"Build a farm for grain.":"農地を建てて、ころも粉の原料を育てよう");
            else if (!English) message=_sim.GetColonyGuidanceHint();

            DisplayGuide(message,action);
        }

        private void DisplayGuide(string message,string action)
        {
            bool show=!_taskbarMiniHud.activeSelf && !string.IsNullOrEmpty(message);
            _guidanceBanner.SetActive(show);
            if (!show) return;
            _missionAction.gameObject.SetActive(action.Length>0);
            _missionAction.GetComponentInChildren<Text>(true).text=action;
            _guidanceText.rectTransform.offsetMax=new Vector2(action.Length>0?-122:-12,-5);
            _guidanceText.text=message;
            float baseHeight=Screen.height>Screen.width ? 82 : 62;
            _guidanceBannerRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Clamp(Mathf.Ceil(_guidanceText.preferredHeight)+14,baseHeight,120));
            if (Screen.height > Screen.width && _viewBar != null)
                _viewBar.anchoredPosition = new Vector2(-136,-PortraitControlsTop(_guidanceBannerRt.rect.height));
        }
    }
}
