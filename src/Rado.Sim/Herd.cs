using System.Numerics;

namespace Rado.Sim;

/// <summary>An animal that lives on the raft, or lies in the player's arms.</summary>
public sealed class Kept
{
    public required int Id { get; init; }
    /// <summary>A goat or a hen.</summary>
    public required AnimalKind Kind { get; init; }
    /// <summary>Which of the coats of its kind it wears.</summary>
    public int Coat { get; init; }
    /// <summary>Its feet, raft-local.</summary>
    public Vector3 At { get; set; }
    public Vector2 Velocity { get; set; }
    /// <summary>Graze: stands there. Walk: goes somewhere. Come: goes to the grass. Eat: has its nose in it.</summary>
    public AnimalState State { get; set; } = AnimalState.Graze;
    public float Timer { get; set; }
    public Vector2 Goal { get; set; }
    /// <summary>Seconds before it looks for grass again.</summary>
    public float Fed { get; set; } = 40;
    /// <summary>Seconds until the milk or the egg. Null: it has eaten nothing to make it from.</summary>
    public float? Due { get; set; }

    public bool Hungry => Fed <= 0;
    public bool Milky => Kind == AnimalKind.Goat && Due <= 0;
    /// <summary>Half its width: what it needs to pass.</summary>
    public float Girth => Kind == AnimalKind.Goat ? 0.24f : 0.13f;

    internal SaveData.KeptData Save() => new(Id, Kind, Coat, At, Velocity, State, Timer, Goal, Fed, Due);
    internal static Kept Load(SaveData.KeptData d) => new() { Id = d.Id, Kind = d.Kind, Coat = d.Coat, At = d.At, Velocity = d.Velocity, State = d.State, Timer = d.Timer, Goal = d.Goal, Fed = d.Fed, Due = d.Due };
}

/// <summary>
/// The animals of the raft. Held by a net on an island, carried in the arms, set down on the deck, they walk about their storey,
/// stopped by walls, gates and the edge. Hungry, they find the way to a tray of grass; then goats give milk and hens lay.
/// Without grass they give nothing, and that is all: nobody starves here.
/// </summary>
public sealed class Herd(World world)
{
    public const int Most = 10;
    public const float Reach = 2.7f, EggReach = 0.95f, MealSeconds = 5;
    /// <summary>Seconds between two meals, then from the meal to what it gives.</summary>
    public static (float fed, float due) Pace(AnimalKind k) => k == AnimalKind.Goat ? (230, 110) : (200, 90);

    public List<Kept> All { get; } = [];
    /// <summary>The one in the player's arms: the hands are full.</summary>
    public Kept? Arms { get; private set; }
    /// <summary>Laid here and there, raft-local. Walking by picks them up.</summary>
    public List<Vector3> Eggs { get; } = [];

    static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    internal void Step(float dt, Rng rng)
    {
        foreach (var k in All) StepOne(k, dt, rng);
        for (int i = Eggs.Count - 1; i >= 0; i--)
        {
            if (!world.Raft.IsFloor(Flat(Eggs[i]), Raft.LevelOf(Eggs[i].Y))) { Eggs.RemoveAt(i); continue; }
            if (!world.Player.Carried || Vector3.Distance(Eggs[i], world.Player.Feet) > EggReach || world.Inventory.RoomFor(Item.Egg) == 0) continue;
            Eggs.RemoveAt(i);
            world.Give(Item.Egg, 1);
        }
    }

