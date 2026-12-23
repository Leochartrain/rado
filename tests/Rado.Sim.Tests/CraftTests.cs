using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class CraftTests
{
    static readonly Intents Idle = new(false, Vector2.UnitX);

    static World Rich(int seed, int n = 60)
    {
        var w = new World(seed);
        w.Weather.Left = 9999;
        (w.Shark.State, w.Shark.Timer, w.Shark.RaftIn) = (SharkState.Flee, 9999, 9999);
        w.StageRiches(n);
        return w;
    }

    static Fixture Put(World w, Recipe r)
    {
        var cell = new Cell(new Square(-1, 0), 0);
        if (w.Raft.TileAt(cell) == null) Assert.True(w.Build(new Spot(Piece.Foundation, cell.Square)));
        Assert.True(w.Craft(r, cell));
        w.Player.PutOnDeck(cell.Square.ToLocal());
        return w.Raft.On(cell);
    }

    [Fact]
    public void The_desk_opens_recipes_once_everything_they_need_is_understood()
    {
        var w = Rich(1);
        Assert.False(w.Craft(Recipe.DiveLamp));
        Assert.False(w.Study(Item.Gear)); // no desk
        Put(w, Recipe.Desk);
        int gears = w.Inventory[Item.Gear];
        Assert.True(w.Study(Item.Gear));
        Assert.Equal(gears - 1, w.Inventory[Item.Gear]);
        Assert.False(w.Study(Item.Gear));
        Assert.False(w.Study(Item.Plank)); // nothing to learn from a plank
        Assert.False(w.Knows(Recipe.DiveLamp));
        w.Events.Clear();
        Assert.True(w.Study(Item.Glass));
        Assert.Contains(w.Events, e => e is { Kind: GameEventKind.Learned, Recipe: Recipe.DiveLamp });
        Assert.True(w.Craft(Recipe.DiveLamp));
        Assert.True(w.HasTool(Recipe.DiveLamp));
    }

    [Fact]
    public void Nothing_locked_is_needed_to_unlock_it()
    {
        // From known recipes, sea and wrecks, every study material can be had without the recipe it opens.
        var known = Enum.GetValues<Recipe>().Where(r => Recipes.Study(r).Count == 0).ToHashSet();
        var have = new HashSet<Item> { Item.Plank, Item.Plastic, Item.Leaf, Item.Scrap, Item.Potato, Item.Beet, Item.Stone, Item.Sand, Item.Clay, Item.Seaweed, Item.MetalOre, Item.CopperOre, Item.Gear, Item.Coin, Item.Coconut, Item.Banana, Item.Milk, Item.Crab, Item.SharkMeat, Item.Jaw, Item.BoarMeat, Item.Leather, Item.Egg };
        for (int k = 0; k < 12; k++)
        {
            foreach (var r in Enum.GetValues<Recipe>().Where(r => Recipes.Study(r).All(have.Contains))) known.Add(r);
            foreach (var r in known.Where(r => Recipes.Cost(r).All(c => have.Contains(c.item))).ToList())
            {
                if (Recipes.Makes(r) is var (item, _)) have.Add(item);
                if (r == Recipe.Rod) have.Add(Item.Fish);
                if (r == Recipe.Bottle) have.Add(Item.SeaWater);
                foreach (var (raw, made) in Recipes.Turns(Recipes.Places(r))) if (have.Contains(raw)) have.Add(made);
            }
        }
        Assert.Equal(Enum.GetValues<Recipe>().Length, known.Count);
        Assert.Equal(Enum.GetValues<Item>().Length, have.Count);
    }

    [Theory] [InlineData(3)] [InlineData(4)]
    public void Fishing_rewards_a_quick_hand(int seed)
    {
        var w = Rich(seed);
        Assert.False(w.Fishing.Cast(Vector3.UnitX, 0.5f)); // no rod
        w.Craft(Recipe.Rod);
        Assert.True(w.Fishing.Cast(new Vector3(1, -0.3f, 0), 0.5f));
        var l = w.Raft.WorldToLocal(w.Fishing.Float);
        Assert.False(w.Raft.Tiles.ContainsKey(Square.FromLocal(l.X, l.Z)));
        int fish = w.Inventory[Item.Fish] + w.Inventory[Item.Seaweed];
        // Too early: nothing.
        w.Fishing.Pull();
        Assert.Equal(fish, w.Inventory[Item.Fish] + w.Inventory[Item.Seaweed]);
        w.Fishing.Cast(Vector3.UnitX, 0.5f);
        int waited = 0;
        while (w.Fishing.State == LineState.Waiting && waited++ < 60 * 20) w.Step(Idle);
        Assert.Equal(LineState.Biting, w.Fishing.State);
        w.Fishing.Pull();
        Assert.Equal(fish + 1, w.Inventory[Item.Fish] + w.Inventory[Item.Seaweed]);
        // Too late: it is gone, and the line keeps waiting.
        w.Fishing.Cast(Vector3.UnitX, 0.5f);
        w.Fishing.Timer = 0;
        w.Step(Idle);
        Assert.Equal(LineState.Biting, w.Fishing.State);
        for (int i = 0; i < 60 * (Fishing.Window + 0.2f); i++) w.Step(Idle);
        Assert.Equal(LineState.Waiting, w.Fishing.State);
    }

    [Theory] [InlineData(Recipe.Grill, Item.GrilledFish, 26, 1)] [InlineData(Recipe.Planter, Item.Potato, 262, 3)]
    public void Grill_and_planter_turn_time_into_food(Recipe station, Item gives, int seconds, int count)
    {
        var w = Rich(5);
        w.Fauna.Animals.Clear();
        var tile = Put(w, station);
        if (station == Recipe.Grill) w.Inventory.TryTake([(Item.Potato, w.Inventory[Item.Potato])]);
        int before = w.Inventory[gives], feed = w.Inventory[World.Feeds(tile.Station)];
        Assert.True(w.Use());
        Assert.Equal(feed - 1, w.Inventory[World.Feeds(tile.Station)]);
        // The grill has room for a second one; then nothing more until it is ready.
        for (int k = 1; k < tile.Jobs.Count; k++) Assert.True(w.Use());
        Assert.False(w.Use());
        for (int i = 0; i < 60 * seconds; i++) { foreach (var a in w.Fauna.Animals) if (a.Kind == AnimalKind.Gull) a.State = AnimalState.Away; w.Step(Idle); }
        Assert.True(tile.Jobs.All(j => j.Done));
        int ready = w.Inventory[gives];
        Assert.True(w.Use());
        Assert.Equal(ready + count * tile.Jobs.Count, w.Inventory[gives]);
        Assert.True(tile.Jobs.All(j => j.What == null));
    }

    [Fact]
    public void A_coconut_from_the_island_grows_aboard()
    {
        var w = Rich(5);
        var tile = Put(w, Recipe.Planter);
        foreach (var i in new[] { Item.Potato, Item.Beet, Item.Banana }) w.Inventory.TryTake([(i, w.Inventory[i])]);
        Assert.True(w.Use());
        Assert.Equal(Item.Coconut, tile.Jobs[0].What);
        Assert.Equal(Item.Coconut, new World(SaveData.FromJson(w.Save().ToJson())).Raft.All(Station.Planter).Single().Jobs[0].What);
    }

    [Fact]
    public void Cooked_food_is_worth_the_trouble_and_raw_fish_is_not()
    {
        foreach (var (raw, made) in Recipes.Cooking) Assert.True(Recipes.Meal(made)!.Value.hunger > (Recipes.Meal(raw)?.hunger ?? 0) + 10);
        var w = Rich(6, 1);
        w.Survival.Hunger = 10;
        Assert.True(w.Serve(Item.Fish));
        Assert.InRange(w.Survival.Health, 93, 95);
        Assert.False(w.Serve(Item.Stone));
    }

    [Fact]
    public void Diving_gear_gives_more_air_and_speed()
    {
        float Swum(bool gear, out float breath)
        {
            var w = Rich(7);
            w.LearnAll();
            if (gear) { Assert.True(w.Craft(Recipe.Flippers)); Assert.True(w.Craft(Recipe.AirFlask)); }
            w.StageDive(20, 80, 4);
            var from = w.Player.Head;
            for (int i = 0; i < 60 * 5; i++) w.Step(new Intents(false, Vector2.UnitX, Vector2.UnitY));
            breath = w.Survival.Breath;
            return Vector3.Distance(from, w.Player.Head);
        }
        float bare = Swum(false, out float b0), geared = Swum(true, out float b1);
        Assert.InRange(geared / bare, 1.25f, 1.5f);
        Assert.InRange((100 - b0) / (100 - b1), 2.8f, 3.2f);
    }

    [Fact]
    public void Bait_sends_the_shark_away_from_a_bitten_raft()
    {
        var w = new World(8);
        w.Inventory.Add(Item.Bait);
        w.Shark.RaftIn = 1;
        for (int k = 0; k < 60 * 90 && w.Shark.State != SharkState.Bite; k++) w.Step(Idle);
        Assert.Equal(SharkState.Bite, w.Shark.State);
        Assert.True(w.Serve(Item.Bait));
        Assert.False(w.Serve(Item.Bait));
        Assert.Equal(SharkState.Flee, w.Shark.State);
        Assert.True(w.Shark.RaftIn > 400);
    }

    [Fact]
    public void A_gull_nearby_does_not_take_the_use_key_from_the_station_underfoot()
    {
        var w = Rich(9);
        var sail = Put(w, Recipe.Sail);
        w.Step(Idle); // the birds arrive
        var gull = w.Fauna.Animals.First(a => a.Kind == AnimalKind.Gull);
        (gull.State, gull.Perch) = (AnimalState.OnRaft, w.Player.Feet + new Vector3(1.2f, 0, 0));
        Assert.True(w.Use());
        Assert.True(sail.Open);
        Assert.Equal(0, gull.Fed);
        // Closer to the bird than to the mast: it is fed.
        gull.Perch = w.Player.Feet + new Vector3(0.9f, 0, 0);
        w.Player.PutOnDeck(w.Player.OnRaft + new Vector2(0.6f, 0));
        Assert.True(w.Use());
        Assert.Equal(1, gull.Fed);
    }
}

