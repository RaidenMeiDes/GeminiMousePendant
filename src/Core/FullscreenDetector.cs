using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using GeminiMousePendant.Native;

namespace GeminiMousePendant.Core;

public static class FullscreenDetector
{
    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0x00C00000L;

    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "DV2ControlHost",
        "MsgrIMEWindowClass",
        "SysShadow",
        "Button",
        "Windows.UI.Core.CoreWindow"
    };

    private static readonly uint CurrentPid = (uint)Process.GetCurrentProcess().Id;

    public static bool IsForegroundFullscreenOnCursorMonitor(System.Numerics.Vector2 cursorPos)
    {
        IntPtr hwnd = Win32.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !Win32.IsWindowVisible(hwnd))
            return false;

        Win32.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == CurrentPid)
            return false;

        var sb = new StringBuilder(128);
        Win32.GetClassName(hwnd, sb, sb.Capacity);
        if (IgnoredClasses.Contains(sb.ToString()))
            return false;

        if (!Win32.GetWindowRect(hwnd, out var winRect))
            return false;

        if (winRect.Width <= 0 || winRect.Height <= 0)
            return false;

        IntPtr winMonitor = Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST);
        if (winMonitor == IntPtr.Zero)
            return false;

        // Multi-monitor friendly: only hide if cursor is on the same monitor as the fullscreen app
        IntPtr cursorMonitor = Win32.MonitorFromPoint(
            new Win32.POINT((int)Math.Round(cursorPos.X), (int)Math.Round(cursorPos.Y)),
            Win32.MONITOR_DEFAULTTONEAREST);
        if (cursorMonitor != IntPtr.Zero && cursorMonitor != winMonitor)
            return false;

        var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(winMonitor, ref info))
            return false;

        var mon = info.rcMonitor;
        bool coversFullMonitor =
            winRect.Left <= mon.Left + 2 &&
            winRect.Top <= mon.Top + 2 &&
            winRect.Right >= mon.Right - 2 &&
            winRect.Bottom >= mon.Bottom - 2;

        if (!coversFullMonitor)
            return false;

        // If the taskbar is auto-hidden (rcWork == rcMonitor), exclude regular titled maximized windows
        bool taskbarVisible =
            info.rcWork.Left != mon.Left ||
            info.rcWork.Top != mon.Top ||
            info.rcWork.Right != mon.Right ||
            info.rcWork.Bottom != mon.Bottom;

        if (!taskbarVisible)
        {
            long style = Win32.GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            if ((style & WS_CAPTION) == WS_CAPTION)
                return false;
        }

        return true;
    }
}
