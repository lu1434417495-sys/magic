using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_practice_v18_7_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            ReservedMpSetsWaterline();
            MeditationRecoveryUsesStrictWaterlines();
            MeditationRecoveryCarriesFractionsAndMarksChanges();
            TurtlePulsePausesUpkeep();
            PracticeStateIsDetached();
            EndingStaggerCannotKill();
            AuraActivationPreviewMatchesPayment();
        }
        catch (Exception ex)
        {
            _test.Fail(ex.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Battle practice v18.7 regression"));
        }
    }

    private void MeditationRecoveryUsesStrictWaterlines()
    {
        foreach (var (start, expected) in new[] { (500, 510), (501, 521), (900, 920), (901, 931), (995, 1000) })
        {
            var unit = BuildUnit("mage", 0);
            unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 1000);
            unit.attribute_snapshot.SetValue(AttributeService.MP_MAX_UNRESERVED, 2000);
            unit.SetCurrentMp(start);
            unit.PracticeState.InitializeFrozen(
                BattlePracticeFrozenHeader.Empty with
                {
                    ActiveMeditationId = "basic_meditation",
                    MeditationRecoveryPercent = 100,
                },
                startAuraActive: false);
            BattleMeditationRecoveryRules.Initialize(unit, 10);
            _test.False(BattleMeditationRecoveryRules.ApplyDueRecovery(unit, 109), "First pulse requires 100 TU.");
            _test.True(BattleMeditationRecoveryRules.ApplyDueRecovery(unit, 110), "First pulse is due at 100 elapsed TU.");
            _test.Eq(unit.GetCurrentMp(), expected, $"Recovery at effective waterline {start}/1000.");
            _test.False(BattleMeditationRecoveryRules.ApplyDueRecovery(unit, 110), "Same TU cannot pay twice.");
        }

        var smallPool = BuildUnit("small_pool", 0);
        smallPool.attribute_snapshot.SetValue(AttributeService.MP_MAX, 10);
        smallPool.SetCurrentMp(6);
        smallPool.PracticeState.InitializeFrozen(
            BattlePracticeFrozenHeader.Empty with { ActiveMeditationId = "basic_meditation", MeditationRecoveryPercent = 100 },
            startAuraActive: false);
        BattleMeditationRecoveryRules.Initialize(smallPool, 0);
        BattleMeditationRecoveryRules.ApplyDueRecovery(smallPool, 100);
        _test.Eq(smallPool.GetCurrentMp(), 8, "Apply the minimum one MP before doubling.");
    }

    private void MeditationRecoveryCarriesFractionsAndMarksChanges()
    {
        var unit = BuildUnit("mage", 0);
        unit.attribute_snapshot.SetValue(AttributeService.MP_MAX, 420);
        unit.SetCurrentMp(0);
        unit.PracticeState.InitializeFrozen(
            BattlePracticeFrozenHeader.Empty with { ActiveMeditationId = "meditation_clear_stream", MeditationRecoveryPercent = 135 },
            startAuraActive: false);
        var noMeditation = BuildUnit("no_method", 0);
        var state = new BattleState();
        state.SetUnit(unit);
        state.SetUnit(noMeditation);
        var hook = new BattlePracticeLifecycleHook();
        hook.OnBattleInitialized(null, state);
        using var batch = new BattleEventBatch();
        state.timeline.current_tu = 100;
        hook.OnProcessTimedEffects(null, state, batch);
        _test.Eq(unit.GetCurrentMp(), 5, "First 5.67 MP pulse pays five whole MP.");
        _test.True(batch.changed_unit_ids.Contains(unit.unit_id), "Recovery marks the affected unit.");
        state.timeline.current_tu = 200;
        hook.OnProcessTimedEffects(null, state, batch);
        _test.Eq(unit.GetCurrentMp(), 11, "The next pulse includes fractional carry.");
        _test.Eq(noMeditation.GetCurrentMp(), 40, "A unit without a meditation method does not recover MP.");

        unit.SetCurrentMp(210);
        state.timeline.current_tu = 400;
        hook.OnProcessTimedEffects(null, state, batch);
        _test.Eq(unit.GetCurrentMp(), 227, "Catch-up pulses recalculate the waterline after each recovery.");
    }

    private void ReservedMpSetsWaterline()
    {
        var unit = BuildUnit("mage", Bit(PracticeAffixKind.MindReserve));
        unit.attribute_snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), 80);
        unit.attribute_snapshot.SetValue(AttributeService.MP_MAX_UNRESERVED, 200);
        unit.SetCurrentMp(40);
        _test.True(unit.PracticeState.Values.ManaAboveWaterline, "40/80 qualifies despite reserved MP.");
        unit.SetCurrentMp(39);
        _test.False(unit.PracticeState.Values.ManaAboveWaterline, "39/80 is below the high waterline.");
        unit.SetCurrentMp(20);
        _test.True(unit.PracticeState.Values.ManaLowDesperation, "20/80 qualifies for desperation.");
    }

    private void TurtlePulsePausesUpkeep()
    {
        var unit = BuildUnit("monk", Bit(PracticeAffixKind.TurtlePulse) | Bit(PracticeAffixKind.StaminaSustain), active: true);
        unit.SetCurrentAura(2);
        unit.SetCurrentStamina(40);
        var state = new BattleState();
        state.SetUnit(unit);
        var hook = new BattlePracticeLifecycleHook();
        using var batch = new BattleEventBatch();

        unit.SetStatusEffect(new BattleStatusEffectState { status_id = "paralyzed", duration = 50, stacks = 1 });
        state.timeline.current_tu = 50;
        hook.OnReconcile(null, state, batch);
        _test.True(unit.PracticeState.Values.AuraActive, "Hard control keeps the aura alive with TurtlePulse.");
        _test.False(unit.PracticeState.IsAuraOffenseActive, "TurtlePulse suppresses offense.");
        state.timeline.current_tu = 100;
        hook.OnProcessTimedEffects(null, state, batch);
        _test.Eq(unit.GetCurrentAura(), 2, "No upkeep is paid during suppression.");

        unit.EraseStatusEffect("paralyzed");
        hook.OnReconcile(null, state, batch);
        _test.True(unit.PracticeState.IsAuraOffenseActive, "Ending control restores offense.");
        _test.Eq(unit.PracticeState.Values.NextAuraUpkeepAtTu, 150, "Control pauses the existing upkeep clock.");
        state.timeline.current_tu = 150;
        hook.OnProcessTimedEffects(null, state, batch);
        _test.Eq(unit.GetCurrentAura(), 0, "Pay available aura before drawing stamina.");
        _test.Eq(unit.GetCurrentStamina(), 34, "Two stamina pay each missing point of aura.");
        _test.Eq(unit.PracticeState.Values.RealAuraSpent, 2, "Only real aura is counted for writeback.");

        unit.SetCurrentStamina(34);
        state.timeline.current_tu = 250;
        hook.OnProcessTimedEffects(null, state, batch);
        _test.False(unit.PracticeState.Values.AuraActive, "The next upkeep would violate the stamina floor.");
        _test.Eq(unit.GetCurrentStamina(), 34, "Failed upkeep is atomic.");
        _test.Eq(BattlePracticeAffixRules.GetAuraActivationCooldown(unit, 250), 150,
            "A broken aura enters the full cooldown.");
        _test.Eq(BattlePracticeAffixRules.GetAuraActivationCooldown(unit, 395), 5,
            "Time before the failed upkeep cannot shorten the cooldown.");
        _test.Eq(BattlePracticeAffixRules.GetAuraActivationCooldown(unit, 400), 0,
            "The broken aura cooldown expires exactly 150 TU after failure.");
    }

    private void PracticeStateIsDetached()
    {
        var unit = BuildUnit("tank", Bit(PracticeAffixKind.StaggerPool), active: true);
        unit.PracticeState.StartAffixCooldown(PracticeAffixKind.MirrorReroll, 10, 250);
        unit.PracticeState.TryClaimRootTrigger(1001, "target", PracticeAffixKind.BreakReset);

        BattleUnitState copy = unit.DuplicateForPreview();
        _test.True(ReferenceEquals(unit.PracticeState.Header, copy.PracticeState.Header),
            "Detached units share the immutable header.");
        copy.PracticeState.Values.FurnaceHeatStacks = 4;
        copy.PracticeState.StartAffixCooldown(PracticeAffixKind.TideCleanse, 20, 300);
        copy.PracticeState.TryClaimRootTrigger(1002, "target", PracticeAffixKind.ElementAttune);
        _test.Eq(unit.PracticeState.Values.FurnaceHeatStacks, 0, "Clone cannot mutate live affix values.");
        _test.True(unit.PracticeState.IsAffixOffCooldown(PracticeAffixKind.TideCleanse, 50),
            "Clone cannot start a live cooldown.");
        _test.True(unit.PracticeState.TryClaimRootTrigger(1002, "target", PracticeAffixKind.ElementAttune),
            "Clone cannot reserve a live root trigger.");

        BattleUnitPracticeSnapshot raw = unit.PracticeState.CaptureRaw();
        unit.PracticeState.ClearRootTriggers();
        unit.PracticeState.Values.AuraActive = false;
        unit.PracticeState.RestoreRaw(raw);
        _test.True(unit.PracticeState.Values.AuraActive, "Exact snapshot restores the aura flag.");
        _test.False(unit.PracticeState.TryClaimRootTrigger(1001, "target", PracticeAffixKind.BreakReset),
            "Exact snapshot restores root trigger reservations.");
    }

    private void EndingStaggerCannotKill()
    {
        var unit = BuildUnit("stagger", Bit(PracticeAffixKind.StaggerPool));
        unit.SetCurrentHp(30);
        unit.PracticeState.Values.StaggeredDamagePool = 999;
        var state = new BattleState();
        state.SetUnit(unit);
        new BattlePracticeLifecycleHook().OnBattleEnding(null, state);
        _test.Eq(unit.GetCurrentHp(), 1, "Unpaid stagger floors battle-ending HP at one.");
        _test.Eq(unit.PracticeState.Values.StaggeredDamagePool, 0, "Ending clears the stagger pool.");
        _test.Eq(unit.PracticeState.Values.RealHpDamageTaken, 29, "Writeback counts actual HP lost.");
    }

    private void AuraActivationPreviewMatchesPayment()
    {
        StringName id = BattlePracticeAffixRules.AuraActivationSkillId;
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition("aura_activation", "aura_activation");
        var actor = BuildUnit("aura_actor", Bit(PracticeAffixKind.SwiftOpen));
        actor.faction_id = "player";
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        actor.AddKnownActiveSkill(id);
        actor.SetKnownSkillLevelTyped(id, 1);
        var enemy = BuildUnit("opponent", 0);
        enemy.faction_id = "enemy";
        enemy.SetAnchorCoord(new Vector2I(2, 1));
        using var fixture = BattleTestFixture.CreateFlatBattle(
            "practice_aura", new Vector2I(4, 4), new[] { actor }, new[] { enemy });
        fixture.Runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [id] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        new BattlePracticeLifecycleHook().OnBattleInitialized(fixture.Runtime, fixture.State);

        var command = new BattleCommand
        {
            command_type = "skill",
            unit_id = actor.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(id),
            skill_id = id,
            target_unit_id = actor.unit_id,
            target_coord = actor.GetAnchorCoord(),
        };
        int ap = actor.GetCurrentAp();
        BattlePreview first = fixture.Runtime.PreviewCommand(command);
        _test.True(first.allowed, "Canonical preview accepts an eligible first opening.");
        _test.False(actor.PracticeState.Values.AuraOpenedOnce, "Preview leaves the first-open benefit unused.");
        _test.Eq(actor.GetCurrentAura(), 100, "Preview leaves aura unspent.");
        using BattleEventBatch opened = fixture.Runtime.IssueCommand(command);
        _test.True(actor.PracticeState.IsAuraOffenseActive, "Canonical command activates aura.");
        _test.Eq(actor.GetCurrentAp(), ap, "SwiftOpen waives only the first opening's AP.");
        _test.Eq(actor.GetCurrentAura(), 92, "Opening pays eight real aura.");
        BattlePreview close = fixture.Runtime.PreviewCommand(command);
        _test.True(close.allowed, "Canonical preview permits closing.");
        using BattleEventBatch closed = fixture.Runtime.IssueCommand(command);
        _test.False(actor.PracticeState.Values.AuraActive, "The second cast closes aura.");
        _test.Eq(actor.GetCurrentAura(), 92, "Closing is free.");
        BattlePreview cooldown = fixture.Runtime.PreviewCommand(command);
        _test.False(cooldown.allowed, "Closing blocks an immediate reopen.");
        fixture.State.timeline.current_tu += 100;
        BattlePreview reopen = fixture.Runtime.PreviewCommand(command);
        _test.True(reopen.allowed, "Closing cooldown expires at 100 TU.");
        using BattleEventBatch reopened = fixture.Runtime.IssueCommand(command);
        _test.Eq(actor.GetCurrentAp(), ap - 1, "Reopening pays the normal AP cost.");
    }

    private static BattleUnitState BuildUnit(string id, ulong mask, bool active = false)
    {
        var unit = BattleTestFixture.BuildUnit(id, "player", new Vector2I(1, 1),
            currentAp: 2, currentHp: 100);
        foreach (AttributeIdKind attribute in new[]
        {
            AttributeIdKind.HpMax, AttributeIdKind.MpMax, AttributeIdKind.StaminaMax, AttributeIdKind.AuraMax,
        })
            unit.attribute_snapshot.SetValue(AttributeService.ToStringName(attribute), 100);
        unit.SetCombatResources(100, 40, 100, 100, 2, 4);
        unit.PracticeState.InitializeFrozen(
            new BattlePracticeFrozenHeader("", "", false, false, mask, 0, PrimalAspectKind.None),
            startAuraActive: active);
        BattlePracticeAffixRules.RefreshManaWaterline(unit);
        return unit;
    }

    private static ulong Bit(PracticeAffixKind affix) => 1UL << (int)affix;
}
