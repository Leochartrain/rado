using System.Numerics;

namespace Rado.Sim;

/// <summary>Trunk from Foot to Crown. Some carry coconuts.</summary>
public readonly record struct Palm(Vector3 Foot, Vector3 Crown, float Turn, int Kind)
{
    /// <summary>The trunk leans first, then straightens toward the light. 0: foot, 1: crown.</summary>
    public Vector3 TrunkAt(float k) => new(Foot.X + (Crown.X - Foot.X) * k * (2 - k), Foot.Y + (Crown.Y - Foot.Y) * k, Foot.Z + (Crown.Z - Foot.Z) * k * (2 - k));
}
/// <summary>A jungle tree, a banana plant or a boulder. Solid up to its radius.</summary>
public readonly record struct Growth(Vector3 Foot, float Size, float Turn, int Kind);
public enum FindKind { Coconut, Bananas, Driftwood, Leaves, Stones, Clay, Seaweed, Iron, Copper }
/// <summary>Something to pick up. It is there again after Regrow seconds.</summary>
public readonly record struct Find(int Id, FindKind Kind, Item Item, int Count, Vector3 Position, float Turn, float Regrow);
/// <summary>Jungle: a hill, a spring, palms and trees. Atoll: a ring of white sand open on a lagoon. Volcano: black sand, ore, and a lake in the crater.</summary>
public enum IslandKind { Jungle, Atoll, Volcano }
public enum IslandPlace { None, Spring, Chest, Journal, Fire, Bed, Treasure }

/// <summary>
/// A desert island: a bay, a beach, palms, a jungle with a spring, a hill, and on the first one what a castaway left behind (ADR 0010).
/// Other kinds have another relief and other riches (ADR 0011).
/// Computed from a seed, so the save only holds where it is and what was taken. Local +X is the bay, turned toward whoever arrives.
/// </summary>
public sealed class Island
{
    /// <summary>Beyond this distance from the centre, there is only the ordinary sea floor.</summary>
    public const float Reach = 125f;
    public const float SpringLevel = 2.2f, SpringRadius = 4.1f;
    const float Sink = -70f;
    static readonly Vector2 Camp = new(19, -7);
    readonly Vector2 Hill = new(-14, 4), Knoll = new(3, -24), Pond = new(-2, 15);
    readonly float _hillTop = 11.5f;

    public Vector2 Centre { get; }
    public float Turn { get; }
    public IslandKind Kind { get; }
    public long Id { get; init; }
    /// <summary>An atoll has no fresh water.</summary>
    public bool HasSpring => Kind != IslandKind.Atoll;
    /// <summary>Negative for a wild island: the save needs nothing more.</summary>
    public int Seed { get; }
    /// <summary>Nobody ever lived there: no camp, another relief, and ore in the ground.</summary>
    public bool Wild => Seed < 0;
    readonly float _cos, _sin, _p0, _p1, _p2, _campLevel;

    public IReadOnlyList<Palm> Palms { get; }
    public IReadOnlyList<Growth> Trees { get; }
    public IReadOnlyList<Growth> Bananas { get; }
    public IReadOnlyList<Growth> Boulders { get; }
    public IReadOnlyList<Find> Finds { get; }
    public Vector3 Spring { get; }
    public Vector3 Hut { get; }
    public Vector3 Chest { get; }
    public Vector3 Journal { get; }
    public Vector3 Fire { get; }
    public Vector3 Bed { get; }
    /// <summary>On wild islands: what lies buried under a cross of stones.</summary>
    public Vector3 Treasure { get; }
    /// <summary>What nothing shows: found with the detector.</summary>
    public IReadOnlyList<Buried> Hidden { get; }
    /// <summary>Seconds before the hearth goes out.</summary>
    public float Burning { get; internal set; }
    /// <summary>Direction the hut opens to, radians in XZ.</summary>
    public float HutTurn => Turn;
    /// <summary>The castaway's ship, broken on the edge of the lagoon.</summary>
    public Wreck Ship { get; }
    /// <summary>What stops a body. With the tree it belongs to, or none.</summary>
    readonly List<(Vector2 at, float radius, int tree)> _solids = [];

    readonly Dictionary<int, double> _taken = [];
    /// <summary>What was picked, and when it is back.</summary>
    public IReadOnlyDictionary<int, double> Taken => _taken;
    /// <summary>Next page of the journal.</summary>
    public int Page { get; internal set; }
    public const int Pages = 5, ChestId = 1000, DigsNeeded = 3;
    /// <summary>Palms and trees are counted from there among what can be taken.</summary>
    public const int PalmId = 2000, TreeId = 3000, HiddenId = 1500;

