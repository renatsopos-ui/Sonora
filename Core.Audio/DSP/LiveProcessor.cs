namespace Core.Audio.DSP;

internal sealed class LiveProcessor
{
    readonly IEffects? effects;
    readonly int fadeInSamples;
    Processor requested;
    Processor current;
    int ramp;
    public float Peak { get; private set; }

    public LiveProcessor(Profile profile, IEffects? effects)
    {
        this.effects = effects;
        current = requested = new Processor(profile, effects);
        fadeInSamples = profile.Rate / 40;
        ramp = fadeInSamples;
    }

    public void Update(Profile profile, bool transition)
    {
        if (transition) Volatile.Write(ref requested, new Processor(profile, effects));
        else requested.Update(profile);
    }

    public void Process(Span<float> block)
    {
        if (block.IsEmpty) return;
        var next = Volatile.Read(ref requested);
        if (current == next && ramp == fadeInSamples)
        {
            current.Process(block);
            Peak = current.Peak;
            return;
        }

        // Separate the two chains at zero gain. No audio sample goes through the VST rack twice.
        float peak = 0;
        if (current != next)
        {
            int fadeOut = Math.Min(block.Length, fadeInSamples / 5);
            current.Process(block[..fadeOut]);
            float start = (float)ramp / fadeInSamples;
            for (int i = 0; i < fadeOut; i++)
            {
                block[i] *= start * (fadeOut - i - 1) / fadeOut;
                peak = Math.Max(peak, Math.Abs(block[i]));
            }
            block = block[fadeOut..];
            current = next;
            ramp = 0;
        }
        if (!block.IsEmpty)
        {
            current.Process(block);
            foreach (ref var sample in block)
            {
                if (ramp < fadeInSamples) sample *= (float)++ramp / fadeInSamples;
                peak = Math.Max(peak, Math.Abs(sample));
            }
        }
        Peak = peak;
    }
}
