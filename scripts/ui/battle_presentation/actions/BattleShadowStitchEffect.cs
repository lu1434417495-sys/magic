using Godot;

// Short-lived needle threads. Persistent lock marking belongs to the unit decoration.
public partial class BattleShadowStitchEffect : Node2D
{
    private Vector2 _direction;
    private float _size;
    private float _progress;
    private bool _releasing;
    public void Configure(BattleFacing facing, float size, bool releasing = false)
    {
        Vector2I d = BattleFacingRules.Direction(facing);
        _direction = new Vector2(d.X - d.Y, (d.X + d.Y) * 0.5f).Normalized();
        _size = size * 0.42f;
        _releasing = releasing;
    }
    public void Seek(float progress) { _progress = Mathf.Clamp(progress, 0, 1); QueueRedraw(); }
    public override void _Draw()
    {
        float alpha = _releasing ? 1 - _progress : Mathf.Sin(_progress * Mathf.Pi);
        Vector2 normal = _direction.Orthogonal();
        for (int index = -2; index <= 2; index++)
        {
            Vector2 start = -_direction * _size * 0.34f + normal * index * _size * 0.08f;
            Vector2 end = _direction * _size * 0.26f + normal * index * _size * 0.025f;
            Vector2 tip = _releasing
                ? end + normal * index * _size * 0.075f * _progress + new Vector2(0, _size * 0.055f * _progress)
                : start.Lerp(end, Mathf.Min(_progress * 1.8f, 1));
            if (_releasing) start += normal * index * _size * 0.035f * _progress;
            DrawLine(start, tip, new Color(0.035f, 0.015f, 0.06f, alpha), 2.8f, true);
            DrawLine(start, tip, new Color(0.47f, 0.32f, 0.59f, alpha), 0.9f, true);
            DrawLine(tip + new Vector2(-2, -6), tip + new Vector2(1, 3), new Color(0.77f, 0.68f, 0.88f, alpha), 1.2f, true);
        }
    }
}
