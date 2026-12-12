using System.Text.Json.Nodes;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Folders and accounts: a folder moved (into another, up, down), emptied, an account's
/// folders back in A to Z order, how often it's checked, kept online only; working offline.</summary>
public sealed partial class MainWindow
{
    /// <summary>What the list shows (folder, unified, outbox), as the engine last said.</summary>
    private string _viewKind = "";

    private async void WorkOffline_Click(object sender, RoutedEventArgs e) =>
        await Run("mail.workOffline", new JsonObject { ["on"] = !SettingOn("workOffline") });

    /// <summary>Lavora offline says which way it is.</summary>
    private void ShowOffline()
    {
        var off = SettingOn("workOffline");
        OfflineText.Text = off ? "Torna online" : "Lavora offline";
    }

    /// <summary>A folder's own entries in its menu.</summary>
    private void AddFolderActions(MenuFlyout menu, FolderItem f)
    {
        MenuFlyoutItem Item(IList<MenuFlyoutItemBase> to, string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text };
            if (glyph.Length > 0) { i.Icon = new FontIcon { Glyph = glyph }; }
            i.Click += async (_, _) => await act();
            to.Add(i);
            return i;
        }
        var arrange = new MenuFlyoutSubItem { Text = "Sposta cartella", Icon = new FontIcon { Glyph = "" } };
        Item(arrange.Items, "Più su", "", () => Run("folder.moveUp", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path }));
        Item(arrange.Items, "Più giù", "", () => Run("folder.moveDown", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path }));
        Item(arrange.Items, "In un'altra cartella…", "", () => MoveFolderInto(f)).IsEnabled = f.Role is "" or "other";
        menu.Items.Add(arrange);
        var emptied = f.Role is "trash" or "junk" ? "Svuota cartella (per sempre)" : "Svuota cartella";
        Item(menu.Items, emptied, "", () => EmptyFolder(f));
    }

    /// <summary>An account heading's own entries in its menu.</summary>
    private void AddAccountActions(MenuFlyout menu, FolderItem a)
    {
        MenuFlyoutItem Item(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text };
            if (glyph.Length > 0) { i.Icon = new FontIcon { Glyph = glyph }; }
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
            return i;
        }
        Item("Ordina le cartelle dalla A alla Z", "", () => Run("folder.sortAZ", new JsonObject { ["account"] = a.Account }));
        Item("Controlla la posta ogni…", "", () => CheckEvery(a));
        Item("Svuota il Cestino", "", () => EmptyFolder(Folders.FirstOrDefault(f => f.Account == a.Account && f.Role == "trash")));
    }

    private async Task EmptyFolder(FolderItem? f)
    {
        if (f is null) { Say("Questo account non ha un Cestino.", false); return; }
        var forGood = f.Role is "trash" or "junk";
        var why = forGood ? $"I messaggi in «{f.Name}» saranno eliminati per sempre." : $"I messaggi in «{f.Name}» andranno nel Cestino.";
        if (!await Confirm("Svuotare la cartella?", why, "Svuota")) { return; }
        await Run("folder.empty", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path });
    }

    private async Task MoveFolderInto(FolderItem f)
    {
        var pick = new ComboBox { Header = "Sposta dentro", MinWidth = 320 };
        pick.Items.Add(new ComboBoxItem { Content = "(in cima, fuori da ogni cartella)", Tag = "" });
        foreach (var other in Folders.Where(x => !x.IsHeader && x.Account == f.Account && x.Path != f.Path && !x.Path.StartsWith(f.Path, StringComparison.Ordinal)))
        {
            pick.Items.Add(new ComboBoxItem { Content = other.Name, Tag = other.Path });
        }
        pick.SelectedIndex = 0;
        var dialog = new ContentDialog
        {
            Title = $"Sposta «{f.Name}»",
            Content = pick,
            PrimaryButtonText = "Sposta",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || pick.SelectedItem is not ComboBoxItem { Tag: string parent }) { return; }
        await Run("folder.move", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path, ["parent"] = parent });
    }

    private async Task CheckEvery(FolderItem a)
    {
        var pick = new ComboBox { Header = "Controlla la posta nuova", MinWidth = 320 };
        foreach (var (code, label) in new[] { ("0", "Appena arriva (se il server lo dice)"), ("5", "Ogni 5 minuti"), ("15", "Ogni 15 minuti"), ("30", "Ogni 30 minuti"), ("60", "Ogni ora"), ("hand", "Solo quando premo Invia/ricevi") })
        {
            pick.Items.Add(new ComboBoxItem { Content = label, Tag = code });
        }
        pick.SelectedIndex = 0;
        var online = new CheckBox { Content = "Solo online: non tenere la posta di questo account sul PC" };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(pick);
        panel.Children.Add(online);
        var dialog = new ContentDialog
        {
            Title = a.Label,
            Content = panel,
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || pick.SelectedItem is not ComboBoxItem { Tag: string tag }) { return; }
        var args = new JsonObject { ["account"] = a.Account };
        if (tag == "hand") { args["byHand"] = true; } else { args["minutes"] = int.Parse(tag, It); }
        await Run("account.checkEvery", args);
        if (online.IsChecked == true) { await Run("account.onlineOnly", new JsonObject { ["account"] = a.Account, ["on"] = true }); }
    }

    /// <summary>Posta in uscita's own entries in a message's menu.</summary>
    private void AddOutboxActions(MenuFlyout menu, MessageRow row)
    {
        if (_viewKind != "outbox") { return; }
        var edit = new MenuFlyoutItem { Text = "Modifica prima di inviare", Icon = new FontIcon { Glyph = "" } };
        edit.Click += async (_, _) => await Run("outbox.edit", new JsonObject { ["key"] = row.Key });
        var send = new MenuFlyoutItem { Text = "Invia adesso", Icon = new FontIcon { Glyph = "" } };
        send.Click += async (_, _) => await Run("outbox.send", new JsonObject { ["key"] = row.Key });
        menu.Items.Insert(0, new MenuFlyoutSeparator());
        menu.Items.Insert(0, send);
        menu.Items.Insert(0, edit);
    }
}
