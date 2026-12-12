using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;

namespace Email.Views;

/// <summary>Raises <see cref="PropertyChanged"/> for properties set through <see cref="Set"/>.</summary>
public abstract class Bindable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) { return false; }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>A row of the folder pane: an account's heading, or one of its folders.</summary>
public sealed class FolderItem(string account, string path, string name, bool isHeader, string role) : Bindable
{
    // Read-only and set by the constructor: the code WinUI generates for x:Bind can't set
    // init-only or required properties.
    public string Account { get; } = account;
    public string Path { get; } = path;
    public string Name { get; } = name;
    public bool IsHeader { get; } = isHeader;
    public string Role { get; } = role;

    private string _label = "";
    /// <summary>An account heading's name as shown: the one given in Aggiungi account, else the address.</summary>
    public string Label { get => _label.Length > 0 ? _label : Name; set => Set(ref _label, value); }

    private Brush? _dot;
    /// <summary>The colour chosen for an account, as a dot beside its name.</summary>
    public Brush? Dot { get => _dot; set { if (Set(ref _dot, value)) { Raise(nameof(DotVisibility)); } } }
    public Visibility DotVisibility => Dot is null ? Visibility.Collapsed : Visibility.Visible;

    private Brush? _light;
    /// <summary>An account heading's connection as a light: green connected, yellow connecting, red not.</summary>
    public Brush? Light { get => _light; set { if (Set(ref _light, value)) { Raise(nameof(LightVisibility)); } } }
    public Visibility LightVisibility => Light is null ? Visibility.Collapsed : Visibility.Visible;

    private bool _folded;
    /// <summary>An account heading whose folders are folded away.</summary>
    public bool Folded { get => _folded; set { if (Set(ref _folded, value)) { Raise(nameof(Chevron)); } } }
    /// <summary>The heading's arrow: right when folded, down when open.</summary>
    public string Chevron => Folded ? "\uE76C" : "\uE70D";

    private long _unread;
    public long Unread
    {
        get => _unread;
        set { if (Set(ref _unread, value)) { Raise(nameof(UnreadText)); Raise(nameof(UnreadVisibility)); } }
    }

    private string _status = "";
    /// <summary>An account heading's connection, in words ("Connesso", "Disconnesso"…).</summary>
    public string Status
    {
        get => _status;
        set { if (Set(ref _status, value)) { Raise(nameof(StatusVisibility)); } }
    }
    public Visibility StatusVisibility => IsHeader && Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    private bool _trouble;
    /// <summary>The account isn't connected because something failed.</summary>
    public bool Trouble
    {
        get => _trouble;
        set { if (Set(ref _trouble, value)) { Raise(nameof(StatusOpacity)); } }
    }
    public double StatusOpacity => Trouble ? 1.0 : 0.7;

    public string UnreadText => Unread > 0 ? Unread.ToString() : "";
    public Visibility UnreadVisibility => Unread > 0 && !IsHeader ? Visibility.Visible : Visibility.Collapsed;
    public Visibility HeaderVisibility => IsHeader ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FolderVisibility => IsHeader ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The folder's icon, a Segoe Fluent Icons glyph, by its role.</summary>
    public string Glyph => Role switch
    {
        "inbox" => "",
        "sent" => "",
        "drafts" => "",
        "trash" => "",
        "junk" => "",
        "archive" => "",
        "outbox" => "",
        _ => "",
    };

    public string Id => $"{Account}\u0001{Path}";
}

/// <summary>A message in the list.</summary>
public sealed class MessageRow(string key) : Bindable
{
    public string Key { get; } = key;

    private string _from = "", _subject = "", _preview = "", _when = "";
    private bool _unread, _flagged, _attachments, _pinned;
    private string _heading = "";
    private int _count = 1;
    private bool _compact, _showPreview = true;
    private string _categories = "";
    private Brush? _categoryBrush;
    private long _size;
    private bool _important;
    private IReadOnlySet<string> _shows = AllParts;

    /// <summary>Every part of a row (as view.listColumns names them), shown at first.</summary>
    public static readonly IReadOnlySet<string> AllParts = new HashSet<string> { "importance", "attachment", "from", "subject", "received", "size", "categories", "flag" };

    /// <summary>The parts of the row shown (Settings › Posta › Elenco: the list's columns).</summary>
    public IReadOnlySet<string> Shows
    {
        get => _shows;
        set
        {
            if (_shows.SetEquals(value)) { return; }
            _shows = value;
            foreach (var n in new[] { nameof(FromVisibility), nameof(SubjectVisibility), nameof(WhenVisibility), nameof(SizeVisibility),
                nameof(ImportanceVisibility), nameof(AttachmentVisibility), nameof(FlagVisibility), nameof(CategoryVisibility) }) { Raise(n); }
        }
    }
    private Visibility Part(string part, bool has = true) => has && _shows.Contains(part) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FromVisibility => Part("from");
    public Visibility SubjectVisibility => Part("subject");
    public Visibility WhenVisibility => Part("received");
    public long Size { get => _size; set { if (Set(ref _size, value)) { Raise(nameof(SizeText)); Raise(nameof(SizeVisibility)); } } }
    public string SizeText => Size switch
    {
        < 1024 => $"{Size} B",
        < 1024 * 1024 => $"{Size / 1024} KB",
        _ => (Size / (1024.0 * 1024.0)).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + " MB",
    };
    public Visibility SizeVisibility => Part("size", Size > 0);
    public bool Important { get => _important; set { if (Set(ref _important, value)) { Raise(nameof(ImportanceVisibility)); } } }
    public Visibility ImportanceVisibility => Part("importance", Important);

