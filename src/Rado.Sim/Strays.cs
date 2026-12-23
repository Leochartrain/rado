using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>Who lived there: that decides what is left on it.</summary>
public enum StrayKind { Fisher, Gardener, Sailor, Tinker }

/// <summary>Something to open, or the logbook to read.</summary>
public enum Stash { Crate, Trunk, Barrel, Logbook }

/// <summary>What stands on it and is of no more use. The mast is always the first.</summary>
public enum Relic { Mast, Rack, Table, Chair, Planter, Smelter, Heap, Pot, Bed }

public readonly record struct Left(Relic What, Vector3 At, float Turn)
{
    /// <summary>How far it keeps the body away.</summary>
    public float Thick => What switch { Relic.Mast or Relic.Pot => 0.10f, Relic.Chair => 0.26f, Relic.Rack => 0.18f, Relic.Heap => 0.42f, _ => 0.46f };
}

public readonly record struct Hoard(Stash What, Vector3 At, float Turn)
{
    /// <summary>Where the eyes look for it.</summary>
    public Vector3 Middle => At + Vector3.UnitY * What switch { Stash.Logbook => 0.02f, Stash.Trunk => 0.25f, _ => 0.35f };
    public float Thick => What switch { Stash.Barrel => 0.30f, Stash.Crate => 0.36f, Stash.Trunk => 0.38f, _ => 0 };
}

/// <summary>Somebody's raft, moored by a frayed line, with nobody on it any more. It rides the waves where it lies.</summary>
public sealed class Stray
{
    public const float Freeboard = 0.22f;
    public required long Id { get; init; }
    public required StrayKind Kind { get; init; }
    public required float Yaw { get; init; }
    public required IReadOnlyList<Square> Squares { get; init; }
    public required IReadOnlyList<Hoard> Hoards { get; init; }
    public required IReadOnlyList<Left> Relics { get; init; }
    internal (int, int) Cell { get; init; }
    /// <summary>World position of the middle of its first square, on the deck.</summary>
    public Vector3 Position { get; private set; }
    public Quaternion Rotation { get; private set; } = Quaternion.Identity;
    public required Vector2 Centre { get; init; }
    public float Radius => Squares.Max(s => s.ToLocal().Length()) + Square.Half * 1.3f;

    public Vector3 ToWorld(Vector3 l) => Position + Vector3.Transform(l, Rotation);
    public Vector3 ToLocal(Vector3 w) => Vector3.Transform(w - Position, Quaternion.Inverse(Rotation));

    /// <summary>Remembered with what was gathered elsewhere; negative, like the chests of the wrecks.</summary>
    public long HoardId(int i) => -(Id + i + 1);

    /// <summary>Height and tilt follow the water under it, at once: they are not saved.</summary>
    internal void Float(Waves waves, float t)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw);
        float sum = 0;
        var normal = Vector3.Zero;
        foreach (var s in Squares)
        {
            var l = s.ToLocal();
            var w = Vector3.Transform(new Vector3(l.X, 0, l.Y), turn);
            sum += waves.HeightAt(Centre.X + w.X, Centre.Y + w.Z, t);
            normal += waves.NormalAt(Centre.X + w.X, Centre.Y + w.Z, t, 2.2f);
        }
        normal = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, Vector3.Normalize(normal), 0.8f));
        Position = new(Centre.X, sum / Squares.Count + Freeboard, Centre.Y);
        var axis = Vector3.Cross(Vector3.UnitY, normal);
        var tilt = axis.LengthSquared() < 1e-8f ? Quaternion.Identity : Quaternion.Normalize(new Quaternion(axis, 1 + normal.Y));
        Rotation = Quaternion.Normalize(tilt * turn);
    }

    /// <summary>From the edge of the deck to a point beside it, 0 on it, and the way out.</summary>
    public (float distance, Vector2 away) From(Vector2 local) => Squares.Select(s => s.From(local)).MinBy(f => f.distance);

    /// <summary>The whole foot is on the planks.</summary>
    public bool Holds(Vector2 local, float foot = 0.12f)
    {
        for (int k = 0; k < 4; k++)
            if (From(local + new Vector2((k & 1) * 2 - 1, (k & 2) - 1) * foot * 0.7f).distance > 0) return false;
        return true;
    }

    /// <summary>World height of its deck there, if there is any.</summary>
    public float? DeckAt(float x, float z, float margin = 0)
    {
        var up = Vector3.Transform(Vector3.UnitY, Rotation);
        float y = Position.Y - (up.X * (x - Position.X) + up.Z * (z - Position.Z)) / up.Y;
        var l = ToLocal(new(x, y, z));
        return From(new(l.X, l.Z)).distance <= margin ? y : null;
    }

    /// <summary>What stands there pushes the body aside.</summary>
    internal Vector2 PushOut(Vector2 p, float body)
    {
        foreach (var r in Relics) p = Off(p, new(r.At.X, r.At.Z), r.Thick + body);
        foreach (var h in Hoards) if (h.Thick > 0) p = Off(p, new(h.At.X, h.At.Z), h.Thick + body);
        return p;
        static Vector2 Off(Vector2 p, Vector2 c, float room) => Vector2.Distance(p, c) is var d && d >= room ? p : c + (d > 1e-3f ? (p - c) / d : Vector2.UnitX) * room;
    }
}

