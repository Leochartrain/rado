using System;
using System.Collections.Generic;
using Godot;

namespace Rado.Client;

/// <summary>Provisional sounds, synthesised at start-up. No external asset.</summary>
public partial class Sounds : Node
{
    const int Rate = 22050;
    readonly Dictionary<string, AudioStreamWav> _bank = [];
    readonly List<AudioStreamPlayer> _voices = [];
    int _next;
    AudioStreamPlayer _reel = null!, _sea = null!, _rain = null!;
    readonly AudioEffectLowPassFilter _muffle = new() { CutoffHz = 520 };

    public override void _Ready()
    {
        var rng = new Random(5);
        double Noise() => rng.NextDouble() * 2 - 1;

        // Sea: low-passed noise under two slow swells whose periods divide the loop length.
        double lp = 0, lp2 = 0;
        _bank["sea"] = Make(12, (t, _) =>
        {
            lp += (Noise() - lp) * 0.10;
            lp2 += (lp - lp2) * 0.25;
            double swell = 0.55 + 0.28 * Math.Sin(t * Math.Tau / 6) + 0.17 * Math.Sin(t * Math.Tau / 4 + 1);
            return (lp2 * 1.6 + lp * 0.25) * swell;
        }, loop: true);
        double s = 0;
        _bank["splash"] = Make(0.7, (t, _) => { s += (Noise() - s) * (0.5 * Math.Exp(-t * 4) + 0.03); return s * Math.Exp(-t * 6) * 1.6; });
        _bank["throw"] = Make(0.35, (t, _) => { s += (Noise() - s) * 0.25; return s * Math.Sin(Math.PI * t / 0.35) * 0.7; });
        _bank["catch"] = Make(0.3, (t, _) => (Math.Sin(t * Math.Tau * (110 - 120 * t)) * 0.8 + Noise() * 0.2) * Math.Exp(-t * 14));
        _bank["snap"] = Make(0.25, (t, _) => (Noise() * 0.6 + Math.Sin(t * Math.Tau * 340) * 0.4) * Math.Exp(-t * 22));
        _bank["wood"] = Make(0.22, (t, _) => (Math.Sin(t * Math.Tau * 190) + 0.5 * Math.Sin(t * Math.Tau * 427)) * Math.Exp(-t * 26) * 0.7);
        _bank["gain"] = Make(0.25, (t, _) => (Math.Sin(t * Math.Tau * 660) + 0.4 * Math.Sin(t * Math.Tau * 1320)) * Math.Exp(-t * 16) * 0.3);
        _bank["drink"] = Make(0.6, (t, _) => Math.Sin(t * Math.Tau * (260 + 120 * Math.Sin(t * 31))) * Math.Max(0, Math.Sin(t * 31)) * 0.3);
        _bank["reel"] = Make(0.5, (t, _) => { double p = t % 0.125; return Noise() * Math.Exp(-p * 220) * 0.6; }, loop: true);

        _bank["bite"] = Make(0.4, (t, _) => { double p = t % 0.13; s += (Noise() - s) * 0.4; return (s * 1.6 + Math.Sin(p * Math.Tau * 95) * 0.7) * Math.Exp(-p * 24) * Math.Exp(-t * 4); });
        _bank["thrust"] = Make(0.22, (t, _) => { s += (Noise() - s) * 0.5; return s * Math.Sin(Math.PI * t / 0.22) * 0.5; });
        _bank["hit"] = Make(0.28, (t, _) => (Math.Sin(t * Math.Tau * (90 - 100 * t)) + Noise() * 0.25) * Math.Exp(-t * 16) * 0.9);
        _bank["hurt"] = Make(0.5, (t, _) => { s += (Noise() - s) * 0.12; return (Math.Sin(t * Math.Tau * 62) * 0.8 + s) * Math.Exp(-t * 7); });
        _bank["dread"] = Make(2.4, (t, _) => (Math.Sin(t * Math.Tau * 49) + Math.Sin(t * Math.Tau * 51.9)) * 0.32 * Math.Sin(Math.PI * t / 2.4));
        _bank["gull"] = Make(0.9, (t, _) => { double p = t % 0.3; return Math.Tanh(2.2 * Math.Sin(p * Math.Tau * (1150 - 1300 * p))) * Math.Sin(Math.PI * Math.Min(1, p / 0.24)) * 0.16; });
        double song = 0;
        _bank["whale"] = Make(5.5, (t, _) =>
        {
            double f = 95 + 60 * Math.Sin(t * 1.1) + 45 * Math.Sin(t * 2.3 + 1);
            song += f / Rate * Math.Tau;
            return (Math.Sin(song) * 0.6 + Math.Sin(song * 2) * 0.22 + Math.Sin(song * 3.01) * 0.08) * Math.Sin(Math.PI * t / 5.5) * (0.65 + 0.35 * Math.Sin(t * 3.4)) * 0.5;
        });
        // The island. Placeholders too, until real recordings.
        _bank["sand"] = Make(0.16, (t, _) => { s += (Noise() - s) * 0.45; return s * Math.Sin(Math.PI * t / 0.16) * 0.8; });
        _bank["ping"] = Make(0.22, (t, _) => (Math.Sin(t * Math.Tau * 1180) + 0.45 * Math.Sin(t * Math.Tau * 2360) + 0.25 * Math.Sin(t * Math.Tau * 3190)) * Math.Exp(-t * 24) * Math.Min(1, t * 900) * 0.35);
        double e = 0;
        // The blade bites, then the earth falls aside.
        _bank["dig"] = Make(0.55, (t, _) => { e += (Noise() - e) * (t < 0.12 ? 0.55 : 0.30); return e * (Math.Exp(-t * 26) * 1.3 + (t > 0.24 ? Math.Sin(Math.PI * Math.Min(1, (t - 0.24) / 0.31)) * 0.55 : 0)); });
        _bank["chip"] = Make(0.20, (t, _) => (Math.Sin(t * Math.Tau * 2350) * 0.5 + Math.Sin(t * Math.Tau * 3710) * 0.3 + Noise() * 0.5 * Math.Exp(-t * 60)) * Math.Exp(-t * 34) * 0.7);
        _bank["blow"] = Make(1.5, (t, _) => { s += (Noise() - s) * (0.10 + 0.35 * Math.Exp(-t * 3)); return s * Math.Min(1, t * 14) * Math.Exp(-t * 2.6) * 1.2; });
        _bank["leaves"] = Make(0.24, (t, _) => (Noise() * 0.5 * (Math.Sin(t * 190) > 0.2 ? 1 : 0.25)) * Math.Sin(Math.PI * t / 0.24) * 0.6);
        _bank["wade"] = Make(0.45, (t, _) => { s += (Noise() - s) * (0.30 * Math.Exp(-t * 7) + 0.05); return s * Math.Sin(Math.PI * Math.Min(1, t / 0.45)) * 1.3; });
        _bank["chop"] = Make(0.34, (t, _) => (Math.Sin(t * Math.Tau * (172 - 130 * t)) * 0.9 + Math.Sin(t * Math.Tau * 431) * 0.4 * Math.Exp(-t * 34) + Noise() * 0.8 * Math.Exp(-t * 85)) * Math.Exp(-t * 17) * 0.85);
        // A tree going down: fibres that give way one after the other, then the crown on the ground.
        double crack = 0, thud = 0;
        _bank["fell"] = Make(3.1, (t, _) =>
        {
            const double down = IslandView.FallSeconds;
            if (t < down)
            {
                crack += (7 + 44 * Math.Pow(t / down, 2)) / Rate;
                double p = crack % 1, own = Math.Sin(Math.Floor(crack) * 12.99);
                return Math.Tanh((Math.Sin(p * Math.Tau * (8 + 4 * own)) * Math.Exp(-p * 8) * 0.8 + Noise() * 0.5 * Math.Exp(-p * 26)) * (0.35 + 0.65 * t / down)) * 0.7;
            }
            double after = t - down;
            thud += (Noise() - thud) * (0.05 + 0.30 * Math.Exp(-after * 9));
            return Math.Tanh(thud * 3.4 * Math.Exp(-after * 5) + Math.Sin(after * Math.Tau * (56 - 16 * after)) * Math.Exp(-after * 8) + Noise() * 0.26 * Math.Exp(-after * 3.4) * (0.6 + 0.4 * Math.Sin(after * 61))) * 0.95 * Math.Min(1, (3.1 - t) * 4);
        });
        double gp = 0;
        _bank["goat"] = Make(0.8, (t, _) =>
        {
            double f = 330 - 50 * t + 22 * Math.Sin(t * Math.Tau * 11); // the shake in the voice
            gp += f / Rate * Math.Tau;
            return Math.Tanh(1.6 * (Math.Sin(gp) + 0.6 * Math.Sin(2 * gp) + 0.5 * Math.Sin(3 * gp) + 0.3 * Math.Sin(5 * gp))) * (0.7 + 0.3 * Math.Sin(t * Math.Tau * 11)) * Math.Min(1, t * 18) * Math.Min(1, (0.8 - t) * 5) * 0.32;
        });
        double pp = 0;
        // A string let go, a point in wood, a boar's breath, its cry, its hooves.
        double phase = 0;
        _bank["bow"] = Make(0.42, (t, _) => { s += (Noise() - s) * 0.4; return Math.Sin(t * Math.Tau * (150 - 60 * t)) * Math.Exp(-t * 19) * 0.75 + Math.Sin(t * Math.Tau * 407) * Math.Exp(-t * 30) * 0.22 + s * Math.Exp(-t * 26) * 0.7; });
        _bank["thud"] = Make(0.2, (t, _) => (Math.Sin(t * Math.Tau * (240 - 300 * t)) * 0.7 + Noise() * 0.6 * Math.Exp(-t * 90)) * Math.Exp(-t * 30) * 0.9);
        _bank["snort"] = Make(0.7, (t, _) => { double p = t % 0.35; s += (Noise() - s) * 0.30; return Math.Tanh((s * 1.7 + 0.6 * Math.Sin(t * Math.Tau * 74) * Math.Sin(t * Math.Tau * 31)) * Math.Sin(Math.PI * Math.Min(1, p / 0.27)) * 1.5) * 0.7; });
        _bank["squeal"] = Make(0.75, (t, _) => { double f = 620 + 420 * Math.Sin(Math.PI * Math.Min(1, t / 0.5)) + 60 * Math.Sin(t * 95); phase += f / Rate; return Math.Tanh(2.6 * Math.Sin(phase * Math.Tau) + 1.1 * Math.Sin(phase * Math.Tau * 2) + Noise() * 0.5) * Math.Sin(Math.PI * Math.Min(1, t / 0.75)) * 0.34; });
        // A net through the air. A hen, in two or three words.
        _bank["net"] = Make(0.4, (t, _) => { s += (Noise() - s) * (0.10 + 0.25 * Math.Sin(Math.PI * t / 0.4)); return s * Math.Sin(Math.PI * t / 0.4) * 1.5; });
        _bank["cluck"] = Make(0.62, (t, _) => { double k = t % 0.21, on = t < 0.42 ? 0.075 : 0.16, f = t < 0.42 ? 430 - 900 * k : 520 + 500 * Math.Sin(Math.PI * Math.Min(1, k / on)); phase += f / Rate; return k > on ? 0 : Math.Tanh(2.2 * Math.Sin(phase * Math.Tau) + 1.4 * Math.Sin(phase * Math.Tau * 2) + 0.8 * Math.Sin(phase * Math.Tau * 3)) * Math.Sin(Math.PI * k / on) * 0.36; });
        _bank["hoof"] = Make(0.12, (t, _) => (Math.Sin(t * Math.Tau * (120 - 200 * t)) + Noise() * 0.35) * Math.Exp(-t * 42) * 0.9);
        _bank["parrot"] = Make(0.7, (t, _) =>
        {
            double p = t % 0.23;
            pp += (1500 - 2600 * p + 160 * Math.Sin(p * 700)) / Rate * Math.Tau;
            return (Math.Tanh(3 * Math.Sin(pp)) * 0.7 + Noise() * 0.3) * Math.Sin(Math.PI * Math.Min(1, p / 0.19)) * 0.22;
        });
        double bp = 0;
        _bank["bird"] = Make(1.1, (t, _) =>
        {
            double p = t % 0.27, k = Math.Floor(t / 0.27);
            bp += (2600 + 500 * Math.Sin(k * 2.1) + 900 * Math.Sin(p * 24)) / Rate * Math.Tau;
            return Math.Sin(bp) * Math.Pow(Math.Sin(Math.PI * Math.Min(1, p / 0.18)), 2) * 0.35;
        });
        _bank["cricket"] = Make(1.2, (t, _) => Math.Sin(t * Math.Tau * 4300) * Math.Max(0, Math.Sin(t * Math.Tau * 28)) * (t % 0.4 < 0.22 ? 1 : 0) * 0.25);
        // Thunder: a crack smothered by the distance, then rolls that come back.
        double t1 = 0, t2 = 0;
        _bank["thunder"] = Make(6.5, (t, _) =>
        {
            double n = Noise();
            t1 += (n - t1) * (0.02 + 0.10 * Math.Exp(-t * 4));
            t2 += (t1 - t2) * 0.10;
            double roll = Math.Exp(-t * 0.65) * (0.55 + 0.45 * Math.Sin(t * 5.1 + 2 * Math.Sin(t * 1.7))) + Math.Exp(-t * 3.5) * 1.1;
            return Math.Tanh((t2 * 9 + t1 * 1.2) * roll) * Math.Min(1, t * 25) * Math.Min(1, (6.5 - t) * 1.5) * 0.9;
        });
        double r1 = 0;
        _bank["rain"] = Make(4, (_, _) => { double n = Noise(); r1 += (n - r1) * 0.55; return (n - r1) * 0.28 + r1 * 0.12; }, loop: true);

        for (int i = 0; i < 6; i++) { var v = new AudioStreamPlayer(); AddChild(v); _voices.Add(v); }
        AddChild(_sea = new AudioStreamPlayer { Stream = _bank["sea"], VolumeDb = -9 });
        _sea.Play();
        AddChild(_rain = new AudioStreamPlayer { Stream = _bank["rain"], VolumeDb = -80 });
        _rain.Play();
        // The master bus outlives the scene when a new game starts.
        while (AudioServer.GetBusEffectCount(0) > 0) AudioServer.RemoveBusEffect(0, 0);
        AudioServer.AddBusEffect(0, _muffle);
        AudioServer.SetBusEffectEnabled(0, 0, false);
        _reel = new AudioStreamPlayer { Stream = _bank["reel"], VolumeDb = -14 };
        AddChild(_reel);
    }

