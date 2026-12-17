using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Documenti's ribbon: Home, Inserisci, Layout, Riferimenti, Revisione and Visualizza, with like
/// commands gathered under one menu so it stays short (and, compact, the small ones show their
/// icon alone). The font tools show what the text is where the caret or the selection is.
/// </summary>
public sealed partial class MainWindow
{
    private ComboBox? _docFontBox;
    private ComboBox? _docSizeBox;
    private ToggleButton? _docBold;
    private ToggleButton? _docItalic;
    private ToggleButton? _docUnderline;

    private static readonly double[] DocSizes = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 26, 28, 36, 48, 72];

    /// <summary>Text colours, by their names here and the engine's values (RRGGBB).</summary>
    private static readonly (string Name, string Value)[] DocColors =
    [
        ("Automatico", "auto"), ("Nero", "000000"), ("Grigio", "7F7F7F"), ("Rosso", "C00000"), ("Arancione", "ED7D31"),
        ("Giallo", "FFC000"), ("Verde", "3E951C"), ("Blu", "1A4FC4"), ("Viola", "7438DC"),
    ];

    /// <summary>Highlight colours, by their names here and the engine's.</summary>
    private static readonly (string Name, string Value, string Swatch)[] DocHighlights =
    [
        ("Giallo", "yellow", "#FFFF00"), ("Verde brillante", "brightGreen", "#00FF00"), ("Turchese", "turquoise", "#00FFFF"),
        ("Rosa", "pink", "#FF00FF"), ("Rosso", "red", "#FF0000"), ("Grigio", "gray25", "#C0C0C0"), ("Nessuna", "none", ""),
    ];

    private FrameworkElement BuildDocumentsRibbon()
    {
        Func<Task> Cmd(string id, JsonObject? p = null) => async () => { await DocRun(id, p); };
        RibbonItem Menu(string label, string glyph, MenuFlyout menu, string? tip = null) => new("", "", Small: true, Custom: RibbonSmallMenu(label, glyph, menu, tip));
        RibbonItem BigMenu(string label, string glyph, MenuFlyout menu, string? tip = null) => new("", "", Custom: RibbonMenu(label, glyph, menu, tip));
        return ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("File", new[] { BigMenu("File", "\uE8A5", DocFileMenu(), "Nuovo, apri, salva, esporta") }),
                ("Appunti", new[]
                {
                    new RibbonItem("Incolla", "\uE77F", DocPaste, Tip: "Incolla (Ctrl+V)"),
                    new RibbonItem("Taglia", "\uE8C6", () => DocCopy(true), Small: true, Tip: "Taglia (Ctrl+X)"),
                    new RibbonItem("Copia", "\uE8C8", () => DocCopy(false), Small: true, Tip: "Copia (Ctrl+C)"),
                    Menu("Annulla", "\uE7A7", DocMenu(new[] { ("Annulla", "edit.undo", (JsonObject?)null), ("Ripeti", "edit.redo", null) }), "Annulla (Ctrl+Z) e Ripeti (Ctrl+Y)"),
                }),
                ("Carattere", new[] { new RibbonItem("", "", Custom: DocFontGroup()) }),
                ("Paragrafo", new[]
                {
                    Menu("Elenchi", "\uE8FD", DocMenu(new[] { ("Elenco puntato", "para.bullets", (JsonObject?)null), ("Elenco numerato", "para.numbering", null), ("Elenco a più livelli", "para.multilevel", null) })),
                    Menu("Allinea", "\uE8E4", DocMenu(new[] { ("A sinistra (Ctrl+L)", "para.alignLeft", (JsonObject?)null), ("Al centro (Ctrl+E)", "para.alignCenter", null), ("A destra (Ctrl+R)", "para.alignRight", null), ("Giustificato (Ctrl+J)", "para.justify", null) })),
                    Menu("Rientro", "\uE8E4", DocMenu(new[] { ("Aumenta rientro", "para.indent", (JsonObject?)null), ("Riduci rientro", "para.outdent", null) })),
                    Menu("Interlinea", "\uE9E9", DocSpacingMenu()),
                    new RibbonItem("Segni ¶", "\uE8F4", Cmd("view.marks"), Small: true, Tip: "Mostra o nascondi i segni di paragrafo e gli spazi"),
                }),
                ("Stili", new[] { BigMenu("Stili", "\uE8D2", DocStylesMenu(), "Stile del paragrafo") }),
                ("Modifica", new[]
                {
                    new RibbonItem("Trova", "\uE721", () => DocShowFind(false), Small: true, Tip: "Trova (Ctrl+F)"),
                    new RibbonItem("Sostituisci", "\uE8EE", () => DocShowFind(true), Small: true, Tip: "Sostituisci (Ctrl+H)"),
                    new RibbonItem("Seleziona tutto", "\uE8B3", Cmd("select.all"), Small: true, Tip: "Seleziona tutto (Ctrl+A)"),
                }),
            }),
            ("Inserisci", new[]
            {
                ("Pagine", new[] { BigMenu("Pagine", "\uE7C3", DocMenu(new[] { ("Interruzione di pagina (Ctrl+Invio)", "text.pageBreak", (JsonObject?)null), ("Pagina vuota", "insert.blankPage", null) })) }),
                ("Tabelle", new[]
                {
                    BigMenu("Tabella", "\uF0E2", DocTableMenu(), "Inserisci una tabella"),
                    Menu("Righe e colonne", "\uE8A9", DocMenu(new[]
                    {
                        ("Inserisci riga sopra", "table.insertRowAbove", (JsonObject?)null),
                        ("Inserisci riga sotto", "table.insertRowBelow", null),
                        ("Inserisci colonna a sinistra", "table.insertColumnLeft", null),
                        ("Inserisci colonna a destra", "table.insertColumnRight", null),
                        ("Elimina riga", "table.deleteRow", null),
                        ("Elimina colonna", "table.deleteColumn", null),
                        ("Elimina tabella", "table.deleteTable", null),
                    }), "Nella tabella dove c'è il cursore"),
                    Menu("Celle", "\uE8A9", DocMenu(new[]
                    {
                        ("Unisci celle", "table.merge", (JsonObject?)null),
                        ("Distribuisci colonne", "table.distributeColumns", null),
                        ("Distribuisci righe", "table.distributeRows", null),
                        ("Adatta al contenuto", "table.autofit", (JsonObject?)new JsonObject { ["mode"] = "contents" }),
                        ("Ripeti la prima riga su ogni pagina", "table.repeatHeader", null),
                    })),
                }),
                ("Collegamenti", new[] { new RibbonItem("Collegamento", "\uE71B", DocLink, Small: true, Tip: "Collegamento a una pagina web (Ctrl+K)") }),
                ("Illustrazioni", new[] { new RibbonItem("Immagine", "\uEB9F", DocPicture, Tip: "Inserisci un'immagine da un file") }),
                ("Intestazione e piè di pagina", new[]
                {
                    Menu("Intestazione", "\uE70B", DocHeaderMenu(true)),
                    Menu("Piè di pagina", "\uE70B", DocHeaderMenu(false)),
                    Menu("Numeri di pagina", "\uE8EF", DocMenu(new[]
                    {
                        ("In fondo, al centro", "insert.pageNumber", (JsonObject?)new JsonObject { ["position"] = "bottom", ["align"] = "center" }),
                        ("In fondo, a destra", "insert.pageNumber", new JsonObject { ["position"] = "bottom", ["align"] = "right" }),
                        ("In alto, a destra", "insert.pageNumber", new JsonObject { ["position"] = "top", ["align"] = "right" }),
                    })),
                }),
                ("Testo", new[]
                {
                    Menu("Data e ora", "\uE787", DocMenu(new[]
                    {
                        ("Data (gg/mm/aaaa)", "insert.dateTime", (JsonObject?)new JsonObject { ["format"] = "dd/MM/yyyy" }),
                        ("Data e ora", "insert.dateTime", new JsonObject { ["format"] = "dd/MM/yyyy HH:mm" }),
                        ("Ora", "insert.dateTime", new JsonObject { ["format"] = "HH:mm" }),
                    })),
                    Menu("Simboli", "\uE8D2", DocSymbolsMenu()),
                    new RibbonItem("Linea orizzontale", "\uE738", Cmd("insert.horizontalLine"), Small: true),
                }),
            }),
            ("Layout", new[]
            {
                ("Imposta pagina", new[]
                {
                    BigMenu("Margini", "\uE7FB", DocMarginsMenu(), "Margini della pagina"),
                    Menu("Orientamento", "\uE7F4", DocMenu(new[] { ("Verticale", "layout.orientation", (JsonObject?)new JsonObject { ["value"] = "portrait" }), ("Orizzontale", "layout.orientation", new JsonObject { ["value"] = "landscape" }) })),
                    Menu("Dimensioni", "\uE7C3", DocSizeMenu(), "Formato della carta"),
                    Menu("Colonne", "\uE8A9", DocMenu(new[] { ("Una", "layout.columns", (JsonObject?)new JsonObject { ["count"] = 1 }), ("Due", "layout.columns", new JsonObject { ["count"] = 2 }), ("Tre", "layout.columns", new JsonObject { ["count"] = 3 }), ("Più stretta a sinistra", "layout.columns", new JsonObject { ["count"] = 2, ["preset"] = "left" }), ("Più stretta a destra", "layout.columns", new JsonObject { ["count"] = 2, ["preset"] = "right" }) })),
                    Menu("Interruzioni", "\uE7C3", DocMenu(new[]
                    {
                        ("Pagina", "layout.break", (JsonObject?)new JsonObject { ["kind"] = "page" }),
                        ("Colonna", "layout.break", new JsonObject { ["kind"] = "column" }),
                        ("Sezione: pagina successiva", "layout.break", new JsonObject { ["kind"] = "nextPage" }),
                        ("Sezione: continua", "layout.break", new JsonObject { ["kind"] = "continuous" }),
                    })),
                }),
            }),
            ("Riferimenti", new[]
            {
                ("Sommario", new[] { BigMenu("Sommario", "\uE8FD", DocMenu(new[] { ("Inserisci il sommario", "references.toc", (JsonObject?)new JsonObject { ["levels"] = 3, ["title"] = "Sommario" }), ("Aggiorna il sommario", "references.updateToc", null), ("Rimuovi il sommario", "references.removeToc", null) }), "Sommario dai titoli del documento") }),
                ("Note", new[]
                {
                    new RibbonItem("Nota a piè di pagina", "\uE8D2", Cmd("references.footnote"), Small: true),
                    new RibbonItem("Nota di chiusura", "\uE8D2", Cmd("references.endnote"), Small: true),
                    new RibbonItem("Nota successiva", "\uE72A", Cmd("references.nextFootnote"), Small: true),
                }),
                ("Campi", new[] { new RibbonItem("Aggiorna campi", "\uE72C", Cmd("references.updateFields"), Small: true, Tip: "Aggiorna numeri di pagina, sommario e date") }),
            }),
            ("Revisione", new[]
            {
                ("Revisioni", new[]
                {
                    new RibbonItem("", "", Custom: DocTrackButton()),
                    Menu("Modifiche", "\uE73E", DocMenu(new[]
                    {
                        ("Accetta", "review.accept", (JsonObject?)null), ("Rifiuta", "review.reject", null),
                        ("Successiva", "review.nextChange", null), ("Precedente", "review.previousChange", null),
                        ("Accetta tutte", "review.acceptAll", null), ("Rifiuta tutte", "review.rejectAll", null),
                    })),
                }),
                ("Commenti", new[]
                {
                    new RibbonItem("Nuovo commento", "\uE90A", DocNewComment, Small: true),
                    new RibbonItem("Commenti", "\uE8BD", DocToggleComments, Small: true, Tip: "Mostra o nascondi i commenti"),
                }),
                ("Strumenti", new[] { new RibbonItem("Conteggio parole", "\uE8EF", DocWordCount, Small: true) }),
            }),
            ("Visualizza", new[]
            {
                ("Mostra", new[]
                {
                    new RibbonItem("Riquadro di spostamento", "\uE8A0", DocToggleNavigation, Small: true, Tip: "I titoli del documento, per andarci con un clic"),
                    new RibbonItem("Segni ¶", "\uE8F4", Cmd("view.marks"), Small: true),
                }),
                ("Zoom", new[]
                {
                    Menu("Zoom", "\uE71E", DocZoomMenu()),
                    new RibbonItem("Larghezza pagina", "\uE9A6", DocZoomFitWidth, Small: true),
                    new RibbonItem("Due pagine", "\uE8A9", DocToggleTwoPages, Small: true),
                }),
            }),
        }, iconsWhenCompact: true);
    }

    private async Task DocLink()
    {
        var url = new TextBox { Header = "Indirizzo", PlaceholderText = "https://", Width = 440 };
        var text = new TextBox { Header = "Testo da mostrare (facoltativo)", Width = 440 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(url);
        panel.Children.Add(text);
        if (await new FormPopup(this) { Title = "Inserisci collegamento", Content = panel, PrimaryButtonText = "Inserisci" }.ShowAsync() != ContentDialogResult.Primary) { return; }
        var address = url.Text.Trim();
        if (address.Length == 0) { return; }
        var args = new JsonObject { ["url"] = address };
        if (text.Text.Trim().Length > 0) { args["text"] = text.Text.Trim(); }
        await DocRun("insert.link", args);
    }

    private MenuFlyout DocFileMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
        }
        Add("Nuovo (Ctrl+N)", "\uE8A5", DocNew);
        Add("Apri (Ctrl+O)", "\uE8E5", DocOpen);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Salva (Ctrl+S)", "\uE74E", async () => { await DocSave(false); });
        Add("Salva con nome (F12)", "\uE792", async () => { await DocSave(true); });
        Add("Esporta in PDF", "\uEA90", DocExportPdf);
        Add("Stampa (Ctrl+P)", "\uE749", DocPrint);
        return menu;
    }

    private MenuFlyout DocStylesMenu() => DocMenu(new[]
    {
        ("Normale", "para.normal", (JsonObject?)null),
        ("Titolo", "para.style", new JsonObject { ["style"] = "Title" }),
        ("Sottotitolo", "para.style", new JsonObject { ["style"] = "Subtitle" }),
        ("Titolo 1", "para.heading1", null),
        ("Titolo 2", "para.heading2", null),
        ("Titolo 3", "para.heading3", null),
        ("Citazione", "para.style", new JsonObject { ["style"] = "Quote" }),
    });

    private MenuFlyout DocHeaderMenu(bool header)
    {
        var menu = new MenuFlyout();
        var edit = new MenuFlyoutItem { Text = header ? "Modifica l'intestazione" : "Modifica il piè di pagina" };
        edit.Click += async (_, _) => await DocRun(header ? "insert.editHeader" : "insert.editFooter", new JsonObject { ["page"] = (_docView?["caret"]?["page"]?.GetValue<int>() ?? 0) });
        var close = new MenuFlyoutItem { Text = "Torna al testo" };
        close.Click += async (_, _) => await DocRun("insert.closeHeader");
        var remove = new MenuFlyoutItem { Text = header ? "Rimuovi l'intestazione" : "Rimuovi il piè di pagina" };
        remove.Click += async (_, _) => await DocRun(header ? "insert.removeHeader" : "insert.removeFooter");
        menu.Items.Add(edit);
        menu.Items.Add(close);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(remove);
        return menu;
    }

    private MenuFlyout DocSymbolsMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (text, sym) in new[] { ("— Lineetta", "—"), ("– Trattino medio", "–"), ("… Puntini", "…"), ("« » Virgolette", "«»"), ("© Copyright", "©"), ("® Registrato", "®"), ("™ Marchio", "™"), ("€ Euro", "€"), ("° Grado", "°"), ("± Più o meno", "±"), ("× Per", "×"), ("→ Freccia", "→") })
        {
            var i = new MenuFlyoutItem { Text = text };
            i.Click += async (_, _) => { if (_docs is not null) { await DocCall(() => _docs.Type(sym)); } };
            menu.Items.Add(i);
        }
        return menu;
    }

    private MenuFlyout DocZoomMenu()
    {
        var menu = new MenuFlyout();
        foreach (var z in new[] { 50, 75, 100, 125, 150, 200 })
        {
            var i = new MenuFlyoutItem { Text = $"{z}%" };
            i.Click += async (_, _) => await DocZoomTo(z);
            menu.Items.Add(i);
        }
        return menu;
    }

    private MenuFlyout DocMenu(IEnumerable<(string Text, string Id, JsonObject? Params)> items)
    {
        var menu = new MenuFlyout();
        foreach (var (text, id, p) in items)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await DocRun(id, p?.DeepClone() as JsonObject);
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout DocTableMenu() => DocMenu(new[] { (2, 2), (3, 3), (4, 3), (5, 4), (6, 5) }
        .Select(t => ($"{t.Item1} righe × {t.Item2} colonne", "insert.table", (JsonObject?)new JsonObject { ["rows"] = t.Item1, ["cols"] = t.Item2 })));

    private MenuFlyout DocMarginsMenu() => DocMenu(new[] { ("Normali", "normal"), ("Strette", "narrow"), ("Moderate", "moderate"), ("Larghe", "wide") }
        .Select(m => (m.Item1, "layout.margins", (JsonObject?)new JsonObject { ["preset"] = m.Item2 })));

    private MenuFlyout DocSizeMenu() => DocMenu(new[] { ("A4", "A4"), ("A5", "A5"), ("A3", "A3"), ("Lettera", "Letter"), ("Legale", "Legal") }
        .Select(m => (m.Item1, "layout.size", (JsonObject?)new JsonObject { ["name"] = m.Item2 })));

    private MenuFlyout DocSpacingMenu() => DocMenu(new[] { 1.0, 1.15, 1.5, 2.0, 2.5, 3.0 }
        .Select(v => (v.ToString(System.Globalization.CultureInfo.CurrentCulture), "para.lineSpacing", (JsonObject?)new JsonObject { ["value"] = v })));

    private StackPanel DocFontGroup()
    {
        _docFontBox = new ComboBox { IsEditable = true, Width = 150, ItemsSource = SlideFonts, PlaceholderText = "Carattere" };
        SlideNameTool(_docFontBox, "Tipo di carattere");
        _docFontBox.TextSubmitted += async (_, e) =>
        {
            if (e.Text.Trim().Length > 0) { await DocRun("format.font", new JsonObject { ["name"] = e.Text.Trim() }); }
        };
        _docFontBox.SelectionChanged += async (_, _) =>
        {
            if (!_docShowing && _docFontBox.SelectedItem is string f) { await DocRun("format.font", new JsonObject { ["name"] = f }); }
        };
        _docSizeBox = new ComboBox { IsEditable = true, Width = 72, ItemsSource = DocSizes.Select(s => s.ToString(System.Globalization.CultureInfo.CurrentCulture)).ToList() };
        SlideNameTool(_docSizeBox, "Dimensione del carattere");
        async Task Size(string text)
        {
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var size) && size >= 1 && size <= 1638)
            {
                await DocRun("format.size", new JsonObject { ["size"] = size });
            }
        }
        _docSizeBox.TextSubmitted += async (_, e) => await Size(e.Text);
        _docSizeBox.SelectionChanged += async (_, _) =>
        {
            if (!_docShowing && _docSizeBox.SelectedItem is string s) { await Size(s); }
        };
        _docBold = DocToggle(new TextBlock { Text = "G", FontWeight = FontWeights.Bold }, "Grassetto (Ctrl+B)", "format.bold");
        _docItalic = DocToggle(new TextBlock { Text = "C", FontStyle = Windows.UI.Text.FontStyle.Italic, FontFamily = new FontFamily("Georgia") }, "Corsivo (Ctrl+I)", "format.italic");
        _docUnderline = DocToggle(new TextBlock { Text = "S", TextDecorations = Windows.UI.Text.TextDecorations.Underline }, "Sottolineato (Ctrl+U)", "format.underline");
        var more = new DropDownButton
        {
            Content = new FontIcon { Glyph = "\uE8D2", FontSize = 16 },
            Flyout = DocMenu(new[]
            {
                ("Barrato", "format.strikethrough", (JsonObject?)null),
                ("Apice", "format.superscript", null),
                ("Pedice", "format.subscript", null),
                ("Maiuscoletto", "format.smallCaps", null),
                ("Tutto maiuscolo", "format.allCaps", null),
                ("Ingrandisci carattere", "format.growFont", null),
                ("Riduci carattere", "format.shrinkFont", null),
                ("Cancella formattazione", "format.clear", null),
            }),
            Height = 28,
            Padding = new Thickness(6, 0, 6, 0),
        };
        SlideNameTool(more, "Altri effetti del carattere");

        var colors = new MenuFlyout();
        foreach (var (name, value) in DocColors)
        {
            var item = new MenuFlyoutItem { Text = name };
            if (value != "auto")
            {
                var c = Microsoft.UI.ColorHelper.FromArgb(255, Convert.ToByte(value[..2], 16), Convert.ToByte(value[2..4], 16), Convert.ToByte(value[4..], 16));
                item.Icon = new FontIcon { Glyph = "", Foreground = new SolidColorBrush(c) };
            }
            item.Click += async (_, _) => await DocRun("format.color", new JsonObject { ["color"] = value });
            colors.Items.Add(item);
        }
        var color = new DropDownButton { Content = new FontIcon { Glyph = "", FontSize = 16 }, Flyout = colors, Height = 28, Padding = new Thickness(6, 0, 6, 0) };
        SlideNameTool(color, "Colore del carattere");

        var marks = new MenuFlyout();
        foreach (var (name, value, swatch) in DocHighlights)
        {
            var item = new MenuFlyoutItem { Text = name };
            if (swatch.Length > 0)
            {
                var c = Microsoft.UI.ColorHelper.FromArgb(255, Convert.ToByte(swatch.Substring(1, 2), 16), Convert.ToByte(swatch.Substring(3, 2), 16), Convert.ToByte(swatch.Substring(5, 2), 16));
                item.Icon = new FontIcon { Glyph = "", Foreground = new SolidColorBrush(c) };
            }
            item.Click += async (_, _) => await DocRun("format.highlight", new JsonObject { ["color"] = value });
            marks.Items.Add(item);
        }
        var highlight = new DropDownButton { Content = new FontIcon { Glyph = "", FontSize = 16 }, Flyout = marks, Height = 28, Padding = new Thickness(6, 0, 6, 0) };
        SlideNameTool(highlight, "Colore evidenziatore testo");

        var all = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in new Control[] { _docFontBox, _docSizeBox, _docBold, _docItalic, _docUnderline, more, color, highlight }) { all.Children.Add(b); }
        return all;
    }

    /// <summary>A tool that shows whether it's on where the caret is (bold, italic…).</summary>
    private ToggleButton DocToggle(UIElement face, string tip, string command)
    {
        var b = new ToggleButton { Content = face, Width = 32, Height = 28, Padding = new Thickness(0), BorderThickness = new Thickness(0) };
        SlideNameTool(b, tip);
        // Click, not Checked: filling the ribbon in from the engine sets IsChecked and runs nothing.
        b.Click += async (_, _) => await DocRun(command);
        return b;
    }

    /// <summary>The font tools as the engine says the text is (with <see cref="_docShowing"/> set).</summary>
    private void DocShowFormat(JsonNode? format)
    {
        if (format is null) { return; }
        bool On(string key) => format[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        if (_docBold is not null) { _docBold.IsChecked = On("bold"); }
        if (_docItalic is not null) { _docItalic.IsChecked = On("italic"); }
        if (_docUnderline is not null) { _docUnderline.IsChecked = On("underline"); }
        if (_docFontBox is not null)
        {
            var font = format["font"] is JsonValue fv && fv.TryGetValue<string>(out var f) ? f : "";
            if (_docFontBox.Text != font) { _docFontBox.SelectedItem = null; _docFontBox.Text = font; }
        }
        if (_docSizeBox is not null)
        {
            var size = format["size"] is JsonValue sv && sv.TryGetValue<double>(out var s) ? s.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
            if (_docSizeBox.Text != size) { _docSizeBox.SelectedItem = null; _docSizeBox.Text = size; }
        }
    }
}
