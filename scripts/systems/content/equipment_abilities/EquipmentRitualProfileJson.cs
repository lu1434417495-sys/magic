#nullable enable
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentSummonLevelScalingJsonDto
{
    [JsonPropertyName("hp_per_rank")] public int HpPerRank { get; init; }
    [JsonPropertyName("armor_class_rank_divisor")] public int ArmorClassRankDivisor { get; init; }
    [JsonPropertyName("attack_bonus_rank_divisor")] public int AttackBonusRankDivisor { get; init; }
    [JsonPropertyName("weapon_damage_rank_divisor")] public int WeaponDamageRankDivisor { get; init; }
    [JsonPropertyName("action_threshold_tu")] public int ActionThresholdTu { get; init; }
    [JsonPropertyName("strength")] public int Strength { get; init; }
    [JsonPropertyName("agility")] public int Agility { get; init; }
    [JsonPropertyName("constitution")] public int Constitution { get; init; }
    [JsonPropertyName("intelligence")] public int Intelligence { get; init; }
    [JsonPropertyName("willpower")] public int Willpower { get; init; }
    [JsonPropertyName("perception")] public int Perception { get; init; }
    [JsonPropertyName("resistance_damage_tag")] public string ResistanceDamageTag { get; init; } = "";
    [JsonPropertyName("resistance_kind")] public string ResistanceKind { get; init; } = "";
}
internal sealed class EquipmentSummonLevelScalingImportModel
{
    public int hp_per_rank { get; init; }
    public int armor_class_rank_divisor { get; init; }
    public int attack_bonus_rank_divisor { get; init; }
    public int weapon_damage_rank_divisor { get; init; }
    public int action_threshold_tu { get; init; }
    public int strength { get; init; }
    public int agility { get; init; }
    public int constitution { get; init; }
    public int intelligence { get; init; }
    public int willpower { get; init; }
    public int perception { get; init; }
    public string resistance_damage_tag { get; init; } = "";
    public string resistance_kind { get; init; } = "";
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentSummonLevelScalingImportModel? FromEquipmentSummonLevelScalingDto(EquipmentSummonLevelScalingJsonDto? x) => x == null ? null : new()
    {
        hp_per_rank = x.HpPerRank,
        armor_class_rank_divisor = x.ArmorClassRankDivisor,
        attack_bonus_rank_divisor = x.AttackBonusRankDivisor,
        weapon_damage_rank_divisor = x.WeaponDamageRankDivisor,
        action_threshold_tu = x.ActionThresholdTu,
        strength = x.Strength,
        agility = x.Agility,
        constitution = x.Constitution,
        intelligence = x.Intelligence,
        willpower = x.Willpower,
        perception = x.Perception,
        resistance_damage_tag = x.ResistanceDamageTag,
        resistance_kind = x.ResistanceKind,
    };
    internal static EquipmentSummonLevelScalingJsonDto? ToEquipmentSummonLevelScalingDto(EquipmentSummonLevelScalingImportModel? x) => x == null ? null : new()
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
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentRitualProfileJsonDto
{
    [JsonRequired, JsonPropertyName("ordinary_attack_skill_id")] public string OrdinaryAttackSkillId { get; init; } = "";
    [JsonPropertyName("end_save_ability")] public string EndSaveAbility { get; init; } = "";
    [JsonPropertyName("end_save_dc")] public int EndSaveDc { get; init; }
    [JsonPropertyName("hp_max_penalty")] public int HpMaxPenalty { get; init; }
    [JsonPropertyName("preparation_duration_tu")] public int PreparationDurationTu { get; init; }
    [JsonPropertyName("preparation_max_uses")] public int PreparationMaxUses { get; init; }
    [JsonPropertyName("preparation_cooldown_tu")] public int PreparationCooldownTu { get; init; }
    [JsonPropertyName("preparation_dice_count")] public int PreparationDiceCount { get; init; }
    [JsonPropertyName("preparation_dice_sides")] public int PreparationDiceSides { get; init; }
    [JsonPropertyName("preparation_damage_tag")] public string PreparationDamageTag { get; init; } = "";
    [JsonPropertyName("observation_radius")] public int ObservationRadius { get; init; }
    [JsonPropertyName("see_invisible")] public bool SeeInvisible { get; init; }
    [JsonPropertyName("ignore_magical_darkness")] public bool IgnoreMagicalDarkness { get; init; }
    [JsonPropertyName("underwater_breathing")] public bool UnderwaterBreathing { get; init; }
    [JsonPropertyName("on_hit_status_id")] public string OnHitStatusId { get; init; } = "";
    [JsonPropertyName("on_hit_save_ability")] public string OnHitSaveAbility { get; init; } = "";
    [JsonPropertyName("on_hit_save_dc_bonus")] public int OnHitSaveDcBonus { get; init; }
    [JsonPropertyName("on_hit_status_duration_tu")] public int OnHitStatusDurationTu { get; init; }
    [JsonPropertyName("on_hit_cooldown_tu")] public int OnHitCooldownTu { get; init; }
}
internal sealed class EquipmentRitualProfileImportModel
{
    public string ordinary_attack_skill_id { get; init; } = "";
    public string end_save_ability { get; init; } = "";
    public int end_save_dc { get; init; }
    public int hp_max_penalty { get; init; }
    public int preparation_duration_tu { get; init; }
    public int preparation_max_uses { get; init; }
    public int preparation_cooldown_tu { get; init; }
    public int preparation_dice_count { get; init; }
    public int preparation_dice_sides { get; init; }
    public string preparation_damage_tag { get; init; } = "";
    public int observation_radius { get; init; }
    public bool see_invisible { get; init; }
    public bool ignore_magical_darkness { get; init; }
    public bool underwater_breathing { get; init; }
    public string on_hit_status_id { get; init; } = "";
    public string on_hit_save_ability { get; init; } = "";
    public int on_hit_save_dc_bonus { get; init; }
    public int on_hit_status_duration_tu { get; init; }
    public int on_hit_cooldown_tu { get; init; }
}
internal static partial class EquipmentAbilityImportGraphMapper
{
    internal static EquipmentRitualProfileImportModel? FromEquipmentRitualProfileDto(EquipmentRitualProfileJsonDto? x) => x == null ? null : new()
    {
        ordinary_attack_skill_id = x.OrdinaryAttackSkillId,
        end_save_ability = x.EndSaveAbility,
        end_save_dc = x.EndSaveDc,
        hp_max_penalty = x.HpMaxPenalty,
        preparation_duration_tu = x.PreparationDurationTu,
        preparation_max_uses = x.PreparationMaxUses,
        preparation_cooldown_tu = x.PreparationCooldownTu,
        preparation_dice_count = x.PreparationDiceCount,
        preparation_dice_sides = x.PreparationDiceSides,
        preparation_damage_tag = x.PreparationDamageTag,
        observation_radius = x.ObservationRadius,
        see_invisible = x.SeeInvisible,
        ignore_magical_darkness = x.IgnoreMagicalDarkness,
        underwater_breathing = x.UnderwaterBreathing,
        on_hit_status_id = x.OnHitStatusId,
        on_hit_save_ability = x.OnHitSaveAbility,
        on_hit_save_dc_bonus = x.OnHitSaveDcBonus,
        on_hit_status_duration_tu = x.OnHitStatusDurationTu,
        on_hit_cooldown_tu = x.OnHitCooldownTu,
    };
    internal static EquipmentRitualProfileJsonDto? ToEquipmentRitualProfileDto(EquipmentRitualProfileImportModel? x) => x == null ? null : new()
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
