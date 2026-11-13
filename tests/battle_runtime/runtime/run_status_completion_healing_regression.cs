using System;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_status_completion_healing_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestStatusApplicationArmsCompletionAndCodecIsExact();
            TestNaturalExpiryHealsOnceAndSameTuExitDoesNotRepeat();
            TestSuccessfulEarlyExitCompletesBeforeWriteback();
            TestFailureDoesNotCompleteAndDeathCancelsHealing();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Status completion healing regression"));
    }

    private void TestStatusApplicationArmsCompletionAndCodecIsExact()
    {
        using RuntimeFixture fixture = RuntimeFixture.Build("completion_codec");
        BattleUnitState previewTarget = fixture.BuildDetachedPreviewTarget();
        BattleStatusEffectState previewStatus = fixture.ApplyCompletionStatus(
            previewTarget,
            preview: true
        );
        _test.True(
            previewStatus?.completion_activation_key.Contains("|preview:", StringComparison.Ordinal) == true,
            "Detached preview should receive a deterministic local activation token."
        );
        if (previewStatus != null)
        {
            using GodotProjectionLease<GDictionary> previewLease = previewStatus.ToDictionaryLease();
            _test.True(
                BattleStatusEffectState.FromDictionary(previewLease.Value) != null,
                "A newly projected completion status must remain valid under the strict codec in preview."
            );
        }
        BattleStatusEffectState status = fixture.ApplyCompletionStatus();

        _test.True(status != null, "Completion-bearing status should be applied.");
        if (status == null)
            return;
        _test.True(
            status.completion_activation_key.StartsWith(
                "completion_codec|equipment_ability|",
                StringComparison.Ordinal
            ),
            "Skill status application should arm a battle-scoped activation key from effect origin."
        );
        _test.True(
            status.completion_activation_key.EndsWith("|1", StringComparison.Ordinal),
            "Preview arming must not advance the authoritative activation sequence."
        );
        _test.Eq(status.completion_due_tu, 70, "Completion due TU should be absolute application TU plus duration.");
        _test.False(status.completion_claimed, "Fresh completion should remain unclaimed.");
        _test.Eq(status.completion_heal_dice_count, 2, "Projected completion dice count should be exact.");
        _test.Eq(status.completion_heal_dice_sides, 8, "Projected completion dice sides should be exact.");
        _test.Eq(status.completion_heal_flat_bonus, 0, "Projected completion flat bonus should be exact.");
        _test.False(status.remove_on_source_deactivated, "Armed completion should detach from later source deactivation.");
        _test.Eq(status.source_provenance_effective_key, new StringName(""), "Armed completion should clear source cleanup provenance.");
        _test.True(status.skip_turn, "Completion protection should retain the generic skip-turn control flag.");
        _test.Eq(status.mitigation_tier, new StringName("immune"), "Completion protection should retain immune mitigation tier.");
        _test.True(status.lock_counterattack, "Completion protection should retain the generic reaction lock.");
        _test.Eq(fixture.Holder.GetCurrentAp(), 0, "Applying skip-turn control should immediately clear AP.");
        _test.Eq(fixture.Holder.GetCurrentMovePoints(), 0, "Applying skip-turn control should immediately clear movement.");
        _test.True(fixture.Runtime._skill_turn_resolver.IsCastInterruptedByStatus(fixture.Holder), "Skip-turn control should interrupt pending cast reconciliation.");
        _test.True(BattleWindupRules.HasInterruptingStatus(fixture.Holder), "Skip-turn control should interrupt windup reconciliation.");

        BattleStatusEffectState duplicate = status.DuplicateForMutationSnapshotExact();
        _test.Eq(duplicate.completion_activation_key, status.completion_activation_key, "Detached status copy should preserve activation key.");
        _test.Eq(duplicate.completion_due_tu, status.completion_due_tu, "Detached status copy should preserve due TU.");
        _test.Eq(duplicate.completion_heal_dice_count, 2, "Detached status copy should preserve healing dice.");

        using GodotProjectionLease<GDictionary> payloadLease = status.ToDictionaryLease();
        BattleStatusEffectState decoded = BattleStatusEffectState.FromDictionary(payloadLease.Value);
        _test.Eq(decoded.completion_activation_key, status.completion_activation_key, "Strict status codec should preserve activation key.");
        _test.Eq(decoded.completion_due_tu, 70, "Strict status codec should preserve due TU.");
        _test.Eq(decoded.completion_heal_dice_sides, 8, "Strict status codec should preserve healing dice.");
        using GDictionary missingDue = (GDictionary)payloadLease.Value.Duplicate(true);
        missingDue.Remove("completion_due_tu");
        _test.True(
            BattleStatusEffectState.FromDictionary(missingDue) == null,
            "Strict status codec should reject configured completion healing without exact runtime due TU."
        );
    }

    private void TestNaturalExpiryHealsOnceAndSameTuExitDoesNotRepeat()
    {
        using RuntimeFixture fixture = RuntimeFixture.Build("completion_natural");
        fixture.ApplyCompletionStatus();

        BattleEventBatch batch = new();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, batch,
            BattleEffectOrigin.Timeline("timeline_tick"),
            () => fixture.Runtime._timeline_driver.ApplyTimelineStep(batch, 50));
        _test.Eq(fixture.Holder.GetCurrentHp(), 1, "Completion must not heal before its absolute due TU.");
        _test.True(fixture.Holder.GetStatusEffect(RuntimeFixture.StatusId) != null, "Completion status should remain before due TU.");

        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, batch,
            BattleEffectOrigin.Timeline("timeline_tick"),
            () => fixture.Runtime._timeline_driver.ApplyTimelineStep(batch, 10));
        _test.Eq(fixture.Holder.GetCurrentHp(), 17, "Natural completion should apply one 2D8 maximum healing roll.");
        _test.True(fixture.Holder.GetStatusEffect(RuntimeFixture.StatusId) == null, "Natural completion should consume its status transaction.");
        _test.Eq(fixture.Resolver.DamageDieRollCount, 2, "Natural completion should roll exactly two healing dice.");

        LatchPlayerSuccess(fixture.State);
        fixture.Runtime.EndBattle(new BattleEndOptions(commitProgression: true));
        _test.Eq(fixture.Holder.GetCurrentHp(), 17, "Same-TU successful exit must not heal a completed activation again.");
        _test.Eq(fixture.Resolver.DamageDieRollCount, 2, "Same-TU successful exit must not reroll completed healing.");
    }

    private void TestSuccessfulEarlyExitCompletesBeforeWriteback()
    {
        using RuntimeFixture fixture = RuntimeFixture.Build("completion_early_exit");
        fixture.ApplyCompletionStatus();
        LatchPlayerSuccess(fixture.State);

        BattleEndResult result = fixture.Runtime.EndBattle(
            new BattleEndOptions(commitProgression: true)
        );

        _test.True(result.Ok, "Successful battle exit should retain normal EndBattle success.");
        _test.Eq(fixture.Holder.GetCurrentHp(), 17, "Successful early exit should complete pending healing before resource writeback.");
        _test.True(fixture.Holder.GetStatusEffect(RuntimeFixture.StatusId) == null, "Successful early exit should consume the completion status.");
        _test.Eq(fixture.Resolver.DamageDieRollCount, 2, "Successful early exit should roll completion healing once.");
    }

    private void TestFailureDoesNotCompleteAndDeathCancelsHealing()
    {
        using (RuntimeFixture failure = RuntimeFixture.Build("completion_failure"))
        {
            failure.ApplyCompletionStatus();
            LatchPlayerFailure(failure.State);
            failure.Runtime.EndBattle(new BattleEndOptions(commitProgression: true));
            _test.Eq(failure.Holder.GetCurrentHp(), 1, "Failed battle exit should not complete pending healing.");
            _test.True(failure.Holder.GetStatusEffect(RuntimeFixture.StatusId) != null, "Failed battle exit should not consume a live pending completion.");
            _test.Eq(failure.Resolver.DamageDieRollCount, 0, "Failed battle exit should not roll completion dice.");
        }

        using RuntimeFixture death = RuntimeFixture.Build("completion_death");
        death.ApplyCompletionStatus();
        death.Holder.SetCurrentHp(0);
        death.Runtime._clear_defeated_unit(death.Holder, new BattleEventBatch());
        _test.True(death.Holder.GetStatusEffect(RuntimeFixture.StatusId) == null, "Death handling should cancel and remove pending completion immediately.");
        _test.Eq(death.Resolver.DamageDieRollCount, 0, "Death cancellation should not roll healing dice.");
        LatchPlayerSuccess(death.State);
        death.Runtime.EndBattle(new BattleEndOptions(commitProgression: true));
        _test.Eq(death.Holder.GetCurrentHp(), 0, "Death should cancel completion healing.");
        _test.True(death.Holder.GetStatusEffect(RuntimeFixture.StatusId) == null, "Death cancellation should close and remove the pending completion.");
        _test.Eq(death.Resolver.DamageDieRollCount, 0, "Death cancellation should not roll healing dice.");
    }

    private static void LatchPlayerSuccess(BattleState state)
    {
        if (state.FinalDecision == null)
        {
            state.TryLatchFinalDecision(
                new BattleFinalDecision(
                    BattleObjectiveMode.Elimination,
                    BattleOutcomeKind.PlayerSuccess,
                    BattleEndReasonKind.EliminationHostilesDefeated,
                    state.timeline.current_tu
                )
            );
        }
    }

    private static void LatchPlayerFailure(BattleState state)
    {
        state.TryLatchFinalDecision(
            new BattleFinalDecision(
                BattleObjectiveMode.Elimination,
                BattleOutcomeKind.PlayerFailure,
                BattleEndReasonKind.EliminationAlliesDefeated,
                state.timeline.current_tu
            )
        );
    }

    private sealed class MaxRollDamageResolver : BattleDamageResolver
    {
        internal int DamageDieRollCount { get; private set; }

        public override int _roll_damage_die(int diceSides)
        {
            DamageDieRollCount++;
            return Math.Max(diceSides, 1);
        }
    }

    private sealed class RuntimeFixture : IDisposable
    {
        internal static readonly StringName StatusId = "completion_shelter";

        private RuntimeFixture(
            BattleRuntimeModule runtime,
            MaxRollDamageResolver resolver,
            BattleState state,
            BattleUnitState source,
            BattleUnitState holder
        )
        {
            Runtime = runtime;
            Resolver = resolver;
            State = state;
            Source = source;
            Holder = holder;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal MaxRollDamageResolver Resolver { get; }
        internal BattleState State { get; }
        internal BattleUnitState Source { get; }
        internal BattleUnitState Holder { get; }

        internal static RuntimeFixture Build(StringName battleId)
        {
            BattleUnitState holder = BuildUnit("holder", "player", new Vector2I(1, 1), 1);
            BattleUnitState enemy = BuildUnit("enemy", "hostile", new Vector2I(3, 1), 20);
            BattleState state = WeaponAbilityCommandTestSupport.BuildFlatState(
                battleId,
                holder,
                enemy,
                worldStep: 0,
                currentTu: 10,
                mapSize: new Vector2I(6, 4)
            );
            MaxRollDamageResolver resolver = new();
            BattleRuntimeModule runtime = new();
            runtime.ConfigureDamageResolverForTests(resolver);
            runtime.SetupStateForTests(state);
            return new RuntimeFixture(runtime, resolver, state, holder, holder);
        }

        internal BattleUnitState BuildDetachedPreviewTarget() =>
            BuildUnit("preview_holder", "player", new Vector2I(2, 1), 1);

        internal BattleStatusEffectState ApplyCompletionStatus(
            BattleUnitState target = null,
            bool preview = false
        )
        {
            target ??= Holder;
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                effectType: "status",
                statusId: StatusId,
                durationTu: 60,
                payload: new StatusEffectPayloadDefinition(
                    completionHeal: new StatusCompletionHealDefinition(2, 8, 0)
                ),
                healMultiplierPercent: 100,
                skipTurn: true,
                mitigationTier: "immune",
                lockCounterattack: true
            );
            DamageResolutionContext context = DamageResolutionContext
                .Create(false, true, false, skillId: "completion_skill")
                .WithBattleState(State);
            if (preview)
                context = context.WithPreviewMode();
            Resolver.ResolveEffects(
                Source,
                target,
                new[] { effect },
                context.WithDamageApplicationHookContext(
                        new BattleEventBatch(),
                        BattleEffectOrigin.EquipmentAbility()
                    )
            );
            return target.GetStatusEffect(StatusId);
        }

        public void Dispose() => Runtime.Dispose();

        private static BattleUnitState BuildUnit(
            StringName unitId,
            StringName factionId,
            Vector2I coord,
            int currentHp
        )
        {
            BattleUnitState unit = new BattleUnitState
            {
                unit_id = unitId,
                display_name = unitId.ToString(),
                faction_id = factionId,
                control_mode = factionId == "player" ? "manual" : "ai",
            }.WithCombatResourcesForTest(
                hp: currentHp,
                stamina: 10,
                ap: 2,
                isAlive: true
            );
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 20);
            unit.SetAnchorCoord(coord);
            unit.SetEquipmentView(new EquipmentState());
            return unit;
        }
    }
}
