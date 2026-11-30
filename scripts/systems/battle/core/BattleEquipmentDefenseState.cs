using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Persistent only for this battle. Reprojection removes preparations, never budgets.
internal sealed class BattleEquipmentDefenseState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_defense_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentDefenseState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        ClearSources();
        CooldownUntilTu.Clear();
        SpentOpportunityGroups.Clear();
        TimedGrants.Clear();
        EvaluatedAtTu = 0;
        MovementEpoch = 0;
        ActivationStartMovementEpoch = 0;
        NormalActivationSequence = 0;
        NormalActivationActive = false;
        Stationary = false;
        StationaryBreakReason = "battle_start";
        SacrificeAttackBonus = 0;
        SacrificeBonusExpiresAfterActivation = 0;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    // The common preview path has no prepared defense ledger. Keep that path
    // allocation-free while using the canonical stable projection for rare nested state.
    internal void AppendPreviewSignature(BattlePreviewSignatureWriter writer)
    {
        writer.Append(EvaluatedAtTu);
        writer.Append(MovementEpoch);
        writer.Append(ActivationStartMovementEpoch);
        writer.Append(NormalActivationSequence);
        writer.Append(NormalActivationActive);
        writer.Append(Stationary);
        writer.Append(StationaryBreakReason);
        writer.Append(SacrificeAttackBonus);
        writer.Append(SacrificeBonusExpiresAfterActivation);
        writer.Append(AuraForcedMoveImmune);
        writer.Append(AuraProneImmune);
        bool hasLedger = Sources.Count != 0 || Preparations.Count != 0 || CooldownUntilTu.Count != 0
            || SpentOpportunityGroups.Count != 0 || FormExpiresAtTu.Count != 0
            || TimedGrants.Count != 0;
        writer.Append(hasLedger);
        if (hasLedger)
            writer.AppendValue(ToPlainSnapshot());
    }

    internal int EvaluatedAtTu { get; set; }
    internal long MovementEpoch { get; private set; }
    internal long ActivationStartMovementEpoch { get; private set; }
    internal int NormalActivationSequence { get; private set; }
    internal bool NormalActivationActive { get; private set; }
    internal bool Stationary { get; private set; }
    internal string StationaryBreakReason { get; private set; } = "battle_start";
    internal IReadOnlyList<BattleEquipmentDefenseSource> Sources { get; set; } = Array.Empty<BattleEquipmentDefenseSource>();
    internal Dictionary<string, BattleEquipmentDefensePreparation> Preparations { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> CooldownUntilTu { get; } = new(StringComparer.Ordinal);
    internal HashSet<string> SpentOpportunityGroups { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> FormExpiresAtTu { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, BattleEquipmentTimedDefenseGrant> TimedGrants { get; } = new(StringComparer.Ordinal);
    internal int SacrificeAttackBonus { get; set; }
    internal int SacrificeBonusExpiresAfterActivation { get; set; }
    internal bool AuraForcedMoveImmune { get; set; }
    internal bool AuraProneImmune { get; set; }

    internal void PositionChanged()
    {
        MovementEpoch = checked(MovementEpoch + 1);
        Stationary = false;
        StationaryBreakReason = "position_changed";
    }

    internal void ActivationAccepted()
    {
        if (NormalActivationSequence > 0 && MovementEpoch != ActivationStartMovementEpoch)
            Stationary = false;
        NormalActivationSequence = checked(NormalActivationSequence + 1);
        ActivationStartMovementEpoch = MovementEpoch;
        NormalActivationActive = true;
        Preparations.Clear();
        SpentOpportunityGroups.Clear();
    }

    internal void ActivationEnded()
    {
        if (!NormalActivationActive) return;
        Stationary = MovementEpoch == ActivationStartMovementEpoch;
        StationaryBreakReason = Stationary ? "" : "position_changed";
        NormalActivationActive = false;
        if (NormalActivationSequence >= SacrificeBonusExpiresAfterActivation)
            SacrificeAttackBonus = 0;
    }

    internal void ClearSources()
    {
        Sources = Array.Empty<BattleEquipmentDefenseSource>();
        Preparations.Clear();
        FormExpiresAtTu.Clear();
        AuraForcedMoveImmune = AuraProneImmune = false;
    }

    internal BattleEquipmentDefenseState Clone()
    {
        var result = new BattleEquipmentDefenseState
        {
            EvaluatedAtTu = EvaluatedAtTu,
            MovementEpoch = MovementEpoch, ActivationStartMovementEpoch = ActivationStartMovementEpoch,
            NormalActivationSequence = NormalActivationSequence, NormalActivationActive = NormalActivationActive,
            Stationary = Stationary, StationaryBreakReason = StationaryBreakReason,
            Sources = Sources.ToArray(), SacrificeAttackBonus = SacrificeAttackBonus,
            SacrificeBonusExpiresAfterActivation = SacrificeBonusExpiresAfterActivation,
            AuraForcedMoveImmune = AuraForcedMoveImmune, AuraProneImmune = AuraProneImmune,
        };
        foreach (var pair in Preparations) result.Preparations.Add(pair.Key, pair.Value with { });
        foreach (var pair in CooldownUntilTu) result.CooldownUntilTu.Add(pair.Key, pair.Value);
        foreach (var pair in FormExpiresAtTu) result.FormExpiresAtTu.Add(pair.Key, pair.Value);
        foreach (var pair in TimedGrants) result.TimedGrants.Add(pair.Key, pair.Value with
        { StatusImmunityIds = Array.AsReadOnly(pair.Value.StatusImmunityIds.ToArray()) });
        result.SpentOpportunityGroups.UnionWith(SpentOpportunityGroups);
        return result;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["evaluated_at_tu"] = EvaluatedAtTu,
        ["timed_grants"] = TimedGrants.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (object)new Dictionary<string, object>
        { ["key"] = p.Key, ["group"] = p.Value.GroupKey, ["status_id"] = p.Value.StatusId.ToString(), ["expiry"] = p.Value.ExpiresAtTu, ["ac"] = p.Value.ArmorClassBonus, ["attack"] = p.Value.AttackBonus, ["save"] = p.Value.SaveBonus, ["forced_move"] = p.Value.ForcedMoveImmune, ["prone"] = p.Value.ProneImmune, ["shove_only"] = p.Value.ShoveOnly,
            ["movement_capacity_bonus"] = p.Value.MovementCapacityBonus,
            ["source_bound"] = p.Value.SourceBound,
            ["source_unit_id"] = p.Value.SourceUnitId.ToString(),
            ["opportunity_attack_immunity"] = p.Value.OpportunityAttackImmunity,
            ["status_immunity_ids"] = p.Value.StatusImmunityIds.Select(x => (object)x.ToString()).ToList() }).ToList(),
        ["movement_epoch"] = MovementEpoch, ["activation_movement_epoch"] = ActivationStartMovementEpoch,
        ["normal_activation_sequence"] = NormalActivationSequence, ["normal_activation_active"] = NormalActivationActive,
        ["stationary"] = Stationary, ["stationary_break_reason"] = StationaryBreakReason,
        ["sources"] = Sources.Select(s => (object)new Dictionary<string, object>
        { ["key"] = s.Key, ["binding_id"] = s.BindingId.ToString(), ["profile_id"] = s.Profile.ProfileId.ToString(), ["equipment_instance_id"] = s.SourceEquipmentInstanceId?.ToString() ?? "" }).ToList(),
        ["preparations"] = Preparations.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (object)new Dictionary<string, object>
        { ["key"] = p.Key, ["target_id"] = p.Value.TargetUnitId.ToString(), ["skill_id"] = p.Value.SkillId.ToString() }).ToList(),
        ["cooldowns"] = CooldownUntilTu.ToDictionary(p => p.Key, p => (object)p.Value),
        ["forms"] = FormExpiresAtTu.ToDictionary(p => p.Key, p => (object)p.Value),
        ["spent_opportunities"] = SpentOpportunityGroups.OrderBy(x => x, StringComparer.Ordinal).Select(x => (object)x).ToList(),
        ["sacrifice_attack_bonus"] = SacrificeAttackBonus,
        ["sacrifice_bonus_expires_after_activation"] = SacrificeBonusExpiresAfterActivation,
        ["aura_forced_move_immune"] = AuraForcedMoveImmune, ["aura_prone_immune"] = AuraProneImmune,
    };
}

internal sealed record BattleEquipmentDefenseSource(string Key, StringName BindingId, EquipmentDefenseProfileDefinition Profile, StringName SourceEquipmentInstanceId = default);
internal sealed record BattleEquipmentDefensePreparation(StringName SkillId, StringName TargetUnitId);

public partial class BattleUnitState
{
    internal BattleEquipmentDefenseState EquipmentDefenseState { get; set; } = new();
}

internal sealed record BattleEquipmentTimedDefenseGrant(string GroupKey, int ExpiresAtTu, int ArmorClassBonus, int AttackBonus, int SaveBonus, bool ForcedMoveImmune, bool ProneImmune, bool ShoveOnly, StringName StatusId)
{
    internal bool SourceBound { get; init; }
    internal StringName SourceUnitId { get; init; } = "";
    internal int MovementCapacityBonus { get; init; }
    internal bool OpportunityAttackImmunity { get; init; }
    internal IReadOnlyList<StringName> StatusImmunityIds { get; init; } = Array.Empty<StringName>();
}
