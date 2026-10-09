using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_half_orc_body_traits_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestCatFallReductionOnlyAtRealFallEntrypoint();
            TestBullKnockbackUsesSourceBonusBeforeTargetResistance();
            TestWolfMeleeBonusTracksEligibleNearbyAllies();
            TestWolfProductionWhirlwindVariantUsesPerStepDelivery();
            TestFoxOnlyReducesDirectionalArmorPenalty();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Half-orc body traits regression"));
    }

    private void TestCatFallReductionOnlyAtRealFallEntrypoint()
    {
        AssertCatGroundFallCase(1, 0);
        AssertCatGroundFallCase(2, 0);

        BattleUnitState source = Unit("cat_fall_source", "player", new Vector2I(0, 1));
        BattleUnitState target = Unit("cat_fall_target", "enemy", new Vector2I(2, 1));
        target.attribute_snapshot.SetValue(AttributeService.HP_MAX, 40);
        target.SetCurrentHp(40);
        ApplyInnateStatus(
            target,
            BattleInnateTraitRules.FallDamageLayerStatusId,
            2
        );
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "half_orc_cat_fall",
            new Vector2I(6, 3),
            new[] { source },
            new[] { target }
        );
        fixture.Runtime.GetGridService().ApplyHeightDelta(
            fixture.State,
            target.GetAnchorCoord(),
            4
        );
        using var lowerFixture = new CombatEffectDef
        {
            effect_type = "height_delta",
            height_delta = -4,
        };
        CombatEffectDefinition lower = CombatEffectDefinition.FromDiagnosticFixture(
            lowerFixture,
            "half_orc_cat_fall.lower"
        );
        using var batch = new BattleEventBatch();
        fixture.Runtime.ApplyGroundTerrainEffectsResultTyped(
            source,
            null,
            new[] { lower },
            new[] { target.GetAnchorCoord() },
            batch
        );

        _test.Eq(target.GetCurrentHp(), 36, "4层真实地形坠落减2层后应造成4点伤害。");
        _test.True(
            batch.LogLinesTyped.Any(line => line.Contains("伤害层数由 4 降为 2")),
            "真实坠落日志应说明原层数与减免后的层数。"
        );

        int hpBeforeCollisionReuse = target.GetCurrentHp();
        fixture.Runtime.GetDamageResolver().ResolveFallDamageResult(
            target,
            1,
            fixture.State
        );
        _test.Eq(
            target.GetCurrentHp(),
            hpBeforeCollisionReuse - 2,
            "通用碰撞复用的 ResolveFallDamageResult 不得自动套用猫裔减层。"
        );
    }

    private void AssertCatGroundFallCase(int originalLayers, int expectedDamage)
    {
        BattleUnitState source = Unit(
            $"cat_fall_{originalLayers}_source",
            "player",
            new Vector2I(0, 1)
        );
        BattleUnitState target = Unit(
            $"cat_fall_{originalLayers}_target",
            "enemy",
            new Vector2I(2, 1)
        );
        target.attribute_snapshot.SetValue(AttributeService.HP_MAX, 40);
        target.SetCurrentHp(40);
        ApplyInnateStatus(
            target,
            BattleInnateTraitRules.FallDamageLayerStatusId,
            2
        );
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            $"half_orc_cat_fall_{originalLayers}",
            new Vector2I(6, 3),
            new[] { source },
            new[] { target }
        );
        fixture.Runtime.GetGridService().ApplyHeightDelta(
            fixture.State,
            target.GetAnchorCoord(),
            originalLayers
        );
        using var lowerFixture = new CombatEffectDef
        {
            effect_type = "height_delta",
            height_delta = -originalLayers,
        };
        CombatEffectDefinition lower = CombatEffectDefinition.FromDiagnosticFixture(
            lowerFixture,
            $"half_orc_cat_fall_{originalLayers}.lower"
        );
        using var batch = new BattleEventBatch();
        fixture.Runtime.ApplyGroundTerrainEffectsResultTyped(
            source,
            null,
            new[] { lower },
            new[] { target.GetAnchorCoord() },
            batch
        );
        _test.Eq(
            target.GetCurrentHp(),
            40 - expectedDamage,
            $"{originalLayers}层真实坠落应在减2层后造成{expectedDamage}点伤害。"
        );
        _test.True(
            batch.LogLinesTyped.Any(line => line.Contains(
                $"伤害层数由 {originalLayers} 降为 {Math.Max(originalLayers - 2, 0)}"
            )),
            $"{originalLayers}层真实坠落应记录减层结果。"
        );
    }

    private void TestBullKnockbackUsesSourceBonusBeforeTargetResistance()
    {
        BattleUnitState source = Unit("bull_push_source", "player", new Vector2I(0, 1));
        BattleUnitState target = Unit("bull_push_target", "enemy", new Vector2I(2, 1));
        ApplyInnateStatus(
            source,
            BattleInnateTraitRules.KnockbackDistanceStatusId,
            1
        );
        ApplyInnateStatus(
            target,
            BattleForcedMoveResistanceRules.TraitDerivedStatusId,
            1
        );
        CombatEffectDefinition knockback = ForcedMove(1);
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "half_orc_bull_push",
            new Vector2I(7, 3),
            new[] { source },
            new[] { target }
        );
        using var batch = new BattleEventBatch();
        int moved = fixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
            source,
            target,
            knockback,
            batch,
            BattleForcedMoveContext.Empty
        );
        _test.Eq(moved, 1, "牛裔1格击退应先变2格，再被目标抵抗减回1格。");
        _test.Eq(target.GetAnchorCoord(), new Vector2I(3, 1), "正式击退应使用同一有效距离。");
        _test.Eq(
            BattleKnockbackDistanceRules.ResolveRequestedDistance(
                source,
                BattleForcedMoveMode.Knockback,
                0
            ),
            0,
            "原始零距离不得凭空产生击退。"
        );
        _test.Eq(
            BattleKnockbackDistanceRules.ResolveRequestedDistance(
                source,
                BattleForcedMoveMode.WindPush,
                1
            ),
            1,
            "来源加成不得影响 WindPush。"
        );

        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            "half_orc_bull_ai",
            "Bull AI",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "half_orc_bull_ai",
                new[] { knockback },
                targetMode: "unit",
                targetTeamFilter: "enemy",
                rangeValue: 4
            )
        );
        var preview = new BattlePreview { allowed = true };
        preview.SetTargetUnitIds(new[] { target.unit_id });
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = source.unit_id,
            skill_id = skill.SkillId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = source,
            grid_service = fixture.Runtime.GetGridService(),
        };
        context.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        using var scoreService = new BattleAiScoreService();
        BattleAiScoreInput score = scoreService.BuildSkillScoreInput(
            context,
            skill,
            command,
            preview,
            new[] { knockback },
            new Dictionary<string, object>(StringComparer.Ordinal)
        );
        _test.Eq(score?.estimated_control_count ?? -1, 1, "AI应把牛裔加成后仍有1格的击退计为控制。");
        BattleTestFixture.DisposeBattleAiScoreInput(score);

        BattleUnitState zeroSource = Unit("bull_zero_source", "player", new Vector2I(0, 1));
        BattleUnitState zeroTarget = Unit("bull_zero_target", "enemy", new Vector2I(2, 1));
        ApplyInnateStatus(
            zeroSource,
            BattleInnateTraitRules.KnockbackDistanceStatusId,
            1
        );
        using (BattleTestFixture zeroFixture = BattleTestFixture.CreateFlatBattle(
            "half_orc_bull_zero",
            new Vector2I(6, 3),
            new[] { zeroSource },
            new[] { zeroTarget }
        ))
        using (var zeroBatch = new BattleEventBatch())
        {
            _test.Eq(
                zeroFixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
                    zeroSource,
                    zeroTarget,
                    ForcedMove(0),
                    zeroBatch,
                    BattleForcedMoveContext.Empty
                ),
                0,
                "正式入口的原始零距离不得被牛裔被动抬成1格。"
            );
        }

        BattleUnitState blockedSource = Unit("bull_blocked_source", "player", new Vector2I(0, 1));
        BattleUnitState blockedTarget = Unit("bull_blocked_target", "enemy", new Vector2I(2, 1));
        BattleUnitState blocker = Unit("bull_blocker", "enemy", new Vector2I(3, 1));
        ApplyInnateStatus(
            blockedSource,
            BattleInnateTraitRules.KnockbackDistanceStatusId,
            1
        );
        using (BattleTestFixture blockedFixture = BattleTestFixture.CreateFlatBattle(
            "half_orc_bull_blocked",
            new Vector2I(7, 3),
            new[] { blockedSource },
            new[] { blockedTarget, blocker }
        ))
        using (var blockedBatch = new BattleEventBatch())
        {
            _test.Eq(
                blockedFixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
                    blockedSource,
                    blockedTarget,
                    ForcedMove(1),
                    blockedBatch,
                    BattleForcedMoveContext.Empty
                ),
                0,
                "牛裔加成后的请求仍须被首格占位截停。"
            );
            _test.Eq(
                BattleKnockbackDistanceRules.ResolveRequestedDistance(
                    blockedSource,
                    BattleForcedMoveMode.Knockback,
                    1
                ),
                2,
                "同一Knockback入口只应应用一次来源+1。"
            );
        }
    }

    private void TestWolfMeleeBonusTracksEligibleNearbyAllies()
    {
        CombatEffectDefinition weaponDamage = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            power: 1,
            damageTag: "physical_slash",
            requiresWeapon: true,
            addWeaponDice: true,
            useWeaponPhysicalDamageTag: true
        );
        SkillDefinition meleeSkill = TestSkillDefinitionProjection.BuildSkill(
            "half_orc_wolf_melee",
            "Wolf melee",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "half_orc_wolf_melee",
                new[] { weaponDamage },
                rangeValue: 1,
                attackResolutionMode: "fate_attack"
            )
        );
        BattleUnitState actor = Unit("wolf_actor", "player", new Vector2I(2, 2));
        BattleUnitState ally = Unit("wolf_ally", "player", new Vector2I(0, 0));
        BattleUnitState secondAlly = Unit("wolf_second_ally", "player", new Vector2I(2, 3));
        BattleUnitState target = Unit("wolf_target", "enemy", new Vector2I(3, 2));
        ApplyMeleeWeapon(actor);
        ApplyInnateStatus(
            actor,
            BattleInnateTraitRules.NearbyAllyMeleeAttackStatusId,
            2
        );
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "half_orc_wolf_support",
            new Vector2I(7, 6),
            new[] { actor, ally, secondAlly },
            new[] { target }
        );
        BattleAttackCheckPolicyService policy = fixture.Runtime.GetAttackCheckPolicyService();

        secondAlly.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleStatusSemanticTable.STATUS_STUNNED,
                stacks = 1,
                duration = 50,
            }
        );
        int unsupportedRate = BuildWolfPreview(policy, fixture.State, actor, target, meleeSkill)
            .SuccessRatePercent;

        fixture.Runtime.GetGridService().MoveUnit(
            fixture.State,
            ally,
            new Vector2I(2, 1)
        );
        AttackPreviewData supportedPreview = BuildWolfPreview(
            policy,
            fixture.State,
            actor,
            target,
            meleeSkill
        );
        _test.Eq(
            supportedPreview.SuccessRatePercent,
            unsupportedRate + 10,
            "一名邻近且未硬控的队友应给MeleeWeapon检定+2。"
        );
        secondAlly.EraseStatusEffect(BattleStatusSemanticTable.STATUS_STUNNED);
        _test.Eq(
            BuildWolfPreview(policy, fixture.State, actor, target, meleeSkill).SuccessRatePercent,
            supportedPreview.SuccessRatePercent,
            "多名合格邻近队友不得叠加狼裔加值。"
        );
        SkillDefinition nonWeaponSkill = TestSkillDefinitionProjection.BuildSkill(
            "half_orc_wolf_spell",
            "Wolf spell",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "half_orc_wolf_spell",
                new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage",
                        power: 1,
                        damageTag: "arcane"
                    ),
                },
                rangeValue: 1,
                attackResolutionMode: "fate_attack"
            )
        );
        _test.Eq(
            BuildWolfPreview(policy, fixture.State, actor, target, nonWeaponSkill)
                .SuccessRatePercent,
            unsupportedRate,
            "邻近协同不得提高非MeleeWeapon攻击检定。"
        );
        ally.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleStatusSemanticTable.STATUS_PARALYZED,
                stacks = 1,
                duration = 50,
            }
        );
        secondAlly.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleStatusSemanticTable.STATUS_STUNNED,
                stacks = 1,
                duration = 50,
            }
        );
        _test.Eq(
            BuildWolfPreview(policy, fixture.State, actor, target, meleeSkill).SuccessRatePercent,
            unsupportedRate,
            "死亡或硬控队友不得启用狼裔加值。"
        );
        ally.EraseStatusEffect(BattleStatusSemanticTable.STATUS_PARALYZED);
        secondAlly.EraseStatusEffect(BattleStatusSemanticTable.STATUS_STUNNED);

        var battlePreview = new BattlePreview
        {
            allowed = true,
            hit_preview = supportedPreview,
        };
        battlePreview.SetTargetUnitIds(new[] { target.unit_id });
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_id = meleeSkill.SkillId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
        };
        command.AddTargetUnitId(target.unit_id);
        var context = new BattleAiContext
        {
            state = fixture.State,
            unit_state = actor,
            grid_service = fixture.Runtime.GetGridService(),
        };
        context.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition> { [meleeSkill.SkillId] = meleeSkill }
        );
        using var scoreService = new BattleAiScoreService();
        BattleAiScoreInput score = scoreService.BuildSkillScoreInput(
            context,
            meleeSkill,
            command,
            battlePreview,
            new[] { weaponDamage },
            new Dictionary<string, object>(StringComparer.Ordinal)
        );
        _test.Eq(
            score?.estimated_hit_rate_percent ?? -1,
            supportedPreview.SuccessRatePercent,
            "AI评分应消费与正式preview相同的狼裔命中率。"
        );
        BattleTestFixture.DisposeBattleAiScoreInput(score);
    }

    private void TestFoxOnlyReducesDirectionalArmorPenalty()
    {
        BattleUnitState attacker = Unit("fox_attacker", "player", new Vector2I(3, 2));
        BattleUnitState defender = Unit("fox_defender", "enemy", new Vector2I(2, 2));
        defender.SetFacing(BattleFacing.East);
        defender.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 15);
        ApplyInnateStatus(
            defender,
            BattleInnateTraitRules.DirectionalAcPenaltyStatusId,
            1
        );
        using var resolver = new BattleHitResolver();

        AttackCheckInput front = resolver.BuildSkillAttackCheck(attacker, defender, null);
        attacker.SetAnchorCoord(new Vector2I(2, 1));
        AttackCheckInput side = resolver.BuildSkillAttackCheck(attacker, defender, null);
        attacker.SetAnchorCoord(new Vector2I(1, 2));
        AttackCheckInput rear = resolver.BuildSkillAttackCheck(attacker, defender, null);

        _test.Eq(front.FacingArmorClassPenalty, 0, "正面攻击不应获得狐裔收益。");
        _test.Eq(side.FacingArmorClassPenalty, 0, "侧击AC减罚1应被完全抵消。");
        _test.Eq(rear.FacingArmorClassPenalty, 1, "背击AC减罚2只应抵消1点。");
        _test.Eq(rear.AttackSide, BattleAttackSide.Rear, "抵消AC减罚不得抹掉真实Rear标签。");
        _test.Eq(defender.attribute_snapshot.GetValue(AttributeService.ARMOR_CLASS), 15, "狐裔不得改写全局AC。");

        CombatEffectDefinition rearBonus = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            power: 1,
            bonusCondition: "target_rear",
            bonusDamageDiceCount: 1,
            bonusDamageDiceSides: 4
        );
        _test.True(
            BattleDamageBonusConditionRules.IsMet(rearBonus, attacker, defender),
            "狐裔减罚后Rear仍应满足背击附伤条件。"
        );
    }

    private void TestWolfProductionWhirlwindVariantUsesPerStepDelivery()
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
            "warrior_whirlwind_slash"
        );
        CombatCastVariantDefinition variant = skill?.CombatProfile?.CastVariants
            ?.SingleOrDefault(candidate => candidate.VariantId == "whirlwind_charge");
        _test.True(variant != null, "生产旋风斩应提供whirlwind_charge variant。");

        BattleUnitState actor = Unit("wolf_whirlwind_actor", "player", new Vector2I(1, 3));
        BattleUnitState leavingAlly = Unit("wolf_whirlwind_leaving", "player", new Vector2I(1, 2));
        BattleUnitState approachingAlly = Unit("wolf_whirlwind_approaching", "player", new Vector2I(3, 4));
        BattleUnitState firstTarget = Unit("wolf_whirlwind_first", "enemy", new Vector2I(2, 2));
        BattleUnitState secondTarget = Unit("wolf_whirlwind_second", "enemy", new Vector2I(3, 2));
        ApplyMeleeWeapon(actor);
        ApplyInnateStatus(actor, BattleInnateTraitRules.NearbyAllyMeleeAttackStatusId, 2);
        actor.SetKnownActiveSkillIds(new[] { skill.SkillId });
        actor.SetKnownSkillLevelTyped(skill.SkillId, 9);
        actor.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 10);
        actor.attribute_snapshot.SetValue(AttributeService.STAMINA_MAX, 200);
        actor.attribute_snapshot.SetValue("aura_max", 200);
        actor.SetCurrentAp(10);
        actor.SetCurrentStamina(200);
        actor.SetCurrentAura(200);
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Stamina));
        actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));

        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "half_orc_wolf_whirlwind",
            new Vector2I(8, 7),
            new[] { actor, leavingAlly, approachingAlly },
            new[] { firstTarget, secondTarget }
        );
        fixture.Runtime.setup(
            null,
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
        fixture.State.active_unit_id = actor.unit_id;
        var recorder = new RecordingAttackCheckDamageResolver();
        recorder.SetSkillDefinitions(fixture.Runtime.GetSkillDefinitionIndexTyped());
        fixture.Runtime.ConfigureDamageResolverForTests(recorder);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_id = skill.SkillId,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skill.SkillId),
            skill_variant_id = variant.VariantId,
            target_coord = new Vector2I(4, 3),
        };
        command.AddTargetCoord(command.target_coord);

        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview?.allowed == true, "生产旋风斩variant应通过正式preview。");
        _test.Eq(preview?.hit_preview?.Stages.Count ?? -1, 2,
            "两段实际路径武器攻击应各生成一个命中预览阶段。");
        if (preview?.hit_preview?.Stages.Count == 2)
        {
            _test.Eq(
                preview.hit_preview.Stages[1].SuccessRatePercent,
                preview.hit_preview.Stages[0].SuccessRatePercent + 10,
                "第一段离开原队友后不得保留+2，第二段靠近新队友时应动态获得+2。"
            );
        }

        var aiContext = new BattleAiContext
        {
            state = fixture.State,
            unit_state = actor,
            grid_service = fixture.Runtime.GetGridService(),
        };
        aiContext.SetSkillDefinitions(
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        using var scoreService = new BattleAiScoreService();
        BattleAiScoreInput score = scoreService.BuildSkillScoreInput(
            aiContext,
            skill,
            command,
            preview,
            variant.EffectDefinitions,
            new Dictionary<string, object>(StringComparer.Ordinal)
        );
        int expectedAverage = preview?.hit_preview?.Stages.Count == 2
            ? Mathf.RoundToInt(preview.hit_preview.Stages.Average(stage => stage.SuccessRatePercent))
            : -1;
        _test.Eq(score?.estimated_hit_rate_percent ?? -1, expectedAverage,
            "AI应消费逐段位置计算后的正式旋风斩命中预览。");
        BattleTestFixture.DisposeBattleAiScoreInput(score);

        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(recorder.SuccessRates.Count, 2, "生产旋风斩执行应进行两次武器攻击检定。");
        if (recorder.SuccessRates.Count == 2 && preview?.hit_preview?.Stages.Count == 2)
        {
            _test.Eq(recorder.SuccessRates[0], preview.hit_preview.Stages[0].SuccessRatePercent,
                "第一段执行检定应与离开队友后的preview一致。");
            _test.Eq(recorder.SuccessRates[1], preview.hit_preview.Stages[1].SuccessRatePercent,
                "第二段执行检定应与靠近队友后的preview一致。");
        }
        BattleTestFixture.DisposeBattlePreview(preview);
        BattleTestFixture.DisposeBattleCommand(command);
    }

    private sealed class RecordingAttackCheckDamageResolver : FixedHitOneDamageResolver
    {
        internal List<int> SuccessRates { get; } = new();

        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            SuccessRates.Add(attackCheck.SuccessRatePercent);
            return base.ResolveAttackEffects(
                sourceUnit,
                targetUnit,
                effectDefinitions,
                attackCheck,
                attackContext
            );
        }
    }

    private static AttackPreviewData BuildWolfPreview(
        BattleAttackCheckPolicyService policy,
        BattleState state,
        BattleUnitState actor,
        BattleUnitState target,
        SkillDefinition skill
    ) => policy.BuildAttackPreview(
        policy.BuildSkillDefinitionAttackContext(
            state,
            actor,
            target,
            skill,
            "skill_attack_preview",
            "half_orc_wolf_regression",
            false
        )
    );

    private static BattleUnitState Unit(
        StringName id,
        StringName faction,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 40);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 40);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 12);
        unit.attribute_snapshot.SetValue(AttributeService.BASE_ATTACK_BONUS, 5);
        unit.attribute_snapshot.SetValue(AttributeService.ATTACK_BONUS, 0);
        return unit;
    }

    private static void ApplyInnateStatus(
        BattleUnitState unit,
        StringName statusId,
        int power
    ) => unit.SetStatusEffect(
        new BattleStatusEffectState
        {
            status_id = statusId,
            source_unit_id = unit.unit_id,
            source_layer_id = "trait_passive_status",
            power = power,
            stacks = 1,
            duration = -1,
            undispellable = true,
        }
    );

    private static CombatEffectDefinition ForcedMove(int distance) =>
        TestSkillDefinitionProjection.BuildEffect(
            "forced_move",
            effectTargetTeamFilter: "enemy",
            forcedMoveMode: "knockback",
            forcedMoveDistance: distance,
            forcedMoveMaxTargetBodySize: 4
        );

    private static void ApplyMeleeWeapon(BattleUnitState unit) =>
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "wolf_melee_fixture",
                weapon_profile_type_id = "long_sword",
                weapon_family = "sword",
                weapon_current_grip = "one_handed",
                weapon_range_type = "melee",
                weapon_attack_range = 1,
                weapon_one_handed_dice = new WeaponDice
                {
                    dice_count = 1,
                    dice_sides = 6,
                },
                weapon_two_handed_dice = new WeaponDice(),
                weapon_physical_damage_tag = "physical_slash",
            }
        );
}
