using System;
using System.Linq;
using Godot;

public partial class run_equipment_spell_completion_guard_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestOnlyPaidCompletedNormalSpellsQualify();
            TestRootSettlementWaitsForLateReactions(false);
            TestRootSettlementWaitsForLateReactions(true);
            TestStrongerPoolStillConsumesFirstCompletion();
            TestSourceRemovalRebindAndTransferPreserveAllowance();
            TestInactiveFrozenSourceCannotGrant();
            TestRemovedWearerCannotReceiveCompletion();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Equipment spell completion guard regression"));
    }

    private void TestOnlyPaidCompletedNormalSpellsQualify()
    {
        using var f = new Fixture();
        var nonSpell = f.Cast(); nonSpell.IsSpell = false;
        var internalCast = f.Cast(); internalCast.IsEquipmentTriggered = true;
        var uncommitted = f.Cast(); uncommitted.Committed = false;
        var interrupted = f.Cast(); interrupted.ResolutionCompleted = false;
        var free = f.Cast(); free.PaidMp = 0;
        foreach (var cast in new[] { nonSpell, internalCast, uncommitted, interrupted, free })
            BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, cast, 0);
        _test.Eq(f.Used, 0, "Non-spell, internal, uncommitted, interrupted and zero-MP casts never consume protection.");
        _test.Eq(f.Hp, 0, "Ineligible casts never grant temporary HP.");

        var completedMiss = f.Cast(); // No damaged enemies: a legal miss or successful save still completed.
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, completedMiss, 10);
        _test.Eq(f.Hp, 25, "Completed positive-MP spells qualify without hit or damage requirements.");
        _test.Eq(f.Used, 1, "The first eligible completion consumes one instance allowance.");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Wearer, 10).ExpiresTu, 190, "Protection lasts the configured 180 TU.");
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, completedMiss, 20);
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, f.Cast(), 20);
        _test.Eq(f.Used, 1, "Duplicate completion and further spells do not consume again.");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Wearer, 20).ExpiresTu, 190, "Further spells do not refresh the pool.");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Wearer, 190).Remaining, 0, "The pool expires at its exact TU.");
    }

    private void TestRootSettlementWaitsForLateReactions(bool defeated)
    {
        using var f = new Fixture();
        var cast = f.Cast();
        var original = f.Runtime._attackActionCoordinator.RootCompleted;
        f.Runtime._attackActionCoordinator.RootCompleted = (root, batch) =>
        {
            original?.Invoke(root, batch);
            _test.Eq(f.Hp, 0, "Protection is absent while root-completed reactions are still running.");
            _test.Eq(f.Used, 0, "No allowance is consumed before late root reactions settle.");
            if (defeated) f.Wearer.MarkDead();
        };
        using var events = new BattleEventBatch();
        using (var boundary = f.Runtime.BeginReactionBoundary(events))
        using (f.Runtime.EffectExecutionContext.Push(BattleEffectOrigin.PlayerCommand()))
        {
            f.Wearer.EquipmentSpellCast = cast;
            BattleEquipmentSpellRules.Complete(f.Service, f.Wearer, 0);
            f.Wearer.EquipmentSpellCast = null;
            _test.False(cast.CompletionSettled, "The cast is deferred to root settlement.");
            boundary.Complete();
        }
        _test.True(cast.CompletionSettled, "The frozen cast settles after its command scope has ended.");
        _test.Eq(f.Hp, defeated ? 0 : 25, "Only the wearer surviving all late reactions receives protection.");
        _test.Eq(f.Used, defeated ? 0 : 1, "Late defeat does not consume protection.");
        f.Runtime._attackActionCoordinator.RootCompleted = original;
    }

    private void TestStrongerPoolStillConsumesFirstCompletion()
    {
        using var f = new Fixture();
        var other = new BattleTemporaryHitPointSourceIdentity(f.Wearer.unit_id, "other-instance", "other-ability");
        BattleTemporaryHitPointService.Grant(f.Wearer, 40, 360, other, 0);
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, f.Cast(), 0);
        _test.Eq(f.Hp, 40, "The canonical stronger pool remains in place.");
        _test.Eq(BattleTemporaryHitPointService.Read(f.Wearer, 0).SourceIdentity, other,
            "An ineffective grant does not steal the stronger pool's source identity.");
        _test.Eq(f.Used, 1, "The first qualifying completion consumes the allowance even under a stronger pool.");
        BattleTemporaryHitPointService.Clear(f.Wearer);
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, f.Cast(), 1);
        _test.Eq(f.Hp, 0, "The missed grant cannot be banked for after the stronger pool disappears.");
    }

    private void TestSourceRemovalRebindAndTransferPreserveAllowance()
    {
        using var f = new Fixture();
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, f.Cast(), 0);
        f.Wearer.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
        var changed = f.Service.ClearSourceBoundStatusesForRemovedEquipmentSources(f.State, f.Wearer);
        _test.True(changed.Contains(f.Wearer.unit_id), "Source removal reports the temporary-HP mutation.");
        _test.Eq(f.Hp, 0, "Removing the granting source immediately clears its protection.");
        f.Equip(f.Wearer, "rebound-source");
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, f.Cast("rebound-source"), 1);
        _test.Eq(f.Hp, 0, "Rebinding the same real instance cannot refresh its battle allowance.");
        f.Wearer.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
        f.Equip(f.Ally, "transferred-source");
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Ally, f.Cast("transferred-source"), 2);
        _test.Eq(BattleTemporaryHitPointService.Read(f.Ally, 2).Remaining, 0,
            "Transferring the real instance to another wearer cannot refresh protection.");
        _test.Eq(f.Used, 1, "Projection and transfer leave the instance battle ledger intact.");
    }

    private void TestInactiveFrozenSourceCannotGrant()
    {
        using var f = new Fixture();
        var cast = f.Cast();
        f.Wearer.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, cast, 0);
        _test.Eq(f.Hp, 0, "A frozen cast cannot grant protection after its source is removed.");
        _test.Eq(f.Used, 0, "An inactive source does not consume the allowance.");
        f.Equip(f.Wearer, "restored-source");
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, f.Cast("restored-source"), 1);
        _test.Eq(f.Hp, 25, "A later eligible cast can consume the still-unused allowance.");
        f.Wearer.ReplaceEquipmentAbilityProjectionTyped(Array.Empty<BattleEquipmentAbilitySourceState>(), null);
        var changed = f.Service.ClearSourceBoundStatusesForInactiveSources(f.State);
        _test.True(changed.Contains(f.Wearer.unit_id), "Inactive-source reconciliation reports the pool removal.");
        _test.Eq(f.Hp, 0, "Inactive-source reconciliation also clears bound protection.");
    }

    private void TestRemovedWearerCannotReceiveCompletion()
    {
        using var f = new Fixture();
        var cast = f.Cast();
        _test.True(f.State.RemoveUnit(f.Wearer.unit_id), "The wearer is removed before its root settles.");
        BattleEquipmentSpellRules.SettleCompletion(f.Service, f.Wearer, cast, 0);
        _test.Eq(f.Hp, 0, "A removed wearer cannot receive a reward through a stale cast reference.");
        _test.Eq(f.Used, 0, "A removed wearer's instance allowance remains unused.");
        f.State.SetUnit(f.Wearer);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly BattleTestFixture _battle;
        internal readonly BattleUnitState Wearer = BattleTestFixture.BuildUnit("guard-wearer", "player", new(1, 1), currentHp: 100);
        internal readonly BattleUnitState Ally = BattleTestFixture.BuildUnit("guard-ally", "player", new(0, 1), currentHp: 100);
        internal readonly EquipmentSpellModifierDefinition Modifier = new()
        {
            ModifierId = "completion-guard", CompletedPaidSpellTemporaryHpAmount = 25,
            CompletedPaidSpellTemporaryHpDurationTu = 180, CompletedPaidSpellTemporaryHpMaxUsesPerBattle = 1,
            CompletedPaidSpellTemporaryHpUsageKey = "completion-guard-usage",
        };
        internal BattleRuntimeModule Runtime => _battle.Runtime;
        internal BattleState State => _battle.State;
        internal BattleEquipmentAbilityRuntimeService Service => Runtime.GetEquipmentAbilityRuntimeService();
        internal int Used => State.GetEquipmentPeriodUses("guard-instance", Modifier.CompletedPaidSpellTemporaryHpUsageKey);
        internal int Hp => BattleTemporaryHitPointService.Read(Wearer, State.timeline.current_tu).Remaining;

        internal Fixture()
        {
            var enemy = BattleTestFixture.BuildUnit("guard-enemy", "enemy", new(3, 1), currentHp: 100);
            _battle = BattleTestFixture.CreateFlatBattle("completion_guard", new(5, 5), new[] { Wearer, Ally }, new[] { enemy });
            BattleTestFixture.PublishEquipmentAbilityBinding(Runtime, new EquipmentAbilityBindingDefinition
            { BindingId = "guard-binding", Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { Modifier })});
            Equip(Wearer, "guard-source");
        }

        internal void Equip(BattleUnitState unit, string key) => unit.ReplaceEquipmentAbilityProjectionTyped(
            new[] { new BattleEquipmentAbilitySourceState
            {
                EffectiveInstanceKey = key, SourceEquipmentInstanceId = "guard-instance",
                SourceKind = EquipmentAbilitySourceKind.EnemyBattleOnlyEquipment,
                EquipmentDefId = "guard-probe", AbilityIds = new() { "guard-binding" },
            } }, null);

        internal BattleEquipmentSpellCast Cast(string effectiveKey = "guard-source") => new()
        {
            SkillId = "guard-probe", IsSpell = true, Committed = true, ResolutionCompleted = true, PaidMp = 10,
            Sources = new[] { new BattleEquipmentSpellSource(Modifier, "guard-binding", "guard-instance", effectiveKey) },
        };

        public void Dispose() => _battle.Dispose();
    }
}
