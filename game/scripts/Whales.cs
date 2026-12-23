using System;
using System.Collections.Generic;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>The great ones: humpback, sperm whale, blue whale, and a family of orcas. Snout toward -Z, our own shapes.</summary>
public static class Whales
{
    /// <summary>A body and its skins; each skin beats a little out of step.</summary>
    public static Node3D Of(WhaleKind kind, out List<ShaderMaterial> skins, out Vector3 blowhole)
    {
        skins = [];
        var root = new Node3D();
        switch (kind)
        {
            case WhaleKind.Sperm: Sperm(root, skins); blowhole = new(-0.35f, 1.75f, -6.9f); break;
            case WhaleKind.Blue: Blue(root, skins); blowhole = new(0, 1.6f, -6.6f); break;
            case WhaleKind.Orca:
                // The big male in front, then a female and her calf.
                foreach (var (at, size, fin) in new[] { (Vector3.Zero, 1f, 1f), (new Vector3(-3.6f, -0.5f, 3.6f), 0.84f, 0.55f), (new Vector3(-6.0f, -0.4f, 5.4f), 0.52f, 0.5f) })
                {
                    var one = new Node3D { Position = at, Scale = Vector3.One * size };
                    root.AddChild(one);
                    Orca(one, skins, fin);
                }
                blowhole = new(0, 0.95f, -2.0f);
                break;
            default:
                root.AddChild(SeaLife.Whale(out var skin));
                skins.Add(skin);
                blowhole = new(0, 1.35f, -4.2f);
                break;
        }
        return root;
    }

    /// <summary>Fins with some flesh: flat tubes, on both sides. They bend with the body, so they share its measures.</summary>
    public static void Fins(Node3D root, ShaderMaterial skin, float thin, Vector3[] path, float[] radii)
    {
        foreach (float s in new[] { -1f, 1f })
            Mats.Part(root, Shapes.Tube([.. System.Linq.Enumerable.Select(path, p => new Vector3(p.X * s, p.Y, p.Z))], radii, 14, 5, (_, a) => Mathf.Lerp(1, thin, Mathf.Abs(Mathf.Sin(a)))), skin).ExtraCullMargin = 3;
    }

