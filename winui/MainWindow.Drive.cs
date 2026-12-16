using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>Drive: the files of the user's Nextcloud (apps/mailcraft-host/src/drive.rs reaches it),
/// laid out as a web drive is: File, Condivisi and Cestino on the left, with "Aggiungi account" and the
/// space used under them; the folder's path, "Crea o carica" and the filters by kind on top; the list
/// in columns that are widened by dragging their edges. Folders open with a double click, files with
/// their app; files dragged in from Explorer are uploaded.</summary>
public sealed partial class MainWindow
{
    /// <summary>A file or folder as the list shows it.</summary>
    private sealed record DriveItem(string Name, bool Folder, DateTime Modified, long Size, string Path, string Type, string? TrashId = null, string? Note = null);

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
    private readonly List<ToggleButton> _driveFilters = new();
    private string? _driveKind;
    private int _driveSort; // the column sorted by: 0 name, 1 date, 2 size, 3 sharing
    private bool _driveDescending;
    private int _driveSelected = -1;
    private List<DriveItem> _driveItems = new();
    private string _drivePlace = "File";
    /// <summary>The folder shown under File, from the account's top (no leading or trailing /).</summary>
    private string _drivePath = "";
    private BreadcrumbBar? _driveCrumbs;
    private TextBlock? _driveSubtitle;
    private ProgressBar? _driveSpaceBar;
    private TextBlock? _driveSpaceText;
    private ComboBox? _driveAccountBox;
    private Button? _driveCreate;
    private Button? _driveEmpty;
    private Button? _driveFourth;
    private ListView? _drivePlaces;
    private bool _driveLoading;
    private Grid? _driveCard;
    /// <summary>Set while a shared folder is opened under File, so picking File keeps its path.</summary>
    private bool _driveKeepPath;

    private FrameworkElement BuildDrive()
    {
        var root = new Grid { ColumnSpacing = 24 };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var side = DriveSide();
        root.Children.Add(side);
        var main = DriveMain();
        // File, Condivisi and Cestino start level with the list's header, under the title and filters.
        main.LayoutUpdated += (_, _) =>
        {
            if (_driveCard is null || _driveCard.ActualHeight <= 0) { return; }
            var top = _driveCard.TransformToVisual(main).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
            if (Math.Abs(side.Margin.Top - top) > 0.5) { side.Margin = new Thickness(0, top, 0, 0); }
        };
        Grid.SetColumn(main, 1);
        root.Children.Add(main);
        _ = DriveStart();
        return root;
    }

