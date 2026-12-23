using System.Numerics;
using Rado.Sim;
using Rado.Sim.Sea;
using Xunit;

namespace Rado.Sim.Tests;

static class Rich
{
    /// <summary>What stands there first.</summary>
    public static Fixture On(this Raft r, Square s, int level = 0) => r.Fixtures.First(f => f.Cell == new Cell(s, level));
    public static Fixture On(this Raft r, Cell c) => r.On(c.Square, c.Level);

    public static World Player(int seed)
    {
        var w = new World(seed);
        w.StageRiches(500); w.LearnAll();
        w.Shark.RaftIn = 99999;
        w.Weather.Left = 99999;
        return w;
    }

    /// <summary>A straight deck of n tiles along +X, from the first one.</summary>
    public static World Deck(int seed, int n)
    {
        var w = Player(seed);
        for (int q = 1; q < n; q++) w.Build(new Spot(Piece.Foundation, new Square(q, 0)));
        return w;
    }

    /// <summary>Eats, drinks or throws one of these, wherever it is in the bag.</summary>
    public static bool Serve(this World w, Item i) => Enumerable.Range(0, w.Inventory.Size).Any(s => w.Inventory.At(s) is { Empty: false } p && p.Item == i && w.Consume(w.Inventory, s));

    public static void Run(World w, float seconds, Intents i) { for (int k = 0; k < seconds * 60; k++) w.Step(i); }
    public static readonly Intents Idle = new(false, Vector2.UnitX);
}

public class ResourceTests
{
    [Fact]
    public void Everything_can_be_made_from_what_the_sea_gives()
    {
        // Floating things, barrels and the sea floor, then whatever they allow, until nothing new appears.
        var have = new HashSet<Item> { Item.Gear, Item.Coin, Item.Fish, Item.Coconut, Item.Banana, Item.Milk, Item.Crab, Item.SharkMeat, Item.Jaw, Item.BoarMeat, Item.Leather, Item.Egg, Item.Plank, Item.Plastic, Item.Leaf, Item.Scrap, Item.Potato, Item.Beet, Item.Stone, Item.Sand, Item.Clay, Item.Seaweed, Item.MetalOre, Item.CopperOre };
        for (int k = 0; k < 5; k++)
        {
            foreach (var (raw, made) in Recipes.Smelting.Concat(Recipes.Cooking).Concat(Recipes.Purifying)) if (have.Contains(raw)) have.Add(made);
            if (have.Contains(Item.Bottle)) have.Add(Item.SeaWater);
            foreach (var r in Enum.GetValues<Recipe>()) if (Recipes.Makes(r) is var (item, _) && Recipes.Cost(r).All(c => have.Contains(c.item))) have.Add(item);
        }
        foreach (var i in Enum.GetValues<Item>()) Assert.Contains(i, have);
        foreach (var r in Enum.GetValues<Recipe>()) Assert.All(Recipes.Cost(r), c => Assert.Contains(c.item, have));
        foreach (var p in Enum.GetValues<Piece>()) Assert.All(Recipes.Cost(p), c => Assert.Contains(c.item, have));
    }

    [Fact]
    public void The_smelter_can_be_built_without_already_owning_one()
    {
        var melted = Recipes.Smelting.Values.ToHashSet();
        Assert.DoesNotContain(Recipes.Cost(Recipe.Smelter), c => melted.Contains(c.item));
    }

    [Fact]
    public void Every_sea_floor_resource_lies_within_a_short_sail_and_is_taken_once()
    {
        var reef = new Reef(5);
        var found = new HashSet<Item>();
        for (int x = -12; x < 12; x++) for (int z = -12; z < 12; z++) foreach (var n in reef.InCell(x, z)) found.Add(n.Item);
        Assert.Equal(7, found.Count);

        var w = Rich.Player(5);
        var node = w.Reef.InCell(0, 0).Concat(w.Reef.InCell(1, 0)).Concat(w.Reef.InCell(0, 1)).First();
        w.Player.Swimming = true;
        w.Player.Head = node.Position + Vector3.UnitY * 0.6f;
        int before = w.Inventory[node.Item];
        Assert.Equal(node.Id, w.InReach().Node?.Id);
        Assert.True(w.Use());
        Assert.Equal(before + 2, w.Inventory[node.Item]);
        Assert.NotEqual(node.Id, w.InReach().Node?.Id);
        Assert.NotEqual(node.Id, new World(SaveData.FromJson(w.Save().ToJson())).InReach().Node?.Id);
    }

