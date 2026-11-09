#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// EA-C12 of docs/archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation-test-cases.md:
/// published Definitions never alias the ImportModel's (possibly mutable) collections, and any
/// collection interface they expose rejects writes.
/// </summary>
public partial class run_equipment_ability_content_registry_regression
{
    private void TestDefinitionsDetachFromMutableImportCollections()
    {
        var dependencies = new List<string> { "pack.detach.base" };
        var requiredItemTags = new List<string> { "blade", "edge" };
        var allTags = new List<string> { "blade", "edge" };
        var conditions = new List<EquipmentAbilityConditionImportModel>
        {
            new()
            {
                condition_id = "condition.detach",
                kind = "has_equipment_tag",
                payload = new HasEquipmentTagConditionPayloadImportModel
                {
                    subject = "source",
                    equipment_selector = "main_hand",
                    all_tags = allTags,
                },
            },
        };
        var terms = new List<DiceExpressionTermImportModel>
        {
            new() { dice_count = 1, dice_sides = 6 },
            new() { dice_count = 2, dice_sides = 4 },
        };
        EquipmentAbilityActionImportModel DamageDice(string actionId, IReadOnlyList<DiceExpressionTermImportModel> diceTerms) => new()
        {
            action_id = actionId,
            kind = "add_damage_dice",
            payload = new AddDamageDiceActionPayloadImportModel
            {
                target_selector = "attack_target",
                damage_type = "physical_slash",
                require_weapon_damage = true,
                dice = new DiceExpressionImportModel { terms = diceTerms },
            },
        };
        var actions = new List<EquipmentAbilityActionImportModel>
        {
            DamageDice("action.detach.z", terms),
            DamageDice("action.detach.a", new List<DiceExpressionTermImportModel> { new() { dice_count = 1, dice_sides = 8 } }),
        };
        var reactions = new List<EquipmentAbilityReactionImportModel>
        {
            new()
            {
                reaction_id = "reaction.detach",
                trigger = "on_hit",
                timing = "after_hit",
                condition_group = new EquipmentAbilityConditionGroupImportModel { mode = "all", conditions = conditions },
                actions = actions,
            },
        };
        var bindings = new List<EquipmentAbilityBindingImportModel>
        {
            new()
            {
                binding_id = "binding.detach",
                trait_id = TraitId,
                override_mode = "add",
                allowed_source_kinds = new List<string> { "equipment_fixed" },
                required_trait_categories = new List<string> { "weapon_feat" },
                required_item_tags = requiredItemTags,
                supported_equipment_type_ids = new List<string> { "weapon" },
                reactions = reactions,
            },
        };
        var packs = new List<EquipmentAbilityContentPackImportModel>
        {
            new()
            {
                pack_id = "pack.detach.base",
                schema_version = 1,
                load_order = 5,
                bindings = new List<EquipmentAbilityBindingImportModel>(),
            },
            new()
            {
                pack_id = "pack.detach",
                schema_version = 1,
                load_order = 10,
                dependencies = dependencies,
                bindings = bindings,
            },
        };

        using var registry = new EquipmentAbilityContentRegistry();
        EquipmentAbilityRegistryBuildResult result = registry.Rebuild(packs, BuildValidationContext());
        _test.True(result.Success, $"C12 mutable-list import publishes: {Format(result.Errors)}");
        if (!result.Success)
            return;

        EquipmentAbilityContentPackDefinition pack = registry.GetPackDefinitionsTyped()["pack.detach"];
        EquipmentAbilityBindingDefinition binding = registry.GetBindingDefinitionsTyped()["binding.detach"];
        string before = Describe(pack, binding);
        _test.Eq(
            before,
            "deps=pack.detach.base|bindings=binding.detach|tags=blade,edge|reactions=reaction.detach"
                + "|actions=action.detach.z,action.detach.a|terms=1d6,2d4;1d8|all_tags=blade,edge",
            "C12 the Definition carries the imported values in order"
        );

        // Mutate, reorder and clear every source list the import model handed over.
        dependencies.Add("pack.ghost");
        dependencies.Clear();
        requiredItemTags.Add("ghost");
        requiredItemTags.Clear();
        allTags.Reverse();
        allTags.Clear();
        conditions.Clear();
        terms[0] = new DiceExpressionTermImportModel { dice_count = 9, dice_sides = 9 };
        terms.Clear();
        actions.Reverse();
        actions.Clear();
        reactions.Clear();
        bindings.Clear();
        packs.Clear();

        _test.Eq(Describe(pack, binding), before, "C12 clearing the source lists leaves the Definition unchanged");
        _test.True(
            ReferenceEquals(registry.GetBindingDefinitionsTyped()["binding.detach"], binding),
            "C12 the registry keeps serving the same immutable binding"
        );

        EquipmentAbilityReactionDefinition reaction = binding.Reactions[0];
        var tagCondition = (HasEquipmentTagConditionPayloadDefinition)reaction.ConditionGroup.Conditions[0].PayloadDefinition;
        var dice = ((AddDamageDiceActionPayloadDefinition)reaction.Actions[0].PayloadDefinition).Dice;
        AssertRejectsWrites(pack.Dependencies, (StringName)"pack.ghost", "pack dependencies");
        AssertRejectsWrites(pack.Bindings, binding, "pack bindings");
        AssertRejectsWrites(binding.Reactions, reaction, "binding reactions");
        AssertRejectsWrites(reaction.Actions, reaction.Actions[0], "reaction actions");
        AssertRejectsWrites(reaction.ConditionGroup.Conditions, reaction.ConditionGroup.Conditions[0], "condition group conditions");
        AssertRejectsWrites(dice.Terms, dice.Terms[0], "dice terms");
        AssertRejectsWrites(tagCondition.AllTags, (StringName)"ghost", "condition tags");
        AssertRejectsWrites(binding.RequiredItemTags, (StringName)"ghost", "binding required item tags");
        _test.Eq(Describe(pack, binding), before, "C12 rejected writes leave the Definition unchanged");
    }

