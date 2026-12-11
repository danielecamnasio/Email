using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Email;

/// <summary>
/// The mail window: folders, the message list and the reading pane, drawn from the engine's
/// state (<see cref="HostClient.State"/>) after every change; every action is one of its
/// commands, by id.
/// </summary>
public sealed partial class MainWindow : Window
{
    public ObservableCollection<FolderItem> Folders { get; } = new();
    public ObservableCollection<MessageRow> Messages { get; } = new();
    private ObservableCollection<AttachmentItem> Attachments { get; } = new();

    private HostClient? _host;
    private readonly DispatcherQueue _ui;
    private bool _sample;
    /// <summary>Set while the panes are filled from the engine's state, so their selection
    /// events don't go back to it as the user's.</summary>
    private bool _filling;
    private bool _refreshing, _refreshAgain;
    private string? _readingKey;

    public MainWindow(bool sample)
    {
        InitializeComponent();
        _ui = DispatcherQueue.GetForCurrentThread();
        _sample = sample;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1400, 860));
        // Opens full screen (maximised); restored, it keeps the size above.
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
        ReadAttachments.ItemsSource = Attachments;
        Closed += async (_, _) => { if (_host is not null) { await _host.DisposeAsync(); } };
        _ = StartEngine();
    }

    /// <summary>Where the mail is kept: %LOCALAPPDATA%\Email.</summary>
    private static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Email");

    private async Task StartEngine()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
        try
        {
            Directory.CreateDirectory(DataFolder);
            _host = HostClient.Start(DataFolder, _sample);
        }
        catch (Exception e)
        {
            Say($"Il motore di posta non si è avviato: {e.Message}", true);
            return;
        }
        WindowTitle.Text = _sample ? "Email – Casella di esempio" : "Email";
        _host.Changed += () => _ui.TryEnqueue(() => _ = Refresh());
        _host.Notice += (text, error) => _ui.TryEnqueue(() => Say(text, error));
        _host.OpenUrl += url => _ui.TryEnqueue(() => _ = Launcher.LaunchUriAsync(new Uri(url)));
        _host.Exited += why => _ui.TryEnqueue(() => Say(string.IsNullOrEmpty(why) ? "Il motore di posta si è fermato." : why, true));
        await Refresh();
    }

    // ---- From the engine's state to the panes ----

    /// <summary>Reads the engine's state and shows it. Called again while running, it runs once
    /// more after, so the last change is always the one shown.</summary>
    private async Task Refresh()
    {
        if (_host is null) { return; }
        if (_refreshing) { _refreshAgain = true; return; }
        _refreshing = true;
        try
        {
            do
            {
                _refreshAgain = false;
                var state = await _host.State();
                if (state is not null) { await Show(state); }
            } while (_refreshAgain);
        }
        catch (Exception e)
        {
            Say(e.Message, true);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task Show(JsonNode state)
    {
        _filling = true;
        try
        {
            var accounts = state["accounts"]?.AsArray() ?? new JsonArray();
            ShowFolders(accounts, state["view"]);
            ShowMessages(state["rows"]?.AsArray() ?? new JsonArray(), state["selection"]?.AsArray());
            ListTitle.Text = ListHeading(accounts, state["view"], state["search"]?.GetValue<string>());
            EmptyState.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MessageList.Visibility = accounts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            UndoButton.IsEnabled = state["canUndo"]?.GetValue<bool>() ?? false;
            ShowAccountTrouble(accounts);
        }
        finally
        {
            _filling = false;
        }
        await ShowReading(state["reading"]?["key"]?.GetValue<string>());
    }

    private void ShowFolders(JsonArray accounts, JsonNode? view)
    {
        var items = new List<FolderItem>();
        foreach (var a in accounts)
        {
            if (a is null) { continue; }
            var id = a["account"]?.GetValue<string>() ?? "";
            var name = a["email"]?.GetValue<string>() is { Length: > 0 } email ? email : a["name"]?.GetValue<string>() ?? id;
            items.Add(new FolderItem(id, "", name, true, ""));
            foreach (var f in a["folders"]?.AsArray() ?? new JsonArray())
            {
                if (f is null) { continue; }
                items.Add(new FolderItem(id, f["path"]?.GetValue<string>() ?? "", f["name"]?.GetValue<string>() ?? "", false,
                    f["role"]?.GetValue<string>() ?? "")
                {
                    Unread = f["unread"]?.GetValue<long>() ?? 0,
                });
            }
        }
        // The same folders as before: only their counts change, and the pane keeps its place.
        if (items.Select(i => i.Id).SequenceEqual(Folders.Select(f => f.Id)))
        {
            for (var i = 0; i < items.Count; i++) { Folders[i].Unread = items[i].Unread; }
        }
        else
        {
            Folders.Clear();
            foreach (var i in items) { Folders.Add(i); }
        }
        var open = view?["kind"]?.GetValue<string>() == "folder"
            ? Folders.FirstOrDefault(f => !f.IsHeader && f.Account == view["account"]?.GetValue<string>() && f.Path == view["folder"]?.GetValue<string>())
            : null;
        if (!ReferenceEquals(FolderList.SelectedItem, open)) { FolderList.SelectedItem = open; }
    }

    private void ShowMessages(JsonArray rows, JsonArray? selection)
    {
        var keys = rows.Select(r => r?["key"]?.GetValue<string>() ?? "").ToList();
        if (!keys.SequenceEqual(Messages.Select(m => m.Key)))
        {
            Messages.Clear();
            foreach (var r in rows)
            {
                if (r is null) { continue; }
                var row = new MessageRow(r["key"]?.GetValue<string>() ?? "");
                row.Update(r);
                Messages.Add(row);
            }
        }
        else
        {
            for (var i = 0; i < rows.Count; i++) { if (rows[i] is { } r) { Messages[i].Update(r); } }
        }
        var selected = new HashSet<string>(selection?.Select(k => k?.GetValue<string>() ?? "") ?? Enumerable.Empty<string>());
        var shown = MessageList.SelectedItems.OfType<MessageRow>().Select(m => m.Key).ToHashSet();
        if (!selected.SetEquals(shown))
        {
            MessageList.SelectedItems.Clear();
            foreach (var m in Messages.Where(m => selected.Contains(m.Key))) { MessageList.SelectedItems.Add(m); }
        }
    }

    private static string ListHeading(JsonArray accounts, JsonNode? view, string? search)
    {
        if (!string.IsNullOrEmpty(search)) { return $"Risultati per “{search}”"; }
        switch (view?["kind"]?.GetValue<string>())
        {
            case "folder":
                var account = accounts.FirstOrDefault(a => a?["account"]?.GetValue<string>() == view["account"]?.GetValue<string>());
                var folder = account?["folders"]?.AsArray().FirstOrDefault(f => f?["path"]?.GetValue<string>() == view["folder"]?.GetValue<string>());
                return folder?["name"]?.GetValue<string>() ?? "";
            case "unified": return "Tutte le cartelle Posta in arrivo";
            case "outbox": return "Posta in uscita";
            default: return "";
        }
    }

    private async Task ShowReading(string? key)
    {
        if (key == _readingKey) { return; }
        _readingKey = key;
        if (key is null || _host is null)
        {
            ReadingPane.Visibility = Visibility.Collapsed;
            NothingOpen.Visibility = Visibility.Visible;
            return;
        }
        JsonNode? m;
        try
        {
            m = await _host.Read("read_message", new JsonObject { ["key"] = key });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        // Another message was opened meanwhile: that one is shown.
        if (m is null || key != _readingKey) { return; }
        var from = m["from"]?.GetValue<string>() ?? "";
        ReadSubject.Text = m["subject"]?.GetValue<string>() is { Length: > 0 } s ? s : "(nessun oggetto)";
        ReadFrom.Text = from;
        ReadPicture.DisplayName = DisplayName(from);
        var to = m["to"]?.GetValue<string>() ?? "";
        var cc = m["cc"]?.GetValue<string>() ?? "";
        ReadTo.Text = "A: " + to + (cc.Length > 0 ? $"   Cc: {cc}" : "");
        ReadWhen.Text = m["when"]?.GetValue<string>() ?? "";
        var downloaded = m["downloaded"]?.GetValue<bool>() ?? false;
        ReadBody.Text = downloaded ? m["text"]?.GetValue<string>() ?? "" : "Il messaggio non è ancora stato scaricato.";
        Attachments.Clear();
        foreach (var a in m["attachments"]?.AsArray() ?? new JsonArray())
        {
            if (a is null) { continue; }
            Attachments.Add(new AttachmentItem(a["name"]?.GetValue<string>() ?? "", Size(a["size"]?.GetValue<long>() ?? 0)));
        }
        NothingOpen.Visibility = Visibility.Collapsed;
        ReadingPane.Visibility = Visibility.Visible;
        ReadingPane.ChangeView(null, 0, null, true);
    }

    /// <summary>The name in <c>Name &lt;address&gt;</c>, else the address.</summary>
    private static string DisplayName(string from)
    {
        var lt = from.IndexOf('<');
        var name = lt > 0 ? from[..lt].Trim().Trim('"') : from.Trim('<', '>', ' ');
        return name;
    }

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.0} MB",
    };

    // ---- From the user to the engine ----

    /// <summary>Runs a command; what it says when it can't is shown in the status bar.</summary>
    private async Task Run(string command, JsonObject? parameters = null)
    {
        if (_host is null) { return; }
        try
        {
            await _host.Run(command, parameters);
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
        await Refresh();
    }

    private async void FolderList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) { return; }
        if (FolderList.SelectedItem is FolderItem { IsHeader: true })
        {
            // An account's heading isn't a folder: its Inbox opens.
            var heading = (FolderItem)FolderList.SelectedItem;
            var inbox = Folders.FirstOrDefault(f => f.Account == heading.Account && f.Role == "inbox");
            FolderList.SelectedItem = inbox;
            return;
        }
        if (FolderList.SelectedItem is FolderItem f)
        {
            SearchBox.Text = "";
            await Run("folder.open", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path });
        }
    }

    private async void MessageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) { return; }
        var selected = MessageList.SelectedItems.OfType<MessageRow>().ToList();
        if (selected.Count == 1)
        {
            await Run("list.open", new JsonObject { ["key"] = selected[0].Key });
        }
        else if (selected.Count > 1)
        {
            // Several selected: the engine is told each, the first one alone, then the others too.
            if (_host is null) { return; }
            try
            {
                await _host.Run("list.select", new JsonObject { ["key"] = selected[0].Key });
                foreach (var m in selected.Skip(1))
                {
                    await _host.Run("list.select", new JsonObject { ["key"] = m.Key, ["add"] = true });
                }
            }
            catch (EngineException ex)
            {
                Say(ex.Message, true);
            }
            await Refresh();
        }
    }

    private async void MessageList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        string? command = (e.Key, ctrl) switch
        {
            (VirtualKey.Delete, false) => "mail.delete",
            (VirtualKey.Q, true) => "mail.toggleRead",
            (VirtualKey.Z, true) => "edit.undo",
            _ => null,
        };
        if (command is not null)
        {
            e.Handled = true;
            await Run(command);
        }
    }

    private async void Command_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string command })
        {
            await Run(command);
        }
    }

    private async void Search_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var q = args.QueryText.Trim();
        if (q.Length == 0)
        {
            await Run("search.clear");
        }
        else
        {
            await Run("search.run", new JsonObject { ["query"] = q, ["remember"] = true });
        }
    }

    private async void Search_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        // Emptied by the user (its ✕): the folder again.
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput && sender.Text.Length == 0)
        {
            await Run("search.clear");
        }
    }

    private async void OpenSample_Click(object sender, RoutedEventArgs e)
    {
        _sample = true;
        _readingKey = null;
        Folders.Clear();
        Messages.Clear();
        await StartEngine();
    }

    // ---- Accounts ----

    /// <summary>The account whose password the server refused, if any: asked again.</summary>
    private string? _needsPassword;

    private void ShowAccountTrouble(JsonArray accounts)
    {
        var a = accounts.FirstOrDefault(a => a?["status"]?["state"]?.GetValue<string>() == "needsPassword");
        _needsPassword = a?["account"]?.GetValue<string>();
        if (a is null)
        {
            AccountBar.IsOpen = false;
            return;
        }
        var who = a["email"]?.GetValue<string>() ?? "";
        AccountBar.Title = "Accesso non riuscito";
        AccountBar.Message = $"Il server ha rifiutato la password di {who}.";
        AccountBar.IsOpen = true;
    }

    private async void AddAccount_Click(object sender, RoutedEventArgs e)
    {
        // The sample mailbox is its own: an account of yours goes with your mail.
        if (_sample)
        {
            _sample = false;
            _readingKey = null;
            Folders.Clear();
            Messages.Clear();
            await StartEngine();
        }
        if (_host is null) { return; }
        var dialog = new AddAccountDialog(_host) { XamlRoot = Content.XamlRoot };
        await dialog.ShowAsync();
        if (dialog.Added is { } id)
        {
            Say("Account aggiunto: scarico la posta…", false);
            await Refresh();
        }
    }

    private async void SignInAgain_Click(object sender, RoutedEventArgs e)
    {
        if (_host is null || _needsPassword is not { } account) { return; }
        var box = new PasswordBox { Header = "Password", Width = 360 };
        var dialog = new ContentDialog
        {
            Title = "Accedi di nuovo",
            Content = box,
            PrimaryButtonText = "Accedi",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && box.Password.Length > 0)
        {
            await Run("account.setPassword", new JsonObject { ["account"] = account, ["password"] = box.Password });
        }
    }

    private void Say(string text, bool error)
    {
        if (string.IsNullOrWhiteSpace(text)) { return; }
        Status.Message = text;
        Status.Severity = error ? InfoBarSeverity.Error : InfoBarSeverity.Informational;
        Status.IsOpen = true;
    }
}
