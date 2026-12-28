using NAudio.Dsp;

namespace Core.Audio.DSP;

internal sealed class SpectralReducer
{
    const int N = 256, Hop = N / 2;
    readonly float[] history = new float[N], tail = new float[Hop], ready = new float[Hop], noise = new float[Hop + 1];
    readonly float[] room = new float[Hop + 1];
    readonly Complex[] fft = new Complex[N];
    readonly float[] window = Enumerable.Range(0, N).Select(i => MathF.Sin(MathF.PI * (i + 0.5f) / N)).ToArray();
    int cursor, quietFrames;

    public void Process(Span<float> block, float amount, float quietPeak)
    {
        // Above 90%, allow up to 3 dB of fluctuation around the room power measured in pauses.
        float roomMargin = 1 + 10 * Math.Max(0, amount - 0.9f);
        for (int i = 0; i < block.Length; i++)
        {
            history[Hop + cursor] = block[i];
            block[i] = ready[cursor++];
            if (cursor != Hop) continue;
            cursor = 0;
            bool quiet = quietPeak > 0;
            for (int j = 0; j < N; j++)
            {
                quiet &= MathF.Abs(history[j]) < quietPeak;
                fft[j] = new Complex { X = history[j] * window[j] };
            }
            // Wait about 40 ms below the gate so brief dips between syllables don't train the room estimate.
            const int pauseFrames = 16;
            quietFrames = quiet ? Math.Min(quietFrames + 1, pauseFrames) : 0;
            FastFourierTransform.FFT(true, 8, fft);
            for (int j = 0; j <= Hop; j++)
            {
                float power = fft[j].X * fft[j].X + fft[j].Y * fft[j].Y;
                ref float floor = ref noise[j];
                if (floor == 0) floor = Math.Min(power, 1e-7f);
                floor += (power - floor) * (power < floor ? 0.12f : power < floor * 4 ? 0.012f : 0.00005f);
                if (quietFrames == pauseFrames) room[j] += (power - room[j]) * 0.045f;
                else if (quietPeak == 0) room[j] = 0;
                else room[j] *= 0.9999f;
                float estimate = Math.Max(floor, room[j] * roomMargin);
                float gain = 1 - amount * Math.Min(0.96f, 1.8f * estimate / (power + 1e-15f));
                fft[j].X *= gain; fft[j].Y *= gain;
                if (j > 0 && j < Hop) fft[N - j] = new Complex { X = fft[j].X, Y = -fft[j].Y };
            }
            FastFourierTransform.FFT(false, 8, fft);
            for (int j = 0; j < Hop; j++)
            {
                ready[j] = fft[j].X * window[j] + tail[j];
                tail[j] = fft[Hop + j].X * window[Hop + j];
                history[j] = history[Hop + j];
            }
        }
    }
}
