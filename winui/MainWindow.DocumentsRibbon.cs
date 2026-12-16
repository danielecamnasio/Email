using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Documenti's ribbon: Home (file, clipboard, font, paragraph, styles), Inserisci (pages,
/// tables, pictures, page numbers) and Layout (margins, orientation, size). The font tools show
/// what the text is where the caret or the selection is.
/// </summary>
public sealed partial class MainWindow
{
    private ComboBox? _docFontBox;
    private ComboBox? _docSizeBox;
    private ToggleButton? _docBold;
    private ToggleButton? _docItalic;
    private ToggleButton? _docUnderline;
    private ToggleButton? _docStrike;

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
        return ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("File", new[]
                {
                    new RibbonItem("Nuovo", "", DocNew, Tip: "Nuovo documento (Ctrl+N)"),
                    new RibbonItem("Apri", "", DocOpen, Tip: "Apri un documento (Ctrl+O)"),
                    new RibbonItem("Salva", "", async () => { await DocSave(false); }, Small: true, Tip: "Salva (Ctrl+S)"),
                    new RibbonItem("Salva con nome", "", async () => { await DocSave(true); }, Small: true, Tip: "Salva con nome (F12)"),
                    new RibbonItem("Esporta in PDF", "", DocExportPdf, Small: true, Tip: "Esporta in PDF (Ctrl+P)"),
                }),
                ("Appunti", new[]
                {
                    new RibbonItem("Incolla", "", DocPaste, Tip: "Incolla (Ctrl+V)"),
                    new RibbonItem("Taglia", "", () => DocCopy(true), Small: true, Tip: "Taglia (Ctrl+X)"),
                    new RibbonItem("Copia", "", () => DocCopy(false), Small: true, Tip: "Copia (Ctrl+C)"),
                    new RibbonItem("Annulla", "", Cmd("edit.undo"), Small: true, Tip: "Annulla (Ctrl+Z)"),
                    new RibbonItem("Ripeti", "", Cmd("edit.redo"), Small: true, Tip: "Ripeti (Ctrl+Y)"),
                }),
                ("Carattere", new[] { new RibbonItem("", "", Custom: DocFontGroup()) }),
                ("Paragrafo", new[]
                {
                    new RibbonItem("Elenco puntato", "", Cmd("para.bullets"), Small: true),
                    new RibbonItem("Elenco numerato", "", Cmd("para.numbering"), Small: true),
                    new RibbonItem("Aumenta rientro", "", Cmd("para.indent"), Small: true),
                    new RibbonItem("Riduci rientro", "", Cmd("para.outdent"), Small: true),
                    new RibbonItem("A sinistra", "", Cmd("para.alignLeft"), Small: true, Tip: "Allinea a sinistra (Ctrl+L)"),
                    new RibbonItem("Al centro", "", Cmd("para.alignCenter"), Small: true, Tip: "Centra (Ctrl+E)"),
                    new RibbonItem("A destra", "", Cmd("para.alignRight"), Small: true, Tip: "Allinea a destra (Ctrl+R)"),
                    new RibbonItem("Giustifica", "", Cmd("para.justify"), Small: true, Tip: "Giustifica (Ctrl+J)"),
                    new RibbonItem("", "", Custom: RibbonMenu("Interlinea", "", DocSpacingMenu(), "Interlinea")),
                }),
                ("Stili", new[]
                {
                    new RibbonItem("Normale", "", Cmd("para.normal"), Small: true),
                    new RibbonItem("Titolo 1", "", Cmd("para.heading1"), Small: true),
                    new RibbonItem("Titolo 2", "", Cmd("para.heading2"), Small: true),
                    new RibbonItem("Titolo 3", "", Cmd("para.heading3"), Small: true),
                }),
            }),
            ("Inserisci", new[]
            {
                ("Pagine", new[]
                {
                    new RibbonItem("Interruzione di pagina", "", Cmd("text.pageBreak"), Tip: "Interruzione di pagina (Ctrl+Invio)"),
                    new RibbonItem("Pagina vuota", "", Cmd("insert.blankPage"), Small: true),
                }),
                ("Tabelle", new[] { new RibbonItem("", "", Custom: RibbonMenu("Tabella", "", DocTableMenu(), "Inserisci una tabella")) }),
                ("Illustrazioni", new[] { new RibbonItem("Immagine", "", DocPicture, Tip: "Inserisci un'immagine da un file") }),
                ("Intestazione e piè di pagina", new[]
                {
                    new RibbonItem("Numero di pagina", "", Cmd("insert.pageNumber", new JsonObject { ["position"] = "bottom", ["align"] = "center" }), Tip: "Numeri di pagina in fondo, al centro"),
                }),
                ("Simboli", new[]
                {
                    new RibbonItem("Linea orizzontale", "", Cmd("insert.horizontalLine"), Small: true),
                    new RibbonItem("Trattino lungo", "", Cmd("text.emDash"), Small: true),
                }),
            }),
            ("Layout", new[]
            {
                ("Imposta pagina", new[]
                {
                    new RibbonItem("", "", Custom: RibbonMenu("Margini", "", DocMarginsMenu(), "Margini della pagina")),
                    new RibbonItem("Verticale", "", Cmd("layout.orientation", new JsonObject { ["value"] = "portrait" }), Small: true, Tip: "Pagine in verticale"),
                    new RibbonItem("Orizzontale", "", Cmd("layout.orientation", new JsonObject { ["value"] = "landscape" }), Small: true, Tip: "Pagine in orizzontale"),
                    new RibbonItem("", "", Custom: RibbonMenu("Dimensioni", "", DocSizeMenu(), "Formato della carta")),
                }),
                ("Visualizza", new[]
                {
                    new RibbonItem("Larghezza pagina", "", DocZoomFitWidth, Small: true),
                    new RibbonItem("100%", "", () => DocZoomTo(100), Small: true),
                }),
            }),
        });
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
        _docItalic = DocToggle(new TextBlock { Text = "C", FontStyle = Windows.UI.Text.FontStyle.Italic }, "Corsivo (Ctrl+I)", "format.italic");
        _docUnderline = DocToggle(new TextBlock { Text = "S", TextDecorations = Windows.UI.Text.TextDecorations.Underline }, "Sottolineato (Ctrl+U)", "format.underline");
        _docStrike = DocToggle(new TextBlock { Text = "abc", TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough }, "Barrato", "format.strikethrough");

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
        foreach (var b in new Control[] { _docFontBox, _docSizeBox, _docBold, _docItalic, _docUnderline, _docStrike, color, highlight }) { all.Children.Add(b); }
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
        if (_docStrike is not null) { _docStrike.IsChecked = On("strike"); }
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
