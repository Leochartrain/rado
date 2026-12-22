using System.Numerics;
using Rado.Sim;
using Rado.Sim.Sea;
using Xunit;

namespace Rado.Sim.Tests;

public class SimTests
{
    static readonly Intents Idle = new(false, Vector2.UnitX);

    [Fact]
    public void Wave_height_matches_the_displaced_surface()
    {
        var w = Waves.Default();
        for (int i = 0; i < 200; i++)
        {
            float x = i * 3.7f - 300, z = i * -2.3f, t = i * 0.31f;
            var d = w.Displacement(x, z, t);
            Assert.InRange(MathF.Abs(w.HeightAt(x + d.X, z + d.Z, t) - d.Y), 0, 0.05f);
        }
    }

    [Fact]
    public void Current_has_no_divergence()
    {
        var c = CurrentField.Default();
        for (int x = -800; x <= 800; x += 90)
            for (int z = -800; z <= 800; z += 90)
            {
                float div = (c.VelocityAt(x + 1, z).X - c.VelocityAt(x - 1, z).X) / 2
                          + (c.VelocityAt(x, z + 1).Y - c.VelocityAt(x, z - 1).Y) / 2;
                Assert.InRange(MathF.Abs(div), 0, 0.01f);
            }
    }

    [Fact]
    public void Main_vein_flows_along_its_direction()
    {
        var v = CurrentField.Default().VelocityAt(0, 0);
        Assert.True(Vector2.Dot(v, new Vector2(1, 0.2f)) > 0.5f, v.ToString());
    }

    [Fact]
    public void Same_seed_gives_same_world()
    {
        var a = new World(42); var b = new World(42);
        for (int i = 0; i < 6000; i++) { a.Step(Idle); b.Step(Idle); }
        Assert.Equal(a.Raft.Position, b.Raft.Position);
        Assert.Equal(a.Debris.Select(d => (d.Id, d.Position)), b.Debris.Select(d => (d.Id, d.Position)));
    }

    [Fact]
    public void Sea_loops_without_a_jump()
    {
        var w = Waves.Default();
        for (int i = 0; i < 50; i++)
            Assert.InRange(MathF.Abs(w.HeightAt(i * 5, i * 3, 0) - w.HeightAt(i * 5, i * 3, Waves.LoopSeconds)), 0, 0.002f);
    }

    [Fact]
    public void Hex_round_trip()
    {
        for (int q = -5; q <= 5; q++)
            for (int r = -5; r <= 5; r++)
            {
                var l = new Hex(q, r).ToLocal();
                Assert.Equal(new Hex(q, r), Hex.FromLocal(l.X + 0.2f, l.Y - 0.2f));
            }
    }

    [Fact]
    public void Building_costs_items_and_needs_a_neighbour()
    {
        var w = new World(1);
        Assert.False(w.Build(new Hex(9, 9)));
        Assert.False(w.Build(new Hex(-1, 0)));
        w.Inventory.Add(Item.Wood, 4); w.Inventory.Add(Item.Rope, 2); w.Inventory.Add(Item.Cork, 1);
        int wood = w.Inventory[Item.Wood];
        Assert.True(w.Build(new Hex(-1, 0)));
        Assert.Equal(wood - 4, w.Inventory[Item.Wood]);
        Assert.False(w.Build(new Hex(-1, 0)));
    }

    [Fact]
    public void Hook_catches_and_brings_back_floating_wood()
    {
        var w = new World(3);
        int caught = 0;
        // Bot: aims at the nearest piece in range, throws, reels with pauses.
        for (int i = 0; i < 60 * 600; i++)
        {
            if (w.Hook.State == HookState.Idle)
            {
                var o = w.Raft.Position + new Vector3(0, 1.6f, 0);
                var target = w.Debris.OrderBy(d => Vector3.Distance(d.Position, o)).First();
                float dist = Vector3.Distance(target.Position, o);
                if (dist is > 4 and < 18)
                {
                    var flat = target.Position - o; flat.Y = 0;
                    w.ThrowHook(o, Vector3.Normalize(flat) + new Vector3(0, 0.05f, 0), (dist - 7) / 13f);
                }
            }
            bool reel = w.Hook.State is HookState.InWater or HookState.Hooked && w.Hook.Strain < 0.8f;
            w.Step(new Intents(reel, Vector2.UnitX));
            while (w.Events.TryDequeue(out var e)) if (e.Kind == GameEventKind.Collected) caught++;
        }
        Assert.True(caught >= 5, $"caught {caught}");
    }

}

/// <summary>Two independent hours of drift; separate classes so xUnit runs them in parallel.</summary>
public class DriftHourA { [Fact] public void Debris_keeps_passing() => Drift.CheckOneHour(7); }
public class DriftHourB { [Fact] public void Debris_keeps_passing() => Drift.CheckOneHour(1234); }

static class Drift
{
    static readonly Intents Idle = new(false, Vector2.UnitX);

    public static void CheckOneHour(int seed)
    {
        var w = new World(seed);
        int quietMinutes = 0;
        for (int minute = 0; minute < 60; minute++)
        {
            bool near = false;
            for (int i = 0; i < 3600; i++)
            {
                w.Step(Idle);
                if (i % 60 == 0) near |= w.Debris.Any(d => Vector3.Distance(d.Position, w.Raft.Position) < 20);
            }
            w.Events.Clear();
            if (!near) quietMinutes++;
        }
        Assert.True(float.IsFinite(w.Raft.Position.X + w.Raft.Position.Y));
        Assert.True(quietMinutes < 20, $"{quietMinutes}/60 minutes without anything in reach, raft at {w.Raft.Position}");
    }
}

public class StationTests
{
    static readonly Intents Idle = new(false, Vector2.UnitX);

    [Fact]
    public void Solar_still_makes_drinkable_water()
    {
        var w = new World(1);
        w.Inventory.Add(Item.Glass, 3); w.Inventory.Add(Item.Brass, 1);
        Assert.True(w.Craft(Recipe.SolarStill, new Hex(0, 0)));
        for (int i = 0; i < 60 * 90; i++) w.Step(Idle);
        int before = w.Inventory[Item.Water];
        Assert.True(w.CollectStill(new Hex(0, 0)));
        Assert.True(w.Inventory[Item.Water] > before);
        Assert.True(w.Drink());
    }
}
