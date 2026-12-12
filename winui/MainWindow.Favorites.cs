using System.Text.Json.Nodes;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Favorites at the top of the folder pane: All Inboxes and All Sent (every account's
/// together) and the folders chosen, each opened from there as from its account.</summary>
public sealed partial class MainWindow
{
    /// <summary>The account id Favorites' own rows go by (no account has it).</summary>
    private const string FavoritesId = "★";

    /// <summary>Favorites as the engine last said them.</summary>
    private JsonNode? _favorites;

    /// <summary>Favorites' rows, before the accounts'.</summary>
    private List<FolderItem> FavoriteItems(JsonArray accounts)
    {
        var items = new List<FolderItem>();
        if (_favorites is null || _favorites["show"]?.GetValue<bool>() == false || accounts.Count == 0) { return items; }
        var folded = _look.FoldedAccounts.Contains(FavoritesId);
        var rows = new List<FolderItem>();
        long UnreadOf(string role) => accounts.Sum(a => (a?["folders"]?.AsArray() ?? new JsonArray())
            .Where(f => f?["role"]?.GetValue<string>() == role).Sum(f => f?["unread"]?.GetValue<long>() ?? 0));
        if (_favorites["allInboxes"]?.GetValue<bool>() == true)
        {
            rows.Add(new FolderItem(FavoritesId, "unified:inbox", "Tutta la Posta in arrivo", false, "inbox") { Unread = UnreadOf("inbox") });
        }
        if (_favorites["allSent"]?.GetValue<bool>() == true)
        {
            rows.Add(new FolderItem(FavoritesId, "unified:sent", "Tutta la Posta inviata", false, "sent"));
        }
        foreach (var fav in _favorites["folders"]?.AsArray() ?? new JsonArray())
        {
            var account = fav?["account"]?.GetValue<string>() ?? "";
            var path = fav?["folder"]?.GetValue<string>() ?? "";
            var a = accounts.FirstOrDefault(x => x?["account"]?.GetValue<string>() == account);
            var f = a?["folders"]?.AsArray().FirstOrDefault(x => x?["path"]?.GetValue<string>() == path);
            if (f is null) { continue; }
            var name = f["name"]?.GetValue<string>() ?? path;
            // With more accounts, whose folder it is.
            if (accounts.Count > 1)
            {
                var who = _look.AccountLabels.GetValueOrDefault(account, "") is { Length: > 0 } l ? l : a?["email"]?.GetValue<string>() ?? account;
                name += " · " + who;
            }
            rows.Add(new FolderItem(FavoritesId, account + "\u0002" + path, name, false, f["role"]?.GetValue<string>() ?? "")
            {
                Unread = f["unread"]?.GetValue<long>() ?? 0,
            });
        }
        if (rows.Count == 0) { return items; }
        items.Add(new FolderItem(FavoritesId, "", "Preferiti", true, "") { Label = "Preferiti", Folded = folded });
        if (!folded) { items.AddRange(rows); }
        return items;
    }

    /// <summary>A favorite picked: All Inboxes or All Sent, or the folder in its account.</summary>
    private async Task OpenFavorite(FolderItem f)
    {
        SearchBox.Text = "";
        if (f.Path.StartsWith("unified:", StringComparison.Ordinal))
        {
            await Run("folder.unified", new JsonObject { ["role"] = f.Path["unified:".Length..] });
            return;
        }
        var parts = f.Path.Split('\u0002', 2);
        if (parts.Length == 2) { await Run("folder.open", new JsonObject { ["account"] = parts[0], ["folder"] = parts[1] }); }
    }

    /// <summary>The folder a row opens, a favorite's included: (account, folder), or null.</summary>
    private static (string Account, string Folder)? RealFolder(FolderItem f)
    {
        if (f.IsHeader) { return null; }
        if (f.Account != FavoritesId) { return (f.Account, f.Path); }
        var parts = f.Path.Split('\u0002', 2);
        return parts.Length == 2 ? (parts[0], parts[1]) : null;
    }

    private bool IsFavorite(string account, string folder) =>
        (_favorites?["folders"]?.AsArray() ?? new JsonArray()).Any(x => x?["account"]?.GetValue<string>() == account && x?["folder"]?.GetValue<string>() == folder);

    /// <summary>The menu of Favorites' heading and of its rows.</summary>
    private void FavoritesMenu(MenuFlyout menu, FolderItem f)
    {
        MenuFlyoutItem Item(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
            return i;
        }
        if (f.IsHeader)
        {
            var inboxes = _favorites?["allInboxes"]?.GetValue<bool>() == true;
            var sent = _favorites?["allSent"]?.GetValue<bool>() == true;
            Item(inboxes ? "Togli Tutta la Posta in arrivo" : "Mostra Tutta la Posta in arrivo", "", () => Run("view.allInboxes", new JsonObject { ["on"] = !inboxes }));
            Item(sent ? "Togli Tutta la Posta inviata" : "Mostra Tutta la Posta inviata", "", () => Run("view.allSent", new JsonObject { ["on"] = !sent }));
            menu.Items.Add(new MenuFlyoutSeparator());
            Item("Nascondi i Preferiti", "", () => Run("view.favorites", new JsonObject { ["on"] = false }));
            return;
        }
        if (f.Path.StartsWith("unified:", StringComparison.Ordinal))
        {
            var command = f.Path == "unified:sent" ? "view.allSent" : "view.allInboxes";
            Item("Togli dai Preferiti", "", () => Run(command, new JsonObject { ["on"] = false }));
            return;
        }
        if (RealFolder(f) is { } real)
        {
            Item("Togli dai Preferiti", "", () => Run("folder.favorite", new JsonObject { ["account"] = real.Account, ["folder"] = real.Folder, ["on"] = false }));
            Item("Segna tutti come letti", "", () => Run("mail.markAllRead", new JsonObject { ["account"] = real.Account, ["folder"] = real.Folder }));
        }
    }

    /// <summary>Settings › Posta › Preferiti e posta unificata: each part on or off.</summary>
    private FrameworkElement FavoritesPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Note("I Preferiti stanno in cima alla colonna delle cartelle. La posta unificata mette insieme la stessa cartella di tutti gli account."));
        ToggleSwitch Switch(string header, string key, string command)
        {
            var t = new ToggleSwitch { Header = header, IsOn = _favorites?[key]?.GetValue<bool>() ?? false, OnContent = "Sì", OffContent = "No" };
            t.Toggled += async (_, _) => await Run(command, new JsonObject { ["on"] = t.IsOn });
            return t;
        }
        var show = Switch("Mostra i Preferiti", "show", "view.favorites");
        var inboxes = Switch("Tutta la Posta in arrivo (di tutti gli account insieme)", "allInboxes", "view.allInboxes");
        var sent = Switch("Tutta la Posta inviata (di tutti gli account insieme)", "allSent", "view.allSent");
        // Without Favorites, what's in them has nowhere to show.
        void Follow() => inboxes.IsEnabled = sent.IsEnabled = show.IsOn;
        show.Toggled += (_, _) => Follow();
        Follow();
        panel.Children.Add(show);
        panel.Children.Add(inboxes);
        panel.Children.Add(sent);
        panel.Children.Add(Note("Le cartelle si aggiungono e si tolgono dai Preferiti con il tasto destro sulla cartella."));
        return panel;
    }
}
