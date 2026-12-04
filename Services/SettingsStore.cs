using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace Blanker.Services;

public sealed class AppSettings
{
    public bool IsEnabled { get; set; } = true;
    public double BlankDelaySeconds { get; set; } = 3;
    public int FadeDurationMs { get; set; } = 280;
    public string HotkeyModifiers { get; set; } = "Control,Alt";
    public string HotkeyKey { get; set; } = "B";
    public List<string> EnabledDevices { get; set; } = [];
    public bool HasSavedSelection { get; set; }

    public static AppSettings CreateDefaults() => new();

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
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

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

            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), JsonOptions)
                   ?? AppSettings.CreateDefaults();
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
