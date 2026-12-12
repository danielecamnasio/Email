using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>An account's other addresses (to send from), the shared mailboxes it opens (an
/// Exchange account's), and the details its organisation's signature takes.</summary>
public sealed partial class MainWindow
{
    private async Task AccountMore(FolderItem a)
    {
        var account = _shownAccounts?.FirstOrDefault(x => x?["account"]?.GetValue<string>() == a.Account);
        var panel = new StackPanel { Spacing = 10, Width = 480 };
        panel.Children.Add(Heading("Altri indirizzi da cui inviare"));
        panel.Children.Add(Note("Indirizzi della stessa casella (alias): li scegli nel campo Da quando scrivi."));
        foreach (var x in account?["addresses"]?.AsArray() ?? new JsonArray())
        {
            var address = x?["address"]?.GetValue<string>() ?? "";
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = x?["name"]?.GetValue<string>() ?? "";
            row.Children.Add(new TextBlock { Text = name.Length > 0 ? $"{name} <{address}>" : address, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var remove = new Button { Content = "Togli" };
            remove.Click += async (_, _) => { await Run("account.removeAddress", new JsonObject { ["account"] = a.Account, ["address"] = address }); row.Visibility = Visibility.Collapsed; };
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            panel.Children.Add(row);
        }
        var newAddress = new TextBox { Header = "Nuovo indirizzo", PlaceholderText = "alias@esempio.it" };
        var newName = new TextBox { Header = "Nome mostrato (facoltativo)" };
        panel.Children.Add(newAddress);
        panel.Children.Add(newName);
        panel.Children.Add(Heading("Caselle condivise"));
        panel.Children.Add(Note("Solo per gli account Exchange e Microsoft 365: una casella a cui hai accesso, letta e usata per inviare."));
        var shared = new TextBox { Header = "Indirizzo della casella condivisa", PlaceholderText = "ufficio@azienda.it" };
        panel.Children.Add(shared);
        panel.Children.Add(Heading("I tuoi dati per la firma dell'organizzazione"));
        var title = new TextBox { Header = "Ruolo" };
        var department = new TextBox { Header = "Reparto" };
        var phone = new TextBox { Header = "Telefono" };
        var mobile = new TextBox { Header = "Cellulare" };
        var company = new TextBox { Header = "Azienda" };
        foreach (var t in new[] { title, department, phone, mobile, company }) { panel.Children.Add(t); }
        var dialog = new ContentDialog
        {
            Title = a.Label,
            Content = new ScrollViewer { Content = panel, MaxHeight = 560 },
            PrimaryButtonText = "Salva",
            CloseButtonText = "Chiudi",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || _host is null) { return; }
        try
        {
            if (newAddress.Text.Trim().Length > 0)
            {
                var args = new JsonObject { ["account"] = a.Account, ["address"] = newAddress.Text.Trim() };
                if (newName.Text.Trim().Length > 0) { args["name"] = newName.Text.Trim(); }
                await _host.Run("account.setAddress", args);
            }
            if (shared.Text.Trim().Length > 0) { await _host.Run("account.addSharedMailbox", new JsonObject { ["account"] = a.Account, ["address"] = shared.Text.Trim() }); }
            var details = new JsonObject { ["account"] = a.Account };
            foreach (var (key, box) in new[] { ("title", title), ("department", department), ("phone", phone), ("mobile", mobile), ("company", company) })
            {
                if (box.Text.Trim().Length > 0) { details[key] = box.Text.Trim(); }
            }
            if (details.Count > 1) { await _host.Run("account.details", details); }
            Say("Impostazioni dell'account salvate.", false);
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
        await Refresh();
    }
}
