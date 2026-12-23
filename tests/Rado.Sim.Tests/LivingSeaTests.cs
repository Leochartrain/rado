using System.Numerics;
using Rado.Sim;
using Rado.Sim.Sea;
using Xunit;

namespace Rado.Sim.Tests;

public class WeatherTests
{
    [Fact]
    public void Every_weather_comes_and_storms_never_follow_a_calm_sea()
    {
        var (w, rng) = (new Weather(), new Rng(5));
        var seen = new HashSet<WeatherKind>();
        var last = w.Now;
        for (int i = 0; i < 200_000; i++)
        {
            w.Step(0.25f, rng);
            seen.Add(w.Now);
            if (w.Now == WeatherKind.Storm && last != w.Now) Assert.Contains(last, new[] { WeatherKind.Swell, WeatherKind.Rain });
            last = w.Now;
        }
        Assert.Equal(6, seen.Count);
    }

    [Fact]
    public void Storm_sea_has_no_loops_and_its_height_is_exact()
    {
        var w = Waves.Default();
        w.Amplitude = WeatherLook.Of(WeatherKind.Storm).Amplitude;
        Assert.True(w.List.Sum(x => x.Steepness) * w.Amplitude < 1);
        for (int i = 0; i < 400; i++)
        {
            float x = i * 3.7f - 300, z = i * -2.3f, t = i * 0.31f;
            var d = w.Displacement(x, z, t);
            Assert.InRange(MathF.Abs(w.HeightAt(x + d.X, z + d.Z, t) - d.Y), 0, 0.05f);
        }
    }
}

public static class RayPromise
{
    /// <summary>Leaps always mean a storm within three minutes, and every storm is announced.</summary>
    public static void Check(int seed)
    {
        var w = new World(seed);
        (w.Weather.Next, w.Weather.Left) = (WeatherKind.Storm, 400); // one storm at least, whatever the draw
        int storms = 0, leaps = 0;
        var last = w.Weather.Now;
        for (int i = 0; i < 60 * 60 * 50; i++)
        {
            w.Step(new Intents(false, Vector2.UnitX));
            while (w.Events.TryDequeue(out var e))
                if (e.Kind == GameEventKind.RayLeapt) { leaps++; Assert.True(w.Weather.StormSoon); }
            if (w.Weather.Now == WeatherKind.Storm && last != WeatherKind.Storm)
            {
                storms++;
                Assert.True(leaps >= 10, $"only {leaps} leaps before the storm");
                leaps = 0;
            }
            last = w.Weather.Now;
        }
        Assert.True(storms > 0);
    }
}

// Separate classes: xUnit runs them in parallel.
public class RayTestsA { [Fact] public void Rays_leap_before_every_storm_and_only_then() => RayPromise.Check(11); }
public class RayTestsB { [Fact] public void Rays_leap_before_every_storm_and_only_then() => RayPromise.Check(14); }

public class GullTests
{
    static readonly Intents Idle = new(false, Vector2.UnitX);

    static World Until(World w, int minutes, Func<World, bool> stop)
    {
        for (int i = 0; i < 3600 * minutes; i++) { if (stop(w)) return w; w.Step(Idle); }
        Assert.Fail("never happened"); return w;
    }

    [Fact]
    public void A_sitting_gull_marks_a_barrel_and_leaves_when_it_is_hooked()
    {
        var w = Until(new World(21), 20, x => x.Fauna.Animals.Any(a => a.State == AnimalState.OnCrate));
        var gull = w.Fauna.Animals.First(a => a.State == AnimalState.OnCrate);
        var crate = w.Debris.Single(d => d.Id == gull.Crate);
        Assert.Equal(DebrisKind.Barrel, crate.Kind);
        crate.Hooked = true;
        w.Step(Idle);
        Assert.Equal(AnimalState.Circle, gull.State);
    }

    [Fact]
    public void Five_meals_tame_a_gull_which_then_brings_gifts()
    {
        var w = Until(new World(22), 25, x => x.Fauna.Animals.Any(a => a.State == AnimalState.OnRaft));
        var gull = w.Fauna.Animals.First(a => a.State == AnimalState.OnRaft);
        w.Inventory.Add(Item.Potato, 10);
        for (int i = 0; i < 5; i++) Assert.True(w.Fauna.Feed(gull));
        Assert.True(gull.Tame);
        Assert.False(w.Fauna.Feed(gull));
        w.Events.Clear();
        Until(w, 1, x => x.Events.Any(e => e.Kind == GameEventKind.GullGift));
    }

