using System.Numerics;

namespace Rado.Sim;

/// <summary>A rectangle lying in the raft's plane, turned. X and Z are half its sides.</summary>
public readonly record struct Slab(Vector2 At, float X, float Z, float Turn)
{
    Vector2 U => new(MathF.Cos(Turn), MathF.Sin(Turn));
    Vector2 V => new(-MathF.Sin(Turn), MathF.Cos(Turn));

    public Vector2 ToLocal(Vector2 p) => new(Vector2.Dot(p - At, U), Vector2.Dot(p - At, V));
    public Vector2 ToRaft(Vector2 l) => At + U * l.X + V * l.Y;
    public IEnumerable<Vector2> Corners { get { var s = this; return new Vector2[] { new(X, Z), new(-X, Z), new(-X, -Z), new(X, -Z) }.Select(s.ToRaft); } }

    /// <summary>Metres to a point, negative inside.</summary>
    public float Distance(Vector2 p)
    {
        var q = Vector2.Abs(ToLocal(p)) - new Vector2(X, Z);
        return Vector2.Max(q, Vector2.Zero).Length() + MathF.Min(MathF.Max(q.X, q.Y), 0);
    }

    /// <summary>A point moved out of the rectangle, to this distance from it.</summary>
    public Vector2 Push(Vector2 p, float radius)
    {
        float d = Distance(p);
        if (d >= radius) return p;
        var l = ToLocal(p);
        var q = Vector2.Abs(l) - new Vector2(X, Z);
        var way = d > 1e-4f ? Vector2.Max(q, Vector2.Zero) / d : q.X > q.Y ? Vector2.UnitX : Vector2.UnitY;
        way *= new Vector2(l.X < 0 ? -1 : 1, l.Y < 0 ? -1 : 1);
        return p + (U * way.X + V * way.Y) * (radius - d);
    }

    float Reach(Vector2 axis) => X * MathF.Abs(Vector2.Dot(U, axis)) + Z * MathF.Abs(Vector2.Dot(V, axis));

    /// <summary>The shortest move that takes this rectangle off another one. Zero when they do not touch.</summary>
    public Vector2 Off(Slab other)
    {
        var (best, least) = (Vector2.Zero, float.MaxValue);
        foreach (var axis in new[] { U, V, other.U, other.V })
        {
            float apart = Vector2.Dot(At - other.At, axis), over = Reach(axis) + other.Reach(axis) - MathF.Abs(apart);
            if (over <= 1e-3f) return Vector2.Zero;
            if (over < least) (best, least) = (axis * (apart < 0 ? -over : over), over);
        }
        return best;
    }
    public bool Meets(Slab other) => Off(other) != Vector2.Zero;
}

/// <summary>
/// The room a thing takes: half sizes along its own axes (its front is -X) and height.
/// Flat: walked on. Top: small things stand on it, and so do feet. Small: it may stand on such a top.
/// </summary>
public readonly record struct Bulk(float X, float Z, float High, bool Flat = false, bool Top = false, bool Small = false);

/// <summary>One thing melting, cooking or growing, and the seconds it still needs.</summary>
public sealed class Job
{
    public Item? What { get; set; }
    public float Left { get; set; }
    public bool Busy => What != null && Left > 0;
    public bool Done => What != null && Left <= 0;
    public void Start(Item what, float seconds) => (What, Left) = (what, seconds);
}

/// <summary>A machine, a chest, a piece of furniture. It stands anywhere on a floor, turned any way.</summary>
public sealed class Fixture
{
    public Fixture(Station station, Vector3 at, float turn)
    {
        (Station, At, Turn) = (station, at, turn);
        if (Recipes.Room(station) is var room and > 0) Store = new Inventory(room);
        Jobs = [.. Enumerable.Range(0, Places(station)).Select(_ => new Job())];
    }

