using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class IslandTests
{
    internal static readonly Intents Idle = new(false, Vector2.UnitX);
    internal static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    internal static World Calm(int seed)
    {
        var w = new World(seed);
        w.Weather.Left = 99999;
        return w;
    }

    /// <summary>No island on the way: it is far behind.</summary>
    internal static void OpenSea(World w) => w.SetIsland(new Island(Flat(w.Raft.Position) - w.Wind.Direction * 790, 0, 1));

    static World OnLand(int seed, float angle = 0, float inland = 4)
    {
        var w = Calm(seed);
        w.StageIsland(angle, inland);
        w.Step(Idle);
        return w;
    }

    internal static void Run(World w, float seconds, Func<World, Intents>? act = null) { for (int k = 0; k < seconds * 60; k++) w.Step(act?.Invoke(w) ?? Idle); }

    /// <summary>Walks straight to a place, sidestepping what is in the way. True once within reach.</summary>
    internal static bool WalkTo(World w, Vector3 goal, float reach, float seconds = 60)
    {
        float stuck = 0;
        for (int k = 0; k < seconds * 60; k++)
        {
            var to = Flat(goal) - Flat(w.Player.Eyes);
            if (to.Length() < reach) return true;
            stuck = Flat(w.Player.Velocity).Length() < 0.6f ? 0.9f : MathF.Max(0, stuck - World.Dt);
            var dir = Vector2.Normalize(to);
            w.Step(new Intents(false, dir, stuck > 0 ? new Vector2(1, 0.25f) : Vector2.UnitY, 0, w.Player.Swimming));
        }
        return false;
    }

    [Fact]
    public void The_ground_makes_sense_whatever_the_seed()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var i = new Island(new Vector2(100, -40), seed * 0.7f, seed);
            Assert.All(i.Palms, p => Assert.InRange(p.Foot.Y, 0.2f, 14));
            Assert.True(i.Palms.Count > 30 && i.Trees.Count > 12 && i.Bananas.Count > 5 && i.Boulders.Count > 9, $"seed {seed}: {i.Palms.Count} {i.Trees.Count} {i.Bananas.Count} {i.Boulders.Count}");
            Assert.All(i.Finds, f => Assert.True(f.Position.Y > -0.3f, $"seed {seed} {f}"));
            Assert.InRange(i.Hut.Y, 0.7f, 5);
            Assert.InRange(i.Chest.Y - i.Fire.Y, -0.3f, 0.3f);
            // The spring holds its water: its rim is higher everywhere.
            for (int k = 0; k < 36; k++)
            {
                float a = k * MathF.Tau / 36;
                Assert.True(i.HeightAt(i.Spring.X + MathF.Cos(a) * 5.6f, i.Spring.Z + MathF.Sin(a) * 5.6f) > Island.SpringLevel, $"seed {seed} angle {k}");
            }
            Assert.True(i.HeightAt(i.Spring.X, i.Spring.Z) < Island.SpringLevel - 0.6f);
            float top = 0;
            for (int x = -50; x <= 50; x += 2) for (int z = -50; z <= 50; z += 2) top = MathF.Max(top, i.HeightAt(100 + x, -40 + z));
            Assert.InRange(top, 10, 19);
        }
    }

    [Fact]
    public void Walking_never_sinks_into_the_ground_nor_through_trunks()
    {
        for (int seed = 0; seed < 4; seed++)
        {
            var w = OnLand(seed, seed * 90, 8);
            var rng = new Rng((ulong)seed + 5);
            float a = 0;
            for (int k = 0; k < 60 * 120; k++)
            {
                if (k % 90 == 0) a = rng.Range(0, MathF.Tau);
                w.Step(new Intents(false, new Vector2(MathF.Cos(a), MathF.Sin(a)), Vector2.UnitY, 0, k % 200 == 0));
                if (!w.Player.Ashore) continue;
                var g = w.Player.Ground;
                Assert.True(g.Y >= w.Island.HeightAt(g.X, g.Z) - 0.02f);
                Assert.All(w.Island.Palms, p => Assert.True(Vector2.Distance(Flat(p.Foot), Flat(g)) > 0.3f));
                Assert.True(Flat(w.Player.Velocity).Length() < 7);
            }
        }
    }

    [Fact]
    public void The_spring_quenches_and_fills_a_few_bottles_only()
    {
        var w = OnLand(2);
        w.Player.Head = w.Island.Spring + new Vector3(3.6f, 0, 0) is var p ? p with { Y = w.Island.HeightAt(p.X, p.Z) + PlayerBody.EyeHeight } : default;
        w.Survival.Thirst = 5;
        Assert.True(w.Use());
        Assert.Equal(100, w.Survival.Thirst);
        Assert.Equal(6, w.Inventory[Item.Water]);
        w.Use();
        Assert.Equal(6, w.Inventory[Item.Water]);
    }

    [Fact]
    public void Everything_lying_around_can_be_picked_and_comes_back()
    {
        var w = OnLand(3);
        w.LandLife.Step(0, new Rng(1));
        foreach (var f in w.Island.Finds)
        {
            w.Fauna.Animals.Clear();
            w.Player.Head = f.Position with { Y = w.Island.HeightAt(f.Position.X, f.Position.Z) + PlayerBody.EyeHeight };
            for (int tries = 0; tries < 4 && w.Island.IsThere(f.Id, w.Time); tries++) Assert.True(w.Use(), f.ToString());
            Assert.False(w.Island.IsThere(f.Id, w.Time));
            Assert.True(w.Island.IsThere(f.Id, w.Time + f.Regrow));
        }
        foreach (var i in new[] { Item.Coconut, Item.Banana, Item.Plank, Item.Leaf, Item.Stone, Item.Clay }) Assert.True(w.Inventory[i] > 0);
    }

    [Fact]
    public void Goats_run_from_a_runner_and_come_to_patient_hands_with_food()
    {
        var w = OnLand(4, 0, 9);
        var goat = w.Fauna.Animals.First(a => a.Kind == AnimalKind.Goat);
        foreach (var other in w.Fauna.Animals.Where(a => LandLife.Lives(a.Kind) && a != goat).ToList()) w.Fauna.Animals.Remove(other);
        void Beside(float d) { var p = Flat(goat.Position) + Vector2.Normalize(w.Island.Centre - Flat(goat.Position) + new Vector2(0.1f, 0)) * d; w.Player.Head = new Vector3(p.X, w.Island.HeightAt(p.X, p.Y) + PlayerBody.EyeHeight, p.Y); }
        Beside(7);
        for (int k = 0; k < 90 && goat.State != AnimalState.Flee; k++) w.Step(new Intents(false, Vector2.Normalize(Flat(goat.Position) - Flat(w.Player.Head)), Vector2.UnitY));
        Assert.Equal(AnimalState.Flee, goat.State);
        w.Inventory.Add(Item.Beet, 1);
        Run(w, 6);
        Beside(6);
        for (int k = 0; k < 60 * 25 && w.InReach().Beast != goat; k++) w.Step(Idle);
        Assert.Equal(goat, w.InReach().Beast);
        Assert.True(w.Use());
        Assert.Equal(1, w.Inventory[Item.Milk]);
        Assert.Equal(0, w.Inventory[Item.Beet]);
        Assert.Null(w.InReach().Beast); // not again right away
    }

    [Fact]
    public void Crabs_can_be_caught_by_a_runner_and_grilled()
    {
        var w = OnLand(5, 20, 2);
        int caught = 0;
        for (int k = 0; k < 60 * 90 && caught == 0; k++)
        {
            var crab = w.Fauna.Animals.Where(a => a.Kind == AnimalKind.Crab && a.State != AnimalState.Away).MinBy(a => Vector3.Distance(a.Position, w.Player.Ground));
            if (crab == null) { w.Step(Idle); continue; }
            w.Step(new Intents(false, Vector2.Normalize(Flat(crab.Position) - Flat(w.Player.Head) + new Vector2(1e-3f, 0)), Vector2.UnitY));
            if (w.InReach().Beast?.Kind == AnimalKind.Crab && w.Use()) caught++;
        }
        Assert.Equal(1, w.Inventory[Item.Crab]);
        Assert.Equal(Item.GrilledCrab, Recipes.Cooking[Item.Crab]);
    }

    [Fact]
    public void Animals_of_the_island_keep_to_their_places()
    {
        var w = OnLand(6);
        for (int k = 0; k < 60 * 240; k++)
        {
            w.Step(Idle);
            if (k % 30 != 0) continue;
            foreach (var a in w.Fauna.Animals)
                if (a.Kind == AnimalKind.Goat) Assert.InRange(a.Position.Y, 0.3f, 18);
                else if (a.Kind == AnimalKind.Crab && a.State != AnimalState.Away) Assert.InRange(w.Island.Inland(a.Position.X, a.Position.Z), -0.5f, 7);
                else if (a.Kind == AnimalKind.Parrot) Assert.InRange(a.Position.Y, 2, 40);
            Assert.True(w.Island.Inland(w.Shark.Position.X, w.Shark.Position.Z) < -19, "the shark came to the beach");
        }
    }

    [Fact]
    public void Debris_washes_ashore_and_can_be_picked()
    {
        var w = OnLand(7);
        w.Step(Idle);
        var d = w.Debris.First(x => x.Depth == 0);
        var up = Vector2.Normalize(Flat(w.Raft.Position) - w.Island.Centre);
        var off = w.Island.Centre - w.Wind.Direction * 60;
        d.Position = new Vector3(off.X, 0, off.Y);
        Run(w, 100);
        Assert.Contains(d, w.Debris);
        Assert.Equal(0, d.Velocity.Length());
        Assert.InRange(w.Island.HeightAt(d.Position.X, d.Position.Z), -0.35f, 0.3f);
    }

    [Fact]
    public void Another_island_waits_ahead_once_the_first_is_far_behind()
    {
        var w = Calm(8);
        var first = w.Island;
        w.Raft.Position = new Vector3(first.Centre.X + World.NextIsland + 80, 0, first.Centre.Y);
        w.Step(Idle);
        Assert.NotEqual(first.Centre, w.Island.Centre);
        Assert.InRange(Vector2.Distance(w.Island.Centre, Flat(w.Raft.Position)), World.NextIsland - 5, World.NextIsland + 5);
        Assert.Equal(w.Island.Seed, new World(SaveData.FromJson(w.Save().ToJson())).Island.Seed);
        // It stays there: once, a new one was made at every step, and nobody could ever reach it.
        var second = w.Island;
        Run(w, 5);
        Assert.Same(second, w.Island);
    }

    [Fact]
    public void A_line_cast_from_the_beach_lands_in_the_water()
    {
        var w = OnLand(9, 40, 1);
        w.Inventory.Add(Item.Plank, 20); w.Inventory.Add(Item.Rope, 20); w.Inventory.Add(Item.Nail, 20);
        Assert.True(w.Craft(Recipe.Rod));
        var sea = Vector2.Normalize(Flat(w.Player.Head) - w.Island.Centre);
        Assert.False(w.Fishing.Cast(new Vector3(-sea.X, 0, -sea.Y), 1));
        Assert.True(w.Fishing.Cast(new Vector3(sea.X, 0, sea.Y), 0.3f));
        Assert.True(w.Island.HeightAt(w.Fishing.Float.X, w.Fishing.Float.Z) < -0.4f);
        Run(w, 3);
        Assert.NotEqual(LineState.In, w.Fishing.State);
    }
}

