using System.Numerics;
using Rado.Sim;
using Xunit;
using static Rado.Sim.Tests.IslandTests;

namespace Rado.Sim.Tests;

public class HerdTests
{
    /// <summary>A deck of w by h squares, the player in the middle of it.</summary>
    static World Farm(int w, int h, int seed = 5)
    {
        var world = Calm(seed);
        for (int q = 0; q < w; q++) for (int r = 0; r < h; r++) world.Raft.Tiles.TryAdd(new(q, r), new Tile());
        world.StagePlayer(Vector3.Zero);
        return world;
    }

    static Fixture Tray(World w, Vector3 at, bool grown = true)
    {
        var tray = new Fixture(Station.Pasture, at, 0);
        w.Raft.Fixtures.Add(tray);
        if (grown) foreach (var patch in tray.Jobs) (patch.What, patch.Left) = (Item.Leaf, 0);
        return tray;
    }

    static void Live(World w, float seconds, Action? each = null)
    {
        for (int i = 0; i < seconds * 60; i++) { w.Step(Idle); each?.Invoke(); }
    }

    static int Count(World w, GameEventKind kind) => w.Events.Count(e => e.Kind == kind);
    static bool OnFloor(World w, Kept k) => w.Raft.IsFloor(new(k.At.X, k.At.Z), Raft.LevelOf(k.At.Y));

    [Theory] [InlineData(AnimalKind.Goat)] [InlineData(AnimalKind.Hen)]
    public void A_net_holds_an_animal_that_is_then_carried_and_set_down_aboard(AnimalKind kind)
    {
        var w = Calm(3);
        w.StageIsland(0, 5);
        w.Step(Idle);
        var a = w.Fauna.Animals.First(x => x.Kind == kind);
        var side = new Vector2(1, 0);
        var p = Flat(w.Player.Ground) + side * 4;
        a.Position = new(p.X, w.Island.HeightAt(p.X, p.Y), p.Y);
        w.Inventory.Add(Item.CatchNet, 2);
        Assert.True(w.Inventory.Grab(Item.CatchNet));
        Assert.True(w.Archery.Cast(a.Position + Vector3.UnitY * 0.8f - w.Player.Eyes, 0.7f));
        Assert.Equal(1, w.Inventory[Item.CatchNet]);
        for (int i = 0; i < 120 && a.State != AnimalState.Snared; i++) w.Step(Idle);
        Assert.Equal(AnimalState.Snared, a.State);

        var by = Flat(a.Position) - side * 0.8f;
        w.StageAt(by);
        var hold = new Intents(false, side, Work: true);
        w.Step(hold with { Work = false });
        Assert.Equal(a, w.InReach().Beast);
        for (int i = 0; i < 90 && !w.HandsFull; i++) w.Step(hold);
        Assert.Equal(kind, w.Herd.Arms!.Kind);
        Assert.DoesNotContain(a, w.Fauna.Animals);
        // Both hands are busy.
        Assert.False(w.Strike(Vector3.UnitX, false));
        Assert.False(w.Hook.Throw(w.Player.Eyes, Vector3.UnitX, 1));

        w.Player.PutOnDeck(default);
        w.Step(Idle);
        Assert.True(w.Touch());
        Assert.False(w.HandsFull);
        Assert.True(OnFloor(w, Assert.Single(w.Herd.All)));
        Assert.Contains(Goal.Herd, w.Goals.Done);
    }

    [Fact]
    public void Out_of_reach_of_the_net_nobody_lets_themselves_be_carried_but_a_goat_fed_by_hand()
    {
        var w = Calm(3);
        w.StageIsland(0, 5);
        w.Step(Idle);
        var goat = w.Fauna.Animals.First(x => x.Kind == AnimalKind.Goat);
        var hen = w.Fauna.Animals.First(x => x.Kind == AnimalKind.Hen);
        Assert.False(Herd.Lets(goat));
        Assert.False(Herd.Lets(hen));
        w.Inventory.Add(Item.Beet);
        goat.Position = w.Player.Ground + new Vector3(1, 0, 0);
        Assert.True(w.LandLife.WillEat(goat));
        Assert.True(w.LandLife.Feed(goat));
        Assert.True(Herd.Lets(goat));
        Assert.True(w.Herd.Lift(goat));
    }

    [Fact]
    public void A_boar_tears_the_net_but_loses_time()
    {
        var w = Calm(3);
        w.StageWild();
        w.StageIsland(0, 5);
        var boar = w.StageBoar(new(1, 0), 3);
        Assert.True(w.LandLife.Snare(boar.Position + new Vector3(0, 2, 0), boar.Position));
        Assert.Equal(AnimalState.Warn, boar.State);
        Assert.True(boar.Timer > 3);
        Assert.False(Herd.Lets(boar));
        Assert.Equal(1, Count(w, GameEventKind.NetTorn));
    }

