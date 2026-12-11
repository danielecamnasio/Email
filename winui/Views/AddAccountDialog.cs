using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email.Views;

/// <summary>
/// Adds a mail account: name, address and password; the servers are found from the address
/// (<c>account.discover</c>), every server is signed in to once before anything is kept
/// (<c>account.check</c>), and only then is the account added (<c>account.add</c>). What fails is
/// said by the field it's about. The password goes to Windows' Credential Manager, never a file.
/// </summary>
public sealed class AddAccountDialog : ContentDialog
{
    private readonly HostClient _host;
    private readonly TextBox _name = new() { Header = "Nome", PlaceholderText = "Come ti vedranno i destinatari" };
    private readonly TextBox _email = new() { Header = "Indirizzo email", PlaceholderText = "nome@esempio.it" };
    private readonly PasswordBox _password = new() { Header = "Password" };
    private readonly TextBlock _emailError = Error();
    private readonly TextBlock _passwordError = Error();

    private readonly Expander _servers = new() { Header = "Impostazioni server", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _username = new() { Header = "Nome utente", PlaceholderText = "Di solito è l'indirizzo email" };
    private readonly TextBox _imapHost = new() { Header = "Server della posta in arrivo (IMAP)" };
    private readonly NumberBox _imapPort = Port(993);
    private readonly ComboBox _imapSecurity = Security();
    private readonly TextBlock _imapError = Error();
    private readonly TextBox _smtpHost = new() { Header = "Server della posta in uscita (SMTP)" };
    private readonly NumberBox _smtpPort = Port(465);
    private readonly ComboBox _smtpSecurity = Security();
    private readonly TextBlock _smtpError = Error();

    private readonly InfoBar _status = new() { IsClosable = false, IsOpen = false };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Visibility = Visibility.Collapsed };
    private bool _working;
    /// <summary>The address the server fields were last filled in for.</summary>
    private string? _foundFor;

    /// <summary>The id of the account added, once it is.</summary>
    public string? Added { get; private set; }

    public AddAccountDialog(HostClient host)
    {
        _host = host;
        Title = "Aggiungi account";
        PrimaryButtonText = "Aggiungi";
        CloseButtonText = "Annulla";
        DefaultButton = ContentDialogButton.Primary;

        var servers = new StackPanel { Spacing = 8 };
        servers.Children.Add(_username);
        servers.Children.Add(Row(_imapHost, _imapPort, _imapSecurity));
        servers.Children.Add(_imapError);
        servers.Children.Add(Row(_smtpHost, _smtpPort, _smtpSecurity));
        servers.Children.Add(_smtpError);
        _servers.Content = servers;

        var panel = new StackPanel { Spacing = 8, Width = 440 };
        panel.Children.Add(_name);
        panel.Children.Add(_email);
        panel.Children.Add(_emailError);
        panel.Children.Add(_password);
        panel.Children.Add(_passwordError);
        panel.Children.Add(new TextBlock
        {
            Text = "La password viene salvata nel Gestore credenziali di Windows, mai nei file dell'app. Per Gmail e Outlook.com può servire una password per le app.",
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
        });
        panel.Children.Add(_servers);
        panel.Children.Add(_progress);
        panel.Children.Add(_status);
        Content = new ScrollViewer { Content = panel, MaxHeight = 560 };

        // New address: the servers are found again.
        _email.TextChanged += (_, _) => { if (_foundFor is not null && _email.Text.Trim() != _foundFor) { _foundFor = null; } };
        PrimaryButtonClick += OnAdd;
    }

    private static TextBlock Error() => new()
    {
        Visibility = Visibility.Collapsed,
        TextWrapping = TextWrapping.Wrap,
        Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
    };

    private static NumberBox Port(int value) => new()
    {
        Header = "Porta", Value = value, Minimum = 1, Maximum = 65535, Width = 96,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden,
    };

    private static ComboBox Security()
    {
        var c = new ComboBox { Header = "Sicurezza", Width = 128 };
        c.Items.Add(new ComboBoxItem { Content = "SSL/TLS", Tag = "tls" });
        c.Items.Add(new ComboBoxItem { Content = "STARTTLS", Tag = "starttls" });
        c.Items.Add(new ComboBoxItem { Content = "Nessuna", Tag = "none" });
        c.SelectedIndex = 0;
        return c;
    }

