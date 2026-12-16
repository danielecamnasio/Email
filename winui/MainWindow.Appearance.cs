using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>How the window reads: the text's size, the folder pane's density, every other message
/// shaded; what opens at the start, starting with Windows, the keyboard shortcuts, and where the
/// newest build is.</summary>
public sealed partial class MainWindow
{
    private void BuildAppearance()
    {
        // The title bar's logo: white letters on the dark theme, dark ones on the light.
        void Logo() => TitleLogo.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new System.Uri(
            TitleLogo.ActualTheme == ElementTheme.Dark ? "ms-appx:///Assets/TitleLogoDark.png" : "ms-appx:///Assets/TitleLogoLight.png"));
        TitleLogo.Loaded += (_, _) => Logo();
        TitleLogo.ActualThemeChanged += (_, _) => Logo();
        FolderList.ContainerContentChanging += (_, e) =>
        {
            if (e.ItemContainer is not ListViewItem item) { return; }
            var density = _settings?["folderDensity"]?.GetValue<string>() ?? "spacious";
            item.MinHeight = density switch { "compact" => 26, "medium" => 32, _ => 40 };
            item.Padding = density switch { "compact" => new Thickness(12, 0, 8, 0), "medium" => new Thickness(12, 2, 8, 2), _ => new Thickness(12, 4, 8, 4) };
        };
        MessageList.ContainerContentChanging += (_, e) =>
        {
            if (e.ItemContainer is not ListViewItem item) { return; }
            item.Background = SettingOn("striped") && e.ItemIndex % 2 == 1 ? Res("SubtleFillColorSecondaryBrush") : null;
        };
    }

    /// <summary>The text size chosen, on the message read and the one written.</summary>
    private void ApplyTextSize()
    {
        var percent = _settings?["textSize"]?.GetValue<int>() ?? 100;
        if (percent < 80 || percent > 200) { percent = 100; }
        ReadBody.FontSize = 14 * percent / 100.0;
        ComposeBody.FontSize = 14 * percent / 100.0;
    }

    /// <summary>Settings › Generale › Testo ed elenchi.</summary>
    private FrameworkElement TextPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        var size = new ComboBox { Header = "Dimensione del testo dei messaggi", MinWidth = 200 };
        foreach (var p in new[] { 80, 90, 100, 110, 125, 150, 175, 200 }) { size.Items.Add(new ComboBoxItem { Content = $"{p}%", Tag = p }); }
        var current = _settings?["textSize"]?.GetValue<int>() ?? 100;
        size.SelectedItem = size.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == current) ?? size.Items[2];
        size.SelectionChanged += async (_, _) =>
        {
            if (size.SelectedItem is not ComboBoxItem { Tag: int p }) { return; }
            await Run("view.textSize", new JsonObject { ["percent"] = p });
            ApplyTextSize();
        };
        panel.Children.Add(size);
        var density = new ComboBox { Header = "Spazio tra le cartelle", MinWidth = 200 };
        foreach (var (code, label) in new[] { ("spacious", "Ampio"), ("medium", "Medio"), ("compact", "Compatto") }) { density.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
        var currentDensity = _settings?["folderDensity"]?.GetValue<string>() ?? "spacious";
        density.SelectedItem = density.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == currentDensity) ?? density.Items[0];
        density.SelectionChanged += async (_, _) =>
        {
            if (density.SelectedItem is not ComboBoxItem { Tag: string code }) { return; }
            await Run("view.folderDensity", new JsonObject { ["value"] = code });
            // The rows drawn again in their new size.
            var items = FolderList.ItemsSource;
            FolderList.ItemsSource = null;
            FolderList.ItemsSource = items;
        };
        panel.Children.Add(density);
        var striped = EngineSwitch("Ombreggia un messaggio sì e uno no nell'elenco", "striped", "view.stripedList");
        striped.Toggled += (_, _) =>
        {
            var items = MessageList.ItemsSource;
            MessageList.ItemsSource = null;
            MessageList.ItemsSource = items;
        };
        panel.Children.Add(striped);
        return panel;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static bool StartsWithWindows()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("Email") is string;
    }

    private static void SetStartsWithWindows(bool on)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) { key.SetValue("Email", $"\"{Environment.ProcessPath}\""); }
        else { key.DeleteValue("Email", false); }
    }

    /// <summary>Settings › Generale › Avvio.</summary>
    private FrameworkElement StartPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        var withWindows = new ToggleSwitch { Header = "Avvia Email quando entri in Windows", IsOn = StartsWithWindows(), OnContent = "Sì", OffContent = "No" };
        withWindows.Toggled += (_, _) =>
        {
            try { SetStartsWithWindows(withWindows.IsOn); }
            catch (Exception) { Say("Windows non ha permesso di cambiare l'avvio automatico.", true); }
        };
        panel.Children.Add(withWindows);
        panel.Children.Add(Note("Con «Avvia Email già nell'area di notifica» (in Area di notifica) parte senza aprire la finestra."));
        var open = new ComboBox { Header = "All'avvio apri", MinWidth = 280 };
        foreach (var (code, label) in new[] { ("firstInbox", "La Posta in arrivo del primo account"), ("allInboxes", "Tutta la Posta in arrivo"), ("last", "La cartella aperta l'ultima volta") }) { open.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
        // Kept as {"open": "firstInbox" | "allInboxes" | "last" | "folder", …}.
        var current = _settings?["startIn"] is JsonObject chosen ? chosen["open"]?.GetValue<string>() ?? "firstInbox" : "firstInbox";
        open.SelectedItem = open.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? open.Items[0];
        open.SelectionChanged += async (_, _) => { if (open.SelectedItem is ComboBoxItem { Tag: string code }) { await Run("options.startIn", new JsonObject { ["open"] = code }); } };
        panel.Children.Add(open);
        panel.Children.Add(Heading("Aggiornamenti"));
        panel.Children.Add(Note("Le nuove versioni di Email sono le build su GitHub: lo zip Email-win-x64 dell'ultima build riuscita."));
        var updates = new Button { Content = "Apri le build su GitHub" };
        updates.Click += async (_, _) => await Windows.System.Launcher.LaunchUriAsync(new Uri("https://github.com/danielecamnasio/deskloft-win/actions/workflows/winui.yml"));
        panel.Children.Add(updates);
        return panel;
    }

    /// <summary>Settings › Generale › Scorciatoie da tastiera.</summary>
    private static FrameworkElement KeysPage()
    {
        var panel = new StackPanel { Spacing = 4 };
        foreach (var (keys, what) in new[]
        {
            ("Ctrl+N", "Nuovo messaggio"), ("Ctrl+R", "Rispondi"), ("Ctrl+Maiusc+R", "Rispondi a tutti"), ("Ctrl+F", "Inoltra"),
            ("Ctrl+Invio", "Invia (come scelto in Scrittura)"), ("Ctrl+B / Ctrl+I", "Grassetto / corsivo mentre scrivi"),
            ("Canc", "Elimina"), ("Backspace", "Archivia"), ("Ctrl+Maiusc+V", "Sposta in una cartella"), ("Ins", "Contrassegna"),
            ("Ctrl+Q / Ctrl+U", "Segna come letto / da leggere"), ("Ctrl+Z", "Annulla"), ("Ctrl+. / Ctrl+,", "Messaggio successivo / precedente"),
            ("Ctrl+E", "Cerca"), ("Ctrl+Maiusc+I", "Posta in arrivo"), ("Ctrl+Maiusc+E", "Nuova cartella"), ("F9", "Invia/ricevi"), ("F1", "Questo elenco"),
        })
        {
            var row = new Grid { ColumnSpacing = 16, Padding = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = keys, FontFamily = new FontFamily("Cascadia Mono, Consolas") });
            var w = new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(w, 1);
            row.Children.Add(w);
            panel.Children.Add(row);
        }
        return panel;
    }
}
