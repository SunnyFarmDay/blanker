using System.IO;
using Microsoft.Win32;

namespace Blanker.Services;

/// <summary>
/// Current-user startup via HKCU Run (works for standalone / published exe).
/// </summary>
public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Blanker";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static bool TrySetEnabled(bool enabled, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);

            if (key is null)
            {
                error = "Could not open the Windows startup registry key.";
                return false;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            var exe = ResolveExecutablePath();
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                error = "Could not find Blanker.exe to register for startup.";
                return false;
            }

            // Quote path for spaces; no special args needed.
            key.SetValue(ValueName, $"\"{exe}\"");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string ResolveExecutablePath()
    {
        // Prefer process path (correct for single-file publish).
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) && File.Exists(processPath))
            return processPath;

        return Path.Combine(AppContext.BaseDirectory, "Blanker.exe");
    }
}
