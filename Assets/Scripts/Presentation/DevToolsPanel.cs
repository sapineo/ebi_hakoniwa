using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Developer-only inspection & verification overlay (Character Viewer, Asset Viewer, Simulation Debugger).
    /// Compiled out in non-development release builds.
    /// </summary>
    public class DevToolsPanel : MonoBehaviour
    {
        private SimulationEngine _sim;
        private SpriteCatalog _catalog;
        private IsoMapRenderer _renderer;
        private GameBootstrap _bootstrap;

        private bool _visible;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private int _tabIndex; // 0: Character Viewer, 1: Asset Viewer, 2: Sim Debugger
#endif

        // Character Viewer state
        private int _speciesIdx;
        private int _dirIdx;
        private int _motionIdx;
        private float _animFps = 7f;
        private float _zoomScale = 3f;
        private bool _pausedAnim;
        private int _manualFrame;
        private float _animClock;

        // Asset Viewer state
        private int _assetIdx;

        // Perf metrics
        private float _fpsSmoothed = 60f;
        private string _lastError = "なし";

        private static readonly IsoDirection[] ViewerDirs =
        {
            IsoDirection.SW, IsoDirection.SE, IsoDirection.NW, IsoDirection.NE
        };

        private static readonly ShrimpMotion[] ViewerMotions =
        {
            ShrimpMotion.Idle, ShrimpMotion.Walk, ShrimpMotion.Gather,
            ShrimpMotion.Carry, ShrimpMotion.Build, ShrimpMotion.Eat, ShrimpMotion.Sleep
        };

        public void Initialize(SimulationEngine sim, SpriteCatalog catalog, IsoMapRenderer renderer, GameBootstrap bootstrap)
        {
            _sim = sim;
            _catalog = catalog;
            _renderer = renderer;
            _bootstrap = bootstrap;
            Application.logMessageReceived += HandleLog;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= HandleLog;
        }

        private void HandleLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception)
                _lastError = condition;
        }

        public void ToggleVisible()
        {
            _visible = !_visible;
        }

        public void OpenCharacterViewerForCapture(int motionIdx = 1)
        {
            _visible = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _tabIndex = 0;
#endif
            _speciesIdx = 0;
            _dirIdx = 0;
            _motionIdx = Mathf.Clamp(motionIdx, 0, ViewerMotions.Length - 1);
            _zoomScale = 3f;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
                _visible = !_visible;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0.0001f)
                _fpsSmoothed = Mathf.Lerp(_fpsSmoothed, 1f / dt, 0.1f);

            if (!_pausedAnim)
                _animClock += dt * _animFps;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void OnGUI()
        {
            if (!_visible || _sim == null || _catalog == null) return;

            GUI.Box(new Rect(14, 80, 620, 480), "開発者検証ツール (F1で開閉)");
            GUILayout.BeginArea(new Rect(24, 108, 600, 442));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("キャラクタービューアー")) _tabIndex = 0;
            if (GUILayout.Button("素材ビューアー")) _tabIndex = 1;
            if (GUILayout.Button("シミュレーションデバッガー")) _tabIndex = 2;
            if (GUILayout.Button("閉じる", GUILayout.Width(70))) _visible = false;
            GUILayout.EndHorizontal();

            GUILayout.Space(8);

            if (_tabIndex == 0) DrawCharacterViewer();
            else if (_tabIndex == 1) DrawAssetViewer();
            else DrawSimDebugger();

            GUILayout.EndArea();
        }
