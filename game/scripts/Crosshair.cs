using Godot;

namespace Rado.Client;

/// <summary>A dot in the middle of the screen, and a ring that fills while the arm is drawn back.</summary>
public partial class Crosshair : Control
{
    static readonly Color Ivory = new(0.96f, 0.93f, 0.85f), Shade = new(0, 0.05f, 0.07f, 0.45f), Saffron = new(0.96f, 0.66f, 0.18f);
    float _charge;
    bool _sure;

    /// <summary>charge: 0..1, 0 hides the ring. sure: the throw will reach what is under the dot.</summary>
    public void Show(float charge, bool sure)
    {
        if (charge == _charge && sure == _sure) return;
        (_charge, _sure) = (charge, sure);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var c = Size / 2;
        DrawCircle(c, 4, Shade, antialiased: true);
        DrawCircle(c, 2.6f, _sure ? Saffron : Ivory with { A = 0.9f }, antialiased: true);
        if (_charge <= 0) return;
        const float r = 21, top = -Mathf.Pi / 2;
        DrawArc(c, r, 0, Mathf.Tau, 48, Shade, 6, true);
        DrawArc(c, r, top, top + Mathf.Tau * _charge, 48, _sure || _charge >= 1 ? Saffron : Ivory, 4, true);
    }
}
