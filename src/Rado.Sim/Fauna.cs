using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

public enum AnimalKind { Ray, Gull, Turtle, Whale, Goat, Crab, Parrot, Boar, Hen }

/// <summary>They take turns passing by.</summary>
public enum WhaleKind { Humpback, Sperm, Blue, Orca }

public enum AnimalState { Swim, Leap, Circle, ToCrate, OnCrate, ToRaft, OnRaft, Away, Graze, Walk, Come, Flee, Fly, Warn, Charge, Dead, Snared, Eat }

public sealed class Animal
{
    public required int Id { get; init; }
    public required AnimalKind Kind { get; init; }
    public AnimalState State { get; set; }
    public Vector3 Position { get; set; }
    public Vector3 Velocity { get; set; }
    /// <summary>Place on its circle around the raft (radians).</summary>
    public float Angle { get; set; }
    public float Timer { get; set; }
    public int? Crate { get; set; }
    /// <summary>Raft-local perch.</summary>
    public Vector3 Perch { get; set; }
    /// <summary>The bed a gull is after.</summary>
    public Fixture? Prey { get; set; }
    public int Fed { get; set; }
    /// <summary>Strength of the blows it has taken.</summary>
    public int Wounds { get; set; }
    /// <summary>Arrows it carries, found again with the meat. Not saved.</summary>
    public List<Item> Shafts { get; } = [];
    /// <summary>Where the turtle leads, or where a goat or a crab goes.</summary>
    public Vector3? Goal { get; set; }
    public WhaleKind Whale { get; set; }
    public bool Tame => Fed >= Fauna.MealsToTame;
}

/// <summary>
/// Every animal tells the player something (SPEC 5.8).
/// Rays leap when a storm is coming. Gulls sit on barrels, and vanish at night and before a storm.
/// The turtle swims back and forth between the raft and the nearest wreck still worth a visit. The whale only passes.
/// </summary>
public sealed class Fauna(World world)
{
    public const int MealsToTame = 5;
    const int Rays = 2, Gulls = 4;
    const float WhaleDepth = -9f;
    /// <summary>Speed, and depth of the body when it comes up to breathe: the back just breaks the surface.</summary>
    static (float speed, float breath) Manner(WhaleKind k) => k switch { WhaleKind.Sperm => (2.1f, -1.15f), WhaleKind.Blue => (2.6f, -1.35f), WhaleKind.Orca => (3.4f, -0.8f), _ => (2.4f, -1.0f) };
    const float RayDepth = 2.0f, FleeDistance = 0.9f;
    /// <summary>A raid on the beds now and then: one shoos the bird by walking up to it, a scarecrow keeps it away.</summary>
    const float ScareDistance = 2.0f, RaidSeconds = 16;
    public const float ScarecrowReach = 5;
    internal float RaidIn = 90;

    /// <summary>Plants under the open sky that no scarecrow watches.</summary>
    public IEnumerable<Fixture> Exposed => world.Raft.Fixtures.Where(f => f.IsBed && f.Jobs.Any(j => j.What != null) && !world.Raft.IsSheltered(f) && !world.Raft.All(Station.Scarecrow).Any(s => Vector3.Distance(s.At, f.At) < ScarecrowReach));

    public List<Animal> Animals { get; } = [];

    internal void Step(float dt, Rng rng, Vector2 player)
    {
        while (Animals.Count(a => a.Kind == AnimalKind.Ray) < Rays) Animals.Add(Spawn(AnimalKind.Ray, rng));
        while (Animals.Count(a => a.Kind == AnimalKind.Gull) < Gulls) Animals.Add(Spawn(AnimalKind.Gull, rng));
        if (Animals.All(a => a.Kind != AnimalKind.Turtle)) Animals.Add(Spawn(AnimalKind.Turtle, rng));
        if (Animals.All(a => a.Kind != AnimalKind.Whale)) Animals.Add(Spawn(AnimalKind.Whale, rng));
        RaidIn -= dt;
        var sea = world.Sea;
        foreach (var a in Animals)
            switch (a.Kind)
            {
                case AnimalKind.Ray: StepRay(a, dt, rng); a.Position = sea.Offshore(a.Position, 19); break;
                case AnimalKind.Gull: StepGull(a, dt, rng, player); break;
                case AnimalKind.Turtle: StepTurtle(a, dt); a.Position = sea.Offshore(a.Position, 22); break;
                case AnimalKind.Whale: StepWhale(a, dt, rng); if (a.State != AnimalState.Away) a.Position = sea.Offshore(a.Position, 38); break;
            }
    }

