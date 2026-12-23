using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>The rafts nobody steers any more: logs, planks gone grey, a rag on a pole, and what was left behind.</summary>
public partial class StraysView : Node3D
{
    sealed class Shown { public required Node3D Root; public required Node3D[] Hoards; public required bool?[] Open; }
    readonly Dictionary<long, Shown> _shown = [];

    public void Sync(World w)
    {
        foreach (long id in _shown.Keys.Where(id => w.Strays.Close.All(s => s.Id != id)).ToList()) { _shown[id].Root.QueueFree(); _shown.Remove(id); }
        foreach (var s in w.Strays.Close)
        {
            if (!_shown.TryGetValue(s.Id, out var b)) AddChild((_shown[s.Id] = b = Build(s)).Root);
            b.Root.Transform = new Transform3D(new Basis(s.Rotation.G()), s.Position.G());
            for (int i = 0; i < b.Hoards.Length; i++)
            {
                bool open = w.Reef.IsTaken(s.HoardId(i));
                if (b.Open[i] == open) continue;
                b.Open[i] = open;
                Emptied(s.Hoards[i], b.Hoards[i], open);
            }
        }
    }

    static void Emptied(Hoard h, Node3D n, bool open)
    {
        switch (h.What)
        {
            case Stash.Barrel:
                // Rolled over once it is empty.
                var keg = n.GetNode<Node3D>("Keg");
                (keg.RotationDegrees, keg.Position) = open ? (new Vector3(88, 25, 0), new Vector3(0.10f, 0.29f, 0.05f)) : (Vector3.Zero, new Vector3(0, 0.42f, 0));
                break;
            case Stash.Logbook: break;
            default: n.FindChild("Lid", true, false)?.Set(Node3D.PropertyName.RotationDegrees, new Vector3(open ? -108 : 0, 0, 0)); break;
        }
    }

