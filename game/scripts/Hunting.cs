using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>An arrow: the point at the origin, looking toward -Z.</summary>
public partial class ArrowModel : Node3D
{
    public const float Long = 0.66f;
    static readonly StandardMaterial3D Flint = new() { AlbedoColor = new Color(0.36f, 0.37f, 0.38f), Roughness = 0.6f, NormalEnabled = true, NormalScale = 0.8f, NormalTexture = Models.Tex("cliff_side/nor.jpg"), Uv1Triplanar = true, Uv1Scale = Vector3.One * 6 };
    static readonly StandardMaterial3D Fletch = new() { AlbedoColor = new Color(0.52f, 0.60f, 0.24f), Roughness = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled }, Red = new() { AlbedoColor = new Color(0.72f, 0.20f, 0.13f), Roughness = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    /// <summary>Pale split wood, and the darker one of the bow.</summary>
    internal static readonly StandardMaterial3D Pale = Grain(new Color(0.78f, 0.60f, 0.38f)), Yew = Grain(new Color(0.60f, 0.34f, 0.16f)), Flax = Mats.Std(new Color(0.80f, 0.74f, 0.60f), 0.8f);
    static StandardMaterial3D Grain(Color c) => new() { AlbedoColor = c, Roughness = 0.6f, NormalEnabled = true, NormalScale = 0.5f, NormalTexture = Models.Tex("palm_tree_bark/nor.jpg"), Uv1Triplanar = true, Uv1Scale = new Vector3(9, 1.2f, 9) };
    static Mesh? _vane;
    public bool Iron { get; init; }

    /// <summary>A feather cut from a leaf: slanted in front, straight behind.</summary>
    static Mesh Vane()
    {
        var m = new MeshData();
        foreach (var (y, z) in new[] { (0f, -0.115f), (0f, 0f), (0.030f, -0.075f), (0.030f, 0.008f) }) { m.V.Add(new Vector3(0, y + 0.004f, z)); m.N.Add(Vector3.Right); m.U.Add(new Vector2(z * 8, y * 30)); }
        m.Quad(0, 1, 2, 3);
        return m.Commit();
    }

    public override void _Ready()
    {
        Mats.Part(this, Mats.Cyl(0.0052f, Long - 0.03f, 6), Pale, new Vector3(0, 0, 0.03f + (Long - 0.03f) / 2), new Vector3(90, 0, 0));
        Mats.Part(this, Mats.Cyl(Iron ? 0.014f : 0.017f, Iron ? 0.075f : 0.062f, 4, 0.0008f), Iron ? HookModel.Steel : Flint, new Vector3(0, 0, 0.032f), new Vector3(-90, 0, 0)).Scale = new Vector3(1, 1, 0.42f);
        Mats.Part(this, Mats.Cyl(0.0075f, 0.028f, 7), Mats.Rope, new Vector3(0, 0, 0.076f), new Vector3(90, 0, 0));
        for (int k = 0; k < 3; k++) Mats.Part(this, _vane ??= Vane(), k == 0 ? Red : Fletch, new Vector3(0, 0, Long - 0.045f), new Vector3(0, 0, k * 120));
        Mats.Part(this, Mats.Cyl(0.0068f, 0.022f, 7), Mats.Rope, new Vector3(0, 0, Long - 0.012f), new Vector3(90, 0, 0));
    }
}

/// <summary>A bow, held upright, shooting toward -Z. The limbs bend and the string follows the hand.</summary>
public partial class BowModel : Node3D
{
    const float Half = 0.56f, Rest = 0.155f, Pull = 0.25f;
    readonly Node3D[] _limbs = new Node3D[2], _cords = new Node3D[2];
    readonly ArrowModel _stone = new(), _iron = new() { Iron = true };
    /// <summary>Where the string is held.</summary>
    public Vector3 Nock { get; private set; } = new(0, 0, Rest);
    /// <summary>In a picture: no arrow on the string.</summary>
    public bool Bare { get; init; }

