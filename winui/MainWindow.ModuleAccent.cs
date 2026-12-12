using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Email;

/// <summary>Each app its own accent: the dominant colour of its icon (the table in
/// MainWindow.Modules.cs), put in while the window is open. The accent brushes the controls
/// already hold are the theme dictionaries' own, so they are given the new colour in place, and
/// what is drawn after reads the new accent colours.</summary>
public sealed partial class MainWindow
{
    /// <summary>The accent brushes, and which step of the accent ramp each takes, light and dark
    /// (as WinUI's own theme resources: the light theme darker steps, the dark one lighter).</summary>
    private static readonly (string Key, int Light, int Dark, double Opacity)[] AccentBrushes =
    [
        ("AccentFillColorDefaultBrush", -1, 2, 1.0),
        ("AccentFillColorSecondaryBrush", -1, 2, 0.9),
        ("AccentFillColorTertiaryBrush", -1, 2, 0.8),
        ("AccentFillColorSelectedTextBackgroundBrush", 0, 0, 1.0),
        ("AccentTextFillColorPrimaryBrush", -2, 3, 1.0),
        ("AccentTextFillColorSecondaryBrush", -3, 3, 1.0),
        ("AccentTextFillColorTertiaryBrush", -1, 2, 1.0),
        ("AccentAcrylicBackgroundFillColorDefaultBrush", 0, 0, 0.8),
    ];

    private string _accentNow = "";

    /// <summary>The accent of the app `id` (Email's for one not in the rail).</summary>
    private void ApplyModuleAccent(string id)
    {
        var hex = Modules.FirstOrDefault(m => m.Id == id).Accent ?? Modules[0].Accent;
        if (hex == _accentNow || Views.Interfaccia.ColorOf(hex) is not { } c) { return; }
        _accentNow = hex;
        var res = Application.Current.Resources;
        string[] names = ["SystemAccentColorDark3", "SystemAccentColorDark2", "SystemAccentColorDark1", "SystemAccentColor",
            "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3"];
        for (var step = -3; step <= 3; step++) { res[names[step + 3]] = Step(c, step); }
        foreach (var (theme, dict) in ThemeDictionaries(res))
        {
            var dark = theme is "Dark" or "Default";
            for (var step = -3; step <= 3; step++) { if (dict.ContainsKey(names[step + 3])) { dict[names[step + 3]] = Step(c, step); } }
            foreach (var (key, light, darkStep, opacity) in AccentBrushes)
            {
                if (!dict.TryGetValue(key, out var v) || v is not SolidColorBrush brush) { continue; }
                brush.Color = Step(c, dark ? darkStep : light);
                brush.Opacity = opacity;
            }
        }
    }

    /// <summary>A step of the accent ramp: lighter (1–3) towards white, darker (-1 to -3) towards black.</summary>
    private static Color Step(Color c, int step)
    {
        double[] toWhite = [0, 0.25, 0.45, 0.65];
        double[] toBlack = [0, 0.2, 0.38, 0.55];
        var (to, t) = step >= 0 ? (Microsoft.UI.Colors.White, toWhite[Math.Min(step, 3)]) : (Microsoft.UI.Colors.Black, toBlack[Math.Min(-step, 3)]);
        return Color.FromArgb(255, (byte)(c.R + ((to.R - c.R) * t)), (byte)(c.G + ((to.G - c.G) * t)), (byte)(c.B + ((to.B - c.B) * t)));
    }

    /// <summary>Every theme dictionary under `root`, with its theme's name (merged ones too, as
    /// the controls' own resources are).</summary>
    private static IEnumerable<(string Theme, ResourceDictionary Dict)> ThemeDictionaries(ResourceDictionary root, int depth = 0)
    {
        if (depth > 6) { yield break; }
        foreach (var (key, value) in root.ThemeDictionaries)
        {
            if (key is string theme && theme != "HighContrast" && value is ResourceDictionary d) { yield return (theme, d); }
        }
        foreach (var merged in root.MergedDictionaries)
        {
            foreach (var found in ThemeDictionaries(merged, depth + 1)) { yield return found; }
        }
    }
}