    [Fact]
    public void No_gull_stays_at_night()
    {
        var w = new World(23, startHour: 21);
        for (int i = 0; i < 3600; i++) w.Step(Idle);
        Assert.All(w.Fauna.Animals.Where(a => a.Kind == AnimalKind.Gull), a =>
            Assert.True(Vector3.Distance(a.Position, w.Raft.Position) > 120));
    }
}

public class SwimTests
{
    static readonly Vector2 East = Vector2.UnitX;

    static void Run(World w, float seconds, Intents i) { for (int k = 0; k < seconds * 60; k++) w.Step(i); }

    /// <summary>Runs and jumps overboard.</summary>
    static World Overboard(int seed, float amplitude = 0.26f)
    {
        var w = new World(seed);
        w.Weather.Left = 9999;
        w.Weather.Look = w.Weather.Look with { Amplitude = amplitude };
        for (int k = 0; k < 600 && !w.Player.Swimming; k++) w.Step(new Intents(false, East, Vector2.UnitY, Up: true));
        Assert.True(w.Player.Swimming);
        return w;
    }

    [Fact]
    public void Walking_never_falls_overboard()
    {
        for (int d = 0; d < 12; d++)
        {
            var w = new World(d);
            float a = d * MathF.Tau / 12;
            Run(w, 6, new Intents(false, new Vector2(MathF.Cos(a), MathF.Sin(a)), Vector2.UnitY));
            Assert.False(w.Player.Swimming);
            Assert.True(w.Player.OnDeck(w.Player.Feet.X, w.Player.Feet.Z));
        }
    }

    [Theory] [InlineData(0.14f)] [InlineData(0.42f)] [InlineData(0.80f)]
    public void A_swimmer_floats_with_eyes_above_the_waves(float amplitude)
    {
        var w = Overboard(3, amplitude);
        w.Shark.Position = new Vector3(80, -2, 0);
        Run(w, 3, new Intents(false, East));
        float under = 0;
        for (int k = 0; k < 600; k++) { w.Step(new Intents(false, East, Vector2.UnitY)); if (w.Player.Underwater) under++; }
        Assert.True(under < 60, $"{under} steps under water out of 600");
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void Can_always_climb_back_from_any_side(int seed)
    {
        var w = Overboard(seed, 0.8f);
        for (int k = 0; k < 60 * 15 && w.Player.Swimming; k++)
        {
            var to = w.Raft.Position - w.Player.Head;
            w.Step(new Intents(false, new Vector2(to.X, to.Z), Vector2.UnitY, Up: k > 30));
        }
        Assert.False(w.Player.Swimming);
        Assert.True(w.Player.OnDeck(w.Player.Feet.X, w.Player.Feet.Z));
    }

    [Fact]
    public void The_hull_is_solid_from_every_side_but_can_be_passed_underneath()
    {
        var w = Overboard(5);
        for (int k = 0; k < 60 * 20; k++)
        {
            var to = w.Raft.Position - w.Player.Head;
            w.Step(new Intents(false, new Vector2(to.X, to.Z), new Vector2(0.4f, 1)));
            var l = w.Raft.WorldToLocal(w.Player.Head);
            Assert.False(l.Y > -0.6f && w.Raft.Tiles.ContainsKey(Square.FromLocal(l.X, l.Z)), "head inside the raft");
        }
    }

    [Fact]
    public void Diving_uses_air_then_hurts_and_surfacing_restores_it()
    {
        var w = Overboard(6);
        w.Shark.RaftIn = 9999; w.Shark.State = SharkState.Flee; w.Shark.Timer = 9999;
        Run(w, 20, new Intents(false, East, Vector2.UnitY, -0.99f));
        Assert.True(w.Player.Underwater);
        Assert.InRange(w.Player.Head.Y, Seabed.HeightAt(w.Player.Head.X, w.Player.Head.Z) + 0.4f, -5);
        Assert.InRange(w.Survival.Breath, 1, 60);
        Assert.True(w.Survival.Health > 99);
        Run(w, 12, new Intents(false, East, Vector2.UnitY, -0.99f));
        Assert.InRange(w.Survival.Health, 1, 95);
        Run(w, 14, new Intents(false, East, Up: true));
        Assert.False(w.Player.Underwater);
        Assert.Equal(100, w.Survival.Breath);
    }

    [Fact]
    public void A_diver_grabs_a_sunken_barrel_that_the_hook_cannot()
    {
        var w = Overboard(7);
        var barrel = w.Debris.First(d => d.Kind == DebrisKind.SunkBarrel);
        Assert.True(barrel.Position.Y < -3);
        Assert.False(w.Use() && !w.Debris.Contains(barrel));
        w.Player.Head = barrel.Position + new Vector3(1, 0, 0);
        int brass = w.Inventory.Counts.Values.Sum();
        Assert.True(w.Use());
        Assert.DoesNotContain(barrel, w.Debris);
        Assert.True(w.Inventory.Counts.Values.Sum() >= brass + 4);
    }
}

public class SharkTests
{
    [Fact]
    public void Other_kinds_come_from_the_first_day_but_only_after_a_long_retreat()
    {
        var w = new World(8);
        var seen = new HashSet<SharkKind>();
        void Retreat()
        {
            (w.Shark.State, w.Shark.Timer, w.Shark.Position) = (SharkState.Flee, 0.01f, w.Raft.Position + new Vector3(60, -4, 0));
            for (int k = 0; k < 5; k++) w.Step(new Intents(false, Vector2.UnitX));
            seen.Add(w.Shark.Kind);
        }
        for (int k = 0; k < 160; k++) Retreat();
        Assert.True(w.Time < World.DayLengthSeconds / 4);
        // Each has its waters.
        Assert.True(SharkTraits.Common(SharkKind.White, 35, 400) > 5 * SharkTraits.Common(SharkKind.White, 10, 400));
        Assert.True(SharkTraits.Common(SharkKind.Tiger, 20, 100) > 3 * SharkTraits.Common(SharkKind.Tiger, 20, 500));
        Assert.Equal(Enum.GetValues<SharkKind>(), seen.Order());
        var kind = w.Shark.Kind;
        (w.Shark.State, w.Shark.Timer, w.Shark.Position) = (SharkState.Flee, 0.01f, w.Raft.Position + new Vector3(15, -2, 0));
        w.Step(new Intents(false, Vector2.UnitX));
        Assert.Equal(kind, w.Shark.Kind);
        Assert.Equal(kind, new World(SaveData.FromJson(w.Save().ToJson())).Shark.Kind);
    }