    public Island(Vector2 centre, float turn, int seed, IslandKind kind = IslandKind.Jungle)
    {
        (Centre, Turn, Seed, Kind) = (centre, turn, seed, kind);
        (_cos, _sin) = (MathF.Cos(turn), MathF.Sin(turn));
        var rng = new Rng(unchecked((ulong)(seed * 7919L + 17)));
        (_p0, _p1, _p2) = (rng.Range(0, MathF.Tau), rng.Range(0, MathF.Tau), rng.Range(0, MathF.Tau));
        if (Wild)
        {
            float spin = rng.Range(-1.9f, 1.9f);
            Vector2 Spun(Vector2 v) => new(v.X * MathF.Cos(spin) - v.Y * MathF.Sin(spin), v.X * MathF.Sin(spin) + v.Y * MathF.Cos(spin));
            (Hill, Knoll, Pond) = (Spun(Hill), Spun(Knoll), Spun(Pond));
            _hillTop = rng.Range(7f, 17f);
        }
        if (Kind == IslandKind.Volcano)
        {
            Hill = Pond = new(rng.Range(-5f, 1f), rng.Range(-4f, 4f));
            _hillTop = rng.Range(19f, 24f);
        }
        _campLevel = Natural(Camp);

        Spring = Kind switch { IslandKind.Atoll => new(Centre.X, -60, Centre.Y), IslandKind.Volcano => At(Pond) with { Y = _hillTop * 0.9f - 2.0f }, _ => At(Pond) with { Y = SpringLevel } };
        Hut = At(Camp + new Vector2(-2.4f, 0));
        Chest = At(Camp + new Vector2(-3.2f, 0.9f));
        Journal = At(Camp + new Vector2(-1.2f, -1.9f));
        Bed = At(Camp + new Vector2(-3.3f, -1.7f));
        Fire = At(Camp + new Vector2(2.6f, 0.6f));

        var taken = new List<(Vector2 p, float r)>();
        if (HasSpring) taken.Add((Pond, Kind == IslandKind.Volcano ? 9 : 5.2f));
        if (!Wild) taken.AddRange([(Camp, 6.2f), (Camp + new Vector2(7, 0), 3)]);
        bool Free(Vector2 p, float r) => taken.All(t => Vector2.Distance(t.p, p) > t.r + r);
        Vector2? Place(float from, float to, float room)
        {
            for (int i = 0; i < 60; i++)
            {
                float a = rng.Range(0, MathF.Tau), d = Shore(a) - rng.Range(from, to);
                var p = new Vector2(MathF.Cos(a), MathF.Sin(a)) * MathF.Max(0, d);
                // A ring is narrow in places, and open at the pass.
                if (Kind == IslandKind.Atoll && Depth(p) < MathF.Min(from, 2.5f)) continue;
                if (d > 0 && Free(p, room)) { taken.Add((p, room)); return p; }
            }
            return null;
        }

        var palms = new List<Palm>();
        for (int i = 0; i < (Kind == IslandKind.Volcano ? 15 : 46); i++)
            if (Place(Kind == IslandKind.Atoll ? 2.6f : 3.5f, i < 34 ? 13 : 24, 1.35f) is { } p)
            {
                var foot = At(p);
                float tall = rng.Range(6.2f, 9.6f), lean = rng.Range(0.3f, 3.4f), swing = rng.Range(-0.7f, 0.7f);
                var sea = Vector2.Normalize(p);
                var over = new Vector2(sea.X * MathF.Cos(swing) - sea.Y * MathF.Sin(swing), sea.X * MathF.Sin(swing) + sea.Y * MathF.Cos(swing)) * lean;
                var w = ToWorld(p + over);
                palms.Add(new Palm(foot, new Vector3(w.X, foot.Y + tall, w.Y), rng.Range(0, MathF.Tau), i % 3));
                // The trunk leans: solid from the foot up to the eyes.
                for (float h = 0; h < 1.9f; h += 0.45f) { var at = palms[^1].TrunkAt(h / tall); _solids.Add((new(at.X, at.Z), h == 0 ? 0.22f : 0.17f, PalmId + palms.Count - 1)); }
            }
        Palms = palms;
        List<Growth> Many(int n, float from, float to, float room, float small, float big, float solid, int tree = -1)
        {
            var all = new List<Growth>();
            for (int i = 0; i < n; i++)
                if (Place(from, to, room) is { } p)
                {
                    float size = rng.Range(small, big);
                    var foot = At(p);
                    all.Add(new Growth(foot, size, rng.Range(0, MathF.Tau), i));
                    _solids.Add((new(foot.X, foot.Z), solid > 0 ? solid : size * 0.85f, tree < 0 ? -1 : tree + all.Count - 1));
                }
            return all;
        }
        // A volcano throws its rocks everywhere, down to the beach.
        var (rocks, near, far) = Kind switch { IslandKind.Atoll => (6, 1.2f, 6f), IslandKind.Volcano => (42, 1.5f, 34f), _ => (17, 6f, 44f) };
        Boulders = Many(rocks, near, far, Kind == IslandKind.Jungle ? 1.6f : 1.3f, 0.7f, Kind == IslandKind.Atoll ? 1.2f : 2.3f, 0);
        Trees = Many(Kind switch { IslandKind.Atoll => 0, IslandKind.Volcano => 11, _ => 38 }, Kind == IslandKind.Volcano ? 7 : 13, Kind == IslandKind.Volcano ? 17 : 40, 1.35f, 3.4f, Kind == IslandKind.Volcano ? 4.8f : 6.4f, 0.3f, TreeId);
        Bananas = Many(Kind == IslandKind.Jungle ? 10 : 0, 12, 30, 1.2f, 0.9f, 1.25f, 0.2f);

        var finds = new List<Find>();
        void Add(FindKind kind, Item item, int n, Vector3 at, float regrow) => finds.Add(new Find(finds.Count, kind, item, n, at, rng.Range(0, MathF.Tau), regrow));
        Vector3 Beside(Vector3 p, float d) { float a = rng.Range(0, MathF.Tau); return Stand(p.X + MathF.Cos(a) * d, p.Z + MathF.Sin(a) * d); }
        bool jungle = Kind == IslandKind.Jungle, atoll = Kind == IslandKind.Atoll;
        for (int i = 0; i < (jungle ? 12 : atoll ? 20 : 6); i++) Add(FindKind.Coconut, Item.Coconut, 1, Beside(Palms[i * 2 % Palms.Count].Foot, rng.Range(0.8f, 1.7f)), 700);
        foreach (var b in Bananas) Add(FindKind.Bananas, Item.Banana, 2, b.Foot + new Vector3(0, 1.45f * b.Size, 0), 900);
        for (int i = 0; i < (jungle ? 7 : atoll ? 12 : 3); i++) Add(FindKind.Leaves, Item.Leaf, 2, Beside(Palms[(i * 3 + 1) % Palms.Count].Foot, rng.Range(1.0f, 2.2f)), 600);
        void Scatter(int n, float from, float to, FindKind kind, Item item, int count, float regrow)
        {
            for (int i = 0; i < n; i++) if (Place(from, to, 0.6f) is { } p) Add(kind, item, count, At(p), regrow);
        }
        Scatter(jungle ? 9 : atoll ? 15 : 7, 0.8f, 5, FindKind.Driftwood, Item.Plank, 2, 1200);
        Scatter(atoll ? 10 : 5, 0.2f, 1.6f, FindKind.Seaweed, Item.Seaweed, 2, 900);
        Scatter(jungle ? 8 : atoll ? 4 : 18, atoll ? 2 : 4, atoll ? 6 : 34, FindKind.Stones, Item.Stone, 2, 1500);
        if (jungle) for (int i = 0; i < 5; i++) { float a = i * 1.26f + 0.4f; Add(FindKind.Clay, Item.Clay, 2, At(Pond + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 4.7f), 1500); }
        if (Wild && !atoll)
        {
            Scatter(jungle ? 6 : 14, 6, 34, FindKind.Iron, Item.MetalOre, 2, 1800);
            Scatter(jungle ? 5 : 11, jungle ? 10 : 6, jungle ? 40 : 34, FindKind.Copper, Item.CopperOre, 2, 1800);
        }
        Finds = finds;

        if (!Wild) _solids.Add((ToWorld(Camp + new Vector2(-4.6f, 0)), 0.9f, -1)); // back wall of the hut
        if (!Wild) foreach (float s in new[] { -1f, 1f }) for (int k = 0; k < 3; k++) _solids.Add((ToWorld(Camp + new Vector2(-1.4f - k * 1.05f, s * 2.35f)), 0.45f, -1));
        Ship = Wreck();
        // Drawn last: nothing else on the island moves because of it.
        if (Wild) Treasure = At(Place(atoll ? 3 : 4.5f, 9, atoll ? 0.8f : 1.5f) ?? Place(3, 30, 0.9f) ?? Vector2.Zero);
        var hidden = new List<Buried>();
        for (int i = 0; i < (atoll || !Wild ? 3 : jungle ? 5 : 4); i++)
            if (Place(atoll ? 2.2f : 3, atoll ? 7 : 32, 0.9f) is { } p)
            {
                float luck = rng.Unit();
                hidden.Add(new(HiddenId + i, i == 0 && Wild ? BuriedKind.Suitcase : luck < 0.55f ? BuriedKind.Tin : luck < 0.86f ? BuriedKind.Suitcase : BuriedKind.Strongbox, At(p), rng.Range(0, MathF.Tau)));
            }
        Hidden = hidden;
    }

