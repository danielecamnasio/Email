using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>The certificates an account trusts besides the usual authorities (accepted when
/// asked, or imported from a file), each to stop trusting: the next connection asks again.</summary>
public sealed partial class MainWindow
{
    /// <summary>The accounts as the engine last gave them.</summary>
    private JsonArray? _accountsState;

    private void AddTrustedCertificates(StackPanel card, string account)
    {
        var a = _accountsState?.FirstOrDefault(x => x?["account"]?.GetValue<string>() == account);
        var certs = (a?["certificates"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().ToList();
        if (certs.Count == 0) { return; }
        card.Children.Add(new TextBlock { Text = "Certificati considerati attendibili", Style = TextStyle("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 8, 0, 0) });
        foreach (var c in certs)
        {
            var fingerprint = c["fingerprint"]?.GetValue<string>() ?? "";
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var words = new StackPanel();
            var who = c["name"]?.GetValue<string>();
            words.Children.Add(new TextBlock { Text = who is { Length: > 0 } ? who : "Accettato quando è stato chiesto", TextTrimming = TextTrimming.CharacterEllipsis });
            var issuer = c["issuer"]?.GetValue<string>();
            var line = issuer is { Length: > 0 } ? "Rilasciato da " + issuer + " · " : "";
            words.Children.Add(new TextBlock { Text = line + Spaced(fingerprint), Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, IsTextSelectionEnabled = true });
            var forget = new Button { Content = "Non considerare più attendibile", VerticalAlignment = VerticalAlignment.Center };
            forget.Click += (_, _) => AfterSettings(async () =>
            {
                if (!await Confirm("Non considerare più attendibile il certificato?",
                    "Alla prossima connessione Email chiederà di nuovo se fidarsi del server.", "Non considerare attendibile")) { return; }
                await Run("account.forgetCertificate", new JsonObject { ["account"] = account, ["fingerprint"] = fingerprint });
            });
            Grid.SetColumn(forget, 1);
            row.Children.Add(words);
            row.Children.Add(forget);
            card.Children.Add(row);
        }
    }

    /// <summary>A fingerprint in pairs (ab:cd:…), as certificates are shown.</summary>
    private static string Spaced(string hex) =>
        string.Join(":", Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2))).ToUpperInvariant();
}
