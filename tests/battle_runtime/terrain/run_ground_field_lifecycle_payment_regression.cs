using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_ground_field_lifecycle_payment_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try { CheckMetadata(); CheckRuntime(); }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Ground field lifecycle and payment regression"));
    }
    private void CheckMetadata()
    {
        var original = new BattleTerrainEffectState {
            field_instance_id = "field", effect_id = "frost", effect_type = "movement_cost",
            source_skill_id = "spell", source_skill_level = 7, source_unit_id = "caster",
            field_created_tu = 20, field_lifetime_updated_tu = 30, field_creation_sequence = 5000000000L,
            placement_height = -2, remaining_tu = 50, tick_interval_tu = 5, next_tick_at_tu = 35,
            terrain_requires_ground_contact = true, terrain_max_active_instances_per_source = 1,
            terrain_replace_existing_from_source = true, move_cost_delta = 2
        };
        using var lease = original.ToDictionaryLease();
        var restored = BattleTerrainEffectState.FromDictionary(lease.Value);
        _test.True(restored != null, "current strict terrain schema roundtrips");
        _test.Eq(restored.field_creation_sequence, 5000000000L, "64 bit creation sequence survives codec");
        _test.Eq(restored.placement_height, -2, "negative placement height survives codec");
        _test.True(restored.terrain_requires_ground_contact && restored.terrain_replace_existing_from_source,
            "pure move fields preserve contact and replacement independently of contact mode");
        _test.Eq(restored.GetRemainingTuAt(79), 1, "remaining time normalized without mutation");
        _test.False(restored.IsActiveAt(80), "expiry is exclusive");
        _test.Eq(restored.remaining_tu, 50, "query never mutates clock");
        var exact = original.DuplicateForMutationSnapshotExact();
        _test.Eq(exact.field_creation_sequence, original.field_creation_sequence, "exact clone retains metadata");
    }
    private void CheckRuntime()
    {
        var skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_rime_burst");
        var effect = skill.CombatProfile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(7))
            .Single(e => e.EffectKind == BattleEffectKind.TerrainEffect);
        using var runtime = new BattleRuntimeModule();
        runtime.setup();
        var state = new BattleState { map_size = new Vector2I(7, 1) };
        for (int x = 0; x < 7; x++) for (int y = 0; y < 1; y++)
            state.SetCell(new Vector2I(x,y), new BattleCellState { coord = new Vector2I(x,y), passable = true });
        var source = BattleUnitTestBuilder.Create("caster").At(new Vector2I(6,0)).WithVitals(100,100).Build();
        var target = BattleUnitTestBuilder.Create("mover").InFaction("enemy").At(Vector2I.Zero)
            .WithVitals(100,100).WithResources(movePoints: 6, ap: 2).Build();
        target.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 4);
        state.SetUnit(source); state.SetUnit(target); state.active_unit_id = target.unit_id;
        runtime._grid_service.PlaceUnit(state, source, source.GetAnchorCoord(), true);
        runtime._grid_service.PlaceUnit(state, target, target.GetAnchorCoord(), true);
        runtime.SetupStateForTests(state);
        state.BeginTerrainMoveActivation(target.unit_id);
        using var batch = new BattleEventBatch();
        var coords = new[] { new Vector2I(1,0), new Vector2I(2,0) };
        runtime.ApplyGroundTerrainEffectsResultTyped(source, skill, new[] { effect }, coords, batch);
        var first = state.GetCell(coords[0]).timed_terrain_effects.Single();
        _test.Eq(first.field_creation_sequence, state.GetCell(coords[1]).timed_terrain_effects.Single().field_creation_sequence,
            "all cells of one field share creation sequence");
        _test.Eq(state.terrain_field_creation_sequence, 1L, "one allocation per field");
        runtime.ApplyGroundTerrainEffectsResultTyped(source, skill, new[] { effect }, new[] { new Vector2I(-1,-1) }, batch);
        _test.Eq(state.GetCell(coords[0]).timed_terrain_effects.Single().field_instance_id, first.field_instance_id,
            "empty clipped placement preserves previous field");
        _test.Eq(runtime._terrain_effect_system.GetMoveCostDeltaForUnitTarget(target, coords[0]), 2, "ground step pays frost delta");
        target.ReplaceMovementTagsTyped(new[] { new StringName("fly") });
        _test.Eq(runtime._terrain_effect_system.GetMoveCostDeltaForUnitTarget(target, coords[0]), 0, "flight skips pure movement field");
        target.ReplaceMovementTagsTyped(Array.Empty<StringName>());
        var overlap = first.DuplicateForMutationSnapshotExact(); overlap.field_instance_id = "later"; overlap.field_creation_sequence++;
        state.GetCell(coords[0]).timed_terrain_effects.Insert(0, overlap);
        _test.Eq(runtime._terrain_effect_system.GetMoveCostResultForUnitTarget(target, coords[0]).FieldInstanceId, first.field_instance_id,
            "equal deltas choose older sequence independently of cell list order");
        source.SetCurrentHp(0);
        _test.Eq(runtime._terrain_effect_system.GetMoveCostDeltaForUnitTarget(target, coords[0]), 2, "caster defeat does not clear field");
        var facts = new List<BattleVoluntaryMoveStepPaymentFact>();
        runtime._movement_service.VoluntaryStepPaymentSink = (fact, _) => facts.Add(fact);
        runtime._movement_service.ResolveMovePathResultTyped(target, coords[1]);
        _test.Eq(facts.Count, 0, "path preview produces no payment facts");
        runtime._movement_service.HandleMoveCommand(target, new BattleCommand {
            command_type = "move", unit_id = target.unit_id, target_coord = coords[1]
        }, batch);
        _test.Eq(target.GetCurrentMovePoints(), 0, "two ground steps pay frozen six points");
        _test.Eq(facts.Count, 2, "only actual paid steps emit facts");
        _test.True(facts.All(f => f.TotalPaidCost == 3 && f.TerrainCost.PositiveDelta == 2), "facts retain real step costs");
        _test.True(facts.All(f => f.TargetActivationSequence == 1), "facts freeze actual activation sequence");
        runtime._movement_service.MoveUnitAlongValidatedPathTyped(target,
            new[] { coords[1], coords[0], Vector2I.Zero }, Vector2I.Zero, batch);
        _test.Eq(facts.Count, 2, "unpaid displacement through fields does not emit voluntary payment facts");
        _test.Eq(target.GetCurrentMovePoints(), 0, "unpaid displacement preserves movement pool");
        runtime._movement_service.HandleMoveCommand(target, new BattleCommand {
            command_type = "move", unit_id = target.unit_id, target_coord = coords[0]
        }, batch);
        _test.Eq(facts.Count, 2, "unaffordable movement emits no payment fact");
        runtime.ApplyGroundTerrainEffectsResultTyped(source, skill, new[] { effect }, new[] { new Vector2I(3,0) }, batch);
        _test.Eq(state.GetCell(coords[0]).timed_terrain_effects.Count, 0, "valid recast atomically removes old cells");
        _test.True(state.GetCell(new Vector2I(3,0)).timed_terrain_effects.Single().field_instance_id != first.field_instance_id,
            "valid recast creates a distinct instance");
        _test.Eq(state.terrain_field_creation_sequence, 2L, "valid recast advances allocator once");
        state.timeline.current_tu = first.field_created_tu + effect.DurationTu;
        _test.Eq(runtime._terrain_effect_system.GetMoveCostDeltaForUnitTarget(target, new Vector2I(3,0)), 0,
            "same instant expiry query is inactive before timer processing");
        runtime._terrain_effect_system.ProcessTimedTerrainEffects(batch);
        _test.Eq(state.GetCell(new Vector2I(3,0)).timed_terrain_effects.Count, 0, "timer removes expired cells");
        var detached = BattleDetachedPreviewState.Create(state).State;
        _test.Eq(detached.terrain_field_creation_sequence, state.terrain_field_creation_sequence, "detached clone retains allocator");
    }
}


