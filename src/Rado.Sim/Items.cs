namespace Rado.Sim;

public enum Item
{
    Wood,      // bois flotté
    Rope,      // cordage
    Canvas,    // toile cirée
    Glass,     // verre de mer
    Brass,     // laiton
    Cork,      // liège
    Biscuit,   // biscuit de mer (nourriture)
    Water,     // gourde d'eau douce
}

public enum DebrisKind { Wood, Rope, Canvas, Glass, Brass, Cork, Crate, Barrel }

public static class DebrisInfo
{
    /// <summary>Mass in "pull units": heavier debris strains the rope faster.</summary>
    public static float Mass(DebrisKind k) => k switch
    {
        DebrisKind.Crate => 4.5f,
        DebrisKind.Brass => 2.2f,
        DebrisKind.Wood => 1.2f,
        DebrisKind.Canvas => 1.0f,
        DebrisKind.Rope => 0.9f,
        DebrisKind.Glass => 0.5f,
        DebrisKind.Cork => 0.4f,
        _ => 1f,
    };

    /// <summary>How deep the object sits below the surface (m). Positive = submerged.</summary>
    public static float Draft(DebrisKind k) => k switch
    {
        DebrisKind.Cork => -0.05f,
        DebrisKind.Wood => 0.02f,
        DebrisKind.Crate => 0.15f,
        DebrisKind.Rope => 0.05f,
        DebrisKind.Canvas => 0.0f,
        DebrisKind.Glass => 0.04f,
        DebrisKind.Brass => 0.1f,
        _ => 0f,
    };

    /// <summary>Spawn weight (relative frequency).</summary>
    public static float Weight(DebrisKind k) => k switch
    {
        DebrisKind.Wood => 30,
        DebrisKind.Rope => 18,
        DebrisKind.Canvas => 10,
        DebrisKind.Cork => 12,
        DebrisKind.Glass => 10,
        DebrisKind.Brass => 7,
        DebrisKind.Crate => 6,
        _ => 0,
    };
}

public sealed class Inventory
{
    readonly Dictionary<Item, int> _counts = Enum.GetValues<Item>().ToDictionary(i => i, _ => 0);
    public int this[Item i] => _counts[i];
    public IReadOnlyDictionary<Item, int> Counts => _counts;

    public void Add(Item i, int n = 1) => _counts[i] += n;

    public bool Has(IEnumerable<(Item item, int n)> cost) => cost.All(c => _counts[c.item] >= c.n);

    public bool TryTake(IReadOnlyList<(Item item, int n)> cost)
    {
        if (!Has(cost)) return false;
        foreach (var (item, n) in cost) _counts[item] -= n;
        return true;
    }
}

public enum Recipe { Plank, SolarStill, Net, ReinforcedHook, Spear }

public static class Recipes
{
    public static IReadOnlyList<(Item item, int n)> Cost(Recipe r) => r switch
    {
        Recipe.Plank => [(Item.Wood, 4), (Item.Rope, 2), (Item.Cork, 1)],
        Recipe.SolarStill => [(Item.Glass, 3), (Item.Brass, 1), (Item.Wood, 2)],
        Recipe.Net => [(Item.Rope, 4), (Item.Canvas, 1), (Item.Wood, 2)],
        Recipe.ReinforcedHook => [(Item.Brass, 2), (Item.Rope, 3)],
        Recipe.Spear => [(Item.Wood, 3), (Item.Rope, 2), (Item.Brass, 1)],
        _ => throw new ArgumentOutOfRangeException(nameof(r)),
    };
}
