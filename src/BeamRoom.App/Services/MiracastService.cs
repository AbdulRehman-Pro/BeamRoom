using Windows.Media.Core;
using Windows.Media.Miracast;

namespace BeamRoom.Services;

/// <summary>
/// Wraps the Windows MiracastReceiver API (the engine behind "Project to this PC").
/// Windows laptops (Win + K) and Miracast phones (Samsung Smart View and similar) connect here.
/// Allows one presenter at a time and lets a new presenter take over when Windows supports it.
/// </summary>
public sealed class MiracastService : IDisposable
{
    private readonly AppSettings _settings;
    private readonly object _gate = new();

    private MiracastReceiver? _receiver;
    private MiracastReceiverSession? _session;
    private MiracastReceiverConnection? _activeConnection;

    public MiracastService(AppSettings settings) => _settings = settings;

    public event Action<ServiceStatus>? StatusChanged;

    /// <summary>A device started connecting. Argument: device name.</summary>
    public event Action<string>? ConnectionStarted;

    /// <summary>A device must type a PIN. Arguments: PIN, device name.</summary>
    public event Action<string, string>? PinRequested;

    /// <summary>Video from a device is ready to show. Arguments: media source, device name.</summary>
    public event Action<MediaSource, string>? StreamStarted;

    /// <summary>The presenter (or a device that was still connecting) went away.</summary>
    public event Action? StreamEnded;

    public async Task StartAsync()
    {
        try
        {
            _receiver = new MiracastReceiver();
            _receiver.StatusChanged += OnReceiverStatusChanged;

            await ApplySettingsAsync();

            var status = await _receiver.GetStatusAsync();
            Log.Info($"Miracast Wi-Fi support: {status.WiFiStatus}, listening: {status.ListeningStatus}, " +
                     $"takeover supported: {status.IsConnectionTakeoverSupported}");

            if (status.WiFiStatus == MiracastReceiverWiFiStatus.MiracastNotSupported)
            {
                Report("Miracast not supported by this Wi-Fi", StatusLevel.Error);
                return;
            }

            // Desktop apps have no CoreApplicationView, so pass null.
            _session = await _receiver.CreateSessionAsync(null);
            _session.MaxSimultaneousConnections = 1;
            _session.AllowConnectionTakeover = status.IsConnectionTakeoverSupported;
            _session.ConnectionCreated += OnConnectionCreated;
            _session.MediaSourceCreated += OnMediaSourceCreated;
            _session.Disconnected += OnDisconnected;

            var start = await _session.StartAsync();
            if (start.Status != MiracastReceiverSessionStartStatus.Success)
            {
                Log.Error($"Miracast session failed to start: {start.Status}", start.ExtendedError);
                Report($"Miracast failed to start ({start.Status})", StatusLevel.Error);
                return;
            }

            Log.Info($"Miracast receiver listening as \"{_settings.EffectiveRoomName}\"");
            Report("Miracast ready", StatusLevel.Ok);
        }
        catch (Exception ex)
        {
            Log.Error("Miracast receiver could not start", ex);
            Report("Miracast unavailable", StatusLevel.Error);
        }
    }

