using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Tabelle's ribbon: Home, Inserisci, Formule, Dati, Revisione, Layout di pagina and Visualizza,
/// like commands gathered under one menu (and, compact, the small ones their icon alone). The font
/// and alignment tools sit on two rows in the extended ribbon and on one
/// in the compact one; the buttons show what is on at the active cell (bold, the font, the format).
/// </summary>
public sealed partial class MainWindow
{
    private ComboBox? _shFontBox;
    private ComboBox? _shSizeBox;
    private ComboBox? _shFormatBox;
    private ToggleButton? _shBold;
    private ToggleButton? _shItalic;
    private ToggleButton? _shUnderline;
    private ToggleButton? _shStrike;
    private ToggleButton? _shWrap;
    private ToggleButton? _shAlignLeft;
    private ToggleButton? _shAlignCenter;
    private ToggleButton? _shAlignRight;
    /// <summary>Set while the ribbon is filled in from the engine, so it runs no command.</summary>
    private bool _shShowing;
    /// <summary>The two-row groups: rows one over the other when extended, side by side when compact.</summary>
    private readonly List<StackPanel> _shTwoRows = new();

    private static readonly string[] ShFonts =
    [
        "Aptos", "Arial", "Calibri", "Cambria", "Candara", "Consolas", "Constantia", "Corbel",
        "Courier New", "Georgia", "Segoe UI", "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana",
    ];

    private static readonly double[] ShSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    /// <summary>The number formats offered: their names here, and the command and parameters that set them.</summary>
    private static readonly (string Name, string Command, string Key, string Value)[] ShFormats =
    [
        ("Generale", "home.numberFormat", "format", "General"),
        ("Numero", "home.numberFormat", "code", "#,##0.00"),
        ("Valuta (€)", "home.numberFormat", "code", "#,##0.00 \"€\""),
        ("Contabilità (€)", "home.accounting", "symbol", "€"),
        ("Data", "home.numberFormat", "code", "dd/mm/yyyy"),
        ("Ora", "home.numberFormat", "code", "hh:mm"),
        ("Percentuale", "home.numberFormat", "format", "Percentage"),
        ("Frazione", "home.numberFormat", "format", "Fraction"),
        ("Scientifico", "home.numberFormat", "format", "Scientific"),
        ("Testo", "home.numberFormat", "format", "Text"),
    ];

