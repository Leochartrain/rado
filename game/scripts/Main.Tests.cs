using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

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
        if (_args.ContainsKey("shark")) _world.StageShark();
        if (_args.ContainsKey("animals")) _world.StageAnimals();
    }

    void Automation(double delta)
    {
        if (_args.TryGetValue("bench", out _) && _elapsed > 4)
        {
            _frames.Add(delta * 1000);
            if (_elapsed > 4 + ArgF("bench", 15))
            {
                var f = _frames.Order().ToArray();
                GD.Print($"BENCH gpu_ms={RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()):F2} fps_avg={1000 / f.Average():F1} p99_ms={f[(int)(f.Length * 0.99)]:F2} max_ms={f[^1]:F2} " +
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

        await Wait(0.5);
        _pitch = 0.1f;
        Click(MouseButton.Left, true); await Wait(0.7);
        Check("holding the click charges the throw", _charge > 0.3f && _world.Hook.State == HookState.Idle);
        Click(MouseButton.Left, false); await Wait(0.15);
        Check("releasing throws the hook", _world.Hook.State == HookState.Flying);
        await Wait(3.2);
        Check("the hook lands", _world.Hook.State is HookState.InWater or HookState.Hooked);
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
        await Tap(Key.Key4);
        Check("[4] drinks", _world.Survival.Thirst > thirst);
        await Tap(Key.Key3);
        _pitch = -0.75f;
        for (int i = 0; i < 40 && _aimSlot == null; i++) { _yaw += 0.16f; await Wait(0.03); }
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false); await Wait(0.1);
        Check("[3] then click places a tile", _world.Raft.Tiles.Count == tiles + 1);

        await Tap(Key.Tab);
        await Wait(0.2);
        Check("[Tab] opens the bag and frees the body", _hud.InventoryOpen && !Playing);
        await Press(_hud.ButtonOf(Recipe.Spear));
        Check("clicking makes the spear", _world.HasSpear);
        await Press(_hud.ButtonOf(Recipe.ReinforcedHook));
        Check("clicking makes the reinforced hook", _world.Hook.Reinforced);
        float hunger = _world.Survival.Hunger;
        await Press(_hud.ButtonOf(Item.Biscuit));
        Check("clicking a biscuit eats it", _world.Survival.Hunger > hunger);
        await Tap(Key.Escape);
        Check("[Esc] closes the bag without pausing", !_hud.InventoryOpen && !_paused);

        await Tap(Key.Key2);
        Click(MouseButton.Left, true); await Wait(0.05); Click(MouseButton.Left, false);
        Check("[2] then click thrusts the spear", _tool == Tool.Spear && _world.StrikeCooldown > 0);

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
