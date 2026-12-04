using System.Text;
using Blanker.Native;
using Rect = System.Windows.Rect;

namespace Blanker.Services;

/// <summary>
/// Watches foreground / show / unminimize events and reports the monitor
/// a meaningful top-level window is on (for waking blanked displays).
/// </summary>
public sealed class WindowActivityService : IDisposable
{
    private readonly Win32.WinEventDelegate _callback;
    private readonly List<IntPtr> _hooks = [];
    private bool _disposed;

    public event Action<Rect>? WindowActivatedOnBounds;

    public WindowActivityService()
    {
        // Keep delegate alive for native lifetime.
        _callback = OnWinEvent;
    }

    public void Start()
    {
        Hook(Win32.EVENT_SYSTEM_FOREGROUND, Win32.EVENT_SYSTEM_FOREGROUND);
        Hook(Win32.EVENT_SYSTEM_MINIMIZEEND, Win32.EVENT_SYSTEM_MINIMIZEEND);
        Hook(Win32.EVENT_OBJECT_SHOW, Win32.EVENT_OBJECT_SHOW);
    }

    private void Hook(uint eventMin, uint eventMax)
    {
        var hook = Win32.SetWinEventHook(
            eventMin,
            eventMax,
            IntPtr.Zero,
            _callback,
            0,
            0,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);

        if (hook != IntPtr.Zero)
            _hooks.Add(hook);
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero || idObject != Win32.OBJID_WINDOW || idChild != 0)
            return;

        var root = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
        if (root == IntPtr.Zero)
            root = hwnd;

        if (!TryGetWakeBounds(root, out var bounds))
            return;

        WindowActivatedOnBounds?.Invoke(bounds);
    }

    public static bool TryGetForegroundWakeBounds(out Rect bounds)
    {
        var hwnd = Win32.GetForegroundWindow();
        return TryGetWakeBounds(hwnd, out bounds);
    }

    public static bool TryGetWakeBounds(IntPtr hwnd, out Rect bounds)
    {
        bounds = default;
        if (hwnd == IntPtr.Zero || !Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd))
            return false;

        var style = Win32.GetWindowLongPtr(hwnd, Win32.GWL_STYLE).ToInt64();
        var exStyle = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();

        if ((style & Win32.WS_VISIBLE) == 0)
            return false;

        if ((exStyle & Win32.WS_EX_NOACTIVATE) != 0)
            return false;
        if ((exStyle & Win32.WS_EX_TOOLWINDOW) != 0 && (exStyle & Win32.WS_EX_APPWINDOW) == 0)
            return false;

        if (!Win32.GetWindowRect(hwnd, out var rc))
            return false;

        var width = rc.Right - rc.Left;
        var height = rc.Bottom - rc.Top;
        if (width < 120 || height < 80)
            return false;

        var className = new StringBuilder(256);
        Win32.GetClassName(hwnd, className, className.Capacity);
        var cls = className.ToString();
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW"
            or "Windows.UI.Core.CoreWindow" or "ForegroundStaging")
            return false;

        bounds = new Rect(rc.Left, rc.Top, width, height);
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        foreach (var hook in _hooks)
            Win32.UnhookWinEvent(hook);
        _hooks.Clear();
        GC.KeepAlive(_callback);
    }
}
