using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;
using N = System.Numerics;

namespace Rado.Client;

/// <summary>
/// Client: owns the sim, sends intents, draws the state. No game rule lives here.
/// User args (after --): --seed=N --hour=H --capture=file.png --at=SECONDS --yaw=DEG --pitch=DEG --weather=Storm
/// --give --demo (bot plays the hook) --menu=bag|build|pause|settings --swim=DEPTH --shark --bench=SECONDS --selftest
/// </summary>
public partial class Main : Node3D
{
    const float EyeHeight = PlayerBody.EyeHeight, MouseSpeed = 0.0022f;

    World _world = null!;
    readonly Dictionary<string, string> _args = [];
    RaftView _raft = null!;
    DebrisView _debris = null!;
    SharkView _shark = null!;
    AnimalsView _animals = null!;
    Hud _hud = null!;
    Sounds _sounds = null!;
    Node3D _body = null!, _held = null!, _spear = null!, _hammer = null!;
    Camera3D _cam = null!;
    HookModel _hookWorld = null!;
    RopeView _rope = null!;
    MeshInstance3D _ghost = null!;
    StandardMaterial3D _ghostMat = null!;
    ArmModel _ropeRight = null!, _ropeLeft = null!;
    PauseMenu _menu = null!;
    readonly Settings _settings = Settings.Load();
    SaveStore? _store;
    double _saveIn = 60;
    float _pull;
    bool _paused, _reeling;

    Tool _tool = Tool.Hook;
    Vector3 _eyeShift; // smooths the jump between deck and water
    float _yaw, _pitch, _charge, _kick, _thrust, _step;
    bool _charging, _waitRelease, _wasSwimming;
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
        SetUpScene();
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
        AddChild(_seabed = new SeabedView());
        AddChild(_raft = new RaftView());
        AddChild(_debris = new DebrisView());
        AddChild(_shark = new SharkView());
        AddChild(_animals = new AnimalsView());
        AddChild(_hookWorld = new HookModel { Visible = false });
        AddChild(_rope = new RopeView());
        AddChild(_sounds = new Sounds());
        AddChild(_hud = new Hud());
        _hud.CraftAsked += r => _world.Craft(r, _aimTile);
        _hud.ItemUsed += i => { if (i == Item.Water) _world.Drink(); else if (i == Item.Biscuit) _world.Eat(); };
        AddChild(_menu = new PauseMenu(_settings));
        _menu.Resumed += () => Pause(false);
        _menu.Quit += Leave;
        _menu.Changed += Apply;
        _menu.NewGame += () => { _store?.Archive(); _store = null; _settings.Save(); GetTree().ReloadCurrentScene(); };
        GetTree().AutoAcceptQuit = false;
        if (loaded != null) { _hud.Say(T("save.loaded")); _hud.ToggleHelp(); }
        if (_store is { FoundBroken: true }) _hud.Say(T("save.broken"), 10);

