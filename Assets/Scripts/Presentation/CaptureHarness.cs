#if UNITY_EDITOR || DEVELOPMENT_BUILD || EBI_CAPTURE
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
    internal sealed class CaptureHarness
    {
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
        private readonly Stopwatch _tickWatch = new Stopwatch();
        private SimulationEngine Sim;
        private SpriteCatalog Catalog;
        private Camera _cam;
        private CameraController _cameraCtrl;
        private HakoniwaUIManager _ui;
        private DevToolsPanel _devTools;
        private IsoMapRenderer _renderer;

        internal CaptureHarness() => ParseCaptureArgs();
        internal bool Enabled => _isCaptureMode;
        private string _matureVillage;
        internal bool StagePreview => _matureVillage != null || (OffscreenCapture && !string.IsNullOrEmpty(_captureMilestone3Dir));
        internal bool ManualTicks => Enabled && (_perfSuiteCsvPath != null || _captureScaleCompPath != null ||
            _captureStage1Dir != null || _captureMilestone3Dir != null || _captureShowcaseDir != null);

        internal IEnumerator Run(SimulationEngine sim, SpriteCatalog catalog, Camera camera, CameraController controller,
            HakoniwaUIManager ui, DevToolsPanel devTools, IsoMapRenderer renderer)
        {
            Sim = sim;
            Catalog = catalog;
            _cam = camera;
            _cameraCtrl = controller;
            _ui = ui;
            _devTools = devTools;
            _renderer = renderer;
            if (!string.IsNullOrEmpty(_perfSuiteCsvPath))
                return RunLivePerfSuiteRoutine();
            else if (!string.IsNullOrEmpty(_captureScaleCompPath))
                return CaptureScaleComparisonRoutine();
            else if (!string.IsNullOrEmpty(_captureStage1Dir))
                return CaptureStage1DirRoutine();
            else if (!string.IsNullOrEmpty(_captureMilestone3Dir))
                return CaptureMilestone3DirRoutine();
            else if (!string.IsNullOrEmpty(_captureShowcaseDir))
                return CaptureShowcaseDirRoutine();
            else
                return CaptureScreenshotsRoutine();
        }

        private void ParseCaptureArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-matureVillage") _matureVillage = args[i+1];
                else if (args[i] == "-captureScreenshot")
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
            UnityEngine.Object.Destroy(tex);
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

            if (_ui != null) _ui.enabled = false;
            foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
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

            Directory.CreateDirectory(_captureMilestone3Dir);
            Sim.InitializeNewWorld(1001);

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-probeDock") >= 0)
            {
                yield return _ui.GetComponent<TaskbarOverlayController>().ProbeWindow(_captureMilestone3Dir);
                Application.Quit();
                yield break;
            }
#endif
            if (Screen.width <= 600 || OffscreenCapture)
            {
                if (OffscreenCapture)
                {
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-checkSelection") >= 0)
                    {
                        _cameraCtrl.enabled=false;
                        _renderer.RefreshAfterWorldReset();
                        _cameraCtrl.CenterOnGrid(26,26,3);
                        foreach(var resident in Sim.Shrimp) resident.GridPos = new Vector2(26,26);
                        Sim.Shrimp[2].CurrentLayer=WaterwayLayer.Elevated;
                        for(int i=0;i<30;i++) { _renderer.SyncVisuals(); yield return null; }
                        for (int turn=0;turn<4;turn++)
                        {
                            foreach (var resident in Sim.Shrimp)
                            {
                                _renderer.SelectedShrimpId=-1;
                                var view=_renderer.transform.Find("ShrimpRoot/ShrimpView_"+Sim.Shrimp.IndexOf(resident));
                                var world=view.position;
                                _cameraCtrl.HandleWorldTap(_cam.WorldToScreenPoint(world));
                                if (_renderer.SelectedShrimpId!=resident.Id)
                                {
                                    UnityEngine.Debug.LogError($"Selection drift: turn={turn} wanted={resident.Id} got={_renderer.SelectedShrimpId}");
                                    Application.Quit(2);
                                    yield break;
                                }
                            }
                            _renderer.Rotate(1);
                            _cameraCtrl.CenterOnGrid(26,26,3);
                            _renderer.SyncVisuals();
                        }
                        UnityEngine.Debug.Log("[Selection] 3 residents x 4 views passed");
                        _ui.OpenCaptureView("normal");
                        _cameraCtrl.HandleWorldTap(_cam.WorldToScreenPoint(_renderer.Projection.GridToWorld(23,24)));
                        _cameraCtrl.CenterOnGrid(11,12,11f);
                        _cameraCtrl.Rotate(1);
                        for (int i=0;i<3;i++)
                        {
                            if(i>0) _cameraCtrl.AdvanceRotation(CameraController.TurnSeconds*.5f);
                            _renderer.SyncVisuals();
                            yield return null;
                            yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"coast"+(45*i)+".png"));
                        }
                        Application.Quit();
                        yield break;
                    }
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-dockCycle") >= 0)
                    {
                        var dock = _ui.GetComponent<TaskbarOverlayController>();
                        bool compact = Screen.width == 540;
                        // Unity ignores small command-line heights. Use the same borderless preset as the player.
                        if (compact)
                        {
                            yield return new WaitForSecondsRealtime(.65f);
                            dock.SetTaskbarMode(true);
                            yield return new WaitForSecondsRealtime(.5f);
                            dock.CycleDockSize();
                            yield return new WaitForSecondsRealtime(.5f);
                            dock.CycleDockSize();
                            yield return new WaitForSecondsRealtime(.5f);
                        }
                        else _ui.OpenCaptureView("taskbar");
                        try
                        {
                            UnityEngine.Debug.Log($"[Dock] {Screen.width}x{Screen.height}");
                            if (compact && (Screen.width != 540 || Screen.height != 180)) { Application.Quit(3); yield break; }
                            var sample = Sim.CaptureSaveData();
                            foreach (bool english in new[]{false,true})
                            foreach (bool night in new[] {false, true})
                            {
                                VillageStrings.SetLanguage(english);
                                sample.timeOfDay = night ? .03f : .5f;
                                Sim.RestoreFromSaveData(sample);
                                Sim.Shrimp[0].ActivityState = ShrimpActivityState.Sleeping;
                                Sim.Shrimp[0].Motion = ShrimpMotion.Sleep;
                                Sim.Shrimp[1].Hunger = 80;
                                Sim.Shrimp[2].ActivityState = ShrimpActivityState.MovingToSocial;
                                Sim.Shrimp[2].CurrentSocialKind = SocialActivityKind.CaretakerHelp;
                                yield return new WaitForSecondsRealtime(.4f);
                                if (!_ui.ValidateDock()) { Application.Quit(2); yield break; }
                                string file=(night ? "night" : "day")+(english ? "-en" : "")+".png";
                                yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,file));
                            }
                            _cameraCtrl.SetFollowShrimp(Sim.Shrimp[0].Id);
                            yield return new WaitForSecondsRealtime(.35f);
                            if (!_ui.ValidateDock()) { Application.Quit(2); yield break; }
                            yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"follow-en.png"));
                            Sim.SetPopulationForBenchmark(100);
                            Sim.SimSpeed = 0;
                            Sim.Buildings.Find(b=>b.DefId=="warehouse").AddStored("lumber",1200);
                            yield return new WaitForSecondsRealtime(.45f);
                            bool valid=_ui.ValidateDock();
                            yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,"hundred-en.png"));
                            if (!valid) { Application.Quit(2); yield break; }
                        }
                        finally { if (compact) dock.SetTaskbarMode(false); }
                        if (compact) yield return new WaitForSecondsRealtime(.45f);
                        Application.Quit();
                        yield break;
                    }
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-portraitHud") >= 0)
                    {
                        var checks = new StringBuilder();
                        foreach (string suffix in new[] { "", "-en" })
                        {
                            Sim.InitializeNewWorld(1001);
                            _renderer.RefreshAfterWorldReset();
                            _renderer.SyncVisuals();
                            Sim.BeginIntroduction();
                            if (suffix.Length > 0) _ui.OpenCaptureView("language");
                            foreach (string mode in new[] {"normal","follow","factory","upgrades","construction","care","automation","voyages","settings"})
                            {
                                _ui.OpenPortraitScenario(mode);
                                yield return new WaitForSecondsRealtime(.35f);
                                string result;
                                try { result = _ui.CheckPortrait(mode); }
                                catch (Exception e) { UnityEngine.Debug.LogException(e); Application.Quit(2); yield break; }
                                checks.AppendLine((suffix==""?"ja":"en")+" "+result);
                                string file = "portrait"+suffix+(mode=="normal"?"":"-"+mode)+".png";
                                yield return SaveFramePng(Path.Combine(_captureMilestone3Dir,file));
                            }
                        }
                        File.WriteAllText(Path.Combine(_captureMilestone3Dir,"rectangles.txt"),checks.ToString());
                        Application.Quit();
                        yield break;
                    }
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

            bool mature = _matureVillage != null;
            bool live = mature || Array.IndexOf(Environment.GetCommandLineArgs(), "-live100") >= 0;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (live && Array.IndexOf(Environment.GetCommandLineArgs(), "-afterDock") >= 0)
            {
                yield return new WaitForSecondsRealtime(.8f);
                var dock = _ui.GetComponent<TaskbarOverlayController>();
                dock.SetTaskbarMode(true);
                yield return new WaitForSecondsRealtime(.7f);
                dock.SetTaskbarMode(false);
                yield return new WaitForSecondsRealtime(1);
            }
