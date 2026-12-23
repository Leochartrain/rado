using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>
/// One island as seen. From far away, a single coarse mesh; from closer, the ground, the plants, the camp and the finds.
/// Both are worked out on other threads and put in place a little at a time: sailing past an island never makes the game stumble.
/// </summary>
public partial class IslandView(Landfall land) : Node3D
{
    /// <summary>Metres from the centre: the detailed island appears, then goes away.</summary>
    const float NearIn = 225, NearOut = 300;
    const double Budget = 2.2; // milliseconds of building per frame

    MeshInstance3D? _far;
    Node3D? _near;
    Node3D _small = null!;
    bool _ready, _hurry;
    IEnumerator<int>? _work;
    float _clock;
    readonly List<(int id, Node3D node)> _finds = [];
    Node3D? _lid, _flames;
    OmniLight3D? _glow;
    GpuParticles3D _smoke = null!;
    MultiMeshInstance3D? _swarm;

    // --- Materials shared by every island ---------------------------------------------------------

    static readonly Dictionary<IslandKind, ShaderMaterial> Grounds = [];
    static ShaderMaterial Soil(IslandKind kind)
    {
        if (Grounds.TryGetValue(kind, out var m)) return m;
        Grounds[kind] = m = new() { Shader = GD.Load<Shader>("res://shaders/island.gdshader") };
        foreach (var (name, tex) in new[] { ("sand_diff", "sand/diff"), ("sand_nor", "sand/nor"), ("wet_diff", "damp_beach_sand/diff"), ("leaves_diff", "forest_leaves_02/diff"), ("leaves_nor", "forest_leaves_02/nor"),
            ("soil_diff", "forest_ground_04/diff"), ("rock_diff", "cliff_side/diff"), ("rock_nor", "cliff_side/nor") })
            m.SetShaderParameter(name, Models.Tex(tex + ".jpg"));
        m.SetShaderParameter("noise", Mats.Noise);
        m.SetShaderParameter("sand_tone", V(SandTone(kind)));
        m.SetShaderParameter("rock_tone", V(RockTone(kind)));
        return m;
    }
    static Vector3 V(Color c) => new(c.R, c.G, c.B);
    /// <summary>Coral sand is white, volcanic sand is black.</summary>
    static Color SandTone(IslandKind k) => k switch { IslandKind.Atoll => new(1.08f, 1.12f, 1.24f), IslandKind.Volcano => new(0.085f, 0.082f, 0.095f), _ => Colors.White };
    static Color RockTone(IslandKind k) => k == IslandKind.Volcano ? new(0.36f, 0.33f, 0.33f) : Colors.White;

