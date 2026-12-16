using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>People: the organisation's directory searched, and everything with one person
/// (the conversations, files, links and meetings shared with them).</summary>
public sealed partial class MainWindow
{
    private async Task SearchDirectory()
    {
        if (_host is null) { return; }
        var query = new TextBox { Header = "Nome o indirizzo", Width = 360 };
        if (!await AskDialog("Cerca nella rubrica dell'organizzazione", query, "Cerca") || query.Text.Trim().Length == 0) { return; }
        JsonNode? answer = null;
        try
        {
            for (var i = 0; i < 20; i++)
            {
                answer = await _host.Run("contact.searchDirectory", new JsonObject { ["query"] = query.Text.Trim() });
                if (answer?["pending"]?.GetValue<bool>() != true) { break; }
                await Task.Delay(500);
            }
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        var list = new StackPanel { Spacing = 4, MinWidth = 420 };
        var people = answer?["people"]?.AsArray() ?? new JsonArray();
        if (people.Count == 0) { list.Children.Add(Note("Nessuno trovato. La rubrica dell'organizzazione c'è solo con gli account Exchange e Microsoft 365.")); }
        ContentDialog? dialog = null;
        foreach (var p in people)
        {
            var name = p?["name"]?.GetValue<string>() ?? "";
            var email = p?["email"]?.GetValue<string>() ?? "";
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = name.Length > 0 ? $"{name} <{email}>" : email, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var write = new Button { Content = "Scrivi" };
            write.Click += async (_, _) =>
            {
                dialog?.Hide();
                await SwitchModule("mail");
                await Run("mail.new", new JsonObject { ["to"] = name.Length > 0 ? $"{name} <{email}>" : email });
            };
            Grid.SetColumn(write, 1);
            row.Children.Add(write);
            list.Children.Add(row);
        }
        dialog = new ContentDialog
        {
            Title = "Rubrica dell'organizzazione",
            Content = new ScrollViewer { Content = list, MaxHeight = 460 },
            CloseButtonText = "Chiudi",
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        await dialog.ShowAsync();
    }

    /// <summary>Everything with the person chosen: conversations, files, links and meetings.</summary>
    private async Task PersonActivity()
    {
        if (_host is null) { return; }
        var email = FirstOf(Person(PickedUid())?["emails"])?["value"]?.GetValue<string>();
        if (email is not { Length: > 0 }) { Say("Scegli una persona con un indirizzo email.", false); return; }
        JsonNode? a;
        try
        {
            a = await _host.Run("person.activity", new JsonObject { ["email"] = email, ["limit"] = 15 });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        var panel = new StackPanel { Spacing = 6, MinWidth = 520 };
        ContentDialog? dialog = null;
        void Section(string title, int count)
        {
            panel.Children.Add(new TextBlock { Text = $"{title} ({count})", Style = TextStyle("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 10, 0, 2) });
        }
        string Day(JsonNode? n) => n?.GetValue<long>() is long t && t > 0 ? DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString("d MMM yyyy", It) : "";
        Section("Conversazioni", a?["threadCount"]?.GetValue<int>() ?? 0);
        foreach (var t in a?["threads"]?.AsArray() ?? new JsonArray())
        {
            var key = FirstOf(t?["messages"])?["key"]?.GetValue<string>();
            var b = new HyperlinkButton { Content = t?["subject"]?.GetValue<string>() is { Length: > 0 } s ? s : "(nessun oggetto)", Padding = new Thickness(0) };
            b.Click += async (_, _) =>
            {
                if (key is null) { return; }
                dialog?.Hide();
                await SwitchModule("mail");
                await Run("list.open", new JsonObject { ["key"] = key });
            };
            panel.Children.Add(b);
        }
        Section("File scambiati", a?["fileCount"]?.GetValue<int>() ?? 0);
        foreach (var f in a?["files"]?.AsArray() ?? new JsonArray())
        {
            panel.Children.Add(new TextBlock { Text = $"{f?["name"]?.GetValue<string>()} · {Day(f?["date"])}", TextTrimming = TextTrimming.CharacterEllipsis });
        }
        Section("Riunioni", a?["meetingCount"]?.GetValue<int>() ?? 0);
        foreach (var m in a?["meetings"]?.AsArray() ?? new JsonArray())
        {
            panel.Children.Add(new TextBlock { Text = $"{m?["summary"]?.GetValue<string>()} · {Day(m?["start"])}", TextTrimming = TextTrimming.CharacterEllipsis });
        }
        Section("Link", a?["linkCount"]?.GetValue<int>() ?? 0);
        foreach (var l in a?["links"]?.AsArray() ?? new JsonArray())
        {
            panel.Children.Add(new TextBlock { Text = l?["url"]?.GetValue<string>() ?? "", TextTrimming = TextTrimming.CharacterEllipsis, IsTextSelectionEnabled = true });
        }
        dialog = new ContentDialog
        {
            Title = $"Tutto con {a?["name"]?.GetValue<string>() ?? email}",
            Content = new ScrollViewer { Content = panel, MaxHeight = 520 },
            CloseButtonText = "Chiudi",
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 760.0;
        await dialog.ShowAsync();
    }
}
