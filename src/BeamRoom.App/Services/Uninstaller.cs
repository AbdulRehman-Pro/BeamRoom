using System.Diagnostics;

namespace BeamRoom.Services;

/// <summary>Runs the installer's uninstaller to remove BeamRoom completely.</summary>
public static class Uninstaller
{
    /// <summary>The uninstaller the installer placed next to BeamRoom.exe, or null for a portable copy.</summary>
    public static string? Path =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "unins*.exe").OrderBy(f => f).FirstOrDefault();

    public static bool IsAvailable => Path is not null;

    /// <summary>
    /// Starts a full uninstall (app, AirPlay, room settings, logs and startup entry).
    /// The caller must exit right after, so the files can be removed.
    /// </summary>
    public static bool Start()
    {
        var uninstaller = Path;
        if (uninstaller is null)
        {
            Log.Warn("No uninstaller found next to BeamRoom.exe (portable copy)");
            return false;
        }

        Log.Info($"Starting full uninstall: {uninstaller}");
        Process.Start(new ProcessStartInfo(uninstaller)
        {
            UseShellExecute = true,
            Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /FULL",
        });
        return true;
    }
}
