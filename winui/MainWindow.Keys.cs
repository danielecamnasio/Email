using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Email;

/// <summary>The keyboard shortcuts that work anywhere in the window, whichever ribbon tab is
/// shown. Those of the message list alone (Canc, Backspace, Ins, Ctrl+Q, Ctrl+U, Ctrl+Z) are in
/// its own key handler, so they never reach a field being typed in.</summary>
public sealed partial class MainWindow
{
    /// <summary>Every shortcut, as the Help lists them: keys and what they do.</summary>
    public static readonly (string Keys, string What)[] Shortcuts =
    [
        ("Ctrl+N", "Nuovo messaggio"),
        ("Ctrl+R", "Rispondi"),
        ("Ctrl+Maiusc+R", "Rispondi a tutti"),
        ("Ctrl+F", "Inoltra"),
        ("Canc", "Elimina"),
        ("Backspace", "Archivia"),
        ("Ctrl+Maiusc+V", "Sposta in un'altra cartella"),
        ("Ctrl+Q", "Segna come letto"),
        ("Ctrl+U", "Segna come da leggere"),
        ("Ins", "Contrassegna"),
        ("Ctrl+Z", "Annulla"),
        ("Ctrl+. / Ctrl+,", "Messaggio successivo / precedente"),
        ("Ctrl+E", "Cerca"),
        ("Ctrl+Maiusc+I", "Vai alla Posta in arrivo"),
        ("Ctrl+Maiusc+E", "Nuova cartella"),
        ("F9", "Invia/ricevi"),
        ("Ctrl+Invio", "Invia il messaggio che stai scrivendo"),
        ("F1", "Elenco delle scorciatoie"),
    ];

    private void AddShortcuts()
    {
        if (Content is not UIElement root) { return; }
        root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        void Add(VirtualKey key, VirtualKeyModifiers mods, Func<Task> act)
        {
            var a = new KeyboardAccelerator { Key = key, Modifiers = mods };
            a.Invoked += async (_, e) =>
            {
                e.Handled = true;
                await act();
            };
            root.KeyboardAccelerators.Add(a);
        }
        const VirtualKeyModifiers C = VirtualKeyModifiers.Control;
        const VirtualKeyModifiers CS = VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift;
        Add(VirtualKey.N, C, () => Run("mail.new"));
        Add(VirtualKey.R, C, () => Run("mail.reply"));
        Add(VirtualKey.R, CS, () => Run("mail.replyAll"));
        Add(VirtualKey.F, C, () => Run("mail.forward"));
        Add(VirtualKey.V, CS, () =>
        {
            MoveButton.Flyout?.ShowAt(MoveButton, new FlyoutShowOptions { Placement = FlyoutPlacementMode.Bottom });
            return Task.CompletedTask;
        });
        Add((VirtualKey)190, C, () => Run("list.next"));
        Add((VirtualKey)188, C, () => Run("list.prev"));
        Add(VirtualKey.E, C, () =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            return Task.CompletedTask;
        });
        Add(VirtualKey.I, CS, GoToInbox);
        Add(VirtualKey.E, CS, () => OpenFolder() is { } f ? NewFolder(f.Account, f.Path) : Task.CompletedTask);
        Add(VirtualKey.F9, VirtualKeyModifiers.None, () => Run("mail.sync"));
        Add(VirtualKey.F1, VirtualKeyModifiers.None, ShowShortcuts);
    }

    private async Task GoToInbox()
    {
        var account = (FolderList.SelectedItem as Views.FolderItem)?.Account;
        var inbox = Folders.FirstOrDefault(f => f.Role == "inbox" && (account is null || f.Account == account))
            ?? Folders.FirstOrDefault(f => f.Role == "inbox");
        if (inbox is not null) { await Run("folder.open", new JsonObject { ["account"] = inbox.Account, ["folder"] = inbox.Path }); }
    }

    private async Task ShowShortcuts()
    {
        var grid = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 24, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new Microsoft.UI.Xaml.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < Shortcuts.Length; i++)
        {
            grid.RowDefinitions.Add(new Microsoft.UI.Xaml.Controls.RowDefinition { Height = GridLength.Auto });
            var k = new Microsoft.UI.Xaml.Controls.TextBlock { Text = Shortcuts[i].Keys, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            var w = new Microsoft.UI.Xaml.Controls.TextBlock { Text = Shortcuts[i].What };
            Microsoft.UI.Xaml.Controls.Grid.SetRow(k, i);
            Microsoft.UI.Xaml.Controls.Grid.SetRow(w, i);
            Microsoft.UI.Xaml.Controls.Grid.SetColumn(w, 1);
            grid.Children.Add(k);
            grid.Children.Add(w);
        }
        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
        {
            Title = "Scorciatoie da tastiera",
            Content = new Microsoft.UI.Xaml.Controls.ScrollViewer { Content = grid, MaxHeight = 480 },
            CloseButtonText = "Chiudi",
            XamlRoot = Content.XamlRoot,
            RequestedTheme = DialogTheme,
        };
        await dialog.ShowAsync();
    }
}
