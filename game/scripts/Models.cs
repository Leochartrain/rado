using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rado.Client;

/// <summary>CC0 models from Poly Haven (docs/THIRD_PARTY.md), centred and scaled to a size in metres.</summary>
public static class Models
{
    static readonly Dictionary<string, (PackedScene scene, Aabb box)> Cache = [];

    public static Node3D Add(Node parent, string name, float longest, Vector3 pos = default, Vector3 rotDeg = default)
    {
        if (!Cache.TryGetValue(name, out var m))
        {
            var scene = GD.Load<PackedScene>($"res://assets/polyhaven/{name}/{name}.gltf");
            var probe = scene.Instantiate<Node3D>();
            Cache[name] = m = (scene, Box(probe, Transform3D.Identity) ?? new Aabb());
            probe.Free();
        }
        float k = longest / m.box.GetLongestAxisSize();
        var holder = new Node3D { Position = pos, RotationDegrees = rotDeg };
        var body = m.scene.Instantiate<Node3D>();
        body.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * k), -m.box.GetCenter() * k) * body.Transform;
        holder.AddChild(body);
        parent.AddChild(holder);
        return holder;
    }

    /// <summary>The same, standing on the floor. The front of the models is +Z.</summary>
    public static Node3D Stand(Node parent, string name, float longest, Vector3 pos = default, float turn = 0)
    {
        var n = Add(parent, name, longest, pos, new Vector3(0, turn, 0));
        var box = Cache[name].box;
        n.Position += Vector3.Up * box.Size.Y / 2 * longest / box.GetLongestAxisSize();
        return n;
    }

    static Aabb? Box(Node n, Transform3D t)
    {
        if (n is Node3D n3) t *= n3.Transform;
        Aabb? all = n is MeshInstance3D mi ? t * mi.GetAabb() : null;
        foreach (var c in n.GetChildren())
            if (Box(c, t) is { } b) all = all?.Merge(b) ?? b;
        return all;
    }

    /// <summary>First mesh of an imported scene.</summary>
    public static Mesh MeshOf(string path)
    {
        var root = GD.Load<PackedScene>(path).Instantiate();
        var mesh = root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().First().Mesh;
        root.Free();
        return mesh;
    }

    static StandardMaterial3D[]? _deck;
    /// <summary>Grey weathered planks, three tints.</summary>
    public static StandardMaterial3D[] Deck => _deck ??= new[] { new Color(1f, 0.93f, 0.84f), new Color(0.86f, 0.76f, 0.66f), new Color(1.0f, 0.86f, 0.70f) }
        .Select(c => new StandardMaterial3D
        {
            AlbedoColor = c, AlbedoTexture = Tex("wood_planks_grey/diff.jpg"),
            NormalEnabled = true, NormalTexture = Tex("wood_planks_grey/nor.jpg"), NormalScale = 1.2f,
            RoughnessTexture = Tex("wood_planks_grey/arm.jpg"), RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Green,
            AOEnabled = true, AOTexture = Tex("wood_planks_grey/arm.jpg"), AOTextureChannel = BaseMaterial3D.TextureChannel.Red,
            Uv1Triplanar = true, Uv1Scale = Vector3.One * 0.62f,
        }).ToArray();

    public static Texture2D Tex(string path) => GD.Load<Texture2D>("res://assets/polyhaven/" + path);
}
