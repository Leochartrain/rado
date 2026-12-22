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
    Vector2 ViewDirection);

public enum GameEventKind
{
    HookSplash, HookCaught, HookReleased, Collected, CrateOpened, Built, Crafted, Drank, Ate,
    Fainted, NetCaught, StillReady, CannotAfford, NoSpot,
}

public readonly record struct GameEvent(GameEventKind Kind, Item? Item = null, int Count = 0);

public sealed class Survival
{
    public float Thirst { get; internal set; } = 85f;
    public float Hunger { get; internal set; } = 85f;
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
    const int TargetDebris = 45;
    const float CollectMargin = 1.2f;
    const float CatchRadius = 1.6f;
    const float NetRadius = 1.8f;

    readonly Rng _rng;
    readonly float _startHour;
    int _nextId = 1;
    float _netCooldown;

    public Waves Waves { get; } = Waves.Default();
    public CurrentField Current { get; } = CurrentField.Default();
    public Raft Raft { get; } = new();
    public Hook Hook { get; } = new();
    public Inventory Inventory { get; } = new();
    public Survival Survival { get; } = new();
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
        _startHour = startHour;
        Waves.Amplitude = 0.75f;
        _rng = new Rng((ulong)seed);
        Inventory.Add(Item.Water, 1);
        Inventory.Add(Item.Biscuit, 2);
        Inventory.Add(Item.Rope, 2);
        Inventory.Add(Item.Wood, 2);
        Raft.Position = new Vector3(0, Waves.HeightAt(0, 0, 0) + Raft.Freeboard, 0);
        for (int i = 0; i < TargetDebris; i++) SpawnDebris(initial: true, Vector2.UnitX);
    }

    public void Step(in Intents intents)
    {
        float t = WaveTime;
        Survival.Thirst = MathF.Max(0, Survival.Thirst - Survival.ThirstPerSecond * Dt);
        Survival.Hunger = MathF.Max(0, Survival.Hunger - Survival.HungerPerSecond * Dt);
        if (Survival.Thirst <= 0 || Survival.Hunger <= 0) Faint();

        Raft.Step(Dt, t, Waves, Current);
        StepDebris(t);
        StepHook(t, intents.Reel);
        StepStations();
        while (Debris.Count < TargetDebris) SpawnDebris(initial: false, intents.ViewDirection);
        Time += Dt;
    }

    // --- Save ---------------------------------------------------------------------------------

    public SaveData Save() => new()
    {
        Version = SaveData.CurrentVersion, Rng = _rng.State, Time = Time, StartHour = _startHour, NextId = _nextId,
        NetCooldown = _netCooldown, Fainted = Fainted, Thirst = Survival.Thirst, Hunger = Survival.Hunger,
        Items = new(Inventory.Counts),
        Raft = Raft.Save(),
        Hook = new(Hook.State, Hook.Position, Hook.Velocity, Hook.DebrisId, Hook.Strain, Hook.RopeLength, Hook.StrainMax, Hook.Reinforced),
        Debris = [.. Debris.Select(d => new SaveData.DebrisData(d.Id, d.Kind, d.Position, d.Velocity, d.Yaw, d.YawRate, d.Hooked))],
    };

    public World(SaveData s)
    {
        _rng = new Rng(s.Rng);
        _startHour = s.StartHour;
        _nextId = s.NextId;
        _netCooldown = s.NetCooldown;
        Time = s.Time;
        Fainted = s.Fainted;
        Waves.Amplitude = 0.75f;
        (Survival.Thirst, Survival.Hunger) = (s.Thirst, s.Hunger);
        foreach (var (item, n) in s.Items) Inventory.Add(item, n);
        Raft.Load(s.Raft);
        var h = s.Hook;
        (Hook.State, Hook.Position, Hook.Velocity, Hook.DebrisId) = (h.State, h.Position, h.Velocity, h.DebrisId);
        (Hook.Strain, Hook.RopeLength, Hook.StrainMax, Hook.Reinforced) = (h.Strain, h.RopeLength, h.StrainMax, h.Reinforced);
        Debris.AddRange(s.Debris.Select(d => new Debris
        {
            Id = d.Id, Kind = d.Kind, Position = d.Position, Velocity = d.Velocity, Yaw = d.Yaw, YawRate = d.YawRate, Hooked = d.Hooked,
        }));
    }

    // --- Debris -----------------------------------------------------------------------------

    void StepDebris(float t)
    {
        var raft = new Vector2(Raft.Position.X, Raft.Position.Z);
        for (int i = Debris.Count - 1; i >= 0; i--)
        {
            var d = Debris[i];
            if (!d.Hooked)
            {
                var c = Current.VelocityAt(d.Position.X, d.Position.Z);
                d.Velocity = Vector2.Lerp(d.Velocity, c, MathF.Min(1, Dt * 0.8f));
                d.Yaw += d.YawRate * Dt;
            }
            float x = d.Position.X + d.Velocity.X * Dt, z = d.Position.Z + d.Velocity.Y * Dt;
            d.Position = new Vector3(x, Waves.HeightAt(x, z, t) - DebrisInfo.Draft(d.Kind), z);
            if (Vector2.Distance(new Vector2(x, z), raft) > 220f && !d.Hooked) Debris.RemoveAt(i);
        }
        // Nets catch what drifts right past the raft.
        _netCooldown = MathF.Max(0, _netCooldown - Dt);
        if (_netCooldown <= 0 && Raft.Tiles.Values.Any(x => x.Station == Station.Net))
        {
            var near = Debris.FirstOrDefault(d => !d.Hooked && d.Kind != DebrisKind.Crate
                && Vector2.Distance(new Vector2(d.Position.X, d.Position.Z), raft) < Raft.Radius + NetRadius);
            if (near != null)
            {
                Collect(near, GameEventKind.NetCaught);
                _netCooldown = 2f;
            }
        }
    }

    void SpawnDebris(bool initial, Vector2 view)
    {
        var raft = new Vector2(Raft.Position.X, Raft.Position.Z);
        var c = Current.VelocityAt(raft.X, raft.Y);
        var up = c.LengthSquared() > 1e-6f ? -Vector2.Normalize(c) : -Vector2.UnitX;
        var side = new Vector2(-up.Y, up.X);
        Vector2 p = raft;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            if (initial)
            {
                float a = _rng.Unit() * MathF.Tau;
                p = raft + new Vector2(MathF.Cos(a), MathF.Sin(a)) * Range(8, 150);
            }
            else
            {
                // Triangular spread: most debris aims at the raft, some passes wide.
                p = raft + up * Range(110, 180) + side * (Range(-22, 22) + Range(-22, 22));
                // Never pop into view: outside a 100-degree cone unless far away.
                var to = Vector2.Normalize(p - raft);
                if (view.LengthSquared() > 0.1f && Vector2.Dot(to, Vector2.Normalize(view)) > 0.64f
                    && Vector2.Distance(p, raft) < 160f) continue;
            }
            break;
        }
        Debris.Add(new Debris
        {
            Id = _nextId++,
            Kind = PickKind(),
            Position = new Vector3(p.X, 0, p.Y),
            Velocity = c,
            Yaw = Range(0, MathF.Tau),
            YawRate = Range(-0.25f, 0.25f),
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
        return DebrisKind.Wood;
    }

    // --- Hook ---------------------------------------------------------------------------------

    /// <summary>Throws the hook from <paramref name="origin"/> (world). charge 0..1.</summary>
    public bool ThrowHook(Vector3 origin, Vector3 direction, float charge)
    {
        if (Hook.State != HookState.Idle) return false;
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
            float h = Waves.HeightAt(Hook.Position.X, Hook.Position.Z, t);
            if (Hook.Position.Y <= h)
            {
                Events.Enqueue(new(GameEventKind.HookSplash));
                var hp = new Vector2(Hook.Position.X, Hook.Position.Z);
                var target = Debris.Where(d => !d.Hooked)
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
            Hook.Position += new Vector3(v.X * Dt, 0, v.Y * Dt);
            Raft.ExternalPull += -dir * (mass * 0.12f);
            Hook.Strain += (mass * 0.17f - 0.22f) * Dt;
        }
        else
        {
            var c = Current.VelocityAt(Hook.Position.X, Hook.Position.Z);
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
        if (d.Kind == DebrisKind.Crate)
        {
            Events.Enqueue(new(GameEventKind.CrateOpened));
            Item[] loot = [Item.Biscuit, Item.Water, Item.Rope, Item.Brass, Item.Glass, Item.Canvas, Item.Wood];
            int n = _rng.Int(3, 6);
            for (int i = 0; i < n; i++)
            {
                var item = i == 0 ? Item.Biscuit : loot[_rng.Int(0, loot.Length)];
                Inventory.Add(item);
                Events.Enqueue(new(kind, item, 1));
            }
            return;
        }
        var (it, count) = d.Kind switch
        {
            DebrisKind.Wood => (Item.Wood, 2),
            DebrisKind.Rope => (Item.Rope, 2),
            DebrisKind.Canvas => (Item.Canvas, 1),
            DebrisKind.Glass => (Item.Glass, 1),
            DebrisKind.Brass => (Item.Brass, 1),
            _ => (Item.Cork, 1),
        };
        Inventory.Add(it, count);
        Events.Enqueue(new(kind, it, count));
    }

    // --- Raft building, stations, needs -------------------------------------------------------

    public bool Build(Hex h)
    {
        if (!Raft.CanPlace(h)) { Events.Enqueue(new(GameEventKind.NoSpot)); return false; }
        if (!Inventory.TryTake(Recipes.Cost(Recipe.Plank)))
        {
            Events.Enqueue(new(GameEventKind.CannotAfford));
            return false;
        }
        Raft.Tiles[h] = new Tile();
        Events.Enqueue(new(GameEventKind.Built));
        return true;
    }

    public bool Craft(Recipe r, Hex? where = null)
    {
        if (r == Recipe.Plank) return false; // planks go through Build
        if (r is Recipe.SolarStill or Recipe.Net)
        {
            var tile = where is { } w && Raft.Tiles.TryGetValue(w, out var t0) && t0.Station == Station.None
                ? t0 : Raft.Tiles.Values.FirstOrDefault(x => x.Station == Station.None);
            if (tile == null) { Events.Enqueue(new(GameEventKind.NoSpot)); return false; }
            if (!Pay(r)) return false;
            tile.Station = r == Recipe.SolarStill ? Station.SolarStill : Station.Net;
        }
        else
        {
            if (Hook.Reinforced) return false;
            if (!Pay(r)) return false;
            Hook.Reinforced = true;
            Hook.RopeLength = 30f;
            Hook.StrainMax = 1.7f;
        }
        Events.Enqueue(new(GameEventKind.Crafted));
        return true;
    }

    bool Pay(Recipe r)
    {
        if (Inventory.TryTake(Recipes.Cost(r))) return true;
        Events.Enqueue(new(GameEventKind.CannotAfford));
        return false;
    }

    void StepStations()
    {
        if (!IsDaylight) return;
        foreach (var tile in Raft.Tiles.Values)
        {
            if (tile.Station != Station.SolarStill || tile.StillWater >= 3f) continue;
            bool wasReady = tile.StillWater >= 1f;
            tile.StillWater = MathF.Min(3f, tile.StillWater + Dt / 80f);
            if (!wasReady && tile.StillWater >= 1f) Events.Enqueue(new(GameEventKind.StillReady));
        }
    }

    public bool CollectStill(Hex h)
    {
        if (!Raft.Tiles.TryGetValue(h, out var tile) || tile.Station != Station.SolarStill) return false;
        int n = (int)tile.StillWater;
        if (n == 0) return false;
        tile.StillWater -= n;
        Inventory.Add(Item.Water, n);
        Events.Enqueue(new(GameEventKind.Collected, Item.Water, n));
        return true;
    }

    public bool Drink()
    {
        if (!Inventory.TryTake([(Item.Water, 1)])) return false;
        Survival.Thirst = MathF.Min(100, Survival.Thirst + 40);
        Events.Enqueue(new(GameEventKind.Drank));
        return true;
    }

    public bool Eat()
    {
        if (!Inventory.TryTake([(Item.Biscuit, 1)])) return false;
        Survival.Hunger = MathF.Min(100, Survival.Hunger + 30);
        Events.Enqueue(new(GameEventKind.Ate));
        return true;
    }

    /// <summary>Fainting: not a hard death (SPEC 5.5). Wake up weaker, some items lost.</summary>
    void Faint()
    {
        Fainted++;
        Survival.Thirst = MathF.Max(Survival.Thirst, 35);
        Survival.Hunger = MathF.Max(Survival.Hunger, 35);
        foreach (var item in new[] { Item.Wood, Item.Rope, Item.Cork })
        {
            int lost = Inventory[item] / 2;
            if (lost > 0) Inventory.TryTake([(item, lost)]);
        }
        Time += DayLengthSeconds / 24f * 3f; // three hours pass
        RecallHook();
        Events.Enqueue(new(GameEventKind.Fainted));
    }

    float Range(float a, float b) => _rng.Range(a, b);
}
