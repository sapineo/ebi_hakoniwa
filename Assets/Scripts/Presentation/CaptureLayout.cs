#if UNITY_EDITOR || DEVELOPMENT_BUILD || EBI_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    public partial class HakoniwaUIManager
    {
        internal void OpenPortraitScenario(string mode)
        {
            if (SettingsOpen) _settings.Close();
            _renderer.SelectedShrimpId = -1;
            _renderer.SelectedBuildingId = -1;
            _cameraCtrl.ClearFollowShrimp();
            _inspectorPanel.SetActive(false);
            OpenCaptureView(mode);
            if (mode=="settings") OpenSettings();
            if (mode=="voyages") { RefreshExpeditionModal(); ToggleModal(_expeditionModal); }
            if (mode=="follow") _cameraCtrl.SetFollowShrimp(_sim.Shrimp[0].Id);
            RefreshAllUI();
            _toastText.transform.parent.gameObject.SetActive(false);
        }

        internal bool ValidateDock()
        {
            RefreshTopBar();
            Canvas.ForceUpdateCanvases();
            foreach (var label in _taskbarMiniHud.GetComponentsInChildren<UnityEngine.UI.Text>())
            {
                if (!English || !System.Text.RegularExpressions.Regex.IsMatch(label.text,@"[ぁ-ヿ一-鿿]")) continue;
                Debug.LogError("Japanese in English dock: "+label.text);
                return false;
            }
            bool Fits(UnityEngine.UI.Text text)
            {
                var generator=text.cachedTextGenerator;
                if (generator.lineCount == 1 && generator.characterCountVisible >= text.text.Length) return true;
                Debug.LogError($"Dock text clipped ({generator.characterCountVisible}/{text.text.Length}): {text.text}");
                return false;
            }
            return Fits(_taskbarMiniText) && Fits(_taskbarHighlightText);
        }

        internal string CheckPortrait(string mode)
        {
            if (mode=="follow")
                DisplayGuide(English ? "Collect logs near the forest.\nBuild a lumber mill.\nBring the timber to storage."
                    : "森で原木を集めよう。\n木材加工所で加工しよう。\n木材を倉庫に届けよう。","");
            Canvas.ForceUpdateCanvases();
            var boxes = new List<(string name,Rect bounds)>();
            var corners = new Vector3[4];
            Rect Bounds(RectTransform rt)
            {
                rt.GetWorldCorners(corners);
                Vector2 a = _safeAreaRoot.InverseTransformPoint(corners[0]);
                Vector2 b = _safeAreaRoot.InverseTransformPoint(corners[2]);
                return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            }
            void Add(RectTransform rt)
            {
                if (!rt.gameObject.activeInHierarchy) throw new InvalidOperationException(mode+" hidden "+rt.name);
                var rect=Bounds(rt);
                var safe=_safeAreaRoot.rect;
                if(rect.width<=0 || rect.height<=0 || rect.xMin<safe.xMin-.5f || rect.xMax>safe.xMax+.5f ||
                    rect.yMin<safe.yMin-.5f || rect.yMax>safe.yMax+.5f)
                    throw new InvalidOperationException(mode+" outside safe area: "+rt.name+" "+rect);
                foreach(var other in boxes)
                    if(rect.Overlaps(other.bounds)) throw new InvalidOperationException(mode+" overlap: "+rt.name+" / "+other.name);
                boxes.Add((rt.name,rect));
            }
            Add(_topBarRt);
            Add(_bottomBarRt);
            if (_bottomBarRt.childCount>7 || Bounds(_guideShortcut).Overlaps(Bounds(_settingsShortcut)))
                throw new InvalidOperationException("Portrait controls overlap");
            Add(_compass);
            Add(_viewBar);
            Add(_languageButton);
            Add(_statusPillRt);
            if (_guidanceBanner.activeSelf) Add(_guidanceBannerRt);
            if (mode=="follow" && (!_release.gameObject.activeInHierarchy || !_guidanceBanner.activeSelf ||
                _guidanceText.cachedTextGenerator.lineCount < 3)) throw new InvalidOperationException("Missing follow case");
            if (mode=="factory") Add((RectTransform)_factoryModal.transform);
            if (mode=="upgrades") Add((RectTransform)_upgradeModal.transform);
            if (mode=="construction") Add(_buildDrawerRt);
            if (mode=="care") Add(_inspectorRt);
            if (mode=="automation") Add((RectTransform)_automationModal.transform);
            if (Bounds(_topSummaryText.rectTransform).width < 270 || !_cycleSpeed.gameObject.activeInHierarchy ||
                _speedButtons.Exists(button => button.gameObject.activeInHierarchy))
                throw new InvalidOperationException("Portrait speed controls");
            if (mode=="voyages")
            {
                Add((RectTransform)_expeditionModal.transform);
                var launch=Bounds(_launch);
                var body=Bounds((RectTransform)_launch.parent);
                if (!_launch.gameObject.activeInHierarchy || launch.yMin<body.yMin-.5f || launch.xMax>body.xMax+.5f ||
                    launch.Overlaps(Bounds((RectTransform)_expeditionContent.parent)))
                    throw new InvalidOperationException("Launch footer clipped");
                foreach(string name in new[]{"DirRow1","DirRow2"})
                    if (Bounds((RectTransform)_expeditionContent.Find(name)).height>41)
                        throw new InvalidOperationException("Oversized route row");
            }
            Transform panel=mode switch { "upgrades"=>_upgradeModal.transform,"care"=>_inspectorRt,
                "automation"=>_automationModal.transform,"voyages"=>_expeditionModal.transform,_=>null };
            if (English && panel!=null)
                foreach(var label in panel.GetComponentsInChildren<UnityEngine.UI.Text>())
                    if (System.Text.RegularExpressions.Regex.IsMatch(label.text,@"[ぁ-ヿ一-鿿]"))
                        throw new InvalidOperationException("Untranslated "+mode+" "+label.text);
            if (mode=="settings") { boxes.Clear(); Add(_settings.Panel); }
            var bottom=Bounds(_bottomBarRt);
            float edge=bottom.xMin;
            foreach(RectTransform child in _bottomBarRt)
            {
                var r=Bounds(child);
                if(r.xMin<edge-.5f || r.xMax>bottom.xMax+.5f) throw new InvalidOperationException("Bottom bar: "+child.name);
                edge=r.xMax;
            }
            return $"{mode} PASS rectangles={boxes.Count}";
        }
    }
}
#endif
