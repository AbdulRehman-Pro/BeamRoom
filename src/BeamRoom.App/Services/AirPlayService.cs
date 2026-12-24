using System.Collections.Concurrent;
using System.Diagnostics;

namespace BeamRoom.Services;

/// <summary>
/// Supervises the open source UxPlay AirPlay receiver so iPhones, iPads and Macs can mirror
/// with Screen Mirroring. UxPlay runs as a separate process and draws its own video window.
/// AirPlay counts as ready only once UxPlay has stayed up for a few seconds. If it keeps
/// crashing at startup, BeamRoom reports the reason and pauses instead of restarting forever.
/// </summary>
public sealed class AirPlayService : IDisposable
{
    private static readonly TimeSpan MinRestartDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxRestartDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HealthyRunTime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan QuickFailure = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FailurePause = TimeSpan.FromMinutes(5);
    private const int MaxQuickFailures = 3;
    private const int OutputLinesKept = 40;

    private readonly AppSettings _settings;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentQueue<string> _recentOutput = new();
    private readonly ProcessJob _job = new();
    private Process? _process;
    private int _supervising;
    private volatile bool _restartRequested;
    private CancellationTokenSource? _pauseCts;

    public AirPlayService(AppSettings settings) => _settings = settings;

    public event Action<ServiceStatus>? StatusChanged;

    /// <summary>An Apple device started mirroring (UxPlay opened its video window). Argument: device name.</summary>
    public event Action<string>? SessionStarted;

    /// <summary>The AirPlay video window closed.</summary>
    public event Action? SessionEnded;

