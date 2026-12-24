using Core.Audio;
using Core.Hardware;

namespace UI.WPF.ViewModels;

internal enum Section { Studio, Equalizer, Dynamics, Plugins, Modeling, Presets, Settings }

internal static class SectionDefaults
{
    internal static Source InputSource(Microphone? microphone) => microphone switch
    {
        Microphone.FifineAM8 => Source.FifineAM8,
        Microphone.QuadCast => Source.QuadCast,
        Microphone.QuadCast2 => Source.QuadCast2,
        _ => Source.Neutral
    };

    internal static Profile ForInput(Microphone? microphone) => new()
    {
        Model = new() { Source = InputSource(microphone) }
    };

    internal static Profile Reset(Profile current, Section section, Microphone? microphone)
    {
        var defaults = ForInput(microphone);
        var bypassed = new HashSet<Stage>(current.Bypassed);
        void ResetSwitch(Stage stage)
        {
            if (defaults.Bypassed.Contains(stage)) bypassed.Add(stage);
            else bypassed.Remove(stage);
        }

        // Replace only the arrays and objects owned by this section. The old profile stays available for undo.
        var next = current with { Bypassed = bypassed };
        switch (section)
        {
            case Section.Studio:
                ResetSwitch(Stage.Preamp);
                return next with { Gain = defaults.Gain, Boost = defaults.Boost, Ceiling = defaults.Ceiling };
            case Section.Equalizer:
                ResetSwitch(Stage.Equalizer);
                return next with { Eq = defaults.Eq };
            case Section.Dynamics:
                ResetSwitch(Stage.Hum);
                ResetSwitch(Stage.Denoise);
                ResetSwitch(Stage.Gate);
                ResetSwitch(Stage.DeEsser);
                ResetSwitch(Stage.Compressor);
                return next with
                {
                    Hum = defaults.Hum, Reduction = defaults.Reduction,
                    Sibilance = defaults.Sibilance, DeEss = defaults.DeEss,
                    Gate = defaults.Gate, GateAttack = defaults.GateAttack,
                    Hold = defaults.Hold, GateRelease = defaults.GateRelease,
                    Threshold = defaults.Threshold, Ratio = defaults.Ratio, Attack = defaults.Attack,
                    Release = defaults.Release, Knee = defaults.Knee, Makeup = defaults.Makeup
                };
            case Section.Plugins:
                ResetSwitch(Stage.Vst);
                return next with { Plugins = defaults.Plugins };
            case Section.Modeling:
                ResetSwitch(Stage.Modeling);
                return next with { Model = defaults.Model };
            case Section.Settings:
                return next with { Rate = defaults.Rate, Exclusive = defaults.Exclusive, Lights = defaults.Lights };
            default:
                throw new ArgumentOutOfRangeException(nameof(section));
        }
    }
}
