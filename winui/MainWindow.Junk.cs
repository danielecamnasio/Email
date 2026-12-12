using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Junk mail: the senders blocked (their mail goes to Junk) and those trusted (never
/// taken for junk), each an address or a whole @domain.</summary>
public sealed partial class MainWindow
{
    private async void JunkLists_Click(object sender, RoutedEventArgs e) => await ShowSettings("junk");

    /// <summary>Settings › Posta › Posta indesiderata.</summary>
    private async Task<FrameworkElement> JunkPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Note("La posta dei mittenti bloccati va in Posta indesiderata; quella dei mittenti attendibili non ci finisce mai. Puoi scrivere un indirizzo o un intero dominio, come @esempio.it."));
        JsonNode? lists = null;
        try
        {
            lists = _host is null ? null : await _host.Run("junk.lists");
        }
        catch (EngineException e)
        {
            panel.Children.Add(Note(e.Message));
            return panel;
        }
        foreach (var (key, title) in new[] { ("blocked", "Mittenti bloccati"), ("safe", "Mittenti attendibili") })
        {
            panel.Children.Add(Heading(title));
            var entries = (lists?[key]?.AsArray() ?? new JsonArray()).Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList();
            if (entries.Count == 0) { panel.Children.Add(Note("Nessuno.")); }
            foreach (var entry in entries)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = entry, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var remove = new Button { Content = "Togli" };
                var list = key;
                remove.Click += (_, _) => AfterSettings(() => Run("junk.edit", new JsonObject { ["list"] = list, ["entry"] = entry, ["on"] = false }));
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                panel.Children.Add(row);
            }
            var add = new Grid { ColumnSpacing = 8 };
            add.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            add.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var box = new TextBox { PlaceholderText = "nome@esempio.it oppure @esempio.it" };
            var addButton = new Button { Content = "Aggiungi" };
            var which = key;
            addButton.Click += (_, _) =>
            {
                var entry = box.Text.Trim();
                if (entry.Length == 0) { return; }
                AfterSettings(() => Run("junk.edit", new JsonObject { ["list"] = which, ["entry"] = entry, ["on"] = true }));
            };
            add.Children.Add(box);
            Grid.SetColumn(addButton, 1);
            add.Children.Add(addButton);
            panel.Children.Add(add);
        }
        return panel;
    }
}
