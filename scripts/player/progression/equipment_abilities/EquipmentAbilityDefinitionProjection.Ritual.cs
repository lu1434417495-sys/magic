internal static partial class EquipmentAbilityDefinitionProjection
{
    internal static EquipmentSummonLevelScalingDefinition ProjectEquipmentSummonLevelScaling(EquipmentSummonLevelScalingImportModel x) => x == null ? null : new()
    {
        HpPerRank = x.hp_per_rank,
        ArmorClassRankDivisor = x.armor_class_rank_divisor,
        AttackBonusRankDivisor = x.attack_bonus_rank_divisor,
        WeaponDamageRankDivisor = x.weapon_damage_rank_divisor,
        ActionThresholdTu = x.action_threshold_tu,
        Strength = x.strength,
        Agility = x.agility,
        Constitution = x.constitution,
        Intelligence = x.intelligence,
        Willpower = x.willpower,
        Perception = x.perception,
        ResistanceDamageTag = x.resistance_damage_tag,
        ResistanceKind = x.resistance_kind,
    };
    internal static EquipmentRitualProfileDefinition ProjectEquipmentRitualProfile(EquipmentRitualProfileImportModel x) => x == null ? null : new()
    {
        OrdinaryAttackSkillId = x.ordinary_attack_skill_id,
        EndSaveAbility = x.end_save_ability,
        EndSaveDc = x.end_save_dc,
        HpMaxPenalty = x.hp_max_penalty,
        PreparationDurationTu = x.preparation_duration_tu,
        PreparationMaxUses = x.preparation_max_uses,
        PreparationCooldownTu = x.preparation_cooldown_tu,
        PreparationDiceCount = x.preparation_dice_count,
        PreparationDiceSides = x.preparation_dice_sides,
        PreparationDamageTag = x.preparation_damage_tag,
        ObservationRadius = x.observation_radius,
        SeeInvisible = x.see_invisible,
        IgnoreMagicalDarkness = x.ignore_magical_darkness,
        UnderwaterBreathing = x.underwater_breathing,
        OnHitStatusId = x.on_hit_status_id,
        OnHitSaveAbility = x.on_hit_save_ability,
        OnHitSaveDcBonus = x.on_hit_save_dc_bonus,
        OnHitStatusDurationTu = x.on_hit_status_duration_tu,
        OnHitCooldownTu = x.on_hit_cooldown_tu,
    };
}
