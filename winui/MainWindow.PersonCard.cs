using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// The person shown in full: a header (picture, name, what they do, their address book), the
/// actions, then two cards, how to reach them and what was last shared with them, side by side
/// when the pane is wide and one under the other when it isn't.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The person whose recent activity is being fetched: a later pick drops an earlier answer.</summary>
    private string? _personShown;

    private void ShowPersonCard(JsonNode p)
    {
        if (_personCard is null) { return; }
        var uid = p["uid"]?.GetValue<string>();
        _personShown = uid;
        var name = p["name"]?.GetValue<string>() ?? "";
        var email = FirstOf(p["emails"])?["value"]?.GetValue<string>();

        // Header.
        var head = new Grid { ColumnSpacing = 16 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var face = new PersonPicture { DisplayName = name, Width = 72, Height = 72 };
        head.Children.Add(face);
        _ = ShowContactPhoto(face, uid);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        who.Children.Add(new TextBlock { Text = name, Style = TextStyle("SubtitleTextBlockStyle"), TextTrimming = TextTrimming.CharacterEllipsis });
        var sub = string.Join(" · ", new[] { p["title"]?.GetValue<string>(), p["org"]?.GetValue<string>() }.Where(x => !string.IsNullOrEmpty(x)));
        if (sub.Length == 0 && email is { Length: > 0 }) { sub = email; }
        if (sub.Length > 0)
        {
            who.Children.Add(new TextBlock { Text = sub, Foreground = Res("TextFillColorSecondaryBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
        }
        var book = BookName(AccountOf(p));
        if (book.Length > 0)
        {
            var chip = new Border
            {
                Background = Res("SubtleFillColorSecondaryBrush"),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 3, 10, 4),
                Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            var chipFace = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            chipFace.Children.Add(new FontIcon { Glyph = "\uE779", FontSize = 12, Foreground = Res("TextFillColorSecondaryBrush") });
            chipFace.Children.Add(new TextBlock { Text = book, Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush") });
            chip.Child = chipFace;
            who.Children.Add(chip);
        }
        Grid.SetColumn(who, 1);
        head.Children.Add(who);
        _personCard.Children.Add(head);

        // Actions: one main, the rarer ones under "…".
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (email is { Length: > 0 })
        {
            actions.Children.Add(ToolButton("\uE715", "Scrivi", async () =>
            {
                await SwitchModule("mail");
                await Run("mail.new", new JsonObject { ["to"] = $"{name} <{email}>" });
            }, accent: true));
            actions.Children.Add(ToolButton("\uE787", "Invita a riunione", async () =>
            {
                await SwitchModule("calendar");
                var at = DateTime.Today.AddHours(Math.Min(DateTime.Now.Hour + 1, 23));
                await EditEvent(null, at, email);
            }));
        }
        actions.Children.Add(ToolButton("\uE70F", "Modifica", () => EditContact(p)));
        var more = new Button { Content = new FontIcon { Glyph = "\uE712", FontSize = 16 }, Padding = new Thickness(10, 8, 10, 8) };
        ToolTipService.SetToolTip(more, "Altro");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(more, "Altro");
        var menu = new MenuFlyout();
        void Item(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
        }
        if (email is { Length: > 0 }) { Item("Tutto con questa persona", "\uE77B", PersonActivity); }
        Item("Salva in PDF", "\uE749", PrintPeople);
        menu.Items.Add(new MenuFlyoutSeparator());
        Item("Elimina", "\uE74D", DeletePerson);
        more.Flyout = menu;
        actions.Children.Add(more);
        _personCard.Children.Add(actions);

        // The two cards.
        var reach = PersonCardFrame("Contatti");
        string Kind(string? k) => k switch { "work" => "lavoro", "home" => "casa", "cell" => "cellulare", "fax" => "fax", _ => "" };
        var first = true;
        void Row(string glyph, string label, string value, bool copy)
        {
            if (value.Length == 0) { return; }
            reach.Children.Add(PersonRow(glyph, label, value, copy, first));
            first = false;
        }
        foreach (var e in (p["emails"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>())
        {
            var k = Kind(e["kind"]?.GetValue<string>());
            Row("\uE715", k.Length > 0 ? $"Posta elettronica ({k})" : "Posta elettronica", e["value"]?.GetValue<string>() ?? "", true);
        }
        foreach (var e in (p["phones"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>())
        {
            var k = Kind(e["kind"]?.GetValue<string>());
            Row("\uE717", k.Length > 0 ? $"Telefono ({k})" : "Telefono", e["value"]?.GetValue<string>() ?? "", true);
        }
        Row("\uE821", "Azienda", p["org"]?.GetValue<string>() ?? "", false);
        Row("\uE77B", "Ruolo", p["title"]?.GetValue<string>() ?? "", false);
        Row("\uE779", "Rubrica", book, false);

        var recent = PersonCardFrame("Attività recente");
        recent.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 8) });

        var cards = new Grid { ColumnSpacing = 16, RowSpacing = 16 };
        var reachCard = PersonCardBorder(reach);
        var recentCard = PersonCardBorder(recent);
        cards.Children.Add(reachCard);
        cards.Children.Add(recentCard);
        void Lay(double width)
        {
            cards.ColumnDefinitions.Clear();
            cards.RowDefinitions.Clear();
            var wide = width >= 620;
            cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (wide) { cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
            cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (!wide) { cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
            Grid.SetColumn(recentCard, wide ? 1 : 0);
            Grid.SetRow(recentCard, wide ? 0 : 1);
        }
        Lay(_personCard.ActualWidth);
        cards.SizeChanged += (_, e) =>
        {
            if ((e.PreviousSize.Width >= 620) != (e.NewSize.Width >= 620)) { Lay(e.NewSize.Width); }
        };
        _personCard.Children.Add(cards);
        _ = FillRecent(recent, uid, email);
    }

    /// <summary>An array's first item, or null when it's empty or not an array (a contact with
    /// a telephone and no address: JsonArray's [0] on an empty array throws).</summary>
    private static JsonNode? FirstOf(JsonNode? list) => list is JsonArray a && a.Count > 0 ? a[0] : null;

    private static StackPanel PersonCardFrame(string title)
    {
        var panel = new StackPanel { Spacing = 0 };
        panel.Children.Add(new TextBlock { Text = title, Style = TextStyle("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 0, 0, 8) });
        return panel;
    }

    /// <summary>A Fluent card: the card fill and stroke, corners 8, padding 16.</summary>
    private static Border PersonCardBorder(UIElement content) => new()
    {
        Background = Res("CardBackgroundFillColorDefaultBrush"),
        BorderBrush = Res("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(16, 14, 16, 12),
        VerticalAlignment = VerticalAlignment.Top,
        Child = content,
    };

    /// <summary>A line of a card: an icon in a tile, a caption over the value, a copy button.</summary>
    private FrameworkElement PersonRow(string glyph, string label, string value, bool copy, bool firstLine, string? caption = null, Func<Task>? open = null)
    {
        var line = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 8, 0, 8) };
        if (!firstLine)
        {
            line.BorderBrush = Res("DividerStrokeColorDefaultBrush");
            line.BorderThickness = new Thickness(0, 1, 0, 0);
        }
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tile = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(4),
            Background = Res("SubtleFillColorSecondaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon { Glyph = glyph, FontSize = 16 },
        };
        line.Children.Add(tile);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (caption is null)
        {
            texts.Children.Add(new TextBlock { Text = label, Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush") });
            texts.Children.Add(new TextBlock { Text = value, IsTextSelectionEnabled = true, TextTrimming = TextTrimming.CharacterEllipsis });
        }
        else
        {
            texts.Children.Add(new TextBlock { Text = value, TextTrimming = TextTrimming.CharacterEllipsis });
            texts.Children.Add(new TextBlock { Text = caption, Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush") });
        }
        Grid.SetColumn(texts, 1);
        if (open is not null)
        {
            var b = new HyperlinkButton { Content = texts, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Foreground = Res("TextFillColorPrimaryBrush") };
            b.Click += async (_, _) => await open();
            Grid.SetColumn(b, 1);
            line.Children.Add(b);
        }
        else
        {
            line.Children.Add(texts);
        }
        if (copy)
        {
            var c = new Button
            {
                Content = new FontIcon { Glyph = "\uE8C8", FontSize = 14 },
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            ToolTipService.SetToolTip(c, "Copia");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(c, "Copia " + label);
            c.Click += (_, _) =>
            {
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(value);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                Say("Copiato.", false);
            };
            Grid.SetColumn(c, 2);
            line.Children.Add(c);
        }
        return line;
    }

    /// <summary>The last conversations, meetings and files with the person, a few of each.</summary>
    private async Task FillRecent(StackPanel recent, string? uid, string? email)
    {
        JsonNode? a = null;
        if (_host is not null && email is { Length: > 0 })
        {
            try
            {
                a = await _host.Run("person.activity", new JsonObject { ["email"] = email, ["limit"] = 3 });
            }
            catch (EngineException)
            {
                a = null;
            }
        }
        if (_personShown != uid) { return; }
        while (recent.Children.Count > 1) { recent.Children.RemoveAt(1); }
        string Day(JsonNode? n) => n is JsonValue v && v.TryGetValue<long>(out var t) && t > 0 ? DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString("d MMM", It) : "";
        var count = 0;
        foreach (var t in (a?["threads"]?.AsArray() ?? new JsonArray()).Take(3))
        {
            var key = FirstOf(t?["messages"])?["key"]?.GetValue<string>();
            var subject = t?["subject"]?.GetValue<string>() is { Length: > 0 } s ? s : "(nessun oggetto)";
            var when = Day(t?["date"] ?? FirstOf(t?["messages"])?["date"]);
            recent.Children.Add(PersonRow("\uE715", "", subject, false, count == 0, when.Length > 0 ? $"{when} · Conversazione" : "Conversazione", key is null ? null : async () =>
            {
                await SwitchModule("mail");
                await Run("list.open", new JsonObject { ["key"] = key });
            }));
            count++;
        }
        foreach (var m in (a?["meetings"]?.AsArray() ?? new JsonArray()).Take(2))
        {
            var when = Day(m?["start"]);
            recent.Children.Add(PersonRow("\uE787", "", m?["summary"]?.GetValue<string>() ?? "", false, count == 0, when.Length > 0 ? $"{when} · Riunione" : "Riunione"));
            count++;
        }
        foreach (var f in (a?["files"]?.AsArray() ?? new JsonArray()).Take(2))
        {
            var when = Day(f?["date"]);
            recent.Children.Add(PersonRow("\uE723", "", f?["name"]?.GetValue<string>() ?? "", false, count == 0, when.Length > 0 ? $"{when} · Allegato" : "Allegato"));
            count++;
        }
        if (count == 0)
        {
            recent.Children.Add(new TextBlock { Text = email is { Length: > 0 } ? "Nessuna conversazione, riunione o file con questa persona." : "Aggiungi un indirizzo email per vedere cosa avete condiviso.", Foreground = Res("TextFillColorSecondaryBrush"), TextWrapping = TextWrapping.Wrap });
            return;
        }
        var all = new HyperlinkButton { Content = "Tutto con questa persona", Margin = new Thickness(-12, 4, 0, 0) };
        all.Click += async (_, _) => await PersonActivity();
        recent.Children.Add(all);
    }
}
