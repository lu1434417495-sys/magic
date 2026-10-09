using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_forced_move_resistance_regression : LifecycleTestSceneTree
{
    private static readonly StringName VoltageHookId = "mage_voltage_hook";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestTraitProjectionUsesHighestAndClearsStaleStatus();
            TestOnlyPushPullModesReduceDistance();
            TestKnockbackRuntimeReducesBeforePathAndAffectsAllies();
            TestWindPreviewUsesEffectiveDistanceWithoutMutation();
            TestAirbornePullShrinksDestinationsAndAllowsZeroResult();
            TestAiDoesNotScoreZeroDistanceAsControl();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        RequestTestExit(_test.Finish("Forced move resistance regression"));
    }

    private void TestTraitProjectionUsesHighestAndClearsStaleStatus()
    {
        TraitDefinition weak = BuildTrait("forced_move_resistance_weak", 1);
        TraitDefinition strong = BuildTrait("forced_move_resistance_strong", 3);
        var definitions = new Dictionary<StringName, TraitDefinition>
        {
            [weak.TraitId] = weak,
            [strong.TraitId] = strong,
        };
        var unit = BattleTestFixture.BuildUnit("projection_target", "player", Vector2I.Zero);
        try
        {
            unit.ReplaceEffectiveTraitsTyped(
                TraitTestData.EffectiveTraits(
                    EffectiveTrait(weak.TraitId),
                    EffectiveTrait(strong.TraitId)
                )
            );
            BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(
                unit,
                definitions
            );

            BattleStatusEffectState status = unit.GetStatusEffect(
                BattleForcedMoveResistanceRules.TraitDerivedStatusId
            );
            _test.True(status != null, "有效 trait 应投影明确的推拉抵抗派生状态。");
            _test.Eq(status?.power ?? 0, 3, "多个推拉抵抗来源应取最高值而非累加。");
            _test.True(status?.undispellable == true, "trait 派生推拉抵抗必须不可驱散。");
            _test.Eq(BattleStatusSemanticTable.GetDisplayLabel(status), "推拉抵抗：距离减少 3 格",
                "派生抵抗应显示实际最高值，不能向玩家展示内部状态ID。");

            unit.ReplaceEffectiveTraitsTyped(Array.Empty<BattleEffectiveTraitInstanceState>());
            BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(
                unit,
                definitions
            );
            _test.True(
                unit.GetStatusEffect(BattleForcedMoveResistanceRules.TraitDerivedStatusId) == null,
                "有效 trait 被移除或抑制后不得遗留旧推拉抵抗。"
            );

            unit.ReplaceEffectiveTraitsTyped(
                TraitTestData.EffectiveTraits(EffectiveTrait(strong.TraitId))
            );
            BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(
                unit,
                definitions
            );
            BattleTraitPassiveProjectionService.ProjectEffectiveTraitPassives(
                unit,
                new Dictionary<StringName, TraitDefinition>()
            );
            _test.True(
                unit.GetStatusEffect(BattleForcedMoveResistanceRules.TraitDerivedStatusId) == null,
                "定义索引为空的刷新也必须清理旧 trait 派生抵抗。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(unit);
        }
    }

    private void TestOnlyPushPullModesReduceDistance()
    {
        var target = BattleTestFixture.BuildUnit("mode_target", "player", Vector2I.Zero);
        try
        {
            ApplyResistance(target, 1);
            foreach (
                BattleForcedMoveMode mode in new[]
                {
                    BattleForcedMoveMode.Knockback,
                    BattleForcedMoveMode.WindPush,
                    BattleForcedMoveMode.AirbornePull,
                }
            )
            {
                _test.Eq(
                    BattleForcedMoveResistanceRules.ResolveDistance(target, mode, 1),
                    0,
                    $"{mode} 的1格请求应被R1完全抵消。"
                );
                _test.Eq(
                    BattleForcedMoveResistanceRules.ResolveDistance(target, mode, 2),
                    1,
                    $"{mode} 的2格请求应缩短为1格。"
                );
                _test.Eq(
                    BattleForcedMoveResistanceRules.ResolveDistance(target, mode, 4),
                    3,
                    $"{mode} 的4格请求应缩短为3格。"
                );
            }

            foreach (
                BattleForcedMoveMode unaffected in new[]
                {
                    BattleForcedMoveMode.Blink,
                    BattleForcedMoveMode.Evasive,
                    BattleForcedMoveMode.Retreat,
                    BattleForcedMoveMode.Reposition,
                    BattleForcedMoveMode.GrappleAscent,
                }
            )
            {
                _test.Eq(
                    BattleForcedMoveResistanceRules.ResolveDistance(target, unaffected, 2),
                    2,
                    $"{unaffected} 不属于推拉抵抗范围。"
                );
            }
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(target);
        }
    }

    private void TestKnockbackRuntimeReducesBeforePathAndAffectsAllies()
    {
        CombatEffectDefinition distanceThree = ForcedMoveEffect(
            BattleForcedMoveMode.Knockback,
            3
        );
        BattleUnitState source = BattleTestFixture.BuildUnit(
            "knockback_source",
            "player",
            new Vector2I(0, 1)
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "knockback_target",
            "player",
            new Vector2I(2, 1)
        );
        BattleUnitState blocker = BattleTestFixture.BuildUnit(
            "knockback_blocker",
            "enemy",
            new Vector2I(4, 1)
        );
        ApplyResistance(target, 1);
        using (BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "forced_move_knockback",
            new Vector2I(7, 3),
            new[] { source, target },
            new[] { blocker }
        ))
        using (var batch = new BattleEventBatch())
        {
            int moved = fixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
                source,
                target,
                distanceThree,
                batch,
                BattleForcedMoveContext.Empty
            );
            _test.Eq(moved, 1, "应先把3格请求减为2格，再因第二格被占用而实际移动1格。");
            _test.Eq(target.GetAnchorCoord(), new Vector2I(3, 1), "友方来源同样应受目标推拉抵抗影响。");
        }

        BattleUnitState zeroSource = BattleTestFixture.BuildUnit(
            "zero_source",
            "player",
            new Vector2I(0, 1)
        );
        BattleUnitState zeroTarget = BattleTestFixture.BuildUnit(
            "zero_target",
            "enemy",
            new Vector2I(2, 1)
        );
        ApplyResistance(zeroTarget, 1);
        using BattleTestFixture zeroFixture = BattleTestFixture.CreateFlatBattle(
            "forced_move_zero",
            new Vector2I(6, 3),
            new[] { zeroSource },
            new[] { zeroTarget }
        );
        using var zeroBatch = new BattleEventBatch();
        int first = zeroFixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
            zeroSource,
            zeroTarget,
            ForcedMoveEffect(BattleForcedMoveMode.Knockback, 1),
            zeroBatch,
            BattleForcedMoveContext.Empty
        );
        int second = zeroFixture.Runtime._special_skill_resolver.ApplyForcedMoveEffect(
            zeroSource,
            zeroTarget,
            ForcedMoveEffect(BattleForcedMoveMode.Knockback, 1),
            zeroBatch,
            BattleForcedMoveContext.Empty
        );
        _test.Eq(first + second, 0, "两个独立1格效果段应各自被R1抵消。");
        _test.Eq(zeroTarget.GetAnchorCoord(), new Vector2I(2, 1), "零格结果不得移动目标。");
        _test.False(
            zeroBatch.ChangedUnitIdsTyped.Contains(zeroTarget.unit_id),
            "零格结果不得生成目标移动变更。"
        );
        _test.Eq(
            zeroBatch.Presentations<BattleMovementPresentation>().Count,
            0,
            "零格结果不得生成移动表现。"
        );
    }

    private void TestWindPreviewUsesEffectiveDistanceWithoutMutation()
    {
        BattleUnitState source = BattleTestFixture.BuildUnit(
            "wind_source",
            "player",
            new Vector2I(0, 1)
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "wind_target",
            "enemy",
            new Vector2I(2, 1)
        );
        ApplyResistance(target, 1);
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "forced_move_wind",
            new Vector2I(7, 3),
            new[] { source },
            new[] { target }
        );
        Vector2I original = target.GetAnchorCoord();
        BattleForcedMovePreviewData reduced = BattleWindPushRules.BuildPreview(
            fixture.State,
            fixture.Runtime.GetGridService(),
            source,
            ForcedMoveEffect(BattleForcedMoveMode.WindPush, 2),
            new[] { target.unit_id },
            Vector2I.Right,
            "wind_preview_fixture"
        );
        BattleForcedMoveTargetPreviewData reducedTarget = reduced?.Targets.Single();
        _test.Eq(reducedTarget?.MaximumDistance ?? -1, 1, "强风预览应显示抵抗后的1格上限。");
        _test.Eq(reducedTarget?.Distance ?? -1, 1, "强风预览应沿合法路径实际推演1格。");
        _test.Eq(reducedTarget?.DestinationCoord ?? Vector2I.Zero, original + Vector2I.Right, "强风预览落点应使用抵抗后距离。");
        _test.Eq(target.GetAnchorCoord(), original, "强风预览不得突变正式目标。");

        BattleForcedMovePreviewData zero = BattleWindPushRules.BuildPreview(
            fixture.State,
            fixture.Runtime.GetGridService(),
            source,
            ForcedMoveEffect(BattleForcedMoveMode.WindPush, 1),
            new[] { target.unit_id },
            Vector2I.Right,
            "wind_preview_fixture"
        );
        BattleForcedMoveTargetPreviewData zeroTarget = zero?.Targets.Single();
        _test.Eq(zeroTarget?.MaximumDistance ?? -1, 0, "1格强风应被R1降为0格。");
        _test.Eq(zeroTarget?.DestinationCoord ?? Vector2I.Zero, original, "0格预览目的地应保留原格。");
        _test.False(zeroTarget?.CanMoveOnFailedSave ?? true, "0格预览不得声称豁免失败后可移动。");
        _test.Eq(target.GetAnchorCoord(), original, "0格强风预览仍不得突变正式状态。");
    }

    private void TestAirbornePullShrinksDestinationsAndAllowsZeroResult()
    {
        SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(
            VoltageHookId,
            "forced_move_resistance_regression"
        );
        BattleUnitState caster = BuildVoltageCaster("pull_caster", new Vector2I(0, 2), 1);
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "pull_target",
            "enemy",
            new Vector2I(3, 2),
            currentAp: 2,
            currentHp: 100
        );
        target.SetBodySizeProjection(1);
        target.SetStatusEffect(
            new BattleStatusEffectState { status_id = "shocked", stacks = 1, duration = 80 }
        );
        ApplyResistance(target, 1);
        using BattleTestFixture fixture = CreateSkillFixture(
            "forced_move_pull",
            skill,
            caster,
            target
        );
        AddContactField(
            fixture,
            target.GetAnchorCoord(),
            caster,
            "zero_pull_contact",
            "zero_pull_contact_status"
        );

        CombatEffectDefinition pull = skill.CombatProfile.EffectDefinitions.First(effect =>
            effect.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull
                && effect.IsUnlockedAtSkillLevel(1)
        );
        _test.Eq(pull.ForcedMoveDistance, 1, "测试前提需要L1空中牵引原距离为1。");
        BattleAirbornePullPlan originalCell = BattleAirbornePullRules.BuildPlan(
            fixture.State,
            fixture.Runtime.GetGridService(),
            caster,
            target,
            pull,
            target.GetAnchorCoord()
        );
        _test.True(originalCell.Allowed, "抵抗降至0格时目标原格应是唯一合法结果。");
        _test.Eq(originalCell.Distance, 0, "原格抵抗计划不得虚构位移距离。");
        _test.Eq(
            BattleAirbornePullRules.CollectLegalDestinations(
                fixture.State,
                fixture.Runtime.GetGridService(),
                caster,
                target,
                pull
            ).Single(),
            target.GetAnchorCoord(),
            "AI候选枚举在0格时应只返回目标原格。"
        );
        _test.False(
            BattleAirbornePullRules.BuildPlan(
                fixture.State,
                fixture.Runtime.GetGridService(),
                caster,
                target,
                pull,
                target.GetAnchorCoord() + Vector2I.Left
            ).Allowed,
            "抵抗降至0格后不得接受其他落点。"
        );

        BattleCommand command = BuildVoltageCommand(caster, target, target.GetAnchorCoord());
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, "0格原地抵抗仍应保留混合技能命令合法性。");
            BattleForcedMovePreviewData forcedMove = preview?.ForcedMovePreviewTyped;
            _test.Eq(forcedMove?.Distance ?? -1, 0, "canonical preview 应报告实际0格距离。");
            _test.Eq(forcedMove?.DestinationCoord ?? Vector2I.Zero, target.GetAnchorCoord(), "canonical preview 应把目标原格作为目的地。");
            _test.False(forcedMove?.AppliesLandingContact ?? true, "0格预览不得声明落地接触。");
            _test.True(
                preview?.LogLinesTyped.Any(line => line.Contains("推拉抵抗") && line.Contains("距离降为0")) == true,
                "0格预览应明确显示抵抗事实。"
            );

            Vector2I targetBefore = target.GetAnchorCoord();
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(target.GetAnchorCoord(), targetBefore, "正式0格牵引不得移动目标。");
            _test.True(target.HasStatusEffect("shocked"), "未实际移动时不得触发位移成功后的感电消耗。");
            _test.False(target.HasStatusEffect("staggered"), "未实际移动时不得触发位移成功后的踉跄。");
            _test.False(
                target.HasStatusEffect("zero_pull_contact_status"),
                "零格牵引不得结算起点或落点地形接触。"
            );
            _test.True(
                batch.ChangedUnitIdsTyped.Contains(target.unit_id),
                "单位技能通用结算仍会保守标记目标刷新；这不是移动事实。"
            );
            _test.Eq(
                batch.Presentations<BattleMovementPresentation>().Count,
                0,
                "正式0格牵引不得生成移动表现。"
            );
            _test.Eq(caster.GetCurrentAp(), 1, "合法0格命令仍应消耗1AP。");
            _test.Eq(caster.GetCurrentMp(), 145, "L1合法0格命令仍应消耗55MP。");
            _test.Eq(caster.GetCooldownTyped(VoltageHookId), 120, "L1合法0格命令仍应进入120TU冷却。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
            BattleTestFixture.DisposeBattleCommand(command);
        }

        BattleUnitState rangeCaster = BuildVoltageCaster("pull_range_caster", new Vector2I(0, 2), 5);
        BattleUnitState rangeTarget = BattleTestFixture.BuildUnit(
            "pull_range_target",
            "enemy",
            new Vector2I(4, 2)
        );
        rangeTarget.SetBodySizeProjection(1);
        rangeTarget.SetStatusEffect(
            new BattleStatusEffectState { status_id = "shocked", stacks = 1, duration = 80 }
        );
        ApplyResistance(rangeTarget, 1);
        using BattleTestFixture rangeFixture = CreateSkillFixture(
            "forced_move_pull_range",
            skill,
            rangeCaster,
            rangeTarget
        );
        CombatEffectDefinition rangePull = skill.CombatProfile.EffectDefinitions.First(effect =>
            effect.ForcedMoveModeKind == BattleForcedMoveMode.AirbornePull
                && effect.IsUnlockedAtSkillLevel(5)
        );
        _test.False(
            BattleAirbornePullRules.BuildPlan(
                rangeFixture.State,
                rangeFixture.Runtime.GetGridService(),
                rangeCaster,
                rangeTarget,
                rangePull,
                new Vector2I(2, 2)
            ).Allowed,
            "原最大2格被R1缩至1格后，距离2落点必须拒绝而不能截断。"
        );
        _test.True(
            BattleAirbornePullRules.BuildPlan(
                rangeFixture.State,
                rangeFixture.Runtime.GetGridService(),
                rangeCaster,
                rangeTarget,
                rangePull,
                new Vector2I(3, 2)
            ).Allowed,
            "抵抗后的1格范围内落点仍应合法。"
        );
    }

    private void TestAiDoesNotScoreZeroDistanceAsControl()
    {
        CombatEffectDefinition damage = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            effectTargetTeamFilter: "enemy",
            power: 10,
            damageTag: "fire"
        );
        CombatEffectDefinition knockback = ForcedMoveEffect(
            BattleForcedMoveMode.Knockback,
            1
        );
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            "ai_forced_move_resistance",
            "AI forced move resistance",
            TestSkillDefinitionProjection.BuildCombatProfile(
                "ai_forced_move_resistance",
                new[] { damage, knockback },
                targetMode: "unit",
                targetTeamFilter: "enemy",
                rangeValue: 4
            )
        );
        BattleUnitState actor = BattleTestFixture.BuildUnit(
            "ai_actor",
            "player",
            new Vector2I(0, 1)
        );
        BattleUnitState target = BattleTestFixture.BuildUnit(
            "ai_resistant_target",
            "enemy",
            new Vector2I(2, 1)
        );
        ApplyResistance(target, 1);
        using BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            "forced_move_ai",
            new Vector2I(6, 3),
            new[] { actor },
            new[] { target }
        );
        var preview = new BattlePreview { allowed = true };
        preview.SetTargetUnitIds(new[] { target.unit_id });
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = actor.unit_id,
            skill_id = skill.SkillId,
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
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        using var scoreService = new BattleAiScoreService();
        BattleAiScoreInput score = scoreService.BuildSkillScoreInput(
            context,
            skill,
            command,
            preview,
            new[] { damage, knockback },
            new Dictionary<string, object>(StringComparer.Ordinal)
        );
        _test.Eq(score?.estimated_control_count ?? -1, 0, "AI不得把实际0格的击退记为控制收益。");
        _test.True(
            (score?.estimated_damage ?? 0) > 0,
            "推拉被完全抵消时同技能的伤害收益仍应保留。"
        );
        BattleTestFixture.DisposeBattleAiScoreInput(score);
    }

    private static TraitDefinition BuildTrait(StringName traitId, int reduction) =>
        TraitDefinitionProjector.Project(
            new TraitImportModel(
                traitId.ToString(),
                traitId.ToString(),
                "Forced move resistance fixture.",
                Array.Empty<string>(),
                new[] { "identity" },
                "attribute_modifier",
                "passive",
                "unique_by_trait",
                "none",
                "none",
                "",
                0,
                0,
                Array.Empty<TraitAttributeModifierImportModel>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<TraitDamageResistanceEntryImportModel>(),
                Array.Empty<TraitSaveBonusEntryImportModel>(),
                Array.Empty<TraitSaveTagBonusEntryImportModel>(),
                Array.Empty<TraitPassiveStatusEffectImportModel>(),
                Array.Empty<TraitRollValueSchemaEntryImportModel>(),
                forcedMoveDistanceReduction: reduction
            )
        );

    private static BattleEffectiveTraitInstanceState EffectiveTrait(StringName traitId) =>
        TraitTestData.EffectiveTrait(
            traitId,
            traitId,
            "passive",
            "none",
            "none"
        );

    private static void ApplyResistance(BattleUnitState target, int reduction) =>
        target.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = BattleForcedMoveResistanceRules.TraitDerivedStatusId,
                source_unit_id = target.unit_id,
                source_layer_id = "trait_passive_status",
                power = reduction,
                stacks = 1,
                duration = -1,
                undispellable = true,
            }
        );

    private static CombatEffectDefinition ForcedMoveEffect(
        BattleForcedMoveMode mode,
        int distance
    ) =>
        TestSkillDefinitionProjection.BuildEffect(
            "forced_move",
            effectTargetTeamFilter: "enemy",
            forcedMoveMode: BattleTypedNames.ToStringName(mode),
            forcedMoveDistance: distance,
            forcedMoveMaxTargetBodySize: 4
        );

    private static BattleUnitState BuildVoltageCaster(
        StringName unitId,
        Vector2I coord,
        int level
    )
    {
        BattleUnitState caster = BattleTestFixture.BuildUnit(
            unitId,
            "player",
            coord,
            currentAp: 2,
            currentHp: 100
        );
        caster.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        caster.attribute_snapshot.SetValue(AttributeService.MP_MAX, 200);
        caster.attribute_snapshot.SetValue(AttributeService.ACTION_POINTS, 2);
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.SetCurrentMp(200);
        caster.AddKnownActiveSkill(VoltageHookId);
        caster.SetKnownSkillLevelTyped(VoltageHookId, level, preserveZero: true);
        caster.SetBodySizeProjection(1);
        return caster;
    }

    private static BattleTestFixture CreateSkillFixture(
        StringName battleId,
        SkillDefinition skill,
        BattleUnitState caster,
        BattleUnitState target
    )
    {
        BattleTestFixture fixture = BattleTestFixture.CreateFlatBattle(
            battleId,
            new Vector2I(8, 5),
            new[] { caster },
            new[] { target }
        );
        fixture.Runtime.setup(
            null,
            new Dictionary<StringName, SkillDefinition> { [skill.SkillId] = skill }
        );
        fixture.Runtime.SetupStateForTests(fixture.State);
        fixture.State.active_unit_id = caster.unit_id;
        return fixture;
    }

    private static BattleCommand BuildVoltageCommand(
        BattleUnitState caster,
        BattleUnitState target,
        Vector2I destination
    )
    {
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = caster.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(VoltageHookId),
            skill_id = VoltageHookId,
            target_unit_id = target.unit_id,
            target_coord = target.GetAnchorCoord(),
            forced_move_destination_coord = destination,
        };
        command.AddTargetUnitId(target.unit_id);
        return command;
    }

    private static void AddContactField(
        BattleTestFixture fixture,
        Vector2I coord,
        BattleUnitState source,
        StringName fieldId,
        StringName statusId
    )
    {
        BattleCellState cell = fixture.Runtime.GetGridService().GetCellState(
            fixture.State,
            coord
        );
        cell?.timed_terrain_effects.Add(
            new BattleTerrainEffectState
            {
                field_instance_id = fieldId,
                effect_id = fieldId,
                effect_type = "status",
                source_unit_id = source.unit_id,
                source_skill_id = "forced_move_resistance_fixture",
                target_team_filter = "enemy",
                contact_status_id = statusId,
                contact_status_duration_tu = 30,
                contact_stack_behavior = "add",
                contact_stack_limit = 1,
                remaining_tu = 100,
            }
        );
    }
}
