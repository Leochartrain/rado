using System.Collections.Generic;
using System.Linq;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>The islands within sight, each with its own view: they appear on the horizon and are forgotten behind it.</summary>
public partial class IslandsView : Node3D
{
    const float Seen = 860, Forgotten = 920;
    readonly Dictionary<long, IslandView> _views = [];
    Archipelago? _sea;
    Vector3 _was;

    public void Sync(World w, Vector3 cam, float time)
    {
        // Another game, or the camera was put elsewhere: nothing to spread over time.
        bool now = _sea != w.Sea || cam.DistanceTo(_was) > 60;
        if (_sea != w.Sea) { foreach (var v in _views.Values) v.QueueFree(); _views.Clear(); }
        (_sea, _was) = (w.Sea, cam);
        IslandView.Animate(w, time);
        var at = new System.Numerics.Vector2(cam.X, cam.Z);
        foreach (var l in w.Sea.Near(at, Seen)) if (!_views.ContainsKey(l.Id)) AddChild(_views[l.Id] = new IslandView(l));
        foreach (long id in _views.Keys.Where(id => System.Numerics.Vector2.Distance(w.Sea.Find(id)!.Centre, at) > Forgotten).ToList()) { _views[id].QueueFree(); _views.Remove(id); }
        // One island being built at a time.
        bool busy = false;
        foreach (var (id, v) in _views.OrderBy(p => System.Numerics.Vector2.DistanceSquared(w.Sea.Find(p.Key)!.Centre, at)))
            busy |= !v.Sync(w, cam, time, now, busy);
    }
}
