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

    public override void _Ready()
    {
        _skin.SetShaderParameter("skin_normal", Models.Tex("shark/normal.jpg"));
        _skin.SetShaderParameter("noise", Mats.Noise);
        AddChild(new MeshInstance3D { Mesh = Models.MeshOf("res://assets/polyhaven/shark/shark.glb"), MaterialOverride = _skin, ExtraCullMargin = 1 });
        // Eyes: the statue's are only carved.
        foreach (float side in new[] { -1f, 1f })
            Mats.Part(this, new SphereMesh { Radius = 0.022f, Height = 0.044f, RadialSegments = 10, Rings = 6 }, Mats.Std(new Color(0.01f, 0.01f, 0.012f), 0.1f), new Vector3(side * 0.128f, 0.0f, -1.13f));
    }

    public void Sync(Shark s, float dt)
    {
        bool biting = s.State == SharkState.Bite;
        float speed = s.Velocity.Length();
        _phase = (_phase + dt * (biting ? 13 : 2.2f + speed * 1.7f)) % Mathf.Tau;
        _swing = Mathf.Lerp(_swing, biting ? 1.0f : 0.55f + speed * 0.09f, dt * 3);
        _skin.SetShaderParameter("phase", _phase);
        _skin.SetShaderParameter("swing", _swing);
        var h = s.Heading.G();
        var basis = Basis.LookingAt(h, Mathf.Abs(h.Y) > 0.95f ? Vector3.Forward : Vector3.Up);
        if (biting) basis *= new Basis(Vector3.Back, Mathf.Sin(_phase) * 0.22f);
        Transform = new Transform3D(basis, s.Position.G());
    }
}

/// <summary>Gulls and rays.</summary>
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

    public void Sync(World w, float dt)
    {
        foreach (var a in w.Fauna.Animals)
        {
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

/// <summary>Sand, rocks and weed under the raft. Follows the camera; everything is placed from world coordinates.</summary>
public partial class SeabedView : Node3D
{
    const float Cell = 7;
    const int Reach = 7;
    readonly ShaderMaterial _sand = new() { Shader = GD.Load<Shader>("res://shaders/seabed.gdshader") };
    readonly ShaderMaterial _weed = new() { Shader = GD.Load<Shader>("res://shaders/weed.gdshader") };
    MeshInstance3D _floor = null!;
    MultiMesh _rocks = null!, _weeds = null!;
    Vector2I _at = new(int.MinValue, 0);

    public override void _Ready()
    {
        _sand.SetShaderParameter("sand_diff", Models.Tex("sand/diff.jpg"));
        _sand.SetShaderParameter("sand_nor", Models.Tex("sand/nor.jpg"));
        _sand.SetShaderParameter("noise", Mats.Noise);
        AddChild(_floor = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(280, 280), SubdivideWidth = 139, SubdivideDepth = 139 }, MaterialOverride = _sand,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new Vector3(-140, -22, -140), new Vector3(280, 14, 280)),
        });
        var stone = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.36f, 0.33f, 0.29f), Roughness = 1, Uv1Triplanar = true, Uv1Scale = Vector3.One * 0.8f, AlbedoTexture = Models.Tex("sand/diff.jpg"),
            NormalEnabled = true, NormalTexture = Models.Tex("sand/nor.jpg"), NormalScale = 1.5f,
        };
        _rocks = Many(Rock(), stone);
        _weeds = Many(Weed(), _weed);
    }

    MultiMesh Many(Mesh mesh, Material mat)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = (2 * Reach + 1) * (2 * Reach + 1) * 3 };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true,
            CustomAabb = new Aabb(new Vector3(-1e5f, -25, -1e5f), new Vector3(2e5f, 25, 2e5f)),
        });
        return mm;
    }

    static ArrayMesh Rock()
    {
        var noise = new FastNoiseLite { Frequency = 0.9f, Seed = 4, FractalOctaves = 3 };
        var st = new SurfaceTool();
        st.CreateFrom(new SphereMesh { Radius = 1, Height = 2, RadialSegments = 20, Rings = 12 }, 0);
        var data = new MeshDataTool();
        data.CreateFromSurface(st.Commit(), 0);
        for (int i = 0; i < data.GetVertexCount(); i++)
        {
            var v = data.GetVertex(i);
            data.SetVertex(i, v * (1 + noise.GetNoise3Dv(v * 1.2f) * 0.75f) * new Vector3(1, 0.62f, 0.85f));
        }
        var mesh = new ArrayMesh();
        data.CommitToSurface(mesh);
        st.Clear();
        st.CreateFrom(mesh, 0);
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>A tuft of ribbons, one unit tall.</summary>
    static ArrayMesh Weed()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int n = 0;
        for (int b = 0; b < 7; b++)
        {
            float a = b * 2.4f, r = 0.05f + b * 0.018f, tall = 0.55f + (b * 37 % 10) * 0.045f;
            var o = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            var side = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
            for (int i = 0; i <= 6; i++)
            {
                float k = i / 6f, w = 0.022f * (1 - k * k);
                foreach (float s in new[] { -1f, 1f }) { st.SetUV(new Vector2(s * 0.5f + 0.5f, k)); st.AddVertex(o * (1 + k * 1.5f) + side * s * w + Vector3.Up * k * tall); }
                if (i < 6) foreach (int v in new[] { 0, 1, 2, 2, 1, 3 }) st.AddIndex(n + i * 2 + v);
            }
            n += 14;
        }
        st.GenerateNormals();
        return st.Commit();
    }

    public void Sync(Vector3 cam, float time)
    {
        _sand.SetShaderParameter("caustic_time", time);
        _weed.SetShaderParameter("time", time);
        _floor.GlobalPosition = new Vector3(Mathf.Snapped(cam.X, 2f), 0, Mathf.Snapped(cam.Z, 2f));
        var at = new Vector2I(Mathf.FloorToInt(cam.X / Cell), Mathf.FloorToInt(cam.Z / Cell));
        if (at == _at) return;
        _at = at;
        int rock = 0, weed = 0;
        for (int x = at.X - Reach; x <= at.X + Reach; x++)
            for (int z = at.Y - Reach; z <= at.Y + Reach; z++)
            {
                var rng = new Random(HashCode(x, z));
                float U() => (float)rng.NextDouble();
                bool reef = U() < 0.45f;
                Transform3D Place(float size, Vector3 squash)
                {
                    float px = (x + U()) * Cell, pz = (z + U()) * Cell;
                    return new Transform3D(new Basis(Vector3.Up, U() * Mathf.Tau).Scaled(squash * size), new Vector3(px, Rado.Sim.Sea.Seabed.HeightAt(px, pz) - 0.05f, pz));
                }
                for (int i = 0; i < 3; i++) if (reef && U() < 0.6f) _rocks.SetInstanceTransform(rock++, Place(0.25f + U() * U() * 1.6f, Vector3.One));
                for (int i = 0; i < 3; i++) if (U() < (reef ? 0.8f : 0.2f)) { float s = 1 + U() * 3; _weeds.SetInstanceTransform(weed++, Place(s, new Vector3(1.3f / Mathf.Sqrt(s), 1, 1.3f / Mathf.Sqrt(s)))); }
            }
        _rocks.VisibleInstanceCount = rock;
        _weeds.VisibleInstanceCount = weed;
    }

    static int HashCode(int x, int z) => unchecked(x * 73856093 ^ z * 19349663);
}
