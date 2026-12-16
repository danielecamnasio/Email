using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>
/// Drive's Nextcloud accounts: adding one (signing in on Nextcloud's own page in the browser, or
/// with an app password made there), removing it, and Settings › Drive › Account Nextcloud. The
/// host keeps the list and the keychain the app passwords (apps/mailcraft-host/src/drive.rs).
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The accounts as the host last listed them: <c>{id, server, user, name}</c>.</summary>
    private JsonArray _driveAccounts = new();

    /// <summary>The account Drive shows; null when there is none.</summary>
    private string? _driveAccount;

    private async Task LoadDriveAccounts()
    {
        if (_host is null) { return; }
        try
        {
            _driveAccounts = (await _host.Drive("drive.accounts"))?["accounts"]?.AsArray().DeepClone().AsArray() ?? new JsonArray();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
        var ids = _driveAccounts.Select(a => a?["id"]?.GetValue<string>()).ToList();
        if (_driveAccount is null || !ids.Contains(_driveAccount)) { _driveAccount = ids.FirstOrDefault(); _drivePath = ""; }
    }

    /// <summary>An account added or removed: Drive and Settings show the list as it is now.</summary>
    private async Task DriveAccountsChanged()
    {
        await LoadDriveAccounts();
        if (_moduleViews.ContainsKey("drive"))
        {
            ShowDriveAccounts();
            await LoadDrive(_drivePlace);
        }
        if (_settingsReload is { } reload) { await reload(); }
    }

    /// <summary>Adding a Nextcloud account: the server's address, then Nextcloud's own sign-in
    /// page in the browser; or, folded under it, a user and an app password made on Nextcloud.</summary>
    private async Task AddNextcloud()
    {
        if (_host is null) { return; }
        var panel = new StackPanel { Spacing = 16, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(new TextBlock
        {
            Text = "Scrivi l'indirizzo del tuo Nextcloud. Si apre la sua pagina di accesso nel browser: entri come fai di solito e Nextcloud crea una password per Deskloft, così la tua non passa da qui.",
            TextWrapping = TextWrapping.Wrap,
        });
        var server = new TextBox { Header = "Indirizzo del server", PlaceholderText = "cloud.esempio.it" };
        panel.Children.Add(server);
        var manual = new StackPanel { Spacing = 12 };
        manual.Children.Add(Note("Se la pagina di accesso non si può usare: in Nextcloud apri Impostazioni personali › Sicurezza, crea una «password per le app» e scrivila qui insieme al nome utente."));
        var user = new TextBox { Header = "Nome utente" };
        var password = new PasswordBox { Header = "Password per le app" };
        manual.Children.Add(user);
        manual.Children.Add(password);
        panel.Children.Add(new Expander { Header = "Accedi con una password per le app", Content = manual, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });

        var form = new FormPopup(this) { Title = "Aggiungi account Nextcloud", Content = panel, PrimaryButtonText = "Accedi" };
        if (await form.ShowAsync() != ContentDialogResult.Primary) { return; }
        if (server.Text.Trim().Length == 0) { Say("Scrivi l'indirizzo del server Nextcloud.", true); return; }
        var withPassword = user.Text.Trim().Length > 0 && password.Password.Length > 0;
        try
        {
            if (withPassword)
            {
                Say("Collegamento a Nextcloud…", false);
                await _host.Drive("drive.addPassword", new JsonObject { ["server"] = server.Text.Trim(), ["user"] = user.Text.Trim(), ["password"] = password.Password });
            }
            else
            {
                Say("Si è aperta la pagina di Nextcloud nel browser: accedi lì e torna qui.", false);
                await _host.Drive("drive.add", new JsonObject { ["server"] = server.Text.Trim() });
            }
            Say("Account Nextcloud aggiunto.", false);
        }
        catch (EngineException e)
        {
            Say("Nextcloud non aggiunto: " + e.Message, true);
        }
    }

    private async Task RemoveNextcloud(string id, string name)
    {
        if (_host is null) { return; }
        var sure = new FormPopup(this)
        {
            Title = "Rimuovere l'account?",
            Content = new TextBlock { Text = $"{name} non comparirà più in Drive. I file restano su Nextcloud.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Rimuovi",
        };
        if (await sure.ShowAsync() != ContentDialogResult.Primary) { return; }
        try { await _host.Drive("drive.remove", new JsonObject { ["account"] = id }); }
        catch (EngineException e) { Say(e.Message, true); }
    }

    /// <summary>Settings › Drive › Account Nextcloud.</summary>
    private async Task<FrameworkElement> NextcloudPage()
    {
        await LoadDriveAccounts();
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Note("I file dei tuoi account Nextcloud compaiono nell'app Drive. La password per Deskloft la crea Nextcloud ed è conservata nel Gestore credenziali di Windows."));
        if (_driveAccounts.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Nessun account Nextcloud.", Opacity = 0.75 });
        }
        foreach (var a in _driveAccounts)
        {
            var id = a?["id"]?.GetValue<string>() ?? "";
            var name = a?["name"]?.GetValue<string>() ?? id;
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new FontIcon { Glyph = "", FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = a?["user"]?.GetValue<string>() ?? "", Style = TextStyle("BodyStrongTextBlockStyle") });
            words.Children.Add(new TextBlock { Text = a?["server"]?.GetValue<string>() ?? "", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.75 });
            Grid.SetColumn(words, 1);
            row.Children.Add(words);
            var remove = new Button { Content = "Rimuovi" };
            remove.Click += async (_, _) => await RemoveNextcloud(id, name);
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            panel.Children.Add(new Border { Child = row, Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(8), Background = Res("CardBackgroundFillColorDefaultBrush"), BorderBrush = Res("CardStrokeColorDefaultBrush"), BorderThickness = new Thickness(1) });
        }
        var add = new Button { Content = "Aggiungi account Nextcloud", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"], Margin = new Thickness(0, 8, 0, 0) };
        add.Click += async (_, _) => await AddNextcloud();
        panel.Children.Add(add);
        return panel;
    }
}
