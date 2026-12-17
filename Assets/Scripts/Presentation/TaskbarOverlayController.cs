using System;
using UnityEngine;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Manages toggling between full active window mode and compact Taskbar Dock Mode.
    /// Docks within the current monitor's work area and remembers the previous display mode.
    /// </summary>
    public class TaskbarOverlayController : MonoBehaviour
    {
        public bool IsTaskbarMode { get; private set; }
        public event Action<bool> OnTaskbarModeChanged;

        public const int MinWidth = 960;
        public const int MinHeight = 540;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private int _preset = 1;
#endif

        public static Vector2Int WindowSize(int width, int height, int preset, bool dock)
        {
            if (!dock) return new Vector2Int(Math.Max(MinWidth, width), Math.Max(MinHeight, height));
            int w = preset == 0 ? 540 : preset == 1 ? 960 : width;
            int h = preset == 0 ? 180 : preset == 1 ? 220 : 260;
            return new Vector2Int(Math.Min(w, width), Math.Min(h, height));
        }

        internal Vector2Int MonitorSize()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var hwnd=ResolveWindowHandle();
            if (hwnd!=IntPtr.Zero && TryGetWorkArea(hwnd,out var screen,true)) return screen.size;
#endif
            var display=Screen.mainWindowDisplayInfo;
            return new Vector2Int(display.width,display.height);
        }

        public static RectInt DockBounds(RectInt work, int preset)
        {
            var size = WindowSize(work.width, work.height, preset, true);
            return new RectInt(work.xMax - size.x, work.yMax - size.y, size.x, size.y);
        }

        public void InitializeWindow(bool capture)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            _capture = capture;
            _skipMinimum = capture && Array.IndexOf(Environment.GetCommandLineArgs(), "-probeDock") < 0;
            if (_skipMinimum) return;
            bool restore = PlayerPrefs.GetInt(Pref + "Docked", 0) != 0;
            if (restore || (!Screen.fullScreen && (Screen.width < MinWidth || Screen.height < MinHeight)))
            {
                var size = WindowSize(PlayerPrefs.GetInt(Pref+"Width",1280), PlayerPrefs.GetInt(Pref+"Height",720),0,false);
                var mode = restore ? (FullScreenMode)PlayerPrefs.GetInt(Pref+"Mode",(int)FullScreenMode.Windowed) : FullScreenMode.Windowed;
                _nextSizeCheck = Time.unscaledTime + 1f;
                StartCoroutine(VerifyStartupSize(size, mode, restore && PlayerPrefs.GetInt(Pref+"Maximized",0) == 1));
            }
