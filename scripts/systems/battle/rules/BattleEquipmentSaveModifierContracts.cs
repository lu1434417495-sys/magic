using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleEquipmentSaveModifierContext
{
    public BattleUnitState SourceUnit { get; init; }
    public BattleUnitState TargetUnit { get; init; }
    public BattleState BattleState { get; init; }
    public StringName SkillId { get; init; } = "";
    public StringName SaveAbility { get; init; } = "";
    public StringName SaveTag { get; init; } = "";
    public IReadOnlyList<StringName> DamageTags { get; init; } = Array.Empty<StringName>();
    public BattleDamageOriginKind DamageOriginKind { get; init; }
    public bool IsPreview { get; init; }
}

internal sealed class BattleEquipmentSaveModifierCandidate
{
    public string SourceKey { get; init; } = "";
    public StringName BindingId { get; init; } = "";
    public StringName EquipmentInstanceId { get; init; } = "";
    public EquipmentSaveModifierDefinition Definition { get; init; }
}

internal interface IBattleEquipmentSaveModifierQuery
{
    IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
        BattleEquipmentSaveModifierContext context
    );
}

internal interface IBattleEquipmentSaveModifierSink
{
    bool TryCommitSaveModifier(
        BattleEquipmentSaveModifierContext context,
        BattleEquipmentSaveModifierCandidate candidate
    );
}

internal readonly record struct BattleEquipmentSaveModifierResolution(
    bool GrantsAdvantage,
    bool RerollsFailure,
    BattleEquipmentSaveModifierCandidate Candidate
)
{
    internal static BattleEquipmentSaveModifierResolution None => new(false, false, null);
}
