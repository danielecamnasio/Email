using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Settings: how the window looks, how the list shows mail, the accounts and their
/// signatures. Each change is made at once (through the engine's commands, or the window's own
/// file for the theme and the accent).</summary>
public sealed partial class MainWindow
{
    private async void Settings_Click(object sender, RoutedEventArgs e) => await ShowSettings();

    /// <summary>The theme dialogs are drawn in: the window's (a dialog opens in a layer of its
    /// own, which doesn't take the theme chosen in Settings by itself).</summary>
    private ElementTheme DialogTheme => (Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;

    /// <summary>The Settings dialog while it's open, and what to do once it closes: one dialog
    /// shows at a time, so adding or removing an account closes it first.</summary>
    private ContentDialog? _settingsDialog;
    private Func<Task>? _afterSettings;

    private void AfterSettings(Func<Task> act)
    {
        _afterSettings = act;
        _settingsDialog?.Hide();
    }

    private async Task ShowSettings(string page = "look")
    {
        if (_host is null) { return; }
        var pages = new Dictionary<string, FrameworkElement>
        {
            ["look"] = LookPage(),
            ["list"] = ListPage(),
            ["accounts"] = AccountsPage(),
            ["signatures"] = await SignaturesPage(),
            ["rules"] = await RulesPage(),
            ["steps"] = await QuickStepsPage(),
            ["vacation"] = await VacationPage(),
            ["data"] = DataPage(),
            ["security"] = await SecurityPage(),
        };
        var bar = new SelectorBar();
        foreach (var (tag, label) in new[] { ("look", "Aspetto"), ("list", "Elenco"), ("accounts", "Account"), ("signatures", "Firme"), ("rules", "Regole"), ("steps", "Passaggi rapidi"), ("vacation", "Risposte automatiche"), ("data", "File PST"), ("security", "Sicurezza") })
        {
            bar.Items.Add(new SelectorBarItem { Text = label, Tag = tag, IsSelected = tag == page });
        }
        var host = new Grid { MinHeight = 380 };
        foreach (var p in pages.Values) { host.Children.Add(p); }
        void Show(string tag)
        {
            foreach (var (k, p) in pages) { p.Visibility = k == tag ? Visibility.Visible : Visibility.Collapsed; }
        }
        Show(page);
        bar.SelectionChanged += (b, _) => Show(b.SelectedItem?.Tag as string ?? "look");
        var body = new StackPanel { Spacing = 16, Width = 700 };
        body.Children.Add(bar);
        body.Children.Add(new ScrollViewer { Content = host, MaxHeight = 520 });
        var dialog = new ContentDialog
        {
            Title = "Impostazioni",
            Content = body,
            CloseButtonText = "Chiudi",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot,
            RequestedTheme = DialogTheme,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 760.0;
        _settingsDialog = dialog;
        _afterSettings = null;
        await dialog.ShowAsync();
        _settingsDialog = null;
        if (_afterSettings is { } then)
        {
            _afterSettings = null;
            await then();
        }
    }

    private static TextBlock Heading(string text) =>
        new() { Text = text, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new Thickness(0, 8, 0, 0) };

    private static TextBlock Note(string text) =>
        new() { Text = text, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"], TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };

    /// <summary>A switch bound to one of the engine's view settings.</summary>
    private ToggleSwitch EngineSwitch(string header, string setting, string command)
    {
        var t = new ToggleSwitch { Header = header, IsOn = SettingOn(setting), OnContent = "Sì", OffContent = "No" };
        t.Toggled += async (_, _) => await Run(command, new JsonObject { ["on"] = t.IsOn });
        return t;
    }

    private FrameworkElement LookPage()
    {
        var ui = Interfaccia.Load();
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Heading("Tema"));
        var theme = new RadioButtons { MaxColumns = 3 };
        foreach (var (code, label) in new[] { ("system", "Come Windows"), ("light", "Chiaro"), ("dark", "Scuro") })
        {
            theme.Items.Add(new RadioButton { Content = label, Tag = code, IsChecked = ui.Theme == code });
        }
        theme.SelectionChanged += (_, _) =>
        {
            if (theme.SelectedItem is RadioButton { Tag: string code })
            {
                ui.Theme = code;
                ui.Save();
                if (Content is FrameworkElement root) { root.RequestedTheme = ui.ElementTheme; }
                // The Settings dialog itself follows at once.
                if (_settingsDialog is not null) { _settingsDialog.RequestedTheme = DialogTheme; }
                _look = Interfaccia.Load();
            }
        };
        panel.Children.Add(theme);

        panel.Children.Add(Heading("Colore di accento"));
        var accent = new ComboBox { MinWidth = 240 };
        foreach (var (name, hex) in Interfaccia.Accents)
        {
            var swatch = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (hex.Length == 7 && uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var v))
            {
                swatch.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
                {
                    Width = 14,
                    Height = 14,
                    Fill = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v)),
                });
            }
            swatch.Children.Add(new TextBlock { Text = name });
            accent.Items.Add(new ComboBoxItem { Content = swatch, Tag = hex, IsSelected = ui.Accent == hex });
        }
        accent.SelectionChanged += (_, _) =>
        {
            if (accent.SelectedItem is ComboBoxItem { Tag: string hex } && hex != ui.Accent)
            {
                ui.Accent = hex;
                ui.Save();
                Say("Il nuovo colore di accento si vedrà alla prossima apertura di Email.", false);
            }
        };
        panel.Children.Add(accent);
        panel.Children.Add(Note("Il colore di accento si applica alla prossima apertura dell'app."));

        panel.Children.Add(Heading("Barra multifunzione"));
        panel.Children.Add(EngineSwitch("Barra estesa (pulsanti grandi con i nomi dei gruppi)", "classicRibbon", "view.classicRibbon"));
        return panel;
    }

    private FrameworkElement ListPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Heading("Elenco dei messaggi"));
        panel.Children.Add(EngineSwitch("Elenco compatto (righe più basse, senza anteprima)", "compact", "view.compact"));
        panel.Children.Add(EngineSwitch("Mostra le prime righe del messaggio", "preview", "view.preview"));
        panel.Children.Add(EngineSwitch("Mostra in gruppi (Oggi, Ieri, La settimana scorsa…)", "groups", "view.groups"));
        panel.Children.Add(EngineSwitch("Raggruppa per conversazione", "conversations", "view.conversations"));
        panel.Children.Add(EngineSwitch("Posta evidenziata (posta in arrivo divisa in Evidenziata e Altra)", "focused", "view.focused"));
        return panel;
    }

    private FrameworkElement AccountsPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Heading("Account"));
        var accounts = Folders.Where(f => f.IsHeader).ToList();
        if (accounts.Count == 0) { panel.Children.Add(Note("Nessun account.")); }
        foreach (var a in accounts)
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var who = new StackPanel();
            who.Children.Add(new TextBlock { Text = a.Name, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] });
            who.Children.Add(Note(a.Status));
            row.Children.Add(who);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var dav = new Button { Content = "Calendario e contatti…" };
            dav.Click += (_, _) => AfterSettings(() => EditDav(a));
            var remove = new Button { Content = "Rimuovi" };
            remove.Click += (_, _) => AfterSettings(() => RemoveAccount(a));
            buttons.Children.Add(dav);
            buttons.Children.Add(remove);
            Grid.SetColumn(buttons, 1);
            row.Children.Add(buttons);
            panel.Children.Add(row);
        }
        var add = new Button { Content = "Aggiungi account", Margin = new Thickness(0, 8, 0, 0) };
        add.Click += (s, e) => AfterSettings(() =>
        {
            AddAccount_Click(s, e);
            return Task.CompletedTask;
        });
        panel.Children.Add(add);
        panel.Children.Add(Note("Rimuovendo un account vengono tolte da Email la posta scaricata e la password salvata; la posta sul server resta com'è."));
        return panel;
    }

    /// <summary>Each account's signatures: written here, and which goes on new messages and on replies.</summary>
    private async Task<FrameworkElement> SignaturesPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        var accounts = Folders.Where(f => f.IsHeader).ToList();
        if (accounts.Count == 0 || _host is null)
        {
            panel.Children.Add(Note("Aggiungi un account per scrivere le sue firme."));
            return panel;
        }
        var account = new ComboBox { Header = "Account", MinWidth = 280 };
        foreach (var a in accounts) { account.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Account }); }
        var which = new ComboBox { Header = "Firma", MinWidth = 280 };
        var name = new TextBox { Header = "Nome della firma" };
        var text = new TextBox { Header = "Testo", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, MaxHeight = 220 };
        var forNew = new ComboBox { Header = "Per i messaggi nuovi", MinWidth = 200 };
        var forReply = new ComboBox { Header = "Per risposte e inoltri", MinWidth = 200 };
        var save = new Button { Content = "Salva firma", Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        var delete = new Button { Content = "Elimina firma" };
        var signatures = new JsonArray();
        var filling = false;

        string Account() => (account.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

        async Task Load(string? pick = null)
        {
            filling = true;
            try
            {
                var r = await _host.Run("account.signatures", new JsonObject { ["account"] = Account() });
                signatures = r?["signatures"]?.AsArray().DeepClone().AsArray() ?? new JsonArray();
                which.Items.Clear();
                foreach (var sig in signatures.OfType<JsonNode>()) { which.Items.Add(sig["name"]?.GetValue<string>() ?? ""); }
                which.Items.Add("Nuova firma…");
                foreach (var (box, current) in new[] { (forNew, r?["new"]?.GetValue<string>()), (forReply, r?["reply"]?.GetValue<string>()) })
                {
                    box.Items.Clear();
                    box.Items.Add("(nessuna)");
                    foreach (var sig in signatures.OfType<JsonNode>()) { box.Items.Add(sig["name"]?.GetValue<string>() ?? ""); }
                    box.SelectedItem = current is { Length: > 0 } ? current : "(nessuna)";
                }
                which.SelectedIndex = pick is not null ? Math.Max(0, which.Items.IndexOf(pick)) : 0;
                ShowOne();
            }
            catch (EngineException ex)
            {
                Say(ex.Message, true);
            }
            finally
            {
                filling = false;
            }
        }

        void ShowOne()
        {
            var sig = signatures.OfType<JsonNode>().FirstOrDefault(x => x["name"]?.GetValue<string>() == which.SelectedItem as string);
            name.Text = sig?["name"]?.GetValue<string>() ?? "";
            text.Text = sig?["text"]?.GetValue<string>() ?? "";
            delete.IsEnabled = sig is not null;
            var code = sig?["code"]?.GetValue<bool>() ?? false;
            text.IsReadOnly = code;
            if (code) { Say("Questa firma è in HTML: qui si vede il testo, ma non si può modificare.", false); }
        }

        account.SelectionChanged += async (_, _) => await Load();
        which.SelectionChanged += (_, _) => { if (!filling) { ShowOne(); } };
        save.Click += async (_, _) =>
        {
            var n = name.Text.Trim();
            if (n.Length == 0) { Say("Dai un nome alla firma.", true); return; }
            var old = which.SelectedItem as string;
            await Run("account.setSignature", new JsonObject { ["account"] = Account(), ["signature"] = text.Text, ["name"] = n });
            // Renamed: the one under the old name goes.
            if (old is { Length: > 0 } && old != n && signatures.OfType<JsonNode>().Any(x => x["name"]?.GetValue<string>() == old))
            {
                await Run("account.removeSignature", new JsonObject { ["account"] = Account(), ["name"] = old });
            }
            Say($"Firma «{n}» salvata.", false);
            await Load(n);
        };
        delete.Click += async (_, _) =>
        {
            if (which.SelectedItem is not string n || !signatures.OfType<JsonNode>().Any(x => x["name"]?.GetValue<string>() == n)) { return; }
            await Run("account.removeSignature", new JsonObject { ["account"] = Account(), ["name"] = n });
            await Load();
        };
        async Task Defaults()
        {
            if (filling) { return; }
            JsonNode? Pick(ComboBox b) => b.SelectedItem is string v && v != "(nessuna)" ? JsonValue.Create(v) : null;
            await Run("account.signatureDefaults", new JsonObject { ["account"] = Account(), ["new"] = Pick(forNew), ["reply"] = Pick(forReply) });
        }
        forNew.SelectionChanged += async (_, _) => await Defaults();
        forReply.SelectionChanged += async (_, _) => await Defaults();

        panel.Children.Add(Heading("Firme"));
        panel.Children.Add(account);
        panel.Children.Add(which);
        panel.Children.Add(name);
        panel.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(save);
        buttons.Children.Add(delete);
        panel.Children.Add(buttons);
        var defaults = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        defaults.Children.Add(forNew);
        defaults.Children.Add(forReply);
        panel.Children.Add(defaults);
        panel.Children.Add(Note("La firma scelta viene aggiunta da sola in fondo ai messaggi nuovi, alle risposte e agli inoltri."));
        account.SelectedIndex = 0;
        return panel;
    }

    /// An account's calendar and contacts servers, and their own sign-in when it isn't the
    /// mail's (Infomaniak's: the account's short user name and an app password).
    private async Task EditDav(FolderItem a)
    {
        var infomaniak = a.Name.EndsWith("@ik.me", StringComparison.OrdinalIgnoreCase)
            || a.Name.EndsWith("@ikmail.com", StringComparison.OrdinalIgnoreCase)
            || a.Name.EndsWith("@etik.com", StringComparison.OrdinalIgnoreCase)
            || a.Name.EndsWith("@infomaniak.ch", StringComparison.OrdinalIgnoreCase);
        var server = infomaniak ? "https://sync.infomaniak.com/" : "";
        var caldav = new TextBox { Header = "Indirizzo del calendario (CalDAV)", Text = server, PlaceholderText = "https://… (vuoto: trovato dall'indirizzo)" };
        var carddav = new TextBox { Header = "Indirizzo dei contatti (CardDAV)", Text = server, PlaceholderText = "https://… (vuoto: trovato dall'indirizzo)" };
        var own = new CheckBox { Content = "Accesso diverso da quello della posta", IsChecked = infomaniak };
        var user = new TextBox { Header = "Nome utente", PlaceholderText = infomaniak ? "per esempio AB12345" : "" };
        var password = new PasswordBox { Header = "Password" };
        void Sign() => user.Visibility = password.Visibility = own.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        own.Checked += (_, _) => Sign();
        own.Unchecked += (_, _) => Sign();
        Sign();
        var form = new StackPanel { Spacing = 10, Width = 440 };
        form.Children.Add(Note($"Account: {a.Name}"));
        if (infomaniak)
        {
            form.Children.Add(Note("Infomaniak usa per calendario e contatti un nome utente breve (come AB12345) e una password per le app: li trovi su config.infomaniak.com, scegliendo un dispositivo Linux e poi \"Sincronizzazione manuale\"."));
        }
        foreach (var x in new FrameworkElement[] { caldav, carddav, own, user, password }) { form.Children.Add(x); }
        var dialog = new ContentDialog
        {
            Title = "Calendario e contatti",
            Content = new ScrollViewer { Content = form, MaxHeight = 560 },
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
        var args = new JsonObject { ["account"] = a.Account, ["caldav"] = caldav.Text.Trim(), ["carddav"] = carddav.Text.Trim() };
        if (own.IsChecked == true)
        {
            if (user.Text.Trim().Length == 0) { Say("Scrivi il nome utente di calendario e contatti.", true); return; }
            args["username"] = user.Text.Trim();
            args["password"] = password.Password;
        }
        else
        {
            args["username"] = null;
        }
        await Run("account.dav", args);
        Say("Calendario e contatti impostati: si sincronizzano al prossimo Invia/ricevi.", false);
        await Run("mail.sync", new JsonObject { ["account"] = a.Account });
    }
}
