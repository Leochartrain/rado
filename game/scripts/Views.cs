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
    /// <summary>Opaque: transparent things cannot be seen through the sea surface.</summary>
    public static readonly StandardMaterial3D FloatGlass = Std(new Color(0.16f, 0.42f, 0.36f), 0.08f);
    public static readonly StandardMaterial3D Cork = Std(new Color(0.66f, 0.47f, 0.30f), 0.95f);

    public static MeshInstance3D Part(Node parent, Mesh mesh, Material mat, Vector3 pos = default, Vector3 rotDeg = default)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = pos, RotationDegrees = rotDeg };
        parent.AddChild(mi);
        return mi;
    }

    // Shared meshes: identical parts are then drawn together, which matters on a big raft.
    static readonly Dictionary<(float, float, int, float), CylinderMesh> Cyls = [];
    static readonly Dictionary<Vector3, BoxMesh> Boxes = [];

    public static CylinderMesh Cyl(float r, float h, int seg = 12, float? top = null)
    {
        var key = (r, h, seg, top ?? r);
        if (!Cyls.TryGetValue(key, out var m)) Cyls[key] = m = new() { BottomRadius = r, TopRadius = top ?? r, Height = h, RadialSegments = seg, Rings = 1 };
        return m;
    }

    public static BoxMesh Box(float x, float y, float z)
    {
        var size = new Vector3(x, y, z);
        if (!Boxes.TryGetValue(size, out var m)) Boxes[size] = m = new() { Size = size };
        return m;
    }
}

/// <summary>Deck squares, floats, stations, lantern post and the "Rado" name board.</summary>
public partial class RaftView : Node3D
{
    float _night;
    OmniLight3D _lantern = null!;
    StandardMaterial3D _flame = null!;
    static StandardMaterial3D[] DeckMats => Models.Deck;

    public override void _Ready()
    {
        // Post on the back corner of the first tile, with lantern and hand-painted board.
        var post = new Node3D { Position = new Vector3(-0.64f, 0, -0.64f) };
        AddChild(post);
        Mats.Part(post, Mats.Cyl(0.045f, 2.3f, 12, 0.035f), DeckMats[1], new Vector3(0, 1.15f, 0));
        Mats.Part(post, Mats.Cyl(0.02f, 0.4f, 6), Mats.Iron, new Vector3(0.18f, 2.2f, 0), new Vector3(0, 0, 90));
        Models.Add(post, "wooden_lantern_01", 0.36f, new Vector3(0.34f, 2.0f, 0));
        _flame = new StandardMaterial3D { AlbedoColor = new Color(1, 0.8f, 0.5f), EmissionEnabled = true, Emission = new Color(1, 0.62f, 0.25f) };
        Mats.Part(post, new SphereMesh { Radius = 0.018f, Height = 0.06f, RadialSegments = 10, Rings = 6 }, _flame, new Vector3(0.34f, 1.96f, 0));
        _lantern = new OmniLight3D { Position = new Vector3(0.34f, 2.0f, 0), LightColor = new Color(1, 0.66f, 0.33f), OmniRange = 9, ShadowEnabled = false };
        post.AddChild(_lantern);

        var board = Mats.Part(post, Mats.Box(0.62f, 0.2f, 0.03f), DeckMats[1], new Vector3(0.02f, 1.35f, -0.06f), new Vector3(0, 0, -4));
        foreach (float side in new[] { -1f, 1f })
            board.AddChild(new Label3D
            {
                Text = "Rado", FontSize = 72, PixelSize = 0.0022f, Modulate = new Color(0.95f, 0.91f, 0.8f), OutlineSize = 0, Shaded = true,
                Position = new Vector3(0, 0, side * 0.018f), RotationDegrees = new Vector3(0, side < 0 ? 180 : 0, 0),
            });
    }

    public void SetNight(float night)
    {
        _night = night;
        _lantern.LightEnergy = night * 2.2f;
        _flame.EmissionEnergyMultiplier = 0.3f + night * 4f;
    }

