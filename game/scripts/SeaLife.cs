using System;
using System.Collections.Generic;
using Godot;
using Rado.Sim;
using Rado.Sim.Sea;

namespace Rado.Client;

/// <summary>Bodies of what swims: whale, turtle, fish, jellyfish. Our own shapes.</summary>
static class SeaLife
{
    public static ShaderMaterial Skin(Color back, Color belly, Color mark, float half, float swing, float waves = 3, float marks = 0, float stripe = 0, float split = 0, float scale = 2, float shine = 0.3f, bool vertical = false, float pulse = 0)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sealife.gdshader") };
        m.SetShaderParameter("noise", Mats.Noise);
        m.SetShaderParameter("back", back);
        m.SetShaderParameter("belly", belly);
        m.SetShaderParameter("mark", mark);
        foreach (var (k, v) in new[] { ("half_length", half), ("swing", swing), ("waves", waves), ("marks", marks), ("stripe", stripe), ("split", split), ("mark_scale", scale), ("shine", shine), ("vertical", vertical ? 1f : 0), ("pulse", pulse) }) m.SetShaderParameter(k, v);
        return m;
    }

    /// <summary>Flat triangle fan, doubled by the two-sided skin: fins and tails.</summary>
    static void Fin(SurfaceTool st, params Vector3[] p)
    {
        for (int i = 1; i < p.Length - 1; i++) foreach (var v in new[] { p[0], p[i], p[i + 1] }) st.AddVertex(v);
    }

    static ArrayMesh Join(Mesh body, Action<SurfaceTool> fins)
    {
        var f = new SurfaceTool();
        f.Begin(Mesh.PrimitiveType.Triangles);
        fins(f);
        f.GenerateNormals();
        f.Index(); // or the fins are dropped when joined to an indexed body
        var st = new SurfaceTool();
        st.AppendFrom(body, 0, Transform3D.Identity);
        st.AppendFrom(f.Commit(), 0, Transform3D.Identity);
        return st.Commit();
    }

    /// <summary>One unit long. deep: height of the body, thin: width compared to the height.</summary>
    public static ArrayMesh Fish(float deep, float thin)
    {
        float d = deep / 2;
        var body = Shapes.Tube([new(0, 0, -0.5f), new(0, 0.01f, -0.34f), new(0, 0.02f, -0.1f), new(0, 0.01f, 0.16f), new(0, 0, 0.36f)], [d * 0.12f, d * 0.72f, d, d * 0.66f, d * 0.20f], 8, 2,
            (_, a) => Mathf.Lerp(thin, 1, Mathf.Abs(Mathf.Sin(a))));
        return Join(body, st =>
        {
            Fin(st, new(0, 0, 0.33f), new(0, d * 0.95f, 0.54f), new(0, 0, 0.45f), new(0, -d * 0.95f, 0.54f));
            Fin(st, new(0, d * 0.8f, -0.12f), new(0, d * 1.45f, 0.02f), new(0, d * 0.7f, 0.18f));
            Fin(st, new(0, -d * 0.7f, 0.05f), new(0, -d * 1.3f, 0.14f), new(0, -d * 0.5f, 0.22f));
            foreach (float s in new[] { -1f, 1f }) Fin(st, new(s * d * thin * 0.9f, -d * 0.15f, -0.18f), new(s * d * 1.1f, -d * 0.35f, -0.04f), new(s * d * thin * 0.9f, -d * 0.4f, -0.08f));
        });
    }

    /// <summary>A humpback, 13 m: knobbly head, long pale flippers, wide flukes.</summary>
    public static Node3D Whale(out ShaderMaterial skin)
    {
        skin = Skin(new Color(0.10f, 0.13f, 0.16f), new Color(0.66f, 0.68f, 0.66f), new Color(0.17f, 0.20f, 0.23f), 6.5f, 1.15f, 2.4f, marks: 0.2f, split: -0.55f, scale: 1.1f, shine: 0.45f, vertical: true);
        var root = new Node3D();
        var body = Shapes.Tube([new(0, -0.15f, -6.4f), new(0, -0.10f, -5.4f), new(0, -0.05f, -3.6f), new(0, 0, -1.4f), new(0, 0.10f, 1.4f), new(0, 0.22f, 3.8f), new(0, 0.28f, 5.6f)],
            [0.42f, 0.86f, 1.32f, 1.52f, 1.12f, 0.52f, 0.20f], 26, 7,
            // Throat pleats underneath, on the front half.
            (k, a) => 1 + (Mathf.Sin(a) < -0.15f && k < 0.55f ? 0.022f * Mathf.Sin(a * 34) * Mathf.SmoothStep(0.55f, 0.35f, k) : 0));
        var mesh = Join(body, st =>
        {
            foreach (float s in new[] { -1f, 1f })
            {
                Fin(st, new(0, 0.28f, 5.1f), new(s * 0.9f, 0.28f, 5.45f), new(s * 2.1f, 0.30f, 6.35f), new(s * 1.1f, 0.28f, 6.30f), new(0, 0.28f, 6.05f));
                Fin(st, new(s * 1.15f, -0.55f, -3.3f), new(s * 2.3f, -0.95f, -2.7f), new(s * 3.9f, -1.35f, -1.2f), new(s * 3.6f, -1.32f, -1.0f), new(s * 2.2f, -0.98f, -1.9f), new(s * 1.15f, -0.62f, -2.3f));
            }
            Fin(st, new(0, 1.05f, 1.2f), new(0, 1.45f, 2.05f), new(0, 0.85f, 2.5f));
        });
        Mats.Part(root, mesh, skin).ExtraCullMargin = 3;
        foreach (float s in new[] { -1f, 1f }) Mats.Part(root, new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 10, Rings = 6 }, Mats.Std(Colors.Black, 0.1f), new Vector3(s * 1.14f, -0.30f, -4.1f));
        return root;
    }

    /// <summary>A green turtle, 1.1 m. The flippers are separate: front ones first.</summary>
    public static Node3D Turtle(out Node3D[] flippers)
    {
        var shell = Skin(new Color(0.20f, 0.17f, 0.08f), new Color(0.70f, 0.64f, 0.42f), new Color(0.36f, 0.29f, 0.12f), 0.6f, 0, marks: 0.6f, split: -0.02f, scale: 14, shine: 0.4f);
        var flesh = Skin(new Color(0.26f, 0.31f, 0.17f), new Color(0.72f, 0.68f, 0.48f), new Color(0.20f, 0.24f, 0.13f), 0.3f, 0, marks: 0.6f, scale: 26, shine: 0.3f);
        var root = new Node3D();
        Mats.Part(root, Shapes.Tube([new(0, 0, -0.50f), new(0, 0.03f, -0.36f), new(0, 0.05f, -0.05f), new(0, 0.03f, 0.30f), new(0, 0, 0.56f)], [0.10f, 0.31f, 0.42f, 0.30f, 0.03f], 20, 5, (_, a) => Mathf.Sin(a) > 0 ? Mathf.Lerp(1, 0.52f, Mathf.Sin(a)) : Mathf.Lerp(1, 0.28f, -Mathf.Sin(a))), shell);
        Mats.Part(root, Shapes.Tube([new(0, 0.01f, -0.40f), new(0, 0.03f, -0.56f), new(0, 0.05f, -0.68f), new(0, 0.03f, -0.80f)], [0.09f, 0.075f, 0.098f, 0.045f], 12, 4), flesh);
        foreach (float s in new[] { -1f, 1f }) Mats.Part(root, new SphereMesh { Radius = 0.018f, Height = 0.036f, RadialSegments = 8, Rings = 5 }, Mats.Std(Colors.Black, 0.05f), new Vector3(s * 0.078f, 0.075f, -0.715f));
        flippers = new Node3D[4];
        for (int i = 0; i < 4; i++)
        {
            float s = i % 2 == 0 ? -1 : 1;
            bool front = i < 2;
            var f = flippers[i] = new Node3D { Position = front ? new Vector3(s * 0.27f, 0, -0.30f) : new Vector3(s * 0.19f, -0.01f, 0.38f) };
            root.AddChild(f);
            Mats.Part(f, front
                ? Shapes.Tube([new(0, 0, 0), new(s * 0.22f, 0, -0.06f), new(s * 0.46f, 0, 0.08f), new(s * 0.62f, 0, 0.30f)], [0.085f, 0.105f, 0.085f, 0.015f], 10, 4, (_, a) => Mathf.Lerp(1, 0.22f, Mathf.Abs(Mathf.Sin(a))))
                : Shapes.Tube([new(0, 0, 0), new(s * 0.10f, 0, 0.12f), new(s * 0.16f, 0, 0.26f)], [0.06f, 0.075f, 0.02f], 8, 4, (_, a) => Mathf.Lerp(1, 0.22f, Mathf.Abs(Mathf.Sin(a)))), flesh);
        }
        return root;
    }

    /// <summary>One unit wide: a bell, a frill and trailing arms.</summary>
    public static ArrayMesh Jelly()
    {
        var bell = Shapes.Tube([new(0, 0.62f, 0), new(0, 0.55f, 0), new(0, 0.34f, 0), new(0, 0.08f, 0), new(0, 0.05f, 0), new(0, 0.28f, 0)], [0.10f, 0.52f, 0.92f, 1.0f, 0.90f, 0.60f], 20, 3, (k, a) => 1 + (k is > 0.45f and < 0.8f ? 0.05f * Mathf.Sin(a * 10) : 0));
        return Join(bell, st =>
        {
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.Tau / 12, r = i % 3 == 0 ? 0.22f : 0.82f, len = i % 3 == 0 ? 2.2f : 3.4f - i % 2, w = i % 3 == 0 ? 0.16f : 0.03f;
                var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = new Vector3(-o.Z, 0, o.X) * w;
                Vector3 At(float k) => o * r * (1 - 0.35f * k) + new Vector3(Mathf.Sin(k * 7 + i) * 0.10f, 0.12f - k * len, Mathf.Cos(k * 6 + i) * 0.10f);
                for (int s = 0; s < 6; s++) { float k0 = s / 6f, k1 = (s + 1) / 6f; Fin(st, At(k0) - side * (1 - k0), At(k0) + side * (1 - k0), At(k1) + side * (1 - k1), At(k1) - side * (1 - k1)); }
            }
        });
    }
}

