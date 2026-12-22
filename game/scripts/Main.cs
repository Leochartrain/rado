using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;
using N = System.Numerics;

namespace Rado.Client;

/// <summary>
/// PMV client: owns the sim, sends intents, draws the state. No game rule lives here.
/// User args (after --): --seed=N --hour=H --capture=file.png --at=SECONDS --yaw=DEG --pitch=DEG
/// --give --demo (bot plays the hook) --menu=craft|build --bench=SECONDS --selftest (real clicks and keys)
/// </summary>
public partial class Main : Node3D
{
    const float EyeHeight = 1.62f, WalkSpeed = 2.4f, MouseSpeed = 0.0022f;

    World _world = null!;
    readonly Dictionary<string, string> _args = [];
    RaftView _raft = null!;
    DebrisView _debris = null!;
    Hud _hud = null!;
    Sounds _sounds = null!;
    Node3D _body = null!, _held = null!;
    Camera3D _cam = null!;
    HookModel _hookWorld = null!;
    RopeView _rope = null!;
    MeshInstance3D _sea = null!, _ghost = null!;
    ShaderMaterial _seaMat = null!;
    StandardMaterial3D _ghostMat = null!;
    DirectionalLight3D _sun = null!;
    ShaderMaterial _sky = null!;
    ArmModel _heldArm = null!, _ropeRight = null!, _ropeLeft = null!;
    PauseMenu _menu = null!;
    readonly Settings _settings = Settings.Load();
    SaveStore? _store;
    Vector2 _drift, _cloudShift = new(0.13f, 0.4f);
    double _saveIn = 60;
    float _pull;
    bool _paused, _reeling;
    Godot.Environment _env = null!;

