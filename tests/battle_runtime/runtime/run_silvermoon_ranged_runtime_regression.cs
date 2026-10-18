using System;
using Godot;

public partial class run_silvermoon_ranged_runtime_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestPersistentDamageAndFocusUsage();
            TestSpellOptionSurvivesUnrelatedEquipmentDamageProjection();
            TestRangedWeaponBonusCombinesWithSilvermoon();
            TestOrdinaryBowPreservesDragonScaleDamageBonus();
            TestFixedPowerRangedDelivery();
            TestMultiSegmentFirstHitOnce();
            TestCanonicalPreviewUsesSingleTargetWorkingSet();
            TestMarkConsumesOnNextCommand();
            TestMarkClearsOnSourceLoss();
            TestScatterHitsOnlySelectedNearbyTargets();
            TestForgedScatterTargetRejectedByPreviewAndCommit();
            TestUnknownScatterTargetRejectedByPreviewAndCommit();
            TestDeadAnchorDoesNotConsumeVolley();
            TestPendingVolleyReservationSurvivesCompletion();
            TestPendingInterruptionReleasesVolleyReservation();
            TestMissDoesNotTriggerOrConsumeVolley();
            TestRadiantImmunityStillCommitsHitAndVolley();
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        RequestTestExit(_test.Finish("Silvermoon ranged runtime regression"));
    }

    private void TestSpellOptionSurvivesUnrelatedEquipmentDamageProjection()
    {
        using var fixture = new FlameMageSpellCommandFixture(targetHp: 2000);
        // This production necklace has a conditional damage-dice reaction. It must
        // not cause the final projection to forget the independently selected spell option.
        fixture.Actor.GetEquipmentView().SetEquippedEntry(
            "necklace", "acc_silvermoon_ranger_necklace", new StringName[] { "necklace" },
            EquipmentInstanceState.CreateInstance(
                "acc_silvermoon_ranger_necklace", "preview_mixed_necklace"));
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Actor);
        fixture.Actor.AddKnownActiveSkill(FlameMageSpellCommandFixture.UnitId);
        fixture.Actor.SetKnownSkillLevelTyped(FlameMageSpellCommandFixture.UnitId, 1);
        fixture.Actor.attribute_snapshot.SetValue("hp_max", 100);
        fixture.Actor.attribute_snapshot.SetValue("mp_max", 100);
        fixture.Actor.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        fixture.Actor.SetCurrentHp(100);
        fixture.ResetActivation();
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Actor);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Actor, context);
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            BattleCommand ordinary = fixture.Command(FlameMageSpellCommandFixture.UnitId);
            BattleCommand boosted = fixture.Command(FlameMageSpellCommandFixture.UnitId, boosted: true);
            BattlePreview ordinaryPreview = fixture.Runtime.PreviewCommand(ordinary);
            BattlePreview boostedPreview = fixture.Runtime.PreviewCommand(boosted);
            _test.True(ordinaryPreview.allowed && boostedPreview.allowed,
                "混搭吊坠的普通与强化法术均应通过正式预览。");
            _test.True(boostedPreview.DamagePreviewTyped?.MaxDamage
                    > ordinaryPreview.DamagePreviewTyped?.MaxDamage,
                "额外装备伤害投影必须保留冻结的同次法术强化。");
            _test.True(before.MatchesCurrentState(context),
                $"混搭法术预览不得改写live状态：{string.Join(" | ", before.CompareCurrentState(context))}");
            int hp = fixture.Target.GetCurrentHp();
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(boosted);
            _test.Eq(boostedPreview.DamagePreviewTyped?.MaxDamage ?? -1,
                hp - fixture.Target.GetCurrentHp(),
                "无减伤目标上的强化最大预览应与受控最大骰正式执行一致。");
        }
        finally
        {
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestRangedWeaponBonusCombinesWithSilvermoon()
    {
        using var fixture = new SilvermoonSetTestFixture(
            weaponId: "weapon_unique_bow_phoenix_330");
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("phoenix_silvermoon");
        fixture.Setup(false, target);
        AssertRangedDamagePreviewMatchesExecution(fixture, target,
            "凤凰弓的on-hit火焰骰与银月主倍率、首击附伤必须组合一次");
    }

    private void TestOrdinaryBowPreservesDragonScaleDamageBonus()
    {
        using var fixture = new SilvermoonSetTestFixture(pieces: 0);
        foreach (string slot in new[] { "head", "body", "hands", "feet" })
        {
            StringName itemId = $"armor_dragon_scale_{slot}";
            fixture.Source.GetEquipmentView().SetEquippedEntry(
                slot, itemId, new StringName[] { slot },
                EquipmentInstanceState.CreateInstance(itemId, $"ranged_dragon_{slot}"));
        }
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Learn("basic_attack");
        fixture.Source.attribute_snapshot.SetValue("attack_bonus", 8);
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("dragon_bow_target");
        target.ReplaceCreatureTypeTagsTyped(new StringName[] { "dragon" });
        fixture.Setup(false, target);
        AssertRangedDamagePreviewMatchesExecution(fixture, target,
            "无银月来源的普通弓也必须保留屠龙者之誓的1D4");
    }

    private void AssertRangedDamagePreviewMatchesExecution(
        SilvermoonSetTestFixture fixture, BattleUnitState target, string contract)
    {
        BattleAiContext context = fixture.Runtime._prepare_ai_context_for_decision(fixture.Source);
        fixture.Runtime._bind_ai_helper_services_for_decision(fixture.Source, context);
        try
        {
            var before = BattleAiMutationSnapshot.Capture(context);
            BattleCommand command = fixture.Command("basic_attack", target);
            BattlePreview preview = fixture.Runtime.PreviewCommand(command);
            _test.True(preview.allowed, $"{contract}：正式预览应允许。");
            int nativeMaximum = BattleDamagePreviewRangeService.BuildSkillDamagePreview(
                fixture.Source, fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions).MaxDamage;
            _test.True(preview.DamagePreviewTyped?.MaxDamage > nativeMaximum,
                $"{contract}：一般装备附伤不得丢失。");
            _test.True(before.MatchesCurrentState(context),
                $"{contract}：预览不得改写live状态：{string.Join(" | ", before.CompareCurrentState(context))}");
            int hp = target.GetCurrentHp();
            using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
            _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, hp - target.GetCurrentHp(),
                $"{contract}：无减伤目标上最大预览应与正式最大骰一致，无遗漏或重复。");
        }
        finally
        {
            context.ClearRuntimeBindings();
            fixture.Runtime._runtime_services.ClearRuntimeBindings();
        }
    }

    private void TestFixedPowerRangedDelivery()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("fixed_power");
        fixture.Setup(false, target);
        fixture.Learn("archer_far_horizon");
        BattleCommand command = fixture.Command("archer_far_horizon", target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        int hp = target.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(hp - target.GetCurrentHp(), 39,
            $"显式RangedWeapon固定15点箭技应获得150%主段与2D8，但不伪造武器骰。 preview=[{string.Join(" | ", preview.LogLinesTyped)}] batch=[{string.Join(" | ", batch.LogLinesTyped)}]");
    }

    private void TestMultiSegmentFirstHitOnce()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("double_nock");
        fixture.Setup(false, target);
        fixture.Learn("archer_double_nock");
        BattleCommand command = fixture.Command("archer_double_nock", target);
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        int hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(command);
        _test.Eq(hp - target.GetCurrentHp(), 52,
            "双弦两段原生武器伤害均获150%，同目标2D8只触发一次。 ");
        _test.Eq(
            preview.EquipmentRangedDamagePreviewTyped?.Targets[0]
                .IncrementalMaximumHpDamage ?? -1,
            28,
            "双弦preview应计两段50%主伤增量，但同目标2D8只计一次。"
        );
    }

    private void TestCanonicalPreviewUsesSingleTargetWorkingSet()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("preview_shield");
        target.ReplaceShieldStateTyped(
            20, 20, 100, "silvermoon_preview_shield", target.unit_id, "test");
        fixture.Setup(false, target);
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        BattleCommand command = fixture.Command("basic_attack", target);
        command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        BattleEquipmentRangedTargetDamagePreview targetPreview =
            preview.EquipmentRangedDamagePreviewTyped?.Targets[0];
        _test.Eq(targetPreview?.IncrementalExpectedHpDamage ?? -1, 24,
            "preview应在同一目标working set连续消耗20护盾后计算平均HP净增量。 ");
        _test.Eq(targetPreview?.IncrementalMaximumHpDamage ?? -1, 56,
            "preview最大值不得让主段、2D8与齐射分别重复享受同一护盾。 ");
        _test.Eq(target.GetCurrentHp(), 2000,
            "canonical preview不得修改live目标生命。 ");
        _test.Eq(target.GetShieldStateTyped().CurrentHp, 20,
            "canonical preview不得消耗live目标护盾。 ");
    }

    private void TestPersistentDamageAndFocusUsage()
    {
        using var baseline = new SilvermoonSetTestFixture(pieces: 0);
        BattleUnitState baselineTarget = SilvermoonSetTestFixture.Enemy("baseline");
        baseline.Setup(false, baselineTarget);
        BattleCommand baselineCommand = baseline.Command("basic_attack", baselineTarget);
        int baselineHp = baselineTarget.GetCurrentHp();
        BattlePreview baselinePreview = baseline.Runtime.PreviewCommand(baselineCommand);
        BattleEventBatch baselineBatch = baseline.Runtime.IssueCommand(baselineCommand);
        _test.Eq(baselineHp - baselineTarget.GetCurrentHp(), 8,
            $"受控长弓普通攻击应先确认真实原生命中与1D8主段。 preview=[{string.Join(" | ", baselinePreview.LogLinesTyped)}] batch=[{string.Join(" | ", baselineBatch.LogLinesTyped)}]");

        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("focus");
        fixture.Setup(false, target);
        int hp = target.GetCurrentHp();
        BattleCommand persistentCommand = fixture.Command("basic_attack", target);
        BattlePreview persistentPreview = fixture.Runtime.PreviewCommand(persistentCommand);
        BattleEventBatch persistentBatch = fixture.Runtime.IssueCommand(persistentCommand);
        _test.Eq(hp - target.GetCurrentHp(), 28,
            $"十件普通远程命令应为1D8主段×150%并追加独立2D8。 preview=[{string.Join(" | ", persistentPreview.LogLinesTyped)}] batch=[{string.Join(" | ", persistentBatch.LogLinesTyped)}]");

        fixture.State.timeline.current_tu = 60;
        fixture.ResetActivation("basic_attack");
        var focusOptions = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(focusOptions.Count, 1, "十件套应提供一个typed齐射选项。");
        if (focusOptions.Count == 0)
            return;
        BattleCommand focus = fixture.Command("basic_attack", target);
        focus.equipment_ranged_augment_modifier_id = focusOptions[0].ModifierId;
        focus.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        BattlePreview focusPreview = fixture.Runtime.PreviewCommand(focus);
        _test.True(focusPreview.allowed,
            "齐射命令应走正式预览。 ");
        _test.True(focusPreview.DamagePreviewTyped?.MaxDamage > 28,
            "齐射的canonical preview必须包含后置固定骰收益。 ");
        _test.Eq(
            focusPreview.EquipmentRangedDamagePreviewTyped?.Targets[0]
                .IncrementalMaximumHpDamage ?? -1,
            68,
            "无减伤集火preview应给出主段+50、2D8与6D8相对baseline的最大净增量。"
        );
        var afterPreview = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(afterPreview[0].RemainingUses, 3,
            "预览不得创建使用状态或预留战斗次数。 ");
        hp = target.GetCurrentHp();
        BattleEventBatch focusBatch = fixture.Runtime.IssueCommand(focus);
        _test.Eq(hp - target.GetCurrentHp(), 76,
            $"白天集火应在28点命令伤害后追加固定6D8。 preview=[{string.Join(" | ", focusPreview.LogLinesTyped)}] batch=[{string.Join(" | ", focusBatch.LogLinesTyped)}]");

        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        if (options.Count > 0)
            _test.Eq(options[0].RemainingUses, 2, "成功集火只扣一次共享战斗次数。");

        EquipmentInstanceState badge = fixture.Source.GetEquipmentView()
            .PopEquippedInstance("badge");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Source.GetEquipmentView().SetEquippedEntry(
            "badge",
            badge.item_id,
            new StringName[] { "badge" },
            badge
        );
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Learn("basic_attack");
        var afterReequip = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(afterReequip[0].RemainingUses, 2,
            "卸下再穿回套装来源不得刷新每战次数。 ");

        for (int use = 0; use < 2; use++)
        {
            fixture.State.timeline.current_tu += 60;
            fixture.ResetActivation("basic_attack");
            BattleCommand next = fixture.Command("basic_attack", target);
            next.equipment_ranged_augment_modifier_id = afterReequip[0].ModifierId;
            next.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
            fixture.Runtime.IssueCommand(next);
        }
        var exhausted = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(exhausted[0].RemainingUses, 0, "集火与散射共享每战三次额度。 ");
        fixture.ResetActivation("basic_attack");
        int exhaustedHp = target.GetCurrentHp();
        BattleCommand rejected = fixture.Command("basic_attack", target);
        rejected.equipment_ranged_augment_modifier_id = exhausted[0].ModifierId;
        rejected.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        fixture.Runtime.IssueCommand(rejected);
        _test.Eq(target.GetCurrentHp(), exhaustedHp,
            "额度耗尽的伪造齐射命令应在扣费和伤害前被拒绝。 ");
    }

    private void TestMarkConsumesOnNextCommand()
    {
        using var fixture = new SilvermoonSetTestFixture(pieces: 9);
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("marked");
        fixture.Setup(false, target);
        int hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
        _test.Eq(hp - target.GetCurrentHp(), 8,
            "九件首次命令只建立后置月标，不应同命令自耗。");

        fixture.ResetActivation("basic_attack");
        hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
        _test.Eq(hp - target.GetCurrentHp(), 15,
            "下个独立命令首次命中应消费1D6月标并包含吊坠+1。");

        fixture.ResetActivation("basic_attack");
        hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
        _test.Eq(hp - target.GetCurrentHp(), 8,
            "120TU冷却内不得立即重新建立或再次消费月标。");
    }

    private void TestMarkClearsOnSourceLoss()
    {
        using var fixture = new SilvermoonSetTestFixture(pieces: 9);
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("mark_source_loss");
        fixture.Setup(false, target);
        fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
        EquipmentInstanceState trinket = fixture.Source.GetEquipmentView()
            .PopEquippedInstance("special_trinket");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Source.GetEquipmentView().SetEquippedEntry(
            "special_trinket",
            trinket.item_id,
            new StringName[] { "special_trinket" },
            trinket
        );
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Learn("basic_attack");
        fixture.ResetActivation("basic_attack");
        int hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(fixture.Command("basic_attack", target));
        _test.Eq(hp - target.GetCurrentHp(), 8,
            "月标来源丢失后即使重新穿回，也不得恢复旧mark。 ");
    }

    private void TestScatterHitsOnlySelectedNearbyTargets()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy("anchor", coord: new Vector2I(4, 3));
        BattleUnitState selectedA = SilvermoonSetTestFixture.Enemy("selected_a", coord: new Vector2I(4, 4));
        BattleUnitState selectedB = SilvermoonSetTestFixture.Enemy("selected_b", coord: new Vector2I(5, 3));
        BattleUnitState unselected = SilvermoonSetTestFixture.Enemy("unselected", coord: new Vector2I(5, 4));
        fixture.Setup(false, anchor, selectedA, selectedB, unselected);
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        _test.Eq(options.Count, 1, "散射测试需要正式typed齐射选项。");
        if (options.Count == 0)
            return;
        BattleCommand scatter = fixture.Command("basic_attack", anchor);
        scatter.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        scatter.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Scatter;
        scatter.SetEquipmentRangedAugmentTargetUnitIds(new[]
        {
            selectedA.unit_id,
            selectedB.unit_id,
        });
        int anchorHp = anchor.GetCurrentHp();
        int aHp = selectedA.GetCurrentHp();
        int bHp = selectedB.GetCurrentHp();
        int unselectedHp = unselected.GetCurrentHp();
        fixture.Runtime.IssueCommand(scatter);
        _test.Eq(anchorHp - anchor.GetCurrentHp(), 52,
            "散射锚点应承受原命令28点与固定3D8。");
        _test.Eq(aHp - selectedA.GetCurrentHp(), 24,
            "第一个预选邻敌应承受3D8且不另掷命中。");
        _test.Eq(bHp - selectedB.GetCurrentHp(), 24,
            "第二个预选邻敌应承受3D8且不另掷命中。");
        _test.Eq(unselectedHp - unselected.GetCurrentHp(), 0,
            "未预选邻敌即使在半径内也不得自动补入。");
    }

    private void TestDeadAnchorDoesNotConsumeVolley()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy("dead_anchor", hp: 1);
        fixture.Setup(false, anchor);
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        BattleCommand focus = fixture.Command("basic_attack", anchor);
        focus.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        focus.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        BattlePreview preview = fixture.Runtime.PreviewCommand(focus);
        _test.Eq(
            preview.EquipmentRangedDamagePreviewTyped?.Targets[0]
                .IncrementalMaximumHpDamage ?? -1,
            0,
            "原命令已足以击倒锚点时，preview不得虚计后置集火HP收益。"
        );
        fixture.Runtime.IssueCommand(focus);
        var after = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        _test.Eq(after[0].RemainingUses, 3,
            "原命令击倒集火锚点时无合法后置目标，不得扣齐射次数。 ");
    }

    private void TestForgedScatterTargetRejectedByPreviewAndCommit()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "forged_anchor", coord: new Vector2I(4, 3));
        BattleUnitState distant = SilvermoonSetTestFixture.Enemy(
            "forged_distant", coord: new Vector2I(10, 8));
        fixture.Setup(false, anchor, distant);
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        BattleCommand forged = fixture.Command("basic_attack", anchor);
        forged.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        forged.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Scatter;
        forged.SetEquipmentRangedAugmentTargetUnitIds(new[] { distant.unit_id });
        _test.False(fixture.Runtime.PreviewCommand(forged).allowed,
            "超出散射半径的伪造次目标必须在canonical preview被拒绝。 ");
        int hp = anchor.GetCurrentHp();
        fixture.Runtime.IssueCommand(forged);
        _test.Eq(anchor.GetCurrentHp(), hp,
            "同一伪造命令在commit入口也必须在扣费与主攻击前拒绝。 ");
        var after = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        _test.Eq(after[0].RemainingUses, 3,
            "被拒绝的散射命令不得预留或消耗齐射次数。 ");
    }

    private void TestUnknownScatterTargetRejectedByPreviewAndCommit()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "unknown_anchor", coord: new Vector2I(4, 3));
        BattleUnitState concealed = SilvermoonSetTestFixture.Enemy(
            "unknown_scatter", coord: new Vector2I(5, 3));
        fixture.Setup(false, anchor, concealed);
        concealed.ConcealmentState.Invisible = new BattleConcealmentSource
        {
            SourceKey = "silvermoon_unknown_scatter",
            ExpiresAtTu = 600,
        };
        _test.False(
            BattleObservationRules.CanTarget(
                fixture.State,
                fixture.Runtime.GetGridService(),
                fixture.Source,
                concealed
            ),
            "隐匿夹具必须使散射次目标对射手不可定位。"
        );

        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        BattleCommand forged = fixture.Command("basic_attack", anchor);
        forged.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        forged.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Scatter;
        forged.SetEquipmentRangedAugmentTargetUnitIds(new[] { concealed.unit_id });
        BattlePreview preview = fixture.Runtime.PreviewCommand(forged);
        _test.False(
            preview.allowed,
            "未知隐匿单位不得作为散射次目标通过 canonical preview。"
        );
        BattleRuntimeModule.DisposeBattlePreview(preview);
        int anchorHp = anchor.GetCurrentHp();
        int concealedHp = concealed.GetCurrentHp();
        fixture.Runtime.IssueCommand(forged);
        _test.Eq(anchor.GetCurrentHp(), anchorHp,
            "带未知隐匿次目标的命令应在主攻击前拒绝。 ");
        _test.Eq(concealed.GetCurrentHp(), concealedHp,
            "正式 commit 不得命中未知隐匿次目标。 ");
        var after = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            anchor
        );
        _test.Eq(after[0].RemainingUses, 3,
            "拒绝未知隐匿次目标不得预留或消耗齐射次数。 ");
    }

    private void TestPendingVolleyReservationSurvivesCompletion()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("pending");
        fixture.Setup(false, target);
        fixture.Learn("archer_long_draw");
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["archer_long_draw"],
            fixture.Skills["archer_long_draw"].CombatProfile.EffectDefinitions,
            target
        );
        BattleCommand command = fixture.Command("archer_long_draw", target);
        command.windup_tier = 1;
        command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        fixture.Runtime.IssueCommand(command);
        _test.True(fixture.Source.HasPendingCast(), "满弦齐射应先进入真实pending cast。 ");
        var reserved = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["archer_long_draw"],
            fixture.Skills["archer_long_draw"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(reserved[0].RemainingUses, 2,
            "pending期间应保留一次齐射reservation。 ");
        fixture.Advance(20);
        _test.False(fixture.Source.HasPendingCast(), "受控属性下一挡满弦应在20TU后完成。 ");
        var completed = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["archer_long_draw"],
            fixture.Skills["archer_long_draw"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(completed[0].RemainingUses, 2,
            "pending完成应把reservation提交为一次使用，不得释放或重复扣。 ");
    }

    private void TestMissDoesNotTriggerOrConsumeVolley()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("miss");
        fixture.Setup(false, target);
        fixture.Runtime.ConfigureHitResolverForTests(new FixedMissResolver());
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        BattleCommand command = fixture.Command("basic_attack", target);
        command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        int hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(command);
        _test.Eq(target.GetCurrentHp(), hp, "天然1失手不得触发主伤、2D8或齐射。 ");
        var after = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(after[0].RemainingUses, 3, "锚点未命中不得扣齐射次数。 ");
    }

    private void TestRadiantImmunityStillCommitsHitAndVolley()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("radiant_immune");
        target.SetDamageResistanceTyped("radiant", "immune");
        fixture.Setup(false, target);
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        BattleCommand command = fixture.Command("basic_attack", target);
        command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.Eq(
            preview.EquipmentRangedDamagePreviewTyped?.Targets[0]
                .IncrementalMaximumHpDamage ?? -1,
            4,
            "光耀免疫preview只应保留武器主段50%的最大HP净增量。"
        );
        int hp = target.GetCurrentHp();
        fixture.Runtime.IssueCommand(command);
        _test.Eq(hp - target.GetCurrentHp(), 12,
            "光耀免疫只保留150%武器主伤，2D8与6D8均应为0。 ");
        var after = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["basic_attack"],
            fixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(after[0].RemainingUses, 2,
            "免疫不否定原攻击命中事实，合法后置齐射仍应消耗一次。 ");
    }

    private void TestPendingInterruptionReleasesVolleyReservation()
    {
        using var fixture = new SilvermoonSetTestFixture();
        BattleUnitState target = SilvermoonSetTestFixture.Enemy("pending_interrupt");
        fixture.Setup(false, target);
        fixture.Learn("archer_long_draw");
        var options = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["archer_long_draw"],
            fixture.Skills["archer_long_draw"].CombatProfile.EffectDefinitions,
            target
        );
        BattleCommand command = fixture.Command("archer_long_draw", target);
        command.windup_tier = 1;
        command.equipment_ranged_augment_modifier_id = options[0].ModifierId;
        command.equipment_ranged_augment_mode = BattleEquipmentRangedAugmentMode.Focus;
        fixture.Runtime.IssueCommand(command);
        EquipmentInstanceState weapon = fixture.Source.GetEquipmentView()
            .PopEquippedInstance("main_hand");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        fixture.Advance(5);
        _test.False(fixture.Source.HasPendingCast(),
            "蓄力期间实际武器来源变化应中断pending。 ");
        fixture.Source.GetEquipmentView().SetEquippedEntry(
            "main_hand",
            weapon.item_id,
            new StringName[] { "main_hand", "off_hand" },
            weapon
        );
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.Source);
        var after = fixture.Runtime.CollectEquipmentRangedAugmentOptions(
            fixture.Source,
            fixture.Skills["archer_long_draw"],
            fixture.Skills["archer_long_draw"].CombatProfile.EffectDefinitions,
            target
        );
        _test.Eq(after[0].RemainingUses, 3,
            "pending因武器变化中断后必须完整释放齐射reservation。 ");
    }
}

