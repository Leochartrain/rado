using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;
using N = System.Numerics;

namespace Rado.Client;

/// <summary>The chart: islands already seen, the raft, the wind, and the course the player draws on it. North is up.</summary>
public partial class Chart : Control
{
    static readonly Color Paper = new(0.86f, 0.79f, 0.62f), Ink = new(0.20f, 0.15f, 0.11f), Red = new(0.70f, 0.16f, 0.10f), Water = new(0.45f, 0.62f, 0.62f), Land = new(0.62f, 0.60f, 0.36f), Ash = new(0.36f, 0.32f, 0.30f), Coral = new(0.93f, 0.89f, 0.76f);
    World? _world;
    N.Vector2 _middle;
    float _scale = 0.55f; // pixels per metre
    bool _dragged;
    readonly Dictionary<long, Vector2[][]> _shapes = [];
    public event Action? Closed;

    /// <summary>The name of an island, always the same for the same one.</summary>
    public static string NameOf(Landfall l)
    {
        if (l.Id == Archipelago.HomeId) return T("isle.home");
        var all = T("isle." + l.Kind).Split('|');
        ulong h = unchecked((ulong)l.Id * 0x9E3779B97F4A7C15);
        return all[(int)((h >> 33) % (ulong)all.Length)];
    }

    /// <summary>North, north-east… as words.</summary>
    public static string Toward(N.Vector2 d) => T("chart.points").Split('|')[Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(d.X, -d.Y) / (Mathf.Pi / 4)), 8)];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        (Visible, ClipContents) = (false, true);
    }

    public void Open(World w)
    {
        _world = w;
        _middle = Raft;
        Visible = true;
    }

    public override void _Process(double delta) { if (Visible) QueueRedraw(); }

    N.Vector2 Raft => new(_world!.Raft.Position.X, _world.Raft.Position.Z);
    Rect2 Sheet => new(Size * new Vector2(0.12f, 0.07f), Size * new Vector2(0.76f, 0.86f));
    Vector2 At(N.Vector2 p) => Sheet.GetCenter() + (p - _middle).G() * _scale;
    N.Vector2 Under(Vector2 s) => ((s - Sheet.GetCenter()) / _scale).S() + _middle;
    IEnumerable<Landfall> Known => _world!.Sighted.Select(_world.Sea.Find).OfType<Landfall>();

    public override void _GuiInput(InputEvent e)
    {
        if (_world is not { } w) return;
        if (e is InputEventMouseMotion m && (m.ButtonMask & MouseButtonMask.Left) != 0)
        {
            _dragged |= m.Relative.Length() > 2;
            if (_dragged) _middle -= (m.Relative / _scale).S();
        }
        if (e is not InputEventMouseButton b) return;
        if (b.Pressed && b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            // What is under the pointer stays there.
            var hold = Under(b.Position);
            _scale = Mathf.Clamp(_scale * (b.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1 / 1.2f), 0.08f, 2.2f);
            _middle += hold - Under(b.Position);
        }
        if (b.ButtonIndex == MouseButton.Right && b.Pressed) w.Course = null;
        if (b.ButtonIndex != MouseButton.Left) return;
        if (b.Pressed) { _dragged = false; if (!Sheet.Grow(30).HasPoint(b.Position)) Closed?.Invoke(); return; }
        if (!_dragged && Sheet.HasPoint(b.Position)) Choose(Under(b.Position));
    }

    /// <summary>A course to this place, or to the island close to it.</summary>
    public void Choose(N.Vector2 p) =>
        _world!.Course = Known.Where(l => N.Vector2.Distance(l.Centre, p) < 60 + 14 / _scale).MinBy(l => N.Vector2.Distance(l.Centre, p))?.Centre ?? p;

    /// <summary>Shoreline, and the shore of the lagoon when there is one.</summary>
    Vector2[][] Shape(Landfall l)
    {
        if (_shapes.TryGetValue(l.Id, out var known)) return known;
        List<Vector2> outer = [], inner = [];
        for (int k = 0; k < 56; k++)
        {
            float a = k * Mathf.Tau / 56, d = 66;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float Inland(float r) => l.Isle.Inland(l.Centre.X + dir.X * r, l.Centre.Y + dir.Y * r);
            while (d > 1 && Inland(d) < 0) d -= 0.7f;
            if (l.Kind != IslandKind.Atoll) { outer.Add(dir * d); continue; }
            if (d <= 1) continue; // the pass
            outer.Add(dir * d);
            while (d > 1 && Inland(d) >= 0) d -= 0.7f;
            inner.Add(dir * d);
        }
        if (l.Kind == IslandKind.Atoll)
        {
            // A ring open at the pass: out along the sea, back along the lagoon.
            int gap = Enumerable.Range(0, outer.Count).MaxBy(k => outer[k].DistanceTo(outer[(k + 1) % outer.Count])) + 1;
            outer = [.. outer.Skip(gap), .. outer.Take(gap)];
            inner = [.. inner.Skip(gap), .. inner.Take(gap)];
            inner.Reverse();
            outer.AddRange(inner);
        }
        return _shapes[l.Id] = [[.. outer]];
    }

    public override void _Draw()
    {
        if (_world is not { } w) return;
        var font = ThemeDB.FallbackFont;
        var sheet = Sheet;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.05f, 0.06f, 0.62f));
        DrawRect(new Rect2(sheet.Position + new Vector2(8, 10), sheet.Size), new Color(0, 0, 0, 0.35f));
        DrawRect(sheet, Paper);
        void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            // Kept on the sheet.
            if (!sheet.HasPoint(a) && !sheet.HasPoint(b)) return;
            if (!sheet.HasPoint(a)) (a, b) = (b, a);
            for (int k = 0; k < 12 && !sheet.HasPoint(b); k++) b = a.Lerp(b, 0.8f);
            DrawLine(a, b, c, width, true);
        }
        void Write(Vector2 at, string text, int size, Color c, float wide = 260) { if (sheet.Grow(-14).HasPoint(at)) DrawString(font, at - new Vector2(wide / 2, 0), text, HorizontalAlignment.Center, wide, size, c); }
        // Squares of half a kilometre.
        const float grid = 500;
        var (from, to) = (Under(sheet.Position), Under(sheet.End));
        for (float x = Mathf.Ceil(from.X / grid) * grid; x < to.X; x += grid) DrawLine(new Vector2(At(new(x, 0)).X, sheet.Position.Y), new Vector2(At(new(x, 0)).X, sheet.End.Y), Ink with { A = 0.13f }, 1);
        for (float z = Mathf.Ceil(from.Y / grid) * grid; z < to.Y; z += grid) DrawLine(new Vector2(sheet.Position.X, At(new(0, z)).Y), new Vector2(sheet.End.X, At(new(0, z)).Y), Ink with { A = 0.13f }, 1);

        var raft = At(Raft);
        if (w.Course is { } goal)
        {
            var g = At(goal);
            float len = raft.DistanceTo(g);
            for (float k = 0; k < len; k += 16) Line(raft.Lerp(g, k / len), raft.Lerp(g, Mathf.Min(1, (k + 9) / len)), Red, 2.5f);
        }
        foreach (var l in Known)
        {
            var at = At(l.Centre);
            if (!sheet.Grow(-24).HasPoint(at)) continue;
            float k = Mathf.Max(_scale, 0.16f);
            bool been = w.Visited.Contains(l.Id);
            foreach (var shape in Shape(l))
            {
                var pts = shape.Select(p => at + p * k).ToArray();
                for (int ring = 2; ring > 0; ring--) DrawPolyline([.. pts.Select(p => at + (p - at) * (1 + ring * 0.13f)), at + (pts[0] - at) * (1 + ring * 0.13f)], Water with { A = 0.30f }, 1.5f, true);
                if (Geometry2D.TriangulatePolygon(pts).Length > 0) DrawColoredPolygon(pts, (l.Kind switch { IslandKind.Volcano => Ash, IslandKind.Atoll => Coral, _ => Land }) with { A = been ? 1 : 0.55f });
                DrawPolyline([.. pts, pts[0]], Ink, 1.8f, true);
            }
            if (l.Kind == IslandKind.Volcano) DrawArc(at, 5 + 9 * k, 0, Mathf.Tau, 20, Coral, 2, true);
            string name = NameOf(l);
            Write(at + new Vector2(0, 62 * k + 20), name, 17, Ink);
            string state = w.Emptied.Contains(l.Id) ? T("chart.emptied") : been ? T("chart.visited") : T("chart.seen");
            if (_scale > 0.2f) Write(at + new Vector2(0, 62 * k + 38), state, 13, Ink with { A = 0.65f });
        }
        if (w.Course is { } end && At(end) is var x0 && sheet.Grow(-10).HasPoint(x0))
        {
            DrawLine(x0 - new Vector2(9, 9), x0 + new Vector2(9, 9), Red, 4, true);
            DrawLine(x0 - new Vector2(9, -9), x0 + new Vector2(9, -9), Red, 4, true);
            Write(x0 + new Vector2(0, -18), $"{Mathf.RoundToInt(N.Vector2.Distance(end, Raft) / 10) * 10} m", 16, Red);
        }
        // The raft, pointing where it goes.
        if (sheet.HasPoint(raft))
        {
            var v = w.Raft.Velocity.G();
            float a = v.Length() > 0.05f ? v.Angle() : 0;
            Vector2 P(float ang, float r) => raft + Vector2.FromAngle(a + ang) * r;
            DrawColoredPolygon([P(0, 15), P(2.4f, 11), P(Mathf.Pi, 5), P(-2.4f, 11)], Red);
            Write(raft + new Vector2(0, 28), T("chart.raft"), 14, Red);
        }
        // Rose and wind, in the corner.
        var rose = new Vector2(sheet.End.X - 82, sheet.Position.Y + 92);
        DrawCircle(rose, 52, Paper.Darkened(0.06f));
        DrawArc(rose, 52, 0, Mathf.Tau, 48, Ink, 1.5f, true);
        for (int p = 0; p < 4; p++)
        {
            var d = Vector2.Up.Rotated(p * Mathf.Pi / 2);
            DrawColoredPolygon([rose + d * 46, rose + d.Orthogonal() * 6, rose - d.Orthogonal() * 6], p == 0 ? Red : Ink);
        }
        DrawString(font, rose + new Vector2(-20, -58), "N", HorizontalAlignment.Center, 40, 18, Red);
        var wind = w.Wind.Direction.G();
        var tail = new Vector2(rose.X, rose.Y + 108);
        DrawLine(tail - wind * 28, tail + wind * 22, Ink, 3, true);
        DrawColoredPolygon([tail + wind * 34, tail + wind * 18 + wind.Orthogonal() * 9, tail + wind * 18 - wind.Orthogonal() * 9], Ink);
        DrawString(font, tail + new Vector2(-50, 54), T("compass.wind"), HorizontalAlignment.Center, 100, 16, Ink);

        DrawRect(sheet.Grow(-9), Ink with { A = 0.6f }, false, 1.5f);
        DrawRect(sheet, Ink, false, 3);
        DrawString(font, sheet.Position + new Vector2(28, 44), T("chart.title"), HorizontalAlignment.Left, 600, 28, Ink);
        // Scale.
        float metres = _scale > 0.5f ? 100 : _scale > 0.2f ? 200 : 500;
        var foot = new Vector2(sheet.Position.X + 30, sheet.End.Y - 30);
        DrawLine(foot, foot + new Vector2(metres * _scale, 0), Ink, 3);
        DrawString(font, foot + new Vector2(0, -9), $"{metres:0} m", HorizontalAlignment.Left, 120, 15, Ink);
        DrawString(font, new Vector2(sheet.Position.X, sheet.End.Y - 22), T("chart.help"), HorizontalAlignment.Center, sheet.Size.X, 16, Ink with { A = 0.8f });
    }
}
