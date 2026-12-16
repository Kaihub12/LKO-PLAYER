using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Desktop.App;

// Animações curtas, sem repetição, desligadas no modo econômico e quando o Windows pede menos movimento.
public static class Motion
{
    internal static bool Enabled { get; set; }
    static bool Active => Enabled && SystemParameters.ClientAreaAnimation;

    public static readonly DependencyProperty LiftProperty = Register("Lift", (element, on) =>
    {
        element.MouseEnter -= Grow; element.MouseLeave -= Shrink;
        if (on) { element.MouseEnter += Grow; element.MouseLeave += Shrink; }
    });
    public static readonly DependencyProperty RevealProperty = Register("Reveal", (element, on) =>
    {
        element.IsVisibleChanged -= Fade;
        if (on) element.IsVisibleChanged += Fade;
    });
    public static readonly DependencyProperty ForwardWheelProperty = Register("ForwardWheel", (element, on) =>
    {
        element.PreviewMouseWheel -= Wheel;
        if (on) element.PreviewMouseWheel += Wheel;
    });

    public static bool GetLift(DependencyObject o) => (bool)o.GetValue(LiftProperty);
    public static void SetLift(DependencyObject o, bool value) => o.SetValue(LiftProperty, value);
    public static bool GetReveal(DependencyObject o) => (bool)o.GetValue(RevealProperty);
    public static void SetReveal(DependencyObject o, bool value) => o.SetValue(RevealProperty, value);
    public static bool GetForwardWheel(DependencyObject o) => (bool)o.GetValue(ForwardWheelProperty);
    public static void SetForwardWheel(DependencyObject o, bool value) => o.SetValue(ForwardWheelProperty, value);

    static DependencyProperty Register(string name, Action<FrameworkElement, bool> changed) =>
        DependencyProperty.RegisterAttached(name, typeof(bool), typeof(Motion), new PropertyMetadata(false,
            (o, e) => { if (o is FrameworkElement element) changed(element, (bool)e.NewValue); }));

    static void Grow(object sender, MouseEventArgs e) { if (Active) Scale((FrameworkElement)sender, 1.04); }
    static void Shrink(object sender, MouseEventArgs e) => Scale((FrameworkElement)sender, 1);

    static void Scale(FrameworkElement element, double to)
    {
        if (element.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
        {
            if (to == 1) return;
            element.RenderTransformOrigin = new Point(.5, .5);
            element.RenderTransform = scale = new ScaleTransform(1, 1);
        }
        var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(130)) { EasingFunction = new QuadraticEase() };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    static void Fade(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && Active)
            ((UIElement)sender).BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });
    }

    // Prateleiras horizontais não podem prender a rolagem vertical da página. Shift + roda rola a fileira.
    static void Wheel(object sender, MouseWheelEventArgs e)
    {
        var shelf = (ScrollViewer)sender;
        e.Handled = true;
        if (Keyboard.Modifiers == ModifierKeys.Shift)
        {
            shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset - e.Delta);
            return;
        }
        if (VisualTreeHelper.GetParent(shelf) is UIElement parent)
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = shelf });
    }
}