    /// <summary>Applies the room name and PIN setting. Disconnects anyone currently connected.</summary>
    public async Task ApplySettingsAsync()
    {
        if (_receiver is null)
        {
            return;
        }

        try
        {
            var settings = _receiver.GetDefaultSettings();
            settings.FriendlyName = _settings.EffectiveRoomName;
            settings.ModelName = "BeamRoom";
            settings.ModelNumber = typeof(MiracastService).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
            settings.AuthorizationMethod = _settings.RequirePin
                ? MiracastReceiverAuthorizationMethod.PinDisplayRequired
                : MiracastReceiverAuthorizationMethod.None;
            settings.RequireAuthorizationFromKnownTransmitters = _settings.RequirePin;

            var apply = await _receiver.DisconnectAllAndApplySettingsAsync(settings);
            if (apply.Status == MiracastReceiverApplySettingsStatus.Success)
            {
                Log.Info($"Miracast settings applied: name \"{settings.FriendlyName}\", PIN {(_settings.RequirePin ? "on" : "off")}");
            }
            else
            {
                Log.Warn($"Miracast settings not fully applied: {apply.Status} {apply.ExtendedError?.Message}");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not apply Miracast settings", ex);
        }
    }

    /// <summary>Ends the current Miracast presentation, if any.</summary>
    public void DisconnectActive()
    {
        MiracastReceiverConnection? connection;
        lock (_gate)
        {
            connection = _activeConnection;
            _activeConnection = null;
        }

        if (connection is not null)
        {
            try
            {
                Log.Info($"Disconnecting Miracast presenter {connection.Transmitter?.Name}");
                connection.Disconnect(MiracastReceiverDisconnectReason.DisconnectedByUser);
            }
            catch (Exception ex)
            {
                Log.Error("Failed to disconnect Miracast presenter", ex);
            }
        }

        StreamEnded?.Invoke();
        Report("Miracast ready", StatusLevel.Ok);
    }

    private void OnReceiverStatusChanged(MiracastReceiver sender, object args)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                var status = await sender.GetStatusAsync();
                Log.Info($"Miracast status changed: {status.ListeningStatus}");

                switch (status.ListeningStatus)
                {
                    case MiracastReceiverListeningStatus.DisabledByPolicy:
                        Report("Miracast blocked by policy", StatusLevel.Error);
                        break;
                    case MiracastReceiverListeningStatus.TemporarilyDisabled:
                    case MiracastReceiverListeningStatus.NotListening:
                        Report("Miracast paused", StatusLevel.Warning);
                        break;
                    case MiracastReceiverListeningStatus.Listening:
                        Report("Miracast ready", StatusLevel.Ok);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not read Miracast status", ex);
            }
        });
    }

    private void OnConnectionCreated(MiracastReceiverSession sender, MiracastReceiverConnectionCreatedEventArgs args)
    {
        var name = args.Connection.Transmitter?.Name ?? "a device";
        Log.Info($"Miracast connection from {name}");

        if (!string.IsNullOrEmpty(args.Pin))
        {
            PinRequested?.Invoke(args.Pin, name);
        }
        else
        {
            ConnectionStarted?.Invoke(name);
        }

        Report($"Connecting {name}", StatusLevel.Busy);
    }

    private void OnMediaSourceCreated(MiracastReceiverSession sender, MiracastReceiverMediaSourceCreatedEventArgs args)
    {
        var name = args.Connection.Transmitter?.Name ?? "a device";

        MiracastReceiverConnection? previous;
        lock (_gate)
        {
            previous = _activeConnection;
            _activeConnection = args.Connection;
        }

        // A new presenter replaces the old one, so the TV can never stay stuck on one laptop.
        if (previous is not null && !ReferenceEquals(previous, args.Connection))
        {
            try
            {
                previous.Disconnect(MiracastReceiverDisconnectReason.Finished);
            }
            catch (Exception ex)
            {
                Log.Warn($"Previous presenter did not disconnect cleanly: {ex.Message}");
            }
        }

        Log.Info($"Miracast stream started from {name}");
        StreamStarted?.Invoke(args.MediaSource, name);
        Report($"{name} is sharing", StatusLevel.Busy);
    }

    private void OnDisconnected(MiracastReceiverSession sender, MiracastReceiverDisconnectedEventArgs args)
    {
        var name = args.Connection?.Transmitter?.Name ?? "a device";
        Log.Info($"Miracast disconnected: {name}");

        bool endsSession;
        lock (_gate)
        {
            // End the session when the presenter leaves, or when a device that never started
            // streaming gives up. Ignore a stray device leaving while someone else presents.
            endsSession = _activeConnection is null
                || args.Connection is null
                || ReferenceEquals(_activeConnection, args.Connection);

            if (endsSession)
            {
                _activeConnection = null;
            }
        }

        if (endsSession)
        {
            StreamEnded?.Invoke();
            Report("Miracast ready", StatusLevel.Ok);
        }
    }

    private void Report(string text, StatusLevel level) => StatusChanged?.Invoke(new ServiceStatus(text, level));

    public void Dispose()
    {
        try
        {
            if (_session is not null)
            {
                _session.ConnectionCreated -= OnConnectionCreated;
                _session.MediaSourceCreated -= OnMediaSourceCreated;
                _session.Disconnected -= OnDisconnected;
                _session.Dispose();
            }

            if (_receiver is not null)
            {
                _receiver.StatusChanged -= OnReceiverStatusChanged;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Miracast shutdown: {ex.Message}");
        }
    }
}
