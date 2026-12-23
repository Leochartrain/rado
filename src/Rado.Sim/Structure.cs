using System.Numerics;

namespace Rado.Sim;

public enum Piece { Foundation, Floor, Posts, Wall, HalfWall, Window, Door, Stairs, Roof, Armor, LowWall, Gate, Net, Ladder, Slope }

/// <summary>A square at a storey: level 0 is the deck.</summary>
public readonly record struct Cell(Square Square, int Level);

/// <summary>One side of a cell. Two squares share a side: only sides 0 and 1 are stored.</summary>
public readonly record struct Edge(Square Square, int Side, int Level)
{
    public static Edge Of(Square h, int side, int level)
    {
        if (side < 2) return new Edge(h, side, level);
        var d = Square.Directions[side];
        return new Edge(new Square(h.Q + d.Q, h.R + d.R), side - 2, level);
    }
    public Square Other => new(Square.Q + Square.Directions[Side].Q, Square.R + Square.Directions[Side].R);
}

/// <summary>A place for a piece. Side: the side of a wall, or the direction stairs climb to.</summary>
public readonly record struct Spot(Piece Piece, Square Square, int Level = 0, int Side = 0)
{
    public Cell Cell => new(Square, Level);
    public Edge Edge => Edge.Of(Square, Side, Level);
    public bool OnEdge => Piece is Piece.Posts or Piece.Wall or Piece.HalfWall or Piece.Window or Piece.Door or Piece.LowWall or Piece.Gate;

    /// <summary>Middle of the piece, raft-local.</summary>
    public Vector3 Centre
    {
        get
        {
            var c = Square.ToLocal();
            float y = Level * Raft.Storey;
            if (Piece == Piece.Stairs) return new Vector3(c.X, y + Raft.Storey / 2, c.Y);
            if (!OnEdge && Piece != Piece.Ladder) return new Vector3(c.X, y, c.Y);
            var n = Raft.Normal(Side) * (Piece == Piece.Ladder ? Square.Half - 0.15f : Square.Half);
            return new Vector3(c.X + n.X, y + (Piece is Piece.HalfWall or Piece.LowWall or Piece.Gate ? 0.5f : Raft.Storey / 2), c.Y + n.Y);
        }
    }
}

/// <summary>
/// The building rules. A storey stands on the sides below it (posts, wall, window, door) or on stairs,
/// and may overhang by two squares. What loses its support falls.
/// </summary>
public sealed partial class Raft
{
    public const float Storey = 2.3f;
    public const int MaxLevel = 3, Overhang = 2;

    /// <summary>Floors of the storeys above the deck.</summary>
    public Dictionary<Cell, Tile> Floors { get; } = [];
    public Dictionary<Edge, Piece> Edges { get; } = [];
    public Dictionary<Cell, int> Stairs { get; } = [];
    /// <summary>Flat or slanted.</summary>
    public Dictionary<Cell, Piece> Roofs { get; } = [];
    /// <summary>Ladders lean on a side of their square and lead to the floor beyond it, one storey up.</summary>
    public Dictionary<Cell, int> Ladders { get; } = [];

    /// <summary>Outward unit vector of a side.</summary>
    public static Vector2 Normal(int side) => Vector2.Normalize(Square.Directions[side].ToLocal());
    static Square Step(Square h, int side) => new(h.Q + Square.Directions[side].Q, h.R + Square.Directions[side].R);

    public Tile? TileAt(Cell c) => c.Level == 0 ? Tiles.GetValueOrDefault(c.Square) : Floors.GetValueOrDefault(c);
    public IEnumerable<(Cell cell, Tile tile)> AllTiles() =>
        Tiles.Select(t => (new Cell(t.Key, 0), t.Value)).Concat(Floors.Select(f => (f.Key, f.Value)));

    bool Covered(Cell c) => Floors.ContainsKey(c) || Roofs.ContainsKey(c);
    /// <summary>One goes up through there: the storey above stays open.</summary>
    bool IsShaft(Cell c) => Stairs.ContainsKey(c) || Ladders.ContainsKey(c);

    bool HeldFromBelow(Cell c)
    {
        for (int s = 0; s < 4; s++)
        {
            if (Edges.TryGetValue(Edge.Of(c.Square, s, c.Level - 1), out var p) && p is not (Piece.HalfWall or Piece.LowWall or Piece.Gate)) return true;
            var from = new Cell(Step(c.Square, s), c.Level - 1);
            if (Stairs.TryGetValue(from, out int dir) && Step(from.Square, dir) == c.Square) return true;
        }
        return false;
    }

