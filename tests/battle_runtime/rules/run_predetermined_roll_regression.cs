using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_predetermined_roll_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize()
    {
        try
        {
            PoolLedgerDoesNotRefill();
            PreparationIsAtomicAndShared();
            ActualAttackConsumesOnlyNaturalCheck();
            ActualSaveHonorsImmunityAndLocksRerolls();
            RecoveryIsFrozenAndExactlyOnce();
            DetachedSequenceAndCodecPreserveState();
            DamagePreviewSequenceConsumesOnlyDetachedGrant();
            CanonicalRepeatPreviewUsesOnlyOneGrant();
            RequestTestExit(_test.Finish("Predetermined natural roll regression"));
        }
        catch (Exception ex)
        {
            ConsoleProcessOutput.WriteFailure(ex.ToString());
            RequestTestExit(_test.Finish("Predetermined natural roll regression", 1));
        }
    }

    private static EquipmentPredeterminedRollSlotDefinition Slot(string id, int roll) => new() { SlotId = id, NaturalRoll = roll };
    private static EquipmentPredeterminedRollSlotDefinition[] BaseSlots() => new[] { Slot("a", 3), Slot("b", 8), Slot("c", 15), Slot("d", 19) };
    private static EquipmentPredeterminedRollSlotDefinition[] FullSlots() => new[] { Slot("a", 1), Slot("b", 15), Slot("c", 18), Slot("d", 20), Slot("e", 1), Slot("f", 20) };
    private static BattleUnitState Unit(string id, string faction = "player")
    {
        var unit = new BattleUnitState { unit_id = id, display_name = id, faction_id = faction, control_mode = "manual" }
            .WithCombatResourcesForTest(hp: 100, mp: 0, stamina: 20, ap: 2, isAlive: true);
        unit.attribute_snapshot.SetValue("hp_max", 100);
        unit.attribute_snapshot.SetValue("mp_max", 100);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("armor_class", 15);
        return unit;
    }
    private static BattleState State(params BattleUnitState[] units)
    {
        var state = new BattleState { battle_id = "predetermined_test" };
        state.SetUnits(units);
        return state;
    }
    private static BattlePredeterminedRollOption Fixed(int roll) => new("fixed:test", "Test", roll, true, "", true)
        { Range = 8, DurationTu = 360, RemainingUses = 2 };
    private void AssignFixed(BattleState state, BattleUnitState source, BattleUnitState target, PredeterminedCheckKind kind, int roll)
    {
        long activation = state.PredeterminedRolls.BeginNormalActivation(source.unit_id);
        var option = Fixed(roll);
        _test.True(BattlePredeterminedRollRules.TryAssign(state, source, target,
            new(option.OptionId, kind), activation, option, "", "", "", 0, null, out _), "fixed grant commits");
    }
    private BattlePredeterminedRollPreparation AssignPool(BattleState state, BattleUnitState source,
        BattleUnitState target, string slotId, PredeterminedCheckKind kind, int recovery = 10)
    {
        long activation = state.PredeterminedRolls.BeginNormalActivation(source.unit_id);
        var option = state.PredeterminedRolls.GetPoolOptions(source.unit_id, "set", "pool", "Test", true, 8, 360)
            .Single(o => o.OptionId == BattlePredeterminedRollState.PoolOptionId(source.unit_id, "set", "pool", slotId));
        _test.True(BattlePredeterminedRollRules.TryAssign(state, source, target, new(option.OptionId, kind),
            activation, option, "set", "pool", slotId, recovery, null, out _), "pool grant commits");
        return BattlePredeterminedRollRules.Peek(state, target, kind);
    }
    private void PoolLedgerDoesNotRefill()
    {
        var source = Unit("source"); var target = Unit("target"); var transferee = Unit("transferee");
        var state = State(source, target, transferee);
        _test.True(state.PredeterminedRolls.InitializePool(source.unit_id, "set", "pool", BaseSlots()), "initial owner gets pool");
        state.PredeterminedRolls.SealInitialRoster();
        _test.False(state.PredeterminedRolls.InitializePool(transferee.unit_id, "set", "pool", FullSlots()), "late qualification cannot create pool");
        var grant = AssignPool(state, source, target, "a", PredeterminedCheckKind.Attack);
        state.PredeterminedRolls.SynchronizePool(source.unit_id, "set", "pool", FullSlots(), true);
        _test.Eq(grant.NaturalRoll, 3, "already granted value is frozen at six pieces");
        state.PredeterminedRolls.SynchronizePool(source.unit_id, "set", "pool", BaseSlots(), true);
        var downgraded = state.PredeterminedRolls.GetPoolOptions(source.unit_id, "set", "pool", "Test", true, 8, 360);
        _test.Eq(downgraded.Count(o => o.IsAvailable), 3, "downgrade disables additional slots without reviving assigned base slot");
        state.PredeterminedRolls.SynchronizePool(source.unit_id, "set", "pool", FullSlots(), true);
        var upgraded = state.PredeterminedRolls.GetPoolOptions(source.unit_id, "set", "pool", "Test", true, 8, 360);
        _test.Eq(upgraded.Count, 6, "repeated upgrade preserves six stable identities");
        _test.Eq(upgraded.Count(o => o.IsAvailable), 5, "assigned slot remains spent across upgrade");
        state.PredeterminedRolls.DisablePools(source.unit_id);
        _test.True(BattlePredeterminedRollRules.Peek(state, target, PredeterminedCheckKind.Attack) != null, "unloading source does not revoke grant");
    }
    private void PreparationIsAtomicAndShared()
    {
        var source = Unit("source"); var target = Unit("target"); var state = State(source, target);
        long activation = state.PredeterminedRolls.BeginNormalActivation(source.unit_id);
        var option = Fixed(20); int commits = 0;
        _test.False(BattlePredeterminedRollRules.TryAssign(state, source, target, new(option.OptionId, PredeterminedCheckKind.Attack),
            activation, option, "", "", "", 0, () => false, out _), "failed external usage rejects grant");
        _test.True(state.PredeterminedRolls.HasPreparationAvailable(source.unit_id), "failed assignment preserves preparation allowance");
        _test.True(BattlePredeterminedRollRules.TryAssign(state, source, target, new(option.OptionId, PredeterminedCheckKind.Attack),
            activation, option, "", "", "", 0, () => { commits++; return true; }, out _), "successful fixed grant spends preparation");
        _test.False(BattlePredeterminedRollRules.TryAssign(state, source, target, new(option.OptionId, PredeterminedCheckKind.SavingThrow),
            activation, option, "", "", "", 0, () => { commits++; return true; }, out _), "duplicate activation rejects even different check kind");
        _test.Eq(commits, 1, "duplicate rejects before daily usage callback");
        state.PredeterminedRolls.BeginNormalActivation(source.unit_id);
        _test.False(BattlePredeterminedRollRules.TryAssign(state, source, target, new(option.OptionId, PredeterminedCheckKind.SavingThrow),
            activation, option, "", "", "", 0, null, out _), "stale accepted action sequence rejects");
        state.timeline.current_tu = 360;
        _test.True(BattlePredeterminedRollRules.Peek(state, target, PredeterminedCheckKind.Attack) == null, "expiry is exclusive at deadline");
        BattlePredeterminedRollRules.CleanupExpired(state);
        _test.True(target.PredeterminedRolls.Get(PredeterminedCheckKind.Attack) == null, "expiry clears owner state");
    }
    private void ActualAttackConsumesOnlyNaturalCheck()
    {
        var source = Unit("source"); var target = Unit("target", "enemy"); var state = State(source, target);
        using var resolver = new BattleHitResolver();
        var check = new AttackCheckInput(requiredRoll: 15, naturalOneAutoMiss: true, naturalTwentyAutoHit: true, critThreshold: 20);
        AssignFixed(state, source, source, PredeterminedCheckKind.Attack, 20);
        var result = resolver.ResolveAttackMetadata(source, target, check, new AttackContext(new[] { 1, 1 })
            { BattleState = state, HasIsDisadvantage = true, IsDisadvantage = true });
        _test.Eq(result.HitRoll, 20, "fixed natural roll overrides disadvantage draws");
        _test.True(result.CriticalHit, "fixed natural twenty uses canonical critical rule");
        _test.True(source.PredeterminedRolls.Get(PredeterminedCheckKind.Attack) == null, "actual natural check consumes grant");
        AssignFixed(state, source, source, PredeterminedCheckKind.Attack, 1);
        source.attribute_snapshot.SetValue("hidden_luck_at_birth", -4);
        int gateDie = FateAttackFormula.CalcCritGateDieSize(-4, false);
        result = resolver.ResolveAttackMetadata(source, target, check,
            new AttackContext(new[] { gateDie }) { BattleState = state });
        _test.True(result.CriticalHit, "independent gate may decide attack before natural d20");
        _test.True(source.PredeterminedRolls.Get(PredeterminedCheckKind.Attack) != null, "gate short circuit preserves pending natural roll");
        result = resolver.ResolveAttackMetadata(source, target, check,
            new AttackContext(new[] { 1, 20 }) { BattleState = state });
        _test.Eq(result.HitRoll, 1, "gate failure reaches fixed natural d20 instead of override queue");
        _test.False(result.AttackSuccess, "fixed one misses despite queued twenty");
        AssignFixed(state, source, source, PredeterminedCheckKind.Attack, 20);
        resolver.ResolveAttackMetadata(source, target, check, new AttackContext { BattleState = state, ForceHitNoCrit = true });
        _test.True(source.PredeterminedRolls.Get(PredeterminedCheckKind.Attack) != null, "no-check hit preserves grant");
    }
    private static CombatEffectDefinition SaveEffect() => TestSkillDefinitionProjection.BuildEffect("damage",
        damageTag: "lightning", power: 10, saveDc: 15, saveAbility: "agility", saveTag: "lightning_spell", savePartialOnSuccess: true);
    private static BattleSaveContext SaveContext(BattleState state, bool preview = false, IBattleEquipmentSaveModifierQuery query = null,
        IBattleEquipmentSaveModifierSink sink = null) => BattleSaveContext.WithSaveRollOverrides(new[] { 20, 20, 20, 20 })
            .WithEquipmentSaveModifierPorts(state, query, sink, preview);
    private void ActualSaveHonorsImmunityAndLocksRerolls()
    {
        var source = Unit("source"); var target = Unit("target", "enemy"); var state = State(source, target);
        AssignFixed(state, source, target, PredeterminedCheckKind.SavingThrow, 1);
        target.AddSaveImmunityTagTyped("lightning_spell");
        var result = BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state));
        _test.True(result.Immune, "immunity remains authoritative");
        _test.True(target.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow) != null, "immunity does not consume natural-check grant");
        target.ResetSaveModifiersTyped();
        target.AddSaveAdvantageTagTyped("lightning_spell");
        var reroll = new RerollPort();
        var probability = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(source, target, SaveEffect(), SaveContext(state, true, reroll, reroll));
        _test.Eq(probability.SuccessProbabilityBasisPoints, 0, "fixed one is deterministic even with advantage and failure reroll");
        _test.Eq(reroll.Commits, 0, "probability is read only");
        result = BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state, false, reroll, reroll));
        _test.Eq(result.NaturalRoll, 1, "fixed save overrides override queue and advantage");
        _test.False(result.WasRerolled, "fixed failed save locks reroll");
        _test.Eq(reroll.Commits, 0, "locked reroll does not consume equipment usage");
        AssignFixed(state, source, target, PredeterminedCheckKind.SavingThrow, 20);
        result = BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state));
        _test.True(result.Success, "natural twenty succeeds");
    }
    private void RecoveryIsFrozenAndExactlyOnce()
    {
        var source = Unit("source"); var target = Unit("target", "enemy"); var state = State(source, target);
        state.PredeterminedRolls.InitializePool(source.unit_id, "set", "pool", FullSlots());
        var grant = AssignPool(state, source, target, "a", PredeterminedCheckKind.SavingThrow);
        state.PredeterminedRolls.DisablePools(source.unit_id);
        BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state));
        _test.Eq(source.GetCurrentMp(), 10, "authorized grant recovers MP after source removed");
        _test.Eq(BattlePredeterminedRollRules.Complete(state, grant), 0, "duplicate completion cannot redeem twice");
        _test.Eq(state.PredeterminedRolls.DrainChangedUnitIds().Count, 1, "recovery queues one source notification after resource commit");
        _test.Eq(state.PredeterminedRolls.DrainChangedUnitIds().Count, 0, "changed notifications drain without redeeming again");
        state.PredeterminedRolls.SynchronizePool(source.unit_id, "set", "pool", FullSlots(), true);
        source.SetCurrentMp(100);
        grant = AssignPool(state, source, target, "b", PredeterminedCheckKind.SavingThrow);
        BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state));
        source.SetCurrentMp(0);
        _test.Eq(BattlePredeterminedRollRules.Complete(state, grant), 0, "full MP still permanently redeems grant");
        grant = AssignPool(state, source, target, "c", PredeterminedCheckKind.SavingThrow, recovery: 0);
        BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state));
        _test.Eq(source.GetCurrentMp(), 0, "assignment without recovery authorization never acquires it later");
        grant = AssignPool(state, source, target, "d", PredeterminedCheckKind.SavingThrow);
        source.MarkDead();
        BattleSaveResolver.ResolveSaveResult(source, target, SaveEffect(), SaveContext(state));
        _test.Eq(source.GetCurrentMp(), 0, "dead source gets no recovery");
        target.MarkDead();
        _test.True(target.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow) == null, "death clears target state immediately");
    }
    private void DetachedSequenceAndCodecPreserveState()
    {
        var source = Unit("source"); var target = Unit("target", "enemy"); var third = Unit("third"); var state = State(source, target, third);
        state.PredeterminedRolls.InitializePool(third.unit_id, "set", "pool", FullSlots());
        state.PredeterminedRolls.SealInitialRoster();
        AssignPool(state, third, target, "a", PredeterminedCheckKind.SavingThrow);
        var detached = BattleDetachedPreviewState.Create(state, source, target);
        var previewTarget = detached.GetUnit(target.unit_id);
        var first = BattleSaveResolver.ResolveSaveResult(detached.GetUnit(source.unit_id), previewTarget, SaveEffect(), SaveContext(detached.State, true));
        var second = BattleSaveResolver.ResolveSaveResult(detached.GetUnit(source.unit_id), previewTarget, SaveEffect(), SaveContext(detached.State, true));
        _test.Eq(first.NaturalRoll, 1, "detached first check uses fixed die");
        _test.Eq(second.NaturalRoll, 20, "detached second check resumes ordinary dice");
        _test.Eq(detached.GetUnit(third.unit_id).GetCurrentMp(), 10, "detached includes original assigner outside attacking pair");
        _test.Eq(third.GetCurrentMp(), 0, "preview does not change live assigner MP");
        _test.True(target.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow) != null, "preview does not consume live grant");
        _test.True(detached.State.PredeterminedRolls.InitialRosterCaptured, "detached preserves setup seal");
        using var payload = target.ToDictionaryLease(LifetimeDomain.Request, "predetermined-roll-regression");
        var restored = BattleUnitState.FromDictionary(payload.Value);
        _test.True(restored != null, "unit canonical codec accepts granted predetermined roll");
        _test.Eq(restored?.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow)?.NaturalRoll ?? 0, 1, "unit codec preserves roll value");
        restored?.PredeterminedRolls.Clear();
        _test.True(target.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow) != null, "roundtrip is deeply isolated");
        string before = BattleDamagePreviewBranchSignature.Build(new BattleFatalInterceptPreviewBranch { BattleState = state });
        state.PredeterminedRolls.BeginNormalActivation(source.unit_id);
        string after = BattleDamagePreviewBranchSignature.Build(new BattleFatalInterceptPreviewBranch { BattleState = state });
        _test.False(before == after, "branch signature includes shared preparation ledger");
    }
    private void DamagePreviewSequenceConsumesOnlyDetachedGrant()
    {
        var source = Unit("damage_source"); var target = Unit("damage_target", "enemy"); var third = Unit("damage_assigner");
        var state = State(source, target, third);
        state.PredeterminedRolls.InitializePool(third.unit_id, "set", "pool", FullSlots());
        AssignPool(state, third, target, "a", PredeterminedCheckKind.SavingThrow);
        using var resolver = new BattleDamageResolver();
        var working = BattleDamagePreviewWorkingSet.CreateDetached(source, target, state);
        var context = DamageResolutionContext.ForSkill("preview_two_saves").WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        var first = resolver.PreviewDamageScoreOnWorkingSetTyped(working, SaveEffect(), context,
            BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
        var second = resolver.PreviewDamageScoreOnWorkingSetTyped(working, SaveEffect(), context,
            BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
        _test.Eq(first.SaveEstimate.SaveSuccessProbabilityBasisPoints, 0, "first production damage preview uses deterministic failure");
        _test.True(second.SaveEstimate.SaveSuccessProbabilityBasisPoints > 0, "second production damage preview resumes random save");
        _test.Eq(working.BattleState.GetUnit(third.unit_id).GetCurrentMp(), 10, "production damage preview recovers third-party MP exactly once");
        _test.Eq(third.GetCurrentMp(), 0, "damage preview leaves canonical assigner unchanged");
        _test.True(target.PredeterminedRolls.Get(PredeterminedCheckKind.SavingThrow) != null, "damage preview leaves canonical grant unchanged");
    }
    private void CanonicalRepeatPreviewUsesOnlyOneGrant()
    {
        var source = Unit("repeat_source"); var target = Unit("repeat_target", "enemy"); var state = State(source, target);
        AssignFixed(state, source, source, PredeterminedCheckKind.Attack, 20);
        using var hit = new BattleHitResolver();
        var policy = new BattleAttackCheckPolicyService(); policy.Setup(hit);
        var skill = TestSkillDefinitionProjection.BuildSkill("repeat_probe");
        var specs = Enumerable.Range(0, 3).Select(i => BattleRepeatAttackStageSpec.FromRepeatAttackEffect(null, i, 3, 1, true)).ToList();
        var context = policy.BuildRepeatAttackStageContext(state, source, target, skill, default, "repeat_attack_preview", "test");
        int nonce = state.attack_roll_nonce;
        var preview = policy.BuildRepeatAttackPreview(context, specs);
        _test.Eq(preview.Stages[0].SuccessRatePercent, 100, "canonical first repeat stage uses fixed twenty");
        _test.True(preview.Stages[1].SuccessRatePercent < 100, "canonical second repeat stage resumes ordinary d20 probabilities");
        _test.Eq(state.attack_roll_nonce, nonce, "repeat probability does not advance canonical RNG nonce");
        _test.True(source.PredeterminedRolls.Get(PredeterminedCheckKind.Attack) != null, "canonical repeat preview preserves live grant");
        policy.Dispose();
    }
    private sealed class RerollPort : IBattleEquipmentSaveModifierQuery, IBattleEquipmentSaveModifierSink
    {
        internal int Commits;
        private readonly BattleEquipmentSaveModifierCandidate _candidate = new()
        {
            SourceKey = "test", BindingId = "test", EquipmentInstanceId = "test",
            Definition = new EquipmentSaveModifierDefinition { ModifierId = "test", SourceTeamFilter = "any",
                RerollOnFailure = true, Priority = 100, UsagePeriod = EquipmentAbilityUsagePeriodKind.PerBattle, MaxUses = 1 },
        };
        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(BattleEquipmentSaveModifierContext context) => new[] { _candidate };
        public bool TryCommitSaveModifier(BattleEquipmentSaveModifierContext context, BattleEquipmentSaveModifierCandidate candidate) { Commits++; return true; }
    }
}
