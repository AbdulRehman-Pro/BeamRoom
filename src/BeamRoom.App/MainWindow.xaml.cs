using System.Globalization;
using BeamRoom.Services;
using BeamRoom.Views;
using Microsoft.UI;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;

namespace BeamRoom;

public sealed partial class MainWindow : Window
{
    private enum Screen { Idle, Connecting, Pin, Presenting, NoVideo }

    private enum StepState { Pending, Active, Done }

    private static readonly TimeSpan NoVideoTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan BadgeDuration = TimeSpan.FromSeconds(5);
    private const VirtualKey CommaKey = (VirtualKey)188;

    private readonly AppSettings _settings;
    private readonly MiracastService _miracast;
    private readonly AirPlayService _airPlay;
    private readonly UpdateService _updates;
    private readonly MediaPlayer _mediaPlayer;
    private readonly DispatcherQueueTimer _clock;
    private readonly HashSet<DispatcherQueueTimer> _pendingTimers = new();

    private ServiceStatus _miracastStatus = new("Miracast starting", StatusLevel.Busy);
    private ServiceStatus _airPlayStatus = new("AirPlay starting", StatusLevel.Busy);
    private ServiceStatus _updateStatus = new($"v{UpdateService.CurrentVersion.ToString(3)}", StatusLevel.Ok);

    private volatile bool _isPresenting;
    private int _streamId;
    private string _presenter = string.Empty;
    private bool _isShutDown;
    private bool _hiddenForAirPlay;
    private bool _restoreFullScreen;