    [Fact]
    public void The_smelter_turns_ore_into_metal()
    {
        var w = Rich.Player(6);
        Assert.True(w.Craft(Recipe.Smelter, new Cell(default, 0)));
        w.Player.Feet = default;
        w.Inventory.TryTake([(Item.Potato, w.Inventory[Item.Potato]), (Item.Beet, w.Inventory[Item.Beet])]); // no gull to feed instead
        int ingots = w.Inventory[Item.MetalIngot], planks = w.Inventory[Item.Plank];
        Assert.True(w.Use());
        Assert.Equal(planks - 1, w.Inventory[Item.Plank]);
        Assert.False(w.Use());
        Rich.Run(w, 41, Rich.Idle);
        w.Player.Feet = default;
        Assert.True(w.Use());
        Assert.Equal(ingots + 1, w.Inventory[Item.MetalIngot]);
    }
}

public class SailTests
{
    internal static World Sailing(float degreesFromWind, bool open = true, int seed = 3)
    {
        var w = Rich.Player(seed);
        Assert.True(w.Craft(Recipe.Sail, new Cell(default, 0)));
        w.Player.Feet = default;
        float a = w.Wind.Angle + degreesFromWind * MathF.PI / 180;
        Assert.True(w.TurnSail(new Vector2(MathF.Cos(a), MathF.Sin(a))));
        if (open) Assert.True(w.Use());
        Rich.Run(w, 20, Rich.Idle);
        return w;
    }
    static float Downwind(World w) => Vector2.Dot(w.Raft.Velocity, w.Wind.Direction);

    [Fact]
    public void Without_a_sail_the_raft_drifts_downwind_faster_than_the_debris()
    {
        var w = Sailing(0, open: false);
        Assert.InRange(Downwind(w), 1.2f, 1.35f);
        Assert.All(w.Debris.Where(d => !d.Hooked && Vector3.Distance(d.Position, w.Raft.Position) > 40), d => Assert.True(Vector2.Distance(d.Velocity, w.Wind.Current) < 0.05f));
    }

    [Fact]
    public void The_sail_goes_anywhere_and_slower_against_the_wind()
    {
        float with = Sailing(0).Raft.Velocity.Length(), slanted = Sailing(45).Raft.Velocity.Length(), across = Sailing(90).Raft.Velocity.Length();
        Assert.True(with > Raft.Drift * 1.4f && with > slanted && slanted > across && across > 0.3f, $"{with} {slanted} {across}");
        float against = -Downwind(Sailing(180));
        Assert.InRange(against, 1, across - 0.5f);
    }

    [Fact]
    public void The_sail_goes_where_it_points()
    {
        var w = Sailing(60);
        var v = Vector2.Normalize(w.Raft.Velocity);
        float a = w.Wind.Angle + MathF.PI / 3;
        Assert.True(Vector2.Dot(v, new Vector2(MathF.Cos(a), MathF.Sin(a))) > 0.99f);
    }

    [Fact]
    public void More_sails_do_not_go_faster()
    {
        var one = Sailing(0);
        var two = Rich.Player(3);
        foreach (var h in new Square[] { new(0, 0), new(1, 0) })
        {
            Assert.True(two.Craft(Recipe.Sail, new Cell(h, 0)));
            two.Raft.On(h).Open = true;
        }
        Rich.Run(two, 20, Rich.Idle);
        Assert.Equal(one.Raft.Velocity.Length(), two.Raft.Velocity.Length(), 0.01f);
    }

    [Fact]
    public void The_anchor_holds_the_raft_even_under_sail_while_debris_keeps_passing()
    {
        var w = Sailing(0);
        Assert.True(w.Craft(Recipe.Anchor, new Cell(new(1, 0), 0)));
        w.Raft.On(new Square(1, 0)).Open = true;
        Rich.Run(w, 8, Rich.Idle);
        var at = w.Raft.Position;
        Rich.Run(w, 30, Rich.Idle);
        Assert.InRange(Vector2.Distance(new(at.X, at.Z), new(w.Raft.Position.X, w.Raft.Position.Z)), 0, 0.05f);
        Assert.Contains(w.Debris, d => d.Velocity.Length() > 0.2f);
    }

    [Fact]
    public void Paddling_moves_the_raft_even_against_the_wind()
    {
        var w = Rich.Player(4);
        Assert.False(w.Paddle(-w.Wind.Direction));
        w.Craft(Recipe.Paddle);
        for (int k = 0; k < 60 * 20; k++) { w.Paddle(-w.Wind.Direction); w.Step(Rich.Idle); }
        Assert.True(Downwind(w) < -0.2f, Downwind(w).ToString());
    }

