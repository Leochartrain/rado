using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Models of resources, building pieces and stations. Our own shapes, plus CC0 models (docs/THIRD_PARTY.md).</summary>
public static class Props
{
    static StandardMaterial3D[] Wood => Models.Deck;
    static StandardMaterial3D Grain(Color c, float metal = 0, float rough = 0.95f, float scale = 2.5f) => new()
    {
        AlbedoColor = c, AlbedoTexture = Models.Tex("sand/diff.jpg"), Uv1Triplanar = true, Uv1Scale = Vector3.One * scale, Roughness = rough, Metallic = metal,
        NormalEnabled = true, NormalTexture = Models.Tex("sand/nor.jpg"), NormalScale = 1.2f,
    };
    static readonly StandardMaterial3D Stone = Grain(new Color(0.62f, 0.64f, 0.66f)), Sand = Grain(new Color(1.35f, 1.2f, 0.9f)), Clay = Grain(new Color(1.0f, 0.46f, 0.30f)),
        Ore = Grain(new Color(0.52f, 0.36f, 0.28f), 0.2f, 0.7f), Vein = Mats.Std(new Color(0.72f, 0.72f, 0.75f), 0.3f, 0.9f),
        CopperRock = Grain(new Color(0.42f, 0.52f, 0.46f), 0.1f, 0.8f), Copper = Mats.Std(new Color(0.86f, 0.44f, 0.24f), 0.32f, 0.9f),
        Rust = Grain(new Color(0.62f, 0.34f, 0.20f), 0.5f, 0.75f), Steel = Mats.Std(new Color(0.58f, 0.60f, 0.62f), 0.38f, 0.9f),
        Skin = Grain(new Color(0.95f, 0.72f, 0.42f)), Beetroot = Grain(new Color(0.62f, 0.10f, 0.24f)), Straw = Grain(new Color(1.0f, 0.82f, 0.46f)),
        Flesh = Grain(new Color(0.62f, 0.20f, 0.17f), 0.45f, 9), Hide = Mats.Std(new Color(0.36f, 0.42f, 0.46f), 0.5f), Seared = Grain(new Color(0.56f, 0.33f, 0.17f), 0.7f, 9), Crust = Mats.Std(new Color(0.20f, 0.13f, 0.09f), 0.8f), Char = Mats.Std(new Color(0.07f, 0.045f, 0.03f), 0.9f),
        Fresh = Mats.Std(new Color(0.20f, 0.50f, 0.62f), 0.1f), Salty = Mats.Std(new Color(0.24f, 0.44f, 0.30f), 0.12f), Sack = Grain(new Color(0.92f, 0.78f, 0.55f), scale: 5), Roast = Grain(new Color(0.55f, 0.32f, 0.14f)), Soil = Grain(new Color(0.30f, 0.21f, 0.14f)), Green = Mats.Std(new Color(0.24f, 0.36f, 0.12f), 0.7f), Palm = TwoSided(new Color(0.38f, 0.47f, 0.14f)), DryPalm = TwoSided(new Color(0.66f, 0.54f, 0.27f)),
        Hammock = TwoSided(new Color(0.72f, 0.42f, 0.24f)), Husk = Grain(new Color(0.50f, 0.34f, 0.20f), scale: 6), Weed = TwoSided(new Color(0.62f, 0.60f, 0.12f)), Ember = new() { AlbedoColor = new Color(1, 0.5f, 0.15f), EmissionEnabled = true, Emission = new Color(1, 0.35f, 0.08f), EmissionEnergyMultiplier = 3 };
    static StandardMaterial3D TwoSided(Color c) => new() { AlbedoColor = c, Roughness = 0.75f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    static readonly Mesh Leaf = Shapes.PalmLeaf(), Pebble = Shapes.Lump(4, 0.75f, new Vector3(1, 0.7f, 0.85f)), Heap = Shapes.Lump(9, 0.35f, new Vector3(1, 0.42f, 0.9f)),
        Tuber = Shapes.Lump(12, 0.35f, new Vector3(1.35f, 0.85f, 0.9f), 14), Bulb = Shapes.Lump(13, 0.18f, Vector3.One, 14), Tuft = SeabedView.Weed();
    static readonly TorusMesh Ring = new() { InnerRadius = 0.15f, OuterRadius = 0.21f, Rings = 20, RingSegments = 6 };

    static readonly ShaderMaterial Sail = Cloth(0), Ribbon = Cloth(1);
    static ShaderMaterial Cloth(float ribbon)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cloth.gdshader") };
        m.SetShaderParameter("ribbon", ribbon);
        return m;
    }
    public static void Wind(float strength) { Sail.SetShaderParameter("wind", strength); Ribbon.SetShaderParameter("wind", strength); }

    static MeshInstance3D Scaled(Node3D parent, Mesh mesh, Material mat, Vector3 size, Vector3 pos = default, Vector3 rot = default)
    {
        var p = Mats.Part(parent, mesh, mat, pos, rot);
        p.Scale = size;
        return p;
    }
    static MeshInstance3D Scaled(Node3D parent, Mesh mesh, Material mat, float size, Vector3 pos = default, Vector3 rot = default) => Scaled(parent, mesh, mat, Vector3.One * size, pos, rot);

    // --- Things adrift ----------------------------------------------------------------------------

    public static Node3D Debris(DebrisKind k, int id = 0, SharkKind? shark = null)
    {
        var n = new Node3D();
        switch (k)
        {
            case DebrisKind.Plank:
                Mats.Part(n, Mats.Box(1.45f, 0.055f, 0.2f), Wood[id % 3], rotDeg: new Vector3(4, 0, 0));
                Mats.Part(n, Mats.Box(1.1f, 0.05f, 0.17f), Wood[(id + 1) % 3], new Vector3(0.1f, 0.05f, 0.08f), new Vector3(0, 24, 3));
                break;
            case DebrisKind.Plastic:
                if (id % 2 == 0) Models.Add(n, "plastic_crate_02", 0.62f, new Vector3(0, 0.02f, 0), new Vector3(14, 0, 8));
                else
                {
                    Models.Add(n, "plastic_bottle_gallon", 0.42f, new Vector3(0, 0.03f, 0), new Vector3(0, 0, 78));
                    Models.Add(n, "plastic_bottle_gallon", 0.34f, new Vector3(0.12f, 0.02f, 0.30f), new Vector3(0, 70, 84));
                }
                break;
            case DebrisKind.Leaf:
                Scaled(n, Leaf, Palm, 1.25f, new Vector3(0, -0.06f, 0));
                Scaled(n, Leaf, DryPalm, 1.0f, new Vector3(0.1f, -0.03f, 0.05f), new Vector3(0, 40, 0));
                break;
            case DebrisKind.Barrel:
                Models.Add(n, "wine_barrel_01", 0.95f, default, new Vector3(0, 0, 84));
                break;
            case DebrisKind.Bundle:
                // What fell overboard, knotted in a piece of canvas, on two corks.
                Scaled(n, Bulb, Sack, new Vector3(0.31f, 0.25f, 0.29f), new Vector3(0, 0.06f, 0), new Vector3(0, id * 40, 0));
                Scaled(n, Pebble, Sack, new Vector3(0.09f, 0.12f, 0.09f), new Vector3(0, 0.33f, 0));
                Mats.Part(n, Mats.Cyl(0.075f, 0.045f, 12), Mats.Rope, new Vector3(0, 0.28f, 0));
                foreach (int turn in new[] { 0, 90 }) Scaled(n, Ring, Mats.Rope, new Vector3(1.42f, 1, 1.16f), new Vector3(0, 0.06f, 0), new Vector3(90, turn + id * 40, 0));
                foreach (float x in new[] { -0.29f, 0.29f }) Mats.Part(n, Mats.Cyl(0.06f, 0.34f, 10), CorkBark, new Vector3(x, 0.01f, 0), new Vector3(90, 0, 0));
                break;
            case DebrisKind.Carcass: n.AddChild(new SharkView { Lying = shark ?? default }); break;
            case DebrisKind.SunkBarrel:
                Models.Add(n, "wine_barrel_01", 0.85f);
                Mats.Part(n, Mats.Cyl(0.012f, 1, 6), Mats.Rope).Name = "Line";
                var buoy = new Node3D { Name = "Float" };
                n.AddChild(buoy);
                Mats.Part(buoy, Mats.Cyl(0.13f, 0.14f, 14), Mats.Cork);
                Mats.Part(buoy, Mats.Cyl(0.135f, 0.05f, 14), Mats.Canvas);
                break;
        }
        return n;
    }

    /// <summary>A small box for the first days: slats on two battens, a lid tied with rope.</summary>
    static void Crate(Node3D n)
    {
        for (int k = 0; k < 3; k++)
        {
            foreach (float z in new[] { -0.21f, 0.21f }) Mats.Part(n, Mats.Box(0.64f, 0.105f, 0.028f), Wood[(k + (z > 0 ? 1 : 0)) % 3], new Vector3(0, 0.075f + k * 0.118f, z));
            foreach (float x in new[] { -0.31f, 0.31f }) Mats.Part(n, Mats.Box(0.028f, 0.105f, 0.40f), Wood[(k + 2) % 3], new Vector3(x, 0.075f + k * 0.118f, 0));
        }
        foreach (float x in new[] { -0.28f, 0.28f }) foreach (float z in new[] { -0.18f, 0.18f }) Mats.Part(n, Mats.Box(0.05f, 0.37f, 0.05f), Wood[1], new Vector3(x, 0.19f, z));
        Mats.Part(n, Mats.Box(0.58f, 0.03f, 0.38f), Wood[0], new Vector3(0, 0.03f, 0));
        var lid = Child(n, "Lid");
        lid.Position = new Vector3(0, 0.375f, -0.22f);
        for (int k = 0; k < 4; k++) Mats.Part(lid, Mats.Box(0.68f, 0.026f, 0.108f), Wood[(k * 2) % 3], new Vector3(0, 0.013f, 0.055f + k * 0.112f));
        foreach (float x in new[] { -0.22f, 0.22f }) Mats.Part(lid, Mats.Box(0.045f, 0.02f, 0.44f), Wood[2], new Vector3(x, 0.036f, 0.22f));
        foreach (float x in new[] { -1f, 1f }) Mats.Part(n, Shapes.Tube([new(x * 0.325f, 0.27f, -0.09f), new(x * 0.37f, 0.19f, -0.05f), new(x * 0.37f, 0.19f, 0.05f), new(x * 0.325f, 0.27f, 0.09f)], [0.011f, 0.011f, 0.011f, 0.011f], 8, 5), Mats.Rope);
    }

    /// <summary>The big one: a flat lid, iron straps, corners of iron.</summary>
    static void Trunk(Node3D n)
    {
        for (int k = 0; k < 4; k++)
        {
            foreach (float z in new[] { -0.29f, 0.29f }) Mats.Part(n, Mats.Box(1.16f, 0.128f, 0.04f), Wood[k % 3], new Vector3(0, 0.104f + k * 0.131f, z));
            foreach (float x in new[] { -0.56f, 0.56f }) Mats.Part(n, Mats.Box(0.04f, 0.128f, 0.54f), Wood[(k + 1) % 3], new Vector3(x, 0.104f + k * 0.131f, 0));
        }
        Mats.Part(n, Mats.Box(1.20f, 0.04f, 0.66f), Wood[1], new Vector3(0, 0.02f, 0));
        var lid = Child(n, "Lid");
        lid.Position = new Vector3(0, 0.56f, -0.32f);
        for (int k = 0; k < 5; k++) Mats.Part(lid, Mats.Box(1.22f, 0.055f, 0.126f), Wood[(k + 1) % 3], new Vector3(0, 0.028f + (k is 0 or 4 ? 0 : 0.008f), 0.064f + k * 0.13f));
        foreach (float x in new[] { -0.40f, 0.40f })
        {
            foreach (float z in new[] { -0.315f, 0.315f }) Mats.Part(n, Mats.Box(0.07f, 0.55f, 0.012f), Mats.Iron, new Vector3(x, 0.283f, z));
            Mats.Part(lid, Mats.Box(0.07f, 0.075f, 0.668f), Mats.Iron, new Vector3(x, 0.034f, 0.324f));
        }
        foreach (float x in new[] { -0.585f, 0.585f }) foreach (float z in new[] { -0.31f, 0.31f }) foreach (float y in new[] { 0.07f, 0.52f }) Mats.Part(n, Mats.Box(0.07f, 0.09f, 0.07f), Mats.Iron, new Vector3(x, y, z));
        Mats.Part(lid, Mats.Box(0.15f, 0.15f, 0.03f), Mats.Brass, new Vector3(0, -0.02f, 0.665f));
        foreach (float x in new[] { -1f, 1f }) Scaled(n, Ring, Mats.Iron, 0.42f, new Vector3(x * 0.60f, 0.34f, 0), new Vector3(0, 0, 90));
    }

    /// <summary>A sailor's chest: planks, brass bands, a rounded lid. Returns the lid, hinged at the back.</summary>
    public static Node3D Chest(Node3D parent)
    {
        for (int k = 0; k < 3; k++) Mats.Part(parent, Mats.Box(0.78f, 0.11f, 0.46f), Wood[k], new Vector3(0, 0.055f + k * 0.113f, 0));
        var lid = new Node3D { Position = new Vector3(0, 0.34f, -0.23f) };
        parent.AddChild(lid);
        for (int k = 0; k < 5; k++)
        {
            float a = (k + 0.5f) / 5 * Mathf.Pi;
            Mats.Part(lid, Mats.Box(0.78f, 0.045f, 0.155f), Wood[k % 3], new Vector3(0, Mathf.Sin(a) * 0.15f, 0.23f - Mathf.Cos(a) * 0.21f), new Vector3(-Mathf.RadToDeg(Mathf.Atan2(0.15f * Mathf.Cos(a), 0.21f * Mathf.Sin(a))), 0, 0));
        }
        foreach (float x in new[] { -0.27f, 0.27f })
        {
            Mats.Part(parent, Mats.Box(0.055f, 0.35f, 0.485f), Mats.Brass, new Vector3(x, 0.172f, 0));
            for (int k = 0; k < 5; k++)
            {
                float a = (k + 0.5f) / 5 * Mathf.Pi;
                Mats.Part(lid, Mats.Box(0.055f, 0.05f, 0.162f), Mats.Brass, new Vector3(x, Mathf.Sin(a) * 0.156f, 0.23f - Mathf.Cos(a) * 0.217f), new Vector3(-Mathf.RadToDeg(Mathf.Atan2(0.15f * Mathf.Cos(a), 0.21f * Mathf.Sin(a))), 0, 0));
            }
        }
        Mats.Part(lid, Mats.Box(0.10f, 0.13f, 0.03f), Mats.Brass, new Vector3(0, -0.02f, 0.475f));
        return lid;
    }

    // --- Equipment --------------------------------------------------------------------------------

    static readonly StandardMaterial3D Rubber = Mats.Std(new Color(0.10f, 0.24f, 0.26f), 0.55f), Bone = Mats.Std(new Color(0.86f, 0.80f, 0.66f), 0.6f);

