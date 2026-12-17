using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;

namespace Email;

/// <summary>The notification area: Email's icon there, the window closed into it instead of
/// quitting, started put away, and the unread count on the icon's tooltip (File › Options ›
/// General's choices, kept by the engine).</summary>
public sealed partial class MainWindow
{
    private Tray? _tray;
    private bool _exiting, _trayStarted;

    private void BuildTray()
    {
        try
        {
            _tray = new Tray(WinRT.Interop.WindowNative.GetWindowHandle(this),
                Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"),
                () => _ui.TryEnqueue(BringBack),
                () => _ui.TryEnqueue(async () => { BringBack(); await SwitchModule("mail"); await Run("mail.new"); }),
                () => _ui.TryEnqueue(Quit));
        }
        catch (Exception)
        {
            // No notification area (a server edition, a session without a shell): Email works without it.
            _tray = null;
        }
        // Closing the window: put away in the notification area when asked, else Email quits.
        AppWindow.Closing += (_, e) =>
        {
            if (_exiting || _tray is null || !SettingOn("closeToTray")) { return; }
            e.Cancel = true;
            AppWindow.Hide();
        };
        Closed += (_, _) => _tray?.Dispose();
    }

    /// <summary>The window back from the notification area, in front.</summary>
    private void BringBack()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } p) { p.Restore(); }
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    /// <summary>The window in front (a notification was clicked).</summary>
    public void BringForward() => BringBack();

    /// <summary>Closed for good (Drive's Esci): not put away in the notification area.</summary>
    public void QuitForGood() => Quit();

    /// <summary>Esci from the icon's menu: Email quits, whatever closing the window would do.</summary>
    private void Quit()
    {
        _exiting = true;
        Close();
    }

    /// <summary>The icon as the options say, after each state.</summary>
    private void ShowTray(JsonArray accounts)
    {
        if (_tray is null) { return; }
        var inTray = SettingOn("closeToTray");
        _tray.Shown = inTray;
        if (!inTray) { return; }
        var unread = accounts.Sum(a => (a?["folders"]?.AsArray() ?? new JsonArray())
            .Where(f => f?["role"]?.GetValue<string>() == "inbox").Sum(f => f?["unread"]?.GetValue<long>() ?? 0));
        _tray.Tip = SettingOn("trayUnread") && unread > 0 ? $"Email · {unread} da leggere" : "Email";
        // Started put away: once, at the first state, unless something was asked of the window.
        if (!_trayStarted)
        {
            _trayStarted = true;
            if (SettingOn("startInTray") && !_startedWithRequest) { AppWindow.Hide(); }
        }
    }

    /// <summary>Email was started to do something (a new message, a module): its window shows.</summary>
    private bool _startedWithRequest;
}
