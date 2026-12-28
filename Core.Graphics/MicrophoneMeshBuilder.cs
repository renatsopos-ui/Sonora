using System.Numerics;
using Core.Hardware;
using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.Maths;

namespace Core.Graphics;

public sealed class MicrophoneMeshBuilder
{
    readonly MeshBuilder shell = new(), steel = new(), dark = new(), grille = new(), paint = new();
    readonly List<MeshBuilder> leds = [];
    static Vector3 Y(float y) => new(0, y, 0);
    static Vector3 Polar(float radius, float y, float a) => new(MathF.Cos(a) * radius, y, MathF.Sin(a) * radius);
    static void Rod(MeshBuilder m, Vector3 start, Vector3 end, float radius, int sides = 32) =>
        m.AddCylinder(start, end, radius, sides, true, true);
    static void Body(MeshBuilder m, float bottom, float top, float r) => Rod(m, Y(bottom), Y(top), r, 64);
    static void Hoop(MeshBuilder m, float y, float r, float width, float height) =>
        m.AddPipe(Y(y - height / 2), Y(y + height / 2), (r - width) * 2, r * 2, 72);
    MeshBuilder Led() { var b = new MeshBuilder(); leds.Add(b); return b; }

    void Stand()
    {
        Body(dark, -2.14f, -2.05f, 1.08f);
        Body(shell, -2.05f, -1.96f, 1.04f);
        Hoop(steel, -2.035f, 1.052f, 0.03f, 0.017f);
        Body(steel, -1.96f, -1.82f, 0.28f);
    }

    void Spider()
    {
        Stand();
        Rod(shell, Y(-1.85f), new(0, -1.54f, -0.94f), 0.105f);
        Rod(shell, new(0, -1.54f, -0.94f), new(0, -0.12f, -0.94f), 0.105f);
        Body(shell, -1.17f, 0.1f, 0.53f);
        Body(dark, -1.35f, -1.15f, 0.51f);
        for (int i = 0; i < 56; i++)
        {
            float a = i * MathF.Tau / 56;
            Rod(grille, Polar(0.51f, -1.32f, a), Polar(0.51f, -1.18f, a), 0.009f, 6);
        }
        foreach (float y in new[] { -0.8f, -0.18f })
        {
            Hoop(shell, y, 0.94f, 0.1f, 0.092f);
            Hoop(steel, y, 0.944f, 0.01f, 0.014f);
            Hoop(dark, y, 0.6f, 0.08f, 0.13f);
        }
        for (int i = 0; i < 12; i++)
        {
            float a = i * MathF.Tau / 12;
            Rod(steel, Polar(0.9f, -0.8f, a), Polar(0.9f, -0.18f, a), 0.032f, 10);
            foreach (int sign in new[] { -1, 1 })
                Rod(paint, Polar(0.905f, -0.77f, a), Polar(0.58f, -0.16f, a + sign * 0.52f), 0.019f, 8);
        }
        for (int i = 0; i < 16; i++) Body(Led(), 0.08f + i * 0.1f, 0.18f + i * 0.1f, 0.496f);
        for (int i = 0; i < 48; i++)
        {
            float a = i * MathF.Tau / 48;
            for (int j = 0; j < 20; j++)
            {
                float y = 0.08f + 0.08f * j;
                Rod(grille, Polar(0.515f, y, a), Polar(0.515f, y + 0.08f, a + (j % 2 == 0 ? 0.06545f : -0.06545f)), 0.015f, 5);
            }
        }
        for (int i = 0; i <= 20; i++) Hoop(grille, 0.08f + i * 0.08f, 0.528f, 0.028f, 0.025f);
        Body(shell, 1.68f, 1.83f, 0.536f); Body(dark, 1.83f, 1.859f, 0.473f);
        Hoop(steel, 1.8f, 0.54f, 0.02f, 0.014f);
        Rod(steel, new(-0.15f, 1.865f, 0), new(0.15f, 1.865f, 0), 0.018f);
    }

    void Studio()
    {
        Body(shell, -1.31f, 0.25f, 0.56f);
        Body(dark, 0.25f, 1.62f, 0.539f);
        for (int j = 0; j < 43; j++) Hoop(steel, 0.25f + j * 0.032f, 0.55f, 0.018f, 0.011f);
        for (int j = 0; j < 56; j++)
            Rod(grille, Polar(0.552f, 0.25f, j * MathF.Tau / 56), Polar(0.552f, 1.62f, j * MathF.Tau / 56), 0.008f, 5);
        Body(shell, 1.62f, 1.71f, 0.56f); Hoop(steel, 0.2f, 0.57f, 0.012f, 0.07f);
        Body(steel, -1.42f, -1.31f, 0.42f); Body(dark, -1.61f, -1.42f, 0.21f);
        Rod(steel, new(0, -0.42f, 0.56f), new(0, -0.42f, 0.58f), 0.125f);
        Rod(Led(), new(0, -0.42f, 0.58f), new(0, -0.42f, 0.59f), 0.075f);
        Hoop(shell, -0.92f, 0.71f, 0.15f, 0.22f);
        for (int i = 0; i < 2; i++)
        {
            Vector3 a = new(-0.6f, -0.92f + i * 0.17f, -0.18f), b = new(-1.76f, -1.65f + i * 0.17f, -0.43f);
            Rod(shell, a, b, 0.063f); Rod(shell, b, new(-2.8f, 1.36f + i * 0.17f, -0.55f), 0.063f);
        }
        Rod(steel, new(-1.76f, -1.55f, -0.55f), new(-1.76f, -1.55f, -0.31f), 0.2f);
    }

    public List<PhongMaterial> Build(Microphone type, Viewport3DX viewport)
    {
        switch (type)
        {
            case Microphone.QuadCast: Spider(); break;
            case Microphone.Studio: Studio(); break;
            default: throw new ArgumentOutOfRangeException(nameof(type));
        }
        void Add(MeshBuilder m, Material material, bool shadow = true)
        {
            if (m.Positions.Count == 0) return;
            viewport.Items.Add(new MeshGeometryModel3D { Geometry = m.ToMeshGeometry3D(), Material = material, IsThrowingShadow = shadow });
        }
        static PBRMaterial Finish(float r, float g, float b, double metal, double roughness) => new()
        { AlbedoColor = new Color4(r, g, b, 1), MetallicFactor = metal, RoughnessFactor = roughness, RenderShadowMap = true };
        Add(shell, Finish(0.19f, 0.22f, 0.26f, 0.46, 0.39));
        Add(steel, Finish(0.57f, 0.64f, 0.7f, 0.78, 0.3));
        Add(dark, Finish(0.055f, 0.065f, 0.08f, 0.18, 0.6));
        Add(grille, Finish(0.16f, 0.18f, 0.21f, 0.66, 0.48));
        Add(paint, Finish(0.74f, 0.045f, 0.08f, 0.2, 0.55));
        List<PhongMaterial> lights = [];
        foreach (var b in leds)
        {
            var m = new PhongMaterial { DiffuseColor = new Color4(0.05f, 0.05f, 0.06f, 1) };
            lights.Add(m); Add(b, m, false);
        }
        return lights;
    }
}
