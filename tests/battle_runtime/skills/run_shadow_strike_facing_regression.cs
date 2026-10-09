using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_shadow_strike_facing_regression : LifecycleTestSceneTree
{
    private static readonly StringName SkillId = "warrior_shadow_strike";
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId);
            TestContent(skill);
            TestProfileValidation();
            foreach (BattleFacing facing in Enum.GetValues<BattleFacing>()) TestAttack(skill, facing, false);
            TestAttack(skill, BattleFacing.West, true);
            foreach (string obstruction in new[] { "occupied", "wall", "height", "side_blocked", "rooted", "range_to_rear" })
                TestFallback(skill, obstruction);
            foreach (string obstruction in new[] { "surrounded", "barrier", "range", "rooted", "weapon", "los" })
                TestRejected(skill, obstruction);
            TestAlreadyBehind(skill);
            TestBonusDamagePreviewAndExecution(skill, false);
            TestBonusDamagePreviewAndExecution(skill, true);
            TestLargeTargetAndRevalidation(skill);
            TestInterruptedPresentationCapture(skill);
            TestAiCandidates(skill);
            TestMasteryFacts(skill);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Shadow strike facing regression"));
    }

    private void TestContent(SkillDefinition skill)
    {
        _test.True(skill?.CombatProfile?.RearAttack != null, "正式影袭加载背面切入配置");
        _test.Eq(skill.CombatProfile.RearAttack.PresentationStyle, BattleBlinkStrikePresentationStyle.ShadowBlink,
            "正式内容显式选择影袭动画样式，不依赖 UI 技能 ID 分支");
        _test.True(skill.Tags.Contains(new StringName("rogue")), "影袭计入刺客技能标签");
        _test.Eq(skill.MaxLevel, 7, "核心上限7");
        _test.Eq(skill.NonCoreMaxLevel, 5, "非核心上限5");
        _test.Eq(skill.MasteryCurve.Sum(), 1380, "完整熟练度曲线");
        _test.Eq(skill.AttributeGrowthProgress[new StringName("agility")], 80, "晋升敏捷成长80");
        _test.Eq(skill.AttributeGrowthProgress[new StringName("strength")], 40, "晋升力量成长40");
        for (int level = 0; level <= 7; level++)
        {
            CombatSkillDefinition combat = skill.CombatProfile;
            var cost = combat.GetEffectiveResourceCostValues(level);
            _test.Eq(cost.ApCost, 1, $"L{level} 1AP");
            _test.Eq(cost.StaminaCost, level < 3 ? 30 : level < 6 ? 24 : 22, $"L{level} 体力");
            _test.Eq(combat.GetEffectiveRangeValue(level), 3, $"L{level} 距离3");
            CombatEffectDefinition[] active = combat.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(level)).ToArray();
            _test.Eq(active.Length, 1, $"L{level} 仅一次攻击");
            _test.Eq(active[0].DiceCount, level < 4 ? 1 : 2, $"L{level} 骰数");
            _test.Eq(active[0].DiceSides, level < 4 || level == 7 ? 8 : 6, $"L{level} 骰面");
            _test.Eq(active[0].BonusConditionKind, BattleDamageBonusConditionKind.TargetRear, $"L{level} 背击增伤条件");
            _test.Eq(active[0].BonusWeaponDiceMultiplier, 1, $"L{level} 背击额外一组武器骰");
        }
    }

    private void TestAttack(SkillDefinition skill, BattleFacing facing, bool miss)
    {
        Vector2I center = new(3, 3), front = BattleFacingRules.Direction(facing);
        BattleUnitState actor = Caster(center + front);
        BattleUnitState target = Unit("target", "enemy", center);
        target.SetFacing(facing);
        using var fixture = Fixture(skill, actor, target);
        var gateway = new MasteryGatewayStub();
        fixture.Runtime.setup(gateway, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        var resolver = new TrackingHitResolver { Miss = miss };
        fixture.Runtime.ConfigureDamageResolverForTests(new FixedHitMaxDamageResolver());
        fixture.Runtime.ConfigureHitResolverForTests(resolver);
        var command = Command(actor, target);
        var context = new BattleAiContext { state = fixture.State, unit_state = actor, grid_service = fixture.Runtime.GetGridService() };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        var guard = new BattleAiMutationGuard();
        _test.True(guard.Capture(context), "捕获预览前状态");
        BattlePreview preview = fixture.Runtime.PreviewCommand(command);
        _test.True(preview.allowed, "前方能切入真实背面: " + string.Join(" | ", preview.log_lines));
        _test.Eq(preview.resolved_anchor_coord, center - front, "预览落点由目标朝向决定");
        _test.True(preview.target_coords.Contains(center - front), "HUD包含敌后落点");
        _test.True(preview.hit_preview?.SummaryText.Contains("背击 AC -2") == true, "预览按落地后的背击AC计算");
        _test.Eq(preview.DamagePreviewTyped?.MinDamage ?? -1, 3, "背击预览最小伤害包含额外武器骰");
        _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, 20, "背击预览最大伤害包含额外武器骰");
        using var scores = new BattleAiScoreService();
        scores.Setup(fixture.Runtime.GetDamageResolver());
        BattleAiScoreInput score = scores.BuildSkillScoreInput(context, skill, command, preview,
            skill.CombatProfile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(0)).ToArray());
        _test.Eq(score.estimated_hit_rate_percent, preview.hit_preview?.HitRatePercent ?? -1, "AI命中与玩家预览一致");
        _test.Eq(score.estimated_damage, 13, "AI平均骰估伤包含基础9点与额外4点武器骰");
        _test.Eq(guard.ValidateTyped(context).Count, 0, "预览与AI不污染战斗状态");
        _test.Eq(gateway.Grants.Count, 0, "预览与AI不得发熟练度");
        using BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(gateway.Grants.Sum(g => g.MasteryAmount), miss ? 0 : 1, "真实背击伤害熟练度经角色网关发放");
        _test.True(resolver.Called, "真实命中结算已发生");
        _test.Eq(resolver.SourceCoord, center - front, "先切入再掷骰");
        _test.Eq(resolver.Check.AttackSide, BattleAttackSide.Rear, "实际攻击是背击");
        _test.Eq(resolver.Check.TargetArmorClass, 13, "实际检定AC与预览一致");
        _test.Eq(actor.GetAnchorCoord(), center - front, "命中或未命中都保留敌后落位");
        _test.Eq(actor.Facing, facing, "切入后朝向目标");
        _test.Eq(target.Facing, facing, "受击者不自动转向");
        _test.Eq(target.GetCurrentHp(), miss ? 100 : 80, "未命中无伤害；背击武器1D6+1D8+额外1D6");
        _test.Eq(actor.GetCurrentAp(), 1, "只扣1AP");
        _test.Eq(actor.GetCurrentStamina(), 70, "只扣30体力");
        _test.Eq(actor.GetCooldownTyped(SkillId), 80, "施放进入80TU冷却");
        _test.Eq(batch.Presentations<BattleMovementPresentation>().Count, 0, "瞬移不发布普通逐格行走动画");
        _test.True(batch.changed_coords.Contains(center + front) && batch.changed_coords.Contains(center - front), "起终点均刷新");
        _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>().Count, 1, "每次真实影袭发布一次通用瞬移攻击表现事实");
        BattleBlinkStrikePresentation animation = batch.Presentations<BattleBlinkStrikePresentation>().Single();
        _test.Eq(animation.Origin, center + front, "表现冻结原点");
        _test.Eq(animation.Destination, center - front, "表现冻结实际落点");
        _test.True(animation.LandingCompleted && animation.AttackCompleted, "完整施放包含实际落位与攻击阶段");
        _test.Eq(animation.Hit, !miss, "表现命中来自真实检定");
        _test.False(animation.CriticalHit, "普通背击不能误标暴击");
        _test.Eq(animation.AttackSide, BattleAttackSide.Rear, "表现保留攻击时方位");
        _test.Eq(animation.RearBonusApplied, !miss, "背击强化取实际追加段，落空没有追加伤害");
        _test.Eq(animation.TargetBefore.Hp, 100, "保留接触前 HP");
        _test.Eq(animation.TargetAtImpact.Hp, miss ? 100 : 80, "接触事实保存真实结算 HP");
        _test.Eq(animation.Damage, miss ? 0 : 20, "基础和背击追加合并成一次伤害反馈");
        BattlePresentationDelta delta = BattlePresentationDeltaFactory.Create(batch);
        _test.Eq(delta.Presentations<BattleBlinkStrikePresentation>().Count, 1, "表现增量保留动画事实");
        _test.Eq(delta.ActionPresentations.Count, 1, "有序表现序列只包含本次实际动作");
        if (facing == BattleFacing.West && !miss)
        {
            using var combined = new BattleEventBatch();
            combined.AddMovement(actor.unit_id, new[] { center + front * 2, center + front },
                new[] { BattleFacing.East, BattleFacing.East }, new[] { false, false });
            combined.MergeFrom(batch);
            combined.AddMovement(actor.unit_id, new[] { center - front, center - front * 2 },
                new[] { BattleFacing.West, BattleFacing.East }, new[] { false, false });
            BattlePresentationDelta ordered = BattlePresentationDeltaFactory.Create(combined);
            _test.Eq(ordered.ActionPresentations.Count, 3, "合并批次保持三段实际动作");
            _test.True(ordered.ActionPresentations[0].As<BattleMovementPresentation>() != null
                && ordered.ActionPresentations[1].As<BattleBlinkStrikePresentation>() == animation
                && ordered.ActionPresentations[2].As<BattleMovementPresentation>() != null, "行走、影袭、行走的顺序不按种类重排");
        }
        target.SetCurrentHp(1);
        target.SetFacing(facing == BattleFacing.East ? BattleFacing.West : BattleFacing.East);
        _test.Eq(delta.Presentations<BattleBlinkStrikePresentation>()[0].TargetAtImpact.Hp, miss ? 100 : 80, "运行态后续变化不能修改已发布 HP 快照");
        _test.Eq(delta.Presentations<BattleBlinkStrikePresentation>()[0].TargetBefore.Facing, facing, "运行态后续转向不能修改命中时快照");
    }

    private void TestFallback(SkillDefinition skill, string obstruction)
    {
        BattleUnitState actor = Caster(new(1, 1)), target = Unit("target", "enemy", new(2, 1));
        target.SetFacing(BattleFacing.West);
        var targets = new List<BattleUnitState> { target };
        if (obstruction is "occupied" or "side_blocked")
            targets.Add(Unit("rear_blocker", "enemy", new(3, 1)));
        if (obstruction == "side_blocked")
        {
            targets.Add(Unit("upper_blocker", "enemy", new(2, 0)));
            targets.Add(Unit("lower_blocker", "enemy", new(2, 2)));
        }
        if (obstruction == "rooted") actor.SetStatusEffect(new BattleStatusEffectState { status_id = "rooted", duration = 100 });
        if (obstruction == "range_to_rear") { actor.SetAnchorCoord(new(0, 1)); target.SetAnchorCoord(new(3, 1)); }
        using var fixture = Fixture(skill, actor, targets.ToArray());
        var gateway = new MasteryGatewayStub();
        fixture.Runtime.setup(gateway, new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        if (obstruction == "height") fixture.State.GetCell(new(3, 1)).SetBaseHeight(2);
        if (obstruction == "wall") fixture.State.PutTemporaryEdgeFeature(new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = new(2, 1), Direction = Vector2I.Right, BindingId = "rear_wall", ActionId = "rear_wall",
            CreatedAtTu = 0, ExpiresAtTu = 100, Feature = BattleEdgeFeatureState.MakeWall(),
        }, false, 0);
        bool front = obstruction is "side_blocked" or "rooted" or "range_to_rear";
        Vector2I destination = obstruction == "range_to_rear" ? new(2, 1) : front ? new(1, 1) : new(2, 0);
        var hit = new TrackingHitResolver();
        fixture.Runtime.ConfigureDamageResolverForTests(new FixedHitMaxDamageResolver());
        fixture.Runtime.ConfigureHitResolverForTests(hit);
        BattlePreview preview = fixture.Runtime.PreviewCommand(Command(actor, target));
        _test.True(preview.allowed, obstruction + " 背面不可用仍能施放");
        _test.Eq(preview.resolved_anchor_coord, destination, obstruction + " 优先侧面再正面，同类选最近");
        _test.Eq(preview.DamagePreviewTyped?.MinDamage ?? -1, 2, obstruction + " 非背击预览不加武器骰");
        _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? -1, 14, obstruction + " 非背击最大伤害");
        var context = new BattleAiContext { state = fixture.State, unit_state = actor, grid_service = fixture.Runtime.GetGridService() };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        using var scores = new BattleAiScoreService(); scores.Setup(fixture.Runtime.GetDamageResolver());
        BattleAiScoreInput score = scores.BuildSkillScoreInput(context, skill, Command(actor, target), preview,
            skill.CombatProfile.EffectDefinitions.Where(e => e.IsUnlockedAtSkillLevel(0)).ToArray());
        _test.Eq(score.estimated_damage, 9, obstruction + " AI平均骰估伤不计背击加成");
        using var batch = fixture.Runtime.IssueCommand(Command(actor, target));
        _test.Eq(actor.GetAnchorCoord(), destination, obstruction + " 实际落点与预览一致");
        _test.Eq(hit.Check.AttackSide, front ? BattleAttackSide.Front : BattleAttackSide.Side, obstruction + " 实际攻击方位");
        _test.Eq(hit.Check.TargetArmorClass, front ? 15 : 14, obstruction + " 方位AC正常生效");
        _test.Eq(target.GetCurrentHp(), 86, obstruction + " 普通伤害无背击加成");
        _test.Eq(gateway.Grants.Sum(g => g.MasteryAmount), 1, obstruction + " 普通命中也奖励熟练度");
        _test.Eq(actor.GetCurrentStamina(), 70, obstruction + " 仅扣一次体力");
        _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>().Count, 1, obstruction + " 非背击仍播放完整影袭");
        _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>()[0].AttackSide, front ? BattleAttackSide.Front : BattleAttackSide.Side,
            obstruction + " 事实携带实际攻击方位");
        _test.False(batch.Presentations<BattleBlinkStrikePresentation>()[0].RearBonusApplied, obstruction + " 非背击不能播放背击增伤强调");
    }

    private void TestRejected(SkillDefinition skill, string obstruction)
    {
        BattleUnitState actor = Caster(new(1, 1)), target = Unit("target", "enemy", new(2, 1));
        target.SetFacing(BattleFacing.West);
        var targets = new List<BattleUnitState> { target };
        if (obstruction == "surrounded")
        {
            actor.SetAnchorCoord(new(0, 1));
            foreach (Vector2I direction in new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right })
                targets.Add(Unit("blocker_" + targets.Count, "enemy", target.GetAnchorCoord() + direction));
        }
        if (obstruction == "range") { actor.SetAnchorCoord(new(0, 1)); target.SetAnchorCoord(new(4, 1)); }
        if (obstruction == "los") actor.SetAnchorCoord(new(2, 2));
        if (obstruction == "rooted")
        {
            actor.SetAnchorCoord(new(0, 1));
            actor.SetStatusEffect(new BattleStatusEffectState { status_id = "rooted", duration = 100 });
        }
        if (obstruction == "weapon") ApplyWeapon(actor, "greatsword");
        using var fixture = Fixture(skill, actor, targets.ToArray());
        if (obstruction == "los") fixture.State.PutTemporaryEdgeFeature(new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = new(2, 1), Direction = Vector2I.Down, BindingId = "los_wall", ActionId = "los_wall",
            CreatedAtTu = 0, ExpiresAtTu = 100, Feature = BattleEdgeFeatureState.MakeWall(),
        }, false, 0);
        if (obstruction == "barrier")
        {
            var barrier = new BattleBarrierInstanceState { BarrierInstanceId = "test_barrier", ProfileId = "test_barrier",
                DisplayName = "屏障", SourceUnitId = "other", AnchorCoord = target.GetAnchorCoord(),
                RadiusCells = 0, AreaPattern = "diamond", RemainingTu = 100 };
            fixture.State.PutLayeredBarrierFieldPayload(barrier.BarrierInstanceId, barrier.ToRuntimeDict());
        }
        var command = Command(actor, target);
        Vector2I before = actor.GetAnchorCoord(); BattleFacing facing = actor.Facing;
        _test.False(fixture.Runtime.PreviewCommand(command).allowed, obstruction + " 预览拒绝");
        using var batch = fixture.Runtime.IssueCommand(command);
        _test.Eq(actor.GetCurrentAp(), 2, obstruction + " 不扣AP");
        _test.Eq(actor.GetCurrentStamina(), 100, obstruction + " 不扣体力");
        _test.Eq(actor.GetCooldownTyped(SkillId), 0, obstruction + " 不进入冷却");
        _test.Eq(actor.GetAnchorCoord(), before, obstruction + " 不位移");
        _test.Eq(actor.Facing, facing, obstruction + " 不转向");
        _test.Eq(target.GetCurrentHp(), 100, obstruction + " 不回退普通攻击");
        _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>().Count, 0, obstruction + " 扣费前失败不发布成功动作");
    }

    private void TestAlreadyBehind(SkillDefinition skill)
    {
        BattleUnitState actor = Caster(new(3, 1)), target = Unit("target", "enemy", new(2, 1));
        target.SetFacing(BattleFacing.West);
        actor.SetStatusEffect(new BattleStatusEffectState { status_id = "rooted", duration = 100 });
        using var fixture = Fixture(skill, actor, target);
        fixture.Runtime.ConfigureDamageResolverForTests(new FixedHitMaxDamageResolver());
        fixture.Runtime.ConfigureHitResolverForTests(new FixedHitResolver());
        _test.True(fixture.Runtime.PreviewCommand(Command(actor, target)).allowed, "已在背面，定身也能原地攻击");
        using var batch = fixture.Runtime.IssueCommand(Command(actor, target));
        _test.Eq(actor.GetAnchorCoord(), new Vector2I(3, 1), "原地背击无需位移");
        _test.Eq(target.GetCurrentHp(), 80, "原地背击也包含额外武器骰");
        _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>().Count, 1, "原地攻击仍发布结果表现");
        _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>()[0].Origin, batch.Presentations<BattleBlinkStrikePresentation>()[0].Destination, "原地动作不伪造跨格移动");
    }

    private void TestBonusDamagePreviewAndExecution(SkillDefinition skill, bool critical)
    {
        BattleUnitState actor = Caster(new(3, 1)), target = Unit("target", "enemy", new(2, 1));
        target.SetFacing(BattleFacing.West);
        // Flat weapon damage belongs to the base attack only, not the extra weapon dice.
        ApplyWeapon(actor, "shortsword", flatBonus: 2);
        int shield = critical ? 30 : 17;
        target.ReplaceShieldStateTyped(shield, shield, 100, "test_shield", target.unit_id, "test");
        using var fixture = Fixture(skill, actor, target);
        using var resolver = new FixedHitMaxDamageResolver();
        fixture.Runtime.ConfigureDamageResolverForTests(resolver);
        fixture.Runtime.ConfigureHitResolverForTests(critical ? new FixedCriticalHitResolver() : new FixedHitResolver());
        CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions.First(e => e.IsUnlockedAtSkillLevel(0));
        DamageResolutionContext damageContext = DamageResolutionContext.Create(critical, true, false, SkillId);
        BattleDamagePreviewWorkingSet fullSet = BattleDamagePreviewWorkingSet.CreateDetached(actor, target, fixture.State);
        BattleDamagePreviewWorkingSet scoreSet = BattleDamagePreviewWorkingSet.CreateDetached(actor, target, fixture.State);
        int hpDamage = 0, shieldAbsorbed = 0;
        for (int segment = 0; segment < 2; segment++)
        {
            BattleDamagePreviewResult full = resolver.PreviewDamageEffectOnWorkingSetTyped(fullSet, effect,
                damageContext, BattleDamagePreviewRollMode.Maximum, conditionalBonusOnly: segment == 1);
            BattleDamagePreviewScoreResult score = resolver.PreviewDamageScoreOnWorkingSetTyped(scoreSet, effect,
                damageContext, BattleDamagePreviewRollMode.Maximum, conditionalBonusOnly: segment == 1);
            _test.Eq(score.HpDamage, full.HpDamage, "条件追加段完整预览与AI预览HP一致");
            _test.Eq(score.ShieldAbsorbed, full.ShieldAbsorbed, "条件追加段沿用基础段消耗后的护盾");
            hpDamage += full.HpDamage; shieldAbsorbed += full.ShieldAbsorbed;
        }
        int expectedDamage = critical ? 42 : 22;
        _test.Eq(hpDamage, expectedDamage - shield, "条件追加骰继承暴击，不复制武器固定加值");
        _test.Eq(shieldAbsorbed, shield, "两段合计护盾吸收正确");
        _test.Eq(target.GetCurrentHp(), 100, "伤害预览不改真实HP");
        _test.Eq(target.GetShieldStateTyped().CurrentHp, shield, "伤害预览不改真实护盾");
        _test.Eq(fixture.Runtime.PreviewCommand(Command(actor, target)).DamagePreviewTyped?.MaxDamage ?? -1,
            22, "HUD原始伤害区间仅计一次固定加值");
        using var batch = fixture.Runtime.IssueCommand(Command(actor, target));
        _test.Eq(target.GetCurrentHp(), 100 - hpDamage, "实际背击含追加骰与预览一致");
        _test.Eq(target.GetShieldStateTyped().CurrentHp, 0, "实际背击两段击破护盾");
        BattleBlinkStrikePresentation animation = batch.Presentations<BattleBlinkStrikePresentation>().Single();
        _test.Eq(animation.CriticalHit, critical, "暴击事实独立于背击");
        _test.Eq(animation.ShieldAbsorbed, shield, "表现携带两段合计真实护盾吸收");
        _test.Eq(animation.TargetBefore.Shield, shield, "表现保留攻击前护盾");
        _test.Eq(animation.TargetAtImpact.Shield, 0, "接触快照展示结算后护盾");
    }

    private void TestLargeTargetAndRevalidation(SkillDefinition skill)
    {
        BattleUnitState actor = Caster(new(3, 2)), target = Unit("target", "enemy", new(3, 3));
        target.SetBodySizeProjection(BattleUnitState.BodySizeLarge);
        target.SetFacing(BattleFacing.West);
        using var fixture = Fixture(skill, actor, target);
        BattleRearAttackPlan plan = fixture.Runtime._movement_service.BuildRearAttackPlan(actor, target, skill);
        _test.True(plan.Allowed, "大体型目标背面切入可用");
        _test.Eq(plan.Destination, new Vector2I(5, 3), "按完整占地和中心计算最近背面");
        target.SetFacing(BattleFacing.East);
        using var batch = new BattleEventBatch();
        _test.True(fixture.Runtime._movement_service.ExecuteRearAttackLanding(actor, target, skill, plan, batch), "目标转向后原落点合法仍可普通攻击");
        _test.Eq(actor.GetAnchorCoord(), new Vector2I(5, 3), "目标转向不会追加一次瞬移");
        _test.Eq(BattleFacingRules.GetAttackSide(actor, target), BattleAttackSide.Front, "目标转向后按实际正面结算");
        BattleRearAttackPlan nextPlan = fixture.Runtime._movement_service.BuildRearAttackPlan(actor, target, skill);
        Vector2I before = actor.GetAnchorCoord();
        fixture.State.GetCell(nextPlan.Destination).SetBaseHeight(fixture.State.GetCell(before).current_height + 2);
        _test.False(fixture.Runtime._movement_service.ExecuteRearAttackLanding(actor, target, skill, nextPlan, batch), "原落点地形失效取消切入");
        _test.Eq(actor.GetAnchorCoord(), before, "计划失效不偷偷换落点");
    }

    private void TestInterruptedPresentationCapture(SkillDefinition skill)
    {
        // Scope contract, not a simulated contingency reaction: the real landing
        // service reports whether it completed, and no attack result is supplied.
        foreach (bool allowLanding in new[] { false, true })
        {
            BattleUnitState actor = Caster(new(1, 1)), target = Unit("target", "enemy", new(2, 1));
            target.SetFacing(BattleFacing.West);
            using var fixture = Fixture(skill, actor, target);
            BattleRearAttackPlan plan = fixture.Runtime._movement_service.BuildRearAttackPlan(actor, target, skill);
            using var batch = new BattleEventBatch();
            var capture = new BattleBlinkStrikePresentationCapture(fixture.State, actor, target, batch, plan,
                skill.CombatProfile.RearAttack.PresentationStyle,
                BattleActionUnitSnapshotCapture.Snapshot(fixture.State, actor),
                BattleActionUnitSnapshotCapture.Snapshot(fixture.State, target));
            if (!allowLanding) fixture.State.GetCell(plan.Destination).SetBaseHeight(2);
            bool landed = fixture.Runtime._movement_service.ExecuteRearAttackLanding(actor, target, skill, plan,
                batch, capture.CaptureLanding);
            capture.Dispose();
            capture.Dispose();
            _test.Eq(landed, allowLanding, "真实落点校验决定中断前是否完成落位");
            _test.Eq(batch.Presentations<BattleBlinkStrikePresentation>().Count, 1, "中断捕获幂等，只发布一个已完成阶段事实");
            BattleBlinkStrikePresentation fact = batch.Presentations<BattleBlinkStrikePresentation>().Single();
            _test.Eq(fact.LandingCompleted, allowLanding, "中断事实不虚构落位");
            _test.False(fact.AttackCompleted || fact.Hit || fact.RearBonusApplied, "没有攻击结果不得补造命中或背击");
            _test.Eq(fact.Damage, 0, "中断事实无虚构伤害");
            _test.Eq(actor.GetCurrentAp(), 2, "表现捕获不拥有费用结算");
        }
    }

    private void TestAiCandidates(SkillDefinition skill)
    {
        BattleUnitState actor = Caster(new(1, 1)), target = Unit("target", "enemy", new(2, 1));
        target.SetFacing(BattleFacing.West);
        using var fixture = Fixture(skill, actor, target);
        int scored = 0;
        Vector2I expectedLanding = new(3, 1);
        var context = new BattleAiContext { state = fixture.State, unit_state = actor,
            grid_service = fixture.Runtime.GetGridService(), trace_enabled = true,
            skill_cast_block_reason_callback = (_, _) => BattleSkillCastBlockReasonKind.None,
            preview_command_callback = fixture.Runtime.PreviewCommand,
            skill_score_input_callback = (_, _, command, preview, _, _, _) =>
            {
                scored++;
                _test.Eq(preview.resolved_anchor_coord, expectedLanding, "AI候选必须经过正式落点预览");
                return new BattleAiScoreInput { command = command, preview = preview,
                    effective_target_count = 1, enemy_target_count = 1, total_score = 100 };
            } };
        context.SetSkillDefinitions(new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        var action = new UseUnitSkillActionDefinition("rear_test", "test", BattleAiActionIntent.Offense,
            new[] { SkillId }, "nearest_enemy", 1, 0, false, 0, 3,
            EnemyAiDistanceReferences.ToStringName(EnemyAiDistanceReference.TargetUnit));
        var guard = new BattleAiMutationGuard(); guard.Capture(context);
        BattleAiDecision decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(action, context);
        _test.True(decision?.command != null && scored == 1, "AI选择合法影袭");
        _test.Eq(guard.ValidateTyped(context).Count, 0, "候选生成不改变朝向、位置或资源");
        fixture.State.GetCell(new(3, 1)).SetBaseHeight(2);
        expectedLanding = new(2, 0);
        scored = 0;
        decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(action, context);
        _test.True(decision?.command != null && scored == 1, "背面被挡AI仍可选择侧面影袭");
        fixture.Runtime.GetGridService().MoveUnitForce(fixture.State, actor, new(0, 1));
        foreach (Vector2I coord in new[] { new Vector2I(1, 1), new(2, 0), new(2, 2) })
            fixture.State.GetCell(coord).SetBaseHeight(2);
        scored = 0;
        decision = new BattleAiUnitSkillCandidateEvaluator().Evaluate(action, context);
        _test.True(decision?.command == null && scored == 0, "无落点不得进入AI评分");
    }

    private void TestProfileValidation()
    {
        using var rear = new CombatRearAttackDef();
        using var damage = new CombatEffectDef { effect_type = "damage", add_weapon_dice = true,
            requires_weapon = true, use_weapon_physical_damage_tag = true, resolve_as_weapon_attack = true };
        using var combat = new CombatSkillDef { skill_id = "test_rear", rear_attack_profile = rear,
            max_hits_per_target = 1, range_value = 3, weapon_range_policy = "configured", requires_los = true };
        combat.required_weapon_type_ids.Add("dagger"); combat.effect_defs.Add(damage);
        int ErrorCount() => TestSkillDefinitionProjection.ValidateSyntheticCombatProfileFixture(combat, "test_rear").Count;
        _test.Eq(ErrorCount(), 0, "最小合法背面攻击profile");
        rear.maximum_height_delta = -1;
        _test.True(ErrorCount() > 0, "拒绝负高差"); rear.maximum_height_delta = 1;
        combat.effect_defs.Add(damage);
        _test.True(ErrorCount() > 0, "拒绝同等级多段基础攻击"); combat.effect_defs.RemoveAt(1);
        damage.min_skill_level = 1;
        _test.True(ErrorCount() > 0, "拒绝等级效果空窗"); damage.min_skill_level = 0;
        combat.attack_resolution_mode = "force_hit_no_crit";
        _test.True(ErrorCount() > 0, "拒绝绕过真实攻击检定"); combat.attack_resolution_mode = "auto";
        combat.unit_target_resolution_mode = "ordered_slots";
        _test.True(ErrorCount() > 0, "拒绝绕过落点编排的其他执行路径");
        combat.effect_defs.Clear(); combat.required_weapon_type_ids.Clear(); combat.rear_attack_profile = null;
    }

    private void TestMasteryFacts(SkillDefinition skill)
    {
        BattleUnitState actor = Caster(new(3, 1)), target = Unit("target", "enemy", new(2, 1));
        target.SetFacing(BattleFacing.West);
        using var fixture = Fixture(skill, actor, target);
        using var resolver = new BattleHitResolver();
        AttackCheckInput rear = resolver.BuildSkillAttackCheck(actor, target, skill);
        using var mastery = new BattleSkillMasteryService();
        foreach (int rank in new[] { 1, 2, 3 })
        {
            target.attribute_snapshot.SetValue("fortune_mark_target", rank == 2 ? 1 : 0);
            target.attribute_snapshot.SetValue("boss_target", rank == 3 ? 1 : 0);
            mastery.Clear();
            var result = new AttackEffectResolutionResult { AttackSuccess = true, AttackCheck = rear, ShieldAbsorbed = 5 };
            mastery.RecordTargetResult(actor, target, skill, result);
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), rank, "护盾吸收按目标等级计熟练度 " + rank);
        }
        target.attribute_snapshot.SetValue("boss_target", 0);
        foreach (string kind in new[] { "miss", "zero", "front", "side" })
        {
            mastery.Clear();
            target.SetFacing(kind == "side" ? BattleFacing.North : BattleFacing.East);
            var result = new AttackEffectResolutionResult { AttackSuccess = kind != "miss", AttackCheck = resolver.BuildSkillAttackCheck(actor, target, skill), Damage = kind is "zero" or "miss" ? 0 : 5 };
            mastery.RecordTargetResult(actor, target, skill, result);
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), kind is "front" or "side" ? 1 : 0, kind + " 按实际伤害奖励，不要求背击");
        }
    }

    private static BattleTestFixture Fixture(SkillDefinition skill, BattleUnitState actor, params BattleUnitState[] targets)
    {
        var fixture = BattleTestFixture.CreateFlatBattle("shadow_strike", new(8, 8), new[] { actor }, targets);
        fixture.Runtime.setup(skill_definitions: new Dictionary<StringName, SkillDefinition> { [SkillId] = skill });
        fixture.Runtime.SetupStateForTests(fixture.State);
        return fixture;
    }

    private static BattleUnitState Unit(string id, string faction, Vector2I coord)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, faction, coord, 2, 100);
        unit.attribute_snapshot.SetValue("armor_class", 15);
        unit.attribute_snapshot.SetValue("stamina_max", 100); unit.SetCurrentStamina(100);
        return unit;
    }
    private static BattleUnitState Caster(Vector2I coord)
    {
        BattleUnitState actor = Unit("actor", "player", coord);
        actor.source_member_id = "member";
        actor.AddKnownActiveSkill(SkillId); actor.SetKnownSkillLevelTyped(SkillId, 0, preserveZero: true);
        actor.attribute_snapshot.SetValue("base_attack_bonus", 5); actor.attribute_snapshot.SetValue("attack_bonus", 5);
        ApplyWeapon(actor, "dagger");
        return actor;
    }
    private static void ApplyWeapon(BattleUnitState actor, string type, int flatBonus = 0) => actor.ApplyWeaponProjectionTyped(new WeaponProjection
    {
        weapon_profile_kind = "equipped", weapon_item_id = "test_weapon", weapon_profile_type_id = type,
        weapon_range_type = "melee", weapon_family = "sword", weapon_current_grip = "one_handed", weapon_attack_range = 1,
        weapon_one_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6, flat_bonus = flatBonus },
        weapon_two_handed_dice = new WeaponDice(), weapon_physical_damage_tag = "physical_slash",
    });
    private static BattleCommand Command(BattleUnitState actor, BattleUnitState target) => new()
    {
        CommandKind = BattleCommandKind.Skill, unit_id = actor.unit_id, skill_id = SkillId,
        skill_entry_id = BattleSkillEntryIds.KnownSkill(SkillId), target_unit_id = target.unit_id, target_coord = target.GetAnchorCoord(),
    };
    private sealed class TrackingHitResolver : BattleHitResolver
    {
        internal bool Miss, Called;
        internal Vector2I SourceCoord;
        internal AttackCheckInput Check;
        public override AttackResolutionMetadata ResolveAttackMetadata(BattleUnitState source, BattleUnitState target,
            AttackCheckInput check, AttackContext context)
        {
            Called = true; SourceCoord = source.GetAnchorCoord(); Check = check;
            context.AttackRollOverride = Miss ? 1 : 15;
            return base.ResolveAttackMetadata(source, target, check, context);
        }
    }
    private sealed class MasteryGatewayStub : IBattleRuntimeCharacterGateway
    {
        internal List<CharacterMasteryChangeFact> Grants { get; } = new();
        public PartyState GetPartyState() => null;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsTyped() => new Dictionary<StringName, ItemDefinition>();
        public bool HasItemDefCatalog() => false;
        public ItemDefinition GetItemDef(StringName itemId) => null;
        public PartyMemberState GetMemberState(StringName memberId) => null;
        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(StringName memberId, EquipmentState equipmentView) => null;
        public WeaponProjection GetMemberWeaponProjectionForEquipmentViewTyped(StringName memberId, EquipmentState equipmentView) => new();
        public BattleEffectiveTraitProjection BuildEffectiveTraitProjectionForEquipmentView(StringName memberId, EquipmentState equipmentView) => BattleEffectiveTraitProjection.Empty;
        public PassiveSourceContext BuildPassiveSourceContext(StringName memberId, UnitProgress progressionState) => null;
        public CharacterProgressionDelta PromoteProfession(StringName memberId, StringName professionId, PromotionCommitRequest selection) => new() { member_id = memberId };
        public BattleResourceCommitResult CommitBattleResources(StringName memberId, int currentHp, int currentMp, int currentAura) => BattleResourceCommitResult.Success(memberId);
        public ContingencyConsumedCommitResult ValidateContingencyConsumedSetups(StringName memberId, IReadOnlyCollection<StringName> consumedSetupIds) => ContingencyConsumedCommitResult.Success(memberId, consumedSetupIds?.Count ?? 0);
        public ContingencyConsumedCommitResult CommitContingencyConsumedSetups(StringName memberId, IReadOnlyCollection<StringName> consumedSetupIds) => ContingencyConsumedCommitResult.Success(memberId, consumedSetupIds?.Count ?? 0);
        public void CommitBattleDeath(StringName memberId) { }
        public int FlushAfterBattle() => (int)Error.Ok;
        public CharacterProgressionDelta GrantBattleMastery(StringName memberId, StringName skillId, int amount) => RecordGrant(memberId, skillId, amount, "battle");
        public CharacterProgressionDelta GrantSkillMasteryFromSource(StringName memberId, StringName skillId, int amount, StringName sourceType, string sourceLabel, string reasonText, bool emitAchievementEvent) => RecordGrant(memberId, skillId, amount, sourceType);
        public IReadOnlyList<StringName> RecordAchievementEvent(StringName memberId, StringName eventType, int amount) => Array.Empty<StringName>();
        public IReadOnlyList<StringName> RecordAchievementEvent(StringName memberId, StringName eventType, int amount, StringName subjectId, Godot.Collections.Dictionary meta) => Array.Empty<StringName>();
        public PendingCharacterReward BuildPendingSkillMasteryReward(StringName memberId, StringName sourceType, string sourceLabel, IEnumerable<PendingCharacterRewardEntry> entryOptions, string summaryText) => null;

        private CharacterProgressionDelta RecordGrant(StringName memberId, StringName skillId, int amount, StringName sourceType)
        {
            var change = new CharacterMasteryChangeFact(skillId, skillId.ToString(), amount, sourceType, sourceType.ToString(), "");
            Grants.Add(change);
            var delta = new CharacterProgressionDelta { member_id = memberId };
            delta.AddMasteryChange(change);
            return delta;
        }
    }
}
