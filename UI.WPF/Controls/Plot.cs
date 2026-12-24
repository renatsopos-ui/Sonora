using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Core.Audio;
using Core.Audio.DSP;
using Core.Audio.DSP.MicEmulation;
using UI.WPF.ViewModels;

namespace UI.WPF.Controls;

public sealed class Plot : FrameworkElement
{
    public string Kind { get; set; } = "Wave";
    public static readonly DependencyProperty PreviewProperty = DependencyProperty.Register(nameof(Preview),
        typeof(Profile), typeof(Plot), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Profile? Preview { get => (Profile?)GetValue(PreviewProperty); set => SetValue(PreviewProperty, value); }
    BandControl? selected;
    Point? cursor;
    static readonly Brush GridLine = new SolidColorBrush(Color.FromRgb(47, 54, 64));
    static readonly Brush Aqua = new SolidColorBrush(Color.FromRgb(99, 239, 189));
    static readonly Brush Lilac = new SolidColorBrush(Color.FromRgb(180, 152, 255));
    static readonly Brush Sky = new SolidColorBrush(Color.FromRgb(101, 179, 255));
    static readonly Brush Text = new SolidColorBrush(Color.FromRgb(164, 176, 195));
    static readonly Typeface Font = new((FontFamily)Application.Current.FindResource("Mono"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    double W => Math.Max(1, ActualWidth - 52);
    double H => Math.Max(1, ActualHeight - 37);
    double X(double f) => 35 + W * Math.Log10(f / 20) / 3;
    double Hz(double x) => Math.Clamp(20 * Math.Pow(1000, (x - 35) / W), 20, 20000);
    int Range => Kind == "Voice" ? 12 : 24;
    double Y(double db) => 12 + H * (0.5 - Math.Clamp(db, -Range, Range) / (2 * Range));
    double Db(double y) => Math.Clamp(48 * (0.5 - (y - 12) / H), -24, 24);
    BandControl[] Bands(MainViewModel vm) => Kind == "Eq" ? vm.Eq : vm.Custom;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Kind == "Wave" || DataContext is not MainViewModel vm) return;
        var pt = e.GetPosition(this);
        selected = Bands(vm).FirstOrDefault(b => Math.Abs(X(b.Current.Hz) - pt.X) < 12 && Math.Abs(Y(b.Current.Gain) - pt.Y) < 13);
        if (selected != null) CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Kind == "Wave") return;
        cursor = e.GetPosition(this);
        if (selected != null)
        {
            selected.Frequency.Value = Hz(cursor.Value.X);
            selected.Gain.Value = Db(cursor.Value.Y);
        }
        InvalidateVisual();
    }
    protected override void OnMouseLeave(MouseEventArgs e) { cursor = null; InvalidateVisual(); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { selected = null; ReleaseMouseCapture(); }
    protected override void OnLostMouseCapture(MouseEventArgs e) { selected = null; }

    protected override void OnRender(DrawingContext dc)
    {
        if (DataContext is not MainViewModel vm || ActualWidth < 80 || ActualHeight < 30) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var grid = new Pen(GridLine, 1);
        void Label(string s, double x, double y) => dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, Font, 11, Text, VisualTreeHelper.GetDpi(this).PixelsPerDip), new(x, y));
        void Path(int steps, Func<int, Point> next, Brush color, double thickness, bool fill = false)
        {
            var line = new StreamGeometry();
            using (var context = line.Open())
            {
                context.BeginFigure(next(0), fill, false);
                for (int i = 1; i <= steps; i++) context.LineTo(next(i), true, true);
                if (fill) { context.LineTo(new(X(20000), Y(-24)), false, false); context.LineTo(new(X(20), Y(-24)), false, false); }
            }
            line.Freeze();
            dc.DrawGeometry(fill ? new SolidColorBrush(Color.FromArgb(52, 88, 156, 232)) : null, new Pen(color, thickness), line);
        }
        if (Kind == "Wave")
        {
            double mid = ActualHeight / 2;
            for (int i = 0; i < 20; i++) dc.DrawLine(grid, new(i * ActualWidth / 20, 0), new(i * ActualWidth / 20, ActualHeight));
            dc.DrawLine(grid, new(0, mid), new(ActualWidth, mid));
            float[] wave = vm.Analyzer.Wave;
            Path(wave.Length - 1, i => new(i * ActualWidth / (wave.Length - 1), mid - wave[i] * mid), Aqua, 1.35);
            return;
        }
        for (int i = -Range; i <= Range; i += Range / 2)
        {
            dc.DrawLine(grid, new(35, Y(i)), new(W + 35, Y(i))); Label(i.ToString(), 4, Y(i) - 7);
        }
        double[] ticks = ActualWidth < 500 ? [20, 100, 500, 2000, 10000, 20000] : [20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000];
        foreach (double hz in ticks)
        {
            dc.DrawLine(grid, new(X(hz), 12), new(X(hz), H + 12));
            Label(hz < 1000 ? hz.ToString() : $"{hz / 1000}k", X(hz) - 9, H + 17);
        }
        var p = Preview ?? vm.P;
        const int steps = 340;
        double F(int i) => 20 * Math.Pow(1000, (double)i / steps);
        static double Level(Complex x) => 20 * Math.Log10(x.Magnitude + 1e-10);
        void Curve(Band[] filters, Brush color, double sign = 1, double mix = 1)
        {
            var coefficients = filters.Select(x => Biquad.Create(x, p.Rate)).ToArray();
            Path(steps, i =>
            {
                double f = F(i);
                Complex transfer = 1;
                foreach (var c in coefficients) transfer *= c.Response(f, p.Rate);
                return new(X(f), Y(sign * Level(1 - mix + mix * transfer)));
            }, color, 1.9);
        }
        if (Kind == "Voice")
        {
            var eq = p.Eq.Select(b => Biquad.Create(b, p.Rate)).ToArray();
            var mic = Curves.Chain(p.Model).Select(b => Biquad.Create(b, p.Rate)).ToArray();
            double mix = p.Bypassed.Contains(Stage.Modeling) ? 0 : p.Model.Mix / 100;
            Path(steps, i =>
            {
                double f = F(i);
                Complex transfer = 1;
                foreach (var filter in mic) transfer *= filter.Response(f, p.Rate);
                transfer = 1 - mix + mix * transfer;
                if (!p.Bypassed.Contains(Stage.Equalizer))
                    foreach (var filter in eq) transfer *= filter.Response(f, p.Rate);
                return new(X(f), Y(Level(transfer)));
            }, Aqua, 2, true);
            return;
        }
        if (Kind == "Eq")
        {
            var spec = vm.Analyzer.Spectrum;
            Path(steps, i =>
            {
                double f = F(i);
                int bin = Math.Clamp((int)Math.Round(f * spec.Length * 2 / p.Rate), 0, spec.Length - 1);
                return new(X(f), Y(24 + spec[bin] / 2));
            }, Sky, 1, true);
            Curve(p.Eq, Aqua);
        }
        else
        {
            Curve(Curves.Compensation(p.Model.Source), Sky, -1);
            Curve(Curves.Studio(p.Model), Lilac);
            Curve(Curves.Chain(p.Model), Aqua, 1, p.Model.Mix / 100);
        }
        foreach (var b in Bands(vm))
            dc.DrawEllipse((Brush)FindResource("Card"), new Pen(Aqua, 2), new(X(b.Current.Hz), Y(b.Current.Gain)), 5, 5);
        if (cursor is Point c)
        {
            dc.DrawLine(new Pen(Text, 0.6), new(c.X, 12), new(c.X, H + 12));
            Label($"{Hz(c.X):F0} Hz   {Db(c.Y):+0.0;-0.0;0} dB", Math.Max(35, Math.Min(c.X + 7, W - 102)), 16);
        }
    }
}