    public void Play(string name, float db = -6)
    {
        var v = _voices[_next++ % _voices.Count];
        v.Stream = _bank[name];
        v.VolumeDb = db;
        v.PitchScale = 0.94f + GD.Randf() * 0.12f;
        v.Play();
    }

    public void Ambience(float volume, float seaVolume, float swell, float rain, bool underwater)
    {
        AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb(Mathf.Max(volume, 0.0001f)));
        _sea.VolumeDb = Mathf.LinearToDb(Mathf.Max(seaVolume * (0.22f + swell * 0.5f), 0.0001f));
        _rain.VolumeDb = Mathf.LinearToDb(Mathf.Max(seaVolume * rain * 0.6f, 0.0001f));
        AudioServer.SetBusEffectEnabled(0, 0, underwater);
    }

    /// <summary>Ratchet of the reel; pitch rises with rope strain.</summary>
    public void Reel(bool on, float strain)
    {
        if (on && !_reel.Playing) _reel.Play();
        else if (!on && _reel.Playing) _reel.Stop();
        _reel.PitchScale = 0.9f + strain * 0.7f;
    }

    internal static AudioStreamWav Make(double seconds, Func<double, int, double> f, bool loop = false)
    {
        int n = (int)(seconds * Rate), fade = loop ? Rate / 4 : 0;
        var raw = new double[n + fade];
        for (int i = 0; i < raw.Length; i++) raw[i] = f((double)i / Rate, i);
        // Cross-fade the tail into the head so loops have no click.
        for (int i = 0; i < fade; i++) { double k = (double)i / fade; raw[i] = raw[i] * k + raw[n + i] * (1 - k); }
        var data = new byte[n * 2];
        for (int i = 0; i < n; i++)
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(Math.Clamp(raw[i], -1, 1) * 32000));
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = n,
        };
    }
}

