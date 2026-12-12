using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>The rail on the left: Mail, People, Calendar, Attività (tasks and notes) and Drive. Mail is the window as it
/// was (ribbon, folders, list, reading pane); the others are drawn in <see cref="ModuleHost"/>.</summary>
public sealed partial class MainWindow
{
    private static readonly (string Id, string Glyph, string Label, string? Picture)[] Modules =
    [
        ("mail", "\uE715", "Posta", "MailRail.png"),
        ("people", "\uE716", "Persone", "PeopleRail.png"),
        ("calendar", "\uE787", "Calendario", "CalendarRail.png"),
        ("tasks", "\uE9D5", "Attività", "TasksRail.png"),
        // Still to come: in the rail, opening nothing yet.
        ("documents", "\uE8A5", "Documenti (presto)", "DocumentsRail.png"),
        ("drive", "\uE753", "Drive", "DriveRail.png"),
    ];

    /// <summary>The rail's modules that aren't there yet: shown, and nothing opens.</summary>
    private static readonly string[] Coming = ["documents"];

    private string _module = "mail";
    private readonly Dictionary<string, Button> _railButtons = new();
    private readonly Dictionary<string, FrameworkElement> _moduleViews = new();
    /// <summary>The engine's revision the module on screen was last drawn from.</summary>
    private long _moduleRevision = -1;

    private void BuildRail()
    {
        foreach (var (id, glyph, label, picture) in Modules)
        {
            // The app's own icons where it has one (Email, Calendario, Persone), else a symbol.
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
            b.Click += async (_, _) => { if (!Coming.Contains(id)) { await SwitchModule(id); } };
            _railButtons[id] = b;
            ModuleRail.Children.Add(b);
        }
        MarkRail();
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
        if (accent) { b.Style = (Style)Application.Current.Resources["AccentButtonStyle"]; }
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
            case "new":
                await SwitchModule("mail");
                if (_host is null) { _pendingNew = true; } else { await Run("mail.new"); }
                return;
            default:
                await SwitchModule(request);
                return;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
