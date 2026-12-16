using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>The app's own windows over the main one, all alike: Impostazioni's size, its ground
/// (Mica, as the main window) and its title bar. The big forms (contact, event, task, memo) and
/// Aggiungi account open in one, not in a dialog over the window or in its work area.</summary>
public sealed partial class MainWindow
{
    /// <summary>Impostazioni's size, which every one of these windows takes.</summary>
    private static readonly Windows.Graphics.SizeInt32 PopupSize = new(1240, 840);

    /// <summary>The form window in front (dialogs it raises go over it, not over the main window).</summary>
    private Window? _popupWindow;
    private bool _popupActive;

    /// <summary>A window like Impostazioni's: its title on the bar, and `host` to put the page in.</summary>
    private (Window Window, Grid Host) NewPopupWindow(string title)
    {
        var w = new Window { Title = title };
        w.SystemBackdrop = new MicaBackdrop();
        w.ExtendsContentIntoTitleBar = true;
        w.AppWindow.TitleBar.PreferredHeightOption = Microsoft.UI.Windowing.TitleBarHeightOption.Tall;
        w.AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        w.AppWindow.Resize(PopupSize);
        var root = new Grid { RequestedTheme = DialogTheme };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var bar = new Grid { Padding = new Thickness(16, 0, 0, 0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        bar.Children.Add(new TextBlock { Text = title, Style = TextStyle("CaptionTextBlockStyle"), VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(bar);
        w.SetTitleBar(bar);
        var host = new Grid();
        Grid.SetRow(host, 1);
        root.Children.Add(host);
        w.Content = root;
        w.Activated += (_, a) =>
        {
            var on = a.WindowActivationState != WindowActivationState.Deactivated;
            if (on) { _popupWindow = w; }
            if (_popupWindow == w) { _popupActive = on; }
        };
        w.Closed += (_, _) =>
        {
            if (_popupWindow == w) { _popupWindow = null; _popupActive = false; }
        };
        return (w, host);
    }

    /// <summary>A form in its own window, used as a dialog: its title, its page, and the buttons at
    /// its foot (the first the main one); <see cref="ShowAsync"/> answers which was pressed, None
    /// when the window was closed.</summary>
    private sealed class FormPopup
    {
        private readonly MainWindow _owner;
        private Window? _window;
        private TaskCompletionSource<ContentDialogResult>? _answer;

        public FormPopup(MainWindow owner) => _owner = owner;

        public string Title { get; set; } = "";
        public FrameworkElement? Content { get; set; }
        public string PrimaryButtonText { get; set; } = "";
        public string SecondaryButtonText { get; set; } = "";
        public string CloseButtonText { get; set; } = "Annulla";

        public Task<ContentDialogResult> ShowAsync()
        {
            var (w, host) = _owner.NewPopupWindow(Title);
            _window = w;
            _answer = new TaskCompletionSource<ContentDialogResult>();
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var page = new Grid { Padding = new Thickness(32, 8, 32, 16) };
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            page.Children.Add(new TextBlock { Text = Title, Style = TextStyle("TitleTextBlockStyle"), Margin = new Thickness(0, 0, 0, 16) });
            if (Content is { } content)
            {
                // A form that doesn't scroll by itself scrolls here.
                FrameworkElement inside = content is ScrollViewer or Grid ? content : new ScrollViewer { Content = content };
                content.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (content.Width is > 0 and < 2000) { content.Width = double.NaN; content.MaxWidth = 900; content.HorizontalAlignment = HorizontalAlignment.Left; }
                if (content.Height is > 0 and < 2000) { content.Height = double.NaN; }
                if (content is ScrollViewer sv)
                {
                    sv.MaxHeight = double.PositiveInfinity;
                    if (sv.Content is FrameworkElement f && f.Width is > 0 and < 2000) { f.Width = double.NaN; f.MaxWidth = 900; f.HorizontalAlignment = HorizontalAlignment.Left; }
                }
                Grid.SetRow(inside, 1);
                page.Children.Add(inside);
            }
            host.Children.Add(page);
            var foot = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            void Add(string text, ContentDialogResult result, bool main)
            {
                if (text.Length == 0) { return; }
                var b = new Button { Content = text, MinWidth = 120 };
                if (main) { b.Style = (Style)Application.Current.Resources["PillAccentButtonStyle"]; }
                b.Click += (_, _) => Answer(result);
                foot.Children.Add(b);
            }
            Add(PrimaryButtonText, ContentDialogResult.Primary, true);
            Add(SecondaryButtonText, ContentDialogResult.Secondary, false);
            Add(CloseButtonText, ContentDialogResult.None, PrimaryButtonText.Length == 0);
            var bar = new Border
            {
                Child = foot,
                Padding = new Thickness(32, 16, 32, 20),
                BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(0, 1, 0, 0),
            };
            Grid.SetRow(bar, 1);
            host.Children.Add(bar);
            // Esc: as Annulla.
            host.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; Answer(ContentDialogResult.None); } };
            w.Closed += (_, _) => _answer?.TrySetResult(ContentDialogResult.None);
            w.Activate();
            return _answer.Task;
        }

        /// <summary>The window closed with no answer, as a dialog's Hide.</summary>
        public void Hide() => Answer(ContentDialogResult.None);

        private void Answer(ContentDialogResult result)
        {
            _answer?.TrySetResult(result);
            var w = _window;
            _window = null;
            w?.Close();
        }
    }
}
