using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>
/// The trees one by one. They are drawn many at a time, in patches: this remembers which copies make up each of them,
/// to shake it under the axe, then to take it out of its patch and let it fall.
/// </summary>
public partial class IslandView
{
    /// <summary>One copy of something that belongs to a tree. Layer 0: palm leaves; 1: coconuts; 2: trees of the jungle.</summary>
    readonly record struct Copy(int Tree, int Layer, (int, int) Key, int At);

    readonly Dictionary<int, List<Copy>> _copies = [];
    /// <summary>What each patch holds, and the nodes that draw it.</summary>
    readonly Dictionary<(int layer, (int, int) key), (float[] data, MultiMeshInstance3D[] nodes)> _patches = [];
    readonly HashSet<int> _felled = [];
    MeshInstance3D? _trunks;
    Task<MeshData>? _newTrunks;
    int _shaken = -1;
    float _shake;

    void Remember(IEnumerable<Copy> all) { foreach (var c in all) { if (!_copies.TryGetValue(c.Tree, out var list)) _copies[c.Tree] = list = []; list.Add(c); } }

    void ForgetTrees()
    {
        _copies.Clear();
        _patches.Clear();
        _felled.Clear();
        (_trunks, _newTrunks, _shaken) = (null, null, -1);
    }

    static HashSet<int> Gone(Island isle) => [.. isle.Taken.Keys.Where(k => k >= Island.PalmId)];

    static float Thick(float k) => k < 0.12f ? Mathf.Lerp(0.23f, 0.155f, k / 0.12f) : Mathf.Lerp(0.150f, 0.105f, (k - 0.12f) / 0.88f);

    /// <summary>The trunk of a palm, from under the ground to the crown.</summary>
    static List<(Vector3, float)> Trunk(Palm p, Vector3 from) => [(p.Foot.G() - from + Vector3.Down * 0.3f, 0.25f), .. Enumerable.Range(0, 15).Select(k => (p.TrunkAt(k / 14f).G() - from, Thick(k / 14f)))];

    /// <summary>All the trunks in one mesh.</summary>
    static MeshData Trunks(Island isle, HashSet<int> gone)
    {
        var m = new MeshData();
        for (int i = 0; i < isle.Palms.Count; i++) if (!gone.Contains(Island.PalmId + i)) m.Tube(Trunk(isle.Palms[i], Vector3.Zero), 9);
        return m;
    }

    static Transform3D Read(float[] f, int at)
    {
        int k = at * 16;
        return new(new Vector3(f[k], f[k + 4], f[k + 8]), new Vector3(f[k + 1], f[k + 5], f[k + 9]), new Vector3(f[k + 2], f[k + 6], f[k + 10]), new Vector3(f[k + 3], f[k + 7], f[k + 11]));
    }

    static void Write(float[] f, int at, Transform3D t)
    {
        int k = at * 16;
        (f[k], f[k + 1], f[k + 2], f[k + 3]) = (t.Basis.X.X, t.Basis.Y.X, t.Basis.Z.X, t.Origin.X);
        (f[k + 4], f[k + 5], f[k + 6], f[k + 7]) = (t.Basis.X.Y, t.Basis.Y.Y, t.Basis.Z.Y, t.Origin.Y);
        (f[k + 8], f[k + 9], f[k + 10], f[k + 11]) = (t.Basis.X.Z, t.Basis.Y.Z, t.Basis.Z.Z, t.Origin.Z);
    }

    /// <summary>Draws the copies of a tree moved from where they stand. The patch itself keeps their true place.</summary>
    void Move(int tree, System.Func<Copy, Transform3D, Transform3D> how, bool keep)
    {
        if (!_copies.TryGetValue(tree, out var all)) return;
        foreach (var part in all.GroupBy(c => (c.Layer, c.Key)))
        {
            var (data, nodes) = _patches[part.Key];
            var drawn = keep ? data : (float[])data.Clone();
            foreach (var c in part) Write(drawn, c.At, how(c, Read(data, c.At)));
            foreach (var n in nodes) n.Multimesh.Buffer = drawn;
        }
    }