public class GoalTests
{
    [Fact]
    public void Goals_are_reached_once_in_any_order_and_survive_a_save()
    {
        var w = new World(3);
        var idle = new Intents(false, Vector2.UnitX);
        Assert.Equal(Goal.Planks, w.Goals.Next);
        w.StageRiches(30);
        Assert.True(w.Craft(Recipe.Grill, new Cell(new Square(1, 0), 0)));
        for (int k = 0; k < 60; k++) w.Step(idle);
        Assert.Equal([Goal.Planks, Goal.Grill], w.Goals.Done.Order());
        Assert.Equal(Goal.Hammer, w.Goals.Next);
        Assert.Equal(2, w.Events.Count(e => e.Kind == GameEventKind.GoalReached));
        w.Inventory.TryTake([(Item.Plank, w.Inventory[Item.Plank])]);
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        for (int k = 0; k < 60; k++) again.Step(idle);
        Assert.Equal(w.Goals.Done.Order(), again.Goals.Done.Order());
        Assert.DoesNotContain(again.Events, e => e.Kind == GameEventKind.GoalReached);
    }
}

public class CompassTests
{
    [Fact]
    public void Only_a_compass_tells_where_land_is()
    {
        var w = new World(3);
        Assert.Null(w.LandAt);
        w.StageRiches(30);
        Assert.False(w.Craft(Recipe.Compass)); // to be studied first
        w.LearnAll();
        Assert.True(w.Craft(Recipe.Compass));
        Assert.Equal(w.Island.Centre, w.LandAt);
        w.StageIsland(0, 4);
        w.Step(new Intents(false, Vector2.UnitX));
        Assert.Null(w.LandAt);
    }
}
