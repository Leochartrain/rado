using System.Numerics;
using Rado.Sim;
using Rado.Sim.Sea;
using Xunit;

namespace Rado.Sim.Tests;

/// <summary>The rafts nobody steers any more.</summary>
public class StrayTests
{
    static World Beside(int seed, StrayKind? kind, bool aboard, out Stray s)
    {
        var w = new World(seed);
        s = w.StageStray(kind, aboard);
        w.Events.Clear();
        return w;
    }

    static void Go(World w, float seconds, Vector2 view = default, Vector2 move = default, bool up = false, bool work = false)
    {
        if (view == default) view = Vector2.UnitX;
        for (int i = 0; i < seconds * 60; i++) w.Step(new Intents(false, view, move, 0, up, false, work));
    }

    /// <summary>Looking at one of its hoards.</summary>
    static Intents Look(World w, Stray s, int hoard, bool work = false)
    {
        var to = Vector3.Normalize(s.ToWorld(s.Hoards[hoard].Middle) - w.Player.Head);
        return new(false, Vector2.Normalize(new(to.X, to.Z)), default, to.Y, false, false, work);
    }

    static void StandBy(World w, Stray s, int hoard)
    {
        var h = s.Hoards[hoard];
        // Somewhere on the deck beside it.
        for (int k = 0; k < 72; k++)
        {
            float a = k * MathF.Tau / 24;
            var p = new Vector2(h.At.X, h.At.Z) + new Vector2(MathF.Cos(a), MathF.Sin(a)) * (h.Thick + 0.45f + k / 24 * 0.25f);
            if (!s.Holds(p) || s.PushOut(p, 0.2f) != p) continue;
            w.Player.Board(s, s.ToWorld(new(p.X, 0, p.Y)));
            return;
        }
        Assert.Fail($"no room beside hoard {hoard} of {s.Kind}");
    }

    [Fact]
    public void They_lie_in_deep_water_between_the_islands_and_every_hoard_can_be_reached()
    {
        int found = 0, squares = 0;
        var kinds = new HashSet<StrayKind>();
        for (int seed = 1; seed <= 6; seed++)
        {
            var w = new World(seed);
            for (int x = -4; x <= 4; x++)
                for (int z = -4; z <= 4; z++)
                {
                    squares++;
                    if (w.Strays.InCell(x, z) is not { } s) continue;
                    found++;
                    kinds.Add(s.Kind);
                    Assert.Same(s, w.Strays.InCell(x, z));
                    Assert.True(Seabed.HeightAt(s.Centre.X, s.Centre.Y) < -4.9f);
                    Assert.False(w.Sea.Covers(s.Centre.X, s.Centre.Y, 20));
                    Assert.True(s.Hoards.Count >= 3 && s.Hoards.Count(h => h.What == Stash.Logbook) == 1 && s.Relics[0].What == Relic.Mast);
                    foreach (var r in s.Relics) Assert.Equal(0, s.From(new(r.At.X, r.At.Z)).distance);
                    foreach (var h in s.Hoards) Assert.Equal(0, s.From(new(h.At.X, h.At.Z)).distance);
                }
        }
        Assert.InRange(found / (float)squares, 0.45f, 0.65f);
        Assert.Equal(4, kinds.Count);
        foreach (var kind in kinds)
        {
            var w = Beside(3, kind, true, out var s);
            for (int i = 0; i < s.Hoards.Count; i++)
            {
                StandBy(w, s, i);
                w.Step(Look(w, s, i));
                Assert.Equal(s.HoardId(i), w.InReach().Cache);
            }
        }
    }

