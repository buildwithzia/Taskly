using System.Windows;
using System.Windows.Media.Animation;

namespace Taskly.Controls;

public static class Motion
{
    public static readonly DependencyProperty VisibleProperty =
        DependencyProperty.RegisterAttached("Visible", typeof(bool), typeof(Motion),
            new PropertyMetadata(false, (target, args) =>
                Fade((UIElement)target, (bool)args.NewValue ? 1 : 0, 110)));

    public static bool GetVisible(DependencyObject target) => (bool)target.GetValue(VisibleProperty);
    public static void SetVisible(DependencyObject target, bool value) => target.SetValue(VisibleProperty, value);

    public static void Fade(UIElement element, double to, int milliseconds, double? from = null)
    {
        var start = from ?? element.Opacity;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = to;
        if (!element.IsVisible || !SystemParameters.ClientAreaAnimation || start == to) return;

        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(
            start, to, TimeSpan.FromMilliseconds(milliseconds))
        { FillBehavior = FillBehavior.Stop });
    }
}
