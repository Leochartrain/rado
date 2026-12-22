using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Shared provisional materials (grey-box phase).</summary>
public static class Mats
{
    public static readonly NoiseTexture2D Noise = new()
    {
        Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
        Noise = new FastNoiseLite { Frequency = 0.012f, FractalOctaves = 5 },
    };

    static readonly Shader PlankShader = GD.Load<Shader>("res://shaders/planks.gdshader");

    public static ShaderMaterial Planks(float width, bool alongX = true, float wet = 0.15f, Color? dry = null)
    {
        var m = new ShaderMaterial { Shader = PlankShader };
        m.SetShaderParameter("noise", Noise);
        m.SetShaderParameter("plank_width", width);
        m.SetShaderParameter("along_x", alongX ? 1f : 0f);
        m.SetShaderParameter("wet", wet);
        if (dry is { } c) m.SetShaderParameter("dry", c);
        return m;
    }

    public static StandardMaterial3D Std(Color c, float rough = 0.8f, float metal = 0f, float alpha = 1f) => new()
    {
        AlbedoColor = c with { A = alpha }, Roughness = rough, Metallic = metal,
        Transparency = alpha < 1 ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
    };

    public static readonly StandardMaterial3D Rope = Std(new Color(0.62f, 0.50f, 0.32f), 0.95f);
    public static readonly StandardMaterial3D Brass = Std(new Color(0.72f, 0.52f, 0.22f), 0.35f, 0.9f);
    public static readonly StandardMaterial3D Iron = Std(new Color(0.22f, 0.20f, 0.19f), 0.55f, 0.8f);
    public static readonly StandardMaterial3D Canvas = Std(new Color(0.86f, 0.55f, 0.12f), 0.6f);
    public static readonly StandardMaterial3D Glass = Std(new Color(0.45f, 0.75f, 0.66f), 0.08f, 0f, 0.55f);
    public static readonly StandardMaterial3D Cork = Std(new Color(0.66f, 0.47f, 0.30f), 0.95f);

    public static MeshInstance3D Part(Node parent, Mesh mesh, Material mat, Vector3 pos = default, Vector3 rotDeg = default)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = pos, RotationDegrees = rotDeg };
        parent.AddChild(mi);
        return mi;
    }

    public static CylinderMesh Cyl(float r, float h, int seg = 12, float? top = null) =>
        new() { BottomRadius = r, TopRadius = top ?? r, Height = h, RadialSegments = seg, Rings = 1 };

    public static BoxMesh Box(float x, float y, float z) => new() { Size = new Vector3(x, y, z) };
}

/// <summary>Hex tiles, lashings, floats, stations, lantern post and the "Rado" name board.</summary>
public partial class RaftView : Node3D
{
    readonly Dictionary<Hex, Node3D> _tiles = [];
    readonly Dictionary<Hex, Station> _stations = [];
    OmniLight3D _lantern = null!;
    StandardMaterial3D _flame = null!;
    static readonly CylinderMesh Deck = Mats.Cyl(Hex.Size * 0.985f, 0.10f, 6);
    static readonly ShaderMaterial[] DeckMats =
        [Mats.Planks(0.17f), Mats.Planks(0.2f, false, 0.25f), Mats.Planks(0.15f, true, 0.1f, new Color(0.5f, 0.44f, 0.37f))];

