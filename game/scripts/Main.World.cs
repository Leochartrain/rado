using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Sky, sea, weather and the world under the surface.</summary>
public partial class Main
{
    float _stir;
    readonly Lightning _lightning = new();
    MeshInstance3D _sea = null!;
    ShaderMaterial _seaMat = null!, _sky = null!;
    SeabedView _seabed = null!;
    DirectionalLight3D _sun = null!;
    Godot.Environment _env = null!;
    GpuParticles3D _chips = null!, _rain = null!, _motes = null!;
    Vector2 _drift, _cloudShift = new(0.13f, 0.4f);
    float _skyIn;

    /// <summary>Same as sea_color in shaders/water.gdshaderinc, for the engine fog.</summary>
    static Color SeaColor(Color glow, float depth) => new(glow.R * 0.05f * Mathf.Exp(-0.150f * depth), glow.G * 0.46f * Mathf.Exp(-0.056f * depth), glow.B * 0.56f * Mathf.Exp(-0.036f * depth));
    bool _wasUnder;

    void BuildSky()
    {
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        _sky.SetShaderParameter("noise", Mats.Noise);
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky, RadianceSize = Sky.RadianceSizeEnum.Size128, ProcessMode = Sky.ProcessModeEnum.Incremental },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            GlowEnabled = true, GlowIntensity = 0.35f, GlowBloom = 0.03f,
            FogEnabled = true,
        };
        AddChild(new WorldEnvironment { Environment = _env });
        AddChild(_sun = new DirectionalLight3D
        {
            ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 45, LightAngularDistance = 0.5f, ShadowBias = 0.06f, ShadowNormalBias = 3.5f,
        });
    }

    void BuildSea()
    {
        // One grid, dense near the player (half a metre) and stretching to the horizon.
        const int n = 200;
        const float reach = 3200, inner = 50;
        static float Warp(float u) => inner * u + (reach - inner) * MathF.Pow(u, 5);
        var verts = new Vector3[(n + 1) * (n + 1)];
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
                verts[j * (n + 1) + i] = new Vector3(Warp(2f * i / n - 1), 0, Warp(2f * j / n - 1));
        var idx = new int[n * n * 6];
        int k = 0;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                (idx[k], idx[k + 1], idx[k + 2], idx[k + 3], idx[k + 4], idx[k + 5]) = (a, b, c, b, d, c);
                k += 6;
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = Enumerable.Repeat(Vector3.Up, verts.Length).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        _seaMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ocean.gdshader") };
        var waves = new Vector4[Rado.Sim.Sea.Waves.MaxWaves];
        for (int i = 0; i < _world.Waves.List.Count; i++)
        {
            var w = _world.Waves.List[i];
            waves[i] = new Vector4(w.DirX, w.DirZ, w.Steepness, w.Wavelength);
        }
        _seaMat.SetShaderParameter("waves", waves);
        _seaMat.SetShaderParameter("omega", _world.Waves.List.Select(w => w.Omega).Concat(new float[8]).Take(8).ToArray());
        _seaMat.SetShaderParameter("wave_count", _world.Waves.List.Count);
        _seaMat.SetShaderParameter("foam_noise", Mats.Noise);
        _seaMat.SetShaderParameter("detail_normal", new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, AsNormalMap = true, BumpStrength = 6, GenerateMipmaps = true,
            Noise = new FastNoiseLite { Frequency = 0.018f, FractalOctaves = 4, Seed = 3 },
        });
        // Drawn before the other transparent things: glass and rain go over it.
        _seaMat.RenderPriority = -100;
        _sea = new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = _seaMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-reach, -20, -reach), new Vector3(2 * reach, 40, 2 * reach)),
        };
        AddChild(_sea);
    }

    void BuildParticles()
    {
        static StandardMaterial3D Flat(Color c, BaseMaterial3D.BillboardModeEnum mode) => new()
        {
            AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = mode,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        AddChild(_rain = new GpuParticles3D
        {
            Amount = 1800, Lifetime = 0.9, Emitting = false, LocalCoords = false, VisibilityAabb = new Aabb(new Vector3(-14, -14, -14), Vector3.One * 28),
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(11, 1, 11),
                Direction = new Vector3(0.12f, -1, 0.05f), Spread = 1.5f, InitialVelocityMin = 13, InitialVelocityMax = 16, Gravity = Vector3.Zero,
            },
            DrawPass1 = new QuadMesh { Size = new Vector2(0.007f, 0.42f), Material = Flat(new Color(0.75f, 0.83f, 0.88f, 0.28f), BaseMaterial3D.BillboardModeEnum.FixedY) },
        });
        // Splinters under the blows, drawn again for each of them.
        AddChild(_chips = new GpuParticles3D
        {
            Amount = 16, Lifetime = 0.6, OneShot = true, Explosiveness = 1, Emitting = false, LocalCoords = false, VisibilityAabb = new Aabb(new Vector3(-2, -2, -2), Vector3.One * 4),
            ProcessMaterial = new ParticleProcessMaterial { Direction = Vector3.Up, Spread = 62, InitialVelocityMin = 1.0f, InitialVelocityMax = 2.6f, Gravity = new Vector3(0, -6, 0), DampingMin = 1, DampingMax = 2, ScaleMin = 0.4f, ScaleMax = 1.3f, AngleMin = 0, AngleMax = 360, ParticleFlagRotateY = true },
            DrawPass1 = new BoxMesh { Size = new Vector3(0.022f, 0.016f, 0.028f), Material = new StandardMaterial3D { Roughness = 0.9f } },
        });
        // Specks in suspension: without them, nothing tells a diver that they move.
        AddChild(_motes = new GpuParticles3D
        {
            Amount = 260, Lifetime = 7, Preprocess = 7, Emitting = false, LocalCoords = false, VisibilityAabb = new Aabb(new Vector3(-9, -9, -9), Vector3.One * 18),
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = Vector3.One * 7,
                Direction = Vector3.Up, Spread = 180, InitialVelocityMin = 0.02f, InitialVelocityMax = 0.10f, Gravity = Vector3.Zero, ScaleMin = 0.4f, ScaleMax = 1.2f,
            },
            DrawPass1 = new QuadMesh { Size = Vector2.One * 0.012f, Material = Flat(new Color(0.75f, 0.92f, 0.90f, 0.45f), BaseMaterial3D.BillboardModeEnum.Particles) },
        });
    }

    /// <summary>Clouds of blood in the water: where, born when, how large. They go with the current.</summary>
    readonly List<(Vector2 at, double born, float size)> _stains = [];
    double _bled;

    /// <summary>Where the shark is struck, and behind it once it is badly hurt.</summary>
    void Bleed(bool struck)
    {
        var (shark, now) = (_world.Shark, _world.Time);
        var at = new Vector2(shark.Position.X, shark.Position.Z) - _drift;
        if (struck) _stains.Add((at, now, 1.7f * shark.Traits.Size));
        else if (shark.Wounded && now - _bled > 0.9 && shark.Position.Y > -2.5f) { _bled = now; _stains.Add((at, now, 0.8f)); }
        _stains.RemoveAll(s => now - s.born is > 11 or < 0);
        while (_stains.Count > 8) _stains.RemoveAt(0);
        _seaMat.SetShaderParameter("bloody", _stains.Count > 0);
        if (_stains.Count == 0) return;
        _seaMat.SetShaderParameter("blood", _stains.Select(s =>
        {
            float age = (float)(now - s.born);
            var p = s.at + _drift;
            return new Vector4(p.X, p.Y, s.size * (0.35f + 0.65f * Mathf.Sqrt(age / 11)), 0.85f * Mathf.SmoothStep(0, 0.4f, age) * (1 - Mathf.SmoothStep(3, 11, age)));
        }).Concat(new Vector4[8 - _stains.Count]).ToArray());
    }

    readonly Image _maskImage = Image.CreateEmpty(64, 64, false, Image.Format.R8);
    ImageTexture? _mask;
    int _maskOf;
    /// <summary>Tells the sea where the deck is. Drawn again only when the raft changes.</summary>
    void MaskRaft()
    {
        int sum = 17;
        foreach (var (s, tile) in _world.Raft.Tiles) sum = unchecked(sum + (s.Q * 7919 + s.R * 104729 + 31) * (tile.Net ? 3 : 1));
        if (_mask != null && sum == _maskOf) return;
        _maskOf = sum;
        _maskImage.Fill(Colors.Black);
        foreach (var (s, tile) in _world.Raft.Tiles) if (!tile.Net && Math.Abs(s.Q) < 32 && Math.Abs(s.R) < 32) _maskImage.SetPixel(s.Q + 32, s.R + 32, Colors.White);
        if (_mask == null) _seaMat.SetShaderParameter("raft_mask", _mask = ImageTexture.CreateFromImage(_maskImage));
        else _mask.Update(_maskImage);
    }

    void UpdateWeather(float dt)
    {
        var look = _world.Weather.Look;
        var cam = _cam.GlobalPosition;
        float water = _world.Waves.HeightAt(cam.X, cam.Z, _world.WaveTime);
        float depth = water - cam.Y;
        bool under = depth > 0;

        // --- Sun, moon and sky
        float h = _world.Hour;
        float elev = Mathf.Sin((h - 6f) / 14f * Mathf.Pi) * (h is > 6 and < 20 ? 1 : 0);
        float day = Mathf.SmoothStep(0.0f, 0.35f, elev);
        float gold = Mathf.SmoothStep(0.0f, 0.12f, elev) * (1 - Mathf.SmoothStep(0.15f, 0.5f, elev));
        float grey = Mathf.SmoothStep(0.58f, 1.0f, look.Cloud);
        bool night = elev <= 0.001f;
        float az = Mathf.Lerp(-100, 100, Mathf.Clamp((h - 6f) / 14f, 0, 1));
        _sun.RotationDegrees = night ? new Vector3(-48, 40, 0) : new Vector3(-Mathf.Max(2.5f, elev * 62), az, 0);
        _sun.LightColor = night ? new Color(0.55f, 0.68f, 0.9f) : new Color(1f, 0.55f, 0.28f).Lerp(new Color(1f, 0.95f, 0.86f), day);
        float energy = (night ? 0.42f : Mathf.Lerp(0.5f, 1.35f, day)) * Mathf.Lerp(1, 0.25f, grey);
        // Red goes first, then green: the same loss as sea_light in water.gdshaderinc.
        float down = Mathf.Max(depth, 0);
        _sun.LightEnergy = energy;
        if (under) { var s = _sun.LightColor.SrgbToLinear(); _sun.LightColor = new Color(s.R * Mathf.Exp(-0.100f * down), s.G * Mathf.Exp(-0.042f * down), s.B * Mathf.Exp(-0.026f * down)).LinearToSrgb(); }

        Color Mix(Color n, Color g, Color d)
        {
            var c = n.Lerp(g, Mathf.Clamp(gold + day, 0, 1)).Lerp(d, day);
            float l = c.Luminance;
            return c.Lerp(new Color(l * 0.86f, l * 0.90f, l * 0.94f), grey * 0.8f);
        }
        var hor = Mix(new(0.06f, 0.10f, 0.15f), new(0.86f, 0.47f, 0.26f), new(0.62f, 0.75f, 0.80f));
        // Each change makes the engine refresh the reflections: a few times per second is plenty.
        if ((_skyIn -= dt) <= 0)
        {
            _skyIn = 0.25f;
            _sky.SetShaderParameter("top_color", Mix(new(0.022f, 0.040f, 0.085f), new(0.10f, 0.20f, 0.33f), new(0.10f, 0.32f, 0.55f)));
            _sky.SetShaderParameter("horizon_color", hor);
            _sky.SetShaderParameter("cloud_light", Mix(new(0.06f, 0.08f, 0.12f), new(0.98f, 0.62f, 0.42f), new(0.93f, 0.93f, 0.90f)) * Mathf.Lerp(1, 0.55f, grey));
            _sky.SetShaderParameter("cloud_dark", Mix(new(0.015f, 0.025f, 0.045f), new(0.36f, 0.24f, 0.32f), new(0.50f, 0.58f, 0.64f)) * Mathf.Lerp(1, 0.55f, grey));
            _sky.SetShaderParameter("night", 1 - Mathf.SmoothStep(0.0f, 0.15f, elev));
            _sky.SetShaderParameter("cover", look.Cloud);
            _sky.SetShaderParameter("shift", _cloudShift);
        }
        _raft.SetNight(Mathf.Max(1 - Mathf.SmoothStep(0.0f, 0.25f, elev), grey * 0.5f));

        // Lightning brightens the sky as a whole: cheaper than drawing it again.
        if (_lightning.GetParent() == null) AddChild(_lightning);
        if (_args.ContainsKey("strike") && _elapsed > ArgF("strike", 5)) { _args.Remove("strike"); _lightning.Hold = true; _lightning.Strike(cam, Mathf.Atan2(-_cam.GlobalBasis.Z.Z, -_cam.GlobalBasis.Z.X) + 0.2f); }
        _lightning.Step(_paused ? 0 : dt, _world.Weather.Now == Sim.WeatherKind.Storm ? look.Rain : 0, _settings.Flashes, cam, _sounds);
        float flash = _lightning.Flash;
        _env.BackgroundEnergyMultiplier = 1 + flash * (night ? 5f : 1.1f);

        // --- Light available in the water, then fog: sea haze above, blue water below
        var tint = new Color(0.05f, 0.075f, 0.11f).Lerp(new Color(0.55f, 0.42f, 0.36f), Mathf.Clamp(gold + day, 0, 1)).Lerp(new Color(0.95f, 1f, 1f), day) * Mathf.Lerp(1, 0.5f, grey);
        tint += new Color(0.30f, 0.38f, 0.50f) * flash;
        var glow = tint;
        if (under)
        {
            _env.FogLightColor = SeaColor(glow, down).LinearToSrgb();
            _env.FogLightEnergy = 1;
            _env.FogDensity = 0.030f;
            _env.FogSkyAffect = 0;
            _env.FogAerialPerspective = 0;
        }
        else
        {
            _env.FogLightColor = hor;
            _env.FogLightEnergy = (night ? 0.5f : 0.9f) * Mathf.Lerp(1, 0.6f, grey);
            _env.FogDensity = 0.0011f + look.Fog * look.Fog * 0.030f + look.Rain * 0.003f;
            _env.FogSkyAffect = Mathf.Clamp(0.12f + look.Fog * 0.85f, 0, 1);
            _env.FogAerialPerspective = 0.7f * (1 - look.Fog);
        }
        var haze = _env.FogLightColor.SrgbToLinear() * _env.FogLightEnergy;
        RenderingServer.GlobalShaderParameterSet("sea_under", under ? 1f : 0f);
        RenderingServer.GlobalShaderParameterSet("sea_cam_depth", down);
        RenderingServer.GlobalShaderParameterSet("sea_glow", new Vector3(glow.R, glow.G, glow.B));
        RenderingServer.GlobalShaderParameterSet("sea_haze", new Vector4(haze.R, haze.G, haze.B, under ? 0 : _env.FogDensity));
        if (under != _wasUnder) { _wasUnder = under; _skyIn = 0; _motes.Restart(); }
        // The brass lamp lights itself where the day no longer reaches.
        float dark = under && _world.HasTool(Recipe.DiveLamp) ? Mathf.Max(Mathf.SmoothStep(9f, 20f, depth), 1 - day) : 0;
        _lamp.LightEnergy = Mathf.MoveToward(_lamp.LightEnergy, dark * 7, dt * 8);
        _lamp.Visible = _lamp.LightEnergy > 0.01f;
        _motes.Emitting = under;
        _motes.GlobalPosition = cam;
        _motes.Visible = under;
        _rain.Emitting = look.Rain > 0.05f && !under;
        _rain.AmountRatio = Mathf.Clamp(look.Rain, 0.05f, 1);
        _rain.GlobalPosition = cam + Vector3.Up * 8;
        // Drops only shine with the light there is.
        if (((QuadMesh)_rain.DrawPass1).Material is StandardMaterial3D drops) drops.AlbedoColor = drops.AlbedoColor with { A = Mathf.Lerp(0.07f, 0.42f, day) + flash * 0.4f };
        _sounds.Ambience(_settings.Volume, _settings.SeaVolume, _world.Waves.Amplitude, look.Rain, under);

        // --- Sea surface
        const float snap = 2 * 58f / 256;
        _sea.GlobalPosition = new Vector3(Mathf.Snapped(cam.X, snap), 0, Mathf.Snapped(cam.Z, snap));
        var c2 = _world.Wind.Current;
        if (!_paused)
        {
            _drift += new Vector2(c2.X, c2.Y) * dt;
            _cloudShift += new Vector2(0.00021f, 0.00008f) * dt * (0.6f + look.Wind * 2);
        }
        double wt = _world.Time;
        var sun = _sun.LightColor.SrgbToLinear() * _sun.LightEnergy;
        _seaMat.SetShaderParameter("sun_dir", _sun.GlobalBasis.Z);
        _seaMat.SetShaderParameter("sun_light", new Vector3(sun.R, sun.G, sun.B));
        _seaMat.SetShaderParameter("water_light", new Vector3(glow.R, glow.G, glow.B) * (under ? Mathf.Exp(-down * 0.045f) : 1));
        _seaMat.SetShaderParameter("amplitude", _world.Waves.Amplitude);
        _seaMat.SetShaderParameter("sim_time", _world.WaveTime);
        _seaMat.SetShaderParameter("drift", _drift);
        _seaMat.SetShaderParameter("scroll_a", new Vector2((float)(wt * 0.021 % 10), 0));
        _seaMat.SetShaderParameter("scroll_b", new Vector2((float)(wt * 0.012 % 1), (float)(wt * 0.008 % 1)));
        MaskRaft();
        _seaMat.SetShaderParameter("raft_transform", new Projection(_raft.GlobalTransform));
        _seaMat.SetShaderParameter("raft_inverse", new Projection(_raft.GlobalTransform.AffineInverse()));
        _seaMat.SetShaderParameter("raft_radius", _world.Raft.Radius);
        var through = _world.Raft.Velocity - c2;
        // Night plankton lights up where the water is stirred: the wake, and whoever swims.
        _seaMat.SetShaderParameter("plankton", Mathf.SmoothStep(0.25f, 0.0f, day));
        var swimmer = _world.Player;
        _stir = Mathf.MoveToward(_stir, swimmer.Swimming ? Mathf.Clamp(0.25f + swimmer.Velocity.Length() * 0.5f, 0, 1) : 0, dt * 0.8f);
        _seaMat.SetShaderParameter("stir", new Vector4(swimmer.Head.X, swimmer.Head.Y, swimmer.Head.Z, _stir));
        _seaMat.SetShaderParameter("raft_speed", new Vector2(through.X, through.Y));
        var isle = _world.Island.Centre;
        _seaMat.SetShaderParameter("island", new Vector3(isle.X, isle.Y, 96));
        _island.Sync(_world, cam, (float)(wt % 3600));
        _seabed.Sync(_world, cam, (float)(wt % 3600));
        _reef.Sync(_world.Reef, cam);
        _wrecks.Sync(_world, cam, (float)(wt % 3600));
        _shoals.Sync(_world, cam, _paused ? 0 : dt);
    }
}