    public MainWindow()
    {
        InitializeComponent();

        _settings = AppSettings.Load();
        Title = "BeamRoom";
        ApplyRoomName();

        _mediaPlayer = new MediaPlayer { RealTimePlayback = true, AutoPlay = true };
        _mediaPlayer.MediaOpened += (_, _) => Log.Info("Playback: media opened");
        _mediaPlayer.MediaFailed += (_, e) =>
        {
            Log.Error($"Playback failed: {e.Error} {e.ErrorMessage} (0x{e.ExtendedErrorCode?.HResult:X8})");
            OnUi(() => ShowNoVideo($"Could not play the picture from {_presenter}"));
        };
        _mediaPlayer.PlaybackSession.PlaybackStateChanged += (session, _) =>
            Log.Info($"Playback state: {session.PlaybackState}");
        _mediaPlayer.PlaybackSession.NaturalVideoSizeChanged += (session, _) =>
        {
            Log.Info($"Playback: video size {session.NaturalVideoWidth}x{session.NaturalVideoHeight}");
            if (session.NaturalVideoWidth > 0)
            {
                OnUi(ShowPresenting);
            }
        };
        Player.SetMediaPlayer(_mediaPlayer);

        _miracast = new MiracastService(_settings);
        _miracast.StatusChanged += s => OnUi(() => { _miracastStatus = s; RefreshStatus(); });
        _miracast.ConnectionStarted += name => OnUi(() => ShowConnecting(name));
        _miracast.PinRequested += (pin, name) => OnUi(() => ShowPin(pin, name));
        _miracast.StreamStarted += (source, name) => OnUi(() => StartStream(source, name));
        _miracast.StreamEnded += () => OnUi(ShowIdle);

        _airPlay = new AirPlayService(_settings);
        _airPlay.StatusChanged += s => OnUi(() => { _airPlayStatus = s; RefreshStatus(); });
        _airPlay.SessionStarted += _ => OnUi(HideForAirPlay);
        _airPlay.SessionEnded += () => OnUi(ShowAfterAirPlay);

        _updates = new UpdateService(_settings.Updates, () => _isPresenting || _airPlay.IsSessionActive);
        _updates.StatusChanged += s => OnUi(() => { _updateStatus = s; RefreshStatus(); });
        _updates.InstallAnnounced += version => OnUi(() =>
        {
            UpdateToastText.Text = $"Installing BeamRoom v{version}. The screen restarts in a few seconds.";
            UpdateToast.Visibility = Visibility.Visible;
        });
        _updates.InstallStarting += () => OnUi(() =>
        {
            Shutdown();
            Application.Current.Exit();
        });

        SettingsOverlay.SaveRequested += OnSettingsSaved;
        SettingsOverlay.CloseRequested += CloseSettings;
        SettingsOverlay.CheckForUpdatesRequested += () => _ = _updates.CheckNowAsync();
        SettingsOverlay.UninstallRequested += () =>
        {
            Shutdown();
            if (Uninstaller.Start())
            {
                Application.Current.Exit();
            }
        };

        RegisterShortcuts();
        RefreshStatus();
        ShowScreen(Screen.Idle);

        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(15);
        _clock.Tick += (_, _) => UpdateClock();
        _clock.Start();
        UpdateClock();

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

    // ------------------------------------------------------------------
    // Screens
    // ------------------------------------------------------------------

    private void ShowScreen(Screen screen)
    {
        IdlePanel.Visibility = Vis(screen == Screen.Idle);
        ConnectingPanel.Visibility = Vis(screen == Screen.Connecting);
        PinPanel.Visibility = Vis(screen == Screen.Pin);
        NoVideoPanel.Visibility = Vis(screen == Screen.NoVideo);
        ConnectingRing.IsActive = screen == Screen.Connecting;

        if (screen != Screen.Presenting)
        {
            PresenterBadge.Visibility = Visibility.Collapsed;
        }

        RootGrid.Background = screen == Screen.Presenting
            ? new SolidColorBrush(Colors.Black)
            : (Brush)Application.Current.Resources["BeamBgBrush"];
    }

    private void ShowConnecting(string device)
    {
        _presenter = device;
        ConnectingTitle.Text = $"Connecting to {device}";
        SetSteps(StepState.Done, StepState.Active, StepState.Pending);
        ShowScreen(Screen.Connecting);
    }

    private void ShowPin(string pin, string device)
    {
        ShowAfterAirPlay(); // the presenter must be able to read the PIN
        _presenter = device;
        PinDeviceText.Text = $"{device} wants to share";

        var digits = pin.Select(c => c.ToString()).ToList();
        var half = digits.Count > 4 ? (digits.Count + 1) / 2 : digits.Count;
        PinGroup1.ItemsSource = digits.Take(half).ToList();
        PinGroup2.ItemsSource = digits.Skip(half).ToList();

        ShowScreen(Screen.Pin);
    }

    private void StartStream(MediaSource source, string device)
    {
        // One presenter at a time: a Miracast presenter replaces an AirPlay one.
        if (_airPlay.IsSessionActive)
        {
            Log.Info($"{device} takes over from AirPlay");
            _airPlay.Restart();
        }

        ShowAfterAirPlay();
        var id = ++_streamId;
        _isPresenting = true;
        _presenter = device;

        ConnectingTitle.Text = $"Connecting to {device}";
        SetSteps(StepState.Done, StepState.Done, StepState.Active);
        ShowScreen(Screen.Connecting);

        _mediaPlayer.Source = source;
        _mediaPlayer.Play();

        // If no video arrives, say so on screen instead of leaving the TV on a spinner.
        RunOnce(NoVideoTimeout, () =>
        {
            if (id == _streamId && _isPresenting && _mediaPlayer.PlaybackSession.NaturalVideoWidth == 0)
            {
                Log.Warn($"No video from {device} after {NoVideoTimeout.TotalSeconds} s (state {_mediaPlayer.PlaybackSession.PlaybackState})");
                ShowNoVideo($"Connected to {device}, but no picture yet");
            }
        });
    }

    private void ShowPresenting()
    {
        if (!_isPresenting)
        {
            return;
        }

        var id = _streamId;
        ShowScreen(Screen.Presenting);
        PresenterText.Text = $"{_presenter} is sharing";
        PresenterBadge.Visibility = Visibility.Visible;

        // Hide the badge after a few seconds so it does not cover slides.
        RunOnce(BadgeDuration, () =>
        {
            if (id == _streamId)
            {
                PresenterBadge.Visibility = Visibility.Collapsed;
            }
        });
    }

    /// <summary>
    /// UxPlay shows AirPlay video in its own fullscreen window. Hide BeamRoom meanwhile so the
    /// TV shows only the shared screen instead of two windows competing for the front.
    /// </summary>
    private void HideForAirPlay()
    {
        if (_hiddenForAirPlay || _isPresenting)
        {
            return;
        }

        _hiddenForAirPlay = true;
        _restoreFullScreen = AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        if (SettingsOverlay.IsOpen)
        {
            CloseSettings();
        }

        Log.Info("Hiding BeamRoom while AirPlay is shown");
        AppWindow.Hide();
    }

    private void ShowAfterAirPlay()
    {
        if (!_hiddenForAirPlay)
        {
            return;
        }

        _hiddenForAirPlay = false;
        Log.Info("AirPlay ended, showing BeamRoom again");
        AppWindow.Show(true);
        if (_restoreFullScreen)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }

        Activate();
        FocusSink.Focus(FocusState.Programmatic);
    }