    public override void _Ready()
    {
        Mats.Part(this, Mats.Cyl(0.019f, 0.13f, 12), ArmModel.Leather);
        foreach (float y in new[] { -0.066f, 0.066f }) Mats.Part(this, Mats.Cyl(0.0215f, 0.014f, 12), Mats.Rope, new Vector3(0, y, 0));
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1 : -1;
            AddChild(_limbs[i] = new Node3D());
            // Curved toward the archer, then a little the other way at the tip.
            Mats.Part(_limbs[i], Shapes.Tube([new(0, s * 0.04f, 0), new(0, s * 0.18f, 0.004f), new(0, s * 0.36f, 0.052f), new(0, s * 0.50f, 0.128f), new(0, s * Half, 0.150f), new(0, s * (Half + 0.035f), 0.138f)], [0.0165f, 0.0155f, 0.0130f, 0.0095f, 0.0072f, 0.0050f], 9, 6, (_, a) => 0.72f + 0.28f * Mathf.Abs(Mathf.Cos(a))), ArrowModel.Yew);
            foreach (float y in new[] { 0.20f, 0.23f, 0.47f }) Mats.Part(_limbs[i], Mats.Cyl(y > 0.4f ? 0.0125f : 0.0178f, 0.013f, 9), Mats.Rope, new Vector3(0, s * y, y > 0.4f ? 0.112f : y > 0.21f ? 0.012f : 0.007f));
            AddChild(_cords[i] = new Node3D());
            Mats.Part(_cords[i], Mats.Cyl(0.0014f, 1, 5), ArrowModel.Flax, new Vector3(0, 0.5f, 0));
        }
        AddChild(_stone);
        AddChild(_iron);
        Bend(0, Bare ? null : Item.Arrow, 0);
    }

    /// <summary>draw 0..1. arrow: what lies on the string. hum: how much the string still shakes after a shot, 0..1.</summary>
    public void Bend(float draw, Item? arrow, float hum)
    {
        float flex = draw * 0.27f - hum * 0.03f;
        Nock = new Vector3(0, 0, Rest + draw * Pull + Mathf.Sin(hum * 40) * hum * 0.018f);
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1 : -1;
            _limbs[i].Rotation = new Vector3(s * flex, 0, 0);
            var tip = _limbs[i].Basis * new Vector3(0, s * Half, 0.150f);
            var way = tip - Nock;
            _cords[i].Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, way.Normalized())).ScaledLocal(new Vector3(1, way.Length(), 1)), Nock);
        }
        (_stone.Visible, _iron.Visible) = (arrow == Item.Arrow, arrow == Item.IronArrow);
        _stone.Position = _iron.Position = Nock + new Vector3(0.012f, 0.004f, -ArrowModel.Long + 0.004f);
    }
}

/// <summary>Arrows in the air and those waiting where they fell.</summary>
public partial class ArrowsView : Node3D
{
    readonly Dictionary<int, Node3D> _shown = [];

    public void Sync(World w)
    {
        var all = w.Archery.Arrows;
        if (_shown.Count > 0) foreach (int id in _shown.Keys.Where(id => all.All(a => a.Id != id)).ToList()) { _shown[id].QueueFree(); _shown.Remove(id); }
        foreach (var a in all)
        {
            if (!_shown.TryGetValue(a.Id, out var model)) AddChild(_shown[a.Id] = model = a.Kind == Item.CatchNet ? NetShape.Open() : new ArrowModel { Iron = a.Kind == Item.IronArrow });
            var (at, way) = (a.Position.G(), a.Way.G());
            if (a.Aboard) (at, way) = (w.Raft.LocalToWorld(a.Position).G(), new Basis(w.Raft.Rotation.G()) * way);
            if (a.Kind == Item.CatchNet)
            {
                // It opens as it flies, spinning, and settles flat.
                var up = a.Aboard ? w.Raft.Rotation.G() * Vector3.Up : a.Stuck && w.Island.Covers(at.X, at.Z) ? Slope(w.Island, at) : (Vector3.Up + way * 0.35f).Normalized();
                float wide = Mathf.Min(1, 0.25f + a.Age * 2.4f) * 0.85f;
                model.GlobalTransform = new Transform3D((new Basis(new Quaternion(Vector3.Up, up)) * new Basis(Vector3.Up, a.Id + (a.Stuck ? 0 : a.Age * 5))).Scaled(new Vector3(1, 1, 1) * (a.Stuck ? 0.85f : wide)), at + Vector3.Up * 0.02f);
                continue;
            }
            // Stuck by the point.
            if (a.Stuck) at += way * 0.05f;
            model.GlobalTransform = new Transform3D(Basis.LookingAt(way, Mathf.Abs(way.Y) > 0.98f ? Vector3.Forward : Vector3.Up), at);
        }
    }

