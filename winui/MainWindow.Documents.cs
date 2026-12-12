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
/// Documenti: a word processor on WordCraft's engine (apps/docs-host). The engine lays the
/// document out and draws each page as a picture; this view shows the pages, draws the caret and
/// the selection over them, and hands the keyboard and the mouse to the engine's commands.
/// A first trial: the Home tab's basics, more as the engine's commands get their buttons.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Device-independent pixels in a point (96 to the inch against 72).</summary>
    private const double DipsPerPoint = 96.0 / 72.0;

    private DocsClient? _docs;
    private string? _docPath;
    private double _docZoom = 1.0;
    private long _docRevision;
    private ContentControl? _docSurface;
    private ScrollViewer? _docScroll;
    private StackPanel? _docPagesPanel;
    private TextBlock? _docStatus;
    private bool _docDragging;
    private bool _docDragBusy;

    /// <summary>One page on screen: its size in points, its picture, what's drawn over it, and the
    /// revision its picture was drawn from.</summary>
    private sealed class DocPage
    {
        public double W;
        public double H;
        public required Grid Frame;
        public required Image Picture;
        public required Canvas Over;
        public long Drawn = -1;
        public bool Busy;
    }

    private readonly List<DocPage> _docPages = new();

    private FrameworkElement BuildDocuments()
    {
        var root = new Grid { RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Func<Task> Cmd(string id, JsonObject? p = null) => () => DocRun(id, p);
        var ribbon = ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("File", new[]
                {
                    new RibbonItem("Nuovo", "", DocNew),
                    new RibbonItem("Apri", "", DocOpen),
                    new RibbonItem("Salva", "", () => DocSave(false), Small: true),
                    new RibbonItem("Salva con nome", "", () => DocSave(true), Small: true),
                }),
                ("Annulla", new[]
                {
                    new RibbonItem("Annulla", "", Cmd("edit.undo"), Small: true, Tip: "Ctrl+Z"),
                    new RibbonItem("Ripeti", "", Cmd("edit.redo"), Small: true, Tip: "Ctrl+Y"),
                }),
                ("Carattere", new[]
                {
                    new RibbonItem("Grassetto", "", Cmd("format.bold"), Small: true, Tip: "Ctrl+B"),
                    new RibbonItem("Corsivo", "", Cmd("format.italic"), Small: true, Tip: "Ctrl+I"),
                    new RibbonItem("Sottolineato", "", Cmd("format.underline"), Small: true, Tip: "Ctrl+U"),
                }),
                ("Paragrafo", new[]
                {
                    new RibbonItem("Elenco puntato", "", Cmd("para.bullets"), Small: true),
                    new RibbonItem("Elenco numerato", "", Cmd("para.numbering"), Small: true),
                    new RibbonItem("A sinistra", "", Cmd("para.alignLeft"), Small: true),
                    new RibbonItem("Al centro", "", Cmd("para.alignCenter"), Small: true),
                    new RibbonItem("A destra", "", Cmd("para.alignRight"), Small: true),
                    new RibbonItem("Giustificato", "", Cmd("para.justify"), Small: true),
                }),
                ("Zoom", new[]
                {
                    new RibbonItem("Ingrandisci", "", () => DocZoom(0.1), Small: true),
                    new RibbonItem("Riduci", "", () => DocZoom(-0.1), Small: true),
                    new RibbonItem("100%", "", () => DocZoom(1.0 - _docZoom), Small: true),
                }),
            }),
        });
        root.Children.Add(ribbon);

        _docPagesPanel = new StackPanel { Spacing = 16, Padding = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center };
        _docScroll = new ScrollViewer
        {
            Content = _docPagesPanel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"],
            CornerRadius = new CornerRadius(8),
        };
        _docScroll.ViewChanged += (_, _) => _ = DocDrawVisible();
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
        root.Children.Add(_docSurface);

        _docStatus = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), Margin = new Thickness(8, 0, 8, 0) };
        Grid.SetRow(_docStatus, 2);
        root.Children.Add(_docStatus);
        _ = DocStart();
        return root;
    }

    /// <summary>The engine started, with an empty document.</summary>
    private async Task DocStart()
    {
        try
        {
            var cache = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Email", "documenti");
            _docs = DocsClient.Start(cache);
            await DocApply(await _docs.New());
            _docSurface?.Focus(FocusState.Programmatic);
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

    private async Task DocNew()
    {
        if (_docs is null) { return; }
        _docPath = null;
        await DocCall(() => _docs.New());
    }

    private async Task DocOpen()
    {
        if (_docs is null) { return; }
        var path = await PickOpen(".docx", ".odt", ".doc", ".rtf", ".txt", ".md", ".html");
        if (path is null) { return; }
        if (await DocCall(() => _docs.Open(path))) { _docPath = path; }
    }

    private async Task DocSave(bool asNew)
    {
        if (_docs is null) { return; }
        var path = asNew ? null : _docPath;
        if (path is null)
        {
            var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = _docPath is null ? "Documento" : System.IO.Path.GetFileNameWithoutExtension(_docPath) };
            picker.FileTypeChoices.Add("Documento Word", new List<string> { ".docx" });
            picker.FileTypeChoices.Add("Documento OpenDocument", new List<string> { ".odt" });
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            path = (await picker.PickSaveFileAsync())?.Path;
            if (path is null) { return; }
        }
        try
        {
            await _docs.Save(path);
            _docPath = path;
            DocSay("Salvato in " + path);
        }
        catch (EngineException e)
        {
            DocSay("Non salvato: " + e.Message);
        }
    }

    private async Task DocZoom(double by)
    {
        _docZoom = Math.Clamp(Math.Round(_docZoom + by, 2), 0.5, 3.0);
        foreach (var p in _docPages) { p.Drawn = -1; }
        DocSizePages();
        await DocDrawVisible();
    }

    /// <summary>One of WordCraft's commands; the view drawn again from its answer.</summary>
    private async Task DocRun(string id, JsonObject? parameters = null)
    {
        if (_docs is null) { return; }
        await DocCall(async () => (await _docs.Run(id, parameters))?["view"]);
        _docSurface?.Focus(FocusState.Programmatic);
    }

    /// <summary>A request whose answer is the view; false (and said) when the engine refused it.</summary>
    private async Task<bool> DocCall(Func<Task<JsonNode?>> call)
    {
        try
        {
            await DocApply(await call());
            return true;
        }
        catch (EngineException e)
        {
            DocSay(e.Message);
            return false;
        }
    }

    /// <summary>The engine's view on screen: the pages (made again when their number or sizes
    /// changed), the caret and the selection, and the pages that changed drawn again.</summary>
    private async Task DocApply(JsonNode? view)
    {
        if (view is null || _docPagesPanel is null) { return; }
        var pages = view["pages"]?.AsArray() ?? new JsonArray();
        var same = pages.Count == _docPages.Count;
        for (var i = 0; same && i < pages.Count; i++)
        {
            same = Math.Abs((pages[i]?["w"]?.GetValue<double>() ?? 0) - _docPages[i].W) < 0.01
                && Math.Abs((pages[i]?["h"]?.GetValue<double>() ?? 0) - _docPages[i].H) < 0.01;
        }
        if (!same)
        {
            _docPages.Clear();
            _docPagesPanel.Children.Clear();
            for (var i = 0; i < pages.Count; i++)
            {
                var page = DocMakePage(i, pages[i]?["w"]?.GetValue<double>() ?? 612, pages[i]?["h"]?.GetValue<double>() ?? 792);
                _docPages.Add(page);
                _docPagesPanel.Children.Add(page.Frame);
            }
            DocSizePages();
        }
        _docRevision = view["revision"]?.GetValue<long>() ?? _docRevision;
        DocDrawMarks(view);
        var dirty = view["dirty"]?.GetValue<bool>() ?? false;
        var name = _docPath is null ? "Documento nuovo" : System.IO.Path.GetFileName(_docPath);
        DocSay($"{name}{(dirty ? " (modificato)" : "")} · {_docPages.Count} {(_docPages.Count == 1 ? "pagina" : "pagine")} · {Math.Round(_docZoom * 100)}%");
        // The caret's page first, so a typed letter shows at once; then those on screen.
        if (view["caret"]?["page"]?.GetValue<int>() is int cp && cp >= 0 && cp < _docPages.Count) { await DocDraw(cp); }
        await DocDrawVisible();
    }

    private DocPage DocMakePage(int index, double w, double h)
    {
        var picture = new Image { Stretch = Stretch.Fill };
        var over = new Canvas { IsHitTestVisible = false };
        var frame = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.White) };
        frame.Children.Add(picture);
        frame.Children.Add(over);
        var page = new DocPage { W = w, H = h, Frame = frame, Picture = picture, Over = over };
        frame.PointerPressed += async (_, e) =>
        {
            _docSurface?.Focus(FocusState.Pointer);
            var at = e.GetCurrentPoint(frame).Position;
            var shift = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
            frame.CapturePointer(e.Pointer);
            _docDragging = true;
            e.Handled = true;
            await DocClick(index, at.X, at.Y, shift);
        };
        frame.PointerMoved += async (_, e) =>
        {
            if (!_docDragging || _docDragBusy) { return; }
            var at = e.GetCurrentPoint(frame).Position;
            _docDragBusy = true;
            try { await DocClick(index, at.X, at.Y, true); }
            finally { _docDragBusy = false; }
        };
        frame.PointerReleased += (_, e) =>
        {
            _docDragging = false;
            frame.ReleasePointerCapture(e.Pointer);
        };
        frame.DoubleTapped += async (_, _) => await DocRun("select.word");
        return page;
    }

    private async Task DocClick(int page, double x, double y, bool extend)
    {
        if (_docs is null) { return; }
        var scale = DipsPerPoint * _docZoom;
        try { await DocApply(await _docs.Click(page, x / scale, y / scale, extend)); }
        catch (EngineException) { /* a click beside the text: the caret stays where it was */ }
    }

    /// <summary>The pages' sizes on screen, from their points and the zoom.</summary>
    private void DocSizePages()
    {
        var scale = DipsPerPoint * _docZoom;
        foreach (var p in _docPages)
        {
            p.Frame.Width = p.W * scale;
            p.Frame.Height = p.H * scale;
        }
    }

    /// <summary>The caret and the selection over the pages.</summary>
    private void DocDrawMarks(JsonNode view)
    {
        var scale = DipsPerPoint * _docZoom;
        foreach (var p in _docPages) { p.Over.Children.Clear(); }
        var selectionBrush = new SolidColorBrush((Windows.UI.Color)Application.Current.Resources["SystemAccentColor"]) { Opacity = 0.3 };
        foreach (var r in view["selection"]?.AsArray() ?? new JsonArray())
        {
            if (r?["page"]?.GetValue<int>() is not int pi || pi < 0 || pi >= _docPages.Count) { continue; }
            var rect = new Rectangle
            {
                Width = Math.Max(1, (r["w"]?.GetValue<double>() ?? 0) * scale),
                Height = Math.Max(1, (r["h"]?.GetValue<double>() ?? 0) * scale),
                Fill = selectionBrush,
            };
            Canvas.SetLeft(rect, (r["x"]?.GetValue<double>() ?? 0) * scale);
            Canvas.SetTop(rect, (r["y"]?.GetValue<double>() ?? 0) * scale);
            _docPages[pi].Over.Children.Add(rect);
        }
        if (view["caret"] is { } c && c["page"]?.GetValue<int>() is int cpage && cpage >= 0 && cpage < _docPages.Count)
        {
            var x = (c["x"]?.GetValue<double>() ?? 0) * scale;
            var top = (c["top"]?.GetValue<double>() ?? 0) * scale;
            var height = Math.Max(4, (c["height"]?.GetValue<double>() ?? 12) * scale);
            var caret = new Rectangle { Width = 1.5, Height = height, Fill = new SolidColorBrush(Microsoft.UI.Colors.Black) };
            Canvas.SetLeft(caret, x);
            Canvas.SetTop(caret, top);
            _docPages[cpage].Over.Children.Add(caret);
            _docPages[cpage].Frame.StartBringIntoView(new BringIntoViewOptions
            {
                TargetRect = new Windows.Foundation.Rect(x, top, 2, height),
                AnimationDesired = false,
                VerticalAlignmentRatio = double.NaN,
            });
        }
    }

    /// <summary>The pages on screen whose picture is older than the document, drawn again.</summary>
    private async Task DocDrawVisible()
    {
        if (_docScroll is null) { return; }
        for (var i = 0; i < _docPages.Count; i++)
        {
            var frame = _docPages[i].Frame;
            if (frame.XamlRoot is null) { continue; }
            var top = frame.TransformToVisual(_docScroll).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            if (top + frame.Height < -200 || top > _docScroll.ViewportHeight + 200) { continue; }
            await DocDraw(i);
        }
    }

    /// <summary>Page <paramref name="i"/> drawn by the engine, until its picture is of the
    /// document's latest revision.</summary>
    private async Task DocDraw(int i)
    {
        if (_docs is null || i < 0 || i >= _docPages.Count) { return; }
        var page = _docPages[i];
        if (page.Busy) { return; }
        page.Busy = true;
        try
        {
            while (page.Drawn != _docRevision && ReferenceEquals(_docPages.ElementAtOrDefault(i), page))
            {
                var revision = _docRevision;
                var raster = (page.Frame.XamlRoot?.RasterizationScale ?? 1.0) * DipsPerPoint * _docZoom;
                var r = await _docs.Render(i, raster);
                var path = r?["path"]?.GetValue<string>();
                var w = r?["width"]?.GetValue<int>() ?? 0;
                var h = r?["height"]?.GetValue<int>() ?? 0;
                if (path is null || w <= 0 || h <= 0) { break; }
                var bytes = await File.ReadAllBytesAsync(path);
                if (bytes.Length != w * h * 4) { break; }
                var bitmap = new WriteableBitmap(w, h);
                using (var stream = bitmap.PixelBuffer.AsStream())
                {
                    await stream.WriteAsync(bytes);
                }
                bitmap.Invalidate();
                page.Picture.Source = bitmap;
                page.Drawn = revision;
            }
        }
        catch (Exception e) when (e is EngineException or IOException)
        {
            DocSay("Pagina non disegnata: " + e.Message);
        }
        finally
        {
            page.Busy = false;
        }
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>The keys that move, delete and format, as in other word processors. Taken before
    /// the window's own shortcuts (Ctrl+N is a new document here, not a new message).</summary>
    private async Task DocKey(KeyRoutedEventArgs e)
    {
        var ctrl = IsDown(VirtualKey.Control);
        var shift = IsDown(VirtualKey.Shift);
        var extend = new JsonObject { ["extend"] = shift };
        string? id = null;
        JsonObject? p = null;
        switch (e.Key)
        {
            case VirtualKey.Left: id = ctrl ? "caret.wordLeft" : "caret.left"; p = extend; break;
            case VirtualKey.Right: id = ctrl ? "caret.wordRight" : "caret.right"; p = extend; break;
            case VirtualKey.Up: id = ctrl ? "caret.paraUp" : "caret.up"; p = extend; break;
            case VirtualKey.Down: id = ctrl ? "caret.paraDown" : "caret.down"; p = extend; break;
            case VirtualKey.Home: id = ctrl ? "caret.docStart" : "caret.home"; p = extend; break;
            case VirtualKey.End: id = ctrl ? "caret.docEnd" : "caret.end"; p = extend; break;
            case VirtualKey.PageUp: id = "caret.pageUp"; p = extend; break;
            case VirtualKey.PageDown: id = "caret.pageDown"; p = extend; break;
            case VirtualKey.Back: id = ctrl ? "text.deleteWordBack" : "text.backspace"; break;
            case VirtualKey.Delete: id = ctrl ? "text.deleteWordForward" : "text.delete"; break;
            case VirtualKey.Enter: id = shift ? "text.lineBreak" : ctrl ? "text.pageBreak" : "text.newParagraph"; break;
            case VirtualKey.Tab: id = shift ? "text.backTab" : "text.tab"; break;
            case VirtualKey.A when ctrl: id = "select.all"; break;
            case VirtualKey.Z when ctrl: id = "edit.undo"; break;
            case VirtualKey.Y when ctrl: id = "edit.redo"; break;
            case VirtualKey.B when ctrl: id = "format.bold"; break;
            case VirtualKey.I when ctrl: id = "format.italic"; break;
            case VirtualKey.U when ctrl: id = "format.underline"; break;
            case VirtualKey.E when ctrl: id = "para.alignCenter"; break;
            case VirtualKey.N when ctrl: e.Handled = true; await DocNew(); return;
            case VirtualKey.O when ctrl: e.Handled = true; await DocOpen(); return;
            case VirtualKey.S when ctrl: e.Handled = true; await DocSave(shift); return;
            case VirtualKey.F12: e.Handled = true; await DocSave(true); return;
        }
        if (id is null)
        {
            // Any other Ctrl key stays here too: the mail's shortcuts aren't for a document.
            if (ctrl && !IsDown(VirtualKey.Menu)) { e.Handled = true; }
            return;
        }
        e.Handled = true;
        await DocRun(id, p);
    }

    /// <summary>A character typed (a letter, a space, what an input method composed).</summary>
    private async Task DocChar(char c, CharacterReceivedRoutedEventArgs e)
    {
        if (_docs is null || char.IsControl(c)) { return; }
        e.Handled = true;
        await DocCall(() => _docs.Type(c.ToString()));
    }
}
