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
            Report("AirPlay needs UxPlay", StatusLevel.Warning);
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
                    Report("AirPlay needs UxPlay", StatusLevel.Warning);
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

        // -n sets the name shown in Screen Mirroring, -nh stops UxPlay adding "@hostname".
        info.ArgumentList.Add("-n");
        info.ArgumentList.Add(_settings.EffectiveRoomName);
        info.ArgumentList.Add("-nh");
        foreach (var arg in _settings.AirPlay.ExtraArgs)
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

    private void Report(string text, StatusLevel level) => StatusChanged?.Invoke(new ServiceStatus(text, level));

    public void Dispose()
    {
        _cts.Cancel();
        Restart();
        _cts.Dispose();
    }
}