    /// <summary>Distance of every floor and roof of a storey to the nearest support, up to Overhang.</summary>
    Dictionary<Square, int> Reach(int level)
    {
        var dist = new Dictionary<Square, int>();
        var todo = new Queue<Square>();
        foreach (var c in Floors.Keys.Concat(Roofs.Keys))
            if (c.Level == level && HeldFromBelow(c) && dist.TryAdd(c.Square, 0)) todo.Enqueue(c.Square);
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
            return s.Level < MaxLevel && !Edges.ContainsKey(s.Edge) && !Fixtures.Any(f => f.Level == s.Level && !f.Bulk.Flat && f.Slab.Meets(Of(s.Edge))) && (TileAt(new(s.Edge.Square, s.Level)) != null || TileAt(new(s.Edge.Other, s.Level)) != null);
        switch (s.Piece)
        {
            case Piece.Foundation or Piece.Net: return s.Level == 0 && CanPlace(s.Square);
            case Piece.Armor: return s.Level == 0 && Tiles.TryGetValue(s.Square, out var t) && t is { Armored: false, Net: false };
            case Piece.Stairs:
                return s.Level < MaxLevel && TileAt(s.Cell) is { Net: false } && !IsBusy(s.Cell) && !IsShaft(s.Cell) && !Covered(new(s.Square, s.Level + 1));
            case Piece.Ladder:
                return s.Level < MaxLevel && TileAt(s.Cell) is { Net: false } && !IsShaft(s.Cell) && !Covered(new(s.Square, s.Level + 1))
                    && !Fixtures.Any(f => f.Level == s.Level && !f.Bulk.Flat && f.Slab.Meets(Rungs(s.Cell, s.Side)));
            default:
                if (s.Level == 0 || Covered(s.Cell) || IsShaft(new(s.Square, s.Level - 1))
                    || Fixtures.Any(f => Fixture.NeedsSky(f.Station) && f.Cell == new Cell(s.Square, s.Level - 1))) return false;
                if (HeldFromBelow(s.Cell)) return true;
                var reach = Reach(s.Level);
                return s.Square.Neighbors().Any(n => reach.TryGetValue(n, out int d) && d < Overhang);
        }
    }

    internal void Add(Spot s)
    {
        if (s.OnEdge) Edges[s.Edge] = s.Piece;
        else if (s.Piece is Piece.Foundation or Piece.Net) Tiles[s.Square] = new Tile { Net = s.Piece == Piece.Net };
        else if (s.Piece == Piece.Armor) Tiles[s.Square].Armored = true;
        else if (s.Piece == Piece.Stairs) Stairs[s.Cell] = s.Side;
        else if (s.Piece == Piece.Ladder) Ladders[s.Cell] = s.Side;
        else if (s.Piece is Piece.Roof or Piece.Slope) Roofs[s.Cell] = s.Piece;
        else Floors[s.Cell] = new Tile();
    }

    public bool Has(Spot s) => s.OnEdge ? Edges.TryGetValue(s.Edge, out var p) && p == s.Piece : s.Piece switch
    {
        Piece.Foundation or Piece.Net => Tiles.TryGetValue(s.Square, out var deck) && deck.Net == (s.Piece == Piece.Net),
        Piece.Armor => Tiles.TryGetValue(s.Square, out var t) && t.Armored,
        Piece.Stairs => Stairs.ContainsKey(s.Cell),
        Piece.Ladder => Ladders.ContainsKey(s.Cell),
        Piece.Roof or Piece.Slope => Roofs.TryGetValue(s.Cell, out var kind) && kind == s.Piece,
        _ => Floors.ContainsKey(s.Cell),
    };

    /// <summary>The first deck tile stays, and the deck never splits.</summary>
    public bool CanRemove(Spot s) => Has(s) && (s.Piece is not (Piece.Foundation or Piece.Net) || s.Square != default && StaysWhole(s.Square));

