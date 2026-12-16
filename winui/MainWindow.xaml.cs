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
    private ObservableCollection<AttachmentItem> ComposeFiles { get; } = new();

    private HostClient? _host;
    private readonly DispatcherQueue _ui;
    private bool _sample;
    /// <summary>Set while the panes are filled from the engine's state, so their selection
    /// events don't go back to it as the user's.</summary>
    private bool _filling;
    private bool _refreshing, _refreshAgain;
    /// <summary>How the list is shown (the ribbon's View tab ticks it) and the categories offered.</summary>
    private JsonNode? _settings;
    private JsonArray _categories = new();
    /// <summary>The window's own settings: theme, accent, accounts' names and colours.</summary>
    private Views.Interfaccia _look = Views.Interfaccia.Load();
    private string? _readingKey;
    /// <summary>A message is shown in the reading pane (hidden while one is written).</summary>
    private bool _readingShown;

    public MainWindow(bool sample)
    {
        InitializeComponent();
        _ui = DispatcherQueue.GetForCurrentThread();
        _sample = sample;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        // The window's buttons as tall as the title bar, level with the gear and the search box.
        AppWindow.TitleBar.PreferredHeightOption = Microsoft.UI.Windowing.TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1400, 860));
        // Opens full screen (maximised); restored, it keeps the size above.
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
        AddShortcuts();
        BuildRail();
        BuildSplitters();
        BuildFormatBar();
        BuildTray();
        BuildReminders();
        BuildAppearance();
        // The theme chosen in Settings (Windows' own unless one was).
        if (Content is FrameworkElement root) { root.RequestedTheme = Views.Interfaccia.Load().ElementTheme; }
        ReadAttachments.ItemsSource = Attachments;
        ComposeAttachments.ItemsSource = ComposeFiles;
        _composeTimer = _ui.CreateTimer();
        _composeTimer.Interval = TimeSpan.FromMilliseconds(700);
        _composeTimer.IsRepeating = false;
        _composeTimer.Tick += async (_, _) => await SyncCompose();
        Closed += async (_, _) =>
        {
            _settingsWindow?.Close();
            if (_host is not null) { await _host.DisposeAsync(); }
            if (_slides is not null) { await _slides.DisposeAsync(); }
            if (_docs is not null) { await _docs.DisposeAsync(); }
            _slShow?.Close();
        };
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
            _host = HostClient.Start(DataFolder, _sample, OAuthEnvironment());
        }
        catch (Exception e)
        {
            Say($"Il motore di posta non si è avviato: {e.Message}", true);
            return;
        }
        WindowTitle.Text = _sample ? "Casella di esempio" : "";
        _host.Changed += () => _ui.TryEnqueue(() => _ = Refresh());
        _host.Notice += (text, error) => _ui.TryEnqueue(() => Say(text, error));
        _host.NewMail += (count, messages) => _ui.TryEnqueue(() => Notify(count, messages));
        _host.DriveChanged += () => _ui.TryEnqueue(() => _ = DriveAccountsChanged());
        _host.OpenUrl += url => _ui.TryEnqueue(() => _ = Launcher.LaunchUriAsync(new Uri(url)));
        _host.Exited += why => _ui.TryEnqueue(() => Say(string.IsNullOrEmpty(why) ? "Il motore di posta si è fermato." : why, true));
        await Refresh();
        // Every account connected and brought up to date at once, not when its folder is first
        // opened (the engine starts them, but they showed as not connected until clicked).
        if (!_sample)
        {
            try { await _host.Run("mail.sync"); }
            catch (EngineException) { /* An account that can't connect says so itself. */ }
        }
        if (_pendingNew)
        {
            _pendingNew = false;
            await Run("mail.new");
        }
        // Documenti, Tabelle and Presentazioni ready before they're opened.
        WarmEngines();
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
                if (state is not null)
                {
                    await Show(state);
                    await RefreshModule(state["revision"]?.GetValue<long>() ?? -1);
                }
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
            _favorites = state["favorites"]?.DeepClone();
            _accountsState = state["accounts"]?.DeepClone() as JsonArray;
            _viewKind = state["view"]?["kind"]?.GetValue<string>() ?? "";
            _calendarList = state["calendars"]?.AsArray().DeepClone().AsArray() ?? new JsonArray();
            _oauth = (state["oauth"]?.AsArray() ?? new JsonArray()).Select(x => x?.GetValue<string>() ?? "").ToHashSet();
            ShowFolders(accounts, state["view"]);
            _settings = state["settings"]?.DeepClone();
            ShowMessages(state["rows"]?.AsArray() ?? new JsonArray(), state["selection"]?.AsArray());
            ListTitle.Text = ListHeading(accounts, state["view"], state["search"]?.GetValue<string>());
            EmptyState.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MessageList.Visibility = accounts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            UndoButton.IsEnabled = state["canUndo"]?.GetValue<bool>() ?? false;
            _categories = state["categories"]?.AsArray().DeepClone().AsArray() ?? new JsonArray();
            ShowFocusTabs(accounts, state["view"]);
            ShowRibbonLayout();
            ShowAccountTrouble(accounts);
            ShowTray(accounts);
            ShowOffline();
            ApplyTextSize();
        }
        finally
        {
            _filling = false;
        }
        ShowCompose(state["compose"]);
        await ShowReading(state["reading"]?["key"]?.GetValue<string>());
        ShowThread(state["reading"]?["thread"]?.AsArray());
        var pictures = state["reading"]?["pictures"];
        if (pictures is not null
            && ((pictures["ready"]?.GetValue<int>() ?? 0) != _htmlReady || (pictures["allowed"]?.GetValue<bool>() ?? false) != _htmlAllowed))
        {
            await RefreshHtml();
        }
    }

    private void ShowFolders(JsonArray accounts, JsonNode? view)
    {
        _shownAccounts = accounts;
        _shownView = view;
        var items = FavoriteItems(accounts);
        foreach (var a in accounts)
        {
            if (a is null) { continue; }
            var id = a["account"]?.GetValue<string>() ?? "";
            var name = a["email"]?.GetValue<string>() is { Length: > 0 } email ? email : a["name"]?.GetValue<string>() ?? id;
            items.Add(new FolderItem(id, "", name, true, "")
            {
                Status = StatusText(a["status"]),
                Light = StatusLight(a["status"]),
                Folded = _look.FoldedAccounts.Contains(id),
                Trouble = a["status"]?["state"]?.GetValue<string>() is "error" or "needsPassword",
                Label = _look.AccountLabels.GetValueOrDefault(id, ""),
                Dot = Views.Interfaccia.ColorOf(_look.AccountColors.GetValueOrDefault(id)) is { } dot ? new Microsoft.UI.Xaml.Media.SolidColorBrush(dot) : null,
            });
            if (_look.FoldedAccounts.Contains(id)) { continue; }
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
            for (var i = 0; i < items.Count; i++)
            {
                Folders[i].Unread = items[i].Unread;
                Folders[i].Status = items[i].Status;
                Folders[i].Light = items[i].Light;
                Folders[i].Trouble = items[i].Trouble;
                Folders[i].Label = items[i].Label;
                Folders[i].Dot = items[i].Dot;
            }
        }
        else
        {
            Folders.Clear();
            foreach (var i in items) { Folders.Add(i); }
        }
        var open = view?["kind"]?.GetValue<string>() switch
        {
            "folder" => Folders.FirstOrDefault(f => !f.IsHeader && f.Account == view["account"]?.GetValue<string>() && f.Path == view["folder"]?.GetValue<string>()),
            "unified" => Folders.FirstOrDefault(f => f.Account == FavoritesId && f.Path == "unified:" + view["role"]?.GetValue<string>()),
            _ => null,
        };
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
        ListEmpty.Visibility = Messages.Count == 0 && Folders.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var compact = _settings?["compact"]?.GetValue<bool>() ?? false;
        var preview = _settings?["preview"]?.GetValue<bool>() ?? true;
        var parts = _settings?["listColumns"] is JsonArray cols
            ? cols.Select(c => c?.GetValue<string>() ?? "").ToHashSet()
            : (IReadOnlySet<string>)MessageRow.AllParts;
        foreach (var m in Messages) { m.Compact = compact; m.ShowPreview = preview; m.Shows = parts; }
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
            case "unified": return view["role"]?.GetValue<string>() == "sent" ? "Tutta la Posta inviata" : "Tutta la Posta in arrivo";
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
            _readingShown = false;
            ShowPanes();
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
        ShowText(downloaded ? m["text"]?.GetValue<string>() ?? "" : "Il messaggio non è ancora stato scaricato.");
        // Written in HTML: shown formatted (else as text, as above).
        if (!downloaded) { HideHtml(); } else { await ShowHtml(key); }
        Attachments.Clear();
        foreach (var a in m["attachments"]?.AsArray() ?? new JsonArray())
        {
            if (a is null) { continue; }
            // The engine's own number for it (a picture shown in the text has one too, and isn't listed).
            var index = a["index"]?.GetValue<int>() ?? Attachments.Count;
            Attachments.Add(new AttachmentItem(a["name"]?.GetValue<string>() ?? "", Size(a["size"]?.GetValue<long>() ?? 0), index));
        }
        SaveAllAttachments.Visibility = Attachments.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _readingShown = true;
        ShowPanes();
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
        if (FolderList.SelectedItem is FolderItem { Account: FavoritesId } favorite)
        {
            await OpenFavorite(favorite);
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
        // A heading of the list isn't a message: picked, it's let go.
        var headings = MessageList.SelectedItems.OfType<MessageRow>().Where(m => m.IsHeading).ToList();
        if (headings.Count > 0)
        {
            foreach (var h in headings) { MessageList.SelectedItems.Remove(h); }
            return;
        }
        var selected = MessageList.SelectedItems.OfType<MessageRow>().ToList();
        // Every message picked (Ctrl+A, Seleziona tutto): the engine told at once, not one by one.
        var all = Messages.Count(m => !m.IsHeading);
        if (selected.Count > 1 && selected.Count == all)
        {
            if (_host is null) { return; }
            try { await _host.Run("list.selectAll"); }
            catch (EngineException ex) { Say(ex.Message, true); }
            await Refresh();
            return;
        }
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

    /// <summary>The boxes to tick several messages, or back to picking one with a click.</summary>
    private void SelectMode_Click(object sender, RoutedEventArgs e)
    {
        var on = SelectModeButton.IsChecked == true;
        MessageList.SelectionMode = on ? ListViewSelectionMode.Multiple : ListViewSelectionMode.Extended;
        MessageList.IsMultiSelectCheckBoxEnabled = on;
    }

    /// <summary>Every message of the list picked (Ctrl+A in the list too).</summary>
    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        if (!SelectModeButton.IsChecked.GetValueOrDefault() && Messages.Count(m => !m.IsHeading) > 1)
        {
            SelectModeButton.IsChecked = true;
            SelectMode_Click(sender, e);
        }
        // All of them, or none when all are already picked (the button undoes itself).
        var rows = Messages.Where(m => !m.IsHeading).ToList();
        if (rows.Count > 0 && MessageList.SelectedItems.Count >= rows.Count) { MessageList.SelectedItems.Clear(); return; }
        MessageList.SelectAll();
        foreach (var h in Messages.Where(m => m.IsHeading)) { MessageList.SelectedItems.Remove(h); }
    }

    private async void MessageList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        string? command = (e.Key, ctrl) switch
        {
            (VirtualKey.Delete, false) => "mail.delete",
            (VirtualKey.Back, false) => "mail.archive",
            (VirtualKey.Insert, false) => "mail.flag",
            (VirtualKey.Q, true) => "mail.markRead",
            (VirtualKey.U, true) => "mail.markUnread",
            (VirtualKey.Z, true) => "edit.undo",
            _ => null,
        };
        if (e.Key == VirtualKey.A && ctrl)
        {
            e.Handled = true;
            MessageList.SelectAll();
            foreach (var h in Messages.Where(m => m.IsHeading)) { MessageList.SelectedItems.Remove(h); }
            return;
        }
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

    // ---- Writing ----

    /// <summary>The message being written that the fields show, by the engine's id.</summary>
    private long? _composeId;
    /// <summary>Set while the fields are filled from the engine, so that isn't sent back.</summary>
    private bool _fillingCompose;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer _composeTimer = null!;

    private void ShowCompose(JsonNode? c)
    {
        if (c is null)
        {
            _composeId = null;
            ShowPanes();
            return;
        }
        var id = c["id"]?.GetValue<long>() ?? 0;
        if (id != _composeId)
        {
            // Another message being written: its fields. While one is written, what's typed stays.
            _composeId = id;
            _fillingCompose = true;
            ComposeTo.Text = c["to"]?.GetValue<string>() ?? "";
            ComposeCc.Text = c["cc"]?.GetValue<string>() ?? "";
            ComposeBcc.Text = c["bcc"]?.GetValue<string>() ?? "";
            ComposeSubject.Text = c["subject"]?.GetValue<string>() ?? "";
            SetBodyText(c["body"]?.GetValue<string>() ?? "");
            var bcc = (c["showBcc"]?.GetValue<bool>() ?? false) || ComposeBcc.Text.Length > 0;
            ComposeBcc.Visibility = bcc ? Visibility.Visible : Visibility.Collapsed;
            ShowBcc.Visibility = bcc ? Visibility.Collapsed : Visibility.Visible;
            _fillingCompose = false;
            ShowPanes();
            // A reply starts in its text; a new message in To.
            (c["mode"] is null ? (Control)ComposeTo : ComposeBody).Focus(FocusState.Programmatic);
            if (c["mode"] is not null) { ComposeBody.Document.Selection.SetRange(0, 0); }
        }
        ComposeFiles.Clear();
        foreach (var a in c["attachments"]?.AsArray() ?? new JsonArray())
        {
            ComposeFiles.Add(new AttachmentItem(a?["name"]?.GetValue<string>() ?? "", Size(a?["size"]?.GetValue<long>() ?? 0), ComposeFiles.Count));
        }
        var sending = c["sending"]?.GetValue<bool>() ?? false;
        SendButton.IsEnabled = !sending;
        ComposeInfo.Text = c["error"]?.GetValue<string>() is { Length: > 0 } err ? "Invio non riuscito: " + err
            : sending ? "Invio in corso…"
            : (c["saved"]?.GetValue<bool>() ?? false) ? "Bozza salvata" : "";
    }

    /// <summary>One of the three in the right-hand pane: the message being written, the open
    /// message, or the hint to pick one. Never two at once (the writing pane hid nothing before,
    /// and the open message showed through it).</summary>
    private void ShowPanes()
    {
        // The message written in its own window: back here once it's sent or thrown away.
        if (_composeId is null && _composeWindow is not null) { PopInCompose(close: true); }
        var popped = _composeWindow is not null;
        ComposePane.Visibility = _composeId is not null ? Visibility.Visible : Visibility.Collapsed;
        var writing = _composeId is not null && !popped;
        ReadingPane.Visibility = !writing && _readingShown ? Visibility.Visible : Visibility.Collapsed;
        NothingOpen.Visibility = !writing && !_readingShown ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Compose_Changed(object sender, TextChangedEventArgs e)
    {
        ComposeWindowTitle();
        if (_fillingCompose || _composeId is null) { return; }
        _composeTimer.Stop();
        _composeTimer.Start();
    }

    /// <summary>What's typed, to the engine's message being written.</summary>
    private async Task SyncCompose()
    {
        _composeTimer.Stop();
        if (_host is null || _composeId is null) { return; }
        try
        {
            var update = new JsonObject { ["to"] = ComposeTo.Text, ["cc"] = ComposeCc.Text, ["bcc"] = ComposeBcc.Text, ["subject"] = ComposeSubject.Text };
            // Colours, highlights, underlines or links: the editor's own styles; else its marks.
            if (BodyStyles() is { } rich)
            {
                update["body"] = rich.Text;
                update["styles"] = rich.Styles;
            }
            else
            {
                update["body"] = BodyMarkup(out var marks);
                update["marks"] = marks;
            }
            await _host.Run("compose.update", update);
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
    }

    private void ShowBcc_Click(object sender, RoutedEventArgs e)
    {
        ComposeBcc.Visibility = Visibility.Visible;
        ShowBcc.Visibility = Visibility.Collapsed;
        ComposeBcc.Focus(FocusState.Programmatic);
    }

    private async void ComposeBody_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (ctrl && e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await CtrlEnter();
        }
    }

    private async void Send_Click(object sender, RoutedEventArgs e) => await Send();

    private async Task Send()
    {
        if (_host is null) { return; }
        await SyncCompose();
        var parameters = new JsonObject();
        if (ComposeSubject.Text.Trim().Length == 0)
        {
            if (!await Confirm("Messaggio senza oggetto", "Vuoi inviarlo comunque?", "Invia")) { return; }
            parameters["allowEmptySubject"] = true;
        }
        try
        {
            var answer = await _host.Run("compose.send", parameters);
            AfterSend(answer);
            if (answer?["check"] is JsonArray checks && checks.Count > 0)
            {
                var why = string.Join("\n", checks.Select(CheckText));
                if (!await Confirm("Controlla prima di inviare", why + "\n\nVuoi inviarlo comunque?", "Invia")) { return; }
                parameters["checked"] = true;
                AfterSend(await _host.Run("compose.send", parameters));
            }
        }
        catch (EngineException e)
        {
            Say(e.Message.Contains("recipient") ? "Aggiungi almeno un destinatario." : e.Message, true);
        }
        await Refresh();
    }

    /// <summary>What a held message's check says, in words.</summary>
    private static string CheckText(JsonNode? c) => c?["kind"]?.GetValue<string>() switch
    {
        "lookalike" => $"• {c["address"]?.GetValue<string>()} somiglia a {c["like"]?.GetValue<string>()}, ma non è lo stesso indirizzo.",
        "exposed" => $"• {c["count"]?.GetValue<int>()} destinatari vedranno gli indirizzi degli altri: puoi metterli in Ccn.",
        "noAttachment" => $"• Il testo parla di un allegato («{c["word"]?.GetValue<string>()}»), ma non c'è nessun file allegato.",
        _ => "• " + c?.ToJsonString(),
    };

    // ---- Accounts ----

    /// <summary>A ribbon tab chosen: its panel of commands shows.</summary>
    private void RibbonTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        // Chosen as the window is built, before the panels are.
        if (RibbonHome is null || RibbonSync is null || RibbonAccount is null || RibbonFolder is null || RibbonView is null) { return; }
        var tab = sender.SelectedItem?.Tag as string;
        foreach (var panel in new[] { RibbonHome, RibbonSync, RibbonFolder, RibbonView, RibbonAccount })
        {
            panel.Visibility = panel.Name == tab ? Visibility.Visible : Visibility.Collapsed;
        }
    }


    /// <summary>The ribbon's Remove account: the account of the folder open.</summary>
    private async void RibbonRemoveAccount_Click(object sender, RoutedEventArgs e)
    {
        var open = FolderList.SelectedItem as FolderItem;
        var a = Folders.FirstOrDefault(f => f.IsHeader && f.Account == open?.Account)
            ?? (Folders.Count(f => f.IsHeader && f.Account != FavoritesId) == 1 ? Folders.First(f => f.IsHeader && f.Account != FavoritesId) : null);
        if (a is null)
        {
            Say("Apri una cartella dell'account da rimuovere, oppure fai clic destro sul nome dell'account.", false);
            return;
        }
        await RemoveAccount(a);
    }

    private async Task RemoveAccount(FolderItem a)
    {
        if (_host is null) { return; }
        // Removing can't be undone: it's asked first (the mail on the server stays).
        var yes = await Confirm("Rimuovere l'account?",
            $"L'account {a.Name} e la sua posta scaricata verranno tolti da Email, insieme alla password salvata. " +
            "La posta sul server non viene toccata: potrai aggiungere di nuovo l'account quando vuoi.",
            "Rimuovi");
        if (!yes) { return; }
        _readingKey = null;
        await Run("account.remove", new JsonObject { ["account"] = a.Account });
    }

    private async Task<bool> Confirm(string title, string text, string yes)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = yes,
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async void Attach_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var files = await picker.PickMultipleFilesAsync();
        foreach (var f in files)
        {
            await Run("compose.attach", new JsonObject { ["path"] = f.Path });
        }
    }

    private async void RemoveAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int index })
        {
            await Run("compose.removeAttachment", new JsonObject { ["index"] = index });
        }
    }

    private async void SaveDraft_Click(object sender, RoutedEventArgs e)
    {
        await SyncCompose();
        await Run("compose.saveDraft");
    }

    private async void Discard_Click(object sender, RoutedEventArgs e)
    {
        if (!await Confirm("Scartare il messaggio?", "Quello che hai scritto andrà perso.", "Scarta")) { return; }
        _composeTimer.Stop();
        await Run("compose.discard");
    }

    // ---- The open message's attachments ----

    private async void OpenAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int index } || AttachmentAt(index) is not { } item) { return; }
        // A message sent as an attachment opens here, as any message.
        if (item.Name.EndsWith(".eml", StringComparison.OrdinalIgnoreCase))
        {
            await Run("attachment.openMessage", new JsonObject { ["index"] = index });
            return;
        }
        var folder = Path.Combine(Path.GetTempPath(), "Email");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, SafeName(item.Name));
        await Run("attachment.save", new JsonObject { ["index"] = index, ["path"] = path, ["open"] = true });
        if (File.Exists(path))
        {
            await Launcher.LaunchFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(path));
        }
    }

    private async void SaveAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int index } || AttachmentAt(index) is not { } item) { return; }
        var name = SafeName(item.Name);
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(name) };
        var ext = Path.GetExtension(name);
        picker.FileTypeChoices.Add(ext.Length > 0 ? ext.TrimStart('.').ToUpperInvariant() : "File", new List<string> { ext.Length > 0 ? ext : "." });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (await picker.PickSaveFileAsync() is { } file)
        {
            await Run("attachment.save", new JsonObject { ["index"] = index, ["path"] = file.Path });
            Say($"Salvato in {file.Path}", false);
        }
    }

    /// <summary>A file name with nothing a path could be made of.</summary>
    private static string SafeName(string name)
    {
        var clean = new string(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray()).Trim();
        return clean.Length == 0 ? "allegato" : clean;
    }

    // ---- Links in the text ----

    private static readonly System.Text.RegularExpressions.Regex Link = new(
        @"(https?://[^\s<>""]+[^\s<>"".,;:!?)\]]|mailto:[^\s<>""]+|www\.[^\s<>""]+[^\s<>"".,;:!?)\]])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>The message's text, its web and mail addresses as links (opened only when clicked).</summary>
    private void ShowText(string text)
    {
        ReadBody.Blocks.Clear();
        var p = new Microsoft.UI.Xaml.Documents.Paragraph();
        var last = 0;
        foreach (System.Text.RegularExpressions.Match m in Link.Matches(text))
        {
            if (m.Index > last) { p.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = text[last..m.Index] }); }
            var target = m.Value.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + m.Value : m.Value;
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri))
            {
                var link = new Microsoft.UI.Xaml.Documents.Hyperlink { NavigateUri = uri };
                link.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = m.Value });
                p.Inlines.Add(link);
            }
            else
            {
                p.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = m.Value });
            }
            last = m.Index + m.Length;
        }
        if (last < text.Length) { p.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = text[last..] }); }
        ReadBody.Blocks.Add(p);
    }

    // ---- New mail ----

    private void Notify(int count, JsonArray messages)
    {
        try
        {
            // The accounts left quiet in Settings › Notifiche: their mail isn't told.
            static string AccountOf(JsonNode? m) => (m?["key"]?.GetValue<string>() ?? "").Split(':')[0];
            var told = messages.Where(m => m is not null && Notifies(AccountOf(m))).ToList();
            if (told.Count == 0) { return; }
            if (told.Count > 3)
            {
                var b = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                    .AddText($"{told.Count} nuovi messaggi")
                    .AddText(string.Join(", ", told.Select(m => m?["from"]?.GetValue<string>()).Where(f => !string.IsNullOrEmpty(f)).Distinct().Take(3)));
                SoundOf(b, AccountOf(told[0]));
                Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(b.BuildNotification());
                return;
            }
            foreach (var m in told)
            {
                var b = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                    .AddArgument("key", m!["key"]?.GetValue<string>() ?? "")
                    .AddText(m["from"]?.GetValue<string>() ?? "")
                    .AddText(m["subject"]?.GetValue<string>() is { Length: > 0 } subject ? subject : "(nessun oggetto)")
                    .AddText(m["preview"]?.GetValue<string>() ?? "");
                SoundOf(b, AccountOf(m));
                Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(b.BuildNotification());
            }
        }
        catch (Exception)
        {
            // No notifications on this system: the list shows the new mail anyway.
        }
    }

    /// <summary>Opens the message <paramref name="key"/> (a notification was clicked).</summary>
    public async void OpenMessage(string key)
    {
        BringBack();
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } p) { p.Restore(); }
        await Run("list.open", new JsonObject { ["key"] = key });
    }

    // ---- Moving mail ----

    private void MoveMenu_Opening(object? sender, object e)
    {
        MoveMenu.Items.Clear();
        var account = Folders.FirstOrDefault(f => !f.IsHeader && ReferenceEquals(f, FolderList.SelectedItem))?.Account
            ?? Folders.FirstOrDefault(f => f.IsHeader && f.Account != FavoritesId)?.Account;
        foreach (var f in Folders.Where(f => !f.IsHeader && f.Account == account))
        {
            var item = new MenuFlyoutItem { Text = f.Name, Icon = new FontIcon { Glyph = f.Glyph }, Tag = f };
            item.Click += async (_, _) => await MoveTo(f);
            MoveMenu.Items.Add(item);
        }
        if (MoveMenu.Items.Count == 0)
        {
            MoveMenu.Items.Add(new MenuFlyoutItem { Text = "Nessuna cartella", IsEnabled = false });
        }
    }

    private async Task MoveTo(FolderItem folder)
    {
        await Run("mail.move", new JsonObject { ["folder"] = folder.Path, ["account"] = folder.Account });
    }

    private List<string> _dragged = new();

    private void MessageList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        _dragged = e.Items.OfType<MessageRow>().Where(m => !m.IsHeading).Select(m => m.Key).ToList();
        e.Data.SetText(string.Join("\n", _dragged));
        e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
    }

    private static FolderItem? FolderUnder(object source) =>
        (source as FrameworkElement)?.DataContext as FolderItem;

    private void FolderList_DragOver(object sender, DragEventArgs e)
    {
        var target = FolderUnder(e.OriginalSource);
        if (_dragged.Count > 0 && target is { IsHeader: false })
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
            e.DragUIOverride.Caption = $"Sposta in {target.Name}";
        }
        else
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.None;
        }
    }

    private async void FolderList_Drop(object sender, DragEventArgs e)
    {
        var target = FolderUnder(e.OriginalSource);
        if (_host is null || target is not { IsHeader: false } || _dragged.Count == 0) { return; }
        var keys = _dragged;
        _dragged = new();
        try
        {
            // The messages dragged are the ones moved, whatever was selected before.
            await _host.Run("list.select", new JsonObject { ["key"] = keys[0] });
            foreach (var k in keys.Skip(1)) { await _host.Run("list.select", new JsonObject { ["key"] = k, ["add"] = true }); }
            await _host.Run("mail.move", new JsonObject { ["folder"] = target.Path, ["account"] = target.Account });
        }
        catch (EngineException ex)
        {
            Say(ex.Message, true);
        }
        await Refresh();
    }

    // ---- Accounts ----

    /// <summary>The account whose password the server refused, if any: asked again.</summary>
    private string? _needsPassword;

    /// <summary>An account's connection, in words, as its heading in the folder pane says it.</summary>
    private static string StatusText(JsonNode? status) => status?["state"]?.GetValue<string>() switch
    {
        "online" => "Connesso",
        "connecting" => "In connessione",
        "syncing" => $"Connesso · sincronizzo {status["folder"]?.GetValue<string>()}",
        "needsPassword" => "Disconnesso · password rifiutata",
        "error" => "Disconnesso · errore di collegamento",
        "offline" => "Disconnesso",
        _ => "",
    };

    /// <summary>The light beside the words: green connected, yellow connecting, red not.</summary>
    private static Microsoft.UI.Xaml.Media.Brush? StatusLight(JsonNode? status)
    {
        var key = status?["state"]?.GetValue<string>() switch
        {
            "online" or "syncing" => "SystemFillColorSuccessBrush",
            "connecting" => "SystemFillColorCautionBrush",
            "offline" or "error" or "needsPassword" => "SystemFillColorCriticalBrush",
            _ => null,
        };
        return key is null ? null : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[key];
    }

    /// <summary>The accounts as last shown, to fold and unfold their folders without asking the engine.</summary>
    private JsonArray? _shownAccounts;
    private JsonNode? _shownView;

    /// <summary>The arrow before an account's name: its folders folded away, or shown again.</summary>
    private void AccountFold_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string id) { return; }
        if (!_look.FoldedAccounts.Remove(id)) { _look.FoldedAccounts.Add(id); }
        _look.Save();
        if (_shownAccounts is not null) { ShowFolders(_shownAccounts, _shownView); }
    }

    /// <summary>What stops an account from connecting, said in the banner with what helps: the
    /// password asked again, or the connection tried again.</summary>
    private void ShowAccountTrouble(JsonArray accounts)
    {
        var a = accounts.FirstOrDefault(a => a?["status"]?["state"]?.GetValue<string>() == "needsPassword")
            ?? accounts.FirstOrDefault(a => a?["status"]?["state"]?.GetValue<string>() == "error");
        _needsPassword = null;
        if (a is null)
        {
            AccountBar.IsOpen = false;
            return;
        }
        var who = a["email"]?.GetValue<string>() ?? "";
        var why = a["status"]?["error"]?.GetValue<string>() ?? "";
        if (a["status"]?["state"]?.GetValue<string>() == "needsPassword")
        {
            _needsPassword = a["account"]?.GetValue<string>();
            AccountBar.Title = "Accesso non riuscito";
            AccountBar.Message = $"Il server ha rifiutato la password di {who}." + (why.Length > 0 ? $" ({why})" : "");
            AccountBarAction.Content = "Accedi di nuovo";
        }
        else
        {
            AccountBar.Title = "Account non collegato";
            AccountBar.Message = $"{who}: {why}. I messaggi da inviare restano in Posta in uscita e partono appena l'account si collega.";
            AccountBarAction.Content = "Riprova";
        }
        AccountBar.IsOpen = true;
    }

    private async void AddAccount_Click(object sender, RoutedEventArgs e)
    {
        _settingsWindow?.Close();
        await ShowAddAccount();
    }

    private async void AccountBar_Click(object sender, RoutedEventArgs e)
    {
        if (_host is null) { return; }
        if (_needsPassword is not { } account)
        {
            // A failed connection: Send / Receive tries it again now.
            await Run("mail.sync");
            return;
        }
        var box = new PasswordBox { Header = "Password", Width = 360 };
        var dialog = new ContentDialog
        {
            Title = "Accedi di nuovo",
            Content = box,
            PrimaryButtonText = "Accedi",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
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
        Status.ActionButton = null;
        Status.IsOpen = true;
    }

    /// <summary>A notice with a button that does something (Annulla invio).</summary>
    private void SayWithAction(string text, string label, Func<Task> act)
    {
        Say(text, false);
        var b = new Button { Content = label };
        b.Click += async (_, _) => { Status.IsOpen = false; await act(); };
        Status.ActionButton = b;
    }
}
