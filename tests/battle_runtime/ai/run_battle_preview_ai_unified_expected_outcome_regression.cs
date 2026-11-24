using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;

public partial class run_battle_preview_ai_unified_expected_outcome_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            TestCanonicalPreviewPopulatesStructuredExpectedOutcome();
            TestAiScoreServiceConsumesExpectedOutcomeWithoutReTraversingEffects();
            TestStaleCanonicalPreviewInvalidatesAfterLiveStateMutation();
            TestTypedActionHelperAlwaysRoutesLegalUnitSkillThroughCanonicalPreview();
            TestEquipmentAugmentSearcherEvaluatesAndSelectsHigherScoringAugment();
            TestExecutionOrchestratorOwnsNoPostPreviewOverrides();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Battle preview-AI unified expected outcome regression"));
    }

    private void TestCanonicalPreviewPopulatesStructuredExpectedOutcome()
    {
        SkillDefinition unitSkill = BuildUnitDamageSkill("unified_preview_unit_strike");
        SkillDefinition groundSkill = BuildGroundDamageSkill("unified_preview_ground_blast");
        BattleUnitState caster = BuildUnit("caster", "player", new Vector2I(1, 1), unitSkill, groundSkill);
        BattleUnitState target = BuildUnit("enemy_a", "enemy", new Vector2I(2, 1));
        using BattleTestFixture fixture = CreateFixture(
            "unified_expected_outcome_canonical",
            caster,
            target,
            unitSkill,
            groundSkill
        );

        var unitCommand = new BattleCommand
        {
            command_type = "skill",
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(unitSkill.SkillId),
            skill_id = unitSkill.SkillId,
            target_unit_id = target.unit_id,
        };
        BattlePreview unitPreview = fixture.Runtime.PreviewCommand(unitCommand);
        try
        {
            _test.True(
                unitPreview.allowed,
                $"Unit damage skill preview should be allowed: {string.Join(" | ", unitPreview.LogLinesTyped)}"
            );
            _test.True(
                unitPreview.ExpectedOutcomeTyped != null,
                "BattleSkillPreviewService must populate BattlePreview.ExpectedOutcomeTyped."
            );
            BattleSkillExpectedOutcomePreview expected = unitPreview.ExpectedOutcomeTyped;
            if (expected == null)
                return;
            _test.Eq(expected.PlannedTargetUnitIds.Count, 1, "Unit expected outcome must include one planned target.");
            _test.Eq(expected.TargetOutcomes.Count, 1, "Unit expected outcome must include one target metric record.");
            _test.True(expected.TargetOutcomes[0].Damage > 0, "Unit expected outcome must report positive expected damage.");
            _test.True(
                expected.HitRatePercent > 0 && expected.HitRatePercent <= 100,
                "Unit expected outcome must record valid hit rate percent."
            );

            using var scoreService = new BattleAiScoreService();
            scoreService.Setup(fixture.Runtime.GetDamageResolver());
            scoreService.BeginDecisionScope(fixture.State, caster);
            var aiContext = new BattleAiContext();
            aiContext.ResetForDecision(
                fixture.State,
                caster,
                fixture.Runtime.GetGridService(),
                new BattleAiRuntimeActionPlan(),
                fixture.Runtime.GetSkillDefinitionIndexTyped(),
                traceEnabled: false
            );
            BattleAiScoreInput scoreInput = scoreService.BuildSkillScoreInput(
                aiContext,
                unitSkill,
                unitCommand,
                unitPreview,
                unitSkill.CombatProfile.EffectDefinitions
            );
            _test.Eq(
                scoreInput.estimated_damage,
                expected.TargetOutcomes[0].Damage,
                "BattleAiScoreService must preserve canonical expected damage directly."
            );
            _test.Eq(
                scoreInput.estimated_hit_rate_percent,
                expected.HitRatePercent,
                "BattleAiScoreService must preserve canonical hit rate directly."
            );
            aiContext.ClearRuntimeBindings();
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(unitPreview);
        }

        var groundCommand = new BattleCommand
        {
            command_type = "skill",
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(groundSkill.SkillId),
            skill_id = groundSkill.SkillId,
            target_coord = target.GetAnchorCoord(),
        };
        BattlePreview groundPreview = fixture.Runtime.PreviewCommand(groundCommand);
        try
        {
            _test.True(
                groundPreview.allowed,
                $"Ground damage skill preview should be allowed: {string.Join(" | ", groundPreview.LogLinesTyped)}"
            );
            _test.True(
                groundPreview.ExpectedOutcomeTyped != null,
                "Ground canonical preview must also populate BattlePreview.ExpectedOutcomeTyped."
            );
            if (groundPreview.ExpectedOutcomeTyped == null)
                return;
            _test.Eq(
                groundPreview.ExpectedOutcomeTyped.TargetOutcomes.Count,
                1,
                "Ground expected outcome must contain the affected target unit."
            );
            _test.True(
                groundPreview.ExpectedOutcomeTyped.TargetOutcomes[0].Damage > 0,
                "Ground expected outcome must report positive expected damage."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(groundPreview);
        }
    }

    private void TestAiScoreServiceConsumesExpectedOutcomeWithoutReTraversingEffects()
    {
        SkillDefinition effectlessSkill = BuildUnitDamageSkill("unified_expected_direct_consume", emptyEffects: true);
        BattleUnitState caster = BuildUnit("caster", "player", new Vector2I(1, 1), effectlessSkill);
        BattleUnitState target = BuildUnit("enemy_b", "enemy", new Vector2I(2, 1));
        using BattleTestFixture fixture = CreateFixture(
            "unified_expected_outcome_direct_consume",
            caster,
            target,
            effectlessSkill
        );

        var command = new BattleCommand
        {
            command_type = "skill",
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(effectlessSkill.SkillId),
            skill_id = effectlessSkill.SkillId,
            target_unit_id = target.unit_id,
        };
        var canonicalOutcome = new BattleSkillExpectedOutcomePreview
        {
            PlannedTargetUnitIds = new[] { target.unit_id },
            TargetOutcomes = new[]
            {
                new BattleTargetExpectedOutcome
                {
                    TargetUnitId = target.unit_id,
                    IsEmpty = false,
                    Damage = 17,
                    PostSaveDamage = 17,
                    HarmfulStatusCount = 2,
                },
            },
            HitRatePercent = 80,
            HitPayoffProbabilityBasisPoints = 8000,
        };
        var preview = new BattlePreview { allowed = true };
        preview.SetTargetUnitIds(new[] { target.unit_id });
        preview.SetExpectedOutcome(canonicalOutcome);
        try
        {
            using var scoreService = new BattleAiScoreService();
            scoreService.Setup(fixture.Runtime.GetDamageResolver());
            scoreService.BeginDecisionScope(fixture.State, caster);
            var aiContext = new BattleAiContext();
            aiContext.ResetForDecision(
                fixture.State,
                caster,
                fixture.Runtime.GetGridService(),
                new BattleAiRuntimeActionPlan(),
                fixture.Runtime.GetSkillDefinitionIndexTyped(),
                traceEnabled: false
            );

            BattleAiScoreInput scoreInput = scoreService.BuildSkillScoreInput(
                aiContext,
                effectlessSkill,
                command,
                preview,
                Array.Empty<CombatEffectDefinition>()
            );
            _test.Eq(
                scoreInput.estimated_damage,
                17,
                "BattleAiScoreService must consume ExpectedOutcomeTyped.Damage even when effectDefinitions is empty."
            );
            _test.Eq(
                scoreInput.estimated_status_count,
                2,
                "BattleAiScoreService must consume ExpectedOutcomeTyped.HarmfulStatusCount directly."
            );
            _test.Eq(
                scoreInput.estimated_hit_rate_percent,
                80,
                "BattleAiScoreService must consume ExpectedOutcomeTyped.HitRatePercent directly."
            );
            aiContext.ClearRuntimeBindings();
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
    }

    private void TestStaleCanonicalPreviewInvalidatesAfterLiveStateMutation()
    {
        SkillDefinition unitSkill = BuildUnitDamageSkill("unified_expected_freshness_strike");
        BattleUnitState caster = BuildUnit("caster", "player", new Vector2I(1, 1), unitSkill);
        BattleUnitState target = BuildUnit("enemy_fresh", "enemy", new Vector2I(2, 1));
        using BattleTestFixture fixture = CreateFixture(
            "unified_expected_outcome_freshness",
            caster,
            target,
            unitSkill
        );

        var command = new BattleCommand
        {
            command_type = "skill",
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(unitSkill.SkillId),
            skill_id = unitSkill.SkillId,
            target_unit_id = target.unit_id,
        };
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            BattleSkillExpectedOutcomePreview expected = preview.ExpectedOutcomeTyped;
            _test.True(
                expected != null && expected.StateFingerprint != 0UL,
                "Canonical preview expected outcome must record a non-zero state freshness fingerprint."
            );
            if (expected == null)
                return;

            using var scoreService = new BattleAiScoreService();
            scoreService.Setup(fixture.Runtime.GetDamageResolver());
            scoreService.BeginDecisionScope(fixture.State, caster);
            var aiContext = new BattleAiContext();
            aiContext.ResetForDecision(
                fixture.State,
                caster,
                fixture.Runtime.GetGridService(),
                new BattleAiRuntimeActionPlan(),
                fixture.Runtime.GetSkillDefinitionIndexTyped(),
                traceEnabled: false
            );

            BattleAiScoreInput initialScore = scoreService.BuildSkillScoreInput(
                aiContext,
                unitSkill,
                command,
                preview,
                unitSkill.CombatProfile.EffectDefinitions
            );
            _test.Eq(
                initialScore.estimated_lethal_target_count,
                0,
                "Full-HP target must not be estimated as lethal initially."
            );

            target.SetCurrentHp(1);
            BattleAiScoreInput mutatedScore = scoreService.BuildSkillScoreInput(
                aiContext,
                unitSkill,
                command,
                preview,
                unitSkill.CombatProfile.EffectDefinitions
            );
            _test.Eq(
                mutatedScore.estimated_lethal_target_count,
                1,
                "Mutating live target HP after PreviewCommand must invalidate the stale expected-outcome fingerprint and reflect lethality."
            );
            aiContext.ClearRuntimeBindings();
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
    }

    private void TestTypedActionHelperAlwaysRoutesLegalUnitSkillThroughCanonicalPreview()
    {
        MethodInfo legacyWhitelist = typeof(BattleAiTypedActionHelper).GetMethod(
            "RequiresCanonicalUnitSkillPreview",
            BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        );
        _test.True(
            legacyWhitelist == null,
            "Hand-written RequiresCanonicalUnitSkillPreview whitelist must be removed from BattleAiTypedActionHelper."
        );

        SkillDefinition skill = BuildUnitDamageSkill("unified_canonical_routing_skill");
        BattleUnitState caster = BuildUnit("caster", "player", new Vector2I(1, 1), skill);
        BattleUnitState target = BuildUnit("enemy_c", "enemy", new Vector2I(2, 1));
        using BattleTestFixture fixture = CreateFixture(
            "unified_canonical_routing",
            caster,
            target,
            skill
        );

        int previewCalls = 0;
        var aiContext = new BattleAiContext();
        aiContext.ResetForDecision(
            fixture.State,
            caster,
            fixture.Runtime.GetGridService(),
            new BattleAiRuntimeActionPlan(),
            fixture.Runtime.GetSkillDefinitionIndexTyped(),
            traceEnabled: false
        );
        aiContext.preview_command_callback = cmd =>
        {
            previewCalls++;
            return fixture.Runtime.PreviewCommand(cmd);
        };

        var command = new BattleCommand
        {
            command_type = "skill",
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            skill_id = skill.SkillId,
            target_unit_id = target.unit_id,
        };
        var fastPreview = new BattlePreview { allowed = true };
        fastPreview.SetTargetUnitIds(new[] { target.unit_id });
        BattlePreview resolved = null;
        try
        {
            var helper = new BattleAiTypedActionHelper();
            resolved = helper.ResolveCanonicalUnitSkillPreview(aiContext, command, fastPreview);
            _test.Eq(
                previewCalls,
                1,
                "ResolveCanonicalUnitSkillPreview must always invoke canonical preview_command_callback for legal commands."
            );
            _test.True(
                resolved?.ExpectedOutcomeTyped != null,
                "Canonical preview returned by helper must carry ExpectedOutcomeTyped."
            );
        }
        finally
        {
            aiContext.ClearRuntimeBindings();
            BattleTestFixture.DisposeBattlePreview(fastPreview);
            BattleTestFixture.DisposeBattlePreview(resolved);
        }
    }

    private void TestEquipmentAugmentSearcherEvaluatesAndSelectsHigherScoringAugment()
    {
        SkillDefinition skill = BuildUnitDamageSkill("unified_augment_search_skill");
        BattleUnitState caster = BuildUnit("caster", "player", new Vector2I(1, 1), skill);
        BattleUnitState target = BuildUnit("enemy_d", "enemy", new Vector2I(2, 1));
        using BattleTestFixture fixture = CreateFixture(
            "unified_augment_search",
            caster,
            target,
            skill
        );

        var aiContext = new BattleAiContext();
        aiContext.ResetForDecision(
            fixture.State,
            caster,
            fixture.Runtime.GetGridService(),
            new BattleAiRuntimeActionPlan(),
            fixture.Runtime.GetSkillDefinitionIndexTyped(),
            traceEnabled: false
        );
        StringName ringModifierId = "flame_ring_boost";
        aiContext.equipment_spell_option_callback = (_, _, _) =>
            new BattleEquipmentSpellOptionSnapshot(ringModifierId, 2, 6, 1, Available: true);
        var allocatedPreviews = new List<BattlePreview>();
        aiContext.preview_command_callback = _ =>
        {
            var p = new BattlePreview { allowed = true };
            p.SetTargetUnitIds(new[] { target.unit_id });
            allocatedPreviews.Add(p);
            return p;
        };

        var baselineCommand = new BattleCommand
        {
            command_type = "skill",
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            skill_id = skill.SkillId,
            target_unit_id = target.unit_id,
        };
        var baselinePreview = new BattlePreview { allowed = true };
        baselinePreview.SetTargetUnitIds(new[] { target.unit_id });
        var baselineScore = new BattleAiScoreInput
        {
            command = baselineCommand,
            total_score = 100,
            estimated_lethal_target_count = 0,
        };

        try
        {
            BattleAiEquipmentAugmentSearchResult upgraded = BattleAiEquipmentAugmentSearcher.Search(
                new BattleAiEquipmentAugmentSearchRequest(
                    aiContext,
                    skill,
                    skill.CombatProfile.EffectDefinitions,
                    baselineCommand,
                    baselinePreview,
                    baselineScore,
                    "base",
                    (cmd, _) => new BattleAiScoreInput
                    {
                        command = cmd,
                        total_score = cmd.GetEquipmentSpellModifierId() == ringModifierId ? 160 : 100,
                        estimated_lethal_target_count =
                            cmd.GetEquipmentSpellModifierId() == ringModifierId ? 1 : 0,
                    }
                )
            );
            _test.True(
                upgraded.SpellModifierSelected,
                "Shared augment searcher must select equipment spell modifier when canonical score and lethal gain improve."
            );
            _test.Eq(
                upgraded.Command.GetEquipmentSpellModifierId(),
                ringModifierId,
                "Selected command must carry the chosen equipment spell modifier id."
            );
            _test.Eq(upgraded.ScoreInput.total_score, 160, "Returned score must reflect the augmented candidate.");

            BattleAiEquipmentAugmentSearchResult rejected = BattleAiEquipmentAugmentSearcher.Search(
                new BattleAiEquipmentAugmentSearchRequest(
                    aiContext,
                    skill,
                    skill.CombatProfile.EffectDefinitions,
                    baselineCommand,
                    baselinePreview,
                    baselineScore,
                    "base",
                    (cmd, _) => new BattleAiScoreInput
                    {
                        command = cmd,
                        total_score = cmd.GetEquipmentSpellModifierId() == ringModifierId ? 80 : 100,
                        estimated_lethal_target_count = 0,
                    }
                )
            );
            _test.False(
                rejected.SpellModifierSelected,
                "Shared augment searcher must keep baseline when augmented candidate scores lower."
            );
            _test.Eq(
                rejected.Command.GetEquipmentSpellModifierId(),
                new StringName(""),
                "Rejected augment must leave baseline command unmodified."
            );
        }
        finally
        {
            aiContext.ClearRuntimeBindings();
            BattleTestFixture.DisposeBattlePreview(baselinePreview);
            foreach (BattlePreview preview in allocatedPreviews)
                BattleTestFixture.DisposeBattlePreview(preview);
        }
    }

    private void TestExecutionOrchestratorOwnsNoPostPreviewOverrides()
    {
        BindingFlags allMembers =
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (MethodInfo method in typeof(BattleSkillExecutionOrchestrator).GetMethods(allMembers))
        {
            bool touchesBattlePreview =
                method.ReturnType == typeof(BattlePreview)
                || Array.Exists(
                    method.GetParameters(),
                    parameter => parameter.ParameterType == typeof(BattlePreview)
                );
            _test.False(
                touchesBattlePreview,
                $"BattleSkillExecutionOrchestrator must not declare BattlePreview method '{method.Name}'."
            );
        }

        FieldInfo previewField = typeof(BattleRuntimeModule).GetField(
            "_skill_preview_service",
            BindingFlags.Instance | BindingFlags.NonPublic
        );
        _test.True(
            previewField != null && previewField.FieldType == typeof(BattleSkillPreviewService),
            "BattleRuntimeModule must own _skill_preview_service directly."
        );
    }

    private static BattleTestFixture CreateFixture(
        string battleId,
        BattleUnitState caster,
        BattleUnitState target,
        params SkillDefinition[] skills
    )
    {
        var skillMap = new Dictionary<StringName, SkillDefinition>();
        foreach (SkillDefinition skill in skills ?? Array.Empty<SkillDefinition>())
            skillMap[skill.SkillId] = skill;
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            battleId,
            new Vector2I(5, 5),
            new[] { caster },
            new[] { target }
        );
        fixture.Runtime.setup(skill_definitions: skillMap);
        fixture.Runtime.SetupStateForTests(fixture.State);
        return fixture;
    }

    private static SkillDefinition BuildUnitDamageSkill(StringName skillId, bool emptyEffects = false)
    {
        CombatEffectDefinition[] effects = emptyEffects
            ? Array.Empty<CombatEffectDefinition>()
            : new[]
            {
                TestSkillDefinitionProjection.BuildEffect(
                    "damage",
                    power: 10,
                    damageTag: "physical_slash",
                    effectTargetTeamFilter: "enemy"
                ),
            };
        return TestSkillDefinitionProjection.BuildSkill(
            skillId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                effects: effects,
                targetMode: "unit",
                targetTeamFilter: "enemy",
                rangeValue: 3,
                rangePattern: "diamond",
                apCost: 1,
                staminaCost: 1,
                attackResolutionMode: "auto"
            )
        );
    }

    private static SkillDefinition BuildGroundDamageSkill(StringName skillId)
    {
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            power: 9,
            damageTag: "fire",
            effectTargetTeamFilter: "enemy"
        );
        return TestSkillDefinitionProjection.BuildSkill(
            skillId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                effects: new[] { effect },
                targetMode: "ground",
                targetTeamFilter: "enemy",
                rangeValue: 4,
                rangePattern: "diamond",
                areaPattern: "square",
                areaValue: 1,
                apCost: 1,
                staminaCost: 1,
                attackResolutionMode: "direct_effect"
            )
        );
    }

    private static BattleUnitState BuildUnit(
        StringName unitId,
        StringName factionId,
        Vector2I coord,
        params SkillDefinition[] skills
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, factionId, coord, 2, 40);
        unit.attribute_snapshot.SetValue("mp_max", 20);
        unit.attribute_snapshot.SetValue("stamina_max", 20);
        unit.attribute_snapshot.SetValue("armor_class", 10);
        unit.attribute_snapshot.SetValue("base_attack_bonus", 5);
        unit.attribute_snapshot.SetValue("strength", 14);
        unit.attribute_snapshot.SetValue("intelligence", 14);
        unit.SetCurrentMp(20);
        unit.SetCurrentStamina(20);
        foreach (SkillDefinition skill in skills ?? Array.Empty<SkillDefinition>())
        {
            unit.AddKnownActiveSkill(skill.SkillId);
            unit.SetKnownSkillLevelTyped(skill.SkillId, 1);
        }
        return unit;
    }
}
