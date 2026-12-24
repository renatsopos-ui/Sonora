namespace Core.Audio.DSP.MicEmulation;

public sealed record VoicePreset(Target Microphone, string Name, string Character, string Description)
{
    public static IReadOnlyList<VoicePreset> Catalog { get; } = Array.AsReadOnly<VoicePreset>([
        new(Target.U87Ai, "Neumann U87 Ai", "Ровный и детальный",
            "Чуть меньше низкой середины и больше ясности в согласных. Для озвучки и разговорной речи."),
        new(Target.SM7B, "Shure SM7B", "Тёплый и плотный",
            "Близкий голос с плотным низом и мягкими высокими частотами. Для подкастов и стримов."),
        new(Target.C800G, "Sony C-800G", "Светлый и воздушный",
            "Открытый верх и лёгкое смягчение свистящих звуков. Для вокала и выразительной речи."),
        new(Target.PodMic, "RØDE PodMic", "Чёткий и собранный",
            "Разборчивая середина и плотная компрессия. Помогает голосу выделиться на фоне игры."),
        new(Target.Neutral, "Очень громкий", "Без эмуляции",
            "Сильное усиление и плотная компрессия без окраски микрофона. Тихие звуки комнаты тоже станут громче.")
    ]);

    public bool OnlyLoud => Microphone == Target.Neutral;

    public Profile Build(Profile current, bool loud)
    {
        loud |= OnlyLoud;
        var p = new Profile
        {
            Rate = current.Rate, Exclusive = current.Exclusive, Lights = current.Lights, Plugins = current.Plugins,
            Model = new() { Source = current.Model.Source, Target = Microphone, Mix = 90 },
            // Feed modeling at the original level so high preamp gain does not saturate the mic model.
            Order = [Stage.Hum, Stage.Denoise, Stage.Gate, Stage.Modeling, Stage.Equalizer,
                     Stage.Preamp, Stage.DeEsser, Stage.Compressor, Stage.Vst],
            Bypassed = [Stage.Hum, Stage.Denoise, Stage.Gate, Stage.Vst],
            Reduction = 0, Ceiling = -1
        };
        switch (Microphone)
        {
            case Target.U87Ai:
                p.Gain = 11; p.Makeup = 4; p.Threshold = -20; p.Ratio = 2.5;
                p.Model.Distance = 17; p.Attack = 10; p.Release = 125;
                p.Eq[2] = new(Filter.Bell, 260, 1.1, -1.6);
                p.Eq[6] = new(Filter.Bell, 2400, 0.9, 1.2);
                p.Eq[8] = new(Filter.HighShelf, 10500, 0.71, 0.8);
                break;
            case Target.SM7B:
                p.Gain = 13; p.Makeup = 5; p.Threshold = -19; p.Ratio = 3.5;
                p.Model.Distance = 12; p.Attack = 6; p.Release = 135;
                p.Eq[1] = new(Filter.LowShelf, 95, 0.71, -1.3);
                p.Eq[3] = new(Filter.Bell, 310, 1.2, -1.8);
                p.Eq[6] = new(Filter.Bell, 2200, 1, 1.6);
                break;
            case Target.C800G:
                p.Gain = 10; p.Makeup = 4; p.Threshold = -21; p.Ratio = 2.8;
                p.Model.Distance = 18; p.Attack = 12; p.Release = 145;
                p.DeEss = 8; p.Sibilance = -26;
                p.Eq[2] = new(Filter.Bell, 180, 0.8, -1.2);
                p.Eq[5] = new(Filter.Bell, 1400, 1, 0.9);
                p.Eq[8] = new(Filter.Bell, 8500, 1.5, -1.5);
                break;
            case Target.PodMic:
                p.Gain = 12; p.Makeup = 6; p.Threshold = -17; p.Ratio = 4;
                p.Model.Distance = 10; p.Attack = 4; p.Release = 95;
                p.Eq[2] = new(Filter.Bell, 160, 1, 1.6);
                p.Eq[4] = new(Filter.Bell, 550, 1.1, -1.2);
                p.Eq[7] = new(Filter.Bell, 4200, 1.3, -1.6);
                break;
            case Target.Neutral:
                p.Model.Mix = 0;
                p.Bypassed.UnionWith([Stage.Modeling, Stage.Equalizer, Stage.DeEsser]);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(Microphone));
        }
        if (loud)
        {
            p.Gain = 30; p.Boost = 180; p.Makeup = 11;
            p.Threshold = -17; p.Ratio = 6; p.Attack = 2; p.Release = 90; p.Knee = 5;
            if (!OnlyLoud) p.Sibilance = -12;
        }
        return p;
    }

    public static bool SameSound(Profile a, Profile b) =>
        a.Eq.SequenceEqual(b.Eq) && a.Order.SequenceEqual(b.Order) && a.Bypassed.SetEquals(b.Bypassed)
        && a.Model.Custom.SequenceEqual(b.Model.Custom) && a.Model with { Custom = b.Model.Custom } == b.Model
        && a with { Eq = b.Eq, Order = b.Order, Bypassed = b.Bypassed, Model = b.Model,
            Plugins = b.Plugins, Rate = b.Rate, Exclusive = b.Exclusive, Lights = b.Lights } == b;
}
