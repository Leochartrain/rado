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
                w.ThrowHook(w.Raft.Position + Vector3.UnitY * 1.6f, new Vector3(MathF.Cos(i), 0.1f, MathF.Sin(i)), i % 7 / 7f);
            if (!swim) { w.Step(new Intents(i % 90 < 60, Vector2.UnitX)); continue; }
            w.Step(new Intents(i % 90 < 60, new Vector2(MathF.Cos(i * 0.01f), MathF.Sin(i * 0.01f)), Vector2.UnitY, MathF.Sin(i * 0.003f), i % 400 < 20));
            if (i % 50 == 0) { w.Use(); w.Strike(-Vector3.UnitY, i % 100 == 0); }
        }
        w.Events.Clear();
    }

    internal static World Busy(int seed)
    {
        var w = new World(seed);
        foreach (var i in Enum.GetValues<Item>()) w.Inventory.Add(i, 20);
        w.Craft(Recipe.SolarStill); w.Craft(Recipe.Net); w.Craft(Recipe.ReinforcedHook);
        w.Craft(Recipe.Spear);
        w.Build(new Hex(-1, 0));
        return w;
    }

    [Fact]
    public void Version_1_save_still_opens()
    {
        var w = new World(SaveData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "save-v1.json"))));
        Assert.True(w.Hook.Reinforced);
        Assert.True(w.Inventory[Item.Canvas] > 0);
        Play(w, 0, 3000);
        Assert.Equal(SaveData.CurrentVersion, w.Save().Version);
        Assert.Equal(6, w.Fauna.Animals.Count);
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
        foreach (var part in new[] { "Raft", "Hook", "Debris", "Items", "Weather", "Animals", "Player", "Shark" })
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
        for (int i = 0; i < 200000 && w.Hook.State != HookState.Hooked; i += 10) SaveTests.Play(w, i, 10, swim: false);
        Assert.Equal(HookState.Hooked, w.Hook.State);
        var r = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.True(r.Debris.Single(d => d.Id == r.Hook.DebrisId).Hooked);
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
