using System.Globalization;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Email;

/// <summary>The calendar's options and calendars (each one's colour, shown or not), searching
/// the events, the next free time, and a meeting's new time proposed, forwarded or delegated.</summary>
public sealed partial class MainWindow
{
    /// <summary>Every account's calendars, as the engine last said.</summary>
    private JsonArray _calendarList = new();

    private static readonly (string Name, Color Color)[] CalendarPalette =
    [
        ("Rosso", Color.FromArgb(255, 0xD1, 0x34, 0x38)),
        ("Arancione", Color.FromArgb(255, 0xF7, 0x63, 0x0C)),
        ("Verde", Color.FromArgb(255, 0x10, 0x7C, 0x10)),
        ("Blu", Color.FromArgb(255, 0x00, 0x63, 0xB1)),
        ("Viola", Color.FromArgb(255, 0x88, 0x17, 0x98)),
        ("Giallo", Color.FromArgb(255, 0xC1, 0x9C, 0x00)),
        ("Verde acqua", Color.FromArgb(255, 0x03, 0x83, 0x87)),
        ("Rosa", Color.FromArgb(255, 0xE3, 0x00, 0x8C)),
    ];

    private JsonNode? CalendarOf(string account, string id) =>
        _calendarList.FirstOrDefault(c => c?["account"]?.GetValue<string>() == account && c?["id"]?.GetValue<string>() == id);

    private bool CalendarShown(string account, string id) => id.Length == 0 || CalendarOf(account, id)?["shown"]?.GetValue<bool>() != false;

    private Color? CalendarColor(string account, string id) =>
        CalendarOf(account, id)?["color"]?.GetValue<int>() is int i && i >= 0 && i < CalendarPalette.Length ? CalendarPalette[i].Color : null;

