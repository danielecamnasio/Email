using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>Impostazioni › Documenti: the name on comments and tracked changes, what a new document
/// is (paper, font, size), the format saved first, and how a document opens (zoom, ¶ marks, the
/// navigation pane). Kept in the app's settings; the open document takes them as they change.</summary>
public sealed partial class MainWindow
{
    private FrameworkElement DocumentsSettingsPage()
    {
        var panel = new StackPanel { Spacing = 12, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };

        panel.Children.Add(Heading("Autore"));
        var author = new TextBox { Header = "Nome nei commenti e nelle revisioni", Text = _look.DocAuthor, PlaceholderText = Environment.UserName };
        author.LostFocus += async (_, _) => { _look.DocAuthor = author.Text.Trim(); _look.Save(); await DocApplySettings(); };
        panel.Children.Add(author);

        panel.Children.Add(Heading("Nuovi documenti"));
        var paper = new ComboBox { Header = "Formato della carta", MinWidth = 220 };
        foreach (var (code, label) in new[] { ("A4", "A4 (21 × 29,7 cm)"), ("A5", "A5 (14,8 × 21 cm)"), ("A3", "A3 (29,7 × 42 cm)"), ("Letter", "Lettera (21,6 × 27,9 cm)") })
        {
            paper.Items.Add(new ComboBoxItem { Content = label, Tag = code, IsSelected = _look.DocPaper == code });
        }
        paper.SelectionChanged += (_, _) => { if (paper.SelectedItem is ComboBoxItem { Tag: string c }) { _look.DocPaper = c; _look.Save(); } };
        panel.Children.Add(paper);
        var fonts = new List<string> { "Predefinito" };
        fonts.AddRange(SlideFonts);
        var font = new ComboBox { Header = "Carattere del testo", IsEditable = true, MinWidth = 220, ItemsSource = fonts, Text = _look.DocFont.Length > 0 ? _look.DocFont : "Predefinito" };
        void SaveFont(string f) { _look.DocFont = f == "Predefinito" ? "" : f.Trim(); _look.Save(); }
        font.SelectionChanged += (_, _) => { if (font.SelectedItem is string f) { SaveFont(f); } };
        font.TextSubmitted += (_, e) => SaveFont(e.Text);
        panel.Children.Add(font);
        var size = new NumberBox { Header = "Dimensione (punti)", Minimum = 6, Maximum = 72, Value = _look.DocFontSize, SmallChange = 0.5, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
        size.ValueChanged += (_, _) => { if (!double.IsNaN(size.Value)) { _look.DocFontSize = size.Value; _look.Save(); } };
        panel.Children.Add(size);
        panel.Children.Add(Note("Valgono per i documenti che crei da ora; quelli già aperti restano come sono."));

        panel.Children.Add(Heading("Salvataggio"));
        var format = new ComboBox { Header = "Formato proposto in Salva con nome", MinWidth = 220 };
        foreach (var (code, label) in new[] { (".docx", "Documento di Word (.docx)"), (".odt", "Testo OpenDocument (.odt)"), (".rtf", "Rich Text Format (.rtf)"), (".txt", "Testo semplice (.txt)") })
        {
            format.Items.Add(new ComboBoxItem { Content = label, Tag = code, IsSelected = _look.DocFormat == code });
        }
        format.SelectionChanged += (_, _) => { if (format.SelectedItem is ComboBoxItem { Tag: string c }) { _look.DocFormat = c; _look.Save(); } };
        panel.Children.Add(format);

        panel.Children.Add(Heading("Visualizzazione"));
        var zoom = new ComboBox { Header = "Zoom all'apertura", MinWidth = 160 };
        foreach (var z in new[] { 75, 100, 125, 150 })
        {
            zoom.Items.Add(new ComboBoxItem { Content = $"{z}%", Tag = z, IsSelected = Math.Abs(_look.DocZoom - z) < 0.5 });
        }
        zoom.SelectionChanged += (_, _) => { if (zoom.SelectedItem is ComboBoxItem { Tag: int z }) { _look.DocZoom = z; _look.Save(); } };
        panel.Children.Add(zoom);
        var marks = new ToggleSwitch { Header = "Mostra i segni di paragrafo (¶) e gli spazi", IsOn = _look.DocMarks, OnContent = "Sì", OffContent = "No" };
        marks.Toggled += async (_, _) => { _look.DocMarks = marks.IsOn; _look.Save(); await DocRun("view.marks", new JsonObject { ["value"] = marks.IsOn }); };
        panel.Children.Add(marks);
        var nav = new ToggleSwitch { Header = "Apri con il riquadro di spostamento", IsOn = _look.DocNavigation, OnContent = "Sì", OffContent = "No" };
        nav.Toggled += (_, _) => { _look.DocNavigation = nav.IsOn; _look.Save(); };
        panel.Children.Add(nav);
        return panel;
    }
}
