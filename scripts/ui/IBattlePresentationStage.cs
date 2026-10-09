using Godot;

// The board surface an action player may touch. Players pose tokens from detached facts
// and add temporary nodes; they never see runtime state, selection or input.
internal interface IBattlePresentationStage
{
    float PresentationTileWidth { get; }
    Vector2 PresentationTileSize { get; }
    Vector2 PresentationGroundBias { get; }
    Vector2 PresentationGroundPosition(Vector2I coord, int height);
    Vector2 PresentationGroundPosition(Vector2 coord, int height);
    Vector2 PresentationPosition(BattleActionUnitSnapshot unit);
    int PresentationDepth(Vector2 coord);
    Vector2 PresentationBodyCenter(Node2D token);
    Vector2 PresentationCaptionAnchor(Node2D token);
    // Current body pose's authored spell focus in presentation-layer space; null when the art has none.
    Vector2? PresentationCastPoint(Node2D token);
    // Temporary whole-board offset in presentation-layer units. Vector2.Zero restores the camera.
    void SetPresentationShake(Vector2 offset);
    Node2D PreparePresentationToken(BattleActionUnitSnapshot unit);
    void SetPresentationPose(Node2D token, BattleActionUnitSnapshot unit);
    void SetPresentationAttackFacing(Node2D token, BattleActionUnitSnapshot unit, BattleFacing facing);
    void SetPresentationFacingLock(Node2D token, bool locked, BattleFacing defenseFacing);
    void SetPresentationHealth(Node2D token, BattleActionUnitSnapshot unit);
    BattleUnitAttackFrames ResolvePresentationAttackFrames(BattleActionUnitSnapshot unit, BattleFacing facing);
    void SetPresentationAttackFrame(Node2D token, BattleUnitAttackFrames frames,
        BattleUnitAttackPose pose, Vector2 standingScale);
    BattleUnitWhirlFrames ResolvePresentationWhirlFrames(BattleActionUnitSnapshot unit);
    void SetPresentationWhirlFrame(Node2D token, BattleUnitWhirlFrames frames,
        int phase, Vector2 standingScale);
    BattleWindupHoldPose? GetWindupHoldPose(StringName unitId);
    void CompleteWindupVisual(StringName unitId, ulong castSequence);
    void ClearWindupVisual(StringName unitId);
    void AddPresentationNode(Node node);
    void PresentTerrainFields(System.Collections.Generic.IReadOnlyList<BattleTerrainFieldVisualSnapshot> fields) { }
    void PresentBarrierContact(BattleBarrierPresentation contact) { }
    void PresentBarrierContact(BattleBarrierPresentation contact, Vector2 point) => PresentBarrierContact(contact);
}
