using System.Numerics;
using Rado.Sim;
using Xunit;
using static Rado.Sim.Tests.IslandTests;

namespace Rado.Sim.Tests;

public class HuntTests
{
    /// <summary>Someone on a wild island, on open ground, looking at a boar this far away.</summary>
    static (World w, Animal boar, Vector2 look) Facing(float away, int seed = 3, IslandKind kind = IslandKind.Jungle)
    {
        var w = Calm(seed);
        w.StageWild(kind);
        for (float angle = 0; angle < 360; angle += 7)
        {
            w.StageIsland(angle, 5);
            // Along the beach, where nothing stands in the way.
            var o = Flat(w.Player.Ground) - w.Island.Centre;
            var look = Vector2.Normalize(new(-o.Y, o.X));
            var to = Flat(w.Player.Ground) + look * (away + 2);
            var eyes = w.Player.Ground + Vector3.UnitY;
            if (w.Island.Stops(eyes, new(to.X, eyes.Y, to.Y)) != null || w.Island.HeightAt(to.X, to.Y) < 0.5f || w.Island.Collide(to, 0.5f) != to) continue;
            return (w, w.StageBoar(look, away), look);
        }
        throw new InvalidOperationException("no open ground");
    }

    static void Arm(World w, Item weapon, int arrows = 0)
    {
        w.Inventory.Add(weapon);
        Assert.True(w.Inventory.Grab(weapon));
        if (arrows > 0) w.Inventory.Add(Item.Arrow, arrows);
    }

    static Vector3 At(World w, Animal a) => a.Position + Vector3.UnitY * 0.5f - w.Player.Eyes;
    static int Count(World w, GameEventKind kind) => w.Events.Count(e => e.Kind == kind);

    [Theory] [InlineData(IslandKind.Jungle, 3)] [InlineData(IslandKind.Volcano, 2)] [InlineData(IslandKind.Atoll, 0)]
    public void Boars_live_on_the_big_wild_islands(IslandKind kind, int many)
    {
        var w = Calm(5);
        w.StageWild(kind);
        w.StageIsland(0, 4);
        w.Step(Idle);
        Assert.Equal(many, w.Fauna.Animals.Count(a => a.Kind == AnimalKind.Boar));
    }

    [Fact]
    public void The_first_island_is_safe()
    {
        var w = Calm(5);
        w.StageIsland(0, 4);
        w.Step(Idle);
        Assert.DoesNotContain(w.Fauna.Animals, a => a.Kind == AnimalKind.Boar);
        Assert.Contains(w.Fauna.Animals, a => a.Kind == AnimalKind.Goat);
    }

    [Fact]
    public void A_boar_warns_then_charges_and_the_leather_softens_the_blow()
    {
        float Lost(bool vest)
        {
            var (w, boar, _) = Facing(4);
            if (vest) w.Worn.Add(Item.LeatherVest);
            Run(w, 0.5f);
            Assert.Equal(AnimalState.Warn, boar.State);
            Assert.Equal(100, w.Survival.Health);
            for (int k = 0; k < 60 * 6 && Count(w, GameEventKind.Gored) == 0; k++) w.Step(Idle);
            Assert.Equal(1, Count(w, GameEventKind.Gored));
            return 100 - w.Survival.Health;
        }
        float bare = Lost(false);
        Assert.InRange(bare, 15, 17);
        Assert.InRange(Lost(true), bare * 0.55f, bare * 0.65f);
    }

    [Fact]
    public void Nothing_charges_in_peaceful_play()
    {
        var (w, boar, _) = Facing(3);
        w.Play(Mode.Peaceful);
        Run(w, 12);
        Assert.Equal(100, w.Survival.Health);
        Assert.NotEqual(AnimalState.Charge, boar.State);
    }

    [Fact]
    public void Stepping_aside_is_enough()
    {
        int hits = 0, charges = 0;
        for (int seed = 0; seed < 8; seed++)
        {
            var (w, boar, _) = Facing(4.5f, seed);
            Run(w, 14, x =>
            {
                var to = Flat(boar.Position) - Flat(x.Player.Ground);
                bool dodge = boar.State == AnimalState.Charge && to.Length() < 5.5f;
                return new Intents(false, Vector2.Normalize(to), dodge ? Vector2.UnitX : default);
            });
            hits += Count(w, GameEventKind.Gored);
            charges += Count(w, GameEventKind.BoarCharges);
        }
        Assert.True(charges > 12, $"{charges} charges");
        Assert.True(hits * 4 < charges, $"{hits} hits out of {charges}");
    }

    [Fact]
    public void Three_arrows_bring_it_down_and_come_back_with_the_meat()
    {
        var (w, boar, _) = Facing(9.5f);
        Arm(w, Item.Bow, 10);
        w.Play(Mode.Peaceful); // it does not come: one can aim
        for (int shot = 0; shot < 3; shot++)
        {
            boar.State = AnimalState.Graze;
            boar.Timer = 30;
            Assert.True(w.Archery.Shoot(At(w, boar), 1));
            Run(w, 0.6f);
            Assert.Empty(w.Archery.Arrows);
        }
        Assert.Equal(AnimalState.Dead, boar.State);
        Assert.Equal(1, Count(w, GameEventKind.BoarSlain));
        w.Player.Head = boar.Position + new Vector3(0.5f, PlayerBody.EyeHeight, 0);
        Assert.Same(boar, w.InReach().Beast);
        Assert.True(w.WorkFor(w.InReach()) > 1);
        Assert.True(w.Use());
        Assert.Equal((3, 2, 10), (w.Inventory[Item.BoarMeat], w.Inventory[Item.Leather], w.Inventory[Item.Arrow]));
        Assert.Contains(Goal.Hunt, w.Goals.Done);
        Assert.Null(w.InReach().Beast);
    }