    /// <summary>A note-book left open.</summary>
    public static Node3D Book()
    {
        var n = new Node3D();
        var paper = Mats.Std(new Color(0.86f, 0.78f, 0.60f), 0.95f);
        var ink = Mats.Std(new Color(0.16f, 0.12f, 0.12f));
        Mats.Part(n, Mats.Box(0.34f, 0.012f, 0.23f), Mats.Std(new Color(0.24f, 0.12f, 0.07f), 0.7f));
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(n, Mats.Box(0.157f, 0.020f, 0.21f), paper, new Vector3(s * 0.081f, 0.014f, 0), new Vector3(0, 0, s * 4));
            for (int l = 0; l < 6; l++) Mats.Part(n, Mats.Box(0.11f - l % 3 * 0.02f, 0.001f, 0.004f), ink, new Vector3(s * 0.081f, 0.0255f, -0.075f + l * 0.027f), new Vector3(0, 0, s * 4));
        }
        return n;
    }

    static readonly StandardMaterial3D Log = new()
    {
        AlbedoColor = new Color(0.58f, 0.56f, 0.50f), AlbedoTexture = Models.Tex("palm_tree_bark/diff.jpg"), NormalEnabled = true, NormalTexture = Models.Tex("palm_tree_bark/nor.jpg"), Uv1Triplanar = true, Uv1Scale = Vector3.One * 1.4f, Roughness = 0.95f,
    };
    static readonly StandardMaterial3D Moss = new()
    {
        AlbedoColor = new Color(0.20f, 0.27f, 0.08f), Roughness = 1, NormalEnabled = true, NormalTexture = Models.Tex("sand/nor.jpg"), NormalScale = 1.5f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 5,
    };
    static readonly Mesh Patch = Shapes.Lump(41, 0.6f, new Vector3(1, 0.10f, 0.8f), 9);

    static readonly Mesh Pillow = Shapes.Lump(23, 0.12f, new Vector3(1, 0.42f, 1), 20);
    static readonly StandardMaterial3D Wool = new() { AlbedoColor = new Color(0.30f, 0.20f, 0.17f), Roughness = 1, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NormalEnabled = true, NormalTexture = Models.Tex("sand/nor.jpg"), Uv1Triplanar = true, Uv1Scale = Vector3.One * 7 };
    static ArrayMesh? _blanket;
    /// <summary>Thrown aside: half on the mattress, half on the deck.</summary>
    static ArrayMesh Blanket()
    {
        const int nx = 30, nz = 22;
        var m = new MeshData();
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                m.V.Add(At(i, j));
                m.N.Add((At(i, j + 1) - At(i, j - 1)).Cross(At(i + 1, j) - At(i - 1, j)).Normalized());
                if (i == nx || j == nz) continue;
                int a = i * (nz + 1) + j;
                m.Quad(a, a + nz + 1, a + 1, a + nz + 2);
            }
        return m.Commit();
        static Vector3 At(int i, int j)
        {
            float u = (float)i / nx, v = (float)j / nz;
            float x = Mathf.Lerp(-0.26f, 0.78f, u) + 0.05f * Mathf.Sin(v * 5), z = Mathf.Lerp(-0.42f, 0.40f, v) + 0.07f * Mathf.Sin(u * 4.4f), over = Mathf.Max(0, x - 0.36f);
            float y = 0.142f + 0.020f * Mathf.Sin(u * 15 + v * 7) + 0.015f * Mathf.Sin(v * 19 - u * 8);
            return over == 0 ? new(x, y, z) : new(0.36f + over * 0.55f, Mathf.Max(0.014f + 0.012f * Mathf.Sin(v * 17 + u * 9), y - over * 0.8f), z);
        }
    }

    static ShaderMaterial Rag(float torn, Color color, Color band)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cloth.gdshader") };
        m.SetShaderParameter("torn", torn);
        m.SetShaderParameter("color", color);
        m.SetShaderParameter("band", band);
        return m;
    }

    static Shown Build(Stray s)
    {
        var rng = new Random((int)(s.Id ^ s.Id >> 24));
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var root = new Node3D();
        var deck = new Node3D();
        root.AddChild(deck);
        foreach (var q in s.Squares)
        {
            var c = q.ToLocal();
            // Three logs under each square, laid across the boards.
            for (int k = 0; k < 3; k++)
            {
                float over = R(-0.02f, 0.16f), thick = R(0.12f, 0.15f);
                Mats.Part(deck, new CylinderMesh { BottomRadius = thick, TopRadius = thick * 0.93f, Height = Square.Side + over, RadialSegments = 11, Rings = 1 }, Log, new Vector3(c.X + (k - 1) * 0.5f + R(-0.04f, 0.04f), -0.23f, c.Y), new Vector3(90, R(-2, 2), 0));
            }
            // Boards of all lengths, one missing now and then.
            for (int k = 0; k < 6; k++)
            {
                if (rng.NextDouble() < 0.07) continue;
                float len = Square.Side + R(-0.05f, 0.13f);
                Mats.Part(deck, new BoxMesh { Size = new Vector3(len, 0.055f, R(0.19f, 0.235f)) }, Models.Deck[rng.Next(3)], new Vector3(c.X + R(-0.03f, 0.03f), -0.03f - R(0, 0.012f), c.Y + (k + 0.5f) * 0.25f - 0.75f), new Vector3(R(-1, 1), R(-1.6f, 1.6f), R(-0.7f, 0.7f)));
            }
            // Moss follows the joints between the boards.
            if (rng.NextDouble() < 0.75)
            {
                float seam = (rng.Next(1, 6) * 0.25f) - 0.75f, from = R(-0.5f, 0.5f);
                for (int k = 0; k < 16; k++)
                {
                    float far = R(-1, 1), big = R(0.03f, 0.10f) * (1.15f - far * far);
                    Mats.Part(deck, Patch, Moss, new Vector3(c.X + from + far * 0.42f, -0.006f, c.Y + seam + R(-0.06f, 0.06f)), new Vector3(0, R(0, 360), 0)).Scale = new Vector3(big * 1.3f, big * 1.6f, big);
                }
            }
        }
        foreach (var r in s.Relics)
        {
            var n = new Node3D { Position = r.At.G(), Rotation = new Vector3(0, r.Turn, 0) };
            root.AddChild(n);
            Relic(n, r.What, s.Kind, rng);
        }
        var hoards = new Node3D[s.Hoards.Count];
        for (int i = 0; i < hoards.Length; i++)
        {
            var h = s.Hoards[i];
            root.AddChild(hoards[i] = new Node3D { Position = h.At.G(), Rotation = new Vector3(0, h.Turn, 0), Name = $"Hoard{i}" });
            switch (h.What)
            {
                case Stash.Crate: hoards[i].AddChild(Props.Station(Station.Crate)); break;
                case Stash.Trunk: hoards[i].AddChild(Props.Station(Station.Trunk)); break;
                case Stash.Barrel:
                    var keg = new Node3D { Name = "Keg" };
                    hoards[i].AddChild(keg);
                    Models.Add(keg, "wine_barrel_01", 0.84f);
                    break;
                default: hoards[i].AddChild(Book()); break;
            }
        }
        Weld.Fuse(root, old: true);
        return new Shown { Root = root, Hoards = hoards, Open = new bool?[hoards.Length] };
    }

    static void Relic(Node3D n, Relic what, StrayKind kind, Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var wood = Models.Deck;
        switch (what)
        {
            case Sim.Relic.Mast:
                bool sailor = kind == StrayKind.Sailor;
                float tall = sailor ? 3.9f : 2.9f;
                var mast = new Node3D { RotationDegrees = new Vector3(R(-6, 6), 0, R(-7, 7)) };
                n.AddChild(mast);
                Mats.Part(mast, Mats.Cyl(0.060f, tall, 10, 0.042f), wood[1], new Vector3(0, tall / 2, 0));
                Mats.Part(mast, Mats.Cyl(0.12f, 0.10f, 12), Mats.Rope, new Vector3(0, 0.05f, 0));
                Mats.Part(mast, Mats.Cyl(0.034f, sailor ? 2.3f : 1.2f, 8), wood[2], new Vector3(0.07f, tall - 0.22f, 0), new Vector3(90 + R(-9, 9), 0, 0));
                var (cloth, band) = kind switch
                {
                    StrayKind.Fisher => (new Color(0.62f, 0.30f, 0.16f), new Color(0.80f, 0.72f, 0.55f)), StrayKind.Gardener => (new Color(0.52f, 0.60f, 0.34f), new Color(0.82f, 0.76f, 0.52f)),
                    StrayKind.Sailor => (new Color(0.80f, 0.74f, 0.62f), new Color(0.14f, 0.26f, 0.40f)), _ => (new Color(0.44f, 0.42f, 0.40f), new Color(0.78f, 0.46f, 0.10f)),
                };
                var size = sailor ? new Vector2(2.1f, 2.3f) : new Vector2(1.05f, 1.25f);
                Mats.Part(mast, new PlaneMesh { Size = size, SubdivideWidth = 14, SubdivideDepth = 14, Orientation = PlaneMesh.OrientationEnum.X }, Rag(R(1, 9), cloth, band), new Vector3(0.09f, tall - 0.25f - size.Y / 2, 0));
                break;
            case Sim.Relic.Rack:
                // Fish on a line, dry for a long time.
                foreach (float z in new[] { -0.62f, 0.62f }) Mats.Part(n, Mats.Cyl(0.032f, 1.6f, 8), wood[1], new Vector3(0, 0.8f, z), new Vector3(z * 6, 0, 0));
                Mats.Part(n, Shapes.Tube([new(0, 1.52f, -0.70f), new(0, 1.42f, 0), new(0, 1.52f, 0.70f)], [0.010f, 0.010f, 0.010f], 5, 8), Mats.Rope);
                for (int k = 0; k < 5; k++) if (rng.NextDouble() < 0.85) Props.Hang(n, 0.40f, new Vector3(0, 1.27f - 0.05f * (2 - Mathf.Abs(k - 2)), (k - 2) * 0.24f), R(-20, 20));
                break;
            case Sim.Relic.Table: n.AddChild(Props.Station(Station.Table)); break;
            case Sim.Relic.Chair: n.AddChild(Props.Station(Station.Chair)); break;
            case Sim.Relic.Planter:
                var bed = Props.Station(Station.Planter);
                n.AddChild(bed);
                if (rng.NextDouble() < 0.75) { var crop = Props.Working(Station.Planter, rng.NextDouble() < 0.5 ? Item.Potato : Item.Beet, true); crop.Name = "Wild"; crop.Position = new Vector3(0, 0.30f, 0); n.AddChild(crop); }
                break;
            case Sim.Relic.Smelter: n.AddChild(Props.Station(Station.Smelter)); break;
            case Sim.Relic.Pot: n.AddChild(Props.Station(Station.PottedPlant)); break;
            case Sim.Relic.Bed:
                // A straw mattress and a blanket thrown aside.
                Mats.Part(n, Mats.Box(0.74f, 0.10f, 1.75f), Props.Hay, new Vector3(0, 0.05f, 0));
                Mats.Part(n, _blanket ??= Blanket(), Wool, new Vector3(0, 0, 0.38f));
                Mats.Part(n, Pillow, Mats.Std(new Color(0.70f, 0.66f, 0.56f), 0.95f), new Vector3(0.02f, 0.13f, -0.68f), new Vector3(0, 8, 0)).Scale = new Vector3(0.27f, 0.19f, 0.15f);
                break;
            case Sim.Relic.Heap:
                for (int k = 0; k < 4; k++)
                {
                    var junk = Props.Item(kind == StrayKind.Sailor ? k == 0 ? Item.Plank : Item.Rope : k % 2 == 0 ? Item.Scrap : Item.Nail);
                    (junk.Position, junk.Rotation, junk.Scale) = (new Vector3(R(-0.25f, 0.25f), k * 0.05f, R(-0.25f, 0.25f)), new Vector3(0, R(0, 6), 0), Vector3.One * R(0.8f, 1.1f));
                    n.AddChild(junk);
                }
                break;
        }
    }
}

