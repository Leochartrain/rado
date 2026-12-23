using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>A length of hull: the ship's own X axis from From to To (bow toward +X).</summary>
public readonly record struct HullPart(Vector3 Position, Quaternion Rotation, float From, float To, bool Masts)
{
    public Vector3 ToWorld(Vector3 l) => Position + Vector3.Transform(l, Rotation);
    public Vector3 ToLocal(Vector3 w) => Vector3.Transform(w - Position, Quaternion.Inverse(Rotation));
}

/// <summary>Standing: broken in two, its mainmast pierces the surface. Otherwise the whole ship lies on its side.</summary>
public sealed record Wreck(long Id, Vector3 Position, bool Standing, IReadOnlyList<HullPart> Parts, IReadOnlyList<Vector3> Caches)
{
    /// <summary>Where the mainmast crosses the surface.</summary>
    public Vector2? Mast { get; init; }
}

/// <summary>One wreck in most squares of the sea, computed from the place itself. The first one lies near the start.</summary>
public sealed class Wrecks(int salt)
{
    public const float Cell = 150f, Break = 1f, MastX = -1f;
    const float HalfHeight = 2.0f, HalfWidth = 2.45f, CentreY = 0.1f;

    readonly Dictionary<(int, int), Wreck?> _known = [];

    /// <summary>Islands keep the ordinary wrecks away, and each brings its own.</summary>
    internal Archipelago? Sea { get; set; }

    public Wreck? InCell(int cx, int cz)
    {
        if (_known.TryGetValue((cx, cz), out var w)) return w;
        if (_known.Count > 400) _known.Clear();
        return _known[(cx, cz)] = Make(cx, cz);
    }

    public IEnumerable<Wreck> Near(float x, float z, float radius)
    {
        if (Sea != null) foreach (var l in Sea.Near(new(x, z), radius + 80)) if (Vector2.Distance(new(l.Isle.Ship.Position.X, l.Isle.Ship.Position.Z), new(x, z)) < radius) yield return l.Isle.Ship;
        int x0 = (int)MathF.Floor((x - radius) / Cell), x1 = (int)MathF.Floor((x + radius) / Cell), z0 = (int)MathF.Floor((z - radius) / Cell), z1 = (int)MathF.Floor((z + radius) / Cell);
        for (int i = x0; i <= x1; i++)
            for (int j = z0; j <= z1; j++)
                if (InCell(i, j) is { } w && Sea?.Covers(w.Position.X, w.Position.Z, 25) != true && Vector2.Distance(new(w.Position.X, w.Position.Z), new(x, z)) < radius) yield return w;
    }

    Wreck? Make(int cx, int cz)
    {
        var rng = new Rng(unchecked((ulong)(cx * 92837111L ^ cz * 689287499L ^ salt * 283923481L)));
        bool first = cx == 0 && cz == 0;
        if (!first && rng.Unit() > 0.8f) return null;
        // The best of a few spots: flat enough, and shallow enough for a mast to show.
        (Vector3 at, float score) best = (default, float.MaxValue);
        for (int i = 0; i < 12; i++)
        {
            float x = first ? rng.Range(5, 70) : (cx + rng.Range(0.15f, 0.85f)) * Cell, z = first ? rng.Range(62, 95) : (cz + rng.Range(0.15f, 0.85f)) * Cell;
            float h = Seabed.HeightAt(x, z), score = Seabed.SlopeAt(x, z) * 10 + MathF.Max(0, -h - 18) + MathF.Max(0, h + 12) * 2;
            if (score < best.score) best = (new Vector3(x, h, z), score);
        }
        var at = best.at;
        long id = ((long)cx & 0xFFFFFF) << 32 | ((long)cz & 0xFFFFFF) << 4;
        float yaw = rng.Range(0, MathF.Tau);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        Quaternion Tilt(float roll, float pitch) => turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, roll);
        Vector3 Sand(HullPart p, float lx, float lz)
        {
            var w = p.ToWorld(new Vector3(lx, 0, lz));
            return new Vector3(w.X, Seabed.HeightAt(w.X, w.Z) + 0.22f, w.Z);
        }
        // Inside the hull, on the planks or on the sand that came in.
        Vector3 Hold(HullPart p, float lx, float ly, float lz)
        {
            var w = p.ToWorld(new Vector3(lx, ly, lz));
            return w with { Y = MathF.Max(w.Y, Seabed.HeightAt(w.X, w.Z) + 0.22f) };
        }