    public Station Station { get; }
    /// <summary>The middle of its foot, raft-local.</summary>
    public Vector3 At { get; }
    /// <summary>Where the sail pushes, or which way the rest was put down: radians in the raft's XZ plane.</summary>
    public float Turn { get; set; }
    /// <summary>What a chest holds. Null for everything else.</summary>
    public Inventory? Store { get; }
    /// <summary>Water stored in a solar still (whole units are drinkable).</summary>
    public float StillWater { get; set; }
    /// <summary>Seconds of steam left in the firebox of an engine.</summary>
    public float Fuel { get; set; }
    public const int FireboxRoom = 10;
    public const float PlankSeconds = 40;
    /// <summary>Sail set, or anchor on the bottom.</summary>
    public bool Open { get; set; }
    /// <summary>What is melting, cooking or growing there: as many at once as it has places.</summary>
    public IReadOnlyList<Job> Jobs { get; }
    public bool Working => Jobs.Any(j => j.Busy);
    static int Places(Station s) => s switch { Station.Plot or Station.Pasture => 3, Station.Grill => 2, Station.Smelter or Station.Purifier or Station.Planter or Station.Pot => 1, _ => 0 };
    /// <summary>Something grows in it.</summary>
    public bool IsBed => Station is Station.Planter or Station.Plot;

    public Bulk Bulk => Of(Station);
    public Slab Slab => new(new(At.X, At.Z), Bulk.X, Bulk.Z, Turns ? Turn : 0);
    public int Level => Raft.LevelOf(At.Y);
    public Cell Cell => new(Square.FromLocal(At.X, At.Z), Level);
    /// <summary>Stands on a table rather than on the floor.</summary>
    public bool Raised => At.Y > Level * Raft.Storey + 0.05f;
    /// <summary>The sail turns around its mast, which does not.</summary>
    bool Turns => Station is not (Station.Sail or Station.Streamer or Station.Flag);

    /// <summary>Sizes measured on the models.</summary>
    public static Bulk Of(Station s) => s switch
    {
        Station.SolarStill => new(0.40f, 0.35f, 0.87f), Station.Purifier => new(0.50f, 0.32f, 0.88f), Station.Smelter => new(0.43f, 0.43f, 1.0f),
        Station.Grill => new(0.40f, 0.40f, 0.46f), Station.Planter => new(0.44f, 0.31f, 0.30f, Top: true), Station.Plot => new(0.33f, 0.72f, 0.36f, Top: true), Station.Scarecrow => new(0.14f, 0.14f, 1.9f), Station.Pasture => new(0.40f, 0.66f, 0.24f), Station.Pot => new(0.42f, 0.42f, 1.15f), Station.Desk => new(0.43f, 0.28f, 0.76f),
        Station.Sail => new(0.12f, 0.12f, 3.2f), Station.Streamer => new(0.06f, 0.06f, 2.1f), Station.Flag => new(0.10f, 0.10f, 3.0f), Station.Anchor => new(0.35f, 0.34f, 0.5f),
        Station.Engine => new(0.62f, 0.42f, 1.3f), Station.Helm => new(0.20f, 0.36f, 1.3f),
        Station.Hammock => new(1.0f, 0.36f, 1.2f), Station.Bed => new(0.42f, 0.97f, 0.62f, Top: true), Station.Lantern => new(0.10f, 0.08f, 1.5f), Station.OilLamp => new(0.11f, 0.13f, 0.6f, Small: true),
        Station.Table => new(0.64f, 0.24f, 0.40f, Top: true), Station.Chair => new(0.25f, 0.21f, 0.95f), Station.Bench => new(0.28f, 0.67f, 1.0f), Station.Rocker => new(0.42f, 0.36f, 1.1f),
        Station.Shelf => new(0.10f, 0.34f, 1.40f), Station.Cupboard => new(0.21f, 0.28f, 1.45f, Top: true), Station.Clock => new(0.19f, 0.27f, 1.95f),
        Station.PottedPlant => new(0.16f, 0.16f, 0.9f, Small: true), Station.Vase => new(0.13f, 0.13f, 0.5f, Small: true), Station.Rug => new(0.76f, 0.50f, 0.02f, Flat: true), Station.Trophy => new(0.18f, 0.22f, 1.5f),
        Station.Crate => new(0.22f, 0.38f, 0.42f, Top: true), Station.Chest => new(0.30f, 0.43f, 0.60f, Top: true), Station.Trunk => new(0.35f, 0.61f, 0.63f, Top: true),
        _ => new(0.3f, 0.3f, 1),
    };

