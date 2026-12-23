using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

public partial class SharkView : Node3D
{
    readonly ShaderMaterial _skin = new() { Shader = GD.Load<Shader>("res://shaders/shark.gdshader") };
    float _phase, _swing = 1;
    SharkKind? _kind;
    readonly Node3D[] _eyes = new Node3D[2];
    /// <summary>Set for a dead one, belly up: nothing moves it but the sea.</summary>
    public SharkKind? Lying { get; init; }

    public override void _Ready()
    {
        _skin.SetShaderParameter("skin_normal", Models.Tex("shark/normal.jpg"));
        _skin.SetShaderParameter("noise", Mats.Noise);
        AddChild(new MeshInstance3D { Mesh = Models.MeshOf("res://assets/polyhaven/shark/shark.glb"), MaterialOverride = _skin, ExtraCullMargin = 1 });
        // Eyes: the statue's are only carved.
        foreach (float side in new[] { -1f, 1f })
            AddChild(_eyes[side < 0 ? 0 : 1] = new Node3D());
        foreach (float side in new[] { -1f, 1f })
            Mats.Part(_eyes[side < 0 ? 0 : 1], new SphereMesh { Radius = 0.022f, Height = 0.044f, RadialSegments = 10, Rings = 6 }, Mats.Std(new Color(0.01f, 0.01f, 0.012f), 0.1f));
        if (Lying is not { } dead) return;
        Dress(dead);
        // Pale, but not a lantern: the sun falls straight on it.
        _skin.SetShaderParameter("belly", _skin.GetShaderParameter("belly").AsVector3() * 0.62f);
        _skin.SetShaderParameter("phase", 0.7f);
        _skin.SetShaderParameter("swing", 0.35f);
        float size = SharkTraits.Of(dead).Size;
        (Scale, RotationDegrees, Position) = (Vector3.One * size, new Vector3(3, 0, 122), new Vector3(0, -0.18f * (size - 0.45f), 0));
    }

    /// <summary>One sculpted body, reshaped and repainted by its shader.</summary>
    void Dress(SharkKind kind)
    {
        _kind = kind;
        var (dark, light, belly, girth, hammer, stripes, fin) = kind switch
        {
            SharkKind.Hammerhead => (new Vector3(0.050f, 0.050f, 0.040f), new Vector3(0.120f, 0.115f, 0.090f), new Vector3(0.54f, 0.54f, 0.50f), 0.98f, 1f, 0f, 1.45f),
            SharkKind.Tiger => (new Vector3(0.040f, 0.048f, 0.040f), new Vector3(0.130f, 0.145f, 0.115f), new Vector3(0.55f, 0.55f, 0.46f), 1.14f, 0f, 1f, 1f),
            SharkKind.White => (new Vector3(0.050f, 0.056f, 0.062f), new Vector3(0.115f, 0.125f, 0.135f), new Vector3(0.70f, 0.71f, 0.69f), 1.26f, 0f, 0f, 1.12f),
            _ => (new Vector3(0.012f, 0.026f, 0.042f), new Vector3(0.032f, 0.062f, 0.092f), new Vector3(0.50f, 0.54f, 0.54f), 1f, 0f, 0f, 1f),
        };
        foreach (var (k, v) in new (string, Variant)[] { ("back_dark", dark), ("back_light", light), ("belly", belly), ("girth", girth), ("hammer", hammer), ("stripes", stripes), ("fin", fin) }) _skin.SetShaderParameter(k, v);
        for (int i = 0; i < 2; i++) _eyes[i].Position = hammer > 0 ? new Vector3((i * 2 - 1) * 0.440f, 0.0f, -1.17f) : new Vector3((i * 2 - 1) * 0.128f * girth, 0, -1.13f);
    }