    /// <summary>Takes a piece away, then everything it was holding. Returns what fell besides the piece itself.</summary>
    internal List<Spot> Remove(Spot s)
    {
        if (s.OnEdge) Edges.Remove(s.Edge);
        else if (s.Piece is Piece.Foundation or Piece.Net) Tiles.Remove(s.Square);
        else if (s.Piece == Piece.Armor) Tiles[s.Square].Armored = false;
        else if (s.Piece == Piece.Stairs) Stairs.Remove(s.Cell);
        else if (s.Piece == Piece.Ladder) Ladders.Remove(s.Cell);
        else if (s.Piece is Piece.Roof or Piece.Slope) Roofs.Remove(s.Cell);
        else Floors.Remove(s.Cell);

        var fallen = new List<Spot>();
        for (int before = -1; before != fallen.Count;)
        {
            before = fallen.Count;
            foreach (var (e, p) in Edges.ToList())
                if (TileAt(new(e.Square, e.Level)) == null && TileAt(new(e.Other, e.Level)) == null) { Edges.Remove(e); fallen.Add(new(p, e.Square, e.Level, e.Side)); }
            foreach (var (c, dir) in Stairs.ToList())
                if (TileAt(c) == null) { Stairs.Remove(c); fallen.Add(new(Piece.Stairs, c.Square, c.Level, dir)); }
            foreach (var (c, side) in Ladders.ToList())
                if (TileAt(c) == null) { Ladders.Remove(c); fallen.Add(new(Piece.Ladder, c.Square, c.Level, side)); }
            for (int level = 1; level <= MaxLevel; level++)
            {
                var held = Reach(level);
                foreach (var c in Floors.Keys.Where(c => c.Level == level && !held.ContainsKey(c.Square)).ToList()) { Floors.Remove(c); fallen.Add(new(Piece.Floor, c.Square, level)); }
                foreach (var (c, kind) in Roofs.Where(r => r.Key.Level == level && !held.ContainsKey(r.Key.Square)).ToList()) { Roofs.Remove(c); fallen.Add(new(kind, c.Square, level)); }
            }
        }
        return fallen;
    }

    public bool StaysWhole(Square without)
    {
        var seen = new HashSet<Square> { default };
        var todo = new Stack<Square>(seen);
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
        var near = AllTiles().Select(t => t.cell).Concat(Roofs.Keys).ToList();
        IEnumerable<Spot> spots;
        if (new Spot(piece, default).OnEdge || piece == Piece.Ladder) spots = near.SelectMany(c => Enumerable.Range(0, 4).Select(s => new Spot(piece, c.Square, c.Level, s)));
        else if (piece is Piece.Foundation or Piece.Net) spots = Tiles.Keys.SelectMany(h => h.Neighbors()).Distinct().Select(h => new Spot(piece, h));
        else if (piece == Piece.Armor) spots = Tiles.Keys.Select(h => new Spot(piece, h));
        else if (piece == Piece.Stairs) spots = near.Select(c => new Spot(piece, c.Square, c.Level, turn));
        else spots = near.SelectMany(c => c.Square.Neighbors().Append(c.Square).SelectMany(h => new[] { new Spot(piece, h, c.Level), new Spot(piece, h, c.Level + 1) })).Distinct();
        // Look first, check the rules after: the line of sight discards nearly everything.
        var seen = spots.Where(s => { var to = s.Centre - eyes; float a = Vector3.Dot(to, look); return a is > 0.3f and < AimReach && Vector3.Distance(eyes + look * a, s.Centre) < AimSlack; });
        return Closest(seen.Where(CanBuild).Select(s => (s, s.Centre)), eyes, look);
    }

    /// <summary>The built piece closest to the line of sight.</summary>
    public Spot? AimBuilt(Vector3 eyes, Vector3 look) => Closest(
        Edges.Select(e => new Spot(e.Value, e.Key.Square, e.Key.Level, e.Key.Side))
            .Concat(Stairs.Select(s => new Spot(Piece.Stairs, s.Key.Square, s.Key.Level, s.Value)))
            .Concat(Floors.Keys.Select(c => new Spot(Piece.Floor, c.Square, c.Level)))
            .Concat(Ladders.Select(l => new Spot(Piece.Ladder, l.Key.Square, l.Key.Level, l.Value)))
            .Concat(Roofs.Select(r => new Spot(r.Value, r.Key.Square, r.Key.Level)))
            .Concat(Tiles.Select(t => new Spot(t.Value.Armored ? Piece.Armor : t.Value.Net ? Piece.Net : Piece.Foundation, t.Key)))
            .Select(s => (s, s.Centre)), eyes, look);

    // --- Slanted roofs ----------------------------------------------------------------------------

