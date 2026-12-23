namespace Rado.Sim;

/// <summary>First steps offered to a new castaway, in order. Saved by name: rename with care.</summary>
public enum Goal { Planks, Hammer, Still, Spear, Bigger, Grill, Net, Sail, Ashore, Tree, Desk, Helm, Smelter, Dive, Plunder, Hammock, Chest, Hearth, Sleep, Explore, Unearth, Hunt, Herd, Engine }

/// <summary>What has been achieved, in any order. They guide and never block anything.</summary>
public sealed class Goals(World world)
{
    readonly HashSet<Goal> _done = [];
    public IReadOnlySet<Goal> Done => _done;
    /// <summary>The first one left that can still be done, or none: the castaway's camp is on one island only.</summary>
    public Goal? Next => Enum.GetValues<Goal>().Where(g => !_done.Contains(g) && !(world.Island.Wild && g is (Goal.Chest or Goal.Hearth))).Select(g => (Goal?)g).FirstOrDefault();

    /// <summary>How far along: reached when have equals need.</summary>
    public (int have, int need) Progress(Goal g)
    {
        var (have, need) = g switch
        {
            Goal.Planks => (world.Inventory[Item.Plank], 8),
            Goal.Bigger => (world.Raft.Tiles.Count, 10),
            Goal.Hammer => (world.Has(Item.Hammer) ? 1 : 0, 1),
            Goal.Spear => (world.HasSpear ? 1 : 0, 1),
            Goal.Still => (world.Raft.Fixtures.Any(f => f.Station is Station.Purifier or Station.SolarStill) ? 1 : 0, 1),
            Goal.Net => (world.Raft.Tiles.Values.Any(t => t.Net) ? 1 : 0, 1),
            Goal.Dive => (world.Reef.Gathered, 4),
            Goal.Ashore => (world.Player.Ashore ? 1 : 0, 1),
            Goal.Chest => (!world.Island.Wild && world.Island.ChestOpen ? 1 : 0, 1),
            Goal.Hearth => (world.Island.Burning > 0 ? 1 : 0, 1),
            Goal.Explore => (world.Visited.Count, 3),
            Goal.Sleep or Goal.Tree or Goal.Hunt or Goal.Herd or Goal.Plunder or Goal.Unearth => (0, 1), // told by the world on waking up, when a trunk falls, when a boar is carved, when an animal comes aboard, when an abandoned chest is opened
            _ => (world.Raft.Fixtures.Any(f => f.Station == StationOf(g)) ? 1 : 0, 1),
        };
        return (Math.Min(have, need), need);
    }

    static Station StationOf(Goal g) => g switch
    {
        Goal.Grill => Station.Grill, Goal.Sail => Station.Sail, Goal.Helm => Station.Helm, Goal.Smelter => Station.Smelter, Goal.Engine => Station.Engine,
        Goal.Desk => Station.Desk, Goal.Hammock => Station.Hammock, _ => throw new ArgumentOutOfRangeException(nameof(g)),
    };

    internal void Reach(Goal g)
    {
        if (_done.Add(g)) world.Events.Enqueue(new(GameEventKind.GoalReached, Count: (int)g));
    }

    internal void Check()
    {
        foreach (var g in Enum.GetValues<Goal>())
            if (!_done.Contains(g) && Progress(g) is var (have, need) && have == need) Reach(g);
    }

    /// <summary>Without a list (a save from before the goals), what is already there counts, silently.</summary>
    internal void Load(List<Goal>? done)
    {
        _done.UnionWith(done ?? [.. Enum.GetValues<Goal>().Where(g => Progress(g) is var (have, need) && have == need)]);
    }
}
