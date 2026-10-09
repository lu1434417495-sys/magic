using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleUnitWhirlFrames(BattleUnitSpriteTexture[] Textures, float ScaleFromStanding);

public sealed partial class BattleBoardController
{
    private readonly Dictionary<StringName, BattleUnitWhirlFrames> _whirlArtFrames = new();
    private static readonly IReadOnlyDictionary<StringName, string> WhirlAppearances = BuildWhirlAppearances();

    private static IReadOnlyDictionary<StringName, string> BuildWhirlAppearances()
    {
        var map = new Dictionary<StringName, string>();
        foreach (string kind in new[] { "warrior", "berserker", "knight", "shield_warrior", "spear_warrior", "assassin", "greatsword_warrior" })
        {
            map.Add($"battle.unit.player.{kind}", kind);
            foreach (string direction in BattleUnitFacingArt.DirectionSuffixes)
                map.Add($"battle.unit.player.{kind}.{direction}", kind);
        }
        return map;
    }

    internal BattleUnitWhirlFrames ResolvePresentationWhirlFrames(BattleActionUnitSnapshot unit)
    {
        BattleBoardUnitSnapshot board = ToBoardUnit(unit);
        if (!WhirlAppearances.TryGetValue(board.BattleSpriteAssetId, out string kind)) return null;
        if (_whirlArtFrames.TryGetValue(board.BattleSpriteAssetId, out var cached)) return cached;
        var frames = new BattleUnitSpriteTexture[8];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = EngineAssetAccess.ResolveCodeAssetBorrowed<BattleUnitSpriteTexture>(
                $"res://assets/main/battle/units/player/{kind}_whirl/spin_{i:00}.tres");
        Texture2D standing = ResolveFacingTexture(board, BattleFacing.East);
        float scale = GetUnitSpriteVisibleRect(standing).Size.Y
            / (float)Math.Max(1, GetUnitSpriteVisibleRect(frames[0]).Size.Y);
        var result = new BattleUnitWhirlFrames(frames, scale);
        _whirlArtFrames.Add(board.BattleSpriteAssetId, result);
        return result;
    }

    internal void SetPresentationWhirlFrame(Node2D token, BattleUnitWhirlFrames frames,
        int phase, Vector2 standingScale)
    {
        if (frames == null || token?.TokenBody() is not { } body) return;
        var texture = frames.Textures[(phase % 8 + 8) % 8];
        Vector2 scale = standingScale * frames.ScaleFromStanding;
        body.Texture = texture; body.Scale = scale;
        body.Position = PresentationGroundBias + (texture.GetSize() * .5f - texture.GroundAnchor) * scale;
        if (token.TokenDecoration() is { } decoration)
        {
            decoration.LeftFootContact = PresentationGroundBias + (texture.LeftFootContact - texture.GroundAnchor) * scale;
            decoration.RightFootContact = PresentationGroundBias + (texture.RightFootContact - texture.GroundAnchor) * scale;
            decoration.QueueRedraw();
        }
    }
}
