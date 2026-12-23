using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rado.Client;

/// <summary>A mesh being put together in plain memory: can be filled away from the main thread, unlike SurfaceTool.</summary>
public sealed class MeshData
{
    public readonly List<Vector3> V = [], N = [];
    public readonly List<Color> C = [];
    public readonly List<Vector2> U = [];
    public readonly List<float> T = [];
    public readonly List<int> I = [];

    public void Quad(int a, int b, int c, int d) => I.AddRange([a, b, c, b, d, c]);

    public ArrayMesh Commit()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = V.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = N.ToArray();
        if (C.Count > 0) arrays[(int)Mesh.ArrayType.Color] = C.ToArray();
        if (U.Count > 0) arrays[(int)Mesh.ArrayType.TexUV] = U.ToArray();
        if (T.Count > 0) arrays[(int)Mesh.ArrayType.Tangent] = T.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = I.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>A tube along these rings, with texture coordinates and tangents when lit closely, or a flat colour for the far view.</summary>
    public void Tube(IReadOnlyList<(Vector3 p, float r)> path, int sides, Color? flat = null)
    {
        int first = V.Count;
        var side = Vector3.Right;
        for (int i = 0; i < path.Count; i++)
        {
            var dir = (path[Math.Min(i + 1, path.Count - 1)].p - path[Math.Max(i - 1, 0)].p).Normalized();
            side = (side - dir * side.Dot(dir)).Normalized();
            var up = side.Cross(dir);
            for (int j = 0; j <= sides; j++)
            {
                float a = Mathf.Tau * j / sides;
                var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                V.Add(path[i].p + n * path[i].r);
                N.Add(n);
                if (flat is { } c) { C.Add(c); continue; }
                U.Add(new Vector2((float)j / sides, (float)i / (path.Count - 1)));
                var t = up * Mathf.Cos(a) - side * Mathf.Sin(a);
                T.AddRange([t.X, t.Y, t.Z, 1]);
            }
        }
        for (int i = 0; i < path.Count - 1; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = first + i * (sides + 1) + j;
                Quad(a, a + 1, a + sides + 1, a + sides + 2);
            }
    }

    /// <summary>An uneven ball of a few faces: a tree or a rock seen from far away.</summary>
    public void Ball(Vector3 at, Vector3 size, Color c, int seed, int around = 6, int rings = 4)
    {
        int first = V.Count;
        for (int r = 0; r <= rings; r++)
            for (int j = 0; j < around; j++)
            {
                float lat = Mathf.Pi * r / rings, a = Mathf.Tau * (j + r % 2 * 0.5f) / around, bump = 0.85f + 0.3f * Mathf.PosMod(Mathf.Sin(seed * 12.9f + r * 4.1f + j * 7.7f) * 43.7f, 1);
                var n = new Vector3(Mathf.Sin(lat) * Mathf.Cos(a), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(a));
                V.Add(at + n * size * bump);
                N.Add(n);
                C.Add(c * (0.65f + 0.35f * n.Y + 0.2f * bump));
            }
        for (int r = 0; r < rings; r++)
            for (int j = 0; j < around; j++)
            {
                int a = first + r * around + j, b = first + r * around + (j + 1) % around;
                Quad(a, b, a + around, b + around);
            }
    }

    /// <summary>Place and tint of many copies, in the layout the engine reads.</summary>
    public static float[] Buffer(IReadOnlyList<(Transform3D t, Color c)> all)
    {
        var f = new float[all.Count * 16];
        for (int i = 0, k = 0; i < all.Count; i++)
        {
            var (b, o, c) = (all[i].t.Basis, all[i].t.Origin, all[i].c);
            f[k++] = b.X.X; f[k++] = b.Y.X; f[k++] = b.Z.X; f[k++] = o.X;
            f[k++] = b.X.Y; f[k++] = b.Y.Y; f[k++] = b.Z.Y; f[k++] = o.Y;
            f[k++] = b.X.Z; f[k++] = b.Y.Z; f[k++] = b.Z.Z; f[k++] = o.Z;
            f[k++] = c.R; f[k++] = c.G; f[k++] = c.B; f[k++] = c.A;
        }
        return f;
    }
}
