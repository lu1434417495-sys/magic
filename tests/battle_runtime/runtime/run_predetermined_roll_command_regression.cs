using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_predetermined_roll_command_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);
    private void Run()
    {
        try
        {
            FreePreparationSharesTheNormalActionAllowance(true);
            FreePreparationSharesTheNormalActionAllowance(false);
            InvalidTargetsAndStaleSourcesDoNotSpend();
            InitialEligibilityAndProjectionChangesDoNotRefill();
            MirrorDailyUseFollowsThePhysicalInstance();
        }
        catch (Exception ex) { _test.Fail(ex.ToString()); }
        RequestTestExit(_test.Finish("Predetermined roll command regression"));
    }
    private void FreePreparationSharesTheNormalActionAllowance(bool mirrorFirst)
    {
        using var fixture = new Fixture();
        fixture.Source.SetCurrentAp(0);
        int tu = fixture.State.timeline.current_tu;
        long activation = fixture.State.PredeterminedRolls.GetNormalActivation(fixture.Source.unit_id);
        var first = fixture.Command(mirrorFirst, fixture.Ally, PredeterminedCheckKind.Attack);
        var preview = fixture.Runtime.PreviewCommand(first);
        _test.True(preview.allowed, "zero AP preparation preview is legal in an accepted normal action");
        _test.Eq(fixture.MirrorUses(), 0, "preview cannot commit mirror daily use");
        _test.True(fixture.State.PredeterminedRolls.HasPreparationAvailable(fixture.Source.unit_id), "preview cannot spend shared preparation allowance");
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 0, "preview cannot grant live roll");
        using (fixture.Runtime.IssueCommand(first)) { }
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 1, "formal command grants next check");
        _test.Eq(fixture.Source.GetCurrentAp(), 0, "free preparation keeps zero AP unchanged");
        _test.Eq(fixture.State.timeline.current_tu, tu, "free preparation does not advance timeline");
        _test.Eq(fixture.State.active_unit_id, fixture.Source.unit_id, "free preparation retains active actor");
        _test.Eq(fixture.State.PhaseKind, BattlePhaseKind.UnitActing, "free preparation does not end action");
        _test.Eq(fixture.State.PredeterminedRolls.GetNormalActivation(fixture.Source.unit_id), activation, "free preparation does not fabricate a new normal action");
        var second = fixture.Command(!mirrorFirst, fixture.Ally, PredeterminedCheckKind.SavingThrow);
        _test.False(fixture.Runtime.PreviewCommand(second).allowed, "mirror and pool share one preparation window in either order");
        using (fixture.Runtime.IssueCommand(second)) { }
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 1, "second command does not add another kind");
        _test.Eq(fixture.MirrorUses(), mirrorFirst ? 1 : 0, "rejected alternative never commits daily resource");
    }
    private void InvalidTargetsAndStaleSourcesDoNotSpend()
    {
        using var fixture = new Fixture();
        var enemyAttack = fixture.Command(false, fixture.Enemy, PredeterminedCheckKind.Attack);
        _test.False(fixture.Runtime.PreviewCommand(enemyAttack).allowed, "pool cannot assign enemy attack check");
        using (fixture.Runtime.IssueCommand(enemyAttack)) { }
        _test.True(fixture.State.PredeterminedRolls.HasPreparationAvailable(fixture.Source.unit_id), "invalid relationship leaves allowance intact");
        var enemyMirror = fixture.Command(true, fixture.Enemy, PredeterminedCheckKind.SavingThrow);
        _test.False(fixture.Runtime.PreviewCommand(enemyMirror).allowed, "mirror cannot assign enemy save");
        using (fixture.Runtime.IssueCommand(enemyMirror)) { }
        _test.Eq(fixture.MirrorUses(), 0, "invalid mirror target spends no daily resource");
        var pending = fixture.Command(false, fixture.Ally, PredeterminedCheckKind.Attack);
        _test.True(fixture.Runtime.PreviewCommand(pending).allowed, "initial source supports legal command");
        fixture.Project(fixture.Source, pool: false, mirror: true);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        using (fixture.Runtime.IssueCommand(pending)) { }
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 0, "source removed after preview fails formal revalidation");
        _test.True(fixture.State.PredeterminedRolls.HasPreparationAvailable(fixture.Source.unit_id), "stale selection does not spend allowance");
        fixture.Source.SetStatusEffect(new BattleStatusEffectState { status_id = "paralyzed", duration = 120, stacks = 1, skip_turn = true });
        var skippedCommand = fixture.Command(true, fixture.Ally, PredeterminedCheckKind.Attack);
        _test.True(BattleStatusSemanticTable.HasSkipTurnControl(fixture.Source), "fixture carries the formal skip-turn flag");
        _test.False(fixture.Runtime.PreviewCommand(skippedCommand).allowed,
            "skipped actor cannot prepare even if previously accepted");
        using (fixture.Runtime.IssueCommand(skippedCommand)) { }
        _test.Eq(fixture.MirrorUses(), 0, "skipped actor's rejected execution does not consume daily usage");
        _test.True(fixture.State.PredeterminedRolls.HasPreparationAvailable(fixture.Source.unit_id),
            "skipped actor's rejected execution preserves shared preparation quota");
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 0,
            "skipped actor's rejected execution grants no preparation");
    }
    private void InitialEligibilityAndProjectionChangesDoNotRefill()
    {
        using (var late = new Fixture(startWithPool: false))
        {
            late.Project(late.Source, pool: true, mirror: true);
            late.Runtime.ReconcileEquipmentTemporalState();
            late.Runtime.SetupStateForTests(late.State);
            late.Accept(late.Source);
            _test.False(late.Runtime.GetPredeterminedRollOptions().Any(o => o.OptionId.StartsWith("pool:") && o.IsAvailable),
                "late six-piece qualification and repeated setup cannot initialize a new pool");
        }
        using var fixture = new Fixture();
        var pending = fixture.Command(false, fixture.Ally, PredeterminedCheckKind.Attack);
        using (fixture.Runtime.IssueCommand(pending)) { }
        int value = fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Single().NaturalRoll;
        fixture.Project(fixture.Source, pool: true, mirror: true, full: true);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        fixture.Accept(fixture.Source);
        _test.Eq(fixture.Runtime.GetPredeterminedRollOptions().Count(o => o.OptionId.StartsWith("pool:") && o.IsAvailable), 5,
            "six-to-ten upgrade adds only two slots and preserves one spent slot");
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Single().NaturalRoll, value,
            "upgrade cannot change granted natural roll");
        fixture.Project(fixture.Source, pool: false, mirror: true);
        fixture.Project(fixture.Ally, pool: true, mirror: false, full: true);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        fixture.Accept(fixture.Ally);
        _test.False(fixture.Runtime.GetPredeterminedRollOptions().Any(o => o.OptionId.StartsWith("pool:") && o.IsAvailable),
            "transferee cannot use another wearer's pool");
        fixture.Source.MarkDead();
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 1, "source death preserves already assigned target blessing");
        fixture.Source.ReviveWithHp(100, 100);
        fixture.Project(fixture.Source, pool: true, mirror: true, full: true);
        fixture.Project(fixture.Ally, pool: false, mirror: false);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        fixture.Accept(fixture.Source);
        _test.Eq(fixture.Runtime.GetPredeterminedRollOptions().Count(o => o.OptionId.StartsWith("pool:") && o.IsAvailable), 5,
            "revival and returned equipment preserve remaining pool budget");
        fixture.Ally.MarkDead();
        _test.Eq(fixture.Runtime.GetPredeterminedRollAssignments(fixture.Ally.unit_id).Count, 0, "target death removes its preparation");
    }
    private void MirrorDailyUseFollowsThePhysicalInstance()
    {
        using var fixture = new Fixture();
        using (fixture.Runtime.IssueCommand(fixture.Command(true, fixture.Ally, PredeterminedCheckKind.Attack))) { }
        fixture.Accept(fixture.Source);
        using (fixture.Runtime.IssueCommand(fixture.Command(true, fixture.Ally, PredeterminedCheckKind.SavingThrow))) { }
        _test.Eq(fixture.MirrorUses(), 2, "two accepted actions consume the mirror's two daily uses");
        var instance = fixture.Source.GetEquipmentView().PopEquippedInstance("special_trinket");
        _test.True(instance != null, "physical mirror can be transferred");
        fixture.Ally.GetEquipmentView().SetEquippedEntry("special_trinket", instance.item_id,
            new StringName[] { "special_trinket" }, instance);
        fixture.Project(fixture.Source, pool: true, mirror: false);
        fixture.Project(fixture.Ally, pool: false, mirror: true);
        fixture.Runtime.ReconcileEquipmentTemporalState();
        fixture.Accept(fixture.Ally);
        var mirror = fixture.Runtime.GetPredeterminedRollOptions().Single(o => o.OptionId.StartsWith("fixed:"));
        _test.Eq(mirror.RemainingUses, 0, "daily usage follows physical instance across holder transfer");
        _test.False(mirror.IsAvailable, "new wearer cannot refresh daily usage");
        fixture.State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 2880));
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.True(fixture.Runtime.GetPredeterminedRollOptions().Single(o => o.OptionId.StartsWith("fixed:")).IsAvailable,
            "formal world-day period change exposes refreshed allowance");
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly BattleRuntimeModule Runtime = new();
        internal readonly BattleState State;
        internal readonly BattleUnitState Source = BattleTestFixture.BuildUnit("source", "player", new(1, 1), currentAp: 2, currentHp: 100);
        internal readonly BattleUnitState Ally = BattleTestFixture.BuildUnit("ally", "player", new(2, 1), currentAp: 2, currentHp: 100);
        internal readonly BattleUnitState Enemy = BattleTestFixture.BuildUnit("enemy", "enemy", new(4, 1), currentAp: 2, currentHp: 100);
        internal Fixture(bool startWithPool = true)
        {
            Runtime.setup(equipment_ability_bindings: new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                ["pool6"] = Binding("pool6", Pool(false)), ["pool10"] = Binding("pool10", Pool(true)),
                ["mirror"] = Binding("mirror", new EquipmentPredeterminedRollProfileDefinition
                {
                    Kind = EquipmentPredeterminedRollProfileKind.Fixed, ProfileId = "mirror", DisplayName = "Test mirror",
                    NaturalRoll = 20, Range = 8, DurationTu = 360, AllowEnemySave = false,
                    UsageGroupId = "mirror_daily", UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay, MaxUsesPerPeriod = 2,
                }),
            });
            var instance = EquipmentInstanceState.CreateInstance("item_test_mirror", "mirror_instance");
            Source.GetEquipmentView().SetEquippedEntry("special_trinket", instance.item_id,
                new StringName[] { "special_trinket" }, instance);
            Source.control_mode = Ally.control_mode = "manual";
            Project(Source, startWithPool, mirror: true);
            State = BattleTestFixture.BuildFlatState("predetermined_command", new(8, 5));
            State.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromGlobalTags(Array.Empty<StringName>(), 0));
            BattleTestFixture.InstallUnits(State, new[] { Source, Ally }, new[] { Enemy });
            Runtime.SetupStateForTests(State);
            Accept(Source);
        }
        private static EquipmentAbilityBindingDefinition Binding(string id, EquipmentPredeterminedRollProfileDefinition profile) =>
            new() { BindingId = id, Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { profile })};
        private static EquipmentPredeterminedRollProfileDefinition Pool(bool full) => new()
        {
            Kind = EquipmentPredeterminedRollProfileKind.Pool, ProfileId = full ? "pool10" : "pool6", PoolId = "pool",
            DisplayName = "Test pool", Priority = full ? 100 : 60, Range = 8, DurationTu = 360, AllowEnemySave = true,
            Slots = (full ? new[] { 1, 15, 18, 20, 1, 20 } : new[] { 3, 8, 15, 19 })
                .Select((roll, index) => new EquipmentPredeterminedRollSlotDefinition { SlotId = $"slot{index}", NaturalRoll = roll }).ToArray(),
        };
        internal void Project(BattleUnitState unit, bool pool, bool mirror, bool full = false)
        {
            var sources = new List<BattleEquipmentAbilitySourceState>();
            if (pool) sources.Add(new() { EffectiveInstanceKey = $"set:{unit.unit_id}", EquipmentDefId = "set",
                GearSetId = "set", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentGearSetThreshold,
                AbilityIds = new List<StringName> { full ? "pool10" : "pool6" } });
            if (mirror) sources.Add(new() { EffectiveInstanceKey = "mirror_instance", EquipmentDefId = "item_test_mirror",
                SourceEquipmentInstanceId = "mirror_instance", SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                AbilityIds = new List<StringName> { "mirror" } });
            unit.ReplaceEquipmentAbilityProjectionTyped(sources, Array.Empty<BattleTemporalProgressModifierState>());
        }
        internal void Accept(BattleUnitState unit)
        {
            State.active_unit_id = unit.unit_id;
            State.PhaseKind = BattlePhaseKind.UnitActing;
            Runtime.OnEquipmentActivationAccepted(unit);
        }
        internal BattleCommand Command(bool mirror, BattleUnitState target, PredeterminedCheckKind kind)
        {
            var option = Runtime.GetPredeterminedRollOptions().First(o => o.OptionId.StartsWith(mirror ? "fixed:" : "pool:"));
            BattleCommand command = new()
            {
                CommandKind = BattleCommandKind.PrepareRoll,
                unit_id = State.active_unit_id,
                target_unit_id = target.unit_id,
            };
            command.SetPredeterminedRollSelection(new(option.OptionId, kind));
            return command;
        }
        internal int MirrorUses() => EquipmentAbilityUsageRuntime.GetUsedCount(
            EquipmentAbilityUsageRuntime.FindEquipmentInstance(Source, "mirror_instance"), "mirror_daily",
            EquipmentAbilityUsagePeriodKind.PerWorldDay, EquipmentAbilityUsageRuntime.ResolvePeriodIndex(EquipmentAbilityUsagePeriodKind.PerWorldDay, 0));
        public void Dispose() => BattleTestFixture.DisposeBattleFixture(Runtime, State);
    }
}