    static void Eyes(Node3D root, float x, float y, float z, float r)
    {
        foreach (float s in new[] { -1f, 1f }) Mats.Part(root, new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 10, Rings = 6 }, Mats.Std(Colors.Black, 0.1f), new Vector3(s * x, y, z));
    }

    /// <summary>The male, 15 m: a head like a block, a thin jaw below, a hump and knuckles instead of a fin.</summary>
    static void Sperm(Node3D root, List<ShaderMaterial> skins)
    {
        var skin = SeaLife.Skin(new Color(0.17f, 0.155f, 0.15f), new Color(0.30f, 0.29f, 0.28f), new Color(0.27f, 0.26f, 0.25f), 7.5f, 1.05f, 2.2f, marks: 0.14f, split: -1.1f, scale: 5f, shine: 0.40f, vertical: true);
        skins.Add(skin);
        var body = Shapes.Tube([new(0, 0.32f, -7.0f), new(0, 0.34f, -6.4f), new(0, 0.32f, -4.6f), new(0, 0.16f, -2.6f), new(0, 0, 0), new(0, 0.08f, 2.8f), new(0, 0.18f, 5.0f), new(0, 0.22f, 6.3f)],
            [0.86f, 1.22f, 1.36f, 1.44f, 1.42f, 0.92f, 0.44f, 0.20f], 28, 6,
            (k, a) =>
            {
                // Square in front, round behind; wrinkled like a prune past the head; small knuckles down the tail.
                float box = 1 / Mathf.Pow(Mathf.Pow(Mathf.Abs(Mathf.Cos(a)), 4) + Mathf.Pow(Mathf.Abs(Mathf.Sin(a)), 4), 0.25f);
                float head = 1 - Mathf.SmoothStep(0.30f, 0.46f, k), tail = Mathf.SmoothStep(0.60f, 0.68f, k) * (1 - Mathf.SmoothStep(0.88f, 0.96f, k));
                float top = Mathf.Max(0, Mathf.Sin(a));
                return Mathf.Lerp(1, box * (0.86f + 0.10f * Mathf.Abs(Mathf.Sin(a))), head) + (1 - head) * 0.006f * Mathf.Sin(k * 40 + Mathf.Sin(a * 3) * 2) + tail * 0.22f * Mathf.Pow(top, 14) * Mathf.Abs(Mathf.Sin(k * 62));
            });
        var jaw = Shapes.Tube([new(0, -0.86f, -2.4f), new(0, -1.10f, -4.2f), new(0, -1.12f, -6.1f)], [0.34f, 0.20f, 0.12f], 12, 6);
        Mats.Part(root, SeaLife.Join(body, st =>
        {
            SeaLife.Fin(st, new(0, 1.12f, 1.2f), new(0, 1.56f, 2.0f), new(0, 1.40f, 2.35f), new(0, 0.80f, 2.9f));
        }), skin).ExtraCullMargin = 3;
        Mats.Part(root, jaw, skin).ExtraCullMargin = 3;
        Fins(root, skin, 0.13f, [new(0.05f, 0.22f, 6.35f), new(1.05f, 0.22f, 6.55f), new(1.75f, 0.23f, 6.85f), new(2.30f, 0.24f, 7.25f)], [0.62f, 0.50f, 0.32f, 0.05f]);
        Fins(root, skin, 0.20f, [new(1.10f, -0.70f, -2.0f), new(1.65f, -1.00f, -1.70f), new(2.15f, -1.25f, -1.25f)], [0.40f, 0.42f, 0.14f]);
        Eyes(root, 1.24f, -0.35f, -3.0f, 0.06f);
    }

    /// <summary>22 m, slender, blue-grey and mottled, with a fin so small and so far back that it looks forgotten.</summary>
    static void Blue(Node3D root, List<ShaderMaterial> skins)
    {
        var skin = SeaLife.Skin(new Color(0.23f, 0.33f, 0.41f), new Color(0.40f, 0.49f, 0.54f), new Color(0.31f, 0.42f, 0.50f), 11, 1.5f, 2.2f, marks: 0.45f, split: -0.75f, scale: 3.2f, shine: 0.42f, vertical: true);
        skins.Add(skin);
        var body = Shapes.Tube([new(0, -0.12f, -10.4f), new(0, -0.08f, -9.2f), new(0, -0.04f, -6.6f), new(0, 0, -3.0f), new(0, 0.08f, 1.6f), new(0, 0.22f, 5.8f), new(0, 0.30f, 8.4f), new(0, 0.32f, 9.8f)],
            [0.55f, 1.08f, 1.66f, 1.84f, 1.52f, 0.82f, 0.38f, 0.20f], 28, 6,
            // A flat, broad head with a ridge; pleats down to the navel.
            (k, a) => 1 - 0.20f * (1 - Mathf.SmoothStep(0.12f, 0.36f, k)) * Mathf.Max(0, Mathf.Sin(a)) + (1 - Mathf.SmoothStep(0.16f, 0.24f, k)) * 0.10f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(a)), 30)
                + (Mathf.Sin(a) < -0.10f && k < 0.60f ? 0.020f * Mathf.Sin(a * 40) * Mathf.SmoothStep(0.60f, 0.40f, k) : 0));
        Mats.Part(root, SeaLife.Join(body, st =>
        {
            SeaLife.Fin(st, new(0, 0.88f, 6.1f), new(0, 1.22f, 6.75f), new(0, 0.80f, 7.0f));
        }), skin).ExtraCullMargin = 4;
        Fins(root, skin, 0.12f, [new(0.05f, 0.32f, 9.75f), new(1.2f, 0.32f, 9.95f), new(2.1f, 0.33f, 10.4f), new(2.8f, 0.34f, 10.95f)], [0.58f, 0.46f, 0.28f, 0.05f]);
        Fins(root, skin, 0.18f, [new(1.35f, -0.80f, -4.6f), new(2.0f, -1.10f, -4.1f), new(2.7f, -1.40f, -3.3f), new(3.2f, -1.60f, -2.4f)], [0.40f, 0.40f, 0.28f, 0.05f]);
        Eyes(root, 1.42f, -0.45f, -7.0f, 0.07f);
    }

    /// <summary>7 m, black and white: the patch behind the eye, the grey saddle, the tall fin.</summary>
    static void Orca(Node3D root, List<ShaderMaterial> skins, float fin)
    {
        ShaderMaterial Of(Color back, Color belly) { var m = SeaLife.Skin(back, belly, back, 3.5f, 0.36f, 2.4f, split: -0.32f, scale: 1, shine: 0.62f, vertical: true); skins.Add(m); return m; }
        Color black = new(0.028f, 0.031f, 0.036f), white = new(0.86f, 0.87f, 0.85f), grey = new(0.30f, 0.32f, 0.34f);
        var body = Shapes.Tube([new(0, -0.06f, -3.15f), new(0, 0, -2.6f), new(0, 0.02f, -1.5f), new(0, 0.02f, -0.2f), new(0, 0.05f, 1.2f), new(0, 0.10f, 2.3f), new(0, 0.12f, 3.0f)], [0.26f, 0.54f, 0.80f, 0.88f, 0.66f, 0.32f, 0.14f], 24, 6);
        Mats.Part(root, SeaLife.Join(body, st =>
        {
            SeaLife.Fin(st, new(0, 0.80f, -0.35f), new(0, 0.85f + 0.75f * fin, 0.05f), new(0, 0.85f + 1.25f * fin, 0.42f), new(0, 0.85f + 0.5f * fin, 0.50f), new(0, 0.72f, 0.72f));
        }), Of(black, white)).ExtraCullMargin = 2;
        var plain = Of(black, black);
        Fins(root, plain, 0.13f, [new(0.03f, 0.12f, 3.05f), new(0.50f, 0.12f, 3.12f), new(0.85f, 0.12f, 3.28f), new(1.10f, 0.13f, 3.50f)], [0.30f, 0.25f, 0.16f, 0.03f]);
        Fins(root, plain, 0.18f, [new(0.60f, -0.34f, -1.45f), new(1.0f, -0.55f, -1.25f), new(1.42f, -0.76f, -0.90f)], [0.24f, 0.33f, 0.16f]);
        // Patches laid on the body, in its own axes, so that they bend with it.
        ArrayMesh Patches(params (Vector3 at, Vector3 size, float roll)[] all)
        {
            var st = new SurfaceTool();
            foreach (var (at, size, roll) in all) st.AppendFrom(new SphereMesh { Radius = 1, Height = 2, RadialSegments = 14, Rings = 8 }, 0, new Transform3D(new Basis(Vector3.Back, roll) * Basis.FromScale(size), at));
            return st.Commit();
        }
        Mats.Part(root, Patches((new(0.56f, 0.24f, -2.05f), new(0.08f, 0.16f, 0.44f), 0.5f), (new(-0.56f, 0.24f, -2.05f), new(0.08f, 0.16f, 0.44f), -0.5f)), Of(white, white)).ExtraCullMargin = 2;
        Mats.Part(root, Patches((new(0.30f, 0.66f, 0.78f), new(0.28f, 0.06f, 0.40f), -0.42f), (new(-0.30f, 0.66f, 0.78f), new(0.28f, 0.06f, 0.40f), 0.42f)), Of(grey, grey)).ExtraCullMargin = 2;
        Eyes(root, 0.60f, 0.02f, -2.42f, 0.035f);
    }

    /// <summary>The breath: a cloud of mist, tall for the blue whale, low and to one side for the sperm whale.</summary>
    public static GpuParticles3D Breath(WhaleKind kind)
    {
        var (high, lean) = kind switch { WhaleKind.Blue => (9.5f, Vector3.Zero), WhaleKind.Sperm => (5.2f, new Vector3(-0.55f, 0, -0.75f)), WhaleKind.Orca => (3.6f, Vector3.Zero), _ => (6.0f, Vector3.Zero) };
        var puff = new GradientTexture2D { Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0), Gradient = new Gradient { Offsets = [0, 1], Colors = [Colors.White, Colors.White with { A = 0 }] } };
        var grow = new Curve();
        grow.AddPoint(new Vector2(0, 0.15f)); grow.AddPoint(new Vector2(0.4f, 0.75f)); grow.AddPoint(new Vector2(1, 1));
        return new GpuParticles3D
        {
            Amount = 90, Lifetime = 2.6, OneShot = true, Explosiveness = 0.72f, Emitting = false, LocalCoords = false, VisibilityAabb = new Aabb(new Vector3(-8, -3, -8), new Vector3(16, 18, 16)),
            ProcessMaterial = new ParticleProcessMaterial
            {
                Direction = (Vector3.Up + lean).Normalized(), Spread = 7, InitialVelocityMin = high * 0.35f, InitialVelocityMax = high, Gravity = new Vector3(0, -1.6f, 0), DampingMin = 2.0f, DampingMax = 3.2f, ScaleMin = 0.5f, ScaleMax = 1.2f,
                ScaleCurve = new CurveTexture { Curve = grow },
                ColorRamp = new GradientTexture1D { Gradient = new Gradient { Offsets = [0, 0.25f, 1], Colors = [new Color(1, 1, 1, 0.62f), new Color(1, 1, 1, 0.32f), new Color(1, 1, 1, 0)] } },
            },
            DrawPass1 = new QuadMesh { Size = Vector2.One * (kind == WhaleKind.Blue ? 2.3f : 1.6f), Material = new StandardMaterial3D { AlbedoTexture = puff, AlbedoColor = new Color(0.90f, 0.94f, 0.96f), VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex } },
        };
    }
}
