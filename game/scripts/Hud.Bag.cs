using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>The bar, the bag, chests, and what is made by hand or learnt at the desk.</summary>
public partial class Hud
{
    public required World World { get; init; }
    public event Action<Recipe>? CraftAsked;
    public event Action<Item>? StudyAsked;
    /// <summary>Something was moved or thrown away: a sound to play.</summary>
    public event Action<string>? Handled;

    Control _inventory = null!, _craftPane = null!, _studyPane = null!, _chestPane = null!;
    readonly List<SlotView> _bar = [], _bag = [], _worn = [], _chest = [];
    readonly Dictionary<Recipe, (Button pick, Label state)> _recipes = [];
    readonly Dictionary<Craftbook, (Button tab, Control list)> _tabs = [];
    readonly Dictionary<Item, (Button study, Label state)> _studies = [];
    readonly Dictionary<Item, Texture2D> _itemPics = [];
    readonly Dictionary<Recipe, Texture2D> _recipePics = [];
    readonly List<(Control line, TextureRect pic, Label name, Label count)> _needs = [];
    Label _craftTitle = null!, _bigName = null!, _bigAbout = null!, _plans = null!, _about = null!, _aboutName = null!, _note = null!, _chestTitle = null!, _inHand = null!;
    GridContainer _chestGrid = null!;
    Control _packRows = null!;
    TextureRect _bigPic = null!, _carried = null!;
    Label _carriedCount = null!;
    Button _make = null!;
    Recipe _picked;
    static readonly Act[] BarKeys = [.. Enumerable.Range(0, Inventory.BarRoom).Select(k => Act.Slot1 + k)];

    public bool InventoryOpen
    {
        get => _inventory.Visible;
        set
        {
            if (!value) (_lifted, _store) = (null, null);
            _inventory.Visible = value;
            _studioFrames = 3;
            Show(Pane.Craft);
            foreach (var s in _bar) s.MouseFilter = value ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
        }
    }

    enum Pane { Craft, Study, Chest }
    void Show(Pane p) => (_craftPane.Visible, _studyPane.Visible, _chestPane.Visible) = (p == Pane.Craft, p == Pane.Study, p == Pane.Chest);
    /// <summary>The desk takes the place of the recipes.</summary>
    public bool Studying { get => _studyPane.Visible; set => Show(value ? Pane.Study : Pane.Craft); }

    Inventory? _store;
    /// <summary>The open chest, if any.</summary>
    public Inventory? Store => _store;

    /// <summary>So does an open chest.</summary>
    public void OpenChest(Inventory store, string name)
    {
        InventoryOpen = true;
        _store = store;
        Show(Pane.Chest);
        _chestTitle.Text = name.ToUpperInvariant();
        foreach (var s in _chest) s.QueueFree();
        _chest.Clear();
        for (int i = 0; i < store.Size; i++) _chestGrid.AddChild(Square(_chest, store, i, 96));
    }

    // --- For the self-test --------------------------------------------------------------------------

    /// <summary>The button that makes this recipe, its page opened.</summary>
    public Button ButtonOf(Recipe r) { Pick(r); return _make; }
    public Button StudyButton(Item i) => _studies[i].study;
    /// <summary>The first square with this thing in it.</summary>
    public SlotView SlotOf(Item i, Inventory? of = null) => _bar.Concat(_bag).Concat(_worn).Concat(_chest).First(s => (of == null || s.Bag == of) && s.Bag.At(s.Square) is { Empty: false } p && p.Item == i);
    public SlotView SlotAt(Inventory of, int square) => _bar.Concat(_bag).Concat(_worn).Concat(_chest).First(s => s.Bag == of && s.Square == square);

    // --- Building -------------------------------------------------------------------------------------

    SlotView Square(List<SlotView> list, Inventory bag, int square, float size)
    {
        var s = new SlotView { Bag = bag, Square = square, Pictures = _itemPics, CustomMinimumSize = new Vector2(size, size) };
        s.Clicked += OnSquare;
        s.Quiver = () => World.Inventory[Item.Arrow] + World.Inventory[Item.IronArrow];
        list.Add(s);
        return s;
    }

