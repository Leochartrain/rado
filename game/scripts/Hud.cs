using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

public enum Tool { Hook, Spear, Hammer }

/// <summary>Provisional HUD: needs, hotbar, messages, inventory. The final interface is diegetic (SPEC 5.11).</summary>
public partial class Hud : CanvasLayer
{
    static readonly Color Ivory = new(0.94f, 0.91f, 0.82f), Saffron = new(0.93f, 0.62f, 0.16f),
        Petrol = new(0.03f, 0.11f, 0.13f, 0.72f), Coral = new(0.89f, 0.38f, 0.30f), Sea = new(0.36f, 0.70f, 0.74f), Leaf = new(0.55f, 0.74f, 0.42f);

    public event Action<Recipe>? CraftAsked;
    public event Action<Item>? ItemUsed;

    ProgressBar _health = null!, _thirst = null!, _hunger = null!, _charge = null!, _breath = null!;
    Label _hint = null!, _log = null!, _clock = null!, _fps = null!, _about = null!;
    PanelContainer _helpBox = null!;
    Control _inventory = null!, _breathBox = null!;
    ColorRect _fade = null!, _hurt = null!;
    readonly List<(string text, double until)> _messages = [];
    readonly List<SubViewport> _studios = [];
    readonly Dictionary<Item, (Button slot, Label count)> _slots = [];
    readonly Dictionary<Recipe, (Button make, Label cost)> _recipes = [];
    readonly List<(PanelContainer box, Label count)> _bar = [];
    double _now;
    int _studioFrames = 30;

    public bool ShowFps { get; set; }
    public void ToggleHelp() => _helpBox.Visible = !_helpBox.Visible;
    public bool InventoryOpen
    {
        get => _inventory.Visible;
        set { _inventory.Visible = value; _studioFrames = 3; _about.Text = T("inv.hover"); }
    }
    /// <summary>For the self-test: the button that makes this recipe, or the slot of this item.</summary>
    public Button ButtonOf(Recipe r) => _recipes[r].make;
    public Button ButtonOf(Item i) => _slots[i].slot;

    public override void _Ready()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        _hurt = Cover(root, new Color(0.55f, 0.03f, 0.02f));
        _fade = Cover(root, Colors.Black);

        var dot = new ColorRect { Color = Ivory with { A = 0.8f }, Size = new Vector2(5, 5), MouseFilter = Control.MouseFilterEnum.Ignore };
        dot.SetAnchorsPreset(Control.LayoutPreset.Center);
        root.AddChild(dot);

        var needs = Box(root, Control.LayoutPreset.BottomLeft, new Vector2(32, -208), new Vector2(300, 176));
        _health = Bar(needs, T("health"), Coral);
        _thirst = Bar(needs, T("thirst"), Sea);
        _hunger = Bar(needs, T("hunger"), Saffron);

        var breath = Box(root, Control.LayoutPreset.CenterBottom, new Vector2(-160, -232), new Vector2(320, 0), out var breathPanel);
        _breathBox = breathPanel;
        _breath = Bar(breath, T("breath"), Sea.Lightened(0.35f));

        _hint = Text(root, 26, centered: true);
        Place(_hint, Control.LayoutPreset.CenterBottom, new Vector2(-500, -300), new Vector2(1000, 40));
        _log = Text(root, 22, centered: true);
        Place(_log, Control.LayoutPreset.CenterTop, new Vector2(-500, 90), new Vector2(1000, 160));
        _clock = Text(root, 20);
        Place(_clock, Control.LayoutPreset.TopRight, new Vector2(-330, 28), new Vector2(300, 30));
        _clock.HorizontalAlignment = HorizontalAlignment.Right;
        _fps = Text(root, 18);
        Place(_fps, Control.LayoutPreset.TopRight, new Vector2(-330, 58), new Vector2(300, 30));
        _fps.HorizontalAlignment = HorizontalAlignment.Right;

        _charge = new ProgressBar { ShowPercentage = false, MaxValue = 1, Visible = false };
        Place(_charge, Control.LayoutPreset.Center, new Vector2(-90, 46), new Vector2(180, 8));
        root.AddChild(_charge);

        var help = Box(root, Control.LayoutPreset.TopLeft, new Vector2(32, 28), new Vector2(600, 0), out _helpBox);
        var title = Text(help, 40);
        title.Text = T("title");
        title.AddThemeColorOverride("font_color", Saffron);
        Text(help, 19).Text = T("help");

