using System.Globalization;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>The calendar: a day, a work week, a week or a month, the events in them read from the
/// engine (<c>list_events</c>), and the event dialog to make, change, delete and answer them.</summary>
public sealed partial class MainWindow
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>One event as the calendar draws it.</summary>
    private sealed record CalEvent(
        string Uid, string Account, string Title, DateTime Start, DateTime End, bool AllDay, string Location, string Notes,
        bool Recurring, long Occurrence, string Calendar, string? Organizer, string? Answer, JsonArray Guests, string CalendarId = "");

    private DateTime _calDay = DateTime.Today;
    private string _calMode = "month";
    private List<CalEvent> _events = new();
    private Grid? _calBody;
    private TextBlock? _calTitle;
    private const double HourHeight = 48;

    private FrameworkElement BuildCalendar()
    {
        var root = new Grid { RowSpacing = 8 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var menu = new MenuFlyout();
        var shared = new MenuFlyoutItem { Text = "Apri il calendario di un'altra persona…", Icon = new FontIcon { Glyph = "\uE716" } };
        shared.Click += async (_, _) => await OpenSharedCalendar();
        var web = new MenuFlyoutItem { Text = "Iscriviti a un calendario Internet…", Icon = new FontIcon { Glyph = "\uE774" } };
        web.Click += async (_, _) => await SubscribeCalendar();
        menu.Items.Add(shared);
        menu.Items.Add(web);
        Func<Task> Mode(string code) => () => { _calMode = code; return LoadCalendar(); };
        var ribbon = ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("Nuovo", new[] { new RibbonItem("Nuovo evento", "\uE710", () => EditEvent(null, _calDay.Date.AddHours(9))) }),
                ("Vai a", new[]
                {
                    new RibbonItem("Oggi", "\uE8D1", () => { _calDay = DateTime.Today; return LoadCalendar(); }),
                    new RibbonItem("Precedente", "\uE76B", () => { _calDay = Step(-1); return LoadCalendar(); }, Small: true),
                    new RibbonItem("Successivo", "\uE76C", () => { _calDay = Step(1); return LoadCalendar(); }, Small: true),
                }),
                ("Disposizione", new[]
                {
                    new RibbonItem("Giorno", "\uE8BF", Mode("day")),
                    new RibbonItem("Settimana lavorativa", "\uE8C0", Mode("workWeek")),
                    new RibbonItem("Settimana", "\uE8C0", Mode("week")),
                    new RibbonItem("Mese", "\uE787", Mode("month")),
                }),
                ("Altri calendari", new[] { new RibbonItem("", "", Custom: RibbonMenu("Apri calendario", "\uE8F4", menu, "Il calendario di un'altra persona o uno su Internet")) }),
                ("Trova", new[]
                {
                    new RibbonItem("Prossimo orario libero", "\uE916", NextFree, Tip: "Il primo orario libero di un'ora dal giorno mostrato"),
                    new RibbonItem("", "", Custom: CalendarSearchBox()),
                }),
                ("Promemoria", new[] { new RibbonItem("Promemoria", "\uEA8F", ShowReminders, Tip: "I promemoria di adesso: posticipali o ignorali") }),
                ("Stampa", new[] { new RibbonItem("Stampa", "\uE749", PrintCalendar, Tip: "Salva i giorni mostrati in PDF") }),
            }),
        }, iconsOnlyWhenCompact: true);
        root.Children.Add(ribbon);
        _calTitle = new TextBlock { Style = TextStyle("SubtitleTextBlockStyle"), Margin = new Thickness(4, 0, 0, 0) };
        Grid.SetRow(_calTitle, 1);
        root.Children.Add(_calTitle);

        _calBody = new Grid();
        Grid.SetRow(_calBody, 2);
        root.Children.Add(_calBody);
        return root;
    }

    /// <summary>The day one page on or back, as the view goes: a day, a week or a month.</summary>
    private DateTime Step(int by) => _calMode switch
    {
        "day" => _calDay.AddDays(by),
        "month" => _calDay.AddMonths(by),
        _ => _calDay.AddDays(7 * by),
    };

    /// <summary>The day a week starts on, as Settings › Calendario says (0 Monday … 6 Sunday).</summary>
    private DateTime WeekStart(DateTime d)
    {
        var first = _settings?["firstDay"]?.GetValue<int>() ?? 0;
        return d.Date.AddDays(-((((int)d.DayOfWeek + 6) % 7 - first + 7) % 7));
    }

    /// <summary>The work week: Monday to Friday whatever day weeks start on.</summary>
    private static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>The days the view shows: first and the one after the last.</summary>
    private (DateTime From, DateTime To) CalRange()
    {
        switch (_calMode)
        {
            case "day": return (_calDay.Date, _calDay.Date.AddDays(1));
            case "workWeek": return (Monday(_calDay), Monday(_calDay).AddDays(5));
            case "week": return (WeekStart(_calDay), WeekStart(_calDay).AddDays(7));
            default:
                var first = WeekStart(new DateTime(_calDay.Year, _calDay.Month, 1));
                return (first, first.AddDays(42));
        }
    }

    private async Task LoadCalendar()
    {
        if (_host is null || _calBody is null || _calTitle is null) { return; }
        var (from, to) = CalRange();
        _calTitle.Text = _calMode switch
        {
            "day" => It.TextInfo.ToTitleCase(_calDay.ToString("dddd d MMMM yyyy", It)),
            "month" => It.TextInfo.ToTitleCase(_calDay.ToString("MMMM yyyy", It)),
            _ => $"{from:d MMM} – {to.AddDays(-1).ToString("d MMM yyyy", It)}",
        };
        try
        {
            var r = await _host.Read("list_events", new JsonObject
            {
                ["from"] = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["to"] = to.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            });
            // The calendars hidden in Settings › Calendario aren't drawn.
            _events = (r?["events"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(ToEvent).Where(e => CalendarShown(e.Account, e.CalendarId)).ToList();
            // All in one calendar, the holidays with the rest.
            if (_look.ShowHolidays) { _events.AddRange(Holidays(from, to)); }
        }
        catch (EngineException e)
        {
            _events = new();
            Say(e.Message, true);
        }
        _calBody.Children.Clear();
        _calBody.Children.Add(_calMode == "month" ? MonthView(from) : DaysView(from, (int)(to - from).TotalDays));
    }

    private static CalEvent ToEvent(JsonNode e)
    {
        DateTime At(string k) => DateTimeOffset.FromUnixTimeSeconds(e[k]?.GetValue<long>() ?? 0).LocalDateTime;
        return new CalEvent(
            e["uid"]?.GetValue<string>() ?? "", e["account"]?.GetValue<string>() ?? "",
            e["title"]?.GetValue<string>() is { Length: > 0 } t ? t : "(senza titolo)",
            At("start"), At("end"), e["allDay"]?.GetValue<bool>() ?? false,
            e["location"]?.GetValue<string>() ?? "", e["notes"]?.GetValue<string>() ?? "",
            e["recurring"]?.GetValue<bool>() ?? false, e["occurrence"]?.GetValue<long>() ?? 0,
            e["calendar"]?.GetValue<string>() ?? "", e["organizer"]?.GetValue<string>(), e["yourAnswer"]?.GetValue<string>(),
            e["guests"]?.AsArray().DeepClone().AsArray() ?? new JsonArray(),
            e["calendarId"]?.GetValue<string>() ?? "");
    }

    private IEnumerable<CalEvent> On(DateTime day) =>
        _events.Where(e => e.AllDay ? e.Start.Date <= day && day < (e.End.Date > e.Start.Date ? e.End.Date : e.Start.Date.AddDays(1)) : e.Start.Date <= day && day <= e.End.AddSeconds(-1).Date)
               .OrderBy(e => !e.AllDay).ThenBy(e => e.Start);

    private Brush EventBrush(CalEvent e)
    {
        if (IsHoliday(e)) { return new SolidColorBrush(HolidayColor); }
        // An invitation not yet answered is drawn lighter, as a question.
        if (CalendarColor(e.Account, e.CalendarId) is { } chosen)
        {
            return new SolidColorBrush(e.Answer == "NEEDS-ACTION" ? Microsoft.UI.ColorHelper.FromArgb(150, chosen.R, chosen.G, chosen.B) : chosen);
        }
        var accent = (Brush)Application.Current.Resources[e.Answer == "NEEDS-ACTION" ? "AccentFillColorTertiaryBrush" : "AccentFillColorDefaultBrush"];
        return accent;
    }

    private Button Chip(CalEvent e, bool withTime)
    {
        var text = withTime && !e.AllDay ? $"{e.Start:HH:mm} {e.Title}" : e.Title;
        var b = new Button
        {
            Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Foreground = (Brush)Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"] },
            Background = EventBrush(e),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 1, 6, 1),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(4),
        };
        ToolTipService.SetToolTip(b, EventSummary(e));
        b.Click += async (_, _) => await EditEvent(e, e.Start);
        Draggable(b, e);
        return b;
    }

    private static string EventSummary(CalEvent e)
    {
        var when = e.AllDay ? "Tutto il giorno" : $"{e.Start:HH:mm}–{e.End:HH:mm}";
        return string.Join("\n", new[] { e.Title, when, e.Location }.Where(x => x.Length > 0));
    }

    private FrameworkElement MonthView(DateTime first)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c < 7; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var name = new TextBlock
            {
                Text = It.TextInfo.ToTitleCase(first.AddDays(c).ToString("ddd", It)),
                Style = TextStyle("CaptionTextBlockStyle"),
                Margin = new Thickness(8, 0, 0, 4),
            };
            Grid.SetColumn(name, c);
            grid.Children.Add(name);
        }
        var line = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];
        for (var r = 0; r < 6; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            for (var c = 0; c < 7; c++)
            {
                var day = first.AddDays((r * 7) + c);
                var cell = new Border { BorderBrush = line, BorderThickness = new Thickness(c == 0 ? 1 : 0, r == 0 ? 1 : 0, 1, 1), Padding = new Thickness(4) };
                if (day.Month != _calDay.Month) { cell.Background = (Brush)Application.Current.Resources["SubtleFillColorSecondaryBrush"]; }
                var stack = new StackPanel { Spacing = 2 };
                var number = new Button
                {
                    Content = day.Day == 1 ? day.ToString("d MMM", It) : day.Day.ToString(It),
                    Padding = new Thickness(6, 0, 6, 0),
                    BorderThickness = new Thickness(0),
                    Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    FontWeight = day == DateTime.Today ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
                    Foreground = day == DateTime.Today ? (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"] : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
                };
                ToolTipService.SetToolTip(number, "Apri il giorno");
                number.Click += async (_, _) => { _calDay = day; _calMode = "day"; await LoadCalendar(); };
                // The week's number beside its first day, when asked for.
                if (c == 0 && SettingOn("weekNumbers"))
                {
                    var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                    head.Children.Add(number);
                    head.Children.Add(new TextBlock { Text = "sett. " + ISOWeek.GetWeekOfYear(day).ToString(It), Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
                    stack.Children.Add(head);
                }
                else
                {
                    stack.Children.Add(number);
                }
                var on = On(day).ToList();
                foreach (var e in on.Take(3)) { stack.Children.Add(Chip(e, true)); }
                if (on.Count > 3)
                {
                    stack.Children.Add(new TextBlock { Text = $"altri {on.Count - 3}…", Style = TextStyle("CaptionTextBlockStyle"), Margin = new Thickness(6, 0, 0, 0) });
                }
                cell.Child = stack;
                // An event dropped here moves to this day, at its own time.
                DropDay(cell, day);
                // A click on an empty part of the day: a new event that day. The cell needs a
                // ground to be clicked where nothing is drawn (none, it let clicks through).
                cell.Background ??= new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                cell.Tapped += async (_, e) =>
                {
                    if (OnAnEvent(e.OriginalSource, cell)) { return; }
                    e.Handled = true;
                    await EditEvent(null, day.AddHours(9));
                };
                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private FrameworkElement DaysView(DateTime first, int days)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        for (var c = 0; c < days; c++) { root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
        var line = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];

        // Headings and all-day events.
        for (var c = 0; c < days; c++)
        {
            var day = first.AddDays(c);
            var head = new TextBlock
            {
                Text = It.TextInfo.ToTitleCase(day.ToString("ddd d", It)),
                Style = TextStyle(day == DateTime.Today ? "BodyStrongTextBlockStyle" : "BodyTextBlockStyle"),
                Foreground = day == DateTime.Today ? (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"] : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
                Margin = new Thickness(8, 0, 0, 4),
            };
            Grid.SetColumn(head, c + 1);
            root.Children.Add(head);
            var allDay = new StackPanel { Spacing = 2, Margin = new Thickness(2, 0, 2, 4), MinHeight = 24, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            DropDay(allDay, day);
            foreach (var e in On(day).Where(e => e.AllDay)) { allDay.Children.Add(Chip(e, false)); }
            Grid.SetRow(allDay, 1);
            Grid.SetColumn(allDay, c + 1);
            root.Children.Add(allDay);
        }

        // The hours.
        var hours = new Grid { Height = HourHeight * 24 };
        hours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        for (var c = 0; c < days; c++) { hours.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
        for (var h = 0; h < 24; h++)
        {
            var label = new TextBlock
            {
                Text = $"{h:00}:00",
                Style = TextStyle("CaptionTextBlockStyle"),
                Margin = new Thickness(0, (h * HourHeight) - 2, 8, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
            };
            hours.Children.Add(label);
        }
        for (var c = 0; c < days; c++)
        {
            var day = first.AddDays(c);
            var canvas = new Canvas { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
            for (var h = 0; h < 24; h++)
            {
                var rule = new Border { Height = 1, Background = line, Width = 4000 };
                Canvas.SetTop(rule, h * HourHeight);
                canvas.Children.Add(rule);
            }
            var sideLine = new Border { Width = 1, Height = HourHeight * 24, Background = line };
            canvas.Children.Add(sideLine);
            // A click on the hour: a new event then.
            canvas.Tapped += async (_, e) =>
            {
                if (OnAnEvent(e.OriginalSource, canvas)) { return; }
                e.Handled = true;
                var y = e.GetPosition(canvas).Y;
                var at = day.AddMinutes(Math.Floor(y / HourHeight * 2) * 30);
                await EditEvent(null, at);
            };
            DropHour(canvas, day);
            var timed = On(day).Where(e => !e.AllDay).ToList();
            var columns = LayOut(timed);
            canvas.SizeChanged += (_, _) => PlaceEvents(canvas, day, columns);
            Grid.SetColumn(canvas, c + 1);
            hours.Children.Add(canvas);
        }
        var scroll = new ScrollViewer { Content = hours };
        Grid.SetRow(scroll, 2);
        Grid.SetColumnSpan(scroll, days + 1);
        root.Children.Add(scroll);
        // Opened at the morning's first hours.
        scroll.Loaded += (_, _) => scroll.ChangeView(null, HourHeight * 7.5, null, true);
        return root;
    }

    /// <summary>Events that overlap side by side: each with its column and how many share its time.</summary>
    private static List<(CalEvent E, int Column, int Of)> LayOut(List<CalEvent> events)
    {
        var placed = new List<(CalEvent E, int Column, int Of)>();
        var cluster = new List<(CalEvent E, int Column)>();
        var clusterEnd = DateTime.MinValue;
        void Close()
        {
            var of = cluster.Count == 0 ? 1 : cluster.Max(x => x.Column) + 1;
            placed.AddRange(cluster.Select(x => (x.E, x.Column, of)));
            cluster.Clear();
        }
        foreach (var e in events.OrderBy(e => e.Start).ThenByDescending(e => e.End))
        {
            if (cluster.Count > 0 && e.Start >= clusterEnd) { Close(); }
            var column = 0;
            while (cluster.Any(x => x.Column == column && x.E.End > e.Start)) { column++; }
            cluster.Add((e, column));
            if (e.End > clusterEnd || cluster.Count == 1) { clusterEnd = e.End > clusterEnd ? e.End : clusterEnd; }
        }
        Close();
        return placed;
    }

    private void PlaceEvents(Canvas canvas, DateTime day, List<(CalEvent E, int Column, int Of)> events)
    {
        foreach (var old in canvas.Children.OfType<Button>().ToList()) { canvas.Children.Remove(old); }
        var width = canvas.ActualWidth;
        if (width <= 0) { return; }
        foreach (var (e, column, of) in events)
        {
            var start = e.Start < day ? day : e.Start;
            var end = e.End > day.AddDays(1) ? day.AddDays(1) : e.End;
            var top = (start - day).TotalHours * HourHeight;
            var height = Math.Max(20, ((end - start).TotalHours * HourHeight) - 2);
            var w = (width - 6) / of;
            var face = new StackPanel();
            var fg = (Brush)Application.Current.Resources["TextOnAccentFillColorPrimaryBrush"];
            face.Children.Add(new TextBlock { Text = e.Title, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg });
            face.Children.Add(new TextBlock { Text = $"{e.Start:HH:mm}–{e.End:HH:mm}" + (e.Location.Length > 0 ? " · " + e.Location : ""), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = fg });
            var b = new Button
            {
                Content = face,
                Width = Math.Max(10, w - 2),
                Height = height,
                Padding = new Thickness(6, 2, 6, 2),
                Background = EventBrush(e),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top,
            };
            ToolTipService.SetToolTip(b, EventSummary(e));
            b.Click += async (_, _) => await EditEvent(e, e.Start);
            Draggable(b, e);
            Canvas.SetTop(b, top + 1);
            Canvas.SetLeft(b, 3 + (column * w));
            canvas.Children.Add(b);
        }
    }

    // ---- The event dialog ----

    /// <summary>A new event (<paramref name="e"/> null, starting <paramref name="at"/>) or one to change.</summary>
    private async Task EditEvent(CalEvent? e, DateTime at, string? invite = null)
    {
        if (_host is null) { return; }
        if (e is not null && IsHoliday(e)) { await ShowHoliday(e); return; }
        var start = e?.Start ?? at;
        var end = e?.End ?? at.AddHours(1);
        var title = new TextBox { Header = "Titolo", Text = e?.Title ?? "", PlaceholderText = "Aggiungi un titolo" };
        var allDay = new CheckBox { Content = "Tutto il giorno", IsChecked = e?.AllDay ?? false };
        var startDay = new CalendarDatePicker { Header = "Inizio", Date = start.Date, FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday };
        var startTime = new TimePicker { ClockIdentifier = "24HourClock", MinuteIncrement = 5, Time = start.TimeOfDay, Margin = new Thickness(0, 26, 0, 0) };
        // An all-day event's end is the day after its last: shown as its last day.
        var lastDay = e is { AllDay: true } ? end.Date.AddDays(-1) : end.Date;
        var endDay = new CalendarDatePicker { Header = "Fine", Date = lastDay < start.Date ? start.Date : lastDay, FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday };
        var endTime = new TimePicker { ClockIdentifier = "24HourClock", MinuteIncrement = 5, Time = end.TimeOfDay, Margin = new Thickness(0, 26, 0, 0) };
        void Times() => startTime.Visibility = endTime.Visibility = allDay.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        allDay.Checked += (_, _) => Times();
        allDay.Unchecked += (_, _) => Times();
        Times();
        var location = new TextBox { Header = "Luogo", Text = e?.Location ?? "" };
        var repeat = new ComboBox { Header = "Ripeti", MinWidth = 200 };
        foreach (var (code, label) in new[] { ("", "Mai"), ("daily", "Ogni giorno"), ("weekly", "Ogni settimana"), ("monthly", "Ogni mese"), ("yearly", "Ogni anno") })
        {
            repeat.Items.Add(new ComboBoxItem { Content = label, Tag = code });
        }
        repeat.SelectedIndex = 0;
        repeat.Visibility = e is null ? Visibility.Visible : Visibility.Collapsed;
        var guests = new TextBox { Header = "Invita (indirizzi separati da virgola)", PlaceholderText = "nome@esempio.it", Text = invite ?? "" };
        guests.Visibility = e is null ? Visibility.Visible : Visibility.Collapsed;
        var notes = new TextBox { Header = "Note", Text = e?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 80, MaxHeight = 200 };

        var form = new StackPanel { Spacing = 10, Width = 460 };
        form.Children.Add(title);
        form.Children.Add(allDay);
        var row1 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row1.Children.Add(startDay);
        row1.Children.Add(startTime);
        form.Children.Add(row1);
        var row2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row2.Children.Add(endDay);
        row2.Children.Add(endTime);
        form.Children.Add(row2);
        form.Children.Add(location);
        form.Children.Add(repeat);
        form.Children.Add(guests);
        form.Children.Add(notes);
        if (e is not null)
        {
            var info = new List<string>();
            if (e.Recurring) { info.Add("Fa parte di una serie: le modifiche valgono per tutta la serie."); }
            if (e.Organizer is { Length: > 0 } org) { info.Add($"Organizzato da {org}."); }
            if (e.Guests.Count > 0)
            {
                info.Add("Invitati: " + string.Join(", ", e.Guests.OfType<JsonNode>().Select(g => (g["name"]?.GetValue<string>() is { Length: > 0 } n ? n : g["email"]?.GetValue<string>()) + AnswerWord(g["answer"]?.GetValue<string>()))));
            }
            info.Add("Calendario: " + e.Calendar);
            form.Children.Add(new TextBlock { Text = string.Join("\n", info), TextWrapping = TextWrapping.Wrap, Style = TextStyle("CaptionTextBlockStyle") });
            if (e.Answer is { } answer)
            {
                var answers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                answers.Children.Add(new TextBlock { Text = "La tua risposta:" + AnswerWord(answer), VerticalAlignment = VerticalAlignment.Center });
                foreach (var (code, label) in new[] { ("accepted", "Accetta"), ("tentative", "Forse"), ("declined", "Rifiuta") })
                {
                    var b = new Button { Content = label };
                    b.Click += (_, _) => AfterEventDialog(() => Run("event.respond", new JsonObject { ["uid"] = e.Uid, ["account"] = e.Account, ["answer"] = code }));
                    answers.Children.Add(b);
                }
                form.Children.Add(answers);
                form.Children.Add(InviteMore(e.Uid, e.Account, e.Start, e.End));
            }
        }
        var dialog = new FormPopup(this)
        {
            Title = e is null ? "Nuovo evento" : "Evento",
            Content = new ScrollViewer { Content = form },
            PrimaryButtonText = "Salva",
            SecondaryButtonText = e is null ? "" : "Elimina",
            CloseButtonText = "Annulla",
        };
        _eventDialog = dialog;
        _afterEvent = null;
        var result = await dialog.ShowAsync();
        _eventDialog = null;
        if (_afterEvent is { } then)
        {
            _afterEvent = null;
            await then();
            await LoadCalendar();
            return;
        }
        if (result == ContentDialogResult.Secondary && e is not null)
        {
            await DeleteEvent(e);
            return;
        }
        if (result != ContentDialogResult.Primary) { return; }
        if (title.Text.Trim().Length == 0) { title.Text = "(senza titolo)"; }
        var whole = allDay.IsChecked == true;
        var s = (startDay.Date?.Date ?? start.Date) + (whole ? TimeSpan.Zero : startTime.Time);
        var f = (endDay.Date?.Date ?? s.Date) + (whole ? TimeSpan.Zero : endTime.Time);
        if (whole) { f = f.AddDays(1); }
        if (f <= s) { f = whole ? s.AddDays(1) : s.AddHours(1); }
        string Fmt(DateTime d) => whole ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        var p = new JsonObject
        {
            ["summary"] = title.Text.Trim(),
            ["start"] = Fmt(s),
            ["end"] = Fmt(f),
            ["allDay"] = whole,
            ["location"] = location.Text.Trim(),
            ["description"] = notes.Text,
        };
        if (e is null)
        {
            if (repeat.SelectedItem is ComboBoxItem { Tag: string r } && r.Length > 0) { p["repeat"] = r; }
            if (guests.Text.Trim().Length > 0) { p["attendees"] = guests.Text.Trim(); }
            await Run("event.create", p);
        }
        else
        {
            p["uid"] = e.Uid;
            p["account"] = e.Account;
            await Run("event.update", p);
        }
        await LoadCalendar();
    }

    private FormPopup? _eventDialog;
    private Func<Task>? _afterEvent;

    private void AfterEventDialog(Func<Task> act)
    {
        _afterEvent = act;
        _eventDialog?.Hide();
    }

    private static string AnswerWord(string? answer) => answer?.ToUpperInvariant() switch
    {
        "ACCEPTED" => " (accettato)",
        "TENTATIVE" => " (forse)",
        "DECLINED" => " (rifiutato)",
        "NEEDS-ACTION" => " (in attesa)",
        _ => "",
    };

    private async Task DeleteEvent(CalEvent e)
    {
        if (e.Recurring)
        {
            var choice = new ContentDialog
            {
                Title = "Eliminare l'evento?",
                Content = "Fa parte di una serie che si ripete.",
                PrimaryButtonText = "Solo questo",
                SecondaryButtonText = "Tutta la serie",
                CloseButtonText = "Annulla",
                XamlRoot = DialogRoot,
                RequestedTheme = DialogTheme,
            };
            var r = await choice.ShowAsync();
            if (r == ContentDialogResult.None) { return; }
            var p = new JsonObject { ["uid"] = e.Uid, ["account"] = e.Account };
            if (r == ContentDialogResult.Primary) { p["occurrence"] = e.Occurrence; }
            await Run("event.delete", p);
        }
        else
        {
            if (!await Confirm("Eliminare l'evento?", $"«{e.Title}» verrà tolto dal calendario." + (e.Guests.Count > 0 ? " Gli invitati riceveranno l'annullamento." : ""), "Elimina")) { return; }
            await Run("event.delete", new JsonObject { ["uid"] = e.Uid, ["account"] = e.Account });
        }
        await LoadCalendar();
    }

    private async Task PrintCalendar()
    {
        var (from, to) = CalRange();
        var path = await PickSave($"Calendario {from:yyyy-MM-dd}", "PDF", ".pdf");
        if (path is null) { return; }
        await Run("calendar.exportPdf", new JsonObject
        {
            ["from"] = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["to"] = to.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["path"] = path,
        });
        await OpenFile(path);
    }

    private AutoSuggestBox CalendarSearchBox()
    {
        var box = new AutoSuggestBox { PlaceholderText = "Cerca negli eventi", CornerRadius = new CornerRadius(16), QueryIcon = new SymbolIcon(Symbol.Find), Width = 220, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        box.QuerySubmitted += async (_, a) => await SearchCalendar(a.QueryText);
        return box;
    }

    /// <summary>Whether a click landed on an event (or another button) drawn inside
    /// <paramref name="ground"/>, rather than on the empty day or hour, which makes a new one.</summary>
    private static bool OnAnEvent(object? source, DependencyObject ground)
    {
        for (var d = source as DependencyObject; d is not null && d != ground; d = VisualTreeHelper.GetParent(d))
        {
            if (d is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) { return true; }
        }
        return false;
    }
}
