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
/// Presentazioni: slides on DeckCraft's engine (apps/slides-host). The engine keeps the
/// presentation, hit-tests the mouse and draws every slide as a picture; this view shows the
/// slides down the side and the current one large, draws the selection and the caret over it,
/// hands the keyboard and the mouse to the engine, and keeps the speaker notes under the slide.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Device-independent pixels in a point (96 to the inch against 72).</summary>
    private const double SlideDipsPerPoint = 96.0 / 72.0;

    /// <summary>The thumbnails' width on screen, in device-independent pixels.</summary>
    private const double SlideThumbWidth = 168;

    private SlidesClient? _slides;
    private string? _slPath;
    private JsonNode? _slView;
    /// <summary>The zoom in percent of the slide's real size; null: the slide fits the space.</summary>
    private double? _slZoom;
    private double _slW = 960;
    private double _slH = 540;
    private int _slCurrent;
    private bool _slEditing;
    private ContentControl? _slSurface;
    private ScrollViewer? _slScroll;
    private Grid? _slFrame;
    private Image? _slPicture;
    private Canvas? _slOver;
    private ListView? _slThumbs;
    private TextBox? _slNotes;
    private TextBlock? _slStatus;
    private TextBlock? _slZoomText;
    /// <summary>Set while the view is filled in from the engine, so nothing is sent back.</summary>
    private bool _slShowing;
    /// <summary>What the large slide's picture was drawn from: slide, its key and the scale.</summary>
    private string _slDrawn = "";
    private bool _slDrawing;
    private bool _slThumbsDrawing;
    private bool _slPressed;
    private bool _slPointerBusy;
    private Windows.Foundation.Point? _slPendingDrag;
    private CancellationTokenSource? _slNotesWait;

    /// <summary>One slide in the side list: its picture and the key it was drawn from.</summary>
    private sealed class SlideThumb
    {
        public required Grid Item;
        public required Image Picture;
        public required TextBlock Number;
        public string Key = "";
        public string Drawn = "";
    }

    private readonly List<SlideThumb> _slThumbItems = new();

    private FrameworkElement BuildSlides()
    {
        var root = new Grid { RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(BuildSlidesRibbon());

        var body = new Grid { ColumnSpacing = 8 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SlideThumbWidth + 48) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(SlideThumbList());

        var main = new Grid { RowSpacing = 8 };
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.Children.Add(SlideStage());
        _slNotes = new TextBox
        {
            PlaceholderText = "Fai clic per aggiungere le note",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 88,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_slNotes, ScrollBarVisibility.Auto);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_slNotes, "Note del relatore");
        _slNotes.TextChanged += (_, _) => SlideNotesChanged();
        Grid.SetRow(_slNotes, 1);
        main.Children.Add(_slNotes);
        Grid.SetColumn(main, 1);
        body.Children.Add(main);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var status = new Grid();
        _slStatus = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        status.Children.Add(_slStatus);
        status.Children.Add(SlideZoomBar());
        Grid.SetRow(status, 2);
        root.Children.Add(status);
        _ = SlideStart();
        return root;
    }

    /// <summary>The slides down the side, numbered, the current one selected.</summary>
    private FrameworkElement SlideThumbList()
    {
        _slThumbs = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            Padding = new Thickness(0, 4, 0, 4),
            Background = Res("LayerFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_slThumbs, "Diapositive");
        _slThumbs.SelectionChanged += async (_, _) =>
        {
            if (_slShowing || _slThumbs.SelectedIndex < 0 || _slThumbs.SelectedIndex == _slCurrent) { return; }
            await SlideRun("slide.go", new JsonObject { ["index"] = _slThumbs.SelectedIndex });
        };
        _slThumbs.ContextFlyout = SlideMenu();
        _slThumbs.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Delete) { e.Handled = true; await SlideRun("slide.delete"); }
        };
        return _slThumbs;
    }

    /// <summary>What a slide's menu offers, in the side list and on the slide itself.</summary>
    private MenuFlyout SlideMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += async (_, _) => await act();
            menu.Items.Add(item);
        }
        Add("Nuova diapositiva", "\uE710", () => SlideRun("slide.new"));
        Add("Duplica diapositiva", "\uE8C8", () => SlideRun("slide.duplicate"));
        Add("Elimina diapositiva", "\uE74D", () => SlideRun("slide.delete"));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Nascondi o mostra diapositiva", "\uED1A", SlideToggleHidden);
        return menu;
    }

    /// <summary>The current slide, large, with the selection and the caret drawn over it.</summary>
    private FrameworkElement SlideStage()
    {
        _slPicture = new Image { Stretch = Stretch.Fill };
        _slOver = new Canvas { IsHitTestVisible = false };
        _slFrame = new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24),
            Shadow = new ThemeShadow(),
            Translation = new System.Numerics.Vector3(0, 0, 8),
        };
        _slFrame.Children.Add(_slPicture);
        _slFrame.Children.Add(_slOver);
        _slFrame.PointerPressed += async (_, e) => await SlidePointerPressed(e);
        _slFrame.PointerMoved += async (_, e) => await SlidePointerMoved(e);
        _slFrame.PointerReleased += async (_, e) => await SlidePointerReleased(e);
        _slFrame.DoubleTapped += async (_, e) =>
        {
            e.Handled = true;
            var at = e.GetPosition(_slFrame);
            await SlidePointer(new JsonArray { SlideEvent("doubleclick", at, false) });
        };

        _slScroll = new ScrollViewer
        {
            Content = _slFrame,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Res("LayerFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
        };
        _slScroll.SizeChanged += async (_, _) => { SlideSizeFrame(); await SlideDrawCurrent(); };
        // What takes the keyboard: the scroller itself would eat the arrows.
        _slSurface = new ContentControl
        {
            Content = _slScroll,
            IsTabStop = true,
            UseSystemFocusVisuals = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_slSurface, "Diapositiva");
        _slSurface.PreviewKeyDown += async (_, e) => await SlideKey(e);
        _slSurface.CharacterReceived += async (_, e) => await SlideChar(e.Character, e);
        return _slSurface;
    }

    /// <summary>The engine started, with a new presentation.</summary>
    private async Task SlideStart()
    {
        try
        {
            var ready = await TakeReady(_slidesReady);
            _slidesReady = null;
            _slides = ready?.Client ?? SlidesClient.Start(EngineCache("presentazioni"));
            await SlideApply(ready?.State ?? await _slides.New());
            _slSurface?.Focus(FocusState.Programmatic);
            _slStarted = true;
            if (_slPending is { } file) { _slPending = null; await SlideOpenPath(file); }
        }
        catch (Exception e)
        {
            SlideSay("Il motore delle presentazioni non si è avviato: " + e.Message);
        }
    }

    private void SlideSay(string text)
    {
        if (_slStatus is not null) { _slStatus.Text = text; }
    }

    /// <summary>One of DeckCraft's commands; the view drawn again from its answer.</summary>
    private async Task SlideRun(string id, JsonObject? parameters = null)
    {
        if (_slides is null) { return; }
        await SlideCall(async () => (await _slides.Run(id, parameters))?["view"]);
        _slSurface?.Focus(FocusState.Programmatic);
    }

    /// <summary>A request whose answer is the view; false (and said) when the engine refused it.</summary>
    private async Task<bool> SlideCall(Func<Task<JsonNode?>> call)
    {
        try
        {
            await SlideApply(await call());
            return true;
        }
        catch (EngineException e)
        {
            SlideSay(e.Message);
            return false;
        }
    }

    /// <summary>The engine's view on screen: the side list, the slide's size, the selection, the
    /// caret, the ribbon's state and the notes; then the pictures that changed drawn again.</summary>
    private async Task SlideApply(JsonNode? view)
    {
        if (view is null || _slThumbs is null) { return; }
        _slView = view;
        var slides = view["slides"]?.AsArray() ?? new JsonArray();
        var current = view["current"]?.GetValue<int>() ?? 0;
        var w = view["width"]?.GetValue<double>() ?? 960;
        var h = view["height"]?.GetValue<double>() ?? 540;
        var sizeChanged = Math.Abs(w - _slW) > 0.01 || Math.Abs(h - _slH) > 0.01;
        var slideChanged = current != _slCurrent;
        _slW = w;
        _slH = h;
        _slCurrent = current;
        _slEditing = view["editing"]?.GetValue<bool>() ?? false;
        _slShowing = true;
        try
        {
            while (_slThumbItems.Count > slides.Count)
            {
                _slThumbItems.RemoveAt(_slThumbItems.Count - 1);
                _slThumbs.Items.RemoveAt(_slThumbs.Items.Count - 1);
            }
            while (_slThumbItems.Count < slides.Count)
            {
                var thumb = SlideMakeThumb(_slThumbItems.Count);
                _slThumbItems.Add(thumb);
                _slThumbs.Items.Add(thumb.Item);
            }
            for (var i = 0; i < slides.Count; i++)
            {
                var t = _slThumbItems[i];
                t.Key = slides[i]?["key"]?.GetValue<string>() ?? "";
                t.Picture.Width = SlideThumbWidth;
                t.Picture.Height = SlideThumbWidth * _slH / _slW;
                t.Picture.Opacity = slides[i]?["hidden"]?.GetValue<bool>() == true ? 0.45 : 1.0;
                if (sizeChanged) { t.Drawn = ""; }
            }
            if (current >= 0 && current < _slThumbs.Items.Count && _slThumbs.SelectedIndex != current)
            {
                _slThumbs.SelectedIndex = current;
                _slThumbs.ScrollIntoView(_slThumbs.Items[current]);
            }
            var notes = view["notes"]?.GetValue<string>() ?? "";
            if (_slNotes is not null && (slideChanged || _slNotes.FocusState == FocusState.Unfocused) && _slNotes.Text != notes)
            {
                _slNotesWait?.Cancel();
                _slNotes.Text = notes;
            }
            SlideShowFormat(view["format"]);
            SlideShowTool(view["tool"]?.GetValue<string>() ?? "select");
        }
        finally
        {
            _slShowing = false;
        }
        if (sizeChanged) { SlideSizeFrame(); }
        SlideDrawMarks(view);
        SlideStatus();
        await SlideDrawCurrent();
        _ = SlideDrawThumbs();
    }

    private SlideThumb SlideMakeThumb(int index)
    {
        var number = new TextBlock
        {
            Text = (index + 1).ToString(),
            Style = TextStyle("CaptionTextBlockStyle"),
            Width = 20,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var picture = new Image { Stretch = Stretch.Fill, Width = SlideThumbWidth, Height = SlideThumbWidth * 9 / 16 };
        var border = new Border
        {
            Child = picture,
            Background = new SolidColorBrush(Microsoft.UI.Colors.White),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
        };
        var item = new Grid { ColumnSpacing = 6, Padding = new Thickness(0, 4, 0, 4) };
        item.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        item.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        item.Children.Add(number);
        Grid.SetColumn(border, 1);
        item.Children.Add(border);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, $"Diapositiva {index + 1}");
        return new SlideThumb { Item = item, Picture = picture, Number = number };
    }

    private void SlideStatus()
    {
        var count = _slThumbItems.Count;
        var dirty = _slView?["dirty"]?.GetValue<bool>() ?? false;
        var name = _slPath is null ? "Presentazione nuova" : System.IO.Path.GetFileName(_slPath);
        SlideSay($"Diapositiva {Math.Min(_slCurrent + 1, count)} di {count} · {name}{(dirty ? " (modificata)" : "")}");
    }

    /// <summary>Screen pixels (device-independent) per slide point, now.</summary>
    private double SlideScale()
    {
        if (_slZoom is double z) { return SlideDipsPerPoint * z / 100.0; }
        if (_slScroll is null || _slScroll.ActualWidth <= 0) { return SlideDipsPerPoint * 0.6; }
        var fit = Math.Min((_slScroll.ActualWidth - 56) / _slW, (_slScroll.ActualHeight - 56) / _slH);
        return Math.Max(0.05, fit);
    }

    private void SlideSizeFrame()
    {
        if (_slFrame is null) { return; }
        var scale = SlideScale();
        _slFrame.Width = _slW * scale;
        _slFrame.Height = _slH * scale;
        if (_slZoomText is not null) { _slZoomText.Text = $"{Math.Round(scale / SlideDipsPerPoint * 100)}%"; }
        if (_slView is not null) { SlideDrawMarks(_slView); }
    }

    /// <summary>The selected shapes' boxes with their handles, and the caret, over the slide.</summary>
    private void SlideDrawMarks(JsonNode view)
    {
        if (_slOver is null) { return; }
        _slOver.Children.Clear();
        var scale = SlideScale();
        var accent = new SolidColorBrush((Windows.UI.Color)Application.Current.Resources["SystemAccentColor"]);
        var white = new SolidColorBrush(Microsoft.UI.Colors.White);
        foreach (var s in view["shapes"]?.AsArray() ?? new JsonArray())
        {
            if (s is null) { continue; }
            var x = (s["x"]?.GetValue<double>() ?? 0) * scale;
            var y = (s["y"]?.GetValue<double>() ?? 0) * scale;
            var w = Math.Max(1, (s["w"]?.GetValue<double>() ?? 0) * scale);
            var h = Math.Max(1, (s["h"]?.GetValue<double>() ?? 0) * scale);
            var rot = s["rot"]?.GetValue<double>() ?? 0;
            // The box in its own frame, turned about its centre as the shape is.
            var box = new Canvas { Width = w, Height = h, RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5) };
            box.RenderTransform = new RotateTransform { Angle = rot };
            var outline = new Rectangle { Width = w, Height = h, Stroke = accent, StrokeThickness = 1 };
            if (_slEditing) { outline.StrokeDashArray = new DoubleCollection { 4, 2 }; }
            box.Children.Add(outline);
            if (!_slEditing)
            {
                foreach (var (hx, hy) in new[] { (0.0, 0.0), (w / 2, 0.0), (w, 0.0), (w, h / 2), (w, h), (w / 2, h), (0.0, h), (0.0, h / 2) })
                {
                    var handle = new Ellipse { Width = 8, Height = 8, Fill = white, Stroke = accent, StrokeThickness = 1 };
                    Canvas.SetLeft(handle, hx - 4);
                    Canvas.SetTop(handle, hy - 4);
                    box.Children.Add(handle);
                }
                // The rotation handle, 20 points above the top edge as the engine places it.
                var lift = 20 * scale;
                var turn = new Ellipse { Width = 10, Height = 10, Fill = white, Stroke = accent, StrokeThickness = 1 };
                Canvas.SetLeft(turn, w / 2 - 5);
                Canvas.SetTop(turn, -lift - 5);
                box.Children.Add(turn);
            }
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            _slOver.Children.Add(box);
        }
        if (view["caret"] is JsonObject c)
        {
            _slOver.Children.Add(new Line
            {
                X1 = (c["x1"]?.GetValue<double>() ?? 0) * scale,
                Y1 = (c["y1"]?.GetValue<double>() ?? 0) * scale,
                X2 = (c["x2"]?.GetValue<double>() ?? 0) * scale,
                Y2 = (c["y2"]?.GetValue<double>() ?? 0) * scale,
                Stroke = new SolidColorBrush(Microsoft.UI.Colors.Black),
                StrokeThickness = 1.5,
            });
        }
    }

    /// <summary>The large slide drawn by the engine, until its picture is of the slide as it is
    /// now, at the size it's shown.</summary>
    private async Task SlideDrawCurrent()
    {
        if (_slides is null || _slPicture is null || _slFrame is null || _slDrawing) { return; }
        _slDrawing = true;
        try
        {
            while (true)
            {
                var i = _slCurrent;
                if (i < 0 || i >= _slThumbItems.Count) { _slPicture.Source = null; break; }
                var raster = (_slFrame.XamlRoot?.RasterizationScale ?? 1.0) * SlideScale();
                var want = $"{i}|{_slThumbItems[i].Key}|{raster:F3}";
                if (want == _slDrawn) { break; }
                var bitmap = await SlideBitmap(i, raster, true);
                if (bitmap is null) { break; }
                _slPicture.Source = bitmap;
                _slDrawn = want;
            }
        }
        catch (Exception e) when (e is EngineException or IOException)
        {
            SlideSay("Diapositiva non disegnata: " + e.Message);
        }
        finally
        {
            _slDrawing = false;
        }
    }

    /// <summary>The side list's pictures that are older than their slides, drawn again in turn.</summary>
    private async Task SlideDrawThumbs()
    {
        if (_slides is null || _slThumbsDrawing) { return; }
        _slThumbsDrawing = true;
        try
        {
            for (var i = 0; i < _slThumbItems.Count; i++)
            {
                var t = _slThumbItems[i];
                t.Number.Text = (i + 1).ToString();
                if (t.Drawn == t.Key) { continue; }
                var key = t.Key;
                var raster = (t.Item.XamlRoot?.RasterizationScale ?? 1.0) * SlideThumbWidth / _slW;
                var bitmap = await SlideBitmap(i, raster, false);
                if (bitmap is null || !ReferenceEquals(_slThumbItems.ElementAtOrDefault(i), t)) { continue; }
                t.Picture.Source = bitmap;
                t.Drawn = key;
                // The large slide first whenever it is behind: a typed letter shows at once.
                await SlideDrawCurrent();
                i = -1;
            }
        }
        catch (Exception e) when (e is EngineException or IOException)
        {
            SlideSay("Miniatura non disegnata: " + e.Message);
        }
        finally
        {
            _slThumbsDrawing = false;
        }
    }

    /// <summary>Slide <paramref name="i"/> drawn at <paramref name="scale"/> pixels per point.</summary>
    private async Task<WriteableBitmap?> SlideBitmap(int i, double scale, bool edit)
    {
        if (_slides is null) { return null; }
        var r = await _slides.Render(i, scale, edit);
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

    private FrameworkElement SlideZoomBar()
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
        bar.Children.Add(Small("\uE71F", "Riduci", () => SlideZoomBy(-10)));
        _slZoomText = new TextBlock { Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Style = TextStyle("CaptionTextBlockStyle") };
        bar.Children.Add(_slZoomText);
        bar.Children.Add(Small("\uE710", "Ingrandisci", () => SlideZoomBy(10)));
        bar.Children.Add(Small("\uE9A6", "Adatta alla finestra", () => { _slZoom = null; return SlideZoomed(); }));
        return bar;
    }

    private Task SlideZoomBy(int by)
    {
        var now = Math.Round(SlideScale() / SlideDipsPerPoint * 100 / 10) * 10;
        _slZoom = Math.Clamp(now + by, 10, 400);
        return SlideZoomed();
    }

    private async Task SlideZoomed()
    {
        SlideSizeFrame();
        await SlideDrawCurrent();
    }

    /// <summary>A pointer event at <paramref name="at"/> (on the slide, in screen pixels) in slide points.</summary>
    private JsonObject SlideEvent(string kind, Windows.Foundation.Point at, bool shift, bool ctrl = false)
    {
        var scale = SlideScale();
        return new JsonObject { ["kind"] = kind, ["x"] = at.X / scale, ["y"] = at.Y / scale, ["shift"] = shift, ["ctrl"] = ctrl };
    }

    private async Task SlidePointer(JsonArray events)
    {
        if (_slides is null) { return; }
        // About four screen pixels, in points: how near a handle a press still takes it.
        var tol = 4 / SlideScale();
        await SlideCall(() => _slides.Pointer(events, tol));
    }

    private async Task SlidePointerPressed(PointerRoutedEventArgs e)
    {
        if (_slFrame is null) { return; }
        _slSurface?.Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(_slFrame);
        var shift = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
        var ctrl = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Control);
        e.Handled = true;
        if (point.Properties.IsRightButtonPressed)
        {
            await SlidePointer(new JsonArray { SlideEvent("contextclick", point.Position, shift, ctrl) });
            SlideContextMenu().ShowAt(_slFrame, point.Position);
            return;
        }
        if (!point.Properties.IsLeftButtonPressed) { return; }
        _slFrame.CapturePointer(e.Pointer);
        _slPressed = true;
        await SlidePointer(new JsonArray { SlideEvent("down", point.Position, shift, ctrl) });
    }

    /// <summary>A drag: one move at a time to the engine, the latest point kept while it works.</summary>
    private async Task SlidePointerMoved(PointerRoutedEventArgs e)
    {
        if (!_slPressed || _slFrame is null) { return; }
        _slPendingDrag = e.GetCurrentPoint(_slFrame).Position;
        if (_slPointerBusy) { return; }
        _slPointerBusy = true;
        try
        {
            while (_slPendingDrag is { } at && _slPressed)
            {
                _slPendingDrag = null;
                await SlidePointer(new JsonArray { SlideEvent("drag", at, false) });
            }
        }
        finally
        {
            _slPointerBusy = false;
        }
    }

    private async Task SlidePointerReleased(PointerRoutedEventArgs e)
    {
        if (!_slPressed || _slFrame is null) { return; }
        _slPressed = false;
        _slPendingDrag = null;
        _slFrame.ReleasePointerCapture(e.Pointer);
        var at = e.GetCurrentPoint(_slFrame).Position;
        await SlidePointer(new JsonArray { SlideEvent("up", at, e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift)) });
    }

    /// <summary>The menu of what's under the pointer on the slide.</summary>
    private MenuFlyout SlideContextMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            item.Click += async (_, _) => await act();
            menu.Items.Add(item);
        }
        var shapes = _slView?["shapes"]?.AsArray().Count ?? 0;
        if (shapes > 0)
        {
            Add("Taglia", "\uE8C6", () => SlideRun("edit.cut"));
            Add("Copia", "\uE8C8", () => SlideRun("edit.copy"));
        }
        Add("Incolla", "\uE77F", () => SlideRun("edit.paste"));
        if (shapes > 0)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Porta in primo piano", "\uE746", () => SlideRun("arrange.bringToFront"));
            Add("Porta in secondo piano", "\uE747", () => SlideRun("arrange.sendToBack"));
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Elimina", "\uE74D", () => SlideRun("edit.delete"));
        }
        else
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Nuova diapositiva", "\uE710", () => SlideRun("slide.new"));
        }
        return menu;
    }

    private async Task SlideToggleHidden()
    {
        var hidden = _slView?["slides"]?[_slCurrent]?["hidden"]?.GetValue<bool>() ?? false;
        await SlideRun("slide.hide", new JsonObject { ["hidden"] = !hidden });
    }

    /// <summary>The notes typed under the slide, sent once typing pauses.</summary>
    private async void SlideNotesChanged()
    {
        if (_slShowing || _slNotes is null || _slides is null) { return; }
        _slNotesWait?.Cancel();
        var wait = _slNotesWait = new CancellationTokenSource();
        try { await Task.Delay(400, wait.Token); }
        catch (TaskCanceledException) { return; }
        var text = _slNotes.Text.Replace("\r\n", "\n").Replace('\r', '\n');
        try
        {
            var view = await _slides.Notes(text);
            // Only the parts the notes change: the box keeps what's being typed in it.
            if (view is not null)
            {
                _slView = view;
                SlideStatus();
            }
        }
        catch (EngineException e)
        {
            SlideSay("Note non salvate: " + e.Message);
        }
    }

    private static bool SlideIsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>The keys of a presentation program: shortcuts here, the rest to the engine, which
    /// moves the caret while text is edited and the selection or the slide otherwise. Taken
    /// before the window's own shortcuts (Ctrl+N is a new presentation here, not a new message).</summary>
    private async Task SlideKey(KeyRoutedEventArgs e)
    {
        if (_slides is null) { return; }
        var ctrl = SlideIsDown(VirtualKey.Control);
        var shift = SlideIsDown(VirtualKey.Shift);
        var alt = SlideIsDown(VirtualKey.Menu);
        string? command = null;
        if (ctrl && !alt)
        {
            switch (e.Key)
            {
                case VirtualKey.N: e.Handled = true; await SlideNew(); return;
                case VirtualKey.O: e.Handled = true; await SlideOpen(); return;
                case VirtualKey.S: e.Handled = true; await SlideSave(shift); return;
                case VirtualKey.M: command = "slide.new"; break;
                case VirtualKey.D: command = _slEditing ? null : "edit.duplicate"; break;
                case VirtualKey.Z: command = "edit.undo"; break;
                case VirtualKey.Y: command = "edit.redo"; break;
                case VirtualKey.C: command = "edit.copy"; break;
                case VirtualKey.X: command = "edit.cut"; break;
                case VirtualKey.V: command = "edit.paste"; break;
                case VirtualKey.B: command = "format.bold"; break;
                case VirtualKey.I: command = "format.italic"; break;
                case VirtualKey.U: command = "format.underline"; break;
                case VirtualKey.E: command = "format.alignCenter"; break;
                case VirtualKey.L: command = "format.alignLeft"; break;
                case VirtualKey.R: command = "format.alignRight"; break;
                case VirtualKey.J: command = "format.justify"; break;
                case VirtualKey.A: command = _slEditing ? "text.selectAll" : "edit.selectAll"; break;
            }
            if (command is not null)
            {
                e.Handled = true;
                await SlideRun(command);
                return;
            }
        }
        if (e.Key == VirtualKey.F5)
        {
            e.Handled = true;
            await SlideShowStart(shift ? _slCurrent : 0);
            return;
        }
        if (e.Key == VirtualKey.F12) { e.Handled = true; await SlideSave(true); return; }
        var name = e.Key switch
        {
            VirtualKey.Enter => "Enter",
            VirtualKey.Escape => "Escape",
            VirtualKey.Back => "Backspace",
            VirtualKey.Delete => "Delete",
            VirtualKey.Tab => "Tab",
            VirtualKey.Left => "ArrowLeft",
            VirtualKey.Right => "ArrowRight",
            VirtualKey.Up => "ArrowUp",
            VirtualKey.Down => "ArrowDown",
            VirtualKey.Home => "Home",
            VirtualKey.End => "End",
            VirtualKey.PageUp => "PageUp",
            VirtualKey.PageDown => "PageDown",
            VirtualKey.F2 => "F2",
            _ => null,
        };
        if (name is null)
        {
            // Any other Ctrl key stays here too: the mail's shortcuts aren't for a presentation.
            if (ctrl && !alt) { e.Handled = true; }
            return;
        }
        e.Handled = true;
        try
        {
            var r = await _slides.Key(name, shift, ctrl, alt);
            await SlideApply(r?["view"]);
        }
        catch (EngineException ex)
        {
            SlideSay(ex.Message);
        }
    }

    /// <summary>A character typed: into the text being edited; on one selected shape, its text is
    /// replaced by what's typed, as in other presentation programs.</summary>
    private async Task SlideChar(char c, CharacterReceivedRoutedEventArgs e)
    {
        if (_slides is null || char.IsControl(c)) { return; }
        e.Handled = true;
        if (!_slEditing)
        {
            var shapes = _slView?["shapes"]?.AsArray().Count ?? 0;
            if (shapes != 1) { return; }
            try
            {
                await _slides.Run("text.edit");
                await _slides.Run("text.selectAll");
            }
            catch (EngineException ex)
            {
                // A picture or a line: there's no text to type in.
                SlideSay(ex.Message);
                return;
            }
        }
        await SlideCall(() => _slides.Type(c.ToString()));
    }

    /// <summary>Unsaved changes saved, left, or the step called off: false when called off.</summary>
    private async Task<bool> SlideMayLeave()
    {
        if (_slView?["dirty"]?.GetValue<bool>() != true) { return true; }
        var dialog = new ContentDialog
        {
            Title = "Salvare le modifiche?",
            Content = "La presentazione ha modifiche non salvate.",
            PrimaryButtonText = "Salva",
            SecondaryButtonText = "Non salvare",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        switch (await dialog.ShowAsync())
        {
            case ContentDialogResult.Primary: return await SlideSave(false);
            case ContentDialogResult.Secondary: return true;
            default: return false;
        }
    }

    private async Task SlideNew()
    {
        if (_slides is null || !await SlideMayLeave()) { return; }
        if (await SlideCall(() => _slides.New())) { _slPath = null; SlideStatus(); }
    }

    private async Task SlideOpen()
    {
        if (_slides is null || !await SlideMayLeave()) { return; }
        var path = await PickOpen(".pptx", ".ppsx", ".potx", ".ppt", ".pps", ".pot");
        if (path is null) { return; }
        await SlideOpenPath(path, asked: true);
    }

    /// <summary>A file opened, picked here or from Explorer (then asked first about unsaved changes).</summary>
    private async Task SlideOpenPath(string path, bool asked = false)
    {
        if (_slides is null || (!asked && !await SlideMayLeave())) { return; }
        try
        {
            var view = await _slides.Open(path);
            _slPath = path;
            await SlideApply(view);
            var lost = view?["lostSlides"]?.GetValue<int>() ?? 0;
            if (lost > 0) { SlideSay($"{lost} {(lost == 1 ? "diapositiva non si è potuta leggere ed è stata lasciata fuori" : "diapositive non si sono potute leggere e sono state lasciate fuori")}."); }
        }
        catch (EngineException e)
        {
            SlideSay("Non aperta: " + e.Message);
        }
    }

    /// <summary>Saved as .pptx (asked where when it has no file yet); false when not saved.</summary>
    private async Task<bool> SlideSave(bool asNew)
    {
        if (_slides is null) { return false; }
        var path = asNew || _slPath is null || !_slPath.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) ? null : _slPath;
        if (path is null)
        {
            path = await SlidePickSave("Presentazione PowerPoint", ".pptx");
            if (path is null) { return false; }
        }
        try
        {
            await SlideApply((await _slides.Save(path))?["view"]);
            _slPath = path;
            SlideStatus();
            SlideSay("Salvata in " + path);
            return true;
        }
        catch (EngineException e)
        {
            SlideSay("Non salvata: " + e.Message);
            return false;
        }
    }

    private async Task SlideExportPdf()
    {
        if (_slides is null) { return; }
        var path = await SlidePickSave("Documento PDF", ".pdf");
        if (path is null) { return; }
        try
        {
            await _slides.Save(path);
            SlideSay("Esportata in " + path);
            await OpenFile(path);
        }
        catch (EngineException e)
        {
            SlideSay("Non esportata: " + e.Message);
        }
    }

    private async Task<string?> SlidePickSave(string kind, string extension)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker
        {
            SuggestedFileName = _slPath is null ? "Presentazione" : System.IO.Path.GetFileNameWithoutExtension(_slPath),
        };
        picker.FileTypeChoices.Add(kind, new List<string> { extension });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private async Task SlidePicture()
    {
        var path = await PickOpen(".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff");
        if (path is null) { return; }
        await SlideRun("insert.picture", new JsonObject { ["path"] = path });
    }

    /// <summary>The pointer's tool: a text box or a shape is drawn by dragging on the slide.</summary>
    private async Task SlideTool(string tool)
    {
        if (_slides is null) { return; }
        await SlideCall(() => _slides.Tool(tool));
        SlideSay(tool == "select" ? "" : "Trascina sulla diapositiva per disegnarla.");
        _slSurface?.Focus(FocusState.Programmatic);
    }
}
