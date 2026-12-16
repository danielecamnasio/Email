using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Attività's lists down the side: the smart ones (La mia giornata, Importante, Pianificato, Tutti,
/// Completate, Assegnate a me, Attività), a line, the user's own lists (those made here, kept on this
/// computer for every account, and the CalDAV servers' task lists) and "Nuovo elenco" at the foot.
/// The list picked shows on the right under its title.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The list shown: a smart list's id, or <c>list:</c> and a task list's id.</summary>
    private string _taskSmart = "myday";

    /// <summary>The account of the user's list shown, for the tasks added to it.</summary>
    private string? _taskListAccount;

    private ListView? _taskSmartList, _taskUserLists;
    private TextBlock? _taskListName, _taskListDay;
    private FontIcon? _taskListGlyph;
    private bool _taskListsFilling;

    /// <summary>The smart lists: id, symbol, name, the engine's view they read.</summary>
    private static readonly (string Id, string Glyph, string Name, string View)[] TaskSmartLists =
    [
        ("myday", "", "La mia giornata", "active"),
        ("important", "", "Importante", "active"),
        ("planned", "", "Pianificato", "active"),
        ("all", "", "Tutti", "active"),
        ("completed", "", "Completate", "completed"),
        ("assigned", "", "Assegnate a me", "active"),
        ("tasks", "", "Attività", "active"),
    ];

    /// <summary>What the ribbon's views show that the side has no entry for.</summary>
    private static readonly (string Id, string Glyph, string Name, string View)[] TaskRibbonViews =
    [
        ("next7", "", "Prossimi 7 giorni", "next7Days"),
        ("overdue", "", "Scadute", "overdue"),
        ("everything", "", "Tutte le attività", "all"),
    ];

    private FrameworkElement TaskListsSide()
    {
        var side = new Grid { Padding = new Thickness(4, 12, 4, 8), BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 1, 0) };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _taskSmartList = new ListView { SelectionMode = ListViewSelectionMode.Single };
        foreach (var (id, glyph, name, _) in TaskSmartLists) { _taskSmartList.Items.Add(TaskSideItem(id, glyph, name, null)); }
        _taskSmartList.SelectedIndex = 0;
        _taskSmartList.SelectionChanged += async (_, _) =>
        {
            if (_taskListsFilling || _taskSmartList.SelectedItem is not ListViewItem { Tag: string id }) { return; }
            await SelectSmart(id);
        };
        side.Children.Add(_taskSmartList);

        var line = new Border { Height = 1, Background = Res("DividerStrokeColorDefaultBrush"), Margin = new Thickness(12, 8, 12, 8) };
        Grid.SetRow(line, 1);
        side.Children.Add(line);

        _taskUserLists = new ListView { SelectionMode = ListViewSelectionMode.Single };
        _taskUserLists.SelectionChanged += async (_, _) =>
        {
            if (_taskListsFilling || _taskUserLists.SelectedItem is not ListViewItem { Tag: string id }) { return; }
            await SelectSmart(id);
        };
        var scroll = new ScrollViewer { Content = _taskUserLists };
        Grid.SetRow(scroll, 2);
        side.Children.Add(scroll);

        // "Nuovo elenco" at the foot, in the accent as a link is.
        var add = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16, 10, 12, 10),
            Foreground = Res("AccentTextFillColorPrimaryBrush"),
        };
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        face.Children.Add(new FontIcon { Glyph = "", FontSize = 16 });
        face.Children.Add(new TextBlock { Text = "Nuovo elenco", VerticalAlignment = VerticalAlignment.Center });
        add.Content = face;
        add.Click += async (_, _) => await NewTaskList();
        Grid.SetRow(add, 3);
        side.Children.Add(add);
        _ = LoadTaskLists();
        return side;
    }

    private static ListViewItem TaskSideItem(string id, string glyph, string name, Brush? color)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Padding = new Thickness(4, 8, 4, 8) };
        var icon = new FontIcon { Glyph = glyph, FontSize = 16 };
        if (color is not null) { icon.Foreground = color; }
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        var item = new ListViewItem { Content = row, Tag = id };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, name);
        return item;
    }

    /// <summary>The user's lists, read again (after one is made, at the start).</summary>
    private async Task LoadTaskLists()
    {
        if (_host is null || _taskUserLists is null) { return; }
        JsonArray lists;
        try { lists = (await _host.Run("task.lists"))?["lists"]?.AsArray() ?? new JsonArray(); }
        catch (EngineException) { lists = new JsonArray(); }
        _taskListsFilling = true;
        try
        {
            _taskUserLists.Items.Clear();
            // The lists made here first, in the order made.
            foreach (var (localId, localName) in _look.TaskLists)
            {
                var item = TaskSideItem(localId, "\uE8FD", localName, Res("AccentTextFillColorPrimaryBrush"));
                item.ContextFlyout = LocalListMenu(localId);
                _taskUserLists.Items.Add(item);
                if (_taskSmart == localId) { _taskUserLists.SelectedItem = item; }
            }
            foreach (var l in lists)
            {
                var id = l?["id"]?.GetValue<string>() ?? "";
                var item = TaskSideItem("list:" + id, "", l?["name"]?.GetValue<string>() ?? id, Res("AccentTextFillColorPrimaryBrush"));
                item.DataContext = l?["account"]?.GetValue<string>();
                _taskUserLists.Items.Add(item);
                if (_taskSmart == "list:" + id) { _taskUserLists.SelectedItem = item; }
            }
            if (lists.Count == 0 && _look.TaskLists.Count == 0)
            {
                _taskUserLists.Items.Add(new ListViewItem
                {
                    Content = new TextBlock { Text = "Gli elenchi che crei compaiono qui.", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7, TextWrapping = TextWrapping.Wrap },
                    IsEnabled = false,
                });
            }
        }
        finally
        {
            _taskListsFilling = false;
        }
        _taskDefaultList = lists.FirstOrDefault(l => l?["default"]?.GetValue<bool>() == true)?["id"]?.GetValue<string>();
    }

    /// <summary>The default list's id (the one "Attività" shows), when a server has one.</summary>
    private string? _taskDefaultList;

    /// <summary>A list picked, at the side or in the ribbon: the engine set to read it, and shown.</summary>
    private async Task SelectSmart(string id)
    {
        _taskSmart = id;
        _taskImportant = id == "important";
        var userList = id.StartsWith("list:", StringComparison.Ordinal) ? id[5..] : null;
        var local = id.StartsWith("local:", StringComparison.Ordinal);
        _taskListAccount = userList is null ? null : (_taskUserLists?.SelectedItem as ListViewItem)?.DataContext as string;
        var list = userList ?? (id == "tasks" ? _taskDefaultList ?? "" : "");
        var view = TaskSmartLists.Concat(TaskRibbonViews).FirstOrDefault(s => s.Id == id).View ?? "active";
        _taskView = view;
        _taskListsFilling = true;
        try
        {
            if (_taskSmartList is not null) { _taskSmartList.SelectedItem = _taskSmartList.Items.OfType<ListViewItem>().FirstOrDefault(i => (string)i.Tag == id); }
            if (_taskUserLists is not null && userList is null && !local) { _taskUserLists.SelectedItem = null; }
        }
        finally
        {
            _taskListsFilling = false;
        }
        try
        {
            await Run("task.showList", new JsonObject { ["list"] = list });
            await Run("task.view", new JsonObject { ["view"] = view });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
        ShowTaskListTitle();
        await LoadTasks();
    }

    /// <summary>The title over the list: its symbol and name, and today's date in La mia giornata.</summary>
    private FrameworkElement TaskListTitle()
    {
        var title = new StackPanel { Spacing = 2 };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        _taskListGlyph = new FontIcon { Glyph = "", FontSize = 24, Foreground = Res("AccentTextFillColorPrimaryBrush") };
        _taskListName = new TextBlock { Text = "La mia giornata", Style = TextStyle("TitleTextBlockStyle"), Foreground = Res("AccentTextFillColorPrimaryBrush") };
        row.Children.Add(_taskListGlyph);
        row.Children.Add(_taskListName);
        title.Children.Add(row);
        _taskListDay = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.75 };
        title.Children.Add(_taskListDay);
        ShowTaskListTitle();
        return title;
    }

    private void ShowTaskListTitle()
    {
        if (_taskListName is null || _taskListGlyph is null || _taskListDay is null) { return; }
        var smart = TaskSmartLists.Concat(TaskRibbonViews).FirstOrDefault(s => s.Id == _taskSmart);
        if (_look.TaskLists.TryGetValue(_taskSmart, out var localName))
        {
            _taskListName.Text = localName;
            _taskListGlyph.Glyph = "\uE8FD";
        }
        else if (smart.Id is not null)
        {
            _taskListName.Text = smart.Name;
            _taskListGlyph.Glyph = smart.Glyph;
        }
        else
        {
            _taskListName.Text = (_taskUserLists?.SelectedItem as ListViewItem)?.Content is StackPanel p && p.Children.OfType<TextBlock>().FirstOrDefault() is { } t ? t.Text : "Elenco";
            _taskListGlyph.Glyph = "";
        }
        var day = DateTime.Today.ToString("dddd d MMMM", It);
        _taskListDay.Text = _taskSmart == "myday" ? char.ToUpper(day[0], It) + day[1..] : "";
        _taskListDay.Visibility = _taskListDay.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Whether a task the engine lists belongs in the smart list shown.</summary>
    private bool TaskInSmartList(JsonNode t)
    {
        long? due = t["due"] is JsonValue v && v.TryGetValue<long>(out var d) ? d : null;
        var dueDay = due is long s ? DateTimeOffset.FromUnixTimeSeconds(s).LocalDateTime.Date : (DateTime?)null;
        return _taskSmart switch
        {
            "myday" => dueDay is { } day && day <= DateTime.Today,
            "important" => t["priority"]?.GetValue<string>() == "high",
            "planned" => dueDay is not null,
            // Tasks carry no one they're assigned to here (CalDAV and Exchange tasks are one's own).
            "assigned" => false,
            var local when local.StartsWith("local:", StringComparison.Ordinal) => _look.TaskListOf.TryGetValue(t["uid"]?.GetValue<string>() ?? "", out var l) && l == local,
            _ => true,
        };
    }

    /// <summary>A task made in the list shown: in a list made here, it's put in it.</summary>
    private async Task CreateTaskHere(JsonObject args)
    {
        if (_host is null) { return; }
        try
        {
            var made = await _host.Run("task.create", args);
            if (_taskSmart.StartsWith("local:", StringComparison.Ordinal) && made?["uid"]?.GetValue<string>() is { Length: > 0 } uid)
            {
                _look.TaskListOf[uid] = _taskSmart;
                _look.Save();
            }
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
        await Refresh();
        await LoadTasks();
    }

    /// <summary>A list made here: renamed, or deleted (its tasks stay, in Tutti and Attività).</summary>
    private MenuFlyout LocalListMenu(string id)
    {
        var menu = new MenuFlyout();
        var rename = new MenuFlyoutItem { Text = "Rinomina elenco", Icon = new FontIcon { Glyph = "\uE8AC" } };
        rename.Click += async (_, _) =>
        {
            var box = new TextBox { Header = "Nome dell'elenco", Text = _look.TaskLists.GetValueOrDefault(id, ""), Width = 320 };
            if (!await AskDialog("Rinomina elenco", box, "Rinomina") || box.Text.Trim().Length == 0) { return; }
            _look.TaskLists[id] = box.Text.Trim();
            _look.Save();
            await LoadTaskLists();
            ShowTaskListTitle();
        };
        var delete = new MenuFlyoutItem { Text = "Elimina elenco", Icon = new FontIcon { Glyph = "\uE74D" } };
        delete.Click += async (_, _) =>
        {
            if (!await Confirm("Eliminare l'elenco?", $"L'elenco «{_look.TaskLists.GetValueOrDefault(id, "")}» viene eliminato. Le sue attività restano, in Tutti.", "Elimina")) { return; }
            _look.TaskLists.Remove(id);
            foreach (var uid in _look.TaskListOf.Where(p => p.Value == id).Select(p => p.Key).ToList()) { _look.TaskListOf.Remove(uid); }
            _look.Save();
            await LoadTaskLists();
            if (_taskSmart == id) { await SelectSmart("all"); }
        };
        menu.Items.Add(rename);
        menu.Items.Add(delete);
        return menu;
    }

    /// <summary>What an empty list says.</summary>
    private FrameworkElement TaskListEmpty()
    {
        var text = _taskSmart switch
        {
            "myday" => "Niente in programma per oggi. Aggiungi qui sotto quello che vuoi fare in giornata.",
            "important" => "Nessuna attività con la stella.",
            "planned" => "Nessuna attività con una scadenza.",
            "completed" => "Nessuna attività completata.",
            "assigned" => "Nessuna attività assegnata a te.",
            var local when local.StartsWith("local:", StringComparison.Ordinal) => "L'elenco è vuoto: aggiungi un'attività qui sotto.",
            _ => "Nessuna attività qui.",
        };
        return new TextBlock { Text = text, Opacity = 0.7, Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };
    }
}
