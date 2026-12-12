using Microsoft.UI.Xaml;
using Microsoft.Windows.AppNotifications;

namespace Email;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var sample = Environment.GetCommandLineArgs().Any(a => a == "--sample");
        // The accent chosen in Settings, before any control takes Windows' own.
        Views.Interfaccia.Load().ApplyAccent(Resources);
        _window = new MainWindow(sample);
        // Windows notifications for new mail: clicking one opens its message.
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, e) =>
            {
                if (e.Arguments.TryGetValue("key", out var key))
                {
                    _window.DispatcherQueue.TryEnqueue(() => _window.OpenMessage(key));
                }
                else if (e.Arguments.ContainsKey("reminders"))
                {
                    _window.DispatcherQueue.TryEnqueue(async () => { _window.BringForward(); await _window.ShowReminders(); });
                }
            };
            AppNotificationManager.Default.Register();
        }
        catch (Exception)
        {
            // Notifications are a convenience: without them the window still says what came.
        }
        _window.Closed += (_, _) =>
        {
            try { AppNotificationManager.Default.Unregister(); } catch (Exception) { }
        };
        _window.Activate();
        _window.OpenFromLaunch(Launch.Request(Environment.CommandLine));
        Launch.JumpList();
    }

    /// <summary>Another start of Email (from the jump list, a shortcut): its request shown in this window.</summary>
    public static void Redirected(string? request)
    {
        if (Current is App { _window: { } w }) { w.DispatcherQueue.TryEnqueue(() => w.OpenFromLaunch(request, bringForward: true)); }
    }
}
