using Core.Audio;
using Core.Hardware;
using Color4 = HelixToolkit.Maths.Color4;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using System.Windows.Media;

namespace Core.Graphics;

public sealed class StudioScene : IDisposable
{
    readonly DefaultEffectsManager effects = new();
    public Viewport3DX View { get; } = new();
    List<PhongMaterial> lights = [];
    Microphone mic;
    readonly int modelStart;
    readonly Dictionary<Microphone, GlbMicrophone> models = [];
    readonly AmbientLight3D ambient = new();
    readonly DirectionalLight3D key = new();
    readonly DirectionalLight3D fill = new() { Direction = new(-3, -0.5, -1) };
    readonly DirectionalLight3D rim = new();
    readonly PostEffectBloom bloom = new()
    {
        ThresholdColor = Color.FromRgb(188, 188, 188),
        NumberOfBlurPass = 2,
        BloomCombineIntensity = 0.55
    };
    GlbMicrophone? activeModel;
    public StudioScene(Microphone type)
    {
        try
        {
            View.BelongsToParentWindow = false;
            View.BackgroundColor = Color.FromRgb(22, 26, 32);
            View.EffectsManager = effects;
            View.ShowCoordinateSystem = false;
            View.ShowViewCube = false;
            View.IsShadowMappingEnabled = true;
            View.Camera = InitialCamera();
            View.Items.Add(ambient);
            View.Items.Add(key);
            View.Items.Add(fill);
            View.Items.Add(rim);
            View.Items.Add(new ShadowMap3D { Distance = 10, OrthoWidth = 7, Intensity = 0.42, Bias = 0.002 });
            View.Items.Add(bloom);
            modelStart = View.Items.Count;
            Select(type);
        }
        catch { Dispose(); throw; }
    }

    static PerspectiveCamera InitialCamera() => new()
    {
        Position = new(3.2, 1.35, 7.8),
        LookDirection = new(-3.2, -1.35, -7.8),
        UpDirection = new(0, 1, 0),
        FieldOfView = 36,
        NearPlaneDistance = 0.1,
        FarPlaneDistance = 80
    };

    public Action ResetCamera()
    {
        var old = View.Camera;
        View.StopSpin();
        View.Camera = InitialCamera();
        return () => { View.StopSpin(); View.Camera = old; };
    }

    public void Select(Microphone type)
    {
        if (type == mic && (activeModel != null || lights.Count > 0)) return;
        GlbMicrophone? next = null;
        if (type is (Microphone.FifineAM8 or Microphone.QuadCast2) && !models.TryGetValue(type, out next))
            models[type] = next = new GlbMicrophone(type);
        // Keep the D3D device, render host and shader cache alive while switching microphones.
        while (View.Items.Count > modelStart)
        {
            var old = View.Items[View.Items.Count - 1];
            View.Items.RemoveAt(View.Items.Count - 1);
            old.Dispose();
        }
        mic = type;
        activeModel = next;
        SetLighting(next != null);
        lights.Clear();
        if (activeModel != null) activeModel.Attach(View);
        else lights = new MicrophoneMeshBuilder().Build(type, View);
        Update(Lighting.Static, false, 0, []);
    }

    void SetLighting(bool imported)
    {
        bloom.IsRendering = !imported;
        View.FXAALevel = imported ? FXAALevel.High : FXAALevel.None;
        if (imported)
        {
            ambient.Color = Color.FromRgb(35, 38, 44);
            key.Direction = new(3.2, -2.1, -2.7);
            key.Color = Color.FromRgb(138, 146, 156);
            fill.Color = Color.FromRgb(92, 111, 130);
            rim.Direction = new(-2.2, -1.35, 2.4);
            rim.Color = Color.FromRgb(76, 126, 124);
        }
        else
        {
            ambient.Color = Color.FromRgb(75, 84, 95);
            key.Direction = new(2, -3, -3);
            key.Color = Color.FromRgb(185, 191, 202);
            fill.Color = Color.FromRgb(91, 129, 161);
            rim.Direction = new(1, -1, 2);
            rim.Color = Color.FromRgb(81, 172, 140);
        }
    }

    public void Update(Lighting mode, bool mute, float peak, float[] spectrum)
    {
        float t = Environment.TickCount64 % 8000 / 8000f;
        activeModel?.Update(mode, mute, peak, spectrum, t);
        for (int i = 0; i < lights.Count; i++)
        {
            float pos = (i + 0.5f) / lights.Count;
            float intensity = mode switch
            {
                Lighting.VU => peak * 2 > pos ? 1 : 0.035f,
                Lighting.Spectrum when spectrum.Length > 0 => Math.Clamp((spectrum[(int)Math.Pow(spectrum.Length - 1, pos)] + 80) / 65, 0.06f, 1),
                _ => 0.9f
            };
            if (mic == Microphone.QuadCast) intensity = 0.91f;
            if (mute) intensity = 0;
            float phase = (mode == Lighting.Static ? 0.46f : t + pos * 0.52f) * MathF.Tau;
            float C(float offset) => intensity * (0.5f + 0.5f * MathF.Cos(phase + offset));
            var color = mic == Microphone.QuadCast ? new Color4(intensity, 0.008f, 0.018f, 1) :
                new Color4(C(0), C(-2.0944f), C(2.0944f), 1);
            lights[i].EmissiveColor = color;
        }
    }

    public void Dispose()
    {
        activeModel = null;
        models.Clear();
        View.Dispose();
        effects.Dispose();
    }
}
