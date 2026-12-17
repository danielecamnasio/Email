using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>
/// Settings › Drive › Esplora file: which Nextcloud account File Explorer shows as "Drive" (one
/// at a time), and its folder. The host registers it with Windows and keeps it in step
/// (apps/mailcraft-host/src/drive/explorer.rs).
/// </summary>
public sealed partial class MainWindow
{
    private async Task<FrameworkElement> DriveExplorerPage()
    {
        await LoadDriveAccounts();
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Note("Drive compare nel riquadro a sinistra di Esplora file, come OneDrive: le cartelle e i file del tuo Nextcloud ci sono subito, senza occupare spazio, e un file si scarica quando lo apri. Quello che crei, modifichi, rinomini o elimini lì va su Nextcloud. Deskloft deve essere in esecuzione, anche solo nell'area di notifica."));
        if (_host is null || _driveAccounts.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Aggiungi prima un account Nextcloud in Drive › Account Nextcloud.", Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            return panel;
        }
        JsonNode? state = null;
        try { state = await _host.Drive("drive.explorer"); }
        catch (EngineException) { }
        var linked = state?["account"]?.GetValue<string>();

        var box = new ComboBox { Header = "Account mostrato in Esplora file", MinWidth = 320 };
        box.Items.Add(new ComboBoxItem { Content = "Nessuno", Tag = "" });
        foreach (var a in _driveAccounts)
        {
            var id = a?["id"]?.GetValue<string>() ?? "";
            box.Items.Add(new ComboBoxItem { Content = a?["name"]?.GetValue<string>() ?? id, Tag = id });
        }
        box.SelectedIndex = Math.Max(0, box.Items.OfType<ComboBoxItem>().ToList().FindIndex(i => (string)i.Tag == (linked ?? "")));
        panel.Children.Add(box);

        var withWindows = new ToggleSwitch { Header = "Avvia Drive quando entri in Windows", IsOn = DriveService.StartsWithWindows(), OnContent = "Sì, solo Drive con la sua icona vicino all'orologio", OffContent = "No" };
        withWindows.Toggled += (_, _) =>
        {
            try { DriveService.SetStartsWithWindows(withWindows.IsOn); }
            catch (Exception) { Say("Windows non ha permesso di cambiare l'avvio automatico.", true); }
        };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Res("SystemFillColorCriticalBrush"), Visibility = Visibility.Collapsed };
        var open = new Button { Content = "Apri in Esplora file" };
        var busy = new ProgressRing { IsActive = false, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
        string? folder = null;
        void Show(JsonNode? s)
        {
            var on = s?["linked"]?.GetValue<bool>() ?? false;
            folder = s?["folder"]?.GetValue<string>();
            var wanted = s?["account"]?.GetValue<string>();
            var why = s?["error"]?.GetValue<string>();
            status.Text = on ? $"I file sono nella cartella {folder}." : wanted is { Length: > 0 } ? (why is { Length: > 0 } ? "Non collegato." : "Collegamento in corso…") : "Drive non compare in Esplora file.";
            error.Text = why ?? "";
            error.Visibility = why is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            open.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        Show(state);
        open.Click += (_, _) =>
        {
            if (folder is { Length: > 0 }) { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true }); }
        };
        var ready = false;
        box.SelectionChanged += async (_, _) =>
        {
            if (!ready || box.SelectedItem is not ComboBoxItem { Tag: string id } || _host is null) { return; }
            box.IsEnabled = false;
            busy.IsActive = true;
            error.Visibility = Visibility.Collapsed;
            try
            {
                var s = id.Length == 0
                    ? await _host.Drive("drive.explorerUnlink")
                    : await _host.Drive("drive.explorerLink", new JsonObject { ["account"] = id });
                Show(s);
                if (id.Length > 0 && !DriveService.StartsWithWindows())
                {
                    // Drive at sign-in by default, as other cloud folders are.
                    try { DriveService.SetStartsWithWindows(true); withWindows.IsOn = true; } catch (Exception) { }
                }
                if (id.Length == 0 && DriveService.StartsWithWindows())
                {
                    try { DriveService.SetStartsWithWindows(false); withWindows.IsOn = false; } catch (Exception) { }
                }
                App.DriveChoiceChanged();
                // Linked by Drive's own run: its answer comes in a few seconds.
                for (var i = 0; i < 20 && id.Length > 0; i++)
                {
                    await Task.Delay(1000);
                    s = await _host.Drive("drive.explorer");
                    if ((s?["linked"]?.GetValue<bool>() ?? false) || s?["error"]?.GetValue<string>() is { Length: > 0 }) { break; }
                }
                Show(s);
            }
            catch (EngineException e)
            {
                error.Text = e.Message;
                error.Visibility = Visibility.Visible;
            }
            busy.IsActive = false;
            box.IsEnabled = true;
        };
        ready = true;
        panel.Children.Add(busy);
        panel.Children.Add(status);
        panel.Children.Add(error);
        panel.Children.Add(open);
        panel.Children.Add(withWindows);
        panel.Children.Add(Note("All'avvio di Windows parte solo Drive, senza la finestra di Deskloft: Deskloft si apre dall'icona di Drive vicino all'orologio. Chiudendo Deskloft, Drive resta attivo finché non scegli Esci dalla sua icona."));
        panel.Children.Add(Note("Se scegli un altro account, o Nessuno, i file solo elencati spariscono dalla cartella; quelli già scaricati restano lì come file normali."));
        return panel;
    }
}