    public void Sync(Shark s, float dt)
    {
        Visible = s.State != SharkState.Dead;
        if (_kind != s.Kind) Dress(s.Kind);
        bool biting = s.State == SharkState.Bite;
        float speed = s.Velocity.Length();
        _phase = (_phase + dt * (biting ? 13 : 2.2f + speed * 1.7f)) % Mathf.Tau;
        _swing = Mathf.Lerp(_swing, biting ? 1.0f : 0.55f + speed * 0.09f, dt * 3);
        _skin.SetShaderParameter("phase", _phase);
        _skin.SetShaderParameter("swing", _swing);
        var h = s.Heading.G();
        var basis = Basis.LookingAt(h, Mathf.Abs(h.Y) > 0.95f ? Vector3.Forward : Vector3.Up);
        if (biting) basis *= new Basis(Vector3.Back, Mathf.Sin(_phase) * 0.22f);
        Transform = new Transform3D(basis.Scaled(Vector3.One * s.Traits.Size), s.Position.G());
    }
}

/// <summary>Gulls, rays, the turtle and the whale.</summary>
public partial class AnimalsView : Node3D
{
    sealed class Body
    {
        public required Node3D Root;
        public required MeshInstance3D Wings;
        public required ShaderMaterial Skin;
        public Node3D? Legs;
        public float Beat, Yaw;
    }
    readonly Dictionary<int, Body> _bodies = [];
    sealed class Swimmer { public required Node3D Root; public List<ShaderMaterial> Skins = []; public Node3D[] Flippers = []; public WhaleKind Whale; public Vector3 Hole; public GpuParticles3D? Breath; public float Blow = 1; public float Phase, Yaw; }
    readonly Dictionary<int, Swimmer> _swimmers = [];
    /// <summary>One of each kind: there is never more than one whale around.</summary>
    readonly Dictionary<WhaleKind, Swimmer> _whales = [];

    Swimmer NewWhale(WhaleKind kind)
    {
        var b = new Swimmer { Root = Whales.Of(kind, out var skins, out var hole), Skins = skins, Hole = hole, Whale = kind, Breath = Whales.Breath(kind) };
        AddChild(b.Breath);
        AddChild(b.Root);
        return b;
    }

