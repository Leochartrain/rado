namespace Rado.Sim;

/// <summary>SplitMix64. Its whole state is one number, so a saved game resumes the exact same sequence.</summary>
public sealed class Rng(ulong state)
{
    public ulong State { get; private set; } = state;

    ulong Next64()
    {
        State += 0x9E3779B97F4A7C15UL;
        ulong z = State;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>0 (included) to 1 (excluded).</summary>
    public float Unit() => (Next64() >> 40) * (1f / (1 << 24));
    public float Range(float a, float b) => a + Unit() * (b - a);
    /// <summary>a (included) to b (excluded).</summary>
    public int Int(int a, int b) => a + (int)(Next64() % (ulong)(b - a));
}