    private static readonly TimeSpan WindowPollInterval = TimeSpan.FromMilliseconds(750);
    private static readonly System.Text.RegularExpressions.Regex ConnectionRequest =
        new(@"connection request from (?<name>.+?) \((?<model>[^)]*)\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private volatile string _clientName = "An Apple device";
    private volatile bool _sessionActive;

    /// <summary>True while an Apple device is mirroring.</summary>
    public bool IsSessionActive => _sessionActive;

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
            // Wake a supervisor that paused after repeated failures, otherwise restart UxPlay.
            var pause = _pauseCts;
            if (pause is not null)
            {
                pause.Cancel();
            }
            else
            {
                Restart();
            }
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
                _restartRequested = true;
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
        var quickFailures = 0;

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
                int? exitCode = null;
                _recentOutput.Clear();

                try
                {
                    using var process = StartUxPlay(path);
                    _process = process;
                    Report("AirPlay starting", StatusLevel.Busy);

                    // Only call AirPlay ready once UxPlay survives its startup checks.
                    var exited = process.WaitForExitAsync(ct);
                    using var watch = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    var watcher = WatchSessionWindowAsync(process.Id, watch.Token);
                    if (await Task.WhenAny(exited, Task.Delay(StartupGrace, ct)) != exited)
                    {
                        Report("AirPlay ready", StatusLevel.Ok);
                        quickFailures = 0;
                    }

                    await exited;
                    exitCode = process.ExitCode;
                    watch.Cancel();
                    await watcher;
                    EndSession();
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

                var ranFor = DateTime.UtcNow - startedAt;

                if (_restartRequested)
                {
                    // Stop sharing or a settings change: restart right away, not a failure.
                    _restartRequested = false;
                    delay = MinRestartDelay;
                    quickFailures = 0;
                    Report("AirPlay restarting", StatusLevel.Busy);
                    await Task.Delay(MinRestartDelay, ct);
                    continue;
                }

                var reason = DescribeFailure(exitCode);
                Log.Error($"UxPlay stopped after {ranFor.TotalSeconds:0} s ({reason}). Last output:{Environment.NewLine}" +
                          string.Join(Environment.NewLine, _recentOutput));

                quickFailures = ranFor < QuickFailure ? quickFailures + 1 : 0;
                if (quickFailures >= MaxQuickFailures)
                {
                    Report($"AirPlay failed: {reason}", StatusLevel.Error);
                    Log.Warn($"UxPlay failed {quickFailures} times in a row, pausing for {FailurePause.TotalMinutes:0} minutes");
                    quickFailures = 0;
                    delay = MinRestartDelay;
                    await PauseAsync(FailurePause, ct);
                    continue;
                }

                // Reset the back off after a healthy run, grow it when UxPlay keeps crashing.
                delay = ranFor > HealthyRunTime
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

    /// <summary>
    /// UxPlay draws AirPlay video in its own window and closes it when mirroring stops.
    /// Watching for that window tells BeamRoom when an AirPlay session starts and ends.
    /// </summary>
    private async Task WatchSessionWindowAsync(int processId, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var window = NativeWindows.FindVisibleWindow(processId);
                var hasWindow = window != IntPtr.Zero;
                if (hasWindow && !_sessionActive)
                {
                    _sessionActive = true;
                    // Keep the AirPlay picture above BeamRoom's fullscreen window for the whole session.
                    NativeWindows.BringToFrontTopmost(window);
                    var name = _clientName;
                    Log.Info($"AirPlay session started: {name}");
                    Report($"{name} is sharing", StatusLevel.Busy);
                    SessionStarted?.Invoke(name);
                }
                else if (!hasWindow && _sessionActive)
                {
                    EndSession();
                    Report("AirPlay ready", StatusLevel.Ok);
                }

                await Task.Delay(WindowPollInterval, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // UxPlay exited or BeamRoom is closing.
        }
        catch (Exception ex)
        {
            Log.Warn($"AirPlay window watch stopped: {ex.Message}");
        }
    }

    private void EndSession()
    {
        if (!_sessionActive)
        {
            return;
        }

        _sessionActive = false;
        _clientName = "An Apple device";
        Log.Info("AirPlay session ended");
        SessionEnded?.Invoke();
    }

    /// <summary>Waits before trying again. Saving settings (Reconfigure) ends the wait early.</summary>
    private async Task PauseAsync(TimeSpan duration, CancellationToken ct)
    {
        using var pause = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _pauseCts = pause;
        try
        {
            await Task.Delay(duration, pause.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Log.Info("AirPlay retry requested");
        }
        finally
        {
            _pauseCts = null;
        }
    }

    /// <summary>Turns UxPlay's last output into a short reason for the status chip.</summary>
    private string DescribeFailure(int? exitCode)
    {
        var output = string.Join("\n", _recentOutput);
        bool Has(string text) => output.Contains(text, StringComparison.OrdinalIgnoreCase);

        var missing = System.Text.RegularExpressions.Regex.Match(
            output, @"no element ""(?<name>[\w-]+)""|plugin '(?<name>[\w-]+)' not found");
        if (missing.Success)
        {
            return $"missing component \"{missing.Groups["name"].Value}\"";
        }

        if (Has("no element") || (Has("plugin") && Has("not found")))
        {
            return "missing video or audio component";
        }

        if (Has("5353") || Has("mDNSResponder"))
        {
            return "discovery port 5353 is busy";
        }

        if (Has("address already in use") || Has("10048") || Has("bind"))
        {
            return "AirPlay port is busy, close other AirPlay apps";
        }

        if (Has("unknown option"))
        {
            return "invalid UxPlay options";
        }

        if (Has("video renderer") || Has("videosink"))
        {
            return "video output failed";
        }

        return exitCode is { } code ? $"exit code {code}" : "could not start";
    }

    private void Remember(string line)
    {
        _recentOutput.Enqueue(line);
        while (_recentOutput.Count > OutputLinesKept && _recentOutput.TryDequeue(out _))
        {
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
            // Run outside the install folder so a stuck process can never block updates or uninstall.
            WorkingDirectory = WorkingFolder,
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
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                Remember(e.Data);
                Log.Info($"[uxplay] {e.Data}");

                var request = ConnectionRequest.Match(e.Data);
                if (request.Success)
                {
                    _clientName = request.Groups["name"].Value.Trim();
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                Remember(e.Data);
                Log.Warn($"[uxplay] {e.Data}");
            }
        };

        process.Start();
        _job.Add(process);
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

    private static string WorkingFolder
    {
        get
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamRoom", "airplay");
            Directory.CreateDirectory(folder);
            return folder;
        }
    }

    private void Report(string text, StatusLevel level) => StatusChanged?.Invoke(new ServiceStatus(text, level));

    public void Dispose()
    {
        _cts.Cancel();
        Restart();
        _cts.Dispose();
        _job.Dispose();
    }
}