        bool standing = at.Y is > -19.5f and < -10 && (first || rng.Unit() < 0.7f);
        if (standing)
        {
            float roll = rng.Range(0.12f, 0.26f) * (rng.Unit() < 0.5f ? 1 : -1);
            var stern = new HullPart(at + new Vector3(0, 1.35f, 0), Tilt(roll, rng.Range(-0.05f, 0.08f)), -10.4f, Break, true);
            var ahead = Vector3.Transform(new Vector3(6.5f, 0, rng.Range(-4, 4)), turn);
            float bx = at.X + ahead.X, bz = at.Z + ahead.Z;
            var bow = new HullPart(new Vector3(bx, Seabed.HeightAt(bx, bz) + 1.5f, bz), Tilt(-roll * 4.5f, -0.10f), Break, 14, false);
            Vector3[] caches = [Hold(stern, -6.0f, -1.05f, 0.2f), Hold(stern, -3.0f, -1.3f, -0.5f), Hold(stern, -4.5f, 2.75f, 0.9f),
                Sand(stern, 3.6f, 0.4f), Sand(bow, 5.0f, 4.2f * MathF.Sign(roll))];
            // Where the leaning mast meets the surface.
            var foot = stern.ToWorld(new(MastX, 0, 0));
            var up = Vector3.Transform(Vector3.UnitY, stern.Rotation);
            var tip = foot + up * (-foot.Y / up.Y);
            return new Wreck(id, at, true, [stern, bow], [.. caches.Where(c => Reachable(c, [stern, bow], true))]) { Mast = new(tip.X, tip.Z) };
        }
        var hull = new HullPart(at + new Vector3(0, 1.9f, 0), Tilt(1.36f, 0.04f), -10.4f, 14, true);
        Vector3[] around = [Sand(hull, -6, 4.5f), Sand(hull, -1.5f, 6), Sand(hull, 3, 4.8f), Sand(hull, 7.5f, 7)];
        return new Wreck(id, at, false, [hull], [.. around.Where(c => Reachable(c, [hull], false))]);
    }

    /// <summary>Somewhere within an arm's length, a head fits: no chest is left where sand and planks close the way.</summary>
    static bool Reachable(Vector3 c, HullPart[] parts, bool open)
    {
        for (int a = 0; a < 120; a++)
        {
            float t = a * 2.4f, y = 1 - a / 60f, r = MathF.Sqrt(MathF.Max(0, 1 - y * y));
            var p = c + new Vector3(MathF.Cos(t) * r, y, MathF.Sin(t) * r) * 1.7f;
            if (p.Y > Seabed.HeightAt(p.X, p.Z) + 0.5f && parts.All(q => Vector3.Distance(Bump(q, open, p, p), p) < 0.02f)) return true;
        }
        return false;
    }

    /// <summary>Planks stop a swimmer, from outside and from inside. A broken end lets them in.</summary>
    internal static Vector3 Bump(HullPart p, bool open, Vector3 from, Vector3 to)
    {
        var l = p.ToLocal(to);
        const float skin = 0.45f;
        if (l.X < p.From - skin || l.X > MathF.Min(p.To, 9.5f) + skin) return to;
        // The hull narrows toward both ends.
        float taper = MathF.Sqrt(MathF.Max(0.08f, 1 - MathF.Pow(MathF.Abs(l.X) / 11.5f, 3)));
        static float Rho(Vector3 q, float w) => MathF.Sqrt((q.Y - CentreY) * (q.Y - CentreY) / (HalfHeight * HalfHeight) + q.Z * q.Z / (w * w));
        float width = HalfWidth * taper, rho = Rho(l, width), was = Rho(p.ToLocal(from), width);
        float inside = 1 - skin / HalfHeight, outside = 1 + skin / HalfHeight;
        bool within = open && was < 1;
        float want = within ? MathF.Min(rho, inside) : MathF.Max(rho, outside);
        if (want == rho || rho < 1e-3f) return to;
        // Coming through the broken end: not a wall, just a doorway.
        if (open && !within && MathF.Abs(p.ToLocal(from).X - Break) < skin + 0.3f && rho < inside) return to;
        float k = want / rho;
        return p.ToWorld(new Vector3(l.X, CentreY + (l.Y - CentreY) * k, l.Z * k));
    }

    /// <summary>Keeps a swimmer out of the planks.</summary>
    public Vector3 Collide(Vector3 from, Vector3 to)
    {
        foreach (var w in Near(to.X, to.Z, 26))
            foreach (var p in w.Parts) to = Bump(p, w.Standing, from, to);
        return to;
    }
}
