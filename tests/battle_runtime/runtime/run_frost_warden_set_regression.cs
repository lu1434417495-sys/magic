using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

// 霜冻守望者套装生产内容与关键运行时链路回归。
// 覆盖 3/5/7/10 门槛、互斥近战寒冷附伤、七件火焰转换、十件形态与吐息门禁，
// 以及冰心的真实致命拦截 -> 1 HP -> 60 TU 庇护 -> 2D8 完成治疗。
public partial class run_frost_warden_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "frost_warden_set";
    private static readonly StringName SetFiveBindingId = "binding.gear_set.frost_warden.5.frost_strike";
    private static readonly StringName SetSevenBindingId = "binding.gear_set.frost_warden.7.frozen_blood";
    private static readonly StringName SetTenBindingId = "binding.gear_set.frost_warden.10.frost_dragon";
    private static readonly StringName HandsBindingId = "binding.equipment.frost_warden.hands";
    private static readonly StringName HeartBindingId = "binding.equipment.frost_warden.heart";
    private static readonly StringName FormSkillId = "gear_set_frost_warden_dragon_form";
    private static readonly StringName BreathSkillId = "gear_set_frost_warden_dragon_breath";
    private static readonly StringName ShelterStatusId = "frost_warden_shelter";
    private static readonly StringName FormStatusId = "frost_warden_dragon_form";
    private static readonly StringName FrostReplacementGroupId = "frost_melee_die";

    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_frost_warden_head", "head"),
        ("armor_frost_warden_body", "body"),
        ("armor_frost_warden_hands", "hands"),
        ("armor_frost_warden_feet", "feet"),
        ("acc_frost_warden_cloak_3", "cloak"),
        ("acc_frost_warden_necklace_3", "necklace"),
        ("acc_frost_warden_ring_1_3", "ring_1"),
        ("acc_frost_warden_ring_2_3", "ring_2"),
        ("acc_frost_warden_trinket_3", "special_trinket"),
        ("acc_frost_warden_badge_3", "badge"),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestContentContracts();
            TestPieceCountThresholds();
            TestThreePieceColdSaveAndTerrainBoundary();
            TestDamageReplacementProgression();
            TestHandWeaponMaterialConditions();
            TestSevenPieceFireConversion();
            TestRingDailyConversionAndSetPriority();
            TestDragonFormAndBreathAvailability();
            TestDragonBreathStaleEntryRejectedAfterUnequip();
            TestIceHeartFatalShelterCompletion();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
        }
        RequestTestExit(_test.Finish("Frost Warden set regression"));
    }

    private void TestContentContracts()
    {
        using FrostFixture fixture = FrostFixture.Build();
        _test.True(fixture.GearSets.TryGetValue(SetId, out GearSetDefinition set), "内容快照应注册霜冻守望者套装。");
        if (set == null)
            return;
        _test.Eq(set.MemberItemIds.Count, 10, "霜冻守望者应有十件成员。");
        _test.Eq(set.Thresholds.Count, 4, "套装应声明 3/5/7/10 四个门槛。");
        int[] thresholds = { 3, 5, 7, 10 };
        for (int index = 0; index < thresholds.Length; index++)
            _test.Eq(set.Thresholds[index].RequiredPieceCount, thresholds[index], $"第 {index + 1} 个门槛件数不符。");

        AssertReplacementDefinition(fixture, HandsBindingId, 1, 4, 200);
        AssertReplacementDefinition(fixture, SetFiveBindingId, 1, 6, 300);
        AssertReplacementDefinition(fixture, SetTenBindingId, 2, 6, 400);

        EquipmentIncomingDamageConversionDefinition conversion = fixture.Bindings[SetSevenBindingId]
            .GetProfiles<EquipmentIncomingDamageConversionDefinition>().Single();
        _test.Eq(conversion.FromDamageTag, new StringName("fire"), "七件转换源类型应为 fire。");
        _test.Eq(conversion.ToDamageTag, new StringName("freeze"), "七件转换目标类型应为 freeze。");
        _test.Eq(conversion.ConvertedPercentBasisPoints, 5000, "七件应转换一半火焰伤害。");
        _test.Eq(conversion.ChanceBasisPoints, 10000, "七件转换应必定触发。");
        _test.False(
            fixture.Bindings["binding.equipment.frost_warden.body"].GetProfiles<EquipmentIncomingDamageConversionDefinition>().Single().MainDirectOnly,
            "胸甲概率转换应覆盖持续与地形火焰。"
        );
        _test.False(
            fixture.Bindings["binding.equipment.frost_warden.ring_1"].GetProfiles<EquipmentIncomingDamageConversionDefinition>().Single().MainDirectOnly,
            "戒指每日转换应覆盖持续与地形火焰。"
        );

        EquipmentAbilityBindingDefinition ten = fixture.Bindings[SetTenBindingId];
        EquipmentGrantedActionDefinition formGrant = ten.GrantedActions.Single(x => x.SkillId == FormSkillId);
        EquipmentGrantedActionDefinition breathGrant = ten.GrantedActions.Single(x => x.SkillId == BreathSkillId);
        _test.Eq(formGrant.UsagePeriodKind, EquipmentAbilityUsagePeriodKind.PerBattle, "霜龙披覆应每战计次。");
        _test.Eq(formGrant.MaxUsesPerPeriod, 1, "霜龙披覆应每战一次。");
        _test.True(breathGrant.AvailabilityConditions != null, "霜龙吐息应由形态状态门禁。");

        ApplyStatusActionPayloadDefinition formStatus = ten.Reactions
            .SelectMany(x => x.Actions)
            .Select(x => x.PayloadDefinition)
            .OfType<ApplyStatusActionPayloadDefinition>()
            .Single(x => x.StatusId == FormStatusId);
        _test.Eq(formStatus.DurationTu, 240, "霜龙披覆应持续 240 TU。");
        _test.Eq(formStatus.ArmorClassBonusPerStack, 2, "霜龙披覆应提供 AC +2。");

        SkillDefinition formSkill = fixture.Skills[FormSkillId];
        SkillDefinition breathSkill = fixture.Skills[BreathSkillId];
        _test.Eq(formSkill.CombatProfile.ApCost, 1, "霜龙披覆应消耗 1 AP。");
        _test.Eq(breathSkill.CombatProfile.ApCost, 1, "霜龙吐息应消耗 1 AP。");
        _test.Eq(breathSkill.CombatProfile.RangeValue, 4, "霜龙吐息射程应为 4。");
        _test.Eq(breathSkill.CombatProfile.AreaPattern, new StringName("cone"), "霜龙吐息应为锥形。");
        _test.Eq(breathSkill.CombatProfile.AreaValue, 4, "霜龙吐息锥形长度应为 4。");
        _test.Eq(breathSkill.CombatProfile.TargetTeamFilter, new StringName("enemy"), "吐息目标过滤必须排除友军。");
        CombatEffectDefinition damage = breathSkill.CombatProfile.EffectDefinitions.Single();
        _test.Eq(damage.DiceCount, 6, "吐息伤害应为 6D8。");
        _test.Eq(damage.DiceSides, 8, "吐息伤害应为 6D8。");
        _test.Eq(damage.SaveDc, 18, "吐息敏捷豁免 DC 应为 18。");
        _test.Eq(damage.SaveAbility, new StringName("agility"), "吐息应使用敏捷豁免。");
        _test.True(damage.SavePartialOnSuccess, "吐息豁免成功应减半。");
        CombatEffectDefinition slow = damage.SaveFailureStatusOutcomes.Single().StatusEffect;
        _test.Eq(slow.StatusId, new StringName("slow"), "吐息豁免失败应附加 slow。");
        _test.Eq(slow.DurationTu, 120, "吐息减速应持续 120 TU。");
        _test.Eq(slow.MoveCostDelta, 1, "吐息减速应使移动成本 +1。");

        EquipmentFatalInterceptDefinition heart = fixture.Bindings[HeartBindingId].FatalIntercepts.Single();
        _test.Eq(heart.UsagePeriodKind, EquipmentAbilityUsagePeriodKind.PerWorldDay, "冰心致命拦截应每日一次。");
        _test.Eq(heart.MaxAttemptsPerPeriod, 1, "冰心致命拦截应每日一次。");
        _test.False(heart.ConsumeOnAttempt, "冰心应仅在成功拦截后消耗次数。");
    }

    private void TestPieceCountThresholds()
    {
        using FrostFixture fixture = FrostFixture.Build();
        for (int count = 0; count <= Members.Length; count++)
        {
            EquipmentState equipment = BuildEquipment($"count_{count}", Enumerable.Range(0, count));
            GearSetEvaluationSnapshot snapshot = GearSetEvaluationService.Evaluate(equipment, fixture.Items, fixture.GearSets);
            if (count == 0)
            {
                _test.Eq(snapshot.ActiveSets.Count, 0, "0 件时不应出现激活套装。");
                continue;
            }
            GearSetActivationSummary summary = snapshot.ActiveSets.Single();
            _test.Eq(summary.EquippedPieceCount, count, $"{count} 件时计数不符。");
            int[] thresholds = { 3, 5, 7, 10 };
            for (int index = 0; index < thresholds.Length; index++)
                _test.Eq(summary.Thresholds[index].IsActive, count >= thresholds[index], $"{count} 件时 {thresholds[index]} 件门槛状态不符。");
        }
    }

    private void TestThreePieceColdSaveAndTerrainBoundary()
    {
        using FrostFixture fixture = FrostFixture.Build();
        // Use members without their own cold mitigation or snow-cost exemption so the
        // assertions isolate the three-piece threshold rather than a fixed item trait.
        BattleUnitState holder = fixture.BuildSetUnit("cold_guard_runtime", new[] { 5, 7, 9 });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemy("cold_guard_enemy", new Vector2I(5, 3));
        BattleState state = fixture.SetupBattle("frost_cold_guard_runtime", holder, enemy);
        Vector2I snowCoord = new(3, 4);
        fixture.Runtime.GetGridService().SetBaseTerrain(state, snowCoord, "snow");

        CombatEffectDefinition cold = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "freeze",
            power: 40
        );
        CombatEffectDefinition saveProbe = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "poison",
            saveDc: 30,
            saveAbility: "constitution",
            saveTag: "poison"
        );
        DamageResolutionContext context = DamageResolutionContext
            .Create(false, true, false, skillId: "test_frost_cold_guard")
            .WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);
        int saveBonusWithSet = BattleSaveResolver.ResolveSaveResult(
            enemy,
            holder,
            saveProbe,
            BattleSaveContext.WithSaveRollOverride(10)
        ).Bonus;
        fixture.Resolver.ResolveEffects(enemy, holder, new[] { cold }, context);
        _test.Eq(holder.GetCurrentHp(), 80,
            "三件套应在正式伤害结算中把40点寒冷伤害减半。 ");
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                holder,
                holder.GetAnchorCoord(),
                snowCoord
            ),
            1,
            "三件套应在正式移动费用查询中忽略 snow 加耗。"
        );

        holder.GetEquipmentView().PopEquippedInstance(Members[9].SlotId);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(holder);
        PrimeMelee(holder, hp: 100, maxHp: 100);
        int saveBonusWithoutSet = BattleSaveResolver.ResolveSaveResult(
            enemy,
            holder,
            saveProbe,
            BattleSaveContext.WithSaveRollOverride(10)
        ).Bonus;
        fixture.Resolver.ResolveEffects(enemy, holder, new[] { cold }, context);
        _test.Eq(holder.GetCurrentHp(), 60,
            "降到两件后正式寒冷伤害应恢复为40点。 ");
        _test.Eq(saveBonusWithSet - saveBonusWithoutSet, 2,
            "三件套体质豁免加值应只在门槛激活时进入正式 save resolver。 ");
        _test.Eq(
            fixture.Runtime._movement_service.GetMoveCostForUnitStep(
                holder,
                holder.GetAnchorCoord(),
                snowCoord
            ),
            2,
            "降到两件后 snow 地形应恢复基础加耗。"
        );
    }

    private void TestDamageReplacementProgression()
    {
        using FrostFixture fixture = FrostFixture.Build();
        AssertReplacementWinner(fixture, new[] { 0, 1, 2, 6 }, HandsBindingId, 1, 4, 200, false, "四件单件");
        AssertReplacementWinner(fixture, new[] { 0, 1, 2, 3, 6 }, SetFiveBindingId, 1, 6, 300, false, "五件套");
        AssertReplacementWinner(fixture, Enumerable.Range(0, 10).ToArray(), SetFiveBindingId, 1, 6, 300, false, "十件无形态");
        AssertReplacementWinner(fixture, Enumerable.Range(0, 10).ToArray(), SetTenBindingId, 2, 6, 400, true, "十件形态");
    }

    private void TestSevenPieceFireConversion()
    {
        using FrostFixture fixture = FrostFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("conversion", Enumerable.Range(0, 7));
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemy("conversion_enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("frost_conversion", holder, enemy);
        fixture.Resolver.ApplyTaggedDirectDamageToTargetTyped(
            holder,
            40,
            "fire",
            enemy,
            state,
            damageOriginKind: BattleDamageOriginKind.MainDirectEffect
        );
        _test.Eq(holder.GetCurrentHp(), 80, "七件寒冷免疫应把 40 点火焰的一半转为寒冷并免疫，最终承受 20。");
    }

    private void TestHandWeaponMaterialConditions()
    {
        using FrostFixture fixture = FrostFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("hand_conditions", new[] { 2 });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemy("hand_conditions_enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("frost_hand_conditions", holder, enemy);
        _test.True(HasReplacementSource(QueryDirectBonusDice(fixture, holder, enemy, state), HandsBindingId), "徒手近战应触发护手 1D4。");

        ApplyMeleeWeaponProjection(holder, "bronze_sword");
        _test.True(HasReplacementSource(QueryDirectBonusDice(fixture, holder, enemy, state), HandsBindingId), "metal 近战武器应触发护手 1D4。");

        ApplyMeleeWeaponProjection(holder, "oak_club");
        _test.False(HasReplacementSource(QueryDirectBonusDice(fixture, holder, enemy, state), HandsBindingId), "非 metal 武器且非徒手时不得触发护手附伤。");

        BattleUnitState ringHolder = fixture.BuildSetUnit("ring_condition", new[] { 6 });
        PrimeMelee(ringHolder, hp: 100, maxHp: 100);
        state = fixture.SetupBattle("frost_ring_condition", ringHolder, enemy);
        _test.True(
            HasReplacementSource(
                QueryDirectBonusDice(fixture, ringHolder, enemy, state),
                "binding.equipment.frost_warden.ring_1"
            ),
            "徒手且 cold_environment 时寒冰戒指应触发 1D4。"
        );
    }

    private void TestRingDailyConversionAndSetPriority()
    {
        using FrostFixture fixture = FrostFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("ring_daily", new[] { 4, 6 });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemy("ring_daily_enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("frost_ring_daily", holder, enemy);
        CombatEffectDefinition fire = TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "fire",
            power: 40
        );
        DamageResolutionContext context = DamageResolutionContext
            .Create(false, true, false, skillId: "test_frost_fire")
            .WithBattleState(state)
            .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect);

        BattleDamagePreviewResult preview = fixture.Resolver.PreviewDamageEffectTyped(
            enemy,
            holder,
            fire,
            context
        );
        _test.Eq(preview.HpDamage, 30, "戒指每日转换预览应显示 40 火焰变为 20 火焰+10寒冷。");
        fixture.Resolver.ResolveEffects(enemy, holder, new[] { fire }, context);
        _test.Eq(holder.GetCurrentHp(), 70, "预览不得消耗戒指正式每日次数，首次正式伤害应为30。");
        fixture.Resolver.ResolveEffects(enemy, holder, new[] { fire }, context);
        _test.Eq(holder.GetCurrentHp(), 30, "戒指同日第二次不得再次转换，伤害应为40。");

        var writebackPort = new CaptureWritebackPort();
        using var writeback = new GameRuntimeBattleWritebackService();
        writeback.Setup(writebackPort);
        GameRuntimeBattleWritebackService.BattleLocalWritebackResult writebackResult =
            writeback.CommitBattleLocalViewsToPartyStateTyped(state, fixture.PartyState);
        _test.True(writebackResult.Ok,
            $"寒冰戒指日次数应通过正式战斗写回：{writebackResult.ErrorCode}");
        EquipmentInstanceState writtenRing = writebackPort.CandidateParty
            ?.GetMemberState("hero")
            ?.equipment_state
            ?.GetEquippedInstance("ring_1");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                writtenRing,
                "frost_warden_daily_conversion",
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                WorldTimeSystem.StepToDay(27)
            ),
            1,
            "正式写回后的戒指实例应保留当天一次转换用量。"
        );

        BattleUnitState seven = fixture.BuildSetUnit("set_priority", Enumerable.Range(0, 7));
        PrimeMelee(seven, hp: 100, maxHp: 100);
        state = fixture.SetupBattle("frost_set_conversion_priority", seven, enemy);
        context = context.WithBattleState(state);
        fixture.Resolver.ResolveEffects(enemy, seven, new[] { fire }, context);
        _test.Eq(seven.GetCurrentHp(), 80, "七件转换应以更高优先级结算为20伤害。");

        foreach (int index in new[] { 0, 1, 2, 3, 5 })
            seven.GetEquipmentView().PopEquippedInstance(Members[index].SlotId);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(seven);
        PrimeMelee(seven, hp: 100, maxHp: 100);
        fixture.Resolver.ResolveEffects(enemy, seven, new[] { fire }, context);
        _test.Eq(seven.GetCurrentHp(), 70, "七件来源胜出时不得偷耗戒指次数；拆到戒指+斗篷后仍应首次转换为30伤害。");
    }

    private void TestDragonFormAndBreathAvailability()
    {
        using FrostFixture fixture = FrostFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("dragon", Enumerable.Range(0, 10));
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemy("dragon_enemy", new Vector2I(5, 3));
        BattleUnitState ally = BuildAlly("dragon_ally", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle(
            "frost_dragon",
            new[] { holder, ally },
            new[] { enemy }
        );
        ForceUnitActing(state, holder);

        BattleAvailableSkillEntry form = FindEquipmentSkill(fixture, holder, state, FormSkillId);
        BattleAvailableSkillEntry breathBefore = FindEquipmentSkill(fixture, holder, state, BreathSkillId);
        _test.True(form?.IsSelectable == true, "十件套应提供可用的每战一次霜龙披覆。");
        _test.True(breathBefore == null || !breathBefore.IsSelectable, "没有霜龙披覆时吐息不可用。");
        _test.True(breathBefore != null, "形态前吐息应保留为带禁用原因的装备技能入口。");
        if (breathBefore != null)
        {
            BattleCommand blockedBreath = BuildGroundSkillCommand(holder, breathBefore, enemy.GetAnchorCoord());
            BattlePreview blockedPreview = fixture.Runtime.PreviewCommand(blockedBreath);
            _test.False(blockedPreview?.allowed == true, "没有形态时吐息正式预览必须拒绝。");
            int blockedAp = holder.GetCurrentAp();
            int blockedHp = enemy.GetCurrentHp();
            BattleEventBatch blockedBatch = fixture.Runtime.IssueCommand(blockedBreath);
            _test.Eq(holder.GetCurrentAp(), blockedAp, $"形态前非法吐息不得扣 AP。logs={JoinLogs(blockedBatch)}");
            _test.Eq(enemy.GetCurrentHp(), blockedHp, "形态前非法吐息不得伤害敌人。");
            _test.False(enemy.HasStatusEffect("slow"), "形态前非法吐息不得施加 slow。");
        }
        if (form == null)
            return;

        BattleCommand formCommand = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
            holder,
            holder,
            form,
            FormSkillId
        );
        BattlePreview formPreview = fixture.Runtime.PreviewCommand(formCommand);
        _test.True(
            formPreview?.allowed == true,
            $"霜龙披覆预览应允许。logs={JoinLogs(formPreview)}"
        );
        BattleEventBatch batch = fixture.Runtime.IssueCommand(formCommand);
        _test.True(batch != null, $"施放霜龙披覆应返回正式事件批次。logs={JoinLogs(batch)}");
        BattleStatusEffectState status = holder.GetStatusEffect(FormStatusId);
        _test.True(status != null, "霜龙披覆应通过装备能力反应施加形态状态。");
        _test.Eq(status?.duration ?? -1, 240, "形态状态应持续 240 TU。");
        _test.Eq(status?.armor_class_bonus_per_stack ?? -1, 2, "形态状态应携带 AC +2。");
        _test.Eq(holder.GetCurrentAp(), 2, "霜龙披覆应消耗 1 AP。");
        BattleAvailableSkillEntry spentForm = FindEquipmentSkill(fixture, holder, state, FormSkillId);
        BattleAvailableSkillEntry breathAfter = FindEquipmentSkill(fixture, holder, state, BreathSkillId);
        _test.True(spentForm != null && !spentForm.IsSelectable, "霜龙披覆使用后本场应耗尽。");
        _test.True(breathAfter?.IsSelectable == true, "形态激活后霜龙吐息应可用。");
        if (breathAfter?.IsSelectable != true)
            return;

        ForceUnitActing(state, holder);
        BattleCommand breathCommand = new()
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = holder.unit_id,
            skill_entry_id = breathAfter.EntryRef.SkillEntryId,
            skill_id = BreathSkillId,
            target_coord = enemy.GetAnchorCoord(),
        };
        BattlePreview breathPreview = fixture.Runtime.PreviewCommand(breathCommand);
        _test.True(
            breathPreview?.allowed == true,
            $"霜龙吐息预览应允许。logs={JoinLogs(breathPreview)}"
        );
        int enemyHpBefore = enemy.GetCurrentHp();
        int allyHpBefore = ally.GetCurrentHp();
        BattleEventBatch breathBatch = fixture.Runtime.IssueCommand(breathCommand);
        _test.True(breathBatch != null, $"霜龙吐息应返回正式事件批次。logs={JoinLogs(breathBatch)}");
        _test.Eq(enemy.GetCurrentHp(), enemyHpBefore - 48, "吐息固定最大骰且豁免失败时敌人应承受 6D8=48 寒冷伤害。");
        _test.True(enemy.HasStatusEffect("slow"), "吐息敏捷豁免失败应施加 slow。");
        _test.Eq(enemy.GetStatusEffect("slow")?.duration ?? -1, 120, "吐息 slow 应持续 120 TU。");
        _test.Eq(ally.GetCurrentHp(), allyHpBefore, "同锥形区域内友军不得受到吐息伤害。");
        _test.False(ally.HasStatusEffect("slow"), "同锥形区域内友军不得受到吐息减速。");
        _test.Eq(holder.GetCurrentAp(), 1, "霜龙吐息应再消耗 1 AP。");
        BattleAvailableSkillEntry spentBreath = FindEquipmentSkill(fixture, holder, state, BreathSkillId);
        _test.True(spentBreath != null && !spentBreath.IsSelectable, "霜龙吐息使用后本场应耗尽。");
        int spentAp = holder.GetCurrentAp();
        int spentEnemyHp = enemy.GetCurrentHp();
        ForceUnitActing(state, holder);
        BattleEventBatch spentBatch = fixture.Runtime.IssueCommand(breathCommand);
        _test.Eq(holder.GetCurrentAp(), spentAp, $"吐息耗尽后重复提交不得扣 AP。logs={JoinLogs(spentBatch)}");
        _test.Eq(enemy.GetCurrentHp(), spentEnemyHp, "吐息耗尽后重复提交不得再次伤害敌人。");
    }

    private void TestDragonBreathStaleEntryRejectedAfterUnequip()
    {
        using FrostFixture fixture = FrostFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("dragon_unequip", Enumerable.Range(0, 10));
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemy("dragon_unequip_enemy", new Vector2I(5, 3));
        BattleState state = fixture.SetupBattle("frost_dragon_unequip", holder, enemy);
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry form = FindEquipmentSkill(fixture, holder, state, FormSkillId);
        if (form?.IsSelectable != true)
        {
            _test.Fail("卸件门禁前置：霜龙披覆必须可用。");
            return;
        }
        fixture.Runtime.IssueCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, holder, form, FormSkillId)
        );
        BattleAvailableSkillEntry breath = FindEquipmentSkill(fixture, holder, state, BreathSkillId);
        _test.True(breath?.IsSelectable == true, "卸件门禁前置：形态后吐息必须可用。");
        if (breath == null)
            return;
        BattleCommand staleCommand = BuildGroundSkillCommand(holder, breath, enemy.GetAnchorCoord());
        holder.GetEquipmentView().PopEquippedInstance("badge");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(holder);
        ForceUnitActing(state, holder);
        int apBefore = holder.GetCurrentAp();
        int hpBefore = enemy.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(staleCommand);
        _test.Eq(holder.GetCurrentAp(), apBefore, $"拆掉十件门槛后旧吐息入口不得扣 AP。logs={JoinLogs(batch)}");
        _test.Eq(enemy.GetCurrentHp(), hpBefore, "拆掉十件门槛后旧吐息入口不得伤害敌人。");
        _test.False(enemy.HasStatusEffect("slow"), "拆掉十件门槛后旧吐息入口不得施加 slow。");
    }

    private void TestIceHeartFatalShelterCompletion()
    {
        using FrostFixture fixture = FrostFixture.Build(new[] { 8, 8 });
        BattleUnitState holder = fixture.BuildSetUnit("heart", new[] { 8 });
        PrimeMelee(holder, hp: 1, maxHp: 40);
        BattleUnitState enemy = BuildEnemy("heart_enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("frost_heart", holder, enemy);
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ConfigureFatalRecoveryValuesForTests(new[] { 1 });

        fixture.Resolver.ApplyTaggedDirectDamageToTargetTyped(
            holder,
            100,
            "physical_blunt",
            enemy,
            state,
            damageOriginKind: BattleDamageOriginKind.MainDirectEffect
        );
        _test.Eq(holder.GetCurrentHp(), 1, "冰心成功拦截后应恢复至 1 HP。");
        BattleStatusEffectState shelter = holder.GetStatusEffect(ShelterStatusId);
        _test.True(shelter != null, "成功拦截应自动施加冰封庇护。");
        _test.Eq(shelter?.duration ?? -1, 60, "冰封庇护应持续 60 TU。");
        _test.True(shelter?.skip_turn == true, "冰封庇护应锁定行动。");
        _test.True(shelter?.lock_counterattack == true, "冰封庇护应锁定反应。");
        _test.Eq(shelter?.mitigation_tier ?? new StringName(""), new StringName("immune"), "冰封庇护应免疫标准伤害。");
        _test.Eq(shelter?.completion_heal_dice_count ?? -1, 2, "庇护完成治疗应为 2D8。");
        _test.Eq(shelter?.completion_heal_dice_sides ?? -1, 8, "庇护完成治疗应为 2D8。");

        fixture.Resolver.ApplyTaggedDirectDamageToTargetTyped(
            holder,
            20,
            "physical_blunt",
            enemy,
            state,
            damageOriginKind: BattleDamageOriginKind.MainDirectEffect
        );
        _test.Eq(holder.GetCurrentHp(), 1, "冰封庇护期间标准伤害应被 immune 完全阻止。");

        using var timelineBatch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteInReactionRoot(fixture.Runtime, timelineBatch,
            BattleEffectOrigin.Timeline("timeline_tick"),
            () => fixture.Runtime._timeline_driver.ApplyTimelineStep(timelineBatch, 60));
        _test.Eq(holder.GetCurrentHp(), 17, "庇护满 60 TU 应且仅应完成一次 2D8 最大值治疗。");
        _test.True(holder.GetStatusEffect(ShelterStatusId) == null, "完成治疗后庇护状态应原子消费。");
    }

    private void AssertReplacementWinner(
        FrostFixture fixture,
        IReadOnlyList<int> indexes,
        StringName expectedBindingId,
        int diceCount,
        int diceSides,
        int priority,
        bool formActive,
        string label
    )
    {
        BattleUnitState holder = fixture.BuildSetUnit("replacement_" + label, indexes);
        PrimeMelee(holder, hp: 100, maxHp: 100);
        if (formActive)
            holder.SetStatusEffect(new BattleStatusEffectState { status_id = FormStatusId, duration = 240, stacks = 1 });
        BattleUnitState enemy = BuildEnemy("replacement_enemy_" + label, new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("frost_replacement_" + label, holder, enemy);
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> results =
            QueryDirectBonusDice(fixture, holder, enemy, state);
        BattleEquipmentAbilityBonusDamageDiceResult[] group = results
            .Where(x => x?.ReplacementGroupId == FrostReplacementGroupId)
            .ToArray();
        _test.Eq(group.Length, 1, $"{label}时互斥附伤组只能保留一个赢家。");
        BattleEquipmentAbilityBonusDamageDiceResult winner = group.SingleOrDefault();
        _test.Eq(winner?.BindingId ?? new StringName(""), expectedBindingId, $"{label}附伤来源不符。");
        _test.Eq(winner?.DiceCount ?? -1, diceCount, $"{label}附伤骰数不符。");
        _test.Eq(winner?.DiceSides ?? -1, diceSides, $"{label}附伤骰面不符。");
        _test.Eq(winner?.ReplacementPriority ?? -1, priority, $"{label}附伤优先级不符。");
    }

    private void AssertReplacementDefinition(FrostFixture fixture, StringName bindingId, int count, int sides, int priority)
    {
        AddDamageDiceActionPayloadDefinition payload = fixture.Bindings[bindingId].Reactions
            .SelectMany(x => x.Actions)
            .Select(x => x.PayloadDefinition)
            .OfType<AddDamageDiceActionPayloadDefinition>()
            .Single(x => x.ReplacementGroupId == FrostReplacementGroupId);
        DiceExpressionTermDefinition term = payload.Dice.Terms.Single();
        _test.Eq(term.DiceCount, count, $"{bindingId}附伤骰数定义不符。");
        _test.Eq(term.DiceSides, sides, $"{bindingId}附伤骰面定义不符。");
        _test.Eq(payload.ReplacementPriority, priority, $"{bindingId}替代优先级不符。");
    }

    private static BattleAvailableSkillEntry FindEquipmentSkill(
        FrostFixture fixture,
        BattleUnitState holder,
        BattleState state,
        StringName skillId
    ) => new BattleSkillAvailabilityService(fixture.Skills, fixture.Bindings, fixture.Items)
        .BuildView(new BattleSkillAvailabilityQuery
        {
            User = holder,
            IncludeKnownSkills = false,
            IncludeEquipmentSkills = true,
            Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
            WorldStep = 27,
            BattleState = state,
        })
        .SkillEntries.FirstOrDefault(x => x?.EntryRef.SkillId == skillId);

    private static BattleCommand BuildGroundSkillCommand(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry,
        Vector2I targetCoord
    ) => new()
    {
        CommandKind = BattleCommandKind.Skill,
        unit_id = unit?.unit_id ?? new StringName(""),
        skill_entry_id = entry?.EntryRef.SkillEntryId ?? new StringName(""),
        skill_id = entry?.EntryRef.SkillId ?? new StringName(""),
        target_coord = targetCoord,
    };

    private static EquipmentState BuildEquipment(string label, IEnumerable<int> indexes)
    {
        var equipment = new EquipmentState();
        foreach (int index in indexes)
        {
            (StringName itemId, StringName slotId) = Members[index];
            equipment.SetEquippedEntry(
                slotId,
                itemId,
                new[] { slotId },
                EquipmentInstanceState.CreateInstance(itemId, $"eq_{label}_{itemId}")
            );
        }
        return equipment;
    }

    private static IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> QueryDirectBonusDice(
        FrostFixture fixture,
        BattleUnitState holder,
        BattleUnitState enemy,
        BattleState state
    ) => fixture.Runtime.GetEquipmentAbilityRuntimeService().CollectBonusDamageDiceForEffect(
        new BattleEquipmentAbilityDirectDamageContext
        {
            SourceUnit = holder,
            TargetUnit = enemy,
            BattleState = state,
            SkillId = "test_frost_melee",
            PrimaryDamageTag = "physical_slash",
            DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
            IsMainDirectEffect = true,
            IncludesWeaponDamage = true,
            HasAttackCheck = true,
            AttackSucceeded = true,
        }
    );

    private static bool HasReplacementSource(
        IEnumerable<BattleEquipmentAbilityBonusDamageDiceResult> results,
        StringName bindingId
    ) => results?.Any(x => x?.ReplacementGroupId == FrostReplacementGroupId && x.BindingId == bindingId) == true;

    private static void ApplyMeleeWeaponProjection(BattleUnitState unit, StringName itemId)
    {
        unit.ApplyWeaponProjectionTyped(new WeaponProjection
        {
            weapon_profile_kind = "equipped",
            weapon_item_id = itemId,
            weapon_profile_type_id = "test_melee",
            weapon_range_type = "melee",
            weapon_family = "test",
            weapon_current_grip = "one_handed",
            weapon_attack_range = 1,
            weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
            weapon_physical_damage_tag = "physical_slash",
        });
    }

    private static void PrimeMelee(BattleUnitState unit, int hp, int maxHp)
    {
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
        unit.SetCombatResources(hp, mp: 30, stamina: 30, aura: 0, ap: 3, movePoints: 4);
        unit.SetAnchorCoord(new Vector2I(3, 3));
        unit.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 1, dice_sides = 6 },
            1
        );
    }

    private static BattleUnitState BuildEnemy(StringName unitId, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, "enemy", coord, currentHp: 200);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static BattleUnitState BuildAlly(StringName unitId, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, "ally", coord, currentHp: 200);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static string JoinLogs(BattlePreview preview) =>
        string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>());

    private static string JoinLogs(BattleEventBatch batch) =>
        string.Join(" | ", batch?.LogLinesTyped ?? Array.Empty<string>());

    private static void ForceUnitActing(BattleState state, BattleUnitState unit)
    {
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = unit.unit_id;
    }

    private sealed class CaptureWritebackPort : IGameRuntimeBattleWritebackPort
    {
        internal PartyState CandidateParty { get; private set; }

        public void ApplyBattleLocalPartyState(PartyState candidateParty) =>
            CandidateParty = candidateParty;

        public void ReportBattleLocalWritebackInvariantFailure(
            string statusMessage,
            string contextJson
        ) { }
    }

    private sealed class FrostFixture : IDisposable
    {
        private readonly CharacterManagementModule _characterManagement;
        private readonly PartyState _partyState;
        private bool _disposed;

        private FrostFixture(
            CharacterManagementModule characterManagement,
            PartyState partyState,
            BattleRuntimeModule runtime,
            FixedRollDamageResolver resolver,
            ContentSnapshot snapshot
        )
        {
            _characterManagement = characterManagement;
            _partyState = partyState;
            Runtime = runtime;
            Resolver = resolver;
            Items = snapshot.Items;
            Skills = snapshot.Skills;
            GearSets = snapshot.GearSets;
            Bindings = snapshot.EquipmentAbilityBindings;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal FixedRollDamageResolver Resolver { get; }
        internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
        internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
        internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }
        internal PartyState PartyState => _partyState;

        internal static FrostFixture Build(IEnumerable<int> damageRolls = null)
        {
            CharacterManagementModule characterManagement = null;
            BattleRuntimeModule runtime = null;
            try
            {
                ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
                PartyState partyState = BuildPartyState();
                characterManagement = new CharacterManagementModule();
                characterManagement.setup(
                    partyState,
                    snapshot.Skills,
                    snapshot.Professions,
                    snapshot.Achievements,
                    snapshot.Items,
                    snapshot.Quests,
                    snapshot.Traits,
                    null,
                    new ProgressionIdentityCatalogData(),
                    snapshot.GearSets
                );
                runtime = new BattleRuntimeModule();
                runtime.setup(
                    characterManagement,
                    snapshot.Skills,
                    item_defs: snapshot.Items,
                    trait_defs: snapshot.Traits,
                    equipment_ability_bindings: snapshot.EquipmentAbilityBindings
                );
                using GArray payload = new();
                foreach (int roll in damageRolls ?? Array.Empty<int>())
                    payload.Add(roll);
                var resolver = new FailedSaveFixedRollDamageResolver(payload);
                BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
                return new FrostFixture(characterManagement, partyState, runtime, resolver, snapshot);
            }
            catch
            {
                BattleTestFixture.DisposeRuntime(runtime);
                characterManagement?.Dispose();
                throw;
            }
        }

        internal BattleUnitState BuildSetUnit(string label, IEnumerable<int> memberIndexes)
        {
            PartyMemberState member = _partyState.GetMemberState("hero");
            member.equipment_state = BuildEquipment(label, memberIndexes);
            IReadOnlyList<BattleUnitState> units = Runtime._unit_factory.BuildAllyUnits(_partyState, null);
            if (units.Count != 1)
                throw new InvalidOperationException("Frost Warden fixture must build exactly one ally.");
            units[0].faction_id = "ally";
            return units[0];
        }

        internal BattleState SetupBattle(StringName battleId, BattleUnitState ally, params BattleUnitState[] enemies)
            => SetupBattle(battleId, new[] { ally }, enemies);

        internal BattleState SetupBattle(
            StringName battleId,
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(8, 8));
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 27, ["global_environment_tags"] = new GArray { "cold_environment" } }
            ));
            BattleTestFixture.InstallUnits(state, allies, enemies);
            Runtime.SetupStateForTests(state);
            return state;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characterManagement?.Dispose();
        }

        private static PartyState BuildPartyState()
        {
            var party = new PartyState();
            var member = new PartyMemberState
            {
                member_id = "hero",
                display_name = "Hero",
                progression = new UnitProgress { unit_id = "hero", display_name = "Hero" },
                equipment_state = new EquipmentState(),
            };
            party.SetMemberState(member);
            party.active_member_ids.Add("hero");
            party.leader_member_id = "hero";
            return party;
        }
    }

    private sealed partial class FailedSaveFixedRollDamageResolver : FixedRollDamageResolver
    {
        internal FailedSaveFixedRollDamageResolver(GArray damageRolls)
            : base(damageRolls) { }

        internal override AttackEffectResolutionResult ResolveEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            DamageResolutionContext context
        ) => base.ResolveEffects(
            sourceUnit,
            targetUnit,
            effectDefinitions,
            (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 1 })
        );
    }
}