    Vector3 _pos = new(0.5f, 0, -0.35f); // raft-local feet position (ADR 0004)
    float _vy, _yaw, _pitch, _charge, _kick, _step;
    bool _charging, _build, _waitRelease;
    Hex? _aimTile, _aimSlot;
    double _elapsed;
    readonly List<double> _frames = [];

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            var kv = a.TrimPrefix("--").Split('=', 2);
            _args[kv[0]] = kv.Length > 1 ? kv[1] : "1";
        }
        // A test run that breaks must still end.
        if (Automated || _args.ContainsKey("selftest"))
            GetTree().CreateTimer(75).Timeout += () => { GD.PrintErr("TIMEOUT"); GetTree().Quit(3); };
        int seed = _args.TryGetValue("seed", out var s) ? int.Parse(s) : (int)(Time.GetUnixTimeFromSystem() % 100000);
        // Test runs never touch the player's save.
        if (_args.TryGetValue("save", out var file)) _store = new SaveStore(file);
        else if (!Automated && !_args.ContainsKey("selftest") && !_args.ContainsKey("demo")) _store = new SaveStore("user://saves/partie.json");
        if (_args.ContainsKey("selftest")) _store?.Archive(); // its own file, never the player's
        var loaded = _store?.Read();
        _world = loaded ?? new World(seed, ArgF("hour", 8f));
        _yaw = Mathf.DegToRad(ArgF("yaw", 60));
        _pitch = Mathf.DegToRad(ArgF("pitch", -8));
        if (_args.ContainsKey("give"))
        {
            foreach (var i in Enum.GetValues<Item>()) _world.Inventory.Add(i, 40);
            _world.Craft(Recipe.SolarStill, new Hex(1, -1));
            _world.Craft(Recipe.Net, new Hex(0, -1));
            _world.Build(new Hex(-1, 0));
            _world.Build(new Hex(-1, 1));
        }

        BuildSky();
        BuildSea();
        AddChild(_raft = new RaftView());
        AddChild(_debris = new DebrisView());
        AddChild(_hookWorld = new HookModel { Visible = false });
        AddChild(_rope = new RopeView());
        AddChild(_sounds = new Sounds());
        AddChild(_hud = new Hud());
        AddChild(_menu = new PauseMenu(_settings));
        _menu.Resumed += () => Pause(false);
        _menu.Quit += Leave;
        _menu.NewGame += () => { _store?.Archive(); _store = null; _settings.Save(); GetTree().ReloadCurrentScene(); };
        GetTree().AutoAcceptQuit = false;
        if (loaded != null) { _hud.Say(T("save.loaded")); _hud.ToggleHelp(); }
        if (_store is { FoundBroken: true }) _hud.Say(T("save.broken"), 10);

        _raft.AddChild(_body = new Node3D());
        _body.AddChild(_cam = new Camera3D { Position = new Vector3(0, EyeHeight, 0), Fov = 75, Near = 0.05f, Far = 4000 });
        _cam.AddChild(_held = new Node3D { Position = new Vector3(0.30f, -0.27f, -0.55f), RotationDegrees = new Vector3(-20, 0, 12) });
        _held.AddChild(new HookModel { Scale = Vector3.One * 0.62f });
        _held.AddChild(_heldArm = new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f)) { Position = new Vector3(0, -0.055f, 0) });
        _cam.AddChild(_ropeRight = new ArmModel(1, new Vector3(0.30f, -0.88f, -0.38f), 0.0075f));
        _cam.AddChild(_ropeLeft = new ArmModel(-1, new Vector3(0.40f, -0.85f, -0.40f), 0.0075f));
        _cam.MakeCurrent();

        _ghostMat = Mats.Std(new Color(0.95f, 0.65f, 0.2f), 0.8f, 0, 0.45f);
        _ghost = Mats.Part(_raft, Mats.Cyl(Hex.Size * 0.98f, 0.1f, 6), _ghostMat);
        _ghost.Visible = false;

        if (_args.GetValueOrDefault("menu") == "craft") _hud.CraftOpen = true;
        if (_args.GetValueOrDefault("menu") == "build") _build = true;
        if (_args.GetValueOrDefault("menu") == "pause") _menu.Open(true);
        if (!Automated && !_args.ContainsKey("selftest")) Input.MouseMode = Input.MouseModeEnum.Captured;
        if (_args.ContainsKey("bench")) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
    }

    /// <summary>Game has the mouse. The self-test plays without grabbing it.</summary>
    bool Playing => !_paused && (Input.MouseMode == Input.MouseModeEnum.Captured || _args.ContainsKey("selftest"));
    bool Automated => _args.ContainsKey("capture") || _args.ContainsKey("bench");
    float ArgF(string k, float d) => _args.TryGetValue(k, out var v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : d;

    // --- Scene ------------------------------------------------------------------------------------

    void BuildSky()
    {
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        _sky.SetShaderParameter("noise", Mats.Noise);
        _sky.SetShaderParameter("cover", 0.5f);
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky, RadianceSize = Sky.RadianceSizeEnum.Size128, ProcessMode = Sky.ProcessModeEnum.Incremental },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            GlowEnabled = true, GlowIntensity = 0.35f, GlowBloom = 0.03f,
            FogEnabled = true, FogDensity = 0.0011f, FogSkyAffect = 0.12f, FogAerialPerspective = 0.7f,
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
        // One grid, dense near the player (0.45 m) and stretching to the horizon.
        const int n = 256;
        const float reach = 3200, inner = 58;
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
        _seaMat.SetShaderParameter("amplitude", _world.Waves.Amplitude);
        _seaMat.SetShaderParameter("foam_noise", Mats.Noise);
        _seaMat.SetShaderParameter("detail_normal", new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, AsNormalMap = true, BumpStrength = 6, GenerateMipmaps = true,
            Noise = new FastNoiseLite { Frequency = 0.018f, FractalOctaves = 4, Seed = 3 },
        });
        _sea = new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = _seaMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(new Vector3(-reach, -20, -reach), new Vector3(2 * reach, 40, 2 * reach)),
        };
        AddChild(_sea);
    }

    void UpdateSky()
    {
        float h = _world.Hour;
        float elev = Mathf.Sin((h - 6f) / 14f * Mathf.Pi) * (h is > 6 and < 20 ? 1 : 0);
        float day = Mathf.SmoothStep(0.0f, 0.35f, elev);
        float gold = Mathf.SmoothStep(0.0f, 0.12f, elev) * (1 - Mathf.SmoothStep(0.15f, 0.5f, elev));
        bool night = elev <= 0.001f;

        float az = Mathf.Lerp(-100, 100, Mathf.Clamp((h - 6f) / 14f, 0, 1));
        _sun.RotationDegrees = night ? new Vector3(-48, 40, 0) : new Vector3(-Mathf.Max(2.5f, elev * 62), az, 0);
        _sun.LightColor = night ? new Color(0.55f, 0.68f, 0.9f) : new Color(1f, 0.55f, 0.28f).Lerp(new Color(1f, 0.95f, 0.86f), day);
        _sun.LightEnergy = night ? 0.42f : Mathf.Lerp(0.5f, 1.35f, day);

        Color Mix(Color n, Color g, Color d) => n.Lerp(g, Mathf.Clamp(gold + day, 0, 1)).Lerp(d, day);
        var top = Mix(new(0.022f, 0.040f, 0.085f), new(0.10f, 0.20f, 0.33f), new(0.12f, 0.30f, 0.47f));
        var hor = Mix(new(0.06f, 0.10f, 0.15f), new(0.86f, 0.47f, 0.26f), new(0.62f, 0.72f, 0.74f));
        _sky.SetShaderParameter("top_color", top);
        _sky.SetShaderParameter("horizon_color", hor);
        _sky.SetShaderParameter("cloud_light", Mix(new(0.06f, 0.08f, 0.12f), new(0.98f, 0.62f, 0.42f), new(0.93f, 0.93f, 0.90f)));
        _sky.SetShaderParameter("cloud_dark", Mix(new(0.015f, 0.025f, 0.045f), new(0.36f, 0.24f, 0.32f), new(0.50f, 0.58f, 0.64f)));
        _sky.SetShaderParameter("night", 1 - Mathf.SmoothStep(0.0f, 0.15f, elev));
        _sky.SetShaderParameter("shift", _cloudShift);
        var light = _sun.LightColor.SrgbToLinear() * _sun.LightEnergy;
        _seaMat.SetShaderParameter("sun_dir", _sun.GlobalBasis.Z);
        _seaMat.SetShaderParameter("sun_light", new Vector3(light.R, light.G, light.B));
        _env.FogLightColor = hor;
        _env.FogLightEnergy = night ? 0.5f : 0.9f;
        _raft.SetNight(1 - Mathf.SmoothStep(0.0f, 0.25f, elev));
    }

    // --- Input ------------------------------------------------------------------------------------

    // _Input rather than _UnhandledInput: HUD controls must never swallow a click.
    public override void _Input(InputEvent e)
    {
        if (Automated) return;
        bool captured = Playing;
        if (e is InputEventMouseMotion m && captured)
        {
            _yaw -= m.Relative.X * MouseSpeed * _settings.Mouse;
            _pitch = Mathf.Clamp(_pitch - m.Relative.Y * MouseSpeed * _settings.Mouse, -1.45f, 1.45f);
        }
        else if (e is InputEventMouseButton { Pressed: true } mb && !_paused)
        {
            if (!captured) { Input.MouseMode = Input.MouseModeEnum.Captured; _waitRelease = true; }
            else if (mb.ButtonIndex == MouseButton.Right) _world.RecallHook();
            else if (mb.ButtonIndex == MouseButton.Left && _build)
            {
                if (_aimSlot is { } slot) _world.Build(slot);
                _waitRelease = true;
            }
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } key) OnKey(key.PhysicalKeycode);
    }

    void Pause(bool on)
    {
        if (on == _paused) return;
        _paused = on;
        _menu.Open(on);
        _waitRelease = true;
        if (on) SaveNow(); else _settings.Save();
        if (!_args.ContainsKey("selftest")) Input.MouseMode = on ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
    }

    void SaveNow()
    {
        _saveIn = 60;
        if (_store != null && !_store.Write(_world)) _hud.Say(T("save.failed"), 8);
    }

    void Leave()
    {
        SaveNow();
        _settings.Save();
        GetTree().Quit();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Leave();
        else if (what == NotificationApplicationFocusOut && _menu != null && Input.MouseMode == Input.MouseModeEnum.Captured) Pause(true);
    }

    void OnKey(Key k)
    {
        if (k == Key.Escape) { Pause(!_paused); return; }
        if (_paused) return;
        int digit = k switch { Key.Key1 or Key.Kp1 => 1, Key.Key2 or Key.Kp2 => 2, Key.Key3 or Key.Kp3 => 3, _ => 0 };
        if (digit > 0)
        {
            if (_hud.CraftOpen) _world.Craft(Hud.Menu[digit - 1], _aimTile);
            else if (digit == 1) _world.Drink();
            else if (digit == 2) _world.Eat();
            return;
        }
        switch (k)
        {
            case Key.B: _build = !_build; _hud.CraftOpen = false; break;
            case Key.C: _hud.CraftOpen = !_hud.CraftOpen; _build = false; break;
            case Key.H: _hud.ToggleHelp(); break;
            case Key.E: if (NearStill() is { } h) _world.CollectStill(h); break;
        }
    }

    Hex? NearStill()
    {
        foreach (var (h, t) in _world.Raft.Tiles)
            if (t.Station == Station.SolarStill && new Vector2(h.ToLocal().X, h.ToLocal().Y).DistanceTo(new Vector2(_pos.X, _pos.Z)) < 1.5f) return h;
        return null;
    }

    // --- Loop -------------------------------------------------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (_paused) { _sounds.Reel(false, 0); return; }
        if ((_saveIn -= delta) <= 0) SaveNow();
        Walk((float)delta);
        bool held = Input.IsMouseButtonPressed(MouseButton.Left) && Playing;
        if (_build || !Playing) { _charging = false; _charge = 0; }
        if (!held) _waitRelease = false;
        bool press = held && !_waitRelease && !_build;
        bool reel = false;
        if (_args.ContainsKey("demo")) reel = Bot();
        else if (_world.Hook.State == HookState.Idle)
        {
            if (press) { _charging = true; _charge = Mathf.Min(1, _charge + (float)delta / 1.1f); }
            else if (_charging) Throw(_charge);
        }
        else reel = press && _world.Hook.State != HookState.Flying;

        var fwd = -_cam.GlobalBasis.Z;
        _world.Step(new Intents(reel, new N.Vector2(fwd.X, fwd.Z)));
        // After a catch or a landing, the click must be released before it can charge a new throw.
        if (_world.Hook.State == HookState.Idle && reel) _waitRelease = true;
        while (_world.Events.TryDequeue(out var e)) OnEvent(e);

        _reeling = reel;
        _sounds.Reel(reel, _world.Hook.Strain / _world.Hook.StrainMax);
        _raft.Sync(_world.Raft);
        _debris.Sync(_world);
    }

    void Throw(float charge)
    {
        _charging = false;
        _charge = 0;
        if (_world.ThrowHook(_held.GlobalPosition.S(), (-_cam.GlobalBasis.Z).S(), charge)) { _sounds.Play("throw"); _kick = -1; }
    }

    /// <summary>Demo bot for captures and smoke tests: turns to the nearest debris, throws, reels with pauses.</summary>
    bool Bot()
    {
        if (_world.Hook.State == HookState.Idle && _elapsed > 1)
        {
            var o = _cam.GlobalPosition;
            var target = _world.Debris.Select(d => d.Position.G()).OrderBy(p => p.DistanceTo(o)).FirstOrDefault(p => p.DistanceTo(o) > 4);
            float dist = target.DistanceTo(o);
            var to = _raft.GlobalBasis.Inverse() * (target - o);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(-to.X, -to.Z), 0.08f);
            _pitch = Mathf.Lerp(_pitch, -0.03f, 0.08f);
            if (dist < 17 && Mathf.Abs(Mathf.AngleDifference(_yaw, Mathf.Atan2(-to.X, -to.Z))) < 0.03f) Throw((dist - 7) / 13f);
        }
        return _world.Hook.State is HookState.InWater or HookState.Hooked && _world.Hook.Strain < 0.8f * _world.Hook.StrainMax;
    }

    void Walk(float dt)
    {
        var wish = Vector2.Zero;
        if (Playing)
        {
            if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up)) wish.Y -= 1;
            if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down)) wish.Y += 1;
            if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left)) wish.X -= 1;
            if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right)) wish.X += 1;
            if (Input.IsPhysicalKeyPressed(Key.Space) && _pos.Y <= 0) _vy = 3.4f;
        }
        var move = wish.Normalized().Rotated(-_yaw) * WalkSpeed * dt;
        // The deck edge stops the feet; axes are tried separately so the player slides along it.
        if (OnDeck(_pos.X + move.X, _pos.Z)) _pos.X += move.X;
        if (OnDeck(_pos.X, _pos.Z + move.Y)) _pos.Z += move.Y;
        _vy -= 9.81f * dt;
        _pos.Y += _vy * dt;
        if (_pos.Y <= 0) { _pos.Y = 0; _vy = 0; }
        if (wish != Vector2.Zero && _pos.Y <= 0)
        {
            float before = _step;
            _step += dt * 1.9f;
            if ((int)before != (int)_step) _sounds.Play("wood", -26);
        }
    }

    bool OnDeck(float x, float z)
    {
        // Feet have a small radius: the point just ahead must still be on a tile.
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6;
            if (!_world.Raft.Tiles.ContainsKey(Hex.FromLocal(x + Mathf.Cos(a) * 0.12f, z + Mathf.Sin(a) * 0.12f))) return false;
        }
        return true;
    }

    void OnEvent(GameEvent e)
    {
        switch (e.Kind)
        {
            case GameEventKind.HookSplash: _sounds.Play("splash", -10); return;
            case GameEventKind.HookCaught: _sounds.Play("catch", -2); _kick = 1; break;
            case GameEventKind.HookReleased: _sounds.Play("snap", -2); _kick = -0.7f; break;
            case GameEventKind.Built or GameEventKind.Crafted or GameEventKind.CrateOpened: _sounds.Play("wood"); break;
            case GameEventKind.Drank or GameEventKind.Ate: _sounds.Play("drink"); break;
            case GameEventKind.Fainted: _hud.Blackout(); break;
            case GameEventKind.Collected or GameEventKind.NetCaught or GameEventKind.StillReady: _sounds.Play("gain", -10); break;
        }
        _hud.Say(e.Item is { } item ? T("ev." + e.Kind, e.Count, T("item." + item)) : T("ev." + e.Kind));
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        float dt = (float)delta;

        // The body keeps itself mostly upright: only part of the raft tilt reaches the camera.
        var tilt = _raft.Quaternion;
        var yawOnly = new Quaternion(Vector3.Up, _raft.Basis.GetEuler().Y);
        var upright = tilt.Inverse() * yawOnly.Slerp(tilt, _settings.Roll);
        _body.Transform = new Transform3D(new Basis(upright) * new Basis(Vector3.Up, _yaw), _pos);
        _kick = Mathf.MoveToward(_kick, 0, dt * 4);
        float strain = _world.Hook.Strain / _world.Hook.StrainMax;
        float tremble = strain > 0.6f ? (strain - 0.6f) * 0.012f : 0;
        float bob = Mathf.Sin(_step * Mathf.Tau) * 0.018f;
        _cam.Position = new Vector3(0, EyeHeight + bob, 0);
        _cam.Rotation = new Vector3(_pitch - _kick * 0.035f + GD.Randf() * tremble, GD.Randf() * tremble, 0);

        AudioServer.SetBusVolumeDb(0, Mathf.LinearToDb(Mathf.Max(_settings.Volume, 0.0001f)));
        DrawHook(strain, dt);
        Aim();
        UpdateSky();

        var cam = _cam.GlobalPosition;
        const float snap = 2 * 58f / 256;
        _sea.GlobalPosition = new Vector3(Mathf.Snapped(cam.X, snap), 0, Mathf.Snapped(cam.Z, snap));
        var c = _world.Current.VelocityAt(cam.X, cam.Z);
        if (!_paused)
        {
            _drift += new Vector2(c.X, c.Y) * dt;
            _cloudShift += new Vector2(0.00021f, 0.00008f) * dt;
        }
        double wt = _world.Time;
        _seaMat.SetShaderParameter("sim_time", _world.WaveTime);
        _seaMat.SetShaderParameter("drift", _drift);
        _seaMat.SetShaderParameter("scroll_a", new Vector2((float)(wt * 0.021 % 10), 0));
        _seaMat.SetShaderParameter("scroll_b", new Vector2((float)(wt * 0.012 % 1), (float)(wt * 0.008 % 1)));
        var tiles = _world.Raft.Tiles.Keys.Take(64).Select(h => new Vector2(h.ToLocal().X, h.ToLocal().Y)).ToArray();
        _seaMat.SetShaderParameter("raft_tiles", tiles.Concat(new Vector2[64 - tiles.Length]).ToArray());
        _seaMat.SetShaderParameter("raft_tile_count", tiles.Length);
        _seaMat.SetShaderParameter("raft_transform", new Projection(_raft.GlobalTransform));
        _seaMat.SetShaderParameter("raft_inverse", new Projection(_raft.GlobalTransform.AffineInverse()));
        _seaMat.SetShaderParameter("raft_radius", _world.Raft.Radius);

        _hud.Refresh(_world, Hint(strain), _charging ? _charge : 0, delta);
        Automation(delta);
        if (_args.ContainsKey("selftest") && !_testing) { _testing = true; SelfTest(); }
    }

    void DrawHook(float strain, float dt)
    {
        var hook = _world.Hook;
        bool outside = hook.State != HookState.Idle;
        _held.Visible = !outside && !_build;
        // Charging lifts the hook over the shoulder; the throw snaps it forward.
        _held.Position = new Vector3(0.27f + _charge * 0.05f, -0.24f - _kick * 0.05f + _charge * 0.10f, -0.52f + _charge * 0.16f);
        _held.RotationDegrees = new Vector3(-20 + _charge * 42, 0, 12 - _charge * 8);
        _ropeRight.Visible = _ropeLeft.Visible = outside && !_build;
        _hookWorld.Visible = outside;
        _rope.Visible = outside;
        if (!outside) return;
        // Hand over hand while reeling, braced and trembling under strain.
        if (_reeling) _pull += dt * (5.5f - strain * 2.5f);
        float swing = Mathf.Sin(_pull);
        var right = new Vector3(0.15f, -0.25f - Mathf.Max(0, Mathf.Cos(_pull)) * 0.03f, -0.50f + swing * 0.09f);
        var left = new Vector3(-0.02f, -0.30f - Mathf.Max(0, -Mathf.Cos(_pull)) * 0.03f, -0.40f - swing * 0.09f);
        var hand = _cam.GlobalTransform * (right.Z < left.Z ? right : left);
        var rear = _cam.GlobalTransform * (right.Z < left.Z ? left : right);
        var p = hook.Position.G() + (hook.State == HookState.Hooked ? Vector3.Up * 0.12f : Vector3.Zero);
        var away = (p - hand).Normalized();
        _hookWorld.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, away)), p);
        var aim = (_cam.GlobalBasis.Inverse() * away).Normalized();
        aim = new Vector3(Mathf.Clamp(aim.X, -0.5f, 0.5f), Mathf.Clamp(aim.Y, -0.35f, 0.35f), Mathf.Min(aim.Z, -0.6f)).Normalized();
        var lateral = (Vector3.Right - aim * aim.X).Normalized();
        var grip = new Basis(lateral, aim, lateral.Cross(aim));
        _ropeRight.Transform = new Transform3D(grip, right);
        _ropeLeft.Transform = new Transform3D(grip, left);
        _rope.Draw(rear, hand, p - away * 0.2f, hook.State == HookState.Flying ? 0.5f : 0.25f + strain * 0.75f, (float)_elapsed);
    }

    /// <summary>Tile and free slot under the crosshair, by intersecting the view ray with the deck plane.</summary>
    void Aim()
    {
        _aimTile = _aimSlot = null;
        var inv = _raft.GlobalTransform.AffineInverse();
        var o = inv * _cam.GlobalPosition;
        var d = inv.Basis * -_cam.GlobalBasis.Z;
        if (d.Y < -0.05f)
        {
            var hit = o + d * (-o.Y / d.Y);
            if (hit.DistanceTo(o) < 5)
            {
                var hex = Hex.FromLocal(hit.X, hit.Z);
                if (_world.Raft.Tiles.ContainsKey(hex)) _aimTile = hex;
                else if (_world.Raft.CanPlace(hex)) _aimSlot = hex;
            }
        }
        _ghost.Visible = _build && _aimSlot != null;
        if (_aimSlot is { } s)
        {
            _ghost.Position = new Vector3(s.ToLocal().X, -0.05f, s.ToLocal().Y);
            bool ok = _world.Inventory.Has(Recipes.Cost(Recipe.Plank));
            _ghostMat.AlbedoColor = ok ? new Color(0.95f, 0.68f, 0.2f, 0.5f) : new Color(0.85f, 0.25f, 0.2f, 0.4f);
        }
    }

    string Hint(float strain)
    {
        if (_build)
            return T("build.hint") + "\n" + string.Join("  ", Recipes.Cost(Recipe.Plank)
                .Select(c => $"{_world.Inventory[c.item]}/{c.n} {T("item." + c.item).ToLowerInvariant()}"));
        if (_world.Hook.State == HookState.Hooked && strain > 0.6f) return T("strain.warn");
        if (NearStill() is { } h)
        {
            float water = _world.Raft.Tiles[h].StillWater;
            return water >= 1 ? T("still.ready", (int)water) : _world.IsDaylight ? T("still.wait", (int)(water * 100)) : T("still.night");
        }
        return "";
    }

    // --- Capture and bench (tools/capture.ps1, tools/check.ps1) -------------------------------------

    void Automation(double delta)
    {
        if (_args.TryGetValue("bench", out _) && _elapsed > 4)
        {
            _frames.Add(delta * 1000);
            if (_elapsed > 4 + ArgF("bench", 15))
            {
                var f = _frames.Order().ToArray();
                GD.Print($"BENCH fps_avg={1000 / f.Average():F1} p99_ms={f[(int)(f.Length * 0.99)]:F2} max_ms={f[^1]:F2} " +
                    $"vram_mb={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:F0} ram_mb={OS.GetStaticMemoryUsage() / 1048576} " +
                    $"items={string.Join(",", _world.Inventory.Counts.Select(c => $"{c.Key}:{c.Value}"))}");
                GetTree().Quit();
            }
        }
        if (_args.TryGetValue("capture", out var path) && _elapsed > ArgF("at", 3))
        {
            _args.Remove("capture");
            Shoot(path);
        }
    }

    bool _testing;

    /// <summary>Plays with real input events, so the control path itself is checked (needs --give).</summary>
    async void SelfTest()
    {
        int failures = 0;
        async System.Threading.Tasks.Task Wait(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
        void Check(string name, bool ok) { GD.Print($"SELFTEST {(ok ? "ok  " : "FAIL")} {name}"); if (!ok) failures++; }
        void Click(MouseButton b, bool down) => Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = b, Pressed = down, Position = GetViewport().GetVisibleRect().Size / 2 });
        void Hold(Key k, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = down });
        async System.Threading.Tasks.Task Tap(Key k) { Hold(k, true); await Wait(0.05); Hold(k, false); await Wait(0.1); }

        await Wait(0.5);
        _pitch = 0.1f;
        Click(MouseButton.Left, true); await Wait(0.7);
        Check("holding the click charges the throw", _charge > 0.3f && _world.Hook.State == HookState.Idle);
        Click(MouseButton.Left, false); await Wait(0.15);
        Check("releasing throws the hook", _world.Hook.State == HookState.Flying);
        await Wait(3.5);
        Check("the hook lands", _world.Hook.State is HookState.InWater or HookState.Hooked);
        Click(MouseButton.Right, true); Click(MouseButton.Right, false); await Wait(0.1);
        Check("right click recalls it", _world.Hook.State == HookState.Idle);
        Click(MouseButton.Left, true); await Wait(0.25); Click(MouseButton.Left, false); await Wait(3);
        Click(MouseButton.Left, true); await Wait(9);
        Check("holding reels it in without charging again", _world.Hook.State == HookState.Idle && _charge == 0);
        Click(MouseButton.Left, false);

        var before = _pos;
        Hold(Key.S, true); await Wait(0.4); Hold(Key.S, false);
        Hold(Key.D, true); await Wait(0.4); Hold(Key.D, false);
        Check("walking moves the player and stays on deck", _pos.DistanceTo(before) > 0.1f && OnDeck(_pos.X, _pos.Z));

        int thirst = (int)_world.Survival.Thirst, tiles = _world.Raft.Tiles.Count;
        await Tap(Key.Key1);
        Check("[1] drinks", _world.Survival.Thirst > thirst);
        await Tap(Key.B);
        _pitch = -0.75f;
        for (int i = 0; i < 40 && _aimSlot == null; i++) { _yaw += 0.16f; await Wait(0.03); }
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("[B] then click places a tile", _world.Raft.Tiles.Count == tiles + 1);
        await Tap(Key.B);
        await Tap(Key.C); await Tap(Key.Key3); await Tap(Key.C);
        Check("[C] then [3] crafts the reinforced hook", _world.Hook.Reinforced && !_hud.CraftOpen);
        await Tap(Key.Escape);
        double frozen = _world.Time;
        await Wait(0.4);
        Check("[Esc] pauses and saves", _paused && _menu.Visible && _world.Time == frozen);
        var copy = _store?.Read();
        Check("the saved file holds the same game", copy != null && copy.Save().ToJson() == _world.Save().ToJson());
        await Tap(Key.Escape);
        await Wait(0.2);
        Check("[Esc] resumes", !_paused && _world.Time > frozen);
        GD.Print(failures == 0 ? "SELFTEST PASS" : $"SELFTEST {failures} FAILED");
        GetTree().Quit(failures);
    }

    async void Shoot(string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print("CAPTURE " + path);
        GetTree().Quit();
    }
}
