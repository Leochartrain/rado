using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using Rado.Sim.Sea;

namespace Rado.Client;

/// <summary>
/// The sea floor around the camera: one displaced sheet, then rocks, corals and kelp in square chunks.
/// Everything is placed from world coordinates, so a place looks the same each time.
/// </summary>
public partial class SeabedView : Node3D
{
    const float Chunk = 20;
    const int Reach = 3;

    static ShaderMaterial Shade(string name) => new() { Shader = GD.Load<Shader>($"res://shaders/{name}.gdshader") };
    readonly ShaderMaterial _sand = Shade("seabed"), _weed = Shade("weed"), _kelp = Shade("weed"), _rock = Stone("cliff_side", 0.30f, 0.75f, 1.1f), _coral = Stone("coral_ground_02", 0.9f, 0.10f, 0.7f);
    readonly Dictionary<Vector2I, Node3D> _chunks = [];
    readonly Mesh[] _crags = [Shapes.Rock(3), Shapes.Rock(8), Shapes.Rock(21)];
    readonly Mesh _pebble = Shapes.Rock(5, 14), _tuft = Weed(), _plant = Kelp();
    readonly Mesh[] _corals = [Corals.Branch(), Corals.Plates(), Corals.Brain(), Corals.Tubes()];
    static readonly Color[] Tints = [new(1.25f, 0.42f, 0.32f), new(1.15f, 0.72f, 0.28f), new(0.72f, 0.50f, 0.78f), new(1.25f, 1.12f, 0.88f), new(0.32f, 0.78f, 0.70f), new(1.20f, 0.56f, 0.62f)];
    MeshInstance3D _floor = null!;

    internal static ShaderMaterial Stone(string tex, float scale, float weed, float bump)
    {
        var m = Shade("stone");
        m.SetShaderParameter("diff", Models.Tex(tex + "/diff.jpg"));
        m.SetShaderParameter("nor", Models.Tex(tex + "/nor.jpg"));
        m.SetShaderParameter("noise", Mats.Noise);
        m.SetShaderParameter("scale", scale);
        m.SetShaderParameter("weed", weed);
        m.SetShaderParameter("bump", bump);
        return m;
    }

