using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class ArchipelagoTests
{
    static readonly Intents Idle = IslandTests.Idle;
    static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
    static Archipelago Sea(int salt) => new World(salt).Sea;

    [Fact]
    public void Islands_of_every_kind_lie_all_around_and_never_touch()
    {
        for (int salt = 1; salt <= 6; salt++)
        {
            var sea = Sea(salt);
            var all = sea.Near(default, 3000).ToList();
            Assert.InRange(all.Count, 80, 130);
            foreach (var k in Enum.GetValues<IslandKind>()) Assert.True(all.Count(l => l.Kind == k) > all.Count / 5, $"{salt}: few {k}");
            foreach (var a in all) foreach (var b in all) if (a.Id != b.Id) Assert.True(Vector2.Distance(a.Centre, b.Centre) > 2 * Island.Reach + 5, $"{a.Id} {b.Id}");
            // From anywhere, land is never far, and a choice shows on the horizon most of the time.
            var rng = new Rng((ulong)salt);
            int seen = 0;
            for (int k = 0; k < 200; k++)
            {
                var p = new Vector2(rng.Range(-2500, 2500), rng.Range(-2500, 2500));
                Assert.InRange(Vector2.Distance(sea.Nearest(p).Centre, p), 0, 900);
                if (sea.Near(p, World.SightedAt).Count() >= 2) seen++;
            }
            Assert.True(seen > 90, $"{salt}: {seen}");
        }
    }

    [Fact]
    public void An_island_is_found_again_from_its_name_and_from_any_place()
    {
        var sea = Sea(4);
        foreach (var l in Sea(4).Near(new(-900, 700), 1500))
        {
            Assert.Equal(l.Centre, sea.Find(l.Id)!.Centre);
            Assert.Equal(l.Kind, sea.Find(l.Id)!.Kind);
            for (int k = 0; k < 12; k++)
            {
                float a = k * MathF.Tau / 12;
                Assert.Equal(l.Id, sea.At(l.Centre.X + MathF.Cos(a) * 120, l.Centre.Y + MathF.Sin(a) * 120)?.Id);
            }
        }
    }

    [Theory] [InlineData(IslandKind.Atoll)] [InlineData(IslandKind.Volcano)] [InlineData(IslandKind.Jungle)]
    public void Every_kind_makes_sense_whatever_the_seed(IslandKind kind)
    {
        for (int seed = 1; seed <= 40; seed++)
        {
            var i = new Island(new Vector2(300, -140), seed * 0.7f, -seed, kind);
            Assert.True(i.Palms.Count >= (kind == IslandKind.Volcano ? 8 : 24), $"{seed}: {i.Palms.Count} palms");
            Assert.All(i.Palms, p => Assert.True(p.Foot.Y > 0.15f, $"{seed} {p}"));
            Assert.All(i.Finds, f => Assert.True(f.Position.Y > -0.3f, $"seed {seed} {f}"));
            Assert.True(i.Finds.Count > 35, $"{seed}: {i.Finds.Count} finds");
            Assert.True(i.Treasure.Y > 0.2f && i.Collide(Flat(i.Treasure), 0.4f) == Flat(i.Treasure), $"{seed}: treasure");
            float top = 0;
            for (int x = -56; x <= 56; x += 2) for (int z = -56; z <= 56; z += 2) top = MathF.Max(top, i.HeightAt(300 + x, -140 + z));
            var (low, high) = kind switch { IslandKind.Atoll => (1.8f, 3.2f), IslandKind.Volcano => (16f, 25f), _ => (6f, 24f) };
            Assert.InRange(top, low, high);
            int ore = i.Finds.Count(f => f.Item is Item.MetalOre or Item.CopperOre);
            if (kind == IslandKind.Atoll) Assert.Equal(0, ore);
            if (kind == IslandKind.Volcano) Assert.True(ore >= 16, $"{seed}: {ore} ore");
        }
    }

    [Fact]
    public void A_raft_can_sail_into_the_lagoon_of_an_atoll()
    {
        for (int seed = 1; seed <= 30; seed++)
        {
            var i = new Island(default, 0, -seed, IslandKind.Atoll);
            for (float x = 75; x >= 0; x -= 1)
                for (float z = -3; z <= 3; z += 1.5f) Assert.True(i.HeightAt(x, z) < -1.1f, $"seed {seed}: {i.HeightAt(x, z):0.0} at {x} {z}");
            Assert.InRange(i.HeightAt(0, 0), -5, -2);
        }
    }

    [Fact]
    public void The_lake_of_the_volcano_can_be_reached_on_foot_and_drunk()
    {
        int climbed = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var w = IslandTests.Calm(seed);
            w.StageWild(IslandKind.Volcano);
            w.StageIsland(seed * 50, 3);
            var rim = w.Island.Spring;
            Assert.True(rim.Y > 12);
            for (int k = 0; k < 36; k++)
            {
                float a = k * MathF.Tau / 36;
                Assert.True(w.Island.HeightAt(rim.X + MathF.Cos(a) * 6, rim.Z + MathF.Sin(a) * 6) > rim.Y, $"{seed}: the lake runs out");
            }
            if (!IslandTests.WalkTo(w, rim, 4.6f, 90)) continue;
            climbed++;
            Assert.Equal(IslandPlace.Spring, w.InReach().Place);
        }
        Assert.True(climbed >= 5, $"{climbed} of 6");
    }

    [Fact]
    public void An_atoll_has_no_fresh_water()
    {
        var w = IslandTests.Calm(3);
        w.StageWild(IslandKind.Atoll);
        w.StageIsland(120, 4);
        IslandTests.Run(w, 20);
        Assert.True(w.Player.Ashore);
        foreach (var f in w.Island.Finds) { w.StageAt(Flat(f.Position)); Assert.NotEqual(IslandPlace.Spring, w.InReach().Place); }
        Assert.All(w.Fauna.Animals.Where(a => a.Kind == AnimalKind.Crab && a.State != AnimalState.Away), a => Assert.True(a.Position.Y > -0.4f));
    }

    [Fact]
    public void What_was_taken_is_back_once_the_raft_has_gone_except_the_chest()
    {
        var w = IslandTests.Calm(5);
        w.StageIsland(0, 4);
        w.Island.Take(Island.ChestId, double.MaxValue);
        foreach (var f in w.Island.Finds) w.Island.Take(f.Id, w.Time + 9999);
        IslandTests.Run(w, 2);
        var isle = w.Island;
        Assert.DoesNotContain(isle.Finds, f => isle.IsThere(f.Id, w.Time));
        w.Player.PutOnDeck(default);
        w.Raft.Position += new Vector3(isle.Centre.X > w.Raft.Position.X ? -170 : 170, 0, 0);
        IslandTests.Run(w, 1);
        Assert.All(isle.Finds, f => Assert.True(isle.IsThere(f.Id, w.Time)));
        Assert.True(isle.ChestOpen);
        // Also after a save, even seen from another island.
        w.Raft.Position += new Vector3(2000, 0, 0);
        IslandTests.Run(w, 1);
        Assert.NotEqual(Archipelago.HomeId, w.Island.Id);
        Assert.True(new World(SaveData.FromJson(w.Save().ToJson())).Sea.Home.Isle.ChestOpen);
    }

    [Fact]
    public void The_sea_floor_grows_back_out_of_sight()
    {
        var w = new World(6);
        IslandTests.OpenSea(w);
        var node = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 7).SelectMany(z => w.Reef.InCell(x, z))).First();
        w.Reef.Take(node.Id, Flat(node.Position));
        IslandTests.Run(w, 1);
        Assert.True(w.Reef.IsTaken(node.Id));
        w.Raft.Position += new Vector3(100, 0, 0);
        IslandTests.Run(w, 1);
        Assert.False(w.Reef.IsTaken(node.Id));
        Assert.Equal(1, w.Reef.Gathered);
    }

    /// <summary>The point of the open sea: choose an island, against the wind if need be, and get there.</summary>
    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void Any_island_can_be_reached_under_sail(int seed)
    {
        var w = Rich.Player(seed);
        w.Weather.Left = 99999;
        Assert.True(w.Craft(Recipe.Sail, new Cell(default, 0)));
        w.Raft.On(default(Square)).Open = true;
        var upwind = -w.Wind.Direction;
        var goal = w.Sea.Near(default, 1100).Where(l => l.Id != Archipelago.HomeId).MaxBy(l => Vector2.Dot(Vector2.Normalize(l.Centre), upwind))!;
        w.Course = goal.Centre;
        int k = 0;
        for (; k < 60 * 60 * 20 && Vector2.Distance(Flat(w.Raft.Position), goal.Centre) > 75; k++)
        {
            if (k % 60 == 0) w.TurnSail(goal.Centre - Flat(w.Raft.Position));
            w.Step(Idle);
            w.Events.Clear();
        }
        Assert.Equal(goal.Id, w.Island.Id);
        Assert.True(w.Sighted.Contains(goal.Id));
        Assert.True(k < 60 * 60 * 18, $"{k / 3600} minutes");
    }

    [Fact]
    public void Sailing_for_an_hour_never_changes_island_without_reason()
    {
        var w = new World(9);
        int changes = 0;
        var isle = w.Island;
        for (int k = 0; k < 60 * 60 * 30; k++)
        {
            w.Step(Idle);
            w.Events.Clear();
            if (w.Island == isle) continue;
            Assert.True(Vector2.Distance(w.Island.Centre, Flat(w.Raft.Position)) < Vector2.Distance(isle.Centre, Flat(w.Raft.Position)));
            (isle, changes) = (w.Island, changes + 1);
        }
        Assert.InRange(changes, 1, 20);
        Assert.InRange(w.Sighted.Count, 3, 40);
    }

    [Fact]
    public void A_version_8_save_lost_at_sea_finds_the_castaway_island_ahead()
    {
        // The very game in which the bug of the endless islands was found.
        var w = new World(SaveData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "save-v8.json"))));
        Assert.Equal(Archipelago.HomeId, w.Island.Id);
        Assert.False(w.Island.Wild);
        Assert.True(w.Island.ChestOpen);
        Assert.InRange(Vector2.Distance(w.Island.Centre, Flat(w.Raft.Position)), World.FirstIsland - 1, World.FirstIsland + 1);
        Assert.Equal(12, w.Inventory[Item.Clay]);
        IslandTests.Run(w, 20);
        Assert.Contains(Archipelago.HomeId, w.Sighted);
        Assert.Equal(w.Save().ToJson(), new World(SaveData.FromJson(w.Save().ToJson())).Save().ToJson());
    }

    [Fact]
    public void A_version_9_save_becomes_a_square_raft_with_something_to_catch_soon()
    {
        // One hexagon left, an empty bag, and nothing afloat for ninety metres ahead.
        var w = new World(SaveData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "save-v9.json"))));
        Assert.True(w.Raft.Tiles.Count >= 4);
        Assert.All(new Square[] { default, new(1, 0), new(0, 1), new(1, 1) }, s => Assert.True(w.Raft.Tiles.ContainsKey(s)));
        Assert.Empty(w.Raft.Floors);
        Assert.Equal(4, w.Inventory[Item.Plank]); // the posts and the upper floor
        Assert.Equal(12, w.Inventory[Item.Clay]);
        var near = new HashSet<int>();
        for (int k = 0; k < 60 * 90; k++)
        {
            w.Step(Rich.Idle);
            foreach (var d in w.Debris) if (d.Depth == 0 && Vector2.Distance(Flat(d.Position), Flat(w.Raft.Position)) < 14) near.Add(d.Id);
        }
        Assert.True(near.Count >= 6, $"{near.Count} within reach of the hook in 90 s");
        Assert.Equal(w.Save().ToJson(), new World(SaveData.FromJson(w.Save().ToJson())).Save().ToJson());
    }
}