    sealed class CellNodes { public Node3D Node = null!; public Node3D? Armor, Caught; public int Things; }
    readonly Dictionary<Cell, CellNodes> _cells = [];
    /// <summary>Places: where a machine shows what it works on. Shown: what is there now.</summary>
    sealed class Thing { public Node3D Node = null!; public Node3D[] Places = []; public string?[] Shown = []; public float Spin, Pace; }
    float _wasAt;
    readonly Dictionary<Fixture, Thing> _things = [];
    readonly Dictionary<Edge, (Piece piece, Node3D node)> _edges = [];
    readonly Dictionary<Cell, Node3D> _stairs = [], _roofs = [];

    /// <summary>open: the chest whose lid is up.</summary>
    public void Sync(World w, float time, Inventory? open = null)
    {
        var raft = w.Raft;
        Square? bitten = w.Shark.State == SharkState.Bite ? w.Shark.Target : null;
        float dt = Mathf.Clamp(time - _wasAt, 0, 0.1f);
        _wasAt = time;
        Transform = new Transform3D(new Basis(raft.Rotation.G()), raft.Position.G());
        foreach (var (cell, tile) in raft.AllTiles())
        {
            if (!_cells.TryGetValue(cell, out var n))
                AddChild((_cells[cell] = n = new CellNodes { Node = cell.Level > 0 ? Props.Piece(Piece.Floor) : tile.Net ? Props.Piece(Piece.Net) : BuildTile(cell.Square) }).Node);
            if (tile.Armored != (n.Armor != null))
            {
                n.Armor?.QueueFree();
                n.Armor = null;
                if (tile.Armored) n.Node.AddChild(n.Armor = Props.Piece(Piece.Armor));
            }
            if (tile.Caught.Count != n.Things)
            {
                n.Caught?.QueueFree();
                n.Node.AddChild(n.Caught = Props.InNet(tile.Caught, (cell.Square.Q * 7 + cell.Square.R) & 63));
                n.Things = tile.Caught.Count;
            }
            // A chewed tile sags and shakes under the bites.
            float hurt = 1 - tile.Health / 100;
            float shake = cell.Level == 0 && bitten == cell.Square ? 0.035f : 0;
            var l = cell.Square.ToLocal();
            n.Node.Position = new Vector3(l.X, cell.Level * Raft.Storey - 0.05f * hurt, l.Y);
            n.Node.Rotation = new Vector3(hurt * 0.05f + Mathf.Sin(time * 31) * shake, 0, -hurt * 0.06f + Mathf.Sin(time * 27) * shake);
        }
        foreach (var tile in raft.Fixtures)
        {
            if (!_things.TryGetValue(tile, out var thing))
            {
                var made = Props.Station(tile.Station);
                AddChild(made);
                made.Rotation = new Vector3(0, -tile.Turn, 0);
                Node3D[] places = made.HasNode("Content/0") ? [.. Enumerable.Range(0, tile.Jobs.Count).Select(k => made.GetNode<Node3D>($"Content/{k}"))] : [];
                _things[tile] = thing = new Thing { Node = made, Places = places, Shown = new string?[places.Length] };
            }
            var s = thing.Node;
            Fill(thing, tile);
            // It follows the floor that gives way under the bites.
            var floor = _cells.TryGetValue(tile.Cell, out var under) ? under.Node : null;
            s.Position = floor == null ? tile.At.G() : floor.Transform * (tile.At - Raft.Middle(tile.Cell)).G();
            if (tile.Station is not (Station.Sail or Station.Streamer or Station.Flag)) s.Rotation = new Vector3(floor?.Rotation.X ?? 0, -tile.Turn, floor?.Rotation.Z ?? 0);
            switch (tile.Station)
            {
                case Station.Sail:
                    s.Rotation = new Vector3(0, Mathf.LerpAngle(s.Rotation.Y, -tile.Turn, 0.15f), 0);
                    Open(s, tile.Open);
                    break;
                case Station.Anchor: Open(s, tile.Open); break;
                case Station.Crate or Station.Chest or Station.Trunk:
                    var lid = s.GetNode<Node3D>("Box/Lid");
                    lid.Rotation = new Vector3(Mathf.MoveToward(lid.Rotation.X, tile.Store == open ? -1.75f : 0, 0.10f), 0, 0);
                    break;
                case Station.Smelter or Station.Grill or Station.Pot: s.GetNode<Node3D>("Open").Visible = tile.Working; break;
                case Station.Purifier:
                    s.GetNode<Node3D>("Open").Visible = tile.Working;
                    s.GetNode<Node3D>("Content/Bottle").Visible = tile.Working;
                    s.GetNode<Node3D>("Content/Water").Visible = tile.Jobs[0].Done;
                    break;
                case Station.Helm:
                    thing.Spin = Mathf.Lerp(thing.Spin, raft.Helm == tile ? raft.Rudder * 2.6f : 0, 1 - Mathf.Exp(-dt * 9));
                    thing.Pace = Mathf.Lerp(thing.Pace, raft.Throttle * 0.75f, 1 - Mathf.Exp(-dt * 10));
                    s.GetNode<Node3D>("Wheel").Rotation = new Vector3(thing.Spin, 0, 0);
                    s.GetNode<Node3D>("Lever").Rotation = new Vector3(thing.Pace, 0, 0);
                    break;
                case Station.Engine:
                    bool lit = tile.Fuel > 0, runs = lit && raft.Steaming;
                    s.GetNode<Node3D>("Open").Visible = lit;
                    s.GetNode<ChimneySmoke>("Smoke").Emitting = runs;
                    // Heavy: it gathers speed, and runs on for a moment.
                    thing.Pace = Mathf.MoveToward(thing.Pace, runs ? raft.Throttle switch { 2 => 11f, 1 => 6.5f, _ => -5f } : 0, dt * 4);
                    if (thing.Pace != 0 || thing.Spin == 0) Props.TurnEngine(s, thing.Spin = Mathf.PosMod(thing.Spin - thing.Pace * dt, Mathf.Tau * 10) + 1e-4f);
                    s.GetNode<EngineSound>("Sound").Run(Mathf.Abs(thing.Pace) / 11);
                    break;
                case Station.Scarecrow: s.Rotation += new Vector3(0, Mathf.Sin(time * 1.3f) * 0.07f, Mathf.Sin(time * 0.9f) * 0.02f); break;
                case Station.Streamer or Station.Flag: s.GetNode<Node3D>("Flag").Rotation = new Vector3(0, -(w.Wind.Angle + raft.Yaw) + Mathf.Sin(time * 0.9f) * 0.06f, 0); break;
                case Station.Lantern or Station.OilLamp: s.GetNode<OmniLight3D>("Light").LightEnergy = _night * 1.8f; break;
            }
        }
        Props.Wind(w.Wind.Strength);
        foreach (var (e, p) in raft.Edges)
            if (!_edges.TryGetValue(e, out var had) || had.piece != p)
            {
                if (had.node != null) had.node.QueueFree();
                AddChild((_edges[e] = (p, Props.Piece(p))).node);
                _edges[e].node.Transform = Place(new Spot(p, e.Square, e.Level, e.Side));
            }
        foreach (var (c, dir) in raft.Stairs)
            if (!_stairs.ContainsKey(c)) { AddChild(_stairs[c] = Props.Piece(Piece.Stairs)); _stairs[c].Transform = Place(new Spot(Piece.Stairs, c.Square, c.Level, dir)); }
        foreach (var (c, side) in raft.Ladders)
            if (!_ladders.ContainsKey(c)) { AddChild(_ladders[c] = Props.Piece(Piece.Ladder)); _ladders[c].Transform = Place(new Spot(Piece.Ladder, c.Square, c.Level, side)); }
        // The shape of a slanted roof depends on its neighbours.
        var built = (raft.Roofs.Count, raft.Floors.Count, raft.Edges.Count);
        if (built != _built)
        {
            _built = built;
            foreach (var n in _roofs.Values) n.QueueFree();
            _roofs.Clear();
        }
        foreach (var (c, kind) in raft.Roofs)
            if (!_roofs.ContainsKey(c)) { AddChild(_roofs[c] = kind == Piece.Slope ? Slope(raft, c) : Props.Piece(kind)); _roofs[c].Transform = Place(new Spot(kind, c.Square, c.Level)); }

        if (_things.Count > raft.Fixtures.Count) foreach (var f in _things.Keys.Where(f => !raft.Fixtures.Contains(f)).ToList()) { _things[f].Node.QueueFree(); _things.Remove(f); }
        foreach (var c in _cells.Keys.Where(c => raft.TileAt(c) == null).ToList()) { _cells[c].Node.QueueFree(); _cells.Remove(c); }
        foreach (var e in _edges.Keys.Where(e => !raft.Edges.ContainsKey(e)).ToList()) { _edges[e].node.QueueFree(); _edges.Remove(e); }
        foreach (var c in _stairs.Keys.Where(c => !raft.Stairs.ContainsKey(c)).ToList()) { _stairs[c].QueueFree(); _stairs.Remove(c); }
        foreach (var c in _ladders.Keys.Where(c => !raft.Ladders.ContainsKey(c)).ToList()) { _ladders[c].QueueFree(); _ladders.Remove(c); }
    }

