using System;
using UnityEngine;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace EbiHakoniwa.Presentation
{
    /// <summary>
    /// Manages toggling between full active window mode and compact Taskbar Dock Mode.
    /// On standalone Windows, uses Win32 SPI_GETWORKAREA + SetWindowLong/SetWindowPos to dock
    /// directly above the Windows Taskbar as a lightweight always-visible desktop colony widget.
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

        public void CycleDockSize()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (!IsTaskbarMode || !_hasSavedWindowState) return;
            _preset = (_preset + 1) % 3;
            ResizeDock(_hwnd);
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

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);

        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const uint SPI_GETWORKAREA = 0x0030;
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

        private void LateUpdate()
        {
            if (IsTaskbarMode || Screen.fullScreen || Time.unscaledTime < _nextSizeCheck ||
                Screen.width <= 0 || Screen.height <= 0) return;
            if (Screen.width >= MinWidth && Screen.height >= MinHeight) return;
            var size = WindowSize(Screen.width, Screen.height, 0, false);
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            _nextSizeCheck = Time.unscaledTime + .4f;
        }

        private void ResizeDock(IntPtr hwnd)
        {
            if (!SystemParametersInfo(SPI_GETWORKAREA, 0, out RECT work, 0)) return;
            var size = WindowSize(work.Right - work.Left, work.Bottom - work.Top, _preset, true);
            // Let Unity compute the client size from the original window style on every switch.
            SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
            Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
            int borderless = (_savedStyle & ~(WS_CAPTION | WS_THICKFRAME)) | WS_POPUP;
            SetWindowLong(hwnd, GWL_STYLE, borderless);
            SetWindowPos(hwnd, HWND_TOPMOST, work.Right - size.x, work.Bottom - size.y,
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
            if (applyOsWindowChange && enabled && ResolveWindowHandle() == IntPtr.Zero) return;
#endif
            IsTaskbarMode = enabled;
            Application.targetFrameRate = enabled ? 24 : 60;

            if (applyOsWindowChange)
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                ApplyWin32DockState(enabled);
#endif
            }

            OnTaskbarModeChanged?.Invoke(IsTaskbarMode);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private void ApplyWin32DockState(bool dock)
        {
            IntPtr hwnd = ResolveWindowHandle();
            if (hwnd == IntPtr.Zero) return;

            if (dock)
            {
                _savedStyle = GetWindowLong(hwnd, GWL_STYLE);
                GetWindowRect(hwnd, out _savedRect);
                _savedResW = Mathf.Max(MinWidth, Screen.width);
                _savedResH = Mathf.Max(MinHeight, Screen.height);
                _hasSavedWindowState = true;

                ResizeDock(hwnd);
            }
            else if (_hasSavedWindowState)
            {
                _hasSavedWindowState = false;
                _nextSizeCheck = Time.unscaledTime + .4f;
                SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
                Screen.SetResolution(_savedResW, _savedResH, FullScreenMode.Windowed);
                int w = Math.Max(MinWidth, _savedRect.Right - _savedRect.Left);
                int h = Math.Max(MinHeight, _savedRect.Bottom - _savedRect.Top);
                SetWindowPos(hwnd, HWND_NOTOPMOST, _savedRect.Left, _savedRect.Top, w, h, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
            }
        }

        private void OnDestroy()
        {
            if (IsTaskbarMode && _hasSavedWindowState)
                ApplyWin32DockState(false);
        }
#endif
    }
}
