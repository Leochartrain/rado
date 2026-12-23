using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rado.Client;

/// <summary>Meshes and materials of what grows on land, made once and shared by every island.</summary>
public static class Plants
{
    static readonly Dictionary<string, Mesh> Meshes = [];
    static readonly Dictionary<string, ShaderMaterial> Leaves = [];

    static ShaderMaterial Leaf(string key, string? name, Color tint, float sway, float reach = 0, string part = "")
    {
        if (Leaves.TryGetValue(key, out var m)) return m;
        Leaves[key] = m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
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
        return m;
    }

    /// <summary>Metres at which the undergrowth has shrunk away.</summary>
    public const float Reach = 46;
    public static ShaderMaterial PalmLeaves => Leaf("palm", null, new Color(0.105f, 0.190f, 0.035f), 0.045f);
    public static ShaderMaterial Canopy => Leaf("canopy", "pachira_aquatica_01", new Color(1.5f, 1.5f, 1.2f), 0.02f, part: "_leaves");
    public static ShaderMaterial BananaLeaves => Leaf("banana", null, new Color(0.13f, 0.26f, 0.045f), 0.035f);
    public static ShaderMaterial Fern => Leaf("fern", "fern_02", new Color(1.7f, 1.75f, 1.2f), 0.10f, Reach);
    public static ShaderMaterial Calathea => Leaf("calathea", "calathea_orbifolia_01", new Color(1.5f, 1.6f, 1.3f), 0.05f, Reach);
    public static ShaderMaterial Sorrel => Leaf("sorrel", "shrub_sorrel_01", new Color(1.3f, 1.35f, 1.1f), 0.06f, Reach);
    public static ShaderMaterial Arum => Leaf("arum", "anthurium_botany_01", new Color(1.9f, 1.9f, 1.5f), 0.04f, 60);

    static ShaderMaterial? _grass;
    public static ShaderMaterial Grass
    {
        get
        {
            if (_grass != null) return _grass;
            _grass = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/weed.gdshader") };
            _grass.SetShaderParameter("low", new Color(0.24f, 0.30f, 0.10f));
            _grass.SetShaderParameter("high", new Color(0.60f, 0.66f, 0.26f));
            _grass.SetShaderParameter("bend", 0.10f);
            _grass.SetShaderParameter("reach", 48f);
            return _grass;
        }
    }

    /// <summary>The wind, once a frame for all of them.</summary>
    public static void Sway(float time, float gust)
    {
        Grass.SetShaderParameter("time", time);
        foreach (var m in Leaves.Values) { m.SetShaderParameter("time", time); m.SetShaderParameter("gust", gust); }
    }

    /// <summary>One mesh of a Poly Haven set, by the end of its name.</summary>
    public static Mesh Pick(string model, string end)
    {
        string key = model + "/" + end;
        if (Meshes.TryGetValue(key, out var mesh)) return mesh;
        var root = GD.Load<PackedScene>($"res://assets/polyhaven/{model}/{model}.gltf").Instantiate();
        foreach (var m in root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) Meshes[model + "/" + ((string)m.Name)[^end.Length..]] = m.Mesh;
        root.Free();
        return Meshes[key];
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

    static ArrayMesh? _frond, _frondFar, _paddle, _turf;
    public static ArrayMesh Frond => _frond ??= MakeFrond();
    public static ArrayMesh FrondFar => _frondFar ??= MakeFrondFar();
    public static ArrayMesh Paddle => _paddle ??= MakePaddle();
    public static ArrayMesh Turf => _turf ??= MakeTurf();

    /// <summary>The same leaf from afar: fewer, wider leaflets.</summary>
    static ArrayMesh MakeFrondFar()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Rib(float k) => Arch(k, 0.62f, 1.75f);
        const int pairs = 9;
        for (int i = 0; i < pairs; i++)
        {
            float k = 0.19f + 0.80f * i / (pairs - 1), len = 0.29f * Mathf.Pow(Mathf.Sin(Mathf.Clamp(k * 0.97f, 0, 1) * Mathf.Pi * 0.86f + 0.22f), 0.7f);
            var o = Rib(k);
            var fwd = (Rib(Mathf.Min(k + 0.03f, 1.02f)) - o).Normalized();
            foreach (float s in new[] { -1f, 1f })
            {
                var tip = o + (Vector3.Back * s + fwd * (0.45f + k * 0.5f) + Vector3.Down * 0.35f).Normalized() * len;
                Vector3 a = o - fwd * 0.040f, b = o + fwd * 0.040f, c = tip - fwd * 0.012f, d = tip + fwd * 0.012f;
                void V(Vector3 v, float u, float w) { st.SetUV(new Vector2(u, w)); st.AddVertex(v); }
                float e = s * 0.5f + 0.5f, u0 = k * 0.6f, u1 = 0.35f + k * 0.6f;
                V(a, u0, 0.5f); V(b, u0, 0.5f); V(c, u1, e); V(c, u1, e); V(b, u0, 0.5f); V(d, u1, e);
            }
        }
        st.GenerateNormals();
        st.Index();
        return st.Commit();
    }

    /// <summary>A coconut palm leaf: a rib and two combs of hanging leaflets.</summary>
    static ArrayMesh MakeFrond()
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
    static ArrayMesh MakePaddle()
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
    public static StandardMaterial3D Bark => _bark ??= new StandardMaterial3D
    {
        AlbedoTexture = Models.Tex("palm_tree_bark/diff.jpg"), AlbedoColor = new Color(0.80f, 0.72f, 0.62f), NormalEnabled = true, NormalTexture = Models.Tex("palm_tree_bark/nor.jpg"), NormalScale = 1.6f,
        Roughness = 1, Uv1Scale = new Vector3(1, 5, 1),
    };

    /// <summary>A young palm or banana plant for the planter on the raft: about a metre tall.</summary>
    public static Node3D Sapling(bool banana)
    {
        var n = new Node3D();
        Mats.Part(n, Shapes.Tube(banana ? [new(0, 0.15f, 0), new(0.01f, 0.45f, 0), new(0, 0.72f, 0.02f)] : [new(0, 0.15f, 0), new(0.015f, 0.32f, 0), new(0.03f, 0.50f, 0)], banana ? [0.055f, 0.045f, 0.028f] : [0.065f, 0.045f, 0.032f], 10, 3),
            new StandardMaterial3D { AlbedoColor = banana ? new Color(0.36f, 0.40f, 0.16f) : new Color(0.42f, 0.36f, 0.25f), Roughness = 0.9f });
        var mesh = banana ? Paddle : Frond;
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

    /// <summary>A handful of grass, one unit tall. UV.y is the height, as weed.gdshader expects.</summary>
    static ArrayMesh MakeTurf()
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
}
