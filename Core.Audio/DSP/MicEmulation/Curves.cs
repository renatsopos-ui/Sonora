using System.Numerics;

namespace Core.Audio.DSP.MicEmulation;

public static class Curves
{
    static Band Bell(double hz, double gain, double q = 1) => new(Filter.Bell, hz, q, gain);
    static Band Low(double hz, double gain) => new(Filter.LowShelf, hz, 0.707, gain);
    static Band Air(double hz, double gain) => new(Filter.HighShelf, hz, 0.707, gain);
    static Band Cut(double hz) => new(Filter.HighPass, hz, 0.707, 0);
    public static Band[] Compensation(Source source) => source switch
    {
        Source.FifineAM8 => [Low(80, 3.8), Bell(4100, -2.4), Air(12000, 3)],
        Source.QuadCast => [Bell(135, -3, 0.85), Bell(6900, -2.8, 1.8)],
        Source.QuadCast2 => [Bell(150, -2.5), Bell(7400, -2.2, 2)],
        _ => []
    };
    public static Band[] Studio(Model m)
    {
        if (m.Custom.Length > 0) return m.Custom;
        List<Band> bands = m.Target switch
        {
            Target.SM7B => [Cut(42), Low(82,-0.6), Bell(155,2.5), Bell(260,0.3,1.6), Bell(420,-2,1.3),
                Bell(720,-0.4), Bell(1100,0.3), Bell(1900,-0.5), Bell(3900,m.Flat?0:3),
                Bell(6400,-0.5,2), Bell(8800,0.5,2), Air(10700,-3.3)],
            Target.PodMic => [Cut(80), Bell(150,-1.5),Bell(260,0.6),Bell(450,-1),Bell(820,-0.4),Bell(1200,0.5),
                Bell(1800,0.4),Bell(3500,4.5,0.85),Bell(5600,0.7),Bell(7500,-2.8,2.5),Bell(9900,0.5),Air(13700,-2)],
            Target.U87Ai => [Cut(m.LowCut?90:28),Low(55,0.5),Bell(120,0.3),Bell(210,-0.3),Bell(370,-0.5),
                Bell(750,0.3),Bell(1250,-0.2),Bell(2600,0.5),Bell(5300,3.5),Bell(8100,-0.6,2),
                Air(11000,1.1),Bell(15300,0.6)],
            Target.C800G => [Cut(32), Bell(82,2),Bell(160,-0.3),Bell(310,-0.4),Bell(490,0.2),
                Bell(830,-0.2),Bell(1700,0.4),Bell(3200,0.6),Bell(5200,0.6),Bell(7400,-1.4,2),
                Air(10200,5),Bell(15500,0.4)],
            _ => []
        };
        if (m.Target == Target.SM7B && !m.Flat)
        {
            if (m.Rolloff) bands.Add(Low(240, -5));
            if (m.Presence) bands.Add(Bell(4200, 2));
        }
        return [.. bands];
    }
    public static Band[] Chain(Model m) => [.. Compensation(m.Source), .. Studio(m), Low(165, Math.Log2(15 / m.Distance) * 3)];
    public static Complex Response(IEnumerable<Band> bands, int rate, double hz) =>
        bands.Aggregate(Complex.One, (v, b) => v * Biquad.Create(b, rate).Response(hz, rate));

    public static double Saturate(double x, Target t)
    {
        if (t == Target.Neutral) return x;
        double drive = t switch { Target.C800G => 1.35, Target.SM7B => 1.1, Target.PodMic => 0.8, _ => 0.48 };
        double bias = t == Target.C800G ? 0.21 : 0.065;
        return (Math.Tanh(x * drive + bias) - Math.Tanh(bias)) / (drive * (1 - Math.Pow(Math.Tanh(bias), 2)));
    }
}
