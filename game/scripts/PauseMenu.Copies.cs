using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;
using static Rado.Client.Txt;

namespace Rado.Client;

/// <summary>The page to go back to an earlier state of the game.</summary>
public partial class PauseMenu
{
    public event Action<SaveStore.Copy>? Returned;
    /// <summary>Where the page finds them, the latest first.</summary>
    public Func<IReadOnlyList<SaveStore.Copy>> Copies = () => [];
    VBoxContainer? _shelf;
    readonly List<Button> _takes = [];

    public bool OnCopies => _shelf is { Visible: true };
    /// <summary>For the self-test.</summary>
    public IReadOnlyList<Button> Takes => _takes;

    /// <summary>Built anew each time it is opened: the files may have changed.</summary>
    public void ShowCopies(bool on)
    {
        _main.Visible = !on;
        _dim.Color = on ? Veil with { A = 0.88f } : Veil;
        if (!on) { if (_shelf != null) _shelf.Visible = false; return; }
        _shelf?.Free();
        _takes.Clear();
        _shelf = Column(_center, 940, 14);
        Title(_shelf, T("copies.title"), 44);
        Small(_shelf, T("copies.about"));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(940, 430), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _shelf.AddChild(scroll);
        var list = Column(scroll, 920, 8);
        foreach (var copy in Copies())
        {
            if (copy.Summary() is not { } about) continue;
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(920, 50) };
            row.AddThemeConstantOverride("separation", 16);
            list.AddChild(row);
            var name = new Label { Text = $"{When(copy.When)}\n{T("copies.row", about.Day, about.Squares, about.Things)}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            name.AddThemeFontSizeOverride("font_size", 19);
            row.AddChild(name);
            Button take = null!;
            bool sure = false;
            take = Button(row, "copies.take", () =>
            {
                if (sure) { Returned?.Invoke(copy); return; }
                (sure, take.Text) = (true, T("copies.confirm"));
            });
            take.CustomMinimumSize = new Vector2(300, 48);
            _takes.Add(take);
        }
        if (_takes.Count == 0) Small(list, T("copies.none"));
        Button(_shelf, "menu.back", () => ShowCopies(false));
    }

    static string When(DateTime t) =>
        T("copies.when", t.Date == DateTime.Today ? T("copies.today") : t.Date == DateTime.Today.AddDays(-1) ? T("copies.yesterday") : $"{t:dd/MM/yyyy}", t.Hour, $"{t:mm}");

    static void Small(Control parent, string text)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.75f) };
        l.AddThemeFontSizeOverride("font_size", 18);
        parent.AddChild(l);
    }
}