    [Fact]
    public void The_wind_turns_with_the_weather_and_never_jumps()
    {
        var w = new World(12);
        float start = w.Wind.Angle, last = start;
        bool turned = false;
        for (int k = 0; k < 60 * 60 * 15; k++)
        {
            w.Step(Rich.Idle);
            Assert.True(MathF.Abs(w.Wind.Angle - last) < 0.001f);
            last = w.Wind.Angle;
            turned |= MathF.Abs(last - start) > 0.2f;
        }
        Assert.True(turned);
    }

}

public class SailingDebrisTests
{
    /// <summary>What Léo asked for: the raft moves, and things to catch come from where it is going.</summary>
    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void Debris_comes_from_ahead_and_within_reach_of_the_hook(int seed)
    {
        var w = new World(seed);
        w.Weather.Left = 9999;
        w.Fauna.Animals.Clear();
        w.Shark.RaftIn = 9999;
        IslandTests.OpenSea(w);
        var start = w.Raft.Position;
        var met = new HashSet<int>();
        int ahead = 0;
        for (int k = 0; k < 60 * 180; k++)
        {
            w.Step(Rich.Idle);
            foreach (var d in w.Debris.Where(d => d.Depth == 0))
            {
                var to = new Vector2(d.Position.X - w.Raft.Position.X, d.Position.Z - w.Raft.Position.Z);
                if (to.Length() < 15 && met.Add(d.Id) && Vector2.Dot(to, w.Raft.Velocity) > 0) ahead++;
            }
        }
        Assert.InRange(Vector3.Distance(start, w.Raft.Position), 200, 260);
        Assert.True(met.Count >= 18, $"{met.Count} met in three minutes");
        Assert.True(ahead >= met.Count * 0.85f, $"{ahead} of {met.Count} from ahead");
    }

    [Fact]
    public void Debris_slides_along_the_hull_instead_of_going_through()
    {
        var w = new World(4);
        Rich.Run(w, 5, Rich.Idle);
        var dir = Vector2.Normalize(w.Raft.Velocity);
        var d = w.Debris.First(x => x.Depth == 0);
        d.Position = w.Raft.Position + new Vector3(dir.X, 0, dir.Y) * 8;
        for (int k = 0; k < 60 * 40; k++)
        {
            w.Step(Rich.Idle);
            var l = w.Raft.WorldToLocal(d.Position);
            Assert.False(w.Raft.Tiles.ContainsKey(Square.FromLocal(l.X, l.Z)));
        }
        Assert.True(Vector2.Dot(new Vector2(d.Position.X - w.Raft.Position.X, d.Position.Z - w.Raft.Position.Z), dir) < 0);
    }

    [Fact]
    public void Even_a_heavy_barrel_left_behind_can_be_reeled_in_under_sail()
    {
        var w = SailTests.Sailing(0);
        var dir = Vector2.Normalize(w.Raft.Velocity);
        var d = w.Debris.First(x => x.Kind == DebrisKind.Barrel);
        d.Position = w.Raft.Position - new Vector3(dir.X, 0, dir.Y) * 12;
        Assert.True(w.Hook.Throw(w.Player.Eyes, Vector3.Normalize(d.Position - w.Player.Eyes), 1));
        for (int k = 0; k < 60 * 8 && w.Debris.Contains(d); k++) w.Step(new Intents(w.Hook.State == HookState.InWater, dir));
        Assert.DoesNotContain(d, w.Debris);
    }

    [Fact]
    public void The_raft_waits_for_whoever_is_overboard()
    {
        var w = SailTests.Sailing(0);
        w.StageSwimmer(0, 6);
        Rich.Run(w, 6, Rich.Idle);
        Assert.InRange(w.Raft.Velocity.Length(), 0, Wind.SeaDrift + 0.05f);
        float gap = Vector3.Distance(w.Player.Head, w.Raft.Position);
        Rich.Run(w, 20, Rich.Idle);
        Assert.InRange(Vector3.Distance(w.Player.Head, w.Raft.Position), gap - 1, gap + 1);
    }

