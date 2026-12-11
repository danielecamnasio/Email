using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>The mail view's three panes (folders, list, reading) made wider or narrower by
/// dragging the borders between them; the widths are kept for the next time.</summary>
public sealed partial class MainWindow
{
    private void BuildSplitters()
    {
        var cols = MailView.ColumnDefinitions;
        if (cols.Count < 3) { return; }
        if (_look.FolderWidth >= cols[0].MinWidth) { cols[0].Width = new GridLength(_look.FolderWidth); }
        if (_look.ListWidth >= cols[1].MinWidth) { cols[1].Width = new GridLength(_look.ListWidth); }
        for (var i = 0; i < 2; i++)
        {
            var handle = new Views.PaneSplitter(MailView, cols[i], cols[i + 1]);
            Grid.SetColumn(handle, i);
            handle.Moved += () =>
            {
                _look.FolderWidth = cols[0].ActualWidth;
                _look.ListWidth = cols[1].ActualWidth;
                _look.Save();
            };
            MailView.Children.Add(handle);
        }
    }
}
