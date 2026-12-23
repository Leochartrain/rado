using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

public sealed class Debris
{
    public required int Id { get; set; }
    public required DebrisKind Kind { get; set; }
    public Vector3 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public float Yaw { get; set; }
    public float YawRate { get; set; }
    public bool Hooked { get; set; }
    /// <summary>Metres still to climb: what turns up close to the raft comes from below, not out of thin air.</summary>
    public float Rise { get; set; }
    /// <summary>Metres below the surface for sunken barrels, 0 for everything that floats.</summary>
    public float Depth { get; set; }
    /// <summary>What is inside, once that is known.</summary>
    public List<Pile>? Content { get; set; }
    /// <summary>For a carcass: whose it was.</summary>
    public SharkKind? Shark { get; init; }
}

/// <summary>Player intents for one step. The client only sends these; it decides no rule.</summary>
/// <summary>How hard the sea is. Peaceful: nothing attacks or steals. Creative: no needs either, everything is known and free, and one can fly.</summary>
public enum Mode { Survival, Peaceful, Creative }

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
    HookSplash, HookCaught, HookOnDeck, Collected, CrateOpened, Built, Crafted, Drank, Ate,
    Fainted, NetCaught, NetFull, StillReady, CannotAfford, NoSpot,
    BarrelOpened, Splash, RayLeapt, GullStole, GullFed, GullTamed, GullGift,
    SailSet, SailFurled, AnchorDown, AnchorUp, Paddled, MeltStarted, MeltDone, Removed, WindTurns,
    LineCast, LineIn, FishBites, FishGone, FishCaught, Cooked, CookStarted, Planted, Grown, DeskOpened, Studied, Learned, BaitThrown,
    LandAhead, Beached, SteppedAshore, SpringDrunk, ChestOpened, JournalRead, GoatMilked, ParrotFlew, NoWater, FireLit, FireFed, GoalReached, Slept, NotTired, NotNow, Dug, TreasureFound, NoShovel, Shovelled, Unearthed,
    CacheOpened, CameAboard, StashOpened, LogRead, SharkLost, SharkArrives, Stung, WhalePasses, WreckNear,
    BagFull, ToolBroke, NotEmpty, ChestUsed, Thrown, BottleFilled, NoBottle, Purified, TreeHit, TreeFelled, PotOpened, NoPot, GullOnCrops, GullAteCrop, Invigorated,
    HelmTaken, HelmLeft, Throttled, Stoked, FireboxFull, SteamOut,
    ArrowShot, ArrowStuck, NoArrow, BoarWarns, BoarCharges, BoarHit, BoarSlain, Gored,
    NetThrown, Snared, NetTorn, Lifted, SetDown, NotHere, HerdFull, MilkReady, EggLaid, Watered, GrassFull,
    ClimbedAboard, Drowning, Repaired, SpearMissed, SharkComes, SharkStalks, SharkBites, SharkHit, SharkWounded, SharkSlain, SharkFlees, TileLost, PlayerBitten,
}

