using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

public sealed class Debris
{
    public required int Id { get; init; }
    public required DebrisKind Kind { get; init; }
    public Vector3 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public float Yaw { get; set; }
    public float YawRate { get; set; }
    public bool Hooked { get; set; }
    /// <summary>Metres still to climb: what turns up close to the raft comes from below, not out of thin air.</summary>
    public float Rise { get; set; }
    /// <summary>Metres below the surface for sunken barrels, 0 for everything that floats.</summary>
    public float Depth { get; init; }
}

public enum HookState { Idle, Flying, InWater, Hooked }

public sealed class Hook
{
    public HookState State { get; internal set; } = HookState.Idle;
    public Vector3 Position { get; internal set; }
    public Vector3 Velocity { get; internal set; }
    public int? DebrisId { get; internal set; }
    /// <summary>0..1; at 1 the claws let go.</summary>
    public float Strain { get; internal set; }
    public float RopeLength { get; internal set; } = 20f;
    public float StrainMax { get; internal set; } = 1f;
    public bool Reinforced { get; internal set; }
}

/// <summary>Player intents for one step. The client only sends these; it decides no rule.</summary>
public readonly record struct Intents(
    bool Reel,
    /// <summary>World XZ heading.</summary>
    Vector2 ViewDirection,
    /// <summary>X: right, Y: forward, relative to the view.</summary>
    Vector2 Move = default,
    /// <summary>Vertical part of the view direction, -1..1.</summary>
    float LookY = 0,
    bool Up = false,
    bool Down = false,
    /// <summary>The use key is held: what takes time is being worked on.</summary>
    bool Work = false);

public enum GameEventKind
{
    HookSplash, HookCaught, HookReleased, Collected, CrateOpened, Built, Crafted, Drank, Ate,
    Fainted, NetCaught, StillReady, CannotAfford, NoSpot,
    BarrelOpened, Splash, RayLeapt, GullStole, GullFed, GullTamed, GullGift,
    SailSet, SailFurled, AnchorDown, AnchorUp, Paddled, MeltStarted, MeltDone, Removed, WindTurns,
    LineCast, LineIn, FishBites, FishGone, FishCaught, Cooked, CookStarted, Planted, Grown, DeskOpened, Studied, Learned, BaitThrown,
    LandAhead, Beached, SteppedAshore, SpringDrunk, ChestOpened, JournalRead, GoatMilked, ParrotFlew, NoWater, FireLit, FireFed, GoalReached, Slept, NotTired, NotNow, Dug, TreasureFound, NoShovel,
    CacheOpened, SharkLost, SharkArrives, Stung, WhalePasses, WreckNear,
    ClimbedAboard, Drowning, Repaired, SpearMissed, SharkComes, SharkStalks, SharkBites, SharkHit, SharkFlees, TileLost, PlayerBitten,
}

/// <summary>What the use key would act on: at most one of them.</summary>
public readonly record struct Reach(Animal? Gull = null, Cell? Station = null, ReefNode? Node = null, Debris? Debris = null, long? Cache = null,
    Animal? Beast = null, Find? Find = null, IslandPlace Place = IslandPlace.None);

public readonly record struct GameEvent(GameEventKind Kind, Item? Item = null, int Count = 0, Recipe? Recipe = null);

public sealed class Survival
{
    public float Thirst { get; internal set; } = 85f;
    public float Hunger { get; internal set; } = 85f;
    public float Health { get; internal set; } = 100f;
    /// <summary>Air left, 0..100. A full breath lasts BreathSeconds.</summary>
    public float Breath { get; internal set; } = 100f;
    public const float BreathSeconds = 28f;
    public const float ThirstPerSecond = 100f / (45f * 60f);
    public const float HungerPerSecond = 100f / (70f * 60f);
}

/// <summary>
/// Whole game state for the PMV. Fixed-step, seeded, no Godot reference (ADR 0006).
/// Units: metres, seconds. World origin near the raft start.
/// </summary>
public sealed class World
{
    public const float Dt = 1f / 60f;
    public const float DayLengthSeconds = 40f * 60f;
    const int NearDebris = 14, TargetDebris = 56, TargetBarrels = 7;
    const float GrabReach = 1.9f;
    const float CollectMargin = 1.2f;
    const float CatchRadius = 2.3f;
    const float NetRadius = 2.2f;

    readonly Rng _rng;
    readonly float _startHour;
    int _nextId = 1;
    float _netCooldown;
    readonly int _reefSalt;
    float _stingIn;

    public Waves Waves { get; } = Waves.Default();
    public Wind Wind { get; } = new();
    public Reef Reef { get; }
    public Wrecks Wrecks { get; }
    public Crags Crags { get; }
    /// <summary>Every island of the sea.</summary>
    public Archipelago Sea { get; private set; } = null!;
    /// <summary>The nearest one: whatever happens on land happens there.</summary>
    public Island Island { get; private set; } = null!;
    public LandLife LandLife { get; }
    /// <summary>How far downwind of the start the castaway's island lies.</summary>
    public const float FirstIsland = 250f;
    float _beached, _clear = 999;
    readonly List<long> _sighted = [], _visited = [], _emptied = [];
    /// <summary>Islands drawn on the chart, in the order they were seen, and those walked on.</summary>
    public IReadOnlyList<long> Sighted => _sighted;
    public IReadOnlyList<long> Visited => _visited;
    /// <summary>Those whose chest is open.</summary>
    public IReadOnlyList<long> Emptied => _emptied;
    /// <summary>Where the player means to go, as marked on the chart.</summary>
    public Vector2? Course { get; set; }
    public Raft Raft { get; } = new();
    public Hook Hook { get; } = new();
    public Inventory Inventory { get; } = new();
    public Survival Survival { get; } = new();
    public Weather Weather { get; } = new();
    public Fauna Fauna { get; }
    public PlayerBody Player { get; }
    public Shark Shark { get; }
    public Fishing Fishing { get; }
    readonly HashSet<Recipe> _tools = [];
    public Goals Goals { get; }
    readonly HashSet<Item> _studied = [];
    /// <summary>Tools and equipment, made once and kept.</summary>
    public bool HasTool(Recipe r) => r == Recipe.ReinforcedHook ? Hook.Reinforced : _tools.Contains(r);
    public bool HasSpear => HasTool(Recipe.Spear);
    public bool HasPaddle => HasTool(Recipe.Paddle);
    /// <summary>Studied at the desk.</summary>
    public IReadOnlySet<Item> Studied => _studied;
    public bool Knows(Recipe r) => Recipes.Study(r).All(_studied.Contains);
    /// <summary>Seconds before the next thrust.</summary>
    public float StrikeCooldown { get; private set; }
    internal Rng Random => _rng;
    public List<Debris> Debris { get; } = [];
    public Queue<GameEvent> Events { get; } = new();
    /// <summary>Seconds since the start. Double: a float would lose whole steps after a day of play.</summary>
    public double Time { get; private set; }
    /// <summary>Clock of the sea. It wraps where every wave has completed whole cycles, so nothing jumps.</summary>
    public float WaveTime => (float)(Time % Waves.LoopSeconds);
    /// <summary>Hour of day, 0..24. The game starts at 8:00 by default.</summary>
    public float Hour => (float)((_startHour + Time / DayLengthSeconds * 24.0) % 24.0);
    public bool IsDaylight => Hour is > 6f and < 20f;
    public int Fainted { get; private set; }

    public World(int seed, float startHour = 8f)
    {
        (Fauna, Player, Shark, Fishing) = (new Fauna(this), new PlayerBody(this), new Shark(this), new Fishing(this));
        Goals = new Goals(this);
        _startHour = startHour;
        Waves.Amplitude = Weather.Look.Amplitude;
        _rng = new Rng((ulong)seed);
        _reefSalt = seed;
        (Reef, Wrecks) = (new Reef(seed), new Wrecks(seed));
        Crags = new Crags(Wrecks);
        LandLife = new LandLife(this);
        SetSea(new Archipelago(seed, new Landfall(Archipelago.HomeId, Wind.Direction * FirstIsland, Wind.Angle + MathF.PI, Math.Abs(seed), IslandKind.Jungle)));
        Inventory.Add(Item.Water, 1);
        Inventory.Add(Item.Potato, 2);
        Inventory.Add(Item.Plank, 4);
        Inventory.Add(Item.Plastic, 2);
        Inventory.Add(Item.Leaf, 2);
        Raft.Position = new Vector3(0, Waves.HeightAt(0, 0, 0) + Raft.Freeboard, 0);
        Raft.Velocity = Wind.Direction * Raft.Drift;
        for (int i = 0; i < TargetDebris; i++) SpawnDebris(initial: true, Vector2.UnitX);
        for (int i = 0; i < TargetBarrels; i++) SpawnBarrel(initial: true);
    }