/// <summary>A crackling fire, heard from where it burns. Put it under the flames: it is silent while they are hidden.</summary>
/// <summary>The beat of a steam engine: a heavy puff, a lighter one, and the clatter of the rods.</summary>
public partial class EngineSound : AudioStreamPlayer3D
{
    static AudioStreamWav? _beat;

    static AudioStreamWav Beat()
    {
        var rng = new Random(23);
        double low = 0, hiss = 0;
        return Sounds.Make(1.2, (t, _) =>
        {
            double noise = rng.NextDouble() * 2 - 1, p = t % 0.6, heavy = t < 0.6 ? 1 : 0.7;
            low += (noise - low) * (0.05 + 0.22 * Math.Exp(-p * 16));
            hiss += (noise - hiss) * 0.5;
            double clack = Math.Sin(p * Math.Tau * 520) * Math.Exp(-Math.Abs(p - 0.31) * 70) * 0.10;
            return Math.Tanh(low * 3.2 * Math.Exp(-p * 7) * heavy + Math.Sin(p * Math.Tau * (64 - 40 * p)) * Math.Exp(-p * 13) * 0.55 * heavy) * 0.8 + hiss * 0.05 * Math.Exp(-p * 9) + clack;
        }, loop: true);
    }

    public override void _Ready() => (Stream, UnitSize, MaxDistance) = (_beat ??= Beat(), 3.5f, 60);

