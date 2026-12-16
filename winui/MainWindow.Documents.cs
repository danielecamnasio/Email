using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using Windows.UI.Core;

namespace Email;

/// <summary>
/// Documenti: a word processor on WordCraft's engine (apps/docs-host). The engine keeps the
/// document, lays it out in pages and draws each page as a picture; this view shows the pages one
/// under the other, draws the caret and the selection over them, and hands the keyboard and the
/// mouse to the engine. Pages are drawn when they come into view, again when the text changes.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Device-independent pixels in a point (96 to the inch against 72).</summary>
    private const double DocDipsPerPoint = 96.0 / 72.0;

    private DocsClient? _docs;
    private string? _docPath;
    private JsonNode? _docView;
    private double _docZoom = 100;
    private ContentControl? _docSurface;
    private ScrollViewer? _docScroll;
    private StackPanel? _docPagesPanel;
    private TextBlock? _docStatus;
    private TextBlock? _docZoomText;
    private bool _docShowing;
    private bool _docDrawing;
    private bool _docPressed;
    private bool _docPointerBusy;
    private (int Page, Windows.Foundation.Point At)? _docPendingDrag;
    /// <summary>What was last copied here, to paste the engine's own copy (with its formatting)
    /// while it is still the one on the clipboard.</summary>
    private string? _docCopied;

    /// <summary>One page on screen: its picture, the marks over it and what it was drawn from.</summary>
    private sealed class DocPage
    {
        public required Grid Frame;
        public required Image Picture;
        public required Canvas Over;
        public double W;
        public double H;
        public string Drawn = "";
    }

    private readonly List<DocPage> _docPages = new();

    private FrameworkElement BuildDocuments()
    {
        var root = new Grid { RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(BuildDocumentsRibbon());

        _docPagesPanel = new StackPanel { Spacing = 16, Padding = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center };
        var middle = new Grid { RowSpacing = 8 };
        middle.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        middle.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var find = DocFindBar();
        Grid.SetColumnSpan(find, 3);
        middle.Children.Add(find);
        var nav = DocNavigationPane();
        Grid.SetRow(nav, 1);
        middle.Children.Add(nav);
        var comments = DocCommentsPane();
        Grid.SetRow(comments, 1);
        Grid.SetColumn(comments, 2);
        middle.Children.Add(comments);
        _docScroll = new ScrollViewer
        {
            Content = _docPagesPanel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Res("LayerFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
        };
        _docScroll.ViewChanged += async (_, _) => await DocDrawVisible();
        _docScroll.SizeChanged += async (_, _) => await DocDrawVisible();
        // What takes the keyboard: the scroller itself would eat the arrows.
        _docSurface = new ContentControl
        {
            Content = _docScroll,
            IsTabStop = true,
            UseSystemFocusVisuals = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_docSurface, "Documento");
        _docSurface.PreviewKeyDown += async (_, e) => await DocKey(e);
        _docSurface.CharacterReceived += async (_, e) => await DocChar(e.Character, e);
        Grid.SetRow(_docSurface, 1);
        Grid.SetColumn(_docSurface, 1);
        middle.Children.Add(_docSurface);
        Grid.SetRow(middle, 1);
        root.Children.Add(middle);

        var status = new Grid();
        _docStatus = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        status.Children.Add(_docStatus);
        status.Children.Add(DocZoomBar());
        Grid.SetRow(status, 2);
        root.Children.Add(status);
        _ = DocStart();
        return root;
    }

    /// <summary>The engine started (ahead, when the window could), with a new document.</summary>
    private async Task DocStart()
    {
        try
        {
            var ready = await TakeReady(_docsReady);
            _docsReady = null;
            _docs = ready?.Client ?? DocsClient.Start(EngineCache("documenti"));
            var view = ready?.View ?? await _docs.New(_look.DocPaper, _look.DocFont, _look.DocFontSize);
            await DocApplySettings();
            _docZoom = Math.Clamp(_look.DocZoom, 20, 400);
            await DocApply(view);
            if (_look.DocMarks) { await DocRun("view.marks", new JsonObject { ["value"] = true }); }
            if (_look.DocNavigation) { await DocToggleNavigation(); }
            _docSurface?.Focus(FocusState.Programmatic);
            _docStarted = true;
            if (_docPending is { } file) { _docPending = null; await DocOpenPath(file); }
        }
        catch (Exception e)
        {
            DocSay("Il motore dei documenti non si è avviato: " + e.Message);
        }
    }

    private void DocSay(string text)
    {
        if (_docStatus is not null) { _docStatus.Text = text; }
    }

    /// <summary>One of WordCraft's commands; the view drawn again from its answer. Answers the
    /// command's own result (what Copy copied, say), or null when it was refused (and said).</summary>
    private async Task<JsonNode?> DocRun(string id, JsonObject? parameters = null)
    {
        if (_docs is null) { return null; }
        try
        {
            var r = await _docs.Run(id, parameters);
            await DocApply(r?["view"]);
            _docSurface?.Focus(FocusState.Programmatic);
            return r?["result"] ?? new JsonObject();
        }
        catch (EngineException e)
        {
            DocSay(e.Message);
            return null;
        }
    }

    private async Task DocCall(Func<Task<JsonNode?>> call)
    {
        try { await DocApply(await call()); }
        catch (EngineException e) { DocSay(e.Message); }
    }

    /// <summary>The engine's view on screen: as many pages as it has at their sizes, the caret,
    /// the selection, the ribbon's state; then the pages in view drawn again.</summary>
    private async Task DocApply(JsonNode? view)
    {
        if (view is null || _docPagesPanel is null) { return; }
        var revChanged = DocRenderKey(_docView) != DocRenderKey(view);
        _docView = view;
        var pages = view["pages"]?.AsArray() ?? new JsonArray();
        var countChanged = _docPages.Count != pages.Count;
        while (_docPages.Count > pages.Count) { _docPages.RemoveAt(_docPages.Count - 1); }
        while (_docPages.Count < pages.Count) { _docPages.Add(DocMakePage(_docPages.Count)); }
        if (countChanged) { DocArrangePages(); }
        for (var i = 0; i < pages.Count; i++)
        {
            var p = _docPages[i];
            var w = pages[i]?["w"]?.GetValue<double>() ?? 595;
            var h = pages[i]?["h"]?.GetValue<double>() ?? 842;
            if (Math.Abs(w - p.W) > 0.01 || Math.Abs(h - p.H) > 0.01) { p.W = w; p.H = h; p.Drawn = ""; }
            if (revChanged) { p.Drawn = ""; }
        }
        DocSizePages();
        _docShowing = true;
        try
        {
            DocShowFormat(view["format"]);
            if (_docTrack is not null) { _docTrack.IsChecked = view["trackChanges"]?.GetValue<bool>() == true; }
        }
        finally { _docShowing = false; }
        DocDrawMarks();
        DocStatusLine();
        DocKeepCaretInView();
        await DocDrawVisible();
        await DocRefreshPanes();
    }

    /// <summary>What a page's picture depends on besides its size: the text, the ¶ marks shown,
    /// and whether the body or a header is being written (the other dimmed).</summary>
    private static string DocRenderKey(JsonNode? view) =>
        $"{view?["rev"]?.ToJsonString()}|{view?["marks"]?.ToJsonString()}|{view?["inBody"]?.ToJsonString()}";

    private DocPage DocMakePage(int index)
    {
        var picture = new Image { Stretch = Stretch.Fill };
        var over = new Canvas { IsHitTestVisible = false };
        var frame = new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.White),
            Shadow = new ThemeShadow(),
            Translation = new System.Numerics.Vector3(0, 0, 8),
        };
        frame.Children.Add(picture);
        frame.Children.Add(over);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(frame, $"Pagina {index + 1}");
        var page = new DocPage { Frame = frame, Picture = picture, Over = over };
        frame.PointerPressed += async (_, e) => await DocPointerPressed(page, e);
        frame.PointerMoved += async (_, e) => await DocPointerMoved(page, e);
        frame.PointerReleased += (_, e) => DocPointerReleased(page, e);
        frame.DoubleTapped += async (_, e) =>
        {
            e.Handled = true;
            var at = e.GetPosition(frame);
            await DocClick(_docPages.IndexOf(page), at, false, 2);
        };
        frame.ContextFlyout = DocContextMenu();
        return page;
    }

    private double DocScale() => DocDipsPerPoint * _docZoom / 100.0;

    private void DocSizePages()
    {
        var scale = DocScale();
        foreach (var p in _docPages)
        {
            p.Frame.Width = p.W * scale;
            p.Frame.Height = p.H * scale;
        }
        if (_docZoomText is not null) { _docZoomText.Text = $"{Math.Round(_docZoom)}%"; }
    }

    /// <summary>The caret and the selection over the pages.</summary>
    private void DocDrawMarks()
    {
        if (_docView is null) { return; }
        var scale = DocScale();
        foreach (var p in _docPages) { p.Over.Children.Clear(); }
        var accent = (Windows.UI.Color)Application.Current.Resources["SystemAccentColor"];
        var shade = new SolidColorBrush(Windows.UI.Color.FromArgb(80, accent.R, accent.G, accent.B));
        foreach (var r in _docView["selection"]?.AsArray() ?? new JsonArray())
        {
            var page = r?["page"]?.GetValue<int>() ?? -1;
            if (page < 0 || page >= _docPages.Count) { continue; }
            var rect = new Rectangle
            {
                Width = Math.Max(1, (r!["w"]?.GetValue<double>() ?? 0) * scale),
                Height = Math.Max(1, (r["h"]?.GetValue<double>() ?? 0) * scale),
                Fill = shade,
            };
            Canvas.SetLeft(rect, (r["x"]?.GetValue<double>() ?? 0) * scale);
            Canvas.SetTop(rect, (r["y"]?.GetValue<double>() ?? 0) * scale);
            _docPages[page].Over.Children.Add(rect);
        }
        if (_docView["caret"] is JsonObject c && (_docView["selection"]?.AsArray().Count ?? 0) == 0)
        {
            var page = c["page"]?.GetValue<int>() ?? -1;
            if (page >= 0 && page < _docPages.Count)
            {
                var x = (c["x"]?.GetValue<double>() ?? 0) * scale;
                var y = (c["y"]?.GetValue<double>() ?? 0) * scale;
                var h = (c["h"]?.GetValue<double>() ?? 12) * scale;
                _docPages[page].Over.Children.Add(new Line
                {
                    X1 = x, Y1 = y, X2 = x, Y2 = y + h,
                    Stroke = new SolidColorBrush(Microsoft.UI.Colors.Black),
                    StrokeThickness = 1.5,
                });
            }
        }
    }

    /// <summary>The caret kept on screen as it moves (typing past the bottom, arrows, a new page).</summary>
    private void DocKeepCaretInView()
    {
        if (_docScroll is null || _docPagesPanel is null || _docView?["caret"] is not JsonObject c) { return; }
        var page = c["page"]?.GetValue<int>() ?? -1;
        if (page < 0 || page >= _docPages.Count) { return; }
        var scale = DocScale();
        _docPagesPanel.UpdateLayout();
        var top = _docPages[page].Frame.TransformToVisual(_docPagesPanel).TransformPoint(new Windows.Foundation.Point(0, 0)).Y
            + (c["y"]?.GetValue<double>() ?? 0) * scale;
        var bottom = top + (c["h"]?.GetValue<double>() ?? 12) * scale;
        var zoom = _docScroll.ZoomFactor;
        var from = _docScroll.VerticalOffset / zoom;
        var to = from + _docScroll.ViewportHeight / zoom;
        if (top < from + 8) { _docScroll.ChangeView(null, Math.Max(0, top - 48), null, true); }
        else if (bottom > to - 8) { _docScroll.ChangeView(null, bottom - _docScroll.ViewportHeight + 48, null, true); }
    }

    /// <summary>The pages in view (and one either side) drawn, until each is of the text as it is
    /// now, at the size it's shown.</summary>
    private async Task DocDrawVisible()
    {
        if (_docs is null || _docScroll is null || _docPagesPanel is null || _docDrawing) { return; }
        _docDrawing = true;
        try
        {
            var again = true;
            while (again)
            {
                again = false;
                var from = _docScroll.VerticalOffset - _docScroll.ViewportHeight;
                var to = _docScroll.VerticalOffset + 2 * _docScroll.ViewportHeight;
                var rev = DocRenderKey(_docView);
                for (var i = 0; i < _docPages.Count; i++)
                {
                    var p = _docPages[i];
                    var top = p.Frame.TransformToVisual(_docPagesPanel).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
                    if (top + p.Frame.Height < from || top > to) { continue; }
                    var raster = (p.Frame.XamlRoot?.RasterizationScale ?? 1.0) * DocScale();
                    var want = $"{rev}|{raster:F3}|{p.W}x{p.H}";
                    if (p.Drawn == want) { continue; }
                    var bitmap = await DocBitmap(i, raster);
                    if (bitmap is null || !ReferenceEquals(_docPages.ElementAtOrDefault(i), p)) { continue; }
                    p.Picture.Source = bitmap;
                    p.Drawn = want;
                    // The text changed while this page was drawn: look at them all again.
                    if (DocRenderKey(_docView) != rev) { again = true; break; }
                }
            }
        }
        catch (Exception e) when (e is EngineException or IOException)
        {
            DocSay("Pagina non disegnata: " + e.Message);
        }
        finally
        {
            _docDrawing = false;
        }
    }

    private async Task<WriteableBitmap?> DocBitmap(int page, double scale)
    {
        if (_docs is null) { return null; }
        var r = await _docs.Render(page, scale);
        var path = r?["path"]?.GetValue<string>();
        var w = r?["width"]?.GetValue<int>() ?? 0;
        var h = r?["height"]?.GetValue<int>() ?? 0;
        if (path is null || w <= 0 || h <= 0) { return null; }
        var bytes = await File.ReadAllBytesAsync(path);
        if (bytes.Length != w * h * 4) { return null; }
        var bitmap = new WriteableBitmap(w, h);
        using (var stream = bitmap.PixelBuffer.AsStream())
        {
            await stream.WriteAsync(bytes);
        }
        bitmap.Invalidate();
        return bitmap;
    }

    private void DocStatusLine()
    {
        var pages = _docPages.Count;
        var page = (_docView?["caret"]?["page"]?.GetValue<int>() ?? 0) + 1;
        var words = _docView?["words"]?.GetValue<long>() ?? 0;
        var dirty = _docView?["dirty"]?.GetValue<bool>() ?? false;
        var name = _docPath is null ? "Documento nuovo" : System.IO.Path.GetFileName(_docPath);
        DocSay($"Pagina {Math.Min(page, pages)} di {pages} · {words} {(words == 1 ? "parola" : "parole")} · {name}{(dirty ? " (modificato)" : "")}");
    }

    // ---- Zoom ----

    private FrameworkElement DocZoomBar()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right };
        Button Small(string glyph, string tip, Func<Task> act)
        {
            var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 12 }, Padding = new Thickness(8, 4, 8, 4), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
            ToolTipService.SetToolTip(b, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
            b.Click += async (_, _) => await act();
            return b;
        }
        bar.Children.Add(Small("", "Riduci", () => DocZoomTo(_docZoom - 10)));
        _docZoomText = new TextBlock { Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Style = TextStyle("CaptionTextBlockStyle") };
        bar.Children.Add(_docZoomText);
        bar.Children.Add(Small("", "Ingrandisci", () => DocZoomTo(_docZoom + 10)));
        bar.Children.Add(Small("", "Larghezza pagina", DocZoomFitWidth));
        return bar;
    }

    private async Task DocZoomTo(double percent)
    {
        _docZoom = Math.Clamp(Math.Round(percent / 10) * 10, 20, 400);
        DocSizePages();
        DocDrawMarks();
        await DocDrawVisible();
    }

    private Task DocZoomFitWidth()
    {
        if (_docScroll is null || _docPages.Count == 0) { return Task.CompletedTask; }
        var widest = _docPages.Max(p => p.W);
        var percent = (_docScroll.ActualWidth - 72) / (widest * DocDipsPerPoint) * 100;
        _docZoom = Math.Clamp(percent, 20, 400);
        DocSizePages();
        DocDrawMarks();
        return DocDrawVisible();
    }

    // ---- Mouse ----

    private async Task DocClick(int page, Windows.Foundation.Point at, bool extend, int clicks = 1)
    {
        if (_docs is null || page < 0) { return; }
        var scale = DocScale();
        await DocCall(() => _docs.Click(page, at.X / scale, at.Y / scale, extend, clicks));
    }

    private async Task DocPointerPressed(DocPage page, PointerRoutedEventArgs e)
    {
        _docSurface?.Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(page.Frame);
        if (!point.Properties.IsLeftButtonPressed) { return; }
        e.Handled = true;
        page.Frame.CapturePointer(e.Pointer);
        _docPressed = true;
        var shift = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
        await DocClick(_docPages.IndexOf(page), point.Position, shift);
    }

    /// <summary>A drag selects: one move at a time to the engine, the latest point kept while it works.</summary>
    private async Task DocPointerMoved(DocPage page, PointerRoutedEventArgs e)
    {
        if (!_docPressed) { return; }
        // Over the page under the pointer, as the capture keeps sending to the page pressed.
        var at = e.GetCurrentPoint(page.Frame).Position;
        var index = _docPages.IndexOf(page);
        while (at.Y > page.Frame.Height && index + 1 < _docPages.Count)
        {
            at = new Windows.Foundation.Point(at.X, at.Y - page.Frame.Height - 16);
            page = _docPages[++index];
        }
        while (at.Y < 0 && index > 0)
        {
            page = _docPages[--index];
            at = new Windows.Foundation.Point(at.X, at.Y + page.Frame.Height + 16);
        }
        _docPendingDrag = (index, at);
        if (_docPointerBusy) { return; }
        _docPointerBusy = true;
        try
        {
            while (_docPendingDrag is { } d && _docPressed)
            {
                _docPendingDrag = null;
                await DocClick(d.Page, d.At, true);
            }
        }
        finally
        {
            _docPointerBusy = false;
        }
    }

    private void DocPointerReleased(DocPage page, PointerRoutedEventArgs e)
    {
        _docPressed = false;
        _docPendingDrag = null;
        page.Frame.ReleasePointerCapture(e.Pointer);
    }

    private MenuFlyout DocContextMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += async (_, _) => await act();
            menu.Items.Add(item);
        }
        Add("Taglia", "", () => DocCopy(true));
        Add("Copia", "", () => DocCopy(false));
        Add("Incolla", "", DocPaste);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Seleziona tutto", "", async () => { await DocRun("select.all"); });
        return menu;
    }

    // ---- Clipboard ----

    private async Task DocCopy(bool cut)
    {
        var result = await DocRun(cut ? "edit.cut" : "edit.copy");
        if (result?["text"]?.ToString() is not { Length: > 0 } text) { return; }
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        if (result["html"]?.ToString() is { Length: > 0 } html)
        {
            package.SetHtmlFormat(Windows.ApplicationModel.DataTransfer.HtmlFormatHelper.CreateHtmlFormat(html));
        }
        if (result["rtf"]?.ToString() is { Length: > 0 } rtf) { package.SetRtf(rtf); }
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        _docCopied = text;
    }

    /// <summary>The clipboard pasted at the caret: the engine's own copy while it is still the
    /// one there (its formatting comes along), else the text another program put there.</summary>
    private async Task DocPaste()
    {
        string? text = null;
        try
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) { text = await content.GetTextAsync(); }
        }
        catch (Exception)
        {
            // The clipboard held by another program for a moment: the engine's own copy, if any.
        }
        var parameters = new JsonObject();
        if (text is not null && text.Replace("\r\n", "\n") != _docCopied?.Replace("\r\n", "\n")) { parameters["text"] = text.Replace("\r\n", "\n"); }
        await DocRun("edit.paste", parameters);
    }

    // ---- Keyboard ----

    private static bool DocIsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private async Task DocKey(KeyRoutedEventArgs e)
    {
        if (_docs is null) { return; }
        var ctrl = DocIsDown(VirtualKey.Control);
        var shift = DocIsDown(VirtualKey.Shift);
        var alt = DocIsDown(VirtualKey.Menu);
        if (alt) { return; }
        if (ctrl)
        {
            switch (e.Key)
            {
                case VirtualKey.N: e.Handled = true; await DocNew(); return;
                case VirtualKey.O: e.Handled = true; await DocOpen(); return;
                case VirtualKey.S: e.Handled = true; await DocSave(shift); return;
                case VirtualKey.C: e.Handled = true; await DocCopy(false); return;
                case VirtualKey.X: e.Handled = true; await DocCopy(true); return;
                case VirtualKey.V: e.Handled = true; await DocPaste(); return;
                case VirtualKey.P: e.Handled = true; await DocPrint(); return;
                case VirtualKey.F: e.Handled = true; await DocShowFind(false); return;
                case VirtualKey.K: e.Handled = true; await DocLink(); return;
                case VirtualKey.H: e.Handled = true; await DocShowFind(true); return;
                case VirtualKey.E when shift: e.Handled = true; await DocRun("review.trackChanges"); return;
            }
        }
        if (e.Key == VirtualKey.F12) { e.Handled = true; await DocSave(true); return; }
        if (e.Key == VirtualKey.F3) { e.Handled = true; await DocFind(!shift); return; }
        if (e.Key == VirtualKey.Escape && _docFindBar is { Visibility: Visibility.Visible }) { e.Handled = true; DocHideFind(); return; }
        var name = e.Key switch
        {
            VirtualKey.Enter => "Enter",
            VirtualKey.Back => "Back",
            VirtualKey.Delete => "Delete",
            VirtualKey.Tab => "Tab",
            VirtualKey.Left => "Left",
            VirtualKey.Right => "Right",
            VirtualKey.Up => "Up",
            VirtualKey.Down => "Down",
            VirtualKey.Home => "Home",
            VirtualKey.End => "End",
            VirtualKey.PageUp => "PageUp",
            VirtualKey.PageDown => "PageDown",
            >= VirtualKey.A and <= VirtualKey.Z when ctrl => e.Key.ToString(),
            _ => null,
        };
        if (name is null) { return; }
        e.Handled = true;
        try
        {
            var r = await _docs.Key(name, shift, ctrl);
            await DocApply(r?["view"]);
        }
        catch (EngineException ex)
        {
            DocSay(ex.Message);
        }
    }

    private async Task DocChar(char c, CharacterReceivedRoutedEventArgs e)
    {
        if (_docs is null || char.IsControl(c) || DocIsDown(VirtualKey.Control) && !DocIsDown(VirtualKey.Menu)) { return; }
        e.Handled = true;
        await DocCall(() => _docs.Type(c.ToString()));
    }

    // ---- Files ----

    private async Task<bool> DocMayLeave()
    {
        if (_docView?["dirty"]?.GetValue<bool>() != true) { return true; }
        var dialog = new ContentDialog
        {
            Title = "Salvare le modifiche?",
            Content = "Il documento ha modifiche non salvate.",
            PrimaryButtonText = "Salva",
            SecondaryButtonText = "Non salvare",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        switch (await dialog.ShowAsync())
        {
            case ContentDialogResult.Primary: return await DocSave(false);
            case ContentDialogResult.Secondary: return true;
            default: return false;
        }
    }

    private async Task DocNew()
    {
        if (_docs is null || !await DocMayLeave()) { return; }
        _docPath = null;
        await DocCall(() => _docs.New(_look.DocPaper, _look.DocFont, _look.DocFontSize));
    }

    private async Task DocOpen()
    {
        if (_docs is null || !await DocMayLeave()) { return; }
        var path = await PickOpen(".docx", ".doc", ".dotx", ".odt", ".rtf", ".txt", ".md", ".html", ".htm");
        if (path is null) { return; }
        await DocOpenPath(path, asked: true);
    }

    /// <summary>A file opened, picked here or from Explorer (then asked first about unsaved changes).</summary>
    private async Task DocOpenPath(string path, bool asked = false)
    {
        if (_docs is null || (!asked && !await DocMayLeave())) { return; }
        try
        {
            var view = await _docs.Open(path);
            _docPath = path;
            await DocApply(view);
        }
        catch (EngineException e)
        {
            DocSay("Non aperto: " + e.Message);
        }
    }

    /// <summary>Saved where it came from when that is a file it can write back to (.docx, .odt,
    /// .rtf, .txt), else asked where; Word format by default.</summary>
    private async Task<bool> DocSave(bool asNew)
    {
        if (_docs is null) { return false; }
        var writable = new[] { ".docx", ".odt", ".rtf", ".txt", ".md" };
        var path = asNew || _docPath is null || !writable.Contains(System.IO.Path.GetExtension(_docPath).ToLowerInvariant()) ? null : _docPath;
        if (path is null)
        {
            // The format chosen in Settings first.
            var kinds = new[] { ("Documento di Word", ".docx"), ("Testo OpenDocument", ".odt"), ("Rich Text Format", ".rtf"), ("Testo semplice", ".txt") };
            path = await DocPickSave(kinds.OrderBy(k => k.Item2 == _look.DocFormat ? 0 : 1).ToArray());
            if (path is null) { return false; }
        }
        try
        {
            await DocApply(await _docs.Save(path));
            _docPath = path;
            DocStatusLine();
            return true;
        }
        catch (EngineException e)
        {
            DocSay("Non salvato: " + e.Message);
            return false;
        }
    }

    private async Task DocExportPdf()
    {
        if (_docs is null) { return; }
        var path = await DocPickSave(("Documento PDF", ".pdf"));
        if (path is null) { return; }
        try
        {
            await DocApply(await _docs.Save(path));
            DocSay("Esportato in " + path);
        }
        catch (EngineException e)
        {
            DocSay("Non esportato: " + e.Message);
        }
    }

    private async Task<string?> DocPickSave(params (string Kind, string Extension)[] kinds)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker
        {
            SuggestedFileName = _docPath is null ? "Documento" : System.IO.Path.GetFileNameWithoutExtension(_docPath),
        };
        foreach (var (kind, extension) in kinds) { picker.FileTypeChoices.Add(kind, new List<string> { extension }); }
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private async Task DocPicture()
    {
        var path = await PickOpen(".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff");
        if (path is null) { return; }
        await DocRun("insert.picture", new JsonObject { ["path"] = path });
    }
}
