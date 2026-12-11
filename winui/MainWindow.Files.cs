namespace Email;

/// <summary>Picking files to save to and to open, and opening a file with the app Windows has for it.</summary>
public sealed partial class MainWindow
{
    /// <summary>A file to write, chosen by the user; null when they cancel.</summary>
    private async Task<string?> PickSave(string name, string kind, string extension)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = SafeName(name) };
        picker.FileTypeChoices.Add(kind, new List<string> { extension });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSaveFileAsync())?.Path;
    }

    /// <summary>A file to read, of one of <paramref name="extensions"/>; null when cancelled.</summary>
    private async Task<string?> PickOpen(params string[] extensions)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        foreach (var x in extensions) { picker.FileTypeFilter.Add(x); }
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSingleFileAsync())?.Path;
    }

    /// <summary>A file just written opened with its app (a PDF in the PDF reader, to print it there).</summary>
    private async Task OpenFile(string path)
    {
        try
        {
            if (File.Exists(path)) { await Windows.System.Launcher.LaunchFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(path)); }
        }
        catch (Exception e)
        {
            Say("Impossibile aprire il file: " + e.Message, true);
        }
    }
}
