namespace Rado.Sim;

public enum Item
{
    // Floating
    Plank, Plastic, Leaf,
    // Barrels
    Scrap, Potato, Beet,
    // Sea floor
    Stone, Sand, Clay, Seaweed, MetalOre, CopperOre,
    // Made by hand
    Rope, Nail, Brick,
    // Smelted
    MetalIngot, CopperIngot, Glass,
    // Wrecks only
    Gear,
    // Fished and cooked
    Fish, GrilledFish, BakedPotato, Bait,
    // From the island
    Coconut, Banana, Milk, Crab, GrilledCrab,
    Water,
}

public enum DebrisKind { Plank, Plastic, Leaf, Barrel, SunkBarrel }

public static class DebrisInfo
{
    /// <summary>Mass in "pull units": heavier debris strains the rope faster.</summary>
    public static float Mass(DebrisKind k) => k switch { DebrisKind.Barrel => 3.4f, DebrisKind.Plank => 1.1f, DebrisKind.Leaf => 0.7f, _ => 0.5f };

    /// <summary>How deep the object sits below the surface (m). Positive = submerged.</summary>
    public static float Draft(DebrisKind k) => k switch { DebrisKind.Barrel => 0.10f, DebrisKind.Plank => 0.02f, _ => 0f };

    /// <summary>Spawn weight (relative frequency).</summary>
    public static float Weight(DebrisKind k) => k switch
    {
        DebrisKind.Plank => 34, DebrisKind.Plastic => 30, DebrisKind.Leaf => 27, DebrisKind.Barrel => 9, _ => 0,
    };
}

public sealed class Inventory
{
    readonly Dictionary<Item, int> _counts = [];
    public IReadOnlyDictionary<Item, int> Counts => _counts;
    public int this[Item i] => _counts.GetValueOrDefault(i);
    public void Add(Item i, int n = 1) => _counts[i] = this[i] + n;

    public bool Has(IReadOnlyList<(Item item, int n)> cost) => cost.All(c => this[c.item] >= c.n);

    public bool TryTake(IReadOnlyList<(Item item, int n)> cost)
    {
        if (!Has(cost)) return false;
        foreach (var (item, n) in cost) _counts[item] -= n;
        return true;
    }
}

public enum Recipe
{
    Rope, SeaweedRope, Nail, Brick,
    Spear, Paddle, ReinforcedHook, Rod, Bait,
    Still, Net, Streamer, Sail, Anchor, Smelter, Lantern,
    Desk, Grill, Planter,
    Flippers, AirFlask, DiveLamp,
    Hammock, Compass, Spyglass,
    Table, Chair, Bench, Rocker, Shelf, Cupboard, Bed, PottedPlant, Vase, Clock, Rug, Flag, OilLamp,
}

/// <summary>Tabs of the crafting window.</summary>
public enum Craftbook { Materials, Tools, Living, Sailing, Diving, Decor }

