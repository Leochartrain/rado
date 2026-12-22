using System;
using Godot;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>Pause menu, with a settings page. Settings apply at once.</summary>
public partial class PauseMenu(Settings settings) : CanvasLayer
{
    public event Action? Resumed, NewGame, Quit, Changed;
    Button _new = null!;
    VBoxContainer _main = null!, _page = null!;
    CenterContainer _center = null!;
    bool _confirm;

    public bool OnSettings => _page.Visible;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;
        var dim = new ColorRect { Color = new Color(0.01f, 0.05f, 0.06f, 0.62f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);
        _center = new CenterContainer();
        _center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_center);

        _main = Column(_center, 460, 14);
        Title(_main, T("title"), 72);
        Button(_main, "menu.resume", () => Resumed?.Invoke());
        Button(_main, "menu.settings", () => ShowSettings(true));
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

    void BuildSettings()
    {
        _page?.Free();
        _page = Column(_center, 1040, 18);
        Title(_page, T("menu.settings"), 44);
        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 60);
        _page.AddChild(cols);
        var s = settings;
        void Set(Action a) { a(); Changed?.Invoke(); }

        var image = Column(cols, 490, 10);
        Title(image, T("set.image"), 26);
        Choice(image, "set.quality", ["set.low", "set.medium", "set.high"], s.Quality, v => Set(() => s.Quality = v));
        Check(image, "set.fullscreen", s.Fullscreen, v => Set(() => s.Fullscreen = v));
        Check(image, "set.vsync", s.Vsync, v => Set(() => s.Vsync = v));
        Check(image, "set.fps", s.ShowFps, v => Set(() => s.ShowFps = v));
        Slider(image, "set.scale", s.Scale, 0.5f, 1, 100, "%", v => Set(() => s.Scale = v));
        Slider(image, "set.fov", s.Fov, 60, 100, 1, "°", v => Set(() => s.Fov = v));
        Slider(image, "set.brightness", s.Brightness, 0.6f, 1.5f, 100, "%", v => Set(() => s.Brightness = v));

        var right = Column(cols, 490, 10);
        Title(right, T("set.sound"), 26);
        Slider(right, "menu.volume", s.Volume, 0, 1, 100, "%", v => Set(() => s.Volume = v));
        Slider(right, "set.sea", s.SeaVolume, 0, 1, 100, "%", v => Set(() => s.SeaVolume = v));
        Title(right, T("set.controls"), 26);
        Slider(right, "menu.mouse", s.Mouse, 0.2f, 3, 100, "%", v => Set(() => s.Mouse = v));
        Slider(right, "menu.roll", s.Roll, 0, 1, 100, "%", v => Set(() => s.Roll = v));
        Check(right, "set.invert", s.InvertY, v => Set(() => s.InvertY = v));

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 20);
        _page.AddChild(row);
        Button(row, "menu.back", () => ShowSettings(false)).CustomMinimumSize = new Vector2(300, 54);
        Button(row, "set.defaults", () => { settings.Reset(); Changed?.Invoke(); BuildSettings(); ShowSettings(true); }).CustomMinimumSize = new Vector2(300, 54);
        _page.Visible = false;
    }

    public void ShowSettings(bool on)
    {
        _page.Visible = on;
        _main.Visible = !on;
        if (!on) settings.Save();
    }

    public void Open(bool open)
    {
        Visible = open;
        _confirm = false;
        _new.Text = T("menu.new");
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

    static void Choice(Control parent, string key, string[] names, int value, Action<int> set)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(170, 0), FocusMode = Control.FocusModeEnum.None };
        foreach (var n in names) o.AddItem(T(n));
        o.Selected = value;
        o.ItemSelected += i => set((int)i);
        Row(parent, key, out _).AddChild(o);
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
