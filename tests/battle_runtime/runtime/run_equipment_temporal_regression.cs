using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_equipment_temporal_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            TestInitialAndGroupedCapacity();
            TestPreparedMoveAndSourceLoss();
            TestFormRefillPreservesProvenance();
            TestAuraClockAndExactExpiry();
            TestMovementGainAndLifecycle();
            TestControlSkipAndStasisPreparation();
            TestAuraBarrierAndPositionEntry();
            TestFormDeathAndForeignStatus();
            TestFormExpiryDuringStasis();
            TestAtomicSwapHasNoIntermediateContact();
            TestSummonedRemovalClearsTransientEquipment();
        }
        catch (Exception ex) { _test.Fail($"Temporal regression crashed: {ex}"); }
        RequestTestExit(_test.Finish("Equipment temporal regression"));
    }

    private void TestInitialAndGroupedCapacity()
    {
        using var f = new Fixture();
        _test.Eq(f.Unit.GetActionProgressTyped(), 5, "Initial progress applies before first timeline advance.");
        _test.Eq(f.Unit.GetMovePointCapacity(), 9, "Base 6 plus max weather 3, not 3+2.");
        f.Runtime.SetupStateForTests(f.State);
        _test.Eq(f.Unit.GetActionProgressTyped(), 5, "Rebinding the same battle cannot refresh initial progress.");
        f.State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 30));
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Unit.GetMovePointCapacity(), 6, "Calm weather removes only conditional capacity.");
    }

    private void TestPreparedMoveAndSourceLoss()
    {
        using var f = new Fixture();
        int moves = f.Unit.GetCurrentMovePoints();
        f.Granted("tailwind", "prepare");
        _test.Eq(f.Unit.GetMovePointCapacity(), 9, "Preparation is not an immediate capacity bonus.");
        _test.Eq(f.Unit.GetCurrentMovePoints(), moves, "Preparation never refills points.");
        _test.True(f.Unit.EquipmentTemporalState.HasMovePreparation("prepare"), "Pending preparation is visible.");
        f.Runtime.OnEquipmentActivationStarted(f.Unit);
        _test.Eq(f.Unit.GetMovePointCapacity(), 11, "Exactly the next activation gains two capacity.");
        f.Unit.SetCurrentMovePoints(11);
        f.Runtime.OnEquipmentActivationEnded(f.Unit);
        _test.Eq(f.Unit.GetMovePointCapacity(), 9, "Activation end removes preparation even if no move was used.");
        _test.False(f.Unit.EquipmentTemporalState.HasMovePreparation("prepare"), "Preparation cannot survive its active turn.");
        f.Granted("tailwind", "prepare");
        f.RemoveBinding("tailwind");
        _test.False(f.Unit.EquipmentTemporalState.HasMovePreparation("prepare"), "Removing source cancels pending preparation.");
    }

    private void TestFormRefillPreservesProvenance()
    {
        using var f = new Fixture();
        f.Unit.EquipmentChargeState.Add("pool", 3, "instance:body::body", true);
        _test.Eq(f.Unit.EquipmentChargeState.Pending("pool"), 1, "Body charge starts delayed.");
        f.InstallForm();
        f.Granted("form_binding", "form_skill");
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 3, "Form matures and fills to three.");
        _test.Eq(f.Unit.EquipmentChargeState.Pending("pool"), 0, "Existing body charge matures early.");
        f.Unit.EraseStatusEffect("form");
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 2, "Expiry removes only the form-owned token.");
        _test.True(f.Unit.EquipmentChargeState.Pools["pool"].Tokens.Any(t => t.SourceKey == "instance:body::body"), "Matured body token retains provenance.");
        _test.Eq(f.Unit.GetMovePointCapacity(), 9, "Form capacity ends with its status.");
    }

    private void TestAuraClockAndExactExpiry()
    {
        using var f = new Fixture();
        f.InstallForm();
        int hp = f.Enemy.GetCurrentHp();
        f.Granted("form_binding", "form_skill");
        _test.Eq(f.Enemy.GetCurrentHp(), hp - 1, "Form immediately contacts nearby enemy once.");
        f.Runtime.ProcessTimedEquipmentEffects(new BattleEventBatch());
        _test.Eq(f.Enemy.GetCurrentHp(), hp - 1, "Repeated queries in the same TU cannot pulse again.");
        f.AdvanceTimeline(120);
        _test.Eq(f.Enemy.GetCurrentHp(), hp - 2, "Coarse tick still reaches exact 120 TU pulse.");
        f.AdvanceTimeline(120);
        _test.False(f.Unit.HasStatusEffect("form"), "Status expires exactly at 240 TU.");
        _test.Eq(f.Enemy.GetCurrentHp(), hp - 2, "Expiry resolves before the otherwise due 240 TU pulse.");
        _test.Eq(f.Unit.EquipmentTemporalState.Auras.Count, 0, "Expiry clears all source target clocks.");
    }

    private void TestMovementGainAndLifecycle()
    {
        using var f = new Fixture();
        var keys = f.Runtime.CaptureEquipmentMoveSources(f.Unit);
        f.Runtime.OnEquipmentOrdinaryMoveEnded(f.Unit, new(1, 1), new(4, 1), true, keys);
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 2, "Three net voluntary cells grant a charge.");
        f.Runtime.OnEquipmentOrdinaryMoveEnded(f.Unit, new(1, 1), new(4, 1), true, keys);
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 2, "Same TU movement cannot bypass cooldown.");
        f.State.timeline.current_tu = 80;
        f.Runtime.OnEquipmentOrdinaryMoveEnded(f.Unit, new(1, 1), new(4, 1), false, keys);
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 2, "Locked/forced movement never charges.");
        f.Runtime.OnEquipmentOrdinaryMoveEnded(f.Unit, new(1, 1), new(4, 1), true, new HashSet<string>());
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 2, "A source acquired only at move end cannot charge.");
        f.Runtime.OnEquipmentOrdinaryMoveEnded(f.Unit, new(1, 1), new(4, 1), true, keys);
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 3, "Exact cooldown boundary allows gain.");
        f.Unit.MarkDead();
        f.Runtime._clear_defeated_unit(f.Unit, new BattleEventBatch());
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 0, "Death clears all charges.");
        _test.Eq(f.Unit.EquipmentChargeState.NextMoveChargeTu["pool"], 160, "Death preserves cooldown history.");
        _test.True(f.Unit.EquipmentChargeState.BattleStartProcessed, "Death preserves initial reward ledger.");
    }

    private void TestControlSkipAndStasisPreparation()
    {
        using var f = new Fixture();
        f.Granted("tailwind", "prepare");
        f.Unit.SetStatusEffect(new BattleStatusEffectState { status_id = "time_stasis", duration = 60, stacks = 1 });
        f.State.timeline.ready_unit_ids.Add(f.Unit.unit_id);
        f.Boundary(batch => f.Runtime._timeline_driver.ActivateNextReadyUnit(batch),
            BattleEffectOrigin.Timeline("ready_unit_activation"));
        _test.True(f.Unit.EquipmentTemporalState.HasMovePreparation("prepare"), "Stasis does not create an activation or consume preparation.");
        f.Unit.EraseStatusEffect("time_stasis");
        f.Unit.SetStatusEffect(new BattleStatusEffectState { status_id = "paralyzed", duration = 60, stacks = 1 });
        f.State.timeline.ready_unit_ids.Add(f.Unit.unit_id);
        f.Boundary(batch => f.Runtime._timeline_driver.ActivateNextReadyUnit(batch),
            BattleEffectOrigin.Timeline("ready_unit_activation"));
        _test.False(f.Unit.EquipmentTemporalState.HasMovePreparation("prepare"), "A control-skipped activation consumes and clears preparation.");
        _test.Eq(f.Unit.GetMovePointCapacity(), 9, "Skipped activation cannot leak the capacity bonus.");
    }

    private void TestAuraBarrierAndPositionEntry()
    {
        using var f = new Fixture();
        var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "test_aura_wall", ProfileId = "test_aura_wall",
            SourceUnitId = "other", AnchorCoord = f.Unit.GetAnchorCoord(), RadiusCells = 0,
            AreaPattern = "diamond", RemainingTu = 240, CatchAllProjectedEffects = true };
        barrier.SetLayers(new[] { new BattleBarrierLayerState { LayerId = "wall", Order = 1 } });
        f.State.PutLayeredBarrierField("test_aura_wall", barrier);
        f.InstallForm();
        f.Granted("form_binding", "form_skill");
        _test.Eq(f.Enemy.GetCurrentHp(), 100, "A projected-effect barrier blocks the aura across its boundary.");
        f.State.RemoveLayeredBarrierFieldPayload("test_aura_wall");
        f.Runtime.ProcessTimedEquipmentEffects(new BattleEventBatch());
        _test.Eq(f.Enemy.GetCurrentHp(), 99, "An unblocked target is hit immediately; blocked attempts did not start cooldown.");
        f.State.timeline.current_tu = 120;
        var batch = new BattleEventBatch();
        using var boundary = f.Runtime.BeginReactionBoundary(batch);
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Enemy, new(8, 8));
        _test.Eq(f.Enemy.GetCurrentHp(), 99, "A remote landing cannot receive aura damage.");
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Enemy, new(3, 2));
        _test.Eq(f.Enemy.GetCurrentHp(), 98, "Forced entry is checked at the committed landing position.");
        boundary.Complete();
    }

    private void TestFormDeathAndForeignStatus()
    {
        using var f = new Fixture();
        f.InstallForm();
        f.Granted("form_binding", "form_skill");
        f.Unit.MarkDead();
        f.Runtime._clear_defeated_unit(f.Unit, new BattleEventBatch());
        _test.False(f.Unit.HasStatusEffect("form"), "Death removes the exact source-owned form status.");
        f.Unit.ReviveWithHp(100, 100);
        f.Runtime.ReconcileEquipmentTemporalState();
        int hp = f.Enemy.GetCurrentHp();
        f.State.timeline.current_tu = 120;
        f.Runtime.ProcessTimedEquipmentEffects(new BattleEventBatch());
        _test.Eq(f.Enemy.GetCurrentHp(), hp, "Revival cannot restart an ended form aura.");
        f.Unit.SetStatusEffect(new BattleStatusEffectState { status_id = "form", duration = 240, stacks = 1,
            source_provenance_unit_id = f.Unit.unit_id, source_provenance_binding_id = "form_binding",
            source_provenance_effective_key = "another-instance", source_provenance_source_kind = "player_persistent_equipment" });
        f.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(f.Unit.EquipmentTemporalState.BoundStatuses.Count, 0, "Another instance's same-named status cannot activate this source.");
        _test.Eq(f.Unit.GetMovePointCapacity(), 9, "Foreign status grants no form capacity.");
    }

    private void TestFormExpiryDuringStasis()
    {
        using var f = new Fixture();
        f.InstallForm();
        f.Granted("form_binding", "form_skill");
        f.Unit.SetStatusEffect(new BattleStatusEffectState { status_id = "time_stasis", duration = 600, stacks = 1 });
        f.AdvanceTimeline(240);
        _test.False(f.Unit.HasStatusEffect("form"), "Stasis cannot extend the absolute form deadline.");
        _test.Eq(f.Enemy.GetCurrentHp(), 98, "A stationary form has only its immediate and 120 TU pulses during stasis.");
    }

    private void TestAtomicSwapHasNoIntermediateContact()
    {
        using var f = new Fixture();
        f.Runtime.GetGridService().MoveUnitForce(f.State, f.Enemy, new(8, 8));
        f.InstallForm();
        f.Granted("form_binding", "form_skill");
        f.Boundary(batch => _test.True(f.Runtime._special_skill_resolver.SwapUnitPositions(f.Unit, f.Enemy, batch), "Distant swap succeeds."));
        _test.Eq(f.Enemy.GetCurrentHp(), 100, "Atomic swap never exposes overlapping intermediate positions to the aura.");
    }

    private void TestSummonedRemovalClearsTransientEquipment()
    {
        using var f = new Fixture();
        f.InstallForm();
        f.Granted("form_binding", "form_skill");
        f.Granted("tailwind", "prepare");
        f.Runtime.RemoveSummonedUnitFromBattle(f.Unit, new BattleEventBatch());
        _test.Eq(f.Unit.EquipmentChargeState.Available("pool"), 0, "Banish/removal clears charge tokens immediately.");
        _test.Eq(f.Unit.EquipmentTemporalState.Auras.Count, 0, "Banish/removal clears aura clocks immediately.");
        _test.False(f.Unit.EquipmentTemporalState.HasMovePreparation("prepare"), "Banish/removal clears pending movement.");
        _test.False(f.Unit.HasStatusEffect("form"), "Banish/removal erases the source-owned form.");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Unit, Enemy;
        private readonly List<BattleEquipmentAbilitySourceState> _sources = new();
        internal Fixture()
        {
            var profiles = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                ["base"] = new() { BindingId = "base", Profiles = new EquipmentAbilityBindingProfileSet.Builder().Add(new EquipmentTemporalProfileDefinition { ProfileId = "initiative", InitialActionProgress = 5 }).Add(new EquipmentChargeProfileDefinition { ProfileId = "battery", PoolId = "pool", Capacity = 3, InitialTokens = 1, MoveMinDistance = 3, MoveCooldownTu = 80, AllowsDischarge = true, DischargeDiceCount = 1, DischargeDiceSides = 6, DischargeDamageTag = "lightning" }).Build() },
                ["body"] = new() { BindingId = "body", Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentChargeProfileDefinition { ProfileId = "absorb", PoolId = "pool", Capacity = 3 }) },
                ["feet"] = new() { BindingId = "feet", Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentTemporalProfileDefinition { ProfileId = "weather", MovementCapacityBonus = 3, EnvironmentTag = "storm", ReplacementGroupId = "weather_move" }) },
                ["cloak"] = new() { BindingId = "cloak", Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentTemporalProfileDefinition { ProfileId = "weather", MovementCapacityBonus = 2, EnvironmentTag = "storm", ReplacementGroupId = "weather_move" }) },
                ["tailwind"] = new() { BindingId = "tailwind", Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentTemporalProfileDefinition { ProfileId = "prepared", PreparedMoveSkillId = "prepare", PreparedMoveBonus = 2 }) },
                ["form_binding"] = new() { BindingId = "form_binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new EquipmentTemporalProfileDefinition { ProfileId = "form_profile", RequiredStatusId = "form", RefillOnSkillId = "form_skill", RefillChargePoolId = "pool", MovementCapacityBonus = 2, DamageAuraRadius = 2, DamageAuraDiceCount = 1, DamageAuraDiceSides = 1, DamageAuraTag = "lightning", DamageAuraIntervalTu = 120 }) },
            };
            Runtime.setup(equipment_ability_bindings: profiles);
            Unit = BattleTestFixture.BuildUnit("holder", "ally", new(2, 2), currentAp: 3, currentHp: 100);
            Unit.attribute_snapshot.SetValue(AttributeContentRules.MovePointCapacityBonus, 4);
            Enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(3, 2), currentHp: 100);
            foreach (StringName id in profiles.Keys) _sources.Add(new BattleEquipmentAbilitySourceState { EffectiveInstanceKey = $"instance:{id}", EquipmentDefId = $"item:{id}", SourceEquipmentInstanceId = $"instance:{id}", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment, AbilityIds = new List<StringName> { id } });
            Unit.ReplaceEquipmentAbilityProjectionTyped(_sources, null);
            State = BattleTestFixture.BuildFlatState("temporal_test", new(9, 9));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(new StringName[] { "storm" }, 30));
            BattleTestFixture.InstallUnits(State, new[] { Unit }, new[] { Enemy });
            Runtime.SetupStateForTests(State);
        }
        internal void InstallForm() => Unit.SetStatusEffect(new BattleStatusEffectState
        {
            status_id = "form", duration = 240, stacks = 1, remove_on_source_deactivated = true,
            source_provenance_unit_id = Unit.unit_id, source_provenance_binding_id = "form_binding",
            source_provenance_effective_key = "instance:form_binding", source_provenance_source_kind = "player_persistent_equipment",
        });
        internal void Boundary(Action<BattleEventBatch> action, BattleEffectOrigin origin = null)
        {
            using var batch = new BattleEventBatch();
            BattleReactionRootTestHelper.ExecuteInReactionRoot(Runtime, batch,
                origin ?? BattleEffectOrigin.PlayerCommand(), () => action(batch));
        }
        internal void AdvanceTimeline(int tuDelta) => Boundary(
            batch => Runtime._timeline_driver.ApplyTimelineStep(batch, tuDelta),
            BattleEffectOrigin.Timeline("timeline_tick"));
        internal void Granted(StringName binding, StringName skill) => Boundary(batch => Runtime.OnEquipmentTemporalGrantedSkill(new BattleEquipmentAbilityGrantedSkillUsedContext { SourceUnit = Unit, BindingId = binding, SkillId = skill, BattleState = State, Batch = batch }));
        internal void RemoveBinding(StringName binding)
        {
            _sources.RemoveAll(s => s.AbilityIds.Contains(binding));
            Unit.ReplaceEquipmentAbilityProjectionTyped(_sources, null);
            Runtime.ReconcileEquipmentTemporalState();
        }
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
