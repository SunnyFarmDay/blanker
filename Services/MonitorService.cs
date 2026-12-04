using System.Runtime.InteropServices;
using Blanker.Native;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace Blanker.Services;

public static class MonitorService
{
    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();
        var index = 0;

        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
            (IntPtr hMonitor, IntPtr _, ref Win32.RECT _, IntPtr _) =>
            {
                var info = new Win32.MONITORINFOEX
                {
                    cbSize = Marshal.SizeOf<Win32.MONITORINFOEX>()
                };

                if (!Win32.GetMonitorInfo(hMonitor, ref info))
                    return true;

                index++;
                var isPrimary = (info.dwFlags & 0x1) != 0;
                var bounds = new Rect(
                    info.rcMonitor.Left,
                    info.rcMonitor.Top,
                    info.rcMonitor.Right - info.rcMonitor.Left,
                    info.rcMonitor.Bottom - info.rcMonitor.Top);

                monitors.Add(new MonitorInfo(
                    info.szDevice,
                    ($"Monitor {index}" + (isPrimary ? " (Primary)" : "") + $" — {(int)bounds.Width}×{(int)bounds.Height}"),
                    bounds,
                    isPrimary));

                return true;
            },
            IntPtr.Zero);

        return monitors;
    }

    public static MonitorInfo? FindMonitorAt(Point point, IEnumerable<MonitorInfo> monitors)
    {
        foreach (var monitor in monitors)
        {
            if (monitor.Bounds.Contains(point))
                return monitor;
        }

        return null;
    }

    public static Point GetCursorPosition()
    {
        Win32.GetCursorPos(out var point);
        return new Point(point.X, point.Y);
    }
}

