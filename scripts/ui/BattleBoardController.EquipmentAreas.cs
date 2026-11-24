using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private BattlePresentationResources _equipmentAreaVisuals;

    private void SyncEquipmentAreaVisuals()
    {
        _equipmentAreaVisuals?.Dispose();
        _equipmentAreaVisuals = null;
        if (_snapshot == null || _unit_layer == null || _snapshot.EquipmentAreas.Count == 0) return;
        _equipmentAreaVisuals = new(this);
        IBattlePresentationStage stage = this;
        Vector2 half = stage.PresentationTileSize * .47f;
        var corners = new[] { new Vector2(0, -half.Y), new Vector2(half.X, 0),
            new Vector2(0, half.Y), new Vector2(-half.X, 0) };
        var seen = new HashSet<Vector2I>();
        foreach (var area in _snapshot.EquipmentAreas)
        foreach (var coord in area.Cells)
        {
            var cell = _snapshot.GetCell(coord);
            if (cell == null || !seen.Add(coord)) continue;
            var color = area.DamageTag == "poison" ? new Color(.44f, .83f, .24f) : new Color(.60f, .48f, .85f);
            var position = stage.PresentationGroundPosition(coord, cell.Height);
            int fillDepth = GetGroundOverlayDrawDepth(coord);
            int outlineDepth = GetGroundOverlayDetailDrawDepth(coord);
            _equipmentAreaVisuals.Add(new Polygon2D
            {
                Name = $"EquipmentArea_{coord.X}_{coord.Y}", Position = position,
                ZIndex = fillDepth, Polygon = corners,
                Color = new Color(color, .22f),
            });
            _equipmentAreaVisuals.Add(new Line2D
            {
                Name = $"EquipmentAreaOutline_{coord.X}_{coord.Y}",
                Position = position, ZIndex = outlineDepth,
                Width = 2, DefaultColor = new Color(color, .8f), Closed = true,
                Antialiased = true, Points = corners,
            });
        }
    }
}