    [Fact]
    public void One_waits_near_the_way_to_the_first_island()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var w = new World(seed);
            var first = w.Strays.InCell(0, 0)!;
            var way = Vector2.Normalize(w.Sea.Home.Centre);
            Assert.InRange(Vector2.Dot(first.Centre, way), 78, 100);
            Assert.InRange(MathF.Abs(Vector2.Dot(first.Centre, new(-way.Y, way.X))), 10, 16);
            Assert.Contains(first, w.Strays.Close);
        }
    }

    [Fact]
    public void One_jumps_onto_it_walks_to_its_edge_and_jumps_back()
    {
        var w = Beside(5, StrayKind.Fisher, false, out var s);
        w.Raft.Position = new(s.Centre.X + 8, w.Raft.Position.Y, s.Centre.Y);
        // Pushed against it: the decks touch and never overlap.
        for (int i = 0; i < 60 * 12; i++) { w.Raft.Velocity = new(-1.2f, 0); w.Raft.Held = true; w.Step(new Intents(false, -Vector2.UnitX)); }
        float gap = w.Raft.Tiles.Keys.Min(t => { var p = s.ToLocal(w.Raft.LocalToWorld(new(t.ToLocal().X, 0, t.ToLocal().Y))); return s.From(new(p.X, p.Z)).distance; }) - Square.Half;
        Assert.InRange(gap, 0f, 0.75f);
        // To the edge that faces it, then a running jump.
        var near = w.Raft.Tiles.Keys.MinBy(t => Vector3.Distance(w.Raft.LocalToWorld(new(t.ToLocal().X, 0, t.ToLocal().Y)), s.Position));
        w.Player.PutOnDeck(near.ToLocal());
        for (int i = 0; i < 60 * 4 && w.Player.Guest == null; i++)
        {
            var goal = s.ToWorld(new(s.Squares.MinBy(q => Vector3.Distance(s.ToWorld(new(q.ToLocal().X, 0, q.ToLocal().Y)), w.Player.Eyes)).ToLocal().X, 0, s.Squares.MinBy(q => Vector3.Distance(s.ToWorld(new(q.ToLocal().X, 0, q.ToLocal().Y)), w.Player.Eyes)).ToLocal().Y)) - w.Player.Eyes;
            w.Step(new Intents(false, Vector2.Normalize(new(goal.X, goal.Z)), Vector2.UnitY, 0, i > 20));
        }
        Assert.Same(s, w.Player.Guest);
        Assert.False(w.Player.Aboard || w.Player.Swimming || w.Player.Ashore);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.CameAboard);
        // The raft waits. On foot, the edge stops the feet all around.
        Go(w, 1);
        var before = w.Raft.Position;
        for (int k = 0; k < 8; k++) Go(w, 1.5f, new(MathF.Cos(k * 0.8f), MathF.Sin(k * 0.8f)), Vector2.UnitY);
        Assert.Same(s, w.Player.Guest);
        Assert.InRange(Vector2.Distance(new(before.X, before.Z), new(w.Raft.Position.X, w.Raft.Position.Z)), 0, 0.6f);
        Assert.InRange(w.Player.Head.Y - s.DeckAt(w.Player.Head.X, w.Player.Head.Z)!.Value, PlayerBody.EyeHeight - 0.05f, PlayerBody.EyeHeight + 0.05f);
        // Back the same way.
        for (int i = 0; i < 60 * 8 && !w.Player.Aboard && !w.Player.Swimming; i++)
        {
            var home = w.Raft.LocalToWorld(new(near.ToLocal().X, 0, near.ToLocal().Y)) - w.Player.Head;
            w.Step(new Intents(false, Vector2.Normalize(new(home.X, home.Z)), Vector2.UnitY, 0, i > 60 && i % 40 == 0));
        }
        Assert.True(w.Player.Aboard || w.Player.Swimming);
        Assert.Null(w.Player.Guest);
    }

    [Fact]
    public void A_jump_from_its_edge_goes_overboard_and_a_swimmer_climbs_back()
    {
        var w = Beside(6, StrayKind.Sailor, true, out var s);
        var out_ = Vector3.Transform(-Vector3.UnitZ, s.Rotation);
        var way = Vector2.Normalize(new(out_.X, out_.Z)) * (s.Squares.Contains(new(0, 1)) ? 1 : -1);
        Go(w, 2, way, Vector2.UnitY);
        Assert.Same(s, w.Player.Guest);
        for (int i = 0; i < 120 && !w.Player.Swimming; i++) w.Step(new Intents(false, way, Vector2.UnitY, 0, i < 5));
        Assert.True(w.Player.Swimming);
        Assert.Null(w.Player.Guest);
        // Its side is solid.
        for (int i = 0; i < 180; i++) { w.Step(new Intents(false, -way, Vector2.UnitY)); var l = s.ToLocal(w.Player.Head); Assert.True(s.From(new(l.X, l.Z)).distance > 0.1f || l.Y < -0.4f); }
        Go(w, 0.3f, -way, Vector2.UnitY, up: true);
        Assert.Same(s, w.Player.Guest);
    }

    [Fact]
    public void Chests_open_once_and_the_logbook_teaches_something()
    {
        var w = Beside(7, StrayKind.Tinker, true, out var s);
        int gathered = w.Reef.Gathered;
        for (int i = 0; i < s.Hoards.Count; i++)
        {
            StandBy(w, s, i);
            w.Step(Look(w, s, i));
            Assert.Equal(s.HoardId(i), w.InReach().Cache);
            Assert.NotNull(w.PlaceOf(w.InReach()));
            int had = Items.Loose.Sum(x => w.Inventory[x]), known = w.Studied.Count;
            w.Events.Clear();
            if (s.Hoards[i].What == Stash.Logbook)
            {
                Assert.True(w.Touch());
                Assert.Contains(w.Events, e => e.Kind == GameEventKind.LogRead);
                Assert.Equal(known + 1, w.Studied.Count);
            }
            else
            {
                Assert.False(w.Touch()); // it takes a moment
                for (int k = 0; k < 120; k++) w.Step(Look(w, s, i, work: true));
                Assert.Contains(w.Events, e => e.Kind == GameEventKind.StashOpened);
                Assert.True(Items.Loose.Sum(x => w.Inventory[x]) >= had + 3);
                if (s.Hoards[i].What == Stash.Trunk) Assert.True(w.Inventory[Item.Gear] > 0);
            }
            Assert.NotEqual(s.HoardId(i), w.InReach().Cache);
        }
        Assert.Equal(gathered, w.Reef.Gathered);
        Assert.Contains(Goal.Plunder, w.Goals.Done);
        // Out of sight, another takes its place.
        w.Strays.Look(s.Centre + new Vector2(Strays.Sight - 5, 0));
        Assert.Same(s, w.Strays.InCell(s.Cell.Item1, s.Cell.Item2));
        w.Strays.Look(s.Centre + new Vector2(Strays.Sight + 5, 0));
        Assert.NotEqual(s.Id, w.Strays.InCell(s.Cell.Item1, s.Cell.Item2)?.Id ?? 0);
    }

    [Fact]
    public void The_raft_slides_round_it_and_debris_does_not_go_through()
    {
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var w = Beside(seed, null, false, out var s);
            // Straight downwind onto its middle.
            var up = -w.Wind.Direction;
            w.Raft.Position = new(s.Centre.X + up.X * 14, w.Raft.Position.Y, s.Centre.Y + up.Y * 14);
            w.Debris.Clear();
            float past = float.MinValue;
            for (int i = 0; i < 60 * 45; i++)
            {
                w.Step(new Intents(false, Vector2.UnitX));
                foreach (var t in w.Raft.Tiles.Keys)
                {
                    var p = s.ToLocal(w.Raft.LocalToWorld(new(t.ToLocal().X, 0, t.ToLocal().Y)));
                    Assert.True(s.From(new(p.X, p.Z)).distance > 0.55f, $"seed {seed}: decks overlap at step {i}");
                }
                past = MathF.Max(past, Vector2.Dot(new Vector2(w.Raft.Position.X, w.Raft.Position.Z) - s.Centre, w.Wind.Direction));
            }
            Assert.True(past > 6, $"seed {seed}: pinned against it, {past}");
        }
    }

    [Fact]
    public void Debris_gathers_against_it_instead_of_going_through()
    {
        var w = Beside(9, null, true, out var s);
        var up = -w.Wind.Direction;
        for (int k = 0; k < 8; k++) w.Debris.Add(new() { Id = 5000 + k, Kind = DebrisKind.Plank, Position = new(s.Centre.X + up.X * (5 + k), 0, s.Centre.Y + up.Y * (5 + k)), Velocity = w.Wind.Current });
        for (int i = 0; i < 60 * 30; i++)
        {
            w.Step(new Intents(false, Vector2.UnitX));
            foreach (var d in w.Debris.Where(d => d.Id is >= 5000 and < 5008)) { var l = s.ToLocal(d.Position); Assert.True(s.From(new(l.X, l.Z)).distance > 0); }
        }
    }

    [Fact]
    public void The_save_keeps_the_guest_and_what_was_opened()
    {
        var w = Beside(8, StrayKind.Gardener, true, out var s);
        StandBy(w, s, 0);
        for (int k = 0; k < 120; k++) w.Step(Look(w, s, 0, work: true));
        Assert.True(w.Reef.IsTaken(s.HoardId(0)));
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal(s.Id, again.Player.Guest?.Id);
        Assert.True(again.Reef.IsTaken(s.HoardId(0)));
        Assert.Equal(w.Save().ToJson(), again.Save().ToJson());
        Go(w, 3, new(0.3f, 0.8f), Vector2.UnitY);
        Go(again, 3, new(0.3f, 0.8f), Vector2.UnitY);
        Assert.Equal(w.Save().ToJson(), again.Save().ToJson());
    }
}
