using System.Globalization;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Tasks: the list as the engine lays it out (under headings by due date), a view
/// to choose (to do, next seven days, overdue, completed, all), and the form for a task.</summary>
public sealed partial class MainWindow
{
    private StackPanel? _taskLines;
    private string _taskView = "active";
    private bool _taskViewSet;
    private TextBox? _taskSearch;

    /// <summary>Which half of Attività is showing: the tasks (0) or the notes (1).</summary>
    private int _tasksTab;
    private FrameworkElement? _tasksBody, _notesBody;
    private SelectorBar? _tasksTabs;

    /// <summary>Attività: tasks and notes in one module, a ribbon tab each.</summary>
    private FrameworkElement BuildTasks()
    {
        var root = new Grid { RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _taskSearch = new TextBox { PlaceholderText = "Cerca tra le attività", CornerRadius = new CornerRadius(16), Width = 240, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        _taskSearch.TextChanged += async (_, _) => await LoadTasks();
        _noteSearch = new TextBox { PlaceholderText = "Cerca tra i memo", CornerRadius = new CornerRadius(16), Width = 240, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        _noteSearch.TextChanged += async (_, _) => await LoadNotes();
        Func<Task> View(string code) => async () =>
        {
            _taskView = code;
            await Run("task.view", new JsonObject { ["view"] = code });
            await LoadTasks();
        };
        var ribbon = ModuleRibbon(new[]
        {
            ("Attività", new[]
            {
                ("Nuovo", new[] { new RibbonItem("Nuova attività", "\uE710", () => EditTask(null)) }),
                ("Mostra", new[]
                {
                    new RibbonItem("Da fare", "\uE73A", View("active")),
                    new RibbonItem("Prossimi 7 giorni", "\uE787", View("next7Days"), Small: true),
                    new RibbonItem("Scadute", "\uE7BA", View("overdue"), Small: true),
                    new RibbonItem("Completate", "\uE73E", View("completed"), Small: true),
                    new RibbonItem("Importanti", "\uE734", async () => { _taskImportant = !_taskImportant; await LoadTasks(); }, Small: true, Tip: "Solo le attività con la stella (priorità alta), o di nuovo tutte"),
                    new RibbonItem("Tutte", "\uE8FD", View("all")),
                }),
                ("Elenchi", new[]
                {
                    new RibbonItem("", "", Custom: TaskListsButton()),
                    new RibbonItem("Nuovo elenco", "\uE710", NewTaskList, Small: true),
                    new RibbonItem("Mostra o nascondi le completate", "\uE73E", async () => { await Run("task.hideDone"); await LoadTasks(); }, Small: true),
                }),
                ("Cerca", new[] { new RibbonItem("", "", Custom: _taskSearch) }),
                ("Stampa", new[] { new RibbonItem("Stampa", "\uE749", PrintTasks, Tip: "Salva le attività in PDF") }),
            }),
            ("Memo", new[]
            {
                ("Nuovo", new[] { new RibbonItem("Nuovo memo", "\uE70B", () => EditNote(null)) }),
                ("Cerca", new[] { new RibbonItem("", "", Custom: _noteSearch) }),
            }),
        }, async i =>
        {
            _tasksTab = i;
            if (_tasksBody is not null) { _tasksBody.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; }
            if (_notesBody is not null) { _notesBody.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; }
            if (i == 1) { await LoadNotes(); } else { await LoadTasks(); }
        });
        root.Children.Add(ribbon);
        _tasksTabs = ModuleTabsOf(ribbon);
        _taskLines = new StackPanel { Spacing = 2, MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Stretch };
        // On a card as Mail's list, lined up with the ribbon above (it touched the work area's edge),
        // with the bar to add one at once above the list.
        var tasksInside = new Grid { RowSpacing = 8, Padding = new Thickness(16, 12, 16, 12) };
        tasksInside.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tasksInside.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        tasksInside.Children.Add(QuickTaskBar());
        var taskScroll = new ScrollViewer { Content = _taskLines };
        Grid.SetRow(taskScroll, 1);
        tasksInside.Children.Add(taskScroll);
        _tasksBody = Card(tasksInside);
        _notesBody = Card(BuildNotesBody());
        _notesBody.Visibility = Visibility.Collapsed;
        foreach (var body in new[] { _tasksBody, _notesBody })
        {
            Grid.SetRow(body, 1);
            root.Children.Add(body);
        }
        return root;
    }

    private async Task LoadTasks()
    {
        if (_host is null || _taskLines is null) { return; }
        JsonNode? lines, all;
        try
        {
            if (!_taskViewSet)
            {
                _taskViewSet = true;
                await _host.Run("task.view", new JsonObject { ["view"] = _taskView });
            }
            var q = _taskSearch?.Text.Trim() ?? "";
            var args = q.Length > 0 ? new JsonObject { ["query"] = q } : null;
            lines = await _host.Run("task.lines", args?.DeepClone().AsObject());
            all = await _host.Run("task.list", args);
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        var tasks = (all?["tasks"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>()
            .ToDictionary(t => t["uid"]?.GetValue<string>() ?? "", t => t);
        _taskLines.Children.Clear();
        var shown = 0;
        foreach (var line in (lines?["lines"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>())
        {
            if (line["heading"]?.GetValue<string>() is { } heading)
            {
                _taskLines.Children.Add(new TextBlock
                {
                    Text = $"{heading}  ({line["count"]?.GetValue<int>() ?? 0})",
                    Style = TextStyle("BodyStrongTextBlockStyle"),
                    Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
                    Margin = new Thickness(0, 12, 0, 4),
                });
                continue;
            }
            var uid = line["uid"]?.GetValue<string>() ?? "";
            if (!tasks.TryGetValue(uid, out var t)) { continue; }
            if (_taskImportant && t["priority"]?.GetValue<string>() != "high") { continue; }
            _taskLines.Children.Add(TaskRow(t, line["depth"]?.GetValue<int>() ?? 0));
            shown++;
        }
        if (shown == 0)
        {
            _taskLines.Children.Add(new TextBlock { Text = _taskImportant ? "Nessuna attività con la stella." : "Nessuna attività qui.", Opacity = 0.7, Margin = new Thickness(0, 12, 0, 0) });
        }
    }

    private FrameworkElement TaskRow(JsonNode t, int depth)
    {
        var uid = t["uid"]?.GetValue<string>() ?? "";
        var done = t["status"]?.GetValue<string>() == "completed";
        var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(depth * 24, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var check = new CheckBox { IsChecked = done, MinWidth = 0 };
        ToolTipService.SetToolTip(check, done ? "Riapri" : "Segna come completata");
        check.Click += async (_, _) =>
        {
            await Run("task.complete", new JsonObject { ["uid"] = uid, ["done"] = check.IsChecked == true });
            await LoadTasks();
        };
        row.Children.Add(check);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new TextBlock { Text = t["title"]?.GetValue<string>() ?? "", TextTrimming = TextTrimming.CharacterEllipsis };
        if (done) { title.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough; title.Opacity = 0.6; }
        text.Children.Add(title);
        var details = new List<string>();
        if (t["due"] is JsonValue dueValue && dueValue.TryGetValue<long>(out var due))
        {
            var d = DateTimeOffset.FromUnixTimeSeconds(due).LocalDateTime.Date;
            details.Add((d < DateTime.Today && !done ? "Scaduta: " : "Scadenza: ") + d.ToString("ddd d MMM", It));
        }
        if (t["percent"]?.GetValue<int>() is > 0 and < 100 and var pc) { details.Add($"{pc}%"); }
        var (steps, rest) = Steps(t["notes"]?.GetValue<string>() ?? "");
        if (steps.Count > 0) { details.Add($"Passaggi: {steps.Count(x => x.Done)} di {steps.Count}"); }
        if (rest.Trim().Length > 0) { details.Add(rest.Trim().Split('\n')[0]); }
        if (details.Count > 0)
        {
            text.Children.Add(new TextBlock { Text = string.Join(" · ", details), Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis });
        }
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        var more = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var edit = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(edit, "Modifica");
        edit.Click += async (_, _) => await EditTask(t);
        var delete = new Button { Content = new FontIcon { Glyph = "", FontSize = 14 }, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(delete, "Elimina");
        delete.Click += async (_, _) =>
        {
            if (await Confirm("Eliminare l'attività?", $"«{t["title"]?.GetValue<string>()}» verrà eliminata.", "Elimina"))
            {
                await Run("task.delete", new JsonObject { ["uid"] = uid });
                await LoadTasks();
            }
        };
        // A task made from a message: the message opens from it.
        if (t["message"]?.GetValue<string>() is { Length: > 0 })
        {
            var open = new Button { Content = new FontIcon { Glyph = "\uE715", FontSize = 14 }, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
            ToolTipService.SetToolTip(open, "Apri il messaggio");
            open.Click += async (_, _) =>
            {
                await SwitchModule("mail");
                await Run("task.openMessage", new JsonObject { ["uid"] = uid });
            };
            more.Children.Add(open);
        }
        more.Children.Add(StarButton(t));
        more.Children.Add(edit);
        more.Children.Add(delete);
        Grid.SetColumn(more, 2);
        row.Children.Add(more);
        row.DoubleTapped += async (_, _) => await EditTask(t);
        return row;
    }

    /// <summary>A new task (<paramref name="t"/> null) or one to change.</summary>
    private async Task EditTask(JsonNode? t)
    {
        DateTimeOffset? Day(string k) => t?[k] is JsonValue v && v.TryGetValue<long>(out var s) ? DateTimeOffset.FromUnixTimeSeconds(s).ToLocalTime().Date : null;
        var title = new TextBox { Header = "Titolo", Text = t?["title"]?.GetValue<string>() ?? "" };
        var due = new CalendarDatePicker { Header = "Scadenza", Date = Day("due"), PlaceholderText = "Nessuna", FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday };
        var start = new CalendarDatePicker { Header = "Inizio", Date = Day("start"), PlaceholderText = "Nessuno", FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday };
        var priority = new ComboBox { Header = "Priorità", MinWidth = 160 };
        foreach (var (code, label) in new[] { ("low", "Bassa"), ("normal", "Normale"), ("high", "Alta") })
        {
            priority.Items.Add(new ComboBoxItem { Content = label, Tag = code, IsSelected = (t?["priority"]?.GetValue<string>() ?? "normal") == code });
        }
        var status = new ComboBox { Header = "Stato", MinWidth = 160 };
        foreach (var (code, label) in new[] { ("notStarted", "Non iniziata"), ("inProgress", "In corso"), ("waiting", "In attesa"), ("deferred", "Rimandata"), ("completed", "Completata") })
        {
            status.Items.Add(new ComboBoxItem { Content = label, Tag = code, IsSelected = (t?["status"]?.GetValue<string>() ?? "notStarted") == code });
        }
        var percent = new NumberBox { Header = "Completamento (%)", Minimum = 0, Maximum = 100, Value = t?["percent"]?.GetValue<int>() ?? 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, SmallChange = 10 };
        var (stepList, noteText) = Steps(t?["notes"]?.GetValue<string>() ?? "");
        var steps = StepsEditor(stepList);
        var notes = new TextBox { Header = "Note", Text = noteText, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80, MaxHeight = 200 };
        var form = new StackPanel { Spacing = 10, Width = 420 };
        form.Children.Add(title);
        var dates = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        dates.Children.Add(start);
        dates.Children.Add(due);
        form.Children.Add(dates);
        var more = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        more.Children.Add(priority);
        more.Children.Add(status);
        form.Children.Add(more);
        form.Children.Add(percent);
        form.Children.Add(steps.Panel);
        form.Children.Add(notes);
        var dialog = new ContentDialog
        {
            Title = t is null ? "Nuova attività" : "Attività",
            Content = new ScrollViewer { Content = form, MaxHeight = 560 },
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
        var name = title.Text.Trim();
        if (name.Length == 0) { Say("Dai un titolo all'attività.", true); return; }
        string DayText(CalendarDatePicker p) => p.Date is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
        var args = new JsonObject
        {
            ["title"] = name,
            ["notes"] = WithSteps(steps.Read(), notes.Text),
            ["due"] = DayText(due),
            ["start"] = DayText(start),
            ["priority"] = (priority.SelectedItem as ComboBoxItem)?.Tag as string ?? "normal",
            ["status"] = (status.SelectedItem as ComboBoxItem)?.Tag as string ?? "notStarted",
            ["percent"] = double.IsNaN(percent.Value) ? 0 : (int)Math.Clamp(percent.Value, 0, 100),
        };
        if (t is null)
        {
            await Run("task.create", args);
        }
        else
        {
            args["uid"] = t["uid"]?.GetValue<string>();
            await Run("task.update", args);
        }
        await LoadTasks();
    }

    private async Task PrintTasks()
    {
        var path = await PickSave("Attività", "PDF", ".pdf");
        if (path is null) { return; }
        var q = _taskSearch?.Text.Trim() ?? "";
        var args = new JsonObject { ["path"] = path };
        if (q.Length > 0) { args["query"] = q; }
        await Run("tasks.exportPdf", args);
        await OpenFile(path);
    }

    /// <summary>The task lists (of the accounts whose calendars are on a CalDAV server): one shown, or all.</summary>
    private DropDownButton TaskListsButton()
    {
        var menu = new MenuFlyout();
        var face = new StackPanel { Spacing = 4 };
        face.Children.Add(new FontIcon { Glyph = "\uE8FD", FontSize = 24, Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 0x16, 0xB7, 0x84)) });
        face.Children.Add(new TextBlock { Text = "Elenco", Style = RibbonStyle("RibbonLabel") });
        var button = new DropDownButton { Style = RibbonStyle("RibbonDrop"), Content = face, Flyout = menu };
        ToolTipService.SetToolTip(button, "Quale elenco di attività mostrare");
        menu.Opening += async (_, _) =>
        {
            menu.Items.Clear();
            var all = new MenuFlyoutItem { Text = "Tutte le attività" };
            all.Click += async (_, _) => { await Run("task.showList", new JsonObject { ["list"] = "" }); await LoadTasks(); };
            menu.Items.Add(all);
            if (_host is null) { return; }
            try
            {
                var lists = (await _host.Run("task.lists"))?["lists"]?.AsArray() ?? new JsonArray();
                if (lists.Count > 0) { menu.Items.Add(new MenuFlyoutSeparator()); }
                foreach (var l in lists)
                {
                    var id = l?["id"]?.GetValue<string>() ?? "";
                    var item = new MenuFlyoutItem { Text = l?["name"]?.GetValue<string>() ?? id };
                    item.Click += async (_, _) => { await Run("task.showList", new JsonObject { ["list"] = id }); await LoadTasks(); };
                    menu.Items.Add(item);
                }
            }
            catch (EngineException)
            {
                // No lists of servers: All tasks is all there is.
            }
        };
        return button;
    }

    private async Task NewTaskList()
    {
        var name = new TextBox { Header = "Nome dell'elenco", Width = 320 };
        if (!await AskDialog("Nuovo elenco di attività", name, "Crea") || name.Text.Trim().Length == 0) { return; }
        await Run("task.newList", new JsonObject { ["name"] = name.Text.Trim() });
        Say("L'elenco verrà creato alla prossima sincronizzazione (solo con i server CalDAV).", false);
    }

    /// <summary>A module's body on a card like Mail's panes: the same ground, corners and edges
    /// as the ribbon above it.</summary>
    private static Border Card(FrameworkElement inside) => new()
    {
        Child = inside,
        Background = Res("LayerFillColorDefaultBrush"),
        BorderBrush = Res("CardStrokeColorDefaultBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
    };
}
