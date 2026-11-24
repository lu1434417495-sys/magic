#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Gear-set authoring omits keys whose value equals the field default. Omitted keys must still
/// import as that default (not null), and production files must not grow blank keys back.
/// </summary>
public partial class run_content_json_omitted_defaults_regression : LifecycleTestSceneTree
{
    private static readonly IReadOnlyDictionary<string, string[]> OmittedKeysByDomain =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [ItemContentJsonAuthoringDomain.ProductionDirectory] = new[]
            {
                "icon_asset_id", "is_stackable", "crafting_groups", "quest_groups", "trait_ids",
                "trait_roll_groups", "granted_skill_id", "occupied_slot_ids", "equip_requirement",
                "weapon_profile", "max_dex_bonus",
            },
            [TraitContentJsonAuthoringDomain.ProductionDirectory] = new[]
            {
                "categories", "charge_scope", "charge_reset_timing", "highest_roll_compare_key",
                "vision_range", "proficiency_choice_count", "attribute_modifiers",
                "save_advantage_tags", "save_disadvantage_tags", "save_immunity_tags",
                "damage_resistance_entries", "save_bonus_entries", "passive_status_effects",
                "roll_value_schema",
            },
            [GearSetContentJsonAuthoringDomain.ProductionDirectory] = new[]
            {
                "mandatory_member_item_ids", "attribute_modifiers", "granted_trait_ids",
                "value_per_rank",
            },
            [EquipmentAbilityContentJsonAuthoringDomain.ProductionDirectory] = new[]
            {
                "dependencies", "replaces_binding_id", "movement_trails",
                "temporal_progress_modifiers", "cognition_ceiling_modifiers", "world_effects",
                "state_schemas", "weapon_profile_overlays", "fatal_intercepts", "mitigation_auras",
                "activation_status_id", "required_effective_trait_ids",
                "supported_equipment_type_ids", "required_item_tags", "reactions", "granted_actions",
                "projected_effect_categories", "once_scope", "requires_player_confirmation",
                "mitigation_bypass_damage_tags", "mitigation_bypass_tiers", "aggregation",
                "attribute_id", "float_literal", "bool_literal", "string_name_literal",
                "require_source_unit_match", "negate", "groups", "preview_policy",
                "condition_group", "roll_gate", "outcome_table", "availability_conditions",
                "count_bonus_fact", "recovery_dice", "natural_weapon_damage_dice",
            },
        };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var reader = new GodotContentJsonSourceReader();
            AssertItemOmissionImportsDefaults(reader);
            AssertTraitOmissionImportsDefaults(reader);
            AssertGearSetOmissionImportsDefaults(reader);
            AssertEquipmentAbilityOmissionImportsDefaults(reader);
            foreach ((string directory, string[] keys) in OmittedKeysByDomain)
                AssertProductionOmitsBlankKeys(reader, directory, keys);
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected omitted-default exception: {exception}");
        }

        RequestTestExit(_test.Finish("Content JSON omitted defaults regression"));
    }

    private void AssertItemOmissionImportsDefaults(GodotContentJsonSourceReader reader)
    {
        ContentImportBatch<ItemImportModel> batch =
            ItemContentJsonAuthoringDomain.CreateImportDescriptor(
                ItemContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import();
        _test.False(batch.HasErrors, "production items import after omitting blank keys");
        ItemImportModel item = batch.Entries.Single(entry => entry.Import.ItemId == "acc_rusted_gear_cloak").Import;
        _test.Eq(item.IconAssetId, "", "omitted icon_asset_id imports empty");
        _test.False(item.IsStackable, "omitted is_stackable imports false");
        _test.Eq(item.CraftingGroups.Count, 0, "omitted crafting_groups imports empty");
        _test.Eq(item.QuestGroups.Count, 0, "omitted quest_groups imports empty");
        _test.Eq(item.TraitRollGroups.Count, 0, "omitted trait_roll_groups imports empty");
        _test.Eq(item.GrantedSkillId, "", "omitted granted_skill_id imports empty");
        _test.Eq(item.OccupiedSlotIds.Count, 0, "omitted occupied_slot_ids imports empty");
        _test.True(item.EquipRequirement == null, "omitted equip_requirement imports null");
        _test.True(item.WeaponProfile == null, "omitted weapon_profile imports null");
        _test.Eq(item.MaxDexBonus, -1, "omitted max_dex_bonus imports the no-cap sentinel");
    }

    private void AssertTraitOmissionImportsDefaults(GodotContentJsonSourceReader reader)
    {
        ContentImportBatch<TraitImportModel> batch =
            TraitContentJsonAuthoringDomain.CreateImportDescriptor(
                TraitContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import();
        _test.False(batch.HasErrors, "production traits import after omitting blank keys");
        TraitImportModel trait = batch.Entries.Single(entry => entry.Import.TraitId == "equipment.rusted_gear.head").Import;
        _test.Eq(trait.ChargeScope, "none", "omitted charge_scope imports none");
        _test.Eq(trait.ChargeResetTiming, "none", "omitted charge_reset_timing imports none");
        _test.Eq(trait.HighestRollCompareKey, "", "omitted highest_roll_compare_key imports empty");
        _test.Eq(trait.VisionRange, 0, "omitted vision_range imports zero");
        _test.Eq(trait.ProficiencyChoiceCount, 0, "omitted proficiency_choice_count imports zero");
        _test.Eq(trait.AttributeModifiers.Count, 0, "omitted attribute_modifiers imports empty");
        _test.Eq(trait.SaveAdvantageTags.Count, 0, "omitted save_advantage_tags imports empty");
        _test.Eq(trait.DamageResistanceEntries.Count, 0, "omitted damage_resistance_entries imports empty");
        _test.Eq(trait.PassiveStatusEffects.Count, 0, "omitted passive_status_effects imports empty");
        _test.Eq(trait.RollValueSchema.Count, 0, "omitted roll_value_schema imports empty");
    }

    private void AssertGearSetOmissionImportsDefaults(GodotContentJsonSourceReader reader)
    {
        ContentImportBatch<GearSetImportModel> batch =
            GearSetContentJsonAuthoringDomain.CreateImportDescriptor(
                GearSetContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import();
        _test.False(batch.HasErrors, "production gear sets import after omitting blank keys");
        GearSetThresholdImportModel threshold = batch.Entries
            .Single(entry => entry.Import.GearSetId == "rusted_gear_set").Import.Thresholds[0];
        _test.Eq(threshold.MandatoryMemberItemIds.Count, 0, "omitted mandatory_member_item_ids imports empty");
        _test.Eq(threshold.AttributeModifiers.Count, 0, "omitted threshold attribute_modifiers imports empty");
    }

    private void AssertEquipmentAbilityOmissionImportsDefaults(GodotContentJsonSourceReader reader)
    {
        ContentImportBatch<EquipmentAbilityContentPackImportModel> batch =
            EquipmentAbilityContentJsonAuthoringDomain.CreateImportDescriptor(
                EquipmentAbilityContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import();
        _test.False(batch.HasErrors, "production equipment abilities import after omitting blank keys");
        var binding = batch.Entries
            .SelectMany(entry => entry.Import.bindings)
            .Single(value => value.binding_id == "binding.equipment.rusted_gear.head");
        _test.Eq(binding.replaces_binding_id, "", "omitted replaces_binding_id imports empty");
        _test.Eq(binding.activation_status_id, "", "omitted activation_status_id imports empty");
        _test.Eq(binding.reactions.Count, 0, "omitted reactions imports empty");
        _test.Eq(binding.granted_actions.Count, 0, "omitted granted_actions imports empty");
        _test.Eq(binding.movement_trails.Count, 0, "omitted movement_trails imports empty");
        _test.Eq(binding.world_effects.Count, 0, "omitted world_effects imports empty");
    }

    private void AssertProductionOmitsBlankKeys(
        GodotContentJsonSourceReader reader,
        string directory,
        IReadOnlyCollection<string> omittedKeys
    )
    {
        var keys = new HashSet<string>(omittedKeys, StringComparer.Ordinal);
        foreach (ContentJsonSourceText source in reader.ReadUtf8Documents(directory))
        {
            using JsonDocument document = JsonDocument.Parse(source.Utf8Json);
            var blanks = new List<string>();
            foreach (JsonElement entry in document.RootElement.GetProperty("entries").EnumerateArray())
                CollectBlankKeys(entry, keys, blanks);
            _test.Eq(blanks.Count, 0, $"{source.FilePath} omits blank keys: {string.Join(", ", blanks.Distinct().Take(8))}");
        }
    }

    private static void CollectBlankKeys(JsonElement node, HashSet<string> keys, List<string> blanks)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in node.EnumerateArray())
                CollectBlankKeys(item, keys, blanks);
            return;
        }
        if (node.ValueKind != JsonValueKind.Object)
            return;
        foreach (JsonProperty property in node.EnumerateObject())
        {
            if (keys.Contains(property.Name) && IsDefaultValue(property.Name, property.Value))
                blanks.Add(property.Name);
            CollectBlankKeys(property.Value, keys, blanks);
        }
    }

    private static bool IsDefaultValue(string key, JsonElement value) =>
        key switch
        {
            "max_dex_bonus" => value.ValueKind == JsonValueKind.Number && value.GetInt32() == -1,
            "charge_scope" or "charge_reset_timing" => value.ValueKind == JsonValueKind.String && value.GetString() == "none",
            _ => value.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.False => true,
                JsonValueKind.String => value.GetString() == "",
                JsonValueKind.Number => value.GetDouble() == 0,
                JsonValueKind.Array => value.GetArrayLength() == 0,
                _ => false,
            },
        };
}
