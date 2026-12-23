using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>A big rock. Solid: a sphere of this radius around Position.</summary>
public readonly record struct Crag(Vector3 Position, float Radius, float Turn);

/// <summary>Rocks along the canyons and on the plain, computed from the place itself. None where a ship came to rest.</summary>
public sealed class Crags(Wrecks wrecks)
{
    public const float Cell = 14f;

    public Crag? InCell(int cx, int cz)
    {
        var rng = new Rng(unchecked((ulong)(cx * 53471161L ^ cz * 26544357L)));
        float x = (cx + rng.Unit()) * Cell, z = (cz + rng.Unit()) * Cell, r = rng.Range(0.9f, 2.1f), chance = rng.Unit(), turn = rng.Range(0, MathF.Tau);
        float slope = Seabed.SlopeAt(x, z);
        bool reef = Seabed.HeightAt(x, z) > -11.5f;
        if (chance > (reef ? 0.5f : 0.16f) + MathF.Min(0.55f, slope * 0.8f)) return null;
        if (wrecks.Island?.Covers(x, z) == true || wrecks.Near(x, z, 17).Any()) return null;
        if (slope > 0.45f) r *= 1.5f; else if (reef) r *= 0.75f;
        return new Crag(new Vector3(x, Seabed.HeightAt(x, z) + r * 0.25f, z), r, turn);
    }

    public Vector3 Collide(Vector3 p, float skin)
    {
        int cx = (int)MathF.Floor(p.X / Cell), cz = (int)MathF.Floor(p.Z / Cell);
        for (int i = cx - 1; i <= cx + 1; i++)
            for (int j = cz - 1; j <= cz + 1; j++)
                if (InCell(i, j) is { } c && Vector3.Distance(p, c.Position) is var d && d < c.Radius + skin)
                    p = c.Position + (d > 1e-3f ? (p - c.Position) / d : Vector3.UnitY) * (c.Radius + skin);
        return p;
    }
}

/// <summary>A jellyfish. It only drifts up and down: its place is a function of time.</summary>
public readonly record struct Jelly(int Id, Vector3 Position, float Size);

public static class Jellies
{
    public const float Cell = 26f, Sting = 7f;

    public static Jelly? InCell(int cx, int cz, double time)
    {
        var rng = new Rng(unchecked((ulong)(cx * 15485863L ^ cz * 32452843L)));
        if (rng.Unit() > 0.30f) return null;
        float x = (cx + rng.Unit()) * Cell, z = (cz + rng.Unit()) * Cell, floor = Seabed.HeightAt(x, z);
        float low = MathF.Max(floor + 1.5f, -26), high = -3.2f, phase = rng.Unit() * MathF.Tau, pace = rng.Range(0.035f, 0.06f);
        float y = low + (high - low) * (0.5f + 0.5f * MathF.Sin((float)(time * pace % MathF.Tau) + phase));
        return new Jelly(cx * 7919 + cz, new Vector3(x + MathF.Sin((float)(time * 0.05 % Math.Tau) + phase) * 2, y, z), rng.Range(0.22f, 0.42f));
    }

    public static Jelly? Touching(Vector3 p, double time, Island? island = null)
    {
        int cx = (int)MathF.Floor(p.X / Cell), cz = (int)MathF.Floor(p.Z / Cell);
        for (int i = cx - 1; i <= cx + 1; i++)
            for (int j = cz - 1; j <= cz + 1; j++)
                if (InCell(i, j, time) is { } m && island?.Covers(m.Position.X, m.Position.Z) != true && Vector3.Distance(m.Position, p) < m.Size + 0.45f) return m;
        return null;
    }
}