    Animal Spawn(AnimalKind kind, Rng rng)
    {
        float angle = rng.Range(0, MathF.Tau);
        var dir = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        bool ray = kind == AnimalKind.Ray;
        if (kind is AnimalKind.Turtle or AnimalKind.Whale)
            return new Animal
            {
                Id = Animals.Max(x => x.Id) + 1, Kind = kind, State = kind == AnimalKind.Whale ? AnimalState.Away : AnimalState.Swim, Angle = angle, Timer = kind == AnimalKind.Whale ? rng.Range(240, 420) : 0,
                Position = world.Raft.Position + (kind == AnimalKind.Whale ? new Vector3(0, -200, 0) : dir * 14 + new Vector3(0, -3, 0)),
            };
        return new Animal
        {
            Id = Animals.Count == 0 ? 1 : Animals.Max(x => x.Id) + 1,
            Kind = kind, State = ray ? AnimalState.Swim : AnimalState.Circle, Angle = angle, Timer = rng.Range(15, 70),
            Position = world.Raft.Position + dir * (ray ? 12 : 50) + new Vector3(0, ray ? -RayDepth : 14, 0),
        };
    }

    // --- Rays ---------------------------------------------------------------------------------

    void StepRay(Animal a, float dt, Rng rng)
    {
        var raft = world.Raft.Position;
        float surface = world.Waves.HeightAt(a.Position.X, a.Position.Z, world.WaveTime);
        if (a.State == AnimalState.Leap)
        {
            a.Velocity += new Vector3(0, -9.81f * dt, 0);
            a.Position += a.Velocity * dt;
            if (a.Velocity.Y < 0 && a.Position.Y < surface - 0.8f)
            {
                a.State = AnimalState.Swim;
                world.Events.Enqueue(new(GameEventKind.Splash));
            }
            return;
        }
        bool nervous = world.Weather.StormSoon;
        float radius = nervous ? 9f : 3.2f + a.Id % 2 * 2.2f;
        a.Angle += dt * (nervous ? 0.32f : 0.24f);
        var target = new Vector3(raft.X + MathF.Cos(a.Angle) * radius, surface - RayDepth, raft.Z + MathF.Sin(a.Angle) * radius);
        Steer(a, target, 3.2f, 1.4f, dt, Carry);
        a.Timer -= dt;
        if (!nervous) { a.Timer = MathF.Max(a.Timer, rng.Range(1, 9)); return; }
        if (a.Timer > 0) return;
        a.Timer = rng.Range(7, 16);
        a.State = AnimalState.Leap;
        var flat = new Vector3(a.Velocity.X, 0, a.Velocity.Z);
        flat = flat.LengthSquared() > 0.01f ? Vector3.Normalize(flat) * 3.2f : Vector3.UnitX * 3.2f;
        a.Velocity = flat + new Vector3(0, 8.4f, 0);
        world.Events.Enqueue(new(GameEventKind.RayLeapt));
    }

    // --- Turtle and whale -----------------------------------------------------------------------

    /// <summary>Nearest wreck with something left in it.</summary>
    public Wreck? Goal()
    {
        var p = world.Raft.Position;
        return world.Wrecks.Near(p.X, p.Z, 260).Where(w => Enumerable.Range(0, w.Caches.Count).Any(i => !world.Reef.IsTaken(World.CacheId(w, i))))
            .OrderBy(w => Vector3.DistanceSquared(w.Position, p)).FirstOrDefault();
    }

    /// <summary>Swims from the raft toward the wreck, then comes back for whoever did not follow.</summary>
    void StepTurtle(Animal a, float dt)
    {
        var raft = world.Raft.Position;
        var body = world.Player;
        a.Timer -= dt;
        if (a.Timer <= 0) { a.Timer = 5; a.Goal = Goal()?.Position; }
        var here = body.Swimming ? body.Head : raft;
        Vector3 target;
        if (a.Goal is { } goal && Flat(goal - raft) > 14)
        {
            var way = goal - raft;
            way.Y = 0;
            way = Vector3.Normalize(way);
            float reach = MathF.Min(24, Flat(goal - raft));
            // State: Swim goes out, Circle comes back.
            if (a.State == AnimalState.Swim && Flat(a.Position - here) > reach) a.State = AnimalState.Circle;
            else if (a.State != AnimalState.Swim && Flat(a.Position - here) < 7) a.State = AnimalState.Swim;
            target = a.State == AnimalState.Swim ? here + way * (reach + 6) : here + way * 5;
        }
        else
        {
            a.Angle += dt * 0.16f;
            target = here + new Vector3(MathF.Cos(a.Angle), 0, MathF.Sin(a.Angle)) * (world.Raft.Radius + 5);
        }
        target.Y = -2.6f - 1.2f * MathF.Sin(a.Angle * 3);
        Steer(a, target, a.State == AnimalState.Circle ? 1.6f : 1.15f, 0.8f, dt, Carry);
    }

