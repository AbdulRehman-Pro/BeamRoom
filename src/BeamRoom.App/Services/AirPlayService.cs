using System.Diagnostics;

namespace BeamRoom.Services;

/// <summary>
/// Supervises the open source UxPlay AirPlay receiver so iPhones, iPads and Macs can mirror
/// with Screen Mirroring. UxPlay runs as a separate process and draws its own video window.
/// If it exits or hangs, BeamRoom restarts it with a growing delay.
/// </summary>
public sealed class AirPlayService : IDisposable
{
    private static readonly TimeSpan MinRestartDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxRestartDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HealthyRunTime = TimeSpan.FromMinutes(1);

    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _cts = new();
    private Process? _process;
    private int _supervising;

    public AirPlayService(AppSettings settings) => _settings = settings;

    public event Action<ServiceStatus>? StatusChanged;

    public Task StartAsync()
    {
        if (!_settings.AirPlay.Enabled)
        {
            Report("AirPlay off", StatusLevel.Off);
            return Task.CompletedTask;
        }

        if (!File.Exists(_settings.AirPlay.ResolvedUxPlayPath))
        {
            Log.Warn($"UxPlay not found at {_settings.AirPlay.ResolvedUxPlayPath}. AirPlay is disabled until it is installed.");
            Report("AirPlay not installed", StatusLevel.Warning);
            return Task.CompletedTask;
        }

        if (Interlocked.Exchange(ref _supervising, 1) == 0)
        {
            _ = Task.Run(() => SuperviseAsync(_cts.Token));
        }

        return Task.CompletedTask;
    }

    /// <summary>Applies a new room name or UxPlay path: restarts UxPlay, or starts it if it was not running.</summary>
    public void Reconfigure()
    {
        if (Volatile.Read(ref _supervising) == 1)
        {
            Restart();
        }
        else
        {
            _ = StartAsync();
        }
    }

    /// <summary>Drops the current AirPlay presenter by restarting UxPlay.</summary>
    public void Restart()
    {
        try
        {
            var process = _process;
            if (process is { HasExited: false })
            {
                Log.Info("Restarting UxPlay");
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not stop UxPlay: {ex.Message}");
        }
    }

    private async Task SuperviseAsync(CancellationToken ct)
    {
        var delay = MinRestartDelay;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var path = _settings.AirPlay.ResolvedUxPlayPath;
                if (!File.Exists(path))
                {
                    Log.Warn($"UxPlay not found at {path}, AirPlay stopped");
                    Report("AirPlay not installed", StatusLevel.Warning);
                    return;
                }

                var startedAt = DateTime.UtcNow;
                try
                {
                    using var process = StartUxPlay(path);
                    _process = process;
                    Report("AirPlay ready", StatusLevel.Ok);

                    await process.WaitForExitAsync(ct);
                    Log.Warn($"UxPlay exited with code {process.ExitCode}");
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    Log.Error("UxPlay failed to start", ex);
                }
                finally
                {
                    _process = null;
                }

                // Reset the back off after a healthy run, grow it when UxPlay keeps crashing.
                delay = DateTime.UtcNow - startedAt > HealthyRunTime
                    ? MinRestartDelay
                    : TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxRestartDelay.TotalSeconds));

                Report("AirPlay restarting", StatusLevel.Busy);
                await Task.Delay(delay, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // App is closing.
        }
        finally
        {
            Volatile.Write(ref _supervising, 0);
        }
    }

    private Process StartUxPlay(string path)
    {
        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory,
        };

        ConfigureBundledGStreamer(info, path);

        // -n sets the name shown in Screen Mirroring, -nh stops UxPlay adding "@hostname".
        info.ArgumentList.Add("-n");
        info.ArgumentList.Add(_settings.EffectiveRoomName);
        info.ArgumentList.Add("-nh");

        // Default: Direct3D 11 video in fullscreen on the TV. ExtraArgs replaces this when set.
        var extraArgs = _settings.AirPlay.ExtraArgs.Count > 0
            ? _settings.AirPlay.ExtraArgs
            : new List<string> { "-vs", "d3d11videosink", "-fs" };
        foreach (var arg in extraArgs)
        {
            info.ArgumentList.Add(arg);
        }

        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) Log.Info($"[uxplay] {e.Data}"); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Log.Warn($"[uxplay] {e.Data}"); };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        Log.Info($"UxPlay started (pid {process.Id}) as \"{_settings.EffectiveRoomName}\"");
        return process;
    }

    /// <summary>
    /// A bundled UxPlay keeps its DLLs in bin and GStreamer plugins in lib\gstreamer-1.0.
    /// Point GStreamer at those folders so it never picks up another GStreamer on the PC.
    /// </summary>
    private static void ConfigureBundledGStreamer(ProcessStartInfo info, string uxPlayPath)
    {
        var binDir = Path.GetDirectoryName(uxPlayPath);
        var root = binDir is null ? null : Path.GetDirectoryName(binDir);
        if (binDir is null || root is null)
        {
            return;
        }

        var plugins = Path.Combine(root, "lib", "gstreamer-1.0");
        if (!Directory.Exists(plugins))
        {
            return; // A custom UxPlay install (for example MSYS2) manages GStreamer itself.
        }

        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamRoom", "gstreamer");
        Directory.CreateDirectory(cache);

        info.Environment["PATH"] = binDir + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        info.Environment["GST_PLUGIN_SYSTEM_PATH_1_0"] = plugins;
        info.Environment["GST_PLUGIN_PATH_1_0"] = plugins;
        info.Environment["GST_PLUGIN_SCANNER_1_0"] = Path.Combine(root, "libexec", "gstreamer-1.0", "gst-plugin-scanner.exe");
        info.Environment["GST_REGISTRY_1_0"] = Path.Combine(cache, "registry.bin");
        Log.Info($"Using bundled GStreamer plugins from {plugins}");
    }

    private void Report(string text, StatusLevel level) => StatusChanged?.Invoke(new ServiceStatus(text, level));

    public void Dispose()
    {
        _cts.Cancel();
        Restart();
        _cts.Dispose();
    }
}
