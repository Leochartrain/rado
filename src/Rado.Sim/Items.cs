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
    // Out of the ground, and in old trunks
    Coin,
    // Fished and cooked
    Fish, GrilledFish, BakedPotato, Bait,
    // From the island
    Coconut, Banana, Milk, Crab, GrilledCrab,
    SharkMeat, GrilledShark, Jaw,
    // Off a boar
    BoarMeat, GrilledBoar, Leather,
    // From the animals of the raft
    Egg, FriedEgg,
    // Cooked in the pot: Recipes.PerkOf.
    GardenSoup, FishStew, CoconutCrab, SharkRoast, BananaCream, BoarStew, Omelette,
    // Shot with the bow, and thrown over an animal
    Arrow, IronArrow, CatchNet,
    // A bottle: empty, filled at the sea, fit to drink.
    Bottle, SeaWater, Water,
    // Gear, one to a square: Items.IsGear relies on the first and the last.
    Hook, IronHook, Hammer, Axe, IronAxe, Spear, IronSpear, Paddle, Shovel, Detector, Rod, Bow, Compass, Spyglass, DiveLamp, Backpack, LeatherVest, AirFlask, Flippers,
}

/// <summary>Bundle: what fell overboard for want of room, or was thrown away.</summary>
public enum DebrisKind { Plank, Plastic, Leaf, Barrel, SunkBarrel, Bundle, Carcass }

public static class DebrisInfo
{
    /// <summary>Mass in "pull units": heavier debris strains the rope faster.</summary>
    public static float Mass(DebrisKind k) => k switch { DebrisKind.Barrel => 3.4f, DebrisKind.Plank => 1.1f, DebrisKind.Leaf => 0.7f, DebrisKind.Bundle => 1.5f, DebrisKind.Carcass => 6, _ => 0.5f };

    /// <summary>How deep the object sits below the surface (m). Positive = submerged.</summary>
    public static float Draft(DebrisKind k) => k switch { DebrisKind.Barrel => 0.10f, DebrisKind.Plank => 0.02f, DebrisKind.Carcass => 0.16f, _ => 0f };

    /// <summary>Spawn weight (relative frequency).</summary>
    public static float Weight(DebrisKind k) => k switch
    {
        DebrisKind.Plank => 34, DebrisKind.Plastic => 30, DebrisKind.Leaf => 27, DebrisKind.Barrel => 9, _ => 0,
    };
}

public enum Recipe
{
    Rope, SeaweedRope, Nail, Brick,
    Hammer, Hook, Axe, IronAxe, Spear, IronSpear, Paddle, Shovel, Detector, ReinforcedHook, Rod, Bow, Arrow, IronArrow, CatchNet, Bait,
    Purifier, Bottle, Still, Streamer, Sail, Anchor, Helm, Engine, Smelter, Lantern,
    Desk, Grill, Planter, Plot, Scarecrow, Pasture, Pot, Crate, Chest, Trunk,
    Backpack, LeatherVest, Flippers, AirFlask, DiveLamp,
    Hammock, Compass, Spyglass,
    GardenSoup, FishStew, CoconutCrab, SharkRoast, BananaCream, BoarStew, Omelette,
    Table, Chair, Bench, Rocker, Shelf, Cupboard, Bed, PottedPlant, Vase, Clock, Rug, Flag, OilLamp,
    Trophy,
}

/// <summary>Tabs of the crafting window.</summary>
public enum Craftbook { Tools, Materials, Living, Cooking, Storage, Sailing, Gear, Decor }

/// <summary>What a good meal does for a while. Full: hunger and thirst grow half as fast. Swift: feet and arms are quicker. Strong: blows and work count double, or nearly. Lucky: barrels and wrecks hold more.</summary>
public enum Perk { None, Full, Breath, Swift, Mending, Strong, Lucky }