    /// <summary>
    /// How far from the middle of its square a thing stood when there was one per square: shelves leaned against a side.
    /// The models are drawn around their own middle by the same amount.
    /// </summary>
    public static float Lean(Station s) => s switch
    {
        Station.SolarStill => 0.14f, Station.Purifier => -0.045f, Station.Anchor => 0.25f, Station.Lantern => 0.04f, Station.Shelf => 0.45f, Station.Cupboard => 0.35f, Station.Clock => 0.45f, Station.Trophy => 0.12f, _ => 0,
    };

    public static bool NeedsSky(Station s) => s is Station.Sail or Station.Streamer or Station.Flag;
    /// <summary>Its shaft goes down through the deck.</summary>
    public static bool NeedsHull(Station s) => s == Station.Engine;

    internal SaveData.FixtureData Save() => new(Station, At, Turn, Open, StillWater, Fuel, [.. Jobs.Select(j => new SaveData.JobData(j.What, j.Left))], Store?.Save());
    internal static Fixture Load(SaveData.FixtureData d)
    {
        var f = new Fixture(d.Station, d.At, d.Turn) { Open = d.Open, StillWater = d.StillWater, Fuel = d.Fuel };
        foreach (var (job, was) in f.Jobs.Zip(d.Jobs)) (job.What, job.Left) = (was.What, was.Left);
        if (d.Store != null) f.Store?.Load(d.Store);
        return f;
    }
}

/// <summary>What stands on the raft: where it may go, what it stops, what the eyes meet.</summary>
public sealed partial class Raft
{
    public List<Fixture> Fixtures { get; } = [];
    public IEnumerable<Fixture> All(Station s) => Fixtures.Where(f => f.Station == s);

    public static int LevelOf(float y) => Math.Clamp((int)MathF.Floor((y + 0.1f) / Storey), 0, MaxLevel);
    public static Vector3 Middle(Cell c) { var p = c.Square.ToLocal(); return new(p.X, c.Level * Storey, p.Y); }

    /// <summary>The thin room of a wall.</summary>
    static Slab Of(Edge e)
    {
        var n = Normal(e.Side);
        return new(e.Square.ToLocal() + n * Square.Half, 0.05f, Square.Half - 0.02f, MathF.Atan2(n.Y, n.X));
    }

    /// <summary>A ladder, and the room of whoever climbs it.</summary>
    static Slab Rungs(Cell c, int side)
    {
        var n = Normal(side);
        return new(c.Square.ToLocal() + n * (Square.Half - 0.3f), 0.28f, 0.34f, MathF.Atan2(n.Y, n.X));
    }

    /// <summary>What nothing stands through, on a storey.</summary>
    IEnumerable<Slab> Solid(int level) => Edges.Keys.Where(e => e.Level == level).Select(Of).Concat(Ladders.Where(l => l.Key.Level == level).Select(l => Rungs(l.Key, l.Value)));

    /// <summary>Planks to stand on, on this storey: no net, no stairs.</summary>
    public bool IsFloor(Vector2 p, int level) => new Cell(Square.FromLocal(p.X, p.Y), level) is var c && TileAt(c) is { Net: false } && !Stairs.ContainsKey(c);

    static bool Overlap(Fixture f, Bulk b, float y) => f.Bulk.Flat == b.Flat && f.At.Y < y + b.High - 0.01f && y < f.At.Y + f.Bulk.High - 0.01f;

    Fixture? Under(Bulk b, Vector3 at) => Fixtures.FirstOrDefault(f => f.Bulk.Top && f.Level == LevelOf(at.Y) && MathF.Abs(f.At.Y + f.Bulk.High - at.Y) < 0.03f && f.Slab.Distance(new(at.X, at.Z)) < -MathF.Min(b.X, b.Z) * 0.6f);