    /// <summary>0: silent. 1: full speed.</summary>
    public void Run(float pace)
    {
        if (!IsInsideTree()) return;
        if (pace < 0.03f) { if (Playing) Stop(); return; }
        (PitchScale, VolumeDb) = (Mathf.Max(0.35f, pace * 1.15f), -13 + 5 * pace);
        if (!Playing) Play();
    }
}

/// <summary>Smoke that stays behind where the raft has passed.</summary>
public partial class ChimneySmoke : GpuParticles3D
{
    static ParticleProcessMaterial? _rise;
    static QuadMesh? _puff;

    public override void _Ready()
    {
        _rise ??= new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.03f, Direction = Vector3.Up, Spread = 9, InitialVelocityMin = 1.1f, InitialVelocityMax = 1.7f,
            InheritVelocityRatio = 0.6f, // the air around the raft is dragged along
            Gravity = new Vector3(0, 0.12f, 0), DampingMin = 0.25f, DampingMax = 0.4f, ScaleMin = 0.8f, ScaleMax = 1.25f, AngleMin = 0, AngleMax = 360,
            ScaleCurve = new CurveTexture { Curve = Growing() },
            ColorRamp = new GradientTexture1D { Gradient = new Gradient { Offsets = [0, 0.08f, 0.45f, 1], Colors = [new Color(0.16f, 0.15f, 0.14f, 0), new Color(0.20f, 0.19f, 0.18f, 0.9f), new Color(0.42f, 0.41f, 0.40f, 0.42f), new Color(0.66f, 0.66f, 0.66f, 0)] } },
        };
        _puff ??= new QuadMesh
        {
            Size = Vector2.One * 1.25f,
            Material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true,
                AlbedoTexture = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0), Width = 64, Height = 64, Gradient = new Gradient { Offsets = [0, 0.45f, 1], Colors = [Colors.White, new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0)] } },
            },
        };
        (Amount, Lifetime, ProcessMaterial, DrawPass1, CastShadow) = (90, 3.4, _rise, _puff, ShadowCastingSetting.Off);
        VisibilityAabb = new Aabb(new Vector3(-16, -2, -16), new Vector3(32, 14, 32));
    }

    static Curve Growing() { var c = new Curve(); c.AddPoint(new Vector2(0, 0.20f)); c.AddPoint(new Vector2(1, 1)); return c; }
}

public partial class FireSound : AudioStreamPlayer3D
{
    static AudioStreamWav? _crackle;

    static AudioStreamWav Crackle()
    {
        var rng = new Random(11);
        double low = 0, pop = 0, tone = 0, last = 0;
        return Sounds.Make(9, (t, _) =>
        {
            double noise = rng.NextDouble() * 2 - 1;
            low += (noise - low) * 0.035;
            // Snaps of resin: rare, short, each with its own strength.
            if (rng.NextDouble() < 11.0 / 22050) (pop, tone) = (0.25 + 0.75 * Math.Pow(rng.NextDouble(), 3), 0.25 + rng.NextDouble() * 0.6);
            pop *= 0.9945;
            last += (noise - last) * tone;
            return low * 1.5 * (0.8 + 0.2 * Math.Sin(t * Math.Tau / 3)) + last * pop * 0.8;
        }, loop: true);
    }

    public override void _Ready() => (Stream, UnitSize, MaxDistance, VolumeDb) = (_crackle ??= Crackle(), 2.2f, 28, -6);

    public override void _Process(double delta)
    {
        bool seen = IsVisibleInTree();
        if (seen != Playing) Playing = seen;
    }
}
