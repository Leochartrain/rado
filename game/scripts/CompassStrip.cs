using System;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>A strip at the top of the screen: cardinal points, where the wind blows, the course drawn on the chart, the raft when away from it, and with a compass the nearest island.</summary>
public partial class CompassStrip : Control
{
    const float Span = 62; // degrees shown each side
    static readonly Color Ivory = new(0.96f, 0.93f, 0.86f), Saffron = new(0.95f, 0.62f, 0.13f), Sea = new(0.36f, 0.75f, 0.80f), Red = new(1.0f, 0.42f, 0.32f);
    readonly string[] _points = Txt.T("compass.points").Split(' ');
    float _facing;
    World? _world;

    /// <summary>North is -Z, east is +X.</summary>
    static float Bearing(System.Numerics.Vector2 d) => Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Y));

    public void Refresh(World w, System.Numerics.Vector2 view)
    {
        (_world, _facing) = (w, Bearing(view));
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_world is not { } w) return;
        float half = Size.X / 2;
        DrawRect(new Rect2(0, 0, Size.X, 34), new Color(0.04f, 0.12f, 0.14f, 0.55f));
        float Off(float bearing) => Mathf.Wrap(bearing - _facing, -180, 180);
        float X(float off) => half + off / Span * half;
        Color Faded(Color c, float off) => c with { A = Mathf.SmoothStep(Span, Span * 0.7f, Mathf.Abs(off)) };
        var font = ThemeDB.FallbackFont;
        for (int k = 0; k < 24; k++)
        {
            float off = Off(k * 15);
            if (Mathf.Abs(off) >= Span) continue;
            if (k % 3 != 0) { DrawLine(new Vector2(X(off), 22), new Vector2(X(off), 30), Faded(Ivory, off), 1.5f, true); continue; }
            DrawString(font, new Vector2(X(off) - 30, 25), _points[k / 3], HorizontalAlignment.Center, 60, k % 6 == 0 ? 22 : 15, Faded(k == 0 ? Saffron : Ivory, off));
        }
        DrawColoredPolygon([new(half - 6, 0), new(half + 6, 0), new(half, 8)], Ivory);
        // Marks close to each other write on separate lines.
        var lines = new System.Collections.Generic.List<float>();
        void Mark(float bearing, Color c, string text, bool arrow)
        {
            float off = Mathf.Clamp(Off(bearing), -Span * 0.96f, Span * 0.96f), x = X(off); // kept at the edge: turn that way
            if (arrow) DrawColoredPolygon([new(x - 6, 48), new(x + 6, 48), new(x, 37)], c);
            else DrawCircle(new Vector2(x, 43), 5, c, antialiased: true);
            int line = 0;
            foreach (float other in lines) if (Mathf.Abs(other - x) < 95) line++;
            lines.Add(x);
            DrawString(font, new Vector2(x - 60, 64 + line * 17), text, HorizontalAlignment.Center, 120, 14, c);
        }
        var at = new System.Numerics.Vector2(w.Player.Eyes.X, w.Player.Eyes.Z);
        if (w.LandAt is { } land) Mark(Bearing(land - at), Saffron, Txt.T("compass.land", Mathf.RoundToInt(System.Numerics.Vector2.Distance(land, at) / 10) * 10), false);
        if (w.Course is { } goal) Mark(Bearing(goal - at), Red, Txt.T("compass.course", Mathf.RoundToInt(System.Numerics.Vector2.Distance(goal, at) / 10) * 10), false);
        var home = new System.Numerics.Vector2(w.Raft.Position.X, w.Raft.Position.Z);
        if (!w.Player.Carried) Mark(Bearing(home - at), Sea, Txt.T("compass.raft"), false);
        if (w.Raft.Bow is { } bow && w.Player.Carried) Mark(Bearing(bow), new Color(0.62f, 0.78f, 0.42f), Txt.T("compass.bow"), true);
        Mark(Bearing(w.Wind.Direction), Ivory with { A = 0.75f }, Txt.T("compass.wind"), true);
    }
}
