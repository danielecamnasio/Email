using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Presentazioni's ribbon: Home, Inserisci, Progettazione, Transizioni, Animazioni and
/// Presentazione, like commands gathered under one menu (and, compact, the small ones their icon
/// alone). The font tools show what is on where the caret or the selection is.
/// </summary>
public sealed partial class MainWindow
{
    private ComboBox? _slFontBox;
    private ComboBox? _slSizeBox;
    private ToggleButton? _slBold;
    private ToggleButton? _slItalic;
    private ToggleButton? _slUnderline;
    private Button? _slSelectTool;

    private static readonly string[] SlideFonts =
    [
        "Aptos", "Arial", "Calibri", "Cambria", "Candara", "Consolas", "Constantia", "Corbel", "Georgia",
        "Inter", "Lato", "Montserrat", "Open Sans", "Segoe UI", "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana",
    ];

    private static readonly double[] SlideSizes = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96];

    /// <summary>The slide layouts offered, by their names here and the engine's kinds.</summary>
    private static readonly (string Name, string Kind)[] SlideLayouts =
    [
        ("Diapositiva titolo", "title"),
        ("Titolo e contenuto", "titleAndContent"),
        ("Intestazione sezione", "sectionHeader"),
        ("Due contenuti", "twoContent"),
        ("Confronto", "comparison"),
        ("Solo titolo", "titleOnly"),
        ("Vuota", "blank"),
        ("Contenuto con didascalia", "contentWithCaption"),
        ("Immagine con didascalia", "pictureWithCaption"),
    ];

    /// <summary>The shapes offered, by their names here and the engine's presets.</summary>
    private static readonly (string Name, string Preset, string Glyph)[] SlideShapes =
    [
        ("Rettangolo", "rect", "\uE739"),
        ("Rettangolo arrotondato", "roundRect", "\uE743"),
        ("Ovale", "ellipse", "\uEA3A"),
        ("Triangolo", "triangle", "\uF0B3"),
        ("Freccia a destra", "rightArrow", "\uE72A"),
        ("Stella", "star5", "\uE734"),
        ("Linea", "line", "\uE738"),
        ("Fumetto", "wedgeRoundRectCallout", "\uE8BD"),
    ];

    /// <summary>Colours for text and fills: the theme's own first, then plain ones.</summary>
    private static readonly (string Name, string Value, string Swatch)[] SlideColors =
    [
        ("Testo del tema", "tx1", "#202020"),
        ("Colore 1 del tema", "accent1", "#2E6FD8"),
        ("Colore 2 del tema", "accent2", "#F26B1D"),
        ("Colore 3 del tema", "accent3", "#2EA36F"),
        ("Colore 4 del tema", "accent4", "#8A5CD8"),
        ("Nero", "#000000", "#000000"),
        ("Bianco", "#FFFFFF", "#FFFFFF"),
        ("Grigio", "#7F7F7F", "#7F7F7F"),
        ("Rosso", "#C00000", "#C00000"),
        ("Arancione", "#ED7D31", "#ED7D31"),
        ("Giallo", "#FFC000", "#FFC000"),
        ("Verde", "#3E951C", "#3E951C"),
        ("Blu", "#1A4FC4", "#1A4FC4"),
        ("Viola", "#7438DC", "#7438DC"),
    ];

    private FrameworkElement BuildSlidesRibbon()
    {
        Func<Task> Cmd(string id, JsonObject? p = null) => () => SlideRun(id, p);
        RibbonItem Menu(string label, string glyph, MenuFlyout menu, string? tip = null) => new("", "", Small: true, Custom: RibbonSmallMenu(label, glyph, menu, tip));
        RibbonItem BigMenu(string label, string glyph, MenuFlyout menu, string? tip = null) => new("", "", Custom: RibbonMenu(label, glyph, menu, tip));
        return ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("File", new[] { BigMenu("File", "\uE8A5", SlideFileMenu(), "Nuova, apri, salva, esporta") }),
                ("Appunti", new[]
                {
                    new RibbonItem("Incolla", "\uE77F", Cmd("edit.paste"), Tip: "Incolla (Ctrl+V)"),
                    new RibbonItem("Taglia", "\uE8C6", Cmd("edit.cut"), Small: true, Tip: "Taglia (Ctrl+X)"),
                    new RibbonItem("Copia", "\uE8C8", Cmd("edit.copy"), Small: true, Tip: "Copia (Ctrl+C)"),
                    Menu("Annulla", "\uE7A7", SlideCommandMenu(("Annulla (Ctrl+Z)", "edit.undo", null), ("Ripeti (Ctrl+Y)", "edit.redo", null))),
                }),
                ("Diapositive", new[]
                {
                    Menu("Nuova diapositiva", "\uE710", SlideLayoutMenu("slide.new"), "Nuova diapositiva (Ctrl+M)"),
                    Menu("Diapositiva", "\uF0E2", SlideSlideMenu(), "Layout, duplica, elimina"),
                }),
                ("Carattere", new[] { new RibbonItem("", "", Custom: SlideFontGroup()) }),
                ("Paragrafo", new[]
                {
                    Menu("Elenchi", "\uE8FD", SlideCommandMenu(
                        ("Elenco puntato", "format.bullets", null),
                        ("Elenco numerato", "format.numbering", null),
                        ("Aumenta il livello (Tab)", "format.indent", null),
                        ("Riduci il livello (Maiusc+Tab)", "format.outdent", null))),
                    Menu("Allinea", "\uE8E4", SlideCommandMenu(
                        ("A sinistra (Ctrl+L)", "format.alignLeft", null),
                        ("Al centro (Ctrl+E)", "format.alignCenter", null),
                        ("A destra (Ctrl+R)", "format.alignRight", null),
                        ("Giustificato (Ctrl+J)", "format.justify", null),
                        ("Testo in alto", "format.anchor", new JsonObject { ["anchor"] = "top" }),
                        ("Testo al centro", "format.anchor", new JsonObject { ["anchor"] = "middle" }),
                        ("Testo in basso", "format.anchor", new JsonObject { ["anchor"] = "bottom" }))),
                    Menu("Interlinea", "\uE9E9", SlideCommandMenu(
                        ("1,0", "format.lineSpacing", new JsonObject { ["lines"] = 1.0 }),
                        ("1,15", "format.lineSpacing", new JsonObject { ["lines"] = 1.15 }),
                        ("1,5", "format.lineSpacing", new JsonObject { ["lines"] = 1.5 }),
                        ("2,0", "format.lineSpacing", new JsonObject { ["lines"] = 2.0 }),
                        ("Due colonne", "format.columns", new JsonObject { ["count"] = 2 }),
                        ("Una colonna", "format.columns", new JsonObject { ["count"] = 1 }))),
                }),
                ("Disegno", new[]
                {
                    new RibbonItem("", "", Small: true, Custom: SlideSelectButton()),
                    new RibbonItem("Casella di testo", "\uE8D2", () => SlideTool("textBox"), Small: true, Tip: "Trascina sulla diapositiva per disegnare una casella di testo"),
                    Menu("Forme", "\uF158", SlideShapeMenu(), "Forme"),
                    Menu("Stile forma", "\uE771", SlideShapeStyleMenu(), "Riempimento e contorno della forma"),
                    Menu("Disponi", "\uE8A9", SlideArrangeMenu(), "Ordina, allinea, raggruppa e ruota"),
                }),
            }),
            ("Inserisci", new[]
            {
                ("Diapositive", new[] { BigMenu("Nuova diapositiva", "\uE710", SlideLayoutMenu("slide.new"), "Nuova diapositiva (Ctrl+M)") }),
                ("Illustrazioni", new[]
                {
                    new RibbonItem("Immagine", "\uEB9F", SlidePicture, Tip: "Inserisci un'immagine da un file"),
                    Menu("Forme", "\uF158", SlideShapeMenu(), "Forme"),
                    Menu("Grafico", "\uE9D2", SlideChartMenu(), "Inserisci un grafico"),
                    Menu("Tabella", "\uF0E2", SlideTableMenu(), "Inserisci una tabella"),
                }),
                ("Testo", new[]
                {
                    new RibbonItem("Casella di testo", "\uE8D2", () => SlideTool("textBox"), Small: true, Tip: "Trascina sulla diapositiva per disegnare una casella di testo"),
                    new RibbonItem("Testo decorativo", "\uE8D3", Cmd("insert.wordArt", new JsonObject { ["text"] = "Testo decorativo", ["style"] = 0 }), Small: true),
                    Menu("Intestazione e piè di pagina", "\uE7C3", SlideHeaderFooterMenu()),
                    Menu("Simbolo", "\uE8D2", SlideSymbolMenu()),
                }),
                ("Collegamenti", new[] { new RibbonItem("Collegamento", "\uE71B", SlideLink, Small: true, Tip: "Collegamento a una pagina web") }),
            }),
            ("Progettazione", new[]
            {
                ("Temi", new[] { BigMenu("Temi", "\uE790", SlideThemeMenu(), "Tema della presentazione") }),
                ("Personalizza", new[]
                {
                    Menu("Dimensioni", "\uE7F4", SlideCommandMenu(
                        ("Panoramica (16:9)", "design.slideSize", new JsonObject { ["preset"] = "widescreen", ["scale"] = "ensureFit" }),
                        ("Standard (4:3)", "design.slideSize", new JsonObject { ["preset"] = "standard", ["scale"] = "ensureFit" }))),
                    Menu("Sfondo", "\uE771", SlideBackgroundMenu(), "Colore di sfondo della diapositiva"),
                }),
            }),
            ("Transizioni", new[]
            {
                ("Transizione", new[] { BigMenu("Effetto", "\uE7AC", SlideTransitionMenu(), "Come entra questa diapositiva") }),
                ("Tempi", new[]
                {
                    Menu("Durata", "\uE916", SlideCommandMenu(
                        ("Veloce (0,5 s)", "transition.timing", new JsonObject { ["duration"] = 500 }),
                        ("Normale (1 s)", "transition.timing", new JsonObject { ["duration"] = 1000 }),
                        ("Lenta (2 s)", "transition.timing", new JsonObject { ["duration"] = 2000 }))),
                    Menu("Avanza", "\uE768", SlideCommandMenu(
                        ("Al clic", "transition.timing", new JsonObject { ["onClick"] = true, ["after"] = null }),
                        ("Dopo 5 secondi", "transition.timing", new JsonObject { ["onClick"] = true, ["after"] = 5000 }),
                        ("Dopo 10 secondi", "transition.timing", new JsonObject { ["onClick"] = true, ["after"] = 10000 }))),
                    new RibbonItem("Applica a tutte", "\uE8B3", Cmd("transition.applyAll"), Small: true, Tip: "La stessa transizione su tutte le diapositive"),
                }),
            }),
            ("Animazioni", new[]
            {
                ("Animazione", new[]
                {
                    BigMenu("Entrata", "\uE768", SlideAnimationMenu(("Comparsa", "appear"), ("Dissolvenza", "fade"), ("Entrata veloce", "fly"), ("Fluttua", "float"), ("Cancellazione", "wipe"), ("Dividi", "split"), ("Zoom", "zoom"), ("Rimbalzo", "bounce")), "Come compare l'oggetto selezionato"),
                    Menu("Enfasi", "\uE734", SlideAnimationMenu(("Impulso", "pulse"), ("Rotazione", "spin"), ("Oscillazione", "teeter"))),
                    Menu("Uscita", "\uE89F", SlideAnimationMenu(("Dissolvenza", "fadeOut"), ("Uscita veloce", "flyOut"), ("Cancellazione", "wipeOut"), ("Zoom", "zoomOut"))),
                    new RibbonItem("Rimuovi", "\uE74D", Cmd("animation.remove", new JsonObject()), Small: true, Tip: "Togli le animazioni dall'oggetto selezionato"),
                }),
            }),
            ("Presentazione", new[]
            {
                ("Avvia", new[]
                {
                    new RibbonItem("Dall'inizio", "\uE768", () => SlideShowStart(0), Tip: "Presenta dall'inizio (F5)"),
                    new RibbonItem("Dalla diapositiva corrente", "\uE7F4", () => SlideShowStart(_slCurrent), Small: true, Tip: "Presenta da questa diapositiva (Maiusc+F5)"),
                    new RibbonItem("Nascondi diapositiva", "\uED1A", SlideToggleHidden, Small: true, Tip: "Nella presentazione la diapositiva non si vede"),
                }),
            }),
        }, iconsWhenCompact: true);
    }

    /// <summary>The layouts, for a new slide or for the current one.</summary>
    private MenuFlyout SlideLayoutMenu(string command)
    {
        var menu = new MenuFlyout();
        foreach (var (name, kind) in SlideLayouts)
        {
            var item = new MenuFlyoutItem { Text = name };
            item.Click += async (_, _) => await SlideRun(command, new JsonObject { ["layout"] = kind });
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout SlideShapeMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (name, preset, glyph) in SlideShapes)
        {
            var item = new MenuFlyoutItem { Text = name, Icon = new FontIcon { Glyph = glyph } };
            item.Click += async (_, _) => await SlideTool(preset);
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout SlideColorMenu(string command)
    {
        var menu = new MenuFlyout();
        foreach (var (name, value, swatch) in SlideColors)
        {
            var c = Microsoft.UI.ColorHelper.FromArgb(255,
                Convert.ToByte(swatch.Substring(1, 2), 16), Convert.ToByte(swatch.Substring(3, 2), 16), Convert.ToByte(swatch.Substring(5, 2), 16));
            var item = new MenuFlyoutItem
            {
                Text = name,
                Icon = new FontIcon { Glyph = "\uE91F", Foreground = new SolidColorBrush(c) },
            };
            item.Click += async (_, _) => await SlideRun(command, new JsonObject { ["color"] = value });
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout SlideTableMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (rows, cols) in new[] { (2, 2), (3, 3), (4, 3), (5, 4), (6, 5) })
        {
            var item = new MenuFlyoutItem { Text = $"{rows} righe × {cols} colonne" };
            item.Click += async (_, _) => await SlideRun("insert.table", new JsonObject { ["rows"] = rows, ["cols"] = cols });
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout SlideChartMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (name, type) in new[] { ("Istogramma", "column"), ("Barre", "bar"), ("Linee", "line"), ("Torta", "pie"), ("Ciambella", "doughnut"), ("Area", "area") })
        {
            var item = new MenuFlyoutItem { Text = name };
            item.Click += async (_, _) => await SlideRun("insert.chart", new JsonObject { ["type"] = type });
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>The engine's themes, asked for when the menu opens.</summary>
    private MenuFlyout SlideThemeMenu()
    {
        var menu = new MenuFlyout();
        menu.Opening += async (_, _) =>
        {
            if (menu.Items.Count > 0 || _slides is null) { return; }
            try
            {
                var themes = (await _slides.Run("design.themes"))?["result"]?["themes"]?.AsArray() ?? new JsonArray();
                foreach (var t in themes)
                {
                    var name = t?["name"]?.GetValue<string>();
                    if (name is null) { continue; }
                    // The engine's own theme goes by the engine's name: here it's the default one.
                    var label = name == "DeckCraft" ? "Predefinito" : name;
                    var item = new MenuFlyoutItem { Text = label };
                    item.Click += async (_, _) => await SlideRun("design.theme", new JsonObject { ["name"] = name });
                    menu.Items.Add(item);
                }
            }
            catch (EngineException e)
            {
                SlideSay(e.Message);
            }
        };
        return menu;
    }

    /// <summary>The pointer back to selecting, shown as on while a shape or a text box waits to be drawn.</summary>
    private Button SlideSelectButton()
    {
        _slSelectTool = new Button
        {
            Content = new FontIcon { Glyph = "\uE8B0", FontSize = 16 },
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
        };
        SlideNameTool(_slSelectTool, "Seleziona e sposta gli oggetti");
        _slSelectTool.Click += async (_, _) => await SlideTool("select");
        return _slSelectTool;
    }

    private void SlideShowTool(string tool)
    {
        if (_slSelectTool is null) { return; }
        _slSelectTool.BorderBrush = tool == "select" ? null : Res("AccentFillColorDefaultBrush");
        _slSelectTool.BorderThickness = new Thickness(tool == "select" ? 0 : 1);
    }

    private StackPanel SlideFontGroup()
    {
        _slFontBox = new ComboBox { IsEditable = true, Width = 150, ItemsSource = SlideFonts, PlaceholderText = "Carattere" };
        SlideNameTool(_slFontBox, "Tipo di carattere");
        _slFontBox.TextSubmitted += async (_, e) =>
        {
            if (e.Text.Trim().Length > 0) { await SlideRun("format.font", new JsonObject { ["family"] = e.Text.Trim() }); }
        };
        _slFontBox.SelectionChanged += async (_, _) =>
        {
            if (!_slShowing && _slFontBox.SelectedItem is string f) { await SlideRun("format.font", new JsonObject { ["family"] = f }); }
        };
        _slSizeBox = new ComboBox { IsEditable = true, Width = 72, ItemsSource = SlideSizes.Select(s => s.ToString(System.Globalization.CultureInfo.CurrentCulture)).ToList() };
        SlideNameTool(_slSizeBox, "Dimensione del carattere");
        _slSizeBox.TextSubmitted += async (_, e) =>
        {
            if (double.TryParse(e.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var size) && size >= 1 && size <= 4000)
            {
                await SlideRun("format.size", new JsonObject { ["size"] = size });
            }
        };
        _slSizeBox.SelectionChanged += async (_, _) =>
        {
            if (!_slShowing && _slSizeBox.SelectedItem is string s
                && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var size))
            {
                await SlideRun("format.size", new JsonObject { ["size"] = size });
            }
        };
        _slBold = SlideToggle(new TextBlock { Text = "G", FontWeight = FontWeights.Bold }, "Grassetto (Ctrl+B)", "format.bold");
        _slItalic = SlideToggle(new TextBlock { Text = "C", FontStyle = Windows.UI.Text.FontStyle.Italic, FontFamily = new FontFamily("Georgia") }, "Corsivo (Ctrl+I)", "format.italic");
        _slUnderline = SlideToggle(new TextBlock { Text = "S", TextDecorations = Windows.UI.Text.TextDecorations.Underline }, "Sottolineato (Ctrl+U)", "format.underline");
        var more = new DropDownButton
        {
            Content = new FontIcon { Glyph = "\uE8D2", FontSize = 16 },
            Flyout = SlideCommandMenu(
                ("Barrato", "format.strikethrough", null),
                ("Apice", "format.superscript", null),
                ("Pedice", "format.subscript", null),
                ("Tutto maiuscolo", "format.case", new JsonObject { ["mode"] = "upper" }),
                ("Ingrandisci carattere", "format.grow", null),
                ("Riduci carattere", "format.shrink", null),
                ("Cancella formattazione", "format.clear", null)),
            Height = 28,
            Padding = new Thickness(6, 0, 6, 0),
        };
        SlideNameTool(more, "Altri effetti del carattere");
        var color = new DropDownButton
        {
            Content = new FontIcon { Glyph = "\uE8D3", FontSize = 16 },
            Flyout = SlideColorMenu("format.color"),
            Height = 28,
            Padding = new Thickness(6, 0, 6, 0),
        };
        SlideNameTool(color, "Colore del carattere");
        var highlight = new DropDownButton
        {
            Content = new FontIcon { Glyph = "\uE7E6", FontSize = 16 },
            Flyout = SlideColorMenu("format.highlight"),
            Height = 28,
            Padding = new Thickness(6, 0, 6, 0),
        };
        SlideNameTool(highlight, "Colore evidenziatore testo");

        // One row: it fits the compact ribbon as it does the extended one.
        var all = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in new Control[] { _slFontBox, _slSizeBox, _slBold, _slItalic, _slUnderline, more, color, highlight }) { all.Children.Add(b); }
        return all;
    }

    private Button SlideIcon(string glyph, string tip, Func<Task> act)
    {
        var b = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 14 },
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
        };
        SlideNameTool(b, tip);
        b.Click += async (_, _) => await act();
        return b;
    }

    /// <summary>A tool that shows whether it's on where the caret is (bold, italic…).</summary>
    private ToggleButton SlideToggle(UIElement face, string tip, string command)
    {
        var b = new ToggleButton { Content = face, Width = 32, Height = 28, Padding = new Thickness(0), BorderThickness = new Thickness(0) };
        SlideNameTool(b, tip);
        // Click, not Checked: filling the ribbon in from the engine sets IsChecked and runs nothing.
        b.Click += async (_, _) => await SlideRun(command);
        return b;
    }

    private static void SlideNameTool(Control b, string tip)
    {
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
    }

    /// <summary>The ribbon's font tools as the engine says the text is (called with
    /// <see cref="_slShowing"/> set, so nothing is run).</summary>
    private void SlideShowFormat(JsonNode? format)
    {
        if (format is null) { return; }
        bool On(string key) => format[key] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        if (_slBold is not null) { _slBold.IsChecked = On("bold"); }
        if (_slItalic is not null) { _slItalic.IsChecked = On("italic"); }
        if (_slUnderline is not null) { _slUnderline.IsChecked = On("underline"); }
        if (_slFontBox is not null)
        {
            var font = format["font"] is JsonValue fv && fv.TryGetValue<string>(out var f) ? f : "";
            if (_slFontBox.Text != font) { _slFontBox.SelectedItem = null; _slFontBox.Text = font; }
        }
        if (_slSizeBox is not null)
        {
            var size = format["size"] is JsonValue sv && sv.TryGetValue<double>(out var s) ? s.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
            if (_slSizeBox.Text != size) { _slSizeBox.SelectedItem = null; _slSizeBox.Text = size; }
        }
    }
}