    /// <summary>Follows what the axe has done since the last frame. True when the trees have grown back and all must be drawn again.</summary>
    bool SyncTrees(World w, float dt)
    {
        var isle = land.Isle;
        if (_felled.Count > 0 && _felled.Any(t => !isle.IsFelled(t))) return true;
        if (_newTrunks is { IsCompleted: true } && _trunks != null) { _trunks.Mesh = _newTrunks.Result.Commit(); _newTrunks = null; }
        if (_shaken >= 0)
        {
            _shake += dt;
            float swing = Mathf.Sin(_shake * 34) * 0.045f * Mathf.Max(0, 1 - _shake / 0.45f);
            var foot = isle.FootOf(_shaken).G();
            // Palm leaves quiver around the crown; a tree sways a little from its foot.
            Move(_shaken, (c, t) => c.Layer < 2 ? new Transform3D(new Basis(Vector3.Right, swing) * new Basis(Vector3.Back, swing * 0.7f) * t.Basis, t.Origin) : new Transform3D(new Basis(Vector3.Right, swing * 0.35f) * t.Basis, t.Origin), false);
            if (_shake > 0.45f) _shaken = -1;
        }
        if (isle.Taken.Count == 0) return false;
        foreach (int tree in _copies.Keys) if (isle.IsFelled(tree) && !_felled.Contains(tree)) { Fell(tree, w); break; }
        return false;
    }

    public void Shake(int tree) { if (_ready) (_shaken, _shake) = (tree, 0); }

