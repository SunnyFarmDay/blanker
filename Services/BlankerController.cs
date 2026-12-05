using System.Windows.Threading;
using Application = System.Windows.Application;

namespace Blanker.Services;

public sealed class BlankerController : IDisposable
{
    private readonly Dictionary<string, OverlayWindow> _overlays = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _enabledDevices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _blankDueAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _timer;
    private readonly AppSettings _settings;
    private readonly HotkeyService _hotkeys = new();
    private readonly WindowActivityService _windowActivity = new();
    private string? _cursorDevice;
    private string? _windowAwakeDevice;

    public event Action? SettingsChanged;
    public event Action? MonitorsChanged;

    public BlankerController()
    {
        _settings = SettingsStore.Load();
        foreach (var device in _settings.EnabledDevices)
            _enabledDevices.Add(device);

        _timer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += (_, _) => Tick();

        _hotkeys.HotkeyPressed += () =>
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null)
                return;

            if (dispatcher.CheckAccess())
                ToggleEnabledFromHotkey();
            else
                dispatcher.Invoke(ToggleEnabledFromHotkey);
        };

        _windowActivity.WindowActivatedOnBounds += bounds =>
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null)
                return;

            if (dispatcher.CheckAccess())
                OnWindowActivity(bounds);
            else
                dispatcher.BeginInvoke(() => OnWindowActivity(bounds));
        };
    }

    private void ToggleEnabledFromHotkey()
    {
        var enabled = !_settings.IsEnabled;
        SetEnabled(enabled);
        ToggleSound.Play(enabled);
    }

    public AppSettings Settings => _settings;

    public IReadOnlyList<MonitorInfo> Monitors { get; private set; } = Array.Empty<MonitorInfo>();

    public bool IsEnabled => _settings.IsEnabled;

    public void Start()
    {
        RefreshMonitors(selectAllIfEmpty: !_settings.HasSavedSelection);
        RegisterHotkeyFromSettings();
        // Keep registry in sync with saved preference (e.g. after moving the exe).
        StartupService.TrySetEnabled(_settings.LaunchOnStartup, out _);
        _windowActivity.Start();
        _timer.Start();
    }

    public void RefreshMonitors(bool selectAllIfEmpty = false)
    {
        Monitors = MonitorService.GetMonitors();

        if (selectAllIfEmpty && _enabledDevices.Count == 0)
        {
            foreach (var monitor in Monitors)
                _enabledDevices.Add(monitor.DeviceName);
        }
        else
        {
            _enabledDevices.RemoveWhere(device => Monitors.All(m => m.DeviceName != device));
        }

        SyncOverlays();
        ApplyStateImmediate();
        Persist();
        MonitorsChanged?.Invoke();
    }

    public void SetMonitorEnabled(string deviceName, bool enabled)
    {
        if (enabled)
            _enabledDevices.Add(deviceName);
        else
        {
            _enabledDevices.Remove(deviceName);
            _blankDueAt.Remove(deviceName);
        }

        _settings.HasSavedSelection = true;
        SyncOverlays();
        ApplyStateImmediate();
        Persist();
        MonitorsChanged?.Invoke();
    }

    public bool IsMonitorEnabled(string deviceName) => _enabledDevices.Contains(deviceName);

    public void SetEnabled(bool enabled)
    {
        if (_settings.IsEnabled == enabled)
            return;

        _settings.IsEnabled = enabled;
        if (!enabled)
        {
            _blankDueAt.Clear();
            foreach (var overlay in _overlays.Values)
                overlay.FadeClear();
        }
        else
        {
            ApplyStateImmediate();
            // Slight dim flash so enable is obvious; disable stays sound-only.
            foreach (var overlay in _overlays.Values)
                overlay.PlayEnableHint();
        }

        Persist();
        SettingsChanged?.Invoke();
    }

    public void SetBlankDelaySeconds(double seconds)
    {
        _settings.BlankDelaySeconds = Math.Clamp(seconds, 0, 600);
        _blankDueAt.Clear();
        Persist();
        SettingsChanged?.Invoke();
    }

    public void SetFadeDurationMs(int ms)
    {
        _settings.FadeDurationMs = Math.Clamp(ms, 50, 2000);
        foreach (var overlay in _overlays.Values)
            overlay.SetFadeDuration(_settings.FadeDurationMs);
        Persist();
        SettingsChanged?.Invoke();
    }

    public double GetMonitorBlankOpacity(string deviceName) =>
        _settings.GetBlankOpacity(deviceName);

    public void PreviewMonitorOpacity(string deviceName, double opacity)
    {
        _settings.SetBlankOpacity(deviceName, opacity);
        EnsureOverlayForPreview(deviceName);
        if (_overlays.TryGetValue(deviceName, out var overlay))
            overlay.BeginOpacityPreview(_settings.GetBlankOpacity(deviceName));
    }

    public void CommitMonitorOpacity(string deviceName)
    {
        if (_overlays.TryGetValue(deviceName, out var overlay))
            overlay.EndOpacityPreview();

        Persist();

        // Preview may have created a temp overlay for a disabled monitor — drop it.
        if (!_enabledDevices.Contains(deviceName))
        {
            if (_overlays.TryGetValue(deviceName, out overlay))
            {
                overlay.Close();
                _overlays.Remove(deviceName);
            }

            return;
        }

        if (!_overlays.TryGetValue(deviceName, out overlay))
            return;

        var cursor = MonitorService.GetCursorPosition();
        _cursorDevice = MonitorService.FindMonitorAt(cursor, Monitors)?.DeviceName;

        if (!_settings.IsEnabled)
        {
            overlay.FadeClear();
            return;
        }

        if (ShouldStayAwake(deviceName))
        {
            _blankDueAt.Remove(deviceName);
            overlay.FadeClear();
        }
        else
        {
            _blankDueAt[deviceName] = DateTime.UtcNow;
            overlay.SetBlankOpacity(_settings.GetBlankOpacity(deviceName));
            overlay.FadeToBlack();
        }
    }

    private void EnsureOverlayForPreview(string deviceName)
    {
        if (_overlays.ContainsKey(deviceName))
            return;

        var monitor = Monitors.FirstOrDefault(m =>
            string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
        if (monitor is null)
            return;

        // Temporarily show overlay for live preview even if monitor isn't enabled yet.
        var overlay = new OverlayWindow(monitor, _settings.FadeDurationMs, _settings.GetBlankOpacity(deviceName));
        overlay.Show();
        _overlays[deviceName] = overlay;
    }

    public void SetWakeOnWindowActivity(bool enabled)
    {
        _settings.WakeOnWindowActivity = enabled;
        if (!enabled)
            _windowAwakeDevice = null;
        Persist();
        SettingsChanged?.Invoke();
    }

    public bool SetLaunchOnStartup(bool enabled, out string? error)
    {
        if (!StartupService.TrySetEnabled(enabled, out error))
            return false;

        _settings.LaunchOnStartup = enabled;
        Persist();
        SettingsChanged?.Invoke();
        return true;
    }

    public bool TrySetHotkey(System.Windows.Input.ModifierKeys modifiers, System.Windows.Input.Key key, out string? error)
    {
        if (!_hotkeys.TryRegister(modifiers, key, out error))
            return false;

        _settings.SetHotkey(modifiers, key);
        Persist();
        SettingsChanged?.Invoke();
        return true;
    }

    public void RestoreDefaults()
    {
        var defaults = AppSettings.CreateDefaults();
        _settings.IsEnabled = defaults.IsEnabled;
        _settings.BlankDelaySeconds = defaults.BlankDelaySeconds;
        _settings.FadeDurationMs = defaults.FadeDurationMs;
        _settings.BlankOpacity = defaults.BlankOpacity;
        _settings.BlankOpacityByDevice = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        _settings.WakeOnWindowActivity = defaults.WakeOnWindowActivity;
        _settings.LaunchOnStartup = defaults.LaunchOnStartup;
        StartupService.TrySetEnabled(_settings.LaunchOnStartup, out _);
        _settings.SetHotkey(defaults.GetModifiers(), defaults.GetKey());
        _windowAwakeDevice = null;

        foreach (var (device, overlay) in _overlays)
        {
            overlay.SetFadeDuration(_settings.FadeDurationMs);
            overlay.SetBlankOpacity(_settings.GetBlankOpacity(device));
        }

        RegisterHotkeyFromSettings();
        _blankDueAt.Clear();
        ApplyStateImmediate();
        Persist();
        SettingsChanged?.Invoke();
    }

    private void RegisterHotkeyFromSettings()
    {
        if (!_hotkeys.TryRegister(_settings.GetModifiers(), _settings.GetKey(), out _))
        {
            // Keep previous registration attempt cleared; user can pick another combo in settings.
        }
    }

    private void SyncOverlays()
    {
        foreach (var stale in _overlays.Keys.Where(id => !_enabledDevices.Contains(id)).ToList())
        {
            _overlays[stale].Close();
            _overlays.Remove(stale);
            _blankDueAt.Remove(stale);
        }

        var byDevice = Monitors.ToDictionary(m => m.DeviceName, StringComparer.OrdinalIgnoreCase);
        foreach (var device in _enabledDevices)
        {
            if (!byDevice.TryGetValue(device, out var monitor))
                continue;

            if (_overlays.TryGetValue(device, out var existing))
            {
                if (existing.Monitor.Bounds == monitor.Bounds)
                {
                    existing.SetFadeDuration(_settings.FadeDurationMs);
                    existing.SetBlankOpacity(_settings.GetBlankOpacity(device));
                    continue;
                }

                existing.Close();
                _overlays.Remove(device);
            }

            var opacity = _settings.GetBlankOpacity(device);
            var overlay = new OverlayWindow(monitor, _settings.FadeDurationMs, opacity);
            overlay.Show();
            _overlays[device] = overlay;
        }
    }

    private void OnWindowActivity(System.Windows.Rect bounds)
    {
        if (!_settings.IsEnabled || !_settings.WakeOnWindowActivity)
            return;

        var center = new System.Windows.Point(
            bounds.X + bounds.Width / 2,
            bounds.Y + bounds.Height / 2);
        var monitor = MonitorService.FindMonitorAt(center, Monitors);
        if (monitor is null || !_overlays.TryGetValue(monitor.DeviceName, out var overlay))
            return;

        _windowAwakeDevice = monitor.DeviceName;
        _blankDueAt.Remove(monitor.DeviceName);
        overlay.FadeClear();
    }

    private void RefreshWindowAwakeDevice()
    {
        if (!_settings.WakeOnWindowActivity)
        {
            _windowAwakeDevice = null;
            return;
        }

        if (!WindowActivityService.TryGetForegroundWakeBounds(out var bounds))
        {
            _windowAwakeDevice = null;
            return;
        }

        var center = new System.Windows.Point(
            bounds.X + bounds.Width / 2,
            bounds.Y + bounds.Height / 2);
        var monitor = MonitorService.FindMonitorAt(center, Monitors);
        _windowAwakeDevice = monitor is not null && _overlays.ContainsKey(monitor.DeviceName)
            ? monitor.DeviceName
            : null;
    }

    private bool ShouldStayAwake(string device) =>
        device == _cursorDevice ||
        (_settings.WakeOnWindowActivity && device == _windowAwakeDevice);

    private void Tick()
    {
        var cursor = MonitorService.GetCursorPosition();
        var current = MonitorService.FindMonitorAt(cursor, Monitors);
        var device = current?.DeviceName;
        var now = DateTime.UtcNow;

        RefreshWindowAwakeDevice();

        if (device != _cursorDevice)
        {
            // Mouse entered a monitor: clear it immediately and refresh its blank timer.
            if (device is not null && _overlays.ContainsKey(device))
            {
                _blankDueAt.Remove(device);
                _overlays[device].FadeClear();
            }

            // Mouse left a monitor: start / refresh blank countdown for that display.
            if (_cursorDevice is not null && _overlays.ContainsKey(_cursorDevice) && _settings.IsEnabled
                && !ShouldStayAwake(_cursorDevice))
                _blankDueAt[_cursorDevice] = now.AddSeconds(_settings.BlankDelaySeconds);

            _cursorDevice = device;
        }

        if (!_settings.IsEnabled)
            return;

        foreach (var (overlayDevice, overlay) in _overlays)
        {
            if (ShouldStayAwake(overlayDevice))
            {
                _blankDueAt.Remove(overlayDevice);
                // Idempotent — StartFade no-ops if already clearing/clear (no per-tick restart).
                overlay.FadeClear();
                continue;
            }

            if (!_blankDueAt.TryGetValue(overlayDevice, out var dueAt))
            {
                _blankDueAt[overlayDevice] = now.AddSeconds(_settings.BlankDelaySeconds);
                dueAt = _blankDueAt[overlayDevice];
            }

            if (now >= dueAt)
                overlay.FadeToBlack();
        }
    }

    private void ApplyStateImmediate()
    {
        var cursor = MonitorService.GetCursorPosition();
        _cursorDevice = MonitorService.FindMonitorAt(cursor, Monitors)?.DeviceName;
        _blankDueAt.Clear();

        if (!_settings.IsEnabled)
        {
            foreach (var overlay in _overlays.Values)
                overlay.FadeClear();
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var (device, overlay) in _overlays)
        {
            if (device == _cursorDevice)
            {
                overlay.FadeClear();
            }
            else
            {
                _blankDueAt[device] = now.AddSeconds(_settings.BlankDelaySeconds);
                if (_settings.BlankDelaySeconds <= 0)
                    overlay.FadeToBlack();
                else
                    overlay.FadeClear();
            }
        }
    }

    private void Persist()
    {
        _settings.EnabledDevices = _enabledDevices.ToList();
        SettingsStore.Save(_settings);
    }

    public void Dispose()
    {
        _timer.Stop();
        _windowActivity.Dispose();
        _hotkeys.Dispose();
        foreach (var overlay in _overlays.Values)
            overlay.Close();
        _overlays.Clear();
    }
}
