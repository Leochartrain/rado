using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>A net with stones at its rim: spread in the air, flat on the ground, or closed over an animal.</summary>
public static class NetShape
{
    const int Lines = 13, Steps = 26;
    static Mesh? _open, _gathered;
    static readonly Dictionary<AnimalKind, Mesh> Over = [];
    static readonly Mesh Stone = Shapes.Lump(23, 0.5f, new Vector3(1, 0.8f, 0.9f), 10);

    /// <summary>height: of the net above the ground, in metres. half: its size, and where its middle lies along the animal.</summary>
    static ArrayMesh Weave(Func<float, float, float> height, Vector2 half, float middle, float thick)
    {
        var m = new MeshData();
        for (int way = 0; way < 2; way++)
            for (int i = 0; i < Lines; i++)
            {
                float u = i / (Lines - 1f) * 2 - 1;
                m.Tube([.. Enumerable.Range(0, Steps + 1).Select(k => k / (float)Steps * 2 - 1).Select(v => way == 0 ? (u, v) : (v, u)).Select(p => (x: p.Item1 * half.X, z: p.Item2 * half.Y + middle)).Select(p => (new Vector3(p.x, height(p.x, p.z), p.z), thick))], 4, new Color(0.60f, 0.49f, 0.31f));
            }
        return m.Commit();
    }

    static Node3D Hung(Mesh net, Func<float, float, float> height, Vector2 half, float middle, float stone)
    {
        var n = new Node3D();
        Mats.Part(n, net, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1 });
        foreach (var (x, z) in new[] { (-1f, -1f), (0f, -1f), (1f, -1f), (1f, 0f), (1f, 1f), (0f, 1f), (-1f, 1f), (-1f, 0f) })
        {
            var at = new Vector2(x * half.X, z * half.Y + middle);
            Mats.Part(n, Stone, Rock, new Vector3(at.X, height(at.X, at.Y) + stone * 0.5f, at.Y)).Scale = Vector3.One * stone;
        }
        return n;
    }
    static readonly StandardMaterial3D Rock = Mats.Std(new Color(0.40f, 0.40f, 0.38f), 0.9f);

    static float Slack(float x, float z) => 0.03f + 0.045f * Mathf.Sin(x * 5 + z * 3) * Mathf.Cos(z * 6);

    /// <summary>It lies on the back and on the horns, falls along the flanks and trails on the ground.</summary>
    static float OverGoat(float x, float z)
    {
        float top = 0.83f + 0.30f * Mathf.Exp(-Mathf.Pow((z + 0.46f) / 0.17f, 2));
        float ends = z < -0.1f ? Mathf.Exp(-Mathf.Pow((z + 0.1f) / 0.72f, 6)) : Mathf.Exp(-Mathf.Pow((z + 0.1f) / 0.62f, 6));
        return 0.012f + 0.02f * (1 + Mathf.Sin(x * 17 + z * 9)) + top * ends * Mathf.Exp(-Mathf.Pow(Mathf.Abs(x) / 0.31f, 2.6f));
    }
    static float OverHen(float x, float z)
    {
        float top = 0.36f + 0.10f * Mathf.Exp(-Mathf.Pow((z + 0.12f) / 0.08f, 2));
        return 0.010f + 0.012f * (1 + Mathf.Sin(x * 31 + z * 17)) + top * Mathf.Exp(-Mathf.Pow((z - 0.02f) / 0.27f, 6)) * Mathf.Exp(-Mathf.Pow(Mathf.Abs(x) / 0.17f, 2.6f));
    }

    /// <summary>Gathered in the hand: it hangs in folds from its middle, the stones at the bottom.</summary>
    static Vector3 Hanging(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z), a = Mathf.Atan2(z, x);
        float wide = 0.012f + 0.085f * Mathf.Pow(r, 0.7f) * (1 + 0.38f * Mathf.Sin(a * 5 + r * 2)) + 0.02f * r * r;
        return new Vector3(Mathf.Cos(a) * wide, 0.36f - 0.25f * r + 0.012f * Mathf.Sin(a * 3), Mathf.Sin(a) * wide);
    }

    public static Node3D Gathered()
    {
        if (_gathered == null)
        {
            var m = new MeshData();
            for (int way = 0; way < 2; way++)
                for (int i = 0; i < Lines; i++)
                {
                    float u = i / (Lines - 1f) * 2 - 1;
                    m.Tube([.. Enumerable.Range(0, Steps + 1).Select(k => k / (float)Steps * 2 - 1).Select(v => (way == 0 ? Hanging(u, v) : Hanging(v, u), 0.0042f))], 4, new Color(0.60f, 0.49f, 0.31f));
                }
            _gathered = m.Commit();
        }
        var n = new Node3D();
        Mats.Part(n, _gathered, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1 });
        foreach (var (x, z) in new[] { (-1f, -1f), (0f, -1f), (1f, -1f), (1f, 0f), (1f, 1f), (0f, 1f), (-1f, 1f), (-1f, 0f) }) Mats.Part(n, Stone, Rock, Hanging(x, z)).Scale = Vector3.One * 0.030f;
        Mats.Part(n, new TorusMesh { InnerRadius = 0.012f, OuterRadius = 0.030f, Rings = 14, RingSegments = 6 }, Mats.Rope, new Vector3(0, 0.335f, 0), new Vector3(8, 0, 5));
        return n;
    }

    public static Node3D Open() => Hung(_open ??= Weave(Slack, Vector2.One, 0, 0.010f), Slack, Vector2.One, 0, 0.055f);
    public static Node3D Closed(AnimalKind kind)
    {
        var (height, half, middle) = kind == AnimalKind.Goat ? ((Func<float, float, float>)OverGoat, new Vector2(0.72f, 1.05f), -0.12f) : (OverHen, new Vector2(0.42f, 0.44f), 0);
        if (!Over.TryGetValue(kind, out var net)) Over[kind] = net = Weave(height, half, middle, kind == AnimalKind.Goat ? 0.009f : 0.006f);
        return Hung(net, height, half, middle, 0.045f);
    }
}

