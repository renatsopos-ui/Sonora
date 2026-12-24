namespace Core.Audio.DSP.MicEmulation;

public sealed record VoicePreset(Target Microphone, string Name, string Character, string Description,
    Source? TunedFor = null)
{
    public static IReadOnlyList<VoicePreset> Catalog { get; } = Array.AsReadOnly<VoicePreset>([
        new(Target.Soyuz017Tube, "Союз 017 · AM8", "Для FIFINE AM8",
            "Тёплый голос с ясными согласными и мягким верхом в стиле «Союз 017 Лампа». Говорите в торец AM8 с 8–12 см, чуть под углом.",
            Source.FifineAM8),
        new(Target.Soyuz017Tube, "Союз 017 · QuadCast 2", "Для HyperX QuadCast 2",
            "Плотная середина и мягкие свистящие в стиле «Союз 017 Лампа». Выберите кардиоиду и говорите в лицевую сторону QuadCast 2 с 15–20 см.",
            Source.QuadCast2),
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
            Model = new() { Source = TunedFor ?? current.Model.Source, Target = Microphone, Mix = 90 },
            // Feed modeling at the original level so high preamp gain does not saturate the mic model.
            Order = [Stage.Hum, Stage.Denoise, Stage.Gate, Stage.Modeling, Stage.Equalizer,
                     Stage.Preamp, Stage.DeEsser, Stage.Compressor, Stage.Vst],
            Bypassed = [Stage.Hum, Stage.Denoise, Stage.Gate, Stage.Vst],
            Reduction = 0, Ceiling = -1
        };
        switch (Microphone)
        {
            case Target.Soyuz017Tube:
                p.Model.Mix = 100;
                p.Knee = 8;
                switch (TunedFor)
                {
                    case Source.FifineAM8:
                        p.Model.Distance = 10;
                        p.Gain = 12; p.Makeup = 4; p.Threshold = -19; p.Ratio = 2.6;
                        p.Attack = 12; p.Release = 135; p.Sibilance = -23; p.DeEss = 5;
                        p.Eq[0] = new(Filter.HighPass, 65, 0.707, 0);
                        p.Eq[1] = new(Filter.LowShelf, 115, 0.707, -2.4);
                        p.Eq[3] = new(Filter.Bell, 290, 1.05, -1.6);
                        p.Eq[6] = new(Filter.Bell, 2350, 0.95, 1.4);
                        p.Eq[7] = new(Filter.Bell, 4650, 1.25, 0.9);
                        p.Eq[8] = new(Filter.HighShelf, 12000, 0.707, -1.6);
                        break;
                    case Source.QuadCast2:
                        p.Model.Distance = 17;
                        p.Gain = 7; p.Makeup = 4; p.Threshold = -20; p.Ratio = 2.3;
                        p.Attack = 9; p.Release = 115; p.Sibilance = -25; p.DeEss = 7;
                        p.Eq[0] = new(Filter.HighPass, 72, 0.707, 0);
                        p.Eq[2] = new(Filter.Bell, 145, 0.85, 2.6);
                        p.Eq[3] = new(Filter.Bell, 365, 1.1, -1.2);
                        p.Eq[7] = new(Filter.Bell, 4550, 1.35, -1.1);
                        p.Eq[8] = new(Filter.HighShelf, 12500, 0.707, 0.5);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(TunedFor));
                }
                break;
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
