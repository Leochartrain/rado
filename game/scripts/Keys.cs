using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rado.Client;

/// <summary>Everything the player can bind to a key or a mouse button. Escape and the wheel stay fixed.</summary>
public enum Act { Forward, Back, Left, Right, Up, Dive, Main, Second, Use, Turn, Remove, Bag, Help, Look, Map, Slot1, Slot2, Slot3, Slot4, Slot5, Slot6, Slot7, Slot8, Slot9, Slot10 }

/// <summary>Key bindings, by physical position. Positive code: key; negative: mouse button.</summary>
public static class Keys
{
    static readonly Dictionary<Act, int> Defaults = new()
    {
        [Act.Forward] = (int)Key.W, [Act.Back] = (int)Key.S, [Act.Left] = (int)Key.A, [Act.Right] = (int)Key.D,
        [Act.Up] = (int)Key.Space, [Act.Dive] = (int)Key.Ctrl, [Act.Main] = -(int)MouseButton.Left, [Act.Second] = -(int)MouseButton.Right,
        [Act.Use] = (int)Key.E, [Act.Turn] = (int)Key.R, [Act.Remove] = (int)Key.X, [Act.Bag] = (int)Key.Tab, [Act.Help] = (int)Key.H,
        [Act.Look] = (int)Key.C, [Act.Map] = (int)Key.V,
        [Act.Slot1] = (int)Key.Key1, [Act.Slot2] = (int)Key.Key2, [Act.Slot3] = (int)Key.Key3, [Act.Slot4] = (int)Key.Key4, [Act.Slot5] = (int)Key.Key5,
        [Act.Slot6] = (int)Key.Key6, [Act.Slot7] = (int)Key.Key7, [Act.Slot8] = (int)Key.Key8, [Act.Slot9] = (int)Key.Key9, [Act.Slot10] = (int)Key.Key0,
    };
    static readonly Dictionary<Act, int> Bound = new(Defaults);

    public static int Code(Act a) => Bound[a];
    public static void Reset() { foreach (var (a, c) in Defaults) Bound[a] = c; }

    public static bool Held(Act a) => Bound[a] > 0 ? Input.IsPhysicalKeyPressed((Key)Bound[a]) : Input.IsMouseButtonPressed((MouseButton)(-Bound[a]));

    /// <summary>The code of a press, 0 for anything that cannot be bound.</summary>
    public static int CodeOf(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false } k when k.PhysicalKeycode is not (Key.None or Key.Escape) => (int)k.PhysicalKeycode,
        InputEventMouseButton { Pressed: true } m when m.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1 or MouseButton.Xbutton2 => -(int)m.ButtonIndex,
        _ => 0,
    };

    public static Act? Pressed(InputEvent e) => CodeOf(e) is var c and not 0 && Bound.Any(m => m.Value == c) ? Bound.First(m => m.Value == c).Key : null;

    /// <summary>An action already on that key takes the old one: nothing ever ends up unbound or doubled.</summary>
    public static void Bind(Act a, int code)
    {
        if (code == 0 || !Named(code)) return;
        foreach (var other in Bound.Where(m => m.Value == code).Select(m => m.Key).ToList()) Bound[other] = Bound[a];
        Bound[a] = code;
    }

    public static void Load(ConfigFile f)
    {
        Reset();
        var read = Defaults.Keys.Where(a => f.HasSectionKey("keys", a.ToString())).ToDictionary(a => a, a => (int)f.GetValue("keys", a.ToString()));
        // An action newer than the file takes its usual key, or a free one: the player's own choices stay.
        foreach (var (a, c) in Defaults)
            if (!read.ContainsKey(a)) read[a] = new[] { c, (int)Key.C, (int)Key.V, (int)Key.B, (int)Key.N, (int)Key.G, (int)Key.F, (int)Key.T }.Concat(Defaults.Values).First(k => !read.ContainsValue(k));
        if (read.Values.Distinct().Count() == read.Count && read.Values.All(Named)) foreach (var (a, c) in read) Bound[a] = c;
    }
    public static void Save(ConfigFile f) { foreach (var (a, c) in Bound) f.SetValue("keys", a.ToString(), c); }

    static bool Named(int code) => code < 0 ? -code is 1 or 2 or 3 or 8 or 9 : code != 0 && code != (int)Key.Escape && OS.GetKeycodeString((Key)code) != "";

    public static string Name(Act a) => Name(Bound[a]);

    static string Name(int code)
    {
        if (code < 0) return Txt.T("mouse." + -code);
        var key = (Key)code;
        if (key is >= Key.Key0 and <= Key.Key9) return ((char)code).ToString();
        string word = "key." + key;
        if (Txt.Has(word)) return Txt.T(word);
        // The letter printed on this keyboard: W is Z on a French one.
        if (DisplayServer.GetName() != "headless" && key < Key.Special && DisplayServer.KeyboardGetLabelFromPhysical(key) is var label and not Key.None) key = label;
        return OS.GetKeycodeString(key);
    }
}
