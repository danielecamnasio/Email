using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Drive: the files of a cloud (Nextcloud, later any WebDAV server or a folder), as OneDrive's
/// web page lays them out: File, Condivisi and Cestino on the left with the space used under them; the
/// folder's name, "Crea o carica" and the filters by kind on top; the list in columns that are widened
/// by dragging their edges. For now it shows sample files: the engine doesn't reach a server yet.</summary>
public sealed partial class MainWindow
{
    /// <summary>A file or folder as the list shows it.</summary>
    private sealed record DriveItem(string Name, bool Folder, DateTime Modified, long Size, int Items, bool Shared);

    /// <summary>The kinds the filters pick, each with its symbol, its colour and the extensions it takes.</summary>
    private static readonly (string Label, string Glyph, Windows.UI.Color Color, string[] Ext)[] DriveKinds =
    [
        ("Documenti", "", Windows.UI.Color.FromArgb(255, 0xFF, 0x8A, 0x1F), [".docx", ".doc", ".odt", ".txt", ".rtf", ".md"]),
        ("Immagini", "", Windows.UI.Color.FromArgb(255, 0x4F, 0xB3, 0xF6), [".jpg", ".jpeg", ".png", ".gif", ".heic", ".webp"]),
        ("PDF", "", Windows.UI.Color.FromArgb(255, 0xF2, 0x54, 0x5B), [".pdf"]),
        ("Video", "", Windows.UI.Color.FromArgb(255, 0xFF, 0xC8, 0x3D), [".mp4", ".mov", ".mkv", ".avi"]),
        ("Musica", "", Windows.UI.Color.FromArgb(255, 0x4C, 0xC3, 0x8A), [".mp3", ".flac", ".m4a", ".wav"]),
    ];

    /// <summary>Drive's violet, from its icon: the "Crea o carica" pill, the filter picked, the space bar.</summary>
    private static readonly Windows.UI.Color DriveViolet = Windows.UI.Color.FromArgb(255, 0xB1, 0x4B, 0xF4);
    private static readonly Windows.UI.Color DriveDeep = Windows.UI.Color.FromArgb(255, 0x5B, 0x2B, 0xC4);

    private Grid? _driveHeader;
    private Grid? _driveRows;
    private TextBlock? _driveTitle;
    private readonly List<ToggleButton> _driveFilters = new();
    private string? _driveKind;
    private int _driveSort; // the column sorted by: 0 name, 1 date, 2 size, 3 sharing
    private bool _driveDescending;
    private int _driveSelected = -1;
    private List<DriveItem> _driveItems = new();
    private string _drivePlace = "File";

    private FrameworkElement BuildDrive()
    {
        var root = new Grid { ColumnSpacing = 24 };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(DriveSide());
        var main = DriveMain();
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        LoadDrive();
        return root;
    }

