using System.Text.RegularExpressions;
using Godot;

namespace Rado.Client;

/// <summary>
/// What can be done here: the key drawn as a key, what it does, and a bar while the work lasts.
/// Shown over the thing itself when there is one, otherwise above the hotbar.
/// </summary>
public partial class Prompt : Control
{
    static readonly Color Ivory = new(0.96f, 0.93f, 0.85f), Ink = new(0.05f, 0.13f, 0.15f), Saffron = new(0.96f, 0.66f, 0.18f);
    readonly PanelContainer _box = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly VBoxContainer _rows = new() { MouseFilter = MouseFilterEnum.Ignore };
    readonly ProgressBar _bar = new() { ShowPercentage = false, MaxValue = 1, CustomMinimumSize = new Vector2(0, 14), MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    readonly StyleBoxFlat _cap = new() { BgColor = Ivory, BorderColor = new Color(0.62f, 0.55f, 0.42f), BorderWidthBottom = 5, ContentMarginLeft = 13, ContentMarginRight = 13, ContentMarginTop = 1, ContentMarginBottom = 3 };
    string _text = "";
    Vector2? _ring;
    Vector2 _at;
    float _pop, _work, _time;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var back = new StyleBoxFlat { BgColor = new Color(0.03f, 0.11f, 0.13f, 0.80f), ContentMarginLeft = 14, ContentMarginRight = 18, ContentMarginTop = 9, ContentMarginBottom = 9 };
        back.SetCornerRadiusAll(8);
        _cap.SetCornerRadiusAll(6);
        _box.AddThemeStyleboxOverride("panel", back);
        _rows.AddThemeConstantOverride("separation", 7);
        AddChild(_box);
        _box.AddChild(_rows);
        StyleBoxFlat Fill(Color c) { var s = new StyleBoxFlat { BgColor = c }; s.SetCornerRadiusAll(5); return s; }
        _bar.AddThemeStyleboxOverride("fill", Fill(Saffron));
        _bar.AddThemeStyleboxOverride("background", Fill(new Color(0, 0, 0, 0.55f)));
        _rows.AddChild(_bar);
        _box.Visible = false;
    }

    /// <summary>thing: where it is on screen, if it can be seen. work: 0..1.</summary>
    public void Show(string text, Vector2? thing, float work, float dt)
    {
        _time += dt;
        _work = work;
        bool fresh = text != "" && _text == "" || thing != null && _ring != null && thing.Value.DistanceTo(_ring.Value) > 90;
        if (text != _text) Write(text);
        _ring = text == "" ? null : thing;
        _box.Visible = text != "";
        _bar.Visible = work > 0;
        _bar.Value = work;
        QueueRedraw();
        if (text == "") { _pop = 0; return; }
        if (fresh) _pop = 0;
        _pop = Mathf.Min(1, _pop + dt / 0.22f);
        _box.Size = Vector2.Zero; // as small as its content
        var screen = GetViewportRect().Size;
        var size = _box.GetCombinedMinimumSize();
        var to = thing is { } t
            ? new Vector2(Mathf.Clamp(t.X, size.X / 2 + 30, screen.X - size.X / 2 - 30), Mathf.Clamp(t.Y - 34, size.Y + 200, screen.Y * 0.72f))
            : new Vector2(screen.X / 2, screen.Y - 236);
        _at = fresh ? to : _at.Lerp(to, 1 - Mathf.Exp(-dt * 22));
        _box.PivotOffset = new Vector2(size.X / 2, size.Y);
        _box.Position = (_at - new Vector2(size.X / 2, size.Y)).Round();
        // Springs up a little too far, then settles.
        float k = _pop - 1;
        _box.Scale = Vector2.One * (1 + 2.4f * k * k * k + 1.4f * k * k);
        _box.Modulate = Colors.White with { A = Mathf.Min(1, _pop * 2) };
        _cap.BgColor = thing == null ? Ivory : Ivory.Lerp(Saffron, 0.5f + 0.5f * Mathf.Sin(_time * 5));
    }

    void Write(string text)
    {
        _text = text;
        foreach (var c in _rows.GetChildren()) if (c != _bar) { _rows.RemoveChild(c); c.QueueFree(); }
        foreach (string line in text.Split('\n'))
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            row.AddThemeConstantOverride("separation", 10);
            _rows.AddChild(row);
            foreach (string part in Regex.Split(line, @"(\[[^\]]+\])"))
            {
                if (part.Trim() == "") continue;
                bool key = part[0] == '[' && part[^1] == ']';
                var l = new Label { Text = key ? part[1..^1] : part.Trim(), MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter };
                l.AddThemeFontSizeOverride("font_size", key ? 30 : 25);
                l.AddThemeColorOverride("font_color", key ? Ink : Ivory);
                if (!key) { row.AddChild(l); continue; }
                l.AddThemeConstantOverride("outline_size", 2);
                l.AddThemeColorOverride("font_outline_color", Ink); // a bolder letter
                var cap = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
                cap.AddThemeStyleboxOverride("panel", _cap);
                cap.AddChild(l);
                row.AddChild(cap);
            }
        }
        _rows.MoveChild(_bar, -1);
    }

    /// <summary>A ring around the thing; the work goes round it too.</summary>
    public override void _Draw()
    {
        if (_ring is not { } c || !GetViewportRect().HasPoint(c)) return;
        float r = 13 + 16 * (1 - _pop) + 1.5f * Mathf.Sin(_time * 5);
        DrawArc(c, r, 0, Mathf.Tau, 40, new Color(0, 0.05f, 0.07f, 0.55f), 7, true);
        DrawArc(c, r, 0, Mathf.Tau, 40, Ivory with { A = 0.9f }, 3, true);
        if (_work > 0) DrawArc(c, r, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * _work, 40, Saffron, 7, true);
        else DrawCircle(c, 3.5f, Saffron);
    }
}
