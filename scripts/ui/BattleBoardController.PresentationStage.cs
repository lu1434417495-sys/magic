using Godot;

// Explicit bridge: the stage members stay internal on the public controller.
public sealed partial class BattleBoardController
{
    float IBattlePresentationStage.PresentationTileWidth => PresentationTileWidth;
    Vector2 IBattlePresentationStage.PresentationTileSize => PresentationTileSize;
    Vector2 IBattlePresentationStage.PresentationGroundBias => PresentationGroundBias;

    Vector2 IBattlePresentationStage.PresentationGroundPosition(Vector2I coord, int height) =>
        PresentationGroundPosition(coord, height);

    Vector2 IBattlePresentationStage.PresentationGroundPosition(Vector2 coord, int height) =>
        PresentationGroundPosition(coord, height);

    Vector2 IBattlePresentationStage.PresentationPosition(BattleActionUnitSnapshot unit) =>
        PresentationPosition(unit);

    int IBattlePresentationStage.PresentationDepth(Vector2 coord) => PresentationDepth(coord);
    Vector2 IBattlePresentationStage.PresentationBodyCenter(Node2D token) => PresentationBodyCenter(token);
    Vector2 IBattlePresentationStage.PresentationCaptionAnchor(Node2D token) => PresentationCaptionAnchor(token);
    Vector2? IBattlePresentationStage.PresentationCastPoint(Node2D token) => PresentationCastPoint(token);
    void IBattlePresentationStage.SetPresentationShake(Vector2 offset) => SetPresentationShake(offset);

    Node2D IBattlePresentationStage.PreparePresentationToken(BattleActionUnitSnapshot unit) =>
        PreparePresentationToken(unit);

    void IBattlePresentationStage.SetPresentationPose(Node2D token, BattleActionUnitSnapshot unit) =>
        SetPresentationPose(token, unit);

    void IBattlePresentationStage.SetPresentationAttackFacing(Node2D token, BattleActionUnitSnapshot unit,
        BattleFacing facing) => SetPresentationAttackFacing(token, unit, facing);

    void IBattlePresentationStage.SetPresentationFacingLock(Node2D token, bool locked, BattleFacing defenseFacing) =>
        SetPresentationFacingLock(token, locked, defenseFacing);

    void IBattlePresentationStage.SetPresentationHealth(Node2D token, BattleActionUnitSnapshot unit) =>
        SetPresentationHealth(token, unit);

    BattleUnitAttackFrames IBattlePresentationStage.ResolvePresentationAttackFrames(BattleActionUnitSnapshot unit,
        BattleFacing facing) => ResolvePresentationAttackFrames(unit, facing);

    void IBattlePresentationStage.SetPresentationAttackFrame(Node2D token, BattleUnitAttackFrames frames,
        BattleUnitAttackPose pose, Vector2 standingScale) =>
        SetPresentationAttackFrame(token, frames, pose, standingScale);

    BattleUnitWhirlFrames IBattlePresentationStage.ResolvePresentationWhirlFrames(BattleActionUnitSnapshot unit) =>
        ResolvePresentationWhirlFrames(unit);

    void IBattlePresentationStage.SetPresentationWhirlFrame(Node2D token, BattleUnitWhirlFrames frames,
        int phase, Vector2 standingScale) => SetPresentationWhirlFrame(token, frames, phase, standingScale);

    BattleWindupHoldPose? IBattlePresentationStage.GetWindupHoldPose(StringName unitId) =>
        GetWindupHoldPose(unitId);

    void IBattlePresentationStage.CompleteWindupVisual(StringName unitId, ulong castSequence) =>
        CompleteWindupVisual(unitId, castSequence);

    void IBattlePresentationStage.ClearWindupVisual(StringName unitId) => ClearWindupVisual(unitId);
    void IBattlePresentationStage.AddPresentationNode(Node node) => AddPresentationNode(node);
    void IBattlePresentationStage.PresentBarrierContact(BattleBarrierPresentation contact) => PresentBarrierContact(contact);
    void IBattlePresentationStage.PresentBarrierContact(BattleBarrierPresentation contact, Vector2 point) => PresentBarrierContact(contact, point);
}
