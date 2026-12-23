using System.Numerics;

namespace Rado.Sim;

/// <summary>
/// Who lives on the island. Goats run from whoever runs, and come to whoever stands still with something to eat: then they give milk.
/// Hens run off cackling. Crabs scuttle to their hole. Parrots fly from palm to palm.
/// </summary>
public sealed class LandLife(World world)
{
    /// <summary>Who lives there depends on the island.</summary>
    static (int goats, int crabs, int parrots, int boars, int hens) Living(Island isle) => isle.Kind switch { IslandKind.Atoll => (0, 14, 2, 0, 2), IslandKind.Volcano => (3, 5, 2, 2, 2), _ => (4, 9, 5, isle.Wild ? 3 : 0, 4) };
    public const float MilkEvery = 420f, FeedReach = 2.1f, GrabReach = 1.6f;
    const float Near = 200f;
    long? _of;

    public static bool Lives(AnimalKind k) => k is AnimalKind.Goat or AnimalKind.Crab or AnimalKind.Parrot or AnimalKind.Boar or AnimalKind.Hen;

    internal void Step(float dt, Rng rng)
    {
        var isle = world.Island;
        var all = world.Fauna.Animals;
        if (_of != isle.Id) { if (_of != null) all.RemoveAll(a => Lives(a.Kind)); _of = isle.Id; }
        bool here = isle.Covers(world.Raft.Position.X, world.Raft.Position.Z, Near - Island.Reach);
        if (!here) { all.RemoveAll(a => Lives(a.Kind)); return; }
        if (!all.Any(a => Lives(a.Kind)))
        {
            var (goats, crabs, parrots, boars, hens) = Living(isle);
            for (int i = 0; i < goats; i++) Add(AnimalKind.Goat, isle.Somewhere(rng, 10, 26), rng);
            for (int i = 0; i < crabs; i++) Add(AnimalKind.Crab, isle.Somewhere(rng, 0.3f, 4), rng);
            for (int i = 0; i < boars; i++) Add(AnimalKind.Boar, isle.Somewhere(rng, 13, 30), rng);
            for (int i = 0; i < hens; i++) Add(AnimalKind.Hen, isle.Somewhere(rng, 4, 16), rng);
            for (int i = 0; i < parrots; i++)
            {
                int palm = i * 7 % isle.Palms.Count;
                if (isle.IsFelled(Island.PalmId + palm)) continue;
                Add(AnimalKind.Parrot, Perch(palm), rng).Crate = palm;
            }
        }
        foreach (var a in all)
            switch (a.Kind)
            {
                case AnimalKind.Goat: StepGoat(a, dt, rng); break;
                case AnimalKind.Crab: StepCrab(a, dt, rng); break;
                case AnimalKind.Parrot: StepParrot(a, dt, rng); break;
                case AnimalKind.Boar: StepBoar(a, dt, rng); break;
                case AnimalKind.Hen: StepHen(a, dt, rng); break;
            }
    }

    Animal Add(AnimalKind kind, Vector3 at, Rng rng)
    {
        var all = world.Fauna.Animals;
        var a = new Animal { Id = all.Count == 0 ? 1 : all.Max(x => x.Id) + 1, Kind = kind, State = AnimalState.Graze, Position = at, Timer = rng.Range(2, 20), Angle = 0 };
        all.Add(a);
        return a;
    }

    Vector3 Perch(int palm) => world.Island.Palms[palm].Crown + new Vector3(0, 0.12f, 0);
    float ToPlayer(Animal a) => world.Player.Ashore ? Vector3.Distance(a.Position, world.Player.Ground) : float.MaxValue;
    float Pace => new Vector2(world.Player.Velocity.X, world.Player.Velocity.Z).Length();

