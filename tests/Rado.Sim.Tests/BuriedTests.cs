using System.Numerics;
using Rado.Sim;
using Xunit;
using static Rado.Sim.Tests.IslandTests;

namespace Rado.Sim.Tests;

public class BuriedTests
{
    static World Land(IslandKind kind, int seed = 4)
    {
        var w = Calm(seed);
        w.StageWild(kind);
        // Nobody to bother whoever digs.
        w.Fauna.Animals.Clear();
        return w;
    }

    static void Hold(World w, Item i) { if (w.Inventory[i] == 0) w.Inventory.Add(i); Assert.True(w.Inventory.Grab(i)); }

    /// <summary>Standing so far from there, looking at it.</summary>
    static Vector2 Before(World w, Vector3 at, float metres)
    {
        for (int k = 0; k < 24; k++)
        {
            float a = k * MathF.Tau / 24;
            var way = new Vector2(MathF.Cos(a), MathF.Sin(a));
            var p = Flat(at) - way * metres;
            if (w.Island.HeightAt(p.X, p.Y) < 0.3f || w.Island.Collide(p, 0.3f) != p) continue;
            w.StageAt(p);
            w.Step(new Intents(false, way));
            return way;
        }
        throw new Xunit.Sdk.XunitException("no room to stand");
    }

    static bool Stroke(World w, Vector2 way)
    {
        for (int i = 0; i < 60 && w.StrikeCooldown > 0; i++) w.Step(new Intents(false, way));
        return w.Shovel(new Vector3(way.X, -0.8f, way.Y));
    }

    [Theory] [InlineData(IslandKind.Jungle, 5)] [InlineData(IslandKind.Atoll, 3)] [InlineData(IslandKind.Volcano, 4)]
    public void Every_island_hides_boxes_on_dry_ground_away_from_each_other(IslandKind kind, int most)
    {
        var kinds = new Dictionary<BuriedKind, int>();
        for (int seed = 1; seed <= 30; seed++)
        {
            var isle = new Island(new(900, 0), seed, -seed * 31, kind);
            Assert.InRange(isle.Hidden.Count, most - 1, most);
            Assert.NotEqual(BuriedKind.Tin, isle.Hidden[0].Kind);
            foreach (var b in isle.Hidden)
            {
                Assert.True(b.At.Y > 0.15f, $"{kind} {seed}: under water, {b.At.Y}");
                Assert.True(isle.Collide(Flat(b.At), 0.4f) == Flat(b.At), $"{kind} {seed}: inside a trunk or a rock");
                Assert.True(!isle.HasSpring || Vector2.Distance(Flat(b.At), Flat(isle.Spring)) > Island.SpringRadius + 0.5f);
                Assert.All(isle.Hidden.Where(o => o.Id != b.Id), o => Assert.True(Vector2.Distance(Flat(o.At), Flat(b.At)) > 1.7f));
                kinds[b.Kind] = kinds.GetValueOrDefault(b.Kind) + 1;
            }
            Assert.Equal(isle.Hidden, new Island(new(900, 0), seed, -seed * 31, kind).Hidden);
        }
        Assert.True(kinds[BuriedKind.Strongbox] < kinds[BuriedKind.Tin], "the finest is the rarest");
    }

    [Fact]
    public void The_detector_in_hand_rings_louder_as_one_comes_closer()
    {
        var w = Land(IslandKind.Jungle);
        var box = w.Island.Hidden[1];
        Before(w, box.At, 1.1f);
        Assert.Equal(0, w.Signal);
        Hold(w, Item.Detector);
        Assert.True(w.Signal > 0.97f, $"right above it: {w.Signal}");
        float last = 1.01f;
        foreach (float far in new[] { 2f, 4, 7 }) { Before(w, box.At, far); Assert.InRange(w.Signal, 0.4f, last); last = w.Signal; }
        // Turning round is enough to know which side it is on.
        var way = Before(w, box.At, 3);
        float ahead = w.Signal;
        w.Step(new Intents(false, -way));
        Assert.True(w.Signal < ahead - 0.1f);
        // It hears nothing at sea, nor once everything is out.
        foreach (var b in w.Island.Hidden) while (!w.Island.Dig(b)) { }
        for (int k = 1; k <= Island.DigsNeeded; k++) w.Island.Take(Island.ChestId + k, double.MaxValue);
        Before(w, box.At, 1.1f);
        Assert.Equal(0, w.Signal);
        w.Player.PutOnDeck(Vector2.Zero);
        Assert.Equal(0, w.Signal);
    }