    static readonly ShaderMaterial Firefly = new() { Shader = GD.Load<Shader>("res://shaders/firefly.gdshader") }, Distant = new() { Shader = GD.Load<Shader>("res://shaders/far_island.gdshader") };
    static StandardMaterial3D? _pond;
    static StandardMaterial3D Pond => _pond ??= new()
    {
        AlbedoColor = new Color(0.05f, 0.20f, 0.19f, 0.72f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.04f, MetallicSpecular = 0.7f,
        NormalEnabled = true, NormalTexture = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 1.5f, Noise = new FastNoiseLite { Frequency = 0.02f, Seed = 8 } }, Uv1Scale = new Vector3(3, 3, 1),
    };
    static readonly StandardMaterial3D Vapour = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true, DisableFog = true,
        AlbedoTexture = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0), Width = 64, Height = 64, Gradient = new Gradient { Offsets = [0, 0.4f, 1], Colors = [Colors.White, new Color(1, 1, 1, 0.45f), new Color(1, 1, 1, 0)] } },
    };
    static readonly StandardMaterial3D NutSkin = new() { AlbedoColor = new Color(0.26f, 0.30f, 0.09f), VertexColorUseAsAlbedo = true, Roughness = 0.6f };
    static StandardMaterial3D? _stem;
    static StandardMaterial3D Stem => _stem ??= new() { AlbedoColor = new Color(0.36f, 0.36f, 0.16f), Roughness = 0.8f, NormalEnabled = true, NormalTexture = Models.Tex("palm_tree_bark/nor.jpg"), Uv1Scale = new Vector3(1, 2, 1) };
    static ShaderMaterial? _rock;
    static ShaderMaterial Rock { get { if (_rock == null) { _rock = SeabedView.Stone("cliff_side", 0.30f, 0.10f, 1.1f); _rock.SetShaderParameter("grey", 0.8f); } return _rock; } }
    static readonly Mesh Nut = Shapes.Lump(6, 0.10f, Vector3.One, 10);
    static Mesh[]? _rocks;
    static Mesh[] Rocks => _rocks ??= [Shapes.Rock(3), Shapes.Rock(8), Shapes.Rock(21)];

    /// <summary>What moves on every island, once a frame.</summary>
    public static void Animate(World w, float time)
    {
        foreach (var m in Grounds.Values) m.SetShaderParameter("time", time);
        Firefly.SetShaderParameter("time", time);
        Firefly.SetShaderParameter("night", Dark(w) * (1 - Mathf.Clamp(w.Weather.Look.Rain * 2, 0, 1)));
        float light = Mathf.Lerp(0.03f, 0.78f, Mathf.SmoothStep(5.2f, 8f, w.Hour) * (1 - Mathf.SmoothStep(17.5f, 20f, w.Hour)));
        Vapour.AlbedoColor = new Color(light, light, light * 1.04f);
        Plants.Sway(time, w.Weather.Look.Wind);
    }
    /// <summary>From dusk to dawn.</summary>
    static float Dark(World w) => Mathf.SmoothStep(19.2f, 20.2f, w.Hour) + 1 - Mathf.SmoothStep(4.6f, 5.6f, w.Hour);

    // --- From one frame to the next ---------------------------------------------------------------

    /// <summary>now: put everything in place at once, for a game that starts or a scene set up for a picture. wait: a nearer island is being built. False while there is work left.</summary>
    public bool Sync(World w, Vector3 cam, float time, bool now, bool wait)
    {
        float far = new Vector2(cam.X - land.Centre.X, cam.Z - land.Centre.Y).Length();
        // The Earth is round: far away only the top shows, and it rises as the raft comes near.
        float over = Mathf.Max(0, far - 170), low = -over * over * 2.8e-5f;
        if (Mathf.Abs(low - Position.Y) > 0.02f || over == 0 && Position.Y != 0) Position = new Vector3(0, low, 0);

        if (_near != null && (far > NearOut || _ready && SyncTrees(w, time - _clock)))
        {
            _near.QueueFree();
            (_near, _ready, _work, _lid, _flames, _glow, _swarm, _heap, _hoard) = (null, false, null, null, null, null, null, null, null);
            _finds.Clear();
            _pebbles.Clear();
            ForgetTrees();
        }
        _clock = time;
        if (_work == null && _far == null) _work = Coarse().GetEnumerator();
        else if (_work == null && _near == null && far < NearIn) _work = Detailed().GetEnumerator();
        if (_work != null && (now || !wait || far < 150))
        {
            // Already there: no time to spread the work.
            _hurry = now || far < 150;
            long start = Stopwatch.GetTimestamp();
            bool more = true;
            while (more && (_hurry || Stopwatch.GetElapsedTime(start).TotalMilliseconds < Budget)) { more = _work.MoveNext(); if (more && _work.Current < 0 && !_hurry) break; }
            if (!more) _work = null;
        }
        if (_far != null) _far.Visible = !_ready;
        if (_ready) State(w, far, time);
        return _work == null && (_ready || far >= NearIn);
    }

    /// <summary>Everything at once and visible, whatever the distance: to have models, shaders and code ready before the first landing.</summary>
    public void Rehearse()
    {
        _hurry = true;
        foreach (var _ in Coarse()) { }
        foreach (var _ in Detailed()) { }
        if (_flames != null) _flames.Visible = true;
    }

    void State(World w, float far, float time)
    {
        var isle = land.Isle;
        if (_swarm != null) _swarm.Visible = far < 160 && Dark(w) > 0;
        _small.Visible = far < 190;
        if (!_small.Visible) return;
        foreach (var (id, node) in _finds) { bool there = isle.IsThere(id, w.Time); if (node.Visible != there) node.Visible = there; }
        if (isle.Wild)
        {
            int digs = isle.Digs;
            // The heap grows and the chest shows a little more with each stroke.
            _heap!.Visible = digs > 0;
            _heap.Scale = Vector3.One * (0.45f + 0.18f * digs);
            _hoard!.Visible = digs > 1;
            _hoard.Position = _hoard.Position with { Y = isle.Treasure.Y + (digs < Island.DigsNeeded ? -0.26f : -0.08f) };
            _lid!.Rotation = new Vector3(Mathf.MoveToward(_lid.Rotation.X, digs == Island.DigsNeeded ? -1.9f : 0, 0.06f), 0, 0);
            return;
        }
        bool lit = isle.Burning > 0;
        _flames!.Visible = _glow!.Visible = lit;
        if (lit)
        {
            float low = Mathf.Clamp(isle.Burning / 60, 0.35f, 1);
            _flames.Scale = Vector3.One * low;
            var smoke = (StandardMaterial3D)((QuadMesh)_smoke.DrawPass1).Material;
            smoke.AlbedoColor = w.IsDaylight ? Colors.White : new Color(0.16f, 0.13f, 0.12f);
            _glow.LightEnergy = low * (w.IsDaylight ? 0.35f : 1) * (7.0f + 0.5f * Mathf.Sin(time * 11) + 0.4f * Mathf.Sin(time * 17.3f));
        }
        _lid!.Rotation = new Vector3(Mathf.MoveToward(_lid.Rotation.X, isle.ChestOpen ? -1.9f : 0, 0.06f), 0, 0);
    }

    // --- Building ---------------------------------------------------------------------------------

    /// <summary>True while another thread is still on it. In a hurry, waits for it instead.</summary>
    bool Pending(Task t) { if (_hurry) t.Wait(); return !t.IsCompleted; }

    IEnumerable<int> Coarse()
    {
        var mesh = Task.Run(() => Silhouette(land.Isle));
        while (Pending(mesh)) yield return -1;
        AddChild(_far = new MeshInstance3D { Mesh = mesh.Result.Commit(), MaterialOverride = Distant, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (land.Kind == IslandKind.Volcano) Steam(land.Isle);
    }

    IEnumerable<int> Detailed()
    {
        var isle = land.Isle;
        AddChild(_near = new Node3D { Visible = false });
        _near.AddChild(_small = new Node3D());
        var ground = Task.Run(() => Ground(isle));
        var gone = Gone(isle);
        var palms = Task.Run(() => (Trunks(isle, gone), Palms(isle, gone)));
        var jungle = Task.Run(() => Jungle(isle, gone));
        var under = Task.Run(() => Undergrowth(isle));
        while (Pending(ground)) yield return -1;
        foreach (var (mesh, fine, alone) in ground.Result)
        {
            const float swap = 46;
            var piece = Mats.Part(_near, mesh.Commit(), Soil(isle.Kind));
            piece.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            if (fine) piece.VisibilityRangeEnd = swap; else if (!alone) piece.VisibilityRangeBegin = swap;
            yield return 0;
        }
        while (Pending(palms)) yield return -1;
        var (trunks, (fronds, nuts, crowns)) = palms.Result;
        _trunks = Mats.Part(_near, trunks.Commit(), Plants.Bark);
        Remember(crowns);
        foreach (int tree in gone) { _felled.Add(tree); Stump(tree); }
        yield return 0;
        foreach (var (key, part) in fronds)
        {
            // Leaflets drawn one by one only on the palms close by.
            const float swap = 62;
            MultiMeshInstance3D fine = Many(Plants.Frond, Plants.PalmLeaves, part, true), plain = Many(Plants.FrondFar, Plants.PalmLeaves, part, true);
            (fine.VisibilityRangeEnd, plain.VisibilityRangeBegin) = (swap, swap);
            _patches[(0, key)] = (part, [fine, plain]);
            yield return 0;
        }
        foreach (var (key, part) in nuts)
        {
            var bunches = Many(Nut, NutSkin, part, false);
            bunches.VisibilityRangeEnd = 90;
            _patches[(1, key)] = (part, [bunches]);
        }
        yield return 0;
        while (Pending(jungle)) yield return -1;
        Remember(jungle.Result.where);
        foreach (var (key, part) in jungle.Result.all)
        {
            int what = key.Item2;
            if (what < 3)
            {
                string end = "dcb"[what].ToString();
                _patches[(2, key)] = (part, [Many(Plants.Pick("pachira_aquatica_01", "bark_" + end), null, part, true), Many(Plants.Pick("pachira_aquatica_01", "leaves_" + end), Plants.Canopy, part, true)]);
            }
            else if (what < 6) Many(Rocks[what - 3], Rock, part, true);
            else if (what == 6) Many(Plants.Paddle, Plants.BananaLeaves, part, true);
            else Many(StemMesh, Stem, part, true);
            yield return 0;
        }
        while (Pending(under)) yield return -1;
        foreach (var ((_, _, kind), part) in under.Result)
        {
            var node = Many(Under[kind].mesh(), Under[kind].mat(), part, false);
            node.VisibilityRangeEnd = kind >= 8 ? 76 : Plants.Reach + UnderCell;
            yield return 0;
        }
        if (isle.HasSpring) Mats.Part(_near, new PlaneMesh { Size = Vector2.One * 10.6f }, Pond, isle.Spring.G());
        if (isle.Kind == IslandKind.Jungle) Fireflies(isle);
        yield return 0;
        if (isle.Wild) Treasure(isle); else Camp(isle);
        yield return 0;
        Shells(isle);
        var sm = Many(Pebble, PebbleGrey, MeshData.Buffer(_pebbles), true);
        sm.Reparent(_small, false);
        foreach (int k in Finds(isle)) yield return k;
        _near.Visible = _ready = true;
    }

    MultiMeshInstance3D Many(Mesh mesh, Material? mat, float[] all, bool shadow)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = all.Length / 16, Buffer = all };
        var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        _near!.AddChild(node);
        return node;
    }

    /// <summary>Copies sorted by place: what is behind the camera, or too far for a shadow, is skipped a whole patch at a time.</summary>
    sealed class Patches<T>(float cell, Vector2 centre) where T : notnull
    {
        readonly Dictionary<(int, T), List<(Transform3D, Color)>> _all = [];
        public ((int, T) key, int at) Add(T what, Transform3D t, Color c)
        {
            var key = (Mathf.FloorToInt((t.Origin.X - centre.X) / cell) * 100 + Mathf.FloorToInt((t.Origin.Z - centre.Y) / cell), what);
            if (!_all.TryGetValue(key, out var list)) _all[key] = list = [];
            list.Add((t, c));
            return (key, list.Count - 1);
        }
        public Dictionary<(int, T), float[]> Done() => _all.ToDictionary(p => p.Key, p => MeshData.Buffer(p.Value));
    }

    // --- Ground -----------------------------------------------------------------------------------

    /// <summary>How much plants cover the ground, 0 on sand and ash.</summary>
    static float Cover(Island i, float x, float z, float h) => i.Kind switch
    {
        IslandKind.Atoll => 0.72f * Mathf.SmoothStep(3.4f, 7f, i.Inland(x, z)),
        IslandKind.Volcano => Mathf.SmoothStep(4f, 10f, i.Inland(x, z)) * (1 - Mathf.SmoothStep(5.5f, 11f, h + 1.6f * Mathf.Sin(x * 0.31f) * Mathf.Sin(z * 0.27f))),
        _ => Mathf.SmoothStep(5f, 14f, i.Inland(x, z)),
    };

    static Vector3 Up(Island i, float x, float z, float e) => new Vector3(i.HeightAt(x - e, z) - i.HeightAt(x + e, z), 2 * e, i.HeightAt(x, z - e) - i.HeightAt(x, z + e)).Normalized();

    static MeshData Rings(Island i, List<float> rings, int around, float e, Func<float, float, float, Vector3, Color> paint)
    {
        var m = new MeshData();
        for (int r = 0; r < rings.Count; r++)
            for (int a = 0; a <= around; a++)
            {
                float t = a % around * Mathf.Tau / around, x = i.Centre.X + Mathf.Cos(t) * rings[r], z = i.Centre.Y + Mathf.Sin(t) * rings[r], h = i.HeightAt(x, z);
                var up = Up(i, x, z, e);
                m.V.Add(new Vector3(x, h, z));
                m.N.Add(up);
                m.C.Add(paint(x, z, h, up));
            }
        for (int r = 0; r < rings.Count - 1; r++)
            for (int a = 0; a < around; a++) { int p = r * (around + 1) + a, s = p + around + 1; m.I.AddRange([p, s, p + 1, p + 1, s, s + 1]); }
        return m;
    }

    /// <summary>Side of a square of ground. Those on land have a fine and a coarse version, those under the sea only a coarse one.</summary>
    const float Square = 24;
    const int Land = 2, Sea = 5;

    static List<(MeshData mesh, bool fine, bool alone)> Ground(Island i)
    {
        var all = new List<(MeshData, bool, bool)>();
        for (int cx = -Sea; cx <= Sea; cx++)
            for (int cz = -Sea; cz <= Sea; cz++)
            {
                bool land = Math.Abs(cx) <= Land && Math.Abs(cz) <= Land;
                var corner = new Vector2(i.Centre.X + (cx - 0.5f) * Square, i.Centre.Y + (cz - 0.5f) * Square);
                foreach (int n in land ? new[] { 40, 10 } : [6])
                {
                    var m = Piece(i, corner, n);
                    if (m.I.Count > 0) all.Add((m, n == 40, !land));
                }
            }
        return all;
    }

    static MeshData Piece(Island i, Vector2 corner, int n)
    {
        var m = new MeshData();
        float step = Square / n;
        // One more row all around, folded down: no gap shows between two squares of different detail.
        for (int a = -1; a <= n + 1; a++)
            for (int b = -1; b <= n + 1; b++)
            {
                float x = corner.X + Math.Clamp(a, 0, n) * step, z = corner.Y + Math.Clamp(b, 0, n) * step, h = i.HeightAt(x, z);
                float worn = i.Wild ? 0 : 1 - Mathf.SmoothStep(4.0f, 7f, Mathf.Min(new Vector2(x - i.Fire.X, z - i.Fire.Z).Length(), new Vector2(x - i.Hut.X, z - i.Hut.Z).Length() + 0.6f));
                bool skirt = a < 0 || b < 0 || a > n || b > n;
                m.V.Add(new Vector3(x, skirt ? h - 0.35f : h, z));
                m.N.Add(Up(i, x, z, 0.3f));
                m.C.Add(new Color(Cover(i, x, z, h) * (1 - worn), worn, 0));
            }
        const float edge = Island.Reach - 1;
        bool Off(int k) => new Vector2(m.V[k].X - i.Centre.X, m.V[k].Z - i.Centre.Y).LengthSquared() > edge * edge;
        for (int a = 0; a < n + 2; a++)
            for (int b = 0; b < n + 2; b++)
            {
                int p = a * (n + 3) + b, q = p + n + 3;
                if (!Off(p) && !Off(p + 1) && !Off(q) && !Off(q + 1)) m.I.AddRange([p, q, p + 1, p + 1, q, q + 1]);
            }
        return m;
    }

    /// <summary>The whole island in about eight thousand triangles.</summary>
    static MeshData Silhouette(Island i)
    {
        Color sand = new Color(0.74f, 0.64f, 0.46f) * SandTone(i.Kind), rock = new Color(0.40f, 0.38f, 0.34f) * RockTone(i.Kind), green = new(0.075f, 0.110f, 0.030f), leaf = new(0.075f, 0.130f, 0.030f);
        List<float> rings = [.. Enumerable.Range(0, 31).Select(k => k * 2.1f)];
        var m = Rings(i, rings, 80, 1.2f, (x, z, h, up) =>
        {
            var c = sand.Lerp(green, Mathf.SmoothStep(0.25f, 0.7f, Cover(i, x, z, h))).Lerp(rock, Mathf.SmoothStep(0.17f, 0.34f, 1 - up.Y) * Mathf.SmoothStep(0.8f, 2, h));
            return h < 0.3f ? c * 0.75f : c;
        });
        foreach (var p in i.Palms)
        {
            Vector3 At(float k) => p.TrunkAt(k).G();
            m.Tube([(p.Foot.G(), 0.2f), (At(0.5f), 0.14f), (At(1), 0.11f)], 4, new Color(0.23f, 0.19f, 0.14f));
            for (int f = 0; f < 9; f++)
            {
                float a = p.Turn + f * 2.4f, lift = 0.55f - f * 0.17f;
                Vector3 to = new(Mathf.Cos(a), 0, Mathf.Sin(a)), side = new(-to.Z, 0, to.X), o = At(1);
                int first = m.V.Count;
                for (int k = 0; k < 4; k++)
                {
                    float d = k / 3f * 2.7f, y = Mathf.Sin(lift) * d - 0.16f * d * d;
                    foreach (float s in new[] { -1f, 1f })
                    {
                        m.V.Add(o + to * d * 0.9f + side * s * (k is 0 or 3 ? 0.08f : 0.36f) + Vector3.Up * y);
                        m.N.Add((Vector3.Up + to * 0.3f).Normalized());
                        m.C.Add(leaf * (0.75f + f % 3 * 0.2f));
                    }
                }
                for (int k = 0; k < 3; k++) m.Quad(first + k * 2, first + k * 2 + 1, first + k * 2 + 2, first + k * 2 + 3);
            }
        }
        foreach (var t in i.Trees)
        {
            var c = new Color(0.060f, 0.105f, 0.022f) * (0.85f + t.Kind % 3 * 0.15f);
            m.Ball(t.Foot.G() + Vector3.Up * t.Size * 0.68f, new Vector3(0.36f, 0.34f, 0.36f) * t.Size, c, t.Kind + (int)(t.Turn * 100));
        }
        foreach (var r in i.Boulders) if (r.Size > 0.9f) m.Ball(r.Foot.G() + Vector3.Up * r.Size * 0.2f, new Vector3(1, 0.85f, 1) * r.Size, rock, r.Kind, 5, 3);
        if (!i.Wild)
        {
            // The roof of the hut, seen from the sea.
            var b = new Transform3D(new Basis(Vector3.Up, -i.HutTurn), i.Hut.G());
            foreach (float s in new[] { -1f, 1f })
            {
                int first = m.V.Count;
                foreach (var (x, k) in new[] { (-2.8f, 0f), (2.1f, 0f), (-2.8f, 1f), (2.1f, 1f) })
                {
                    m.V.Add(b * new Vector3(x, 3.35f - k * 1.55f, s * k * 2.7f));
                    m.N.Add((b.Basis * new Vector3(0, 1, s * 0.5f)).Normalized());
                    m.C.Add(new Color(0.42f, 0.32f, 0.18f));
                }
                m.Quad(first, first + 1, first + 2, first + 3);
            }
        }
        return m;
    }

    /// <summary>The volcano sleeps, but its lake is warm: a white plume that shows the way from far off.</summary>
    void Steam(Island isle)
    {
        AddChild(new GpuParticles3D
        {
            Position = isle.Spring.G() + Vector3.Up * 0.5f, Amount = 60, Lifetime = 20, Preprocess = 20, VisibilityAabb = new Aabb(new Vector3(-30, -2, -30), new Vector3(60, 60, 60)),
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 2.4f, Direction = Vector3.Up, Spread = 9, InitialVelocityMin = 1.3f, InitialVelocityMax = 2.1f, Gravity = new Vector3(0.07f, 0, 0.04f),
                ScaleMin = 0.8f, ScaleMax = 1.3f, AngleMin = 0, AngleMax = 360,
                ScaleCurve = new CurveTexture { Curve = Rising() },
                ColorRamp = new GradientTexture1D { Gradient = new Gradient { Offsets = [0, 0.15f, 0.5f, 1], Colors = [new Color(1, 1, 1, 0), new Color(0.95f, 0.96f, 0.97f, 0.55f), new Color(0.95f, 0.96f, 0.97f, 0.34f), new Color(1, 1, 1, 0)] } },
            },
            DrawPass1 = new QuadMesh { Size = Vector2.One * 13, Material = Vapour },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }
    static Curve Rising() { var c = new Curve(); c.AddPoint(new Vector2(0, 0.18f)); c.AddPoint(new Vector2(1, 1)); return c; }

    // --- Plants -----------------------------------------------------------------------------------

    const float Patch = 27;

    static (Dictionary<(int, int), float[]> fronds, Dictionary<(int, int), float[]> nuts, List<Copy> where) Palms(Island isle, HashSet<int> gone)
    {
        var where = new List<Copy>();
        Patches<int> fronds = new(Patch, isle.Centre.G()), nuts = new(Patch, isle.Centre.G());
        var rng = new Random(isle.Seed + 3);
        float U() => (float)rng.NextDouble();
        for (int i = 0; i < isle.Palms.Count; i++)
        {
            var p = isle.Palms[i];
            int tree = Island.PalmId + i;
            // The dice are thrown for a fallen one too: the others must not change.
            void Put(int layer, Patches<int> into, Transform3D t, Color c)
            {
                if (gone.Contains(tree)) return;
                var (key, at) = into.Add(0, t, c);
                where.Add(new(tree, layer, key, at));
            }
            var top = p.Crown.G();
            int count = 15 + rng.Next(4);
            float size = 2.7f + U() * 0.7f;
            for (int f = 0; f < count; f++)
            {
                // Young leaves stand, old ones hang, and the last are dry.
                float age = (f + U() * 0.6f) / count, turn = p.Turn + f * 2.4f, lift = Mathf.Lerp(0.55f, -1.05f, age * age * 0.35f + age * 0.65f);
                bool dry = f >= count - 2;
                var b = new Basis(Vector3.Up, turn) * new Basis(Vector3.Back, lift) * new Basis(Vector3.Right, (U() - 0.5f) * 0.5f);
                Put(0, fronds, new Transform3D(b.Scaled(Vector3.One * size * (dry ? 0.8f : 0.85f + U() * 0.25f)), top + Vector3.Up * 0.05f), dry ? new Color(1.9f, 1.10f, 0.95f) : Colors.White * (0.8f + U() * 0.4f));
            }
            if (p.Kind != 2)
                for (int c = 0; c < 6; c++)
                {
                    float a = c * 1.05f + p.Turn;
                    Put(1, nuts, new Transform3D(new Basis(Vector3.Up, a).Scaled(new Vector3(0.115f, 0.14f, 0.115f)), top + new Vector3(Mathf.Cos(a) * 0.19f, -0.17f - c % 2 * 0.10f, Mathf.Sin(a) * 0.19f)), c % 3 == 0 ? new Color(1.3f, 0.9f, 0.5f) : Colors.White);
                }
        }
        return (fronds.Done(), nuts.Done(), where);
    }

    void Fireflies(Island isle)
    {
        var rng = new Random(isle.Seed + 9);
        float U() => (float)rng.NextDouble();
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = new QuadMesh { Material = Firefly }, InstanceCount = 340 };
        for (int k = 0; k < many.InstanceCount; k++)
        {
            // Gathered around the trees, and over the spring.
            var by = k % 5 == 0 ? isle.Spring : isle.Trees[rng.Next(isle.Trees.Count)].Foot;
            float a = U() * Mathf.Tau, d = 0.8f + U() * 4.5f, x = by.X + Mathf.Cos(a) * d, z = by.Z + Mathf.Sin(a) * d;
            many.SetInstanceTransform(k, new Transform3D(Basis.Identity, new Vector3(x, Mathf.Max(isle.HeightAt(x, z), k % 5 == 0 ? isle.Spring.Y : -9) + 0.4f + U() * 1.8f, z)));
            many.SetInstanceCustomData(k, new Color(U(), U(), U(), 0));
        }
        _near!.AddChild(_swarm = new MultiMeshInstance3D { Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    static Mesh? _stemMesh;
    static Mesh StemMesh => _stemMesh ??= Shapes.Tube([new(0, -0.2f, 0), new(0.02f, 0.8f, 0), new(0, 1.7f, 0.03f)], [0.12f, 0.10f, 0.065f], 10, 3);

    /// <summary>0 to 2: trees; 3 to 5: rocks; 6: banana leaves; 7: banana stems.</summary>
    static (Dictionary<(int, int), float[]> all, List<Copy> where) Jungle(Island isle, HashSet<int> gone)
    {
        var all = new Patches<int>(Patch, isle.Centre.G());
        var where = new List<Copy>();
        for (int i = 0; i < isle.Trees.Count; i++)
        {
            var t = isle.Trees[i];
            if (gone.Contains(Island.TreeId + i)) continue;
            float tall = (t.Kind % 3) switch { 0 => 1.89f, 1 => 1.15f, _ => 0.73f };
            var (key, at) = all.Add(t.Kind % 3, new Transform3D(new Basis(Vector3.Up, t.Turn).Scaled(Vector3.One * t.Size / tall), t.Foot.G() - Vector3.Up * 0.06f), Colors.White);
            where.Add(new(Island.TreeId + i, 2, key, at));
        }
        foreach (var b in isle.Bananas)
        {
            var foot = b.Foot.G();
            all.Add(7, new Transform3D(Basis.Identity.Scaled(new Vector3(1, b.Size, 1)), foot), Colors.White);
            for (int k = 0; k < 9; k++)
                all.Add(6, new Transform3D((new Basis(Vector3.Up, b.Turn + k * 2.4f) * new Basis(Vector3.Back, 0.25f - k * 0.085f)).Scaled(Vector3.One * b.Size * (1.9f - k % 3 * 0.2f)), foot + Vector3.Up * (1.72f - k * 0.02f) * b.Size), Colors.White * (0.85f + k % 4 * 0.1f));
        }
        // Sunk to the lowest ground around it: nothing hangs over a slope.
        float Low(Growth r) => Enumerable.Range(0, 8).Min(k => isle.HeightAt(r.Foot.X + Mathf.Cos(k * 0.785f) * r.Size * 0.7f, r.Foot.Z + Mathf.Sin(k * 0.785f) * r.Size * 0.7f));
        foreach (var r in isle.Boulders)
            all.Add(3 + r.Kind % 3, new Transform3D(new Basis(Vector3.Up, r.Turn).Scaled(new Vector3(1, 0.85f, 1) * r.Size), r.Foot.G() with { Y = Low(r) + r.Size * 0.38f }), RockTone(isle.Kind));
        return (all.Done(), where);
    }

    const float UnderCell = 13;
    /// <summary>What grows low: mesh, material, smallest and largest size.</summary>
    static readonly (Func<Mesh> mesh, Func<Material> mat, float small, float big)[] Under =
    [
        (() => Plants.Pick("fern_02", "_b"), () => Plants.Fern, 1.3f, 2.3f), (() => Plants.Pick("fern_02", "_c"), () => Plants.Fern, 1.3f, 2.2f), (() => Plants.Pick("fern_02", "_a"), () => Plants.Fern, 1.2f, 2.2f), (() => Plants.Pick("fern_02", "_d"), () => Plants.Fern, 1.2f, 2.2f),
        (() => Plants.Pick("calathea_orbifolia_01", "_b"), () => Plants.Calathea, 1.6f, 2.9f), (() => Plants.Pick("calathea_orbifolia_01", "_e"), () => Plants.Calathea, 2.2f, 4.0f), (() => Plants.Pick("shrub_sorrel_01", "_d"), () => Plants.Sorrel, 5f, 8f),
        (() => Plants.Turf, () => Plants.Grass, 0, 0), (() => Plants.Pick("anthurium_botany_01", "_b"), () => Plants.Arum, 1.7f, 2.6f), (() => Plants.Pick("anthurium_botany_01", "_c"), () => Plants.Arum, 1.7f, 2.6f),
    ];

    static Dictionary<(int, int, int), float[]> Undergrowth(Island isle)
    {
        var rng = new Random(isle.Seed + 11);
        float U() => (float)rng.NextDouble();
        Dictionary<(int, int, int), List<(Transform3D, Color)>> cells = [];
        void Put(int kind, Vector2 p, float size, Color c, float cell = UnderCell)
        {
            var key = (Mathf.FloorToInt(p.X / cell), Mathf.FloorToInt(p.Y / cell), kind);
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
            var lean = new Basis(new Quaternion(Vector3.Up, Up(isle, p.X, p.Y, 0.4f).Lerp(Vector3.Up, 0.4f).Normalized()));
            list.Add((new Transform3D((lean * new Basis(Vector3.Up, U() * Mathf.Tau)).Scaled(Vector3.One * size), new Vector3(p.X, isle.HeightAt(p.X, p.Y) - 0.02f, p.Y)), c));
        }
        bool Clear(Vector2 p, float camp) => (isle.Wild || new Vector2(p.X - isle.Fire.X, p.Y - isle.Fire.Z).Length() > camp && new Vector2(p.X - isle.Hut.X, p.Y - isle.Hut.Z).Length() > 4.2f)
            && (!isle.HasSpring || new Vector2(p.X - isle.Spring.X, p.Y - isle.Spring.Z).Length() > 4.5f) && isle.Collide(p.S(), 0.15f) == p.S();
        const int grass = 7;
        bool jungle = isle.Kind == IslandKind.Jungle, atoll = isle.Kind == IslandKind.Atoll;
        for (int i = 0; i < 9000; i++)
        {
            float a = U() * Mathf.Tau, d = Mathf.Sqrt(U()) * 54;
            var p = new Vector2(isle.Centre.X + Mathf.Cos(a) * d, isle.Centre.Y + Mathf.Sin(a) * d);
            float inland = isle.Inland(p.X, p.Y);
            if (inland < 3.5f || !Clear(p, 5)) continue;
            // Patches: here ferns, there broad leaves, elsewhere a glade of grass.
            float patch = Mathf.Sin(p.X * 0.19f + 2 * Mathf.Sin(p.Y * 0.08f)) * Mathf.Sin(p.Y * 0.17f + 1.1f), thick = jungle ? Mathf.SmoothStep(7f, 15f, inland) : Cover(isle, p.X, p.Y, isle.HeightAt(p.X, p.Y));
            if (!jungle && U() > 0.12f + thick) continue;
            if (i % 3 == 0)
            {
                if (U() > 0.25f + 0.75f * thick || U() < patch * 0.8f) continue;
                int kind = atoll || inland < 11 && U() < 0.5f ? 6 : patch < -0.25f && jungle ? 4 + rng.Next(2) : U() < 0.10f ? 6 : rng.Next(4);
                if (atoll && U() < 0.6f) continue;
                Put(kind, p, Mathf.Lerp(Under[kind].small, Under[kind].big, U()) * (jungle ? 1 : 0.8f), Colors.White * (0.75f + U() * 0.5f));
            }
            else if (U() < 0.20f + 0.75f * thick) Put(grass, p, (0.18f + U() * 0.32f) * (0.6f + 0.4f * thick), Colors.White * (0.7f + U() * 0.6f));
        }
        // Big leaves at the foot of the trees.
        if (jungle) foreach (var t in isle.Trees.Concat(isle.Boulders))
        {
            float a = U() * Mathf.Tau, d = 0.7f + t.Size * 0.2f + (t.Size < 2.5f ? t.Size * 0.8f : 0);
            var p = new Vector2(t.Foot.X + Mathf.Cos(a) * d, t.Foot.Z + Mathf.Sin(a) * d);
            if (isle.Inland(p.X, p.Y) < 8 || !Clear(p, 5)) continue;
            int kind = U() < 0.5f ? 8 : 9;
            Put(kind, p, Mathf.Lerp(Under[kind].small, Under[kind].big, U()), Colors.White, 26);
        }
        return cells.ToDictionary(c => c.Key, c => MeshData.Buffer(c.Value));
    }

    /// <summary>Shells along the tide line.</summary>
    void Shells(Island isle)
    {
        var rng = new Random(isle.Seed + 17);
        float U() => (float)rng.NextDouble();
        var list = new List<(Transform3D, Color)>();
        for (int i = 0; i < 14; i++)
        {
            float a = U() * Mathf.Tau, d = 60;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float want = 0.8f + U() * 2.5f;
            while (d > 20 && isle.Inland(isle.Centre.X + dir.X * d, isle.Centre.Y + dir.Y * d) < want) d -= 0.2f;
            float x = isle.Centre.X + dir.X * d, z = isle.Centre.Y + dir.Y * d;
            if (d > 20) list.Add((new Transform3D(new Basis(Vector3.Up, U() * 6).Scaled(Vector3.One * (1.2f + U())), new Vector3(x, isle.HeightAt(x, z) - 0.01f, z)), Colors.White));
        }
        Many(Models.MeshOf("res://assets/polyhaven/lambis_shell/lambis_shell.gltf"), null, MeshData.Buffer(list), false).VisibilityRangeEnd = 120;
    }

    // --- What people left -------------------------------------------------------------------------

    static StandardMaterial3D Tiled(string tex, Color c, float scale, float bump = 1.2f) => new()
    {
        AlbedoTexture = Models.Tex(tex + "/diff.jpg"), AlbedoColor = c, NormalEnabled = true, NormalTexture = Models.Tex(tex + "/nor.jpg"), NormalScale = bump, Roughness = 1, Uv1Scale = new Vector3(scale, scale, 1),
    };

    void Camp(Island isle)
    {
        var hut = new Node3D { Position = isle.Hut.G(), Rotation = new Vector3(0, -isle.HutTurn, 0) };
        _near!.AddChild(hut);
        var bamboo = Tiled("bamboo_wall", new Color(1.0f, 0.88f, 0.66f), 1.6f);
        var pole = Tiled("bamboo_wall", new Color(0.75f, 0.62f, 0.42f), 0.12f, 0.4f);
        var thatch = Tiled("thatch_roof_angled", new Color(1.75f, 1.35f, 0.85f), 1.5f, 1.6f);
        thatch.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        void Post(float x, float z, float h) => Mats.Part(hut, Mats.Cyl(0.055f, h + 0.4f, 9), pole, new Vector3(x, h / 2 - 0.2f, z));
        void Beam(Vector3 a, Vector3 b, float r = 0.045f) => Mats.Part(hut, Shapes.Tube([a, b], [r, r], 8, 1), pole);
        foreach (float s in new[] { -1f, 1f })
        {
            Post(1.45f, s * 2.35f, 1.85f); Post(-2.2f, s * 2.35f, 1.85f); Post(-0.4f, s * 2.35f, 1.85f);
            Beam(new Vector3(-2.7f, 1.88f, s * 2.35f), new Vector3(2.0f, 1.88f, s * 2.35f));
            Beam(new Vector3(1.45f, 1.88f, s * 2.35f), new Vector3(1.45f, 3.22f, 0)); Beam(new Vector3(-2.2f, 1.88f, s * 2.35f), new Vector3(-2.2f, 3.22f, 0));
            Mats.Part(hut, new BoxMesh { Size = new Vector3(3.5f, 1.55f, 0.05f) }, bamboo, new Vector3(-0.4f, 0.78f, s * 2.32f));
            // Two layers of thatch, the lower one longer.
            float pitch = Mathf.Atan2(1.34f, 2.35f);
            for (int layer = 0; layer < 2; layer++)
            {
                float len = layer == 0 ? 3.15f : 1.75f;
                var mid = new Vector3(-0.35f, 3.32f + layer * 0.10f - Mathf.Sin(pitch) * len / 2, s * Mathf.Cos(pitch) * len / 2);
                Mats.Part(hut, new BoxMesh { Size = new Vector3(4.9f - layer * 0.12f, 0.13f, len) }, thatch, mid, new Vector3(s * Mathf.RadToDeg(pitch), 0, 0));
            }
        }
        Beam(new Vector3(-2.9f, 3.24f, 0), new Vector3(2.2f, 3.24f, 0), 0.06f);
        Mats.Part(hut, new BoxMesh { Size = new Vector3(0.05f, 1.85f, 4.65f) }, bamboo, new Vector3(-2.2f, 0.92f, 0));
        Mats.Part(hut, new PrismMesh { Size = new Vector3(4.7f, 1.34f, 0.05f) }, bamboo, new Vector3(-2.2f, 2.52f, 0), new Vector3(0, 90, 0));
        // Bed of leaves, lamp, and the ridge pole's bunch of dry palm.
        Mats.Part(hut, Mats.Box(1.9f, 0.10f, 0.85f), pole, new Vector3(-0.9f, 0.32f, -1.7f));
        foreach (var (x, z) in new[] { (-1.75f, -1.35f), (-0.05f, -1.35f), (-1.75f, -2.05f), (-0.05f, -2.05f) }) Mats.Part(hut, Mats.Cyl(0.05f, 0.4f, 8), pole, new Vector3(x, 0.15f, z));
        for (int k = 0; k < 5; k++) hut.AddChild(Turned(Props.Item(Item.Leaf), new Vector3(-1.4f + k * 0.28f, 0.42f, -1.7f), new Vector3(0, 80 + k * 13, 0), 0.75f));
        hut.AddChild(Turned(new Node3D(), Vector3.Zero, Vector3.Zero, 1));
        Models.Add(hut, "wooden_lantern_01", 0.34f, new Vector3(-0.1f, 1.62f, 1.4f));
        Models.Add(hut, "wine_barrel_01", 0.95f, new Vector3(2.2f, 0.42f, 2.6f));
        Models.Add(hut, "wine_barrel_01", 0.95f, new Vector3(2.9f, 0.33f, 3.3f), new Vector3(90, 40, 0));
        Models.Add(hut, "wooden_bucket_02", 0.36f, new Vector3(1.9f, 0.16f, -2.6f));
        _lid = Props.Chest(Placed(isle.Chest.G(), -isle.HutTurn + 1.57f + 0.12f));
        // The journal, open on a crate.
        var desk = Placed(isle.Journal.G(), -isle.HutTurn + 0.3f);
        Models.Add(desk, "wooden_crate_02", 0.62f, new Vector3(0, 0.26f, 0));
        var book = new Node3D { Position = new Vector3(0, 0.56f, 0), RotationDegrees = new Vector3(0, 100, 0) };
        desk.AddChild(book);
        var paper = Mats.Std(new Color(0.86f, 0.78f, 0.60f), 0.95f);
        Mats.Part(book, Mats.Box(0.40f, 0.012f, 0.27f), Mats.Std(new Color(0.24f, 0.12f, 0.07f), 0.7f));
        foreach (float s in new[] { -1f, 1f }) Mats.Part(book, Mats.Box(0.185f, 0.022f, 0.25f), paper, new Vector3(s * 0.095f, 0.016f, 0), new Vector3(0, 0, s * 4));
        for (int l = 0; l < 7; l++) foreach (float s in new[] { -1f, 1f }) Mats.Part(book, Mats.Box(0.13f - l % 3 * 0.02f, 0.001f, 0.004f), Mats.Std(new Color(0.16f, 0.12f, 0.12f)), new Vector3(s * 0.095f, 0.0285f, -0.09f + l * 0.028f), new Vector3(0, 0, s * 4));
        // Cold hearth: ring of stones, charred logs, a spit, and a trunk to sit on.
        var fire = Placed(isle.Fire.G(), 0.4f);
        for (int k = 0; k < 10; k++) { float a = k * 0.628f; Pebbles(k, fire.Transform * new Vector3(Mathf.Cos(a) * 0.62f, 0.05f, Mathf.Sin(a) * 0.62f), 1); }
        var char_ = Mats.Std(new Color(0.035f, 0.03f, 0.03f), 1);
        for (int k = 0; k < 5; k++) Mats.Part(fire, Mats.Cyl(0.055f, 0.8f, 8), char_, new Vector3(0, 0.12f, 0), new Vector3(74, k * 72, 0));
        Mats.Part(fire, Mats.Cyl(0.5f, 0.03f, 18), char_, new Vector3(0, 0.0f, 0));
        foreach (float s in new[] { -1f, 1f }) Mats.Part(fire, Mats.Cyl(0.025f, 1.1f, 7), pole, new Vector3(s * 0.85f, 0.45f, 0), new Vector3(0, 0, s * 5));
        Mats.Part(fire, Mats.Cyl(0.018f, 1.9f, 7), pole, new Vector3(0, 0.97f, 0), new Vector3(0, 0, 90));
        Models.Add(fire, "brass_pot_01", 0.34f, new Vector3(0.05f, 0.68f, 0));
        Mats.Part(fire, Shapes.Tube([new(-1.0f, 0.16f, 1.5f), new(0, 0.19f, 1.62f), new(1.1f, 0.15f, 1.5f)], [0.19f, 0.20f, 0.16f], 10, 3), Plants.Bark);
        // Flames when lit: soft sheets of light rising and shrinking.
        fire.AddChild(_flames = new Node3D { Position = new Vector3(0, 0.16f, 0), Visible = false });
        _flames.AddChild(new FireSound());
        var puff = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0), Width = 64, Height = 64, Gradient = new Gradient { Offsets = [0, 0.45f, 1], Colors = [Colors.White, new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0)] } };
        GpuParticles3D Rise(int amount, double life, float size, float speed, Color warm, Color faded, BaseMaterial3D.BlendModeEnum blend) => new()
        {
            Amount = amount, Lifetime = life, Preprocess = life, VisibilityAabb = new Aabb(new Vector3(-2, -1, -2), new Vector3(4, 9, 4)),
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.20f, Direction = Vector3.Up, Spread = 10, InitialVelocityMin = speed * 0.7f, InitialVelocityMax = speed * 1.3f, Gravity = Vector3.Zero,
                ScaleMin = 0.7f, ScaleMax = 1.2f, ColorRamp = new GradientTexture1D { Gradient = new Gradient { Offsets = [0, 0.25f, 1], Colors = [warm with { A = 0 }, warm, faded] } },
            },
            DrawPass1 = new QuadMesh { Size = Vector2.One * size, Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, AlbedoTexture = puff, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = blend, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles } },
        };
        _flames.AddChild(Rise(60, 0.6, 0.24f, 1.05f, new Color(1.0f, 0.45f, 0.10f, 0.55f), new Color(0.9f, 0.12f, 0.02f, 0), BaseMaterial3D.BlendModeEnum.Add));
        _flames.AddChild(_smoke = Rise(26, 5, 0.75f, 1.0f, new Color(0.42f, 0.41f, 0.40f, 0.10f), new Color(0.5f, 0.5f, 0.5f, 0), BaseMaterial3D.BlendModeEnum.Mix));
        fire.AddChild(_glow = new OmniLight3D { Position = new Vector3(0, 0.42f, 0), LightColor = new Color(1, 0.58f, 0.26f), OmniRange = 15, OmniAttenuation = 1.0f, ShadowEnabled = true });
        // A flag on the hill, for passing ships.
        var top = isle.Hut.G();
        for (int x = -46; x <= 46; x += 2) for (int z = -46; z <= 46; z += 2) { float h = isle.HeightAt(isle.Centre.X + x, isle.Centre.Y + z); if (h > top.Y) top = new Vector3(isle.Centre.X + x, h, isle.Centre.Y + z); }
        var flag = Props.Station(Station.Streamer);
        flag.Position = top - Vector3.Up * 0.2f;
        flag.Scale = Vector3.One * 1.7f;
        _near.AddChild(flag);
        // And three letters of stone on the beach.
        string[] rows = ["###.###.###", "#...#.#.#..", "###.#.#.###", "..#.#.#...#", "###.###.###"];
        for (int r = 0; r < 5; r++)
            for (int c = 0; c < 11; c++)
            {
                if (rows[r][c] != '#') continue;
                var at = isle.ToWorld(new System.Numerics.Vector2(30.0f - r * 0.75f, -16.0f + c * 0.62f));
                Pebbles(r * 7 + c, new Vector3(at.X, isle.HeightAt(at.X, at.Y) + 0.05f, at.Y), 1.6f);
            }
    }

    /// <summary>A small thing: not drawn from out at sea.</summary>
    Node3D Placed(Vector3 at, float turn) { var n = new Node3D { Position = at, Rotation = new Vector3(0, turn, 0) }; _small.AddChild(n); return n; }
    static Node3D Turned(Node3D n, Vector3 pos, Vector3 deg, float scale) { (n.Position, n.RotationDegrees, n.Scale) = (pos, deg, Vector3.One * scale); return n; }
    static readonly Mesh Pebble = Shapes.Lump(4, 0.75f, new Vector3(1, 0.7f, 0.85f), 12);
    static readonly StandardMaterial3D PebbleGrey = new() { AlbedoColor = new Color(0.42f, 0.41f, 0.39f), VertexColorUseAsAlbedo = true, Roughness = 1 };
    readonly List<(Transform3D, Color)> _pebbles = [];
    /// <summary>One more stone laid by hand; they are all drawn together.</summary>
    void Pebbles(int k, Vector3 at, float scale) =>
        _pebbles.Add((new Transform3D(new Basis(Vector3.Up, k * 1.24f).Scaled(Vector3.One * (0.15f + k % 3 * 0.02f) * scale), at), Colors.White * (0.8f + k % 4 * 0.13f)));

    Node3D? _heap, _hoard;

    /// <summary>A cross of stones, and what comes out of the sand when one digs there.</summary>
    void Treasure(Island isle)
    {
        var at = isle.Treasure.G();
        float turn = isle.Turn + 0.6f;
        for (int arm = 0; arm < 4; arm++)
            for (int k = 0; k < 4; k++)
            {
                float a = turn + arm * Mathf.Pi / 2, d = 0.72f + k * 0.34f, x = at.X + Mathf.Cos(a) * d, z = at.Z + Mathf.Sin(a) * d;
                Pebbles(arm * 5 + k, new Vector3(x, isle.HeightAt(x, z) + 0.05f, z), 1.35f);
            }
        _hoard = Placed(at, turn);
        _lid = Props.Chest(_hoard);
        _heap = Placed(at, turn);
        var sand = new StandardMaterial3D { AlbedoTexture = Models.Tex("sand/diff.jpg"), AlbedoColor = isle.Kind == IslandKind.Volcano ? new Color(0.30f, 0.31f, 0.33f) : new Color(1.48f, 1.53f, 1.54f), Roughness = 1, MetallicSpecular = 0.1f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 0.8f };
        var mound = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 20, Rings = 10 };
        for (int k = 0; k < 5; k++)
        {
            float a = 0.9f + k * 0.62f;
            Mats.Part(_heap, mound, sand, new Vector3(Mathf.Cos(a) * 0.85f, -0.03f, -Mathf.Sin(a) * 0.75f), new Vector3(0, k * 50, 0)).Scale = new Vector3(0.48f, 0.17f + k % 2 * 0.06f, 0.40f);
        }
    }

    IEnumerable<int> Finds(Island isle)
    {
        foreach (var f in isle.Finds)
        {
            var n = Placed(f.Position.G(), f.Turn);
            switch (f.Kind)
            {
                case FindKind.Coconut: n.AddChild(Turned(Props.Item(Item.Coconut), new Vector3(0, 0.11f, 0), new Vector3(20, 0, 70), 1)); break;
                case FindKind.Bananas: Models.Add(n, "bananas", 0.75f, new Vector3(0.16f, -0.05f, 0), new Vector3(180, 0, 0)); break;
                case FindKind.Driftwood: Models.Add(n, "dry_branches_medium_01", 1.9f, new Vector3(0, 0.14f, 0)); break;
                case FindKind.Leaves: n.AddChild(Turned(Props.Item(Item.Leaf), new Vector3(0, 0.05f, 0), Vector3.Zero, 1)); break;
                case FindKind.Stones: n.AddChild(Turned(Props.Item(Item.Stone), Vector3.Zero, Vector3.Zero, 1)); break;
                case FindKind.Iron: n.AddChild(Turned(Props.Item(Item.MetalOre), Vector3.Zero, Vector3.Zero, 1.3f)); break;
                case FindKind.Copper: n.AddChild(Turned(Props.Item(Item.CopperOre), Vector3.Zero, Vector3.Zero, 1.3f)); break;
                case FindKind.Clay: n.AddChild(Turned(Props.Item(Item.Clay), Vector3.Zero, Vector3.Zero, 1)); break;
                case FindKind.Seaweed: n.AddChild(Turned(Props.Item(Item.Seaweed), new Vector3(0, 0.02f, 0), Vector3.Zero, 0.8f)); break;
            }
            _finds.Add((f.Id, n));
            yield return 0;
        }
    }
}
