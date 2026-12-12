using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace Email;

/// <summary>Le festività italiane: un calendario calcolato qui, in sola lettura, con gli altri
/// impegni nello stesso calendario. Le feste nazionali della legge 260/1949 (con il 4 ottobre
/// dal 2026, legge 151/2025), Pasqua e Pasquetta.</summary>
public sealed partial class MainWindow
{
    /// <summary>The holidays' own "account" and calendar id: never an account's.</summary>
    private const string HolidaysAccount = "\u0001festivita";
    private static readonly Color HolidayColor = Color.FromArgb(255, 0xC4, 0x31, 0x4B);

    /// <summary>The holidays between `from` and `to` (the day after the last), as all-day events.</summary>
    private static IEnumerable<CalEvent> Holidays(DateTime from, DateTime to)
    {
        for (var year = from.Year; year <= to.Year; year++)
        {
            foreach (var (day, name) in HolidaysOf(year).Where(h => h.Day >= from.Date && h.Day < to.Date))
            {
                yield return new CalEvent(
                    "festa:" + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), HolidaysAccount, name,
                    day, day.AddDays(1), true, "", "Festività", false, 0, "Festività italiane", null, null, new JsonArray(), HolidaysAccount);
            }
        }
    }

    private static IEnumerable<(DateTime Day, string Name)> HolidaysOf(int year)
    {
        var easter = Easter(year);
        var list = new List<(DateTime, string)>
        {
            (new DateTime(year, 1, 1), "Capodanno"),
            (new DateTime(year, 1, 6), "Epifania"),
            (easter, "Pasqua"),
            (easter.AddDays(1), "Lunedì dell'Angelo (Pasquetta)"),
            (new DateTime(year, 4, 25), "Festa della Liberazione"),
            (new DateTime(year, 5, 1), "Festa dei Lavoratori"),
            (new DateTime(year, 6, 2), "Festa della Repubblica"),
            (new DateTime(year, 8, 15), "Ferragosto"),
            (new DateTime(year, 11, 1), "Ognissanti"),
            (new DateTime(year, 12, 8), "Immacolata Concezione"),
            (new DateTime(year, 12, 25), "Natale"),
            (new DateTime(year, 12, 26), "Santo Stefano"),
        };
        if (year >= 2026) { list.Add((new DateTime(year, 10, 4), "San Francesco d'Assisi")); }
        return list.OrderBy(h => h.Item1);
    }

    /// <summary>Easter Sunday in the Gregorian calendar (the anonymous computus, Meeus).</summary>
    private static DateTime Easter(int y)
    {
        int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = ((19 * a) + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        int m = (a + (11 * h) + (22 * l)) / 451;
        int month = (h + l - (7 * m) + 114) / 31, day = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateTime(y, month, day);
    }

    private static bool IsHoliday(CalEvent e) => e.Account == HolidaysAccount;

    /// <summary>A holiday clicked: what it is, nothing to change.</summary>
    private async Task ShowHoliday(CalEvent e)
    {
        var dialog = new ContentDialog
        {
            Title = e.Title,
            Content = new TextBlock { Text = It.TextInfo.ToTitleCase(e.Start.ToString("dddd d MMMM yyyy", It)) + "\nFestività italiane", TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "Chiudi",
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        await dialog.ShowAsync();
    }

    /// <summary>The row of the holidays in Settings › Calendario › Calendari: shown or not.</summary>
    private FrameworkElement HolidaysRow()
    {
        var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var shown = new CheckBox { IsChecked = _look.ShowHolidays, MinWidth = 0 };
        shown.Click += async (_, _) =>
        {
            _look.ShowHolidays = shown.IsChecked == true;
            _look.Save();
            if (_module == "calendar") { await LoadCalendar(); }
        };
        var words = new StackPanel();
        words.Children.Add(new TextBlock { Text = "Festività italiane" });
        words.Children.Add(new TextBlock { Text = "Calcolate dall'app, in sola lettura", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7 });
        Grid.SetColumn(words, 1);
        row.Children.Add(shown);
        row.Children.Add(words);
        return row;
    }
}
