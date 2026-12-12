using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppNotifications.Builder;

namespace Email;

/// <summary>New-mail notifications: on or off, with a sound or not, and for each account its
/// own sound or none; and the notification area (Settings › Generale).</summary>
public sealed partial class MainWindow
{
    private static readonly (string Code, string Label)[] Sounds =
    [
        ("default", "Quello di Windows"),
        ("mail", "Posta"),
        ("reminder", "Promemoria"),
        ("sms", "Messaggio"),
        ("none", "Nessun suono"),
    ];

    /// <summary>Whether an account's new mail is notified.</summary>
    private bool Notifies(string account) => !_look.QuietAccounts.Contains(account);

    /// <summary>The sound of a notification for <paramref name="account"/>'s mail.</summary>
    private void SoundOf(AppNotificationBuilder b, string account)
    {
        if (!SettingOn("notifySound"))
        {
            b.MuteAudio();
            return;
        }
        switch (_look.AccountSounds.GetValueOrDefault(account, "default"))
        {
            case "none": b.MuteAudio(); break;
            case "mail": b.SetAudioEvent(AppNotificationSoundEvent.Mail); break;
            case "reminder": b.SetAudioEvent(AppNotificationSoundEvent.Reminder); break;
            case "sms": b.SetAudioEvent(AppNotificationSoundEvent.SMS); break;
            default: break;
        }
    }

    /// <summary>Settings › Generale › Notifiche.</summary>
    private FrameworkElement NotificationsPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(EngineSwitch("Mostra una notifica quando arriva posta", "notify", "view.notifications"));
        panel.Children.Add(EngineSwitch("Suona quando arriva posta", "notifySound", "view.notifySound"));
        panel.Children.Add(EngineSwitch("Notifica anche la posta della scheda Altra", "notifyOther", "view.notifyOther"));
        panel.Children.Add(Heading("Per ogni account"));
        panel.Children.Add(Note("Scegli quali account ti avvisano e con quale suono. I suoni sono quelli di Windows: si cambiano in Impostazioni di Windows › Sistema › Audio."));
        var accounts = Folders.Where(f => f.IsHeader && f.Account != FavoritesId).ToList();
        if (accounts.Count == 0) { panel.Children.Add(Note("Nessun account.")); }
        foreach (var a in accounts)
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = a.Label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var on = new ToggleSwitch { IsOn = Notifies(a.Account), OnContent = "Avvisa", OffContent = "Non avvisare", MinWidth = 0 };
            var sound = new ComboBox { MinWidth = 180, IsEnabled = on.IsOn };
            foreach (var (code, label) in Sounds) { sound.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
            var chosen = _look.AccountSounds.GetValueOrDefault(a.Account, "default");
            sound.SelectedItem = sound.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == chosen) ?? sound.Items[0];
            on.Toggled += (_, _) =>
            {
                _look.QuietAccounts.Remove(a.Account);
                if (!on.IsOn) { _look.QuietAccounts.Add(a.Account); }
                _look.Save();
                sound.IsEnabled = on.IsOn;
            };
            sound.SelectionChanged += (_, _) =>
            {
                if (sound.SelectedItem is not ComboBoxItem { Tag: string code }) { return; }
                _look.AccountSounds[a.Account] = code;
                _look.Save();
                // Heard at once, as it will be.
                TrySound(a.Account);
            };
            Grid.SetColumn(on, 1);
            Grid.SetColumn(sound, 2);
            row.Children.Add(on);
            row.Children.Add(sound);
            panel.Children.Add(row);
        }
        return panel;
    }

    /// <summary>A notification to hear an account's sound.</summary>
    private void TrySound(string account)
    {
        try
        {
            var b = new AppNotificationBuilder().AddText("Prova del suono").AddText("Così suonerà la posta nuova di questo account.");
            SoundOf(b, account);
            Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(b.BuildNotification());
        }
        catch (Exception)
        {
            // No notifications on this system.
        }
    }

    /// <summary>Settings › Generale › Area di notifica.</summary>
    private FrameworkElement TrayPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Note("L'icona di Email accanto all'orologio: un clic riapre la finestra, il tasto destro offre Nuovo messaggio ed Esci."));
        panel.Children.Add(EngineSwitch("Chiudendo la finestra, Email resta aperta nell'area di notifica", "closeToTray", "view.closeToTray"));
        panel.Children.Add(EngineSwitch("Avvia Email già nell'area di notifica", "startInTray", "view.startInTray"));
        panel.Children.Add(EngineSwitch("Mostra quanti messaggi sono da leggere sull'icona", "trayUnread", "view.trayUnread"));
        return panel;
    }
}
