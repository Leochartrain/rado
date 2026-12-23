using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class WaterTests
{
    static readonly Vector3 Down = Vector3.Normalize(new Vector3(0.9f, -1, 0));

    [Fact]
    public void A_new_castaway_has_a_hook_and_can_make_the_rest_from_what_floats()
    {
        var w = new World(4);
        Assert.Equal([Item.Hook, Item.Water, Item.Potato], Enumerable.Range(0, w.Inventory.Size).Select(w.Inventory.At).Where(p => !p.Empty).Select(p => p.Item));
        var afloat = new HashSet<Item> { Item.Plank, Item.Plastic, Item.Leaf, Item.Rope };
        foreach (var r in new[] { Recipe.Rope, Recipe.Hammer, Recipe.Hook, Recipe.Bottle, Recipe.Purifier, Recipe.Spear, Recipe.Crate })
        {
            Assert.True(w.Knows(r));
            Assert.All(Recipes.Cost(r), c => Assert.Contains(c.item, afloat));
        }
        Assert.All(Recipes.Cost(Piece.Foundation), c => Assert.Contains(c.item, afloat));
    }

    [Fact]
    public void A_bottle_is_filled_over_the_edge_but_not_through_the_deck()
    {
        var w = new World(4);
        w.Inventory.Add(Item.Bottle, 2);
        w.Inventory.Grab(Item.Bottle);
        w.StagePlayer(new Vector3(0, 0, 0));
        w.Step(Rich.Idle);
        Assert.False(w.Dip(-Vector3.UnitY));
        w.StagePlayer(new Vector3(Square.Side * 1.5f - 0.3f, 0, 0));
        w.Step(Rich.Idle);
        Assert.False(w.Dip(-Vector3.UnitY));
        Assert.False(w.Dip(Vector3.UnitX));
        Assert.True(w.Dip(Down));
        Assert.Equal((1, 1), (w.Inventory[Item.Bottle], w.Inventory[Item.SeaWater]));
        // The last one changes in the hand.
        Assert.True(w.Dip(Down));
        Assert.Equal(Item.SeaWater, w.Inventory.InHand.Item);
        Assert.False(w.Dip(Down));
    }

    [Fact]
    public void Sea_water_is_boiled_then_drunk_and_the_bottle_serves_again()
    {
        var w = new World(4);
        w.Inventory.TryTake([(Item.Water, 1)]);
        foreach (var (item, n) in Recipes.Cost(Recipe.Purifier).Append((Item.Plank, 1)).Append((Item.SeaWater, 1))) w.Inventory.Add(item, n);
        Assert.False(w.Serve(Item.SeaWater));
        Assert.True(w.Craft(Recipe.Purifier, new Cell(new(1, 1), 0)));
        w.StagePlayer(new Vector3(1.5f, 0, 0.9f));
        Assert.Equal(Station.Purifier, w.Raft.TileAt(w.InReach().Station!.Value)!.Station);
        Assert.True(w.Use());
        Assert.Equal((0, 0), (w.Inventory[Item.SeaWater], w.Inventory[Item.Plank]));
        Rich.Run(w, 31, Rich.Idle);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.Purified);
        w.StagePlayer(new Vector3(1.5f, 0, 0.9f));
        Assert.True(w.Use());
        Assert.Equal(1, w.Inventory[Item.Water]);
        w.Survival.Thirst = 20;
        Assert.True(w.Serve(Item.Water));
        Assert.Equal(60, w.Survival.Thirst, 0.5f);
        Assert.Equal((1, 0), (w.Inventory[Item.Bottle], w.Inventory[Item.Water]));
    }

    [Fact]
    public void A_full_still_waits_for_a_bottle()
    {
        var w = new World(4);
        w.LearnAll();
        foreach (var (item, n) in Recipes.Cost(Recipe.Still)) w.Inventory.Add(item, n);
        var cell = new Cell(new(1, 1), 0);
        Assert.True(w.Craft(Recipe.Still, cell));
        w.Raft.TileAt(cell)!.StillWater = 2.5f;
        Assert.False(w.CollectStill(cell));
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.NoBottle);
        w.Inventory.Add(Item.Bottle, 1);
        Assert.True(w.CollectStill(cell));
        Assert.Equal((0, 2), (w.Inventory[Item.Bottle], w.Inventory[Item.Water]));
        Assert.Equal(1.5f, w.Raft.TileAt(cell)!.StillWater, 0.01f);
    }

    [Fact]
    public void Drinking_with_a_full_bag_loses_no_bottle()
    {
        var w = new World(4);
        w.Inventory.Add(Item.Water);
        w.Inventory.Add(Item.Stone, 1000);
        w.Survival.Thirst = 10;
        Assert.True(w.Serve(Item.Water));
        Assert.True(w.Serve(Item.Water));
        Assert.Equal(2, w.Inventory[Item.Bottle] + w.Debris.Where(d => d.Content != null).Sum(d => d.Content!.Where(p => p.Item == Item.Bottle).Sum(p => p.Count)));
    }
}
