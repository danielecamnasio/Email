using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Attività made richer, with what the servers already keep: the bar to add one at
/// once, a task's steps (kept in its notes as "[ ] step" and "[x] step" lines, so any other app
/// shows them as a list), and the star (high priority) with the Importanti view.</summary>
public sealed partial class MainWindow
{
    /// <summary>Only the starred tasks shown.</summary>
    private bool _taskImportant;

    /// <summary>"Aggiungi un'attività": typed and Enter, it's made, in the list shown.</summary>
    private FrameworkElement QuickTaskBar()
    {
        var box = new TextBox { PlaceholderText = "Aggiungi un'attività e premi Invio", CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Stretch };
        var star = false;
        var starButton = new ToggleButton { Content = new FontIcon { Glyph = "", FontSize = 14 }, Padding = new Thickness(8, 6, 8, 6) };
        ToolTipService.SetToolTip(starButton, "Con la stella (priorità alta)");
        starButton.Click += (_, _) => star = starButton.IsChecked == true;
        box.KeyDown += async (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) { return; }
            e.Handled = true;
            var title = box.Text.Trim();
            if (title.Length == 0) { return; }
            box.Text = "";
            var args = new JsonObject { ["title"] = title };
            if (star || _taskImportant) { args["priority"] = "high"; }
            // A list of the user's: the task goes in it.
            if (_taskSmart.StartsWith("list:", StringComparison.Ordinal)) { args["list"] = _taskSmart[5..]; if (_taskListAccount is { } acc) { args["account"] = acc; } }
            // La mia giornata and Pianificato: due today, so it shows where it was typed.
            if (_taskSmart is "myday" or "planned") { args["due"] = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); }
            await Run("task.create", args);
            await LoadTasks();
        };
        var row = new Grid { ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(box, 1);
        row.Children.Add(box);
        Grid.SetColumn(starButton, 2);
        row.Children.Add(starButton);
        return row;
    }

    /// <summary>The star on a task's row: high priority, or back to normal.</summary>
    private Button StarButton(JsonNode t)
    {
        var on = t["priority"]?.GetValue<string>() == "high";
        var b = new Button
        {
            Content = new FontIcon { Glyph = on ? "" : "", FontSize = 14, Foreground = on ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xD0, 0x8A, 0x00)) : null },
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
        };
        ToolTipService.SetToolTip(b, on ? "Togli la stella" : "Metti la stella (priorità alta)");
        b.Click += async (_, _) =>
        {
            await Run("task.update", new JsonObject { ["uid"] = t["uid"]?.GetValue<string>(), ["priority"] = on ? "normal" : "high" });
            await LoadTasks();
        };
        return b;
    }

    /// <summary>A task's notes parted: its steps (the "[ ]"/"[x]" lines) and the rest.</summary>
    private static (List<(bool Done, string Text)> Steps, string Other) Steps(string notes)
    {
        var steps = new List<(bool, string)>();
        var rest = new List<string>();
        foreach (var line in notes.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (CheckLine(line) is { } step) { steps.Add(step); } else { rest.Add(line); }
        }
        return (steps, string.Join("\n", rest).Trim('\n'));
    }

    /// <summary>The notes again: the steps first, then the rest.</summary>
    private static string WithSteps(List<(bool Done, string Text)> steps, string rest)
    {
        var lines = steps.Where(s => s.Text.Trim().Length > 0).Select(s => (s.Done ? "[x] " : "[ ] ") + s.Text.Trim()).ToList();
        var other = rest.Replace("\r", "\n", StringComparison.Ordinal).Trim('\n');
        if (other.Length > 0) { lines.Add(other); }
        return string.Join("\n", lines);
    }

    /// <summary>The steps in a task's form: each a box and its text, one to add, each to take away.</summary>
    private static (StackPanel Panel, Func<List<(bool Done, string Text)>> Read) StepsEditor(List<(bool Done, string Text)> steps)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = "Passaggi", Style = TextStyle("BodyStrongTextBlockStyle") });
        var rows = new StackPanel { Spacing = 4 };
        panel.Children.Add(rows);
        var items = new List<(CheckBox Box, TextBox Text)>();
        void Add(bool done, string text, bool focus)
        {
            var box = new CheckBox { IsChecked = done, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
            var field = new TextBox { Text = text, PlaceholderText = "Passaggio" };
            var row = new Grid { ColumnSpacing = 4 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(box);
            Grid.SetColumn(field, 1);
            row.Children.Add(field);
            var item = (box, field);
            var remove = new Button { Content = new FontIcon { Glyph = "", FontSize = 12 }, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
            ToolTipService.SetToolTip(remove, "Togli il passaggio");
            remove.Click += (_, _) => { items.Remove(item); rows.Children.Remove(row); };
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            // Enter on a step: the next one.
            field.KeyDown += (_, e) =>
            {
                if (e.Key != Windows.System.VirtualKey.Enter) { return; }
                e.Handled = true;
                Add(false, "", true);
            };
            items.Add(item);
            rows.Children.Add(row);
            if (focus) { field.Loaded += (_, _) => field.Focus(FocusState.Programmatic); }
        }
        foreach (var (done, text) in steps) { Add(done, text, false); }
        var more = new HyperlinkButton { Content = "+ Aggiungi un passaggio" };
        more.Click += (_, _) => Add(false, "", true);
        panel.Children.Add(more);
        return (panel, () => items.Select(i => (i.Box.IsChecked == true, i.Text.Text)).ToList());
    }
}