    public override void _Ready()
    {
        // Post on the back corner of the first tile, with lantern and hand-painted board.
        var post = new Node3D { Position = new Vector3(-0.42f, 0, 0.30f) };
        AddChild(post);
        Mats.Part(post, Mats.Cyl(0.045f, 2.3f, 8, 0.035f), Mats.Planks(0.09f, false), new Vector3(0, 1.15f, 0));
        Mats.Part(post, Mats.Cyl(0.02f, 0.4f, 6), Mats.Iron, new Vector3(0.18f, 2.2f, 0), new Vector3(0, 0, 90));
        Mats.Part(post, Mats.Cyl(0.075f, 0.03f, 12), Mats.Brass, new Vector3(0.34f, 1.90f, 0));
        Mats.Part(post, Mats.Cyl(0.075f, 0.05f, 12, 0.03f), Mats.Brass, new Vector3(0.34f, 2.11f, 0));
        _flame = new StandardMaterial3D { AlbedoColor = new Color(1, 0.8f, 0.5f), EmissionEnabled = true, Emission = new Color(1, 0.62f, 0.25f) };
        Mats.Part(post, Mats.Cyl(0.05f, 0.16f, 10), _flame, new Vector3(0.34f, 2.0f, 0));
        _lantern = new OmniLight3D { Position = new Vector3(0.34f, 2.0f, 0), LightColor = new Color(1, 0.66f, 0.33f), OmniRange = 9, ShadowEnabled = false };
        post.AddChild(_lantern);

        var board = Mats.Part(post, Mats.Box(0.62f, 0.2f, 0.03f), Mats.Planks(0.2f), new Vector3(0.02f, 1.35f, -0.06f), new Vector3(0, 0, -4));
        foreach (float side in new[] { -1f, 1f })
            board.AddChild(new Label3D
            {
                Text = "Rado", FontSize = 72, PixelSize = 0.0022f, Modulate = new Color(0.95f, 0.91f, 0.8f), OutlineSize = 0, Shaded = true,
                Position = new Vector3(0, 0, side * 0.018f), RotationDegrees = new Vector3(0, side < 0 ? 180 : 0, 0),
            });
    }

    public void SetNight(float night)
    {
        _lantern.LightEnergy = night * 2.2f;
        _flame.EmissionEnergyMultiplier = 0.3f + night * 4f;
    }

    public void Sync(Raft raft)
    {
        Transform = new Transform3D(new Basis(raft.Rotation.G()), raft.Position.G());
        foreach (var (hex, tile) in raft.Tiles)
        {
            if (!_tiles.TryGetValue(hex, out var node)) _tiles[hex] = node = BuildTile(hex);
            if (tile.Station != _stations.GetValueOrDefault(hex))
            {
                _stations[hex] = tile.Station;
                BuildStation(node, tile.Station);
            }
        }
    }

    Node3D BuildTile(Hex hex)
    {
        var l = hex.ToLocal();
        var node = new Node3D { Position = new Vector3(l.X, 0, l.Y) };
        AddChild(node);
        int v = Mathf.PosMod(hex.Q * 7 + hex.R * 13, 3);
        Mats.Part(node, Deck, DeckMats[v], new Vector3(0, -0.05f, 0));
        // Two beams, lashings at three corners, and a mix of cork, keg and blown-glass floats.
        Mats.Part(node, Mats.Box(1.1f, 0.09f, 0.1f), DeckMats[(v + 1) % 3], new Vector3(0, -0.14f, -0.28f));
        Mats.Part(node, Mats.Box(1.1f, 0.09f, 0.1f), DeckMats[(v + 1) % 3], new Vector3(0, -0.14f, 0.28f));
        for (int i = 0; i < 3; i++)
        {
            float a = Mathf.DegToRad(30 + i * 120);
            Mats.Part(node, new TorusMesh { InnerRadius = 0.05f, OuterRadius = 0.085f, Rings = 12, RingSegments = 6 }, Mats.Rope,
                new Vector3(Mathf.Cos(a) * 0.6f, -0.04f, Mathf.Sin(a) * 0.6f), new Vector3(90, -Mathf.RadToDeg(a) + 90, 0));
        }
        switch (v)
        {
            case 0: Mats.Part(node, Mats.Cyl(0.2f, 0.95f, 14), Mats.Planks(0.1f), new Vector3(0, -0.36f, 0), new Vector3(0, 0, 90)); break;
            case 1: Mats.Part(node, Mats.Box(0.9f, 0.26f, 0.7f), Mats.Cork, new Vector3(0, -0.32f, 0)); break;
            default:
                foreach (float x in new[] { -0.26f, 0.26f })
                    Mats.Part(node, new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 16, Rings = 8 }, Mats.Glass, new Vector3(x, -0.36f, 0));
                break;
        }
        return node;
    }

    static void BuildStation(Node3D tile, Station s)
    {
        if (s == Station.SolarStill)
        {
            Mats.Part(tile, Mats.Box(0.6f, 0.22f, 0.5f), Mats.Planks(0.11f), new Vector3(0, 0.11f, 0));
            Mats.Part(tile, Mats.Cyl(0.2f, 0.08f, 18), Mats.Brass, new Vector3(0, 0.26f, 0));
            Mats.Part(tile, Mats.Cyl(0.22f, 0.3f, 18, 0.02f), Mats.Glass, new Vector3(0, 0.45f, 0));
            Mats.Part(tile, Mats.Cyl(0.015f, 0.35f, 8), Mats.Brass, new Vector3(0.27f, 0.32f, 0), new Vector3(0, 0, 50));
            Mats.Part(tile, Mats.Cyl(0.06f, 0.16f, 12), Mats.Glass, new Vector3(0.40f, 0.1f, 0));
        }
        else if (s == Station.Net)
        {
            foreach (float x in new[] { -0.5f, 0.5f })
                Mats.Part(tile, Mats.Cyl(0.03f, 1.0f, 8), Mats.Planks(0.06f, false), new Vector3(x, 0.45f, 0.2f), new Vector3(12, 0, 0));
            for (int i = 0; i < 6; i++)
            {
                Mats.Part(tile, Mats.Cyl(0.008f, 1.0f, 5), Mats.Rope, new Vector3(0, 0.12f + i * 0.15f, 0.13f + i * 0.03f), new Vector3(0, 0, 90));
                Mats.Part(tile, Mats.Cyl(0.008f, 0.85f, 5), Mats.Rope, new Vector3(-0.42f + i * 0.168f, 0.48f, 0.2f), new Vector3(12, 0, 0));
            }
        }
    }
}

