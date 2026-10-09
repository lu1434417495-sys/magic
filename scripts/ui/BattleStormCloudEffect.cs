using Godot;

// The player owns the shader lease; this node owns no gameplay or native resources.
internal partial class BattleStormCloudEffect : Node2D
{
    private Vector2 _size;

    internal void Configure(Vector2 size) { _size = size; QueueRedraw(); }

    public override void _Draw()
    {
        // Polygon UVs allow a borrowed code shader without a placeholder texture.
        Vector2 half = _size * .5f;
        DrawPolygon(new[] { -half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y) },
            new[] { Colors.White }, new[] { Vector2.Zero, Vector2.Right, Vector2.One, Vector2.Down });
    }
}