    (int, int, int) _built;
    readonly Dictionary<Cell, Node3D> _ladders = [];
    public static Node3D Slope(Raft raft, Cell c, Cell? added = null) => Props.Slope((u, v) => raft.RiseAt(c, u, v, added), s => raft.Eaves(c, s, added));

    /// <summary>Puts on the grill, in the earth or in the pot what is there. Plants grow.</summary>
    static void Fill(Thing thing, Fixture f)
    {
        for (int k = 0; k < thing.Places.Length; k++)
        {
            var job = f.Jobs[k];
            string? now = job.What == null ? null : f.Station == Station.Grill ? $"{job.What} {job.Done}" : $"{job.What}";
            if (thing.Shown[k] != now)
            {
                thing.Shown[k] = now;
                foreach (var old in thing.Places[k].GetChildren()) old.QueueFree();
                if (job.What is { } what) thing.Places[k].AddChild(Props.Working(f.Station, what, job.Done));
            }
            if (!f.IsBed && f.Station != Station.Pasture || now == null) continue;
            float grown = Mathf.Clamp(1 - job.Left / World.Seconds(f.Station), 0, 1);
            thing.Places[k].Scale = new Vector3(0.55f + 0.45f * grown, 0.25f + 0.75f * grown, 0.55f + 0.45f * grown);
        }
    }

