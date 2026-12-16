using System.Globalization;
using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace Email;

/// <summary>
/// Tabelle: a spreadsheet on GridCraft's engine (apps/sheets-host). The engine keeps the workbook,
/// computes the formulas and formats the values; this view draws the part of the sheet on screen
/// (MainWindow.SheetsGrid.cs), the formula bar, the sheets' tabs and the status bar, and hands the
/// keyboard and the mouse to the engine's commands.
/// </summary>
public sealed partial class MainWindow
{
    private SheetsClient? _sheets;
    private string? _shPath;
    /// <summary>The engine's last word on everything around the grid.</summary>
    private JsonNode? _shState;
    private TextBox? _shNameBox;
    private TextBox? _shFormula;
    private StackPanel? _shTabs;
    private TextBlock? _shStatus;
    private TextBlock? _shStats;
    private TextBlock? _shTitle;
    private ContentControl? _shSurface;
    /// <summary>The text last put on the clipboard by Copy or Cut: pasted back, the engine's own
    /// copy goes in instead (with its formulas and formats).</summary>
    private string? _shCopied;

    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    private FrameworkElement BuildSheets()
    {
        var root = new Grid { RowSpacing = 6 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        root.Children.Add(BuildSheetsRibbon());

        var bar = ShFormulaBar();
        Grid.SetRow(bar, 1);
        root.Children.Add(bar);

        // What takes the keyboard: the cells themselves would let the arrows through.
        _shSurface = new ContentControl
        {
            Content = ShBuildGrid(),
            IsTabStop = true,
            UseSystemFocusVisuals = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_shSurface, "Foglio");
        _shSurface.PreviewKeyDown += async (_, e) => await ShKey(e);
        _shSurface.CharacterReceived += async (_, e) => await ShChar(e.Character, e);
        Grid.SetRow(_shSurface, 2);
        root.Children.Add(_shSurface);

        var tabs = ShTabsBar();
        Grid.SetRow(tabs, 3);
        root.Children.Add(tabs);

        var status = new Grid { ColumnSpacing = 16 };
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _shStatus = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        status.Children.Add(_shStatus);
        _shStats = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_shStats, 1);
        status.Children.Add(_shStats);
        var zoom = ShZoomBar();
        Grid.SetColumn(zoom, 2);
        status.Children.Add(zoom);
        Grid.SetRow(status, 4);
        root.Children.Add(status);

        // The engine ends with the window (it also ends by itself when the window's pipe closes).
        Closed += async (_, _) => { if (_sheets is not null) { await _sheets.DisposeAsync(); } };
        _ = ShStart();
        return root;
    }

