using System.Collections.Generic;
using System.Text.Json;
using Godot;
using N = System.Numerics;

namespace Rado.Client;

public static class Conv
{
    public static Vector3 G(this N.Vector3 v) => new(v.X, v.Y, v.Z);
    public static Quaternion G(this N.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    public static N.Vector3 S(this Vector3 v) => new(v.X, v.Y, v.Z);
}

/// <summary>Externalised strings (game/text/fr.json).</summary>
public static class Txt
{
    static readonly Dictionary<string, string> Map = JsonSerializer.Deserialize<Dictionary<string, string>>(
        FileAccess.GetFileAsString("res://text/fr.json"))!;
    public static string T(string key, params object[] args) =>
        Map.TryGetValue(key, out var s) ? (args.Length > 0 ? string.Format(s, args) : s) : key;
}