public class IslandSaveTests
{
    [Fact]
    public void A_game_saved_on_the_island_continues_exactly()
    {
        var a = IslandTests.Calm(11);
        a.StageIsland(10, 5);
        a.Inventory.Add(Item.Beet, 5);
        static Intents Act(int k) => new(false, new Vector2(MathF.Cos(k * 0.004f), MathF.Sin(k * 0.004f)), k % 500 < 300 ? Vector2.UnitY : Vector2.Zero, 0, k % 700 == 0);
        for (int k = 0; k < 2400; k++) { a.Step(Act(k)); if (k % 60 == 0) a.Use(); }
        var b = new World(SaveData.FromJson(a.Save().ToJson()));
        Assert.True(b.Player.Ashore);
        for (int k = 0; k < 2400; k++) { a.Step(Act(k)); b.Step(Act(k)); if (k % 60 == 0) { a.Use(); b.Use(); } }
        Assert.Equal(a.Save().ToJson(), b.Save().ToJson());
    }

    [Fact]
    public void A_version_5_save_finds_an_island_ahead()
    {
        var w = new World(SaveData.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "save-v5.json"))));
        Assert.True(w.HasTool(Recipe.Flippers) && w.Player.Swimming && !w.Player.Ashore);
        Assert.InRange(Vector2.Distance(w.Island.Centre, new(w.Raft.Position.X, w.Raft.Position.Z)), World.FirstIsland - 1, World.FirstIsland + 1);
        for (int k = 0; k < 3000; k++) w.Step(new Intents(false, Vector2.UnitX));
    }
}

