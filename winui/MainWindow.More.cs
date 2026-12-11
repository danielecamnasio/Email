using System.Globalization;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Quick Steps (several actions on the selected mail in one click), Automatic replies
/// (the server answers while you're away), and other people's and Internet calendars.</summary>
public sealed partial class MainWindow
{
    // ---- Quick Steps ----

    private static readonly (string Code, string Label)[] StepActions =
    [
        ("markRead", "Segna come letto"), ("flag", "Contrassegna"), ("pin", "Fissa in alto"),
        ("categorize", "Assegna la categoria"), ("moveTo", "Sposta nella cartella"), ("archive", "Archivia"), ("delete", "Elimina"),
    ];

    /// <summary>The ribbon's Quick Steps menu: each one runs on the mail selected.</summary>
    private async void QuickStepsMenu_Opening(object? sender, object e)
    {
        QuickStepsMenu.Items.Clear();
        JsonArray steps = new();
        try { steps = (await _host!.Run("quickStep.list"))?.AsArray().DeepClone().AsArray() ?? new JsonArray(); }
        catch (Exception) { }
        foreach (var s in steps.OfType<JsonNode>())
        {
            var name = s["name"]?.GetValue<string>() ?? "";
            var item = new MenuFlyoutItem { Text = name, Icon = new FontIcon { Glyph = "" } };
            item.Click += async (_, _) => await Run("quickStep.run", new JsonObject { ["name"] = name });
            QuickStepsMenu.Items.Add(item);
        }
        if (steps.Count > 0) { QuickStepsMenu.Items.Add(new MenuFlyoutSeparator()); }
        var manage = new MenuFlyoutItem { Text = steps.Count == 0 ? "Crea un passaggio rapido…" : "Gestisci i passaggi rapidi…", Icon = new FontIcon { Glyph = "" } };
        manage.Click += async (_, _) => await ShowSettings("steps");
        QuickStepsMenu.Items.Add(manage);
    }

