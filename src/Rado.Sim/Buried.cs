using System.Numerics;

namespace Rado.Sim;

/// <summary>What sleeps in the ground of the islands, from the most common to the rarest.</summary>
public enum BuriedKind { Tin, Suitcase, Strongbox }

/// <summary>Nothing shows where it lies: only the detector tells.</summary>
public readonly record struct Buried(int Id, BuriedKind Kind, Vector3 At, float Turn)
{
    /// <summary>Strokes of the shovel before it is out.</summary>
    public int Strokes => 3 + (int)Kind;

    /// <summary>Old coins in all of them, and the better the box, the finer the rest.</summary>
    internal static IEnumerable<Pile> Loot(BuriedKind kind, Rng rng, bool lucky)
    {
        Item[] plain = [Item.Scrap, Item.Nail, Item.Rope, Item.Glass, Item.MetalOre, Item.CopperOre], fine = [Item.CopperIngot, Item.MetalIngot, Item.Glass, Item.Leather, Item.Brick, Item.Nail];
        var found = new List<Pile> { new(Item.Coin, kind switch { BuriedKind.Tin => rng.Int(1, 3), BuriedKind.Suitcase => rng.Int(3, 6), _ => rng.Int(7, 12) } + (lucky ? 1 : 0)) };
        if (kind != BuriedKind.Tin) found.Add(new(Item.Gear, kind == BuriedKind.Suitcase ? 1 : rng.Int(2, 4)));
        for (int k = 0; k < (kind == BuriedKind.Strongbox ? 4 : 3) + (lucky ? 2 : 0); k++)
            found.Add(kind == BuriedKind.Tin ? new(plain[rng.Int(0, plain.Length)], rng.Int(1, 4)) : new(fine[rng.Int(0, fine.Length)], rng.Int(1, 4) + (kind == BuriedKind.Strongbox ? 1 : 0)));
        return found.GroupBy(p => p.Item).Select(g => new Pile(g.Key, g.Sum(p => p.Count)));
    }
}
