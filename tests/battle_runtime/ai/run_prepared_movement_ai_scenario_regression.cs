using System;
using System.Collections.Generic;
using Godot;

public partial class run_prepared_movement_ai_scenario_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestAiChoosesAndExecutesLongestPreparedApproach();
            TestAiFallsBackToLegalEndpointWhenLongerPathIsBlocked();
            TestAiDoesNotUsePreparationAgainstConcealedTarget();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Prepared movement AI scenario regression"));
    }

    private void TestAiChoosesAndExecutesLongestPreparedApproach()
    {
        using var fixture = new run_prepared_targeted_movement_regression.Fixture(8);
        fixture.Grant("equipment_pirate_boarding_command");
        fixture.Activate(fixture.A);
        PrepareAiActor(fixture.A);

        int apBefore = fixture.A.GetCurrentAp();
        int movePointsBefore = fixture.A.GetCurrentMovePoints();
        int nonceBefore = fixture.State.attack_roll_nonce;
        BattleAiDecision decision = ChoosePreparedMovement(
            fixture,
            out _,
            out int preparedMovePreviewCount
        );
        try
        {
            _test.Eq(
                decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.PreparedMove,
                "The real AI decision pipeline should select a prepared-movement command."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(5, 3),
                "With an open lane, AI should choose the two-cell endpoint that makes the most attack-band progress."
            );
            _test.True(
                preparedMovePreviewCount >= 2,
                "AI should compare prepared endpoints through canonical command preview."
            );
            AssertDecisionDidNotMutateLiveState(
                fixture,
                apBefore,
                movePointsBefore,
                nonceBefore,
                "open-lane prepared movement evaluation"
            );
            if (decision?.command == null)
                return;

            BattleAiDecisionCommitter.Commit(fixture.A, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);
            _test.True(batch != null, "The selected AI prepared-movement command should enter real command execution.");
            _test.Eq(fixture.A.GetAnchorCoord(), new Vector2I(5, 3), "Execution should advance the actor two cells.");
            _test.Eq(fixture.A.GetCurrentAp(), apBefore, "Prepared movement should remain a zero-AP command.");
            _test.Eq(
                fixture.A.GetCurrentMovePoints(),
                movePointsBefore,
                "Prepared movement should not consume ordinary movement points."
            );
            _test.False(
                BattlePreparedMovementRules.TryGetPreparation(fixture.State, fixture.A, out _),
                "Successful command execution should consume the preparation exactly once."
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestAiFallsBackToLegalEndpointWhenLongerPathIsBlocked()
    {
        using var fixture = new run_prepared_targeted_movement_regression.Fixture(8);
        fixture.Grant("equipment_pirate_boarding_command");
        fixture.Activate(fixture.A);
        PrepareAiActor(fixture.A);

        BattleUnitState blocker = BattleTestFixture.BuildUnit(
            "prepared_move_blocker",
            "player",
            new Vector2I(5, 3),
            currentHp: 100
        );
        BonusStepRuntimeFixture.EnsureCombatAttributes(blocker);
        fixture.State.SetUnit(blocker);
        fixture.State.ally_unit_ids.Add(blocker.unit_id);
        _test.True(
            fixture.Runtime.GetGridService().PlaceUnit(
                fixture.State,
                blocker,
                blocker.GetAnchorCoord()
            ),
            "The blocker fixture should occupy the longer prepared endpoint."
        );

        int apBefore = fixture.A.GetCurrentAp();
        int movePointsBefore = fixture.A.GetCurrentMovePoints();
        int nonceBefore = fixture.State.attack_roll_nonce;
        BattleAiDecision decision = ChoosePreparedMovement(
            fixture,
            out _,
            out int preparedMovePreviewCount
        );
        try
        {
            _test.Eq(
                decision?.command?.CommandKind ?? BattleCommandKind.Unknown,
                BattleCommandKind.PreparedMove,
                "A blocked long endpoint should not suppress a shorter legal prepared move."
            );
            _test.Eq(
                decision?.command?.target_coord ?? new Vector2I(-1, -1),
                new Vector2I(4, 3),
                "AI should fall back to the one-cell canonical endpoint when the second cell is occupied."
            );
            _test.True(
                preparedMovePreviewCount > 0,
                "The fallback endpoint should still be validated by canonical preview."
            );
            AssertDecisionDidNotMutateLiveState(
                fixture,
                apBefore,
                movePointsBefore,
                nonceBefore,
                "blocked-lane prepared movement evaluation"
            );
            if (decision?.command == null)
                return;

            BattleAiDecisionCommitter.Commit(fixture.A, decision);
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(decision.command);
            _test.Eq(
                fixture.A.GetAnchorCoord(),
                new Vector2I(4, 3),
                "The fallback AI command should progress through real movement execution."
            );
            _test.False(
                BattlePreparedMovementRules.TryGetPreparation(fixture.State, fixture.A, out _),
                "Executing the fallback endpoint should consume the same preparation quota."
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestAiDoesNotUsePreparationAgainstConcealedTarget()
    {
        using var fixture = new run_prepared_targeted_movement_regression.Fixture(8);
        fixture.Grant("equipment_pirate_boarding_command");
        fixture.Activate(fixture.A);
        PrepareAiActor(fixture.A);

        var concealment = new BattleConcealmentService(
            fixture.State,
            fixture.Runtime.GetGridService(),
            () => 20
        );
        concealment.GrantInvisibility(fixture.Target, "prepared_move_concealment", 60);

        Vector2I coordBefore = fixture.A.GetAnchorCoord();
        int apBefore = fixture.A.GetCurrentAp();
        int movePointsBefore = fixture.A.GetCurrentMovePoints();
        int nonceBefore = fixture.State.attack_roll_nonce;
        BattleAiDecision decision = ChoosePreparedMovement(
            fixture,
            out int previewCount,
            out int preparedMovePreviewCount
        );
        try
        {
            _test.True(
                decision?.command?.CommandKind != BattleCommandKind.PreparedMove,
                "AI must not generate prepared movement toward a target absent from its sanitized observation."
            );
            _test.Eq(
                preparedMovePreviewCount,
                0,
                $"A concealed target should be rejected before any prepared-move endpoint preview; "
                    + $"unrelated pipeline previews remain allowed. total_previews={previewCount}"
            );
            _test.Eq(fixture.A.GetAnchorCoord(), coordBefore, "Concealed-target evaluation must not move the live actor.");
            AssertDecisionDidNotMutateLiveState(
                fixture,
                apBefore,
                movePointsBefore,
                nonceBefore,
                "concealed-target prepared movement evaluation"
            );
            _test.True(
                BattlePreparedMovementRules.TryGetPreparation(fixture.State, fixture.A, out _),
                "Declining an unobservable target should leave the preparation available for other commands."
            );
        }
        finally
        {
            decision?.ClearOwnedRuntimeReferences();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private BattleAiDecision ChoosePreparedMovement(
        run_prepared_targeted_movement_regression.Fixture fixture,
        out int canonicalPreviewCount,
        out int preparedMovePreviewCount
    )
    {
        var unavailableSkillAction = new UseUnitSkillActionDefinition(
            "unavailable_skill_probe",
            "",
            BattleAiActionIntent.Positioning,
            new StringName[] { "scenario_missing_skill" },
            "nearest_enemy",
            1,
            0,
            false,
            0,
            6,
            "target_unit"
        );
        EnemyAiStateDefinition state = new(
            "engage",
            new EnemyAiActionDefinition[] { unavailableSkillAction },
            Array.Empty<EnemyAiGenerationSlotDefinition>()
        );
        EnemyAiBrainDefinition brain = new(
            "prepared_movement_scenario_brain",
            state.StateId,
            BattleAiScoreProfileDefinition.Default,
            new[] { state },
            Array.Empty<EnemyAiTransitionRuleDefinition>()
        );
        fixture.A.ai_brain_id = brain.BrainId;
        fixture.A.ai_state_id = state.StateId;

        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.A);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.A, context);
        SanitizedBattleView sanitizedView = context.ResolveEffectiveSanitizedView();
        using var plan = new BattleAiRuntimeActionPlan();
        plan.SetSource(
            fixture.A,
            brain,
            context.skill_catalog,
            context.GetSkillDefinitionIndexTyped(),
            context.GetEquipmentAbilityBindingIndexTyped(),
            context.GetItemDefinitionIndexTyped(),
            sanitizedView,
            sanitizedView.IsValid ? sanitizedView.WorldStep : -1,
            context.GetActorSkillAvailabilityView(BattleSkillAvailabilityConsumer.AiPlanning)
        );
        plan.AddStateActions(state.StateId, state.Actions);
        context.runtime_action_plan = plan;
        using var service = new BattleAiService();
        service.Setup(
            new Dictionary<StringName, EnemyAiBrainDefinition> { [brain.BrainId] = brain },
            null
        );
        int previewCount = 0;
        int preparedPreviewCount = 0;
        Func<BattleCommand, BattlePreview> preview = context.preview_command_callback;
        context.preview_command_callback = command =>
        {
            previewCount++;
            if (command?.CommandKind == BattleCommandKind.PreparedMove)
                preparedPreviewCount++;
            return preview(command);
        };

        BattleAiDecisionResult result = service.ChooseCommand(context, captureTrace: true);
        canonicalPreviewCount = previewCount;
        preparedMovePreviewCount = preparedPreviewCount;
        _test.False(context.HasRuntimeBindings, "The AI decision scope should release all context borrowers.");
        _test.False(service.GetScoreService().DecisionScopeActive, "The AI score decision scope should close after capture.");
        return result?.Decision;
    }

    private void AssertDecisionDidNotMutateLiveState(
        run_prepared_targeted_movement_regression.Fixture fixture,
        int expectedAp,
        int expectedMovePoints,
        int expectedNonce,
        string label
    )
    {
        _test.Eq(fixture.A.GetCurrentAp(), expectedAp, $"{label}: AI preview must not consume AP.");
        _test.Eq(
            fixture.A.GetCurrentMovePoints(),
            expectedMovePoints,
            $"{label}: AI preview must not consume movement points."
        );
        _test.Eq(fixture.State.attack_roll_nonce, expectedNonce, $"{label}: AI preview must not advance RNG.");
        _test.True(
            BattlePreparedMovementRules.TryGetPreparation(fixture.State, fixture.A, out _),
            $"{label}: AI preview must not consume prepared movement."
        );
    }

    private static void PrepareAiActor(BattleUnitState actor)
    {
        actor.control_mode = "ai";
        WeaponAbilityCommandTestSupport.PrimeBasicAttack(actor);
    }
}
