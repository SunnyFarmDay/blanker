using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Blanker.Native;
using Blanker.Services;
using Window = System.Windows.Window;

namespace Blanker;

public partial class OverlayWindow : Window
{
    private TimeSpan _fadeDuration;
    private double _blankOpacity = 1.0;
    private bool _wantBlanked;
    private bool _previewing;
    private bool _pulsing;
    private bool _clickThrough;
    private double _targetVeil = 0;
    private bool _isAnimating;

    public MonitorInfo Monitor { get; }

    public OverlayWindow(MonitorInfo monitor, int fadeDurationMs = 280, double blankOpacity = 1.0)
    {
        Monitor = monitor;
        _fadeDuration = TimeSpan.FromMilliseconds(Math.Clamp(fadeDurationMs, 50, 2000));
        _blankOpacity = ClampOpacity(blankOpacity);
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            PlaceOnMonitor();
            ApplyExtendedStyles();
            SetClickThrough(true);
        };
    }

    private double VeilOpacity
    {
        get => Veil.Opacity;
        set => Veil.Opacity = value;
    }

    public void SetFadeDuration(int fadeDurationMs)
    {
        _fadeDuration = TimeSpan.FromMilliseconds(Math.Clamp(fadeDurationMs, 50, 2000));
    }

    public void SetBlankOpacity(double opacity)
    {
        var next = ClampOpacity(opacity);
        if (Math.Abs(_blankOpacity - next) < 0.001)
            return;

        _blankOpacity = next;

        if (_previewing)
        {
            SnapVeil(_blankOpacity);
            return;
        }

        if (_wantBlanked)
            StartFade(_blankOpacity);
    }

    public void BeginOpacityPreview(double opacity)
    {
        _blankOpacity = ClampOpacity(opacity);
        _previewing = true;
        _wantBlanked = true;
        SetClickThrough(true);
        SnapVeil(_blankOpacity);
    }

    public void EndOpacityPreview()
    {
        _previewing = false;
    }

    public void FadeToBlack()
    {
        if (_previewing || _pulsing)
            return;

        _wantBlanked = true;
        SetClickThrough(true);
        StartFade(_blankOpacity);
    }

    public void FadeClear()
    {
        if (_previewing || _pulsing)
            return;

        _wantBlanked = false;
        StartFade(0);
    }

    /// <summary>Subtle dim → clear flash so enable feels acknowledged.</summary>
    public void PlayEnableHint()
    {
        if (_previewing || _pulsing)
            return;

        _pulsing = true;
        SetClickThrough(true);

        var from = VeilOpacity;
        Veil.BeginAnimation(UIElement.OpacityProperty, null);
        VeilOpacity = from;
        _isAnimating = true;

        const double peak = 0.18;
        var up = new DoubleAnimation(from, peak, TimeSpan.FromMilliseconds(90))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        up.Completed += (_, _) =>
        {
            if (!_pulsing)
                return;

            var down = new DoubleAnimation(peak, 0, TimeSpan.FromMilliseconds(160))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };

            down.Completed += (_, _) =>
            {
                Veil.BeginAnimation(UIElement.OpacityProperty, null);
                VeilOpacity = 0;
                _targetVeil = 0;
                _isAnimating = false;
                _pulsing = false;

                // Resume whatever blank/clear state Tick already wanted.
                if (_wantBlanked)
                    StartFade(_blankOpacity);
                else
                    StartFade(0);
            };

            Veil.BeginAnimation(UIElement.OpacityProperty, down);
        };

        _targetVeil = peak;
        Veil.BeginAnimation(UIElement.OpacityProperty, up);
    }

    private void StartFade(double target)
    {
        target = Math.Clamp(target, 0, 1);

        // Already going there or already there — never restart mid-fade.
        if (_isAnimating && Math.Abs(_targetVeil - target) < 0.001)
            return;
        if (!_isAnimating && Math.Abs(VeilOpacity - target) < 0.015)
        {
            VeilOpacity = target;
            _targetVeil = target;
            return;
        }

        var from = VeilOpacity;
        // If superseding another fade, continue from current visual value.
        Veil.BeginAnimation(UIElement.OpacityProperty, null);
        VeilOpacity = from;

        _targetVeil = target;
        _isAnimating = true;

        // Scale duration by remaining distance so a mid-fade reverse still feels right.
        var fullSpan = Math.Max(_blankOpacity, 0.05);
        var distance = Math.Abs(target - from);
        var ms = _fadeDuration.TotalMilliseconds * Math.Clamp(distance / fullSpan, 0.15, 1.0);
        var duration = new Duration(TimeSpan.FromMilliseconds(Math.Max(ms, 50)));

        var animation = new DoubleAnimation(from, target, duration)
        {
            // HoldEnd keeps the animated value without a Completed snap hitch.
            FillBehavior = FillBehavior.HoldEnd,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };

        animation.Completed += (_, _) =>
        {
            if (Math.Abs(_targetVeil - target) > 0.001)
                return; // superseded

            _isAnimating = false;
            // Bake value then clear animation clock to avoid later jumps.
            var baked = target;
            Veil.BeginAnimation(UIElement.OpacityProperty, null);
            VeilOpacity = baked;

            if (!_wantBlanked && !_previewing)
                SetClickThrough(true);
        };

        Veil.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    private void SnapVeil(double target)
    {
        Veil.BeginAnimation(UIElement.OpacityProperty, null);
        VeilOpacity = target;
        _targetVeil = target;
        _isAnimating = false;
    }

    private static double ClampOpacity(double opacity) => Math.Clamp(opacity, 0.05, 1.0);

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
