using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

public enum SharkState { Patrol, Approach, Bite, Stalk, Lunge, Flee, Dead }

/// <summary>Kinds of sharks, from the usual one to the most feared.</summary>
public enum SharkKind { Blue, Hammerhead, Tiger, White }

/// <summary>What sets a shark apart. Size: compared to the blue shark. Courage: blows before it lets go. Life: blows before it dies. Bite: health taken. Gnaw: tile damage per second.</summary>
public readonly record struct SharkTraits(float Size, int Courage, int Life, int Meat, float Bite, float Gnaw, float Lunge, float Weight)
{
    public static SharkTraits Of(SharkKind k) => k switch
    {
        // Quick but shy.
        SharkKind.Hammerhead => new(1.12f, 4, 14, 4, 18, 5, 6.0f, 28),
        // Slower, and it tears the raft apart.
        SharkKind.Tiger => new(1.32f, 8, 24, 6, 26, 10, 4.7f, 22),
        SharkKind.White => new(1.60f, 10, 32, 8, 34, 12, 5.0f, 12),
        _ => new(1, 6, 18, 4, 22, 7, 5.2f, 38),
    };

    /// <summary>How common a kind is there: each has its waters, from the first day on. depth: metres of sea; land: metres to the nearest island.</summary>
    public static float Common(SharkKind k, float depth, float land) => Of(k).Weight * k switch
    {
        SharkKind.Hammerhead => depth < 16 ? 2.2f : 0.8f,
        SharkKind.Tiger => land < 260 ? 1.8f : 0.5f,
        SharkKind.White => depth > 24 ? 2.2f : 0.3f,
        _ => land > 200 ? 1.3f : 0.7f,
    };
}

/// <summary>
/// One shark follows the raft; once driven off far enough, another kind may take its place. It circles with its fin out, comes to chew an outer tile every few minutes,
/// and hunts anyone who stays in the water. A few good spear thrusts send it away (three for a blue shark), and it cannot follow into the kelp. Always visible before it strikes.
/// It keeps its wounds: after three or four fights it dies, floats up to be cut into meat, and the sea is quiet until another one passes by.
/// </summary>
public sealed class Shark(World world)
{
    const float Cruise = 0.28f, Reach = 2.9f, Grace = 7f;

    public SharkState State { get; internal set; } = SharkState.Patrol;
    public Vector3 Position { get; internal set; } = new(40, -1, 0);
    public Vector3 Velocity { get; internal set; }
    /// <summary>Where the snout points (unit).</summary>
    public Vector3 Heading { get; internal set; } = Vector3.UnitX;
    public float Angle { get; internal set; }
    public float Timer { get; internal set; }
    /// <summary>Seconds before it goes for the raft again.</summary>
    public float RaftIn { get; internal set; } = 280f;
    public SharkKind Kind { get; private set; }
    public SharkTraits Traits => SharkTraits.Of(Kind);
    /// <summary>What it will still take in this fight. A spear thrust takes 2, the hook 1.</summary>
    public int Courage { get; internal set; } = SharkTraits.Of(default).Courage;
    /// <summary>What it will still take in all.</summary>
    public int Life { get; internal set; } = SharkTraits.Of(default).Life;
    public bool Wounded => State != SharkState.Dead && Life * 2 <= Traits.Life;
    /// <summary>From the middle of the body to the snout, more than for a blue shark.</summary>
    float Longer => 1.45f * (Traits.Size - 1);
    public Square? Target { get; internal set; }

    /// <summary>Close enough to be worth a thrust, and up to no good.</summary>
    public bool InReach => State is SharkState.Bite or SharkState.Lunge && Vector3.Distance(Position, world.Player.Eyes) < Reach + 0.9f + Longer;

    internal void Become(SharkKind kind) => (Kind, Courage, Life) = (kind, SharkTraits.Of(kind).Courage, SharkTraits.Of(kind).Life);

