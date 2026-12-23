using System.Numerics;
using System.Runtime.Intrinsics;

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
    /// <summary>The same waves four by four: this formula runs thousands of times a second. Missing ones have no height.</summary>
    readonly record struct Four(Vector128<float> DirX, Vector128<float> DirZ, Vector128<float> K, Vector128<float> Omega, Vector128<float> High);
    readonly Four[] _fours;
    public IReadOnlyList<GerstnerWave> List => _waves;
    public float Amplitude { get; set; } = 1f;

    public Waves(IEnumerable<GerstnerWave> waves)
    {
        _waves = waves.Select(w =>
        {
            var d = Vector2.Normalize(new Vector2(w.DirX, w.DirZ));
            return w with { DirX = d.X, DirZ = d.Y };
        }).ToArray();
        _fours = [.. _waves.Chunk(4).Select(c =>
        {
            Vector128<float> Pack(Func<GerstnerWave, float> of) => Vector128.Create([.. c.Select(of), .. new float[4 - c.Length]]);
            return new Four(Pack(w => w.DirX), Pack(w => w.DirZ), Pack(w => w.K), Pack(w => w.Omega), Pack(w => w.Steepness / w.K));
        })];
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
        float dx = 0, dy = 0, dz = 0;
        var (vx, vz, vt, amplitude) = (Vector128.Create(x), Vector128.Create(z), Vector128.Create(t), Vector128.Create(Amplitude));
        foreach (ref readonly var q in _fours.AsSpan())
        {
            var (s, c) = Vector128.SinCos(q.K * (q.DirX * vx + q.DirZ * vz) - q.Omega * vt);
            var a = q.High * amplitude;
            dx += Vector128.Sum(q.DirX * a * c);
            dy += Vector128.Sum(a * s);
            dz += Vector128.Sum(q.DirZ * a * c);
        }
        return new(dx, dy, dz);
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