public static class Recipes
{
    public static IReadOnlyList<(Item item, int n)> Cost(Recipe r) => r switch
    {
        Recipe.Rope => [(Item.Leaf, 2)],
        Recipe.SeaweedRope => [(Item.Seaweed, 3)],
        Recipe.Nail => [(Item.Scrap, 1)],
        Recipe.Brick => [(Item.Clay, 2), (Item.Sand, 2)],
        Recipe.Hammer => [(Item.Plank, 4), (Item.Rope, 2)],
        Recipe.Hook => [(Item.Plank, 3), (Item.Plastic, 2), (Item.Rope, 2)],
        Recipe.Axe => [(Item.Plank, 3), (Item.Rope, 3), (Item.Stone, 4)],
        Recipe.IronAxe => [(Item.Plank, 3), (Item.Rope, 3), (Item.MetalIngot, 2)],
        Recipe.Crate => [(Item.Plank, 6), (Item.Rope, 1)],
        Recipe.Chest => [(Item.Plank, 12), (Item.Nail, 4), (Item.Rope, 2)],
        Recipe.Trunk => [(Item.Plank, 20), (Item.Nail, 8), (Item.MetalIngot, 2)],
        Recipe.Backpack => [(Item.Leaf, 12), (Item.Rope, 6), (Item.Plastic, 4)],
        Recipe.Spear => [(Item.Plank, 6), (Item.Rope, 3)],
        Recipe.IronSpear => [(Item.Plank, 4), (Item.Rope, 3), (Item.MetalIngot, 1)],
        Recipe.Paddle => [(Item.Plank, 5), (Item.Rope, 2)],
        Recipe.Shovel => [(Item.Plank, 4), (Item.Rope, 2), (Item.MetalIngot, 1)],
        Recipe.Detector => [(Item.CopperIngot, 3), (Item.Gear, 1), (Item.Glass, 1), (Item.Plank, 3)],
        Recipe.ReinforcedHook => [(Item.MetalIngot, 2), (Item.Rope, 4)],
        Recipe.Purifier => [(Item.Plank, 6), (Item.Leaf, 4), (Item.Plastic, 4)],
        Recipe.Bottle => [(Item.Plastic, 3)],
        Recipe.Still => [(Item.Plank, 6), (Item.Glass, 3), (Item.CopperIngot, 2), (Item.Rope, 2)],
        Recipe.Streamer => [(Item.Plank, 2), (Item.Leaf, 2), (Item.Rope, 1)],
        Recipe.Sail => [(Item.Plank, 6), (Item.Leaf, 6), (Item.Rope, 2)],
        Recipe.Anchor => [(Item.Plank, 3), (Item.Rope, 6), (Item.Stone, 5)],
        Recipe.Helm => [(Item.Plank, 8), (Item.Rope, 3), (Item.Nail, 4)],
        Recipe.Engine => [(Item.MetalIngot, 6), (Item.Brick, 4), (Item.CopperIngot, 2), (Item.Gear, 1)],
        Recipe.Smelter => [(Item.Brick, 5), (Item.Plank, 4), (Item.Nail, 3)],
        Recipe.Lantern => [(Item.CopperIngot, 1), (Item.Glass, 1), (Item.Rope, 1)],
        Recipe.Rod => [(Item.Plank, 3), (Item.Rope, 4), (Item.Nail, 1)],
        Recipe.Bait => [(Item.Fish, 2), (Item.Rope, 1)],
        Recipe.Bow => [(Item.Plank, 5), (Item.Rope, 5)],
        Recipe.Arrow => [(Item.Plank, 1), (Item.Stone, 1), (Item.Leaf, 1)],
        Recipe.IronArrow => [(Item.Plank, 1), (Item.MetalIngot, 1), (Item.Leaf, 1)],
        Recipe.LeatherVest => [(Item.Leather, 6), (Item.Rope, 3)],
        Recipe.CatchNet => [(Item.Rope, 4), (Item.Stone, 2)],
        Recipe.Pasture => [(Item.Plank, 8), (Item.Sand, 3), (Item.Clay, 2), (Item.Seaweed, 3)],
        Recipe.Omelette => [(Item.Egg, 3), (Item.Milk, 1), (Item.Potato, 1), (Item.Plank, 1)],
        Recipe.BoarStew => [(Item.BoarMeat, 2), (Item.Potato, 1), (Item.Beet, 1), (Item.Plank, 1)],
        Recipe.Desk => [(Item.Plank, 8), (Item.Nail, 2), (Item.Leaf, 2)],
        Recipe.Grill => [(Item.Plank, 6), (Item.Leaf, 4), (Item.Scrap, 2)],
        Recipe.Planter => [(Item.Plank, 6), (Item.Sand, 3), (Item.Clay, 2)],
        Recipe.Plot => [(Item.Plank, 10), (Item.Sand, 6), (Item.Clay, 4), (Item.Nail, 2)],
        Recipe.Scarecrow => [(Item.Plank, 4), (Item.Leaf, 6), (Item.Rope, 2)],
        Recipe.Pot => [(Item.Scrap, 6), (Item.Stone, 4), (Item.Plank, 3), (Item.Rope, 2)],
        Recipe.GardenSoup => [(Item.Potato, 2), (Item.Beet, 1), (Item.Water, 1), (Item.Plank, 1)],
        Recipe.FishStew => [(Item.Fish, 2), (Item.Potato, 1), (Item.Seaweed, 1), (Item.Plank, 1)],
        Recipe.CoconutCrab => [(Item.Crab, 1), (Item.Coconut, 1), (Item.Beet, 1), (Item.Plank, 1)],
        Recipe.SharkRoast => [(Item.SharkMeat, 2), (Item.Beet, 1), (Item.Seaweed, 1), (Item.Plank, 1)],
        Recipe.BananaCream => [(Item.Banana, 2), (Item.Milk, 1), (Item.Coconut, 1)],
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
        Recipe.Trophy => [(Item.Jaw, 1), (Item.Plank, 3), (Item.Nail, 1)],
        _ => throw new ArgumentOutOfRangeException(nameof(r)),
    };