    [Fact]
    public void A_missed_net_is_found_again()
    {
        var w = Farm(4, 4);
        w.Inventory.Add(Item.CatchNet);
        w.Inventory.Grab(Item.CatchNet);
        Assert.True(w.Archery.Cast(new(0.7f, -0.5f, 0.7f), 0));
        for (int i = 0; i < 90; i++) w.Step(Idle);
        var net = Assert.Single(w.Archery.Arrows);
        Assert.True(net.Stuck && net.Aboard);
        w.StagePlayer(net.Position);
        for (int i = 0; i < 60; i++) w.Step(Idle);
        Assert.Equal(1, w.Inventory[Item.CatchNet]);
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void They_walk_about_and_never_leave_the_deck_nor_their_pen(int seed)
    {
        var w = Farm(5, 4, seed);
        // A pen of two by two in the corner, closed by a gate; a net beside it that nobody steps on.
        foreach (var s in new Square[] { new(3, 2), new(4, 2) }) w.Raft.Edges[Edge.Of(s, 1, 0)] = Piece.LowWall;
        w.Raft.Edges[Edge.Of(new(3, 2), 2, 0)] = Piece.Gate;
        w.Raft.Edges[Edge.Of(new(3, 3), 2, 0)] = Piece.LowWall;
        w.Raft.Tiles[new(0, 1)] = new Tile { Net = true };
        w.Herd.Stage(AnimalKind.Goat, Raft.Middle(new(new(3, 2), 0)), 0, null);
        w.Herd.Stage(AnimalKind.Hen, Raft.Middle(new(new(4, 3), 0)), 0, null);
        w.Herd.Stage(AnimalKind.Goat, Raft.Middle(new(new(1, 1), 0)), 0, null);
        w.Herd.Stage(AnimalKind.Hen, Raft.Middle(new(new(1, 2), 0)), 0, null);
        var seen = new HashSet<(int, Square)>();
        Live(w, 400, () =>
        {
            foreach (var k in w.Herd.All)
            {
                Assert.True(OnFloor(w, k), $"{k.Kind} {k.At}");
                seen.Add((k.Id, Square.FromLocal(k.At.X, k.At.Z)));
            }
        });
        bool Pen(Square s) => s.Q >= 3 && s.R >= 2;
        for (int i = 0; i < 4; i++)
        {
            var mine = seen.Where(s => s.Item1 == w.Herd.All[i].Id).Select(s => s.Item2).ToList();
            Assert.All(mine, s => Assert.Equal(i < 2, Pen(s)));
            Assert.True(mine.Count > 1, $"{w.Herd.All[i].Kind} never moved");
        }
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void Hungry_they_find_the_grass_behind_a_wall_and_give_milk_and_eggs(int seed)
    {
        var w = Farm(4, 4, seed);
        // A wall across the deck, open at one end only.
        for (int q = 0; q < 3; q++) w.Raft.Edges[Edge.Of(new(q, 1), 3, 0)] = Piece.Wall;
        var tray = Tray(w, Raft.Middle(new(new(0, 3), 0)));
        w.Herd.Stage(AnimalKind.Goat, Raft.Middle(new(new(0, 0), 0)), 0, null);
        w.Herd.Stage(AnimalKind.Hen, Raft.Middle(new(new(1, 0), 0)), 0, null);
        w.StagePlayer(Raft.Middle(new(new(3, 0), 0)));
        Live(w, 260);
        Assert.Contains(tray.Jobs, j => j.What == null);
        Assert.True(w.Herd.All[0].Milky, $"{w.Herd.All[0].State} {w.Herd.All[0].At} {w.Herd.All[0].Fed}");
        var egg = Assert.Single(w.Herd.Eggs);
        // An egg is picked up by walking to it.
        w.StagePlayer(egg);
        w.Step(Idle);
        Assert.Equal(1, w.Inventory[Item.Egg]);
        Assert.Empty(w.Herd.Eggs);
    }

    [Fact]
    public void Without_grass_they_give_nothing_and_stay_alive()
    {
        var w = Farm(3, 3);
        Tray(w, Raft.Middle(new(new(2, 2), 0)), grown: false);
        w.Herd.Stage(AnimalKind.Goat, Vector3.Zero, 0, null);
        w.Herd.Stage(AnimalKind.Hen, Raft.Middle(new(new(1, 0), 0)), 0, null);
        Live(w, 300);
        Assert.Equal(2, w.Herd.All.Count);
        Assert.All(w.Herd.All, k => Assert.True(k.Hungry && k.Due == null));
        Assert.Empty(w.Herd.Eggs);
    }

    [Fact]
    public void Milking_takes_a_moment_and_does_not_lift_her_in_the_same_breath()
    {
        var w = Farm(3, 3);
        w.Herd.Stage(AnimalKind.Goat, new(1.1f, 0, 0), 200, 0);
        var goat = w.Herd.All[0];
        var hold = new Intents(false, Vector2.UnitX, LookY: -0.6f, Work: true);
        w.Step(hold with { Work = false });
        Assert.Equal(goat, w.InReach().Kept);
        Assert.False(w.Touch());
        for (int i = 0; i < 60 * 4; i++) { goat.At = new(1.1f, 0, 0); w.Step(hold); }
        Assert.Equal(1, w.Inventory[Item.Milk]);
        Assert.False(w.HandsFull);
        w.Step(hold with { Work = false });
        for (int i = 0; i < 60; i++) { goat.At = new(1.1f, 0, 0); w.Step(hold); }
        Assert.Equal(goat, w.Herd.Arms);
    }

    [Fact]
    public void Grass_wants_fresh_water_or_rain()
    {
        var w = Farm(3, 3);
        var tray = Tray(w, Raft.Middle(new(new(1, 0), 0)), grown: false);
        w.Inventory.TryTake([(Item.Water, w.Inventory[Item.Water])]);
        int empty = w.Inventory[Item.Bottle];
        Live(w, 3);
        Assert.All(tray.Jobs, j => Assert.Null(j.What));
        Assert.Equal(tray, w.InReach().Fixture);
        Assert.False(w.Use());
        w.Inventory.Add(Item.Water);
        Assert.True(w.Use());
        Assert.Equal(empty + 1, w.Inventory[Item.Bottle]);
        Assert.All(tray.Jobs, j => Assert.True(j.Busy));
        Live(w, World.Seconds(Station.Pasture) + 1);
        Assert.All(tray.Jobs, j => Assert.True(j.Done));
        Assert.False(w.Use());

        foreach (var j in tray.Jobs) j.What = null;
        w.StageWeather(WeatherKind.Storm);
        Live(w, 2);
        Assert.All(tray.Jobs, j => Assert.True(j.Busy));
    }

    [Fact]
    public void When_the_shark_eats_the_floor_the_animal_climbs_on_the_next_one()
    {
        var w = Farm(3, 3);
        w.Herd.Stage(AnimalKind.Goat, Raft.Middle(new(new(2, 2), 0)), 200, null);
        w.Lose(new(2, 2));
        w.Step(Idle);
        Assert.True(OnFloor(w, w.Herd.All[0]));
    }

    [Fact]
    public void Whoever_faints_does_not_lose_the_animal()
    {
        var w = Farm(3, 3);
        w.StageArms(AnimalKind.Goat);
        w.Survival.Health = 0;
        w.Step(Idle);
        Assert.Equal(1, w.Fainted);
        Assert.False(w.HandsFull);
        Assert.Single(w.Herd.All);
    }

    [Fact]
    public void Ashore_it_is_set_free()
    {
        var w = Calm(3);
        w.StageIsland(0, 5);
        w.Step(Idle);
        int before = w.Fauna.Animals.Count(a => a.Kind == AnimalKind.Goat);
        w.StageArms(AnimalKind.Goat);
        Assert.True(w.Touch());
        Assert.Equal(before + 1, w.Fauna.Animals.Count(a => a.Kind == AnimalKind.Goat));
        Assert.Empty(w.Herd.All);
    }

    [Fact]
    public void Swimming_they_stay_in_the_arms()
    {
        var w = Farm(3, 3);
        w.StageArms(AnimalKind.Hen);
        w.StageSwimmer(0, 8);
        Assert.False(w.Touch());
        Assert.True(w.HandsFull);
    }

    [Fact]
    public void The_save_keeps_them_all()
    {
        var w = Farm(4, 4);
        Tray(w, Raft.Middle(new(new(0, 3), 0)));
        w.StageHerd(Raft.Middle(new(new(1, 1), 0)), hungry: true);
        w.StageArms(AnimalKind.Hen);
        Live(w, 20);
        var back = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal(w.Save().ToJson(), back.Save().ToJson());
        Assert.Equal(5, back.Herd.All.Count);
        Assert.Equal(AnimalKind.Hen, back.Herd.Arms!.Kind);
        for (int i = 0; i < 600; i++) { w.Step(Idle); back.Step(Idle); }
        Assert.Equal(w.Save().ToJson(), back.Save().ToJson());
    }

    [Fact]
    public void After_an_omelette_barrels_hold_more()
    {
        int Found(bool lucky)
        {
            var w = Calm(9);
            w.Inventory.Add(Item.Omelette);
            if (lucky) { w.Inventory.Grab(Item.Omelette); w.Consume(w.Inventory, w.Inventory.Hand); }
            int before = w.Inventory.Counts.Values.Sum();
            for (int i = 0; i < 12; i++) w.Collect(new Debris { Id = 9000 + i, Kind = DebrisKind.Barrel });
            return w.Inventory.Counts.Values.Sum() - before;
        }
        Assert.True(Found(true) > Found(false) + 20);
    }
}
