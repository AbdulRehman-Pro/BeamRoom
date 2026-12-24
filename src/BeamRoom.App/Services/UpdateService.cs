using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BeamRoom.Services;

/// <summary>
/// Keeps BeamRoom up to date from GitHub Releases.
/// Checks on startup and every few hours, downloads the installer for this PC's architecture,
/// verifies it against the release's SHA256SUMS.txt, waits until nobody is presenting,
/// then runs it silently. The installer restarts BeamRoom when it finishes.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private const string Repository = "AbdulRehman-Pro/BeamRoom";
    private const string ChecksumsFile = "SHA256SUMS.txt";

    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BusyRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan InstallNoticeDelay = TimeSpan.FromSeconds(4);

    private static readonly Regex InstallerName = new(
        @"^BeamRoom-Setup-(?<version>\d+\.\d+\.\d+(\.\d+)?)-(?<arch>x64|arm64)\.exe$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HttpClient Http = CreateHttpClient();

    private readonly UpdateSettings _settings;
    private readonly Func<bool> _isBusy;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();

    public UpdateService(UpdateSettings settings, Func<bool> isBusy)
    {
        _settings = settings;
        _isBusy = isBusy;
    }

    public event Action<ServiceStatus>? StatusChanged;

    /// <summary>Raised a few seconds before a silent install so the TV can show a notice. Argument: new version.</summary>
    public event Action<string>? InstallAnnounced;

    /// <summary>Raised right after the installer starts. The app must exit so files can be replaced.</summary>
    public event Action? InstallStarting;

    public static Version CurrentVersion => Normalize(typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0));

    private static string Architecture =>
        RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64";

    public void Start()
    {
        if (!_settings.Enabled)
        {
            Report("Updates off", StatusLevel.Off);
            return;
        }

        Report($"v{CurrentVersion.ToString(3)}", StatusLevel.Ok);
        _ = Task.Run(() => RunScheduleAsync(_cts.Token));
    }

    /// <summary>Manual check (Ctrl+Shift+U). Installs right away if the room is free.</summary>
    public Task CheckNowAsync() => CheckAndInstallAsync(manual: true, _cts.Token);

    private async Task RunScheduleAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(FirstCheckDelay, ct);

            while (!ct.IsCancellationRequested)
            {
                await CheckAndInstallAsync(manual: false, ct);
                await Task.Delay(TimeSpan.FromHours(Math.Max(1, _settings.CheckIntervalHours)), ct);
            }
        }
        catch (OperationCanceledException)
        {
            // App is closing.
        }
    }

    private async Task CheckAndInstallAsync(bool manual, CancellationToken ct)
    {
        if (!await _gate.WaitAsync(0, ct))
        {
            return; // A check is already running.
        }

        try
        {
            Report("Checking for updates", StatusLevel.Busy);
            var update = await FindUpdateAsync(ct);

            if (update is null)
            {
                Log.Info($"No update found on the {_settings.EffectiveChannel} channel (current {CurrentVersion.ToString(3)})");
                Report($"Up to date, v{CurrentVersion.ToString(3)}", StatusLevel.Ok);
                return;
            }

            Log.Info($"Update {update.Version} found: {update.InstallerName}");
            Report($"Downloading v{update.Version.ToString(3)}", StatusLevel.Busy);
            var installer = await DownloadAndVerifyAsync(update, ct);

            // Never interrupt a presentation.
            while (_isBusy())
            {
                Report($"v{update.Version.ToString(3)} installs when sharing ends", StatusLevel.Busy);
                await Task.Delay(BusyRetryDelay, ct);
            }

            await RunInstallerAsync(installer, update.Version.ToString(3), ct);
        }
        catch (OperationCanceledException)
        {
            // App is closing.
        }
        catch (Exception ex)
        {
            Log.Error("Update check failed", ex);
            Report(manual ? "Update check failed" : $"v{CurrentVersion.ToString(3)}", manual ? StatusLevel.Warning : StatusLevel.Ok);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<UpdateInfo?> FindUpdateAsync(CancellationToken ct)
    {
        var url = _settings.EffectiveChannel == "stable"
            ? $"https://api.github.com/repos/{Repository}/releases/latest"
            : $"https://api.github.com/repos/{Repository}/releases/tags/latest";

        using var response = await Http.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null; // No release yet, or the latest build is being replaced right now.
        }

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        UpdateInfo? best = null;
        string? checksumsUrl = null;

        foreach (var asset in json.RootElement.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? string.Empty;
            var downloadUrl = asset.GetProperty("browser_download_url").GetString() ?? string.Empty;

            if (name.Equals(ChecksumsFile, StringComparison.OrdinalIgnoreCase))
            {
                checksumsUrl = downloadUrl;
                continue;
            }

            var match = InstallerName.Match(name);
            if (!match.Success || !match.Groups["arch"].Value.Equals(Architecture, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var version = Normalize(Version.Parse(match.Groups["version"].Value));
            if (best is null || version > best.Version)
            {
                best = new UpdateInfo(version, name, downloadUrl, null);
            }
        }

        if (best is null || best.Version <= CurrentVersion)
        {
            return null;
        }

        return best with { ChecksumsUrl = checksumsUrl };
    }

    private static async Task<string> DownloadAndVerifyAsync(UpdateInfo update, CancellationToken ct)
    {
        if (update.ChecksumsUrl is null)
        {
            throw new InvalidOperationException($"Release has no {ChecksumsFile}, refusing to install an unverified file");
        }

        var folder = Path.Combine(Path.GetTempPath(), "BeamRoom", "update");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, update.InstallerName);
        var partial = target + ".part";

        using (var response = await Http.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            await using var file = File.Create(partial);
            await response.Content.CopyToAsync(file, ct);
        }

        var expected = await GetExpectedHashAsync(update.ChecksumsUrl, update.InstallerName, ct);
        string actual;
        await using (var file = File.OpenRead(partial))
        {
            actual = Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).ToLowerInvariant();
        }

        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(partial);
            throw new InvalidOperationException($"Checksum mismatch for {update.InstallerName}: expected {expected}, got {actual}");
        }

        File.Move(partial, target, overwrite: true);
        Log.Info($"Downloaded and verified {target}");
        return target;
    }

    private static async Task<string> GetExpectedHashAsync(string checksumsUrl, string fileName, CancellationToken ct)
    {
        // Format written by sha256sum: "<hash>  <file name>"
        var lines = (await Http.GetStringAsync(checksumsUrl, ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].Trim().TrimStart('*').Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return parts[0];
            }
        }

        throw new InvalidOperationException($"{fileName} is not listed in {ChecksumsFile}");
    }

    private async Task RunInstallerAsync(string installer, string version, CancellationToken ct)
    {
        Directory.CreateDirectory(Log.Directory);
        var installLog = Path.Combine(Log.Directory, $"update-install-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        Report($"Installing v{version}", StatusLevel.Busy);
        InstallAnnounced?.Invoke(version);
        await Task.Delay(InstallNoticeDelay, ct);

        Log.Info($"Starting silent install: {installer}");

        // A hidden cmd waits for the installer to finish, then starts the updated BeamRoom.
        // This does not depend on the installer relaunching the app, which proved unreliable.
        var app = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "BeamRoom.exe");
        var installerArgs = $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /LOG=\"{installLog}\"";
        Process.Start(new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            // /s keeps everything between the outer quotes exactly as written.
            Arguments = $"/d /s /c \"start \"\" /wait \"{installer}\" {installerArgs} & start \"\" \"{app}\"\"",
        });

        InstallStarting?.Invoke();
    }

    private static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BeamRoom-Updater", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private void Report(string text, StatusLevel level) => StatusChanged?.Invoke(new ServiceStatus(text, level));

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private sealed record UpdateInfo(Version Version, string InstallerName, string InstallerUrl, string? ChecksumsUrl);
}