    /// <summary>The name box (the active cell's address; typing one there goes to it) and the
    /// formula bar (the active cell's content, edited there as in the cell).</summary>
    private FrameworkElement ShFormulaBar()
    {
        var bar = new Grid { ColumnSpacing = 6 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _shNameBox = new TextBox { PlaceholderText = "A1", VerticalAlignment = VerticalAlignment.Center };
        ToolTipService.SetToolTip(_shNameBox, "Casella nome: scrivi una cella o un intervallo (B4, A1:C10) e premi Invio");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_shNameBox, "Casella nome");
        _shNameBox.KeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                var target = _shNameBox.Text.Trim().ToUpperInvariant();
                if (target.Length > 0) { await ShRun("selection.set", new JsonObject { ["range"] = target }); }
                ShFocusGrid();
            }
            else if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                ShShowState();
                ShFocusGrid();
            }
        };
        bar.Children.Add(_shNameBox);

        var fx = new Button { Content = new TextBlock { Text = "fx", FontStyle = Windows.UI.Text.FontStyle.Italic }, Padding = new Thickness(8, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
        ToolTipService.SetToolTip(fx, "Inserisci una funzione");
        fx.Flyout = ShFunctionsMenu();
        Grid.SetColumn(fx, 1);
        bar.Children.Add(fx);

        _shFormula = new TextBox { AcceptsReturn = false, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas, Segoe UI") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_shFormula, "Barra della formula");
        _shFormula.GotFocus += (_, _) => ShBeginEdit(null, fromFormulaBar: true);
        _shFormula.TextChanged += (_, _) => ShEditorFollow(_shFormula);
        _shFormula.PreviewKeyDown += async (_, e) => await ShEditorKey(e, _shFormula);
        Grid.SetColumn(_shFormula, 2);
        bar.Children.Add(_shFormula);

        _shTitle = new TextBlock { Style = TextStyle("CaptionTextBlockStyle"), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 8, 0) };
        Grid.SetColumn(_shTitle, 3);
        bar.Children.Add(_shTitle);
        return bar;
    }

    /// <summary>The functions most used, to start a formula with one in the active cell.</summary>
    private MenuFlyout ShFunctionsMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (name, what) in new[]
        {
            ("SUM", "Somma"), ("AVERAGE", "Media"), ("COUNT", "Conta i numeri"), ("COUNTA", "Conta le celle non vuote"),
            ("MAX", "Massimo"), ("MIN", "Minimo"), ("IF", "Se"), ("ROUND", "Arrotonda"),
            ("VLOOKUP", "Cerca in verticale"), ("XLOOKUP", "Cerca"), ("SUMIF", "Somma se"), ("COUNTIF", "Conta se"),
            ("TODAY", "Oggi"), ("CONCAT", "Unisci testi"),
        })
        {
            var item = new MenuFlyoutItem { Text = $"{name} · {what}" };
            item.Click += (_, _) => ShBeginEdit("=" + name + "(", fromFormulaBar: false);
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>The engine started, with an empty workbook.</summary>
    private async Task ShStart()
    {
        try
        {
            var ready = await TakeReady(_sheetsReady);
            _sheetsReady = null;
            _sheets = ready?.Client ?? SheetsClient.Start();
            ShApply(ready?.State ?? await _sheets.State());
            ShFocusGrid();
            _shStarted = true;
            if (_shPending is { } file) { _shPending = null; await ShOpenPath(file); }
        }
        catch (Exception e)
        {
            ShSay("Il motore dei fogli non si è avviato: " + e.Message);
        }
    }

    private void ShSay(string text)
    {
        if (_shStatus is not null) { _shStatus.Text = text; }
    }

    private void ShFocusGrid() => _shSurface?.Focus(FocusState.Programmatic);

    private async Task ShNew()
    {
        if (_sheets is null) { return; }
        _shPath = null;
        _shTop = 0;
        _shLeft = 0;
        await ShCall(() => _sheets.New());
        ShSay("");
    }

    private async Task ShOpen()
    {
        if (_sheets is null) { return; }
        var path = await PickOpen(".xlsx", ".xlsm", ".xls", ".ods", ".csv", ".tsv", ".txt");
        if (path is null) { return; }
        await ShOpenPath(path);
    }

    /// <summary>A file opened, picked here or from Explorer.</summary>
    private async Task ShOpenPath(string path)
    {
        if (_sheets is null) { return; }
        _shTop = 0;
        _shLeft = 0;
        if (await ShCall(() => _sheets.Open(path)))
        {
            _shPath = path;
            ShSay("Aperto " + System.IO.Path.GetFileName(path));
        }
    }

    private async Task ShSave(bool asNew)
    {
        if (_sheets is null) { return; }
        await ShCommit();
        // A workbook read from a format GridCraft doesn't write (.ods, .xls) is saved as .xlsx.
        var path = asNew || _shPath is null || !ShWritable(_shPath) ? null : _shPath;
        if (path is null)
        {
            var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = _shPath is null ? "Cartella1" : System.IO.Path.GetFileNameWithoutExtension(_shPath) };
            picker.FileTypeChoices.Add("Cartella di lavoro Excel", new List<string> { ".xlsx" });
            picker.FileTypeChoices.Add("CSV (separato da virgole)", new List<string> { ".csv" });
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
            path = (await picker.PickSaveFileAsync())?.Path;
            if (path is null) { return; }
        }
        try
        {
            var answer = await _sheets.Save(path);
            _shPath = path;
            ShApply(answer?["state"]);
            var warnings = answer?["result"]?["warnings"]?.AsArray();
            ShSay(warnings is { Count: > 0 } ? "Salvato, ma il formato non tiene tutto: " + string.Join(" ", warnings.Select(w => w?.ToString())) : "Salvato in " + path);
        }
        catch (EngineException e)
        {
            ShSay("Non salvato: " + e.Message);
        }
    }

    private static bool ShWritable(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".xlsx" or ".xlsm" or ".csv" or ".tsv" or ".txt";

    /// <summary>The active sheet as a PDF, opened in the PDF reader (to print it there).</summary>
    private async Task ShExportPdf()
    {
        if (_sheets is null) { return; }
        await ShCommit();
        var name = _shPath is null ? "Cartella1" : System.IO.Path.GetFileNameWithoutExtension(_shPath);
        if (await PickSave(name, "Documento PDF", ".pdf") is not { } path) { return; }
        try
        {
            await _sheets.Run("file.exportPdf", new JsonObject { ["path"] = path });
            ShSay("Esportato in " + path);
            await OpenFile(path);
        }
        catch (EngineException e)
        {
            ShSay("Non esportato: " + e.Message);
        }
    }

    /// <summary>One of GridCraft's commands; the window follows its answer. Its result, or null
    /// when the engine refused it (said in the status bar).</summary>
    private async Task<JsonNode?> ShRun(string id, JsonObject? parameters = null)
    {
        if (_sheets is null) { return null; }
        // A button pressed while typing in a cell: what was typed goes in first, as in Excel.
        if (_shEditing && !await ShCommit()) { return null; }
        try
        {
            var answer = await _sheets.Run(id, parameters);
            ShApply(answer?["state"]);
            return answer?["result"] ?? new JsonObject();
        }
        catch (EngineException e)
        {
            ShSay(ShMessage(e.Message));
            return null;
        }
    }

    /// <summary>A request whose answer is the state; false (and said) when the engine refused it.</summary>
    private async Task<bool> ShCall(Func<Task<JsonNode?>> call)
    {
        try
        {
            ShApply(await call());
            return true;
        }
        catch (EngineException e)
        {
            ShSay(ShMessage(e.Message));
            return false;
        }
    }

    /// <summary>The engine's messages that come up most, in Italian; the others as they are.</summary>
    private static string ShMessage(string message) => message switch
    {
        _ when message.Contains("is not available right now") => "Non si può fare adesso: " + message,
        _ when message.Contains("password-protected") => "Il file è protetto da password: non si può ancora aprire qui.",
        _ when message.StartsWith("confirm:") => "Questa operazione sostituirebbe dei dati: " + message,
        _ => message,
    };

    /// <summary>The engine's state on screen: what changed drawn again.</summary>
    private void ShApply(JsonNode? state)
    {
        if (state is null) { return; }
        var before = _shState;
        _shState = state;
        ShShowState();
        var moved = ShEnsureVisible();
        // The cells are asked for again when they may look different: an edit (the revision), another
        // sheet or workbook, the zoom, the gridlines or the frozen panes.
        static string Look(JsonNode? s) => s is null ? "" :
            $"{s["revision"]}|{s["activeSheet"]}|{s["title"]}|{s["zoom"]}|{s["gridlines"]}|{s["freeze"]?.ToJsonString()}";
        var changed = Look(before) != Look(state);
        if (changed || moved) { _ = ShFetchGrid(); } else { ShDrawSelection(); }
    }

    /// <summary>The name box, the formula bar (unless it's being typed in), the ribbon, the tabs
    /// and the status bar, from the last state.</summary>
    private void ShShowState()
    {
        var state = _shState;
        if (state is null) { return; }
        if (_shNameBox is not null && _shNameBox.FocusState == FocusState.Unfocused)
        {
            var ranges = state["selection"]?["ranges"]?.AsArray();
            _shNameBox.Text = ranges is { Count: 1 } && ranges[0]?.ToString() is { } r && r.Contains(':') ? r : state["selection"]?["active"]?.ToString() ?? "";
        }
        if (_shFormula is not null && !_shEditing) { _shFormula.Text = state["input"]?.ToString() ?? ""; }
        if (_shTitle is not null)
        {
            var dirty = state["dirty"]?.GetValue<bool>() == true;
            _shTitle.Text = (state["title"]?.ToString() ?? "") + (dirty ? " •" : "");
            ToolTipService.SetToolTip(_shTitle, dirty ? "Modifiche non salvate" : _shPath);
        }
        ShShowTabs();
        ShShowStats();
        ShShowRibbon();
    }

    /// <summary>Media, Conteggio and Somma of the selection, as the status bar shows them.</summary>
    private void ShShowStats()
    {
        if (_shStats is null) { return; }
        var stats = _shState?["stats"];
        var count = stats?["count"]?.GetValue<long>() ?? 0;
        var numeric = stats?["numeric"]?.GetValue<long>() ?? 0;
        if (count < 2)
        {
            _shStats.Text = "";
            return;
        }
        var parts = new List<string>();
        if (numeric > 0 && stats?["average"]?.GetValue<double>() is { } average) { parts.Add("Media: " + ShNumber(average)); }
        parts.Add("Conteggio: " + count.ToString(Italian));
        if (numeric > 0) { parts.Add("Somma: " + ShNumber(stats?["sum"]?.GetValue<double>() ?? 0)); }
        _shStats.Text = string.Join("    ", parts);
    }

    private static string ShNumber(double v) => Math.Round(v, 10).ToString("#,##0.##########", Italian);

    // ---- The sheets' tabs ----

    private FrameworkElement ShTabsBar()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var add = new Button { Content = new FontIcon { Glyph = "", FontSize = 12 }, Padding = new Thickness(8, 4, 8, 4) };
        ToolTipService.SetToolTip(add, "Nuovo foglio");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(add, "Nuovo foglio");
        add.Click += async (_, _) => await ShAddSheet();
        bar.Children.Add(add);
        _shTabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        bar.Children.Add(new ScrollViewer
        {
            Content = _shTabs,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        return bar;
    }

    /// <summary>One tab for each sheet shown (hidden ones are left out), the active one on.</summary>
    private void ShShowTabs()
    {
        if (_shTabs is null || _shState?["sheets"]?.AsArray() is not { } sheets) { return; }
        var active = _shState["activeSheet"]?.GetValue<int>() ?? 0;
        var key = string.Join("|", sheets.Select(s => $"{s?["name"]}:{s?["hidden"]}:{s?["color"]}")) + "#" + active;
        if (_shTabs.Tag as string == key) { return; }
        _shTabs.Tag = key;
        _shTabs.Children.Clear();
        for (var i = 0; i < sheets.Count; i++)
        {
            var s = sheets[i];
            if (s?["hidden"]?.GetValue<bool>() == true) { continue; }
            var index = i;
            var name = s?["name"]?.ToString() ?? "";
            var tab = new ToggleButton { Content = name, IsChecked = i == active, Padding = new Thickness(12, 4, 12, 4) };
            if (s?["color"]?.ToString() is { Length: > 0 } color && Views.Interfaccia.ColorOf(color) is { } c)
            {
                tab.BorderBrush = new SolidColorBrush(c);
                tab.BorderThickness = new Thickness(0, 0, 0, 3);
            }
            tab.Click += async (_, _) =>
            {
                tab.IsChecked = index == (_shState?["activeSheet"]?.GetValue<int>() ?? 0);
                await ShCommit();
                _shTop = 0;
                _shLeft = 0;
                await ShRun("sheet.activate", new JsonObject { ["sheet"] = index });
                ShFocusGrid();
            };
            tab.DoubleTapped += async (_, _) => await ShRenameSheet(index, name);
            var menu = new MenuFlyout();
            var rename = new MenuFlyoutItem { Text = "Rinomina", Icon = new FontIcon { Glyph = "" } };
            rename.Click += async (_, _) => await ShRenameSheet(index, name);
            menu.Items.Add(rename);
            var insert = new MenuFlyoutItem { Text = "Inserisci un foglio prima", Icon = new FontIcon { Glyph = "" } };
            insert.Click += async (_, _) => await ShAddSheet(index);
            menu.Items.Add(insert);
            var delete = new MenuFlyoutItem { Text = "Elimina", Icon = new FontIcon { Glyph = "" } };
            delete.Click += async (_, _) =>
            {
                if (await ShRun("home.deleteSheet", new JsonObject { ["sheet"] = index }) is not null) { ShSay("Foglio eliminato (Ctrl+Z per riaverlo)."); }
            };
            menu.Items.Add(delete);
            tab.ContextFlyout = menu;
            _shTabs.Children.Add(tab);
        }
    }

    /// <summary>A new sheet, named FoglioN (the first N free), at the end or before
    /// <paramref name="before"/>.</summary>
    private async Task ShAddSheet(int? before = null)
    {
        await ShCommit();
        var names = _shState?["sheets"]?.AsArray().Select(s => s?["name"]?.ToString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
        var n = 1;
        while (names.Contains("Foglio" + n)) { n++; }
        var at = before ?? names.Count;
        _shTop = 0;
        _shLeft = 0;
        await ShRun("home.insertSheet", new JsonObject { ["name"] = "Foglio" + n, ["before"] = at });
        ShFocusGrid();
    }

    private async Task ShRenameSheet(int index, string name)
    {
        var box = new TextBox { Text = name, SelectionStart = 0, SelectionLength = name.Length };
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = "Rinomina il foglio",
            Content = box,
            PrimaryButtonText = "Rinomina",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && box.Text.Trim() is { Length: > 0 } newName && newName != name)
        {
            await ShRun("sheet.rename", new JsonObject { ["sheet"] = index, ["name"] = newName });
        }
        ShFocusGrid();
    }

    // ---- The keyboard ----

    private static bool ShDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>A key on the grid (not while a cell is being typed in): the arrows move, and the
    /// shortcuts are the spreadsheet's (Ctrl+N is a new workbook here, not a new message).</summary>
    private async Task ShKey(KeyRoutedEventArgs e)
    {
        if (_shEditing || _sheets is null) { return; }
        var ctrl = ShDown(VirtualKey.Control);
        var shift = ShDown(VirtualKey.Shift);
        var page = Math.Max(1, _shVisibleRows - 1);
        JsonObject Move(int dr, int dc) => new() { ["dr"] = dr, ["dc"] = dc, ["extend"] = shift, ["jump"] = ctrl };
        (string Id, JsonObject? P)? command = e.Key switch
        {
            VirtualKey.Left => ("selection.move", Move(0, -1)),
            VirtualKey.Right => ("selection.move", Move(0, 1)),
            VirtualKey.Up => ("selection.move", Move(-1, 0)),
            VirtualKey.Down => ("selection.move", Move(1, 0)),
            VirtualKey.PageUp when ctrl => ("sheet.previous", null),
            VirtualKey.PageDown when ctrl => ("sheet.next", null),
            VirtualKey.PageUp => ("selection.move", new JsonObject { ["dr"] = -page, ["dc"] = 0, ["extend"] = shift }),
            VirtualKey.PageDown => ("selection.move", new JsonObject { ["dr"] = page, ["dc"] = 0, ["extend"] = shift }),
            VirtualKey.Home when ctrl => ("selection.set", new JsonObject { ["range"] = "A1" }),
            VirtualKey.Home => ("selection.set", new JsonObject { ["range"] = "A" + ((_shState?["selection"]?["row"]?.GetValue<int>() ?? 0) + 1) }),
            VirtualKey.Enter => ShInSelection() ? ("selection.next", new JsonObject { ["forward"] = !shift, ["byRow"] = false }) : ("selection.move", new JsonObject { ["dr"] = shift ? -1 : 1, ["dc"] = 0 }),
            VirtualKey.Tab => ShInSelection() ? ("selection.next", new JsonObject { ["forward"] = !shift, ["byRow"] = true }) : ("selection.move", new JsonObject { ["dr"] = 0, ["dc"] = shift ? -1 : 1 }),
            VirtualKey.Delete => ("edit.clearContents", null),
            VirtualKey.Space when ctrl => ("selection.column", null),
            VirtualKey.Space when shift => ("selection.row", null),
            VirtualKey.A when ctrl => ("edit.selectAll", null),
            VirtualKey.Z when ctrl => ("edit.undo", null),
            VirtualKey.Y when ctrl => ("edit.redo", null),
            VirtualKey.B when ctrl => ("home.bold", null),
            VirtualKey.I when ctrl => ("home.italic", null),
            VirtualKey.U when ctrl => ("home.underline", null),
            VirtualKey.D when ctrl => ("edit.fillDown", null),
            VirtualKey.R when ctrl => ("edit.fillRight", null),
            _ => null,
        };
        if (command is { } c)
        {
            e.Handled = true;
            await ShRun(c.Id, c.P);
            return;
        }
        switch (e.Key)
        {
            case VirtualKey.F2:
                e.Handled = true;
                ShBeginEdit(null, fromFormulaBar: false);
                return;
            case VirtualKey.Back:
                e.Handled = true;
                ShBeginEdit("", fromFormulaBar: false);
                return;
            case VirtualKey.C when ctrl: e.Handled = true; await ShCopy(false); return;
            case VirtualKey.X when ctrl: e.Handled = true; await ShCopy(true); return;
            case VirtualKey.V when ctrl: e.Handled = true; await ShPaste(); return;
            case VirtualKey.N when ctrl: e.Handled = true; await ShNew(); return;
            case VirtualKey.O when ctrl: e.Handled = true; await ShOpen(); return;
            case VirtualKey.S when ctrl: e.Handled = true; await ShSave(false); return;
            case VirtualKey.F12: e.Handled = true; await ShSave(true); return;
            // The window's own shortcuts that mean nothing here (Ctrl+R reply, Ctrl+F forward, Ctrl+E search).
            case VirtualKey.F or VirtualKey.E or VirtualKey.Q when ctrl: e.Handled = true; return;
        }
    }

    /// <summary>Whether the selection is more than the active cell (Enter and Tab then move
    /// inside it).</summary>
    private bool ShInSelection()
    {
        var ranges = _shState?["selection"]?["ranges"]?.AsArray();
        return ranges is { Count: > 1 } || (ranges is { Count: 1 } && ranges[0]?.ToString()?.Contains(':') == true);
    }

    /// <summary>A character typed on the grid starts typing in the active cell, replacing it.</summary>
    private Task ShChar(char c, CharacterReceivedRoutedEventArgs e)
    {
        if (_shEditing || char.IsControl(c) || ShDown(VirtualKey.Control) && !ShDown(VirtualKey.Menu)) { return Task.CompletedTask; }
        e.Handled = true;
        ShBeginEdit(c.ToString(), fromFormulaBar: false);
        return Task.CompletedTask;
    }

    // ---- The clipboard ----

    private async Task ShCopy(bool cut)
    {
        var result = await ShRun(cut ? "edit.cut" : "edit.copy");
        if (result?["text"]?.ToString() is not { } text) { return; }
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        if (result["html"]?.ToString() is { Length: > 0 } html)
        {
            package.SetHtmlFormat(Windows.ApplicationModel.DataTransfer.HtmlFormatHelper.CreateHtmlFormat(html));
        }
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        _shCopied = text;
        ShSay(cut ? "Tagliato: scegli dove incollare e premi Ctrl+V." : "Copiato.");
    }

    /// <summary>What's on the clipboard pasted at the selection: the engine's own copy when it's
    /// still the one there (formulas and formats come along), else the text.</summary>
    private async Task ShPaste()
    {
        string? text = null;
        try
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text)) { text = await content.GetTextAsync(); }
        }
        catch (Exception)
        {
            // The clipboard held by another program for a moment: the engine's own copy, if any.
        }
        var parameters = new JsonObject();
        if (text is not null && text != _shCopied) { parameters["text"] = text; }
        if (await ShRun("edit.paste", parameters) is not null) { ShSay(""); }
    }

    // ---- Zoom ----

    private TextBlock? _shZoomText;

    private FrameworkElement ShZoomBar()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        Button Step(string glyph, string tip, int by)
        {
            var b = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 10 }, Padding = new Thickness(6, 4, 6, 4), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0) };
            ToolTipService.SetToolTip(b, tip);
            b.Click += async (_, _) => await ShZoom(ShZoomPercent + by);
            return b;
        }
        bar.Children.Add(Step("", "Riduci", -10));
        _shZoomText = new TextBlock { Text = "100%", Width = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Style = TextStyle("CaptionTextBlockStyle") };
        bar.Children.Add(_shZoomText);
        bar.Children.Add(Step("", "Ingrandisci", 10));
        return bar;
    }

    private int ShZoomPercent => _shState?["zoom"]?.GetValue<int>() ?? 100;

    private async Task ShZoom(int percent) =>
        await ShRun("view.zoom", new JsonObject { ["percent"] = Math.Clamp(percent, 10, 400) });
}
