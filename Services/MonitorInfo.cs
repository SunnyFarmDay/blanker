namespace Blanker.Services;

public sealed record MonitorInfo(
    string DeviceName,
    string DisplayName,
    System.Windows.Rect Bounds,
    bool IsPrimary);