/// <summary>Hens, and the animals that live on the raft.</summary>
public partial class AnimalsView
{
    // --- Hen --------------------------------------------------------------------------------------

    static readonly (Color body, Color neck, Color tail)[] Plumes =
    [
        (new(0.50f, 0.25f, 0.10f), new(0.74f, 0.44f, 0.13f), new(0.10f, 0.08f, 0.07f)), (new(0.86f, 0.82f, 0.74f), new(0.93f, 0.90f, 0.84f), new(0.80f, 0.76f, 0.68f)),
        (new(0.13f, 0.12f, 0.13f), new(0.55f, 0.36f, 0.12f), new(0.06f, 0.07f, 0.08f)), (new(0.46f, 0.40f, 0.33f), new(0.66f, 0.55f, 0.40f), new(0.22f, 0.18f, 0.15f)),
    ];
    static readonly StandardMaterial3D Comb = Mats.Std(new Color(0.74f, 0.07f, 0.05f), 0.5f), Beak = Mats.Std(new Color(0.84f, 0.60f, 0.20f), 0.45f), Bead = Mats.Std(new Color(0.04f, 0.02f, 0.01f), 0.1f);

    static StandardMaterial3D Plume(Color c) => new()
    {
        AlbedoColor = c, Roughness = 0.85f, MetallicSpecular = 0.25f, NormalEnabled = true, NormalTexture = Models.Tex("thatch_roof_angled/nor.jpg"), NormalScale = 0.7f, Uv1Triplanar = true, Uv1Scale = new Vector3(9, 6, 9),
    };

