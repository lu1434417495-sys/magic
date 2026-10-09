using System;
using Godot;

// A quiet shoulder-level status mark, driven only by detached frightened state.
internal partial class BattleFearWispsVisual : Node2D
{
    private Vector2 _center;
    private float _width;
    internal void Configure(Vector2 center, float width) { _center = center; _width = width; QueueRedraw(); }
    public override void _Draw()
    {
        for (int side = -1; side <= 1; side += 2)
        {
            var points = new Vector2[17];
            for (int i = 0; i < points.Length; i++)
            {
                float p = i / 16f;
                points[i] = _center + new Vector2(side * (.15f + MathF.Sin(p * 5) * .035f), -.03f - p * .17f) * _width;
            }
            DrawPolyline(points, new Color(.29f, .13f, .48f, .32f), Math.Max(2, _width * .035f), true);
            DrawPolyline(points, new Color(.63f, .84f, .92f, .6f), Math.Max(1, _width * .007f), true);
        }
    }
}
