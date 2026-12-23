using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;
using N = System.Numerics;

namespace Rado.Client;

/// <summary>A garden spade, blade toward -Y.</summary>
public partial class ShovelModel : Node3D
{
    public override void _Ready() => Models.Add(this, "rusted_spade_01", 1.10f, new Vector3(0, -0.05f, 0));
}

/// <summary>A copper coil at the end of a pole, and by the hand a dial whose needle climbs. The coil is toward -Y, the dial looks at whoever holds it.</summary>
public partial class DetectorModel : Node3D
{
    public const float Slant = 58;
    static readonly StandardMaterial3D Face = Mats.Std(new Color(0.90f, 0.86f, 0.72f), 0.6f), Red = Mats.Std(new Color(0.78f, 0.16f, 0.10f), 0.5f), Ink = Mats.Std(new Color(0.08f, 0.06f, 0.05f)), Copper = Mats.Std(new Color(0.86f, 0.44f, 0.24f), 0.32f, 0.9f);
    readonly StandardMaterial3D _bulb = new() { AlbedoColor = new Color(0.45f, 0.10f, 0.05f), Roughness = 0.2f, EmissionEnabled = true, Emission = new Color(1, 0.22f, 0.08f), EmissionEnergyMultiplier = 0 };
    Node3D _needle = null!;
    /// <summary>0..1: where the needle stands.</summary>
    public float Level { set => _needle.Rotation = new Vector3(0, Mathf.Lerp(1.05f, -1.05f, value), 0); }
    /// <summary>0..1: the little lamp.</summary>
    public float Glow { set => _bulb.EmissionEnergyMultiplier = value * 6; }

    public override void _Ready()
    {
        Mats.Part(this, Mats.Cyl(0.0135f, 0.74f, 10), Models.Deck[2], new Vector3(0, 0.06f, 0));
        Mats.Part(this, Mats.Cyl(0.0095f, 0.50f, 10), Mats.Brass, new Vector3(0, -0.52f, 0));
        foreach (float y in new[] { -0.30f, 0.02f, 0.42f }) Mats.Part(this, Mats.Cyl(0.017f, 0.026f, 12), Mats.Brass, new Vector3(0, y, 0));
        Mats.Part(this, Mats.Cyl(0.018f, 0.12f, 12), ArmModel.Leather, new Vector3(0, 0.12f, 0));
        // The wire winds down to the coil.
        Mats.Part(this, Shapes.Tube([.. Enumerable.Range(0, 90).Select(k => new Vector3(Mathf.Cos(k * 0.72f) * 0.0155f, -0.05f - k * 0.0078f, Mathf.Sin(k * 0.72f) * 0.0155f))], [.. Enumerable.Repeat(0.0028f, 90)], 5, 1), Copper);
        var coil = new Node3D { Position = new Vector3(0, -0.77f, 0), RotationDegrees = new Vector3(-Slant, 0, 0) };
        AddChild(coil);
        Mats.Part(coil, new TorusMesh { InnerRadius = 0.105f, OuterRadius = 0.145f, Rings = 30, RingSegments = 10 }, Copper).Scale = new Vector3(1, 0.8f, 1);
        for (int k = 0; k < 10; k++) { float a = k * Mathf.Tau / 10; Mats.Part(coil, Mats.Box(0.050f, 0.040f, 0.012f), Mats.Rope, new Vector3(Mathf.Cos(a) * 0.125f, 0, Mathf.Sin(a) * 0.125f), new Vector3(0, -k * 36, 0)); }
        foreach (int k in new[] { 0, 90 }) Mats.Part(coil, Mats.Box(0.24f, 0.010f, 0.016f), Models.Deck[1], default, new Vector3(0, k + 45, 0));
        // The box: brass, a cream dial with a red end, and the lamp.
        var box = new Node3D { Position = new Vector3(0, -0.06f, -0.032f), RotationDegrees = new Vector3(-42, 0, 0) };
        AddChild(box);
        Mats.Part(box, Mats.Box(0.104f, 0.040f, 0.090f), Mats.Brass);
        foreach (float x in new[] { -0.045f, 0.045f }) foreach (float z in new[] { -0.038f, 0.038f }) Mats.Part(box, Mats.Cyl(0.0035f, 0.044f, 8), Mats.Iron, new Vector3(x, 0, z));
        Mats.Part(box, Mats.Cyl(0.036f, 0.004f, 28), Mats.Iron, new Vector3(0, 0.0205f, 0.004f));
        Mats.Part(box, Mats.Cyl(0.032f, 0.004f, 28), Face, new Vector3(0, 0.0222f, 0.004f));
        for (int k = 0; k <= 8; k++)
        {
            float a = Mathf.Lerp(1.05f, -1.05f, k / 8f);
            Mats.Part(box, Mats.Box(0.0016f, 0.001f, k % 4 == 0 ? 0.008f : 0.005f), k > 5 ? Red : Ink, new Vector3(-Mathf.Sin(a) * 0.026f, 0.0245f, 0.018f - Mathf.Cos(a) * 0.026f - 0.008f), new Vector3(0, Mathf.RadToDeg(a), 0));
        }
        box.AddChild(_needle = new Node3D { Position = new Vector3(0, 0.0252f, 0.012f) });
        Mats.Part(_needle, Mats.Box(0.0018f, 0.001f, 0.026f), Red, new Vector3(0, 0, -0.012f));
        Mats.Part(_needle, Mats.Cyl(0.004f, 0.003f, 10), Mats.Brass);
        Mats.Part(box, Mats.Cyl(0.008f, 0.010f, 12), Mats.Iron, new Vector3(0.041f, 0.022f, -0.034f));
        Mats.Part(box, new SphereMesh { Radius = 0.0065f, Height = 0.013f, RadialSegments = 12, Rings = 6 }, _bulb, new Vector3(0.041f, 0.028f, -0.034f));
        Level = 0;
    }
}