    void StepOne(Kept k, float dt, Rng rng)
    {
        var raft = world.Raft;
        int level = Raft.LevelOf(k.At.Y);
        // Its floor is gone: it swims to the nearest one.
        if (!raft.IsFloor(Flat(k.At), level))
        {
            k.At = raft.AllTiles().Where(t => raft.IsFloor(t.cell.Square.ToLocal(), t.cell.Level)).Select(t => Raft.Middle(t.cell)).MinBy(p => Vector3.DistanceSquared(p, k.At));
            Rest(k, rng);
        }
        k.Timer -= dt;
        k.Fed = MathF.Max(0, k.Fed - dt);
        if (k.Due > 0 && (k.Due = MathF.Max(0, k.Due.Value - dt)) <= 0 && k.Kind == AnimalKind.Goat) world.Events.Enqueue(new(GameEventKind.MilkReady, Count: k.Id));
        MakeWay(k, dt);
        switch (k.State)
        {
            case AnimalState.Eat:
                k.Velocity = Vector2.Zero;
                if (k.Timer <= 0) { Swallow(k, rng); Rest(k, rng); }
                break;
            case AnimalState.Come:
                if (Near(k) is { } tray) { (k.State, k.Timer, k.Goal) = (AnimalState.Eat, MealSeconds, tray.Slab.At); break; }
                if (k.Timer <= 0 || !Walk(k, 0.85f, dt)) Decide(k, rng);
                break;
            case AnimalState.Walk:
                if (k.Timer <= 0 || !Walk(k, k.Kind == AnimalKind.Goat ? 0.6f : 0.5f, dt)) Rest(k, rng);
                break;
            default:
                k.Velocity = Vector2.Zero;
                if (k.Kind == AnimalKind.Hen && k.Due <= 0 && Eggs.Count < 3 * All.Count(o => o.Kind == AnimalKind.Hen))
                {
                    k.Due = null;
                    Eggs.Add(k.At);
                    world.Events.Enqueue(new(GameEventKind.EggLaid, Count: k.Id));
                }
                if (k.Timer <= 0) Decide(k, rng);
                break;
        }
    }

    static void Rest(Kept k, Rng rng) => (k.State, k.Timer, k.Velocity) = (AnimalState.Graze, k.Kind == AnimalKind.Goat ? rng.Range(4, 12) : rng.Range(2, 7), Vector2.Zero);

    // --- Finding the way ------------------------------------------------------------------------

    IEnumerable<Fixture> Trays(int level) => world.Raft.All(Station.Pasture).Where(f => f.Level == level && f.Jobs.Any(j => j.Done));
    /// <summary>The grass at the end of its nose.</summary>
    Fixture? Near(Kept k) => Trays(Raft.LevelOf(k.At.Y)).FirstOrDefault(f => f.Slab.Distance(Flat(k.At)) < k.Girth + 0.14f);

    /// <summary>Hungry, one square closer to the grass; otherwise, or when there is no way, anywhere next to here.</summary>
    void Decide(Kept k, Rng rng)
    {
        var raft = world.Raft;
        int level = Raft.LevelOf(k.At.Y);
        var here = Square.FromLocal(k.At.X, k.At.Z);
        // Now and then it goes for a walk all the same: that is how it gets round what was in the way.
        if (k.Hungry && rng.Unit() < 0.85f && ToGrass(here, level) is { } next)
        {
            var p = next.square.ToLocal();
            if (next.tray is { } tray) p = tray.Slab.At;
            else if (raft.Clearance(p, k.At.Y) < k.Girth) p = Free(next.square, k, rng) ?? p;
            (k.State, k.Timer, k.Goal) = (AnimalState.Come, 6, p);
            return;
        }
        var open = Enumerable.Range(0, 4).Where(s => raft.CanPass(here, s, level)).Select(s => Edge.Of(here, s, level) is var e && e.Square == here ? e.Other : e.Square).Append(here).ToList();
        if (Free(open[rng.Int(0, open.Count)], k, rng) is { } goal) (k.State, k.Timer, k.Goal) = (AnimalState.Walk, 7, goal);
        else Rest(k, rng);
    }

    /// <summary>A place in this square with room for it.</summary>
    Vector2? Free(Square s, Kept k, Rng rng)
    {
        float r = Square.Half - k.Girth - 0.05f;
        for (int i = 0; i < 6; i++)
            if (s.ToLocal() + new Vector2(rng.Range(-r, r), rng.Range(-r, r)) is var p && world.Raft.Clearance(p, k.At.Y) > k.Girth + 0.03f) return p;
        return null;
    }

