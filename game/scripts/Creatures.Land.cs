using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Goats, crabs and parrots. Our own shapes.</summary>
public partial class AnimalsView
{
    sealed class Walker
    {
        public required AnimalKind Kind;
        public required Node3D Root;
        public Node3D[] Legs = [];
        /// <summary>Folded: the closed wings of a parrot, the whole body of a hen above its legs.</summary>
        public Node3D? Head, Folded, Net;
        /// <summary>Which coat of its kind.</summary>
        public int Coat;
        public MeshInstance3D? Wings;
        public ShaderMaterial? Skin;
        public float Phase, Yaw, Bow, Idle, Fall;
        public Vector3 Up = Vector3.Up;
    }
    readonly Dictionary<int, Walker> _walkers = [];
    /// <summary>Animals of the islands left behind, ready to live on the next one.</summary>
    readonly List<Walker> _spare = [];

    static Walker Born(AnimalKind kind, int id) => kind switch { AnimalKind.Goat => Goat(id), AnimalKind.Crab => Crab(id), AnimalKind.Boar => Boar(), AnimalKind.Hen => Hen(id), _ => Parrot(id) };

    /// <summary>Modelled once when the game starts: no hitch at the first landing, nor when a whale comes.</summary>
    void Rehearse()
    {
        foreach (var (kind, n) in new[] { (AnimalKind.Goat, 4), (AnimalKind.Crab, 14), (AnimalKind.Parrot, 5), (AnimalKind.Boar, 3), (AnimalKind.Hen, 4) })
            for (int i = 0; i < n; i++) { var b = Born(kind, i); AddChild(b.Root); _spare.Add(b); }
        foreach (var kind in Enum.GetValues<WhaleKind>()) _whales[kind] = NewWhale(kind);
    }

    void SyncLand(World w, float dt)
    {
        foreach (int id in _walkers.Keys.Where(id => w.Fauna.Animals.All(a => a.Id != id || a.Kind != _walkers[id].Kind)).ToList()) 
        {
            var gone = _walkers[id];
            gone.Root.Visible = false;
            _spare.Add(gone);
            _walkers.Remove(id);
        }
        foreach (var a in w.Fauna.Animals)
        {
            if (!LandLife.Lives(a.Kind)) continue;
            if (!_walkers.TryGetValue(a.Id, out var b))
            {
                // The coat goes with the animal: it is the same one in the arms.
                bool dressed = a.Kind is AnimalKind.Goat or AnimalKind.Hen;
                b = _spare.Find(s => s.Kind == a.Kind && (!dressed || s.Coat == a.Id % 4));
                if (b != null) _spare.Remove(b); else { b = Born(a.Kind, a.Id); AddChild(b.Root); }
                _walkers[a.Id] = b;
                b.Yaw = a.Id * 2.4f;
                (b.Idle, b.Fall) = (a.Id * 1.7f, a.State == AnimalState.Dead ? 1 : 0);
            }
            b.Root.Visible = a.State != AnimalState.Away;
            if (!b.Root.Visible) continue;
            var v = a.Velocity.G();
            float speed = new Vector2(v.X, v.Z).Length();
            b.Idle += dt;
            Wrap(b, a.State == AnimalState.Snared);
            if (a.Kind == AnimalKind.Goat) MoveGoat(w, a, b, v, speed, dt);
            else if (a.Kind == AnimalKind.Hen) MoveHen(w, a, b, v, speed, dt);
            else if (a.Kind == AnimalKind.Boar) MoveBoar(w, a, b, v, speed, dt);
            else if (a.Kind == AnimalKind.Crab) MoveCrab(w, a, b, v, speed, dt);
            else MoveParrot(a, b, v, speed, dt);
        }
    }

    static Basis Standing(World w, Walker b, Vector3 at, float e, float dt)
    {
        var isle = w.Island;
        var n = new Vector3(isle.HeightAt(at.X - e, at.Z) - isle.HeightAt(at.X + e, at.Z), 2 * e, isle.HeightAt(at.X, at.Z - e) - isle.HeightAt(at.X, at.Z + e)).Normalized();
        b.Up = b.Up.Lerp(n, Mathf.Min(1, dt * 6)).Normalized();
        return new Basis(new Quaternion(Vector3.Up, b.Up));
    }

    // --- Goat -------------------------------------------------------------------------------------

