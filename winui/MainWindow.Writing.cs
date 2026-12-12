using System.Text;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Email;

/// <summary>Writing a message: its look (bold, italic, struck, lists, links, pictures), the
/// names suggested as an address is typed, Check names, My templates, importance and a read
/// receipt. The text goes to the engine with its light marks (**bold**, *italic*, ~~struck~~,
/// - lists, 1. lists, [text](link), ![name](cid:…)), which it turns into the HTML it sends.</summary>
public sealed partial class MainWindow
{
    /// <summary>The pictures put in the text: the place-holder shown for each, and its cid.</summary>
    private readonly Dictionary<string, (string Name, string Cid)> _pictures = new();
    private bool _fillingBody;
    private ToggleButton? _important, _receipt;

    // ---- The text and its marks ----

    /// <summary>The message's text as the engine has it, put in the editor (plain: its look
    /// starts again from what's typed here).</summary>
    private void SetBodyText(string text)
    {
        _fillingBody = true;
        _pictures.Clear();
        ComposeBody.Document.SetText(TextSetOptions.None, text.Replace("\r\n", "\n").Replace('\n', '\r'));
        _fillingBody = false;
        if (_important is not null) { _important.IsChecked = false; }
        if (_receipt is not null) { _receipt.IsChecked = false; }
    }

    /// <summary>The editor's text with its marks; <paramref name="marks"/> says whether it has
    /// any (plain text is sent as it is, so a lone * someone typed stays a *).</summary>
    private string BodyMarkup(out bool marks)
    {
        var doc = ComposeBody.Document;
        doc.GetText(TextGetOptions.None, out var all);
        if (all.EndsWith('\r')) { all = all[..^1]; }
        var sb = new StringBuilder();
        var styled = false;
        var number = 0;
        var pos = 0;
        var paragraphs = all.Split('\r');
        for (var i = 0; i < paragraphs.Length; i++)
        {
            var para = paragraphs[i];
            var end = pos + para.Length;
            var list = doc.GetRange(pos, pos).ParagraphFormat.ListType;
            if (list == MarkerType.Bullet)
            {
                sb.Append("- ");
                styled = true;
                number = 0;
            }
            else if (list is not (MarkerType.None or MarkerType.Undefined))
            {
                number++;
                sb.Append(number).Append(". ");
                styled = true;
            }
            else
            {
                number = 0;
            }
            // The paragraph's runs of one look.
            var at = pos;
            while (at < end)
            {
                var run = doc.GetRange(at, at + 1);
                run.Expand(TextRangeUnit.CharacterFormat);
                var from = Math.Max(run.StartPosition, at);
                var to = Math.Min(run.EndPosition, end);
                if (to <= from) { to = from + 1; }
                if (to > all.Length) { to = all.Length; }
                if (to <= from) { break; }
                var piece = all[from..to];
                var f = run.CharacterFormat;
                if (f.Bold == FormatEffect.On) { piece = Wrap(piece, "**"); styled = true; }
                else if (f.Italic == FormatEffect.On) { piece = Wrap(piece, "*"); styled = true; }
                if (f.Strikethrough == FormatEffect.On) { piece = Wrap(piece, "~~"); styled = true; }
                sb.Append(piece);
                at = to;
            }
            pos = end + 1;
            if (i < paragraphs.Length - 1) { sb.Append('\n'); }
        }
        var text = sb.ToString();
        foreach (var (shown, picture) in _pictures)
        {
            if (!text.Contains(shown, StringComparison.Ordinal)) { continue; }
            text = text.Replace(shown, $"![{picture.Name}](cid:{picture.Cid})", StringComparison.Ordinal);
            styled = true;
        }
        // Links and headings typed as marks count too.
        marks = styled || text.Contains("](", StringComparison.Ordinal);
        return text;
    }

    /// <summary>Marks around a piece, its spaces left outside them (a mark next to a space
    /// isn't read as one).</summary>
    private static string Wrap(string piece, string mark)
    {
        var core = piece.Trim(' ');
        if (core.Length == 0) { return piece; }
        var lead = piece.Length - piece.TrimStart(' ').Length;
        var trail = piece.Length - piece.TrimEnd(' ').Length;
        return new string(' ', lead) + mark + core + mark + new string(' ', trail);
    }

