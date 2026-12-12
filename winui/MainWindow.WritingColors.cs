using System.Text;
using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Email;

/// <summary>Writing a message in colour: the text's colour, its highlight and underlining. A
/// text with any of them (or a link put in with the link button) goes to the engine with its
/// styles beside it, as the editor holds them (compose.update with "styles"), not with marks.</summary>
public sealed partial class MainWindow
{
    /// <summary>The text colours offered, by name.</summary>
    private static readonly (string Name, Color Color)[] TextColors =
    [
        ("Rosso", Color.FromArgb(255, 0xC4, 0x31, 0x4B)), ("Arancione", Color.FromArgb(255, 0xCA, 0x50, 0x10)),
        ("Oro", Color.FromArgb(255, 0xB8, 0x86, 0x00)), ("Verde", Color.FromArgb(255, 0x10, 0x7C, 0x10)),
        ("Verde acqua", Color.FromArgb(255, 0x03, 0x83, 0x87)), ("Blu", Color.FromArgb(255, 0x0F, 0x6C, 0xBD)),
        ("Viola", Color.FromArgb(255, 0x7A, 0x4B, 0xC4)), ("Rosa", Color.FromArgb(255, 0xC2, 0x39, 0xB3)),
        ("Grigio", Color.FromArgb(255, 0x60, 0x5E, 0x5C)), ("Nero", Color.FromArgb(255, 0x00, 0x00, 0x00)),
    ];

    /// <summary>The highlights offered, by name.</summary>
    private static readonly (string Name, Color Color)[] HighlightColors =
    [
        ("Giallo", Color.FromArgb(255, 0xFF, 0xF1, 0x00)), ("Verde", Color.FromArgb(255, 0x9B, 0xE7, 0x8B)),
        ("Azzurro", Color.FromArgb(255, 0x8E, 0xD8, 0xF8)), ("Rosa", Color.FromArgb(255, 0xFF, 0xB3, 0xD9)),
        ("Arancione", Color.FromArgb(255, 0xFF, 0xC8, 0x7A)), ("Grigio", Color.FromArgb(255, 0xD2, 0xD0, 0xCE)),
    ];

    /// <summary>The underline, text colour and highlight tools, after the bold, italic and struck ones.</summary>
    private void AddColorTools(int at)
    {
        var sel = () => ComposeBody.Document.Selection;
        var underline = SmallTool("", "Sottolineato (Ctrl+U)");
        underline.Click += (_, _) =>
        {
            var f = sel().CharacterFormat;
            f.Underline = f.Underline is UnderlineType.None or UnderlineType.Undefined ? UnderlineType.Single : UnderlineType.None;
            LookChanged();
            ComposeBody.Focus(FocusState.Programmatic);
        };
        FormatBar.Children.Insert(at, underline);
        FormatBar.Children.Insert(at + 1, ColorTool("", "Colore del testo", TextColors, "Automatico", c =>
        {
            sel().CharacterFormat.ForegroundColor = c ?? ComposeBody.Document.GetDefaultCharacterFormat().ForegroundColor;
        }));
        FormatBar.Children.Insert(at + 2, ColorTool("", "Evidenzia il testo", HighlightColors, "Nessuna evidenziazione", c =>
        {
            sel().CharacterFormat.BackgroundColor = c ?? Microsoft.UI.Colors.Transparent;
        }));
    }

    private static Button SmallTool(string glyph, string tip)
    {
        var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 14 }, Padding = new Thickness(8, 4, 8, 4), Background = null, BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(b, tip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
        return b;
    }