    /// <summary>Is there room for it: a floor under every corner or a table, no wall through it, nothing else in its place, open sky for a sail?</summary>
    public bool CanStand(Station s, Vector3 at, float turn)
    {
        var bulk = Fixture.Of(s);
        int level = LevelOf(at.Y);
        var slab = new Fixture(s, at, turn).Slab;
        if (at.Y > level * Storey + 0.05f) { if (!bulk.Small || Under(bulk, at) == null) return false; }
        else if (!IsFloor(slab.At, level) || !(slab with { X = slab.X * 0.94f, Z = slab.Z * 0.94f }).Corners.All(p => IsFloor(p, level))) return false;
        if (Fixture.NeedsHull(s) && level > 0) return false;
        if (Fixture.NeedsSky(s) && Covered(new(Square.FromLocal(at.X, at.Z), level + 1))) return false;
        return !(!bulk.Flat || at.Y > level * Storey + 0.05f ? Solid(level) : Edges.Keys.Where(e => e.Level == level).Select(Of)).Any(o => o.Meets(slab)) && !Fixtures.Any(f => Overlap(f, bulk, at.Y) && f.Slab.Meets(slab));
    }

    /// <summary>The nearest place where it fits, a step away at most: it slides along walls, edges and other things.</summary>
    public Vector3 Settle(Station s, Vector3 at, float turn)
    {
        if (CanStand(s, at, turn)) return at;
        var bulk = Fixture.Of(s);
        int level = LevelOf(at.Y);
        var slab = new Fixture(s, at, turn).Slab;
        for (int k = 0; k < 12; k++)
        {
            foreach (var o in Solid(level)) slab = slab with { At = slab.At + slab.Off(o) * 1.02f };
            foreach (var f in Fixtures) if (Overlap(f, bulk, at.Y)) slab = slab with { At = slab.At + slab.Off(f.Slab) * 1.02f };
            // Corners over the sea or over a net are brought back on the nearest floor.
            var back = Vector2.Zero;
            foreach (var p in slab.Corners)
            {
                if (IsFloor(p, level)) continue;
                var near = AllTiles().Where(t => t.cell.Level == level && !t.tile.Net && !Stairs.ContainsKey(t.cell)).Select(t => t.cell.Square.ToLocal())
                    .Select(c => c + Vector2.Clamp(p - c, new(-Square.Half + 0.005f), new(Square.Half - 0.005f))).OrderBy(q => Vector2.DistanceSquared(q, p)).Take(1).ToList();
                if (near.Count == 0) return at;
                var way = near[0] - p;
                if (MathF.Abs(way.X) > MathF.Abs(back.X)) back.X = way.X;
                if (MathF.Abs(way.Y) > MathF.Abs(back.Y)) back.Y = way.Y;
            }
            slab = slab with { At = slab.At + back };
            var now = new Vector3(slab.At.X, at.Y, slab.At.Y);
            if (Vector3.Distance(now, at) > 0.8f) return at;
            if (CanStand(s, now, turn)) return now;
        }
        return at;
    }

    /// <summary>A free place for it, the first found around the middle of each square.</summary>
    public Vector3? Room(Station s)
    {
        foreach (var (cell, tile) in AllTiles())
        {
            if (tile.Net) continue;
            foreach (var (x, z) in new[] { (0f, 0f), (0.32f, 0.32f), (-0.32f, 0.32f), (0.32f, -0.32f), (-0.32f, -0.32f) })
                if (Settle(s, Middle(cell) + new Vector3(x, 0, z), 0) is var at && CanStand(s, at, 0)) return at;
        }
        return null;
    }

    /// <summary>Nothing left under it: neither its floor nor its table.</summary>
    bool IsStranded(Fixture f) => f.Raised ? Under(f.Bulk, f.At) == null : TileAt(f.Cell) is not { Net: false };

    internal List<Fixture> TakeStranded()
    {
        var fallen = new List<Fixture>();
        for (int before = -1; before != fallen.Count;)
        {
            before = fallen.Count;
            foreach (var f in Fixtures.ToList()) if (IsStranded(f)) { Fixtures.Remove(f); fallen.Add(f); }
        }
        return fallen;
    }

    bool IsBusy(Cell c) => Fixtures.Any(f => f.Level == c.Level && !f.Bulk.Flat && f.Slab.Meets(new(c.Square.ToLocal(), Square.Half - 0.02f, Square.Half - 0.02f, 0)));

    /// <summary>A roof or a floor above it.</summary>
    public bool IsSheltered(Fixture f) => Covered(new(f.Cell.Square, f.Level + 1));

    /// <summary>Clear floor under the sky, for birds.</summary>
    public bool IsOpen(Cell c) => IsFloor(c.Square.ToLocal(), c.Level) && !Covered(new(c.Square, c.Level + 1)) && !Fixtures.Any(f => f.Level == c.Level && f.Slab.Distance(c.Square.ToLocal()) < 0.3f);

