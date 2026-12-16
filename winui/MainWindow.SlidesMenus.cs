using System.Text.Json.Nodes;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// The menus Presentazioni's ribbon gathers its commands in: file, outline, arrange, header and
/// footer, symbols, background, transitions and animations, and the link form.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>A menu whose items each run an engine command.</summary>
    private MenuFlyout SlideCommandMenu(params (string Text, string Command, JsonObject? Params)[] items)
    {
        var menu = new MenuFlyout();
        foreach (var (text, command, p) in items)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await SlideRun(command, p?.DeepClone() as JsonObject);
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>The items of <paramref name="from"/> under one submenu.</summary>
    private static MenuFlyoutSubItem SlideSub(string text, MenuFlyout from)
    {
        var sub = new MenuFlyoutSubItem { Text = text };
        foreach (var item in from.Items.ToList())
        {
            from.Items.Remove(item);
            sub.Items.Add(item);
        }
        return sub;
    }

    private MenuFlyout SlideSlideMenu()
    {
        var menu = SlideCommandMenu(("Duplica", "slide.duplicate", null), ("Elimina", "slide.delete", null), ("Reimposta il layout", "slide.reset", null));
        menu.Items.Insert(0, SlideSub("Layout", SlideLayoutMenu("slide.layout")));
        return menu;
    }

    private MenuFlyout SlideShapeStyleMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(SlideSub("Riempimento", SlideColorMenu("shape.fill")));
        menu.Items.Add(SlideSub("Contorno", SlideOutlineMenu()));
        return menu;
    }

    private MenuFlyout SlideFileMenu()
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
        }
        Add("Nuova (Ctrl+N)", "", SlideNew);
        Add("Apri (Ctrl+O)", "", SlideOpen);
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Salva (Ctrl+S)", "", async () => { await SlideSave(false); });
        Add("Salva con nome (F12)", "", async () => { await SlideSave(true); });
        Add("Esporta in PDF", "", SlideExportPdf);
        return menu;
    }

    /// <summary>The shape's outline: its colour, its width, dashes, or none.</summary>
    private MenuFlyout SlideOutlineMenu()
    {
        var menu = SlideColorMenu("shape.line");
        menu.Items.Add(new MenuFlyoutSeparator());
        foreach (var (text, p) in new (string, JsonObject)[]
        {
            ("Spessore 1 pt", new JsonObject { ["width"] = 1 }),
            ("Spessore 3 pt", new JsonObject { ["width"] = 3 }),
            ("Spessore 6 pt", new JsonObject { ["width"] = 6 }),
            ("Tratteggio", new JsonObject { ["dash"] = "dash" }),
            ("Punti", new JsonObject { ["dash"] = "sysDot" }),
            ("Continuo", new JsonObject { ["dash"] = "solid" }),
            ("Nessun contorno", new JsonObject { ["none"] = true }),
        })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await SlideRun("shape.line", p.DeepClone() as JsonObject);
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>Order, alignment, groups and rotation of the selected objects.</summary>
    private MenuFlyout SlideArrangeMenu()
    {
        var menu = SlideCommandMenu(
            ("Porta in primo piano", "arrange.bringToFront", null),
            ("Porta avanti", "arrange.bringForward", null),
            ("Porta indietro", "arrange.sendBackward", null),
            ("Porta in secondo piano", "arrange.sendToBack", null));
        var align = new MenuFlyoutSubItem { Text = "Allinea" };
        foreach (var (text, edge) in new[] { ("A sinistra", "left"), ("Al centro", "center"), ("A destra", "right"), ("In alto", "top"), ("Al centro verticale", "middle"), ("In basso", "bottom") })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await SlideRun("arrange.align", new JsonObject { ["edge"] = edge });
            align.Items.Add(item);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(align);
        menu.Items.Add(new MenuFlyoutSeparator());
        foreach (var (text, command) in new[]
        {
            ("Raggruppa", "arrange.group"), ("Separa", "arrange.ungroup"),
            ("Ruota a destra di 90°", "arrange.rotateRight"), ("Ruota a sinistra di 90°", "arrange.rotateLeft"),
            ("Capovolgi in orizzontale", "arrange.flipHorizontal"), ("Capovolgi in verticale", "arrange.flipVertical"),
        })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await SlideRun(command);
            menu.Items.Add(item);
        }
        return menu;
    }

    private MenuFlyout SlideHeaderFooterMenu() => SlideCommandMenu(
        ("Numero diapositiva su tutte", "design.headerFooter", new JsonObject { ["slideNumber"] = true, ["hideOnTitle"] = true }),
        ("Data su tutte", "design.headerFooter", new JsonObject { ["date"] = true, ["hideOnTitle"] = true }),
        ("Togli numero e data", "design.headerFooter", new JsonObject { ["slideNumber"] = false, ["date"] = false }),
        ("Numero qui", "insert.slideNumber", null),
        ("Data e ora qui", "insert.dateTime", new JsonObject { ["format"] = "datetime1", ["update"] = true }));

    private MenuFlyout SlideSymbolMenu()
    {
        var menu = new MenuFlyout();
        foreach (var symbol in new[] { "©", "®", "™", "€", "£", "°", "±", "×", "÷", "→", "←", "✓", "★", "•", "…", "—" })
        {
            var item = new MenuFlyoutItem { Text = symbol };
            item.Click += async (_, _) => await SlideRun("insert.symbol", new JsonObject { ["text"] = symbol });
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>The slide's background colour, on this slide or on all of them.</summary>
    private MenuFlyout SlideBackgroundMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (name, value, swatch) in SlideColors)
        {
            if (!value.StartsWith('#')) { continue; }
            var c = Microsoft.UI.ColorHelper.FromArgb(255,
                Convert.ToByte(swatch.Substring(1, 2), 16), Convert.ToByte(swatch.Substring(3, 2), 16), Convert.ToByte(swatch.Substring(5, 2), 16));
            var item = new MenuFlyoutItem { Text = name, Icon = new FontIcon { Glyph = "", Foreground = new SolidColorBrush(c) } };
            item.Click += async (_, _) => await SlideRun("design.background", new JsonObject { ["color"] = value, ["all"] = false });
            menu.Items.Add(item);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        var reset = new MenuFlyoutItem { Text = "Ripristina lo sfondo" };
        reset.Click += async (_, _) => await SlideRun("design.background", new JsonObject { ["reset"] = true, ["all"] = false });
        menu.Items.Add(reset);
        return menu;
    }

    private MenuFlyout SlideTransitionMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (text, kind) in new[] { ("Nessuna", "none"), ("Dissolvenza", "fade"), ("Spinta", "push"), ("Cancellazione", "wipe"), ("Dividi", "split"), ("Rivela", "reveal"), ("Copri", "cover"), ("Scopri", "uncover"), ("Taglio", "cut"), ("Morph", "morph") })
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await SlideRun("transition.set", new JsonObject { ["kind"] = kind });
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>Effects added to the selected objects, one after the other on click.</summary>
    private MenuFlyout SlideAnimationMenu(params (string Text, string Effect)[] effects)
    {
        var menu = new MenuFlyout();
        foreach (var (text, effect) in effects)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += async (_, _) => await SlideRun("animation.add", new JsonObject { ["effect"] = effect, ["start"] = "onClick" });
            menu.Items.Add(item);
        }
        return menu;
    }

    private async Task SlideLink()
    {
        var url = new TextBox { Header = "Indirizzo", PlaceholderText = "https://", Width = 440 };
        var text = new TextBox { Header = "Testo da mostrare (facoltativo)", Width = 440 };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(url);
        panel.Children.Add(text);
        if (await new FormPopup(this) { Title = "Inserisci collegamento", Content = panel, PrimaryButtonText = "Inserisci" }.ShowAsync() != ContentDialogResult.Primary) { return; }
        if (url.Text.Trim().Length == 0) { return; }
        var args = new JsonObject { ["url"] = url.Text.Trim() };
        if (text.Text.Trim().Length > 0) { args["text"] = text.Text.Trim(); }
        await SlideRun("insert.hyperlink", args);
    }
}
