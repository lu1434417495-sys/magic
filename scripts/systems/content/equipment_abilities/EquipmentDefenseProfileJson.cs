#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
[ContentJsonSchemaClosedKind(typeof(EquipmentDefenseProfileClosedKindSchemaSpec))]
internal sealed class EquipmentDefenseProfileJsonDto
{
    [JsonPropertyName("profile_id"), JsonRequired]
    public string ProfileId { get; init; } = "";

    [JsonPropertyName("replacement_group_id"), JsonRequired]
    public string ReplacementGroupId { get; init; } = "";

    [JsonPropertyName("replacement_priority")]
    public int ReplacementPriority { get; init; }

    [JsonPropertyName("kind"), JsonRequired]
    public string Kind { get; init; } = "";

    [JsonPropertyName("payload"), JsonRequired]
    public object Payload { get; init; } = null!;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentAdjacentArmorClassDefenseJsonDto
{
    [JsonPropertyName("team_filter"), JsonRequired]
    public string TeamFilter { get; init; } = "";
    [JsonPropertyName("radius"), JsonRequired]
    public int Radius { get; init; }
    [JsonPropertyName("min_unit_count"), JsonRequired]
    public int MinUnitCount { get; init; }
    [JsonPropertyName("max_unit_count"), JsonRequired]
    public int MaxUnitCount { get; init; }
    [JsonPropertyName("bonus_per_unit"), JsonRequired]
    public int BonusPerUnit { get; init; }
    [JsonPropertyName("maximum_bonus"), JsonRequired]
    public int MaximumBonus { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentRangedWeaponArmorClassDefenseJsonDto
{
    [JsonPropertyName("armor_class_bonus"), JsonRequired]
    public int ArmorClassBonus { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentStationaryDefenseJsonDto
{
    [JsonPropertyName("armor_class_bonus"), JsonRequired]
    public int ArmorClassBonus { get; init; }
    [JsonPropertyName("forced_move_immune")]
    public bool ForcedMoveImmune { get; init; }
    [JsonPropertyName("prone_immune")]
    public bool ProneImmune { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentControlImmunityDefenseJsonDto
{
    [JsonPropertyName("forced_move_immune"), JsonRequired]
    public bool ForcedMoveImmune { get; init; }
    [JsonPropertyName("prone_immune"), JsonRequired]
    public bool ProneImmune { get; init; }
    [JsonPropertyName("shove_only")]
    public bool ShoveOnly { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentControlSaveBonusDefenseJsonDto
{
    [JsonPropertyName("bonus"), JsonRequired]
    public int Bonus { get; init; }
    [JsonPropertyName("forced_move")]
    public bool ForcedMove { get; init; }
    [JsonPropertyName("prone"), JsonRequired]
    public bool Prone { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentCriticalDowngradeDefenseJsonDto
{
    [JsonPropertyName("chance_basis_points"), JsonRequired]
    public int ChanceBasisPoints { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentPreparedGuardDefenseJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("self_reduction_basis_points"), JsonRequired]
    public int SelfReductionBasisPoints { get; init; }
    [JsonPropertyName("ally_reduction_basis_points")]
    public int AllyReductionBasisPoints { get; init; }
    [JsonPropertyName("ally_radius")]
    public int AllyRadius { get; init; }
    [JsonPropertyName("max_allies")]
    public int MaxAllies { get; init; }
    [JsonPropertyName("front_only")]
    public bool FrontOnly { get; init; }
    [JsonPropertyName("melee_only")]
    public bool MeleeOnly { get; init; }
    [JsonPropertyName("opportunity_group_id"), JsonRequired]
    public string OpportunityGroupId { get; init; } = "";
    [JsonPropertyName("cooldown_tu")]
    public int CooldownTu { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentFortressFormDefenseJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("aura_replacement_group_id"), JsonRequired]
    public string AuraReplacementGroupId { get; init; } = "";
    [JsonPropertyName("duration_tu"), JsonRequired]
    public int DurationTu { get; init; }
    [JsonPropertyName("aura_radius"), JsonRequired]
    public int AuraRadius { get; init; }
    [JsonPropertyName("ally_armor_class_bonus"), JsonRequired]
    public int AllyArmorClassBonus { get; init; }
    [JsonPropertyName("forced_move_immune"), JsonRequired]
    public bool ForcedMoveImmune { get; init; }
    [JsonPropertyName("prone_immune"), JsonRequired]
    public bool ProneImmune { get; init; }
    [JsonPropertyName("auto_guard_interval_tu"), JsonRequired]
    public int AutoGuardIntervalTu { get; init; }
    [JsonPropertyName("self_reduction_basis_points"), JsonRequired]
    public int SelfReductionBasisPoints { get; init; }
    [JsonPropertyName("ally_reduction_basis_points"), JsonRequired]
    public int AllyReductionBasisPoints { get; init; }
    [JsonPropertyName("max_allies"), JsonRequired]
    public int MaxAllies { get; init; }
    [JsonPropertyName("front_only"), JsonRequired]
    public bool FrontOnly { get; init; }
    [JsonPropertyName("critical_downgrade_chance_basis_points"), JsonRequired]
    public int CriticalDowngradeChanceBasisPoints { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentCoverInterceptionDefenseJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("target_radius"), JsonRequired]
    public int TargetRadius { get; init; }
    [JsonPropertyName("cancel_direct_hit"), JsonRequired]
    public bool CancelDirectHit { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentDamageRedirectDefenseJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("target_radius"), JsonRequired]
    public int TargetRadius { get; init; }
    [JsonPropertyName("attack_bonus_on_hp_loss"), JsonRequired]
    public int AttackBonusOnHpLoss { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporaryAllyDefenseJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("status_id"), JsonRequired]
    public string StatusId { get; init; } = "";
    [JsonPropertyName("radius"), JsonRequired]
    public int Radius { get; init; }
    [JsonPropertyName("duration_tu"), JsonRequired]
    public int DurationTu { get; init; }
    [JsonPropertyName("armor_class_bonus"), JsonRequired]
    public int ArmorClassBonus { get; init; }
    [JsonPropertyName("forced_move_immune"), JsonRequired]
    public bool ForcedMoveImmune { get; init; }
    [JsonPropertyName("prone_immune")]
    public bool ProneImmune { get; init; }
    [JsonPropertyName("shove_only"), JsonRequired]
    public bool ShoveOnly { get; init; }
    [JsonPropertyName("include_source")]
    public bool IncludeSource { get; init; }
    [JsonPropertyName("single_target")]
    public bool SingleTarget { get; init; }
    [JsonPropertyName("source_bound")]
    public bool SourceBound { get; init; }
    [JsonPropertyName("clear_status_ids")]
    public IReadOnlyList<string> ClearStatusIds { get; set; } = Array.Empty<string>();
    [JsonPropertyName("status_immunity_ids")]
    public IReadOnlyList<string> StatusImmunityIds { get; set; } = Array.Empty<string>();
    [JsonPropertyName("movement_capacity_bonus")]
    public int MovementCapacityBonus { get; init; }
    [JsonPropertyName("opportunity_attack_immunity")]
    public bool OpportunityAttackImmunity { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentTemporaryAllyRallyJsonDto
{
    [JsonPropertyName("activation_skill_id"), JsonRequired]
    public string ActivationSkillId { get; init; } = "";
    [JsonPropertyName("status_id"), JsonRequired]
    public string StatusId { get; init; } = "";
    [JsonPropertyName("radius"), JsonRequired]
    public int Radius { get; init; }
    [JsonPropertyName("duration_tu"), JsonRequired]
    public int DurationTu { get; init; }
    [JsonPropertyName("attack_bonus"), JsonRequired]
    public int AttackBonus { get; init; }
    [JsonPropertyName("save_bonus"), JsonRequired]
    public int SaveBonus { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class EquipmentLowHpRecoveryDefenseJsonDto
{
    [JsonPropertyName("threshold_percent"), JsonRequired]
    public int ThresholdPercent { get; init; }
    [JsonPropertyName("recovery_dice"), JsonRequired]
    public DiceExpressionJsonDto RecoveryDice { get; init; } = null!;
    [JsonPropertyName("usage_period_kind"), JsonRequired]
    public string UsagePeriodKind { get; init; } = "";
    [JsonPropertyName("max_uses_per_period"), JsonRequired]
    public int MaxUsesPerPeriod { get; init; }
    [JsonPropertyName("usage_key"), JsonRequired]
    public string UsageKey { get; init; } = "";
    [JsonPropertyName("external_positive_damage_only"), JsonRequired]
    public bool ExternalPositiveDamageOnly { get; init; }
    [JsonPropertyName("require_surviving"), JsonRequired]
    public bool RequireSurviving { get; init; }
}

internal abstract class EquipmentDefenseProfileImportModel
{
    internal string profile_id { get; init; } = "";
    internal string replacement_group_id { get; init; } = "";
    internal int replacement_priority { get; init; }
}

internal sealed class EquipmentAdjacentArmorClassDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal string team_filter { get; init; } = "";
    internal int radius { get; init; }
    internal int min_unit_count { get; init; }
    internal int max_unit_count { get; init; }
    internal int bonus_per_unit { get; init; }
    internal int maximum_bonus { get; init; }
}

internal sealed class EquipmentRangedWeaponArmorClassDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal int armor_class_bonus { get; init; }
}

internal sealed class EquipmentStationaryDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal int armor_class_bonus { get; init; }
    internal bool forced_move_immune { get; init; }
    internal bool prone_immune { get; init; }
}

internal sealed class EquipmentControlImmunityDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal bool forced_move_immune { get; init; }
    internal bool prone_immune { get; init; }
    internal bool shove_only { get; init; }
}

internal sealed class EquipmentControlSaveBonusDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal int bonus { get; init; }
    internal bool forced_move { get; init; }
    internal bool prone { get; init; }
}

internal sealed class EquipmentCriticalDowngradeDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal int chance_basis_points { get; init; }
}

internal sealed class EquipmentPreparedGuardDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal int self_reduction_basis_points { get; init; }
    internal int ally_reduction_basis_points { get; init; }
    internal int ally_radius { get; init; }
    internal int max_allies { get; init; }
    internal bool front_only { get; init; }
    internal bool melee_only { get; init; }
    internal string opportunity_group_id { get; init; } = "";
    internal int cooldown_tu { get; init; }
}

internal sealed class EquipmentFortressFormDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal string aura_replacement_group_id { get; init; } = "";
    internal int duration_tu { get; init; }
    internal int aura_radius { get; init; }
    internal int ally_armor_class_bonus { get; init; }
    internal bool forced_move_immune { get; init; }
    internal bool prone_immune { get; init; }
    internal int auto_guard_interval_tu { get; init; }
    internal int self_reduction_basis_points { get; init; }
    internal int ally_reduction_basis_points { get; init; }
    internal int max_allies { get; init; }
    internal bool front_only { get; init; }
    internal int critical_downgrade_chance_basis_points { get; init; }
}

internal sealed class EquipmentCoverInterceptionDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal int target_radius { get; init; }
    internal bool cancel_direct_hit { get; init; }
}

internal sealed class EquipmentDamageRedirectDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal int target_radius { get; init; }
    internal int attack_bonus_on_hp_loss { get; init; }
}

internal sealed class EquipmentTemporaryAllyDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal string status_id { get; init; } = "";
    internal int radius { get; init; }
    internal int duration_tu { get; init; }
    internal int armor_class_bonus { get; init; }
    internal bool forced_move_immune { get; init; }
    internal bool prone_immune { get; init; }
    internal bool shove_only { get; init; }
    internal bool include_source { get; init; }
    internal bool single_target { get; init; }
    internal bool source_bound { get; init; }
    internal IReadOnlyList<string> clear_status_ids { get; init; } = Array.Empty<string>();
    internal IReadOnlyList<string> status_immunity_ids { get; init; } = Array.Empty<string>();
    internal int movement_capacity_bonus { get; init; }
    internal bool opportunity_attack_immunity { get; init; }
}

internal sealed class EquipmentTemporaryAllyRallyImportModel : EquipmentDefenseProfileImportModel
{
    internal string activation_skill_id { get; init; } = "";
    internal string status_id { get; init; } = "";
    internal int radius { get; init; }
    internal int duration_tu { get; init; }
    internal int attack_bonus { get; init; }
    internal int save_bonus { get; init; }
}

internal sealed class EquipmentLowHpRecoveryDefenseImportModel : EquipmentDefenseProfileImportModel
{
    internal int threshold_percent { get; init; }
    internal DiceExpressionImportModel recovery_dice { get; init; } = null!;
    internal string usage_period_kind { get; init; } = "";
    internal int max_uses_per_period { get; init; }
    internal string usage_key { get; init; } = "";
    internal bool external_positive_damage_only { get; init; }
    internal bool require_surviving { get; init; }
}

internal static class EquipmentDefenseProfileKindCatalog
{
    internal const string AdjacentArmorClass = "adjacent_armor_class";
    internal const string RangedWeaponArmorClass = "ranged_weapon_armor_class";
    internal const string StationaryDefense = "stationary_defense";
    internal const string ControlImmunity = "control_immunity";
    internal const string ControlSaveBonus = "control_save_bonus";
    internal const string CriticalDowngrade = "critical_downgrade";
    internal const string PreparedGuard = "prepared_guard";
    internal const string FortressForm = "fortress_form";
    internal const string CoverInterception = "cover_interception";
    internal const string DamageRedirect = "damage_redirect";
    internal const string TemporaryAllyDefense = "temporary_ally_defense";
    internal const string TemporaryAllyRally = "temporary_ally_rally";
    internal const string LowHpRecovery = "low_hp_recovery";

    internal static IReadOnlyList<ContentJsonSchemaClosedKindBranch> SchemaBranches { get; } =
        new ReadOnlyCollection<ContentJsonSchemaClosedKindBranch>(new[]
        {
            new ContentJsonSchemaClosedKindBranch(AdjacentArmorClass, typeof(EquipmentAdjacentArmorClassDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(RangedWeaponArmorClass, typeof(EquipmentRangedWeaponArmorClassDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(StationaryDefense, typeof(EquipmentStationaryDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(ControlImmunity, typeof(EquipmentControlImmunityDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(ControlSaveBonus, typeof(EquipmentControlSaveBonusDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(CriticalDowngrade, typeof(EquipmentCriticalDowngradeDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(PreparedGuard, typeof(EquipmentPreparedGuardDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(FortressForm, typeof(EquipmentFortressFormDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(CoverInterception, typeof(EquipmentCoverInterceptionDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(DamageRedirect, typeof(EquipmentDamageRedirectDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(TemporaryAllyDefense, typeof(EquipmentTemporaryAllyDefenseJsonDto)),
            new ContentJsonSchemaClosedKindBranch(TemporaryAllyRally, typeof(EquipmentTemporaryAllyRallyJsonDto)),
            new ContentJsonSchemaClosedKindBranch(LowHpRecovery, typeof(EquipmentLowHpRecoveryDefenseJsonDto)),
        });
}

internal sealed class EquipmentDefenseProfileClosedKindSchemaSpec : IContentJsonSchemaClosedKindSpec
{
    public string DiscriminatorPropertyName => "kind";
    public string PayloadPropertyName => "payload";
    public IReadOnlyList<ContentJsonSchemaClosedKindBranch> Branches =>
        EquipmentDefenseProfileKindCatalog.SchemaBranches;
}

internal static partial class EquipmentAbilityImportGraphMapper
{
    private static EquipmentDefenseProfileImportModel FromDto(
        EquipmentDefenseProfileJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        if (value.Payload is not JsonElement payload || payload.ValueKind != JsonValueKind.Object)
        {
            AddDefensePayloadDiagnostic(context, pointer, diagnostics, "Payload must be an object.");
            return InvalidDefense(value);
        }

        try
        {
            return value.Kind switch
            {
                EquipmentDefenseProfileKindCatalog.AdjacentArmorClass =>
                    MapAdjacent(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentAdjacentArmorClassDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.RangedWeaponArmorClass =>
                    MapRangedWeaponArmorClass(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentRangedWeaponArmorClassDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.StationaryDefense =>
                    MapStationary(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentStationaryDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.ControlImmunity =>
                    MapControlImmunity(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentControlImmunityDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.ControlSaveBonus =>
                    MapControlSave(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentControlSaveBonusDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.CriticalDowngrade =>
                    MapCritical(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentCriticalDowngradeDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.PreparedGuard =>
                    MapPreparedGuard(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentPreparedGuardDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.FortressForm =>
                    MapFortressForm(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentFortressFormDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.CoverInterception =>
                    MapCover(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentCoverInterceptionDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.DamageRedirect =>
                    MapRedirect(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentDamageRedirectDefenseJsonDto)),
                EquipmentDefenseProfileKindCatalog.TemporaryAllyDefense =>
                    MapTemporaryAllyDefense(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentTemporaryAllyDefenseJsonDto), payload),
                EquipmentDefenseProfileKindCatalog.TemporaryAllyRally =>
                    MapTemporaryAllyRally(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentTemporaryAllyRallyJsonDto)),
                EquipmentDefenseProfileKindCatalog.LowHpRecovery =>
                    MapLowHpRecovery(value, payload.Deserialize(EquipmentAbilityJsonSerializerContext.Default.EquipmentLowHpRecoveryDefenseJsonDto), context, $"{pointer}/payload", diagnostics),
                _ => UnknownDefense(value, context, pointer, diagnostics),
            };
        }
        catch (JsonException exception)
        {
            AddDefensePayloadDiagnostic(
                context,
                pointer,
                diagnostics,
                $"Payload does not match the strict DTO registered for its kind. {exception.Path}: {exception.Message}"
            );
            return InvalidDefense(value);
        }
    }

    private static EquipmentDefenseProfileJsonDto ToDto(EquipmentDefenseProfileImportModel value) =>
        value switch
        {
            EquipmentAdjacentArmorClassDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.AdjacentArmorClass,
                JsonSerializer.SerializeToElement(new EquipmentAdjacentArmorClassDefenseJsonDto { TeamFilter = v.team_filter, Radius = v.radius, MinUnitCount = v.min_unit_count, MaxUnitCount = v.max_unit_count, BonusPerUnit = v.bonus_per_unit, MaximumBonus = v.maximum_bonus }, EquipmentAbilityJsonSerializerContext.Default.EquipmentAdjacentArmorClassDefenseJsonDto)),
            EquipmentRangedWeaponArmorClassDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.RangedWeaponArmorClass,
                JsonSerializer.SerializeToElement(new EquipmentRangedWeaponArmorClassDefenseJsonDto { ArmorClassBonus = v.armor_class_bonus }, EquipmentAbilityJsonSerializerContext.Default.EquipmentRangedWeaponArmorClassDefenseJsonDto)),
            EquipmentStationaryDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.StationaryDefense,
                JsonSerializer.SerializeToElement(new EquipmentStationaryDefenseJsonDto { ArmorClassBonus = v.armor_class_bonus, ForcedMoveImmune = v.forced_move_immune, ProneImmune = v.prone_immune }, EquipmentAbilityJsonSerializerContext.Default.EquipmentStationaryDefenseJsonDto)),
            EquipmentControlImmunityDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.ControlImmunity,
                JsonSerializer.SerializeToElement(new EquipmentControlImmunityDefenseJsonDto { ForcedMoveImmune = v.forced_move_immune, ProneImmune = v.prone_immune, ShoveOnly = v.shove_only }, EquipmentAbilityJsonSerializerContext.Default.EquipmentControlImmunityDefenseJsonDto)),
            EquipmentControlSaveBonusDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.ControlSaveBonus,
                JsonSerializer.SerializeToElement(new EquipmentControlSaveBonusDefenseJsonDto { Bonus = v.bonus, ForcedMove = v.forced_move, Prone = v.prone }, EquipmentAbilityJsonSerializerContext.Default.EquipmentControlSaveBonusDefenseJsonDto)),
            EquipmentCriticalDowngradeDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.CriticalDowngrade,
                JsonSerializer.SerializeToElement(new EquipmentCriticalDowngradeDefenseJsonDto { ChanceBasisPoints = v.chance_basis_points }, EquipmentAbilityJsonSerializerContext.Default.EquipmentCriticalDowngradeDefenseJsonDto)),
            EquipmentPreparedGuardDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.PreparedGuard,
                JsonSerializer.SerializeToElement(new EquipmentPreparedGuardDefenseJsonDto { ActivationSkillId = v.activation_skill_id, SelfReductionBasisPoints = v.self_reduction_basis_points, AllyReductionBasisPoints = v.ally_reduction_basis_points, AllyRadius = v.ally_radius, MaxAllies = v.max_allies, FrontOnly = v.front_only, MeleeOnly = v.melee_only, OpportunityGroupId = v.opportunity_group_id, CooldownTu = v.cooldown_tu }, EquipmentAbilityJsonSerializerContext.Default.EquipmentPreparedGuardDefenseJsonDto)),
            EquipmentFortressFormDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.FortressForm,
                JsonSerializer.SerializeToElement(new EquipmentFortressFormDefenseJsonDto { ActivationSkillId = v.activation_skill_id, AuraReplacementGroupId = v.aura_replacement_group_id, DurationTu = v.duration_tu, AuraRadius = v.aura_radius, AllyArmorClassBonus = v.ally_armor_class_bonus, ForcedMoveImmune = v.forced_move_immune, ProneImmune = v.prone_immune, AutoGuardIntervalTu = v.auto_guard_interval_tu, SelfReductionBasisPoints = v.self_reduction_basis_points, AllyReductionBasisPoints = v.ally_reduction_basis_points, MaxAllies = v.max_allies, FrontOnly = v.front_only, CriticalDowngradeChanceBasisPoints = v.critical_downgrade_chance_basis_points }, EquipmentAbilityJsonSerializerContext.Default.EquipmentFortressFormDefenseJsonDto)),
            EquipmentCoverInterceptionDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.CoverInterception,
                JsonSerializer.SerializeToElement(new EquipmentCoverInterceptionDefenseJsonDto { ActivationSkillId = v.activation_skill_id, TargetRadius = v.target_radius, CancelDirectHit = v.cancel_direct_hit }, EquipmentAbilityJsonSerializerContext.Default.EquipmentCoverInterceptionDefenseJsonDto)),
            EquipmentDamageRedirectDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.DamageRedirect,
                JsonSerializer.SerializeToElement(new EquipmentDamageRedirectDefenseJsonDto { ActivationSkillId = v.activation_skill_id, TargetRadius = v.target_radius, AttackBonusOnHpLoss = v.attack_bonus_on_hp_loss }, EquipmentAbilityJsonSerializerContext.Default.EquipmentDamageRedirectDefenseJsonDto)),
            EquipmentTemporaryAllyDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.TemporaryAllyDefense,
                JsonSerializer.SerializeToElement(new EquipmentTemporaryAllyDefenseJsonDto
                {
                    ActivationSkillId = v.activation_skill_id, StatusId = v.status_id, Radius = v.radius,
                    DurationTu = v.duration_tu, ArmorClassBonus = v.armor_class_bonus,
                    ForcedMoveImmune = v.forced_move_immune, ProneImmune = v.prone_immune, ShoveOnly = v.shove_only,
                    IncludeSource = v.include_source, SingleTarget = v.single_target, SourceBound = v.source_bound,
                    ClearStatusIds = MapStringNamesToText(v.clear_status_ids), StatusImmunityIds = MapStringNamesToText(v.status_immunity_ids),
                    MovementCapacityBonus = v.movement_capacity_bonus, OpportunityAttackImmunity = v.opportunity_attack_immunity,
                }, EquipmentAbilityJsonSerializerContext.Default.EquipmentTemporaryAllyDefenseJsonDto)),
            EquipmentTemporaryAllyRallyImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.TemporaryAllyRally,
                JsonSerializer.SerializeToElement(new EquipmentTemporaryAllyRallyJsonDto { ActivationSkillId = v.activation_skill_id, StatusId = v.status_id, Radius = v.radius, DurationTu = v.duration_tu, AttackBonus = v.attack_bonus, SaveBonus = v.save_bonus }, EquipmentAbilityJsonSerializerContext.Default.EquipmentTemporaryAllyRallyJsonDto)),
            EquipmentLowHpRecoveryDefenseImportModel v => Wrap(value, EquipmentDefenseProfileKindCatalog.LowHpRecovery,
                JsonSerializer.SerializeToElement(new EquipmentLowHpRecoveryDefenseJsonDto { ThresholdPercent = v.threshold_percent, RecoveryDice = ToDto(v.recovery_dice), UsagePeriodKind = v.usage_period_kind, MaxUsesPerPeriod = v.max_uses_per_period, UsageKey = v.usage_key, ExternalPositiveDamageOnly = v.external_positive_damage_only, RequireSurviving = v.require_surviving }, EquipmentAbilityJsonSerializerContext.Default.EquipmentLowHpRecoveryDefenseJsonDto)),
            _ => throw new InvalidOperationException("Unknown equipment defense profile import type."),
        };

    private static EquipmentDefenseProfileJsonDto Wrap(EquipmentDefenseProfileImportModel value, string kind, JsonElement payload) => new()
    {
        ProfileId = value.profile_id,
        ReplacementGroupId = value.replacement_group_id,
        ReplacementPriority = value.replacement_priority,
        Kind = kind,
        Payload = payload,
    };

    private static EquipmentDefenseProfileImportModel UnknownDefense(
        EquipmentDefenseProfileJsonDto value,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    )
    {
        diagnostics.Add(new ContentJsonDiagnostic(
            EquipmentAbilityJsonImportRules.UnknownKind,
            "Defense profile kind is not registered.",
            context.SourceLabel,
            $"{pointer}/kind",
            Actual: value.Kind ?? ""
        ));
        return InvalidDefense(value);
    }

    private static void AddDefensePayloadDiagnostic(JsonContentEntryContext context, string pointer,
        List<ContentJsonDiagnostic> diagnostics, string message) =>
        diagnostics.Add(new ContentJsonDiagnostic(EquipmentAbilityJsonImportRules.InvalidPayload, message,
            context.SourceLabel, $"{pointer}/payload"));

    private static EquipmentDefenseProfileImportModel InvalidDefense(EquipmentDefenseProfileJsonDto value) =>
        new EquipmentCriticalDowngradeDefenseImportModel
        {
            profile_id = value.ProfileId ?? "",
            replacement_group_id = value.ReplacementGroupId ?? "",
            replacement_priority = value.ReplacementPriority,
        };

    private static EquipmentAdjacentArmorClassDefenseImportModel MapAdjacent(EquipmentDefenseProfileJsonDto v, EquipmentAdjacentArmorClassDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentAdjacentArmorClassDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, team_filter = p.TeamFilter ?? "", radius = p.Radius, min_unit_count = p.MinUnitCount, max_unit_count = p.MaxUnitCount, bonus_per_unit = p.BonusPerUnit, maximum_bonus = p.MaximumBonus };
    private static EquipmentRangedWeaponArmorClassDefenseImportModel MapRangedWeaponArmorClass(EquipmentDefenseProfileJsonDto v, EquipmentRangedWeaponArmorClassDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentRangedWeaponArmorClassDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, armor_class_bonus = p.ArmorClassBonus };
    private static EquipmentStationaryDefenseImportModel MapStationary(EquipmentDefenseProfileJsonDto v, EquipmentStationaryDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentStationaryDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, armor_class_bonus = p.ArmorClassBonus, forced_move_immune = p.ForcedMoveImmune, prone_immune = p.ProneImmune };
    private static EquipmentControlImmunityDefenseImportModel MapControlImmunity(EquipmentDefenseProfileJsonDto v, EquipmentControlImmunityDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentControlImmunityDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, forced_move_immune = p.ForcedMoveImmune, prone_immune = p.ProneImmune, shove_only = p.ShoveOnly };
    private static EquipmentControlSaveBonusDefenseImportModel MapControlSave(EquipmentDefenseProfileJsonDto v, EquipmentControlSaveBonusDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentControlSaveBonusDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, bonus = p.Bonus, forced_move = p.ForcedMove, prone = p.Prone };
    private static EquipmentCriticalDowngradeDefenseImportModel MapCritical(EquipmentDefenseProfileJsonDto v, EquipmentCriticalDowngradeDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentCriticalDowngradeDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, chance_basis_points = p.ChanceBasisPoints };
    private static EquipmentPreparedGuardDefenseImportModel MapPreparedGuard(EquipmentDefenseProfileJsonDto v, EquipmentPreparedGuardDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentPreparedGuardDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, activation_skill_id = p.ActivationSkillId ?? "", self_reduction_basis_points = p.SelfReductionBasisPoints, ally_reduction_basis_points = p.AllyReductionBasisPoints, ally_radius = p.AllyRadius, max_allies = p.MaxAllies, front_only = p.FrontOnly, melee_only = p.MeleeOnly, opportunity_group_id = p.OpportunityGroupId ?? "", cooldown_tu = p.CooldownTu };
    private static EquipmentFortressFormDefenseImportModel MapFortressForm(EquipmentDefenseProfileJsonDto v, EquipmentFortressFormDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentFortressFormDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, activation_skill_id = p.ActivationSkillId ?? "", aura_replacement_group_id = p.AuraReplacementGroupId ?? "", duration_tu = p.DurationTu, aura_radius = p.AuraRadius, ally_armor_class_bonus = p.AllyArmorClassBonus, forced_move_immune = p.ForcedMoveImmune, prone_immune = p.ProneImmune, auto_guard_interval_tu = p.AutoGuardIntervalTu, self_reduction_basis_points = p.SelfReductionBasisPoints, ally_reduction_basis_points = p.AllyReductionBasisPoints, max_allies = p.MaxAllies, front_only = p.FrontOnly, critical_downgrade_chance_basis_points = p.CriticalDowngradeChanceBasisPoints };
    private static EquipmentCoverInterceptionDefenseImportModel MapCover(EquipmentDefenseProfileJsonDto v, EquipmentCoverInterceptionDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentCoverInterceptionDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, activation_skill_id = p.ActivationSkillId ?? "", target_radius = p.TargetRadius, cancel_direct_hit = p.CancelDirectHit };
    private static EquipmentDamageRedirectDefenseImportModel MapRedirect(EquipmentDefenseProfileJsonDto v, EquipmentDamageRedirectDefenseJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentDamageRedirectDefenseImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, activation_skill_id = p.ActivationSkillId ?? "", target_radius = p.TargetRadius, attack_bonus_on_hp_loss = p.AttackBonusOnHpLoss };
    private static EquipmentTemporaryAllyDefenseImportModel MapTemporaryAllyDefense(
        EquipmentDefenseProfileJsonDto v, EquipmentTemporaryAllyDefenseJsonDto? p, JsonElement payload) =>
        p == null
            || (payload.TryGetProperty("clear_status_ids", out var clearStatuses) && clearStatuses.ValueKind == JsonValueKind.Null)
            || (payload.TryGetProperty("status_immunity_ids", out var immuneStatuses) && immuneStatuses.ValueKind == JsonValueKind.Null)
            ? throw new JsonException("Payload and status ID lists must not be null.") : new EquipmentTemporaryAllyDefenseImportModel
        {
            profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "",
            replacement_priority = v.ReplacementPriority, activation_skill_id = p.ActivationSkillId ?? "",
            status_id = p.StatusId ?? "", radius = p.Radius, duration_tu = p.DurationTu,
            armor_class_bonus = p.ArmorClassBonus, forced_move_immune = p.ForcedMoveImmune,
            prone_immune = p.ProneImmune, shove_only = p.ShoveOnly,
            include_source = p.IncludeSource, single_target = p.SingleTarget, source_bound = p.SourceBound,
            clear_status_ids = MapStringNames(p.ClearStatusIds), status_immunity_ids = MapStringNames(p.StatusImmunityIds),
            movement_capacity_bonus = p.MovementCapacityBonus, opportunity_attack_immunity = p.OpportunityAttackImmunity,
        };
    private static EquipmentTemporaryAllyRallyImportModel MapTemporaryAllyRally(EquipmentDefenseProfileJsonDto v, EquipmentTemporaryAllyRallyJsonDto? p) =>
        p == null ? throw new JsonException("Payload is null.") : new EquipmentTemporaryAllyRallyImportModel { profile_id = v.ProfileId ?? "", replacement_group_id = v.ReplacementGroupId ?? "", replacement_priority = v.ReplacementPriority, activation_skill_id = p.ActivationSkillId ?? "", status_id = p.StatusId ?? "", radius = p.Radius, duration_tu = p.DurationTu, attack_bonus = p.AttackBonus, save_bonus = p.SaveBonus };
    private static EquipmentLowHpRecoveryDefenseImportModel MapLowHpRecovery(
        EquipmentDefenseProfileJsonDto v,
        EquipmentLowHpRecoveryDefenseJsonDto? p,
        JsonContentEntryContext context,
        string pointer,
        List<ContentJsonDiagnostic> diagnostics
    ) => p == null
        ? throw new JsonException("Payload is null.")
        : new EquipmentLowHpRecoveryDefenseImportModel
        {
            profile_id = v.ProfileId ?? "",
            replacement_group_id = v.ReplacementGroupId ?? "",
            replacement_priority = v.ReplacementPriority,
            threshold_percent = p.ThresholdPercent,
            recovery_dice = p.RecoveryDice == null ? null! : FromDto(p.RecoveryDice, context, $"{pointer}/recovery_dice", diagnostics),
            usage_period_kind = p.UsagePeriodKind ?? "",
            max_uses_per_period = p.MaxUsesPerPeriod,
            usage_key = p.UsageKey ?? "",
            external_positive_damage_only = p.ExternalPositiveDamageOnly,
            require_surviving = p.RequireSurviving,
        };
}
