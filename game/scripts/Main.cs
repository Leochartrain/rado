using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;
using N = System.Numerics;

namespace Rado.Client;

/// <summary>What the hands can do. None: food, materials, or nothing at all.</summary>
public enum Tool { None, Hook, Spear, Hammer, Axe, Paddle, Rod, Bow, Net, Shovel, Detector }

/// <summary>
/// Client: owns the sim, sends intents, draws the state. No game rule lives here.
/// User args (after --): --seed=N --hour=H --capture=file.png --at=SECONDS --yaw=DEG --pitch=DEG --weather=Storm
/// --give --demo (bot plays the hook) --menu=bag|study|rod|build|pieces|pause|settings|keys --recipe=Rope (page shown in the bag) --gear (diving gear) --base (a two-storey raft) --piece=Wall --swim=DEPTH --shark --bench=SECONDS --selftest
/// </summary>
public partial class Main : Node3D
{
    const float EyeHeight = PlayerBody.EyeHeight, MouseSpeed = 0.0022f;

    World _world = null!;
    readonly Dictionary<string, string> _args = [];
    RaftView _raft = null!;
    DebrisView _debris = null!;
    StraysView _strays = null!;
    SharkView _shark = null!;
    ReefView _reef = null!;
    AnimalsView _animals = null!;
    WreckView _wrecks = null!;
    ShoalsView _shoals = null!;
    IslandsView _island = null!;
    Hud _hud = null!;
    Sounds _sounds = null!;
    readonly SpearModel _shaft = new();
    readonly AxeModel _blade = new();
    Node3D _body = null!, _hands = null!, _held = null!, _spear = null!, _hammer = null!, _axe = null!, _paddle = null!, _rod = null!, _float = null!;
    RopeView _line = null!;
    SpotLight3D _lamp = null!;
    Camera3D _cam = null!;
    HookModel _hookWorld = null!, _claws = null!;
    ThrowMark _mark = null!;
    RopeView _rope = null!;
    Node3D? _ghost;
    string _ghostOf = "";
    StandardMaterial3D _ghostMat = null!;
    ArmModel _ropeRight = null!, _ropeLeft = null!;
    PauseMenu _menu = null!;
    Settings _settings = null!;
    SaveStore? _store;
    double _saveIn = 60;
    float _pull;
    bool _paused, _reeling;