        AddChild(_body = new Node3D());
        _body.AddChild(_cam = new Camera3D { Position = new Vector3(0, EyeHeight, 0), Fov = _settings.Fov, Near = 0.05f, Far = 4000 });
        _cam.AddChild(_held = new Node3D());
        _held.AddChild(new HookModel { Scale = Vector3.One * 0.62f });
        _held.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f)) { Position = new Vector3(0, -0.055f, 0) });
        _cam.AddChild(_spear = new Node3D { Visible = false });
        _spear.AddChild(new SpearModel());
        _spear.AddChild(new ArmModel(1, new Vector3(0.45f, -0.75f, -0.10f), 0.016f) { Position = new Vector3(0, -0.25f, 0) });
        _cam.AddChild(_hammer = new Node3D { Visible = false });
        _hammer.AddChild(new HammerModel());
        _hammer.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f), 0.015f) { Position = new Vector3(0, -0.04f, 0) });
        _cam.AddChild(_ropeRight = new ArmModel(1, new Vector3(0.30f, -0.88f, -0.38f), 0.0075f));
        _cam.AddChild(_ropeLeft = new ArmModel(-1, new Vector3(0.40f, -0.85f, -0.40f), 0.0075f));
        BuildParticles();
        _cam.MakeCurrent();
        _wasSwimming = _world.Player.Swimming;

        _ghostMat = Mats.Std(new Color(0.95f, 0.65f, 0.2f), 0.8f, 0, 0.45f);
        _ghost = Mats.Part(_raft, Mats.Cyl(Hex.Size * 0.98f, 0.1f, 6), _ghostMat);
        _ghost.Visible = false;

        switch (_args.GetValueOrDefault("menu"))
        {
            case "bag": _hud.InventoryOpen = true; break;
            case "build": _tool = Tool.Hammer; break;
            case "spear": _world.Craft(Recipe.Spear); _tool = Tool.Spear; break;
            case "pause": _menu.Open(true); break;
            case "settings": _menu.Open(true); _menu.ShowSettings(true); break;
        }
        if (Automated && _args.ContainsKey("nohelp")) _hud.ToggleHelp();
        Apply();
        HideForBench();
        if (!Automated && !_args.ContainsKey("selftest")) Input.MouseMode = Input.MouseModeEnum.Captured;
        if (_args.ContainsKey("bench")) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
    }

    /// <summary>The player drives the body. The self-test plays without grabbing the mouse.</summary>
    bool Playing => !_paused && !_hud.InventoryOpen && (Input.MouseMode == Input.MouseModeEnum.Captured || _args.ContainsKey("selftest"));
    bool Automated => _args.ContainsKey("capture") || _args.ContainsKey("bench");
    float ArgF(string k, float d) => _args.TryGetValue(k, out var v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : d;

    /// <summary>Settings to engine. Test runs keep the window they were given.</summary>
    void Apply()
    {
        var view = GetViewport();
        view.Msaa3D = _settings.Quality switch { 0 => Viewport.Msaa.Disabled, 1 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Msaa4X };
        view.Scaling3DScale = _settings.Scale;
        _sun.ShadowEnabled = _settings.Quality > 0;
        RenderingServer.DirectionalShadowAtlasSetSize(_settings.Quality == 2 ? 4096 : 2048, true);
        _env.AdjustmentEnabled = Mathf.Abs(_settings.Brightness - 1) > 0.01f;
        _env.AdjustmentBrightness = _settings.Brightness;
        _cam.Fov = _settings.Fov;
        _hud.ShowFps = _settings.ShowFps;
        if (Automated || _args.ContainsKey("selftest") || _args.ContainsKey("demo")) return;
        DisplayServer.WindowSetMode(_settings.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Maximized);
        DisplayServer.WindowSetVsyncMode(_settings.Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }

    // --- Input ------------------------------------------------------------------------------------

    // _Input rather than _UnhandledInput: HUD controls must never swallow a click.
    public override void _Input(InputEvent e)
    {
        if (Automated) return;
        bool playing = Playing;
        if (e is InputEventMouseMotion m && playing)
        {
            _yaw -= m.Relative.X * MouseSpeed * _settings.Mouse;
            _pitch = Mathf.Clamp(_pitch - m.Relative.Y * MouseSpeed * _settings.Mouse * (_settings.InvertY ? -1 : 1), -1.45f, 1.45f);
        }
        else if (e is InputEventMouseButton { Pressed: true } mb && !_paused && !_hud.InventoryOpen)
        {
            if (!playing) { Input.MouseMode = Input.MouseModeEnum.Captured; _waitRelease = true; }
            else if (mb.ButtonIndex == MouseButton.Right) _world.RecallHook();
            else if (mb.ButtonIndex == MouseButton.Left) Click();
            else if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                Select((Tool)Mathf.PosMod((int)_tool + (mb.ButtonIndex == MouseButton.WheelUp ? -1 : 1), 3));
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } key) OnKey(key.PhysicalKeycode);
    }

    /// <summary>Left click for the tools that act at once; the hook charges in _PhysicsProcess.</summary>
    void Click()
    {
        if (_tool == Tool.Hammer)
        {
            if (_aimSlot is { } slot) { if (_world.Build(slot)) _thrust = 1; }
            else if (_aimTile is { } tile && _world.Repair(tile)) _thrust = 1;
            _waitRelease = true;
        }
        else if (_tool == Tool.Spear)
        {
            if (!_world.HasSpear) _hud.Say(T("spear.missing"));
            else Strike(true);
        }
        else if (_world.Hook.State == HookState.Idle && (_world.Player.Swimming || _world.Shark.InReach)) Strike(false);
    }

    void Strike(bool spear)
    {
        if (_world.StrikeCooldown > 0) return;
        _thrust = 1;
        _waitRelease = true;
        _sounds.Play("thrust", -8);
        _world.Strike((-_cam.GlobalBasis.Z).S(), spear);
    }

    void Select(Tool t)
    {
        if (t == _tool) return;
        _tool = t;
        _waitRelease = true;
        _world.RecallHook();
    }

    void Pause(bool on)
    {
        if (on == _paused) return;
        _paused = on;
        _hud.InventoryOpen = false;
        _menu.Open(on);
        _waitRelease = true;
        if (on) SaveNow(); else _settings.Save();
        FreeMouse(on);
    }

    void Bag(bool open)
    {
        _hud.InventoryOpen = open;
        _waitRelease = true;
        FreeMouse(open);
    }

    void FreeMouse(bool free)
    {
        if (!_args.ContainsKey("selftest")) Input.MouseMode = free ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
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
        if (k == Key.Escape)
        {
            if (_hud.InventoryOpen) Bag(false);
            else if (_paused && _menu.OnSettings) _menu.ShowSettings(false);
            else Pause(!_paused);
            return;
        }
        if (_paused) return;
        switch (k)
        {
            case Key.Tab or Key.I or Key.C: Bag(!_hud.InventoryOpen); break;
            case Key.Key1 or Key.Kp1: Select(Tool.Hook); break;
            case Key.Key2 or Key.Kp2: Select(Tool.Spear); break;
            case Key.Key3 or Key.Kp3: Select(Tool.Hammer); break;
            case Key.B: Select(_tool == Tool.Hammer ? Tool.Hook : Tool.Hammer); break;
            case Key.Key4 or Key.Kp4: _world.Drink(); break;
            case Key.Key5 or Key.Kp5: _world.Eat(); break;
            case Key.H: _hud.ToggleHelp(); break;
            case Key.E: _world.Use(); break;
        }
    }

    // --- Loop -------------------------------------------------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (_paused) { _sounds.Reel(false, 0); return; }
        if ((_saveIn -= delta) <= 0) SaveNow();
        bool held = Input.IsMouseButtonPressed(MouseButton.Left) && Playing;
        if (_tool != Tool.Hook || !Playing || _world.Player.Swimming) { _charging = false; _charge = 0; }
        if (!held) _waitRelease = false;
        bool press = held && !_waitRelease && _tool == Tool.Hook && !_world.Player.Swimming;
        bool reel = false;
        if (_args.ContainsKey("demo")) reel = Bot();
        else if (_world.Hook.State == HookState.Idle)
        {
            if (press) { _charging = true; _charge = Mathf.Min(1, _charge + (float)delta / 1.1f); }
            else if (_charging) Throw(_charge);
        }
        else reel = press && _world.Hook.State != HookState.Flying;

        var move = Vector2.Zero;
        bool Down(Key a, Key b) => Input.IsPhysicalKeyPressed(a) || Input.IsPhysicalKeyPressed(b);
        bool up = false, dive = false;
        if (Playing)
        {
            if (Down(Key.W, Key.Up)) move.Y += 1;
            if (Down(Key.S, Key.Down)) move.Y -= 1;
            if (Down(Key.A, Key.Left)) move.X -= 1;
            if (Down(Key.D, Key.Right)) move.X += 1;
            up = Input.IsPhysicalKeyPressed(Key.Space);
            dive = Down(Key.Ctrl, Key.Shift);
        }
        var fwd = -_cam.GlobalBasis.Z;
        var before = _world.Player.OnRaft;
        _world.Step(new Intents(reel, new N.Vector2(fwd.X, fwd.Z), new N.Vector2(move.X, move.Y), fwd.Y, up, dive));
        // After a catch or a landing, the click must be released before it can charge a new throw.
        if (_world.Hook.State == HookState.Idle && reel) _waitRelease = true;
        while (_world.Events.TryDequeue(out var e)) OnEvent(e);

        var player = _world.Player;
        if (!player.Swimming && player.Feet.Y <= 0 && move != Vector2.Zero && N.Vector2.Distance(before, player.OnRaft) > 0.01f)
        {
            float was = _step;
            _step += (float)delta * 1.9f;
            if ((int)was != (int)_step) _sounds.Play("wood", -26);
        }
        _reeling = reel;
        _sounds.Reel(reel, _world.Hook.Strain / _world.Hook.StrainMax);
        _raft.Sync(_world.Raft, _world.Shark.State == SharkState.Bite ? _world.Shark.Target : null, (float)_elapsed);
        _debris.Sync(_world);
        _shark.Sync(_world.Shark, (float)delta);
        _animals.Sync(_world, (float)delta);
        if (player.Swimming != _wasSwimming) ChangeElement();
    }

    float RaftYaw => _raft.Basis.GetEuler().Y;

    /// <summary>Deck to water or back: the view keeps its direction, and the eyes glide to their new place.</summary>
    void ChangeElement()
    {
        _wasSwimming = _world.Player.Swimming;
        _yaw += _wasSwimming ? RaftYaw : -RaftYaw;
        _eyeShift = _cam.GlobalPosition - _world.Player.Eyes.G();
        if (_eyeShift.Length() > 4) _eyeShift = Vector3.Zero;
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

    void OnEvent(GameEvent e)
    {
        switch (e.Kind)
        {
            case GameEventKind.HookSplash: _sounds.Play("splash", -10); return;
            case GameEventKind.Splash: _sounds.Play("splash", -4); return;
            case GameEventKind.ClimbedAboard: _sounds.Play("wood", -8); return;
            case GameEventKind.SpearMissed: return;
            case GameEventKind.SharkBites: _sounds.Play("bite", -3); _kick = 0.5f; return;
            case GameEventKind.SharkHit: _sounds.Play("hit", 0); break;
            case GameEventKind.SharkComes or GameEventKind.SharkStalks: _sounds.Play("dread", 0); break;
            case GameEventKind.TileLost: _sounds.Play("snap", 0); break;
            case GameEventKind.PlayerBitten: _sounds.Play("hurt", 2); _hud.Hurt(); _kick = 2; break;
            case GameEventKind.RayLeapt or GameEventKind.Drowning: break;
            case GameEventKind.GullStole or GameEventKind.GullTamed or GameEventKind.GullFed: _sounds.Play("gull", -4); break;
            case GameEventKind.HookCaught: _sounds.Play("catch", -2); _kick = 1; break;
            case GameEventKind.HookReleased: _sounds.Play("snap", -2); _kick = -0.7f; break;
            case GameEventKind.Built or GameEventKind.Crafted or GameEventKind.CrateOpened or GameEventKind.BarrelOpened or GameEventKind.Repaired: _sounds.Play("wood"); break;
            case GameEventKind.Drank or GameEventKind.Ate: _sounds.Play("drink"); break;
            case GameEventKind.Fainted: _hud.Blackout(); break;
            case GameEventKind.Collected or GameEventKind.NetCaught or GameEventKind.StillReady or GameEventKind.GullGift: _sounds.Play("gain", -10); break;
        }
        _hud.Say(e.Item is { } item ? T("ev." + e.Kind, e.Count, T("item." + item)) : T("ev." + e.Kind));
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        float dt = (float)delta;
        MoveCamera(dt);
        DrawHook(_world.Hook.Strain / _world.Hook.StrainMax, dt);
        DrawTools(dt);
        Aim();
        UpdateWeather(dt);
        _hud.Refresh(_world, _tool, _hud.InventoryOpen ? "" : Hint(), _charging ? _charge : 0, delta);
        Automation(delta);
        if (_args.ContainsKey("selftest") && !_testing) { _testing = true; SelfTest(); }
    }

    void MoveCamera(float dt)
    {
        var player = _world.Player;
        _kick = Mathf.MoveToward(_kick, 0, dt * 4);
        _eyeShift = _eyeShift.Lerp(Vector3.Zero, 1 - Mathf.Exp(-dt * 9));
        float strain = _world.Hook.Strain / _world.Hook.StrainMax;
        float tremble = strain > 0.6f ? (strain - 0.6f) * 0.012f : 0;
        if (player.Swimming)
        {
            float sway = Mathf.Sin((float)_elapsed * 1.1f) * 0.025f * _settings.Roll;
            _body.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Back, sway), player.Head.G() + _eyeShift);
            _cam.Position = Vector3.Zero;
        }
        else
        {
            // The body keeps itself mostly upright: only part of the raft tilt reaches the camera.
            var tilt = _raft.Quaternion;
            var yawOnly = new Quaternion(Vector3.Up, RaftYaw);
            var stance = new Basis(yawOnly.Slerp(tilt, _settings.Roll));
            _body.GlobalTransform = new Transform3D(stance * new Basis(Vector3.Up, _yaw), _raft.GlobalTransform * player.Feet.G() + _eyeShift);
            _cam.Position = new Vector3(0, EyeHeight + Mathf.Sin(_step * Mathf.Tau) * 0.018f, 0);
        }
        _cam.Rotation = new Vector3(_pitch - _kick * 0.035f + GD.Randf() * tremble, GD.Randf() * tremble, 0);
    }

    void DrawHook(float strain, float dt)
    {
        var hook = _world.Hook;
        bool outside = hook.State != HookState.Idle;
        _held.Visible = !outside && _tool == Tool.Hook;
        // Charging lifts the hook over the shoulder; the throw snaps it forward.
        _held.Position = new Vector3(0.27f + _charge * 0.05f, -0.24f - _kick * 0.05f + _charge * 0.10f, -0.52f + _charge * 0.16f);
        _held.RotationDegrees = new Vector3(-20 + _charge * 42, 0, 12 - _charge * 8);
        _ropeRight.Visible = _ropeLeft.Visible = outside;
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

    void DrawTools(float dt)
    {
        _thrust = Mathf.MoveToward(_thrust, 0, dt / 0.42f);
        float go = Mathf.Sin(Mathf.Pow(1 - _thrust, 0.6f) * Mathf.Pi) * (_thrust > 0 ? 1 : 0);
        _spear.Visible = _tool == Tool.Spear && _world.HasSpear;
        _spear.Position = new Vector3(0.26f - go * 0.10f, -0.22f + go * 0.03f, -0.30f - go * 0.55f);
        _spear.RotationDegrees = new Vector3(-84, 8 - go * 6, 0);
        _hammer.Visible = _tool == Tool.Hammer;
        _hammer.Position = new Vector3(0.27f - go * 0.08f, -0.24f, -0.50f - go * 0.10f);
        _hammer.RotationDegrees = new Vector3(-12 - go * 62, 0, 10);
        if (_tool == Tool.Hook && go > 0) _held.Position += new Vector3(-0.05f, 0.02f, -0.30f) * go;
    }

    /// <summary>Tile and free slot under the crosshair, by intersecting the view ray with the deck plane.</summary>
    void Aim()
    {
        _aimTile = _aimSlot = null;
        var inv = _raft.GlobalTransform.AffineInverse();
        var o = inv * _cam.GlobalPosition;
        var d = inv.Basis * -_cam.GlobalBasis.Z;
        if (d.Y < -0.05f && !_world.Player.Swimming)
        {
            var hit = o + d * (-o.Y / d.Y);
            if (hit.DistanceTo(o) < 5)
            {
                var hex = Hex.FromLocal(hit.X, hit.Z);
                if (_world.Raft.Tiles.ContainsKey(hex)) _aimTile = hex;
                else if (_world.Raft.CanPlace(hex)) _aimSlot = hex;
            }
        }
        _ghost.Visible = _tool == Tool.Hammer && _aimSlot != null;
        if (_aimSlot is { } s)
        {
            _ghost.Position = new Vector3(s.ToLocal().X, -0.05f, s.ToLocal().Y);
            bool ok = _world.Inventory.Has(Recipes.Cost(Recipe.Plank));
            _ghostMat.AlbedoColor = ok ? new Color(0.95f, 0.68f, 0.2f, 0.5f) : new Color(0.85f, 0.25f, 0.2f, 0.4f);
        }
    }

    string Hint()
    {
        var hook = _world.Hook;
        if (hook.State == HookState.Hooked && hook.Strain > 0.6f * hook.StrainMax) return T("strain.warn");
        if (_world.Player.CanClimb) return T("hint.climb");
        if (_tool == Tool.Hammer && !_world.Player.Swimming)
        {
            if (_aimTile is { } t && _world.Raft.Tiles[t].Health < 99) return T("build.repair", (int)_world.Raft.Tiles[t].Health);
            if (_aimSlot == null) return T("build.none");
            return T("build.new") + "\n" + string.Join("  ", Recipes.Cost(Recipe.Plank)
                .Select(c => $"{_world.Inventory[c.item]}/{c.n} {T("item." + c.item).ToLowerInvariant()}"));
        }
        if (_tool == Tool.Spear && !_world.HasSpear) return T("spear.missing");
        var (gull, tile, debris) = _world.InReach();
        if (gull != null) return T("hint.gull", gull.Fed);
        if (tile is { } h)
        {
            float water = _world.Raft.Tiles[h].StillWater;
            return water >= 1 ? T("still.ready", (int)water) : _world.IsDaylight ? T("still.wait", (int)(water * 100)) : T("still.night");
        }
        return debris != null ? T("hint.grab", T("debris." + debris.Kind)) : "";
    }
}
