using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Taskly.Models;
using Taskly.ViewModels;

namespace Taskly;

public partial class MainWindow
{
    private Point _origin;
    private DocumentEntry? _source;
    private bool _dragging;
    private DropMark? _marker;
    private readonly DispatcherTimer _scroll = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private ScrollViewer? _scroller;
    private int _direction;

    private void GripDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _origin = e.GetPosition(this);
        _source = ((FrameworkElement)sender).DataContext as DocumentEntry;
        if (_source == null || !_document.Contains(_source)) return;
        var handle = (FrameworkElement)sender;
        handle.PreviewMouseLeftButtonUp -= ReleaseGrip;
        handle.PreviewMouseLeftButtonUp += ReleaseGrip;
        handle.CaptureMouse();
    }

    private void ReleaseGrip(object sender, MouseButtonEventArgs e)
    {
        ((FrameworkElement)sender).ReleaseMouseCapture();
        _source = null;
    }

    private void GripMove(object sender, MouseEventArgs e)
    {
        var handle = (FrameworkElement)sender;
        if (!handle.IsMouseCaptured || _dragging) return;
        if (e.LeftButton != MouseButtonState.Pressed) { handle.ReleaseMouseCapture(); return; }
        var moved = e.GetPosition(this) - _origin;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        handle.ReleaseMouseCapture();
        if (_source == null || !_document.Contains(_source)) return;
        _dragging = true;
        handle.PreviewMouseLeftButtonUp -= ReleaseGrip;
        _scroll.Tick += ScrollTick;
        try
        {
            DragDrop.DoDragDrop(handle, new DataObject(typeof(DocumentEntry), _source), DragDropEffects.Move);
        }
        finally
        {
            _dragging = false;
            _source = null;
            _scroll.Tick -= ScrollTick;
            ClearDrop();
        }
    }

    private void ScrollTick(object? sender, EventArgs e)
    {
        if (_scroller != null) _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + _direction * 18);
    }

    private void ClearDrop()
    {
        _scroll.Stop();
        ClearMark();
    }

    private void DragLeft(object sender, DragEventArgs e) => ClearDrop();
    private void DragOverRow(object sender, DragEventArgs e) => DragTarget(e, false);
    private void DropRow(object sender, DragEventArgs e) => DragTarget(e, true);

    private void DragTarget(DragEventArgs e, bool drop)
    {
        if (!_dragging || _source == null) return;
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (e.OriginalSource is not DependencyObject element) return;
        var list = Pages.IsAncestorOf(element) ? Pages : Document;
        var point = e.GetPosition(list);
        _direction = point.Y < 36 ? -1 : point.Y > list.ActualHeight - 36 ? 1 : 0;
        if (_direction != 0 && !drop)
        {
            _scroller = Find<ScrollViewer>(list);
            _scroll.Start();
        }
        else _scroll.Stop();
        if (ItemsControl.ContainerFromElement(list, element) is not ListBoxItem row) { ClearMark(); return; }
        var target = row.DataContext is AddTaskRow add ? add.Category : row.DataContext as DocumentEntry;
        if (target == null) { ClearMark(); return; }
        double y = e.GetPosition(row).Y / Math.Max(row.ActualHeight, 1);
        var where = _source is TaskItem && (target is not TaskItem || y is > .32 and < .68)
            ? Placement.Inside : y < .5 ? Placement.Before : Placement.After;
        if (!_document.CanMove(_source, target, where)) { ClearMark(); return; }
        e.Effects = DragDropEffects.Move;
        if (drop)
        {
            ClearDrop();
            _document.Move(_source, target, where);
            Sync();
            return;
        }
        if (_marker?.AdornedElement == row && _marker.Position == where) return;
        ClearMark();
        _marker = new DropMark(row, where, (Brush)FindResource("Accent"));
        AdornerLayer.GetAdornerLayer(row)?.Add(_marker);
    }

    private void ClearMark()
    {
        if (_marker != null) AdornerLayer.GetAdornerLayer(_marker.AdornedElement)?.Remove(_marker);
        _marker = null;
    }

    private sealed class DropMark : Adorner
    {
        private readonly Brush _color;
        public Placement Position { get; }
        public DropMark(UIElement target, Placement position, Brush color) : base(target)
        {
            Position = position;
            _color = color;
            IsHitTestVisible = false;
        }
        protected override void OnRender(DrawingContext dc)
        {
            var size = AdornedElement.RenderSize;
            var pen = new Pen(_color, 1.5);
            if (Position == Placement.Inside)
            {
                dc.PushOpacity(.10);
                dc.DrawRectangle(_color, null, new Rect(size));
                dc.Pop();
                dc.DrawRoundedRectangle(null, pen, new Rect(1, 1, Math.Max(0, size.Width - 2), Math.Max(0, size.Height - 2)), 4, 4);
            }
            else
            {
                var y = Position == Placement.Before ? 1 : size.Height - 1;
                dc.DrawLine(pen, new Point(4, y), new Point(size.Width - 4, y));
            }
        }
    }
}
