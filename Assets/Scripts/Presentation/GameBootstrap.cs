using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Root runtime bootstrapper connecting SimulationEngine, IsoMapRenderer, CameraController, UI, and Save/Pause lifecycle.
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
        internal const float FixedSimStep = 0.1f;
        private readonly Stopwatch _tickWatch = new Stopwatch();

        private bool _isCaptureMode = false;
        private bool _disableAutoSimInUpdate = false;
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

        private const string SlotPreference = "Village.Slot";
        private VillageAudio _audio;
        internal bool RestoreSlot(int slot, VillageSlots.Header expected)
        {
            if (_isCaptureMode || Sim.IsOfflineProgressRunning) return false;
            bool current = slot == SaveManager.ActiveSlot;
            if (current && !_autoSaveSuppressed && !SaveManager.SaveAtomic(Sim)) return false;
            var candidate = new SimulationEngine(GameConfigDatabase.LoadFromResources(),1001,true);
            if (expected == null || !VillageSlots.RestoreLatest(slot, candidate, expected:expected)) return false;
            if (current)
            {
                _autoSaveSuppressed = true;
                UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
            }
            return true;
        }

        internal bool ResetSlot(int slot)
        {
            if (_isCaptureMode || Sim.IsOfflineProgressRunning) return false;
            if (slot!=SaveManager.ActiveSlot) return VillageSlots.Archive(slot);
            if (!_autoSaveSuppressed && !SaveManager.SaveAtomic(Sim)) return false;
            var replacement=new SimulationEngine(GameConfigDatabase.LoadFromResources(),1001,true);
            replacement.BeginIntroduction();
            if (!VillageSlots.Archive(slot,replacement)) return false;
            _autoSaveSuppressed=true;
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
            return true;
        }

        internal bool SwitchSlot(int slot, bool create)
        {
            if (_isCaptureMode || Sim.IsOfflineProgressRunning || slot == SaveManager.ActiveSlot ||
                create == SaveManager.SlotExists(slot)) return false;
            if (!_autoSaveSuppressed && !SaveManager.SaveAtomic(Sim)) return false;
            var candidate = new SimulationEngine(GameConfigDatabase.LoadFromResources(),1001,true);
            var path = SaveManager.SlotPath(slot);
            if (create)
            {
                candidate.BeginIntroduction();
                if (SaveManager.SlotExists(slot) || !SaveManager.SaveAtomic(candidate,path)) return false;
            }
            else if (!SaveManager.TryLoadWithStatus(candidate,path,out _,out _)) return false;
            _autoSaveSuppressed = true;
            PlayerPrefs.SetInt(SlotPreference,slot);
            PlayerPrefs.Save();
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
            return true;
        }

        private void Awake()
        {
            Application.runInBackground = true;
            // Keep foreground and dock frame limits independent of the monitor refresh rate.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = VillageSettings.FrameLimit;
            _lastActiveUtc = DateTime.UtcNow;
            bool dockPreview = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || EBI_CAPTURE
            var capture = new CaptureHarness();
            _isCaptureMode = capture.Enabled;
            _disableAutoSimInUpdate = capture.ManualTicks;
            dockPreview = capture.StagePreview;
#endif

            if (!_isCaptureMode) SaveManager.SelectSlot(Mathf.Clamp(PlayerPrefs.GetInt(SlotPreference,1),1,SaveManager.SlotCount));
            var config = GameConfigDatabase.LoadFromResources();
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
            _taskbar.InitializeWindow(_isCaptureMode);
            if (!_isCaptureMode)
            {
                int worldMask = _cam.cullingMask;
                _taskbar.OnTaskbarModeChanged += dock => _cam.cullingMask = dock ? 0 : worldMask;
            }

            _audio = gameObject.AddComponent<VillageAudio>();
            _audio.Initialize(Sim,_taskbar,_isCaptureMode);
            _ui = gameObject.AddComponent<HakoniwaUIManager>();
            _ui.Initialize(Sim, Catalog, _cameraCtrl, _renderer, _devTools, _taskbar, _isCaptureMode);
            if (!string.IsNullOrEmpty(_startupNotice))
                _ui.ShowToast(_startupNotice);

            _renderer.SyncVisuals();

            if (!_isCaptureMode && !_autoSaveSuppressed && !SaveManager.SlotExists(SaveManager.ActiveSlot))
                _ui.OpenSettings(true);

            if (!_isCaptureMode && _pendingOfflineSeconds >= 60.0)
                StartCoroutine(RunOfflineRoutine());

#if UNITY_EDITOR || DEVELOPMENT_BUILD || EBI_CAPTURE
            if (_isCaptureMode)
                StartCoroutine(capture.Run(Sim, Catalog, _cam, _cameraCtrl, _ui, _devTools, _renderer));
#endif
        }

        private IEnumerator RunOfflineRoutine()
        {
            double elapsed = _pendingOfflineSeconds;
            _pendingOfflineSeconds = 0.0;
            Sim.BeginOfflineProgress(elapsed);
            if (_ui != null)
                _ui.SetLoadingOverlay(true, 0f, "不在中の箱庭を計算中... (0%)");

            yield return null;
            var slice = new Stopwatch();
            while (Sim.IsOfflineProgressRunning)
            {
                slice.Restart();
                do { Sim.StepOfflineProgress(16); }
                while (Sim.IsOfflineProgressRunning && slice.ElapsedMilliseconds < 9);
                if (_ui != null)
                {
                    int pct = Mathf.RoundToInt(Sim.OfflineProgress01 * 100f);
                    _ui.SetLoadingOverlay(true, Sim.OfflineProgress01, $"不在中の箱庭を計算中... ({pct}%)");
                }
                yield return null;
            }

            if (_ui != null)
                _ui.SetLoadingOverlay(false, 1f, "");
            _lastActiveUtc = DateTime.UtcNow;
            _renderer?.SyncVisuals();
            var sum = Sim.LastOfflineSummary;
            if (_ui != null && !_taskbar.IsTaskbarMode && sum != null && sum.SimulatedSeconds >= 60f)
                _ui.ShowNewspaper();
        }

        private void Update()
        {
            if (Sim == null || _disableAutoSimInUpdate || Sim.IsOfflineProgressRunning) return;
            if (_ui.SettingsOpen) { _lastActiveUtc = DateTime.UtcNow; return; }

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
            if (Sim == null || _isCaptureMode || _disableAutoSimInUpdate || Sim.IsOfflineProgressRunning) return;
            double gap = (DateTime.UtcNow - _lastActiveUtc).TotalSeconds;
            _lastActiveUtc = DateTime.UtcNow;
            if (gap > 5.0 && Sim.SimSpeed > 0f)
            {
                _pendingOfflineSeconds = gap;
                StartCoroutine(RunOfflineRoutine());
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                ApplyWallClockGapIfSuspended();
            else if (Sim != null && !Sim.IsOfflineProgressRunning && !_isCaptureMode && !_autoSaveSuppressed)
                SaveManager.SaveAtomic(Sim);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                if (Sim != null && !Sim.IsOfflineProgressRunning && !_isCaptureMode && !_autoSaveSuppressed)
                    SaveManager.SaveAtomic(Sim);
            }
            else
            {
                ApplyWallClockGapIfSuspended();
            }
        }

        private void OnApplicationQuit()
        {
            if (Sim != null && !Sim.IsOfflineProgressRunning && !_isCaptureMode && !_autoSaveSuppressed)
                SaveManager.SaveAtomic(Sim);
        }
    }
}
