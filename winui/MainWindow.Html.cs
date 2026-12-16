using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;

namespace Email;

/// <summary>HTML mail, formatted: the page the engine's host builds from the message
/// (<c>html.rs</c>, nothing of the sender's code in it) shown in a web view that runs no script
/// and reaches nothing on the network. Links open in the browser; pictures from the web come
/// only when asked for.</summary>
public sealed partial class MainWindow
{
    private bool _webReady;
    /// <summary>The message the page shows, and how many of its web pictures were in it.</summary>
    private string? _htmlKey;
    private int _htmlReady = -1;
    private bool _htmlAllowed;

    private async Task<bool> EnsureWeb()
    {
        if (_webReady) { return true; }
        try
        {
            // The web view's own files beside the app's, not in its folder (which may be read-only).
            var data = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Email", "WebView2");
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", data);
            await ReadHtml.EnsureCoreWebView2Async();
            var core = ReadHtml.CoreWebView2;
            var st = core.Settings;
            st.IsScriptEnabled = false;
            st.AreDevToolsEnabled = false;
            st.AreDefaultScriptDialogsEnabled = false;
            st.IsStatusBarEnabled = false;
            st.IsWebMessageEnabled = false;
            st.AreHostObjectsAllowed = false;
            st.IsZoomControlEnabled = true;
            st.IsGeneralAutofillEnabled = false;
            st.IsPasswordAutosaveEnabled = false;
            // Nothing is fetched from the network: every request but the page itself is refused.
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, e) =>
            {
                var uri = e.Request.Uri;
                if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) { return; }
                e.Response = core.Environment.CreateWebResourceResponse(null, 403, "Blocked", "");
            };
            // A click on a link: opened in the browser (or the mail app), never in the pane.
            core.NavigationStarting += (_, e) =>
            {
                if (e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) { return; }
                e.Cancel = true;
                OpenLink(e.Uri);
            };
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenLink(e.Uri);
            };
            core.NavigationCompleted += async (_, _) => await FitHtml();
            ReadHtml.SizeChanged += async (_, _) => await FitHtml();
            ReadingPane.SizeChanged += async (_, _) => await FitHtml();
            _webReady = true;
        }
        catch (Exception e)
        {
            // No WebView2 runtime: mail is shown as text, as before.
            Say("Impossibile mostrare i messaggi formattati: " + e.Message, true);
        }
        return _webReady;
    }

    private async void OpenLink(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https" or "mailto")) { return; }
        await Windows.System.Launcher.LaunchUriAsync(u);
    }

    /// <summary>The web view as tall as its page, but no taller than the reading pane: the mouse
    /// wheel over the web view scrolls the web view's page, never the pane around it, so a long
    /// message scrolls inside it (the header scrolls away with the pane).</summary>
    private async Task FitHtml()
    {
        if (!_webReady || ReadHtmlFrame.Visibility != Visibility.Visible) { return; }
        try
        {
            // Run by the app, not the page: the page's own scripts are off.
            var h = await ReadHtml.CoreWebView2.ExecuteScriptAsync("Math.max(document.body.scrollHeight, document.documentElement.scrollHeight)");
            if (double.TryParse(h, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var px) && px > 0)
            {
                var room = ReadingPane.ViewportHeight > 120 ? ReadingPane.ViewportHeight - 8 : 200_000;
                ReadHtml.Height = Math.Min(px + 8, room);
            }
        }
        catch (Exception)
        {
            // The page went meanwhile (another message opened): the next one is measured.
        }
    }

    /// <summary>The open message formatted, when it was written in HTML; false to show it as text.</summary>
    private async Task<bool> ShowHtml(string key, bool again = false)
    {
        if (_host is null) { return false; }
        JsonNode? h;
        try
        {
            h = await _host.Html();
        }
        catch (EngineException)
        {
            h = null;
        }
        if (h is null || h["key"]?.GetValue<string>() != key || !await EnsureWeb())
        {
            HideHtml();
            return false;
        }
        var remote = h["remote"]?.GetValue<int>() ?? 0;
        var allowed = h["allowed"]?.GetValue<bool>() ?? false;
        var ready = h["ready"]?.GetValue<int>() ?? 0;
        PicturesBar.IsOpen = remote > 0 && !allowed;
        if (again && key == _htmlKey && ready == _htmlReady && allowed == _htmlAllowed) { return true; }
        _htmlKey = key;
        _htmlReady = ready;
        _htmlAllowed = allowed;
        ReadBody.Visibility = Visibility.Collapsed;
        ReadHtmlFrame.Visibility = Visibility.Visible;
        ReadHtml.NavigateToString(h["html"]?.GetValue<string>() ?? "");
        return true;
    }

    private void HideHtml()
    {
        _htmlKey = null;
        _htmlReady = -1;
        PicturesBar.IsOpen = false;
        ReadHtmlFrame.Visibility = Visibility.Collapsed;
        ReadBody.Visibility = Visibility.Visible;
    }

    /// <summary>After a change: the open message's page again when its pictures came.</summary>
    private async Task RefreshHtml()
    {
        if (_htmlKey is { } key && key == _readingKey) { await ShowHtml(key, again: true); }
    }

    private async void ShowPictures_Click(object sender, RoutedEventArgs e)
    {
        await Run("message.showPictures", new JsonObject { ["always"] = false });
        await RefreshHtml();
    }

    private async void ShowPicturesAlways_Click(object sender, RoutedEventArgs e)
    {
        await Run("message.showPictures", new JsonObject { ["always"] = true });
        await RefreshHtml();
    }
}