/// <summary>What comes out of the ground. The lid is a child of that name, and opens around X.</summary>
public static class Boxes
{
    static StandardMaterial3D Metal(Color c, float metal, float rough) => new()
    {
        AlbedoColor = c, AlbedoTexture = Models.Tex("sand/diff.jpg"), NormalEnabled = true, NormalTexture = Models.Tex("sand/nor.jpg"), NormalScale = 0.8f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 6, Roughness = rough, Metallic = metal,
    };
    static readonly StandardMaterial3D Rusty = Metal(new Color(0.60f, 0.33f, 0.20f), 0.45f, 0.75f), Painted = Metal(new Color(0.34f, 0.52f, 0.50f), 0.1f, 0.7f), Safe = Metal(new Color(0.30f, 0.33f, 0.32f), 0.5f, 0.55f), Dark = Mats.Std(new Color(0.03f, 0.025f, 0.02f), 1);

    public static Node3D Of(BuriedKind kind)
    {
        var n = new Node3D();
        var lid = new Node3D { Name = "Lid" };
        switch (kind)
        {
            case BuriedKind.Tin:
                // A biscuit tin, its paint half gone.
                Hollow(n, new Vector3(0.36f, 0.15f, 0.25f), 0.006f, Rusty);
                foreach (float z in new[] { -0.1265f, 0.1265f }) Mats.Part(n, Mats.Box(0.30f, 0.075f, 0.002f), Painted, new Vector3(0.01f, 0.07f, z));
                lid.Position = new Vector3(0, 0.15f, -0.125f);
                n.AddChild(lid);
                Mats.Part(lid, Mats.Box(0.372f, 0.030f, 0.262f), Rusty, new Vector3(0, 0.002f, 0.125f));
                Mats.Part(lid, Mats.Box(0.28f, 0.006f, 0.17f), Painted, new Vector3(0, 0.018f, 0.125f));
                break;
            case BuriedKind.Suitcase:
                // The model stands on its hinges: laid down with the handle in front, its upper half is the lid.
                var flat = new Node3D { Position = new Vector3(0, 0.09f, -0.17f), Basis = new Basis(Vector3.Up, Mathf.Pi) * new Basis(Vector3.Right, -Mathf.Pi / 2) };
                n.AddChild(flat);
                var bag = GD.Load<PackedScene>("res://assets/polyhaven/vintage_suitcase/vintage_suitcase.gltf").Instantiate<Node3D>();
                bag.Position = new Vector3(-0.4585f, 0, 0);
                flat.AddChild(bag);
                foreach (var part in bag.FindChildren("*_top*", "Node3D", true, false).Cast<Node3D>()) part.Name = "Lid";
                break;
            default:
                Hollow(n, new Vector3(0.44f, 0.30f, 0.34f), 0.022f, Safe);
                foreach (float x in new[] { -0.215f, 0.215f }) foreach (float z in new[] { -0.165f, 0.165f }) Mats.Part(n, Mats.Box(0.035f, 0.30f, 0.035f), Mats.Brass, new Vector3(x, 0.15f, z));
                lid.Position = new Vector3(0, 0.30f, -0.17f);
                n.AddChild(lid);
                Mats.Part(lid, Mats.Box(0.46f, 0.045f, 0.36f), Safe, new Vector3(0, 0.022f, 0.17f));
                foreach (float x in new[] { -0.16f, 0.16f }) Mats.Part(lid, Mats.Box(0.04f, 0.052f, 0.37f), Mats.Brass, new Vector3(x, 0.022f, 0.17f));
                // The dial, on the front.
                Mats.Part(n, Mats.Cyl(0.050f, 0.02f, 26), Mats.Brass, new Vector3(0, 0.17f, 0.175f), new Vector3(90, 0, 0));
                Mats.Part(n, Mats.Cyl(0.030f, 0.035f, 18), Mats.Iron, new Vector3(0, 0.17f, 0.182f), new Vector3(90, 0, 0));
                foreach (float x in new[] { -1f, 1f }) Mats.Part(n, Shapes.Tube([new(x * 0.222f, 0.20f, -0.07f), new(x * 0.262f, 0.16f, -0.05f), new(x * 0.262f, 0.16f, 0.05f), new(x * 0.222f, 0.20f, 0.07f)], [0.009f, 0.009f, 0.009f, 0.009f], 7), Mats.Iron);
                break;
        }
        return n;
    }

