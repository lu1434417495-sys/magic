using Godot;
using System.Collections.Generic;

internal enum BattleEquipmentRitualPhase { Inactive, Active, Ending, Settled }

internal sealed class BattleEquipmentRitualState : IBattleUnitStateComponent
{
    string IBattleUnitStateComponent.ComponentKey => "equipment_ritual_state";
    void IBattleUnitStateComponent.CloneForPreview(BattleUnitState targetUnit)
    {
        if (targetUnit != null)
            targetUnit.EquipmentRitualState = Clone();
    }
    void IBattleUnitStateComponent.ClearForBattleReset()
    {
        Phase = BattleEquipmentRitualPhase.Inactive;
        Token = "";
        Sequence = 0;
        SourceEquipmentInstanceId = "";
        BindingId = "";
        SummonUnitId = "";
        ExpiresAtTu = 0;
        Profile = null;
        FrozenSaveAbilityValue = 0;
        FrozenSaveAbilityModifier = 0;
        FrozenSaveBonus = 0;
        FrozenSaveAdvantage = "normal";
        FrozenOnHitSaveDc = 0;
        PreparationsGranted = 0;
        PreparationExpiresAtTu = -1;
        NextPreparationAtTu = 0;
        NextOnHitSaveAtTu = 0;
    }
    object IBattleUnitStateComponent.CaptureMutationStableValue() => ToPlainSnapshot();

    internal BattleEquipmentRitualPhase Phase;
    internal string Token = "";
    internal int Sequence;
    internal StringName SourceEquipmentInstanceId = "";
    internal StringName BindingId = "";
    internal StringName SummonUnitId = "";
    internal int ExpiresAtTu;
    internal EquipmentRitualProfileDefinition Profile;
    internal int FrozenSaveAbilityValue;
    internal int FrozenSaveAbilityModifier;
    internal int FrozenSaveBonus;
    internal StringName FrozenSaveAdvantage = "normal";
    internal int FrozenOnHitSaveDc;
    internal int PreparationsGranted;
    internal int PreparationExpiresAtTu = -1;
    internal int NextPreparationAtTu;
    internal int NextOnHitSaveAtTu;
    internal bool IsActive(int now) => Phase == BattleEquipmentRitualPhase.Active && now < ExpiresAtTu;
    internal bool HasPreparation(int now) => IsActive(now) && PreparationExpiresAtTu > now;
    internal IReadOnlyDictionary<string, object> ToPlainSnapshot() => new Dictionary<string, object>
    {
        ["phase"] = (int)Phase, ["token"] = Token, ["sequence"] = Sequence,
        ["source_equipment_instance_id"] = SourceEquipmentInstanceId.ToString(),
        ["binding_id"] = BindingId.ToString(), ["summon_unit_id"] = SummonUnitId.ToString(),
        ["expires_at_tu"] = ExpiresAtTu, ["frozen_save_ability_value"] = FrozenSaveAbilityValue,
        ["frozen_save_ability_modifier"] = FrozenSaveAbilityModifier,
        ["frozen_save_bonus"] = FrozenSaveBonus, ["frozen_save_advantage"] = FrozenSaveAdvantage.ToString(),
        ["frozen_on_hit_save_dc"] = FrozenOnHitSaveDc, ["preparations_granted"] = PreparationsGranted,
        ["preparation_expires_at_tu"] = PreparationExpiresAtTu, ["next_preparation_at_tu"] = NextPreparationAtTu,
        ["next_on_hit_save_at_tu"] = NextOnHitSaveAtTu,
        ["profile"] = Profile == null ? null : new object[] { Profile.OrdinaryAttackSkillId.ToString(), Profile.EndSaveAbility.ToString(), Profile.EndSaveDc,
            Profile.HpMaxPenalty, Profile.PreparationDurationTu, Profile.PreparationMaxUses, Profile.PreparationCooldownTu,
            Profile.PreparationDiceCount, Profile.PreparationDiceSides, Profile.PreparationDamageTag.ToString(),
            Profile.ObservationRadius, Profile.SeeInvisible, Profile.IgnoreMagicalDarkness, Profile.UnderwaterBreathing,
            Profile.OnHitStatusId.ToString(), Profile.OnHitSaveAbility.ToString(), Profile.OnHitSaveDcBonus,
            Profile.OnHitStatusDurationTu, Profile.OnHitCooldownTu },
    };
    internal BattleEquipmentRitualState Clone() => (BattleEquipmentRitualState)MemberwiseClone();
}

public partial class BattleUnitState
{
    internal BattleEquipmentRitualState EquipmentRitualState { get; set; } = new();
}