    /// <summary>What the thing in hand is for.</summary>
    Tool _tool = Tool.Hook;
    Vector3 _eyeShift; // smooths the jump between deck and water
    float _yaw, _pitch, _charge, _kick, _thrust, _step;
    bool _charging, _waitRelease, _wasOff;
    Piece _piece = Piece.Foundation;
    Recipe? _placing; // a station in hand, waiting for its place
    int _turn, _ahead;
    bool _sure; // the throw being prepared will reach something
    /// <summary>Which way a thing is put down: its front to the player, then as [R] and the wheel turn it. Straight on the raft when nearly so.</summary>
    float Facing => Neat(_heading + _spin);
    float _heading, _spin, _spinFor;
    static float Neat(float a) => Mathf.Round(a / (Mathf.Pi / 4)) * (Mathf.Pi / 4) is var straight && Mathf.Abs(a - straight) < 0.17f ? straight : a;
    N.Vector3 _place; // raft-local
    bool _fits;
    Fixture? _aimFixture;
    int? _landedOn;
    double _fullTold;
    float _removing;
    Cell? _aimTile;
    Spot? _aimSpot, _aimBuilt;
    double _elapsed;
    readonly List<double> _frames = [];

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            var kv = a.TrimPrefix("--").Split('=', 2);
            _args[kv[0]] = kv.Length > 1 ? kv[1] : "1";
        }
        _settings = Automated || _args.ContainsKey("selftest") ? new Settings { Frozen = true } : Settings.Load();
        // A test run that breaks must still end.
        if (Automated || _args.ContainsKey("selftest"))
            GetTree().CreateTimer(75).Timeout += () => { GD.PrintErr("TIMEOUT"); GetTree().Quit(3); };
        int seed = _args.TryGetValue("seed", out var s) ? int.Parse(s) : (int)(Time.GetUnixTimeFromSystem() % 100000);
        // Test runs never touch the player's save.
        if (_args.TryGetValue("save", out var file)) _store = new SaveStore(file);
        else if (!Automated && !_args.ContainsKey("selftest") && !_args.ContainsKey("demo")) _store = new SaveStore("user://saves/partie.json");
        if (_args.ContainsKey("selftest")) _store?.Archive(); // its own file, never the player's
        var loaded = _store?.Read();
        if (loaded != null && !Automated) _store!.Keep(); // as it was before this session
        _world = loaded ?? new World(seed, ArgF("hour", 8f));
        if (_args.TryGetValue("mode", out var mode)) _world.Play(Enum.Parse<Mode>(mode));
        // Looking where the raft goes: that is where everything comes from.
        var way = _world.Raft.Velocity.LengthSquared() > 0.01f ? _world.Raft.Velocity : _world.Wind.Direction;
        _yaw = _args.ContainsKey("yaw") ? Mathf.DegToRad(ArgF("yaw", 60)) : Mathf.Atan2(-way.X, -way.Y) - (_world.Player.Aboard ? _world.Raft.Yaw : 0);
        _pitch = Mathf.DegToRad(ArgF("pitch", -8));
        SetUpScene();
        if (_args.ContainsKey("give"))
        {
            _world.StageRiches(150);
            _world.Inventory.Add(Item.Hammer);
            if (!_args.ContainsKey("selftest") && !_args.ContainsKey("novice")) _world.LearnAll();
            _world.Craft(Recipe.Still, new Cell(new Square(1, 1), 0));
            _world.Build(new Spot(Piece.Net, new Square(2, 0)));
            _world.Build(new Spot(Piece.Foundation, new Square(-1, 0)));
            foreach (var square in new Square[] { new(-1, 1), new(0, 2), new(1, 2) }) _world.Build(new Spot(Piece.Foundation, square));
            if (_args.ContainsKey("base")) StageBase();
            if (_args.ContainsKey("hut")) StageHut();
            if (_args.TryGetValue("deck", out var size)) { int wide = size.Split('x')[0].ToInt(), deep = size.Split('x')[1].ToInt(); _world.StageRiches(300); for (int ring = 0; ring < wide + deep; ring++) for (int q = 0; q < wide; q++) for (int r = 0; r < deep; r++) _world.Build(new Spot(Piece.Foundation, new Square(q, r))); }
            if (_args.TryGetValue("place", out var all)) foreach (var name in all.Split(',')) Place(name);
            if (_args.ContainsKey("busy")) StageWork();
            // --herd=x:z[:hungry]: goats, hens and eggs around that place of the deck.
            // --stray=Fisher[:aboard|Crate|Trunk|Barrel|Logbook|swim]: beside an abandoned raft of that kind, or on it, before that, or in the water between.
            if (_args.TryGetValue("stray", out var lost))
            {
                var m = lost.Split(':');
                Stash? before = m.Length > 1 && Enum.TryParse<Stash>(m[1], out var stash) ? stash : null;
                var there = _world.StageStray(Enum.TryParse<StrayKind>(m[0], out var who) ? who : null, m.Length > 1 && m[1] != "swim", before);
                if (lost.EndsWith("swim")) _world.StageSwimmer(ArgF("swim", 0), -_world.Raft.Radius - 1);
                if (before != null)
                {
                    var to = N.Vector3.Normalize(there.ToWorld(there.Hoards.First(h => h.What == before).Middle) - _world.Player.Head);
                    (_yaw, _pitch) = (Mathf.Atan2(-to.X, -to.Z), Mathf.Asin(to.Y));
                    if (_args.ContainsKey("use")) GetTree().CreateTimer(ArgF("at", 3) - 1).Timeout += () => _world.Use();
                }
            }
            if (_args.TryGetValue("herd", out var farm)) { var m = farm.Split(':'); _world.StageHerd(new(m[0].ToFloat(), 0, m[1].ToFloat()), m.Length > 2); }
            if (_args.TryGetValue("eat", out var dish)) { var meal = Enum.Parse<Item>(dish); _world.Inventory.Add(meal); if (_world.Inventory.Grab(meal)) _world.Consume(_world.Inventory, _world.Inventory.Hand); }
            if (_args.TryGetValue("steer", out var course)) _world.StageHeading(course.Split(':')[0].ToFloat(), course.Split(':')[1].ToInt());
            if (_args.ContainsKey("stand")) { var on = _args["stand"].Split(':'); _world.StagePlayer(new N.Vector3(on[0].ToFloat() * Square.Side, 0, on[1].ToFloat() * Square.Side)); }
        }

        if (_args.TryGetValue("fly", out var air)) { var p = air.Split(':'); _world.StageFlight(new N.Vector3(p[0].ToFloat(), p[1].ToFloat(), p[2].ToFloat())); }
        BuildSky();
        BuildSea();
        AddChild(_seabed = new SeabedView());
        AddChild(_reef = new ReefView());
        AddChild(_wrecks = new WreckView());
        AddChild(_shoals = new ShoalsView());
        AddChild(_island = new IslandsView());
        AddChild(_raft = new RaftView());
        AddChild(_strays = new StraysView());
        AddChild(_debris = new DebrisView());
        AddChild(_shark = new SharkView());
        AddChild(_animals = new AnimalsView());
        _animals.Blew += at => _sounds.Play("blow", -2 - at.DistanceTo(_cam.GlobalPosition) * 0.35f);
        AddChild(_hookWorld = new HookModel { Visible = false });
        AddChild(_mark = new ThrowMark { Visible = false });
        AddChild(_rope = new RopeView());
        AddChild(_sounds = new Sounds());
        AddChild(_hud = new Hud { World = _world });
        _hud.CraftAsked += r =>
        {
            if (Recipes.Places(r) == Station.None) { _world.Craft(r); return; }
            Bag(false);
            (_placing, _spin) = (r, 0);
        };
        _hud.PieceChosen += p => { _piece = p; Pieces(false); };
        _hud.Handled += sound => _sounds.Play(sound == "drop" ? "wood" : sound == "pick" ? "leaves" : sound, sound == "splash" ? -8 : -18);
        _hud.StudyAsked += i => _world.Study(i);
        _hud.Chart.Closed += () => OpenChart(false);
        AddChild(_menu = new PauseMenu(_settings));
        _menu.Resumed += () => Pause(false);
        _menu.Quit += Leave;
        _menu.Changed += Apply;
        _menu.ModeChosen += m => { _world.Play(m); _hud.Say(T("mode.now." + m), 6); };
        _menu.Copies = () => _store?.Copies() ?? [];
        _menu.Returned += copy =>
        {
            SaveNow();
            if (_store?.Return(copy) != true) { _hud.Say(T("save.failed"), 8); return; }
            _store = null;
            _settings.Save();
            GetTree().ReloadCurrentScene();
        };
        _menu.NewGame += () => { _store?.Archive(); _store = null; _settings.Save(); GetTree().ReloadCurrentScene(); };
        GetTree().AutoAcceptQuit = false;
        if (loaded != null) { _hud.Say(T("save.loaded")); _hud.ToggleHelp(); }
        if (_store is { FoundBroken: true }) _hud.Say(T("save.broken"), 10);

        AddChild(_body = new Node3D());
        _body.AddChild(_cam = new Camera3D { Position = new Vector3(0, EyeHeight, 0), Fov = _settings.Fov, Near = 0.05f, Far = 4000 });
        _cam.AddChild(_hands = new Node3D());
        _hands.AddChild(_held = new Node3D());
        _held.AddChild(_claws = new HookModel { Scale = Vector3.One * 0.62f });
        _held.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f)) { Position = new Vector3(0, -0.055f, 0) });
        _hands.AddChild(_spear = new Node3D { Visible = false });
        _spear.AddChild(_shaft);
        _spear.AddChild(new ArmModel(1, new Vector3(0.45f, -0.75f, -0.10f), 0.016f) { Position = new Vector3(0, -0.25f, 0) });
        _hands.AddChild(_hammer = new Node3D { Visible = false });
        _hammer.AddChild(new HammerModel());
        _hammer.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f), 0.015f) { Position = new Vector3(0, -0.04f, 0) });
        _hands.AddChild(_axe = new Node3D { Visible = false });
        _axe.AddChild(_blade);
        _axe.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f), 0.017f) { Position = new Vector3(0, -0.09f, 0) });
        _hands.AddChild(_paddle = new Node3D { Visible = false });
        _paddle.AddChild(new PaddleModel());
        _paddle.AddChild(new ArmModel(1, new Vector3(0.45f, -0.70f, 0.30f), 0.017f) { Position = new Vector3(0, 0.02f, 0) });
        _hands.AddChild(_shovel = new Node3D { Visible = false });
        _shovel.AddChild(new ShovelModel());
        _shovel.AddChild(new ArmModel(1, new Vector3(0.30f, -0.45f, 0.80f), 0.017f) { Position = new Vector3(0, 0.02f, 0) });
        _hands.AddChild(_wand = new Node3D { Visible = false });
        _wand.AddChild(_dial = new DetectorModel());
        _wand.AddChild(new ArmModel(1, new Vector3(0.30f, -0.20f, 0.85f), 0.018f) { Position = new Vector3(0, 0.12f, 0) });
        _hands.AddChild(_rod = new Node3D { Visible = false });
        _rod.AddChild(Props.Tool(Recipe.Rod));
        _rod.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f), 0.021f) { Position = new Vector3(0, -0.10f, 0) });
        _hands.AddChild(_bow = new Node3D { Visible = false });
        _bow.AddChild(_string = new BowModel());
        _bow.AddChild(new ArmModel(-1, new Vector3(0.30f, -0.60f, 0.72f), 0.019f));
        _bow.AddChild(_fingers = new ArmModel(1, new Vector3(0.50f, -0.30f, 0.80f), 0.004f));
        AddChild(_arrows = new ArrowsView());
        // One arm under the chest, the other round the back.
        _hands.AddChild(_lap = new Node3D { Visible = false });
        _lap.AddChild(new ArmModel(-1, new Vector3(0.10f, -0.62f, 0.40f), 0.034f) { Position = new Vector3(-0.17f, -0.37f, -0.60f), RotationDegrees = new Vector3(0, 0, 0) });
        _lap.AddChild(new ArmModel(1, new Vector3(0.10f, -0.62f, 0.40f), 0.034f) { Position = new Vector3(0.30f, -0.37f, -0.58f), RotationDegrees = new Vector3(0, 0, 0) });
        AddChild(_line = new RopeView { Visible = false, Radius = 0.0022f });
        AddChild(_float = new Node3D { Visible = false });
        Mats.Part(_float, Mats.Cyl(0.045f, 0.07f, 14), Mats.Cork, new Vector3(0, 0.01f, 0));
        Mats.Part(_float, Mats.Cyl(0.046f, 0.03f, 14), Mats.Std(new Color(0.89f, 0.38f, 0.30f), 0.5f), new Vector3(0, 0.05f, 0));
        Mats.Part(_float, Mats.Cyl(0.008f, 0.16f, 6), Mats.Std(Colors.White), new Vector3(0, 0.12f, 0));
        _cam.AddChild(_lamp = new SpotLight3D { Position = new Vector3(0.15f, 0.12f, 0), LightColor = new Color(1, 0.86f, 0.62f), SpotRange = 26, SpotAngle = 34, SpotAttenuation = 0.7f, SpotAngleAttenuation = 0.8f, LightEnergy = 0 });
        _cam.AddChild(_ropeRight = new ArmModel(1, new Vector3(0.30f, -0.88f, -0.38f), 0.0075f));
        _cam.AddChild(_ropeLeft = new ArmModel(-1, new Vector3(0.40f, -0.85f, -0.40f), 0.0075f));
        BuildParticles();
        _cam.MakeCurrent();
        _wasOff = !_world.Player.Carried;

        _ghostMat = Mats.Std(new Color(0.95f, 0.65f, 0.2f), 0.8f, 0, 0.45f);
        if (_args.TryGetValue("piece", out var piece)) _piece = Enum.Parse<Piece>(piece);

        switch (_args.GetValueOrDefault("menu"))
        {
            case "map": _hud.Chart.Open(_world); if (_args.ContainsKey("course")) _world.Course = _world.Sea.Near(default, 900).Last().Centre; break;
            case "bag": _hud.InventoryOpen = true; if (_args.TryGetValue("recipe", out var shown)) _hud.ButtonOf(Enum.Parse<Recipe>(shown)); break;
            case "build": Hold(Item.Hammer); break;
            case "held": var thing = Enum.Parse<Item>(_args["held"]); if (_world.Inventory[thing] == 0 || !_world.Inventory.Grab(thing)) _world.Inventory.Add(thing); Hold(thing); break;
            case "pieces": Hold(Item.Hammer); _hud.PiecesOpen = true; break;
            case "paddle": _world.Craft(Recipe.Paddle); Hold(Item.Paddle); break;
            case "study": _world.Craft(Recipe.Desk); _hud.InventoryOpen = true; _hud.Studying = true; break;
            case "rod": _world.Craft(Recipe.Rod); Hold(Item.Rod); _world.Fishing.Cast((-_cam.GlobalBasis.Z).S(), 0.3f); break;
            case "keys": _menu.Open(true, _world.Mode); _menu.OpenTab(2); break;
            case "spear": _world.Craft(Recipe.Spear); Hold(Item.Spear); break;
            case "dip": _world.Inventory.Add(Item.Bottle, 2); Hold(Item.Bottle); break;
            case "chest": _world.Craft(Recipe.Chest); if (_world.Raft.Fixtures.First(f => f.Store != null).Store is { } full) { foreach (var i in Items.Loose.Take(12)) full.Add(i, 7 + (int)i); _hud.OpenChest(full, T("recipe.Chest")); } break;
            case "bundle": _world.StageBundle(4); break;
            case "pause": _menu.Open(true, _world.Mode); break;
            case "copies": _menu.Open(true, _world.Mode); _menu.ShowCopies(true); break;
            case "settings": _menu.Open(true, _world.Mode); _menu.ShowSettings(true); break;
        }
        if (_args.TryGetValue("placing", out var inHand)) (_placing, _spin) = (Enum.Parse<Recipe>(inHand.Split(':')[0]), inHand.Contains(':') ? Mathf.DegToRad(inHand.Split(':')[1].ToFloat()) : 0);
        if (Automated && _args.ContainsKey("nohelp")) _hud.ToggleHelp();
        Apply();
        HideForBench();
        if (_attended = !Automated && !_args.ContainsKey("selftest"))
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            // The raft waits for whoever started the game.
            if (loaded != null) Pause(true, save: false);
        }
        if (_args.ContainsKey("bench")) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
    }

    /// <summary>The player drives the body. The self-test plays without grabbing the mouse.</summary>
    bool Playing => !_paused && !_hud.AnyOpen && (Input.MouseMode == Input.MouseModeEnum.Captured || _args.ContainsKey("selftest"));
    bool Automated => _args.ContainsKey("capture") || _args.ContainsKey("bench");
    float ArgF(string k, float d) => _args.TryGetValue(k, out var v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : d;

    readonly Pace _pace = new();

    /// <summary>Settings to engine. Test runs keep the window they were given.</summary>
    void Apply()
    {
        var view = GetViewport();
        view.Msaa3D = _settings.Quality switch { 0 => Viewport.Msaa.Disabled, 1 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Msaa4X };
        _pace.Start(view, _settings.Scale);
        _sun.ShadowEnabled = _settings.Quality > 0;
        RenderingServer.DirectionalShadowAtlasSetSize(_settings.Quality == 2 ? 4096 : 2048, true);
        _env.AdjustmentEnabled = Mathf.Abs(_settings.Brightness - 1) > 0.01f;
        _env.AdjustmentBrightness = _settings.Brightness;
        _cam.Fov = _settings.Fov;
        (_hud.ShowFps, _hud.ShowGoals) = (_settings.ShowFps, _settings.ShowGoals);
        _hud.ShowKeys();
        if (Automated || _args.ContainsKey("selftest") || _args.ContainsKey("demo")) return;
        var mode = _settings.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Maximized;
        if (DisplayServer.WindowGetMode() != mode) DisplayServer.WindowSetMode(mode);
        DisplayServer.WindowSetVsyncMode(_settings.Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
    }

    // --- Input ------------------------------------------------------------------------------------

    // _Input rather than _UnhandledInput: HUD controls must never swallow a click.
    public override void _Input(InputEvent e)
    {
        if (Automated) return;
        _idle = 0;
        if (_menu.Listening) { _menu.Hear(e); return; }
        bool playing = Playing;
        if (e is InputEventMouseMotion m)
        {
            if (!playing) return;
            float fine = _cam.Fov / _settings.Fov; // steadier through the spyglass
            _yaw -= m.Relative.X * MouseSpeed * _settings.Mouse * fine;
            _pitch = Mathf.Clamp(_pitch - m.Relative.Y * MouseSpeed * _settings.Mouse * fine * (_settings.InvertY ? -1 : 1), -1.45f, 1.45f);
            return;
        }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape }) { Escape(); return; }
        if (_paused) return;
        if (e is InputEventMouseButton { Pressed: true } mb)
        {
            if (_hud.AnyOpen && mb.ButtonIndex == MouseButton.Left) return; // that click is for the window
            if (!playing && !_hud.AnyOpen) { Input.MouseMode = Input.MouseModeEnum.Captured; _waitRelease = true; return; }
            if (playing && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) { Wheel(mb.ButtonIndex == MouseButton.WheelUp ? -1 : 1); return; }
        }
        if (Keys.Pressed(e) is { } act) OnAct(act);
    }

    /// <summary>Along the bar, or through the pieces with the hammer.</summary>
    void Wheel(int way)
    {
        if (_placing != null) _spin += way * Mathf.Pi / 12;
        else if (_tool == Tool.Hammer) _piece = (Piece)Mathf.PosMod((int)_piece + way, Enum.GetValues<Piece>().Length);
        else Hold(Mathf.PosMod(_world.Inventory.Hand + way, Inventory.BarRoom));
    }

    /// <summary>Left click for the tools that act at once; the hook charges in _PhysicsProcess.</summary>
    void Click()
    {
        if (_world.HandsFull) return;
        if (_tool == Tool.Bow && _placing == null) { if (_world.Archery.Nocked == null) { _hud.Say(T("ev.NoArrow")); _waitRelease = true; } return; }
        if (_placing is { } r)
        {
            if (_world.Craft(r, _place, Facing)) (_thrust, _placing) = (1, null);
            _waitRelease = true;
        }
        else if (_tool == Tool.Hammer)
        {
            if (_aimSpot is { } s) { if (_world.Build(s)) _thrust = 1; }
            else if (_aimTile is { Level: 0 } tile && _world.Repair(tile.Square)) _thrust = 1;
            _waitRelease = true;
        }
        else if (_tool == Tool.Spear) Strike(true);
        else if (_tool == Tool.Axe) Chop();
        else if (_tool == Tool.Shovel) Delve();
        else if (_tool == Tool.Rod)
        {
            if (_world.Fishing.State != LineState.In) { _world.Fishing.Pull(); (_kick, _waitRelease) = (1, true); }
        }
        else if (_tool == Tool.None)
        {
            var held = _world.Inventory.InHand;
            _waitRelease = true;
            if (held is { Empty: false, Item: Item.Bottle }) { if (_world.Dip((-_cam.GlobalBasis.Z).S())) _scoop = 1; }
            else if (held is { Empty: false, Item: Item.SeaWater }) _hud.Say(T("sea.salty"));
            else if (_world.Consume(_world.Inventory, _world.Inventory.Hand)) _bite = 1;
        }
        else if (_tool == Tool.Hook)
        {
            if (_world.Hook.State == HookState.Idle && (_world.Player.Swimming || _world.Shark.InReach || _world.LandLife.Threat)) Strike(false);
            else if (_world.Player.Ashore) _hud.Say(T("hook.ashore"));
        }
    }

    void Strike(bool spear)
    {
        if (_world.StrikeCooldown > 0) return;
        _thrust = 1;
        _waitRelease = true;
        _sounds.Play("thrust", -8);
        _world.Strike((-_cam.GlobalBasis.Z).S(), spear);
    }

    /// <summary>The blade needs an instant to come down: the wood answers then.</summary>
    void Chop()
    {
        if (_world.StrikeCooldown > 0) return;
        _swing = 1;
        _sounds.Play("thrust", -12);
        _world.Chop((-_cam.GlobalBasis.Z).S());
    }
    float _swing;
    (int tree, bool down)? _bitten;

    void Bitten(int tree, bool down)
    {
        _sounds.Play("chop", -3);
        _island.Shake(_world.Island.Id, tree);
        if (down) _sounds.Play("fell", 0);
        var (at, eyes) = (_world.Island.BarkAt(tree, 1.15f).G(), _cam.GlobalPosition);
        var toward = new Vector3(eyes.X - at.X, 0, eyes.Z - at.Z).Normalized();
        Splinters(at + toward * 0.2f, new Color(0.76f, 0.60f, 0.38f));
        _kick = Mathf.Max(_kick, 0.35f);
    }

    static Tool ToolOf(Pile p) => p.Empty ? Tool.None : p.Item switch
    {
        Item.Hook or Item.IronHook => Tool.Hook, Item.Spear or Item.IronSpear => Tool.Spear, Item.Hammer => Tool.Hammer, Item.Axe or Item.IronAxe => Tool.Axe, Item.Paddle => Tool.Paddle, Item.Rod => Tool.Rod, Item.Bow => Tool.Bow, Item.CatchNet => Tool.Net, Item.Shovel => Tool.Shovel, Item.Detector => Tool.Detector, _ => Tool.None,
    };

    void Hold(int square) { (_world.Inventory.Hand, _placing) = (square, null); TakeInHand(); }
    void Hold(Item item) { if (_world.Inventory.Grab(item)) Hold(_world.Inventory.Hand); }

    /// <summary>The bar decides what the hands do: after a key, a move in the bag, a broken tool.</summary>
    void TakeInHand()
    {
        var held = _world.Inventory.InHand;
        if (_inHand is { } was && held.Item == was.Item && held.Empty == was.Empty) return;
        // A hook or a line in the water comes back with the hands. Not at the start: a saved throw goes on.
        if (_inHand != null) { _world.Hook.Recall(); _world.Fishing.Pull(); }
        _inHand = held;
        _waitRelease = true;
        var tool = _tool = ToolOf(held);
        if (tool == Tool.Spear) _shaft.Iron = held.Item == Item.IronSpear;
        if (tool == Tool.Axe) _blade.Iron = held.Item == Item.IronAxe;
        if (tool == Tool.Hook) _claws.Bright = _hookWorld.Bright = held.Item == Item.IronHook;
        ShowHeld(tool is Tool.None or Tool.Net && !held.Empty ? held.Item : null);
    }
    Pile? _inHand;

    /// <summary>Somebody may walk away from the keyboard: the sharks would eat the raft meanwhile. Not for captures and tests.</summary>
    bool _attended;
    double _idle;
    int _written;
    const double Patience = 300;

    void Pause(bool on, bool save = true)
    {
        if (on == _paused) return;
        _paused = on;
        _hud.InventoryOpen = _hud.PiecesOpen = _hud.Chart.Visible = false;
        _placing = null;
        _menu.Open(on, _world.Mode);
        _waitRelease = true;
        if (!on) _settings.Save(); else if (save) SaveNow();
        FreeMouse(on);
    }

    void Bag(bool open)
    {
        _hud.InventoryOpen = open;
        _hud.PiecesOpen = false;
        _waitRelease = true;
        FreeMouse(open);
    }

    void OpenChart(bool open)
    {
        _hud.InventoryOpen = _hud.PiecesOpen = false;
        if (open) _hud.Chart.Open(_world); else _hud.Chart.Visible = false;
        _sounds.Play("leaves", -14);
        _waitRelease = true;
        FreeMouse(open);
    }

    void Pieces(bool open)
    {
        _hud.PiecesOpen = open;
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
        if (++_written % 30 == 0) _store?.Keep();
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

    void Escape()
    {
        if (_hud.Chart.Visible) OpenChart(false);
        else if (_hud.InventoryOpen) Bag(false);
        else if (_hud.PiecesOpen) Pieces(false);
        else if (_placing != null) _placing = null;
        else if (_paused && _menu.OnSettings) _menu.ShowSettings(false);
        else if (_paused && _menu.OnCopies) _menu.ShowCopies(false);
        else Pause(!_paused);
    }

    void OnAct(Act a)
    {
        if (a == Act.Map) { OpenChart(!_hud.Chart.Visible); return; }
        if (_hud.Chart.Visible) return;
        if (a == Act.Bag) { Bag(!_hud.InventoryOpen); return; }
        if (a == Act.Second && _hud.PiecesOpen) { Pieces(false); return; }
        if (a == Act.Use && _hud.InventoryOpen) { if (!_hud.UseHovered()) Bag(false); return; }
        if (!Playing) return;
        switch (a)
        {
            case Act.Main: Click(); break;
            case Act.Second:
                if (_placing != null) _placing = null;
                else if (_tool == Tool.Hammer) Pieces(true);
                else if (_tool == Tool.Hook) _world.Hook.Recall();
                break;
            case >= Act.Slot1 and <= Act.Slot10: Hold(a - Act.Slot1); break;
            case Act.Help: _hud.ToggleHelp(); break;
            case Act.Use: if (_world.Touch()) _grab = 1; break;
            case Act.Turn: _turn++; _spin = (Mathf.Floor(_spin / (Mathf.Pi / 4) + 0.01f) + 1) * Mathf.Pi / 4; break;
        }
    }

    // --- Loop -------------------------------------------------------------------------------------

    public override void _PhysicsProcess(double delta)
    {
        if (_paused) { _sounds.Reel(false, 0); return; }
        if (_attended && (_idle += delta) > Patience) { Pause(true); _hud.Say(T("pause.idle"), 30); return; }
        if ((_saveIn -= delta) <= 0) SaveNow();
        bool held = Keys.Held(Act.Main) && Playing && _world.Wheel == null;
        TakeInHand();
        _nockIn -= (float)delta;
        bool rod = _tool == Tool.Rod && _world.Fishing.State == LineState.In, bow = _tool == Tool.Bow && _nockIn <= 0 && _world.Archery.Nocked != null, net = _tool == Tool.Net && _nockIn <= 0;
        if (_tool != Tool.Hook && !rod && !bow && !net || !Playing || _world.Player.Swimming || _world.HandsFull || _placing != null) { _charging = false; _charge = 0; }
        if (!held) _waitRelease = false;
        bool press = held && !_waitRelease && _placing == null && !_world.HandsFull && (_tool == Tool.Hook && _world.Player.OnPlanks || (rod || bow || net) && !_world.Player.Swimming);
        bool reel = false;
        if (_args.ContainsKey("demo")) reel = Bot();
        else if (_world.Hook.State == HookState.Idle)
        {
            if (press) { _charging = true; _charge = Mathf.Min(1, _charge + (float)delta / (bow || net ? 0.85f : 1.1f)); }
            else if (_charging) Throw(_charge);
            if (_args.ContainsKey("draw")) StageThrow();
        }
        else reel = press && _world.Hook.State != HookState.Flying;

        var move = Vector2.Zero;
        bool up = false, dive = false;
        if (Playing)
        {
            if (Keys.Held(Act.Forward)) move.Y += 1;
            if (Keys.Held(Act.Back)) move.Y -= 1;
            if (Keys.Held(Act.Left)) move.X -= 1;
            if (Keys.Held(Act.Right)) move.X += 1;
            up = Keys.Held(Act.Up);
            dive = Keys.Held(Act.Dive);
        }
        var fwd = -_cam.GlobalBasis.Z;
        var flat = new N.Vector2(fwd.X, fwd.Z);
        if (Playing && _tool != Tool.Hammer && _placing == null && Keys.Held(Act.Turn)) _world.TurnSail(flat);
        if (held && !_waitRelease && _tool == Tool.Paddle && _world.Paddle(flat)) _thrust = 1;
        if (held && !_waitRelease && _tool == Tool.Axe && _world.TreeAhead(fwd.S()) != null) Chop();
        if (held && !_waitRelease && _tool == Tool.Shovel && _world.DigSite != null) Delve();
        Dismantle((float)delta);
        if (Automated && _args.ContainsKey("go")) move = new Vector2(0, 1);
        var (before, wasAt, high) = (_world.Player.OnRaft, _world.Player.Head, _world.Player.Feet.Y);
        bool work = Playing && Keys.Held(Act.Use) || Automated && _args.ContainsKey("work");
        float worked = _world.Work;
        _world.Step(new Intents(reel, new N.Vector2(fwd.X, fwd.Z), new N.Vector2(move.X, move.Y), fwd.Y, up, dive, work));
        WorkAway((float)delta, work && worked > 0.5f && _world.Work == 0);
        // After a catch or a landing, the click must be released before it can charge a new throw.
        if (_world.Hook.State == HookState.Idle && reel) _waitRelease = true;
        while (_world.Events.TryDequeue(out var e)) OnEvent(e);

        var player = _world.Player;
        bool strides = false;
        if (player.FallSpeed == 0 && _falling < -2.4f && !player.Swimming) _dip = Mathf.Min(1, -_falling / 5);
        _falling = player.FallSpeed;
        if (player.Ashore && player.FallSpeed == 0 && N.Vector3.Distance(wasAt, player.Head) > 0.015f)
        {
            float was = _step;
            _step += new Vector2(player.Head.X - wasAt.X, player.Head.Z - wasAt.Z).Length() / 1.45f;
            strides = true;
            if ((int)was != (int)_step) _sounds.Play(player.Ground.Y < 0.05f ? "wade" : _world.Island.Inland(player.Ground.X, player.Ground.Z) > 9 ? "leaves" : "sand", -20);
        }
        else if (player.Guest != null && player.FallSpeed == 0 && new Vector2(player.Head.X - wasAt.X, player.Head.Z - wasAt.Z).Length() is > 0.012f and var strode)
        {
            float was = _step;
            _step += strode / 1.25f;
            strides = true;
            if ((int)was != (int)_step) _sounds.Play("wood", -24);
        }
        else if (player.Carried && player.FallSpeed == 0 && move != Vector2.Zero && (player.Rungs != null ? Mathf.Abs(player.Feet.Y - high) : N.Vector2.Distance(before, player.OnRaft)) > 0.01f)
        {
            float was = _step;
            _step += player.Rungs != null ? Mathf.Abs(player.Feet.Y - high) / 0.52f : N.Vector2.Distance(before, player.OnRaft) / 1.25f; // a rung at a time
            strides = true;
            if ((int)was != (int)_step) _sounds.Play("wood", -26);
        }
        _striding = strides;
        _reeling = reel;
        _sounds.Reel(reel, Mathf.Min(1, _world.Hook.Caught.Count * 0.2f));
        _raft.Sync(_world, (float)_elapsed, _hud.Store);
        _strays.Sync(_world);
        _debris.Sync(_world);
        _shark.Sync(_world.Shark, (float)delta);
        Bleed(false);
        _animals.Sync(_world, (float)delta);
        _animals.SyncHerd(_world, _raft, _lap, (float)delta);
        _arrows.Sync(_world);
        if (player.Carried == _wasOff) ChangeElement();
        else if (player.Guest != _host) _eyeShift = _cam.GlobalPosition.DistanceTo(player.Eyes.G()) < 4 ? _cam.GlobalPosition - player.Eyes.G() : Vector3.Zero;
        _host = player.Guest;
        LandSounds((float)delta);
    }

    float _walk, _falling, _dip, _grab, _chip, _wasYaw;
    Stray? _host;
    readonly HashSet<long> _greeted = [];
    bool _striding;
    Vector2 _drag;

    /// <summary>Blows on the ore, in time, while the key is held. done: it has just given way.</summary>
    void WorkAway(float dt, bool done)
    {
        if (done) (_grab, _chip) = (1, 0);
        if (_world.Work <= 0) { _chip = 0.4f; return; }
        if ((_chip += dt) < 0.42f) return;
        _chip = 0;
        var r = _world.InReach();
        var item = r.Node?.Item ?? r.Find?.Item;
        bool soft = item is Item.Sand or Item.Clay || r.Place == IslandPlace.Treasure || r.Debris is { Shark: not null } || r.Beast != null || r.Kept != null, hard = item is Item.Stone or Item.MetalOre or Item.CopperOre or Item.Scrap;
        _thrust = 1;
        _sounds.Play(soft ? "sand" : hard ? "chip" : "wood", soft ? 0 : hard ? -9 : -12);
        if (!soft && !hard || _world.PlaceOf(r) is not { } at) return;
        Splinters(at.G(), item switch { Item.CopperOre => new Color(0.36f, 0.42f, 0.30f), Item.MetalOre => new Color(0.42f, 0.27f, 0.20f), Item.Scrap => new Color(0.40f, 0.30f, 0.22f), Item.Stone => new Color(0.45f, 0.44f, 0.42f), Item.Clay => new Color(0.55f, 0.33f, 0.22f), _ => new Color(0.80f, 0.72f, 0.56f) });
    }

    /// <summary>Bits thrown up by a blow.</summary>
    void Splinters(Vector3 at, Color tint)
    {
        ((StandardMaterial3D)((BoxMesh)_chips.DrawPass1).Material).AlbedoColor = tint;
        _chips.GlobalPosition = at;
        _chips.Restart();
    }

    /// <summary>Hold the key to take a piece apart: a slip must not cost a wall.</summary>
    void Dismantle(float dt)
    {
        bool on = Playing && _tool == Tool.Hammer && _placing == null && (_aimBuilt != null || _aimFixture != null) && Keys.Held(Act.Remove);
        _removing = on ? _removing + dt / 0.7f : 0;
        if (_removing < 1) return;
        _removing = -0.6f; // breath between two pieces
        if (_aimFixture != null ? _world.Dismantle(_aimFixture) : _world.Dismantle(_aimBuilt!.Value)) _thrust = 1;
    }

    float RaftYaw => _raft.Basis.GetEuler().Y;

    /// <summary>Birds in the trees, goats now and then.</summary>
    void LandSounds(float dt)
    {
        var at = _cam.GlobalPosition;
        float inland = _world.Island.Inland(at.X, at.Z);
        if ((_hoofIn -= dt) <= 0 && Boars.FirstOrDefault(a => a.State is AnimalState.Charge or AnimalState.Flee) is { } runner)
        {
            _hoofIn = 0.13f + GD.Randf() * 0.05f;
            _sounds.Play("hoof", -2 - runner.Position.G().DistanceTo(at) * 0.9f);
        }
        if ((_callIn -= dt) > 0) return;
        _callIn = 3 + GD.Randf() * 9;
        // Those of the raft are heard everywhere on it.
        if (_world.Herd.All.Count > 0 && _world.Herd.All[(int)(GD.Randi() % (uint)_world.Herd.All.Count)] is var one && GD.Randf() < (one.Hungry ? 0.7f : 0.3f) && Heard(one.Id) is { } off)
        {
            _sounds.Play(one.Kind == AnimalKind.Goat ? "goat" : "cluck", -11 - off);
            return;
        }
        if (inland < -30) return;
        if (_world.Fauna.Animals.Where(a => a.Kind == AnimalKind.Hen).Select(a => a.Position.G().DistanceTo(at)).DefaultIfEmpty(999).Min() is var hen and < 20 && GD.Randf() < 0.35f) { _sounds.Play("cluck", -10 - hen * 0.7f); return; }
        var goat = _world.Fauna.Animals.Where(a => a.Kind == AnimalKind.Goat).Select(a => a.Position.G().DistanceTo(at)).DefaultIfEmpty(999).Min();
        bool day = _world.IsDaylight;
        if (goat < 30 && GD.Randf() < 0.35f) _sounds.Play("goat", -8 - goat * 0.5f);
        else if (day) _sounds.Play(GD.Randf() < 0.3f ? "parrot" : "bird", -18 - Mathf.Clamp(-inland, 0, 30) * 0.5f);
        else _sounds.Play("cricket", -22 - Mathf.Clamp(-inland, 0, 30) * 0.5f);
    }
    float _callIn = 4, _hoofIn;
    bool _boarTold, _liftTold;
    /// <summary>How much quieter one of the raft's animals is from here. Null: too far.</summary>
    float? Heard(int id) => _world.Herd.All.Find(k => k.Id == id) is { } k && _cam.GlobalPosition.DistanceTo(AnimalsView.PlaceOf(_world, k)) is var d and < 30 ? d * 0.6f : null;
    IEnumerable<Animal> Boars => _world.Fauna.Animals.Where(a => a.Kind == AnimalKind.Boar && a.State != AnimalState.Away);

    /// <summary>Deck to water, to land, or back: the view keeps its direction, and the eyes glide to their new place.</summary>
    void ChangeElement()
    {
        _wasOff = !_world.Player.Carried;
        _yaw += _wasOff ? RaftYaw : -RaftYaw;
        _eyeShift = _cam.GlobalPosition - _world.Player.Eyes.G();
        if (_eyeShift.Length() > 4) _eyeShift = Vector3.Zero;
    }

    void Throw(float charge)
    {
        _charging = false;
        _charge = 0;
        if (_tool == Tool.Bow) { if (_world.Archery.Shoot((-_cam.GlobalBasis.Z).S(), charge)) (_hum, _nockIn) = (1, 0.55f); return; }
        if (_tool == Tool.Net) { if (_world.Archery.Cast((-_cam.GlobalBasis.Z).S(), charge)) (_kick, _nockIn) = (-0.6f, 0.6f); return; }
        if (_tool == Tool.Rod) { if (_world.Fishing.Cast((-_cam.GlobalBasis.Z).S(), charge)) { _sounds.Play("throw", -6); _kick = -0.6f; } return; }
        if (_world.Hook.Throw(_held.GlobalPosition.S(), (-_cam.GlobalBasis.Z).S(), charge)) { _sounds.Play("throw"); _kick = -1; }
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
            _pitch = Mathf.Lerp(_pitch, Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()), 0.08f);
            if (dist < 17 && Mathf.Abs(Mathf.AngleDifference(_yaw, Mathf.Atan2(-to.X, -to.Z))) < 0.03f) Throw(1);
        }
        return _world.Hook.State == HookState.InWater;
    }

    void OnEvent(GameEvent e)
    {
        switch (e.Kind)
        {
            case GameEventKind.SteppedAshore: _sounds.Play("wade", -8); if (_landedOn != _world.Island.Seed) _hud.Say(T(_world.Island.Wild ? "ev.SteppedAshoreWild" : "ev.SteppedAshore"), 6); _landedOn = _world.Island.Seed; return;
            case GameEventKind.ParrotFlew: if (_world.Player.Ashore) _sounds.Play("parrot", -14); return;
            case GameEventKind.Beached: _sounds.Play("wade", -2); _hud.Say(T("ev.Beached"), 6); return;
            case GameEventKind.LandAhead: _sounds.Play("gull", -8); if (_world.Sea.Find(_world.Sighted[e.Count]) is { } land) _hud.Say(T("ev.LandAhead", Chart.NameOf(land), Chart.Toward(land.Centre - new N.Vector2(_world.Raft.Position.X, _world.Raft.Position.Z))), 6); return;
            case GameEventKind.SpringDrunk: _sounds.Play("drink"); break;
            case GameEventKind.ChestOpened: _sounds.Play("wood", 0); break;
            case GameEventKind.Shovelled: _turned = e.Item; return;
            case GameEventKind.Unearthed: _sounds.Play("wood", -2); _hud.Say(T("unearthed." + (BuriedKind)e.Count), 6); return;
            case GameEventKind.TreasureFound: _sounds.Play("wood", 0); _sounds.Play("sand", 0); break;
            case GameEventKind.Dug: if (_delve > 0.9f) _turned = _world.EarthAt(_world.Island.Treasure); else _sounds.Play("sand", 2); return;
            case GameEventKind.GoalReached: _sounds.Play("gain", -6); _hud.Say(T("ev.GoalReached", T("done." + (Goal)e.Count)), 5); return;
            case GameEventKind.Slept: _hud.Blackout(); break;
            case GameEventKind.ArrowShot: _sounds.Play("bow", -4); return;
            case GameEventKind.ArrowStuck: _sounds.Play("thud", _world.Archery.Arrows.Where(a => a.Stuck).MinBy(a => a.Age) is { } last ? -5 - 0.7f * _cam.GlobalPosition.DistanceTo((last.Aboard ? _world.Raft.LocalToWorld(last.Position) : last.Position).G()) : -12); return;
            case GameEventKind.BoarWarns: _sounds.Play("snort", -4); if (_boarTold) return; _boarTold = true; break;
            case GameEventKind.BoarCharges: _sounds.Play("snort", 0); return;
            case GameEventKind.BoarHit or GameEventKind.BoarSlain:
                _sounds.Play("hit", -2);
                _sounds.Play("squeal", e.Kind == GameEventKind.BoarSlain ? -4 : -9);
                if (Boars.MaxBy(a => a.Wounds) is { } hurt) Splinters(hurt.Position.G() + Vector3.Up * 0.5f, new Color(0.24f, 0.13f, 0.09f));
                if (e.Kind == GameEventKind.BoarHit) return;
                break;
            case GameEventKind.Gored: _sounds.Play("hurt", 2); _hud.Hurt(); _kick = 2; return;
            case GameEventKind.NetThrown: _sounds.Play("net", -2); return;
            case GameEventKind.Snared: _sounds.Play("net", 0); _sounds.Play(_world.Fauna.Animals.Any(a => a is { Kind: AnimalKind.Hen, State: AnimalState.Snared, Timer: > LandLife.Holds - 1 }) ? "cluck" : "goat", -4); break;
            case GameEventKind.NetTorn: _sounds.Play("snap", -8); break;
            case GameEventKind.Lifted:
                if (_world.Herd.Arms is { } inArms) _sounds.Play(inArms.Kind == AnimalKind.Goat ? "goat" : "cluck", -6);
                if (_liftTold || !_world.Player.Ashore) return;
                _liftTold = true;
                break;
            case GameEventKind.SetDown: _sounds.Play("wood", -10); if (_world.Raft.All(Station.Pasture).Any() || !_world.Player.Aboard) return; break;
            case GameEventKind.MilkReady: if (Heard(e.Count) is { } goatAt) _sounds.Play("goat", -8 - goatAt); return;
            case GameEventKind.EggLaid: if (Heard(e.Count) is { } henAt) _sounds.Play("cluck", -4 - henAt); return;
            case GameEventKind.Watered: _sounds.Play("wade", -8); break;
            case GameEventKind.FireLit or GameEventKind.FireFed: _sounds.Play("throw", -4); break;
            case GameEventKind.GoatMilked: _sounds.Play("goat", -8); break;
            case GameEventKind.JournalRead: _sounds.Play("leaves", -6); _hud.Read(T("journal." + e.Count), T("journal.page", e.Count, Island.Pages)); return;
            case GameEventKind.HookSplash: _sounds.Play("splash", -10); return;
            case GameEventKind.Splash: _sounds.Play("splash", -4); return;
            case GameEventKind.ClimbedAboard: _sounds.Play("wood", -8); return;
            case GameEventKind.SpearMissed: return;
            case GameEventKind.TreeHit or GameEventKind.TreeFelled: _bitten = (e.Count, e.Kind == GameEventKind.TreeFelled); return;
            case GameEventKind.Paddled: _sounds.Play("splash", -14); return;
            case GameEventKind.HelmTaken or GameEventKind.HelmLeft: _sounds.Play("wood", -14); _tellWheel = _elapsed + 7; return;
            case GameEventKind.Throttled: _sounds.Play("chip", -12); _tellWheel = _elapsed + 3.5; return;
            case GameEventKind.Stoked: _sounds.Play("wood", -6); break;
            case GameEventKind.SailSet or GameEventKind.SailFurled: _sounds.Play("throw", -4); break;
            case GameEventKind.AnchorDown: _sounds.Play("splash", -4); break;
            case GameEventKind.AnchorUp or GameEventKind.MeltStarted or GameEventKind.MeltDone or GameEventKind.Removed: _sounds.Play("wood", -6); break;
            case GameEventKind.SharkBites: _sounds.Play("bite", -3); _kick = 0.5f; return;
            case GameEventKind.SharkHit or GameEventKind.SharkWounded: _sounds.Play("hit", 0); Bleed(true); break;
            case GameEventKind.SharkSlain: _sounds.Play("hit", 2); _sounds.Play("splash", 0); Bleed(true); break;
            case GameEventKind.SharkComes or GameEventKind.SharkStalks: _sounds.Play("dread", 0); break;
            case GameEventKind.TileLost: _sounds.Play("snap", 0); break;
            case GameEventKind.CacheOpened: _sounds.Play("wood", 0); break;
            case GameEventKind.CameAboard: _sounds.Play("wood", -6); if (_world.Player.Guest is { } old && _greeted.Add(old.Id)) _hud.Say(T("stray." + old.Kind), 6); return;
            case GameEventKind.StashOpened: _sounds.Play("wood", 0); return;
            case GameEventKind.LogRead: _sounds.Play("leaves", -6); _hud.Read(T($"log.{(StrayKind)e.Count}.{1 + ((_world.Player.Guest?.Id ?? 0) >> 8 ^ (_world.Player.Guest?.Id ?? 0) >> 28 ^ (_world.Player.Guest?.Id ?? 0) >> 47) % 3}"), T("log.foot")); return;
            case GameEventKind.WhalePasses: _sounds.Play("whale", 0); break;
            case GameEventKind.SharkLost: break;
            case GameEventKind.Stung: _sounds.Play("hurt", -6); _hud.Hurt(); _kick = 0.6f; break;
            case GameEventKind.PlayerBitten: _sounds.Play("hurt", 2); _hud.Hurt(); _kick = 2; break;
            case GameEventKind.RayLeapt or GameEventKind.Drowning: break;
            case GameEventKind.GullStole or GameEventKind.GullTamed or GameEventKind.GullFed or GameEventKind.GullOnCrops or GameEventKind.GullAteCrop: _sounds.Play("gull", -4); break;
            case GameEventKind.HookCaught: _sounds.Play("catch", -2); _kick = 0.6f; return;
            case GameEventKind.HookOnDeck: _sounds.Play("wood", -4); return;
            case GameEventKind.Built or GameEventKind.Crafted or GameEventKind.CrateOpened or GameEventKind.BarrelOpened or GameEventKind.Repaired: _sounds.Play("wood"); break;
            case GameEventKind.LineCast: _sounds.Play("splash", -18); return;
            case GameEventKind.LineIn: return;
            case GameEventKind.FishBites: _sounds.Play("splash", -6); break;
            case GameEventKind.FishGone: break;
            case GameEventKind.FishCaught: _sounds.Play("catch", -4); return;
            case GameEventKind.DeskOpened: Bag(true); _hud.Studying = true; return;
            case GameEventKind.PotOpened: Bag(true); _hud.ButtonOf(Recipe.GardenSoup); return;
            case GameEventKind.Invigorated: _sounds.Play("gain", -8); _hud.Say(T("ev.Invigorated." + (Perk)e.Count, (int)(Recipes.PerkSeconds / 60)), 6); return;
            case GameEventKind.ChestUsed:
                if (_world.InReach().Fixture is not { Store: { } store } chest) return;
                Bag(true);
                _hud.OpenChest(store, T("recipe." + Recipes.Of(chest.Station)));
                _sounds.Play("wood", -4);
                return;
            case GameEventKind.Thrown: _sounds.Play("splash", -8); return;
            case GameEventKind.ToolBroke: _sounds.Play("snap", -2); _hud.Say(T("ev.ToolBroke", T("item." + e.Item!.Value))); return;
            case GameEventKind.BagFull: if (_elapsed < _fullTold) return; _fullTold = _elapsed + 2.5; _sounds.Play("wood", -10); break;
            case GameEventKind.Studied: _sounds.Play("wood", -8); return;
            case GameEventKind.Learned: _sounds.Play("gain", -4); _hud.Say(T("ev.Learned", T("recipe." + e.Recipe)), 6); return;
            case GameEventKind.BaitThrown: _sounds.Play("throw", -2); break;
            case GameEventKind.Cooked or GameEventKind.Grown or GameEventKind.CookStarted or GameEventKind.Planted: _sounds.Play("wood", -8); break;
            case GameEventKind.Drank or GameEventKind.Ate: _sounds.Play("drink"); break;
            case GameEventKind.Fainted: _hud.Blackout(); break;
            case GameEventKind.SharkArrives: _sounds.Play("dread", -6); break;
            case GameEventKind.Collected: _sounds.Play("gain", -10); _hud.Gained(e.Item!.Value, e.Count); return;
            case GameEventKind.NetCaught: _sounds.Play("splash", -16); return;
            case GameEventKind.NetFull: _sounds.Play("splash", -12); break;
            case GameEventKind.GullGift: _sounds.Play("gain", -10); _hud.Gained(e.Item!.Value, e.Count, T("feed.gull")); break;
            case GameEventKind.StillReady or GameEventKind.Purified: _sounds.Play("gain", -10); break;
            case GameEventKind.BottleFilled: _sounds.Play("wade", -6); return;
        }
        // The sea has names: which shark, which whale.
        if (e.Kind is GameEventKind.SharkArrives or GameEventKind.SharkComes or GameEventKind.SharkStalks or GameEventKind.SharkWounded or GameEventKind.SharkSlain or GameEventKind.SharkFlees or GameEventKind.SharkLost or GameEventKind.TileLost or GameEventKind.PlayerBitten)
        {
            string who = T((e.Kind == GameEventKind.SharkArrives ? "a.shark." : "shark.") + _world.Shark.Kind);
            _hud.Say(T("ev." + e.Kind, who), 4.5);
            return;
        }
        if (e.Kind == GameEventKind.WhalePasses) { _hud.Say(T("whale." + _world.Fauna.Animals.First(a => a.Kind == AnimalKind.Whale).Whale), 6); return; }
        _hud.Say(e.Item is { } item ? T("ev." + e.Kind, e.Count, T("item." + item)) : T("ev." + e.Kind));
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        float dt = (float)delta;
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        MoveCamera(dt);
        DrawHook(dt);
        DrawTools(dt);
        Aim();
        UpdateWeather(dt);
        if (_settings.AutoScale && !_paused && !Automated) _pace.Watch(GetViewport(), dt);
        (_hintAt, _hud.Cut) = (null, 0);
        string hint = _hud.AnyOpen ? "" : Hint();
        Vector2? thing = _hintAt is { } seen && !_cam.IsPositionBehind(seen.G()) ? _cam.UnprojectPosition(seen.G()) : null;
        _hud.Refresh(_world, hint, thing, _charging ? _charge : Mathf.Max(0, _removing), _sure, delta);
        var ahead = -_cam.GlobalBasis.Z;
        _hud.Compass.Refresh(_world, new(ahead.X, ahead.Z));
        _lastScript = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        if (_frames.Count > 0) _scripts += _lastScript;
        Automation(delta);
        if (_args.ContainsKey("selftest") && !_testing) { _testing = true; SelfTest(); }
    }

    /// <summary>The gait: one step per unit of _step, lowest when the foot lands. Returns the shift of the eyes; the hands follow, a little late.</summary>
    Vector3 Gait(float dt, out float roll, out float nod)
    {
        _walk = Mathf.Lerp(_walk, _striding ? 1 : 0, 1 - Mathf.Exp(-dt * 9));
        _dip = Mathf.MoveToward(_dip, 0, dt * 3.2f);
        float k = _walk * _settings.Bob, fall = Mathf.Sin(_dip * Mathf.Pi) * 0.09f * _settings.Bob;
        float side = Mathf.Sin(_step * Mathf.Pi), down = Mathf.Cos(_step * Mathf.Tau);
        (roll, nod) = (-side * 0.012f * k, -down * 0.006f * k - fall * 0.35f);
        // Turning the head leaves the hands behind for an instant.
        float turn = Mathf.AngleDifference(_wasYaw, _yaw) / Mathf.Max(dt, 0.001f);
        _wasYaw = _yaw;
        _drag = _drag.Lerp(new Vector2(Mathf.Clamp(turn * 0.010f, -0.035f, 0.035f), 0), 1 - Mathf.Exp(-dt * 10));
        float late = (_step - 0.12f) * Mathf.Pi, breath = Mathf.Sin((float)_elapsed * 1.5f) * 0.003f;
        _hands.Position = new Vector3(Mathf.Sin(late) * 0.026f * _walk + _drag.X, -Mathf.Cos(late * 2) * 0.018f * _walk + breath - fall * 0.5f, Mathf.Sin(late) * 0.012f * _walk);
        _hands.Rotation = new Vector3(0, _drag.X * 0.8f, Mathf.Sin(late) * 0.018f * _walk);
        return new Vector3(side * 0.034f * k, -down * 0.046f * k - fall, 0);
    }

    void MoveCamera(float dt)
    {
        var gait = Gait(dt, out float roll, out float nod);
        var player = _world.Player;
        bool look = (Playing && Keys.Held(Act.Look) || Automated && _args.ContainsKey("look")) && _world.HasTool(Recipe.Spyglass) && !player.Swimming;
        _cam.Fov = Mathf.Lerp(_cam.Fov, look ? 15 : _settings.Fov, 1 - Mathf.Exp(-dt * 14));
        if (!look && _settings.Fov - _cam.Fov < 0.1f) _cam.Fov = _settings.Fov;
        _hud.Looking = look && _cam.Fov < _settings.Fov * 0.5f;
        _kick = Mathf.MoveToward(_kick, 0, dt * 4);
        _eyeShift = _eyeShift.Lerp(Vector3.Zero, 1 - Mathf.Exp(-dt * 9));
        if (player.Swimming)
        {
            float sway = Mathf.Sin((float)_elapsed * 1.1f) * 0.025f * _settings.Roll;
            _body.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _yaw) * new Basis(Vector3.Back, sway), player.Head.G() + _eyeShift);
            _cam.Position = Vector3.Zero;
        }
        else if (!player.Carried)
        {
            _body.GlobalTransform = new Transform3D(new Basis(Vector3.Up, _yaw), player.Head.G() + _eyeShift);
            _cam.Position = gait;
        }
        else
        {
            // The body keeps itself mostly upright: only part of the raft tilt reaches the camera.
            var tilt = _raft.Quaternion;
            var yawOnly = new Quaternion(Vector3.Up, RaftYaw);
            var stance = new Basis(yawOnly.Slerp(tilt, _settings.Roll));
            _body.GlobalTransform = new Transform3D(stance * new Basis(Vector3.Up, _yaw), _raft.GlobalTransform * player.Feet.G() + _eyeShift);
            _cam.Position = new Vector3(0, EyeHeight, 0) + gait;
        }
        _cam.Rotation = new Vector3(_pitch - _kick * 0.035f + nod, 0, roll);
        if (Automated && _args.ContainsKey("eye")) LookOver();
    }

    void DrawHook(float dt)
    {
        var hook = _world.Hook;
        // While the arm goes back, a mark on the water shows where the claws will fall.
        bool aiming = _charging && _tool == Tool.Hook;
        _sure = false;
        if (aiming)
        {
            var (landing, _, target) = hook.Aim(_held.GlobalPosition.S(), (-_cam.GlobalBasis.Z).S(), _charge);
            _sure = target != null;
            _mark.Put(landing.G(), _sure, dt);
        }
        _mark.Visible = aiming && _settings.ThrowMark;
        bool outside = hook.State != HookState.Idle;
        _held.Visible = !outside && _tool == Tool.Hook && !BareHands;
        // Charging lifts the hook over the shoulder; the throw snaps it forward.
        _held.Position = new Vector3(0.27f + _charge * 0.05f, -0.24f - _kick * 0.05f + _charge * 0.10f, -0.52f + _charge * 0.16f);
        _held.RotationDegrees = new Vector3(-20 + _charge * 42, 0, 12 - _charge * 8);
        _ropeRight.Visible = _ropeLeft.Visible = outside;
        _hookWorld.Visible = outside;
        _rope.Visible = outside;
        if (!outside) return;
        // Hand over hand while reeling.
        if (_reeling) _pull += dt * 8;
        float swing = Mathf.Sin(_pull);
        var right = new Vector3(0.15f, -0.25f - Mathf.Max(0, Mathf.Cos(_pull)) * 0.03f, -0.50f + swing * 0.09f);
        var left = new Vector3(-0.02f, -0.30f - Mathf.Max(0, -Mathf.Cos(_pull)) * 0.03f, -0.40f - swing * 0.09f);
        var hand = _cam.GlobalTransform * (right.Z < left.Z ? right : left);
        var rear = _cam.GlobalTransform * (right.Z < left.Z ? left : right);
        var p = hook.Position.G() + (hook.Caught.Count > 0 ? Vector3.Up * 0.12f : Vector3.Zero);
        var away = (p - hand).Normalized();
        _hookWorld.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, away)), p);
        var aim = (_cam.GlobalBasis.Inverse() * away).Normalized();
        aim = new Vector3(Mathf.Clamp(aim.X, -0.5f, 0.5f), Mathf.Clamp(aim.Y, -0.35f, 0.35f), Mathf.Min(aim.Z, -0.6f)).Normalized();
        var lateral = (Vector3.Right - aim * aim.X).Normalized();
        var grip = new Basis(lateral, aim, lateral.Cross(aim));
        _ropeRight.Transform = new Transform3D(grip, right);
        _ropeLeft.Transform = new Transform3D(grip, left);
        _rope.Draw(rear, hand, p - away * 0.2f, hook.State == HookState.Flying ? 0.5f : _reeling ? 0.85f : 0.25f, (float)_elapsed);
    }

    void DrawTools(float dt)
    {
        _thrust = Mathf.MoveToward(_thrust, 0, dt / 0.42f);
        float go = Mathf.Sin(Mathf.Pow(1 - _thrust, 0.6f) * Mathf.Pi) * (_thrust > 0 ? 1 : 0);
        _hands.Visible = _placing == null && _world.Wheel == null && !_args.ContainsKey("eye"); // they are busy with what is being put down
        _lap.Visible = _world.HandsFull;
        _spear.Visible = _tool == Tool.Spear && !_world.HandsFull;
        _spear.Position = new Vector3(0.26f - go * 0.10f, -0.22f + go * 0.03f, -0.30f - go * 0.55f);
        _spear.RotationDegrees = new Vector3(-84, 8 - go * 6, 0);
        _hammer.Visible = _tool == Tool.Hammer && !BareHands;
        _hammer.Position = new Vector3(0.27f - go * 0.08f, -0.24f, -0.50f - go * 0.10f);
        _hammer.RotationDegrees = new Vector3(-12 - go * 62, 0, 10);
        // The axe goes back over the shoulder, comes down across, stays a moment in the wood.
        _swing = Mathf.MoveToward(_swing, 0, dt / 0.56f);
        float s = 1 - _swing, bite = _swing == 0 ? 0 : s < 0.2f ? -0.55f * Mathf.SmoothStep(0, 0.2f, s) : s < 0.34f ? Mathf.Lerp(-0.55f, 1, Mathf.Pow((s - 0.2f) / 0.14f, 1.6f)) : 1 - Mathf.SmoothStep(0.46f, 1, s);
        if (_bitten is { } cut && s >= 0.34f) { _bitten = null; Bitten(cut.tree, cut.down); }
        _axe.Visible = _tool == Tool.Axe && !BareHands;
        _axe.Position = new Vector3(0.29f - bite * 0.13f, -0.25f + Mathf.Abs(bite) * 0.03f, -0.50f - bite * 0.12f);
        _axe.RotationDegrees = new Vector3(-10 - bite * 48, 8 + bite * 34, 6 + bite * 22);
        // The stroke: reach forward, pull back beside the hip.
        _paddle.Visible = _tool == Tool.Paddle && !BareHands;
        float pull = _thrust > 0 ? Mathf.Sin((1 - _thrust) * Mathf.Tau) : 0;
        _paddle.Position = new Vector3(0.30f, -0.16f - go * 0.16f, -0.52f - pull * 0.16f);
        _paddle.RotationDegrees = new Vector3(18 + pull * 38, 0, 24 - go * 18);
        DrawRod(dt);
        DrawBow(dt);
        DrawDig(dt);
        DrawSwim(dt, go);
        if (_tool == Tool.Hook && go > 0) _held.Position += new Vector3(-0.05f, 0.02f, -0.30f) * go;
        // To the mouth and back.
        _bite = Mathf.MoveToward(_bite, 0, dt / 0.5f);
        float up = Mathf.Sin(_bite * Mathf.Pi);
        _scoop = Mathf.MoveToward(_scoop, 0, dt / 0.6f);
        float down = Mathf.Sin(_scoop * Mathf.Pi);
        if (_morsel == null) return;
        _morsel.Visible = !BareHands;
        // A net goes back over the shoulder before it is thrown.
        float back = _tool == Tool.Net ? _charge : 0;
        _morsel.Position = new Vector3(0.24f - up * 0.20f - down * 0.10f + back * 0.08f, -0.23f + up * 0.10f - down * 0.16f + back * 0.13f, -0.46f + up * 0.14f - down * 0.24f + back * 0.16f);
        _morsel.RotationDegrees = new Vector3(up * 25 - down * 70, 0, 6);
    }

    float _bite, _scoop;
    Node3D? _morsel;
    /// <summary>Food, drink or material held in the fist.</summary>
    void ShowHeld(Item? item)
    {
        _morsel?.QueueFree();
        _morsel = null;
        if (item is not { } i) return;
        _hands.AddChild(_morsel = new Node3D());
        var model = Hud.ItemModel(i);
        _morsel.AddChild(model);
        var box = Hud.Bounds(model, Transform3D.Identity) ?? new Aabb(Vector3.Zero, Vector3.One);
        // Things lie on the palm. A net hangs from the fist.
        bool hangs = i == Item.CatchNet;
        float k = (hangs ? 0.30f : 0.15f) / box.GetLongestAxisSize();
        (model.Scale, model.Position) = (model.Scale * k, (hangs ? new Vector3(-0.012f, 0.045f, -0.02f) : new Vector3(0, 0.012f, -0.012f)) - (box.GetCenter() - model.Position + Vector3.Up * box.Size.Y * (hangs ? 0.5f : -0.5f)) * k);
        _morsel.AddChild(new ArmModel(1, new Vector3(0.22f, -0.62f, 0.75f), 0.022f) { Position = new Vector3(0, -0.02f, 0) });
    }

    /// <summary>In the water, only the spear is of use: the hands swim. With an animal in the arms, nothing is.</summary>
    bool BareHands => _world.HandsFull || _world.Player.Swimming && _tool != Tool.Spear;
    Node3D _lap = null!;
    readonly Node3D[] _swimmers = new Node3D[2];
    float _strokes, _effort;

    /// <summary>Breaststroke: glide, sweep outward, gather under the chest, reach forward. At rest, the hands only keep afloat.</summary>
    void DrawSwim(float dt, float punch)
    {
        if (_swimmers[0] == null) for (int i = 0; i < 2; i++) _cam.AddChild(_swimmers[i] = new OpenHandModel(i * 2 - 1));
        float speed = _world.Player.Velocity.Length();
        _effort = Mathf.MoveToward(_effort, Mathf.SmoothStep(0.25f, 1.1f, speed), dt * 2.5f);
        _strokes = (_strokes + dt * Mathf.Lerp(0.30f, 0.36f + speed * 0.12f, _effort)) % 1;
        Vector3[] way = [new(0.075f, -0.17f, -0.60f), new(0.10f, -0.17f, -0.62f), new(0.40f, -0.20f, -0.50f), new(0.33f, -0.27f, -0.36f), new(0.10f, -0.29f, -0.36f)];
        float at = _strokes * way.Length;
        int k = (int)at;
        Vector3 P(int i) => way[(i + way.Length) % way.Length];
        var stroke = P(k).CubicInterpolate(P(k + 1), P(k - 1), P(k + 2), at - k);
        float calm = _strokes * Mathf.Tau;
        var rest = new Vector3(0.27f + 0.06f * Mathf.Sin(calm), -0.27f + 0.012f * Mathf.Cos(calm * 2), -0.46f + 0.03f * Mathf.Cos(calm));
        var wrist = rest.Lerp(stroke, _effort);
        // The palms push outward during the sweep.
        float roll = Mathf.Lerp(0.25f * Mathf.Cos(calm), 0.9f * Mathf.SmoothStep(0.10f, 0.40f, wrist.X), _effort);
        _grab = Mathf.MoveToward(_grab, 0, dt / 0.45f);
        float take = Mathf.Sin(Mathf.Pow(1 - _grab, 0.7f) * Mathf.Pi) * (_grab > 0 ? 1 : 0);
        for (int i = 0; i < 2; i++)
        {
            float side = i * 2 - 1;
            _swimmers[i].Visible = !_world.HandsFull && (BareHands || i == 0 && _grab > 0);
            var hand = new Vector3(wrist.X * side, wrist.Y, wrist.Z) + (i == 1 ? new Vector3(-0.08f, 0.05f, -0.22f) * punch : Vector3.Zero);
            // The left hand reaches out and brings back what was picked.
            if (i == 0 && _grab > 0) hand = (BareHands ? hand : new Vector3(-0.30f, -0.55f, -0.20f)).Lerp(new Vector3(-0.05f, -0.15f, -0.66f), take);
            var elbow = new Vector3(0.27f * side, -0.40f, 0.02f);
            _swimmers[i].Transform = new Transform3D(Basis.LookingAt(hand - elbow) * new Basis(Vector3.Back, -roll * side), hand);
        }
    }

    Node3D _bow = null!, _fingers = null!;
    BowModel _string = null!;
    ArrowsView _arrows = null!;
    float _hum, _nockIn;

    /// <summary>The bow comes up to the eye as the string goes back.</summary>
    void DrawBow(float dt)
    {
        _bow.Visible = _tool == Tool.Bow && !BareHands;
        if (!_bow.Visible) return;
        _hum = Mathf.MoveToward(_hum, 0, dt / 0.35f);
        float pull = Mathf.Sin(_charge * Mathf.Pi / 2), tremble = _charge >= 1 ? Mathf.Sin((float)_elapsed * 23) * 0.0012f : 0;
        var arrow = _nockIn > 0 ? null : _world.Archery.Nocked;
        _string.Bend(pull, arrow, _hum);
        _bow.Position = new Vector3(-0.155f + pull * 0.060f, -0.175f + pull * 0.050f + tremble, -0.62f - pull * 0.03f + _hum * 0.03f);
        _bow.RotationDegrees = new Vector3(-_hum * 4, -4 + pull * 2.5f, -20 + pull * 7);
        // The other hand fetches the next arrow behind the back.
        float away = Mathf.Sin(Mathf.Clamp(_nockIn / 0.55f, 0, 1) * Mathf.Pi);
        _fingers.Position = _string.Nock + new Vector3(0.10f, -0.26f, 0.34f) * away;
    }

    void DrawRod(float dt)
    {
        var fish = _world.Fishing;
        bool have = _tool == Tool.Rod, outside = have && fish.State != LineState.In;
        _rod.Visible = have && !_world.Player.Swimming;
        float bite = fish.State == LineState.Biting ? 1 : 0, lift = _tool == Tool.Rod ? _charge : 0;
        _rod.Position = new Vector3(0.27f, -0.26f + Mathf.Max(0, _kick) * 0.06f, -0.46f);
        _rod.RotationDegrees = new Vector3(-38 + lift * 62 + Mathf.Max(0, _kick) * 26 - bite * (7 + Mathf.Sin((float)_elapsed * 34) * 2), 0, 6);
        _line.Visible = _float.Visible = outside && _rod.Visible;
        if (!_line.Visible) return;
        _float.Position = fish.Float.G();
        _float.Rotation = new Vector3(Mathf.Sin((float)_elapsed * 1.7f) * 0.15f, 0, Mathf.Cos((float)_elapsed * 1.3f) * 0.15f + bite * 0.6f);
        var tip = _rod.GlobalTransform * new Vector3(0, 1.75f, -0.14f);
        _line.Draw(_rod.GlobalTransform * new Vector3(0, 1.05f, -0.04f), tip, _float.Position + Vector3.Up * 0.08f, bite > 0 ? 1 : 0.35f, 0);
    }

    /// <summary>What the hammer would act on: floor underfoot by the view ray, places and pieces by the rules of the sim.</summary>
    void Aim()
    {
        (_aimTile, _aimSpot, _aimBuilt, _aimFixture, _fits) = (null, null, null, null, false);
        var inv = _raft.GlobalTransform.AffineInverse();
        var o = inv * _cam.GlobalPosition;
        var d = (inv.Basis * -_cam.GlobalBasis.Z).Normalized();
        var raft = _world.Raft;
        if ((_tool == Tool.Hammer || _placing != null) && _world.Player.Aboard && !_hud.AnyOpen)
        {
            int level = Mathf.RoundToInt(_world.Player.Feet.Y / Raft.Storey);
            float floor = level * Raft.Storey;
            if (d.Y < -0.05f && o + d * ((floor - o.Y) / d.Y) is var hit && hit.DistanceTo(o) < 5 && new Cell(Square.FromLocal(hit.X, hit.Z), level) is var cell && raft.TileAt(cell) != null) _aimTile = cell;
            _ahead = Enumerable.Range(0, 4).MaxBy(s => Raft.Normal(s).X * d.X + Raft.Normal(s).Y * d.Z);
            if (_placing is { } what)
            {
                var thing = Recipes.Places(what);
                _heading = Mathf.Atan2(d.Z, d.X);
                _spinFor = Playing && Keys.Held(Act.Turn) ? _spinFor + (float)GetProcessDeltaTime() : 0;
                if (_spinFor > 0.3f) _spin += (float)GetProcessDeltaTime() * 2.2f;
                _place = raft.Settle(thing, raft.AimFloor(thing, _world.Player.Feet, o.S(), d.S()), Facing);
                _fits = raft.CanStand(thing, _place, Facing);
            }
            else
            {
                bool hurt = _aimTile is { Level: 0 } t && raft.Tiles[t.Square].Health < 99;
                if (!hurt) _aimSpot = raft.AimFree(_piece, (_ahead + _turn) % 4, o.S(), d.S());
                _aimBuilt = raft.AimBuilt(o.S(), d.S());
                _aimFixture = raft.Seen(o.S(), d.S(), 4.2f)?.what;
            }
        }
        DrawGhost();
    }

    void DrawGhost()
    {
        var station = _placing is { } r ? Recipes.Places(r) : Station.None;
        bool show = station != Station.None ? _world.Player.Aboard && !_hud.AnyOpen : _aimSpot != null;
        bool slope = station == Station.None && _piece == Piece.Slope && show;
        string of = station != Station.None ? "station " + station : slope ? $"slope {_aimSpot} {_world.Raft.Roofs.Count}" : "piece " + _piece;
        if (show && of != _ghostOf)
        {
            _ghost?.QueueFree();
            _raft.AddChild(_ghost = Props.Ghost(station != Station.None ? Props.Station(station) : slope ? RaftView.Slope(_world.Raft, _aimSpot!.Value.Cell, _aimSpot.Value.Cell) : Props.Piece(_piece), _ghostMat));
            _ghostOf = of;
        }
        if (_ghost == null) return;
        _ghost.Visible = show;
        if (!show) return;
        bool ok;
        if (station != Station.None)
        {
            _ghost.Position = _place.G();
            _ghost.Rotation = new Vector3(0, station switch { Station.Streamer or Station.Flag => 0, Station.Sail => -_world.Raft.SailTurnFor(_world.Wind.Direction), _ => -Facing }, 0);
            ok = _fits && _world.Affords(Recipes.Cost(_placing!.Value));
        }
        else
        {
            _ghost.Transform = RaftView.Place(_aimSpot!.Value);
            ok = _world.Affords(Recipes.Cost(_piece));
        }
        _ghostMat.AlbedoColor = ok ? new Color(0.95f, 0.68f, 0.2f, 0.5f) : new Color(0.85f, 0.25f, 0.2f, 0.4f);
    }

    N.Vector3? _hintAt;
    /// <summary>The verb fits the work: ore is mined, clay is dug.</summary>
    string Gather(Item i) => T(i switch { Item.MetalOre or Item.CopperOre or Item.Stone => "hint.mine", Item.Clay or Item.Sand => "hint.dig", Item.Scrap => "hint.pry", _ => "hint.grab" }, T("item." + i).ToLowerInvariant());

    string Hint()
    {
        if (_world.Wheel != null) return WheelHint();
        if (_world.Player.CanClimb) return T("hint.climb");
        if (_world.Player.Beside != null) return T("hint.board");
        if ((_tool == Tool.Hammer || _placing != null) && _world.Player.Aboard) return HammerHint();
        if (_tool == Tool.Rod && !_world.Player.Swimming)
        {
            if (_world.Fishing.State == LineState.Biting) return T("rod.bite");
            if (_world.Fishing.State == LineState.Waiting) return T("rod.wait");
        }
        if (_world.TreeAhead((-_cam.GlobalBasis.Z).S()) is { } trunk)
        {
            (_hintAt, _hud.Cut) = (_world.Island.BarkAt(trunk, 1.35f), _world.Island.CutOf(trunk));
            return T("hint.chop", T(trunk >= Island.TreeId ? "tree.jungle" : "tree.palm"));
        }
        if (DigHint() is { } dig) return dig;
        var held = _world.Inventory.InHand;
        if (held is { Empty: false, Item: Item.Bottle } && !_world.Player.Swimming && _world.CanDip((-_cam.GlobalBasis.Z).S())) return T("bottle.fill");
        var r = _world.InReach();
        _hintAt = _world.PlaceOf(r);
        if (_world.Herd.Arms is { } held2) return _world.Player.Swimming ? T("herd.swim") : T(_world.Player.Ashore ? "herd.free" : "herd.down", NameOf(held2));
        if (r.Kept is { } kept) return KeptHint(kept);
        if (r.Beast is { } wild && Herd.Lets(wild) && !_world.LandLife.WillEat(wild)) return T("herd.lift", T("beast." + wild.Kind));
        if (r.Beast is { Kind: AnimalKind.Boar }) return T("hint.carve", T("beast.boar"));
        if (r.Beast is { } beast) return beast.Kind == AnimalKind.Goat ? T("hint.goat", T("item." + _world.LandLife.GoatFood).ToLowerInvariant()) : T("hint.crab");
        if (r.Place == IslandPlace.Fire) return FireHint();
        if (r.Place == IslandPlace.Bed) return T(_world.IsBedtime ? "bed.sleep" : "bed.early");
        if (r.Place == IslandPlace.Treasure) return _world.HasPaddle || _world.Inventory[Item.Shovel] > 0 ? T("hint.Treasure", _world.Island.Digs) : T("dig.none");
        if (r.Place != IslandPlace.None) return T("hint." + r.Place);
        if (r.Find is { } find) return Gather(find.Item);
        if (r.Gull != null) return T("hint.gull", r.Gull.Fed);
        if (r.Fixture is { } thing) return StationHint(thing);
        if (r.Net is { } net) return T("net.empty", _world.Raft.Tiles[net].Caught.Count, Tile.NetRoom);
        if (r.Cache is { } cache) return T(_world.HoardOf(cache) is var (_, hoard) ? "hint.stash." + hoard.What : "hint.cache");
        if (r.Node is { } node) return Gather(node.Item);
        var debris = r.Debris;
        if (debris is { Shark: { } dead }) return T("hint.carve", T("shark." + dead).ToLowerInvariant());
        return debris != null ? T(debris.Kind == DebrisKind.SunkBarrel ? "hint.pry" : "hint.grab", T("debris." + debris.Kind)) : "";
    }

    string HammerHint()
    {
        if (_placing is { } r) return T("place.hint", T("recipe." + r).ToLowerInvariant()) + "\n" + Hud.CostText(_world, Recipes.Cost(r), "  ");
        if (_aimSpot == null && _aimTile is { Level: 0 } t && _world.Raft.Tiles[t.Square].Health < 99) return T("build.repair", (int)_world.Raft.Tiles[t.Square].Health);
        string text = T(_aimSpot != null ? "build.new" : "build.none", T("piece." + _piece)) + "   " + Hud.CostText(_world, Recipes.Cost(_piece), "  ");
        if (_piece == Piece.Stairs) text += "\n" + T("build.turn");
        if (_aimFixture is { } thing) return text + "\n" + T("build.takeback", T("recipe." + Recipes.Of(thing.Station)).ToLowerInvariant());
        return _aimBuilt is { } b && _world.Raft.CanRemove(b) ? text + "\n" + T("build.remove", T("piece." + b.Piece).ToLowerInvariant()) : text;
    }

    /// <summary>Each animal of the raft has a name, always the same.</summary>
    static string NameOf(Kept k) { var all = T("names." + k.Kind).Split('|'); return all[k.Id % all.Length]; }

    string KeptHint(Kept k)
    {
        string name = NameOf(k);
        if (k.Milky) return T("herd.milk", name);
        string lift = T("herd.lift", name);
        if (!k.Hungry) return lift + "\n" + T(k.Due == null ? "herd.fine" : k.Kind == AnimalKind.Goat ? "herd.soonmilk" : "herd.soonegg");
        bool grass = _world.Raft.All(Station.Pasture).Any(f => f.Jobs.Any(j => j.Done));
        return lift + "\n" + T(grass ? "herd.seeks" : "herd.hungry");
    }

    double _tellWheel = 7;
    /// <summary>At the wheel: what the lever says, and the keys.</summary>
    string WheelHint()
    {
        // The dial says the rest: the words leave the sea in sight.
        if (_elapsed > _tellWheel) return "";
        var raft = _world.Raft;
        string now = raft.All(Station.Engine).Any() ? T(raft.Throttle != 0 && raft.Lit == 0 ? "helm.cold" : "helm.speed." + raft.Throttle) : T(raft.SailPush(_world.Wind) != null ? "helm.sails" : "helm.drift");
        return now + "\n" + T("helm.keys");
    }

    string FireHint()
    {
        if (_world.Island.Burning <= 0) return T("fire.light");
        return _world.NextFor(Station.Grill) is { } raw ? T("fire.cook", T("item." + raw).ToLowerInvariant()) : T("fire.feed", Mathf.CeilToInt(_world.Island.Burning / 60));
    }

    string StationHint(Fixture tile)
    {
        switch (tile.Station)
        {
            case Station.SolarStill:
                return tile.StillWater >= 1 ? T(_world.Inventory[Item.Bottle] > 0 ? "still.ready" : "still.bottle", (int)tile.StillWater) : _world.IsDaylight ? T("still.wait", (int)(tile.StillWater * 100)) : T("still.night");
            case Station.Anchor: return T(tile.Open ? "anchor.up" : "anchor.down");
            case Station.Desk: return T("desk.open");
            case Station.Crate or Station.Chest or Station.Trunk: return T("chest.open", T("recipe." + Recipes.Of(tile.Station)).ToLowerInvariant());
            case Station.Hammock or Station.Bed: return T(_world.IsBedtime ? "bed.sleep" : "bed.early");
            case Station.Scarecrow: return "";
            case Station.Pasture:
                int bare = tile.Jobs.Count(j => j.What == null), ripe = tile.Jobs.Count(j => j.Done);
                return bare > 0 ? T(_world.Inventory[Item.Water] > 0 ? "pasture.water" : "pasture.dry") : ripe == tile.Jobs.Count ? T("pasture.full") : T("pasture.wait", Mathf.CeilToInt(tile.Jobs.Where(j => j.Busy).Max(j => j.Left)));
            case Station.Helm: return T("helm.take");
            case Station.Engine:
                int planks = Mathf.CeilToInt(tile.Fuel / Fixture.PlankSeconds);
                return T(planks >= Fixture.FireboxRoom ? "engine.full" : "engine.stoke", planks, Fixture.FireboxRoom) + (_world.Raft.Helm == null ? "\n" + T("engine.nohelm") : "");
            case Station.Smelter or Station.Purifier or Station.Grill or Station.Planter or Station.Plot or Station.Pot:
                string kind = (tile.Station == Station.Plot ? Station.Planter : tile.Station).ToString().ToLowerInvariant();
                if (tile.Jobs.FirstOrDefault(j => j.Done) is { What: { } done }) return T("smelter.ready", T("item." + (tile.Station == Station.Pot ? done : Recipes.Turns(tile.Station)[done])).ToLowerInvariant());
                string wait = tile.Working ? T(kind + ".wait", Mathf.CeilToInt(tile.Jobs.Where(j => j.Busy).Min(j => j.Left))) : "";
                if (tile.Jobs.All(j => j.What != null)) return wait;
                string start = tile.Station == Station.Pot ? T("pot.start") : _world.NextFor(tile.Station) is { } raw ? T(kind + ".start", T("item." + raw).ToLowerInvariant()) : wait == "" ? T(kind + ".empty") : "";
                return start == "" || wait == "" ? start + wait : start + "\n" + wait;
            default:
                if (!tile.Open) return T("sail.set");
                float d = N.Vector2.Dot(_world.Raft.SailDirection(tile), _world.Wind.Direction);
                return T(d > 0.75f ? "sail.behind" : d > 0.05f ? "sail.across" : "sail.against") + "\n" + T("sail.use");
        }
    }
}
