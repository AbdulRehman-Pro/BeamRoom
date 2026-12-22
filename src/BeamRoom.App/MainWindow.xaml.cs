using BeamRoom.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;

namespace BeamRoom;

public sealed partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly MiracastService _miracast;
    private readonly AirPlayService _airPlay;
    private readonly UpdateService _updates;
    private readonly MediaPlayer _mediaPlayer;

    private volatile bool _isPresenting;
    private string _presenter = string.Empty;
    private bool _isShutDown;

    private string _miracastStatus = "Miracast: starting";
    private string _airPlayStatus = "AirPlay: starting";
    private string _updateStatus = $"v{UpdateService.CurrentVersion.ToString(3)}";

    public MainWindow()
    {
        InitializeComponent();

        _settings = AppSettings.Load();
        Title = $"BeamRoom | {_settings.EffectiveRoomName}";

        var room = _settings.EffectiveRoomName;
        RoomNameText.Text = room;
        AppleStepText.Text = $"Open Control Center, tap Screen Mirroring, choose {room}.";
        WindowsStepText.Text = $"Press Win + K, choose {room}.";
        AndroidStepText.Text = $"Open Smart View or Cast in quick settings, choose {room}.";

        _mediaPlayer = new MediaPlayer
        {
            RealTimePlayback = true,
            AutoPlay = true,
        };
        _mediaPlayer.MediaFailed += (_, e) =>
        {
            Log.Error($"Playback failed: {e.Error} {e.ErrorMessage} (0x{e.ExtendedErrorCode?.HResult:X8})");
            OnUi(() => ShowConnecting($"Could not play video from {_presenter}. Details are in the log."));
        };
        _mediaPlayer.MediaOpened += (_, _) => Log.Info("Playback: media opened");
        _mediaPlayer.PlaybackSession.PlaybackStateChanged += (session, _) =>
            Log.Info($"Playback state: {session.PlaybackState}");
        _mediaPlayer.PlaybackSession.NaturalVideoSizeChanged += (session, _) =>
        {
            Log.Info($"Playback: video size {session.NaturalVideoWidth}x{session.NaturalVideoHeight}");
            if (session.NaturalVideoWidth > 0)
            {
                OnUi(() => ConnectingPanel.Visibility = Visibility.Collapsed);
            }
        };
        Player.SetMediaPlayer(_mediaPlayer);

        _miracast = new MiracastService(_settings);
        _miracast.StatusChanged += s => OnUi(() => { _miracastStatus = s; RefreshStatus(); });
        _miracast.PinRequested += pin => OnUi(() => ShowPin(pin));
        _miracast.StreamStarted += (source, name) => OnUi(() => ShowStream(source, name));
        _miracast.StreamEnded += () => OnUi(ShowIdle);

        _airPlay = new AirPlayService(_settings);
        _airPlay.StatusChanged += s => OnUi(() => { _airPlayStatus = s; RefreshStatus(); });

        _updates = new UpdateService(_settings.Updates, () => _isPresenting);
        _updates.StatusChanged += s => OnUi(() => { _updateStatus = s; RefreshStatus(); });
        _updates.InstallStarting += () => OnUi(() =>
        {
            Shutdown();
            Application.Current.Exit();
        });

        RegisterShortcuts();
        RefreshStatus();

        if (_settings.StartFullScreen)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }

        if (_settings.KeepDisplayAwake)
        {
            PowerManager.KeepAwake();
        }

        RootGrid.Loaded += async (_, _) =>
        {
            FocusSink.Focus(FocusState.Programmatic);
            await _miracast.StartAsync();
            await _airPlay.StartAsync();
            _updates.Start();
        };

        Closed += (_, _) => Shutdown();
    }

    private void ShowStream(MediaSource source, string presenter)
    {
        _isPresenting = true;
        _presenter = presenter;
        PinPanel.Visibility = Visibility.Collapsed;
        IdlePanel.Visibility = Visibility.Collapsed;
        ShowConnecting($"Connecting to {presenter}...");

        PresenterText.Text = presenter;
        PresenterBadge.Visibility = Visibility.Visible;

        _mediaPlayer.Source = source;
        _mediaPlayer.Play();

        // Hide the presenter badge after a few seconds so it does not cover slides.
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(5);
        timer.IsRepeating = false;
        timer.Tick += (_, _) => PresenterBadge.Visibility = Visibility.Collapsed;
        timer.Start();

        // If no video arrives, say so on screen instead of showing a black TV.
        var watchdog = DispatcherQueue.CreateTimer();
        watchdog.Interval = TimeSpan.FromSeconds(15);
        watchdog.IsRepeating = false;
        watchdog.Tick += (_, _) =>
        {
            var session = _mediaPlayer.PlaybackSession;
            if (_isPresenting && session.NaturalVideoWidth == 0)
            {
                Log.Warn($"No video from {presenter} after 15 s (state {session.PlaybackState})");
                ShowConnecting($"Connected to {presenter}, but no video is arriving yet.");
            }
        };
        watchdog.Start();
    }

    private void ShowConnecting(string message)
    {
        ConnectingText.Text = message;
        ConnectingPanel.Visibility = Visibility.Visible;
    }

    private void ShowIdle()
    {
        _isPresenting = false;
        _mediaPlayer.Pause();
        _mediaPlayer.Source = null;

        ConnectingPanel.Visibility = Visibility.Collapsed;
        PresenterBadge.Visibility = Visibility.Collapsed;
        IdlePanel.Visibility = Visibility.Visible;
        FocusSink.Focus(FocusState.Programmatic);
    }

    private void ShowPin(string pin)
    {
        PinText.Text = pin;
        PinPanel.Visibility = string.IsNullOrEmpty(pin) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshStatus() => StatusText.Text = $"{_miracastStatus}   |   {_airPlayStatus}   |   {_updateStatus}";

    private void RegisterShortcuts()
    {
        AddShortcut(VirtualKey.F11, VirtualKeyModifiers.None, ToggleFullScreen);
        AddShortcut(VirtualKey.Escape, VirtualKeyModifiers.None, () => AppWindow.SetPresenter(AppWindowPresenterKind.Default));
        AddShortcut(VirtualKey.D, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, StopSharing);
        AddShortcut(VirtualKey.U, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => _ = _updates.CheckNowAsync());
    }

    private void AddShortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action action)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, e) =>
        {
            action();
            e.Handled = true;
        };
        RootGrid.KeyboardAccelerators.Add(accelerator);
    }

    private void ToggleFullScreen()
    {
        var isFullScreen = AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        AppWindow.SetPresenter(isFullScreen ? AppWindowPresenterKind.Default : AppWindowPresenterKind.FullScreen);
    }

    /// <summary>Frees the TV: ends any Miracast presenter and drops any AirPlay session.</summary>
    private void StopSharing()
    {
        Log.Info("Stop sharing requested from the TV laptop");
        _miracast.DisconnectActive();
        _airPlay.Restart();
        ShowIdle();
    }

    private void OnUi(Action action) => DispatcherQueue.TryEnqueue(() => action());

    private void Shutdown()
    {
        if (_isShutDown)
        {
            return;
        }

        _isShutDown = true;
        Log.Info("BeamRoom shutting down");
        _updates.Dispose();
        _miracast.Dispose();
        _airPlay.Dispose();
        _mediaPlayer.Dispose();
        PowerManager.Release();
    }
}
