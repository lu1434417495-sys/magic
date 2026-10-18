using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

public partial class run_shadow_assassin_runtime_integration_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "shadow_assassin_set";
    private static readonly StringName HideSkillId = "equipment_shadow_hide";
    private static readonly StringName StepSkillId = "gear_set_shadow_step";
    private static readonly StringName VeilSkillId = "gear_set_shadow_veil";
    private static readonly StringName FormSkillId = "gear_set_shadow_assassin_form";
    private static readonly StringName PoisonSkillId = "equipment_shadow_poison_needle";
    private static readonly StringName GarroteSkillId = "equipment_shadow_garrote";
    private static readonly StringName SmokeSkillId = "equipment_shadow_smoke_bomb";
    private static readonly StringName FormStatusId = "shadow_assassin_form";
    private static readonly StringName ToolboxUsageGroupId = "shadow_assassin_toolbox_daily";

    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_shadow_assassin_head", "head"),
        ("armor_shadow_assassin_body", "body"),
        ("armor_shadow_assassin_hands", "hands"),
        ("armor_shadow_assassin_feet", "feet"),
        ("acc_shadow_assassin_cloak_2", "cloak"),
        ("acc_shadow_assassin_necklace_2", "necklace"),
        ("acc_shadow_assassin_ring_1_2", "ring_1"),
        ("acc_shadow_assassin_ring_2_2", "ring_2"),
        ("acc_shadow_assassin_trinket_2", "special_trinket"),
        ("acc_shadow_assassin_badge_2", "badge"),
    };

    private static readonly (int Count, StringName BindingId)[] ThresholdBindings =
    {
        (2, "shadow_assassin_2_night_blade_oath"),
        (3, "shadow_assassin_3_shadow_step"),
        (6, "shadow_assassin_6_silent_execution"),
        (9, "shadow_assassin_9_sheath_into_shadow"),
        (10, "shadow_assassin_10_twenty_seventh_silence"),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestProductionThresholdProjectionAndTenPieceRuntimeSources();
            TestSearchCommandConsumesAnAcceptedIdleAction();
            TestShadowStepObservedLandingCostAndCooldown();
            TestVeilCannotRefreshItsOwnActiveGroup();
            TestDispelMagicHandlesInvisibilityAndHiddenSeparately();
            TestFormOncePerBattleLifetimeAndZeroApStep();
            TestSmokeBombUsesFormalGroundCommand();
            TestToolboxSharedWorldDayUsageAndPoisonEffectPath();
            TestGarroteMissDoesNotExecute();
            TestGarroteUsesHiddenHitGatedExecutionPath();
        }
        catch (Exception exception)
        {
            _test.Fail($"Shadow Assassin runtime integration crashed: {exception}");
        }
        RequestTestExit(_test.Finish("Shadow Assassin production runtime integration regression"));
    }

    private void TestSearchCommandConsumesAnAcceptedIdleAction()
    {
        using ShadowFixture fixture = ShadowFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("search", Enumerable.Range(0, 2));
        PrimeHolder(holder, new Vector2I(3, 3));
        BattleState state = fixture.SetupBattle(
            "shadow_search",
            holder,
            BuildEnemy("shadow_search_enemy", new Vector2I(9, 9)),
            night: false
        );
        ForceUnitActing(state, holder);
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Search,
            unit_id = holder.unit_id,
        };
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true, "空闲行动中搜索命令应可正式提交。");
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }

        using (BattleEventBatch batch = fixture.Runtime.IssueCommand(command))
        {
            _test.True(
                batch.LogLinesTyped.Any(line => line.Contains("发现 0 个目标", StringComparison.Ordinal)),
                "没有隐藏目标时搜索仍应作为已执行行动报告零发现。"
            );
        }
        BattleTestFixture.DisposeBattleCommand(command);

        _test.Eq(holder.GetCurrentAp(), 2, "搜索应消耗1 AP。");
        _test.True(holder.HasTakenActionThisTurnTyped(), "搜索应提交本回合已行动状态。");
        BattleMetricsState metrics = fixture.Runtime.GetBattleMetricsTyped();
        _test.True(
            metrics.Units.TryGetValue(holder.unit_id.ToString(), out BattleMetricEntry unitMetrics)
            && unitMetrics.ActionCounts.TryGetValue("search", out int count)
            && count == 1,
            "搜索应记录一次正式search action metric。"
        );
    }

    private void TestProductionThresholdProjectionAndTenPieceRuntimeSources()
    {
        using ShadowFixture fixture = ShadowFixture.Build();
        GearSetDefinition set = fixture.GearSets[SetId];
        _test.True(
            set.Thresholds.Select(value => value.RequiredPieceCount).SequenceEqual(new[] { 2, 3, 6, 9, 10 }),
            "正式套装阈值应固定为2/3/6/9/10。"
        );
        for (int count = 0; count <= Members.Length; count++)
        {
            GearSetEvaluationSnapshot evaluation = GearSetEvaluationService.Evaluate(
                BuildEquipment($"threshold_{count}", Enumerable.Range(0, count)),
                fixture.Items,
                fixture.GearSets
            );
            if (count == 0)
            {
                _test.Eq(evaluation.ActiveSets.Count, 0, "零件时不得出现暗影套装激活摘要。");
                continue;
            }
            GearSetActivationSummary summary = evaluation.ActiveSets.Single(value => value.GearSetId == SetId);
            foreach (var thresholdEntry in ThresholdBindings)
            {
                int threshold = thresholdEntry.Count;
                _test.Eq(
                    summary.Thresholds.Single(value => value.RequiredPieceCount == threshold).IsActive,
                    count >= threshold,
                    $"装备{count}件时，{threshold}件门槛状态不符。"
                );
            }
        }

        BattleUnitState holder = fixture.BuildSetUnit("all_sources", Enumerable.Range(0, 10));
        PrimeHolder(holder, new Vector2I(3, 3));
        fixture.SetupBattle(
            "shadow_all_sources",
            holder,
            BuildEnemy("shadow_all_sources_enemy", new Vector2I(8, 8)),
            night: false
        );
        foreach (var thresholdEntry in ThresholdBindings)
            _test.True(HasBindingSource(holder, thresholdEntry.BindingId),
                $"十件正式装备投影应激活套装来源 {thresholdEntry.BindingId}。");
        foreach (StringName skillId in new[] { StepSkillId, VeilSkillId, FormSkillId })
            _test.True(fixture.EquipmentSkill(holder, skillId)?.IsSelectable == true,
                $"十件套应提供可用的正式主动入口 {skillId}。");
    }

    private void TestShadowStepObservedLandingCostAndCooldown()
    {
        using ShadowFixture fixture = ShadowFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("step", Enumerable.Range(0, 3));
        PrimeHolder(holder, new Vector2I(3, 3));
        BattleState state = fixture.SetupBattle(
            "shadow_step",
            holder,
            BuildEnemy("shadow_step_enemy", new Vector2I(8, 8)),
            night: false
        );
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry entry = RequireSelectable(fixture, holder, StepSkillId, "三件套掠影步");

        BattleCommand diagonal = fixture.GroundCommand(holder, entry, new Vector2I(6, 6));
        BattlePreview rejected = fixture.Runtime.PreviewCommand(diagonal);
        try
        {
            _test.False(rejected?.allowed == true,
                "掠影步不得按对角格数绕过4格曼哈顿距离限制。"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(rejected);
        }
        _test.Eq(holder.GetCurrentAp(), 3, "非法斜向落点预览不得扣AP。");

        BattleCommand command = fixture.GroundCommand(holder, entry, new Vector2I(7, 3));
        IssueAllowed(fixture, command, "三件套掠影步");
        _test.Eq(holder.GetAnchorCoord(), new Vector2I(7, 3), "掠影步应落到4格内可观察合法空位。");
        _test.Eq(holder.GetCurrentAp(), 2, "普通掠影步应消耗1 AP。");
        _test.Eq(holder.GetCooldownTyped(StepSkillId), 60, "掠影步正式提交应设置60 TU冷却。");
    }

    private void TestVeilCannotRefreshItsOwnActiveGroup()
    {
        using ShadowFixture fixture = ShadowFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("veil", Enumerable.Range(0, 9));
        PrimeHolder(holder, new Vector2I(3, 3));
        BattleState state = fixture.SetupBattle(
            "shadow_veil",
            holder,
            BuildEnemy("shadow_veil_enemy", new Vector2I(7, 3)),
            night: false
        );
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry entry = RequireSelectable(fixture, holder, VeilSkillId, "九件套收刀入影");
        BattleCommand first = fixture.UnitCommand(holder, holder, entry);
        IssueAllowed(fixture, first, "九件套收刀入影");
        _test.True(BattleConcealmentRules.IsInvisible(holder), "收刀入影应通过正式命令获得魔法隐形。");
        _test.Eq(holder.ConcealmentState.Invisible?.ExpiresAtTu ?? -1, 60, "收刀入影应持续60 TU。");

        holder.SetCooldownTyped(VeilSkillId, 0);
        ForceUnitActing(state, holder);
        _test.Eq(
            BattleEquipmentStealthRules.GetBlockReason(state, fixture.Runtime.GetGridService(), holder, VeilSkillId),
            "当前影遁尚未结束。",
            "即使清除技能冷却，同组影遁仍在时也应由隐形组阻止重复施放。"
        );
        BattleAvailableSkillEntry blocked = fixture.EquipmentSkill(holder, VeilSkillId);
        _test.True(blocked != null && !blocked.IsSelectable, "同组影遁持续期间入口应保留但不可选。");
        BattleCommand repeated = fixture.UnitCommand(holder, holder, blocked);
        int expiry = holder.ConcealmentState.Invisible?.ExpiresAtTu ?? -1;
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(repeated);
        _test.Eq(holder.ConcealmentState.Invisible?.ExpiresAtTu ?? -1, expiry,
            "重复提交不得刷新当前影遁期限。"
        );
    }

    private void TestFormOncePerBattleLifetimeAndZeroApStep()
    {
        using ShadowFixture fixture = ShadowFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("form", Enumerable.Range(0, 10));
        PrimeHolder(holder, new Vector2I(3, 3));
        BattleState state = fixture.SetupBattle(
            "shadow_form",
            holder,
            BuildEnemy("shadow_form_enemy", new Vector2I(8, 8)),
            night: false
        );
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry form = RequireSelectable(fixture, holder, FormSkillId, "第二十七次寂静");
        IssueAllowed(fixture, fixture.UnitCommand(holder, holder, form), "第二十七次寂静");
        BattleStatusEffectState status = holder.GetStatusEffect(FormStatusId);
        _test.True(status != null, "十件套形态命令应施加正式shadow_assassin_form状态。");
        _test.Eq(status?.duration ?? -1, 240, "暗影刺客形态应持续240 TU。");
        _test.True(status?.remove_on_source_deactivated == true, "形态状态应绑定十件套来源。");
        _test.True(BattleConcealmentRules.IsInvisible(holder), "进入形态应立即获得60 TU影遁。");
        _test.True(fixture.EquipmentSkill(holder, FormSkillId)?.IsSelectable == false,
            "形态正式使用后本战次数应耗尽。"
        );

        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.Eq(BattleEquipmentStealthRules.ApCost(holder, StepSkillId, 1), 0,
            "形态生效时掠影步AP覆盖应为0。"
        );
        BattleAvailableSkillEntry step = RequireSelectable(fixture, holder, StepSkillId, "形态掠影步");
        int apBefore = holder.GetCurrentAp();
        IssueAllowed(fixture, fixture.GroundCommand(holder, step, new Vector2I(7, 3)), "形态掠影步");
        _test.Eq(holder.GetCurrentAp(), apBefore, "形态掠影步正式提交不应消耗AP。");
        _test.Eq(holder.GetCooldownTyped(StepSkillId), 60, "0 AP形态掠影步仍应设置60 TU冷却。");

        state.timeline.current_tu = 239;
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.True(holder.HasStatusEffect(FormStatusId), "形态在240 TU前不得提前移除。");
        state.timeline.current_tu = 240;
        fixture.Runtime.ReconcileEquipmentTemporalState();
        _test.False(holder.HasStatusEffect(FormStatusId), "形态应在240 TU边界移除。");
        _test.Eq(BattleEquipmentStealthRules.ApCost(holder, StepSkillId, 1), 1,
            "形态结束后掠影步应恢复1 AP。"
        );
        _test.True(fixture.EquipmentSkill(holder, FormSkillId)?.IsSelectable == false,
            "形态到期不得刷新每战一次额度。"
        );
    }

    private void TestDispelMagicHandlesInvisibilityAndHiddenSeparately()
    {
        using (ShadowFixture fixture = ShadowFixture.Build())
        {
            BattleUnitState holder = fixture.BuildSetUnit("dispel_invisibility", Enumerable.Range(0, 9));
            PrimeHolder(holder, new Vector2I(3, 3));
            BattleUnitState enemy = BuildEnemy("shadow_dispel_enemy", new Vector2I(6, 3));
            BattleState state = fixture.SetupBattle("shadow_dispel_invisibility", holder, enemy, night: false);
            ForceUnitActing(state, holder);
            BattleAvailableSkillEntry veil = RequireSelectable(fixture, holder, VeilSkillId, "驱散测试收刀入影");
            IssueAllowed(fixture, fixture.UnitCommand(holder, holder, veil), "驱散测试收刀入影");

            BattleUnitState ally = BuildEnemy("shadow_dispel_ally", new Vector2I(2, 3));
            ally.faction_id = holder.faction_id;
            CombatEffectDefinition harmfulOnly = TestSkillDefinitionProjection.BuildEffect(
                "dispel_magic",
                removeHarmful: true,
                maxStatusRemoved: 1
            );
            AttackEffectResolutionResult harmfulResult = fixture.Runtime.GetDamageResolver().ResolveEffects(
                ally,
                holder,
                new[] { harmfulOnly },
                DamageResolutionContext.Empty().WithBattleState(state)
            );
            _test.True(BattleConcealmentRules.IsInvisible(holder),
                "仅移除有害魔法的友方驱散不得清除beneficial魔法隐形。"
            );
            _test.False(harmfulResult.DispelEvents.Any(value => value.RemovedInvisibility),
                "仅有害驱散的typed结果不得报告移除隐形。"
            );

            CombatEffectDefinition hostileDispel = fixture.Skills["mage_dispel_magic"]
                .CombatProfile.EffectDefinitions.First(value => value.MinSkillLevel <= 0 && value.MaxSkillLevel == 0);
            AttackEffectResolutionResult dispelResult = fixture.Runtime.GetDamageResolver().ResolveEffects(
                enemy,
                holder,
                new[] { hostileDispel },
                DamageResolutionContext.Empty().WithBattleState(state).WithSourceSkillLevel(0)
            );
            _test.False(BattleConcealmentRules.IsInvisible(holder),
                "敌方正式解除魔法应移除beneficial魔法隐形。"
            );
            DispelEventResult invisibilityEvent = dispelResult.DispelEvents.Single();
            _test.True(invisibilityEvent.RemovedInvisibility,
                "正式驱散结果应通过typed RemovedInvisibility报告移除魔法隐形。"
            );
            _test.Eq(invisibilityEvent.MaxStatusRemoved, 1,
                "移除魔法隐形应消耗正式解除魔法的一个MaxStatusRemoved额度。"
            );
            _test.Eq(invisibilityEvent.RemovedStatusIds.Count, 0,
                "只有魔法隐形被移除时不应伪造状态ID。"
            );
        }

        using (ShadowFixture fixture = ShadowFixture.Build())
        {
            BattleUnitState holder = fixture.BuildSetUnit("dispel_hidden", Enumerable.Range(0, 10));
            PrimeHolder(holder, new Vector2I(3, 3));
            holder.attribute_snapshot.SetValue("agility_modifier", 30);
            BattleUnitState enemy = BuildEnemy("shadow_dispel_hidden_enemy", new Vector2I(6, 3));
            BattleState state = fixture.SetupBattle("shadow_dispel_hidden", holder, enemy, night: true);
            ForceUnitActing(state, holder);
            BattleAvailableSkillEntry hide = RequireSelectable(fixture, holder, HideSkillId, "驱散测试藏锋");
            IssueAllowed(fixture, fixture.UnitCommand(holder, holder, hide), "驱散测试藏锋");
            _test.True(BattleConcealmentRules.IsHidden(holder), "驱散普通隐匿前置应成功建立hidden。");

            CombatEffectDefinition hostileDispel = fixture.Skills["mage_dispel_magic"]
                .CombatProfile.EffectDefinitions.First(value => value.MinSkillLevel <= 0 && value.MaxSkillLevel == 0);
            AttackEffectResolutionResult result = fixture.Runtime.GetDamageResolver().ResolveEffects(
                enemy,
                holder,
                new[] { hostileDispel },
                DamageResolutionContext.Empty().WithBattleState(state).WithSourceSkillLevel(0)
            );
            _test.True(BattleConcealmentRules.IsHidden(holder),
                "解除魔法不得清除普通hidden。"
            );
            _test.False(result.DispelEvents.Any(value => value.RemovedInvisibility),
                "普通hidden不得被报告为魔法隐形驱散。"
            );
        }
    }

    private void TestSmokeBombUsesFormalGroundCommand()
    {
        using ShadowFixture fixture = ShadowFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("smoke", Enumerable.Range(0, 10));
        PrimeHolder(holder, new Vector2I(3, 3));
        BattleUnitState enemy = BuildEnemy("shadow_smoke_enemy", new Vector2I(7, 7));
        BattleState state = fixture.SetupBattle("shadow_smoke", holder, enemy, night: false);
        ForceUnitActing(state, holder);

        BattleAvailableSkillEntry smoke = RequireSelectable(
            fixture,
            holder,
            SmokeSkillId,
            "暗影之匣烟雾弹"
        );
        Vector2I center = new(5, 3);
        int apBefore = holder.GetCurrentAp();
        IssueAllowed(
            fixture,
            fixture.GroundCommand(holder, smoke, center),
            "暗影之匣烟雾弹"
        );

        _test.True(BattleObservationRules.IsSmokeCell(state, center), "烟雾弹正式命令应覆盖目标中心格。");
        BattleConcealmentField field = holder.ConcealmentState.SmokeFields
            .SingleOrDefault(candidate => candidate.Cells.Contains(center));
        _test.True(field != null, "烟雾弹应由施放者持有正式烟雾场。");
        _test.Eq(field?.ExpiresAtTu ?? -1, 60, "0 TU施放的烟雾弹应在60 TU到期。");
        _test.Eq(holder.GetCurrentAp(), apBefore - 1, "烟雾弹正式命令应消耗1 AP。");
        foreach (StringName skillId in new[] { PoisonSkillId, GarroteSkillId, SmokeSkillId })
        {
            _test.True(
                fixture.EquipmentSkill(holder, skillId)?.IsSelectable == false,
                $"烟雾弹提交后共享工具入口 {skillId} 应在当日耗尽。"
            );
        }
    }

    private void TestToolboxSharedWorldDayUsageAndPoisonEffectPath()
    {
        using ShadowFixture fixture = ShadowFixture.Build(saveRoll: 1);
        BattleUnitState holder = fixture.BuildSetUnit("poison", Enumerable.Range(0, 10));
        PrimeHolder(holder, new Vector2I(3, 3));
        BattleUnitState enemy = BuildEnemy("shadow_poison_enemy", new Vector2I(5, 3), hp: 100, maxHp: 100);
        BattleState state = fixture.SetupBattle("shadow_poison", holder, enemy, night: false);
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry poison = RequireSelectable(fixture, holder, PoisonSkillId, "暗影之匣毒针");
        IssueAllowed(fixture, fixture.UnitCommand(holder, enemy, poison), "暗影之匣毒针");
        _test.Eq(enemy.GetCurrentHp(), 88, "固定最大骰命中时毒针应通过正式效果造成2D6=12毒素伤害。");
        _test.True(enemy.HasStatusEffect("poisoned"), "体质豁免固定失败时毒针应施加poisoned。");
        _test.Eq(enemy.GetStatusEffect("poisoned")?.duration ?? -1, 180, "毒针中毒应持续180 TU。");

        EquipmentInstanceState trinket = holder.GetEquipmentView().GetEquippedInstance("special_trinket");
        _test.Eq(
            EquipmentAbilityUsageRuntime.GetUsedCount(
                trinket,
                ToolboxUsageGroupId,
                EquipmentAbilityUsagePeriodKind.PerWorldDay,
                WorldTimeSystem.StepToDay(3)
            ),
            1,
            "毒针应在暗影之匣实例写入共享世界日组账本。"
        );
        ForceUnitActing(state, holder);
        BattleAvailableSkillEntry spentPoison = fixture.EquipmentSkill(holder, PoisonSkillId);
        _test.True(spentPoison != null && !spentPoison.IsSelectable,
            "毒针使用后本入口在同一次正常行动中应不可再次使用。"
        );
        _test.Eq(
            spentPoison?.DisabledReason ?? new StringName(""),
            new StringName("equipment_skill_turn_use_exhausted"),
            "已使用的毒针入口应优先报告本次正常行动额度耗尽。"
        );
        foreach (StringName skillId in new[] { GarroteSkillId, SmokeSkillId })
        {
            BattleAvailableSkillEntry spent = fixture.EquipmentSkill(holder, skillId);
            _test.True(spent != null && !spent.IsSelectable,
                $"毒针使用后共享工具入口 {skillId} 同日均应耗尽。"
            );
            _test.Eq(spent?.DisabledReason ?? new StringName(""), new StringName("equipment_skill_usage_exhausted"),
                $"共享工具入口 {skillId} 应报告统一日额度耗尽原因。"
            );
        }
    }

    private void TestGarroteUsesHiddenHitGatedExecutionPath()
        => AssertGarroteBranch(hit: true);

    private void TestGarroteMissDoesNotExecute()
        => AssertGarroteBranch(hit: false);

    private void AssertGarroteBranch(bool hit)
    {
        string branch = hit ? "hit" : "miss";
        using ShadowFixture fixture = ShadowFixture.Build(saveRoll: 20, hit: hit);
        BattleUnitState holder = fixture.BuildSetUnit("garrote_" + branch, Enumerable.Range(0, 10));
        PrimeHolder(holder, new Vector2I(3, 3));
        holder.attribute_snapshot.SetValue("agility_modifier", 30);
        BattleUnitState enemy = BuildEnemy("shadow_garrote_enemy_" + branch, new Vector2I(4, 3), hp: 19, maxHp: 100);
        BattleState state = fixture.SetupBattle("shadow_garrote_" + branch, holder, enemy, night: true);
        ForceUnitActing(state, holder);

        BattleAvailableSkillEntry hide = RequireSelectable(fixture, holder, HideSkillId, "藏锋");
        IssueAllowed(fixture, fixture.UnitCommand(holder, holder, hide), "藏锋");
        _test.True(BattleConcealmentRules.CaptureQualification(holder, enemy.faction_id).HiddenUndetected,
            "夜间高隐匿藏锋应令相邻目标未察觉穿戴者。"
        );
        BattleAvailableSkillEntry garrote = RequireSelectable(fixture, holder, GarroteSkillId, "暗影之匣钢丝");
        IssueAllowed(fixture, fixture.UnitCommand(holder, enemy, garrote), "暗影之匣钢丝");
        if (hit)
        {
            _test.False(enemy.IsAlive(), "严格低于20%生命的未察觉目标应在钢丝敏捷命中后走普通致死链。");
            _test.Eq(enemy.GetCurrentHp(), 0, "钢丝普通致死应将目标生命降至0。");
        }
        else
        {
            _test.True(enemy.IsAlive(), "钢丝攻击检定未命中时不得进入普通致死结算。");
            _test.Eq(enemy.GetCurrentHp(), 19, "钢丝未命中不得改变目标生命。");
        }
    }

    private BattleAvailableSkillEntry RequireSelectable(
        ShadowFixture fixture,
        BattleUnitState holder,
        StringName skillId,
        string label
    )
    {
        BattleAvailableSkillEntry entry = fixture.EquipmentSkill(holder, skillId);
        _test.True(entry?.IsSelectable == true, $"{label}正式装备技能入口应可用。");
        return entry;
    }

    private void IssueAllowed(ShadowFixture fixture, BattleCommand command, string label)
    {
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        try
        {
            _test.True(preview?.allowed == true,
                $"{label}正式预览应通过：{string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>())}"
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattlePreview(preview);
        }
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.True(batch != null, $"{label}正式提交应返回事件批次。");
    }

    private static bool HasBindingSource(BattleUnitState holder, StringName bindingId)
    {
        foreach (BattleEquipmentAbilitySourceReadView source in holder.GetEquipmentAbilitySourcesReadViewTyped())
            if (source?.AbilityIds?.Contains(bindingId) == true)
                return true;
        return false;
    }

    private static EquipmentState BuildEquipment(string label, IEnumerable<int> indexes)
    {
        var equipment = new EquipmentState();
        foreach (int index in indexes)
        {
            (StringName itemId, StringName slotId) = Members[index];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
                itemId,
                $"eq_shadow_{label}_{itemId}"
            );
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            equipment.SetEquippedEntry(slotId, itemId, new[] { slotId }, instance);
        }
        return equipment;
    }

    private static void PrimeHolder(BattleUnitState unit, Vector2I coord)
    {
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 200);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.attribute_snapshot.SetValue("agility_modifier", 4);
        unit.SetCombatResources(hp: 200, mp: 30, stamina: 30, aura: 0, ap: 3, movePoints: 20);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 1, dice_sides = 6 },
            1
        );
    }

    private static BattleUnitState BuildEnemy(
        StringName id,
        Vector2I coord,
        int hp = 100,
        int maxHp = 100
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, "enemy", coord, currentHp: hp);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
        unit.attribute_snapshot.SetValue(AttributeService.ARMOR_CLASS, 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("perception_modifier", 0);
        unit.SetCombatResources(hp, 0, 0, 0, 3, 3);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static void ForceUnitActing(BattleState state, BattleUnitState unit)
    {
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = unit.unit_id;
    }

    private sealed class ShadowFixture : IDisposable
    {
        private readonly CharacterManagementModule _characters;
        private readonly PartyState _party;
        private readonly List<BattleCommand> _commands = new();
        private bool _disposed;

        private ShadowFixture(
            CharacterManagementModule characters,
            PartyState party,
            BattleRuntimeModule runtime,
            ContentSnapshot snapshot
        )
        {
            _characters = characters;
            _party = party;
            Runtime = runtime;
            Items = snapshot.Items;
            Skills = snapshot.Skills;
            GearSets = snapshot.GearSets;
            Bindings = snapshot.EquipmentAbilityBindings;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
        internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
        internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }

        internal static ShadowFixture Build(int saveRoll = 1, bool hit = true)
        {
            CharacterManagementModule characters = null;
            BattleRuntimeModule runtime = null;
            try
            {
                ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
                PartyState party = BuildPartyState();
                characters = new CharacterManagementModule();
                characters.setup(
                    party,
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
                    characters,
                    snapshot.Skills,
                    item_defs: snapshot.Items,
                    trait_defs: snapshot.Traits,
                    equipment_ability_bindings: snapshot.EquipmentAbilityBindings
                );
                var resolver = new FixedSaveRollDamageResolver(new GArray(), saveRoll);
                BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
                if (hit)
                    BattleTestFixture.ConfigureHitResolverForTests(runtime, new FixedHitResolver(10));
                else
                    BattleTestFixture.ConfigureHitResolverForTests(runtime, new FixedMissResolver());
                return new ShadowFixture(characters, party, runtime, snapshot);
            }
            catch
            {
                BattleTestFixture.DisposeRuntime(runtime);
                characters?.Dispose();
                throw;
            }
        }

        internal BattleUnitState BuildSetUnit(string label, IEnumerable<int> indexes)
        {
            PartyMemberState member = _party.GetMemberState("hero");
            member.equipment_state = BuildEquipment(label, indexes);
            IReadOnlyList<BattleUnitState> units = Runtime._unit_factory.BuildAllyUnits(_party, null);
            if (units.Count != 1)
                throw new InvalidOperationException("Shadow Assassin fixture must build exactly one ally.");
            units[0].faction_id = "player";
            return units[0];
        }

        internal BattleState SetupBattle(
            StringName battleId,
            BattleUnitState holder,
            BattleUnitState enemy,
            bool night
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(10, 10));
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary
                    {
                        ["world_step"] = 3,
                        ["global_environment_tags"] = night
                            ? new GArray { "night" }
                            : new GArray { "day" },
                    }
                )
            );
            BattleTestFixture.InstallUnits(state, new[] { holder }, new[] { enemy });
            Runtime.SetupStateForTests(state);
            return state;
        }

        internal BattleAvailableSkillEntry EquipmentSkill(BattleUnitState holder, StringName skillId) =>
            new BattleSkillAvailabilityService(Skills, Bindings, Items)
                .BuildView(new BattleSkillAvailabilityQuery
                {
                    User = holder,
                    IncludeKnownSkills = false,
                    IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    WorldStep = Runtime.GetState().GetEnvironmentSnapshot().WorldStep,
                    BattleState = Runtime.GetState(),
                })
                .SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);

        internal BattleCommand UnitCommand(
            BattleUnitState holder,
            BattleUnitState target,
            BattleAvailableSkillEntry entry
        )
        {
            var command = WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
                holder,
                target,
                entry,
                entry?.EntryRef.SkillId ?? new StringName("")
            );
            _commands.Add(command);
            return command;
        }

        internal BattleCommand GroundCommand(
            BattleUnitState holder,
            BattleAvailableSkillEntry entry,
            Vector2I coord
        )
        {
            var command = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = holder.unit_id,
                skill_entry_id = entry?.EntryRef.SkillEntryId ?? new StringName(""),
                skill_id = entry?.EntryRef.SkillId ?? new StringName(""),
                target_coord = coord,
            };
            _commands.Add(command);
            return command;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            foreach (BattleCommand command in _commands)
                BattleTestFixture.DisposeBattleCommand(command);
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characters?.Dispose();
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
            party.main_character_member_id = "hero";
            return party;
        }
    }

    private sealed partial class FixedSaveRollDamageResolver : FixedRollDamageResolver
    {
        private readonly int _saveRoll;

        internal FixedSaveRollDamageResolver(GArray damageRolls, int saveRoll)
            : base(damageRolls)
        {
            _saveRoll = Math.Clamp(saveRoll, 1, 20);
        }

        internal override AttackEffectResolutionResult ResolveAttackEffects(
            BattleUnitState sourceUnit,
            BattleUnitState targetUnit,
            IEnumerable<CombatEffectDefinition> effectDefinitions,
            AttackCheckInput attackCheck,
            AttackContext attackContext
        )
        {
            attackContext ??= new AttackContext();
            attackContext.AddSaveRollOverride(_saveRoll);
            return base.ResolveAttackEffects(
                sourceUnit,
                targetUnit,
                effectDefinitions,
                attackCheck,
                attackContext
            );
        }
    }
}
