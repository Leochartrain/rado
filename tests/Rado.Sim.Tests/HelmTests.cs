using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

public class HelmTests
{
    /// <summary>A square deck, far from any land.</summary>
    static World Afloat(int seed, int side)
    {
        var w = Rich.Player(seed);
        for (int ring = 0; ring < side * 2; ring++)
            for (int q = 0; q < side; q++)
                for (int r = 0; r < side; r++) if (q + r == ring && !w.Raft.Tiles.ContainsKey(new(q, r))) Assert.True(w.Build(new Spot(Piece.Foundation, new Square(q, r))));
        w.SetIsland(new Island(new Vector2(5000, 5000), 0, 1));
        w.Fauna.Animals.Clear();
        w.Play(Mode.Peaceful);
        return w;
    }

    /// <summary>The bow toward +X, the wheel in front of the player, an engine behind.</summary>
    static World Ship(int seed, int side = 4, int engines = 1)
    {
        var w = Afloat(seed, side);
        for (int k = 0; k < engines; k++) Assert.True(w.Craft(Recipe.Engine, new Vector3(0.3f, 0, 1.5f * k + 1.5f)));
        Assert.True(w.Craft(Recipe.Helm, new Vector3(1.5f, 0, 0)));
        w.StagePlayer(new(0.8f, 0, 0));
        w.Wind.Swing(new Rng(1));
        w.Step(Rich.Idle);
        return w;
    }

    static readonly Intents Ahead = new(false, Vector2.UnitX, new(0, 1)), Astern = new(false, Vector2.UnitX, new(0, -1)), Right = new(false, Vector2.UnitX, new(1, 0));

    static void Take(World w)
    {
        Assert.Equal(Station.Helm, w.InReach().Fixture?.Station);
        Assert.True(w.Touch());
        Assert.NotNull(w.Wheel);
    }

    static Fixture Engine(World w) => w.Raft.All(Station.Engine).First();