    /// <summary>Drawn among those of these waters.</summary>
    void Another(bool told = false)
    {
        var raft = world.Raft.Position;
        float depth = -Seabed.HeightAt(raft.X, raft.Z), land = Vector2.Distance(new(raft.X, raft.Z), world.Island.Centre);
        var all = Enum.GetValues<SharkKind>();
        float r = world.Random.Range(0, all.Sum(k => SharkTraits.Common(k, depth, land)));
        var next = all.FirstOrDefault(k => (r -= SharkTraits.Common(k, depth, land)) < 0);
        bool other = next != Kind;
        Become(next);
        if (other || told) world.Events.Enqueue(new(GameEventKind.SharkArrives));
    }

    /// <summary>Bait: it leaves at once and stays busy for a few minutes.</summary>
    internal void Lure()
    {
        Leave();
        RaftIn += 180;
    }

    internal void Step(float dt)
    {
        var raft = world.Raft.Position;
        var body = world.Player;
        if (State == SharkState.Dead)
        {
            if ((Timer -= dt) > 0) return;
            // Another one has smelled the blood from far off.
            Angle = world.Random.Range(0, MathF.Tau);
            (Position, Velocity) = (raft + new Vector3(MathF.Cos(Angle) * 60, -4, MathF.Sin(Angle) * 60), default);
            (State, RaftIn) = (SharkState.Patrol, world.Random.Range(200, 300));
            Another(told: true);
            return;
        }
        float surface = world.Waves.HeightAt(Position.X, Position.Z, world.WaveTime);
        // Peaceful waters: it goes round, and that is all.
        if (world.Calm)
        {
            RaftIn = MathF.Max(RaftIn, 60);
            if (State is SharkState.Approach or SharkState.Bite or SharkState.Stalk or SharkState.Lunge) Leave();
        }
        bool prey = !world.Calm && body.Swimming && body.InWater > Grace && !body.Hidden && !Lagoon(body.Head);
        // Too shallow for it: the raft is safe on the beach.
        if (Lagoon(raft)) RaftIn = MathF.Max(RaftIn, 45);
        Timer -= dt;
        if (!body.Swimming) RaftIn -= dt;

        switch (State)
        {
            case SharkState.Patrol:
                if (prey) { State = SharkState.Stalk; Timer = world.Random.Range(5, 9); world.Events.Enqueue(new(GameEventKind.SharkStalks)); break; }
                if (RaftIn <= 0 && PickTile() is { } t)
                {
                    (State, Target, Courage) = (SharkState.Approach, t, Traits.Courage);
                    world.Events.Enqueue(new(GameEventKind.SharkComes));
                    break;
                }
                // Closer and closer during the last half minute: the player can read the threat.
                float radius = world.Raft.Radius + 5 + 9 * Math.Clamp(RaftIn / 30f, 0, 1);
                Circle(raft, radius, 2.3f, surface - Cruise, dt);
                break;

            case SharkState.Approach:
            {
                if (Target is not { } square || !world.Raft.Tiles.ContainsKey(square)) { Leave(); break; }
                if (MouthSpot(square) is not { } mouth) { Leave(short_: true); break; }
                SwimTo(mouth, 3.6f, 2.2f, dt);
                if (Vector3.Distance(Position, mouth) < 0.7f) { State = SharkState.Bite; Timer = 0; }
                break;
            }

            case SharkState.Bite:
            {
                if (Target is not { } square || !world.Raft.Tiles.TryGetValue(square, out var tile)) { Leave(); break; }
                // New planks all around it: it has nothing left to hold on to.
                if (MouthSpot(square) is not { } mouth) { Leave(short_: true); break; }
                Position = Vector3.Lerp(Position, mouth, MathF.Min(1, dt * 6));
                Velocity = Vector3.Zero;
                var c = square.ToLocal();
                Turn(world.Raft.LocalToWorld(new Vector3(c.X, -0.1f, c.Y)) - Position, dt * 8);
                tile.Health -= Traits.Gnaw * dt;
                if (Timer <= 0) { Timer = 0.8f; world.Events.Enqueue(new(GameEventKind.SharkBites)); }
                if (tile.Health > 0) break;
                world.Lose(square);
                Leave();
                break;
            }

            case SharkState.Stalk:
                if (!body.Swimming) { State = SharkState.Patrol; break; }
                if (body.Hidden || Lagoon(body.Head)) { Leave(short_: true); world.Events.Enqueue(new(GameEventKind.SharkLost)); break; }
                Circle(body.Head, 5.5f, 3.0f, MathF.Min(body.Head.Y - 0.5f, surface - Cruise), dt);
                if (Timer <= 0) { State = SharkState.Lunge; Timer = 3.2f; }
                break;

            case SharkState.Lunge:
                if (!body.Swimming || Timer <= 0 || body.Hidden) { Leave(short_: true); break; }
                SwimTo(body.Head + new Vector3(0, -0.45f, 0), Traits.Lunge, 3.2f, dt);
                if (Vector3.Distance(Position, body.Head) > 1.25f + Longer * 0.7f) break;
                world.Hurt(Traits.Bite, GameEventKind.PlayerBitten);
                Leave(short_: true);
                break;

            default:
                var away = Position - (body.Swimming ? body.Head : raft);
                away.Y = 0;
                away = away.LengthSquared() > 0.01f ? Vector3.Normalize(away) : Vector3.UnitX;
                SwimTo(Position + away * 10 + new Vector3(0, -4 - Position.Y, 0) * 0.8f, 4.5f, 2f, dt);
                if (Timer > 0) break;
                (State, Angle) = (SharkState.Patrol, MathF.Atan2(away.Z, away.X));
                // Far out of sight: it may well be another one that comes back. A wounded one wants its revenge.
                if (Life == Traits.Life && Vector3.Distance(Position, raft) > 40) Another();
                break;
        }
        Position = world.Sea.Offshore(Position, 21);
        float floor = Seabed.HeightAt(Position.X, Position.Z) + 0.8f;
        if (Position.Y < floor) Position = Position with { Y = floor };
        // A shark left behind by the drift catches up out of sight.
        if (Vector3.Distance(Position, raft) > 90) Position = raft + Vector3.Normalize(Position - raft) * 60;
    }

