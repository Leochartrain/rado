using System.Numerics;

namespace Rado.Sim.Sea;

/// <summary>One Gerstner wave. Same formula as game/shaders/ocean.gdshader (keep in sync, see ADR 0003).</summary>
public readonly record struct GerstnerWave(float DirX, float DirZ, float Steepness, float Wavelength)
{
    public float K => 2f * MathF.PI / Wavelength;
    /// <summary>Deep-water pulsation, rounded so that a whole number of cycles fits in Waves.LoopSeconds.</summary>
    public float Omega
    {
        get
        {
            const float unit = 2f * MathF.PI / Waves.LoopSeconds;
            return MathF.Round(MathF.Sqrt(Waves.Gravity * K) / unit) * unit;
        }
    }
}

/// <summary>Sum of Gerstner waves. Carries buoyancy; the shader renders the exact same displacement.</summary>
public sealed class Waves
{
    public const float Gravity = 9.81f;
    public const int MaxWaves = 8;
    /// <summary>The whole sea repeats after this time: keeps shader and sim clocks small and precise.</summary>
    public const float LoopSeconds = 600f;

    readonly GerstnerWave[] _waves;
    readonly (float k, float omega, float a)[] _known; // K, Omega and amplitude never change: this runs thousands of times a second
    public IReadOnlyList<GerstnerWave> List => _waves;
    public float Amplitude { get; set; } = 1f;

    public Waves(IEnumerable<GerstnerWave> waves)
    {
        _waves = waves.Select(w =>
        {
            var d = Vector2.Normalize(new Vector2(w.DirX, w.DirZ));
            return w with { DirX = d.X, DirZ = d.Y };
        }).ToArray();
        _known = [.. _waves.Select(w => (w.K, w.Omega, w.Steepness / w.K))];
        if (_waves.Length is 0 or > MaxWaves) throw new ArgumentException($"1..{MaxWaves} waves expected");
        if (_waves.Sum(w => w.Steepness) > 1f) throw new ArgumentException("Total steepness must be <= 1 (no loops)");
    }

    /// <summary>Calm swell used by the PMV.</summary>
    public static Waves Default() => new([
        new(1.0f, 0.25f, 0.20f, 38f),
        new(0.8f, -0.45f, 0.16f, 21f),
        new(0.3f, 1.0f, 0.12f, 11f),
        new(-0.6f, 0.8f, 0.08f, 6.5f),
    ]);

    /// <summary>Displacement of the undisturbed surface point (x, z) at time t.</summary>
    public Vector3 Displacement(float x, float z, float t)
    {
        var d = Vector3.Zero;
        for (int i = 0; i < _waves.Length; i++)
        {
            ref readonly var w = ref _waves[i];
            var (k, omega, high) = _known[i];
            var (s, c) = MathF.SinCos(k * (w.DirX * x + w.DirZ * z) - omega * t);
            float a = high * Amplitude;
            d.X += w.DirX * a * c;
            d.Y += a * s;
            d.Z += w.DirZ * a * c;
        }
        return d;
    }

    /// <summary>Water height at world (x, z): inverts the horizontal Gerstner shift by fixed-point iteration.</summary>
    public float HeightAt(float x, float z, float t)
    {
        float px = x, pz = z;
        // Steep storm seas converge slowly: stop when the point moves by less than a centimetre.
        for (int i = 0; i < 14; i++)
        {
            var d = Displacement(px, pz, t);
            float nx = x - d.X, nz = z - d.Z;
            float moved = MathF.Abs(nx - px) + MathF.Abs(nz - pz);
            px = nx;
            pz = nz;
            if (moved < 0.01f) break;
        }
        return Displacement(px, pz, t).Y;
    }

    /// <summary>Surface normal at world (x, z), by central differences on HeightAt.</summary>
    public Vector3 NormalAt(float x, float z, float t, float eps = 0.35f)
    {
        float hx = HeightAt(x + eps, z, t) - HeightAt(x - eps, z, t);
        float hz = HeightAt(x, z + eps, t) - HeightAt(x, z - eps, t);
        return Vector3.Normalize(new Vector3(-hx, 2f * eps, -hz));
    }
}
