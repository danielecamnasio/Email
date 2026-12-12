using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>People: the contacts, searched, one shown in full with what can be done with it
/// (write to them, change, delete), and the form to add or change one.</summary>
public sealed partial class MainWindow
{
    private ListView? _peopleList;
    private StackPanel? _personCard;
    private TextBox? _peopleSearch;
    private List<JsonNode> _people = new();

    private FrameworkElement BuildPeople()
    {
        var root = new Grid { RowSpacing = 4, ColumnSpacing = 16 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340), MinWidth = 220 });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 280 });

        var bar = ModuleRibbon(new[]
        {
            ("Home", new[]
            {
                ("Nuovo", new[] { new RibbonItem("Nuovo contatto", "\uE8FA", () => EditContact(null)) }),
                ("Comunica", new[] { new RibbonItem("Scrivi un messaggio", "\uE715", WriteToPerson) }),
                ("Azioni", new[]
                {
                    new RibbonItem("Modifica", "\uE70F", () => Person(PickedUid()) is { } p ? EditContact(p) : Task.CompletedTask, Small: true),
                    new RibbonItem("Elimina", "\uE74D", DeletePerson, Small: true),
                }),
                ("Trova", new[]
                {
                    new RibbonItem("Tutto con questa persona", "\uE77B", PersonActivity, Tip: "Conversazioni, file, riunioni e link con la persona scelta"),
                    new RibbonItem("Rubrica dell'organizzazione", "\uE716", SearchDirectory, Small: true, Tip: "Cerca nella rubrica di Exchange o Microsoft 365"),
                }),
                ("Stampa", new[] { new RibbonItem("Stampa", "\uE749", PrintPeople, Tip: "Salva la persona scelta (o tutte) in PDF") }),
            }),
        });
        Grid.SetColumnSpan(bar, 2);
        root.Children.Add(bar);

        var left = new Grid { RowSpacing = 8 };
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _peopleSearch = new TextBox { PlaceholderText = "Cerca tra le persone" };
        _peopleSearch.TextChanged += async (_, _) => await LoadPeople();
        left.Children.Add(_peopleSearch);
        _peopleList = new ListView { SelectionMode = ListViewSelectionMode.Single };
        _peopleList.SelectionChanged += (_, _) => ShowPerson(_peopleList.SelectedItem as ListViewItem);
        Grid.SetRow(_peopleList, 1);
        left.Children.Add(_peopleList);
        Grid.SetRow(left, 1);
        root.Children.Add(left);
        // The border between the list and the card is dragged, as Mail's panes.
        var handle = new Views.PaneSplitter(root, root.ColumnDefinitions[0], root.ColumnDefinitions[1]) { Margin = new Thickness(0, 0, -13, 0) };
        Grid.SetRow(handle, 1);
        root.Children.Add(handle);

        _personCard = new StackPanel { Spacing = 12, Padding = new Thickness(8, 0, 0, 0) };
        var scroll = new ScrollViewer { Content = _personCard };
        Grid.SetRow(scroll, 1);
        Grid.SetColumn(scroll, 1);
        root.Children.Add(scroll);
        return root;
    }

    private async Task LoadPeople()
    {
        if (_host is null || _peopleList is null) { return; }
        var picked = (_peopleList.SelectedItem as ListViewItem)?.Tag as string;
        try
        {
            var q = _peopleSearch?.Text.Trim() ?? "";
            var r = await _host.Run("contact.list", q.Length > 0 ? new JsonObject { ["query"] = q } : null);
            _people = (r?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(n => n.DeepClone()).ToList();
        }
        catch (EngineException e)
        {
            Say(e.Message, true);
            return;
        }
        _peopleList.Items.Clear();
        foreach (var p in _people.OrderBy(p => p["name"]?.GetValue<string>(), StringComparer.CurrentCultureIgnoreCase))
        {
            var name = p["name"]?.GetValue<string>() ?? "";
            var line = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 6, 0, 6) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.Children.Add(new PersonPicture { DisplayName = name, Width = 32, Height = 32 });
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
            var sub = string.Join(" · ", new[] { p["title"]?.GetValue<string>(), p["org"]?.GetValue<string>() }.Where(x => !string.IsNullOrEmpty(x)));
            if (sub.Length == 0) { sub = p["emails"]?[0]?["value"]?.GetValue<string>() ?? ""; }
            text.Children.Add(new TextBlock { Text = sub, Style = TextStyle("CaptionTextBlockStyle"), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(text, 1);
            line.Children.Add(text);
            _peopleList.Items.Add(new ListViewItem { Content = line, Tag = p["uid"]?.GetValue<string>() });
        }
        var again = _peopleList.Items.OfType<ListViewItem>().FirstOrDefault(i => (string?)i.Tag == picked)
            ?? _peopleList.Items.OfType<ListViewItem>().FirstOrDefault();
        _peopleList.SelectedItem = again;
        ShowPerson(again);
    }

    private JsonNode? Person(string? uid) => _people.FirstOrDefault(p => p["uid"]?.GetValue<string>() == uid);

    private void ShowPerson(ListViewItem? item)
    {
        if (_personCard is null) { return; }
        _personCard.Children.Clear();
        var p = Person(item?.Tag as string);
        if (p is null)
        {
            _personCard.Children.Add(new TextBlock { Text = _people.Count == 0 ? "Nessun contatto. Aggiungine uno con Nuovo contatto." : "Scegli una persona.", Opacity = 0.7 });
            return;
        }
        var name = p["name"]?.GetValue<string>() ?? "";
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        head.Children.Add(new PersonPicture { DisplayName = name, Width = 72, Height = 72 });
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(new TextBlock { Text = name, Style = TextStyle("SubtitleTextBlockStyle") });
        var sub = string.Join(" · ", new[] { p["title"]?.GetValue<string>(), p["org"]?.GetValue<string>() }.Where(x => !string.IsNullOrEmpty(x)));
        if (sub.Length > 0) { who.Children.Add(new TextBlock { Text = sub, Opacity = 0.8 }); }
        head.Children.Add(who);
        _personCard.Children.Add(head);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var email = p["emails"]?[0]?["value"]?.GetValue<string>();
        if (email is { Length: > 0 })
        {
            actions.Children.Add(ToolButton("", "Scrivi un messaggio", async () =>
            {
                await SwitchModule("mail");
                await Run("mail.new", new JsonObject { ["to"] = $"{name} <{email}>" });
            }, accent: true));
        }
        actions.Children.Add(ToolButton("", "Modifica", () => EditContact(p)));
        actions.Children.Add(ToolButton("", "Elimina", async () =>
        {
            if (await Confirm("Eliminare il contatto?", $"{name} verrà tolto dalle persone.", "Elimina"))
            {
                await Run("contact.delete", new JsonObject { ["uid"] = p["uid"]?.GetValue<string>() });
                await LoadPeople();
            }
        }));
        _personCard.Children.Add(actions);

        void Field(string label, IEnumerable<string> values)
        {
            var list = values.Where(v => v.Length > 0).ToList();
            if (list.Count == 0) { return; }
            var block = new StackPanel { Spacing = 2 };
            block.Children.Add(new TextBlock { Text = label, Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.8 });
            foreach (var v in list) { block.Children.Add(new TextBlock { Text = v, IsTextSelectionEnabled = true }); }
            _personCard.Children.Add(block);
        }
        string Kind(string? k) => k switch { "work" => " (lavoro)", "home" => " (casa)", "cell" => " (cellulare)", "fax" => " (fax)", _ => "" };
        Field("Posta elettronica", (p["emails"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(e => (e["value"]?.GetValue<string>() ?? "") + Kind(e["kind"]?.GetValue<string>())));
        Field("Telefono", (p["phones"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(e => (e["value"]?.GetValue<string>() ?? "") + Kind(e["kind"]?.GetValue<string>())));
        Field("Azienda", new[] { p["org"]?.GetValue<string>() ?? "" });
        Field("Ruolo", new[] { p["title"]?.GetValue<string>() ?? "" });
        Field("Account", new[] { p["account"]?.GetValue<string>() ?? "" });
    }

    /// <summary>A new contact (<paramref name="p"/> null) or one to change.</summary>
    private async Task EditContact(JsonNode? p)
    {
        string V(string k) => p?[k]?.GetValue<string>() ?? "";
        string Values(string k) => string.Join(", ", (p?[k]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(e => e["value"]?.GetValue<string>() ?? ""));
        var name = new TextBox { Header = "Nome e cognome", Text = V("name") };
        var emails = new TextBox { Header = "Posta elettronica (più indirizzi separati da virgola)", Text = Values("emails") };
        var phones = new TextBox { Header = "Telefono (più numeri separati da virgola)", Text = Values("phones") };
        var org = new TextBox { Header = "Azienda", Text = V("org") };
        var title = new TextBox { Header = "Ruolo", Text = V("title") };
        var note = new TextBox { Header = "Note", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, PlaceholderText = p is null ? "" : "Lascia vuoto per non cambiarle" };
        var form = new StackPanel { Spacing = 10, Width = 420 };
        foreach (var box in new[] { name, emails, phones, org, title, note }) { form.Children.Add(box); }
        var dialog = new ContentDialog
        {
            Title = p is null ? "Nuovo contatto" : "Modifica contatto",
            Content = new ScrollViewer { Content = form, MaxHeight = 560 },
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
        var n = name.Text.Trim();
        if (n.Length == 0) { n = emails.Text.Split(',')[0].Trim(); }
        if (n.Length == 0) { Say("Scrivi almeno il nome o un indirizzo.", true); return; }
        var args = new JsonObject
        {
            ["name"] = n,
            ["emails"] = emails.Text.Trim(),
            ["phones"] = new JsonArray(phones.Text.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()),
            ["org"] = org.Text.Trim(),
            ["title"] = title.Text.Trim(),
        };
        if (note.Text.Trim().Length > 0 || p is null) { args["note"] = note.Text; }
        if (p is null)
        {
            await Run("contact.create", args);
        }
        else
        {
            args["uid"] = p["uid"]?.GetValue<string>();
            await Run("contact.update", args);
        }
        await LoadPeople();
    }

    private async Task PrintPeople()
    {
        var path = await PickSave("Persone", "PDF", ".pdf");
        if (path is null) { return; }
        var picked = (_peopleList?.SelectedItem as ListViewItem)?.Tag as string;
        if (picked is not null)
        {
            await Run("contact.exportPdf", new JsonObject { ["uid"] = picked, ["path"] = path });
        }
        else
        {
            await Run("people.exportPdf", new JsonObject { ["path"] = path });
        }
        await OpenFile(path);
    }

    private string? PickedUid() => (_peopleList?.SelectedItem as ListViewItem)?.Tag as string;

    private async Task WriteToPerson()
    {
        if (Person(PickedUid()) is not { } p) { Say("Scegli prima una persona.", false); return; }
        var email = p["emails"]?[0]?["value"]?.GetValue<string>();
        if (email is not { Length: > 0 }) { Say("Questa persona non ha un indirizzo email.", false); return; }
        await SwitchModule("mail");
        await Run("mail.new", new JsonObject { ["to"] = $"{p["name"]?.GetValue<string>()} <{email}>" });
    }

    private async Task DeletePerson()
    {
        if (Person(PickedUid()) is not { } p) { Say("Scegli prima una persona.", false); return; }
        var name = p["name"]?.GetValue<string>() ?? "";
        if (!await Confirm("Eliminare il contatto?", $"{name} verrà tolto dalle persone.", "Elimina")) { return; }
        await Run("contact.delete", new JsonObject { ["uid"] = p["uid"]?.GetValue<string>() });
        await LoadPeople();
    }
}
