using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

public enum Tool { Hook, Spear, Hammer, Paddle, Rod }

/// <summary>Provisional HUD: needs, hotbar, messages, inventory. The final interface is diegetic (SPEC 5.11).</summary>
public partial class Hud : CanvasLayer
{
    static readonly Color Ivory = new(0.94f, 0.91f, 0.82f), Saffron = new(0.93f, 0.62f, 0.16f),
        Petrol = new(0.03f, 0.11f, 0.13f, 0.72f), Coral = new(0.89f, 0.38f, 0.30f), Sea = new(0.36f, 0.70f, 0.74f), Leaf = new(0.55f, 0.74f, 0.42f);

    public event Action<Recipe>? CraftAsked;
    public event Action<Item>? ItemUsed;
    public event Action<Piece>? PieceChosen;
    public event Action<Item>? StudyAsked;

    ProgressBar _health = null!, _thirst = null!, _hunger = null!, _charge = null!, _breath = null!;
    readonly Prompt _prompt = new();
    readonly PickupFeed _feed = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    Label _log = null!, _clock = null!, _fps = null!, _about = null!;
    PanelContainer _helpBox = null!;
    Control _inventory = null!, _breathBox = null!, _pieceMenu = null!;
    Label _help = null!, _note = null!;
    ColorRect _fade = null!, _hurt = null!;
    readonly List<(string text, double until)> _messages = [];
    readonly List<SubViewport> _studios = [];
    readonly Dictionary<Item, (Button slot, Label count)> _slots = [];
    readonly Dictionary<Recipe, (Button pick, Label state)> _recipes = [];
    readonly Dictionary<Craftbook, (Button tab, Control list)> _tabs = [];
    readonly Dictionary<Item, (Button study, Label state)> _studies = [];
    readonly Dictionary<Item, Texture2D> _itemPics = [];
    readonly Dictionary<Recipe, Texture2D> _recipePics = [];
    readonly List<(Control line, TextureRect pic, Label name, Label count)> _needs = [];
    Control _craftPane = null!, _studyPane = null!;
    Label _craftTitle = null!, _bigName = null!, _bigAbout = null!, _plans = null!;
    TextureRect _bigPic = null!;
    Button _make = null!;
    Recipe _picked;
    readonly Dictionary<Piece, (Button pick, Label cost)> _pieces = [];
    readonly List<(PanelContainer box, Label key, Label count)> _bar = [];
    static readonly Act[] BarKeys = [Act.Hook, Act.Spear, Act.Hammer, Act.Paddle, Act.Rod, Act.Drink, Act.Eat];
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
    public bool InventoryOpen
    {
        get => _inventory.Visible;
        set { _inventory.Visible = value; _studioFrames = 3; _about.Text = T("inv.hover"); Studying = false; }
    }
    /// <summary>The desk takes the place of the recipes.</summary>
    public bool Studying { get => _studyPane.Visible; set => (_studyPane.Visible, _craftPane.Visible) = (value, !value); }
    /// <summary>For the self-test: the button that makes this recipe (its page opened), or the slot of this item.</summary>
    public Button ButtonOf(Recipe r) { Pick(r); return _make; }
    public Button StudyButton(Item i) => _studies[i].study;
    public Button ButtonOf(Item i) => _slots[i].slot;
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
        for (int i = 0; i < _bar.Count; i++) _bar[i].key.Text = Keys.Name(BarKeys[i]);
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

        root.AddChild(_prompt);
        root.AddChild(_feed);
        Place(_feed, Control.LayoutPreset.BottomRight, new Vector2(-28, -30), Vector2.Zero);
        _log = Text(root, 22, centered: true);
        Place(_log, Control.LayoutPreset.CenterTop, new Vector2(-500, 124), new Vector2(1000, 160));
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