public class IslandArrivalTests
{
    static readonly Intents Idle = IslandTests.Idle;
    static Vector2 Flat(Vector3 v) => IslandTests.Flat(v);
    static World Calm(int seed) => IslandTests.Calm(seed);

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void The_raft_drifts_to_the_island_waits_then_leaves_by_itself(int seed)
    {
        var w = Calm(seed);
        bool seen = false;
        int k = 0;
        for (; k < 60 * 300 && !w.Raft.Held; k++) { w.Step(Idle); seen |= w.Events.Any(e => e.Kind == GameEventKind.LandAhead); w.Events.Clear(); }
        Assert.True(seen);
        Assert.True(w.Raft.Held, "never reached the beach");
        var beached = w.Raft.Position;
        IslandTests.Run(w, 20);
        Assert.InRange(Vector2.Distance(Flat(beached), Flat(w.Raft.Position)), 0, 2);
        Assert.All(w.Debris, d => Assert.True(w.Island.HeightAt(d.Position.X, d.Position.Z) < 0.4f, $"debris in the jungle: {d.Kind} {d.Id} next {w.Debris.Max(x => x.Id)} at height {w.Island.HeightAt(d.Position.X, d.Position.Z):0.0} depth {d.Depth} hooked {d.Hooked}"));
        for (k = 0; k < 60 * 360 && w.Island.Covers(w.Raft.Position.X, w.Raft.Position.Z); k++)
        {
            w.Step(Idle);
            Assert.True(w.Island.HeightAt(w.Raft.Position.X, w.Raft.Position.Z) < 0, "the raft climbed the beach");
        }
        Assert.False(w.Island.Covers(w.Raft.Position.X, w.Raft.Position.Z), "stuck on the island");
    }
}

