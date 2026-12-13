using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Email;

/// <summary>The contact form: which address book it goes in, then its sections (the person,
/// work, addresses, more, notes) with the list of them on the left. It starts with what's
/// personal (picture, name, personal email, mobile, home address); "Aggiungi" adds the rest,
/// each with its kind. Everything the engine keeps of a card is here, so nothing is lost when one
/// is changed.</summary>
public sealed partial class MainWindow
{
    private static readonly (string Kind, string Label)[] EmailKinds = [("home", "Email personale"), ("work", "Email di lavoro"), ("", "Altra email")];
    private static readonly (string Kind, string Label)[] PhoneKinds =
        [("cell", "Cellulare"), ("home", "Telefono di casa"), ("work", "Telefono di lavoro"), ("fax", "Fax"), ("pager", "Cercapersone"), ("", "Altro telefono")];
    private static readonly (string Kind, string Label)[] ChatKinds = [("home", "Chat personale"), ("work", "Chat di lavoro"), ("", "Altra chat")];
    private static readonly (string Kind, string Label)[] WebKinds = [("home", "Sito personale"), ("work", "Sito di lavoro"), ("", "Altro sito")];
    private static readonly (string Kind, string Label)[] PlaceKinds = [("home", "Indirizzo di casa"), ("work", "Indirizzo di lavoro"), ("", "Altro indirizzo")];

    /// <summary>A value with its kind, as the form keeps it while it's open.</summary>
    private sealed record TypedField(string Kind, TextBox Box);

    /// <summary>An address as the form keeps it.</summary>
    private sealed record PlaceField(string Kind, TextBox Street, TextBox Postcode, TextBox City, TextBox Region, TextBox Country);