    private void ComposeBody_TextChanged(object sender, RoutedEventArgs e)
    {
        if (_fillingBody || _fillingCompose || _composeId is null) { return; }
        _composeTimer.Stop();
        _composeTimer.Start();
    }

    /// <summary>A change of look: sent with the text, as a change of text is.</summary>
    private void LookChanged()
    {
        if (_composeId is null) { return; }
        _composeTimer.Stop();
        _composeTimer.Start();
    }

    // ---- The bar over the text ----

    private void BuildFormatBar()
    {
        Button Tool(string glyph, string tip, Action act, string? text = null)
        {
            var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            face.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14 });
            if (text is not null) { face.Children.Add(new TextBlock { Text = text }); }
            var b = new Button { Content = face, Padding = new Thickness(8, 4, 8, 4), Background = null, BorderThickness = new Thickness(0) };
            ToolTipService.SetToolTip(b, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { act(); ComposeBody.Focus(FocusState.Programmatic); };
            return b;
        }
        void Separator() => FormatBar.Children.Add(new Border { Width = 1, Margin = new Thickness(4, 6, 4, 6), Background = Res("DividerStrokeColorDefaultBrush") });
        var sel = () => ComposeBody.Document.Selection;
        FormatBar.Children.Add(Tool("", "Grassetto (Ctrl+B)", () => { sel().CharacterFormat.Bold = FormatEffect.Toggle; LookChanged(); }));
        FormatBar.Children.Add(Tool("", "Corsivo (Ctrl+I)", () => { sel().CharacterFormat.Italic = FormatEffect.Toggle; LookChanged(); }));
        FormatBar.Children.Add(Tool("", "Barrato", () => { sel().CharacterFormat.Strikethrough = FormatEffect.Toggle; LookChanged(); }));
        AddColorTools(FormatBar.Children.Count);
        Separator();
        FormatBar.Children.Add(Tool("", "Elenco puntato", () =>
        {
            var p = sel().ParagraphFormat;
            p.ListType = p.ListType == MarkerType.Bullet ? MarkerType.None : MarkerType.Bullet;
            LookChanged();
        }));
        FormatBar.Children.Add(Tool("", "Elenco numerato", () =>
        {
            var p = sel().ParagraphFormat;
            if (p.ListType == MarkerType.Arabic) { p.ListType = MarkerType.None; }
            else
            {
                p.ListType = MarkerType.Arabic;
                p.ListStyle = MarkerStyle.Period;
            }
            LookChanged();
        }));
        Separator();
        FormatBar.Children.Add(Tool("", "Inserisci un link", async () => await InsertLink()));
        FormatBar.Children.Add(Tool("", "Inserisci un'immagine nel testo", async () => await InsertPicture()));
        var templates = Tool("", "I miei modelli", () => { }, "Modelli");
        templates.Click += async (_, _) => await ShowTemplates(templates);
        FormatBar.Children.Add(templates);
        Separator();
        FormatBar.Children.Add(Tool("", "Controlla i nomi scritti in A, Cc e Ccn", async () => await CheckNames(), "Controlla nomi"));
        _important = new ToggleButton { Content = new FontIcon { Glyph = "", FontSize = 14 }, Padding = new Thickness(8, 4, 8, 4) };
        ToolTipService.SetToolTip(_important, "Priorità alta");
        _important.Click += async (_, _) => await ComposeOption("importance", _important.IsChecked == true ? "high" : "normal");
        _receipt = new ToggleButton { Content = new FontIcon { Glyph = "", FontSize = 14 }, Padding = new Thickness(8, 4, 8, 4) };
        ToolTipService.SetToolTip(_receipt, "Chiedi la conferma di lettura");
        _receipt.Click += async (_, _) => await ComposeOption("readReceipt", _receipt.IsChecked == true);
        FormatBar.Children.Add(_important);
        FormatBar.Children.Add(_receipt);
        AddSecurityTool();
        foreach (var box in new[] { ComposeTo, ComposeCc, ComposeBcc }) { WatchAddresses(box); }
    }

    private async Task ComposeOption(string key, JsonNode value)
    {
        if (_host is null || _composeId is null) { return; }
        try
        {
            await _host.Run("compose.update", new JsonObject { [key] = value });
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
    }

    /// <summary>A link: the selected words (or the address) and where it goes, written as a mark.</summary>
    private async Task InsertLink()
    {
        var doc = ComposeBody.Document;
        doc.Selection.GetText(TextGetOptions.None, out var chosen);
        chosen = chosen.TrimEnd('\r');
        var words = new TextBox { Header = "Testo da mostrare", Text = chosen };
        var url = new TextBox { Header = "Indirizzo", PlaceholderText = "https://…" };
        var panel = new StackPanel { Spacing = 12, Width = 360 };
        panel.Children.Add(words);
        panel.Children.Add(url);
        var dialog = new ContentDialog
        {
            Title = "Inserisci un link",
            Content = panel,
            PrimaryButtonText = "Inserisci",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
        var address = url.Text.Trim();
        if (address.Length == 0) { return; }
        if (!address.Contains(':', StringComparison.Ordinal)) { address = address.Contains('@') ? "mailto:" + address : "https://" + address; }
        var shown = words.Text.Trim().Length > 0 ? words.Text.Trim() : address;
        // A link of the editor's own: the text shown, the address behind it (sent with the styles).
        doc.Selection.SetText(TextSetOptions.None, shown);
        doc.Selection.Link = "\"" + address.Replace("\"", "%22", StringComparison.Ordinal) + "\"";
        doc.Selection.Collapse(false);
        LookChanged();
    }

    /// <summary>A picture into the text where the cursor is: sent with the message, shown here
    /// by its name.</summary>
    private async Task InsertPicture()
    {
        if (_host is null || _composeId is null) { return; }
        var path = await PickOpen(".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp");
        if (path is null) { return; }
        try
        {
            var answer = await _host.Run("compose.insertPicture", new JsonObject { ["path"] = path, ["insert"] = false });
            if (answer?["cid"]?.GetValue<string>() is not { Length: > 0 } cid) { return; }
            var name = Path.GetFileName(path).Replace("]", "", StringComparison.Ordinal).Replace("[", "", StringComparison.Ordinal);
            var shown = $"⟦Immagine: {name}⟧";
            for (var n = 2; _pictures.ContainsKey(shown); n++) { shown = $"⟦Immagine: {name} ({n})⟧"; }
            _pictures[shown] = (name, cid);
            var sel = ComposeBody.Document.Selection;
            sel.SetText(TextSetOptions.None, shown);
            sel.CharacterFormat.Bold = FormatEffect.Off;
            sel.CharacterFormat.Italic = FormatEffect.Off;
            sel.Collapse(false);
            LookChanged();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
    }

    // ---- My templates ----

    private async Task ShowTemplates(FrameworkElement at)
    {
        if (_host is null) { return; }
        var menu = new MenuFlyout();
        JsonArray list;
        try
        {
            list = (await _host.Run("templates.list"))?["templates"]?.AsArray() ?? new JsonArray();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        foreach (var t in list)
        {
            var title = t?["title"]?.GetValue<string>() ?? "";
            var text = t?["text"]?.GetValue<string>() ?? "";
            var item = new MenuFlyoutItem { Text = title };
            item.Click += (_, _) =>
            {
                var sel = ComposeBody.Document.Selection;
                sel.SetText(TextSetOptions.None, text.Replace("\r\n", "\n").Replace('\n', '\r'));
                sel.Collapse(false);
                LookChanged();
            };
            menu.Items.Add(item);
        }
        if (list.Count == 0) { menu.Items.Add(new MenuFlyoutItem { Text = "Nessun modello", IsEnabled = false }); }
        menu.Items.Add(new MenuFlyoutSeparator());
        var save = new MenuFlyoutItem { Text = "Salva come modello…", Icon = new FontIcon { Glyph = "" } };
        save.Click += async (_, _) => await SaveTemplate();
        menu.Items.Add(save);
        if (list.Count > 0)
        {
            var remove = new MenuFlyoutSubItem { Text = "Elimina un modello", Icon = new FontIcon { Glyph = "" } };
            foreach (var t in list)
            {
                var title = t?["title"]?.GetValue<string>() ?? "";
                var item = new MenuFlyoutItem { Text = title };
                item.Click += async (_, _) =>
                {
                    if (!await Confirm("Eliminare il modello?", $"«{title}» non sarà più tra i tuoi modelli.", "Elimina")) { return; }
                    await Run("templates.remove", new JsonObject { ["title"] = title });
                };
                remove.Items.Add(item);
            }
            menu.Items.Add(remove);
        }
        menu.ShowAt(at);
    }

    /// <summary>The text selected (or all of it) kept as a template, under a title.</summary>
    private async Task SaveTemplate()
    {
        var doc = ComposeBody.Document;
        doc.Selection.GetText(TextGetOptions.None, out var chosen);
        if (chosen.Trim().Length == 0) { doc.GetText(TextGetOptions.None, out chosen); }
        chosen = chosen.TrimEnd('\r').Replace('\r', '\n');
        if (chosen.Trim().Length == 0) { Say("Scrivi prima il testo del modello.", false); return; }
        var title = new TextBox { Header = "Nome del modello", PlaceholderText = "per esempio Saluti, Indirizzo, Orari…", Width = 360 };
        var dialog = new ContentDialog
        {
            Title = "Salva come modello",
            Content = title,
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || title.Text.Trim().Length == 0) { return; }
        await Run("templates.save", new JsonObject { ["title"] = title.Text.Trim(), ["text"] = chosen });
        Say($"Modello «{title.Text.Trim()}» salvato.", false);
    }

    // ---- Names ----

    /// <summary>Check names: each name typed in To, Cc and Bcc looked up in People; one person is
    /// put in, several are picked from.</summary>
    private async Task CheckNames()
    {
        if (_host is null || _composeId is null) { return; }
        await SyncCompose();
        try
        {
            var answer = await _host.Run("compose.checkNames");
            foreach (var s in answer?["several"]?.AsArray() ?? new JsonArray())
            {
                var field = s?["field"]?.GetValue<string>() ?? "to";
                var typed = s?["typed"]?.GetValue<string>() ?? "";
                var people = s?["people"]?.AsArray() ?? new JsonArray();
                var pick = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 320 };
                foreach (var p in people)
                {
                    var name = p?["name"]?.GetValue<string>() ?? "";
                    var email = p?["email"]?.GetValue<string>() ?? "";
                    pick.Items.Add(new ListViewItem { Content = name.Length > 0 ? $"{name} <{email}>" : email, Tag = (name, email) });
                }
                if (pick.Items.Count > 0) { pick.SelectedIndex = 0; }
                var dialog = new ContentDialog
                {
                    Title = $"Chi è «{typed}»?",
                    Content = pick,
                    PrimaryButtonText = "Scegli",
                    CloseButtonText = "Lascia così",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = DialogRoot,
                    RequestedTheme = DialogTheme,
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary || pick.SelectedItem is not ListViewItem { Tag: (string n, string e) }) { continue; }
                await _host.Run("compose.pickName", new JsonObject { ["field"] = field, ["typed"] = typed, ["email"] = e, ["name"] = n });
            }
            var none = (answer?["none"]?.AsArray() ?? new JsonArray()).Select(x => x?["typed"]?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList();
            if (none.Count > 0) { Say("Non trovati tra le persone: " + string.Join(", ", none), false); }
            else if ((answer?["resolved"]?.GetValue<int>() ?? 0) > 0) { Say("Nomi controllati.", false); }
            await ReloadRecipients();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
        }
    }

    /// <summary>To, Cc and Bcc as the engine has them now (after Check names).</summary>
    private async Task ReloadRecipients()
    {
        if (_host is null) { return; }
        var c = (await _host.State())?["compose"];
        if (c is null) { return; }
        _fillingCompose = true;
        ComposeTo.Text = c["to"]?.GetValue<string>() ?? ComposeTo.Text;
        ComposeCc.Text = c["cc"]?.GetValue<string>() ?? ComposeCc.Text;
        ComposeBcc.Text = c["bcc"]?.GetValue<string>() ?? ComposeBcc.Text;
        _fillingCompose = false;
    }

    // ---- Names suggested as an address is typed ----

    private Popup? _suggestPopup;
    private ListView? _suggestList;
    private TextBox? _suggestFor;
    private int _suggestAsked;

    private void WatchAddresses(TextBox box)
    {
        box.TextChanged += async (_, _) => await Suggest(box);
        box.LostFocus += (_, _) =>
        {
            // A click on a suggestion comes after the box loses focus: closed a moment later.
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (_suggestList?.FocusState is FocusState.Unfocused or null) { CloseSuggestions(); }
            });
        };
        box.PreviewKeyDown += (_, e) =>
        {
            if (_suggestPopup?.IsOpen != true || _suggestFor != box || _suggestList is null) { return; }
            switch (e.Key)
            {
                case VirtualKey.Down:
                    _suggestList.SelectedIndex = Math.Min(_suggestList.SelectedIndex + 1, _suggestList.Items.Count - 1);
                    e.Handled = true;
                    break;
                case VirtualKey.Up:
                    _suggestList.SelectedIndex = Math.Max(_suggestList.SelectedIndex - 1, 0);
                    e.Handled = true;
                    break;
                case VirtualKey.Enter or VirtualKey.Tab when _suggestList.SelectedItem is ListViewItem { Tag: string address }:
                    PutAddress(box, address);
                    e.Handled = true;
                    break;
                case VirtualKey.Escape:
                    CloseSuggestions();
                    e.Handled = true;
                    break;
            }
        };
    }

    /// <summary>The part of the box being typed: after the last comma or semicolon.</summary>
    private static (int Start, string Typed) LastPart(string text)
    {
        var start = Math.Max(text.LastIndexOf(','), text.LastIndexOf(';')) + 1;
        return (start, text[start..].Trim());
    }

    private async Task Suggest(TextBox box)
    {
        if (_fillingCompose || _host is null || _composeId is null || box.FocusState == FocusState.Unfocused) { return; }
        var (_, typed) = LastPart(box.Text);
        if (typed.Length < 2 || typed.Contains('<', StringComparison.Ordinal))
        {
            CloseSuggestions();
            return;
        }
        var asked = ++_suggestAsked;
        JsonArray found;
        try
        {
            found = (await _host.Run("contacts.suggest", new JsonObject { ["query"] = typed, ["limit"] = 8 }))?.AsArray() ?? new JsonArray();
        }
        catch (EngineException)
        {
            return;
        }
        // An answer to an older question, once more was typed: left out.
        if (asked != _suggestAsked) { return; }
        if (found.Count == 0)
        {
            CloseSuggestions();
            return;
        }
        if (_suggestPopup is null || _suggestList is null)
        {
            _suggestList = new ListView { SelectionMode = ListViewSelectionMode.Single, MaxHeight = 280, MinWidth = 320 };
            _suggestList.ItemClick += (_, e) =>
            {
                if (e.ClickedItem is ListViewItem { Tag: string address } && _suggestFor is not null) { PutAddress(_suggestFor, address); }
            };
            _suggestList.IsItemClickEnabled = true;
            _suggestPopup = new Popup
            {
                Child = new Border
                {
                    Child = _suggestList,
                    Background = Res("AcrylicInAppFillColorDefaultBrush"),
                    BorderBrush = Res("SurfaceStrokeColorFlyoutBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(4),
                },
            };
        }
        _suggestList.Items.Clear();
        foreach (var f in found)
        {
            var name = f?["name"]?.GetValue<string>() ?? "";
            var email = f?["email"]?.GetValue<string>() ?? "";
            var address = f?["address"]?.GetValue<string>() ?? email;
            var face = new StackPanel();
            face.Children.Add(new TextBlock { Text = name.Length > 0 ? name : email });
            if (name.Length > 0) { face.Children.Add(new TextBlock { Text = email, Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.75 }); }
            _suggestList.Items.Add(new ListViewItem { Content = face, Tag = address });
        }
        _suggestList.SelectedIndex = 0;
        _suggestFor = box;
        var where = box.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, box.ActualHeight + 2));
        _suggestPopup.XamlRoot = box.XamlRoot;
        _suggestPopup.HorizontalOffset = where.X;
        _suggestPopup.VerticalOffset = where.Y;
        if (_suggestList.Parent is Border b) { b.MinWidth = Math.Max(320, box.ActualWidth); }
        _suggestPopup.IsOpen = true;
    }

    /// <summary>A suggestion picked: in place of what was typed, with a comma for the next.</summary>
    private void PutAddress(TextBox box, string address)
    {
        var (start, _) = LastPart(box.Text);
        var before = box.Text[..start].TrimEnd();
        box.Text = (before.Length > 0 ? before + " " : "") + address + ", ";
        box.SelectionStart = box.Text.Length;
        CloseSuggestions();
        box.Focus(FocusState.Programmatic);
    }

    private void CloseSuggestions()
    {
        if (_suggestPopup is not null) { _suggestPopup.IsOpen = false; }
    }
}
