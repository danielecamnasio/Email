using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Memo (Note's second tab): a bar at the top to jot one down at once, the memos as
/// coloured cards in columns, the pinned ones first, each with its tools when the pointer is on
/// it (colour, pin, delete). A memo can be a checklist: its lines "[ ] …" and "[x] …" are boxes
/// ticked on the card itself. The engine keeps a memo as a note (its first line the title).</summary>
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

    private const double MemoWidth = 240;
    private static readonly SolidColorBrush MemoInk = new(Windows.UI.Color.FromArgb(255, 0x20, 0x20, 0x20));

    private StackPanel? _memoBody;
    private TextBox? _noteSearch;
    private List<JsonNode> _memos = new();

    /// <summary>The Memo tab: the bar to write one, then the cards.</summary>
    private FrameworkElement BuildNotesBody()
    {
        _memoBody = new StackPanel { Spacing = 16, Padding = new Thickness(16) };
        var scroll = new ScrollViewer { Content = _memoBody };
        scroll.SizeChanged += (_, e) => { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 1) { ShowMemos(); } };
        return scroll;
    }

    private async Task LoadNotes()
    {
        if (_host is null || _memoBody is null) { return; }
        try
        {
            var q = _noteSearch?.Text.Trim() ?? "";
            var r = await _host.Run("note.list", q.Length > 0 ? new JsonObject { ["query"] = q } : null);
            _memos = (r?["notes"]?.AsArray().DeepClone().AsArray() ?? new JsonArray()).OfType<JsonNode>().ToList();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        ShowMemos();
    }

    private void ShowMemos()
    {
        if (_memoBody is null) { return; }
        _memoBody.Children.Clear();
        _memoBody.Children.Add(MemoBar());
        var pinned = _look.PinnedMemos;
        var top = _memos.Where(m => pinned.Contains(Uid(m))).ToList();
        var rest = _memos.Where(m => !pinned.Contains(Uid(m))).ToList();
        if (_memos.Count == 0)
        {
            _memoBody.Children.Add(new TextBlock { Text = "I memo che scrivi compaiono qui.", Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 0) });
            return;
        }
        if (top.Count > 0)
        {
            _memoBody.Children.Add(MemoHeading("Fissati"));
            _memoBody.Children.Add(MemoColumns(top));
            if (rest.Count > 0) { _memoBody.Children.Add(MemoHeading("Altri")); }
        }
        if (rest.Count > 0) { _memoBody.Children.Add(MemoColumns(rest)); }
    }

    private static string Uid(JsonNode m) => m["uid"]?.GetValue<string>() ?? "";

    private static TextBlock MemoHeading(string text) => new() { Text = text.ToUpperInvariant(), Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7, CharacterSpacing = 60 };

    /// <summary>The cards in as many columns as the width holds, each card under the shortest
    /// column so far (as a wall of notes, not rows).</summary>
    private FrameworkElement MemoColumns(List<JsonNode> memos)
    {
        var width = Math.Max(MemoWidth, (_memoBody?.ActualWidth ?? 800) - 32);
        var count = Math.Max(1, (int)((width + 12) / (MemoWidth + 12)));
        var grid = new Grid { ColumnSpacing = 12, HorizontalAlignment = HorizontalAlignment.Left };
        var columns = new StackPanel[count];
        var heights = new double[count];
        for (var i = 0; i < count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MemoWidth) });
            columns[i] = new StackPanel { Spacing = 12 };
            Grid.SetColumn(columns[i], i);
            grid.Children.Add(columns[i]);
        }
        foreach (var m in memos)
        {
            var at = Array.IndexOf(heights, heights.Min());
            var text = m["text"]?.GetValue<string>() ?? "";
            heights[at] += 60 + (Math.Min(text.Split('\n').Length, 12) * 20) + Math.Min(text.Length, 400) / 6.0;
            columns[at].Children.Add(MemoCard(m));
        }
        return grid;
    }

    /// <summary>One memo: its title, its text or its boxes, and its tools when the pointer is on it.</summary>
    private FrameworkElement MemoCard(JsonNode m)
    {
        var text = m["text"]?.GetValue<string>() ?? "";
        var lines = text.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var color = NoteColors[Math.Clamp(m["color"]?.GetValue<int>() ?? 3, 0, NoteColors.Length - 1)].Color;
        var face = new StackPanel { Spacing = 6 };
        if (lines[0].Trim().Length > 0)
        {
            face.Children.Add(new TextBlock { Text = lines[0], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 16, Foreground = MemoInk, TextWrapping = TextWrapping.Wrap });
        }
        var shown = 0;
        var prose = new List<string>();
        void Prose()
        {
            if (prose.Count == 0) { return; }
            face.Children.Add(new TextBlock { Text = string.Join("\n", prose), Foreground = MemoInk, TextWrapping = TextWrapping.Wrap, MaxLines = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            prose.Clear();
        }
        for (var i = 1; i < lines.Length && shown < 14; i++)
        {
            if (CheckLine(lines[i]) is { } item)
            {
                Prose();
                var index = i;
                var box = new CheckBox { IsChecked = item.Done, MinWidth = 0, MinHeight = 0, Padding = new Thickness(6, 0, 0, 0) };
                box.Content = new TextBlock { Text = item.Text, Foreground = MemoInk, TextWrapping = TextWrapping.Wrap, TextDecorations = item.Done ? Windows.UI.Text.TextDecorations.Strikethrough : Windows.UI.Text.TextDecorations.None, Opacity = item.Done ? 0.6 : 1 };
                box.Click += async (_, _) => await TickMemo(m, index, box.IsChecked == true);
                face.Children.Add(box);
            }
            else
            {
                prose.Add(lines[i]);
            }
            shown++;
        }
        Prose();

        // The tools, there when the pointer is on the card.
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Opacity = 0, Margin = new Thickness(-8, 4, 0, -6) };
        tools.Children.Add(MemoTool("", "Colore", palette: m));
        var pinned = _look.PinnedMemos.Contains(Uid(m));
        var pin = MemoTool(pinned ? "" : "", pinned ? "Sblocca" : "Fissa in alto");
        pin.Click += (_, _) =>
        {
            if (!_look.PinnedMemos.Remove(Uid(m))) { _look.PinnedMemos.Add(Uid(m)); }
            _look.Save();
            ShowMemos();
        };
        tools.Children.Add(pin);
        var delete = MemoTool("", "Elimina");
        delete.Click += async (_, _) => await DeleteNote(m);
        tools.Children.Add(delete);
        face.Children.Add(tools);

        var card = new Border
        {
            Child = face,
            Background = new SolidColorBrush(color),
            CornerRadius = new CornerRadius(8),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12, 14, 12),
            Width = MemoWidth,
        };
        card.PointerEntered += (_, _) => tools.Opacity = 1;
        card.PointerExited += (_, _) => tools.Opacity = 0;
        // A click on the card (not on a box or a tool) opens it.
        card.Tapped += async (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsWithin<ButtonBase>(d, card)) { return; }
            await EditNote(m);
        };
        var menu = new MenuFlyout();
        var del = new MenuFlyoutItem { Text = "Elimina", Icon = new FontIcon { Glyph = "" } };
        del.Click += async (_, _) => await DeleteNote(m);
        menu.Items.Add(del);
        card.ContextFlyout = menu;
        return card;
    }

    private static bool IsWithin<T>(DependencyObject d, DependencyObject stop) where T : DependencyObject
    {
        for (var x = d; x is not null && x != stop; x = VisualTreeHelper.GetParent(x))
        {
            if (x is T) { return true; }
        }
        return false;
    }

    private Button MemoTool(string glyph, string tip, JsonNode? palette = null)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 14, Foreground = MemoInk },
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 6, 8, 6),
        };
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
        if (palette is { } m)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var flyout = new Flyout { Content = row };
            for (var i = 0; i < NoteColors.Length; i++)
            {
                var index = i;
                var dot = new Button { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Padding = new Thickness(0), Background = new SolidColorBrush(NoteColors[i].Color), BorderBrush = Res("ControlStrokeColorDefaultBrush"), BorderThickness = new Thickness(1) };
                ToolTipService.SetToolTip(dot, NoteColors[i].Name);
                dot.Click += async (_, _) =>
                {
                    flyout.Hide();
                    await Run("note.update", new JsonObject { ["uid"] = Uid(m), ["color"] = index });
                    await LoadNotes();
                };
                row.Children.Add(dot);
            }
            b.Flyout = flyout;
        }
        return b;
    }

    /// <summary>A checklist's line: "[ ] text" or "[x] text".</summary>
    private static (bool Done, string Text)? CheckLine(string line)
    {
        var t = line.TrimStart();
        if (t.StartsWith("[ ] ", StringComparison.Ordinal) || t == "[ ]") { return (false, t.Length > 4 ? t[4..] : ""); }
        if (t.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase) || t.Equals("[x]", StringComparison.OrdinalIgnoreCase)) { return (true, t.Length > 4 ? t[4..] : ""); }
        return null;
    }

    private async Task TickMemo(JsonNode m, int line, bool done)
    {
        var lines = (m["text"]?.GetValue<string>() ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n');
        if (line >= lines.Length || CheckLine(lines[line]) is not { } item) { return; }
        lines[line] = (done ? "[x] " : "[ ] ") + item.Text;
        await Run("note.update", new JsonObject { ["uid"] = Uid(m), ["text"] = string.Join("\n", lines) });
        await LoadNotes();
    }

    /// <summary>The bar at the top: "Scrivi un memo…", which opens into a title, the text, its
    /// colour and the checklist button; it's kept when you leave it (Chiudi or a click elsewhere
    /// does it), as a sticky note would be.</summary>
    private FrameworkElement MemoBar()
    {
        var title = new TextBox { PlaceholderText = "Titolo", Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var body = new TextBox { PlaceholderText = "Scrivi un memo…", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), MinHeight = 36 };
        var color = 3;
        var tools = new Grid { Visibility = Visibility.Collapsed };
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var card = new Border
        {
            Background = Res("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8),
            MaxWidth = 600,
            HorizontalAlignment = HorizontalAlignment.Center,
            Width = 600,
        };
        for (var i = 0; i < NoteColors.Length; i++)
        {
            var index = i;
            var dot = new Button { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(0), Background = new SolidColorBrush(NoteColors[i].Color), BorderBrush = Res("ControlStrokeColorDefaultBrush"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(dot, NoteColors[i].Name);
            dot.Click += (_, _) => { color = index; card.Background = new SolidColorBrush(NoteColors[index].Color); title.Foreground = body.Foreground = MemoInk; };
            left.Children.Add(dot);
        }
        var list = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), Margin = new Thickness(8, 0, 0, 0) };
        ToolTipService.SetToolTip(list, "Elenco con caselle");
        list.Click += (_, _) =>
        {
            // Each line a box to tick (those already boxes stay as they are).
            var ls = body.Text.Replace("\r", "\n", StringComparison.Ordinal).Split('\n');
            body.Text = string.Join("\r", ls.Select(l => CheckLine(l) is null && l.Trim().Length > 0 ? "[ ] " + l : l.Length == 0 ? "[ ] " : l));
            body.Focus(FocusState.Programmatic);
            body.SelectionStart = body.Text.Length;
        };
        left.Children.Add(list);
        tools.Children.Add(left);
        var close = new Button { Content = "Chiudi" };
        Grid.SetColumn(close, 1);
        tools.Children.Add(close);
        var face = new StackPanel { Spacing = 4 };
        face.Children.Add(title);
        face.Children.Add(body);
        face.Children.Add(tools);
        card.Child = face;
        var open = false;
        void Open()
        {
            if (open) { return; }
            open = true;
            title.Visibility = tools.Visibility = Visibility.Visible;
        }
        async Task Keep()
        {
            if (!open) { return; }
            open = false;
            var words = (title.Text.Trim().Length > 0 ? title.Text.Trim() + "\n" : "\n") + body.Text.Replace("\r", "\n", StringComparison.Ordinal);
            if (title.Text.Trim().Length > 0 || body.Text.Trim().Length > 0)
            {
                await Run("note.create", new JsonObject { ["text"] = words.TrimEnd(), ["color"] = color });
                await LoadNotes();
            }
            else
            {
                title.Visibility = tools.Visibility = Visibility.Collapsed;
            }
        }
        body.GotFocus += (_, _) => Open();
        title.GotFocus += (_, _) => Open();
        close.Click += async (_, _) => await Keep();
        // Left for something else: kept.
        card.LosingFocus += async (_, e) =>
        {
            if (e.NewFocusedElement is DependencyObject d && IsInside(d, card)) { return; }
            await Keep();
        };
        return card;
    }

    private static bool IsInside(DependencyObject d, DependencyObject parent)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x == parent) { return true; }
        }
        return false;
    }

    /// <summary>A memo opened: its title, its text, its colour (a new one with Nuovo memo).</summary>
    private async Task EditNote(JsonNode? n)
    {
        var lines = (n?["text"]?.GetValue<string>() ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var title = new TextBox { PlaceholderText = "Titolo", Text = n is null ? "" : lines[0], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 18 };
        var text = new TextBox
        {
            PlaceholderText = "Scrivi un memo… (le righe che iniziano con [ ] sono caselle da spuntare)",
            Text = n is null ? "" : string.Join("\r", lines.Skip(1)),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 220,
            MaxHeight = 420,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        var current = n?["color"]?.GetValue<int>() ?? 3;
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var chosen = current;
        var form = new StackPanel { Spacing = 12, Width = 520 };
        for (var i = 0; i < NoteColors.Length; i++)
        {
            var index = i;
            var dot = new ToggleButton { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Padding = new Thickness(0), Background = new SolidColorBrush(NoteColors[i].Color), IsChecked = i == current };
            ToolTipService.SetToolTip(dot, NoteColors[i].Name);
            dot.Click += (_, _) =>
            {
                chosen = index;
                foreach (var t in colors.Children.OfType<ToggleButton>()) { t.IsChecked = t == dot; }
            };
            colors.Children.Add(dot);
        }
        var list = new Button { Content = "Fai un elenco con caselle" };
        list.Click += (_, _) =>
        {
            var ls = text.Text.Replace("\r", "\n", StringComparison.Ordinal).Split('\n');
            text.Text = string.Join("\r", ls.Select(l => CheckLine(l) is null && l.Trim().Length > 0 ? "[ ] " + l : l));
        };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(colors);
        Grid.SetColumn(list, 1);
        row.Children.Add(list);
        form.Children.Add(title);
        form.Children.Add(text);
        form.Children.Add(row);
        var dialog = new ContentDialog
        {
            Title = n is null ? "Nuovo memo" : "Memo",
            Content = form,
            PrimaryButtonText = "Salva",
            SecondaryButtonText = n is null ? "" : "Elimina",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary && n is not null)
        {
            await DeleteNote(n);
            return;
        }
        if (result != ContentDialogResult.Primary) { return; }
        var words = title.Text.Trim() + "\n" + text.Text.Replace("\r", "\n", StringComparison.Ordinal);
        if (n is null)
        {
            if (words.Trim().Length == 0) { return; }
            await Run("note.create", new JsonObject { ["text"] = words.TrimEnd(), ["color"] = chosen });
        }
        else
        {
            await Run("note.update", new JsonObject { ["uid"] = Uid(n), ["text"] = words.TrimEnd(), ["color"] = chosen });
        }
        await LoadNotes();
    }

    private async Task DeleteNote(JsonNode n)
    {
        var title = (n["text"]?.GetValue<string>() ?? "").Split('\n')[0];
        if (!await Confirm("Eliminare il memo?", title.Trim().Length > 0 ? $"«{title}» verrà eliminato." : "Il memo verrà eliminato.", "Elimina")) { return; }
        _look.PinnedMemos.Remove(Uid(n));
        await Run("note.delete", new JsonObject { ["uid"] = Uid(n) });
        await LoadNotes();
    }
}