    private FrameworkElement BuildSheetsRibbon()
    {
        Func<Task> Cmd(string id, JsonObject? p = null) => async () => { await ShRun(id, p?.DeepClone() as JsonObject); ShFocusGrid(); };
        RibbonItem Menu(string label, string glyph, MenuFlyout menu, string? tip = null) => new("", "", Small: true, Custom: RibbonSmallMenu(label, glyph, menu, tip));
        RibbonItem BigMenu(string label, string glyph, MenuFlyout menu, string? tip = null) => new("", "", Custom: RibbonMenu(label, glyph, menu, tip));
        var ribbon = ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("File", new[] { BigMenu("File", "\uE8A5", ShFileMenu(), "Nuovo, apri, salva, esporta") }),
                ("Appunti", new[]
                {
                    new RibbonItem("Incolla", "\uE77F", ShPaste, Tip: "Incolla (Ctrl+V)"),
                    new RibbonItem("Taglia", "\uE8C6", () => ShCopy(true), Small: true, Tip: "Taglia (Ctrl+X)"),
                    new RibbonItem("Copia", "\uE8C8", () => ShCopy(false), Small: true, Tip: "Copia (Ctrl+C)"),
                    Menu("Annulla", "\uE7A7", ShMenu(("Annulla (Ctrl+Z)", "edit.undo", null), ("Ripeti (Ctrl+Y)", "edit.redo", null))),
                }),
                ("Carattere", new[] { new RibbonItem("", "", Custom: ShFontGroup()) }),
                ("Allineamento", new[] { new RibbonItem("", "", Custom: ShAlignGroup()) }),
                ("Numeri", new[] { new RibbonItem("", "", Custom: ShNumberGroup()) }),
                ("Stili", new[]
                {
                    Menu("Bordi", "\uE81E", ShMenu(
                        ("Tutti i bordi", "home.borders", new JsonObject { ["preset"] = "all" }),
                        ("Bordo esterno", "home.borders", new JsonObject { ["preset"] = "outside" }),
                        ("Bordo esterno spesso", "home.borders", new JsonObject { ["preset"] = "thickOutside" }),
                        ("Bordo inferiore", "home.borders", new JsonObject { ["preset"] = "bottom" }),
                        ("Doppio bordo inferiore", "home.borders", new JsonObject { ["preset"] = "doubleBottom" }),
                        ("Nessun bordo", "home.borders", new JsonObject { ["preset"] = "none" }))),
                    Menu("Unisci", "\uE8A9", ShMenu(
                        ("Unisci e centra", "home.mergeCenter", null),
                        ("Unisci celle", "home.mergeCells", null),
                        ("Unisci in orizzontale", "home.mergeAcross", null),
                        ("Dividi le celle", "home.unmergeCells", null))),
                    Menu("Stili cella", "\uE790", ShMenu(
                        ("Normale", "home.cellStyle", new JsonObject { ["name"] = "Normal" }),
                        ("Titolo", "home.cellStyle", new JsonObject { ["name"] = "Title" }),
                        ("Intestazione 1", "home.cellStyle", new JsonObject { ["name"] = "Heading 1" }),
                        ("Totale", "home.cellStyle", new JsonObject { ["name"] = "Total" }),
                        ("Buono", "home.cellStyle", new JsonObject { ["name"] = "Good" }),
                        ("Neutro", "home.cellStyle", new JsonObject { ["name"] = "Neutral" }),
                        ("Non valido", "home.cellStyle", new JsonObject { ["name"] = "Bad" }))),
                    Menu("Formattazione condizionale", "\uE9D2", ShConditionalMenu()),
                    Menu("Formatta come tabella", "\uF0E2", ShMenu(
                        ("Blu", "home.formatAsTable", new JsonObject { ["style"] = "TableStyleMedium2", ["header"] = true }),
                        ("Verde", "home.formatAsTable", new JsonObject { ["style"] = "TableStyleMedium7", ["header"] = true }),
                        ("Arancione", "home.formatAsTable", new JsonObject { ["style"] = "TableStyleMedium3", ["header"] = true }),
                        ("Grigio", "home.formatAsTable", new JsonObject { ["style"] = "TableStyleMedium1", ["header"] = true }))),
                }),
                ("Celle", new[]
                {
                    Menu("Inserisci", "\uE710", ShMenu(("Righe sopra", "home.insertRows", null), ("Colonne a sinistra", "home.insertColumns", null), ("Celle (sposta in basso)", "home.insertCells", new JsonObject { ["shift"] = "down" }), ("Foglio", "home.insertSheet", null))),
                    Menu("Elimina", "\uE74D", ShMenu(("Righe", "home.deleteRows", null), ("Colonne", "home.deleteColumns", null), ("Celle (sposta in alto)", "home.deleteCells", new JsonObject { ["shift"] = "up" }), ("Foglio", "home.deleteSheet", null))),
                    Menu("Formato", "\uE8E9", ShMenu(
                        ("Adatta la larghezza delle colonne", "home.autofitColumnWidth", null),
                        ("Adatta l'altezza delle righe", "home.autofitRowHeight", null),
                        ("Nascondi le righe", "home.hideRows", null),
                        ("Nascondi le colonne", "home.hideColumns", null),
                        ("Scopri le righe", "home.unhideRows", null),
                        ("Scopri le colonne", "home.unhideColumns", null))),
                }),
                ("Modifica", new[]
                {
                    new RibbonItem("", "", Custom: ShAutoSum()),
                    Menu("Riempi", "\uE74B", ShMenu(("In basso", "edit.fillDown", null), ("A destra", "edit.fillRight", null), ("In alto", "edit.fillUp", null), ("A sinistra", "edit.fillLeft", null), ("Serie", "edit.fillSeries", new JsonObject { ["type"] = "autofill" }))),
                    Menu("Cancella", "\uE894", ShMenu(("Cancella tutto", "edit.clearAll", null), ("Cancella il contenuto (Canc)", "edit.clearContents", null), ("Cancella i formati", "edit.clearFormats", null), ("Cancella i collegamenti", "edit.clearHyperlinks", null))),
                    Menu("Ordina", "\uE8CB", ShMenu(("Dalla A alla Z", "data.sortAscending", null), ("Dalla Z alla A", "data.sortDescending", null))),
                    new RibbonItem("", "", Custom: ShFind()),
                }),
            }),
            ("Inserisci", new[]
            {
                ("Tabelle", new[]
                {
                    new RibbonItem("Tabella", "\uF0E2", Cmd("insert.table", new JsonObject { ["header"] = true }), Tip: "I dati intorno alla cella diventano una tabella"),
                    new RibbonItem("Tabella pivot", "\uE9D9", Cmd("insert.pivotTable"), Small: true, Tip: "Riepiloga i dati in una tabella pivot, su un foglio nuovo"),
                }),
                ("Collegamenti", new[] { new RibbonItem("Collegamento", "\uE71B", ShLink, Small: true, Tip: "Collegamento a una pagina web o a un'altra cella") }),
            }),
            ("Formule", new[]
            {
                ("Funzioni", new[]
                {
                    new RibbonItem("", "", Custom: ShAutoSum()),
                    new RibbonItem("", "", Custom: RibbonMenu("Inserisci funzione", "\uE94E", ShFunctionsMenu())),
                }),
                ("Verifica", new[]
                {
                    new RibbonItem("Mostra formule", "\uE943", () => ShRunToggle("formulas.showFormulas"), Small: true, Tip: "Mostra nelle celle le formule invece dei risultati"),
                }),
            }),
            ("Dati", new[]
            {
                ("Ordina", new[]
                {
                    new RibbonItem("Dalla A alla Z", "\uE74A", Cmd("data.sortAscending"), Small: true),
                    new RibbonItem("Dalla Z alla A", "\uE74B", Cmd("data.sortDescending"), Small: true),
                }),
                ("Strumenti", new[]
                {
                    new RibbonItem("Rimuovi duplicati", "\uE8C8", ShRemoveDuplicates, Small: true, Tip: "Toglie le righe ripetute dai dati intorno alla cella"),
                    new RibbonItem("Testo in colonne", "\uE8A9", Cmd("data.textToColumns", new JsonObject { ["delimiters"] = new JsonArray(";", ",", "\t") }), Small: true, Tip: "Divide il testo delle celle in colonne, dove ci sono ; , o tabulazioni"),
                }),
                ("Struttura", new[]
                {
                    new RibbonItem("Raggruppa", "\uE8C4", Cmd("data.group"), Small: true),
                    new RibbonItem("Separa", "\uE8C5", Cmd("data.ungroup"), Small: true),
                }),
            }),
            ("Revisione", new[]
            {
                ("Proteggi", new[]
                {
                    new RibbonItem("Proteggi foglio", "\uE72E", Cmd("review.protectSheet"), Small: true, Tip: "Le celle bloccate non si possono più cambiare"),
                    new RibbonItem("Rimuovi protezione", "\uE785", Cmd("review.unprotectSheet"), Small: true),
                }),
            }),
            ("Layout di pagina", new[]
            {
                ("Imposta pagina", new[]
                {
                    Menu("Margini", "\uE7FB", ShMenu(("Normali", "pageLayout.margins", new JsonObject { ["preset"] = "normal" }), ("Larghi", "pageLayout.margins", new JsonObject { ["preset"] = "wide" }), ("Stretti", "pageLayout.margins", new JsonObject { ["preset"] = "narrow" }))),
                    Menu("Orientamento", "\uE7F4", ShMenu(("Verticale", "pageLayout.orientation", new JsonObject { ["orientation"] = "portrait" }), ("Orizzontale", "pageLayout.orientation", new JsonObject { ["orientation"] = "landscape" }))),
                    Menu("Dimensioni", "\uE7C3", ShMenu(("A4", "pageLayout.size", new JsonObject { ["paper"] = "A4" }), ("A3", "pageLayout.size", new JsonObject { ["paper"] = "A3" }), ("Lettera", "pageLayout.size", new JsonObject { ["paper"] = "Letter" }))),
                    Menu("Area di stampa", "\uE749", ShMenu(("Imposta sulla selezione", "pageLayout.printArea", null), ("Cancella", "pageLayout.printArea", new JsonObject { ["clear"] = true }))),
                    Menu("Adatta", "\uE9A6", ShMenu(("Una pagina", "pageLayout.scaleToFit", new JsonObject { ["width"] = 1, ["height"] = 1 }), ("Tutte le colonne in una pagina", "pageLayout.scaleToFit", new JsonObject { ["width"] = 1, ["height"] = 0 }), ("Nessun adattamento", "pageLayout.scaleToFit", new JsonObject { ["scale"] = 100 }))),
                }),
            }),
            ("Visualizza", new[]
            {
                ("Finestra", new[]
                {
                    new RibbonItem("", "", Custom: RibbonMenu("Blocca riquadri", "\uE8A0", ShFreezeMenu())),
                    new RibbonItem("Griglia", "\uE80A", () => ShRunToggle("view.gridlines", "gridlines"), Small: true, Tip: "Mostra o nascondi la griglia"),
                    new RibbonItem("Intestazioni", "\uE8EC", Cmd("view.headings"), Small: true, Tip: "Mostra o nascondi le lettere delle colonne e i numeri delle righe"),
                }),
                ("Zoom", new[]
                {
                    new RibbonItem("100%", "\uE71E", Cmd("view.zoom100"), Small: true, Tip: "Zoom al 100%"),
                    new RibbonItem("Più grande", "\uE8A3", () => ShZoom(ShZoomPercent + 10), Small: true, Tip: "Ingrandisci (Ctrl+rotellina)"),
                    new RibbonItem("Più piccolo", "\uE71F", () => ShZoom(ShZoomPercent - 10), Small: true, Tip: "Riduci (Ctrl+rotellina)"),
                }),
            }),
        }, iconsWhenCompact: true);
        // The two-row groups follow the ribbon's size: its frame is tall when extended, short when compact.
        if (ribbon is Panel all && all.Children.OfType<Border>().FirstOrDefault() is { } frame)
        {
            frame.SizeChanged += (_, e) => ShRibbonLayout(e.NewSize.Height > 70);
        }
        ShRibbonLayout(_classicRibbon ?? SettingOn("classicRibbon"));
        return ribbon;
    }

    private MenuFlyout ShFileMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
        }
        Add("Nuovo (Ctrl+N)", "\uE8A5", ShNew);
        Add("Apri (Ctrl+O)", "\uE8E5", ShOpen);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Salva (Ctrl+S)", "\uE74E", () => ShSave(false));
        Add("Salva con nome (F12)", "\uE792", () => ShSave(true));
        Add("Esporta in PDF", "\uEA90", ShExportPdf);
        return menu;
    }

    /// <summary>The usual rules of Formattazione condizionale, on the selection.</summary>
    private MenuFlyout ShConditionalMenu()
    {
        JsonObject Rule(JsonObject rule) => new() { ["rule"] = rule };
        return ShMenu(
            ("Scala a due colori", "home.conditionalFormat", Rule(new JsonObject { ["type"] = "colorScale" })),
            ("Barre dei dati", "home.conditionalFormat", Rule(new JsonObject { ["type"] = "dataBar" })),
            ("Set di icone", "home.conditionalFormat", Rule(new JsonObject { ["type"] = "iconSet" })),
            ("Valori duplicati", "home.conditionalFormat", Rule(new JsonObject { ["type"] = "duplicate" })),
            ("Primi 10", "home.conditionalFormat", Rule(new JsonObject { ["type"] = "top10", ["rank"] = 10 })),
            ("Sopra la media", "home.conditionalFormat", Rule(new JsonObject { ["type"] = "aboveAverage" })),
            ("Cancella le regole", "home.clearRules", null));
    }

    private async Task ShLink()
    {
        var target = new TextBox { Header = "Indirizzo o cella", PlaceholderText = "https:// oppure Foglio2!A1", Width = 440 };
        var text = new TextBox { Header = "Testo da mostrare (facoltativo)", Width = 440 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(target);
        panel.Children.Add(text);
        if (await new FormPopup(this) { Title = "Inserisci collegamento", Content = panel, PrimaryButtonText = "Inserisci" }.ShowAsync() != ContentDialogResult.Primary) { return; }
        if (target.Text.Trim().Length == 0) { return; }
        var args = new JsonObject { ["target"] = target.Text.Trim() };
        if (text.Text.Trim().Length > 0) { args["text"] = text.Text.Trim(); }
        await ShRun("insert.link", args);
        ShFocusGrid();
    }

    /// <summary>A command whose state is on or off, turned the other way: <paramref name="key"/> in
    /// the state says which it is now (none: the command turns it over itself).</summary>
    private async Task ShRunToggle(string id, string? key = null)
    {
        var parameters = new JsonObject();
        if (key is not null) { parameters["on"] = _shState?[key]?.GetValue<bool>() != true; }
        await ShRun(id, parameters);
        ShFocusGrid();
    }

    private async Task ShRemoveDuplicates()
    {
        if (await ShRun("data.removeDuplicates", new JsonObject { ["header"] = true }) is { } result)
        {
            ShSay("Duplicati rimossi: " + (result["removed"]?.ToString() ?? "fatto"));
        }
        ShFocusGrid();
    }

    /// <summary>A menu whose items each run a command.</summary>
    private MenuFlyout ShMenu(params (string Text, string Command, JsonObject? Params)[] items)
    {
        var menu = new MenuFlyout();
        foreach (var (text, command, parameters) in items)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => { await ShRun(command, parameters?.DeepClone() as JsonObject); ShFocusGrid(); };
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout ShFreezeMenu()
    {
        var menu = new MenuFlyout();
        var here = new MenuFlyoutItem { Text = "Blocca riquadri (sopra e a sinistra della cella)" };
        here.Click += async (_, _) =>
        {
            var at = _shState?["selection"]?["active"]?.ToString() ?? "A1";
            await ShRun("view.freezePanes", new JsonObject { ["cell"] = at });
            ShFocusGrid();
        };
        menu.Items.Add(here);
        foreach (var (text, id) in new[] { ("Blocca la riga superiore", "view.freezeTopRow"), ("Blocca la prima colonna", "view.freezeFirstColumn"), ("Sblocca riquadri", "view.unfreezePanes") })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => { await ShRun(id); ShFocusGrid(); };
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>Somma automatica: Σ, and the other totals in its menu.</summary>
    private FrameworkElement ShAutoSum()
    {
        var menu = new MenuFlyout();
        foreach (var (text, function) in new[] { ("Somma", "SUM"), ("Media", "AVERAGE"), ("Conta numeri", "COUNT"), ("Massimo", "MAX"), ("Minimo", "MIN") })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => { await ShRun("formulas.autoSum", new JsonObject { ["function"] = function }); ShFocusGrid(); };
            menu.Items.Add(item);
        }
        var face = new StackPanel { Spacing = 4 };
        face.Children.Add(new TextBlock { Text = "Σ", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, LineHeight = 24 });
        face.Children.Add(new TextBlock { Text = "Somma automatica", Style = RibbonStyle("RibbonLabel") });
        var b = new DropDownButton { Style = RibbonStyle("RibbonDrop"), Content = face, Flyout = menu };
        ToolTipService.SetToolTip(b, "Somma automatica: il totale delle celle sopra o a sinistra");
        return b;
    }

    /// <summary>Trova: a box in a flyout, each Invio the next cell that matches.</summary>
    private FrameworkElement ShFind()
    {
        var box = new TextBox { PlaceholderText = "Cosa cerchi", Width = 220 };
        var next = new Button { Content = "Trova successivo", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"] };
        async Task Find()
        {
            if (box.Text.Length == 0) { return; }
            if (await ShRun("edit.find", new JsonObject { ["what"] = box.Text, ["within"] = "workbook" }) is null) { return; }
            ShSay("");
        }
        next.Click += async (_, _) => await Find();
        box.KeyDown += async (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; await Find(); } };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(box);
        panel.Children.Add(next);
        var face = new StackPanel { Spacing = 4 };
        face.Children.Add(new FontIcon { Glyph = "", FontSize = 24 });
        face.Children.Add(new TextBlock { Text = "Trova", Style = RibbonStyle("RibbonLabel") });
        var b = new DropDownButton { Style = RibbonStyle("RibbonDrop"), Content = face, Flyout = new Flyout { Content = panel } };
        ToolTipService.SetToolTip(b, "Trova un testo o un numero nella cartella");
        return b;
    }

    // ---- Font ----

    private FrameworkElement ShFontGroup()
    {
        _shFontBox = new ComboBox { IsEditable = true, Width = 150, ItemsSource = ShFonts };
        ToolTipService.SetToolTip(_shFontBox, "Tipo di carattere");
        _shFontBox.SelectionChanged += async (_, _) =>
        {
            if (_shShowing || _shFontBox.SelectedItem is not string name) { return; }
            await ShRun("home.fontName", new JsonObject { ["name"] = name });
            ShFocusGrid();
        };
        _shFontBox.TextSubmitted += async (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Text)) { return; }
            e.Handled = true;
            await ShRun("home.fontName", new JsonObject { ["name"] = e.Text.Trim() });
            ShFocusGrid();
        };
        _shSizeBox = new ComboBox { IsEditable = true, Width = 72, ItemsSource = ShSizes.Select(s => s.ToString(Italian)).ToList() };
        ToolTipService.SetToolTip(_shSizeBox, "Dimensione del carattere");
        _shSizeBox.SelectionChanged += async (_, _) =>
        {
            if (_shShowing || _shSizeBox.SelectedItem is not string text || !double.TryParse(text, System.Globalization.NumberStyles.Number, Italian, out var size)) { return; }
            await ShRun("home.fontSize", new JsonObject { ["size"] = size });
            ShFocusGrid();
        };
        _shSizeBox.TextSubmitted += async (_, e) =>
        {
            e.Handled = true;
            if (!double.TryParse(e.Text, System.Globalization.NumberStyles.Number, Italian, out var size) || size < 1 || size > 409) { ShShowRibbon(); return; }
            await ShRun("home.fontSize", new JsonObject { ["size"] = size });
            ShFocusGrid();
        };

        // G, C, S: as Italian writes them (grassetto, corsivo, sottolineato).
        _shBold = ShToggle(new TextBlock { Text = "G", FontWeight = FontWeights.Bold }, "Grassetto (Ctrl+B)", "home.bold");
        _shItalic = ShToggle(new TextBlock { Text = "C", FontStyle = Windows.UI.Text.FontStyle.Italic, FontFamily = new FontFamily("Georgia") }, "Corsivo (Ctrl+I)", "home.italic");
        _shUnderline = ShToggle(new TextBlock { Text = "S", TextDecorations = Windows.UI.Text.TextDecorations.Underline }, "Sottolineato (Ctrl+U)", "home.underline");
        _shStrike = ShToggle(new TextBlock { Text = "abc", FontSize = 12, TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough }, "Barrato", "home.strikethrough");
        var fontColor = ShColorButton("", "Colore del carattere", "home.fontColor", "Automatico", "auto");
        var fillColor = ShColorButton("", "Colore di riempimento", "home.fillColor", "Nessun riempimento", "none");
        var borders = new DropDownButton { Content = new FontIcon { Glyph = "", FontSize = 16 }, Height = 28, Padding = new Thickness(6, 0, 6, 0), Flyout = ShBordersMenu() };
        ShNameTool(borders, "Bordi");

        return ShTwoRows(
            [_shFontBox, _shSizeBox],
            [_shBold, _shItalic, _shUnderline, _shStrike, borders, fillColor, fontColor]);
    }

    private MenuFlyout ShBordersMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (text, preset) in new[]
        {
            ("Bordo inferiore", "bottom"), ("Bordo superiore", "top"), ("Bordo sinistro", "left"), ("Bordo destro", "right"),
            ("Tutti i bordi", "all"), ("Bordi esterni", "outside"), ("Bordo esterno spesso", "thickOutside"),
            ("Doppio bordo inferiore", "doubleBottom"), ("Nessun bordo", "none"),
        })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => { await ShRun("home.borders", new JsonObject { ["preset"] = preset }); ShFocusGrid(); };
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>The colours offered: the standard ones, then lighter tints and greys.</summary>
    private static readonly string[] ShPalette =
    [
        "#C00000", "#FF0000", "#FFC000", "#FFFF00", "#92D050", "#00B050", "#00B0F0", "#0070C0", "#002060", "#7030A0",
        "#F8CBAD", "#FCE4D6", "#FFF2CC", "#FFFFCC", "#E2EFDA", "#C6EFCE", "#DDEBF7", "#BDD7EE", "#D9D2E9", "#E4DFEC",
        "#FFFFFF", "#F2F2F2", "#D9D9D9", "#BFBFBF", "#A6A6A6", "#808080", "#595959", "#404040", "#262626", "#000000",
    ];

    /// <summary>A colour tool: a swatch picked from its flyout sets it on the selection.</summary>
    private DropDownButton ShColorButton(string glyph, string tip, string command, string noneText, string noneValue)
    {
        var flyout = new Flyout();
        var panel = new StackPanel { Spacing = 8 };
        var none = new Button { Content = noneText, HorizontalAlignment = HorizontalAlignment.Stretch };
        none.Click += async (_, _) => { flyout.Hide(); await ShRun(command, new JsonObject { ["color"] = noneValue }); ShFocusGrid(); };
        panel.Children.Add(none);
        var swatches = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 10, ItemWidth = 24, ItemHeight = 24 };
        foreach (var hex in ShPalette)
        {
            var swatch = new Button
            {
                Width = 20,
                Height = 20,
                Padding = new Thickness(0),
                Margin = new Thickness(2),
                MinWidth = 0,
                MinHeight = 0,
                CornerRadius = new CornerRadius(2),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xA0, 0xA0, 0xA0)),
                Background = new SolidColorBrush(ShColor(hex) ?? Microsoft.UI.Colors.White),
            };
            ToolTipService.SetToolTip(swatch, hex);
            swatch.Click += async (_, _) => { flyout.Hide(); await ShRun(command, new JsonObject { ["color"] = hex }); ShFocusGrid(); };
            swatches.Children.Add(swatch);
        }
        panel.Children.Add(swatches);
        flyout.Content = panel;
        var b = new DropDownButton { Content = new FontIcon { Glyph = glyph, FontSize = 16 }, Height = 28, Padding = new Thickness(6, 0, 6, 0), Flyout = flyout };
        ShNameTool(b, tip);
        return b;
    }

    // ---- Alignment ----

    private FrameworkElement ShAlignGroup()
    {
        Func<Task> Cmd(string id) => async () => { await ShRun(id); ShFocusGrid(); };
        _shAlignLeft = ShToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Allinea a sinistra", "home.alignLeft");
        _shAlignCenter = ShToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Al centro", "home.alignCenter");
        _shAlignRight = ShToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Allinea a destra", "home.alignRight");
        _shWrap = ShToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Testo a capo", "home.wrapText");
        var merge = new DropDownButton { Content = new FontIcon { Glyph = "", FontSize = 16 }, Height = 28, Padding = new Thickness(6, 0, 6, 0), Flyout = ShMenu(
            ("Unisci e centra", "home.mergeCenter", null),
            ("Unisci celle", "home.mergeCells", null),
            ("Separa celle", "home.unmergeCells", null)) };
        ShNameTool(merge, "Unisci e centra");
        return ShTwoRows(
            [ShIcon("", "Allinea in alto", Cmd("home.alignTop")), ShIcon("", "Allinea al centro (in verticale)", Cmd("home.alignMiddle")), ShIcon("", "Allinea in basso", Cmd("home.alignBottom")), _shWrap],
            [_shAlignLeft, _shAlignCenter, _shAlignRight, merge]);
    }

    // ---- Numbers ----

    private FrameworkElement ShNumberGroup()
    {
        Func<Task> Cmd(string id, JsonObject? p = null) => async () => { await ShRun(id, p?.DeepClone() as JsonObject); ShFocusGrid(); };
        _shFormatBox = new ComboBox { Width = 150, ItemsSource = ShFormats.Select(f => f.Name).ToList() };
        ToolTipService.SetToolTip(_shFormatBox, "Formato dei numeri");
        _shFormatBox.SelectionChanged += async (_, _) =>
        {
            if (_shShowing || _shFormatBox.SelectedIndex < 0 || _shFormatBox.SelectedIndex >= ShFormats.Length) { return; }
            var (_, command, key, value) = ShFormats[_shFormatBox.SelectedIndex];
            await ShRun(command, new JsonObject { [key] = value });
            ShFocusGrid();
        };
        return ShTwoRows(
            [_shFormatBox],
            [
                ShTextIcon("€", "Formato contabilità in euro", Cmd("home.accounting", new JsonObject { ["symbol"] = "€" })),
                ShTextIcon("%", "Stile percentuale", Cmd("home.percent")),
                ShTextIcon("000", "Separatore delle migliaia", Cmd("home.comma")),
                ShTextIcon("+,0", "Aumenta i decimali", Cmd("home.increaseDecimal")),
                ShTextIcon("-,0", "Diminuisci i decimali", Cmd("home.decreaseDecimal")),
            ]);
    }

    /// <summary>The name of the format code, as the box lists it (empty when it's none of them).</summary>
    private static int ShFormatIndex(string code) => code switch
    {
        "General" => 0,
        "#,##0.00" or "0.00" => 1,
        _ when code.Contains('€') && code.Contains('_') => 3,
        _ when code.Contains('€') => 2,
        _ when code.Contains('%') => 6,
        _ when code.Contains("?/") => 7,
        _ when code.Contains("E+", StringComparison.OrdinalIgnoreCase) => 8,
        "@" => 9,
        _ when code.Contains('h') && !code.Contains('d') && !code.Contains('y') => 5,
        _ when code.Contains('d') || code.Contains('y') => 4,
        _ => -1,
    };

    // ---- What the ribbon shows ----

    /// <summary>The ribbon filled in from the formatting at the active cell.</summary>
    private void ShShowRibbon()
    {
        var format = _shState?["format"];
        if (format is null) { return; }
        _shShowing = true;
        try
        {
            if (_shBold is not null) { _shBold.IsChecked = format["bold"]?.GetValue<bool>() == true; }
            if (_shItalic is not null) { _shItalic.IsChecked = format["italic"]?.GetValue<bool>() == true; }
            if (_shUnderline is not null) { _shUnderline.IsChecked = format["underline"]?.GetValue<bool>() == true; }
            if (_shStrike is not null) { _shStrike.IsChecked = format["strike"]?.GetValue<bool>() == true; }
            if (_shWrap is not null) { _shWrap.IsChecked = format["wrap"]?.GetValue<bool>() == true; }
            var align = format["align"]?.ToString();
            if (_shAlignLeft is not null) { _shAlignLeft.IsChecked = align == "left"; }
            if (_shAlignCenter is not null) { _shAlignCenter.IsChecked = align == "center"; }
            if (_shAlignRight is not null) { _shAlignRight.IsChecked = align == "right"; }
            if (_shFontBox is not null && _shFontBox.FocusState == FocusState.Unfocused)
            {
                var font = format["font"]?.ToString() ?? "";
                _shFontBox.SelectedItem = ShFonts.Contains(font) ? font : null;
                _shFontBox.Text = font;
            }
            if (_shSizeBox is not null && _shSizeBox.FocusState == FocusState.Unfocused)
            {
                var size = (format["size"]?.GetValue<double>() ?? 11).ToString(Italian);
                _shSizeBox.SelectedItem = (_shSizeBox.ItemsSource as List<string>)?.Contains(size) == true ? size : null;
                _shSizeBox.Text = size;
            }
            if (_shFormatBox is not null) { _shFormatBox.SelectedIndex = ShFormatIndex(format["numFmt"]?.ToString() ?? "General"); }
        }
        finally
        {
            _shShowing = false;
        }
    }

    // ---- Tools ----

    /// <summary>A tool with its icon alone, its name in the tooltip.</summary>
    private Button ShIcon(string glyph, string tip, Func<Task> act)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 16 }, Style = ShIconStyle() };
        ShNameTool(b, tip);
        b.Click += async (_, _) => await act();
        return b;
    }

    /// <summary>A tool with a few characters for its face (€, %, 000).</summary>
    private Button ShTextIcon(string text, string tip, Func<Task> act)
    {
        var b = new Button { Content = new TextBlock { Text = text, FontSize = 13 }, Style = ShIconStyle() };
        b.MinWidth = 32;
        b.Width = double.NaN;
        b.Padding = new Thickness(4, 0, 4, 0);
        ShNameTool(b, tip);
        b.Click += async (_, _) => await act();
        return b;
    }

    /// <summary>A tool that shows whether it's on at the active cell (bold, italic…).</summary>
    private ToggleButton ShToggle(UIElement face, string tip, string command)
    {
        var b = new ToggleButton
        {
            Content = face,
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
        };
        ShNameTool(b, tip);
        // Click, not Checked: filling the ribbon in from the engine sets IsChecked and runs nothing.
        b.Click += async (_, _) => { await ShRun(command); ShFocusGrid(); };
        return b;
    }

    private static void ShNameTool(Control b, string tip)
    {
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
    }

    private static Style ShIconStyle()
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 32.0));
        style.Setters.Add(new Setter(FrameworkElement.HeightProperty, 28.0));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Microsoft.UI.Colors.Transparent)));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        return style;
    }

    /// <summary>Two rows of tools: one over the other in the extended ribbon, one row when compact.</summary>
    private StackPanel ShTwoRows(UIElement[] first, UIElement[] second)
    {
        var outer = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var items in new[] { first, second })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            foreach (var item in items) { row.Children.Add(item); }
            outer.Children.Add(row);
        }
        _shTwoRows.Add(outer);
        return outer;
    }

    /// <summary>The two-row groups laid out for the ribbon's size.</summary>
    private void ShRibbonLayout(bool extended)
    {
        foreach (var group in _shTwoRows)
        {
            group.Orientation = extended ? Orientation.Vertical : Orientation.Horizontal;
            group.Spacing = extended ? 4 : 2;
        }
    }
}