    static void Open(Node3D s, bool open) => (s.GetNode<Node3D>("Open").Visible, s.GetNode<Node3D>("Closed").Visible) = (open, !open);

    /// <summary>Where a piece goes, raft-local. Its +X looks outward, or up the stairs.</summary>
    public static Transform3D Place(Spot s)
    {
        var c = s.Square.ToLocal();
        var n = Raft.Normal(s.Side);
        bool turned = s.OnEdge || s.Piece is Piece.Stairs or Piece.Ladder;
        var at = new Vector3(c.X, s.Level * Raft.Storey, c.Y) + (s.OnEdge ? new Vector3(n.X, 0, n.Y) * Square.Half : Vector3.Zero);
        return new Transform3D(turned ? new Basis(Vector3.Up, -Mathf.Atan2(n.Y, n.X)) : Basis.Identity, at);
    }

    static Node3D BuildTile(Square square)
    {
        int v = Mathf.PosMod(square.Q * 7 + square.R * 13, 3);
        var node = Props.Piece(Piece.Floor, v);
        // A mix of cork, keg and blown-glass floats.
        switch (v)
        {
            case 0: Models.Add(node, "wine_barrel_01", 0.86f, new Vector3(0, -0.46f, 0), new Vector3(0, 0, 90)); break;
            case 1: node.AddChild(Props.CorkBundle()); break;
            default:
                foreach (float x in new[] { -0.40f, 0.40f }) Mats.Part(node, Bubble, Mats.FloatGlass, new Vector3(x, -0.38f, 0));
                break;
        }
        return node;
    }
    static readonly SphereMesh Bubble = new() { Radius = 0.22f, Height = 0.44f, RadialSegments = 16, Rings = 8 };
}

/// <summary>One node per floating debris, created and freed as the sim list changes.</summary>
public partial class DebrisView : Node3D
{
    readonly Dictionary<int, (DebrisKind kind, Node3D node)> _nodes = [];