    /// <summary>The left column: the three places, and the space used at the bottom.</summary>
    private FrameworkElement DriveSide()
    {
        var side = new Grid { Padding = new Thickness(0, 0, 0, 8) };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // The account shown, when there are more than one.
        _driveAccountBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(12, 0, 12, 8), Visibility = Visibility.Collapsed, PlaceholderText = "Account" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_driveAccountBox, "Account Nextcloud");
        _driveAccountBox.SelectionChanged += async (_, _) =>
        {
            if (_driveAccountBox.SelectedItem is ComboBoxItem { Tag: string id } && id != _driveAccount)
            {
                _driveAccount = id;
                _drivePath = "";
                await LoadDrive(_drivePlace);
            }
        };
        var top = new StackPanel();
        top.Children.Add(_driveAccountBox);
        var places = _drivePlaces = new ListView { SelectionMode = ListViewSelectionMode.Single };
        foreach (var (glyph, label) in new[] { ("\uE8B7", "File"), ("\uE72D", "Condivisi"), ("\uE74D", "Cestino") })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Padding = new Thickness(0, 6, 0, 6) };
            row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            places.Items.Add(new ListViewItem { Content = row, Tag = label });
        }
        places.SelectedIndex = 0;
        places.SelectionChanged += async (_, _) =>
        {
            if (places.SelectedItem is ListViewItem { Tag: string place })
            {
                if (place == "File" && !_driveKeepPath) { _drivePath = ""; }
                _driveKeepPath = false;
                await LoadDrive(place);
            }
        };
        top.Children.Add(places);
        side.Children.Add(top);

        // "Aggiungi account" just above the space left.
        var bottom = new StackPanel { Spacing = 8, Padding = new Thickness(12, 12, 12, 4) };
        var add = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), Padding = new Thickness(0, 6, 0, 6) };
        var addFace = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        addFace.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 16 });
        addFace.Children.Add(new TextBlock { Text = "Aggiungi account", VerticalAlignment = VerticalAlignment.Center });
        add.Content = addFace;
        add.Click += async (_, _) => await AddNextcloud();
        bottom.Children.Add(add);
        var space = new StackPanel { Spacing = 8, Padding = new Thickness(0, 8, 0, 0) };
        space.Children.Add(new TextBlock { Text = "Spazio", Style = TextStyle("BodyStrongTextBlockStyle") });
        _driveSpaceBar = new ProgressBar { Value = 0, Maximum = 100, Foreground = new SolidColorBrush(DriveViolet) };
        space.Children.Add(_driveSpaceBar);
        _driveSpaceText = new TextBlock { Text = "", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
        space.Children.Add(_driveSpaceText);
        bottom.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Res("DividerStrokeColorDefaultBrush"), Child = space });
        Grid.SetRow(bottom, 2);
        side.Children.Add(bottom);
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
        // Where the list is: File › Foto › Viaggi, each part going back to it.
        _driveCrumbs = new BreadcrumbBar { FontSize = 28 };
        _driveCrumbs.ItemClicked += async (_, e) =>
        {
            if (_drivePlace != "File") { return; }
            var parts = _drivePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            _drivePath = string.Join('/', parts.Take(e.Index));
            await LoadDrive("File");
        };
        titles.Children.Add(_driveCrumbs);
        _driveSubtitle = new TextBlock { Text = "", Style = TextStyle("CaptionTextBlockStyle"), Opacity = 0.7 };
        titles.Children.Add(_driveSubtitle);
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
        var createMenu = new MenuFlyout();
        var newFolder = new MenuFlyoutItem { Text = "Nuova cartella", Icon = new FontIcon { Glyph = "\uE8F4" } };
        newFolder.Click += async (_, _) => await DriveNewFolder();
        var upload = new MenuFlyoutItem { Text = "Carica file", Icon = new FontIcon { Glyph = "\uE898" } };
        upload.Click += async (_, _) => await DriveUploadPicked();
        createMenu.Items.Add(newFolder);
        createMenu.Items.Add(upload);
        create.Flyout = createMenu;
        _driveCreate = create;
        _driveEmpty = DrivePill("\uE74D", "Svuota cestino");
        _driveEmpty.VerticalAlignment = VerticalAlignment.Center;
        _driveEmpty.Visibility = Visibility.Collapsed;
        _driveEmpty.Click += async (_, _) => await DriveEmptyTrash();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_driveEmpty);
        actions.Children.Add(create);
        Grid.SetColumn(actions, 1);
        top.Children.Add(actions);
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
        var card = _driveCard = new Grid { Background = Res("CardBackgroundFillColorDefaultBrush"), CornerRadius = new CornerRadius(8), BorderBrush = Res("CardStrokeColorDefaultBrush"), BorderThickness = new Thickness(1) };
        card.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _driveHeader = new Grid { Height = 44, Padding = new Thickness(8, 0, 8, 0), BorderBrush = Res("DividerStrokeColorDefaultBrush"), BorderThickness = new Thickness(0, 0, 0, 1) };
        _driveRows = new Grid { Padding = new Thickness(8, 0, 8, 8) };
        var widths = new[] { (480.0, 160.0), (200.0, 110.0), (150.0, 90.0), (-1.0, 110.0) };
        var names = new[] { "Nome", "Data modifica", "Dimensione", "Tipo" };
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
            if (i == names.Length - 1) { _driveFourth = head; }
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
        // Files dragged in from Explorer: uploaded to the folder shown.
        card.AllowDrop = true;
        card.DragOver += (_, e) =>
        {
            if (_drivePlace == "File" && _driveDragged is null && e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                e.DragUIOverride.Caption = "Carica qui";
            }
        };
        card.Drop += async (_, e) =>
        {
            if (_drivePlace == "File" && _driveDragged is null && e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                await DriveUploadDropped(e.DataView, _drivePath);
            }
        };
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
            2 => i => i.Size,
            3 => i => DriveFourth(i),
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
            ground.IsDoubleTapEnabled = true;
            ground.DoubleTapped += async (_, _) => await DriveOpen(item);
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
            DriveCell(DriveText(item.Folder && item.Size == 0 ? "" : DriveSize(item.Size)), r, 2);
            DriveCell(DriveText(DriveFourth(item)), r, 3);
        }
        if (sorted.Count == 0)
        {
            _driveRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(80) });
            var none = new TextBlock
            {
                Text = _driveLoading ? "Caricamento…" : _driveAccount is null ? "Nessun account Nextcloud: premi «Aggiungi account» qui a sinistra per vedere i tuoi file." : _drivePlace == "Cestino" ? "Il cestino è vuoto." : "Nessun file qui.",
                Opacity = 0.7,
                Margin = new Thickness(8, 24, 8, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            Grid.SetColumnSpan(none, 4);
            _driveRows.Children.Add(none);
        }
    }

    /// <summary>The item being dragged in the list, while it is.</summary>
    private DriveItem? _driveDragged;

    /// <summary>The menu last opened on a row, so one gesture opens it once.</summary>
    private MenuFlyout? _driveMenu;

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

    /// <summary>A folder in the colours of the suite's warm yellow; a document, sheet or presentation
    /// by its own icon; any other file by its kind's symbol and colour.</summary>
    private static FrameworkElement DriveIcon(DriveItem item)
    {
        if (item.Folder)
        {
            return new FontIcon { Glyph = "", FontSize = 22, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xF5, 0xB0, 0x2E)) };
        }
        var ext = System.IO.Path.GetExtension(item.Name).ToLowerInvariant();
        // Documenti's, Tabelle's and Presentazioni's files: their own icon, as in Explorer.
        var own = Launch.ModuleFor(item.Name) switch
        {
            "documents" when ext is not (".txt" or ".md") => "DocumentsFile.png",
            "sheets" => "SheetsFile.png",
            "slides" => "SlidesFile.png",
            _ => null,
        };
        if (own is not null)
        {
            return new Image
            {
                Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", own))),
                Width = 24,
                Height = 24,
            };
        }
        foreach (var (_, glyph, color, exts) in DriveKinds)
        {
            if (exts.Contains(ext)) { return new FontIcon { Glyph = glyph, FontSize = 20, Foreground = new SolidColorBrush(color) }; }
        }
        return new FontIcon { Glyph = "", FontSize = 20 };
    }

    /// <summary>When a file was changed, as the list says it: "ieri alle 18:20", "11 ottobre", "6 dic 2022".</summary>
    private static string DriveWhen(DateTime t)
    {
        if (t == DateTime.MinValue) { return ""; }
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