    private void ShowNoVideo(string title)
    {
        if (!_isPresenting)
        {
            return;
        }

        NoVideoTitle.Text = title;
        ShowScreen(Screen.NoVideo);
    }

    private void ShowIdle()
    {
        _isPresenting = false;
        _streamId++;
        _mediaPlayer.Pause();
        _mediaPlayer.Source = null;

        ShowScreen(Screen.Idle);
        if (!SettingsOverlay.IsOpen)
        {
            FocusSink.Focus(FocusState.Programmatic);
        }
    }

    private void SetSteps(params StepState[] states)
    {
        var pills = new[] { Step1Pill, Step2Pill, Step3Pill };
        var checks = new[] { Step1Check, Step2Check, Step3Check };
        var dots = new[] { Step1Dot, Step2Dot, Step3Dot };
        var texts = new[] { Step1Text, Step2Text, Step3Text };

        for (var i = 0; i < pills.Length; i++)
        {
            var state = states[i];
            var (background, foreground, dot) = state switch
            {
                StepState.Done => (StatusColors.Brush(0x10, 0x24, 0x1B), StatusColors.Brush(0x7F, 0xE3, 0xB1), StatusColors.Brush(0x3D, 0xD6, 0x8C)),
                StepState.Active => (StatusColors.Brush(0x1B, 0x2A, 0x47), StatusColors.Brush(0xA9, 0xC6, 0xFF), StatusColors.Brush(0x4F, 0x8C, 0xFF)),
                _ => (StatusColors.Brush(0x16, 0x1B, 0x26), StatusColors.Brush(0x8A, 0x93, 0xA6), StatusColors.Brush(0x5A, 0x62, 0x73)),
            };

            pills[i].Background = background;
            texts[i].Foreground = foreground;
            checks[i].Foreground = foreground;
            checks[i].Visibility = Vis(state == StepState.Done);
            dots[i].Fill = dot;
            dots[i].Visibility = Vis(state != StepState.Done);
        }
    }

    // ------------------------------------------------------------------
    // Room name, clock and status chips
    // ------------------------------------------------------------------

    private void ApplyRoomName()
    {
        var room = _settings.EffectiveRoomName;
        RoomNameText.Text = room;
        AppleRoomRun.Text = room;
        WindowsRoomRun.Text = room;
        AndroidRoomRun.Text = room;
        ConnectingHeader.RightText = room;
        PinHeader.RightText = room;
        NoVideoHeader.RightText = room;
    }

    private void UpdateClock() =>
        IdleHeader.RightText = DateTime.Now.ToString("t", CultureInfo.CurrentCulture);

