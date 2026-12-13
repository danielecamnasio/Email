using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Documenti's ribbon. In the extended ribbon the font and paragraph tools sit on two rows and the
/// styles show as a gallery; in the compact one everything is a single row of icons, a font box,
/// a size box and a style box. The buttons show what is on at the caret (bold, the font, the style).
/// </summary>
public sealed partial class MainWindow
{
    private ComboBox? _docFontBox;
    private ComboBox? _docSizeBox;
    private ComboBox? _docStyleBox;
    private StackPanel? _docStyleGallery;
    private ToggleButton? _docBold;
    private ToggleButton? _docItalic;
    private ToggleButton? _docUnderline;
    private ToggleButton? _docStrike;
    private TextBlock? _docZoomText;
    /// <summary>Set while the ribbon is filled in from the engine, so it runs no command.</summary>
    private bool _docShowing;
    /// <summary>The two-row groups: rows one over the other when extended, side by side when compact.</summary>
    private readonly List<StackPanel> _docTwoRows = new();

    private static readonly string[] DocFonts =
    [
        "Aptos", "Arial", "Calibri", "Cambria", "Candara", "Consolas", "Constantia", "Corbel",
        "Courier New", "Georgia", "Inter", "Segoe UI", "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana",
    ];

    private static readonly double[] DocSizes = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 72];

    /// <summary>The styles offered, by their names here and their ids in the document.</summary>
    private static readonly (string Name, string Id, double Size, bool Strong)[] DocStyles =
    [
        ("Normale", "Normal", 13, false),
        ("Titolo", "Title", 18, false),
        ("Titolo 1", "Heading1", 15, true),
        ("Titolo 2", "Heading2", 14, true),
        ("Titolo 3", "Heading3", 13, true),
    ];

    private FrameworkElement BuildDocumentsRibbon()
    {
        Func<Task> Cmd(string id) => () => DocRun(id);
        var ribbon = ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("Annulla", new[] { new RibbonItem("", "", Custom: DocTwoRows(
                    [DocIcon("", "Annulla (Ctrl+Z)", Cmd("edit.undo"))],
                    [DocIcon("", "Ripeti (Ctrl+Y)", Cmd("edit.redo"))])) }),
                ("File", new[]
                {
                    new RibbonItem("Nuovo", "", DocNew, Tip: "Nuovo documento (Ctrl+N)"),
                    new RibbonItem("Apri", "", DocOpen, Tip: "Apri un documento (Ctrl+O)"),
                    new RibbonItem("Salva", "", () => DocSave(false), Small: true, Tip: "Salva (Ctrl+S)"),
                    new RibbonItem("Salva con nome", "", () => DocSave(true), Small: true, Tip: "Salva con nome (F12)"),
                }),
                ("Carattere", new[] { new RibbonItem("", "", Custom: DocFontGroup()) }),
                ("Paragrafo", new[] { new RibbonItem("", "", Custom: DocTwoRows(
                    [
                        DocIcon("", "Elenco puntato", Cmd("para.bullets")),
                        DocIcon("", "Elenco numerato", Cmd("para.numbering")),
                    ],
                    [
                        DocIcon("", "Allinea a sinistra (Ctrl+L)", Cmd("para.alignLeft")),
                        DocIcon("", "Centra (Ctrl+E)", Cmd("para.alignCenter")),
                        DocIcon("", "Allinea a destra (Ctrl+R)", Cmd("para.alignRight")),
                        DocIcon("", "Giustifica (Ctrl+J)", Cmd("para.justify")),
                    ])) }),
                ("Stili", new[] { new RibbonItem("", "", Custom: DocStylesGroup()) }),
            }),
        });
        DocRibbonLayout(_classicRibbon ?? SettingOn("classicRibbon"));
        return ribbon;
    }

    /// <summary>A tool with its icon alone, its name in the tooltip.</summary>
    private Button DocIcon(string glyph, string tip, Func<Task> act)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 16 }, Style = DocIconStyle() };
        DocNameTool(b, tip);
        b.Click += async (_, _) => await act();
        return b;
    }

    /// <summary>A tool that shows whether it's on at the caret (bold, italic…).</summary>
    private ToggleButton DocToggle(UIElement face, string tip, string command)
    {
        var b = new ToggleButton
        {
            Content = face,
            Width = 32,
            Height = 28,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
        };
        DocNameTool(b, tip);
        // Click, not Checked: filling the ribbon in from the engine sets IsChecked and runs nothing.
        b.Click += async (_, _) => await DocRun(command);
        return b;
    }

    private static void DocNameTool(Control b, string tip)
    {
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
    }

    private static Style DocIconStyle()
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
    private StackPanel DocTwoRows(UIElement[] first, UIElement[] second)
    {
        var outer = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var items in new[] { first, second })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            foreach (var item in items) { row.Children.Add(item); }
            outer.Children.Add(row);
        }
        _docTwoRows.Add(outer);
        return outer;
    }

    private StackPanel DocFontGroup()
    {
        _docFontBox = new ComboBox { IsEditable = true, Width = 160, ItemsSource = DocFonts, PlaceholderText = "Carattere" };
        DocNameTool(_docFontBox, "Tipo di carattere");
        _docFontBox.TextSubmitted += async (_, e) =>
        {
            if (e.Text.Trim().Length > 0) { await DocRun("format.font", new JsonObject { ["name"] = e.Text.Trim() }); }
        };
        _docFontBox.SelectionChanged += async (_, _) =>
        {
            if (!_docShowing && _docFontBox.SelectedItem is string name) { await DocRun("format.font", new JsonObject { ["name"] = name }); }
        };
        _docSizeBox = new ComboBox { IsEditable = true, Width = 72, ItemsSource = DocSizes.Select(DocSizeText).ToList() };
        DocNameTool(_docSizeBox, "Dimensione del carattere");
        _docSizeBox.TextSubmitted += async (_, e) => await DocSetSize(e.Text);
        _docSizeBox.SelectionChanged += async (_, _) =>
        {
            if (!_docShowing && _docSizeBox.SelectedItem is string size) { await DocSetSize(size); }
        };
        var strikeFace = new TextBlock { Text = "ab", TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough, FontSize = 14 };
        _docBold = DocToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Grassetto (Ctrl+B)", "format.bold");
        _docItalic = DocToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Corsivo (Ctrl+I)", "format.italic");
        _docUnderline = DocToggle(new FontIcon { Glyph = "", FontSize = 16 }, "Sottolineato (Ctrl+U)", "format.underline");
        _docStrike = DocToggle(strikeFace, "Barrato", "format.strikethrough");
        return DocTwoRows(
            [_docFontBox, _docSizeBox],
            [
                _docBold, _docItalic, _docUnderline, _docStrike,
                DocIcon("", "Ingrandisci il carattere", () => DocRun("format.growFont")),
                DocIcon("", "Riduci il carattere", () => DocRun("format.shrinkFont")),
            ]);
    }

    private static string DocSizeText(double size) => size.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("it-IT"));

    private async Task DocSetSize(string text)
    {
        var it = System.Globalization.CultureInfo.GetCultureInfo("it-IT");
        if (double.TryParse(text.Trim().Replace('.', ','), System.Globalization.NumberStyles.Float, it, out var size) && size >= 1 && size <= 1638)
        {
            await DocRun("format.size", new JsonObject { ["size"] = size });
        }
    }

    /// <summary>The styles: a gallery of samples when extended, a box when compact.</summary>
    private StackPanel DocStylesGroup()
    {
        _docStyleGallery = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (name, id, size, strong) in DocStyles)
        {
            var sample = new TextBlock
            {
                Text = name,
                FontSize = size,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var b = new ToggleButton { Content = sample, Height = 56, MinWidth = 72, Padding = new Thickness(10, 4, 10, 4), Tag = id };
            DocNameTool(b, "Stile " + name);
            b.Click += async (_, _) => await DocRun("para.style", new JsonObject { ["style"] = id });
            _docStyleGallery.Children.Add(b);
        }
        _docStyleBox = new ComboBox { Width = 120, ItemsSource = DocStyles.Select(s => s.Name).ToList(), PlaceholderText = "Stile" };
        DocNameTool(_docStyleBox, "Stile del paragrafo");
        _docStyleBox.SelectionChanged += async (_, _) =>
        {
            if (_docShowing || _docStyleBox.SelectedIndex < 0) { return; }
            await DocRun("para.style", new JsonObject { ["style"] = DocStyles[_docStyleBox.SelectedIndex].Id });
        };
        var group = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        group.Children.Add(_docStyleGallery);
        group.Children.Add(_docStyleBox);
        return group;
    }

    /// <summary>The ribbon laid out for its size (called again when the size switch is used).</summary>
    private void DocRibbonLayout(bool classic)
    {
        foreach (var two in _docTwoRows) { two.Orientation = classic ? Orientation.Vertical : Orientation.Horizontal; }
        if (_docStyleGallery is not null) { _docStyleGallery.Visibility = classic ? Visibility.Visible : Visibility.Collapsed; }
        if (_docStyleBox is not null) { _docStyleBox.Visibility = classic ? Visibility.Collapsed : Visibility.Visible; }
    }

    /// <summary>The ribbon showing what's on at the caret, from the engine's view.</summary>
    private void DocShowFormat(JsonNode? format)
    {
        if (format is null) { return; }
        _docShowing = true;
        try
        {
            static bool On(JsonNode? v) => v is JsonValue j && (j.TryGetValue<bool>(out var b) ? b : j.TryGetValue<string>(out var s) && s.Length > 0 && s != "none");
            if (_docBold is not null) { _docBold.IsChecked = On(format["bold"]); }
            if (_docItalic is not null) { _docItalic.IsChecked = On(format["italic"]); }
            if (_docUnderline is not null) { _docUnderline.IsChecked = On(format["underline"]); }
            if (_docStrike is not null) { _docStrike.IsChecked = On(format["strike"]); }
            if (_docFontBox is not null)
            {
                var font = format["font"] is JsonValue f && f.TryGetValue<string>(out var name) ? name : "";
                _docFontBox.SelectedIndex = Array.IndexOf(DocFonts, font);
                _docFontBox.Text = font;
            }
            if (_docSizeBox is not null)
            {
                var size = format["size"] is JsonValue z && z.TryGetValue<double>(out var points) ? DocSizeText(points) : "";
                _docSizeBox.SelectedIndex = DocSizes.Select(DocSizeText).ToList().IndexOf(size);
                _docSizeBox.Text = size;
            }
            var style = format["style"] is JsonValue st && st.TryGetValue<string>(out var id) ? id : "";
            var index = Array.FindIndex(DocStyles, s => s.Id == style);
            if (_docStyleBox is not null) { _docStyleBox.SelectedIndex = index; }
            if (_docStyleGallery is not null)
            {
                foreach (var b in _docStyleGallery.Children.OfType<ToggleButton>()) { b.IsChecked = (string)b.Tag == style; }
            }
        }
        finally
        {
            _docShowing = false;
        }
    }

    /// <summary>The zoom, at the right of the status line as in other word processors.</summary>
    private StackPanel DocZoomBar()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
        _docZoomText = new TextBlock { Text = "100%", Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var reset = new Button { Content = _docZoomText, Padding = new Thickness(0), Height = 24, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        DocNameTool(reset, "Zoom al 100%");
        reset.Click += async (_, _) => await DocZoom(1.0 - _docZoom);
        var smaller = DocIcon("", "Riduci", () => DocZoom(-0.1));
        var larger = DocIcon("", "Ingrandisci", () => DocZoom(0.1));
        foreach (var b in new[] { smaller, larger }) { b.Height = 24; }
        bar.Children.Add(smaller);
        bar.Children.Add(reset);
        bar.Children.Add(larger);
        return bar;
    }
}
