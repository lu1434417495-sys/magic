using System;
using System.Collections.Generic;
using Godot;

public partial class run_equipment_save_modifier_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestExecutionCommitsBeforeGrantingAdvantage();
            TestExistingAdvantageAndImmunityDoNotConsume();
            TestPreviewUsesCanonicalAdvantageWithoutConsuming();
            TestAdvantageCancelsDisadvantageAndConsumes();
            TestFailedUsageCommitDoesNotGrantAdvantage();
            TestFailedSaveRerollUsesSecondResultAndCommitsOnce();
            TestFailedSaveRerollKeepsAdvantageAndDisadvantage();
            TestFailedSaveRerollUsesWorseSecondDegree();
            TestFailedSaveRerollDoesNotConsumeOnSuccessOrImmunity();
            TestFailedSaveRerollPreviewProbabilityAndExhaustion();
            TestFailedSaveRerollSequentialPreviewBranches();
            TestNonDamageStatusSaveUsesEquipmentRerollPorts();
            RequestTestExit(_test.Finish("Equipment save modifier regression"));
        }
        catch (Exception ex)
        {
            ConsoleProcessOutput.WriteFailure($"Equipment save modifier regression crashed: {ex}");
            RequestTestExit(_test.Finish("Equipment save modifier regression", 1));
        }
    }

    private void TestExecutionCommitsBeforeGrantingAdvantage()
    {
        var port = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("enemy_source", "enemy");
        BattleUnitState target = MakeUnit("warned_target", "player");
        CombatEffectDefinition effect = MakeLightningSaveEffect();

        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            source,
            target,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 }, "lightning_spell")
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.AdvantageState.ToString(), "advantage", "Committed warning should grant advantage.");
        _test.Eq(result.NaturalRoll, 18, "Granted advantage should use the higher save roll.");
        _test.Eq(port.CommitCount, 1, "Execution should commit exactly one usage before rolling.");
        _test.True(
            HasValue(port.LastContext?.DamageTags, "lightning"),
            "Save modifier query should receive the effect damage tag."
        );
        _test.Eq(
            result.Sources.Count,
            1,
            "Applied equipment advantage should remain visible in canonical save sources."
        );
    }

    private void TestExistingAdvantageAndImmunityDoNotConsume()
    {
        var advantagePort = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("enemy_source_advantage", "enemy");
        BattleUnitState advantageTarget = MakeUnit("already_advantaged_target", "player");
        advantageTarget.AddSaveAdvantageTagTyped("lightning_spell");

        BattleSaveResolver.ResolveSaveResult(
            source,
            advantageTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, advantagePort, advantagePort, isPreview: false)
        );
        _test.Eq(advantagePort.QueryCount, 0, "An existing advantage should skip the warning query.");
        _test.Eq(advantagePort.CommitCount, 0, "An existing advantage must not consume usage.");

        var immunePort = new FakeSaveModifierPort();
        BattleUnitState immuneTarget = MakeUnit("immune_target", "player");
        immuneTarget.AddSaveImmunityTagTyped("lightning_spell");
        BattleSaveResult immune = BattleSaveResolver.ResolveSaveResult(
            source,
            immuneTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverride(1)
                .WithEquipmentSaveModifierPorts(null, immunePort, immunePort, isPreview: false)
        );
        _test.True(immune.Immune, "Immunity should still short-circuit the save roll.");
        _test.Eq(immunePort.QueryCount, 0, "Immunity should skip the warning query.");
        _test.Eq(immunePort.CommitCount, 0, "Immunity must not consume usage.");
    }

    private void TestPreviewUsesCanonicalAdvantageWithoutConsuming()
    {
        var port = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("preview_enemy", "enemy");
        BattleUnitState target = MakeUnit("preview_target", "player");
        CombatEffectDefinition effect = MakeLightningSaveEffect();

        BattleSaveProbabilityResult baseline =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(source, target, effect);
        BattleSaveProbabilityResult preview =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                source,
                target,
                effect,
                BattleSaveContext.ForSkill("lightning_spell")
                    .WithEquipmentSaveModifierPorts(null, port, null, isPreview: true)
            );

        _test.Eq(preview.AdvantageState.ToString(), "advantage", "Preview should expose warning advantage.");
        _test.True(
            preview.SuccessProbabilityBasisPoints > baseline.SuccessProbabilityBasisPoints,
            "Preview probability should use the same advantageous save branch as execution."
        );
        _test.Eq(port.CommitCount, 0, "Probability preview must remain read-only.");
    }

    private void TestAdvantageCancelsDisadvantageAndConsumes()
    {
        var port = new FakeSaveModifierPort();
        BattleUnitState source = MakeUnit("disadvantage_enemy", "enemy");
        BattleUnitState target = MakeUnit("disadvantaged_target", "player");
        target.AddSaveDisadvantageTagTyped("lightning_spell");

        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            source,
            target,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.AdvantageState.ToString(), "normal", "Granted advantage should cancel disadvantage.");
        _test.Eq(port.CommitCount, 1, "Cancelling disadvantage is a marginal benefit and should consume usage.");
    }

    private void TestFailedUsageCommitDoesNotGrantAdvantage()
    {
        var port = new FakeSaveModifierPort { CommitSucceeds = false };
        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("failed_commit_enemy", "enemy"),
            MakeUnit("failed_commit_target", "player"),
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.AdvantageState.ToString(), "normal", "A failed usage commit must not grant advantage.");
        _test.Eq(result.NaturalRoll, 2, "Without a committed warning the save should use one normal roll.");
        _test.Eq(port.CommitCount, 1, "Execution should attempt the atomic usage commit once.");
    }

    private void TestFailedSaveRerollUsesSecondResultAndCommitsOnce()
    {
        var port = new FakeFailedSaveRerollPort();
        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("reroll_enemy", "enemy"),
            MakeUnit("reroll_target", "player"),
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 }, "lightning_spell")
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.True(result.WasRerolled, "A failed initial save should use the available reroll.");
        _test.Eq(result.InitialNaturalRoll, 2, "The initial failed roll should remain recorded.");
        _test.Eq(result.NaturalRoll, 18, "The complete second result should become final.");
        _test.True(result.Success, "The successful second result should decide the save.");
        _test.Eq(result.RerollSourceId.ToString(), "reroll_instance", "Reroll source should be explicit.");
        _test.Eq(port.QueryCount, 1, "Advantage and a failed-save reroll should share one modifier query.");
        _test.Eq(port.CommitCount, 1, "The failed save should commit one usage before rerolling.");

        Godot.Collections.Dictionary projected = BattleSaveResultProjection.Project(result);
        _test.True(projected["was_rerolled"].AsBool(), "Projection should expose the reroll.");
        _test.Eq(projected["initial_natural_roll"].AsInt32(), 2, "Projection should keep the first roll.");
        _test.Eq(projected["natural_roll"].AsInt32(), 18, "Projection should expose the adopted roll.");
    }

    private void TestFailedSaveRerollKeepsAdvantageAndDisadvantage()
    {
        var advantagePort = new FakeFailedSaveRerollPort();
        BattleUnitState advantageTarget = MakeUnit("reroll_advantage_target", "player");
        advantageTarget.AddSaveAdvantageTagTyped("lightning_spell");
        BattleSaveResult advantage = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("reroll_advantage_enemy", "enemy"),
            advantageTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 10, 3, 18 })
                .WithEquipmentSaveModifierPorts(null, advantagePort, advantagePort, isPreview: false)
        );
        _test.Eq(advantage.InitialNaturalRoll, 10, "Initial advantage should select the higher first pair.");
        _test.Eq(advantage.NaturalRoll, 18, "Rerolled advantage should select the higher second pair.");
        _test.True(advantage.Success, "The second advantageous result should be adopted.");

        var disadvantagePort = new FakeFailedSaveRerollPort();
        BattleUnitState disadvantageTarget = MakeUnit("reroll_disadvantage_target", "player");
        disadvantageTarget.AddSaveDisadvantageTagTyped("lightning_spell");
        BattleSaveResult disadvantage = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("reroll_disadvantage_enemy", "enemy"),
            disadvantageTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 18, 2, 19, 16 })
                .WithEquipmentSaveModifierPorts(null, disadvantagePort, disadvantagePort, isPreview: false)
        );
        _test.Eq(disadvantage.InitialNaturalRoll, 2, "Initial disadvantage should select the lower first pair.");
        _test.Eq(disadvantage.NaturalRoll, 16, "Rerolled disadvantage should select the lower second pair.");
        _test.True(disadvantage.Success, "The second disadvantaged result should be adopted.");
    }

    private void TestFailedSaveRerollUsesWorseSecondDegree()
    {
        var port = new FakeFailedSaveRerollPort();
        BattleSaveResult result = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("worse_reroll_enemy", "enemy"),
            MakeUnit("worse_reroll_target", "player"),
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverrides(new[] { 10, 1 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );

        _test.Eq(result.InitialDegree, BattleSaveDegreeKind.Failure, "The first ordinary failure should be recorded.");
        _test.Eq(result.Degree, BattleSaveDegreeKind.CriticalFailure, "Natural 1 on the reroll must replace the better first degree.");
        _test.False(result.Success, "A failed reroll remains a failed save.");
        _test.Eq(port.CommitCount, 1, "A failed reroll still consumes the once-per-battle use.");
    }

    private void TestFailedSaveRerollDoesNotConsumeOnSuccessOrImmunity()
    {
        var successPort = new FakeFailedSaveRerollPort();
        BattleSaveResult success = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("success_enemy", "enemy"),
            MakeUnit("success_target", "player"),
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverride(20)
                .WithEquipmentSaveModifierPorts(null, successPort, successPort, isPreview: false)
        );
        _test.True(success.Success, "The initial natural 20 should succeed.");
        _test.False(success.WasRerolled, "An initial success should not reroll.");
        _test.Eq(successPort.CommitCount, 0, "An initial success must not consume reroll usage.");

        var immunePort = new FakeFailedSaveRerollPort();
        BattleUnitState immuneTarget = MakeUnit("reroll_immune_target", "player");
        immuneTarget.AddSaveImmunityTagTyped("lightning_spell");
        BattleSaveResult immune = BattleSaveResolver.ResolveSaveResult(
            MakeUnit("immune_enemy", "enemy"),
            immuneTarget,
            MakeLightningSaveEffect(),
            BattleSaveContext.WithSaveRollOverride(1)
                .WithEquipmentSaveModifierPorts(null, immunePort, immunePort, isPreview: false)
        );
        _test.True(immune.Immune, "Immunity should bypass the save roll.");
        _test.Eq(immunePort.QueryCount, 0, "Immunity should not query a failed-save reroll.");
        _test.Eq(immunePort.CommitCount, 0, "Immunity must not consume reroll usage.");
    }

    private void TestFailedSaveRerollPreviewProbabilityAndExhaustion()
    {
        var port = new FakeFailedSaveRerollPort();
        BattleUnitState source = MakeUnit("probability_enemy", "enemy");
        BattleUnitState target = MakeUnit("probability_target", "player");
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "lightning",
            power: 10,
            saveDc: 11,
            saveAbility: "agility",
            saveTag: "lightning_spell",
            savePartialOnSuccess: true
        );
        BattleSaveContext previewContext = BattleSaveContext.ForSkill("lightning_spell")
            .WithEquipmentSaveModifierPorts(null, port, null, isPreview: true);
        BattleSaveProbabilityResult normal =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                source,
                target,
                effect,
                previewContext
            );
        _test.True(normal.RerollAvailable, "Preview should expose the available reroll branch.");
        _test.Eq(normal.SingleRollSuccessProbabilityBasisPoints, 5000, "DC11 should retain the 50% base save chance.");
        _test.Eq(normal.SuccessProbabilityBasisPoints, 7500, "A one-use reroll should turn 50% into 75% for this save.");
        _test.Eq(port.CommitCount, 0, "Probability estimation must remain read-only.");
        BattleGradedSaveGradeDistribution grades =
            PhantasmalKillExecutionRules.EstimateGradeDistribution(normal, previewContext);
        _test.Eq(grades.CriticalSuccessBasisPoints, 750, "Reroll grade preview should retain first successes and reroll failures.");
        _test.Eq(grades.SuccessBasisPoints, 6750, "Reroll grade preview should use the second result's full success degree.");
        _test.Eq(grades.FailureBasisPoints, 2250, "Reroll grade preview should preserve ordinary failures from the second result.");
        _test.Eq(grades.CriticalFailureBasisPoints, 250, "Reroll grade preview should preserve critical failures from the second result.");

        BattleUnitState advantageTarget = MakeUnit("probability_advantage_target", "player");
        advantageTarget.AddSaveAdvantageTagTyped("lightning_spell");
        BattleSaveProbabilityResult advantage =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                source,
                advantageTarget,
                effect,
                BattleSaveContext.ForSkill("lightning_spell")
                    .WithEquipmentSaveModifierPorts(null, port, null, isPreview: true)
            );
        _test.Eq(advantage.SuccessProbabilityBasisPoints, 9375, "The reroll should preserve advantage on both attempts.");

        BattleUnitState disadvantageTarget = MakeUnit("probability_disadvantage_target", "player");
        disadvantageTarget.AddSaveDisadvantageTagTyped("lightning_spell");
        BattleSaveProbabilityResult disadvantage =
            BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
                source,
                disadvantageTarget,
                effect,
                BattleSaveContext.ForSkill("lightning_spell")
                    .WithEquipmentSaveModifierPorts(null, port, null, isPreview: true)
            );
        _test.Eq(disadvantage.SuccessProbabilityBasisPoints, 4375, "The reroll should preserve disadvantage on both attempts.");

        BattleSaveResolver.ResolveSaveResult(
            source,
            target,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );
        BattleSaveResult exhausted = BattleSaveResolver.ResolveSaveResult(
            source,
            target,
            effect,
            BattleSaveContext.WithSaveRollOverrides(new[] { 2, 18 })
                .WithEquipmentSaveModifierPorts(null, port, port, isPreview: false)
        );
        _test.False(exhausted.WasRerolled, "An exhausted once-per-battle source must not reroll again.");
        _test.Eq(exhausted.NaturalRoll, 2, "The exhausted save should keep its initial failed result.");
    }

    private void TestNonDamageStatusSaveUsesEquipmentRerollPorts()
    {
        var port = new FakeFailedSaveRerollPort();
        using var resolver = new BattleDamageResolver();
        resolver.SetEquipmentSaveModifierPorts(port, port);
        BattleUnitState source = MakeUnit("status_reroll_enemy", "enemy");
        BattleUnitState target = MakeUnit("status_reroll_target", "player");
        CombatEffectDefinition statusEffect = TestSkillDefinitionProjection.BuildEffect(
            "status",
            statusId: "pinned",
            power: 1,
            durationTu: 20,
            saveDc: 15,
            saveAbility: "agility",
            saveTag: "magic"
        );

        AttackEffectResolutionResult result = resolver.ResolveEffects(
            source,
            target,
            new[] { statusEffect },
            DamageResolutionContext.Empty().WithSaveRollOverrides(new[] { 2, 18 })
        );

        _test.False(target.HasStatusEffect("pinned"), "A successful equipment reroll should block a non-damage status.");
        _test.Eq(result.SaveResults?.Length ?? 0, 1, "The status save should remain in the typed result.");
        _test.True(
            result.SaveResults is { Length: 1 } && result.SaveResults[0].WasRerolled,
            "The non-damage status result should record the failed-save reroll."
        );
        _test.Eq(port.CommitCount, 1, "The status save should consume the shared once-per-battle reroll once.");
        using var batch = new BattleEventBatch();
        new BattleReportFormatter().AppendDamageResultLogLines(
            batch,
            source.display_name,
            target.display_name,
            result
        );
        _test.True(
            batch.log_lines.Contains(
                "status_reroll_target 豁免重掷：初次总值 2（失败）；第二次总值 18（成功），采用第二次结果。"
            ),
            "A non-damage status save should emit both reroll totals and identify the adopted result."
        );
    }

    private void TestFailedSaveRerollSequentialPreviewBranches()
    {
        var port = new StateBackedFailedSaveRerollPort();
        using var resolver = new BattleDamageResolver();
        resolver.SetEquipmentSaveModifierPorts(port, port);
        BattleUnitState source = MakeUnit("sequential_preview_enemy", "enemy");
        BattleUnitState target = MakeUnit("sequential_preview_target", "player");
        var state = new BattleState { battle_id = "sequential_save_preview" };
        state.SetUnit(source);
        state.SetUnit(target);
        BattleDamagePreviewWorkingSet workingSet =
            BattleDamagePreviewWorkingSet.CreateDetached(source, target, state);
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "lightning",
            power: 1,
            saveDc: 11,
            saveAbility: "agility",
            saveTag: "lightning_spell",
            savePartialOnSuccess: false
        );
        DamageResolutionContext context = DamageResolutionContext
            .ForSkill("three_saves")
            .WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);

        int[] expectedSaveProbabilities = { 7500, 6250, 5625 };
        for (int index = 0; index < expectedSaveProbabilities.Length; index++)
        {
            BattleDamagePreviewScoreResult score =
                resolver.PreviewDamageScoreOnWorkingSetTyped(
                workingSet,
                effect,
                context,
                BattleDamagePreviewRollMode.Average,
                BattleDamagePreviewSaveMode.Expected
            );
            _test.Eq(
                score.SaveEstimate.SaveSuccessProbabilityBasisPoints,
                expectedSaveProbabilities[index],
                $"sequential save {index + 1} should weight the remaining reroll branches."
            );
        }

        int allSuccessProbability = 0;
        int totalProbability = 0;
        foreach (BattleFatalInterceptPreviewBranch branch in workingSet.ContinuationBranches)
        {
            totalProbability += branch.ProbabilityBasisPoints;
            if (branch.TargetUnit?.GetCurrentHp() == 30)
                allSuccessProbability += branch.ProbabilityBasisPoints;
        }
        _test.Eq(totalProbability, 10000, "sequential save branches should retain full probability mass.");
        _test.Eq(
            allSuccessProbability,
            3125,
            "three independent 50% saves with one shared failure reroll should have 31.25% all-success probability."
        );
        _test.Eq(
            state.GetEquipmentPeriodUses("reroll_instance", "oath_review"),
            0,
            "branch-local preview commits must not mutate the canonical battle ledger."
        );
        BattleTestFixture.DisposeBattleFixture(null, state);
    }

    private static CombatEffectDefinition MakeLightningSaveEffect() =>
        TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "lightning",
            power: 10,
            saveDc: 15,
            saveAbility: "agility",
            saveTag: "lightning_spell",
            savePartialOnSuccess: true
        );

    private static BattleUnitState MakeUnit(StringName unitId, StringName factionId)
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = factionId,
            control_mode = "manual",
        }.WithCombatResourcesForTest(hp: 30, mp: 0, stamina: 20, ap: 2, isAlive: true);
        // Damage-packet completion clamps HP to max HP, so the fixture must keep HP within it.
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 30);
        unit.attribute_snapshot.SetValue("agility", 10);
        return unit;
    }

    private static bool HasValue(IReadOnlyList<StringName> values, StringName expected)
    {
        foreach (StringName value in values ?? Array.Empty<StringName>())
            if (value == expected)
                return true;
        return false;
    }

    private sealed class FakeSaveModifierPort
        : IBattleEquipmentSaveModifierQuery,
          IBattleEquipmentSaveModifierSink
    {
        private readonly BattleEquipmentSaveModifierCandidate _candidate = new()
        {
            SourceKey = "warning_instance::warning_binding::lightning_warning",
            BindingId = "warning_binding",
            EquipmentInstanceId = "warning_instance",
            Definition = new EquipmentSaveModifierDefinition
            {
                ModifierId = "lightning_warning",
                RequiredDamageTags = new[] { new StringName("lightning") },
                SourceTeamFilter = "enemy",
                GrantAdvantage = true,
                UsagePeriod = EquipmentAbilityUsagePeriodKind.PerWorldDay,
                MaxUses = 1,
            },
        };

        internal int QueryCount { get; private set; }
        internal int CommitCount { get; private set; }
        internal BattleEquipmentSaveModifierContext LastContext { get; private set; }
        internal bool CommitSucceeds { get; init; } = true;

        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
            BattleEquipmentSaveModifierContext context
        )
        {
            QueryCount += 1;
            LastContext = context;
            return new[] { _candidate };
        }

        public bool TryCommitSaveModifier(
            BattleEquipmentSaveModifierContext context,
            BattleEquipmentSaveModifierCandidate candidate
        )
        {
            CommitCount += 1;
            LastContext = context;
            return CommitSucceeds && ReferenceEquals(candidate, _candidate);
        }
    }

    private sealed class FakeFailedSaveRerollPort
        : IBattleEquipmentSaveModifierQuery,
          IBattleEquipmentSaveModifierSink
    {
        private readonly BattleEquipmentSaveModifierCandidate _candidate = new()
        {
            SourceKey = "reroll_instance::reroll_binding::oath_review",
            BindingId = "reroll_binding",
            EquipmentInstanceId = "reroll_instance",
            Definition = new EquipmentSaveModifierDefinition
            {
                ModifierId = "oath_review",
                RequiredDamageTags = Array.Empty<StringName>(),
                SourceTeamFilter = "any",
                RerollOnFailure = true,
                Priority = 100,
                UsagePeriod = EquipmentAbilityUsagePeriodKind.PerBattle,
                MaxUses = 1,
            },
        };

        internal int QueryCount { get; private set; }
        internal int CommitCount { get; private set; }
        private bool Used { get; set; }

        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
            BattleEquipmentSaveModifierContext context
        )
        {
            QueryCount += 1;
            return Used
                ? Array.Empty<BattleEquipmentSaveModifierCandidate>()
                : new[] { _candidate };
        }

        public bool TryCommitSaveModifier(
            BattleEquipmentSaveModifierContext context,
            BattleEquipmentSaveModifierCandidate candidate
        )
        {
            CommitCount += 1;
            if (Used || !ReferenceEquals(candidate, _candidate))
                return false;
            Used = true;
            return true;
        }
    }

    private sealed class StateBackedFailedSaveRerollPort
        : IBattleEquipmentSaveModifierQuery,
          IBattleEquipmentSaveModifierSink
    {
        private readonly BattleEquipmentSaveModifierCandidate _candidate = new()
        {
            SourceKey = "reroll_instance::reroll_binding::oath_review",
            BindingId = "reroll_binding",
            EquipmentInstanceId = "reroll_instance",
            Definition = new EquipmentSaveModifierDefinition
            {
                ModifierId = "oath_review",
                RequiredDamageTags = Array.Empty<StringName>(),
                SourceTeamFilter = "any",
                RerollOnFailure = true,
                Priority = 100,
                UsagePeriod = EquipmentAbilityUsagePeriodKind.PerBattle,
                MaxUses = 1,
            },
        };

        public IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
            BattleEquipmentSaveModifierContext context
        ) => context?.BattleState?.GetEquipmentPeriodUses(
                _candidate.EquipmentInstanceId,
                _candidate.Definition.ModifierId
            ) > 0
                ? Array.Empty<BattleEquipmentSaveModifierCandidate>()
                : new[] { _candidate };

        public bool TryCommitSaveModifier(
            BattleEquipmentSaveModifierContext context,
            BattleEquipmentSaveModifierCandidate candidate
        ) => ReferenceEquals(candidate, _candidate)
            && context?.BattleState?.TryCommitEquipmentPeriodUse(
                candidate.EquipmentInstanceId,
                candidate.Definition.ModifierId,
                candidate.Definition.MaxUses
            ) == true;
    }
}