        BuildHotbar(root);
        BuildInventory(root);
        BuildPieces(root);
        ShowKeys();
        root.AddChild(Chart);
    }

    // --- Hotbar ---------------------------------------------------------------------------------

    void BuildHotbar(Control root)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        Place(row, Control.LayoutPreset.CenterBottom, new Vector2(-368, -118), new Vector2(736, 88));
        root.AddChild(row);
        Node3D[] models = [new HookModel(), RecipeModel(Recipe.Spear), new HammerModel(), RecipeModel(Recipe.Paddle), RecipeModel(Recipe.Rod), Props.Item(Item.Water), Props.Item(Item.Potato)];
        for (int i = 0; i < models.Length; i++)
        {
            var box = new PanelContainer { CustomMinimumSize = new Vector2(88, 88), MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddChild(box);
            box.AddChild(Picture(models[i], 72));
            var key = Text(box, 15);
            key.VerticalAlignment = VerticalAlignment.Top;
            key.SizeFlagsVertical = Control.SizeFlags.Fill;
            var count = Text(box, 18);
            (count.HorizontalAlignment, count.VerticalAlignment, count.SizeFlagsVertical) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, Control.SizeFlags.Fill);
            _bar.Add((box, key, count));
        }
    }

    // --- Bag, crafting and study -------------------------------------------------------------------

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

        BuildCraft(both);
        BuildStudy(both);
        var bag = Panel(both, 640);
        Title(bag, T("inv.title"));
        var grid = new GridContainer { Columns = 6 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        bag.AddChild(grid);
        foreach (var item in Enum.GetValues<Item>())
        {
            var b = Slot(98);
            grid.AddChild(b);
            var pic = Picture(Props.Item(item), 82);
            _itemPics[item] = pic.Texture;
            pic.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            b.AddChild(pic);
            var n = Text(b, 21);
            Place(n, Control.LayoutPreset.BottomRight, new Vector2(-70, -34), new Vector2(62, 30));
            n.HorizontalAlignment = HorizontalAlignment.Right;
            b.MouseEntered += () => _about.Text = $"{T("item." + item)}\n{T("about." + item)}";
            b.Pressed += () => ItemUsed?.Invoke(item);
            _slots[item] = (b, n);
        }
        _about = Text(bag, 18);
        _about.CustomMinimumSize = new Vector2(600, 80);
        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note = Text(bag, 16);
        _note.CustomMinimumSize = new Vector2(600, 0);
        _note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _note.Modulate = new Color(1, 1, 1, 0.7f);
        // Recipe details borrow the pictures of the bag.
        Pick(Recipe.Rope);
    }

    /// <summary>Tabs, the recipes of one tab, and the details of one recipe.</summary>
    void BuildCraft(Control parent)
    {
        var panel = Panel(parent, 860);
        _craftPane = (Control)panel.GetParent();
        _craftTitle = Text(panel, 28);
        _craftTitle.AddThemeColorOverride("font_color", Saffron);
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 560) };
        row.AddThemeConstantOverride("separation", 18);
        panel.AddChild(row);
        var tabs = new VBoxContainer();
        tabs.AddThemeConstantOverride("separation", 10);
        row.AddChild(tabs);
        var lists = new Control { CustomMinimumSize = new Vector2(350, 0) };
        row.AddChild(lists);
        foreach (var page in Enum.GetValues<Craftbook>())
        {
            var tab = Slot(84);
            tab.TooltipText = T("tab." + page);
            tabs.AddChild(tab);
            var icon = Picture(TabModel(page), 70);
            icon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            tab.AddChild(icon);
            var list = new VBoxContainer { Visible = false };
            list.AddThemeConstantOverride("separation", 8);
            list.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            lists.AddChild(list);
            _tabs[page] = (tab, list);
            tab.Pressed += () => Pick(Enum.GetValues<Recipe>().First(r => Recipes.Page(r) == page));
            foreach (var r in Enum.GetValues<Recipe>().Where(r => Recipes.Page(r) == page))
            {
                var b = Slot(0);
                b.CustomMinimumSize = new Vector2(350, 72);
                list.AddChild(b);
                var pic = Picture(RecipeModel(r), 62);
                _recipePics[r] = pic.Texture;
                Place(pic, Control.LayoutPreset.CenterLeft, new Vector2(6, -31), new Vector2(62, 62));
                b.AddChild(pic);
                var name = Text(b, 20);
                name.Text = T("recipe." + r);
                name.VerticalAlignment = VerticalAlignment.Center;
                Place(name, Control.LayoutPreset.CenterLeft, new Vector2(80, -20), new Vector2(230, 40));
                var state = Text(b, 20);
                state.HorizontalAlignment = HorizontalAlignment.Right;
                state.VerticalAlignment = VerticalAlignment.Center;
                Place(state, Control.LayoutPreset.CenterRight, new Vector2(-44, -20), new Vector2(34, 40));
                b.Pressed += () => Pick(r);
                _recipes[r] = (b, state);
            }
        }
        var detail = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0) };
        detail.AddThemeConstantOverride("separation", 10);
        row.AddChild(detail);
        _bigPic = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(340, 170) };
        detail.AddChild(_bigPic);
        _bigName = Text(detail, 25, centered: true);
        _bigAbout = Text(detail, 17);
        _bigAbout.CustomMinimumSize = new Vector2(340, 74);
        _bigAbout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var needs = new VBoxContainer { CustomMinimumSize = new Vector2(0, 176) };
        needs.AddThemeConstantOverride("separation", 4);
        detail.AddChild(needs);
        for (int i = 0; i < 4; i++)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 10);
            needs.AddChild(line);
            var pic = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(40, 40) };
            line.AddChild(pic);
            var name = Text(line, 18);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _needs.Add((line, pic, name, Text(line, 18)));
        }
        _make = Slot(0);
        _make.CustomMinimumSize = new Vector2(340, 56);
        _make.AddThemeFontSizeOverride("font_size", 21);
        _make.AddThemeStyleboxOverride("normal", Style(new Color(0.50f, 0.34f, 0.09f, 0.95f), 6));
        _make.AddThemeStyleboxOverride("hover", Style(new Color(0.66f, 0.45f, 0.12f, 1), 6));
        _make.Pressed += () => CraftAsked?.Invoke(_picked);
        detail.AddChild(_make);
    }

    static Node3D TabModel(Craftbook page) => page switch
    {
        Craftbook.Materials => Props.Item(Item.Rope), Craftbook.Tools => new HammerModel(), Craftbook.Living => Props.Station(Station.SolarStill),
        Craftbook.Sailing => RaisedSail(), Craftbook.Decor => Props.Station(Station.Chair), _ => Props.Tool(Recipe.Flippers),
    };

    void Pick(Recipe r)
    {
        _picked = r;
        var page = Recipes.Page(r);
        foreach (var (p, (tab, list)) in _tabs)
        {
            list.Visible = p == page;
            tab.AddThemeStyleboxOverride("normal", p == page ? SlotOn : TabOff);
        }
        foreach (var (other, (b, _)) in _recipes) b.AddThemeStyleboxOverride("normal", other == r ? SlotOn : TabOff);
        _craftTitle.Text = T("tab." + page).ToUpperInvariant();
        _bigPic.Texture = _recipePics[r];
        _bigName.Text = T("recipe." + r);
        _bigAbout.Text = T("make." + r);
        var cost = Recipes.Cost(r);
        for (int i = 0; i < _needs.Count; i++)
        {
            _needs[i].line.Visible = i < cost.Count;
            if (i >= cost.Count) continue;
            _needs[i].pic.Texture = _itemPics[cost[i].item];
            _needs[i].name.Text = T("item." + cost[i].item);
        }
    }

    /// <summary>The desk: what can be taken apart, and what it would teach.</summary>
    void BuildStudy(Control parent)
    {
        var panel = Panel(parent, 760);
        _studyPane = (Control)panel.GetParent();
        _studyPane.Visible = false;
        Title(panel, T("study.title"));
        var intro = Text(panel, 18);
        intro.Text = T("study.intro");
        intro.CustomMinimumSize = new Vector2(716, 0);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        panel.AddChild(grid);
        foreach (var item in Recipes.Studies)
        {
            var b = Slot(0);
            b.CustomMinimumSize = new Vector2(135, 134);
            grid.AddChild(b);
            var pic = Picture(Props.Item(item), 84);
            Place(pic, Control.LayoutPreset.CenterTop, new Vector2(-42, 4), new Vector2(84, 84));
            b.AddChild(pic);
            var state = Text(b, 15, centered: true);
            Place(state, Control.LayoutPreset.TopWide, new Vector2(0, 86), new Vector2(0, 44));
            b.Pressed += () => StudyAsked?.Invoke(item);
            _studies[item] = (b, state);
        }
        _plans = Text(panel, 18);
        _plans.CustomMinimumSize = new Vector2(716, 190);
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
            var pic = Picture(p == Piece.Foundation ? Foundation() : Props.Piece(p), 128);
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
        string.Join(between, cost.Select(c => $"{w.Inventory[c.item]}/{c.n} {T("item." + c.item).ToLowerInvariant()}"));


    static VBoxContainer Panel(Control parent, float width)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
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
    static Node3D Slanted(Node3D tool, float thicker)
    {
        var right = Vector3.Up.Cross(StudioView).Normalized();
        var along = (right + StudioView.Cross(right)).Normalized();
        var (frame, turned) = (new Node3D(), new Node3D { Basis = new Basis(along.Cross(StudioView), along, StudioView) });
        tool.Scale = new Vector3(thicker, 1, thicker);
        frame.AddChild(turned);
        turned.AddChild(tool);
        return frame;
    }

    static Node3D Facing(Node3D n) { var holder = new Node3D(); holder.AddChild(n); (n.Scale, n.RotationDegrees) = (Vector3.One * 2.6f, new Vector3(58, 0, 0)); return holder; }

    static Node3D RecipeModel(Recipe r) => r switch
    {
        Recipe.Spear => Slanted(new SpearModel(), 2.6f), Recipe.Paddle => Slanted(new PaddleModel(), 1.7f), Recipe.Rod => Slanted(Props.Tool(r), 2.8f), Recipe.ReinforcedHook => new HookModel(),
        Recipe.SeaweedRope => Props.Item(Item.Rope),
        Recipe.Flippers or Recipe.AirFlask or Recipe.DiveLamp => Props.Tool(r),
        Recipe.Compass => Facing(Props.Tool(r)),
        Recipe.Spyglass => Slanted(Props.Tool(r), 1.5f),
        Recipe.Sail => RaisedSail(),
        _ => Recipes.Makes(r) is var (item, _) ? Props.Item(item) : Props.Station(Recipes.Places(r)),
    };

    static Node3D RaisedSail()
    {
        var n = Props.Station(Station.Sail);
        (n.GetNode<Node3D>("Open").Visible, n.GetNode<Node3D>("Closed").Visible) = (true, false);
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
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = r * 1.75f, Near = 0.01f, Far = r * 8 };
        view.AddChild(cam);
        cam.LookAtFromPosition(box.GetCenter() + StudioView * r * 3, box.GetCenter());
        return new TextureRect
        {
            Texture = view.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    static Aabb? Bounds(Node n, Transform3D t)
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

    public void Refresh(World w, Tool tool, string hint, Vector2? thing, float charge, double delta)
    {
        _now += delta;
        if (_page != null)
        {
            _pageAt ??= w.Player.Eyes;
            if (_now > _pageUntil || System.Numerics.Vector3.Distance(w.Player.Eyes, _pageAt.Value) > 0.7f) { _page.QueueFree(); _page = null; }
        }
        var s = w.Survival;
        foreach (var (bar, value) in new[] { (_health, s.Health), (_thirst, s.Thirst), (_hunger, s.Hunger) })
        {
            bar.Value = value;
            bar.Modulate = value < 25 && _now % 1 < 0.5 ? new Color(1.6f, 0.8f, 0.7f) : Colors.White;
        }
        _breathBox.Visible = s.Breath < 99.5f;
        _breath.Value = s.Breath;
        _prompt.Show(_page != null ? "" : hint, thing, w.Work, (float)delta);
        _feed.Refresh(w, (float)delta);
        _messages.RemoveAll(m => m.until < _now);
        _log.Text = string.Join("\n", _messages.Select(m => m.text));
        _clock.Text = $"{T("weather." + w.Weather.Now)} · {(int)w.Hour:00} h {(int)(w.Hour % 1 * 60):00}";
        var goal = w.Goals.Next;
        _goalBox.Visible = ShowGoals && goal != null && !AnyOpen && _page == null;
        if (goal is { } g && _goalBox.Visible)
        {
            var (have, need) = w.Goals.Progress(g);
            _goal.Text = T("goal." + g) + (need > 1 ? $" ({have}/{need})" : "");
        }
        _fps.Text = ShowFps ? $"{Engine.GetFramesPerSecond():F0} img/s" : "";
        bool hooked = w.Hook.State == HookState.Hooked;
        _charge.Visible = charge > 0 || hooked;
        _charge.Value = hooked ? w.Hook.Strain / w.Hook.StrainMax : charge;
        _charge.Modulate = hooked ? Ivory.Lerp(Coral, (float)_charge.Value) : Saffron;

        if (PiecesOpen)
            foreach (var (p, (pick, cost)) in _pieces)
            {
                cost.Text = CostText(w, Recipes.Cost(p), "\n");
                pick.Modulate = w.Inventory.Has(Recipes.Cost(p)) ? Colors.White : new Color(1, 1, 1, 0.5f);
            }
        for (int i = 0; i < _bar.Count; i++)
        {
            var (box, _, count) = _bar[i];
            bool on = i == (int)tool, have = (Tool)i switch { Tool.Spear => w.HasSpear, Tool.Paddle => w.HasPaddle, Tool.Rod => w.HasTool(Recipe.Rod), _ => true };
            box.AddThemeStyleboxOverride("panel", on ? SlotOn : SlotOff);
            box.Modulate = have ? Colors.White : new Color(1, 1, 1, 0.35f);
            if (i >= 5) count.Text = $"{(i == 5 ? w.Inventory[Item.Water] : w.Inventory.Counts.Where(c => Recipes.Meal(c.Key) != null).Sum(c => c.Value))}";
        }
        if (InventoryOpen)
        {
            foreach (var (item, (slot, count)) in _slots)
            {
                int n = w.Inventory[item];
                count.Text = n > 0 ? $"{n}" : "";
                slot.Modulate = n > 0 ? Colors.White : new Color(1, 1, 1, 0.35f);
            }
            if (Studying) RefreshStudy(w); else RefreshCraft(w);
        }
        // Textures finish loading during the first frames: take the pictures again for a moment.
        if (_studioFrames > 0 && _studioFrames-- > 0)
            foreach (var v in _studios) v.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    void RefreshCraft(World w)
    {
        foreach (var (r, (pick, state)) in _recipes)
        {
            bool known = w.Knows(r), can = known && !w.Owned(r) && w.Inventory.Has(Recipes.Cost(r));
            state.Text = !known ? "?" : w.Owned(r) ? "✓" : can ? "●" : "";
            state.Modulate = can ? Saffron : Colors.White;
            pick.Modulate = known ? Colors.White : new Color(1, 1, 1, 0.45f);
        }
        var cost = Recipes.Cost(_picked);
        for (int i = 0; i < cost.Count; i++)
        {
            var (_, _, _, count) = _needs[i];
            int have = w.Inventory[cost[i].item];
            count.Text = $"{have} / {cost[i].n}";
            count.Modulate = have >= cost[i].n ? Leaf : Coral;
        }
        bool knows = w.Knows(_picked), done = w.Owned(_picked);
        _bigAbout.Text = knows ? T("make." + _picked) : T("craft.locked", string.Join(", ", Recipes.Study(_picked).Where(i => !w.Studied.Contains(i)).Select(i => T("item." + i).ToLowerInvariant())));
        _make.Text = T(!knows ? "craft.unknown" : done ? "craft.done" : Recipes.Places(_picked) != Station.None ? "craft.place" : "craft.make");
        _make.Disabled = !knows || done || !w.Inventory.Has(cost);
    }

    void RefreshStudy(World w)
    {
        foreach (var (item, (study, state)) in _studies)
        {
            bool done = w.Studied.Contains(item), have = w.Inventory[item] > 0;
            state.Text = T("item." + item) + "\n" + T(done ? "study.done" : have ? "study.do" : "study.missing");
            state.Modulate = done ? Leaf : have ? Saffron : Colors.White;
            study.Disabled = done || !have;
            study.Modulate = done || have ? Colors.White : new Color(1, 1, 1, 0.45f);
        }
        _plans.Text = string.Join("\n", Enum.GetValues<Recipe>().Where(r => Recipes.Study(r).Count > 0).Select(r =>
            $"{(w.Knows(r) ? "✓" : "?")}  {T("recipe." + r)} : {string.Join(" + ", Recipes.Study(r).Select(i => T("item." + i).ToLowerInvariant() + (w.Studied.Contains(i) ? " ✓" : "")))}"));
    }

    static readonly StyleBoxFlat TabOff = Style(new Color(0.09f, 0.21f, 0.23f, 0.9f), 6);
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
