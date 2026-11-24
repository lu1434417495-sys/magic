using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_spell_preparation_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestStrictJsonProjection();
            TestIncompleteAndInvalidGroupsFailClosed();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment spell preparation schema regression"));
    }

    private void TestStrictJsonProjection()
    {
        var pack = Pack(new EquipmentSpellModifierImportModel
        {
            modifier_id = "prepared", prepared_mp_cost_reduction_percent = 50,
            prepared_max_uses_per_battle = 2, prepared_usage_key = "prepared-spell",
            completed_paid_spell_temporary_hp_amount = 25,
            completed_paid_spell_temporary_hp_duration_tu = 180,
            completed_paid_spell_temporary_hp_max_uses_per_battle = 1,
            completed_paid_spell_temporary_hp_usage_key = "completed-spell",
        });
        using var registry = new EquipmentAbilityContentRegistry();
        string json = EquipmentAbilityImportCanonicalJson.WriteDocument("spell-preparation", new[] { pack });
        var result = registry.RebuildFromJson("memory://spell-preparation", new SourceReader(json), Context());
        _test.True(result.Success, $"Complete groups survive strict JSON import: {string.Join(" | ", result.Errors)}");
        if (!result.Success) return;
        var modifier = registry.GetBindingDefinitionsTyped()["binding.test.preparation"].GetProfiles<EquipmentSpellModifierDefinition>().Single();
        _test.Eq(modifier.PreparedMpCostReductionPercent, 50, "Prepared discount survives immutable projection.");
        _test.Eq(modifier.PreparedMaxUsesPerBattle, 2, "Prepared battle limit survives projection.");
        _test.Eq(modifier.PreparedUsageKey.ToString(), "prepared-spell", "Prepared allowance group survives projection.");
        _test.Eq(modifier.CompletedPaidSpellTemporaryHpAmount, 25, "Completion temporary HP amount survives projection.");
        _test.Eq(modifier.CompletedPaidSpellTemporaryHpDurationTu, 180, "Completion duration survives projection.");
        _test.Eq(modifier.CompletedPaidSpellTemporaryHpMaxUsesPerBattle, 1, "Completion battle limit survives projection.");
        _test.Eq(modifier.CompletedPaidSpellTemporaryHpUsageKey.ToString(), "completed-spell", "Completion allowance group survives projection.");
    }

    private void TestIncompleteAndInvalidGroupsFailClosed()
    {
        var cases = new (EquipmentSpellModifierImportModel Modifier, bool Valid)[]
        {
            (new() { modifier_id = "empty" }, true),
            (new() { modifier_id = "minimum", prepared_mp_cost_reduction_percent = 1, prepared_max_uses_per_battle = 1, prepared_usage_key = "p" }, true),
            (new() { modifier_id = "maximum", prepared_mp_cost_reduction_percent = 99, prepared_max_uses_per_battle = 2, prepared_usage_key = "p" }, true),
            (new() { modifier_id = "free", prepared_mp_cost_reduction_percent = 100, prepared_max_uses_per_battle = 2, prepared_usage_key = "p" }, false),
            (new() { modifier_id = "negative", prepared_mp_cost_reduction_percent = -1 }, false),
            (new() { modifier_id = "no-limit", prepared_mp_cost_reduction_percent = 50, prepared_usage_key = "p" }, false),
            (new() { modifier_id = "no-discount", prepared_max_uses_per_battle = 2, prepared_usage_key = "p" }, false),
            (new() { modifier_id = "no-key", prepared_mp_cost_reduction_percent = 50, prepared_max_uses_per_battle = 2, prepared_usage_key = " " }, false),
            (new() { modifier_id = "complete", completed_paid_spell_temporary_hp_amount = 25, completed_paid_spell_temporary_hp_duration_tu = 180,
                completed_paid_spell_temporary_hp_max_uses_per_battle = 1, completed_paid_spell_temporary_hp_usage_key = "c" }, true),
            (new() { modifier_id = "no-duration", completed_paid_spell_temporary_hp_amount = 25,
                completed_paid_spell_temporary_hp_max_uses_per_battle = 1, completed_paid_spell_temporary_hp_usage_key = "c" }, false),
            (new() { modifier_id = "no-amount", completed_paid_spell_temporary_hp_duration_tu = 180,
                completed_paid_spell_temporary_hp_max_uses_per_battle = 1, completed_paid_spell_temporary_hp_usage_key = "c" }, false),
            (new() { modifier_id = "no-completion-limit", completed_paid_spell_temporary_hp_amount = 25,
                completed_paid_spell_temporary_hp_duration_tu = 180, completed_paid_spell_temporary_hp_usage_key = "c" }, false),
            (new() { modifier_id = "no-completion-key", completed_paid_spell_temporary_hp_amount = 25,
                completed_paid_spell_temporary_hp_duration_tu = 180, completed_paid_spell_temporary_hp_max_uses_per_battle = 1 }, false),
            (new() { modifier_id = "negative-completion", completed_paid_spell_temporary_hp_amount = -25,
                completed_paid_spell_temporary_hp_duration_tu = 180, completed_paid_spell_temporary_hp_max_uses_per_battle = 1,
                completed_paid_spell_temporary_hp_usage_key = "c" }, false),
        };
        using var registry = new EquipmentAbilityContentRegistry();
        foreach (var item in cases)
        {
            var result = registry.Rebuild(new[] { Pack(item.Modifier) }, Context());
            _test.Eq(result.Success, item.Valid, $"{item.Modifier.modifier_id}: {string.Join(" | ", result.Errors)}");
            if (!item.Valid)
                _test.True(result.Errors.Any(error => error.Contains("EQA_SPELL_MODIFIER_INVALID", StringComparison.Ordinal)),
                    "Partial or invalid groups fail at the canonical spell binding validator.");
        }
    }

    private static EquipmentAbilityContentValidationContext Context() => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.test.preparation" },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
        KnownStatusIds = new HashSet<StringName>(),
    };

    private static EquipmentAbilityContentPackImportModel Pack(EquipmentSpellModifierImportModel modifier) => new()
    {
        pack_id = "pack.test.preparation", schema_version = 1,
        bindings = new[] { new EquipmentAbilityBindingImportModel
        {
            binding_id = "binding.test.preparation", trait_id = "trait.test.preparation", override_mode = "add",
            allowed_source_kinds = new[] { "equipment_fixed" }, spell_modifiers = new[] { modifier },
        } },
    };

    private sealed class SourceReader(string json) : IContentJsonSourceReader
    {
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("spell-preparation.json", json) };
    }
}