    [Fact]
    public void A_lost_arrow_sticks_in_the_ground_and_is_picked_up_on_foot()
    {
        var (w, _, look) = Facing(6);
        w.Fauna.Animals.RemoveAll(a => a.Kind == AnimalKind.Boar);
        Arm(w, Item.Bow, 5);
        Assert.True(w.Archery.Shoot(new Vector3(look.X, -0.12f, look.Y), 0.5f));
        Assert.Equal(4, w.Inventory[Item.Arrow]);
        Run(w, 2);
        var arrow = Assert.Single(w.Archery.Arrows);
        Assert.True(arrow.Stuck);
        Assert.InRange(arrow.Position.Y - w.Island.HeightAt(arrow.Position.X, arrow.Position.Z), -0.1f, 3);
        w.Player.Head = arrow.Position + Vector3.UnitY * 1.4f;
        Run(w, 0.1f);
        Assert.Empty(w.Archery.Arrows);
        Assert.Equal(5, w.Inventory[Item.Arrow]);
    }

    [Fact]
    public void The_further_the_string_is_drawn_the_further_it_goes()
    {
        float Reach(float draw)
        {
            var w = Calm(4);
            OpenSea(w);
            Arm(w, Item.Bow, 5);
            Assert.True(w.Archery.Shoot(new Vector3(1, 0.1f, 0), draw));
            float far = 0;
            for (int k = 0; k < 300 && w.Archery.Arrows.Count > 0; k++) { far = Vector3.Distance(w.Archery.Arrows[0].Position, w.Player.Eyes); w.Step(Idle); }
            Assert.Empty(w.Archery.Arrows); // lost at sea
            return far;
        }
        Assert.True(Reach(1) > Reach(0.5f) + 5);
        var idle = Calm(4);
        Arm(idle, Item.Bow, 5);
        Assert.False(idle.Archery.Shoot(Vector3.UnitX, 0.05f)); // let down
        Assert.Equal(5, idle.Inventory[Item.Arrow]);
    }

    [Fact]
    public void A_bow_without_arrows_says_so()
    {
        var w = Calm(4);
        Arm(w, Item.Bow);
        Assert.False(w.Archery.Shoot(Vector3.UnitX, 1));
        Assert.Equal(1, Count(w, GameEventKind.NoArrow));
        w.Play(Mode.Creative);
        Assert.True(w.Archery.Shoot(Vector3.UnitX, 1));
    }

    [Fact]
    public void Arrows_stick_in_the_deck_and_travel_with_it()
    {
        var w = Calm(4);
        OpenSea(w);
        Arm(w, Item.Bow, 3);
        w.Player.Feet = Vector3.Zero;
        Assert.True(w.Archery.Shoot(new Vector3(0.75f, -1, 0), 1));
        Run(w, 0.5f);
        var arrow = Assert.Single(w.Archery.Arrows);
        Assert.True(arrow is { Stuck: true, Aboard: true });
        Assert.InRange(arrow.Position.Y, -0.01f, 0.01f);
        var before = arrow.Position;
        Run(w, 5);
        if (w.Archery.Arrows.Count > 0) Assert.Equal(before, arrow.Position); else Assert.Equal(3, w.Inventory[Item.Arrow]);
    }

    [Fact]
    public void An_arrow_wounds_the_shark_near_the_surface()
    {
        var w = Calm(4);
        OpenSea(w);
        Arm(w, Item.Bow, 5);
        w.Step(Idle);
        var at = w.Player.Eyes + new Vector3(7, 0, 0);
        w.Shark.Position = at with { Y = -0.4f };
        w.Shark.Heading = Vector3.UnitZ;
        int life = w.Shark.Life;
        Assert.True(w.Archery.Shoot(w.Shark.Position - w.Player.Eyes, 1));
        Run(w, 0.7f);
        Assert.Equal(life - 3, w.Shark.Life);
        Assert.Empty(w.Archery.Arrows);
    }

    [Fact]
    public void A_thrust_in_the_middle_of_a_charge_stops_it()
    {
        var (w, boar, _) = Facing(4);
        Arm(w, Item.Spear);
        for (int k = 0; k < 600 && !(boar.State == AnimalState.Charge && Vector3.Distance(boar.Position, w.Player.Ground) < 2.3f); k++) w.Step(Idle);
        Assert.Equal(AnimalState.Charge, boar.State);
        Assert.True(w.LandLife.Threat);
        Assert.True(w.Strike(At(w, boar), true));
        Assert.Equal(AnimalState.Warn, boar.State);
        Assert.Equal(2, boar.Wounds);
        Run(w, 1);
        Assert.Equal(100, w.Survival.Health);
    }

    [Fact]
    public void The_boar_stew_gives_strength()
    {
        var (w, boar, _) = Facing(2);
        w.Play(Mode.Peaceful);
        w.Inventory.Add(Item.BoarStew);
        w.Inventory.Grab(Item.BoarStew);
        Assert.True(w.Consume(w.Inventory, w.Inventory.Hand));
        Assert.Equal(Perk.Strong, w.Survival.Perk);
        Arm(w, Item.Spear);
        Assert.True(w.Strike(At(w, boar), true));
        Assert.Equal(3, boar.Wounds);
    }

    [Fact]
    public void Wounds_and_leather_are_saved()
    {
        var (w, boar, _) = Facing(6);
        boar.Wounds = 5;
        w.Worn.Add(Item.LeatherVest);
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal(5, again.Fauna.Animals.Single(a => a.Kind == AnimalKind.Boar).Wounds);
        Assert.True(again.Wears(Item.LeatherVest));
    }
}