    /// <summary>What goes in the bag. Null for what is placed on the raft.</summary>
    public static (Item item, int n)? Makes(Recipe r) => r switch
    {
        Recipe.Rope or Recipe.SeaweedRope => (Item.Rope, 1),
        Recipe.Nail => (Item.Nail, 3),
        Recipe.Brick => (Item.Brick, 1),
        Recipe.Bait => (Item.Bait, 1),
        Recipe.Bow => (Item.Bow, 1), Recipe.Arrow => (Item.Arrow, 4), Recipe.IronArrow => (Item.IronArrow, 5), Recipe.LeatherVest => (Item.LeatherVest, 1), Recipe.CatchNet => (Item.CatchNet, 2),
        Recipe.Bottle => (Item.Bottle, 1),
        Recipe.Hammer => (Item.Hammer, 1), Recipe.Hook => (Item.Hook, 1), Recipe.ReinforcedHook => (Item.IronHook, 1), Recipe.Spear => (Item.Spear, 1), Recipe.IronSpear => (Item.IronSpear, 1),
        Recipe.Axe => (Item.Axe, 1), Recipe.IronAxe => (Item.IronAxe, 1),
        Recipe.Paddle => (Item.Paddle, 1), Recipe.Shovel => (Item.Shovel, 1), Recipe.Detector => (Item.Detector, 1), Recipe.Rod => (Item.Rod, 1), Recipe.Compass => (Item.Compass, 1), Recipe.Spyglass => (Item.Spyglass, 1),
        Recipe.Backpack => (Item.Backpack, 1), Recipe.Flippers => (Item.Flippers, 1), Recipe.AirFlask => (Item.AirFlask, 1), Recipe.DiveLamp => (Item.DiveLamp, 1),
        >= Recipe.GardenSoup and <= Recipe.Omelette => (Item.GardenSoup + (r - Recipe.GardenSoup), 1),
        _ => null,
    };