    /// <summary>Things worn or held that have no class of their own.</summary>
    public static Node3D Tool(Recipe r)
    {
        var n = new Node3D();
        switch (r)
        {
            case Recipe.Rod:
                Mats.Part(n, Shapes.Tube([new(0, -0.35f, 0), new(0, 0.3f, 0), new(0, 1.0f, -0.03f), new(0, 1.75f, -0.14f)], [0.017f, 0.014f, 0.009f, 0.004f], 8, 5), Wood[2]);
                Mats.Part(n, Mats.Cyl(0.021f, 0.20f, 10), Mats.Rope, new Vector3(0, -0.10f, 0));
                Mats.Part(n, Mats.Cyl(0.026f, 0.034f, 16), Mats.Brass, new Vector3(0, 0.05f, 0.036f), new Vector3(0, 0, 90));
                Mats.Part(n, Mats.Cyl(0.004f, 0.034f, 6), Mats.Brass, new Vector3(0.022f, 0.05f, 0.056f), new Vector3(90, 0, 0));
                for (int k = 0; k < 3; k++) Scaled(n, Ring, Mats.Brass, 0.05f, new Vector3(0, 0.55f + k * 0.5f, -0.012f - k * k * 0.03f));
                break;
            case Recipe.LeatherVest:
                Mats.Part(n, _vest ??= Vest(), Tanned);
                var trim = ArmModel.Leather;
                foreach (float v in new[] { 0f, 1f }) Mats.Part(n, Shapes.Tube([.. Enumerable.Range(0, 97).Select(k => VestAt(k / 96f * Mathf.Tau, v))], [.. Enumerable.Repeat(0.0085f, 97)], 6, 1), trim);
                // Open in front, and laced.
                Mats.Part(n, Mats.Box(0.022f, 0.44f, 0.004f), Mats.Std(new Color(0.05f, 0.03f, 0.02f)), new Vector3(0, -0.075f, 0.146f), new Vector3(-1, 0, 0));
                for (int k = 0; k < 5; k++) foreach (float s in new[] { -1f, 1f }) Mats.Part(n, Mats.Cyl(0.0055f, 0.105f, 6), Mats.Rope, new Vector3(0, 0.09f - k * 0.082f, 0.151f + s * 0.002f), new Vector3(0, 0, 52 * s));
                Mats.Part(n, Shapes.Tube([.. Enumerable.Range(0, 49).Select(k => VestAt(k / 48f * Mathf.Tau, 0.16f) * new Vector3(1.03f, 1, 1.05f))], [.. Enumerable.Repeat(0.016f, 49)], 8, 1, (_, a) => 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(a))), trim);
                Mats.Part(n, Mats.Box(0.055f, 0.045f, 0.012f), Mats.Brass, new Vector3(0, -0.226f, 0.160f));
                break;
            case Recipe.Flippers:
                foreach (float s in new[] { -1f, 1f })
                {
                    var f = new Node3D { Position = new Vector3(s * 0.13f, 0, 0), RotationDegrees = new Vector3(0, s * -7, 0) };
                    n.AddChild(f);
                    Mats.Part(f, Shapes.Tube([new(0, 0.03f, 0.16f), new(0, 0.035f, 0), new(0, 0.02f, -0.2f), new(0, 0.005f, -0.44f)], [0.05f, 0.062f, 0.085f, 0.115f], 14, 5, (k, a) => Mathf.Lerp(1, Mathf.Lerp(0.85f, 0.07f, k), Mathf.Abs(Mathf.Sin(a)))), Rubber);
                    Mats.Part(f, Mats.Box(0.115f, 0.014f, 0.035f), Mats.Canvas, new Vector3(0, 0.082f, 0.06f));
                }
                break;
            case Recipe.AirFlask:
                Mats.Part(n, Shapes.Tube([new(0, -0.24f, 0), new(0, -0.20f, 0), new(0, 0.14f, 0), new(0, 0.22f, 0)], [0.09f, 0.115f, 0.115f, 0.05f], 20, 5), Copper);
                foreach (float y in new[] { -0.13f, 0.08f }) Mats.Part(n, Mats.Cyl(0.120f, 0.035f, 20), Mats.Brass, new Vector3(0, y, 0));
                Mats.Part(n, Mats.Cyl(0.03f, 0.10f, 12), Mats.Brass, new Vector3(0, 0.28f, 0));
                Scaled(n, Ring, Mats.Brass, 0.28f, new Vector3(0, 0.34f, 0));
                Mats.Part(n, Shapes.Tube([new(0.03f, 0.28f, 0), new(0.16f, 0.30f, 0.04f), new(0.20f, 0.12f, 0.08f), new(0.17f, -0.05f, 0.10f)], [0.014f, 0.014f, 0.014f, 0.014f], 8, 6), Rubber);
                Mats.Part(n, Mats.Cyl(0.035f, 0.05f, 12), Mats.Brass, new Vector3(0.165f, -0.07f, 0.10f));
                break;
            case Recipe.Spyglass:
                Mats.Part(n, Mats.Cyl(0.034f, 0.20f, 20), ArmModel.Leather, new Vector3(0, 0.16f, 0));
                Mats.Part(n, Mats.Cyl(0.028f, 0.18f, 20), Mats.Brass, new Vector3(0, -0.02f, 0));
                Mats.Part(n, Mats.Cyl(0.022f, 0.16f, 20), Mats.Brass, new Vector3(0, -0.18f, 0));
                foreach (var (y, wide) in new[] { (0.265f, 0.039f), (0.06f, 0.037f), (-0.105f, 0.031f), (-0.262f, 0.029f) }) Mats.Part(n, Mats.Cyl(wide, 0.022f, 20), Mats.Brass, new Vector3(0, y, 0));
                Mats.Part(n, Mats.Cyl(0.031f, 0.004f, 20), Mats.Glass, new Vector3(0, 0.277f, 0));
                break;
            case Recipe.Compass:
                Mats.Part(n, Mats.Cyl(0.13f, 0.045f, 28), Mats.Brass);
                Mats.Part(n, Mats.Cyl(0.115f, 0.006f, 28), Bone, new Vector3(0, 0.022f, 0));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.112f, OuterRadius = 0.136f, Rings = 28, RingSegments = 8 }, Mats.Brass, new Vector3(0, 0.026f, 0));
                for (int k = 0; k < 8; k++) Mats.Part(n, Mats.Box(0.004f, 0.003f, k % 2 == 0 ? 0.028f : 0.014f), Mats.Iron, new Vector3(Mathf.Sin(k * 0.785f), 0, Mathf.Cos(k * 0.785f)) * 0.092f + Vector3.Up * 0.026f, new Vector3(0, k * 45, 0));
                Mats.Part(n, new PrismMesh { Size = new Vector3(0.022f, 0.078f, 0.004f) }, Grain(new Color(0.75f, 0.16f, 0.10f)), new Vector3(0.022f, 0.031f, -0.032f), new Vector3(-90, -35, 0));
                Mats.Part(n, new PrismMesh { Size = new Vector3(0.022f, 0.078f, 0.004f) }, Mats.Iron, new Vector3(-0.022f, 0.031f, 0.032f), new Vector3(-90, 145, 0));
                Mats.Part(n, Mats.Cyl(0.008f, 0.012f, 10), Mats.Brass, new Vector3(0, 0.032f, 0));
                break;
            case Recipe.Backpack:
                // Woven palm, a leather flap, a blanket rolled on top.
                Mats.Part(n, Shapes.Tube([new(0, -0.24f, 0), new(0, -0.20f, 0), new(0, 0.05f, 0.012f), new(0, 0.21f, 0), new(0, 0.25f, -0.01f)], [0.13f, 0.185f, 0.20f, 0.175f, 0.10f], 20, 5, (_, a) => Mathf.Lerp(1, 0.62f, Mathf.Abs(Mathf.Sin(a)))), Sack);
                for (int k = 0; k < 6; k++) Mats.Part(n, new TorusMesh { InnerRadius = 0.183f, OuterRadius = 0.203f, Rings = 24, RingSegments = 5 }, k % 2 == 0 ? Straw : Mats.Rope, new Vector3(0, -0.17f + k * 0.062f, 0.006f)).Scale = new Vector3(0.98f, 0.7f, 0.63f);
                Mats.Part(n, Mats.Box(0.27f, 0.17f, 0.022f), ArmModel.Leather, new Vector3(0, 0.145f, 0.122f), new Vector3(-10, 0, 0));
                Mats.Part(n, Mats.Box(0.28f, 0.02f, 0.20f), ArmModel.Leather, new Vector3(0, 0.235f, 0.02f), new Vector3(14, 0, 0));
                Mats.Part(n, Mats.Box(0.034f, 0.16f, 0.014f), Mats.Brass, new Vector3(0, 0.03f, 0.145f), new Vector3(-6, 0, 0));
                Mats.Part(n, Mats.Cyl(0.058f, 0.40f, 14), Mats.Canvas, new Vector3(0, 0.305f, 0), new Vector3(0, 0, 90));
                foreach (float x in new[] { -0.11f, 0.11f }) Mats.Part(n, Mats.Cyl(0.062f, 0.026f, 14), ArmModel.Leather, new Vector3(x, 0.305f, 0), new Vector3(0, 0, 90));
                foreach (float x in new[] { -0.1f, 0.1f }) Mats.Part(n, Shapes.Tube([new(x, 0.19f, -0.09f), new(x * 1.25f, 0.10f, -0.20f), new(x * 1.3f, -0.08f, -0.20f), new(x * 1.1f, -0.19f, -0.10f)], [0.016f, 0.018f, 0.018f, 0.014f], 8, 6, (_, a) => Mathf.Lerp(1, 0.45f, Mathf.Abs(Mathf.Sin(a)))), ArmModel.Leather);
                break;
            case Recipe.DiveLamp:
                Mats.Part(n, Mats.Cyl(0.075f, 0.16f, 18, 0.095f), Mats.Brass, default, new Vector3(90, 0, 0));
                Mats.Part(n, Mats.Cyl(0.085f, 0.02f, 18), Ember, new Vector3(0, 0, 0.082f), new Vector3(90, 0, 0));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.082f, OuterRadius = 0.108f, Rings = 20, RingSegments = 8 }, Copper, new Vector3(0, 0, 0.085f), new Vector3(90, 0, 0));
                Mats.Part(n, Shapes.Tube([new(0, 0.07f, 0.05f), new(0, 0.16f, 0.03f), new(0, 0.16f, -0.05f), new(0, 0.07f, -0.07f)], [0.012f, 0.012f, 0.012f, 0.012f], 8, 5), Mats.Iron);
                break;
        }
        return n;
    }

    static readonly Mesh Sardine = SeaLife.Fish(0.27f, 0.5f);
    static readonly ShaderMaterial Raw = SeaLife.Skin(new Color(0.16f, 0.34f, 0.40f), new Color(0.80f, 0.84f, 0.82f), new Color(0.90f, 0.94f, 0.94f), 0.5f, 0, stripe: 0.8f, shine: 0.7f),
        Cooked = SeaLife.Skin(new Color(0.34f, 0.17f, 0.06f), new Color(0.80f, 0.52f, 0.24f), new Color(0.12f, 0.06f, 0.03f), 0.5f, 0, marks: 0.5f, scale: 12, shine: 0.45f);

    /// <summary>A fish on its side.</summary>
    static void Lay(Node3D n, bool cooked, float size, Vector3 pos, float yaw) => Scaled(n, Sardine, cooked ? Cooked : Raw, size, pos, new Vector3(0, yaw, 82));

    // --- Resources --------------------------------------------------------------------------------

    /// <summary>As seen in the bag, and lying on the sea floor.</summary>
    public static Node3D Item(Item i)
    {
        var n = new Node3D();
        switch (i)
        {
            case Sim.Item.Plank: return Debris(DebrisKind.Plank);
            case Sim.Item.Plastic: return Debris(DebrisKind.Plastic);
            case Sim.Item.Leaf: return Debris(DebrisKind.Leaf);
            case Sim.Item.Scrap:
                Models.Add(n, "small_oil_can_01", 0.34f, new Vector3(-0.05f, 0.10f, 0.05f), new Vector3(0, 30, 62));
                Mats.Part(n, Mats.Box(0.34f, 0.015f, 0.24f), Rust, new Vector3(0.05f, 0.03f, -0.10f), new Vector3(8, 25, 5));
                Scaled(n, Ring, Rust, 0.6f, new Vector3(0.18f, 0.06f, 0.12f), new Vector3(20, 0, 10));
                break;
            case Sim.Item.Potato: foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Tuber, Skin, 0.10f, new Vector3(k * 0.17f - 0.17f, k % 2 * 0.09f, k % 2 * 0.06f), new Vector3(0, k * 70, 0)); break;
            case Sim.Item.Beet:
                Scaled(n, Bulb, Beetroot, 0.13f);
                foreach (int k in new[] { 0, 1, 2, 3 }) Scaled(n, Leaf, k == 0 ? Beetroot : Green, 0.34f, new Vector3(Mathf.Cos(k * 1.6f) * 0.06f, 0.26f, Mathf.Sin(k * 1.6f) * 0.06f), new Vector3(0, k * 92, 70));
                break;
            case Sim.Item.Stone: foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Pebble, Stone, 0.20f - k * 0.03f, new Vector3(k * 0.22f - 0.2f, 0.10f, k % 2 * 0.2f), new Vector3(0, k * 80, 0)); break;
            case Sim.Item.Sand: Scaled(n, Heap, Sand, 0.36f, new Vector3(0, 0.08f, 0)); break;
            case Sim.Item.Clay:
                Scaled(n, Heap, Clay, 0.34f, new Vector3(0, 0.08f, 0));
                Scaled(n, Pebble, Clay, 0.14f, new Vector3(0.22f, 0.18f, 0.12f));
                break;
            case Sim.Item.Seaweed: Scaled(n, Tuft, Weed, new Vector3(2.6f, 0.55f, 2.6f)); Scaled(n, Tuft, Weed, new Vector3(2.0f, 0.42f, 2.0f), default, new Vector3(0, 50, 0)); break;
            case Sim.Item.MetalOre or Sim.Item.CopperOre:
                bool copper = i == Sim.Item.CopperOre;
                Scaled(n, Pebble, copper ? CopperRock : Ore, 0.30f, new Vector3(0, 0.14f, 0));
                for (int k = 0; k < 7; k++)
                {
                    float a = k * 2.4f, h = 0.10f + k % 3 * 0.09f;
                    Scaled(n, Pebble, copper ? Copper : Vein, 0.075f, new Vector3(Mathf.Cos(a) * 0.24f, h, Mathf.Sin(a) * 0.21f), new Vector3(k * 50, k * 80, 0));
                }
                break;
            case Sim.Item.Rope: for (int k = 0; k < 4; k++) Scaled(n, Ring, Mats.Rope, 1 - k * 0.05f, new Vector3(k * 0.015f, k * 0.05f, 0), new Vector3(k * 3, 0, 0)); break;
            case Sim.Item.Nail:
                for (int k = 0; k < 5; k++)
                {
                    var nail = new Node3D { Position = new Vector3(k * 0.05f - 0.1f, 0, 0), RotationDegrees = new Vector3(78 + k * 4, k * 23 - 40, 0) };
                    n.AddChild(nail);
                    Mats.Part(nail, Mats.Cyl(0.003f, 0.26f, 8, 0.012f), Steel);
                    Mats.Part(nail, Mats.Cyl(0.026f, 0.012f, 10), Steel, new Vector3(0, 0.135f, 0));
                }
                break;
            case Sim.Item.Brick: foreach (int k in new[] { 0, 1, 2 }) Mats.Part(n, Mats.Box(0.34f, 0.11f, 0.17f), Clay, new Vector3(k == 2 ? 0 : k * 0.36f - 0.18f, k == 2 ? 0.115f : 0, 0), new Vector3(0, k * 5, 0)); break;
            case Sim.Item.MetalIngot or Sim.Item.CopperIngot:
                foreach (int k in new[] { 0, 1, 2 })
                    Scaled(n, Mats.Cyl(0.16f, 0.09f, 4, 0.12f), i == Sim.Item.MetalIngot ? Steel : Copper, new Vector3(1, 1, 1.9f),
                        new Vector3(k == 2 ? 0 : k * 0.26f - 0.13f, k == 2 ? 0.095f : 0, 0)).RotationOrder = EulerOrder.Yxz;
                break;
            case Sim.Item.Fish: Lay(n, false, 0.62f, default, 60); Lay(n, false, 0.55f, new Vector3(0.05f, 0.05f, 0.17f), 74); break;
            case Sim.Item.GrilledFish:
                Lay(n, true, 0.62f, default, 60);
                Mats.Part(n, Mats.Cyl(0.008f, 0.85f, 6), Wood[2], new Vector3(0, 0.02f, 0), new Vector3(90, 60, 0));
                break;
            case Sim.Item.BakedPotato: foreach (int k in new[] { 0, 1 }) { Scaled(n, Tuber, Roast, 0.12f, new Vector3(k * 0.2f - 0.1f, 0, k * 0.1f), new Vector3(0, k * 60, 0)); Mats.Part(n, Mats.Box(0.14f, 0.02f, 0.035f), Bone, new Vector3(k * 0.2f - 0.1f, 0.095f, k * 0.1f), new Vector3(0, k * 60 + 10, 0)); } break;
            case Sim.Item.Bait:
                Scaled(n, Bulb, Straw, 0.17f);
                foreach (int k in new[] { 0, 60, 120 }) Scaled(n, Ring, Mats.Rope, 0.82f, default, new Vector3(90, k, 0));
                Lay(n, false, 0.42f, new Vector3(0.05f, 0.17f, 0.02f), 30);
                break;
            case Sim.Item.Coconut:
                Scaled(n, Bulb, Husk, new Vector3(0.115f, 0.15f, 0.115f));
                foreach (int k in new[] { 0, 1, 2 }) Mats.Part(n, Mats.Cyl(0.011f, 0.01f, 8), Mats.Std(new Color(0.10f, 0.06f, 0.04f)), new Vector3(Mathf.Cos(k * 2.1f) * 0.03f, 0.145f, Mathf.Sin(k * 2.1f) * 0.03f));
                break;
            case Sim.Item.Banana: Models.Add(n, "bananas", 0.75f); break;
            case Sim.Item.Milk:
                Models.Add(n, "wooden_bucket_02", 0.44f);
                Mats.Part(n, Mats.Cyl(0.155f, 0.02f, 20), Mats.Std(new Color(0.95f, 0.93f, 0.87f), 0.25f), new Vector3(0, 0.11f, 0));
                break;
            case Sim.Item.Crab or Sim.Item.GrilledCrab:
                var crab = AnimalsView.CrabModel(i == Sim.Item.GrilledCrab);
                crab.Scale = Vector3.One * 2.3f;
                n.AddChild(crab);
                break;
            case Sim.Item.SharkMeat or Sim.Item.GrilledShark:
                // A thick slice across the back: skin around it, the bone in the middle.
                bool done = i == Sim.Item.GrilledShark;
                var slice = Mats.Part(n, Mats.Cyl(0.215f, 0.085f, 22, 0.205f), done ? Crust : Hide, new Vector3(0, 0.045f, 0));
                Mats.Part(n, Mats.Cyl(0.188f, 0.094f, 22, 0.180f), done ? Seared : Flesh, new Vector3(0, 0.045f, 0)).Scale = new Vector3(1.25f, 1, 0.86f);
                slice.Scale = new Vector3(1.25f, 1, 0.86f);
                Mats.Part(n, Mats.Cyl(0.034f, 0.100f, 12), Bone, new Vector3(0.05f, 0.045f, 0));
                if (done) for (int k = -2; k <= 2; k++) Mats.Part(n, Mats.Box(0.30f - Mathf.Abs(k) * 0.035f, 0.006f, 0.016f), Char, new Vector3(0, 0.093f, k * 0.062f), new Vector3(0, 32, 0));
                else foreach (int k in new[] { -1, 1 }) Mats.Part(n, Mats.Box(0.15f, 0.004f, 0.010f), Hide, new Vector3(-0.06f, 0.0935f, k * 0.07f), new Vector3(0, k * 28, 0));
                break;
            case >= Sim.Item.GardenSoup and <= Sim.Item.Omelette: Dish(n, i); break;
            case Sim.Item.Egg: { var egg = AnimalsView.EggModel(1); egg.Scale = Vector3.One * 2.6f; n.AddChild(egg); break; }
            case Sim.Item.FriedEgg:
                // Two of them on a slice of plank.
                Mats.Part(n, Mats.Box(0.56f, 0.035f, 0.34f), Wood[2], new Vector3(0, 0.02f, 0));
                foreach (float s in new[] { -1f, 1f })
                {
                    Scaled(n, Puddle, Mats.Std(new Color(0.95f, 0.92f, 0.84f), 0.4f), new Vector3(0.135f, 0.045f, 0.125f), new Vector3(s * 0.125f, 0.042f, s * 0.02f), new Vector3(0, s * 70, 0));
                    Mats.Part(n, new SphereMesh { Radius = 0.048f, Height = 0.066f, RadialSegments = 16, Rings = 8 }, Mats.Std(new Color(0.98f, 0.62f, 0.08f), 0.25f), new Vector3(s * 0.125f, 0.062f, s * 0.02f));
                }
                break;
            case Sim.Item.CatchNet: { var net = NetShape.Gathered(); net.Scale = Vector3.One * 1.25f; n.AddChild(net); break; }
            case Sim.Item.BoarMeat or Sim.Item.GrilledBoar:
                // A leg: round at the top, thin at the hoof, the bone showing.
                bool roasted = i == Sim.Item.GrilledBoar;
                Mats.Part(n, Shapes.Tube([new(-0.24f, 0.12f, 0), new(-0.20f, 0.12f, 0), new(-0.06f, 0.125f, 0), new(0.10f, 0.10f, 0), new(0.20f, 0.09f, 0)], [0.055f, 0.112f, 0.135f, 0.072f, 0.036f], 18, 6), roasted ? Crust : Flesh);
                Mats.Part(n, Mats.Cyl(0.108f, 0.018f, 18, 0.095f), roasted ? Seared : Mats.Std(new Color(0.80f, 0.62f, 0.52f), 0.5f), new Vector3(-0.235f, 0.12f, 0), new Vector3(0, 0, 90));
                Mats.Part(n, Mats.Cyl(0.026f, 0.024f, 12), Bone, new Vector3(-0.245f, 0.12f, 0), new Vector3(0, 0, 90));
                Mats.Part(n, Mats.Cyl(0.020f, 0.16f, 10), Bone, new Vector3(0.26f, 0.083f, 0), new Vector3(0, 0, 96));
                foreach (float z in new[] { -0.016f, 0.016f }) Mats.Part(n, new SphereMesh { Radius = 0.025f, Height = 0.05f, RadialSegments = 12, Rings = 6 }, Bone, new Vector3(0.345f, 0.075f, z));
                if (roasted) for (int k = 0; k < 4; k++) Mats.Part(n, new TorusMesh { InnerRadius = 0.114f - Mathf.Abs(k - 1.2f) * 0.012f, OuterRadius = 0.128f - Mathf.Abs(k - 1.2f) * 0.012f, Rings = 22, RingSegments = 6 }, Char, new Vector3(-0.17f + k * 0.075f, 0.122f - k * 0.004f, 0), new Vector3(0, 0, 78));
                break;
            case Sim.Item.Leather:
                foreach (int k in new[] { 0, 1 })
                    Scaled(n, HideMesh, k == 0 ? Tanned : ArmModel.Leather, new Vector3(0.30f, 0.30f, 0.30f) * (1 - k * 0.12f), new Vector3(k * 0.03f, 0.015f + k * 0.035f, k * 0.02f), new Vector3(0, 20 + k * 42, 0));
                break;
            case Sim.Item.Arrow or Sim.Item.IronArrow:
                for (int k = 0; k < 4; k++)
                    n.AddChild(new ArrowModel { Iron = i == Sim.Item.IronArrow, Scale = Vector3.One * 1.5f, Position = new Vector3((k - 1.5f) * 0.075f, 0.03f + k % 2 * 0.03f, -0.5f + k % 2 * 0.05f), RotationDegrees = new Vector3(0, (k - 1.5f) * 5, 0) });
                Mats.Part(n, new TorusMesh { InnerRadius = 0.07f, OuterRadius = 0.10f, Rings = 18, RingSegments = 6 }, Mats.Rope, new Vector3(0, 0.045f, 0.05f), new Vector3(90, 0, 0)).Scale = new Vector3(1.5f, 1, 0.6f);
                break;
            case Sim.Item.Jaw: Scaled(n, JawMesh, Ivory, 1, new Vector3(0, 0.26f, 0), new Vector3(-12, 0, 0)); break;
            case Sim.Item.Gear:
                Scaled(n, Ring, Mats.Brass, new Vector3(1, 1.4f, 1), new Vector3(0, 0.03f, 0));
                for (int k = 0; k < 10; k++) Mats.Part(n, Mats.Box(0.05f, 0.05f, 0.055f), Mats.Brass, new Vector3(Mathf.Cos(k * 0.6283f) * 0.225f, 0.03f, Mathf.Sin(k * 0.6283f) * 0.225f), new Vector3(0, -k * 36, 0));
                foreach (int k in new[] { 0, 60, 120 }) Mats.Part(n, Mats.Box(0.32f, 0.03f, 0.03f), Mats.Brass, new Vector3(0, 0.03f, 0), new Vector3(0, k, 0));
                Mats.Part(n, Mats.Cyl(0.05f, 0.07f, 14), Mats.Brass, new Vector3(0, 0.03f, 0));
                break;
            case Sim.Item.Coin:
                // A few of them, worn thin, not two struck alike.
                for (int k = 0; k < 7; k++)
                {
                    float a = k * 2.4f, away = k < 4 ? 0.012f : 0.115f;
                    var at = new Vector3(Mathf.Cos(a) * away, k < 4 ? 0.012f + k * 0.022f : 0.012f, Mathf.Sin(a) * away);
                    Mats.Part(n, Mats.Cyl(0.098f - k % 3 * 0.004f, 0.020f, 26), Gold, at, new Vector3(k == 3 ? 5 : 0, k * 50, k == 5 ? 9 : 0));
                    Mats.Part(n, new TorusMesh { InnerRadius = 0.078f, OuterRadius = 0.096f, Rings = 26, RingSegments = 6 }, Gold, at + Vector3.Up * 0.007f, new Vector3(k == 3 ? 5 : 0, 0, k == 5 ? 9 : 0));
                    foreach (int turn in new[] { 0, 90 }) Mats.Part(n, Mats.Box(0.085f, 0.006f, 0.016f), Gold, at + Vector3.Up * 0.011f, new Vector3(0, k * 50 + turn, 0));
                }
                break;
            case Sim.Item.Glass:
                Mats.Part(n, Mats.Box(0.40f, 0.52f, 0.02f), Mats.Std(new Color(0.55f, 0.85f, 0.82f), 0.05f, 0.1f, 0.65f), rotDeg: new Vector3(-12, 20, 0));
                Mats.Part(n, Mats.Box(0.40f, 0.52f, 0.02f), Mats.Std(new Color(0.55f, 0.85f, 0.82f), 0.05f, 0.1f, 0.65f), new Vector3(0.12f, -0.02f, -0.12f), new Vector3(-12, 8, 0));
                break;
            case Sim.Item.Bottle or Sim.Item.SeaWater or Sim.Item.Water:
                // Blown glass, a cork, a turn of rope. Clear blue: to drink. Green and cloudy: straight from the sea.
                if (i == Sim.Item.Bottle) Mats.Part(n, Mats.Cyl(0.11f, 0.26f, 18), Mats.Std(new Color(0.62f, 0.80f, 0.78f), 0.05f, 0, 0.42f));
                else Mats.Part(n, Mats.Cyl(0.11f, 0.26f, 18), i == Sim.Item.Water ? Fresh : Salty);
                Mats.Part(n, Mats.Cyl(0.11f, 0.07f, 18, 0.04f), Mats.Std(new Color(0.55f, 0.75f, 0.76f), 0.1f, 0, i == Sim.Item.Bottle ? 0.5f : 1), new Vector3(0, 0.165f, 0));
                Mats.Part(n, Mats.Cyl(0.035f, 0.07f, 12), Mats.Cork, new Vector3(0, 0.23f, 0));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.105f, OuterRadius = 0.125f, Rings = 20, RingSegments = 6 }, Mats.Rope, new Vector3(0, 0.05f, 0));
                break;
        }
        return n;
    }

    static readonly StandardMaterial3D Tanned = new() { AlbedoColor = new Color(0.46f, 0.27f, 0.15f), Roughness = 0.68f, NormalEnabled = true, NormalScale = 0.9f, NormalTexture = Models.Tex("sand/nor.jpg"), Uv1Triplanar = true, Uv1Scale = Vector3.One * 3, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    static Mesh? _hide;
    /// <summary>A skin spread flat, one unit wide: four legs, a neck, a wavy edge.</summary>
    static Mesh HideMesh => _hide ??= Spread();
    static ArrayMesh Spread()
    {
        var m = new MeshData();
        const int around = 48, rings = 5;
        for (int r = 0; r <= rings; r++)
            for (int k = 0; k <= around; k++)
            {
                float a = k * Mathf.Tau / around, far = 0.62f + 0.30f * Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 2)), 2.2f) + 0.16f * Mathf.Exp(-Mathf.Pow(Mathf.AngleDifference(a, 0) / 0.3f, 2)) + 0.035f * Mathf.Sin(a * 11), d = far * r / rings;
                m.V.Add(new Vector3(Mathf.Cos(a) * d * 1.15f, 0.05f * Mathf.Sin(d * 5 + a * 3) * d, Mathf.Sin(a) * d * 0.9f));
                m.N.Add(Vector3.Up);
                m.U.Add(new Vector2(Mathf.Cos(a) * d, Mathf.Sin(a) * d));
            }
        for (int r = 0; r < rings; r++) for (int k = 0; k < around; k++) { int q = r * (around + 1) + k; m.Quad(q, q + 1, q + around + 1, q + around + 2); }
        return m.Commit();
    }

    static Mesh? _vest;
    /// <summary>A point of a sleeveless jacket: around the chest (front at +Z), and from the hem (0) to the edge of neck, straps and armholes (1).</summary>
    static Vector3 VestAt(float around, float up)
    {
        float x = Mathf.Cos(around), z = Mathf.Sin(around), side = Mathf.Abs(x);
        float top = Mathf.Lerp(Mathf.Lerp(z > 0 ? 0.135f : 0.235f, 0.305f, Mathf.SmoothStep(0.22f, 0.46f, side)), 0.055f, Mathf.SmoothStep(0.66f, 0.86f, side));
        float y = Mathf.Lerp(-0.31f, top, up), chest = Mathf.SmoothStep(-0.12f, 0.12f, y), shoulder = Mathf.SmoothStep(0.10f, 0.31f, y);
        return new Vector3(x * (0.200f + 0.028f * chest + 0.012f * Mathf.SmoothStep(-0.18f, -0.31f, y)), y, z * (0.137f + 0.012f * chest) * (1 - 0.86f * shoulder));
    }

    static ArrayMesh Vest()
    {
        var m = new MeshData();
        const int around = 96, rows = 14;
        for (int r = 0; r <= rows; r++)
            for (int k = 0; k <= around; k++)
            {
                float a = k * Mathf.Tau / around, v = r / (float)rows;
                Vector3 along = VestAt(a + 0.02f, v) - VestAt(a - 0.02f, v), upward = VestAt(a, Mathf.Min(1, v + 0.03f)) - VestAt(a, Mathf.Max(0, v - 0.03f));
                m.V.Add(VestAt(a, v));
                m.N.Add(upward.Cross(along).Normalized());
                m.U.Add(new Vector2(a, v));
            }
        for (int r = 0; r < rows; r++) for (int k = 0; k < around; k++) { int q = r * (around + 1) + k; m.Quad(q, q + 1, q + around + 1, q + around + 2); }
        return m.Commit();
    }

    static StandardMaterial3D Broth(Item dish) => Mats.Std(dish switch
    {
        Sim.Item.GardenSoup => new Color(0.66f, 0.25f, 0.09f), Sim.Item.FishStew => new Color(0.78f, 0.58f, 0.28f), Sim.Item.CoconutCrab => new Color(0.93f, 0.86f, 0.70f),
        Sim.Item.SharkRoast => new Color(0.30f, 0.14f, 0.06f), Sim.Item.BoarStew => new Color(0.42f, 0.17f, 0.07f), _ => new Color(0.95f, 0.86f, 0.60f),
    }, 0.25f);

    /// <summary>A clay bowl and what the pot gave.</summary>
    static void Dish(Node3D n, Item dish)
    {
        Mats.Part(n, Mats.Cyl(0.12f, 0.15f, 26, 0.225f), Clay, new Vector3(0, 0.075f, 0));
        Mats.Part(n, new TorusMesh { InnerRadius = 0.205f, OuterRadius = 0.235f, Rings = 26, RingSegments = 8 }, Clay, new Vector3(0, 0.148f, 0));
        Mats.Part(n, Mats.Cyl(0.206f, 0.01f, 26), Broth(dish), new Vector3(0, 0.133f, 0));
        const float top = 0.145f;
        switch (dish)
        {
            case Sim.Item.GardenSoup:
                foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Tuber, Skin, 0.050f, new Vector3(Mathf.Cos(k * 2.1f) * 0.10f, top, Mathf.Sin(k * 2.1f) * 0.10f), new Vector3(0, k * 70, 0));
                foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Bulb, Beetroot, 0.036f, new Vector3(Mathf.Cos(k * 2.1f + 1) * 0.085f, top, Mathf.Sin(k * 2.1f + 1) * 0.085f));
                foreach (int k in new[] { 0, 1 }) Scaled(n, Leaf, Green, 0.17f, new Vector3(0.02f * k, top + 0.015f, 0), new Vector3(0, 40 + k * 90, 0));
                break;
            case Sim.Item.FishStew:
                foreach (int k in new[] { 0, 1 }) Lay(n, true, 0.26f, new Vector3(0.02f, top + 0.012f, k * 0.09f - 0.045f), 65 + k * 25);
                Scaled(n, Tuber, Skin, 0.045f, new Vector3(-0.12f, top, 0.05f));
                Scaled(n, Tuft, Weed, new Vector3(0.7f, 0.10f, 0.7f), new Vector3(0.11f, top - 0.01f, -0.08f));
                break;
            case Sim.Item.CoconutCrab:
                var crab = AnimalsView.CrabModel(true);
                (crab.Scale, crab.Position) = (Vector3.One * 1.15f, new Vector3(0, top - 0.005f, 0));
                n.AddChild(crab);
                break;
            case Sim.Item.SharkRoast:
                foreach (int k in new[] { 0, 1 }) { Mats.Part(n, Mats.Cyl(0.095f, 0.035f, 18, 0.09f), Crust, new Vector3(k * 0.10f - 0.05f, top + 0.015f + k * 0.02f, 0), new Vector3(0, 0, 14)); Mats.Part(n, Mats.Cyl(0.080f, 0.042f, 18, 0.076f), Seared, new Vector3(k * 0.10f - 0.05f, top + 0.015f + k * 0.02f, 0), new Vector3(0, 0, 14)); }
                foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Bulb, Beetroot, 0.034f, new Vector3(Mathf.Cos(k * 0.8f + 0.8f) * 0.15f, top, Mathf.Sin(k * 0.8f + 0.8f) * 0.15f));
                break;
            case Sim.Item.Omelette:
                Mats.Part(n, Shapes.Tube([new(-0.13f, top + 0.012f, 0.01f), new(0, top + 0.030f, 0.02f), new(0.13f, top + 0.012f, 0.01f)], [0.050f, 0.085f, 0.050f], 16, 8, (_, a) => 0.45f + 0.55f * Mathf.Abs(Mathf.Cos(a))), Mats.Std(new Color(0.95f, 0.70f, 0.20f), 0.55f));
                foreach (int k in new[] { 0, 1, 2, 3 }) Mats.Part(n, Mats.Cyl(0.010f, 0.006f, 6), Mats.Std(new Color(0.25f, 0.45f, 0.10f)), new Vector3(-0.09f + k * 0.06f, top + 0.062f - Mathf.Abs(k - 1.5f) * 0.012f, 0.02f + (k % 2 - 0.5f) * 0.03f));
                break;
            case Sim.Item.BoarStew:
                foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Pebble, Seared, 0.060f, new Vector3(Mathf.Cos(k * 2.1f + 0.4f) * 0.085f, top + 0.006f, Mathf.Sin(k * 2.1f + 0.4f) * 0.085f), new Vector3(0, k * 50, 0));
                foreach (int k in new[] { 0, 1 }) Scaled(n, Tuber, Skin, 0.046f, new Vector3(Mathf.Cos(k * 3.0f + 1.5f) * 0.11f, top, Mathf.Sin(k * 3.0f + 1.5f) * 0.11f), new Vector3(0, k * 70, 0));
                foreach (int k in new[] { 0, 1, 2 }) Scaled(n, Bulb, Beetroot, 0.030f, new Vector3(Mathf.Cos(k * 2.1f + 2.6f) * 0.13f, top, Mathf.Sin(k * 2.1f + 2.6f) * 0.13f));
                Mats.Part(n, Mats.Cyl(0.013f, 0.20f, 8), Bone, new Vector3(0.03f, top + 0.045f, -0.03f), new Vector3(0, 0, 62));
                break;
            default:
                for (int k = 0; k < 6; k++) Mats.Part(n, Mats.Cyl(0.042f, 0.018f, 14), Mats.Std(new Color(0.98f, 0.90f, 0.62f), 0.6f), new Vector3(Mathf.Cos(k * 1.05f) * 0.115f, top, Mathf.Sin(k * 1.05f) * 0.115f), new Vector3(k * 7, 0, 8));
                Scaled(n, Leaf, Green, 0.14f, new Vector3(0, top + 0.02f, 0), new Vector3(0, 30, 0));
                break;
        }
    }

    static readonly StandardMaterial3D Ivory = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.45f };
    static Mesh? _jaw;
    /// <summary>A shark's jaw, wide open, seen from the front (+Z): two bows of cartilage and two rows of teeth on each.</summary>
    static Mesh JawMesh => _jaw ??= Jaw();
    static ArrayMesh Jaw()
    {
        var m = new MeshData();
        Color bone = new(0.66f, 0.55f, 0.38f), tooth = new(0.90f, 0.87f, 0.78f);
        foreach (float up in new[] { 1f, -1f })
        {
            float wide = up > 0 ? 0.30f : 0.275f, high = up > 0 ? 0.25f : 0.22f;
            Vector3 At(float a) => new(Mathf.Cos(a) * wide, up * Mathf.Sin(a) * high, Mathf.Sin(a) * 0.10f);
            m.Tube([.. Enumerable.Range(0, 17).Select(k => (At(k / 16f * Mathf.Pi), 0.012f + 0.013f * Mathf.Sin(k / 16f * Mathf.Pi)))], 7, bone);
            for (int row = 0; row < 2; row++)
                for (int k = 0; k < 15 - row; k++)
                {
                    float a = (k + 1 + row * 0.5f) / 16f * Mathf.Pi, big = 0.034f + 0.052f * Mathf.Sin(a);
                    var foot = At(a) + new Vector3(0, 0, 0.018f - row * 0.030f);
                    var way = (new Vector3(0, 0, 0.05f) - new Vector3(foot.X, foot.Y, foot.Z)).Normalized();
                    m.Tube([(foot, big * 0.36f), (foot + way * big * 0.6f, big * 0.24f), (foot + way * big * 1.25f, 0.0008f)], 4, tooth * (1 - row * 0.12f));
                }
        }
        return m.Commit();
    }

    // --- Building pieces: local +X looks outward, +Z runs along the side -----------------------------

    const float Side = Square.Side, High = Raft.Storey - 0.1f;

    static readonly Dictionary<string, Mesh> Merged = [];
    /// <summary>Several boxes in one mesh: a deck of nine boards costs three draws.</summary>
    static Mesh Boxes(string name, IEnumerable<(Vector3 size, Vector3 at)> all)
    {
        if (Merged.TryGetValue(name, out var had)) return had;
        var st = new SurfaceTool();
        foreach (var (size, at) in all) st.AppendFrom(Mats.Box(size.X, size.Y, size.Z), 0, new Transform3D(Basis.Identity, at));
        return Merged[name] = st.Commit();
    }

    static Mesh? _meshwork;
    /// <summary>Knotted rope slung in a frame, lowest in the middle.</summary>
    static Mesh Meshwork()
    {
        if (_meshwork != null) return _meshwork;
        const int lines = 9, steps = 6;
        const float half = 0.61f;
        static float Sag(float x, float z) => -0.08f - 0.26f * (1 - x * x) * (1 - z * z);
        var st = new SurfaceTool();
        for (int way = 0; way < 2; way++)
            for (int i = 0; i < lines; i++)
            {
                float side = (i + 0.5f) / lines * 2 - 1;
                var line = Enumerable.Range(0, steps + 1).Select(k =>
                {
                    float along = k / (float)steps * 2 - 1;
                    var (x, z) = way == 0 ? (along, side) : (side, along);
                    return new Vector3(x * half, Sag(x, z), z * half);
                }).ToArray();
                st.AppendFrom(Shapes.Tube(line, Enumerable.Repeat(0.009f, steps + 1).ToArray(), 4, 1), 0, Transform3D.Identity);
            }
        return _meshwork = st.Commit();
    }

    /// <summary>What a net has stopped, side by side at the surface.</summary>
    public static Node3D InNet(IReadOnlyList<DebrisKind> things, int seed)
    {
        var n = new Node3D();
        for (int i = 0; i < things.Count; i++)
        {
            var thing = Debris(things[i], seed + i);
            float size = things[i] is DebrisKind.Barrel ? 0.62f : 0.55f;
            thing.Transform = new Transform3D(new Basis(Vector3.Up, seed + i * 2.4f).Scaled(Vector3.One * size), new Vector3((i % 3 - 1) * 0.33f + 0.05f * (i % 2), -0.19f + i / 6 * 0.08f, (i / 3 % 3 - 1) * 0.34f));
            n.AddChild(thing);
        }
        return n;
    }

    public static Node3D Piece(Piece p, int tint = 0, float turn = 0)
    {
        var n = new Node3D();
        const int across = 6;
        const float board = Side / across;
        void Posts(float h) { foreach (float z in new[] { -1f, 1f }) Mats.Part(n, Mats.Box(0.10f, h, 0.10f), Wood[1], new Vector3(0, h / 2, z * (Side / 2 - 0.03f))); }
        void Boards(float from, float to)
        {
            for (int c = 0; c < 3; c++)
            {
                int first = c;
                Mats.Part(n, Boxes($"wall {from} {to} {c}", Enumerable.Range(0, across).Where(k => k % 3 == first).Select(k =>
                    (new Vector3(0.04f, to - from - k % 2 * 0.02f, board - 0.008f), new Vector3(k % 2 * 0.012f, (from + to) / 2, (k + 0.5f) * board - Side / 2)))), Wood[c]);
            }
        }
        void Rail(float y, float thick = 0.07f) => Mats.Part(n, Mats.Box(0.06f, thick, Side), Wood[2], new Vector3(-0.045f, y, 0));
        switch (p)
        {
            case Sim.Piece.Foundation: return Piece(Sim.Piece.Floor);
            case Sim.Piece.Floor:
                for (int c = 0; c < 3; c++)
                {
                    int first = c;
                    Mats.Part(n, Boxes($"floor {c}", Enumerable.Range(0, across).Where(k => k % 3 == first).Select(k =>
                        (new Vector3(Side - 0.012f, 0.07f, board - 0.014f), new Vector3(0, -0.035f - k % 2 * 0.004f, (k + 0.5f) * board - Side / 2)))), Wood[(c + tint) % 3]);
                }
                Mats.Part(n, Boxes("joists", new[] { -0.6f, 0f, 0.6f }.Select(x => (new Vector3(0.12f, 0.11f, Side - 0.02f), new Vector3(x, -0.125f, 0f)))), Wood[(tint + 1) % 3]);
                break;
            case Sim.Piece.Net:
                // A frame on two rolls of cork, the net slung inside, half in the water.
                Mats.Part(n, Boxes("net frame", new[] { -1f, 1f }.SelectMany(k => new[] { (new Vector3(Side - 0.01f, 0.10f, 0.15f), new Vector3(0, -0.05f, k * 0.67f)), (new Vector3(0.15f, 0.10f, Side - 0.32f), new Vector3(k * 0.67f, -0.05f, 0)) })), Wood[1]);
                Mats.Part(n, Meshwork(), Mats.Rope);
                foreach (float z in new[] { -0.63f, 0.63f }) Mats.Part(n, Mats.Cyl(0.13f, 1.36f, 10), CorkBark, new Vector3(0, -0.22f, z), new Vector3(0, 0, 90));
                break;
            case Sim.Piece.Posts:
                Posts(High);
                Mats.Part(n, Mats.Box(0.10f, 0.11f, Side), Wood[0], new Vector3(0, High - 0.05f, 0));
                foreach (float z in new[] { -1f, 1f }) Mats.Part(n, Mats.Box(0.05f, 0.46f, 0.06f), Wood[2], new Vector3(0, High - 0.24f, z * 0.52f), new Vector3(z * 45, 0, 0));
                break;
            case Sim.Piece.Wall: Posts(High); Boards(0.01f, High); Rail(0.4f); Rail(1.75f); break;
            case Sim.Piece.HalfWall:
                Posts(1.04f);
                Rail(1.0f, 0.06f);
                foreach (float y in new[] { 0.34f, 0.67f }) Mats.Part(n, Mats.Cyl(0.016f, Side, 6), Mats.Rope, new Vector3(0, y, 0), new Vector3(90, 0, 0));
                break;
            case Sim.Piece.LowWall: Posts(1.04f); Boards(0.01f, 0.98f); Rail(1.0f, 0.06f); break;
            case Sim.Piece.Window:
                Posts(High); Boards(0.01f, 0.88f); Boards(1.72f, High); Rail(0.90f); Rail(1.70f);
                foreach (float z in new[] { -1f, 1f }) Mats.Part(n, Mats.Box(0.04f, 0.82f, 0.26f), Wood[0], new Vector3(0, 1.30f, z * (Side / 2 - 0.17f)));
                Mats.Part(n, Mats.Box(0.012f, 0.80f, Side - 0.56f), Mats.Std(new Color(0.62f, 0.85f, 0.86f), 0.05f, 0, 0.28f), new Vector3(0, 1.30f, 0));
                Mats.Part(n, Mats.Box(0.03f, 0.80f, 0.035f), Wood[2], new Vector3(0, 1.30f, 0));
                Mats.Part(n, Mats.Box(0.03f, 0.035f, Side - 0.56f), Wood[2], new Vector3(0, 1.30f, 0));
                break;
            case Sim.Piece.Door or Sim.Piece.Gate:
                // Two leaves, open inward: a doorway as wide as the side.
                float top = p == Sim.Piece.Gate ? 0.98f : 2.0f;
                Posts(p == Sim.Piece.Gate ? 1.12f : High);
                if (p == Sim.Piece.Door) Mats.Part(n, Mats.Box(0.08f, 0.16f, Side), Wood[0], new Vector3(0, High - 0.08f, 0));
                foreach (float z in new[] { -1f, 1f })
                {
                    var leaf = new Node3D { Position = new Vector3(-0.04f, 0, z * (Side / 2 - 0.08f)), RotationDegrees = new Vector3(0, z * -80, 0) };
                    n.AddChild(leaf);
                    for (int k = 0; k < 3; k++) Mats.Part(leaf, Mats.Box(0.035f, top - 0.06f, 0.215f), Wood[k], new Vector3(0, top / 2 + 0.02f, -z * (0.11f + k * 0.22f)));
                    foreach (float y in new[] { 0.22f, 0.78f }) Mats.Part(leaf, Mats.Box(0.04f, 0.09f, 0.64f), Wood[2], new Vector3(-0.03f, top * y, -z * 0.33f));
                }
                break;
            case Sim.Piece.Stairs:
                float slope = Mathf.RadToDeg(Mathf.Atan2(Raft.Storey, Side)), length = new Vector2(Side, Raft.Storey).Length();
                foreach (float z in new[] { -0.64f, 0.64f }) Mats.Part(n, Mats.Box(length, 0.17f, 0.06f), Wood[1], new Vector3(0.03f, Raft.Storey / 2 - 0.05f, z), new Vector3(0, 0, slope));
                for (int k = 0; k < 9; k++) Mats.Part(n, Mats.Box(0.24f, 0.04f, 1.24f), Wood[k % 3], new Vector3((k + 0.5f) * Side / 9 - Side / 2, (k + 0.6f) * Raft.Storey / 9, 0));
                break;
            case Sim.Piece.Roof:
                // Rows of palm on a frame, laid like tiles.
                Mats.Part(n, Mats.Box(Side + 0.04f, 0.12f, Side + 0.04f), Thatch, new Vector3(0, 0.02f, 0));
                for (int row = 0; row < 3; row++) for (int k = 0; k < 3; k++)
                    Scaled(n, Leaf, DryPalm, new Vector3(0.95f, 1.2f, 1.3f), new Vector3((row - 1) * 0.5f, 0.10f, (k - 1) * 0.5f), new Vector3(0, row % 2 * 180 + 90, 0));
                foreach (float z in new[] { -0.5f, 0.5f }) Mats.Part(n, Mats.Box(Side, 0.08f, 0.08f), Wood[1], new Vector3(0, -0.08f, z));
                break;
            case Sim.Piece.Slope: return Slope((u, v) => 1.05f * (0.5f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))), _ => true);
            case Sim.Piece.Ladder:
                // Two poles and their rungs, lashed. They pass the floor above for the hands.
                Mats.Part(n, Together("ladder wood", new[] { -0.25f, 0.25f }.Select(z => ((Mesh)Mats.Cyl(0.034f, High + 0.62f, 8), new Transform3D(Basis.Identity, new Vector3(Side / 2 - 0.10f, High / 2 + 0.31f, z))))
                    .Concat(Enumerable.Range(0, 9).Select(k => ((Mesh)Mats.Cyl(0.021f, 0.60f, 8), new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), new Vector3(Side / 2 - 0.135f, 0.24f + k * 0.26f, 0)))))), Wood[1]);
                Mats.Part(n, Together("ladder rope", Enumerable.Range(0, 18).Select(k => ((Mesh)Mats.Box(0.085f, 0.05f, 0.085f), new Transform3D(new Basis(Vector3.Right, 0.5f), new Vector3(Side / 2 - 0.112f, 0.24f + k / 2 * 0.26f, k % 2 * 0.5f - 0.25f))))), Mats.Rope);
                break;
            case Sim.Piece.Armor:
                Mats.Part(n, Mats.Box(Side + 0.05f, 0.13f, Side + 0.05f), Rust, new Vector3(0, -0.11f, 0));
                for (int k = 0; k < 12; k++)
                {
                    var dir = Raft.Normal(k / 3);
                    float along = (k % 3 - 1) * 0.5f;
                    Mats.Part(n, Mats.Cyl(0.026f, 0.03f, 8), Steel, new Vector3(dir.X * 0.775f - dir.Y * along, -0.11f, dir.Y * 0.775f + dir.X * along), new Vector3(0, -Mathf.RadToDeg(Mathf.Atan2(dir.Y, dir.X)), 90));
                }
                break;
        }
        return n;
    }

    static readonly StandardMaterial3D Thatch = Grain(new Color(0.78f, 0.68f, 0.46f), scale: 4);

    static Mesh Together(string name, IEnumerable<(Mesh mesh, Transform3D at)> all)
    {
        if (Merged.TryGetValue(name, out var had)) return had;
        var st = new SurfaceTool();
        foreach (var (mesh, at) in all) st.AppendFrom(mesh, 0, at);
        return Merged[name] = st.Commit();
    }

    /// <summary>
    /// One square of a thatched roof. rise(u, v): its height, (u, v) in squares from its middle, exact at the corners, the sides and the middle.
    /// It hangs over its eaves.
    /// </summary>
    public static Node3D Slope(Func<float, float, float> rise, Func<int, bool> eaves)
    {
        const float over = 0.19f, thick = 0.11f, drop = over / Side * Raft.Slant;
        var h = new float[3, 3];
        var key = new System.Text.StringBuilder("slope");
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) key.Append(' ').Append(Mathf.RoundToInt((h[i, j] = rise(i / 2f - 0.5f, j / 2f - 0.5f)) * 100));
        for (int s = 0; s < 4; s++) key.Append(eaves(s) ? 'e' : '-');
        string name = key.ToString();
        var n = new Node3D();
        if (!Merged.ContainsKey(name))
        {
            Vector3 At(int i, int j)
            {
                float x = i == 2 && eaves(0) ? over : i == 0 && eaves(2) ? -over : 0, z = j == 2 && eaves(3) ? over : j == 0 && eaves(1) ? -over : 0;
                return new((i / 2f - 0.5f) * Side + x, h[i, j] - (x != 0 || z != 0 ? drop : 0), (j / 2f - 0.5f) * Side + z);
            }
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            st.SetSmoothGroup(uint.MaxValue); // flat faces
            void Tri(Vector3 a, Vector3 b, Vector3 c) { st.AddVertex(a); st.AddVertex(b); st.AddVertex(c); }
            var rim = new[] { (0, 0), (1, 0), (2, 0), (2, 1), (2, 2), (1, 2), (0, 2), (0, 1) };
            var under = Vector3.Down * thick;
            var frame = new List<(Vector3 from, Vector3 to)>();
            for (int k = 0; k < 8; k++)
            {
                var (a, b) = (rim[k], rim[(k + 1) % 8]);
                Vector3 m = At(1, 1), p = At(a.Item1, a.Item2), q = At(b.Item1, b.Item2);
                Tri(m, p, q);
                Tri(m + under, q + under, p + under);
                // The frame that carries it, seen from inside.
                foreach (var (from, to) in new[] { (m, p), (p, q) })
                    if (k % 2 == 0 || from != m) frame.Add((from, to));
                Tri(p, p + under, q + under); Tri(p, q + under, q);
            }
            st.GenerateNormals();
            Merged[name] = st.Commit();
            Merged[name + " frame"] = Together(name + " frame", frame.Select(f =>
            {
                var way = f.to - f.from;
                var up = way.Cross(Vector3.Up).Cross(way).Normalized();
                return ((Mesh)Mats.Box(1, 1, 1), new Transform3D(new Basis(way, up * 0.07f, way.Cross(up).Normalized() * 0.055f), (f.from + f.to) / 2 + Vector3.Down * (thick + 0.02f)));
            }));
            var leaves = new SurfaceTool();
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    float u = (i - 1) / 3f + (j % 2 - 0.5f) * 0.05f, v = (j - 1) / 3f + (i % 2 - 0.5f) * 0.05f;
                    var down = new Vector3(rise(u - 0.03f, v) - rise(u + 0.03f, v), 0, rise(u, v - 0.03f) - rise(u, v + 0.03f));
                    // On a ridge the leaf goes to one side, then to the other.
                    if (down.LengthSquared() < 1e-5f) down = (h[1, 0] > h[0, 1] ? Vector3.Right : Vector3.Back) * ((i + j) % 2 == 0 ? 1 : -1);
                    down = down.Normalized();
                    var along = new Vector3(down.X * Side * 0.1f, rise(u + down.X * 0.1f, v + down.Z * 0.1f) - rise(u, v), down.Z * Side * 0.1f).Normalized();
                    var side = along.Cross(Vector3.Up).Normalized();
                    var basis = new Basis(along, side.Cross(along), side) * Basis.FromScale(new Vector3(1.05f, 1.1f, 1.35f));
                    leaves.AppendFrom(Leaf, 0, new Transform3D(basis, new Vector3(u * Side, rise(u, v) + 0.045f + (i * 3 + j) % 4 * 0.008f, v * Side) + along * 0.10f));
                }
            Merged[name + " leaves"] = leaves.Commit();
        }
        Mats.Part(n, Merged[name], Thatch);
        Mats.Part(n, Merged[name + " frame"], Wood[1]);
        Mats.Part(n, Merged[name + " leaves"], DryPalm);
        return n;
    }

    // --- Stations ---------------------------------------------------------------------------------

    /// <summary>A float: rolls of cork bark tied together.</summary>
    public static Node3D CorkBundle()
    {
        var n = new Node3D { Position = new Vector3(0, -0.31f, 0) };
        for (int k = 0; k < 4; k++)
        {
            float z = (k - 1.5f) * 0.19f, r = 0.105f + 0.012f * ((k * 7) % 3);
            Mats.Part(n, Shapes.Tube([new(-0.47f - 0.02f * k, 0, z), new(-0.15f, 0.012f, z), new(0.2f, -0.01f, z), new(0.44f + 0.03f * (k % 2), 0, z)], [r, r * 1.06f, r * 0.96f, r], 12, 4), CorkBark);
        }
        foreach (float x in new[] { -0.28f, 0.27f }) Mats.Part(n, Mats.Box(0.035f, 0.262f, 0.80f), Mats.Rope, new Vector3(x, 0, 0));
        return n;
    }
    static readonly StandardMaterial3D CorkBark = Grain(new Color(0.95f, 0.74f, 0.52f), scale: 1.6f);

    static readonly StandardMaterial3D RugRed = Mats.Std(new Color(0.50f, 0.13f, 0.10f), 0.95f), RugSand = Mats.Std(new Color(0.80f, 0.64f, 0.40f), 0.95f);

    static Node3D Child(Node3D parent, string name) { var c = new Node3D { Name = name }; parent.AddChild(c); return c; }

    /// <summary>What lies in one place of a machine: on the grill, in the earth, in the pot.</summary>
    public static Node3D Working(Station s, Item what, bool done)
    {
        var n = new Node3D();
        switch (s)
        {
            case Sim.Station.Pot: Mats.Part(n, Mats.Cyl(0.158f, 0.02f, 24), Broth(what)); break;
            case Sim.Station.Pasture: Mats.Part(n, _turf ??= Turf(), Grass); break;
            case Sim.Station.Planter: Crop(n, what, 3); break;
            case Sim.Station.Plot: Crop(n, what, 1); break;
            default:
                if (what == Sim.Item.Fish) Lay(n, done, 0.42f, new Vector3(0, 0.025f, 0), 80);
                else if (what == Sim.Item.Potato) Scaled(n, Tuber, done ? Roast : Skin, 0.09f, new Vector3(0, 0.055f, 0));
                else { var food = Item(done ? Recipes.Cooking[what] : what); (food.Scale, food.Position) = (Vector3.One * (what == Sim.Item.Crab ? 0.42f : 0.46f), new Vector3(0, what == Sim.Item.Crab ? 0.03f : 0.01f, 0)); n.AddChild(food); }
                break;
        }
        return n;
    }

    internal static StandardMaterial3D Hay => Straw;
    static readonly StandardMaterial3D Gold = Grain(new Color(1.0f, 0.74f, 0.30f), 0.75f, 7);
    /// <summary>A dried fish, by the tail.</summary>
    internal static void Hang(Node3D n, float size, Vector3 pos, float yaw) => Scaled(n, Sardine, Cooked, size, pos, new Vector3(-90, yaw, 0));
    static readonly Mesh Puddle = Shapes.Lump(31, 0.55f, new Vector3(1, 0.35f, 1), 24);
    static readonly StandardMaterial3D Grass = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    static Mesh? _turf;
    /// <summary>A patch of thick grass, 0.7 by 0.4, its foot in the earth.</summary>
    static ArrayMesh Turf()
    {
        var m = new MeshData();
        var rng = new Random(3);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        for (int k = 0; k < 260; k++)
        {
            var foot = new Vector3(R(-0.33f, 0.33f), 0, R(-0.20f, 0.20f));
            float high = R(0.15f, 0.30f), way = R(0, Mathf.Tau), lean = R(0.02f, 0.11f);
            var over = new Vector3(Mathf.Cos(way), 0, Mathf.Sin(way));
            var side = new Vector3(-over.Z, 0, over.X) * R(0.005f, 0.009f);
            var tint = new Color(0.16f, 0.30f, 0.07f).Lerp(new Color(0.42f, 0.56f, 0.16f), R(0, 1));
            int first = m.V.Count;
            foreach (var (t, w) in new[] { (0f, 1f), (0.5f, 0.85f), (1f, 0.08f) })
                foreach (float s in new[] { -1f, 1f })
                {
                    m.V.Add(foot + Vector3.Up * high * t + over * lean * t * t + side * s * w);
                    m.N.Add((Vector3.Up + over * 0.4f).Normalized());
                    m.C.Add(tint.Darkened(0.55f * (1 - t)));
                }
            m.Quad(first, first + 1, first + 2, first + 3);
            m.Quad(first + 2, first + 3, first + 4, first + 5);
        }
        return m.Commit();
    }

    /// <summary>Plants of one kind, their foot in the earth: so many side by side along X. One alone is bushier.</summary>
    static void Crop(Node3D n, Item what, int plants)
    {
        if (what is Sim.Item.Coconut or Sim.Item.Banana) { var young = Plants.Sapling(what == Sim.Item.Banana); young.Position = new Vector3(0, -0.12f, 0); n.AddChild(young); return; }
        bool beet = what == Sim.Item.Beet;
        int leaves = plants == 1 ? 10 : 6;
        float big = plants == 1 ? 0.44f : 0.36f;
        IEnumerable<(Mesh, Transform3D)> Leaves(bool red)
        {
            for (int p = 0; p < plants; p++)
                for (int k = 0; k < leaves; k++)
                {
                    if ((beet && k % 2 == 0) != red) continue;
                    float a = k * Mathf.Tau / leaves + p, size = big - k % 3 * 0.05f;
                    yield return (Leaf, new Transform3D(new Basis(Vector3.Up, -a) * new Basis(Vector3.Back, 0.84f - k % 3 * 0.14f) * Basis.FromScale(Vector3.One * size),
                        new Vector3((p - (plants - 1) / 2f) * 0.25f + Mathf.Cos(a) * size * 0.2f, 0.24f, Mathf.Sin(a) * size * 0.2f)));
                }
        }
        Mats.Part(n, Together($"crop {what} {plants} green", Leaves(false)), Green);
        if (!beet) return;
        Mats.Part(n, Together($"crop {what} {plants} red", Leaves(true).Concat(Enumerable.Range(0, plants).Select(p => (Bulb, new Transform3D(Basis.FromScale(Vector3.One * (plants == 1 ? 0.085f : 0.06f)), new Vector3((p - (plants - 1) / 2f) * 0.25f, 0.13f, 0)))))), Beetroot);
    }

    /// <summary>A boiler over a brick firebox, one cylinder, a flywheel, and a leg down to the propeller.</summary>
    static void SteamEngine(Node3D n)
    {
        foreach (float z in new[] { -0.26f, 0.26f }) Mats.Part(n, Mats.Box(1.22f, 0.09f, 0.11f), Wood[z < 0 ? 0 : 2], new Vector3(0, 0.045f, z));
        // Firebox: bricks on three sides, the mouth toward the player.
        for (int row = 0; row < 2; row++)
        {
            foreach (float z in new[] { -0.215f, 0.215f }) for (int k = 0; k < 3; k++) Mats.Part(n, Mats.Box(0.235f, 0.115f, 0.10f), Clay, new Vector3(-0.44f + k * 0.245f - row * 0.03f, 0.15f + row * 0.122f, z));
            for (int k = 0; k < 2; k++) Mats.Part(n, Mats.Box(0.10f, 0.115f, 0.20f), Clay, new Vector3(0.10f, 0.15f + row * 0.122f, k * 0.21f - 0.105f));
        }
        Mats.Part(n, Mats.Box(0.62f, 0.02f, 0.36f), Char, new Vector3(-0.22f, 0.10f, 0));
        for (int k = 0; k < 3; k++) Mats.Part(n, Mats.Cyl(0.035f, 0.40f, 8), Wood[k], new Vector3(-0.30f + k * 0.02f, 0.135f + k % 2 * 0.05f, k * 0.09f - 0.09f), new Vector3(0, k * 9 - 9, 90));
        var fire = Child(n, "Open");
        fire.AddChild(new FireSound());
        Scaled(fire, Pebble, Ember, 0.17f, new Vector3(-0.28f, 0.17f, 0));
        fire.AddChild(new OmniLight3D { Position = new Vector3(-0.72f, 0.24f, 0), LightColor = new Color(1, 0.45f, 0.15f), OmniRange = 2.8f, LightEnergy = 1.5f });
        // The boiler, its hoops, its rivets and its front door.
        Mats.Part(n, Mats.Cyl(0.265f, 0.80f, 30), Mats.Iron, new Vector3(-0.17f, 0.60f, 0), new Vector3(0, 0, 90));
        foreach (float x in new[] { -0.52f, -0.17f, 0.18f }) Mats.Part(n, Mats.Cyl(0.273f, 0.035f, 30), Mats.Brass, new Vector3(x, 0.60f, 0), new Vector3(0, 0, 90));
        Mats.Part(n, Mats.Cyl(0.20f, 0.03f, 26), Rust, new Vector3(-0.58f, 0.60f, 0), new Vector3(0, 0, 90));
        Mats.Part(n, Together("rivets", Enumerable.Range(0, 14).Select(k => ((Mesh)Mats.Box(0.016f, 0.022f, 0.022f), new Transform3D(new Basis(Vector3.Right, k * Mathf.Tau / 14), new Vector3(-0.578f, 0.60f + Mathf.Cos(k * Mathf.Tau / 14) * 0.232f, Mathf.Sin(k * Mathf.Tau / 14) * 0.232f))))), Mats.Brass);
        Mats.Part(n, Mats.Cyl(0.055f, 0.03f, 18), Mats.Brass, new Vector3(-0.60f, 0.66f, 0), new Vector3(0, 0, 90)); // the gauge
        Mats.Part(n, Mats.Cyl(0.044f, 0.012f, 18), Bone, new Vector3(-0.617f, 0.66f, 0), new Vector3(0, 0, 90));
        Mats.Part(n, Mats.Box(0.006f, 0.034f, 0.006f), RugRed, new Vector3(-0.625f, 0.672f, 0.006f), new Vector3(28, 0, 0));
        // Chimney, dome and valve.
        Mats.Part(n, Mats.Cyl(0.075f, 1.12f, 16, 0.065f), Mats.Iron, new Vector3(-0.42f, 1.38f, 0));
        Mats.Part(n, Mats.Cyl(0.068f, 0.10f, 16, 0.105f), Mats.Brass, new Vector3(-0.42f, 1.97f, 0));
        Mats.Part(n, Mats.Cyl(0.105f, 0.07f, 16), Mats.Brass, new Vector3(-0.42f, 0.86f, 0));
        Mats.Part(n, new SphereMesh { Radius = 0.115f, Height = 0.23f, RadialSegments = 20, Rings = 10 }, Mats.Brass, new Vector3(-0.08f, 0.87f, 0));
        Mats.Part(n, Mats.Cyl(0.02f, 0.16f, 10), Copper, new Vector3(-0.08f, 1.01f, 0));
        Mats.Part(n, Shapes.Tube([new(-0.08f, 0.93f, 0.05f), new(0.05f, 0.96f, 0.20f), new(0.10f, 0.80f, 0.33f), new(0.02f, 0.66f, 0.345f)], [0.020f, 0.020f, 0.020f, 0.020f], 10, 5), Copper);
        // The cylinder beside the boiler; its rod turns the flywheel.
        Mats.Part(n, Mats.Cyl(0.072f, 0.27f, 18), Mats.Brass, new Vector3(-0.06f, 0.60f, 0.345f), new Vector3(0, 0, 90));
        foreach (float x in new[] { -0.20f, 0.08f }) Mats.Part(n, Mats.Cyl(0.084f, 0.022f, 18), Mats.Iron, new Vector3(x, 0.60f, 0.345f), new Vector3(0, 0, 90));
        Mats.Part(n, Mats.Box(0.10f, 0.42f, 0.10f), Mats.Iron, new Vector3(0.44f, 0.29f, 0.20f));
        Mats.Part(n, Mats.Box(0.10f, 0.42f, 0.10f), Mats.Iron, new Vector3(0.44f, 0.29f, -0.22f));
        Mats.Part(n, Mats.Cyl(0.026f, 0.72f, 12), Steel, new Vector3(0.44f, 0.52f, 0), new Vector3(90, 0, 0));
        var fly = Child(n, "Flywheel");
        fly.Position = new Vector3(0.44f, 0.52f, 0);
        Mats.Part(fly, new TorusMesh { InnerRadius = 0.225f, OuterRadius = 0.295f, Rings = 36, RingSegments = 8 }, Mats.Iron, new Vector3(0, 0, -0.05f), new Vector3(90, 0, 0)).Scale = new Vector3(1, 1.3f, 1);
        foreach (int k in new[] { 0, 1, 2 }) Mats.Part(fly, Mats.Box(0.48f, 0.032f, 0.026f), Rust, new Vector3(0, 0, -0.05f), new Vector3(0, 0, k * 60));
        Mats.Part(fly, Mats.Cyl(0.05f, 0.09f, 16), Mats.Brass, new Vector3(0, 0, -0.05f), new Vector3(90, 0, 0));
        Mats.Part(fly, Mats.Box(0.18f, 0.05f, 0.022f), Mats.Iron, new Vector3(0.055f, 0, 0.32f));
        Mats.Part(fly, Mats.Cyl(0.018f, 0.07f, 10), Mats.Brass, new Vector3(Crank, 0, 0.345f), new Vector3(90, 0, 0));
        var rod = Child(n, "Rod");
        Mats.Part(rod, Mats.Box(RodLength, 0.030f, 0.020f), Steel, new Vector3(RodLength / 2, 0, 0));
        Mats.Part(rod, Mats.Cyl(0.024f, 0.035f, 12), Mats.Brass, default, new Vector3(90, 0, 0));
        var stem = Child(n, "Stem");
        Mats.Part(stem, Mats.Cyl(0.015f, 0.24f, 10), Steel, new Vector3(-0.12f, 0, 0), new Vector3(0, 0, 90));
        // Down through the deck, to the screw.
        Mats.Part(n, Mats.Cyl(0.085f, 0.12f, 16), Mats.Brass, new Vector3(0.44f, 0.06f, 0));
        Mats.Part(n, Mats.Cyl(0.045f, 1.35f, 12), Mats.Iron, new Vector3(0.44f, -0.55f, 0));
        Mats.Part(n, Mats.Cyl(0.075f, 0.30f, 16, 0.055f), Mats.Iron, new Vector3(0.48f, -1.18f, 0), new Vector3(0, 0, 90));
        var screw = Child(n, "Screw");
        screw.Position = new Vector3(0.30f, -1.18f, 0);
        Mats.Part(screw, Mats.Cyl(0.035f, 0.10f, 12, 0.06f), Mats.Brass, default, new Vector3(0, 0, 90));
        foreach (int k in new[] { 0, 1, 2 })
        {
            var arm = Child(screw, $"Blade{k}");
            arm.RotationDegrees = new Vector3(k * 120, 0, 0);
            Scaled(arm, Bulb, Mats.Brass, new Vector3(0.022f, 0.15f, 0.075f), new Vector3(0, 0.15f, 0), new Vector3(0, 38, 0));
        }
        n.AddChild(new ChimneySmoke { Name = "Smoke", Position = new Vector3(-0.42f, 2.02f, 0), Emitting = false });
        n.AddChild(new EngineSound { Name = "Sound", Position = new Vector3(0, 0.6f, 0) });
    }

    const float Crank = 0.125f, RodLength = 0.36f;

    /// <summary>One turn of the machine: flywheel, crank, rod and screw at this angle.</summary>
    public static void TurnEngine(Node3D engine, float angle)
    {
        engine.GetNode<Node3D>("Flywheel").Rotation = new Vector3(0, 0, angle);
        engine.GetNode<Node3D>("Screw").Rotation = new Vector3(angle * 1.7f, 0, 0);
        // The far end of the rod runs straight, at the height of the shaft; the other one follows the crank.
        var pin = new Vector3(0.44f + Mathf.Cos(angle) * Crank, 0.52f + Mathf.Sin(angle) * Crank, 0.345f);
        const float rail = 0.56f;
        float x = pin.X - Mathf.Sqrt(RodLength * RodLength - (pin.Y - rail) * (pin.Y - rail));
        var rod = engine.GetNode<Node3D>("Rod");
        (rod.Position, rod.Rotation) = (new Vector3(x, rail, 0.345f), new Vector3(0, 0, Mathf.Atan2(pin.Y - rail, pin.X - x)));
        engine.GetNode<Node3D>("Stem").Position = new Vector3(x, rail, 0.345f);
    }

    public static Node3D Station(Station s)
    {
        var n = new Node3D();
        switch (s)
        {
            case Sim.Station.SolarStill:
                Models.Add(n, "wooden_crate_02", 0.72f, new Vector3(0, 0.14f, 0));
                Models.Add(n, "brass_pot_01", 0.34f, new Vector3(-0.05f, 0.42f, 0));
                Mats.Part(n, Mats.Cyl(0.22f, 0.3f, 18, 0.02f), Mats.Glass, new Vector3(-0.05f, 0.72f, 0));
                Mats.Part(n, Mats.Cyl(0.015f, 0.35f, 8), Mats.Brass, new Vector3(0.20f, 0.52f, 0), new Vector3(0, 0, 50));
                Models.Add(n, "wooden_bucket_02", 0.26f, new Vector3(0.42f, 0.10f, 0.05f));
                break;
            // Whoever puts a chest down has its front before them: the front is -X.
            case Sim.Station.Crate or Sim.Station.Chest or Sim.Station.Trunk:
                var box = Child(n, "Box");
                box.RotationDegrees = new Vector3(0, -90, 0);
                if (s == Sim.Station.Crate) Crate(box);
                else if (s == Sim.Station.Trunk) Trunk(box);
                else { box.Scale = new Vector3(1.12f, 1.15f, 1.15f); Chest(box).Name = "Lid"; }
                break;
            case Sim.Station.Streamer:
                Mats.Part(n, Mats.Cyl(0.035f, 2.1f, 10, 0.022f), Wood[1], new Vector3(0, 1.05f, 0));
                Mats.Part(n, Mats.Cyl(0.05f, 0.05f, 10), Mats.Rope, new Vector3(0, 0.05f, 0));
                var flag = Child(n, "Flag");
                Mats.Part(flag, new PlaneMesh { Size = new Vector2(0.95f, 0.17f), SubdivideWidth = 18, Orientation = PlaneMesh.OrientationEnum.Z }, Ribbon, new Vector3(0.49f, 2.0f, 0));
                break;
            case Sim.Station.Sail:
                Mats.Part(n, Mats.Cyl(0.055f, 3.2f, 12, 0.04f), Wood[1], new Vector3(0, 1.6f, 0));
                Mats.Part(n, Mats.Cyl(0.11f, 0.10f, 12), Wood[2], new Vector3(0, 0.05f, 0));
                Mats.Part(n, Mats.Cyl(0.032f, 1.95f, 10), Wood[2], new Vector3(0.07f, 2.95f, 0), new Vector3(90, 0, 0));
                foreach (float z in new[] { -1f, 1f }) Mats.Part(n, Mats.Cyl(0.008f, 1.02f, 5), Mats.Rope, new Vector3(0.03f, 3.06f, z * 0.47f), new Vector3(z * -76, 0, 0));
                var set = Child(n, "Open");
                Mats.Part(set, new PlaneMesh { Size = new Vector2(1.75f, 1.75f), SubdivideWidth = 12, SubdivideDepth = 12, Orientation = PlaneMesh.OrientationEnum.X }, Sail, new Vector3(0.08f, 2.05f, 0));
                Mats.Part(set, Mats.Cyl(0.026f, 1.85f, 10), Wood[2], new Vector3(0.08f, 1.16f, 0), new Vector3(90, 0, 0));
                var furled = Child(n, "Closed");
                Mats.Part(furled, Mats.Cyl(0.085f, 1.72f, 12), Straw, new Vector3(0.09f, 2.84f, 0), new Vector3(90, 0, 0));
                for (int k = 0; k < 5; k++) Mats.Part(furled, Mats.Cyl(0.092f, 0.03f, 12), Mats.Rope, new Vector3(0.09f, 2.84f, (k - 2) * 0.38f), new Vector3(90, 0, 0));
                set.Visible = false;
                break;
            case Sim.Station.Anchor:
                foreach (float z in new[] { -0.26f, 0.26f }) Mats.Part(n, Mats.Cyl(0.05f, 0.55f, 10), Wood[1], new Vector3(0, 0.27f, z));
                Mats.Part(n, Mats.Cyl(0.035f, 0.75f, 10), Wood[2], new Vector3(0, 0.45f, 0), new Vector3(90, 0, 0));
                for (int k = 0; k < 6; k++) Scaled(n, Ring, Mats.Rope, 0.5f, new Vector3(0, 0.45f, k * 0.05f - 0.125f), new Vector3(90, 0, 0));
                var down = Child(n, "Open");
                Mats.Part(down, Mats.Cyl(0.012f, 15f, 6), Mats.Rope, new Vector3(0.52f, -7.3f, 0));
                Mats.Part(down, Mats.Cyl(0.012f, 0.55f, 6), Mats.Rope, new Vector3(0.27f, 0.32f, 0), new Vector3(0, 0, 62));
                var up = Child(n, "Closed");
                Scaled(up, Pebble, Stone, 0.20f, new Vector3(0.36f, 0.16f, 0));
                foreach (float a in new[] { 0f, 90f }) Mats.Part(up, new TorusMesh { InnerRadius = 0.175f, OuterRadius = 0.205f, Rings = 16, RingSegments = 6 }, Mats.Rope, new Vector3(0.36f, 0.16f, 0), new Vector3(90, a, 0));
                down.Visible = false;
                break;
            case Sim.Station.Helm:
                Mats.Part(n, Mats.Box(0.36f, 0.06f, 0.56f), Wood[1], new Vector3(0, 0.03f, 0));
                Mats.Part(n, Mats.Cyl(0.105f, 0.92f, 8, 0.075f), Wood[0], new Vector3(0.05f, 0.50f, 0));
                foreach (float y in new[] { 0.10f, 0.90f }) Mats.Part(n, Mats.Cyl(0.11f - y * 0.028f, 0.035f, 16), Mats.Brass, new Vector3(0.05f, y, 0));
                foreach (float z in new[] { -1f, 1f }) Mats.Part(n, Mats.Box(0.05f, 0.30f, 0.05f), Wood[2], new Vector3(0.05f, 0.18f, z * 0.13f), new Vector3(z * -38, 0, 0));
                Mats.Part(n, Mats.Cyl(0.055f, 0.30f, 16), Mats.Brass, new Vector3(0, 0.98f, 0), new Vector3(0, 0, 90));
                var wheel = Child(n, "Wheel");
                wheel.Position = new Vector3(-0.16f, 0.98f, 0);
                Mats.Part(wheel, new TorusMesh { InnerRadius = 0.235f, OuterRadius = 0.295f, Rings = 40, RingSegments = 8 }, Wood[0], default, new Vector3(0, 0, 90)).Scale = new Vector3(1, 1.5f, 1);
                Mats.Part(wheel, new TorusMesh { InnerRadius = 0.255f, OuterRadius = 0.275f, Rings = 40, RingSegments = 6 }, Mats.Brass, new Vector3(-0.022f, 0, 0), new Vector3(0, 0, 90));
                Mats.Part(wheel, Mats.Cyl(0.065f, 0.075f, 20), Mats.Brass, default, new Vector3(0, 0, 90));
                for (int k = 0; k < 8; k++)
                {
                    var spoke = Child(wheel, $"Spoke{k}");
                    spoke.RotationDegrees = new Vector3(k * 45, 0, 0);
                    Mats.Part(spoke, Mats.Cyl(0.013f, 0.24f, 8), Wood[2], new Vector3(0, 0.15f, 0));
                    Mats.Part(spoke, Mats.Cyl(0.015f, 0.11f, 10, 0.021f), k == 0 ? Mats.Brass : Wood[1], new Vector3(0, 0.345f, 0));
                }
                // The engine order dial: straight up is stop, to the right is ahead.
                Mats.Part(n, Mats.Cyl(0.014f, 0.34f, 8), Mats.Brass, new Vector3(0.05f, 1.12f, 0));
                Mats.Part(n, Mats.Cyl(0.105f, 0.05f, 28), Mats.Brass, new Vector3(0.02f, 1.36f, 0), new Vector3(0, 0, 90));
                Mats.Part(n, Mats.Cyl(0.088f, 0.012f, 28), Bone, new Vector3(-0.010f, 1.36f, 0), new Vector3(0, 0, 90));
                foreach (int k in new[] { -1, 0, 1, 2 }) Mats.Part(n, Mats.Box(0.006f, 0.022f, 0.007f), k == 0 ? RugRed : Mats.Iron, new Vector3(-0.018f, 1.36f + Mathf.Cos(k * 0.75f) * 0.068f, Mathf.Sin(k * 0.75f) * 0.068f), new Vector3(k * 43, 0, 0));
                var needle = Child(n, "Lever");
                needle.Position = new Vector3(-0.022f, 1.36f, 0);
                Mats.Part(needle, Mats.Box(0.008f, 0.075f, 0.010f), RugRed, new Vector3(0, 0.030f, 0));
                Mats.Part(needle, Mats.Cyl(0.014f, 0.014f, 12), Mats.Brass, default, new Vector3(0, 0, 90));
                break;
            case Sim.Station.Engine: SteamEngine(n); break;
            case Sim.Station.Smelter:
                for (int row = 0; row < 5; row++)
                    for (int k = 0; k < 7; k++)
                    {
                        if (row is 1 or 2 && k == 0) continue; // the mouth
                        float a = (k + row % 2 * 0.5f) * Mathf.Tau / 7, r = 0.36f - row * 0.035f;
                        Mats.Part(n, Mats.Box(0.13f, 0.135f, 0.30f - row * 0.02f), Clay, new Vector3(Mathf.Cos(a) * r, 0.07f + row * 0.142f, Mathf.Sin(a) * r), new Vector3(0, -Mathf.RadToDeg(a), 0));
                    }
                Mats.Part(n, Mats.Cyl(0.10f, 0.32f, 12, 0.08f), Rust, new Vector3(0, 0.84f, 0));
                var fire = Child(n, "Open");
                fire.AddChild(new FireSound());
                Scaled(fire, Pebble, Ember, 0.20f, new Vector3(0, 0.20f, 0));
                fire.AddChild(new OmniLight3D { Position = new Vector3(0.45f, 0.3f, 0), LightColor = new Color(1, 0.45f, 0.15f), OmniRange = 3, LightEnergy = 1.6f });
                break;
            case Sim.Station.Purifier:
                // A pot of sea water over a small fire; the steam runs down a brass pipe into a bottle.
                Mats.Part(n, Mats.Box(0.98f, 0.05f, 0.62f), Wood[1], new Vector3(0, 0.025f, 0));
                for (int k = 0; k < 7; k++) Scaled(n, Pebble, Stone, 0.10f, new Vector3(-0.20f + Mathf.Cos(k * 0.9f + 0.4f) * 0.22f, 0.10f, Mathf.Sin(k * 0.9f + 0.4f) * 0.22f), new Vector3(0, k * 70, 0));
                foreach (int k in new[] { 0, 1, 2 }) Mats.Part(n, Mats.Cyl(0.026f, 0.34f, 8), Wood[k], new Vector3(-0.20f, 0.09f + k * 0.025f, 0), new Vector3(90, k * 60, 0));
                foreach (int k in new[] { 0, 1, 2 }) Mats.Part(n, Mats.Cyl(0.014f, 0.48f, 6), Mats.Iron, new Vector3(-0.20f + Mathf.Cos(k * 2.094f) * 0.20f, 0.27f, Mathf.Sin(k * 2.094f) * 0.20f), new Vector3(Mathf.Sin(k * 2.094f) * -14, 0, Mathf.Cos(k * 2.094f) * 14));
                Models.Add(n, "brass_pot_01", 0.36f, new Vector3(-0.20f, 0.56f, 0));
                Mats.Part(n, Mats.Cyl(0.155f, 0.16f, 18, 0.03f), Copper, new Vector3(-0.20f, 0.72f, 0));
                Mats.Part(n, Shapes.Tube([new(-0.20f, 0.78f, 0), new(-0.12f, 0.87f, 0), new(0.10f, 0.80f, 0), new(0.27f, 0.56f, 0), new(0.30f, 0.40f, 0)], [0.022f, 0.022f, 0.020f, 0.018f, 0.016f], 10, 6), Mats.Brass);
                Mats.Part(n, Mats.Box(0.20f, 0.10f, 0.24f), Wood[0], new Vector3(0.30f, 0.10f, 0));
                var boil = Child(n, "Open");
                boil.AddChild(new FireSound());
                Scaled(boil, Pebble, Ember, 0.13f, new Vector3(-0.20f, 0.08f, 0));
                boil.AddChild(new OmniLight3D { Position = new Vector3(-0.20f, 0.3f, 0), LightColor = new Color(1, 0.45f, 0.15f), OmniRange = 3, LightEnergy = 1.4f });
                var flasks = Child(n, "Content");
                foreach (var what in new[] { Sim.Item.Bottle, Sim.Item.Water })
                {
                    var flask = Item(what);
                    (flask.Name, flask.Position, flask.Scale, flask.Visible) = ($"{what}", new Vector3(0.30f, 0.245f, 0), Vector3.One * 0.72f, false);
                    flasks.AddChild(flask);
                }
                break;
            case Sim.Station.Desk:
                for (int k = 0; k < 4; k++) Mats.Part(n, Mats.Box(0.86f, 0.035f, 0.135f), Wood[k % 3], new Vector3(0, 0.72f, k * 0.14f - 0.21f));
                foreach (float x in new[] { -0.36f, 0.36f }) foreach (float z in new[] { -0.2f, 0.2f }) Mats.Part(n, Mats.Box(0.06f, 0.71f, 0.06f), Wood[1], new Vector3(x, 0.355f, z));
                Mats.Part(n, Mats.Box(0.74f, 0.07f, 0.04f), Wood[2], new Vector3(0, 0.62f, 0.2f));
                // An open notebook, a brass lens on its stand, a gear.
                foreach (float side in new[] { -1f, 1f }) Mats.Part(n, Mats.Box(0.15f, 0.012f, 0.20f), Bone, new Vector3(-0.16f + side * 0.076f, 0.75f, 0.03f), new Vector3(0, 8, side * 5));
                Mats.Part(n, Mats.Cyl(0.05f, 0.015f, 14), Mats.Brass, new Vector3(0.2f, 0.745f, -0.05f));
                Mats.Part(n, Mats.Cyl(0.007f, 0.26f, 8), Mats.Brass, new Vector3(0.2f, 0.87f, -0.05f));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.062f, OuterRadius = 0.076f, Rings = 20, RingSegments = 6 }, Mats.Brass, new Vector3(0.14f, 1.0f, -0.05f), new Vector3(20, 0, 0));
                Mats.Part(n, Mats.Cyl(0.062f, 0.006f, 20), Mats.Glass, new Vector3(0.14f, 1.0f, -0.05f), new Vector3(20, 0, 0));
                var cog = Item(Sim.Item.Gear);
                (cog.Position, cog.Scale) = (new Vector3(0.24f, 0.745f, 0.14f), Vector3.One * 0.32f);
                n.AddChild(cog);
                break;
            case Sim.Station.Grill:
                for (int k = 0; k < 8; k++) Scaled(n, Pebble, Stone, 0.115f, new Vector3(Mathf.Cos(k * 0.785f) * 0.29f, 0.07f, Mathf.Sin(k * 0.785f) * 0.29f), new Vector3(0, k * 70, 0));
                foreach (float x in new[] { -0.33f, 0.33f }) Mats.Part(n, Mats.Cyl(0.018f, 0.48f, 8), Mats.Iron, new Vector3(x, 0.24f, 0));
                for (int k = 0; k < 7; k++) Mats.Part(n, Mats.Cyl(0.008f, 0.66f, 6), Mats.Iron, new Vector3(0, 0.40f, k * 0.06f - 0.18f), new Vector3(0, 0, 90));
                foreach (int k in new[] { 0, 1, 2 }) Mats.Part(n, Mats.Cyl(0.035f, 0.42f, 8), Wood[k], new Vector3(0, 0.06f + k * 0.03f, 0), new Vector3(90, k * 60, 0));
                var embers = Child(n, "Open");
                embers.AddChild(new FireSound());
                Scaled(embers, Pebble, Ember, 0.15f, new Vector3(0, 0.05f, 0));
                embers.AddChild(new OmniLight3D { Position = new Vector3(0, 0.3f, 0), LightColor = new Color(1, 0.45f, 0.15f), OmniRange = 3, LightEnergy = 1.4f });
                var onIt = Child(n, "Content");
                foreach (int k in new[] { 0, 1 }) Child(onIt, $"{k}").Position = new Vector3(k * 0.27f - 0.135f, 0.42f, 0);
                break;
            case Sim.Station.Pot:
                for (int k = 0; k < 9; k++) Scaled(n, Pebble, Stone, 0.10f, new Vector3(Mathf.Cos(k * 0.698f) * 0.26f, 0.06f, Mathf.Sin(k * 0.698f) * 0.26f), new Vector3(0, k * 70, 0));
                foreach (int k in new[] { 0, 1, 2 }) Mats.Part(n, Mats.Cyl(0.035f, 0.40f, 8), Wood[k], new Vector3(0, 0.05f + k * 0.03f, 0), new Vector3(90, k * 60, 0));
                var under = Child(n, "Open");
                under.AddChild(new FireSound());
                Scaled(under, Pebble, Ember, 0.15f, new Vector3(0, 0.05f, 0));
                under.AddChild(new OmniLight3D { Position = new Vector3(0, 0.22f, 0.3f), LightColor = new Color(1, 0.45f, 0.15f), OmniRange = 3, LightEnergy = 1.4f });
                foreach (int k in new[] { 0, 1, 2 })
                {
                    var foot = new Vector3(Mathf.Cos(k * 2.094f + 0.5f), 0, Mathf.Sin(k * 2.094f + 0.5f));
                    Mats.Part(n, Shapes.Tube([foot * 0.40f, foot * -0.06f + Vector3.Up * 1.16f], [0.024f, 0.018f], 8, 1), Wood[k]);
                }
                Mats.Part(n, Mats.Cyl(0.045f, 0.09f, 10), Mats.Rope, new Vector3(0, 1.02f, 0));
                Mats.Part(n, Mats.Cyl(0.009f, 0.36f, 6), Mats.Iron, new Vector3(0, 0.84f, 0));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.176f, OuterRadius = 0.192f, Rings = 24, RingSegments = 6 }, Mats.Iron, new Vector3(0, 0.53f, 0), new Vector3(90, 0, 0));
                Models.Add(n, "brass_pot_01", 0.40f, new Vector3(0, 0.36f, 0));
                Child(Child(n, "Content"), "0").Position = new Vector3(0, 0.50f, 0);
                break;
            case Sim.Station.Scarecrow:
                Mats.Part(n, Mats.Cyl(0.035f, 1.75f, 10), Wood[1], new Vector3(0, 0.875f, 0));
                foreach (float a in new[] { 45f, 135f }) Mats.Part(n, Mats.Box(0.44f, 0.05f, 0.06f), Wood[0], new Vector3(0, 0.03f, 0), new Vector3(0, a, 0));
                Mats.Part(n, Mats.Cyl(0.026f, 1.24f, 8), Wood[2], new Vector3(0, 1.30f, 0), new Vector3(90, 0, 0));
                Func<float, float, float> chest = (_, a) => Mathf.Lerp(1, 0.62f, Mathf.Abs(Mathf.Sin(a)));
                Mats.Part(n, Shapes.Tube([new(0, 0.70f, 0), new(0, 0.86f, 0), new(0, 1.12f, 0), new(0, 1.34f, 0), new(0, 1.44f, 0)], [0.21f, 0.20f, 0.18f, 0.17f, 0.06f], 18, 4, chest), RugRed);
                for (int k = 0; k < 5; k++) Mats.Part(n, Mats.Cyl(0.207f - k * 0.0085f, 0.045f, 20, 0.204f - k * 0.0085f), RugSand, new Vector3(0, 0.84f + k * 0.105f, 0)).Scale = new Vector3(0.66f, 1, 1);
                foreach (float z in new[] { -1f, 1f })
                {
                    Mats.Part(n, Shapes.Tube([new(0, 1.35f, z * 0.10f), new(0, 1.31f, z * 0.34f), new(0, 1.24f, z * 0.52f)], [0.085f, 0.078f, 0.092f], 12, 4), RugRed);
                    Mats.Part(n, Mats.Cyl(0.085f, 0.16f, 9, 0.035f), Straw, new Vector3(0, 1.21f, z * 0.58f), new Vector3(z * -62, 0, 0));
                }
                for (int k = 0; k < 7; k++) Scaled(n, Leaf, DryPalm, 0.52f, new Vector3(Mathf.Cos(k * 0.898f) * 0.12f, 0.62f, Mathf.Sin(k * 0.898f) * 0.14f), new Vector3(0, -Mathf.RadToDeg(k * 0.898f), -72));
                Mats.Part(n, new TorusMesh { InnerRadius = 0.10f, OuterRadius = 0.215f, Rings = 20, RingSegments = 6 }, Mats.Rope, new Vector3(0, 0.74f, 0)).Scale = new Vector3(0.68f, 0.5f, 1);
                // A sack for a head, two buttons, a stitched smile. It looks where it was put down from.
                Scaled(n, Bulb, Sack, new Vector3(0.135f, 0.155f, 0.135f), new Vector3(0, 1.56f, 0));
                foreach (float z in new[] { -0.05f, 0.05f }) Mats.Part(n, Mats.Cyl(0.020f, 0.012f, 12), Mats.Iron, new Vector3(-0.128f, 1.585f, z), new Vector3(0, 0, 90));
                for (int k = 0; k < 5; k++) Mats.Part(n, Mats.Box(0.008f, 0.030f, 0.006f), Mats.Iron, new Vector3(-0.128f, 1.505f + Mathf.Abs(k - 2) * 0.007f, k * 0.022f - 0.044f), new Vector3(k * 14 - 28, 0, 0));
                Mats.Part(n, Mats.Cyl(0.27f, 0.018f, 24, 0.25f), Straw, new Vector3(0.01f, 1.665f, 0), new Vector3(0, 0, -7));
                Mats.Part(n, Mats.Cyl(0.145f, 0.13f, 20, 0.105f), Straw, new Vector3(0.018f, 1.73f, 0), new Vector3(0, 0, -7));
                Mats.Part(n, Mats.Cyl(0.147f, 0.034f, 20, 0.140f), RugRed, new Vector3(0.014f, 1.69f, 0), new Vector3(0, 0, -7));
                break;
            case Sim.Station.Planter:
                foreach (float z in new[] { -0.29f, 0.29f }) for (int k = 0; k < 2; k++) Mats.Part(n, Mats.Box(0.86f, 0.14f, 0.04f), Wood[k], new Vector3(0, 0.08f + k * 0.145f, z));
                foreach (float x in new[] { -0.41f, 0.41f }) for (int k = 0; k < 2; k++) Mats.Part(n, Mats.Box(0.04f, 0.14f, 0.54f), Wood[2 - k], new Vector3(x, 0.08f + k * 0.145f, 0));
                Mats.Part(n, Mats.Box(0.78f, 0.22f, 0.54f), Soil, new Vector3(0, 0.13f, 0));
                Child(Child(n, "Content"), "0").Position = new Vector3(0, 0.12f, 0);
                break;
            case Sim.Station.Plot:
                foreach (float x in new[] { -0.31f, 0.31f }) for (int k = 0; k < 2; k++) Mats.Part(n, Mats.Box(0.04f, 0.16f, 1.44f), Wood[k], new Vector3(x, 0.09f + k * 0.165f, 0));
                foreach (float z in new[] { -0.70f, 0.70f }) for (int k = 0; k < 2; k++) Mats.Part(n, Mats.Box(0.58f, 0.16f, 0.04f), Wood[2 - k], new Vector3(0, 0.09f + k * 0.165f, z));
                foreach (float x in new[] { -0.31f, 0.31f }) foreach (float z in new[] { -0.70f, 0.70f }) Mats.Part(n, Mats.Cyl(0.035f, 0.40f, 8), Wood[1], new Vector3(x, 0.20f, z));
                Mats.Part(n, Mats.Box(0.58f, 0.27f, 1.36f), Soil, new Vector3(0, 0.155f, 0));
                var furrows = Child(n, "Content");
                foreach (int k in new[] { 0, 1, 2 }) { Child(furrows, $"{k}").Position = new Vector3(0, 0.16f, k * 0.45f - 0.45f); Scaled(n, Heap, Soil, new Vector3(0.24f, 0.10f, 0.20f), new Vector3(0, 0.28f, k * 0.45f - 0.45f)); }
                break;
            case Sim.Station.Pasture:
                // Low enough for a hen.
                foreach (float x in new[] { -0.38f, 0.38f }) Mats.Part(n, Mats.Box(0.045f, 0.20f, 1.30f), Wood[0], new Vector3(x, 0.11f, 0));
                foreach (float z in new[] { -0.64f, 0.64f }) Mats.Part(n, Mats.Box(0.72f, 0.20f, 0.045f), Wood[2], new Vector3(0, 0.11f, z));
                foreach (float x in new[] { -0.38f, 0.38f }) foreach (float z in new[] { -0.64f, 0.64f }) Mats.Part(n, Mats.Cyl(0.034f, 0.27f, 8), Wood[1], new Vector3(x, 0.135f, z));
                Mats.Part(n, Mats.Box(0.72f, 0.15f, 1.24f), Soil, new Vector3(0, 0.085f, 0));
                var meadow = Child(n, "Content");
                foreach (int k in new[] { 0, 1, 2 }) { Child(meadow, $"{k}").Position = new Vector3(0, 0.155f, k * 0.41f - 0.41f); Scaled(n, Heap, Soil, new Vector3(0.32f, 0.05f, 0.20f), new Vector3(0, 0.155f, k * 0.41f - 0.41f)); }
                break;
            case Sim.Station.Hammock:
                foreach (float end in new[] { -1f, 1f })
                {
                    Mats.Part(n, Mats.Cyl(0.045f, 1.35f, 10), Wood[1], new Vector3(end * 0.88f, 0.62f, 0), new Vector3(0, 0, end * -9));
                    Mats.Part(n, Mats.Cyl(0.035f, 0.8f, 8), Wood[2], new Vector3(end * 0.72f, 0.05f, 0), new Vector3(90, 0, 0));
                    foreach (float z in new[] { -0.22f, 0, 0.22f }) Mats.Part(n, Shapes.Tube([new(end * 0.94f, 1.12f, 0), new(end * 0.66f, 0.80f, z)], [0.008f, 0.008f], 5, 1), Mats.Rope);
                }
                var cloth = new SurfaceTool();
                cloth.Begin(Mesh.PrimitiveType.Triangles);
                Vector3 Bed(int i, int j) { float x = i / 12f * 2 - 1, z = j / 6f * 2 - 1; return new Vector3(x * 0.66f, 0.80f - 0.34f * (1 - x * x) + z * z * 0.13f, z * (0.24f + 0.10f * (1 - x * x))); }
                for (int i = 0; i < 12; i++) for (int j = 0; j < 6; j++) foreach (var v in new[] { Bed(i, j), Bed(i + 1, j), Bed(i, j + 1), Bed(i, j + 1), Bed(i + 1, j), Bed(i + 1, j + 1) }) cloth.AddVertex(v);
                cloth.Index();
                cloth.GenerateNormals();
                Mats.Part(n, cloth.Commit(), Hammock);
                break;
            // Furniture faces -X: whoever put it down.
            case Sim.Station.Table: Models.Stand(n, "WoodenTable_01", 1.30f); break;
            case Sim.Station.Chair: Models.Stand(n, "painted_wooden_chair_01", 0.95f, turn: -90); break;
            case Sim.Station.Bench: Models.Stand(n, "painted_wooden_bench", 1.35f, turn: -90); break;
            case Sim.Station.Rocker: Models.Stand(n, "Rockingchair_01", 1.10f, turn: -90); break;
            case Sim.Station.Shelf: Models.Stand(n, "Shelf_01", 1.40f, new Vector3(0.45f, 0, 0), -90); break;
            case Sim.Station.Cupboard: Models.Stand(n, "painted_wooden_cabinet_02", 1.45f, new Vector3(0.35f, 0, 0), -90); break;
            case Sim.Station.Bed: Models.Stand(n, "vintage_day_bed", 1.95f, turn: -90); break;
            case Sim.Station.PottedPlant: Models.Stand(n, "potted_plant_04", 0.95f); break;
            case Sim.Station.Vase: Models.Stand(n, "ceramic_vase_01", 0.55f); break;
            case Sim.Station.Clock: Models.Stand(n, "vintage_grandfather_clock_01", 1.95f, new Vector3(0.45f, 0, 0), -90); break;
            case Sim.Station.Rug:
                Mats.Part(n, Mats.Box(1.36f, 0.016f, 1.02f), RugRed, new Vector3(0, 0.010f, 0));
                foreach (float z in new[] { -0.42f, -0.30f, 0.30f, 0.42f }) Mats.Part(n, Mats.Box(1.36f, 0.018f, 0.05f), RugSand, new Vector3(0, 0.0105f, z));
                Mats.Part(n, Mats.Box(0.34f, 0.018f, 0.34f), RugSand, new Vector3(0, 0.0105f, 0), new Vector3(0, 45, 0));
                foreach (float x in new[] { -1f, 1f }) for (int k = 0; k < 11; k++) Mats.Part(n, Mats.Cyl(0.007f, 0.09f, 5), Mats.Rope, new Vector3(x * 0.72f, 0.010f, (k - 5) * 0.098f), new Vector3(0, 0, 90));
                break;
            case Sim.Station.Flag:
                Mats.Part(n, Mats.Cyl(0.035f, 3.0f, 10, 0.02f), Wood[1], new Vector3(0, 1.5f, 0));
                Mats.Part(n, Mats.Box(0.26f, 0.06f, 0.26f), Wood[2], new Vector3(0, 0.03f, 0));
                Mats.Part(Child(n, "Flag"), new PlaneMesh { Size = new Vector2(1.05f, 0.66f), SubdivideWidth = 18, SubdivideDepth = 4, Orientation = PlaneMesh.OrientationEnum.Z }, Ribbon, new Vector3(0.54f, 2.62f, 0));
                break;
            case Sim.Station.Trophy:
                // The jaw on a shield of planks, on a post: for visitors, if there ever are any.
                Mats.Part(n, Mats.Box(0.09f, 1.50f, 0.09f), Wood[1], new Vector3(0.12f, 0.75f, 0));
                foreach (int turn in new[] { 0, 90 }) Mats.Part(n, Mats.Box(0.62f, 0.07f, 0.11f), Wood[2], new Vector3(0.12f, 0.035f + turn * 0.0003f, 0), new Vector3(0, turn, 0));
                foreach (int k in new[] { -1, 0, 1 }) Mats.Part(n, Mats.Box(0.035f, 0.80f - Mathf.Abs(k) * 0.12f, 0.27f), Wood[k + 1], new Vector3(0.06f, 1.16f, k * 0.28f));
                foreach (float y in new[] { 0.94f, 1.38f }) Mats.Part(n, Mats.Box(0.03f, 0.05f, 0.74f), Wood[1], new Vector3(0.035f, y, 0));
                Scaled(n, JawMesh, Ivory, 1.12f, new Vector3(-0.02f, 1.17f, 0), new Vector3(0, -90, 0));
                Mats.Part(n, Mats.Box(0.012f, 0.055f, 0.24f), Mats.Brass, new Vector3(0.035f, 0.80f, 0));
                break;
            case Sim.Station.OilLamp:
                Models.Stand(n, "wooden_crate_02", 0.50f);
                Models.Stand(n, "vintage_oil_lamp", 0.46f, new Vector3(0, 0.195f, 0));
                n.AddChild(new OmniLight3D { Name = "Light", Position = new Vector3(0, 0.75f, 0), LightColor = new Color(1, 0.72f, 0.40f), OmniRange = 6, LightEnergy = 0 });
                break;
            case Sim.Station.Lantern:
                Mats.Part(n, Mats.Cyl(0.04f, 1.5f, 10), Wood[1], new Vector3(-0.1f, 0.75f, 0));
                Mats.Part(n, Mats.Cyl(0.018f, 0.32f, 6), Mats.Iron, new Vector3(0.03f, 1.46f, 0), new Vector3(0, 0, 90));
                Models.Add(n, "wooden_lantern_01", 0.34f, new Vector3(0.15f, 1.28f, 0));
                n.AddChild(new OmniLight3D { Name = "Light", Position = new Vector3(0.15f, 1.28f, 0), LightColor = new Color(1, 0.66f, 0.33f), OmniRange = 7, LightEnergy = 0 });
                break;
        }
        // Drawn around the middle of its foot.
        if (Fixture.Lean(s) is var lean and not 0) foreach (var part in n.GetChildren().OfType<Node3D>()) part.Position -= new Vector3(lean, 0, 0);
        return n;
    }

    /// <summary>Turns a model into a see-through preview.</summary>
    public static Node3D Ghost(Node3D model, Material mat)
    {
        foreach (var m in model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) { m.MaterialOverride = mat; m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
        foreach (var l in model.FindChildren("*", "OmniLight3D", true, false).Cast<OmniLight3D>()) l.Visible = false;
        return model;
    }
}

