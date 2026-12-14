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

        private const int DockWidth = 540;
        private const int DockHeight = 148;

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

        private IntPtr ResolveWindowHandle()
        {
            if (_hwnd != IntPtr.Zero) return _hwnd;
            _hwnd = GetActiveWindow();
            if (_hwnd == IntPtr.Zero)
                _hwnd = FindWindow(null, Application.productName);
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
            IsTaskbarMode = enabled;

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
                if (!_hasSavedWindowState)
                {
                    _savedStyle = GetWindowLong(hwnd, GWL_STYLE);
                    GetWindowRect(hwnd, out _savedRect);
                    _savedResW = Mathf.Max(640, Screen.width);
                    _savedResH = Mathf.Max(480, Screen.height);
                    _hasSavedWindowState = true;
                }

                Screen.SetResolution(DockWidth, DockHeight, FullScreenMode.Windowed);
                int borderless = (_savedStyle & ~(WS_CAPTION | WS_THICKFRAME)) | WS_POPUP;
                SetWindowLong(hwnd, GWL_STYLE, borderless);

                if (SystemParametersInfo(SPI_GETWORKAREA, 0, out RECT workArea, 0))
                {
                    int x = workArea.Right - DockWidth - 12;
                    int y = workArea.Bottom - DockHeight - 4;
                    SetWindowPos(hwnd, HWND_TOPMOST, x, y, DockWidth, DockHeight, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
                }
            }
            else if (_hasSavedWindowState)
            {
                SetWindowLong(hwnd, GWL_STYLE, _savedStyle);
                Screen.SetResolution(_savedResW, _savedResH, FullScreenMode.Windowed);
                int w = Math.Max(640, _savedRect.Right - _savedRect.Left);
                int h = Math.Max(480, _savedRect.Bottom - _savedRect.Top);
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