/// <summary>One node per floating debris, created and freed as the sim list changes.</summary>
public partial class DebrisView : Node3D
{
    readonly Dictionary<int, Node3D> _nodes = [];

    public void Sync(World w)
    {
        var alive = new HashSet<int>();
        foreach (var d in w.Debris)
        {
            alive.Add(d.Id);
            if (!_nodes.TryGetValue(d.Id, out var n))
            {
                n = Build(d.Kind);
                AddChild(n);
                _nodes[d.Id] = n;
            }
            var up = w.Waves.NormalAt(d.Position.X, d.Position.Z, w.Time, 0.6f).G();
            var tilt = new Basis(new Quaternion(Vector3.Up, up));
            n.Transform = new Transform3D(tilt * new Basis(Vector3.Up, d.Yaw), d.Position.G());
        }
        foreach (int id in _nodes.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            _nodes[id].QueueFree();
            _nodes.Remove(id);
        }
    }

    static Node3D Build(DebrisKind k)
    {
        var n = new Node3D();
        switch (k)
        {
            case DebrisKind.Wood:
                Mats.Part(n, Mats.Box(1.5f, 0.06f, 0.2f), Mats.Planks(0.2f, true, 0.6f), rotDeg: new Vector3(4, 0, 0));
                Mats.Part(n, Mats.Box(1.1f, 0.05f, 0.17f), Mats.Planks(0.17f, true, 0.5f), new Vector3(0.1f, 0.05f, 0.08f), new Vector3(0, 24, 3));
                break;
            case DebrisKind.Rope:
                for (int i = 0; i < 3; i++)
                    Mats.Part(n, new TorusMesh { InnerRadius = 0.17f - i * 0.02f, OuterRadius = 0.23f - i * 0.02f, Rings = 20, RingSegments = 6 }, Mats.Rope, new Vector3(i * 0.02f, i * 0.05f, 0));
                break;
            case DebrisKind.Canvas:
                Mats.Part(n, Mats.Box(0.95f, 0.03f, 0.7f), Mats.Canvas);
                Mats.Part(n, Mats.Cyl(0.08f, 0.75f, 10), Mats.Canvas, new Vector3(-0.4f, 0.05f, 0), new Vector3(90, 0, 0));
                break;
            case DebrisKind.Glass:
                Mats.Part(n, Mats.Cyl(0.08f, 0.28f, 14), Mats.Glass, new Vector3(0, 0.05f, 0), new Vector3(0, 0, 72));
                Mats.Part(n, Mats.Cyl(0.03f, 0.12f, 10), Mats.Glass, new Vector3(-0.19f, 0.11f, 0), new Vector3(0, 0, 72));
                break;
            case DebrisKind.Brass:
                Mats.Part(n, Mats.Box(0.6f, 0.08f, 0.45f), Mats.Planks(0.15f, true, 0.6f));
                Mats.Part(n, Mats.Cyl(0.16f, 0.12f, 18), Mats.Brass, new Vector3(0, 0.1f, 0));
                Mats.Part(n, Mats.Cyl(0.03f, 0.3f, 8), Mats.Brass, new Vector3(0.1f, 0.14f, 0.05f), new Vector3(70, 30, 0));
                break;
            case DebrisKind.Cork:
                Mats.Part(n, Mats.Cyl(0.19f, 0.22f, 14), Mats.Cork, rotDeg: new Vector3(14, 0, 8));
                break;
            default:
                Mats.Part(n, Mats.Box(0.8f, 0.55f, 0.6f), Mats.Planks(0.14f, true, 0.5f));
                foreach (float x in new[] { -0.3f, 0.3f })
                    Mats.Part(n, Mats.Box(0.07f, 0.58f, 0.63f), Mats.Iron, new Vector3(x, 0, 0));
                Mats.Part(n, Mats.Box(0.12f, 0.12f, 0.03f), Mats.Brass, new Vector3(0, 0.12f, 0.31f));
                break;
        }
        return n;
    }
}

