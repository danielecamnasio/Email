using System.Text.Json;
using Microsoft.UI.Xaml;

namespace Email.Views;

/// <summary>How the window looks, kept beside the app's other files
/// (<c>%LOCALAPPDATA%\Email\interfaccia.json</c>): the theme and the accent colour. What the
/// engine keeps (the list's density, the ribbon's size) is in its own settings.</summary>
public sealed class Interfaccia
{
    /// <summary><c>system</c>, <c>light</c> or <c>dark</c>.</summary>
    public string Theme { get; set; } = "system";
    /// <summary>An accent colour as <c>#rrggbb</c>; empty for Windows' own.</summary>
    public string Accent { get; set; } = "";
    /// <summary>Whether the Italian holidays are drawn in the calendar.</summary>
    public bool ShowHolidays { get; set; } = true;
    /// <summary>The rail's apps in the order the person dragged them to (their ids); empty for the first.</summary>
    public List<string> RailOrder { get; set; } = new();
    /// <summary>The memos pinned at the top of Note › Memo (their uids).</summary>
    public List<string> PinnedMemos { get; set; } = new();
    /// <summary>Documenti: the name on comments and tracked changes (empty: the Windows user's).</summary>
    public string DocAuthor { get; set; } = "";
    /// <summary>Documenti: new documents' paper (A4, A5, A3, Letter), font (empty: the engine's) and size.</summary>
    public string DocPaper { get; set; } = "A4";
    public string DocFont { get; set; } = "";
    public double DocFontSize { get; set; } = 11;
    /// <summary>Documenti: the format Salva con nome offers first (.docx, .odt, .rtf, .txt).</summary>
    public string DocFormat { get; set; } = ".docx";
    /// <summary>Documenti: the zoom a document opens at, and whether ¶ marks and the navigation pane show.</summary>
    public double DocZoom { get; set; } = 100;
    public bool DocMarks { get; set; }
    public bool DocNavigation { get; set; }
    /// <summary>Attività's lists kept on this computer: id → name, in the order made.</summary>
    public Dictionary<string, string> TaskLists { get; set; } = new();
    /// <summary>Which of those lists each task is in: the task's uid → the list's id.</summary>
    public Dictionary<string, string> TaskListOf { get; set; } = new();
    /// <summary>Whether the accent chosen in Settings is used. Off for now: each app takes its
    /// own colour (MainWindow.ModuleAccent.cs); the choice is kept, greyed, to come back.</summary>
    public const bool AccentChoiceOn = false;
    /// <summary>Each account's name as the folder pane shows it (its address otherwise), by its id.</summary>
    public Dictionary<string, string> AccountLabels { get; set; } = new();
    /// <summary>Each account's colour in the folder pane, as <c>#rrggbb</c>, by its id.</summary>
    public Dictionary<string, string> AccountColors { get; set; } = new();

    /// <summary>Email's registrations with Google and Microsoft, for signing in with them
    /// (OAuth): the app's, not the person's. Google's "secret" isn't one for an installed app.</summary>
    public string GoogleClientId { get; set; } = "";
    public string GoogleClientSecret { get; set; } = "";
    public string MicrosoftClientId { get; set; } = "";

    /// <summary>Each account's new-mail notifications: its sound (default, mail, reminder, sms,
    /// none), and whether it notifies at all (the accounts left out are listed).</summary>
    public Dictionary<string, string> AccountSounds { get; set; } = new();
    public List<string> QuietAccounts { get; set; } = new();

    /// <summary>The folder pane's and the message list's widths, as last dragged (0: as at first).</summary>
    public double FolderWidth { get; set; }
    public double ListWidth { get; set; }

    /// <summary>The accounts whose folders are folded away in the folder pane, by their ids.</summary>
    public List<string> FoldedAccounts { get; set; } = new();

    /// <summary>The colours an account can take in the folder pane.</summary>
    public static readonly string[] AccountPalette = ["#7B5CD6", "#E8A27F", "#2F6FD6", "#1F8A5B", "#C9473C", "#C9A200"];

    public static Windows.UI.Color? ColorOf(string? hex)
    {
        if (hex is null || !TryColor(hex, out var c)) { return null; }
        return c;
    }

    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Email", "interfaccia.json");

    public static Interfaccia Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<Interfaccia>(File.ReadAllText(FilePath)) ?? new Interfaccia();
            }
        }
        catch (Exception)
        {
            // A damaged file: the defaults, and it's written again at the next change.
        }
        return new Interfaccia();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception)
        {
            // Not kept: the choice still holds until the app closes.
        }
    }

    public ElementTheme ElementTheme => Theme switch
    {
        "light" => ElementTheme.Light,
        "dark" => ElementTheme.Dark,
        _ => ElementTheme.Default,
    };

    /// <summary>The accent colours offered, by name.</summary>
    public static readonly (string Name, string Hex)[] Accents =
    [
        ("Colore di Windows", ""), ("Blu", "#0F6CBD"), ("Verde acqua", "#0E7C86"), ("Viola", "#7A4BC4"),
        ("Rosso", "#C4314B"), ("Arancione", "#CA5010"), ("Verde", "#107C10"), ("Grafite", "#4A5459"),
    ];

    /// <summary>The accent put in the app's resources, as the window is built (before any control
    /// takes it): Windows' accent ramp, worked out from the one colour.</summary>
    public void ApplyAccent(ResourceDictionary resources)
    {
        if (!AccentChoiceOn || !TryColor(Accent, out var c)) { return; }
        Windows.UI.Color Mix(Windows.UI.Color to, double t) => Windows.UI.Color.FromArgb(255,
            (byte)(c.R + ((to.R - c.R) * t)), (byte)(c.G + ((to.G - c.G) * t)), (byte)(c.B + ((to.B - c.B) * t)));
        var white = Microsoft.UI.Colors.White;
        var black = Microsoft.UI.Colors.Black;
        resources["SystemAccentColor"] = c;
        resources["SystemAccentColorLight1"] = Mix(white, 0.25);
        resources["SystemAccentColorLight2"] = Mix(white, 0.45);
        resources["SystemAccentColorLight3"] = Mix(white, 0.65);
        resources["SystemAccentColorDark1"] = Mix(black, 0.2);
        resources["SystemAccentColorDark2"] = Mix(black, 0.38);
        resources["SystemAccentColorDark3"] = Mix(black, 0.55);
    }

    private static bool TryColor(string hex, out Windows.UI.Color c)
    {
        c = default;
        if (hex.Length != 7 || hex[0] != '#') { return false; }
        if (!uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var v)) { return false; }
        c = Windows.UI.Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }
}
