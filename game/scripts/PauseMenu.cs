using System;
using Godot;
using static Rado.Client.Txt;

namespace Rado.Client;

public partial class PauseMenu : CanvasLayer
{
    public event Action? Resumed, NewGame, Quit;
    readonly Settings _settings;
    Button _new = null!;
    bool _confirm;

    public PauseMenu(Settings settings) => _settings = settings;

    public override void _Ready()
    {
        Layer = 10;
        Visible = false;
        var dim = new ColorRect { Color = new Color(0.01f, 0.05f, 0.06f, 0.62f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);

        var title = new Label { Text = T("title"), HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 72);
        title.AddThemeColorOverride("font_color", new Color(0.93f, 0.62f, 0.16f));
        box.AddChild(title);
        Button(box, "menu.resume", () => Resumed?.Invoke());
        _new = Button(box, "menu.new", () =>
        {
            if (!_confirm) { _confirm = true; _new.Text = T("menu.new.confirm"); return; }
            NewGame?.Invoke();
        });
        Slider(box, "menu.volume", _settings.Volume, 0, 1, v => _settings.Volume = v);
        Slider(box, "menu.mouse", _settings.Mouse, 0.2f, 3, v => _settings.Mouse = v);
        Slider(box, "menu.roll", _settings.Roll, 0, 1, v => _settings.Roll = v);
        Button(box, "menu.quit", () => Quit?.Invoke());
        var note = new Label { Text = T("menu.autosave"), HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, 0.7f) };
        note.AddThemeFontSizeOverride("font_size", 17);
        box.AddChild(note);
    }

    public void Open(bool open)
    {
        Visible = open;
        _confirm = false;
        _new.Text = T("menu.new");
    }

    static Button Button(Control parent, string key, Action act)
    {
        var b = new Button { Text = T(key), CustomMinimumSize = new Vector2(0, 54) };
        b.AddThemeFontSizeOverride("font_size", 24);
        b.Pressed += act;
        parent.AddChild(b);
        return b;
    }

    static void Slider(Control parent, string key, float value, float min, float max, Action<float> set)
    {
        var l = new Label { Text = T(key) };
        l.AddThemeFontSizeOverride("font_size", 19);
        parent.AddChild(l);
        var s = new HSlider { MinValue = min, MaxValue = max, Step = 0.01, Value = value, CustomMinimumSize = new Vector2(0, 24) };
        s.ValueChanged += v => set((float)v);
        parent.AddChild(s);
    }
}
