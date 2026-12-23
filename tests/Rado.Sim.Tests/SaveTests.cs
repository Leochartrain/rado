using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class SaveTests
{
    /// <summary>Plays with throws, reeling, stations and new tiles so that every field is in use.</summary>
    internal static void Play(World w, int from, int steps, bool swim = true)
    {
        for (int i = from; i < from + steps; i++)
        {
            if (w.Hook.State == HookState.Idle && i % 200 == 0)
                w.Hook.Throw(w.Raft.Position + Vector3.UnitY * 1.6f, new Vector3(MathF.Cos(i), 0.1f, MathF.Sin(i)), i % 7 / 7f);
            if (!swim) { w.Step(new Intents(i % 90 < 60, Vector2.UnitX)); continue; }
            w.Step(new Intents(i % 90 < 60, new Vector2(MathF.Cos(i * 0.01f), MathF.Sin(i * 0.01f)), Vector2.UnitY, MathF.Sin(i * 0.003f), i % 400 < 20));
            if (i % 50 == 0) { w.Use(); w.Strike(-Vector3.UnitY, i % 100 == 0); w.TurnSail(new Vector2(1, i % 3)); }
        }
        w.Events.Clear();
    }

    internal static World Busy(int seed)
    {
        var w = new World(seed);
        w.StageRiches(90);
        w.LearnAll();
        w.Craft(Recipe.Still); w.Craft(Recipe.ReinforcedHook);
        w.Craft(Recipe.Spear); w.Craft(Recipe.Paddle); w.Craft(Recipe.Sail); w.Craft(Recipe.Flippers);
        foreach (var s in new Spot[]
        {
            new(Piece.Foundation, new(-1, 0)), new(Piece.Foundation, new(-2, 0)), new(Piece.Foundation, new(-3, 0)), new(Piece.Wall, new(-1, 0), 0, 2),
            new(Piece.Stairs, new(-3, 0), 0, 0), new(Piece.Floor, new(-2, 0), 1), new(Piece.Roof, new(-1, 0), 1), new(Piece.Door, new(-2, 0), 1, 1), new(Piece.Armor, new(-1, 0)), new(Piece.Net, new(2, 0)), new(Piece.Net, new(2, 1)),
        }) Assert.True(w.Build(s), s.ToString());
        Assert.True(w.Craft(Recipe.Smelter, new Cell(new(-2, 0), 1)));
        return w;
    }

    /// <summary>Written by the game as it was, with a net on the deck and a plank on the hook.</summary>
    [Fact]
    public void Version_10_save_gets_the_price_of_its_net_back()
    {
        var w = Open("save-v10.json");
        int All(Item i) => w.Inventory[i] + w.Raft.Fixtures.Sum(f => f.Store?[i] ?? 0);
        Assert.Equal((52, 77, 82), (All(Item.Plank), All(Item.Rope), All(Item.Nail)));
        Assert.DoesNotContain(w.Raft.AllTiles(), t => t.tile.Net);
        Assert.Equal(3, w.Raft.Fixtures.Count(f => f.Station != Station.Chest));
        Assert.All(w.Raft.Fixtures, f => Assert.True(w.Raft.TileAt(f.Cell) is { Net: false })); // each on the square it had
        Assert.Equal(HookState.Idle, w.Hook.State);
        Assert.True(w.Hook.Reinforced);
        Assert.DoesNotContain(w.Debris, d => d.Hooked);
        Play(w, 0, 3000);
    }

    [Fact]
    public void Version_7_save_still_opens_with_its_blue_shark()
    {
        var w = Open("save-v7.json");
        Assert.Equal(SharkKind.Blue, w.Shark.Kind);
        Assert.True(w.Raft.Tiles.Count > 1);
        Play(w, 0, 3000);
    }

    [Fact]
    public void Version_6_save_still_opens_and_knows_what_was_done()
    {
        var w = Open("save-v6.json");
        Assert.True(w.Island.Burning > 0);
        Assert.Superset(new HashSet<Goal> { Goal.Planks, Goal.Spear, Goal.Hammock, Goal.Ashore, Goal.Hearth }, w.Goals.Done.ToHashSet());
        Assert.Contains(Goal.Hammer, w.Goals.Done);
        Assert.Equal(Goal.Still, w.Goals.Next);
        Play(w, 0, 3000);
    }

    [Fact]
    public void Version_4_save_still_opens()
    {
        var w = Open("save-v4.json");
        Assert.True(w.HasSpear && w.HasPaddle);
        Assert.True(w.Knows(Recipe.Smelter) && w.Knows(Recipe.ReinforcedHook) && !w.Knows(Recipe.AirFlask));
        Assert.Contains(w.Raft.Fixtures, f => f.Station == Station.Smelter);
        Play(w, 0, 3000);
    }

    [Fact]
    public void Version_3_save_still_opens()
    {
        var w = Open("save-v3.json");
        Assert.True(w.HasSpear);
        Play(w, 0, 3000);
        Assert.Equal(8, w.Fauna.Animals.Count);
    }

    [Fact]
    public void Version_2_save_still_opens()
    {
        var w = Open("save-v2.json");
        Assert.True(w.Inventory[Item.Plank] > 0);
        Assert.DoesNotContain(w.Debris, d => d.Kind == DebrisKind.SunkBarrel != d.Depth > 0);
        Play(w, 0, 3000);
    }

    static World Open(string fixture) => new(SaveData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", fixture))));

    [Fact]
    public void Version_1_save_still_opens()
    {
        var w = Open("save-v1.json");
        Assert.True(w.Hook.Reinforced);
        Assert.True(w.Inventory[Item.Leaf] > 0);
        Play(w, 0, 3000);
        Assert.Equal(SaveData.CurrentVersion, w.Save().Version);
        Assert.Equal(8, w.Fauna.Animals.Count);
    }

    [Theory]
    [InlineData("")] [InlineData("{}")] [InlineData("[1]")] [InlineData("null")] [InlineData("{\"Version\":1}")] [InlineData("{\"Version\":\"x\"}")]
    [InlineData("{\"Version\":999}")] [InlineData("{\"Version\":0}")]
    public void Unusable_files_are_refused_cleanly(string json) => Assert.Throws<SaveException>(() => SaveData.FromJson(json));

    [Fact]
    public void Truncated_or_gutted_files_are_refused_cleanly()
    {
        string json = Busy(1).Save().ToJson();
        for (int cut = 0; cut < json.Length; cut += 97) Assert.Throws<SaveException>(() => SaveData.FromJson(json[..cut]));
        foreach (var part in new[] { "Raft", "Hook", "Debris", "Bag", "Worn", "Weather", "Animals", "Player", "Shark" })
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            node[part] = null;
            Assert.Throws<SaveException>(() => SaveData.FromJson(node.ToJsonString()));
        }
    }
}