    [Fact]
    public void Steam_drives_the_raft_where_the_bow_points_even_against_the_wind()
    {
        var w = Ship(1);
        (w.Wind.Angle, w.Wind.Target) = (MathF.PI, MathF.PI);
        Take(w);
        var feet = w.Player.Feet;
        w.Step(Ahead); w.Step(Rich.Idle); w.Step(Ahead); w.Step(Rich.Idle);
        Assert.Equal(2, w.Raft.Throttle);
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.SteamOut); // a cold boiler
        Rich.Run(w, 5, Rich.Idle);
        Assert.True(w.Raft.Velocity.X < 0); // the wind still has it
        w.Raft.Fixtures.First(f => f.Station == Station.Engine).Fuel = 200;
        Rich.Run(w, 12, Rich.Idle);
        Assert.InRange(w.Raft.Velocity.X, 3.5f, 5);
        Assert.Equal(feet, w.Player.Feet); // held the wheel, did not walk
        // Half speed, stop, astern: one notch for each press, however long it lasts.
        Rich.Run(w, 1, Astern); w.Step(Rich.Idle);
        Assert.Equal(1, w.Raft.Throttle);
        Rich.Run(w, 1, Astern); w.Step(Rich.Idle); Rich.Run(w, 1, Astern);
        Assert.Equal(-1, w.Raft.Throttle);
        Rich.Run(w, 12, Rich.Idle);
        Assert.True(w.Raft.Velocity.X < -1.5f);
    }

    [Fact]
    public void The_firebox_takes_planks_and_burns_them_only_under_way()
    {
        var w = Ship(2);
        var engine = Engine(w);
        w.StagePlayer(new(0.3f, 0, 2.3f));
        w.Step(new(false, new Vector2(0, -1), LookY: -0.6f));
        int planks = w.Inventory[Item.Plank];
        Assert.True(w.Touch()); Assert.True(w.Touch());
        Assert.Equal(planks - 10, w.Inventory[Item.Plank]);
        Assert.False(w.Touch());
        Assert.Contains(w.Events, e => e.Kind == GameEventKind.FireboxFull);
        Rich.Run(w, 10, Rich.Idle);
        Assert.Equal(400, engine.Fuel);
        w.Raft.Throttle = 2;
        Rich.Run(w, 10, Rich.Idle);
        Assert.Equal(390, engine.Fuel, 0.1f);
        engine.Fuel = 1;
        w.Events.Clear();
        Rich.Run(w, 3, Rich.Idle);
        Assert.Equal(0, engine.Fuel);
        Assert.Single(w.Events, e => e.Kind == GameEventKind.SteamOut);
        Assert.False(w.Raft.Steaming);
        // Taken down, it gives back what was not burnt.
        engine.Fuel = 130;
        planks = w.Inventory[Item.Plank];
        Assert.True(w.Dismantle(engine));
        Assert.Equal(planks + 3, w.Inventory[Item.Plank]);
    }

    [Fact]
    public void The_rudder_turns_the_raft_around_its_middle_with_all_it_carries()
    {
        var w = Ship(3);
        Engine(w).Fuel = 400;
        Take(w);
        w.Raft.Throttle = 2;
        Rich.Run(w, 8, Rich.Idle);
        var bow = w.Raft.Bow!.Value;
        var feet = w.Player.Feet;
        Rich.Run(w, 4, Right);
        var now = w.Raft.Bow!.Value;
        float turned = MathF.Atan2(bow.X * now.Y - bow.Y * now.X, Vector2.Dot(bow, now));
        Assert.InRange(turned, 0.5f, 2); // to the right: from +X toward +Z
        Assert.Equal(feet, w.Player.Feet);
        // It then keeps its heading, and goes that way.
        Rich.Run(w, 6, Rich.Idle);
        now = w.Raft.Bow!.Value;
        Rich.Run(w, 5, Rich.Idle);
        Assert.True(Vector2.Distance(now, w.Raft.Bow!.Value) < 0.02f);
        Assert.True(Vector2.Dot(Vector2.Normalize(w.Raft.Velocity), now) > 0.93f);
        // Turning on the spot, the middle of the deck does not move.
        var raft = new Raft();
        var middle = raft.LocalToWorld(new(0.75f, 0, 0.75f));
        raft.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0);
        raft.TurnBy(1.1f);
        raft.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, raft.Yaw);
        Assert.True(Vector3.Distance(middle, raft.LocalToWorld(new(0.75f, 0, 0.75f))) < 1e-4f);
    }

    [Fact]
    public void The_wheel_is_let_go_by_the_same_key_a_jump_or_a_dive()
    {
        var w = Ship(4);
        Take(w);
        Assert.True(w.Touch());
        Assert.Null(w.Wheel);
        Take(w);
        w.Step(new(false, Vector2.UnitX, Up: true));
        Assert.Null(w.Wheel);
        Rich.Run(w, 1, Rich.Idle);
        Take(w);
        Assert.True(w.Dismantle(w.Wheel!));
        w.Step(Rich.Idle);
        Assert.Null(w.Wheel);
        // The feet are free again.
        var feet = w.Player.Feet;
        Rich.Run(w, 0.5f, Astern);
        Assert.NotEqual(feet, w.Player.Feet);
    }

    [Fact]
    public void Without_an_engine_the_wheel_works_the_sails()
    {
        var w = Afloat(5, 4);
        Assert.True(w.Craft(Recipe.Sail, new Vector3(3, 0, 3)));
        Assert.True(w.Craft(Recipe.Helm, new Vector3(1.5f, 0, 0), 0));
        w.StagePlayer(new(0.8f, 0, 0));
        w.Step(Rich.Idle);
        Take(w);
        var sail = w.Raft.All(Station.Sail).Single();
        sail.Turn = 2;
        w.Step(Ahead);
        Assert.True(sail.Open);
        Rich.Run(w, 10, Rich.Idle);
        Assert.Equal(0, sail.Turn, 0.01f);
        Rich.Run(w, 5, Right);
        Rich.Run(w, 8, Rich.Idle);
        Assert.True(Vector2.Dot(Vector2.Normalize(w.Raft.Velocity), w.Raft.Bow!.Value) > 0.95f);
        w.Step(Astern);
        Assert.False(sail.Open);
    }

    [Fact]
    public void A_big_raft_wants_a_second_engine()
    {
        float Speed(int side, int engines)
        {
            var w = Ship(6, side, engines);
            foreach (var e in w.Raft.All(Station.Engine)) e.Fuel = 300;
            w.Raft.Throttle = 2;
            return w.Raft.SteamPush()!.Value.Length();
        }
        Assert.Equal(Raft.SteamSpeed, Speed(4, 1), 0.01f);
        Assert.True(Speed(8, 1) < Raft.SteamSpeed * 0.6f);
        Assert.True(Speed(8, 2) > Speed(8, 1) * 1.3f);
    }

    [Fact]
    public void Running_aground_stops_the_engine_and_a_save_keeps_it_all()
    {
        var w = Ship(7);
        Engine(w).Fuel = 123;
        w.Raft.Throttle = 1;
        var again = new World(SaveData.FromJson(w.Save().ToJson()));
        Assert.Equal((1, 123f), (again.Raft.Throttle, again.Raft.All(Station.Engine).Single().Fuel));
        again.StageOffshore(18);
        again.Raft.Throttle = 2;
        again.Raft.All(Station.Engine).Single().Fuel = 400;
        var isle = new World(8);
        for (int q = 2; q < 4; q++) { isle.StageRiches(300); isle.Build(new Spot(Piece.Foundation, new Square(q, 0))); isle.Build(new Spot(Piece.Foundation, new Square(q, 1))); }
        isle.LearnAll();
        Assert.True(isle.Craft(Recipe.Engine, new Vector3(3, 0, 0)));
        Assert.True(isle.Craft(Recipe.Helm, new Vector3(1.5f, 0, 0), 0));
        isle.Raft.All(Station.Engine).Single().Fuel = 400;
        isle.StageOffshore(12);
        var to = isle.Island.Centre - new Vector2(isle.Raft.Position.X, isle.Raft.Position.Z);
        isle.Raft.TurnBy(MathF.Atan2(to.Y, to.X));
        isle.Raft.Throttle = 2;
        for (int k = 0; k < 60 * 60 && !isle.Events.Any(e => e.Kind == GameEventKind.Beached); k++) isle.Step(Rich.Idle);
        Assert.Contains(isle.Events, e => e.Kind == GameEventKind.Beached);
        Assert.Equal(0, isle.Raft.Throttle);
    }

    [Fact]
    public void An_engine_stands_on_the_lowest_deck_only()
    {
        Assert.True(Fixture.NeedsHull(Station.Engine));
        var w = Rich.Deck(9, 4);
        Assert.True(w.Build(new Spot(Piece.Posts, new Square(1, 1))));
        Assert.True(w.Build(new Spot(Piece.Floor, new Square(1, 1), 1)));
        Assert.False(w.Raft.CanStand(Station.Engine, Raft.Middle(new(new(1, 1), 1)), 0));
        Assert.True(w.Raft.CanStand(Station.Helm, Raft.Middle(new(new(1, 1), 1)), 0));
    }
}