    public void Sync(World w)
    {
        var alive = new HashSet<int>();
        foreach (var d in w.Debris)
        {
            alive.Add(d.Id);
            if (!_nodes.TryGetValue(d.Id, out var had) || had.kind != d.Kind)
            {
                had.node?.QueueFree(); // a barrel that did not fit in the bag is a bundle now
                AddChild((_nodes[d.Id] = had = (d.Kind, Props.Debris(d.Kind, d.Id, d.Shark))).node);
            }
            var n = had.node;
            if (d.Depth > 0)
            {
                // Hanging barrel: the cork float above rides the surface, the line links them.
                float rise = w.Waves.HeightAt(d.Position.X, d.Position.Z, w.WaveTime) - d.Position.Y;
                n.Transform = new Transform3D(new Basis(Vector3.Up, d.Yaw), d.Position.G());
                n.GetNode<Node3D>("Float").Position = new Vector3(0, rise + 0.03f, 0);
                var line = n.GetNode<Node3D>("Line");
                line.Position = new Vector3(0, rise / 2 + 0.1f, 0);
                line.Scale = new Vector3(1, rise - 0.2f, 1);
                continue;
            }
            var up = w.Waves.NormalAt(d.Position.X, d.Position.Z, w.WaveTime, 0.6f).G();
            var tilt = new Basis(new Quaternion(Vector3.Up, up));
            n.Transform = new Transform3D(tilt * new Basis(Vector3.Up, d.Yaw), d.Position.G());
        }
        foreach (int id in _nodes.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            _nodes[id].node.QueueFree();
            _nodes.Remove(id);
        }
    }
}

/// <summary>A ring on the water where the hook would fall. It closes around what the throw would catch.</summary>
public partial class ThrowMark : MeshInstance3D
{
    static readonly Color Ivory = new(1, 0.97f, 0.88f, 0.75f), Saffron = new(1, 0.68f, 0.16f, 0.95f);
    readonly StandardMaterial3D _ink = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = Ivory, RenderPriority = 2, DisableFog = true };
    float _time, _hold;

    public override void _Ready()
    {
        Mesh = new TorusMesh { InnerRadius = 0.86f, OuterRadius = 1f, Rings = 40, RingSegments = 4 };
        MaterialOverride = _ink;
        CastShadow = ShadowCastingSetting.Off;
    }

    public void Put(Vector3 at, bool sure, float dt)
    {
        _time += dt;
        _hold = Mathf.MoveToward(Visible ? _hold : 0, sure ? 1 : 0, dt * 7);
        float size = Mathf.Lerp(0.34f, 0.62f + 0.05f * Mathf.Sin(_time * 9), _hold);
        GlobalTransform = new Transform3D(Basis.Identity.Scaled(new Vector3(size, size * 0.5f, size)), at + Vector3.Up * 0.07f);
        _ink.AlbedoColor = Ivory.Lerp(Saffron, _hold);
    }
}

/// <summary>Four forged claws on a shaft. Used in hand and in flight. Bright: the reinforced one, in polished steel.</summary>
public partial class HookModel : Node3D
{
    internal static readonly StandardMaterial3D Steel = Mats.Std(new Color(0.70f, 0.72f, 0.74f), 0.28f, 0.95f);
    readonly List<MeshInstance3D> _metal = [];
    bool _bright;
    public bool Bright { get => _bright; set { _bright = value; foreach (var m in _metal) m.MaterialOverride = value ? Steel : Mats.Iron; } }

    public override void _Ready()
    {
        _metal.Add(Mats.Part(this, Mats.Cyl(0.022f, 0.34f, 10), Mats.Iron));
        _metal.Add(Mats.Part(this, new TorusMesh { InnerRadius = 0.02f, OuterRadius = 0.04f, Rings = 14, RingSegments = 8 }, Mats.Iron, new Vector3(0, -0.2f, 0), new Vector3(90, 0, 0)));
        Mats.Part(this, Mats.Cyl(0.03f, 0.05f, 10), Mats.Rope, new Vector3(0, -0.13f, 0));
        for (int i = 0; i < 4; i++)
        {
            var arm = new Node3D { RotationDegrees = new Vector3(0, i * 90, 0) };
            AddChild(arm);
            _metal.Add(Mats.Part(arm, Shapes.Tube(
                [new(0, 0.13f, 0), new(0.035f, 0.195f, 0), new(0.095f, 0.205f, 0), new(0.140f, 0.150f, 0), new(0.150f, 0.075f, 0)],
                [0.016f, 0.0155f, 0.014f, 0.0105f, 0.002f]), Mats.Iron));
        }
        Bright = _bright;
    }
}

/// <summary>Rope drawn as a sagging tube between hand and hook (verlet later, ADR 0007).</summary>
public partial class RopeView : MeshInstance3D
{
    const int Segments = 20, Sides = 5;
    readonly ImmediateMesh _mesh = new();
    public float Radius { get; init; } = 0.0075f;

