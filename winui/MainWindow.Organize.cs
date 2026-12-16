using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>The ribbon's Folder and View tabs, Categorize and Snooze, and the menus of the right
/// mouse button on a message, a folder and an account.</summary>
public sealed partial class MainWindow
{
    private static readonly (string Code, string Label)[] ArrangeChoices =
    [
        ("date", "Data"), ("from", "Mittente"), ("to", "Destinatario"), ("subject", "Oggetto"),
        ("size", "Dimensione"), ("flag", "Contrassegno"), ("attachments", "Allegati"),
    ];

    private static readonly (string Code, string Label)[] FilterChoices =
    [
        ("all", "Tutti i messaggi"), ("unread", "Non letti"), ("flagged", "Contrassegnati"), ("attachments", "Con allegati"),
        ("categorized", "Con una categoria"), ("important", "Importanti"), ("toMe", "Inviati a me"),
    ];

    private static readonly (string Code, string Label)[] SnoozeChoices =
    [
        ("later", "Più tardi oggi"), ("tomorrow", "Domani"), ("weekend", "Questo fine settimana"), ("nextWeek", "La settimana prossima"),
    ];

    private string Setting(string name) => _settings?[name]?.ToString() ?? "";

    private bool SettingOn(string name) => _settings?[name]?.GetValue<bool>() ?? false;

    // ---- View ----

    private void ArrangeMenu_Opening(object? sender, object e) => FillArrange(ArrangeMenu.Items);

    private void FillArrange(IList<MenuFlyoutItemBase> items)
    {
        items.Clear();
        foreach (var (code, label) in ArrangeChoices)
        {
            var item = new RadioMenuFlyoutItem { Text = label, GroupName = "arrange", IsChecked = Setting("arrange") == code };
            item.Click += async (_, _) => await Run("view.arrange", new JsonObject { ["by"] = code, ["reverse"] = SettingOn("reverse") });
            items.Add(item);
        }
        items.Add(new MenuFlyoutSeparator());
        var reverse = new ToggleMenuFlyoutItem { Text = "Ordine inverso", IsChecked = SettingOn("reverse") };
        reverse.Click += async (_, _) => await Run("view.reverseSort", new JsonObject { ["on"] = !SettingOn("reverse") });
        items.Add(reverse);
    }

    private void FilterMenu_Opening(object? sender, object e)
    {
        FilterMenu.Items.Clear();
        foreach (var (code, label) in FilterChoices)
        {
            var item = new RadioMenuFlyoutItem { Text = label, GroupName = "filter", IsChecked = Setting("filter") == code };
            item.Click += async (_, _) => await Run("list.filter", new JsonObject { ["value"] = code });
            FilterMenu.Items.Add(item);
        }
    }

    private async void Focused_Click(object sender, RoutedEventArgs e)
    {
        var on = !SettingOn("focused");
        await Run("view.focused", new JsonObject { ["on"] = on });
        Say(on ? "Posta evidenziata attiva: la posta in arrivo è divisa in Evidenziata e Altra." : "Posta evidenziata disattivata.", false);
    }

    /// <summary>The Focused and Other tabs over the list: shown for an Inbox when the Inbox is split.</summary>
    private void ShowFocusTabs(JsonArray accounts, JsonNode? view)
    {
        var inbox = false;
        if (view?["kind"]?.GetValue<string>() == "folder")
        {
            var account = accounts.FirstOrDefault(a => a?["account"]?.GetValue<string>() == view["account"]?.GetValue<string>());
            var folder = account?["folders"]?.AsArray().FirstOrDefault(f => f?["path"]?.GetValue<string>() == view["folder"]?.GetValue<string>());
            inbox = folder?["role"]?.GetValue<string>() == "inbox";
        }
        FocusTabs.Visibility = inbox && SettingOn("focused") ? Visibility.Visible : Visibility.Collapsed;
        var want = SettingOn("focusOther") ? "other" : "focused";
        var item = FocusTabs.Items.FirstOrDefault(i => i.Tag as string == want);
        if (item is not null && !ReferenceEquals(FocusTabs.SelectedItem, item)) { FocusTabs.SelectedItem = item; }
    }

