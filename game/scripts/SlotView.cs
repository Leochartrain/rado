using System;
using System.Collections.Generic;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>One square of the bar, the bag or a chest, drawn in one go: picture, count, wear.</summary>
public partial class SlotView : Control
{
    static readonly Color Ivory = new(0.94f, 0.91f, 0.82f), Shade = new(0, 0.05f, 0.07f, 0.85f), Saffron = new(0.96f, 0.66f, 0.18f), Coral = new(0.89f, 0.38f, 0.30f), Leaf = new(0.55f, 0.74f, 0.42f);
    static readonly StyleBoxFlat Plain = Frame(new Color(0.05f, 0.16f, 0.18f, 0.82f), new Color(0.55f, 0.72f, 0.72f, 0.22f), 1), Lit = Frame(new Color(0.13f, 0.30f, 0.32f, 0.92f), new Color(0.75f, 0.85f, 0.80f, 0.45f), 1),
        Chosen = Frame(new Color(0.12f, 0.24f, 0.25f, 0.92f), Saffron, 3), Shut = Frame(new Color(0.02f, 0.07f, 0.08f, 0.6f), new Color(0.55f, 0.72f, 0.72f, 0.10f), 1);

    static StyleBoxFlat Frame(Color back, Color edge, int width)
    {
        var s = new StyleBoxFlat { BgColor = back, BorderColor = edge };
        s.SetCornerRadiusAll(6);
        s.SetBorderWidthAll(width);
        return s;
    }

    public Inventory Bag = null!;
    public int Square;
    public IReadOnlyDictionary<Item, Texture2D> Pictures = null!;
    /// <summary>The key that takes it in hand, or what goes there when it is empty.</summary>
    public string Key = "", Blank = "";
    public Func<int>? Quiver;
    public event Action<SlotView, InputEventMouseButton>? Clicked;
    public bool Hovered { get; private set; }

    Pile _shown;
    bool _chosen, _shut;
    int _lifted, _with;
    float _pop;

    public override void _Ready()
    {
        MouseEntered += () => { Hovered = true; QueueRedraw(); };
        MouseExited += () => { Hovered = false; QueueRedraw(); };
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } b) { Clicked?.Invoke(this, b); AcceptEvent(); }
    }

    /// <summary>lifted: how many of them are under the mouse, on their way elsewhere.</summary>
    public void Refresh(bool chosen, int lifted, float dt)
    {
        var p = Bag.At(Square);
        bool shut = !Bag.IsOpen(Square), more = !p.Empty && (p.Item != _shown.Item || p.Count > _shown.Count);
        // The bow tells how many arrows are left.
        int with = p is { Empty: false, Item: Item.Bow } && Quiver != null ? Quiver() : -1;
        bool still = p == _shown && chosen == _chosen && lifted == _lifted && shut == _shut && with == _with && _pop <= 0;
        _with = with;
        if (more) _pop = 1;
        (_shown, _chosen, _lifted, _shut) = (p, chosen, lifted, shut);
        _pop = Mathf.MoveToward(_pop, 0, dt / 0.25f);
        if (!still) QueueRedraw();
    }

    public override void _Draw()
    {
        var all = new Rect2(Vector2.Zero, Size);
        DrawStyleBox(_shut && _shown.Empty ? Shut : _chosen ? Chosen : Hovered ? Lit : Plain, all);
        var font = GetThemeDefaultFont();
        int left = _shown.Count - _lifted;
        if (_shown.Empty)
        {
            if (_shut) Lock();
            else if (Blank != "") Write(font, Blank, 14, new Vector2(0, Size.Y / 2 + 5), HorizontalAlignment.Center, Ivory with { A = 0.4f });
        }
        else
        {
            float grow = 1 + 0.22f * Mathf.Sin(_pop * Mathf.Pi);
            var pic = all.Grow(-Size.X * 0.07f);
            pic = new Rect2(pic.GetCenter() - pic.Size * grow / 2, pic.Size * grow);
            DrawTextureRect(Pictures[_shown.Item], pic, false, Colors.White with { A = left > 0 ? 1 : 0.3f });
            if (_with >= 0) Write(font, $"{_with}", 21, new Vector2(-8, Size.Y - 14), HorizontalAlignment.Right, _with == 0 ? Coral : Ivory);
            if (left > 1) Write(font, $"{left}", 21, new Vector2(-8, Size.Y - 9), HorizontalAlignment.Right, Ivory);
            if (_shown.Wear > 0)
            {
                var bar = new Rect2(9, Size.Y - 11, Size.X - 18, 5);
                DrawRect(bar, Shade);
                DrawRect(bar with { Size = new Vector2(bar.Size.X * (1 - _shown.Wear), 5) }, Leaf.Lerp(Coral, Mathf.SmoothStep(0.35f, 0.9f, _shown.Wear)));
            }
        }
        if (Key != "") Write(font, Key, 15, new Vector2(8, 19), HorizontalAlignment.Left, _chosen ? Saffron : Ivory with { A = 0.75f });
    }

    void Write(Font font, string text, int size, Vector2 at, HorizontalAlignment side, Color ink)
    {
        DrawStringOutline(font, at, text, side, Size.X, size, 6, Shade);
        DrawString(font, at, text, side, Size.X, size, ink);
    }

    /// <summary>A square that waits for a backpack.</summary>
    void Lock()
    {
        var c = Size / 2;
        var ink = Ivory with { A = 0.16f };
        DrawArc(c - new Vector2(0, 5), 8, Mathf.Pi, Mathf.Tau, 16, ink, 3, true);
        DrawRect(new Rect2(c.X - 11, c.Y - 5, 22, 17), ink);
    }
}
