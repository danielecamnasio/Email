using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Notes: coloured cards, searched, written and changed in a dialog, deleted.</summary>
public sealed partial class MainWindow
{
    /// <summary>The note colours the engine keeps, by their index: blue, green, pink, yellow, white.</summary>
    private static readonly (string Name, Windows.UI.Color Color)[] NoteColors =
    [
        ("Blu", Windows.UI.Color.FromArgb(255, 0xCF, 0xE4, 0xFA)),
        ("Verde", Windows.UI.Color.FromArgb(255, 0xD3, 0xF0, 0xD5)),
        ("Rosa", Windows.UI.Color.FromArgb(255, 0xF8, 0xD7, 0xE4)),
        ("Giallo", Windows.UI.Color.FromArgb(255, 0xFB, 0xF0, 0xB8)),
        ("Bianco", Windows.UI.Color.FromArgb(255, 0xFA, 0xFA, 0xFA)),
    ];

    private VariableSizedWrapGrid? _noteCards;
    private TextBox? _noteSearch;

    private FrameworkElement BuildNotes()
    {
        var root = new Grid { RowSpacing = 12 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        bar.Children.Add(ToolButton("", "Nuova nota", () => EditNote(null), accent: true));
        _noteSearch = new TextBox { PlaceholderText = "Cerca tra le note", Width = 280 };
        _noteSearch.TextChanged += async (_, _) => await LoadNotes();
        bar.Children.Add(_noteSearch);
        root.Children.Add(bar);
        _noteCards = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, ItemWidth = 232, ItemHeight = 196 };
        var scroll = new ScrollViewer { Content = _noteCards };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        return root;
    }

    private async Task LoadNotes()
    {
        if (_host is null || _noteCards is null) { return; }
        JsonArray notes;
        try
        {
            var q = _noteSearch?.Text.Trim() ?? "";
            var r = await _host.Run("note.list", q.Length > 0 ? new JsonObject { ["query"] = q } : null);
            notes = r?["notes"]?.AsArray().DeepClone().AsArray() ?? new JsonArray();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        _noteCards.Children.Clear();
        foreach (var n in notes.OfType<JsonNode>()) { _noteCards.Children.Add(NoteCard(n)); }
        if (notes.Count == 0)
        {
            _noteCards.Children.Add(new TextBlock { Text = "Nessuna nota. Scrivine una con Nuova nota.", Opacity = 0.7 });
        }
    }

    private FrameworkElement NoteCard(JsonNode n)
    {
        var text = n["text"]?.GetValue<string>() ?? "";
        var lines = text.Split('\n');
        var color = NoteColors[Math.Clamp(n["color"]?.GetValue<int>() ?? 3, 0, NoteColors.Length - 1)].Color;
        var ink = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x1F, 0x1F, 0x1F));
        var face = new StackPanel { Spacing = 6 };
        face.Children.Add(new TextBlock { Text = lines[0], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis });
        face.Children.Add(new TextBlock { Text = string.Join("\n", lines.Skip(1)), Foreground = ink, TextWrapping = TextWrapping.Wrap, MaxLines = 6, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.85 });
        var when = DateTimeOffset.FromUnixTimeSeconds(n["modified"]?.GetValue<long>() ?? 0).LocalDateTime;
        face.Children.Add(new TextBlock { Text = when.ToString("d MMM yyyy, HH:mm", It), FontSize = 11, Foreground = ink, Opacity = 0.6 });
        var card = new Button
        {
            Content = face,
            Background = new SolidColorBrush(color),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 12, 12),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        card.Click += async (_, _) => await EditNote(n);
        var menu = new MenuFlyout();
        var delete = new MenuFlyoutItem { Text = "Elimina", Icon = new FontIcon { Glyph = "" } };
        delete.Click += async (_, _) => await DeleteNote(n);
        menu.Items.Add(delete);
        card.ContextFlyout = menu;
        return card;
    }

    /// <summary>A new note (<paramref name="n"/> null) or one to change.</summary>
    private async Task EditNote(JsonNode? n)
    {
        var text = new TextBox
        {
            Header = "Nota (la prima riga è il titolo)",
            Text = n?["text"]?.GetValue<string>() ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 200,
            MaxHeight = 400,
        };
        var colors = new RadioButtons { Header = "Colore", MaxColumns = 5 };
        var current = n?["color"]?.GetValue<int>() ?? 3;
        for (var i = 0; i < NoteColors.Length; i++) { colors.Items.Add(new RadioButton { Content = NoteColors[i].Name, Tag = i, IsChecked = i == current }); }
        var form = new StackPanel { Spacing = 12, Width = 460 };
        form.Children.Add(text);
        form.Children.Add(colors);
        var dialog = new ContentDialog
        {
            Title = n is null ? "Nuova nota" : "Nota",
            Content = form,
            PrimaryButtonText = "Salva",
            SecondaryButtonText = n is null ? "" : "Elimina",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary && n is not null)
        {
            await DeleteNote(n);
            return;
        }
        if (result != ContentDialogResult.Primary) { return; }
        var color = (colors.SelectedItem as RadioButton)?.Tag is int c ? c : current;
        if (n is null)
        {
            if (text.Text.Trim().Length == 0) { return; }
            await Run("note.create", new JsonObject { ["text"] = text.Text, ["color"] = color });
        }
        else
        {
            await Run("note.update", new JsonObject { ["uid"] = n["uid"]?.GetValue<string>(), ["text"] = text.Text, ["color"] = color });
        }
        await LoadNotes();
    }

    private async Task DeleteNote(JsonNode n)
    {
        var title = (n["text"]?.GetValue<string>() ?? "").Split('\n')[0];
        if (!await Confirm("Eliminare la nota?", $"«{title}» verrà eliminata.", "Elimina")) { return; }
        await Run("note.delete", new JsonObject { ["uid"] = n["uid"]?.GetValue<string>() });
        await LoadNotes();
    }
}
