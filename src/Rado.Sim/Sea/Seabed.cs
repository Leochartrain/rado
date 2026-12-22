namespace Rado.Sim.Sea;

/// <summary>
/// The sea floor: a rolling plain, reef plateaus and winding canyons.
/// HeightAt has the same formula as game/shaders/floor.gdshaderinc (keep in sync).
/// </summary>
public static class Seabed
{
    public const float Plain = -15f;

    static float Smooth(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static float HeightAt(float x, float z)
    {
        float wx = x + 22 * MathF.Sin(z * 0.013f + 0.7f) + 9 * MathF.Sin(z * 0.031f);
        float wz = z + 22 * MathF.Sin(x * 0.011f + 2.1f) + 9 * MathF.Sin(x * 0.029f);
        float canyon = Canyon(wx, wz);
        float reef = Smooth(0.85f, 1.10f, MathF.Sin(wx * 0.0147f + 0.4f) + MathF.Sin(wz * 0.0163f + 1.9f)) * (1 - canyon);
        return Plain
            + 2.6f * MathF.Sin(wx * 0.023f) * MathF.Sin(wz * 0.019f + 1f)
            + 1.1f * MathF.Sin(x * 0.067f + 1.3f * MathF.Sin(z * 0.041f))
            + 0.35f * MathF.Sin(x * 0.19f + z * 0.13f)
            + reef * (5.5f + 0.9f * MathF.Sin(x * 0.34f + 1.2f * MathF.Sin(z * 0.11f)) * MathF.Sin(z * 0.29f)) - 30f * canyon;
    }

    /// <summary>1 at the bottom of a canyon, 0 on the plain.</summary>
    static float Canyon(float wx, float wz) => 1 - Smooth(0.10f, 0.42f, MathF.Abs(MathF.Sin(wx * 0.0113f + 1.9f * MathF.Sin(wz * 0.0059f) + 0.7f)));

    /// <summary>Rise over run.</summary>
    public static float SlopeAt(float x, float z)
    {
        float dx = HeightAt(x + 1, z) - HeightAt(x - 1, z), dz = HeightAt(x, z + 1) - HeightAt(x, z - 1);
        return MathF.Sqrt(dx * dx + dz * dz) / 2;
    }

    /// <summary>Density of the kelp forests, 0..1. They like gentle ground between 9 and 21 m.</summary>
    public static float KelpAt(float x, float z)
    {
        float patch = MathF.Sin(x * 0.037f + 1.7f * MathF.Sin(z * 0.023f + 0.6f)) + MathF.Sin(z * 0.041f + 1.4f * MathF.Sin(x * 0.027f + 2.2f));
        float k = Smooth(0.75f, 1.15f, patch);
        if (k <= 0) return 0;
        float h = HeightAt(x, z);
        return h is > -21 and < -9 && SlopeAt(x, z) < 0.6f ? k : 0;
    }
}
