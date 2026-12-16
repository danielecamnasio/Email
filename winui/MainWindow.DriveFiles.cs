using System.Text.Json.Nodes;
using Email.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Email;

/// <summary>
/// Drive's files on Nextcloud: listing a place (File, Condivisi, Cestino), opening, downloading,
/// uploading, new folders, renaming, moving by dragging onto a folder, the trash, and the space
/// left. Each is one of the host's <c>drive.*</c> requests; the list is read again after a change.
/// </summary>
public sealed partial class MainWindow
{
    private async Task DriveStart()
    {
        await LoadDriveAccounts();
        ShowDriveAccounts();
        await LoadDrive("File");
    }

    /// <summary>The account picker, shown when there is more than one account.</summary>
    private void ShowDriveAccounts()
    {
        if (_driveAccountBox is null) { return; }
        _driveAccountBox.Items.Clear();
        foreach (var a in _driveAccounts)
        {
            var id = a?["id"]?.GetValue<string>() ?? "";
            var item = new ComboBoxItem { Content = a?["name"]?.GetValue<string>() ?? id, Tag = id };
            _driveAccountBox.Items.Add(item);
            if (id == _driveAccount) { _driveAccountBox.SelectedItem = item; }
        }
        _driveAccountBox.Visibility = _driveAccounts.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A Drive request for the account shown; null (and said) when it failed.</summary>
    private async Task<JsonNode?> DriveCall(string method, JsonObject? p = null)
    {
        if (_host is null || _driveAccount is null) { return null; }
        p ??= new JsonObject();
        p["account"] = _driveAccount;
        try { return await _host.Drive(method, p); }
        catch (EngineException e) { Say(e.Message, true); return null; }
    }

    /// <summary>A place's list read from Nextcloud and shown.</summary>
    private async Task LoadDrive(string place)
    {
        _drivePlace = place;
        _driveSelected = -1;
        _driveItems = new();
        _driveLoading = _driveAccount is not null;
        DriveShowPlace();
        ShowDrive();
        if (_driveAccount is null) { DriveShowSpace(null); return; }
        var answer = place switch
        {
            "Condivisi" => await DriveCall("drive.shared"),
            "Cestino" => await DriveCall("drive.trash"),
            _ => await DriveCall("drive.list", new JsonObject { ["path"] = _drivePath }),
        };
        _driveLoading = false;
        // Another place picked meanwhile: its own answer shows.
        if (place != _drivePlace) { return; }
        var list = new List<DriveItem>();
        foreach (var i in answer?["items"]?.AsArray() ?? new JsonArray())
        {
            if (i is null) { continue; }
            var seconds = i["modified"]?.GetValue<long>() ?? 0;
            var when = seconds > 0 ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : DateTime.MinValue;
            var path = i["path"]?.GetValue<string>() ?? "";
            var note = place switch
            {
                "Condivisi" => i["owner"]?.GetValue<string>() is { Length: > 0 } owner ? "Da " + owner : "",
                "Cestino" => path.Contains('/') ? path[..path.LastIndexOf('/')] : "File",
                _ => null,
            };
            list.Add(new DriveItem(i["name"]?.GetValue<string>() ?? "", i["folder"]?.GetValue<bool>() ?? false, when, i["size"]?.GetValue<long>() ?? 0,
                path, i["type"]?.GetValue<string>() ?? "", i["trashId"]?.GetValue<string>(), note));
        }
        _driveItems = list;
        if (place == "File") { DriveShowSpace(answer?["quota"]); }
        ShowDrive();
    }

    /// <summary>The title, its path, the subtitle and the buttons of the place shown.</summary>
    private void DriveShowPlace()
    {
        if (_driveCrumbs is not null)
        {
            var parts = new List<string> { _drivePlace };
            if (_drivePlace == "File") { parts.AddRange(_drivePath.Split('/', StringSplitOptions.RemoveEmptyEntries)); }
            _driveCrumbs.ItemsSource = parts;
        }
        var account = _driveAccounts.FirstOrDefault(a => a?["id"]?.GetValue<string>() == _driveAccount)?["name"]?.GetValue<string>();
        if (_driveSubtitle is not null) { _driveSubtitle.Text = account ?? "Nessun account Nextcloud"; }
        // "Crea o carica" always under File: with no account yet, it offers to add one first.
        if (_driveCreate is not null) { _driveCreate.Visibility = _drivePlace == "File" ? Visibility.Visible : Visibility.Collapsed; }
        if (_driveEmpty is not null) { _driveEmpty.Visibility = _drivePlace == "Cestino" && _driveAccount is not null ? Visibility.Visible : Visibility.Collapsed; }
        if (_driveFourth is not null) { _driveFourth.Content = _drivePlace switch { "Condivisi" => "Condiviso da", "Cestino" => "Posizione originale", _ => "Tipo" }; }
    }

    /// <summary>The space used and what's left, as Nextcloud says it (none said: unlimited).</summary>
    private void DriveShowSpace(JsonNode? quota)
    {
        if (_driveSpaceBar is null || _driveSpaceText is null) { return; }
        static long? Bytes(JsonNode? n) => n is JsonValue v && v.TryGetValue<long>(out var b) ? b : null;
        var used = Bytes(quota?["used"]);
        var free = Bytes(quota?["available"]);
        if (used is null) { _driveSpaceBar.Value = 0; _driveSpaceText.Text = _driveAccount is null ? "Nessun account" : ""; return; }
        if (free is long f)
        {
            var total = used.Value + f;
            _driveSpaceBar.Value = total > 0 ? 100.0 * used.Value / total : 0;
            _driveSpaceText.Text = $"{DriveSize(used.Value)} usati di {DriveSize(total)} · liberi {DriveSize(f)}";
        }
        else
        {
            _driveSpaceBar.Value = 0;
            _driveSpaceText.Text = $"{DriveSize(used.Value)} usati · spazio senza limite";
        }
    }

    /// <summary>The fourth column: the kind of file, who shared it, or where it was before the trash.</summary>
    private string DriveFourth(DriveItem item)
    {
        if (item.Note is { } note) { return note; }
        if (item.Folder) { return "Cartella"; }
        var ext = System.IO.Path.GetExtension(item.Name).ToLowerInvariant();
        foreach (var (label, _, _, exts) in DriveKinds) { if (exts.Contains(ext)) { return label == "Documenti" ? "Documento" : label == "Immagini" ? "Immagine" : label; } }
        return ext.Length > 1 ? "File " + ext[1..].ToUpperInvariant() : "File";
    }

    /// <summary>A folder opened in the list; a file downloaded and opened with its app.</summary>
    private async Task DriveOpen(DriveItem item)
    {
        if (_drivePlace == "Cestino") { return; }
        if (item.Folder)
        {
            _drivePath = item.Path;
            if (_drivePlace != "File" && _drivePlaces is not null) { _driveKeepPath = true; _drivePlaces.SelectedIndex = 0; return; }
            await LoadDrive("File");
            return;
        }
        var folder = Path.Combine(Path.GetTempPath(), "Deskloft", "Drive", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var to = Path.Combine(folder, SafeName(item.Name));
        Say($"Apro «{item.Name}»…", false);
        if (await DriveCall("drive.download", new JsonObject { ["path"] = item.Path, ["to"] = to }) is not null)
        {
            Say("", false);
            await OpenFile(to);
        }
    }

    private async Task DriveDownload(DriveItem item)
    {
        var ext = System.IO.Path.GetExtension(item.Name);
        var to = await PickSave(System.IO.Path.GetFileNameWithoutExtension(item.Name), ext.Length > 1 ? "File " + ext[1..].ToUpperInvariant() : "File", ext.Length > 0 ? ext : ".bin");
        if (to is null) { return; }
        Say($"Scarico «{item.Name}»…", false);
        if (await DriveCall("drive.download", new JsonObject { ["path"] = item.Path, ["to"] = to }) is not null) { Say("Scaricato in " + to, false); }
    }

    /// <summary>With no Nextcloud account there is nowhere to create or upload: one is added first.</summary>
    private async Task<bool> DriveNeedsAccount()
    {
        if (_driveAccount is not null) { return false; }
        Say("Per creare o caricare file serve un account Nextcloud: aggiungilo qui.", false);
        await AddNextcloud();
        return true;
    }

    private async Task DriveNewFolder()
    {
        if (await DriveNeedsAccount()) { return; }
        var box = new TextBox { Header = "Nome della cartella", Text = "Nuova cartella" };
        box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        var form = new FormPopup(this) { Title = "Nuova cartella", Content = box, PrimaryButtonText = "Crea" };
        if (await form.ShowAsync() != ContentDialogResult.Primary) { return; }
        var name = box.Text.Trim();
        if (name.Length == 0 || name.Contains('/') || name.Contains('\\')) { Say("Nome della cartella non valido.", true); return; }
        var path = _drivePath.Length == 0 ? name : _drivePath + "/" + name;
        if (await DriveCall("drive.mkdir", new JsonObject { ["path"] = path }) is not null) { await LoadDrive("File"); }
    }

    private async Task DriveUploadPicked()
    {
        if (await DriveNeedsAccount()) { return; }
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var files = await picker.PickMultipleFilesAsync();
        if (files is null || files.Count == 0) { return; }
        await DriveUpload(files.Select(f => f.Path).ToList(), _drivePath);
    }

    private async Task DriveUploadDropped(Windows.ApplicationModel.DataTransfer.DataPackageView data, string folder)
    {
        var items = await data.GetStorageItemsAsync();
        var files = items.OfType<Windows.Storage.StorageFile>().Select(f => f.Path).Where(p => p.Length > 0).ToList();
        if (items.Any(i => i is Windows.Storage.StorageFolder)) { Say("Le cartelle non si caricano trascinandole: carica i file che contengono.", false); }
        await DriveUpload(files, folder);
    }

    private async Task DriveUpload(List<string> files, string folder)
    {
        var done = 0;
        foreach (var f in files)
        {
            Say($"Carico «{Path.GetFileName(f)}» ({done + 1} di {files.Count})…", false);
            if (await DriveCall("drive.upload", new JsonObject { ["from"] = f, ["folder"] = folder }) is null) { break; }
            done++;
        }
        if (done > 0) { Say(done == 1 ? "File caricato." : $"{done} file caricati.", false); }
        if (_drivePlace == "File") { await LoadDrive("File"); }
    }

    private async Task DriveEmptyTrash()
    {
        var sure = new FormPopup(this)
        {
            Title = "Svuotare il cestino?",
            Content = new TextBlock { Text = "Tutto quello che c'è nel cestino di Nextcloud viene eliminato per sempre: non si potrà recuperare.", TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Svuota",
        };
        if (await sure.ShowAsync() != ContentDialogResult.Primary) { return; }
        if (await DriveCall("drive.emptyTrash") is not null) { await LoadDrive("Cestino"); }
    }

    /// <summary>A row dragged onto a folder moves there; a folder takes files dropped from Explorer.</summary>
    private void DriveDragAndDrop(Border ground, DriveItem item)
    {
        if (_drivePlace != "File") { return; }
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
            e.Handled = true;
            ground.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x40, DriveViolet.R, DriveViolet.G, DriveViolet.B));
        };
        ground.DragLeave += (_, _) => ground.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ground.Drop += async (_, e) =>
        {
            e.Handled = true;
            ground.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            if (_driveDragged is { } dragged && !ReferenceEquals(dragged, item))
            {
                _driveDragged = null;
                if (await DriveCall("drive.rename", new JsonObject { ["from"] = dragged.Path, ["to"] = item.Path + "/" + dragged.Name }) is not null)
                {
                    Say($"«{dragged.Name}» spostato in {item.Name}.", false);
                    await LoadDrive("File");
                }
            }
            else if (_driveDragged is null && e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                await DriveUploadDropped(e.DataView, item.Path);
            }
        };
    }

