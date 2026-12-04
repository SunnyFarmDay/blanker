using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Blanker.Native;
using Blanker.Services;
using Window = System.Windows.Window;

namespace Blanker;

public partial class OverlayWindow : Window
{
    private Duration _fadeDuration;
    private bool _isBlackedOut;
    private bool _clickThrough;

    public MonitorInfo Monitor { get; }

    public OverlayWindow(MonitorInfo monitor, int fadeDurationMs = 280)
    {
        Monitor = monitor;
        _fadeDuration = new Duration(TimeSpan.FromMilliseconds(fadeDurationMs));
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            PlaceOnMonitor();
            ApplyExtendedStyles();
            SetClickThrough(true);
        };
    }

    public void SetFadeDuration(int fadeDurationMs)
    {
        _fadeDuration = new Duration(TimeSpan.FromMilliseconds(Math.Clamp(fadeDurationMs, 50, 2000)));
    }

    public void FadeToBlack()
    {
        if (_isBlackedOut)
            return;

        _isBlackedOut = true;
        SetClickThrough(false);
        BeginAnimation(OpacityProperty, new DoubleAnimation(Opacity, 1.0, _fadeDuration)
        {
            FillBehavior = FillBehavior.HoldEnd,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        });
    }

    public void FadeClear()
    {
        if (!_isBlackedOut && Opacity <= 0.01)
            return;

        _isBlackedOut = false;
        var animation = new DoubleAnimation(Opacity, 0.0, _fadeDuration)
        {
            FillBehavior = FillBehavior.HoldEnd,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        animation.Completed += (_, _) =>
        {
            if (!_isBlackedOut)
                SetClickThrough(true);
        };
        BeginAnimation(OpacityProperty, animation);
    }

    private void PlaceOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var b = Monitor.Bounds;
        Win32.SetWindowPos(
            hwnd,
            Win32.HWND_TOPMOST,
            (int)b.X,
            (int)b.Y,
            (int)b.Width,
            (int)b.Height,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
    }

    private void ApplyExtendedStyles()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        exStyle |= Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_LAYERED;
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    private void SetClickThrough(bool enabled)
    {
        if (_clickThrough == enabled && PresentationSource.FromVisual(this) is not null)
            return;

        _clickThrough = enabled;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        var exStyle = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        if (enabled)
            exStyle |= Win32.WS_EX_TRANSPARENT;
        else
            exStyle &= ~Win32.WS_EX_TRANSPARENT;

        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(exStyle));
    }
}