    [Theory]
    [InlineData(SharkKind.Blue)] [InlineData(SharkKind.Hammerhead)] [InlineData(SharkKind.Tiger)] [InlineData(SharkKind.White)]
    public void Every_kind_reaches_the_raft_and_can_be_driven_off(SharkKind kind)
    {
        var w = new World(12);
        w.Inventory.Add(Item.Plank, 40); w.Inventory.Add(Item.Plastic, 40); w.Inventory.Add(Item.Rope, 40); w.Inventory.Add(Item.Scrap, 40);
        for (int q = 1; q < 4; q++) w.Build(new Spot(Piece.Foundation, new Square(q, 0)));
        w.StageShark(kind);
        for (int k = 0; k < 60 * 60 && w.Shark.State != SharkState.Bite; k++) w.Step(new Intents(false, Vector2.UnitX));
        Assert.Equal(SharkState.Bite, w.Shark.State);
        int thrusts = 0;
        for (; w.Shark.State == SharkState.Bite && thrusts < 9; thrusts++) w.Shark.Struck(w.Shark.Position + new Vector3(0, 1.5f, 0), -Vector3.UnitY, strength: 2);
        Assert.Equal(SharkTraits.Of(kind).Courage / 2, thrusts);
        Assert.Equal(SharkState.Flee, w.Shark.State);
    }

    static World Attack(int seed)
    {
        var w = new World(seed);
        w.Shark.RaftIn = 1;
        for (int k = 0; k < 60 * 90 && w.Shark.State != SharkState.Bite; k++) w.Step(new Intents(false, Vector2.UnitX));
        Assert.Equal(SharkState.Bite, w.Shark.State);
        return w;
    }