/// <summary>Shoals and jellyfish around the diver. Shoals are only decor: they wander, and part when the player comes.</summary>
public partial class ShoalsView : Node3D
{
    sealed class Shoal
    {
        public required MultiMesh Fish;
        public required MultiMeshInstance3D Node;
        public required ShaderMaterial Skin;
        public required float Pace, Spread;
        public Vector3 At, Heading = Vector3.Forward;
        public float Turn, Phase, Scare;
        public bool Placed;
    }
    readonly List<Shoal> _shoals = [];
    readonly Random _rng = new(7);
    MultiMesh _jellies = null!;
    ShaderMaterial _jellySkin = null!;
    float _pulse;
    float U() => (float)_rng.NextDouble();

    public override void _Ready()
    {
        Mesh slim = SeaLife.Fish(0.24f, 0.45f), tall = SeaLife.Fish(0.55f, 0.28f), big = SeaLife.Fish(0.38f, 0.55f);
        void Add(Mesh mesh, ShaderMaterial skin, int n, float size, float pace, float spread)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = n };
            for (int i = 0; i < n; i++) mm.SetInstanceCustomData(i, new Color(U(), size * (0.8f + U() * 0.4f), U(), U()));
            var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = skin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(-Vector3.One * 12, Vector3.One * 24) };
            AddChild(node);
            _shoals.Add(new Shoal { Fish = mm, Node = node, Skin = skin, Pace = pace, Spread = spread });
        }
        for (int i = 0; i < 3; i++)
            Add(slim, SeaLife.Skin(new Color(0.12f, 0.30f, 0.36f), new Color(0.80f, 0.86f, 0.86f), new Color(0.90f, 0.95f, 0.95f), 0.5f, 0.16f, stripe: 0.8f, shine: 0.75f), 70, 0.24f, 1.5f, 2.6f);
        for (int i = 0; i < 2; i++)
            Add(tall, SeaLife.Skin(new Color(0.93f, 0.62f, 0.12f), new Color(0.95f, 0.86f, 0.60f), new Color(0.10f, 0.14f, 0.20f), 0.5f, 0.12f, stripe: 1, shine: 0.4f), 26, 0.26f, 0.7f, 2.0f);
        Add(slim, SeaLife.Skin(new Color(0.75f, 0.28f, 0.20f), new Color(0.92f, 0.72f, 0.62f), new Color(0.95f, 0.90f, 0.80f), 0.5f, 0.14f, marks: 0.4f, scale: 9), 34, 0.18f, 0.8f, 1.7f);
        Add(big, SeaLife.Skin(new Color(0.20f, 0.20f, 0.14f), new Color(0.58f, 0.55f, 0.44f), new Color(0.38f, 0.34f, 0.24f), 0.5f, 0.10f, marks: 0.6f, scale: 8), 3, 1.05f, 0.45f, 3.2f);

        _jellySkin = SeaLife.Skin(new Color(0.85f, 0.80f, 0.74f), new Color(0.80f, 0.58f, 0.52f), new Color(0.95f, 0.62f, 0.50f), 1, 0, split: 0.2f, shine: 0.6f, pulse: 0.13f);
        _jellies = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = SeaLife.Jelly(), InstanceCount = 36, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D { Multimesh = _jellies, MaterialOverride = _jellySkin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new Vector3(-1e5f, -60, -1e5f), new Vector3(2e5f, 60, 2e5f)) });
    }

    World _land = null!;

    public void Sync(World w, Vector3 cam, float dt)
    {
        _land = w;
        _pulse = (_pulse + dt * 2.1f) % Mathf.Tau;
        _jellySkin.SetShaderParameter("phase", _pulse);
        int n = 0, cx = Mathf.FloorToInt(cam.X / Jellies.Cell), cz = Mathf.FloorToInt(cam.Z / Jellies.Cell);
        for (int x = cx - 2; x <= cx + 2; x++)
            for (int z = cz - 2; z <= cz + 2; z++)
                if (Jellies.InCell(x, z, w.Time) is { } j && !w.Island.Covers(j.Position.X, j.Position.Z))
                {
                    float lean = Mathf.Sin((float)(w.Time * 0.4 % Mathf.Tau) + j.Id) * 0.18f;
                    _jellies.SetInstanceTransform(n, new Transform3D(new Basis(Vector3.Right, lean).Scaled(Vector3.One * j.Size), j.Position.G()));
                    _jellies.SetInstanceCustomData(n++, new Color(Mathf.PosMod(j.Id * 0.37f, 1), 0, 0));
                }
        _jellies.VisibleInstanceCount = n;

        foreach (var s in _shoals)
        {
            if (!s.Placed || new Vector2(s.At.X - cam.X, s.At.Z - cam.Z).Length() > 58) Place(s, cam);
            Swim(s, cam, dt);
        }
    }

    /// <summary>Appears at the limit of what the water lets through.</summary>
    void Place(Shoal s, Vector3 cam)
    {
        float a = U() * Mathf.Tau, d = s.Placed ? 46 : 8 + U() * 34, x = cam.X + Mathf.Cos(a) * d, z = cam.Z + Mathf.Sin(a) * d, floor = _land.GroundAt(x, z);
        s.At = new Vector3(x, Mathf.Min(Mathf.Max(floor + 1.5f + U() * 5, -24), -1.4f), z);
        s.Heading = new Vector3(-Mathf.Cos(a), 0, -Mathf.Sin(a)).Rotated(Vector3.Up, U() * 2 - 1);
        s.Placed = true;
    }

    void Swim(Shoal s, Vector3 cam, float dt)
    {
        s.Scare = Mathf.MoveToward(s.Scare, s.At.DistanceTo(cam) < 4.5f ? 1 : 0, dt * (s.At.DistanceTo(cam) < 4.5f ? 3 : 0.5f));
        s.Turn = Mathf.Clamp(s.Turn + (U() - 0.5f) * dt * 2, -0.35f, 0.35f);
        s.Heading = s.Heading.Rotated(Vector3.Up, s.Turn * dt);
        var away = (s.At - cam) with { Y = 0 };
        if (s.Scare > 0 && away.LengthSquared() > 0.01f) s.Heading = s.Heading.Lerp(away.Normalized(), s.Scare * dt * 2.5f);
        // Keeps to the water: above the ground ahead, under the surface.
        var ahead = s.At + s.Heading * 5;
        float low = Mathf.Max(_land.GroundAt(ahead.X, ahead.Z), _land.GroundAt(s.At.X, s.At.Z)) + 1.6f;
        low = Mathf.Min(low, -1.2f); // under the sand of the beach: out of sight
        float want = Mathf.Clamp(s.At.Y, low, Mathf.Max(low + 0.5f, Mathf.Min(low + 7, -2.2f)));
        s.Heading = (s.Heading with { Y = Mathf.Clamp((want - s.At.Y) * 0.5f, -0.6f, 0.6f) }).Normalized();
        float pace = s.Pace * (1 + s.Scare * 2.2f);
        s.At += s.Heading * pace * dt;
        s.Phase = (s.Phase + dt * (5 + pace * 4)) % (Mathf.Tau * 100);
        s.Skin.SetShaderParameter("phase", s.Phase % Mathf.Tau);
        s.Node.GlobalPosition = s.At;
        float t = s.Phase * 0.05f;
        for (int i = 0; i < s.Fish.InstanceCount; i++)
        {
            var c = s.Fish.GetInstanceCustomData(i);
            float a = c.R * Mathf.Tau, b = c.B * Mathf.Tau, g = c.A * Mathf.Tau;
            var o = new Vector3(Mathf.Sin(a * 3 + t * 0.7f), Mathf.Sin(b * 2 + t * 0.5f) * 0.5f, Mathf.Cos(g + t * 0.4f + a)) * s.Spread * (0.35f + c.B * 0.65f) * (1 + s.Scare * 0.5f);
            // Each one keeps its distance from the diver.
            var gap = s.At + o - cam;
            if (gap.Length() < 1.6f) o += gap.Normalized() * (1.6f - gap.Length());
            var basis = Basis.LookingAt(s.Heading.Rotated(Vector3.Up, Mathf.Sin(t * 1.3f + a * 2) * 0.28f), Vector3.Up);
            s.Fish.SetInstanceTransform(i, new Transform3D(basis.Scaled(Vector3.One * c.G), o));
        }
    }
}
