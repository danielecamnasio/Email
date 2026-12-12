using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Email;

/// <summary>The mail view's three panes (folders, list, reading) made wider or narrower by
/// dragging the borders between them; the widths are kept for the next time.</summary>
public sealed partial class MainWindow
{
    private void BuildSplitters()
    {
        // Mail's ribbon scrolls sideways when it doesn't fit, as the modules' do.
        if (RibbonPanel.Child is Grid ribbon) { MakeScrollable(ribbon); }
        var cols = MailView.ColumnDefinitions;
        if (cols.Count < 3) { return; }
        if (_look.FolderWidth >= cols[0].MinWidth) { cols[0].Width = new GridLength(_look.FolderWidth); }
        if (_look.ListWidth >= cols[1].MinWidth) { cols[1].Width = new GridLength(_look.ListWidth); }
        // A narrower window: the list gives room first, then the folders, so the reading pane
        // keeps its least width; wider again, they're back as they were dragged.
        MailView.SizeChanged += (_, e) =>
        {
            var room = e.NewSize.Width - cols[2].MinWidth - 2 * MailView.ColumnSpacing;
            var folders = _look.FolderWidth >= cols[0].MinWidth ? _look.FolderWidth : 240;
            var list = _look.ListWidth >= cols[1].MinWidth ? _look.ListWidth : 380;
            var over = folders + list - room;
            if (over > 0)
            {
                var fromList = Math.Min(over, list - cols[1].MinWidth);
                list -= fromList;
                folders = Math.Max(cols[0].MinWidth, folders - (over - fromList));
            }
            cols[0].Width = new GridLength(folders);
            cols[1].Width = new GridLength(list);
        };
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
