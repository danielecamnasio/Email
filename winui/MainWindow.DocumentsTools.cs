using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Documenti's tools around the pages: the Trova e sostituisci bar, the navigation pane (the
/// document's headings), the comments pane, Revisioni, the word count, printing, two pages side
/// by side, and the settings from Impostazioni › Documenti applied to the engine.
/// </summary>
public sealed partial class MainWindow
{
    private Grid? _docFindBar;
    private TextBox? _docFindText, _docReplaceText;
    private StackPanel? _docReplaceRow;
    private ToggleButton? _docMatchCase;
    private TextBlock? _docFindCount;
    private ToggleButton? _docTrack;
    private Border? _docNavPane, _docCommentsPane;
    private ListView? _docNavList;
    private StackPanel? _docCommentList;
    private bool _docTwoPages;
    /// <summary>The revision the panes were last filled from, so typing doesn't refill them each key.</summary>
    private string _docPanesRev = "";

    /// <summary>Impostazioni › Documenti given to the engine: the author's name.</summary>
    private async Task DocApplySettings()
    {
        if (_docs is null) { return; }
        var name = _look.DocAuthor.Trim().Length > 0 ? _look.DocAuthor.Trim() : Environment.UserName;
        try { await _docs.Author(name); }
        catch (EngineException) { }
    }

    // ---- Trova e sostituisci ----

