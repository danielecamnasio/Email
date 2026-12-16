using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Email;

/// <summary>The ribbon of each module (People, Calendar, Tasks): tabs, and under them named
/// groups of large and small buttons, as Mail's, extended or compact as Mail's is.</summary>
public sealed partial class MainWindow
{
    /// <summary>A ribbon button: large (an icon over its label) or small (stacked three high);
    /// or a control of its own (a menu button).</summary>
    private sealed record RibbonItem(string Label, string Glyph, Func<Task>? Act = null, bool Small = false, string? Tip = null, FrameworkElement? Custom = null);

    /// <summary>Every module ribbon's tab panels and frames, laid out again when the size changes.</summary>
    private readonly List<Panel> _moduleRibbonTabs = new();
    private readonly List<Border> _moduleRibbonFrames = new();
    private readonly List<Button> _moduleRibbonToggles = new();

    private Style RibbonStyle(string key) => (Style)((FrameworkElement)Content).Resources[key];

    /// <summary>A module's ribbon. <paramref name="onTab"/> is told the tab chosen (its index).
    /// <paramref name="iconsWhenCompact"/>: in the compact ribbon the small buttons show their icon
    /// alone (the name in their tooltip), so a long ribbon fits in less width.</summary>
    /// <paramref name="iconsOnlyWhenCompact"/>: in the compact ribbon every button but the first
    /// group's shows its icon alone (Calendario's), and in the extended one the buttons' icon and
    /// name sit in the middle of the ribbon's height.
    private FrameworkElement ModuleRibbon((string Tab, (string Group, RibbonItem[] Items)[] Groups)[] tabs, Action<int>? onTab = null, bool iconsWhenCompact = false, bool iconsOnlyWhenCompact = false)
    {
        var top = new Grid();
        var bar = new SelectorBar();
        var panels = new List<StackPanel>();
        for (var t = 0; t < tabs.Length; t++)
        {
            bar.Items.Add(new SelectorBarItem { Text = tabs[t].Tab, Tag = t, IsSelected = t == 0 });
        }
        top.Children.Add(bar);

        var host = new Grid();
        foreach (var (_, groups) in tabs)
        {
            var tab = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Tag = iconsOnlyWhenCompact ? "iconsAll" : iconsWhenCompact ? "icons" : null };
            var groupIndex = -1;
            foreach (var (name, items) in groups)
            {
                groupIndex++;
                var group = new Grid { RowSpacing = 2, Padding = new Thickness(4, 0, 4, 0) };
                group.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                group.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
                StackPanel? stack = null;
                foreach (var item in items)
                {
                    if (item.Custom is { } custom && !item.Small)
                    {
                        stack = null;
                        buttons.Children.Add(custom);
                        continue;
                    }
                    var b = item.Custom ?? RibbonButton(item);
                    // Past the first group, the name shows in the extended ribbon alone.
                    if (iconsOnlyWhenCompact && groupIndex > 0 && b is ContentControl { Content: StackPanel face })
                    {
                        foreach (var t in face.Children.OfType<TextBlock>()) { t.Tag = "classicOnly"; }
                    }
                    if (item.Small)
                    {
                        if (stack is null)
                        {
                            stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                            buttons.Children.Add(stack);
                        }
                        stack.Children.Add(b);
                    }
                    else
                    {
                        stack = null;
                        buttons.Children.Add(b);
                    }
                }
                group.Children.Add(buttons);
                var label = new TextBlock { Text = name, Style = RibbonStyle("RibbonGroupName") };
                Grid.SetRow(label, 1);
                group.Children.Add(label);
                tab.Children.Add(group);
                tab.Children.Add(new Rectangle { Style = RibbonStyle("RibbonDivider") });
            }
            panels.Add(tab);
            host.Children.Add(tab);
            _moduleRibbonTabs.Add(tab);
        }
        void Pick(int i)
        {
            for (var p = 0; p < panels.Count; p++) { panels[p].Visibility = p == i ? Visibility.Visible : Visibility.Collapsed; }
            onTab?.Invoke(i);
        }
        // The ribbon's size: the small arrow at its bottom right, as Mail's.
        var size = new Button { Style = RibbonStyle("RibbonSizeButton"), Content = new FontIcon { FontSize = 10 } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(size, "Barra estesa o compatta");
        size.Click += (s, e) => RibbonLayout_Click(s, e);
        host.Children.Add(size);
        _moduleRibbonToggles.Add(size);
        MakeScrollable(host);
        bar.SelectionChanged += (b, _) => { if (b.SelectedItem?.Tag is int i) { Pick(i); } };
        for (var p = 1; p < panels.Count; p++) { panels[p].Visibility = Visibility.Collapsed; }

        var frame = new Border { Style = RibbonStyle("RibbonPanel"), Child = host };
        _moduleRibbonFrames.Add(frame);
        var classic = _classicRibbon ?? SettingOn("classicRibbon");
        SizeFrame(frame, classic);
        ToggleText(size, classic);
        foreach (var tab in panels) { Relayout(tab, classic); }

        var all = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        all.Children.Add(top);
        all.Children.Add(frame);
        return all;
    }

    private Control RibbonButton(RibbonItem item)
    {
        var icon = new FontIcon { Glyph = item.Glyph, FontSize = item.Small ? 16 : 24 };
        var text = new TextBlock { Text = item.Label };
        StackPanel face;
        Button b;
        if (item.Small)
        {
            face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            text.VerticalAlignment = VerticalAlignment.Center;
            face.Children.Add(icon);
            face.Children.Add(text);
            b = new Button { Style = RibbonStyle("RibbonSmall"), Content = face };
        }
        else
        {
            face = new StackPanel { Spacing = 4 };
            text.Style = RibbonStyle("RibbonLabel");
            face.Children.Add(icon);
            face.Children.Add(text);
            b = new Button { Style = RibbonStyle("RibbonBig"), Content = face };
        }
        ToolTipService.SetToolTip(b, item.Tip ?? item.Label);
        if (item.Act is { } act) { b.Click += async (_, _) => await act(); }
        return b;
    }