    /// <summary>Settings › Calendario › I miei calendari.</summary>
    private FrameworkElement CalendarsListPage()
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Note("Scegli il colore di ogni calendario e quali mostrare."));
        panel.Children.Add(HolidaysRow());
        if (_calendarList.Count == 0) { panel.Children.Add(Note("Nessun altro calendario: arrivano con gli account che li hanno.")); }
        foreach (var c in _calendarList)
        {
            if (c is null) { continue; }
            var account = c["account"]?.GetValue<string>() ?? "";
            var id = c["id"]?.GetValue<string>() ?? "";
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var shown = new CheckBox { IsChecked = c["shown"]?.GetValue<bool>() != false, MinWidth = 0 };
            shown.Click += async (_, _) => { await Run("calendar.show", new JsonObject { ["account"] = account, ["calendar"] = id, ["shown"] = shown.IsChecked == true }); };
            var who = _look.AccountLabels.GetValueOrDefault(account, "") is { Length: > 0 } l ? l : Folders.FirstOrDefault(f => f.IsHeader && f.Account == account)?.Label ?? account;
            var words = new StackPanel();
            words.Children.Add(new TextBlock { Text = c["name"]?.GetValue<string>() ?? id, TextTrimming = TextTrimming.CharacterEllipsis });
            words.Children.Add(new TextBlock { Text = who, Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7 });
            var color = new ComboBox { MinWidth = 160 };
            color.Items.Add(new ComboBoxItem { Content = "Quello del server", Tag = -1 });
            for (var i = 0; i < CalendarPalette.Length; i++)
            {
                var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                face.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(CalendarPalette[i].Color), VerticalAlignment = VerticalAlignment.Center });
                face.Children.Add(new TextBlock { Text = CalendarPalette[i].Name });
                color.Items.Add(new ComboBoxItem { Content = face, Tag = i });
            }
            var current = c["color"]?.GetValue<int>() ?? -1;
            color.SelectedIndex = current + 1;
            color.SelectionChanged += async (_, _) =>
            {
                if (color.SelectedItem is not ComboBoxItem { Tag: int i }) { return; }
                await Run("calendar.color", new JsonObject { ["account"] = account, ["calendar"] = id, ["color"] = i < 0 ? null : (JsonNode)i });
               
            };
            Grid.SetColumn(words, 1);
            Grid.SetColumn(color, 2);
            row.Children.Add(shown);
            row.Children.Add(words);
            row.Children.Add(color);
            panel.Children.Add(row);
        }
        return panel;
    }

    /// <summary>Settings › Calendario › Opzioni.</summary>
    private FrameworkElement CalendarOptionsPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        var first = new ComboBox { Header = "Primo giorno della settimana", MinWidth = 220 };
        var days = new[] { "Lunedì", "Martedì", "Mercoledì", "Giovedì", "Venerdì", "Sabato", "Domenica" };
        for (var i = 0; i < 7; i++) { first.Items.Add(new ComboBoxItem { Content = days[i], Tag = i }); }
        first.SelectedIndex = Math.Clamp(_settings?["firstDay"]?.GetValue<int>() ?? 0, 0, 6);
        first.SelectionChanged += async (_, _) => { if (first.SelectedItem is ComboBoxItem { Tag: int d }) { await Run("calendar.firstDay", new JsonObject { ["day"] = d }); } };
        panel.Children.Add(first);
        panel.Children.Add(EngineSwitch("Mostra i numeri delle settimane nel mese", "weekNumbers", "calendar.weekNumbers"));
        panel.Children.Add(Heading("Orario di lavoro"));
        var work = _settings?["workTime"];
        // Kept as bits (bit 0 Monday … bit 6 Sunday) and minutes from midnight.
        var bits = work?["days"]?.GetValue<int>() ?? 0b11111;
        var workDays = Enumerable.Range(0, 7).Where(i => (bits & (1 << i)) != 0).ToHashSet();
        var boxes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var checks = new List<CheckBox>();
        for (var i = 0; i < 7; i++)
        {
            var cb = new CheckBox { Content = days[i][..3], IsChecked = workDays.Contains(i), MinWidth = 0, Tag = i };
            checks.Add(cb);
            boxes.Children.Add(cb);
        }
        panel.Children.Add(boxes);
        TimeSpan Time(JsonNode? minutes, int fallback) => TimeSpan.FromMinutes(minutes?.GetValue<int>() ?? fallback * 60);
        var start = new TimePicker { Header = "Dalle", ClockIdentifier = "24HourClock", Time = Time(work?["start"], 8) };
        var end = new TimePicker { Header = "Alle", ClockIdentifier = "24HourClock", Time = Time(work?["end"], 17) };
        var hours = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        hours.Children.Add(start);
        hours.Children.Add(end);
        panel.Children.Add(hours);
        var save = new Button { Content = "Salva l'orario di lavoro" };
        save.Click += async (_, _) =>
        {
            var chosen = new JsonArray(checks.Where(c => c.IsChecked == true).Select(c => (JsonNode)(int)c.Tag).ToArray());
            await Run("calendar.workTime", new JsonObject
            {
                ["days"] = chosen,
                ["start"] = start.Time.ToString("hh\\:mm", CultureInfo.InvariantCulture),
                ["end"] = end.Time.ToString("hh\\:mm", CultureInfo.InvariantCulture),
            });
            Say("Orario di lavoro salvato.", false);
        };
        panel.Children.Add(save);
        return panel;
    }

    /// <summary>The calendar's search: the events found, each opened from the list.</summary>
    private async Task SearchCalendar(string query)
    {
        if (_host is null || query.Trim().Length == 0) { return; }
        JsonNode? answer;
        try
        {
            answer = await _host.Run("calendar.search", new JsonObject { ["query"] = query.Trim(), ["when"] = "all" });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        var found = answer as JsonArray ?? new JsonArray();
        var list = new StackPanel { Spacing = 4, MinWidth = 460 };
        if (found.Count == 0) { list.Children.Add(Note("Nessun evento trovato.")); }
        ContentDialog? dialog = null;
        foreach (var e in found)
        {
            if (e is null) { continue; }
            var start = DateTimeOffset.FromUnixTimeSeconds(e["start"]?.GetValue<long>() ?? 0).LocalDateTime;
            var title = e["title"]?.GetValue<string>() ?? e["summary"]?.GetValue<string>() ?? "(senza titolo)";
            var b = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Background = null, BorderThickness = new Thickness(0) };
            var face = new StackPanel();
            face.Children.Add(new TextBlock { Text = title, Style = TextStyle("BodyStrongTextBlockStyle") });
            face.Children.Add(new TextBlock { Text = start.ToString("dddd d MMMM yyyy, HH:mm", It), Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.75 });
            b.Content = face;
            b.Click += async (_, _) =>
            {
                dialog?.Hide();
                _calDay = start.Date;
                _calMode = "day";
                await LoadCalendar();
            };
            list.Children.Add(b);
        }
        dialog = new ContentDialog
        {
            Title = $"Eventi con «{query.Trim()}»",
            Content = new ScrollViewer { Content = list, MaxHeight = 480 },
            CloseButtonText = "Chiudi",
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        await dialog.ShowAsync();
    }

    /// <summary>The next free time in the calendar, from the day shown: it opens there.</summary>
    private async Task NextFree()
    {
        if (_host is null) { return; }
        try
        {
            var answer = await _host.Run("calendar.findFree", new JsonObject { ["minutes"] = 60 });
            if (answer?["start"]?.GetValue<long>() is long at)
            {
                var when = DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime;
                _calDay = when.Date;
                _calMode = "day";
                await LoadCalendar();
                Say($"Primo orario libero di un'ora: {when.ToString("dddd d MMMM, HH:mm", It)}", false);
            }
            else
            {
                Say("Nessun orario libero trovato.", false);
            }
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
    }

    /// <summary>A meeting's extra answers: another time proposed, forwarded, delegated.</summary>
    private FrameworkElement InviteMore(string uid, string account, DateTime start, DateTime end)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var propose = new Button { Content = "Proponi un altro orario…" };
        propose.Click += (_, _) => AfterEventDialog(async () =>
        {
            var day = new CalendarDatePicker { Header = "Giorno", Date = start.Date };
            var from = new TimePicker { Header = "Dalle", ClockIdentifier = "24HourClock", Time = start.TimeOfDay };
            var to = new TimePicker { Header = "Alle", ClockIdentifier = "24HourClock", Time = end.TimeOfDay };
            var p = new StackPanel { Spacing = 8 };
            p.Children.Add(day);
            p.Children.Add(from);
            p.Children.Add(to);
            if (!await AskDialog("Proponi un altro orario", p, "Invia la proposta")) { return; }
            var d = (day.Date ?? start.Date).Date;
            string At(TimeSpan t) => d.Add(t).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
            await Run("invite.propose", new JsonObject { ["uid"] = uid, ["start"] = At(from.Time), ["end"] = At(to.Time), ["answer"] = "tentative" });
        });
        var forward = new Button { Content = "Inoltra…" };
        forward.Click += (_, _) => AfterEventDialog(async () =>
        {
            var to = new TextBox { Header = "A", PlaceholderText = "nome@esempio.it", Width = 360 };
            if (!await AskDialog("Inoltra la riunione", to, "Inoltra") || to.Text.Trim().Length == 0) { return; }
            await Run("invite.forward", new JsonObject { ["uid"] = uid, ["to"] = to.Text.Trim() });
        });
        var delegate_ = new Button { Content = "Delega…" };
        delegate_.Click += (_, _) => AfterEventDialog(async () =>
        {
            var to = new TextBox { Header = "Delega a", PlaceholderText = "nome@esempio.it", Width = 360 };
            if (!await AskDialog("Delega la riunione", to, "Delega") || to.Text.Trim().Length == 0) { return; }
            await Run("invite.delegate", new JsonObject { ["uid"] = uid, ["to"] = to.Text.Trim() });
        });
        row.Children.Add(propose);
        row.Children.Add(forward);
        row.Children.Add(delegate_);
        return row;
    }

    /// <summary>A small dialog asking for something; true when its main button is pressed.</summary>
    private async Task<bool> AskDialog(string title, UIElement content, string primary)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