    private static string Describe(EquipmentAbilityContentPackDefinition pack, EquipmentAbilityBindingDefinition binding)
    {
        EquipmentAbilityReactionDefinition? reaction = binding.Reactions.FirstOrDefault();
        var tags = (reaction?.ConditionGroup?.Conditions.FirstOrDefault()?.PayloadDefinition as HasEquipmentTagConditionPayloadDefinition)?.AllTags
            ?? Array.Empty<StringName>();
        return string.Join("|",
            "deps=" + string.Join(",", pack.Dependencies.Select(value => value.ToString())),
            "bindings=" + string.Join(",", pack.Bindings.Select(value => value.BindingId.ToString())),
            "tags=" + string.Join(",", binding.RequiredItemTags.Select(value => value.ToString()).OrderBy(value => value, StringComparer.Ordinal)),
            "reactions=" + string.Join(",", binding.Reactions.Select(value => value.ReactionId.ToString())),
            "actions=" + string.Join(",", (reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>()).Select(value => value.ActionId.ToString())),
            "terms=" + string.Join(";", (reaction?.Actions ?? Array.Empty<EquipmentAbilityActionDefinition>()).Select(value =>
                string.Join(",", ((AddDamageDiceActionPayloadDefinition)value.PayloadDefinition).Dice.Terms.Select(term => $"{term.DiceCount}d{term.DiceSides}")))),
            "all_tags=" + string.Join(",", tags.Select(value => value.ToString())));
    }

    // Only interfaces the Definition actually exposes are probed; no concrete collection type is required.
    private void AssertRejectsWrites<T>(IEnumerable<T> values, T sample, string label)
    {
        if (values is ICollection<T> collection)
            _test.True(Throws(() => collection.Add(sample)), $"C12 {label} reject Add through ICollection<T>");
        if (values is IList<T> list && list.Count > 0)
            _test.True(Throws(() => list[0] = sample), $"C12 {label} reject element replacement through IList<T>");
        if (values is ISet<T> set)
            _test.True(Throws(() => set.Add(sample)), $"C12 {label} reject Add through ISet<T>");
    }

    private static bool Throws(Action write)
    {
        try
        {
            write();
            return false;
        }
        catch (NotSupportedException)
        {
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }
}
