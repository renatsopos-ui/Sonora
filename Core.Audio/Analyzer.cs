using NAudio.Dsp;

namespace Core.Audio;

public sealed class Analyzer
{
    const int Size = 2048;
    readonly float[] ring = new float[Size * 4];
    readonly Complex[] fft = new Complex[Size];
    int written, last = -1;
    public float[] Wave { get; } = new float[Size];
    public float[] Spectrum { get; } = new float[Size / 2];
    public void Push(ReadOnlySpan<float> samples)
    {
        int end = written;
        foreach (float x in samples) ring[end++ & (ring.Length - 1)] = x;
        Volatile.Write(ref written, end);
    }
    public void Snapshot()
    {
        int end = Volatile.Read(ref written);
        if (end == last) return;
        last = end;
        int start = end - Size;
        for (int i = 0; i < Size; i++)
        {
            float x = ring[(start + i) & (ring.Length - 1)];
            Wave[i] = x;
            fft[i] = new Complex { X = x * (float)FastFourierTransform.HannWindow(i, Size) };
        }
        FastFourierTransform.FFT(true, 11, fft);
        for (int i = 0; i < Spectrum.Length; i++)
            Spectrum[i] = Math.Max(-100, 20 * MathF.Log10(4 * MathF.Sqrt(fft[i].X * fft[i].X + fft[i].Y * fft[i].Y) + 1e-9f));
    }
}