    int _curtain = 5;
    /// <summary>All of them drawn for a few frames, too small to be seen, then put aside until their turn.</summary>
    void Curtain()
    {
        if (_curtain == 0) return;
        if (_whales.Count == 0) Rehearse();
        _curtain--;
        var cam = GetViewport().GetCamera3D();
        foreach (var root in _spare.Select(s => s.Root).Concat(_whales.Values.Except(_swimmers.Values).Select(s => s.Root)))
        {
            root.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * (_curtain > 0 ? 1e-3f : 1)), cam.GlobalPosition - cam.GlobalBasis.Z * 0.5f);
            root.Visible = _curtain > 0;
        }
    }

    void SyncSwimmer(Animal a, float dt)
    {
        bool whale = a.Kind == AnimalKind.Whale;
        if (!_swimmers.TryGetValue(a.Id, out var b) || whale && b.Whale != a.Whale)
        {
            if (b != null) b.Root.Visible = false;
            if (whale) b = _whales[a.Whale];
            else { b = new Swimmer { Root = SeaLife.Turtle(out var f), Flippers = f }; AddChild(b.Root); }
            _swimmers[a.Id] = b;
        }
        b.Root.Visible = a.State != AnimalState.Away;
        if (!b.Root.Visible) return;
        var v = a.Velocity.G();
        float speed = v.Length(), flat = new Vector2(v.X, v.Z).Length();
        if (flat > 0.05f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z), Mathf.Min(1, dt * (whale ? 0.8f : 2)));
        b.Phase = (b.Phase + dt * (whale ? a.Whale == WhaleKind.Orca ? 2.6f : a.Whale == WhaleKind.Blue ? 1.0f : 1.25f : 1.4f + speed * 1.2f)) % Mathf.Tau;
        for (int i = 0; i < b.Skins.Count; i++) b.Skins[i].SetShaderParameter("phase", b.Phase - i / 4 * 1.3f);
        for (int i = 0; i < b.Flippers.Length; i++)
        {
            float s = i % 2 == 0 ? -1 : 1, p = b.Phase - (i < 2 ? 0 : 1.6f);
            // Down and back together, then a slow return.
            b.Flippers[i].Rotation = i < 2 ? new Vector3(Mathf.Cos(p) * 0.35f, s * Mathf.Sin(p) * -0.30f, s * Mathf.Sin(p) * 0.75f) : new Vector3(0, s * Mathf.Sin(p) * 0.25f, s * Mathf.Sin(p) * 0.25f);
        }
        b.Root.Transform = new Transform3D(new Basis(Vector3.Up, b.Yaw) * new Basis(Vector3.Right, Mathf.Atan2(v.Y, flat + 0.2f) * 0.8f), a.Position.G());
        if (b.Breath == null || a.Position.Y < -3.2f || a.State == AnimalState.Away || (b.Blow -= dt) > 0) return;
        b.Blow = a.Whale == WhaleKind.Orca ? 4.5f : 8;
        b.Breath.GlobalTransform = new Transform3D(new Basis(Vector3.Up, b.Yaw), b.Root.Transform * b.Hole);
        b.Breath.GlobalPosition = b.Breath.GlobalPosition with { Y = Mathf.Max(b.Breath.GlobalPosition.Y, 0.1f) };
        b.Breath.Restart();
        Blew?.Invoke(b.Breath.GlobalPosition);
    }

    /// <summary>A whale breathes out, there.</summary>
    public event Action<Vector3>? Blew;

    public void Sync(World w, float dt)
    {
        Curtain();
        SyncLand(w, dt);
        SyncWatch(w, dt);
        foreach (var a in w.Fauna.Animals)
        {
            if (LandLife.Lives(a.Kind)) continue;
            if (a.Kind is AnimalKind.Turtle or AnimalKind.Whale) { SyncSwimmer(a, dt); continue; }
            if (!_bodies.TryGetValue(a.Id, out var b)) _bodies[a.Id] = b = a.Kind == AnimalKind.Ray ? Ray() : Gull();
            var v = a.Velocity.G();
            bool still = a.State is AnimalState.OnCrate or AnimalState.OnRaft;
            float speed = v.Length();
            if (!still && new Vector2(v.X, v.Z).Length() > 0.2f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z), Mathf.Min(1, dt * 4));
            float pitch = still ? 0 : Mathf.Atan2(v.Y, new Vector2(v.X, v.Z).Length() + 0.3f) * 0.6f;
            bool ray = a.Kind == AnimalKind.Ray;
            // Gulls beat when climbing or slow, and glide otherwise.
            float effort = ray ? 1 : Mathf.Clamp(0.25f + v.Y * 0.5f + (6 - speed) * 0.12f, 0.12f, 1);
            b.Beat = (b.Beat + dt * (ray ? 2.6f : 9 + effort * 5)) % Mathf.Tau;
            b.Skin.SetShaderParameter("beat", b.Beat);
            b.Skin.SetShaderParameter("power", still ? 0f : ray ? 0.38f : effort * 0.62f);
            b.Wings.Scale = still ? new Vector3(0.20f, 1, 1.35f) : Vector3.One;
            if (b.Legs != null) b.Legs.Visible = still;
            b.Root.Transform = new Transform3D(new Basis(Vector3.Up, b.Yaw) * new Basis(Vector3.Right, pitch), a.Position.G() + (still ? Vector3.Up * 0.15f : Vector3.Zero));
        }
    }

    /// <summary>Thin sheet across X; edge(s) gives front and back z at |x| = s of the half span.</summary>
    static ArrayMesh Sheet(float half, Func<float, (float front, float back)> edge, float camber)
    {
        const int nx = 24, nz = 5;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float x = 2f * i / nx - 1, k = (float)j / nz;
                var (f, b) = edge(Mathf.Abs(x));
                st.AddVertex(new Vector3(x * half, camber * Mathf.Sin(k * Mathf.Pi) * (1 - Mathf.Abs(x)), Mathf.Lerp(f, b, k)));
            }
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                int a = i * (nz + 1) + j, b = a + 1, c = a + nz + 1, d = c + 1;
                foreach (int v in new[] { a, c, b, b, c, d }) st.AddIndex(v);
            }
        st.GenerateNormals();
        return st.Commit();
    }

    static ShaderMaterial Skin(Color back, Color belly, Color tip, float tipFrom, float half, float lag)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/wing.gdshader") };
        m.SetShaderParameter("back", back);
        m.SetShaderParameter("belly", belly);
        m.SetShaderParameter("tip", tip);
        m.SetShaderParameter("tip_from", tipFrom);
        m.SetShaderParameter("half_span", half);
        m.SetShaderParameter("lag", lag);
        return m;
    }

    Body Gull()
    {
        var root = new Node3D();
        AddChild(root);
        var white = Mats.Std(new Color(0.93f, 0.93f, 0.90f), 0.8f);
        Mats.Part(root, Shapes.Tube([new(0, 0, 0.27f), new(0, 0, 0.12f), new(0, -0.01f, -0.04f), new(0, 0.03f, -0.15f), new(0, 0.055f, -0.22f)],
            [0.012f, 0.055f, 0.075f, 0.045f, 0.040f], 14), white);
        Mats.Part(root, Mats.Cyl(0.013f, 0.075f, 8, 0.003f), Mats.Std(new Color(0.93f, 0.66f, 0.12f), 0.5f), new Vector3(0, 0.048f, -0.285f), new Vector3(-95, 0, 0));
        foreach (float s in new[] { -1f, 1f })
            Mats.Part(root, new SphereMesh { Radius = 0.007f, Height = 0.014f, RadialSegments = 8, Rings = 4 }, Mats.Std(Colors.Black, 0.1f), new Vector3(s * 0.031f, 0.068f, -0.235f));
        Mats.Part(root, Mats.Box(0.10f, 0.008f, 0.14f), white, new Vector3(0, 0.005f, 0.31f));
        var skin = Skin(new Color(0.55f, 0.60f, 0.65f), new Color(0.92f, 0.92f, 0.90f), new Color(0.05f, 0.05f, 0.06f), 0.80f, 0.62f, 1.4f);
        var wings = Mats.Part(root, Sheet(0.62f, s => (-0.10f + 0.10f * s - 0.12f * s * (1 - s), 0.10f + 0.10f * s - 0.13f * s * s), 0.018f), skin, new Vector3(0, 0.045f, 0.01f));
        var legs = new Node3D();
        root.AddChild(legs);
        foreach (float s in new[] { -1f, 1f }) Mats.Part(legs, Mats.Cyl(0.006f, 0.1f, 6), Mats.Std(new Color(0.85f, 0.55f, 0.35f)), new Vector3(s * 0.03f, -0.11f, 0));
        return new Body { Root = root, Wings = wings, Skin = skin, Legs = legs };
    }

    Body Ray()
    {
        var root = new Node3D();
        AddChild(root);
        var back = new Color(0.07f, 0.10f, 0.13f);
        var skin = Skin(back, new Color(0.80f, 0.82f, 0.80f), back.Darkened(0.4f), 0.9f, 1.05f, 1.9f);
        var wings = Mats.Part(root, Sheet(1.05f, s => (-0.52f + 0.55f * Mathf.Pow(s, 1.4f), 0.45f - 0.36f * Mathf.Sqrt(s)), 0.05f), skin);
        Mats.Part(root, Shapes.Tube([new(0, 0, -0.55f), new(0, 0.02f, -0.2f), new(0, 0.02f, 0.2f), new(0, 0, 0.5f)], [0.07f, 0.115f, 0.09f, 0.02f], 12), Mats.Std(back, 0.5f));
        Mats.Part(root, Shapes.Tube([new(0, 0, 0.45f), new(0, 0.02f, 0.9f), new(0, 0, 1.5f)], [0.02f, 0.011f, 0.004f], 6), Mats.Std(back, 0.5f));
        foreach (float s in new[] { -1f, 1f }) // horns
            Mats.Part(root, Shapes.Tube([new(s * 0.13f, 0, -0.45f), new(s * 0.15f, -0.01f, -0.58f), new(s * 0.11f, -0.02f, -0.68f)], [0.03f, 0.025f, 0.010f], 8), Mats.Std(back, 0.5f));
        return new Body { Root = root, Wings = wings, Skin = skin };
    }
}