    [Fact]
    public void It_eats_a_tile_in_about_fifteen_seconds_but_never_splits_the_raft()
    {
        var w = new World(8);
        for (int i = 0; i < 5; i++)
        {
            w.StageRiches(40); w.LearnAll();
            w.Build(new Spot(Piece.Foundation, new Square(1 + i, 0)));
        }
        int before = w.Raft.Tiles.Count;
        for (int k = 0; k < 60 * 400 && w.Raft.Tiles.Count > 1; k++)
        {
            if (w.Shark.State == SharkState.Patrol) w.Shark.RaftIn = 0;
            w.Step(new Intents(false, Vector2.UnitX));
        }
        Assert.True(w.Raft.Tiles.Count < before - 2);
        Assert.Contains(default, w.Raft.Tiles.Keys);
        var seen = new HashSet<Square> { default };
        for (int k = 0; k < 20; k++) foreach (var h in seen.ToList()) foreach (var n in h.Neighbors()) if (w.Raft.Tiles.ContainsKey(n)) seen.Add(n);
        Assert.Equal(w.Raft.Tiles.Count, seen.Count);
    }

    [Theory] [InlineData(true, 3)] [InlineData(false, 6)]
    public void Spear_or_hook_drives_it_off(bool spear, int thrusts)
    {
        var w = Attack(9);
        w.StageRiches(10); w.LearnAll();
        Assert.False(w.Strike(Vector3.UnitX, spear: true)); // not made yet
        Assert.True(w.Craft(Recipe.Spear));
        int tiles = w.Raft.Tiles.Count, hits = 0;
        for (int k = 0; k < 60 * 14 && w.Shark.State == SharkState.Bite; k++)
        {
            var target = w.Raft.Tiles.Keys.OrderBy(h => Vector3.Distance(w.Raft.LocalToWorld(new Vector3(h.ToLocal().X, 0, h.ToLocal().Y)), w.Shark.Position)).First().ToLocal();
            w.Player.Feet = new Vector3(target.X, 0, target.Y); // stand on the bitten tile
            if (w.Strike(w.Shark.Position - w.Player.Eyes, spear)) hits++;
            w.Step(new Intents(false, Vector2.UnitX));
        }
        Assert.Equal(SharkState.Flee, w.Shark.State);
        Assert.Equal(thrusts, hits);
        Assert.Equal(tiles, w.Raft.Tiles.Count);
    }

    [Fact]
    public void Its_wounds_stay_and_the_last_blow_kills_it()
    {
        var w = Attack(9);
        w.StageRiches(10); w.LearnAll();
        Assert.True(w.Craft(Recipe.IronSpear));
        Assert.Equal(Item.IronSpear, w.Spear);
        int life = w.Shark.Life, blows = 0, fights = 1;
        for (int k = 0; k < 60 * 1500 && w.Shark.State != SharkState.Dead; k++)
        {
            if (w.Shark.State == SharkState.Patrol && w.Shark.RaftIn > 1) { w.Shark.RaftIn = 0; fights++; }
            if (w.Shark.State == SharkState.Bite && w.StrikeCooldown <= 0)
            {
                w.Player.Feet = w.Raft.WorldToLocal(w.Shark.Position) with { Y = 0 };
                if (w.Strike(w.Shark.Position - w.Player.Eyes, spear: true)) blows++;
            }
            w.Step(new Intents(false, Vector2.UnitX));
        }
        Assert.Equal(SharkState.Dead, w.Shark.State);
        Assert.Equal((life + 3) / 4, blows);
        Assert.Equal(3, fights);
        Assert.Equal(1, w.Events.Count(e => e.Kind == GameEventKind.SharkWounded));
        Assert.Single(w.Events, e => e.Kind == GameEventKind.SharkSlain);
    }

    [Fact]
    public void A_dead_shark_is_carved_and_the_sea_stays_quiet_until_the_next_one()
    {
        var w = new World(12);
        w.StageSlain(SharkKind.Tiger);
        w = new World(SaveData.FromJson(w.Save().ToJson()));
        var body = Assert.Single(w.Debris, d => d.Kind == DebrisKind.Carcass);
        Assert.Equal(SharkKind.Tiger, body.Shark);
        w.StagePlayer(new Vector3(0.4f, 0, -0.5f));
        Rich.Run(w, 1, Rich.Idle);
        Assert.Same(body, w.InReach().Debris);
        Assert.False(w.Touch()); // it takes a moment
        Rich.Run(w, 2.4f, Rich.Idle with { Work = true });
        Assert.Equal((SharkTraits.Of(SharkKind.Tiger).Meat, 1), (w.Inventory[Item.SharkMeat], w.Inventory[Item.Jaw]));
        // Nothing hunts a swimmer meanwhile, then another one comes from far away.
        w.Player.Swimming = true;
        w.Player.Head = w.Raft.Position + new Vector3(6, 0, 0);
        w.Events.Clear();
        float quiet = 0;
        for (; w.Shark.State == SharkState.Dead && quiet < 400; quiet += 1 / 60f) { w.Survival.Thirst = w.Survival.Hunger = 90; w.Step(Rich.Idle); }
        Assert.InRange(quiet, 150, 290);
        Assert.DoesNotContain(w.Events, e => e.Kind == GameEventKind.PlayerBitten);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.SharkArrives);
        Assert.Equal(w.Shark.Traits.Life, w.Shark.Life);
        Assert.True(Vector3.Distance(w.Shark.Position, w.Raft.Position) > 40);
    }

