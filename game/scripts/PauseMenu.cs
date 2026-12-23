using System;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>Pause menu, with a settings page. Settings apply at once.</summary>
public partial class PauseMenu(Settings settings) : CanvasLayer
{
    public event Action? Resumed, NewGame, Quit, Changed;
    public event Action<Mode>? ModeChosen;
    OptionButton _mode = null!;
    Label _aboutMode = null!;
    Button _new = null!;
    VBoxContainer _main = null!, _page = null!;
    CenterContainer _center = null!;
    ColorRect _dim = null!;
    static readonly Color Veil = new(0.01f, 0.05f, 0.06f, 0.62f);
    bool _confirm;

    public bool OnSettings => _page.Visible;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;
        _dim = new ColorRect { Color = Veil };
        _dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_dim);
        _center = new CenterContainer();
        _center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_center);

        _main = Column(_center, 460, 14);
        Title(_main, T("title"), 72);
        Button(_main, "menu.resume", () => Resumed?.Invoke());
        Button(_main, "menu.settings", () => ShowSettings(true));
        Button(_main, "menu.copies", () => ShowCopies(true));
        _mode = Choice(_main, "menu.mode", [.. Enum.GetNames<Mode>().Select(m => "mode." + m)], 0, i => { TellMode((Mode)i); ModeChosen?.Invoke((Mode)i); });
        _mode.CustomMinimumSize = new Vector2(230, 46);
        _aboutMode = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(460, 48), Modulate = new Color(1, 1, 1, 0.7f) };
        _aboutMode.AddThemeFontSizeOverride("font_size", 17);
        _main.AddChild(_aboutMode);
        _new = Button(_main, "menu.new", () =>
        {
            if (!_confirm) { _confirm = true; _new.Text = T("menu.new.confirm"); return; }
            NewGame?.Invoke();
        });
        Button(_main, "menu.quit", () => Quit?.Invoke());
        var note = new Label { Text = T("menu.autosave"), HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.7f) };
        note.AddThemeFontSizeOverride("font_size", 17);
        _main.AddChild(note);
        BuildSettings();
    }

    static readonly string[] Tabs = ["set.image", "set.sound", "set.controls"];

    void BuildSettings()
    {
        _page?.Free();
        _waiting = null;
        _page = Column(_center, 1040, 18);
        Title(_page, T("menu.settings"), 44);
        var tabs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        tabs.AddThemeConstantOverride("separation", 12);
        _page.AddChild(tabs);
        for (int i = 0; i < Tabs.Length; i++)
        {
            int tab = i;
            var b = Button(tabs, Tabs[i], () => OpenTab(tab));
            b.CustomMinimumSize = new Vector2(280, 50);
            if (i == _tab) b.AddThemeColorOverride("font_color", new Color(0.93f, 0.62f, 0.16f));
        }
        var body = Column(_page, 1040, 10);
        body.CustomMinimumSize = new Vector2(1040, 560);
        var s = settings;
        void Set(Action a) { a(); Changed?.Invoke(); }
        if (_tab == 0)
        {
            Choice(body, "set.quality", ["set.low", "set.medium", "set.high"], s.Quality, v => Set(() => s.Quality = v));
            Check(body, "set.fullscreen", s.Fullscreen, v => Set(() => s.Fullscreen = v));
            Check(body, "set.vsync", s.Vsync, v => Set(() => s.Vsync = v));
            Check(body, "set.goals", s.ShowGoals, v => Set(() => s.ShowGoals = v));
            Check(body, "set.mark", s.ThrowMark, v => Set(() => s.ThrowMark = v));
            Check(body, "set.flashes", s.Flashes, v => Set(() => s.Flashes = v));
            Check(body, "set.fps", s.ShowFps, v => Set(() => s.ShowFps = v));
            Check(body, "set.auto", s.AutoScale, v => Set(() => s.AutoScale = v));
            Slider(body, "set.scale", s.Scale, 0.5f, 1, 100, "%", v => Set(() => s.Scale = v));
            Slider(body, "set.fov", s.Fov, 60, 100, 1, "°", v => Set(() => s.Fov = v));
            Slider(body, "set.brightness", s.Brightness, 0.6f, 1.5f, 100, "%", v => Set(() => s.Brightness = v));
            Slider(body, "set.bob", s.Bob, 0, 1, 100, "%", v => Set(() => s.Bob = v));
            Slider(body, "menu.roll", s.Roll, 0, 1, 100, "%", v => Set(() => s.Roll = v));
        }
        else if (_tab == 1)
        {
            Slider(body, "menu.volume", s.Volume, 0, 1, 100, "%", v => Set(() => s.Volume = v));
            Slider(body, "set.sea", s.SeaVolume, 0, 1, 100, "%", v => Set(() => s.SeaVolume = v));
        }
        else
        {
            Slider(body, "menu.mouse", s.Mouse, 0.2f, 3, 100, "%", v => Set(() => s.Mouse = v));
            Check(body, "set.invert", s.InvertY, v => Set(() => s.InvertY = v));
            var grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 50);
            grid.AddThemeConstantOverride("v_separation", 4);
            body.AddChild(grid);
            foreach (var act in Enum.GetValues<Act>())
            {
                var row = Row(grid, "act." + act, out _);
                row.CustomMinimumSize = new Vector2(495, 40);
                var b = new Button { Text = Keys.Name(act), CustomMinimumSize = new Vector2(190, 38), FocusMode = Control.FocusModeEnum.None };
                b.AddThemeFontSizeOverride("font_size", 18);
                b.Pressed += () => Ask(act);
                row.AddChild(b);
                _keys[act] = b;
            }
            var note = new Label { Text = T("set.keys.note"), Modulate = new Color(1, 1, 1, 0.7f) };
            note.AddThemeFontSizeOverride("font_size", 17);
            body.AddChild(note);
        }

        var last = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        last.AddThemeConstantOverride("separation", 20);
        _page.AddChild(last);
        Button(last, "menu.back", () => ShowSettings(false)).CustomMinimumSize = new Vector2(300, 54);
        Button(last, "set.defaults", () => { settings.Reset(); Changed?.Invoke(); OpenTab(_tab); }).CustomMinimumSize = new Vector2(300, 54);
        _page.Visible = false;
    }

    public void OpenTab(int tab)
    {
        _tab = tab;
        // Rebuilding frees the button that was just pressed: wait for the end of its signal.
        Callable.From(() => { BuildSettings(); ShowSettings(true); }).CallDeferred();
    }

    // --- Binding a key --------------------------------------------------------------------------

    int _tab;
    Act? _waiting;
    readonly System.Collections.Generic.Dictionary<Act, Button> _keys = [];
    public Button ButtonOf(Act a) => _keys[a];
    /// <summary>The next key or click goes to a binding, not to the game.</summary>
    public bool Listening => _waiting != null;

    void Ask(Act a)
    {
        if (_waiting is { } before) _keys[before].Text = Keys.Name(before);
        _waiting = a;
        _keys[a].Text = T("set.press");
    }

    /// <summary>Called by the game, which sees every event first.</summary>
    public void Hear(InputEvent e)
    {
        if (_waiting is not { } act) return;
        bool cancel = e is InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape };
        int code = Keys.CodeOf(e);
        if (!cancel && code == 0) return;
        if (!cancel) Keys.Bind(act, code);
        _waiting = null;
        foreach (var (a, b) in _keys) b.Text = Keys.Name(a);
        GetViewport().SetInputAsHandled();
        Changed?.Invoke();
    }

    public void ShowSettings(bool on)
    {
        _page.Visible = on;
        _waiting = null;
        _main.Visible = !on;
        if (!on) settings.Save();
    }

    void TellMode(Mode mode) => _aboutMode.Text = T("mode.about." + mode);

    public void Open(bool open, Mode mode)
    {
        Visible = open;
        _mode.Selected = (int)mode;
        TellMode(mode);
        _confirm = false;
        _new.Text = T("menu.new");
        ShowCopies(false);
        ShowSettings(false);
    }

    static VBoxContainer Column(Control parent, float width, int gap)
    {
        var v = new VBoxContainer { CustomMinimumSize = new Vector2(width, 0) };
        v.AddThemeConstantOverride("separation", gap);
        parent.AddChild(v);
        return v;
    }

    static void Title(Control parent, string text, int size)
    {
        var l = new Label { Text = text, HorizontalAlignment = size > 30 ? HorizontalAlignment.Center : HorizontalAlignment.Left };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", new Color(0.93f, 0.62f, 0.16f));
        parent.AddChild(l);
    }

    static Button Button(Control parent, string key, Action act)
    {
        var b = new Button { Text = T(key), CustomMinimumSize = new Vector2(0, 54), FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 24);
        b.Pressed += act;
        parent.AddChild(b);
        return b;
    }

    static HBoxContainer Row(Control parent, string key, out Label name)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 40) };
        parent.AddChild(row);
        name = new Label { Text = T(key), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        name.AddThemeFontSizeOverride("font_size", 19);
        row.AddChild(name);
        return row;
    }

    static void Check(Control parent, string key, bool value, Action<bool> set)
    {
        var c = new CheckButton { ButtonPressed = value, FocusMode = Control.FocusModeEnum.None };
        c.Toggled += v => set(v);
        Row(parent, key, out _).AddChild(c);
    }

    static OptionButton Choice(Control parent, string key, string[] names, int value, Action<int> set)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(170, 0), FocusMode = Control.FocusModeEnum.None };
        foreach (var n in names) o.AddItem(T(n));
        o.Selected = value;
        o.ItemSelected += i => set((int)i);
        Row(parent, key, out _).AddChild(o);
        return o;
    }

    static void Slider(Control parent, string key, float value, float min, float max, float shown, string unit, Action<float> set)
    {
        var row = Row(parent, key, out _);
        var s = new HSlider { MinValue = min, MaxValue = max, Step = (max - min) / 100, Value = value, CustomMinimumSize = new Vector2(170, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
        var n = new Label { Text = $"{value * shown:F0} {unit}", CustomMinimumSize = new Vector2(72, 0), HorizontalAlignment = HorizontalAlignment.Right };
        n.AddThemeFontSizeOverride("font_size", 17);
        s.ValueChanged += v => { n.Text = $"{v * shown:F0} {unit}"; set((float)v); };
        row.AddChild(s);
        row.AddChild(n);
    }
}
