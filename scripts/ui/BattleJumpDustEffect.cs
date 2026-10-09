using System;
using Godot;

// Small ground contact accent for a physical jump. It owns no gameplay timing or facts.
internal partial class BattleJumpDustEffect : Node2D
{
    private float _width;
    private float _progress;
    private bool _landing;

    internal void Configure(float width, bool landing)
    {
        _width = Math.Max(1, width);
        _landing = landing;
        QueueRedraw();
    }

    internal void Seek(float progress)
    {
        _progress = Mathf.Clamp(progress, 0, 1);
        Visible = _progress < 1;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_width <= 0 || _progress >= 1) return;
        float appear = Mathf.Clamp(_progress / .16f, 0, 1);
        float fade = 1 - Mathf.SmoothStep(.38f, 1, _progress);
        float alpha = appear * fade * (_landing ? .34f : .24f);
        float spread = _width * ((_landing ? .12f : .08f) + _progress * (_landing ? .42f : .32f));
        float rise = _width * _progress * (_landing ? .13f : .09f);
        Color earth = new Color(.42f, .34f, .25f, alpha);
        for (int i = 0; i < 5; i++)
        {
            float lane = (i - 2) / 2f;
            float radius = _width * (.018f + .009f * ((i * 7) % 3)) * (1 - _progress * .35f);
            Vector2 point = new Vector2(lane * spread, -rise * (1 - Math.Abs(lane) * .28f));
            DrawCircle(point, Math.Max(1, radius), earth);
        }
        DrawArc(Vector2.Zero, Math.Max(1, spread * .72f), Mathf.Pi * 1.08f, Mathf.Pi * 1.92f,
            18, earth with { A = alpha * .72f }, Math.Max(1, _width * .012f), true);
    }
}
