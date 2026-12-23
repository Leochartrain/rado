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
    Trophy }

public sealed class Tile
{
    public Station Station
    {
        get => _station;
        set => (_station, Store) = (value, Recipes.Room(value) is var room and > 0 ? new Inventory(room) : null);
    }
    Station _station;
    /// <summary>What a chest holds. Null for everything else.</summary>
    public Inventory? Store { get; private set; }
    /// <summary>Water stored in a solar still (whole units are drinkable).</summary>
    public float StillWater { get; set; }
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
    /// <summary>Sail set, or anchor on the bottom.</summary>
    public bool Open { get; set; }
    /// <summary>Where the sail pushes, or which way the rest was put down: radians in the raft's XZ plane.</summary>
    public float Turn { get; set; }
    /// <summary>What is melting, cooking or growing there, and for how many more seconds.</summary>
    public Item? Melting { get; set; }
    public float MeltLeft { get; set; }

    internal SaveData.TileData Save(Cell c) => new(c.Square.Q, c.Square.R, c.Level, Station, StillWater, Health, Armored, Open, Turn, Melting, MeltLeft, Net, [.. Caught], Store?.Save());
    internal static Tile Load(SaveData.TileData t)
    {
        var tile = Bare(t);
        tile.Caught.AddRange(t.Caught);
        if (t.Store != null) tile.Store?.Load(t.Store);
        return tile;
    }
    static Tile Bare(SaveData.TileData t) => new()
    {
        Net = t.Net,
        Station = t.Station, StillWater = t.StillWater, Health = t.Health, Armored = t.Armored, Open = t.Open, Turn = t.Turn, Melting = t.Melting, MeltLeft = t.MeltLeft,
    };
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
            , .. Roofs.Select(r => new SaveData.PieceData(Piece.Roof, r.Square.Q, r.Square.R, r.Level, 0))]);

    internal void Load(SaveData.RaftData d)
    {
        (Position, Rotation, Yaw, Velocity, _smoothedNormal) = (d.Position, d.Rotation, d.Yaw, d.Velocity, d.Normal);
        Tiles.Clear();
        foreach (var t in d.Tiles)
        {
            if (t.Level == 0) Tiles[new Square(t.Q, t.R)] = Tile.Load(t);
            else Floors[new Cell(new Square(t.Q, t.R), t.Level)] = Tile.Load(t);
        }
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
        var target = anchored || Held ? Vector2.Zero : Trailing ? wind.Current : SailPush(wind) ?? Tide ?? wind.Direction * Drift;
        if (Shore is { } off)
        {
            // Never through the beach: it slides along until it is free.
            float into = Vector2.Dot(target, off);
            if (into < 0) target -= off * into;
            var along = new Vector2(-off.Y, off.X);
            // Left to itself, it keeps to one way round: in a hollow bay it would go back and forth for ever.
            float side = Vector2.Dot(target, along) * ShoreWay;
            if (!Held && !anchored && SailPush(wind) == null && side < 1.2f) target += along * ShoreWay * (1.2f - side) + off * 0.05f;
            float inward = Vector2.Dot(Velocity, off);
            if (inward < 0) Velocity -= off * inward;
        }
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

    public bool Anchored => AllTiles().Any(t => t.tile is { Station: Station.Anchor, Open: true });

    /// <summary>World direction a sail pushes toward.</summary>
    public Vector2 SailDirection(Tile sail) => new(MathF.Cos(sail.Turn - Yaw), MathF.Sin(sail.Turn - Yaw));
    public float SailTurnFor(Vector2 world) => MathF.Atan2(world.Y, world.X) + Yaw;

    /// <summary>
    /// Velocity under sail, null with no sail set. It goes wherever the sail points: full speed downwind, a little less across,
    /// slowly against the wind, as if it tacked (ADR 0011). More sails do not go faster.
    /// </summary>
    public Vector2? SailPush(Wind wind)
    {
        var sum = Vector2.Zero;
        int n = 0;
        foreach (var (_, tile) in AllTiles())
        {
            if (tile is not { Station: Station.Sail, Open: true }) continue;
            var dir = SailDirection(tile);
            float d = Vector2.Dot(dir, wind.Direction);
            sum += dir * (d >= 0 ? 0.8f + 0.2f * d : 0.8f + 0.35f * d);
            n++;
        }
        return n == 0 ? null : sum / n * SailSpeed * (0.8f + 0.5f * wind.Strength);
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