/// <summary>What can be gathered on the sea floor around the camera.</summary>
public partial class ReefView : Node3D
{
    const int Around = 4;
    readonly Dictionary<long, Node3D> _nodes = [];
    (int, int, int) _seen = (int.MinValue, 0, 0);

    public void Sync(Reef reef, Vector3 cam)
    {
        var (cx, cz) = Reef.CellOf(cam.X, cam.Z);
        if (_seen == (cx, cz, reef.Version)) return;
        _seen = (cx, cz, reef.Version);
        var alive = new HashSet<long>();
        for (int x = cx - Around; x <= cx + Around; x++)
            for (int z = cz - Around; z <= cz + Around; z++)
                foreach (var r in reef.InCell(x, z))
                {
                    alive.Add(r.Id);
                    if (_nodes.ContainsKey(r.Id)) continue;
                    var n = _nodes[r.Id] = Props.Item(r.Item);
                    foreach (var m in n.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    n.Transform = new Transform3D(new Basis(Vector3.Up, r.Turn).Scaled(Vector3.One * 1.35f), r.Position.G());
                    AddChild(n);
                }
        foreach (long id in _nodes.Keys.Where(k => !alive.Contains(k)).ToList()) { _nodes[id].QueueFree(); _nodes.Remove(id); }
    }
}