    // --- Ground -------------------------------------------------------------------------------

    public Vector2 ToLocal(float x, float z)
    {
        float dx = x - Centre.X, dz = z - Centre.Y;
        return new(dx * _cos + dz * _sin, dz * _cos - dx * _sin);
    }

    public Vector2 ToWorld(Vector2 l) => Centre + new Vector2(l.X * _cos - l.Y * _sin, l.X * _sin + l.Y * _cos);

    static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Distance from the centre to the waterline at this local angle.</summary>
    float Shore(float a)
    {
        if (Kind == IslandKind.Atoll) return 50 + 3 * MathF.Sin(2 * a + _p0) + 2 * MathF.Sin(3 * a + _p1);
        float front = MathF.IEEERemainder(a, MathF.Tau) / 0.42f;
        return (Kind == IslandKind.Volcano ? 43 : 45) + 4.5f * MathF.Sin(2 * a + _p0) + 2.6f * MathF.Sin(3 * a + _p1) + 1.2f * MathF.Sin(5 * a + _p2) - 8 * MathF.Exp(-front * front);
    }

    /// <summary>Half the width of an atoll's ring at this local angle. Negative where the pass opens it to the sea.</summary>
    float Band(float a)
    {
        float pass = MathF.IEEERemainder(a, MathF.Tau) / 0.36f;
        return 8.5f + 2 * MathF.Sin(2 * a + _p1) + 1.3f * MathF.Sin(4 * a + _p2) - 23 * MathF.Exp(-pass * pass);
    }