/// <summary>
/// The rafts nobody steers any more: one in more than half of the squares of the sea, between the islands, computed from the place itself.
/// Once plundered and out of sight it goes down, and another drifts into that part of the sea.
/// </summary>
public sealed class Strays(int salt)
{
    public const float Cell = 440f, Chance = 0.62f, Sight = 330f;

    readonly Dictionary<(int, int), Stray?> _known = [];
    readonly Dictionary<(int, int), int> _again = [];
    readonly HashSet<(int, int)> _plundered = [];
    Archipelago? _sea;
    Wrecks? _wrecks;
    /// <summary>What they keep away from.</summary>
    internal void Chart(Archipelago sea, Wrecks wrecks)
    {
        (_sea, _wrecks, Close) = (sea, wrecks, []);
        _known.Clear();
    }
    /// <summary>The nearest ones, brought up to date now and then: those that float and are stepped on.</summary>
    public IReadOnlyList<Stray> Close { get; private set; } = [];

    public Stray? InCell(int cx, int cz)
    {
        if (_known.TryGetValue((cx, cz), out var s)) return s;
        if (_known.Count > 200) _known.Clear();
        return _known[(cx, cz)] = Make(cx, cz, _again.GetValueOrDefault((cx, cz)));
    }

    public IEnumerable<Stray> Near(Vector2 p, float radius)
    {
        int x0 = (int)MathF.Floor((p.X - radius) / Cell), x1 = (int)MathF.Ceiling((p.X + radius) / Cell), z0 = (int)MathF.Floor((p.Y - radius) / Cell), z1 = (int)MathF.Ceiling((p.Y + radius) / Cell);
        for (int i = x0; i <= x1; i++)
            for (int j = z0; j <= z1; j++)
                if (InCell(i, j) is { } s && Vector2.Distance(s.Centre, p) < radius) yield return s;
    }

    /// <summary>Which are close, and which of those that were plundered is out of sight.</summary>
    internal void Look(Vector2 here)
    {
        foreach (var c in _plundered.Where(c => InCell(c.Item1, c.Item2) is not { } s || Vector2.Distance(s.Centre, here) > Sight).ToList())
        {
            _plundered.Remove(c);
            _known.Remove(c);
            _again[c] = _again.GetValueOrDefault(c) + 1;
        }
        Close = [.. Near(here, Sight).OrderBy(s => Vector2.DistanceSquared(s.Centre, here))];
    }

    internal void Plunder(Stray s) => _plundered.Add(s.Cell);
    internal void Float(Waves waves, float t) { foreach (var s in Close) s.Float(waves, t); }

