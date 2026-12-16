using System.Globalization;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Automatic replies (the server answers while you're away), and other people's and Internet calendars.</summary>
public sealed partial class MainWindow
{
    // ---- Automatic replies ----

    private async Task<FrameworkElement> VacationPage()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(Note("Quando sei via, il server risponde da solo a chi ti scrive. Funziona con gli account il cui server lo permette (Exchange, o IMAP con i filtri Sieve)."));
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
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
        var save = new Button { Content = "Salva", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"] };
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
