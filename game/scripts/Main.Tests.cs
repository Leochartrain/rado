using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;
using N = System.Numerics;

namespace Rado.Client;

/// <summary>Captures, benchmark and self-test (tools/capture.ps1, tools/check.ps1).</summary>
public partial class Main
{
    /// <summary>--hide=sea,seabed,raft,debris,shadow,msaa: what does each part cost?</summary>
    void HideForBench()
    {
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), _args.ContainsKey("bench"));
        var off = _args.GetValueOrDefault("hide", "").Split(',');
        _sea.Visible = !off.Contains("sea");
        _seabed.Visible = !off.Contains("seabed");
        _raft.Visible = !off.Contains("raft");
        _debris.Visible = !off.Contains("debris");
        if (off.Contains("shadow")) _sun.ShadowEnabled = false;
        if (off.Contains("msaa")) GetViewport().Msaa3D = Viewport.Msaa.Disabled;
        if (off.Contains("glow")) _env.GlowEnabled = false;
        if (off.Contains("hud")) _hud.Visible = false;
    }

    /// <summary>Puts the game in the state asked on the command line.</summary>
    void SetUpScene()
    {
        if (_args.TryGetValue("weather", out var kind)) _world.StageWeather(Enum.Parse<WeatherKind>(kind));
        if (_args.ContainsKey("swim")) _world.StageSwimmer(ArgF("swim", 0), ArgF("away", 3));
        // --dive=x,z,above and --wreck=angle,distance,above (the first wreck, camera to be aimed with --yaw).
        float[] F(string k) => _args[k].Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        if (_args.ContainsKey("dive")) { var d = F("dive"); _world.StageDive(d[0], d[1], d[2]); }
        if (_args.ContainsKey("wreck"))
        {
            var (d, w) = (F("wreck"), _world.Wrecks.InCell(0, 0)!);
            float a = Mathf.DegToRad(d[0]);
            _world.StageDive(w.Position.X + Mathf.Sin(a) * d[1], w.Position.Z + Mathf.Cos(a) * d[1], d[2]);
            GD.Print($"wreck {w.Position} standing={w.Standing} mast={w.Mast}");
        }
        if (_args.ContainsKey("hold")) // inside the hull: a place in the ship's own axes, looking toward the stern
        {
            var (d, p) = (F("hold"), _world.Wrecks.InCell(0, 0)!.Parts[0]);
            var (at, to) = (p.ToWorld(new N.Vector3(d[0], d[1], d[2])), p.ToWorld(new N.Vector3(d[0] - 1, d[1], d[2])));
            _world.StageDive(at.X, at.Z, at.Y - Rado.Sim.Sea.Seabed.HeightAt(at.X, at.Z));
            _yaw = Mathf.Atan2(at.X - to.X, at.Z - to.Z);
        }
        if (_args.ContainsKey("wild")) _world.StageWild(Enum.TryParse<IslandKind>(_args["wild"], out var land) ? land : default);
        if (_args.ContainsKey("island")) { var d = F("island"); _world.StageIsland(d[0], d[1]); }
        if (_args.ContainsKey("lagoon")) { var c = _world.Island.Centre; _world.StageDive(c.X, c.Y, ArgF("lagoon", 1.5f)); }
        if (_args.ContainsKey("seen")) _world.StageOffshore(ArgF("seen", 100));
        if (_args.ContainsKey("tree")) StageTree();
        // --buried=Suitcase:2 (with --wild): before a box of that kind, two strokes already given.
        if (_args.TryGetValue("buried", out var box))
        {
            var m = box.Split(':');
            var to = N.Vector3.Normalize(_world.StageBuried(Enum.Parse<BuriedKind>(m[0]), m.Length > 1 ? m[1].ToInt() : 0) - _world.Player.Head);
            (_yaw, _pitch) = (Mathf.Atan2(-to.X, -to.Z), Mathf.Asin(to.Y) + Mathf.DegToRad(ArgF("over", 14)));
            // --since=0.2: the shovel struck that long before the picture.
            if (_args.ContainsKey("since")) GetTree().CreateTimer(ArgF("at", 3) - ArgF("since", 0.3f)).Timeout += Delve;
        }
        if (_args.ContainsKey("sizes")) foreach (var s in Enum.GetValues<Station>().Where(s => s != Station.None)) { var b = Hud.Bounds(Props.Station(s), Transform3D.Identity)!.Value; GD.Print($"SIZE {s} x {b.Position.X:0.00} {b.End.X:0.00} y {b.Position.Y:0.00} {b.End.Y:0.00} z {b.Position.Z:0.00} {b.End.Z:0.00}"); }
        if (_args.ContainsKey("beast")) _stageBeast = _args["beast"];
        if (_args.ContainsKey("bag")) StageBag();
        if (_args.ContainsKey("gear")) { _world.StageRiches(40); _world.LearnAll(); foreach (var r in new[] { Recipe.Flippers, Recipe.AirFlask, Recipe.DiveLamp, Recipe.Compass, Recipe.Spyglass }) _world.Craft(r); foreach (var i in new[] { Item.Flippers, Item.AirFlask, Item.DiveLamp }) _world.Worn.Add(i); }
        if (_args.ContainsKey("whale")) _world.StageBig(AnimalKind.Whale, _world.Player.Head + new N.Vector3(-6, ArgF("up", 1.5f), -13), new N.Vector3(2.4f, 0, 0.1f), Enum.TryParse<WhaleKind>(_args["whale"], out var big) ? big : default);
        if (_args.ContainsKey("turtle")) _world.StageBig(AnimalKind.Turtle, _world.Player.Head + new N.Vector3(-1.2f, -0.3f, -3.0f), new N.Vector3(0.9f, 0, -0.5f));
        // --near=Boar:Warn:3: one of them so many metres in front of whoever stands on the island.
        if (_args.TryGetValue("near", out var mood)) GetTree().CreateTimer(ArgF("at", 3) - ArgF("since", 0.4f)).Timeout += () =>
        {
            var m = mood.Split(':');
            var way = -_cam.GlobalBasis.Z;
            var one = _world.StageBeast(Enum.Parse<AnimalKind>(m[0]), new(way.X, way.Z), m[2].ToFloat(), Enum.Parse<AnimalState>(m[1]));
            if (one.State == AnimalState.Charge) one.Timer = 2;
        };
        // --arms=Goat: one of them carried.
        if (_args.TryGetValue("arms", out var carried)) _world.StageArms(Enum.Parse<AnimalKind>(carried));
        if (_args.TryGetValue("portrait", out var who)) GetTree().CreateTimer(ArgF("at", 3) - 0.35).Timeout += () => _world.StagePortrait(Enum.Parse<SharkKind>(who), (_cam.GlobalTransform * (_args.ContainsKey("below") ? new Vector3(-0.5f, -0.5f, -2.6f) : new Vector3(-0.6f, 0.1f, -3.4f))).S(), (_cam.GlobalBasis * (_args.ContainsKey("face") ? new Vector3(0.45f, -0.25f, 0.86f) : new Vector3(0.94f, 0, 0.34f))).S());
        if (_args.ContainsKey("shark")) _world.StageShark(Enum.TryParse<SharkKind>(_args["shark"], out var sort) ? sort : default);
        if (_args.TryGetValue("slain", out var slain)) _world.StageSlain(Enum.TryParse<SharkKind>(slain, out var dead) ? dead : default);
        if (_args.ContainsKey("animals")) _world.StageAnimals();
    }

    /// <summary>--eye=-6:4:7 [--eyeto=2:1:0]: the raft seen from a point beside it, in raft metres, to judge its looks.</summary>
    void LookOver()
    {
        Vector3 Of(string name, string or) { var p = _args.GetValueOrDefault(name, or).Split(':'); return _raft.GlobalTransform * new Vector3(p[0].ToFloat(), p[1].ToFloat(), p[2].ToFloat()); }
        _cam.LookAtFromPosition(Of("eye", ""), Of("eyeto", "1:1:0"), Vector3.Up);
    }

    /// <summary>"Chair", or "Chair@1:0.4" in squares from the first one, or "Chair@1:0:180" turned, or "Vase@1:0:0:0.4" so high.</summary>
    void Place(string what)
    {
        var part = what.Split('@', ':');
        float At(int k) => part.Length > k ? part[k].ToFloat() : 0;
        var recipe = Enum.Parse<Recipe>(part[0]);
        float turn = Mathf.DegToRad(At(3));
        if (part.Length < 3) { _world.Craft(recipe); return; }
        var at = _world.Raft.Settle(Recipes.Places(recipe), new N.Vector3(At(1) * Square.Side, At(4), At(2) * Square.Side), turn);
        if (!_world.Craft(recipe, at, turn)) GD.Print($"NO ROOM for {what}");
    }

    /// <summary>--busy[=FishStew]: every machine at work, the pot on that dish.</summary>
    void StageWork()
    {
        foreach (var f in _world.Raft.Fixtures)
            for (int k = 0; k < f.Jobs.Count; k++)
                switch (f.Station)
                {
                    case Station.Grill: f.Jobs[k].Start(k == 0 ? Item.Fish : Item.SharkMeat, k == 0 ? 12 : 0); break;
                    case Station.Plot: f.Jobs[k].Start(k == 0 ? Item.Potato : k == 1 ? Item.Beet : Item.Potato, k * 90); break;
                    case Station.Planter: f.Jobs[k].Start(Item.Beet, 30); break;
                    case Station.Pot: f.Jobs[k].Start(Enum.TryParse<Item>(_args["busy"], out var dish) ? dish : Item.GardenSoup, 30); break;
                    case Station.Purifier: f.Jobs[k].Start(Item.SeaWater, 20); break;
                    case Station.Smelter: f.Jobs[k].Start(Item.MetalOre, 20); break;
                }
    }

    /// <summary>A house with its porch, under one thatched roof, and a lookout with its ladder.</summary>
    void StageHut()
    {
        _world.StageRiches(900);
        void B(Piece p, int q, int r, int level = 0, int side = 0) => _world.Build(new Spot(p, new Square(q, r), level, side));
        for (int ring = 0; ring < 9; ring++) for (int q = -1; q <= 5; q++) for (int r = -1; r <= 3; r++) B(Piece.Foundation, q, r);
        for (int q = 1; q <= 3; q++) { B(q == 2 ? Piece.Window : Piece.Wall, q, -1, 0, 1); B(q == 2 ? Piece.Door : Piece.Window, q, 1, 0, 3); }
        for (int r = -1; r <= 1; r++) { B(r == 0 ? Piece.Window : Piece.Wall, 1, r, 0, 2); B(r == 0 ? Piece.Window : Piece.Wall, 3, r, 0, 0); }
        for (int q = 1; q <= 3; q++) B(Piece.Posts, q, 2, 0, 3);
        for (int ring = 0; ring < 3; ring++) for (int q = 1; q <= 3; q++) for (int r = -1; r <= 2; r++) B(Piece.Slope, q, r, 1);
        B(Piece.Posts, -1, 0, 0, 1); B(Piece.Posts, -1, 0, 0, 3); B(Piece.Floor, -1, 0, 1); B(Piece.Ladder, 0, 0, 0, 2); B(Piece.Slope, -1, 0, 2);
        foreach (int side in new[] { 1, 2, 3 }) B(Piece.HalfWall, -1, 0, 1, side);
    }

    /// <summary>A two-storey raft with everything on it, for captures and benchmarks.</summary>
    void StageBase()
    {
        _world.StageRiches(900);
        void B(Piece p, int q, int r, int level = 0, int side = 0) => _world.Build(new Spot(p, new Square(q, r), level, side));
        for (int ring = 0; ring < 8; ring++) for (int q = -2; q <= 4; q++) for (int r = -2; r <= 2; r++) B(Piece.Foundation, q, r);
        // A cabin on the far side, its upper floor with a railing, a roofed corner and stairs outside.
        for (int q = 2; q <= 4; q++)
        {
            B(Piece.Wall, q, -2, 0, 1); B(q == 3 ? Piece.Door : Piece.Window, q, -1, 0, 3);
        }
        foreach (int r in new[] { -2, -1 }) { B(Piece.Window, 4, r, 0, 0); B(Piece.Wall, 2, r, 0, 2); }
        for (int q = 2; q <= 4; q++) foreach (int r in new[] { -2, -1 }) B(Piece.Floor, q, r, 1);
        foreach (int r in new[] { -2, -1 }) B(Piece.HalfWall, 4, r, 1, 0);
        for (int q = 2; q <= 4; q++) { B(q == 2 ? Piece.LowWall : Piece.Posts, q, -2, 1, 1); B(q == 2 ? Piece.HalfWall : Piece.Posts, q, -1, 1, 3); }
        B(Piece.LowWall, 2, -2, 1, 2);
        B(Piece.Stairs, 1, -1, 0, 0);
        foreach (int q in new[] { 3, 4 }) foreach (int r in new[] { -2, -1 }) B(Piece.Slope, q, r, 2);
        for (int r = 0; r <= 2; r++) B(r == 1 ? Piece.Gate : Piece.HalfWall, 4, r, 0, 0);
        foreach (int r in new[] { 0, 1 }) B(Piece.Armor, -2, r);
        for (int r = -1; r <= 1; r++)
        {
            B(Piece.Net, -3, r);
            for (int k = 0; k < 4 + r * 3; k++) _world.Raft.Tiles[new Square(-3, r)].Caught.Add((DebrisKind)(k * 5 % 7 % 4));
        }
        Fixture S(Recipe what, int q, int r, int level = 0, float turn = 0)
        {
            float a = turn * Mathf.Pi / 2;
            var station = Recipes.Places(what);
            _world.Craft(what, _world.Raft.Settle(station, Raft.Middle(new(new Square(q, r), level)) + new N.Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Fixture.Lean(station), a), a);
            return _world.Raft.Fixtures[^1];
        }
        S(Recipe.Sail, 0, 0); S(Recipe.Streamer, -1, -2); S(Recipe.Anchor, -2, 2); S(Recipe.Smelter, 1, 1); S(Recipe.Lantern, 2, -2, 1);
        S(Recipe.Desk, 0, -2); S(Recipe.Grill, 1, 2); S(Recipe.Planter, 0, 2); S(Recipe.Planter, -1, 2);
        S(Recipe.Bed, 4, -2, 0, -1); S(Recipe.Cupboard, 2, -2, 0, -1); S(Recipe.Rug, 3, -2); S(Recipe.Clock, 4, -1, 0, 0); S(Recipe.Shelf, 2, -1, 0, 2);
        S(Recipe.Rocker, 4, -1, 1, 1); S(Recipe.PottedPlant, 4, -2, 1); S(Recipe.Table, 3, 1); S(Recipe.Chair, 2, 1, 0, 2); S(Recipe.Bench, 3, 2, 0, 1); S(Recipe.OilLamp, 4, 2); S(Recipe.Vase, 4, 0); S(Recipe.Flag, -2, -2);
        foreach (var grill in _world.Raft.All(Station.Grill)) { grill.Jobs[0].Start(Item.Fish, 20); grill.Jobs[1].Start(Item.Crab, 0); }
        var beds = _world.Raft.All(Station.Planter).ToList();
        beds[0].Jobs[0].Start(_args.ContainsKey("fruit") ? Item.Coconut : Item.Potato, 60);
        beds[1].Jobs[0].Start(_args.ContainsKey("fruit") ? Item.Banana : Item.Beet, 0);
        foreach (var sail in _world.Raft.All(Station.Sail)) sail.Open = true;
        foreach (var anchor in _world.Raft.All(Station.Anchor)) anchor.Open = _args.ContainsKey("anchored");
        if (_args.ContainsKey("q")) { var at = new Square((int)ArgF("q", 0), (int)ArgF("r", 0)).ToLocal(); _world.StagePlayer(new N.Vector3(at.X, ArgF("level", 0) * Raft.Storey, at.Y)); }
    }

    /// <summary>For captures: a bag after two days at sea.</summary>
    void StageBag()
    {
        var bag = _world.Inventory;
        foreach (var (item, n, wear) in new[] { (Item.Spear, 1, 0.45f), (Item.Rod, 1, 0.8f), (Item.Paddle, 1, 0), (Item.Water, 3, 0), (Item.GrilledFish, 2, 0), (Item.Compass, 1, 0), (Item.Plank, 34, 0), (Item.Plastic, 17, 0), (Item.Leaf, 26, 0), (Item.Rope, 12, 0), (Item.Scrap, 9, 0), (Item.Nail, 14, 0), (Item.Clay, 7, 0), (Item.Sand, 11, 0), (Item.MetalOre, 4, 0), (Item.Beet, 2, 0) }) bag.Add(item, n, wear);
        if (!_args.ContainsKey("pack")) return;
        _world.Worn.Add(Item.Backpack); _world.Worn.Add(Item.Flippers);
        foreach (var (item, n) in new[] { (Item.Glass, 5), (Item.CopperIngot, 3), (Item.Gear, 1), (Item.Seaweed, 13) }) bag.Add(item, n);
    }

    /// <summary>--tree=2003: a step away from a trunk (from 3000 on, in the jungle). --cut=4 --since=0.9: that many strokes, the last one that long before the picture.</summary>
    void StageTree()
    {
        int tree = (int)ArgF("tree", Island.PalmId + 3), cut = (int)ArgF("cut", 0);
        _world.StageTree(tree);
        var to = (_world.Island.BarkAt(tree, 1.2f) - _world.Player.Head).G();
        void Look() => _yaw = Mathf.Atan2(-to.X, -to.Z);
        GetTree().CreateTimer(0.1).Timeout += Look;
        for (int k = 0; k < cut; k++) GetTree().CreateTimer(ArgF("at", 3) - ArgF("since", 1) - (cut - 1 - k) * 0.66).Timeout += Chop;
    }

    /// <summary>For captures: the arm drawn back, by as much as --draw says, at the nearest thing afloat with --at.</summary>
    void StageThrow()
    {
        (_charging, _charge) = (true, ArgF("draw", 1));
        if (!_args.ContainsKey("at")) return;
        var eyes = _world.Player.Eyes;
        var to = (_world.Debris.Where(d => d.Rise == 0 && N.Vector3.Distance(d.Position, eyes) > 5).MinBy(d => N.Vector3.Distance(d.Position, eyes))!.Position - eyes).G();
        _yaw = Mathf.Atan2(-to.X, -to.Z) - RaftYaw;
        _pitch = Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
    }

    string? _stageBeast;
    /// <summary>For captures: the player beside an animal or a place of the island, looking at it.</summary>
    void StageBeast()
    {
        N.Vector3 at = _stageBeast switch
        {
            "Hut" => _world.Island.Fire, "Chest" => _world.Island.Chest, "Treasure" => _world.Island.Treasure, "Journal" => _world.Island.Journal, "Spring" => _world.Island.Spring, "Ship" => _world.Island.Ship.Position,
            _ when Enum.TryParse<FindKind>(_stageBeast, out var kind) => _world.Island.Finds.First(f => f.Kind == kind).Position,
            _ => _world.Fauna.Animals.FirstOrDefault(a => a.Kind.ToString() == _stageBeast)?.Position ?? default,
        };
        if (at == default) return;
        _stageBeast = null;
        float a = Mathf.DegToRad(ArgF("from", 0)) + _world.Island.Turn, d = ArgF("away", 3);
        var p = _world.Island.Collide(new N.Vector2(at.X + Mathf.Cos(a) * d, at.Z + Mathf.Sin(a) * d), 0.3f);
        _world.StageAt(p);
        _yaw = Mathf.Atan2(p.X - at.X, p.Y - at.Z);
        if (_args.ContainsKey("paddle")) _world.Craft(Recipe.Paddle);
        for (int k = (int)ArgF("use", _args.ContainsKey("use") ? 1 : 0); k > 0; k--) _world.Use();
        if (_args.ContainsKey("lit")) _world.StageFire();
    }

    double _scripts, _lastScript;
    int _probe = -1;
    double _probeIn, _probeSum;
    int _probeCount;
    /// <summary>--probe: hides each thing in turn and prints what the graphics card saves.</summary>
    void Probe(double delta)
    {
        var view = GetViewport();
        Action<bool> With(params Material[] mats) => v => { foreach (var n in _island.FindChildren("*", "GeometryInstance3D", true, false).Cast<GeometryInstance3D>().Where(n => mats.Contains(n.MaterialOverride))) n.Transparency = v ? 0 : 1; };
        (string name, Action<bool> show)[] parts =
        [
            ("all", _ => { }), ("sea", v => _sea.Visible = v), ("seabed", v => _seabed.Visible = v), ("reef", v => _reef.Visible = v), ("wrecks", v => _wrecks.Visible = v), ("islands", v => _island.Visible = v),
            ("grass", With(Plants.Grass)), ("palms", With(Plants.PalmLeaves)), ("ferns", With(Plants.Fern, Plants.Calathea, Plants.Sorrel, Plants.Arum)), ("canopy", With(Plants.Canopy)), ("bananas", With(Plants.BananaLeaves)),
            ("raft", v => _raft.Visible = v), ("debris", v => _debris.Visible = v), ("life", v => _shoals.Visible = _animals.Visible = _shark.Visible = v), ("hands", v => _hands.Visible = v), ("hud", v => _hud.Visible = v),
            ("shadow", v => _sun.ShadowEnabled = v), ("glow", v => _env.GlowEnabled = v), ("msaa", v => view.Msaa3D = v ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled), ("sky", v => _env.BackgroundMode = v ? Godot.Environment.BGMode.Sky : Godot.Environment.BGMode.Color),
            ("halfres", v => view.Scaling3DScale = v ? 1 : 0.5f), ("all", _ => { }),
        ];
        if (_probe < 0) { _probe = 0; parts[0].show(false); }
        _probeIn += delta;
        if (_probeIn > 0.7) { _probeSum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view.GetViewportRid()); _probeCount++; }
        if (_probeIn < 1.7) return;
        GD.Print($"PROBE without {parts[_probe].name}: {_probeSum / _probeCount:F2} ms");
        parts[_probe].show(true);
        (_probeIn, _probeSum, _probeCount) = (0, 0, 0);
        if (++_probe == parts.Length) GetTree().Quit(); else parts[_probe].show(false);
    }

    void Automation(double delta)
    {
        if (_args.ContainsKey("probe") && _elapsed > 4) { Probe(delta); return; }
        if (_stageBeast != null && _elapsed > ArgF("at", 3) - 1.2f) StageBeast();
        // --tow=metres per second,degrees: a voyage past the islands, to catch what makes the game stumble.
        if (_args.TryGetValue("tow", out var tow) && _elapsed > 4)
        {
            var d = tow.Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _world.Tow(new N.Vector2(Mathf.Cos(Mathf.DegToRad(d[1])), Mathf.Sin(Mathf.DegToRad(d[1]))) * d[0] * (float)delta);
            if (delta > 0.020) GD.Print($"SLOW {delta * 1000:F0} ms at {_elapsed:F1} s, script {_lastScript:F1} ms, isle {Vector2.Zero.DistanceTo(new Vector2(_world.Island.Centre.X - _world.Raft.Position.X, _world.Island.Centre.Y - _world.Raft.Position.Z)):F0} m");
        }
        if (_args.TryGetValue("bench", out _) && _elapsed > 4)
        {
            _frames.Add(delta * 1000);
            if (_elapsed > 4 + ArgF("bench", 15))
            {
                var f = _frames.Order().ToArray();
                GD.Print($"BENCH cpu_ms={RenderingServer.GetFrameSetupTimeCpu() + RenderingServer.ViewportGetMeasuredRenderTimeCpu(GetViewport().GetViewportRid()):F2} script_ms={_scripts / f.Length:F2} gpu_ms={RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()):F2} fps_avg={1000 / f.Average():F1} p99_ms={f[(int)(f.Length * 0.99)]:F2} max_ms={f[^1]:F2} " +
                    $"process_ms={Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:F2} physics_ms={Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000:F2} nodes={Performance.GetMonitor(Performance.Monitor.ObjectNodeCount)} draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} vram_mb={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:F0} ram_mb={OS.GetStaticMemoryUsage() / 1048576} " +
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
        try { await PlayAll(); }
        catch (Exception e) { GD.PrintErr($"SELFTEST FAIL {e}"); GetTree().Quit(3); }
    }

    async System.Threading.Tasks.Task PlayAll()
    {
        int failures = 0;
        async System.Threading.Tasks.Task Wait(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
        void Check(string name, bool ok) { GD.Print($"SELFTEST {(ok ? "ok  " : "FAIL")} {name}"); if (!ok) failures++; }
        void ClickAt(MouseButton b, bool down, Vector2 at) => Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = b, Pressed = down, Position = at, GlobalPosition = at });
        void Click(MouseButton b, bool down) => ClickAt(b, down, GetViewport().GetVisibleRect().Size / 2);
        void Hold(Key k, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Keycode = k, Pressed = down });
        async System.Threading.Tasks.Task Tap(Key k) { Hold(k, true); await Wait(0.05); Hold(k, false); await Wait(0.1); }
        async System.Threading.Tasks.Task Press(Control c)
        {
            var at = GetViewport().GetFinalTransform() * (c.GetGlobalTransformWithCanvas() * (c.Size / 2)); // window pixels
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Wait(0.05);
            ClickAt(MouseButton.Left, true, at); await Wait(0.05); ClickAt(MouseButton.Left, false, at); await Wait(0.1);
        }
        // The bag: the bar by its keys, squares by the mouse.
        var bag = _world.Inventory;
        async System.Threading.Tasks.Task Take(Item i) => await Tap(Key.Key0 + (Enumerable.Range(0, Inventory.BarRoom).First(s => bag.At(s) is { Empty: false } p && p.Item == i) + 1) % 10);
        async System.Threading.Tasks.Task Over(Vector2 on)
        {
            var at = GetViewport().GetFinalTransform() * on;
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = Input.GetMouseButtonMask() });
            await Wait(0.05);
        }
        Vector2 Middle(Control c) => c.GetGlobalTransformWithCanvas() * (c.Size / 2);
        async System.Threading.Tasks.Task Drag(Control from, Vector2 to, MouseButton with = MouseButton.Left, bool shift = false)
        {
            foreach (bool down in new[] { true, false })
            {
                var on = down ? Middle(from) : to;
                await Over(on);
                var at = GetViewport().GetFinalTransform() * on;
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = with, Pressed = down, Position = at, GlobalPosition = at, ShiftPressed = shift });
                await Wait(0.05);
            }
        }
        int Room(Func<Pile, bool> of) => Enumerable.Range(Inventory.BarRoom, Inventory.PocketRoom).First(s => of(bag.At(s)));

        await Wait(0.5);
        _pitch = 0.1f;
        Click(MouseButton.Left, true); await Wait(0.7);
        Check("holding the click charges the throw", _charge > 0.3f && _world.Hook.State == HookState.Idle);
        Click(MouseButton.Left, false); await Wait(0.15);
        Check("releasing throws the hook", _world.Hook.State == HookState.Flying);
        await Wait(3.2);
        Check("the hook lands", _world.Hook.State == HookState.InWater);
        Click(MouseButton.Right, true); Click(MouseButton.Right, false); await Wait(0.1);
        Check("right click recalls it", _world.Hook.State == HookState.Idle);
        Click(MouseButton.Left, true); await Wait(0.25); Click(MouseButton.Left, false); await Wait(2.5);
        Click(MouseButton.Left, true); await Wait(8);
        Check("holding reels it in without charging again", _world.Hook.State == HookState.Idle && _charge == 0);
        Click(MouseButton.Left, false);

        var player = _world.Player;
        var before = player.OnRaft;
        Hold(Key.S, true); await Wait(0.4); Hold(Key.S, false);
        Hold(Key.D, true); await Wait(0.4); Hold(Key.D, false);
        Check("walking moves the player and stays on deck", System.Numerics.Vector2.Distance(player.OnRaft, before) > 0.1f && !player.Swimming);

        float thirst = _world.Survival.Thirst;
        int tiles = _world.Raft.Tiles.Count;
        await Take(Item.Water);
        Check("a key of the bar takes the water in hand", _tool == Tool.None && bag.InHand.Item == Item.Water && _morsel != null);
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("clicking drinks it and the bottle stays", _world.Survival.Thirst > thirst && bag.InHand.Item == Item.Bottle);
        player.PutOnDeck(new Square(-1, 1).ToLocal());
        (_yaw, _pitch) = (Mathf.Pi / 2, -0.75f); await Wait(0.1);
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("clicking on the sea fills it", bag.InHand.Item == Item.SeaWater);
        await Take(Item.Hammer);
        _pitch = -0.75f;
        for (int i = 0; i < 40 && _aimSpot == null; i++) { _yaw += 0.16f; await Wait(0.03); }
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("the hammer then click places a tile", _world.Raft.Tiles.Count == tiles + 1);

        await Tap(Key.Tab);
        await Wait(0.2);
        Check("[Tab] opens the bag and frees the body", _hud.InventoryOpen && !Playing);
        await Press(_hud.ButtonOf(Recipe.Spear));
        Check("clicking makes the spear", _world.HasSpear);
        await Press(_hud.ButtonOf(Recipe.ReinforcedHook));
        Check("a recipe not studied yet cannot be made", !_world.Has(Item.IronHook));
        await Press(_hud.ButtonOf(Recipe.Rod));
        Check("clicking makes the rod", _world.HasTool(Recipe.Rod));
        float hunger = _world.Survival.Hunger;
        await Over(Middle(_hud.SlotOf(Item.Potato, bag)));
        await Tap(Key.E);
        Check("[E] over a potato eats it", _world.Survival.Hunger > hunger);
        // Moving things about.
        await Press(_hud.ButtonOf(Recipe.Rope)); await Press(_hud.ButtonOf(Recipe.Rope)); await Press(_hud.ButtonOf(Recipe.Rope));
        int ropeAt = Room(p => p.Item == Item.Rope && !p.Empty), free = Room(p => p.Empty), ropes = bag.At(ropeAt).Count;
        await Drag(_hud.SlotAt(bag, ropeAt), Middle(_hud.SlotAt(bag, free)));
        Check("dragging moves a pile", bag.At(free) is { Item: Item.Rope } p1 && p1.Count == ropes && bag.At(ropeAt).Empty);
        await Drag(_hud.SlotAt(bag, free), Middle(_hud.SlotAt(bag, free)), MouseButton.Right);
        await Press(_hud.SlotAt(bag, ropeAt));
        Check("right click then click moves half of it", ropes == 3 && bag.At(ropeAt).Count == 2 && bag.At(free).Count == 1);
        await Drag(_hud.SlotAt(bag, ropeAt), Middle(_hud.SlotAt(bag, ropeAt)), shift: true);
        Check("[Maj] and click sends it to the bar", bag.At(ropeAt).Empty && Enumerable.Range(0, Inventory.BarRoom).Any(s => bag.At(s) is { Item: Item.Rope, Count: 2 }));
        int adrift = _world.Debris.Count(d => d.Kind == DebrisKind.Bundle);
        await Drag(_hud.SlotAt(bag, free), new Vector2(GetViewport().GetVisibleRect().Size.X / 2 + 60, 60));
        Check("letting go outside throws it overboard", bag.At(free).Empty && _world.Debris.Count(d => d.Kind == DebrisKind.Bundle) == adrift + 1);
        await Press(_hud.ButtonOf(Recipe.Backpack));
        Check("a new backpack goes straight on the back", _world.Wears(Item.Backpack) && bag.IsOpen(Inventory.BarRoom + Inventory.PocketRoom));
        await Over(Middle(_hud.SlotOf(Item.Backpack)));
        await Tap(Key.E);
        Check("[E] takes it off", !_world.Wears(Item.Backpack) && bag[Item.Backpack] == 1);
        await Over(Middle(_hud.SlotOf(Item.Backpack, bag)));
        await Tap(Key.E);
        Check("[E] again puts it back on", _world.Wears(Item.Backpack));
        await Tap(Key.Escape);
        Check("[Esc] closes the bag without pausing", !_hud.InventoryOpen && !_paused);

        // The desk, then fishing.
        _world.Craft(Recipe.Desk);
        async System.Threading.Tasks.Task Before(Fixture f)
        {
            player.PutOnDeck(new N.Vector2(f.At.X + (f.At.X < 0.8f ? 1 : -1) * (f.Bulk.X + 0.5f), f.At.Z));
            await Wait(0.1);
            var to = _raft.GlobalTransform * (f.At + N.Vector3.UnitY * f.Bulk.High * 0.6f).G() - _cam.GlobalPosition;
            (_yaw, _pitch) = (Mathf.Atan2(-to.X, -to.Z) - RaftYaw, Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()));
            await Wait(0.15);
        }
        await Before(_world.Raft.All(Station.Desk).First());
        await Take(Item.Hook); await Tap(Key.E); await Wait(0.2);
        Check("[E] at the desk opens the studies", _hud.InventoryOpen && _hud.Studying);
        await Press(_hud.StudyButton(Item.MetalIngot));
        Check("clicking studies the ingot", _world.Knows(Recipe.ReinforcedHook));
        await Tap(Key.Escape);
        // A chest.
        _world.Craft(Recipe.Chest);
        var chest = _world.Raft.All(Station.Chest).First();
        await Before(chest);
        await Tap(Key.E); await Wait(0.2);
        Check("[E] opens the chest", _hud.InventoryOpen && _hud.Store == chest.Store);
        int toStore = Enumerable.Range(0, Inventory.BarRoom).First(s => bag.At(s) is { Item: Item.Rope, Empty: false });
        await Drag(_hud.SlotAt(bag, toStore), Middle(_hud.SlotAt(bag, toStore)), shift: true);
        Check("[Maj] and click puts things in it", chest.Store![Item.Rope] == 2 && bag.At(toStore).Empty);
        await Tap(Key.E);
        Check("[E] again closes it", !_hud.InventoryOpen && _hud.Store == null);
        _world.Craft(Recipe.ReinforcedHook);
        await Take(Item.Rod);
        _pitch = -0.1f;
        Click(MouseButton.Left, true); await Wait(0.4); Click(MouseButton.Left, false); await Wait(0.2);
        Check("the rod: holding and releasing casts the line", _world.Fishing.State != LineState.In);
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("clicking again brings it back", _world.Fishing.State == LineState.In);

        // The chart.
        await Tap(Key.V); await Wait(0.2);
        Check("[V] opens the chart and frees the mouse", _hud.Chart.Visible && !Playing);
        var spot = _hud.Chart.Size * new Vector2(0.35f, 0.6f);
        foreach (bool down in new[] { true, false }) { _hud.Chart._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = spot }); await Wait(0.05); }
        Check("clicking on it sets a course", _world.Course is { } drawn && N.Vector2.Distance(drawn, new(player.Eyes.X, player.Eyes.Z)) > 50);
        await Tap(Key.Escape);
        Check("[Esc] closes the chart", !_hud.Chart.Visible && !_paused);

        // The raft: sail, rotation, dismantling, piece menu, paddle.
        int planks = _world.Inventory[Item.Plank];
        _pitch = -1.2f;
        await Tap(Key.Tab); await Wait(0.2);
        await Press(_hud.ButtonOf(Recipe.Sail));
        Check("choosing the sail closes the bag and waits for a place", !_hud.InventoryOpen && _placing == Recipe.Sail && _world.Inventory[Item.Plank] == planks);
        for (int i = 0; i < 60 && !_fits; i++) { _yaw += 0.2f; _pitch = -1.25f + i % 4 * 0.15f; await Wait(0.03); }
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        var sail = _world.Raft.All(Station.Sail).FirstOrDefault();
        Check("clicking puts the sail up", sail != null && _placing == null);
        await Take(Item.Hook);
        if (sail != null)
        {
            await Before(sail);
            var reach = _world.InReach();
            await Tap(Key.E);
            Check($"[E] sets the sail (in reach: {(reach.Gull != null ? "gull" : reach.Fixture?.Station.ToString() ?? "nothing")})", sail.Open);
            float turn = sail.Turn;
            _yaw += 1.3f;
            Hold(Key.R, true); await Wait(0.2); Hold(Key.R, false);
            Check("[R] turns the sail with the view", Mathf.Abs(Mathf.AngleDifference(turn, sail.Turn)) > 0.3f);
            await Take(Item.Hammer);
            await Before(sail);
            Hold(Key.X, true); await Wait(1.0); Hold(Key.X, false);
            Check("holding [X] takes the sail down", !_world.Raft.Fixtures.Contains(sail));
        }
        await Take(Item.Hammer);
        var (slot, chosen) = (_world.Inventory.Hand, _piece);
        Click(MouseButton.WheelDown, true); Click(MouseButton.WheelDown, false); await Wait(0.1);
        Check("the wheel goes past the hammer", _world.Inventory.Hand == (slot + 1) % Inventory.BarRoom && _tool != Tool.Hammer && _piece == chosen);
        Click(MouseButton.WheelUp, true); Click(MouseButton.WheelUp, false); await Wait(0.1);
        Check("and comes back to it", _world.Inventory.Hand == slot && _tool == Tool.Hammer && _piece == chosen);
        Click(MouseButton.Right, true); Click(MouseButton.Right, false); await Wait(0.2);
        Check("right click with the hammer opens the pieces", _hud.PiecesOpen && !Playing);
        await Press(_hud.ButtonOf(Piece.Wall));
        Check("clicking chooses a wall", !_hud.PiecesOpen && _piece == Piece.Wall);
        _pitch = -0.3f;
        for (int i = 0; i < 40 && _aimSpot == null; i++) { _yaw += 0.16f; await Wait(0.03); }
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("clicking builds the wall", _world.Raft.Edges.ContainsValue(Piece.Wall));
        foreach (var e in _world.Raft.Edges.Keys.ToList()) _world.Dismantle(new Spot(Piece.Wall, e.Square, e.Level, e.Side)); // the way to the sea must be free
        _world.Inventory.Add(Item.Plank, 10); // the desk and the rod used most of them
        Check("the paddle can be made", _world.Craft(Recipe.Paddle));
        await Take(Item.Paddle);
        Click(MouseButton.Left, true); await Wait(0.1); Click(MouseButton.Left, false);
        Check("the paddle: click paddles", _tool == Tool.Paddle && _world.StrikeCooldown > 0.5f);
        await Wait(1);

        await Take(Item.Spear);
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false);
        Check("the spear: click thrusts it", _tool == Tool.Spear && _world.StrikeCooldown > 0);

        // Overboard: run and jump, dive, come back.
        _pitch = 0;
        Hold(Key.W, true); Hold(Key.Space, true);
        for (int i = 0; i < 100 && !player.Swimming; i++) await Wait(0.05);
        Hold(Key.Space, false);
        Check("running and jumping goes overboard", player.Swimming);
        Hold(Key.W, false);
        Hold(Key.Ctrl, true); await Wait(1.6); Hold(Key.Ctrl, false);
        Check("[Ctrl] dives and uses air", player.Underwater && player.Submersion > 1 && _world.Survival.Breath < 99);
        Check("the camera is under water", _wasUnder);
        Hold(Key.Space, true);
        for (int i = 0; i < 60 && player.Underwater; i++) await Wait(0.05);
        Check("[Space] comes back to the surface", !player.Underwater);
        Hold(Key.W, true);
        for (int i = 0; i < 160 && player.Swimming; i++)
        {
            var to = _raft.GlobalPosition - _cam.GlobalPosition;
            _yaw = Mathf.Atan2(-to.X, -to.Z);
            await Wait(0.05);
        }
        Hold(Key.W, false); Hold(Key.Space, false);
        Check("[Space] against the raft climbs aboard", !player.Swimming);

        // Ashore: walk, open the chest, read, and come back.
        var isle = _world.Island;
        void Beside(N.Vector3 at, float d)
        {
            var p = new N.Vector2(at.X, at.Z) + N.Vector2.Normalize(new N.Vector2(isle.Fire.X - at.X, isle.Fire.Z - at.Z)) * d;
            _world.StageAt(p);
            _yaw = Mathf.Atan2(p.X - at.X, p.Y - at.Z);
        }
        _world.StageIsland(0, 3);
        await Wait(0.3);
        // The goats have eaten: none comes between the player and what they look at.
        foreach (var a in _world.Fauna.Animals) if (a.Kind == AnimalKind.Goat) a.Angle = 999;
        var from = player.Ground;
        Hold(Key.W, true); await Wait(0.8); Hold(Key.W, false);
        Check("walking on the island follows the ground", player.Ashore && N.Vector3.Distance(from, player.Ground) > 1 && Mathf.Abs(player.Ground.Y - isle.HeightAt(player.Ground.X, player.Ground.Z)) < 0.05f);
        Beside(isle.Chest, 1.2f); await Wait(0.2);
        Check("a hint shows the castaway's chest", Hint() == T("hint.Chest"));
        await Tap(Key.E);
        Check("a tap is not enough to open it", !isle.ChestOpen);
        Hold(Key.E, true); await Wait(0.6);
        Check("holding [E] fills the bar", _world.Work is > 0.2f and < 0.9f);
        await Wait(1.0); Hold(Key.E, false);
        Check("then the chest opens", isle.ChestOpen);
        Beside(isle.Journal, 0.9f); await Wait(0.2);
        await Tap(Key.E); await Wait(0.2);
        Check("[E] opens the journal on a page", isle.Page == 1 && _hud.Reading);
        Hold(Key.S, true); await Wait(0.6); Hold(Key.S, false);
        Check("walking away closes it", !_hud.Reading);
        await Take(Item.Hook);
        Click(MouseButton.Left, true); await Wait(0.3); Click(MouseButton.Left, false); await Wait(0.1);
        Check("the hook stays in the bag ashore", _world.Hook.State == HookState.Idle);
        const int palm = Island.PalmId + 3;
        _world.Craft(Recipe.Axe);
        await Take(Item.Axe);
        _world.StageTree(palm);
        var trunk = isle.BarkAt(palm, 1.2f) - player.Head;
        _yaw = Mathf.Atan2(-trunk.X, -trunk.Z);
        await Wait(0.2);
        Check("a hint shows the palm to fell", Hint() == T("hint.chop", T("tree.palm")));
        Click(MouseButton.Left, true); await Wait(2.4); Click(MouseButton.Left, false);
        Check("holding the click fells it", isle.IsFelled(palm));

        // What sleeps in the ground: heard with the detector, dug out with the shovel. The bar is full: they take the place of the axe.
        async System.Threading.Tasks.Task Swap(Item i, int n)
        {
            bag.Add(i, n);
            Inventory.Move(bag, Enumerable.Range(0, bag.Size).First(s => bag.At(s) is { Empty: false } p && p.Item == i), bag, bag.Hand, n);
            await Take(i);
        }
        await Swap(Item.Detector, 1);
        var under = _world.StageBuried(BuriedKind.Tin, 0);
        await Wait(0.1); Face(under); await Wait(0.3);
        Check("the detector rings above what is buried", _world.Signal > 0.98f && _wand.Visible && Hint() == T("detector.noshovel"));
        await Swap(Item.Shovel, 1);
        var hidden = _world.DigSite?.box;
        int coins = bag[Item.Coin];
        Click(MouseButton.Left, true); await Wait(0.75 * (hidden?.Strokes ?? 3) + 0.3); Click(MouseButton.Left, false); await Wait(0.1);
        Check("holding the click digs it out", hidden is { } dug && isle.IsOut(dug) && bag[Item.Coin] > coins);

        // An animal: the net, then the arms. Nothing else to pick up around.
        for (int angle = 0; angle < 360 && (angle == 0 || isle.Finds.Any(f => N.Vector3.Distance(f.Position, player.Ground) < 4)); angle += 15) _world.StageIsland(angle, 4);
        await Swap(Item.CatchNet, 2);
        _pitch = -0.1f;
        int nets = bag[Item.CatchNet];
        Click(MouseButton.Left, true); await Wait(0.5); Click(MouseButton.Left, false); await Wait(0.1);
        Check("the net: holding and releasing throws it", bag[Item.CatchNet] == nets - 1 && _world.Archery.Arrows.Any(a => a.Kind == Item.CatchNet));
        var ahead = -_cam.GlobalBasis.Z;
        _world.StageBeast(AnimalKind.Goat, new(ahead.X, ahead.Z), 1.5f, AnimalState.Snared);
        _pitch = -0.7f; await Wait(0.2);
        Check("a hint shows the goat in the net", Hint() == T("herd.lift", T("beast.Goat")));
        Hold(Key.E, true); await Wait(1.2); Hold(Key.E, false); await Wait(0.1);
        Check("holding [E] takes it in the arms", _world.Herd.Arms != null && _lap.Visible && BareHands);
        await Tap(Key.E); await Wait(0.1);
        Check("[E] sets it down", _world.Herd.Arms == null && !_lap.Visible);

        // Somebody else's raft: a crate, the logbook, then overboard and back.
        var lost = _world.StageStray(null, true, Stash.Crate);
        void Face(N.Vector3 at) { var to = (at - player.Head).G().Normalized(); (_yaw, _pitch) = (Mathf.Atan2(-to.X, -to.Z), Mathf.Asin(to.Y)); }
        int box = lost.Hoards.ToList().FindIndex(h => h.What == Stash.Crate), log = lost.Hoards.ToList().FindIndex(h => h.What == Stash.Logbook);
        await Wait(0.1); Face(lost.ToWorld(lost.Hoards[box].Middle)); await Wait(0.2);
        Check("a hint shows the crate of an abandoned raft", player.Guest == lost && Hint() == T("hint.stash.Crate"));
        Hold(Key.E, true); await Wait(1.4); Hold(Key.E, false); await Wait(0.1);
        Check("holding [E] empties it", _world.Reef.IsTaken(lost.HoardId(box)));
        _world.StageStray(lost.Kind, true, Stash.Logbook); await Wait(0.1); Face(lost.ToWorld(lost.Hoards[log].Middle)); await Wait(0.2);
        await Tap(Key.E); await Wait(0.2);
        Check("[E] opens its logbook", _hud.Reading && _world.Reef.IsTaken(lost.HoardId(log)));
        _pitch = 0;
        Hold(Key.W, true); Hold(Key.Space, true);
        for (int i = 0; i < 100 && !player.Swimming; i++) await Wait(0.05);
        Hold(Key.W, false); Hold(Key.Space, false);
        Check("jumping leaves it for the water", player.Swimming && player.Guest == null && !_hud.Reading);
        Hold(Key.W, true); Hold(Key.Space, true);
        for (int i = 0; i < 160 && player.Guest == null; i++) { Face(lost.Position); _pitch = 0; await Wait(0.05); }
        Hold(Key.W, false); Hold(Key.Space, false);
        Check("[Space] beside it climbs back on it", player.Guest == lost);
        player.PutOnDeck(default);
        await Wait(0.3);

        await Tap(Key.Escape);
        double frozen = _world.Time;
        await Wait(0.4);
        Check("[Esc] pauses and saves", _paused && _menu.Visible && _world.Time == frozen);
        var copy = _store?.Read();
        Check("the saved file holds the same game", copy != null && copy.Save().ToJson() == _world.Save().ToJson());
        // An earlier state, put aside, then taken back: in files of its own.
        var spare = new SaveStore($"user://test/copies-{System.Diagnostics.Process.GetCurrentProcess().Id}/essai.json");
        spare.Write(_world); spare.Keep(); spare.Keep();
        string first = _world.Save().ToJson();
        bag.Add(Item.Coin, 7); spare.Write(_world);
        bool one = spare.Copies().Count == 1 && spare.Return(spare.Copies()[0]);
        Check("a copy of the game can be taken back, and the other is kept", one && spare.Read()?.Save().ToJson() == first && spare.Copies().Count == 2);
        System.IO.Directory.Delete(ProjectSettings.GlobalizePath($"user://test/copies-{System.Diagnostics.Process.GetCurrentProcess().Id}"), true);
        _menu.Copies = spare.Copies;
        _menu.ShowCopies(true); await Wait(0.1);
        Check("the page of copies opens and [Esc] leaves it", _menu.OnCopies && _menu.Takes.Count == 0);
        await Tap(Key.Escape);
        Check("back to the menu, still paused", !_menu.OnCopies && _paused);
        // Another key for jumping, from the settings page, then back to the original.
        _menu.ShowSettings(true); _menu.OpenTab(2); await Wait(0.2);
        await Press(_menu.ButtonOf(Act.Use));
        await Tap(Key.F);
        Check("a key can be changed in the settings", Keys.Code(Act.Use) == (int)Key.F && T("hint.grab", "x").Contains("[F]"));
        await Press(_menu.ButtonOf(Act.Turn));
        await Tap(Key.F);
        Check("a key already used is swapped", Keys.Code(Act.Turn) == (int)Key.F && Keys.Code(Act.Use) == (int)Key.R);
        await Press(_menu.ButtonOf(Act.Turn));
        await Tap(Key.Escape);
        Check("[Esc] cancels the change", Keys.Code(Act.Turn) == (int)Key.F && _paused && _menu.OnSettings);
        // A settings file from before the spyglass, with its usual key already given to something else.
        ConfigFile mine = new(), old = new();
        Keys.Save(mine);
        old.SetValue("keys", "Use", (int)Key.C);
        Keys.Load(old);
        Check("a new action never disturbs the player's keys", Keys.Code(Act.Use) == (int)Key.C && Keys.Code(Act.Look) != (int)Key.C && Enum.GetValues<Act>().Select(Keys.Code).Distinct().Count() == Enum.GetValues<Act>().Length);
        Keys.Load(mine);
        _settings.Reset(); Apply();
        await Tap(Key.Escape);
        await Tap(Key.Escape);
        await Wait(0.2);
        Check("[Esc] resumes", !_paused && _world.Time > frozen);
        (_attended, _idle) = (true, Patience - 0.2);
        await Wait(0.5);
        Check("a game that nobody touches pauses by itself", _paused && _menu.Visible);
        _attended = false;
        await Tap(Key.Escape);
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
