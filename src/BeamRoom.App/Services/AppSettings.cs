using System.Text.Json;

namespace BeamRoom.Services;

public sealed class AppSettings
{
    public string RoomName { get; set; } = string.Empty;

    public bool RequirePin { get; set; }

    public bool StartFullScreen { get; set; } = true;

    public bool KeepDisplayAwake { get; set; } = true;

    public AirPlaySettings AirPlay { get; set; } = new();

    public UpdateSettings Updates { get; set; } = new();

    /// <summary>Room name shown to senders. Falls back to the PC name.</summary>
    public string EffectiveRoomName =>
        string.IsNullOrWhiteSpace(RoomName) ? Environment.MachineName : RoomName.Trim();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Loads appsettings.json from the app folder. A broken or missing file falls back to
    /// defaults so the receiver always starts.
    /// </summary>
    public static AppSettings Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");

        try
        {
            if (File.Exists(path))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions);
                if (settings is not null)
                {
                    Log.Info($"Loaded settings from {path}");
                    return settings;
                }
            }

            Log.Warn($"Settings file not found at {path}, using defaults");
        }
        catch (Exception ex)
        {
            Log.Error($"Could not read {path}, using defaults", ex);
        }

        return new AppSettings();
    }
}

public sealed class UpdateSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>"latest" follows every build of main, "stable" only versioned releases.</summary>
    public string Channel { get; set; } = "latest";

    public int CheckIntervalHours { get; set; } = 6;

    public string EffectiveChannel =>
        string.Equals(Channel?.Trim(), "stable", StringComparison.OrdinalIgnoreCase) ? "stable" : "latest";
}

public sealed class AirPlaySettings
{
    public bool Enabled { get; set; } = true;

    public string UxPlayPath { get; set; } = @"C:\msys64\ucrt64\bin\uxplay.exe";

    public List<string> ExtraArgs { get; set; } = new();

    public string ResolvedUxPlayPath =>
        Path.IsPathRooted(UxPlayPath) ? UxPlayPath : Path.Combine(AppContext.BaseDirectory, UxPlayPath);
}
