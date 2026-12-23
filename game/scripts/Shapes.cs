using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rado.Client;

/// <summary>Small procedural modelling kit: smooth tubes along a curve, used for claws, fingers and sleeves.</summary>
public static class Shapes
{
    /// <summary>A sphere of radius 1 pushed around by noise, then squashed: stones, ores, potatoes.</summary>
    public static ArrayMesh Lump(int seed, float rough, Vector3 squash, int detail = 20)
    {
        var noise = new FastNoiseLite { Frequency = 0.9f, Seed = seed, FractalOctaves = 3 };
        var st = new SurfaceTool();
        st.CreateFrom(new SphereMesh { Radius = 1, Height = 2, RadialSegments = detail, Rings = detail * 3 / 5 }, 0);
        var data = new MeshDataTool();
        data.CreateFromSurface(st.Commit(), 0);
        for (int i = 0; i < data.GetVertexCount(); i++)
        {
            var v = data.GetVertex(i);
            data.SetVertex(i, v * (1 + noise.GetNoise3Dv(v * 1.2f) * rough) * squash);
        }
        var mesh = new ArrayMesh();
        data.CommitToSurface(mesh);
        st.Clear();
        st.CreateFrom(mesh, 0);
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>A sphere of radius 1 broken into facets and ledges: a real rock, not a potato.</summary>
    public static ArrayMesh Rock(int seed, int detail = 36)
    {
        var facets = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance, Frequency = 0.85f, Seed = seed, FractalOctaves = 2 };
        var ledges = new FastNoiseLite { Frequency = 1.1f, Seed = seed + 1, FractalOctaves = 4 };
        var data = new MeshDataTool();
        var st = new SurfaceTool();
        st.CreateFrom(new SphereMesh { Radius = 1, Height = 2, RadialSegments = detail, Rings = detail / 2 }, 0);
        data.CreateFromSurface(st.Commit(), 0);
        for (int i = 0; i < data.GetVertexCount(); i++)
        {
            var v = data.GetVertex(i);
            float r = 1.06f + facets.GetNoise3Dv(v) * 0.34f + ledges.GetNoise3D(v.X, v.Y * 2.6f, v.Z) * 0.26f;
            data.SetVertex(i, v * Mathf.Clamp(r, 0.6f, 1.15f));
        }
        var mesh = new ArrayMesh();
        data.CommitToSurface(mesh);
        st.Clear();
        st.CreateFrom(mesh, 0);
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>A palm leaf, one unit long along +X, arched, with a comb of leaflets on each side.</summary>
    public static ArrayMesh PalmLeaf()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Rib(float k) => new(k - 0.5f, 0.10f * Mathf.Sin(k * 2.6f), 0);
        void Tri(Vector3 a, Vector3 b, Vector3 c, float k) { foreach (var v in new[] { a, b, c }) { st.SetUV(new Vector2(k, 0)); st.AddVertex(v); } }
        for (int i = 0; i < 22; i++)
        {
            float k = 0.12f + i * 0.04f, len = 0.30f * Mathf.Sin(Mathf.Min(k * 1.15f, 1) * Mathf.Pi * 0.86f + 0.25f), w = 0.017f;
            var o = Rib(k);
            foreach (float s in new[] { -1f, 1f })
            {
                var tip = o + new Vector3(len * 0.55f, -0.05f - 0.03f * (i % 3), s * len);
                var mid = (o + tip) / 2 + new Vector3(0, 0.025f, 0);
                Tri(o - Vector3.Right * w, o + Vector3.Right * w, mid + Vector3.Right * w, k); Tri(o - Vector3.Right * w, mid + Vector3.Right * w, mid - Vector3.Right * w, k);
                Tri(mid - Vector3.Right * w, mid + Vector3.Right * w, tip, k);
            }
            var next = Rib(Mathf.Min(k + 0.04f, 1));
            Tri(o + new Vector3(0, 0.005f, -0.009f), o + new Vector3(0, 0.005f, 0.009f), next, k);
        }
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>Tube through the points (Catmull-Rom), with one radius per point and rounded ends.</summary>
    public static ArrayMesh Tube(Vector3[] pts, float[] radii, int sides = 10, int steps = 6, Func<float, float, float>? shape = null)
    {
        var path = new List<(Vector3 p, float r)>();
        for (int i = 0; i < pts.Length - 1; i++)
            for (int s = 0; s < steps; s++)
            {
                float t = (float)s / steps;
                var p = pts[i].CubicInterpolate(pts[i + 1], pts[Math.Max(i - 1, 0)], pts[Math.Min(i + 2, pts.Length - 1)], t);
                path.Add((p, Mathf.Lerp(radii[i], radii[i + 1], t)));
            }
        path.Add((pts[^1], radii[^1]));
        // Rounded ends.
        void Cap(bool start)
        {
            var (p, r) = start ? path[0] : path[^1];
            var dir = (start ? p - path[1].p : p - path[^2].p).Normalized();
            for (int i = 1; i <= 3; i++)
            {
                float a = i / 3f * Mathf.Pi / 2;
                var ring = (p + dir * Mathf.Sin(a) * r, Mathf.Max(r * Mathf.Cos(a), 1e-4f));
                if (start) path.Insert(0, ring); else path.Add(ring);
            }
        }
        Cap(true);
        Cap(false);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var side = Vector3.Zero;
        for (int i = 0; i < path.Count; i++)
        {
            var dir = (path[Math.Min(i + 1, path.Count - 1)].p - path[Math.Max(i - 1, 0)].p).Normalized();
            // Carry the previous frame along the curve so the tube never twists.
            side = side == Vector3.Zero ? dir.Cross(Mathf.Abs(dir.Y) < 0.9f ? Vector3.Up : Vector3.Right) : side - dir * side.Dot(dir);
            side = side.Normalized();
            var up = side.Cross(dir);
            for (int j = 0; j <= sides; j++)
            {
                float a = Mathf.Tau * j / sides, k = (float)i / (path.Count - 1);
                var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                st.SetUV(new Vector2((float)j / sides, k));
                st.AddVertex(path[i].p + n * path[i].r * (shape?.Invoke(k, a) ?? 1));
            }
        }
        for (int i = 0; i < path.Count - 1; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i * (sides + 1) + j, b = a + 1, c = a + sides + 1, d = c + 1;
                foreach (int v in new[] { a, b, c, b, d, c }) st.AddIndex(v);
            }
        st.GenerateNormals();
        return st.Commit();
    }
}

/// <summary>
/// Gloved hand and oilskin sleeve gripping whatever lies along the local Y axis. Provisional model.
/// held: radius of the object in the hand. side: +1 right hand, -1 left hand. forearm: direction from the wrist to the elbow, in local space.
/// </summary>
public partial class ArmModel(float side, Vector3 forearm, float held = 0.0136f) : Node3D
{
    static StandardMaterial3D Fabric(Color c, float rough, float scale, float depth) => new()
    {
        AlbedoColor = c, Roughness = rough, NormalEnabled = true, NormalScale = depth, Uv1Triplanar = true, Uv1Scale = Vector3.One * scale,
        NormalTexture = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 5, Noise = new FastNoiseLite { Frequency = 0.03f } },
    };
    internal static readonly StandardMaterial3D Leather = Fabric(new Color(0.20f, 0.125f, 0.075f), 0.62f, 16, 0.8f);
    internal static readonly StandardMaterial3D Oilskin = Fabric(new Color(0.80f, 0.46f, 0.07f), 0.42f, 5, 0.7f);
    internal static readonly StandardMaterial3D Wool = Fabric(new Color(0.72f, 0.67f, 0.56f), 1f, 30, 1.2f);

