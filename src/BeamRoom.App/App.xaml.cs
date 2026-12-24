using BeamRoom.Services;
using Microsoft.UI.Xaml;

namespace BeamRoom;

public partial class App : Application
{
    private MainWindow? _window;
    private Mutex? _singleInstance;

    public App()
    {
        InitializeComponent();

        UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled UI exception", e.Exception);
            e.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("Unhandled exception", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Only one BeamRoom may run: two copies fight over the Miracast receiver and AirPlay ports.
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\BeamRoom.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            Log.Info("BeamRoom is already running, closing this copy");
            Exit();
            return;
        }

        Log.Info($"BeamRoom {typeof(App).Assembly.GetName().Version} starting");
        _window = new MainWindow();
        _window.Activate();
    }
}