    static Walker Hen(int id)
    {
        var (body, neck, tail) = Plumes[Mathf.PosMod(id, 4)];
        var (down, ruff, fan) = (Plume(body), Plume(neck), Plume(tail));
        var root = new Node3D();
        var torso = new Node3D { Position = new Vector3(0, 0.20f, 0.02f) };
        root.AddChild(torso);
        Mats.Part(torso, Shapes.Tube([new(0, 0.055f, -0.155f), new(0, 0.030f, -0.115f), new(0, 0.002f, -0.03f), new(0, 0.020f, 0.07f), new(0, 0.075f, 0.155f)], [0.040f, 0.074f, 0.098f, 0.078f, 0.030f], 16, 6), down);
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(torso, Shapes.Lump(21, 0.10f, new Vector3(0.020f, 0.052f, 0.108f), 14), down, new Vector3(s * 0.084f, 0.022f, 0.008f), new Vector3(10, s * 6, 0));
            Mats.Part(torso, Shapes.Lump(22, 0.10f, new Vector3(0.014f, 0.030f, 0.080f), 12), fan, new Vector3(s * 0.082f, 0.030f, 0.082f), new Vector3(20, s * -10, 0));
            Mats.Part(torso, Shapes.Lump(24, 0.05f, new Vector3(0.030f, 0.045f, 0.040f), 10), down, new Vector3(s * 0.045f, -0.075f, -0.01f));
        }
        for (int k = 0; k < 7; k++)
        {
            float a = (k - 3) * 0.20f;
            Mats.Part(torso, Shapes.Tube([new(a * 0.03f, 0.070f, 0.13f), new(a * 0.12f, 0.150f, 0.185f), new(a * 0.24f, 0.205f - Mathf.Abs(a) * 0.05f, 0.215f), new(a * 0.32f, 0.215f - Mathf.Abs(a) * 0.09f, 0.255f)], [0.020f, 0.028f, 0.024f, 0.004f], 8, 4, (_, r) => 0.22f + 0.78f * Mathf.Abs(Mathf.Sin(r))), fan);
        }
        var head = new Node3D { Position = new Vector3(0, 0.058f, -0.125f) };
        torso.AddChild(head);
        Mats.Part(head, Shapes.Tube([new(0, -0.035f, 0.03f), new(0, 0.045f, -0.025f), new(0, 0.120f, -0.045f)], [0.066f, 0.043f, 0.027f], 12, 4), ruff);
        Mats.Part(head, new SphereMesh { Radius = 0.031f, Height = 0.060f, RadialSegments = 14, Rings = 8 }, ruff, new Vector3(0, 0.135f, -0.055f));
        Mats.Part(head, Mats.Cyl(0.011f, 0.036f, 8, 0.001f), Beak, new Vector3(0, 0.130f, -0.098f), new Vector3(-100, 0, 0));
        for (int k = 0; k < 4; k++) Mats.Part(head, new SphereMesh { Radius = 0.012f, Height = 0.034f, RadialSegments = 8, Rings = 5 }, Comb, new Vector3(0, 0.166f + (k is 1 or 2 ? 0.007f : 0), -0.078f + k * 0.015f)).Scale = new Vector3(0.45f, 1, 1);
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(head, new SphereMesh { Radius = 0.010f, Height = 0.028f, RadialSegments = 8, Rings = 5 }, Comb, new Vector3(s * 0.007f, 0.104f, -0.083f));
            Mats.Part(head, new SphereMesh { Radius = 0.0055f, Height = 0.011f, RadialSegments = 8, Rings = 5 }, Bead, new Vector3(s * 0.027f, 0.142f, -0.066f));
        }
        var legs = new Node3D[2];
        for (int i = 0; i < 2; i++)
        {
            float s = i * 2 - 1;
            root.AddChild(legs[i] = new Node3D { Position = new Vector3(s * 0.045f, 0.125f, 0.01f) });
            Mats.Part(legs[i], Shapes.Tube([new(0, 0.02f, 0), new(0, -0.055f, 0.012f), new(0, -0.115f, 0)], [0.012f, 0.0065f, 0.0060f], 7, 3), Beak);
            foreach (float toe in new[] { -0.5f, 0, 0.5f, Mathf.Pi }) Mats.Part(legs[i], Shapes.Tube([new(0, -0.112f, 0), new(-Mathf.Sin(toe) * 0.022f, -0.117f, -Mathf.Cos(toe) * 0.022f), new(-Mathf.Sin(toe) * 0.045f, -0.122f, -Mathf.Cos(toe) * 0.045f)], [0.0055f, 0.0045f, 0.0015f], 5, 2), Beak);
        }
        return new Walker { Kind = AnimalKind.Hen, Coat = Mathf.PosMod(id, 4), Root = root, Legs = legs, Head = head, Folded = torso };
    }

    /// <summary>pecks: at the ground. Returns how high it hops.</summary>
    static float PoseHen(Walker b, float speed, bool pecks, float dt)
    {
        bool runs = speed > 1.8f;
        b.Phase = (b.Phase + dt * (speed > 0.05f ? 5 + speed * 6.5f : 0)) % Mathf.Tau;
        float stride = Mathf.Min(0.95f, speed * 0.9f);
        for (int i = 0; i < 2; i++) b.Legs[i].Rotation = new Vector3(Mathf.Sin(b.Phase + i * Mathf.Pi) * stride, 0, 0);
        // Two or three quick pecks, then a look around.
        float turn = Mathf.PosMod(b.Idle, 3.4f);
        bool now = pecks && turn < 1.9f;
        b.Bow = Mathf.Lerp(b.Bow, now ? 0.72f + 0.28f * Mathf.Sin(turn * 11) : 0, Mathf.Min(1, dt * 14));
        b.Folded!.Rotation = new Vector3(-b.Bow * 0.80f + (runs ? -0.22f : 0), 0, runs ? Mathf.Sin(b.Phase) * 0.10f : Mathf.Sin(b.Phase) * 0.05f);
        // The head stays where it is while the body moves on, then catches up.
        b.Head!.Position = new Vector3(0, 0.058f, -0.125f + (speed > 0.05f ? Mathf.Sin(b.Phase * 2) * 0.016f : 0));
        b.Head.Rotation = new Vector3(-b.Bow * 0.85f + (runs ? 0.2f : 0), now || speed > 0.05f ? 0 : Mathf.Sin(Mathf.Floor(b.Idle * 1.6f) * 2.1f) * 0.75f, 0);
        return runs ? Mathf.Abs(Mathf.Sin(b.Phase)) * 0.03f : 0;
    }

    static void MoveHen(World w, Animal a, Walker b, Vector3 v, float speed, float dt)
    {
        if (speed > 0.1f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z), Mathf.Min(1, dt * 12));
        float hop = PoseHen(b, speed, a.State == AnimalState.Graze, dt);
        b.Root.Transform = new Transform3D(Standing(w, b, a.Position.G(), 0.15f, dt) * new Basis(Vector3.Up, b.Yaw), a.Position.G() + Vector3.Up * hop);
    }

    /// <summary>The net over an animal, for as long as it holds. It heaves.</summary>
    static void Wrap(Walker b, bool held)
    {
        if (held && b.Net == null) b.Root.AddChild(b.Net = NetShape.Closed(b.Kind));
        if (b.Net == null) return;
        b.Net.Visible = held;
        if (held) b.Net.Rotation = new Vector3(Mathf.Sin(b.Idle * 9) * 0.03f, 0, Mathf.Sin(b.Idle * 11 + 1) * 0.03f);
    }

    // --- On the raft ------------------------------------------------------------------------------

    readonly Dictionary<int, Walker> _kept = [];
    readonly List<Node3D> _eggs = [];
    static readonly StandardMaterial3D[] Shell = [Mats.Std(new Color(0.88f, 0.78f, 0.66f), 0.5f), Mats.Std(new Color(0.78f, 0.56f, 0.40f), 0.5f)];

    /// <summary>An egg in a wisp of straw.</summary>
    public static Node3D EggModel(int k)
    {
        var n = new Node3D();
        Mats.Part(n, new SphereMesh { Radius = 0.034f, Height = 0.090f, RadialSegments = 14, Rings = 9 }, Shell[k % 2], new Vector3(0, 0.036f, 0), new Vector3(78, k * 70, 0));
        foreach (float s in new[] { 0f, 1f }) Mats.Part(n, new TorusMesh { InnerRadius = 0.040f + s * 0.012f, OuterRadius = 0.062f + s * 0.016f, Rings = 14, RingSegments = 5 }, Props.Hay, new Vector3(s * 0.006f, 0.012f, 0), new Vector3(s * 7, k * 40, 4));
        return n;
    }

    /// <summary>raft: what they walk on. lap: where the one in the arms lies.</summary>
    public void SyncHerd(World w, Node3D raft, Node3D lap, float dt)
    {
        var herd = w.Herd;
        if (_kept.Count > 0) foreach (int id in _kept.Keys.Where(id => herd.Arms?.Id != id && herd.All.All(k => k.Id != id)).ToList()) { _kept[id].Root.QueueFree(); _kept.Remove(id); }
        foreach (var k in herd.All)
        {
            var b = Kept(k, raft, k.Id * 2.4f);
            float speed = k.Velocity.Length();
            b.Idle += dt;
            if (speed > 0.06f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-k.Velocity.X, -k.Velocity.Y), Mathf.Min(1, dt * 5));
            else if (k.State == AnimalState.Eat) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(k.At.X - k.Goal.X, k.At.Z - k.Goal.Y), Mathf.Min(1, dt * 5));
            bool eats = k.State == AnimalState.Eat;
            float hop = k.Kind == AnimalKind.Goat ? PoseGoat(b, speed, eats ? 0.72f : 0, dt) : PoseHen(b, speed, eats || k.State == AnimalState.Graze && Mathf.PosMod(b.Idle, 17) < 8, dt);
            b.Root.Transform = new Transform3D(new Basis(Vector3.Up, b.Yaw), k.At.G() + Vector3.Up * hop);
        }
        if (herd.Arms is { } held)
        {
            var b = Kept(held, lap, 0);
            b.Idle += dt;
            bool goat = held.Kind == AnimalKind.Goat;
            if (goat) PoseGoat(b, 0, 0, dt); else PoseHen(b, 0, false, dt);
            // The legs hang down.
            for (int i = 0; i < b.Legs.Length; i++) b.Legs[i].Rotation = new Vector3((goat ? i < 2 ? 0.75f : -0.75f : 0.5f) + Mathf.Sin(b.Idle * 2 + i) * 0.06f, 0, 0);
            // Across the chest, the head to the left, turned a little to the front.
            b.Yaw = goat ? 1.32f : 0.85f;
            b.Root.Transform = new Transform3D(new Basis(Vector3.Up, b.Yaw) * new Basis(Vector3.Right, 0.06f), goat ? new Vector3(0.14f, -1.12f, -0.80f) : new Vector3(0.05f, -0.50f, -0.60f));
        }
        while (_eggs.Count < herd.Eggs.Count) { var egg = EggModel(_eggs.Count); raft.AddChild(egg); _eggs.Add(egg); }
        while (_eggs.Count > herd.Eggs.Count) { _eggs[^1].QueueFree(); _eggs.RemoveAt(_eggs.Count - 1); }
        for (int i = 0; i < _eggs.Count; i++) _eggs[i].Position = herd.Eggs[i].G();
    }

    Walker Kept(Kept k, Node3D under, float yaw)
    {
        if (!_kept.TryGetValue(k.Id, out var b))
        {
            _kept[k.Id] = b = Born(k.Kind, k.Coat);
            (b.Yaw, b.Idle) = (yaw, k.Id * 1.7f);
        }
        if (b.Root.GetParent() == under) return b;
        b.Root.GetParent()?.RemoveChild(b.Root);
        under.AddChild(b.Root);
        return b;
    }

    /// <summary>Where one of them is on the screen's side of things: for the sounds.</summary>
    public static Vector3 PlaceOf(World w, Kept k) => w.Raft.LocalToWorld(k.At).G();
}