    /// <summary>Metres to the nearest waterline, negative in the water.</summary>
    float Depth(Vector2 l)
    {
        float a = MathF.Atan2(l.Y, l.X), shore = Shore(a);
        if (Kind != IslandKind.Atoll) return shore - l.Length();
        float half = Band(a);
        return half - MathF.Abs(l.Length() - (shore - MathF.Max(half, 5)));
    }

    /// <summary>
    /// The lagoon empties through the pass, then along the shore away from the wreck: without it, a wind blowing into the pass would keep a raft there for ever.
    /// None on other islands, nor further away.
    /// </summary>
    internal Vector2? Ebb(Vector2 at)
    {
        if (Kind != IslandKind.Atoll) return null;
        var l = ToLocal(at.X, at.Y);
        float r = l.Length(), a = MathF.Atan2(l.Y, l.X);
        Vector2 way;
        if (r < 48 && !(l.X > 22 && MathF.Abs(l.Y) < 8)) way = new Vector2(28, 0) - l;
        else if (r < 70 && MathF.Abs(a) < 0.45f) way = new(1, -l.Y * 0.08f);
        else if (r < 92 && MathF.Abs(a) < 0.8f) way = new(0.4f, -1);
        else return null;
        return Vector2.Normalize(ToWorld(l + way) - at) * 0.8f;
    }

    /// <summary>Metres inland, negative at sea.</summary>
    public float Inland(float x, float z) => Depth(ToLocal(x, z));

