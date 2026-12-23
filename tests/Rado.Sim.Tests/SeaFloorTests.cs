using System.Numerics;
using Rado.Sim;
using Rado.Sim.Sea;
using Xunit;

namespace Rado.Sim.Tests;

public class SeaFloorTests
{
    static World Diver(int seed)
    {
        var w = new World(seed);
        w.Weather.Left = 9999;
        w.Shark.State = SharkState.Flee; w.Shark.Timer = 9999; w.Shark.RaftIn = 9999;
        for (int k = 0; k < 600 && !w.Player.Swimming; k++) w.Step(new Intents(false, Vector2.UnitX, Vector2.UnitY, Up: true));
        Assert.True(w.Player.Swimming);
        return w;
    }

    static IEnumerable<Wreck> Some(World w, int around = 6)
    {
        for (int x = -around; x <= around; x++)
            for (int z = -around; z <= around; z++) if (w.Wrecks.InCell(x, z) is { } k) yield return k;
    }

    [Fact]
    public void The_floor_has_reefs_plains_and_canyons_but_never_reaches_the_surface()
    {
        var h = new List<float>();
        int kelp = 0;
        for (float x = -900; x < 900; x += 7) for (float z = -900; z < 900; z += 7) { h.Add(Seabed.HeightAt(x, z)); if (Seabed.KelpAt(x, z) > 0.5f) kelp++; }
        h.Sort();
        Assert.InRange(h[0], -52, -35);
        Assert.InRange(h[^1], -10, -4);
        Assert.InRange(h[h.Count / 2], -18, -12);
        Assert.InRange((float)h.Count(y => y < -24) / h.Count, 0.05f, 0.30f); // canyons
        Assert.InRange((float)kelp / h.Count, 0.04f, 0.25f);
    }

    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(77)]
    public void The_first_wreck_is_near_and_every_cache_can_be_reached(int seed)
    {
        var w = Diver(seed);
        Assert.InRange(Vector2.Distance(new(w.Wrecks.InCell(0, 0)!.Position.X, w.Wrecks.InCell(0, 0)!.Position.Z), Vector2.Zero), 50, 120);
        var all = Some(w).ToList();
        Assert.InRange(all.Count, 90, 160);
        Assert.Contains(all, k => k.Standing);
        Assert.Contains(all, k => !k.Standing);
        Assert.All(all, k => Assert.InRange(k.Caches.Count, 3, 5));
        foreach (var k in all)
            for (int i = 0; i < k.Caches.Count; i++)
            {
                var c = k.Caches[i];
                Assert.True(c.Y > Seabed.HeightAt(c.X, c.Z) - 0.35f, $"wreck {k.Position} cache {i} buried: {c.Y} < {Seabed.HeightAt(c.X, c.Z)}");
                // Somewhere within reach, a head fits: not in the planks, the ground or a rock.
                bool ok = false;
                for (int a = 0; a < 200 && !ok; a++)
                {
                    float t = a * 2.4f, y = 1 - a / 100f, r = MathF.Sqrt(1 - y * y);
                    var p = c + new Vector3(MathF.Cos(t) * r, y, MathF.Sin(t) * r) * 1.7f;
                    if (p.Y < Seabed.HeightAt(p.X, p.Z) + 0.45f) continue;
                    var q = w.Crags.Collide(w.Wrecks.Collide(p, p), 0.35f);
                    ok = Vector3.Distance(p, q) < 0.05f;
                }
                Assert.True(ok, $"wreck {k.Position} cache {i} unreachable");
            }
    }

    [Fact]
    public void A_cache_opens_once_and_gives_a_gear()
    {
        var w = Diver(4);
        var k = w.Wrecks.InCell(0, 0)!;
        w.Player.Head = k.Caches[3] + new Vector3(0, 0.8f, 0);
        Assert.NotNull(w.InReach().Cache);
        Assert.True(w.Use());
        Assert.True(w.Inventory[Item.Gear] >= 1);
        Assert.True(w.Reef.IsTaken(World.CacheId(k, 3)));
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.True(again.Reef.IsTaken(World.CacheId(k, 3)));
        Assert.NotEqual(World.CacheId(k, 3), again.InReach().Cache);
    }

    [Fact]
    public void Planks_stop_a_swimmer_except_at_the_broken_end()
    {
        var w = new World(1);
        foreach (var k in Some(w).Where(k => k.Standing).Take(12))
        {
            var p = k.Parts[0];
            // Straight at the side, straight in through the break.
            Vector3 side = p.ToWorld(new(-4, 0, 6)), into = p.ToWorld(new(4, 0.1f, 0));
            for (int i = 0; i < 400; i++)
            {
                side = Wrecks.Bump(p, true, side, side + (p.ToWorld(new(-4, 0, 0)) - side) * 0.02f);
                into = Wrecks.Bump(p, true, into, into + (p.ToWorld(new(-6, 0.1f, 0)) - into) * 0.02f);
            }
            Assert.True(MathF.Abs(p.ToLocal(side).Z) > 2.4f, $"through the planks: {p.ToLocal(side)}");
            Assert.True(p.ToLocal(into).X < -5, $"stopped at the door: {p.ToLocal(into)}");
        }
    }

    [Fact]
    public void The_raft_slides_around_a_mast()
    {
        var w = new World(6);
        var mast = w.Wrecks.InCell(0, 0)!.Mast!.Value;
        Assert.True(Vector2.Distance(mast, Vector2.Zero) > w.Raft.Radius + 5);
        w.Raft.Position = new Vector3(mast.X, 0, mast.Y) - new Vector3(w.Wind.Current.X, 0, w.Wind.Current.Y) * 12;
        float near = 99;
        for (int i = 0; i < 60 * 90; i++)
        {
            w.Step(new Intents(false, Vector2.UnitX));
            near = MathF.Min(near, Vector2.Distance(mast, new(w.Raft.Position.X, w.Raft.Position.Z)));
        }
        Assert.InRange(near, w.Raft.Radius - 0.1f, w.Raft.Radius + 6);
    }

    [Fact]
    public void Kelp_hides_a_swimmer_from_the_shark()
    {
        var w = Diver(9);
        (float x, float z) at = default;
        for (float x = 20; at == default; x += 3) for (float z = -60; z < 60; z += 3) if (Seabed.KelpAt(x, z) > 0.9f) { at = (x, z); break; }
        var head = new Vector3(at.x, Seabed.HeightAt(at.x, at.z) + 1.5f, at.z);
        (w.Shark.State, w.Shark.Timer, w.Shark.Position) = (SharkState.Stalk, 30, head + new Vector3(9, 2, 0));
        w.Player.Head = head;
        Assert.True(w.Player.Hidden);
        w.Step(new Intents(false, Vector2.UnitX));
        Assert.NotEqual(SharkState.Stalk, w.Shark.State);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.SharkLost);
    }

    [Fact]
    public void Jellyfish_sting_but_not_without_a_pause()
    {
        var w = Diver(3);
        IslandTests.OpenSea(w);
        Jelly? jelly = null;
        for (int c = 1; jelly == null; c++) jelly = Jellies.InCell(c, 2, w.Time);
        w.Player.Head = jelly.Value.Position + Vector3.UnitY * 0.4f;
        for (int i = 0; i < 30; i++) w.Step(new Intents(false, Vector2.UnitX));
        Assert.InRange(w.Survival.Health, 100 - Jellies.Sting - 0.5f, 100 - Jellies.Sting + 0.5f);
        Assert.Single(w.Events, e => e.Kind == GameEventKind.Stung);
    }

    [Fact]
    public void The_turtle_leads_to_the_nearest_wreck_that_still_holds_something()
    {
        var w = new World(12);
        w.Weather.Left = 9999;
        var goal = w.Fauna.Goal()!;
        float best = -99;
        var turtle = () => w.Fauna.Animals.First(a => a.Kind == AnimalKind.Turtle);
        for (int i = 0; i < 60 * 90; i++)
        {
            w.Step(new Intents(false, Vector2.UnitX));
            var to = Vector3.Normalize((goal.Position - w.Raft.Position) with { Y = 0 });
            best = MathF.Max(best, Vector3.Dot(turtle().Position - w.Raft.Position, to));
        }
        Assert.InRange(best, 15, 45);
        for (int i = 0; i < goal.Caches.Count; i++) w.Reef.Take(World.CacheId(goal, i), new Vector2(goal.Position.X, goal.Position.Z));
        Assert.NotEqual(goal.Id, w.Fauna.Goal()!.Id);
    }

    [Fact]
    public void The_whale_passes_close_without_touching_the_raft_and_leaves()
    {
        var w = new World(14);
        w.Step(new Intents(false, Vector2.UnitX));
        var whale = w.Fauna.Animals.First(a => a.Kind == AnimalKind.Whale);
        whale.Timer = 1;
        float near = 99, top = -99;
        for (int i = 0; i < 60 * 100; i++)
        {
            w.Step(new Intents(false, Vector2.UnitX));
            if (whale.State == AnimalState.Away) continue;
            near = MathF.Min(near, Vector2.Distance(new(whale.Position.X, whale.Position.Z), new(w.Raft.Position.X, w.Raft.Position.Z)));
            top = MathF.Max(top, whale.Position.Y);
        }
        Assert.InRange(near, 9, 24);
        Assert.InRange(top, -4, -0.4f);
        Assert.Equal(AnimalState.Away, whale.State);
    }

    [Theory]
    [InlineData(WhaleKind.Humpback)] [InlineData(WhaleKind.Sperm)] [InlineData(WhaleKind.Blue)] [InlineData(WhaleKind.Orca)]
    public void Every_whale_breathes_beside_the_raft_and_another_kind_follows(WhaleKind kind)
    {
        var w = new World(21);
        w.Step(new Intents(false, Vector2.UnitX));
        var whale = w.Fauna.Animals.First(a => a.Kind == AnimalKind.Whale);
        for (int tries = 0; whale.Whale != kind || whale.State != AnimalState.Swim; tries++)
        {
            Assert.True(tries < 200);
            var before = whale.Whale;
            (whale.State, whale.Timer) = (AnimalState.Away, 0);
            w.Step(new Intents(false, Vector2.UnitX));
            Assert.NotEqual(before, whale.Whale);
        }
        float top = -99;
        for (int i = 0; i < 60 * 80 && whale.State != AnimalState.Away; i++) { w.Step(new Intents(false, Vector2.UnitX)); top = MathF.Max(top, whale.Position.Y); }
        Assert.InRange(top, -1.6f, -0.4f);
        Assert.Equal(kind, new World(SaveData.FromJson(w.Save().ToJson())).Fauna.Animals.First(a => a.Kind == AnimalKind.Whale).Whale);
    }

    [Fact]
    public void Ore_takes_work_and_letting_go_starts_over()
    {
        var w = Diver(4);
        ReefNode? found = null;
        for (int x = -40; x < 40 && found == null; x++)
            foreach (var n in w.Reef.InCell(x, 3)) if (n.Item is Item.MetalOre or Item.CopperOre) { found = n; break; }
        var ore = found!.Value;
        int had = w.Inventory[ore.Item];
        void Hold(float seconds, bool work)
        {
            for (int i = 0; i < seconds * 60; i++) { w.Player.Head = ore.Position + new Vector3(0, 0.6f, 0); w.Player.Velocity = default; w.Step(new Intents(false, Vector2.UnitX, Work: work)); }
        }
        Hold(0.1f, false);
        Assert.Equal(ore.Id, w.InReach().Node?.Id);
        Assert.False(w.Touch());
        Hold(1.2f, true);
        Assert.InRange(w.Work, 0.6f, 0.75f);
        Hold(0.1f, false);
        Assert.Equal(0, w.Work);
        Hold(1.5f, true);
        Assert.Equal(had, w.Inventory[ore.Item]);
        Hold(0.4f, true);
        Assert.Equal(had + 2, w.Inventory[ore.Item]);
        Assert.True(w.Reef.IsTaken(ore.Id));
    }

    [Fact]
    public void The_ground_decides_what_lies_on_it()
    {
        var reef = new Reef(3);
        Dictionary<Item, int> Count(Func<Vector3, bool> where)
        {
            var n = Enum.GetValues<Item>().ToDictionary(i => i, _ => 0);
            for (int x = -90; x < 90; x++) for (int z = -90; z < 90; z++) foreach (var r in reef.InCell(x, z)) if (where(r.Position)) n[r.Item]++;
            return n;
        }
        var kelp = Count(p => Seabed.KelpAt(p.X, p.Z) > 0.5f);
        var deep = Count(p => p.Y < -28);
        var plain = Count(p => p.Y is > -18 and < -12 && Seabed.SlopeAt(p.X, p.Z) < 0.2f);
        Assert.True(kelp[Item.Seaweed] * 2 > kelp.Values.Sum() * 0.7f);
        Assert.Equal(0, deep[Item.Seaweed]);
        Assert.True((float)deep[Item.MetalOre] / deep.Values.Sum() > 2.5f * plain[Item.MetalOre] / plain.Values.Sum());
    }
}