public static class Recipes
{
    public static IReadOnlyList<(Item item, int n)> Cost(Recipe r) => r switch
    {
        Recipe.Rope => [(Item.Leaf, 2)],
        Recipe.SeaweedRope => [(Item.Seaweed, 3)],
        Recipe.Nail => [(Item.Scrap, 1)],
        Recipe.Brick => [(Item.Clay, 2), (Item.Sand, 2)],
        Recipe.Spear => [(Item.Plank, 6), (Item.Rope, 3)],
        Recipe.Paddle => [(Item.Plank, 5), (Item.Rope, 2)],
        Recipe.ReinforcedHook => [(Item.MetalIngot, 2), (Item.Rope, 4)],
        Recipe.Still => [(Item.Plank, 5), (Item.Plastic, 6), (Item.Leaf, 3)],
        Recipe.Net => [(Item.Plank, 6), (Item.Rope, 6), (Item.Nail, 2)],
        Recipe.Streamer => [(Item.Plank, 2), (Item.Leaf, 2), (Item.Rope, 1)],
        Recipe.Sail => [(Item.Plank, 6), (Item.Leaf, 6), (Item.Rope, 2)],
        Recipe.Anchor => [(Item.Plank, 3), (Item.Rope, 6), (Item.Stone, 5)],
        Recipe.Smelter => [(Item.Brick, 5), (Item.Plank, 4), (Item.Nail, 3)],
        Recipe.Lantern => [(Item.CopperIngot, 1), (Item.Glass, 1), (Item.Rope, 1)],
        Recipe.Rod => [(Item.Plank, 3), (Item.Rope, 4), (Item.Nail, 1)],
        Recipe.Bait => [(Item.Fish, 2), (Item.Rope, 1)],
        Recipe.Desk => [(Item.Plank, 8), (Item.Nail, 2), (Item.Leaf, 2)],
        Recipe.Grill => [(Item.Plank, 3), (Item.Stone, 4), (Item.Scrap, 2)],
        Recipe.Planter => [(Item.Plank, 6), (Item.Sand, 3), (Item.Clay, 2)],
        Recipe.Flippers => [(Item.Plastic, 6), (Item.Seaweed, 4), (Item.Rope, 2)],
        Recipe.AirFlask => [(Item.Gear, 2), (Item.CopperIngot, 2), (Item.Plastic, 4), (Item.Rope, 2)],
        Recipe.DiveLamp => [(Item.Gear, 1), (Item.Glass, 2), (Item.CopperIngot, 1)],
        Recipe.Hammock => [(Item.Plank, 4), (Item.Rope, 6), (Item.Leaf, 6)],
        Recipe.Compass => [(Item.MetalIngot, 1), (Item.CopperIngot, 1), (Item.Glass, 1)],
        Recipe.Spyglass => [(Item.CopperIngot, 2), (Item.Glass, 2), (Item.Leaf, 2)],
        Recipe.Table => [(Item.Plank, 5), (Item.Nail, 1)],
        Recipe.Chair => [(Item.Plank, 4)],
        Recipe.Bench => [(Item.Plank, 4)],
        Recipe.Rocker => [(Item.Plank, 6), (Item.Rope, 2)],
        Recipe.Shelf => [(Item.Plank, 4), (Item.Nail, 1)],
        Recipe.Cupboard => [(Item.Plank, 8), (Item.Nail, 2)],
        Recipe.Bed => [(Item.Plank, 8), (Item.Leaf, 8), (Item.Rope, 2)],
        Recipe.PottedPlant => [(Item.Leaf, 3), (Item.Clay, 1)],
        Recipe.Vase => [(Item.Clay, 3)],
        Recipe.Clock => [(Item.Plank, 6), (Item.Gear, 1), (Item.Glass, 1)],
        Recipe.Rug => [(Item.Leaf, 6), (Item.Rope, 1)],
        Recipe.Flag => [(Item.Plank, 2), (Item.Leaf, 4)],
        Recipe.OilLamp => [(Item.Scrap, 2), (Item.Glass, 1)],
        _ => throw new ArgumentOutOfRangeException(nameof(r)),
    };

    /// <summary>What goes in the bag. Null for tools and things placed on the raft.</summary>
    public static (Item item, int n)? Makes(Recipe r) => r switch
    {
        Recipe.Rope or Recipe.SeaweedRope => (Item.Rope, 1),
        Recipe.Nail => (Item.Nail, 3),
        Recipe.Brick => (Item.Brick, 1),
        Recipe.Bait => (Item.Bait, 1),
        _ => null,
    };

    /// <summary>What it becomes on the raft, None for the rest.</summary>
    public static Station Places(Recipe r) => r switch
    {
        Recipe.Still => Station.SolarStill, Recipe.Net => Station.Net, Recipe.Streamer => Station.Streamer, Recipe.Sail => Station.Sail,
        Recipe.Anchor => Station.Anchor, Recipe.Smelter => Station.Smelter, Recipe.Lantern => Station.Lantern,
        Recipe.Desk => Station.Desk, Recipe.Grill => Station.Grill, Recipe.Planter => Station.Planter, Recipe.Hammock => Station.Hammock,
        >= Recipe.Table and <= Recipe.OilLamp => Station.Table + (r - Recipe.Table), _ => Station.None,
    };

    public static Craftbook Page(Recipe r) => r switch
    {
        Recipe.Rope or Recipe.SeaweedRope or Recipe.Nail or Recipe.Brick => Craftbook.Materials,
        Recipe.Spear or Recipe.Paddle or Recipe.ReinforcedHook or Recipe.Rod or Recipe.Bait => Craftbook.Tools,
        Recipe.Streamer or Recipe.Sail or Recipe.Anchor or Recipe.Lantern or Recipe.Compass or Recipe.Spyglass => Craftbook.Sailing,
        Recipe.Flippers or Recipe.AirFlask or Recipe.DiveLamp => Craftbook.Diving,
        >= Recipe.Table and <= Recipe.OilLamp => Craftbook.Decor,
        _ => Craftbook.Living,
    };

