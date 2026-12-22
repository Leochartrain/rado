using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>
/// The player's body: feet on the deck (raft-local, ADR 0004) or head in the sea (world).
/// Walking stops at the deck edge; only a jump goes overboard, so nobody falls to the shark by accident.
/// </summary>
public sealed class PlayerBody(World world)
{
    public const float EyeHeight = 1.62f;
    const float WalkSpeed = 2.4f, SwimSpeed = 1.9f, DiveSpeed = 2.4f, JumpSpeed = 3.4f;
    const float FeetRadius = 0.12f, BodyRadius = 0.2f, HullBottom = -0.75f, HullMargin = 0.22f, ClimbReach = 0.95f;

    public bool Swimming { get; internal set; }
    /// <summary>Feet, raft-local. Meaningful on deck or in the air.</summary>
    public Vector3 Feet { get; internal set; } = new(0.4f, 0, -0.3f);
    public float FallSpeed { get; internal set; }
    /// <summary>Head, world. Meaningful while swimming.</summary>
    public Vector3 Head { get; internal set; }
    public Vector3 Velocity { get; internal set; }
    /// <summary>Seconds spent in the water since the last dive in.</summary>
    public float InWater { get; internal set; }

    /// <summary>Eye position in the world, on deck or not.</summary>
    public Vector3 Eyes => Swimming ? Head : world.Raft.LocalToWorld(Feet) + Vector3.UnitY * EyeHeight;
    /// <summary>Position in the raft plane, for everything that happens on deck.</summary>
    public Vector2 OnRaft
    {
        get { var l = Swimming ? world.Raft.WorldToLocal(Head) : Feet; return new(l.X, l.Z); }
    }
    /// <summary>Metres of water above the eyes; negative in the air.</summary>
    public float Submersion => Swimming ? world.Waves.HeightAt(Head.X, Head.Z, world.WaveTime) - Head.Y : -1;
    public bool Underwater => Submersion > 0.05f;
    /// <summary>Among the kelp, well under the surface: nothing big can follow.</summary>
    public bool Hidden => Swimming && Submersion > 1.5f && Head.Y < Seabed.HeightAt(Head.X, Head.Z) + 7 && Seabed.KelpAt(Head.X, Head.Z) > 0.5f;
    public bool CanClimb => Swimming && Submersion < 0.7f && NearestTile(OnRaft) is var (_, d) && d < Hex.Size + ClimbReach;

    internal void Step(float dt, in Intents i)
    {
        var view = i.ViewDirection;
        if (view.LengthSquared() < 1e-6f) view = Vector2.UnitX;
        view = Vector2.Normalize(view);
        if (Swimming) Swim(dt, i, view); else Walk(dt, i, view);
    }

    // --- Deck -----------------------------------------------------------------------------------

    void Walk(float dt, in Intents i, Vector2 view)
    {
        var raft = world.Raft;
        bool grounded = FallSpeed <= 0 && raft.GroundAt(Feet.X, Feet.Z, Feet.Y, 0.05f) is { } under && Feet.Y <= under + 0.02f && OnDeck(Feet.X, Feet.Z);
        if (i.Up && grounded) (FallSpeed, grounded) = (JumpSpeed, false);
        var fwd = Vector3.Transform(new Vector3(view.X, 0, view.Y), Quaternion.Inverse(raft.Rotation));
        var f = Vector2.Normalize(new Vector2(fwd.X, fwd.Z));
        var wish = f * i.Move.Y + new Vector2(-f.Y, f.X) * i.Move.X;
        if (wish.LengthSquared() > 1) wish = Vector2.Normalize(wish);
        wish *= WalkSpeed * dt;
        // On foot the deck edge stops the feet, one axis at a time so that they slide along it. So do walls, always.
        float x = Feet.X, z = Feet.Z;
        if (CanStep(x, z, x + wish.X, z, grounded)) x += wish.X;
        if (CanStep(x, z, x, z + wish.Y, grounded)) z += wish.Y;
        float y;
        if (grounded && raft.GroundAt(x, z, Feet.Y) is { } floor) (y, FallSpeed) = (floor, 0);
        else
        {
            FallSpeed -= 9.81f * dt;
            y = Feet.Y + FallSpeed * dt;
            if (raft.GroundAt(x, z, Feet.Y, 0.05f) is { } ground && y <= ground)
            {
                (y, FallSpeed) = (ground, 0);
                // Landing with the toes over the edge: step in so that walking works again.
                Feet = Feet with { Y = y };
                for (int k = 0; k < 20 && !OnDeck(x, z); k++)
                {
                    var c = Hex.FromLocal(x, z).ToLocal();
                    (x, z) = (x + (c.X - x) * 0.1f, z + (c.Y - z) * 0.1f);
                }
            }
        }
        Feet = new Vector3(x, y, z);
        if (y >= -0.05f) return;
        var feet = world.Raft.LocalToWorld(Feet);
        if (feet.Y + 0.7f > world.Waves.HeightAt(feet.X, feet.Z, world.WaveTime)) return;
        Swimming = true;
        InWater = 0;
        Head = feet + Vector3.UnitY * EyeHeight;
        Velocity = new Vector3(0, FallSpeed * 0.7f, 0);
        world.RecallHook();
        world.Events.Enqueue(new(GameEventKind.Splash));
    }

