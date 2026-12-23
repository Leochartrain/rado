using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>The island as seen: ground, palms, jungle, camp, spring. Built once from the sim's description, then only its finds change.</summary>
public partial class IslandView : Node3D
{
    Island? _isle;
    Node3D _root = null!;
    readonly List<(int id, Node3D node)> _finds = [];
    Node3D _lid = null!, _flames = null!;
    OmniLight3D _glow = null!;
    GpuParticles3D _smoke = null!;
    readonly ShaderMaterial _ground = new() { Shader = GD.Load<Shader>("res://shaders/island.gdshader") };
    readonly List<ShaderMaterial> _leaves = [];
    ShaderMaterial _grass = null!;
    static readonly Dictionary<string, Mesh> Meshes = [];

    ShaderMaterial Leaf(string? name, Color tint, float sway, float reach = 0, string part = "")
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
        m.SetShaderParameter("textured", name == null ? 0f : 1f);
        if (name != null)
        {
            m.SetShaderParameter("diff", Models.Tex($"{name}/textures/{name}{part}_diff_1k.jpg"));
            m.SetShaderParameter("nor", Models.Tex($"{name}/textures/{name}{part}_nor_gl_1k.jpg"));
            m.SetShaderParameter("cut", Models.Tex($"{name}/textures/{name}_alpha_1k.png"));
        }
        m.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        m.SetShaderParameter("sway", sway);
        m.SetShaderParameter("reach", reach);
        _leaves.Add(m);
        return m;
    }

    /// <summary>One mesh of a Poly Haven set, by the end of its name.</summary>
    static Mesh Pick(string model, string end)
    {
        string key = model + "/" + end;
        if (Meshes.TryGetValue(key, out var mesh)) return mesh;
        var root = GD.Load<PackedScene>($"res://assets/polyhaven/{model}/{model}.gltf").Instantiate();
        foreach (var m in root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) Meshes[model + "/" + ((string)m.Name)[^end.Length..]] = m.Mesh;
        root.Free();
        return Meshes[key];
    }

    public override void _Ready()
    {
        foreach (var (name, tex) in new[] { ("sand_diff", "sand/diff"), ("sand_nor", "sand/nor"), ("wet_diff", "damp_beach_sand/diff"), ("leaves_diff", "forest_leaves_02/diff"), ("leaves_nor", "forest_leaves_02/nor"),
            ("soil_diff", "forest_ground_04/diff"), ("rock_diff", "cliff_side/diff"), ("rock_nor", "cliff_side/nor") })
            _ground.SetShaderParameter(name, Models.Tex(tex + ".jpg"));
        _ground.SetShaderParameter("noise", Mats.Noise);
        _grass = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/weed.gdshader") };
        _grass.SetShaderParameter("low", new Color(0.24f, 0.30f, 0.10f));
        _grass.SetShaderParameter("high", new Color(0.60f, 0.66f, 0.26f));
        _grass.SetShaderParameter("bend", 0.10f);
        _grass.SetShaderParameter("reach", 48f);
    }

    public void Sync(World w, Vector3 cam, float time)
    {
        if (_isle != w.Island)
        {
            _isle = w.Island;
            _root?.QueueFree();
            _finds.Clear();
            _leaves.Clear();
            AddChild(_root = new Node3D());
            Build(_isle);
        }
        // The Earth is round: far away, only the top shows, and it rises as the raft comes near.
        float far = Mathf.Max(0, new Vector2(cam.X - _isle.Centre.X, cam.Z - _isle.Centre.Y).Length() - 170);
        _root.Position = new Vector3(0, -far * far * 2.8e-5f, 0);
        _root.Visible = far < 730;
        _ground.SetShaderParameter("time", time);
        _grass.SetShaderParameter("time", time);
        // From dusk to dawn, except in the rain.
        float dark = Mathf.SmoothStep(19.2f, 20.2f, w.Hour) + 1 - Mathf.SmoothStep(4.6f, 5.6f, w.Hour);
        _firefly.SetShaderParameter("time", time);
        _firefly.SetShaderParameter("night", dark * (1 - Mathf.Clamp(w.Weather.Look.Rain * 2, 0, 1)));
        _swarm.Visible = dark > 0;
        float gust = w.Weather.Look.Wind;
        foreach (var m in _leaves) { m.SetShaderParameter("time", time); m.SetShaderParameter("gust", gust); }
        foreach (var (id, node) in _finds) node.Visible = _isle.IsThere(id, w.Time) && far < 40;
        if (_isle.Wild)
        {
            int digs = _isle.Digs;
            // The heap grows and the chest shows a little more with each stroke.
            _heap.Visible = digs > 0;
            _heap.Scale = Vector3.One * (0.45f + 0.18f * digs);
            _hoard.Visible = digs > 1;
            _hoard.Position = _hoard.Position with { Y = _isle.Treasure.Y + (digs < Island.DigsNeeded ? -0.26f : -0.08f) };
            _lid.Rotation = new Vector3(Mathf.MoveToward(_lid.Rotation.X, digs == Island.DigsNeeded ? -1.9f : 0, 0.06f), 0, 0);
            return;
        }
        bool lit = _isle.Burning > 0;
        _flames.Visible = _glow.Visible = lit;
        if (lit)
        {
            float low = Mathf.Clamp(_isle.Burning / 60, 0.35f, 1);
            _flames.Scale = Vector3.One * low;
            var smoke = (StandardMaterial3D)((QuadMesh)_smoke.DrawPass1).Material;
            smoke.AlbedoColor = w.IsDaylight ? Colors.White : new Color(0.16f, 0.13f, 0.12f);
            _glow.LightEnergy = low * (w.IsDaylight ? 0.35f : 1) * (7.0f + 0.5f * Mathf.Sin(time * 11) + 0.4f * Mathf.Sin(time * 17.3f));
        }
        _lid.Rotation = new Vector3(Mathf.MoveToward(_lid.Rotation.X, _isle.ChestOpen ? -1.9f : 0, 0.06f), 0, 0);
    }

    void Build(Island i)
    {
        Mats.Part(_root, Ground(i), _ground).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        Palms(i);
        Jungle(i);
        Undergrowth(i);
        if (i.Wild) Treasure(i); else Camp(i);
        Finds(i);
        Fireflies(i);
        var water = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.05f, 0.20f, 0.19f, 0.72f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.04f, MetallicSpecular = 0.7f,
            NormalEnabled = true, NormalTexture = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 1.5f, Noise = new FastNoiseLite { Frequency = 0.02f, Seed = 8 } }, Uv1Scale = new Vector3(3, 3, 1),
        };
        Mats.Part(_root, new PlaneMesh { Size = Vector2.One * 10.6f }, water, i.Spring.G());
    }

    // --- Ground -----------------------------------------------------------------------------------

    static ArrayMesh Ground(Island i)
    {
        // Rings around the centre: half a metre apart on land, wider under the sea.
        List<float> rings = [0];
        while (rings[^1] < Island.Reach - 1) rings.Add(rings[^1] + (rings[^1] < 58 ? 0.55f : 0.55f + (rings[^1] - 58) * 0.06f));
        const int around = 288;
        int n = around + 1;
        var verts = new Vector3[rings.Count * n];
        var normals = new Vector3[verts.Length];
        var colors = new Color[verts.Length];
        var camp = i.Fire;
        for (int r = 0; r < rings.Count; r++)
            for (int a = 0; a <= around; a++)
            {
                float t = a % around * Mathf.Tau / around, x = i.Centre.X + Mathf.Cos(t) * rings[r], z = i.Centre.Y + Mathf.Sin(t) * rings[r], h = i.HeightAt(x, z);
                int k = r * n + a;
                verts[k] = new Vector3(x, h, z);
                const float e = 0.3f;
                normals[k] = new Vector3(i.HeightAt(x - e, z) - i.HeightAt(x + e, z), 2 * e, i.HeightAt(x, z - e) - i.HeightAt(x, z + e)).Normalized();
                float worn = i.Wild ? 0 : 1 - Mathf.SmoothStep(4.0f, 7f, Mathf.Min(new Vector2(x - camp.X, z - camp.Z).Length(), new Vector2(x - i.Hut.X, z - i.Hut.Z).Length() + 0.6f));
                colors[k] = new Color(Mathf.SmoothStep(5f, 14f, i.Inland(x, z)) * (1 - worn), worn, 0);
            }
        var idx = new int[(rings.Count - 1) * around * 6];
        for (int r = 0, k = 0; r < rings.Count - 1; r++)
            for (int a = 0; a < around; a++)
            {
                int p = r * n + a, q = p + 1, s = p + n, u = s + 1;
                foreach (int v in new[] { p, s, q, q, s, u }) idx[k++] = v;
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    // --- Plants -----------------------------------------------------------------------------------

    MultiMeshInstance3D Many(Mesh mesh, Material mat, List<(Transform3D t, Color c)> all, bool shadow)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = all.Count };
        for (int i = 0; i < all.Count; i++) { mm.SetInstanceTransform(i, all[i].t); mm.SetInstanceColor(i, all[i].c); }
        var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        _root.AddChild(node);
        return node;
    }

    /// <summary>A strip along a path, folded in the middle like a real leaf. UV.x along, UV.y across.</summary>
    static void Strip(SurfaceTool st, Vector3[] path, Vector3 side, float[] half, float fold, float u0 = 0, float u1 = 1)
    {
        for (int i = 0; i < path.Length - 1; i++)
        {
            float a = Mathf.Lerp(u0, u1, (float)i / (path.Length - 1)), b = Mathf.Lerp(u0, u1, (i + 1f) / (path.Length - 1));
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 p = path[i], q = path[i + 1], pe = p + side * s * half[i] + Vector3.Down * half[i] * fold, qe = q + side * s * half[i + 1] + Vector3.Down * half[i + 1] * fold;
                void V(Vector3 v, float u, float w) { st.SetUV(new Vector2(u, w)); st.AddVertex(v); }
                float e = s * 0.5f + 0.5f;
                if (s > 0) { V(p, a, 0.5f); V(q, b, 0.5f); V(pe, a, e); V(pe, a, e); V(q, b, 0.5f); V(qe, b, e); }
                else { V(p, a, 0.5f); V(pe, a, e); V(q, b, 0.5f); V(q, b, 0.5f); V(pe, a, e); V(qe, b, e); }
            }
        }
    }

    /// <summary>Path of a leaf that rises, then bends under its weight. One unit long, toward +X.</summary>
    static Vector3 Arch(float k, float from, float bend)
    {
        var p = Vector3.Zero;
        const int n = 16;
        for (int i = 0; i < n; i++) { float t = (i + 0.5f) / n * k, a = from - bend * t; p += new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * k / n; }
        return p;
    }

    /// <summary>A coconut palm leaf: a rib and two combs of hanging leaflets.</summary>
    static ArrayMesh Frond()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Rib(float k) => Arch(k, 0.62f, 1.75f);
        Strip(st, [.. Enumerable.Range(0, 9).Select(i => Rib(i / 8f))], Vector3.Back, [.. Enumerable.Range(0, 9).Select(i => 0.013f - i * 0.0012f)], 0.5f, 0, 0.55f);
        const int pairs = 30;
        for (int i = 0; i < pairs; i++)
        {
            float k = 0.17f + 0.83f * i / (pairs - 1), len = 0.27f * Mathf.Pow(Mathf.Sin(Mathf.Clamp(k * 0.97f, 0, 1) * Mathf.Pi * 0.86f + 0.22f), 0.7f) * (0.92f + i * 7 % 5 * 0.04f);
            var o = Rib(k);
            var fwd = (Rib(Mathf.Min(k + 0.03f, 1.02f)) - o).Normalized();
            var up = new Vector3(-fwd.Y, fwd.X, 0);
            foreach (float s in new[] { -1f, 1f })
            {
                var dir = (Vector3.Back * s + fwd * (0.45f + k * 0.5f) + up * 0.10f).Normalized();
                var mid = o + dir * len * 0.55f;
                Strip(st, [o, mid, mid + (dir + Vector3.Down * (0.5f + i * 5 % 3 * 0.25f)).Normalized() * len * 0.5f], fwd, [0.007f, 0.013f, 0.001f], 0.35f, k * 0.6f, 0.35f + k * 0.6f);
            }
        }
        st.GenerateNormals();
        st.Index();
        return st.Commit();
    }

    /// <summary>A banana leaf: broad, torn by the wind.</summary>
    static ArrayMesh Paddle()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int n = 22;
        var path = Enumerable.Range(0, n + 1).Select(i => Arch((float)i / n, 1.05f, 1.75f)).ToArray();
        var half = Enumerable.Range(0, n + 1).Select(i =>
        {
            float k = (float)i / n;
            return k < 0.14f ? 0.010f : 0.135f * Mathf.Pow(Mathf.Sin((k - 0.12f) / 0.88f * Mathf.Pi * 0.97f + 0.05f), 0.55f) * (i % 5 == 3 ? 0.62f : 1);
        }).ToArray();
        Strip(st, path, Vector3.Back, half, 0.30f);
        st.GenerateNormals();
        st.Index();
        return st.Commit();
    }

    static StandardMaterial3D? _bark;
    static StandardMaterial3D Bark => _bark ??= new StandardMaterial3D
    {
        AlbedoTexture = Models.Tex("palm_tree_bark/diff.jpg"), AlbedoColor = new Color(0.80f, 0.72f, 0.62f), NormalEnabled = true, NormalTexture = Models.Tex("palm_tree_bark/nor.jpg"), NormalScale = 1.6f,
        Roughness = 1, Uv1Scale = new Vector3(1, 5, 1),
    };

    void Palms(Island isle)
    {
        var trunks = new SurfaceTool();
        List<(Transform3D, Color)> fronds = [], nuts = [];
        var rng = new Random(isle.Seed + 3);
        float U() => (float)rng.NextDouble();
        foreach (var p in isle.Palms)
        {
            Vector3 foot = p.Foot.G(), top = p.Crown.G();
            Vector3 At(float k) => p.TrunkAt(k).G();
            trunks.AppendFrom(Shapes.Tube([foot + Vector3.Down * 0.3f, foot + Vector3.Up * 0.15f, At(0.12f), At(0.4f), At(0.7f), At(1)], [0.25f, 0.23f, 0.155f, 0.13f, 0.115f, 0.105f], 9, 3), 0, Transform3D.Identity);
            int count = 15 + rng.Next(4);
            float size = 2.7f + U() * 0.7f;
            for (int f = 0; f < count; f++)
            {
                // Young leaves stand, old ones hang, and the last are dry.
                float age = (f + U() * 0.6f) / count, turn = p.Turn + f * 2.4f, lift = Mathf.Lerp(0.55f, -1.05f, age * age * 0.35f + age * 0.65f);
                bool dry = f >= count - 2;
                var b = new Basis(Vector3.Up, turn) * new Basis(Vector3.Back, lift) * new Basis(Vector3.Right, (U() - 0.5f) * 0.5f);
                fronds.Add((new Transform3D(b.Scaled(Vector3.One * size * (dry ? 0.8f : 0.85f + U() * 0.25f)), top + Vector3.Up * 0.05f),
                    dry ? new Color(1.9f, 1.10f, 0.95f) : Colors.White * (0.8f + U() * 0.4f)));
            }
            if (p.Kind != 2)
                for (int c = 0; c < 6; c++)
                {
                    float a = c * 1.05f + p.Turn;
                    nuts.Add((new Transform3D(new Basis(Vector3.Up, a).Scaled(new Vector3(0.115f, 0.14f, 0.115f)), top + new Vector3(Mathf.Cos(a) * 0.19f, -0.17f - c % 2 * 0.10f, Mathf.Sin(a) * 0.19f)), c % 3 == 0 ? new Color(1.3f, 0.9f, 0.5f) : Colors.White));
                }
        }
        trunks.GenerateTangents();
        Mats.Part(_root, trunks.Commit(), Bark);
        Many(Frond(), Leaf(null, new Color(0.105f, 0.190f, 0.035f), 0.045f), fronds, true);
        Many(Shapes.Lump(6, 0.10f, Vector3.One, 10), new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.30f, 0.09f), VertexColorUseAsAlbedo = true, Roughness = 0.6f }, nuts, true);
    }

    /// <summary>A young palm or banana plant for the planter on the raft: about a metre tall.</summary>
    public static Node3D Sapling(bool banana)
    {
        var n = new Node3D();
        Mats.Part(n, Shapes.Tube(banana ? [new(0, 0.15f, 0), new(0.01f, 0.45f, 0), new(0, 0.72f, 0.02f)] : [new(0, 0.15f, 0), new(0.015f, 0.32f, 0), new(0.03f, 0.50f, 0)], banana ? [0.055f, 0.045f, 0.028f] : [0.065f, 0.045f, 0.032f], 10, 3),
            new StandardMaterial3D { AlbedoColor = banana ? new Color(0.36f, 0.40f, 0.16f) : new Color(0.42f, 0.36f, 0.25f), Roughness = 0.9f });
        var mesh = banana ? Paddle() : Frond();
        var leaf = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
        leaf.SetShaderParameter("textured", 0f);
        leaf.SetShaderParameter("sway", 0f);
        leaf.SetShaderParameter("tint", banana ? new Vector3(0.13f, 0.26f, 0.045f) : new Vector3(0.105f, 0.190f, 0.035f));
        for (int k = 0; k < 7; k++)
        {
            var part = Mats.Part(n, mesh, leaf, new Vector3(banana ? 0 : 0.03f, (banana ? 0.70f : 0.48f) - k * 0.008f, 0));
            part.Basis = (new Basis(Vector3.Up, k * 2.4f) * new Basis(Vector3.Back, 0.55f - k * 0.10f)).Scaled(Vector3.One * (banana ? 0.72f : 0.36f));
        }
        return n;
    }

    readonly ShaderMaterial _firefly = new() { Shader = GD.Load<Shader>("res://shaders/firefly.gdshader") };
    MultiMeshInstance3D _swarm = null!;

    void Fireflies(Island isle)
    {
        var rng = new Random(isle.Seed + 9);
        float U() => (float)rng.NextDouble();
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = new QuadMesh { Material = _firefly }, InstanceCount = 340 };
        for (int k = 0; k < many.InstanceCount; k++)
        {
            // Gathered around the trees, and over the spring.
            var by = k % 5 == 0 ? isle.Spring : isle.Trees[rng.Next(isle.Trees.Count)].Foot;
            float a = U() * Mathf.Tau, d = 0.8f + U() * 4.5f, x = by.X + Mathf.Cos(a) * d, z = by.Z + Mathf.Sin(a) * d;
            many.SetInstanceTransform(k, new Transform3D(Basis.Identity, new Vector3(x, Mathf.Max(isle.HeightAt(x, z), k % 5 == 0 ? Island.SpringLevel : -9) + 0.4f + U() * 1.8f, z)));
            many.SetInstanceCustomData(k, new Color(U(), U(), U(), 0));
        }
        _root.AddChild(_swarm = new MultiMeshInstance3D { Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    void Jungle(Island isle)
    {
        var canopy = Leaf("pachira_aquatica_01", new Color(1.5f, 1.5f, 1.2f), 0.02f, part: "_leaves");
        foreach (var t in isle.Trees)
        {
            var (end, tall) = (t.Kind % 3) switch { 0 => ("d", 1.89f), 1 => ("c", 1.15f), _ => ("b", 0.73f) };
            var node = new Node3D { Position = t.Foot.G() - Vector3.Up * 0.06f, Rotation = new Vector3(0, t.Turn, 0), Scale = Vector3.One * t.Size / tall };
            _root.AddChild(node);
            node.AddChild(new MeshInstance3D { Mesh = Pick("pachira_aquatica_01", "bark_" + end) });
            node.AddChild(new MeshInstance3D { Mesh = Pick("pachira_aquatica_01", "leaves_" + end), MaterialOverride = canopy });
        }
        var stem = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.36f, 0.16f), Roughness = 0.8f, NormalEnabled = true, NormalTexture = Models.Tex("palm_tree_bark/nor.jpg"), Uv1Scale = new Vector3(1, 2, 1) };
        List<(Transform3D, Color)> blades = [];
        foreach (var b in isle.Bananas)
        {
            var foot = b.Foot.G();
            Mats.Part(_root, Shapes.Tube([new(0, -0.2f, 0), new(0.02f, 0.8f * b.Size, 0), new(0, 1.7f * b.Size, 0.03f)], [0.12f, 0.10f, 0.065f], 10, 3), stem, foot);
            for (int k = 0; k < 9; k++)
                blades.Add((new Transform3D((new Basis(Vector3.Up, b.Turn + k * 2.4f) * new Basis(Vector3.Back, 0.25f - k * 0.085f)).Scaled(Vector3.One * b.Size * (1.9f - k % 3 * 0.2f)), foot + Vector3.Up * (1.72f - k * 0.02f) * b.Size), Colors.White * (0.85f + k % 4 * 0.1f)));
        }
        Many(Paddle(), Leaf(null, new Color(0.13f, 0.26f, 0.045f), 0.035f), blades, true);
        var rock = SeabedView.Stone("cliff_side", 0.30f, 0.10f, 1.1f);
        rock.SetShaderParameter("grey", 0.8f);
        Mesh[] shapes = [Shapes.Rock(3), Shapes.Rock(8), Shapes.Rock(21)];
        // Sunk to the lowest ground around it: nothing hangs over a slope.
        float Low(Growth r) => Enumerable.Range(0, 8).Min(k => isle.HeightAt(r.Foot.X + Mathf.Cos(k * 0.785f) * r.Size * 0.7f, r.Foot.Z + Mathf.Sin(k * 0.785f) * r.Size * 0.7f));
        foreach (var r in isle.Boulders)
            Mats.Part(_root, shapes[r.Kind % 3], rock, r.Foot.G() with { Y = Low(r) + r.Size * 0.38f }, new Vector3(0, Mathf.RadToDeg(r.Turn), 0)).Scale = new Vector3(1, 0.85f, 1) * r.Size;
    }

    /// <summary>A handful of grass, one unit tall. UV.y is the height, as weed.gdshader expects.</summary>
    static ArrayMesh Turf()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int b = 0; b < 26; b++)
        {
            float a = b * 2.4f, r = 0.06f * Mathf.Sqrt(b), tall = 0.45f + b * 37 % 11 * 0.05f, lean = 0.12f + b * 17 % 7 * 0.05f;
            Vector3 root = new(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), side = new Vector3(-Mathf.Sin(a * 1.7f), 0, Mathf.Cos(a * 1.7f)) * 0.022f, over = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * lean;
            Vector3 mid = root + over * 0.35f + Vector3.Up * tall * 0.6f, tip = root + over + Vector3.Up * tall;
            void V(Vector3 v, float u) { st.SetUV(new Vector2(u, Mathf.Clamp(v.Y, 0, 1))); st.AddVertex(v); }
            V(root - side, 0); V(root + side, 1); V(mid - side * 0.8f, 0);
            V(mid - side * 0.8f, 0); V(root + side, 1); V(mid + side * 0.8f, 1);
            V(mid - side * 0.8f, 0); V(mid + side * 0.8f, 1); V(tip, 0.5f);
        }
        st.GenerateNormals();
        st.Index();
        return st.Commit();
    }

    void Undergrowth(Island isle)
    {
        const float cell = 13, reach = 46;
        var rng = new Random(isle.Seed + 11);
        float U() => (float)rng.NextDouble();
        ShaderMaterial fern = Leaf("fern_02", new Color(1.7f, 1.75f, 1.2f), 0.10f, reach), calathea = Leaf("calathea_orbifolia_01", new Color(1.5f, 1.6f, 1.3f), 0.05f, reach), sorrel = Leaf("shrub_sorrel_01", new Color(1.3f, 1.35f, 1.1f), 0.06f, reach);
        var plants = new (Mesh mesh, ShaderMaterial mat, float small, float big)[]
        {
            (Pick("fern_02", "_b"), fern, 1.3f, 2.3f), (Pick("fern_02", "_c"), fern, 1.3f, 2.2f), (Pick("fern_02", "_a"), fern, 1.2f, 2.2f), (Pick("fern_02", "_d"), fern, 1.2f, 2.2f),
            (Pick("calathea_orbifolia_01", "_b"), calathea, 1.6f, 2.9f), (Pick("calathea_orbifolia_01", "_e"), calathea, 2.2f, 4.0f), (Pick("shrub_sorrel_01", "_d"), sorrel, 5f, 8f),
        };
        Dictionary<(int, int, int), List<(Transform3D, Color)>> cells = [];
        void Put(int kind, Vector2 p, float size, Color c)
        {
            var key = ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), kind);
            if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
            float h = isle.HeightAt(p.X, p.Y), e = 0.4f;
            var n = new Vector3(isle.HeightAt(p.X - e, p.Y) - isle.HeightAt(p.X + e, p.Y), 2 * e, isle.HeightAt(p.X, p.Y - e) - isle.HeightAt(p.X, p.Y + e)).Normalized();
            var lean = new Basis(new Quaternion(Vector3.Up, n.Lerp(Vector3.Up, 0.4f).Normalized()));
            list.Add((new Transform3D((lean * new Basis(Vector3.Up, U() * Mathf.Tau)).Scaled(Vector3.One * size), new Vector3(p.X, h - 0.02f, p.Y)), c));
        }
        bool Clear(Vector2 p, float camp) => (isle.Wild || new Vector2(p.X - isle.Fire.X, p.Y - isle.Fire.Z).Length() > camp && new Vector2(p.X - isle.Hut.X, p.Y - isle.Hut.Z).Length() > 4.2f)
            && new Vector2(p.X - isle.Spring.X, p.Y - isle.Spring.Z).Length() > 4.5f && isle.Collide(p.S(), 0.15f) == p.S();
        const int grass = 7;
        for (int i = 0; i < 9000; i++)
        {
            float a = U() * Mathf.Tau, d = Mathf.Sqrt(U()) * 54;
            var p = new Vector2(isle.Centre.X + Mathf.Cos(a) * d, isle.Centre.Y + Mathf.Sin(a) * d);
            float inland = isle.Inland(p.X, p.Y);
            if (inland < 3.5f || !Clear(p, 5)) continue;
            // Patches: here ferns, there broad leaves, elsewhere a glade of grass.
            float patch = Mathf.Sin(p.X * 0.19f + 2 * Mathf.Sin(p.Y * 0.08f)) * Mathf.Sin(p.Y * 0.17f + 1.1f), thick = Mathf.SmoothStep(7f, 15f, inland);
            if (i % 3 == 0)
            {
                if (U() > 0.25f + 0.75f * thick || U() < patch * 0.8f) continue;
                int kind = inland < 11 && U() < 0.5f ? 6 : patch < -0.25f ? 4 + rng.Next(2) : U() < 0.10f ? 6 : rng.Next(4);
                var m = plants[kind];
                Put(kind, p, Mathf.Lerp(m.small, m.big, U()), Colors.White * (0.75f + U() * 0.5f));
            }
            else if (U() < 0.20f + 0.75f * thick) Put(grass, p, (0.18f + U() * 0.32f) * (0.6f + 0.4f * thick), Colors.White * (0.7f + U() * 0.6f));
        }
        var tuft = Turf();
        foreach (var ((_, _, kind), list) in cells)
        {
            var node = kind == grass ? Many(tuft, _grass, list, false) : Many(plants[kind].mesh, plants[kind].mat, list, false);
            node.VisibilityRangeEnd = reach + cell;
        }
        // Big leaves at the foot of the trees.
        var arum = Leaf("anthurium_botany_01", new Color(1.9f, 1.9f, 1.5f), 0.04f, 60);
        foreach (var t in isle.Trees.Concat(isle.Boulders))
        {
            float a = U() * Mathf.Tau, d = 0.7f + t.Size * 0.2f + (t.Size < 2.5f ? t.Size * 0.8f : 0);
            var p = new Vector2(t.Foot.X + Mathf.Cos(a) * d, t.Foot.Z + Mathf.Sin(a) * d);
            if (isle.Inland(p.X, p.Y) < 8 || !Clear(p, 5)) continue;
            var node = Mats.Part(_root, Pick("anthurium_botany_01", U() < 0.5f ? "_b" : "_c"), arum, new Vector3(p.X, isle.HeightAt(p.X, p.Y) - 0.02f, p.Y), new Vector3(0, U() * 360, 0));
            node.Scale = Vector3.One * (1.7f + U() * 0.9f);
            node.VisibilityRangeEnd = 62;
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        // Shells and small stones along the tide line.
        var shell = GD.Load<PackedScene>("res://assets/polyhaven/lambis_shell/lambis_shell.gltf");
        for (int i = 0; i < 14; i++)
        {
            float a = U() * Mathf.Tau, d = 60;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float want = 0.8f + U() * 2.5f;
            while (d > 20 && isle.Inland(isle.Centre.X + dir.X * d, isle.Centre.Y + dir.Y * d) < want) d -= 0.2f;
            float x = isle.Centre.X + dir.X * d, z = isle.Centre.Y + dir.Y * d;
            var s = shell.Instantiate<Node3D>();
            s.Transform = new Transform3D(new Basis(Vector3.Up, U() * 6).Scaled(Vector3.One * (1.2f + U())), new Vector3(x, isle.HeightAt(x, z) - 0.01f, z));
            _root.AddChild(s);
        }
    }

    // --- What people left -------------------------------------------------------------------------

    static StandardMaterial3D Tiled(string tex, Color c, float scale, float bump = 1.2f) => new()
    {
        AlbedoTexture = Models.Tex(tex + "/diff.jpg"), AlbedoColor = c, NormalEnabled = true, NormalTexture = Models.Tex(tex + "/nor.jpg"), NormalScale = bump, Roughness = 1, Uv1Scale = new Vector3(scale, scale, 1),
    };

    void Camp(Island isle)
    {
        var hut = new Node3D { Position = isle.Hut.G(), Rotation = new Vector3(0, -isle.HutTurn, 0) };
        _root.AddChild(hut);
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
        for (int k = 0; k < 10; k++) { float a = k * 0.628f; fire.AddChild(Turned(Stone(k), new Vector3(Mathf.Cos(a) * 0.62f, 0.05f, Mathf.Sin(a) * 0.62f), new Vector3(0, k * 50, 0), 1)); }
        var char_ = Mats.Std(new Color(0.035f, 0.03f, 0.03f), 1);
        for (int k = 0; k < 5; k++) Mats.Part(fire, Mats.Cyl(0.055f, 0.8f, 8), char_, new Vector3(0, 0.12f, 0), new Vector3(74, k * 72, 0));
        Mats.Part(fire, Mats.Cyl(0.5f, 0.03f, 18), char_, new Vector3(0, 0.0f, 0));
        foreach (float s in new[] { -1f, 1f }) Mats.Part(fire, Mats.Cyl(0.025f, 1.1f, 7), pole, new Vector3(s * 0.85f, 0.45f, 0), new Vector3(0, 0, s * 5));
        Mats.Part(fire, Mats.Cyl(0.018f, 1.9f, 7), pole, new Vector3(0, 0.97f, 0), new Vector3(0, 0, 90));
        Models.Add(fire, "brass_pot_01", 0.34f, new Vector3(0.05f, 0.68f, 0));
        Mats.Part(fire, Shapes.Tube([new(-1.0f, 0.16f, 1.5f), new(0, 0.19f, 1.62f), new(1.1f, 0.15f, 1.5f)], [0.19f, 0.20f, 0.16f], 10, 3), Bark);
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
        _root.AddChild(flag);
        // And three letters of stone on the beach.
        string[] rows = ["###.###.###", "#...#.#.#..", "###.#.#.###", "..#.#.#...#", "###.###.###"];
        for (int r = 0; r < 5; r++)
            for (int c = 0; c < 11; c++)
            {
                if (rows[r][c] != '#') continue;
                var at = isle.ToWorld(new System.Numerics.Vector2(30.0f - r * 0.75f, -16.0f + c * 0.62f));
                var s = Stone(r * 7 + c);
                s.Position = new Vector3(at.X, isle.HeightAt(at.X, at.Y) + 0.05f, at.Y);
                s.Scale = Vector3.One * 1.6f;
                _root.AddChild(s);
            }
    }

    Node3D Placed(Vector3 at, float turn) { var n = new Node3D { Position = at, Rotation = new Vector3(0, turn, 0) }; _root.AddChild(n); return n; }
    static Node3D Turned(Node3D n, Vector3 pos, Vector3 deg, float scale) { (n.Position, n.RotationDegrees, n.Scale) = (pos, deg, Vector3.One * scale); return n; }
    static readonly Mesh Pebble = Shapes.Lump(4, 0.75f, new Vector3(1, 0.7f, 0.85f), 12);
    static Node3D Stone(int k)
    {
        var n = new Node3D();
        Mats.Part(n, Pebble, Mats.Std(new Color(0.42f, 0.41f, 0.39f) * (0.8f + k % 4 * 0.13f), 1), default, new Vector3(0, k * 71, 0)).Scale = Vector3.One * (0.15f + k % 3 * 0.02f);
        return n;
    }

    Node3D _heap = null!, _hoard = null!;

    /// <summary>A cross of stones, and what comes out of the sand when one digs there.</summary>
    void Treasure(Island isle)
    {
        var at = isle.Treasure.G();
        float turn = isle.Turn + 0.6f;
        for (int arm = 0; arm < 4; arm++)
            for (int k = 0; k < 4; k++)
            {
                float a = turn + arm * Mathf.Pi / 2, d = 0.72f + k * 0.34f, x = at.X + Mathf.Cos(a) * d, z = at.Z + Mathf.Sin(a) * d;
                var s = Stone(arm * 5 + k);
                s.Position = new Vector3(x, isle.HeightAt(x, z) + 0.05f, z);
                s.Scale = Vector3.One * 1.35f;
                _root.AddChild(s);
            }
        _hoard = Placed(at, turn);
        _lid = Props.Chest(_hoard);
        _heap = Placed(at, turn);
        var sand = new StandardMaterial3D { AlbedoTexture = Models.Tex("sand/diff.jpg"), AlbedoColor = new Color(1.48f, 1.53f, 1.54f), Roughness = 1, MetallicSpecular = 0.1f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 0.8f };
        var mound = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 20, Rings = 10 };
        for (int k = 0; k < 5; k++)
        {
            float a = 0.9f + k * 0.62f;
            Mats.Part(_heap, mound, sand, new Vector3(Mathf.Cos(a) * 0.85f, -0.03f, -Mathf.Sin(a) * 0.75f), new Vector3(0, k * 50, 0)).Scale = new Vector3(0.48f, 0.17f + k % 2 * 0.06f, 0.40f);
        }
    }

    void Finds(Island isle)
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
        }
    }
}
