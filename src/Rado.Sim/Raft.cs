using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>A square of the raft's grid, in its local XZ plane.</summary>
public readonly record struct Square(int Q, int R)
{
    /// <summary>Length of a side (m).</summary>
    public const float Side = 1.5f, Half = Side / 2;

    /// <summary>The four sides. The opposite of side s is s + 2.</summary>
    public static readonly Square[] Directions = [new(1, 0), new(0, -1), new(-1, 0), new(0, 1)];

    public IEnumerable<Square> Neighbors()
    {
        var self = this;
        return Directions.Select(d => new Square(self.Q + d.Q, self.R + d.R));
    }

    public Vector2 ToLocal() => new(Q * Side, R * Side);
    public static Square FromLocal(float x, float z) => new((int)MathF.Round(x / Side), (int)MathF.Round(z / Side));

    /// <summary>Way out of this square from a point: metres to its edge (0 inside) and the direction to move away.</summary>
    public (float distance, Vector2 away) From(Vector2 p)
    {
        var o = p - ToLocal();
        var past = o - Vector2.Clamp(o, new(-Half), new(Half));
        if (past.LengthSquared() > 1e-8f) return (past.Length(), Vector2.Normalize(past));
        return (0, MathF.Abs(o.X) >= MathF.Abs(o.Y) ? new(o.X < 0 ? -1 : 1, 0) : new(0, o.Y < 0 ? -1 : 1));
    }
}

public enum Station { None, SolarStill, Streamer, Sail, Anchor, Smelter, Lantern, Desk, Grill, Planter, Hammock,
    // Furniture and decoration: nothing but comfort (the bed is slept in, the lamp shines).
    Table, Chair, Bench, Rocker, Shelf, Cupboard, Bed, PottedPlant, Vase, Clock, Rug, Flag, OilLamp,
    // Things are put away in these.
    Crate, Chest, Trunk,
    Purifier,
    Trophy,
    Plot, Scarecrow, Pot,
    Engine, Helm,
    /// <summary>Grass, for the animals.</summary>
    Pasture }

public sealed class Tile
{
    /// <summary>0..100. The shark eats it; one plank repairs it.</summary>
    public float Health { get; set; } = 100f;
    /// <summary>Metal plates under a foundation: the shark leaves it alone.</summary>
    public bool Armored { get; set; }
    /// <summary>A frame with a net in it instead of planks. It can be walked on, and carries walls but no station.</summary>
    public bool Net { get; init; }
    public const int NetRoom = 10;
    /// <summary>What the net has stopped, waiting to be taken.</summary>
    public List<DebrisKind> Caught { get; } = [];
    public bool HasRoom => Net && Caught.Count < NetRoom;

    internal SaveData.TileData Save(Cell c) => new(c.Square.Q, c.Square.R, c.Level, Health, Armored, Net, [.. Caught]);
    internal static Tile Load(SaveData.TileData t)
    {
        var tile = new Tile { Net = t.Net, Health = t.Health, Armored = t.Armored };
        tile.Caught.AddRange(t.Caught);
        return tile;
    }
}

/// <summary>
/// The raft. PMV buoyancy is kinematic: height and tilt follow a plane fitted to the Gerstner surface
/// under the tiles, smoothed. It drifts downwind, faster than the debris, unless a sail or an anchor says otherwise (ADR 0008).
/// </summary>
public sealed partial class Raft
{
    public const float Freeboard = 0.28f;
    /// <summary>Speed of the raft with no sail (m/s). It outruns the debris, which therefore comes from ahead.</summary>
    public const float Drift = 1.3f;
    public const float SailSpeed = 2.9f;
    /// <summary>In the lagoon of an atoll there is no wind on the water: the tide carries a raft without a sail instead.</summary>
    public Vector2? Tide { get; internal set; }
    /// <summary>Someone is overboard: the lifeline trails in the water and the raft goes no faster than the sea.</summary>
    public bool Trailing { get; internal set; }
    /// <summary>Direction away from the shore the raft touches, if any.</summary>
    public Vector2? Shore { get; internal set; }
    /// <summary>Which way round the island it slides: 1 or -1.</summary>
    public int ShoreWay { get; internal set; } = -1;
    /// <summary>Beached or moored: it stays where it is.</summary>
    public bool Held { get; internal set; }