    public void Step(in Intents intents)
    {
        float t = WaveTime;
        var weather = Weather.Now;
        Weather.Step(Dt, _rng);
        if (Weather.Now != weather) { Wind.Swing(_rng); Events.Enqueue(new(GameEventKind.WindTurns)); }
        Wind.Step(Dt, Weather.Look.Wind);
        Waves.Amplitude = Weather.Look.Amplitude;
        Survival.Thirst = MathF.Max(0, Survival.Thirst - Survival.ThirstPerSecond * Dt);
        Survival.Hunger = MathF.Max(0, Survival.Hunger - Survival.HungerPerSecond * Dt);

        Raft.Trailing = Player.Swimming;
        StepShore();
        Raft.Step(Dt, t, Waves, Wind);
        foreach (var w in Wrecks.Near(Raft.Position.X, Raft.Position.Z, 60)) if (w.Mast is { } mast) Raft.PushOff(mast);
        StepDebris(t);
        StepHook(t, intents.Reel);
        StepStations();
        Player.Step(Dt, intents);
        Shark.Step(Dt);
        Fauna.Step(Dt, _rng, Player.OnRaft);
        LandLife.Step(Dt, _rng);
        StepWork(intents.Work);
        Island.Burning = MathF.Max(0, Island.Burning - Dt);
        Fishing.Step(Dt);
        StepBody();
        if (Math.Floor(Time * 2) != Math.Floor((Time + Dt) * 2)) { Goals.Check(); Travel(); }
        int barrels = Debris.Count(d => d.Kind == DebrisKind.SunkBarrel);
        bool scarce = Scarce;
        if (Debris.Count - barrels < TargetDebris + (scarce ? NearDebris : 0)) SpawnDebris(initial: false, intents.ViewDirection, scarce);
        for (; barrels < TargetBarrels; barrels++) SpawnBarrel(initial: false);
        Time += Dt;
    }

    // --- Save ---------------------------------------------------------------------------------

    public SaveData Save() => new()
    {
        Version = SaveData.CurrentVersion, Rng = _rng.State, Time = Time, StartHour = _startHour, NextId = _nextId,
        NetCooldown = _netCooldown, StingIn = _stingIn, Fainted = Fainted, Thirst = Survival.Thirst, Hunger = Survival.Hunger,
        Health = Survival.Health, Breath = Survival.Breath, Tools = [.. _tools.Order()], Studied = [.. _studied.Order()], StrikeCooldown = StrikeCooldown,
        Player = Player.Save(), Shark = Shark.Save(),
        Weather = new(Weather.Now, Weather.Next, Weather.Left, Weather.Look),
        Animals = [.. Fauna.Animals.Select(a => new SaveData.AnimalData(a.Id, a.Kind, a.State, a.Position, a.Velocity, a.Angle, a.Timer, a.Crate, a.Perch, a.Fed, a.Goal, a.Whale))],
        Items = new(Inventory.Counts),
        Island = new(Island.Id, new(Island.Taken), Island.Page, _beached, _clear, Raft.ShoreWay, Island.Burning),
        Sea = new(Sea.Home.Centre, Sea.Home.Turn, Sea.Home.Seed, Sea.Home.Kind, [.. _sighted], [.. _visited], [.. _emptied], Course),
        Goals = [.. Goals.Done.Order()],
        WindAngle = Wind.Angle, WindTarget = Wind.Target, ReefSalt = _reefSalt, ReefTaken = [.. Reef.Taken.Select(t => new SaveData.TakenData(t.Key, t.Value.X, t.Value.Y))], Gathered = Reef.Gathered,
        Raft = Raft.Save(),
        Hook = new(Hook.State, Hook.Position, Hook.Velocity, Hook.DebrisId, Hook.Strain, Hook.RopeLength, Hook.StrainMax, Hook.Reinforced),
        Debris = [.. Debris.Select(d => new SaveData.DebrisData(d.Id, d.Kind, d.Position, d.Velocity, d.Yaw, d.YawRate, d.Hooked, d.Depth))],
    };

    public World(SaveData s)
    {
        _rng = new Rng(s.Rng);
        _startHour = s.StartHour;
        _nextId = s.NextId;
        _netCooldown = s.NetCooldown;
        _stingIn = s.StingIn;
        Time = s.Time;
        Fainted = s.Fainted;
        (Fauna, Player, Shark, Fishing) = (new Fauna(this), new PlayerBody(this), new Shark(this), new Fishing(this));
        Goals = new Goals(this);
        (Weather.Now, Weather.Next, Weather.Left, Weather.Look) = (s.Weather.Now, s.Weather.Next, s.Weather.Left, s.Weather.Look);
        Waves.Amplitude = Weather.Look.Amplitude;
        Fauna.Animals.AddRange(s.Animals.Select(a => new Animal
        {
            Id = a.Id, Kind = a.Kind, State = a.State, Position = a.Position, Velocity = a.Velocity, Angle = a.Angle,
            Timer = a.Timer, Crate = a.Crate, Perch = a.Perch, Fed = a.Fed, Goal = a.Goal, Whale = a.Whale,
        }));
        Player.Load(s.Player);
        Shark.Load(s.Shark);
        StrikeCooldown = s.StrikeCooldown;
        _tools.UnionWith(s.Tools);
        _studied.UnionWith(s.Studied);
        (Wind.Angle, Wind.Target, Wind.Strength) = (s.WindAngle, s.WindTarget, s.Weather.Look.Wind);
        _reefSalt = s.ReefSalt;
        (Reef, Wrecks) = (new Reef(s.ReefSalt), new Wrecks(s.ReefSalt));
        Crags = new Crags(Wrecks);
        LandLife = new LandLife(this);
        SetSea(new Archipelago(s.ReefSalt, new Landfall(Archipelago.HomeId, s.Sea.Home, s.Sea.Turn, s.Sea.Seed, s.Sea.Kind)));
        _sighted.AddRange(s.Sea.Sighted);
        _visited.AddRange(s.Sea.Visited);
        _emptied.AddRange(s.Sea.Emptied);
        Course = s.Sea.Course;
        foreach (long id in _emptied) Sea.Find(id)?.Isle.Empty();
        Island = (Sea.Find(s.Island.Id) ?? Sea.Home).Isle;
        Island.Load(s.Island.Taken, s.Island.Page, s.Island.Burning);
        (_beached, _clear, Raft.ShoreWay) = (s.Island.Beached, s.Island.Clear, s.Island.Way);
        Reef.Load(s.ReefTaken, s.Gathered);
        (Survival.Thirst, Survival.Hunger, Survival.Health, Survival.Breath) = (s.Thirst, s.Hunger, s.Health, s.Breath);
        foreach (var (item, n) in s.Items) Inventory.Add(item, n);
        Raft.Load(s.Raft);
        var h = s.Hook;
        (Hook.State, Hook.Position, Hook.Velocity, Hook.DebrisId) = (h.State, h.Position, h.Velocity, h.DebrisId);
        (Hook.Strain, Hook.RopeLength, Hook.StrainMax, Hook.Reinforced) = (h.Strain, h.RopeLength, h.StrainMax, h.Reinforced);
        Debris.AddRange(s.Debris.Select(d => new Debris
        {
            Id = d.Id, Kind = d.Kind, Position = d.Position, Velocity = d.Velocity, Yaw = d.Yaw, YawRate = d.YawRate, Hooked = d.Hooked, Depth = d.Depth,
        }));
        Goals.Load(s.Goals);
    }

    // --- Island -----------------------------------------------------------------------------

    /// <summary>Where the compass says there is land. None without a compass, or while standing on it.</summary>
    public Vector2? LandAt => HasTool(Recipe.Compass) && !Player.Ashore ? Island.Centre : null;

    static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
    Vector2 Here => Flat(Player.Aboard ? Raft.Position : Player.Head);

    /// <summary>The solid ground, sea floor or island.</summary>
    public float GroundAt(float x, float z) => Sea.GroundAt(x, z);

    /// <summary>An island shows on the horizon from here, and grows back what was taken from there.</summary>
    public const float SightedAt = 420f, RenewedAt = 200f;
    const float HullDraught = 0.5f;

    internal void SetSea(Archipelago sea)
    {
        Sea = sea;
        (Wrecks.Sea, Reef.Sea) = (sea, sea);
        Island = sea.Nearest(Flat(Raft.Position)).Isle;
    }