    private async void FocusTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_filling || sender.SelectedItem?.Tag is not string tab) { return; }
        if ((tab == "other") == SettingOn("focusOther")) { return; }
        await Run("list.focusTab", new JsonObject { ["value"] = tab });
    }

    // ---- Tags ----

    private void CategorizeMenu_Opening(object? sender, object e) => FillCategories(CategorizeMenu.Items);

    private void FillCategories(IList<MenuFlyoutItemBase> items)
    {
        items.Clear();
        foreach (var c in _categories.OfType<JsonNode>())
        {
            var name = c["name"]?.GetValue<string>() ?? "";
            var color = MessageRow.CategoryColor(c["color"]?.GetValue<int>() ?? 0);
            var item = new MenuFlyoutItem
            {
                Text = c["label"]?.GetValue<string>() ?? name,
                Icon = new FontIcon { Glyph = "", Foreground = new SolidColorBrush(color) },
            };
            item.Click += async (_, _) => await Run("mail.categorize", new JsonObject { ["category"] = name });
            items.Add(item);
        }
        if (items.Count == 0) { items.Add(new MenuFlyoutItem { Text = "Nessuna categoria", IsEnabled = false }); }
    }

    private void SnoozeMenu_Opening(object? sender, object e) => FillSnooze(SnoozeMenu.Items);

    private void FillSnooze(IList<MenuFlyoutItemBase> items)
    {
        items.Clear();
        foreach (var (code, label) in SnoozeChoices)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += async (_, _) =>
            {
                await Run("mail.snooze", new JsonObject { ["preset"] = code });
                Say($"Messaggio posticipato: tornerà nella posta in arrivo ({label.ToLowerInvariant()}).", false);
            };
            items.Add(item);
        }
    }

    // ---- Folder ----

    /// <summary>The folder the Folder tab acts on: the one open.</summary>
    private FolderItem? OpenFolder()
    {
        if (FolderList.SelectedItem is FolderItem { IsHeader: false } f) { return f; }
        Say("Apri prima una cartella.", false);
        return null;
    }

    private async void FolderNew_Click(object sender, RoutedEventArgs e)
    {
        if (OpenFolder() is { } f) { await NewFolder(f.Account, f.Path); }
    }

    private async void FolderRename_Click(object sender, RoutedEventArgs e)
    {
        if (OpenFolder() is { } f) { await RenameFolder(f); }
    }

    private async void FolderDelete_Click(object sender, RoutedEventArgs e)
    {
        if (OpenFolder() is { } f) { await DeleteFolder(f); }
    }

    private async void FolderMarkRead_Click(object sender, RoutedEventArgs e)
    {
        if (OpenFolder() is { } f) { await Run("mail.markAllRead", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path }); }
    }

    private async void FolderCleanUp_Click(object sender, RoutedEventArgs e)
    {
        if (OpenFolder() is { } f) { await CleanUp(f); }
    }

    private async Task NewFolder(string account, string? parent)
    {
        var name = await AskText("Nuova cartella", parent is { Length: > 0 } ? "Nome della cartella (sarà creata dentro quella scelta)" : "Nome della cartella", "", "Crea");
        if (string.IsNullOrWhiteSpace(name)) { return; }
        var p = new JsonObject { ["name"] = name.Trim(), ["account"] = account };
        if (parent is { Length: > 0 }) { p["parent"] = parent; }
        await Run("folder.create", p);
    }

    private async Task RenameFolder(FolderItem f)
    {
        if (f.Role is not ("" or "other"))
        {
            Say("Le cartelle speciali (Posta in arrivo, Inviata, Bozze…) non si possono rinominare.", true);
            return;
        }
        var name = await AskText("Rinomina cartella", "Nuovo nome", f.Name, "Rinomina");
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == f.Name) { return; }
        await Run("folder.rename", new JsonObject { ["folder"] = f.Path, ["name"] = name.Trim(), ["account"] = f.Account });
    }

    private async Task DeleteFolder(FolderItem f)
    {
        if (f.Role is not ("" or "other"))
        {
            Say("Le cartelle speciali (Posta in arrivo, Inviata, Bozze…) non si possono eliminare.", true);
            return;
        }
        var yes = await Confirm("Eliminare la cartella?",
            $"La cartella «{f.Name}», con i messaggi e le sottocartelle che contiene, va negli Elementi eliminati.", "Elimina");
        if (yes) { await Run("folder.delete", new JsonObject { ["folder"] = f.Path, ["account"] = f.Account }); }
    }

    private async Task CleanUp(FolderItem f)
    {
        if (_host is null) { return; }
        try
        {
            var r = await _host.Run("folder.cleanUp", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path });
            var moved = r?["moved"]?.GetValue<long>() ?? 0;
            Say(moved == 0 ? "Nessun messaggio ripetuto da eliminare." : $"Eliminati {moved} messaggi già contenuti nelle risposte.", false);
        }
        catch (EngineException ex)
        {
            Say(ex.Message, true);
        }
        await Refresh();
    }

    /// <summary>A line of text asked for in a dialog; null when cancelled.</summary>
    private async Task<string?> AskText(string title, string label, string text, string yes)
    {
        var box = new TextBox { Header = label, Text = text, MinWidth = 320 };
        box.SelectAll();
        var dialog = new ContentDialog
        {
            Title = title,
            Content = box,
            PrimaryButtonText = yes,
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? box.Text : null;
    }

    // ---- The right mouse button ----

    /// <summary>The list item a right-click (or the Menu key) was on.</summary>
    private static T? ItemUnder<T>(ContextRequestedEventArgs args) where T : class
    {
        for (var e = args.OriginalSource as DependencyObject; e is not null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is FrameworkElement { DataContext: T item }) { return item; }
            if (e is ListViewItem { Content: T content }) { return content; }
        }
        return null;
    }

    private static void ShowMenu(MenuFlyout menu, FrameworkElement target, ContextRequestedEventArgs args)
    {
        if (args.TryGetPosition(target, out var at))
        {
            menu.ShowAt(target, new FlyoutShowOptions { Position = at });
        }
        else
        {
            menu.ShowAt(target);
        }
        args.Handled = true;
    }

    private async void MessageList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (ItemUnder<MessageRow>(args) is not { IsHeading: false } row) { return; }
        // A message not among those selected is selected (and opened) alone first.
        if (!MessageList.SelectedItems.OfType<MessageRow>().Any(m => m.Key == row.Key))
        {
            MessageList.SelectedItem = row;
            await Run("list.open", new JsonObject { ["key"] = row.Key });
        }
        var menu = new MenuFlyout();
        void Add(IList<MenuFlyoutItemBase> to, string text, string glyph, string command)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await Run(command);
            to.Add(i);
        }
        Add(menu.Items, "Rispondi", "", "mail.reply");
        Add(menu.Items, "Rispondi a tutti", "", "mail.replyAll");
        Add(menu.Items, "Inoltra", "", "mail.forward");
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(menu.Items, "Letto / non letto", "", "mail.toggleRead");
        Add(menu.Items, "Contrassegna", "", "mail.flag");
        Add(menu.Items, row.Pinned ? "Sblocca dall'alto" : "Fissa in alto", "", "mail.pin");
        var cats = new MenuFlyoutSubItem { Text = "Categorizza", Icon = new FontIcon { Glyph = "" } };
        FillCategories(cats.Items);
        menu.Items.Add(cats);
        var snooze = new MenuFlyoutSubItem { Text = "Posticipa", Icon = new FontIcon { Glyph = "" } };
        FillSnooze(snooze.Items);
        menu.Items.Add(snooze);
        menu.Items.Add(new MenuFlyoutSeparator());
        var move = new MenuFlyoutSubItem { Text = "Sposta in", Icon = new FontIcon { Glyph = "" } };
        var account = row.Key.Split(':')[0];
        foreach (var f in Folders.Where(f => !f.IsHeader && f.Account == account))
        {
            var item = new MenuFlyoutItem { Text = f.Name, Icon = new FontIcon { Glyph = f.Glyph } };
            item.Click += async (_, _) => await MoveTo(f);
            move.Items.Add(item);
        }
        if (move.Items.Count > 0) { menu.Items.Add(move); }
        Add(menu.Items, "Archivia", "", "mail.archive");
        Add(menu.Items, "Elimina", "", "mail.delete");
        menu.Items.Add(new MenuFlyoutSeparator());
        Add(menu.Items, "Aggiungi il mittente alle persone", "\uE8FA", "contact.fromMessage");
        var junk = new MenuFlyoutSubItem { Text = "Posta indesiderata", Icon = new FontIcon { Glyph = "\uE7BA" } };
        Add(junk.Items, "Segnala come posta indesiderata", "\uE7BA", "mail.junk");
        Add(junk.Items, "Non è posta indesiderata", "\uE73E", "mail.notJunk");
        Add(junk.Items, "Blocca il mittente", "\uE8F8", "junk.blockSender");
        Add(junk.Items, "Non bloccare mai il mittente", "", "junk.neverBlockSender");
        Add(junk.Items, "Non bloccare mai il dominio del mittente", "", "junk.neverBlockDomain");
        menu.Items.Add(junk);
        AddMessageActions(menu, row);
        AddOutboxActions(menu, row);
        var pdf = new MenuFlyoutItem { Text = "Salva come PDF / stampa…", Icon = new FontIcon { Glyph = "\uE749" } };
        pdf.Click += async (_, _) => await SaveMessagePdf();
        menu.Items.Add(pdf);
        ShowMenu(menu, MessageList, args);
    }

    private void FolderList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (ItemUnder<FolderItem>(args) is not { } f) { return; }
        var menu = new MenuFlyout();
        if (f.Account == FavoritesId)
        {
            FavoritesMenu(menu, f);
            ShowMenu(menu, FolderList, args);
            return;
        }
        MenuFlyoutItem Item(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
            return i;
        }
        if (f.IsHeader)
        {
            Item("Invia/ricevi", "", () => Run("mail.sync", new JsonObject { ["account"] = f.Account }));
            Item("Nuova cartella", "", () => NewFolder(f.Account, null));
            Item("Rinomina account", "\uE8AC", () => RenameAccount(f));
            AddAccountActions(menu, f);
            if (_favorites?["show"]?.GetValue<bool>() == false) { Item("Mostra i Preferiti", "\uE734", () => Run("view.favorites", new JsonObject { ["on"] = true })); }
            menu.Items.Add(new MenuFlyoutSeparator());
            Item("Rimuovi account", "", () => RemoveAccount(f));
        }
        else
        {
            Item("Nuova sottocartella", "", () => NewFolder(f.Account, f.Path));
            var special = f.Role is not ("" or "other");
            Item("Rinomina", "", () => RenameFolder(f)).IsEnabled = !special;
            Item("Elimina cartella", "", () => DeleteFolder(f)).IsEnabled = !special;
            menu.Items.Add(new MenuFlyoutSeparator());
            Item("Segna tutti come letti", "", () => Run("mail.markAllRead", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path }));
            Item("Pulisci cartella", "", () => CleanUp(f));
            AddFolderActions(menu, f);
            Item("Aggiorna cartella", "", () => Run("folder.open", new JsonObject { ["account"] = f.Account, ["folder"] = f.Path }));
        }
        ShowMenu(menu, FolderList, args);
    }

    // ---- The ribbon's two sizes ----

    /// <summary>The layout the ribbon is drawn in: null until the first state.</summary>
    private bool? _classicRibbon;

    private async void RibbonLayout_Click(object sender, RoutedEventArgs e)
    {
        await Run("view.classicRibbon", new JsonObject { ["on"] = !(_classicRibbon ?? SettingOn("classicRibbon")) });
    }

    /// <summary>The ribbon as the settings say: extended (large buttons over their group's
    /// name) or compact (one row of small buttons, the names left out).</summary>
    private void ShowRibbonLayout()
    {
        var classic = SettingOn("classicRibbon");
        if (_classicRibbon == classic) { return; }
        _classicRibbon = classic;
        RibbonPanel.Height = classic ? 104 : 48;
        RibbonPanel.Padding = classic ? new Thickness(4, 6, 4, 4) : new Thickness(4, 4, 4, 4);
        ToolTipService.SetToolTip(RibbonLayoutButton, classic ? "Barra compatta" : "Barra estesa");
        RibbonLayoutIcon.Glyph = classic ? "\uE70E" : "\uE70D";
        foreach (var panel in new[] { RibbonHome, RibbonSync, RibbonFolder, RibbonView, RibbonAccount })
        {
            Relayout(panel, classic);
        }
        RelayoutModuleRibbons(classic);
    }

    /// <summary>One ribbon tab's buttons laid out for the size chosen.</summary>
    private static void Relayout(Panel tab, bool classic)
    {
        foreach (var group in tab.Children.OfType<Grid>())
        {
            foreach (var child in group.Children)
            {
                switch (child)
                {
                    // The group's name: shown only in the extended ribbon.
                    case TextBlock name:
                        name.Visibility = classic ? Visibility.Visible : Visibility.Collapsed;
                        break;
                    case StackPanel buttons:
                        buttons.VerticalAlignment = classic ? VerticalAlignment.Stretch : VerticalAlignment.Center;
                        foreach (var b in buttons.Children)
                        {
                            switch (b)
                            {
                                // Small buttons stacked in the extended ribbon, side by side in the compact one.
                                case StackPanel stack:
                                    stack.Orientation = classic ? Orientation.Vertical : Orientation.Horizontal;
                                    // Their names hidden in a compact ribbon that wants it (Documenti's):
                                    // the icons alone, each named in its tooltip.
                                    if (tab.Tag is "icons" or "iconsAll")
                                    {
                                        foreach (var small in stack.Children.OfType<ButtonBase>())
                                        {
                                            if (small.Content is not StackPanel smallFace) { continue; }
                                            foreach (var t in smallFace.Children.OfType<TextBlock>()) { t.Visibility = classic ? Visibility.Visible : Visibility.Collapsed; }
                                        }
                                    }
                                    break;
                                // A button with its icon alone (Elimina, Archivia): smaller in the compact ribbon.
                                case ButtonBase { Content: FontIcon alone }:
                                    alone.FontSize = classic ? 24 : 16;
                                    break;
                                case ButtonBase { Content: StackPanel face } button:
                                    face.Orientation = classic ? Orientation.Vertical : Orientation.Horizontal;
                                    face.Spacing = classic ? 4 : 8;
                                    // The little arrow of a button that opens a menu keeps its size.
                                    foreach (var icon in face.Children.OfType<FontIcon>().Where(i => i.Tag as string != "chevron")) { icon.FontSize = classic ? 24 : 16; }
                                    foreach (var text in face.Children.OfType<TextBlock>())
                                    {
                                        // Names only the extended ribbon shows (Elimina, Archivia…): compact, the icon alone, as before.
                                        if (text.Tag is "classicOnly") { text.Visibility = classic ? Visibility.Visible : Visibility.Collapsed; }
                                        // A name kept on one line, cut with … (Letto / non letto).
                                        if (text.Tag is "oneLine")
                                        {
                                            text.VerticalAlignment = VerticalAlignment.Center;
                                            continue;
                                        }
                                        text.MaxLines = classic ? 2 : 1;
                                        text.TextWrapping = classic ? TextWrapping.WrapWholeWords : TextWrapping.NoWrap;
                                        text.VerticalAlignment = VerticalAlignment.Center;
                                    }
                                    button.MaxWidth = classic ? 104 : double.PositiveInfinity;
                                    // Calendario's: icon and name in the middle of the extended ribbon's height.
                                    if (tab.Tag is "iconsAll") { button.VerticalContentAlignment = classic ? VerticalAlignment.Center : VerticalAlignment.Top; }
                                    button.VerticalAlignment = classic ? VerticalAlignment.Stretch : VerticalAlignment.Center;
                                    button.Height = classic ? double.NaN : 32;
                                    break;
                            }
                        }
                        break;
                }
            }
            group.RowSpacing = classic ? 2 : 0;
        }
        foreach (var divider in tab.Children.OfType<Microsoft.UI.Xaml.Shapes.Rectangle>())
        {
            divider.Margin = classic ? new Thickness(0, 4, 0, 4) : new Thickness(0, 8, 0, 8);
        }
    }

    // ---- Conversations ----

    private async void Conversations_Click(object sender, RoutedEventArgs e)
    {
        var on = !SettingOn("conversations");
        await Run("view.conversations", new JsonObject { ["on"] = on });
        Say(on ? "Messaggi raggruppati per conversazione." : "Messaggi mostrati uno per uno.", false);
    }

    private async void Groups_Click(object sender, RoutedEventArgs e)
    {
        await Run("view.groups", new JsonObject { ["on"] = !SettingOn("groups") });
    }

    /// <summary>The other messages of the open message's conversation, above it: each opens with a click.</summary>
    private void ShowThread(JsonArray? thread)
    {
        var rows = thread?.OfType<JsonNode>().ToList() ?? new List<JsonNode>();
        var keys = string.Join("|", rows.Select(r => r["key"]?.GetValue<string>()));
        if ((string?)ThreadList.Tag == keys) { return; }
        ThreadList.Tag = keys;
        ThreadList.Children.Clear();
        ThreadBox.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (rows.Count == 0) { return; }
        ThreadTitle.Text = rows.Count == 1 ? "Nella conversazione c'è un altro messaggio" : $"Nella conversazione ci sono altri {rows.Count} messaggi";
        foreach (var r in rows)
        {
            var key = r["key"]?.GetValue<string>() ?? "";
            var unread = r["unread"]?.GetValue<bool>() ?? false;
            var face = new Grid { ColumnSpacing = 12 };
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var who = new StackPanel();
            who.Children.Add(new TextBlock
            {
                Text = r["from"]?.GetValue<string>() ?? "",
                FontWeight = unread ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            who.Children.Add(new TextBlock
            {
                Text = r["preview"]?.GetValue<string>() ?? "",
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1,
            });
            face.Children.Add(who);
            var when = new TextBlock { Text = r["when"]?.GetValue<string>() ?? "", Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] };
            Grid.SetColumn(when, 1);
            face.Children.Add(when);
            var b = new Button
            {
                Content = face,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 6, 8, 6),
            };
            b.Click += async (_, _) => await Run("list.open", new JsonObject { ["key"] = key });
            ThreadList.Children.Add(b);
        }
    }

    /// <summary>The open message saved as a PDF and opened, to print it from the PDF reader.</summary>
    private async Task SaveMessagePdf()
    {
        var subject = ReadSubject.Text is { Length: > 0 } t ? t : "Messaggio";
        var path = await PickSave(subject, "PDF", ".pdf");
        if (path is null) { return; }
        await Run("message.exportPdf", new JsonObject { ["path"] = path });
        await OpenFile(path);
    }

    /// <summary>An account's name as the folder pane shows it: kept in the window's own file,
    /// the address when left empty. The account itself and its sender's name don't change.</summary>
    private void SaveAccountName(FolderItem f, string name)
    {
        name = name.Trim();
        if (name.Length > 0) { _look.AccountLabels[f.Account] = name; } else { _look.AccountLabels.Remove(f.Account); }
        _look.Save();
        f.Label = name;
    }

    /// <summary>Rinomina account from the folder pane: a small box under the account's name.</summary>
    private Task RenameAccount(FolderItem f)
    {
        var box = new TextBox { Header = "Nome dell'account", Text = _look.AccountLabels.GetValueOrDefault(f.Account, ""), PlaceholderText = f.Name, Width = 300 };
        var save = new Button { Content = "Rinomina", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"] };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(box);
        panel.Children.Add(new TextBlock { Text = "Lascialo vuoto per vedere l'indirizzo email.", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.8 });
        panel.Children.Add(save);
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.Bottom };
        save.Click += (_, _) => { SaveAccountName(f, box.Text); flyout.Hide(); };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter) { return; }
            SaveAccountName(f, box.Text);
            flyout.Hide();
            e.Handled = true;
        };
        flyout.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        var at = FolderList.ContainerFromItem(f) as FrameworkElement ?? FolderList;
        flyout.ShowAt(at);
        return Task.CompletedTask;
    }
}
