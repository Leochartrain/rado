using System.Collections.Generic;
using System.Text.Json;
using Godot;
using N = System.Numerics;

namespace Rado.Client;

public static class Conv
{
    public static Vector3 G(this N.Vector3 v) => new(v.X, v.Y, v.Z);
    public static Quaternion G(this N.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    public static Vector2 G(this N.Vector2 v) => new(v.X, v.Y);
    public static N.Vector2 S(this Vector2 v) => new(v.X, v.Y);
    public static N.Vector3 S(this Vector3 v) => new(v.X, v.Y, v.Z);
}

/// <summary>Externalised strings (game/text/fr.json). &lt;Use&gt; in a text becomes the key bound to that action.</summary>
public static partial class Txt
{
    static readonly Dictionary<string, string> Map = JsonSerializer.Deserialize<Dictionary<string, string>>(
        FileAccess.GetFileAsString("res://text/fr.json"))!;
    public static string T(string key, params object[] args) =>
        Map.TryGetValue(key, out var s) ? Binding().Replace(args.Length > 0 ? string.Format(s, args) : s, m => Keys.Name(System.Enum.Parse<Act>(m.Groups[1].Value))) : key;
    public static bool Has(string key) => Map.ContainsKey(key);

    [System.Text.RegularExpressions.GeneratedRegex("<([A-Z][a-z]+\\d*)>")]
    private static partial System.Text.RegularExpressions.Regex Binding();
}
