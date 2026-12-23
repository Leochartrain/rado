using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rado.Client;

/// <summary>
/// Many small fixed parts drawn as few meshes: one per material, and the three tints of planks in a single one.
/// Built once for all things made of the same parts, which are then drawn together.
/// </summary>
public static class Weld
{
    sealed class Source { public Vector3[] V = [], N = []; public Vector2[] U = []; public Color[] C = []; public float[] T = []; public int[] I = []; }
    static readonly Dictionary<(Mesh, int), Source> Sources = [];
    static readonly Dictionary<string, ArrayMesh> Welded = [];

    static StandardMaterial3D? _planks, _old;
    /// <summary>The planks, their tint in the corners.</summary>
    static StandardMaterial3D Planks(ref StandardMaterial3D? m, float bump)
    {
        if (m != null) return m;
        m = (StandardMaterial3D)Models.Deck[0].Duplicate();
        (m.AlbedoColor, m.VertexColorUseAsAlbedo, m.VertexColorIsSrgb, m.NormalScale) = (Colors.White, true, true, bump);
        return m;
    }

    /// <summary>Greyed by the sun, green where it stays wet.</summary>
    static readonly Color[] Weathered = [new(0.94f, 0.96f, 0.90f), new(0.78f, 0.82f, 0.74f), new(0.98f, 0.94f, 0.82f)];

    /// <summary>
    /// Everything fixed under this node. What has a name of its own moves, or comes and goes: welded apart. What is not a plain part
    /// (imported model, light, lettering, cloth) is left as it is. old: planks that have been at sea for years.
    /// </summary>
    public static T Fuse<T>(T root, bool old = false) where T : Node3D
    {
        var groups = new Dictionary<(Material mat, bool shadow), List<(MeshInstance3D part, Transform3D at, Color? tint)>>();
        Gather(root, Transform3D.Identity);
        foreach (var ((mat, shadow), parts) in groups)
        {
            if (parts.Count < 2 && !parts.Any(p => p.tint != null)) continue;
            root.AddChild(new MeshInstance3D
            {
                Mesh = Together(parts), MaterialOverride = mat,
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            });
            foreach (var (part, _, _) in parts) if (part.GetChildCount() > 0) part.Mesh = null; else part.Free();
        }
        return root;

        void Gather(Node n, Transform3D t)
        {
            foreach (var c in n.GetChildren())
            {
                if (c is not Node3D c3 || !c3.Visible) continue;
                if (!c.Name.ToString().StartsWith('@')) { Fuse(c3, old); continue; }
                var at = t * c3.Transform;
                if (c3 is MeshInstance3D { Mesh: { } mesh, MaterialOverride: StandardMaterial3D mat } part && mesh.ResourcePath == "" && part.VisibilityRangeEnd == 0)
                {
                    int k = Array.IndexOf(Models.Deck, mat);
                    Color? tint = k < 0 ? null : old ? Weathered[k] : Models.Deck[k].AlbedoColor;
                    var key = (k < 0 ? mat : old ? Planks(ref _old, 1.6f) : Planks(ref _planks, 1.2f), part.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off);
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = [];
                    list.Add((part, at, tint));
                }
                Gather(c3, at);
            }
        }
    }

    static ArrayMesh Together(List<(MeshInstance3D part, Transform3D at, Color? tint)> parts)
    {
        // The same parts at the same places: the same mesh.
        string key = string.Join("|", parts.Select(p => $"{Name(p.part.Mesh)} {p.at} {p.tint}"));
        if (Welded.TryGetValue(key, out var had)) return had;
        var all = parts.SelectMany(p => Enumerable.Range(0, p.part.Mesh.GetSurfaceCount()).Select(s => (from: Read(p.part.Mesh, s), p.at, p.tint))).ToList();
        bool colored = all.Any(p => p.tint != null || p.from.C.Length > 0), mapped = all.Any(p => p.from.U.Length > 0), bent = all.Any(p => p.from.T.Length > 0);
        var m = new MeshData();
        foreach (var (from, at, tint) in all)
        {
            int first = m.V.Count;
            var turn = at.Basis.Inverse().Transposed(); // normals stay true even on squashed parts
            foreach (var v in from.V) m.V.Add(at * v);
            foreach (var n in from.N) m.N.Add((turn * n).Normalized());
            if (mapped) m.U.AddRange(from.U.Length > 0 ? from.U : new Vector2[from.V.Length]);
            if (colored) m.C.AddRange(from.C.Length > 0 && tint == null ? from.C : Enumerable.Repeat(tint ?? Colors.White, from.V.Length));
            if (bent)
                for (int i = 0; i < from.V.Length; i++)
                {
                    var g = from.T.Length > 0 ? (at.Basis * new Vector3(from.T[i * 4], from.T[i * 4 + 1], from.T[i * 4 + 2])).Normalized() : Vector3.Right;
                    m.T.AddRange([g.X, g.Y, g.Z, from.T.Length > 0 ? from.T[i * 4 + 3] : 1]);
                }
            bool mirrored = at.Basis.Determinant() < 0;
            for (int i = 0; i + 2 < from.I.Length; i += 3) m.I.AddRange(mirrored ? [first + from.I[i], first + from.I[i + 2], first + from.I[i + 1]] : [first + from.I[i], first + from.I[i + 1], first + from.I[i + 2]]);
        }
        return Welded[key] = m.Commit();
    }

    /// <summary>Parts made anew each time are recognised by their size.</summary>
    static string Name(Mesh m) => m is ArrayMesh a ? $"{a.GetAabb()} {a.SurfaceGetArrayLen(0)}" : m.GetInstanceId().ToString();

    static Source Read(Mesh mesh, int surface)
    {
        if (Sources.TryGetValue((mesh, surface), out var had)) return had;
        var a = mesh.SurfaceGetArrays(surface);
        var s = new Source
        {
            V = a[(int)Mesh.ArrayType.Vertex].AsVector3Array(), N = a[(int)Mesh.ArrayType.Normal].AsVector3Array(),
            U = a[(int)Mesh.ArrayType.TexUV].AsVector2Array() ?? [], C = a[(int)Mesh.ArrayType.Color].AsColorArray() ?? [], T = a[(int)Mesh.ArrayType.Tangent].AsFloat32Array() ?? [], I = a[(int)Mesh.ArrayType.Index].AsInt32Array() ?? [],
        };
        if (s.I.Length == 0) s.I = [.. Enumerable.Range(0, s.V.Length)];
        // Only the shared shapes are worth keeping at hand.
        if (mesh is PrimitiveMesh) Sources[(mesh, surface)] = s;
        return s;
    }
}