    float Natural(Vector2 l)
    {
        float t = Depth(l);
        if (Kind == IslandKind.Atoll) return Ring(l, t);
        if (t <= 0)
        {
            float u = -t;
            return MathF.Max(Sink, -(0.09f * u + 0.085f * MathF.Pow(MathF.Max(0, u - 14), 1.5f)));
        }
        if (Kind == IslandKind.Volcano)
        {
            // A cone with ridges running down to the sea.
            float d = Vector2.Distance(l, Hill), cone = d / 18.5f, around = MathF.Atan2(l.Y - Hill.Y, l.X - Hill.X);
            return 0.115f * MathF.Min(t, 9) + (_hillTop * MathF.Exp(-cone * cone) + 0.8f * MathF.Sin(5 * around + _p2 + d * 0.06f) * Smooth(9, 17, d)
                + 0.35f * MathF.Sin(l.X * 0.43f + _p1) * MathF.Sin(l.Y * 0.39f + _p2) * Smooth(9, 14, d)) * Smooth(1.5f, 12, t);
        }
        float hill = Vector2.Distance(l, Hill) / 13, knoll = Vector2.Distance(l, Knoll) / 9;
        return 0.115f * MathF.Min(t, 9) + 1.6f * Smooth(8, 22, t)
            + 0.30f * MathF.Sin(l.X * 0.31f + _p1) * MathF.Sin(l.Y * 0.27f + _p2) * Smooth(6, 14, t)
            + (_hillTop * MathF.Exp(-hill * hill) + 3.5f * MathF.Exp(-knoll * knoll)) * Smooth(3, 17, t);
    }

    /// <summary>White sand all around, high enough for the storms, and a shallow lagoon inside.</summary>
    float Ring(Vector2 l, float t)
    {
        if (t > 0) return 0.115f * MathF.Min(t, 3) + 1.9f * Smooth(1.5f, 7.5f, t) + 0.22f * MathF.Sin(l.X * 0.31f + _p1) * MathF.Sin(l.Y * 0.27f + _p2) * Smooth(3, 7, t);
        float u = -t, a = MathF.Atan2(l.Y, l.X), middle = Shore(a) - MathF.Max(Band(a), 5);
        float sea = 0.16f * u + 0.085f * MathF.Pow(MathF.Max(0, u - 14), 1.5f), lagoon = MathF.Min(0.16f * u, 3.6f + 0.5f * MathF.Sin(l.X * 0.17f) * MathF.Sin(l.Y * 0.19f));
        return MathF.Max(Sink, -(sea + (lagoon - sea) * Smooth(-6, 6, middle - l.Length())));
    }

    float HeightLocal(Vector2 l)
    {
        float h = Natural(l), camp = Vector2.Distance(l, Camp), pond = Vector2.Distance(l, Pond);
        if (camp < 13 && !Wild) h += (_campLevel - h) * Smooth(13, 5.2f, camp);
        if (Kind == IslandKind.Atoll) return h;
        if (Kind == IslandKind.Volcano)
        {
            // The crater: a rim, and a lake below it.
            float level = _hillTop * 0.9f - 2.0f;
            return pond < 9.5f ? h + (level - 0.75f + 0.75f * MathF.Min(1.3f, pond * pond / (SpringRadius * SpringRadius)) - h) * Smooth(9.5f, 4.8f, pond) : h;
        }
        if (pond < 7) h += (SpringLevel - 0.75f + 0.75f * MathF.Min(1.3f, pond * pond / (SpringRadius * SpringRadius)) - h) * Smooth(7, 4.6f, pond);
        return h;
    }

    /// <summary>Ground of the island, sinking far below the sea floor around it.</summary>
    public float HeightAt(float x, float z) => Vector2.DistanceSquared(new(x, z), Centre) > Reach * Reach ? Sink : HeightLocal(ToLocal(x, z));

    Vector3 At(Vector2 l) { var w = ToWorld(l); return new(w.X, HeightLocal(l), w.Y); }
    Vector3 Stand(float x, float z) => new(x, HeightAt(x, z), z);

    public bool Covers(float x, float z, float margin = 0) => Vector2.Distance(new(x, z), Centre) < Reach + margin;

    /// <summary>Keeps what needs deep water off the shelf: at least this many metres from the waterline.</summary>
    public Vector3 Offshore(Vector3 p, float metres)
    {
        if (!Covers(p.X, p.Z)) return p;
        float short_ = Inland(p.X, p.Z) + metres;
        if (short_ <= 0) return p;
        var away = new Vector2(p.X, p.Z) - Centre;
        away = away.LengthSquared() > 1e-3f ? Vector2.Normalize(away) : Vector2.UnitX;
        return p + new Vector3(away.X, 0, away.Y) * short_;
    }

