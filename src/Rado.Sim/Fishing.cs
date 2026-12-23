using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

public enum LineState { In, Waiting, Biting }

/// <summary>
/// The fishing line: cast, wait for the float to go under, pull at once. Fish bite faster above reefs and kelp,
/// at dawn and at dusk. Not saved: a reloaded game starts with the line in.
/// </summary>
public sealed class Fishing(World world)
{
    const float Reach = 17f;
    /// <summary>Time to react once the float goes under.</summary>
    public const float Window = 1.4f;

    public LineState State { get; private set; }
    public Vector3 Float { get; private set; }
    public float Timer { get; internal set; }

    /// <summary>charge 0..1: how far.</summary>
    public bool Cast(Vector3 look, float charge)
    {
        if (!world.HasTool(Recipe.Rod) || world.Player.Swimming || world.HandsFull || State != LineState.In) return false;
        var flat = new Vector2(look.X, look.Z);
        if (flat.LengthSquared() < 1e-4f) return false;
        flat = Vector2.Normalize(flat);
        var from = world.Player.Eyes;
        float d = 4 + 9 * Math.Clamp(charge, 0, 1);
        // Never onto the deck.
        for (; d < Reach - 2; d += 0.5f)
        {
            if (world.Island.HeightAt(from.X + flat.X * d, from.Z + flat.Y * d) > -0.45f) continue;
            var l = world.Raft.WorldToLocal(new Vector3(from.X + flat.X * d, world.Raft.Position.Y, from.Z + flat.Y * d));
            if (!world.Raft.Tiles.ContainsKey(Square.FromLocal(l.X, l.Z))) break;
        }
        if (world.Island.HeightAt(from.X + flat.X * d, from.Z + flat.Y * d) > -0.45f) { world.Events.Enqueue(new(GameEventKind.NoWater)); return false; }
        Float = new Vector3(from.X + flat.X * d, 0, from.Z + flat.Y * d);
        (State, Timer) = (LineState.Waiting, Wait());
        world.Events.Enqueue(new(GameEventKind.LineCast));
        return true;
    }

    float Wait()
    {
        bool rich = Seabed.HeightAt(Float.X, Float.Z) > -12 || Seabed.KelpAt(Float.X, Float.Z) > 0.3f;
        bool hour = world.Hour is > 5 and < 8.5f or > 18 and < 21;
        return world.Random.Range(7, 18) * (rich ? 0.6f : 1) * (hour ? 0.7f : 1);
    }

    /// <summary>Brings the line back, with the fish if it is biting.</summary>
    public bool Pull()
    {
        if (State == LineState.In) return false;
        bool caught = State == LineState.Biting;
        State = LineState.In;
        if (!caught) { world.Events.Enqueue(new(GameEventKind.LineIn)); return true; }
        world.Events.Enqueue(new(GameEventKind.FishCaught));
        world.Give(world.Random.Unit() < 0.12f ? Item.Seaweed : Item.Fish, 1);
        world.WearOut(Item.Rod);
        return true;
    }

    internal void Step(float dt)
    {
        if (State == LineState.In) return;
        var c = world.Player.Aboard ? world.Raft.Velocity : Vector2.Zero; // towed
        Float += new Vector3(c.X, 0, c.Y) * dt;
        Float = Float with { Y = world.Waves.HeightAt(Float.X, Float.Z, world.WaveTime) - (State == LineState.Biting ? 0.22f : 0) };
        var to = Float - world.Player.Eyes;
        if (world.Player.Swimming || new Vector2(to.X, to.Z).Length() > Reach) { State = LineState.In; world.Events.Enqueue(new(GameEventKind.LineIn)); return; }
        if ((Timer -= dt) > 0) return;
        if (State == LineState.Waiting)
        {
            (State, Timer) = (LineState.Biting, Window);
            world.Events.Enqueue(new(GameEventKind.FishBites));
        }
        else
        {
            (State, Timer) = (LineState.Waiting, Wait());
            world.Events.Enqueue(new(GameEventKind.FishGone));
        }
    }

    internal void Drop() => State = LineState.In;
}