/// <summary>What the use key would act on: at most one of them.</summary>
public readonly record struct Reach(Animal? Gull = null, Fixture? Fixture = null, Square? Net = null, ReefNode? Node = null, Debris? Debris = null, long? Cache = null,
    Animal? Beast = null, Find? Find = null, IslandPlace Place = IslandPlace.None, Kept? Kept = null);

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
    /// <summary>What the last good meal does, and for how long.</summary>
    public Perk Perk { get; internal set; }
    public float PerkLeft { get; internal set; }
    internal float Appetite => Perk == Perk.Full ? 0.5f : 1;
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
    /// <summary>From an arm leaning over the edge.</summary>
    const float ScoopReach = 2.6f;

    readonly Rng _rng;
    readonly float _startHour;
    int _nextId = 1;
    readonly int _reefSalt;
    float _stingIn;

    public Waves Waves { get; } = Waves.Default();
    public Wind Wind { get; } = new();
    public Reef Reef { get; }
    public Wrecks Wrecks { get; }
    public Crags Crags { get; }
    /// <summary>The rafts nobody steers any more.</summary>
    public Strays Strays { get; }
    /// <summary>Every island of the sea.</summary>
    public Archipelago Sea { get; private set; } = null!;
    /// <summary>The nearest one: whatever happens on land happens there.</summary>
    public Island Island { get; private set; } = null!;
    public LandLife LandLife { get; }
    /// <summary>How far downwind of the start the castaway's island lies.</summary>
    public const float FirstIsland = 250f;
    float _beached, _clear = 999;
    readonly List<long> _sighted = [], _visited = [], _emptied = [];
    /// <summary>What was dug out of which island.</summary>
    readonly Dictionary<long, int> _dug = [];
    /// <summary>Islands drawn on the chart, in the order they were seen, and those walked on.</summary>
    public IReadOnlyList<long> Sighted => _sighted;
    public IReadOnlyList<long> Visited => _visited;
    /// <summary>Those whose chest is open.</summary>
    public IReadOnlyList<long> Emptied => _emptied;
    /// <summary>Where the player means to go, as marked on the chart.</summary>
    public Vector2? Course { get; set; }
    public Raft Raft { get; } = new();
    public Hook Hook { get; }
    /// <summary>What the player carries.</summary>
    public Inventory Inventory { get; }
    /// <summary>What the player wears: head, back, side, feet, chest.</summary>
    public Inventory Worn { get; } = new(Items.WornRoom, accepts: (item, square) => Items.WornAt(item) == square);
    public Survival Survival { get; } = new();
    public Weather Weather { get; } = new();
    public Fauna Fauna { get; }
    public PlayerBody Player { get; }
    public Shark Shark { get; }
    public Fishing Fishing { get; }
    public Archery Archery { get; }
    /// <summary>The animals of the raft.</summary>
    public Herd Herd { get; }
    /// <summary>With an animal in the arms, no tool can be used.</summary>
    public bool HandsFull => Herd.Arms != null;
    internal int NewId() => _nextId++;
    public Goals Goals { get; }
    readonly HashSet<Item> _studied = [];
    /// <summary>Carried or worn.</summary>
    public bool Has(Item i) => Inventory[i] > 0 || Worn[i] > 0;
    public bool Wears(Item i) => Worn[i] > 0;
    public bool HasTool(Recipe r) => Recipes.Makes(r) is var (item, _) && Has(item);
    /// <summary>The spear in hand, or the best of the bag.</summary>
    public Item? Spear => Inventory.InHand is { Empty: false, Item: Item.Spear or Item.IronSpear } held ? held.Item
        : Has(Item.IronSpear) ? Item.IronSpear : Has(Item.Spear) ? Item.Spear : null;
    public bool HasSpear => Spear != null;
    /// <summary>The axe in hand.</summary>
    public Item? Axe => Inventory.InHand is { Empty: false, Item: Item.Axe or Item.IronAxe } held ? held.Item : null;
    public bool HasPaddle => HasTool(Recipe.Paddle);
    /// <summary>Studied at the desk.</summary>
    public IReadOnlySet<Item> Studied => _studied;
    public bool Knows(Recipe r) => Free || Recipes.Study(r).All(_studied.Contains);

    public Mode Mode { get; private set; }
    /// <summary>Nothing attacks.</summary>
    public bool Calm => Mode != Mode.Survival;
    /// <summary>Nothing to eat, nothing to pay, everything known.</summary>
    public bool Free => Mode == Mode.Creative;
    /// <summary>It can change at any time.</summary>
    public void Play(Mode mode) => Mode = mode;
    public bool Affords(IReadOnlyList<(Item item, int n)> cost) => Free || Inventory.Has(cost);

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

    internal static Inventory Bag(Func<bool> pack)
    {
        const int plain = Inventory.BarRoom + Inventory.PocketRoom, all = plain + Inventory.PackRoom;
        return new(all, Inventory.BarRoom, () => pack() ? all : plain);
    }

    public World(int seed, float startHour = 8f)
    {
        (Fauna, Player, Shark, Fishing, Inventory) = (new Fauna(this), new PlayerBody(this), new Shark(this), new Fishing(this), Bag(() => Wears(Item.Backpack)));
        (Hook, Archery, Herd) = (new Hook(this), new Archery(this), new Herd(this));
        Goals = new Goals(this);
        _startHour = startHour;
        Waves.Amplitude = Weather.Look.Amplitude;
        _rng = new Rng((ulong)seed);
        _reefSalt = seed;
        (Reef, Wrecks) = (new Reef(seed), new Wrecks(seed));
        Crags = new Crags(Wrecks);
        Strays = new Strays(seed);
        LandLife = new LandLife(this);
        SetSea(new Archipelago(seed, new Landfall(Archipelago.HomeId, Wind.Direction * FirstIsland, Wind.Angle + MathF.PI, Math.Abs(seed), IslandKind.Jungle)));
        // A hook, a last bottle of water, something to eat: the rest is on the water.
        Inventory.Add(Item.Hook);
        Inventory.Add(Item.Water);
        Inventory.Add(Item.Potato, 2);
        Raft.Position = new Vector3(0, Waves.HeightAt(0, 0, 0) + Raft.Freeboard, 0);
        Raft.Velocity = Wind.Direction * Raft.Drift;
        for (int i = 0; i < TargetDebris; i++) SpawnDebris(initial: true, Vector2.UnitX);
        for (int i = 0; i < TargetBarrels; i++) SpawnBarrel(initial: true);
        LookAround();
    }

    public void Step(in Intents intents)
    {
        float t = WaveTime;
        if (intents.ViewDirection.LengthSquared() > 1e-6f) _view = Vector2.Normalize(intents.ViewDirection);
        _lookY = Math.Clamp(intents.LookY, -0.999f, 0.999f);
        var weather = Weather.Now;
        Weather.Step(Dt, _rng);
        if (Weather.Now != weather) { Wind.Swing(_rng); Events.Enqueue(new(GameEventKind.WindTurns)); }
        Wind.Step(Dt, Weather.Look.Wind);
        Waves.Amplitude = Weather.Look.Amplitude;
        if (!Free)
        {
            Survival.Thirst = MathF.Max(0, Survival.Thirst - Survival.ThirstPerSecond * Survival.Appetite * Dt);
            Survival.Hunger = MathF.Max(0, Survival.Hunger - Survival.HungerPerSecond * Survival.Appetite * Dt);
        }
        Survival.PerkLeft = MathF.Max(0, Survival.PerkLeft - Dt);
        if (Survival.PerkLeft <= 0) Survival.Perk = Perk.None;

        Raft.Trailing = Player.Swimming;
        StepShore();
        Raft.Step(Dt, t, Waves, Wind);
        foreach (var w in Wrecks.Near(Raft.Position.X, Raft.Position.Z, 60)) if (w.Mast is { } mast) Raft.PushOff(mast);
        Strays.Float(Waves, t);
        foreach (var s in Strays.Close) Raft.Rub(s);
        StepDebris(t);
        Hook.Step(Dt, intents.Reel);
        StepStations();
        Player.Step(Dt, Steer(intents));
        Shark.Step(Dt);
        Fauna.Step(Dt, _rng, Player.OnRaft);
        LandLife.Step(Dt, _rng);
        Herd.Step(Dt, _rng);
        StepWork(intents.Work);
        Island.Burning = MathF.Max(0, Island.Burning - Dt);
        Fishing.Step(Dt);
        Archery.Step(Dt);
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
        Version = SaveData.CurrentVersion, Mode = Mode, Rng = _rng.State, Time = Time, StartHour = _startHour, NextId = _nextId,
        StingIn = _stingIn, Fainted = Fainted, Thirst = Survival.Thirst, Hunger = Survival.Hunger,
        Health = Survival.Health, Breath = Survival.Breath, Perk = Survival.Perk, PerkLeft = Survival.PerkLeft, Studied = [.. _studied.Order()], StrikeCooldown = StrikeCooldown,
        Player = Player.Save(), Shark = Shark.Save(),
        Weather = new(Weather.Now, Weather.Next, Weather.Left, Weather.Look),
        Animals = [.. Fauna.Animals.Select(a => new SaveData.AnimalData(a.Id, a.Kind, a.State, a.Position, a.Velocity, a.Angle, a.Timer, a.Crate, a.Perch, a.Fed, a.Goal, a.Whale, a.Wounds))],
        Bag = Inventory.Save(), Worn = Worn.Save(), Hand = Inventory.Hand,
        Island = new(Island.Id, new(Island.Taken), Island.Page, _beached, _clear, Raft.ShoreWay, Island.Burning),
        Sea = new(Sea.Home.Centre, Sea.Home.Turn, Sea.Home.Seed, Sea.Home.Kind, [.. _sighted], [.. _visited], [.. _emptied], [.. _dug.Select(d => new SaveData.DugData(d.Key, d.Value))], Course),
        Goals = [.. Goals.Done.Order()],
        WindAngle = Wind.Angle, WindTarget = Wind.Target, ReefSalt = _reefSalt, ReefTaken = [.. Reef.Taken.Select(t => new SaveData.TakenData(t.Key, t.Value.X, t.Value.Y))], Gathered = Reef.Gathered,
        Raft = Raft.Save(), Herd = Herd.Save(), Strays = Strays.Save(),
        Hook = Hook.Save(),
        Debris = [.. Debris.Select(d => new SaveData.DebrisData(d.Id, d.Kind, d.Position, d.Velocity, d.Yaw, d.YawRate, d.Hooked, d.Depth, d.Rise, d.Content, d.Shark))],
    };

    public World(SaveData s)
    {
        _rng = new Rng(s.Rng);
        Mode = s.Mode;
        _startHour = s.StartHour;
        _nextId = s.NextId;
        _stingIn = s.StingIn;
        Time = s.Time;
        Fainted = s.Fainted;
        (Fauna, Player, Shark, Fishing, Inventory) = (new Fauna(this), new PlayerBody(this), new Shark(this), new Fishing(this), Bag(() => Wears(Item.Backpack)));
        (Hook, Archery, Herd) = (new Hook(this), new Archery(this), new Herd(this));
        Goals = new Goals(this);
        (Weather.Now, Weather.Next, Weather.Left, Weather.Look) = (s.Weather.Now, s.Weather.Next, s.Weather.Left, s.Weather.Look);
        Waves.Amplitude = Weather.Look.Amplitude;
        Fauna.Animals.AddRange(s.Animals.Select(a => new Animal
        {
            Id = a.Id, Kind = a.Kind, State = a.State, Position = a.Position, Velocity = a.Velocity, Angle = a.Angle,
            Timer = a.Timer, Crate = a.Crate, Perch = a.Perch, Fed = a.Fed, Goal = a.Goal, Whale = a.Whale, Wounds = a.Wounds,
        }));
        Player.Load(s.Player);
        Shark.Load(s.Shark);
        StrikeCooldown = s.StrikeCooldown;
        _studied.UnionWith(s.Studied);
        (Wind.Angle, Wind.Target, Wind.Strength) = (s.WindAngle, s.WindTarget, s.Weather.Look.Wind);
        _reefSalt = s.ReefSalt;
        (Reef, Wrecks) = (new Reef(s.ReefSalt), new Wrecks(s.ReefSalt));
        Crags = new Crags(Wrecks);
        Strays = new Strays(s.ReefSalt);
        LandLife = new LandLife(this);
        SetSea(new Archipelago(s.ReefSalt, new Landfall(Archipelago.HomeId, s.Sea.Home, s.Sea.Turn, s.Sea.Seed, s.Sea.Kind)));
        _sighted.AddRange(s.Sea.Sighted);
        _visited.AddRange(s.Sea.Visited);
        _emptied.AddRange(s.Sea.Emptied);
        Course = s.Sea.Course;
        Island = (Sea.Find(s.Island.Id) ?? Sea.Home).Isle;
        Island.Load(s.Island.Taken, s.Island.Page, s.Island.Burning);
        // After what is remembered of the island at hand, so that saving again gives the same file.
        foreach (long id in _emptied) Sea.Find(id)?.Isle.Empty();
        foreach (var (id, which) in s.Sea.Dug) { _dug[id] = which; if (Sea.Find(id) is { } l) l.Isle.Unearthed = which; }
        (_beached, _clear, Raft.ShoreWay) = (s.Island.Beached, s.Island.Clear, s.Island.Way);
        Reef.Load(s.ReefTaken, s.Gathered);
        (Survival.Thirst, Survival.Hunger, Survival.Health, Survival.Breath, Survival.Perk, Survival.PerkLeft) = (s.Thirst, s.Hunger, s.Health, s.Breath, s.Perk, s.PerkLeft);
        Inventory.Load(s.Bag);
        Worn.Load(s.Worn);
        Inventory.Hand = s.Hand;
        Raft.Load(s.Raft);
        Herd.Load(s.Herd);
        Hook.Load(s.Hook);
        Debris.AddRange(s.Debris.Select(d => new Debris
        {
            Id = d.Id, Kind = d.Kind, Position = d.Position, Velocity = d.Velocity, Yaw = d.Yaw, YawRate = d.YawRate, Hooked = d.Hooked, Depth = d.Depth, Rise = d.Rise, Content = d.Content, Shark = d.Shark,
        }));
        Goals.Load(s.Goals);
        Strays.Load(s.Strays);
        LookAround();
        if (s.Player.Visiting) Player.Guest = Strays.Close.MinBy(o => Vector2.Distance(o.Centre, Flat(Player.Head)));
        Player.Swimming |= s.Player.Visiting && Player.Guest == null;
    }

    // --- Island -----------------------------------------------------------------------------

    /// <summary>Where the compass says there is land. None without a compass, or while standing on it.</summary>
    public Vector2? LandAt => HasTool(Recipe.Compass) && !Player.Ashore ? Island.Centre : null;

    static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
    Vector2 Here => Flat(Player.Carried ? Raft.Position : Player.Head);

    /// <summary>The solid ground, sea floor or island.</summary>
    public float GroundAt(float x, float z) => Sea.GroundAt(x, z);

    /// <summary>An island shows on the horizon from here, and grows back what was taken from there.</summary>
    public const float SightedAt = 420f, RenewedAt = 200f;
    const float HullDraught = 0.5f;

    internal void SetSea(Archipelago sea)
    {
        Sea = sea;
        (Wrecks.Sea, Reef.Sea) = (sea, sea);
        Strays.Chart(sea, Wrecks);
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
        Reef.Renew(Player.Head is var head && Player.Carried ? Raft.Position : head);
        Strays.Look(at);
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

    void LookAround() { Strays.Look(Here); Strays.Float(Waves, WaveTime); }

    /// <summary>The raft and the beach: it runs aground, waits for whoever went ashore, then slides free along the shore.</summary>
    void StepShore()
    {
        var at = new Vector2(Raft.Position.X, Raft.Position.Z);
        float far = Vector2.Distance(at, Island.Centre);
        (Raft.Shore, Raft.Held, Raft.Tide) = (null, Player.Ashore || Player.Guest != null, null);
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
                Raft.Throttle = 0;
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
            if (d.Depth == 0 && !d.Hooked && Vector2.Distance(new(d.Position.X, d.Position.Z), raft) < Raft.Radius + 1.5f)
            {
                if (Netted(d)) { Debris.RemoveAt(i); continue; }
                Fend(d);
            }
            if (!d.Hooked && Sea.HeightAt(d.Position.X, d.Position.Z) is var sand && sand > -0.3f)
            {
                // Washed ashore.
                (d.Velocity, d.YawRate) = (Vector2.Zero, 0);
                d.Position = d.Position with { Y = MathF.Max(sand + 0.04f, Waves.HeightAt(d.Position.X, d.Position.Z, t) - DebrisInfo.Draft(d.Kind)) };
                if (Vector2.Distance(new(d.Position.X, d.Position.Z), raft) > 220) Debris.RemoveAt(i);
                continue;
            }
            float x = d.Position.X + d.Velocity.X * Dt, z = d.Position.Z + d.Velocity.Y * Dt;
            if (d is { Depth: 0, Hooked: false }) (x, z) = Round(x, z);
            d.Position = new Vector3(x, Waves.HeightAt(x, z, t) * (d.Depth > 0 ? 0.4f : 1) - DebrisInfo.Draft(d.Kind) - d.Depth - d.Rise, z);
            d.Rise = MathF.Max(0, d.Rise - 0.9f * Dt);
            if (d.Depth > 0) d.Position = d.Position with { Y = MathF.Max(d.Position.Y, GroundAt(x, z) + 0.6f) };
            // What the raft has left behind makes room for new things ahead.
            var off = new Vector2(x, z) - raft;
            if (!d.Hooked && (off.Length() > (d.Depth > 0 ? 100f : 220f) || Vector2.Dot(off, coming) < -behind)) Debris.RemoveAt(i);
        }
    }

    /// <summary>What drifts against an abandoned raft gathers there, or goes round it.</summary>
    (float x, float z) Round(float x, float z)
    {
        foreach (var s in Strays.Close)
        {
            if (Vector2.Distance(new(x, z), s.Centre) > s.Radius + 1) continue;
            var l = s.ToLocal(new(x, s.Position.Y, z));
            var (d, away) = s.From(new(l.X, l.Z));
            if (d > 0.4f) continue;
            var w = Vector3.Transform(new Vector3(away.X, 0, away.Y), s.Rotation) * MathF.Min(0.41f - d, 1.5f * Dt);
            (x, z) = (x + w.X, z + w.Z);
        }
        return (x, z);
    }

    /// <summary>A net keeps whatever drifts into it, until it is full.</summary>
    bool Netted(Debris d)
    {
        if (d.Content != null) return false;
        var l = Raft.WorldToLocal(d.Position);
        foreach (var (square, tile) in Raft.Tiles)
        {
            if (!tile.HasRoom || square.From(new(l.X, l.Z)).distance > 0.1f) continue;
            tile.Caught.Add(d.Kind);
            Events.Enqueue(new(tile.HasRoom ? GameEventKind.NetCaught : GameEventKind.NetFull));
            return true;
        }
        return false;
    }

    /// <summary>Takes out what the bag has room for.</summary>
    void Empty(Tile net)
    {
        while (net.Caught.Count > 0)
        {
            var thing = net.Caught[^1];
            if (Loose(thing) is var (item, n) ? Inventory.RoomFor(item) < n : Inventory.RoomFor(Item.Scrap) == 0) { Events.Enqueue(new(GameEventKind.BagFull)); return; }
            net.Caught.RemoveAt(net.Caught.Count - 1);
            foreach (var p in Loot(thing)) Give(p.Item, p.Count);
        }
    }

    /// <summary>What meets the raft bumps against it and slides along its side: time to pick it up by hand.</summary>
    void Fend(Debris d)
    {
        var l = Raft.WorldToLocal(d.Position);
        var p = new Vector2(l.X, l.Z);
        var square = Raft.Tiles.Where(t => !t.Value.HasRoom).MinBy(t => Vector2.DistanceSquared(t.Key.ToLocal(), p)).Key;
        var (distance, away) = square.From(p);
        // Caught under the deck: out by the nearest open side.
        if (distance == 0 && square.Neighbors().Where(n => !Raft.Tiles.ContainsKey(n)).ToList() is { Count: > 0 } open)
            away = Vector2.Normalize(open.MinBy(n => Vector2.DistanceSquared(n.ToLocal(), p)).ToLocal() - square.ToLocal());
        float room = 0.4f;
        if (d.Shark is { } kind)
        {
            // A long body comes to lie along the side.
            room = 0.15f + 0.5f * SharkTraits.Of(kind).Size;
            var outward = Vector3.TransformNormal(new(away.X, 0, away.Y), Matrix4x4.CreateFromQuaternion(Raft.Rotation));
            // Caught in the ropes until the next shark comes by.
            if (distance < room + 0.5f && Shark.State == SharkState.Dead) d.Velocity = Raft.Velocity;
            if (distance < room + 0.8f) d.Yaw += Math.Clamp(MathF.IEEERemainder(MathF.Atan2(outward.X, outward.Z) + MathF.PI / 2 - d.Yaw, MathF.PI), -1.6f * Dt, 1.6f * Dt);
        }
        float gap = room - distance;
        if (gap <= 0) return;
        l += new Vector3(away.X, 0, away.Y) * MathF.Min(gap, 3 * Dt);
        var w = Raft.LocalToWorld(l);
        d.Position = new Vector3(w.X, d.Position.Y, w.Z);
        if (d.Shark != null) return;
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

    /// <summary>Takes what floats there. What finds no room in the bag stays in the water.</summary>
    internal bool Collect(Debris d)
    {
        var all = d.Content ?? Loot(d.Kind);
        var rest = all.Select(p => p with { Count = Stow(p) }).Where(p => !p.Empty).ToList();
        d.Hooked = false;
        if (rest.Count == 0) { Debris.Remove(d); return true; }
        Events.Enqueue(new(GameEventKind.BagFull));
        bool some = !rest.SequenceEqual(all);
        if (Loose(d.Kind) != null && !some) return false;
        if (d.Depth > 0) (d.Depth, d.Rise) = (0, d.Depth);
        (d.Kind, d.Content) = (DebrisKind.Bundle, rest);
        return some;
    }

    /// <summary>What a thing without a lid gives.</summary>
    static (Item item, int n)? Loose(DebrisKind thing) => thing switch
    {
        DebrisKind.Plank => (Item.Plank, 2), DebrisKind.Plastic => (Item.Plastic, 2), DebrisKind.Leaf => (Item.Leaf, 2), _ => null,
    };

    bool Lucky => Survival.Perk == Perk.Lucky;

    /// <summary>What a floating thing gives. Barrels are opened.</summary>
    List<Pile> Loot(DebrisKind thing)
    {
        if (Loose(thing) is var (one, many)) return [new(one, many)];
        bool sunk = thing == DebrisKind.SunkBarrel;
        Events.Enqueue(new(sunk ? GameEventKind.BarrelOpened : GameEventKind.CrateOpened));
        Item[] loot = sunk ? [Item.Scrap, Item.Scrap, Item.Scrap, Item.MetalOre, Item.CopperOre, Item.Glass, Item.Water]
            : [Item.Scrap, Item.Scrap, Item.Plank, Item.Plastic, Item.Leaf, Item.Potato, Item.Beet, Item.Water];
        int n = _rng.Int(4, 7) + (Lucky ? 3 : 0);
        var found = Enumerable.Range(0, n).Select(i => i == 0 && !sunk ? Item.Potato : loot[_rng.Int(0, loot.Length)]).ToList();
        return [.. found.GroupBy(i => i).Select(g => new Pile(g.Key, g.Count()))];
    }

    // --- The bag ------------------------------------------------------------------------------

    /// <summary>Worn if nothing is there yet, otherwise in the bag. Returns how many found no room.</summary>
    int Stow(Pile p)
    {
        int left = Items.WornAt(p.Item) >= 0 ? Worn.Add(p.Item, p.Count, p.Wear) : p.Count;
        if (left > 0) left = Inventory.Add(p.Item, left, p.Wear);
        if (left < p.Count) Events.Enqueue(new(GameEventKind.Collected, p.Item, p.Count - left));
        return left;
    }

    /// <summary>For the player. What finds no room falls overboard, and can be fished back.</summary>
    internal void Give(Item item, int n)
    {
        int left = Stow(new(item, n));
        if (left == 0) return;
        Spill([new(item, left)]);
        Events.Enqueue(new(GameEventKind.BagFull));
    }

    Vector2 _view = Vector2.UnitX;
    float _lookY;

    /// <summary>Into the water in front of the player, or on the ground ashore.</summary>
    void Spill(IReadOnlyList<Pile> piles)
    {
        var at = Flat(Player.Eyes) + _view * 0.7f;
        if (Player.Aboard)
            for (at = Flat(Player.Eyes); Raft.WorldToLocal(new(at.X, Raft.Position.Y, at.Y)) is var l && Raft.DistanceTo(new(l.X, l.Z)) < 0.6f; at += _view * 0.2f) { }
        SpillAt(at, piles);
    }

    /// <summary>Something new in the water. From below, it rises first.</summary>
    internal void Float(Debris d)
    {
        d.Id = _nextId++;
        d.Rise = MathF.Max(0, Waves.HeightAt(d.Position.X, d.Position.Z, WaveTime) - d.Position.Y - DebrisInfo.Draft(d.Kind));
        Debris.Add(d);
    }

    /// <summary>What falls at the same place goes into the same bundle.</summary>
    void SpillAt(Vector2 at, IReadOnlyList<Pile> piles)
    {
        var bundle = Debris.Find(d => d is { Kind: DebrisKind.Bundle, Hooked: false } && Vector2.Distance(Flat(d.Position), at) < 1.2f);
        if (bundle == null)
        {
            float y = MathF.Max(GroundAt(at.X, at.Y), Waves.HeightAt(at.X, at.Y, WaveTime));
            Debris.Add(bundle = new() { Id = _nextId++, Kind = DebrisKind.Bundle, Position = new(at.X, y, at.Y), Velocity = Raft.Velocity * 0.75f, Content = [] });
        }
        bundle.Content!.AddRange(piles);
    }

    /// <summary>Throws away some of a square of the bag, of what is worn, or of an open chest.</summary>
    public bool Discard(Inventory from, int square, int n)
    {
        var p = from.TakeAt(square, n);
        if (p.Empty) return false;
        Spill([p]);
        Events.Enqueue(new(GameEventKind.Thrown));
        return true;
    }

    internal void WearOut(Item tool)
    {
        if (!Free && Inventory.WearOut(tool)) Events.Enqueue(new(GameEventKind.ToolBroke, tool));
    }

    /// <summary>The shark has eaten through: a square goes, with whatever stood on it.</summary>
    internal void Lose(Square square)
    {
        Raft.Remove(new Spot(Piece.Foundation, square));
        foreach (var f in Raft.TakeStranded())
            if (f.Store is { IsEmpty: false } store) SpillAt(Flat(Raft.LocalToWorld(f.At with { Y = 0 })), [.. store.Save().OfType<Pile>()]);
        Events.Enqueue(new(GameEventKind.TileLost));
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

    /// <summary>The same, as near as possible to the middle of a square.</summary>
    public bool Craft(Recipe r, Cell where, float turn = 0) => Craft(r, Recipes.Places(r) is var s and not Station.None ? Raft.Settle(s, Raft.Middle(where), turn) : null, turn);

    /// <summary>Makes it. What stands on the raft goes there (raft-local), or on the first free place found.</summary>
    public bool Craft(Recipe r, Vector3? where = null, float turn = 0)
    {
        if (!Knows(r)) return false;
        if (Recipes.Page(r) == Craftbook.Cooking) return Cook(r);
        if (Recipes.Places(r) is var station and not Station.None)
        {
            if ((where ?? Raft.Room(station)) is not { } at || !Raft.CanStand(station, at, turn))
            {
                Events.Enqueue(new(GameEventKind.NoSpot));
                return false;
            }
            if (!Pay(Recipes.Cost(r))) return false;
            Raft.Fixtures.Add(new Fixture(station, at, station == Station.Sail ? Raft.SailTurnFor(Wind.Direction) : turn));
        }
        else
        {
            var (item, n) = Recipes.Makes(r)!.Value;
            // Room once the price is paid.
            var after = Inventory.Copy();
            if ((Free || after.TryTake(Recipes.Cost(r))) && (Items.WornAt(item) < 0 || Worn[item] > 0) && after.Add(item, n) > 0) { Events.Enqueue(new(GameEventKind.BagFull)); return false; }
            if (!Pay(Recipes.Cost(r))) return false;
            if (Items.WornAt(item) < 0 || Worn.Add(item) > 0) Inventory.Add(item, n);
        }
        Events.Enqueue(new(GameEventKind.Crafted));
        return true;
    }

    /// <summary>The pot at hand with nothing in it.</summary>
    public Fixture? FreePot => Player.Aboard ? Raft.All(Station.Pot).Where(f => f.Jobs[0].What == null && Vector3.Distance(f.At, Player.Feet) < 2.6f).MinBy(f => Vector3.Distance(f.At, Player.Feet)) : null;

    /// <summary>A dish simmers for a while before it can be taken out.</summary>
    bool Cook(Recipe dish)
    {
        if (FreePot is not { } pot) { Events.Enqueue(new(GameEventKind.NoPot)); return false; }
        var cost = Recipes.Cost(dish);
        if (!Pay(cost)) return false;
        if (!Free) foreach (var (item, n) in cost) if (item == Item.Water) Give(Item.Bottle, n);
        pot.Jobs[0].Start(Recipes.Makes(dish)!.Value.item, Seconds(Station.Pot));
        Events.Enqueue(new(GameEventKind.CookStarted));
        return true;
    }

    /// <summary>At the desk: one unit is taken apart to understand it.</summary>
    public bool Study(Item i)
    {
        if (!DeskNear || _studied.Contains(i) || !Recipes.Studies.Contains(i) || !Inventory.TryTake([(i, 1)])) return false;
        Understand(i);
        return true;
    }

    void Understand(Item i)
    {
        var before = Enum.GetValues<Recipe>().Where(Knows).ToHashSet();
        _studied.Add(i);
        Events.Enqueue(new(GameEventKind.Studied, i));
        foreach (var r in Enum.GetValues<Recipe>().Where(r => Knows(r) && !before.Contains(r))) Events.Enqueue(new(GameEventKind.Learned, Recipe: r));
    }

    public bool DeskNear => Player.Aboard && Raft.All(Station.Desk).Any(f => Vector3.Distance(f.At, Player.Feet) < 2.2f);

    /// <summary>Everything the desk can teach, for tests and staged scenes.</summary>
    public void LearnAll() => _studied.UnionWith(Recipes.Studies);

    /// <summary>For captures: a bundle on the water, so far in front.</summary>
    public void StageBundle(float away) => SpillAt(Flat(Player.Eyes) + _view * away, [new(Item.Rope, 3)]);

    /// <summary>For tests and staged scenes: as much as one wants of everything that is not a tool.</summary>
    public void StageRiches(int n) => Inventory.Stage(n);

    bool Pay(IReadOnlyList<(Item item, int n)> cost)
    {
        if (Free || Inventory.TryTake(cost)) return true;
        Events.Enqueue(new(GameEventKind.CannotAfford));
        return false;
    }

    /// <summary>Takes a piece apart. Half the materials come back, fallen pieces included, and all of what stood on them.</summary>
    public bool Dismantle(Spot s)
    {
        if (!Raft.CanRemove(s)) { Events.Enqueue(new(GameEventKind.NoSpot)); return false; }
        if (s.Piece == Piece.Net) Empty(Raft.Tiles[s.Square]);
        foreach (var piece in Raft.Remove(s).Append(s)) Refund(Recipes.Cost(piece.Piece));
        TakeBack(Raft.TakeStranded());
        Events.Enqueue(new(GameEventKind.Removed));
        return true;
    }

    /// <summary>Takes away a machine or a piece of furniture. It gives back all it cost: moving house is free.</summary>
    public bool Dismantle(Fixture f)
    {
        if (f.Store is { IsEmpty: false }) { Events.Enqueue(new(GameEventKind.NotEmpty)); return false; }
        if (!Raft.Fixtures.Remove(f)) return false;
        TakeBack([f, .. Raft.TakeStranded()]);
        Events.Enqueue(new(GameEventKind.Removed));
        return true;
    }

    void TakeBack(List<Fixture> gone)
    {
        foreach (var f in gone)
        {
            if (f.Store is { } store) foreach (var p in store.Save().OfType<Pile>()) Give(p.Item, p.Count);
            if (!Free) foreach (var (item, n) in Recipes.Cost(Recipes.Of(f.Station))) Give(item, n);
            if (!Free && (int)(f.Fuel / Fixture.PlankSeconds) is var logs and > 0) Give(Item.Plank, logs);
        }
    }

    void Refund(IReadOnlyList<(Item item, int n)> cost)
    {
        foreach (var (item, n) in cost)
        {
            if (n < 2 || Free) continue;
            Give(item, n / 2);
        }
    }

    public static float Seconds(Station s) => s switch { Station.Grill => 25f, Station.Purifier => 30f, Station.Planter or Station.Plot => 260f, Station.Pasture => 100f, _ => 40f };
    const int Harvest = 3;

    void StepStations()
    {
        // The still boils in the sun and gathers the rain.
        float still = (IsDaylight ? (1 - Weather.Look.Cloud * 0.5f) / 60f : 0) + Weather.Look.Rain / 45f;
        foreach (var tile in Raft.Fixtures)
        {
            foreach (var job in tile.Jobs)
            {
                if (!job.Busy) continue;
                // Rain waters the vegetables.
                job.Left -= Dt * (tile.IsBed ? 1 + Weather.Look.Rain : 1);
                if (job.Left <= 0 && tile.Station != Station.Pasture) Events.Enqueue(new(tile.Station switch { Station.Grill or Station.Pot => GameEventKind.Cooked, Station.Planter or Station.Plot => GameEventKind.Grown, Station.Purifier => GameEventKind.Purified, _ => GameEventKind.MeltDone }));
            }
            if (tile.Station == Station.Engine) Burn(tile);
            if (tile.Station == Station.Pasture && Weather.Look.Rain > 0.3f && !Raft.IsSheltered(tile)) Sow(tile);
            if (tile.Station != Station.SolarStill || tile.StillWater >= 3f) continue;
            bool wasReady = tile.StillWater >= 1f;
            tile.StillWater = MathF.Min(3f, tile.StillWater + Dt * still);
            if (!wasReady && tile.StillWater >= 1f) Events.Enqueue(new(GameEventKind.StillReady));
        }
    }

    /// <summary>What the station would take next: what is in the hand, or else the first of its list.</summary>
    public Item? NextFor(Station s) => Inventory.InHand is { Empty: false } held && Recipes.Turns(s).ContainsKey(held.Item) ? held.Item : Recipes.Turns(s).Keys.Where(i => Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    /// <summary>What it takes besides: wood for a fire, water for a plant.</summary>
    public static Item Feeds(Station s) => s is Station.Planter or Station.Plot ? Item.Water : Item.Plank;

    bool UseSlow(Fixture tile)
    {
        // What is ready comes out first, all of it. Then the free places are filled, one at a time.
        if (tile.Jobs.Any(j => j.Done))
        {
            foreach (var job in tile.Jobs.Where(j => j.Done))
            {
                Give(tile.Station == Station.Pot ? job.What!.Value : Recipes.Turns(tile.Station)[job.What!.Value], tile.IsBed ? Harvest : 1);
                job.What = null;
            }
            return true;
        }
        if (tile.Jobs.FirstOrDefault(j => j.What == null) is not { } free) return false;
        if (tile.Station == Station.Pot) { Events.Enqueue(new(GameEventKind.PotOpened)); return true; }
        if (NextFor(tile.Station) is not { } raw) { Events.Enqueue(new(GameEventKind.CannotAfford)); return false; }
        if (!Pay([(raw, 1), (Feeds(tile.Station), 1)])) return false;
        free.Start(raw, Seconds(tile.Station));
        if (Feeds(tile.Station) == Item.Water) Give(Item.Bottle, 1);
        Events.Enqueue(new(tile.Station switch { Station.Grill or Station.Purifier => GameEventKind.CookStarted, Station.Planter or Station.Plot => GameEventKind.Planted, _ => GameEventKind.MeltStarted }));
        return true;
    }

    /// <summary>Wet earth: grass comes up wherever it was bare.</summary>
    static bool Sow(Fixture tray)
    {
        bool any = false;
        foreach (var patch in tray.Jobs) if (patch.What == null) { patch.Start(Item.Leaf, Seconds(Station.Pasture)); any = true; }
        return any;
    }

    /// <summary>One bottle of fresh water does for the whole tray.</summary>
    bool WaterGrass(Fixture tray)
    {
        if (tray.Jobs.All(j => j.What != null)) { Events.Enqueue(new(GameEventKind.GrassFull)); return false; }
        if (!Pay([(Item.Water, 1)])) return false;
        if (!Free) Give(Item.Bottle, 1);
        Sow(tray);
        Events.Enqueue(new(GameEventKind.Watered));
        return true;
    }

    // --- At the wheel -------------------------------------------------------------------------

    /// <summary>The wheel the player holds. The feet stay put: forward and back set the speed, left and right turn the raft.</summary>
    public Fixture? Wheel { get; private set; }
    int _lever;

    public bool LetGo()
    {
        if (Wheel == null) return false;
        Wheel = null;
        Events.Enqueue(new(GameEventKind.HelmLeft));
        return true;
    }

    /// <summary>Turns the wheel, and returns what is left for the feet.</summary>
    Intents Steer(in Intents i)
    {
        if (Wheel is { } held && (!Player.Carried || i.Up || !Raft.Fixtures.Contains(held) || held.Slab.Distance(Player.OnRaft) > 1.6f)) { LetGo(); return i with { Up = false }; }
        float hand = Wheel == null ? 0 : Math.Clamp(i.Move.X, -1, 1);
        Raft.Rudder += Math.Clamp(hand - Raft.Rudder, -2.2f * Dt, 2.2f * Dt);
        if (Wheel is not { } wheel) return i;
        // Sails that are set come round to the bow: the raft goes where it points.
        foreach (var sail in Raft.All(Station.Sail)) if (sail.Open) sail.Turn += Math.Clamp(MathF.IEEERemainder(wheel.Turn - sail.Turn, MathF.Tau), -0.9f * Dt, 0.9f * Dt);
        int lever = i.Move.Y > 0.3f ? 1 : i.Move.Y < -0.3f ? -1 : 0;
        if (lever != 0 && lever != _lever) Lever(lever);
        _lever = lever;
        return i with { Move = default };
    }

    /// <summary>One notch of the engine lever. Without an engine, the sails go up or down.</summary>
    void Lever(int way)
    {
        _beached = 0; // pushed off
        if (!Raft.All(Station.Engine).Any())
        {
            bool any = false;
            foreach (var sail in Raft.All(Station.Sail)) if (sail.Open != way > 0) (sail.Open, any) = (way > 0, true);
            if (any) Events.Enqueue(new(way > 0 ? GameEventKind.SailSet : GameEventKind.SailFurled));
            return;
        }
        int notch = Math.Clamp(Raft.Throttle + way, -1, 2);
        if (notch == Raft.Throttle) return;
        Raft.Throttle = notch;
        Events.Enqueue(new(notch != 0 && Raft.Lit == 0 && !Free ? GameEventKind.SteamOut : GameEventKind.Throttled, Count: notch));
    }

    /// <summary>Up to five planks at a time into the firebox.</summary>
    bool Stoke(Fixture engine)
    {
        int room = (int)(Fixture.FireboxRoom - engine.Fuel / Fixture.PlankSeconds + 0.001f), n = Math.Min(Math.Min(room, 5), Free ? 5 : Math.Max(1, Inventory[Item.Plank]));
        if (room <= 0) { Events.Enqueue(new(GameEventKind.FireboxFull)); return false; }
        if (!Pay([(Item.Plank, n)])) return false;
        engine.Fuel += n * Fixture.PlankSeconds;
        Events.Enqueue(new(GameEventKind.Stoked, Item.Plank, n));
        return true;
    }

    void Burn(Fixture engine)
    {
        if (Free) engine.Fuel = MathF.Max(engine.Fuel, 60);
        if (engine.Fuel <= 0 || !Raft.Steaming) return;
        engine.Fuel = MathF.Max(0, engine.Fuel - Dt * (Raft.Throttle == 2 ? 1 : 0.6f));
        if (engine.Fuel <= 0) Events.Enqueue(new(GameEventKind.SteamOut));
    }

    /// <summary>Every sail follows the view while the turn key is held, from anywhere on board.</summary>
    public bool TurnSail(Vector2 view)
    {
        if (!Player.Aboard || view.LengthSquared() < 1e-6f) return false;
        bool any = false;
        foreach (var sail in Raft.All(Station.Sail)) (sail.Turn, any) = (Raft.SailTurnFor(view), true);
        return any;
    }

    /// <summary>A stroke toward where the player looks.</summary>
    public bool Paddle(Vector2 view)
    {
        if (!HasPaddle || !Player.Aboard || HandsFull || StrikeCooldown > 0 || view.LengthSquared() < 1e-6f) return false;
        StrikeCooldown = 0.9f;
        _beached = 0; // pushed off
        Raft.Paddle(Vector2.Normalize(view));
        Events.Enqueue(new(GameEventKind.Paddled));
        return true;
    }

    // --- What the player can use from where they stand -----------------------------------------

    static readonly HashSet<Station> Usable = [Station.Purifier, Station.SolarStill, Station.Sail, Station.Anchor, Station.Helm, Station.Engine, Station.Smelter, Station.Desk, Station.Grill, Station.Planter, Station.Plot, Station.Pot, Station.Hammock, Station.Bed, Station.Crate, Station.Chest, Station.Trunk, Station.Pasture];

    /// <summary>Closest usable thing: a gull on deck, a station, something on the bottom or something floating.</summary>
    public Reach InReach()
    {
        if (HandsFull) return default;
        if (Player.Ashore) return OnLand();
        if (Player.Guest is { } host) return OnStray(host);
        if (!Player.Swimming)
        {
            var (eyes, look) = Gaze;
            if (Herd.Seen(eyes, look) is var (kept, far) && !(Raft.Seen(eyes, look, Herd.Reach) is var (_, before) && before < far)) return new(Kept: kept);
            var gull = Fauna.Animals.Where(a => a is { Kind: AnimalKind.Gull, State: AnimalState.OnRaft, Tame: false })
                .FirstOrDefault(a => Vector3.Distance(a.Perch, Player.Feet) < 1.9f);
            // The closer of the two: a bird across the deck must not take the key from the sail at hand.
            var near = AtHand();
            if (gull != null && GullFood != null && (near == null || Vector3.Distance(gull.Perch, Player.Feet) < MathF.Max(0.3f, near.Slab.Distance(Player.OnRaft)))) return new(Gull: gull);
            if (near != null) return new(Fixture: near);
            // A net is emptied from the deck beside it.
            var net = Raft.Tiles.Where(t => t.Value.Caught.Count > 0 && Player.Feet.Y < 1).Select(t => (at: t.Key, dist: t.Key.From(Player.OnRaft).distance)).Where(t => t.dist < 1.2f).OrderBy(t => t.dist).Take(1).ToList();
            if (net.Count > 0) return new(Net: net[0].at);
        }
        // From the deck, reach from the waist; in the water, from the head.
        var from = Player.Eyes - (Player.Swimming ? Vector3.Zero : Vector3.UnitY * 1.2f);
        if (Player.Swimming && NearestCache(from) is { } cache) return new(Cache: cache);
        if (Player.Swimming && Reef.Nearest(from, GrabReach) is { } node) return new(Node: node);
        return new(Debris: Debris.Where(d => !d.Hooked).Select(d => (d, dist: Vector3.Distance(d.Position, from)))
            .Where(x => x.dist < (Player.Swimming ? GrabReach : ScoopReach)).OrderBy(x => x.dist).FirstOrDefault().d);
    }

    /// <summary>From where and which way someone on board looks, in the frame of the raft.</summary>
    (Vector3 eyes, Vector3 look) Gaze
    {
        get
        {
            float level = MathF.Sqrt(1 - _lookY * _lookY);
            return (Player.Feet + Vector3.UnitY * PlayerBody.EyeHeight, Vector3.Transform(new Vector3(_view.X * level, _lookY, _view.Y * level), Quaternion.Inverse(Raft.Rotation)));
        }
    }

    /// <summary>The thing on board that the eyes meet, if it is of use; otherwise the nearest one, roughly in front.</summary>
    Fixture? AtHand()
    {
        var (eyes, look) = Gaze;
        if (Raft.Seen(eyes, look, 2.7f) is var (seen, _) && Usable.Contains(seen.Station)) return seen;
        var way = Vector2.Normalize(new Vector2(look.X, look.Z));
        Fixture? best = null;
        float least = 1.2f;
        foreach (var f in Raft.Fixtures)
        {
            if (!Usable.Contains(f.Station) || MathF.Abs(f.At.Y - Player.Feet.Y) > 1.3f) continue;
            var to = f.Slab.At - Player.OnRaft;
            float d = MathF.Max(0, f.Slab.Distance(Player.OnRaft)), side = to.Length() < 0.2f ? 1 : Vector2.Dot(to / to.Length(), way);
            if (d > 0.3f && side < 0.35f) continue;
            float cost = d + (1 - side) * 0.35f;
            if (cost < least) (best, least) = (f, cost);
        }
        return best;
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
            if (LandLife.WillEat(a)) Try(a.Position, LandLife.FeedReach, () => new(Beast: a));
            else if (Herd.Lets(a)) Try(a.Position, 2, () => new(Beast: a));
            else if (a is { Kind: AnimalKind.Boar, State: AnimalState.Dead }) Try(a.Position, LandLife.CarveReach, () => new(Beast: a));
            else if (a.Kind == AnimalKind.Crab && a.State != AnimalState.Away) Try(a.Position, LandLife.GrabReach, () => new(Beast: a));
        foreach (var d in Debris) if (!d.Hooked) Try(d.Position, GrabReach, () => new(Debris: d));
        if (best.what == default && NearestCache(at + Vector3.UnitY * 0.8f) is { } cache) return new(Cache: cache);
        return best.what;
    }

    /// <summary>Its chests and its logbook, the one the eyes turn to first; or something floating beside it.</summary>
    Reach OnStray(Stray s)
    {
        var at = new Vector2(Player.Feet.X, Player.Feet.Z);
        float level = MathF.Sqrt(1 - _lookY * _lookY);
        var look = Vector3.Transform(new Vector3(_view.X * level, _lookY, _view.Y * level), Quaternion.Inverse(s.Rotation));
        (int i, float cost) best = (-1, 9);
        for (int i = 0; i < s.Hoards.Count; i++)
        {
            var h = s.Hoards[i];
            float d = MathF.Max(0, Vector2.Distance(new(h.At.X, h.At.Z), at) - h.Thick);
            float off = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(h.Middle - Player.Feet - Vector3.UnitY * PlayerBody.EyeHeight), look), -1, 1));
            if (d > 1.3f || off > (d > 0.35f ? 0.75f : 1.3f) || Reef.IsTaken(s.HoardId(i))) continue;
            float cost = d * 0.2f + off;
            if (cost < best.cost) best = (i, cost);
        }
        if (best.i >= 0) return new(Cache: s.HoardId(best.i));
        var from = Player.Eyes - Vector3.UnitY * 1.2f;
        return new(Debris: Debris.Where(d => !d.Hooked && Vector3.Distance(d.Position, from) < ScoopReach).MinBy(d => Vector3.Distance(d.Position, from)));
    }

    /// <summary>The abandoned raft this chest stands on.</summary>
    public (Stray raft, Hoard what)? HoardOf(long cache)
    {
        foreach (var s in Strays.Close)
            for (int i = 0; i < s.Hoards.Count; i++) if (s.HoardId(i) == cache) return (s, s.Hoards[i]);
        return null;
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
        if (HoardOf(id) is var (stray, hoard)) { Plunder(id, stray, hoard); return; }
        Reef.Take(id, Flat(Player.Head));
        Events.Enqueue(new(GameEventKind.CacheOpened));
        Give(Item.Gear, _rng.Unit() < 0.35f ? 2 : 1);
        if (_rng.Unit() < 0.5f) Give(Item.Coin, _rng.Int(1, 4));
        Item[] loot = [Item.Scrap, Item.Scrap, Item.Nail, Item.Rope, Item.Glass, Item.Glass, Item.MetalIngot, Item.CopperIngot, Item.Water];
        int n = _rng.Int(3, 6) + (Lucky ? 3 : 0);
        for (int k = 0; k < n; k++) Give(loot[_rng.Int(0, loot.Length)], _rng.Int(1, 3));
    }

    /// <summary>A chest is emptied. The logbook is read, and its last pages explain something nobody has understood yet.</summary>
    void Plunder(long id, Stray s, Hoard h)
    {
        Reef.Take(id, s.Centre, dry: true);
        Strays.Plunder(s);
        if (h.What != Stash.Logbook)
        {
            Events.Enqueue(new(GameEventKind.StashOpened, Count: (int)h.What));
            foreach (var p in Strays.Loot(s.Kind, h.What, _rng, Lucky)) Give(p.Item, p.Count);
            Goals.Reach(Goal.Plunder);
            return;
        }
        Events.Enqueue(new(GameEventKind.LogRead, Count: (int)s.Kind));
        var left = Recipes.Studies.Where(i => !_studied.Contains(i)).ToList();
        if (left.Count > 0 && !Free) Understand(left[_rng.Int(0, left.Count)]); else Give(Item.Gear, 1);
    }

    // --- In the ground --------------------------------------------------------------------------

    /// <summary>How far the detector hears, and how close to a box the shovel must bite.</summary>
    public const float HearsAt = 15, BitesAt = 1.0f;
    bool InHand(Item i) => !HandsFull && Inventory.InHand is { Empty: false } p && p.Item == i;

    /// <summary>What the detector in hand hears ahead: 0 when there is nothing near, up to 1 right above it.</summary>
    public float Signal
    {
        get
        {
            if (!InHand(Item.Detector) || !Player.Ashore) return 0;
            var coil = Flat(Player.Ground) + _view * 1.1f;
            float d = Island.Hidden.Where(b => !Island.IsOut(b)).Select(b => b.At).Concat(Island.Wild && Island.Digs < Island.DigsNeeded ? [Island.Treasure] : []).Select(p => Vector2.Distance(Flat(p), coil)).DefaultIfEmpty(99).Min();
            return Math.Clamp(1 - (d - 0.6f) / (HearsAt - 0.6f), 0, 1);
        }
    }

    /// <summary>Where the shovel in hand would bite, and the box that lies there, if any.</summary>
    public (Vector3 at, Buried? box)? DigSite
    {
        get
        {
            if (!InHand(Item.Shovel) || !Player.Ashore) return null;
            var p = Flat(Player.Ground) + _view * 0.95f;
            if (Island.HeightAt(p.X, p.Y) is var y && y < 0.12f || Island.HasSpring && Vector2.Distance(p, Flat(Island.Spring)) < Island.SpringRadius) return null;
            foreach (var b in Island.Hidden.OrderBy(b => Vector2.DistanceSquared(Flat(b.At), p)).Take(1))
                if (Vector2.Distance(Flat(b.At), p) < BitesAt) return Island.IsOut(b) ? null : (b.At, b);
            return (new(p.X, y, p.Y), null);
        }
    }

    /// <summary>What the ground gives there: sand by the shore, clay further in.</summary>
    public Item EarthAt(Vector3 at) => Island.Kind == IslandKind.Atoll || Island.Inland(at.X, at.Z) < 8 ? Item.Sand : Item.Clay;
    const int Bucket = 3;
    (Vector2 at, int strokes) _hole;

    /// <summary>A stroke of the shovel in hand: a box comes out little by little, and three strokes in plain ground give something too.</summary>
    public bool Shovel(Vector3 look)
    {
        if (!InHand(Item.Shovel) || StrikeCooldown > 0) return false;
        StrikeCooldown = 0.7f;
        if (DigSite is not var (at, box))
        {
            if (!Blow(look, 1)) { Events.Enqueue(new(GameEventKind.SpearMissed)); return false; }
            WearOut(Item.Shovel);
            return true;
        }
        WearOut(Item.Shovel);
        if (box is { } b)
        {
            Events.Enqueue(new(GameEventKind.Shovelled, EarthAt(at)));
            if (!Island.Dig(b)) return true;
            _dug[Island.Id] = Island.Unearthed;
            foreach (var p in Buried.Loot(b.Kind, _rng, Lucky)) Give(p.Item, p.Count);
            Events.Enqueue(new(GameEventKind.Unearthed, Count: (int)b.Kind));
            Goals.Reach(Goal.Unearth);
            return true;
        }
        if (Island.Wild && Island.Digs < Island.DigsNeeded && Vector2.Distance(Flat(Island.Treasure), Flat(at)) < 1.6f) return Dig();
        _hole = Vector2.Distance(_hole.at, Flat(at)) < 0.8f ? (_hole.at, _hole.strokes + 1) : (Flat(at), 1);
        Events.Enqueue(new(GameEventKind.Shovelled, EarthAt(at)));
        if (_hole.strokes < Bucket) return true;
        _hole = default;
        Give(EarthAt(at), 1);
        return true;
    }

    // --- What takes a moment ------------------------------------------------------------------

    /// <summary>Seconds of work before it gives way: ore, stone, digging, locks. Zero for what is simply picked up.</summary>
    public float WorkFor(Reach r)
    {
        if (r.Cache is { } cache && HoardOf(cache) is var (_, hoard)) return hoard.What switch { Stash.Logbook => 0, Stash.Trunk => 1.6f, _ => 1.0f };
        if (r.Place == IslandPlace.Chest || r.Cache != null) return 1.2f;
        if (r.Place == IslandPlace.Treasure) return Inventory[Item.Shovel] > 0 ? 0.55f : HasPaddle ? 0.9f : 0;
        if (r.Debris is { Kind: DebrisKind.SunkBarrel }) return 0.8f;
        if (r.Debris is { Kind: DebrisKind.Carcass } || r.Beast is { State: AnimalState.Dead }) return 2.2f;
        if (r.Kept is { } kept) return kept.Milky ? 1.5f : 0.8f;
        if (r.Beast is { } beast && Herd.Lets(beast) && !LandLife.WillEat(beast)) return 0.8f;
        return (r.Node?.Item ?? r.Find?.Item) switch
        {
            Item.MetalOre or Item.CopperOre => 1.8f, Item.Stone => 1.1f, Item.Scrap => 1.0f, Item.Clay => 0.8f, Item.Sand => 0.6f, _ => 0,
        };
    }

    /// <summary>How far the work in hand has come, 0..1. Not saved: letting go starts it over, and so does loading.</summary>
    public float Work { get; private set; }
    Reach _workOn;
    /// <summary>Just milked: the key must come up before she is lifted.</summary>
    Kept? _spent;

    void StepWork(bool held)
    {
        var r = held ? InReach() : default;
        if (!held) _spent = null;
        float need = held && (r.Kept == null || r.Kept != _spent) ? WorkFor(r) : 0;
        if (need <= 0 || r != _workOn) Work = 0;
        _workOn = r;
        if (need <= 0 || (Work += Dt / need * (Survival.Perk == Perk.Strong ? 1.8f : 1)) < 1) return;
        Work = 0;
        _spent = r.Kept;
        Use();
    }

    /// <summary>The use key goes down: acts at once, except on what must be worked on by holding it.</summary>
    public bool Touch() => LetGo() || Herd.SetDown(_view) || !HandsFull && WorkFor(InReach()) <= 0 && Use();

    /// <summary>Where the thing in reach is, for whoever wants to point at it.</summary>
    public Vector3? PlaceOf(Reach r)
    {
        static Vector3 Up(Vector3 p, float h) => p + Vector3.UnitY * h;
        if (r.Gull is { } gull) return Raft.LocalToWorld(Up(gull.Perch, 0.4f));
        if (r.Fixture is { } f) return Raft.LocalToWorld(Up(f.At, Math.Clamp(f.Bulk.High * 0.75f, 0.35f, 1.2f)));
        if (r.Net is { } net) return Raft.LocalToWorld(Up(Raft.Middle(new(net, 0)), -0.1f));
        if (r.Kept is { } kept) return Raft.LocalToWorld(Up(kept.At, kept.Kind == AnimalKind.Goat ? 0.9f : 0.4f));
        if (r.Beast is { } beast) return Up(beast.Position, beast.Kind switch { AnimalKind.Goat => 0.9f, AnimalKind.Hen => 0.4f, AnimalKind.Boar => 0.4f, _ => 0.2f });
        if (r.Node is { } node) return Up(node.Position, 0.15f);
        if (r.Find is { } find) return Up(find.Position, 0.15f);
        if (r.Debris is { } d) return d.Position;
        if (r.Cache is { } id)
        {
            if (HoardOf(id) is var (stray, hoard)) return stray.ToWorld(Up(hoard.At, hoard.What == Stash.Logbook ? 0.08f : 0.5f));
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
        if (r.Kept is { } kept) return Herd.Touch(kept);
        if (r.Beast is { } beast) return beast.Kind switch { AnimalKind.Goat when LandLife.WillEat(beast) => LandLife.Feed(beast), AnimalKind.Goat or AnimalKind.Hen => Herd.Lift(beast), AnimalKind.Boar => LandLife.Carve(beast), _ => LandLife.Catch(beast, _rng) };
        if (r.Place != IslandPlace.None) return UsePlace(r.Place);
        if (r.Find is { } find)
        {
            if (Full(find.Item)) return false;
            Island.Take(find.Id, Time + find.Regrow);
            Give(find.Item, find.Count);
            return true;
        }
        if (r.Fixture is { } fixture) return UseStation(fixture);
        if (r.Net is { } net) { Empty(Raft.Tiles[net]); return true; }
        if (r.Cache is { } cache) { OpenCache(cache); return true; }
        if (r.Node is { } node)
        {
            if (Full(node.Item)) return false;
            Reef.Take(node.Id, Flat(node.Position));
            Give(node.Item, 2);
            return true;
        }
        if (r.Debris == null) return false;
        return Collect(r.Debris);
    }

    /// <summary>Not one more of these would fit: better leave it where it is.</summary>
    bool Full(Item item)
    {
        if (Inventory.RoomFor(item) > 0) return false;
        Events.Enqueue(new(GameEventKind.BagFull));
        return true;
    }

    bool UsePlace(IslandPlace place)
    {
        switch (place)
        {
            case IslandPlace.Spring:
                Survival.Thirst = 100;
                Inventory.TurnAll(Item.Bottle, Item.Water, int.MaxValue);
                Events.Enqueue(new(GameEventKind.SpringDrunk));
                return true;
            case IslandPlace.Chest:
                Island.Take(Island.ChestId, double.MaxValue);
                Events.Enqueue(new(GameEventKind.ChestOpened));
                foreach (var (item, n) in new[] { (Item.Gear, 2), (Item.Nail, 6), (Item.Rope, 4), (Item.MetalIngot, 2), (Item.Glass, 2), (Item.Coin, 5) }) Give(item, n);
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
    /// <summary>For want of a shovel, the paddle will do. The last stroke opens the chest.</summary>
    bool Dig()
    {
        if (!HasPaddle && Inventory[Item.Shovel] == 0) { Events.Enqueue(new(GameEventKind.NoShovel)); return false; }
        Island.Take(Island.ChestId + Island.Digs + 1, double.MaxValue);
        if (Island.Digs < Island.DigsNeeded) { Events.Enqueue(new(GameEventKind.Dug)); return true; }
        Give(Item.CopperIngot, _rng.Int(2, 5));
        Give(Item.MetalIngot, _rng.Int(2, 5));
        Give(Item.Glass, _rng.Int(2, 4));
        Give(Item.Nail, _rng.Int(4, 9));
        Give(Item.Gear, 2);
        Give(Item.Coin, _rng.Int(4, 7));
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
        foreach (var job in Raft.Fixtures.SelectMany(f => f.Jobs)) if (job.Busy) job.Left = MathF.Max(0.01f, job.Left - seconds);
        Island.Burning = MathF.Max(0, Island.Burning - seconds);
        Hook.Recall();
        Fishing.Drop();
        Events.Enqueue(new(GameEventKind.Slept));
        Goals.Reach(Goal.Sleep);
        return true;
    }

    bool UseStation(Fixture tile)
    {
        switch (tile.Station)
        {
            case Station.SolarStill: return CollectStill(tile);
            case Station.Smelter or Station.Purifier or Station.Grill or Station.Planter or Station.Plot or Station.Pot: return UseSlow(tile);
            case Station.Hammock or Station.Bed: return Sleep();
            case Station.Desk: Events.Enqueue(new(GameEventKind.DeskOpened)); return true;
            case Station.Engine: return Stoke(tile);
            case Station.Pasture: return WaterGrass(tile);
            case Station.Helm: Wheel = tile; Events.Enqueue(new(GameEventKind.HelmTaken)); return true;
            case Station.Crate or Station.Chest or Station.Trunk: Events.Enqueue(new(GameEventKind.ChestUsed)); return true;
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

    /// <summary>Harder after the right meal.</summary>
    internal int Might(int strength) => Survival.Perk == Perk.Strong ? strength + (strength + 1) / 2 : strength;

    /// <summary>At whatever threatens, in the water or on land.</summary>
    bool Blow(Vector3 look, int strength)
    {
        (look, strength) = (Vector3.Normalize(look), Might(strength));
        return Shark.Struck(Player.Eyes, look, strength) || LandLife.Struck(Player.Eyes, look, strength);
    }

    /// <summary>What the leather stops of a blow.</summary>
    public const float VestStops = 0.4f;

    /// <summary>Health taken by teeth or tusks.</summary>
    internal void Hurt(float damage, GameEventKind how)
    {
        Survival.Health = MathF.Max(0, Survival.Health - damage * (Wears(Item.LeatherVest) ? 1 - VestStops : 1));
        Events.Enqueue(new(how));
    }

    /// <summary>From a point to a stretch of line.</summary>
    internal static float Gap(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a;
        float t = ab.LengthSquared() is > 1e-8f and var l ? Math.Clamp(Vector3.Dot(p - a, ab) / l, 0, 1) : 0;
        return Vector3.Distance(a + ab * t, p);
    }

    /// <summary>Thrust with the spear, or with the hook in hand for want of better.</summary>
    public bool Strike(Vector3 look, bool spear)
    {
        var weapon = spear ? Spear : null;
        if (StrikeCooldown > 0 || HandsFull || spear && weapon == null) return false;
        StrikeCooldown = 0.65f;
        if (Blow(look, Items.Bite(weapon)))
        {
            if (weapon is { } worn) WearOut(worn);
            return true;
        }
        Events.Enqueue(new(GameEventKind.SpearMissed));
        return false;
    }

    /// <summary>The trunk the axe in hand would bite.</summary>
    public int? TreeAhead(Vector3 look) => Axe != null && Player.Ashore && Flat(look) is var way && way.LengthSquared() > 1e-4f ? Island.TrunkBy(Player.Ground, Vector2.Normalize(way)) : null;

    /// <summary>A stroke of the axe in hand. Each one brings down some wood, the last one the whole tree. It will do against a shark too.</summary>
    public bool Chop(Vector3 look)
    {
        if (Axe is not { } axe || StrikeCooldown > 0 || HandsFull) return false;
        StrikeCooldown = 0.62f;
        if (TreeAhead(look) is not { } tree)
        {
            if (!Blow(look, Items.Bite(axe))) { Events.Enqueue(new(GameEventKind.SpearMissed)); return false; }
            WearOut(axe);
            return true;
        }
        bool down = Island.Cut(tree, Items.Edge(axe));
        Events.Enqueue(new(down ? GameEventKind.TreeFelled : GameEventKind.TreeHit, Count: tree));
        Give(Item.Plank, Items.Edge(axe));
        if (down)
        {
            bool palm = tree < Island.TreeId;
            Give(Item.Leaf, palm ? 4 : 3);
            if (!palm) Give(Item.Plank, 3);
            else if (Island.Palms[tree - Island.PalmId].Kind != 2) Give(Item.Coconut, 2);
            Goals.Reach(Goal.Tree);
        }
        WearOut(axe);
        return true;
    }

    public bool Repair(Square h)
    {
        if (!Raft.Tiles.TryGetValue(h, out var tile) || tile.Health >= 99) return false;
        if (!Pay([(Item.Plank, 1)])) return false;
        tile.Health = 100;
        Events.Enqueue(new(GameEventKind.Repaired));
        return true;
    }

    // --- Needs --------------------------------------------------------------------------------

    void StepBody()
    {
        StrikeCooldown = MathF.Max(0, StrikeCooldown - Dt);
        _stingIn = MathF.Max(0, _stingIn - Dt);
        if (Free) { (Survival.Thirst, Survival.Hunger, Survival.Health, Survival.Breath) = (100, 100, 100, 100); return; }
        if (!Calm && Player.Underwater && _stingIn <= 0 && Jellies.Touching(Player.Head - Vector3.UnitY * 0.4f, Time, Sea) != null)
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
        else if (Survival.Health > 0 && Survival.Thirst > 20 && Survival.Hunger > 20) Survival.Health = MathF.Min(100, Survival.Health + (Survival.Perk == Perk.Mending ? 1.2f : 0.35f) * Dt);
        if (Survival.Thirst <= 0 || Survival.Hunger <= 0 || Survival.Health <= 0) Faint();
    }

    /// <summary>The brass flask holds two more breaths.</summary>
    public float BreathSeconds => Survival.BreathSeconds * (Wears(Item.AirFlask) ? 3 : 1) * (Survival.Perk == Perk.Breath ? 1.6f : 1);

    public bool CollectStill(Fixture tile)
    {
        int n = (int)tile.StillWater;
        if (n == 0) return false;
        n = Inventory.TurnAll(Item.Bottle, Item.Water, n);
        if (n == 0) { Events.Enqueue(new(GameEventKind.NoBottle)); return false; }
        tile.StillWater -= n;
        Events.Enqueue(new(GameEventKind.Collected, Item.Water, n));
        return true;
    }

    const float DipReach = 3.3f;
    /// <summary>Is there water at arm's length where the player looks? Not through the deck.</summary>
    public bool CanDip(Vector3 look)
    {
        if (Player.Swimming) return true;
        look = Vector3.Normalize(look);
        for (float d = 0.2f; d < DipReach; d += 0.1f)
        {
            var p = Player.Eyes + look * d;
            if (Player.Aboard && Raft.WorldToLocal(p) is var l && l.Y < 0 && Raft.Tiles.TryGetValue(Square.FromLocal(l.X, l.Z), out var under) && !under.Net) return false;
            if (GroundAt(p.X, p.Z) > p.Y) return false;
            if (p.Y < Waves.HeightAt(p.X, p.Z, WaveTime)) return true;
        }
        return false;
    }

    /// <summary>Fills the bottle in hand at the sea.</summary>
    public bool Dip(Vector3 look)
    {
        if (Inventory.InHand is not { Empty: false, Item: Item.Bottle } || !CanDip(look)) return false;
        if (!Inventory.Turn(Inventory.Hand, Item.SeaWater)) { Events.Enqueue(new(GameEventKind.BagFull)); return false; }
        Events.Enqueue(new(GameEventKind.BottleFilled));
        Events.Enqueue(new(GameEventKind.Collected, Item.SeaWater, 1));
        return true;
    }

    void Quaff(Item i)
    {
        Survival.Thirst = MathF.Min(100, Survival.Thirst + Recipes.Quench(i));
        if (Recipes.Meal(i) is not var (hunger, health)) return;
        Survival.Hunger = MathF.Min(100, Survival.Hunger + hunger);
        Survival.Health = Math.Clamp(Survival.Health + health, 1, 100);
    }

    /// <summary>What a gull accepts: raw things, fish first.</summary>
    public Item? GullFood => new[] { Item.Fish, Item.Potato, Item.Beet }.Where(i => Inventory[i] > 0).Select(i => (Item?)i).FirstOrDefault();

    /// <summary>Eats, drinks or throws one of what is in a square.</summary>
    public bool Consume(Inventory from, int square)
    {
        var item = from.At(square) is { Empty: false } p ? p.Item : (Item?)null;
        if (item is not { } what || what != Item.Bait && Recipes.Quench(what) == 0 && Recipes.Meal(what) == null) return false;
        // The bottle stays.
        if (what != Item.Water || !from.Turn(square, Item.Bottle))
        {
            from.TakeAt(square, 1);
            if (what == Item.Water) Give(Item.Bottle, 1);
        }
        if (what == Item.Bait) Shark.Lure(); else Quaff(what);
        Events.Enqueue(what == Item.Bait ? new(GameEventKind.BaitThrown) : what is Item.Water or Item.Milk ? new(GameEventKind.Drank, what) : new(GameEventKind.Ate, what));
        if (Recipes.PerkOf(what) is var perk and not Perk.None)
        {
            (Survival.Perk, Survival.PerkLeft) = (perk, Recipes.PerkSeconds);
            Events.Enqueue(new(GameEventKind.Invigorated, Count: (int)perk));
        }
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
        Herd.Rescue();
        Player.PutOnDeck(Vector2.Zero);
        foreach (var item in new[] { Item.Plank, Item.Plastic, Item.Leaf, Item.Rope })
        {
            int lost = Inventory[item] / 2;
            if (lost > 0) Inventory.TryTake([(item, lost)]);
        }
        Time += DayLengthSeconds / 24f * 3f; // three hours pass
        Hook.Recall();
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
        (Player.Swimming, Player.Ashore, Player.Guest, Player.FallSpeed, Player.Velocity) = (false, true, null, 0, default);
        Player.Head = new Vector3(p.X, Island.HeightAt(p.X, p.Y) + PlayerBody.EyeHeight, p.Y);
        Shark.Position = Raft.Position + new Vector3(60, -3, 0);
    }

    /// <summary>One step away from a trunk, on the side of the centre, where the palms do not lean.</summary>
    public void StageTree(int tree)
    {
        StageIsland(0, 4);
        var foot = Island.FootOf(tree);
        var at = new Vector2(foot.X, foot.Z) + Vector2.Normalize(Island.Centre - new Vector2(foot.X, foot.Z)) * 1.2f;
        Player.Head = new(at.X, Island.HeightAt(at.X, at.Y) + PlayerBody.EyeHeight, at.Y);
    }

    /// <summary>For measures: pulls the raft along.</summary>
    public void Tow(Vector2 by) => Raft.Position += new Vector3(by.X, 0, by.Y);

    /// <summary>The raft in front of the bay, this many metres from the waterline.</summary>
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
        Island = Sea.Home.Isle; // another one may be nearer to the raft
    }

    /// <summary>In the air, from this place in the frame of the raft.</summary>
    public void StageFlight(Vector3 at) { Play(Mode.Creative); Player.StageWing(Raft.LocalToWorld(at)); }

    /// <summary>The bow turned so many degrees to the right, under way, with a hand on the wheel.</summary>
    public void StageHeading(float right, int throttle)
    {
        Raft.TurnBy(right * MathF.PI / 180);
        Raft.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Raft.Yaw);
        Raft.Throttle = throttle;
        foreach (var e in Raft.All(Station.Engine)) e.Fuel = 300;
        Wheel = Raft.Helm;
        if (Raft.SteamPush() is { } push) Raft.Velocity = push;
    }

    /// <summary>A boar this far in front of someone ashore, at this moment of its life.</summary>
    public Animal StageBoar(Vector2 look, float away, AnimalState state = AnimalState.Graze) => StageBeast(AnimalKind.Boar, look, away, state);
    /// <summary>The same with any of them.</summary>
    public Animal StageBeast(AnimalKind kind, Vector2 look, float away, AnimalState state)
    {
        LandLife.Step(0, _rng);
        var at = Flat(Player.Ground) + Vector2.Normalize(look) * away;
        var a = new Animal { Id = 9001, Kind = kind, State = state, Timer = 30, Position = new(at.X, Island.HeightAt(at.X, at.Y), at.Y) };
        Fauna.Animals.RemoveAll(b => b.Kind == kind);
        Fauna.Animals.Add(a);
        return a;
    }

    /// <summary>Two goats and three hens around a tray of grass, one of them ready to be milked, and eggs.</summary>
    public void StageHerd(Vector3 at, bool hungry)
    {
        foreach (var tray in Raft.All(Station.Pasture)) Sow(tray);
        foreach (var patch in Raft.All(Station.Pasture).SelectMany(t => t.Jobs)) patch.Left = 0;
        foreach (var (kind, x, z) in new[] { (AnimalKind.Goat, 0f, 0f), (AnimalKind.Goat, 1.1f, 0.5f), (AnimalKind.Hen, -0.6f, 0.7f), (AnimalKind.Hen, 0.5f, 1.2f), (AnimalKind.Hen, -0.9f, -0.5f) })
            Herd.Stage(kind, at + new Vector3(x, 0, z), hungry ? 0 : 200, kind == AnimalKind.Goat && x == 0 ? 0 : 60);
        Herd.Eggs.AddRange([at + new Vector3(-0.2f, 0, 1.1f), at + new Vector3(0.1f, 0, 1.25f)]);
    }
    public void StageArms(AnimalKind kind) => Herd.StageArms(kind);

    /// <summary>The raft beside an abandoned one, and the player on it or not, before one of its hoards if asked.</summary>
    public Stray StageStray(StrayKind? kind, bool aboard, Stash? before = null)
    {
        Stray? s = null;
        for (int ring = 0; s == null && ring < 12; ring++)
            for (int x = -ring; x <= ring && s == null; x++)
                for (int z = -ring; z <= ring && s == null; z++)
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) == ring && Strays.InCell(x, z) is { } one && (kind == null || one.Kind == kind)) s = one;
        Raft.Position = new Vector3(s!.Centre.X + s.Radius + Raft.Radius + 2, 0, s.Centre.Y);
        (Raft.Velocity, Player.Head) = (default, Raft.Position);
        Debris.Clear();
        Travel();
        LookAround();
        if (aboard) Player.Board(s, s.ToWorld(before is { } what ? By(s.Hoards.First(h => h.What == what)) : new(0.6f, 0, 0.6f)));
        return s;
        Vector3 By(Hoard h)
        {
            for (int k = 0; k < 72; k++)
            {
                float a = k * MathF.Tau / 24, r = h.Thick + 0.55f + k / 24 * 0.2f;
                var p = new Vector2(h.At.X + MathF.Cos(a) * r, h.At.Z + MathF.Sin(a) * r);
                if (s.Holds(p, 0.2f) && s.PushOut(p, PlayerBody.BodyRadius) == p) return new(p.X, 0, p.Y);
            }
            return default;
        }
    }

    public void StageFire() => Island.Burning = FireMost;

    /// <summary>The player a step away from a box of that kind, so many strokes already given. Returns where it lies.</summary>
    public Vector3 StageBuried(BuriedKind kind, int strokes)
    {
        var box = Island.Hidden.Where(b => b.Kind == kind).DefaultIfEmpty(Island.Hidden[0]).First();
        for (int k = 0; k < strokes; k++) if (!Island.IsOut(box)) Island.Dig(box);
        for (int k = 0; k < 24; k++)
        {
            float a = k * MathF.Tau / 24;
            var p = Flat(box.At) + new Vector2(MathF.Cos(a), MathF.Sin(a)) * 1.05f;
            if (Island.Collide(p, 0.35f) != p) continue;
            StageAt(p);
            break;
        }
        return box.At;
    }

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

    /// <summary>A shark killed beside the raft, straight ahead at the start.</summary>
    public void StageSlain(SharkKind kind)
    {
        Shark.Become(kind);
        var p = new Vector2(0.4f, 0);
        while (Raft.DistanceTo(p) < 0.9f) p.Y -= 0.1f;
        (Shark.State, Shark.Life, Shark.Position, Shark.Heading) = (SharkState.Bite, 1, Raft.LocalToWorld(new(p.X, -0.4f, p.Y)), Vector3.UnitZ);
        Shark.Struck(Shark.Position + Vector3.UnitY, -Vector3.UnitY, 1);
    }

    public void StageShark(SharkKind kind = default) { Shark.Become(kind); Shark.RaftIn = 0; }

    float Range(float a, float b) => _rng.Range(a, b);
}