public partial class AnimalsView
{
    readonly List<Body> _watch = [];
    /// <summary>Gulls turn above the nearest abandoned raft: that is how it is seen from far away.</summary>
    void SyncWatch(World w, float dt)
    {
        var at = w.Strays.Close.Count > 0 && w.IsDaylight ? w.Strays.Close[0] : null;
        if (at != null && _watch.Count == 0) for (int k = 0; k < 3; k++) _watch.Add(Gull());
        for (int k = 0; k < _watch.Count; k++)
        {
            var b = _watch[k];
            b.Root.Visible = at != null;
            if (at == null) continue;
            b.Yaw += dt * (0.42f + k * 0.07f);
            float wide = 6.5f + k * 2.2f, climb = Mathf.Sin(b.Yaw * 0.6f + k * 2);
            float effort = Mathf.Clamp(0.25f + climb * 0.4f, 0.10f, 0.7f);
            b.Beat = (b.Beat + dt * (9 + effort * 5)) % Mathf.Tau;
            b.Skin.SetShaderParameter("beat", b.Beat);
            b.Skin.SetShaderParameter("power", effort * 0.62f);
            if (b.Legs != null) b.Legs.Visible = false;
            // Leaning into the turn.
            b.Root.Transform = new Transform3D(new Basis(Vector3.Up, -b.Yaw) * new Basis(Vector3.Back, -0.35f), new Vector3(at.Centre.X + Mathf.Cos(b.Yaw) * wide, 9 + k * 2.4f + climb * 1.6f, at.Centre.Y + Mathf.Sin(b.Yaw) * wide));
        }
    }
}
