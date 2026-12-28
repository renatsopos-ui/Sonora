using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media.Media3D;
using Core.Audio;
using Core.Hardware;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using Color4 = HelixToolkit.Maths.Color4;
using MeshGeometry3D = HelixToolkit.SharpDX.MeshGeometry3D;

namespace Core.Graphics;

// The embedded GLBs contain static, rigid nodes and tightly packed triangle meshes.
internal sealed class GlbMicrophone
{
    readonly record struct Lamp(PBRMaterial Material, Color4 Color, bool Diffuser);
    readonly List<Lamp> lamps = [];
    readonly List<(MeshGeometry3D Geometry, PBRMaterial Material)> batches = [];
    readonly MatrixTransform3D fit;
    readonly bool am8;

    internal GlbMicrophone(Microphone type)
    {
        am8 = type == Microphone.FifineAM8;
        string asset = type switch
        {
            Microphone.FifineAM8 => "Microphones.FIFINE_AM8.glb",
            Microphone.QuadCast2 => "Microphones.HyperX_QuadCast_2.glb",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        using var stream = typeof(GlbMicrophone).Assembly.GetManifestResourceStream(asset)
            ?? throw new InvalidDataException(asset);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x46546C67 || reader.ReadUInt32() != 2 || reader.ReadUInt32() != stream.Length)
            throw new InvalidDataException(asset);
        int jsonSize = reader.ReadInt32();
        if (reader.ReadUInt32() != 0x4E4F534A || jsonSize <= 0 || jsonSize > stream.Length - 28)
            throw new InvalidDataException(asset);
        using var doc = JsonDocument.Parse(reader.ReadBytes(jsonSize));
        var root = doc.RootElement;
        int dataSize = reader.ReadInt32();
        if (reader.ReadUInt32() != 0x004E4942 || dataSize != stream.Length - stream.Position)
            throw new InvalidDataException(asset);
        var data = reader.ReadBytes(dataSize);

        ReadOnlySpan<byte> Buffer(int index)
        {
            var view = root.GetProperty("bufferViews")[index];
            if (view.TryGetProperty("byteStride", out _)) throw new InvalidDataException(asset);
            return data.AsSpan(view.GetProperty("byteOffset").GetInt32(), view.GetProperty("byteLength").GetInt32());
        }

        ReadOnlySpan<T> Values<T>(JsonElement id, int component) where T : unmanaged
        {
            var a = root.GetProperty("accessors")[id.GetInt32()];
            if (a.GetProperty("componentType").GetInt32() != component || a.TryGetProperty("byteOffset", out _))
                throw new InvalidDataException(asset);
            var values = MemoryMarshal.Cast<byte, T>(Buffer(a.GetProperty("bufferView").GetInt32()));
            if (values.Length != a.GetProperty("count").GetInt32()) throw new InvalidDataException(asset);
            return values;
        }

        var images = root.GetProperty("images").EnumerateArray().Select(image =>
            new TextureModel(new MemoryStream(Buffer(image.GetProperty("bufferView").GetInt32()).ToArray(), false), false)).ToArray();

        TextureModel? Map(JsonElement material, string key) =>
            material.TryGetProperty(key, out var map)
                ? images[root.GetProperty("textures")[map.GetProperty("index").GetInt32()].GetProperty("source").GetInt32()]
                : null;

        foreach (var m in root.GetProperty("materials").EnumerateArray())
        {
            var pbr = m.GetProperty("pbrMetallicRoughness");
            var rgb = Vector(pbr.GetProperty("baseColorFactor"));
            var material = new PBRMaterial
            {
                Name = m.GetProperty("name").GetString() ?? throw new InvalidDataException(asset),
                AlbedoColor = new Color4(MathF.Sqrt(rgb.X), MathF.Sqrt(rgb.Y), MathF.Sqrt(rgb.Z), 1),
                MetallicFactor = pbr.GetProperty("metallicFactor").GetDouble() * 0.8,
                RoughnessFactor = Math.Max(0.54, pbr.GetProperty("roughnessFactor").GetDouble()),
                AlbedoMap = Map(pbr, "baseColorTexture"), NormalMap = Map(m, "normalTexture"),
                EmissiveMap = Map(m, "emissiveTexture"), RenderShadowMap = true
            };
            if (m.TryGetProperty("emissiveFactor", out var emission))
            {
                var color = Vector(emission) * m.GetProperty("extensions").GetProperty("KHR_materials_emissive_strength")
                    .GetProperty("emissiveStrength").GetSingle();
                lamps.Add(new(material, new Color4(color.X, color.Y, color.Z, 1), material.EmissiveMap != null));
            }
            batches.Add((new MeshGeometry3D { Positions = new(), Normals = new(), Indices = new() }, material));
        }

        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        void Add(JsonElement primitive, Matrix4x4 world)
        {
            var geo = batches[primitive.GetProperty("material").GetInt32()].Geometry;
            var attributes = primitive.GetProperty("attributes");
            var positions = Values<Vector3>(attributes.GetProperty("POSITION"), 5126);
            var normals = Values<Vector3>(attributes.GetProperty("NORMAL"), 5126);
            int start = geo.Positions!.Count;
            for (int i = 0; i < positions.Length; ++i)
            {
                var point = Vector3.Transform(positions[i], world);
                geo.Positions.Add(point);
                geo.Normals!.Add(Vector3.TransformNormal(normals[i], world));
                low = Vector3.Min(low, point);
                high = Vector3.Max(high, point);
            }
            if (attributes.TryGetProperty("TEXCOORD_0", out var tex))
            {
                geo.TextureCoordinates ??= new Vector2Collection();
                foreach (var uv in Values<Vector2>(tex, 5126)) geo.TextureCoordinates.Add(uv);
            }
            if (attributes.TryGetProperty("TANGENT", out var tangent))
            {
                geo.Tangents ??= new Vector3Collection();
                geo.BiTangents ??= new Vector3Collection();
                int vertex = start;
                foreach (var t in Values<Vector4>(tangent, 5126))
                {
                    var direction = Vector3.TransformNormal(new(t.X, t.Y, t.Z), world);
                    geo.Tangents.Add(direction);
                    geo.BiTangents.Add(Vector3.Cross(geo.Normals![vertex++], direction) * t.W);
                }
            }
            var indices = primitive.GetProperty("indices");
            if (root.GetProperty("accessors")[indices.GetInt32()].GetProperty("componentType").GetInt32() == 5123)
                foreach (var i in Values<ushort>(indices, 5123)) geo.Indices!.Add(start + i);
            else
                foreach (var i in Values<int>(indices, 5125)) geo.Indices!.Add(start + i);
        }

        void Visit(int index, Matrix4x4 parent)
        {
            var node = root.GetProperty("nodes")[index];
            var local = Matrix4x4.Identity;
            if (node.TryGetProperty("rotation", out var r))
                local = Matrix4x4.CreateFromQuaternion(new(Vector(r), r[3].GetSingle()));
            if (node.TryGetProperty("translation", out var offset)) local.Translation = Vector(offset);
            var world = local * parent;
            if (node.TryGetProperty("mesh", out var mesh))
                foreach (var part in root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                    Add(part, world);
            if (node.TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), world);
        }

        var scene = root.GetProperty("scenes")[root.GetProperty("scene").GetInt32()];
        foreach (var node in scene.GetProperty("nodes").EnumerateArray()) Visit(node.GetInt32(), Matrix4x4.Identity);
        var center = (low + high) / 2;
        double scale = 4.1 / (high.Y - low.Y);
        fit = new MatrixTransform3D(new Matrix3D(scale, 0, 0, 0, 0, scale, 0, 0, 0, 0, scale, 0,
            -center.X * scale, -center.Y * scale, -center.Z * scale, 1));
        fit.Freeze();
    }