    void BuildHotbar(Control root)
    {
        const float size = 78, gap = 6, wide = Inventory.BarRoom * (size + gap) - gap;
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", (int)gap);
        Place(row, Control.LayoutPreset.CenterBottom, new Vector2(-wide / 2, -size - 26), new Vector2(wide, size));
        root.AddChild(row);
        for (int i = 0; i < Inventory.BarRoom; i++)
        {
            var s = Square(_bar, World.Inventory, i, size);
            s.MouseFilter = Control.MouseFilterEnum.Ignore;
            row.AddChild(s);
        }
        _inHand = Text(root, 20, centered: true);
        Place(_inHand, Control.LayoutPreset.CenterBottom, new Vector2(-300, -size - 62), new Vector2(600, 30));

        // What is being moved follows the mouse, over everything else.
        _carried = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Size = new Vector2(84, 84), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, ZIndex = 10 };
        root.AddChild(_carried);
        _carriedCount = Text(_carried, 21);
        (_carriedCount.Position, _carriedCount.Size, _carriedCount.HorizontalAlignment) = (new Vector2(14, 54), new Vector2(66, 30), HorizontalAlignment.Right);
    }

    void BuildInventory(Control root)
    {
        foreach (var item in Enum.GetValues<Item>()) _itemPics[item] = Picture(ItemModel(item));
        _inventory = new Control { Visible = false };
        _inventory.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_inventory);
        // A click beside the windows throws overboard what is being moved.
        var dim = new ColorRect { Color = new Color(0.01f, 0.05f, 0.06f, 0.30f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        dim.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Throw(); };
        _inventory.AddChild(dim);

        Control Side(bool left)
        {
            var c = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            c.SetAnchorsPreset(left ? Control.LayoutPreset.LeftWide : Control.LayoutPreset.RightWide);
            c.GrowHorizontal = left ? Control.GrowDirection.End : Control.GrowDirection.Begin;
            foreach (var (name, m) in new[] { ("margin_left", 40), ("margin_right", 40), ("margin_top", 40), ("margin_bottom", left ? 170 : 130) }) c.AddThemeConstantOverride(name, m);
            _inventory.AddChild(c);
            return c;
        }
        var west = Side(true);
        BuildCraft(west);
        BuildStudy(west);
        BuildChest(west);

        var bag = Panel(Side(false), 548);
        var head = new HBoxContainer();
        bag.AddChild(head);
        Title(head, T("inv.title"));
        head.GetChild<Label>(0).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(Small(T("inv.sort"), () => { World.Inventory.Sort(); Handled?.Invoke("leaves"); }));

        var body = new HBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        bag.AddChild(body);
        for (int i = 0; i < World.Worn.Size; i++)
        {
            var s = Square(_worn, World.Worn, i, 76);
            s.Blank = T("worn." + i);
            body.AddChild(s);
        }
        GridContainer Rows(int from, int count)
        {
            var grid = new GridContainer { Columns = 5 };
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 6);
            bag.AddChild(grid);
            for (int i = 0; i < count; i++) grid.AddChild(Square(_bag, World.Inventory, from + i, 96));
            return grid;
        }
        Rows(Inventory.BarRoom, Inventory.PocketRoom);
        var pack = Text(bag, 16);
        pack.Text = T("inv.pack");
        pack.Modulate = new Color(1, 1, 1, 0.7f);
        _packRows = Rows(Inventory.BarRoom + Inventory.PocketRoom, Inventory.PackRoom);

        _aboutName = Text(bag, 21);
        _aboutName.AddThemeColorOverride("font_color", Saffron);
        _about = Wrapped(bag, 17, 500, 70);
        _note = Wrapped(bag, 15, 500, 0);
        _note.Modulate = new Color(1, 1, 1, 0.6f);
        // Recipe details borrow the pictures of the bag.
        Pick(Recipe.Rope);
    }

    static Label Wrapped(Control parent, int size, float width, float height)
    {
        var l = Text(parent, size);
        l.CustomMinimumSize = new Vector2(width, height);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    static Button Small(string text, Action act)
    {
        var b = Slot(0);
        b.Text = text;
        b.CustomMinimumSize = new Vector2(120, 38);
        b.AddThemeFontSizeOverride("font_size", 17);
        b.Pressed += act;
        return b;
    }

    void BuildChest(Control parent)
    {
        var panel = Panel(parent, 548);
        _chestPane = (Control)panel.GetParent();
        _chestTitle = Text(panel, 28);
        _chestTitle.AddThemeColorOverride("font_color", Saffron);
        _chestGrid = new GridContainer { Columns = 5 };
        _chestGrid.AddThemeConstantOverride("h_separation", 6);
        _chestGrid.AddThemeConstantOverride("v_separation", 6);
        panel.AddChild(_chestGrid);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        panel.AddChild(row);
        void Each(Inventory? from, int first, Func<Inventory?> to)
        {
            if (from == null || to() is not { } there) return;
            for (int s = first; s < from.Size; s++) Inventory.Send(from, s, there);
            Handled?.Invoke("wood");
        }
        row.AddChild(Small(T("chest.all"), () => Each(_store, 0, () => World.Inventory)));
        row.AddChild(Small(T("chest.put"), () => Each(World.Inventory, Inventory.BarRoom, () => _store)));
        row.AddChild(Small(T("inv.sort"), () => { _store?.Sort(); Handled?.Invoke("leaves"); }));
    }

    /// <summary>Tabs, the recipes of one tab, and the details of one recipe.</summary>
    void BuildCraft(Control parent)
    {
        var panel = Panel(parent, 860);
        _craftPane = (Control)panel.GetParent();
        _craftTitle = Text(panel, 28);
        _craftTitle.AddThemeColorOverride("font_color", Saffron);
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 640) };
        row.AddThemeConstantOverride("separation", 18);
        panel.AddChild(row);
        var tabs = new VBoxContainer();
        tabs.AddThemeConstantOverride("separation", 6);
        row.AddChild(tabs);
        var lists = new Control { CustomMinimumSize = new Vector2(350, 0) };
        row.AddChild(lists);
        foreach (var page in Enum.GetValues<Craftbook>())
        {
            var tab = Slot(74);
            tab.TooltipText = T("tab." + page);
            tabs.AddChild(tab);
            var icon = Framed(Picture(TabModel(page)), 60);
            icon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            tab.AddChild(icon);
            var scroll = new ScrollContainer { Visible = false, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            scroll.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            lists.AddChild(scroll);
            var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            list.AddThemeConstantOverride("separation", 6);
            scroll.AddChild(list);
            _tabs[page] = (tab, scroll);
            tab.Pressed += () => Pick(Enum.GetValues<Recipe>().First(r => Recipes.Page(r) == page));
            foreach (var r in Enum.GetValues<Recipe>().Where(r => Recipes.Page(r) == page))
            {
                var b = Slot(0);
                b.CustomMinimumSize = new Vector2(336, 60);
                list.AddChild(b);
                _recipePics[r] = Recipes.Makes(r) is var (item, _) ? _itemPics[item] : Picture(Seen(Recipes.Places(r)));
                var pic = Framed(_recipePics[r], 52);
                Place(pic, Control.LayoutPreset.CenterLeft, new Vector2(6, -26), new Vector2(52, 52));
                b.AddChild(pic);
                var name = Text(b, 19);
                name.Text = T("recipe." + r);
                name.VerticalAlignment = VerticalAlignment.Center;
                Place(name, Control.LayoutPreset.CenterLeft, new Vector2(70, -20), new Vector2(230, 40));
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
        _bigPic = Framed(null, 200);
        detail.AddChild(_bigPic);
        _bigName = Text(detail, 25, centered: true);
        _bigAbout = Wrapped(detail, 17, 340, 96);
        var needs = new VBoxContainer { CustomMinimumSize = new Vector2(0, 188) };
        needs.AddThemeConstantOverride("separation", 4);
        detail.AddChild(needs);
        for (int i = 0; i < 4; i++)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 10);
            needs.AddChild(line);
            var pic = Framed(null, 42);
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
        Craftbook.Materials => Props.Item(Item.Rope), Craftbook.Tools => new HammerModel(), Craftbook.Living => Props.Station(Station.Purifier), Craftbook.Cooking => Props.Station(Station.Pot), Craftbook.Storage => Props.Station(Station.Chest),
        Craftbook.Sailing => RaisedSail(), Craftbook.Decor => Props.Station(Station.Chair), _ => ItemModel(Item.Backpack),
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
        Title(panel, T("study.title"));
        Wrapped(panel, 18, 716, 0).Text = T("study.intro");
        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        panel.AddChild(grid);
        foreach (var item in Recipes.Studies)
        {
            var b = Slot(0);
            b.CustomMinimumSize = new Vector2(135, 134);
            grid.AddChild(b);
            var pic = Framed(_itemPics[item], 84);
            Place(pic, Control.LayoutPreset.CenterTop, new Vector2(-42, 4), new Vector2(84, 84));
            b.AddChild(pic);
            var state = Text(b, 15, centered: true);
            Place(state, Control.LayoutPreset.TopWide, new Vector2(0, 86), new Vector2(0, 44));
            b.Pressed += () => StudyAsked?.Invoke(item);
            b.MouseEntered += () => _eyed = item;
            b.MouseExited += () => { if (_eyed == item) _eyed = null; };
            _studies[item] = (b, state);
        }
        _plans = Text(panel, 19);
        _plans.AddThemeColorOverride("font_color", Saffron);
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(716, 246), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        panel.AddChild(scroll);
        var lessons = new GridContainer { Columns = 2 };
        lessons.AddThemeConstantOverride("h_separation", 16);
        lessons.AddThemeConstantOverride("v_separation", 4);
        scroll.AddChild(lessons);
        foreach (var r in Enum.GetValues<Recipe>().Where(r => Recipes.Study(r).Count > 0))
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(340, 52) };
            row.AddThemeConstantOverride("separation", 8);
            lessons.AddChild(row);
            row.AddChild(Framed(_recipePics[r], 48));
            var name = Text(row, 17);
            (name.Text, name.VerticalAlignment, name.SizeFlagsHorizontal, name.SizeFlagsVertical) = (T("recipe." + r), VerticalAlignment.Center, Control.SizeFlags.ExpandFill, Control.SizeFlags.ExpandFill);
            var needs = new Dictionary<Item, Label>();
            foreach (var i in Recipes.Study(r))
            {
                var pic = Framed(_itemPics[i], 40);
                row.AddChild(pic);
                var tick = needs[i] = Text(pic, 18);
                (tick.Text, tick.Modulate) = ("✓", Leaf);
                Place(tick, Control.LayoutPreset.BottomRight, new Vector2(-16, -24), new Vector2(16, 24));
            }
            _lessons[r] = (row, needs);
        }
    }

    readonly Dictionary<Recipe, (Control row, Dictionary<Item, Label> needs)> _lessons = [];
    /// <summary>The item under the mouse: what it would teach stands out.</summary>
    Item? _eyed;

    // --- Moving things with the mouse -------------------------------------------------------------------

    (SlotView from, int n)? _lifted;
    Vector2 _liftedAt;

    /// <summary>Left: the whole pile, right: half of it, or one by one onto another square. With Shift: straight to where it belongs.</summary>
    void OnSquare(SlotView s, InputEventMouseButton b)
    {
        var mouse = _carried.GetGlobalMousePosition();
        if (!b.Pressed)
        {
            // Dragged: it lands where the button is released. A plain click keeps it in hand until the next one.
            if (b.ButtonIndex != MouseButton.Left || _lifted is not var (origin, n) || mouse.DistanceTo(_liftedAt) < 24) return;
            if (Under(mouse) is { } to) { if (to != origin) Drop(to, n); else _lifted = null; }
            else if (!OverWindow(mouse)) Throw();
            return;
        }
        if (_lifted is var (from, some))
        {
            if (s == from) _lifted = null;
            else Drop(s, b.ButtonIndex == MouseButton.Right ? 1 : some);
            return;
        }
        var p = s.Bag.At(s.Square);
        if (p.Empty) return;
        if (b.ShiftPressed)
        {
            var to = s.Bag != World.Inventory ? World.Inventory : _store ?? (Items.WornAt(p.Item) >= 0 && World.Worn[p.Item] == 0 ? World.Worn : World.Inventory);
            if (Inventory.Send(s.Bag, s.Square, to)) Handled?.Invoke("pick");
            return;
        }
        (_lifted, _liftedAt) = ((s, b.ButtonIndex == MouseButton.Right ? (p.Count + 1) / 2 : p.Count), mouse);
        Handled?.Invoke("pick");
    }

    void Drop(SlotView to, int n)
    {
        if (_lifted is not var (from, all)) return;
        if (!Inventory.Move(from.Bag, from.Square, to.Bag, to.Square, n)) { _lifted = null; return; }
        Handled?.Invoke("drop");
        // One by one: the rest stays in hand.
        int left = Math.Min(all - n, from.Bag.At(from.Square).Count);
        _lifted = left > 0 && n < all ? (from, left) : null;
    }

    void Throw()
    {
        if (_lifted is not var (from, n)) return;
        _lifted = null;
        if (World.Discard(from.Bag, from.Square, n)) Handled?.Invoke("splash");
    }

    IEnumerable<SlotView> AllSquares => _store != null ? _bar.Concat(_bag).Concat(_worn).Concat(_chest) : _bar.Concat(_bag).Concat(_worn);
    SlotView? Under(Vector2 mouse) => AllSquares.FirstOrDefault(s => s.GetGlobalRect().HasPoint(mouse));
    bool OverWindow(Vector2 mouse) => _inventory.FindChildren("*", "PanelContainer", true, false).Cast<PanelContainer>().Any(p => p.IsVisibleInTree() && p.GetGlobalRect().HasPoint(mouse));

    /// <summary>The use key over a square: eats, drinks or puts on what is there.</summary>
    public bool UseHovered()
    {
        if (AllSquares.FirstOrDefault(s => s.Hovered) is not { } s || s.Bag.At(s.Square) is not { Empty: false } p) return false;
        if (Items.WornAt(p.Item) >= 0) return Inventory.Send(s.Bag, s.Square, s.Bag == World.Worn ? World.Inventory : World.Worn);
        return World.Consume(s.Bag, s.Square);
    }

    // --- Every frame --------------------------------------------------------------------------------------

    Pile _named;
    float _nameLeft;

    void RefreshBag(World w, float dt)
    {
        void All(List<SlotView> list) { foreach (var s in list) s.Refresh(s.Bag == w.Inventory && s.Square == w.Inventory.Hand, _lifted is var (f, n) && f == s ? n : 0, dt); }
        All(_bar);
        // The name of what has just been taken in hand.
        var held = w.Inventory.InHand;
        if (held.Item != _named.Item || held.Empty != _named.Empty) _nameLeft = held.Empty ? 0 : 2.2f;
        _named = held;
        _nameLeft -= dt;
        _inHand.Text = held.Empty ? "" : T("item." + held.Item);
        _inHand.Modulate = Colors.White with { A = Mathf.Clamp(_nameLeft * 2.5f, 0, 1) };

        _carried.Visible = false;
        if (!InventoryOpen) return;
        All(_bag); All(_worn); All(_chest);
        _packRows.Modulate = Colors.White with { A = w.Wears(Item.Backpack) ? 1 : 0.55f };
        if (_lifted is var (from, some) && from.Bag.At(from.Square) is var p)
        {
            if (p.Count < some) _lifted = null; // a gull has been there
            else
            {
                (_carried.Visible, _carried.Texture) = (true, _itemPics[p.Item]);
                _carried.GlobalPosition = _carried.GetGlobalMousePosition() - _carried.Size / 2;
                _carriedCount.Text = some > 1 ? $"{some}" : "";
            }
        }
        var over = AllSquares.FirstOrDefault(s => s.Hovered);
        var seen = over?.Bag.At(over.Square) ?? default;
        _aboutName.Text = seen.Empty ? "" : T("item." + seen.Item);
        _about.Text = seen.Empty ? T("inv.hover") : T("about." + seen.Item) + (Items.WornAt(seen.Item) >= 0 ? " " + T(over!.Bag == w.Worn ? "inv.off" : "inv.on") : Recipes.Meal(seen.Item) != null || Recipes.Quench(seen.Item) > 0 ? " " + T("inv.eat") : "");
        if (_studyPane.Visible) RefreshStudy(w); else if (_craftPane.Visible) RefreshCraft(w);
    }

    void RefreshCraft(World w)
    {
        foreach (var (r, (pick, state)) in _recipes)
        {
            bool known = w.Knows(r), can = known && w.Affords(Recipes.Cost(r));
            state.Text = !known ? "?" : can ? "●" : "";
            state.Modulate = can ? Saffron : Colors.White;
            pick.Modulate = known ? Colors.White : new Color(1, 1, 1, 0.45f);
        }
        var cost = Recipes.Cost(_picked);
        for (int i = 0; i < cost.Count; i++)
        {
            var (_, _, _, count) = _needs[i];
            int have = w.Inventory[cost[i].item];
            count.Text = w.Free ? T("craft.free") : $"{have} / {cost[i].n}";
            count.Modulate = w.Free || have >= cost[i].n ? Leaf : Coral;
        }
        bool knows = w.Knows(_picked);
        _bigAbout.Text = knows ? T("make." + _picked) : T("craft.locked", string.Join(", ", Recipes.Study(_picked).Where(i => !w.Studied.Contains(i)).Select(i => T("item." + i).ToLowerInvariant())));
        bool dish = Recipes.Page(_picked) == Craftbook.Cooking, pot = !dish || w.FreePot != null;
        _make.Text = T(!knows ? "craft.unknown" : Recipes.Places(_picked) != Station.None ? "craft.place" : !dish ? "craft.make" : pot ? "craft.cook" : "craft.nopot");
        _make.Disabled = !knows || !pot || !w.Affords(cost);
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
        // Only what is left to understand: the rest is in the pages of recipes.
        foreach (var (r, (row, needs)) in _lessons)
        {
            row.Visible = !w.Knows(r);
            row.Modulate = _eyed is not { } eyed || needs.ContainsKey(eyed) ? Colors.White : new Color(1, 1, 1, 0.3f);
            foreach (var (i, tick) in needs) tick.Visible = w.Studied.Contains(i);
        }
        int left = _lessons.Keys.Count(r => !w.Knows(r));
        _plans.Text = left == 0 ? T("study.all") : T("study.left", _lessons.Count - left, _lessons.Count);
    }

    /// <summary>What an item looks like in a square: long thin tools lie across it.</summary>
    public static Node3D ItemModel(Item i) => i switch
    {
        Item.Spear => Slanted(new SpearModel(), 2.6f), Item.IronSpear => Slanted(new SpearModel { Iron = true }, 2.6f), Item.Paddle => Slanted(new PaddleModel(), 1.7f), Item.Shovel => Slanted(new ShovelModel(), 1.7f), Item.Detector => Slanted(new DetectorModel(), 1.8f, 160), Item.Rod => Slanted(Props.Tool(Recipe.Rod), 2.8f),
        Item.Hook => new HookModel(), Item.IronHook => new HookModel { Bright = true }, Item.Hammer => new HammerModel(),
        Item.Axe => Slanted(new AxeModel(), 1.25f, 90), Item.IronAxe => Slanted(new AxeModel { Iron = true }, 1.25f, 62),
        Item.Compass => Facing(Props.Tool(Recipe.Compass)), Item.Spyglass => Slanted(Props.Tool(Recipe.Spyglass), 1.5f),
        Item.Bow => Slanted(new BowModel { Bare = true }, 1.9f, 90), Item.LeatherVest => Props.Tool(Recipe.LeatherVest),
        Item.Backpack => Props.Tool(Recipe.Backpack), Item.Flippers => Props.Tool(Recipe.Flippers), Item.AirFlask => Props.Tool(Recipe.AirFlask), Item.DiveLamp => Props.Tool(Recipe.DiveLamp),
        _ => Props.Item(i),
    };

    /// <summary>Furniture shows its front, which looks toward -X.</summary>
    static Node3D Seen(Station s)
    {
        var model = StationModel(s);
        if (Recipes.Page(Recipes.Of(s)) is not (Craftbook.Decor or Craftbook.Storage)) return model;
        var turned = new Node3D { RotationDegrees = new Vector3(0, 110, 0) };
        turned.AddChild(model);
        return turned;
    }

    static Node3D StationModel(Station s) => s == Station.Sail ? RaisedSail() : Props.Station(s);
}
