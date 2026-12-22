using Microsoft.Win32;

namespace BeamRoom.Services;

/// <summary>
/// "Start with Windows" for the current user. Uses the same Run entry the installer creates,
/// so the installer option and the Settings toggle always agree.
/// </summary>
public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BeamRoom";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not read the startup setting: {ex.Message}");
            return false;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "BeamRoom.exe");
                key.SetValue(ValueName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            Log.Info($"Start with Windows {(enabled ? "on" : "off")}");
        }
        catch (Exception ex)
        {
            Log.Error("Could not change the startup setting", ex);
        }
    }
}
