using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_defensive_check_aura_schema_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestJsonProjectionAndDefensiveCopies();
            TestInvalidDefensiveAuraContracts();
        }
        catch (Exception ex) { _test.Fail($"Defensive aura schema regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment defensive check aura schema regression"));
    }

    private void TestJsonProjectionAndDefensiveCopies()
    {
        var damageTags = new List<string> { "fire" };
        var hostileTags = new List<string> { "undead", "fiend" };
        EquipmentAbilityContentPackImportModel pack = Pack(new()
        {
            aura_id = "defense", replacement_group_id = "blessing", radius = 3,
            armor_class_bonus = 1, damage_reduction = 5, damage_tags = damageTags, exclude_source_unit = true,
            hostile_attack_penalty = 2, hostile_creature_tags = hostileTags,
        });
        using var registry = new EquipmentAbilityContentRegistry();
        string json = EquipmentAbilityImportCanonicalJson.WriteDocument("aura-test", new[] { pack });
        var result = registry.RebuildFromJson("memory://aura", new SourceReader(json), Context());
        _test.True(result.Success, $"New defensive fields survive strict JSON import: {string.Join(" | ", result.Errors)}");
        if (!result.Success) return;
        EquipmentCheckAuraDefinition aura = registry.GetBindingDefinitionsTyped()["binding.test.defense"].GetProfiles<EquipmentCheckAuraDefinition>().Single();
        _test.Eq(aura.ArmorClassBonus, 1, "Friendly AC survives immutable projection.");
        _test.True(aura.ExcludeSourceUnit, "Source exclusion survives strict JSON and immutable projection.");
        _test.Eq(aura.DamageReduction, 5, "Fixed DR survives immutable projection.");
        _test.Eq(aura.DamageTags.Single().ToString(), "fire", "Damage tag filter survives immutable projection.");
        _test.Eq(aura.HostileCreatureTags.Count, 2, "Suppressed-enemy creature tags survive immutable projection.");

        result = registry.Rebuild(new[] { pack }, Context());
        _test.True(result.Success, "Plain import uses the same validation/projection path.");
        EquipmentCheckAuraDefinition detached = registry.GetBindingDefinitionsTyped()["binding.test.defense"].GetProfiles<EquipmentCheckAuraDefinition>().Single();
        damageTags.Clear(); hostileTags.Clear();
        _test.Eq(detached.DamageTags.Count, 1, "Definitions detach damage tags from mutable authoring collections.");
        _test.Eq(detached.HostileCreatureTags.Count, 2, "Definitions detach hostile tags from mutable authoring collections.");
    }

    private void TestInvalidDefensiveAuraContracts()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        var cases = new (EquipmentCheckAuraImportModel Aura, bool Valid)[]
        {
            (new() { aura_id = "ac", replacement_group_id = "a", armor_class_bonus = 1 }, true),
            (new() { aura_id = "ac", replacement_group_id = "a", armor_class_bonus = 1, self_only = true, exclude_source_unit = true }, false),
            (new() { aura_id = "dr", replacement_group_id = "a", damage_reduction = 5 }, true),
            (new() { aura_id = "ac", replacement_group_id = "a", armor_class_bonus = -1 }, false),
            (new() { aura_id = "dr", replacement_group_id = "a", damage_reduction = -1 }, false),
            (new() { aura_id = "dr", replacement_group_id = "a", damage_reduction = 5, damage_tags = new[] { "unknown_tag" } }, false),
            (new() { aura_id = "dr", replacement_group_id = "a", damage_reduction = 5, damage_tags = new[] { "fire", "fire" } }, false),
            (new() { aura_id = "ac", replacement_group_id = "a", armor_class_bonus = 1, damage_tags = new[] { "fire" } }, false),
            (new() { aura_id = "hostile", replacement_group_id = "a", armor_class_bonus = 1, hostile_creature_tags = new[] { "undead" } }, false),
            (new() { aura_id = "hostile", replacement_group_id = "a", hostile_attack_penalty = 2, hostile_creature_tags = new[] { "undead", "undead" } }, false),
            (new() { aura_id = "hostile", replacement_group_id = "a", hostile_attack_penalty = 2, hostile_creature_tags = new[] { "undead" } }, true),
        };
        foreach (var value in cases)
        {
            var result = registry.Rebuild(new[] { Pack(value.Aura) }, Context());
            _test.Eq(result.Success, value.Valid, $"Defensive aura contract: {string.Join(" | ", result.Errors)}");
            if (!value.Valid)
                _test.True(result.Errors.Any(error => error.Contains("EQA_CHECK_AURA_INVALID", StringComparison.Ordinal)),
                    "An incoherent defensive aura is rejected by the canonical binding validator.");
        }
    }

    private static EquipmentAbilityContentValidationContext Context() => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.test.defense" },
        KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
        KnownStatusIds = new HashSet<StringName>(),
    };

    private static EquipmentAbilityContentPackImportModel Pack(EquipmentCheckAuraImportModel aura) => new()
    {
        pack_id = "pack.test.defense", schema_version = 1,
        bindings = new[]
        {
            new EquipmentAbilityBindingImportModel
            {
                binding_id = "binding.test.defense", trait_id = "trait.test.defense", override_mode = "add",
                allowed_source_kinds = new[] { "equipment_fixed" }, check_auras = new[] { aura },
            },
        },
    };

    private sealed class SourceReader(string json) : IContentJsonSourceReader
    {
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("aura.json", json) };
    }
}
