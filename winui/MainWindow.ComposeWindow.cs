using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>The message being written in a window of its own: the writing pane itself moved into
/// it (so what's typed, its look and its pictures stay as they are), and back when that window
/// closes, the message still being written, or when the message is sent or thrown away.</summary>
public sealed partial class MainWindow
{
    private Window? _composeWindow;
    private bool _composeWindowActive;
    private Panel? _composeHome;
    private int _composeHomeAt;

    private void PopOut_Click(object sender, RoutedEventArgs e)
    {
        if (_composeWindow is not null) { PopInCompose(close: true); return; }
        PopOutCompose();
    }

    private void PopOutCompose()
    {
        if (_composeId is null || ComposePane.Parent is not Panel home) { return; }
        _composeHome = home;
        _composeHomeAt = home.Children.IndexOf(ComposePane);
        home.Children.Remove(ComposePane);
        var w = new Window { Title = ComposeSubject.Text is { Length: > 0 } t ? t : "Nuovo messaggio" };
        w.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
        w.AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        w.AppWindow.Resize(new Windows.Graphics.SizeInt32(960, 820));
        var root = new Grid { RequestedTheme = DialogTheme, Padding = new Thickness(8) };
        root.Children.Add(ComposePane);
        w.Content = root;
        w.Activated += (_, a) => _composeWindowActive = a.WindowActivationState != WindowActivationState.Deactivated;
        // Closed by its own button: the message goes back to the main window, still being written.
        w.Closed += (_, _) => PopInCompose(close: false);
        _composeWindow = w;
        PopOutText.Text = "Riporta nella finestra";
        ShowPanes();
        w.Activate();
        _ = Run("compose.popOut");
    }

    /// <summary>The writing pane back in the main window; `close`: its window closed too.</summary>
    private void PopInCompose(bool close)
    {
        if (_composeWindow is not { } w) { return; }
        _composeWindow = null;
        _composeWindowActive = false;
        if (w.Content is Grid root) { root.Children.Remove(ComposePane); }
        if (_composeHome is { } home) { home.Children.Insert(Math.Clamp(_composeHomeAt, 0, home.Children.Count), ComposePane); }
        PopOutText.Text = "Apri in una finestra";
        if (close) { w.Close(); }
        ShowPanes();
        if (_composeId is not null) { _ = Run("compose.popIn"); }
    }

    /// <summary>The compose window's title follows the subject.</summary>
    private void ComposeWindowTitle()
    {
        if (_composeWindow is { } w) { w.Title = ComposeSubject.Text is { Length: > 0 } t ? t : "Nuovo messaggio"; }
    }
}
