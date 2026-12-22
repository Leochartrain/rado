using System.Numerics;

namespace Rado.Sim.Sea;

/// <summary>A current vein: a band of fast water along a straight line (PMV; splines later).</summary>
public readonly record struct Vein(Vector2 Origin, Vector2 Direction, float Width, float Speed);

/// <summary>A gaussian eddy. Positive strength turns counter-clockwise (seen from above).</summary>
public readonly record struct Eddy(Vector2 Center, float Radius, float Strength);

/// <summary>
/// Divergence-free current derived from a stream function psi (ADR 0005):
/// velocity = (d psi / dz, -d psi / dx). No sinks, no sources, so floating debris never piles up.
/// </summary>
public sealed class CurrentField
{
    public Vector2 Background { get; init; } = new(0.18f, 0.04f);
    public List<Vein> Veins { get; } = [];
    public List<Eddy> Eddies { get; } = [];
    const float Eps = 0.5f;

    public static CurrentField Default()
    {
        var f = new CurrentField();
        f.Veins.Add(new Vein(new Vector2(0, 0), Vector2.Normalize(new Vector2(1f, 0.2f)), 70f, 0.55f));
        f.Veins.Add(new Vein(new Vector2(0, 400), Vector2.Normalize(new Vector2(1f, -0.35f)), 50f, 0.4f));
        f.Eddies.Add(new Eddy(new Vector2(600, 150), 120f, 60f));
        f.Eddies.Add(new Eddy(new Vector2(-500, -250), 160f, -80f));
        return f;
    }

    public float Psi(float x, float z)
    {
        // Background uniform flow (u, w): psi = u*z - w*x.
        float psi = Background.X * z - Background.Y * x;
        foreach (var v in Veins)
        {
            var rel = new Vector2(x, z) - v.Origin;
            var n = new Vector2(-v.Direction.Y, v.Direction.X); // left normal
            float s = Vector2.Dot(rel, n);
            // Along-vein speed = Speed * sech^2(s / Width). psi gradient along n gives that speed.
            psi += v.Speed * v.Width * MathF.Tanh(s / v.Width) * Sign(v.Direction, n);
        }
        foreach (var e in Eddies)
        {
            float r2 = Vector2.DistanceSquared(new Vector2(x, z), e.Center);
            psi += e.Strength * MathF.Exp(-r2 / (e.Radius * e.Radius));
        }
        return psi;
    }

    // velocity = (dpsi/dz, -dpsi/dx); for psi = f(s), s = dot(p, n): v = f'(s) * (n.z, -n.x).
    // With n the left normal of d, (n.z, -n.x) = (d.x, d.z) * sign: compute sign once so flow follows d.
    static float Sign(Vector2 d, Vector2 n) => MathF.Sign(Vector2.Dot(new Vector2(n.Y, -n.X), d));

    public Vector2 VelocityAt(float x, float z)
    {
        float dpsidz = (Psi(x, z + Eps) - Psi(x, z - Eps)) / (2 * Eps);
        float dpsidx = (Psi(x + Eps, z) - Psi(x - Eps, z)) / (2 * Eps);
        return new Vector2(dpsidz, -dpsidx);
    }
}
