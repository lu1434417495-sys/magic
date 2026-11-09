using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleSpecialStepKind { None, BonusStep, PreparedMovement }

internal sealed record BattlePreparedMovementPreparation(
    long GrantId, StringName IssuerUnitId, StringName GearSetId, StringName GroupId,
    StringName BeneficiaryUnitId, StringName TargetUnitId, StringName RequiredSourceTraitId,
    StringName EnhancementStatusId, int MaxDistance, int EnhancedMaxDistance,
    int ExpiresAtTu, long? EligibleActivationSequence);

internal sealed partial class BattleEquipmentTemporalState
{
    internal long PreparedMovementGrantSequence { get; set; }
    internal Dictionary<string, BattlePreparedMovementPreparation> PreparedMovements { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, long> PreparedMovementLastConsumedAction { get; } = new(StringComparer.Ordinal);

    internal void ClearPreparedMovement()
    {
        PreparedMovements.Clear();
        // Consumed activation quotas deliberately survive source loss/death in this battle.
    }

    private void CopyPreparedMovementTo(BattleEquipmentTemporalState copy)
    {
        copy.PreparedMovementGrantSequence = PreparedMovementGrantSequence;
        foreach (var pair in PreparedMovements) copy.PreparedMovements.Add(pair.Key, pair.Value with { });
        foreach (var pair in PreparedMovementLastConsumedAction) copy.PreparedMovementLastConsumedAction.Add(pair.Key, pair.Value);
    }

    private object PreparedMovementSnapshot() => new Dictionary<string, object>
    {
        ["grant_sequence"] = PreparedMovementGrantSequence,
        ["preparations"] = PreparedMovements.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (object)new Dictionary<string, object>
        {
            ["key"] = p.Key, ["grant"] = p.Value.GrantId,
            ["issuer"] = p.Value.IssuerUnitId.ToString(), ["set"] = p.Value.GearSetId.ToString(),
            ["group"] = p.Value.GroupId.ToString(), ["beneficiary"] = p.Value.BeneficiaryUnitId.ToString(),
            ["target"] = p.Value.TargetUnitId.ToString(), ["source_trait"] = p.Value.RequiredSourceTraitId.ToString(),
            ["enhancement"] = p.Value.EnhancementStatusId.ToString(), ["distance"] = p.Value.MaxDistance,
            ["enhanced_distance"] = p.Value.EnhancedMaxDistance, ["expires"] = p.Value.ExpiresAtTu,
            ["activation"] = p.Value.EligibleActivationSequence,
        }).ToArray(),
        ["last_consumed"] = PreparedMovementLastConsumedAction.OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(p => p.Key, p => (object)p.Value, StringComparer.Ordinal),
    };
}
