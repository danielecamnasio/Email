using System.Text.Json.Nodes;
using Email.Engine;
using Email.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Email;

/// <summary>The open message's attachments: a look before opening (a picture, a text, an
/// attached message), and all of them saved at once.</summary>
public sealed partial class MainWindow
{
    private static readonly string[] PictureKinds = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".heic", ".tif", ".tiff"];

    private AttachmentItem? AttachmentAt(int index) => Attachments.FirstOrDefault(a => a.Index == index);

    private async void PreviewAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (_host is null || sender is not FrameworkElement { Tag: int index } || AttachmentAt(index) is not { } item) { return; }
        FrameworkElement shown;
        var ext = Path.GetExtension(item.Name).ToLowerInvariant();
        try
        {
            if (PictureKinds.Contains(ext))
            {
                // A picture: saved to a folder of the app's own and shown from there.
                var folder = Path.Combine(Path.GetTempPath(), "Email", "Anteprime");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, SafeName(item.Name));
                await _host.Run("attachment.save", new JsonObject { ["index"] = index, ["path"] = path });
                if (!File.Exists(path)) { return; }
                var picture = new BitmapImage();
                using (var stream = File.OpenRead(path))
                {
                    await picture.SetSourceAsync(stream.AsRandomAccessStream());
                }
                shown = new ScrollViewer
                {
                    Content = new Image { Source = picture, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform, MaxWidth = 900 },
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    ZoomMode = ZoomMode.Enabled,
                };
            }
            else
            {
                var answer = await _host.Run("attachment.preview", new JsonObject { ["index"] = index });
                var text = answer?["kind"]?.GetValue<string>() == "message"
                    ? $"Da: {answer["from"]?.GetValue<string>()}\nA: {answer["to"]?.GetValue<string>()}\nOggetto: {answer["subject"]?.GetValue<string>()}\n\n{answer["text"]?.GetValue<string>()}"
                    : answer?["text"]?.GetValue<string>() ?? "";
                if (answer?["truncated"]?.GetValue<bool>() == true) { text += "\n\n… (il resto si vede aprendo il file)"; }
                shown = new ScrollViewer
                {
                    Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono, Consolas") },
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                };
            }
        }
        catch (EngineException)
        {
            Say($"Di «{item.Name}» non c'è un'anteprima: aprilo con la sua app.", false);
            return;
        }
        var box = new Grid { Width = 820, Height = 560 };
        box.Children.Add(shown);
        var dialog = new ContentDialog
        {
            Title = item.Name,
            Content = box,
            PrimaryButtonText = "Apri",
            SecondaryButtonText = "Salva con nome…",
            CloseButtonText = "Chiudi",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = DialogRoot,
            RequestedTheme = DialogTheme,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 900.0;
        var choice = await dialog.ShowAsync();
        var tag = new Button { Tag = index };
        if (choice == ContentDialogResult.Primary) { OpenAttachment_Click(tag, new RoutedEventArgs()); }
        else if (choice == ContentDialogResult.Secondary) { SaveAttachment_Click(tag, new RoutedEventArgs()); }
    }

    private async void SaveAllAttachments_Click(object sender, RoutedEventArgs e)
    {
        if (_host is null || Attachments.Count == 0) { return; }
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        if (await picker.PickSingleFolderAsync() is not { } folder) { return; }
        try
        {
            await _host.Run("attachment.saveAll", new JsonObject { ["dir"] = folder.Path });
            Say($"Allegati salvati in {folder.Path}", false);
        }
        catch (EngineException ex)
        {
            Say(ex.Message, true);
        }
    }
}