    /// <summary>Trunks, boulders and the walls of the hut stop whoever walks.</summary>
    public Vector2 Collide(Vector2 p, float body)
    {
        foreach (var (at, radius, tree) in _solids)
        {
            if (tree >= 0 && IsFelled(tree)) continue;
            float d = Vector2.Distance(p, at), near = radius + body;
            if (d < near) p = at + (d > 1e-3f ? (p - at) / d : Vector2.UnitX) * near;
        }
        return p;
    }

    /// <summary>How far along the way (0..1) something thin meets a trunk, a rock or the hut. Null: nothing there.</summary>
    internal float? Stops(Vector3 from, Vector3 to)
    {
        var (a, way) = (new Vector2(from.X, from.Z), new Vector2(to.X - from.X, to.Z - from.Z));
        float? best = null;
        foreach (var (at, radius, tree) in _solids)
        {
            if (tree >= 0 && IsFelled(tree)) continue;
            var o = a - at;
            float A = way.LengthSquared(), B = Vector2.Dot(o, way), C = o.LengthSquared() - radius * radius;
            if (A < 1e-8f || C < 0 || B * B - A * C is var under && under < 0) continue;
            float t = (-B - MathF.Sqrt(under)) / A;
            if (t is < 0 or > 1 || best <= t) continue;
            if (from.Y + (to.Y - from.Y) * t < HeightAt(at.X, at.Y) + (tree >= 0 ? 5 : radius * 1.2f + 0.3f)) best = t;
        }
        return best;
    }

    /// <summary>A dry place somewhere inland.</summary>
    internal Vector3 Somewhere(Rng rng, float from, float to)
    {
        float a = rng.Range(0, MathF.Tau), d = MathF.Max(3, Shore(a) - rng.Range(from, to));
        // Not in the pass of an atoll.
        for (int k = 0; k < 20 && Depth(new Vector2(MathF.Cos(a), MathF.Sin(a)) * d) < 0.2f; k++) (a, d) = (rng.Range(0, MathF.Tau), Shore(a) - MathF.Min(to, rng.Range(from, 6)));
        var w = Collide(ToWorld(new Vector2(MathF.Cos(a), MathF.Sin(a)) * d), 0.5f);
        return Stand(w.X, w.Y);
    }

    // --- Taking things --------------------------------------------------------------------------

    public bool IsThere(int id, double time) => !_taken.TryGetValue(id, out double back) || time >= back;
    public bool ChestOpen => _taken.ContainsKey(ChestId);
    /// <summary>Strokes already given over the treasure. Kept with what was taken, so a hole stays open.</summary>
    public int Digs => Enumerable.Range(1, DigsNeeded).Count(k => _taken.ContainsKey(ChestId + k));
    internal void Take(int id, double back) => _taken[id] = back;
    /// <summary>Chest or treasure already found.</summary>
    public bool Emptied => ChestOpen || Digs == DigsNeeded;
    /// <summary>Nobody is here any more: everything grows back. An open chest stays open.</summary>
    internal bool Renew()
    {
        bool full = Emptied;
        var back = _taken.Keys.Where(k => k < ChestId || k >= PalmId || k < HiddenId && !full).ToList();
        _cuts.Clear();
        _digs.Clear();
        foreach (int k in back) _taken.Remove(k);
        Burning = 0;
        return back.Count > 0;
    }
    internal void Empty() { if (Wild) for (int k = 1; k <= DigsNeeded; k++) Take(ChestId + k, double.MaxValue); else Take(ChestId, double.MaxValue); }
    internal void Load(IReadOnlyDictionary<int, double> taken, int page, float burning) { Burning = burning; foreach (var (k, v) in taken) _taken[k] = v; Page = page; }

    // --- In the ground --------------------------------------------------------------------------

    /// <summary>Strokes already given over what is hidden. Not saved.</summary>
    readonly Dictionary<int, int> _digs = [];
    public bool IsOut(Buried b) => _taken.ContainsKey(b.Id);
    /// <summary>How far it is out of the ground, 0..1.</summary>
    public float DigOf(Buried b) => IsOut(b) ? 1 : MathF.Min(1, _digs.GetValueOrDefault(b.Id) / (float)b.Strokes);
    /// <summary>A stroke of the shovel. True when it is out, for good.</summary>
    internal bool Dig(Buried b)
    {
        _digs[b.Id] = _digs.GetValueOrDefault(b.Id) + 1;
        if (_digs[b.Id] < b.Strokes) return false;
        Take(b.Id, double.MaxValue);
        return true;
    }
    /// <summary>One bit for each box already out, to remember an island by.</summary>
    internal int Unearthed
    {
        get => Hidden.Where(IsOut).Sum(b => 1 << b.Id - HiddenId);
        set { foreach (var b in Hidden) if ((value >> b.Id - HiddenId & 1) == 1) Take(b.Id, double.MaxValue); }
    }

