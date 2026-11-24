using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_binding_upgrade_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private const string Skill = "equipment_ancient_emperor_edict_heal";
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestExcludedTraits();
            TestSharedGroupsAndPublication();
            TestSelectedTargetContract();
        }
        catch (Exception ex) { _test.Fail($"Binding upgrade regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment binding upgrade schema regression"));
    }

    private void TestExcludedTraits()
    {
        var excluded = new List<string> { "trait.test.excluded" };
        var pack = Pack(Binding("one", excluded: excluded));
        using var registry = new EquipmentAbilityContentRegistry();
        var result = JsonRebuild(registry, pack);
        _test.True(result.Success, $"Excluded trait imports through strict JSON: {string.Join(" | ", result.Errors)}");
        if (!result.Success) return;
        var projected = registry.GetBindingDefinitionsTyped()["binding.test.one"];
        _test.Eq(projected.ExcludedEffectiveTraitIds.Single().ToString(), "trait.test.excluded", "Excluded trait reaches immutable definition.");
        result = registry.Rebuild(new[] { pack }, Context());
        _test.True(result.Success, "Plain import projection accepts valid excluded trait.");
        var detached = registry.GetBindingDefinitionsTyped()["binding.test.one"];
        excluded.Clear();
        _test.Eq(detached.ExcludedEffectiveTraitIds.Count, 1, "Definition detaches excluded IDs from mutable import list.");
        var invalid = new[]
        {
            Binding("one", excluded: new[] { "trait.unknown" }),
            Binding("one", excluded: new[] { "trait.test.excluded", "trait.test.excluded" }),
            Binding("one", required: new[] { "trait.test.required" }, excluded: new[] { "trait.test.required" }),
        };
        foreach (var binding in invalid)
        {
            result = JsonRebuild(registry, Pack(binding));
            _test.False(result.Success, "Unknown, duplicate or overlapping excluded traits are rejected.");
            _test.True(result.Errors.Any(x => x.Contains("EQA_EXCLUDED_EFFECTIVE_TRAIT_INVALID", StringComparison.Ordinal)), "Rejection identifies excluded trait contract.");
            _test.True(ReferenceEquals(detached, registry.GetBindingDefinitionsTyped()["binding.test.one"]), "Invalid input preserves last successful binding.");
        }
    }

    private void TestSharedGroupsAndPublication()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityContentPackImportModel valid = Pack(
            Binding("one", grant: Grant("one", "per_battle", 1, "equipment_instance")),
            Binding("two", grant: Grant("two", "per_battle", 1, "equipment_instance")));
        var result = JsonRebuild(registry, valid);
        _test.True(result.Success, $"Matching cross-binding group contracts are accepted: {string.Join(" | ", result.Errors)}");
        if (!result.Success) return;
        var before = registry.GetBindingDefinitionsTyped()["binding.test.one"];
        var mismatches = new[]
        {
            Grant("two", "per_world_day", 1, "equipment_instance"),
            Grant("two", "per_battle", 2, "equipment_instance"),
            Grant("two", "per_battle", 1, "gear_set_battle"),
        };
        foreach (var grant in mismatches)
        {
            result = JsonRebuild(registry, Pack(
                Binding("one", grant: Grant("one", "per_battle", 1, "equipment_instance")),
                Binding("two", grant: grant)));
            _test.False(result.Success, "Cross-binding period, maximum or owner mismatch rejects publication.");
            _test.True(result.Errors.Any(x => x.Contains("EQA_GRANTED_USAGE_GROUP_CONTRACT_MISMATCH", StringComparison.Ordinal)), "Cross-binding mismatch reports group contract error.");
            _test.True(ReferenceEquals(before, registry.GetBindingDefinitionsTyped()["binding.test.one"]), "Failed rebuild retains previous published definition.");
            _test.Eq(registry.GetBindingDefinitionsTyped().Count, 2, "Failed rebuild retains the complete previous binding set.");
        }
    }

    private void TestSelectedTargetContract()
    {
        using var registry = new EquipmentAbilityContentRegistry();
        var good = JsonRebuild(registry, Pack(Binding("one", grant: Grant("one", "per_battle", 1, "equipment_instance"),
            hp: Hp("granted_action", 1, true))));
        _test.True(good.Success, $"One selected target for granted action imports: {string.Join(" | ", good.Errors)}");
        if (!good.Success) return;
        _test.True(registry.GetBindingDefinitionsTyped()["binding.test.one"].GetProfiles<EquipmentTemporaryHitPointDefinition>().Single().GrantedSelectedTarget,
            "Selected-target flag survives JSON and immutable projection.");
        foreach (var hp in new[] { Hp("granted_action", 2, true), Hp("damage_threshold", 1, true) })
        {
            var result = JsonRebuild(registry, Pack(Binding("one", grant: Grant("one", "per_battle", 1, "equipment_instance"), hp: hp)));
            _test.False(result.Success, "Selected-target profile rejects multiple targets or a non-granted trigger.");
            _test.True(result.Errors.Any(x => x.Contains("EQA_TEMPORARY_HP_INVALID", StringComparison.Ordinal)), "Selected-target violation reports temporary HP contract error.");
        }
        var normal = JsonRebuild(registry, Pack(Binding("one", grant: Grant("one", "per_battle", 1, "equipment_instance"), hp: Hp("granted_action", 2, false))));
        _test.True(normal.Success, "Ordinary non-selected multi-target granted profile remains supported.");
    }

    private static EquipmentAbilityRegistryBuildResult JsonRebuild(EquipmentAbilityContentRegistry registry, EquipmentAbilityContentPackImportModel pack) =>
        registry.RebuildFromJson("memory://binding-upgrade", new SourceReader(EquipmentAbilityImportCanonicalJson.WriteDocument("binding-upgrade", new[] { pack })), Context());

    private static EquipmentAbilityContentValidationContext Context() => new()
    {
        KnownTraitIds = new HashSet<StringName> { "trait.test.owner", "trait.test.required", "trait.test.excluded" },
        KnownSkillDefinitions = GameSessionTestFactory.GetProcessSnapshot().Skills,
        KnownStatusIds = new HashSet<StringName>(),
    };
    private static EquipmentAbilityContentPackImportModel Pack(params EquipmentAbilityBindingImportModel[] bindings) => new()
    {
        pack_id = "pack.test.binding_upgrade", schema_version = 1, bindings = bindings,
    };
    private static EquipmentAbilityBindingImportModel Binding(string id, IReadOnlyList<string> required = null,
        IReadOnlyList<string> excluded = null, EquipmentGrantedActionImportModel grant = null, EquipmentTemporaryHitPointImportModel hp = null) => new()
    {
        binding_id = "binding.test." + id, trait_id = "trait.test.owner", override_mode = "add",
        allowed_source_kinds = new[] { "gear_set_threshold" },
        required_effective_trait_ids = required ?? Array.Empty<string>(), excluded_effective_trait_ids = excluded ?? Array.Empty<string>(),
        granted_actions = grant == null ? Array.Empty<EquipmentGrantedActionImportModel>() : new[] { grant },
        temporary_hit_points = hp == null ? Array.Empty<EquipmentTemporaryHitPointImportModel>() : new[] { hp },
    };
    private static EquipmentGrantedActionImportModel Grant(string id, string period, int maximum, string owner) => new()
    {
        granted_action_id = "grant.test." + id, granted_kind = "skill", skill_id = Skill, skill_level = 1,
        usage_period_kind = period, max_uses_per_period = maximum, usage_group_id = "test_shared", usage_owner_kind = owner,
        display_category = "equipment",
    };
    private static EquipmentTemporaryHitPointImportModel Hp(string trigger, int targets, bool selected) => new()
    {
        profile_id = "test.hp", trigger = trigger, radius = 2, max_targets = targets,
        threshold_percent = trigger == "damage_threshold" ? 50 : 0,
        target_max_hp_percent = 15, minimum = 25, maximum = 80, duration_tu = 120,
        replacement_group_id = "test.hp", granted_action_id = trigger == "granted_action" ? "grant.test.one" : "",
        usage_key = trigger == "damage_threshold" ? "test.hp.usage" : "",
        usage_period = trigger == "damage_threshold" ? "per_battle" : "", max_uses = trigger == "damage_threshold" ? 1 : 0,
        granted_selected_target = selected,
    };
    private sealed class SourceReader(string json) : IContentJsonSourceReader
    {
        public IReadOnlyList<ContentJsonSourceText> ReadUtf8Documents(string directoryPath) =>
            new[] { new ContentJsonSourceText("binding-upgrade.json", json) };
    }
}