// Its own class: xUnit runs classes in parallel.
public class HookedSaveTests
{
    [Fact]
    public void Save_covers_a_hooked_debris()
    {
        var w = SaveTests.Busy(3);
        for (int i = 0; i < 200000 && w.Hook.Caught.Count == 0; i += 10) SaveTests.Play(w, i, 10, swim: false);
        Assert.NotEmpty(w.Hook.Caught);
        var r = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal(w.Hook.Caught, r.Hook.Caught);
        Assert.All(r.Hook.Caught, id => Assert.True(r.Debris.Single(d => d.Id == id).Hooked));
    }
}

public static class Reload
{
    public static void Check(int seed, int before)
    {
        var original = SaveTests.Busy(seed);
        SaveTests.Play(original, 0, before);
        string json = original.Save().ToJson();
        var reloaded = new World(SaveData.FromJson(json));
        Assert.Equal(json, reloaded.Save().ToJson());
        SaveTests.Play(original, before, 6000);
        SaveTests.Play(reloaded, before, 6000);
        Assert.Equal(original.Save().ToJson(), reloaded.Save().ToJson());
    }
}

public class ReloadTestsA { [Fact] public void Reloaded_game_continues_exactly_like_the_original() => Reload.Check(1, 5000); }
public class ReloadTestsB { [Fact] public void Reloaded_game_continues_exactly_like_the_original() => Reload.Check(2, 7321); }
public class ReloadTestsC { [Fact] public void Reloaded_game_continues_exactly_like_the_original() => Reload.Check(3, 130); }