    /// <summary>A sea with this island only, for tests.</summary>
    internal void SetIsland(Island isle) => SetSea(new Archipelago(_reefSalt, Landfall.Of(isle), only: true));

    /// <summary>Twice a second: which island is the nearest, what comes into sight, and what grows back once nobody is there.</summary>
    void Travel()
    {
        var at = Here;
        var near = Sea.Nearest(at);
        float far = Vector2.Distance(at, Island.Centre);
        if (near.Id != Island.Id && Vector2.Distance(at, near.Centre) < far - 10)
        {
            Island.Renew();
            Island = near.Isle;
            (_beached, _clear) = (0, 999);
        }
        else if (far > RenewedAt) Island.Renew();
        Reef.Renew(Player.Head is var head && Player.Aboard ? Raft.Position : head);
        foreach (var l in Sea.Near(at, SightedAt))
        {
            if (_sighted.Contains(l.Id)) continue;
            _sighted.Add(l.Id);
            Events.Enqueue(new(GameEventKind.LandAhead, Count: _sighted.Count - 1));
        }
        if (Player.Ashore && !_visited.Contains(Island.Id)) _visited.Add(Island.Id);
        if (Island.Emptied && !_emptied.Contains(Island.Id)) _emptied.Add(Island.Id);
        // Arrived.
        if (Course is { } goal && Vector2.Distance(goal, at) < 70) Course = null;
    }

    /// <summary>The raft and the beach: it runs aground, waits for whoever went ashore, then slides free along the shore.</summary>
    void StepShore()
    {
        var at = new Vector2(Raft.Position.X, Raft.Position.Z);
        float far = Vector2.Distance(at, Island.Centre);
        (Raft.Shore, Raft.Held, Raft.Tide) = (null, Player.Ashore, null);
        _clear = MathF.Min(999, _clear + Dt);
        if (far > Island.Reach) return;
        Raft.Tide = Island.Ebb(at);
        foreach (var p in Island.Ship.Parts) Raft.PushOff(new(p.Position.X, p.Position.Z), 4.2f);
        // It still follows the shore a little further out than it touches: otherwise the wind pins it there.
        const float feel = HullDraught + 0.4f;
        var push = Vector2.Zero;
        float touch = -99;
        for (int k = 0; k < 16; k++)
        {
            var o = new Vector2(MathF.Cos(k * MathF.Tau / 16), MathF.Sin(k * MathF.Tau / 16));
            var p = at + o * Raft.Radius * 0.9f;
            float h = Island.HeightAt(p.X, p.Y);
            touch = MathF.Max(touch, h);
            if (h > -feel) push -= o * (h + feel + 0.05f);
        }
        if (push != Vector2.Zero)
        {
            var off = push.LengthSquared() > 1e-8f ? Vector2.Normalize(push) : Vector2.Normalize(at - Island.Centre);
            if (_clear > 40)
            {
                // Away from the ship, which lies at 0.62 rad.
                var l = Island.ToLocal(at.X, at.Y);
                Raft.ShoreWay = MathF.Atan2(l.Y, l.X) > 0.75f ? 1 : -1;
                _beached = 30;
                Events.Enqueue(new(GameEventKind.Beached));
            }
            _clear = 0;
            Raft.Shore = off;
            if (touch > -HullDraught) Raft.Position += new Vector3(off.X, 0, off.Y) * 0.01f;
        }
        // Time to jump off, or to put things away once back on board.
        if (!Player.Aboard) _beached = MathF.Max(_beached, 10);
        else if (_beached > 0 && !Raft.Anchored) _beached -= Dt;
        Raft.Held |= _beached > 0 && _clear < 3;
    }

    // --- Debris -----------------------------------------------------------------------------

    void StepDebris(float t)
    {
        var raft = new Vector2(Raft.Position.X, Raft.Position.Z);
        var coming = ComingFrom;
        // Under way, what is behind will not come back. At rest, it may still be in sight.
        float behind = Vector2.Distance(Raft.Velocity, Wind.Current) > 0.5f ? 70 : 100;
        for (int i = Debris.Count - 1; i >= 0; i--)
        {
            var d = Debris[i];
            if (!d.Hooked)
            {
                d.Velocity = Vector2.Lerp(d.Velocity, Wind.Current, MathF.Min(1, Dt * 0.8f));
                d.Yaw += d.YawRate * Dt;
            }
            if (d.Depth == 0 && !d.Hooked) Fend(d);
            if (!d.Hooked && Sea.HeightAt(d.Position.X, d.Position.Z) is var sand && sand > -0.3f)
            {
                // Washed ashore.
                (d.Velocity, d.YawRate) = (Vector2.Zero, 0);
                d.Position = d.Position with { Y = MathF.Max(sand + 0.04f, Waves.HeightAt(d.Position.X, d.Position.Z, t) - DebrisInfo.Draft(d.Kind)) };
                if (Vector2.Distance(new(d.Position.X, d.Position.Z), raft) > 220) Debris.RemoveAt(i);
                continue;
            }
            float x = d.Position.X + d.Velocity.X * Dt, z = d.Position.Z + d.Velocity.Y * Dt;
            d.Position = new Vector3(x, Waves.HeightAt(x, z, t) * (d.Depth > 0 ? 0.4f : 1) - DebrisInfo.Draft(d.Kind) - d.Depth - d.Rise, z);
            d.Rise = MathF.Max(0, d.Rise - 0.9f * Dt);
            if (d.Depth > 0) d.Position = d.Position with { Y = MathF.Max(d.Position.Y, GroundAt(x, z) + 0.6f) };
            // What the raft has left behind makes room for new things ahead.
            var off = new Vector2(x, z) - raft;
            if (!d.Hooked && (off.Length() > (d.Depth > 0 ? 100f : 220f) || Vector2.Dot(off, coming) < -behind)) Debris.RemoveAt(i);
        }
        // Nets catch what drifts past them.
        _netCooldown = MathF.Max(0, _netCooldown - Dt);
        if (_netCooldown > 0) return;
        _netCooldown = 0.25f;
        foreach (var (square, tile) in Raft.Tiles)
        {
            if (tile.Station != Station.Net) continue;
            var l = square.ToLocal();
            var net = Raft.LocalToWorld(new Vector3(l.X, 0, l.Y));
            var near = Debris.FirstOrDefault(d => !d.Hooked && d.Depth == 0
                && Vector2.Distance(new Vector2(d.Position.X, d.Position.Z), new Vector2(net.X, net.Z)) < NetRadius);
            if (near != null) Collect(near, GameEventKind.NetCaught);
        }
    }

    /// <summary>What meets the raft bumps against it and slides along its side: time to pick it up by hand.</summary>
    void Fend(Debris d)
    {
        var l = Raft.WorldToLocal(d.Position);
        var p = new Vector2(l.X, l.Z);
        if (p.Length() > Raft.Radius + 1) return;
        var (distance, away) = Raft.Tiles.Keys.MinBy(h => Vector2.DistanceSquared(h.ToLocal(), p)).From(p);
        float gap = 0.4f - distance;
        if (gap <= 0) return;
        l += new Vector3(away.X, 0, away.Y) * MathF.Min(gap, 3 * Dt);
        var w = Raft.LocalToWorld(l);
        d.Position = new Vector3(w.X, d.Position.Y, w.Z);
        // Carried along for a while, and eased toward the nearer side.
        var ahead = Raft.Velocity.LengthSquared() > 1e-4f ? Vector2.Normalize(Raft.Velocity) : Wind.Direction;
        var side = new Vector2(-ahead.Y, ahead.X);
        float s = Vector2.Dot(new Vector2(w.X - Raft.Position.X, w.Z - Raft.Position.Z), side);
        d.Velocity = Raft.Velocity * 0.75f + side * (s < 0 ? -0.35f : 0.35f);
    }

    /// <summary>Where floating things arrive from, seen from the raft: ahead under way, upwind at anchor.</summary>
    Vector2 ComingFrom
    {
        get
        {
            var rel = Raft.Velocity - Wind.Current;
            return rel.LengthSquared() > 0.01f ? Vector2.Normalize(rel) : -Wind.Direction;
        }
    }

    /// <summary>Too little on its way to the raft. After a turn of the wind or a change of course, everything afloat is off to the side.</summary>
    bool Scarce
    {
        get
        {
            var up = ComingFrom;
            int n = 0;
            foreach (var d in Debris)
            {
                if (d.Hooked || d.Depth > 0) continue;
                var off = new Vector2(d.Position.X - Raft.Position.X, d.Position.Z - Raft.Position.Z);
                float along = Vector2.Dot(off, up);
                if (along is > 5 and < 90 && (off - up * along).Length() < 14) n++;
            }
            return n < NearDebris;
        }
    }

