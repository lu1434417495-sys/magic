using Godot;

internal sealed class BattlePreShieldSpellAbsorptionContext
{
    internal BattleUnitState SourceUnit { get; init; }
    internal BattleUnitState TargetUnit { get; init; }
    internal BattleState BattleState { get; init; }
    internal DamagePacketId DamagePacketId { get; init; }
    internal StringName SkillId { get; init; } = "";
    internal BattleDamageSourceFacts SourceFacts { get; init; }
    internal bool IsPreview { get; init; }
    internal BattleDamageOriginKind DamageOriginKind { get; init; }
}

internal sealed record BattlePreShieldSpellAbsorptionReservation(
    string SourceKey,
    StringName BindingId,
    StringName EquipmentInstanceId,
    int Capacity,
    int EnergyDurationTu,
    StringName DamageTag = default,
    bool FirstPositiveSegmentOnly = false
);

internal sealed record BattleStoredSpellRelease(
    string SourceKey,
    StringName BindingId,
    StringName EquipmentInstanceId,
    int Damage,
    StringName DamageTag,
    StringName SaveAbility,
    int SaveDc,
    int Range
);

internal interface IBattleEquipmentPreShieldSpellAbsorptionPort
{
    BattlePreShieldSpellAbsorptionReservation TryReserveSpellAbsorption(
        BattlePreShieldSpellAbsorptionContext context
    );

    bool CommitReservedSpellAbsorption(
        BattlePreShieldSpellAbsorptionContext context,
        BattlePreShieldSpellAbsorptionReservation reservation,
        int absorbedDamage
    );

    bool TryConsumeStoredSpellRelease(
        BattleUnitState sourceUnit,
        StringName skillId,
        BattleState battleState,
        out BattleStoredSpellRelease release
    );
}
