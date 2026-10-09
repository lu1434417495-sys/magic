using System;
using Godot;

/// <summary>Single draw owner for every projected battle-facing marker.</summary>
[GlobalClass]
public partial class BattleDirectionMarker : Node2D
{
    private Vector2 _anchor, _east, _south;
    private Color _color = Colors.White;
    private bool _selected, _hovered, _drawPlate;
    private float _outward;

    public BattleFacing Facing { get; private set; }
    public bool FacingLocked { get; private set; }

    public static Vector2 Project(BattleFacing facing, Vector2 east, Vector2 south)
    {
        Vector2I world = BattleFacingRules.Direction(facing);
        return east * world.X + south * world.Y;
    }

    private static Vector2 ProjectSide(BattleFacing facing, Vector2 east, Vector2 south)
    {
        Vector2I world = BattleFacingRules.Direction(facing);
        return east * -world.Y + south * world.X;
    }

    internal void Configure(Vector2 anchor, BattleFacing facing, Vector2 east, Vector2 south,
        Color color, bool selected, bool hovered, bool locked, bool drawPlate, float outward)
    {
        _anchor = anchor;
        _east = east;
        _south = south;
        _color = color;
        Facing = facing;
        _selected = selected;
        _hovered = hovered;
        FacingLocked = locked;
        _drawPlate = drawPlate;
        _outward = outward;
        QueueRedraw();
    }

    internal void SetProjection(Vector2 anchor, Vector2 east, Vector2 south, float outward)
    {
        if (_anchor.IsEqualApprox(anchor) && _east.IsEqualApprox(east)
            && _south.IsEqualApprox(south) && Mathf.IsEqualApprox(_outward, outward)) return;
        _anchor = anchor;
        _east = east;
        _south = south;
        _outward = outward;
        QueueRedraw();
    }

    internal void SetFacing(BattleFacing facing)
    {
        if (Facing == facing) return;
        Facing = facing;
        QueueRedraw();
    }

    internal void SetFacingLocked(bool locked)
    {
        if (FacingLocked == locked) return;
        FacingLocked = locked;
        QueueRedraw();
    }

    internal void SetState(Color color, bool selected, bool hovered)
    {
        if (_color == color && _selected == selected && _hovered == hovered) return;
        _color = color;
        _selected = selected;
        _hovered = hovered;
        QueueRedraw();
    }

    internal void SetPlateVisible(bool visible)
    {
        if (_drawPlate == visible) return;
        _drawPlate = visible;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 forward = Project(Facing, _east, _south);
        Vector2 side = ProjectSide(Facing, _east, _south);
        if (forward.LengthSquared() < 1 || side.LengthSquared() < 1) return;
        Vector2 center = _anchor + forward * _outward;
        if (_drawPlate) DrawGroundPlate(center);
        if (FacingLocked) DrawFacingLock(center, forward, side);
        DrawChevron(center, forward, side);
    }

    private void DrawGroundPlate(Vector2 center)
    {
        Vector2[] diamond = { center - _east * .115f, center - _south * .115f,
            center + _east * .115f, center + _south * .115f };
        DrawColoredPolygon(diamond, new Color(.045f, .06f, .075f,
            _selected ? .83f : _hovered ? .72f : .57f));
        DrawPolyline(new[] { diamond[0], diamond[1], diamond[2], diamond[3], diamond[0] },
            new Color(_color, _selected ? .9f : _hovered ? .66f : .35f),
            _selected ? 2.1f : 1.4f, true);
    }

    private void DrawFacingLock(Vector2 center, Vector2 forward, Vector2 side)
    {
        Color thread = new(.47f, .32f, .59f, .95f);
        for (int i = -1; i <= 1; i++)
        {
            Vector2 start = _anchor - forward * .155f + side * (i * .077f);
            Vector2 end = center + side * (i * .028f);
            DrawLine(start, end, new Color(.055f, .025f, .075f, .95f), 3, true);
            DrawLine(start, end, thread, 1.1f, true);
            Vector2 slash = side * .017f + forward * .019f;
            DrawLine(start - slash, start + slash, thread, 1.3f, true);
        }
        DrawArc(center, 11, 0, Mathf.Tau, 20, thread, 1.2f, true);
    }

    private void DrawChevron(Vector2 center, Vector2 forward, Vector2 side)
    {
        Vector2 left = center - forward * .065f + side * .06f;
        Vector2 tip = center + forward * .105f;
        Vector2 right = center - forward * .065f - side * .06f;
        bool emphasized = _selected || _hovered;
        float weight = Math.Clamp(Math.Min(forward.Length(), side.Length()) * .014f, 1.8f, 4.2f);
        DrawPolyline(new[] { left, tip, right },
            new Color(.025f, .035f, .045f, emphasized ? .95f : .84f), weight + 3, true);
        DrawPolyline(new[] { left, tip, right }, _color,
            emphasized ? weight + .7f : weight, true);
        DrawLine(left.Lerp(tip, .24f), tip, new Color(1, 1, 1, emphasized ? .53f : .22f),
            Math.Max(1, weight * .34f), true);
    }
}
