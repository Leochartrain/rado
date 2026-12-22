using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>Provisional HUD. The final interface is diegetic (SPEC 5.11).</summary>
public partial class Hud : CanvasLayer
{
    static readonly Color Ivory = new(0.94f, 0.91f, 0.82f), Saffron = new(0.93f, 0.62f, 0.16f),
        Petrol = new(0.03f, 0.11f, 0.13f, 0.72f), Coral = new(0.89f, 0.38f, 0.30f), Sea = new(0.36f, 0.70f, 0.74f);

    ProgressBar _thirst = null!, _hunger = null!, _charge = null!;
    Label _items = null!, _hint = null!, _log = null!, _help = null!, _clock = null!, _craft = null!;
    PanelContainer _craftBox = null!, _helpBox = null!;
    ColorRect _fade = null!;
    readonly List<(string text, double until)> _messages = [];
    double _now;
    public bool CraftOpen { get => _craftBox.Visible; set => _craftBox.Visible = value; }
    public void ToggleHelp() => _helpBox.Visible = !_helpBox.Visible;

    public override void _Ready()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _fade = new ColorRect { Color = Colors.Black, Modulate = new Color(1, 1, 1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_fade);

        var dot = new ColorRect { Color = Ivory with { A = 0.8f }, Size = new Vector2(5, 5) };
        dot.SetAnchorsPreset(Control.LayoutPreset.Center);
        root.AddChild(dot);

        var needs = Box(root, Control.LayoutPreset.BottomLeft, new Vector2(32, -152), new Vector2(300, 120));
        _thirst = Bar(needs, T("thirst"), Sea);
        _hunger = Bar(needs, T("hunger"), Saffron);

        var bag = Box(root, Control.LayoutPreset.BottomRight, new Vector2(-312, -300), new Vector2(280, 268));
        _items = Text(bag, 20);

        _hint = Text(root, 26, centered: true);
        Place(_hint, Control.LayoutPreset.CenterBottom, new Vector2(-500, -190), new Vector2(1000, 40));
        _log = Text(root, 22, centered: true);
        Place(_log, Control.LayoutPreset.CenterTop, new Vector2(-500, 90), new Vector2(1000, 160));
        _clock = Text(root, 20);
        Place(_clock, Control.LayoutPreset.TopRight, new Vector2(-150, 28), new Vector2(120, 30));
        _clock.HorizontalAlignment = HorizontalAlignment.Right;

        _charge = new ProgressBar { ShowPercentage = false, MaxValue = 1, Visible = false };
        Place(_charge, Control.LayoutPreset.Center, new Vector2(-90, 46), new Vector2(180, 8));
        root.AddChild(_charge);

        var help = Box(root, Control.LayoutPreset.TopLeft, new Vector2(32, 28), new Vector2(560, 0), out _helpBox);
        var title = Text(help, 40);
        title.Text = T("title");
        title.AddThemeColorOverride("font_color", Saffron);
        _help = Text(help, 19);
        _help.Text = T("help");
        var note = Text(help, 15);
        note.Text = T("provisional");
        note.Modulate = new Color(1, 1, 1, 0.65f);

        var craft = Box(root, Control.LayoutPreset.Center, new Vector2(-340, -170), new Vector2(680, 0), out _craftBox);
        _craft = Text(craft, 22);
        _craftBox.Visible = false;
    }

    public void Say(string text, double seconds = 3.5)
    {
        _messages.Add((text, _now + seconds));
        if (_messages.Count > 5) _messages.RemoveAt(0);
    }

    public void Blackout()
    {
        _fade.Modulate = Colors.White;
        CreateTween().TweenProperty(_fade, "modulate:a", 0f, 4f).SetDelay(1.0);
    }

    public static readonly Recipe[] Menu = [Recipe.SolarStill, Recipe.Net, Recipe.ReinforcedHook];

    public void Refresh(World w, string hint, float charge, double delta)
    {
        _now += delta;
        _thirst.Value = w.Survival.Thirst;
        _hunger.Value = w.Survival.Hunger;
        _thirst.Modulate = w.Survival.Thirst < 25 ? Coral.Lightened(0.3f) : Colors.White;
        _hunger.Modulate = w.Survival.Hunger < 25 ? Coral.Lightened(0.3f) : Colors.White;
        _items.Text = string.Join("\n", w.Inventory.Counts.Select(c => $"{c.Value,3}  {T("item." + c.Key)}"));
        _hint.Text = hint;
        _messages.RemoveAll(m => m.until < _now);
        _log.Text = string.Join("\n", _messages.Select(m => m.text));
        _clock.Text = $"{(int)w.Hour:00} h {(int)(w.Hour % 1 * 60):00}";
        bool hooked = w.Hook.State == HookState.Hooked;
        _charge.Visible = charge > 0 || hooked;
        _charge.Value = hooked ? w.Hook.Strain / w.Hook.StrainMax : charge;
        _charge.Modulate = hooked ? Ivory.Lerp(Coral, (float)_charge.Value) : Saffron;
        if (CraftOpen)
            _craft.Text = T("craft.title") + "\n\n" + string.Join("\n", Menu.Select((r, i) =>
            {
                var cost = string.Join(", ", Recipes.Cost(r).Select(c => $"{w.Inventory[c.item]}/{c.n} {T("item." + c.item).ToLowerInvariant()}"));
                bool done = r == Recipe.ReinforcedHook && w.Hook.Reinforced;
                return $"[{i + 1}]  {T("recipe." + r)}   {(done ? T("craft.done") : cost)}";
            })) + "\n\n" + T("craft.close");
    }

    static void Place(Control c, Control.LayoutPreset preset, Vector2 offset, Vector2 size)
    {
        c.SetAnchorsPreset(preset);
        (c.OffsetLeft, c.OffsetTop, c.OffsetRight, c.OffsetBottom) = (offset.X, offset.Y, offset.X + size.X, offset.Y + size.Y);
    }

    static VBoxContainer Box(Control root, Control.LayoutPreset preset, Vector2 offset, Vector2 size) => Box(root, preset, offset, size, out _);

    static VBoxContainer Box(Control root, Control.LayoutPreset preset, Vector2 offset, Vector2 size, out PanelContainer panel)
    {
        panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var style = new StyleBoxFlat { BgColor = Petrol };
        style.SetCornerRadiusAll(4);
        style.SetContentMarginAll(16);
        panel.AddThemeStyleboxOverride("panel", style);
        Place(panel, preset, offset, size);
        root.AddChild(panel);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 8);
        panel.AddChild(v);
        return v;
    }

    static Label Text(Control parent, int size, bool centered = false)
    {
        var l = new Label();
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", Ivory);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0.05f, 0.07f, 0.8f));
        l.AddThemeConstantOverride("outline_size", 5);
        if (centered) l.HorizontalAlignment = HorizontalAlignment.Center;
        parent.AddChild(l);
        return l;
    }

    static ProgressBar Bar(Control parent, string label, Color color)
    {
        Text(parent, 18).Text = label;
        var b = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(260, 10) };
        b.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = color });
        b.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.5f) });
        parent.AddChild(b);
        return b;
    }
}