    bool CanStep(float x, float z, float toX, float toZ, bool grounded)
    {
        if (Feet.Y < -0.01f) return false;
        if (world.Raft.WallBetween(new(x, z), new(toX, toZ), Feet.Y, BodyRadius)) return false;
        if (world.Raft.UnderStairs(toX, toZ, Feet.Y) && !world.Raft.UnderStairs(x, z, Feet.Y)) return false;
        return !grounded || OnDeck(toX, toZ);
    }

    /// <summary>Feet have a small radius: the point just ahead must still be on something, no more than a step lower.</summary>
    public bool OnDeck(float x, float z)
    {
        for (int k = 0; k < 6; k++)
        {
            float a = k * MathF.Tau / 6;
            if (world.Raft.GroundAt(x + MathF.Cos(a) * FeetRadius, z + MathF.Sin(a) * FeetRadius, Feet.Y) is not { } g || g < Feet.Y - 0.6f) return false;
        }
        return true;
    }

    // --- Sea ------------------------------------------------------------------------------------

    void Swim(float dt, in Intents i, Vector2 view)
    {
        InWater += dt;
        if (i.Up && CanClimb) { ClimbOut(); return; }
        float sub = Submersion;
        float pitch = Math.Clamp(i.LookY, -1, 1);
        // Near the surface, looking slightly down does not dive: the swimmer keeps the head out.
        bool surface = sub < 0.5f && pitch > -0.45f && !i.Down;
        var flat = new Vector3(view.X, 0, view.Y);
        var fwd = surface ? flat : flat * MathF.Sqrt(1 - pitch * pitch) + Vector3.UnitY * pitch;
        var wish = fwd * i.Move.Y + new Vector3(-view.Y, 0, view.X) * i.Move.X;
        if (i.Up) wish.Y += 1;
        if (i.Down) wish.Y -= 1;
        if (wish.LengthSquared() > 1) wish = Vector3.Normalize(wish);
        wish *= (surface ? SwimSpeed : DiveSpeed) * (world.HasTool(Recipe.Flippers) ? 1.4f : 1);
        if (surface || sub < 0.3f && wish.Y >= 0) wish.Y = Math.Clamp((sub + 0.13f) * 4f, -3, 3); // floats, eyes above water
        else if (wish.LengthSquared() < 0.01f) wish.Y = 0.18f; // lungs lift a diver at rest
        Velocity = Vector3.Lerp(Velocity, wish, MathF.Min(1, dt * (surface ? 5f : 2.6f)));
        var c = world.Raft.Anchored ? Vector2.Zero : world.Wind.Current * Raft.DriftFactor;
        var next = Head + (Velocity + new Vector3(c.X, 0, c.Y)) * dt;
        float top = world.Waves.HeightAt(next.X, next.Z, world.WaveTime) + 0.2f, bottom = Seabed.HeightAt(next.X, next.Z) + 0.45f;
        next.Y = Math.Clamp(next.Y, bottom, MathF.Max(bottom, top));
        next = world.Crags.Collide(world.Wrecks.Collide(Head, next), 0.35f);
        Head = AvoidHull(next);
    }

    /// <summary>The raft is solid: a swimmer slides along its side, or passes underneath.</summary>
    Vector3 AvoidHull(Vector3 next)
    {
        var l = world.Raft.WorldToLocal(next);
        var p = new Vector2(l.X, l.Z);
        if (l.Y < HullBottom || NearestTile(p).distance > Hex.Size + HullMargin) return next;
        if (world.Raft.WorldToLocal(Head).Y < HullBottom + 0.05f)
            return world.Raft.LocalToWorld(l with { Y = HullBottom - 0.01f });
        for (int k = 0; k < 60; k++)
        {
            var (hex, d) = NearestTile(p);
            if (d > Hex.Size + HullMargin) break;
            var away = p - hex.ToLocal();
            p += (away.LengthSquared() > 1e-6f ? Vector2.Normalize(away) : Vector2.UnitX) * 0.05f;
        }
        return world.Raft.LocalToWorld(new Vector3(p.X, l.Y, p.Y));
    }

    (Hex hex, float distance) NearestTile(Vector2 p)
    {
        (Hex hex, float distance) best = (default, float.MaxValue);
        foreach (var h in world.Raft.Tiles.Keys)
        {
            float d = Vector2.Distance(h.ToLocal(), p);
            if (d < best.distance) best = (h, d);
        }
        return best;
    }

    void ClimbOut()
    {
        var (hex, _) = NearestTile(OnRaft);
        var c = hex.ToLocal();
        var p = c + Vector2.Normalize(OnRaft - c + new Vector2(1e-4f, 0)) * 0.3f;
        PutOnDeck(p);
        world.Events.Enqueue(new(GameEventKind.ClimbedAboard));
    }

    public void PutOnDeck(Vector2 p)
    {
        (Swimming, InWater, FallSpeed, Velocity) = (false, 0, 0, Vector3.Zero);
        Feet = new Vector3(p.X, 0, p.Y);
    }

    /// <summary>After a tile is lost under the feet, gravity does the rest; nothing to do here.</summary>
    internal SaveData.PlayerData Save() => new(Swimming, Feet, FallSpeed, Head, Velocity, InWater);

    internal void Load(SaveData.PlayerData d) =>
        (Swimming, Feet, FallSpeed, Head, Velocity, InWater) = (d.Swimming, d.Feet, d.FallSpeed, d.Head, d.Velocity, d.InWater);
}