        BuildHotbar(root);
        BuildInventory(root);
    }

    // --- Hotbar ---------------------------------------------------------------------------------

    void BuildHotbar(Control root)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        Place(row, Control.LayoutPreset.CenterBottom, new Vector2(-260, -118), new Vector2(520, 88));
        root.AddChild(row);
        Node3D[] models = [new HookModel(), new SpearModel(), new HammerModel(), ItemModel(Item.Water), ItemModel(Item.Biscuit)];
        for (int i = 0; i < models.Length; i++)
        {
            var box = new PanelContainer { CustomMinimumSize = new Vector2(88, 88), MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddChild(box);
            box.AddChild(Picture(models[i], 72));
            var key = Text(box, 15);
            key.Text = $"{i + 1}";
            key.VerticalAlignment = VerticalAlignment.Top;
            key.SizeFlagsVertical = Control.SizeFlags.Fill;
            var count = Text(box, 18);
            (count.HorizontalAlignment, count.VerticalAlignment, count.SizeFlagsVertical) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, Control.SizeFlags.Fill);
            _bar.Add((box, count));
        }
    }

    // --- Inventory ------------------------------------------------------------------------------

    void BuildInventory(Control root)
    {
        _inventory = new Control { Visible = false };
        _inventory.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_inventory);
        var dim = new ColorRect { Color = new Color(0.01f, 0.05f, 0.06f, 0.45f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _inventory.AddChild(dim);
        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _inventory.AddChild(center);
        var both = new HBoxContainer();
        both.AddThemeConstantOverride("separation", 24);
        center.AddChild(both);

        var bag = Panel(both, 500);
        Title(bag, T("inv.title"));
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        bag.AddChild(grid);
        foreach (var item in Enum.GetValues<Item>())
        {
            var b = Slot(116);
            grid.AddChild(b);
            var pic = Picture(ItemModel(item), 100);
            pic.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            b.AddChild(pic);
            var n = Text(b, 22);
            Place(n, Control.LayoutPreset.BottomRight, new Vector2(-70, -36), new Vector2(60, 30));
            n.HorizontalAlignment = HorizontalAlignment.Right;
            b.MouseEntered += () => _about.Text = $"{T("item." + item)}\n{T("about." + item)}";
            b.Pressed += () => ItemUsed?.Invoke(item);
            _slots[item] = (b, n);
        }
        _about = Text(bag, 19);
        _about.CustomMinimumSize = new Vector2(490, 84);
        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        var craft = Panel(both, 640);
        Title(craft, T("craft.title"));
        foreach (var r in new[] { Recipe.Spear, Recipe.SolarStill, Recipe.Net, Recipe.ReinforcedHook })
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            craft.AddChild(row);
            row.AddChild(Picture(RecipeModel(r), 84));
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
            row.AddChild(text);
            Text(text, 22).Text = T("recipe." + r);
            var cost = Text(text, 17);
            var make = Slot(0);
            make.CustomMinimumSize = new Vector2(150, 54);
            make.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            make.AddThemeFontSizeOverride("font_size", 20);
            make.Pressed += () => CraftAsked?.Invoke(r);
            row.AddChild(make);
            _recipes[r] = (make, cost);
        }
        var note = Text(craft, 18);
        note.Text = T("inv.note");
        note.Modulate = new Color(1, 1, 1, 0.75f);
    }

    static VBoxContainer Panel(Control parent, float width)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
        p.AddThemeStyleboxOverride("panel", Style(Petrol with { A = 0.93f }, 22));
        parent.AddChild(p);
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 14);
        p.AddChild(v);
        return v;
    }

    static void Title(Control parent, string text)
    {
        var l = Text(parent, 28);
        l.Text = text;
        l.AddThemeColorOverride("font_color", Saffron);
    }

    static Button Slot(float size)
    {
        var b = new Button { CustomMinimumSize = new Vector2(size, size), FocusMode = Control.FocusModeEnum.None };
        b.AddThemeStyleboxOverride("normal", Style(new Color(0.09f, 0.21f, 0.23f, 0.9f), 6));
        b.AddThemeStyleboxOverride("hover", Style(new Color(0.15f, 0.33f, 0.35f, 0.95f), 6));
        b.AddThemeStyleboxOverride("pressed", Style(new Color(0.45f, 0.32f, 0.12f, 0.95f), 6));
        b.AddThemeStyleboxOverride("disabled", Style(new Color(0.05f, 0.12f, 0.13f, 0.8f), 6));
        return b;
    }

    // --- Little 3D pictures of the objects, taken from the game's own models ----------------------

    static Node3D ItemModel(Item i)
    {
        var n = new Node3D();
        switch (i)
        {
            case Item.Brass: Models.Add(n, "brass_pot_01", 0.4f); break;
            case Item.Water:
                Mats.Part(n, Mats.Cyl(0.11f, 0.26f, 18), Mats.Std(new Color(0.20f, 0.50f, 0.62f), 0.1f));
                Mats.Part(n, Mats.Cyl(0.11f, 0.07f, 18, 0.04f), Mats.Std(new Color(0.55f, 0.75f, 0.76f), 0.1f), new Vector3(0, 0.165f, 0));
                Mats.Part(n, Mats.Cyl(0.035f, 0.07f, 12), Mats.Cork, new Vector3(0, 0.23f, 0));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.105f, OuterRadius = 0.125f, Rings = 20, RingSegments = 6 }, Mats.Rope, new Vector3(0, 0.05f, 0));
                break;
            case Item.Biscuit:
                foreach (int k in new[] { 0, 1, 2 })
                {
                    var cake = Mats.Part(n, Mats.Cyl(0.15f, 0.035f, 20), Mats.Std(new Color(0.80f, 0.60f, 0.34f), 0.95f), new Vector3(k * 0.03f, k * 0.045f, -k * 0.02f));
                    for (int h = 0; h < 6; h++) Mats.Part(cake, Mats.Cyl(0.010f, 0.037f, 6), Mats.Std(new Color(0.42f, 0.27f, 0.13f)), new Vector3(Mathf.Cos(h) * 0.08f, 0, Mathf.Sin(h) * 0.08f));
                }
                break;
            default: n = DebrisView.Build(Enum.Parse<DebrisKind>(i.ToString())); break;
        }
        return n;
    }

    static Node3D RecipeModel(Recipe r)
    {
        if (r == Recipe.Spear) return new SpearModel();
        if (r == Recipe.ReinforcedHook) return new HookModel();
        var n = new Node3D();
        RaftView.BuildStation(n, r == Recipe.SolarStill ? Station.SolarStill : Station.Net);
        return n;
    }

    TextureRect Picture(Node3D model, float size)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(128, 128), TransparentBg = true, OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
        };
        AddChild(view);
        _studios.Add(view);
        view.AddChild(model);
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.4f, 0.45f, 0.48f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.75f, 0.82f, 0.88f), AmbientLightEnergy = 0.7f,
            },
        });
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-45, 35, 0), LightEnergy = 1.5f });
        var box = Bounds(model, Transform3D.Identity) ?? new Aabb(Vector3.Zero, Vector3.One);
        float r = box.Size.Length() * 0.5f;
        var dir = new Vector3(0.75f, 0.65f, 1).Normalized();
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = r * 1.75f, Near = 0.01f, Far = r * 8 };
        view.AddChild(cam);
        cam.LookAtFromPosition(box.GetCenter() + dir * r * 3, box.GetCenter());
        return new TextureRect
        {
            Texture = view.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    static Aabb? Bounds(Node n, Transform3D t)
    {
        if (n is Node3D n3) t *= n3.Transform;
        Aabb? all = n is MeshInstance3D { Mesh: not null } mi ? t * mi.GetAabb() : null;
        foreach (var c in n.GetChildren()) if (Bounds(c, t) is { } b) all = all?.Merge(b) ?? b;
        return all;
    }

    // --- State ------------------------------------------------------------------------------------

    public void Say(string text, double seconds = 3.5)
    {
        _messages.RemoveAll(m => m.text == text);
        _messages.Add((text, _now + seconds));
        if (_messages.Count > 5) _messages.RemoveAt(0);
    }

    public void Blackout()
    {
        _fade.Modulate = Colors.White;
        CreateTween().TweenProperty(_fade, "modulate:a", 0f, 4f).SetDelay(1.0);
    }

    public void Hurt()
    {
        _hurt.Modulate = new Color(1, 1, 1, 0.38f);
        CreateTween().TweenProperty(_hurt, "modulate:a", 0f, 0.9f);
    }

    public void Refresh(World w, Tool tool, string hint, float charge, double delta)
    {
        _now += delta;
        var s = w.Survival;
        foreach (var (bar, value) in new[] { (_health, s.Health), (_thirst, s.Thirst), (_hunger, s.Hunger) })
        {
            bar.Value = value;
            bar.Modulate = value < 25 && _now % 1 < 0.5 ? new Color(1.6f, 0.8f, 0.7f) : Colors.White;
        }
        _breathBox.Visible = s.Breath < 99.5f;
        _breath.Value = s.Breath;
        _hint.Text = hint;
        _messages.RemoveAll(m => m.until < _now);
        _log.Text = string.Join("\n", _messages.Select(m => m.text));
        _clock.Text = $"{T("weather." + w.Weather.Now)} · {(int)w.Hour:00} h {(int)(w.Hour % 1 * 60):00}";
        _fps.Text = ShowFps ? $"{Engine.GetFramesPerSecond():F0} img/s" : "";
        bool hooked = w.Hook.State == HookState.Hooked;
        _charge.Visible = charge > 0 || hooked;
        _charge.Value = hooked ? w.Hook.Strain / w.Hook.StrainMax : charge;
        _charge.Modulate = hooked ? Ivory.Lerp(Coral, (float)_charge.Value) : Saffron;

        for (int i = 0; i < _bar.Count; i++)
        {
            var (box, count) = _bar[i];
            bool on = i == (int)tool, have = i != (int)Tool.Spear || w.HasSpear;
            box.AddThemeStyleboxOverride("panel", on ? SlotOn : SlotOff);
            box.Modulate = have ? Colors.White : new Color(1, 1, 1, 0.35f);
            if (i >= 3) count.Text = $"{w.Inventory[i == 3 ? Item.Water : Item.Biscuit]}";
        }
        if (InventoryOpen)
        {
            foreach (var (item, (slot, count)) in _slots)
            {
                int n = w.Inventory[item];
                count.Text = n > 0 ? $"{n}" : "";
                slot.Modulate = n > 0 ? Colors.White : new Color(1, 1, 1, 0.35f);
            }
            foreach (var (r, (make, cost)) in _recipes)
            {
                bool done = r == Recipe.ReinforcedHook && w.Hook.Reinforced || r == Recipe.Spear && w.HasSpear;
                cost.Text = string.Join(" · ", Recipes.Cost(r).Select(c => $"{w.Inventory[c.item]}/{c.n} {T("item." + c.item).ToLowerInvariant()}"));
                make.Text = T(done ? "craft.done" : "craft.make");
                make.Disabled = done || !w.Inventory.Has(Recipes.Cost(r));
            }
        }
        // Textures finish loading during the first frames: take the pictures again for a moment.
        if (_studioFrames > 0 && _studioFrames-- > 0)
            foreach (var v in _studios) v.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    static readonly StyleBoxFlat SlotOff = Style(Petrol, 8), SlotOn = Framed();
    static StyleBoxFlat Framed() { var s = Style(Petrol with { A = 0.9f }, 8); s.SetBorderWidthAll(3); s.BorderColor = Saffron; return s; }

    // --- Small builders -----------------------------------------------------------------------------

    static StyleBoxFlat Style(Color c, float margin)
    {
        var s = new StyleBoxFlat { BgColor = c };
        s.SetCornerRadiusAll(4);
        s.SetContentMarginAll(margin);
        return s;
    }

    static ColorRect Cover(Control root, Color c)
    {
        var r = new ColorRect { Color = c, Modulate = new Color(1, 1, 1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        r.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(r);
        return r;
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
        panel.AddThemeStyleboxOverride("panel", Style(Petrol, 16));
        Place(panel, preset, offset, size);
        root.AddChild(panel);
        var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", 8);
        panel.AddChild(v);
        return v;
    }

    static Label Text(Control parent, int size, bool centered = false)
    {
        var l = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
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
        var b = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(260, 10), MouseFilter = Control.MouseFilterEnum.Ignore };
        b.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = color });
        b.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.5f) });
        parent.AddChild(b);
        return b;
    }
}
