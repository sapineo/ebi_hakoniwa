using System;
using System.Collections.Generic;
using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public static class UIFontHelper
    {
        private static Font _cachedFont;

        public static Font GetJapaneseFont()
        {
            if (_cachedFont != null) return _cachedFont;

            string[] candidates =
            {
                "Meiryo",
                "Yu Gothic UI",
                "Yu Gothic",
                "MS Gothic",
                "Noto Sans CJK JP",
                "Noto Sans JP",
                "Droid Sans Fallback",
                "Roboto"
            };
            try
            {
                var osFont = Font.CreateDynamicFontFromOSFont(candidates, 16);
                if (osFont != null)
                {
                    _cachedFont = osFont;
                    return _cachedFont;
                }
            }
            catch
            {
                // Ignore and fall back to Unity built-in font
            }

            _cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _cachedFont;
        }
    }

    /// <summary>
    /// Programmatic Japanese HUD & Management UI supporting SafeArea, landscape/portrait, and touch controls.
    /// </summary>
    public partial class HakoniwaUIManager : MonoBehaviour
    {
        private SimulationEngine _sim;
        private SpriteCatalog _catalog;
        private CameraController _cameraCtrl;
        private IsoMapRenderer _renderer;
        private DevToolsPanel _devTools;
        private TaskbarOverlayController _taskbar;

        private CanvasScaler _canvasScaler;
        private RectTransform _safeAreaRoot;
        private GameObject _normalHudGroup;
        private GameObject _taskbarMiniHud;
        private Text _taskbarMiniText;
        private DockVillage _dock;
        private Text _autoLabel;
        private readonly Text[] _stock = new Text[8];
        private static readonly string[] StockIds = { "raw_wood", "lumber", "koromo_wheat", "koromo_flour", "raw_water", "purupuru_water", "raw_stone", "life_crystal" };
        private Text _cycleSpeed;
        private readonly List<Button> _speedButtons = new List<Button>();
        private Text _taskbarHighlightText;
        private RectTransform _topBarRt;
        private Transform _topRow1;
        private Transform _topRow2;
        private RectTransform _statusPillRt;
        private RectTransform _bottomBarRt;
        private RectTransform _buildDrawerRt;
        private RectTransform _inspectorRt;
        private Text _topSummaryText;
        private Text _topResourcesText;
        private Text _conditions;
        private Text _toastText;
        private float _toastTimer;
        private GameObject _guidanceBanner;
        private RectTransform _guidanceBannerRt;
        private Text _guidanceText;
        private GameObject _loadingOverlay;
        private RectTransform _loadingFillRt;
        private Text _loadingText;
        private bool _gateMode;
        private int _waterwayFlowDirIdx; // 0=Off, 1=East, 2=South, 3=West, 4=North

        private GameObject _buildDrawer;
        private GameObject _buildConfirmBar;
        private GameObject _waterwayBar;
        private Text _waterwayModeLabel;
        private Text _buildConfirmLabel;
        private GameObject _factoryModal;
        private Transform _factoryContent;
        private Text _factoryQueueText;
        private Text _factoryCapBreakdownText;
        private GameObject _expeditionModal;
        private Text _expeditionSummaryText;
        private Transform _expeditionContent;
        private int _expSelectedShrimpId = -1;
        private ExpeditionDirection _expSelectedDir = ExpeditionDirection.North;
        private ExpeditionScale _expSelectedScale = ExpeditionScale.Short;
        private string _expSelectedFocus = "auto";
        private bool _expAutoRedispatch;
        private int _lastExpStateStamp = -1;
        private GameObject _upgradeModal;
        private Transform _upgradeContent;
        private string _selectedUpgradeSpecies = "ebifly";
        private GameObject _automationModal;
        private AutomationPanel _policies;
        private GameObject _clearModal;
        private Text _clearBodyText;
        private GameObject _newspaper;
        private Text _newsText;
        private bool _clearShownOnce;
        private GameObject _resourceModal;
        private Text _resourceDetailText;
        private GameObject _shrimpListModal;
        private GameObject _jobModal;
        private Text _jobSummary;
        private int _jobTarget;
        private readonly Dictionary<JobType, Button> _jobs = new Dictionary<JobType, Button>();
        private Transform _shrimpListContent;
        private GameObject _helpModal;
        private Text _helpBodyText;
        private GameObject _inspectorPanel;
        private Text _inspectorTitle;
        private Text _inspectorBody;
        private Transform _inspectorActions;

        private Rect _lastSafeArea;
        private int _lastScreenW;
        private int _lastScreenH;
        private float _uiRefreshTimer;

        public void Initialize(
            SimulationEngine sim,
            SpriteCatalog catalog,
            CameraController cameraCtrl,
            IsoMapRenderer renderer,
            DevToolsPanel devTools,
            TaskbarOverlayController taskbar = null, bool preview = false)
        {
            _preview = preview;
            VillageStrings.SetLanguage(!preview && PlayerPrefs.GetString(LanguageKey,"ja")=="en");
            VillageStrings.Changed += RefreshLanguage;
            _lastMission = sim.Mission;
            _sim = sim;
            _catalog = catalog;
            _cameraCtrl = cameraCtrl;
            _renderer = renderer;
            _devTools = devTools;
            _taskbar = taskbar;
            _clearShownOnce = sim.IsStageCleared;

            BuildCanvas();
            _cameraCtrl.OnShrimpSelected += _ => RefreshInspector();
            _cameraCtrl.OnBuildingSelected += _ => RefreshInspector();
            _cameraCtrl.OnSelectionCleared += RefreshInspector;
            _cameraCtrl.OnBuildPreviewMoved += RefreshBuildConfirmLabel;
            _cameraCtrl.OnWaterwayTileClicked += HandleWaterwayTileClick;
            if (_taskbar != null)
                _taskbar.OnTaskbarModeChanged += HandleTaskbarModeChanged;

            RefreshAllUI();
        }

        private void HandleWaterwayTileClick(Vector2Int tile)
        {
            if (_gateMode)
            {
                _sim.ToggleGate(tile.x, tile.y, _cameraCtrl.SelectedLayer, out var info);
                ShowToast(info);
                return;
            }
            if (_cameraCtrl.IsWaterwayRemoveMode)
            {
                bool removed = _sim.TryRemoveWaterway(tile.x, tile.y, _cameraCtrl.SelectedLayer);
                ShowToast(removed ? $"({tile.x},{tile.y}) の水路を撤去しました" : "この層に水路がないか、高架を通行中です");
            }
            else if (_waterwayFlowDirIdx > 0 && _sim.Map.Waterways.HasWaterway(tile.x, tile.y, _cameraCtrl.SelectedLayer))
            {
                sbyte dx = _waterwayFlowDirIdx == 1 ? (sbyte)1 : (_waterwayFlowDirIdx == 3 ? (sbyte)-1 : (sbyte)0);
                sbyte dy = _waterwayFlowDirIdx == 2 ? (sbyte)1 : (_waterwayFlowDirIdx == 4 ? (sbyte)-1 : (sbyte)0);
                if (_sim.TrySetWaterwayFlow(tile.x, tile.y, dx, dy, out string ferr, _cameraCtrl.SelectedLayer))
                    ShowToast($"({tile.x},{tile.y}) の水流を設定しました");
                else
                    ShowToast(ferr);
            }
            else
            {
                if (_sim.TryPlaceWaterway(tile.x, tile.y, _cameraCtrl.SelectedLayer, out string err))
                {
                    if (_waterwayFlowDirIdx > 0)
                    {
                        sbyte dx = _waterwayFlowDirIdx == 1 ? (sbyte)1 : (_waterwayFlowDirIdx == 3 ? (sbyte)-1 : (sbyte)0);
                        sbyte dy = _waterwayFlowDirIdx == 2 ? (sbyte)1 : (_waterwayFlowDirIdx == 4 ? (sbyte)-1 : (sbyte)0);
                        _sim.TrySetWaterwayFlow(tile.x, tile.y, dx, dy, out _, _cameraCtrl.SelectedLayer);
                    }
                    _renderer.RefreshWaterwaySprites();
                    ShowToast($"({tile.x},{tile.y}) に水路を敷設しました（木材-{_sim.WaterwayCost(_cameraCtrl.SelectedLayer)}）");
                    RefreshTopBar();
                }
                else
                {
                    ShowToast(err);
                }
            }
        }

        private void HandleTaskbarModeChanged(bool isTaskbar)
        {
            if (_normalHudGroup != null) _normalHudGroup.SetActive(!isTaskbar);
            if (_taskbarMiniHud != null) _taskbarMiniHud.SetActive(isTaskbar);
            _cameraCtrl.enabled = !isTaskbar;
            if (isTaskbar)
            {
                CloseAllModals();
                _inspectorPanel.SetActive(false);
                _toastText.transform.parent.gameObject.SetActive(false);
                _dock.Focus(_cameraCtrl.FollowShrimpId);
                _cameraCtrl.ExitBuildMode();
                _cameraCtrl.ExitWaterwayMode();
                _buildConfirmBar.SetActive(false);
                _waterwayBar.SetActive(false);
            }
            else
            {
                RefreshInspector();
            }
            ApplySafeAreaIfChanged(true);
            RefreshTopBar();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || EBI_CAPTURE
        internal void PrepareMatureCapture()
        {
            _clearShownOnce = true;
            CloseAllModals();
            RefreshAllUI();
        }
#endif

        public void OpenCaptureView(string mode)
        {
            CloseAllModals();
            if (_taskbar != null && _taskbar.IsTaskbarMode && mode != "taskbar")
                _taskbar.SetTaskbarMode(false, applyOsWindowChange: false);

            switch (mode)
            {
                case "language":
                    if (_preview) SwitchLanguage();
                    break;
                case "care":
                    _renderer.SelectedShrimpId = _sim.Shrimp[0].Id;
                    RefreshInspector();
                    break;
                case "jobs":
                    OpenJobs(_sim.Shrimp[0]);
                    break;
                case "stock":
                    ToggleModal(_resourceModal);
                    break;
                case "construction":
                    ToggleModal(_buildDrawer);
                    break;
                case "factory":
                    RefreshFactoryContent();
                    ToggleModal(_factoryModal);
                    break;
                case "upgrades":
                    RefreshUpgradeContent();
                    ToggleModal(_upgradeModal);
                    break;
                case "automation":
                    RefreshAutomationContent();
                    ToggleModal(_automationModal);
                    break;
                case "taskbar":
                    if (_taskbar != null) _taskbar.SetTaskbarMode(true, applyOsWindowChange: false);
                    break;
            }
        }

        private void Update()
        {
            ApplySafeAreaIfChanged();
            RefreshCompass();
            if (_taskbarMiniHud.activeSelf && _dock.Refresh())
            {
                _cameraCtrl.ClearFollowShrimp();
                _renderer.SelectedShrimpId = -1;
                RefreshTopBar();
            }

            if (SettingsOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) _settings.Close();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                HandleBackNavigation();
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f && _toastText != null)
                    _toastText.transform.parent.gameObject.SetActive(false);
            }

            _uiRefreshTimer += Time.unscaledDeltaTime;
            if (_uiRefreshTimer >= 0.25f)
            {
                _uiRefreshTimer = 0f;
                RefreshTopBar();
                if (_inspectorPanel != null && _inspectorPanel.activeSelf)
                    RefreshInspector();
                if (_factoryModal != null && _factoryModal.activeSelf)
                {
                    if (_showInvitations != OfferInvitation) RefreshFactoryContent();
                    else RefreshFactoryQueue();
                }
                if (_resourceModal != null && _resourceModal.activeSelf)
                    RefreshResourceDetail();
                if (_automationModal != null && _automationModal.activeSelf)
                    RefreshAutomationContent();
                if (_expeditionModal != null && _expeditionModal.activeSelf)
                    RefreshExpeditionModal(false);
                if (!_taskbarMiniHud.activeSelf && !_clearShownOnce && !_newspaper.activeSelf && _sim != null && _sim.IsStageCleared && _clearModal != null)
                {
                    _clearShownOnce = true;
                    ShowStageClearModal();
                }
            }
        }

        private VillageSettings _settings;
        internal bool SettingsOpen => _settings != null && _settings.IsOpen;
        internal void OpenSettings(bool first = false)
        {
            if (_sim.IsOfflineProgressRunning || _taskbar.IsTaskbarMode) return;
            _settings ??= new VillageSettings(_safeAreaRoot, GetComponent<GameBootstrap>(),
                GetComponent<VillageAudio>(), _cameraCtrl, SwitchLanguage, _preview);
            _settings.Open(first);
        }

        private void HandleBackNavigation()
        {
            if (_taskbarMiniHud.activeSelf)
            {
                _taskbar.SetTaskbarMode(false);
                return;
            }
            if (_cameraCtrl.IsBuildMode || _cameraCtrl.IsWaterwayMode)
            {
                _cameraCtrl.ExitBuildMode();
                _cameraCtrl.ExitWaterwayMode();
                _buildConfirmBar.SetActive(false);
                _waterwayBar.SetActive(false);
                return;
            }
            if (_factoryModal.activeSelf || _resourceModal.activeSelf || _shrimpListModal.activeSelf || _jobModal.activeSelf ||
                _newspaper.activeSelf || _helpModal.activeSelf || _buildDrawer.activeSelf || _upgradeModal.activeSelf ||
                _automationModal.activeSelf || _clearModal.activeSelf ||
                (_expeditionModal != null && _expeditionModal.activeSelf))
            {
                CloseAllModals();
                return;
            }
            if (_renderer.SelectedBuildingId >= 0 || _renderer.SelectedShrimpId >= 0)
            {
                _renderer.SelectedBuildingId = -1;
                _renderer.SelectedShrimpId = -1;
                RefreshInspector();
                return;
            }
            OpenSettings();
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("HakoniwaCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            canvas.pixelPerfect = true;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            bool isPortrait = Screen.height > Screen.width;
            scaler.referenceResolution = isPortrait ? new Vector2(720, 1280) : new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            _canvasScaler = scaler;

            canvasGo.AddComponent<GraphicRaycaster>();

            var safeGo = new GameObject("SafeAreaRoot");
            safeGo.transform.SetParent(canvasGo.transform, false);
            _safeAreaRoot = safeGo.AddComponent<RectTransform>();
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;

            var normGo = new GameObject("NormalHudGroup");
            normGo.transform.SetParent(_safeAreaRoot, false);
            var nrt = normGo.AddComponent<RectTransform>();
            nrt.anchorMin = Vector2.zero;
            nrt.anchorMax = Vector2.one;
            nrt.offsetMin = Vector2.zero;
            nrt.offsetMax = Vector2.zero;
            _normalHudGroup = normGo;

            BuildTopBar();
            BuildWorkHud();
            BuildCompass();
            BuildBottomBar();
            BuildBuildDrawer();
            BuildBuildConfirmBar();
            BuildWaterwayBar();
            BuildInspectorPanel();
            BuildFactoryModal();
            BuildExpeditionModal();
            BuildUpgradeModal();
            BuildAutomationModal();
            BuildClearModal();
            BuildResourceModal();
            BuildShrimpListModal();
            BuildHelpModal();
            _newspaper = CreateCenteredModal("VillageNews", "えび村かわら版", 622f, 468f, out var newsBody);
            var newsScroll = CreateScrollArea(newsBody, Vector2.zero, Vector2.zero);
            _newsText = CreateText(newsScroll, "News", "", 16, Color.white, 574, 550);
            _newsText.alignment = TextAnchor.UpperLeft;
            _newsText.lineSpacing = 1.2f;
            _newspaper.SetActive(false);
            BuildGuidanceBanner();
            BuildGuideControls();
            BuildToastBanner();
            BuildTaskbarMiniHud();
            BuildLoadingOverlay();
            ApplySafeAreaIfChanged(true);
        }

        private void ApplySafeAreaIfChanged(bool force = false)
        {
            if (_safeAreaRoot == null) return;
            Rect sa = Screen.safeArea;
            if (!force && sa == _lastSafeArea && Screen.width == _lastScreenW && Screen.height == _lastScreenH)
                return;

            _lastSafeArea = sa;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;

            if (Screen.width <= 0 || Screen.height <= 0) return;
            Vector2 min = sa.position;
            Vector2 max = sa.position + sa.size;
            min.x /= Screen.width;
            min.y /= Screen.height;
            max.x /= Screen.width;
            max.y /= Screen.height;
            _safeAreaRoot.anchorMin = min;
            _safeAreaRoot.anchorMax = max;

            // A dock resize can arrive a frame after the mode change without rotating the screen.
            ApplyResponsiveLayout();
        }

        private void ApplyResponsiveLayout()
        {
            bool isPortrait = Screen.height > Screen.width;
            bool isTaskbar = _taskbar != null && _taskbar.IsTaskbarMode;

            if (isTaskbar)
            {
                if (_canvasScaler != null)
                {
                    _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                    _canvasScaler.scaleFactor = Mathf.Clamp(Mathf.Min(Screen.width / 540f, Screen.height / 200f), 1f, 1.5f);
                }
                return;
            }

            if (_canvasScaler != null)
            {
                _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                _canvasScaler.referenceResolution = isPortrait ? new Vector2(720f, 1280f) : new Vector2(1056f, 594f);
                _canvasScaler.matchWidthOrHeight = isPortrait || Screen.width * 9 <= Screen.height * 16 ? 0f : 1f;
            }

            if (_topBarRt != null)
                _topBarRt.sizeDelta = new Vector2(0f, isPortrait ? 112f : 60f);

            if (_topResourcesText != null && _topRow1 != null && _topRow2 != null)
            {
                _topResourcesText.transform.SetParent(isPortrait ? _topRow2 : _topRow1, false);
                if (!isPortrait)
                    _topResourcesText.transform.SetSiblingIndex(1);
                _topRow2.gameObject.SetActive(isPortrait);
                _cycleSpeed.transform.parent.gameObject.SetActive(isPortrait);
                foreach (var button in _speedButtons) button.gameObject.SetActive(!isPortrait);
                _topSummaryText.GetComponent<LayoutElement>().preferredWidth = isPortrait ? 274 : 222;

            }

            if (_compass != null) _compass.anchoredPosition = new Vector2(-10,isPortrait ? -203 : -66);
            if (_viewBar != null) _viewBar.anchoredPosition = new Vector2(-136, isPortrait ? -PortraitControlsTop(82) : -108);
            if (_languageButton != null) _languageButton.anchoredPosition = new Vector2(isPortrait ? -10 : -360, isPortrait ? -159 : -66);
            if (_statusPillRt != null)
                _statusPillRt.anchoredPosition = new Vector2(isPortrait ? -10 : -136, isPortrait ? -119f : -66f);

            if (_guidanceBannerRt != null)
            {
                _guidanceBannerRt.anchoredPosition = new Vector2(12f, isPortrait ? -119f : -66f);
                _guidanceBannerRt.sizeDelta = isPortrait ? new Vector2(460f, 82f) : new Vector2(500f, 62f);
            }

            if (_toastText != null)
                ((RectTransform)_toastText.transform.parent).anchoredPosition = new Vector2(0f, isPortrait ? -320f : -163f);

            if (_bottomBarRt != null)
            {
                _bottomBarRt.anchorMin = _bottomBarRt.pivot = Vector2.zero;
                _bottomBarRt.anchorMax = isPortrait ? Vector2.right : Vector2.zero;
                _bottomBarRt.anchoredPosition = isPortrait ? new Vector2(0,10) : new Vector2(12,12);
                if (isPortrait) _bottomBarRt.pivot = new Vector2(.5f,0);
                void Shortcut(RectTransform button,float x,float width)
                {
                    if(button==_settingsShortcut)
                        button.GetComponentInChildren<Text>().text=English && isPortrait?"Prefs":T("prefs");
                    button.SetParent(isPortrait?_normalHudGroup.transform:_bottomBarRt,false);
                    button.anchorMin=button.anchorMax=button.pivot=isPortrait?Vector2.one:new Vector2(.5f,.5f);
                    if (!isPortrait) return;
                    button.sizeDelta=new Vector2(width,46);
                    button.anchoredPosition=new Vector2(x,-6);
                    bool gear=button==_settingsShortcut;
                    button.Find("Icon").gameObject.SetActive(gear);
                    button.GetComponentInChildren<Text>().rectTransform.offsetMin=new Vector2(gear?33:4,2);
                }
                if (_settingsShortcut!=null)
                {
                    Shortcut(_guideShortcut,-92,64);
                    Shortcut(_settingsShortcut,-5,84);
                }
                var layout = _bottomBarRt.GetComponent<HorizontalLayoutGroup>();
                float width = layout.padding.horizontal + (_bottomBarRt.childCount-1)*layout.spacing;
                foreach (Transform item in _bottomBarRt)
                {
                    item.Find("Icon").gameObject.SetActive(!isPortrait);
                    var label = item.GetComponentInChildren<Text>();
                    label.rectTransform.offsetMin = new Vector2(isPortrait ? 3 : 34,3);
                    var le = item.GetComponent<LayoutElement>();
                    le.preferredWidth = Mathf.Ceil(label.preferredWidth) + (isPortrait ? 14 : 48);
                    width += le.preferredWidth;
                }
                _bottomBarRt.sizeDelta = isPortrait ? new Vector2(-20,54) : new Vector2(Mathf.Min(width,1032),60);
            }

            if (_inspectorRt != null)
            {
                _inspectorRt.anchoredPosition = isPortrait ? new Vector2(-10f, 72f) : new Vector2(-12f, 80f);
                _inspectorRt.sizeDelta = isPortrait ? new Vector2(350f, 326f) : new Vector2(340f, 310f);
            }

            if (_buildDrawerRt != null)
            {
                _buildDrawerRt.anchoredPosition = isPortrait ? new Vector2(10f, 72f) : new Vector2(12f, 74f);
                _buildDrawerRt.sizeDelta = isPortrait ? new Vector2(680f, 340f) : new Vector2(540f, 340f);
            }
        }

        private void BuildTopBar()
        {
            _summaryKey = default;
            _conditionsKey = (-1,-1);
            Array.Fill(_stockCounts,-1);
            var bar = CreatePanel(_normalHudGroup.transform, "TopBar", new Color(0.11f, 0.15f, 0.21f, 0.90f));
            _topBarRt = bar.GetComponent<RectTransform>();
            _topBarRt.anchorMin = new Vector2(0f, 1f);
            _topBarRt.anchorMax = new Vector2(1f, 1f);
            _topBarRt.pivot = new Vector2(0.5f, 1f);
            _topBarRt.sizeDelta = new Vector2(0f, 58f);

            var vlg = bar.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(10, 10, 4, 4);
            vlg.spacing = 2;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            var row1Go = new GameObject("TopRow1");
            row1Go.transform.SetParent(bar.transform, false);
            var hlg = row1Go.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 5;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            _topRow1 = row1Go.transform;

            _topSummaryText = CreateText(_topRow1, "Summary", "えび: 3/3 | 満足:85% | 1日目", 14, Color.white, 222);
            _topSummaryText.GetComponent<LayoutElement>().minWidth = 222f;
            _topSummaryText.font = VillageSkin.Display;
            Fit(_topSummaryText);

            _topResourcesText = CreateText(_topRow1, "Resources", "木:0 粉:0 水:0 晶:0", 14, new Color(0.96f, 0.92f, 0.72f), 260);
            var resLe = _topResourcesText.GetComponent<LayoutElement>();
            resLe.minWidth = 452f;
            resLe.flexibleWidth = 1f;
            _topResourcesText.text = "";
            var stockRow = _topResourcesText.gameObject.AddComponent<HorizontalLayoutGroup>();
            stockRow.childControlWidth = stockRow.childControlHeight = true;
            stockRow.spacing = 4;
            for (int pair=0;pair<4;pair++)
            {
                var cell = CreatePanel(_topResourcesText.transform, "StockRow", Color.white);
                cell.AddComponent<LayoutElement>().preferredWidth = 98;
                var stockButton = cell.AddComponent<VillageButton>();
                stockButton.targetGraphic = cell.GetComponent<Image>();
                stockButton.onClick.AddListener(() => ToggleModal(_resourceModal));
                for (int row=0;row<2;row++)
                {
                    int index=pair*2+row;
                    float y=row==0 ? 11 : -11;
                    var icon=Icon(cell.transform,_catalog.GetStaticSprite("res_"+StockIds[index]),17);
                    icon.anchoredPosition=new Vector2(13,y);
                    Color tint=row==0 ? new Color(.76f,.94f,1f) : new Color(1f,.90f,.60f);
                    var label=CreateText(cell.transform,StockIds[index],"@stock"+index,16,tint,34,22);
                    label.font=VillageSkin.Display;
                    label.rectTransform.anchorMin=label.rectTransform.anchorMax=label.rectTransform.pivot=new Vector2(0,.5f);
                    label.rectTransform.anchoredPosition=new Vector2(23,y);
                    Fit(label);
                    var amount=CreateText(cell.transform,"Quantity","",16,tint,35,22);
                    amount.font=VillageSkin.Display;
                    amount.alignment=TextAnchor.MiddleRight;
                    var r=amount.rectTransform;
                    r.anchorMin=new Vector2(0,.5f);
                    r.anchorMax=new Vector2(1,.5f);
                    r.offsetMin=new Vector2(57,y-11);
                    r.offsetMax=new Vector2(-5,y+11);
                    Fit(amount);
                    _stock[index]=amount;
                }
            }
            _conditions = CreateText(_topResourcesText.transform,"Village", "", 13, new Color(.70f,1f,.89f), 84);
            _conditions.alignment = TextAnchor.MiddleCenter;
            Fit(_conditions);

            _cycleSpeed = CreateButton(_topRow1, "", Color.blue, 80, () =>
            {
                _sim.SimSpeed = _sim.SimSpeed switch { 0 => 1, 1 => 2, 2 => 4, _ => 0 };
                RefreshTopBar();
            }).GetComponentInChildren<Text>();
            foreach (int rate in new[] { 0, 1, 2, 4 })
            {
                _speedButtons.Add(CreateButton(_topRow1, rate == 0 ? "停止" : rate+"x", Color.blue,
                    rate == 0 ? 44 : 36, () => { _sim.SimSpeed = rate; RefreshTopBar(); }));
            }
            CreateButton(_topRow1, "保存", new Color(0.25f, 0.42f, 0.62f), 46, () =>
            {
                bool ok = SaveManager.SaveAtomic(_sim);
                if (ok) GetComponent<GameBootstrap>()?.NotifyManualSaveConfirmed();
                ShowToast(ok ? "箱庭を保存しました" : "保存に失敗しました");
            });
            CreateButton(_topRow1, "読込", new Color(0.32f, 0.38f, 0.54f), 46, () =>
            {
                bool ok = SaveManager.TryLoadWithBackup(_sim, null, out bool usedBak, out string msg);
                if (ok)
                {
                    _renderer.RefreshAfterWorldReset();
                    _clearShownOnce = _sim.IsStageCleared;
                }
                ShowToast(ok ? (usedBak ? "バックアップから復元しました" : "セーブを読み込みました") : msg);
                RefreshAllUI();
            });
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
            if (_taskbar != null)
            {
                CreateButton(_topRow1, "常駐", new Color(0.24f, 0.48f, 0.58f), 48, () => _taskbar.ToggleTaskbarMode());
            }

#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            CreateButton(_topRow1, "開発", new Color(0.55f, 0.32f, 0.48f), 46, () =>
            {
                if (_devTools != null) _devTools.ToggleVisible();
            });
#endif

            var row2Go = new GameObject("TopRow2");
            row2Go.transform.SetParent(bar.transform, false);
            var hlg2 = row2Go.AddComponent<HorizontalLayoutGroup>();
            hlg2.spacing = 6;
            hlg2.childControlWidth = true;
            hlg2.childControlHeight = true;
            hlg2.childForceExpandWidth = true;
            row2Go.SetActive(false);
            _topRow2 = row2Go.transform;

            string statusMsg = _sim.GetNextColonyGoalSummary();
            Color statusColor = new Color(0.65f, 0.95f, 0.72f);

            if (!string.IsNullOrEmpty(statusMsg))
            {
                var pill = CreatePanel(_normalHudGroup.transform, "GoalPanel", new Color(0.10f, 0.14f, 0.20f, 0.78f));
                _statusPillRt = pill.GetComponent<RectTransform>();
                _statusPillRt.anchorMin = new Vector2(1f, 1f);
                _statusPillRt.anchorMax = new Vector2(1f, 1f);
                _statusPillRt.pivot = new Vector2(1f, 1f);
                _statusPillRt.anchoredPosition = new Vector2(-10f, -64f);
                _statusPillRt.sizeDelta = new Vector2(216f, 34f);

                var badge = CreateText(pill.transform, "Goal", statusMsg, 14, statusColor, 182, 22);
                var brt = badge.GetComponent<RectTransform>();
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = new Vector2(4f, 0f);
                brt.offsetMax = new Vector2(-4f, 0f);
                badge.alignment = TextAnchor.MiddleCenter;
            }
        }

        private static RectTransform Icon(Transform parent, Sprite sprite, float size)
        {
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            icon.transform.SetParent(parent, false);
            icon.raycastTarget = false;
            icon.preserveAspect = true;
            icon.sprite = sprite;
            var rt = icon.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0,.5f);
            rt.sizeDelta = new Vector2(size,size);
            rt.anchoredPosition = new Vector2(20,0);
            return rt;
        }

        private RectTransform _guideShortcut, _settingsShortcut;

        private void BuildBottomBar()
        {
            var bar = CreatePanel(_normalHudGroup.transform, "BottomBar", new Color(0.11f, 0.15f, 0.21f, 0.88f));
            _bottomBarRt = bar.GetComponent<RectTransform>();
            _bottomBarRt.anchorMin = new Vector2(0f, 0f);
            _bottomBarRt.anchorMax = new Vector2(0f, 0f);
            _bottomBarRt.pivot = new Vector2(0f, 0f);
            _bottomBarRt.anchoredPosition = new Vector2(12f, 12f);
            _bottomBarRt.sizeDelta = new Vector2(0,60f);

            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 6, 6);
            hlg.spacing = 6;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            CreateButton(bar.transform, "建築", new Color(0.76f, 0.44f, 0.22f), 84, () => {
                if (!_sim.CanBuild) { ShowToast(English?"Check Stock to unlock building.":"「在庫を見る」で建築を解放してください"); return; }
                ToggleModal(_buildDrawer);
            });
            CreateButton(bar.transform, "水路敷設", new Color(0.18f, 0.56f, 0.78f), 96, () =>
            {
                CloseAllModals();
                _gateMode = false;
                _cameraCtrl.EnterWaterwayMode(false);
                _waterwayBar.SetActive(true);
                RefreshWaterwayBarLabel();
                ShowToast("層切替で高架・地下貨物を選択できます");
            });
            CreateButton(bar.transform, "生産工場", new Color(0.82f, 0.32f, 0.38f), 96, () =>
            {
                OpenFactory();
            });
            CreateButton(bar.transform, "強化ツリー", new Color(0.56f, 0.38f, 0.72f), 102, () =>
            {
                RefreshUpgradeContent();
                ToggleModal(_upgradeModal);
            });
            CreateButton(bar.transform, "自動管理", new Color(0.28f, 0.52f, 0.58f), 96, () =>
            {
                RefreshAutomationContent();
                ToggleModal(_automationModal);
            });
            CreateButton(bar.transform, "えび一覧", new Color(0.24f, 0.52f, 0.44f), 92, () =>
            {
                RefreshShrimpList();
                ToggleModal(_shrimpListModal);
            });
            CreateButton(bar.transform, "かわら版", new Color(0.51f, 0.35f, 0.19f), 84, ShowNewspaper);
            _guideShortcut=(RectTransform)CreateButton(bar.transform, "ガイド", new Color(0.32f, 0.38f, 0.46f), 78, () =>
            {
                RefreshHelpModal();
                ToggleModal(_helpModal);
            }).transform;
            _settingsShortcut=(RectTransform)CreateButton(bar.transform, "@prefs", new Color(.25f,.46f,.64f),78, () => OpenSettings()).transform;
            string[] icons = { "bldg_house", "tile_waterway_mask_05", "bldg_factory", "res_life_crystal",
                "bldg_waterwheel", null, "bldg_decor_lantern", "fx_bubble", "ui_gear" };
            for (int i=0; i<icons.Length; i++)
            {
                var item = bar.transform.GetChild(i);
                var label = item.GetComponentInChildren<Text>();
                var sprite = icons[i] == null ? _catalog.GetShrimpFrame("ebifly", IsoDirection.SE, ShrimpMotion.Idle, 0) :
                    _catalog.GetStaticSprite(icons[i]);
                Icon(item,sprite,30);
                label.rectTransform.offsetMin = new Vector2(34,3);
            }
        }

        public void ShowNewspaper()
        {
            if (_newspaper == null || (_taskbar != null && _taskbar.IsTaskbarMode)) return;
            CloseAllModals();
            _newsText.text = _sim.Newspaper();
            _newspaper.SetActive(true);
        }

        private void BuildWaterwayBar()
        {
            _waterwayBar = CreatePanel(_normalHudGroup.transform, "WaterwayBar", new Color(0.11f, 0.19f, 0.28f, 0.94f));
            var rt = _waterwayBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 76f);
            rt.sizeDelta = new Vector2(700f, 54f);

            var hlg = _waterwayBar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 6, 6);
            hlg.spacing = 6;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;

            _waterwayModeLabel = CreateText(_waterwayBar.transform, "Label", "地上水路: 敷設モード", 14, Color.white, 175);
            CreateButton(_waterwayBar.transform, "層切替", new Color(0.23f, 0.5f, 0.58f), 65, () =>
            {
                if (!_sim.IsStageCleared) { ShowToast("ステージクリアで高架と地下貨物が解放されます"); return; }
                _cameraCtrl.SelectedLayer = _cameraCtrl.SelectedLayer == WaterwayLayer.Surface ? WaterwayLayer.Elevated :
                    _cameraCtrl.SelectedLayer == WaterwayLayer.Elevated ? WaterwayLayer.Underground : WaterwayLayer.Surface;
                ShowToast(_cameraCtrl.SelectedLayer == WaterwayLayer.Elevated ? "高架（空色）水面を越え、移動速度1.35倍" :
                    _cameraCtrl.SelectedLayer == WaterwayLayer.Underground ? "地下（紫）荷物を持つえび専用、移動速度1.8倍" : "地上水路　遠征港と海岸をつなげます");
                RefreshWaterwayBarLabel();
            });
            CreateButton(_waterwayBar.transform, "水門", new Color(0.55f, 0.41f, 0.24f), 52, () =>
            {
                if (!_sim.IsStageCleared) { ShowToast("ステージクリアで水門が解放されます"); return; }
                _gateMode = !_gateMode;
                RefreshWaterwayBarLabel();
            });
            CreateButton(_waterwayBar.transform, "敷設", new Color(0.20f, 0.58f, 0.80f), 68, () =>
            {
                _gateMode = false;
                _cameraCtrl.EnterWaterwayMode(false);
                RefreshWaterwayBarLabel();
            });
            CreateButton(_waterwayBar.transform, "撤去", new Color(0.68f, 0.34f, 0.28f), 68, () =>
            {
                _gateMode = false;
                _cameraCtrl.EnterWaterwayMode(true);
                RefreshWaterwayBarLabel();
            });
            CreateButton(_waterwayBar.transform, "水流", new Color(0.28f, 0.54f, 0.58f), 52, () =>
            {
                _waterwayFlowDirIdx = (_waterwayFlowDirIdx + 1) % 5;
                _gateMode = false;
                _cameraCtrl.EnterWaterwayMode(false);
                string[] labels = { "なし", "東→", "南↓", "西←", "北↑" };
                ShowToast($"水路の水流方向: {labels[_waterwayFlowDirIdx]}");
                RefreshWaterwayBarLabel();
            });
            CreateButton(_waterwayBar.transform, "渋滞色", new Color(0.36f, 0.44f, 0.56f), 74, () =>
            {
                _renderer.ShowWaterwayCongestion = !_renderer.ShowWaterwayCongestion;
                ShowToast(_renderer.ShowWaterwayCongestion ? "水路渋滞表示: ON" : "水路渋滞表示: OFF");
            });
            CreateButton(_waterwayBar.transform, "閉じる", new Color(0.36f, 0.36f, 0.40f), 72, () =>
            {
                _cameraCtrl.ExitWaterwayMode();
                _waterwayBar.SetActive(false);
            });
            _waterwayBar.SetActive(false);
        }

        private void RefreshWaterwayBarLabel()
        {
            if (_waterwayModeLabel == null) return;
            _cameraCtrl.GateMode = _gateMode;
            _cameraCtrl.UpdateWaterwayPreviewVisual();
            _renderer.ShowWaterwayLayer(_cameraCtrl.SelectedLayer);
            string[] flowTags = { "", "[流:東]", "[流:南]", "[流:西]", "[流:北]" };
            string layer = _cameraCtrl.SelectedLayer == WaterwayLayer.Surface ? "地上" :
                _cameraCtrl.SelectedLayer == WaterwayLayer.Elevated ? "高架" : "地下貨物";
            _waterwayModeLabel.text = _gateMode ? $"{layer} 水門± (石2)" :
                _cameraCtrl.IsWaterwayRemoveMode ? $"{layer} 撤去" :
                $"{layer}{flowTags[_waterwayFlowDirIdx]} 木{_sim.WaterwayCost(_cameraCtrl.SelectedLayer)}";
        }

        private void BuildAutomationModal()
        {
            _automationModal = CreateCenteredModal("AutomationModal", "自律役割（指揮官・交通・まま）と手動介入切替", 660f, 470f, out Transform body);
            _policies=new AutomationPanel(CreateScrollArea(body, Vector2.zero, Vector2.zero),_sim,_renderer,msg=>ShowToast(msg));
            _automationModal.SetActive(false);
        }

        private void RefreshAutomationContent() => _policies?.Refresh();

        private void BuildClearModal()
        {
            _clearModal = CreateCenteredModal("StageClearModal", "🎉 Stage 1「ころも水郷の村」クリア！", 540f, 300f, out Transform body);
            _clearBodyText = CreateText(body, "ClearBody", "", 15, Color.white, 500, 170);
            _clearBodyText.alignment = TextAnchor.UpperLeft;
            var btn = CreateButton(body, "このまま箱庭を続けて遊ぶ", new Color(0.24f, 0.58f, 0.38f), 260, () => _clearModal.SetActive(false), 40f);
            var brt = btn.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0f);
            brt.anchorMax = new Vector2(0.5f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = new Vector2(0f, 10f);
            _clearModal.SetActive(false);
        }

        private void ShowStageClearModal()
        {
            if (_clearModal == null) return;
            _clearBodyText.text =
                $"えびたちが水郷の村で元気に暮らせるようになりました！\n\n" +
                $"・到達人口: {_sim.Shrimp.Count}体（目標 {_sim.CurrentStage.clearTargetPopulation}体）\n" +
                $"・平均満足度: {_sim.AverageSatisfaction:F1}%（目標 {_sim.CurrentStage.clearTargetSatisfaction:F0}%）\n" +
                $"・経過日数: {_sim.DisplayDays}日（{_sim.ClearedAtSimSeconds:F0}秒）\n" +
                $"高架・地下貨物水路と水門を解放！ 水路敷設から層を切り替えられます。";
            _clearModal.SetActive(true);
        }

        private void SelectResident(int id)
        {
            _cameraCtrl.SetFollowShrimp(id);
            _renderer.SelectedBuildingId = -1;
            _renderer.SelectedShrimpId = id;
            _dock.Focus(id);
            RefreshTopBar();
        }

        private void BuildTaskbarMiniHud()
        {
            _taskbarMiniHud = new GameObject("TaskbarMiniHud");
            _taskbarMiniHud.transform.SetParent(_safeAreaRoot, false);
            var rootRt = _taskbarMiniHud.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            _dock = new DockVillage(rootRt, _sim, _catalog, SelectResident);
            var topTicker = CreatePanel(_taskbarMiniHud.transform, "TaskbarTicker", new Color(0.08f, 0.13f, 0.19f, 0.86f));
            var trt = topTicker.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.sizeDelta = new Vector2(0f, 28f);
            var tickHlg = topTicker.AddComponent<HorizontalLayoutGroup>();
            tickHlg.padding = new RectOffset(8, 8, 2, 2);
            tickHlg.childControlWidth = true;
            tickHlg.childControlHeight = true;
            _taskbarHighlightText = CreateText(topTicker.transform, "HighlightTxt", "季節:春 | 仲良し:0組", 12, new Color(1f, 0.94f, 0.68f), 400, 20f);
            _taskbarHighlightText.font = VillageSkin.Display;
            _taskbarHighlightText.fontSize = 14;
            _taskbarHighlightText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _taskbarHighlightText.verticalOverflow = VerticalWrapMode.Truncate;
            _taskbarHighlightText.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var bottomBar = CreatePanel(_taskbarMiniHud.transform, "TaskbarBar", new Color(0.08f, 0.13f, 0.19f, 0.90f));
            var rt = bottomBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(0f, 36f);

            var hlg = bottomBar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 3, 3);
            hlg.spacing = 4;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            _taskbarMiniText = CreateText(bottomBar.transform, "MiniTxt", "3体 満85% 木24 3/20 1x", 12, Color.white, 190, 28f);
            _taskbarMiniText.font = VillageSkin.Display;
            _taskbarMiniText.resizeTextForBestFit = true;
            _taskbarMiniText.resizeTextMinSize = 12;
            _taskbarMiniText.resizeTextMaxSize = 16;
            _taskbarMiniText.alignment = TextAnchor.MiddleCenter;
            _taskbarMiniText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _taskbarMiniText.verticalOverflow = VerticalWrapMode.Truncate;
            _taskbarMiniText.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var btnSpot = CreateButton(bottomBar.transform, "注目", new Color(0.46f, 0.36f, 0.22f), 46, () =>
            {
                int nextId = _sim.PickNextSpotlightShrimpId(_cameraCtrl.FollowShrimpId);
                if (nextId >= 0)
                {
                    SelectResident(nextId);
                }
            }, 28f);
            btnSpot.GetComponentInChildren<Text>().fontSize = 12;

            var btnSpeed = CreateButton(bottomBar.transform, "1x/4x", new Color(0.22f, 0.44f, 0.34f), 50, () =>
            {
                _sim.SimSpeed = _sim.SimSpeed >= 3.5f ? 1f : 4f;
                RefreshTopBar();
            }, 28f);
            btnSpeed.GetComponentInChildren<Text>().fontSize = 12;

            var btnAuto = CreateButton(bottomBar.transform, "自動", new Color(0.28f, 0.50f, 0.62f), 70, () =>
            {
                bool next = !(_sim.Policy.AllowAutoBuild && _sim.Policy.AllowAutoWaterway && _sim.Policy.AllowAutoProduce);
                _sim.Policy.AllowAutoBuild = next;
                _sim.Policy.AllowAutoWaterway = next;
                _sim.Policy.AllowAutoProduce = next;
                RefreshTopBar();
            }, 28f);
            _autoLabel = btnAuto.GetComponentInChildren<Text>();
            _autoLabel.fontSize = 12;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            CreateButton(bottomBar.transform, "幅", new Color(0.2f,.4f,.55f), 38,
                () => _taskbar.CycleDockSize(), 28f);
