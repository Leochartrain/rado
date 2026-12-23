using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class FixtureTests
{
    static Vector3 P(float x, float z, float y = 0) => new(x, y, z);

    static World Alone(int seed, int squares = 4)
    {
        var w = Rich.Deck(seed, squares);
        w.Fauna.Animals.Clear();
        return w;
    }

    static void Walk(World w, Vector2 way, float seconds)
    {
        for (int k = 0; k < seconds * 60; k++)
        {
            var world = Vector3.Transform(new Vector3(way.X, 0, way.Y), w.Raft.Rotation);
            w.Step(new Intents(false, Vector2.Normalize(new(world.X, world.Z)), new Vector2(0, 1)));
        }
    }

    [Fact]
    public void Several_things_share_a_square_as_long_as_they_do_not_overlap()
    {
        var w = Alone(1);
        Assert.True(w.Craft(Recipe.Crate, P(-0.4f, 0)));
        Assert.True(w.Craft(Recipe.Crate, P(0.1f, 0)));
        Assert.False(w.Craft(Recipe.Crate, P(0.3f, 0))); // through the second one
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.NoSpot);
        // Turned a quarter, it is wider: no room where there was some.
        Assert.True(w.Raft.CanStand(Station.Crate, P(0.56f, 0), 0));
        Assert.False(w.Raft.CanStand(Station.Crate, P(0.56f, 0), MathF.PI / 2));
        Assert.True(w.Raft.CanStand(Station.Crate, P(0.74f, 0), MathF.PI / 2));
        // A rug goes under everything, but not under another rug.
        Assert.True(w.Craft(Recipe.Rug, P(0.1f, 0.1f)));
        Assert.False(w.Raft.CanStand(Station.Rug, P(0.6f, 0), 0));
    }

    [Fact]
    public void A_thing_needs_floor_under_every_corner_and_no_wall_through_it()
    {
        var w = Alone(2, 2);
        Assert.False(w.Raft.CanStand(Station.Bed, P(2.1f, 0), 0)); // over the edge
        Assert.False(w.Raft.CanStand(Station.Chest, P(20, 0), 0));
        Assert.True(w.Raft.CanStand(Station.Chest, P(0.75f, 0), 0)); // across two squares
        Assert.True(w.Build(new Spot(Piece.Wall, default, 0, 0)));
        Assert.False(w.Raft.CanStand(Station.Chest, P(0.75f, 0), 0));
        // It slides against the wall, then along the edge of the deck.
        var by = w.Raft.Settle(Station.Chest, P(0.6f, 0), 0);
        Assert.InRange(by.X, 0.30f, 0.42f);
        Assert.True(w.Raft.CanStand(Station.Chest, by, 0));
        var edge = w.Raft.Settle(Station.Chest, P(-0.7f, 0), 0);
        Assert.InRange(edge.X, -0.46f, -0.40f);
        // And nothing is built through a thing.
        Assert.True(w.Craft(Recipe.Table, P(1.5f, 0.6f)));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Wall, new Square(1, 0), 0, 3)));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Stairs, new Square(1, 0))));
    }

    [Fact]
    public void Furniture_stops_the_body_which_slides_around_it()
    {
        var w = Alone(3);
        Assert.True(w.Craft(Recipe.Table, P(1.2f, 0), MathF.PI / 2));
        w.StagePlayer(P(0, 0.05f));
        Walk(w, Vector2.UnitX, 0.5f);
        Assert.InRange(w.Player.Feet.X, 0.4f, 0.78f); // against the side of the table, 0.24 thick
        Walk(w, Vector2.Normalize(new(1, 1)), 1.6f);
        Assert.True(w.Player.Feet.Z > 0.5f || w.Player.Feet.X > 1.6f, $"stuck at {w.Player.Feet}");
        foreach (var f in w.Raft.Fixtures) Assert.True(f.Slab.Distance(w.Player.OnRaft) > 0.17f);
    }

    [Fact]
    public void Nobody_stays_inside_a_thing_put_down_on_them()
    {
        var w = Alone(4);
        w.StagePlayer(P(1.5f, 0.1f));
        Assert.True(w.Craft(Recipe.Chest, P(1.5f, 0)));
        Rich.Run(w, 0.5f, Rich.Idle);
        Assert.True(w.Raft.Fixtures[0].Slab.Distance(w.Player.OnRaft) > 0.17f, $"{w.Player.Feet}");
        Assert.True(w.Player.Aboard);
    }

    [Fact]
    public void One_jumps_on_a_chest_and_falls_off_it()
    {
        var w = Alone(5);
        Assert.True(w.Craft(Recipe.Crate, P(1.3f, 0)));
        w.StagePlayer(P(0.4f, 0));
        Walk(w, Vector2.UnitX, 0.6f);
        Assert.Equal(0, w.Player.Feet.Y, 0.01f);
        var ahead = Vector3.Transform(Vector3.UnitX, w.Raft.Rotation);
        for (int k = 0; k < 20; k++) w.Step(new Intents(false, new(ahead.X, ahead.Z), new Vector2(0, 1), Up: k < 2));
        Rich.Run(w, 0.4f, Rich.Idle);
        Assert.Equal(0.42f, w.Player.Feet.Y, 0.01f);
        Walk(w, Vector2.UnitX, 1.2f);
        Assert.Equal(0, w.Player.Feet.Y, 0.01f);
        Assert.True(w.Player.Feet.X > 1.7f);
    }

    [Fact]
    public void Small_things_stand_on_a_table_and_come_back_with_it()
    {
        var w = Alone(6);
        Assert.True(w.Craft(Recipe.Table, P(1.5f, 0)));
        float top = Fixture.Of(Station.Table).High;
        Assert.True(w.Craft(Recipe.Vase, P(1.2f, 0, top)));
        Assert.False(w.Raft.CanStand(Station.Vase, P(1.3f, 0, top), 0)); // the place is taken
        Assert.True(w.Raft.CanStand(Station.OilLamp, P(1.8f, 0, top), 0));
        Assert.False(w.Raft.CanStand(Station.Chair, P(1.8f, 0, top), 0));
        Assert.False(w.Raft.CanStand(Station.Vase, P(1.5f, 0), 0)); // under it
        // The eyes meet the top of the table first.
        var eyes = P(0.2f, 0, PlayerBody.EyeHeight);
        var look = Vector3.Normalize(P(1.6f, 0, top) - eyes);
        Assert.Equal(top, w.Raft.AimFloor(Station.Vase, P(0.2f, 0), eyes, look).Y, 0.001f);
        Assert.Equal(0, w.Raft.AimFloor(Station.Chair, P(0.2f, 0), eyes, look).Y, 0.001f);
        int planks = w.Inventory[Item.Plank], glass = w.Inventory[Item.Clay];
        Assert.True(w.Dismantle(w.Raft.All(Station.Table).Single()));
        Assert.Empty(w.Raft.Fixtures);
        Assert.Equal(planks + Recipes.Cost(Recipe.Table).Where(c => c.item == Item.Plank).Sum(c => c.n), w.Inventory[Item.Plank]);
        Assert.Equal(glass + Recipes.Cost(Recipe.Vase).Where(c => c.item == Item.Clay).Sum(c => c.n), w.Inventory[Item.Clay]);
    }

    [Fact]
    public void The_key_acts_on_what_the_eyes_meet_among_machines_side_by_side()
    {
        var w = Alone(7);
        Assert.True(w.Craft(Recipe.Purifier, P(1.6f, -0.4f)));
        Assert.True(w.Craft(Recipe.Grill, P(1.6f, 0.34f)));
        w.StagePlayer(P(0.5f, 0));
        foreach (var f in w.Raft.Fixtures.ToList())
        {
            var to = Vector3.Normalize(Vector3.Transform(f.At + Vector3.UnitY * 0.3f - w.Player.Feet - Vector3.UnitY * PlayerBody.EyeHeight, w.Raft.Rotation));
            w.Step(new Intents(false, Vector2.Normalize(new(to.X, to.Z)), LookY: to.Y));
            Assert.Equal(f, w.InReach().Fixture);
        }
        // Behind the back, out of reach.
        w.Step(new Intents(false, -Vector2.UnitX, LookY: -0.3f));
        Assert.Null(w.InReach().Fixture);
    }

    [Fact]
    public void Things_are_saved_where_they_were_put()
    {
        var w = Alone(8);
        Assert.True(w.Craft(Recipe.Chest, P(1.1f, 0.2f), 0.7f));
        w.Raft.Fixtures[0].Store!.Add(Item.Rope, 3);
        Assert.True(w.Craft(Recipe.Grill, P(2.2f, -0.1f), 2));
        w.Raft.Fixtures[1].Jobs[1].Start(Item.Fish, 12);
        var again = new World(SaveData.FromJson(w.Save().ToJson())).Raft;
        Assert.Equal(w.Raft.Fixtures.Select(f => (f.Station, f.At, f.Turn)), again.Fixtures.Select(f => (f.Station, f.At, f.Turn)));
        Assert.Equal(3, again.Fixtures[0].Store![Item.Rope]);
        Assert.Equal((null, Item.Fish, 12), (again.Fixtures[1].Jobs[0].What, again.Fixtures[1].Jobs[1].What, again.Fixtures[1].Jobs[1].Left));
    }

    [Theory] [InlineData(0)] [InlineData(0.6f)] [InlineData(2.2f)]
    public void Rectangles_touch_or_not_and_slide_off_each_other(float turn)
    {
        var a = new Slab(new(1, 2), 0.5f, 0.2f, turn);
        Assert.True(a.Distance(a.ToRaft(new(0.7f, 0))) is > 0.19f and < 0.21f);
        Assert.True(a.Distance(a.At) is > -0.21f and < -0.19f);
        Assert.Equal(0.3f, a.Distance(a.Push(a.ToRaft(new(0.1f, 0.15f)), 0.3f)), 0.001f);
        var b = new Slab(a.ToRaft(new(0.6f, 0.1f)), 0.3f, 0.3f, turn + 0.4f);
        Assert.True(a.Meets(b));
        var moved = b with { At = b.At + b.Off(a) * 1.01f };
        Assert.False(a.Meets(moved));
        Assert.True(Vector2.Distance(moved.At, b.At) < 0.4f);
    }
}
