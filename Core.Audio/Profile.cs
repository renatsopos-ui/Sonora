using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core.Audio;

public enum Stage { Preamp, Hum, Denoise, Gate, DeEsser, Equalizer, Modeling, Compressor, Vst }
public enum Filter { HighPass, LowShelf, Bell, HighShelf, LowPass }
public enum Source { Neutral, FifineAM8, QuadCast, QuadCast2 }
public enum Target { Neutral, SM7B, PodMic, U87Ai, C800G, Soyuz017Tube }
public enum Lighting { Static, Rainbow, Spectrum, VU }

public sealed record Band(Filter Type, double Hz, double Q, double Gain);
public sealed record PluginState(string File, string Id, bool Enabled, byte[] State);
public sealed record Model
{
    public Source Source { get; set; }
    public Target Target { get; set; } = Target.SM7B;
    public double Distance { get; set; } = 15;
    public double Mix { get; set; } = 80;
    public bool Rolloff { get; set; }
    public bool Presence { get; set; }
    public bool Flat { get; set; }
    public bool LowCut { get; set; }
    public Band[] Custom { get; set; } = [];
}

public sealed record Profile
{
    public int Version { get; init; } = 1;
    public int Rate { get; set; } = 48000;
    public bool Exclusive { get; set; }
    public Stage[] Order { get; set; } = Enum.GetValues<Stage>();
    public HashSet<Stage> Bypassed { get; set; } = [Stage.Denoise, Stage.Modeling, Stage.Hum];
    public double Gain { get; set; }
    public double Boost { get; set; } = 100;
    public double Reduction { get; set; } = 65;
    public int Hum { get; set; } = 50;
    public double Gate { get; set; } = -55;
    public double GateAttack { get; set; } = 3;
    public double Hold { get; set; } = 100;
    public double GateRelease { get; set; } = 160;
    public double Sibilance { get; set; } = -24;
    public double DeEss { get; set; } = 6;
    public double Threshold { get; set; } = -18;
    public double Ratio { get; set; } = 3;
    public double Attack { get; set; } = 8;
    public double Release { get; set; } = 110;
    public double Knee { get; set; } = 6;
    public double Makeup { get; set; } = 2;
    public double Ceiling { get; set; } = -1;
    public Lighting Lights { get; set; } = Lighting.Rainbow;
    public Model Model { get; set; } = new();
    public Band[] Eq { get; set; } = new double[] { 40, 80, 160, 320, 640, 1250, 2500, 5000, 10000, 16000 }
        .Select(f => new Band(Filter.Bell, f, 1, 0)).ToArray();
    public List<PluginState> Plugins { get; set; } = [];

    public void Validate()
    {
        static void Bound(double n, double lo, double hi)
        {
            if (!double.IsFinite(n) || n < lo || n > hi) throw new InvalidDataException($"Значение вне диапазона {lo}…{hi}");
        }
        if (Version != 1 || Rate is not (44100 or 48000) || Hum is not (50 or 60)
            || Order is null || !Order.Order().SequenceEqual(Enum.GetValues<Stage>())
            || Bypassed is null || Bypassed.Any(x => !Enum.IsDefined(x))
            || Eq is not { Length: 10 } || Model?.Custom is not { Length: <= 16 }
            || !Enum.IsDefined(Model.Source) || !Enum.IsDefined(Model.Target) || !Enum.IsDefined(Lights)
            || Plugins is null || Plugins.Any(p => p is null || string.IsNullOrWhiteSpace(p.File)
                || p.File != Path.GetFileName(p.File) || p.File.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || p.Id is null || p.State is not { Length: <= 16777216 }))
            throw new InvalidDataException("Некорректная структура профиля");
        foreach (var b in Eq.Concat(Model.Custom))
        {
            if (b is null || !Enum.IsDefined(b.Type)) throw new InvalidDataException("Некорректный фильтр");
            Bound(b.Hz, 20, 20000); Bound(b.Q, 0.1, 18); Bound(b.Gain, -24, 24);
        }
        Bound(Gain, -36, 36); Bound(Boost, 0, 200); Bound(Reduction, 0, 100);
        Bound(Gate, -90, 0); Bound(GateAttack, 0.1, 100); Bound(Hold, 0, 1000); Bound(GateRelease, 1, 2000);
        Bound(Sibilance, -60, 0); Bound(DeEss, 0, 24);
        Bound(Threshold, -60, 0); Bound(Ratio, 1, 30); Bound(Attack, 0.1, 200);
        Bound(Release, 1, 2000); Bound(Knee, 0, 24); Bound(Makeup, -12, 24); Bound(Ceiling, -12, 0);
        Bound(Model.Distance, 5, 30); Bound(Model.Mix, 0, 100);
    }
}

public static class Presets
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        MaxDepth = 16,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public static Profile Read(string file)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length is 0 or > 67108864) throw new InvalidDataException("Допустимый размер файла до 64 МБ");
        var profile = JsonSerializer.Deserialize<Profile>(stream, Options) ?? throw new InvalidDataException();
        profile.Validate();
        return profile;
    }

    public static void Write(string file, Profile profile)
    {
        profile.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, profile, Options);
                if (stream.Length > 67108864) throw new InvalidDataException("Профиль больше 64 МБ");
                stream.Flush(true);
            }
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}

public interface IEffects
{
    void Process(Span<float> block);
}
