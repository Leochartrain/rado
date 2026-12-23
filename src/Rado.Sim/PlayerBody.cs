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
    /// <summary>Quicker after the right meal, slower with an animal in the arms.</summary>
    float Pace => (world.Survival.Perk == Perk.Swift ? 1.25f : 1) * (world.HandsFull ? 0.82f : 1);
    const float FeetRadius = 0.12f, HullBottom = -0.75f, HullMargin = 0.22f, ClimbReach = 0.95f;
    internal const float BodyRadius = 0.2f;

    public bool Swimming { get; internal set; }
    /// <summary>Feet, raft-local. Meaningful on deck or in the air.</summary>
    public Vector3 Feet { get; internal set; } = new(0.4f, 0, -0.3f);
    public float FallSpeed { get; internal set; }
    /// <summary>Head, world. Meaningful while swimming.</summary>
    public Vector3 Head { get; internal set; }
    public Vector3 Velocity { get; internal set; }
    /// <summary>Seconds spent in the water since the last dive in.</summary>
    public float InWater { get; internal set; }

    /// <summary>On foot on the island, or wading. Then Head is the eye position, and Velocity the walking speed.</summary>
    public bool Ashore { get; internal set; }
    /// <summary>On somebody else's raft: Feet are in its frame then, and Head is the eye position.</summary>
    public Stray? Guest { get; internal set; }
    public bool Aboard => !Swimming && !Ashore && Guest == null;
    /// <summary>On a deck, ours or not.</summary>
    public bool OnPlanks => !Swimming && !Ashore;
    /// <summary>In creative play. Head leads, and Feet follow in the frame of the raft: one builds from the air.</summary>
    public bool Flying { get; private set; }
    /// <summary>The raft carries the body along.</summary>
    public bool Carried => Aboard && !Flying;
    /// <summary>Under the feet of someone ashore, world.</summary>
    public Vector3 Ground => Head - Vector3.UnitY * EyeHeight;
    /// <summary>Eye position in the world, on deck or not.</summary>
    public Vector3 Eyes => !Carried ? Head : world.Raft.LocalToWorld(Feet) + Vector3.UnitY * EyeHeight;
    /// <summary>Position in the raft plane, for everything that happens on deck.</summary>
    public Vector2 OnRaft
    {
        get { var l = !Aboard ? world.Raft.WorldToLocal(Head) : Feet; return new(l.X, l.Z); }
    }
    /// <summary>Metres of water above the eyes; negative in the air.</summary>
    public float Submersion => Swimming ? world.Waves.HeightAt(Head.X, Head.Z, world.WaveTime) - Head.Y : -1;
    public bool Underwater => Submersion > 0.05f;
    /// <summary>Among the kelp, well under the surface: nothing big can follow.</summary>
    public bool Hidden => Swimming && Submersion > 1.5f && Head.Y < Seabed.HeightAt(Head.X, Head.Z) + 7 && Seabed.KelpAt(Head.X, Head.Z) > 0.5f;
    /// <summary>The ladder one hangs on: the square it stands in, and the side it leans on.</summary>
    public (Cell cell, int side)? Rungs { get; private set; }
    public bool CanClimb => (Swimming && Submersion < 0.7f || Ashore) && NearestTile(OnRaft) is var (_, d) && d < ClimbReach;

    internal void Step(float dt, in Intents i)
    {
        var view = i.ViewDirection;
        if (view.LengthSquared() < 1e-6f) view = Vector2.UnitX;
        view = Vector2.Normalize(view);
        bool again = i.Up && !_up && _sinceUp < 0.32f;
        _sinceUp = i.Up && !_up ? 0 : _sinceUp + dt;
        _up = i.Up;
        if (Flying ? again || !world.Free : again && world.Free && Submersion < 0.6f) { TakeWing(!Flying); _sinceUp = 9; }
        if (Flying) { Fly(dt, i, view); return; }
        if (Swimming) Swim(dt, i, view); else if (Ashore) Stroll(dt, i, view); else if (Guest is { } host) Visit(dt, i, view, host); else Walk(dt, i, view);
    }

    // --- Air ------------------------------------------------------------------------------------

    bool _up;
    float _sinceUp = 9;

    void TakeWing(bool on)
    {
        if (on)
        {
            Head = Eyes + Vector3.UnitY * (Swimming ? 0.6f : 0);
            (Flying, Swimming, Ashore, Guest, Rungs, InWater, FallSpeed, Velocity) = (true, false, false, null, null, 0, 0, Vector3.Zero);
            return;
        }
        (Flying, FallSpeed, Velocity) = (false, 0, Vector3.Zero);
        Feet = world.Raft.WorldToLocal(Head - Vector3.UnitY * EyeHeight);
        // Falling on an island is walking on it, from high up.
        if (world.Island.HeightAt(Head.X, Head.Z) > -WadeIn && world.Raft.GroundAt(Feet.X, Feet.Z, Feet.Y, 0.05f) == null) Ashore = true;
    }

    internal void StageWing(Vector3 at) { TakeWing(true); Head = at; }

    /// <summary>Slow and along with the raft when close to it, fast far from it. Coming down on something ends the flight.</summary>
    void Fly(float dt, in Intents i, Vector2 view)
    {
        var raft = world.Raft;
        float away = Vector2.Distance(new(Head.X, Head.Z), new(raft.Position.X, raft.Position.Z)) - raft.Radius, far = Math.Clamp((away - 8) / 30, 0, 1);
        var wish = new Vector3(view.X, 0, view.Y) * i.Move.Y + new Vector3(-view.Y, 0, view.X) * i.Move.X;
        if (wish.LengthSquared() > 1) wish = Vector3.Normalize(wish);
        wish *= float.Lerp(4.5f, 16, far);
        wish.Y = (i.Up ? 1 : 0) - (i.Down ? 1 : 0);
        wish.Y *= float.Lerp(3.2f, 9, far);
        Velocity = Vector3.Lerp(Velocity, wish, MathF.Min(1, dt * 7));
        Head += (Velocity + new Vector3(raft.Velocity.X, 0, raft.Velocity.Y) * (1 - far)) * dt;
        var before = Feet;
        Feet = raft.WorldToLocal(Head - Vector3.UnitY * EyeHeight);
        if (raft.GroundAt(Feet.X, Feet.Z, before.Y, 0.05f) is { } floor && Feet.Y <= floor && before.Y >= floor - 0.3f && OnDeck(Feet.X, Feet.Z) && Velocity.Y < 0)
        {
            (Flying, FallSpeed, Feet) = (false, 0, Feet with { Y = floor });
            return;
        }
        if (Velocity.Y < 0 && Under(Ground) is { } host) { Board(host, Ground); return; }
        float land = world.Island.HeightAt(Head.X, Head.Z), sea = world.Waves.HeightAt(Head.X, Head.Z, world.WaveTime);
        if (land > -WadeIn)
        {
            if (Ground.Y > land) return;
            Flying = false;
            Land(new Vector3(Head.X, land, Head.Z));
        }
        else if (Head.Y < sea + 0.1f) (Flying, Swimming, InWater, Head) = (false, true, 0, Head with { Y = sea + 0.05f });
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
        Rungs ??= Grab(wish, grounded);
        if (Rungs is { } ladder) { Climb(dt, ladder, wish, i.Up); return; }
        wish *= WalkSpeed * Pace * dt;
        // On foot the deck edge stops the feet, one axis at a time so that they slide along it. So do walls, always.
        float x = Feet.X, z = Feet.Z;
        if (CanStep(x, z, x + wish.X, z, grounded)) x += wish.X;
        if (CanStep(x, z, x, z + wish.Y, grounded)) z += wish.Y;
        // Furniture pushes the body aside; it slides around corners.
        var free = raft.PushOut(new(x, z), Feet.Y, BodyRadius);
        if (free != new Vector2(x, z))
        {
            if (CanStep(x, z, free.X, free.Y, grounded)) (x, z) = (free.X, free.Y);
            else if (raft.Clearance(new(x, z), Feet.Y) < raft.Clearance(new(Feet.X, Feet.Z), Feet.Y) - 1e-4f) (x, z) = (Feet.X, Feet.Z);
        }
        float y;
        // A real drop, from a table or a chest, is a fall and not a step.
        if (grounded && raft.GroundAt(x, z, Feet.Y) is { } floor && floor > Feet.Y - 0.2f) (y, FallSpeed) = (floor, 0);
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
                    var c = Square.FromLocal(x, z).ToLocal();
                    (x, z) = (x + (c.X - x) * 0.1f, z + (c.Y - z) * 0.1f);
                }
            }
        }
        Feet = new Vector3(x, y, z);
        var feet = world.Raft.LocalToWorld(Feet);
        if (FallSpeed < 0 && Under(feet) is { } host) { Board(host, feet); return; }
        if (y >= -0.05f) return;
        float land = world.Island.HeightAt(feet.X, feet.Z);
        if (land > -WadeIn)
        {
            if (feet.Y > land + 0.03f) return;
            Land(new Vector3(feet.X, land, feet.Z));
            world.Hook.Recall();
            return;
        }
        if (feet.Y + 0.7f > world.Waves.HeightAt(feet.X, feet.Z, world.WaveTime)) return;
        Swimming = true;
        InWater = 0;
        Head = feet + Vector3.UnitY * EyeHeight;
        Velocity = new Vector3(0, FallSpeed * 0.7f, 0);
        world.Hook.Recall();
        world.Events.Enqueue(new(GameEventKind.Splash));
    }

    const float LadderSpeed = 1.7f, Hang = Square.Half - 0.3f;

    /// <summary>The ladder one walks to: from its foot, or from the floor it leads to.</summary>
    (Cell, int)? Grab(Vector2 wish, bool grounded)
    {
        if (wish.LengthSquared() < 0.04f) return null;
        var raft = world.Raft;
        var at = new Vector2(Feet.X, Feet.Z);
        var square = Square.FromLocal(at.X, at.Y);
        int level = Raft.LevelOf(Feet.Y);
        bool Reached(Vector2 n, float least) => Vector2.Dot(at - square.ToLocal(), n) > least && MathF.Abs(Vector2.Dot(at - square.ToLocal(), new(-n.Y, n.X))) < 0.42f && Vector2.Dot(Vector2.Normalize(wish), n) > 0.6f;
        if (raft.Ladders.TryGetValue(new(square, level), out int side) && Reached(Raft.Normal(side), Hang - 0.15f)) return (new(square, level), side);
        if (level > 0 && grounded)
            for (int s = 0; s < 4; s++)
            {
                var below = new Cell(new(square.Q + Square.Directions[s].Q, square.R + Square.Directions[s].R), level - 1);
                if (raft.Ladders.TryGetValue(below, out int leans) && leans == (s + 2) % 4 && Reached(Raft.Normal(s), Square.Half - FeetRadius - 0.1f)) return (below, leans);
            }
        return null;
    }

    /// <summary>Hands and feet on the rungs: pushing toward the ladder goes up and over the top, pulling away goes down.</summary>
    void Climb(float dt, (Cell cell, int side) ladder, Vector2 wish, bool letGo)
    {
        var raft = world.Raft;
        var (n, c) = (Raft.Normal(ladder.side), ladder.cell.Square.ToLocal());
        var across = new Vector2(-n.Y, n.X);
        var at = new Vector2(Feet.X, Feet.Z) - c;
        float low = ladder.cell.Level * Raft.Storey, top = low + Raft.Storey, push = Vector2.Dot(wish, n);
        float near = Vector2.Dot(at, n), off = Vector2.Dot(at, across), y = Feet.Y;
        FallSpeed = 0;
        if (letGo || !raft.Ladders.ContainsKey(ladder.cell)) { Rungs = null; return; }
        float Toward(float from, float to, float by) => from < to ? MathF.Min(to, from + by) : MathF.Max(to, from - by);
        off = Toward(off, 0, dt);
        if (push > 0.2f && y < top) (y, near) = (MathF.Min(top, y + push * LadderSpeed * dt), Toward(near, Hang, dt));
        else if (push > 0.2f)
        {
            // Over the last rung, if there is a floor beyond and no wall in the way.
            var beyond = new Cell(new(ladder.cell.Square.Q + Square.Directions[ladder.side].Q, ladder.cell.Square.R + Square.Directions[ladder.side].R), ladder.cell.Level + 1);
            var next = near + push * WalkSpeed * 0.7f * dt;
            if (raft.TileAt(beyond) != null && !raft.WallBetween(c + n * near + across * off, c + n * next + across * off, top, BodyRadius)) near = next;
            if (near > Square.Half + FeetRadius + 0.01f) Rungs = null;
        }
        else if (push < -0.2f && y >= top && near > Hang + 0.01f) near = MathF.Max(Hang, near + push * WalkSpeed * 0.7f * dt);
        else if (push < -0.2f)
        {
            (y, near) = (y + push * LadderSpeed * dt, Toward(near, Hang, dt));
            if (y <= low) (y, Rungs) = (low, null);
        }
        var p = c + n * near + across * off;
        Feet = new(p.X, y, p.Y);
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

    // --- Somebody else's raft -------------------------------------------------------------------

    /// <summary>The abandoned raft these feet are coming down on.</summary>
    Stray? Under(Vector3 feet)
    {
        foreach (var s in world.Strays.Close) if (s.DeckAt(feet.X, feet.Z) is { } deck && feet.Y <= deck + 0.02f && feet.Y > deck - 0.4f) return s;
        return null;
    }

    /// <summary>The abandoned raft a swimmer can pull themselves up on.</summary>
    public Stray? Beside => !Swimming || Submersion >= 0.7f ? null
        : world.Strays.Close.FirstOrDefault(s => Vector2.Distance(new(Head.X, Head.Z), s.Centre) < s.Radius + 1 && s.ToLocal(Head) is var h && s.From(new(h.X, h.Z)).distance < ClimbReach);

    /// <summary>Onto its deck, both feet on the planks.</summary>
    internal void Board(Stray s, Vector3 feet)
    {
        var l = s.ToLocal(feet);
        var p = Inside(s, new(l.X, l.Z));
        if (s.PushOut(p, BodyRadius) is var free && s.Holds(free)) p = free;
        (Guest, Swimming, Ashore, Flying, Rungs, InWater, FallSpeed, Velocity) = (s, false, false, false, null, 0, 0, Vector3.Zero);
        Feet = new(p.X, 0, p.Y);
        Head = s.ToWorld(Feet) + Vector3.UnitY * EyeHeight;
        world.Hook.Recall();
        world.Events.Enqueue(new(GameEventKind.CameAboard, Count: (int)s.Kind));
    }

    static Vector2 Inside(Stray s, Vector2 p)
    {
        for (int k = 0; k < 40 && !s.Holds(p); k++) p += (s.Squares.MinBy(q => q.From(p).distance).ToLocal() - p) * 0.12f;
        return p;
    }

    /// <summary>As on our own deck: the edge stops the feet, and only a jump leaves it, for the water or for the raft beside it.</summary>
    void Visit(float dt, in Intents i, Vector2 view, Stray s)
    {
        var at = new Vector2(Feet.X, Feet.Z);
        bool grounded = FallSpeed <= 0 && Feet.Y <= 0.02f && s.Holds(at);
        if (i.Up && grounded) (FallSpeed, grounded) = (JumpSpeed, false);
        var fwd = Vector3.Transform(new Vector3(view.X, 0, view.Y), Quaternion.Inverse(s.Rotation));
        var f = Vector2.Normalize(new Vector2(fwd.X, fwd.Z));
        var wish = f * i.Move.Y + new Vector2(-f.Y, f.X) * i.Move.X;
        if (wish.LengthSquared() > 1) wish = Vector2.Normalize(wish);
        wish *= WalkSpeed * Pace * dt;
        var p = at;
        if (!grounded || s.Holds(p with { X = p.X + wish.X })) p.X += wish.X;
        if (!grounded || s.Holds(p with { Y = p.Y + wish.Y })) p.Y += wish.Y;
        if (s.PushOut(p, BodyRadius) is var free && free != p) p = !grounded || s.Holds(free) ? free : at;
        float y = 0;
        if (grounded) FallSpeed = 0;
        else
        {
            FallSpeed -= 9.81f * dt;
            y = Feet.Y + FallSpeed * dt;
            if (y <= 0 && Feet.Y > -0.05f && s.From(p).distance <= 0) (p, y, FallSpeed) = (Inside(s, p), 0, 0);
        }
        Feet = new(p.X, y, p.Y);
        var feet = s.ToWorld(Feet);
        Velocity = Vector3.Zero;
        Head = feet + Vector3.UnitY * EyeHeight;
        if (FallSpeed >= 0) return;
        var l = world.Raft.WorldToLocal(feet);
        if (world.Raft.GroundAt(l.X, l.Z, l.Y + 0.35f, 0.05f) is { } floor && l.Y <= floor + 0.02f)
        {
            float speed = FallSpeed;
            PutOnDeck(new(l.X, l.Z));
            (Feet, FallSpeed) = (Feet with { Y = floor }, speed);
            world.Events.Enqueue(new(GameEventKind.ClimbedAboard));
            return;
        }
        if (feet.Y + 0.7f > world.Waves.HeightAt(feet.X, feet.Z, world.WaveTime)) return;
        (Guest, Swimming, InWater, Velocity) = (null, true, 0, new Vector3(0, FallSpeed * 0.7f, 0));
        world.Hook.Recall();
        world.Events.Enqueue(new(GameEventKind.Splash));
    }

    /// <summary>A swimmer slides along its side, or passes underneath.</summary>
    Vector3 Around(Stray s, Vector3 next)
    {
        const float under = -0.5f;
        if (Vector2.Distance(new(next.X, next.Z), s.Centre) > s.Radius + 1) return next;
        var l = s.ToLocal(next);
        var p = new Vector2(l.X, l.Z);
        if (l.Y < under || s.From(p).distance > HullMargin) return next;
        if (s.ToLocal(Head).Y < under + 0.05f) return s.ToWorld(l with { Y = under - 0.01f });
        for (int k = 0; k < 60 && s.From(p) is var (d, away) && d <= HullMargin; k++) p += away * 0.05f;
        return s.ToWorld(new(p.X, l.Y, p.Y));
    }

    // --- Island ---------------------------------------------------------------------------------

    /// <summary>Metres of water where a swimmer finds their feet, and where a wader loses them.</summary>
    const float WadeIn = 1.15f, WadeOut = 1.35f, LandSpeed = 3.3f, Steepest = 1.25f;

    void Land(Vector3 ground)
    {
        (Swimming, Ashore, InWater, FallSpeed) = (false, true, 0, 0);
        Head = ground + Vector3.UnitY * EyeHeight;
        Velocity = Vector3.Zero;
        world.Events.Enqueue(new(GameEventKind.SteppedAshore));
    }

    /// <summary>Seconds before the legs answer again after a blow.</summary>
    float _stagger;

    /// <summary>Thrown back by something heavy.</summary>
    internal void Knock(Vector2 way)
    {
        if (!Ashore) return;
        (_stagger, FallSpeed) = (0.45f, 2.2f);
        Velocity = new Vector3(way.X, 0, way.Y) * 6.5f;
        Head += Vector3.UnitY * 0.05f;
    }

    void Stroll(float dt, in Intents i, Vector2 view)
    {
        _stagger = MathF.Max(0, _stagger - dt);
        var isle = world.Island;
        var feet = Ground;
        float here = isle.HeightAt(feet.X, feet.Z);
        bool grounded = FallSpeed <= 0 && feet.Y <= here + 0.03f;
        if (i.Up && grounded)
        {
            if (CanClimb) { ClimbOut(); return; }
            (FallSpeed, grounded) = (JumpSpeed, false);
        }
        var wish = view * i.Move.Y + new Vector2(-view.Y, view.X) * i.Move.X;
        if (wish.LengthSquared() > 1) wish = Vector2.Normalize(wish);
        wish *= LandSpeed * Pace * float.Lerp(1, 0.45f, Math.Clamp(-here / WadeIn, 0, 1));
        var walk = Vector2.Lerp(new(Velocity.X, Velocity.Z), wish, MathF.Min(1, dt * (_stagger > 0 ? 2.5f : 12)));
        var from = new Vector2(feet.X, feet.Z);
        var to = from;
        // One axis at a time: a slope too steep is followed, not climbed.
        foreach (var step in new[] { new Vector2(walk.X * dt, 0), new Vector2(0, walk.Y * dt) })
        {
            var next = to + step;
            float rise = isle.HeightAt(next.X, next.Y) - MathF.Max(feet.Y, isle.HeightAt(to.X, to.Y));
            if (rise <= step.Length() * Steepest + 1e-5f) to = next;
        }
        to = Outside(isle.Collide(to, 0.28f), HullMargin);
        var chest = new Vector3(to.X, feet.Y + 1, to.Y);
        var clear = world.Wrecks.Collide(new Vector3(from.X, feet.Y + 1, from.Y), chest);
        to = new(clear.X, clear.Z);
        float ground = isle.HeightAt(to.X, to.Y), y;
        if (grounded) (y, FallSpeed) = (ground, 0);
        else
        {
            FallSpeed -= 9.81f * dt;
            y = feet.Y + FallSpeed * dt;
            if (y <= ground) (y, FallSpeed) = (ground, 0);
        }
        var moved = (to - from) / dt;
        Velocity = new Vector3(moved.X, 0, moved.Y);
        Head = new Vector3(to.X, y + EyeHeight, to.Y);
        if (ground > -WadeOut || y > -WadeOut) return;
        (Ashore, Swimming, InWater) = (false, true, 0);
        Head = Head with { Y = world.Waves.HeightAt(to.X, to.Y, world.WaveTime) + 0.05f };
    }

    /// <summary>Pushed out of the hull, sideways.</summary>
    Vector2 Outside(Vector2 at, float near)
    {
        var l = world.Raft.WorldToLocal(new Vector3(at.X, world.Raft.Position.Y, at.Y));
        var p = new Vector2(l.X, l.Z);
        if (NearestTile(p).distance > near) return at;
        for (int k = 0; k < 60; k++)
        {
            var (square, d) = NearestTile(p);
            if (d > near) break;
            p += square.From(p).away * 0.05f;
        }
        var w = world.Raft.LocalToWorld(new Vector3(p.X, l.Y, p.Y));
        return new(w.X, w.Z);
    }

    // --- Sea ------------------------------------------------------------------------------------

    void Swim(float dt, in Intents i, Vector2 view)
    {
        InWater += dt;
        if (i.Up && CanClimb) { ClimbOut(); return; }
        float sub = Submersion;
        if (i.Up && Beside is { } deck) { Board(deck, Head); return; }
        float pitch = Math.Clamp(i.LookY, -1, 1);
        // Near the surface, looking slightly down does not dive: the swimmer keeps the head out.
        bool surface = sub < 0.5f && pitch > -0.45f && !i.Down;
        var flat = new Vector3(view.X, 0, view.Y);
        var fwd = surface ? flat : flat * MathF.Sqrt(1 - pitch * pitch) + Vector3.UnitY * pitch;
        var wish = fwd * i.Move.Y + new Vector3(-view.Y, 0, view.X) * i.Move.X;
        if (i.Up) wish.Y += 1;
        if (i.Down) wish.Y -= 1;
        if (wish.LengthSquared() > 1) wish = Vector3.Normalize(wish);
        wish *= (surface ? SwimSpeed : DiveSpeed) * Pace * (world.Wears(Item.Flippers) ? 1.4f : 1);
        if (surface || sub < 0.3f && wish.Y >= 0) wish.Y = Math.Clamp((sub + 0.13f) * 4f, -3, 3); // floats, eyes above water
        else if (wish.LengthSquared() < 0.01f) wish.Y = 0.18f; // lungs lift a diver at rest
        Velocity = Vector3.Lerp(Velocity, wish, MathF.Min(1, dt * (surface ? 5f : 2.6f)));
        var c = world.Raft.Anchored ? Vector2.Zero : world.Wind.Current;
        var next = Head + (Velocity + new Vector3(c.X, 0, c.Y)) * dt;
        float top = world.Waves.HeightAt(next.X, next.Z, world.WaveTime) + 0.2f, bottom = world.GroundAt(next.X, next.Z) + 0.45f;
        next.Y = Math.Clamp(next.Y, bottom, MathF.Max(bottom, top));
        next = world.Crags.Collide(world.Wrecks.Collide(Head, next), 0.35f);
        next = AvoidHull(next);
        foreach (var s in world.Strays.Close) next = Around(s, next);
        Head = next;
        float land = world.Island.HeightAt(Head.X, Head.Z);
        if (land > -WadeIn) Land(new Vector3(Head.X, land, Head.Z));
    }

    /// <summary>The raft is solid: a swimmer slides along its side, or passes underneath.</summary>
    Vector3 AvoidHull(Vector3 next)
    {
        var l = world.Raft.WorldToLocal(next);
        var p = new Vector2(l.X, l.Z);
        if (l.Y < HullBottom || NearestTile(p).distance > HullMargin) return next;
        if (world.Raft.WorldToLocal(Head).Y < HullBottom + 0.05f)
            return world.Raft.LocalToWorld(l with { Y = HullBottom - 0.01f });
        for (int k = 0; k < 60; k++)
        {
            var (square, d) = NearestTile(p);
            if (d > HullMargin) break;
            p += square.From(p).away * 0.05f;
        }
        return world.Raft.LocalToWorld(new Vector3(p.X, l.Y, p.Y));
    }

    (Square square, float distance) NearestTile(Vector2 p)
    {
        (Square square, float distance) best = (default, float.MaxValue);
        foreach (var h in world.Raft.Tiles.Keys)
        {
            float d = h.From(p).distance;
            if (d < best.distance) best = (h, d);
        }
        return best;
    }

    void ClimbOut()
    {
        var (square, _) = NearestTile(OnRaft);
        var c = square.ToLocal();
        var p = c + Vector2.Clamp(OnRaft - c, new(-0.4f), new(0.4f));
        PutOnDeck(p);
        world.Events.Enqueue(new(GameEventKind.ClimbedAboard));
    }

    public void PutOnDeck(Vector2 p)
    {
        (Swimming, Ashore, Guest, Flying, InWater, FallSpeed, Velocity, Rungs) = (false, false, null, false, 0, 0, Vector3.Zero, null);
        Feet = new Vector3(p.X, 0, p.Y);
    }

    /// <summary>After a tile is lost under the feet, gravity does the rest; nothing to do here.</summary>
    internal SaveData.PlayerData Save() => new(Swimming, Ashore, Guest != null, Feet, FallSpeed, Head, Velocity, InWater);

    internal void Load(SaveData.PlayerData d) =>
        (Swimming, Ashore, Feet, FallSpeed, Head, Velocity, InWater) = (d.Swimming, d.Ashore, d.Feet, d.FallSpeed, d.Head, d.Velocity, d.InWater);
}