    /// <summary>What can be done with a file or folder, or with what's in the trash.</summary>
    private MenuFlyout DriveMenu(DriveItem item)
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, Func<Task> act)
        {
            var i = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
            i.Click += async (_, _) => await act();
            menu.Items.Add(i);
        }
        if (_drivePlace == "Cestino")
        {
            Add("Ripristina", "", async () =>
            {
                if (await DriveCall("drive.restore", new JsonObject { ["trashId"] = item.TrashId }) is not null) { Say($"«{item.Name}» ripristinato.", false); await LoadDrive("Cestino"); }
            });
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Elimina definitivamente", "", async () =>
            {
                if (await DriveCall("drive.deleteForever", new JsonObject { ["trashId"] = item.TrashId }) is not null) { await LoadDrive("Cestino"); }
            });
            return menu;
        }
        Add("Apri", item.Folder ? "" : "", () => DriveOpen(item));
        if (!item.Folder) { Add("Scarica", "", () => DriveDownload(item)); }
        if (_drivePlace == "File")
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add("Rinomina", "", () => RenameDriveItem(item));
            Add("Elimina", "", async () =>
            {
                if (await DriveCall("drive.delete", new JsonObject { ["path"] = item.Path }) is not null) { Say($"«{item.Name}» spostato nel cestino.", false); await LoadDrive("File"); }
            });
        }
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
        var form = new FormPopup(this) { Title = "Rinomina", Content = box, PrimaryButtonText = "Rinomina" };
        if (await form.ShowAsync() != ContentDialogResult.Primary) { return; }
        var name = box.Text.Trim();
        if (name.Length == 0 || name == item.Name) { return; }
        if (name.Contains('/') || name.Contains('\\')) { Say("Il nome non può contenere / o \\.", true); return; }
        var folder = item.Path.Contains('/') ? item.Path[..item.Path.LastIndexOf('/')] : "";
        var to = folder.Length == 0 ? name : folder + "/" + name;
        if (await DriveCall("drive.rename", new JsonObject { ["from"] = item.Path, ["to"] = to }) is not null) { await LoadDrive("File"); }
    }
}
