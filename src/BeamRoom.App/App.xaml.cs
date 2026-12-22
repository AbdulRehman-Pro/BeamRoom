using BeamRoom.Services;
using Microsoft.UI.Xaml;

namespace BeamRoom;

public partial class App : Application
{
    private MainWindow? _window;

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
        Log.Info($"BeamRoom {typeof(App).Assembly.GetName().Version} starting");
        _window = new MainWindow();
        _window.Activate();
    }
}