#endif

        private void DrawCharacterViewer()
        {
            if (_sim.Config.SpeciesOrder.Count == 0) return;
            var sp = _sim.Config.SpeciesOrder[_speciesIdx % _sim.Config.SpeciesOrder.Count];
            var dir = ViewerDirs[_dirIdx % ViewerDirs.Length];
            var mot = ViewerMotions[_motionIdx % ViewerMotions.Length];
            string lid = $"shrimp_{sp.id}_{IsoMath.DirectionToString(dir)}_{SpriteCatalog.MotionToString(mot)}";
            var entry = _catalog.GetEntry(lid);
            var frames = _catalog.GetAnimationFrames(lid);

            GUILayout.Label($"種類: {sp.name} ({sp.id})  |  方向: {dir}  |  モーション: {mot}");
            GUILayout.Label($"生成元: {entry?.generator_tool ?? "unknown"}  |  状態: {entry?.adoption_status ?? "unknown"}");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("< 種類")) _speciesIdx = (_speciesIdx + _sim.Config.SpeciesOrder.Count - 1) % _sim.Config.SpeciesOrder.Count;
            if (GUILayout.Button("種類 >")) _speciesIdx = (_speciesIdx + 1) % _sim.Config.SpeciesOrder.Count;
            if (GUILayout.Button("< 方向")) _dirIdx = (_dirIdx + ViewerDirs.Length - 1) % ViewerDirs.Length;
            if (GUILayout.Button("方向 >")) _dirIdx = (_dirIdx + 1) % ViewerDirs.Length;
            if (GUILayout.Button("< モーション")) _motionIdx = (_motionIdx + ViewerMotions.Length - 1) % ViewerMotions.Length;
            if (GUILayout.Button("モーション >")) _motionIdx = (_motionIdx + 1) % ViewerMotions.Length;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"速度 {_animFps:F0}fps", GUILayout.Width(85));
            _animFps = GUILayout.HorizontalSlider(_animFps, 1f, 16f, GUILayout.Width(120));
            GUILayout.Label($"拡大 {_zoomScale:F1}x", GUILayout.Width(70));
            _zoomScale = GUILayout.HorizontalSlider(_zoomScale, 1f, 5f, GUILayout.Width(100));
            if (GUILayout.Button(_pausedAnim ? "再生" : "停止", GUILayout.Width(60))) _pausedAnim = !_pausedAnim;
            if (GUILayout.Button("コマ送り", GUILayout.Width(70))) { _pausedAnim = true; _manualFrame++; }
            GUILayout.EndHorizontal();

            // Side-by-side Prototype vs Pixel Sprite preview
            Rect previewArea = GUILayoutUtility.GetRect(580, 260);
            GUI.Box(previewArea, GUIContent.none);

            var proto = _catalog.GetPrototypeSprite(sp.prototypePath);
            if (proto != null && proto.texture != null)
            {
                GUI.Label(new Rect(previewArea.x + 12, previewArea.y + 6, 180, 20), "原型画像 (Read-Onlyコピー)");
                GUI.DrawTexture(new Rect(previewArea.x + 20, previewArea.y + 30, 180, 180), proto.texture, ScaleMode.ScaleToFit);
            }

            if (frames != null && frames.Length > 0)
            {
                int fIdx = _pausedAnim ? (_manualFrame % frames.Length) : (Mathf.FloorToInt(_animClock) % frames.Length);
                var spFrame = frames[fIdx];
                float drawSize = 64f * _zoomScale;
                GUI.Label(new Rect(previewArea.x + 250, previewArea.y + 6, 300, 20), $"ドット絵 Frame {fIdx + 1}/{frames.Length}");
                Rect uv = new Rect(
                    spFrame.textureRect.x / spFrame.texture.width,
                    spFrame.textureRect.y / spFrame.texture.height,
                    spFrame.textureRect.width / spFrame.texture.width,
                    spFrame.textureRect.height / spFrame.texture.height);
                GUI.DrawTextureWithTexCoords(
                    new Rect(previewArea.x + 260, previewArea.y + 36, drawSize, drawSize),
                    spFrame.texture,
                    uv);
            }
        }

        private void DrawAssetViewer()
        {
            var entries = _catalog.Manifest?.entries;
            if (entries == null || entries.Count == 0) return;

            var e = entries[_assetIdx % entries.Count];
            GUILayout.Label($"ID: {e.logical_asset_id}  ({e.category})  |  {e.frame_width}x{e.frame_height}  Pivot: ({e.pivot_x:F2}, {e.pivot_y:F2})");
            GUILayout.Label($"Path: {e.resource_path}  |  Tool: {e.generator_tool}");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<< -10")) _assetIdx = (_assetIdx + entries.Count - 10) % entries.Count;
            if (GUILayout.Button("< 前")) _assetIdx = (_assetIdx + entries.Count - 1) % entries.Count;
            if (GUILayout.Button("次 >")) _assetIdx = (_assetIdx + 1) % entries.Count;
            if (GUILayout.Button("+10 >>")) _assetIdx = (_assetIdx + 10) % entries.Count;
            GUILayout.EndHorizontal();

            var sp = _catalog.GetStaticSprite(e.logical_asset_id);
            if (sp != null && sp.texture != null)
            {
                Rect area = GUILayoutUtility.GetRect(560, 240);
                GUI.Box(area, GUIContent.none);
                Rect uv = new Rect(
                    sp.textureRect.x / sp.texture.width,
                    sp.textureRect.y / sp.texture.height,
                    sp.textureRect.width / sp.texture.width,
                    sp.textureRect.height / sp.texture.height);
                float scale = Mathf.Min(200f / sp.textureRect.width, 200f / sp.textureRect.height);
                float dw = sp.textureRect.width * scale;
                float dh = sp.textureRect.height * scale;
                Rect dst = new Rect(area.x + 20, area.y + 20, dw, dh);
                GUI.DrawTextureWithTexCoords(dst, sp.texture, uv);
                // Draw pivot crosshair
                float px = dst.x + dw * e.pivot_x;
                float py = dst.y + dh * (1f - e.pivot_y);
                GUI.Label(new Rect(px - 6, py - 10, 20, 20), "+");
            }
        }

        private void DrawSimDebugger()
        {
            long memMb = System.GC.GetTotalMemory(false) / (1024 * 1024);
            GUILayout.Label($"FPS: {_fpsSmoothed:F1}  |  SimTick: {_bootstrap.LastSimTickMs:F2} ms  |  ManagedMem: {memMb} MB");
            GUILayout.Label($"人口: {_sim.Shrimp.Count}体 (表示中: {_renderer.VisibleShrimpCount})  |  予約数: {_sim.Reservations.ActiveTileReservationCount + _sim.Reservations.ActiveBuildingReservationCount}");
            GUILayout.Label($"直近エラー: {_lastError}");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("人口 3")) _sim.SetPopulationForBenchmark(3);
            if (GUILayout.Button("10")) _sim.SetPopulationForBenchmark(10);
            if (GUILayout.Button("30")) _sim.SetPopulationForBenchmark(30);
            if (GUILayout.Button("50")) _sim.SetPopulationForBenchmark(50);
            if (GUILayout.Button("100")) _sim.SetPopulationForBenchmark(100);
            if (GUILayout.Button("300")) _sim.SetPopulationForBenchmark(300);
            if (GUILayout.Button("500")) _sim.SetPopulationForBenchmark(500);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("全資材 +20"))
            {
                foreach (var r in _sim.Config.ResourceOrder) _sim.AddToAnyWarehouse(r.id, 20);
            }
            if (GUILayout.Button("工場資材セット消費(テスト)"))
            {
                _sim.ConsumeFromColonyStock("koromo_flour", 10);
            }
            _sim.DebugSettings.ShowPaths = GUILayout.Toggle(_sim.DebugSettings.ShowPaths, "経路表示");
            _sim.DebugSettings.FreezeNeeds = GUILayout.Toggle(_sim.DebugSettings.FreezeNeeds, "空腹/疲労固定");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"作業速度 {_sim.DebugSettings.WorkSpeedMultiplier:F1}x", GUILayout.Width(110));
            _sim.DebugSettings.WorkSpeedMultiplier = GUILayout.HorizontalSlider(_sim.DebugSettings.WorkSpeedMultiplier, 0.5f, 8f, GUILayout.Width(140));
            GUILayout.Label($"建築時間倍率 {_sim.DebugSettings.BuildTimeMultiplier:F1}x", GUILayout.Width(120));
            _sim.DebugSettings.BuildTimeMultiplier = GUILayout.HorizontalSlider(_sim.DebugSettings.BuildTimeMultiplier, 0.2f, 3f, GUILayout.Width(140));
            GUILayout.EndHorizontal();
        }
    }
}
