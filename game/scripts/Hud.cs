using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>Needs, messages, goals and the build menu. The bag is in Hud.Bag.cs.</summary>
public partial class Hud : CanvasLayer
{
    static readonly Color Ivory = new(0.94f, 0.91f, 0.82f), Saffron = new(0.93f, 0.62f, 0.16f),
        Petrol = new(0.03f, 0.11f, 0.13f, 0.72f), Coral = new(0.89f, 0.38f, 0.30f), Sea = new(0.36f, 0.70f, 0.74f), Leaf = new(0.55f, 0.74f, 0.42f);

    public event Action<Piece>? PieceChosen;

    ProgressBar _breath = null!;
    readonly NeedsView _needsView = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Prompt _prompt = new();
    /// <summary>How far the trunk in front is cut.</summary>
    public float Cut;
    readonly Crosshair _crosshair = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly PickupFeed _feed = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    Label _log = null!, _clock = null!, _fps = null!;
    PanelContainer _helpBox = null!;
    Control _breathBox = null!, _pieceMenu = null!;
    Label _help = null!;
    ColorRect _fade = null!, _hurt = null!;
    readonly List<(string text, double until)> _messages = [];
    readonly List<SubViewport> _studios = [];
    readonly Dictionary<Piece, (Button pick, Label cost)> _pieces = [];
    double _now;
    int _studioFrames = 30;

    public bool ShowFps { get; set; }
    public bool ShowGoals { get; set; } = true;
    ColorRect _glass = null!;
    public bool Looking { set => _glass.Visible = value; }
    public CompassStrip Compass { get; private set; } = null!;
    PanelContainer _goalBox = null!;
    Label _goal = null!;
    public void ToggleHelp() => _helpBox.Visible = !_helpBox.Visible;
    /// <summary>For the self-test.</summary>
    public Button ButtonOf(Piece p) => _pieces[p].pick;
    public bool PiecesOpen { get => _pieceMenu.Visible; set { _pieceMenu.Visible = value; _studioFrames = 3; } }
    /// <summary>A window with buttons is open: the mouse is free.</summary>
    public bool AnyOpen => InventoryOpen || PiecesOpen || Chart.Visible;
    public Chart Chart { get; } = new();

    /// <summary>Texts that name keys, after a change of bindings.</summary>
    public void ShowKeys()
    {
        _help.Text = T("help");
        _note.Text = T("inv.note");
        for (int i = 0; i < _bar.Count; i++) { _bar[i].Key = Keys.Name(BarKeys[i]); _bar[i].QueueRedraw(); }
    }

    public override void _Ready()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        _hurt = Cover(root, new Color(0.55f, 0.03f, 0.02f));
        _fade = Cover(root, Colors.Black);

