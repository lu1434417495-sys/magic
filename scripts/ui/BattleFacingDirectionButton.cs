using System;
using Godot;

// Retains a normal Button hit rectangle while drawing a projected, text-free choice.
internal partial class BattleFacingDirectionButton : Button
{
    private Vector2 _east, _south;
    private bool _selected, _hovered;
    private BattleDirectionMarker _marker;

    internal BattleFacing Facing { get; init; }
    internal bool Hovered => _hovered;

    public override void _Ready()
    {
        var empty = new StyleBoxEmpty();
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
            AddThemeStyleboxOverride(state, empty);
        _marker = new BattleDirectionMarker { Name = BattleUnitTokenParts.DirectionMarkerName, ZIndex = 1 };
        AddChild(_marker);
        Resized += UpdateMarker;
        UpdateMarker();
    }

    internal static Vector2 SizeForBasis(Vector2 east, Vector2 south)
    {
        float x = Math.Max(Math.Abs(east.X), Math.Abs(south.X));
        float y = Math.Max(Math.Abs(east.Y), Math.Abs(south.Y));
        return new Vector2(Math.Clamp(x * .22f + 14, 44, 140),
            Math.Clamp(y * .34f + 14, 36, 104));
    }

    internal void SetProjection(Vector2 east, Vector2 south)
    {
        if (_east.IsEqualApprox(east) && _south.IsEqualApprox(south)) return;
        _east = east;
        _south = south;
        UpdateMarker();
    }

    internal void SetState(bool selected, bool hovered)
    {
        if (_selected == selected && _hovered == hovered) return;
        _selected = selected;
        _hovered = hovered;
        UpdateMarker();
    }

    private void UpdateMarker()
    {
        if (_marker == null || _east.LengthSquared() < 1 || _south.LengthSquared() < 1) return;
        float shortest = Math.Min(_east.Length(), _south.Length());
        float visualScale = Math.Clamp(95 / shortest, 1, 2.5f);
        Vector2 displayEast = _east * visualScale;
        Vector2 displaySouth = _south * visualScale;
        Color color = _selected ? new Color(1, .83f, .43f)
            : _hovered ? new Color(.9f, .94f, .96f)
            : new Color(.61f, .68f, .74f);
        _marker.Configure(Size * .5f, Facing, displayEast, displaySouth,
            color, _selected, _hovered, locked: false, drawPlate: true, outward: 0);
    }
}
