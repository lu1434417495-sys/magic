using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_bounty_hunter_ai_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestCanonicalCaptureGainAndPurity();
            TestNoProgressAndAlreadyLethalPreserveUses();
            TestScoreCacheReadsCurrentPersonalProgress();
            TestPendingHuntMutationDetection();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Bounty hunter canonical AI regression"));
    }

    private void TestCanonicalCaptureGainAndPurity()
    {
        using var fixture = new BountyHunterRuntimeFixture();
        fixture.SetPoints(3);
        BattleAiContext context = Context(fixture);
        using var service = new BattleAiScoreService();
        service.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = ScoreContext(fixture, service);
        BattleCommand ordinary = fixture.Command("basic_attack", fixture.Prey);
        BattleAiMutationSnapshot before = BattleAiMutationSnapshot.Capture(context);
        BattlePreview ordinaryPreview = fixture.Runtime.PreviewCommand(ordinary);
        BattleAiScoreInput ordinaryScore = Score(fixture, service, scoreContext, ordinary, ordinaryPreview);
        var quotes = BattleEquipmentHuntRules.GetCaptureOptions(
            fixture.State, fixture.Runtime.GetGridService(), fixture.Source, fixture.Prey);
        _test.Eq(quotes.Count, 2, "At half HP and P3 the production profile offers both capture modes.");
        BattleHuntCaptureQuote complete = quotes.Single(q => q.Mode == EquipmentHuntCaptureMode.Complete);
        BattleCommand boosted = ordinary.Clone();
        boosted.HuntCaptureMode = complete.Mode;
        boosted.HuntCaptureQuote = complete;
        BattlePreview preview = fixture.Runtime.PreviewCommand(boosted);
        _test.True(preview.allowed, "Complete capture remains legal through the canonical command preview.");
        _test.True(preview.HuntCaptureExpectedAdditionalDamage > 0,
            "Canonical preview publishes actual incremental HP damage, not just authored dice.");
        BattleAiScoreInput score = Score(fixture, service, scoreContext, boosted, preview);
        _test.True(score.estimated_enemy_damage > ordinaryScore.estimated_enemy_damage,
            "AI sees the canonical capture gain.");
        _test.True(score.resource_cost_score > ordinaryScore.resource_cost_score,
            "AI pays for personal progress and finite capture readiness.");
        BattleAiHuntCaptureChoice choice = BattleAiHuntCapturePolicy.SelectBest(
            context, ordinary, ordinaryPreview, ordinaryScore,
            (command, candidatePreview) => Score(fixture, service, scoreContext, command, candidatePreview));
        _test.True(choice != null && choice.Command.HuntCaptureMode != EquipmentHuntCaptureMode.None,
            "A high-HP target with a useful legal gain can receive a finite capture.");
        _test.Eq(BattleEquipmentHuntRules.GetProgress(fixture.State, fixture.Source, fixture.Group).Points, 3,
            "Scoring and candidate preview do not consume personal progress.");
        _test.Eq(before.CompareCurrentState(context).Count, 0,
            "Preview/policy preserve the live progress, memories, HP, clock and random facts.");
    }

    private void TestNoProgressAndAlreadyLethalPreserveUses()
    {
        using var fixture = new BountyHunterRuntimeFixture();
        BattleAiContext context = Context(fixture);
        using var service = new BattleAiScoreService();
        service.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = ScoreContext(fixture, service);
        foreach (int points in new[] { 0, 3 })
        {
            fixture.SetPoints(points);
            if (points == 3) fixture.Prey.SetCurrentHp(1);
            BattleCommand command = fixture.Command("basic_attack", fixture.Prey);
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            BattleAiScoreInput score = Score(fixture, service, scoreContext, command, preview);
            var before = BattleAiMutationSnapshot.Capture(context);
            var choice = BattleAiHuntCapturePolicy.SelectBest(context, command, preview, score,
                (candidate, candidatePreview) => Score(fixture, service, scoreContext, candidate, candidatePreview));
            _test.True(choice == null, points == 0
                ? "A target being at half HP cannot replace missing personal progress."
                : "An already lethal normal hit does not buy a redundant finite capture.");
            _test.Eq(before.CompareCurrentState(context).Count, 0,
                "Declining a capture is read-only too.");
        }
    }

    private void TestScoreCacheReadsCurrentPersonalProgress()
    {
        using var fixture = new BountyHunterRuntimeFixture();
        using var service = new BattleAiScoreService();
        service.Setup(fixture.Runtime.GetDamageResolver());
        var scoreContext = ScoreContext(fixture, service);
        fixture.SetPoints(1);
        BattleCommand command = fixture.Command("basic_attack", fixture.Prey);
        BattleAiScoreInput before = Score(fixture, service, scoreContext, command,
            fixture.Runtime.PreviewCommand(command));
        fixture.SetPoints(2);
        BattleAiScoreInput after = Score(fixture, service, scoreContext, command,
            fixture.Runtime.PreviewCommand(command));
        _test.True(after.estimated_enemy_damage > before.estimated_enemy_damage,
            "Reusing one scorer after P1 becomes P2 must observe the new command bonus, not a stale estimate.");
    }

    private void TestPendingHuntMutationDetection()
    {
        using var fixture = new BountyHunterRuntimeFixture();
        var root = new BattleRootDamageCommandState(fixture.State);
        BattleEquipmentHuntRules.AcceptRoot(fixture.State, fixture.Source, root);
        fixture.Source.pending_cast = new BattlePendingCastState();
        fixture.Source.pending_cast.CostTransaction.HuntPlans.Add(
            root.HuntPlans[(fixture.Source.unit_id, fixture.Group)].Clone());
        fixture.Source.pending_cast.CostTransaction.HuntAcceptedCharacterLevels[fixture.Source.unit_id] = 20;
        var context = Context(fixture);
        var before = BattleAiMutationSnapshot.Capture(context);
        fixture.Source.pending_cast.CostTransaction.HuntPlans[0].WeaponDamageFact = true;
        _test.True(before.CompareCurrentState(context).Count > 0,
            "Mutation diagnostics detect changes to pending root income facts.");
        before = BattleAiMutationSnapshot.Capture(context);
        fixture.Source.pending_cast.CostTransaction.HuntAcceptedCharacterLevels[fixture.Source.unit_id] = 1;
        _test.True(before.CompareCurrentState(context).Count > 0,
            "Mutation diagnostics detect changes to the accepted character-level snapshot.");
    }

    private static BattleAiContext Context(BountyHunterRuntimeFixture fixture)
    {
        var context = new BattleAiContext { state = fixture.State, unit_state = fixture.Source,
            grid_service = fixture.Runtime.GetGridService(), preview_command_callback = fixture.Runtime.PreviewCommand };
        context.SetSkillDefinitions(fixture.Skills);
        return context;
    }

    private static BattleAiScoreContextAdapter ScoreContext(BountyHunterRuntimeFixture fixture, BattleAiScoreService service)
    {
        var context = new BattleAiScoreContextAdapter();
        context.Setup(service, fixture.State, fixture.Source, fixture.Runtime.GetGridService(),
            skillDefinitions: fixture.Skills, equipmentAbilityBindings: fixture.Bindings,
            itemDefinitions: fixture.Items, basicAttackSkillId: "basic_attack");
        return context;
    }

    private static BattleAiScoreInput Score(BountyHunterRuntimeFixture fixture, BattleAiScoreService service,
        BattleAiScoreContextAdapter context, BattleCommand command, BattlePreview preview) =>
        service.BuildSkillScoreInput(context, fixture.Skills["basic_attack"], command, preview,
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            new Dictionary<string, object> { ["action_kind"] = new StringName("skill"),
                ["action_label"] = "缉捕决策", ["score_bucket_id"] = new StringName("attack") });
}