    private FrameworkElement DocFindBar()
    {
        _docFindBar = new Grid { ColumnSpacing = 8, Padding = new Thickness(12, 8, 12, 8), Visibility = Visibility.Collapsed, Background = Res("LayerFillColorDefaultBrush"), CornerRadius = new CornerRadius(8) };
        var rows = new StackPanel { Spacing = 6 };
        var findRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _docFindText = new TextBox { PlaceholderText = "Trova nel documento", Width = 280, CornerRadius = new CornerRadius(16) };
        _docFindText.KeyDown += async (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; await DocFind(true); }
            else if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; DocHideFind(); }
        };
        findRow.Children.Add(_docFindText);
        findRow.Children.Add(DocToolButton("", "Precedente", () => DocFind(false)));
        findRow.Children.Add(DocToolButton("", "Successivo (Invio)", () => DocFind(true)));
        _docMatchCase = new ToggleButton { Content = "Aa", Padding = new Thickness(8, 4, 8, 4) };
        ToolTipService.SetToolTip(_docMatchCase, "Maiuscole e minuscole");
        findRow.Children.Add(_docMatchCase);
        _docFindCount = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75, Style = TextStyle("CaptionTextBlockStyle") };
        findRow.Children.Add(_docFindCount);
        rows.Children.Add(findRow);
        _docReplaceRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Visibility = Visibility.Collapsed };
        _docReplaceText = new TextBox { PlaceholderText = "Sostituisci con", Width = 280, CornerRadius = new CornerRadius(16) };
        _docReplaceRow.Children.Add(_docReplaceText);
        var one = new Button { Content = "Sostituisci" };
        one.Click += async (_, _) => await DocReplace(false);
        var all = new Button { Content = "Sostituisci tutto" };
        all.Click += async (_, _) => await DocReplace(true);
        _docReplaceRow.Children.Add(one);
        _docReplaceRow.Children.Add(all);
        rows.Children.Add(_docReplaceRow);
        _docFindBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _docFindBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _docFindBar.Children.Add(rows);
        var close = DocToolButton("", "Chiudi (Esc)", () => { DocHideFind(); return Task.CompletedTask; });
        close.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(close, 1);
        _docFindBar.Children.Add(close);
        return _docFindBar;
    }

    private static Button DocToolButton(string glyph, string tip, Func<Task> act)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 14 }, Padding = new Thickness(8, 6, 8, 6) };
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
        b.Click += async (_, _) => await act();
        return b;
    }

    private Task DocShowFind(bool replace)
    {
        if (_docFindBar is null || _docReplaceRow is null) { return Task.CompletedTask; }
        _docFindBar.Visibility = Visibility.Visible;
        _docReplaceRow.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
        _docFindText?.Focus(FocusState.Programmatic);
        _docFindText?.SelectAll();
        return Task.CompletedTask;
    }

    private void DocHideFind()
    {
        if (_docFindBar is not null) { _docFindBar.Visibility = Visibility.Collapsed; }
        _docSurface?.Focus(FocusState.Programmatic);
    }

    private JsonObject DocFindArgs() => new() { ["text"] = _docFindText?.Text ?? "", ["matchCase"] = _docMatchCase?.IsChecked == true };

    private async Task DocFind(bool forward)
    {
        if (_docs is null || (_docFindText?.Text ?? "").Length == 0) { return; }
        try
        {
            var r = await _docs.Run(forward ? "edit.findNext" : "edit.findPrevious", DocFindArgs());
            await DocApply(r?["view"]);
            var found = r?["result"];
            if (_docFindCount is not null) { _docFindCount.Text = found?["count"] is { } n ? $"{(found["index"]?.GetValue<int>() ?? 0) + 1} di {n}" : ""; }
        }
        catch (EngineException)
        {
            if (_docFindCount is not null) { _docFindCount.Text = "Nessun risultato"; }
        }
        _docFindText?.Focus(FocusState.Programmatic);
    }

    private async Task DocReplace(bool all)
    {
        if (_docs is null || (_docFindText?.Text ?? "").Length == 0) { return; }
        var args = DocFindArgs();
        args["with"] = _docReplaceText?.Text ?? "";
        try
        {
            var r = await _docs.Run(all ? "edit.replaceAll" : "edit.replace", args);
            await DocApply(r?["view"]);
            var n = r?["result"]?["replaced"]?.GetValue<int>() ?? 0;
            if (_docFindCount is not null) { _docFindCount.Text = all ? (n == 1 ? "1 sostituzione" : $"{n} sostituzioni") : ""; }
        }
        catch (EngineException)
        {
            if (_docFindCount is not null) { _docFindCount.Text = "Nessun risultato"; }
        }
    }

    // ---- Revisioni ----

    private ToggleButton DocTrackButton()
    {
        var face = new StackPanel { Spacing = 4 };
        face.Children.Add(new FontIcon { Glyph = "", FontSize = 24 });
        face.Children.Add(new TextBlock { Text = "Revisioni", Style = RibbonStyle("RibbonLabel") });
        _docTrack = new ToggleButton { Content = face, BorderThickness = new Thickness(0), Padding = new Thickness(8, 4, 8, 4) };
        ToolTipService.SetToolTip(_docTrack, "Tieni traccia delle modifiche (Ctrl+Maiusc+E)");
        _docTrack.Click += async (_, _) => await DocRun("review.trackChanges", new JsonObject { ["value"] = _docTrack.IsChecked == true });
        return _docTrack;
    }

    private async Task DocNewComment()
    {
        var box = new TextBox { Header = "Commento", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, Width = 480 };
        box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
        var form = new FormPopup(this) { Title = "Nuovo commento", Content = box, PrimaryButtonText = "Aggiungi" };
        if (await form.ShowAsync() != ContentDialogResult.Primary || box.Text.Trim().Length == 0) { return; }
        await DocRun("review.newComment", new JsonObject { ["text"] = box.Text.Trim() });
        if (_docCommentsPane is { Visibility: Visibility.Collapsed }) { await DocToggleComments(); }
        else { await DocFillComments(); }
    }

    private async Task DocWordCount()
    {
        var r = await DocRun("review.wordCount");
        if (r is null) { return; }
        string N(string k) => (r[k]?.GetValue<long>() ?? 0).ToString("N0", It);
        var grid = new StackPanel { Spacing = 8 };
        foreach (var (label, key) in new[] { ("Pagine", "pages"), ("Parole", "words"), ("Caratteri (spazi esclusi)", "characters"), ("Caratteri (spazi inclusi)", "charactersWithSpaces"), ("Paragrafi", "paragraphs"), ("Righe", "lines") })
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = label });
            var value = new TextBlock { Text = N(key), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            grid.Children.Add(row);
        }
        grid.Width = 360;
        await new FormPopup(this) { Title = "Conteggio parole", Content = grid, CloseButtonText = "Chiudi" }.ShowAsync();
    }

    /// <summary>The document as a PDF, handed to Windows to print (its PDF reader shows the dialog).</summary>
    private async Task DocPrint()
    {
        if (_docs is null) { return; }
        var folder = Path.Combine(Path.GetTempPath(), "Deskloft", "Stampa");
        Directory.CreateDirectory(folder);
        var name = _docPath is null ? "Documento" : Path.GetFileNameWithoutExtension(_docPath);
        var pdf = Path.Combine(folder, SafeName(name) + ".pdf");
        try
        {
            await _docs.Save(pdf);
        }
        catch (EngineException e)
        {
            DocSay("Non stampato: " + e.Message);
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pdf) { UseShellExecute = true, Verb = "print" });
            DocSay("Inviato alla stampa.");
        }
        catch (Exception)
        {
            // No program prints PDFs directly: it opens, to print from there.
            await OpenFile(pdf);
            DocSay("Si è aperto il PDF: stampalo da lì.");
        }
    }

    // ---- Panes ----

    private Border DocPane(FrameworkElement inside, string title, Thickness margin)
    {
        var grid = new Grid { RowSpacing = 8, Padding = new Thickness(12) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock { Text = title, Style = TextStyle("BodyStrongTextBlockStyle") });
        Grid.SetRow(inside, 1);
        grid.Children.Add(inside);
        return new Border
        {
            Child = grid,
            Width = 260,
            Margin = margin,
            Background = Res("LayerFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
            Visibility = Visibility.Collapsed,
        };
    }

    private Border DocNavigationPane()
    {
        _docNavList = new ListView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true };
        _docNavList.ItemClick += async (_, e) =>
        {
            if (e.ClickedItem is FrameworkElement { Tag: JsonNode pos }) { await DocRun("caret.set", new JsonObject { ["pos"] = pos.DeepClone() }); }
        };
        _docNavPane = DocPane(_docNavList, "Spostamento", new Thickness(0, 0, 8, 0));
        return _docNavPane;
    }

    private Border DocCommentsPane()
    {
        _docCommentList = new StackPanel { Spacing = 8 };
        _docCommentsPane = DocPane(new ScrollViewer { Content = _docCommentList }, "Commenti", new Thickness(8, 0, 0, 0));
        return _docCommentsPane;
    }

    private async Task DocToggleNavigation()
    {
        if (_docNavPane is null) { return; }
        var show = _docNavPane.Visibility == Visibility.Collapsed;
        _docNavPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) { await DocFillNavigation(); }
    }

    private async Task DocToggleComments()
    {
        if (_docCommentsPane is null) { return; }
        var show = _docCommentsPane.Visibility == Visibility.Collapsed;
        _docCommentsPane.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) { await DocFillComments(); }
    }

    /// <summary>The panes shown filled again when the text changed (called after each change).</summary>
    private async Task DocRefreshPanes()
    {
        var rev = _docView?["rev"]?.ToJsonString() ?? "";
        if (rev == _docPanesRev) { return; }
        _docPanesRev = rev;
        if (_docNavPane is { Visibility: Visibility.Visible }) { await DocFillNavigation(); }
        if (_docCommentsPane is { Visibility: Visibility.Visible }) { await DocFillComments(); }
    }

    private async Task DocFillNavigation()
    {
        if (_docs is null || _docNavList is null) { return; }
        JsonNode? outline;
        try { outline = await _docs.Outline(); }
        catch (EngineException) { return; }
        _docNavList.Items.Clear();
        foreach (var h in outline?["headings"]?.AsArray() ?? new JsonArray())
        {
            var level = h?["level"]?.GetValue<int>() ?? 1;
            _docNavList.Items.Add(new TextBlock
            {
                Text = h?["text"]?.GetValue<string>() ?? "",
                Margin = new Thickness((level - 1) * 14, 2, 0, 2),
                FontWeight = level == 1 ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Tag = h?["pos"]?.DeepClone(),
            });
        }
        if (_docNavList.Items.Count == 0)
        {
            _docNavList.Items.Add(new TextBlock { Text = "Nessun titolo: dai ai paragrafi lo stile Titolo 1, 2 o 3 per vederli qui.", TextWrapping = TextWrapping.Wrap, Opacity = 0.7 });
        }
    }

    private async Task DocFillComments()
    {
        if (_docs is null || _docCommentList is null) { return; }
        JsonNode? list;
        try { list = (await _docs.Run("review.comments"))?["result"]; }
        catch (EngineException) { return; }
        _docCommentList.Children.Clear();
        foreach (var c in list?.AsArray() ?? new JsonArray())
        {
            if (c is null) { continue; }
            var id = c["id"]?.GetValue<long>() ?? -1;
            var resolved = c["resolved"]?.GetValue<bool>() ?? false;
            var card = new StackPanel { Spacing = 4, Padding = new Thickness(10), Opacity = resolved ? 0.6 : 1 };
            card.Children.Add(new TextBlock { Text = c["author"]?.GetValue<string>() ?? "", Style = TextStyle("CaptionTextBlockStyle"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            card.Children.Add(new TextBlock { Text = c["text"]?.GetValue<string>() ?? "", TextWrapping = TextWrapping.Wrap });
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var reply = new HyperlinkButton { Content = "Rispondi", Padding = new Thickness(0, 2, 8, 2) };
            reply.Click += async (_, _) =>
            {
                var box = new TextBox { Header = "Risposta", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100, Width = 480 };
                if (await new FormPopup(this) { Title = "Rispondi al commento", Content = box, PrimaryButtonText = "Rispondi" }.ShowAsync() != ContentDialogResult.Primary || box.Text.Trim().Length == 0) { return; }
                await DocRun("review.reply", new JsonObject { ["id"] = id, ["text"] = box.Text.Trim() });
                await DocFillComments();
            };
            var resolve = new HyperlinkButton { Content = resolved ? "Riapri" : "Risolvi", Padding = new Thickness(0, 2, 8, 2) };
            resolve.Click += async (_, _) => { await DocRun("review.resolveComment", new JsonObject { ["id"] = id }); await DocFillComments(); };
            var delete = new HyperlinkButton { Content = "Elimina", Padding = new Thickness(0, 2, 8, 2) };
            delete.Click += async (_, _) => { await DocRun("review.deleteComment", new JsonObject { ["id"] = id }); await DocFillComments(); };
            actions.Children.Add(reply);
            actions.Children.Add(resolve);
            actions.Children.Add(delete);
            card.Children.Add(actions);
            var border = new Border
            {
                Child = card,
                CornerRadius = new CornerRadius(6),
                Background = Res("CardBackgroundFillColorDefaultBrush"),
                BorderBrush = Res("CardStrokeColorDefaultBrush"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(c["parent"] is JsonValue ? 16 : 0, 0, 0, 0),
            };
            // A click on the card takes the caret to where the comment is.
            var anchor = c["anchor"]?.DeepClone();
            border.Tapped += async (_, _) => { if (anchor is not null) { await DocRun("caret.set", new JsonObject { ["pos"] = anchor.DeepClone() }); } };
            _docCommentList.Children.Add(border);
        }
        if (_docCommentList.Children.Count == 0)
        {
            _docCommentList.Children.Add(new TextBlock { Text = "Nessun commento. Seleziona il testo e scegli Nuovo commento.", TextWrapping = TextWrapping.Wrap, Opacity = 0.7 });
        }
    }

    // ---- Two pages ----

    private async Task DocToggleTwoPages()
    {
        _docTwoPages = !_docTwoPages;
        if (_docTwoPages) { _docZoom = Math.Min(_docZoom, 70); }
        DocArrangePages();
        DocSizePages();
        DocDrawMarks();
        await DocDrawVisible();
    }

    /// <summary>The pages one under the other, or two side by side.</summary>
    private void DocArrangePages()
    {
        if (_docPagesPanel is null) { return; }
        foreach (var row in _docPagesPanel.Children.OfType<StackPanel>()) { row.Children.Clear(); }
        _docPagesPanel.Children.Clear();
        if (!_docTwoPages)
        {
            foreach (var p in _docPages) { _docPagesPanel.Children.Add(p.Frame); }
            return;
        }
        for (var i = 0; i < _docPages.Count; i += 2)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
            row.Children.Add(_docPages[i].Frame);
            if (i + 1 < _docPages.Count) { row.Children.Add(_docPages[i + 1].Frame); }
            _docPagesPanel.Children.Add(row);
        }
    }
}
