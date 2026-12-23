using System.Numerics;

namespace Rado.Sim;

/// <summary>
/// Who lives on the island. Goats run from whoever runs, and come to whoever stands still with something to eat: then they give milk.
/// Crabs scuttle to their hole. Parrots fly from palm to palm.
/// </summary>
public sealed class LandLife(World world)
{
    /// <summary>Who lives there depends on the island.</summary>
    static (int goats, int crabs, int parrots) Living(IslandKind k) => k switch { IslandKind.Atoll => (0, 14, 2), IslandKind.Volcano => (3, 5, 2), _ => (4, 9, 5) };
    public const float MilkEvery = 420f, FeedReach = 2.1f, GrabReach = 1.6f;
    const float Near = 200f;
    long? _of;

    public static bool Lives(AnimalKind k) => k is AnimalKind.Goat or AnimalKind.Crab or AnimalKind.Parrot;

    internal void Step(float dt, Rng rng)
    {
        var isle = world.Island;
        var all = world.Fauna.Animals;
        if (_of != isle.Id) { if (_of != null) all.RemoveAll(a => Lives(a.Kind)); _of = isle.Id; }
        bool here = isle.Covers(world.Raft.Position.X, world.Raft.Position.Z, Near - Island.Reach);
        if (!here) { all.RemoveAll(a => Lives(a.Kind)); return; }
        if (!all.Any(a => Lives(a.Kind)))
        {
            var (goats, crabs, parrots) = Living(isle.Kind);
            for (int i = 0; i < goats; i++) Add(AnimalKind.Goat, isle.Somewhere(rng, 10, 26), rng);
            for (int i = 0; i < crabs; i++) Add(AnimalKind.Crab, isle.Somewhere(rng, 0.3f, 4), rng);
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