    bool Lagoon(Vector3 p) => world.Island.Covers(p.X, p.Z) && world.Island.Inland(p.X, p.Z) > -17;

    void Leave(bool short_ = false)
    {
        State = SharkState.Flee;
        Timer = short_ ? world.Random.Range(5, 8) : world.Random.Range(12, 18);
        Target = null;
        if (!short_) RaftIn = world.Random.Range(230, 340);
    }

    /// <summary>A blow from the player. True if it touched.</summary>
    internal bool Struck(Vector3 eyes, Vector3 look, int strength)
    {
        // Distance from the shark to the thrust line, not only to the point: aiming must be forgiving.
        var to = Position - eyes;
        float along = Math.Clamp(Vector3.Dot(to, look), 0, Reach);
        if (Vector3.Distance(eyes + look * along, Position) > 1.15f * Traits.Size || State is SharkState.Flee or SharkState.Dead) return false;
        return Wound(strength);
    }

    /// <summary>An arrow on its way from one point to the other. True if it is stopped by the long body, flank or fin.</summary>
    internal bool Pierced(Vector3 from, Vector3 to, int strength)
    {
        if (State == SharkState.Dead || Vector3.DistanceSquared(Position, to) > 16 * Traits.Size) return false;
        for (float x = -1; x <= 1.01f; x += 0.4f)
            if (World.Gap(from, to, Position + Heading * x * Traits.Size) < 0.52f * Traits.Size) return Wound(strength);
        return false;
    }

    bool Wound(int strength)
    {
        bool gone = State == SharkState.Flee;
        Courage -= strength;
        bool was = Wounded;
        Life -= strength;
        if (Life <= 0) { Die(); return true; }
        world.Events.Enqueue(new(Wounded && !was ? GameEventKind.SharkWounded : GameEventKind.SharkHit));
        if (gone) return true;
        if (Courage > 0 && State is SharkState.Approach or SharkState.Bite) return true;
        bool beaten = Courage <= 0;
        if (beaten) { Courage = Traits.Courage; world.Events.Enqueue(new(GameEventKind.SharkFlees)); }
        Leave(short_: !beaten);
        return true;
    }