    /// <summary>What a goat would eat from the bag.</summary>
    public Item? GoatFood => new[] { Item.Beet, Item.Potato, Item.Banana, Item.Leaf }.Where(i => world.Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    // --- Goats ----------------------------------------------------------------------------------

    void StepGoat(Animal a, float dt, Rng rng)
    {
        a.Timer -= dt;
        a.Angle = MathF.Max(0, a.Angle - dt); // seconds before the next milk
        if (a.State == AnimalState.Snared) { Struggle(a, rng); return; }
        float d = ToPlayer(a);
        bool tame = a.Fed > 0;
        if (a.State != AnimalState.Flee && !tame && (d < 6 && Pace > 1.2f || d < 1.2f && Pace > 0.4f))
        {
            a.State = AnimalState.Flee;
            a.Timer = rng.Range(2.5f, 4);
            var away = a.Position - world.Player.Ground;
            a.Goal = a.Position + Vector3.Normalize(new Vector3(away.X + rng.Range(-1, 1), 0, away.Z + rng.Range(-1, 1))) * 14;
        }
        else if (a.State is AnimalState.Graze or AnimalState.Walk && d < (tame ? 14 : 9) && d > 1.7f && (tame || Pace < 0.3f) && a.Angle <= 0 && GoatFood != null) a.State = AnimalState.Come;
        switch (a.State)
        {
            case AnimalState.Come:
                if (d > 16 || GoatFood == null || a.Angle > 0) { Rest(a, rng); break; }
                if (d > 1.6f) Walk(a, world.Player.Ground, tame ? 1.7f : 0.9f, dt, rng); else a.Velocity = Vector3.Zero;
                break;
            case AnimalState.Flee:
                if (a.Timer <= 0 || !Walk(a, a.Goal ?? a.Position, 5.0f, dt, rng)) Rest(a, rng);
                break;
            case AnimalState.Walk:
                if (a.Timer <= 0 || !Walk(a, a.Goal ?? a.Position, 0.8f, dt, rng)) Rest(a, rng);
                break;
            default:
                a.Velocity = Vector3.Zero;
                if (a.Timer > 0) break;
                (a.State, a.Timer, a.Goal) = (AnimalState.Walk, rng.Range(6, 16), world.Island.Somewhere(rng, 7, 30));
                break;
        }
    }

    static void Rest(Animal a, Rng rng) => (a.State, a.Timer, a.Velocity) = (AnimalState.Graze, rng.Range(5, 18), Vector3.Zero);

    /// <summary>One step on the ground. False when arrived or stopped by the sea.</summary>
    bool Walk(Animal a, Vector3 goal, float speed, float dt, Rng rng)
    {
        var to = new Vector2(goal.X - a.Position.X, goal.Z - a.Position.Z);
        if (to.Length() < 0.4f) return false;
        var v = Vector2.Lerp(new Vector2(a.Velocity.X, a.Velocity.Z), Vector2.Normalize(to) * speed, MathF.Min(1, dt * 4));
        var next = world.Island.Collide(new Vector2(a.Position.X, a.Position.Z) + v * dt, 0.35f);
        float y = world.Island.HeightAt(next.X, next.Y);
        if (y < 0.35f) return false;
        a.Velocity = new Vector3(v.X, 0, v.Y);
        a.Position = new Vector3(next.X, y, next.Y);
        return true;
    }

    /// <summary>She would take something from the hand.</summary>
    public bool WillEat(Animal a) => a is { Kind: AnimalKind.Goat, Angle: <= 0, State: not AnimalState.Snared } && GoatFood != null;

    /// <summary>A handful of something green, and she lets herself be milked.</summary>
    public bool Feed(Animal goat)
    {
        if (goat is not { Kind: AnimalKind.Goat } || goat.Angle > 0) return false;
        if (GoatFood is not { } meal || !world.Inventory.TryTake([(meal, 1)])) { world.Events.Enqueue(new(GameEventKind.CannotAfford)); return false; }
        goat.Fed++;
        goat.Angle = MilkEvery;
        world.Events.Enqueue(new(GameEventKind.GoatMilked));
        world.Give(Item.Milk, 1);
        return true;
    }

    // --- Hens, and the net ----------------------------------------------------------------------

    void StepHen(Animal a, float dt, Rng rng)
    {
        a.Timer -= dt;
        if (a.State == AnimalState.Snared) { Struggle(a, rng); return; }
        float d = ToPlayer(a);
        if (a.State != AnimalState.Flee && (d < 4.5f && Pace > 1.2f || d < 1.9f)) Scatter(a, rng);
        switch (a.State)
        {
            case AnimalState.Flee:
                // This way, then that way.
                if (a.Timer <= 0 || !Walk(a, a.Goal ?? a.Position, 3.3f, dt, rng)) { if (d < 5) Scatter(a, rng); else Peck(a, rng); }
                break;
            case AnimalState.Walk:
                if (a.Timer <= 0 || !Walk(a, a.Goal ?? a.Position, 0.6f, dt, rng)) Peck(a, rng);
                break;
            default:
                a.Velocity = Vector3.Zero;
                if (a.Timer <= 0) (a.State, a.Timer, a.Goal) = (AnimalState.Walk, 5, a.Position + new Vector3(rng.Range(-2.5f, 2.5f), 0, rng.Range(-2.5f, 2.5f)));
                break;
        }
    }

    static void Peck(Animal a, Rng rng) => (a.State, a.Timer, a.Velocity) = (AnimalState.Graze, rng.Range(1.5f, 6), Vector3.Zero);

    void Scatter(Animal a, Rng rng)
    {
        var away = a.Position - world.Player.Ground;
        float way = MathF.Atan2(away.Z, away.X) + rng.Range(-0.9f, 0.9f);
        (a.State, a.Timer, a.Goal) = (AnimalState.Flee, rng.Range(0.8f, 1.6f), a.Position + new Vector3(MathF.Cos(way), 0, MathF.Sin(way)) * 9);
    }

    /// <summary>Seconds before an animal gets out from under the net, and how long a boar needs to tear it.</summary>
    public const float Holds = 45, Tears = 4.5f;

    void Struggle(Animal a, Rng rng)
    {
        a.Velocity = Vector3.Zero;
        if (a.Timer > 0) return;
        world.Events.Enqueue(new(GameEventKind.NetTorn));
        if (a.Kind == AnimalKind.Hen) { Scatter(a, rng); return; }
        var away = a.Position - world.Player.Ground;
        (a.State, a.Timer, a.Goal) = (AnimalState.Flee, 4, a.Position + Vector3.Normalize(away with { Y = 0 } + new Vector3(0.01f, 0, 0)) * 14);
    }

    /// <summary>A net on its way, open wide. It closes on the first animal it meets.</summary>
    internal bool Snare(Vector3 from, Vector3 to)
    {
        foreach (var a in world.Fauna.Animals)
        {
            if (a.Kind is not (AnimalKind.Goat or AnimalKind.Hen or AnimalKind.Boar) || a.State is AnimalState.Away or AnimalState.Dead or AnimalState.Snared) continue;
            if (World.Gap(from, to, a.Position + Vector3.UnitY * 0.4f) > 0.95f) continue;
            if (a.Kind == AnimalKind.Boar) { Warn(a, Tears); world.Events.Enqueue(new(GameEventKind.NetTorn)); return true; }
            (a.State, a.Timer, a.Velocity) = (AnimalState.Snared, Holds, Vector3.Zero);
            world.Events.Enqueue(new(GameEventKind.Snared));
            return true;
        }
        return false;
    }

    // --- Crabs ----------------------------------------------------------------------------------

    void StepCrab(Animal a, float dt, Rng rng)
    {
        a.Timer -= dt;
        float d = ToPlayer(a);
        switch (a.State)
        {
            case AnimalState.Away: // in its hole
                if (a.Timer > 0 || d < 5) break;
                if (a.Goal is null) a.Position = world.Island.Somewhere(rng, 0.3f, 4);
                Rest(a, rng);
                break;
            case AnimalState.Flee:
                if (a.Timer <= 0) { (a.State, a.Timer, a.Velocity) = (AnimalState.Away, rng.Range(9, 16), Vector3.Zero); break; }
                Scuttle(a, 2.3f, dt);
                break;
            case AnimalState.Walk:
                Scuttle(a, 0.5f, dt);
                if (d < 3) Startle(a, rng); else if (a.Timer <= 0) Rest(a, rng);
                break;
            default:
                a.Velocity = Vector3.Zero;
                if (d < 3) Startle(a, rng);
                else if (a.Timer <= 0) { a.State = AnimalState.Walk; a.Timer = rng.Range(1, 4); a.Goal = Along(a, rng.Unit() < 0.5f ? 1 : -1); }
                break;
        }
    }

    void Startle(Animal a, Rng rng)
    {
        a.State = AnimalState.Flee;
        a.Timer = rng.Range(2.2f, 3.6f);
        var side = Along(a, 1);
        var away = a.Position - world.Player.Ground;
        a.Goal = Vector3.Dot(side - a.Position, away) >= 0 ? side : Along(a, -1);
    }

    /// <summary>A point far along the beach: crabs do not climb.</summary>
    Vector3 Along(Animal a, float way)
    {
        var o = new Vector2(a.Position.X, a.Position.Z) - world.Island.Centre;
        return a.Position + new Vector3(-o.Y, 0, o.X) / MathF.Max(1, o.Length()) * way * 12;
    }

    void Scuttle(Animal a, float speed, float dt)
    {
        var to = (a.Goal ?? a.Position) - a.Position;
        to.Y = 0;
        var v = to.LengthSquared() > 0.01f ? Vector3.Normalize(to) * speed : Vector3.Zero;
        var next = world.Island.Collide(new Vector2(a.Position.X + v.X * dt, a.Position.Z + v.Z * dt), 0.12f);
        // Stays between the wet sand and the first palms.
        float inland = world.Island.Inland(next.X, next.Y);
        // On a ring, never into the pass nor the lagoon: it stops there.
        if (world.Island.Kind == IslandKind.Atoll && inland < 0.1f) { a.Velocity = Vector3.Zero; return; }
        if (inland is < 0.1f or > 6)
        {
            var o = Vector2.Normalize(next - world.Island.Centre);
            next += o * (inland - Math.Clamp(inland, 0.1f, 6));
        }
        a.Velocity = v;
        a.Position = new Vector3(next.X, world.Island.HeightAt(next.X, next.Y), next.Y);
    }

    public bool Catch(Animal crab, Rng rng)
    {
        if (crab is not { Kind: AnimalKind.Crab } || crab.State == AnimalState.Away) return false;
        (crab.State, crab.Timer, crab.Goal, crab.Velocity) = (AnimalState.Away, rng.Range(200, 340), null, Vector3.Zero);
        world.Give(Item.Crab, 1);
        return true;
    }

    // --- Boars ----------------------------------------------------------------------------------

    /// <summary>What it takes before it falls: four thrusts of the first spear, three arrows.</summary>
    public const int BoarLife = 8;
    public const float BoarSees = 9, CarveReach = 2.0f;
    const float Gives = 22, Gallop = 6.6f, Turns = 0.4f, Blow = 16;

    /// <summary>Close enough for a blow, and still on its feet.</summary>
    public bool Threat => world.Player.Ashore && world.Fauna.Animals.Any(a => a is { Kind: AnimalKind.Boar, State: not (AnimalState.Dead or AnimalState.Away) } && ToPlayer(a) < 3);

    /// <summary>
    /// It minds its own business until someone comes close. Then it faces them and scrapes the ground, and launches itself: it hardly turns,
    /// so one steps aside or puts a trunk in the way. A blow in the middle of the charge stops it.
    /// </summary>
    void StepBoar(Animal a, float dt, Rng rng)
    {
        a.Timer -= dt;
        float d = ToPlayer(a);
        switch (a.State)
        {
            case AnimalState.Away: break;
            case AnimalState.Dead:
                a.Velocity = Vector3.Zero;
                if (a.Timer <= 0) a.State = AnimalState.Away;
                break;
            case AnimalState.Warn:
                a.Velocity = Vector3.Zero;
                if (world.Calm || d > Gives) { Rest(a, rng); break; }
                if (a.Timer > 0) break;
                (a.State, a.Timer) = (AnimalState.Charge, 2.6f);
                world.Events.Enqueue(new(GameEventKind.BoarCharges));
                break;
            case AnimalState.Charge: Rush(a, d, dt, rng); break;
            case AnimalState.Flee:
                if (a.Timer <= 0 || !Walk(a, a.Goal ?? a.Position, 5.4f, dt, rng)) Rest(a, rng);
                break;
            default:
                // One can come closer on tiptoe.
                if (!world.Calm && d < (a.Wounds > 0 ? Gives : Pace > 1.2f ? BoarSees : BoarSees * 0.55f)) { Warn(a, 1.1f); world.Events.Enqueue(new(GameEventKind.BoarWarns)); break; }
                if (a.State == AnimalState.Walk) { if (a.Timer <= 0 || !Walk(a, a.Goal ?? a.Position, 0.9f, dt, rng)) Rest(a, rng); break; }
                a.Velocity = Vector3.Zero;
                if (a.Timer <= 0) (a.State, a.Timer, a.Goal) = (AnimalState.Walk, rng.Range(5, 13), world.Island.Somewhere(rng, 10, 32));
                break;
        }
    }

    static void Warn(Animal a, float seconds) => (a.State, a.Timer, a.Velocity) = (AnimalState.Warn, seconds, Vector3.Zero);

    void Rush(Animal a, float d, float dt, Rng rng)
    {
        var at = new Vector2(a.Position.X, a.Position.Z);
        var to = new Vector2(world.Player.Ground.X, world.Player.Ground.Z) - at;
        var v = new Vector2(a.Velocity.X, a.Velocity.Z);
        float speed = v.Length();
        var h = speed > 0.1f ? v / speed : to.LengthSquared() > 1e-4f ? Vector2.Normalize(to) : Vector2.UnitX;
        float off = Math.Clamp(MathF.Atan2(h.X * to.Y - h.Y * to.X, Vector2.Dot(h, to)), -Turns * dt, Turns * dt);
        h = new(h.X * MathF.Cos(off) - h.Y * MathF.Sin(off), h.X * MathF.Sin(off) + h.Y * MathF.Cos(off));
        speed = MathF.Min(Gallop, speed + 9 * dt);
        var next = at + h * speed * dt;
        var free = world.Island.Collide(next, 0.35f);
        float y = world.Island.HeightAt(free.X, free.Y);
        bool stunned = Vector2.Dot(free - next, h) < -0.01f;
        if (stunned || y < 0.2f || a.Timer <= 0 || d > Gives || Vector2.Dot(to, h) < 0 && d > 2.4f) { Warn(a, stunned ? 2.4f : rng.Range(1.0f, 1.6f)); return; }
        (a.Position, a.Velocity) = (new(free.X, y, free.Y), new(h.X * speed, 0, h.Y * speed));
        if (d > 0.95f || world.Player.Ground.Y > y + 1) return;
        world.Hurt(Blow, GameEventKind.Gored);
        world.Player.Knock(h);
        Warn(a, rng.Range(1.7f, 2.5f));
    }

    /// <summary>A thrust from close by, at the one in front.</summary>
    internal bool Struck(Vector3 eyes, Vector3 look, int strength)
    {
        if (!world.Player.Ashore) return false;
        Animal? best = null;
        float least = 2.8f;
        foreach (var a in Standing)
        {
            var body = a.Position + Vector3.UnitY * 0.45f;
            float along = Math.Clamp(Vector3.Dot(body - eyes, look), 0, 2.7f), far = Vector3.Distance(eyes, body) - 0.4f;
            if (far < least && Vector3.Distance(eyes + look * along, body) < 0.75f) (best, least) = (a, far);
        }
        if (best == null) return false;
        Wound(best, strength);
        return true;
    }

    IEnumerable<Animal> Standing => world.Fauna.Animals.Where(a => a is { Kind: AnimalKind.Boar, State: not (AnimalState.Dead or AnimalState.Away) });

    /// <summary>An arrow on its way. Returns the one it stops in.</summary>
    internal Animal? Pierced(Vector3 from, Vector3 to, int strength)
    {
        foreach (var a in Standing)
        {
            if (World.Gap(from, to, a.Position + Vector3.UnitY * 0.45f) > 0.46f) continue;
            Wound(a, strength);
            return a;
        }
        return null;
    }

    void Wound(Animal a, int strength)
    {
        a.Wounds += strength;
        if (a.Wounds >= BoarLife)
        {
            (a.State, a.Timer, a.Velocity) = (AnimalState.Dead, 240, Vector3.Zero);
            world.Events.Enqueue(new(GameEventKind.BoarSlain));
            return;
        }
        world.Events.Enqueue(new(GameEventKind.BoarHit));
        if (!world.Calm) { Warn(a, a.State == AnimalState.Charge ? 1.3f : 0.6f); return; }
        var away = a.Position - world.Player.Eyes;
        (a.State, a.Timer, a.Goal) = (AnimalState.Flee, 5, a.Position + Vector3.Normalize(away with { Y = 0 } + new Vector3(0.01f, 0, 0)) * 20);
    }

    internal bool Carve(Animal a)
    {
        if (a is not { Kind: AnimalKind.Boar, State: AnimalState.Dead }) return false;
        a.State = AnimalState.Away;
        world.Give(Item.BoarMeat, 3);
        world.Give(Item.Leather, 2);
        foreach (var same in a.Shafts.GroupBy(i => i).ToList()) world.Give(same.Key, same.Count());
        a.Shafts.Clear();
        world.Goals.Reach(Goal.Hunt);
        return true;
    }

    // --- Parrots --------------------------------------------------------------------------------

    void StepParrot(Animal a, float dt, Rng rng)
    {
        a.Timer -= dt;
        var palms = world.Island.Palms;
        var perch = Perch(Math.Clamp(a.Crate ?? 0, 0, palms.Count - 1));
        if (a.State == AnimalState.Graze)
        {
            (a.Position, a.Velocity) = (perch, Vector3.Zero);
            bool scared = world.Player.Ashore && Vector2.Distance(new(perch.X, perch.Z), new(world.Player.Ground.X, world.Player.Ground.Z)) < 5;
            bool fallen = world.Island.IsFelled(Island.PalmId + (a.Crate ?? 0));
            if (!scared && !fallen && a.Timer > 0) return;
            for (int k = 0; k < 12; k++) if (!world.Island.IsFelled(Island.PalmId + (a.Crate = rng.Int(0, palms.Count)).Value)) break;
            (a.State, a.Timer, a.Velocity) = (AnimalState.Fly, 20, new Vector3(0, 2.5f, 0));
            world.Events.Enqueue(new(GameEventKind.ParrotFlew));
            return;
        }
        float far = Vector3.Distance(a.Position, perch);
        Fauna.Steer(a, perch + new Vector3(0, MathF.Min(5, far * 0.3f), 0), MathF.Min(7, 1.5f + far * 1.3f), 2.6f, dt);
        if (far < 0.4f || a.Timer <= 0) (a.State, a.Timer, a.Position) = (AnimalState.Graze, rng.Range(15, 70), perch);
    }
}