    public override void _Ready()
    {
        Mesh = _mesh;
        MaterialOverride = Mats.Rope;
        TopLevel = true;
        CustomAabb = new Aabb(new Vector3(-1e5f, -100, -1e5f), new Vector3(2e5f, 200, 2e5f));
    }

    /// <summary>before: point where the rope comes from (other hand), then a (front hand), then b (hook).</summary>
    public void Draw(Vector3 before, Vector3 a, Vector3 b, float tension, float time)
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
            if (i < 0) return before;
            float k = (float)i / Segments, bow = 4 * k * (1 - k);
            return a.Lerp(b, k) + Vector3.Down * sag * bow + side * Mathf.Sin(time * 70 + k * 18) * shake * bow;
        }
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int i = -1; i < Segments; i++)
        {
            Vector3 p0 = P(i), p1 = P(i + 1);
            for (int j = 0; j < Sides; j++)
            {
                Vector3 N(int s) { float g = Mathf.Tau * s / Sides; return side * Mathf.Cos(g) + up * Mathf.Sin(g); }
                Vector3 n0 = N(j), n1 = N(j + 1);
                float r = Radius;
                void V(Vector3 n, Vector3 p) { _mesh.SurfaceSetNormal(n); _mesh.SurfaceAddVertex(p + n * r); }
                V(n0, p0); V(n1, p1); V(n0, p1);
                V(n0, p0); V(n1, p0); V(n1, p1);
            }
        }
        _mesh.SurfaceEnd();
    }
}

/// <summary>Driftwood shaft, brass tip lashed with cord. The tip points along +Y.</summary>
public partial class SpearModel : Node3D
{
    Node3D _brass = null!, _iron = null!;
    bool _steel;
    /// <summary>A forged blade instead of the first brass point.</summary>
    public bool Iron { get => _steel; set { _steel = value; if (_iron != null) (_iron.Visible, _brass.Visible) = (value, !value); } }

    public override void _Ready()
    {
        Mats.Part(this, Shapes.Tube([new(0, -0.9f, 0), new(0.006f, -0.3f, 0), new(-0.004f, 0.3f, 0), new(0, 0.62f, 0)], [0.014f, 0.0165f, 0.016f, 0.013f], 10), Models.Deck[2]);
        Mats.Part(this, Mats.Cyl(0.021f, 0.10f, 10), Mats.Rope, new Vector3(0, 0.58f, 0));
        AddChild(_brass = new Node3D());
        Mats.Part(_brass, Mats.Cyl(0.032f, 0.26f, 4, 0.001f), Mats.Brass, new Vector3(0, 0.75f, 0)).Scale = new Vector3(1, 1, 0.35f);
        AddChild(_iron = new Node3D());
        Mats.Part(_iron, Mats.Cyl(0.019f, 0.10f, 10, 0.013f), HookModel.Steel, new Vector3(0, 0.66f, 0));
        foreach (var (r, h, y, top) in new[] { (0.014f, 0.09f, 0.735f, 0.050f), (0.050f, 0.24f, 0.90f, 0.001f) }) Mats.Part(_iron, Mats.Cyl(r, h, 4, top), HookModel.Steel, new Vector3(0, y, 0)).Scale = new Vector3(1, 1, 0.26f);
        // Barbs: what is struck does not slip away.
        foreach (float s in new[] { -1f, 1f }) Mats.Part(_iron, Mats.Cyl(0.011f, 0.10f, 4, 0.001f), HookModel.Steel, new Vector3(s * 0.040f, 0.715f, 0), new Vector3(0, 0, s * 150)).Scale = new Vector3(1, 1, 0.6f);
        Iron = _steel;
    }
}

/// <summary>A knapped stone tied in a split handle, or a forged hatchet. Handle along +Y, edge toward -Z.</summary>
public partial class AxeModel : Node3D
{
    static readonly StandardMaterial3D Flint = new() { AlbedoColor = new Color(0.30f, 0.31f, 0.32f), Roughness = 0.62f, NormalEnabled = true, NormalScale = 0.8f, NormalTexture = Models.Tex("cliff_side/nor.jpg"), Uv1Triplanar = true, Uv1Scale = Vector3.One * 3 };
    static Mesh? _head;
    Node3D _stone = null!, _forged = null!;
    bool _iron;
    public bool Iron { get => _iron; set { _iron = value; if (_forged != null) (_forged.Visible, _stone.Visible) = (value, !value); } }