    public override void _Ready()
    {
        Vector3 At(float deg, float y, float r) { float a = Mathf.DegToRad(deg); return new Vector3(Mathf.Cos(a) * r * side, y, -Mathf.Sin(a) * r); }
        for (int i = 0; i < 4; i++)
        {
            float g = held + 0.0105f, y = (i - 1.5f) * 0.0205f, fr = i == 0 ? 0.0088f : 0.0102f;
            Mats.Part(this, Shapes.Tube(
                [At(-22, y * 0.9f, g + 0.027f), At(28, y, g + 0.019f), At(85, y, g + 0.007f), At(150, y, g + 0.002f), At(215, y, g)],
                [fr * 1.15f, fr * 1.12f, fr, fr * 0.96f, fr * 0.85f]), Leather);
        }
        Mats.Part(this, Shapes.Tube([At(-35, 0.012f, held + 0.040f), At(-75, 0.036f, held + 0.026f), At(-120, 0.044f, held + 0.016f), At(-165, 0.042f, held + 0.013f)],
            [0.017f, 0.0145f, 0.012f, 0.0105f]), Leather);

        var dir = forearm.Normalized() * new Vector3(side, 1, 1);
        var knuckles = At(-8, 0.004f, held + 0.034f);
        var wrist = At(-28, 0, held + 0.041f) + dir * 0.085f;
        Mats.Part(this, Shapes.Tube([knuckles, At(-20, 0, held + 0.042f) + dir * 0.03f, wrist, wrist + dir * 0.05f], [0.036f, 0.039f, 0.029f, 0.034f], 14), Leather);
        Mats.Part(this, Shapes.Tube([wrist + dir * 0.03f, wrist + dir * 0.085f], [0.039f, 0.043f], 18, 6, (_, a) => 1 + 0.035f * Mathf.Sin(a * 18)), Wool);
        var elbow = wrist + dir * 0.52f;
        Mats.Part(this, Shapes.Tube([wrist + dir * 0.07f, wrist + dir * 0.20f, wrist + dir * 0.36f, elbow], [0.054f, 0.057f, 0.066f, 0.078f], 22, 10,
            (k, a) => 1 + 0.045f * Mathf.Sin(k * 34 + 1.6f * Mathf.Sin(a + k * 5)) * Mathf.SmoothStep(0.04f, 0.2f, k)), Oilskin);
        Mats.Part(this, Shapes.Tube([wrist + dir * 0.062f, wrist + dir * 0.082f], [0.058f, 0.058f], 22), Oilskin);
    }
}

