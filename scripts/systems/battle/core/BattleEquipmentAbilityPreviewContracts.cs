using System;
using System.Collections.Generic;
using Godot;

public sealed class BattleEquipmentAbilityActionPreviewResult
{
    internal BattleTemporarySkillGrant TemporarySkillGrant { get; init; }
    internal int MpRecovery { get; init; }
    internal BattleEquipmentHealingAreaPreview HealingArea { get; init; }
    internal StringName BindingId { get; init; } = "";
    internal StringName ActionId { get; init; } = "";
    internal StringName ActionKind { get; init; } = "";
    internal StringName TriggerSkillId { get; init; } = "";
    internal int TriggerProbabilityBasisPoints { get; init; }
    internal bool Guaranteed { get; init; }
    internal bool Applied { get; init; }
    internal bool BlocksCommand { get; init; }
    internal string LegalityReason { get; init; } = "";
    internal bool Conditional { get; init; }
    internal bool Supported { get; init; } = true;
    internal string UnsupportedReason { get; init; } = "";
    internal IReadOnlyList<BattleDamagePreviewResult> DamagePreviews { get; init; } =
        Array.Empty<BattleDamagePreviewResult>();
    internal IReadOnlyList<BattleTemporaryHitPointGrantPreviewResult> TemporaryHitPointGrants { get; init; } =
        Array.Empty<BattleTemporaryHitPointGrantPreviewResult>();
    internal IReadOnlyList<BattleEquipmentHealingGrantPreview> HealingGrants { get; init; } =
        Array.Empty<BattleEquipmentHealingGrantPreview>();
    internal IReadOnlyList<BattleEquipmentStatusApplicationPreview> StatusApplications { get; init; } =
        Array.Empty<BattleEquipmentStatusApplicationPreview>();
    internal IReadOnlyList<BattleEquipmentCommandSupportPreview> CommandSupportPreparations { get; init; } =
        Array.Empty<BattleEquipmentCommandSupportPreview>();
    internal IReadOnlyList<BattlePreparedMovementPreview> PreparedMovements { get; init; } =
        Array.Empty<BattlePreparedMovementPreview>();
    internal IReadOnlyList<BattleCoordinatedWeaponAttackPreview> CoordinatedWeaponAttacks { get; init; } =
        Array.Empty<BattleCoordinatedWeaponAttackPreview>();
}

internal sealed record BattleCoordinatedWeaponAttackPreview(
    StringName ActorUnitId,
    StringName TargetUnitId,
    int HitProbabilityBasisPoints,
    bool ContinuationConditional,
    string ContinuationReason,
    IReadOnlyList<BattleDamagePreviewResult> DamagePreviews
);

internal sealed record BattleEquipmentHealingAreaPreview(Vector2I Center, int Radius, int DurationTu, int FirstTickTu, IReadOnlyList<BattleEquipmentHealingGrantPreview> FirstTickPotential);

internal sealed record BattleEquipmentHealingGrantPreview(StringName TargetUnitId, int Amount, int ExpectedAmount);

internal sealed record BattlePreparedMovementPreview(StringName TargetUnitId, int ExpiresAtTu,
    int PreviousExpiresAtTu, int MaxDistance, StringName GroupId, int PreviousMaxDistance = 0);

internal sealed record BattleEquipmentCommandSupportPreview(
    StringName TargetUnitId,
    EquipmentCommandSupportKind Kind,
    int PreviousExpiresAtTu,
    int ExpiresAtTu
);

internal sealed record BattleEquipmentStatusApplicationPreview(
    StringName TargetUnitId, StringName StatusId, int DurationTu,
    int ApplicationProbabilityBasisPoints);

internal sealed record BattleTemporaryHitPointGrantPreviewResult(
    StringName TargetUnitId,
    int PreviousAmount,
    int GrantedAmount,
    int ResultingAmount,
    int ExpiresTu
);

internal sealed class BattleEquipmentAbilityCommandPreviewResult
{
    internal static readonly BattleEquipmentAbilityCommandPreviewResult None = new();

    internal bool Triggered { get; init; }
    internal StringName SourceUnitId { get; init; } = "";
    internal BattleUnitState SourceUnitAfter { get; init; }
    internal IReadOnlyList<BattleEquipmentAbilityActionPreviewResult> Actions { get; init; } =
        Array.Empty<BattleEquipmentAbilityActionPreviewResult>();
}