    void SpawnDebris(bool initial, Vector2 view, bool close = false)
    {
        var raft = new Vector2(Raft.Position.X, Raft.Position.Z);
        var c = Wind.Current;
        var up = ComingFrom;
        var side = new Vector2(-up.Y, up.X);
        Vector2 p = raft;
        bool free = false;
        for (int attempt = 0; attempt < 12 && !free; attempt++)
        {
            if (initial)
            {
                p = raft + up * Range(-25, 170) + side * (Range(-16, 16) + Range(-16, 16));
                if (Vector2.Distance(p, raft) < 6 || Sea.HeightAt(p.X, p.Y) > -2) continue;
            }
            else if (close)
            {
                p = raft + up * Range(28, 95) + side * (Range(-6, 6) + Range(-6, 6));
                if (Sea.HeightAt(p.X, p.Y) > -2) continue;
            }
            else
            {
                // Triangular spread: most debris aims at the raft, some passes wide.
                p = raft + up * Range(110, 180) + side * (Range(-15, 15) + Range(-15, 15));
                if (Sea.HeightAt(p.X, p.Y) > -2) continue;
                // Never pop into view: outside a 100-degree cone unless far away.
                var to = Vector2.Normalize(p - raft);
                if (view.LengthSquared() > 0.1f && Vector2.Dot(to, Vector2.Normalize(view)) > 0.64f
                    && Vector2.Distance(p, raft) < 160f) continue;
            }
            free = true;
        }
        if (!free) return; // the island is in the way: later
        Debris.Add(new Debris
        {
            Id = _nextId++,
            Kind = PickKind(),
            Rise = close ? 4 : 0,
            Position = new Vector3(p.X, close ? -4 : 0, p.Y),
            Velocity = c,
            Yaw = Range(0, MathF.Tau),
            YawRate = Range(-0.25f, 0.25f),
        });
    }

    /// <summary>Barrels hang below a cork float, out of the hook's reach: only a diver gets them.</summary>
    void SpawnBarrel(bool initial)
    {
        var raft = new Vector2(Raft.Position.X, Raft.Position.Z);
        var c = Wind.Current;
        var up = ComingFrom;
        float a = Range(0, MathF.Tau);
        var p = raft + (initial ? new Vector2(MathF.Cos(a), MathF.Sin(a)) * Range(12, 70)
            : up * Range(65, 90) + new Vector2(-up.Y, up.X) * Range(-20, 20));
        float depth = Range(3.5f, 8f);
        if (Sea.HeightAt(p.X, p.Y) > -3) return; // the island is in the way: later
        Debris.Add(new Debris
        {
            Id = _nextId++, Kind = DebrisKind.SunkBarrel, Position = new Vector3(p.X, -depth, p.Y), Velocity = c,
            Yaw = Range(0, MathF.Tau), YawRate = Range(-0.1f, 0.1f), Depth = depth,
        });
    }

    DebrisKind PickKind()
    {
        var kinds = Enum.GetValues<DebrisKind>();
        float total = kinds.Sum(DebrisInfo.Weight), r = Range(0, total);
        foreach (var k in kinds)
        {
            r -= DebrisInfo.Weight(k);
            if (r <= 0) return k;
        }
        return DebrisKind.Plank;
    }

    // --- Hook ---------------------------------------------------------------------------------

    /// <summary>Throws the hook from <paramref name="origin"/> (world). charge 0..1.</summary>
    public bool ThrowHook(Vector3 origin, Vector3 direction, float charge)
    {
        if (Hook.State != HookState.Idle || !Player.Aboard) return false;
        charge = Math.Clamp(charge, 0.05f, 1f);
        Hook.State = HookState.Flying;
        Hook.Position = origin;
        Hook.Velocity = Vector3.Normalize(direction + new Vector3(0, 0.18f, 0)) * (7f + 13f * charge);
        Hook.Strain = 0;
        Hook.DebrisId = null;
        return true;
    }

    public void RecallHook()
    {
        ReleaseDebris();
        Hook.State = HookState.Idle;
    }

    void ReleaseDebris()
    {
        if (Hook.DebrisId is int id && Debris.FirstOrDefault(d => d.Id == id) is { } d) d.Hooked = false;
        Hook.DebrisId = null;
    }

    void StepHook(float t, bool reel)
    {
        if (Hook.State == HookState.Idle) return;
        var anchor = Raft.Position;

        if (Hook.State == HookState.Flying)
        {
            Hook.Velocity += new Vector3(0, -9.81f, 0) * Dt;
            Hook.Position += Hook.Velocity * Dt;
            ClampRope(anchor);
            float h = MathF.Max(Island.HeightAt(Hook.Position.X, Hook.Position.Z), Waves.HeightAt(Hook.Position.X, Hook.Position.Z, t));
            if (Hook.Position.Y <= h)
            {
                Events.Enqueue(new(GameEventKind.HookSplash));
                var hp = new Vector2(Hook.Position.X, Hook.Position.Z);
                var target = Debris.Where(d => !d.Hooked && d.Depth == 0)
                    .Select(d => (d, dist: Vector2.Distance(new Vector2(d.Position.X, d.Position.Z), hp)))
                    .Where(x => x.dist < CatchRadius).OrderBy(x => x.dist).FirstOrDefault().d;
                if (target != null)
                {
                    target.Hooked = true;
                    Hook.DebrisId = target.Id;
                    Hook.State = HookState.Hooked;
                    Hook.Position = target.Position;
                    Events.Enqueue(new(GameEventKind.HookCaught));
                }
                else Hook.State = HookState.InWater;
                Hook.Velocity = Vector3.Zero;
            }
            return;
        }

        var debris = Hook.DebrisId is int id ? Debris.FirstOrDefault(d => d.Id == id) : null;
        float mass = debris != null ? DebrisInfo.Mass(debris.Kind) : 0.2f;
        var toRaft = new Vector2(anchor.X - Hook.Position.X, anchor.Z - Hook.Position.Z);
        float dist = toRaft.Length();
        var dir = dist > 1e-3f ? toRaft / dist : Vector2.Zero;

        if (reel)
        {
            // Heavy things come slower, and drag the raft toward them.
            float speed = 4.2f / (1f + mass * 0.45f);
            var v = dir * speed;
            v += Raft.Velocity; // reeled toward a raft under way
            Hook.Position += new Vector3(v.X * Dt, 0, v.Y * Dt);
            Raft.ExternalPull += -dir * (mass * 0.12f);
            Hook.Strain += (mass * 0.17f - 0.22f) * Dt;
        }
        else
        {
            var c = Wind.Current;
            Hook.Position += new Vector3(c.X * Dt, 0, c.Y * Dt);
            Hook.Strain -= 0.35f * Dt;
            ClampRope(anchor);
        }
        Hook.Strain = Math.Clamp(Hook.Strain, 0, Hook.StrainMax);
        Hook.Position = Hook.Position with { Y = Waves.HeightAt(Hook.Position.X, Hook.Position.Z, t) };
        if (debris != null)
        {
            debris.Velocity = Vector2.Zero;
            debris.Position = Hook.Position with { Y = Hook.Position.Y - DebrisInfo.Draft(debris.Kind) };
        }

        if (debris != null && Hook.Strain >= Hook.StrainMax)
        {
            ReleaseDebris();
            Hook.State = HookState.InWater;
            Events.Enqueue(new(GameEventKind.HookReleased));
            return;
        }

        if (dist < Raft.Radius + CollectMargin && reel)
        {
            if (debris != null) Collect(debris, GameEventKind.Collected);
            Hook.DebrisId = null;
            Hook.State = HookState.Idle;
        }
    }

    void ClampRope(Vector3 anchor)
    {
        var rel = Hook.Position - anchor;
        float horizontal = new Vector2(rel.X, rel.Z).Length();
        if (horizontal > Hook.RopeLength)
        {
            float k = Hook.RopeLength / horizontal;
            Hook.Position = new Vector3(anchor.X + rel.X * k, Hook.Position.Y, anchor.Z + rel.Z * k);
            Hook.Velocity = new Vector3(0, Hook.Velocity.Y, 0);
        }
    }