#endif
        }

        public void CycleDockSize()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (!IsTaskbarMode || !_hasSavedWindowState) return;
            if (!TryGetWorkArea(_hwnd, out var work)) return;
            _preset = (_preset + 1) % 3;
            ResizeDock(_hwnd, work);
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public RECT Bounds, Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

        private static bool TryGetWorkArea(IntPtr hwnd, out RectInt area, bool full=false)
        {
            var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            area = default;
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
            var r = full ? info.Bounds : info.Work;
            area = new RectInt(r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top);
            return area.width > 0 && area.height > 0;
        }

        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int SW_RESTORE = 9, SW_MAXIMIZE = 3;
        private FullScreenMode _savedMode;
        private bool _wasMaximized;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private IntPtr _hwnd;
        private int _savedStyle;
        private RECT _savedRect;
        private int _savedResW = 1280;
        private int _savedResH = 720;
        private bool _hasSavedWindowState;

        private float _nextSizeCheck;
        private RectInt _dockBounds;
        private int _settleFrames;
        private bool _quitting;
        private bool _capture;
        private bool _skipMinimum;
        private string Pref => _capture ? "Window.Probe." : "Window.";

        private System.Collections.IEnumerator VerifyStartupSize(Vector2Int size, FullScreenMode mode, bool maximize)
        {
            // Unity applies the last client size during the first frame. Reveal only the restored window.
            _restoring = true;
            var hwnd = ResolveWindowHandle();
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0);
            yield return null;
            if (hwnd == IntPtr.Zero) hwnd = ResolveWindowHandle();
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0);
            Screen.SetResolution(size.x, size.y, mode);
            for (int n=0;n<10;n++)
            {
                yield return null;
                if (Screen.width == size.x && Screen.height == size.y && Screen.fullScreenMode == mode) break;
                if (hwnd != IntPtr.Zero) ShowWindow(hwnd,0);
            }
            _restoring = false;
            if (_quitting) yield break;
            if (hwnd != IntPtr.Zero)
            {
                if (mode == FullScreenMode.Windowed && PlayerPrefs.GetInt(Pref+"Docked",0) != 0)
                {
                    int x = PlayerPrefs.GetInt(Pref+"Left",0);
                    int y = PlayerPrefs.GetInt(Pref+"Top",0);
                    if (MonitorFromPoint(new POINT { X=x+48,Y=y+48 },0) != IntPtr.Zero)
                        SetWindowPos(hwnd,HWND_NOTOPMOST,x,y,0,0,0x0001 | 0x0010);
                }
                ShowWindow(hwnd, maximize ? SW_MAXIMIZE : 8);
            }
            PlayerPrefs.SetInt(Pref+"Docked",0);
            PlayerPrefs.Save();
        }

        private bool _restoring;
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X,Y; }
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT point,uint flags);

        private void OnApplicationQuit()
        {
            _quitting = true;
            // Hide the player before Unity restores the desktop display mode.
            var hwnd = ResolveWindowHandle();
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0);
        }

        private void LateUpdate()
        {
            if (_quitting || _restoring) return;
            if (_settleFrames > 0)
            {
                _settleFrames--;
                if (IsTaskbarMode) PositionDock(_hwnd);
                else if (_savedMode == FullScreenMode.Windowed)
                {
                    if (!_wasMaximized || !IsZoomed(_hwnd)) RestoreBounds(_hwnd);
                }
                return;
            }
            if (_skipMinimum || IsTaskbarMode || Screen.fullScreen || Time.unscaledTime < _nextSizeCheck ||
                Screen.width <= 0 || Screen.height <= 0) return;
            if (Screen.width >= MinWidth && Screen.height >= MinHeight) return;
            var size = WindowSize(Screen.width, Screen.height, 0, false);
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            _nextSizeCheck = Time.unscaledTime + .4f;
        }

        private void ResizeDock(IntPtr hwnd, RectInt work)
        {
            _dockBounds = DockBounds(work, _preset);
            // In windowed mode WM_SIZE already resizes the back buffer. A second Unity resize
            // can reject a work-area-wide client while the window still has a frame.
            if (Screen.fullScreen)
                Screen.SetResolution(MinWidth, MinHeight, FullScreenMode.Windowed);
            _settleFrames = 5;
            PositionDock(hwnd);
        }

        private void PositionDock(IntPtr hwnd)
        {
            var bounds = _dockBounds;
            var size = bounds.size;
            int borderless = (_savedStyle & ~(WS_CAPTION | WS_THICKFRAME)) | WS_POPUP;
            SetWindowLong(hwnd, GWL_STYLE, borderless);
            SetWindowPos(hwnd, HWND_TOPMOST, bounds.x, bounds.y,
                size.x, size.y, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        }

        private IntPtr ResolveWindowHandle()
        {
            if (_hwnd != IntPtr.Zero) return _hwnd;
            _hwnd = GetActiveWindow();
            if (_hwnd == IntPtr.Zero)
                _hwnd = FindWindow(null, Application.productName);
            GetWindowThreadProcessId(_hwnd, out uint owner);
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
                if (owner != process.Id) _hwnd = IntPtr.Zero;
            return _hwnd;
        }
#endif

        public void ToggleTaskbarMode()
        {
            SetTaskbarMode(!IsTaskbarMode, applyOsWindowChange: true);
        }

        public void SetTaskbarMode(bool enabled, bool applyOsWindowChange = true)
        {
            if (IsTaskbarMode == enabled) return;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (applyOsWindowChange && (_restoring || !ApplyWin32DockState(enabled))) return;
#endif
            IsTaskbarMode = enabled;
            Application.targetFrameRate = enabled ? 24 : VillageSettings.FrameLimit;

            OnTaskbarModeChanged?.Invoke(IsTaskbarMode);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private bool ApplyWin32DockState(bool dock)
        {
            IntPtr hwnd = ResolveWindowHandle();
            if (hwnd == IntPtr.Zero) return false;

            if (dock)
            {
                if (!TryGetWorkArea(hwnd, out var work)) return false;
                _savedMode = Screen.fullScreenMode;
                _wasMaximized = (_savedMode == FullScreenMode.Windowed || _savedMode == FullScreenMode.MaximizedWindow) && IsZoomed(hwnd);
                if (_wasMaximized) _savedMode = FullScreenMode.Windowed;
                // Capture the normal bounds too, so unmaximizing after a round trip still works.
                if (_wasMaximized) ShowWindow(hwnd, SW_RESTORE);
                if (!GetWindowRect(hwnd, out _savedRect) || !GetClientRect(hwnd, out var client))
                {
                    if (_wasMaximized) ShowWindow(hwnd, SW_MAXIMIZE);
                    return false;
                }
                _savedStyle = GetWindowLong(hwnd, GWL_STYLE);
                _savedResW = _savedMode == FullScreenMode.Windowed ? Mathf.Max(MinWidth, client.Right) : Screen.width;
                _savedResH = _savedMode == FullScreenMode.Windowed ? Mathf.Max(MinHeight, client.Bottom) : Screen.height;
                if (_savedMode == FullScreenMode.Windowed)
                {
                    // The minimum is a client size. Keep the original DPI-dependent non-client area.
                    _savedRect.Right += _savedResW - client.Right;
                    _savedRect.Bottom += _savedResH - client.Bottom;
                }
                _hasSavedWindowState = true;
                PlayerPrefs.SetInt(Pref+"Width", _savedResW);
                PlayerPrefs.SetInt(Pref+"Height", _savedResH);
                PlayerPrefs.SetInt(Pref+"Mode", (int)_savedMode);
                PlayerPrefs.SetInt(Pref+"Maximized",_wasMaximized ? 1 : 0);
                PlayerPrefs.SetInt(Pref+"Left",_savedRect.Left);
                PlayerPrefs.SetInt(Pref+"Top",_savedRect.Top);
                PlayerPrefs.SetInt(Pref+"Docked", 1);
                PlayerPrefs.Save();

                ResizeDock(hwnd, work);
            }
            else if (_hasSavedWindowState)
            {
                _hasSavedWindowState = false;
                PlayerPrefs.SetInt(Pref+"Docked",0);
                PlayerPrefs.Save();
                _nextSizeCheck = Time.unscaledTime + .4f;
                SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
                if (_savedMode != FullScreenMode.Windowed)
                    Screen.SetResolution(_savedResW, _savedResH, _savedMode);
                _settleFrames = 5;
                RestoreBounds(hwnd);
            }
            return true;
        }

        private void RestoreBounds(IntPtr hwnd)
        {
            int w = Math.Max(MinWidth, _savedRect.Right - _savedRect.Left);
            int h = Math.Max(MinHeight, _savedRect.Bottom - _savedRect.Top);
            SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
            SetWindowPos(hwnd, HWND_NOTOPMOST, _savedRect.Left, _savedRect.Top, w, h, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
            if (_wasMaximized) ShowWindow(hwnd, SW_MAXIMIZE);
        }

#if EBI_CAPTURE || DEVELOPMENT_BUILD
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        internal System.Collections.IEnumerator ProbeWindow(string directory)
        {
            var args = Environment.GetCommandLineArgs();
            var delay = new WaitForSecondsRealtime(.65f);
            yield return delay;
            IntPtr hwnd = ResolveWindowHandle();
            if (hwnd == IntPtr.Zero) throw new InvalidOperationException("Window not found");
            void Log(string phase)
            {
                GetWindowRect(hwnd,out var r);
                GetClientRect(hwnd,out var client);
                TryGetWorkArea(hwnd,out var work);
                bool top = (GetWindowLong(hwnd,-20) & 8) != 0;
                System.IO.File.AppendAllText(System.IO.Path.Combine(directory,"window.txt"),
                    $"{phase} {Screen.fullScreenMode} zoom={IsZoomed(hwnd)} top={top} dpi={GetDpiForWindow(hwnd)} rect={r.Left},{r.Top},{r.Right-r.Left},{r.Bottom-r.Top} client={client.Right}x{client.Bottom} screen={Screen.width}x{Screen.height} work={work}\n");
            }
            Log("startup");
            if (Array.IndexOf(args,"-checkRestore") >= 0)
            {
                yield return new WaitForSecondsRealtime(1.2f);
                Log("settled");
                yield break;
            }
            int index = Array.IndexOf(args,"-probeAt");
            if (index >= 0 && index+2 < args.Length)
            {
                SetWindowPos(hwnd, HWND_NOTOPMOST, int.Parse(args[index+1]), int.Parse(args[index+2]),0,0,1 | 0x10);
                yield return delay;
            }
            if (Array.IndexOf(args,"-probeMaximized") >= 0)
            {
                ShowWindow(hwnd,SW_MAXIMIZE);
                yield return delay;
            }
            Log("before");
            SetTaskbarMode(true);
            yield return delay;
            Log("dock");
            for (int i=0;i<2;i++)
            {
                CycleDockSize();
                yield return delay;
                Log(i==0?"wide":"small");
            }
            if (Array.IndexOf(args,"-probeQuit") >= 0) yield break;
            SetTaskbarMode(false);
            yield return delay;
            Log("restored");
        }
#endif

        private void OnDestroy()
        {
            if (!_quitting && IsTaskbarMode && _hasSavedWindowState)
                ApplyWin32DockState(false);
        }
#endif
    }
}
