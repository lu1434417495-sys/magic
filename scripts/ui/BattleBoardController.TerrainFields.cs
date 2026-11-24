using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private BattleTerrainFieldPresentationController _terrainFieldPresentation;
    private BattlePresentationResources _terrainRayPreview;
    internal int PersistentTerrainFieldCount => _terrainFieldPresentation?.ActiveCount ?? 0;
    internal int PersistentTerrainCellCount => _terrainFieldPresentation?.ActiveCellCount ?? 0;

    void IBattlePresentationStage.PresentTerrainFields(IReadOnlyList<BattleTerrainFieldVisualSnapshot> fields) =>
        PresentTerrainFields(fields);

    internal void PresentTerrainFields(IReadOnlyList<BattleTerrainFieldVisualSnapshot> fields)
    {
        if (_unit_layer == null) return;
        _terrainFieldPresentation ??= new(this, AnimationProfiles ?? BattleAnimationProfiles.Production, PlaybackOptions);
        _terrainFieldPresentation.Sync(fields);
    }

    private void SyncTerrainFieldVisuals()
    {
        PresentTerrainFields(_snapshot?.TerrainFields);
        SyncConcealmentSmoke();
        SyncEquipmentAreaVisuals();
    }

    internal bool AdvanceTerrainFieldVisuals(double delta) =>
        _terrainFieldPresentation?.Advance(delta) == true;

    internal void ShowTerrainAttackRayPreview(BattleTerrainAttackDisadvantageContribution contribution)
    {
        _terrainRayPreview?.Dispose();
        _terrainRayPreview = null;
        if (contribution == null || _unit_layer == null || _snapshot == null) return;
        _terrainRayPreview = new(this);
        IBattlePresentationStage stage = this;
        Vector2 half = stage.PresentationTileSize * .43f;
        // These are the exact intercepted cells reported by the attack policy.
        // The board only projects their heights; it does not trace another ray.
        foreach (Vector2I coord in contribution.AffectedRayCells)
        {
            BattleBoardCellSnapshot cell = _snapshot.GetCell(coord);
            if (cell == null) continue;
            _terrainRayPreview.Add(new Line2D
            {
                Name = $"SandInterferencePreview_{coord.X}_{coord.Y}", Position = stage.PresentationGroundPosition(coord, cell.Height),
                ZIndex = GetGroundHighlightDrawDepth(coord), Width = 2,
                DefaultColor = new Color(.95f, .69f, .29f, .9f), Antialiased = true,
                Points = new[] { new Vector2(0, -half.Y), new Vector2(half.X, 0),
                    new Vector2(0, half.Y), new Vector2(-half.X, 0), new Vector2(0, -half.Y) },
            });
        }
    }

    internal void ClearTerrainFieldVisuals()
    {
        _equipmentAreaVisuals?.Dispose();
        _equipmentAreaVisuals = null;
        _concealmentSmoke?.Dispose();
        _concealmentSmoke = null;
        _terrainRayPreview?.Dispose();
        _terrainRayPreview = null;
        _terrainFieldPresentation?.Dispose();
        _terrainFieldPresentation = null;
    }
}
