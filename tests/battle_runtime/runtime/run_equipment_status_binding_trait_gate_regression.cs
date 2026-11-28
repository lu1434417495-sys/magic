using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_status_binding_trait_gate_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            StatusDerivedBindingsFollowCurrentEffectiveTraitGates();
            PublishedIndexRebuildsOrderingAndCapabilities();
        }
        catch (Exception ex) { _test.Fail($"Status binding trait gate regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment status binding trait gates regression"));
    }

    private void PublishedIndexRebuildsOrderingAndCapabilities()
    {
        const string statusId = "status.test.binding_index";
        BattleUnitState source = BattleTestFixture.BuildUnit("index_source", "player", new(1, 1));
        using var fixture = BattleTestFixture.CreateFlatBattle(
            "published_binding_index", new(4, 4), new[] { source }, Array.Empty<BattleUnitState>());
        var sharedStatus = new BattleStatusEffectState { status_id = statusId, stacks = 1, duration = 120 };
        source.SetStatusEffect(sharedStatus);

        var later = Binding("binding.a", statusId);
        var earlier = Binding("binding.Z", statusId);
        var priority = Binding("binding.priority", statusId) with
        {
            Reactions = new[]
            {
                new EquipmentAbilityReactionDefinition { Priority = 5 },
                new EquipmentAbilityReactionDefinition { Priority = -2 },
            },
        };
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            [later.BindingId] = later,
            [earlier.BindingId] = earlier,
            [priority.BindingId] = priority,
        };
        fixture.Runtime.ReplaceEquipmentAbilityBindingsTyped(bindings);
        var service = fixture.Runtime.GetEquipmentAbilityRuntimeService();
        var active = new List<BattleEquipmentAbilityRuntimeService.ActiveEquipmentAbilityBinding>();
        service.CollectActiveBindings(source, active, BattleEquipmentAbilityRuntimeService.BindingCapability.CheckAura);
        _test.True(active.Select(entry => entry.Binding.BindingId).SequenceEqual(new[]
            { priority.BindingId, earlier.BindingId, later.BindingId }),
            "Collection must sort by minimum reaction priority and then by ordinal binding ID.");

        bindings[priority.BindingId] = priority with { Profiles = EquipmentAbilityBindingProfileSet.Empty };
        bindings[earlier.BindingId] = earlier with { ActivationStatusId = "status.test.other" };
        fixture.Runtime.ReplaceEquipmentAbilityBindingsTyped(bindings);
        service.CollectActiveBindings(source, active, BattleEquipmentAbilityRuntimeService.BindingCapability.CheckAura);
        _test.True(active.Count == 1 && active[0].Binding == later,
            "Same-size catalog replacement must refresh capability and status activation metadata and clear the destination.");

        fixture.Runtime.ReplaceEquipmentAbilityBindingsTyped(null);
        service.CollectActiveBindings(source, active, BattleEquipmentAbilityRuntimeService.BindingCapability.CheckAura);
        _test.Eq(active.Count, 0, "Publishing an empty catalog must clear all active binding metadata.");
    }

    private void StatusDerivedBindingsFollowCurrentEffectiveTraitGates()
    {
        const string statusId = "status.test.trait_gates";
        const string required = "trait.test.required";
        const string excluded = "trait.test.excluded";
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            ["binding.empty"] = Binding("binding.empty", statusId),
            ["binding.required"] = Binding("binding.required", statusId, required: required),
            ["binding.excluded"] = Binding("binding.excluded", statusId, excluded: excluded),
        };
        var runtime = new BattleRuntimeModule();
        BattleState state = BattleTestFixture.BuildFlatState("status_trait_gates", new(7, 4));
        try
        {
            BattleUnitState source = BattleTestFixture.BuildUnit("source", "player", new(1, 1));
            BattleUnitState beneficiary = BattleTestFixture.BuildUnit("beneficiary", "player", new(2, 1));
            BattleUnitState enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(4, 1));
            BattleTestFixture.InstallUnits(state, new[] { source, beneficiary }, new[] { enemy });
            runtime.setup(equipment_ability_bindings: bindings);
            runtime.SetupStateForTests(state);
            source.SetStatusEffect(new BattleStatusEffectState { status_id = statusId, stacks = 1, duration = 120 });
            _test.Eq(AttackBonus(runtime, state, source, enemy), 2,
                "An active status enables the empty-gate and excluded-absent bindings, but not a missing required trait.");
            SetTraits(source, required);
            _test.Eq(AttackBonus(runtime, state, source, enemy), 3,
                "Adding the required effective trait immediately admits the required binding.");
            var active = runtime.GetEquipmentAbilityRuntimeService().CollectActiveBindings(source)
                .Single(entry => entry.Binding.BindingId == "binding.excluded");
            const string benefitId = "status.test.source_bound_benefit";
            beneficiary.SetStatusEffect(new BattleStatusEffectState
            {
                status_id = benefitId, stacks = 1, duration = 120, remove_on_source_deactivated = true,
                source_provenance_unit_id = source.unit_id,
                source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(active.Source.SourceKind),
                source_provenance_effective_key = active.Source.EffectiveInstanceKey,
                source_provenance_binding_id = active.Binding.BindingId,
                source_provenance_action_id = "action.test.source_bound_benefit",
            });
            runtime.GetEquipmentAbilityRuntimeService().ClearSourceBoundStatusesForInactiveSources(state);
            _test.True(beneficiary.HasStatusEffect(benefitId),
                "A benefit stamped from the current active status-derived source survives inactive-source cleanup.");
            SetTraits(source, required, excluded);
            _test.Eq(AttackBonus(runtime, state, source, enemy), 2,
                "Adding an excluded effective trait immediately suppresses that status-derived binding.");
            runtime.GetEquipmentAbilityRuntimeService().ClearSourceBoundStatusesForInactiveSources(state);
            _test.False(beneficiary.HasStatusEffect(benefitId),
                "When an excluded trait deactivates the source, the real cleanup removes its source-bound benefit.");
            _test.True(source.HasStatusEffect(statusId),
                "Trait-gate cleanup retains the independent activation status itself.");
            SetTraits(source, excluded);
            _test.Eq(AttackBonus(runtime, state, source, enemy), 1,
                "Removing the required trait suppresses its binding while the empty gate remains active.");
            SetTraits(source);
            _test.Eq(AttackBonus(runtime, state, source, enemy), 2,
                "Removing the excluded trait restores the status binding without needing a status reapplication.");
            runtime.GetEquipmentAbilityRuntimeService().ClearSourceBoundStatusesForInactiveSources(state);
            _test.False(beneficiary.HasStatusEffect(benefitId),
                "Restoring the source does not recreate its previously removed benefit.");
            source.EraseStatusEffect(statusId);
            _test.Eq(AttackBonus(runtime, state, source, enemy), 0,
                "No gate can activate a binding after the activation status disappears.");
        }
        finally { BattleTestFixture.DisposeBattleFixture(runtime, state); }
    }

    private static EquipmentAbilityBindingDefinition Binding(StringName id, StringName status,
        StringName required = default, StringName excluded = default) => new()
    {
        BindingId = id, ActivationStatusId = status,
        RequiredEffectiveTraitIds = required == default ? new HashSet<StringName>() : new HashSet<StringName> { required },
        ExcludedEffectiveTraitIds = excluded == default ? new HashSet<StringName>() : new HashSet<StringName> { excluded },
        Profiles = EquipmentAbilityBindingProfileSet.Of(new[]
        {
            new EquipmentCheckAuraDefinition { AuraId = id, ReplacementGroupId = id, SelfOnly = true, AttackBonus = 1 },
        }),
    };

    private static void SetTraits(BattleUnitState source, params string[] ids)
    {
        var traits = new List<BattleEffectiveTraitInstanceState>();
        foreach (string id in ids) traits.Add(TraitTestData.EffectiveTrait(id, id, "", "", ""));
        source.ReplaceEffectiveTraitsTyped(traits);
    }

    private static int AttackBonus(BattleRuntimeModule runtime, BattleState state,
        BattleUnitState source, BattleUnitState enemy)
    {
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill("status_gate_attack",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile("status_gate_attack"));
        BattleAttackCheckPolicyContext context = runtime.GetAttackCheckPolicyService().BuildSkillDefinitionAttackContext(
            state, source, enemy, skill, "status_trait_gate", "status_trait_gate", false);
        return runtime.GetAttackCheckPolicyService().BuildModifierBundle(context).TotalBonus;
    }
}
