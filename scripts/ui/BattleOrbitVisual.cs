using System;
using Godot;

// Owned by the token. Rear and front halves pass behind/in front of the body;
// both stay below the health bar and follow movement without world-state access.
internal partial class BattleOrbitVisual : Node2D
{
    private BattleOrbitVisualSnapshot _snapshot;
    private BattleOrbitLayer _rear, _front;
    private Vector2 _center;
    private float _width, _time, _presence = 1, _formation = 1;
    private int _visibleCount;
    private Color _color;
    internal int Count => _snapshot?.Count ?? 0;
    internal float Phase => _time;

    internal void Configure(BattleOrbitVisualSnapshot snapshot, Vector2 center, float width,
        BattleSpellVisualProfile profile, bool manualClock)
    {
        SetProcess(!manualClock);
        _center = center; _width = width;
        if (snapshot != null)
        {
            _snapshot = snapshot; _visibleCount = snapshot.Count; _presence = 1;
            _color = profile.EffectTint;
            _width *= profile.EffectScale;
        }
        else _snapshot = null;
        if (_rear == null)
        {
            _rear = new() { Name = "OrbitRear", ZIndex = -1, OwnerVisual = this, Front = false };
            _front = new() { Name = "OrbitFront", ZIndex = 1, OwnerVisual = this, Front = true };
            AddChild(_rear); AddChild(_front);
        }
        Redraw();
    }

    internal void SetFormation(float progress) { _formation = Mathf.Clamp(progress, 0, 1); Redraw(); }
    internal Vector2 LaunchPoint => GetParent<Node2D>().Position + OrbPoint(0, Math.Max(1, _visibleCount));
    public override void _Process(double delta) => Advance(delta);
    internal void Advance(double delta)
    {
        _time += (float)Math.Clamp(delta, 0, 0.05) * 1.2f;
        if (_snapshot == null)
        {
            _presence = Math.Max(0, _presence - (float)delta / 0.22f);
            if (_presence <= 0) { QueueFree(); return; }
        }
        Redraw();
    }

    private void Redraw() { _rear?.QueueRedraw(); _front?.QueueRedraw(); }
    private Vector2 OrbPoint(int index, int count)
    {
        float angle = _time + index * MathF.Tau / count;
        float radius = _width * (0.18f + 0.19f * _formation);
        return _center + new Vector2(MathF.Cos(angle) * radius,
            MathF.Sin(angle) * radius * 0.40f + MathF.Sin(angle * 2 + _time) * _width * 0.018f);
    }

    internal void DrawLayer(Node2D layer, bool front)
    {
        float alpha = _presence * (0.2f + _formation * 0.8f);
        for (int i = 0; i < _visibleCount; i++)
        {
            float angle = _time + i * MathF.Tau / Math.Max(1, _visibleCount);
            if ((MathF.Sin(angle) >= 0) != front) continue;
            Vector2 point = OrbPoint(i, _visibleCount);
            var trail = new Vector2[13];
            float radius = _width * (0.18f + 0.19f * _formation);
            for (int j = 0; j < trail.Length; j++)
            {
                float a = angle - 0.55f + 0.55f * j / (trail.Length - 1);
                trail[j] = _center + new Vector2(MathF.Cos(a) * radius,
                    MathF.Sin(a) * radius * 0.40f + MathF.Sin(a * 2 + _time) * _width * 0.018f);
            }
            layer.DrawPolyline(trail, _color with { A = alpha * 0.35f }, Math.Max(1, _width * 0.009f), true);
            float size = _width * 0.033f * (0.6f + 0.4f * _formation);
            layer.DrawCircle(point, size * 2.4f, _color with { A = alpha * 0.1f });
            layer.DrawCircle(point, size * 1.45f, _color with { A = alpha * 0.27f });
            layer.DrawCircle(point, size, _color with { A = alpha * 0.95f });
            layer.DrawCircle(point, size * 0.52f, _color.Lerp(Colors.White, 0.85f) with { A = alpha });
            layer.DrawArc(point, size * 1.32f, angle, angle + MathF.PI * 1.5f, 16,
                _color.Lerp(Colors.White, 0.35f) with { A = alpha * 0.65f }, Math.Max(1, _width * 0.006f), true);
        }
    }

}

internal partial class BattleOrbitLayer : Node2D
{
    internal BattleOrbitVisual OwnerVisual;
    internal bool Front;
    public override void _Draw() => OwnerVisual?.DrawLayer(this, Front);
}
