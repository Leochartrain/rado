using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class HookTests
{
    static readonly Intents Reel = new(true, Vector2.UnitX);
    static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    static Vector3 Hand(World w) => w.Player.Eyes + new Vector3(0.27f, -0.25f, 0);
    static Vector3 Look(World w, Vector3 at) => Vector3.Normalize(at - w.Player.Eyes);

    /// <summary>A sea with nothing in it but what the test puts there.</summary>
    static World Empty(float wind = 0)
    {
        var w = wind == 0 ? Rich.Player(5) : SailTests.Sailing(0);
        w.Debris.Clear();
        return w;
    }

    static Debris Float(World w, float ahead, float aside, DebrisKind kind = DebrisKind.Plank, Vector2 speed = default)
    {
        var at = w.Player.Eyes + new Vector3(ahead, 0, aside);
        var d = new Debris { Id = 9000 + w.Debris.Count, Kind = kind, Velocity = speed, Position = at with { Y = w.Waves.HeightAt(at.X, at.Z, w.WaveTime) } };
        w.Debris.Add(d);
        return d;
    }

    static void Land(World w)
    {
        for (int k = 0; k < 60 * 4 && w.Hook.State == HookState.Flying; k++) { w.Step(Rich.Idle); w.Debris.RemoveAll(d => d.Id < 9000); }
        Assert.Equal(HookState.InWater, w.Hook.State);
    }

    static float ReelIn(World w)
    {
        int k = 0;
        for (; k < 60 * 20 && w.Hook.State != HookState.Idle; k++) { w.Step(Reel); w.Debris.RemoveAll(d => d.Id < 9000); }
        Assert.Equal(HookState.Idle, w.Hook.State);
        return k / 60f;
    }

    [Theory] [InlineData(0, 0)] [InlineData(0, 90)] [InlineData(1, 0)] [InlineData(1, 90)] [InlineData(1, 200)]
    public void It_falls_straight_ahead_even_from_a_raft_under_sail(int wind, float angle)
    {
        foreach (float down in new[] { 0.12f, 0.2f, 0.35f })
        {
            var w = Empty(wind);
            var way = new Vector3(MathF.Cos(angle * MathF.PI / 180), 0, MathF.Sin(angle * MathF.PI / 180));
            var look = Vector3.Normalize(way - Vector3.UnitY * down);
            var promised = w.Hook.Aim(Hand(w), look, 1).Landing - w.Player.Eyes;
            Assert.True(w.Hook.Throw(Hand(w), look, 1));
            Land(w);
            var got = Flat(w.Hook.Position - w.Player.Eyes);
            var side = MathF.Abs(got.X * way.Z - got.Y * way.X);
            Assert.True(side < 0.5f, $"{side} m aside, down {down}");
            Assert.InRange(got.Length(), Flat(promised).Length() - 0.9f, Flat(promised).Length() + 0.9f);
        }
    }

    [Theory] [InlineData(0, 6, 1)] [InlineData(0, 12, -4)] [InlineData(1, 5, 3)] [InlineData(1, 12, 9)] [InlineData(1, -8, -14)]
    public void A_throw_at_something_adrift_catches_it(int wind, float ahead, float aside)
    {
        var w = Empty(wind);
        var d = Float(w, ahead, aside, DebrisKind.Plastic, w.Wind.Current);
        var aim = w.Hook.Aim(Hand(w), Look(w, d.Position), 1);
        Assert.Same(d, aim.Target);
        w.Hook.Throw(Hand(w), Look(w, d.Position), 1);
        Land(w);
        Assert.Contains(d.Id, w.Hook.Caught);
        int before = w.Inventory[Item.Plastic];
        ReelIn(w);
        Assert.True(w.Inventory[Item.Plastic] > before);
    }

    [Fact]
    public void Thrown_behind_something_it_catches_it_on_the_way_back()
    {
        var w = Empty();
        var d = Float(w, 9, 0.7f);
        // Over it, a little to the side, and far enough not to be meant for it.
        w.Hook.Throw(Hand(w), Vector3.Normalize(new Vector3(1, -0.06f, 0.045f)), 1);
        Land(w);
        Assert.Empty(w.Hook.Caught);
        Assert.True(w.Hook.Position.X > d.Position.X + 2);
        int before = w.Inventory[Item.Plank];
        ReelIn(w);
        Assert.Equal(before + 2, w.Inventory[Item.Plank]);
        Assert.DoesNotContain(d, w.Debris);
    }

    [Fact]
    public void One_pull_brings_back_everything_on_its_way()
    {
        var w = Empty();
        for (int k = 0; k < 4; k++) Float(w, 6 + 3 * k, k % 2 * 0.8f, (DebrisKind)(k % 3));
        w.Hook.Throw(Hand(w), Vector3.Normalize(new Vector3(1, -0.04f, 0.02f)), 1);
        Land(w);
        ReelIn(w);
        Assert.Empty(w.Debris.Where(d => d.Id >= 9000));
    }

    [Fact]
    public void It_comes_back_in_a_few_seconds_whatever_it_holds()
    {
        foreach (var (reinforced, kind, most) in new[] { (false, DebrisKind.Plank, 3.4f), (false, DebrisKind.Barrel, 4.2f), (true, DebrisKind.Plank, 2.6f) })
        {
            var w = Empty(1);
            if (reinforced) { w.Craft(Recipe.ReinforcedHook); Assert.True(w.Inventory.Grab(Item.IronHook)); }
            var d = Float(w, 18, 0, kind);
            w.Hook.Throw(Hand(w), Look(w, d.Position), 1);
            Land(w);
            float took = ReelIn(w);
            Assert.True(took < most, $"{kind}: {took} s");
            Assert.DoesNotContain(d, w.Debris);
        }
    }

    [Fact]
    public void A_short_swing_falls_short_and_a_better_rope_goes_further()
    {
        var w = Empty();
        var look = Vector3.Normalize(new Vector3(1, -0.03f, 0));
        float Far(float charge) => Flat(w.Hook.Aim(Hand(w), look, charge).Landing - w.Player.Eyes).Length();
        Assert.InRange(Far(0), 3, 5);
        Assert.InRange(Far(0.5f), 10, 14);
        Assert.InRange(Far(1), 18, 20.5f);
        w.Craft(Recipe.ReinforcedHook);
        Assert.True(w.Inventory.Grab(Item.IronHook));
        Assert.InRange(Far(1), 28, 30.5f);
    }

    [Fact]
    public void Called_back_it_lets_go_at_once()
    {
        var w = Empty();
        var d = Float(w, 10, 0);
        w.Hook.Throw(Hand(w), Look(w, d.Position), 1);
        Land(w);
        Assert.True(d.Hooked);
        w.Hook.Recall();
        Assert.False(d.Hooked);
        Assert.Equal(HookState.Idle, w.Hook.State);
        Assert.Contains(d, w.Debris);
    }

    [Fact]
    public void On_the_deck_it_comes_straight_back_to_the_hand()
    {
        var w = Rich.Deck(5, 8);
        w.Events.Clear();
        w.Hook.Throw(Hand(w), Vector3.Normalize(new Vector3(1, -0.5f, 0)), 1);
        for (int k = 0; k < 120 && w.Hook.State == HookState.Flying; k++) w.Step(Rich.Idle);
        Assert.Equal(HookState.Idle, w.Hook.State);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.HookOnDeck);
    }
}

