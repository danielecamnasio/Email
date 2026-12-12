using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>More of what can be done to a message: forward it as an attachment, copy it, change
/// its subject, react to it, unsnooze it, move it between Focused and Other, open it in a window
/// of its own, save it as an .eml file and look at its source.</summary>
public sealed partial class MainWindow
{
    private static readonly string[] Reactions = ["👍", "❤️", "🎉", "😆", "😮", "😢"];

    /// <summary>The message menu's own part for these (after Posta indesiderata).</summary>
    private void AddMessageActions(MenuFlyout menu, MessageRow row)
    {
        MenuFlyoutItem Item(IList<MenuFlyoutItemBase> to, string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text };
            if (glyph.Length > 0) { i.Icon = new FontIcon { Glyph = glyph }; }
            i.Click += async (_, _) => await act();
            to.Add(i);
            return i;
        }
        var key = row.Key;
        var account = key.Split(':')[0];
        Item(menu.Items, "Inoltra come allegato", "", () => Run("mail.forwardAsAttachment"));
        var copy = new MenuFlyoutSubItem { Text = "Copia in", Icon = new FontIcon { Glyph = "" } };
        foreach (var f in Folders.Where(f => !f.IsHeader && f.Account == account))
        {
            var folder = f;
            Item(copy.Items, f.Name, f.Glyph, () => Run("mail.copy", new JsonObject { ["folder"] = folder.Path, ["account"] = folder.Account }));
        }
        if (copy.Items.Count > 0) { menu.Items.Add(copy); }
        var react = new MenuFlyoutSubItem { Text = "Reazione", Icon = new FontIcon { Glyph = "" } };
        foreach (var emoji in Reactions)
        {
            var e = emoji;
            Item(react.Items, e, "", () => Run("mail.react", new JsonObject { ["emoji"] = e, ["key"] = key }));
        }
        menu.Items.Add(react);
        Item(menu.Items, "Modifica oggetto…", "", () => EditSubject(row));
        var more = new MenuFlyoutSubItem { Text = "Altro", Icon = new FontIcon { Glyph = "" } };
        Item(more.Items, "Annulla posticipo", "", () => Run("mail.unsnooze"));
        Item(more.Items, "Sposta in Evidenziata", "", () => Run("mail.moveToFocused"));
        Item(more.Items, "Sposta in Altra", "", () => Run("mail.moveToOther"));
        more.Items.Add(new MenuFlyoutSeparator());
        Item(more.Items, "Apri in una nuova finestra", "", () => OpenMessageWindow(key));
        Item(more.Items, "Salva come file .eml…", "", () => SaveMessageFile(row));
        Item(more.Items, "Visualizza sorgente", "", () => ShowSource(key));
        menu.Items.Add(more);
    }

    private async Task EditSubject(MessageRow row)
    {
        var box = new TextBox { Header = "Oggetto", Text = row.Subject, Width = 420 };
        var dialog = new ContentDialog
        {
            Title = "Modifica oggetto",
            Content = box,
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
        await Run("mail.editSubject", new JsonObject { ["subject"] = box.Text, ["key"] = row.Key });
    }

    /// <summary>The message as an .eml file (the open one: opened first if it isn't).</summary>
    private async Task SaveMessageFile(MessageRow row)
    {
        var path = await PickSave(row.Subject.Length > 0 ? row.Subject : "Messaggio", "Messaggio di posta", ".eml");
        if (path is null) { return; }
        if (_readingKey != row.Key) { await Run("list.open", new JsonObject { ["key"] = row.Key }); }
        await Run("message.saveAs", new JsonObject { ["path"] = path });
        Say($"Salvato in {path}", false);
    }

    private async Task ShowSource(string key)
    {
        if (_host is null) { return; }
        JsonNode? answer = null;
        try
        {
            // The source may still be downloading: asked again a few times.
            for (var i = 0; i < 20; i++)
            {
                answer = await _host.Run("message.source", new JsonObject { ["key"] = key });
                if (answer?["pending"]?.GetValue<bool>() != true) { break; }
                await Task.Delay(500);
            }
            await _host.Run("message.closeSource", new JsonObject { ["key"] = key });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        var text = answer?["error"]?.GetValue<string>() is { Length: > 0 } error ? error : answer?["text"]?.GetValue<string>() ?? "";
        if (answer?["truncated"]?.GetValue<bool>() == true) { text += "\n\n… (troppo lungo: mostrato solo l'inizio)"; }
        var body = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            Width = 820,
            Height = 540,
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(body, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(body, ScrollBarVisibility.Auto);
        var dialog = new ContentDialog
        {
            Title = "Sorgente del messaggio",
            Content = body,
            CloseButtonText = "Chiudi",
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 900.0;
        await dialog.ShowAsync();
    }

    /// <summary>A message in a window of its own: its header and its text, to keep beside the list.</summary>
    private async Task OpenMessageWindow(string key)
    {
        if (_host is null) { return; }
        JsonNode? m;
        try
        {
            m = await _host.Read("read_message", new JsonObject { ["key"] = key });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        if (m is null) { return; }
        var subject = m["subject"]?.GetValue<string>() is { Length: > 0 } s ? s : "(nessun oggetto)";
        var w = new Window { Title = subject };
        w.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
        w.AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        w.AppWindow.Resize(new Windows.Graphics.SizeInt32(900, 800));
        var page = new StackPanel { Spacing = 8, Padding = new Thickness(32, 24, 32, 32) };
        page.Children.Add(new TextBlock { Text = subject, Style = TextStyle("SubtitleTextBlockStyle"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        page.Children.Add(new TextBlock { Text = m["from"]?.GetValue<string>() ?? "", Style = TextStyle("BodyStrongTextBlockStyle"), IsTextSelectionEnabled = true });
        var to = m["to"]?.GetValue<string>() ?? "";
        var cc = m["cc"]?.GetValue<string>() ?? "";
        page.Children.Add(new TextBlock { Text = "A: " + to + (cc.Length > 0 ? "\nCc: " + cc : ""), Style = TextStyle("CaptionTextBlockStyle"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        page.Children.Add(new TextBlock { Text = m["when"]?.GetValue<string>() ?? "", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.8 });
        page.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8), Background = Res("DividerStrokeColorDefaultBrush") });
        page.Children.Add(new TextBlock { Text = m["text"]?.GetValue<string>() ?? "", TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        var root = new Grid { RequestedTheme = DialogTheme };
        root.Children.Add(new ScrollViewer { Content = page });
        w.Content = root;
        w.Activate();
    }
}