    /// <summary>It turns belly up and rises. Its meat goes to whoever reaches it, by hand or with the hook.</summary>
    void Die()
    {
        world.Float(new() { Id = 0, Kind = DebrisKind.Carcass, Shark = Kind, Position = Position, Velocity = world.Raft.Velocity * 0.9f, Yaw = MathF.Atan2(-Heading.X, -Heading.Z), YawRate = 0.06f, Content = [new(Item.SharkMeat, Traits.Meat), new(Item.Jaw, 1)] });
        (State, Timer, Target, Velocity) = (SharkState.Dead, world.Random.Range(170, 280), null, default);
        world.Events.Enqueue(new(GameEventKind.SharkSlain));
    }

    /// <summary>An outer tile whose loss does not cut the raft in two. The first tile and the armoured ones are never eaten.</summary>
    Square? PickTile()
    {
        var tiles = world.Raft.Tiles;
        var ok = tiles.Keys.Where(h => h != default && !tiles[h].Armored && h.Neighbors().Any(n => !tiles.ContainsKey(n)) && world.Raft.StaysWhole(h)).ToList();
        return ok.Count == 0 ? null : ok[world.Random.Int(0, ok.Count)];
    }

    /// <summary>Where it holds on to this square: none once it is closed in by others.</summary>
    Vector3? MouthSpot(Square square)
    {
        // Stand off the free side that faces away from the raft centre.
        var c = square.ToLocal();
        var free = square.Neighbors().Where(n => !world.Raft.Tiles.ContainsKey(n)).Select(n => n.ToLocal() - c).ToList();
        if (free.Count == 0) return null;
        var p = c + Vector2.Normalize(free.MaxBy(d => Vector2.Dot(d, c))) * (Square.Half + 1.05f + Longer);
        return world.Raft.LocalToWorld(new Vector3(p.X, -0.45f, p.Y));
    }

    void Circle(Vector3 centre, float radius, float speed, float y, float dt)
    {
        Angle += speed / radius * dt;
        // Aim a little ahead on the circle.
        float a = Angle + 0.35f;
        SwimTo(new Vector3(centre.X + MathF.Cos(a) * radius, y, centre.Z + MathF.Sin(a) * radius), speed * 1.5f, 1.6f, dt);
        var rel = Position - centre;
        float real = MathF.Atan2(rel.Z, rel.X), late = MathF.IEEERemainder(Angle - real, MathF.Tau);
        if (late > 0.5f) Angle = real + 0.5f; // the target waits when the shark is late
    }

    void SwimTo(Vector3 target, float speed, float agility, float dt)
    {
        // It keeps pace with the raft: speeds are relative to it.
        var carry = new Vector3(world.Raft.Velocity.X, 0, world.Raft.Velocity.Y);
        var to = target - Position;
        float d = to.Length();
        var wish = d > 1e-3f ? to / d * MathF.Min(speed, 0.6f + d * 1.6f) : Vector3.Zero;
        Velocity = Vector3.Lerp(Velocity, wish + carry, MathF.Min(1, dt * agility));
        Position += Velocity * dt;
        if (Velocity.LengthSquared() > 0.04f) Turn(Velocity, dt * 4);
    }

    void Turn(Vector3 to, float k)
    {
        var h = Vector3.Lerp(Heading, Vector3.Normalize(to), MathF.Min(1, k));
        if (h.LengthSquared() > 1e-4f) Heading = Vector3.Normalize(h);
    }

    internal SaveData.SharkData Save() => new(State, Position, Velocity, Heading, Angle, Timer, RaftIn, Courage, Target?.Q, Target?.R, Kind, Life);

    internal void Load(SaveData.SharkData d)
    {
        Kind = d.Kind;
        (State, Position, Velocity, Heading, Angle, Timer, RaftIn, Courage, Life) = (d.State, d.Position, d.Velocity, d.Heading, d.Angle, d.Timer, d.RaftIn, d.Courage, d.Life);
        Target = d is { TargetQ: { } q, TargetR: { } r } ? new Square(q, r) : null;
    }
}
