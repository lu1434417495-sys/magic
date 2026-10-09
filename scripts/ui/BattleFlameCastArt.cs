using System;
using Godot;

// This art is borrowed only by the flame-cone player. Other actions retain the
// shared attack frames and the process asset catalog retains ownership of the atlas.
internal sealed class BattleFlameCastArt : IDisposable
{
    internal const string AtlasAssetId = "battle.animation.mage_flame_cast_atlas";
    private const int CellSize = 362;
    private readonly NativeLeaseScope _lease = new(nameof(BattleFlameCastArt), LifetimeDomain.SceneTree);
    private readonly BattleUnitSpriteTexture[] _frames = new BattleUnitSpriteTexture[3];
    private readonly Vector2[] _leftHands = new Vector2[3];
    private readonly Vector2[] _rightHands = new Vector2[3];
    private readonly float _scaleFromStanding;
    private readonly bool _mirrored;
    private bool _disposed;

    private BattleFlameCastArt(Texture2D atlas, int row, bool mirrored, int standingHeight)
    {
        if (atlas.GetWidth() != CellSize * 3 || atlas.GetHeight() != CellSize * 4)
            throw new ArgumentException("Mage flame cast atlas must be a 3 by 4 grid of 362 pixel cells.");
        _mirrored = mirrored;
        int referenceHeight = row == 0 ? 339 : 323;
        _scaleFromStanding = Math.Max(1, standingHeight) / (float)referenceHeight;
        for (int pose = 0; pose < _frames.Length; pose++)
        {
            Vector2 anchor = FootAnchor(row, pose);
            (Vector2 leftHand, Vector2 rightHand) = HandPoints(row, pose);
            Vector2 hands = (leftHand + rightHand) * .5f;
            if (mirrored)
            {
                anchor.X = CellSize - anchor.X;
                hands.X = CellSize - hands.X;
                leftHand.X = CellSize - leftHand.X;
                rightHand.X = CellSize - rightHand.X;
            }
            _leftHands[pose] = leftHand;
            _rightHands[pose] = rightHand;
            var texture = new BattleUnitSpriteTexture
            {
                Atlas = atlas,
                Region = new Rect2(pose * CellSize, row * CellSize, CellSize, CellSize),
                FilterClip = true,
                LeftFootContact = anchor + new Vector2(-34, 0),
                RightFootContact = anchor + new Vector2(34, 0),
                CastPoint = hands,
            };
            _frames[pose] = _lease.Own(texture, $"mage flame cast row {row} pose {pose}");
        }
    }

    internal static BattleFlameCastArt TryCreate(BattleActionUnitSnapshot source, BattleFacing facing,
        Node2D token)
    {
        if (source == null || token?.TokenBody() is not { Texture: { } standing }) return null;
        if (!BattleUnitFacingArt.TryGetFrames(source.SpriteAssetId, out StringName[] appearances)
            || appearances[0] != (StringName)"battle.unit.player.mage.front_right") return null;
        int row = facing is BattleFacing.East or BattleFacing.South ? 0 : 3;
        bool mirrored = facing is BattleFacing.South or BattleFacing.West;
        Texture2D atlas = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>((StringName)AtlasAssetId);
        return new BattleFlameCastArt(atlas, row, mirrored, standing.GetHeight());
    }

    internal void SetPose(Node2D token, int pose, Vector2 standingScale, Vector2 groundBias)
    {
        if (_disposed || token?.TokenBody() is not { } body) return;
        var texture = _frames[Math.Clamp(pose, 0, _frames.Length - 1)];
        Vector2 scale = standingScale * _scaleFromStanding;
        body.Texture = texture;
        body.Scale = scale;
        body.FlipH = _mirrored;
        body.FlipV = false;
        body.Position = groundBias + (texture.GetSize() * .5f - texture.GroundAnchor) * scale;
        if (token.TokenDecoration() is not { } decoration) return;
        decoration.LeftFootContact = groundBias + (texture.LeftFootContact - texture.GroundAnchor) * scale;
        decoration.RightFootContact = groundBias + (texture.RightFootContact - texture.GroundAnchor) * scale;
        decoration.QueueRedraw();
    }

    internal bool TryGetHandPoints(Node2D token, int pose, out Vector2 left, out Vector2 right)
    {
        left = right = Vector2.Zero;
        if (_disposed || token?.TokenBody() is not { } body) return false;
        int index = Math.Clamp(pose, 0, _frames.Length - 1);
        Vector2 center = _frames[index].GetSize() * .5f;
        left = token.Transform * (body.Transform * (_leftHands[index] - center));
        right = token.Transform * (body.Transform * (_rightHands[index] - center));
        return true;
    }

    private static Vector2 FootAnchor(int row, int pose) => row == 0 ? pose switch
    {
        0 => new(234, 348),
        1 => new(169, 348),
        _ => new(161, 348),
    } : pose switch
    {
        0 => new(228, 316),
        1 => new(174, 324),
        _ => new(160, 326),
    };

    // Two visible fingertips in each generated pose, in 362px cell coordinates.
    // The paired points are mirrored with the body rather than guessed from the
    // camera-space map normal, which differs substantially between directions.
    private static (Vector2 Left, Vector2 Right) HandPoints(int row, int pose) => row == 0 ? pose switch
    {
        0 => (new(212, 120), new(271, 115)),
        1 => (new(240, 118), new(287, 98)),
        _ => (new(145, 180), new(241, 159)),
    } : pose switch
    {
        0 => (new(270, 80), new(285, 66)),
        1 => (new(214, 64), new(282, 74)),
        _ => (new(237, 125), new(269, 125)),
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lease.Dispose();
    }
}
