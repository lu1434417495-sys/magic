using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_periodic_healing_suppression_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            OriginsShareOneMinimumAndRounding();
            ContributionsRefreshIndependentlyAndExpireExclusively();
            TimelineConsumesSuppressedTicksWithoutBacklog();
            TimelineCleanupReturnsToTheStillActiveWeakerSource();
            TimeStasisFreezesHealingButKeepsAbsoluteWoundExpiry();
            CloneCodecMutationAndCleanseRetainTheWholeWound();
            ProductionEnemyRegenerationUsesTheTimeline();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Periodic healing suppression regression")); }
    }

    private void OriginsShareOneMinimumAndRounding()
    {
        var unit = BattleTestFixture.BuildUnit("origin_target", "enemy", Vector2I.Zero, currentHp: 100);
        try
        {
            BattlePeriodicHealingSuppressionRules.Apply(unit, "wound", "hunter", "binding", 50, 0);
            foreach (BattleHealingOriginKind kind in Enum.GetValues<BattleHealingOriginKind>())
                _test.Eq(BattleStatusModifierRules.ApplyHealMultiplier(unit, 10, kind, 60),
                    BattlePeriodicHealingRules.IsPeriodicOrigin(kind) ? 5 : 10, $"{kind} has explicit suppression applicability.");
            unit.SetStatusEffect(new BattleStatusEffectState { status_id = "general_heal_cut", heal_multiplier_percent = 50 });
            _test.Eq(BattleStatusModifierRules.ApplyHealMultiplier(unit, 10, BattleHealingOriginKind.RegenerationTick, 60), 5,
                "General and applicable periodic modifiers take a minimum before one rounding.");
            _test.Eq(BattleStatusModifierRules.ApplyHealMultiplier(unit, 1, BattleHealingOriginKind.HealOverTimeTick, 60), 1,
                "A positive multiplier retains the canonical positive minimum.");
            BattlePeriodicHealingSuppressionRules.Apply(unit, "wound", "hunter", "binding", 0, 0);
            _test.Eq(BattleStatusModifierRules.ApplyHealMultiplier(unit, 1, BattleHealingOriginKind.RegenerationTick, 60), 0,
                "Zero-percent suppression may prevent an entire tick.");
        }
        finally { BattleTestFixture.DisposeBattleUnit(unit); }
    }

    private void ContributionsRefreshIndependentlyAndExpireExclusively()
    {
        var unit = BattleTestFixture.BuildUnit("multisource", "enemy", Vector2I.Zero, currentHp: 100);
        try
        {
            BattlePeriodicHealingSuppressionRules.Apply(unit, "wound", "strong", "a", 20, 0);
            BattlePeriodicHealingSuppressionRules.Apply(unit, "wound", "weak", "b", 50, 60);
            _test.Eq(Heal(unit, 119), 2, "Strongest effective source wins.");
            _test.Eq(Heal(unit, 120), 5, "Strong expiry returns to still-effective weak source at exact deadline.");
            _test.Eq(Heal(unit, 180), 10, "Suppression uses [applied_at, expires_at).");
            BattlePeriodicHealingSuppressionRules.Apply(unit, "wound", "strong", "a", 20, 90);
            _test.Eq(unit.GetStatusEffect("wound").PeriodicHealingSuppressions.Count, 2, "Same source refresh replaces its contribution.");
            _test.Eq(Heal(unit, 209), 2, "Refreshed source receives a fresh absolute 120 TU window.");
            _test.Eq(Heal(unit, 210), 10, "Refreshed source also expires exclusively.");
            _test.False(unit.GetStatusEffect("wound").remove_on_source_deactivated,
                "Applied wound is independent from source death, equipment removal, and mark replacement.");
        }
        finally { BattleTestFixture.DisposeBattleUnit(unit); }
    }

    private void TimelineConsumesSuppressedTicksWithoutBacklog()
    {
        using var fixture = Fixture();
        BattleUnitState target = fixture.Enemies[0];
        target.SetCurrentHp(1);
        BattlePeriodicHealingRules.Apply(target, "regen", target.unit_id, BattleHealingOriginKind.RegenerationTick, 10, 0, -1, 60);
        BattlePeriodicHealingRules.Apply(target, "hot", "healer", BattleHealingOriginKind.HealOverTimeTick, 10, 0, 180, 60);
        BattlePeriodicHealingSuppressionRules.Apply(target, "wound", "hunter", "source", 0, 0);
        Tick(fixture, 60, 60);
        _test.Eq(target.GetCurrentHp(), 1, "Both real periodic producers consume a fully suppressed tick.");
        _test.Eq(target.GetStatusEffect("hot").next_tick_at_tu, 120, "Suppression never delays the scheduled next tick.");
        Tick(fixture, 120, 60);
        _test.Eq(target.GetCurrentHp(), 21, "Same-TU wound expiry permits the ordinary next ticks.");
        Tick(fixture, 180, 60);
        _test.Eq(target.GetCurrentHp(), 41, "Later healing never repays prevented healing.");
        _test.False(target.HasStatusEffect("hot"), "Finite HoT retains the existing at-expiry tail tick and then expires.");
        _test.True(target.HasStatusEffect("regen"), "Battle-long regeneration persists independently.");
    }

    private void TimelineCleanupReturnsToTheStillActiveWeakerSource()
    {
        using var fixture = Fixture();
        BattleUnitState target = fixture.Enemies[0];
        target.SetCurrentHp(1);
        BattlePeriodicHealingRules.Apply(target, "regen", target.unit_id, BattleHealingOriginKind.RegenerationTick, 10, 0, -1, 60);
        BattlePeriodicHealingSuppressionRules.Apply(target, "wound", "strong", "a", 0, 0);
        Tick(fixture, 60, 60);
        _test.Eq(target.GetCurrentHp(), 1, "The initial strongest contribution prevents the first scheduled tick.");
        BattlePeriodicHealingSuppressionRules.Apply(target, "wound", "weak", "b", 50, 60);
        Tick(fixture, 120, 60);
        _test.Eq(target.GetCurrentHp(), 6, "Normal timeline ticks return to the still-live weak contribution at strong expiry.");
        _test.Eq(target.GetStatusEffect("wound").PeriodicHealingSuppressions.Count, 1,
            "Absolute-clock cleanup removes only the expired source contribution.");
        _test.Eq(Heal(target, 150), 5, "The remaining weak contribution survives ordinary duration advancement and cleanup.");
        Tick(fixture, 180, 60);
        _test.Eq(target.GetCurrentHp(), 16, "The final deadline permits the normal unsuppressed next tick.");
        _test.False(target.HasStatusEffect("wound"), "The status mirror disappears after its final source expires.");
    }

    private void TimeStasisFreezesHealingButKeepsAbsoluteWoundExpiry()
    {
        using var fixture = Fixture();
        BattleUnitState target = fixture.Enemies[0];
        target.SetCurrentHp(1);
        BattlePeriodicHealingRules.Apply(target, "hot", "healer", BattleHealingOriginKind.HealOverTimeTick, 10, 0, 180, 60);
        BattlePeriodicHealingRules.Apply(target, "regen", target.unit_id, BattleHealingOriginKind.RegenerationTick, 7, 0, -1, 60);
        BattlePeriodicHealingSuppressionRules.Apply(target, "wound", "hunter", "binding", 0, 0);
        Tick(fixture, 30, 30);
        _test.Eq(target.GetStatusEffect("hot").duration, 150, "Before stasis, thirty TU of personal HoT duration elapse.");
        target.SetStatusEffect(new BattleStatusEffectState
            { status_id = BattleStatusSemanticTable.STATUS_TIME_STASIS, stacks = 1, duration = 120 });
        var turns = new BattleRuntimeSkillTurnResolver();
        turns.Setup(fixture.Runtime._moduleBorrowers.SkillTurnBridge);
        using var batch = new BattleEventBatch();
        fixture.State.timeline.current_tu = 90;
        turns.AdvanceTimeStasisFrozenTimers(target, 60, batch);
        _test.Eq(target.GetStatusEffect("wound").duration, 30, "Independent wound still measures the absolute remaining battle TU during stasis.");
        _test.Eq(BattlePeriodicHealingSuppressionRules.ResolveMultiplier(target, BattleHealingOriginKind.RegenerationTick, 119), 0,
            "Stasis does not move the wound's authored absolute deadline.");
        _test.Eq(BattlePeriodicHealingSuppressionRules.ResolveMultiplier(target, BattleHealingOriginKind.RegenerationTick, 120), 100,
            "The wound's exact expiry remains exclusive while the personal clock is frozen.");
        fixture.State.timeline.current_tu = 150;
        turns.AdvanceTimeStasisFrozenTimers(target, 60, batch);
        _test.False(target.HasStatusEffect("wound"), "Expired independent wound is also removed from the status mirror during stasis.");
        _test.False(target.HasStatusEffect(BattleStatusSemanticTable.STATUS_TIME_STASIS), "The canonical stasis timer ends after its own 120 TU.");
        _test.Eq(target.GetCurrentHp(), 1, "Frozen periodic timers do not execute healing during stasis.");
        _test.Eq(target.GetStatusEffect("hot").duration, 150, "Finite HoT retains all remaining personal duration.");
        _test.Eq(target.GetStatusEffect("hot").PeriodicHealing.Value.ExpiresAtTu, 300, "Finite HoT shifts its absolute deadline by the frozen 120 TU.");
        _test.Eq(target.GetStatusEffect("hot").next_tick_at_tu, 180, "HoT retains the thirty-TU partial interval earned before stasis.");
        _test.Eq(target.GetStatusEffect("regen").PeriodicHealing.Value.ExpiresAtTu, -1, "Infinite regeneration retains its sentinel expiry.");
        _test.Eq(target.GetStatusEffect("regen").next_tick_at_tu, 180, "Infinite regeneration also preserves its partial tick interval.");
        Tick(fixture, 180, 30);
        _test.Eq(target.GetCurrentHp(), 18, "The next normal tick applies only the scheduled HoT and regeneration, without stasis backlog.");
        Tick(fixture, 240, 60);
        Tick(fixture, 300, 60);
        _test.Eq(target.GetCurrentHp(), 52, "All three normal HoT ticks remain available after release.");
        _test.False(target.HasStatusEffect("hot"), "Finite HoT expires after its shifted tail tick.");
        _test.True(target.HasStatusEffect("regen"), "Infinite regeneration remains live after finite HoT expires.");
    }

    private void CloneCodecMutationAndCleanseRetainTheWholeWound()
    {
        using var fixture = Fixture();
        BattleUnitState target = fixture.Enemies[0];
        BattlePeriodicHealingSuppressionRules.Apply(target, "wound", "strong", "a", 20, 0);
        BattlePeriodicHealingSuppressionRules.Apply(target, "wound", "weak", "b", 50, 60);
        BattlePeriodicHealingRules.Apply(target, "regen", target.unit_id, BattleHealingOriginKind.RegenerationTick, 10, 0, -1, 60);
        using var lease = target.ToDictionaryLease(LifetimeDomain.Request, "periodic_healing_schema");
        BattleUnitState restored = BattleUnitState.FromDictionary(lease.Value);
        _test.True(restored != null, "Canonical unit transfer retains both strict nested healing payloads.");
        if (restored != null)
        {
            _test.Eq(Heal(restored, 120), 5, "Canonical round trip preserves independent strong-to-weak expiry.");
            _test.True(restored.GetStatusEffect("regen").PeriodicHealing.HasValue, "Regeneration producer survives transfer.");
            BattleTestFixture.DisposeBattleUnit(restored);
        }
        var detached = BattleDetachedPreviewState.Create(fixture.State);
        BattleUnitState copy = detached.GetUnit(target.unit_id);
        BattlePeriodicHealingSuppressionRules.Apply(copy, "wound", "strong", "a", 0, 90);
        _test.Eq(Heal(target, 100), 2, "Detached source refresh cannot mutate live contributions.");
        _test.Eq(Heal(copy, 100), 0, "Detached state receives its own contribution refresh.");
        StableMap before = BattleAiMutationStableProjection.StableStatusEffect(target.GetStatusEffect("wound"));
        BattleStatusEffectState exact = target.GetStatusEffect("wound").DuplicateForMutationSnapshotExact();
        var cloneDiffs = new List<StableDiff>();
        BattleAiMutationGuard.CollectDiffs(before, BattleAiMutationStableProjection.StableStatusEffect(exact), "status", cloneDiffs);
        _test.Eq(cloneDiffs.Count, 0,
            "Mutation-exact clone retains every suppression contribution.");
        target.GetStatusEffect("wound").SetPeriodicHealingSuppression(new("strong", "a", 0, 0, 120));
        var mutationDiffs = new List<StableDiff>();
        BattleAiMutationGuard.CollectDiffs(before,
            BattleAiMutationStableProjection.StableStatusEffect(target.GetStatusEffect("wound")), "status", mutationDiffs);
        _test.True(mutationDiffs.Any(diff => diff.Path.Contains("periodic_healing_suppressions", StringComparison.Ordinal)
            && diff.Path.Contains("multiplier_percent", StringComparison.Ordinal)),
            "AI mutation capture reports the changed per-source multiplier field.");
        using var statusLease = exact.ToDictionaryLease();
        using var malformed = statusLease.Value.Duplicate(true);
        malformed["periodic_healing_suppressions"].AsGodotArray()[0].AsGodotDictionary()["expires_at_tu"] = 0;
        _test.True(BattleStatusEffectState.FromDictionary(malformed) == null, "Strict status codec rejects invalid absolute windows.");
        using var cleanseFixture = new CombatEffectDef { effect_type = "cleanse_harmful" };
        CombatEffectDefinition cleanse = CombatEffectDefinition.FromDiagnosticFixture(cleanseFixture, "periodic_cleanse");
        _test.True(BattleHealingRules.SelectCleanseStatuses(target, cleanse).Contains(new StringName("wound")),
            "Ordinary harmful-status cleanse selects the independent wound.");
        fixture.Runtime.GetDamageResolver().ResolveEffects(fixture.Allies[0], target, new[] { cleanse });
        _test.False(target.HasStatusEffect("wound"), "Formal cleanse removes all source contributions atomically.");
    }

    private void ProductionEnemyRegenerationUsesTheTimeline()
    {
        ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
        var roster = new WildEncounterRosterDefinition("healing_roster", "healing", 0, 0,
            new[] { new WildEncounterRosterStageDefinition(0, new[] { new WildEncounterRosterUnitEntryDefinition("red_fang_shapechanger", 1, "healing") }) });
        var encounter = new BattleEncounterDefinition("healing_encounter", "healing", roster.ProfileId,
            BattleEliminationObjectiveDefinition.Instance, new BattleEncounterWorldResolutionDefinition(
                BattleWorldResolutionMode.Clear, BattleWorldResolutionMode.Preserve, BattleWorldResolutionMode.Preserve, 0));
        using var builder = new EncounterRosterBuilder();
        builder.Setup(new Dictionary<StringName, BattleEncounterDefinition> { [encounter.EncounterId] = encounter },
            new Dictionary<StringName, WildEncounterRosterDefinition> { [roster.ProfileId] = roster }, snapshot.EnemyTemplates);
        var units = builder.BuildEnemyUnitStatesFromDefinitions(new EncounterAnchorData
            { entity_id = "healing_anchor", encounter_profile_id = encounter.EncounterId, faction_id = "hostile" },
            snapshot.Skills, snapshot.EnemyTemplates, snapshot.EnemyBrains, snapshot.Items, snapshot.Traits, snapshot.EquipmentAbilityBindings);
        try
        {
            _test.Eq(units.Count, 1, "Production roster creates the authored shapechanger.");
            if (units.Count == 0) return;
            BattleStatusEffectState regen = units[0].GetStatusEffect("innate_regeneration");
            _test.True(regen?.PeriodicHealing?.OriginKind == BattleHealingOriginKind.RegenerationTick,
                "Production JSON projects through immutable template and roster to a real typed periodic producer.");
            if (regen == null) return;
            units[0].SetCurrentHp(1);
            BattlePeriodicHealingSuppressionRules.Apply(units[0], "wound", "hunter", "binding", 50, 0);
            int interval = snapshot.EnemyTemplates["red_fang_shapechanger"].Regeneration.TickIntervalTu;
            int amount = snapshot.EnemyTemplates["red_fang_shapechanger"].Regeneration.Amount;
            int restored = BattlePeriodicHealingRules.Tick(units[0], regen, 0, interval);
            _test.Eq(restored, BattleStatusModifierRules.ApplyHealMultiplier(units[0], amount, BattleHealingOriginKind.RegenerationTick, interval),
                "Authored regeneration is reduced through the canonical periodic-heal multiplier.");
        }
        finally { foreach (var unit in units) BattleTestFixture.DisposeBattleUnit(unit); }
    }

    private static int Heal(BattleUnitState target, int atTu) =>
        BattleStatusModifierRules.ApplyHealMultiplier(target, 10, BattleHealingOriginKind.RegenerationTick, atTu);
    private static BattleTestFixture Fixture() => BattleTestFixture.CreateFlatBattle("periodic_healing", new Vector2I(4, 3),
        new[] { BattleTestFixture.BuildUnit("hunter", "player", new Vector2I(1, 1), currentHp: 100) },
        new[] { BattleTestFixture.BuildUnit("target", "enemy", new Vector2I(2, 1), currentHp: 100) });
    private static void Tick(BattleTestFixture fixture, int currentTu, int elapsedTu)
    {
        fixture.State.timeline.current_tu = currentTu;
        var turns = new BattleRuntimeSkillTurnResolver();
        turns.Setup(fixture.Runtime._moduleBorrowers.SkillTurnBridge);
        using var batch = new BattleEventBatch();
        turns.ApplyUnitStatusPeriodicTicksResult(fixture.Enemies[0], elapsedTu, batch);
        turns.AdvanceUnitStatusDurations(fixture.Enemies[0], elapsedTu);
    }
}