    static void Hollow(Node3D n, Vector3 size, float thick, Material m)
    {
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(n, Mats.Box(size.X, size.Y, thick), m, new Vector3(0, size.Y / 2, s * (size.Z - thick) / 2));
            Mats.Part(n, Mats.Box(thick, size.Y, size.Z - 2 * thick), m, new Vector3(s * (size.X - thick) / 2, size.Y / 2, 0));
        }
        Mats.Part(n, Mats.Box(size.X, thick, size.Z), m, new Vector3(0, thick / 2, 0));
        Mats.Part(n, Mats.Box(size.X - 2 * thick, 0.004f, size.Z - 2 * thick), Dark, new Vector3(0, size.Y * 0.3f, 0));
    }

    /// <summary>k: 0 shut, 1 wide open.</summary>
    public static void Open(Node3D box, BuriedKind kind, float k)
    {
        if (box.FindChild("Lid", true, false) is Node3D lid) lid.Rotation = kind == BuriedKind.Suitcase ? new Vector3(Mathf.Pi + k * 1.9f, 0, 0) : new Vector3(-1.9f * k, 0, 0);
    }
}

public partial class IslandView
{
    sealed class Risen { public required Node3D Box; public required MeshInstance3D Heap; public float Out, Lid, Dug; }
    readonly Dictionary<int, Risen> _risen = [];

    /// <summary>Each stroke lifts the box a little and throws more earth beside it. An empty one stays there, open.</summary>
    void RiseBoxes(Island isle, bool now)
    {
        foreach (var b in isle.Hidden)
        {
            float k = isle.DigOf(b);
            if (!_risen.TryGetValue(b.Id, out var r))
            {
                if (k == 0) continue;
                r = new() { Box = Boxes.Of(b.Kind), Heap = Mats.Part(Placed(b.At.G(), b.Turn), new ArrayMesh(), EarthOf(isle, b.At)) };
                var place = Placed(b.At.G(), 0);
                place.Basis = new Basis(new Quaternion(Vector3.Up, Up(isle, b.At.X, b.At.Z, 0.35f))) * new Basis(Vector3.Up, b.Turn);
                place.AddChild(r.Box);
                _risen[b.Id] = r;
                if (now) (r.Out, r.Lid) = (k, k == 1 ? 1 : 0);
            }
            if (r.Dug != k) r.Heap.Mesh = Spoil(isle, b.At.G(), b.Turn, b.Id, 1, r.Dug = k);
            r.Out = Mathf.MoveToward(r.Out, k, 0.03f);
            r.Lid = Mathf.MoveToward(r.Lid, k == 1 && r.Out > 0.95f ? 1 : 0, 0.035f);
            r.Box.Position = new Vector3(0, Mathf.Lerp(-0.34f, b.Kind switch { BuriedKind.Tin => 0.01f, BuriedKind.Suitcase => 0.075f, _ => -0.06f }, r.Out), 0);
            Boxes.Open(r.Box, b.Kind, r.Lid);
        }
    }