    /// <summary>The next square on the shortest way to something to eat, and the tray once it is on that very square or beside it.</summary>
    (Square square, Fixture? tray)? ToGrass(Square from, int level)
    {
        var raft = world.Raft;
        // From every tray at once, outward: the first step found from here leads to the nearest.
        var next = new Dictionary<Square, (Square, Fixture?)>();
        var todo = new Queue<Square>();
        foreach (var tray in Trays(level))
            foreach (var corner in tray.Slab.Corners.Append(tray.Slab.At))
                if (Square.FromLocal(corner.X, corner.Y) is var s && next.TryAdd(s, (s, tray))) todo.Enqueue(s);
        while (todo.TryDequeue(out var s))
        {
            if (s == from) return next[s];
            for (int side = 0; side < 4; side++)
                if (raft.CanPass(s, side, level) && new Square(s.Q + Square.Directions[side].Q, s.R + Square.Directions[side].R) is var n && next.TryAdd(n, (s, null))) todo.Enqueue(n);
        }
        return null;
    }

    /// <summary>One step on the deck. False when arrived, or stopped.</summary>
    bool Walk(Kept k, float speed, float dt)
    {
        var at = Flat(k.At);
        var to = k.Goal - at;
        if (to.Length() < 0.1f) return false;
        var v = Vector2.Lerp(k.Velocity, Vector2.Normalize(to) * speed, MathF.Min(1, dt * 5));
        if (!Shift(k, at + v * dt)) return false;
        k.Velocity = v;
        // Held back by something for good?
        return Vector2.Distance(Flat(k.At), at) > speed * dt * 0.1f || v.Length() < speed * 0.5f;
    }

    bool Shift(Kept k, Vector2 to)
    {
        var raft = world.Raft;
        var at = Flat(k.At);
        to = raft.PushOut(to, k.At.Y, k.Girth);
        if (!raft.IsFloor(to, Raft.LevelOf(k.At.Y)) || raft.WallBetween(at, to, k.At.Y, k.Girth, shut: true)) return false;
        k.At = k.At with { X = to.X, Z = to.Y };
        return true;
    }

    /// <summary>They step aside for the player, and do not stand in one another.</summary>
    void MakeWay(Kept k, float dt)
    {
        void From(Vector2 other, float room)
        {
            var off = Flat(k.At) - other;
            float d = off.Length();
            if (d >= room) return;
            Shift(k, Flat(k.At) + (d > 0.01f ? off / d : Vector2.UnitX) * MathF.Min(room - d, 1.6f * dt));
        }
        if (world.Player.Carried && MathF.Abs(world.Player.Feet.Y - k.At.Y) < 1) From(world.Player.OnRaft, k.Girth + 0.2f);
        foreach (var o in All) if (o != k && o.Id < k.Id && MathF.Abs(o.At.Y - k.At.Y) < 1) From(Flat(o.At), k.Girth + o.Girth);
    }

    void Swallow(Kept k, Rng rng)
    {
        if (Near(k)?.Jobs.FirstOrDefault(j => j.Done) is not { } patch) return;
        // A hen pecks at it: there is some left for another.
        if (k.Kind == AnimalKind.Goat || rng.Unit() < 0.5f) patch.What = null;
        var (fed, due) = Pace(k.Kind);
        k.Fed = fed;
        k.Due ??= due;
    }

    // --- In the arms ----------------------------------------------------------------------------

    /// <summary>The one the eyes meet, and how far it is. Raft-local.</summary>
    internal (Kept what, float far)? Seen(Vector3 eyes, Vector3 look)
    {
        (Kept, float)? best = null;
        float least = Reach;
        foreach (var k in All)
        {
            float half = k.Kind == AnimalKind.Goat ? 0.45f : 0.16f;
            var body = k.At + Vector3.UnitY * (k.Kind == AnimalKind.Goat ? 0.5f : 0.2f);
            float along = Vector3.Dot(body - eyes, look);
            if (along < 0 || along - half > least || Vector3.Distance(eyes + look * along, body) > half + 0.12f) continue;
            (best, least) = ((k, MathF.Max(0, along - half)), along - half);
        }
        return best;
    }

    /// <summary>Off an island: held by a net, or a goat that has eaten from the hand.</summary>
    public static bool Lets(Animal a) => a.Kind is AnimalKind.Goat or AnimalKind.Hen && (a.State == AnimalState.Snared || a.Kind == AnimalKind.Goat && a.Fed > 0);

