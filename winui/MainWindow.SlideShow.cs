using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.System;

namespace Email;

/// <summary>
/// The slide show: a window of its own, full screen, black around the slides, each drawn by the
/// engine at the screen's own resolution. Arrows, Space, Page Up/Down and the mouse go back and
/// forth; Esc ends it. Hidden slides are left out. Transitions and animations aren't played yet.
/// </summary>
public sealed partial class MainWindow
{
    private Window? _slShow;

    private async Task SlideShowStart(int from)
    {
        if (_slides is null || _slThumbItems.Count == 0) { return; }
        _slShow?.Close();
        var order = new List<int>();
        var slides = _slView?["slides"]?.AsArray() ?? new JsonArray();
        for (var i = 0; i < slides.Count; i++)
        {
            if (slides[i]?["hidden"]?.GetValue<bool>() != true || i == from) { order.Add(i); }
        }
        if (order.Count == 0) { return; }
        var at = Math.Max(0, order.FindIndex(i => i >= from));

        var picture = new Image { Stretch = Stretch.Uniform };
        var end = new TextBlock
        {
            Text = "Fine della presentazione. Fai clic o premi Esc per uscire.",
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 24, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        var stage = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Black) };
        stage.Children.Add(picture);
        stage.Children.Add(end);
        var surface = new ContentControl
        {
            Content = stage,
            IsTabStop = true,
            UseSystemFocusVisuals = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        var window = new Window { Title = "Presentazione", Content = surface };
        _slShow = window;
        window.AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        window.Closed += (_, _) => { if (ReferenceEquals(_slShow, window)) { _slShow = null; } };

        // Pictures already drawn for this show, by slide, at the screen's size.
        var drawn = new Dictionary<int, WriteableBitmap>();
        var busy = false;

        double Scale()
        {
            var area = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).OuterBounds;
            return Math.Min(area.Width / _slW, area.Height / _slH);
        }

        async Task<WriteableBitmap?> Picture(int slide)
        {
            if (drawn.TryGetValue(slide, out var b)) { return b; }
            b = await SlideBitmap(slide, Scale(), false);
            if (b is not null) { drawn[slide] = b; }
            return b;
        }

        async Task Show()
        {
            if (busy) { return; }
            busy = true;
            try
            {
                if (at >= order.Count)
                {
                    picture.Source = null;
                    end.Visibility = Visibility.Visible;
                    return;
                }
                end.Visibility = Visibility.Collapsed;
                picture.Source = await Picture(order[at]);
                // The next one drawn while this one is looked at.
                if (at + 1 < order.Count) { await Picture(order[at + 1]); }
            }
            catch (Exception e) when (e is EngineException or IOException)
            {
                end.Text = "Diapositiva non disegnata: " + e.Message;
                end.Visibility = Visibility.Visible;
            }
            finally
            {
                busy = false;
            }
        }

        async Task Go(int by)
        {
            if (busy) { return; }
            if (at >= order.Count && by > 0) { window.Close(); return; }
            at = Math.Clamp(at + by, 0, order.Count);
            await Show();
        }

        surface.KeyDown += async (_, e) =>
        {
            e.Handled = true;
            switch (e.Key)
            {
                case VirtualKey.Right or VirtualKey.Down or VirtualKey.Space or VirtualKey.Enter or VirtualKey.PageDown or VirtualKey.N:
                    await Go(1);
                    break;
                case VirtualKey.Left or VirtualKey.Up or VirtualKey.Back or VirtualKey.PageUp or VirtualKey.P:
                    await Go(-1);
                    break;
                case VirtualKey.Home:
                    at = 0;
                    await Show();
                    break;
                case VirtualKey.End:
                    at = order.Count - 1;
                    await Show();
                    break;
                case VirtualKey.Escape:
                    window.Close();
                    break;
                default:
                    e.Handled = false;
                    break;
            }
        };
        stage.PointerPressed += async (_, e) =>
        {
            var p = e.GetCurrentPoint(stage).Properties;
            e.Handled = true;
            await Go(p.IsRightButtonPressed ? -1 : 1);
        };
        stage.PointerWheelChanged += async (_, e) =>
        {
            e.Handled = true;
            await Go(e.GetCurrentPoint(stage).Properties.MouseWheelDelta > 0 ? -1 : 1);
        };

        window.Activate();
        surface.Focus(FocusState.Programmatic);
        await Show();
    }
}
