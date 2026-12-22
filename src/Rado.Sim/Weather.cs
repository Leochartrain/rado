namespace Rado.Sim;

public enum WeatherKind { Calm, Breeze, Swell, Rain, Fog, Storm }

/// <summary>What the weather does to the world. Every value but Amplitude is 0..1.</summary>
public readonly record struct WeatherLook(float Amplitude, float Wind, float Rain, float Cloud, float Fog)
{
    public static WeatherLook Of(WeatherKind k) => k switch
    {
        WeatherKind.Calm => new(0.14f, 0.10f, 0, 0.30f, 0),
        WeatherKind.Breeze => new(0.26f, 0.35f, 0, 0.48f, 0),
        WeatherKind.Swell => new(0.42f, 0.50f, 0, 0.56f, 0),
        WeatherKind.Rain => new(0.32f, 0.45f, 0.6f, 0.85f, 0.25f),
        WeatherKind.Fog => new(0.12f, 0.05f, 0, 0.70f, 1f),
        _ => new(0.80f, 1f, 1f, 1f, 0.35f),
    };

    public WeatherLook Toward(WeatherLook o, float k) => new(
        Amplitude + (o.Amplitude - Amplitude) * k, Wind + (o.Wind - Wind) * k, Rain + (o.Rain - Rain) * k,
        Cloud + (o.Cloud - Cloud) * k, Fog + (o.Fog - Fog) * k);
}

/// <summary>
/// Markov chain (SPEC 5.7). The next state is drawn in advance: that is what lets the rays announce a storm
/// truthfully. A storm only follows swell or rain, never a calm sea.
/// </summary>
public sealed class Weather
{
    public const float StormWarningSeconds = 180f;

    public WeatherKind Now { get; internal set; } = WeatherKind.Breeze;
    public WeatherKind Next { get; internal set; } = WeatherKind.Swell;
    /// <summary>Seconds before Next begins.</summary>
    public float Left { get; internal set; } = 300f;
    public WeatherLook Look { get; internal set; } = WeatherLook.Of(WeatherKind.Breeze);

    public bool StormSoon => Next == WeatherKind.Storm && Left < StormWarningSeconds;

    internal void Step(float dt, Rng rng)
    {
        Look = Look.Toward(WeatherLook.Of(Now), dt / 22f);
        Left -= dt;
        if (Left > 0) return;
        Now = Next;
        Left = Now switch
        {
            WeatherKind.Storm => rng.Range(120, 200),
            WeatherKind.Rain => rng.Range(190, 300),
            WeatherKind.Fog => rng.Range(150, 240),
            _ => rng.Range(240, 440),
        };
        Next = Draw(Now, rng.Unit());
    }

    static WeatherKind Draw(WeatherKind from, float r)
    {
        (WeatherKind, float)[] row = from switch
        {
            WeatherKind.Calm => [(WeatherKind.Breeze, 0.65f), (WeatherKind.Fog, 0.35f)],
            WeatherKind.Breeze => [(WeatherKind.Swell, 0.45f), (WeatherKind.Calm, 0.25f), (WeatherKind.Rain, 0.30f)],
            WeatherKind.Swell => [(WeatherKind.Storm, 0.40f), (WeatherKind.Rain, 0.25f), (WeatherKind.Breeze, 0.35f)],
            WeatherKind.Rain => [(WeatherKind.Storm, 0.30f), (WeatherKind.Breeze, 0.45f), (WeatherKind.Fog, 0.25f)],
            WeatherKind.Fog => [(WeatherKind.Calm, 0.5f), (WeatherKind.Breeze, 0.5f)],
            _ => [(WeatherKind.Rain, 0.4f), (WeatherKind.Swell, 0.2f), (WeatherKind.Calm, 0.4f)],
        };
        foreach (var (k, p) in row) if ((r -= p) < 0) return k;
        return row[0].Item1;
    }
}
