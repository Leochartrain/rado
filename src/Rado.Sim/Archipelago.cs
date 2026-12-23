using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>Where an island lies. The island itself is only worked out when someone needs it.</summary>
public sealed class Landfall(long id, Vector2 centre, float turn, int seed, IslandKind kind)
{
    public long Id => id;
    public Vector2 Centre => centre;
    public float Turn => turn;
    public int Seed => seed;
    public IslandKind Kind => kind;
    // The view asks for it from another thread, so that the game never waits.
    readonly Lazy<Island> _isle = new(() => new Island(centre, turn, seed, kind) { Id = id });
    public Island Isle => _isle.Value;
    public static Landfall Of(Island i) => new(i);
    Landfall(Island i) : this(i.Id, i.Centre, i.Turn, i.Seed, i.Kind) => _isle = new(i);
}

/// <summary>
/// The open sea and its islands (ADR 0011): in most squares of the map lies one island, computed from the place itself.
/// It is always there, whichever way one comes. Only the castaway's island has a place of its own.
/// </summary>
public sealed class Archipelago
{
    public const float Cell = 440f, Chance = 0.78f;
    /// <summary>No other island this close to the castaway's.</summary>
    const float Alone = 380f;
    public const long HomeId = 0;

    readonly int _salt;
    readonly bool _only;
    readonly Dictionary<(int, int), Landfall?> _known = [];
    /// <summary>The castaway's island, the first one ahead.</summary>
    public Landfall Home { get; }

    /// <summary>only: a sea with a single island, for tests.</summary>
    public Archipelago(int salt, Landfall home, bool only = false) => (_salt, Home, _only) = (salt, home, only);

    static (int, int) CellOf(float x, float z) => ((int)MathF.Floor(x / Cell), (int)MathF.Floor(z / Cell));

    Landfall? InCell(int cx, int cz)
    {
        if (_only) return null;
        if (_known.TryGetValue((cx, cz), out var known)) return known;
        var rng = new Rng(unchecked((ulong)(cx * 49979687L ^ cz * 86028157L ^ _salt * 67867979L)));
        bool any = rng.Unit() < Chance;
        // Kept to the middle of its square: two islands never touch.
        var at = new Vector2((cx + rng.Range(0.3f, 0.7f)) * Cell, (cz + rng.Range(0.3f, 0.7f)) * Cell);
        float turn = rng.Range(0, MathF.Tau);
        var kind = (IslandKind)rng.Int(0, 3);
        int seed = -1 - rng.Int(0, 1_000_000);
        any &= Vector2.Distance(at, Home.Centre) > Alone;
        return _known[(cx, cz)] = any ? new Landfall(IdOf(cx, cz), at, turn, seed, kind) : null;
    }

    static long IdOf(int cx, int cz) => 1L << 52 | ((long)cx & 0xFFFFFF) << 24 | (long)cz & 0xFFFFFF;

    /// <summary>The island of that name, wherever it lies.</summary>
    public Landfall? Find(long id)
    {
        if (id == Home.Id) return Home;
        static int Signed(long v) => (int)(v << 40 >> 40);
        return id >> 52 == 1 ? InCell(Signed(id >> 24 & 0xFFFFFF), Signed(id & 0xFFFFFF)) : null;
    }

    public IEnumerable<Landfall> Near(Vector2 p, float radius)
    {
        if (Vector2.Distance(Home.Centre, p) < radius) yield return Home;
        var (x0, z0) = CellOf(p.X - radius, p.Y - radius);
        var (x1, z1) = CellOf(p.X + radius, p.Y + radius);
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (InCell(x, z) is { } l && Vector2.Distance(l.Centre, p) < radius) yield return l;
    }

    public Landfall Nearest(Vector2 p)
    {
        for (float r = Cell; r < 20 * Cell; r *= 2) if (Near(p, r).MinBy(l => Vector2.Distance(l.Centre, p)) is { } l) return l;
        return Home;
    }

    /// <summary>The island whose slopes reach this place, if any. There is never more than one.</summary>
    public Island? At(float x, float z, float margin = 0)
    {
        float reach = Island.Reach + margin;
        var p = new Vector2(x, z);
        if (Vector2.DistanceSquared(Home.Centre, p) < reach * reach) return Home.Isle;
        if (_only) return null;
        var (cx, cz) = CellOf(x, z);
        if (InCell(cx, cz) is { } here && Vector2.DistanceSquared(here.Centre, p) < reach * reach) return here.Isle;
        // Kept to the middle of its square, an island only reaches the next one with a margin.
        if (reach <= 0.3f * Cell) return null;
        for (int i = cx - 1; i <= cx + 1; i++)
            for (int j = cz - 1; j <= cz + 1; j++)
                if ((i != cx || j != cz) && InCell(i, j) is { } l && Vector2.DistanceSquared(l.Centre, p) < reach * reach) return l.Isle;
        return null;
    }

    public bool Covers(float x, float z, float margin = 0) => At(x, z, margin) != null;

    /// <summary>Ground of the islands, far below the sea floor where there is none.</summary>
    public float HeightAt(float x, float z) => At(x, z)?.HeightAt(x, z) ?? -99;

    /// <summary>The solid ground, sea floor or island.</summary>
    public float GroundAt(float x, float z) => MathF.Max(Seabed.HeightAt(x, z), HeightAt(x, z));

    public Vector3 Offshore(Vector3 p, float metres) => At(p.X, p.Z)?.Offshore(p, metres) ?? p;
}
