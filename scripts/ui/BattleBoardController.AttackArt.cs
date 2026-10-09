using System.Collections.Generic;
using Godot;

// Resources are borrowed from the process catalog. This owner never mutates or disposes them.
internal sealed record BattleUnitAttackFrames(BattleUnitSpriteTexture[] Textures, float ScaleFromStanding);

public sealed partial class BattleBoardController
{
    private readonly Dictionary<StringName, BattleUnitAttackFrames> _attackArtFrames = new();

    internal BattleUnitAttackFrames ResolvePresentationAttackFrames(BattleActionUnitSnapshot unit, BattleFacing facing)
    {
        BattleBoardUnitSnapshot boardUnit = ToBoardUnit(unit);
        if (!BattleUnitAttackArt.TryGetFrames(boardUnit.BattleSpriteAssetId, facing, out StringName[] ids)) return null;
        if (_attackArtFrames.TryGetValue(ids[0], out BattleUnitAttackFrames cached)) return cached;
        var frames = new BattleUnitSpriteTexture[ids.Length];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = EngineAssetAccess.ResolveContentAssetBorrowed<BattleUnitSpriteTexture>(ids[i]);
        Texture2D standing = ResolveFacingTexture(boardUnit, facing);
        // Calibrate once from the guard pose. A raised blade must never shrink later poses.
        float scale = (float)GetUnitSpriteVisibleRect(standing).Size.Y
            / System.Math.Max(1, GetUnitSpriteVisibleRect(frames[0]).Size.Y);
        var resolved = new BattleUnitAttackFrames(frames, scale);
        _attackArtFrames.Add(ids[0], resolved);
        return resolved;
    }

    internal void SetPresentationAttackFrame(Node2D token, BattleUnitAttackFrames frames,
        BattleUnitAttackPose pose, Vector2 standingScale)
    {
        if (frames == null || token?.TokenBody() is not { } body) return;
        BattleUnitSpriteTexture texture = frames.Textures[(int)pose];
        Vector2 scale = standingScale * frames.ScaleFromStanding;
        body.Texture = texture;
        body.Scale = scale;
        body.Position = PresentationGroundBias + (texture.GetSize() * 0.5f - texture.GroundAnchor) * scale;
        if (token.TokenDecoration() is { } decoration)
        {
            decoration.LeftFootContact = PresentationGroundBias + (texture.LeftFootContact - texture.GroundAnchor) * scale;
            decoration.RightFootContact = PresentationGroundBias + (texture.RightFootContact - texture.GroundAnchor) * scale;
            decoration.QueueRedraw();
        }
    }
}