    private async Task<FrameworkElement> QuickStepsPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Heading("Passaggi rapidi"));
        panel.Children.Add(Note("Un passaggio rapido fa più cose insieme sui messaggi selezionati: per esempio li segna come letti e li sposta in una cartella. Si usano da Home › Passaggi rapidi."));
        var list = new StackPanel { Spacing = 6 };
        panel.Children.Add(list);
        async Task Load()
        {
            list.Children.Clear();
            JsonArray steps;
            try { steps = (await _host!.Run("quickStep.list"))?.AsArray().DeepClone().AsArray() ?? new JsonArray(); }
            catch (EngineException ex) { Say(ex.Message, true); return; }
            if (steps.Count == 0) { list.Children.Add(Note("Nessun passaggio rapido.")); }
            foreach (var st in steps.OfType<JsonNode>())
            {
                var name = st["name"]?.GetValue<string>() ?? "";
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = name, Style = TextStyle("BodyStrongTextBlockStyle") });
                text.Children.Add(Note(StepText(st)));
                row.Children.Add(text);
                var delete = new Button { Content = "Elimina" };
                delete.Click += async (_, _) => { await Run("quickStep.delete", new JsonObject { ["name"] = name }); await Load(); };
                Grid.SetColumn(delete, 1);
                row.Children.Add(delete);
                list.Children.Add(row);
            }
        }

        panel.Children.Add(Heading("Nuovo passaggio rapido"));
        var name = new TextBox { Header = "Nome", PlaceholderText = "per esempio: Fatture" };
        var picks = new StackPanel { Spacing = 4 };
        var checks = new List<(CheckBox Box, string Code)>();
        foreach (var (code, label) in StepActions)
        {
            var c = new CheckBox { Content = label };
            checks.Add((c, code));
            picks.Children.Add(c);
        }
        var account = new ComboBox { Header = "Account della cartella", MinWidth = 240 };
        foreach (var a in Folders.Where(f => f.IsHeader)) { account.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Account }); }
        var folder = new ComboBox { Header = "Cartella", MinWidth = 240 };
        account.SelectionChanged += (_, _) =>
        {
            folder.Items.Clear();
            var id = (account.SelectedItem as ComboBoxItem)?.Tag as string;
            foreach (var f in Folders.Where(f => !f.IsHeader && f.Account == id)) { folder.Items.Add(new ComboBoxItem { Content = f.Name, Tag = f.Path }); }
            folder.SelectedIndex = folder.Items.Count > 0 ? 0 : -1;
        };
        account.SelectedIndex = account.Items.Count > 0 ? 0 : -1;
        var category = new ComboBox { Header = "Categoria", MinWidth = 240 };
        foreach (var c in _categories.OfType<JsonNode>()) { category.Items.Add(new ComboBoxItem { Content = c["label"]?.GetValue<string>(), Tag = c["name"]?.GetValue<string>() }); }
        category.SelectedIndex = category.Items.Count > 0 ? 0 : -1;
        var forward = new TextBox { Header = "Inoltra anche a (facoltativo)", PlaceholderText = "nome@esempio.it" };
        var add = new Button { Content = "Crea passaggio rapido", Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        add.Click += async (_, _) =>
        {
            if (name.Text.Trim().Length == 0) { Say("Dai un nome al passaggio rapido.", true); return; }
            var actions = new JsonArray();
            JsonObject? move = null;
            foreach (var (box, code) in checks.Where(c => c.Box.IsChecked == true))
            {
                switch (code)
                {
                    case "categorize":
                        if ((category.SelectedItem as ComboBoxItem)?.Tag is string cat) { actions.Add(new JsonObject { ["do"] = "categorize", ["value"] = cat }); }
                        break;
                    case "moveTo":
                        if ((folder.SelectedItem as ComboBoxItem)?.Tag is string path) { move = new JsonObject { ["do"] = "moveTo", ["value"] = path }; }
                        break;
                    case "archive": move = new JsonObject { ["do"] = "moveToRole", ["value"] = "archive" }; break;
                    case "delete": move = new JsonObject { ["do"] = "delete" }; break;
                    default: actions.Add(new JsonObject { ["do"] = code }); break;
                }
            }
            // A move goes last, one at most.
            if (move is not null) { actions.Add(move); }
            var args = new JsonObject { ["name"] = name.Text.Trim(), ["actions"] = actions };
            if (forward.Text.Trim().Length > 0) { args["forward"] = new JsonObject { ["to"] = forward.Text.Trim() }; }
            if (actions.Count == 0 && forward.Text.Trim().Length == 0) { Say("Scegli almeno un'azione.", true); return; }
            await Run("quickStep.create", args);
            name.Text = "";
            forward.Text = "";
            foreach (var (box, _) in checks) { box.IsChecked = false; }
            await Load();
        };
        foreach (var x in new FrameworkElement[] { name, picks, category, account, folder, forward, add }) { panel.Children.Add(x); }
        panel.Children.Add(Note("Se scegli più spostamenti (cartella, archivia, elimina) vale l'ultimo: un messaggio si sposta una volta sola."));
        await Load();
        return panel;
    }

    private string StepText(JsonNode st)
    {
        var parts = (st["actions"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(a =>
        {
            var code = a["do"]?.GetValue<string>();
            var v = a["value"]?.ToString();
            return code switch
            {
                "moveTo" => "sposta in " + (Folders.FirstOrDefault(f => !f.IsHeader && f.Path == v)?.Name ?? v),
                "moveToRole" => v == "archive" ? "archivia" : "sposta in " + v,
                "categorize" => "categoria " + v,
                _ => (StepActions.FirstOrDefault(x => x.Code == code).Label ?? code ?? "").ToLowerInvariant(),
            };
        }).ToList();
        if (st["forward"]?["to"]?.GetValue<string>() is { Length: > 0 } to) { parts.Insert(0, "inoltra a " + to); }
        return parts.Count == 0 ? "" : char.ToUpper(string.Join(", ", parts)[0], It) + string.Join(", ", parts)[1..];
    }

    // ---- Automatic replies ----

    private async Task<FrameworkElement> VacationPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Heading("Risposte automatiche"));
        panel.Children.Add(Note("Quando sei via, il server risponde da solo a chi ti scrive. Funziona con gli account il cui server lo permette (Exchange, o IMAP con i filtri Sieve)."));
        var accounts = Folders.Where(f => f.IsHeader).ToList();
        if (accounts.Count == 0 || _host is null) { panel.Children.Add(Note("Aggiungi un account.")); return panel; }
        var account = new ComboBox { Header = "Account", MinWidth = 280 };
        foreach (var a in accounts) { account.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Account }); }
        var state = Note("");
        var on = new ToggleSwitch { Header = "Invia risposte automatiche", OnContent = "Sì", OffContent = "No" };
        var subject = new TextBox { Header = "Oggetto", PlaceholderText = "Fuori ufficio" };
        var text = new TextBox { Header = "Messaggio", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 100 };
        var from = new CalendarDatePicker { Header = "Dal (facoltativo)", FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday };
        var until = new CalendarDatePicker { Header = "Al (facoltativo)", FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday };
        string Id() => (account.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        async Task Load()
        {
            state.Text = "Lettura dal server…";
            try
            {
                await _host.Run("account.vacation", new JsonObject { ["account"] = Id(), ["refresh"] = true });
                JsonNode? v = null;
                // The server answers in a moment ({"pending": true} meanwhile): asked again until it has.
                for (var i = 0; i < 30; i++)
                {
                    await Task.Delay(500);
                    v = await _host.Run("account.vacation", new JsonObject { ["account"] = Id(), ["refresh"] = false });
                    if (v?["pending"] is null) { break; }
                }
                if (v?["error"]?.GetValue<string>() is { Length: > 0 } err) { state.Text = err; return; }
                var got = v?["vacation"];
                if (got is null)
                {
                    state.Text = "Il server non ha risposto: forse questo account non permette le risposte automatiche.";
                    return;
                }
                on.IsOn = got["enabled"]?.GetValue<bool>() ?? false;
                subject.Text = got["subject"]?.GetValue<string>() ?? "";
                text.Text = got["text"]?.GetValue<string>() ?? "";
                DateTimeOffset? Day(string k) => DateTime.TryParse(got[k]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
                from.Date = Day("from");
                until.Date = Day("until");
                state.Text = "";
            }
            catch (EngineException ex) { state.Text = ex.Message; }
        }
        account.SelectionChanged += async (_, _) => await Load();
        var save = new Button { Content = "Salva", Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        save.Click += async (_, _) =>
        {
            var args = new JsonObject { ["account"] = Id(), ["enabled"] = on.IsOn, ["subject"] = subject.Text, ["text"] = text.Text };
            if (from.Date is { } f) { args["from"] = f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            if (until.Date is { } u) { args["until"] = u.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            await Run("account.setVacation", args);
            Say(on.IsOn ? "Risposte automatiche attive." : "Risposte automatiche disattivate.", false);
        };
        var dates = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        dates.Children.Add(from);
        dates.Children.Add(until);
        foreach (var x in new FrameworkElement[] { account, state, on, subject, text, dates, save }) { panel.Children.Add(x); }
        account.SelectedIndex = 0;
        return panel;
    }

    // ---- Other calendars ----

    private async Task OpenSharedCalendar()
    {
        var who = await AskText("Apri il calendario di un'altra persona", "Indirizzo email (vedrai quando è libera o occupata)", "", "Apri");
        if (string.IsNullOrWhiteSpace(who)) { return; }
        await Run("calendar.openShared", new JsonObject { ["email"] = who.Trim() });
        await LoadCalendar();
    }

    private async Task SubscribeCalendar()
    {
        var url = await AskText("Iscriviti a un calendario Internet", "Indirizzo del calendario (iCal, webcal://…)", "", "Iscriviti");
        if (string.IsNullOrWhiteSpace(url)) { return; }
        await Run("calendar.subscribe", new JsonObject { ["url"] = url.Trim() });
        Say("Calendario aggiunto: gli eventi compaiono dopo il primo aggiornamento.", false);
        await LoadCalendar();
    }
}
