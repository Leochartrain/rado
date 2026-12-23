using System.Collections.Generic;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>What was just gathered: its picture and how many, sliding in at the bottom right. The same thing again adds up on its line.</summary>
public partial class PickupFeed : Control
{
    const float Wide = 372, High = 82, Stay = 3.6f;
    const int Most = 7;

    sealed class Line
    {
        public required PanelContainer Box;
        public required TextureRect Pic;
        public required Label Count, Under;
        public required Item Item;
        public string Note = "";
        public int N;
        public float Age, Pop, Y;
    }
    readonly List<Line> _lines = []; // the newest last
    float _last = 9;

    public void Add(Item item, int n, Texture2D pic, string note = "")
    {
        if (_lines.Find(l => l.Item == item && l.Note == note && l.Age < Stay) is { } same)
        {
            same.N += n;
            (same.Age, same.Pop) = (Mathf.Min(same.Age, 0.35f), 1);
            return;
        }
        var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(Wide, High - 8), Modulate = Colors.Transparent };
        var back = new StyleBoxFlat { BgColor = new Color(0.03f, 0.11f, 0.13f, 0.82f), BorderColor = new Color(0.93f, 0.62f, 0.16f), BorderWidthRight = 5, ContentMarginLeft = 8, ContentMarginRight = 16, ContentMarginTop = 4, ContentMarginBottom = 4 };
        back.SetCornerRadiusAll(6);
        box.AddThemeStyleboxOverride("panel", back);
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        box.AddChild(row);
        var view = new TextureRect { Texture = pic, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(72, 66), PivotOffset = new Vector2(36, 33), MouseFilter = MouseFilterEnum.Ignore };
        row.AddChild(view);
        var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        words.AddThemeConstantOverride("separation", -3);
        row.AddChild(words);
        Label Word(Control to, int size, Color c)
        {
            var l = new Label { MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", c);
            to.AddChild(l);
            return l;
        }
        var name = Word(words, 20, new Color(0.94f, 0.91f, 0.82f));
        name.Text = T("item." + item);
        (name.ClipText, name.TextOverrunBehavior) = (true, TextServer.OverrunBehavior.TrimEllipsis);
        var under = Word(words, 15, new Color(0.94f, 0.91f, 0.82f, 0.62f));
        var count = Word(row, 34, new Color(0.96f, 0.68f, 0.22f));
        AddChild(box);
        // Several at once come one after the other.
        float wait = Mathf.Max(0, 0.11f - _last);
        _last = -wait;
        _lines.Add(new Line { Box = box, Pic = view, Count = count, Under = under, Item = item, Note = note, N = n, Age = -wait, Pop = 1 });
        if (_lines.Count > Most) { _lines[0].Box.QueueFree(); _lines.RemoveAt(0); }
    }

    public void Refresh(World w, float dt)
    {
        _last += dt;
        for (int i = _lines.Count - 1; i >= 0; i--)
        {
            var l = _lines[i];
            l.Age += dt;
            if (l.Age > Stay + 0.4f) { l.Box.QueueFree(); _lines.RemoveAt(i); continue; }
            if (l.Age > 0) l.Pop = Mathf.MoveToward(l.Pop, 0, dt / 0.35f);
            float enter = Mathf.Clamp(l.Age / 0.28f, 0, 1), leave = Mathf.Clamp((l.Age - Stay) / 0.4f, 0, 1);
            float slide = Mathf.Pow(1 - enter, 3) + leave * leave * 0.35f;
            float y = -(_lines.Count - i) * High;
            l.Y = l.Age <= dt * 2 ? y : Mathf.Lerp(l.Y, y, 1 - Mathf.Exp(-dt * 14));
            l.Box.Position = new Vector2(-Wide + slide * (Wide + 60), l.Y);
            l.Box.Modulate = Colors.White with { A = Mathf.Min(enter * 1.6f, 1) * (1 - leave) };
            l.Pic.Scale = Vector2.One * (1 + 0.38f * Mathf.Sin(l.Pop * Mathf.Pi));
            l.Count.Text = $"+{l.N}";
            l.Under.Text = l.Note != "" ? l.Note : T("feed.total", w.Inventory[l.Item]);
        }
    }
}