    static Vector3 Slope(Island isle, Vector3 at) => new Vector3(isle.HeightAt(at.X - 0.4f, at.Z) - isle.HeightAt(at.X + 0.4f, at.Z), 0.8f, isle.HeightAt(at.X, at.Z - 0.4f) - isle.HeightAt(at.X, at.Z + 0.4f)).Normalized();
}

/// <summary>Boars. Our own shape: a wedge of muscle, a crest of bristles, two tusks.</summary>
public partial class AnimalsView
{
    static StandardMaterial3D? _bristle, _snout, _tusk;
    static Mesh? _mane;

    /// <summary>Stiff hair from the brow to the rump, highest on the shoulders.</summary>
    static Mesh Mane()
    {
        var m = new MeshData();
        for (int k = 0; k < 74; k++)
        {
            float t = k / 73f, z = Mathf.Lerp(-0.46f, 0.44f, t), high = 0.05f + 0.085f * Mathf.Exp(-Mathf.Pow((t - 0.26f) / 0.24f, 2));
            float back = t < 0.3f ? Mathf.Lerp(0.755f, 0.835f, t / 0.3f) : Mathf.Lerp(0.835f, 0.625f, (t - 0.3f) / 0.7f), side = (k % 5 - 2) * 0.013f;
            var foot = new Vector3(side, back - 0.025f, z);
            m.Tube([(foot, 0.0085f), (foot + new Vector3(side * 0.5f, high * 0.6f, 0.02f), 0.0052f), (foot + new Vector3(side * 0.9f, high, 0.05f), 0.0006f)], 3, new Color(0.055f, 0.04f, 0.03f));
        }
        return m.Commit();
    }