    public override void _Ready()
    {
        foreach (var (name, tex) in new[] { ("sand_diff", "sand/diff"), ("sand_nor", "sand/nor"), ("rock_diff", "cliff_side/diff"), ("rock_nor", "cliff_side/nor"), ("coral_diff", "coral_ground_02/diff") })
            _sand.SetShaderParameter(name, Models.Tex(tex + ".jpg"));
        _sand.SetShaderParameter("noise", Mats.Noise);
        _kelp.SetShaderParameter("bend", 0.75f);
        _kelp.SetShaderParameter("low", new Color(0.24f, 0.22f, 0.10f));
        _kelp.SetShaderParameter("high", new Color(0.56f, 0.52f, 0.20f));
        AddChild(_floor = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(280, 280), SubdivideWidth = 139, SubdivideDepth = 139 }, MaterialOverride = _sand,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(new Vector3(-140, -55, -140), new Vector3(280, 52, 280)),
        });
    }

    public void Sync(World w, Vector3 cam, float time)
    {
        _sand.SetShaderParameter("caustic_time", time);
        var flow = w.Wind.Current;
        foreach (var m in new[] { _weed, _kelp, _rock, _coral }) m.SetShaderParameter("time", time);
        _kelp.SetShaderParameter("current", new Vector2(flow.X, flow.Y));
        _floor.GlobalPosition = new Vector3(Mathf.Snapped(cam.X, 2f), 0, Mathf.Snapped(cam.Z, 2f));
        var at = new Vector2I(Mathf.FloorToInt(cam.X / Chunk), Mathf.FloorToInt(cam.Z / Chunk));
        foreach (var k in _chunks.Keys.Where(k => Math.Max(Math.Abs(k.X - at.X), Math.Abs(k.Y - at.Y)) > Reach + 1).ToList()) { _chunks[k].QueueFree(); _chunks.Remove(k); }
        // The nearest missing chunk, one per frame: no hitch when moving. All of them the first time.
        bool first = _chunks.Count == 0;
        foreach (var k in Around().Select(o => at + o).Where(k => !_chunks.ContainsKey(k)).ToList())
        {
            AddChild(_chunks[k] = Fill(w, k));
            if (!first) break;
        }
    }

    static Vector2I[]? _around;
    static Vector2I[] Around() => _around ??= [.. from x in Enumerable.Range(-Reach, 2 * Reach + 1) from z in Enumerable.Range(-Reach, 2 * Reach + 1) orderby x * x + z * z select new Vector2I(x, z)];

    Node3D Fill(World w, Vector2I k)
    {
        var node = new Node3D { Position = new Vector3(k.X * Chunk, 0, k.Y * Chunk) };
        var rng = new Random(unchecked(k.X * 73856093 ^ k.Y * 19349663));
        float U() => (float)rng.NextDouble();
        List<(Transform3D, Color)> weeds = [], kelp = [], pebbles = [];
        var crags = new List<(Transform3D, Color)>[] { [], [], [] };
        var corals = new List<(Transform3D, Color)>[] { [], [], [], [] };
        (float x, float z, float h) Spot() { float x = (k.X + U()) * Chunk, z = (k.Y + U()) * Chunk; return (x, z, w.GroundAt(x, z)); }
        // Nothing of this grows on the beach.
        const float shallow = -1.3f;
        Transform3D Put(float x, float y, float z, Vector3 size) => new(new Basis(Vector3.Up, U() * Mathf.Tau).Scaled(size), new Vector3(x - k.X * Chunk, y, z - k.Y * Chunk));

        for (int cx = Mathf.FloorToInt(k.X * Chunk / Crags.Cell); cx * Crags.Cell < (k.X + 1) * Chunk; cx++)
            for (int cz = Mathf.FloorToInt(k.Y * Chunk / Crags.Cell); cz * Crags.Cell < (k.Y + 1) * Chunk; cz++)
                if (w.Crags.InCell(cx, cz) is { } c && !w.Island.Covers(c.Position.X, c.Position.Z) && Mathf.FloorToInt(c.Position.X / Chunk) == k.X && Mathf.FloorToInt(c.Position.Z / Chunk) == k.Y)
                    crags[Math.Abs(cx + cz) % 3].Add((new Transform3D(new Basis(Vector3.Up, c.Turn).Scaled(Vector3.One * c.Radius), c.Position.G() - node.Position), Colors.White * (0.75f + U() * 0.35f)));
        for (int i = 0; i < 26; i++)
        {
            var (x, z, h) = Spot();
            if (h > shallow) continue;
            float slope = w.Island.Covers(x, z) && h > Seabed.HeightAt(x, z) + 0.1f ? 0.1f : Seabed.SlopeAt(x, z);
            if (U() < 0.25f + slope) pebbles.Add((Put(x, h, z, Vector3.One * (0.12f + U() * U() * 0.6f)), Colors.White * (0.7f + U() * 0.4f)));
            if (slope < 0.6f && U() < 0.5f && h > -24) { float s = 0.6f + U() * 1.5f; weeds.Add((Put(x + U(), h - 0.05f, z + U(), new Vector3(1.4f / Mathf.Sqrt(s), 1, 1.4f / Mathf.Sqrt(s)) * s), Colors.White * (0.8f + U() * 0.4f))); }
        }
        for (int i = 0; i < 130; i++)
        {
            // Gardens: crowded in places, bare in others.
            var (x, z, h) = Spot();
            if (h < -12.6f || h > shallow || U() > 0.12f + 1.3f * Mathf.Max(0, Mathf.Sin(x * 0.17f + 2 * Mathf.Sin(z * 0.07f)) * Mathf.Sin(z * 0.15f + 1.1f))) continue;
            // Corals of a kind grow together.
            int kind = (int)(Mathf.PosMod(Mathf.Sin(x * 0.21f + z * 0.05f) + Mathf.Sin(z * 0.19f), 1f) * 3.999f);
            var tint = Tints[(kind * 2 + (int)(U() * 2.4f)) % Tints.Length] * (1.5f + U() * 0.7f);
            corals[kind].Add((Put(x, h - 0.04f, z, Vector3.One * (0.4f + U() * U() * 1.3f)), tint));
        }
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 5; j++)
            {
                float x = (k.X + (i + U()) / 5) * Chunk, z = (k.Y + (j + U()) / 5) * Chunk, d = w.Island.Covers(x, z) ? 0 : Seabed.KelpAt(x, z);
                if (d <= 0 || U() > d) continue;
                int stems = U() < 0.45f ? 3 : 2;
                for (int s = 0; s < stems; s++)
                {
                    float px = x + (U() - 0.5f) * 1.3f, pz = z + (U() - 0.5f) * 1.3f, h = Seabed.HeightAt(px, pz);
                    float tall = Mathf.Min(-h - 1.6f, 13) * (0.62f + U() * 0.38f), wide = 0.8f + U() * 0.5f;
                    kelp.Add((Put(px, h - 0.05f, pz, new Vector3(wide, tall, wide)), Colors.White * (0.75f + U() * 0.5f)));
                }
            }

        void Many(Mesh mesh, Material mat, List<(Transform3D t, Color c)> all)
        {
            if (all.Count == 0) return;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = all.Count };
            for (int i = 0; i < all.Count; i++) { mm.SetInstanceTransform(i, all[i].t); mm.SetInstanceColor(i, all[i].c); }
            node.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        for (int i = 0; i < 3; i++) Many(_crags[i], _rock, crags[i]);
        for (int i = 0; i < 4; i++) Many(_corals[i], _coral, corals[i]);
        Many(_pebble, _rock, pebbles);
        Many(_tuft, _weed, weeds);
        Many(_plant, _kelp, kelp);
        return node;
    }

    static void Ribbon(SurfaceTool st, ref int n, Vector3 root, Vector3 side, Func<float, Vector3> path, float width, int steps, bool leaf = false)
    {
        for (int i = 0; i <= steps; i++)
        {
            float k = (float)i / steps;
            var p = root + path(k);
            foreach (float s in new[] { -1f, 1f }) { st.SetUV(new Vector2(s * 0.5f + 0.5f, Mathf.Clamp(p.Y, 0, 1))); st.AddVertex(p + side * s * width * (leaf ? (0.25f + 0.75f * Mathf.Min(1, k * 3)) * (1 - k * k * k) : 1 - k * k)); }
            if (i < steps) foreach (int v in new[] { 0, 1, 2, 2, 1, 3 }) st.AddIndex(n + i * 2 + v);
        }
        n += 2 * (steps + 1);
    }

    /// <summary>A tuft of ribbons, one unit tall.</summary>
    public static ArrayMesh Weed()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int n = 0;
        for (int b = 0; b < 7; b++)
        {
            float a = b * 2.4f, r = 0.05f + b * 0.018f, tall = 0.55f + (b * 37 % 10) * 0.045f;
            var o = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            Ribbon(st, ref n, o, new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)), k => o * k * 1.5f + Vector3.Up * k * tall, 0.022f, 6);
        }
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>Giant kelp, one unit tall and stretched to the depth: a stem and long blades all the way up.</summary>
    static ArrayMesh Kelp()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int n = 0;
        foreach (var side in new[] { Vector3.Right, Vector3.Back }) Ribbon(st, ref n, Vector3.Zero, side, k => Vector3.Up * k, 0.028f, 9);
        for (int b = 0; b < 26; b++)
        {
            float a = b * 2.4f, y = 0.05f + b * 0.036f, len = 0.62f - 0.25f * y;
            var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            Ribbon(st, ref n, Vector3.Up * y, new Vector3(-o.Z * 0.05f, 0.0125f, o.X * 0.05f), k => o * len * Mathf.Sin(k * 1.7f) + Vector3.Up * (0.030f * k - 0.045f * k * k + 0.004f * Mathf.Sin(k * 9 + b)), 1, 5, leaf: true);
        }
        st.GenerateNormals();
        return st.Commit();
    }
}

