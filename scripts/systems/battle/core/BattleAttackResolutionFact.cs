using Godot;

internal readonly record struct BattleAttackResolutionFact(
    BattleAttackActionId ActionId,
    long RootBoundaryId,
    StringName AttackerUnitId,
    StringName DefenderUnitId,
    Vector2I AttackerCellAtResolution,
    Vector2I DefenderCellAtResolution,
    BattleAttackDeliveryKind DeliveryKind,
    bool AttackSucceeded,
    bool CriticalHit,
    bool IncludesWeaponDamage,
    BattleEffectOrigin Origin,
    System.Collections.Generic.IReadOnlyList<Vector2I> DefenderOccupiedCoords = null,
    BattleAttackSegmentRole SegmentRole = BattleAttackSegmentRole.Primary
);

internal interface IBattleAttackResolutionSink
{
    void OnAttackResolved(
        in BattleAttackResolutionFact fact,
        BattleEventBatch batch
    );
}