    static StandardMaterial3D EarthOf(Island isle, N.Vector3 at) => isle.Kind == IslandKind.Volcano ? Ash : isle.Kind == IslandKind.Atoll || isle.Inland(at.X, at.Z) < 8 ? Shore : Loam;

    /// <summary>Loose earth thrown round a hole, mostly to one side, lying on the ground as it is there. Dark in the middle, where it was dug.</summary>
    static ArrayMesh Spoil(Island isle, Vector3 at, float turn, int seed, float size, float dug)
    {
        const int around = 44, across = 13;
        var noise = new FastNoiseLite { Seed = seed, Frequency = 3.4f, FractalOctaves = 4 };
        var m = new MeshData();
        var place = new Basis(Vector3.Up, turn);
        for (int i = 0; i <= around; i++)
            for (int j = 0; j <= across; j++)
            {
                float a = Mathf.Tau * (i % around) / around, k = (float)j / across, side = 0.60f + 0.40f * Mathf.Sin(a + 0.5f);
                float edge = 0.47f + (0.10f + 0.24f * side) * dug + 0.10f * noise.GetNoise2D(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f), r = k * edge, rim = 0.34f + 0.08f * dug;
                // Flat in the hole, up at its rim, then crumbling outward.
                float up = Mathf.SmoothStep(rim - 0.09f, rim, r) * (1 - Mathf.SmoothStep(rim, edge, r)), clod = 1 + 0.9f * noise.GetNoise2D(Mathf.Cos(a) * r * 2.2f, Mathf.Sin(a) * r * 2.2f);
                var flat = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r) * size;
                var world = at + place * flat;
                m.V.Add(flat with { Y = isle.HeightAt(world.X, world.Z) - at.Y + (0.016f + up * (0.04f + 0.13f * dug) * side * clod - Mathf.SmoothStep(0.86f, 1, k) * 0.05f) * size });
                m.C.Add((Colors.White * Mathf.Lerp(0.26f, 1, Mathf.SmoothStep(rim - 0.16f, rim, r))) with { A = 1 });
            }
        const int row = across + 1;
        for (int i = 0; i <= around; i++)
            for (int j = 0; j <= across; j++)
            {
                Vector3 V(int u, int v) => m.V[(u + around) % around * row + Math.Clamp(v, 0, across)];
                var n = (V(i + 1, Math.Max(j, 1)) - V(i - 1, Math.Max(j, 1))).Cross(V(i, j + 1) - V(i, j - 1));
                m.N.Add(n.Y < 0 ? -n.Normalized() : n.LengthSquared() < 1e-12f ? Vector3.Up : n.Normalized());
            }
        for (int i = 0; i < around; i++) for (int j = 0; j < across; j++) m.Quad(i * row + j, i * row + j + 1, (i + 1) * row + j, (i + 1) * row + j + 1);
        return m.Commit();
    }

    static StandardMaterial3D Turned(Color c) => new() { VertexColorUseAsAlbedo = true, AlbedoTexture = Models.Tex("sand/diff.jpg"), AlbedoColor = c, NormalEnabled = true, NormalTexture = Models.Tex("sand/nor.jpg"), NormalScale = 1.4f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 1.6f, Roughness = 1 };
    static readonly StandardMaterial3D Shore = Turned(new Color(1.40f, 1.36f, 1.24f)), Loam = Turned(new Color(0.52f, 0.36f, 0.24f)), Ash = Turned(new Color(0.30f, 0.30f, 0.32f));
}

public partial class Main
{
    Node3D _shovel = null!, _wand = null!;
    DetectorModel _dial = null!;
    float _delve, _pingIn, _glow, _needle;
    Item? _turned;

    /// <summary>The blade needs an instant to reach the ground: the earth answers then.</summary>
    void Delve()
    {
        if (_world.StrikeCooldown > 0) return;
        _delve = 1;
        _sounds.Play("thrust", -14);
        _world.Shovel((-_cam.GlobalBasis.Z).S());
    }