    void Fell(int tree, World w)
    {
        var isle = land.Isle;
        var foot = isle.FootOf(tree).G();
        _felled.Add(tree);
        if (_shaken == tree) _shaken = -1;
        // It goes down the way it was pushed, away from the axe.
        var away = foot - w.Player.Head.G();
        away.Y = 0;
        away = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Right;
        float tall = tree >= Island.TreeId ? isle.Trees[tree - Island.TreeId].Size : isle.Palms[tree - Island.PalmId].Crown.Y - isle.Palms[tree - Island.PalmId].Foot.Y;
        float end = 1.2f;
        for (; end < 2.0f; end += 0.03f)
        {
            var top = foot + away * tall * Mathf.Sin(end) + Vector3.Up * tall * Mathf.Cos(end);
            if (top.Y < Mathf.Max(0, isle.HeightAt(top.X, top.Z)) + 0.55f) break;
        }
        var body = new Falling { Position = foot, Axis = Vector3.Up.Cross(away).Normalized(), End = end, Tall = tall };
        if (tree < Island.TreeId)
        {
            var m = new MeshData();
            m.Tube(Trunk(isle.Palms[tree - Island.PalmId], foot), 9);
            Mats.Part(body, m.Commit(), Plants.Bark);
        }
        foreach (var part in _copies[tree].GroupBy(c => (c.Layer, c.Key)))
        {
            var (data, nodes) = _patches[part.Key];
            var own = part.SelectMany(c =>
            {
                var one = data[(c.At * 16)..(c.At * 16 + 16)];
                (one[3], one[7], one[11]) = (one[3] - foot.X, one[7] - foot.Y, one[11] - foot.Z);
                return one;
            }).ToArray();
            // Two nodes for palm leaves: only the finer ones are needed here.
            foreach (var n in part.Key.Layer == 0 ? nodes[..1] : nodes)
                body.AddChild(new MultiMeshInstance3D { Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = n.Multimesh.Mesh, InstanceCount = own.Length / 16, Buffer = own }, MaterialOverride = n.MaterialOverride });
        }
        _near!.AddChild(body);
        Move(tree, (_, t) => new Transform3D(Basis.Identity.Scaled(Vector3.One * 1e-4f), t.Origin + Vector3.Down * 30), true);
        if (tree < Island.TreeId) { var gone = Gone(isle); _newTrunks = Task.Run(() => Trunks(isle, gone)); }
        Stump(tree);
    }

    static StandardMaterial3D? _heart;
    /// <summary>What is left of it, until it grows back.</summary>
    void Stump(int tree)
    {
        var isle = land.Isle;
        var foot = isle.FootOf(tree).G();
        float thick = tree >= Island.TreeId ? 0.15f + 0.02f * isle.Trees[tree - Island.TreeId].Size : 0.20f;
        var n = new Node3D { Position = foot, RotationDegrees = new Vector3(tree * 37 % 9 - 4, tree * 53 % 360, tree * 29 % 9 - 4) };
        _small.AddChild(n);
        Mats.Part(n, Mats.Cyl(thick * 1.16f, 0.75f, 12, thick), Plants.Bark, new Vector3(0, 0, 0));
        _heart ??= new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.62f, 0.40f), Roughness = 0.95f, NormalEnabled = true, NormalTexture = Models.Tex("wood_planks_grey/nor.jpg") };
        Mats.Part(n, Mats.Cyl(thick * 0.92f, 0.02f, 12), _heart, new Vector3(0, 0.370f, 0));
    }

    /// <summary>A tree on its way down: slowly at first, then all at once. It lies there a moment, and is gone.</summary>
    public const float FallSeconds = 1.55f;
    sealed partial class Falling : Node3D
    {
        public required Vector3 Axis;
        public required float End, Tall;
        float _time;
        bool _down;

        public override void _Process(double delta)
        {
            _time += (float)delta;
            float k = Mathf.Min(1, _time / FallSeconds), after = _time - FallSeconds;
            float angle = End * Mathf.Pow(k, 3.1f);
            if (after > 0)
            {
                if (!_down) { _down = true; Scatter(); }
                angle -= 0.07f * Mathf.Exp(-after * 5) * Mathf.Abs(Mathf.Sin(after * 13));
            }
            float leave = Mathf.SmoothStep(2.4f, 3.6f, after);
            Basis = new Basis(Axis, angle).Scaled(Vector3.One * (1 - 0.6f * leave));
            if (leave > 0) Position += Vector3.Down * (float)delta * 1.6f;
            if (after > 3.7f) QueueFree();
        }

        /// <summary>Bits of leaves thrown up where the crown hits the ground.</summary>
        void Scatter()
        {
            var bits = new GpuParticles3D
            {
                Amount = 46, Lifetime = 2.0, OneShot = true, Explosiveness = 0.95f, LocalCoords = false, VisibilityAabb = new Aabb(Vector3.One * -5, Vector3.One * 10),
                ProcessMaterial = new ParticleProcessMaterial
                {
                    EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 1.1f, Direction = Vector3.Up, Spread = 75, InitialVelocityMin = 1.2f, InitialVelocityMax = 3.6f, Gravity = new Vector3(0, -3.2f, 0),
                    DampingMin = 0.8f, DampingMax = 1.6f, ScaleMin = 0.5f, ScaleMax = 1.5f, AngleMin = 0, AngleMax = 360, AngularVelocityMin = -260, AngularVelocityMax = 260, ParticleFlagRotateY = true,
                },
                DrawPass1 = new PlaneMesh { Size = new Vector2(0.05f, 0.16f), Material = new StandardMaterial3D { AlbedoColor = new Color(0.33f, 0.46f, 0.14f), CullMode = BaseMaterial3D.CullModeEnum.Disabled } },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            GetParent().AddChild(bits);
            bits.GlobalPosition = ToGlobal(Vector3.Up * Tall * 0.95f) + Vector3.Up * 0.3f;
            bits.Emitting = true;
            bits.Finished += bits.QueueFree;
        }
    }
}
