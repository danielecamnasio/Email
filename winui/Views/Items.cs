using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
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

    private long _unread;
    public long Unread
    {
        get => _unread;
        set { if (Set(ref _unread, value)) { Raise(nameof(UnreadText)); Raise(nameof(UnreadVisibility)); } }
    }

    private string _status = "";
    /// <summary>An account heading's connection, in words ("Collegato", "Offline"…).</summary>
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
    private bool _unread, _flagged, _attachments;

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

    public string SubjectShown => string.IsNullOrWhiteSpace(Subject) ? "(nessun oggetto)" : Subject;
    public FontWeight Weight => Unread ? FontWeights.SemiBold : FontWeights.Normal;
    public Visibility UnreadBar => Unread ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FlagVisibility => Flagged ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AttachmentVisibility => Attachments ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Takes the values of the engine's row <paramref name="r"/>.</summary>
    public void Update(JsonNode r)
    {
        From = r["from"]?.GetValue<string>() ?? "";
        Subject = r["subject"]?.GetValue<string>() ?? "";
        Preview = r["preview"]?.GetValue<string>() ?? "";
        When = r["when"]?.GetValue<string>() ?? "";
        Unread = r["unread"]?.GetValue<bool>() ?? false;
        Flagged = r["flagged"]?.GetValue<bool>() ?? false;
        Attachments = r["attachments"]?.GetValue<bool>() ?? false;
    }
}

/// <summary>An attachment of the open message, or of the one being written: its place in the
/// message's list is how the engine names it.</summary>
public sealed record AttachmentItem(string Name, string Size, int Index);
