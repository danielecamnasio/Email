using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Email;

/// <summary>Events dragged to another day or hour: in the month to another day at the same
/// time, in the day and week views to the hour they're dropped on (by quarter hours), or to a
/// day's all-day row. The engine moves them (event.move); a series' occurrence moves alone.</summary>
public sealed partial class MainWindow
{
    private CalEvent? _draggedEvent;
    /// <summary>How far down the event it was taken, so it lands where it was held.</summary>
    private double _draggedEventGrab;

    private void Draggable(Button b, CalEvent e)
    {
        if (IsHoliday(e)) { return; }
        b.CanDrag = true;
        b.DragStarting += (_, args) =>
        {
            _draggedEvent = e;
            _draggedEventGrab = Math.Max(0, args.GetPosition(b).Y);
            args.Data.SetText(e.Title);
            args.Data.RequestedOperation = DataPackageOperation.Move;
        };
        b.DropCompleted += (_, _) => _draggedEvent = null;
    }

    private void Accept(UIElement target)
    {
        target.AllowDrop = true;
        target.DragOver += (_, args) =>
        {
            if (_draggedEvent is null) { return; }
            args.AcceptedOperation = DataPackageOperation.Move;
            args.DragUIOverride.Caption = "Sposta";
            args.DragUIOverride.IsGlyphVisible = false;
        };
    }

    /// <summary>Dropped on a day: the same time that day.</summary>
    private void DropDay(UIElement target, DateTime day)
    {
        Accept(target);
        target.Drop += async (_, _) =>
        {
            if (_draggedEvent is not { } e) { return; }
            _draggedEvent = null;
            await MoveEvent(e, (long)(day.Date - e.Start.Date).TotalSeconds);
        };
    }

    /// <summary>Dropped on a day's hours: there, by quarter hours (an all-day event: that day).</summary>
    private void DropHour(Canvas target, DateTime day)
    {
        Accept(target);
        target.Drop += async (_, args) =>
        {
            if (_draggedEvent is not { } e) { return; }
            _draggedEvent = null;
            if (e.AllDay)
            {
                await MoveEvent(e, (long)(day.Date - e.Start.Date).TotalSeconds);
                return;
            }
            var y = args.GetPosition(target).Y - _draggedEventGrab;
            var minutes = Math.Clamp(Math.Round(y / HourHeight * 4) * 15, 0, (24 * 60) - 15);
            var start = day.Date.AddMinutes(minutes);
            await MoveEvent(e, (long)(start - e.Start).TotalSeconds);
        };
    }

    private async Task MoveEvent(CalEvent e, long by)
    {
        if (by == 0) { return; }
        var p = new JsonObject { ["uid"] = e.Uid, ["account"] = e.Account, ["by"] = by };
        if (e.Recurring && e.Occurrence != 0) { p["occurrence"] = e.Occurrence; }
        await Run("event.move", p);
        await LoadCalendar();
    }
}