    static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    /// <summary>Every ten minutes or so it crosses the clear water beside the raft, and leaves.</summary>
    void StepWhale(Animal a, float dt, Rng rng)
    {
        a.Timer -= dt;
        var raft = world.Raft.Position;
        if (a.State == AnimalState.Away)
        {
            if (a.Timer > 0) return;
            a.Angle = rng.Range(0, MathF.Tau);
            a.Whale = (WhaleKind)(((int)a.Whale + rng.Int(1, 4)) % 4); // never the same twice in a row
            var dir = new Vector3(MathF.Cos(a.Angle), 0, MathF.Sin(a.Angle));
            var side = new Vector3(-dir.Z, 0, dir.X) * (world.Raft.Radius + 14) * (rng.Unit() < 0.5f ? 1 : -1);
            (a.State, a.Position, a.Velocity, a.Timer) = (AnimalState.Swim, raft - dir * 95 + side + new Vector3(0, WhaleDepth, 0), dir * Manner(a.Whale).speed, 80);
            return;
        }
        var ahead = new Vector3(MathF.Cos(a.Angle), 0, MathF.Sin(a.Angle));
        float left = Vector3.Dot(a.Position - raft, ahead);
        if (left > -45 && a.State == AnimalState.Swim) { a.State = AnimalState.Circle; world.Events.Enqueue(new(GameEventKind.WhalePasses)); }
        // It rises to breathe as it passes, then sinks into the blue.
        float y = left < -20 ? WhaleDepth : left < 25 ? Manner(a.Whale).breath : -16f;
        y = MathF.Max(y, Seabed.HeightAt(a.Position.X, a.Position.Z) + 3);
        Steer(a, a.Position + ahead * 20 + new Vector3(0, (y - a.Position.Y) * 1.4f, 0), Manner(a.Whale).speed, 0.5f, dt, Carry);
        if (left < 95 && a.Timer > 0) return;
        (a.State, a.Timer, a.Position) = (AnimalState.Away, rng.Range(520, 840), raft + new Vector3(0, -200, 0));
    }

    // --- Gulls --------------------------------------------------------------------------------

