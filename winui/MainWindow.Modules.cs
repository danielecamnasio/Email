using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Email.Views;

namespace Email;

/// <summary>The rail on the left: Mail, People, Calendar, Attività (tasks and notes), Drive and Tabelle. Mail is the window as it
/// was (ribbon, folders, list, reading pane); the others are drawn in <see cref="ModuleHost"/>.</summary>
public sealed partial class MainWindow
{
    /// <summary>The rail's apps in their first order, each with its accent: the dominant colour of
    /// its icon.</summary>
    private static readonly (string Id, string Glyph, string Label, string? Picture, string Accent)[] Modules =
    [
        ("mail", "\uE715", "Email", "MailRail.png", "#D08A00"),
        ("calendar", "\uE787", "Calendario", "CalendarRail.png", "#B0174A"),
        ("people", "\uE716", "Persone", "PeopleRail.png", "#1A4FC4"),
        ("tasks", "\uE9D5", "Note", "TasksRail.png", "#0B7A55"),
        ("drive", "\uE753", "Drive", "DriveRail.png", "#7438DC"),
        ("documents", "\uE8A5", "Documenti", "DocumentsRail.png", "#D24A0A"),
        ("sheets", "\uE80A", "Tabelle", "SheetsRail.png", "#0A86B8"),
        ("slides", "\uE7F4", "Presentazioni", "SlidesRail.png", "#3E951C"),
    ];

    /// <summary>The rail's modules that aren't there yet: shown, and nothing opens.</summary>
    private static readonly string[] Coming = [];

    private string _module = "mail";
    private readonly Dictionary<string, Button> _railButtons = new();
    private readonly Dictionary<string, FrameworkElement> _moduleViews = new();
    /// <summary>The engine's revision the module on screen was last drawn from.</summary>
    private long _moduleRevision = -1;

