using Godot;

internal enum BattleRepeatAttackEffectKind { Arc, Impact, Shield, Blocked }

/// <summary>Seekable, deterministic speed trails and contact marks; owns no gameplay state or resources.</summary>
public partial class BattleRepeatAttackEffect : Node2D
{
    private BattleRepeatAttackEffectKind _kind;
    private Vector2 _direction, _tangent;
    private float _size, _progress;
    private int _variant;
    private bool _critical, _auraMode;
    private Color _trail = BattleRepeatAttackVisualProfile.Trail;
    private Color _steel = BattleRepeatAttackVisualProfile.Steel;
    private Color _core = BattleRepeatAttackVisualProfile.Core;
    private Color _shield = BattleRepeatAttackVisualProfile.Shield;
    private readonly Vector2[] _ribbon = new Vector2[32];

    internal void Configure(BattleRepeatAttackEffectKind kind, float size, Vector2 direction,
        int stageIndex = 0, bool critical = false, Color? tint = null, float effectScale = 1)
    {
        _kind = kind;
        _size = Mathf.Max(1, size * Mathf.Max(0.1f, effectScale));
        _direction = direction.LengthSquared() > 0.001f ? direction.Normalized() : Vector2.Right;
        _variant = stageIndex % 3;
        Vector2 normal = new(-_direction.Y, _direction.X);
        _tangent = normal.Rotated(_variant == 0 ? -0.38f : _variant == 1 ? 0.38f : 0);
        if (_variant == 1) _tangent = -_tangent;
        _critical = critical;
        if (tint is Color aura)
        {
            _auraMode = true;
            _trail = aura.Lerp(new Color(0.58f, 0.28f, 0.035f), 0.42f);
            _steel = aura.Lerp(Colors.White, 0.28f);
            _core = aura.Lerp(Colors.White, 0.82f);
            _shield = aura.Lerp(new Color(0.72f, 0.88f, 1f), 0.52f);
        }
        QueueRedraw();
    }

    internal void Seek(float progress)
    {
        _progress = Mathf.Clamp(progress, 0, 1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_progress >= 1) return;
        if (_kind == BattleRepeatAttackEffectKind.Arc) DrawSweep();
        else if (_kind is BattleRepeatAttackEffectKind.Shield or BattleRepeatAttackEffectKind.Blocked) DrawShield();
        else DrawContact();
    }

    private void DrawSweep()
    {
        if (_progress <= 0) return;
        float head = Mathf.Lerp(-1.15f, 1.15f, Mathf.Min(1, _progress * 1.42f));
        float tail = Mathf.Max(-1.15f, head - 1.05f * (1 - _progress * 0.35f));
        float fade = Mathf.Min(1, _progress * 8) * Mathf.Pow(1 - _progress, 0.65f);
        if (_auraMode)
        {
            Ribbon(tail - 0.05f, head, 0.070f, Alpha(_trail, fade * 0.30f));
            Ribbon(tail, head, 0.048f, Alpha(_trail, fade * 0.72f));
            Ribbon(tail + 0.10f, head, 0.024f, Alpha(_steel, fade * 0.90f));
            Ribbon(tail + 0.27f, head, 0.008f, Alpha(_core, fade));
        }
        else
        {
            Ribbon(tail, head, 0.022f, Alpha(_trail, fade * 0.90f));
            Ribbon(tail + 0.10f, head, 0.010f, Alpha(_steel, fade * 0.78f));
            Ribbon(tail + 0.27f, head, 0.0035f, Alpha(_core, fade * 0.90f));
        }
    }

    private void Ribbon(float from, float to, float thickness, Color color)
    {
        if (to - from <= 0.0001f) return;
        const int count = 16;
        float reach = (_variant == 2 ? 0.24f : 0.30f) * (_auraMode ? 1.32f : 1);
        for (int i = 0; i <= count; i++)
        {
            float t = (float)i / count;
            float u = Mathf.Lerp(from, to, t);
            Vector2 center = (_tangent * u * reach + _direction * (0.08f - u * u * 0.095f)) * _size;
            // Each tapered tip is one vertex. Mirroring zero-width endpoints creates
            // duplicate vertices (and sin(pi) rounding can cross the two edges).
            if (i == 0 || i == count)
                _ribbon[i] = center;
            else
            {
                Vector2 width = _direction * (Mathf.Sin(t * Mathf.Pi) * thickness * _size);
                _ribbon[i] = center + width;
                _ribbon[_ribbon.Length - i] = center - width;
            }
        }
        DrawColoredPolygon(_ribbon, color);
    }

    private void DrawContact()
    {
        float p = _progress;
        float fade = Mathf.Pow(1 - p, 1.6f);
        float flash = Mathf.Max(0, 1 - p * 4);
        float emphasis = (_critical ? 1.22f : 1) * (_auraMode ? 1.38f : 1);
        DrawLine(-_tangent * _size * 0.075f * flash, _tangent * _size * 0.075f * flash,
            Alpha(_core, flash), Mathf.Max(1, _size * (_auraMode ? 0.021f : 0.014f) * emphasis), true);
        DrawCircle(Vector2.Zero, _size * (_auraMode ? 0.038f : 0.026f) * emphasis * flash,
            Alpha(_core, flash * 0.92f));
        int count = _critical ? 7 : 5;
        for (int i = 0; i < count; i++)
        {
            Vector2 ray = _direction.Rotated((i - (count - 1) * 0.5f) * 0.71f);
            if (i == 0) ray = -ray;
            float distance = _size * (0.018f + p * (0.12f + 0.018f * (i % 2)));
            Vector2 from = ray * distance;
            DrawLine(from, from + ray * _size * 0.045f * (1 - p),
                Alpha(i % 2 == 0 ? _core : _steel, fade),
                Mathf.Max(1, _size * (_auraMode ? 0.010f : 0.006f)), true);
        }
    }

    private void DrawShield()
    {
        float fade = Mathf.Pow(1 - _progress, 1.7f);
        Vector2 normal = new(-_direction.Y, _direction.X);
        for (int i = 0; i < 12; i++)
        {
            float a = (float)i / 6 - 1, b = (float)(i + 1) / 6 - 1;
            Vector2 from = (normal * a * 0.18f - _direction * (1 - a * a) * 0.05f) * _size;
            Vector2 to = (normal * b * 0.18f - _direction * (1 - b * b) * 0.05f) * _size;
            DrawLine(from, to, Alpha(_shield, fade), Mathf.Max(1, _size * 0.009f), true);
        }
        if (_kind == BattleRepeatAttackEffectKind.Blocked)
            DrawLine(-normal * _size * 0.035f, normal * _size * 0.035f,
                Alpha(_core, fade), Mathf.Max(1, _size * 0.012f), true);
    }

    private static Color Alpha(Color color, float alpha) => new(color.R, color.G, color.B, alpha);
}