#endif

            var btnNormal = CreateButton(bottomBar.transform, "通常", new Color(0.58f, 0.34f, 0.42f), 60, () =>
            {
                if (_taskbar != null) _taskbar.SetTaskbarMode(false, applyOsWindowChange: true);
            }, 28f);
            btnNormal.GetComponentInChildren<Text>().fontSize = 12;
            _taskbarMiniHud.SetActive(false);
        }

        private void BuildBuildDrawer()
        {
            _buildDrawer = CreatePanel(_safeAreaRoot, "BuildDrawer", new Color(0.12f, 0.16f, 0.22f, 0.94f));
            _buildDrawerRt = _buildDrawer.GetComponent<RectTransform>();
            var rt = _buildDrawerRt;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(12f, 76f);
            rt.sizeDelta = new Vector2(540f, 340f);

            var header = CreateText(_buildDrawer.transform, "Title", "建築メニュー（施設を選んでマップ上に配置）", 16, Color.white, 500);
            var hrt = header.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0f, 1f);
            hrt.anchorMax = new Vector2(1f, 1f);
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.anchoredPosition = new Vector2(0f, -8f);
            hrt.sizeDelta = new Vector2(-24f, 28f);

            var content = CreateScrollArea(_buildDrawer.transform, new Vector2(10f, 10f), new Vector2(-10f, -40f));
            foreach (var def in _sim.Config.BuildingOrder)
            {
                string costStr = FormatCost(def.buildCost);
                string label = $"{SiteName(def)} ({def.width}x{def.height})  [{costStr}]\n{BuildingHelp(def)}";
                var bDef = def;
                var btn = CreateButton(content, label, new Color(0.22f, 0.28f, 0.36f), 490, () =>
                {
                    CloseAllModals();
                    _cameraCtrl.EnterBuildMode(bDef.id);
                    _buildConfirmBar.SetActive(true);
                    RefreshBuildConfirmLabel();
                    ShowToast(English?"Choose a tile and confirm.":$"{bDef.name}の配置位置をタップして確定してください");
                }, 96f);
                Icon(btn.transform, _catalog.GetStaticSprite(def.assetId), 54).anchoredPosition = new Vector2(36,0);
                var t = btn.GetComponentInChildren<Text>();
                _buildDescriptions.Add((t,def));
                t.rectTransform.offsetMin = new Vector2(72,4);
                t.rectTransform.offsetMax = new Vector2(-12,-4);
                t.alignment = TextAnchor.MiddleLeft;
                t.font = UIFontHelper.GetJapaneseFont();
                t.fontSize = 16;
            }
            _buildDrawer.SetActive(false);
        }

        private void BuildBuildConfirmBar()
        {
            _buildConfirmBar = CreatePanel(_safeAreaRoot, "BuildConfirmBar", new Color(0.14f, 0.19f, 0.26f, 0.94f));
            var rt = _buildConfirmBar.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 80f);
            rt.sizeDelta = new Vector2(460f, 58f);

            var hlg = _buildConfirmBar.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 6, 6);
            hlg.spacing = 8;
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;

            _buildConfirmLabel = CreateText(_buildConfirmBar.transform, "Label", "配置位置: (32, 32)", 14, Color.white, 220);
            Fit(_buildConfirmLabel);
            CreateButton(_buildConfirmBar.transform, "確定", new Color(0.22f, 0.62f, 0.34f), 100, () =>
            {
                if (!_cameraCtrl.IsBuildMode) return;
                if (_cameraCtrl.IsRelocateMode)
                {
                    int bid = _cameraCtrl.ActiveRelocateBuildingId;
                    if (_sim.TryRelocateBuilding(bid, _cameraCtrl.PreviewTile.x, _cameraCtrl.PreviewTile.y, out string rErr))
                    {
                        var relocB = _sim.GetBuilding(bid);
                        string bName = relocB != null && _sim.Config.Buildings.TryGetValue(relocB.DefId, out var rDef) ? rDef.name : "施設";
                        ShowToast($"{bName} を ({_cameraCtrl.PreviewTile.x},{_cameraCtrl.PreviewTile.y}) へ移設しました");
                        _cameraCtrl.ExitBuildMode();
                        _buildConfirmBar.SetActive(false);
                        _renderer.SelectedBuildingId = bid;
                        RefreshInspector();
                    }
                    else
                    {
                        ShowToast(rErr);
                    }
                    return;
                }
                if (_sim.TryPlacePlannedBuilding(
                        _cameraCtrl.ActiveBuildDefId,
                        _cameraCtrl.PreviewTile.x,
                        _cameraCtrl.PreviewTile.y,
                        out var created,
                        out string err))
                {
                    var def = _sim.Config.Buildings[created.DefId];
                    ShowToast(English?"Building planned. Shrimp will deliver the materials.":$"{def.name}を建築予定にしました（えびが資材を運びます）");
                    _cameraCtrl.ExitBuildMode();
                    _buildConfirmBar.SetActive(false);
                    _renderer.SelectedBuildingId = created.InstanceId;
                    RefreshInspector();
                }
                else
                {
                    ShowToast(err);
                }
            });
            CreateButton(_buildConfirmBar.transform, "キャンセル", new Color(0.62f, 0.28f, 0.28f), 100, () =>
            {
                _cameraCtrl.ExitBuildMode();
                _buildConfirmBar.SetActive(false);
            });
            _buildConfirmBar.SetActive(false);
        }

        private void BuildFactoryModal()
        {
            _factoryModal = CreateCenteredModal("FactoryModal", "えび生産工場 — 新たなえびを生産", 696f, 448f, out Transform body);
            ((RectTransform)_factoryModal.transform).anchoredPosition = new Vector2(0,7);
            _factoryQueueText = CreateText(body, "Queue", "生産予約: なし", 14, new Color(0.85f, 0.95f, 1f), 600, 26);
            var qrt = _factoryQueueText.GetComponent<RectTransform>();
            qrt.anchorMin = new Vector2(0f, 1f);
            qrt.anchorMax = new Vector2(1f, 1f);
            qrt.pivot = new Vector2(0f, 1f);
            qrt.anchoredPosition = new Vector2(0f, 0f);

            var capBg = CreatePanel(body, "PopCapBreakdownBg", new Color(0.14f, 0.19f, 0.27f, 0.95f));
            var cbrt = capBg.GetComponent<RectTransform>();
            cbrt.anchorMin = new Vector2(0f, 1f);
            cbrt.anchorMax = new Vector2(1f, 1f);
            cbrt.pivot = new Vector2(0f, 1f);
            cbrt.anchoredPosition = new Vector2(0f, -28f);
            cbrt.sizeDelta = new Vector2(0f, _sim.StandardGrowth ? 62f : 124f);

            _factoryCapBreakdownText = CreateText(capBg.transform, "PopCapBreakdown", "", 12, new Color(0.88f, 0.96f, 0.85f), 592, 86);
            _factoryCapBreakdownText.alignment = TextAnchor.UpperLeft;
            var fcbRt = _factoryCapBreakdownText.GetComponent<RectTransform>();
            fcbRt.anchorMin = Vector2.zero;
            fcbRt.anchorMax = Vector2.one;
            fcbRt.offsetMin = new Vector2(8f, 4f);
            fcbRt.offsetMax = new Vector2(-8f, -4f);

            _factoryContent = CreateScrollArea(body, new Vector2(0f, 0f), new Vector2(0f, _sim.StandardGrowth ? -96f : -158f));
            _factoryModal.SetActive(false);
        }

        private RectTransform _launch;
        private Text _voyagePlan;

        private void BuildExpeditionModal()
        {
            _expeditionModal = CreateCenteredModal("ExpeditionModal", "@expeditionTitle", 680f, 500f, out Transform body);
            _expeditionSummaryText = CreateText(body, "ExpSummary", "", 13, new Color(0.84f, 0.96f, 1f), 640, 38);
            _expeditionSummaryText.alignment = TextAnchor.UpperLeft;
            var srt = _expeditionSummaryText.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 1f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(0f, 1f);
            srt.anchoredPosition = new Vector2(0f, 0f);

            srt.sizeDelta = new Vector2(0, 40);
            _expeditionContent = CreateScrollArea(body, new Vector2(0, 50), new Vector2(0, -44));
            _voyagePlan = CreateText(body, "VoyagePlan", "", 16, Color.white, 455, 42);
            _voyagePlan.rectTransform.anchorMin = _voyagePlan.rectTransform.anchorMax =
                _voyagePlan.rectTransform.pivot = Vector2.zero;
            _voyagePlan.rectTransform.anchoredPosition = Vector2.zero;
            Fit(_voyagePlan);
            var launch = CreateButton(body, "遠征出発！", new Color(0.20f, 0.66f, 0.42f), 168, () =>
            {
                if (_expSelectedShrimpId < 0)
                {
                    ShowToast(English?"Choose an available Explorer or Carrier.":"出発できる遠征えび（探検えび・運搬えび）が待機していません。");
                    return;
                }
                if (_sim.Expeditions.TryDispatchExpedition(_sim, _expSelectedShrimpId, _expSelectedDir, _expSelectedScale, _expSelectedFocus, _expAutoRedispatch, out string exErr))
                {
                    ShowToast(English?"Sailing to "+T("route."+_expSelectedDir):$"遠征隊が「{ExpeditionSystem.GetDirectionLabel(_expSelectedDir)}」へ出発！");
                    RefreshExpeditionModal(true);
                    RefreshInspector();
                }
                else
                {
                    ShowToast(English?"Check the crew, harbor and canal connection.":exErr);
                }
            }, 42f);
            _launch = (RectTransform)launch.transform;
            _launch.anchorMin = _launch.anchorMax = _launch.pivot = Vector2.right;
            _launch.anchoredPosition = Vector2.zero;
            _expeditionModal.SetActive(false);
        }

        private void RefreshExpeditionModal(bool rebuildControls = true)
        {
            if (_sim == null || _expeditionSummaryText == null || _expeditionContent == null) return;

            _sim.WaterFlow.RefreshTopologyIfNeeded(_sim);
            int expCount = _sim.Expeditions.ActiveExpeditions.Count;
            int histCount = _sim.Expeditions.History.Count;
            int stamp = (expCount * 1009) ^ (histCount * 97) ^ (_sim.WaterFlow.ConnectedEdges.Count * 13);
            if (!rebuildControls && stamp == _lastExpStateStamp)
            {
                UpdateExpeditionSummaryText();
                return;
            }
            _lastExpStateStamp = stamp;

            for (int i = _expeditionContent.childCount - 1; i >= 0; i--)
                Destroy(_expeditionContent.GetChild(i).gameObject);

            // 1. Shrimp Selector
            CreateText(_expeditionContent, "HdrShrimp", "【1. 担当えびを選択（待機中の探検えび・運搬えび）】", 13, new Color(1f, 0.92f, 0.62f), 620, 22);
            GameObject shrimpRow = null;
            ShrimpAgent firstReady = null;
            bool selectedValid = false;
            for (int i = 0; i < _sim.Shrimp.Count; i++)
            {
                var sh = _sim.Shrimp[i];
                if (!_sim.Config.Species.TryGetValue(sh.SpeciesId, out var spd) || !spd.canExpedition) continue;
                bool busy = sh.IsImmobilized || sh.ActivityState == ShrimpActivityState.OnExpedition || _sim.Expeditions.IsShrimpOnExpedition(sh.Id);
                if (!busy && firstReady == null) firstReady = sh;
                if (sh.Id == _expSelectedShrimpId && !busy) selectedValid = true;
            }
            if (!selectedValid) _expSelectedShrimpId = firstReady != null ? firstReady.Id : -1;
            UpdateExpeditionSummaryText();

            int shownExpShrimp = 0;
            for (int i = 0; i < _sim.Shrimp.Count; i++)
            {
                var sh = _sim.Shrimp[i];
                if (!_sim.Config.Species.TryGetValue(sh.SpeciesId, out var spd) || !spd.canExpedition) continue;
                if (shownExpShrimp%4==0) shrimpRow=CreateWrapHorizontalRow(_expeditionContent,"ShrimpRow",36f);
                shownExpShrimp++;
                bool busy = sh.IsImmobilized || sh.ActivityState == ShrimpActivityState.OnExpedition || _sim.Expeditions.IsShrimpOnExpedition(sh.Id);
                bool sel = sh.Id == _expSelectedShrimpId;
                Color bg = busy ? new Color(0.24f, 0.24f, 0.28f) : (sel ? new Color(0.24f, 0.60f, 0.42f) : new Color(0.22f, 0.30f, 0.42f));
                string tag = English ? (busy ? " (busy)" : "") : busy ? (sh.ActivityState == ShrimpActivityState.OnExpedition ? "[遠征中]" : "[休養]") : "";
                int capturedId = sh.Id;
                CreateButton(shrimpRow.transform, $"{ResidentName(sh)}{tag}", bg, 145, () =>
                {
                    if (busy) { ShowToast(English?"This shrimp is unavailable.":$"{sh.Name}は現在出発できません。"); return; }
                    _expSelectedShrimpId = capturedId;
                    RefreshExpeditionModal(true);
                }, 32f);
            }
            if (shownExpShrimp == 0)
                CreateText(_expeditionContent, "NoExpShrimp", "・工場で「探検えび」または「運搬えび」を生産してください。", 12, new Color(1f, 0.72f, 0.62f), 620, 22);

            // 2. Destination Selector (8 compass routes)
            CreateText(_expeditionContent, "HdrDir", "【2. 遠征先を選択（遠征港→海岸端へ水路を連続接続すると開通）】", 13, new Color(1f, 0.92f, 0.62f), 620, 22);
            var dirRow1 = CreateWrapHorizontalRow(_expeditionContent, "DirRow1", 34f);
            var dirRow2 = CreateWrapHorizontalRow(_expeditionContent, "DirRow2", 34f);
            ExpeditionDirection[] dirs = (ExpeditionDirection[])Enum.GetValues(typeof(ExpeditionDirection));
            for (int i = 0; i < dirs.Length; i++)
            {
                var d = dirs[i];
                bool open = _sim.WaterFlow.ConnectedEdges.Contains(d);
                bool sel = d == _expSelectedDir;
                Color bg = sel ? (open ? new Color(0.22f, 0.58f, 0.68f) : new Color(0.45f, 0.34f, 0.34f))
                               : (open ? new Color(0.20f, 0.36f, 0.42f) : new Color(0.20f, 0.20f, 0.24f));
                string mark = open ? "○" : "×";
                var capturedDir = d;
                var parentRow = i < 4 ? dirRow1.transform : dirRow2.transform;
                CreateButton(parentRow, $"{mark}{T("route."+d)}", bg, 152, () =>
                {
                    _expSelectedDir = capturedDir;
                    RefreshExpeditionModal(true);
                }, 30f);
            }
            string thawStr = (_expSelectedDir == ExpeditionDirection.North && _sim.WaterFlow.IsNorthRouteThawed) ? " ★温水融雪ボーナス適用！" : "";
            CreateText(_expeditionContent, "DirReward", English?$"{ResourceName(ExpeditionSystem.Specialty(_expSelectedDir))} • {T("reward."+_expSelectedDir)}{(thawStr.Length>0?" • Thaw bonus":"")}":$"選択航路の特産: {ResourceName(ExpeditionSystem.Specialty(_expSelectedDir))}・{ExpeditionSystem.GetDirectionRewardSummary(_expSelectedDir)}{thawStr}", 12, new Color(0.80f, 0.94f, 1f), 620, 20);

            // 3. Scale + Focus + AutoRedispatch + Dispatch button
            CreateText(_expeditionContent, "HdrOpt", "【3. 遠征規模・希望資源・自動再出発】", 13, new Color(1f, 0.92f, 0.62f), 620, 22);
            var scaleRow = CreateWrapHorizontalRow(_expeditionContent, "ScaleRow", 34f);
            ExpeditionScale[] scales = { ExpeditionScale.Short, ExpeditionScale.Medium, ExpeditionScale.Long };
            for (int i = 0; i < scales.Length; i++)
            {
                var sc = scales[i];
                bool sel = sc == _expSelectedScale;
                CreateButton(scaleRow.transform, English?$"{sc} {ExpeditionSystem.TravelSeconds(sc,_sim.Upgrades.GetModifiers(_sim.GetShrimp(_expSelectedShrimpId)?.SpeciesId))/60:0.#} min":ExpeditionSystem.GetScaleLabel(sc, _sim.Upgrades.GetModifiers(_sim.GetShrimp(_expSelectedShrimpId)?.SpeciesId)), sel ? new Color(0.24f, 0.58f, 0.40f) : new Color(0.22f, 0.28f, 0.36f), 140, () =>
                {
                    _expSelectedScale = sc;
                    RefreshExpeditionModal(true);
                }, 30f);
            }
            CreateButton(scaleRow.transform, English?(_expAutoRedispatch?"Repeat ON":"Repeat OFF"):_expAutoRedispatch ? "自動再出発:ON" : "自動再出発:OFF", _expAutoRedispatch ? new Color(0.68f, 0.46f, 0.18f) : new Color(0.28f, 0.28f, 0.32f), 155, () =>
            {
                _expAutoRedispatch = !_expAutoRedispatch;
                if (_expAutoRedispatch && _sim.StandardGrowth)
                    ShowToast(English?string.Format(T("eLimit"),ExpeditionSystem.SpecialtyReserve):$"特産品が{ExpeditionSystem.SpecialtyReserve}個以上になると自動再出発を終了します");
                RefreshExpeditionModal(true);
            }, 30f);

            var focusRow = CreateWrapHorizontalRow(_expeditionContent, "FocusRow", 36f);
            string[] focuses = { "auto", "lumber", "food", "water", "crystal" };
            for (int i = 0; i < focuses.Length; i++)
            {
                string fc = focuses[i];
                bool sel = fc == _expSelectedFocus;
                CreateButton(focusRow.transform, T("focus."+fc), sel ? new Color(0.26f, 0.52f, 0.68f) : new Color(0.20f, 0.26f, 0.34f), 98, () =>
                {
                    _expSelectedFocus = fc;
                    RefreshExpeditionModal(true);
                }, 30f);
            }

            // 4. Active expeditions
            CreateText(_expeditionContent, "HdrActive", English?$"At sea ({_sim.Expeditions.ActiveExpeditions.Count})":$"【進行中の遠征 ({_sim.Expeditions.ActiveExpeditions.Count})】", 13, new Color(0.75f, 0.94f, 1f), 620, 22);
            if (_sim.Expeditions.ActiveExpeditions.Count == 0)
            {
                CreateText(_expeditionContent, "NoneActive", "・現在進行中の遠征はありません。", 12, Color.gray, 620, 20);
            }
            else
            {
                for (int i = 0; i < _sim.Expeditions.ActiveExpeditions.Count; i++)
                {
                    var ex = _sim.Expeditions.ActiveExpeditions[i];
                    var sh = _sim.GetShrimp(ex.ShrimpId);
                    string sName = sh != null ? ResidentName(sh) : $"#{ex.ShrimpId}";
                    float pct = Mathf.Clamp01(ex.ElapsedSec / Mathf.Max(1f, ex.DurationSec)) * 100f;
                    var row = CreateWrapHorizontalRow(_expeditionContent, $"ActExp_{ex.ExpeditionId}", 32f);
                    CreateText(row.transform, "Txt", $"・{sName} → {T("route."+(ExpeditionDirection)ex.Direction)} ({pct:F0}%) [{T("focus."+ex.ResourceFocus)}]", 12, Color.white, 475, 28);
                    var capturedEx = ex;
                    CreateButton(row.transform, English?(ex.AutoRedispatch?"Repeat ON":"Repeat OFF"):ex.AutoRedispatch ? "連続:ON" : "連続:OFF", ex.AutoRedispatch ? new Color(0.68f, 0.46f, 0.18f) : new Color(0.28f, 0.28f, 0.34f), 110, () =>
                    {
                        capturedEx.AutoRedispatch = !capturedEx.AutoRedispatch;
                        RefreshExpeditionModal(true);
                    }, 26f);
                }
            }

            // 5. Recent History
            CreateText(_expeditionContent, "HdrHist", English?$"Log • {_sim.Expeditions.CompletedExpeditionsCount} returned":$"【最近の遠征履歴 (完了 {_sim.Expeditions.CompletedExpeditionsCount}回)】", 13, new Color(0.78f, 0.96f, 0.80f), 620, 22);
            if (_sim.Expeditions.History.Count == 0)
            {
                CreateText(_expeditionContent, "NoneHist", "・まだ遠征帰還の記録はありません。", 12, Color.gray, 620, 20);
            }
            else
            {
                for (int i = _sim.Expeditions.History.Count - 1; i >= Mathf.Max(0, _sim.Expeditions.History.Count - 6); i--)
                    CreateText(_expeditionContent, $"Hist_{i}", VoyageRecord(_sim.Expeditions.History[i]), 12, new Color(0.88f, 0.95f, 0.90f), 620, 48);
            }
        }

        private void UpdateExpeditionSummaryText()
        {
            if (_expeditionSummaryText == null || _sim == null) return;
            var crew = _sim.GetShrimp(_expSelectedShrimpId);
            float minutes = ExpeditionSystem.TravelSeconds(_expSelectedScale, _sim.Upgrades.GetModifiers(crew?.SpeciesId)) / 60f;
            _voyagePlan.text = $"{T("route."+_expSelectedDir)}   •   {minutes:0.#} {(English ? "min" : "分")}   •   {T("focus."+_expSelectedFocus)}";
            _expeditionSummaryText.text=string.Format(T("eCount"),_sim.WaterFlow.ConnectedEdges.Count,
                _sim.Expeditions.ActiveExpeditions.Count,_sim.Expeditions.CompletedExpeditionsCount)+"\n"+
                string.Format(T("eLimit"),ExpeditionSystem.SpecialtyReserve);
        }

        private static GameObject CreateWrapHorizontalRow(Transform parent, string name, float height)
        {
            var row = CreatePanel(parent, name, new Color(0.15f, 0.20f, 0.28f, 0.85f));
            var le = row.AddComponent<LayoutElement>();
            ((RectTransform)row.transform).sizeDelta = new Vector2(0, height+6);
            le.minHeight = le.preferredHeight = height+6;
            le.flexibleHeight = 0;
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 3, 3);
            hlg.spacing = 6;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandHeight=false;
            return row;
        }

        private bool _showInvitations;
        private bool OfferInvitation => _sim != null && _sim.StandardGrowth &&
            _sim.Shrimp.Count + _sim.Factory.Queue.Count >= _sim.GetCurrentSoftPopCap() &&
            _sim.Shrimp.Count + _sim.Factory.Queue.Count < 100;

        private readonly List<Action> _refreshRecipes = new List<Action>();

        private void RefreshFactoryContent()
        {
            if (_factoryContent == null) return;
            bool invite = _showInvitations = OfferInvitation;
            for (int i = _factoryContent.childCount - 1; i >= 0; i--)
                Destroy(_factoryContent.GetChild(i).gameObject);

            _refreshRecipes.Clear();

            // Beginner guidance banner when housing capacity is full so players aren't stuck on specialist order
            int cap = _sim.GetTotalHousingCapacity();
            if (_sim.Shrimp.Count + _sim.Factory.Queue.Count >= cap)
            {
                var hintRow = CreatePanel(_factoryContent, "HousingFullHint", new Color(0.40f, 0.25f, 0.16f, 0.96f));
                hintRow.AddComponent<LayoutElement>().preferredHeight = 62f;
                var hh = hintRow.AddComponent<HorizontalLayoutGroup>();
                hh.padding = new RectOffset(8, 8, 6, 6);
                hh.spacing = 8;
                hh.childControlWidth = false;
                hh.childControlHeight = true;
                CreateText(hintRow.transform, "HintTxt", $"住居定員がいっぱいです ({_sim.Shrimp.Count + _sim.Factory.Queue.Count}/{cap})\n「えびの家」を建てるとさらに生産できます。", 13, new Color(1f, 0.92f, 0.68f), 410);
                CreateButton(hintRow.transform, "家を建てる", new Color(0.76f, 0.44f, 0.22f), 120, () =>
                {
                    CloseAllModals();
                    _cameraCtrl.EnterBuildMode("house");
                    _buildConfirmBar.SetActive(true);
                    RefreshBuildConfirmLabel();
                    ShowToast("えびの家の配置位置をタップして確定してください");
                });
            }

            foreach (var recipe in _sim.Config.RecipeOrder)
            {
                _sim.Config.Species.TryGetValue(recipe.speciesId, out var sp);
                string spName = sp != null ? sp.name : recipe.speciesId;
                var row = CreatePanel(_factoryContent, $"Rec_{recipe.speciesId}", new Color(0.18f, 0.23f, 0.30f, 0.95f));
                row.AddComponent<LayoutElement>().preferredHeight = 170f;
                var hlg = row.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(8, 8, 6, 6);
                hlg.spacing = 8;
                hlg.childControlWidth = false;
                hlg.childControlHeight = true;

                hlg.childAlignment = TextAnchor.MiddleLeft;
                hlg.childForceExpandHeight = false;
                row.GetComponent<RectTransform>().sizeDelta = new Vector2(0,170);
                var portrait = Icon(row.transform, _catalog.GetShrimpFrame(recipe.speciesId,IsoDirection.SE,ShrimpMotion.Idle,0), 56);
                portrait.gameObject.AddComponent<LayoutElement>().preferredHeight = 56;
                string shift = sp.id == "ebifly" ? "日勤／夜勤" : SimulationEngine.NightWorker(sp.id,1) ? "夜勤" : "日勤";
                string details = $"<color=#ffe192><b>{spName}</b>　{shift}　{recipe.productionTimeSec:F0}秒</color>\n{sp.description}\n" +
                    $"<color=#94efd6>基本　移動 {sp.moveSpeed:0.#}　作業 {sp.workSpeed:0.##}倍　運搬 {sp.carryCapacity}個</color>\n";
                if (English)
                {
                    var spec = EnglishSpecies(sp.id);
                    shift = sp.id=="ebifly"?"Day / Night":SimulationEngine.NightWorker(sp.id,1)?"Night":"Day";
                    details=$"<color=#ffe192><b>{spec.name}</b>   {shift}   {recipe.productionTimeSec:F0}s</color>\n{spec.role}\n<color=#94efd6>Speed {sp.moveSpeed:0.#}   Work ×{sp.workSpeed:0.##}   Load {sp.carryCapacity}</color>\n";
                }
                var info = CreateText(row.transform, "Info", "",16, Color.white, invite ? 365 : 430,156);
                Fit(info);
                string targetSpecies = recipe.speciesId;
                string action = invite ? $"特別招致 ＋1枠\n海塩・薬草 各{SimulationEngine.InvitationCost}個" : "生産指示";
                var order = CreateButton(row.transform, action, new Color(0.24f, 0.60f, 0.38f), invite ? 176 : 110, () =>
                {
                    string reason;
                    if (invite ? _sim.TryInvite(targetSpecies, out reason) :
                        _sim.Factory.TryEnqueueShrimpAutoFactory(_sim, targetSpecies, out reason))
                    {
                        ShowToast(English?"Added to the hatchery queue.":$"{spName}の生産を予約しました！");
                        RefreshFactoryContent();
                        RefreshTopBar();
                    }
                    else
                    {
                        ShowToast(reason);
                        RefreshFactoryContent();
                    }
                },54);
                _refreshRecipes.Add(() =>
                {
                    string stock = "";
                    bool ready = _sim.Factory.FindBestActiveFactory(_sim) != null && (!invite ||
                        (_sim.GetTotalStock("sea_salt") >= SimulationEngine.InvitationCost &&
                         _sim.GetTotalStock("wild_herb") >= SimulationEngine.InvitationCost));
                    foreach (var ing in recipe.ingredients)
                    {
                        int held = _sim.GetTotalStock(ing.resourceId);
                        string amount = $"{ResourceName(ing.resourceId)} {held}/{ing.amount}";
                        ready &= held >= ing.amount;
                        stock += (held < ing.amount ? $"<color=#ffad98>{amount}</color>" : amount) + "  ";
                    }
                    info.text = details + stock;
                    order.image.sprite = VillageSkin.Frame(ready ? VillageSkin.Finish.Mint : VillageSkin.Finish.Inset);
                    order.GetComponentInChildren<Text>().color = ready ? new Color(.12f,.16f,.2f) : Color.white;
                });
            }
            RefreshFactoryQueue();
        }

        private void RefreshFactoryQueue()
        {
            if (_factoryQueueText == null || _sim == null) return;
            foreach (var refresh in _refreshRecipes) refresh();
            int activeFactories = _sim.CountActiveBuildingsByDef("factory");

            if (_sim.Factory.Queue.Count == 0)
            {
                _factoryQueueText.text = $"稼働工場:{activeFactories}基 | 生産予約: なし | 累計生産数: {_sim.Factory.TotalProducedCount}体";
            }
            else
            {
                var cur = _sim.Factory.Queue[0];
                string spName = _sim.Config.Species.TryGetValue(cur.SpeciesId, out var sp) ? sp.name : cur.SpeciesId;
                float pct = Mathf.Clamp01(cur.ProgressSec / Mathf.Max(0.1f, cur.DurationSec)) * 100f;
                _factoryQueueText.text = $"稼働工場:{activeFactories}基 | 先頭: {spName} ({pct:F0}%) | 待機列: {_sim.Factory.Queue.Count}件 | 累計: {_sim.Factory.TotalProducedCount}体";
            }

            if (English)
            {
                _factoryQueueText.text=$"Hatcheries {activeFactories}    Queued {_sim.Factory.Queue.Count}    Hatched {_sim.Factory.TotalProducedCount}";
                _factoryCapBreakdownText.text=$"Settlement {_sim.Shrimp.Count}/{_sim.GetCurrentSoftPopCap()}   Beds {_sim.GetTotalHousingCapacity()}\nHatching uses flour, water and crystals. Keep spare food.";
                return;
            }
            if (_factoryCapBreakdownText != null)
                _factoryCapBreakdownText.text = _sim.StandardGrowth ? _sim.GrowthReport(compact:true) : _sim.GetPopulationCapBreakdownText();
        }

        private void BuildResourceModal()
        {
            _resourceModal = CreateCenteredModal("ResourceModal", "資材在庫・生産チェーン診断", 580f, 410f, out Transform body);
            _resourceDetailText = CreateText(CreateScrollArea(body, Vector2.zero, Vector2.zero), "Detail", "", 14, Color.white, 540, 450);
            _resourceDetailText.alignment = TextAnchor.UpperLeft;
            _resourceModal.SetActive(false);
        }

        private void RefreshResourceDetail()
        {
            if (_resourceDetailText == null) return;
            var sb = new System.Text.StringBuilder();
            if (_sim.Mission==VillageMission.FinishFarm)
                sb.AppendLine(English?"Building unlocked! Close this panel and place a farm.":"建築を解放しました！　閉じて農地を配置しましょう。");
            if (English)
            {
                sb.AppendLine("Inventory    /    gathered    /    processed    /    used");
                foreach (var r in _sim.Config.ResourceOrder)
                {
                    _sim.FlowStats.TryGetValue(r.id,out var f);
                    sb.AppendLine($"{ResourceName(r.id)}   {_sim.GetTotalStock(r.id)}     /     {f?.Gathered??0}     /     {f?.Processed??0}     /     {f?.Consumed??0}");
                }
                sb.AppendLine("\nLogs → Sawmill → Wood\nFarm → Grain → Flour mill → Flour\nSpring water → Waterworks → Water\nStone → Refinery → Crystals\nThe warehouse makes small batches until workshops open.");
                _resourceDetailText.text=sb.ToString();
                _resourceDetailText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,_resourceDetailText.preferredHeight+32);
                return;
            }
            sb.AppendLine("加工施設がない間は倉庫で10秒ごとに少量加工。");
            sb.AppendLine("原木→木材36、原水→水30、原石→結晶8まで。");
            sb.AppendLine("農地がない間は野草から粉24まで補充します。");
            sb.AppendLine($"【倉庫在庫】　地上水路 {_sim.Map.Waterways.CountActiveWaterways(WaterwayLayer.Surface)}マス");
            foreach (var r in _sim.Config.ResourceOrder)
            {
                int stock = _sim.GetTotalStock(r.id);
                _sim.FlowStats.TryGetValue(r.id, out var fl);
                string diag = stock <= 2 ? $"  ※{_sim.GetShortageDiagnosis(r.id)}" : "";
                sb.AppendLine($"・{r.name}: {stock}  (採集:{fl?.Gathered ?? 0} 加工:{fl?.Processed ?? 0} 消費:{fl?.Consumed ?? 0}){diag}");
            }
            sb.AppendLine();
            sb.AppendLine("【生産チェーン】");
            sb.AppendLine("森林 → 原木 → 木材加工所 → 木材（建築用）");
            sb.AppendLine("農地 → ころも麦 → 粉ひき小屋 → ころも粉（食料・えび生産）");
            sb.AppendLine("水源 → 原水 → 水加工施設 → ぷるぷる水（生活・えび生産）");
            sb.AppendLine("採石場/岩 → 原石 → 結晶精製所 → 生命結晶（えび生産）");
            sb.AppendLine("\n【運搬中】");
            foreach (var worker in _sim.Shrimp)
                if (worker.IsCarrying)
                    sb.AppendLine($"{worker.Name}　{ResourceName(worker.CarriedResourceId)} ×{worker.CarriedAmount}　{worker.StatusText}");
            _resourceDetailText.text = sb.ToString();
            _resourceDetailText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(340, _resourceDetailText.preferredHeight + 32));
        }

        private void OpenJobs(ShrimpAgent s)
        {
            _jobTarget = s.Id;
            _jobSummary.text = English
                ? $"{s.Name} • Choose a priority for the next task.\nIf unavailable, other jobs are still allowed."
                : $"{s.Name}　次の仕事から、選んだ担当を優先します。\n該当する仕事がないときは、他の作業も手伝います。";
            foreach (var pair in _jobs)
            {
                bool current = pair.Key == s.AssignedJob;
                pair.Value.GetComponentInChildren<Text>().text = (current ? (English ? "Now: " : "現在　") : "") + JobToJapanese(pair.Key);
                pair.Value.interactable = !current;
            }
            _jobModal.transform.SetAsLastSibling();
            _jobModal.SetActive(true);
        }

        private void AssignJob(JobType job)
        {
            _jobModal.SetActive(false);
            var s = _sim.GetShrimp(_jobTarget);
            if (s == null) return;
            s.AssignedJob = job;
            if (_shrimpListModal.activeSelf) RefreshShrimpList();
            RefreshInspector();
            ShowToast(English ? $"{s.Name} • Next task priority: {JobToJapanese(job)}"
                : $"{s.Name}　次の仕事から「{JobToJapanese(job)}」に変更しました");
        }

        private static string CareSummary((float stamina, float satisfaction, float fatigue, float hunger) change)
        {
            if (change == default) return English ? "No recovery needed" : "今は回復の必要なし";
            string Delta(float v) => v.ToString("+0.#;-0.#;0");
            return English
                ? $"Energy {Delta(change.stamina)}  Mood {Delta(change.satisfaction)}\nFatigue {Delta(change.fatigue)}  Hunger {Delta(change.hunger)}"
                : $"体力{Delta(change.stamina)}　満足{Delta(change.satisfaction)}\n疲労{Delta(change.fatigue)}　空腹{Delta(change.hunger)}";
        }

        private void BuildShrimpListModal()
        {
            _jobModal = CreateCenteredModal("Jobs", "@jobsTitle", 520, 416, out var jobs);
            _jobSummary = CreateText(jobs,"Next","",16,Color.white,480,54);
            _jobSummary.rectTransform.anchoredPosition = new Vector2(0,150);
            Fit(_jobSummary);
            string[] details = {"@jobsAuto","@jobsGather","@jobsHaul","@jobsBuild","@jobsProcess","@jobsFarm"};
            foreach (JobType job in Enum.GetValues(typeof(JobType)))
            {
                float y = 94 - 48 * (int)job;
                var btn = CreateButton(jobs, JobToJapanese(job), new Color(.22f,.5f,.56f), 144, () => AssignJob(job), 40);
                btn.GetComponent<RectTransform>().anchoredPosition = new Vector2(-170,y);
                _jobs[job] = btn;
                var info = CreateText(jobs,"Effect",details[(int)job],16,Color.white,328,42);
                info.rectTransform.anchoredPosition = new Vector2(86,y);
                Fit(info);
            }
            _jobModal.SetActive(false);
            _shrimpListModal = CreateCenteredModal("ShrimpListModal", "えび住民一覧と担当作業", 600f, 430f, out Transform body);
            _shrimpListContent = CreateScrollArea(body, Vector2.zero, Vector2.zero);
            _shrimpListModal.SetActive(false);
        }

        private void RefreshShrimpList()
        {
            if (_shrimpListContent == null) return;
            for (int i = _shrimpListContent.childCount - 1; i >= 0; i--)
                Destroy(_shrimpListContent.GetChild(i).gameObject);

            var ordered = new List<ShrimpAgent>(_sim.Shrimp);
            ordered.Sort((a, b) =>
            {
                int fc = b.IsFavorite.CompareTo(a.IsFavorite);
                return fc != 0 ? fc : a.Id.CompareTo(b.Id);
            });

            for (int i = 0; i < ordered.Count; i++)
            {
                var agent = ordered[i];
                var row = CreatePanel(_shrimpListContent, $"Sh_{agent.Id}",
                    agent.IsFavorite ? new Color(0.26f, 0.25f, 0.16f, 0.96f) : new Color(0.18f, 0.23f, 0.30f, 0.95f));
                row.AddComponent<LayoutElement>().preferredHeight = 88f;
                var hlg = row.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(8, 8, 4, 4);
                hlg.spacing = 6;
                hlg.childControlWidth = false;
                hlg.childControlHeight = true;

                string spName = _sim.Config.Species.TryGetValue(agent.SpeciesId, out var sp) ? sp.name : agent.SpeciesId;
                string favMark = agent.IsFavorite ? "★" : "";
                Icon(row.transform, _catalog.GetShrimpFrame(agent.SpeciesId,IsoDirection.SE,ShrimpMotion.Idle,0), 40);
                Fit(CreateText(row.transform, "Info", $"{favMark}{agent.Name}（{spName}）\n{_sim.ShiftLabel(agent)}　{agent.StatusText}\n担当　{JobToJapanese(agent.AssignedJob)}\n空腹 {agent.Hunger:F0}%　疲労 {agent.Fatigue:F0}%", 13, Color.white, 278));
                int sid = agent.Id;
                CreateButton(row.transform, "追跡", new Color(0.28f, 0.46f, 0.64f), 64, () =>
                {
                    var target = _sim.GetShrimp(sid);
                    if (target != null)
                    {
                        _cameraCtrl.CenterOnGrid(target.GridPos.x, target.GridPos.y, 4.5f);
                        _cameraCtrl.SetFollowShrimp(sid);
                        _renderer.SelectedShrimpId = sid;
                        _renderer.SelectedBuildingId = -1;
                        CloseAllModals();
                        RefreshInspector();
                    }
                });
                CreateButton(row.transform, agent.IsFavorite ? "★解除" : "★登録", new Color(0.62f, 0.50f, 0.18f), 64, () =>
                {
                    var target = _sim.GetShrimp(sid);
                    if (target != null)
                    {
                        target.IsFavorite = !target.IsFavorite;
                        RefreshShrimpList();
                        RefreshInspector();
                    }
                });
                CreateButton(row.transform, "担当", new Color(0.42f, 0.46f, 0.32f), 58, () => OpenJobs(agent));
            }
        }

        private void BuildHelpModal()
        {
            _helpModal = CreateCenteredModal("HelpModal", "@helpTitle", 600f, 450f, out Transform body);
            _helpBodyText = CreateText(CreateScrollArea(body, Vector2.zero, Vector2.zero), "HelpBody", "", 13, Color.white, 560, 380);
            _helpBodyText.alignment = TextAnchor.UpperLeft;
            RefreshHelpModal();
            _helpModal.SetActive(false);
        }

        private void RefreshHelpModal()
        {
            if (_helpBodyText == null || _sim == null) return;
            if (English)
            {
                _helpBodyText.text="Getting started\n1. Open Stock by selecting a resource at the top.\n2. Place a farm on grass and confirm. Wait for construction.\n3. Hatch a Commander for automatic construction. A Mother can queue new shrimp.\n\nSupply chains\nLogs → Sawmill → Wood\nFarm → Grain → Flour mill → Flour\nSpring water → Waterworks → Water\nStone → Refinery → Crystals\n\nSmall batches are made at the warehouse until the workshops are built. Keep spare food for meals.\n\nQ / E rotate, F stops following. X-ray reveals hidden tiles.\n\nEnglish preview: advanced menus, events and some messages are still Japanese.";
                _helpBodyText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,_helpBodyText.preferredHeight+40);
                return;
            }
            var sb = new System.Text.StringBuilder();
            string hint = _sim.GetColonyGuidanceHint();
            if (!string.IsNullOrEmpty(hint))
            {
                sb.AppendLine($"★ ヒント: {hint}");
                sb.AppendLine();
            }

            sb.AppendLine($"【えびの知恵ぶくろ ({_sim.Ecosystem.DiscoveredCodex.Count}/{EcosystemDiscoverySystem.CodexCatalog.Length})】");
            if (_sim.Ecosystem.DiscoveredCodex.Count == 0)
            {
                sb.AppendLine("・水路の工夫や施設配置の組み合わせで不思議な発見が生まれます。");
            }
            else
            {
                for (int i = 0; i < EcosystemDiscoverySystem.CodexCatalog.Length; i++)
                {
                    var ce = EcosystemDiscoverySystem.CodexCatalog[i];
                    if (_sim.Ecosystem.DiscoveredCodex.Contains(ce.Id))
                        sb.AppendLine($"・[発見] {ce.Title}: {ce.Description}");
                }
            }
            sb.AppendLine();

            sb.AppendLine("【遠征と改築】");
            sb.AppendLine("港から海岸まで地上水路をつなぎ、探検えびか運搬えびを派遣。海塩2個で家・食堂、薬草2個で休憩所を改築できます。対象施設を選び、提案を確認してください。");
            sb.AppendLine("【ステージクリア後の水路】");
            sb.AppendLine("層切替で高架（空色・水面を横断）と地下貨物（紫・荷物専用）を敷設。各マスで自動乗換。水門（金色・原石2）で容量が倍増し、順流を加速します。");
            sb.AppendLine("【人口上限・解放条件】");
            sb.AppendLine(_sim.GetPopulationCapBreakdownText());
            sb.AppendLine();

            sb.AppendLine("【発展マイルストーン】");
            for (int i = 0; i < SimulationEngine.PostClearMilestones.Length; i++)
            {
                var ms = SimulationEngine.PostClearMilestones[i];
                bool done = _sim.ClaimedColonyMilestones.Contains(ms.Id);
                sb.AppendLine($"・[{(done ? "達成" : "未")}] {ms.Title}: {ms.Description}");
            }
            sb.AppendLine();

            sb.AppendLine("【最近の出来事ログ】");
            int start = Mathf.Max(0, _sim.EventLog.Count - 6);
            if (_sim.EventLog.Count == 0)
            {
                sb.AppendLine("・まだ記録はありません。");
            }
            else
            {
                for (int i = _sim.EventLog.Count - 1; i >= start; i--)
                    sb.AppendLine($"・{_sim.EventLog[i]}");
            }

            sb.AppendLine();
            sb.AppendLine("【遊び方・操作】");
            sb.AppendLine("左右回転（Q・E）で向きを変更。「建物透視」で裏側を確認できます。");
            sb.AppendLine("追跡解除は F。建築・移設・水路の配置時も追跡を解除します。");
            sb.AppendLine("日勤は朝から夕方、夜勤は夜に活動。仕事を終えてから家で眠ります。");
            sb.AppendLine("画面上の資材を押すと、在庫と運搬中の荷物を確認できます。");
            sb.AppendLine("1. 工場で「指揮官えび」「ままえび」を生産すると自動で建築・増産を行います。");
            sb.AppendLine("2. 水路の上は高速移動！水路敷設や交通えびで渋滞を解消できます。");
            sb.AppendLine("3. ころも粉・食事/休憩/娯楽施設が整うほどえびの満足度が上がります。");
            sb.AppendLine("ドラッグ・WASDで移動、ホイール・ピンチで拡縮できます。");
            sb.AppendLine("画面上の資材を押すと在庫と生産の詳細が開きます。");
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            sb.AppendLine("常駐中はえびを押して近況を表示。ホイールで住民を送り、「幅」でサイズを変更できます。");
#endif
            _helpBodyText.text = sb.ToString();
            _helpBodyText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(380, _helpBodyText.preferredHeight + 32));
        }

        private void BuildInspectorPanel()
        {
            _inspectorPanel = CreatePanel(_safeAreaRoot, "InspectorPanel", new Color(0.11f, 0.15f, 0.21f, 0.92f));
            _inspectorRt = _inspectorPanel.GetComponent<RectTransform>();
            var rt = _inspectorRt;
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-12f, 12f);
            rt.sizeDelta = new Vector2(340f, 310f);

            _inspectorTitle = CreateText(_inspectorPanel.transform, "Title", "詳細情報", 15, new Color(1f, 0.9f, 0.55f), 316, 26);
            var trt = _inspectorTitle.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(0f, -8f);
            trt.sizeDelta = new Vector2(-24f, 26f);

            var detail = CreateScrollArea(_inspectorPanel.transform, new Vector2(12,50), new Vector2(-12,-38));
            _inspectorBody = CreateText(detail, "Body", "", 14, Color.white, 316, 214);
            _inspectorBody.alignment = TextAnchor.UpperLeft;

            var actGo = new GameObject("Actions");
            actGo.transform.SetParent(_inspectorPanel.transform, false);
            var art = actGo.AddComponent<RectTransform>();
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(1f, 0f);
            art.pivot = new Vector2(0.5f, 0f);
            art.anchoredPosition = new Vector2(0f, 8f);
            art.sizeDelta = new Vector2(-16f, 36f);
            var hlg = actGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            _inspectorActions = actGo.transform;

            _inspectorPanel.SetActive(false);
        }

        private void BuildGuidanceBanner()
        {
            _guidanceBanner = CreatePanel(_normalHudGroup.transform, "GuidanceBanner", new Color(0.24f, 0.17f, 0.08f, 0.90f));
            _guidanceBannerRt = _guidanceBanner.GetComponent<RectTransform>();
            _guidanceBannerRt.anchorMin = new Vector2(0f, 1f);
            _guidanceBannerRt.anchorMax = new Vector2(0f, 1f);
            _guidanceBannerRt.pivot = new Vector2(0f, 1f);
            _guidanceBannerRt.anchoredPosition = new Vector2(12f, -64f);
            _guidanceBannerRt.sizeDelta = new Vector2(580f, 30f);
            _guidanceText = CreateText(_guidanceBanner.transform, "Text", "", 13, new Color(1f, 0.93f, 0.70f), 556, 32);
            _guidanceText.rectTransform.anchorMin = Vector2.zero;
            _guidanceText.rectTransform.anchorMax = Vector2.one;
            _guidanceText.rectTransform.offsetMin = new Vector2(12,3);
            _guidanceText.rectTransform.offsetMax = new Vector2(-12,-3);
            _guidanceText.alignment = TextAnchor.MiddleLeft;
            _guidanceBanner.SetActive(false);
        }

        private void BuildLoadingOverlay()
        {
            _loadingOverlay = CreatePanel(_safeAreaRoot, "LoadingOverlay", new Color(0.06f, 0.09f, 0.14f, 0.94f));
            var rt = _loadingOverlay.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var card = CreatePanel(_loadingOverlay.transform, "Card", new Color(0.14f, 0.19f, 0.27f, 0.98f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(440f, 130f);

            _loadingText = CreateText(card.transform, "Label", "不在中の箱庭を計算中... (0%)", 15, new Color(1f, 0.94f, 0.72f), 400, 32);
            var lrt = _loadingText.GetComponent<RectTransform>();
            lrt.anchoredPosition = new Vector2(0f, 22f);

            var barBg = CreatePanel(card.transform, "BarBg", new Color(0.08f, 0.11f, 0.16f, 1f));
            var bgrt = barBg.GetComponent<RectTransform>();
            bgrt.anchorMin = new Vector2(0.5f, 0.5f);
            bgrt.anchorMax = new Vector2(0.5f, 0.5f);
            bgrt.pivot = new Vector2(0.5f, 0.5f);
            bgrt.anchoredPosition = new Vector2(0f, -18f);
            bgrt.sizeDelta = new Vector2(380f, 22f);

            var fill = CreatePanel(barBg.transform, "Fill", new Color(0.32f, 0.76f, 0.52f, 1f));
            _loadingFillRt = fill.GetComponent<RectTransform>();
            _loadingFillRt.anchorMin = new Vector2(0f, 0f);
            _loadingFillRt.anchorMax = new Vector2(0f, 1f);
            _loadingFillRt.pivot = new Vector2(0f, 0.5f);
            _loadingFillRt.offsetMin = new Vector2(2f, 2f);
            _loadingFillRt.offsetMax = new Vector2(2f, -2f);
            _loadingFillRt.sizeDelta = new Vector2(0f, 0f);

            _loadingOverlay.SetActive(false);
        }

        public void SetLoadingOverlay(bool visible, float progress01, string message)
        {
            if (_loadingOverlay == null) return;
            if (_loadingOverlay.activeSelf != visible)
                _loadingOverlay.SetActive(visible);
            if (!visible) return;
            if (_loadingText != null && !string.IsNullOrEmpty(message))
                _loadingText.text = message;
            if (_loadingFillRt != null)
            {
                float w = Mathf.Clamp01(progress01) * 376f;
                _loadingFillRt.sizeDelta = new Vector2(w, 0f);
            }
        }

        private void BuildToastBanner()
        {
            var toastPanel = CreatePanel(_safeAreaRoot, "Toast", new Color(0.08f, 0.12f, 0.18f, 0.92f));
            var rt = toastPanel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -100f);
            rt.sizeDelta = new Vector2(540f, 56f);
            _toastText = CreateText(toastPanel.transform, "Text", "", 14, new Color(1f, 0.96f, 0.72f), 520, 32);
            Fit(_toastText);
            _toastText.rectTransform.sizeDelta = new Vector2(514,46);
            toastPanel.SetActive(false);
        }

        public void ShowToast(string msg)
        {
            if (_toastText == null) return;
            _toastText.text = msg;
            _toastText.transform.parent.gameObject.SetActive(true);
            _toastTimer = 3.2f;
        }

        private void RefreshAllUI()
        {
            RefreshTopBar();
            RefreshInspector();
        }

        private (int count,int beds,int cap,int mood,int day,string season,string hour,string weather) _summaryKey;
        private (int water,int lore) _conditionsKey;
        private readonly int[] _stockCounts = new int[8];

        private void RefreshTopBar()
        {
            if (_sim == null || _topSummaryText == null) return;
            RefreshWorkHud();
            if (_statusPillRt != null)
                _statusPillRt.GetComponentInChildren<Text>().text = English ? $"Goal: {_sim.CurrentStage.clearTargetPopulation} shrimp" : _sim.GetNextColonyGoalSummary();
            var summary = (_sim.Shrimp.Count,_sim.GetTotalHousingCapacity(),_sim.GetCurrentSoftPopCap(),
                Mathf.RoundToInt(_sim.AverageSatisfaction),_sim.DisplayDays,_sim.GetSeasonLabel(),_sim.GetTimeOfDayLabel(),_sim.GetWeatherLabel());
            if (_summaryKey != summary || string.IsNullOrEmpty(_topSummaryText.text))
            {
                _summaryKey = summary;
                var (count,beds,cap,mood,day,season,hour,weather) = _summaryKey;
                _topSummaryText.text = English
                    ? $"Shrimp {count}/{beds}   Happy {mood}%\n{day}d   {(_sim.IsNight?"Night":"Daytime")}   Cap {cap}"
                    : $"えび{count}/{beds}  枠{cap}  満足{mood}%\n経過{day}日　{season}・{hour}/{weather}";
            }
            for (int i=0; i<_stock.Length; i++)
            {
                int amount = _sim.GetTotalStock(StockIds[i]);
                if (amount == _stockCounts[i] && !string.IsNullOrEmpty(_stock[i].text)) continue;
                _stockCounts[i] = amount;
                _stock[i].text = amount.ToString();
            }
            var conditions = (Mathf.RoundToInt(_sim.WaterFlow.AverageWaterQuality),_sim.Ecosystem.DiscoveredCodex.Count);
            if (_conditionsKey != conditions || string.IsNullOrEmpty(_conditions.text))
            {
                _conditionsKey = conditions;
                var (water,lore) = conditions;
                _conditions.text = English ? $"Water {water}%\nLore {lore}/12" : $"水質 {water}%\n知恵 {lore}/12";
            }
            _cycleSpeed.text = _sim.SimSpeed switch
            {
                1 => "1x  ›", 2 => "2x  ›", 4 => "4x  ›", _ => English ? "Paused ›" : "停止 ›"
            };
            for (int i=0; i<_speedButtons.Count; i++)
            {
                bool active = _sim.SimSpeed == (i == 3 ? 4 : i);
                _speedButtons[i].image.sprite = VillageSkin.Frame(active ? VillageSkin.Finish.Wood : VillageSkin.Finish.Water);
                _speedButtons[i].GetComponentInChildren<Text>().color = active ? new Color(.2f,.12f,.15f) : Color.white;
            }

            if (_taskbarMiniText != null && _taskbarMiniHud.activeSelf)
            {
                string speedLabel = _sim.SimSpeed <= 0f ? "停止" : $"{_sim.SimSpeed:F0}x";
                string clr = _sim.IsStageCleared ? "★クリア" : $"目標{_sim.CurrentStage.clearTargetPopulation}";
                _taskbarMiniText.text = $"{_sim.Shrimp.Count}体 満{_sim.AverageSatisfaction:F0}% 木{_sim.GetTotalStock("lumber")} {clr} {speedLabel}";
            }
            if (_taskbarMiniHud.activeSelf)
            {
                bool auto = _sim.Policy.AllowAutoBuild && _sim.Policy.AllowAutoWaterway && _sim.Policy.AllowAutoProduce;
                _autoLabel.text = auto ? "自動 ON" : "自動 OFF";
                var sh = _sim.GetShrimp(_cameraCtrl.FollowShrimpId);
                _taskbarHighlightText.text = sh == null || sh.ActivityState == ShrimpActivityState.OnExpedition ? _sim.GetTaskbarHighlightLine() :
                    $"{sh.Name}　{sh.StatusText}　満足 {sh.Satisfaction:F0}%";
            }

            RefreshGuide();
        }

        private void RefreshBuildConfirmLabel()
        {
            if (_buildConfirmLabel == null || !_cameraCtrl.IsBuildMode) return;
            _sim.Config.Buildings.TryGetValue(_cameraCtrl.ActiveBuildDefId, out var def);
            string okStr = _cameraCtrl.CanPlaceAtPreview() ? "配置可" : "配置不可";
            if (English && def!=null)
            {
                _buildConfirmLabel.text = SiteName(def)+(_cameraCtrl.CanPlaceAtPreview()?" / OK":" / Blocked");
                return;
            }
            string prefix = _cameraCtrl.IsRelocateMode ? "移設: " : "";
            _buildConfirmLabel.text = $"{prefix}{def?.name} ({_cameraCtrl.PreviewTile.x},{_cameraCtrl.PreviewTile.y}) [{okStr}]";
        }

        private (object target, BuildingState state, bool enabled, bool alternate) _actionsKey;

        // Keep pointer-down targets alive while the inspector refreshes its live values.
        private bool NeedActions(object target, BuildingState state, bool enabled, bool alternate)
        {
            _inspectorBody.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Max(40f, _inspectorBody.preferredHeight + 6f));
            var next = (target, state, enabled, alternate);
            if (_actionsKey == next) return false;
            if (!ReferenceEquals(_actionsKey.target, target))
                ((RectTransform)_inspectorBody.transform.parent).anchoredPosition = Vector2.zero;
            _actionsKey = next;
            for (int i = _inspectorActions.childCount - 1; i >= 0; i--)
            {
                var child = _inspectorActions.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            return true;
        }

        private void RefreshInspector()
        {
            if (_inspectorPanel == null || (_taskbarMiniHud != null && _taskbarMiniHud.activeSelf)) return;

            if (_renderer.SelectedShrimpId >= 0)
            {
                var s = _sim.GetShrimp(_renderer.SelectedShrimpId);
                if (s != null)
                {
                    _inspectorPanel.SetActive(true);
                    string spName = _sim.Config.Species.TryGetValue(s.SpeciesId, out var sp) ? sp.name : s.SpeciesId;
                    string favBadge = s.IsFavorite ? "★" : "";
                    _inspectorTitle.text = English ? $"{favBadge}{ResidentName(s)} • {EnglishSpecies(s.SpeciesId).name} / {T(SimulationEngine.NightWorker(s.SpeciesId,s.Id)?"nightDuty":"onDuty")}" : $"{favBadge}{s.Name} ({spName}・{_sim.ShiftLabel(s)})";
                    string carry = s.IsCarrying ? $"{ResourceName(s.CarriedResourceId)} x{s.CarriedAmount}" : T("noCarry");
                    string friendText = T("searchFriend");
                    var bestFriend = s.GetBestFriend();
                    if (bestFriend != null)
                    {
                        var pf = _sim.GetShrimp(bestFriend.PartnerId);
                        string pName = pf != null ? pf.Name : $"えび#{bestFriend.PartnerId}";
                        friendText = English ? $"{(pf==null?"#"+bestFriend.PartnerId:ResidentName(pf))} ({bestFriend.Affinity})" : $"{pName} (友好度{bestFriend.Affinity})";
                    }
                    string milestoneLine=Recent(s.MilestoneMemories,"memories");
                    string memLine=Recent(s.Memories,"recent");
                    var care = SimulationEngine.CareChanges(s);
                    string Stat(float now, float delta) => delta == 0 ? $"{now:F0}%" : $"{now:F0}% <color=#9CF5CE>({delta:+0.#;-0.#;0})</color>";
                    string careTitle = care == default ? CareSummary(care) : (English ? "Care • Change in brackets" : "ケアの効果（かっこ内は変化量）");
                    _inspectorBody.text =
                        $"{Local("担当")}　{JobToJapanese(s.AssignedJob)}　{(English ? "Next task priority" : "次の仕事で優先")}\n" +
                        $"<color=#9CF5CE>{careTitle}</color>\n" +
                        $"{(English ? "Energy" : "体力")} {Stat(s.Stamina, care.stamina)}　{(English ? "Mood" : "満足")} {Stat(s.Satisfaction, care.satisfaction)}\n" +
                        $"{(English ? "Fatigue" : "疲労")} {Stat(s.Fatigue, care.fatigue)}　{(English ? "Hunger" : "空腹")} {Stat(s.Hunger, care.hunger)}\n" +
                         $"{T("state")}: {(English?T("act."+(int)s.ActivityState):s.StatusText)}\n{T("goods")}: {carry}\n" +
                        $"{T("ability")}: {s.WorkSkill:F2} / {T("meal")}: {(English?T("meal."+Mathf.Clamp(s.LastMealQuality,0,2)):s.GetMealQualityLabel())}\n" +
                        $"{T("pal")}: {friendText}\n" +
                        $"{(English?T("trait."+s.Personality):s.GetPersonalityEffectSummary())}{milestoneLine}{memLine}";
                    if (!NeedActions(s, default, s.IsFavorite, _cameraCtrl.FollowShrimpId == s.Id)) return;
                    CreateButton(_inspectorActions, "担当", new Color(0.32f, 0.46f, 0.56f), 64, () =>
                    {
                        OpenJobs(s);
                    });
                    CreateButton(_inspectorActions, "ケア", new Color(0.28f, 0.58f, 0.46f), 64, () =>
                    {
                        var change = SimulationEngine.CareChanges(s);
                        bool down = s.IsImmobilized;
                        _sim.CareForShrimp(s.Id);
                        string result = down && !s.IsImmobilized ? (English ? "Recovered!" : "復帰！") : Local("ケア");
                        ShowToast($"{ResidentName(s)}　{result}　{CareSummary(change)}");
                        RefreshInspector();
                    });
                    bool following = _cameraCtrl.FollowShrimpId == s.Id;
                    CreateButton(_inspectorActions, following ? "解除" : "追跡", following ? new Color(0.24f, 0.56f, 0.72f) : new Color(0.28f, 0.42f, 0.60f), 72, () =>
                    {
                        if (_cameraCtrl.FollowShrimpId == s.Id) _cameraCtrl.ClearFollowShrimp();
                        else _cameraCtrl.SetFollowShrimp(s.Id);
                        RefreshInspector();
                    });
                    CreateButton(_inspectorActions, s.IsFavorite ? "★解除" : "★登録", new Color(0.66f, 0.52f, 0.18f), 76, () =>
                    {
                        s.IsFavorite = !s.IsFavorite;
                        ShowToast(English ? ResidentName(s)+(s.IsFavorite?" starred":" unstarred") : s.IsFavorite ? $"{s.Name} をお気に入りに登録しました" : $"{s.Name} のお気に入りを解除しました");
                        RefreshInspector();
                    });
                    return;
                }
            }

            if (_renderer.SelectedBuildingId >= 0)
            {
                var b = _sim.GetBuilding(_renderer.SelectedBuildingId);
                if (b != null && _sim.Config.Buildings.TryGetValue(b.DefId, out var def))
                {
                    _inspectorPanel.SetActive(true);
                    _inspectorTitle.text = English?$"{SiteName(def)} [{(b.IsEnabled?b.State.ToString():"Paused")}]":$"{def.name} [{BuildingStateToJapanese(b.State == BuildingState.Active && !b.IsEnabled ? BuildingState.Paused : b.State)}]";
                    string extra = "";
                    if (b.State == BuildingState.Planned || b.State == BuildingState.UnderConstruction)
                    {
                        float pct = Mathf.Clamp01(b.BuildProgress / Mathf.Max(0.1f, b.BuildTimeSec)) * 100f;
                        extra = English?$"Building {pct:F0}%\n":$"建築進捗: {pct:F0}%\n";
                        foreach (var c in def.buildCost)
                            extra += $"  {ResourceName(c.resourceId)}: {b.GetDelivered(c.resourceId)}/{c.amount}\n";
                    }
                    else if (b.DefId == "warehouse")
                    {
                        extra = English?$"Stored {b.GetTotalStored()}/{def.storageCapacity}":$"保管合計: {b.GetTotalStored()}/{def.storageCapacity}";
                    }
                    else if (def.category == "process")
                    {
                        extra = English?$"Input {b.InputBufferCount}  Output {b.OutputBufferCount}":$"原料バッファ: {b.InputBufferCount}  生産物バッファ: {b.OutputBufferCount}";
                    }
                    else if (b.DefId == "factory")
                    {
                        extra = English?$"Queued {_sim.Factory.Queue.Count} / Hatched {_sim.Factory.TotalProducedCount}":$"生産キュー: {_sim.Factory.Queue.Count}件 / 累計: {_sim.Factory.TotalProducedCount}体";
                    }
                    else if (b.DefId == "expedition_port")
                    {
                        extra = English?string.Format(T("eCount"),_sim.WaterFlow.ConnectedEdges.Count,_sim.Expeditions.ActiveExpeditions.Count,_sim.Expeditions.CompletedExpeditionsCount):$"接続航路: {_sim.WaterFlow.ConnectedEdges.Count}方面 / 遠征中: {_sim.Expeditions.ActiveExpeditions.Count}組 / 完了: {_sim.Expeditions.CompletedExpeditionsCount}回";
                    }
                    string proposal = _sim.GetRenovationProposal(b);
                    if (proposal.Length > 0) extra += "\n" + (English?(b.Renovated?"Renovated":"Renovation proposed"):proposal);
                    string description = b.Renovated && b.DefId == "house" ? $"潮風の長屋（定員{def.housingCapacity + 3}体）" : def.description;
                    if (English) description=b.Renovated && b.DefId=="house"?$"Coastal apartments • {def.housingCapacity+3} beds":BuildingHelp(def);
                    if (b.DefId=="house")
                    {
                        int asleep=0;
                        foreach(var agent in _sim.Shrimp)
                            if (agent.HomeBuildingId==b.InstanceId && _sim.SleepingAtHome(agent)) asleep++;
                        description+=English?$" • Sleeping {asleep}":$"　就寝中 {asleep}体";
                    }
                    _inspectorBody.text = $"{description}\n{(English?"Tile":"位置")}: ({b.GridX}, {b.GridY})\n{extra}";

                    bool renovate = proposal.Length > 0 && !b.Renovated && b.IsEnabled;
                    if (!NeedActions(b, b.State, b.IsEnabled, renovate)) return;
                    int bid = b.InstanceId;
                    if (renovate)
                        CreateButton(_inspectorActions, "改築", new Color(0.18f, 0.53f, 0.43f), 74, () =>
                        {
                            _sim.TryRenovate(bid, out string result);
                            ShowToast(result);
                            RefreshInspector();
                        });
                    if (b.DefId == "factory")
                    {
                        CreateButton(_inspectorActions, "生産", new Color(0.75f, 0.34f, 0.38f), 84, () =>
                        {
                            OpenFactory();
                        });
                    }
                    else if (b.DefId == "expedition_port" && b.State == BuildingState.Active)
                    {
                        CreateButton(_inspectorActions, "遠征司令", new Color(0.24f, 0.56f, 0.72f), 76, () =>
                        {
                            RefreshExpeditionModal(true);
                            ToggleModal(_expeditionModal);
                        });
                    }
                    if (b.State == BuildingState.Active || b.State == BuildingState.Paused)
                    {
                        CreateButton(_inspectorActions, b.IsEnabled ? "停止" : "再開", new Color(0.45f, 0.40f, 0.32f), 70, () =>
                        {
                            _sim.SetBuildingEnabled(b, !b.IsEnabled);
                            RefreshInspector();
                        });
                    }
                    if (b.State == BuildingState.Active)
                    {
                        CreateButton(_inspectorActions, "移設", new Color(0.28f, 0.50f, 0.66f), 70, () =>
                        {
                            CloseAllModals();
                            _cameraCtrl.EnterRelocateMode(bid);
                            _buildConfirmBar.SetActive(true);
                            RefreshBuildConfirmLabel();
                            ShowToast($"{def.name} の移設先を選んで確定してください");
                        });
                    }
                    CreateButton(_inspectorActions, "撤去", new Color(0.62f, 0.24f, 0.24f), 70, () =>
                    {
                        if (_sim.TryDemolishBuilding(bid, out string dErr, out string refund))
                        {
                            _renderer.SelectedBuildingId = -1;
                            ShowToast($"{def.name} を撤去しました（{refund}）");
                            RefreshInspector();
                        }
                        else
                        {
                            ShowToast(dErr);
                        }
                    });
                    return;
                }
            }

            _inspectorPanel.SetActive(false);
        }

        private void ToggleModal(GameObject modal)
        {
            bool next = !modal.activeSelf;
            CloseAllModals();
            modal.SetActive(next);
            VillageAudio.Menu(next);
            if (next && _toastText != null)
            {
                _toastTimer=0;
                _toastText.transform.parent.gameObject.SetActive(false);
            }
            if (next && modal == _resourceModal)
            {
                _sim.InspectStock();
                RefreshResourceDetail();
                RefreshTopBar();
            }
        }

        private void CloseAllModals()
        {
            if (_newspaper != null) _newspaper.SetActive(false);
            _buildDrawer.SetActive(false);
            _factoryModal.SetActive(false);
            _resourceModal.SetActive(false);
            _shrimpListModal.SetActive(false);
            _jobModal.SetActive(false);
            _helpModal.SetActive(false);
            if (_expeditionModal != null) _expeditionModal.SetActive(false);
            if (_upgradeModal != null) _upgradeModal.SetActive(false);
            if (_automationModal != null) _automationModal.SetActive(false);
            if (_clearModal != null) _clearModal.SetActive(false);
        }

        private string FormatCost(List<ResourceAmount> cost)
        {
            if (cost == null || cost.Count == 0) return English?"Free":"無料";
            var parts = new List<string>();
            foreach (var c in cost) parts.Add($"{ResourceName(c.resourceId)} ×{c.amount}");
            return string.Join(" ", parts);
        }

        private static string JobToJapanese(JobType j)
        {
            if (English) return j.ToString();
            switch (j)
            {
                case JobType.Auto: return "おまかせ";
                case JobType.Gather: return "採集";
                case JobType.Haul: return "運搬";
                case JobType.Build: return "建築";
                case JobType.Process: return "加工";
                case JobType.Farm: return "農作業";
                default: return "おまかせ";
            }
        }

        private static string BuildingStateToJapanese(BuildingState s)
        {
            switch (s)
            {
                case BuildingState.Planned: return "建築予定";
                case BuildingState.UnderConstruction: return "建築中";
                case BuildingState.Active: return "稼働中";
                case BuildingState.Paused: return "停止中";
                default: return s.ToString();
            }
        }

        // UI construction helpers
        internal static GameObject CreatePanel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            VillageSkin.Panel(img, name, color);
            return go;
        }

        private GameObject CreateCenteredModal(string name, string title, float w, float h, out Transform body)
        {
            var modal = CreatePanel(_safeAreaRoot, name, new Color(0.10f, 0.14f, 0.20f, 0.96f));
            var rt = modal.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);

            var titleText = CreateText(modal.transform, "Title", title, 17, new Color(1f, 0.9f, 0.55f), w - 90f, 30f);
            titleText.font = VillageSkin.Display;
            var trt = titleText.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.sizeDelta = new Vector2(-108,30);
            trt.anchoredPosition = new Vector2(14f, -10f);

            var closeBtn = CreateButton(modal.transform, "閉じる", new Color(0.55f, 0.26f, 0.28f), 74, () => modal.SetActive(false), 30f);
            var crt = closeBtn.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(1f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-10f, -8f);

            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(modal.transform, false);
            var brt = bodyGo.AddComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(14f, 12f);
            brt.offsetMax = new Vector2(-14f, -46f);
            body = bodyGo.transform;
            return modal;
        }

        private static Transform CreateScrollArea(Transform parent, Vector2 offsetMin, Vector2 offsetMax)
        {
            var scrollGo = new GameObject("ScrollView");
            scrollGo.transform.SetParent(parent, false);
            var srt = scrollGo.AddComponent<RectTransform>();
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = offsetMin;
            srt.offsetMax = offsetMax;
            var sr = scrollGo.AddComponent<ScrollRect>();
            sr.horizontal = false;
            scrollGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(scrollGo.transform, false);
            var crt = contentGo.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(0.5f, 1f);
            crt.sizeDelta = new Vector2(0f, 0f);
            var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.content = crt;
            return contentGo.transform;
        }

        internal static Text CreateText(Transform parent, string name, string content, int fontSize, Color color, float width, float height = 36f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, height);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;

            var txt = go.AddComponent<Text>();
            txt.font = UIFontHelper.GetJapaneseFont();
            txt.fontSize = Mathf.Max(16,fontSize);
            txt.color = color;
            VillageLabel.Bind(txt,content);
            txt.alignment = TextAnchor.MiddleLeft;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }

        internal static Button CreateButton(Transform parent, string label, Color bg, float width, Action onClick, float height = 36f)
        {
            var go = new GameObject("Btn_" + label);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, height);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;

            var img = go.AddComponent<Image>();
            img.color = bg;
            var btn = go.AddComponent<VillageButton>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var tGo = new GameObject("Label");
            tGo.transform.SetParent(go.transform, false);
            var trt = tGo.AddComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f);
            trt.offsetMax = new Vector2(-6f, -2f);
            var txt = tGo.AddComponent<Text>();
            txt.font = UIFontHelper.GetJapaneseFont();
            txt.fontSize = 16;
            txt.resizeTextForBestFit = true;
            txt.resizeTextMinSize = 13;
            txt.resizeTextMaxSize = 16;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;
            VillageLabel.Bind(txt,label);
            VillageSkin.Style(btn, img, txt, bg);
            return btn;
        }
    }
}
