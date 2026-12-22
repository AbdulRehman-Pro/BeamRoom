using System.Text.Json;
using System.Text.Json.Serialization;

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
    [JsonIgnore]
    public string EffectiveRoomName =>
        string.IsNullOrWhiteSpace(RoomName) ? Environment.MachineName : RoomName.Trim();

    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>
    /// Loads appsettings.json from the app folder. A broken or missing file falls back to
    /// defaults so the receiver always starts.
    /// </summary>
    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), ReadOptions);
                if (settings is not null)
                {
                    Log.Info($"Loaded settings from {FilePath}");
                    return settings;
                }
            }

            Log.Warn($"Settings file not found at {FilePath}, using defaults");
        }
        catch (Exception ex)
        {
            Log.Error($"Could not read {FilePath}, using defaults", ex);
        }

        return new AppSettings();
    }

    /// <summary>Writes the settings back to appsettings.json. Returns false if the file could not be written.</summary>
    public bool Save()
    {
        try
        {
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, WriteOptions));
            File.Move(temp, FilePath, overwrite: true);
            Log.Info($"Saved settings to {FilePath}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error($"Could not save {FilePath}", ex);
            return false;
        }
    }
}

public sealed class UpdateSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>"latest" follows every build of main, "stable" only versioned releases.</summary>
    public string Channel { get; set; } = "latest";

    public int CheckIntervalHours { get; set; } = 6;

    [JsonIgnore]
    public string EffectiveChannel =>
        string.Equals(Channel?.Trim(), "stable", StringComparison.OrdinalIgnoreCase) ? "stable" : "latest";
}

public sealed class AirPlaySettings
{
    public bool Enabled { get; set; } = true;

    public string UxPlayPath { get; set; } = @"C:\msys64\ucrt64\bin\uxplay.exe";

    public List<string> ExtraArgs { get; set; } = new();

    [JsonIgnore]
    public string ResolvedUxPlayPath =>
        Path.IsPathRooted(UxPlayPath) ? UxPlayPath : Path.Combine(AppContext.BaseDirectory, UxPlayPath);
}