    static void MoveGoat(World w, Animal a, Walker b, Vector3 v, float speed, float dt)
    {
        if (speed > 0.1f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z), Mathf.Min(1, dt * 5));
        else if (a.State == AnimalState.Come) { var to = w.Player.Ground.G() - a.Position.G(); b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-to.X, -to.Z), Mathf.Min(1, dt * 3)); }
        // Grazes, then looks up from time to time.
        float hop = PoseGoat(b, speed, a.State == AnimalState.Graze && Mathf.PosMod(b.Idle, 9f) < 6.5f ? 1 : 0, dt);
        b.Root.Transform = new Transform3D(Standing(w, b, a.Position.G(), 0.4f, dt) * new Basis(Vector3.Up, b.Yaw), a.Position.G() + Vector3.Up * hop);
    }

    /// <summary>down 0..1: how low the head goes to eat. Returns how high she bounds.</summary>
    static float PoseGoat(Walker b, float speed, float down, float dt)
    {
        b.Phase = (b.Phase + dt * (speed > 0.05f ? 2.5f + speed * 3.4f : 0)) % Mathf.Tau;
        float stride = Mathf.Min(0.75f, speed * 0.32f);
        bool gallop = speed > 2.5f;
        for (int i = 0; i < 4; i++) b.Legs[i].Rotation = new Vector3(Mathf.Sin(b.Phase + (gallop ? (i < 2 ? 0 : 2.4f) + i % 2 * 0.4f : i is 0 or 3 ? 0 : Mathf.Pi)) * stride, 0, 0);
        bool eating = down > 0;
        b.Bow = Mathf.Lerp(b.Bow, down, Mathf.Min(1, dt * 2.5f));
        b.Head!.Rotation = new Vector3(-b.Bow * 1.35f + (eating ? Mathf.Sin(b.Idle * 7) * 0.04f : Mathf.Sin(b.Phase * 2) * stride * 0.12f), eating ? Mathf.Sin(b.Idle * 0.7f) * 0.25f : Mathf.Sin(b.Idle * 0.5f) * 0.35f * (speed < 0.1f ? 1 : 0), 0);
        return gallop ? Mathf.Abs(Mathf.Sin(b.Phase)) * 0.10f : 0;
    }

    static StandardMaterial3D Fur(Color c) => new()
    {
        AlbedoColor = c, Roughness = 1, MetallicSpecular = 0.1f, NormalEnabled = true, NormalTexture = Models.Tex("thatch_roof_angled/nor.jpg"), NormalScale = 0.9f, Uv1Triplanar = true, Uv1Scale = new Vector3(3.5f, 2.2f, 3.5f),
        AlbedoTexture = new NoiseTexture2D { Width = 128, Height = 128, Seamless = true, Noise = new FastNoiseLite { Frequency = 0.03f, Seed = 4 }, ColorRamp = new Gradient { Offsets = [0, 1], Colors = [new Color(0.72f, 0.70f, 0.68f), Colors.White] } },
    };

    static Walker Goat(int id)
    {
        Color[] coats = [new(0.80f, 0.72f, 0.60f), new(0.34f, 0.21f, 0.13f), new(0.56f, 0.40f, 0.26f), new(0.90f, 0.87f, 0.80f)];
        var coat = Fur(coats[id % 4]);
        var dark = Fur(coats[id % 4].Darkened(0.62f));
        var horn = Mats.Std(new Color(0.30f, 0.25f, 0.20f), 0.6f);
        var root = new Node3D();
        // Deep chest, rising croup, hollow back.
        Mats.Part(root, Shapes.Tube([new(0, 0.62f, -0.40f), new(0, 0.60f, -0.26f), new(0, 0.585f, 0.02f), new(0, 0.615f, 0.28f), new(0, 0.62f, 0.42f)], [0.10f, 0.165f, 0.185f, 0.165f, 0.09f], 14, 5,
            (k, a) => Mathf.Abs(Mathf.Cos(a)) * 0.82f + (1 - Mathf.Abs(Mathf.Cos(a))) * 1.08f), coat);
        Mats.Part(root, Shapes.Tube([new(0, 0.70f, 0.42f), new(0, 0.78f, 0.50f), new(0, 0.82f, 0.56f)], [0.028f, 0.035f, 0.012f], 7, 3), dark);
        Mats.Part(root, new SphereMesh { Radius = 0.075f, Height = 0.13f, RadialSegments = 12, Rings = 7 }, Mats.Std(new Color(0.80f, 0.58f, 0.50f), 0.7f), new Vector3(0, 0.43f, 0.22f));
        var legs = new Node3D[4];
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float s = i % 2 == 0 ? -1 : 1;
            root.AddChild(legs[i] = new Node3D { Position = new Vector3(s * 0.09f, 0.52f, front ? -0.28f : 0.30f) });
            float knee = front ? -0.015f : 0.05f;
            Mats.Part(legs[i], Shapes.Tube([new(0, 0.08f, 0), new(0, -0.06f, 0), new(0, -0.25f, knee), new(0, -0.44f, 0)], [0.062f, front ? 0.055f : 0.075f, 0.030f, 0.024f], 9, 4), coat);
            Mats.Part(legs[i], Mats.Cyl(0.032f, 0.055f, 9, 0.026f), horn, new Vector3(0, -0.485f, -0.006f));
        }
        var head = new Node3D { Position = new Vector3(0, 0.68f, -0.34f) };
        root.AddChild(head);
        Mats.Part(head, Shapes.Tube([new(0, -0.03f, 0.05f), new(0, 0.12f, -0.10f), new(0, 0.27f, -0.19f)], [0.125f, 0.085f, 0.070f], 11, 4), coat);
        Mats.Part(head, Shapes.Tube([new(0, 0.31f, -0.15f), new(0, 0.30f, -0.23f), new(0, 0.255f, -0.34f), new(0, 0.225f, -0.40f)], [0.070f, 0.078f, 0.052f, 0.040f], 12, 4), coat);
        Mats.Part(head, new SphereMesh { Radius = 0.034f, Height = 0.05f, RadialSegments = 10, Rings = 5 }, dark, new Vector3(0, 0.228f, -0.43f));
        Mats.Part(head, Shapes.Tube([new(0, 0.20f, -0.36f), new(0, 0.12f, -0.36f), new(0, 0.06f, -0.34f)], [0.026f, 0.018f, 0.003f], 6, 3), dark);
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(head, Shapes.Tube([new(s * 0.032f, 0.36f, -0.20f), new(s * 0.055f, 0.48f, -0.15f), new(s * 0.085f, 0.54f, -0.03f), new(s * 0.11f, 0.50f, 0.08f)], [0.022f, 0.019f, 0.013f, 0.004f], 8, 5), horn);
            Mats.Part(head, Shapes.Tube([new(s * 0.055f, 0.33f, -0.17f), new(s * 0.13f, 0.32f, -0.15f), new(s * 0.19f, 0.28f, -0.16f)], [0.014f, 0.030f, 0.005f], 8, 4, (_, a) => 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(a))), coat);
            Mats.Part(head, new SphereMesh { Radius = 0.013f, Height = 0.026f, RadialSegments = 8, Rings = 5 }, Mats.Std(new Color(0.05f, 0.035f, 0.02f), 0.1f), new Vector3(s * 0.066f, 0.315f, -0.255f));
        }
        return new Walker { Kind = AnimalKind.Goat, Coat = Mathf.PosMod(id, 4), Root = root, Legs = legs, Head = head };
    }

    // --- Crab -------------------------------------------------------------------------------------

    static void MoveCrab(World w, Animal a, Walker b, Vector3 v, float speed, float dt)
    {
        // Sideways, of course.
        if (speed > 0.1f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z) + Mathf.Pi / 2, Mathf.Min(1, dt * 10));
        b.Phase = (b.Phase + dt * (4 + speed * 14) * (speed > 0.05f ? 1 : 0)) % Mathf.Tau;
        for (int i = 0; i < 8; i++) { float s = i % 2 == 0 ? -1 : 1; b.Legs[i].Rotation = new Vector3(0, Mathf.Sin(b.Phase + i * 1.9f) * 0.25f, s * Mathf.Max(0, Mathf.Cos(b.Phase + i * 1.9f)) * 0.30f * (speed > 0.05f ? 1 : 0)); }
        for (int i = 8; i < 10; i++) b.Legs[i].Rotation = new Vector3(Mathf.Sin(b.Idle * 1.3f + i) * 0.12f + (a.State == AnimalState.Flee ? 0.5f : 0), 0, 0);
        b.Root.Transform = new Transform3D(Standing(w, b, a.Position.G(), 0.12f, dt) * new Basis(Vector3.Up, b.Yaw), a.Position.G());
    }

    public static Node3D CrabModel(bool cooked) => Crab(cooked ? -1 : 0).Root;

    static Walker Crab(int id)
    {
        var shell = id < 0 ? Mats.Std(new Color(0.62f, 0.13f, 0.05f), 0.6f) : Mats.Std(new Color(0.78f, 0.24f, 0.10f).Lerp(new Color(0.80f, 0.46f, 0.18f), id % 3 * 0.4f), 0.4f);
        var pale = Mats.Std(new Color(0.90f, 0.66f, 0.44f), 0.5f);
        var root = new Node3D();
        Mats.Part(root, Shapes.Lump(15, 0.12f, new Vector3(0.105f, 0.042f, 0.075f), 16), shell, new Vector3(0, 0.075f, 0));
        Mats.Part(root, Shapes.Lump(16, 0.05f, new Vector3(0.09f, 0.03f, 0.062f), 12), pale, new Vector3(0, 0.060f, 0));
        var legs = new Node3D[10];
        for (int i = 0; i < 8; i++)
        {
            float s = i % 2 == 0 ? -1 : 1, z = (i / 2 - 1.4f) * 0.034f;
            root.AddChild(legs[i] = new Node3D { Position = new Vector3(s * 0.080f, 0.07f, z) });
            Mats.Part(legs[i], Shapes.Tube([new(0, 0, 0), new(s * 0.075f, 0.045f, z * 0.8f), new(s * 0.12f, -0.01f, z * 1.4f), new(s * 0.135f, -0.07f, z * 1.6f)], [0.013f, 0.011f, 0.008f, 0.002f], 6, 3), shell);
        }
        for (int i = 8; i < 10; i++)
        {
            float s = i == 8 ? -1 : 1, big = s < 0 ? 1.25f : 0.9f;
            root.AddChild(legs[i] = new Node3D { Position = new Vector3(s * 0.075f, 0.07f, -0.055f) });
            Mats.Part(legs[i], Shapes.Tube([new(0, 0, 0), new(s * 0.05f, 0.01f, -0.03f), new(s * 0.045f, 0.015f, -0.075f)], [0.014f, 0.015f, 0.013f], 7, 3), shell);
            Mats.Part(legs[i], Shapes.Lump(17, 0.08f, new Vector3(0.022f, 0.018f, 0.036f) * big, 10), shell, new Vector3(s * 0.038f, 0.018f, -0.10f));
            foreach (float t in new[] { -1f, 1f }) Mats.Part(legs[i], Shapes.Tube([new(s * 0.038f + t * 0.010f, 0.018f, -0.125f), new(s * 0.038f + t * 0.017f, 0.018f, -0.148f), new(s * 0.038f + t * 0.004f, 0.018f, -0.168f)], [0.009f * big, 0.007f, 0.002f], 6, 3), pale);
        }
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(root, Mats.Cyl(0.004f, 0.035f, 6), shell, new Vector3(s * 0.026f, 0.118f, -0.060f));
            Mats.Part(root, new SphereMesh { Radius = 0.009f, Height = 0.018f, RadialSegments = 8, Rings = 5 }, Mats.Std(Colors.Black, 0.1f), new Vector3(s * 0.026f, 0.138f, -0.060f));
        }
        root.Scale = Vector3.One;
        return new Walker { Kind = AnimalKind.Crab, Root = root, Legs = legs };
    }

    // --- Parrot -----------------------------------------------------------------------------------

    static void MoveParrot(Animal a, Walker b, Vector3 v, float speed, float dt)
    {
        bool perched = a.State == AnimalState.Graze;
        if (!perched && speed > 0.2f) b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-v.X, -v.Z), Mathf.Min(1, dt * 4));
        b.Phase = (b.Phase + dt * 17) % Mathf.Tau;
        b.Skin!.SetShaderParameter("beat", b.Phase);
        b.Skin.SetShaderParameter("power", perched ? 0f : 0.62f);
        b.Wings!.Visible = !perched;
        b.Folded!.Visible = perched;
        b.Head!.Rotation = new Vector3(0, perched ? Mathf.Sin(Mathf.Floor(b.Idle * 0.8f) * 2.3f) * 0.8f : 0, perched ? Mathf.Sin(Mathf.Floor(b.Idle * 0.5f) * 1.7f) * 0.3f : 0);
        b.Root.Transform = new Transform3D(new Basis(Vector3.Up, b.Yaw) * new Basis(Vector3.Right, perched ? 0.85f : Mathf.Atan2(v.Y, speed + 0.5f) * 0.5f), a.Position.G() + (perched ? Vector3.Up * 0.20f : Vector3.Zero));
    }

    static Walker Parrot(int id)
    {
        // Two liveries, so that couples can be told apart.
        var (main, wing, tip) = id % 2 == 0 ? (new Color(0.78f, 0.07f, 0.05f), new Color(0.92f, 0.66f, 0.06f), new Color(0.05f, 0.20f, 0.62f)) : (new Color(0.05f, 0.30f, 0.66f), new Color(0.05f, 0.42f, 0.60f), new Color(0.03f, 0.10f, 0.36f));
        var belly = id % 2 == 0 ? main : new Color(0.93f, 0.66f, 0.08f);
        var root = new Node3D();
        var body = Mats.Std(main, 0.7f);
        Mats.Part(root, Shapes.Tube([new(0, 0.02f, -0.17f), new(0, 0, -0.08f), new(0, -0.01f, 0.04f), new(0, 0, 0.16f)], [0.045f, 0.066f, 0.060f, 0.022f], 12, 4), body);
        Mats.Part(root, Shapes.Tube([new(0, -0.02f, -0.15f), new(0, -0.03f, -0.06f), new(0, -0.03f, 0.06f)], [0.032f, 0.050f, 0.030f], 10, 3), Mats.Std(belly, 0.7f));
        for (int k = 0; k < 5; k++) Mats.Part(root, Mats.Box(0.022f, 0.005f, 0.42f - Math.Abs(k - 2) * 0.09f), Mats.Std(k == 2 ? main : tip, 0.6f), new Vector3((k - 2) * 0.014f, 0.002f - Math.Abs(k - 2) * 0.003f, 0.32f - Math.Abs(k - 2) * 0.045f), new Vector3(0, (k - 2) * 3, 0));
        var head = new Node3D { Position = new Vector3(0, 0.035f, -0.19f) };
        root.AddChild(head);
        // The perched body leans back: the head looks level.
        Mats.Part(head, new SphereMesh { Radius = 0.052f, Height = 0.105f, RadialSegments = 14, Rings = 9 }, body);
        Mats.Part(head, Shapes.Tube([new(0, 0.012f, -0.040f), new(0, 0.012f, -0.072f), new(0, -0.016f, -0.092f), new(0, -0.040f, -0.084f)], [0.024f, 0.021f, 0.012f, 0.002f], 9, 4), Mats.Std(id % 2 == 0 ? new Color(0.88f, 0.82f, 0.70f) : new Color(0.06f, 0.06f, 0.07f), 0.3f));
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(head, new SphereMesh { Radius = 0.021f, Height = 0.042f, RadialSegments = 10, Rings = 6 }, Mats.Std(new Color(0.93f, 0.90f, 0.86f)), new Vector3(s * 0.034f, 0.006f, -0.022f));
            Mats.Part(head, new SphereMesh { Radius = 0.008f, Height = 0.016f, RadialSegments = 8, Rings = 5 }, Mats.Std(Colors.Black, 0.1f), new Vector3(s * 0.052f, 0.010f, -0.026f));
        }
        var skin = Skin(wing, tip, tip, 0.45f, 0.48f, 1.2f);
        var wings = Mats.Part(root, Sheet(0.48f, s => (-0.09f + 0.06f * s, 0.08f + 0.10f * s - 0.17f * s * s), 0.02f), skin, new Vector3(0, 0.03f, -0.03f));
        var folded = new Node3D();
        root.AddChild(folded);
        foreach (float s in new[] { -1f, 1f })
        {
            Mats.Part(folded, Shapes.Lump(18, 0.05f, new Vector3(0.020f, 0.045f, 0.13f), 12), Mats.Std(wing, 0.7f), new Vector3(s * 0.058f, 0.01f, 0.0f));
            Mats.Part(folded, Shapes.Lump(19, 0.05f, new Vector3(0.014f, 0.034f, 0.13f), 12), Mats.Std(tip, 0.7f), new Vector3(s * 0.052f, 0.01f, 0.11f));
        }
        return new Walker { Kind = AnimalKind.Parrot, Root = root, Head = head, Wings = wings, Folded = folded, Skin = skin };
    }
}
