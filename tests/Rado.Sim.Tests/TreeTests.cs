using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class TreeTests
{
    /// <summary>On an island, an axe in hand, one step away from a trunk and looking at it.</summary>
    static (World w, Vector3 look) Before(int tree, Item axe = Item.Axe)
    {
        var w = new World(5);
        w.StageTree(tree);
        w.Inventory.Add(axe);
        Assert.True(w.Inventory.Grab(axe));
        var foot = w.Island.FootOf(tree);
        w.Step(Rich.Idle);
        Assert.True(w.Player.Ashore);
        return (w, new Vector3(foot.X - w.Player.Head.X, -0.3f, foot.Z - w.Player.Head.Z));
    }

    static void Wait(World w) { for (int k = 0; k < 40; k++) w.Step(Rich.Idle); }

    [Theory] [InlineData(Item.Axe, 4)] [InlineData(Item.IronAxe, 2)]
    public void A_palm_falls_after_a_few_strokes_and_gives_wood_leaves_and_nuts(Item axe, int strokes)
    {
        int palm = Island.PalmId + 3; // of the first kind: it bears nuts
        var (w, look) = Before(palm, axe);
        Assert.Equal(palm, w.TreeAhead(look));
        Assert.Null(w.TreeAhead(-look));
        for (int k = 1; k <= strokes; k++)
        {
            Assert.True(w.Chop(look));
            Assert.False(w.Chop(look)); // the arm comes back first
            Assert.Equal(k == strokes, w.Island.IsFelled(palm));
            Wait(w);
        }
        Assert.Equal((4, 4, 2), (w.Inventory[Item.Plank], w.Inventory[Item.Leaf], w.Inventory[Item.Coconut]));
        Assert.Null(w.TreeAhead(look));
        Assert.False(w.Chop(look));
        Assert.Contains(Goal.Tree, w.Goals.Done);
        Assert.True(w.Inventory.InHand.Wear > 0);
        // Nothing is left to bump into, and the save remembers it.
        var foot = w.Island.FootOf(palm);
        Assert.Equal(new Vector2(foot.X, foot.Z), w.Island.Collide(new(foot.X, foot.Z), 0.3f));
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.True(again.Island.IsFelled(palm));
    }

    [Fact]
    public void Trees_grow_back_once_the_raft_is_gone_but_an_open_chest_stays_open()
    {
        int tree = Island.TreeId + 5;
        var (w, look) = Before(tree);
        for (int k = 0; k < 6; k++) { Assert.True(w.Chop(look)); Wait(w); }
        Assert.True(w.Island.IsFelled(tree));
        Assert.Equal((9, 3), (w.Inventory[Item.Plank], w.Inventory[Item.Leaf]));
        w.Island.Take(Island.ChestId, double.MaxValue);
        Assert.True(w.Island.Renew());
        Assert.False(w.Island.IsFelled(tree));
        Assert.True(w.Island.ChestOpen);
        Assert.Equal(0, w.Island.CutOf(tree));
    }

    [Fact]
    public void Bare_hands_and_other_tools_do_nothing_to_a_trunk()
    {
        var (w, look) = Before(Island.PalmId + 3);
        w.Inventory.Add(Item.Spear);
        w.Inventory.Grab(Item.Spear);
        Assert.Null(w.TreeAhead(look));
        Assert.False(w.Chop(look));
        Assert.False(w.Strike(look, spear: true));
        Assert.Equal(0, w.Inventory[Item.Plank]);
    }

    [Fact]
    public void Parrots_leave_a_fallen_palm()
    {
        var (w, _) = Before(Island.PalmId + 3);
        Wait(w);
        foreach (int k in Enumerable.Range(0, w.Island.Palms.Count - 2)) w.Island.Take(Island.PalmId + k, double.MaxValue);
        Rich.Run(w, 60, Rich.Idle);
        var parrots = w.Fauna.Animals.Where(a => a.Kind == AnimalKind.Parrot).ToList();
        Assert.NotEmpty(parrots);
        Assert.True(parrots.Count(a => w.Island.IsFelled(Island.PalmId + a.Crate!.Value)) <= 1);
    }
}