public class IslandVisitTests
{
    static readonly Intents Idle = IslandTests.Idle;
    static Vector2 Flat(Vector3 v) => IslandTests.Flat(v);
    static World Calm(int seed) => IslandTests.Calm(seed);

    [Theory] [InlineData(5)] [InlineData(6)]
    public void A_castaway_goes_ashore_opens_the_chest_and_comes_back(int seed)
    {
        var w = Calm(seed);
        for (int k = 0; k < 60 * 300 && !w.Raft.Held; k++) w.Step(Idle);
        var isle = w.Island;
        for (int k = 0; k < 60 * 20 && w.Player.Aboard; k++) { var d = Vector2.Normalize(isle.Centre - Flat(w.Player.Eyes)); w.Step(new Intents(false, d, Vector2.UnitY, 0, true)); }
        Assert.False(w.Player.Aboard);
        Assert.True(IslandTests.WalkTo(w, isle.Fire, 1.5f, 90), "never reached the camp");
        Assert.True(w.Player.Ashore);
        Assert.True(IslandTests.WalkTo(w, isle.Chest, 1.7f));
        int gears = w.Inventory[Item.Gear];
        Assert.Equal(IslandPlace.Chest, w.InReach().Place);
        Assert.True(w.Use());
        Assert.Equal(gears + 2, w.Inventory[Item.Gear]);
        Assert.NotEqual(IslandPlace.Chest, w.InReach().Place);
        var moored = Flat(w.Raft.Position);
        IslandTests.Run(w, 120);
        Assert.InRange(Vector2.Distance(moored, Flat(w.Raft.Position)), 0, 1);
        Assert.True(IslandTests.WalkTo(w, isle.Fire, 1.5f));
        for (int k = 0; k < 60 * 90 && !w.Player.Aboard; k++)
        {
            var to = Flat(w.Raft.Position) - Flat(w.Player.Eyes);
            w.Step(new Intents(false, Vector2.Normalize(to), k % 200 < 160 ? Vector2.UnitY : Vector2.One, 0, w.Player.CanClimb || w.Player.Swimming));
        }
        Assert.True(w.Player.Aboard, "could not come back on board");
    }
}