#endif
            if (mature)
            {
                Application.targetFrameRate = -1;
                _cameraCtrl.enabled = false;
            }
            bool audio=Array.IndexOf(Environment.GetCommandLineArgs(),"-audioBench")>=0;
            var sound=_ui.GetComponent<VillageAudio>();
            int[] populations = live ? new[] { 100 } : new[] { 3, 10, 30, 50, 100, 300, 500 };
            var sb = new StringBuilder();
            sb.AppendLine("population,avg_fps,avg_frame_ms,avg_sim_ms,avg_path_ms,managed_mem_mb,gc_gen0_delta,visible_shrimp,offscreen_shrimp,buildings,surface_tiles,frame_limit,frames,p99_ms,max_ms,audio_on");

            _cameraCtrl.CenterOnGrid(31.5f, 31.0f, 4.5f);

            foreach (int pop in populations)
            {
                Sim.InitializeNewWorld(1001);
                if (mature)
                {
                    Sim.RestoreFromSaveData(JsonUtility.FromJson<SaveDataV1>(File.ReadAllText(_matureVillage)));
                    if (Sim.Shrimp.Count != 100 || Sim.Buildings.Count < 80 || Sim.Map.Waterways.CountActiveWaterways() == 0)
                        throw new InvalidDataException("Expected 100 shrimp, 80+ buildings and connected canals.");
                    _ui.PrepareMatureCapture();
                }
                else Sim.SetPopulationForBenchmark(pop);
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

                if (live) _cameraCtrl.CenterOnGrid(31.5f, 31f, 13);

                // Prime the frame and UI caches before sampling.
                for (int w = 0; w < (mature ? 90 : 10); w++)
                {
                    Sim.Tick(GameBootstrap.FixedSimStep);
                    _renderer.SyncVisuals();
                    yield return null;
                }

                if (audio && !sound.Playing) throw new InvalidOperationException("Music did not start");
                var times = new double[mature ? 65536 : 360];
                double previous = 0;
                bool profile=Array.IndexOf(Environment.GetCommandLineArgs(),"-sampleHeap")>=0;
                bool trace=mature && Array.IndexOf(Environment.GetCommandLineArgs(),"-traceFrames")>=0;
                var timing=new FrameTiming[1];
                FrameTiming peakCpu=default, peakGpu=default;
                int nativeCount=0, peakFrame=-1, overBudget=0;
                double worst=0, peakSim=0, peakDraw=0, simAtWorst=0, drawAtWorst=0, yieldAtWorst=0, probesAtWorst=0;
                long Used() => profile ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() : 0;
                long simBytes=0, drawBytes=0, otherBytes=0;
                int firstCollection=-1;
                int gcBefore = GC.CollectionCount(0);
                double sumFrameMs = 0.0;
                double sumSimMs = 0.0;
                double sumPathMs = 0.0;
                long sumVis = 0;
                long sumOff = 0;
                int measuredFrames = mature ? 0 : live ? 360 : 90;
                float accumulator = 0;
                var wallClock = Stopwatch.StartNew();
                for (int f = 0; mature ? wallClock.Elapsed.TotalSeconds < 10 : f < measuredFrames; f++)
                {
                    if (mature) measuredFrames++;
                    if (trace) FrameTimingManager.CaptureFrameTimings();
                    long startHeap=Used();
                    _tickWatch.Restart();
                    bool advanced = !live;
                    if (live)
                    {
                        accumulator += Mathf.Min(.1f,Time.unscaledDeltaTime);
                        if (accumulator >= GameBootstrap.FixedSimStep)
                        {
                            advanced = true;
                            _renderer.SnapshotResidents();
                            Sim.Tick(GameBootstrap.FixedSimStep);
                            accumulator -= GameBootstrap.FixedSimStep;
                        }
                    }
                    else Sim.Tick(GameBootstrap.FixedSimStep);
                    _tickWatch.Stop();
                    sumSimMs += _tickWatch.Elapsed.TotalMilliseconds;
                    if (advanced) sumPathMs += Sim.Pathfinder.LastSearchMs;

                    long simulated=Used();
                    double renderStart=wallClock.Elapsed.TotalMilliseconds;
                    _renderer.SyncVisuals(live ? accumulator / GameBootstrap.FixedSimStep : 1);
                    double drawDuration=wallClock.Elapsed.TotalMilliseconds-renderStart;
                    long drawn=Used();
                    double yieldStart=wallClock.Elapsed.TotalMilliseconds;
                    yield return null;
                    double yielded=wallClock.Elapsed.TotalMilliseconds-yieldStart;
                    if(profile)
                    {
                        long endHeap=Used();
                        simBytes+=Math.Max(0,simulated-startHeap);
                        drawBytes+=Math.Max(0,drawn-simulated);
                        otherBytes+=Math.Max(0,endHeap-drawn);
                        if(firstCollection<0 && GC.CollectionCount(0)!=gcBefore) firstCollection=f;
                    }
                    double now = wallClock.Elapsed.TotalMilliseconds;
                    if (trace)
                    {
                        double elapsed=now-previous;
                        double simMs=_tickWatch.Elapsed.TotalMilliseconds;
                        if (elapsed>1000.0/60) overBudget++;
                        peakSim=Math.Max(peakSim,simMs);
                        peakDraw=Math.Max(peakDraw,drawDuration);
                        if (elapsed>worst)
                        {
                            worst=elapsed;
                            peakFrame=f;
                            simAtWorst=simMs;
                            drawAtWorst=drawDuration;
                            yieldAtWorst=yielded;
                            probesAtWorst=elapsed-simMs-drawDuration-yielded;
                        }
                        // Native timing arrives several frames later. Report its peaks independently.
                        if (FrameTimingManager.GetLatestTimings(1,timing)>0 && f>6)
                        {
                            nativeCount++;
                            if(timing[0].cpuFrameTime>peakCpu.cpuFrameTime) peakCpu=timing[0];
                            if(timing[0].gpuFrameTime>peakGpu.gpuFrameTime) peakGpu=timing[0];
                        }
                    }
                    if (f < times.Length) times[f] = now - previous;
                    previous = now;

                    sumFrameMs += Time.unscaledDeltaTime * 1000.0;
                    sumVis += _renderer.VisibleShrimpCount;
                    sumOff += _renderer.OffscreenShrimpCount;
                }

                wallClock.Stop();
                int gcDelta = GC.CollectionCount(0) - gcBefore;
                if (trace)
                {
                    UnityEngine.Debug.Log($"[Worst] frame={peakFrame} total={worst:F3} sim={simAtWorst:F3} sync={drawAtWorst:F3} yield={yieldAtWorst:F3} overhead={probesAtWorst:F3} peakSim={peakSim:F3} peakSync={peakDraw:F3} overBudget={overBudget}");
                    UnityEngine.Debug.Log($"[Native] samples={nativeCount} cpu={peakCpu.cpuFrameTime:F3} main={peakCpu.cpuMainThreadFrameTime:F3} presentWait={peakCpu.cpuMainThreadPresentWaitTime:F3} render={peakCpu.cpuRenderThreadFrameTime:F3} gpu={peakCpu.gpuFrameTime:F3} peakGpu={peakGpu.gpuFrameTime:F3}");
                }
                if(profile) UnityEngine.Debug.Log($"[Heap] sim={simBytes} render={drawBytes} other={otherBytes} collectionFrame={firstCollection}");
                if (live)
                {
                    sumFrameMs = wallClock.Elapsed.TotalMilliseconds;
                    yield return SaveFramePng(Path.ChangeExtension(_perfSuiteCsvPath,"png"));
                }
                int samples = Math.Min(measuredFrames, times.Length);
                Array.Sort(times,0,samples);
                double avgFrameMs = sumFrameMs / measuredFrames;
                double avgFps = avgFrameMs > 0.01 ? 1000.0 / avgFrameMs : 0.0;
                double avgSimMs = sumSimMs / measuredFrames;
                double avgPathMs = sumPathMs / measuredFrames;
                double memMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
                double avgVis = (double)sumVis / measuredFrames;
                double avgOff = (double)sumOff / measuredFrames;

                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1:F2},{2:F3},{3:F3},{4:F3},{5:F2},{6},{7:F1},{8:F1},{9},{10},{11},{12},{13:F3},{14:F3},{15}",
                    pop, avgFps, avgFrameMs, avgSimMs, avgPathMs, memMb, gcDelta, avgVis, avgOff, Sim.Buildings.Count,
                    Sim.Map.Waterways.CountActiveWaterways(), Application.targetFrameRate, measuredFrames, times[(int)Math.Ceiling(samples*.99)-1], times[samples-1],sound.Playing?1:0));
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

    }
}
#endif