    /// <summary>What it becomes on the raft, None for the rest.</summary>
    public static Station Places(Recipe r) => r switch
    {
        Recipe.Purifier => Station.Purifier, Recipe.Still => Station.SolarStill, Recipe.Streamer => Station.Streamer, Recipe.Sail => Station.Sail,
        Recipe.Anchor => Station.Anchor, Recipe.Helm => Station.Helm, Recipe.Engine => Station.Engine, Recipe.Smelter => Station.Smelter, Recipe.Lantern => Station.Lantern,
        Recipe.Desk => Station.Desk, Recipe.Grill => Station.Grill, Recipe.Planter => Station.Planter, Recipe.Plot => Station.Plot, Recipe.Scarecrow => Station.Scarecrow, Recipe.Pasture => Station.Pasture, Recipe.Pot => Station.Pot, Recipe.Hammock => Station.Hammock,
        Recipe.Crate => Station.Crate, Recipe.Chest => Station.Chest, Recipe.Trunk => Station.Trunk, Recipe.Trophy => Station.Trophy,
        >= Recipe.Table and <= Recipe.OilLamp => Station.Table + (r - Recipe.Table), _ => Station.None,
    };

    public static Craftbook Page(Recipe r) => r switch
    {
        Recipe.Rope or Recipe.SeaweedRope or Recipe.Nail or Recipe.Brick => Craftbook.Materials,
        >= Recipe.Hammer and <= Recipe.Bait => Craftbook.Tools,
        Recipe.Crate or Recipe.Chest or Recipe.Trunk => Craftbook.Storage,
        Recipe.Streamer or Recipe.Sail or Recipe.Anchor or Recipe.Helm or Recipe.Engine or Recipe.Lantern or Recipe.Compass or Recipe.Spyglass => Craftbook.Sailing,
        Recipe.Backpack or Recipe.LeatherVest or Recipe.Flippers or Recipe.AirFlask or Recipe.DiveLamp => Craftbook.Gear,
        >= Recipe.GardenSoup and <= Recipe.Omelette => Craftbook.Cooking,
        >= Recipe.Table => Craftbook.Decor,
        _ => Craftbook.Living,
    };