    /// <summary>A new contact (<paramref name="p"/> null) or one to change.</summary>
    private async Task EditContact(JsonNode? p)
    {
        if (_host is null) { return; }
        JsonNode? c = null;
        if (p?["uid"]?.GetValue<string>() is { Length: > 0 } uid)
        {
            try { c = await _host.Contact(uid); }
            catch (EngineException e) { Say(e.Message, true); return; }
        }
        string V(string k) => c?[k]?.GetValue<string>() ?? "";
        List<(string Kind, string Value)> Typed(string k) =>
            (c?[k]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().Select(x => (x["kind"]?.GetValue<string>() ?? "", x["value"]?.GetValue<string>() ?? "")).ToList();

        var body = new StackPanel { Spacing = 12, Padding = new Thickness(0, 0, 16, 16) };
        var sections = new List<(string Glyph, string Label, FrameworkElement Head)>();
        TextBlock Section(string glyph, string label)
        {
            var head = new TextBlock { Text = label, Style = TextStyle("SubtitleTextBlockStyle"), Margin = new Thickness(0, sections.Count == 0 ? 0 : 16, 0, 0) };
            if (sections.Count > 0) { body.Children.Add(new Border { Height = 1, Background = Res("DividerStrokeColorDefaultBrush"), Margin = new Thickness(0, 8, 0, 0) }); }
            body.Children.Add(head);
            sections.Add((glyph, label, head));
            return head;
        }
        TextBlock Sub(string text) => new() { Text = text, Style = TextStyle("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 8, 0, 0) };

        // ---- Which address book ----
        ComboBox? book = null;
        var accounts = BookAccounts();
        if (c is null)
        {
            book = new ComboBox { Header = "Salva nella rubrica di", HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var a in accounts)
            {
                book.Items.Add(new ComboBoxItem { Content = BookLine(a, null), Tag = a, IsSelected = a == (_peopleBook ?? accounts.FirstOrDefault()) });
            }
            if (book.SelectedItem is null && book.Items.Count > 0) { book.SelectedIndex = 0; }
        }

        // ---- The person ----
        Section("", "Contatto");
        string? photo = c?["photo"]?.GetValue<string>();
        var photoChanged = false;
        var picture = new PersonPicture { Width = 96, Height = 96, DisplayName = V("name") };
        async void ShowPhoto()
        {
            picture.ProfilePicture = null;
            picture.ProfilePicture = await PhotoImage(photo);
        }
        ShowPhoto();
        var addPhoto = new Button { Content = photo is null ? "Aggiungi foto" : "Cambia foto" };
        var removePhoto = new HyperlinkButton { Content = "Togli la foto", Visibility = photo is null ? Visibility.Collapsed : Visibility.Visible };
        addPhoto.Click += async (_, _) =>
        {
            if (await PickOpen(".jpg", ".jpeg", ".png") is not { } path) { return; }
            var info = new FileInfo(path);
            if (info.Length > 2 * 1024 * 1024) { Say("La foto è troppo grande: scegline una sotto i 2 MB.", true); return; }
            var bytes = await File.ReadAllBytesAsync(path);
            var kind = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpeg";
            photo = $"data:image/{kind};base64,{Convert.ToBase64String(bytes)}";
            photoChanged = true;
            addPhoto.Content = "Cambia foto";
            removePhoto.Visibility = Visibility.Visible;
            ShowPhoto();
        };
        removePhoto.Click += (_, _) =>
        {
            photo = null;
            photoChanged = true;
            addPhoto.Content = "Aggiungi foto";
            removePhoto.Visibility = Visibility.Collapsed;
            ShowPhoto();
        };
        var photoRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        photoRow.Children.Add(picture);
        var photoButtons = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        photoButtons.Children.Add(addPhoto);
        photoButtons.Children.Add(removePhoto);
        photoRow.Children.Add(photoButtons);
        body.Children.Add(photoRow);

        body.Children.Add(Sub("Nome"));
        var given = new TextBox { Header = "Nome", Text = V("given") };
        var family = new TextBox { Header = "Cognome", Text = V("family") };
        // A name with no parts (as written by another program): in Nome, to keep it.
        if (c is not null && given.Text.Length == 0 && family.Text.Length == 0) { given.Text = V("name"); }
        body.Children.Add(Pair(given, family));
        var nameMore = new StackPanel { Spacing = 8 };
        body.Children.Add(nameMore);
        var extraNames = new Dictionary<string, TextBox>();
        void NamePart(string key, string label, string text)
        {
            if (extraNames.ContainsKey(key)) { extraNames[key].Focus(FocusState.Programmatic); return; }
            var box = new TextBox { Header = label, Text = text };
            extraNames[key] = box;
            nameMore.Children.Add(box);
        }
        foreach (var (key, label) in new[] { ("prefix", "Titolo"), ("middle", "Secondo nome"), ("suffix", "Suffisso"), ("nickname", "Soprannome") })
        {
            if (V(key).Length > 0) { NamePart(key, label, V(key)); }
        }
        body.Children.Add(AddMenu("Aggiungi al nome", new[] { ("prefix", "Titolo (dott., avv.…)"), ("middle", "Secondo nome"), ("suffix", "Suffisso (jr., sr.…)"), ("nickname", "Soprannome") },
            k => NamePart(k, k switch { "prefix" => "Titolo", "middle" => "Secondo nome", "suffix" => "Suffisso", _ => "Soprannome" }, "")));

        var emails = TypedSection(body, Sub, "Posta elettronica", EmailKinds, Typed("emails"), "home", "Aggiungi email", "nome@esempio.it");
        var phones = TypedSection(body, Sub, "Telefono", PhoneKinds, Typed("phones"), "cell", "Aggiungi telefono", "+39 …");
        var chats = TypedSection(body, Sub, "Chat", ChatKinds, Typed("ims"), null, "Aggiungi chat", "nome utente");
        var webs = TypedSection(body, Sub, "Siti web", WebKinds, Typed("webPages"), null, "Aggiungi sito web", "https://…");

        // ---- Work ----
        Section("", "Lavoro");
        var org = new TextBox { Header = "Azienda", Text = V("org") };
        var department = new TextBox { Header = "Reparto", Text = V("department") };
        var title = new TextBox { Header = "Ruolo", Text = V("title") };
        var profession = new TextBox { Header = "Professione", Text = V("profession") };
        body.Children.Add(org);
        body.Children.Add(Pair(department, title));
        body.Children.Add(profession);

        // ---- Addresses ----
        Section("", "Indirizzo");
        var places = new List<PlaceField>();
        var placeHost = new StackPanel { Spacing = 12 };
        body.Children.Add(placeHost);
        void Place(string kind, JsonNode? a)
        {
            string A(string k) => a?[k]?.GetValue<string>() ?? "";
            var f = new PlaceField(kind,
                new TextBox { Header = "Via e numero", Text = A("street"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap },
                new TextBox { Header = "CAP", Text = A("postcode") }, new TextBox { Header = "Città", Text = A("city") },
                new TextBox { Header = "Provincia", Text = A("region") }, new TextBox { Header = "Paese", Text = A("country") });
            places.Add(f);
            var block = new StackPanel { Spacing = 8 };
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Sub(LabelOf(PlaceKinds, kind)));
            var remove = RemoveButton(() => { places.Remove(f); placeHost.Children.Remove(block); });
            Grid.SetColumn(remove, 1);
            head.Children.Add(remove);
            block.Children.Add(head);
            block.Children.Add(f.Street);
            block.Children.Add(Pair(f.Postcode, f.City));
            block.Children.Add(Pair(f.Region, f.Country));
            placeHost.Children.Add(block);
        }
        var known = (c?["addresses"]?.AsArray() ?? new JsonArray()).OfType<JsonNode>().ToList();
        foreach (var a in known) { Place(a["kind"]?.GetValue<string>() ?? "", a); }
        if (known.Count == 0) { Place("home", null); }
        body.Children.Add(AddMenu("Aggiungi indirizzo", PlaceKinds.Select(k => (k.Kind, k.Label)).ToArray(), k => Place(k, null)));

        // ---- More ----
        Section("", "Altro");
        CalendarDatePicker Day(string header, string value)
        {
            var d = new CalendarDatePicker { Header = header, FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday, PlaceholderText = "Scegli la data" };
            if (DateTime.TryParseExact(value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)) { d.Date = day; }
            return d;
        }
        var birthday = Day("Compleanno", V("birthday"));
        var anniversary = Day("Anniversario", V("anniversary"));
        body.Children.Add(Pair(birthday, anniversary));
        var categories = new TextBox
        {
            Header = "Categorie (separate da virgola)",
            Text = string.Join(", ", (c?["categories"]?.AsArray() ?? new JsonArray()).Select(x => x?.GetValue<string>() ?? "")),
        };
        body.Children.Add(categories);

        // ---- Notes ----
        Section("", "Note");
        var note = new TextBox { Text = V("note"), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, PlaceholderText = "Scrivi qui le note sul contatto" };
        body.Children.Add(note);

        // ---- The frame: the sections on the left, the form scrolling on the right ----
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var nav = new ListView { SelectionMode = ListViewSelectionMode.Single, Width = 190 };
        foreach (var (glyph, label, _) in sections)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            line.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
            line.Children.Add(new TextBlock { Text = label });
            nav.Items.Add(new ListViewItem { Content = line });
        }
        nav.SelectedIndex = 0;
        // Scrolling moves the mark to the section being read; a section picked scrolls to it.
        var following = false;
        scroll.ViewChanged += (_, _) =>
        {
            var at = 0;
            for (var i = 0; i < sections.Count; i++)
            {
                var y = sections[i].Head.TransformToVisual(scroll).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
                if (y <= 48) { at = i; }
            }
            // At the bottom, the last section is the one shown, however short.
            if (scroll.VerticalOffset >= scroll.ScrollableHeight - 1 && scroll.ScrollableHeight > 0) { at = sections.Count - 1; }
            if (nav.SelectedIndex == at) { return; }
            following = true;
            nav.SelectedIndex = at;
            following = false;
        };
        nav.SelectionChanged += (_, _) =>
        {
            if (following || nav.SelectedIndex < 0 || nav.SelectedIndex >= sections.Count) { return; }
            var head = sections[nav.SelectedIndex].Head;
            var y = head.TransformToVisual(body).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            scroll.ChangeView(null, Math.Max(0, y - 8), null, true);
        };
        var frame = new Grid { ColumnSpacing = 16, Width = 760, Height = 560 };
        frame.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        frame.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        if (book is not null)
        {
            book.Margin = new Thickness(0, 0, 16, 16);
            Grid.SetColumnSpan(book, 2);
            frame.Children.Add(book);
        }
        else if (c?["account"]?.GetValue<string>() is { Length: > 0 } account)
        {
            var where = new TextBlock { Text = "Rubrica di " + BookName(account), Opacity = 0.8, Margin = new Thickness(0, 0, 0, 12) };
            Grid.SetColumnSpan(where, 2);
            frame.Children.Add(where);
        }
        Grid.SetRow(nav, 1);
        frame.Children.Add(nav);
        Grid.SetRow(scroll, 1);
        Grid.SetColumn(scroll, 1);
        frame.Children.Add(scroll);

        var dialog = new ContentDialog
        {
            Title = c is null ? "Nuovo contatto" : "Modifica contatto",
            Content = frame,
            PrimaryButtonText = "Salva",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 900.0;
        dialog.Resources["ContentDialogMaxHeight"] = 800.0;
        if (c?["readOnly"]?.GetValue<bool>() == true)
        {
            dialog.PrimaryButtonText = "";
            dialog.CloseButtonText = "Chiudi";
        }
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }

        // ---- What's saved ----
        JsonArray Values(List<TypedField> list) => new(list.Where(f => f.Box.Text.Trim().Length > 0)
            .Select(f => (JsonNode)new JsonObject { ["value"] = f.Box.Text.Trim(), ["kind"] = f.Kind }).ToArray());
        string Extra(string k) => extraNames.TryGetValue(k, out var b) ? b.Text.Trim() : V(k);
        var first = emails.Select(e => e.Box.Text.Trim()).FirstOrDefault(x => x.Length > 0) ?? "";
        var shown = string.Join(" ", new[] { given.Text.Trim(), family.Text.Trim() }.Where(x => x.Length > 0));
        if (shown.Length == 0) { shown = Extra("nickname"); }
        if (shown.Length == 0) { shown = org.Text.Trim(); }
        if (shown.Length == 0) { shown = first; }
        if (shown.Length == 0) { Say("Scrivi almeno il nome, l'azienda o un indirizzo email.", true); return; }
        string DayOf(CalendarDatePicker d) => d.Date is { } x ? x.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "";
        var args = new JsonObject
        {
            ["name"] = shown,
            ["given"] = given.Text.Trim(),
            ["family"] = family.Text.Trim(),
            ["middle"] = Extra("middle"),
            ["prefix"] = Extra("prefix"),
            ["suffix"] = Extra("suffix"),
            ["nickname"] = Extra("nickname"),
            ["emails"] = Values(emails),
            ["phones"] = Values(phones),
            ["ims"] = Values(chats),
            ["webPages"] = Values(webs),
            ["addresses"] = new JsonArray(places
                .Where(f => new[] { f.Street, f.Postcode, f.City, f.Region, f.Country }.Any(b => b.Text.Trim().Length > 0))
                .Select(f => (JsonNode)new JsonObject
                {
                    ["kind"] = f.Kind, ["street"] = f.Street.Text.Trim(), ["postcode"] = f.Postcode.Text.Trim(),
                    ["city"] = f.City.Text.Trim(), ["region"] = f.Region.Text.Trim(), ["country"] = f.Country.Text.Trim(),
                }).ToArray()),
            ["birthday"] = DayOf(birthday),
            ["anniversary"] = DayOf(anniversary),
            ["org"] = org.Text.Trim(),
            ["department"] = department.Text.Trim(),
            ["title"] = title.Text.Trim(),
            ["profession"] = profession.Text.Trim(),
            ["categories"] = categories.Text,
            ["note"] = note.Text,
        };
        if (photoChanged || c is null) { args["photo"] = photo ?? ""; }
        if (c is null)
        {
            var into = (book?.SelectedItem as ComboBoxItem)?.Tag as string ?? _peopleBook;
            if (into is { Length: > 0 }) { args["account"] = into; }
            await Run("contact.create", args);
        }
        else
        {
            args["uid"] = c["uid"]?.GetValue<string>();
            await Run("contact.update", args);
        }
        await LoadPeople();
    }

    /// <summary>A picture from a data address (data:image/…;base64,…), or null.</summary>
    private static async Task<BitmapImage?> PhotoImage(string? data)
    {
        if (data is not { Length: > 0 } || data.IndexOf("base64,", StringComparison.Ordinal) is not (var at and > 0)) { return null; }
        try
        {
            var bytes = Convert.FromBase64String(data[(at + 7)..]);
            var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            using (var w = new Windows.Storage.Streams.DataWriter(stream))
            {
                w.WriteBytes(bytes);
                await w.StoreAsync();
                w.DetachStream();
            }
            stream.Seek(0);
            var image = new BitmapImage();
            await image.SetSourceAsync(stream);
            return image;
        }
        catch (Exception)
        {
            // Not a picture this can show: the initials stay.
            return null;
        }
    }

    /// <summary>A contact's picture put in `picture`, when it has one.</summary>
    private async Task ShowContactPhoto(PersonPicture picture, string? uid)
    {
        if (_host is null || uid is not { Length: > 0 }) { return; }
        try
        {
            if ((await _host.Contact(uid))?["photo"]?.GetValue<string>() is { Length: > 0 } data) { picture.ProfilePicture = await PhotoImage(data); }
        }
        catch (EngineException)
        {
            // The initials stay.
        }
    }

    /// <summary>A section of values with kinds (email, phone…): those it has, else one of
    /// `first`'s kind to start with, and the button adding another of any kind.</summary>
    private List<TypedField> TypedSection(StackPanel body, Func<string, TextBlock> sub, string heading, (string Kind, string Label)[] kinds,
        List<(string Kind, string Value)> values, string? first, string add, string placeholder)
    {
        body.Children.Add(sub(heading));
        var list = new List<TypedField>();
        var host = new StackPanel { Spacing = 8 };
        body.Children.Add(host);
        void Row(string kind, string value)
        {
            var box = new TextBox { Text = value, PlaceholderText = placeholder };
            var f = new TypedField(kind, box);
            list.Add(f);
            var row = new Grid { ColumnSpacing = 4 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            box.Header = LabelOf(kinds, kind);
            row.Children.Add(box);
            var remove = RemoveButton(() => { list.Remove(f); host.Children.Remove(row); });
            remove.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            host.Children.Add(row);
        }
        foreach (var (kind, value) in values) { Row(kind, value); }
        if (values.Count == 0 && first is not null) { Row(first, ""); }
        body.Children.Add(AddMenu(add, kinds.Select(k => (k.Kind, k.Label)).ToArray(), k => Row(k, "")));
        return list;
    }

    private static string LabelOf((string Kind, string Label)[] kinds, string kind) =>
        kinds.FirstOrDefault(k => k.Kind == kind).Label ?? kinds[^1].Label;

    /// <summary>"+ Aggiungi…": a menu of the kinds to add.</summary>
    private static DropDownButton AddMenu(string text, (string Key, string Label)[] items, Action<string> add)
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        face.Children.Add(new FontIcon { Glyph = "", FontSize = 14 });
        face.Children.Add(new TextBlock { Text = text });
        var menu = new MenuFlyout();
        foreach (var (key, label) in items)
        {
            var item = new MenuFlyoutItem { Text = label };
            item.Click += (_, _) => add(key);
            menu.Items.Add(item);
        }
        return new DropDownButton { Content = face, Flyout = menu, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
    }

    private static Button RemoveButton(Action remove)
    {
        var b = new Button { Content = new FontIcon { Glyph = "", FontSize = 12 }, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(8) };
        ToolTipService.SetToolTip(b, "Togli");
        b.Click += (_, _) => remove();
        return b;
    }

    /// <summary>Two fields side by side, each half.</summary>
    private static Grid Pair(FrameworkElement a, FrameworkElement b)
    {
        var g = new Grid { ColumnSpacing = 12 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        a.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(b, 1);
        g.Children.Add(a);
        g.Children.Add(b);
        return g;
    }
}
