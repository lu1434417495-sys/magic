using System;
using Godot;

// Persistent ice is a projection of the board status list, including load/cleanse/death.
public partial class BattleFrostShellVisual : Node2D
{
    private Vector2 _foot;
    private float _width, _height;
    internal void Configure(Vector2 foot, Vector2 bodyCenter, float tileWidth)
    {
        _foot = foot; _width = tileWidth * .17f;
        _height = Math.Max(tileWidth * .35f, Math.Abs(foot.Y - bodyCenter.Y) * 1.5f);
        QueueRedraw();
    }
    public override void _Draw()
    {
        Vector2 top = _foot - new Vector2(0, _height);
        Vector2 left = _foot + new Vector2(-_width, -_height * .64f);
        Vector2 right = _foot + new Vector2(_width, -_height * .58f);
        Vector2 bottomLeft = _foot + new Vector2(-_width * .8f, 0);
        Vector2 bottomRight = _foot + new Vector2(_width * .85f, 0);
        Vector2 middle = _foot - new Vector2(_width * .1f, _height * .36f);
        DrawColoredPolygon(new[] { top, left, bottomLeft, middle }, new Color(.18f, .55f, .85f, .30f));
        DrawColoredPolygon(new[] { top, right, bottomRight, middle }, new Color(.58f, .86f, 1, .23f));
        DrawColoredPolygon(new[] { middle, bottomLeft, bottomRight }, new Color(.48f, .8f, 1, .37f));
        DrawPolyline(new[] { top, left, bottomLeft, bottomRight, right, top }, new Color(.67f, .94f, 1, .85f), 1.8f, true);
        foreach (var tip in new[] { top, left, right, bottomLeft, bottomRight }) DrawLine(middle, tip, new Color(.8f, 1, 1, .40f), 1, true);
        DrawLine(top + new Vector2(0, _height * .08f), middle, new Color(.91f, 1, 1, .8f), 1.2f, true);
    }
}