public class NetTests
{
    static readonly Square Edge = new(2, 0);
    static World Netted()
    {
        var w = Rich.Player(4);
        Assert.True(w.Build(new Spot(Piece.Net, Edge)));
        w.Debris.Clear();
        w.Events.Clear();
        return w;
    }

    static Debris Drop(World w, DebrisKind kind = DebrisKind.Plank)
    {
        var at = w.Raft.LocalToWorld(new Vector3(Edge.ToLocal().X, 0, Edge.ToLocal().Y));
        var d = new Debris { Id = 9000 + w.Debris.Count, Kind = kind, Position = at };
        w.Debris.Add(d);
        return d;
    }

    [Fact]
    public void A_net_is_a_piece_of_the_raft_set_against_its_edge()
    {
        var w = Rich.Player(4);
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Net, new Square(5, 5))));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Net, default)));
        Assert.True(w.Build(new Spot(Piece.Net, Edge)));
        Assert.True(w.Build(new Spot(Piece.Net, new Square(3, 0)))); // next to another net
        Assert.False(w.Raft.CanEquip(new Cell(Edge, 0), Station.Grill));
        Assert.False(w.Raft.CanBuild(new Spot(Piece.Armor, Edge)));
        var over = Edge.ToLocal();
        Assert.Equal(0, w.Raft.GroundAt(over.X, over.Y, 0.2f));
        Assert.True(w.Raft.Has(new Spot(Piece.Net, Edge)));
        Assert.False(w.Raft.Has(new Spot(Piece.Foundation, Edge)));
        Assert.True(w.Goals.Progress(Goal.Net) is (1, 1));
    }

    [Fact]
    public void It_keeps_ten_things_and_lets_the_others_go_round()
    {
        var w = Netted();
        for (int k = 0; k < 12; k++) { Drop(w, (DebrisKind)(k % 3)); w.Step(Rich.Idle); }
        Assert.Equal(Tile.NetRoom, w.Raft.Tiles[Edge].Caught.Count);
        Assert.Equal(1, w.Events.Count(e => e.Kind == GameEventKind.NetFull));
        Rich.Run(w, 1, Rich.Idle);
        foreach (var d in w.Debris)
        {
            var l = w.Raft.WorldToLocal(d.Position);
            Assert.True(d.Rise > 0 || !w.Raft.Tiles.ContainsKey(Square.FromLocal(l.X, l.Z)), "something under the deck");
        }
    }

    [Fact]
    public void It_is_emptied_from_the_deck_beside_it()
    {
        var w = Netted();
        Drop(w); Drop(w, DebrisKind.Barrel);
        w.Step(Rich.Idle);
        int planks = w.Inventory[Item.Plank];
        w.StagePlayer(new Vector3(1.5f, 0, 0));
        Assert.Equal(new Cell(Edge, 0), w.InReach().Station);
        Assert.True(w.Touch());
        Assert.True(w.Inventory[Item.Plank] >= planks + 2);
        Assert.Empty(w.Raft.Tiles[Edge].Caught);
        Assert.Null(w.InReach().Station);
    }

    [Fact]
    public void Taken_apart_it_gives_back_half_its_price_and_all_it_held()
    {
        var w = Netted();
        Drop(w, DebrisKind.Plastic);
        w.Step(Rich.Idle);
        var (planks, plastic) = (w.Inventory[Item.Plank], w.Inventory[Item.Plastic]);
        Assert.True(w.Dismantle(new Spot(Piece.Net, Edge)));
        Assert.Equal((planks + 3, plastic + 2), (w.Inventory[Item.Plank], w.Inventory[Item.Plastic]));
        Assert.False(w.Raft.Tiles.ContainsKey(Edge));
    }

    [Fact]
    public void Facing_the_way_the_raft_goes_it_fishes_by_itself()
    {
        var w = Rich.Player(11);
        var way = w.Wind.Direction;
        var l = w.Raft.WorldToLocal(w.Raft.Position + new Vector3(way.X, 0, way.Y) * 3);
        // Four nets on the side that goes first.
        var bow = Vector2.Normalize(new(l.X, l.Z));
        for (int k = 0; k < 4; k++)
            Assert.True(w.Build(new Spot(Piece.Net, w.Raft.Tiles.Keys.SelectMany(s => s.Neighbors()).Where(w.Raft.CanPlace).MaxBy(s => Vector2.Dot(s.ToLocal(), bow) - 0.6f * MathF.Abs(s.ToLocal().X * bow.Y - s.ToLocal().Y * bow.X)))));
        w.Events.Clear();
        Rich.Run(w, 60 * 4, Rich.Idle);
        Assert.True(w.Raft.Tiles.Values.Sum(t => t.Caught.Count) >= 5, $"{w.Raft.Tiles.Values.Sum(t => t.Caught.Count)} caught in four minutes");
    }
}