    public string From { get => _from; set => Set(ref _from, value); }
    public string Subject { get => _subject; set { if (Set(ref _subject, value)) { Raise(nameof(SubjectShown)); } } }
    public string Preview { get => _preview; set => Set(ref _preview, value); }
    public string When { get => _when; set => Set(ref _when, value); }
    public bool Unread
    {
        get => _unread;
        set { if (Set(ref _unread, value)) { Raise(nameof(Weight)); Raise(nameof(UnreadBar)); } }
    }
    public bool Flagged { get => _flagged; set { if (Set(ref _flagged, value)) { Raise(nameof(FlagVisibility)); } } }
    public bool Attachments { get => _attachments; set { if (Set(ref _attachments, value)) { Raise(nameof(AttachmentVisibility)); } } }

    /// <summary>A heading of the list ("Oggi", a sender's name…), not a message.</summary>
    public bool IsHeading => Key.StartsWith("heading:", StringComparison.Ordinal);
    public string Heading { get => _heading; set => Set(ref _heading, value); }
    public Visibility HeadingVisibility => IsHeading ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MessageVisibility => IsHeading ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>How many messages its conversation holds (1 when conversations are off).</summary>
    public int Count { get => _count; set { if (Set(ref _count, value)) { Raise(nameof(CountText)); Raise(nameof(CountVisibility)); } } }
    public string CountText => Count > 1 ? Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
    public Visibility CountVisibility => Count > 1 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The list compact (less room, no preview) and whether it shows the first words.</summary>
    public bool Compact { get => _compact; set { if (Set(ref _compact, value)) { Raise(nameof(RowPadding)); Raise(nameof(PreviewVisibility)); } } }
    public bool ShowPreview { get => _showPreview; set { if (Set(ref _showPreview, value)) { Raise(nameof(PreviewVisibility)); } } }
    public Thickness RowPadding => Compact ? new Thickness(0, 3, 0, 3) : new Thickness(0, 8, 0, 8);
    public Visibility PreviewVisibility => ShowPreview && !Compact ? Visibility.Visible : Visibility.Collapsed;

    public bool Pinned { get => _pinned; set { if (Set(ref _pinned, value)) { Raise(nameof(PinVisibility)); } } }
    /// <summary>The message's categories by name, one after the other.</summary>
    public string Categories { get => _categories; set { if (Set(ref _categories, value)) { Raise(nameof(CategoryVisibility)); } } }
    /// <summary>The colour of its first category.</summary>
    public Brush? CategoryBrush { get => _categoryBrush; set => Set(ref _categoryBrush, value); }
    public Visibility PinVisibility => Pinned ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CategoryVisibility => Part("categories", Categories.Length > 0);

    /// <summary>The colours categories are drawn in, by their index (the engine's palette).</summary>
    public static readonly Windows.UI.Color[] CategoryColors =
    [
        Windows.UI.Color.FromArgb(255, 0xD1, 0x34, 0x38), Windows.UI.Color.FromArgb(255, 0xE0, 0x7A, 0x1F),
        Windows.UI.Color.FromArgb(255, 0x2E, 0x8B, 0x57), Windows.UI.Color.FromArgb(255, 0x2F, 0x6D, 0xD4),
        Windows.UI.Color.FromArgb(255, 0x8A, 0x4F, 0xC7), Windows.UI.Color.FromArgb(255, 0xC9, 0xA2, 0x00),
        Windows.UI.Color.FromArgb(255, 0x1C, 0x95, 0x9F), Windows.UI.Color.FromArgb(255, 0xB0, 0x4A, 0x8C),
    ];

    public static Windows.UI.Color CategoryColor(int i) => CategoryColors[((i % CategoryColors.Length) + CategoryColors.Length) % CategoryColors.Length];

    public string SubjectShown => string.IsNullOrWhiteSpace(Subject) ? "(nessun oggetto)" : Subject;
    public FontWeight Weight => Unread ? FontWeights.SemiBold : FontWeights.Normal;
    public Visibility UnreadBar => Unread ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FlagVisibility => Part("flag", Flagged);
    public Visibility AttachmentVisibility => Part("attachment", Attachments);

    /// <summary>Takes the values of the engine's row <paramref name="r"/>.</summary>
    public void Update(JsonNode r)
    {
        Heading = r["heading"]?.GetValue<string>() ?? "";
        Count = r["count"]?.GetValue<int>() ?? 1;
        From = r["from"]?.GetValue<string>() ?? "";
        Subject = r["subject"]?.GetValue<string>() ?? "";
        Preview = r["preview"]?.GetValue<string>() ?? "";
        When = r["when"]?.GetValue<string>() ?? "";
        Unread = r["unread"]?.GetValue<bool>() ?? false;
        Flagged = r["flagged"]?.GetValue<bool>() ?? false;
        Attachments = r["attachments"]?.GetValue<bool>() ?? false;
        Pinned = r["pinned"]?.GetValue<bool>() ?? false;
        Size = r["size"]?.GetValue<long>() ?? 0;
        Important = (r["importance"]?.GetValue<int>() ?? 0) > 0;
        var cats = (r["categories"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().ToList();
        Categories = string.Join(", ", cats.Select(c => c["label"]?.GetValue<string>() ?? ""));
        CategoryBrush = cats.Count > 0 ? new SolidColorBrush(CategoryColor(cats[0]["color"]?.GetValue<int>() ?? 0)) : null;
    }
}

/// <summary>An attachment of the open message, or of the one being written: its place in the
/// message's list is how the engine names it.</summary>
public sealed record AttachmentItem(string Name, string Size, int Index);