    private void BuildRail()
    {
        // The order the person left them in (any app not in it after them), else the first.
        var saved = Interfaccia.Load().RailOrder;
        var order = saved.Where(id => Modules.Any(m => m.Id == id)).Distinct()
            .Concat(Modules.Select(m => m.Id).Where(id => !saved.Contains(id))).ToList();
        foreach (var id in order)
        {
            var (_, glyph, label, picture, _) = Modules.First(m => m.Id == id);
            UIElement face = picture is null
                ? new FontIcon { Glyph = glyph, FontSize = 20 }
                : new Image { Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri("ms-appx:///Assets/" + picture)), Width = 22, Height = 22 };
            var b = new Button
            {
                Width = 44,
                Height = 44,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Content = face,
                Tag = id,
            };
            ToolTipService.SetToolTip(b, label);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, label);
            // A click opens the app; held and moved, the icon is dragged along the rail instead.
            b.Click += async (_, _) => { if (_railMoving is null && !Coming.Contains(id)) { await SwitchModule(id); } };
            b.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
            {
                _railDragged = b;
                _railFrom = e.GetCurrentPoint(ModuleRail).Position.Y;
            }), true);
            _railButtons[id] = b;
            ModuleRail.Children.Add(b);
        }
        // Dragged along the rail (the button holds the pointer, so its moves come here too): past
        // a few pixels it's a drag, and the icon takes the place under the pointer as it goes.
        ModuleRail.AddHandler(UIElement.PointerMovedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            if (_railDragged is not { } dragged || !e.GetCurrentPoint(ModuleRail).Properties.IsLeftButtonPressed) { return; }
            var y = e.GetCurrentPoint(ModuleRail).Position.Y;
            if (_railMoving is null && Math.Abs(y - _railFrom) < 6) { return; }
            _railMoving = dragged;
            dragged.Opacity = 0.6;
            var at = Math.Clamp((int)(y / (44 + ModuleRail.Spacing)), 0, ModuleRail.Children.Count - 1);
            // The neighbours step past it, one by one: the dragged icon itself is never taken out
            // (that would lose the pointer it holds, and end the drag).
            var now = ModuleRail.Children.IndexOf(dragged);
            while (now >= 0 && now < at)
            {
                var next = ModuleRail.Children[now + 1];
                ModuleRail.Children.RemoveAt(now + 1);
                ModuleRail.Children.Insert(now, next);
                now++;
            }
            while (now > at)
            {
                var before = ModuleRail.Children[now - 1];
                ModuleRail.Children.RemoveAt(now - 1);
                ModuleRail.Children.Insert(now, before);
                now--;
            }
        }), true);
        void Drop()
        {
            if (_railMoving is { } moved)
            {
                moved.Opacity = 1;
                SaveRailOrder();
            }
            _railMoving = null;
            _railDragged = null;
        }
        ModuleRail.AddHandler(UIElement.PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Drop()), true);
        ModuleRail.AddHandler(UIElement.PointerCaptureLostEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Drop()), true);
        MarkRail();
        ApplyModuleAccent(_module);
    }

    /// <summary>The icon pressed, where it was pressed, and the one being dragged (past a few pixels).</summary>
    private Button? _railDragged;
    private double _railFrom;
    private Button? _railMoving;

    private void SaveRailOrder()
    {
        var ui = Interfaccia.Load();
        var order = ModuleRail.Children.OfType<Button>().Select(b => b.Tag as string ?? "").Where(t => t.Length > 0).ToList();
        if (order.SequenceEqual(ui.RailOrder)) { return; }
        ui.RailOrder = order;
        ui.Save();
    }

    private void MarkRail()
    {
        foreach (var (id, b) in _railButtons)
        {
            var on = id == _module;
            b.Background = on
                ? (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"]
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            if (b.Content is FontIcon icon)
            {
                icon.Foreground = on ? (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"] : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"];
            }
        }
    }

    private async Task SwitchModule(string id)
    {
        // Notes are a tab of Attività.
        var notes = id == "notes";
        if (notes) { id = "tasks"; }
        _module = id;
        MarkRail();
        ApplyModuleAccent(id);
        var mail = id == "mail";
        MailView.Visibility = mail ? Visibility.Visible : Visibility.Collapsed;
        RibbonArea.Visibility = mail ? Visibility.Visible : Visibility.Collapsed;
        ModuleHost.Visibility = mail ? Visibility.Collapsed : Visibility.Visible;
        if (mail) { return; }
        if (!_moduleViews.TryGetValue(id, out var view))
        {
            view = id switch
            {
                "calendar" => BuildCalendar(),
                "people" => BuildPeople(),
                "drive" => BuildDrive(),
                "documents" => BuildDocuments(),
                "slides" => BuildSlides(),
                "sheets" => BuildSheets(),
                _ => BuildTasks(),
            };
            _moduleViews[id] = view;
            ModuleHost.Children.Add(view);
        }
        foreach (var v in _moduleViews.Values) { v.Visibility = ReferenceEquals(v, view) ? Visibility.Visible : Visibility.Collapsed; }
        _moduleRevision = -1;
        if (notes && _tasksTabs is { } tabs && tabs.Items.Count > 1) { tabs.SelectedItem = tabs.Items[1]; return; }
        await RefreshModule();
    }

    /// <summary>The module on screen drawn again from the engine, when something changed.</summary>
    private async Task RefreshModule(long revision = -1)
    {
        if (_module == "mail" || _host is null) { return; }
        if (revision >= 0 && revision == _moduleRevision) { return; }
        _moduleRevision = revision;
        switch (_module)
        {
            case "calendar": await LoadCalendar(); break;
            case "people": await LoadPeople(); break;
            case "tasks": if (_tasksTab == 1) { await LoadNotes(); } else { await LoadTasks(); } break;
        }
    }

    /// <summary>A module's toolbar button: an icon and its label.</summary>
    private static Button ToolButton(string glyph, string label, Func<Task> act, bool accent = false)
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        face.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
        face.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = face };
        if (accent) { b.Style = (Style)Application.Current.Resources["PillAccentButtonStyle"]; }
        b.Click += async (_, _) => await act();
        return b;
    }

    private static Style TextStyle(string name) => (Style)Application.Current.Resources[name];

    /// <summary>A new message asked for before the engine was ready: written once it is.</summary>
    private bool _pendingNew;

    /// <summary>What Email was started for (<see cref="Launch.Request"/>): a module, or a new message.</summary>
    public async void OpenFromLaunch(string? request, bool bringForward = false)
    {
        if (request is not null) { _startedWithRequest = true; }
        if (bringForward) { BringBack(); }
        switch (request)
        {
            case null: return;
            case { } open when open.StartsWith("open:", StringComparison.Ordinal):
                await OpenFileFromLaunch(open["open:".Length..]);
                return;
            case "new":
                await SwitchModule("mail");
                if (_host is null) { _pendingNew = true; } else { await Run("mail.new"); }
                return;
            default:
                await SwitchModule(request);
                return;
        }
    }

    private bool _docStarted, _shStarted, _slStarted;
    private string? _docPending, _shPending, _slPending;

    /// <summary>A file from Explorer: its module shown, and the file opened there once its engine is up.</summary>
    private async Task OpenFileFromLaunch(string path)
    {
        var module = Launch.ModuleFor(path);
        if (module is null) { return; }
        await SwitchModule(module);
        switch (module)
        {
            case "documents":
                if (_docStarted) { await DocOpenPath(path); } else { _docPending = path; }
                break;
            case "sheets":
                if (_shStarted) { await ShOpenPath(path); } else { _shPending = path; }
                break;
            case "slides":
                if (_slStarted) { await SlideOpenPath(path); } else { _slPending = path; }
                break;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
