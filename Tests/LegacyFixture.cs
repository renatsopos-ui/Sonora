using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Core.VST;

namespace Tests;

internal static unsafe class LegacyFixture
{
    // The test uses fixed offsets independently of the host's sequential struct.
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    struct Plugin
    {
        [FieldOffset(0)] public int Magic;
        [FieldOffset(8)] public delegate* unmanaged[Cdecl]<Plugin*, int, int, nint, nint, float, nint> Dispatch;
        [FieldOffset(24)] public delegate* unmanaged[Cdecl]<Plugin*, int, float, void> Set;
        [FieldOffset(32)] public delegate* unmanaged[Cdecl]<Plugin*, int, float> Get;
        [FieldOffset(44)] public int Parameters;
        [FieldOffset(48)] public int Inputs;
        [FieldOffset(52)] public int Outputs;
        [FieldOffset(56)] public int Flags;
        [FieldOffset(112)] public int Id;
        [FieldOffset(120)] public delegate* unmanaged[Cdecl]<Plugin*, float**, float**, int, void> Replace;
        [FieldOffset(184)] public float Gain;
    }

    static bool chunks, closed;
    static int hostVersion;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static Plugin* Create(nint host)
    {
        var callback = (delegate* unmanaged[Cdecl]<Plugin*, int, int, nint, nint, float, nint>)host;
        hostVersion = (int)callback(null, 1, 0, 0, 0, 0);
        var p = (Plugin*)NativeMemory.AllocZeroed((nuint)sizeof(Plugin));
        p->Magic = 0x56737450;
        p->Id = 0x47544553;
        p->Inputs = p->Outputs = 2;
        p->Flags = 16 | (chunks ? 32 : 0);
        p->Parameters = 1;
        p->Gain = 0.5f;
        p->Get = &Get;
        p->Set = &Set;
        p->Dispatch = &Dispatch;
        p->Replace = &Process;
        return p;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint Dispatch(Plugin* p, int op, int index, nint size, nint data, float opt)
    {
        switch (op)
        {
            case 1: NativeMemory.Free(p); closed = true; break;
            case 23: *(float**)data = &p->Gain; return sizeof(float);
            case 24 when size == sizeof(float): p->Gain = *(float*)data; break;
        }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Set(Plugin* p, int i, float value) => p->Gain = value;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static float Get(Plugin* p, int i) => p->Gain;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Process(Plugin* p, float** input, float** output, int frames)
    {
        for (int c = 0; c < 2; c++)
            for (int i = 0; i < frames; i++) output[c][i] = input[c][i] * p->Gain;
    }

    internal static Effect Attach(Core.Audio.Profile profile, EffectRack rack)
    {
        chunks = true;
        var effect = new LegacyEffect(profile.Rate, (nint)(delegate* unmanaged[Cdecl]<nint, Plugin*>)&Create);
        rack.Attach(profile, "Fixture.dll", effect);
        return effect;
    }

    public static bool RoundTrip(bool useChunks)
    {
        chunks = useChunks;
        closed = false;
        float[] samples = [1, -0.5f, 0];
        using (var effect = new LegacyEffect(48000, (nint)(delegate* unmanaged[Cdecl]<nint, Plugin*>)&Create))
        {
            var state = effect.Save();
            effect.Load(BitConverter.GetBytes(0.25f));
            effect.Process(samples);
            if (samples[0] != 0.25f || samples[1] != -0.125f) return false;
            effect.Load(state);
            effect.Process(samples);
        }
        return closed && hostVersion == 2400 && samples[0] == 0.125f && samples[1] == -0.0625f;
    }
}