    /// <summary>A flat pebble with one side struck into an edge.</summary>
    static Mesh Head()
    {
        var m = new MeshData();
        // Rings from the back of the stone (+Z) to its edge (-Z): tall and thin there.
        var rings = new (float z, float high, float thick)[] { (0.088f, 0.0004f, 0.0004f), (0.086f, 0.018f, 0.013f), (0.075f, 0.036f, 0.024f), (0.03f, 0.044f, 0.030f), (-0.04f, 0.052f, 0.026f), (-0.10f, 0.070f, 0.014f), (-0.135f, 0.078f, 0.002f) };
        const int around = 10;
        foreach (var (z, high, thick) in rings)
            for (int j = 0; j <= around; j++)
            {
                float a = Mathf.Tau * j / around, chip = 1 + 0.10f * Mathf.Sin(j * 5.1f + z * 90);
                var n = new Vector3(Mathf.Cos(a) / Mathf.Max(thick, 0.008f), Mathf.Sin(a) / high, 0).Normalized();
                m.V.Add(new Vector3(Mathf.Cos(a) * thick * chip, Mathf.Sin(a) * high * chip, z));
                m.N.Add(n);
                m.U.Add(new Vector2((float)j / around, z));
            }
        for (int i = 0; i < rings.Length - 1; i++) for (int j = 0; j < around; j++) { int a = i * (around + 1) + j; m.Quad(a, a + 1, a + around + 1, a + around + 2); }
        return m.Commit();
    }

    public override void _Ready()
    {
        AddChild(_stone = new Node3D());
        Mats.Part(_stone, Shapes.Tube([new(0, -0.16f, 0.012f), new(0, 0.02f, 0), new(0, 0.20f, -0.006f), new(0, 0.38f, 0)], [0.017f, 0.0145f, 0.015f, 0.021f], 9), Models.Deck[2]);
        Mats.Part(_stone, _head ??= Head(), Flint, new Vector3(0, 0.32f, -0.012f));
        foreach (float y in new[] { 0.265f, 0.285f, 0.355f, 0.375f }) Mats.Part(_stone, Mats.Cyl(0.026f, 0.017f, 10), Mats.Rope, new Vector3(0, y, 0));
        foreach (int s in new[] { -1, 1 }) Mats.Part(_stone, Mats.Cyl(0.007f, 0.13f, 6), Mats.Rope, new Vector3(s * 0.028f, 0.32f, -0.004f), new Vector3(s * 28, 0, 0));
        AddChild(_forged = new Node3D());
        Models.Add(_forged, "hatchet", 0.52f, new Vector3(0, 0.11f, 0), new Vector3(0, 180, 0));
        Iron = _iron;
    }
}

/// <summary>Plank paddle, blade toward -Y.</summary>
public partial class PaddleModel : Node3D
{
    public override void _Ready()
    {
        Mats.Part(this, Mats.Cyl(0.017f, 1.25f, 10), Models.Deck[2], new Vector3(0, 0.1f, 0));
        Mats.Part(this, Mats.Box(0.17f, 0.46f, 0.022f), Models.Deck[1], new Vector3(0, -0.68f, 0));
        foreach (float y in new[] { -0.52f, -0.46f }) Mats.Part(this, Mats.Cyl(0.024f, 0.035f, 10), Mats.Rope, new Vector3(0, y, 0));
        Mats.Part(this, Mats.Cyl(0.016f, 0.14f, 8), Models.Deck[2], new Vector3(0, 0.72f, 0), new Vector3(0, 0, 90));
    }
}

/// <summary>Building mallet.</summary>
public partial class HammerModel : Node3D
{
    public override void _Ready()
    {
        Mats.Part(this, Mats.Cyl(0.015f, 0.42f, 10), Models.Deck[2], new Vector3(0, 0.08f, 0));
        Mats.Part(this, Mats.Cyl(0.048f, 0.17f, 14), Models.Deck[1], new Vector3(0, 0.29f, 0), new Vector3(90, 0, 0));
        foreach (float z in new[] { -0.07f, 0.07f }) Mats.Part(this, Mats.Cyl(0.050f, 0.02f, 14), Mats.Brass, new Vector3(0, 0.29f, z), new Vector3(90, 0, 0));
    }
}