    /// <summary>Ten minutes of sailing, all in all, from several starts.</summary>
    [Theory] [InlineData(0)] [InlineData(80)]
    public void Debris_still_comes_near_a_sailing_raft(float angle)
    {
        int near = 0;
        for (int seed = 0; seed < 4; seed++)
        {
            var w = SailTests.Sailing(angle, seed: seed);
            for (int s = 0; s < 150; s++)
            {
                Rich.Run(w, 1, Rich.Idle);
                if (w.Debris.Any(d => d.Depth == 0 && Vector3.Distance(d.Position, w.Raft.Position) < 20)) near++;
            }
        }
        Assert.True(near > 200, $"{near} s out of 600");
    }
}

public class StructureTests
{
    [Fact]
    public void A_storey_needs_support_and_overhangs_by_two()
    {
        var w = Rich.Deck(1, 6);
        Assert.False(w.Build(new Spot(Piece.Floor, default, 1)));
        Assert.True(w.Build(new Spot(Piece.Posts, default, 0, 2)));
        for (int q = 0; q <= Raft.Overhang; q++) Assert.True(w.Build(new Spot(Piece.Floor, new(q, 0), 1)), $"tile {q}");
        Assert.False(w.Build(new Spot(Piece.Floor, new(Raft.Overhang + 1, 0), 1)));
        Assert.True(w.Build(new Spot(Piece.Posts, new(4, 0), 0, 0)));
        Assert.True(w.Build(new Spot(Piece.Floor, new(4, 0), 1)));
    }

    [Fact]
    public void Half_walls_carry_nothing()
    {
        var w = Rich.Deck(1, 2);
        Assert.True(w.Build(new Spot(Piece.HalfWall, default, 0, 2)));
        Assert.False(w.Build(new Spot(Piece.Floor, default, 1)));
    }

    [Fact]
    public void The_same_side_seen_from_both_tiles_is_one_place()
    {
        var w = Rich.Deck(1, 2);
        Assert.True(w.Build(new Spot(Piece.Wall, default, 0, 0)));
        Assert.False(w.Build(new Spot(Piece.Door, new(1, 0), 0, 2)));
    }

    [Fact]
    public void What_loses_its_support_falls_and_gives_half_back()
    {
        var w = Rich.Deck(1, 4);
        w.Build(new Spot(Piece.Posts, default, 0, 2));
        w.Build(new Spot(Piece.Floor, default, 1));
        w.Build(new Spot(Piece.Floor, new(1, 0), 1));
        w.Build(new Spot(Piece.Wall, new(1, 0), 1, 0));
        w.Build(new Spot(Piece.Roof, new(1, 0), 2));
        Assert.True(w.Craft(Recipe.Smelter, new Cell(default, 1)));
        int planks = w.Inventory[Item.Plank], bricks = w.Inventory[Item.Brick];
        Assert.True(w.Dismantle(new Spot(Piece.Posts, default, 0, 2)));
        Assert.Empty(w.Raft.Floors); Assert.Empty(w.Raft.Edges); Assert.Empty(w.Raft.Roofs);
        // Half of the pieces, all of the machine.
        int Smelter(Item i) => Recipes.Cost(Recipe.Smelter).Where(c => c.item == i).Sum(c => c.n);
        Assert.Equal(planks + 1 + 1 + 1 + 1 + Smelter(Item.Plank), w.Inventory[Item.Plank]);
        Assert.Equal(bricks + Smelter(Item.Brick), w.Inventory[Item.Brick]);
    }

    [Fact]
    public void Dismantling_never_splits_the_deck_nor_makes_a_profit()
    {
        var w = Rich.Deck(1, 6);
        Assert.False(w.Dismantle(new Spot(Piece.Foundation, default)));
        Assert.False(w.Dismantle(new Spot(Piece.Foundation, new(3, 0))));
        Assert.True(w.Dismantle(new Spot(Piece.Foundation, new(5, 0))));
        foreach (var p in Enum.GetValues<Piece>()) Assert.All(Recipes.Cost(p), c => Assert.True(c.n / 2 < c.n));
    }

}

