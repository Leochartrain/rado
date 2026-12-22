using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

/// <summary>Axial hex coordinate, pointy-top layout in the raft's local XZ plane.</summary>
public readonly record struct Hex(int Q, int R)
{
    /// <summary>Center-to-corner radius: 1.2 m flat-to-flat.</summary>
    public const float Size = 0.6f / 0.8660254f;

    public static readonly Hex[] Directions = [new(1, 0), new(1, -1), new(0, -1), new(-1, 0), new(-1, 1), new(0, 1)];

    public IEnumerable<Hex> Neighbors()
    {
        var self = this;
        return Directions.Select(d => new Hex(self.Q + d.Q, self.R + d.R));
    }

    public Vector2 ToLocal() => new(Size * MathF.Sqrt(3) * (Q + R / 2f), Size * 1.5f * R);

    public static Hex FromLocal(float x, float z)
    {
        float q = (MathF.Sqrt(3) / 3f * x - 1f / 3f * z) / Size;
        float r = (2f / 3f * z) / Size;
        return Round(q, r);
    }

    static Hex Round(float q, float r)
    {
        float s = -q - r;
        int rq = (int)MathF.Round(q), rr = (int)MathF.Round(r), rs = (int)MathF.Round(s);
        float dq = MathF.Abs(rq - q), dr = MathF.Abs(rr - r), ds = MathF.Abs(rs - s);
        if (dq > dr && dq > ds) rq = -rr - rs;
        else if (dr > ds) rr = -rq - rs;
        return new Hex(rq, rr);
    }
}

public enum Station { None, SolarStill, Net }

public sealed class Tile
{
    public Station Station { get; set; }
    /// <summary>Water stored in a solar still (whole units are drinkable).</summary>
    public float StillWater { get; set; }
    /// <summary>0..100. The shark eats it; one plank of driftwood repairs it.</summary>
    public float Health { get; set; } = 100f;
}

/// <summary>
/// The raft. PMV buoyancy is kinematic: height and tilt follow a plane fitted to the Gerstner surface
/// under the tiles, smoothed. Drift follows the current, slowed by the sea anchor (ADR 0004/0005).
/// </summary>
public sealed class Raft
{
    public const float Freeboard = 0.28f;
    public const float SeaAnchorFactor = 0.35f; // raft drifts at 35% of current: debris overtakes it

    public Dictionary<Hex, Tile> Tiles { get; } = [];
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public float Yaw { get; set; }
    public Vector2 Velocity { get; set; }
    public Vector2 ExternalPull { get; set; }

    Vector3 _smoothedNormal = Vector3.UnitY;

    public Raft()
    {
        Tiles[new Hex(0, 0)] = new Tile();
        foreach (var n in new Hex(0, 0).Neighbors().Take(3)) Tiles[n] = new Tile();
    }

    internal SaveData.RaftData Save() => new(Position, Rotation, Yaw, Velocity, ExternalPull, _smoothedNormal,
        [.. Tiles.Select(t => new SaveData.TileData(t.Key.Q, t.Key.R, t.Value.Station, t.Value.StillWater, t.Value.Health))]);

    internal void Load(SaveData.RaftData d)
    {
        (Position, Rotation, Yaw, Velocity, ExternalPull, _smoothedNormal) = (d.Position, d.Rotation, d.Yaw, d.Velocity, d.Pull, d.Normal);
        Tiles.Clear();
        foreach (var t in d.Tiles) Tiles[new Hex(t.Q, t.R)] = new Tile { Station = t.Station, StillWater = t.StillWater, Health = t.Health };
    }

    /// <summary>Approximate radius (m) of the raft around its origin.</summary>
    public float Radius => Tiles.Keys.Max(h => h.ToLocal().Length()) + Hex.Size;

    public bool CanPlace(Hex h) => !Tiles.ContainsKey(h) && h.Neighbors().Any(Tiles.ContainsKey);

    public Vector3 LocalToWorld(Vector3 local) => Position + Vector3.Transform(local, Rotation);

    public Vector3 WorldToLocal(Vector3 world) => Vector3.Transform(world - Position, Quaternion.Inverse(Rotation));

    public void Step(float dt, float t, Waves waves, CurrentField current)
    {
        var c = current.VelocityAt(Position.X, Position.Z);
        var target = c * SeaAnchorFactor + ExternalPull;
        Velocity = Vector2.Lerp(Velocity, target, MathF.Min(1f, dt * 0.6f));
        ExternalPull = Vector2.Zero;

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

        // Slow yaw from current shear: the raft turns gently, like real flotsam.
        var cAhead = current.VelocityAt(Position.X + 5, Position.Z);
        Yaw += (cAhead.Y - c.Y) * dt * 0.5f;

        var tilt = FromTo(Vector3.UnitY, _smoothedNormal);
        Rotation = Quaternion.Normalize(tilt * Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw));
    }

    static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        var axis = Vector3.Cross(a, b);
        float d = Vector3.Dot(a, b);
        if (axis.LengthSquared() < 1e-8f) return Quaternion.Identity;
        return Quaternion.Normalize(new Quaternion(axis, 1 + d));
    }
}
