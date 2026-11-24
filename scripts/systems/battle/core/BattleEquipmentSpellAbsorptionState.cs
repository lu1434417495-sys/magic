using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleEquipmentSpellAbsorptionSource(
    string SourceKey,
    StringName BindingId,
    StringName EquipmentInstanceId,
    EquipmentSpellAbsorptionProfileDefinition Profile
);

internal sealed record BattleEquipmentSpellAbsorptionPreparation(
    string SourceKey,
    int ExpiresAtTu
);

internal sealed record BattleEquipmentSpellAbsorptionEnergy(
    string SourceKey,
    int Value,
    int ExpiresAtTu
);

internal sealed class BattleEquipmentSpellAbsorptionState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_spell_absorption_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentSpellAbsorptionState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        Sources = Array.Empty<BattleEquipmentSpellAbsorptionSource>();
        Preparation = null;
        Energy = null;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal IReadOnlyList<BattleEquipmentSpellAbsorptionSource> Sources { get; set; } =
        Array.Empty<BattleEquipmentSpellAbsorptionSource>();
    internal BattleEquipmentSpellAbsorptionPreparation Preparation { get; set; }
    internal BattleEquipmentSpellAbsorptionEnergy Energy { get; set; }

    internal BattleEquipmentSpellAbsorptionState Clone() =>
        new()
        {
            Sources = Sources.ToArray(),
            Preparation = Preparation is null ? null : Preparation with { },
            Energy = Energy is null ? null : Energy with { },
        };

    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() =>
        new Dictionary<string, object>
        {
            ["sources"] = Sources
                .Select(source => (object)new object[]
                {
                    source.SourceKey,
                    source.BindingId.ToString(),
                    source.EquipmentInstanceId.ToString(),
                    source.Profile.PassiveDamageTag.ToString(),
                    source.Profile.PassiveEnergyUntilBattleEnd,
                    source.Profile.ProfileId.ToString(),
                    source.Profile.PrepareSkillId.ToString(),
                    source.Profile.ReleaseSkillId.ToString(),
                    source.Profile.Capacity,
                    source.Profile.PrepareDurationTu,
                    source.Profile.EnergyDurationTu,
                    source.Profile.ReleaseDamageTag.ToString(),
                    source.Profile.ReleaseRange,
                    source.Profile.ReleaseSaveAbility.ToString(),
                    source.Profile.ReleaseSaveDc,
                    source.Profile.UsageKey.ToString(),
                    source.Profile.UsagePeriod.ToString(),
                    source.Profile.MaxUses,
                })
                .ToArray(),
            ["preparation"] = Preparation is null
                ? null
                : new object[] { Preparation.SourceKey, Preparation.ExpiresAtTu },
            ["energy"] = Energy is null
                ? null
                : new object[] { Energy.SourceKey, Energy.Value, Energy.ExpiresAtTu },
        };
}

public partial class BattleUnitState
{
    internal BattleEquipmentSpellAbsorptionState EquipmentSpellAbsorptionState { get; set; } =
        new();
}
