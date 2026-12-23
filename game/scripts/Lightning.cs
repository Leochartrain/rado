using System;
using System.Collections.Generic;
using Godot;

namespace Rado.Client;

/// <summary>Strikes far away during a storm: a bolt, a light over the sea, then thunder after the time sound takes to come. Decor only.</summary>
public partial class Lightning : Node3D
{
    readonly MeshInstance3D _bolt = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, ExtraCullMargin = 2000 };
    readonly DirectionalLight3D _light = new() { LightColor = new Color(0.72f, 0.82f, 1f), LightEnergy = 0, Visible = false, SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly };
    readonly StandardMaterial3D _white = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = true,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, VertexColorUseAsAlbedo = true,
    };
    readonly List<(float left, float far)> _thunder = [];
    float _next = 5, _age = 9;

    /// <summary>0 to 1: how much the sky lights up now.</summary>
    public float Flash { get; private set; }
    /// <summary>Captures: the light stays at its brightest.</summary>
    public bool Hold { get; set; }

    public override void _Ready() { AddChild(_bolt); AddChild(_light); }

    /// <summary>storm: 0 to 1. flashes: the player accepts them. Without, only the thunder is left.</summary>
    public void Step(float dt, float storm, bool flashes, Vector3 cam, Sounds sounds)
    {
        for (int i = _thunder.Count - 1; i >= 0; i--)
        {
            var (left, far) = _thunder[i];
            if ((left -= dt) > 0) { _thunder[i] = (left, far); continue; }
            _thunder.RemoveAt(i);
            sounds.Play("thunder", Mathf.Lerp(-3, -15, Mathf.Clamp(far / 1600, 0, 1)));
        }
        _age += dt;
        if (!Hold && storm > 0.6f && (_next -= dt) <= 0) { _next = 6 + GD.Randf() * 16; Strike(cam); }
        // One bright rise and a weaker echo: never a strobe.
        float f = _age < 0.05f ? _age / 0.05f : Mathf.Exp(-(_age - 0.05f) * 7);
        if (_age > 0.24f) f = Mathf.Max(f, 0.5f * Mathf.Exp(-(_age - 0.24f) * 6));
        Flash = flashes && _age < 1.4f ? f : 0;
        if (Hold) Flash = 1;
        _light.Visible = _bolt.Visible = Flash > 0.01f;
        _light.LightEnergy = Flash * 1.5f;
        _white.AlbedoColor = new Color(0.80f, 0.88f, 1f, Mathf.Clamp(Flash * 1.4f, 0, 1));
    }

    public void Strike(Vector3 cam, float? toward = null)
    {
        float a = toward ?? GD.Randf() * Mathf.Tau, far = 380 + GD.Randf() * 800;
        var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        _age = 0;
        _thunder.Add((far / 340, far));
        _light.LookAtFromPosition(Vector3.Zero, (-side + Vector3.Down * 0.9f).Normalized());
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var across = side.Cross(Vector3.Up);
        var from = new Vector3(cam.X, 0, cam.Z) + side * far + Vector3.Up * far * 0.62f;
        void Branch(Vector3 p, float wide, float drop, float drift, int depth)
        {
            int n = Math.Max(3, (int)(drop / (far * 0.022f)));
            for (int i = 0; i < n && p.Y > 0; i++)
            {
                float k = 1 - (float)i / n * (depth == 0 ? 0.35f : 0.9f), w = wide * k;
                var q = p + across * ((GD.Randf() - 0.5f) * 0.036f + drift * 0.002f) * far + Vector3.Down * (drop / n) * (0.7f + GD.Randf() * 0.6f);
                if (depth == 0 && i == n - 1) q.Y = -1;
                float born = depth == 0 ? Mathf.Min(1, (i + 0.3f) / 6) : 1; // comes out of the clouds
                st.SetColor(Colors.White with { A = (depth == 0 ? 1 : 0.55f * k) * born });
                void Ribbon(float half) { foreach (var v in new[] { p - across * half, p + across * half, q - across * half, q - across * half, p + across * half, q + across * half }) st.AddVertex(v); }
                Ribbon(w);
                st.SetColor(new Color(0.55f, 0.65f, 1f, 0.10f * k * born));
                Ribbon(w * 4);
                Ribbon(w * 8);
                if (depth < 2 && i > 2 && GD.Randf() < 0.26f) Branch(q, w * 0.5f, drop * (0.18f + GD.Randf() * 0.22f), (GD.Randf() - 0.5f) * 16, depth + 1);
                p = q;
            }
        }
        Branch(from, far * 0.0026f, far * 0.62f, (GD.Randf() - 0.5f) * 5, 0);
        _bolt.Mesh = st.Commit();
        _bolt.MaterialOverride = _white;
    }
}