    /// <summary>Metres a slanted roof climbs over one square.</summary>
    public const float Slant = 1.05f;

    /// <summary>Under the same roof: another slanted square, or a room of the storey it leans against.</summary>
    bool Joins(Cell c, Cell? added = null) => c == added || (Roofs.TryGetValue(c, out var kind) ? kind == Piece.Slope
        : Floors.ContainsKey(c) && Enumerable.Range(0, 4).Any(s => Edges.TryGetValue(Edge.Of(c.Square, s, c.Level), out var p) && p is Piece.Wall or Piece.Window or Piece.Door));

    /// <summary>Does the roof end on this side of its square?</summary>
    public bool Eaves(Cell c, int side, Cell? added = null) => !Joins(new(Step(c.Square, side), c.Level), added);

    /// <summary>
    /// How high a slanted roof is above its eaves, (u, v) in squares from the middle of its cell. It climbs with the distance
    /// to the nearest eaves, so that the squares together close into one roof with its ridges and hips. One more square may be tried.
    /// </summary>
    public float RiseAt(Cell c, float u, float v, Cell? added = null)
    {
        float d = 2;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                if ((i, j) != (0, 0) && !Joins(new(new(c.Square.Q + i, c.Square.R + j), c.Level), added))
                    d = MathF.Min(d, MathF.Max(MathF.Max(MathF.Abs(u - i), MathF.Abs(v - j)) - 0.5f, 0));
        return d * Slant;
    }

    // --- Standing and bumping -------------------------------------------------------------------

    /// <summary>Highest surface at (x, z) not above y + step, raft-local. Null over the sea.</summary>
    public float? GroundAt(float x, float z, float y, float step = 0.45f)
    {
        var square = Square.FromLocal(x, z);
        float? best = null;
        for (int level = 0; level <= MaxLevel; level++)
        {
            float h = level * Storey;
            if (h > y + step) break;
            if (TileAt(new(square, level)) != null) best = h;
            if (level < MaxLevel && Stairs.TryGetValue(new(square, level), out int dir))
            {
                float along = Vector2.Dot(new Vector2(x, z) - square.ToLocal(), Normal(dir));
                float s = h + Storey * Math.Clamp((along + Square.Half) / Square.Side, 0, 1);
                if (s <= y + step && s > (best ?? -1)) best = s;
            }
        }
        // Onto a chest, one jumps: it is not a step.
        return TopAt(x, z, y + MathF.Min(step, 0.1f)) is { } top && top > (best ?? -1) ? top : best;
    }

    /// <summary>The underside of stairs: too high to step on, too low to walk under.</summary>
    public bool UnderStairs(float x, float z, float y)
    {
        var square = Square.FromLocal(x, z);
        int level = Math.Clamp((int)MathF.Floor((y + 0.3f) / Storey), 0, MaxLevel);
        if (!Stairs.TryGetValue(new(square, level), out int dir)) return false;
        float along = Vector2.Dot(new Vector2(x, z) - square.ToLocal(), Normal(dir));
        return level * Storey + Storey * Math.Clamp((along + Square.Half) / Square.Side, 0, 1) > y + 0.45f;
    }

    static bool Bars(Piece p, bool shut) => p is not Piece.Posts && (shut || p is not (Piece.Door or Piece.Gate));

    /// <summary>For animals, which open no door: does this side of a square lead to more floor?</summary>
    public bool CanPass(Square from, int side, int level) => IsFloor(new Square(from.Q + Square.Directions[side].Q, from.R + Square.Directions[side].R).ToLocal(), level) && !(Edges.TryGetValue(Edge.Of(from, side, level), out var p) && Bars(p, true));

    /// <summary>Does a wall stop a body going from one point to the next, at this height? Doors are open, unless shut.</summary>
    public bool WallBetween(Vector2 from, Vector2 to, float y, float radius, bool shut = false)
    {
        int level = Math.Clamp((int)MathF.Floor((y + 0.3f) / Storey), 0, MaxLevel);
        var square = Square.FromLocal(from.X, from.Y);
        var c = square.ToLocal();
        for (int s = 0; s < 4; s++)
        {
            if (!Edges.TryGetValue(Edge.Of(square, s, level), out var p) || !Bars(p, shut)) continue;
            float was = Vector2.Dot(from - c, Normal(s)), now = Vector2.Dot(to - c, Normal(s));
            if (now > was && now > Square.Half - radius) return true;
        }
        return false;
    }
}
