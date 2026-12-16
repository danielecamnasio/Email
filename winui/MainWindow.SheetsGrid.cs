using System.Text.Json.Nodes;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace Email;

/// <summary>
/// Tabelle's grid: the part of the sheet on screen, drawn from the cells the engine hands over (their
/// text already formatted, their look, the rows' and columns' sizes), the selection over them, the
/// row and column headings, the scroll bars, and the box a cell is typed in.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The headings' size, in pixels: the row numbers' width and the column letters' height.</summary>
    private const double ShHeadW = 46;
    private const double ShHeadH = 22;
    /// <summary>The last row and column of a sheet.</summary>
    private const int ShLastRow = 1_048_575;
    private const int ShLastCol = 16_383;

    /// <summary>The first row and column shown after the frozen ones.</summary>
    private int _shTop;
    private int _shLeft;
    /// <summary>The rows and columns drawn: their index, where they start on screen and their size.</summary>
    private readonly List<(int I, double At, double Size)> _shRows = new();
    private readonly List<(int I, double At, double Size)> _shCols = new();
    private int _shFrozenRows;
    private int _shFrozenCols;
    /// <summary>The merged areas drawn: top-left row and column, bottom-right row and column.</summary>
    private readonly List<(int R, int C, int R2, int C2)> _shMerges = new();
    private int _shVisibleRows = 20;

    private Grid? _shHost;
    private Canvas? _shCellsLayer;
    private Canvas? _shOverLayer;
    private Canvas? _shHeadLayer;
    private Canvas? _shEditLayer;
    private ScrollBar? _shVScroll;
    private ScrollBar? _shHScroll;
    private bool _shSettingScroll;
    private bool _shFetching;
    private bool _shFetchAgain;

    private TextBox? _shEditor;
    private bool _shEditing;
    /// <summary>Typing started by a character (the arrows then end it and move, as in Excel), not by F2.</summary>
    private bool _shEditTyped;
    private bool _shEditFromBar;
    private bool _shSyncing;
    private string? _shEditCell;
    /// <summary>What the cell held when typing began: left as it is, nothing is entered (no step to undo).</summary>
    private string _shEditOriginal = "";

    private double ShScale => ShZoomPercent / 100.0;

    private FrameworkElement ShBuildGrid()
    {
        var outer = new Grid();
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _shCellsLayer = new Canvas();
        _shOverLayer = new Canvas { IsHitTestVisible = false };
        _shHeadLayer = new Canvas { IsHitTestVisible = false };
        _shEditLayer = new Canvas();
        _shHost = new Grid
        {
            // White paper, as a sheet is printed: the cells' own colours are drawn on it.
            Background = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(4),
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
        };
        _shHost.Children.Add(_shCellsLayer);
        _shHost.Children.Add(_shOverLayer);
        _shHost.Children.Add(_shHeadLayer);
        _shHost.Children.Add(_shEditLayer);
        _shHost.SizeChanged += (_, _) =>
        {
            var clip = new RectangleGeometry { Rect = new Rect(0, 0, _shHost.ActualWidth, _shHost.ActualHeight) };
            _shHost.Clip = clip;
            _ = ShFetchGrid();
        };
        _shHost.PointerPressed += ShPointerPressed;
        _shHost.PointerMoved += ShPointerMoved;
        _shHost.PointerReleased += ShPointerReleased;
        _shHost.PointerCaptureLost += (_, _) => ShPointerDone();
        _shHost.DoubleTapped += async (_, e) => await ShDoubleTapped(e);
        _shHost.PointerWheelChanged += async (_, e) => await ShWheel(e);
        outer.Children.Add(_shHost);

        _shEditor = new TextBox
        {
            MinHeight = 0,
            MinWidth = 0,
            Padding = new Thickness(3, 0, 3, 0),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Colors.White),
            Foreground = new SolidColorBrush(Colors.Black),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_shEditor, "Contenuto della cella");
        _shEditor.TextChanged += (_, _) => ShEditorFollow(_shEditor);
        _shEditor.PreviewKeyDown += async (_, e) => await ShEditorKey(e, _shEditor);
        _shEditLayer.Children.Add(_shEditor);

        _shVScroll = new ScrollBar { Orientation = Orientation.Vertical, IndicatorMode = ScrollingIndicatorMode.MouseIndicator, Minimum = 0, SmallChange = 1 };
        _shVScroll.ValueChanged += (_, e) =>
        {
            if (_shSettingScroll) { return; }
            _shTop = (int)Math.Round(e.NewValue);
            _ = ShFetchGrid();
        };
        Grid.SetColumn(_shVScroll, 1);
        outer.Children.Add(_shVScroll);
        _shHScroll = new ScrollBar { Orientation = Orientation.Horizontal, IndicatorMode = ScrollingIndicatorMode.MouseIndicator, Minimum = 0, SmallChange = 1 };
        _shHScroll.ValueChanged += (_, e) =>
        {
            if (_shSettingScroll) { return; }
            _shLeft = (int)Math.Round(e.NewValue);
            _ = ShFetchGrid();
        };
        Grid.SetRow(_shHScroll, 1);
        outer.Children.Add(_shHScroll);
        return outer;
    }

    // ---- Asking for the cells, and drawing them ----

    /// <summary>The cells on screen asked for again and drawn. Asked while an answer is on its way,
    /// once more when it comes (with where the view is then).</summary>
    private async Task ShFetchGrid()
    {
        if (_sheets is null || _shHost is null || _shHost.ActualHeight < 1) { return; }
        if (_shFetching) { _shFetchAgain = true; return; }
        _shFetching = true;
        try
        {
            do
            {
                _shFetchAgain = false;
                var z = ShScale;
                var rows = (int)Math.Ceiling(_shHost.ActualHeight / (12 * z)) + 2;
                var cols = (int)Math.Ceiling(_shHost.ActualWidth / (20 * z)) + 2;
                JsonNode? grid;
                try { grid = await _sheets.Grid(_shTop, _shLeft, Math.Min(rows, 400), Math.Min(cols, 200)); }
                catch (Engine.EngineException e) { ShSay(e.Message); return; }
                if (!_shFetchAgain) { ShDraw(grid); }
            }
            while (_shFetchAgain);
        }
        finally
        {
            _shFetching = false;
        }
    }

    private static readonly Color ShGridline = Color.FromArgb(255, 0xE1, 0xE1, 0xE1);
    private static readonly Color ShFrozenLine = Color.FromArgb(255, 0x9A, 0x9A, 0x9A);

    /// <summary>The grid drawn from the engine's answer: gridlines, fills, text, borders, and over
    /// them the headings; then the selection.</summary>
    private void ShDraw(JsonNode? grid)
    {
        if (grid is null || _shHost is null || _shCellsLayer is null || _shHeadLayer is null) { return; }
        var z = ShScale;
        var width = _shHost.ActualWidth;
        var height = _shHost.ActualHeight;
        _shFrozenRows = grid["frozenRows"]?.GetValue<int>() ?? 0;
        _shFrozenCols = grid["frozenCols"]?.GetValue<int>() ?? 0;

        _shRows.Clear();
        var y = ShHeadH;
        foreach (var r in grid["rows"]?.AsArray() ?? new JsonArray())
        {
            if (y >= height) { break; }
            var h = (r?[1]?.GetValue<double>() ?? 20) * z;
            _shRows.Add((r?[0]?.GetValue<int>() ?? 0, y, h));
            y += h;
        }
        _shCols.Clear();
        var x = ShHeadW;
        foreach (var c in grid["cols"]?.AsArray() ?? new JsonArray())
        {
            if (x >= width) { break; }
            var w = (c?[1]?.GetValue<double>() ?? 64) * z;
            _shCols.Add((c?[0]?.GetValue<int>() ?? 0, x, w));
            x += w;
        }
        var right = Math.Min(x, width);
        var bottom = Math.Min(y, height);
        _shVisibleRows = Math.Max(1, _shRows.Count(r => r.At + r.Size <= height && r.I >= _shFrozenRows));

        var cells = _shCellsLayer.Children;
        cells.Clear();
        // Gridlines, under everything a cell draws.
        if (grid["gridlines"]?.GetValue<bool>() != false)
        {
            var line = new SolidColorBrush(ShGridline);
            foreach (var (_, at, size) in _shRows) { cells.Add(ShLine(ShHeadW, at + size - 0.5, right, at + size - 0.5, line, 1)); }
            foreach (var (_, at, size) in _shCols) { cells.Add(ShLine(at + size - 0.5, ShHeadH, at + size - 0.5, bottom, line, 1)); }
        }

        // The cells, by where they are, to know which ones text may run over.
        var all = (grid["cells"]?.AsArray() ?? new JsonArray()).OfType<JsonObject>().ToList();
        var withText = new HashSet<(int, int)>();
        _shMerges.Clear();
        foreach (var cell in all)
        {
            var r = cell["r"]?.GetValue<int>() ?? 0;
            var c = cell["c"]?.GetValue<int>() ?? 0;
            if (cell["t"] is not null) { withText.Add((r, c)); }
            if (cell["r2"] is not null) { _shMerges.Add((r, c, cell["r2"]!.GetValue<int>(), cell["c2"]!.GetValue<int>())); }
        }
        foreach (var cell in all) { ShDrawCell(cell, withText, z, right); }

        // The frozen panes' edges.
        var frozen = new SolidColorBrush(ShFrozenLine);
        if (_shFrozenRows > 0 && _shRows.LastOrDefault(r => r.I < _shFrozenRows) is { Size: > 0 } fr) { cells.Add(ShLine(0, fr.At + fr.Size, right, fr.At + fr.Size, frozen, 1.5)); }
        if (_shFrozenCols > 0 && _shCols.LastOrDefault(c => c.I < _shFrozenCols) is { Size: > 0 } fc) { cells.Add(ShLine(fc.At + fc.Size, 0, fc.At + fc.Size, bottom, frozen, 1.5)); }

        ShUpdateScrollBars(grid);
        ShDrawSelection();
    }

    /// <summary>One cell (or merged area): its fill, data bar, text and borders.</summary>
    private void ShDrawCell(JsonObject cell, HashSet<(int, int)> withText, double z, double right)
    {
        if (_shCellsLayer is null) { return; }
        var r = cell["r"]?.GetValue<int>() ?? 0;
        var c = cell["c"]?.GetValue<int>() ?? 0;
        var r2 = cell["r2"]?.GetValue<int>() ?? r;
        var c2 = cell["c2"]?.GetValue<int>() ?? c;
        if (ShSpan(_shCols, c, c2) is not { } xs || ShSpan(_shRows, r, r2) is not { } ys) { return; }
        var (x, w) = xs;
        var (y, h) = ys;
        var merged = cell["r2"] is not null;
        var layer = _shCellsLayer.Children;

        var fill = ShColor(cell["bg"]?.ToString());
        if (fill is not null || merged)
        {
            // A merged area hides the gridlines inside it, as a filled cell does.
            layer.Add(ShRect(x, y, w - 1, h - 1, new SolidColorBrush(fill ?? Colors.White)));
        }
        if (cell["bar"]?.AsArray() is { Count: 2 } bar && ShColor(bar[1]?.ToString()) is { } barColor)
        {
            var part = Math.Clamp(bar[0]?.GetValue<double>() ?? 0, 0, 1);
            layer.Add(ShRect(x + 1, y + 2, Math.Max(0, (w - 3) * part), Math.Max(0, h - 5), new SolidColorBrush(barColor) { Opacity = 0.65 }));
        }

        if (cell["t"]?.ToString() is { Length: > 0 } text)
        {
            var kind = cell["k"]?.ToString() ?? "s";
            var align = cell["h"]?.ToString() ?? kind switch { "n" => "right", "b" => "center", _ => "left" };
            var wrap = cell["w"]?.GetValue<bool>() == true;
            // Text that doesn't fit runs on over the empty cells to its right, as in Excel.
            var room = w;
            if (!merged && !wrap && kind == "s" && align == "left")
            {
                foreach (var col in _shCols.Where(k => k.At > x))
                {
                    if (withText.Contains((r, col.I)) || _shMerges.Any(m => r >= m.R && r <= m.R2 && col.I >= m.C && col.I <= m.C2)) { break; }
                    room = col.At + col.Size - x;
                    if (x + room >= right) { break; }
                }
            }
            var size = (cell["fs"]?.GetValue<double>() ?? 11) * 96.0 / 72.0 * z;
            var block = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily(cell["fn"]?.ToString() ?? "Calibri"),
                FontSize = Math.Max(1, size),
                FontWeight = cell["b"]?.GetValue<bool>() == true ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = cell["i"]?.GetValue<bool>() == true ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
                Foreground = new SolidColorBrush(ShColor(cell["fc"]?.ToString()) ?? Colors.Black),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextAlignment = align switch { "right" => TextAlignment.Right, "center" => TextAlignment.Center, "justify" => TextAlignment.Justify, _ => TextAlignment.Left },
                HorizontalAlignment = align switch { "right" => HorizontalAlignment.Right, "center" => HorizontalAlignment.Center, _ => HorizontalAlignment.Left },
                VerticalAlignment = (cell["v"]?.ToString()) switch { "top" => VerticalAlignment.Top, "center" => VerticalAlignment.Center, _ => VerticalAlignment.Bottom },
                TextLineBounds = TextLineBounds.Full,
                IsTextScaleFactorEnabled = false,
            };
            var decorations = Windows.UI.Text.TextDecorations.None;
            if (cell["u"]?.GetValue<bool>() == true) { decorations |= Windows.UI.Text.TextDecorations.Underline; }
            if (cell["s"]?.GetValue<bool>() == true) { decorations |= Windows.UI.Text.TextDecorations.Strikethrough; }
            block.TextDecorations = decorations;
            var indent = (cell["in"]?.GetValue<int>() ?? 0) * 9 * z;
            var box = new Grid
            {
                Width = Math.Max(0, room - 1),
                Height = Math.Max(0, h - 1),
                Padding = new Thickness(3 * z + (align == "left" ? indent : 0), 1, 3 * z + (align == "right" ? indent : 0), 1),
            };
            box.Children.Add(block);
            box.Clip = new RectangleGeometry { Rect = new Rect(0, 0, box.Width, box.Height) };
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            layer.Add(box);
        }

        foreach (var (key, x1, y1, x2, y2) in new[]
        {
            ("bt", x, y, x + w, y),
            ("bb", x, y + h - 0.5, x + w, y + h - 0.5),
            ("bl", x, y, x, y + h),
            ("br", x + w - 0.5, y, x + w - 0.5, y + h),
        })
        {
            if (cell[key]?.AsArray() is not { Count: >= 2 } edge) { continue; }
            var line = ShLine(x1, y1, x2, y2, new SolidColorBrush(ShColor(edge[1]?.ToString()) ?? Colors.Black), edge[0]?.GetValue<double>() ?? 1);
            if (edge.Count > 2 && edge[2]?.GetValue<bool>() == true) { line.StrokeDashArray = new DoubleCollection { 3, 2 }; }
            layer.Add(line);
        }
    }

    /// <summary>Where the lines <paramref name="from"/> to <paramref name="to"/> are on screen (the
    /// ones drawn among them): start and size, or null when none is drawn.</summary>
    private static (double At, double Size)? ShSpan(List<(int I, double At, double Size)> lines, int from, int to)
    {
        double? start = null;
        double end = 0;
        foreach (var (i, at, size) in lines)
        {
            if (i < from || i > to) { continue; }
            start ??= at;
            start = Math.Min(start.Value, at);
            end = Math.Max(end, at + size);
        }
        return start is { } s ? (s, end - s) : null;
    }

    /// <summary>The selection over the cells (a light accent, the active cell left clear, a frame
    /// round it), the headings with the selected ones marked, and the typing box where it belongs.</summary>
    private void ShDrawSelection()
    {
        if (_shOverLayer is null || _shHeadLayer is null || _shHost is null || _shState is null) { return; }
        var over = _shOverLayer.Children;
        over.Clear();
        var accent = (Color)Application.Current.Resources["SystemAccentColor"];
        var shade = new SolidColorBrush(accent) { Opacity = 0.14 };
        var frame = new SolidColorBrush(accent);
        var sel = _shState["selection"];
        var activeRow = sel?["row"]?.GetValue<int>() ?? 0;
        var activeCol = sel?["col"]?.GetValue<int>() ?? 0;
        var active = ShMergeAt(activeRow, activeCol) ?? (activeRow, activeCol, activeRow, activeCol);
        var ranges = (sel?["ranges"]?.AsArray() ?? new JsonArray()).Select(n => ShParseRange(n?.ToString() ?? "")).OfType<(int, int, int, int)>().ToList();
        var activeRect = ShRectOf(active.Item1, active.Item2, active.Item3, active.Item4);
        foreach (var (r1, c1, r2, c2) in ranges)
        {
            if (ShRectOf(r1, c1, r2, c2) is not { } rect) { continue; }
            var single = r1 == active.Item1 && c1 == active.Item2 && r2 == active.Item3 && c2 == active.Item4;
            if (single) { continue; }
            // The shade, around the active cell when it's inside.
            if (activeRect is { } a && a.X >= rect.X && a.Right <= rect.Right + 0.5 && a.Y >= rect.Y && a.Bottom <= rect.Bottom + 0.5)
            {
                over.Add(ShRect(rect.X, rect.Y, rect.Width, a.Y - rect.Y, shade));
                over.Add(ShRect(rect.X, a.Bottom, rect.Width, rect.Bottom - a.Bottom, shade));
                over.Add(ShRect(rect.X, a.Y, a.X - rect.X, a.Height, shade));
                over.Add(ShRect(a.Right, a.Y, rect.Right - a.Right, a.Height, shade));
            }
            else
            {
                over.Add(ShRect(rect.X, rect.Y, rect.Width, rect.Height, shade));
            }
            if (ranges.Count == 1) { over.Add(ShFrame(rect, frame, 2)); }
        }
        if (activeRect is { } ar) { over.Add(ShFrame(ar, frame, ranges.Count == 1 && ShInSelection() ? 1 : 2)); }

        ShDrawHeadings(ranges, accent);
        ShPlaceEditor();
    }

    /// <summary>The column letters and row numbers, the selected ones marked.</summary>
    private void ShDrawHeadings(List<(int, int, int, int)> ranges, Color accent)
    {
        if (_shHeadLayer is null || _shHost is null) { return; }
        var head = _shHeadLayer.Children;
        head.Clear();
        var width = _shHost.ActualWidth;
        var height = _shHost.ActualHeight;
        var back = new SolidColorBrush(Color.FromArgb(255, 0xF3, 0xF3, 0xF3));
        var marked = new SolidColorBrush(Step(accent, 3));
        var line = new SolidColorBrush(Color.FromArgb(255, 0xD0, 0xD0, 0xD0));
        var text = new SolidColorBrush(Color.FromArgb(255, 0x44, 0x44, 0x44));
        head.Add(ShRect(0, 0, width, ShHeadH, back));
        head.Add(ShRect(0, 0, ShHeadW, height, back));
        bool ColOn(int c) => ranges.Any(r => c >= r.Item2 && c <= r.Item4);
        bool RowOn(int r) => ranges.Any(x => r >= x.Item1 && r <= x.Item3);
        foreach (var (i, at, size) in _shCols)
        {
            if (ColOn(i)) { head.Add(ShRect(at, 0, size, ShHeadH, marked)); }
            head.Add(ShLine(at + size - 0.5, 0, at + size - 0.5, ShHeadH, line, 1));
            if (size >= 10) { head.Add(ShHeading(ShColName(i), at, 0, size, ShHeadH, text)); }
        }
        foreach (var (i, at, size) in _shRows)
        {
            if (RowOn(i)) { head.Add(ShRect(0, at, ShHeadW, size, marked)); }
            head.Add(ShLine(0, at + size - 0.5, ShHeadW, at + size - 0.5, line, 1));
            if (size >= 8) { head.Add(ShHeading((i + 1).ToString(Italian), 0, at, ShHeadW, size, text)); }
        }
        head.Add(ShLine(0, ShHeadH - 0.5, width, ShHeadH - 0.5, line, 1));
        head.Add(ShLine(ShHeadW - 0.5, 0, ShHeadW - 0.5, height, line, 1));
        // The corner: a click there selects the whole sheet.
        var corner = new Polygon { Points = new PointCollection { new Point(ShHeadW - 4, 6), new Point(ShHeadW - 4, ShHeadH - 4), new Point(ShHeadW - 4 - (ShHeadH - 10), ShHeadH - 4) }, Fill = line };
        head.Add(corner);
    }

    private static TextBlock ShHeading(string text, double x, double y, double w, double h, Brush brush)
    {
        var block = new TextBlock
        {
            Text = text,
            Width = w,
            FontSize = 12,
            Foreground = brush,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.Clip,
            TextWrapping = TextWrapping.NoWrap,
            IsTextScaleFactorEnabled = false,
        };
        Canvas.SetLeft(block, x);
        Canvas.SetTop(block, y + Math.Max(0, (h - 16) / 2));
        return block;
    }

    private (int, int, int, int)? ShMergeAt(int r, int c)
    {
        foreach (var m in _shMerges)
        {
            if (r >= m.R && r <= m.R2 && c >= m.C && c <= m.C2) { return (m.R, m.C, m.R2, m.C2); }
        }
        return null;
    }

    /// <summary>The rectangle on screen of the cells r1:c1 to r2:c2 (the part drawn), or null.</summary>
    private Rect? ShRectOf(int r1, int c1, int r2, int c2)
    {
        if (ShSpan(_shCols, c1, c2) is not { } xs || ShSpan(_shRows, r1, r2) is not { } ys) { return null; }
        return new Rect(xs.At, ys.At, Math.Max(0, xs.Size), Math.Max(0, ys.Size));
    }

    /// <summary>The scroll bars' range: the used part of the sheet and a screenful more, at least
    /// what is in view.</summary>
    private void ShUpdateScrollBars(JsonNode grid)
    {
        if (_shVScroll is null || _shHScroll is null) { return; }
        _shSettingScroll = true;
        var lastRow = grid["lastRow"]?.GetValue<int>() ?? 0;
        var lastCol = grid["lastCol"]?.GetValue<int>() ?? 0;
        var rowsInView = Math.Max(1, _shRows.Count(r => r.I >= _shFrozenRows));
        var colsInView = Math.Max(1, _shCols.Count(c => c.I >= _shFrozenCols));
        _shVScroll.Minimum = _shFrozenRows;
        _shVScroll.Maximum = Math.Min(ShLastRow, Math.Max(Math.Max(lastRow, _shTop) + rowsInView, 100));
        _shVScroll.ViewportSize = rowsInView;
        _shVScroll.LargeChange = Math.Max(1, rowsInView - 1);
        _shVScroll.Value = Math.Max(_shTop, _shFrozenRows);
        _shHScroll.Minimum = _shFrozenCols;
        _shHScroll.Maximum = Math.Min(ShLastCol, Math.Max(Math.Max(lastCol, _shLeft) + colsInView, 26));
        _shHScroll.ViewportSize = colsInView;
        _shHScroll.LargeChange = Math.Max(1, colsInView - 1);
        _shHScroll.Value = Math.Max(_shLeft, _shFrozenCols);
        _shSettingScroll = false;
    }

    /// <summary>The view scrolled so the active cell is in it; true when it moved.</summary>
    private bool ShEnsureVisible()
    {
        if (_shHost is null || _shState is null || _shRows.Count == 0 || _shCols.Count == 0) { return false; }
        var row = _shState["selection"]?["row"]?.GetValue<int>() ?? 0;
        var col = _shState["selection"]?["col"]?.GetValue<int>() ?? 0;
        var top = ShScrollFor(row, _shTop, _shFrozenRows, _shRows, _shHost.ActualHeight);
        var left = ShScrollFor(col, _shLeft, _shFrozenCols, _shCols, _shHost.ActualWidth);
        var moved = top != _shTop || left != _shLeft;
        _shTop = top;
        _shLeft = left;
        return moved;
    }

    /// <summary>The first line to show so that line <paramref name="i"/> is whole in view.</summary>
    private static int ShScrollFor(int i, int first, int frozen, List<(int I, double At, double Size)> lines, double extent)
    {
        if (i < frozen) { return first; }
        if (i < first) { return i; }
        var whole = lines.Where(l => l.I >= frozen && l.At + l.Size <= extent).ToList();
        if (whole.Any(l => l.I == i)) { return first; }
        var fits = Math.Max(1, whole.Count);
        return Math.Max(frozen, i - fits + 1);
    }

    // ---- The mouse ----

    private (int Row, int Col)? _shDragFrom;
    private (int Row, int Col)? _shDragAt;
    private bool _shDragBusy;
    /// <summary>A column or row being made wider or taller from its heading's edge: which, and where it started.</summary>
    private (bool Col, int I, double Start, double Size)? _shResizing;

    /// <summary>The row and column under a point (a heading gives -1 for the other), or null past
    /// the last one drawn.</summary>
    private (int Row, int Col)? ShHit(Point p)
    {
        var row = p.Y < ShHeadH ? -1 : _shRows.Where(r => p.Y >= r.At && p.Y < r.At + r.Size).Select(r => (int?)r.I).FirstOrDefault();
        var col = p.X < ShHeadW ? -1 : _shCols.Where(c => p.X >= c.At && p.X < c.At + c.Size).Select(c => (int?)c.I).FirstOrDefault();
        if (row is null || col is null) { return null; }
        return (row.Value, col.Value);
    }

    /// <summary>A heading's edge under a point (within a few pixels): the column or row whose end it is.</summary>
    private (bool Col, int I, double At, double Size)? ShEdgeAt(Point p)
    {
        if (p.Y < ShHeadH && p.X > ShHeadW)
        {
            foreach (var (i, at, size) in _shCols) { if (Math.Abs(p.X - (at + size)) <= 4) { return (true, i, at, size); } }
        }
        if (p.X < ShHeadW && p.Y > ShHeadH)
        {
            foreach (var (i, at, size) in _shRows) { if (Math.Abs(p.Y - (at + size)) <= 3) { return (false, i, at, size); } }
        }
        return null;
    }

    private async void ShPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_shHost is null || _sheets is null) { return; }
        var point = e.GetCurrentPoint(_shHost);
        var p = point.Position;
        if (point.Properties.IsRightButtonPressed) { return; }
        if (ShEdgeAt(p) is { } edge)
        {
            _shResizing = (edge.Col, edge.I, edge.Col ? p.X : p.Y, edge.Size);
            _shHost.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }
        if (ShHit(p) is not { } hit) { return; }
        e.Handled = true;
        // Typing a formula: a click puts the cell's address in it, where an address can go.
        if (_shEditing && hit.Row >= 0 && hit.Col >= 0 && ShRefGoesHere())
        {
            ShInsertRef(ShA1(hit.Row, hit.Col));
            return;
        }
        var shift = ShDown(VirtualKey.Shift);
        var ctrl = ShDown(VirtualKey.Control);
        // Held and moved, the selection follows the pointer: it's held from here (before anything
        // is awaited, while the press is still the event's).
        _shDragFrom = hit.Row >= 0 && hit.Col >= 0 && !shift && !ctrl ? hit : null;
        _shDragAt = hit;
        if (_shDragFrom is not null) { _shHost.CapturePointer(e.Pointer); }
        await ShCommit();
        string range;
        string? keepActive = null;
        if (hit.Row < 0 && hit.Col < 0) { range = "A1:XFD1048576"; }
        else if (hit.Row < 0) { range = $"{ShColName(hit.Col)}:{ShColName(hit.Col)}"; }
        else if (hit.Col < 0) { range = $"{hit.Row + 1}:{hit.Row + 1}"; }
        else if (shift && _shState?["selection"] is { } s)
        {
            var a = (Row: s["row"]?.GetValue<int>() ?? 0, Col: s["col"]?.GetValue<int>() ?? 0);
            range = ShA1(a.Row, a.Col) + ":" + ShA1(hit.Row, hit.Col);
            keepActive = ShA1(a.Row, a.Col);
        }
        else { range = ShA1(hit.Row, hit.Col); }
        if (ctrl && !shift && _shState?["selection"]?["ranges"]?.AsArray() is { } before)
        {
            // Ctrl+click adds an area to the selection.
            range = string.Join(",", before.Select(n => n?.ToString()).Append(range));
        }
        var parameters = new JsonObject { ["range"] = range };
        if (keepActive is not null) { parameters["active"] = keepActive; }
        await ShRun("selection.set", parameters);
        ShFocusGrid();
    }

    private async void ShPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_shHost is null) { return; }
        var p = e.GetCurrentPoint(_shHost).Position;
        if (_shResizing is { } rs)
        {
            // The new size shown at once by the line under the pointer; set when the button is let go.
            var size = Math.Max(0, rs.Size + ((rs.Col ? p.X : p.Y) - rs.Start));
            ShSay((rs.Col ? "Larghezza: " : "Altezza: ") + Math.Round(size / ShScale) + " pixel");
            return;
        }
        if (_shDragFrom is not { } from || _shDragBusy) { return; }
        if (ShHit(new Point(Math.Max(p.X, ShHeadW + 1), Math.Max(p.Y, ShHeadH + 1))) is not { } hit || hit.Row < 0 || hit.Col < 0 || hit == _shDragAt) { return; }
        _shDragAt = hit;
        _shDragBusy = true;
        try
        {
            await ShRun("selection.set", new JsonObject { ["range"] = ShA1(from.Row, from.Col) + ":" + ShA1(hit.Row, hit.Col), ["active"] = ShA1(from.Row, from.Col) });
        }
        finally
        {
            _shDragBusy = false;
        }
    }

    private async void ShPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_shHost is null) { return; }
        if (_shResizing is { } rs)
        {
            var p = e.GetCurrentPoint(_shHost).Position;
            var size = Math.Max(0, rs.Size + ((rs.Col ? p.X : p.Y) - rs.Start)) / ShScale;
            _shResizing = null;
            _shHost.ReleasePointerCaptures();
            ShSay("");
            if (Math.Abs(size - rs.Size / ShScale) >= 1)
            {
                if (rs.Col) { await ShRun("home.columnWidth", new JsonObject { ["cols"] = $"{ShColName(rs.I)}:{ShColName(rs.I)}", ["width"] = Math.Round(size) }); }
                else { await ShRun("home.rowHeight", new JsonObject { ["rows"] = $"{rs.I + 1}:{rs.I + 1}", ["height"] = Math.Round(size) }); }
            }
            return;
        }
        ShPointerDone();
        _shHost.ReleasePointerCaptures();
    }

    private void ShPointerDone()
    {
        _shDragFrom = null;
        _shResizing = null;
    }

    /// <summary>A double click: on a heading's edge the column or row fits its content; on a cell,
    /// typing in it.</summary>
    private async Task ShDoubleTapped(DoubleTappedRoutedEventArgs e)
    {
        if (_shHost is null) { return; }
        var p = e.GetPosition(_shHost);
        if (ShEdgeAt(p) is { } edge)
        {
            e.Handled = true;
            if (edge.Col) { await ShRun("home.autofitColumnWidth", new JsonObject { ["cols"] = $"{ShColName(edge.I)}:{ShColName(edge.I)}" }); }
            else { await ShRun("home.autofitRowHeight", new JsonObject { ["rows"] = $"{edge.I + 1}:{edge.I + 1}" }); }
            return;
        }
        if (ShHit(p) is { Row: >= 0, Col: >= 0 })
        {
            e.Handled = true;
            ShBeginEdit(null, fromFormulaBar: false);
        }
    }

    /// <summary>The wheel scrolls three rows a notch (sideways with Maiusc); with Ctrl it zooms.</summary>
    private async Task ShWheel(PointerRoutedEventArgs e)
    {
        if (_shHost is null) { return; }
        var delta = e.GetCurrentPoint(_shHost).Properties.MouseWheelDelta;
        e.Handled = true;
        if (ShDown(VirtualKey.Control))
        {
            await ShZoom(ShZoomPercent + (delta > 0 ? 10 : -10));
            return;
        }
        var steps = -Math.Sign(delta) * Math.Max(1, Math.Abs(delta) / 40);
        if (ShDown(VirtualKey.Shift) || e.GetCurrentPoint(_shHost).Properties.IsHorizontalMouseWheel)
        {
            _shLeft = Math.Clamp(_shLeft + (ShDown(VirtualKey.Shift) ? steps : -steps), _shFrozenCols, ShLastCol);
        }
        else
        {
            _shTop = Math.Clamp(_shTop + steps, _shFrozenRows, ShLastRow);
        }
        await ShFetchGrid();
    }

    // ---- Typing in a cell ----

    /// <summary>Typing in the active cell begins: with <paramref name="initial"/> in place of what it
    /// holds (a character typed), or what it holds to change (F2, a double click, the formula bar).</summary>
    private void ShBeginEdit(string? initial, bool fromFormulaBar)
    {
        if (_shEditor is null || _shFormula is null || _shState is null) { return; }
        if (_shEditing)
        {
            if (fromFormulaBar) { _shEditFromBar = true; }
            else if (initial is not null) { ShInsertText(initial); }
            return;
        }
        _shEditing = true;
        _shEditTyped = initial is not null && !fromFormulaBar && !initial.StartsWith('=');
        _shEditFromBar = fromFormulaBar;
        _shEditCell = _shState["selection"]?["active"]?.ToString();
        _shEditOriginal = _shState["input"]?.ToString() ?? "";
        var text = initial ?? _shEditOriginal;
        _shSyncing = true;
        _shEditor.Text = text;
        _shFormula.Text = text;
        _shSyncing = false;
        _shEditor.Visibility = Visibility.Visible;
        ShPlaceEditor();
        if (!fromFormulaBar)
        {
            _shEditor.Focus(FocusState.Programmatic);
            _shEditor.SelectionStart = text.Length;
            _shEditor.SelectionLength = 0;
        }
    }

    /// <summary>The typing box over the cell being typed in, with its font and size.</summary>
    private void ShPlaceEditor()
    {
        if (_shEditor is null || !_shEditing || _shEditCell is null || ShParseRange(_shEditCell) is not { } at) { return; }
        var area = ShMergeAt(at.Item1, at.Item2) ?? at;
        if (ShRectOf(area.Item1, area.Item2, area.Item3, area.Item4) is not { } rect)
        {
            // Scrolled out of view: typing goes on in the formula bar's copy.
            Canvas.SetLeft(_shEditor, -10000);
            return;
        }
        var z = ShScale;
        var format = _shState?["format"];
        _shEditor.FontFamily = new FontFamily(format?["font"]?.ToString() is { Length: > 0 } f ? f : "Calibri");
        _shEditor.FontSize = Math.Max(1, (format?["size"]?.GetValue<double>() ?? 11) * 96.0 / 72.0 * z);
        _shEditor.FontWeight = format?["bold"]?.GetValue<bool>() == true ? FontWeights.Bold : FontWeights.Normal;
        _shEditor.MinWidth = rect.Width + 2;
        _shEditor.MaxWidth = Math.Max(rect.Width + 2, (_shHost?.ActualWidth ?? 800) - rect.X);
        _shEditor.MinHeight = rect.Height + 2;
        _shEditor.BorderBrush = new SolidColorBrush((Color)Application.Current.Resources["SystemAccentColor"]);
        Canvas.SetLeft(_shEditor, rect.X - 1);
        Canvas.SetTop(_shEditor, rect.Y - 1);
    }

    /// <summary>The other of the two typing places (the cell's box, the formula bar) follows the one typed in.</summary>
    private void ShEditorFollow(TextBox source)
    {
        if (_shSyncing || _shEditor is null || _shFormula is null) { return; }
        if (!_shEditing) { return; }
        _shSyncing = true;
        var other = ReferenceEquals(source, _shEditor) ? _shFormula : _shEditor;
        if (other.Text != source.Text) { other.Text = source.Text; }
        _shSyncing = false;
    }

    /// <summary>Keys while typing: Invio and Tab keep what was typed and move on, Esc drops it,
    /// Alt+Invio a new line in the cell; the arrows, when typing began with a character, move on.</summary>
    private async Task ShEditorKey(KeyRoutedEventArgs e, TextBox box)
    {
        if (!_shEditing) { return; }
        var shift = ShDown(VirtualKey.Shift);
        switch (e.Key)
        {
            case VirtualKey.Enter when ShDown(VirtualKey.Menu):
                e.Handled = true;
                ShInsertText("\n");
                return;
            case VirtualKey.Enter:
                e.Handled = true;
                if (await ShCommit()) { await ShMoveAfterTyping(shift ? -1 : 1, 0, byRow: false, forward: !shift); }
                ShFocusGrid();
                return;
            case VirtualKey.Tab:
                e.Handled = true;
                if (await ShCommit()) { await ShMoveAfterTyping(0, shift ? -1 : 1, byRow: true, forward: !shift); }
                ShFocusGrid();
                return;
            case VirtualKey.Escape:
                e.Handled = true;
                ShCancelEdit();
                return;
            case VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right when _shEditTyped && ReferenceEquals(box, _shEditor):
                e.Handled = true;
                var (dr, dc) = e.Key switch { VirtualKey.Up => (-1, 0), VirtualKey.Down => (1, 0), VirtualKey.Left => (0, -1), _ => (0, 1) };
                if (await ShCommit()) { await ShRun("selection.move", new JsonObject { ["dr"] = dr, ["dc"] = dc }); }
                ShFocusGrid();
                return;
        }
    }

    private async Task ShMoveAfterTyping(int dr, int dc, bool byRow, bool forward)
    {
        if (ShInSelection()) { await ShRun("selection.next", new JsonObject { ["forward"] = forward, ["byRow"] = byRow }); }
        else { await ShRun("selection.move", new JsonObject { ["dr"] = dr, ["dc"] = dc }); }
    }

    /// <summary>What was typed put in its cell (read the Italian way: 3,5 and 13/12/2026). False
    /// when the engine refused it: typing goes on, with the reason said.</summary>
    private async Task<bool> ShCommit()
    {
        if (!_shEditing || _sheets is null || _shEditor is null) { return true; }
        var text = _shEditor.Text.Replace("\r\n", "\n").Replace('\r', '\n');
        var cell = _shEditCell;
        if (text == _shEditOriginal)
        {
            ShEndEdit();
            ShShowState();
            return true;
        }
        try
        {
            var state = await _sheets.Enter(text, cell);
            ShEndEdit();
            ShApply(state);
            ShSay("");
            return true;
        }
        catch (Engine.EngineException e)
        {
            ShSay("Non accettato: " + ShMessage(e.Message));
            return false;
        }
    }

    private void ShCancelEdit()
    {
        ShEndEdit();
        ShShowState();
        ShFocusGrid();
    }

    private void ShEndEdit()
    {
        _shEditing = false;
        _shEditTyped = false;
        _shEditCell = null;
        if (_shEditor is not null) { _shEditor.Visibility = Visibility.Collapsed; }
    }

    /// <summary>The box being typed in: the formula bar when typing began there, else the cell's.</summary>
    private TextBox? ShTypingBox() => _shEditFromBar ? _shFormula : _shEditor;

    private void ShInsertText(string text)
    {
        if (ShTypingBox() is not { } box) { return; }
        var at = Math.Clamp(box.SelectionStart, 0, box.Text.Length);
        var length = Math.Clamp(box.SelectionLength, 0, box.Text.Length - at);
        box.Text = box.Text.Remove(at, length).Insert(at, text);
        box.SelectionStart = at + text.Length;
        box.Focus(FocusState.Programmatic);
    }

    /// <summary>Whether a cell address can go at the caret of the formula being typed (after =, an
    /// operator, a bracket or a separator).</summary>
    private bool ShRefGoesHere()
    {
        if (ShTypingBox() is not { } box || !box.Text.StartsWith('=')) { return false; }
        var at = Math.Clamp(box.SelectionStart, 0, box.Text.Length);
        var before = box.Text[..at].TrimEnd();
        return before.Length > 0 && "=+-*/^&(,;:<>".Contains(before[^1]);
    }

    private void ShInsertRef(string address)
    {
        // Typing began with a character: the arrows now belong to the formula, not to moving on.
        _shEditTyped = false;
        ShInsertText(address);
    }

    // ---- Addresses ----

    private static string ShColName(int col)
    {
        var name = "";
        var n = col + 1;
        while (n > 0)
        {
            var rem = (n - 1) % 26;
            name = (char)('A' + rem) + name;
            n = (n - 1) / 26;
        }
        return name;
    }

    private static string ShA1(int row, int col) => ShColName(col) + (row + 1);

    /// <summary>A1, A1:B2, B:B or 3:3 (a sheet name before ! is left out) as first and last row and
    /// column; null when it isn't one.</summary>
    private static (int, int, int, int)? ShParseRange(string text)
    {
        var t = text.Contains('!') ? text[(text.LastIndexOf('!') + 1)..] : text;
        t = t.Replace("$", "").Trim().ToUpperInvariant();
        var parts = t.Split(':');
        if (parts.Length is < 1 or > 2) { return null; }
        var a = ShParseRef(parts[0]);
        var b = parts.Length == 2 ? ShParseRef(parts[1]) : a;
        if (a is not { } p || b is not { } q) { return null; }
        // A whole column (B:B) or row (3:3).
        var r1 = p.Row ?? 0;
        var r2 = q.Row ?? ShLastRow;
        var c1 = p.Col ?? 0;
        var c2 = q.Col ?? ShLastCol;
        if ((p.Row is null) != (q.Row is null) || (p.Col is null) != (q.Col is null)) { return null; }
        return (Math.Min(r1, r2), Math.Min(c1, c2), Math.Max(r1, r2), Math.Max(c1, c2));
    }

    private static (int? Row, int? Col)? ShParseRef(string s)
    {
        var i = 0;
        var col = 0;
        while (i < s.Length && s[i] is >= 'A' and <= 'Z' && i < 3) { col = (col * 26) + (s[i] - 'A' + 1); i++; }
        var letters = i;
        var digits = s[i..];
        int? row = null;
        if (digits.Length > 0)
        {
            if (!int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var r) || r < 1 || r > ShLastRow + 1) { return null; }
            row = r - 1;
        }
        if (letters == 0 && row is null) { return null; }
        return (row, letters > 0 ? col - 1 : null);
    }

    // ---- Shapes ----

    private static Color? ShColor(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && uint.TryParse(hex[1..], System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : null;

    private static Line ShLine(double x1, double y1, double x2, double y2, Brush brush, double thickness) =>
        new() { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = thickness };

    private static Rectangle ShRect(double x, double y, double w, double h, Brush brush)
    {
        var r = new Rectangle { Width = Math.Max(0, w), Height = Math.Max(0, h), Fill = brush };
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        return r;
    }

    private static Rectangle ShFrame(Rect rect, Brush brush, double thickness)
    {
        var r = new Rectangle { Width = Math.Max(0, rect.Width + 1), Height = Math.Max(0, rect.Height + 1), Stroke = brush, StrokeThickness = thickness };
        Canvas.SetLeft(r, rect.X - 1);
        Canvas.SetTop(r, rect.Y - 1);
        return r;
    }
}