    void Collect(Debris d, GameEventKind kind)
    {
        Debris.Remove(d);
        if (d.Kind is DebrisKind.Barrel or DebrisKind.SunkBarrel)
        {
            bool sunk = d.Kind == DebrisKind.SunkBarrel;
            Events.Enqueue(new(sunk ? GameEventKind.BarrelOpened : GameEventKind.CrateOpened));
            Item[] loot = sunk ? [Item.Scrap, Item.Scrap, Item.Scrap, Item.MetalOre, Item.CopperOre, Item.Glass, Item.Water]
                : [Item.Scrap, Item.Scrap, Item.Plank, Item.Plastic, Item.Leaf, Item.Potato, Item.Beet, Item.Water];
            int n = _rng.Int(4, 7);
            for (int i = 0; i < n; i++)
            {
                var item = i == 0 && !sunk ? Item.Potato : loot[_rng.Int(0, loot.Length)];
                Inventory.Add(item);
                Events.Enqueue(new(kind, item, 1));
            }
            return;
        }
        var it = d.Kind switch { DebrisKind.Plank => Item.Plank, DebrisKind.Plastic => Item.Plastic, _ => Item.Leaf };
        Inventory.Add(it, 2);
        Events.Enqueue(new(kind, it, 2));
    }

    // --- Raft building, stations, needs -------------------------------------------------------

    public bool Build(Spot s)
    {
        if (!Raft.CanBuild(s)) { Events.Enqueue(new(GameEventKind.NoSpot)); return false; }
        if (!Pay(Recipes.Cost(s.Piece))) return false;
        Raft.Add(s);
        Events.Enqueue(new(GameEventKind.Built));
        return true;
    }

    public bool Craft(Recipe r, Cell? where = null, float? turn = null)
    {
        if (!Knows(r)) return false;
        if (Recipes.Places(r) is var station and not Station.None)
        {
            Cell? spot = where ?? Raft.AllTiles().Select(t => (Cell?)t.cell).FirstOrDefault(c => Raft.CanEquip(c!.Value, station));
            if (spot is not { } cell || !Raft.CanEquip(cell, station) || station == Station.Net && cell.Level > 0)
            {
                Events.Enqueue(new(GameEventKind.NoSpot));
                return false;
            }
            if (!Pay(Recipes.Cost(r))) return false;
            var tile = Raft.TileAt(cell)!;
            (tile.Station, tile.Open, tile.Melting, tile.StillWater) = (station, false, null, 0);
            tile.Turn = station == Station.Sail ? Raft.SailTurnFor(Wind.Direction) : turn ?? 0;
        }
        else
        {
            if (Owned(r) || !Pay(Recipes.Cost(r))) return false;
            if (Recipes.Makes(r) is var (item, n)) Inventory.Add(item, n);
            else if (r != Recipe.ReinforcedHook) _tools.Add(r);
            else (Hook.Reinforced, Hook.RopeLength, Hook.StrainMax) = (true, 30f, 1.7f);
        }
        Events.Enqueue(new(GameEventKind.Crafted));
        return true;
    }

    /// <summary>Tools are made once.</summary>
    public bool Owned(Recipe r) => HasTool(r);

    /// <summary>At the desk: one unit is taken apart to understand it.</summary>
    public bool Study(Item i)
    {
        if (!DeskNear || _studied.Contains(i) || !Recipes.Studies.Contains(i) || !Inventory.TryTake([(i, 1)])) return false;
        var before = Enum.GetValues<Recipe>().Where(Knows).ToHashSet();
        _studied.Add(i);
        Events.Enqueue(new(GameEventKind.Studied, i));
        foreach (var r in Enum.GetValues<Recipe>().Where(r => Knows(r) && !before.Contains(r))) Events.Enqueue(new(GameEventKind.Learned, Recipe: r));
        return true;
    }

    public bool DeskNear => Player.Aboard && Raft.AllTiles().Any(t => t.tile.Station == Station.Desk
        && Vector3.Distance(new Spot(Piece.Floor, t.cell.Square, t.cell.Level).Centre, Player.Feet) < 2.2f);

    /// <summary>Everything the desk can teach, for tests and staged scenes.</summary>
    public void LearnAll() => _studied.UnionWith(Recipes.Studies);

    bool Pay(IReadOnlyList<(Item item, int n)> cost)
    {
        if (Inventory.TryTake(cost)) return true;
        Events.Enqueue(new(GameEventKind.CannotAfford));
        return false;
    }

    /// <summary>Takes a piece apart, or the station standing on it first. Half the materials come back, fallen pieces included.</summary>
    public bool Dismantle(Spot s)
    {
        if (Raft.TileAt(s.Cell) is { Station: not Station.None } busy && s.Piece is Piece.Foundation or Piece.Floor or Piece.Armor)
        {
            Refund(Recipes.Cost(Recipes.Of(busy.Station)));
            busy.Station = Station.None;
        }
        else
        {
            if (!Raft.CanRemove(s)) { Events.Enqueue(new(GameEventKind.NoSpot)); return false; }
            var stations = Raft.AllTiles().Where(t => t.tile.Station != Station.None).ToList();
            foreach (var piece in Raft.Remove(s).Append(s)) Refund(Recipes.Cost(piece.Piece));
            foreach (var (cell, tile) in stations)
                if (Raft.TileAt(cell) != tile) Refund(Recipes.Cost(Recipes.Of(tile.Station)));
        }
        Events.Enqueue(new(GameEventKind.Removed));
        return true;
    }

    void Refund(IReadOnlyList<(Item item, int n)> cost)
    {
        foreach (var (item, n) in cost)
        {
            if (n < 2) continue;
            Inventory.Add(item, n / 2);
            Events.Enqueue(new(GameEventKind.Collected, item, n / 2));
        }
    }

    static float Seconds(Station s) => s switch { Station.Grill => 25f, Station.Planter => 260f, _ => 40f };
    const int Harvest = 3;

    void StepStations()
    {
        // The still boils in the sun and gathers the rain.
        float still = (IsDaylight ? (1 - Weather.Look.Cloud * 0.5f) / 60f : 0) + Weather.Look.Rain / 45f;
        foreach (var (_, tile) in Raft.AllTiles())
        {
            if (tile.MeltLeft > 0)
            {
                // Rain waters the vegetables.
                tile.MeltLeft -= Dt * (tile.Station == Station.Planter ? 1 + Weather.Look.Rain : 1);
                if (tile.MeltLeft <= 0) Events.Enqueue(new(tile.Station switch { Station.Grill => GameEventKind.Cooked, Station.Planter => GameEventKind.Grown, _ => GameEventKind.MeltDone }));
            }
            if (tile.Station != Station.SolarStill || tile.StillWater >= 3f) continue;
            bool wasReady = tile.StillWater >= 1f;
            tile.StillWater = MathF.Min(3f, tile.StillWater + Dt * still);
            if (!wasReady && tile.StillWater >= 1f) Events.Enqueue(new(GameEventKind.StillReady));
        }
    }

