using System.Numerics;

namespace Rado.Sim;

public enum Piece { Foundation, Floor, Posts, Wall, HalfWall, Window, Door, Stairs, Roof, Armor }

/// <summary>A hexagon at a storey: level 0 is the deck.</summary>
public readonly record struct Cell(Hex Hex, int Level);

/// <summary>One side of a cell. Two hexagons share a side: only sides 0 to 2 are stored.</summary>
public readonly record struct Edge(Hex Hex, int Side, int Level)
{
    public static Edge Of(Hex h, int side, int level)
    {
        if (side < 3) return new Edge(h, side, level);
        var d = Hex.Directions[side];
        return new Edge(new Hex(h.Q + d.Q, h.R + d.R), side - 3, level);
    }
    public Hex Other => new(Hex.Q + Hex.Directions[Side].Q, Hex.R + Hex.Directions[Side].R);
}

/// <summary>A place for a piece. Side: the side of a wall, or the direction stairs climb to.</summary>
public readonly record struct Spot(Piece Piece, Hex Hex, int Level = 0, int Side = 0)
{
    public Cell Cell => new(Hex, Level);
    public Edge Edge => Edge.Of(Hex, Side, Level);
    public bool OnEdge => Piece is Piece.Posts or Piece.Wall or Piece.HalfWall or Piece.Window or Piece.Door;

    /// <summary>Middle of the piece, raft-local.</summary>
    public Vector3 Centre
    {
        get
        {
            var c = Hex.ToLocal();
            float y = Level * Raft.Storey;
            if (Piece == Piece.Stairs) return new Vector3(c.X, y + Raft.Storey / 2, c.Y);
            if (!OnEdge) return new Vector3(c.X, y, c.Y);
            var n = Raft.Normal(Side) * 0.6f;
            return new Vector3(c.X + n.X, y + (Piece == Piece.HalfWall ? 0.5f : Raft.Storey / 2), c.Y + n.Y);
        }
    }
}

/// <summary>
/// The building rules. A storey stands on the sides below it (posts, wall, window, door) or on stairs,
/// and may overhang by two hexagons. What loses its support falls.
/// </summary>
public sealed partial class Raft
{
    public const float Storey = 2.3f;
    public const int MaxLevel = 3, Overhang = 2;

    /// <summary>Floors of the storeys above the deck.</summary>
    public Dictionary<Cell, Tile> Floors { get; } = [];
    public Dictionary<Edge, Piece> Edges { get; } = [];
    public Dictionary<Cell, int> Stairs { get; } = [];
    public HashSet<Cell> Roofs { get; } = [];

    /// <summary>Outward unit vector of a side.</summary>
    public static Vector2 Normal(int side) => Vector2.Normalize(Hex.Directions[side].ToLocal());
    static Hex Step(Hex h, int side) => new(h.Q + Hex.Directions[side].Q, h.R + Hex.Directions[side].R);

    public Tile? TileAt(Cell c) => c.Level == 0 ? Tiles.GetValueOrDefault(c.Hex) : Floors.GetValueOrDefault(c);
    public IEnumerable<(Cell cell, Tile tile)> AllTiles() =>
        Tiles.Select(t => (new Cell(t.Key, 0), t.Value)).Concat(Floors.Select(f => (f.Key, f.Value)));

    bool Covered(Cell c) => Floors.ContainsKey(c) || Roofs.Contains(c);

    /// <summary>Free for a station. A sail and a streamer need open sky.</summary>
    public bool CanEquip(Cell c, Station s) => TileAt(c) is { Station: Station.None } && !Stairs.ContainsKey(c)
        && !(s is Station.Sail or Station.Streamer && Covered(new(c.Hex, c.Level + 1)));

    /// <summary>Clear floor under the sky, for birds.</summary>
    public bool IsOpen(Cell c) => CanEquip(c, Station.Streamer);

    bool HeldFromBelow(Cell c)
    {
        for (int s = 0; s < 6; s++)
        {
            if (Edges.TryGetValue(Edge.Of(c.Hex, s, c.Level - 1), out var p) && p != Piece.HalfWall) return true;
            var from = new Cell(Step(c.Hex, s), c.Level - 1);
            if (Stairs.TryGetValue(from, out int dir) && Step(from.Hex, dir) == c.Hex) return true;
        }
        return false;
    }

    /// <summary>Distance of every floor and roof of a storey to the nearest support, up to Overhang.</summary>
    Dictionary<Hex, int> Reach(int level)
    {
        var dist = new Dictionary<Hex, int>();
        var todo = new Queue<Hex>();
        foreach (var c in Floors.Keys.Concat(Roofs))
            if (c.Level == level && HeldFromBelow(c) && dist.TryAdd(c.Hex, 0)) todo.Enqueue(c.Hex);
        while (todo.TryDequeue(out var h))
            if (dist[h] < Overhang)
                foreach (var n in h.Neighbors())
                    if (Covered(new Cell(n, level)) && dist.TryAdd(n, dist[h] + 1)) todo.Enqueue(n);
        return dist;
    }