    private void RefreshStatus()
    {
        SetChip(MiracastChipDot, MiracastChipText, _miracastStatus);
        SetChip(AirPlayChipDot, AirPlayChipText, _airPlayStatus);
        SetChip(UpdateChipDot, UpdateChipText, _updateStatus);

        SettingsOverlay.SetMiracastStatus(_miracastStatus);
        SettingsOverlay.SetAirPlayStatus(_airPlayStatus);
        SettingsOverlay.SetUpdateStatus(_updateStatus);
    }

    private static void SetChip(Ellipse dot, TextBlock text, ServiceStatus status)
    {
        dot.Fill = StatusColors.DotBrush(status.Level);
        text.Text = status.Text;
    }

    // ------------------------------------------------------------------
    // Settings
    // ------------------------------------------------------------------

    private void OpenSettings()
    {
        SettingsOverlay.Open(_settings, StartupManager.IsEnabled());
        RefreshStatus();
    }

    private void CloseSettings()
    {
        SettingsOverlay.Close();
        FocusSink.Focus(FocusState.Programmatic);
    }

    private async void OnSettingsSaved(SettingsResult result)
    {
        try
        {
            var roomChanged = result.RoomName != _settings.RoomName;
            var pinChanged = result.RequirePin != _settings.RequirePin;
            var uxPlayChanged = result.UxPlayPath != _settings.AirPlay.UxPlayPath;

            _settings.RoomName = result.RoomName;
            _settings.RequirePin = result.RequirePin;
            _settings.StartFullScreen = result.StartFullScreen;
            _settings.KeepDisplayAwake = result.KeepDisplayAwake;
            _settings.AirPlay.UxPlayPath = result.UxPlayPath;
            _settings.Updates.Channel = result.Channel;

            var saved = _settings.Save();
            StartupManager.SetEnabled(result.StartWithWindows);

            if (result.KeepDisplayAwake)
            {
                PowerManager.KeepAwake();
            }
            else
            {
                PowerManager.Release();
            }

            ApplyRoomName();
            SettingsOverlay.ShowSaved(saved);

            if (roomChanged || pinChanged)
            {
                await _miracast.ApplySettingsAsync();
            }

            if (roomChanged || uxPlayChanged)
            {
                _airPlay.Reconfigure();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Applying settings failed", ex);
            SettingsOverlay.ShowSaved(false);
        }
    }

    // ------------------------------------------------------------------
    // Keyboard
    // ------------------------------------------------------------------

    private void RegisterShortcuts()
    {
        AddShortcut(VirtualKey.F11, VirtualKeyModifiers.None, ToggleFullScreen);
        AddShortcut(VirtualKey.Escape, VirtualKeyModifiers.None, () =>
        {
            if (SettingsOverlay.IsOpen)
            {
                CloseSettings();
            }
            else
            {
                AppWindow.SetPresenter(AppWindowPresenterKind.Default);
            }
        });
        AddShortcut(VirtualKey.D, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, StopSharing);
        AddShortcut(VirtualKey.U, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => _ = _updates.CheckNowAsync());
        AddShortcut(CommaKey, VirtualKeyModifiers.Control, () =>
        {
            if (SettingsOverlay.IsOpen)
            {
                CloseSettings();
            }
            else
            {
                OpenSettings();
            }
        });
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
        ShowAfterAirPlay();
        ShowIdle();
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void RunOnce(TimeSpan delay, Action action)
    {
        // Keep a reference until it fires so the timer is not collected early.
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = delay;
        timer.IsRepeating = false;
        timer.Tick += (t, _) =>
        {
            _pendingTimers.Remove(t);
            action();
        };
        _pendingTimers.Add(timer);
        timer.Start();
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
        _clock.Stop();
        _updates.Dispose();
        _miracast.Dispose();
        _airPlay.Dispose();
        _mediaPlayer.Dispose();
        PowerManager.Release();
    }
}
