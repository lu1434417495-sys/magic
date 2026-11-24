using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Battle-only owner. Activations follow a live source; cadence belongs to the battle so
// leaving, source replacement, or equipment transfer cannot grant an early contact.
internal sealed class BattleEquipmentMovingAreaState : IBattleStateComponent
{
    string IBattleStateComponent.ComponentKey => "equipment_moving_areas";
    void IBattleStateComponent.CloneForPreview(BattleState targetState) => targetState?.CopyEquipmentMovingAreaStateFrom(this);
    void IBattleStateComponent.ClearForBattleReset() => Clear();
    object IBattleStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal Dictionary<string, BattleEquipmentMovingAreaActivationState> Activations { get; } =
        new(StringComparer.Ordinal);

    internal Dictionary<string, int> NextEligibleTuByTargetGroup { get; } =
        new(StringComparer.Ordinal);

    internal BattleEquipmentMovingAreaState Clone()
    {
        var copy = new BattleEquipmentMovingAreaState();
        foreach ((string key, BattleEquipmentMovingAreaActivationState value) in Activations)
            copy.Activations.Add(key, value with { });
        foreach ((string key, int value) in NextEligibleTuByTargetGroup)
            copy.NextEligibleTuByTargetGroup.Add(key, value);
        return copy;
    }

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot()
    {
        var activations = new List<object>();
        foreach (string key in Activations.Keys.OrderBy(value => value, StringComparer.Ordinal))
        {
            BattleEquipmentMovingAreaActivationState value = Activations[key];
            activations.Add(new Dictionary<string, object>
            {
                ["key"] = key,
                ["source_unit_id"] = value.SourceUnitId.ToString(),
                ["source_equipment_instance_id"] = value.SourceEquipmentInstanceId.ToString(),
                ["source_effective_key"] = value.SourceEffectiveKey,
                ["binding_id"] = value.BindingId.ToString(),
                ["area_id"] = value.AreaId.ToString(),
                ["replacement_group_id"] = value.ReplacementGroupId.ToString(),
                ["activated_source_status_id"] = value.ActivatedSourceStatusId.ToString(),
                ["priority"] = value.Priority,
                ["start_tu"] = value.StartTu,
                ["expires_at_tu"] = value.ExpiresAtTu,
                ["radius"] = value.Radius,
                ["contact_interval_tu"] = value.ContactIntervalTu,
                ["target_team_filter"] = value.TargetTeamFilter.ToString(),
                ["damage_dice_count"] = value.DamageDiceCount,
                ["damage_dice_sides"] = value.DamageDiceSides,
                ["damage_tag"] = value.DamageTag.ToString(),
                ["save_dc"] = value.SaveDc,
                ["save_ability"] = value.SaveAbility.ToString(),
                ["save_tag"] = value.SaveTag.ToString(),
                ["half_damage_on_save_success"] = value.HalfDamageOnSaveSuccess,
                ["ignore_half_resistance"] = value.IgnoreHalfResistance,
                ["save_failure_status_id"] = value.SaveFailureStatusId.ToString(),
                ["save_failure_status_duration_tu"] = value.SaveFailureStatusDurationTu,
                ["movement_capacity_delta"] = value.MovementCapacityDelta,
                ["source_armor_class_bonus"] = value.SourceArmorClassBonus,
            });
        }

        var cadence = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (string key in NextEligibleTuByTargetGroup.Keys.OrderBy(value => value, StringComparer.Ordinal))
            cadence[key] = NextEligibleTuByTargetGroup[key];
        return new Dictionary<string, object>
        {
            ["activations"] = activations,
            ["next_eligible_tu_by_target_group"] = cadence,
        };
    }

    internal void Clear()
    {
        Activations.Clear();
        NextEligibleTuByTargetGroup.Clear();
    }

    internal static string CadenceKey(StringName targetUnitId, StringName replacementGroupId) =>
        $"{targetUnitId}\u001f{replacementGroupId}";
}

internal sealed record BattleEquipmentMovingAreaActivationState(
    StringName SourceUnitId,
    StringName SourceEquipmentInstanceId,
    string SourceEffectiveKey,
    EquipmentAbilitySourceKind SourceKind,
    StringName BindingId,
    StringName AreaId,
    StringName ReplacementGroupId,
    StringName ActivatedSourceStatusId,
    int Priority,
    int StartTu,
    int ExpiresAtTu,
    int Radius,
    int ContactIntervalTu,
    StringName TargetTeamFilter,
    int DamageDiceCount,
    int DamageDiceSides,
    StringName DamageTag,
    int SaveDc,
    StringName SaveAbility,
    StringName SaveTag,
    bool HalfDamageOnSaveSuccess,
    bool IgnoreHalfResistance,
    StringName SaveFailureStatusId,
    int SaveFailureStatusDurationTu,
    int MovementCapacityDelta,
    int SourceArmorClassBonus
);

public partial class BattleState
{
    internal BattleEquipmentMovingAreaState EquipmentMovingAreaState { get; private set; } = new();

    internal void CopyEquipmentMovingAreaStateFrom(BattleState source)
    {
        EquipmentMovingAreaState = source?.EquipmentMovingAreaState?.Clone() ?? new();
    }

    internal void CopyEquipmentMovingAreaStateFrom(BattleEquipmentMovingAreaState source)
    {
        EquipmentMovingAreaState = source?.Clone() ?? new();
    }

    internal void ClearEquipmentMovingAreaState() => EquipmentMovingAreaState.Clear();
}
