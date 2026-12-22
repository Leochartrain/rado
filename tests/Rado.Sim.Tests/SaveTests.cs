using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class SaveTests
{
    /// <summary>Plays with throws, reeling, stations and new tiles so that every field is in use.</summary>
    static void Play(World w, int from, int steps)
    {
        for (int i = from; i < from + steps; i++)
        {
            if (w.Hook.State == HookState.Idle && i % 200 == 0)
                w.ThrowHook(w.Raft.Position + Vector3.UnitY * 1.6f, new Vector3(MathF.Cos(i), 0.1f, MathF.Sin(i)), i % 7 / 7f);
            w.Step(new Intents(i % 90 < 60, Vector2.UnitX));
        }
        w.Events.Clear();
    }

    static World Busy(int seed)
    {
        var w = new World(seed);
        foreach (var i in Enum.GetValues<Item>()) w.Inventory.Add(i, 20);
        w.Craft(Recipe.SolarStill); w.Craft(Recipe.Net); w.Craft(Recipe.ReinforcedHook);
        w.Build(new Hex(-1, 0));
        return w;
    }

    [Theory]
    [InlineData(1, 5000)] [InlineData(2, 7321)] [InlineData(3, 130)]
    public void Reloaded_game_continues_exactly_like_the_original(int seed, int before)
    {
        var original = Busy(seed);
        Play(original, 0, before);
        string json = original.Save().ToJson();
        var reloaded = new World(SaveData.FromJson(json));
        Assert.Equal(json, reloaded.Save().ToJson());
        Play(original, before, 6000);
        Play(reloaded, before, 6000);
        Assert.Equal(original.Save().ToJson(), reloaded.Save().ToJson());
    }

    [Fact]
    public void Save_covers_a_hooked_debris()
    {
        var w = Busy(3);
        for (int i = 0; i < 200000 && w.Hook.State != HookState.Hooked; i += 10) Play(w, i, 10);
        Assert.Equal(HookState.Hooked, w.Hook.State);
        var r = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.True(r.Debris.Single(d => d.Id == r.Hook.DebrisId).Hooked);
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
        foreach (var part in new[] { "Raft", "Hook", "Debris", "Items" })
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            node[part] = null;
            Assert.Throws<SaveException>(() => SaveData.FromJson(node.ToJsonString()));
        }
    }
}
