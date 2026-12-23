using System.Numerics;

namespace Rado.Sim;

/// <summary>An arrow or a net in the air, or lying somewhere until it is picked up.</summary>
public sealed class Arrow
{
    public required int Id { get; init; }
    public required Item Kind { get; init; }
    /// <summary>The point. In the frame of the raft once stuck in its deck.</summary>
    public Vector3 Position { get; set; }
    public Vector3 Velocity { get; set; }
    /// <summary>Where it points (unit).</summary>
    public Vector3 Way { get; set; } = Vector3.UnitX;
    public bool Stuck { get; set; }
    public bool Aboard { get; set; }
    public float Age { get; set; }
}

/// <summary>
/// The bow: drawn further, it shoots harder. An arrow falls like a stone, wounds a boar or a shark, or sticks where it lands and can be picked up by walking to it.
/// A net thrown by hand flies less far, and closes on the first animal it falls on.
/// Not saved, like the fishing line: what lies around when the game closes is lost.
/// </summary>
public sealed class Archery(World world)
{
    const float Slow = 12, Fast = 36, Lasts = 300, PickReach = 1.3f, Water = 7;
    const int Most = 40;
    int _next = 1;

    public List<Arrow> Arrows { get; } = [];

    /// <summary>What the next shot would use: iron points first.</summary>
    public Item? Nocked => world.Inventory[Item.IronArrow] > 0 ? Item.IronArrow : world.Inventory[Item.Arrow] > 0 || world.Free ? Item.Arrow : null;

    /// <summary>draw 0..1: how far the string was pulled. Hardly at all: it is let down again.</summary>
    public bool Shoot(Vector3 look, float draw)
    {
        if (world.Inventory.InHand is not { Empty: false, Item: Item.Bow } || world.Player.Swimming || world.HandsFull || draw < 0.12f) return false;
        if (Nocked is not { } kind) { world.Events.Enqueue(new(GameEventKind.NoArrow)); return false; }
        if (!world.Free) world.Inventory.TryTake([(kind, 1)]);
        Send(kind, look, float.Lerp(Slow, Fast, MathF.Min(1, draw)));
        world.Events.Enqueue(new(GameEventKind.ArrowShot));
        world.WearOut(Item.Bow);
        return true;
    }

    /// <summary>The net in hand, thrown. swing 0..1: how hard.</summary>
    public bool Cast(Vector3 look, float swing)
    {
        if (world.Inventory.InHand is not { Empty: false, Item: Item.CatchNet } || world.Player.Swimming || world.HandsFull) return false;
        if (!world.Free) world.Inventory.TakeAt(world.Inventory.Hand, 1);
        Send(Item.CatchNet, look, float.Lerp(5, 14, Math.Clamp(swing, 0, 1)));
        world.Events.Enqueue(new(GameEventKind.NetThrown));
        return true;
    }

    void Send(Item kind, Vector3 look, float speed)
    {
        look = Vector3.Normalize(look);
        var carry = world.Player.Carried ? new Vector3(world.Raft.Velocity.X, 0, world.Raft.Velocity.Y) : Vector3.Zero;
        Arrows.Add(new() { Id = _next++, Kind = kind, Position = world.Player.Eyes + look * 0.4f, Velocity = look * speed + carry, Way = look });
        if (Arrows.Count > Most) Arrows.RemoveAt(0);
    }

    internal void Step(float dt)
    {
        for (int i = Arrows.Count - 1; i >= 0; i--)
        {
            var a = Arrows[i];
            a.Age += dt;
            if (a.Stuck ? a.Age > Lasts || Picked(a) : !Fly(a, dt)) Arrows.RemoveAt(i);
        }
    }

    bool Picked(Arrow a)
    {
        var at = a.Aboard ? world.Raft.LocalToWorld(a.Position) : a.Position;
        if (a.Age < 0.6f || Vector3.Distance(at, world.Player.Eyes - Vector3.UnitY * 1.1f) > PickReach || world.Inventory.RoomFor(a.Kind) == 0) return false;
        world.Give(a.Kind, 1);
        return true;
    }

