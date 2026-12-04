using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace Blanker.Services;

public sealed class AppSettings
{
    public bool IsEnabled { get; set; } = true;
    public double BlankDelaySeconds { get; set; } = 3;
    public int FadeDurationMs { get; set; } = 280;
    /// <summary>Legacy global default (migrated into per-monitor map on load).</summary>
    public double BlankOpacity { get; set; } = 1.0;
    /// <summary>Per-monitor blank strength (0.05–1.0). Missing keys use <see cref="BlankOpacity"/>.</summary>
    public Dictionary<string, double> BlankOpacityByDevice { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Wake a blanked monitor when a window is focused/shown on it.</summary>
    public bool WakeOnWindowActivity { get; set; } = true;
    /// <summary>Launch Blanker when Windows starts (current user).</summary>
    public bool LaunchOnStartup { get; set; } = true;
    public string HotkeyModifiers { get; set; } = "Control,Alt";
    public string HotkeyKey { get; set; } = "B";
    public List<string> EnabledDevices { get; set; } = [];
    public bool HasSavedSelection { get; set; }

    public static AppSettings CreateDefaults() => new();

    public double GetBlankOpacity(string deviceName)
    {
        if (BlankOpacityByDevice.TryGetValue(deviceName, out var opacity))
            return Math.Clamp(opacity, 0.05, 1.0);
        return Math.Clamp(BlankOpacity, 0.05, 1.0);
    }

    public void SetBlankOpacity(string deviceName, double opacity)
    {
        BlankOpacityByDevice[deviceName] = Math.Clamp(opacity, 0.05, 1.0);
    }

    public ModifierKeys GetModifiers()
    {
        if (string.IsNullOrWhiteSpace(HotkeyModifiers))
            return ModifierKeys.None;

        return Enum.TryParse<ModifierKeys>(HotkeyModifiers.Replace(",", ", "), true, out var mods)
            ? mods
            : ModifierKeys.Control | ModifierKeys.Alt;
    }

    public Key GetKey()
    {
        return Enum.TryParse<Key>(HotkeyKey, true, out var key) ? key : Key.B;
    }

    public void SetHotkey(ModifierKeys modifiers, Key key)
    {
        HotkeyModifiers = modifiers.ToString();
        HotkeyKey = key.ToString();
    }

    public string HotkeyDisplay
    {
        get
        {
            var mods = GetModifiers();
            var parts = new List<string>();
            if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
            if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
            if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
            if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
            parts.Add(GetKey().ToString());
            return string.Join(" + ", parts);
        }
    }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static string Path =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Blanker",
            "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(Path))
                return AppSettings.CreateDefaults();

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), JsonOptions)
                           ?? AppSettings.CreateDefaults();

            // Rebuild dictionary with case-insensitive comparer after JSON deserialize.
            settings.BlankOpacityByDevice = new Dictionary<string, double>(
                settings.BlankOpacityByDevice ?? [],
                StringComparer.OrdinalIgnoreCase);

            return settings;
        }
        catch
        {
            return AppSettings.CreateDefaults();
        }
    }

    public static void Save(AppSettings settings)
    {
        var dir = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(Path, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