        // Through the spyglass: a round picture, a brass rim, black around.
        _glass = Cover(root, Colors.White);
        _glass.Material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type canvas_item;
            void fragment() {
                vec2 p = (UV - 0.5) * vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0);
                float d = length(p) / 0.46;
                vec3 rim = vec3(0.30, 0.20, 0.08) * (0.4 + 0.9 * smoothstep(1.0, 1.012, d) * (1.0 - smoothstep(1.012, 1.03, d)));
                COLOR = vec4(mix(rim, vec3(0.0), smoothstep(1.025, 1.04, d)), max(smoothstep(0.62, 1.0, d) * 0.45, smoothstep(0.995, 1.003, d)));
            }
            """ } };
        (_glass.Modulate, _glass.Visible) = (Colors.White, false);

        root.AddChild(_crosshair);
        Place(_crosshair, Control.LayoutPreset.Center, new Vector2(-30, -30), new Vector2(60, 60));

        root.AddChild(_needsView);
        Place(_needsView, Control.LayoutPreset.BottomLeft, new Vector2(28, -150), new Vector2(290, 122));

        var breath = Box(root, Control.LayoutPreset.CenterBottom, new Vector2(-160, -232), new Vector2(320, 0), out var breathPanel);
        _breathBox = breathPanel;
        _breath = Bar(breath, T("breath"), Sea.Lightened(0.35f));

        root.AddChild(_prompt);
        root.AddChild(_feed);
        Place(_feed, Control.LayoutPreset.BottomRight, new Vector2(-28, -30), Vector2.Zero);
        _log = Text(root, 22, centered: true);
        _log.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Place(_log, Control.LayoutPreset.CenterTop, new Vector2(-500, 124), new Vector2(1000, 160));
        _clock = Text(root, 20);
        Place(_clock, Control.LayoutPreset.TopRight, new Vector2(-330, 28), new Vector2(300, 30));
        _clock.HorizontalAlignment = HorizontalAlignment.Right;
        _fps = Text(root, 18);
        Place(_fps, Control.LayoutPreset.TopRight, new Vector2(-330, 58), new Vector2(300, 30));
        _fps.HorizontalAlignment = HorizontalAlignment.Right;

        var help = Box(root, Control.LayoutPreset.TopLeft, new Vector2(32, 28), new Vector2(600, 0), out _helpBox);
        var title = Text(help, 40);
        title.Text = T("title");
        title.AddThemeColorOverride("font_color", Saffron);
        _help = Text(help, 19);

        var goals = Box(root, Control.LayoutPreset.TopRight, new Vector2(-392, 96), new Vector2(360, 0), out _goalBox);
        var aim = Text(goals, 16);
        aim.Text = T("goal.title");
        aim.AddThemeColorOverride("font_color", Saffron);
        _goal = Text(goals, 20);
        _goal.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _goal.CustomMinimumSize = new Vector2(320, 0);

        Compass = new CompassStrip { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(Compass);
        Place(Compass, Control.LayoutPreset.CenterTop, new Vector2(-240, 18), new Vector2(480, 68));

        BuildInventory(root);
        BuildHotbar(root);
        BuildPieces(root);
        ShowKeys();
        root.AddChild(Chart);
    }

    // --- Building pieces ------------------------------------------------------------------------

    void BuildPieces(Control root)
    {
        _pieceMenu = new CenterContainer { Visible = false };
        _pieceMenu.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_pieceMenu);
        var panel = Panel(_pieceMenu, 1200);
        Title(panel, T("pieces.title"));
        var grid = new GridContainer { Columns = 6 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 12);
        panel.AddChild(grid);
        foreach (var p in Enum.GetValues<Piece>())
        {
            var b = Slot(0);
            b.CustomMinimumSize = new Vector2(190, 214);
            grid.AddChild(b);
            var pic = Framed(Picture(p == Piece.Foundation ? Foundation() : Props.Piece(p)), 128);
            Place(pic, Control.LayoutPreset.CenterTop, new Vector2(-64, 6), new Vector2(128, 128));
            b.AddChild(pic);
            var name = Text(b, 19, centered: true);
            name.Text = T("piece." + p);
            Place(name, Control.LayoutPreset.TopWide, new Vector2(0, 136), new Vector2(0, 26));
            var cost = Text(b, 14, centered: true);
            Place(cost, Control.LayoutPreset.TopWide, new Vector2(0, 164), new Vector2(0, 44));
            b.Pressed += () => PieceChosen?.Invoke(p);
            _pieces[p] = (b, cost);
        }
    }

    static Node3D Foundation()
    {
        var n = Props.Piece(Piece.Floor);
        Models.Add(n, "wine_barrel_01", 0.86f, new Vector3(0, -0.46f, 0), new Vector3(0, 0, 90));
        return n;
    }

    public static string CostText(World w, IReadOnlyList<(Item item, int n)> cost, string between = " · ") =>
        w.Free ? T("craft.free") : string.Join(between, cost.Select(c => $"{w.Inventory[c.item]}/{c.n} {T("item." + c.item).ToLowerInvariant()}"));


    static VBoxContainer Panel(Control parent, float width)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(width, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        var frame = Style(Petrol with { A = 0.93f }, 22);
        frame.SetBorderWidthAll(2);
        frame.BorderColor = new Color(0.72f, 0.52f, 0.22f, 0.65f);
        p.AddThemeStyleboxOverride("panel", frame);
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

    static readonly Vector3 StudioView = new Vector3(0.75f, 0.65f, 1).Normalized();

    /// <summary>Long thin tools: laid across the picture and thickened, or they would be a hair in a small slot.</summary>
    static Node3D Slanted(Node3D tool, float thicker, float turn = 0)
    {
        var right = Vector3.Up.Cross(StudioView).Normalized();
        var along = (right + StudioView.Cross(right)).Normalized();
        var (frame, turned) = (new Node3D(), new Node3D { Basis = new Basis(along.Cross(StudioView), along, StudioView) });
        (tool.Scale, tool.RotationDegrees) = (new Vector3(thicker, 1, thicker), new Vector3(0, turn, 0));
        frame.AddChild(turned);
        turned.AddChild(tool);
        return frame;
    }

    static Node3D Facing(Node3D n) { var holder = new Node3D(); holder.AddChild(n); (n.Scale, n.RotationDegrees) = (Vector3.One * 2.6f, new Vector3(58, 0, 0)); return holder; }

    static Node3D RaisedSail()
    {
        var n = Props.Station(Station.Sail);
        (n.GetNode<Node3D>("Open").Visible, n.GetNode<Node3D>("Closed").Visible) = (true, false);
        return n;
    }

    static TextureRect Framed(Texture2D? picture, float size) => new()
    {
        Texture = picture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    Texture2D Picture(Node3D model)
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
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = r * 1.75f, Near = 0.01f, Far = r * 8 };
        view.AddChild(cam);
        cam.LookAtFromPosition(box.GetCenter() + StudioView * r * 3, box.GetCenter());
        return view.GetTexture();
    }

    internal static Aabb? Bounds(Node n, Transform3D t)
    {
        if (n is Node3D n3) { if (!n3.Visible) return null; t *= n3.Transform; }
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

    /// <summary>Something went into the bag.</summary>
    public void Gained(Item item, int n, string note = "") => _feed.Add(item, n, _itemPics[item], note);

    PanelContainer? _page;
    double _pageUntil;
    public bool Reading => _page != null;

    /// <summary>A page of the castaway's journal, on paper, until the player walks on.</summary>
    public void Read(string text, string foot)
    {
        _page?.QueueFree();
        _page = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(620, 0) };
        _page.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.87f, 0.80f, 0.63f, 0.97f), ContentMarginLeft = 44, ContentMarginRight = 44, ContentMarginTop = 34, ContentMarginBottom = 26, BorderColor = new Color(0.55f, 0.42f, 0.26f), BorderWidthBottom = 3, BorderWidthRight = 3, BorderWidthLeft = 1, BorderWidthTop = 1, ShadowSize = 18, ShadowColor = new Color(0, 0, 0, 0.4f) });
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 20);
        _page.AddChild(rows);
        foreach (var (t, size) in new[] { (text, 21), (foot, 15) })
        {
            var l = new Label { Text = t, CustomMinimumSize = new Vector2(532, 0), AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", new Color(0.17f, 0.12f, 0.09f));
            rows.AddChild(l);
        }
        AddChild(_page);
        _page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _page.GrowHorizontal = _page.GrowVertical = Control.GrowDirection.Both;
        _pageUntil = _now + 40;
        _pageAt = null;
    }
    System.Numerics.Vector3? _pageAt;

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

    public void Refresh(World w, string hint, Vector2? thing, float charge, bool sure, double delta)
    {
        _now += delta;
        if (_page != null)
        {
            _pageAt ??= w.Player.Eyes;
            if (_now > _pageUntil || System.Numerics.Vector3.Distance(w.Player.Eyes, _pageAt.Value) > 0.7f) { _page.QueueFree(); _page = null; }
        }
        var s = w.Survival;
        _needsView.Visible = !w.Free;
        _needsView.Refresh(s, (float)delta);
        _breathBox.Visible = s.Breath < 99.5f;
        _breath.Value = s.Breath;
        _prompt.Show(_page != null ? "" : hint, thing, Mathf.Max(w.Work, Cut), (float)delta);
        _feed.Refresh(w, (float)delta);
        _messages.RemoveAll(m => m.until < _now);
        _log.Text = string.Join("\n", _messages.Select(m => m.text));
        // Between the two windows, when they are open.
        bool open = InventoryOpen;
        if (_logNarrow != open) Place(_log, Control.LayoutPreset.CenterTop, new Vector2((_logNarrow = open) ? -50 : -500, open ? 40 : 124), new Vector2(open ? 412 : 1000, 160));
        Compass.Modulate = _clock.Modulate = _fps.Modulate = _helpBox.Modulate = open ? Colors.Transparent : Colors.White;
        _clock.Text = $"{T("weather." + w.Weather.Now)} · {(int)w.Hour:00} h {(int)(w.Hour % 1 * 60):00}";
        var goal = w.Goals.Next;
        _goalBox.Visible = ShowGoals && goal != null && !AnyOpen && _page == null;
        if (goal is { } g && _goalBox.Visible)
        {
            var (have, need) = w.Goals.Progress(g);
            _goal.Text = T("goal." + g) + (need > 1 ? $" ({have}/{need})" : "");
        }
        _fps.Text = ShowFps ? $"{Engine.GetFramesPerSecond():F0} img/s" : "";
        _crosshair.Visible = !AnyOpen;
        _crosshair.Show(charge, sure);

        if (PiecesOpen)
            foreach (var (p, (pick, cost)) in _pieces)
            {
                cost.Text = CostText(w, Recipes.Cost(p), "\n");
                pick.Modulate = w.Affords(Recipes.Cost(p)) ? Colors.White : new Color(1, 1, 1, 0.5f);
            }
        RefreshBag(w, (float)delta);
        // Textures finish loading during the first frames: take the pictures again for a moment.
        if (_studioFrames > 0 && _studioFrames-- > 0)
            foreach (var v in _studios) v.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    bool _logNarrow;

    static readonly StyleBoxFlat TabOff = Style(new Color(0.09f, 0.21f, 0.23f, 0.9f), 6);
    static readonly StyleBoxFlat SlotOn = Rim();
    static StyleBoxFlat Rim() { var s = Style(Petrol with { A = 0.9f }, 8); s.SetBorderWidthAll(3); s.BorderColor = Saffron; return s; }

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