    // Time, place of the hands, and how the shovel leans: at rest, lifted, in the ground, pulled back, emptied to the side.
    static readonly (float t, Vector3 at, Vector3 turn)[] Digs =
    [
        (0, new(0.30f, -0.27f, -0.52f), new(64, 20, 20)), (0.17f, new(0.22f, -0.12f, -0.42f), new(48, 12, 10)), (0.36f, new(0.09f, -0.27f, -0.76f), new(66, 4, 3)),
        (0.60f, new(0.14f, -0.24f, -0.64f), new(88, 4, 8)), (0.80f, new(0.32f, -0.22f, -0.54f), new(90, -30, 24)), (1, new(0.30f, -0.27f, -0.52f), new(64, 20, 20)),
    ];

    void DrawDig(float dt)
    {
        _shovel.Visible = _tool == Tool.Shovel && !BareHands;
        _wand.Visible = _tool == Tool.Detector && !BareHands;
        _delve = Mathf.MoveToward(_delve, 0, dt / 0.68f);
        float k = 1 - _delve;
        if (_shovel.Visible)
        {
            int i = 1;
            while (i < Digs.Length - 1 && Digs[i].t < k) i++;
            float between = Mathf.SmoothStep(Digs[i - 1].t, Digs[i].t, k);
            (_shovel.Position, _shovel.RotationDegrees) = (Digs[i - 1].at.Lerp(Digs[i].at, between), Digs[i - 1].turn.Lerp(Digs[i].turn, between));
        }
        if (_turned is { } earth && k > 0.34f)
        {
            _turned = null;
            _kick = Mathf.Max(_kick, 0.3f);
            _sounds.Play("dig", -2);
            var way = -_cam.GlobalBasis.Z;
            var at = _world.Player.Ground.G() + new Vector3(way.X, 0, way.Z).Normalized() * 0.95f;
            Splinters(at with { Y = _world.Island.HeightAt(at.X, at.Z) + 0.05f }, _world.Island.Kind == IslandKind.Volcano ? new Color(0.13f, 0.13f, 0.14f) : earth == Item.Sand ? new Color(0.80f, 0.72f, 0.56f) : new Color(0.30f, 0.20f, 0.13f));
        }
        if (!_wand.Visible) { _pingIn = 0; return; }
        float signal = _world.Signal;
        // It sweeps from side to side while walking.
        float sweep = Mathf.Sin(_step * Mathf.Pi) * _walk;
        _wand.Position = new Vector3(0.24f + sweep * 0.05f, -0.27f, -0.42f);
        _wand.RotationDegrees = new Vector3(DetectorModel.Slant, 6 + sweep * 9, 0);
        _needle = Mathf.Lerp(_needle, signal <= 0 ? 0 : Mathf.Clamp(signal + Mathf.Sin((float)_elapsed * 31) * 0.012f, 0, 1), 1 - Mathf.Exp(-dt * 9));
        _glow = Mathf.MoveToward(_glow, 0, dt * 5);
        if (signal > 0 && (_pingIn -= dt) <= 0)
        {
            // One a second far away, a roll right above it.
            _pingIn = Mathf.Lerp(1.25f, 0.11f, Mathf.Pow(signal, 1.5f));
            _glow = 1;
            _sounds.Play("ping", -17 + signal * 8);
        }
        (_dial.Level, _dial.Glow) = (_needle, _glow);
    }

    /// <summary>With the detector above something, or the shovel ready to bite.</summary>
    string? DigHint()
    {
        if (_tool == Tool.Detector && _world.Signal > 0.985f) return T(_world.Inventory[Item.Shovel] > 0 ? "detector.here" : "detector.noshovel");
        if (_tool != Tool.Shovel || _world.DigSite is not var (at, box)) return null;
        if (box is { } b)
        {
            (_hintAt, _hud.Cut) = (at + N.Vector3.UnitY * 0.15f, _world.Island.DigOf(b));
            if (_world.Island.DigOf(b) > 0) return T("hint.unearth");
        }
        return _pitch < -0.45f ? T("hint.shovel", T("item." + _world.EarthAt(at)).ToLowerInvariant()) : null;
    }
}
