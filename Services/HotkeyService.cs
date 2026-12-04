using System.Runtime.InteropServices;
using System.Windows.Input;
using Blanker.Native;

namespace Blanker.Services;

public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0xB1A4;
    private static readonly string WindowClassName = "BlankerHotkeyMsgWnd_" + Guid.NewGuid().ToString("N");

    private readonly Win32.WndProc _wndProc;
    private readonly IntPtr _hwnd;
    private bool _registered;
    private bool _disposed;

    public event Action? HotkeyPressed;

    public HotkeyService()
    {
        // Keep delegate alive for native callback lifetime.
        _wndProc = WndProc;

        var hInstance = Win32.GetModuleHandleW(null);
        var wc = new Win32.WNDCLASS
        {
            lpfnWndProc = _wndProc,
            hInstance = hInstance,
            lpszClassName = WindowClassName
        };

        Win32.RegisterClassW(ref wc);

        // Message-only window: receives WM_HOTKEY globally, independent of focused monitor/app UI.
        _hwnd = Win32.CreateWindowExW(
            0,
            WindowClassName,
            "BlankerHotkey",
            0,
            0, 0, 0, 0,
            Win32.HWND_MESSAGE,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException($"Failed to create hotkey window ({Marshal.GetLastWin32Error()}).");
    }

    public bool TryRegister(ModifierKeys modifiers, Key key, out string? error)
    {
        Unregister();

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0 || key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System)
        {
            error = "Choose a non-modifier key.";
            return false;
        }

        uint mods = Win32.MOD_NOREPEAT;
        if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= Win32.MOD_ALT;
        if (modifiers.HasFlag(ModifierKeys.Control)) mods |= Win32.MOD_CONTROL;
        if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= Win32.MOD_SHIFT;
        if (modifiers.HasFlag(ModifierKeys.Windows)) mods |= Win32.MOD_WIN;

        if (mods == Win32.MOD_NOREPEAT)
        {
            error = "Add at least one modifier (Ctrl / Alt / Shift).";
            return false;
        }

        if (!Win32.RegisterHotKey(_hwnd, HotkeyId, mods, (uint)vk))
        {
            error = $"Could not register hotkey (error {Marshal.GetLastWin32Error()}). Try another combo.";
            return false;
        }

        _registered = true;
        error = null;
        return true;
    }

    public void Unregister()
    {
        if (!_registered || _hwnd == IntPtr.Zero)
            return;

        Win32.UnregisterHotKey(_hwnd, HotkeyId);
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            return IntPtr.Zero;
        }

        return Win32.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Unregister();
        if (_hwnd != IntPtr.Zero)
            Win32.DestroyWindow(_hwnd);

        GC.KeepAlive(_wndProc);
    }
}
