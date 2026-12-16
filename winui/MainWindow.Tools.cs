using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Three pages of Settings: the rules that sort incoming mail, Outlook data files
/// (.pst) brought in and written out, and the keys that sign and encrypt mail (S/MIME, OpenPGP).</summary>
public sealed partial class MainWindow
{
    private static readonly (string Code, string Label)[] RuleConditions =
    [
        ("from", "Il mittente contiene"), ("to", "Il destinatario contiene"), ("subject", "L'oggetto contiene"),
        ("anyText", "Il testo contiene"), ("hasAttachment", "Ha allegati"), ("bulk", "È una newsletter o un invio di massa"),
    ];

    private static readonly (string Code, string Label)[] RuleActions =
    [
        ("moveTo", "Sposta nella cartella"), ("markRead", "Segna come letto"), ("flag", "Contrassegna"),
        ("pin", "Fissa in alto"), ("categorize", "Assegna la categoria"), ("delete", "Elimina"),
    ];

    private async void Rules_Click(object sender, RoutedEventArgs e) => await ShowSettings("rules");

    private async void MessagePdf_Click(object sender, RoutedEventArgs e)
    {
        if (_readingKey is null) { Say("Apri prima un messaggio.", false); return; }
        await SaveMessagePdf();
    }

    private async Task<FrameworkElement> RulesPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Note("Le regole agiscono sulla posta che arriva: se un messaggio corrisponde alla condizione, Email fa l'azione scelta."));
        var list = new StackPanel { Spacing = 6 };
        panel.Children.Add(list);

        async Task Load()
        {
            list.Children.Clear();
            JsonArray rules;
            try
            {
                rules = (await _host!.Run("rules.list"))?.AsArray().DeepClone().AsArray() ?? new JsonArray();
            }
            catch (EngineException ex)
            {
                Say(ex.Message, true);
                return;
            }
            if (rules.Count == 0) { list.Children.Add(Note("Nessuna regola.")); }
            var index = 0;
            foreach (var r in rules.OfType<JsonNode>())
            {
                var i = index++;
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = r["name"]?.GetValue<string>() ?? "", Style = TextStyle("BodyStrongTextBlockStyle") });
                text.Children.Add(Note(RuleText(r)));
                row.Children.Add(text);
                var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                var run = new Button { Content = "Applica ora" };
                ToolTipService.SetToolTip(run, "Applica la regola alla posta già in arrivo");
                run.Click += async (_, _) =>
                {
                    try
                    {
                        var res = await _host!.Run("rules.run", new JsonObject { ["index"] = i, ["inbox"] = true });
                        Say($"Regola applicata a {res?["matched"]?.GetValue<int>() ?? 0} messaggi.", false);
                    }
                    catch (EngineException ex) { Say(ex.Message, true); }
                };
                var delete = new Button { Content = "Elimina" };
                delete.Click += async (_, _) =>
                {
                    await Run("rules.delete", new JsonObject { ["index"] = i });
                    await Load();
                };
                buttons.Children.Add(run);
                buttons.Children.Add(delete);
                Grid.SetColumn(buttons, 1);
                row.Children.Add(buttons);
                list.Children.Add(row);
            }
        }

        // A new rule.
        panel.Children.Add(Heading("Nuova regola"));
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
        var account = new ComboBox { Header = "Account", MinWidth = 240 };
        foreach (var a in accounts) { account.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Account }); }
        var name = new TextBox { Header = "Nome della regola" };
        var condition = new ComboBox { Header = "Se", MinWidth = 240 };
        foreach (var (code, label) in RuleConditions) { condition.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
        condition.SelectedIndex = 0;
        var value = new TextBox { Header = "Testo da cercare", PlaceholderText = "per esempio: newsletter@negozio.it" };
        var action = new ComboBox { Header = "Allora", MinWidth = 240 };
        foreach (var (code, label) in RuleActions) { action.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
        action.SelectedIndex = 0;
        var folder = new ComboBox { Header = "Cartella", MinWidth = 240 };
        var category = new ComboBox { Header = "Categoria", MinWidth = 240 };
        foreach (var c in _categories.OfType<JsonNode>()) { category.Items.Add(new ComboBoxItem { Content = c["label"]?.GetValue<string>(), Tag = c["name"]?.GetValue<string>() }); }
        string Code(ComboBox b) => (b.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        void Fields()
        {
            value.Visibility = Code(condition) is "hasAttachment" or "bulk" ? Visibility.Collapsed : Visibility.Visible;
            folder.Visibility = Code(action) == "moveTo" ? Visibility.Visible : Visibility.Collapsed;
            category.Visibility = Code(action) == "categorize" ? Visibility.Visible : Visibility.Collapsed;
        }
        void Folders_()
        {
            folder.Items.Clear();
            foreach (var f in Folders.Where(f => !f.IsHeader && f.Account == Code(account)))
            {
                folder.Items.Add(new ComboBoxItem { Content = f.Name, Tag = f.Path });
            }
            folder.SelectedIndex = folder.Items.Count > 0 ? 0 : -1;
        }
        account.SelectionChanged += (_, _) => Folders_();
        condition.SelectionChanged += (_, _) => Fields();
        action.SelectionChanged += (_, _) => Fields();
        var add = new Button { Content = "Aggiungi regola", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"] };
        add.Click += async (_, _) =>
        {
            var cond = Code(condition);
            var act = Code(action);
            if (cond is not ("hasAttachment" or "bulk") && value.Text.Trim().Length == 0) { Say("Scrivi il testo da cercare.", true); return; }
            var c = new JsonObject { ["if"] = cond };
            if (cond is not ("hasAttachment" or "bulk")) { c["value"] = value.Text.Trim(); }
            var a = new JsonObject { ["do"] = act };
            if (act == "moveTo")
            {
                if (Code(folder).Length == 0) { Say("Scegli la cartella.", true); return; }
                a["value"] = Code(folder);
            }
            if (act == "categorize")
            {
                if (Code(category).Length == 0) { Say("Scegli la categoria.", true); return; }
                a["value"] = Code(category);
            }
            var label = name.Text.Trim().Length > 0 ? name.Text.Trim() : $"{(condition.SelectedItem as ComboBoxItem)?.Content} {value.Text.Trim()}".Trim();
            await Run("rules.add", new JsonObject
            {
                ["rule"] = new JsonObject
                {
                    ["name"] = label,
                    ["conditions"] = new JsonArray(c),
                    ["actions"] = new JsonArray(a),
                    ["account"] = Code(account),
                },
            });
            name.Text = "";
            value.Text = "";
            await Load();
        };
        foreach (var x in new FrameworkElement[] { account, name, condition, value, action, folder, category, add }) { panel.Children.Add(x); }
        account.SelectedIndex = accounts.Count > 0 ? 0 : -1;
        Fields();
        await Load();
        AddRuleFiles(panel);
        return panel;
    }

    private string RuleText(JsonNode r)
    {
        var conditions = (r["conditions"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(c =>
        {
            var label = RuleConditions.FirstOrDefault(x => x.Code == c["if"]?.GetValue<string>()).Label ?? c["if"]?.ToString() ?? "";
            return c["value"] is JsonValue v ? $"{label.ToLowerInvariant()} «{v}»" : label.ToLowerInvariant();
        });
        var actions = (r["actions"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(a =>
        {
            var code = a["do"]?.GetValue<string>();
            var label = RuleActions.FirstOrDefault(x => x.Code == code).Label ?? code ?? "";
            var v = a["value"];
            if (code == "moveTo" && v is JsonValue path)
            {
                var f = Folders.FirstOrDefault(x => !x.IsHeader && x.Path == path.ToString());
                return $"{label.ToLowerInvariant()} {f?.Name ?? path.ToString()}";
            }
            return v is JsonValue s ? $"{label.ToLowerInvariant()} {s}" : label.ToLowerInvariant();
        });
        var on = r["enabled"]?.GetValue<bool>() ?? true ? "" : " (disattivata)";
        return $"Se {string.Join(r["matchAll"]?.GetValue<bool>() ?? true ? " e " : " o ", conditions)}: {string.Join(", ", actions)}{on}";
    }

    private FrameworkElement DataPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Heading("Importa"));
        panel.Children.Add(Note("Puoi aprire la posta di un file .pst o .ost di Outlook: diventa un account su questo computer. Email non scrive mai nel file originale: lavora su una copia accanto."));
        var import = new Button { Content = "Importa un file .pst o .ost…" };
        import.Click += (_, _) => AfterSettings(async () =>
        {
            var path = await PickOpen(".pst", ".ost");
            if (path is null) { return; }
            Say("Importazione in corso: può richiedere qualche minuto.", false);
            await Run("account.importPst", new JsonObject { ["path"] = path });
        });
        panel.Children.Add(import);

        panel.Children.Add(Heading("Esporta"));
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
        var account = new ComboBox { Header = "Account da esportare", MinWidth = 280 };
        foreach (var a in accounts) { account.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Account }); }
        account.SelectedIndex = accounts.Count > 0 ? 0 : -1;
        panel.Children.Add(account);
        var export = new Button { Content = "Esporta in un file .pst…" };
        export.Click += (_, _) =>
        {
            if ((account.SelectedItem as ComboBoxItem)?.Tag is not string id) { return; }
            AfterSettings(async () =>
            {
                var path = await PickSave("Posta", "File di dati di Outlook", ".pst");
                if (path is null) { return; }
                Say("Esportazione in corso: può richiedere qualche minuto.", false);
                await Run("account.exportPst", new JsonObject { ["path"] = path, ["account"] = id });
            });
        };
        panel.Children.Add(export);
        panel.Children.Add(Note("Se il file esiste già, i messaggi vengono aggiunti senza doppioni."));
        return panel;
    }

    private async Task<FrameworkElement> SecurityPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
        if (accounts.Count == 0 || _host is null)
        {
            panel.Children.Add(Note("Aggiungi un account per usare firma e cifratura."));
            return panel;
        }
        var account = new ComboBox { Header = "Account", MinWidth = 280 };
        foreach (var a in accounts) { account.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Account }); }
        string Id() => (account.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        var smimeState = Note("");
        var pgpState = Note("");
        async Task Load()
        {
            try
            {
                var c = await _host.Run("security.certificates", new JsonObject { ["account"] = Id() });
                smimeState.Text = c?["inUse"] is JsonObject use
                    ? "Certificato in uso: " + (use["subject"]?.GetValue<string>() ?? use["email"]?.GetValue<string>() ?? "sì")
                    : "Nessun certificato S/MIME.";
                var k = await _host.Run("pgp.keys", new JsonObject { ["account"] = Id() });
                pgpState.Text = (k?["inUse"] is JsonObject key ? "Chiave in uso: " + (key["fingerprint"]?.GetValue<string>() ?? "sì") : "Nessuna chiave OpenPGP personale.")
                    + $" Chiavi pubbliche di altri: {k?["known"]?.GetValue<int>() ?? 0}.";
            }
            catch (EngineException ex) { Say(ex.Message, true); }
        }
        account.SelectionChanged += async (_, _) => await Load();
        panel.Children.Add(account);

        panel.Children.Add(Heading("S/MIME"));
        panel.Children.Add(smimeState);
        var p12Password = new PasswordBox { Header = "Password del file del certificato", Width = 280 };
        panel.Children.Add(p12Password);
        var p12 = new Button { Content = "Importa certificato (.p12, .pfx)…" };
        p12.Click += async (_, _) =>
        {
            // The picker opens over the dialog: no second dialog is shown.
            var path = await PickOpen(".p12", ".pfx");
            if (path is null) { return; }
            await Run("security.import", new JsonObject { ["path"] = path, ["password"] = p12Password.Password, ["account"] = Id() });
            p12Password.Password = "";
            await Load();
        };
        panel.Children.Add(p12);
        var sign = new ToggleSwitch { Header = "Firma tutti i messaggi", OnContent = "Sì", OffContent = "No" };
        var encrypt = new ToggleSwitch { Header = "Cifra quando tutti i destinatari possono leggere la posta cifrata", OnContent = "Sì", OffContent = "No" };
        sign.Toggled += async (_, _) => await Run("security.defaults", new JsonObject { ["sign"] = sign.IsOn, ["account"] = Id() });
        encrypt.Toggled += async (_, _) => await Run("security.defaults", new JsonObject { ["autoEncrypt"] = encrypt.IsOn, ["account"] = Id() });
        panel.Children.Add(sign);
        panel.Children.Add(encrypt);

        panel.Children.Add(Heading("OpenPGP"));
        panel.Children.Add(pgpState);
        var passphrase = new PasswordBox { Header = "Passphrase della chiave", Width = 280 };
        panel.Children.Add(passphrase);
        var secret = new Button { Content = "Importa la tua chiave segreta (.asc, .gpg, .key)…" };
        secret.Click += async (_, _) =>
        {
            var path = await PickOpen(".asc", ".gpg", ".key");
            if (path is null) { return; }
            await Run("pgp.import", new JsonObject { ["path"] = path, ["passphrase"] = passphrase.Password, ["account"] = Id() });
            passphrase.Password = "";
            await Load();
        };
        var pub = new Button { Content = "Importa chiavi pubbliche di altri…" };
        pub.Click += async (_, _) =>
        {
            var path = await PickOpen(".asc", ".gpg", ".key", ".pub");
            if (path is null) { return; }
            await Run("pgp.importPublic", new JsonObject { ["path"] = path, ["account"] = Id() });
            await Load();
        };
        panel.Children.Add(secret);
        panel.Children.Add(pub);
        account.SelectedIndex = 0;
        await Load();
        return panel;
    }
}
