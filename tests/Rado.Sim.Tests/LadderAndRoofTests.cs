using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class LadderAndRoofTests
{
    /// <summary>A lookout on posts at the end of a deck of four, and its ladder.</summary>
    static World Lookout(int seed)
    {
        var w = Rich.Deck(seed, 4);
        w.Fauna.Animals.Clear();
        Assert.True(w.Build(new Spot(Piece.Posts, new(1, 0), 0, 0)));
        Assert.True(w.Build(new Spot(Piece.Floor, new(2, 0), 1)));
        Assert.True(w.Build(new Spot(Piece.Ladder, new(1, 0), 0, 0)));
        return w;
    }

    static void Go(World w, float x, float z, float seconds, bool up = false)
    {
        for (int k = 0; k < seconds * 60; k++)
        {
            var way = Vector3.Transform(new Vector3(x, 0, z), w.Raft.Rotation);
            w.Step(new Intents(false, Vector2.Normalize(new(way.X, way.Z)), new Vector2(0, 1), Up: up));
        }
    }

    [Fact]
    public void A_ladder_leads_to_the_floor_above_and_back()
    {
        var w = Lookout(1);
        w.StagePlayer(new(0.6f, 0, 0.1f));
        Go(w, 1, 0, 0.9f);
        Assert.NotNull(w.Player.Rungs);
        Assert.InRange(w.Player.Feet.Y, 0.05f, 1.2f);
        // Hands on the rungs: nobody falls while standing still.
        float held = w.Player.Feet.Y;
        Rich.Run(w, 1, Rich.Idle);
        Assert.Equal(held, w.Player.Feet.Y, 0.001f);
        Go(w, 1, 0, 1.9f);
        Assert.Null(w.Player.Rungs);
        Assert.Equal(Raft.Storey, w.Player.Feet.Y, 0.001f);
        Assert.Equal(new Square(2, 0), Square.FromLocal(w.Player.Feet.X, w.Player.Feet.Z));
        // Back over the edge, facing the sea, down to the deck and on.
        Go(w, -1, 0, 3.2f);
        Assert.Null(w.Player.Rungs);
        Assert.Equal(0, w.Player.Feet.Y, 0.001f);
        Assert.True(w.Player.Feet.X < 1.2f);
    }

    [Fact]
    public void Jumping_lets_go_and_a_wall_upstairs_stops_the_climber()
    {
        var w = Lookout(2);
        w.StagePlayer(new(1.5f, 0, 0));
        Go(w, 1, 0, 1);
        Assert.True(w.Player.Feet.Y > 0.6f);
        Go(w, -1, 0, 0.02f, up: true);
        Assert.Null(w.Player.Rungs);
        Rich.Run(w, 1, Rich.Idle);
        Assert.Equal(0, w.Player.Feet.Y, 0.001f);
        Assert.True(w.Build(new Spot(Piece.Wall, new(2, 0), 1, 2)));
        Go(w, 1, 0, 3);
        Assert.Equal(Raft.Storey, w.Player.Feet.Y, 0.001f);
        Assert.Equal(new Square(1, 0), Square.FromLocal(w.Player.Feet.X, w.Player.Feet.Z));
    }

    [Fact]
    public void A_ladder_keeps_its_foot_and_the_way_up_free()
    {
        var w = Lookout(3);
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Floor, new(1, 0), 1)));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Slope, new(1, 0), 1)));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Stairs, new(1, 0))));
        Assert.False(w.Raft.CanStand(Station.Chest, new(1.9f, 0, 0), 0));
        Assert.True(w.Raft.CanStand(Station.Chest, new(1.25f, 0, 0.2f), 0));
        Assert.True(w.Craft(Recipe.Chest, new Vector3(4.9f, 0, 0)));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Ladder, new(3, 0), 0, 0)));
        Assert.True(w.Raft.CanBuild(new Spot(Piece.Ladder, new(3, 0), 0, 2)));
        // It goes with its floor, and comes back from a save.
        Assert.Equal(w.Raft.Ladders, new World(SaveData.FromJson(w.Save().ToJson())).Raft.Ladders);
        Assert.True(w.Dismantle(new Spot(Piece.Ladder, new(1, 0), 0, 0)));
        Assert.Empty(w.Raft.Ladders);
    }

    static World Hut(int wide, int deep)
    {
        var w = Rich.Player(5);
        for (int ring = 0; ring < wide + deep; ring++) for (int q = 0; q < wide; q++) for (int r = 0; r < deep; r++) w.Build(new Spot(Piece.Foundation, new(q, r)));
        for (int q = 0; q < wide; q++) { w.Build(new Spot(Piece.Wall, new(q, 0), 0, 1)); w.Build(new Spot(Piece.Wall, new(q, deep - 1), 0, 3)); }
        for (int r = 0; r < deep; r++) { w.Build(new Spot(Piece.Wall, new(0, r), 0, 2)); w.Build(new Spot(Piece.Wall, new(wide - 1, r), 0, 0)); }
        for (int ring = 0; ring < 3; ring++) for (int q = 0; q < wide; q++) for (int r = 0; r < deep; r++) w.Build(new Spot(Piece.Slope, new(q, r), 1));
        Assert.Equal(wide * deep, w.Raft.Roofs.Count);
        return w;
    }

    [Theory] [InlineData(1, 1, 0.5f)] [InlineData(2, 2, 1)] [InlineData(3, 2, 1)] [InlineData(3, 3, 1.5f)] [InlineData(4, 3, 1.5f)]
    public void Slanted_squares_close_into_one_roof(int wide, int deep, float high)
    {
        var r = Hut(wide, deep).Raft;
        float top = 0;
        foreach (var c in r.Roofs.Keys)
            for (int k = 0; k <= 10; k++)
                for (int m = 0; m <= 10; m++)
                {
                    float u = k / 10f - 0.5f, v = m / 10f - 0.5f, h = r.RiseAt(c, u, v);
                    top = MathF.Max(top, h);
                    // Distance to the walls of a rectangle, as a carpenter would do it.
                    float x = c.Square.Q + 0.5f + u, z = c.Square.R + 0.5f + v;
                    Assert.Equal(Raft.Slant * MathF.Min(MathF.Min(x, wide - x), MathF.Min(z, deep - z)), h, 0.001f);
                }
        Assert.Equal(high * Raft.Slant, top, 0.001f);
    }

    [Fact]
    public void Neighbours_always_meet_and_a_porch_leans_on_its_house()
    {
        var w = Rich.Player(6);
        w.StageRiches(100000);
        var rng = new Rng(5);
        for (int q = -3; q <= 3; q++) for (int k = -3; k <= 3; k++) w.Build(new Spot(Piece.Foundation, new(q, k)));
        for (int ring = 0; ring < 6; ring++) for (int q = -3; q <= 3; q++) for (int k = -3; k <= 3; k++) { w.Build(new Spot(Piece.Foundation, new(q, k))); w.Build(new Spot(Piece.Posts, new(q, k), 0, 0)); }
        for (int k = 0; k < 60; k++) w.Build(new Spot(k % 5 == 0 ? Piece.Floor : Piece.Slope, new(rng.Int(-3, 4), rng.Int(-3, 4)), 1));
        var r = w.Raft;
        Assert.True(r.Roofs.Count > 15);
        foreach (var c in r.Roofs.Keys)
        {
            var right = c with { Square = new(c.Square.Q + 1, c.Square.R) };
            if (r.Roofs.ContainsKey(right)) for (float v = -0.5f; v <= 0.5f; v += 0.25f) Assert.Equal(r.RiseAt(c, 0.5f, v), r.RiseAt(right, -0.5f, v), 0.001f);
            for (int s = 0; s < 4; s++) if (r.Eaves(c, s)) { var n = Raft.Normal(s); Assert.Equal(0, r.RiseAt(c, n.X / 2, n.Y / 2), 0.001f); }
        }
        // A room upstairs: the roof beside it climbs to its wall.
        var h = Hut(2, 1);
        Assert.True(h.Dismantle(new Spot(Piece.Slope, new(1, 0), 1)));
        Assert.True(h.Build(new Spot(Piece.Floor, new(1, 0), 1)));
        Assert.Equal(0, h.Raft.RiseAt(new(new(0, 0), 1), 0.5f, 0), 0.001f);
        Assert.True(h.Build(new Spot(Piece.Wall, new(1, 0), 1, 2)));
        Assert.Equal(0.5f * Raft.Slant, h.Raft.RiseAt(new(new(0, 0), 1), 0.5f, 0), 0.001f);
    }
}