    [Fact]
    public void The_hook_brings_a_carcass_back()
    {
        var w = new World(12);
        w.StageSlain(SharkKind.Blue);
        var body = w.Debris.Single(d => d.Kind == DebrisKind.Carcass);
        Rich.Run(w, 6, Rich.Idle);
        Assert.True(Vector3.Distance(body.Position, w.Raft.Position) < 3.5f, "it should have stayed alongside");
        body.Position += new Vector3(0, 0, -9);
        w.StagePlayer(Vector3.Zero);
        w.Step(Rich.Idle);
        w.Debris.RemoveAll(d => d != body);
        Assert.InRange(Vector3.Distance(body.Position, w.Raft.Position), 5, 18);
        Assert.True(w.Hook.Throw(w.Player.Eyes, body.Position - w.Player.Eyes, 1));
        for (int k = 0; k < 60 * 20 && w.Hook.State != HookState.Idle; k++) w.Step(new Intents(w.Hook.State == HookState.InWater, Vector2.UnitX));
        Assert.Equal(4, w.Inventory[Item.SharkMeat]);
    }

    [Fact]
    public void A_bitten_tile_can_be_repaired()
    {
        var w = Attack(10);
        for (int k = 0; k < 240; k++) w.Step(new Intents(false, Vector2.UnitX));
        var square = w.Shark.Target!.Value;
        Assert.True(w.Raft.Tiles[square].Health < 90);
        w.Inventory.Add(Item.Plank, 1);
        Assert.True(w.Repair(square));
        Assert.Equal(100, w.Raft.Tiles[square].Health);
        Assert.False(w.Repair(square));
    }

    /// <summary>Seen in a real game: new squares all around the bite stopped the whole world, and the save with it.</summary>
    [Theory]
    [InlineData(SharkState.Approach)] [InlineData(SharkState.Bite)]
    public void It_lets_go_when_the_raft_closes_around_its_square(SharkState when)
    {
        var w = new World(10);
        w.StageRiches(60); w.LearnAll();
        w.Shark.RaftIn = 1;
        for (int k = 0; k < 60 * 90 && w.Shark.State != when; k++) w.Step(new Intents(false, Vector2.UnitX));
        Assert.Equal(when, w.Shark.State);
        var square = w.Shark.Target!.Value;
        foreach (var n in square.Neighbors()) w.Build(new Spot(Piece.Foundation, n));
        Assert.All(square.Neighbors(), n => Assert.Contains(n, w.Raft.Tiles.Keys));
        // The same for a game saved at that very moment.
        foreach (var sea in new[] { new World(w.Save()), w })
        {
            Assert.Equal(square, sea.Shark.Target);
            sea.Step(new Intents(false, Vector2.UnitX));
            Assert.Equal(SharkState.Flee, sea.Shark.State);
            // It is not beaten: it soon comes back for another one.
            for (int k = 0; k < 60 * 60 && sea.Shark.State != SharkState.Bite; k++) sea.Step(new Intents(false, Vector2.UnitX));
            Assert.Equal(SharkState.Bite, sea.Shark.State);
            Assert.NotEqual(square, sea.Shark.Target);
        }
    }

    [Fact]
    public void It_leaves_time_to_swim_then_bites_and_a_fainted_swimmer_wakes_on_deck()
    {
        var w = new World(11);
        w.Player.Swimming = true;
        w.Player.Head = w.Raft.Position + new Vector3(15, 0, 0);
        float first = -1;
        for (int k = 0; k < 60 * 240 && w.Fainted == 0; k++)
        {
            w.Step(new Intents(false, Vector2.UnitX));
            if (first < 0 && w.Survival.Health < 95) first = k / 60f;
        }
        Assert.InRange(first, 10, 60);
        Assert.Equal(1, w.Fainted);
        Assert.False(w.Player.Swimming);
        Assert.True(w.Survival.Health >= 60);
    }
}