    /// <summary>What must have been studied at the desk before this can be made. Empty: known from the start.</summary>
    public static IReadOnlyList<Item> Study(Recipe r) => r switch
    {
        Recipe.ReinforcedHook or Recipe.IronAxe or Recipe.IronSpear or Recipe.IronArrow or Recipe.Trunk or Recipe.Shovel => [Item.MetalIngot],
        Recipe.Detector => [Item.Gear, Item.CopperIngot],
        Recipe.Bow or Recipe.Arrow or Recipe.CatchNet => [Item.Stone],
        Recipe.LeatherVest => [Item.Leather],
        Recipe.Bait => [Item.Fish],
        Recipe.Helm => [Item.Nail],
        Recipe.Engine => [Item.Gear, Item.MetalIngot],
        Recipe.Plot or Recipe.Pasture => [Item.Clay],
        Recipe.Pot => [Item.Scrap],
        Recipe.Still => [Item.Glass],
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

    /// <summary>Squares in a chest, 0 for everything else.</summary>
    public static int Room(Station s) => s switch { Station.Crate => 10, Station.Chest => 20, Station.Trunk => 40, _ => 0 };

    public static Recipe Of(Station s) => Enum.GetValues<Recipe>().First(r => Places(r) == s);

    public static IReadOnlyList<(Item item, int n)> Cost(Piece p) => p switch
    {
        Piece.Foundation => [(Item.Plank, 2), (Item.Plastic, 2)],
        Piece.Net => [(Item.Plank, 6), (Item.Rope, 6), (Item.Nail, 2)],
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
        Piece.Slope => [(Item.Plank, 1), (Item.Leaf, 4)],
        Piece.Ladder => [(Item.Plank, 3), (Item.Rope, 1)],
        Piece.Armor => [(Item.MetalIngot, 1), (Item.Nail, 2)],
        _ => throw new ArgumentOutOfRangeException(nameof(p)),
    };

    /// <summary>What a station turns into something else, given time.</summary>
    public static IReadOnlyDictionary<Item, Item> Turns(Station s) => s switch { Station.Smelter => Smelting, Station.Purifier => Purifying, Station.Grill => Cooking, Station.Planter or Station.Plot => Growing, _ => new Dictionary<Item, Item>() };

    public static readonly IReadOnlyDictionary<Item, Item> Cooking = new Dictionary<Item, Item> { [Item.Fish] = Item.GrilledFish, [Item.Crab] = Item.GrilledCrab, [Item.Potato] = Item.BakedPotato, [Item.SharkMeat] = Item.GrilledShark, [Item.BoarMeat] = Item.GrilledBoar, [Item.Egg] = Item.FriedEgg };

    public static readonly IReadOnlyDictionary<Item, Item> Purifying = new Dictionary<Item, Item> { [Item.SeaWater] = Item.Water };

    /// <summary>A planted vegetable gives several.</summary>
    public static readonly IReadOnlyDictionary<Item, Item> Growing = new Dictionary<Item, Item> { [Item.Potato] = Item.Potato, [Item.Beet] = Item.Beet, [Item.Coconut] = Item.Coconut, [Item.Banana] = Item.Banana };

    /// <summary>What one unit does for thirst.</summary>
    public static float Quench(Item i) => i switch { Item.Water => 40, Item.Milk => 32, Item.Coconut => 22, Item.Banana => 4, Item.GardenSoup => 30, Item.FishStew => 15, Item.CoconutCrab => 15, Item.BananaCream => 35, Item.BoarStew => 12, Item.Omelette => 10, _ => 0 };

    /// <summary>What one unit restores: hunger, health. Null: not food.</summary>
    public static (float hunger, float health)? Meal(Item i) => i switch
    {
        Item.BakedPotato => (42, 0), Item.GrilledFish => (38, 6), Item.Potato => (25, 0), Item.Beet => (18, 0), Item.Fish => (12, -6),
        Item.GrilledCrab => (36, 5), Item.Banana => (16, 2), Item.Coconut => (12, 0), Item.Milk => (14, 4), Item.Crab => (10, -6),
        Item.GrilledShark => (52, 8), Item.SharkMeat => (12, -8), Item.GrilledBoar => (56, 8), Item.BoarMeat => (12, -8),
        Item.GardenSoup => (60, 5), Item.FishStew => (75, 10), Item.CoconutCrab => (65, 10), Item.SharkRoast => (100, 25), Item.BananaCream => (45, 10), Item.BoarStew => (90, 15), Item.FriedEgg => (34, 4), Item.Omelette => (95, 12), _ => null,
    };

    /// <summary>What a dish from the pot adds to the meal, for PerkSeconds.</summary>
    public static Perk PerkOf(Item i) => i switch { Item.GardenSoup => Perk.Full, Item.FishStew => Perk.Breath, Item.CoconutCrab or Item.BananaCream => Perk.Swift, Item.SharkRoast => Perk.Mending, Item.BoarStew => Perk.Strong, Item.Omelette => Perk.Lucky, _ => Perk.None };
    public const float PerkSeconds = 300;

    /// <summary>Smelter: raw to refined.</summary>
    public static readonly IReadOnlyDictionary<Item, Item> Smelting = new Dictionary<Item, Item>
    {
        [Item.MetalOre] = Item.MetalIngot, [Item.CopperOre] = Item.CopperIngot, [Item.Sand] = Item.Glass,
    };
}
