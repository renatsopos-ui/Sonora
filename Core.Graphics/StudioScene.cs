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
    readonly PointLight3D under = new() { Position = new(0, -1.34, 0), Range = 1.6f, Attenuation = new(1, 1, 1) };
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
            View.Items.Add(new AmbientLight3D { Color = Color.FromRgb(75, 84, 95) });
            View.Items.Add(new DirectionalLight3D { Direction = new(2, -3, -3), Color = Color.FromRgb(185, 191, 202) });
            View.Items.Add(new DirectionalLight3D { Direction = new(-3, -0.5, -1), Color = Color.FromRgb(91, 129, 161) });
            View.Items.Add(new DirectionalLight3D { Direction = new(1, -1, 2), Color = Color.FromRgb(81, 172, 140) });
            View.Items.Add(new ShadowMap3D { Distance = 10, OrthoWidth = 7, Intensity = 0.42, Bias = 0.002 });
            View.Items.Add(under);
            View.Items.Add(new PostEffectBloom
            {
                ThresholdColor = Color.FromRgb(188, 188, 188),
                NumberOfBlurPass = 2,
                BloomCombineIntensity = 0.55
            });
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
        if (type == mic && lights.Count > 0) return;
        // Keep the D3D device, render host and shader cache alive while switching microphones.
        while (View.Items.Count > modelStart)
        {
            var old = View.Items[View.Items.Count - 1];
            View.Items.RemoveAt(View.Items.Count - 1);
            old.Dispose();
        }
        mic = type;
        under.Color = Colors.Black;
        lights = new MicrophoneMeshBuilder().Build(type, View);
        Update(Lighting.Static, false, 0, []);
    }

    public void Update(Lighting mode, bool mute, float peak, float[] spectrum)
    {
        float t = Environment.TickCount64 % 8000 / 8000f;
        for (int i = 0; i < lights.Count; i++)
        {
            float pos = (i + 0.5f) / lights.Count;
            float intensity = mode switch
            {
                Lighting.VU => peak * 2 > pos ? 1 : 0.035f,
                Lighting.Spectrum when spectrum.Length > 0 => Math.Clamp((spectrum[(int)Math.Pow(spectrum.Length - 1, pos)] + 80) / 65, 0.06f, 1),
                _ => 0.9f
            };
            if (mic == Microphone.FifineAM8) intensity = 0.35f + Math.Min(0.65f, peak * 2);
            if (mic == Microphone.QuadCast) intensity = 0.91f;
            if (mute) intensity = 0;
            float phase = (mode == Lighting.Static ? 0.46f : t + pos * 0.52f) * MathF.Tau;
            float C(float offset) => intensity * (0.5f + 0.5f * MathF.Cos(phase + offset));
            var color = mic == Microphone.QuadCast ? new Color4(intensity, 0.008f, 0.018f, 1) :
                new Color4(C(0), C(-2.0944f), C(2.0944f), 1);
            lights[i].EmissiveColor = color;
            if (mic == Microphone.FifineAM8) under.Color = Color.FromScRgb(1, color.Red, color.Green, color.Blue);
        }
    }

    public void Dispose()
    {
        View.Dispose();
        effects.Dispose();
    }
}