    static Walker Boar()
    {
        var coat = _bristle ??= Fur(new Color(0.235f, 0.165f, 0.115f));
        var skin = _snout ??= Mats.Std(new Color(0.30f, 0.19f, 0.155f), 0.55f);
        var ivory = _tusk ??= Mats.Std(new Color(0.86f, 0.80f, 0.65f), 0.35f);
        var dark = Mats.Std(new Color(0.05f, 0.035f, 0.03f), 0.5f);
        var root = new Node3D();
        // Heavy in front, narrow behind; the back slopes down from the shoulders.
        Mats.Part(root, Shapes.Tube([new(0, 0.50f, 0.50f), new(0, 0.495f, 0.40f), new(0, 0.495f, 0.10f), new(0, 0.535f, -0.18f), new(0, 0.56f, -0.36f), new(0, 0.56f, -0.46f)], [0.085f, 0.185f, 0.225f, 0.262f, 0.225f, 0.15f], 18, 6,
            (k, a) => Mathf.Lerp(1.12f, 0.80f, Mathf.Abs(Mathf.Cos(a)))), coat);
        Mats.Part(root, _mane ??= Mane(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1 });
        Mats.Part(root, Shapes.Tube([new(0, 0.56f, 0.50f), new(0.02f, 0.50f, 0.575f), new(0.01f, 0.39f, 0.58f)], [0.014f, 0.010f, 0.007f], 6, 4), coat);
        Mats.Part(root, Mats.Cyl(0.017f, 0.055f, 6, 0.004f), dark, new Vector3(0.008f, 0.37f, 0.58f), new Vector3(180, 0, 0));
        var legs = new Node3D[4];
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float s = i % 2 == 0 ? -1 : 1, knee = front ? -0.012f : 0.045f;
            root.AddChild(legs[i] = new Node3D { Position = new Vector3(s * (front ? 0.125f : 0.10f), 0.40f, front ? -0.27f : 0.33f) });
            Mats.Part(legs[i], Shapes.Tube([new(0, 0.10f, 0), new(0, -0.05f, 0.005f), new(0, -0.19f, knee), new(0, -0.335f, 0)], [0.10f, front ? 0.078f : 0.092f, 0.038f, 0.028f], 10, 4), coat);
            foreach (float toe in new[] { -1f, 1f }) Mats.Part(legs[i], Mats.Cyl(0.021f, 0.055f, 7, 0.016f), dark, new Vector3(toe * 0.015f, -0.372f, -0.008f));
        }
        var head = new Node3D { Position = new Vector3(0, 0.575f, -0.43f) };
        root.AddChild(head);
        // One long wedge down to the flat snout.
        Mats.Part(head, Shapes.Tube([new(0, -0.005f, 0.09f), new(0, -0.01f, -0.06f), new(0, -0.065f, -0.22f), new(0, -0.115f, -0.36f), new(0, -0.135f, -0.44f)], [0.185f, 0.172f, 0.112f, 0.071f, 0.062f], 16, 6, (k, a) => Mathf.Lerp(1.10f, 0.84f, Mathf.Abs(Mathf.Cos(a)))), coat);
        Mats.Part(head, Mats.Cyl(0.061f, 0.030f, 18, 0.066f), skin, new Vector3(0, -0.140f, -0.452f), new Vector3(78, 0, 0));
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(head, new SphereMesh { Radius = 0.013f, Height = 0.022f, RadialSegments = 8, Rings = 4 }, dark, new Vector3(s * 0.024f, -0.138f, -0.467f));
            Mats.Part(head, new SphereMesh { Radius = 0.016f, Height = 0.032f, RadialSegments = 10, Rings = 6 }, Mats.Std(new Color(0.03f, 0.015f, 0.01f), 0.08f), new Vector3(s * 0.112f, 0.032f, -0.175f));
            Mats.Part(head, Shapes.Tube([new(s * 0.062f, -0.150f, -0.335f), new(s * 0.098f, -0.142f, -0.365f), new(s * 0.112f, -0.095f, -0.385f), new(s * 0.102f, -0.045f, -0.375f)], [0.016f, 0.0145f, 0.010f, 0.0015f], 8, 5), ivory);
            Mats.Part(head, Shapes.Tube([new(s * 0.095f, 0.095f, -0.005f), new(s * 0.135f, 0.185f, 0.005f), new(s * 0.150f, 0.262f, -0.010f)], [0.030f, 0.046f, 0.004f], 10, 5, (_, a) => 0.30f + 0.70f * Mathf.Abs(Mathf.Cos(a))), coat);
        }
        return new Walker { Kind = AnimalKind.Boar, Root = root, Legs = legs, Head = head };
    }

    static void MoveBoar(World w, Animal a, Walker b, Vector3 v, float speed, float dt)
    {
        bool dead = a.State == AnimalState.Dead, warns = a.State == AnimalState.Warn, runs = speed > 2.5f;
        if (speed > 0.1f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z), Mathf.Min(1, dt * (runs ? 14 : 5)));
        else if (warns) { var to = w.Player.Ground.G() - a.Position.G(); b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-to.X, -to.Z), Mathf.Min(1, dt * 7)); }
        b.Phase = (b.Phase + dt * (speed > 0.05f ? 3.4f + speed * 2.9f : 0)) % Mathf.Tau;
        float stride = Mathf.Min(0.85f, speed * 0.42f);
        for (int i = 0; i < 4; i++) b.Legs[i].Rotation = new Vector3(dead ? (i < 2 ? -0.35f : 0.3f) : Mathf.Sin(b.Phase + (runs ? (i < 2 ? 0 : 2.5f) + i % 2 * 0.35f : i is 0 or 3 ? 0 : Mathf.Pi)) * stride, 0, 0);
        // It scrapes the sand with one foot.
        if (warns) b.Legs[0].Rotation = new Vector3(0.25f + Mathf.Sin(b.Idle * 13) * 0.55f, 0, 0);
        bool roots = a.State == AnimalState.Graze && Mathf.PosMod(b.Idle, 8f) < 6;
        b.Bow = Mathf.Lerp(b.Bow, dead ? 0.1f : warns ? 0.52f : runs ? 0.42f : roots ? 0.80f : 0, Mathf.Min(1, dt * 5));
        b.Head!.Rotation = new Vector3(-b.Bow + (roots ? Mathf.Sin(b.Idle * 9) * 0.05f : Mathf.Sin(b.Phase * 2) * stride * 0.10f), roots ? Mathf.Sin(b.Idle * 1.3f) * 0.22f : warns ? Mathf.Sin(b.Idle * 5) * 0.12f : 0, 0);
        b.Fall = Mathf.MoveToward(b.Fall, dead ? 1 : 0, dt / 0.5f);
        float over = b.Fall * b.Fall * 1.48f, hop = runs ? Mathf.Abs(Mathf.Sin(b.Phase)) * 0.09f : 0;
        b.Root.Transform = new Transform3D(Standing(w, b, a.Position.G(), 0.4f, dt) * new Basis(Vector3.Up, b.Yaw) * new Basis(Vector3.Back, over), a.Position.G() + Vector3.Up * (hop + b.Fall * 0.20f));
    }
}
