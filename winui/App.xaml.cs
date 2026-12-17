using Microsoft.UI.Xaml;
using Microsoft.Windows.AppNotifications;

namespace Email;

public partial class App : Application
{
    private MainWindow? _window;
    private DriveService? _drive;
    private bool _sample;
    private bool _notifications;
    private Microsoft.UI.Dispatching.DispatcherQueue? _ui;

    public App()
    {
        InitializeComponent();
    }

    private static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Email");

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _sample = Environment.GetCommandLineArgs().Any(a => a == "--sample");
        // The app ends when it's told to: closing the window leaves Drive running when it is.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        // The accent chosen in Settings, before any control takes Windows' own.
        Views.Interfaccia.Load().ApplyAccent(Resources);
        var request = Launch.Request(Environment.CommandLine);
        var ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _ui = ui;
        if (!_sample)
        {
            _drive = new DriveService(DataFolder, ui, () => OpenWindow("drive"), QuitAll);
            _drive.Start();
        }
        // Started with Windows for Drive alone: no window until it's asked for.
        if (request == "solo-drive")
        {
            // No account for File Explorer any more: nothing to run.
            if (_drive is not { Running: true }) { QuitAll(); }
            return;
        }
        OpenWindow(request);
        Launch.JumpList();
    }

    /// <summary>The window, made when there's none, showing what was asked.</summary>
    private void OpenWindow(string? request)
    {
        if (_window is null)
        {
            _window = new MainWindow(_sample);
            RegisterNotifications();
            var made = _window;
            made.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_window, made)) { return; }
                _window = null;
                // Drive in File Explorer keeps running by itself; otherwise the app is done.
                if (_drive is not { Running: true }) { QuitAll(); }
            };
            made.Activate();
            made.OpenFromLaunch(request);
            return;
        }
        _window.OpenFromLaunch(request, bringForward: true);
        if (request is null) { _window.BringForward(); }
    }

    /// <summary>Windows notifications for new mail: clicking one opens its message.</summary>
    private void RegisterNotifications()
    {
        if (_notifications) { return; }
        _notifications = true;
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, e) =>
            {
                var w = _window;
                if (w is null) { return; }
                if (e.Arguments.TryGetValue("key", out var key))
                {
                    w.DispatcherQueue.TryEnqueue(() => w.OpenMessage(key));
                }
                else if (e.Arguments.ContainsKey("reminders"))
                {
                    w.DispatcherQueue.TryEnqueue(async () => { w.BringForward(); await w.ShowReminders(); });
                }
            };
            AppNotificationManager.Default.Register();
        }
        catch (Exception)
        {
            // Notifications are a convenience: without them the window still says what came.
        }
    }

    /// <summary>Everything ends: the window, Drive, the app.</summary>
    private void QuitAll()
    {
        _drive?.Dispose();
        _drive = null;
        if (_window is { } w)
        {
            _window = null;
            w.QuitForGood();
        }
        try { AppNotificationManager.Default.Unregister(); } catch (Exception) { }
        Exit();
    }

    /// <summary>Drive started (or stopped) after Settings › Drive › Esplora file changed.</summary>
    public static void DriveChoiceChanged()
    {
        if (Current is App { _drive: { } d }) { d.Start(); }
    }

    /// <summary>Another start of Email (from the jump list, a shortcut, Drive at sign-in): its
    /// request shown in the window, made if there's none.</summary>
    public static void Redirected(string? request)
    {
        if (Current is not App app || app._ui is null) { return; }
        app._ui.TryEnqueue(() =>
        {
            // Drive started with Windows again (already running): nothing to open.
            if (request == "solo-drive") { app._drive?.Start(); return; }
            app.OpenWindow(request);
        });
    }
}