public class NightTests
{
    static World Night(int seed) { var w = new World(seed, 21); w.Weather.Left = 99999; return w; }

    [Fact]
    public void Sleeping_in_the_hammock_brings_the_morning_and_finishes_the_cooking()
    {
        var w = Night(3);
        foreach (var i in Enum.GetValues<Item>()) w.Inventory.Add(i, 30);
        var bed = new Cell(new Hex(1, 0), 0);
        Assert.True(w.Craft(Recipe.Hammock, bed));
        Assert.True(w.Craft(Recipe.Grill, new Cell(new Hex(0, 0), 0)));
        var grill = w.Raft.TileAt(new Cell(new Hex(0, 0), 0))!;
        (grill.Melting, grill.MeltLeft) = (Item.Fish, 25);
        w.Fauna.Animals.Clear();
        w.Player.PutOnDeck(new Hex(1, 0).ToLocal() + new Vector2(0.4f, 0));
        w.Survival.Health = 40;
        float thirst = w.Survival.Thirst;
        Assert.Equal(bed, w.InReach().Station);
        Assert.True(w.Use());
        Assert.InRange(w.Hour, 6.9f, 7.1f);
        Assert.True(w.IsDaylight && w.Survival.Health > 90);
        Assert.InRange(w.Survival.Thirst, thirst - 25, thirst - 10);
        IslandTests.Run(w, 1);
        Assert.InRange(grill.MeltLeft, -0.1f, 0);
        Assert.False(w.Use()); // it is day
        Assert.InRange(w.Hour, 6.9f, 7.2f);
    }

    [Fact]
    public void Nobody_dies_in_their_sleep()
    {
        var w = Night(3);
        w.StageIsland(0, 4);
        w.StageAt(new Vector2(w.Island.Bed.X, w.Island.Bed.Z) + Vector2.Normalize(IslandTests.Flat(w.Island.Fire - w.Island.Bed)) * 0.8f);
        (w.Survival.Thirst, w.Survival.Hunger) = (6, 20);
        Assert.Equal(IslandPlace.Bed, w.InReach().Place);
        Assert.True(w.Use());
        Assert.Equal(6, w.Survival.Thirst);
        Assert.InRange(w.Survival.Hunger, 6, 20);
        Assert.True(w.Player.Ashore);
    }

    [Fact]
    public void The_hearth_is_lit_cooks_and_goes_out()
    {
        var w = Night(4);
        w.StageIsland(0, 4);
        w.StageAt(IslandTests.Flat(w.Island.Fire) + new Vector2(1.1f, 0));
        w.Fauna.Animals.Clear();
        w.Inventory.TryTake([(Item.Plank, w.Inventory[Item.Plank])]);
        Assert.False(w.Use());
        w.Inventory.Add(Item.Plank, 3);
        Assert.True(w.Use());
        Assert.Equal(1, w.Inventory[Item.Plank]);
        w.Inventory.Add(Item.Crab, 1);
        Assert.True(w.Use());
        Assert.Equal(1, w.Inventory[Item.GrilledCrab]);
        Assert.Equal(new World(SaveData.FromJson(w.Save().ToJson())).Island.Burning, w.Island.Burning);
        IslandTests.Run(w, 300);
        Assert.Equal(0, w.Island.Burning);
    }
}