    // --- Trees ----------------------------------------------------------------------------------

    /// <summary>Blows already given to a trunk. Not saved.</summary>
    readonly Dictionary<int, int> _cuts = [];
    public bool IsFelled(int tree) => _taken.ContainsKey(tree);
    public static int Stout(int tree) => tree >= TreeId ? 6 : 4;
    /// <summary>How far a trunk is cut, 0..1.</summary>
    public float CutOf(int tree) => MathF.Min(1, _cuts.GetValueOrDefault(tree) / (float)Stout(tree));
    /// <summary>The middle of the trunk at some height.</summary>
    public Vector3 BarkAt(int tree, float height) => tree >= TreeId ? FootOf(tree) + new Vector3(0, height, 0) : Palms[tree - PalmId] is var p ? p.TrunkAt(height / (p.Crown.Y - p.Foot.Y)) : default;
    public Vector3 FootOf(int tree) => tree >= TreeId ? Trees[tree - TreeId].Foot : Palms[tree - PalmId].Foot;

    /// <summary>The standing trunk at arm's length of someone, roughly where they look.</summary>
    public int? TrunkBy(Vector3 at, Vector2 look, float reach = 1.9f)
    {
        int? best = null;
        float min = reach;
        void Try(int tree, Vector3 trunk, float thick)
        {
            var to = new Vector2(trunk.X - at.X, trunk.Z - at.Z);
            float d = to.Length();
            if (d - thick >= min || MathF.Abs(trunk.Y - at.Y) > 3 || IsFelled(tree) || d > 0.3f && Vector2.Dot(to / d, look) < 0.8f) return;
            (best, min) = (tree, d - thick);
        }
        for (int i = 0; i < Palms.Count; i++) { var p = Palms[i]; Try(PalmId + i, p.TrunkAt(1.2f / (p.Crown.Y - p.Foot.Y)), 0.15f); }
        for (int i = 0; i < Trees.Count; i++) Try(TreeId + i, Trees[i].Foot, 0.3f);
        return best;
    }

    /// <summary>A blow. True when the trunk gives way.</summary>
    internal bool Cut(int tree, int depth)
    {
        _cuts[tree] = _cuts.GetValueOrDefault(tree) + depth;
        if (_cuts[tree] < Stout(tree)) return false;
        Take(tree, double.MaxValue);
        return true;
    }

    // --- The ship -------------------------------------------------------------------------------

    Wreck Wreck()
    {
        // On the edge of the shelf, to one side of the bay: broken in two, half out of the water.
        float a = 0.62f;
        var l = new Vector2(MathF.Cos(a), MathF.Sin(a)) * (Shore(a) + 15.5f);
        var at = At(l);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -(Turn + a) + 1.15f);
        Quaternion Tilt(float roll, float pitch) => turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, roll);
        var stern = new HullPart(at + new Vector3(0, 1.75f, 0), Tilt(0.24f, -0.05f), -10.4f, Wrecks.Break, true);
        var b = At(l * 0.93f + new Vector2(-l.Y, l.X) / l.Length() * -8);
        var bow = new HullPart(b + new Vector3(0, 1.3f, 0), Tilt(-0.95f, 0.10f), Wrecks.Break, 14, false);
        Vector3 Hold(float x, float y, float z) { var w = stern.ToWorld(new(x, y, z)); return w with { Y = MathF.Max(w.Y, HeightAt(w.X, w.Z) + 0.22f) }; }
        var beside = b + Vector3.Normalize(new Vector3(Centre.X - b.X, 0, Centre.Y - b.Z)) * 4.5f;
        return new Wreck((1L << 60) + (Id << 4), at, true, [stern, bow], [Hold(-5.5f, -1.0f, 0.2f), Hold(-2.6f, -1.2f, -0.5f), Stand(beside.X, beside.Z) + new Vector3(0, 0.2f, 0)]);
    }
}