    internal SaveData.StraysData Save() => new([.. _again.Select(a => new SaveData.StrayData(a.Key.Item1, a.Key.Item2, a.Value))], [.. _plundered.Select(c => new SaveData.StrayData(c.Item1, c.Item2, 0))]);
    internal void Load(SaveData.StraysData d)
    {
        foreach (var a in d.Again) _again[(a.X, a.Z)] = a.Times;
        foreach (var p in d.Plundered) _plundered.Add((p.X, p.Z));
    }

    Stray? Make(int cx, int cz, int again)
    {
        var rng = new Rng(unchecked((ulong)(cx * 32452843L ^ cz * 122949829L ^ salt * 15485863L ^ again * 179424673L)));
        // The first one lies a little to the side of the way to the castaway's island.
        bool first = cx == 0 && cz == 0 && again == 0 && _sea != null && _sea.Home.Centre.Length() is > 200 and < 300;
        if (!first && rng.Unit() > Chance) return null;
        for (int i = 0; i < 8; i++)
        {
            // Around the corners of the squares of the islands, that is between them.
            var at = new Vector2(cx + rng.Range(-0.24f, 0.24f), cz + rng.Range(-0.24f, 0.24f)) * Cell;
            if (first) at = _sea!.Home.Centre * (0.32f + 0.01f * i) + Vector2.Normalize(new(-_sea.Home.Centre.Y, _sea.Home.Centre.X)) * (rng.Unit() < 0.5f ? -1 : 1) * rng.Range(11, 15);
            else if (at.Length() < 90) continue;
            if (Seabed.HeightAt(at.X, at.Y) > -5 || _sea?.Covers(at.X, at.Y, 20) == true) continue;
            if (_wrecks?.Near(at.X, at.Y, 30).Any(w => w.Mast is { } m && Vector2.Distance(m, at) < 12) == true) continue;
            long id = 1L << 60 | (long)(again & 0xFF) << 48 | ((long)cx & 0xFFFFF) << 28 | ((long)cz & 0xFFFFF) << 8;
            return Build(id, (cx, cz), at, first ? StrayKind.Fisher : (StrayKind)rng.Int(0, 4), rng);
        }
        return null;
    }

