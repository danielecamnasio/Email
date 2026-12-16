using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Aggiungi account, a page of the window (the title bar and the modules rail stay):
/// 1 the provider, 2 the sign-in and the servers, 3 the account ready, named and coloured.
/// The sign-in is the engine's: <c>account.discover</c> finds the servers,
/// <c>account.check</c> tries them, <c>account.add</c> adds the account.</summary>
public sealed partial class MainWindow
{
    /// <summary>A mail service offered on the first page.</summary>
    private sealed record Provider(string Id, string Name, string Note, string From, string To, string Glyph, string[] Domains, string Help, string? HelpLink, string Dav, bool Ready = true);

    private static readonly Provider[] Providers =
    [
        new("outlook", "Outlook.com", "Presto disponibile", "#3B82F6", "#1D4ED8", "", ["outlook.com", "hotmail.com", "hotmail.it", "live.com", "live.it", "msn.com"],
            "", null, "", Ready: false),
        new("gmail", "Gmail", "Serve una password per le app", "#F05A4F", "#B8322B", "", ["gmail.com", "googlemail.com"],
            "Gmail accetta app come questa solo con una password per le app (serve la verifica in due passaggi).", "https://myaccount.google.com/apppasswords", "Sincronizzato con la posta"),
        new("icloud", "iCloud Mail", "Serve una password per le app", "#7D8EA3", "#4A5A6E", "", ["icloud.com", "me.com", "mac.com"],
            "iCloud accetta app come questa solo con una password specifica per le app, che crei nel tuo account Apple.", "https://account.apple.com", "Sincronizzato con la posta"),
        new("yahoo", "Yahoo Mail", "Serve una password per le app", "#8B5CF6", "#5B21B6", "", ["yahoo.com", "yahoo.it", "ymail.com", "rocketmail.com"],
            "Yahoo accetta app come questa solo con una password per le app, che crei nelle impostazioni di sicurezza dell'account.", "https://login.yahoo.com/account/security", "Sincronizzato con la posta"),
        new("libero", "Libero Mail", "Configurazione automatica", "#2FB57A", "#16784E", "", ["libero.it", "iol.it", "inwind.it", "blu.it", "giallo.it"],
            "Usa la password con cui entri in Libero Mail.", null, "Libero non li offre ad altre app"),
        new("infomaniak", "Infomaniak", "Configurazione automatica", "#22A6C7", "#0E6F8C", "", ["ik.me", "ikmail.com", "etik.com", "infomaniak.ch"],
            "Usa la password generata per questo indirizzo nel tuo account Infomaniak.", "https://config.infomaniak.com", "Da impostare con il nome utente Infomaniak"),
        new("tiscali", "Tiscali Mail", "Configurazione automatica", "#7A5AF0", "#4B2FB8", "\uE715", ["tiscali.it"],
            "Usa la password con cui entri in Tiscali Mail.", null, "Tiscali non li offre ad altre app"),
        new("virgilio", "Virgilio Mail", "Configurazione automatica", "#F2A33A", "#C06C12", "\uE715", ["virgilio.it"],
            "Usa la password con cui entri in Virgilio Mail. Se hai attivato Password Sicura, crea una password per le app e usa quella.", null, "Virgilio non li offre ad altre app"),
        new("tim", "TIM Mail", "Configurazione automatica", "#2E6FD8", "#163E8C", "\uE715", ["tim.it", "alice.it", "tin.it"],
            "Usa la password di TIM Mail. TIM permette alle app di posta solo le caselle collegate a una linea TIM attiva, fissa o mobile.", null, "TIM non li offre ad altre app"),
        new("gmx", "GMX", "Attiva prima IMAP su GMX", "#3B6FD9", "#1C3F99", "\uE715", ["gmx.com", "gmx.us", "gmx.co.uk", "gmx.fr", "gmx.es", "gmx.net", "gmx.de", "gmx.at", "gmx.ch"],
            "Prima di aggiungere l'account, attiva l'accesso POP3/IMAP nelle impostazioni di GMX (è spento all'inizio). Se usi la verifica in due passaggi, serve una password per le app.", "https://support.gmx.com/pop-imap/toggle.html", "Non impostati da soli per GMX"),
        new("other", "Altro account", "IMAP / SMTP manuale", "#6B6B6B", "#3D3D3D", "@", [],
            "La password viene salvata nel Gestore credenziali di Windows, mai nei file dell'app.", null, "Cercati dall'indirizzo, se il provider li offre"),
    ];

    // The page's state, from one step to the next.
    private Provider _addProvider = Providers[^1];
    private string _addEmail = "", _addName = "";
    private string? _addedId;

