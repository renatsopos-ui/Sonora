using Core.Audio.DSP.MicEmulation;
using System.Numerics;

namespace Core.Audio.DSP;

public sealed class Processor
{
    sealed class Plan
    {
        public readonly Profile P;
        public readonly Stage[] Active;
        public readonly Biquad[] Eq, Mic, Hum;
        public readonly Biquad Ess;
        public readonly double GateOpen, GateClose, CompOpen, CompClose, Level, DeEssThreshold, PeakRelease;
        public readonly float Gain, Limit, QuietPeak;
        public Plan(Profile p)
        {
            p.Validate();
            P = p with { Model = p.Model with { } };
            Active = p.Order.Where(x => !p.Bypassed.Contains(x)).ToArray();
            Eq = p.Eq.Select(b => Biquad.Create(b, p.Rate)).ToArray();
            Mic = Curves.Chain(p.Model).Select(b => Biquad.Create(b, p.Rate)).ToArray();
            Hum = Enumerable.Range(1, 3).Select(i => Biquad.Create(new(Filter.Bell, p.Hum * i, 14, 0), p.Rate, true)).ToArray();
            Ess = Biquad.Create(new(Filter.HighPass, 5200, 0.707, 0), p.Rate);
            double Smooth(double ms) => 1 - Math.Exp(-1000 / (ms * p.Rate));
            Gain = (float)(Linear(p.Gain) * p.Boost / 100);
            Limit = (float)Linear(p.Ceiling);
            GateOpen = Smooth(p.GateAttack); GateClose = Smooth(p.GateRelease); Level = Linear(p.Gate);
            // Only adjacent stages share the same signal level for estimating room noise.
            int nr = Array.IndexOf(Active, Stage.Denoise);
            if (nr >= 0 && nr + 1 < Active.Length && Active[nr + 1] == Stage.Gate)
                QuietPeak = Math.Min(0.02f, (float)Level * 0.85f);
            CompOpen = Smooth(p.Attack); CompClose = Smooth(p.Release);
            DeEssThreshold = Linear(p.Sibilance); PeakRelease = Smooth(60);
        }
    }

    Plan plan;
    readonly FilterState[] eq = new FilterState[10], hum = new FilterState[3], mic = new FilterState[24];
    FilterState ess;
    readonly SpectralReducer noise = new();
    readonly IEffects? effects;
    double gate, envelope, sibilant, reduction, limiter = 1;
    int hold;
    public Processor(Profile p, IEffects? effects = null) { plan = new(p); this.effects = effects; }
    public void Update(Profile p) => Volatile.Write(ref plan, new Plan(p));
    static double Linear(double db) => Math.Pow(10, db / 20);
    public float CompressionDb => (float)reduction;
    public float Peak { get; private set; }

    static double Cascade(double x, Biquad[] coefficients, FilterState[] states)
    {
        for (int j = 0; j < coefficients.Length; j++) x = states[j].Tick(in coefficients[j], x);
        return x;
    }
    static void Multiply(Span<float> block, float gain)
    {
        int i = 0;
        var factor = new Vector<float>(gain);
        for (; i <= block.Length - Vector<float>.Count; i += Vector<float>.Count)
            (new Vector<float>(block[i..]) * factor).CopyTo(block[i..]);
        for (; i < block.Length; i++) block[i] *= gain;
    }
    public void Process(Span<float> samples)
    {
        var c = Volatile.Read(ref plan);
        var p = c.P;
        Sanitize(samples);
        foreach (var stage in c.Active)
        {
            switch (stage)
            {
                case Stage.Preamp: Multiply(samples, c.Gain); break;
                case Stage.Denoise: noise.Process(samples, (float)p.Reduction / 100, c.QuietPeak); break;
                case Stage.Vst: effects?.Process(samples); Sanitize(samples); break;
                case Stage.Gate:
                    foreach (ref var x in samples)
                    {
                        if (Math.Abs(x) >= c.Level) hold = (int)(p.Rate * p.Hold / 1000) + 1;
                        gate += hold > 0 ? (1 - gate) * c.GateOpen : -gate * c.GateClose;
                        if (hold > 0) hold--;
                        x *= (float)gate;
                    }
                    break;
                case Stage.Hum:
                    foreach (ref var x in samples) x = (float)Cascade(x, c.Hum, hum);
                    break;
                case Stage.Equalizer:
                    foreach (ref var x in samples) x = (float)Cascade(x, c.Eq, eq);
                    break;
                case Stage.DeEsser:
                    foreach (ref var x in samples)
                    {
                        double high = ess.Tick(c.Ess, x);
                        sibilant = Math.Max(Math.Abs(high), sibilant * (1 - c.PeakRelease));
                        double depth = Math.Min(p.DeEss, Math.Max(0, 20 * Math.Log10(sibilant / c.DeEssThreshold + 1e-12)));
                        x -= (float)(high * (1 - Linear(-depth)));
                    }
                    break;
                case Stage.Modeling:
                    foreach (ref var x in samples)
                    {
                        double wet = Curves.Saturate(Cascade(x, c.Mic, mic), p.Model.Target);
                        x += (float)((wet - x) * p.Model.Mix / 100);
                    }
                    break;
                case Stage.Compressor:
                    foreach (ref var x in samples)
                    {
                        envelope = Math.Max(Math.Abs(x), envelope * (1 - c.PeakRelease));
                        double over = 20 * Math.Log10(envelope + 1e-12) - p.Threshold;
                        double k = p.Knee;
                        double target = (1 - 1 / p.Ratio) * (over <= -k / 2 ? 0 : over >= k / 2 ? over :
                            (over + k / 2) * (over + k / 2) / (2 * k));
                        reduction += (target - reduction) * (target > reduction ? c.CompOpen : c.CompClose);
                        x *= (float)Linear(p.Makeup - reduction);
                    }
                    break;
            }
        }
        float peak = 0;
        foreach (ref var x in samples)
        {
            if (!float.IsFinite(x)) x = 0;
            double target = c.Limit / Math.Max(c.Limit, Math.Abs(x));
            limiter = Math.Min(target, limiter + (1 - limiter) * c.PeakRelease);
            x = Math.Clamp((float)(x * limiter), -c.Limit, c.Limit);
            peak = Math.Max(peak, Math.Abs(x));
        }
        Peak = peak;
    }

    static void Sanitize(Span<float> block)
    {
        foreach (ref var x in block) x = float.IsFinite(x) ? Math.Clamp(x, -64, 64) : 0;
    }
}