    public Dictionary<Square, Tile> Tiles { get; } = [];
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public float Yaw { get; set; }
    public Vector2 Velocity { get; set; }

    /// <summary>The raft slides around a mast that pierces the surface.</summary>
    internal void PushOff(Vector2 mast, float thick = 0.4f)
    {
        var to = new Vector2(Position.X, Position.Z) - mast;
        float d = to.Length(), near = Radius + thick;
        if (d >= near) return;
        to = d > 1e-3f ? to / d : Vector2.UnitX;
        Position += new Vector3(to.X, 0, to.Y) * MathF.Min(near - d, 0.03f);
        float inward = Vector2.Dot(Velocity, to);
        if (inward < 0) Velocity -= to * inward;
    }

    /// <summary>Side by side with a moored raft: neither goes under the other. Ours gives way, and slides along to the nearer end.</summary>
    internal void Rub(Stray other)
    {
        const float gap = Square.Half + 0.2f;
        var off = new Vector2(Position.X, Position.Z) - other.Centre;
        if (off.Length() > Radius + other.Radius + 1) return;
        (float deep, Vector2 way) worst = (0, default);
        foreach (var s in other.Squares)
        {
            var l = WorldToLocal(other.ToWorld(new(s.ToLocal().X, 0, s.ToLocal().Y)));
            foreach (var mine in Tiles.Keys)
                if (mine.From(new(l.X, l.Z)) is var (d, away) && gap - d > worst.deep) worst = (gap - d, away);
        }
        if (worst.deep <= 0) return;
        var w = Vector3.Transform(new Vector3(worst.way.X, 0, worst.way.Y), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw));
        var toward = new Vector2(w.X, w.Z);
        Position -= w * MathF.Min(worst.deep, 0.04f);
        float inward = Vector2.Dot(Velocity, toward);
        if (inward > 0) Velocity -= toward * inward;
        if (Held || Anchored) return;
        var along = new Vector2(-toward.Y, toward.X);
        Velocity += along * (Vector2.Dot(off, along) >= 0 ? 1 : -1) * 0.015f;
    }

    Vector3 _smoothedNormal = Vector3.UnitY;

    public Raft()
    {
        Tiles[new Square(0, 0)] = new Tile();
        foreach (var s in new Square[] { new(1, 0), new(0, 1), new(1, 1) }) Tiles[s] = new Tile();
    }

    internal SaveData.RaftData Save() => new(Position, Rotation, Yaw, Velocity, _smoothedNormal,
        [.. AllTiles().Select(t => t.tile.Save(t.cell))],
        [.. Edges.Select(e => new SaveData.PieceData(e.Value, e.Key.Square.Q, e.Key.Square.R, e.Key.Level, e.Key.Side))
            , .. Stairs.Select(s => new SaveData.PieceData(Piece.Stairs, s.Key.Square.Q, s.Key.Square.R, s.Key.Level, s.Value))
            , .. Ladders.Select(l => new SaveData.PieceData(Piece.Ladder, l.Key.Square.Q, l.Key.Square.R, l.Key.Level, l.Value))
            , .. Roofs.Select(r => new SaveData.PieceData(r.Value, r.Key.Square.Q, r.Key.Square.R, r.Key.Level, 0))],
        [.. Fixtures.Select(f => f.Save())], Throttle);

    internal void Load(SaveData.RaftData d)
    {
        (Position, Rotation, Yaw, Velocity, _smoothedNormal, Throttle) = (d.Position, d.Rotation, d.Yaw, d.Velocity, d.Normal, d.Throttle);
        Tiles.Clear();
        foreach (var t in d.Tiles)
        {
            if (t.Level == 0) Tiles[new Square(t.Q, t.R)] = Tile.Load(t);
            else Floors[new Cell(new Square(t.Q, t.R), t.Level)] = Tile.Load(t);
        }
        Fixtures.Clear();
        Fixtures.AddRange(d.Fixtures.Select(Fixture.Load));
        foreach (var p in d.Pieces) Add(new Spot(p.Piece, new Square(p.Q, p.R), p.Level, p.Side));
    }

    /// <summary>Approximate radius (m) of the raft around its origin.</summary>
    public float Radius => Tiles.Keys.Max(h => h.ToLocal().Length()) + Square.Half * 1.3f;

    /// <summary>Metres from the edge of the raft to a point beside it, 0 aboard (raft-local).</summary>
    public float DistanceTo(Vector2 p) => Tiles.Keys.Min(s => s.From(p).distance);

    public bool CanPlace(Square h) => !Tiles.ContainsKey(h) && h.Neighbors().Any(Tiles.ContainsKey);

    public Vector3 LocalToWorld(Vector3 local) => Position + Vector3.Transform(local, Rotation);

    public Vector3 WorldToLocal(Vector3 world) => Vector3.Transform(world - Position, Quaternion.Inverse(Rotation));

    public void Step(float dt, float t, Waves waves, Wind wind)
    {
        bool anchored = Anchored;
        var (sail, steam) = (SailPush(wind), SteamPush());
        var target = anchored || Held ? Vector2.Zero : Trailing ? wind.Current
            : steam is { } push ? push + (sail ?? wind.Direction * Drift * 0.5f) * 0.4f : sail ?? Tide ?? wind.Direction * Drift;
        if (Shore is { } off)
        {
            // Never through the beach: it slides along until it is free.
            float into = Vector2.Dot(target, off);
            if (into < 0) target -= off * into;
            var along = new Vector2(-off.Y, off.X);
            // Left to itself, it keeps to one way round: in a hollow bay it would go back and forth for ever.
            float side = Vector2.Dot(target, along) * ShoreWay;
            if (!Held && !anchored && sail == null && steam == null && side < 1.2f) target += along * ShoreWay * (1.2f - side) + off * 0.05f;
            float inward = Vector2.Dot(Velocity, off);
            if (inward < 0) Velocity -= off * inward;
        }
        // It answers the rudder better with some way on.
        float most = 0.42f / (1 + MathF.Max(0, Tiles.Count - 4) * 0.025f) * Math.Clamp(Velocity.Length() / 2.5f, 0.3f, 1);
        Swing = anchored || Held ? 0 : Swing + (Rudder * most - Swing) * MathF.Min(1, dt * 1.4f);
        if (MathF.Abs(Swing) > 1e-5f) TurnBy(Swing * dt);
        Velocity = Vector2.Lerp(Velocity, target, MathF.Min(1f, dt * (anchored || Trailing || Held ? 1.5f : 0.6f)));

        var yawRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw);
        float sumH = 0;
        var normal = Vector3.Zero;
        foreach (var h in Tiles.Keys)
        {
            var l = h.ToLocal();
            var w = Position + Vector3.Transform(new Vector3(l.X, 0, l.Y), yawRot);
            sumH += waves.HeightAt(w.X, w.Z, t);
            normal += waves.NormalAt(w.X, w.Z, t, 1.5f);
        }
        float h0 = sumH / Tiles.Count + Freeboard;
        // Bigger rafts average out more waves: they are steadier.
        normal = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, Vector3.Normalize(normal), 0.9f));
        _smoothedNormal = Vector3.Normalize(Vector3.Lerp(_smoothedNormal, normal, MathF.Min(1f, dt * 9f)));

        var y = Position.Y + (h0 - Position.Y) * MathF.Min(1f, dt * 14f);
        Position = new Vector3(Position.X + Velocity.X * dt, y, Position.Z + Velocity.Y * dt);

        var tilt = FromTo(Vector3.UnitY, _smoothedNormal);
        Rotation = Quaternion.Normalize(tilt * Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw));
    }

    public bool Anchored => Fixtures.Any(f => f is { Station: Station.Anchor, Open: true });

    /// <summary>World direction a sail pushes toward.</summary>
    public Vector2 SailDirection(Fixture sail) => new(MathF.Cos(sail.Turn - Yaw), MathF.Sin(sail.Turn - Yaw));
    public float SailTurnFor(Vector2 world) => MathF.Atan2(world.Y, world.X) + Yaw;

    /// <summary>
    /// Velocity under sail, null with no sail set. It goes wherever the sail points: full speed downwind, a little less across,
    /// slowly against the wind, as if it tacked (ADR 0011). More sails do not go faster.
    /// </summary>
    public Vector2? SailPush(Wind wind)
    {
        var sum = Vector2.Zero;
        int n = 0;
        foreach (var sail in Fixtures)
        {
            if (sail is not { Station: Station.Sail, Open: true }) continue;
            var dir = SailDirection(sail);
            float d = Vector2.Dot(dir, wind.Direction);
            sum += dir * (d >= 0 ? 0.8f + 0.2f * d : 0.8f + 0.35f * d);
            n++;
        }
        return n == 0 ? null : sum / n * SailSpeed * (0.8f + 0.5f * wind.Strength);
    }

    // --- Steering -----------------------------------------------------------------------------------

    /// <summary>m/s behind an engine that is strong enough.</summary>
    public const float SteamSpeed = 4.4f;
    /// <summary>Squares one engine pushes at full speed.</summary>
    public const int PerEngine = 16;
    /// <summary>The wheel says which way is forward. The first one put down rules.</summary>
    public Fixture? Helm => Fixtures.FirstOrDefault(f => f.Station == Station.Helm);
    /// <summary>Where the bow points, world.</summary>
    public Vector2? Bow => Helm is { } h ? SailDirection(h) : null;
    /// <summary>-1 back, 0 stopped, 1 half speed, 2 full speed.</summary>
    public int Throttle { get; internal set; }
    /// <summary>-1 left, 1 right. It comes back to the middle when nobody holds the wheel.</summary>
    public float Rudder { get; internal set; }
    /// <summary>Radians per second, to the right.</summary>
    public float Swing { get; private set; }
    /// <summary>Engines with a fire in them.</summary>
    public int Lit => Fixtures.Count(f => f is { Station: Station.Engine, Fuel: > 0 });
    /// <summary>The propellers turn.</summary>
    public bool Steaming => Throttle != 0 && Helm != null && !Anchored && !Held && !Trailing && Lit > 0;

    /// <summary>Velocity the engines give, null when they do not run.</summary>
    public Vector2? SteamPush() => !Steaming ? null
        : Bow!.Value * SteamSpeed * MathF.Min(1, MathF.Sqrt(Lit * (float)PerEngine / Tiles.Count)) * Throttle switch { 2 => 1, 1 => 0.55f, _ => -0.4f };

    /// <summary>Turns to the right around the middle of the deck, and what way it has turns with it.</summary>
    internal void TurnBy(float angle)
    {
        var sum = Vector2.Zero;
        foreach (var s in Tiles.Keys) sum += s.ToLocal();
        var middle = new Vector3(sum.X, 0, sum.Y) / Tiles.Count;
        var before = Vector3.Transform(middle, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw));
        Yaw = MathF.IEEERemainder(Yaw - angle, MathF.Tau);
        Position += before - Vector3.Transform(middle, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw));
        Velocity = Vector2.Transform(Velocity, Matrix3x2.CreateRotation(angle * 0.7f));
    }

    /// <summary>One paddle stroke. A big raft barely notices.</summary>
    internal void Paddle(Vector2 direction)
    {
        if (!Anchored) Velocity += direction * 1.05f / (1 + MathF.Max(0, Tiles.Count - 4) * 0.03f);
    }

    static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        var axis = Vector3.Cross(a, b);
        float d = Vector3.Dot(a, b);
        if (axis.LengthSquared() < 1e-8f) return Quaternion.Identity;
        return Quaternion.Normalize(new Quaternion(axis, 1 + d));
    }
}