    /// <summary>The OAuth provider a mail service signs in with here, when Email can (google, microsoft).</summary>
    private string? OAuthOf(Provider p) => p.Id switch
    {
        "gmail" when _oauth.Contains("google") => "google",
        "outlook" when _oauth.Contains("microsoft") => "microsoft",
        _ => null,
    };

    /// <summary>Whether a service can be added: Outlook.com only with Sign in with Microsoft.</summary>
    private bool Offered(Provider p) => p.Ready || OAuthOf(p) is not null;

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>Opens Aggiungi account on its first page.</summary>
    private async Task ShowAddAccount()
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
        _addProvider = Providers[^1];
        _addEmail = "";
        _addName = "";
        _addedId = null;
        ShowAddPage(AddStepProvider());
    }

    /// <summary>Aggiungi account's window (one at a time), and where its pages go.</summary>
    private Window? _addWindow;
    private Grid? _addHost;

    /// <summary>One page of Aggiungi account, in its own window like Impostazioni's (it was the
    /// main window's whole work area).</summary>
    private void ShowAddPage(FrameworkElement page)
    {
        if (_addWindow is null || _addHost is null)
        {
            var (w, host) = NewPopupWindow("Aggiungi account");
            host.Padding = new Thickness(16, 0, 16, 16);
            w.Closed += (_, _) => { if (_addWindow == w) { _addWindow = null; _addHost = null; } };
            _addWindow = w;
            _addHost = host;
            w.Activate();
        }
        _addHost.Children.Clear();
        _addHost.Children.Add(page);
        _addWindow.Activate();
    }

    /// <summary>Aggiungi account closed, back to the mail.</summary>
    private Task CloseAddAccount()
    {
        var w = _addWindow;
        _addWindow = null;
        _addHost = null;
        w?.Close();
        return Task.CompletedTask;
    }

    /// <summary>A page split in two: a side panel and the main part, the buttons at its foot;
    /// <paramref name="top"/>, when given, stays put above the part that scrolls.</summary>
    private static Grid TwoParts(FrameworkElement side, double sideWidth, FrameworkElement main, FrameworkElement buttons, FrameworkElement? top = null)
    {
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sideWidth) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var panel = new Border
        {
            Child = side,
            Background = Res("LayerFillColorDefaultBrush"),
            BorderBrush = Res("DividerStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(0, 0, 1, 0),
            CornerRadius = new CornerRadius(8, 0, 0, 8),
        };
        root.Children.Add(panel);
        var right = new Grid { Padding = new Thickness(40, 48, 40, 24) };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (top is not null) { right.Children.Add(top); }
        var scroll = new ScrollViewer { Content = main, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 16, 16) };
        Grid.SetRow(scroll, 1);
        right.Children.Add(scroll);
        var foot = new Border { BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 20, 0, 0), Child = buttons };
        Grid.SetRow(foot, 2);
        right.Children.Add(foot);
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
        return root;
    }

    private static Button PageButton(string text, Func<Task> act, bool accent = false)
    {
        var b = new Button { Content = text, MinWidth = 112, Height = 36, Padding = new Thickness(24, 0, 24, 0) };
        if (accent) { b.Style = (Style)Application.Current.Resources["PillAccentButtonStyle"]; }
        b.Click += async (_, _) => await act();
        return b;
    }

    /// <summary>A provider's icon: a rounded square in its colours with a white symbol.</summary>
    private static Border ProviderIcon(Provider p, double size = 44)
    {
        var brush = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1) };
        brush.GradientStops.Add(new GradientStop { Color = Views.Interfaccia.ColorOf(p.From) ?? default, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Views.Interfaccia.ColorOf(p.To) ?? default, Offset = 1 });
        UIElement glyph = p.Glyph == "@"
            ? new TextBlock { Text = "@", FontSize = size * 0.46, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : new FontIcon { Glyph = p.Glyph, FontSize = size * 0.45, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) };
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Background = brush, Child = glyph };
    }

    // ---- 1 · The provider ----

    private FrameworkElement AddStepProvider()
    {
        var side = new StackPanel { Spacing = 16, Padding = new Thickness(28, 40, 24, 28) };
        side.Children.Add(new Image { Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")), Width = 48, Height = 48, HorizontalAlignment = HorizontalAlignment.Left });
        side.Children.Add(new TextBlock { Text = "Aggiungi un account", Style = TextStyle("TitleTextBlockStyle"), TextWrapping = TextWrapping.Wrap });
        side.Children.Add(new TextBlock { Text = "Collega la tua casella di posta. Con lo stesso account potrai usare anche Calendario e Persone.", TextWrapping = TextWrapping.Wrap, Foreground = Res("TextFillColorSecondaryBrush") });
        foreach (var (glyph, text) in new[]
        {
            ("", "La password resta nel Gestore credenziali di Windows, mai nei file dell'app."),
            ("", "Posta, calendario e contatti si sincronizzano insieme, dove il provider li offre."),
            ("", "Puoi aggiungere altri account in qualsiasi momento."),
        })
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 4, 0, 0) };
            line.Children.Add(new FontIcon { Glyph = glyph, FontSize = 18, Foreground = Res("AccentTextFillColorPrimaryBrush"), VerticalAlignment = VerticalAlignment.Top });
            line.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 150, FontSize = 13 });
            side.Children.Add(line);
        }

        // Title, subtitle and address stay put; only the providers scroll under them.
        var top = new StackPanel { Spacing = 20, Margin = new Thickness(0, 0, 16, 20) };
        var head = new StackPanel { Spacing = 6 };
        head.Children.Add(new TextBlock { Text = "Scegli il tuo provider", Style = TextStyle("SubtitleTextBlockStyle") });
        head.Children.Add(new TextBlock { Text = "Oppure scrivi l'indirizzo: proveremo a riconoscerlo da soli.", Foreground = Res("TextFillColorSecondaryBrush") });
        top.Children.Add(head);
        var address = new TextBox { PlaceholderText = "nome@esempio.it", Text = _addEmail, HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(16) };
        top.Children.Add(address);

        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
        for (var c = 0; c < 3; c++) { grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
        var tiles = new Dictionary<string, Button>();
        void Mark()
        {
            foreach (var (id, b) in tiles)
            {
                var on = id == _addProvider.Id;
                b.BorderBrush = on ? Res("AccentFillColorDefaultBrush") : Res("CardStrokeColorDefaultBrush");
                b.BorderThickness = new Thickness(on ? 2 : 1);
            }
        }
        for (var i = 0; i < Providers.Length; i++)
        {
            var p = Providers[i];
            // The icon and, beside it, name and note in the width left (cut with … only if they must be).
            var face = new Grid { ColumnSpacing = 12 };
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            face.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            face.Children.Add(ProviderIcon(p, 40));
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
            words.Children.Add(new TextBlock { Text = p.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            // Outlook.com with the sign-in from Microsoft's page: no longer "coming".
            var note = OAuthOf(p) is not null && !p.Ready ? "Accesso con Microsoft" : p.Note;
            words.Children.Add(new TextBlock { Text = note, Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush"), TextWrapping = TextWrapping.Wrap, MaxLines = 2 });
            Grid.SetColumn(words, 1);
            face.Children.Add(words);
            var tile = new Button
            {
                Content = face,
                IsEnabled = Offered(p),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Padding = new Thickness(12),
                MinHeight = 76,
                Background = Res("CardBackgroundFillColorDefaultBrush"),
                CornerRadius = new CornerRadius(8),
            };
            if (!Offered(p)) { ToolTipService.SetToolTip(tile, "Serve l'accesso con Microsoft: impostalo in Impostazioni › Account › Accesso con Google e Microsoft."); }
            tile.Click += (_, _) => { _addProvider = p; Mark(); };
            tile.DoubleTapped += (_, _) => { _addProvider = p; _addEmail = address.Text.Trim(); ShowAddPage(AddStepSignIn()); };
            tiles[p.Id] = tile;
            if (grid.RowDefinitions.Count <= i / 3) { grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }
            Grid.SetRow(tile, i / 3);
            Grid.SetColumn(tile, i % 3);
            grid.Children.Add(tile);
        }
        // An address written: its provider picked by its domain.
        address.TextChanged += (_, _) =>
        {
            var at = address.Text.Trim().LastIndexOf('@');
            if (at < 0) { return; }
            var domain = address.Text.Trim()[(at + 1)..].ToLowerInvariant();
            if (domain.Length == 0) { return; }
            _addProvider = Providers.FirstOrDefault(p => p.Domains.Contains(domain)) ?? Providers[^1];
            Mark();
        };
        Mark();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(PageButton("Annulla", CloseAddAccount));
        buttons.Children.Add(PageButton("Continua", () =>
        {
            if (!Offered(_addProvider)) { Say("Outlook.com chiede l'accesso con Microsoft: impostalo in Impostazioni › Account › Accesso con Google e Microsoft.", false); return Task.CompletedTask; }
            _addEmail = address.Text.Trim();
            ShowAddPage(AddStepSignIn());
            return Task.CompletedTask;
        }, accent: true));
        return TwoParts(side, 220, grid, buttons, top);
    }

    // ---- The steps on the side ----

    private FrameworkElement Steps(int at)
    {
        var side = new StackPanel { Spacing = 6, Padding = new Thickness(32, 48, 24, 32) };
        var back = new HyperlinkButton { Content = "‹  Indietro", Margin = new Thickness(-12, 0, 0, 24) };
        back.Click += (_, _) => ShowAddPage(at == 2 ? AddStepProvider() : AddStepSignIn());
        if (at == 2) { side.Children.Add(back); }
        var names = new[] { "Provider", "Accesso e server", "Personalizza" };
        for (var i = 0; i < names.Length; i++)
        {
            var n = i + 1;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Padding = new Thickness(12, 10, 12, 10) };
            var mark = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12) };
            if (n < at)
            {
                mark.Background = Res("SystemFillColorSuccessBrush");
                mark.Child = new FontIcon { Glyph = "", FontSize = 12, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) };
            }
            else if (n == at)
            {
                mark.Background = Res("AccentFillColorDefaultBrush");
                mark.Child = new TextBlock { Text = n.ToString(It), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = Res("TextOnAccentFillColorPrimaryBrush"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            else
            {
                mark.BorderBrush = Res("ControlStrongStrokeColorDefaultBrush");
                mark.BorderThickness = new Thickness(1);
                mark.Child = new TextBlock { Text = n.ToString(It), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            row.Children.Add(mark);
            row.Children.Add(new TextBlock { Text = names[i], VerticalAlignment = VerticalAlignment.Center, FontWeight = n == at ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal, Opacity = n > at ? 0.7 : 1 });
            var holder = new Border { Child = row, CornerRadius = new CornerRadius(6), Background = n == at ? Res("SubtleFillColorSecondaryBrush") : null };
            side.Children.Add(holder);
        }
        return side;
    }

    // ---- 2 · Sign-in and servers ----

    private FrameworkElement AddStepSignIn()
    {
        var p = _addProvider;
        var main = new StackPanel { Spacing = 18, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        var head = new StackPanel { Spacing = 6 };
        head.Children.Add(new TextBlock { Text = p.Name, Style = TextStyle("TitleTextBlockStyle") });
        head.Children.Add(new TextBlock { Text = "Inserisci i dati della casella. Le impostazioni del server le compiliamo noi quando possibile.", Foreground = Res("TextFillColorSecondaryBrush"), TextWrapping = TextWrapping.Wrap });
        main.Children.Add(head);

        var name = new TextBox { Header = "Nome", Text = _addName, PlaceholderText = "Come ti vedranno i destinatari" };
        var email = new TextBox { Header = "Indirizzo email", Text = _addEmail, PlaceholderText = p.Domains.Length > 0 ? "nome@" + p.Domains[0] : "nome@esempio.it" };
        var emailError = FieldError();
        var pair = new Grid { ColumnSpacing = 16 };
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.Children.Add(name);
        var emailBox = new StackPanel { Spacing = 4 };
        emailBox.Children.Add(email);
        emailBox.Children.Add(emailError);
        Grid.SetColumn(emailBox, 1);
        pair.Children.Add(emailBox);
        main.Children.Add(pair);

        // Google and Microsoft: signed in from their page in the browser, when Email can.
        var oauth = OAuthOf(p);
        var withPassword = new StackPanel { Spacing = 18, Visibility = oauth is null ? Visibility.Visible : Visibility.Collapsed };
        if (oauth is not null)
        {
            var card = new StackPanel { Spacing = 10 };
            card.Children.Add(new TextBlock { Text = $"Accedi dalla pagina di {(oauth == "google" ? "Google" : "Microsoft")}: si apre il browser, entri come fai di solito e torni qui. Email non vede la tua password.", TextWrapping = TextWrapping.Wrap });
            var go = new Button
            {
                Content = oauth == "google" ? "Accedi con Google" : "Accedi con Microsoft",
                Style = (Style)Application.Current.Resources["PillAccentButtonStyle"],
                Padding = new Thickness(20, 8, 20, 8),
            };
            go.Click += async (_, _) =>
            {
                var address = email.Text.Trim();
                if (!address.Contains('@') || address.StartsWith('@') || address.EndsWith('@')) { ShowFieldError(emailError, "Scrivi un indirizzo email completo, come nome@esempio.it."); return; }
                ShowFieldError(emailError, null);
                go.IsEnabled = false;
                try
                {
                    var args = new JsonObject { ["email"] = address, ["oauth"] = oauth };
                    if (name.Text.Trim().Length > 0) { args["name"] = name.Text.Trim(); }
                    var added = await _host!.Run("account.add", args);
                    _addedId = added?["account"]?.GetValue<string>();
                    _addEmail = address;
                    _addName = name.Text.Trim();
                    await Refresh();
                    ShowAddPage(AddStepReady());
                }
                catch (EngineException e)
                {
                    ShowFieldError(emailError, e.Message);
                }
                finally
                {
                    go.IsEnabled = true;
                }
            };
            card.Children.Add(go);
            if (p.Ready)
            {
                var instead = new HyperlinkButton { Content = "Usa invece una password per le app", Padding = new Thickness(0) };
                instead.Click += (_, _) => { withPassword.Visibility = Visibility.Visible; instead.Visibility = Visibility.Collapsed; };
                card.Children.Add(instead);
            }
            main.Children.Add(new Border { Child = card, Padding = new Thickness(16), CornerRadius = new CornerRadius(8), Background = Res("CardBackgroundFillColorDefaultBrush"), BorderBrush = Res("CardStrokeColorDefaultBrush"), BorderThickness = new Thickness(1) });
        }
        main.Children.Add(withPassword);
        var page = main;
        main = withPassword;

        var password = new PasswordBox { Header = p.Note.Contains("password per le app", StringComparison.Ordinal) ? "Password per le app" : "Password" };
        var passwordError = FieldError();
        main.Children.Add(password);
        main.Children.Add(passwordError);

        var help = new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Informational, Message = p.Help };
        if (p.HelpLink is { } link)
        {
            var go = new HyperlinkButton { Content = p.Id switch { "infomaniak" => "Apri config.infomaniak.com", "gmx" => "Come attivare IMAP su GMX", _ => "Crea la password per le app" } };
            go.Click += async (_, _) => await Windows.System.Launcher.LaunchUriAsync(new Uri(link));
            help.ActionButton = go;
        }
        main.Children.Add(help);

        // The servers: found from the address, changed here when need be.
        var found = new Border { Padding = new Thickness(8, 2, 8, 2), CornerRadius = new CornerRadius(10), Background = Res("SystemFillColorSuccessBackgroundBrush"), Visibility = Visibility.Collapsed, Child = new TextBlock { Text = "Rilevate", FontSize = 12 } };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        header.Children.Add(new FontIcon { Glyph = "", FontSize = 16 });
        header.Children.Add(new TextBlock { Text = "Impostazioni server", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(found);
        var servers = new Expander { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsExpanded = p.Id == "other" };
        var imapHost = new TextBox { Header = "IN ARRIVO · IMAP", PlaceholderText = "imap.esempio.it" };
        var imapPort = new NumberBox { Value = 993, Minimum = 1, Maximum = 65535, Width = 90 };
        var imapSec = SecurityBox();
        var smtpHost = new TextBox { Header = "IN USCITA · SMTP", PlaceholderText = "smtp.esempio.it" };
        var smtpPort = new NumberBox { Value = 465, Minimum = 1, Maximum = 65535, Width = 90 };
        var smtpSec = SecurityBox();
        var username = new TextBox { Header = "Nome utente", PlaceholderText = "Di solito è l'indirizzo email" };
        var same = new CheckBox { Content = "Usa lo stesso nome utente e password per l'invio", IsChecked = true };
        var smtpUser = new TextBox { Header = "Nome utente per l'invio", Visibility = Visibility.Collapsed };
        var smtpPassword = new PasswordBox { Header = "Password per l'invio", Visibility = Visibility.Collapsed };
        same.Checked += (_, _) => smtpUser.Visibility = smtpPassword.Visibility = Visibility.Collapsed;
        same.Unchecked += (_, _) => smtpUser.Visibility = smtpPassword.Visibility = Visibility.Visible;
        var imapError = FieldError();
        var smtpError = FieldError();
        StackPanel Side(TextBox host, NumberBox port, ComboBox sec, TextBlock error)
        {
            var s = new StackPanel { Spacing = 8 };
            s.Children.Add(host);
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(port);
            line.Children.Add(sec);
            s.Children.Add(line);
            s.Children.Add(error);
            return s;
        }
        var cols = new Grid { ColumnSpacing = 16, RowSpacing = 12 };
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = Side(imapHost, imapPort, imapSec, imapError);
        var right = Side(smtpHost, smtpPort, smtpSec, smtpError);
        Grid.SetColumn(right, 1);
        cols.Children.Add(left);
        cols.Children.Add(right);
        var inside = new StackPanel { Spacing = 12 };
        inside.Children.Add(cols);
        inside.Children.Add(username);
        inside.Children.Add(same);
        inside.Children.Add(smtpUser);
        inside.Children.Add(smtpPassword);
        servers.Content = inside;
        main.Children.Add(servers);

        var status = new InfoBar { IsOpen = false, IsClosable = false };
        var progress = new ProgressBar { IsIndeterminate = true, Visibility = Visibility.Collapsed };
        main.Children.Add(progress);
        main.Children.Add(status);
        void Tell(string text, InfoBarSeverity severity = InfoBarSeverity.Informational)
        {
            status.Message = text;
            status.Severity = severity;
            status.IsOpen = true;
        }

        string? foundFor = null;
        async Task<bool> Discover(string address)
        {
            if (_host is null) { return false; }
            JsonNode? r = null;
            for (var i = 0; i < 40; i++)
            {
                r = await _host.Run("account.discover", new JsonObject { ["email"] = address });
                if (r?["pending"] is null) { break; }
                await Task.Delay(500);
            }
            foundFor = address;
            if (r?["found"]?.GetValue<bool>() != true) { return imapHost.Text.Trim().Length > 0 && smtpHost.Text.Trim().Length > 0; }
            void Fill(JsonNode? s, TextBox host, NumberBox port, ComboBox sec)
            {
                if (s is null) { return; }
                host.Text = s["host"]?.GetValue<string>() ?? "";
                port.Value = s["port"]?.GetValue<int>() ?? port.Value;
                var code = s["security"]?.GetValue<string>();
                sec.SelectedItem = sec.Items.OfType<ComboBoxItem>().FirstOrDefault(x => (string?)x.Tag == code) ?? sec.SelectedItem;
            }
            Fill(r["imap"], imapHost, imapPort, imapSec);
            Fill(r["smtp"], smtpHost, smtpPort, smtpSec);
            username.Text = r["username"]?.GetValue<string>() ?? address;
            found.Visibility = Visibility.Visible;
            return true;
        }
        // The servers looked up as the address is known, so they show before Accedi.
        email.LostFocus += async (_, _) =>
        {
            var a = email.Text.Trim();
            if (a.Contains('@') && a != foundFor) { await Discover(a); }
        };
        if (_addEmail.Contains('@')) { _ = Discover(_addEmail); }

        string Sec(ComboBox c) => (c.SelectedItem as ComboBoxItem)?.Tag as string ?? "tls";
        JsonObject Args(string address)
        {
            var a = new JsonObject { ["email"] = address, ["password"] = password.Password };
            if (name.Text.Trim().Length > 0) { a["name"] = name.Text.Trim(); }
            if (username.Text.Trim().Length > 0) { a["username"] = username.Text.Trim(); }
            if (imapHost.Text.Trim().Length > 0) { a["imapHost"] = imapHost.Text.Trim(); a["imapPort"] = (int)imapPort.Value; a["imapSecurity"] = Sec(imapSec); }
            if (smtpHost.Text.Trim().Length > 0) { a["smtpHost"] = smtpHost.Text.Trim(); a["smtpPort"] = (int)smtpPort.Value; a["smtpSecurity"] = Sec(smtpSec); }
            if (same.IsChecked != true && smtpUser.Text.Trim().Length > 0) { a["smtpUsername"] = smtpUser.Text.Trim(); a["smtpPassword"] = smtpPassword.Password; }
            return a;
        }

        var busy = false;
        Button? signIn = null;
        async Task Go()
        {
            if (busy || _host is null) { return; }
            ShowFieldError(emailError, null);
            ShowFieldError(passwordError, null);
            ShowFieldError(imapError, null);
            ShowFieldError(smtpError, null);
            var address = email.Text.Trim();
            if (!address.Contains('@') || address.StartsWith('@') || address.EndsWith('@')) { ShowFieldError(emailError, "Scrivi un indirizzo email completo, come nome@esempio.it."); return; }
            if (password.Password.Length == 0) { ShowFieldError(passwordError, "Scrivi la password dell'account."); return; }
            busy = true;
            progress.Visibility = Visibility.Visible;
            if (signIn is not null) { signIn.IsEnabled = false; }
            try
            {
                if (foundFor != address)
                {
                    Tell("Cerco le impostazioni dei server…");
                    if (!await Discover(address))
                    {
                        servers.IsExpanded = true;
                        if (username.Text.Length == 0) { username.Text = address; }
                        Tell("Non ho trovato le impostazioni dei server: inseriscile in Impostazioni server (le trovi nelle istruzioni del tuo provider).", InfoBarSeverity.Warning);
                        return;
                    }
                }
                Tell("Verifico l'accesso ai server…");
                var started = await _host.Run("account.check", Args(address));
                var check = started?["check"]?.GetValue<long>() ?? 0;
                JsonNode? result = null;
                for (var i = 0; i < 120 && result is null; i++)
                {
                    await Task.Delay(500);
                    var c = (await _host.State())?["accountCheck"];
                    if (c is not null && c["check"]?.GetValue<long>() == check && (c["done"]?.GetValue<bool>() ?? false)) { result = c; }
                }
                if (result is null) { Tell("I server non hanno risposto in tempo. Controlla la connessione e riprova.", InfoBarSeverity.Warning); return; }
                if (!(result["passed"]?.GetValue<bool>() ?? false) && !(result["mayAddAnyway"]?.GetValue<bool>() ?? false))
                {
                    foreach (var (side, error) in new[] { (result["incoming"], imapError), (result["outgoing"], smtpError) })
                    {
                        if (side?["state"]?.GetValue<string>() != "failed") { continue; }
                        var why = side["error"]?.GetValue<string>() ?? "Accesso non riuscito.";
                        if (side["at"]?.GetValue<string>() == "password") { ShowFieldError(passwordError, "Il server ha rifiutato nome utente o password. " + why); }
                        else { servers.IsExpanded = true; ShowFieldError(error, why); }
                    }
                    Tell("L'accesso non è riuscito: correggi quello che è segnato e riprova.", InfoBarSeverity.Error);
                    return;
                }
                var added = await _host.Run("account.add", Args(address));
                _addedId = added?["account"]?.GetValue<string>();
                _addEmail = address;
                _addName = name.Text.Trim();
                await Refresh();
                ShowAddPage(AddStepReady());
            }
            catch (EngineException e)
            {
                Tell(e.Message, InfoBarSeverity.Error);
            }
            finally
            {
                busy = false;
                progress.Visibility = Visibility.Collapsed;
                if (signIn is not null) { signIn.IsEnabled = true; }
            }
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(PageButton("Indietro", () => { _addEmail = email.Text.Trim(); _addName = name.Text.Trim(); ShowAddPage(AddStepProvider()); return Task.CompletedTask; }));
        signIn = PageButton("Accedi", Go, accent: true);
        buttons.Children.Add(signIn);
        // Signed in from the browser: Accedi (with the password) only once the password is asked for.
        signIn.Visibility = withPassword.Visibility;
        withPassword.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => signIn.Visibility = withPassword.Visibility);
        return TwoParts(Steps(2), 260, page, buttons);
    }

    private static ComboBox SecurityBox()
    {
        var c = new ComboBox { MinWidth = 140 };
        foreach (var (code, label) in new[] { ("tls", "SSL/TLS"), ("starttls", "STARTTLS"), ("none", "Nessuna") }) { c.Items.Add(new ComboBoxItem { Content = label, Tag = code }); }
        c.SelectedIndex = 0;
        return c;
    }

    private static TextBlock FieldError() => new()
    {
        Foreground = Res("SystemFillColorCriticalBrush"),
        Style = TextStyle("CaptionTextBlockStyle"),
        TextWrapping = TextWrapping.Wrap,
        Visibility = Visibility.Collapsed,
    };

    private static void ShowFieldError(TextBlock t, string? text)
    {
        t.Text = text ?? "";
        t.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- 3 · Ready ----

    private FrameworkElement AddStepReady()
    {
        var p = _addProvider;
        var id = _addedId ?? "";
        var root = new Grid { Padding = new Thickness(64, 48, 64, 24) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var main = new StackPanel { Spacing = 24, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left };

        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
        head.Children.Add(new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(32),
            Background = Res("SystemFillColorSuccessBackgroundBrush"),
            Child = new FontIcon { Glyph = "", FontSize = 26, Foreground = Res("SystemFillColorSuccessBrush") },
        });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        words.Children.Add(new TextBlock { Text = "Account aggiunto", Style = TextStyle("TitleTextBlockStyle") });
        words.Children.Add(new TextBlock { Text = $"{_addEmail} · connessione verificata", Foreground = Res("TextFillColorSecondaryBrush") });
        head.Children.Add(words);
        main.Children.Add(head);

        Border Card(UIElement child) => new()
        {
            Child = child,
            Padding = new Thickness(16),
            CornerRadius = new CornerRadius(8),
            Background = Res("CardBackgroundFillColorDefaultBrush"),
            BorderBrush = Res("CardStrokeColorDefaultBrush"),
            BorderThickness = new Thickness(1),
        };

        // Left: how it's named and coloured, its sender's name and its signature.
        var label = new TextBox { Header = "Nome dell'account", Text = _look.AccountLabels.GetValueOrDefault(id, ""), PlaceholderText = "per esempio Lavoro, Personale…" };
        var sender = new TextBox { Header = "Il tuo nome", Text = _addName, PlaceholderText = "Come ti vedranno i destinatari" };
        var signature = new TextBox { Header = "Firma", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 72, PlaceholderText = "Aggiunta in fondo ai messaggi che scrivi" };
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var picked = _look.AccountColors.GetValueOrDefault(id, Views.Interfaccia.AccountPalette[0]);
        var dots = new List<(Button B, string Hex)>();
        void Ring()
        {
            foreach (var (b, hex) in dots)
            {
                b.BorderThickness = new Thickness(hex == picked ? 2 : 0);
                b.BorderBrush = Res("TextFillColorPrimaryBrush");
            }
        }
        foreach (var hex in Views.Interfaccia.AccountPalette)
        {
            var b = new Button { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Padding = new Thickness(0), Background = new SolidColorBrush(Views.Interfaccia.ColorOf(hex) ?? default) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, "Colore " + hex);
            b.Click += (_, _) => { picked = hex; Ring(); };
            dots.Add((b, hex));
            colors.Children.Add(b);
        }
        Ring();
        var leftBox = new StackPanel { Spacing = 14 };
        leftBox.Children.Add(label);
        leftBox.Children.Add(sender);
        leftBox.Children.Add(new TextBlock { Text = "Come ti vedranno i destinatari", Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush"), Margin = new Thickness(0, -10, 0, 0) });
        leftBox.Children.Add(signature);
        var colorBlock = new StackPanel { Spacing = 8 };
        colorBlock.Children.Add(new TextBlock { Text = "Colore nella barra laterale" });
        colorBlock.Children.Add(colors);
        leftBox.Children.Add(colorBlock);

        // Right: what syncs with it, and how much mail stays on this computer.
        var rightBox = new StackPanel();
        void Line(string title, string note, string state, Func<Task>? act = null, string? actText = null)
        {
            var row = new Grid { Padding = new Thickness(0, 12, 0, 12), ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new StackPanel { Spacing = 2 };
            t.Children.Add(new TextBlock { Text = title });
            t.Children.Add(new TextBlock { Text = note, Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush"), TextWrapping = TextWrapping.Wrap });
            row.Children.Add(t);
            FrameworkElement end = act is null
                ? new TextBlock { Text = state, VerticalAlignment = VerticalAlignment.Center, Foreground = Res("TextFillColorSecondaryBrush") }
                : PageButton(actText ?? "Imposta…", act);
            Grid.SetColumn(end, 1);
            row.Children.Add(end);
            rightBox.Children.Add(row);
            rightBox.Children.Add(new Border { Height = 1, Background = Res("DividerStrokeColorDefaultBrush") });
        }
        Line("Posta", "Cartelle e messaggi", "Sincronizzata");
        var dav = p.Dav;
        var header = Folders.FirstOrDefault(f => f.IsHeader && f.Account == id);
        Func<Task>? setUp = p.Id == "infomaniak" && header is not null ? () => EditDav(header) : null;
        Line("Calendario", "Eventi e inviti", dav, setUp);
        Line("Persone", "Rubrica dei contatti", dav, setUp);
        var keep = new ComboBox { MinWidth = 160 };
        foreach (var (n, text) in new[] { (-1, "Come ora"), (1000, "Ultimi 1.000"), (5000, "Ultimi 5.000"), (0, "Tutti") }) { keep.Items.Add(new ComboBoxItem { Content = text, Tag = n }); }
        keep.SelectedIndex = 0;
        var keepRow = new Grid { Padding = new Thickness(0, 12, 0, 0), ColumnSpacing = 12 };
        keepRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        keepRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var keepText = new StackPanel { Spacing = 2 };
        keepText.Children.Add(new TextBlock { Text = "Messaggi da tenere sul PC per cartella" });
        keepText.Children.Add(new TextBlock { Text = "Vale per tutti gli account; i più vecchi restano sul server", Style = TextStyle("CaptionTextBlockStyle"), Foreground = Res("TextFillColorSecondaryBrush") });
        keepRow.Children.Add(keepText);
        Grid.SetColumn(keep, 1);
        keepRow.Children.Add(keep);
        rightBox.Children.Add(keepRow);

        var cards = new Grid { ColumnSpacing = 20 };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = Card(leftBox);
        var r = Card(rightBox);
        Grid.SetColumn(r, 1);
        cards.Children.Add(l);
        cards.Children.Add(r);
        main.Children.Add(cards);
        root.Children.Add(new ScrollViewer { Content = main });

        async Task Save()
        {
            if (id.Length == 0) { return; }
            if (label.Text.Trim().Length > 0) { _look.AccountLabels[id] = label.Text.Trim(); } else { _look.AccountLabels.Remove(id); }
            _look.AccountColors[id] = picked;
            _look.Save();
            if (sender.Text.Trim().Length > 0 && sender.Text.Trim() != _addName) { await Run("account.update", new JsonObject { ["account"] = id, ["name"] = sender.Text.Trim() }); }
            if (signature.Text.Trim().Length > 0)
            {
                await Run("account.setSignature", new JsonObject { ["account"] = id, ["signature"] = signature.Text, ["name"] = "Firma" });
                await Run("account.signatureDefaults", new JsonObject { ["account"] = id, ["new"] = "Firma", ["reply"] = "Firma" });
            }
            if ((keep.SelectedItem as ComboBoxItem)?.Tag is int n && n >= 0) { await Run("account.keepMail", new JsonObject { ["messages"] = n }); }
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(PageButton("Aggiungi un altro account", async () => { await Save(); await ShowAddAccount(); }));
        buttons.Children.Add(PageButton("Vai alla posta", async () =>
        {
            await Save();
            await CloseAddAccount();
            await SwitchModule("mail");
            await Refresh();
        }, accent: true));
        var foot = new Border { BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 20, 0, 0), Child = buttons, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Stretch };
        Grid.SetRow(foot, 1);
        root.Children.Add(foot);
        return root;
    }
}
