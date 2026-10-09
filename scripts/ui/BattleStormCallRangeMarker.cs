using Godot;

// Draw-only tile cue. The presentation player owns placement and node lifetime.
internal partial class BattleStormCallRangeMarker : Node2D
{
    private readonly Vector2[] _corners = new Vector2[4];
    private float _gather, _fade;
    private bool _contact;
    private float _stroke = 1;

    internal void Configure(Vector2 tileSize)
    {
        Vector2 half = tileSize * .47f;
        _corners[0] = new Vector2(-half.X, 0);
        _corners[1] = new Vector2(0, -half.Y);
        _corners[2] = new Vector2(half.X, 0);
        _corners[3] = new Vector2(0, half.Y);
        _stroke = Mathf.Max(1, Mathf.Min(tileSize.X, tileSize.Y) * .014f);
        QueueRedraw();
    }

    internal void Seek(float gather, bool contact, float fade)
    {
        _gather = Mathf.Clamp(gather, 0, 1);
        _contact = contact;
        _fade = Mathf.Clamp(fade, 0, 1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float presence = 1 - _fade;
        if (presence <= .001f) return;
        float alpha = presence * (.10f + _gather * .11f + (_contact ? .12f : 0));
        for (int corner = 0; corner < _corners.Length; corner++)
        {
            Vector2 tip = _corners[corner];
            Vector2 previous = _corners[(corner + 3) % _corners.Length];
            Vector2 next = _corners[(corner + 1) % _corners.Length];
            DrawLine(tip.Lerp(previous, .16f), tip.Lerp(previous, .42f),
                new Color(.38f, .72f, 1.05f, alpha), _stroke, true);
            DrawLine(tip.Lerp(next, .16f), tip.Lerp(next, .42f),
                new Color(.38f, .72f, 1.05f, alpha), _stroke, true);
        }
    }
}
