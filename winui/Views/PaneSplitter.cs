using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Email.Views;

/// <summary>The thin handle between two panes of the mail view: dragged, it widens one column
/// and narrows the next, each kept at least as wide as its <c>MinWidth</c>.</summary>
public sealed class PaneSplitter : Grid
{
    private readonly ColumnDefinition _left, _right;
    private readonly FrameworkElement _owner;
    private double _start, _from, _rightFrom;
    private bool _dragging;

    /// <summary>Told when a drag ends, to keep the widths.</summary>
    public event Action? Moved;

    public PaneSplitter(FrameworkElement owner, ColumnDefinition left, ColumnDefinition right)
    {
        _owner = owner;
        _left = left;
        _right = right;
        Width = 10;
        Margin = new Thickness(0, 0, -7, 0);
        HorizontalAlignment = HorizontalAlignment.Right;
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        // A line shown while the pointer is on the handle, so it's found.
        var line = new Border { Width = 2, CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0 };
        line.Background = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        Children.Add(line);
        PointerEntered += (_, _) => line.Opacity = 0.8;
        PointerExited += (_, _) => { if (!_dragging) { line.Opacity = 0; } };
        PointerPressed += Pressed;
        PointerMoved += Dragged;
        PointerReleased += Released;
        PointerCaptureLost += (_, _) => { _dragging = false; line.Opacity = 0; };
        ToolTipService.SetToolTip(this, "Trascina per allargare o stringere");
    }

    private void Pressed(object sender, PointerRoutedEventArgs e)
    {
        _dragging = CapturePointer(e.Pointer);
        _start = e.GetCurrentPoint(_owner).Position.X;
        _from = _left.ActualWidth;
        _rightFrom = _right.ActualWidth;
        e.Handled = true;
    }

    private void Dragged(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) { return; }
        var by = e.GetCurrentPoint(_owner).Position.X - _start;
        // The border between the two moves alone: what one column gains, the next gives, each
        // kept at its least width.
        var width = Math.Clamp(_from + by, _left.MinWidth, Math.Max(_left.MinWidth, _from + _rightFrom - _right.MinWidth));
        _left.Width = new GridLength(width);
        if (_right.Width.IsAbsolute) { _right.Width = new GridLength(Math.Max(_right.MinWidth, _rightFrom - (width - _from))); }
        e.Handled = true;
    }

    private void Released(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) { return; }
        _dragging = false;
        ReleasePointerCapture(e.Pointer);
        Moved?.Invoke();
        e.Handled = true;
    }
}
