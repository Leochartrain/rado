using System.Numerics;

namespace Rado.Sim;

public enum HookState { Idle, Flying, InWater }

/// <summary>Where a throw would come down, seen from the raft right now, and the floating thing it is meant for, if any.</summary>
public readonly record struct HookAim(Vector3 Landing, Vector3 Velocity, Debris? Target);

/// <summary>
/// The grapple. It comes down where the player looks, short of it if the arm is not drawn back far enough,
/// and holds on to everything it meets on its way back (ADR 0013).
/// </summary>
public sealed class Hook(World world)
{
    const float Gravity = 9.81f, ShortThrow = 4f;

    public HookState State { get; private set; }
    public Vector3 Position { get; private set; }
    public Vector3 Velocity { get; private set; }
    /// <summary>The one in the water, or the one a throw would use.</summary>
    public bool Reinforced => State == HookState.Idle ? Best == Item.IronHook : _iron;
    bool _iron;
    /// <summary>The one in hand, or the best of the bag.</summary>
    Item? Best => world.Inventory.InHand is { Empty: false, Item: Item.Hook or Item.IronHook } held ? held.Item
        : new[] { Item.IronHook, Item.Hook }.Where(i => world.Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();
    readonly List<int> _caught = [];
    /// <summary>What hangs on the claws, in the order it was met.</summary>
    public IReadOnlyList<int> Caught => _caught;

    /// <summary>Length of the rope (m).</summary>
    public float Rope => Reinforced ? 30f : 20f;
    /// <summary>Speed of the empty hook on its way back (m/s).</summary>
    public float Pull => Reinforced ? 8.5f : 6.5f;
    /// <summary>How close to the claws a thing must float to be caught (m).</summary>
    public float Grip => Reinforced ? 1.4f : 1.15f;

    /// <summary>
    /// The throw from a hand, for someone looking that way. Everything floats at its own speed: a throw aimed at
    /// something follows it, any other goes straight ahead as seen from the raft, however fast it sails.
    /// </summary>
    public HookAim Aim(Vector3 hand, Vector3 look, float charge)
    {
        var eyes = world.Player.Eyes;
        look = Vector3.Normalize(look);
        float level = new Vector2(look.X, look.Z).Length(), reach = ShortThrow + (Rope - ShortThrow) * Math.Clamp(charge, 0, 1);
        if (Aimed(eyes, look, reach) is { } target)
            return new(target.Position, Toward(hand, target.Position, target.Velocity), target);

        // The first surface under the crosshair: a wave, the beach, or the deck itself.
        var landing = eyes + look * reach;
        for (float s = 0.6f; s * MathF.Max(level, 0.05f) < reach; s += 0.35f)
        {
            landing = eyes + look * s;
            if (landing.Y <= Surface(landing)) break;
        }
        landing.Y = Surface(landing);
        return new(landing, Toward(hand, landing, world.Raft.Velocity), null);
    }

    /// <summary>The floating thing under the crosshair, or close to it.</summary>
    Debris? Aimed(Vector3 eyes, Vector3 look, float reach)
    {
        Debris? best = null;
        float min = 1;
        foreach (var d in world.Debris)
        {
            if (!Catchable(d)) continue;
            var to = d.Position + Vector3.UnitY * 0.1f - eyes;
            float along = Vector3.Dot(to, look);
            if (along < 1 || new Vector2(to.X, to.Z).Length() > reach) continue;
            float off = (to - look * along).Length() / (0.35f + along * 0.032f);
            if (off < min) (best, min) = (d, off);
        }
        return best;
    }

    /// <summary>The start of an arc that ends on a place moving at a steady speed, on the wave that will be there by then.</summary>
    Vector3 Toward(Vector3 hand, Vector3 place, Vector2 speed)
    {
        float flight = 0.30f + Vector2.Distance(Flat(hand), Flat(place)) / 24f;
        var there = place + new Vector3(speed.X, 0, speed.Y) * flight;
        there.Y = Surface(there, flight);
        return (there - hand) / flight + Vector3.UnitY * (Gravity * flight / 2);
    }

    public bool Throw(Vector3 hand, Vector3 look, float charge)
    {
        if (State != HookState.Idle || !world.Player.OnPlanks || world.HandsFull || Best is not { } hook) return false;
        var start = Aim(hand, look, charge).Velocity;
        (State, Position, Velocity, _iron) = (HookState.Flying, hand, start, hook == Item.IronHook);
        return true;
    }

    /// <summary>Back in the hand at once. What it was holding floats away.</summary>
    public void Recall()
    {
        foreach (var d in Catches()) d.Hooked = false;
        Back();
    }

    /// <summary>In the hand again. The sea wears it a little each time.</summary>
    void Back()
    {
        _caught.Clear();
        bool wet = State == HookState.InWater;
        State = HookState.Idle;
        if (wet) world.WearOut(_iron ? Item.IronHook : Item.Hook);
    }

    IEnumerable<Debris> Catches() => _caught.Select(id => world.Debris.FirstOrDefault(d => d.Id == id)).OfType<Debris>();
    static bool Catchable(Debris d) => d is { Hooked: false, Depth: 0, Rise: < 0.6f };
    static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    /// <summary>Height of what the hook would touch: the deck, the beach or the waves, now or a little later.</summary>
    float Surface(Vector3 p, float later = 0)
    {
        var l = world.Raft.WorldToLocal(p);
        if (world.Raft.GroundAt(l.X, l.Z, l.Y) is { } deck) return world.Raft.LocalToWorld(l with { Y = deck }).Y;
        foreach (var s in world.Strays.Close) if (s.DeckAt(p.X, p.Z) is { } planks) return planks;
        return MathF.Max(world.Island.HeightAt(p.X, p.Z), world.Waves.HeightAt(p.X, p.Z, world.WaveTime + later));
    }

    internal void Step(float dt, bool reel)
    {
        if (State == HookState.Flying) Fly(dt);
        else if (State == HookState.InWater) Drag(dt, reel);
    }

    void Fly(float dt)
    {
        Velocity -= Vector3.UnitY * Gravity * dt;
        Position += Velocity * dt;
        if (Position.Y > Surface(Position)) return;
        var l = world.Raft.WorldToLocal(Position);
        if (world.Raft.GroundAt(l.X, l.Z, l.Y) != null || world.Strays.Close.Any(s => s.DeckAt(Position.X, Position.Z) != null))
        {
            // It fell on the deck: nothing to fish there.
            Recall();
            world.Events.Enqueue(new(GameEventKind.HookOnDeck));
            return;
        }
        (State, Velocity) = (HookState.InWater, Vector3.Zero);
        world.Events.Enqueue(new(GameEventKind.HookSplash));
        Catch(Grip + 0.35f);
    }

    void Drag(float dt, bool reel)
    {
        var hand = Flat(world.Player.Eyes);
        var to = hand - Flat(Position);
        float far = to.Length();
        var way = far > 1e-3f ? to / far : Vector2.UnitX;
        // Left alone, it drifts with everything else. Pulled, it comes at a steady pace, whatever the raft does.
        float weight = Catches().Sum(d => DebrisInfo.Mass(d.Kind));
        var speed = reel ? way * Pull * MathF.Max(0.65f, 1 - 0.05f * weight) + (world.Player.Guest == null ? world.Raft.Velocity : Vector2.Zero) : world.Wind.Current;
        var at = Flat(Position) + speed * dt;
        if (Vector2.Distance(at, hand) > Rope + 1) at = hand + Vector2.Normalize(at - hand) * (Rope + 1);
        Position = new Vector3(at.X, MathF.Max(world.Island.HeightAt(at.X, at.Y), world.Waves.HeightAt(at.X, at.Y, world.WaveTime)), at.Y);
        Catch(Grip);

        // The catch follows in a line, not in a heap.
        int k = 0;
        var side = new Vector2(-way.Y, way.X);
        foreach (var d in Catches())
        {
            var place = at - way * (0.1f + 0.34f * k) + side * (k % 2 == 0 ? 0.16f : -0.16f);
            var now = Vector2.Lerp(Flat(d.Position), place, MathF.Min(1, dt * 9));
            d.Velocity = Vector2.Zero;
            d.Position = new Vector3(now.X, MathF.Max(world.Island.HeightAt(now.X, now.Y), world.Waves.HeightAt(now.X, now.Y, world.WaveTime) - DebrisInfo.Draft(d.Kind)), now.Y);
            k++;
        }

        var l = world.Raft.WorldToLocal(Position);
        float edge = world.Player.Guest is { } host && host.ToLocal(Position) is var h ? host.From(new(h.X, h.Z)).distance : world.Raft.DistanceTo(new(l.X, l.Z));
        if (!reel || far > 1.3f && edge > 0.45f) return;
        foreach (var d in Catches().ToList()) world.Collect(d);
        Back();
    }

    void Catch(float reach)
    {
        foreach (var d in world.Debris)
        {
            if (!Catchable(d) || Vector2.Distance(Flat(d.Position), Flat(Position)) > reach) continue;
            d.Hooked = true;
            _caught.Add(d.Id);
            world.Events.Enqueue(new(GameEventKind.HookCaught));
        }
    }

    internal SaveData.HookData Save() => new(State, Position, Velocity, [.. _caught], _iron);
    internal void Load(SaveData.HookData s)
    {
        (State, Position, Velocity, _iron) = (s.State, s.Position, s.Velocity, s.Reinforced);
        _caught.Clear();
        _caught.AddRange(s.Caught);
    }
}