/// <summary>An open hand for swimming: fingers toward -Z, palm down, sleeve toward +Z. side: +1 right hand, -1 left hand.</summary>
public partial class OpenHandModel(float side) : Node3D
{
    public override void _Ready()
    {
        // Palm: wide and flat. Fingers together, slightly cupped.
        Mats.Part(this, Shapes.Tube([new(0, 0, 0.03f), new(0, 0.002f, -0.03f), new(0, 0, -0.085f), new(0, -0.004f, -0.105f)], [0.031f, 0.044f, 0.046f, 0.040f], 16, 5, (_, a) => Mathf.Lerp(1, 0.42f, Mathf.Abs(Mathf.Sin(a)))), ArmModel.Leather);
        float[] length = [0.066f, 0.080f, 0.076f, 0.058f];
        for (int i = 0; i < 4; i++)
        {
            float x = side * (i - 1.5f) * 0.0205f, l = length[i];
            Mats.Part(this, Shapes.Tube([new(x, 0, -0.085f), new(x * 1.05f, -0.002f, -0.10f - l * 0.45f), new(x * 1.06f, -0.012f, -0.10f - l)], [0.0115f, 0.0108f, 0.0088f]), ArmModel.Leather);
        }
        Mats.Part(this, Shapes.Tube([new(-side * 0.026f, -0.004f, -0.015f), new(-side * 0.052f, -0.010f, -0.048f), new(-side * 0.056f, -0.014f, -0.085f)], [0.017f, 0.0135f, 0.0105f]), ArmModel.Leather);
        Mats.Part(this, Shapes.Tube([new(0, 0, 0.02f), new(0, 0, 0.085f)], [0.034f, 0.041f], 18, 6, (_, a) => 1 + 0.035f * Mathf.Sin(a * 18)), ArmModel.Wool);
        Mats.Part(this, Shapes.Tube([new(0, 0, 0.07f), new(0, 0, 0.20f), new(0, 0, 0.36f), new(0, 0, 0.52f)], [0.052f, 0.056f, 0.065f, 0.077f], 22, 10,
            (k, a) => 1 + 0.045f * Mathf.Sin(k * 34 + 1.6f * Mathf.Sin(a + k * 5)) * Mathf.SmoothStep(0.04f, 0.2f, k)), ArmModel.Oilskin);
    }
}
