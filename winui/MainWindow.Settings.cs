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

    /// <summary>The Settings window while it's open, and the page it shows. It's a window of its
    /// own, moved and sized as the user likes; the dialogs its pages ask with open in it.</summary>
    private Window? _settingsWindow;
    private bool _settingsActive;
    private Func<Task>? _settingsReload;

    /// <summary>Where a dialog opens: in Settings while it's the window in use, else in this one.</summary>
    private XamlRoot DialogRoot =>
        _settingsActive && _settingsWindow?.Content?.XamlRoot is { } r ? r
        : _popupActive && _popupWindow?.Content?.XamlRoot is { } p ? p
        : _composeWindowActive && _composeWindow?.Content?.XamlRoot is { } c ? c
        : Content.XamlRoot;

    /// <summary>What a page asks of the main window (a dialog, a file to pick), and the page shown again after.</summary>
    private async void AfterSettings(Func<Task> act)
    {
        await act();
        if (_settingsReload is { } reload) { await reload(); }
    }

    /// <summary>Settings' sections, each a list of pages, as the left column and the middle one show them.</summary>
    private (string Id, string Glyph, string Label, (string Id, string Label)[] Pages)[] SettingsSections =>
    [
        ("account", "\uE77B", "Account", [("accounts", "Account di posta"), ("signatures", "Firme"), ("oauth", "Accesso con Google e Microsoft")]),
        ("data", "\uE8A5", "File di dati", [("data", "File PST e OST")]),
        ("general", "\uE713", "Generale", [("look", "Aspetto"), ("text", "Testo ed elenchi"), ("start", "Avvio e aggiornamenti"), ("notifications", "Notifiche"), ("tray", "Area di notifica"), ("keys", "Scorciatoie da tastiera"), ("security", "Sicurezza")]),
        ("mail", "\uE715", "Email", [("list", "Elenco dei messaggi"), ("writing", "Scrittura"), ("favorites", "Preferiti e posta unificata"), ("junk", "Posta indesiderata"), ("categories", "Categorie"), ("rules", "Regole"), ("vacation", "Risposte automatiche")]),
        ("calendar", "\uE787", "Calendario", [("calendarsList", "I miei calendari"), ("calendarOptions", "Opzioni"), ("calendars", "Altri calendari")]),
        ("people", "\uE716", "Persone", [("contacts", "Contatti degli account")]),
        ("drive", "\uE753", "Drive", [("nextcloud", "Account Nextcloud"), ("explorer", "Esplora file")]),
        ("documents", "\uE8A5", "Documenti", [("docs", "Documenti")]),
    ];

    private async Task<FrameworkElement> SettingsPage(string id) => id switch
    {
        "accounts" => AccountsPage(),
        "signatures" => await SignaturesPage(),
        "data" => DataPage(),
        "security" => await SecurityPage(),
        "list" => ListPage(),
        "rules" => await RulesPage(),
        "vacation" => await VacationPage(),
        "junk" => await JunkPage(),
        "oauth" => OAuthPage(),
        "favorites" => FavoritesPage(),
        "writing" => WritingPage(),
        "text" => TextPage(),
        "start" => StartPage(),
        "keys" => KeysPage(),
        "categories" => CategoriesPage(),
        "calendarsList" => CalendarsListPage(),
        "calendarOptions" => CalendarOptionsPage(),
        "notifications" => NotificationsPage(),
        "tray" => TrayPage(),
        "calendars" => CalendarsPage(),
        "contacts" => ContactsPage(),
        "nextcloud" => await NextcloudPage(),
        "explorer" => await DriveExplorerPage(),
        "docs" => DocumentsSettingsPage(),
        _ => LookPage(),
    };

    private async Task ShowSettings(string page = "look")
    {
        if (_host is null) { return; }
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            await _settingsGo!(page);
            return;
        }
        var w = new Window { Title = "Impostazioni" };
        w.SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
        w.ExtendsContentIntoTitleBar = true;
        w.AppWindow.TitleBar.PreferredHeightOption = Microsoft.UI.Windowing.TitleBarHeightOption.Tall;
        w.AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        w.AppWindow.Resize(new Windows.Graphics.SizeInt32(1240, 840));

        var root = new Grid { RequestedTheme = DialogTheme };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var title = new Grid { Padding = new Thickness(16, 0, 0, 0), Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        title.Children.Add(new TextBlock { Text = "Impostazioni", Style = TextStyle("CaptionTextBlockStyle"), VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(title);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);
        // Narrower window, narrower side columns, so the page keeps its room.
        body.SizeChanged += (_, e) =>
        {
            var wide = e.NewSize.Width >= 1100;
            body.ColumnDefinitions[0].Width = new GridLength(wide ? 270 : e.NewSize.Width >= 800 ? 210 : 170);
            body.ColumnDefinitions[1].Width = new GridLength(wide ? 250 : e.NewSize.Width >= 800 ? 190 : 150);
        };

        // Left: the search and the sections.
        var left = new StackPanel { Spacing = 4, Padding = new Thickness(20, 20, 20, 20) };
        var search = new AutoSuggestBox { PlaceholderText = "Cerca impostazioni", CornerRadius = new CornerRadius(16), QueryIcon = new SymbolIcon(Symbol.Find), Margin = new Thickness(0, 0, 0, 16) };
        left.Children.Add(search);
        var sections = new StackPanel { Spacing = 2 };
        left.Children.Add(sections);
        body.Children.Add(left);

        // Middle: the section's pages.
        var middle = new StackPanel { Spacing = 2, Padding = new Thickness(4, 20, 16, 20) };
        var middleBox = new Border { Child = middle, BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(1, 0, 0, 0) };
        Grid.SetColumn(middleBox, 1);
        body.Children.Add(middleBox);

        // Right: the page, under its title.
        var right = new Grid
        {
            Background = Res("LayerFillColorDefaultBrush"),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1, 1, 0, 0),
            CornerRadius = new CornerRadius(8, 0, 0, 0),
        };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var pageTitle = new TextBlock { Style = TextStyle("SubtitleTextBlockStyle") };
        right.Children.Add(new Border { Child = pageTitle, Padding = new Thickness(26, 22, 26, 20), BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 0, 1) });
        var pageHost = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
        var scroll = new ScrollViewer { Content = new Border { Child = pageHost, Padding = new Thickness(26, 20, 26, 26) } };
        Grid.SetRow(scroll, 1);
        right.Children.Add(scroll);
        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        // A row of the left or middle column: the accent mark before the one chosen.
        Button Row(string label, string? glyph, bool on, Func<Task> act)
        {
            var g = new Grid { ColumnSpacing = 12 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = on ? Res("AccentFillColorDefaultBrush") : null, VerticalAlignment = VerticalAlignment.Center });
            if (glyph is not null)
            {
                var icon = new FontIcon { Glyph = glyph, FontSize = 16, Foreground = on ? Res("AccentTextFillColorPrimaryBrush") : Res("TextFillColorPrimaryBrush") };
                Grid.SetColumn(icon, 1);
                g.Children.Add(icon);
            }
            var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, 2);
            g.Children.Add(t);
            var b = new Button
            {
                Content = g,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0, 8, 8, 8),
                Background = on ? Res("SubtleFillColorSecondaryBrush") : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
            };
            b.Click += async (_, _) => await act();
            return b;
        }

        var section = SettingsSections.First(x => x.Pages.Any(p => p.Id == page)).Id;
        var shown = page;
        async Task Draw()
        {
            sections.Children.Clear();
            foreach (var x in SettingsSections)
            {
                var id = x.Id;
                sections.Children.Add(Row(x.Label, x.Glyph, id == section, async () =>
                {
                    section = id;
                    shown = SettingsSections.First(y => y.Id == id).Pages[0].Id;
                    search.Text = "";
                    await Draw();
                }));
            }
            var query = search.Text.Trim();
            var pages = query.Length > 0
                ? SettingsSections.SelectMany(x => x.Pages.Select(p => (p.Id, Label: p.Label, Section: x.Label)))
                    .Where(p => p.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase) || p.Section.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                    .ToList()
                : SettingsSections.First(x => x.Id == section).Pages.Select(p => (p.Id, p.Label, Section: "")).ToList();
            middle.Children.Clear();
            foreach (var p in pages)
            {
                var id = p.Id;
                middle.Children.Add(Row(p.Label, null, id == shown, async () => { shown = id; await Draw(); }));
            }
            if (pages.Count == 0) { middle.Children.Add(new TextBlock { Text = "Nessuna impostazione trovata.", Opacity = 0.7, Margin = new Thickness(15, 8, 0, 0) }); }
            pageTitle.Text = SettingsSections.SelectMany(x => x.Pages).FirstOrDefault(p => p.Id == shown).Label ?? "";
            pageHost.Content = await SettingsPage(shown);
        }
        search.TextChanged += async (_, _) => await Draw();
        _settingsReload = Draw;
        _settingsGo = async p =>
        {
            shown = p;
            section = SettingsSections.First(x => x.Pages.Any(y => y.Id == p)).Id;
            await Draw();
        };

        w.Content = root;
        w.SetTitleBar(title);
        w.Activated += (_, e) => _settingsActive = e.WindowActivationState != WindowActivationState.Deactivated;
        w.Closed += (_, _) =>
        {
            _settingsWindow = null;
            _settingsActive = false;
            _settingsReload = null;
            _settingsGo = null;
        };
        _settingsWindow = w;
        await Draw();
        w.Activate();
    }

    private Func<string, Task>? _settingsGo;

    /// <summary>Calendario: the calendars of others and those on the Internet.</summary>
    private FrameworkElement CalendarsPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Note("Aggiungi al calendario quello di un'altra persona del tuo account, o un calendario pubblicato su Internet (iCal)."));
        var shared = new Button { Content = "Apri il calendario di un'altra persona…" };
        shared.Click += (_, _) => AfterSettings(OpenSharedCalendar);
        var web = new Button { Content = "Iscriviti a un calendario Internet…" };
        web.Click += (_, _) => AfterSettings(SubscribeCalendar);
        panel.Children.Add(shared);
        panel.Children.Add(web);
        return panel;
    }

    /// <summary>Persone: where each account's contacts and calendar come from.</summary>
    private FrameworkElement ContactsPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Note("Gmail, iCloud e Yahoo portano contatti e calendario da soli. Per gli altri account indica qui i loro server CalDAV e CardDAV."));
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
        if (accounts.Count == 0) { panel.Children.Add(Note("Nessun account.")); }
        foreach (var a in accounts)
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = a.Label, VerticalAlignment = VerticalAlignment.Center });
            var dav = new Button { Content = "Calendario e contatti…" };
            dav.Click += (_, _) => AfterSettings(() => EditDav(a));
            Grid.SetColumn(dav, 1);
            row.Children.Add(dav);
            panel.Children.Add(row);
        }
        return panel;
    }

    private static TextBlock Heading(string text) =>
        new() { Text = text, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new Thickness(0, 16, 0, 2) };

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
                // The Settings window itself follows at once.
                if (_settingsWindow?.Content is FrameworkElement sw) { sw.RequestedTheme = DialogTheme; }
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
        // Off for now: each app takes the colour of its icon. Kept, greyed, to come back.
        accent.IsEnabled = Interfaccia.AccentChoiceOn;
        panel.Children.Add(accent);
        panel.Children.Add(Note(Interfaccia.AccentChoiceOn
            ? "Il colore di accento si applica alla prossima apertura dell'app."
            : "Per ora ogni app usa il colore della sua icona: Email il giallo, Calendario il rosso, Persone il blu, Note il verde."));

        panel.Children.Add(Heading("Barra multifunzione"));
        panel.Children.Add(EngineSwitch("Barra estesa (pulsanti grandi con i nomi dei gruppi)", "classicRibbon", "view.classicRibbon"));
        return panel;
    }

    private FrameworkElement ListPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(EngineSwitch("Elenco compatto (righe più basse, senza anteprima)", "compact", "view.compact"));
        panel.Children.Add(EngineSwitch("Mostra le prime righe del messaggio", "preview", "view.preview"));
        panel.Children.Add(EngineSwitch("Mostra in gruppi (Oggi, Ieri, La settimana scorsa…)", "groups", "view.groups"));
        panel.Children.Add(EngineSwitch("Raggruppa per conversazione", "conversations", "view.conversations"));
        panel.Children.Add(EngineSwitch("Posta evidenziata (posta in arrivo divisa in Evidenziata e Altra)", "focused", "view.focused"));
        panel.Children.Add(Heading("Colonne"));
        panel.Children.Add(Note("Cosa mostra ogni riga dell'elenco dei messaggi. Mittente e oggetto non si possono nascondere entrambi."));
        var shown = _settings?["listColumns"] is JsonArray cols ? cols.Select(c => c?.GetValue<string>() ?? "").ToHashSet() : Views.MessageRow.AllParts.ToHashSet();
        foreach (var (code, label) in new[] { ("from", "Mittente"), ("subject", "Oggetto"), ("received", "Data di arrivo"), ("size", "Dimensione"),
            ("importance", "Priorità alta"), ("attachment", "Allegati"), ("categories", "Categorie"), ("flag", "Contrassegno") })
        {
            var box = new CheckBox { Content = label, IsChecked = shown.Contains(code) };
            box.Click += async (_, _) =>
            {
                await Run("view.listColumns", new JsonObject { ["column"] = code, ["shown"] = box.IsChecked == true });
                // Refused (From and Subject both hidden): the box goes back as it was.
                var now = _settings?["listColumns"] is JsonArray c2 && c2.Any(x => x?.GetValue<string>() == code);
                if (now != (box.IsChecked == true)) { box.IsChecked = now; }
            };
            panel.Children.Add(box);
        }
        var all = new HyperlinkButton { Content = "Mostra tutte le colonne" };
        all.Click += async (_, _) =>
        {
            foreach (var code in Views.MessageRow.AllParts) { await Run("view.listColumns", new JsonObject { ["column"] = code, ["shown"] = true }); }
            foreach (var box in panel.Children.OfType<CheckBox>()) { box.IsChecked = true; }
        };
        panel.Children.Add(all);
        return panel;
    }

    private FrameworkElement AccountsPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
        if (accounts.Count == 0) { panel.Children.Add(Note("Nessun account.")); }
        foreach (var a in accounts)
        {
            // Each account a card: its name to change, its address and state, its buttons under them.
            var card = new StackPanel { Spacing = 8 };
            card.Children.Add(new TextBlock { Text = a.Name, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], TextWrapping = TextWrapping.Wrap });
            if (a.Status.Length > 0) { card.Children.Add(Note(a.Status)); }
            var nameRow = new Grid { ColumnSpacing = 8 };
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBox { Header = "Nome dell'account", Text = _look.AccountLabels.GetValueOrDefault(a.Account, ""), PlaceholderText = a.Name };
            var saveName = new Button { Content = "Salva", VerticalAlignment = VerticalAlignment.Bottom };
            saveName.Click += (_, _) => { SaveAccountName(a, name.Text); Say("Nome dell'account salvato.", false); };
            nameRow.Children.Add(name);
            Grid.SetColumn(saveName, 1);
            nameRow.Children.Add(saveName);
            card.Children.Add(nameRow);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var dav = new Button { Content = "Calendario e contatti…" };
            dav.Click += (_, _) => AfterSettings(() => EditDav(a));
            var remove = new Button { Content = "Rimuovi" };
            remove.Click += (_, _) => AfterSettings(() => RemoveAccount(a));
            var more = new Button { Content = "Indirizzi e altro…" };
            more.Click += (_, _) => AfterSettings(() => AccountMore(a));
            buttons.Children.Add(more);
            buttons.Children.Add(dav);
            buttons.Children.Add(remove);
            card.Children.Add(buttons);
            AddTrustedCertificates(card, a.Account);
            panel.Children.Add(new Border
            {
                Child = card,
                Padding = new Thickness(16),
                CornerRadius = new CornerRadius(8),
                Background = Res("CardBackgroundFillColorDefaultBrush"),
                BorderBrush = Res("CardStrokeColorDefaultBrush"),
                BorderThickness = new Thickness(1),
            });
        }
        var add = new Button { Content = "Aggiungi account", Margin = new Thickness(0, 8, 0, 0) };
        add.Click += (s, e) => AddAccount_Click(s, e);
        panel.Children.Add(add);
        panel.Children.Add(Note("Rimuovendo un account vengono tolte da Email la posta scaricata e la password salvata; la posta sul server resta com'è."));
        return panel;
    }

    /// <summary>Each account's signatures: written here, and which goes on new messages and on replies.</summary>
    private async Task<FrameworkElement> SignaturesPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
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
        var save = new Button { Content = "Salva firma", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"] };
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
            XamlRoot = DialogRoot,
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
