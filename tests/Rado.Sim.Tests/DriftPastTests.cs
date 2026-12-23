using System.Numerics;
using Rado.Sim;
using Xunit;

namespace Rado.Sim.Tests;

/// <summary>Whatever the island and the side one comes from, a drifting raft always gets away by itself.</summary>
public abstract class DriftPast(IslandKind kind)
{
    static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    protected void Try(int seed, float turn, Vector2 local)
    {
        var w = IslandTests.Calm(seed);
        w.SetIsland(new Island(new Vector2(4000, 0), w.Wind.Angle + turn, -seed, kind));
        var isle = w.Island;
        var p = isle.ToWorld(local);
        w.Raft.Position = new Vector3(p.X, 0, p.Y);
        w.Player.PutOnDeck(default);
        int k = 0;
        for (; k < 60 * 60 * 11 && Vector2.Distance(Flat(w.Raft.Position), isle.Centre) < 130; k++)
        {
            w.Step(IslandTests.Idle);
            w.Events.Clear();
            Assert.True(isle.HeightAt(w.Raft.Position.X, w.Raft.Position.Z) < 0, "the raft climbed the beach");
        }
        var end = isle.ToLocal(w.Raft.Position.X, w.Raft.Position.Z);
        if (k >= 60 * 60 * 11) throw new Exception($"{kind} seed {seed} turn {turn:0.0} from {local}: stuck at {end}, height {isle.HeightAt(w.Raft.Position.X, w.Raft.Position.Z):0.0} held {w.Raft.Held}");
    }

    /// <summary>turn: the bay looks at the wind (pi), away from it (0) or across.</summary>
    protected void Outside(float turn)
    {
        for (int seed = 1; seed <= 2; seed++)
            foreach (float side in new[] { -18f, 9f })
            {
                // From upwind, a little to one side.
                float a = -turn + MathF.PI;
                var from = new Vector2(MathF.Cos(a), MathF.Sin(a)) * 105 + new Vector2(-MathF.Sin(a), MathF.Cos(a)) * side;
                Try(seed, turn, from);
            }
    }
}

public class DriftPastAtollA() : DriftPast(IslandKind.Atoll)
{
    [Theory] [InlineData(0f)] [InlineData(3.14f)] public void From_outside(float turn) => Outside(turn);
}
public class DriftPastAtollB() : DriftPast(IslandKind.Atoll)
{
    [Theory] [InlineData(0f)] [InlineData(1.6f)] [InlineData(3.14f)] [InlineData(4.7f)] public void Out_of_the_lagoon(float turn) { Try(1, turn, new(2, 1)); Try(2, turn, new(-3, 2)); }
}
public class DriftPastVolcano() : DriftPast(IslandKind.Volcano)
{
    [Theory] [InlineData(0f)] [InlineData(1.6f)] [InlineData(3.14f)] public void From_outside(float turn) => Outside(turn);
}