/// <summary>Coral colonies, about one unit wide.</summary>
static class Corals
{
    static ArrayMesh Merge(IEnumerable<(Mesh mesh, Transform3D t)> parts)
    {
        var st = new SurfaceTool();
        foreach (var (m, t) in parts) st.AppendFrom(m, 0, t);
        return st.Commit();
    }

    public static ArrayMesh Branch()
    {
        List<(Mesh, Transform3D)> parts = [];
        for (int i = 0; i < 9; i++)
        {
            float a = i * 2.4f, lean = 0.12f + i * 0.045f;
            var tip = new Vector3(Mathf.Cos(a) * lean * 1.2f, 0.62f - i * 0.03f, Mathf.Sin(a) * lean * 1.2f);
            parts.Add((Shapes.Tube([Vector3.Down * 0.1f, tip * 0.5f + Vector3.Up * 0.03f, tip], [0.065f, 0.045f, 0.022f], 5, 2), Transform3D.Identity));
            foreach (float s in new[] { -1f, 1f })
                parts.Add((Shapes.Tube([tip * 0.45f, tip * 0.8f + new Vector3(Mathf.Cos(a + s) * 0.13f, 0.05f, Mathf.Sin(a + s) * 0.13f)], [0.036f, 0.018f], 4, 2), Transform3D.Identity));
        }
        return Merge(parts);
    }