public class WildIslandTests
{
    [Fact]
    public void Islands_after_the_first_are_wild_and_each_its_own()
    {
        var tops = new List<float>();
        int seed = 0;
        for (int n = 0; n < 40; n++)
        {
            seed = Island.SeedAfter(seed);
            var i = new Island(new Vector2(100, -40), n * 0.7f, seed);
            Assert.True(i.Wild);
            Assert.True(i.Palms.Count > 30 && i.Trees.Count > 12 && i.Bananas.Count > 5 && i.Boulders.Count > 9, $"{n}: {i.Palms.Count} {i.Trees.Count} {i.Bananas.Count} {i.Boulders.Count}");
            Assert.All(i.Finds, f => Assert.True(f.Position.Y > -0.3f, $"{n} {f}"));
            Assert.True(i.Finds.Count(f => f.Kind == FindKind.Iron) >= 3 && i.Finds.Count(f => f.Kind == FindKind.Copper) >= 3);
            for (int k = 0; k < 36; k++)
            {
                float a = k * MathF.Tau / 36;
                Assert.True(i.HeightAt(i.Spring.X + MathF.Cos(a) * 5.6f, i.Spring.Z + MathF.Sin(a) * 5.6f) > Island.SpringLevel, $"{n} angle {k}");
            }
            float top = 0;
            for (int x = -50; x <= 50; x += 2) for (int z = -50; z <= 50; z += 2) top = MathF.Max(top, i.HeightAt(100 + x, -40 + z));
            Assert.InRange(top, 6, 24);
            tops.Add(top);
        }
        Assert.True(tops.Max() - tops.Min() > 5);
    }

    [Fact]
    public void Eyes_never_enter_a_leaning_trunk()
    {
        for (int seed = 0; seed < 10; seed++)
        {
            var i = new Island(new Vector2(100, -40), seed * 0.7f, seed);
            foreach (var p in i.Palms)
                for (float h = 0; h < 1.75f; h += 0.1f)
                {
                    var t = p.TrunkAt(h / (p.Crown.Y - p.Foot.Y));
                    var out_ = i.Collide(new Vector2(t.X + 0.01f, t.Z), 0.3f);
                    Assert.True(Vector2.Distance(out_, new(t.X, t.Z)) > 0.3f, $"seed {seed} height {h}");
                }
        }
    }

    [Fact]
    public void A_wild_island_has_no_camp_and_stays_wild_in_a_save()
    {
        var w = IslandTests.Calm(5);
        Assert.False(w.Island.Wild);
        w.StageWild();
        w.StageIsland(0, 4);
        Assert.True(w.Island.Wild);
        foreach (var place in new[] { w.Island.Chest, w.Island.Fire, w.Island.Bed, w.Island.Journal })
        {
            w.StageAt(IslandTests.Flat(place) + new Vector2(0.8f, 0));
            Assert.Equal(IslandPlace.None, w.InReach().Place);
        }
        Assert.True(new World(SaveData.FromJson(w.Save().ToJson())).Island.Wild);
        foreach (var i in Enum.GetValues<Goal>()) if (i is not (Goal.Chest or Goal.Hearth)) w.Goals.Reach(i);
        Assert.Null(w.Goals.Next); // nothing left that could never be done
    }

    [Fact]
    public void The_treasure_takes_a_paddle_and_three_strokes()
    {
        var w = IslandTests.Calm(5);
        w.StageWild();
        w.StageIsland(0, 4);
        w.StageAt(IslandTests.Flat(w.Island.Treasure) + new Vector2(0.4f, 0));
        Assert.Equal(IslandPlace.Treasure, w.InReach().Place);
        Assert.False(w.Use());
        Assert.Equal(0, w.Island.Digs);
        w.Give(Item.Plank, 20);
        w.Give(Item.Rope, 20);
        Assert.True(w.Craft(Recipe.Paddle));
        int gears = w.Inventory[Item.Gear];
        Assert.True(w.Use());
        Assert.True(w.Use());
        Assert.Equal(gears, w.Inventory[Item.Gear]);
        // A hole half dug is still there after loading.
        w = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal(2, w.Island.Digs);
        Assert.True(w.Use());
        Assert.Equal(gears + 2, w.Inventory[Item.Gear]);
        Assert.NotEqual(IslandPlace.Treasure, w.InReach().Place);
    }

    [Fact]
    public void Every_wild_island_hides_its_treasure_on_dry_open_ground()
    {
        for (int seed = 1; seed <= 40; seed++)
        {
            var isle = new Island(new Vector2(900, 200), seed * 0.7f, -seed);
            var at = IslandTests.Flat(isle.Treasure);
            Assert.True(isle.Treasure.Y > 0.2f, $"seed {seed}: under water");
            Assert.Equal(at, isle.Collide(at, 0.4f));
            Assert.True(Vector2.Distance(at, IslandTests.Flat(isle.Spring)) > 5, $"seed {seed}: in the spring");
        }
    }
}
