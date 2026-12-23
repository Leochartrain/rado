using Godot;

namespace Rado.Client;

/// <summary>
/// Keeps the game smooth: when the graphics card cannot hold the pace, the 3D picture gets coarser by steps, then finer again when there is room.
/// Steps are few and slow, as each one makes new buffers.
/// </summary>
public sealed class Pace
{
    const float Least = 0.6f, Step = 0.1f, Window = 0.5f;
    float _best = 1, _since;
    double _sum;
    int _count, _slow, _easy;
    public float Scale { get; private set; } = 1;

    /// <summary>What the player asks for: never finer than that.</summary>
    public void Start(Viewport view, float best)
    {
        RenderingServer.ViewportSetMeasureRenderTime(view.GetViewportRid(), true);
        (_best, _slow, _easy) = (best, 0, 0);
        Put(view, best);
    }

    void Put(Viewport view, float scale)
    {
        Scale = scale;
        view.Scaling3DMode = scale < 0.99f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        view.Scaling3DScale = scale;
    }

    public void Watch(Viewport view, float dt)
    {
        _sum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view.GetViewportRid());
        _count++;
        if ((_since += dt) < Window) return;
        float took = (float)(_sum / _count), budget = 1000f / Mathf.Clamp(DisplayServer.ScreenGetRefreshRate(), 50, 75);
        (_since, _sum, _count) = (0, 0, 0);
        _slow = took > budget * 0.93f ? _slow + 1 : 0;
        // The time the finer picture would take, with some room left.
        float finer = Scale + Step, then = took * finer * finer / (Scale * Scale);
        _easy = Scale < _best - 0.01f && then < budget * 0.78f ? _easy + 1 : 0;
        if (_slow >= 3 && Scale > Least + 0.01f) { Put(view, Mathf.Max(Least, Scale - Step)); _slow = 0; }
        else if (_easy >= 12) { Put(view, Mathf.Min(_best, finer)); _easy = 0; }
    }
}