/// <summary>Four forged claws on a shaft. Used in hand and in flight.</summary>
public partial class HookModel : Node3D
{
    public override void _Ready()
    {
        Mats.Part(this, Mats.Cyl(0.022f, 0.34f, 10), Mats.Iron);
        Mats.Part(this, new TorusMesh { InnerRadius = 0.02f, OuterRadius = 0.04f, Rings = 14, RingSegments = 8 }, Mats.Iron, new Vector3(0, -0.2f, 0), new Vector3(90, 0, 0));
        Mats.Part(this, Mats.Cyl(0.03f, 0.05f, 10), Mats.Rope, new Vector3(0, -0.13f, 0));
        for (int i = 0; i < 4; i++)
        {
            var arm = new Node3D { RotationDegrees = new Vector3(0, i * 90, 0) };
            AddChild(arm);
            // Three short segments make a curved claw.
            Mats.Part(arm, Mats.Cyl(0.015f, 0.12f, 7), Mats.Iron, new Vector3(0.05f, 0.18f, 0), new Vector3(0, 0, -68));
            Mats.Part(arm, Mats.Cyl(0.014f, 0.11f, 7), Mats.Iron, new Vector3(0.125f, 0.165f, 0), new Vector3(0, 0, -132));
            Mats.Part(arm, Mats.Cyl(0.0f, 0.1f, 7, 0.013f), Mats.Iron, new Vector3(0.155f, 0.085f, 0), new Vector3(0, 0, -6));
        }
    }
}

/// <summary>Rope drawn as a sagging tube between hand and hook (verlet later, ADR 0007).</summary>
public partial class RopeView : MeshInstance3D
{
    const int Segments = 20, Sides = 5;
    readonly ImmediateMesh _mesh = new();

    public override void _Ready()
    {
        Mesh = _mesh;
        MaterialOverride = Mats.Rope;
        TopLevel = true;
        CustomAabb = new Aabb(new Vector3(-1e5f, -100, -1e5f), new Vector3(2e5f, 200, 2e5f));
    }

    public void Draw(Vector3 a, Vector3 b, float tension, float time)
    {
        _mesh.ClearSurfaces();
        GlobalTransform = Transform3D.Identity;
        float len = a.DistanceTo(b);
        if (len < 0.05f) return;
        var dir = (b - a) / len;
        var side = dir.Cross(Vector3.Up).Normalized();
        if (!side.IsFinite() || side.LengthSquared() < 0.5f) side = Vector3.Right;
        var up = side.Cross(dir);
        float sag = len * 0.09f * (1 - tension), shake = tension * 0.012f;
        Vector3 P(int i)
        {
            float k = (float)i / Segments, bow = 4 * k * (1 - k);
            return a.Lerp(b, k) + Vector3.Down * sag * bow + side * Mathf.Sin(time * 70 + k * 18) * shake * bow;
        }
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < Segments; i++)
        {
            Vector3 p0 = P(i), p1 = P(i + 1);
            for (int j = 0; j < Sides; j++)
            {
                Vector3 N(int s) { float g = Mathf.Tau * s / Sides; return side * Mathf.Cos(g) + up * Mathf.Sin(g); }
                Vector3 n0 = N(j), n1 = N(j + 1);
                const float r = 0.009f;
                void V(Vector3 n, Vector3 p) { _mesh.SurfaceSetNormal(n); _mesh.SurfaceAddVertex(p + n * r); }
                V(n0, p0); V(n1, p1); V(n0, p1);
                V(n0, p0); V(n1, p0); V(n1, p1);
            }
        }
        _mesh.SurfaceEnd();
    }
}
