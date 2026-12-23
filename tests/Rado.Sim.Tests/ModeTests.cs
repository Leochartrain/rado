using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class ModeTests
{
    static readonly Intents Up = new(false, Vector2.UnitX, Up: true), Down = new(false, Vector2.UnitX, Down: true);

    static int Attacks(World w, float seconds)
    {
        int n = 0;
        for (int k = 0; k < seconds * 60; k++)
        {
            w.Step(Rich.Idle);
            while (w.Events.TryDequeue(out var e)) if (e.Kind is GameEventKind.SharkComes or GameEventKind.SharkStalks or GameEventKind.SharkBites or GameEventKind.PlayerBitten) n++;
        }
        return n;
    }

    [Fact]
    public void In_peaceful_waters_the_shark_only_goes_round()
    {
        foreach (var mode in Enum.GetValues<Mode>())
        {
            var w = Rich.Deck(1, 4);
            w.Play(mode);
            w.Shark.RaftIn = 5;
            Assert.Equal(mode == Mode.Survival, Attacks(w, 60) > 0);
            var swimmer = Rich.Player(2);
            swimmer.Play(mode);
            swimmer.StageSwimmer(0, 9);
            Assert.Equal(mode == Mode.Survival, Attacks(swimmer, 40) > 0);
        }
        // Calmed in the middle of an attack.
        var bitten = Rich.Deck(1, 4);
        bitten.Shark.RaftIn = 1;
        while (bitten.Shark.State != SharkState.Bite) bitten.Step(Rich.Idle);
        bitten.Play(Mode.Peaceful);
        bitten.Events.Clear();
        Assert.Equal(0, Attacks(bitten, 1));
        Assert.Equal(SharkState.Flee, bitten.Shark.State);
    }

    [Fact]
    public void Creative_play_is_free_and_without_needs()
    {
        var w = new World(3);
        w.Play(Mode.Creative);
        (w.Survival.Hunger, w.Survival.Thirst, w.Survival.Health) = (1, 1, 1);
        var bag = w.Inventory.Save();
        for (int q = 2; q < 6; q++) Assert.True(w.Build(new Spot(Piece.Foundation, new Square(q, 0))));
        Assert.True(w.Craft(Recipe.Smelter, new Cell(new(4, 0), 0)));
        Assert.True(w.Dismantle(w.Raft.Fixtures.Single()));
        Assert.True(w.Dismantle(new Spot(Piece.Foundation, new Square(5, 0))));
        Assert.Equal(bag, w.Inventory.Save());
        foreach (var r in Enum.GetValues<Recipe>()) Assert.True(w.Knows(r));
        Assert.True(w.Craft(Recipe.IronAxe));
        Assert.True(w.Inventory.Grab(Item.IronAxe));
        for (int k = 0; k < 500; k++) w.WearOut(Item.IronAxe);
        Assert.Equal(1, w.Inventory[Item.IronAxe]);
        Rich.Run(w, 60, Rich.Idle);
        Assert.Equal((100, 100, 100), (w.Survival.Hunger, w.Survival.Thirst, w.Survival.Health));
        Assert.Equal(Mode.Creative, new World(SaveData.FromJson(w.Save().ToJson())).Mode);
        // Back to a harder life: prices and needs return.
        w.Play(Mode.Survival);
        Rich.Run(w, 1, Rich.Idle);
        Assert.True(w.Survival.Hunger < 100);
        Assert.False(w.Craft(Recipe.Smelter, new Cell(new(4, 0), 0)));
    }

    static void TwiceUp(World w)
    {
        w.Step(Up); w.Step(Up); w.Step(Rich.Idle); w.Step(Rich.Idle); w.Step(Up); w.Step(Rich.Idle);
    }

    [Fact]
    public void Creative_players_fly_and_come_down_anywhere()
    {
        var w = Rich.Deck(4, 5);
        w.StagePlayer(new(3, 0, 0));
        TwiceUp(w);
        Assert.False(w.Player.Flying); // not in survival
        Rich.Run(w, 2, Rich.Idle);
        w.Play(Mode.Creative);
        TwiceUp(w);
        Assert.True(w.Player.Flying);
        Rich.Run(w, 2, Up);
        Assert.InRange(w.Player.Feet.Y, 4, 9);
        var over = w.Player.OnRaft;
        // The raft drifts, and the flyer with it.
        Rich.Run(w, 20, Rich.Idle);
        Assert.True(w.Player.Flying && Vector2.Distance(over, w.Player.OnRaft) < 1.2f, $"{over} {w.Player.OnRaft}");
        // One builds from up there.
        Assert.True(w.Player.Aboard);
        Rich.Run(w, 6, Down);
        Assert.False(w.Player.Flying);
        Assert.True(w.Player.Aboard);
        Assert.Equal(0, w.Player.Feet.Y, 0.01f);
        // Onto the sea.
        TwiceUp(w);
        Rich.Run(w, 1, Up);
        Rich.Run(w, 6, new(false, Vector2.UnitY, new(0, 1)));
        Assert.True(w.Player.Flying);
        Rich.Run(w, 8, Down);
        Assert.True(w.Player.Swimming);
        Assert.False(w.Player.Flying);
        // Out of the water, and onto the island. Not from the depths.
        TwiceUp(w);
        Assert.True(w.Player.Swimming);
        Rich.Run(w, 12, Up);
        Rich.Run(w, 1, Rich.Idle);
        TwiceUp(w);
        Assert.True(w.Player.Flying);
        Rich.Run(w, 3, Up);
        for (int k = 0; k < 60 * 90 && w.Island.HeightAt(w.Player.Head.X, w.Player.Head.Z) < 1; k++)
            w.Step(new(false, Vector2.Normalize(w.Island.Centre - new Vector2(w.Player.Head.X, w.Player.Head.Z)), new(0, 1)));
        Assert.True(w.Player.Flying);
        float high = w.Player.Ground.Y;
        TwiceUp(w); // lets go: a fall
        Assert.True(w.Player.Ashore);
        Assert.True(w.Player.Ground.Y > high - 1);
        Rich.Run(w, 6, Rich.Idle);
        Assert.Equal(w.Island.HeightAt(w.Player.Ground.X, w.Player.Ground.Z), w.Player.Ground.Y, 0.05f);
    }
}
