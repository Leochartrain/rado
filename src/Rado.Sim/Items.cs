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
    Spear, Paddle, ReinforcedHook,
    Still, Net, Streamer, Sail, Anchor, Smelter, Lantern,
}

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
        Recipe.Sail => [(Item.Plank, 9), (Item.Leaf, 8), (Item.Rope, 4)],
        Recipe.Anchor => [(Item.Plank, 3), (Item.Rope, 6), (Item.Stone, 5)],
        Recipe.Smelter => [(Item.Brick, 5), (Item.Plank, 4), (Item.Nail, 3)],
        Recipe.Lantern => [(Item.CopperIngot, 1), (Item.Glass, 1), (Item.Rope, 1)],
        _ => throw new ArgumentOutOfRangeException(nameof(r)),
    };

    /// <summary>What goes in the bag. Null for tools and things placed on the raft.</summary>
    public static (Item item, int n)? Makes(Recipe r) => r switch
    {
        Recipe.Rope or Recipe.SeaweedRope => (Item.Rope, 1),
        Recipe.Nail => (Item.Nail, 3),
        Recipe.Brick => (Item.Brick, 1),
        _ => null,
    };

    /// <summary>What it becomes on the raft, None for the rest.</summary>
    public static Station Places(Recipe r) => r switch
    {
        Recipe.Still => Station.SolarStill, Recipe.Net => Station.Net, Recipe.Streamer => Station.Streamer, Recipe.Sail => Station.Sail,
        Recipe.Anchor => Station.Anchor, Recipe.Smelter => Station.Smelter, Recipe.Lantern => Station.Lantern, _ => Station.None,
    };

    public static Recipe Of(Station s) => Enum.GetValues<Recipe>().First(r => Places(r) == s);

    public static IReadOnlyList<(Item item, int n)> Cost(Piece p) => p switch
    {
        Piece.Foundation => [(Item.Plank, 2), (Item.Plastic, 2)],
        Piece.Floor => [(Item.Plank, 2)],
        Piece.Posts => [(Item.Plank, 2)],
        Piece.Wall => [(Item.Plank, 3)],
        Piece.HalfWall => [(Item.Plank, 1), (Item.Rope, 1)],
        Piece.Window => [(Item.Plank, 3), (Item.Glass, 1)],
        Piece.Door => [(Item.Plank, 3), (Item.Nail, 1)],
        Piece.Stairs => [(Item.Plank, 5), (Item.Nail, 2)],
        Piece.Roof => [(Item.Plank, 1), (Item.Leaf, 3)],
        Piece.Armor => [(Item.MetalIngot, 1), (Item.Nail, 2)],
        _ => throw new ArgumentOutOfRangeException(nameof(p)),
    };

    /// <summary>Smelter: raw to refined.</summary>
    public static readonly IReadOnlyDictionary<Item, Item> Smelting = new Dictionary<Item, Item>
    {
        [Item.MetalOre] = Item.MetalIngot, [Item.CopperOre] = Item.CopperIngot, [Item.Sand] = Item.Glass,
    };
}
