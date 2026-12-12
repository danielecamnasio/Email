using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Categories kept (made, renamed, coloured, deleted, imported and exported), and rules
/// saved to and taken from a file, and those an account's server runs.</summary>
public sealed partial class MainWindow
{
    /// <summary>Settings › Posta › Categorie.</summary>
    private FrameworkElement CategoriesPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Note("Le categorie colorano i messaggi e gli eventi. Si assegnano da Categorizza nella barra o con il tasto destro."));
        ComboBox ColorBox(int current)
        {
            var box = new ComboBox { MinWidth = 90 };
            for (var i = 0; i < MessageRow.CategoryColors.Length; i++)
            {
                box.Items.Add(new ComboBoxItem { Content = new Border { Width = 28, Height = 14, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(MessageRow.CategoryColors[i]) }, Tag = i });
            }
            box.SelectedIndex = ((current % MessageRow.CategoryColors.Length) + MessageRow.CategoryColors.Length) % MessageRow.CategoryColors.Length;
            return box;
        }
        foreach (var c in _categories)
        {
            var name = c?["name"]?.GetValue<string>() ?? "";
            var label = c?["label"]?.GetValue<string>() is { Length: > 0 } l ? l : name;
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var color = ColorBox(c?["color"]?.GetValue<int>() ?? 0);
            color.SelectionChanged += async (_, _) => { if (color.SelectedItem is ComboBoxItem { Tag: int i }) { await Run("category.edit", new JsonObject { ["name"] = name, ["color"] = i }); } };
            row.Children.Add(color);
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var rename = new Button { Content = "Rinomina" };
            rename.Click += (_, _) => AfterSettings(async () =>
            {
                var box = new TextBox { Header = "Nome", Text = label, Width = 320 };
                if (!await AskDialog("Rinomina la categoria", box, "Rinomina") || box.Text.Trim().Length == 0) { return; }
                await Run("category.edit", new JsonObject { ["name"] = name, ["newName"] = box.Text.Trim() });
            });
            Grid.SetColumn(rename, 2);
            row.Children.Add(rename);
            var delete = new Button { Content = "Elimina" };
            delete.Click += (_, _) => AfterSettings(async () =>
            {
                if (!await Confirm("Eliminare la categoria?", $"«{label}» sarà tolta anche dai messaggi che la hanno.", "Elimina")) { return; }
                await Run("category.delete", new JsonObject { ["name"] = name });
            });
            Grid.SetColumn(delete, 3);
            row.Children.Add(delete);
            panel.Children.Add(row);
        }
        var add = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var newName = new TextBox { PlaceholderText = "Nuova categoria", Width = 240 };
        var newColor = ColorBox(_categories.Count);
        var create = new Button { Content = "Aggiungi" };
        create.Click += (_, _) =>
        {
            if (newName.Text.Trim().Length == 0) { return; }
            var color = newColor.SelectedItem is ComboBoxItem { Tag: int i } ? i : 0;
            AfterSettings(() => Run("category.create", new JsonObject { ["name"] = newName.Text.Trim(), ["color"] = color }));
        };
        add.Children.Add(newName);
        add.Children.Add(newColor);
        add.Children.Add(create);
        panel.Children.Add(add);
        var files = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        var import = new Button { Content = "Importa da file…" };
        import.Click += (_, _) => AfterSettings(async () =>
        {
            if (await PickOpen(".json", ".xml", ".txt") is { } path) { await Run("category.import", new JsonObject { ["path"] = path }); }
        });
        var export = new Button { Content = "Esporta in un file…" };
        export.Click += async (_, _) =>
        {
            if (await PickSave("Categorie", "Categorie", ".json") is { } path) { await Run("category.export", new JsonObject { ["path"] = path }); Say($"Categorie salvate in {path}", false); }
        };
        files.Children.Add(import);
        files.Children.Add(export);
        panel.Children.Add(files);
        return panel;
    }

    /// <summary>The rules page's own part: rules to and from a file, and each account's rules on its server.</summary>
    private void AddRuleFiles(StackPanel panel)
    {
        panel.Children.Add(Heading("File delle regole"));
        var files = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var import = new Button { Content = "Importa regole…" };
        import.Click += (_, _) => AfterSettings(async () =>
        {
            if (await PickOpen(".json", ".rwz", ".sieve", ".txt") is { } path) { await Run("rules.import", new JsonObject { ["path"] = path }); }
        });
        var export = new Button { Content = "Esporta regole…" };
        export.Click += async (_, _) =>
        {
            if (await PickSave("Regole", "Regole", ".json") is { } path) { await Run("rules.export", new JsonObject { ["path"] = path }); Say($"Regole salvate in {path}", false); }
        };
        files.Children.Add(import);
        files.Children.Add(export);
        panel.Children.Add(files);
        panel.Children.Add(Heading("Regole sul server"));
        panel.Children.Add(Note("Le regole che il server applica anche a PC spento: ci sono con Exchange e con i server che usano Sieve (per esempio Fastmail, Infomaniak)."));
        foreach (var a in Folders.Where(f => f.IsHeader && f.Account != FavoritesId))
        {
            var show = new Button { Content = $"Regole sul server di {a.Label}…" };
            show.Click += (_, _) => AfterSettings(() => ServerRules(a));
            panel.Children.Add(show);
        }
    }

    private async Task ServerRules(FolderItem a)
    {
        if (_host is null) { return; }
        JsonNode? answer = null;
        try
        {
            await _host.Run("rules.server", new JsonObject { ["account"] = a.Account, ["refresh"] = true });
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(500);
                answer = await _host.Run("rules.server", new JsonObject { ["account"] = a.Account, ["refresh"] = false });
                if (answer?["pending"]?.GetValue<bool>() != true) { break; }
            }
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        var list = new StackPanel { Spacing = 6, MinWidth = 420 };
        var rules = answer?["rules"]?.AsArray() ?? new JsonArray();
        if (answer?["offered"]?.GetValue<bool>() == false) { list.Children.Add(Note("Il server di questo account non tiene regole sue.")); }
        else if (answer?["error"]?.GetValue<string>() is { Length: > 0 } error) { list.Children.Add(Note(error)); }
        else if (rules.Count == 0) { list.Children.Add(Note("Nessuna regola sul server.")); }
        foreach (var r in rules)
        {
            var id = r?["id"]?.GetValue<string>() ?? "";
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = r?["name"]?.GetValue<string>() ?? r?["rule"]?["name"]?.GetValue<string>() ?? id, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var delete = new Button { Content = "Elimina" };
            delete.Click += async (_, _) =>
            {
                await Run("rules.serverDelete", new JsonObject { ["account"] = a.Account, ["id"] = id });
                row.Visibility = Visibility.Collapsed;
            };
            Grid.SetColumn(delete, 1);
            row.Children.Add(delete);
            list.Children.Add(row);
        }
        var dialog = new ContentDialog
        {
            Title = $"Regole sul server · {a.Label}",
            Content = new ScrollViewer { Content = list, MaxHeight = 460 },
            CloseButtonText = "Chiudi",
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        await dialog.ShowAsync();
    }
}
