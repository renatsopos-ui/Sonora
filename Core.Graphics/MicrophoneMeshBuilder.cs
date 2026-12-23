using System.Numerics;
using Core.Hardware;
using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.Maths;

namespace Core.Graphics;

public sealed class MicrophoneMeshBuilder
{
    readonly MeshBuilder shell = new(), steel = new(), dark = new(), foam = new(), grille = new(), paint = new();
    readonly List<MeshBuilder> leds = [];
    static Vector3 Y(float y) => new(0, y, 0);
    static Vector3 Polar(float radius, float y, float a) => new(MathF.Cos(a) * radius, y, MathF.Sin(a) * radius);
    static void Rod(MeshBuilder m, Vector3 start, Vector3 end, float radius, int sides = 32) =>
        m.AddCylinder(start, end, radius, sides, true, true);
    static void Body(MeshBuilder m, float bottom, float top, float r) => Rod(m, Y(bottom), Y(top), r, 64);
    static void Hoop(MeshBuilder m, float y, float r, float width, float height) =>
        m.AddPipe(Y(y - height / 2), Y(y + height / 2), (r - width) * 2, r * 2, 72);
    MeshBuilder Led() { var b = new MeshBuilder(); leds.Add(b); return b; }

    static void Rounded(MeshBuilder m, float y0, float y1, float r, float power, bool textured = false)
    {
        const int steps = 64;
        int layers = textured ? 80 : 8;
        var random = new Random(31);
        var previous = new Vector3[steps];
        var current = new Vector3[steps];
        for (int j = 0; j <= layers; j++)
        {
            float y = y0 + (y1 - y0) * j / layers;
            float edge = Math.Min(y - y0, y1 - y);
            float bevel = textured ? 0.17f : 0.06f;
            float radius = r - (edge < bevel ? bevel - MathF.Sqrt(edge * (2 * bevel - edge)) : 0);
            for (int i = 0; i < steps; i++)
            {
                float a = i * MathF.Tau / steps;
                float norm = MathF.Pow(MathF.Pow(Math.Abs(MathF.Cos(a)), power) + MathF.Pow(Math.Abs(MathF.Sin(a)), power), 1 / power);
                current[i] = Polar((radius + (textured ? random.NextSingle() * 0.018f : 0)) / norm, y, a);
            }
            for (int i = 0; i < steps; i++)
            {
                int next = (i + 1) % steps;
                if (j > 0) m.AddQuad(previous[i], current[i], current[next], previous[next]);
                if (j == 0) m.AddTriangle(Y(y), current[i], current[next]);
                if (j == layers) m.AddTriangle(Y(y), current[next], current[i]);
            }
            (current, previous) = (previous, current);
        }
    }

    void Stand()
    {
        Body(dark, -2.14f, -2.05f, 1.08f);
        Body(shell, -2.05f, -1.96f, 1.04f);
        Hoop(steel, -2.035f, 1.052f, 0.03f, 0.017f);
        Body(steel, -1.96f, -1.82f, 0.28f);
    }

    void Spider(bool second)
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
                Rod(second ? dark : paint, Polar(0.905f, -0.77f, a), Polar(0.58f, -0.16f, a + sign * 0.52f), 0.019f, 8);
        }
        if (second)
        {
            Rod(steel, new(0, -0.46f, 0.51f), new(0, -0.46f, 0.68f), 0.17f);
            Rod(Led(), new(0, -0.46f, 0.68f), new(0, -0.46f, 0.69f), 0.145f);
            Rod(dark, new(0, -0.46f, 0.69f), new(0, -0.46f, 0.72f), 0.125f);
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

    void Fifine()
    {
        Stand();
        Body(shell, -1.86f, -1.48f, 0.12f);
        shell.AddBox(Y(-1.45f), 1.68f, 0.13f, 0.19f);
        foreach (int s in new[] { -1, 1 })
        {
            shell.AddBox(new(s * 0.79f, -0.67f, 0), 0.115f, 1.56f, 0.2f);
            Rod(steel, new(s * 0.6f, 0, 0), new(s * 0.9f, 0, 0), 0.11f);
            Rod(dark, new(s * 0.9f, 0, 0), new(s * 0.99f, 0, 0), 0.16f);
        }
        Rounded(shell, -1.08f, 0.62f, 0.57f, 4);
        Rounded(Led(), -1.144f, -1.066f, 0.57f, 4);
        Rounded(dark, -1.2f, -1.13f, 0.55f, 4);
        Rounded(foam, 0.53f, 1.95f, 0.655f, 3.8f, true);
        foreach (float y in new[] { -0.55f, 0.03f })
        {
            Rod(steel, new(0, y, 0.56f), new(0, y, 0.64f), 0.205f);
            Rod(dark, new(0, y, 0.64f), new(0, y, 0.73f), 0.177f);
            paint.AddBox(new(0, y + 0.101f, 0.735f), 0.022f, 0.12f, 0.01f);
        }
        Rod(steel, new(-0.2f, -1.2f, 0), new(-0.2f, -1.26f, 0), 0.188f);
        Rod(dark, new(-0.2f, -1.26f, 0), new(-0.2f, -1.27f, 0), 0.166f);
        for (int i = 0; i < 3; i++)
        {
            var p = Polar(0.085f, -1.27f, i * MathF.Tau / 3) - new Vector3(0.2f, 0, 0);
            Rod(steel, p, p - Y(0.045f), 0.017f);
        }
        steel.AddBox(new(0.23f, -1.207f, 0), 0.22f, 0.025f, 0.084f);
        dark.AddBox(new(0.23f, -1.222f, 0), 0.18f, 0.012f, 0.056f);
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
            case Microphone.FifineAM8: Fifine(); break;
            case Microphone.Studio: Studio(); break;
            default: Spider(type == Microphone.QuadCast2); break;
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
        Add(foam, Finish(0.13f, 0.145f, 0.17f, 0, 0.93));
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