public class RandomBuildingTests
{
    [Fact]
    public void Random_building_never_leaves_anything_hanging()
    {
        var rng = new Rng(77);
        for (int game = 0; game < 12; game++)
        {
            var w = Rich.Player(game);
            w.StageRiches(100000); w.LearnAll();
            for (int k = 0; k < 900; k++)
            {
                var s = new Spot((Piece)rng.Int(0, Enum.GetValues<Piece>().Length), new(rng.Int(-3, 4), rng.Int(-3, 4)), rng.Int(0, 4), rng.Int(0, 4));
                if (k % 4 == 3) w.Dismantle(s); else w.Build(s);
            }
            var r = w.Raft;
            Assert.All(r.Edges.Keys, e => Assert.True(r.TileAt(new(e.Square, e.Level)) != null || r.TileAt(new(e.Other, e.Level)) != null));
            Assert.All(r.Stairs.Keys, c => Assert.NotNull(r.TileAt(c)));
            Assert.All(r.Floors.Keys, c => Assert.False(r.Roofs.ContainsKey(c)));
            // Removing nothing more: a second pass finds nothing to drop.
            var loaded = new World(SaveData.FromJson(w.Save().ToJson())).Raft;
            Assert.Equal((r.Tiles.Count, r.Floors.Count, r.Edges.Count, r.Stairs.Count, r.Ladders.Count, r.Roofs.Count),
                (loaded.Tiles.Count, loaded.Floors.Count, loaded.Edges.Count, loaded.Stairs.Count, loaded.Ladders.Count, loaded.Roofs.Count));
            loaded.Add(new Spot(Piece.Armor, default));
            Assert.Empty(loaded.Remove(new Spot(Piece.Armor, default)));
        }
    }

}

public class StoreyWalkTests
{
    [Fact]
    public void The_player_climbs_the_stairs_walks_upstairs_and_comes_back()
    {
        var w = Rich.Deck(2, 4);
        Assert.True(w.Build(new Spot(Piece.Stairs, new(1, 0), 0, 0)));
        Assert.True(w.Build(new Spot(Piece.Floor, new(2, 0), 1)));
        Assert.True(w.Build(new Spot(Piece.Floor, new(3, 0), 1)));
        w.Player.Feet = default;
        var ahead = w.Raft.LocalToWorld(Vector3.UnitX) - w.Raft.Position;
        var east = new Vector2(ahead.X, ahead.Z);
        Rich.Run(w, 4, new Intents(false, east, Vector2.UnitY));
        Assert.Equal(Raft.Storey, w.Player.Feet.Y, 0.01f);
        Assert.Equal(new Square(3, 0), Square.FromLocal(w.Player.OnRaft.X, w.Player.OnRaft.Y));
        Rich.Run(w, 5, new Intents(false, -east, Vector2.UnitY));
        Assert.Equal(0, w.Player.Feet.Y, 0.01f);
        Assert.False(w.Player.Swimming);
    }

    [Theory] [InlineData(Piece.Wall, false)] [InlineData(Piece.HalfWall, false)] [InlineData(Piece.Window, false)] [InlineData(Piece.Door, true)] [InlineData(Piece.Posts, true)]
    public void Walls_stop_the_player_and_doors_do_not(Piece piece, bool passes)
    {
        var w = Rich.Deck(2, 4);
        Assert.True(w.Build(new Spot(piece, new(1, 0), 0, 0)));
        w.Player.Feet = default;
        var ahead = w.Raft.LocalToWorld(Vector3.UnitX) - w.Raft.Position;
        for (int k = 0; k < 240; k++) w.Step(new Intents(false, new Vector2(ahead.X, ahead.Z), Vector2.UnitY, Up: k is > 60 and < 120));
        if (!w.Player.Swimming) Assert.Equal(passes, w.Player.OnRaft.X > 2.3f);
        else Assert.True(passes);
    }

    [Fact]
    public void Armour_keeps_the_shark_off()
    {
        var w = Rich.Player(8);
        foreach (var h in w.Raft.Tiles.Keys.ToList()) if (h != default) Assert.True(w.Build(new Spot(Piece.Armor, h)));
        w.Shark.RaftIn = 0;
        for (int k = 0; k < 60 * 60; k++) { w.Step(Rich.Idle); Assert.NotEqual(SharkState.Bite, w.Shark.State); }
    }

    [Fact]
    public void Aiming_finds_the_place_in_front_of_the_eyes()
    {
        var w = Rich.Deck(1, 5);
        var eyes = new Vector3(0, 1.62f, 0);
        foreach (var piece in Enum.GetValues<Piece>().Where(p => p is not (Piece.Floor or Piece.Roof or Piece.Slope)))
        {
            var goal = new Spot(piece, piece is Piece.Foundation or Piece.Net ? new(2, 1) : new(2, 0));
            if (w.Raft.Has(goal)) continue;
            var got = w.Raft.AimFree(piece, 0, eyes, Vector3.Normalize(goal.Centre - eyes));
            Assert.NotNull(got);
            Assert.True(w.Raft.CanBuild(got!.Value));
            Assert.InRange(Vector3.Distance(got.Value.Centre, goal.Centre), 0, 0.01f);
        }
    }
}