    // --- Bodies among things ----------------------------------------------------------------------

    static bool Stops(Fixture f, float feet) => !f.Bulk.Flat && f.At.Y < feet + 1.6f && f.At.Y + f.Bulk.High > feet + 0.05f;

    /// <summary>A body moved out of what it bumps into.</summary>
    public Vector2 PushOut(Vector2 p, float feet, float radius)
    {
        for (int k = 0; k < 3; k++) foreach (var f in Fixtures) if (Stops(f, feet)) p = f.Slab.Push(p, radius);
        return p;
    }

    /// <summary>Metres to the nearest thing in the way of a body, negative inside it.</summary>
    public float Clearance(Vector2 p, float feet) => Fixtures.Where(f => Stops(f, feet)).Select(f => f.Slab.Distance(p)).DefaultIfEmpty(9).Min();

    float? TopAt(float x, float z, float y)
    {
        float? best = null;
        foreach (var f in Fixtures)
            if (f.Bulk.Top && f.At.Y + f.Bulk.High is var top && top <= y && top > (best ?? -1) && f.Slab.Distance(new(x, z)) < 0) best = top;
        return best;
    }

    /// <summary>What the eyes meet first among the things on board, raft-local, and how far it is.</summary>
    public (Fixture what, float far)? Seen(Vector3 eyes, Vector3 look, float reach)
    {
        (Fixture, float)? best = null;
        foreach (var f in Fixtures)
        {
            var (slab, bulk) = (f.Slab, f.Bulk);
            // A pole is easier to aim at than it looks.
            float x = MathF.Max(bulk.X, 0.14f), z = MathF.Max(bulk.Z, 0.14f), high = MathF.Max(bulk.High, 0.1f);
            var o = slab.ToLocal(new(eyes.X, eyes.Z));
            var d = slab.ToLocal(new Vector2(look.X, look.Z) + slab.At);
            float from = 0, to = reach;
            void Between(float o, float d, float a, float b)
            {
                if (MathF.Abs(d) < 1e-6f) { if (o < a || o > b) to = -1; return; }
                float s = (a - o) / d, t = (b - o) / d;
                (from, to) = (MathF.Max(from, MathF.Min(s, t)), MathF.Min(to, MathF.Max(s, t)));
            }
            Between(o.X, d.X, -x, x);
            Between(o.Y, d.Y, -z, z);
            Between(eyes.Y - f.At.Y, look.Y, 0, high);
            if (from <= to && (best == null || from < best.Value.Item2)) best = (f, from);
        }
        return best;
    }

    /// <summary>The spot of a floor, or of a table for a small thing, that the eyes meet. In front of the feet when they look at the horizon.</summary>
    public Vector3 AimFloor(Station s, Vector3 feet, Vector3 eyes, Vector3 look, float reach = 3.6f)
    {
        var (best, far) = (default(Vector3?), reach);
        void Try(float y, Func<Vector2, bool> there)
        {
            if (MathF.Abs(look.Y) < 0.02f) return;
            float d = (y - eyes.Y) / look.Y;
            if (d <= 0 || d >= far) return;
            var p = eyes + look * d;
            if (there(new(p.X, p.Z))) (best, far) = (p with { Y = y }, d);
        }
        for (int level = 0; level <= MaxLevel; level++) Try(level * Storey, p => TileAt(new(Square.FromLocal(p.X, p.Y), level)) != null);
        if (Fixture.Of(s).Small) foreach (var f in Fixtures) if (f.Bulk.Top) Try(f.At.Y + f.Bulk.High, p => f.Slab.Distance(p) < 0);
        if (best is { } at) return at;
        var flat = new Vector2(look.X, look.Z);
        flat = flat.LengthSquared() > 1e-6f ? Vector2.Normalize(flat) : Vector2.UnitX;
        float away = look.Y < -0.02f ? MathF.Min(2.4f, (eyes.Y - feet.Y) / -look.Y * flat.Length()) : 2.4f;
        return new(feet.X + flat.X * away, LevelOf(feet.Y) * Storey, feet.Z + flat.Y * away);
    }
}