    /// <summary>A button opening a grid of colours (and the way back to none).</summary>
    private Button ColorTool(string glyph, string tip, (string Name, Color Color)[] colors, string none, Action<Color?> apply)
    {
        var b = SmallTool(glyph, tip);
        var grid = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 5, ItemWidth = 32, ItemHeight = 32 };
        var flyout = new Flyout();
        foreach (var (name, color) in colors)
        {
            var swatch = new Button
            {
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(color),
                BorderBrush = Res("ControlStrokeColorDefaultBrush"),
                BorderThickness = new Thickness(1),
            };
            ToolTipService.SetToolTip(swatch, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, _) => { apply(color); flyout.Hide(); LookChanged(); ComposeBody.Focus(FocusState.Programmatic); };
            grid.Children.Add(swatch);
        }
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(grid);
        var reset = new HyperlinkButton { Content = none };
        reset.Click += (_, _) => { apply(null); flyout.Hide(); LookChanged(); ComposeBody.Focus(FocusState.Programmatic); };
        panel.Children.Add(reset);
        flyout.Content = panel;
        b.Flyout = flyout;
        return b;
    }

    private static bool Offered((string Name, Color Color)[] list, Color c) => list.Any(x => x.Color.R == c.R && x.Color.G == c.G && x.Color.B == c.B) && c.A > 0;

    /// <summary>The editor's text and its styles, as the engine keeps them, when it has a look the
    /// marks can't say (a colour, a highlight, an underline, a link put in with the button);
    /// null when the marks say it all.</summary>
    private (string Text, JsonObject Styles)? BodyStyles()
    {
        var doc = ComposeBody.Document;
        doc.GetText(TextGetOptions.None, out var all);
        if (all.EndsWith('\r')) { all = all[..^1]; }
        var looks = new List<JsonObject> { new() };
        var keys = new Dictionary<string, int> { [""] = 0 };
        // One entry a character as the engine counts them (a Unicode scalar), with its look, and
        // where it starts in the editor's text (to find the pictures' place-holders).
        var chars = new List<(string Ch, int Look, int At)>();
        var paras = new JsonArray();
        var special = false;
        var pos = 0;
        var paragraphs = all.Split('\r');
        for (var i = 0; i < paragraphs.Length; i++)
        {
            var end = pos + paragraphs[i].Length;
            var list = doc.GetRange(pos, pos).ParagraphFormat.ListType;
            var para = new JsonObject();
            if (list == MarkerType.Bullet) { para["list"] = "bullet"; }
            else if (list is not (MarkerType.None or MarkerType.Undefined)) { para["list"] = "number"; }
            paras.Add(para);
            var at = pos;
            while (at < end)
            {
                var run = doc.GetRange(at, at + 1);
                run.Expand(TextRangeUnit.CharacterFormat);
                var from = Math.Max(run.StartPosition, at);
                var to = Math.Min(Math.Min(run.EndPosition, end), all.Length);
                if (to <= from) { to = Math.Min(from + 1, all.Length); }
                if (to <= from) { break; }
                var f = run.CharacterFormat;
                var look = new JsonObject();
                if (f.Bold == FormatEffect.On) { look["bold"] = true; }
                if (f.Italic == FormatEffect.On) { look["italic"] = true; }
                if (f.Strikethrough == FormatEffect.On) { look["strike"] = true; }
                if (f.Underline is not (UnderlineType.None or UnderlineType.Undefined)) { look["underline"] = true; special = true; }
                if (Offered(TextColors, f.ForegroundColor)) { look["color"] = Rgb(f.ForegroundColor); special = true; }
                if (Offered(HighlightColors, f.BackgroundColor)) { look["highlight"] = Rgb(f.BackgroundColor); special = true; }
                var link = run.Link?.Trim().Trim('"') ?? "";
                if (link.Length > 0) { look["link"] = link; special = true; }
                var key = look.ToJsonString();
                if (!keys.TryGetValue(key, out var id))
                {
                    id = looks.Count;
                    keys[key] = id;
                    looks.Add(look);
                }
                var piece = all[from..to];
                var offset = from;
                foreach (var rune in piece.EnumerateRunes())
                {
                    chars.Add((rune.ToString(), id, offset));
                    offset += rune.Utf16SequenceLength;
                }
                at = to;
            }
            if (i < paragraphs.Length - 1) { chars.Add(("\n", 0, end)); }
            pos = end + 1;
        }
        if (!special) { return null; }
        // Each picture's place-holder: the one character that stands for it, with its cid.
        foreach (var (shown, picture) in _pictures)
        {
            for (var start = all.IndexOf(shown, StringComparison.Ordinal); start >= 0; start = all.IndexOf(shown, start + shown.Length, StringComparison.Ordinal))
            {
                var first = chars.FindIndex(c => c.At == start);
                if (first < 0) { continue; }
                var count = chars.Skip(first).TakeWhile(c => c.At < start + shown.Length && c.Ch != "\n").Count();
                var look = new JsonObject { ["picture"] = picture.Cid };
                var id = looks.Count;
                looks.Add(look);
                chars.RemoveRange(first, count);
                chars.Insert(first, ("￼", id, start));
            }
        }
        var text = new StringBuilder();
        foreach (var c in chars) { text.Append(c.Ch); }
        var styles = new JsonObject
        {
            ["chars"] = new JsonArray(chars.Select(c => (JsonNode)JsonValue.Create(c.Look)!).ToArray()),
            ["palette"] = new JsonArray(looks.Select(l => (JsonNode)l).ToArray()),
            ["paras"] = paras,
        };
        return (text.ToString(), styles);
    }

    private static JsonArray Rgb(Color c) => new(JsonValue.Create((int)c.R), JsonValue.Create((int)c.G), JsonValue.Create((int)c.B));
}
