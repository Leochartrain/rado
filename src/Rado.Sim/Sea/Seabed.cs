namespace Rado.Sim.Sea;

/// <summary>Sand bank under the raft. Same formula as game/shaders/seabed.gdshader (keep in sync).</summary>
public static class Seabed
{
    public const float Depth = 14.5f;

    public static float HeightAt(float x, float z) => -Depth
        + 1.6f * MathF.Sin(x * 0.047f + 1.3f * MathF.Sin(z * 0.021f))
        + 1.1f * MathF.Sin(z * 0.063f + 0.9f * MathF.Sin(x * 0.033f))
        + 0.35f * MathF.Sin(x * 0.19f + z * 0.13f);
}