    public bool CanBuild(Spot s)
    {
        if (s.Level is < 0 or > MaxLevel) return false;
        if (s.OnEdge)
            return s.Level < MaxLevel && !Edges.ContainsKey(s.Edge) && (TileAt(new(s.Edge.Hex, s.Level)) != null || TileAt(new(s.Edge.Other, s.Level)) != null);
        switch (s.Piece)
        {
            case Piece.Foundation: return s.Level == 0 && CanPlace(s.Hex);
            case Piece.Armor: return s.Level == 0 && Tiles.TryGetValue(s.Hex, out var t) && !t.Armored;
            case Piece.Stairs:
                return s.Level < MaxLevel && TileAt(s.Cell) is { Station: Station.None } && !Stairs.ContainsKey(s.Cell) && !Covered(new(s.Hex, s.Level + 1));
            default:
                if (s.Level == 0 || Covered(s.Cell) || Stairs.ContainsKey(new(s.Hex, s.Level - 1))
                    || TileAt(new(s.Hex, s.Level - 1)) is { Station: Station.Sail or Station.Streamer }) return false;
                if (HeldFromBelow(s.Cell)) return true;
                var reach = Reach(s.Level);
                return s.Hex.Neighbors().Any(n => reach.TryGetValue(n, out int d) && d < Overhang);
        }
    }

    internal void Add(Spot s)
    {
        if (s.OnEdge) Edges[s.Edge] = s.Piece;
        else if (s.Piece == Piece.Foundation) Tiles[s.Hex] = new Tile();
        else if (s.Piece == Piece.Armor) Tiles[s.Hex].Armored = true;
        else if (s.Piece == Piece.Stairs) Stairs[s.Cell] = s.Side;
        else if (s.Piece == Piece.Roof) Roofs.Add(s.Cell);
        else Floors[s.Cell] = new Tile();
    }

    public bool Has(Spot s) => s.OnEdge ? Edges.TryGetValue(s.Edge, out var p) && p == s.Piece : s.Piece switch
    {
        Piece.Foundation => Tiles.ContainsKey(s.Hex),
        Piece.Armor => Tiles.TryGetValue(s.Hex, out var t) && t.Armored,
        Piece.Stairs => Stairs.ContainsKey(s.Cell),
        Piece.Roof => Roofs.Contains(s.Cell),
        _ => Floors.ContainsKey(s.Cell),
    };

    /// <summary>The first deck tile stays, and the deck never splits.</summary>
    public bool CanRemove(Spot s) => Has(s) && (s.Piece != Piece.Foundation || s.Hex != default && StaysWhole(s.Hex));

    /// <summary>Takes a piece away, then everything it was holding. Returns what fell besides the piece itself.</summary>
    internal List<Spot> Remove(Spot s)
    {
        if (s.OnEdge) Edges.Remove(s.Edge);
        else if (s.Piece == Piece.Foundation) Tiles.Remove(s.Hex);
        else if (s.Piece == Piece.Armor) Tiles[s.Hex].Armored = false;
        else if (s.Piece == Piece.Stairs) Stairs.Remove(s.Cell);
        else if (s.Piece == Piece.Roof) Roofs.Remove(s.Cell);
        else Floors.Remove(s.Cell);

        var fallen = new List<Spot>();
        for (int before = -1; before != fallen.Count;)
        {
            before = fallen.Count;
            foreach (var (e, p) in Edges.ToList())
                if (TileAt(new(e.Hex, e.Level)) == null && TileAt(new(e.Other, e.Level)) == null) { Edges.Remove(e); fallen.Add(new(p, e.Hex, e.Level, e.Side)); }
            foreach (var (c, dir) in Stairs.ToList())
                if (TileAt(c) == null) { Stairs.Remove(c); fallen.Add(new(Piece.Stairs, c.Hex, c.Level, dir)); }
            for (int level = 1; level <= MaxLevel; level++)
            {
                var held = Reach(level);
                foreach (var c in Floors.Keys.Where(c => c.Level == level && !held.ContainsKey(c.Hex)).ToList()) { Floors.Remove(c); fallen.Add(new(Piece.Floor, c.Hex, level)); }
                foreach (var c in Roofs.Where(c => c.Level == level && !held.ContainsKey(c.Hex)).ToList()) { Roofs.Remove(c); fallen.Add(new(Piece.Roof, c.Hex, level)); }
            }
        }
        return fallen;
    }

    public bool StaysWhole(Hex without)
    {
        var seen = new HashSet<Hex> { default };
        var todo = new Stack<Hex>(seen);
        while (todo.TryPop(out var h))
            foreach (var n in h.Neighbors())
                if (n != without && Tiles.ContainsKey(n) && seen.Add(n)) todo.Push(n);
        return seen.Count == Tiles.Count - 1;
    }

    // --- Aiming ---------------------------------------------------------------------------------

    const float AimReach = 5.5f, AimSlack = 0.75f;

