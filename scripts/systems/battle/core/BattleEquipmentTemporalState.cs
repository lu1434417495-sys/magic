using System;
using System.Collections.Generic;
using Godot;

// Battle-only state. Source keys preserve the equipment instance across projections.
internal sealed partial class BattleEquipmentTemporalState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_temporal_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentTemporalState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset() => ClearTransient();
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    // Most preview units keep this ledger empty. Its nested continuation owners have
    // several independently meaningful sentinels, so retain their canonical plain
    // projection once any ledger is populated rather than flattening them lossy.
    internal void AppendPreviewSignature(BattlePreviewSignatureWriter writer)
    {
        writer.Append(InitialEvaluated);
        writer.Append(CapacityBonus);
        writer.Append(TimedDefenseCapacityBonus);
        writer.Append(MovingAreaCapacityDelta);
        writer.Append(NormalActionSerial);
        writer.Append(EndedNormalActionSerial);
        writer.Append(PreparedMovementGrantSequence);
        bool hasLedger = HuntPreviewQuote != null || HuntBindings.Count != 0 || HuntProgress.Count != 0 || Moves.Count != 0
            || Auras.Count != 0 || BoundStatuses.Count != 0
            || CommandSupportPreparations.Count != 0 || HealingAreas.Count != 0
            || StationaryHealing.Count != 0 || PreparedMovements.Count != 0
            || PreparedMovementLastConsumedAction.Count != 0
            || MovementFollowups.Count != 0
            || RetargetTokens.Count != 0 || RetargetLastConsumedAction.Count != 0
            || RetargetEnabledGroups.Count != 0 || RetargetContinuityRevision.Count != 0
            || MovementAttack.HasPreviewSignatureState;
        writer.Append(hasLedger);
        if (hasLedger)
            writer.AppendValue(ToPlainSnapshot());
    }

    internal IReadOnlyList<EquipmentAbilityBindingDefinition> HuntBindings { get; set; } = Array.Empty<EquipmentAbilityBindingDefinition>();
    internal BattleHuntCaptureQuote HuntPreviewQuote { get; set; }
    internal bool InitialEvaluated { get; set; }
    internal int CapacityBonus { get; set; }
    internal int TimedDefenseCapacityBonus { get; private set; }
    internal int MovingAreaCapacityDelta { get; set; }
    internal Dictionary<string, PreparedEquipmentMove> Moves { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, EquipmentDamageAuraClock> Auras { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, EquipmentBoundStatus> BoundStatuses { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, BattleEquipmentCommandSupportPreparation>
        CommandSupportPreparations { get; } = new(StringComparer.Ordinal);

    internal void SetCapacityBonuses(int equipmentBonus, int timedDefenseBonus)
    {
        CapacityBonus = checked(equipmentBonus + timedDefenseBonus);
        TimedDefenseCapacityBonus = timedDefenseBonus;
    }

    internal void UpdateTimedDefenseCapacityBonus(int timedDefenseBonus)
    {
        CapacityBonus = checked(CapacityBonus - TimedDefenseCapacityBonus + timedDefenseBonus);
        TimedDefenseCapacityBonus = timedDefenseBonus;
    }

    internal bool HasMovePreparation(StringName skillId)
    {
        foreach (PreparedEquipmentMove move in Moves.Values)
            if (move.SkillId == skillId) return true;
        return false;
    }

    internal void ClearTransient()
    {
        CapacityBonus = 0;
        TimedDefenseCapacityBonus = 0;
        MovingAreaCapacityDelta = 0;
        Moves.Clear();
        Auras.Clear();
        BoundStatuses.Clear();
        HealingAreas.Clear();
        StationaryHealing.Clear();
        CommandSupportPreparations.Clear();
        ClearPreparedMovement();
        MovementAttack.ClearPreparation();
        ClearMovementFollowup();
        RetargetTokens.Clear();
        foreach (var ledger in HuntProgress.Values) ledger.Reconcile("", 0, false, false);
        ReconcileRetargetGroups(Array.Empty<string>());
    }

    internal BattleEquipmentTemporalState Clone()
    {
        var copy = new BattleEquipmentTemporalState
        {
            InitialEvaluated = InitialEvaluated,
            HuntPreviewQuote = HuntPreviewQuote,
            CapacityBonus = CapacityBonus,
            TimedDefenseCapacityBonus = TimedDefenseCapacityBonus,
            MovingAreaCapacityDelta = MovingAreaCapacityDelta,
            HuntBindings = HuntBindings,
            NormalActionSerial = NormalActionSerial,
            EndedNormalActionSerial = EndedNormalActionSerial,
        };
        foreach (var pair in Moves) copy.Moves.Add(pair.Key, pair.Value with { });
        foreach (var pair in Auras) copy.Auras.Add(pair.Key, pair.Value.Clone());
        foreach (var pair in BoundStatuses) copy.BoundStatuses.Add(pair.Key, pair.Value with { });
        foreach (var pair in CommandSupportPreparations)
            copy.CommandSupportPreparations.Add(pair.Key, pair.Value with { });
        foreach (var pair in RetargetTokens) copy.RetargetTokens.Add(pair.Key, pair.Value with { });
        foreach (var pair in RetargetLastConsumedAction) copy.RetargetLastConsumedAction.Add(pair.Key, pair.Value);
        copy.RetargetEnabledGroups.UnionWith(RetargetEnabledGroups);
        CopyHealingTo(copy);
        CopyPreparedMovementTo(copy);
        copy.MovementAttack = MovementAttack.Clone();
        CopyMovementFollowupTo(copy);
        foreach (var pair in RetargetContinuityRevision) copy.RetargetContinuityRevision.Add(pair.Key, pair.Value);
        foreach (var pair in HuntProgress) copy.HuntProgress.Add(pair.Key, pair.Value.Clone());
        return copy;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot()
    {
        var moves = new List<object>();
        foreach (string key in SortedKeys(Moves))
        {
            PreparedEquipmentMove value = Moves[key];
            moves.Add(new Dictionary<string, object> { ["key"] = key, ["skill_id"] = value.SkillId.ToString(), ["bonus"] = value.Bonus, ["active"] = value.Active });
        }
        var auras = new List<object>();
        foreach (string key in SortedKeys(Auras))
        {
            var clocks = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string target in SortedKeys(Auras[key].NextTargetTu)) clocks[target] = Auras[key].NextTargetTu[target];
            auras.Add(new Dictionary<string, object> { ["key"] = key, ["next_target_tu"] = clocks });
        }
        var statuses = new List<object>();
        foreach (string key in SortedKeys(BoundStatuses))
            statuses.Add(new Dictionary<string, object> { ["key"] = key, ["binding_id"] = BoundStatuses[key].BindingId.ToString(), ["status_id"] = BoundStatuses[key].StatusId.ToString(), ["charge_source_key"] = BoundStatuses[key].ChargeSourceKey, ["effective_key"] = BoundStatuses[key].EffectiveKey, ["source_kind"] = (int)BoundStatuses[key].SourceKind, ["expires_at_tu"] = BoundStatuses[key].ExpiresAtTu });
        var commandSupports = new List<object>();
        foreach (string key in SortedKeys(CommandSupportPreparations))
        {
            BattleEquipmentCommandSupportPreparation value =
                CommandSupportPreparations[key];
            commandSupports.Add(new Dictionary<string, object>
            {
                ["key"] = key,
                ["preparation_kind"] = EquipmentCommandSupportKinds
                    .ToWireId(value.Kind).ToString(),
                ["target_unit_id"] = value.TargetUnitId.ToString(),
                ["source_unit_id"] = value.SourceUnitId.ToString(),
                ["source_effective_key"] = value.SourceEffectiveKey.ToString(),
                ["source_equipment_instance_id"] =
                    value.SourceEquipmentInstanceId.ToString(),
                ["trait_id"] = value.TraitId.ToString(),
                ["binding_id"] = value.BindingId.ToString(),
                ["action_id"] = value.ActionId.ToString(),
                ["replacement_group_id"] = value.ReplacementGroupId.ToString(),
                ["expires_at_tu"] = value.ExpiresAtTu,
                ["attack_roll_bonus"] = value.AttackRollBonus,
            });
        }
        return new Dictionary<string, object> { ["initial_evaluated"] = InitialEvaluated, ["capacity_bonus"] = CapacityBonus, ["timed_defense_capacity_bonus"] = TimedDefenseCapacityBonus, ["moving_area_capacity_delta"] = MovingAreaCapacityDelta, ["moves"] = moves, ["auras"] = auras, ["bound_statuses"] = statuses, ["command_support_preparations"] = commandSupports, ["hunt"] = HuntPlainSnapshot(), ["prepared_movement"] = PreparedMovementSnapshot(), ["movement_attack"] = MovementAttack.Snapshot(), ["movement_followup"] = MovementFollowupPlainSnapshot(), ["healing"] = HealingSnapshot() };
    }

    private static List<string> SortedKeys<T>(Dictionary<string, T> values)
    {
        var keys = new List<string>(values.Keys);
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }
}

internal sealed record PreparedEquipmentMove(StringName SkillId, int Bonus, bool Active);
internal sealed record EquipmentBoundStatus(StringName BindingId, StringName StatusId, string ChargeSourceKey, string EffectiveKey, EquipmentAbilitySourceKind SourceKind, int ExpiresAtTu);
internal sealed record BattleEquipmentCommandSupportPreparation(
    EquipmentCommandSupportKind Kind,
    StringName TargetUnitId,
    StringName SourceUnitId,
    StringName SourceEffectiveKey,
    StringName SourceEquipmentInstanceId,
    StringName TraitId,
    StringName BindingId,
    StringName ActionId,
    StringName ReplacementGroupId,
    int ExpiresAtTu,
    int AttackRollBonus = 0
);
internal sealed class EquipmentDamageAuraClock
{
    internal Dictionary<string, int> NextTargetTu { get; } = new(StringComparer.Ordinal);
    internal EquipmentDamageAuraClock Clone()
    {
        var copy = new EquipmentDamageAuraClock();
        foreach (var pair in NextTargetTu) copy.NextTargetTu.Add(pair.Key, pair.Value);
        return copy;
    }
}

public partial class BattleUnitState
{
    internal BattleEquipmentTemporalState EquipmentTemporalState { get; set; } = new();
}
