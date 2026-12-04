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
    private string? _cursorDevice;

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
        _settings.SetHotkey(defaults.GetModifiers(), defaults.GetKey());

        foreach (var overlay in _overlays.Values)
            overlay.SetFadeDuration(_settings.FadeDurationMs);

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
                    continue;
                }

                existing.Close();
                _overlays.Remove(device);
            }

            var overlay = new OverlayWindow(monitor, _settings.FadeDurationMs);
            overlay.Show();
            _overlays[device] = overlay;
        }
    }

    private void Tick()
    {
        var cursor = MonitorService.GetCursorPosition();
        var current = MonitorService.FindMonitorAt(cursor, Monitors);
        var device = current?.DeviceName;
        var now = DateTime.UtcNow;

        if (device != _cursorDevice)
        {
            // Mouse entered a monitor: clear it immediately and refresh its blank timer.
            if (device is not null && _overlays.ContainsKey(device))
            {
                _blankDueAt.Remove(device);
                _overlays[device].FadeClear();
            }

            // Mouse left a monitor: start / refresh blank countdown for that display.
            if (_cursorDevice is not null && _overlays.ContainsKey(_cursorDevice) && _settings.IsEnabled)
                _blankDueAt[_cursorDevice] = now.AddSeconds(_settings.BlankDelaySeconds);

            _cursorDevice = device;
        }

        if (!_settings.IsEnabled)
            return;

        foreach (var (overlayDevice, overlay) in _overlays)
        {
            if (overlayDevice == _cursorDevice)
                continue;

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
        _hotkeys.Dispose();
        foreach (var overlay in _overlays.Values)
            overlay.Close();
        _overlays.Clear();
    }
}
