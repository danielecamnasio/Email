using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Reminders: of events (and what else the engine keeps reminders for) when their time
/// comes. Looked at each minute; a new one is told by a notification, and, with the window in
/// front, in the Promemoria window: each dismissed or snoozed, or all of them dismissed.</summary>
public sealed partial class MainWindow
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _reminderTimer;
    private readonly HashSet<string> _remindersTold = new();
    private bool _remindersOpen, _windowActive;

    private void BuildReminders()
    {
        _reminderTimer = _ui.CreateTimer();
        _reminderTimer.Interval = TimeSpan.FromMinutes(1);
        _reminderTimer.IsRepeating = true;
        _reminderTimer.Tick += async (_, _) => await CheckReminders();
        _reminderTimer.Start();
        Activated += (_, e) => _windowActive = e.WindowActivationState != WindowActivationState.Deactivated;
    }

    private async Task<JsonArray> DueReminders()
    {
        if (_host is null) { return new JsonArray(); }
        try
        {
            return (await _host.Run("reminders.list"))?.AsArray() ?? new JsonArray();
        }
        catch (EngineException)
        {
            return new JsonArray();
        }
    }

    private async Task CheckReminders()
    {
        var due = await DueReminders();
        var fresh = due.Where(r => r?["key"]?.GetValue<string>() is { } k && !_remindersTold.Contains(k)).ToList();
        if (fresh.Count == 0) { return; }
        foreach (var r in fresh) { _remindersTold.Add(r!["key"]!.GetValue<string>()); }
        if (_windowActive && AppWindow.IsVisible)
        {
            await ShowReminders();
            return;
        }
        try
        {
            var first = fresh[0]!;
            var b = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                .AddArgument("reminders", "1")
                .AddText(fresh.Count == 1 ? first["summary"]?.GetValue<string>() ?? "Promemoria" : $"{fresh.Count} promemoria")
                .AddText(fresh.Count == 1 ? When(first) : string.Join(", ", fresh.Select(r => r?["summary"]?.GetValue<string>()).Take(3)));
            b.SetAudioEvent(Microsoft.Windows.AppNotifications.Builder.AppNotificationSoundEvent.Reminder);
            Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(b.BuildNotification());
        }
        catch (Exception)
        {
            // No notifications here: the Promemoria window opens when Email comes in front.
        }
    }

    /// <summary>When a reminder's event is: its day and time, and how soon.</summary>
    private static string When(JsonNode r)
    {
        var start = DateTimeOffset.FromUnixTimeSeconds(r["start"]?.GetValue<long>() ?? 0).ToLocalTime();
        var allDay = r["allDay"]?.GetValue<bool>() ?? false;
        var minutes = (int)Math.Round((start - DateTimeOffset.Now).TotalMinutes);
        var soon = minutes switch
        {
            > 1440 => "",
            > 60 => $" · tra {minutes / 60} ore",
            > 1 => $" · tra {minutes} minuti",
            >= -1 => " · adesso",
            _ => " · già iniziato",
        };
        var day = start.Date == DateTime.Today ? "oggi" : start.Date == DateTime.Today.AddDays(1) ? "domani" : start.ToString("dddd d MMMM", It);
        var text = allDay ? $"{day}, tutto il giorno" : $"{day} alle {start:HH:mm}{soon}";
        if (r["location"]?.GetValue<string>() is { Length: > 0 } where) { text += " · " + where; }
        return text;
    }

    /// <summary>The Promemoria window: every reminder due now.</summary>
    public async Task ShowReminders()
    {
        if (_remindersOpen || _host is null) { return; }
        var due = await DueReminders();
        if (due.Count == 0) { Say("Nessun promemoria adesso.", false); return; }
        _remindersOpen = true;
        var list = new StackPanel { Spacing = 8, MinWidth = 480 };
        ContentDialog? dialog = null;
        void Fill(JsonArray items)
        {
            list.Children.Clear();
            foreach (var r in items)
            {
                if (r is null) { continue; }
                var key = r["key"]?.GetValue<string>() ?? "";
                var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(12), CornerRadius = new CornerRadius(8), Background = Res("CardBackgroundFillColorDefaultBrush") };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var words = new StackPanel { Spacing = 2 };
                words.Children.Add(new TextBlock { Text = r["summary"]?.GetValue<string>() ?? "", Style = TextStyle("BodyStrongTextBlockStyle"), TextWrapping = TextWrapping.Wrap });
                words.Children.Add(new TextBlock { Text = When(r), Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.8, TextWrapping = TextWrapping.Wrap });
                row.Children.Add(words);
                var later = new MenuFlyout();
                foreach (var (minutes, label) in new[] { (5, "Tra 5 minuti"), (10, "Tra 10 minuti"), (15, "Tra 15 minuti"), (30, "Tra 30 minuti"), (60, "Tra 1 ora"), (240, "Tra 4 ore"), (1440, "Domani") })
                {
                    var item = new MenuFlyoutItem { Text = label };
                    item.Click += async (_, _) => await Act("reminders.snooze", new JsonObject { ["key"] = key, ["minutes"] = minutes });
                    later.Items.Add(item);
                }
                var atStart = new MenuFlyoutItem { Text = "All'inizio" };
                atStart.Click += async (_, _) => await Act("reminders.snooze", new JsonObject { ["key"] = key, ["beforeStart"] = 0 });
                later.Items.Add(atStart);
                var snooze = new DropDownButton { Content = "Posticipa", Flyout = later, VerticalAlignment = VerticalAlignment.Center };
                var dismiss = new Button { Content = "Ignora", VerticalAlignment = VerticalAlignment.Center };
                dismiss.Click += async (_, _) => await Act("reminders.dismiss", new JsonObject { ["key"] = key });
                Grid.SetColumn(snooze, 1);
                Grid.SetColumn(dismiss, 2);
                row.Children.Add(snooze);
                row.Children.Add(dismiss);
                list.Children.Add(row);
            }
        }
        async Task Act(string command, JsonObject args)
        {
            try
            {
                await _host!.Run(command, args);
            }
            catch (EngineException e)
            {
                Say(e.Message, true);
            }
            var left = await DueReminders();
            if (left.Count == 0) { dialog?.Hide(); } else { Fill(left); }
        }
        Fill(due);
        dialog = new ContentDialog
        {
            Title = "Promemoria",
            Content = new ScrollViewer { Content = list, MaxHeight = 480 },
            PrimaryButtonText = "Ignora tutti",
            CloseButtonText = "Chiudi",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        try
        {
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                await _host.Run("reminders.dismiss", new JsonObject());
            }
        }
        catch (Exception)
        {
            // Another dialog was open: the reminders wait for the next look.
            foreach (var r in due) { if (r?["key"]?.GetValue<string>() is { } k) { _remindersTold.Remove(k); } }
        }
        finally
        {
            _remindersOpen = false;
        }
    }
}
