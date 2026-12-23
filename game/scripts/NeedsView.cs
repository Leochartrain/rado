using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Health, thirst, hunger: a drawing and a bar each, no words. What runs low flashes.</summary>
public partial class NeedsView : Control
{
    static readonly Color Ivory = new(0.94f, 0.91f, 0.82f), Back = new(0.03f, 0.11f, 0.13f, 0.78f), Hollow = new(0, 0, 0, 0.45f);
    static readonly Color[] Inks = [new(0.89f, 0.38f, 0.30f), new(0.36f, 0.70f, 0.74f), new(0.93f, 0.62f, 0.16f)];
    const float Row = 40, Long = 214;
    readonly float[] _shown = [1, 1, 1], _late = [1, 1, 1];
    double _time;
    Perk _perk;
    float _perkLeft;

    public void Refresh(Survival s, float dt)
    {
        _time += dt;
        float[] now = [s.Health / 100, s.Thirst / 100, s.Hunger / 100];
        bool moved = now.Any(v => v < 0.25f);
        for (int i = 0; i < 3; i++)
        {
            float was = _shown[i] + _late[i];
            _shown[i] = Mathf.Lerp(_shown[i], now[i], 1 - Mathf.Exp(-dt * 10));
            // What has just been lost lingers a moment, pale.
            _late[i] = Mathf.Max(_shown[i], Mathf.MoveToward(_late[i], _shown[i], dt * 0.25f));
            moved |= Mathf.Abs(was - _shown[i] - _late[i]) > 0.0005f;
        }
        if ((int)_perkLeft != (int)s.PerkLeft || _perk != s.Perk) moved = true;
        (_perk, _perkLeft) = (s.Perk, s.PerkLeft);
        if (moved) QueueRedraw();
    }

    public override void _Draw()
    {
        DrawPerk();
        for (int i = 0; i < 3; i++)
        {
            bool low = _shown[i] < 0.25f;
            float beat = low ? 0.5f + 0.5f * Mathf.Sin((float)_time * 7) : 0;
            var at = new Vector2(20, 20 + i * Row);
            var ink = Inks[i].Lerp(Colors.White, beat * 0.5f);
            var box = new StyleBoxFlat { BgColor = Back };
            box.SetCornerRadiusAll(17);
            DrawStyleBox(box, new Rect2(at.X - 17, at.Y - 17, Long + 46, 34));
            Icon(i, at + new Vector2(3, 0), ink, 1 + beat * 0.12f);
            var bar = new Rect2(at.X + 24, at.Y - 7, Long - 10, 14);
            Pill(bar, Hollow);
            if (_late[i] > _shown[i] + 0.004f) Pill(bar with { Size = new Vector2(bar.Size.X * _late[i], bar.Size.Y) }, Ivory with { A = 0.55f });
            Pill(bar with { Size = new Vector2(bar.Size.X * Mathf.Clamp(_shown[i], 0, 1), bar.Size.Y) }, ink);
        }
    }

    /// <summary>What the last good meal does, above the bars, and the time left.</summary>
    void DrawPerk()
    {
        if (_perk == Perk.None) return;
        var at = new Vector2(20, 20 - Row);
        var ink = new Color(0.62f, 0.78f, 0.42f);
        var box = new StyleBoxFlat { BgColor = Back };
        box.SetCornerRadiusAll(17);
        DrawStyleBox(box, new Rect2(at.X - 17, at.Y - 17, Long + 46, 34));
        // A bowl, and its steam.
        var bowl = at + new Vector2(3, 1);
        DrawColoredPolygon([.. Enumerable.Range(0, 13).Select(k => k / 12f * Mathf.Pi).Select(a => bowl + new Vector2(Mathf.Cos(a) * 11, Mathf.Sin(a) * 9))], ink);
        foreach (float x in new[] { -5f, 0, 5 }) DrawPolyline([.. Enumerable.Range(0, 6).Select(k => bowl + new Vector2(x + Mathf.Sin(k * 1.4f) * 1.6f, -3 - k * 1.7f))], ink, 1.6f, true);
        var font = GetThemeDefaultFont();
        DrawString(font, at + new Vector2(24, 6), Txt.T("perk." + _perk), HorizontalAlignment.Left, -1, 17, Ivory);
        DrawString(font, at + new Vector2(24, 6), $"{(int)_perkLeft / 60}:{(int)_perkLeft % 60:00}", HorizontalAlignment.Right, Long - 12, 17, ink);
    }

    void Pill(Rect2 r, Color c)
    {
        if (r.Size.X < 2) return;
        var s = new StyleBoxFlat { BgColor = c };
        s.SetCornerRadiusAll((int)Mathf.Min(7, r.Size.X / 2));
        DrawStyleBox(s, r);
    }

    /// <summary>A heart, a drop, a fish.</summary>
    void Icon(int which, Vector2 at, Color ink, float size)
    {
        Vector2 P(float x, float y) => at + new Vector2(x, y) * size;
        switch (which)
        {
            case 0:
                DrawColoredPolygon([.. Enumerable.Range(0, 28).Select(k => k / 28f * Mathf.Tau).Select(a => P(0.62f * 16 * Mathf.Pow(Mathf.Sin(a), 3), -0.62f * (13 * Mathf.Cos(a) - 5 * Mathf.Cos(2 * a) - 2 * Mathf.Cos(3 * a) - Mathf.Cos(4 * a))))], ink);
                break;
            case 1:
                DrawColoredPolygon([P(0, -12), .. Enumerable.Range(0, 17).Select(k => Mathf.Lerp(-0.45f, Mathf.Pi + 0.45f, k / 16f)).Select(a => P(Mathf.Cos(a) * 7.6f, 3.4f + Mathf.Sin(a) * 7.6f))], ink);
                break;
            default:
                DrawColoredPolygon([.. Enumerable.Range(0, 24).Select(k => k / 24f * Mathf.Tau).Select(a => P(-2 + Mathf.Cos(a) * 9.5f, Mathf.Sin(a) * 5.6f))], ink);
                DrawColoredPolygon([P(5, 0), P(12.5f, -6.5f), P(10.5f, 0), P(12.5f, 6.5f)], ink);
                DrawCircle(P(-7, -1.2f), 1.5f * size, Back with { A = 1 });
                break;
        }
    }
}
