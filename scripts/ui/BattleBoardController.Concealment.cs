using Godot;

public sealed partial class BattleBoardController
{
    private BattlePresentationResources _concealmentSmoke;

    private void SyncConcealmentSmoke()
    {
        _concealmentSmoke?.Dispose();
        _concealmentSmoke = null;
        if (_snapshot == null || _unit_layer == null || _snapshot.SmokeCells.Count == 0) return;
        _concealmentSmoke = new(this);
        IBattlePresentationStage stage = this;
        Vector2 half = stage.PresentationTileSize * .49f;
        foreach (var coord in _snapshot.SmokeCells)
        {
            var cell = _snapshot.GetCell(coord);
            if (cell == null) continue;
            var position = stage.PresentationGroundPosition(coord, cell.Height);
            int fillDepth = GetGroundOverlayDrawDepth(coord);
            int outlineDepth = GetGroundOverlayDetailDrawDepth(coord);
            var corners = new[] { new Vector2(0, -half.Y), new Vector2(half.X, 0),
                new Vector2(0, half.Y), new Vector2(-half.X, 0) };
            _concealmentSmoke.Add(new Polygon2D
            {
                Name = $"ConcealmentSmoke_{coord.X}_{coord.Y}", Position = position,
                ZIndex = fillDepth, Polygon = corners,
                Color = new Color(.30f, .28f, .38f, .58f),
            });
            _concealmentSmoke.Add(new Line2D
            {
                Name = $"ConcealmentSmokeOutline_{coord.X}_{coord.Y}",
                Position = position, ZIndex = outlineDepth,
                Width = 1.5f, DefaultColor = new Color(.72f, .67f, .83f, .55f), Closed = true,
                Antialiased = true, Points = corners,
            });
        }
    }
}
