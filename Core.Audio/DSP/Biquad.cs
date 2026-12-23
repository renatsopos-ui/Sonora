using System.Numerics;

namespace Core.Audio.DSP;

public readonly record struct Biquad(double B0, double B1, double B2, double A1, double A2)
{
    public static Biquad Create(Band band, int rate, bool notch = false)
    {
        double w = 2 * Math.PI * band.Hz / rate, c = Math.Cos(w), a = Math.Sin(w) / (2 * band.Q);
        double g = Math.Pow(10, band.Gain / 40), u = g + 1, v = g - 1, s = 2 * Math.Sqrt(g) * a;
        static Biquad Norm(double b0, double b1, double b2, double a0, double a1, double a2) =>
            new(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
        if (notch) return Norm(1, -2 * c, 1, 1 + a, -2 * c, 1 - a);
        return band.Type switch
        {
            Filter.HighPass => Norm((1 + c) / 2, -1 - c, (1 + c) / 2, 1 + a, -2 * c, 1 - a),
            Filter.LowPass => Norm((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a),
            Filter.LowShelf => Norm(g * (u - v * c + s), 2 * g * (v - u * c), g * (u - v * c - s), u + v * c + s, -2 * (v + u * c), u + v * c - s),
            Filter.HighShelf => Norm(g * (u + v * c + s), -2 * g * (v + u * c), g * (u + v * c - s), u - v * c + s, 2 * (v - u * c), u - v * c - s),
            _ => Norm(1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g)
        };
    }

    public Complex Response(double hz, int rate)
    {
        var z = Complex.FromPolarCoordinates(1, -2 * Math.PI * hz / rate);
        return (B0 + z * (B1 + z * B2)) / (1 + z * (A1 + z * A2));
    }
}

internal struct FilterState
{
    private double z1, z2;
    public double Tick(in Biquad b, double x)
    {
        double y = b.B0 * x + z1;
        z1 = b.B1 * x - b.A1 * y + z2;
        z2 = b.B2 * x - b.A2 * y;
        return y;
    }
}
