using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_definition_contract_edges_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => Run();

    private void Run()
    {
        try { TestTypedProfileSetAndBindingMatcherContracts(); }
        catch (Exception exception) { _test.Fail($"Unhandled exception: {exception}"); }
        RequestTestExit(_test.Finish("Equipment definition edge-contract regression"));
    }

    private void TestTypedProfileSetAndBindingMatcherContracts()
    {
        var source = new List<EquipmentTemporalProfileDefinition> { new() { ProfileId = "first" } };
        EquipmentAbilityBindingProfileSet profiles = EquipmentAbilityBindingProfileSet.Of<EquipmentTemporalProfileDefinition>(source);
        source.Add(new EquipmentTemporalProfileDefinition { ProfileId = "later" });
        _test.Eq(profiles.Get<EquipmentTemporalProfileDefinition>().Count, 1,
            "Profile sets take a defensive snapshot of mutable input lists.");
        _test.False(profiles.Has<EquipmentChargeProfileDefinition>(),
            "Absent typed profile families return an empty immutable view.");

        EquipmentAbilityBindingDefinition allowed = new()
        {
            BindingId = "allowed", TraitId = "trait.main",
            AllowedSourceKinds = Set("equipment_fixed"), RequiredTraitCategories = Set("weapon"),
        };
        EquipmentAbilityBindingDefinition wrongTrait = new()
        {
            BindingId = "wrong", TraitId = "trait.other", AllowedSourceKinds = Set("equipment_fixed"),
        };
        _test.Eq(Find(new[] { null, wrongTrait, allowed }, "trait.main", TraitSourceKind.EquipmentFixed, Set("weapon")).Count, 1,
            "Matcher returns the sole candidate with matching trait, source ownership, and category.");
        _test.Eq(Find(new[] { allowed }, "trait.main", TraitSourceKind.EquipmentRoll, Set("weapon")).Count, 0,
            "Matcher rejects a binding from an unauthorized source kind.");
        _test.Eq(Find(new[] { allowed }, "trait.main", TraitSourceKind.EquipmentFixed, Set("armor")).Count, 0,
            "Matcher rejects a binding when its required category is absent.");
    }

    private static IReadOnlyList<EquipmentAbilityBindingDefinition> Find(
        IEnumerable<EquipmentAbilityBindingDefinition> candidates, StringName trait,
        TraitSourceKind source, IReadOnlySet<StringName> categories) =>
        EquipmentAbilityBindingMatcher.FindBindings(candidates, trait, source, categories, null);

    private static IReadOnlySet<StringName> Set(params StringName[] values) => new HashSet<StringName>(values);
}
