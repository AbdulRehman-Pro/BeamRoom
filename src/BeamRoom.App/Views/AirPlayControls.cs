using System.Runtime.InteropServices;
using BeamRoom.Services;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics;

namespace BeamRoom.Views;

/// <summary>
/// A small borderless window with "Stop sharing" that floats above the AirPlay picture.
/// BeamRoom cannot draw inside UxPlay's video window, so this separate always on top window
/// appears for a few seconds when AirPlay starts and whenever the mouse moves.
/// </summary>
public sealed class AirPlayControls : IDisposable
{
    private static readonly TimeSpan ShowOnStart = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShowAfterMove = TimeSpan.FromSeconds(3);
    private const int BarWidth = 600;
    private const int BarHeight = 84;
    private const int BottomMargin = 40;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly Window _window;
    private readonly WindowId _displayFrom;
    private readonly TextBlock _name = new() { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly DispatcherQueueTimer _poll;
    private readonly IntPtr _hwnd;

    private bool _active;
    private bool _shown;
    private DateTime _visibleUntil;
    private Point _lastCursor;

    public AirPlayControls(WindowId displayFrom)
    {
        _displayFrom = displayFrom;

        var stop = new Button
        {
            Style = (Style)Application.Current.Resources["BeamDangerButtonStyle"],
            VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    new FontIcon { Glyph = "\uE71A", FontSize = 18 },
                    new TextBlock { Text = "Stop sharing" },
                },
            },
        };
        stop.Click += (_, _) => StopRequested?.Invoke();

        var source = new TextBlock { Text = "AirPlay", FontSize = 14, Foreground = (Brush)Application.Current.Resources["BeamMutedBrush"] };
        var bar = new Grid
        {
            Background = (Brush)Application.Current.Resources["BeamBgBrush"],
            RequestedTheme = ElementTheme.Dark,
            Padding = new Thickness(22, 0, 14, 0),
            ColumnSpacing = 14,
        };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(ColorHelper.FromArgb(255, 0x3D, 0xD6, 0x8C)), VerticalAlignment = VerticalAlignment.Center };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { _name, source } };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(stop, 2);
        bar.Children.Add(dot);
        bar.Children.Add(text);
        bar.Children.Add(stop);

        _window = new Window { Content = bar, Title = "BeamRoom AirPlay controls" };
        var appWindow = _window.AppWindow;
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        appWindow.IsShownInSwitchers = false;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(_window);

        _poll = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _poll.Interval = TimeSpan.FromMilliseconds(250);
        _poll.Tick += (_, _) => Tick();
    }

    public event Action? StopRequested;

    /// <summary>An Apple device started mirroring.</summary>
    public void Begin(string deviceName)
    {
        _name.Text = $"{deviceName} is sharing";
        _active = true;
        GetCursorPos(out _lastCursor);
        ShowFor(ShowOnStart);
        _poll.Start();
    }

    /// <summary>Mirroring stopped.</summary>
    public void End()
    {
        _active = false;
        _poll.Stop();
        Hide();
    }

    private void Tick()
    {
        if (!_active)
        {
            return;
        }

        // UxPlay's window has the focus, so watch the cursor position instead of pointer events.
        if (GetCursorPos(out var cursor) && (cursor.X != _lastCursor.X || cursor.Y != _lastCursor.Y))
        {
            _lastCursor = cursor;
            ShowFor(ShowAfterMove);
        }
        else if (_shown && DateTime.UtcNow > _visibleUntil)
        {
            Hide();
        }
    }

    private void ShowFor(TimeSpan duration)
    {
        var until = DateTime.UtcNow + duration;
        if (until > _visibleUntil)
        {
            _visibleUntil = until;
        }

        if (!_shown)
        {
            PlaceAtBottomCenter();
            _window.AppWindow.Show(false); // do not take focus from the AirPlay picture
            _shown = true;
        }

        // Stay above UxPlay's video window, which is also kept on top.
        NativeWindows.MakeTopmost(_hwnd);
    }

    private void Hide()
    {
        if (_shown)
        {
            _window.AppWindow.Hide();
            _shown = false;
        }
    }

    private void PlaceAtBottomCenter()
    {
        var display = DisplayArea.GetFromWindowId(_displayFrom, DisplayAreaFallback.Primary).OuterBounds;
        var scale = Math.Max(1, GetDpiForWindow(_hwnd)) / 96.0;
        var width = (int)(BarWidth * scale);
        var height = (int)(BarHeight * scale);
        var x = display.X + (display.Width - width) / 2;
        var y = display.Y + display.Height - height - (int)(BottomMargin * scale);
        _window.AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    public void Dispose()
    {
        _poll.Stop();
        try
        {
            _window.Close();
        }
        catch (Exception ex)
        {
            Log.Warn($"AirPlay controls close: {ex.Message}");
        }
    }
}