    static Vector3 Vector(JsonElement v) => new(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());

    internal void Attach(Viewport3DX view)
    {
        foreach (var (geo, material) in batches)
            view.Items.Add(new MeshGeometryModel3D { Geometry = geo, Material = material, Transform = fit, IsThrowingShadow = true });
    }

    internal void Update(Lighting mode, bool mute, float peak, float[] spectrum, float time)
    {
        for (int i = 0; i < lamps.Count; ++i)
        {
            var (material, color, diffuser) = lamps[i];
            float intensity = mode switch
            {
                Lighting.VU => 0.12f + Math.Clamp(peak * 2, 0, 1),
                Lighting.Spectrum when spectrum.Length > 0 =>
                    Math.Clamp((spectrum[(int)Math.Pow(spectrum.Length - 1, (i + 0.5) / lamps.Count)] + 80) / 65, 0.08f, 1),
                _ => 1
            };
            intensity *= mute ? 0 : 0.30f;
            if (diffuser && am8)
            {
                intensity *= 0.88f;
                material.UVTransform = new UVTransform(new Vector2(mode == Lighting.Rainbow ? time : 0, 0));
            }
            if (diffuser && !am8 && mode == Lighting.Rainbow)
            {
                float C(float offset) => 0.8f * (1 + MathF.Cos(time * MathF.Tau + offset));
                color = new Color4(C(0), C(-2.0944f), C(2.0944f), 1);
            }
            material.EmissiveColor = new Color4(color.Red * intensity, color.Green * intensity, color.Blue * intensity, 1);
        }
    }
}
