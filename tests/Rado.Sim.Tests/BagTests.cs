using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class BagTests
{
    static Inventory Bag(bool pack = false) => World.Bag(() => pack);

    [Fact]
    public void Things_pile_up_then_overflow()
    {
        var b = Bag();
        Assert.Equal(0, b.Add(Item.Plank, 45));
        Assert.Equal(45, b[Item.Plank]);
        // In the pockets, twenty to a square.
        Assert.Equal((20, 20, 5), (b.At(10).Count, b.At(11).Count, b.At(12).Count));
        Assert.Equal(455, b.RoomFor(Item.Plank));
        Assert.Equal(45, b.Add(Item.Plank, 500));
        Assert.Equal(0, b.RoomFor(Item.Plank));
        Assert.Equal(1, b.Add(Item.Leaf));
        Assert.Equal(200, Bag(pack: true).RoomFor(Item.Leaf) - Bag().RoomFor(Item.Leaf));
    }

    [Fact]
    public void Food_and_tools_go_to_the_bar_and_materials_are_taken_from_the_pockets_first()
    {
        var b = Bag();
        b.Add(Item.Potato, 3); b.Add(Item.Spear); b.Add(Item.Stone, 2);
        Assert.Equal((Item.Potato, Item.Spear, Item.Stone), (b.At(0).Item, b.At(1).Item, b.At(10).Item));
        Inventory.Move(b, 10, b, 5, 1);
        Assert.True(b.TryTake([(Item.Stone, 1)]));
        Assert.True(b.At(10).Empty);
        Assert.Equal(1, b.At(5).Count);
        Assert.False(b.TryTake([(Item.Stone, 1), (Item.Potato, 9)]));
        Assert.Equal((1, 3), (b[Item.Stone], b[Item.Potato]));
    }

    [Fact]
    public void Dragging_merges_splits_and_swaps_without_losing_anything()
    {
        var (b, chest) = (Bag(), new Inventory(10));
        b.Add(Item.Plank, 30); b.Add(Item.Hook);
        Assert.True(Inventory.Move(b, 10, chest, 3, 8));     // some of a pile
        Assert.Equal((12, 8), (b.At(10).Count, chest.At(3).Count));
        Assert.True(Inventory.Move(b, 11, chest, 3, 10));    // on top of it
        Assert.Equal(18, chest.At(3).Count);
        Assert.True(Inventory.Move(b, 10, chest, 3, 12));    // only two fit
        Assert.Equal((10, 20), (b.At(10).Count, chest.At(3).Count));
        Assert.False(Inventory.Move(b, 10, chest, 3, 1));
        Assert.True(Inventory.Move(b, 0, chest, 3, 1));      // exchange
        Assert.Equal((Item.Plank, Item.Hook), (b.At(0).Item, chest.At(3).Item));
        Assert.False(Inventory.Move(b, 10, chest, 3, 4));    // half a pile cannot be exchanged
        Assert.False(Inventory.Move(b, 0, b, 30, 1));        // no backpack
        Assert.Equal(30, b[Item.Plank] + chest[Item.Plank]);
        Assert.Equal(1, b[Item.Hook] + chest[Item.Hook]);
    }

    [Fact]
    public void Any_mess_of_moves_keeps_the_count()
    {
        var rng = new Random(4);
        var (b, chest) = (Bag(true), new Inventory(20));
        foreach (var i in Items.Loose.Take(9)) b.Add(i, 33);
        foreach (var g in new[] { Item.Hook, Item.Spear, Item.Hammer }) b.Add(g);
        string Sum() => string.Join(",", b.Counts.Concat(chest.Counts).GroupBy(c => c.Key).OrderBy(g => g.Key).Select(g => $"{g.Key}{g.Sum(c => c.Value)}"));
        string before = Sum();
        for (int k = 0; k < 5000; k++)
        {
            var (from, to) = (rng.Next(2) == 0 ? b : chest, rng.Next(2) == 0 ? b : chest);
            switch (rng.Next(4))
            {
                case 0: Inventory.Send(from, rng.Next(from.Size), to); break;
                case 1 when k % 50 == 0: from.Sort(); break;
                default: Inventory.Move(from, rng.Next(from.Size), to, rng.Next(to.Size), rng.Next(1, 25)); break;
            }
            for (int s = 0; s < b.Size; s++) Assert.InRange(b.At(s).Count, 0, Items.Stack(b.At(s).Item));
        }
        Assert.Equal(before, Sum());
    }

    [Fact]
    public void A_tool_breaks_after_its_uses_and_a_spare_takes_over()
    {
        var b = Bag();
        b.Add(Item.Spear); b.Add(Item.Spear);
        b.Hand = 1;
        for (int k = 1; k < Items.Uses(Item.Spear); k++) Assert.False(b.WearOut(Item.Spear));
        Assert.True(b.WearOut(Item.Spear));
        Assert.True(b.At(1).Empty);
        Assert.Equal(0, b.At(0).Wear);
        Assert.False(b.WearOut(Item.Hammer));
    }

    [Fact]
    public void Diving_gear_and_the_backpack_are_worn_at_once()
    {
        var w = Rich.Player(2);
        Assert.True(w.Craft(Recipe.Backpack));
        Assert.True(w.Craft(Recipe.Flippers));
        Assert.True(w.Wears(Item.Backpack) && w.Wears(Item.Flippers));
        Assert.True(w.Inventory.IsOpen(Inventory.BarRoom + Inventory.PocketRoom));
        Assert.True(Inventory.Move(w.Worn, 3, w.Inventory, 6, 1));
        Assert.False(w.Wears(Item.Flippers));
        Assert.True(w.Has(Item.Flippers));
        Assert.False(Inventory.Move(w.Inventory, 6, w.Worn, 0, 1)); // not on the head
        Assert.True(Inventory.Send(w.Inventory, 6, w.Worn));
        Assert.True(w.Wears(Item.Flippers));
    }

    /// <summary>Bricks in every square but the first ones.</summary>
    static void Fill(World w, params Pile?[] first)
    {
        w.Inventory.Load([.. first]);
        while (w.Inventory.RoomFor(Item.Brick) > 0) w.Inventory.Add(Item.Brick, 20);
        w.Events.Clear();
    }

    [Fact]
    public void With_a_full_bag_what_floats_stays_in_the_water()
    {
        var w = new World(8);
        Fill(w);
        var d = w.Debris.First(d => d.Kind == DebrisKind.Leaf);
        d.Hooked = true;
        Assert.False(w.Collect(d));
        Assert.Contains(d, w.Debris);
        Assert.False(d.Hooked);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.BagFull);
        // One square free: a barrel gives one kind of thing, the rest floats on as a bundle.
        w.Inventory.TakeAt(24, 20);
        var barrel = w.Debris.First(d => d.Kind == DebrisKind.Barrel);
        Assert.True(w.Collect(barrel));
        Assert.Equal(DebrisKind.Bundle, barrel.Kind);
        int left = barrel.Content!.Sum(p => p.Count);
        Assert.True(left > 0);
        w.Inventory.TryTake([(Item.Brick, 200)]);
        var before = w.Inventory.Counts.Values.Sum();
        Assert.True(w.Collect(barrel));
        Assert.Equal(before + left, w.Inventory.Counts.Values.Sum());
        Assert.DoesNotContain(barrel, w.Debris);
    }

    [Fact]
    public void Thrown_overboard_it_floats_beside_the_raft_and_can_be_taken_back()
    {
        var w = new World(8);
        w.Debris.Clear();
        w.Step(Rich.Idle);
        w.Debris.Clear();
        w.Inventory.Add(Item.Plank, 5);
        int planks = w.Inventory[Item.Plank];
        int at = Enumerable.Range(0, 25).First(s => w.Inventory.At(s) is { Count: > 0, Item: Item.Plank });
        Assert.True(w.Discard(w.Inventory, at, 3));
        var bundle = Assert.Single(w.Debris);
        var l = w.Raft.WorldToLocal(bundle.Position);
        Assert.InRange(w.Raft.DistanceTo(new(l.X, l.Z)), 0.3f, 1.2f);
        Assert.Equal(planks - 3, w.Inventory[Item.Plank]);
        Rich.Run(w, 1, Rich.Idle);
        Assert.True(w.Collect(bundle));
        Assert.Equal(planks, w.Inventory[Item.Plank]);
    }

    [Fact]
    public void Chests_keep_things_and_are_not_taken_apart_full()
    {
        var w = Rich.Deck(3, 3);
        var cell = new Cell(new Square(2, 0), 0);
        Assert.True(w.Craft(Recipe.Chest, cell));
        var store = w.Raft.TileAt(cell)!.Store!;
        Assert.Equal(20, store.Size);
        w.Inventory.Add(Item.Glass, 7);
        Assert.True(Inventory.Send(w.Inventory, Enumerable.Range(0, 25).First(s => w.Inventory.At(s).Item == Item.Glass && w.Inventory.At(s).Count > 0), store));
        Assert.False(w.Dismantle(new Spot(Piece.Foundation, cell.Square)));
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.NotEmpty);
        var r = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal(7, r.Raft.TileAt(cell)!.Store![Item.Glass]);
        Assert.Equal(20, r.Raft.TileAt(cell)!.Store!.Size);
        // Eaten by the shark: the contents float.
        r.Debris.Clear();
        r.Lose(cell.Square);
        Assert.Equal(7, r.Debris.Single(d => d.Kind == DebrisKind.Bundle).Content!.Sum(p => p.Count));
        Assert.True(Inventory.Send(store, 0, w.Inventory));
        Assert.True(w.Dismantle(new Spot(Piece.Foundation, cell.Square)));
        Assert.Null(w.Raft.TileAt(cell)!.Store);
    }

    [Fact]
    public void Nothing_is_made_without_room_for_it()
    {
        var w = new World(8);
        w.LearnAll();
        Fill(w, new Pile(Item.Leaf, 20));
        Assert.False(w.Craft(Recipe.Rope)); // the eighteen leaves left still take their square
        Assert.Equal(20, w.Inventory[Item.Leaf]);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.BagFull);
    }

    [Fact]
    public void An_old_bag_too_big_for_the_new_one_fills_chests_on_the_deck()
    {
        var w = new World(SaveData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "save-v10.json"))));
        var old = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "save-v10.json")))!["Items"]!.AsObject();
        var chests = w.Raft.AllTiles().Select(t => t.tile.Store).OfType<Inventory>().ToList();
        Assert.NotEmpty(chests);
        var beside = w.Debris.Single(d => d.Kind == DebrisKind.Bundle).Content!;
        foreach (var (name, n) in old)
        {
            var item = Enum.Parse<Item>(name);
            int back = Recipes.Cost(Piece.Net).Where(c => c.item == item).Sum(c => c.n);
            Assert.Equal((int)n! + back, w.Inventory[item] + chests.Sum(c => c[item]) + beside.Where(p => p.Item == item).Sum(p => p.Count));
        }
        Assert.Equal(Item.IronHook, w.Inventory.At(0).Item);
        Assert.True(w.Has(Item.Hammer) && w.HasSpear && w.HasPaddle && w.Wears(Item.Flippers));
    }
}
