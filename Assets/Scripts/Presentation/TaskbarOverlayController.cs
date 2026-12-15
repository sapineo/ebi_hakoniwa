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

        public static RectInt DockBounds(RectInt work, int preset)
        {
            var size = WindowSize(work.width, work.height, preset, true);
            return new RectInt(work.xMax - size.x, work.yMax - size.y, size.x, size.y);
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

        private static bool TryGetWorkArea(IntPtr hwnd, out RectInt area)
        {
            var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            area = default;
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return false;
            var r = info.Work;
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
        private bool _quitting;

        private void OnApplicationQuit()
        {
            _quitting = true;
            // Hide the player before Unity restores the desktop display mode.
            var hwnd = ResolveWindowHandle();
            if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0);
        }

        private void LateUpdate()
        {
            if (_quitting || IsTaskbarMode || Screen.fullScreen || Time.unscaledTime < _nextSizeCheck ||
                Screen.width <= 0 || Screen.height <= 0) return;
            if (Screen.width >= MinWidth && Screen.height >= MinHeight) return;
            var size = WindowSize(Screen.width, Screen.height, 0, false);
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            _nextSizeCheck = Time.unscaledTime + .4f;
        }

        private void ResizeDock(IntPtr hwnd, RectInt work)
        {
            var bounds = DockBounds(work, _preset);
            var size = bounds.size;
            // Let Unity compute the client size from the original window style on every switch.
            SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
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
            if (applyOsWindowChange && !ApplyWin32DockState(enabled)) return;
#endif
            IsTaskbarMode = enabled;
            Application.targetFrameRate = enabled ? 24 : 60;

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
                _wasMaximized = _savedMode == FullScreenMode.Windowed && IsZoomed(hwnd);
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
                _hasSavedWindowState = true;

                ResizeDock(hwnd, work);
            }
            else if (_hasSavedWindowState)
            {
                _hasSavedWindowState = false;
                _nextSizeCheck = Time.unscaledTime + .4f;
                SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
                if (!_wasMaximized) Screen.SetResolution(_savedResW, _savedResH, _savedMode);
                int w = Math.Max(MinWidth, _savedRect.Right - _savedRect.Left);
                int h = Math.Max(MinHeight, _savedRect.Bottom - _savedRect.Top);
                SetWindowPos(hwnd, HWND_NOTOPMOST, _savedRect.Left, _savedRect.Top, w, h, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
                if (_wasMaximized) ShowWindow(hwnd, SW_MAXIMIZE);
            }
            return true;
        }

        private void OnDestroy()
        {
            if (!_quitting && IsTaskbarMode && _hasSavedWindowState)
                ApplyWin32DockState(false);
        }
#endif
    }
}