    public static ArrayMesh Plates()
    {
        List<(Mesh, Transform3D)> parts = [(Shapes.Tube([Vector3.Down * 0.1f, Vector3.Up * 0.42f], [0.12f, 0.08f], 7, 2), Transform3D.Identity)];
        for (int i = 0; i < 4; i++)
        {
            float a = i * 2.4f;
            parts.Add((Shapes.Lump(30 + i, 0.5f, new Vector3(0.42f - i * 0.05f, 0.032f, 0.36f - i * 0.04f), 14), new Transform3D(new Basis(new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a)), 0.16f), new Vector3(Mathf.Cos(a) * 0.13f, 0.16f + i * 0.10f, Mathf.Sin(a) * 0.13f))));
        }
        return Merge(parts);
    }

    public static ArrayMesh Brain() => Merge([(Shapes.Lump(41, 0.16f, new Vector3(0.44f, 0.34f, 0.42f), 18), new Transform3D(Basis.Identity, Vector3.Up * 0.12f)), (Shapes.Lump(42, 0.16f, new Vector3(0.24f, 0.20f, 0.22f), 12), new Transform3D(Basis.Identity, new Vector3(0.45f, 0.06f, 0.1f)))]);

    public static ArrayMesh Tubes()
    {
        List<(Mesh, Transform3D)> parts = [];
        for (int i = 0; i < 6; i++)
        {
            float a = i * 2.4f, r = 0.07f + i * 0.04f, tall = 0.62f - i * 0.07f;
            var o = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            // The lip turns back into the tube.
            parts.Add((Shapes.Tube([o + Vector3.Down * 0.1f, o * 1.4f + Vector3.Up * tall * 0.5f, o * 1.8f + Vector3.Up * tall, o * 1.8f + Vector3.Up * tall * 0.93f], [0.05f, 0.065f, 0.082f, 0.045f], 7, 2), Transform3D.Identity));
        }
        return Merge(parts);
    }
}

/// <summary>Sunken ships and their chests.</summary>
public partial class WreckView : Node3D
{
    sealed class Ship { public required Node3D Root; public required Node3D[] Lids; public required long[] Ids; }
    readonly Dictionary<long, Ship> _ships = [];
    readonly List<ShaderMaterial> _mats = [];
    Mesh _hull = null!, _rigging = null!;

    public override void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://assets/polyhaven/ship/ship.gltf").Instantiate();
        foreach (var m in scene.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
            if (((string)m.Name).Contains("hull")) _hull = m.Mesh; else _rigging = m.Mesh;
        scene.Free();
    }

    ShaderMaterial Skin(string part, HullPart p)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/wreck.gdshader") };
        m.SetShaderParameter("diff", Models.Tex($"ship/{part}_diff.jpg"));
        m.SetShaderParameter("nor", Models.Tex($"ship/{part}_nor.jpg"));
        m.SetShaderParameter("noise", Mats.Noise);
        m.SetShaderParameter("from", p.From <= -10 ? -100f : p.From);
        m.SetShaderParameter("to", p.To >= 13 ? 100f : p.To);
        _mats.Add(m);
        return m;
    }

    public void Sync(World w, Vector3 cam, float time)
    {
        foreach (var m in _mats) m.SetShaderParameter("time", time);
        var near = w.Wrecks.Near(cam.X, cam.Z, 240).ToList();
        foreach (long id in _ships.Keys.Where(id => near.All(n => n.Id != id)).ToList()) { _ships[id].Root.QueueFree(); _ships.Remove(id); }
        foreach (var n in near)
        {
            if (!_ships.TryGetValue(n.Id, out var ship)) AddChild((_ships[n.Id] = ship = Build(w, n)).Root);
            for (int i = 0; i < ship.Lids.Length; i++)
            {
                float open = w.Reef.IsTaken(ship.Ids[i]) ? -1.9f : 0;
                ship.Lids[i].Rotation = new Vector3(Mathf.MoveToward(ship.Lids[i].Rotation.X, open, 0.06f), 0, 0);
            }
        }
    }

    Ship Build(World world, Wreck w)
    {
        var root = new Node3D();
        foreach (var p in w.Parts)
        {
            var hull = new Node3D { Transform = new Transform3D(new Basis(p.Rotation.G()), p.Position.G()) };
            root.AddChild(hull);
            Mats.Part(hull, _hull, Skin("hull", p)).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (p.Masts) Mats.Part(hull, _rigging, Skin("rigging", p)).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        // Planks scattered around the break.
        var rng = new Random((int)(w.Id >> 3));
        float U() => (float)rng.NextDouble();
        for (int i = 0; i < 14; i++)
        {
            float a = U() * Mathf.Tau, d = 3 + U() * 7, x = w.Position.X + Mathf.Cos(a) * d, z = w.Position.Z + Mathf.Sin(a) * d;
            Mats.Part(root, Mats.Box(1.2f + i % 4 * 0.5f, 0.06f, 0.22f), Models.Deck[i % 3], new Vector3(x, world.GroundAt(x, z) + 0.05f, z), new Vector3(U() * 16 - 8, U() * 360, U() * 24 - 12)).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        var lids = new Node3D[w.Caches.Count];
        for (int i = 0; i < lids.Length; i++)
        {
            var chest = new Node3D { Position = w.Caches[i].G() - Vector3.Up * 0.2f, RotationDegrees = new Vector3(U() * 14 - 7, U() * 360, U() * 14 - 7) };
            root.AddChild(chest);
            lids[i] = Props.Chest(chest);
            foreach (var m in chest.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        return new Ship { Root = root, Lids = lids, Ids = [.. Enumerable.Range(0, lids.Length).Select(i => World.CacheId(w, i))] };
    }
}
