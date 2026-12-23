using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace UI.WPF.Controls;

public sealed class Knob : RangeBase
{
    Point anchor;
    double initial;
    public Knob()
    {
        Focusable = true;
        Cursor = Cursors.SizeNS;
        ValueChanged += (_, _) => InvalidateVisual();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus(); CaptureMouse(); anchor = e.GetPosition(this); initial = Value; e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured) Adjust((anchor.Y - e.GetPosition(this).Y) / 150, initial);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Adjust(Math.Sign(e.Delta) * 0.01, Value); e.Handled = true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Down or Key.Right or Key.Up)
        {
            Adjust(e.Key is Key.Left or Key.Down ? -0.01 : 0.01, Value);
            e.Handled = true;
        }
    }
    void Adjust(double delta, double start) => SetCurrentValue(ValueProperty,
        Math.Clamp(start + delta * (Maximum - Minimum) * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1), Minimum, Maximum));

    protected override void OnRender(DrawingContext dc)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double r = Math.Min(center.X, center.Y) - 4;
        if (r <= 0 || Maximum <= Minimum) return;
        Point P(double t, double radius)
        {
            double a = (135 + 270 * t) * Math.PI / 180;
            return new(center.X + radius * Math.Cos(a), center.Y + radius * Math.Sin(a));
        }
        void Arc(double length, Brush brush)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(P(0, r), false, false);
                ctx.ArcTo(P(length, r), new(r, r), 0, length > 2.0 / 3, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, new Pen(brush, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
        Brush accent = (Brush)FindResource("Mint");
        double fraction = (Value - Minimum) / (Maximum - Minimum);
        Arc(1, (Brush)FindResource("Line"));
        if (fraction > 0) Arc(fraction, accent);
        dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(64, 72, 82), Color.FromRgb(26, 30, 38), 90),
            new Pen(IsKeyboardFocused ? accent : (Brush)FindResource("Line"), 1), center, r - 5, r - 5);
        dc.DrawLine(new Pen(accent, 2), P(fraction, r * 0.4), P(fraction, r - 7));
    }
}