    /// <summary>The left column: the three places, and the space used at the bottom.</summary>
    private FrameworkElement DriveSide()
    {
        var side = new Grid { Padding = new Thickness(0, 8, 0, 8) };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var places = new ListView { SelectionMode = ListViewSelectionMode.Single };
        foreach (var (glyph, label) in new[] { ("", "File"), ("", "Condivisi"), ("", "Cestino") })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Padding = new Thickness(0, 6, 0, 6) };
            row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            places.Items.Add(new ListViewItem { Content = row, Tag = label });
        }
        places.SelectedIndex = 0;
        places.SelectionChanged += (_, _) =>
        {
            if (places.SelectedItem is ListViewItem { Tag: string place } && _driveTitle is not null)
            {
                _driveTitle.Text = place;
                LoadDrive(place);
            }
        };
        side.Children.Add(places);

        var space = new StackPanel { Spacing = 8, Padding = new Thickness(12, 16, 12, 4) };
        space.Children.Add(new TextBlock { Text = "Spazio", Style = TextStyle("BodyStrongTextBlockStyle") });
        space.Children.Add(new ProgressBar { Value = 34, Maximum = 100, Foreground = new SolidColorBrush(DriveViolet) });
        space.Children.Add(new TextBlock { Text = "34 GB usati di 100 GB", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.75 });
        var line = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Res("DividerStrokeColorDefaultBrush"), Child = space };
        Grid.SetRow(line, 2);
        side.Children.Add(line);
        return side;
    }

    /// <summary>The right part: title, "Crea o carica", the filters and the list.</summary>
    private FrameworkElement DriveMain()
    {
        var main = new Grid { RowSpacing = 16, Padding = new Thickness(0, 8, 0, 0) };
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // The title and, on the right, "Crea o carica" as a violet pill.
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titles = new StackPanel { Spacing = 2 };
        _driveTitle = new TextBlock { Text = "File", Style = TextStyle("TitleTextBlockStyle") };
        titles.Children.Add(_driveTitle);
        titles.Children.Add(new TextBlock { Text = "File di esempio: il collegamento a Nextcloud arriva nella prossima tappa", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7 });
        top.Children.Add(titles);
        var create = DrivePill("", "Crea o carica");
        create.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
        create.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(1, 1),
            GradientStops = { new GradientStop { Color = DriveViolet, Offset = 0 }, new GradientStop { Color = DriveDeep, Offset = 1 } },
        };
        create.BorderThickness = new Thickness(0);
        create.VerticalAlignment = VerticalAlignment.Center;
        create.Click += (_, _) => Say("Creare e caricare file arriverà con il collegamento a Nextcloud.", false);
        Grid.SetColumn(create, 1);
        top.Children.Add(create);
        main.Children.Add(top);

        // The filters by kind, as pills; "Dettagli" on the right.
        var tools = new Grid();
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var (label, glyph, color, _) in DriveKinds)
        {
            var t = new ToggleButton { Content = DrivePillFace(glyph, label, color), CornerRadius = new CornerRadius(18), Height = 36, Padding = new Thickness(14, 0, 14, 0), Tag = label };
            t.Click += (_, _) =>
            {
                _driveKind = t.IsChecked == true ? label : null;
                foreach (var other in _driveFilters) { if (!ReferenceEquals(other, t)) { other.IsChecked = false; } }
                ShowDrive();
            };
            _driveFilters.Add(t);
            filters.Children.Add(t);
        }
        tools.Children.Add(new ScrollViewer { Content = filters, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollMode = ScrollMode.Auto });
        var details = DrivePill("", "Dettagli");
        details.Click += (_, _) => Say("Il pannello Dettagli arriverà con il collegamento a Nextcloud.", false);
        details.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(details, 1);
        tools.Children.Add(details);
        Grid.SetRow(tools, 1);
        main.Children.Add(tools);

        // The list on a card: the header's columns are widened by dragging their edges, the rows follow.
        var card = new Grid { Background = Res("CardBackgroundFillColorDefaultBrush"), CornerRadius = new CornerRadius(8), BorderBrush = Res("CardStrokeColorDefaultBrush"), BorderThickness = new Thickness(1) };
        card.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _driveHeader = new Grid { Height = 44, Padding = new Thickness(8, 0, 8, 0), BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        _driveRows = new Grid { Padding = new Thickness(8, 0, 8, 8) };
        var widths = new[] { (480.0, 160.0), (200.0, 110.0), (150.0, 90.0), (-1.0, 110.0) };
        var names = new[] { "Nome", "Data modifica", "Dimensione", "Condivisione" };
        for (var i = 0; i < names.Length; i++)
        {
            var (w, min) = widths[i];
            var width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w);
            _driveHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = width, MinWidth = min });
            _driveRows.ColumnDefinitions.Add(new ColumnDefinition { Width = width, MinWidth = min });
        }
        for (var i = 0; i < names.Length; i++)
        {
            var column = i;
            var head = new Button
            {
                Content = names[i],
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Stretch,
                Padding = new Thickness(8, 0, 8, 0),
                Tag = names[i],
            };
            head.Click += (_, _) =>
            {
                _driveDescending = _driveSort == column && !_driveDescending;
                _driveSort = column;
                ShowDrive();
            };
            Grid.SetColumn(head, i);
            _driveHeader.Children.Add(head);
            if (i < names.Length - 1)
            {
                // The edge between two columns: dragged, it widens the one on its left.
                var edge = new PaneSplitter(_driveHeader, _driveHeader.ColumnDefinitions[i], _driveHeader.ColumnDefinitions[i + 1]);
                edge.Margin = new Thickness(0, 10, -5, 10);
                Grid.SetColumn(edge, i);
                _driveHeader.Children.Add(edge);
            }
        }
        // The rows take the header's widths as they change.
        _driveHeader.LayoutUpdated += (_, _) => FollowDriveColumns();
        card.Children.Add(_driveHeader);
        var scroll = new ScrollViewer { Content = _driveRows };
        Grid.SetRow(scroll, 1);
        card.Children.Add(scroll);
        Grid.SetRow(card, 2);
        main.Children.Add(card);
        return main;
    }

    private void FollowDriveColumns()
    {
        if (_driveHeader is null || _driveRows is null) { return; }
        for (var i = 0; i < _driveHeader.ColumnDefinitions.Count - 1; i++)
        {
            var w = _driveHeader.ColumnDefinitions[i].ActualWidth;
            var row = _driveRows.ColumnDefinitions[i];
            if (w > 0 && Math.Abs(row.Width.Value - w) > 0.5) { row.Width = new GridLength(w); }
        }
    }

    private static Button DrivePill(string glyph, string label)
    {
        return new Button
        {
            Content = DrivePillFace(glyph, label, null),
            CornerRadius = new CornerRadius(18),
            Height = 36,
            Padding = new Thickness(16, 0, 16, 0),
        };
    }

    private static StackPanel DrivePillFace(string glyph, string label, Windows.UI.Color? color)
    {
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var icon = new FontIcon { Glyph = glyph, FontSize = 16 };
        if (color is { } c) { icon.Foreground = new SolidColorBrush(c); }
        face.Children.Add(icon);
        face.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        return face;
    }

    /// <summary>The sample files of a place: what the list will show once the engine reads a server.</summary>
    private void LoadDrive(string place = "File")
    {
        _drivePlace = place;
        var now = DateTime.Now;
        _driveItems = place switch
        {
            "Condivisi" =>
            [
                new("Progetti", true, now.AddDays(-99), 0, 3, true),
                new("Preventivo.docx", false, now.AddDays(-1), 48_000, 0, true),
            ],
            "Cestino" =>
            [
                new("Vecchia bozza.docx", false, now.AddDays(-12), 22_000, 0, false),
            ],
            _ =>
            [
                new("Allegati", true, now.AddDays(-62), 0, 0, false),
                new("Desktop", true, now.AddDays(-354), 0, 6, false),
                new("Documenti", true, now.AddDays(-1467), 0, 6, false),
                new("Immagini", true, now.AddDays(-183), 0, 3, false),
                new("Progetti", true, now.AddDays(-99), 0, 3, true),
                new("Scansioni", true, now.AddDays(-64), 0, 0, false),
                new("Preventivo.docx", false, now.AddDays(-1), 48_000, 0, true),
                new("Ricevuta.pdf", false, now.AddDays(-8), 310_000, 0, false),
                new("Vacanze.jpg", false, now.AddDays(-30), 2_400_000, 0, false),
            ],
        };
        _driveSelected = -1;
        ShowDrive();
    }

    private void ShowDrive()
    {
        if (_driveRows is null) { return; }
        IEnumerable<DriveItem> items = _driveItems;
        if (_driveKind is { } kind && DriveKinds.FirstOrDefault(k => k.Label == kind).Ext is { } ext)
        {
            items = items.Where(i => !i.Folder && ext.Contains(System.IO.Path.GetExtension(i.Name).ToLowerInvariant()));
        }
        // Folders first, then files, each sorted by the column picked.
        Func<DriveItem, IComparable> key = _driveSort switch
        {
            1 => i => i.Modified,
            2 => i => i.Folder ? i.Items : i.Size,
            3 => i => i.Shared,
            _ => i => i.Name.ToLower(It),
        };
        var folders = items.OrderBy(i => i.Folder ? 0 : 1);
        var sorted = (_driveDescending ? folders.ThenByDescending(key) : folders.ThenBy(key)).ToList();

        _driveRows.Children.Clear();
        _driveRows.RowDefinitions.Clear();
        for (var r = 0; r < sorted.Count; r++)
        {
            var item = sorted[r];
            var index = r;
            _driveRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
            // The row's ground: hover and selection, and the line under it.
            var ground = new Border
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderBrush = Res("DividerStrokeColorDefaultBrush"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(4),
            };
            if (index == _driveSelected) { ground.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x40, DriveViolet.R, DriveViolet.G, DriveViolet.B)); }
            ground.PointerEntered += (_, _) => { if (index != _driveSelected) { ground.Background = Res("SubtleFillColorSecondaryBrush"); } };
            ground.PointerExited += (_, _) => { if (index != _driveSelected) { ground.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent); } };
            ground.Tapped += (_, _) => { _driveSelected = index; ShowDrive(); };
            // What can be done with it, where the pointer is: right-click (RightTapped, raised on any element
            // with a ground), and Shift+F10 or the menu key (ContextRequested). Shown by hand, once.
            void OpenMenu(Windows.Foundation.Point? at)
            {
                if (_driveMenu is { IsOpen: true }) { return; }
                _driveMenu = DriveMenu(item);
                var where = new FlyoutShowOptions();
                if (at is { } p) { where.Position = p; }
                _driveMenu.ShowAt(ground, where);
            }
            ground.RightTapped += (_, e) => { OpenMenu(e.GetPosition(ground)); e.Handled = true; };
            ground.ContextRequested += (_, e) =>
            {
                OpenMenu(e.TryGetPosition(ground, out var point) ? point : null);
                e.Handled = true;
            };
            DriveDragAndDrop(ground, item);
            Grid.SetRow(ground, r);
            Grid.SetColumnSpan(ground, 4);
            _driveRows.Children.Add(ground);

            // "⋯" at the end of the name, shown while the pointer is on the row or the row is picked:
            // the same menu, for those who don't right-click.
            var more = new Button
            {
                Content = new FontIcon { Glyph = "\uE712", FontSize = 14 },
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Opacity = index == _driveSelected ? 1 : 0.45,
                Flyout = DriveMenu(item),
            };
            ToolTipService.SetToolTip(more, "Altre azioni");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(more, "Altre azioni per " + item.Name);
            ground.PointerEntered += (_, _) => more.Opacity = 1;
            ground.PointerExited += (_, _) => { if (index != _driveSelected) { more.Opacity = 0.45; } };
            more.PointerEntered += (_, _) => more.Opacity = 1;
            more.PointerExited += (_, _) => { if (index != _driveSelected) { more.Opacity = 0.45; } };
            more.GotFocus += (_, _) => more.Opacity = 1;
            Grid.SetRow(more, r);
            Grid.SetColumn(more, 0);
            Canvas.SetZIndex(more, 1);

            var name = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Padding = new Thickness(8, 0, 8, 0), IsHitTestVisible = false };
            name.Children.Add(DriveIcon(item));
            name.Children.Add(new TextBlock { Text = item.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            DriveCell(name, r, 0);
            _driveRows.Children.Add(more);
            DriveCell(DriveText(DriveWhen(item.Modified)), r, 1);
            DriveCell(DriveText(item.Folder ? (item.Items == 1 ? "1 elemento" : $"{item.Items} elementi") : DriveSize(item.Size)), r, 2);
            DriveCell(DriveText(item.Shared ? "Condivisa" : "Privata"), r, 3);
        }
        if (sorted.Count == 0)
        {
            _driveRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(80) });
            var none = new TextBlock { Text = "Nessun file qui.", Opacity = 0.7, Margin = new Thickness(8, 24, 8, 0) };
            Grid.SetColumnSpan(none, 4);
            _driveRows.Children.Add(none);
        }
    }

    /// <summary>The item being dragged in the list, while it is.</summary>
    private DriveItem? _driveDragged;

    /// <summary>The menu last opened on a row, so one gesture opens it once.</summary>
    private MenuFlyout? _driveMenu;

    /// <summary>A row is dragged onto a folder to move it there; a folder takes what is dropped on it,
    /// and files dropped from Explorer are said to come with the connection.</summary>
    private void DriveDragAndDrop(Border ground, DriveItem item)
    {
        ground.CanDrag = true;
        ground.DragStarting += (_, e) =>
        {
            _driveDragged = item;
            e.Data.SetText(item.Name);
            e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        };
        ground.DropCompleted += (_, _) => _driveDragged = null;
        if (!item.Folder) { return; }
        ground.AllowDrop = true;
        ground.DragOver += (_, e) =>
        {
            if (_driveDragged is { } dragged && !ReferenceEquals(dragged, item))
            {
                e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
                e.DragUIOverride.Caption = "Sposta in " + item.Name;
            }
            else if (_driveDragged is null && e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                e.DragUIOverride.Caption = "Carica in " + item.Name;
            }
            else { return; }
            ground.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x40, DriveViolet.R, DriveViolet.G, DriveViolet.B));
        };
        ground.DragLeave += (_, _) => ground.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ground.Drop += (_, e) =>
        {
            ground.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            if (_driveDragged is { } dragged && !ReferenceEquals(dragged, item))
            {
                // The sample list: the file leaves this folder and the folder counts one more.
                _driveItems.Remove(dragged);
                var at = _driveItems.IndexOf(item);
                if (at >= 0) { _driveItems[at] = item with { Items = item.Items + 1, Modified = DateTime.Now }; }
                _driveDragged = null;
                _driveSelected = -1;
                ShowDrive();
                Say($"\"{dragged.Name}\" spostato in {item.Name} (file di esempio).", false);
            }
            else if (_driveDragged is null)
            {
                Say("Caricare file dal computer arriverà con il collegamento a Nextcloud.", false);
            }
        };
    }

    /// <summary>What can be done with a file or folder. Until the engine reaches a server, deleting and
    /// renaming change the sample list only, and the rest says it is coming.</summary>
    private MenuFlyout DriveMenu(DriveItem item)
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Action act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += (_, _) => act();
            menu.Items.Add(i);
        }
        void Later(string what) => Say(what + " arriverà con il collegamento a Nextcloud.", false);
        if (_drivePlace == "Cestino")
        {
            Add("Ripristina", "\uE777", () => { _driveItems.Remove(item); ShowDrive(); Say($"\"{item.Name}\" ripristinato (file di esempio).", false); });
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Elimina definitivamente", "\uE74D", () => { _driveItems.Remove(item); ShowDrive(); });
            return menu;
        }
        Add("Apri", item.Folder ? "\uE838" : "\uE8E5", () => Later("Aprire i file e le cartelle"));
        if (!item.Folder) { Add("Scarica", "\uE896", () => Later("Scaricare i file")); }
        Add("Condividi", "\uE72D", () => Later("Condividere"));
        Add("Copia link", "\uE71B", () => Later("Copiare il link"));
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Rinomina", "\uE8AC", async () => await RenameDriveItem(item));
        Add("Sposta in…", "\uE8DE", () => Later("Spostare"));
        Add("Copia in…", "\uE8C8", () => Later("Copiare"));
        Add("Elimina", "\uE74D", () => { _driveItems.Remove(item); _driveSelected = -1; ShowDrive(); Say($"\"{item.Name}\" spostato nel Cestino (file di esempio).", false); });
        menu.Items.Add(new MenuFlyoutSeparator());
        Add("Dettagli", "\uE946", () => Later("Il pannello Dettagli"));
        return menu;
    }

    private async Task RenameDriveItem(DriveItem item)
    {
        var box = new TextBox { Header = "Nuovo nome", Text = item.Name };
        box.Loaded += (_, _) =>
        {
            // The name picked without its extension, as Explorer does.
            var dot = item.Folder ? -1 : item.Name.LastIndexOf('.');
            box.Focus(FocusState.Programmatic);
            box.Select(0, dot > 0 ? dot : item.Name.Length);
        };
        var dialog = new ContentDialog
        {
            Title = "Rinomina",
            Content = box,
            PrimaryButtonText = "Rinomina",
            CloseButtonText = "Annulla",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) { return; }
        var name = box.Text.Trim();
        if (name.Length == 0 || name == item.Name) { return; }
        var at = _driveItems.IndexOf(item);
        if (at < 0) { return; }
        _driveItems[at] = item with { Name = name, Modified = DateTime.Now };
        ShowDrive();
    }

    private void DriveCell(FrameworkElement e, int row, int column)
    {
        e.IsHitTestVisible = false;
        e.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetRow(e, row);
        Grid.SetColumn(e, column);
        _driveRows?.Children.Add(e);
    }

    private static TextBlock DriveText(string text) => new()
    {
        Text = text,
        Opacity = 0.75,
        Padding = new Thickness(8, 0, 8, 0),
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>A folder in the colours of the suite's warm yellow; a file by its kind's symbol and colour.</summary>
    private static FrameworkElement DriveIcon(DriveItem item)
    {
        if (item.Folder)
        {
            return new FontIcon { Glyph = "", FontSize = 22, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xF5, 0xB0, 0x2E)) };
        }
        var ext = System.IO.Path.GetExtension(item.Name).ToLowerInvariant();
        foreach (var (_, glyph, color, exts) in DriveKinds)
        {
            if (exts.Contains(ext)) { return new FontIcon { Glyph = glyph, FontSize = 20, Foreground = new SolidColorBrush(color) }; }
        }
        return new FontIcon { Glyph = "", FontSize = 20 };
    }

    /// <summary>When a file was changed, as the list says it: "ieri alle 18:20", "11 ottobre", "6 dic 2022".</summary>
    private static string DriveWhen(DateTime t)
    {
        var today = DateTime.Today;
        if (t.Date == today) { return "oggi alle " + t.ToString("HH:mm", It); }
        if (t.Date == today.AddDays(-1)) { return "ieri alle " + t.ToString("HH:mm", It); }
        return t.Year == today.Year ? t.ToString("d MMMM", It) : t.ToString("d MMM yyyy", It);
    }

    private static string DriveSize(long bytes) => bytes switch
    {
        < 1_000 => $"{bytes} byte",
        < 1_000_000 => $"{bytes / 1_000} KB",
        < 1_000_000_000 => (bytes / 1_000_000.0).ToString("0.#", It) + " MB",
        _ => (bytes / 1_000_000_000.0).ToString("0.#", It) + " GB",
    };
}