    /// <summary>What the station would take next, in the order of its list.</summary>
    public Item? NextFor(Station s) => Recipes.Turns(s).Keys.Where(i => Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    /// <summary>What it takes besides: wood for a fire, water for a plant.</summary>
    public static Item Feeds(Station s) => s == Station.Planter ? Item.Water : Item.Plank;

    bool UseSlow(Tile tile)
    {
        if (tile.MeltLeft > 0) return false;
        if (tile.Melting is { } done)
        {
            Give(Recipes.Turns(tile.Station)[done], tile.Station == Station.Planter ? Harvest : 1);
            tile.Melting = null;
            return true;
        }
        if (NextFor(tile.Station) is not { } raw || !Inventory.TryTake([(raw, 1), (Feeds(tile.Station), 1)])) { Events.Enqueue(new(GameEventKind.CannotAfford)); return false; }
        (tile.Melting, tile.MeltLeft) = (raw, Seconds(tile.Station));
        Events.Enqueue(new(tile.Station switch { Station.Grill => GameEventKind.CookStarted, Station.Planter => GameEventKind.Planted, _ => GameEventKind.MeltStarted }));
        return true;
    }

    /// <summary>Every sail follows the view while the turn key is held, from anywhere on board.</summary>
    public bool TurnSail(Vector2 view)
    {
        if (!Player.Aboard || view.LengthSquared() < 1e-6f) return false;
        bool any = false;
        foreach (var (_, tile) in Raft.AllTiles())
        {
            if (tile.Station != Station.Sail) continue;
            tile.Turn = Raft.SailTurnFor(view);
            any = true;
        }
        return any;
    }

    /// <summary>A stroke toward where the player looks.</summary>
    public bool Paddle(Vector2 view)
    {
        if (!HasPaddle || !Player.Aboard || StrikeCooldown > 0 || view.LengthSquared() < 1e-6f) return false;
        StrikeCooldown = 0.9f;
        _beached = 0; // pushed off
        Raft.Paddle(Vector2.Normalize(view));
        Events.Enqueue(new(GameEventKind.Paddled));
        return true;
    }

    // --- What the player can use from where they stand -----------------------------------------

    /// <summary>Closest usable thing: a gull on deck, a station, something on the bottom or something floating.</summary>
    public Reach InReach()
    {
        if (Player.Ashore) return OnLand();
        if (!Player.Swimming)
        {
            var gull = Fauna.Animals.Where(a => a is { Kind: AnimalKind.Gull, State: AnimalState.OnRaft, Tame: false })
                .FirstOrDefault(a => Vector3.Distance(a.Perch, Player.Feet) < 1.9f);
            var near = Raft.AllTiles().Where(t => t.tile.Station is Station.SolarStill or Station.Sail or Station.Anchor or Station.Smelter or Station.Desk or Station.Grill or Station.Planter or Station.Hammock or Station.Bed)
                .Select(t => (t.cell, dist: Vector3.Distance(new Spot(Piece.Floor, t.cell.Square, t.cell.Level).Centre, Player.Feet)))
                .Where(t => t.dist < 1.5f).OrderBy(t => t.dist).Take(1).ToList();
            // The closer of the two: a bird across the tile must not take the key from the sail underfoot.
            if (gull != null && GullFood != null && (near.Count == 0 || Vector3.Distance(gull.Perch, Player.Feet) < near[0].dist)) return new(Gull: gull);
            if (near.Count > 0) return new(Station: near[0].cell);
        }
        // From the deck, reach from the waist; in the water, from the head.
        var from = Player.Eyes - (Player.Swimming ? Vector3.Zero : Vector3.UnitY * 1.2f);
        if (Player.Swimming && NearestCache(from) is { } cache) return new(Cache: cache);
        if (Player.Swimming && Reef.Nearest(from, GrabReach) is { } node) return new(Node: node);
        return new(Debris: Debris.Where(d => !d.Hooked).Select(d => (d, dist: Vector3.Distance(d.Position, from)))
            .Where(x => x.dist < GrabReach).OrderBy(x => x.dist).FirstOrDefault().d);
    }

    /// <summary>The nearest thing within an arm's length of someone on the island.</summary>
    Reach OnLand()
    {
        var at = Player.Ground;
        (float d, Reach what) best = (GrabReach, default);
        void Try(Vector3 p, float reach, Func<Reach> what)
        {
            float d = Vector2.Distance(new(p.X, p.Z), new(at.X, at.Z)) * GrabReach / reach;
            if (d < best.d && MathF.Abs(p.Y - at.Y) < 2.6f) best = (d, what());
        }
        // Measured from the rim, so that the clay around it stays within reach.
        float rim = Vector2.Distance(new(at.X, at.Z), new(Island.Spring.X, Island.Spring.Z)) - Island.SpringRadius;
        if (Island.HasSpring && rim < 1.3f && MathF.Abs(Island.Spring.Y - at.Y) < 2.6f) best = (MathF.Max(0.3f, rim + 0.3f), new(Place: IslandPlace.Spring));
        if (!Island.Wild)
        {
            if (!Island.ChestOpen) Try(Island.Chest, 1.9f, () => new(Place: IslandPlace.Chest));
            Try(Island.Fire, 1.7f, () => new(Place: IslandPlace.Fire));
            Try(Island.Bed, 1.7f, () => new(Place: IslandPlace.Bed));
            Try(Island.Journal, 1.6f, () => new(Place: IslandPlace.Journal));
        }
        else if (Island.Digs < Island.DigsNeeded) Try(Island.Treasure, 1.8f, () => new(Place: IslandPlace.Treasure));
        foreach (var f in Island.Finds) if (Island.IsThere(f.Id, Time)) Try(f.Position, GrabReach, () => new(Find: f));
        foreach (var a in Fauna.Animals)
            if (a.Kind == AnimalKind.Goat && a.Angle <= 0 && LandLife.GoatFood != null) Try(a.Position, LandLife.FeedReach, () => new(Beast: a));
            else if (a.Kind == AnimalKind.Crab && a.State != AnimalState.Away) Try(a.Position, LandLife.GrabReach, () => new(Beast: a));
        foreach (var d in Debris) if (!d.Hooked) Try(d.Position, GrabReach, () => new(Debris: d));
        if (best.what == default && NearestCache(at + Vector3.UnitY * 0.8f) is { } cache) return new(Cache: cache);
        return best.what;
    }

    long? NearestCache(Vector3 from)
    {
        foreach (var w in Wrecks.Near(from.X, from.Z, 30))
            for (int i = 0; i < w.Caches.Count; i++)
                if (Vector3.Distance(w.Caches[i], from) < GrabReach + 0.3f && !Reef.IsTaken(CacheId(w, i))) return CacheId(w, i);
        return null;
    }

    /// <summary>Remembered with what was gathered on the floor; negative, so never mistaken for it.</summary>
    public static long CacheId(Wreck w, int i) => -(w.Id + i + 1);

    /// <summary>Old brass gears lie only here.</summary>
    void OpenCache(long id)
    {
        Reef.Take(id, Flat(Player.Head));
        Events.Enqueue(new(GameEventKind.CacheOpened));
        Give(Item.Gear, _rng.Unit() < 0.35f ? 2 : 1);
        Item[] loot = [Item.Scrap, Item.Scrap, Item.Nail, Item.Rope, Item.Glass, Item.Glass, Item.MetalIngot, Item.CopperIngot, Item.Water];
        int n = _rng.Int(3, 6);
        for (int k = 0; k < n; k++) Give(loot[_rng.Int(0, loot.Length)], _rng.Int(1, 3));
    }

    internal void Give(Item item, int n)
    {
        Inventory.Add(item, n);
        Events.Enqueue(new(GameEventKind.Collected, item, n));
    }

    // --- What takes a moment ------------------------------------------------------------------

    /// <summary>Seconds of work before it gives way: ore, stone, digging, locks. Zero for what is simply picked up.</summary>
    public float WorkFor(Reach r)
    {
        if (r.Place == IslandPlace.Chest || r.Cache != null) return 1.2f;
        if (r.Place == IslandPlace.Treasure) return HasPaddle ? 0.9f : 0;
        if (r.Debris is { Kind: DebrisKind.SunkBarrel }) return 0.8f;
        return (r.Node?.Item ?? r.Find?.Item) switch
        {
            Item.MetalOre or Item.CopperOre => 1.8f, Item.Stone => 1.1f, Item.Scrap => 1.0f, Item.Clay => 0.8f, Item.Sand => 0.6f, _ => 0,
        };
    }

    /// <summary>How far the work in hand has come, 0..1. Not saved: letting go starts it over, and so does loading.</summary>
    public float Work { get; private set; }
    Reach _workOn;

    void StepWork(bool held)
    {
        var r = held ? InReach() : default;
        float need = held ? WorkFor(r) : 0;
        if (need <= 0 || r != _workOn) Work = 0;
        _workOn = r;
        if (need <= 0 || (Work += Dt / need) < 1) return;
        Work = 0;
        Use();
    }

    /// <summary>The use key goes down: acts at once, except on what must be worked on by holding it.</summary>
    public bool Touch() => WorkFor(InReach()) <= 0 && Use();

    /// <summary>Where the thing in reach is, for whoever wants to point at it.</summary>
    public Vector3? PlaceOf(Reach r)
    {
        static Vector3 Up(Vector3 p, float h) => p + Vector3.UnitY * h;
        if (r.Gull is { } gull) return Raft.LocalToWorld(Up(gull.Perch, 0.4f));
        if (r.Station is { } c) return Raft.LocalToWorld(Up(new Spot(Piece.Floor, c.Square, c.Level).Centre, 0.7f));
        if (r.Beast is { } beast) return Up(beast.Position, beast.Kind == AnimalKind.Goat ? 0.9f : 0.2f);
        if (r.Node is { } node) return Up(node.Position, 0.15f);
        if (r.Find is { } find) return Up(find.Position, 0.15f);
        if (r.Debris is { } d) return d.Position;
        if (r.Cache is { } id)
        {
            foreach (var w in Wrecks.Near(Player.Head.X, Player.Head.Z, 30))
                for (int i = 0; i < w.Caches.Count; i++) if (CacheId(w, i) == id) return Up(w.Caches[i], 0.2f);
        }
        return r.Place switch
        {
            IslandPlace.Spring => Island.Spring, IslandPlace.Chest => Up(Island.Chest, 0.4f), IslandPlace.Journal => Up(Island.Journal, 0.7f),
            IslandPlace.Fire => Up(Island.Fire, 0.4f), IslandPlace.Bed => Up(Island.Bed, 0.4f), IslandPlace.Treasure => Up(Island.Treasure, 0.2f), _ => null,
        };
    }

    /// <summary>The act itself, whatever time it should take.</summary>
    public bool Use()
    {
        var r = InReach();
        if (r.Gull != null) return Fauna.Feed(r.Gull);
        if (r.Beast is { } beast) return beast.Kind == AnimalKind.Goat ? LandLife.Feed(beast) : LandLife.Catch(beast, _rng);
        if (r.Place != IslandPlace.None) return UsePlace(r.Place);
        if (r.Find is { } find)
        {
            Island.Take(find.Id, Time + find.Regrow);
            Give(find.Item, find.Count);
            return true;
        }
        if (r.Station is { } cell) return UseStation(cell);
        if (r.Cache is { } cache) { OpenCache(cache); return true; }
        if (r.Node is { } node)
        {
            Reef.Take(node.Id, Flat(node.Position));
            Inventory.Add(node.Item, 2);
            Events.Enqueue(new(GameEventKind.Collected, node.Item, 2));
            return true;
        }
        if (r.Debris == null) return false;
        Collect(r.Debris, GameEventKind.Collected);
        return true;
    }

    bool UsePlace(IslandPlace place)
    {
        switch (place)
        {
            case IslandPlace.Spring:
                Survival.Thirst = 100;
                Inventory.Add(Item.Water, Math.Max(0, SpringFill - Inventory[Item.Water]));
                Events.Enqueue(new(GameEventKind.SpringDrunk));
                return true;
            case IslandPlace.Chest:
                Island.Take(Island.ChestId, double.MaxValue);
                Events.Enqueue(new(GameEventKind.ChestOpened));
                foreach (var (item, n) in new[] { (Item.Gear, 2), (Item.Nail, 6), (Item.Rope, 4), (Item.MetalIngot, 2), (Item.Glass, 2) }) Give(item, n);
                return true;
            case IslandPlace.Fire: return UseFire();
            case IslandPlace.Bed: return Sleep();
            case IslandPlace.Treasure: return Dig();
            default:
                Events.Enqueue(new(GameEventKind.JournalRead, null, Island.Page + 1));
                Island.Page = (Island.Page + 1) % Island.Pages;
                return true;
        }
    }
    /// <summary>The paddle is the shovel. The last stroke opens the chest.</summary>
    bool Dig()
    {
        if (!HasPaddle) { Events.Enqueue(new(GameEventKind.NoShovel)); return false; }
        Island.Take(Island.ChestId + Island.Digs + 1, double.MaxValue);
        if (Island.Digs < Island.DigsNeeded) { Events.Enqueue(new(GameEventKind.Dug)); return true; }
        Give(Item.CopperIngot, _rng.Int(2, 5));
        Give(Item.MetalIngot, _rng.Int(2, 5));
        Give(Item.Glass, _rng.Int(2, 4));
        Give(Item.Nail, _rng.Int(4, 9));
        Give(Item.Gear, 2);
        // Told last: the message must not be pushed out by the list.
        Events.Enqueue(new(GameEventKind.TreasureFound));
        return true;
    }

    /// <summary>Seconds of fire for one plank, and at most.</summary>
    public const float PlankBurns = 150, FireMost = 600;

    /// <summary>Lights the hearth, cooks what is raw, or feeds the fire.</summary>
    bool UseFire()
    {
        bool lit = Island.Burning > 0;
        if (lit && NextFor(Station.Grill) is { } raw && Inventory.TryTake([(raw, 1)]))
        {
            Island.Burning = MathF.Max(1, Island.Burning - 10);
            Events.Enqueue(new(GameEventKind.Cooked));
            Give(Recipes.Cooking[raw], 1);
            return true;
        }
        if (Island.Burning > FireMost - PlankBurns) return false;
        if (!Pay([(Item.Plank, lit ? 1 : 2)])) return false;
        Island.Burning += lit ? PlankBurns : 2 * PlankBurns;
        Events.Enqueue(new(lit ? GameEventKind.FireFed : GameEventKind.FireLit));
        return true;
    }

    public bool IsBedtime => Hour is > 19 or < 5;
    const float WakeAt = 7;

    /// <summary>The night passes: slower thirst and hunger, and wounds heal. Not with a shark at the raft.</summary>
    bool Sleep()
    {
        if (!IsBedtime) { Events.Enqueue(new(GameEventKind.NotTired)); return false; }
        if (Shark.State is SharkState.Approach or SharkState.Bite) { Events.Enqueue(new(GameEventKind.NotNow)); return false; }
        float hours = (WakeAt - Hour + 24) % 24, seconds = hours * DayLengthSeconds / 24;
        Time += seconds;
        // Never to the point of harm: one wakes up thirsty, not dying.
        Survival.Thirst = MathF.Max(MathF.Min(Survival.Thirst, 15), Survival.Thirst - seconds * Survival.ThirstPerSecond * 0.5f);
        Survival.Hunger = MathF.Max(MathF.Min(Survival.Hunger, 15), Survival.Hunger - seconds * Survival.HungerPerSecond * 0.5f);
        Survival.Health = MathF.Min(100, Survival.Health + hours * 6);
        foreach (var (_, tile) in Raft.AllTiles()) if (tile.MeltLeft > 0) tile.MeltLeft = MathF.Max(0.01f, tile.MeltLeft - seconds);
        Island.Burning = MathF.Max(0, Island.Burning - seconds);
        RecallHook();
        Fishing.Drop();
        Events.Enqueue(new(GameEventKind.Slept));
        Goals.Reach(Goal.Sleep);
        return true;
    }

    /// <summary>Bottles filled at the spring.</summary>
    const int SpringFill = 6;

    bool UseStation(Cell cell)
    {
        var tile = Raft.TileAt(cell)!;
        switch (tile.Station)
        {
            case Station.SolarStill: return CollectStill(cell);
            case Station.Smelter or Station.Grill or Station.Planter: return UseSlow(tile);
            case Station.Hammock or Station.Bed: return Sleep();
            case Station.Desk: Events.Enqueue(new(GameEventKind.DeskOpened)); return true;
            default:
                tile.Open = !tile.Open;
                Events.Enqueue(new((tile.Station, tile.Open) switch
                {
                    (Station.Sail, true) => GameEventKind.SailSet, (Station.Sail, false) => GameEventKind.SailFurled,
                    (_, true) => GameEventKind.AnchorDown, _ => GameEventKind.AnchorUp,
                }));
                return true;
        }
    }

    /// <summary>Thrust with the spear, or with the hook in hand for want of better.</summary>
    public bool Strike(Vector3 look, bool spear)
    {
        if (StrikeCooldown > 0 || spear && !HasSpear) return false;
        StrikeCooldown = 0.65f;
        if (Shark.Struck(Player.Eyes, Vector3.Normalize(look), spear)) return true;
        Events.Enqueue(new(GameEventKind.SpearMissed));
        return false;
    }

    public bool Repair(Square h)
    {
        if (!Raft.Tiles.TryGetValue(h, out var tile) || tile.Health >= 99) return false;
        if (!Inventory.TryTake([(Item.Plank, 1)])) { Events.Enqueue(new(GameEventKind.CannotAfford)); return false; }
        tile.Health = 100;
        Events.Enqueue(new(GameEventKind.Repaired));
        return true;
    }

    // --- Needs --------------------------------------------------------------------------------

    void StepBody()
    {
        StrikeCooldown = MathF.Max(0, StrikeCooldown - Dt);
        _stingIn = MathF.Max(0, _stingIn - Dt);
        if (Player.Underwater && _stingIn <= 0 && Jellies.Touching(Player.Head - Vector3.UnitY * 0.4f, Time, Sea) != null)
        {
            _stingIn = 2.5f;
            Survival.Health = MathF.Max(0, Survival.Health - Jellies.Sting);
            Events.Enqueue(new(GameEventKind.Stung));
        }
        float before = Survival.Breath;
        Survival.Breath = Player.Underwater
            ? MathF.Max(0, before - 100f / BreathSeconds * Dt)
            : MathF.Min(100, before + 40 * Dt);
        if (before > 25 && Survival.Breath <= 25) Events.Enqueue(new(GameEventKind.Drowning));
        if (Survival.Breath <= 0) Survival.Health -= 9 * Dt;
        else if (Survival.Health > 0 && Survival.Thirst > 20 && Survival.Hunger > 20) Survival.Health = MathF.Min(100, Survival.Health + 0.35f * Dt);
        if (Survival.Thirst <= 0 || Survival.Hunger <= 0 || Survival.Health <= 0) Faint();
    }

    /// <summary>The brass flask holds two more breaths.</summary>
    public float BreathSeconds => Survival.BreathSeconds * (HasTool(Recipe.AirFlask) ? 3 : 1);

    public bool CollectStill(Cell cell)
    {
        if (Raft.TileAt(cell) is not { Station: Station.SolarStill } tile) return false;
        int n = (int)tile.StillWater;
        if (n == 0) return false;
        tile.StillWater -= n;
        Inventory.Add(Item.Water, n);
        Events.Enqueue(new(GameEventKind.Collected, Item.Water, n));
        return true;
    }

    public bool Drink()
    {
        if (Drinkable is not { } drink || !Inventory.TryTake([(drink, 1)])) return false;
        Quaff(drink);
        Events.Enqueue(new(GameEventKind.Drank));
        return true;
    }

    /// <summary>What the player would drink next: water first.</summary>
    public Item? Drinkable => new[] { Item.Water, Item.Coconut, Item.Milk }.Where(i => Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    void Quaff(Item i)
    {
        Survival.Thirst = MathF.Min(100, Survival.Thirst + Recipes.Quench(i));
        if (Recipes.Meal(i) is not var (hunger, health)) return;
        Survival.Hunger = MathF.Min(100, Survival.Hunger + hunger);
        Survival.Health = Math.Clamp(Survival.Health + health, 1, 100);
    }

    /// <summary>What the player would eat next: cooked first, raw fish last.</summary>
    public Item? Food => new[] { Item.BakedPotato, Item.GrilledFish, Item.GrilledCrab, Item.Banana, Item.Potato, Item.Beet, Item.Coconut, Item.Milk, Item.Crab, Item.Fish }.Where(i => Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    /// <summary>What a gull accepts: raw things, fish first.</summary>
    public Item? GullFood => new[] { Item.Fish, Item.Potato, Item.Beet }.Where(i => Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    public bool Eat(Item? choice = null)
    {
        if ((choice ?? Food) is not { } food || Recipes.Meal(food) == null || !Inventory.TryTake([(food, 1)])) return false;
        Quaff(food);
        Events.Enqueue(new(GameEventKind.Ate, food));
        return true;
    }

    /// <summary>A smelly bundle thrown far: the shark follows it and forgets the raft for a while.</summary>
    public bool ThrowBait()
    {
        if (!Inventory.TryTake([(Item.Bait, 1)])) return false;
        Shark.Lure();
        Events.Enqueue(new(GameEventKind.BaitThrown));
        return true;
    }

    /// <summary>Fainting: not a hard death (SPEC 5.5). Wake up weaker, some items lost.</summary>
    void Faint()
    {
        Fainted++;
        Survival.Thirst = MathF.Max(Survival.Thirst, 35);
        Survival.Hunger = MathF.Max(Survival.Hunger, 35);
        Survival.Health = MathF.Max(Survival.Health, 60);
        Survival.Breath = 100;
        Player.PutOnDeck(Vector2.Zero);
        foreach (var item in new[] { Item.Plank, Item.Plastic, Item.Leaf, Item.Rope })
        {
            int lost = Inventory[item] / 2;
            if (lost > 0) Inventory.TryTake([(item, lost)]);
        }
        Time += DayLengthSeconds / 24f * 3f; // three hours pass
        RecallHook();
        Fishing.Drop();
        Events.Enqueue(new(GameEventKind.Fainted));
    }

    // --- Staging, for captures and tests ------------------------------------------------------

    public void StageWeather(WeatherKind kind)
    {
        (Weather.Now, Weather.Next, Weather.Left, Weather.Look) = (kind, WeatherKind.Breeze, 600, WeatherLook.Of(kind));
    }

    /// <summary>The raft in the bay and the player on the island, this many metres inland at this local angle (degrees).</summary>
    public void StageIsland(float angle, float inland)
    {
        var bay = Island.ToWorld(new Vector2(54, 0));
        Raft.Position = new Vector3(bay.X, 0, bay.Y);
        Raft.Velocity = default;
        Debris.Clear();
        float a = angle * MathF.PI / 180;
        var p = Island.ToWorld(new Vector2(MathF.Cos(a), MathF.Sin(a)));
        var dir = Vector2.Normalize(p - Island.Centre);
        float d = 90;
        while (d > 1 && Island.Inland(Island.Centre.X + dir.X * d, Island.Centre.Y + dir.Y * d) < inland) d -= 0.25f;
        p = Island.Collide(Island.Centre + dir * d, 0.3f);
        (Player.Swimming, Player.Ashore, Player.FallSpeed, Player.Velocity) = (false, true, 0, default);
        Player.Head = new Vector3(p.X, Island.HeightAt(p.X, p.Y) + PlayerBody.EyeHeight, p.Y);
        Shark.Position = Raft.Position + new Vector3(60, -3, 0);
    }

    /// <summary>The raft in front of the bay, this many metres from the waterline.</summary>
    /// <summary>For measures: pulls the raft along.</summary>
    public void Tow(Vector2 by) => Raft.Position += new Vector3(by.X, 0, by.Y);
    public void StageOffshore(float metres)
    {
        var p = Island.ToWorld(new Vector2(38 + metres, 0));
        Raft.Position = new Vector3(p.X, 0, p.Y);
        Raft.Velocity = Wind.Direction * Raft.Drift;
        Debris.Clear();
    }

    /// <summary>A wild island of this kind in place of the castaway's.</summary>
    public void StageWild(IslandKind kind = IslandKind.Jungle)
    {
        var home = Sea.Home;
        SetSea(new Archipelago(_reefSalt, new Landfall(home.Id, home.Centre, home.Turn, -(Math.Abs(home.Seed) + 1), kind)));
    }

    public void StageFire() => Island.Burning = FireMost;

    /// <summary>The player standing on the island there.</summary>
    public void StageAt(Vector2 p) => (Player.Swimming, Player.Ashore, Player.Velocity, Player.Head) = (false, true, default, new Vector3(p.X, Island.HeightAt(p.X, p.Y) + PlayerBody.EyeHeight, p.Y));

    public void StageSwimmer(float depth, float away)
    {
        Player.Swimming = true;
        Player.Head = Raft.Position + new Vector3(away, -depth - Raft.Freeboard, 0);
    }

    /// <summary>A diver this far above the floor, the raft overhead.</summary>
    public void StageDive(float x, float z, float above)
    {
        Raft.Position = new Vector3(x + 4, 0, z + 4);
        Debris.Clear();
        Player.Swimming = true;
        Player.Head = new Vector3(x, Seabed.HeightAt(x, z) + above, z);
        Shark.Position = Raft.Position + new Vector3(60, -3, 0);
    }

    public void StageBig(AnimalKind kind, Vector3 at, Vector3 speed, WhaleKind whale = default)
    {
        Step(new Intents(false, Vector2.UnitX));
        var a = Fauna.Animals.First(a => a.Kind == kind);
        (a.State, a.Position, a.Velocity, a.Angle, a.Timer) = (AnimalState.Swim, at, speed, MathF.Atan2(speed.Z, speed.X), 60);
        a.Whale = whale;
    }

    public void StagePlayer(Vector3 feet) => Player.Feet = feet;

    /// <summary>A gull on deck and a ray leaping beside the raft.</summary>
    public void StageAnimals()
    {
        Step(new Intents(false, Vector2.UnitX));
        var gull = Fauna.Animals.First(a => a.Kind == AnimalKind.Gull);
        (gull.State, gull.Perch, gull.Timer) = (AnimalState.OnRaft, new Vector3(1.5f, 0, -0.2f), 999);
        var ray = Fauna.Animals.First(a => a.Kind == AnimalKind.Ray);
        (ray.State, ray.Position, ray.Velocity) = (AnimalState.Leap, Raft.Position + new Vector3(6, -1, -1), new Vector3(0.6f, 13f, 1.5f));
    }

    /// <summary>The shark is about to bite the raft.</summary>
    /// <summary>A shark swimming past the player, for a portrait.</summary>
    public void StagePortrait(SharkKind kind, Vector3 at, Vector3 heading)
    {
        Shark.Become(kind);
        (Shark.State, Shark.Timer, Shark.Position, Shark.Velocity, Shark.Heading) = (SharkState.Patrol, 99, at, heading * 2, heading);
    }

    public void StageShark(SharkKind kind = default) { Shark.Become(kind); Shark.RaftIn = 0; }

    float Range(float a, float b) => _rng.Range(a, b);
}