    void StepGull(Animal a, float dt, Rng rng, Vector2 player)
    {
        bool hide = !world.IsDaylight || world.Weather.StormSoon || world.Weather.Now == WeatherKind.Storm;
        if (hide) (a.State, a.Crate, a.Prey) = (AnimalState.Away, null, null);
        else if (a.State == AnimalState.Away) { a.State = AnimalState.Circle; a.Timer = rng.Range(20, 60); }

        var raft = world.Raft.Position;
        var around = new Vector3(MathF.Cos(a.Angle), 0, MathF.Sin(a.Angle));
        a.Timer -= dt;
        switch (a.State)
        {
            case AnimalState.Away:
                Steer(a, raft + around * 260 + new Vector3(0, 45, 0), 11f, 1.2f, dt);
                break;

            case AnimalState.Circle:
                a.Angle += dt * 0.27f;
                float height = 9 + a.Id % 3 * 2.5f;
                Steer(a, raft + around * (16 + a.Id % 4 * 4) + new Vector3(0, height, 0), 8.5f, 1.5f, dt, Carry);
                if (a.Timer > 0) break;
                a.Timer = rng.Range(25, 60);
                if (RaidIn <= 0 && !world.Calm && !a.Tame && Exposed.OrderBy(_ => rng.Unit()).FirstOrDefault() is { } bed)
                {
                    RaidIn = rng.Range(110, 220);
                    (a.Prey, a.State, a.Perch) = (bed, AnimalState.ToRaft, bed.At + Vector3.UnitY * bed.Bulk.High);
                    break;
                }
                var crate = world.Debris.Where(d => d.Kind == DebrisKind.Barrel && !d.Hooked && Animals.All(o => o.Crate != d.Id))
                    .OrderBy(d => Vector3.DistanceSquared(d.Position, raft)).FirstOrDefault(d => Vector3.Distance(d.Position, raft) < 130);
                if (crate != null && rng.Unit() < 0.7f) { a.State = AnimalState.ToCrate; a.Crate = crate.Id; }
                else if (world.Weather.Look.Wind < 0.7f)
                {
                    // Lands as far from the player as the raft allows.
                    var h = world.Raft.Tiles.Where(t => world.Raft.IsOpen(new(t.Key, 0))).Select(t => t.Key.ToLocal())
                        .OrderByDescending(l => Vector2.DistanceSquared(l, player)).Cast<Vector2?>().FirstOrDefault();
                    if (h is { } l) { a.Perch = new Vector3(l.X, 0, l.Y); a.State = AnimalState.ToRaft; }
                }
                break;

            case AnimalState.ToCrate or AnimalState.OnCrate:
                var c = world.Debris.FirstOrDefault(d => d.Id == a.Crate);
                if (c is null or { Hooked: true }) { TakeOff(a, rng); break; }
                var top = c.Position + new Vector3(0, 0.29f, 0);
                if (a.State == AnimalState.OnCrate)
                {
                    (a.Position, a.Velocity) = (top, new Vector3(c.Velocity.X, 0, c.Velocity.Y));
                    if (a.Timer <= 0) TakeOff(a, rng);
                }
                else if (Land(a, top, dt)) { a.State = AnimalState.OnCrate; a.Timer = rng.Range(90, 200); }
                break;

            case AnimalState.ToRaft or AnimalState.OnRaft:
                var spot = world.Raft.LocalToWorld(a.Perch);
                float near = Vector2.Distance(player, new Vector2(a.Perch.X, a.Perch.Z));
                if (a.State == AnimalState.ToRaft)
                {
                    if (Land(a, spot, dt, Carry)) { a.State = AnimalState.OnRaft; a.Timer = a.Prey != null ? RaidSeconds : 25; if (a.Prey != null) world.Events.Enqueue(new(GameEventKind.GullOnCrops)); }
                    break;
                }
                (a.Position, a.Velocity) = (spot, Vector3.Zero);
                if (a.Prey is { } prey)
                {
                    var meal = prey.Jobs.FirstOrDefault(j => j.What != null);
                    if (meal == null || !world.Raft.Fixtures.Contains(prey) || near < ScareDistance) TakeOff(a, rng);
                    else if (a.Timer <= 0)
                    {
                        meal.What = null;
                        world.Events.Enqueue(new(GameEventKind.GullAteCrop));
                        TakeOff(a, rng);
                    }
                    break;
                }
                if (near < FleeDistance && !a.Tame) { TakeOff(a, rng); break; }
                if (a.Timer > 0) break;
                if (a.Tame)
                {
                    Item[] gifts = [Item.Leaf, Item.Plastic, Item.Scrap, Item.Seaweed];
                    var gift = gifts[rng.Int(0, gifts.Length)];
                    if (world.Inventory.Add(gift) == 0) world.Events.Enqueue(new(GameEventKind.GullGift, gift, 1));
                }
                else if (near > 1.6f && !world.Calm && world.Inventory.TryTake([(Item.Potato, 1)]))
                    world.Events.Enqueue(new(GameEventKind.GullStole));
                TakeOff(a, rng);
                break;
        }
    }

    static void TakeOff(Animal a, Rng rng)
    {
        (a.State, a.Crate, a.Prey) = (AnimalState.Circle, null, null);
        a.Timer = rng.Range(60, 150);
        a.Velocity = new Vector3(a.Velocity.X, 3.5f, a.Velocity.Z);
    }

    static bool Land(Animal a, Vector3 target, float dt, Vector3 carry = default)
    {
        float d = Vector3.Distance(a.Position, target);
        // From far away, aim above the perch so the bird comes down on it instead of skimming the waves.
        Steer(a, target + new Vector3(0, MathF.Min(6, d * 0.35f), 0), MathF.Min(9, 1.2f + d * 1.1f), 3.5f, dt, carry);
        return d < 0.45f;
    }

    /// <summary>What follows the raft moves with it: speeds are relative.</summary>
    Vector3 Carry => new(world.Raft.Velocity.X, 0, world.Raft.Velocity.Y);

    internal static void Steer(Animal a, Vector3 target, float speed, float agility, float dt, Vector3 carry = default)
    {
        var to = target - a.Position;
        float d = to.Length();
        var wish = d > 1e-3f ? to / d * MathF.Min(speed, d * 2.5f) : Vector3.Zero;
        a.Velocity = Vector3.Lerp(a.Velocity, wish + carry, MathF.Min(1, dt * agility));
        a.Position += a.Velocity * dt;
    }

    public bool Feed(Animal gull)
    {
        if (gull is not { Kind: AnimalKind.Gull, State: AnimalState.OnRaft } || gull.Tame) return false;
        if (world.GullFood is not { } meal || !world.Inventory.TryTake([(meal, 1)])) { world.Events.Enqueue(new(GameEventKind.CannotAfford)); return false; }
        gull.Fed++;
        gull.Timer = 25;
        world.Events.Enqueue(new(gull.Tame ? GameEventKind.GullTamed : GameEventKind.GullFed, null, gull.Fed));
        return true;
    }
}
