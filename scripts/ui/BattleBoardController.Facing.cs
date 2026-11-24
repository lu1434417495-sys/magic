using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private readonly Dictionary<Texture2D, Vector2> _facingSpriteDimensions = new();

    private Texture2D ResolveFacingTexture(BattleBoardUnitSnapshot unit, BattleFacing facing)
    {
        StringName appearance = unit?.BattleSpriteAssetId ?? "";
        if (appearance == "") return null;
        if (!BattleUnitFacingArt.TryGetFrames(appearance, out StringName[] frames))
            return EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(appearance);
        Texture2D selected = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(frames[(int)facing]);
        if (!_facingSpriteDimensions.ContainsKey(selected))
        {
            var textures = new Texture2D[frames.Length];
            Vector2 max = Vector2.Zero;
            for (int i = 0; i < frames.Length; i++)
            {
                textures[i] = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(frames[i]);
                max.X = Mathf.Max(max.X, textures[i].GetWidth());
                max.Y = Mathf.Max(max.Y, GetUnitSpriteVisibleRect(textures[i]).Size.Y);
            }
            foreach (Texture2D texture in textures) _facingSpriteDimensions[texture] = max;
        }
        return selected;
    }

    internal void PreviewUnitFacing(StringName unitId, BattleFacing facing)
    {
        BattleBoardUnitSnapshot unit = _snapshot?.GetUnit(unitId);
        if (unit != null && _unitNodesById.TryGetValue(unitId, out Node2D token))
            ApplyFacingVisual(token, unit, facing);
    }

    internal bool SetFacingMarkerVisible(StringName unitId, bool visible)
    {
        if (_unitNodesById.TryGetValue(unitId, out Node2D token)
            && token.TokenDirectionMarker() is { } marker && marker.Visible != visible)
        {
            marker.Visible = visible;
            return true;
        }
        return false;
    }

    private void ApplyFacingVisual(Node2D token, BattleBoardUnitSnapshot unit, BattleFacing facing,
        bool preserveDefenseMarker = false)
    {
        if (token.HasMeta("facing") && token.GetMeta("facing").AsInt32() == (int)facing) return;
        var windup = token.GetNodeOrNull<BattleWindupIndicator>("WindupIndicator");
        windup?.RestorePose();
        token.SetMeta("facing", (int)facing);
        Texture2D texture = ResolveFacingTexture(unit, facing);
        float scale = texture != null ? GetUnitSpriteScale(texture) : 0;
        Vector2 ground = new(0, -_get_unit_anchor_bias().Y);
        if (token.TokenBody() is Sprite2D sprite && texture != null)
        {
            sprite.Texture = texture;
            sprite.Scale = Vector2.One * scale;
            sprite.Position = ground + (texture.GetSize() * 0.5f - GetUnitSpriteGroundAnchor(texture)) * scale;
        }
        if (token.TokenDecoration() is { } decoration)
        {
            if (texture is BattleUnitSpriteTexture art)
            {
                decoration.LeftFootContact = ground + (art.LeftFootContact - art.GroundAnchor) * scale;
                decoration.RightFootContact = ground + (art.RightFootContact - art.GroundAnchor) * scale;
            }
            decoration.QueueRedraw();
        }
        if (!preserveDefenseMarker && token.TokenDirectionMarker() is { } marker)
        {
            marker.SetFacing(facing);
            if (unit?.OccupiedCoords != null && unit.OccupiedCoords.Count > 1 && _input_layer != null)
            {
                Vector2 gridAnchor = _input_layer.MapToLocal(unit.AnchorCoord);
                Vector2 groundEast = _input_layer.MapToLocal(unit.AnchorCoord + Vector2I.Right) - gridAnchor;
                Vector2 groundSouth = _input_layer.MapToLocal(unit.AnchorCoord + Vector2I.Down) - gridAnchor;
                marker.SetProjection(
                    GetTokenFootprintGroundCenter(token),
                    groundEast,
                    groundSouth,
                    ComputeDirectionOutward(unit.OccupiedCoords, facing)
                );
            }
        }
        if (texture != null && token.TokenHealthBar() is { } bar)
        {
            bar.Position = new(bar.Position.X,
                _get_unit_sprite_top_y(texture) - UNIT_SPRITE_OVERLAY_GAP - UNIT_HEALTH_BAR_SIZE.Y);
            SyncActiveUnitCrownPosition(token, bar);
        }
        windup?.Rebase(facing);
    }
}