    static Stray Build(long id, (int, int) cell, Vector2 at, StrayKind kind, Rng rng)
    {
        // Laid out by hand, then turned over and round so that no two look the same.
        Square[] squares;
        Left[] relics;
        Hoard[] hoards;
        const float table = 0.41f, seat = 0.46f;
        switch (kind)
        {
            case StrayKind.Fisher:
                squares = [new(0, 0), new(1, 0), new(-1, 0), new(0, 1), new(1, 1), new(0, -1), new(-1, -1)];
                relics = [new(Relic.Mast, new(-0.35f, 0, -0.35f), 0), new(Relic.Rack, new(-1.55f, 0, -1.15f), 0.4f), new(Relic.Chair, new(1.55f, 0, 0.2f), 2.2f)];
                hoards = [new(Stash.Crate, new(0.25f, 0, 1.75f), 0.2f), new(Stash.Barrel, new(-1.75f, 0, 0.35f), 0), new(Stash.Barrel, new(0.35f, 0, -1.75f), 1), new(Stash.Logbook, new(1.55f, seat, 0.2f), 2.5f)];
                break;
            case StrayKind.Gardener:
                squares = [new(0, 0), new(1, 0), new(-1, 0), new(-1, 1), new(0, 1), new(1, 1), new(1, -1)];
                relics = [new(Relic.Mast, new(0.4f, 0, 0.35f), 0), new(Relic.Planter, new(-1.35f, 0, 1.6f), 0), new(Relic.Planter, new(-0.1f, 0, 1.65f), 0.06f), new(Relic.Pot, new(-1.85f, 0, -0.35f), 0), new(Relic.Pot, new(1.9f, 0, 1.9f), 1), new(Relic.Table, new(1.5f, 0, -1.45f), 1.6f)];
                hoards = [new(Stash.Crate, new(1.75f, 0, 0.75f), 1.5f), new(Stash.Barrel, new(-1.2f, 0, -0.35f), 0), new(Stash.Logbook, new(1.5f, table, -1.35f), 0.3f)];
                break;
            case StrayKind.Sailor:
                squares = [new(0, 0), new(1, 0), new(-1, 0), new(2, 0), new(0, 1), new(1, 1), new(-1, 1)];
                relics = [new(Relic.Mast, new(0.75f, 0, 0.3f), 0), new(Relic.Bed, new(-1.55f, 0, 0.9f), 1.57f), new(Relic.Heap, new(3.1f, 0, 0.1f), 0.5f)];
                hoards = [new(Stash.Trunk, new(-0.35f, 0, 1.8f), 3.1f), new(Stash.Crate, new(1.75f, 0, 1.7f), 0.4f), new(Stash.Barrel, new(-0.2f, 0, -0.4f), 0), new(Stash.Logbook, new(-1.75f, 0.11f, 0.9f), 1.2f)];
                break;
            default:
                squares = [new(0, 0), new(1, 0), new(-1, 0), new(-1, -1), new(0, -1), new(1, -1), new(0, 1)];
                relics = [new(Relic.Mast, new(0.45f, 0, 0.4f), 0), new(Relic.Smelter, new(-1.55f, 0, -1.5f), 0.7f), new(Relic.Table, new(1.55f, 0, -1.65f), 0), new(Relic.Heap, new(-1.7f, 0, 0.25f), 2)];
                hoards = [new(Stash.Trunk, new(1.75f, 0, 0.1f), 1.57f), new(Stash.Crate, new(-0.3f, 0, 1.75f), 0.3f), new(Stash.Barrel, new(-0.2f, 0, -1.8f), 0), new(Stash.Logbook, new(1.35f, table, -1.6f), 0.4f)];
                break;
        }
        bool flip = rng.Unit() < 0.5f;
        Vector3 F(Vector3 v) => flip ? v with { Z = -v.Z } : v;
        return new()
        {
            Id = id, Cell = cell, Kind = kind, Centre = at, Yaw = rng.Range(0, MathF.Tau),
            Squares = [.. squares.Select(s => flip ? new Square(s.Q, -s.R) : s)],
            Relics = [.. relics.Select(r => r with { At = F(r.At), Turn = flip ? -r.Turn : r.Turn })],
            Hoards = [.. hoards.Select(h => h with { At = F(h.At), Turn = flip ? -h.Turn : h.Turn })],
        };
    }

    /// <summary>What such a chest holds, there.</summary>
    internal static IEnumerable<Pile> Loot(StrayKind kind, Stash what, Rng rng, bool lucky)
    {
        Item[] plain = kind switch
        {
            StrayKind.Fisher => [Item.Fish, Item.Fish, Item.Rope, Item.Bait, Item.Plank, Item.Water, Item.Seaweed],
            StrayKind.Gardener => [Item.Potato, Item.Beet, Item.Clay, Item.Leaf, Item.Water, Item.Banana, Item.Coconut, Item.Sand],
            StrayKind.Sailor => [Item.Rope, Item.Nail, Item.Plank, Item.Scrap, Item.Leaf, Item.Water, Item.Potato],
            _ => [Item.Scrap, Item.Scrap, Item.Nail, Item.MetalOre, Item.CopperOre, Item.Glass, Item.Clay],
        };
        Item[] fine = [Item.Glass, Item.MetalIngot, Item.CopperIngot, Item.Nail, Item.Rope, Item.Brick, Item.Leather];
        int n = (what == Stash.Trunk ? 3 : what == Stash.Crate ? 4 : 3) + rng.Int(0, 3) + (lucky ? 3 : 0);
        var found = new List<Pile>();
        if (what == Stash.Trunk) { found.Add(new(Item.Gear, rng.Int(1, 3))); found.Add(new(Item.Coin, rng.Int(2, 5))); for (int k = 0; k < 3; k++) found.Add(new(fine[rng.Int(0, fine.Length)], rng.Int(1, 3))); }
        for (int k = 0; k < n; k++) found.Add(new(plain[rng.Int(0, plain.Length)], rng.Int(1, 3)));
        return found.GroupBy(p => p.Item).Select(g => new Pile(g.Key, g.Sum(p => p.Count)));
    }
}
