using System.Numerics;
using System.Runtime.InteropServices;
using GeminiMousePendant.Native;

namespace GeminiMousePendant.Core;

public sealed class GlobalMouseHook : IDisposable
{
    private IntPtr _hookId = IntPtr.Zero;
    private Win32.LowLevelMouseProc? _proc;
    private bool _swallowedAltDown;

    public event Action<Vector2>? GlobalMouseClick;
    public Func<Vector2, bool>? OnAltLeftDown;
    public event Action<Vector2>? OnAltLeftUp;
    public event Action<Vector2>? OnAltMouseMove;

    public void Install()
    {
        if (_hookId != IntPtr.Zero) return;
        _proc = HookCallback;
        IntPtr hMod = Win32.GetModuleHandle(null);
        _hookId = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _proc, hMod, 0);
        if (_hookId == IntPtr.Zero)
            _hookId = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _proc, IntPtr.Zero, 0);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            var info = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
            var pt = new Vector2(info.pt.X, info.pt.Y);

            if (msg == Win32.WM_LBUTTONDOWN)
            {
                // Clean up only if a previous mouse-up was truly lost over a UAC window
                if (_swallowedAltDown)
                {
                    _swallowedAltDown = false;
                    OnAltLeftUp?.Invoke(pt);
                }

                if (Win32.IsAltPressed() && OnAltLeftDown != null && OnAltLeftDown(pt))
                {
                    _swallowedAltDown = true;
                    return (IntPtr)1;
                }
                GlobalMouseClick?.Invoke(pt);
            }
            else if (msg == Win32.WM_LBUTTONUP)
            {
                if (_swallowedAltDown)
                {
                    _swallowedAltDown = false;
                    OnAltLeftUp?.Invoke(pt);
                    return (IntPtr)1;
                }
            }
            else if (msg == Win32.WM_RBUTTONDOWN || msg == Win32.WM_MBUTTONDOWN)
            {
                if (!Win32.IsAltPressed())
                {
                    GlobalMouseClick?.Invoke(pt);
                }
            }
            else if (msg == Win32.WM_MOUSEMOVE)
            {
                if (Win32.IsAltPressed() || _swallowedAltDown)
                {
                    OnAltMouseMove?.Invoke(pt);
                }
            }
        }

        return Win32.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hookId != IntPtr.Zero)
        {
            Win32.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
        _proc = null;
    }
}