    /// <summary>What must have been studied at the desk before this can be made. Empty: known from the start.</summary>
    public static IReadOnlyList<Item> Study(Recipe r) => r switch
    {
        Recipe.ReinforcedHook => [Item.MetalIngot],
        Recipe.Bait => [Item.Fish],
        Recipe.Smelter => [Item.Brick, Item.Nail],
        Recipe.Lantern => [Item.CopperIngot, Item.Glass],
        Recipe.Flippers => [Item.Seaweed, Item.Plastic],
        Recipe.AirFlask => [Item.Gear, Item.CopperIngot],
        Recipe.DiveLamp => [Item.Gear, Item.Glass],
        Recipe.Compass => [Item.MetalIngot, Item.Glass],
        Recipe.Spyglass => [Item.CopperIngot, Item.Glass],
        _ => [],
    };

    /// <summary>Everything the desk can teach something about.</summary>
    public static readonly IReadOnlyList<Item> Studies = [.. Enum.GetValues<Recipe>().SelectMany(Study).Distinct()];

    public static Recipe Of(Station s) => Enum.GetValues<Recipe>().First(r => Places(r) == s);

    public static IReadOnlyList<(Item item, int n)> Cost(Piece p) => p switch
    {
        Piece.Foundation => [(Item.Plank, 2), (Item.Plastic, 2)],
        Piece.Floor => [(Item.Plank, 2)],
        Piece.Posts => [(Item.Plank, 2)],
        Piece.Wall => [(Item.Plank, 3)],
        Piece.HalfWall => [(Item.Plank, 1), (Item.Rope, 1)],
        Piece.LowWall => [(Item.Plank, 2)],
        Piece.Gate => [(Item.Plank, 2), (Item.Nail, 1)],
        Piece.Window => [(Item.Plank, 3), (Item.Glass, 1)],
        Piece.Door => [(Item.Plank, 3), (Item.Nail, 1)],
        Piece.Stairs => [(Item.Plank, 5), (Item.Nail, 2)],
        Piece.Roof => [(Item.Plank, 1), (Item.Leaf, 3)],
        Piece.Armor => [(Item.MetalIngot, 1), (Item.Nail, 2)],
        _ => throw new ArgumentOutOfRangeException(nameof(p)),
    };

    /// <summary>What a station turns into something else, given time.</summary>
    public static IReadOnlyDictionary<Item, Item> Turns(Station s) => s switch { Station.Smelter => Smelting, Station.Grill => Cooking, Station.Planter => Growing, _ => new Dictionary<Item, Item>() };

    public static readonly IReadOnlyDictionary<Item, Item> Cooking = new Dictionary<Item, Item> { [Item.Fish] = Item.GrilledFish, [Item.Crab] = Item.GrilledCrab, [Item.Potato] = Item.BakedPotato };

    /// <summary>A planted vegetable gives several.</summary>
    public static readonly IReadOnlyDictionary<Item, Item> Growing = new Dictionary<Item, Item> { [Item.Potato] = Item.Potato, [Item.Beet] = Item.Beet, [Item.Coconut] = Item.Coconut, [Item.Banana] = Item.Banana };

    /// <summary>What one unit does for thirst.</summary>
    public static float Quench(Item i) => i switch { Item.Water => 40, Item.Milk => 32, Item.Coconut => 22, Item.Banana => 4, _ => 0 };

    /// <summary>What one unit restores: hunger, health. Null: not food.</summary>
    public static (float hunger, float health)? Meal(Item i) => i switch
    {
        Item.BakedPotato => (42, 0), Item.GrilledFish => (38, 6), Item.Potato => (25, 0), Item.Beet => (18, 0), Item.Fish => (12, -6),
        Item.GrilledCrab => (36, 5), Item.Banana => (16, 2), Item.Coconut => (12, 0), Item.Milk => (14, 4), Item.Crab => (10, -6), _ => null,
    };

    /// <summary>Smelter: raw to refined.</summary>
    public static readonly IReadOnlyDictionary<Item, Item> Smelting = new Dictionary<Item, Item>
    {
        [Item.MetalOre] = Item.MetalIngot, [Item.CopperOre] = Item.CopperIngot, [Item.Sand] = Item.Glass,
    };
}
