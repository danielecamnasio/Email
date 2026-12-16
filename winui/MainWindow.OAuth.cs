using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Signing in with Google and Microsoft (OAuth, in the browser, with no password kept):
/// the engine does it when it has the app's registration with them, which Settings › Account ›
/// Accesso con Google e Microsoft takes (or MAILCRAFT_*_CLIENT_ID baked in at build time).</summary>
public sealed partial class MainWindow
{
    /// <summary>The providers the engine can sign in with (google, microsoft).</summary>
    private HashSet<string> _oauth = new();

    private Dictionary<string, string> OAuthEnvironment()
    {
        var look = Views.Interfaccia.Load();
        return new Dictionary<string, string>
        {
            ["MAILCRAFT_GOOGLE_CLIENT_ID"] = look.GoogleClientId,
            ["MAILCRAFT_GOOGLE_CLIENT_SECRET"] = look.GoogleClientSecret,
            ["MAILCRAFT_MICROSOFT_CLIENT_ID"] = look.MicrosoftClientId,
        };
    }

    /// <summary>Settings › Account › Accesso con Google e Microsoft.</summary>
    private FrameworkElement OAuthPage()
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Note("Con l'accesso dal browser entri nel tuo account Google o Microsoft dalla loro pagina: Email non vede né salva la password, e non servono password per le app. Outlook.com funziona solo così."));
        panel.Children.Add(Note("Google e Microsoft lo permettono solo alle app registrate presso di loro: qui vanno i codici della registrazione di Email (Google Cloud Console › Credenziali › ID client OAuth, tipo App desktop; Microsoft Entra › Registrazioni app, con «Account Microsoft personali» e il reindirizzamento http://localhost)."));
        string State(string id) => _oauth.Contains(id) ? "Attivo" : "Non impostato";
        panel.Children.Add(Heading($"Google · {State("google")}"));
        var googleId = new TextBox { Header = "ID client", Text = _look.GoogleClientId, PlaceholderText = "…apps.googleusercontent.com" };
        var googleSecret = new TextBox { Header = "Client secret", Text = _look.GoogleClientSecret, PlaceholderText = "GOCSPX-…" };
        panel.Children.Add(googleId);
        panel.Children.Add(googleSecret);
        panel.Children.Add(Heading($"Microsoft · {State("microsoft")}"));
        var microsoftId = new TextBox { Header = "ID applicazione (client)", Text = _look.MicrosoftClientId, PlaceholderText = "00000000-0000-0000-0000-000000000000" };
        panel.Children.Add(microsoftId);
        var save = new Button { Content = "Salva e riavvia la connessione", Style = (Style)Application.Current.Resources["PillAccentButtonStyle"], Margin = new Thickness(0, 8, 0, 0) };
        save.Click += (_, _) => AfterSettings(async () =>
        {
            _look.GoogleClientId = googleId.Text.Trim();
            _look.GoogleClientSecret = googleSecret.Text.Trim();
            _look.MicrosoftClientId = microsoftId.Text.Trim();
            _look.Save();
            // The engine reads them as it starts: started again (the mail stays as it is).
            if (_host is not null) { await _host.DisposeAsync(); _host = null; }
            await StartEngine();
            Say("Accesso con Google e Microsoft aggiornato.", false);
        });
        panel.Children.Add(save);
        return panel;
    }
}