    static T? Closest<T>(IEnumerable<(T what, Vector3 at)> all, Vector3 eyes, Vector3 look) where T : struct
    {
        T? best = null;
        float min = AimSlack;
        foreach (var (what, at) in all)
        {
            var to = at - eyes;
            float along = Vector3.Dot(to, look);
            if (along < 0.3f || along > AimReach) continue;
            float off = Vector3.Distance(eyes + look * along, at) + along * 0.03f;
            if (off < min) (best, min) = (what, off);
        }
        return best;
    }

    /// <summary>The free place for a piece that lies closest to the line of sight (raft-local).</summary>
    public Spot? AimFree(Piece piece, int turn, Vector3 eyes, Vector3 look)
    {
        var near = AllTiles().Select(t => t.cell).Concat(Roofs).ToList();
        IEnumerable<Spot> spots;
        if (new Spot(piece, default).OnEdge) spots = near.SelectMany(c => Enumerable.Range(0, 6).Select(s => new Spot(piece, c.Hex, c.Level, s)));
        else if (piece == Piece.Foundation) spots = Tiles.Keys.SelectMany(h => h.Neighbors()).Distinct().Select(h => new Spot(piece, h));
        else if (piece == Piece.Armor) spots = Tiles.Keys.Select(h => new Spot(piece, h));
        else if (piece == Piece.Stairs) spots = near.Select(c => new Spot(piece, c.Hex, c.Level, turn));
        else spots = near.SelectMany(c => c.Hex.Neighbors().Append(c.Hex).SelectMany(h => new[] { new Spot(piece, h, c.Level), new Spot(piece, h, c.Level + 1) })).Distinct();
        // Look first, check the rules after: the line of sight discards nearly everything.
        var seen = spots.Where(s => { var to = s.Centre - eyes; float a = Vector3.Dot(to, look); return a is > 0.3f and < AimReach && Vector3.Distance(eyes + look * a, s.Centre) < AimSlack; });
        return Closest(seen.Where(CanBuild).Select(s => (s, s.Centre)), eyes, look);
    }

    /// <summary>The built piece closest to the line of sight.</summary>
    public Spot? AimBuilt(Vector3 eyes, Vector3 look) => Closest(
        Edges.Select(e => new Spot(e.Value, e.Key.Hex, e.Key.Level, e.Key.Side))
            .Concat(Stairs.Select(s => new Spot(Piece.Stairs, s.Key.Hex, s.Key.Level, s.Value)))
            .Concat(Floors.Keys.Select(c => new Spot(Piece.Floor, c.Hex, c.Level)))
            .Concat(Roofs.Select(c => new Spot(Piece.Roof, c.Hex, c.Level)))
            .Concat(Tiles.Select(t => new Spot(t.Value.Armored ? Piece.Armor : Piece.Foundation, t.Key)))
            .Select(s => (s, s.Centre)), eyes, look);

    // --- Standing and bumping -------------------------------------------------------------------

    /// <summary>Highest surface at (x, z) not above y + step, raft-local. Null over the sea.</summary>
    public float? GroundAt(float x, float z, float y, float step = 0.45f)
    {
        var hex = Hex.FromLocal(x, z);
        float? best = null;
        for (int level = 0; level <= MaxLevel; level++)
        {
            float h = level * Storey;
            if (h > y + step) break;
            if (TileAt(new(hex, level)) != null) best = h;
            if (level < MaxLevel && Stairs.TryGetValue(new(hex, level), out int dir))
            {
                float along = Vector2.Dot(new Vector2(x, z) - hex.ToLocal(), Normal(dir));
                float s = h + Storey * Math.Clamp((along + 0.6f) / 1.2f, 0, 1);
                if (s <= y + step && s > (best ?? -1)) best = s;
            }
        }
        return best;
    }

    /// <summary>The underside of stairs: too high to step on, too low to walk under.</summary>
    public bool UnderStairs(float x, float z, float y)
    {
        var hex = Hex.FromLocal(x, z);
        int level = Math.Clamp((int)MathF.Floor((y + 0.3f) / Storey), 0, MaxLevel);
        if (!Stairs.TryGetValue(new(hex, level), out int dir)) return false;
        float along = Vector2.Dot(new Vector2(x, z) - hex.ToLocal(), Normal(dir));
        return level * Storey + Storey * Math.Clamp((along + 0.6f) / 1.2f, 0, 1) > y + 0.45f;
    }

    /// <summary>Does a wall stop a body going from one point to the next, at this height?</summary>
    public bool WallBetween(Vector2 from, Vector2 to, float y, float radius)
    {
        int level = Math.Clamp((int)MathF.Floor((y + 0.3f) / Storey), 0, MaxLevel);
        var hex = Hex.FromLocal(from.X, from.Y);
        var c = hex.ToLocal();
        for (int s = 0; s < 6; s++)
        {
            if (!Edges.TryGetValue(Edge.Of(hex, s, level), out var p) || p is Piece.Door or Piece.Posts) continue;
            float was = Vector2.Dot(from - c, Normal(s)), now = Vector2.Dot(to - c, Normal(s));
            if (now > was && now > 0.6f - radius) return true;
        }
        return false;
    }
}
