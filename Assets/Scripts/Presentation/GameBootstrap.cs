using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using EbiHakoniwa.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Root runtime bootstrapper connecting SimulationEngine, IsoMapRenderer, CameraController, UI, and Save/Pause lifecycle.
    /// Supports headless/windowed CLI automation flags for scale comparison, showcases, multi-aspect UI captures, and live perf benchmarks.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public SimulationEngine Sim { get; private set; }
        public SpriteCatalog Catalog { get; private set; }
        public float LastSimTickMs { get; private set; }

        private IsoMapRenderer _renderer;
        private CameraController _cameraCtrl;
        private HakoniwaUIManager _ui;
        private DevToolsPanel _devTools;
        private TaskbarOverlayController _taskbar;
        private Camera _cam;

        private float _simAccumulator;
        private const float FixedSimStep = 0.1f;
        private readonly Stopwatch _tickWatch = new Stopwatch();

        private string _captureScreenshotPath;
        private string _captureCharViewerPath;
        private string _captureScaleCompPath;
        private string _captureShowcaseDir;
        private string _captureStage1Dir;
        private string _captureMilestone3Dir;
        private string _perfSuiteCsvPath;
        private float _captureDelaySec = 2.0f;
        private bool _captureTriggered;
        private bool _isCaptureMode;
        private bool _disableAutoSimInUpdate;
        private bool _autoSaveSuppressed;
        private float _autoSaveTimer;
        private DateTime _lastActiveUtc;
        private float _activeTimeCheckAccum;
        private string _startupNotice;
        private double _pendingOfflineSeconds;

        public void NotifyManualSaveConfirmed()
        {
            _autoSaveSuppressed = false;
            _autoSaveTimer = 0f;
        }

        private void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            _lastActiveUtc = DateTime.UtcNow;
            ParseCaptureArgs();

            var config = GameConfigDatabase.LoadFromResources();
            bool dockPreview = OffscreenCapture && !string.IsNullOrEmpty(_captureMilestone3Dir);
            Sim = new SimulationEngine(config, 1001, useStagePace: !_isCaptureMode || dockPreview);

            if (!_isCaptureMode || dockPreview) Sim.BeginIntroduction();
            if (!_isCaptureMode &&
                (File.Exists(SaveManager.DefaultSavePath) ||
                 File.Exists(SaveManager.BackupPathFor(SaveManager.DefaultSavePath))))
            {
                bool loaded = SaveManager.TryLoadWithStatus(Sim, null, out var loadStatus, out string loadMsg);
                if (!loaded && (loadStatus == SaveLoadStatus.FailedCorrupt || loadStatus == SaveLoadStatus.FailedUnsupportedVersion))
                {
                    string qPath = SaveManager.QuarantineCorruptFile(SaveManager.DefaultSavePath);
                    _autoSaveSuppressed = true;
                    _startupNotice = $"既存セーブ保護のため自動保存を停止しました ({loadMsg})";
                    UnityEngine.Debug.LogWarning($"[GameBootstrap] {loadMsg} (quarantined: {qPath})");
                }
                else if (loaded)
                {
                    if (loadStatus == SaveLoadStatus.LoadedFromBackup)
                        _startupNotice = loadMsg;

                    if (DateTime.TryParse(
                            SaveManager.LastLoadedSavedAtIso,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind,
                            out DateTime savedAtUtc))
                    {
                        double elapsed = (DateTime.UtcNow - savedAtUtc.ToUniversalTime()).TotalSeconds;
                        if (elapsed > 1.0 && Sim.SimSpeed > 0f)
                        {
                            if (elapsed < 60.0)
                            {
                                Sim.ApplyOfflineProgress(elapsed);
                                var sum = Sim.LastOfflineSummary;
                                if (sum != null && sum.SimulatedSeconds >= 60f)
                                    _startupNotice = $"不在中 {Mathf.RoundToInt(sum.SimulatedSeconds / 60f)}分経過 (誕生+{sum.ShrimpBorn}, 建物+{sum.BuildingsCompleted})";
                            }
                            else
                            {
                                _pendingOfflineSeconds = elapsed;
                            }
                        }
                    }
                }
            }

            Catalog = new SpriteCatalog();
            Catalog.Load();

            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
                _cam.orthographic = true;
                _cam.backgroundColor = new Color(0.16f, 0.23f, 0.30f, 1f);
                _cam.clearFlags = CameraClearFlags.SolidColor;
            }

            _renderer = gameObject.AddComponent<IsoMapRenderer>();
            _renderer.Initialize(Sim, Catalog, _cam);

            _cameraCtrl = gameObject.AddComponent<CameraController>();
            _cameraCtrl.Initialize(_cam, Sim, _renderer);
            if (_isCaptureMode)
                _cameraCtrl.CenterOnGrid(31.2f, 30.8f, 3.6f);

            _devTools = gameObject.AddComponent<DevToolsPanel>();
            _devTools.Initialize(Sim, Catalog, _renderer, this);

            _taskbar = gameObject.AddComponent<TaskbarOverlayController>();
            if (!_isCaptureMode)
            {
                int worldMask = _cam.cullingMask;
                _taskbar.OnTaskbarModeChanged += dock => _cam.cullingMask = dock ? 0 : worldMask;
            }

            _ui = gameObject.AddComponent<HakoniwaUIManager>();
            _ui.Initialize(Sim, Catalog, _cameraCtrl, _renderer, _devTools, _taskbar, _isCaptureMode);
            if (!string.IsNullOrEmpty(_startupNotice))
                _ui.ShowToast(_startupNotice);

            _renderer.SyncVisuals();

            if (!_isCaptureMode && _pendingOfflineSeconds >= 60.0)
                StartCoroutine(RunStartupOfflineRoutine());

            if (_isCaptureMode)
            {
                if (!string.IsNullOrEmpty(_perfSuiteCsvPath))
                    StartCoroutine(RunLivePerfSuiteRoutine());
                else if (!string.IsNullOrEmpty(_captureScaleCompPath))
                    StartCoroutine(CaptureScaleComparisonRoutine());
                else if (!string.IsNullOrEmpty(_captureStage1Dir))
                    StartCoroutine(CaptureStage1DirRoutine());
                else if (!string.IsNullOrEmpty(_captureMilestone3Dir))
                    StartCoroutine(CaptureMilestone3DirRoutine());
                else if (!string.IsNullOrEmpty(_captureShowcaseDir))
                    StartCoroutine(CaptureShowcaseDirRoutine());
                else
                    StartCoroutine(CaptureScreenshotsRoutine());
            }
        }

        private void ParseCaptureArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-captureScreenshot")
                {
                    _captureScreenshotPath = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-captureCharViewer")
                {
                    _captureCharViewerPath = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-captureScaleComparison")
                {
                    _captureScaleCompPath = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-captureShowcaseDir")
                {
                    _captureShowcaseDir = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-captureStage1Dir")
                {
                    _captureStage1Dir = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-captureMilestone3Dir")
                {
                    _captureMilestone3Dir = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-runPerfSuite")
                {
                    _perfSuiteCsvPath = args[i + 1];
                    _isCaptureMode = true;
                }
                else if (args[i] == "-captureDelay" && float.TryParse(args[i + 1], out float d))
                {
                    _captureDelaySec = Mathf.Max(0.3f, d);
                }
            }
        }

        // A hidden desktop window can have an empty back buffer. Render the canvas with the camera for capture runs.
        private Texture2D CaptureOffscreen()
        {
            var canvas = _ui.GetComponentInChildren<Canvas>();
            var mode = canvas.renderMode;
            var cameraBefore = canvas.worldCamera;
            var distance = canvas.planeDistance;
            var order = canvas.sortingOrder;
            var target = _cam.targetTexture;
            var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
            try
            {
                _cam.targetTexture = rt;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _cam;
                canvas.sortingOrder = 32000;
                canvas.planeDistance = _cam.nearClipPlane + 1;
                Canvas.ForceUpdateCanvases();
                _cam.Render();
                RenderTexture.active = rt;
                var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                image.Apply();
                return image;
            }
            finally
            {
                RenderTexture.active = active;
                _cam.targetTexture = target;
                canvas.worldCamera = cameraBefore;
                canvas.planeDistance = distance;
                canvas.renderMode = mode;
                canvas.sortingOrder = order;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private bool OffscreenCapture => Array.IndexOf(Environment.GetCommandLineArgs(), "-captureOffscreen") >= 0;

        private IEnumerator SaveFramePng(string path)
        {
            yield return new WaitForEndOfFrame();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tex = OffscreenCapture ? CaptureOffscreen() : ScreenCapture.CaptureScreenshotAsTexture();
            byte[] png = tex.EncodeToPNG();
            Destroy(tex);
            File.WriteAllBytes(path, png);
        }

        private IEnumerator CaptureScreenshotsRoutine()
        {
            if (_captureTriggered) yield break;
            _captureTriggered = true;

            yield return new WaitForSeconds(_captureDelaySec);

            if (!string.IsNullOrEmpty(_captureScreenshotPath))
                yield return SaveFramePng(_captureScreenshotPath);

            if (!string.IsNullOrEmpty(_captureCharViewerPath))
            {
                _devTools.OpenCharacterViewerForCapture(1);
                yield return new WaitForSeconds(0.25f);
                yield return SaveFramePng(_captureCharViewerPath);
            }

            Application.Quit();
        }

        private IEnumerator CaptureScaleComparisonRoutine()
        {
            if (_captureTriggered) yield break;
            _captureTriggered = true;
            _disableAutoSimInUpdate = true;

            if (_ui != null) _ui.enabled = false;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                c.gameObject.SetActive(false);

            Sim.InitializeNewWorld(1001);
            // Clear a dedicated showcase meadow strip around (12..24, 12..24)
            for (int y = 10; y <= 24; y++)
            {
                for (int x = 10; x <= 26; x++)
                {
                    Sim.Map.SetTerrain(x, y, TerrainType.Grass, 0);
                }
            }
            for (int rx = 14; rx <= 22; rx++) Sim.Map.SetTerrain(rx, 17, TerrainType.Road, 0);
            Sim.Map.RebuildNodeIndices();

            // Place 1x1 House, 2x2 Factory, and 3x3 Warehouse footprint guide on separate row y=14
            Sim.PlaceBuildingImmediate("house", 14, 14, BuildingState.Active);
            Sim.PlaceBuildingImmediate("factory", 17, 13, BuildingState.Active);
            var ref3x3 = Sim.PlaceBuildingImmediate("warehouse", 21, 13, BuildingState.Active);

            // Clear normal shrimp pool so we render controlled comparison sprites
            Sim.SetPopulationForBenchmark(1);
            Sim.Shrimp.Clear();
            _renderer.RefreshAfterWorldReset();
            _renderer.SyncVisuals();

            // Build dedicated comparison objects for scales 1.00, 0.85, 0.75 (adopted), 0.68 and 3x3 footprint visual
            var compRoot = new GameObject("ScaleComparisonRoot");
            float[] scales = { 1.00f, 0.85f, 0.75f, 0.68f };
            string[] scaleLabels = { "えび 1.00\n(64x64)", "えび 0.85", "えび 0.75 [採用]", "えび 0.68" };
            Vector2[] pos =
            {
                IsoMath.GridToWorld(14.0f, 16.4f),
                IsoMath.GridToWorld(16.0f, 16.4f),
                IsoMath.GridToWorld(18.0f, 16.4f),
                IsoMath.GridToWorld(20.0f, 16.4f),
            };

            Sprite shrimpSw = Catalog.GetShrimpFrame("ebifly", IsoDirection.SW, ShrimpMotion.Idle, 0f, 6f);
            for (int i = 0; i < scales.Length; i++)
            {
                var go = new GameObject($"CompShrimp_{i}");
                go.transform.SetParent(compRoot.transform, false);
                go.transform.position = new Vector3(pos[i].x, pos[i].y, 0f);
                go.transform.localScale = new Vector3(scales[i], scales[i], 1f);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = shrimpSw;
                sr.sortingOrder = 5000;
            }

            // Highlight 3x3 tile footprint beneath ref3x3 building + slightly enlarged visual comparison
            for (int dy = 0; dy < 3; dy++)
            {
                for (int dx = 0; dx < 3; dx++)
                {
                    Vector2 twp = IsoMath.GridToWorld(20.5f + dx, 12.5f + dy);
                    var mgo = new GameObject($"Pad3x3_{dx}_{dy}");
                    mgo.transform.SetParent(compRoot.transform, false);
                    mgo.transform.position = new Vector3(twp.x, twp.y, 0f);
                    var msr = mgo.AddComponent<SpriteRenderer>();
                    msr.sprite = Catalog.GetStaticSprite("stage_plot_frame");
                    msr.color = new Color(0.95f, 0.85f, 0.35f, 0.75f);
                    msr.sortingOrder = -3500;
                }
            }
            if (ref3x3 != null)
            {
                // Add an extra 3x3 scaled building visual beside warehouse center for size comparison
                var b3Go = new GameObject("Building3x3Preview");
                b3Go.transform.SetParent(compRoot.transform, false);
                Vector2 b3Wp = IsoMath.GridToWorld(21.5f, 13.5f);
                b3Go.transform.position = new Vector3(b3Wp.x, b3Wp.y, 0f);
                b3Go.transform.localScale = new Vector3(1.38f, 1.38f, 1f);
                var b3Sr = b3Go.AddComponent<SpriteRenderer>();
                b3Sr.sprite = Catalog.GetStaticSprite("bldg_warehouse");
                b3Sr.sortingOrder = 4900;
            }

            _cameraCtrl.CenterOnGrid(17.8f, 15.2f, 3.3f);
            _renderer.SyncVisuals();

            // Create crisp comparison label overlay canvas
            var canvasGo = new GameObject("ComparisonOverlayCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);

            AddWorldLabel(canvasGo.transform, "縮尺・建物サイズ比較 (PPU=64, 地形タイル=64x32)", new Vector2(0.5f, 0.94f), 20, new Color(1f, 0.94f, 0.65f));
            AddWorldLabelAtWorldPos(canvasGo.transform, "1x1 (えびの家 96px)", IsoMath.GridToWorld(14f, 13.3f) + new Vector2(0f, 1.35f), 15, Color.white);
            AddWorldLabelAtWorldPos(canvasGo.transform, "2x2 (生産工場 128px)", IsoMath.GridToWorld(17.5f, 13.5f) + new Vector2(0f, 1.75f), 15, Color.white);
            AddWorldLabelAtWorldPos(canvasGo.transform, "3x3 拡大比較参考 (1.38x)", IsoMath.GridToWorld(21.5f, 13.5f) + new Vector2(0f, 2.0f), 15, new Color(0.95f, 0.88f, 0.45f));

            for (int i = 0; i < scales.Length; i++)
            {
                Color c = i == 2 ? new Color(0.45f, 1f, 0.65f) : Color.white;
                AddWorldLabelAtWorldPos(canvasGo.transform, scaleLabels[i], pos[i] + new Vector2(0f, -0.58f), 14, c);
            }

            yield return null;
            yield return null;
            yield return SaveFramePng(_captureScaleCompPath);
            Application.Quit();
        }

        private IEnumerator CaptureShowcaseDirRoutine()
        {
            if (_captureTriggered) yield break;
            _captureTriggered = true;
            _disableAutoSimInUpdate = true;

            Directory.CreateDirectory(_captureShowcaseDir);
            string birthDir = Path.Combine(_captureShowcaseDir, "birth_frames");
            string demoDir = Path.Combine(_captureShowcaseDir, "demo_frames");
            Directory.CreateDirectory(birthDir);
            Directory.CreateDirectory(demoDir);

            // Set up a tidy interconnected village with PixelLab roads + buildings
            Sim.InitializeNewWorld(1001);
            for (int x = 27; x <= 35; x++) Sim.Map.SetTerrain(x, 30, TerrainType.Road, 0);
            for (int y = 27; y <= 35; y++) Sim.Map.SetTerrain(32, y, TerrainType.Road, 0);
            Sim.Map.RebuildNodeIndices();

            Sim.PlaceBuildingImmediate("lumbermill", 28, 32, BuildingState.Active);
            Sim.PlaceBuildingImmediate("farm", 25, 29, BuildingState.Active);

            // 4 construction stage sites cleanly visible around the plaza
            var bStage1 = Sim.PlaceBuildingImmediate("mill", 36, 30, BuildingState.Planned);
            var bStage2 = Sim.PlaceBuildingImmediate("house", 36, 33, BuildingState.UnderConstruction);
            if (bStage2 != null) bStage2.AddDelivered("lumber", 3);
            var bStage3 = Sim.PlaceBuildingImmediate("house", 26, 34, BuildingState.UnderConstruction);
            if (bStage3 != null)
            {
                bStage3.AddDelivered("lumber", 6);
                bStage3.BuildProgress = bStage3.BuildTimeSec * 0.25f;
            }
            var bStage4 = Sim.PlaceBuildingImmediate("waterworks", 31, 35, BuildingState.UnderConstruction);
            if (bStage4 != null)
            {
                bStage4.AddDelivered("lumber", 6);
                bStage4.AddDelivered("raw_stone", 4);
                bStage4.BuildProgress = bStage4.BuildTimeSec * 0.72f;
            }

            // Enrich showcase behaviors
            Sim.Shrimp[0].GridPos = new Vector2(30.8f, 30.0f);
            Sim.Shrimp[0].Facing = IsoDirection.SW;
            Sim.Shrimp[0].CarriedResourceId = "lumber";
            Sim.Shrimp[0].CarriedAmount = 2;
            Sim.Shrimp[0].ActivityState = ShrimpActivityState.MovingToDeliver;
            Sim.Shrimp[0].Motion = ShrimpMotion.Carry;
            Sim.Shrimp[0].StatusText = "木材を運搬中";

            Sim.Shrimp[1].GridPos = new Vector2(27.5f, 31.2f);
            Sim.Shrimp[1].Facing = IsoDirection.SE;
            Sim.Shrimp[1].ActivityState = ShrimpActivityState.GatheringNode;
            Sim.Shrimp[1].Motion = ShrimpMotion.Gather;
            Sim.Shrimp[1].StatusText = "資源を採集中";

            Sim.Shrimp[2].GridPos = new Vector2(33.2f, 32.0f);
            Sim.Shrimp[2].Facing = IsoDirection.SW;
            Sim.Shrimp[2].ActivityState = ShrimpActivityState.Building;
            Sim.Shrimp[2].Motion = ShrimpMotion.Build;
            Sim.Shrimp[2].StatusText = "建築作業中";

            // Add 2 extra showcase shrimp (sleep & hungry emotes)
            var sSleep = Sim.CreateShrimp("ebifly", new Vector2(34.2f, 33.4f));
            sSleep.ActivityState = ShrimpActivityState.Sleeping;
            sSleep.Motion = ShrimpMotion.Sleep;
            sSleep.StatusText = "睡眠中";

            // Start an active Factory order so operating + doorway birth can be captured cleanly
            var factory = Sim.Buildings.Find(b => b.DefId == "factory");
            if (factory != null)
            {
                Sim.AddToAnyWarehouse("koromo_flour", 20);
                Sim.AddToAnyWarehouse("purupuru_water", 20);
                Sim.AddToAnyWarehouse("life_crystal", 6);
                Sim.Factory.TryEnqueueShrimp(Sim, factory.InstanceId, "ebifly", out _);
                if (Sim.Factory.Queue.Count > 0)
                    Sim.Factory.Queue[0].ProgressSec = Sim.Factory.Queue[0].DurationSec * 0.78f;
            }

            _renderer.RefreshAfterWorldReset();
            _renderer.RefreshRoadNetwork();

            // 1. Overview shot
            _cameraCtrl.CenterOnGrid(31.2f, 31.4f, 4.1f);
            _renderer.SyncVisuals();
            yield return SaveFramePng(Path.Combine(_captureShowcaseDir, "unity_overview_hakoniwa.png"));

            // 2. Closeup shot
            _cameraCtrl.CenterOnGrid(30.4f, 30.8f, 1.9f);
            _renderer.SyncVisuals();
            yield return SaveFramePng(Path.Combine(_captureShowcaseDir, "unity_closeup_hakoniwa.png"));

            // 3. Construction stages shot
            _cameraCtrl.CenterOnGrid(32.5f, 33.2f, 3.0f);
            _renderer.SyncVisuals();
            yield return SaveFramePng(Path.Combine(_captureShowcaseDir, "unity_construction_stages.png"));

            // 4. Carry & Gather & Sleep Emotes shot
            _cameraCtrl.CenterOnGrid(30.6f, 31.2f, 2.25f);
            for (int f = 0; f < 4; f++)
            {
                foreach (var sh in Sim.Shrimp) sh.AnimTime += 0.14f;
                _renderer.SyncVisuals();
                yield return null;
            }
            yield return SaveFramePng(Path.Combine(_captureShowcaseDir, "unity_carry_and_gather.png"));

            // 5. Factory operating & doorway birth sequence
            _cameraCtrl.CenterOnGrid(29.2f, 29.8f, 2.3f);
            _renderer.SyncVisuals();
            yield return SaveFramePng(Path.Combine(_captureShowcaseDir, "unity_factory_operating.png"));

            for (int f = 0; f < 24; f++)
            {
                Sim.Tick(0.18f);
                _renderer.SyncVisuals();
                yield return SaveFramePng(Path.Combine(birthDir, $"birth_{f:00}.png"));
            }

            // 6. Live autonomous colony loop frames for gameplay_demo_loop.gif
            Sim.InitializeNewWorld(1001);
            for (int x = 28; x <= 34; x++) Sim.Map.SetTerrain(x, 30, TerrainType.Road, 0);
            Sim.Map.RebuildNodeIndices();
            Sim.PlaceBuildingImmediate("lumbermill", 28, 32, BuildingState.Active);
            Sim.PlaceBuildingImmediate("house", 35, 31, BuildingState.UnderConstruction)?.AddDelivered("lumber", 6);
            var fam = Sim.Buildings.Find(b => b.DefId == "factory");
            if (fam != null) Sim.Factory.TryEnqueueShrimp(Sim, fam.InstanceId, "ebifly", out _);
            _renderer.RefreshAfterWorldReset();
            _cameraCtrl.CenterOnGrid(31.2f, 31.0f, 3.3f);

            for (int f = 0; f < 30; f++)
            {
                Sim.Tick(0.25f);
                _renderer.SyncVisuals();
                yield return SaveFramePng(Path.Combine(demoDir, $"demo_{f:00}.png"));
            }

            Application.Quit();
        }

        private IEnumerator CaptureStage1DirRoutine()
        {
            if (_captureTriggered) yield break;
            _captureTriggered = true;
            _disableAutoSimInUpdate = true;

            Directory.CreateDirectory(_captureStage1Dir);

            Sim.InitializeNewWorld(1001);
            // Expand surface waterways to show flowing cross + branch and sample buildings
            for (int x = 25; x <= 38; x++) Sim.Map.Waterways.SetWaterway(x, 30, WaterwayLayer.Surface, true);
            for (int y = 26; y <= 36; y++) Sim.Map.Waterways.SetWaterway(32, y, WaterwayLayer.Surface, true);
            for (int x = 28; x <= 32; x++) Sim.Map.Waterways.SetWaterway(x, 34, WaterwayLayer.Surface, true);

            Sim.PlaceBuildingImmediate("lumbermill", 28, 32, BuildingState.Active);
            Sim.PlaceBuildingImmediate("house", 35, 32, BuildingState.Active);

            // Unlock one upgrade so UpgradeModal shows unlocked state + bonus badge cleanly
            Sim.Upgrades.TryUnlock(Sim, "ebifly_t1_swim", out _);

            // Spawn one of each specialist role shrimp plus extra workers to demonstrate congestion & immobilization
            var cmd = Sim.CreateShrimp("commander_ebi", new Vector2(31.2f, 30.0f));
            cmd.Facing = IsoDirection.SW;
            cmd.Motion = ShrimpMotion.Walk;
            cmd.StatusText = "建築計画を巡回中";

            var trf = Sim.CreateShrimp("traffic_ebi", new Vector2(32.0f, 32.0f));
            trf.Facing = IsoDirection.SE;
            trf.Motion = ShrimpMotion.Build;
            trf.StatusText = "水路を整備中";

            var mama = Sim.CreateShrimp("mama_ebi", new Vector2(29.0f, 30.0f));
            mama.Facing = IsoDirection.NW;
            mama.Motion = ShrimpMotion.Idle;
            mama.StatusText = "増産準備中";

            // Cluster 4 shrimp onto tile (32, 30) so congestion triggers fx_jam & amber/red highlight
            for (int k = 0; k < 4; k++)
            {
                var crowded = Sim.CreateShrimp("ebifly", new Vector2(32.0f + (k - 1.5f) * 0.12f, 30.0f));
                crowded.Facing = IsoDirection.SW;
                crowded.Motion = ShrimpMotion.Walk;
                crowded.StatusText = "水路混雑中";
            }

            // One immobilized shrimp visibly waiting for care/rest
            var tired = Sim.CreateShrimp("ebifly", new Vector2(34.2f, 31.2f));
            tired.Stamina = 0f;
            tired.Dissatisfaction = 72f;
            tired.IsImmobilized = true;
            tired.ActivityState = ShrimpActivityState.Immobilized;
            tired.Motion = ShrimpMotion.Idle;
            tired.StatusText = "疲労で動けません";

            // Rebuild live occupancy counts for waterway congestion visuals
            Sim.Map.Waterways.BeginOccupancyFrame(0f);
            foreach (var sh in Sim.Shrimp)
            {
                Sim.Map.Waterways.RecordAgentPresence(
                    Mathf.RoundToInt(sh.GridPos.x),
                    Mathf.RoundToInt(sh.GridPos.y),
                    sh.CurrentLayer,
                    0f);
            }

            _renderer.RefreshAfterWorldReset();
            _cameraCtrl.CenterOnGrid(31.5f, 30.8f, 3.6f);
            _renderer.SyncVisuals();
            yield return null;
            yield return null;

            // 1. Stage 1 Overview (Waterways, Congestion Jam, Roles, Immobilized Emote)
            yield return SaveFramePng(Path.Combine(_captureStage1Dir, "stage1_overview.png"));

            // 2. Species Upgrade Tree Modal
            _ui.OpenCaptureView("upgrades");
            yield return null;
            yield return null;
            yield return SaveFramePng(Path.Combine(_captureStage1Dir, "stage1_upgrades_modal.png"));

            // 3. Automation Policy & Roles Modal
            _ui.OpenCaptureView("automation");
            yield return null;
            yield return null;
            yield return SaveFramePng(Path.Combine(_captureStage1Dir, "stage1_auto_modal.png"));

            // 4. Desktop Taskbar Mode Mini HUD
            _ui.OpenCaptureView("taskbar");
            yield return null;
            yield return null;
            yield return SaveFramePng(Path.Combine(_captureStage1Dir, "stage1_taskbar_mode.png"));

            Application.Quit();
        }

        private IEnumerator CaptureMilestone3DirRoutine()
        {
            if (_captureTriggered) yield break;
            _captureTriggered = true;
            _disableAutoSimInUpdate = true;

            Directory.CreateDirectory(_captureMilestone3Dir);
            Sim.InitializeNewWorld(1001);

            if (Screen.width <= 600 || OffscreenCapture)
            {
                if (OffscreenCapture)
                {
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-captureWork") >= 0)
                    {
                        var worker = Sim.Shrimp[0];
                        worker.GridPos = new Vector2(25,26);
                        worker.Stamina = 65;
                        worker.Dissatisfaction = 23;
                        worker.Hunger = 32;
                        worker.Fatigue = 45;
                        worker.Motion = ShrimpMotion.Carry;
                        worker.Facing = IsoDirection.SE;
                        worker.ActivityState = ShrimpActivityState.MovingToDeliver;
                        worker.CarriedResourceId = "raw_wood";
                        worker.CarriedAmount = 2;
                        worker.StatusText = "原木を運搬中";
                        _cameraCtrl.CenterOnGrid(25,26,2);
                        _renderer.RefreshAfterWorldReset();
                        _ui.OpenCaptureView("care");
                        _renderer.SnapshotResidents();
                        worker.GridPos += Vector2.right * .3f;
                        for (int i=0; i<=6; i++)
                        {
                            _renderer.SyncVisuals(i/6f);
                            yield return null;
                            yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, $"carry{i}.png"));
                        }
                        _ui.OpenCaptureView("jobs");
                        yield return new WaitForSecondsRealtime(.4f);
                        yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"jobs.png"));
                        Application.Quit();
                        yield break;
                    }
                    var mill=Sim.Buildings.Find(b=>b.DefId=="lumbermill");
                    if (mill!=null) Sim.TryDemolishBuilding(mill.InstanceId,out _,out _);
                    var stock=Sim.Buildings.Find(b=>b.DefId=="warehouse");
                    stock.LocalStorage.Clear();
                    stock.AddStored("raw_wood",130);
                    stock.AddStored("raw_water",154);
                    stock.AddStored("raw_stone",158);
                    stock.AddStored("lumber",4);
                    stock.AddStored("purupuru_water",3);
                    _renderer.RefreshAfterWorldReset();
                    _renderer.SyncVisuals();
                    _ui.PreviewLongHint();
                    yield return null;
                    yield return null;
                    yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"stock.png"));
                    _ui.PreviewLongHint(false);
                    Sim.InitializeNewWorld(1001);
                    _renderer.RefreshAfterWorldReset();
                    _renderer.SyncVisuals();
                    Sim.BeginIntroduction();
                    yield return new WaitForSecondsRealtime(.6f);
                    yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, "overview.png"));
                    foreach (string view in new[]{"language","stock","normal","construction","factory","language"})
                    {
                        _ui.OpenCaptureView(view);
                        yield return new WaitForSecondsRealtime(.45f);
                        yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"intro-"+view+(Sim.CanBuild?"-2":"-1")+".png"));
                    }
                    Sim.InitializeNewWorld(1001);
                    _renderer.RefreshAfterWorldReset();
                    _renderer.SyncVisuals();
                    foreach (string mode in new[] {"upgrades","factory","construction","tracking","normal"})
                    {
                        _ui.OpenCaptureView(mode);
                        if (mode=="tracking") _cameraCtrl.SetFollowShrimp(Sim.Shrimp[0].Id);
                        if (mode=="normal")
                        {
                            _cameraCtrl.EnterBuildMode("house");
                            if (_cameraCtrl.FollowShrimpId >= 0) throw new System.InvalidOperationException("Placement retained follow target");
                            _cameraCtrl.ExitBuildMode();
                            _cameraCtrl.enabled=false;
                            _cameraCtrl.Rotate(1);
                            _cameraCtrl.AdvanceRotation(CameraController.TurnSeconds*.5f);
                            _renderer.SyncVisuals();
                            yield return null;
                            yield return null;
                            yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"turn45.png"));
                            _cameraCtrl.AdvanceRotation(CameraController.TurnSeconds*.5f);
                            _cameraCtrl.enabled=true;
                            _renderer.SeeThrough=true;
                            for (int i=0;i<150;i++) Sim.Tick(.1f);
                            _renderer.SyncVisuals();
                        }
                        yield return new WaitForSecondsRealtime(.45f);
                        yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, mode+".png"));
                    }
                    _cameraCtrl.Rotate(-1);
                    _cameraCtrl.AdvanceRotation(CameraController.TurnSeconds);
                    _renderer.SeeThrough=false;
                }
                Sim.TriggerCozyVillageEvent();
                _ui.OpenCaptureView("taskbar");
                _renderer.RefreshAfterWorldReset();
                _renderer.SyncVisuals();
                yield return null;
                yield return null;
                yield return null;
                int restoreWidth = Mathf.Max(Screen.width, TaskbarOverlayController.MinWidth);
                int restoreHeight = Mathf.Max(Screen.height, TaskbarOverlayController.MinHeight);
                foreach (var size in new[] { new Vector2Int(960,220), new Vector2Int(540,180) })
                {
                    Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                    yield return new WaitForSecondsRealtime(.5f);
                    yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, $"taskbar_{Screen.width}x{Screen.height}.png"));
                }
                _ui.OpenCaptureView("normal");
                Screen.SetResolution(restoreWidth,restoreHeight,FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(.5f);
            }
            else
            {
                _cameraCtrl.CenterOnGrid(27.5f, 31.5f, 5.5f);
                var data = Sim.CaptureSaveData();
                data.timeOfDay = 0.50f;

                data.day = 1;
                Sim.RestoreFromSaveData(data);
                _renderer.RefreshAfterWorldReset();
                _renderer.SyncVisuals();
                yield return new WaitForSecondsRealtime(0.30f);
                yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, "season_spring.png"));

                data.day = 15;
                Sim.RestoreFromSaveData(data);
                _renderer.SyncVisuals();
                yield return new WaitForSecondsRealtime(0.30f);
                yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, "season_autumn.png"));

                data.day = 22;
                Sim.RestoreFromSaveData(data);
                _renderer.SyncVisuals();
                yield return new WaitForSecondsRealtime(0.30f);
                yield return SaveFramePng(Path.Combine(_captureMilestone3Dir, "season_winter.png"));
            }

            Application.Quit();
        }

        private IEnumerator RunLivePerfSuiteRoutine()
        {
            if (_captureTriggered) yield break;
            _captureTriggered = true;
            _disableAutoSimInUpdate = true;

            int[] populations = { 3, 10, 30, 50, 100, 300, 500 };
            var sb = new StringBuilder();
            sb.AppendLine("population,avg_fps,avg_frame_ms,avg_sim_ms,avg_path_ms,managed_mem_mb,gc_gen0_delta,visible_shrimp,offscreen_shrimp");

            _cameraCtrl.CenterOnGrid(31.5f, 31.0f, 4.5f);

            foreach (int pop in populations)
            {
                Sim.InitializeNewWorld(1001);
                Sim.SetPopulationForBenchmark(pop);
                // Spread agents across visible + wider map so culling behavior is realistic
                for (int i = 0; i < Sim.Shrimp.Count; i++)
                {
                    if (i >= 100 && i % 3 == 0)
                    {
                        float ox = 10 + (i * 7) % 44;
                        float oy = 10 + (i * 11) % 44;
                        if (Sim.Map.GetTile(Mathf.RoundToInt(ox), Mathf.RoundToInt(oy)).IsWalkable)
                            Sim.Shrimp[i].GridPos = new Vector2(ox, oy);
                    }
                }
                _renderer.RefreshAfterWorldReset();

                // Warmup 10 frames
                for (int w = 0; w < 10; w++)
                {
                    Sim.Tick(FixedSimStep);
                    _renderer.SyncVisuals();
                    yield return null;
                }

                int gcBefore = GC.CollectionCount(0);
                double sumFrameMs = 0.0;
                double sumSimMs = 0.0;
                double sumPathMs = 0.0;
                long sumVis = 0;
                long sumOff = 0;
                const int measuredFrames = 90;

                for (int f = 0; f < measuredFrames; f++)
                {
                    _tickWatch.Restart();
                    Sim.Tick(FixedSimStep);
                    _tickWatch.Stop();
                    sumSimMs += _tickWatch.Elapsed.TotalMilliseconds;
                    sumPathMs += Sim.Pathfinder.LastSearchMs;

                    _renderer.SyncVisuals();
                    yield return null;

                    sumFrameMs += Time.unscaledDeltaTime * 1000.0;
                    sumVis += _renderer.VisibleShrimpCount;
                    sumOff += _renderer.OffscreenShrimpCount;
                }

                int gcDelta = GC.CollectionCount(0) - gcBefore;
                double avgFrameMs = sumFrameMs / measuredFrames;
                double avgFps = avgFrameMs > 0.01 ? 1000.0 / avgFrameMs : 0.0;
                double avgSimMs = sumSimMs / measuredFrames;
                double avgPathMs = sumPathMs / measuredFrames;
                double memMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
                double avgVis = (double)sumVis / measuredFrames;
                double avgOff = (double)sumOff / measuredFrames;

                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1:F2},{2:F3},{3:F3},{4:F3},{5:F2},{6},{7:F1},{8:F1}",
                    pop, avgFps, avgFrameMs, avgSimMs, avgPathMs, memMb, gcDelta, avgVis, avgOff));
            }

            string dir = Path.GetDirectoryName(_perfSuiteCsvPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_perfSuiteCsvPath, sb.ToString(), new UTF8Encoding(false));
            Application.Quit();
        }

        private void AddWorldLabel(Transform parent, string text, Vector2 normPos, int size, Color color)
        {
            var go = new GameObject("Lbl");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = normPos;
            rt.anchorMax = normPos;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(720f, 36f);
            var t = go.AddComponent<Text>();
            t.font = UIFontHelper.GetJapaneseFont();
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.text = text;
        }

        private void AddWorldLabelAtWorldPos(Transform parent, string text, Vector2 worldPos, int size, Color color)
        {
            Vector3 sp = _cam.WorldToScreenPoint(new Vector3(worldPos.x, worldPos.y, 0f));
            Vector2 norm = new Vector2(sp.x / Screen.width, sp.y / Screen.height);
            AddWorldLabel(parent, text, norm, size, color);
        }

        private IEnumerator RunStartupOfflineRoutine()
        {
            double elapsed = _pendingOfflineSeconds;
            _pendingOfflineSeconds = 0.0;
            Sim.BeginOfflineProgress(elapsed);
            if (_ui != null)
                _ui.SetLoadingOverlay(true, 0f, "不在中の箱庭を計算中... (0%)");

            while (Sim.IsOfflineProgressRunning)
            {
                Sim.StepOfflineProgress(600);
                if (_ui != null)
                {
                    int pct = Mathf.RoundToInt(Sim.OfflineProgress01 * 100f);
                    _ui.SetLoadingOverlay(true, Sim.OfflineProgress01, $"不在中の箱庭を計算中... ({pct}%)");
                }
                yield return null;
            }

            if (_ui != null)
                _ui.SetLoadingOverlay(false, 1f, "");
            _renderer?.SyncVisuals();
            var sum = Sim.LastOfflineSummary;
            if (_ui != null && sum != null && sum.SimulatedSeconds >= 60f)
                _ui.ShowNewspaper();
        }

        private void Update()
        {
            if (Sim == null || _disableAutoSimInUpdate || Sim.IsOfflineProgressRunning) return;

            _activeTimeCheckAccum += Time.unscaledDeltaTime;
            if (_activeTimeCheckAccum >= 1.0f)
            {
                _activeTimeCheckAccum = 0f;
                _lastActiveUtc = DateTime.UtcNow;
            }

            if (!_isCaptureMode && !_autoSaveSuppressed)
            {
                _autoSaveTimer += Time.unscaledDeltaTime;
                if (_autoSaveTimer >= 60f)
                {
                    _autoSaveTimer = 0f;
                    SaveManager.SaveAtomic(Sim);
                }
            }

            if (Sim.SimSpeed > 0f)
            {
                _simAccumulator += Mathf.Min(Time.deltaTime, 0.1f) * Sim.SimSpeed;
                int steps = 0;
                _tickWatch.Restart();
                while (_simAccumulator >= FixedSimStep && steps < 8)
                {
                    if (!_taskbar.IsTaskbarMode && _simAccumulator - FixedSimStep < FixedSimStep)
                        _renderer.SnapshotResidents();
                    Sim.Tick(FixedSimStep);
                    _simAccumulator -= FixedSimStep;
                    steps++;
                }
                _tickWatch.Stop();
                if (steps > 0)
                    LastSimTickMs = (float)_tickWatch.Elapsed.TotalMilliseconds / steps;
            }

            if (!_taskbar.IsTaskbarMode)
                _renderer.SyncVisuals(Sim.SimSpeed > 0 ? _simAccumulator / FixedSimStep : 1f);
        }

        private void ApplyWallClockGapIfSuspended()
        {
            if (Sim == null || _isCaptureMode || _disableAutoSimInUpdate) return;
            double gap = (DateTime.UtcNow - _lastActiveUtc).TotalSeconds;
            _lastActiveUtc = DateTime.UtcNow;
            if (gap > 5.0 && Sim.SimSpeed > 0f)
            {
                Sim.ApplyOfflineProgress(gap);
                _renderer?.SyncVisuals();
                var sum = Sim.LastOfflineSummary;
                if (_ui != null && sum != null && sum.SimulatedSeconds >= 60f)
                    _ui.ShowToast("えび村かわら版を更新しました");
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                ApplyWallClockGapIfSuspended();
            else if (Sim != null && !_isCaptureMode && !_autoSaveSuppressed)
                SaveManager.SaveAtomic(Sim);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                if (Sim != null && !_isCaptureMode && !_autoSaveSuppressed)
                    SaveManager.SaveAtomic(Sim);
            }
            else
            {
                ApplyWallClockGapIfSuspended();
            }
        }

        private void OnApplicationQuit()
        {
            if (Sim != null && !_isCaptureMode && !_autoSaveSuppressed)
                SaveManager.SaveAtomic(Sim);
        }
    }
}
