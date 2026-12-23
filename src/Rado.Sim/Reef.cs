using System.Numerics;
using Rado.Sim.Sea;

namespace Rado.Sim;

public readonly record struct ReefNode(long Id, Item Item, Vector3 Position, float Turn);

/// <summary>What lies on the sea floor. Computed from the place itself, so only what was taken is remembered.</summary>
public sealed class Reef(int salt)
{
    public const float Cell = 6f;
    const int Remembered = 500;
    static readonly Item[] Kinds = [Item.Sand, Item.Clay, Item.Stone, Item.Seaweed, Item.Scrap, Item.MetalOre, Item.CopperOre];

    /// <summary>Kelp gives seaweed, slopes give stone, and the deep gives ore.</summary>
    static float Weight(Item i, float height, float slope, float kelp) => i switch
    {
        Item.Sand => slope < 0.4f ? 20 : 3,
        Item.Clay => slope < 0.4f ? 19 : 6,
        Item.Stone => 17 + slope * 25,
        Item.Seaweed => height > -22 ? 12 + kelp * 60 : 0,
        Item.Scrap => 12,
        Item.MetalOre => 6 + slope * 14 + (height < -24 ? 26 : 0),
        _ => 3 + slope * 9 + (height < -24 ? 18 : 0),
    };

    internal Island? Island { get; set; }
    readonly List<long> _taken = [];
    public IReadOnlyList<long> Taken => _taken;
    public bool IsTaken(long id) => _taken.Contains(id);
    /// <summary>Changes each time something is taken, so that views know when to refresh.</summary>
    public int Version { get; private set; }

    public static (int X, int Z) CellOf(float x, float z) => ((int)MathF.Floor(x / Cell), (int)MathF.Floor(z / Cell));

    public IEnumerable<ReefNode> InCell(int cx, int cz)
    {
        var rng = new Rng(unchecked((ulong)(cx * 73856093L ^ cz * 19349663L ^ salt * 83492791L)));
        int n = rng.Int(0, 4);
        for (int i = 0; i < n; i++)
        {
            float x = (cx + rng.Unit()) * Cell, z = (cz + rng.Unit()) * Cell, pick = rng.Range(0, 100), turn = rng.Range(0, MathF.Tau);
            long id = ((long)cx & 0xFFFFFF) << 32 | ((long)cz & 0xFFFFFF) << 4 | (long)i;
            if (_taken.Contains(id)) continue;
            // In the lagoon things lie on its white sand; on land the island has its own.
            float land = Island?.HeightAt(x, z) ?? -99;
            if (land > -0.8f) continue;
            float h = MathF.Max(land, Seabed.HeightAt(x, z)), slope = Seabed.SlopeAt(x, z), kelp = Seabed.KelpAt(x, z);
            pick *= Kinds.Sum(k => Weight(k, h, slope, kelp)) / 100;
            var item = Kinds[^1];
            foreach (var k in Kinds) { if ((pick -= Weight(k, h, slope, kelp)) < 0) { item = k; break; } }
            yield return new ReefNode(id, item, new Vector3(x, h, z), turn);
        }
    }

    public ReefNode? Nearest(Vector3 p, float reach)
    {
        var (cx, cz) = CellOf(p.X, p.Z);
        ReefNode? best = null;
        for (int x = cx - 1; x <= cx + 1; x++)
            for (int z = cz - 1; z <= cz + 1; z++)
                foreach (var n in InCell(x, z))
                {
                    float d = Vector3.Distance(n.Position, p);
                    if (d < reach) (best, reach) = (n, d);
                }
        return best;
    }

    internal void Take(long id)
    {
        _taken.Add(id);
        if (_taken.Count > Remembered) _taken.RemoveAt(0);
        Version++;
    }

    internal void Load(IEnumerable<long> taken) => _taken.AddRange(taken);
}
