using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Writing's options (Settings › Posta › Scrittura), Ctrl+Enter, Undo send, and
/// signing and encrypting the message being written.</summary>
public sealed partial class MainWindow
{
    /// <summary>A message sent: while the engine holds it (Undo send), a notice offers to take it back.</summary>
    private void AfterSend(JsonNode? answer)
    {
        if (answer?["check"] is JsonArray { Count: > 0 }) { return; }
        var seconds = _settings?["undoSend"]?.GetValue<int>() ?? 0;
        if (seconds <= 0) { return; }
        SayWithAction($"Messaggio inviato tra {seconds} secondi.", "Annulla invio", async () =>
        {
            await Run("outbox.undoSend");
            Say("Invio annullato: il messaggio è di nuovo da scrivere.", false);
        });
    }

    /// <summary>Ctrl+Enter in the text: as Settings › Scrittura says (send, ask first, or nothing).</summary>
    private async Task CtrlEnter()
    {
        switch (_settings?["ctrlEnter"]?.GetValue<string>() ?? "ask")
        {
            case "nothing":
                return;
            case "send":
                await Send();
                return;
            default:
                if (await Confirm("Inviare il messaggio?", "Ctrl+Invio invia il messaggio. Puoi scegliere cosa fa in Impostazioni › Posta › Scrittura.", "Invia")) { await Send(); }
                return;
        }
    }

    /// <summary>Firma e cifra, in the bar over the text.</summary>
    private void AddSecurityTool()
    {
        var menu = new MenuFlyout();
        var sign = new ToggleMenuFlyoutItem { Text = "Firma digitalmente" };
        var encrypt = new ToggleMenuFlyoutItem { Text = "Cifra" };
        async Task Apply()
        {
            if (_host is null || _composeId is null) { return; }
            try
            {
                await _host.Run("compose.security", new JsonObject { ["sign"] = sign.IsChecked, ["encrypt"] = encrypt.IsChecked, ["scheme"] = "auto" });
            }
            catch (EngineException e)
            {
                Say(e.Message, true);
                sign.IsChecked = encrypt.IsChecked = false;
            }
        }
        sign.Click += async (_, _) => await Apply();
        encrypt.Click += async (_, _) => await Apply();
        var check = new MenuFlyoutItem { Text = "Si può cifrare per tutti?" };
        check.Click += async (_, _) =>
        {
            if (_host is null || _composeId is null) { return; }
            await SyncCompose();
            try
            {
                var answer = await _host.Run("compose.encryption");
                if (answer?["setUp"]?.GetValue<bool>() != true) { Say("Per cifrare serve prima un certificato S/MIME o una chiave OpenPGP: Impostazioni › Generale › Sicurezza.", false); }
                else if (answer["everyone"]?.GetValue<bool>() == true) { Say("Sì: tutti i destinatari possono ricevere un messaggio cifrato.", false); }
                else { Say("No: di alcuni destinatari non c'è un certificato o una chiave per cifrare.", false); }
            }
            catch (EngineException e)
            {
                Say(e.Message, true);
            }
        };
        menu.Items.Add(sign);
        menu.Items.Add(encrypt);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(check);
        var button = new DropDownButton { Content = new FontIcon { Glyph = "", FontSize = 14 }, Flyout = menu, Padding = new Thickness(8, 4, 8, 4), Background = null, BorderThickness = new Thickness(0) };
        ToolTipService.SetToolTip(button, "Firma e cifratura (S/MIME o OpenPGP, dalle chiavi in Impostazioni › Sicurezza)");
        FormatBar.Children.Add(button);
    }

    /// <summary>Settings › Posta › Scrittura.</summary>
    private FrameworkElement WritingPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(EngineSwitch("Scrivi i messaggi formattati (HTML)", "composeHtml", "options.composeHtml"));
        var font = new ComboBox { Header = "Carattere dei messaggi nuovi", MinWidth = 260 };
        font.Items.Add(new ComboBoxItem { Content = "Quello di Email", Tag = "" });
        foreach (var f in new[] { "Aptos", "Calibri", "Segoe UI", "Arial", "Verdana", "Tahoma", "Georgia", "Times New Roman", "Garamond", "Consolas" }) { font.Items.Add(new ComboBoxItem { Content = f, Tag = f }); }
        var currentFont = _settings?["composeFont"]?.GetValue<string>() ?? "";
        font.SelectedItem = font.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == currentFont) ?? font.Items[0];
        font.SelectionChanged += async (_, _) =>
        {
            if (font.SelectedItem is not ComboBoxItem { Tag: string f }) { return; }
            await Run("options.composeFont", new JsonObject { ["font"] = f.Length == 0 ? null : (JsonNode)f });
        };
        var size = new ComboBox { Header = "Dimensione", MinWidth = 120 };
        size.Items.Add(new ComboBoxItem { Content = "11 (normale)", Tag = 0 });
        foreach (var n in new[] { 8, 9, 10, 12, 14, 16, 18, 20, 24 }) { size.Items.Add(new ComboBoxItem { Content = n.ToString(It), Tag = n }); }
        var currentSize = _settings?["composeSize"]?.GetValue<int>() ?? 0;
        size.SelectedItem = size.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == currentSize) ?? size.Items[0];
        size.SelectionChanged += async (_, _) =>
        {
            if (size.SelectedItem is not ComboBoxItem { Tag: int n }) { return; }
            await Run("options.composeSize", new JsonObject { ["size"] = n == 0 ? null : (JsonNode)n });
        };
        var fonts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        fonts.Children.Add(font);
        fonts.Children.Add(size);
        panel.Children.Add(fonts);
        panel.Children.Add(EngineSwitch("Ricordami gli allegati che nomino ma non ho allegato", "attachmentReminder", "options.attachmentReminder"));

        var ctrl = new ComboBox { Header = "Ctrl+Invio nel testo", MinWidth = 260 };
        foreach (var (code, label) in new[] { ("ask", "Chiede se inviare"), ("send", "Invia subito"), ("nothing", "Non fa niente") }) { ctrl.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
        var currentCtrl = _settings?["ctrlEnter"]?.GetValue<string>() ?? "ask";
        ctrl.SelectedItem = ctrl.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == currentCtrl) ?? ctrl.Items[0];
        ctrl.SelectionChanged += async (_, _) =>
        {
            if (ctrl.SelectedItem is ComboBoxItem { Tag: string code }) { await Run("options.ctrlEnter", new JsonObject { ["does"] = code }); }
        };
        panel.Children.Add(ctrl);

        var undo = new NumberBox { Header = "Annulla invio: aspetta prima di inviare (secondi, 0 = subito)", Minimum = 0, Maximum = 60, Value = _settings?["undoSend"]?.GetValue<int>() ?? 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 };
        undo.ValueChanged += async (_, _) => { if (!double.IsNaN(undo.Value)) { await Run("options.undoSend", new JsonObject { ["seconds"] = (int)undo.Value }); } };
        panel.Children.Add(undo);
        var drafts = new NumberBox { Header = "Salva la bozza mentre scrivi ogni (minuti, 0 = mai)", Minimum = 0, Maximum = 99, Value = _settings?["saveDrafts"]?.GetValue<int>() ?? 3, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 };
        drafts.ValueChanged += async (_, _) => { if (!double.IsNaN(drafts.Value)) { await Run("options.saveDrafts", new JsonObject { ["minutes"] = (int)drafts.Value }); } };
        panel.Children.Add(drafts);
        return panel;
    }
}
