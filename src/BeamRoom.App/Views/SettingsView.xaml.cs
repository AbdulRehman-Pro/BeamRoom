using BeamRoom.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BeamRoom.Views;

/// <summary>Values the user saved in Settings.</summary>
public sealed record SettingsResult(
    string RoomName,
    bool RequirePin,
    bool StartWithWindows,
    bool StartFullScreen,
    bool KeepDisplayAwake,
    string UxPlayPath,
    string Channel);

/// <summary>Fullscreen settings overlay (Ctrl + ,). Edits a draft; nothing changes until Save.</summary>
public sealed partial class SettingsView : UserControl
{
    private string _channel = "latest";
    private bool _loading;

    public SettingsView()
    {
        InitializeComponent();
        Header.Title = "Settings";
    }

    public event Action<SettingsResult>? SaveRequested;

    public event Action? CloseRequested;

    public event Action? CheckForUpdatesRequested;

    /// <summary>The user confirmed a full uninstall.</summary>
    public event Action? UninstallRequested;

    public bool IsOpen => Visibility == Visibility.Visible;

    public void Open(AppSettings settings, bool startWithWindows)
    {
        _loading = true;
        RoomBox.Text = settings.RoomName;
        PinToggle.IsOn = settings.RequirePin;
        StartupToggle.IsOn = startWithWindows;
        FullscreenToggle.IsOn = settings.StartFullScreen;
        AwakeToggle.IsOn = settings.KeepDisplayAwake;
        UxPlayBox.Text = settings.AirPlay.UxPlayPath;
        SetChannel(settings.Updates.EffectiveChannel);
        VersionText.Text = $"Version {UpdateService.CurrentVersion.ToString(3)}";
        UpdateRoomPreview();
        SetFooter("Settings are stored on this laptop.", StatusLevel.Off);
        UninstallButton.Visibility = Uninstaller.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        _loading = false;

        Visibility = Visibility.Visible;
        RoomBox.Focus(FocusState.Programmatic);
    }

    public void Close() => Visibility = Visibility.Collapsed;

    public void SetMiracastStatus(ServiceStatus status) => SetStatus(MiracastDot, MiracastStateText, status);

    public void SetAirPlayStatus(ServiceStatus status) => SetStatus(AirPlayDot, AirPlayStateText, status);

    public void SetUpdateStatus(ServiceStatus status)
    {
        UpdateStateText.Text = status.Level == StatusLevel.Ok && status.Text.StartsWith('v')
            ? "Checks every few hours. Installs only when nobody is sharing."
            : status.Text;
        UpdateStateText.Foreground = StatusColors.TextBrush(status.Level == StatusLevel.Ok && status.Text.StartsWith('v')
            ? StatusLevel.Off
            : status.Level);
    }

    public void ShowSaved(bool success) =>
        SetFooter(success ? "Saved. Changes apply right away." : "Could not save the settings file. Details are in the log.",
            success ? StatusLevel.Ok : StatusLevel.Error);

    private static void SetStatus(Microsoft.UI.Xaml.Shapes.Ellipse dot, TextBlock text, ServiceStatus status)
    {
        dot.Fill = StatusColors.DotBrush(status.Level);
        text.Text = status.Text;
        text.Foreground = StatusColors.TextBrush(status.Level);
    }

    private void SetChannel(string channel)
    {
        _channel = channel == "stable" ? "stable" : "latest";
        var accent = (Style)Application.Current.Resources["AccentButtonStyle"];
        LatestButton.Style = _channel == "latest" ? accent : null;
        StableButton.Style = _channel == "stable" ? accent : null;
        ChannelHint.Text = _channel == "latest"
            ? "Installs every new build. Good while testing."
            : "Installs only tested versions such as v1.0.0. Best for daily use.";
    }

    private void UpdateRoomPreview()
    {
        var name = RoomBox.Text.Trim();
        RoomPreviewRun.Text = name.Length > 0 ? name : Environment.MachineName;
    }

    private void SetFooter(string text, StatusLevel level)
    {
        SaveStateText.Text = text;
        SaveStateText.Foreground = StatusColors.TextBrush(level);
    }

    private void MarkDirty()
    {
        if (!_loading)
        {
            SetFooter("You have unsaved changes.", StatusLevel.Warning);
        }
    }

    private void OnRoomChanged(object sender, TextChangedEventArgs e)
    {
        UpdateRoomPreview();
        MarkDirty();
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => MarkDirty();

    private void OnChanged(object sender, RoutedEventArgs e) => MarkDirty();

    private void OnPickLatest(object sender, RoutedEventArgs e)
    {
        SetChannel("latest");
        MarkDirty();
    }

    private void OnPickStable(object sender, RoutedEventArgs e)
    {
        SetChannel("stable");
        MarkDirty();
    }

    private void OnCheckNow(object sender, RoutedEventArgs e) => CheckForUpdatesRequested?.Invoke();

    private void OnCancel(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private async void OnUninstall(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Uninstall BeamRoom?",
            Content = "This removes BeamRoom, AirPlay support, the room settings, logs and the startup entry from this PC. " +
                      "Phones and laptops will no longer see this room until BeamRoom is installed again.",
            PrimaryButtonText = "Uninstall",
            CloseButtonText = "Keep BeamRoom",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            UninstallRequested?.Invoke();
        }
    }

    private void OnSave(object sender, RoutedEventArgs e) =>
        SaveRequested?.Invoke(new SettingsResult(
            RoomBox.Text.Trim(),
            PinToggle.IsOn,
            StartupToggle.IsOn,
            FullscreenToggle.IsOn,
            AwakeToggle.IsOn,
            UxPlayBox.Text.Trim(),
            _channel));
}
