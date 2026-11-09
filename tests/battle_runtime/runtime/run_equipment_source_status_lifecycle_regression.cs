using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_source_status_lifecycle_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SourceDeathRemovesBoundStatusesWithoutRevivalRestoration();
            RosterRemovalRemovesBoundStatusesWithoutReturnRestoration();
        }
        catch (Exception ex) { _test.Fail($"Source status lifecycle regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment source-bound status lifecycle regression"));
    }

    private void SourceDeathRemovesBoundStatusesWithoutRevivalRestoration()
    {
        using var fixture = new Fixture();
        InstallAndVerifyStatuses(fixture);
        fixture.Source.MarkDead();
        using (var batch = new BattleEventBatch())
            fixture.Runtime.HandleUnitDefeatedByRuntimeEffect(fixture.Source, fixture.Enemy, batch, "",
                new BattleDefeatHandlingOptions(collectLoot: false));
        AssertBoundStatusesAbsent(fixture, "Formal runtime defeat");
        AssertIndependentStatusesRemain(fixture, "source death");
        fixture.Source.ReviveWithHp(1, 200);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.True(fixture.Source.IsAlive(), "The same source can be revived.");
        AssertBoundStatusesAbsent(fixture, "Revival");
        AssertIndependentStatusesRemain(fixture, "source revival");
    }

    private void RosterRemovalRemovesBoundStatusesWithoutReturnRestoration()
    {
        using var fixture = new Fixture();
        InstallAndVerifyStatuses(fixture);
        _test.True(fixture.State.RemoveUnit(fixture.Source.unit_id), "Remove the live source from the roster.");
        fixture.Runtime.ReconcileEquipmentTemporalState();
        AssertBoundStatusesAbsent(fixture, "Roster removal");
        AssertIndependentStatusesRemain(fixture, "source roster removal");
        fixture.State.SetUnit(fixture.Source);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        AssertBoundStatusesAbsent(fixture, "Roster return");
        AssertIndependentStatusesRemain(fixture, "source roster return");
    }

    private void InstallAndVerifyStatuses(Fixture fixture)
    {
        fixture.InstallStatuses();
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.True(fixture.Source.HasStatusEffect(Fixture.BoundSelf), "Active source keeps its bound self status.");
        _test.True(fixture.Ally.HasStatusEffect(Fixture.BoundAlly), "Active source keeps its bound ally status.");
        foreach (var pair in new[] { (fixture.Source, Fixture.BoundSelf), (fixture.Ally, Fixture.BoundAlly) })
        {
            BattleStatusEffectState status = pair.Item1.GetStatusEffect(pair.Item2);
            _test.True(status?.remove_on_source_deactivated == true, "Bound status opts into lifecycle cleanup.");
            _test.Eq(status?.source_provenance_unit_id.ToString() ?? "", fixture.Source.unit_id.ToString(),
                "Bound status retains its source unit provenance.");
        }
        AssertIndependentStatusesRemain(fixture, "initial setup");
    }

    private void AssertBoundStatusesAbsent(Fixture fixture, string operation)
    {
        _test.False(fixture.Source.HasStatusEffect(Fixture.BoundSelf), $"{operation} removes the bound self status.");
        _test.False(fixture.Ally.HasStatusEffect(Fixture.BoundAlly), $"{operation} removes the bound ally status.");
    }

    private void AssertIndependentStatusesRemain(Fixture fixture, string operation)
    {
        _test.True(fixture.Ally.HasStatusEffect(Fixture.Independent), $"Independent delivered status remains after {operation}.");
        _test.Eq(BattleTemporaryHitPointService.Read(fixture.Ally, fixture.State.timeline.current_tu).Remaining, 17,
            $"Already delivered temporary HP remain after {operation}.");
    }

    private sealed class Fixture : IDisposable
    {
        internal const string BoundSelf = "status.test.lifecycle.bound_self";
        internal const string BoundAlly = "status.test.lifecycle.bound_ally";
        internal const string Independent = "status.test.lifecycle.independent";
        private const string Activation = "status.test.lifecycle.activation";
        private const string BindingId = "binding.test.lifecycle";
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source;
        internal readonly BattleUnitState Ally;
        internal readonly BattleUnitState Enemy;

        internal Fixture()
        {
            var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [BindingId] = new EquipmentAbilityBindingDefinition { BindingId = BindingId, ActivationStatusId = Activation },
            };
            State = BattleTestFixture.BuildFlatState("equipment_source_status_lifecycle", new(8, 6));
            Source = BattleTestFixture.BuildUnit("lifecycle_source", "player", new(2, 2), currentHp: 200);
            Source.attribute_snapshot.SetValue("hp_max", 200);
            Ally = BattleTestFixture.BuildUnit("lifecycle_ally", "player", new(3, 2), currentHp: 200);
            Enemy = BattleTestFixture.BuildUnit("lifecycle_enemy", "enemy", new(6, 2), currentHp: 200);
            BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Enemy });
            Runtime.setup(equipment_ability_bindings: bindings);
            Runtime.SetupStateForTests(State);
        }

        internal void InstallStatuses()
        {
            Source.SetStatusEffect(new BattleStatusEffectState { status_id = Activation, stacks = 1, duration = 120 });
            var active = Runtime.GetEquipmentAbilityRuntimeService().CollectActiveBindings(Source)
                .Single(entry => entry.Binding.BindingId == BindingId);
            BattleStatusEffectState Bound(string id) => new()
            {
                status_id = id, stacks = 1, duration = 120, remove_on_source_deactivated = true,
                source_provenance_unit_id = Source.unit_id,
                source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(active.Source.SourceKind),
                source_provenance_effective_key = active.Source.EffectiveInstanceKey,
                source_provenance_binding_id = active.Binding.BindingId,
                source_provenance_action_id = "action.test.lifecycle",
            };
            Source.SetStatusEffect(Bound(BoundSelf));
            Ally.SetStatusEffect(Bound(BoundAlly));
            Ally.SetStatusEffect(new BattleStatusEffectState { status_id = Independent, stacks = 1, duration = 120,
                remove_on_source_deactivated = false, source_provenance_unit_id = Source.unit_id,
                source_provenance_source_kind = BattleEquipmentAbilitySourceState.ToStringName(active.Source.SourceKind),
                source_provenance_effective_key = active.Source.EffectiveInstanceKey,
                source_provenance_binding_id = active.Binding.BindingId });
            BattleTemporaryHitPointService.Grant(Ally, 17, 120,
                new BattleTemporaryHitPointSourceIdentity(Source.unit_id, "fixture_instance", "fixture_ability"), 0);
        }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