    /// <summary>A small ribbon button that opens a menu: an icon and its name, stacked with the
    /// other small ones (or its icon alone in a compact ribbon that wants it).</summary>
    private DropDownButton RibbonSmallMenu(string label, string glyph, MenuFlyout menu, string? tip = null)
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        face.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
        face.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var b = new DropDownButton
        {
            Content = face,
            Flyout = menu,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 4, 6, 4),
            MinHeight = 28,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(b, tip ?? label);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, label);
        return b;
    }

    /// <summary>A large ribbon button that opens a menu.</summary>
    private DropDownButton RibbonMenu(string label, string glyph, MenuFlyout menu, string? tip = null)
    {
        var face = new StackPanel { Spacing = 4 };
        face.Children.Add(new FontIcon { Glyph = glyph, FontSize = 24 });
        face.Children.Add(new TextBlock { Text = label, Style = RibbonStyle("RibbonLabel") });
        var b = new DropDownButton { Style = RibbonStyle("RibbonDrop"), Content = face, Flyout = menu };
        ToolTipService.SetToolTip(b, tip ?? label);
        return b;
    }

    /// <summary>The size switch says what it turns the ribbon into, as Mail's does.</summary>
    private static void ToggleText(Button size, bool classic)
    {
        if (size.Content is FontIcon icon) { icon.Glyph = classic ? "\uE70E" : "\uE70D"; }
        ToolTipService.SetToolTip(size, classic ? "Barra compatta" : "Barra estesa");
    }

    private static void SizeFrame(Border frame, bool classic)
    {
        frame.Height = classic ? 104 : 48;
        frame.Padding = classic ? new Thickness(4, 6, 4, 4) : new Thickness(4);
    }

    /// <summary>The modules' ribbons laid out for the size chosen (Mail's is in ShowRibbonLayout).</summary>
    private void RelayoutModuleRibbons(bool classic)
    {
        foreach (var f in _moduleRibbonFrames) { SizeFrame(f, classic); }
        foreach (var t in _moduleRibbonToggles) { ToggleText(t, classic); }
        foreach (var t in _moduleRibbonTabs) { Relayout(t, classic); }
    }

    /// <summary>A module ribbon's tabs, to choose one from outside (Note from the jump list).</summary>
    private static SelectorBar? ModuleTabsOf(FrameworkElement ribbon) =>
        ((ribbon as Panel)?.Children.FirstOrDefault() as Panel)?.Children.OfType<SelectorBar>().FirstOrDefault();

    /// <summary>A ribbon whose groups don't all fit: they scroll sideways, with an arrow at each
    /// end while there's more that way, and the mouse wheel scrolling them too.</summary>
    private static void MakeScrollable(Grid host)
    {
        var tabs = host.Children.OfType<StackPanel>().ToList();
        var inner = new Grid();
        foreach (var t in tabs)
        {
            host.Children.Remove(t);
            inner.Children.Add(t);
        }
        var view = new ScrollViewer
        {
            Content = inner,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 26, 0),
        };
        host.Children.Insert(0, view);
        Button Arrow(string glyph, HorizontalAlignment side, double step, string name)
        {
            var b = new Button
            {
                Content = new FontIcon { Glyph = glyph, FontSize = 12 },
                Width = 22,
                Padding = new Thickness(0),
                HorizontalAlignment = side,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = side == HorizontalAlignment.Right ? new Thickness(0, 0, 26, 0) : new Thickness(0),
                Background = (Brush)Application.Current.Resources["SolidBackgroundFillColorTertiaryBrush"],
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                Visibility = Visibility.Collapsed,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
            ToolTipService.SetToolTip(b, name);
            b.Click += (_, _) => view.ChangeView(Math.Max(0, view.HorizontalOffset + step), null, null);
            host.Children.Add(b);
            return b;
        }
        var back = Arrow("\uE76B", HorizontalAlignment.Left, -260, "Scorri a sinistra");
        var on = Arrow("\uE76C", HorizontalAlignment.Right, 260, "Scorri a destra");
        void Update()
        {
            var left = view.HorizontalOffset > 1;
            var right = view.HorizontalOffset < view.ScrollableWidth - 1;
            back.Visibility = left ? Visibility.Visible : Visibility.Collapsed;
            on.Visibility = right ? Visibility.Visible : Visibility.Collapsed;
            // Each arrow in a strip of its own: the groups end where it begins, never under it
            // (the arrow is see-through when the pointer is on it, and the words showed through).
            var margin = new Thickness(left ? 24 : 0, 0, 26 + (right ? 24 : 0), 0);
            if (view.Margin != margin) { view.Margin = margin; }
        }
        view.ViewChanged += (_, _) => Update();
        view.SizeChanged += (_, _) => Update();
        inner.SizeChanged += (_, _) =>
        {
            if (view.HorizontalOffset > view.ScrollableWidth) { view.ChangeView(view.ScrollableWidth, null, null, true); }
            Update();
        };
        view.PointerWheelChanged += (_, e) =>
        {
            if (view.ScrollableWidth <= 0) { return; }
            var delta = e.GetCurrentPoint(view).Properties.MouseWheelDelta;
            view.ChangeView(Math.Clamp(view.HorizontalOffset - delta, 0, view.ScrollableWidth), null, null);
            e.Handled = true;
        };
    }
}