    /// <summary>One step in the air. False once it is gone.</summary>
    bool Fly(Arrow a, float dt)
    {
        var from = a.Position;
        float sea = world.Waves.HeightAt(from.X, from.Z, world.WaveTime);
        bool wet = from.Y < sea;
        a.Velocity = wet ? a.Velocity * MathF.Exp(-dt * Water) : a.Velocity - Vector3.UnitY * (9.81f * dt);
        if (a.Age > 12 || wet && a.Velocity.LengthSquared() < 6) return false;
        var to = from + a.Velocity * dt;
        a.Way = Vector3.Normalize(a.Velocity);
        a.Position = to;
        bool net = a.Kind == Item.CatchNet;
        if (net && world.LandLife.Snare(from, to)) return false;
        // It strikes as hard as it flies.
        int bite = world.Might(Math.Max(1, (int)MathF.Round(Items.Bite(a.Kind) * Math.Clamp(a.Velocity.Length() / Fast + 0.25f, 0.4f, 1))));
        if (!net && world.Shark.Pierced(from, to, bite)) return false;
        if (!net && world.LandLife.Pierced(from, to, bite) is { } boar) { boar.Shafts.Add(a.Kind); return false; }
        if (Hit(from, to) is { } at) { (a.Position, a.Stuck, a.Age) = (at, true, 0); world.Events.Enqueue(new(GameEventKind.ArrowStuck)); return true; }
        if (Deck(from, to) is { } on)
        {
            (a.Position, a.Way) = (on, Vector3.Normalize(Vector3.Transform(a.Way, Quaternion.Inverse(world.Raft.Rotation))));
            (a.Stuck, a.Aboard, a.Age) = (true, true, 0);
            world.Events.Enqueue(new(GameEventKind.ArrowStuck));
            return true;
        }
        if (!wet && to.Y < world.Waves.HeightAt(to.X, to.Z, world.WaveTime)) world.Events.Enqueue(new(GameEventKind.HookSplash));
        return true;
    }

    /// <summary>Where it meets a trunk, a rock or dry ground.</summary>
    Vector3? Hit(Vector3 from, Vector3 to)
    {
        var isle = world.Island;
        if (!isle.Covers(to.X, to.Z)) return null;
        if (isle.Stops(from, to) is { } t) return Vector3.Lerp(from, to, t);
        if (isle.HeightAt(to.X, to.Z) is var ground && (to.Y > ground || ground < -0.4f)) return null;
        float a = 0, b = 1;
        for (int k = 0; k < 8; k++) { float m = (a + b) / 2; var p = Vector3.Lerp(from, to, m); if (p.Y > isle.HeightAt(p.X, p.Z)) a = m; else b = m; }
        return Vector3.Lerp(from, to, b);
    }

    /// <summary>Where it meets a floor or a wall of the raft, in the frame of the raft.</summary>
    Vector3? Deck(Vector3 from, Vector3 to)
    {
        var raft = world.Raft;
        if (Vector2.Distance(new(to.X, to.Z), new(raft.Position.X, raft.Position.Z)) > raft.Radius + 1.5f) return null;
        var (a, b) = (raft.WorldToLocal(from), raft.WorldToLocal(to));
        int level = Math.Max(0, Raft.LevelOf(a.Y));
        if (a.Y - level * Raft.Storey < 0.9f && raft.WallBetween(new(a.X, a.Z), new(b.X, b.Z), level * Raft.Storey, 0.01f)) return a;
        for (int l = 0; l <= Raft.MaxLevel; l++)
        {
            float floor = l * Raft.Storey;
            if (a.Y <= floor || b.Y > floor) continue;
            var p = Vector3.Lerp(a, b, (a.Y - floor) / (a.Y - b.Y));
            if (raft.TileAt(new(Square.FromLocal(p.X, p.Z), l)) is { Net: false }) return p;
        }
        return null;
    }
}