    private static Grid Row(FrameworkElement host, FrameworkElement port, FrameworkElement security)
    {
        var g = new Grid { ColumnSpacing = 8 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(port, 1);
        Grid.SetColumn(security, 2);
        g.Children.Add(host);
        g.Children.Add(port);
        g.Children.Add(security);
        return g;
    }

    private static string SecurityOf(ComboBox c) => (c.SelectedItem as ComboBoxItem)?.Tag as string ?? "tls";

    private static void SetSecurity(ComboBox c, string? code)
    {
        foreach (var item in c.Items.OfType<ComboBoxItem>())
        {
            if ((string)item.Tag == code) { c.SelectedItem = item; }
        }
    }

    private static void Show(TextBlock t, string? text)
    {
        t.Text = text ?? "";
        t.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Say(string? text, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        _status.Message = text ?? "";
        _status.Severity = severity;
        _status.IsOpen = !string.IsNullOrEmpty(text);
    }

    private void Busy(bool busy)
    {
        _working = busy;
        _progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        IsPrimaryButtonEnabled = !busy;
    }

    private async void OnAdd(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // The dialog stays open while the account is checked; it closes itself once added.
        args.Cancel = true;
        if (_working) { return; }
        foreach (var t in new[] { _emailError, _passwordError, _imapError, _smtpError }) { Show(t, null); }
        var email = _email.Text.Trim();
        if (!email.Contains('@') || email.StartsWith('@') || email.EndsWith('@'))
        {
            Show(_emailError, "Scrivi un indirizzo email completo, come nome@esempio.it.");
            return;
        }
        if (_password.Password.Length == 0)
        {
            Show(_passwordError, "Scrivi la password dell'account.");
            return;
        }
        Busy(true);
        try
        {
            if (_foundFor != email && !await FindServers(email)) { return; }
            var parameters = Parameters(email);
            Say("Verifico l'accesso ai server…");
            var started = await _host.Run("account.check", parameters);
            var check = started?["check"]?.GetValue<long>() ?? 0;
            var result = await WaitForCheck(check);
            if (result is null)
            {
                Say("I server non hanno risposto in tempo. Controlla la connessione e riprova.", InfoBarSeverity.Warning);
                return;
            }
            var passed = result["passed"]?.GetValue<bool>() ?? false;
            var anyway = result["mayAddAnyway"]?.GetValue<bool>() ?? false;
            if (!passed && !anyway)
            {
                ShowFailure(result["incoming"], _imapError);
                ShowFailure(result["outgoing"], _smtpError);
                Say("L'accesso non è riuscito: correggi quello che è segnato e riprova.", InfoBarSeverity.Error);
                return;
            }
            var added = await _host.Run("account.add", Parameters(email));
            Added = added?["account"]?.GetValue<string>();
            Hide();
        }
        catch (EngineException e)
        {
            Say(e.Message, InfoBarSeverity.Error);
        }
        finally
        {
            Busy(false);
        }
    }

    /// <summary>Fills the server fields from what the address's mail service publishes. False
    /// when nothing was found and the user must write them.</summary>
    private async Task<bool> FindServers(string email)
    {
        Say("Cerco le impostazioni dei server…");
        JsonNode? found = null;
        for (var i = 0; i < 40; i++)
        {
            found = await _host.Run("account.discover", new JsonObject { ["email"] = email });
            if (found?["pending"] is null) { break; }
            await Task.Delay(500);
        }
        if (found?["found"]?.GetValue<bool>() == true)
        {
            Fill(found["imap"], _imapHost, _imapPort, _imapSecurity);
            Fill(found["smtp"], _smtpHost, _smtpPort, _smtpSecurity);
            _username.Text = found["username"]?.GetValue<string>() ?? email;
            _foundFor = email;
            return true;
        }
        if (_imapHost.Text.Trim().Length > 0 && _smtpHost.Text.Trim().Length > 0)
        {
            // Written by the user: those are used.
            _foundFor = email;
            return true;
        }
        _servers.IsExpanded = true;
        if (_username.Text.Length == 0) { _username.Text = email; }
        Say("Non ho trovato le impostazioni dei server: inseriscile qui sotto (le trovi nelle istruzioni del tuo provider).", InfoBarSeverity.Warning);
        _foundFor = email;
        return false;
    }

    private static void Fill(JsonNode? server, TextBox host, NumberBox port, ComboBox security)
    {
        if (server is null) { return; }
        host.Text = server["host"]?.GetValue<string>() ?? "";
        port.Value = server["port"]?.GetValue<int>() ?? port.Value;
        SetSecurity(security, server["security"]?.GetValue<string>());
    }

    private JsonObject Parameters(string email)
    {
        var p = new JsonObject { ["email"] = email, ["password"] = _password.Password };
        if (_name.Text.Trim().Length > 0) { p["name"] = _name.Text.Trim(); }
        if (_username.Text.Trim().Length > 0) { p["username"] = _username.Text.Trim(); }
        if (_imapHost.Text.Trim().Length > 0)
        {
            p["imapHost"] = _imapHost.Text.Trim();
            p["imapPort"] = (int)_imapPort.Value;
            p["imapSecurity"] = SecurityOf(_imapSecurity);
        }
        if (_smtpHost.Text.Trim().Length > 0)
        {
            p["smtpHost"] = _smtpHost.Text.Trim();
            p["smtpPort"] = (int)_smtpPort.Value;
            p["smtpSecurity"] = SecurityOf(_smtpSecurity);
        }
        return p;
    }

    /// <summary>The engine's answer to check <paramref name="check"/>, once both servers answered.</summary>
    private async Task<JsonNode?> WaitForCheck(long check)
    {
        for (var i = 0; i < 120; i++)
        {
            await Task.Delay(500);
            var state = await _host.State();
            var c = state?["accountCheck"];
            if (c is not null && c["check"]?.GetValue<long>() == check && (c["done"]?.GetValue<bool>() ?? false))
            {
                return c;
            }
        }
        return null;
    }

    /// <summary>Says a server's failed check under the field its fix is in.</summary>
    private void ShowFailure(JsonNode? server, TextBlock serverError)
    {
        if (server?["state"]?.GetValue<string>() != "failed") { return; }
        var error = server["error"]?.GetValue<string>() ?? "Accesso non riuscito.";
        switch (server["at"]?.GetValue<string>())
        {
            case "password":
                Show(_passwordError, "Il server ha rifiutato nome utente o password. " + error);
                break;
            default:
                _servers.IsExpanded = true;
                Show(serverError, error);
                break;
        }
    }
}