    internal bool Lift(Animal a)
    {
        if (Arms != null || !Lets(a) || !world.Fauna.Animals.Remove(a)) return false;
        Arms = new() { Id = world.NewId(), Kind = a.Kind, Coat = a.Id % 4 };
        world.Events.Enqueue(new(GameEventKind.Lifted, Count: Arms.Id));
        return true;
    }

    internal bool Touch(Kept k)
    {
        if (Arms != null || !All.Contains(k)) return false;
        if (k.Milky)
        {
            k.Due = null;
            world.Events.Enqueue(new(GameEventKind.GoatMilked));
            world.Give(Item.Milk, 1);
            return true;
        }
        All.Remove(k);
        (Arms, k.State, k.Velocity) = (k, AnimalState.Graze, Vector2.Zero);
        world.Events.Enqueue(new(GameEventKind.Lifted, Count: k.Id));
        return true;
    }

    /// <summary>Down on the deck in front of the player, or at their feet. Ashore it is free again.</summary>
    internal bool SetDown(Vector2 view)
    {
        if (Arms is not { } k) return false;
        var body = world.Player;
        if (body.Ashore)
        {
            var p = world.Island.Collide(Flat(body.Ground) + view * 0.9f, 0.35f);
            // The number tells the coat: it keeps the one it had.
            int id = world.Fauna.Animals.Max(a => a.Id) + 1;
            world.Fauna.Animals.Add(new() { Id = id + ((k.Coat - id) % 4 + 4) % 4, Kind = k.Kind, State = AnimalState.Graze, Timer = 6, Position = new(p.X, world.Island.HeightAt(p.X, p.Y), p.Y) });
            Arms = null;
            world.Events.Enqueue(new(GameEventKind.SetDown));
            return true;
        }
        if (body.Swimming || !body.Carried || All.Count >= Most) { world.Events.Enqueue(new(body.Aboard && All.Count >= Most ? GameEventKind.HerdFull : GameEventKind.NotHere)); return false; }
        var ahead = Vector3.Transform(new Vector3(view.X, 0, view.Y), Quaternion.Inverse(world.Raft.Rotation));
        int level = Raft.LevelOf(body.Feet.Y + 0.1f);
        foreach (float d in new[] { 0.8f, 0.5f, 0.2f, 0 })
        {
            var p = body.OnRaft + new Vector2(ahead.X, ahead.Z) * d;
            if (!world.Raft.IsFloor(p, level) || world.Raft.Clearance(p, level * Raft.Storey) < k.Girth || world.Raft.WallBetween(body.OnRaft, p, level * Raft.Storey, k.Girth, shut: true)) continue;
            k.At = new(p.X, level * Raft.Storey, p.Y);
            Drop(k);
            world.Events.Enqueue(new(GameEventKind.SetDown, Count: k.Id));
            return true;
        }
        world.Events.Enqueue(new(GameEventKind.NotHere));
        return false;
    }

    void Drop(Kept k)
    {
        (k.State, k.Timer) = (AnimalState.Graze, 2);
        All.Add(k);
        Arms = null;
        world.Goals.Reach(Goal.Herd);
    }

    /// <summary>The player passes out: the animal finds its own way aboard.</summary>
    internal void Rescue() { if (Arms is { } k) { k.At = Vector3.Zero; Drop(k); } }

    internal void Stage(AnimalKind kind, Vector3 at, float fed, float? due) => All.Add(new() { Id = world.NewId(), Kind = kind, Coat = All.Count, At = at, Fed = fed, Due = due });
    internal void StageArms(AnimalKind kind) => Arms = new() { Id = world.NewId(), Kind = kind };

    // --- Save -----------------------------------------------------------------------------------

    internal SaveData.HerdData Save() => new([.. All.Select(k => k.Save())], Arms?.Save(), [.. Eggs]);
    internal void Load(SaveData.HerdData d)
    {
        All.AddRange(d.All.Select(Kept.Load));
        Arms = d.Arms == null ? null : Kept.Load(d.Arms);
        Eggs.AddRange(d.Eggs);
    }
}