    [Theory] [InlineData(BuriedKind.Tin)] [InlineData(BuriedKind.Suitcase)] [InlineData(BuriedKind.Strongbox)]
    public void The_shovel_brings_a_box_out_stroke_by_stroke_and_for_good(BuriedKind kind)
    {
        World w = null!;
        Buried box = default;
        for (int seed = 1; seed < 60 && box.Strokes < 3 | box.Kind != kind | w == null; seed++)
        {
            w = Land(IslandKind.Jungle, seed);
            box = w.Island.Hidden.FirstOrDefault(b => b.Kind == kind);
            if (box.Id == 0) (box, w) = (default, null!);
        }
        Hold(w, Item.Shovel);
        var way = Before(w, box.At, 0.9f);
        Assert.Equal(box, w.DigSite!.Value.box);
        for (int k = 1; k < box.Strokes; k++)
        {
            Assert.True(Stroke(w, way));
            Assert.Equal((float)k / box.Strokes, w.Island.DigOf(box), 3);
            Assert.Equal(0, w.Inventory[Item.Coin]);
        }
        Assert.True(Stroke(w, way));
        Assert.True(w.Island.IsOut(box));
        Assert.True(w.Inventory[Item.Coin] >= (kind switch { BuriedKind.Tin => 1, BuriedKind.Suitcase => 3, _ => 7 }));
        Assert.Equal(kind != BuriedKind.Tin, w.Inventory[Item.Gear] > 0);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.Unearthed && e.Count == (int)kind);
        Assert.Contains(Goal.Unearth, w.Goals.Done);
        w.Step(new Intents(false, way));
        Assert.Null(w.DigSite);
        Assert.Equal(w.Save().ToJson(), new World(SaveData.FromJson(w.Save().ToJson())).Save().ToJson());

        // Out for good: when the island grows back, and in the saved file, even from another island.
        w.Island.Renew();
        Assert.True(w.Island.IsOut(box));
        long id = w.Island.Id;
        w.Raft.Position = new Vector3(w.Island.Centre.X + 900, 0, w.Island.Centre.Y);
        w.Player.PutOnDeck(Vector2.Zero);
        for (int i = 0; i < 120; i++) w.Step(Idle);
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.True(again.Sea.Find(id)!.Isle.IsOut(box));
        Assert.Equal(1, again.Sea.Find(id)!.Isle.Hidden.Count(again.Sea.Find(id)!.Isle.IsOut));
    }

    [Fact]
    public void Plain_ground_gives_sand_by_the_shore_and_clay_further_in()
    {
        var w = Land(IslandKind.Jungle);
        Hold(w, Item.Shovel);
        foreach (var (inland, earth) in new[] { (3.5f, Item.Sand), (12f, Item.Clay) })
        {
            // A place with nothing buried under it.
            Vector2 way = default;
            for (int angle = 0; angle < 360; angle += 5)
            {
                w.StageIsland(angle, inland);
                w.Step(new Intents(false, way = Vector2.UnitX));
                if (w.DigSite is { box: null } site && w.EarthAt(site.at) == earth && Vector2.Distance(Flat(site.at), Flat(w.Island.Treasure)) > 3) break;
            }
            int had = w.Inventory[earth];
            for (int k = 0; k < 3; k++) { Assert.Equal(had, w.Inventory[earth]); Assert.True(Stroke(w, way)); }
            Assert.Equal(had + 1, w.Inventory[earth]);
        }
        Assert.True(w.Inventory.InHand.Wear > 0.03f, "a shovel wears out");
    }

    [Fact]
    public void The_shovel_also_opens_the_chest_under_the_cross_and_bites_nothing_in_the_water()
    {
        var w = Land(IslandKind.Volcano);
        Hold(w, Item.Shovel);
        var way = Before(w, w.Island.Treasure, 1.1f);
        for (int k = 0; k < Island.DigsNeeded; k++) Assert.True(Stroke(w, way));
        Assert.Equal(Island.DigsNeeded, w.Island.Digs);
        Assert.InRange(w.Inventory[Item.Coin], 4, 6);
        // Knee-deep, facing the open sea.
        w.StageIsland(0, -0.5f);
        var sea = Vector2.Normalize(Flat(w.Player.Ground) - w.Island.Centre);
        w.Step(new Intents(false, sea));
        Assert.Null(w.DigSite);
        w.Player.PutOnDeck(Vector2.Zero);
        w.Step(new Intents(false, sea));
        Assert.Null(w.DigSite);
    }
}
