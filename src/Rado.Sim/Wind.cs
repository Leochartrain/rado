using System.Numerics;

namespace Rado.Sim;

/// <summary>
/// One wind for the whole sea. It holds its direction, and swings when the weather changes. The surface creeps along with it,
/// and the raft, which stands high in the wind, runs over what floats low. Replaces the current field of ADR 0005 (see ADR 0008).
/// </summary>
public sealed class Wind
{
    /// <summary>Speed of the surface water (m/s).</summary>
    public const float SeaDrift = 0.3f;
    const float SwingPerSecond = 0.03f;

    /// <summary>Radians; the direction the wind blows toward, in XZ.</summary>
    public float Angle { get; internal set; } = 0.2f;
    public float Target { get; internal set; } = 0.2f;
    /// <summary>0..1</summary>
    public float Strength { get; internal set; } = 0.35f;

    public Vector2 Direction => new(MathF.Cos(Angle), MathF.Sin(Angle));
    public Vector2 Current => Direction * SeaDrift;

    internal void Step(float dt, float strength) =>
        (Strength, Angle) = (strength, Angle + Math.Clamp(Target - Angle, -SwingPerSecond * dt, SwingPerSecond * dt));

    internal void Swing(Rng rng) => Target = Angle + rng.Range(-1.1f, 1.1f);
}
