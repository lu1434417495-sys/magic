using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

// 灰烬之环正式十件投影与 spell modifier 的 canonical 命令集成回归。
public partial class run_flame_mage_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName FireballId = "mage_fireball";
    private static readonly StringName SoulCageId = "mage_soul_cage";
    private static readonly StringName AshBottleId = "equipment_flame_mage_ash_bottle";
    private static readonly StringName BurningRingModifierId = "flame_ring_1_optional";
    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_flame_mage_head", "head"),
        ("armor_flame_mage_body", "body"),
        ("armor_flame_mage_hands", "hands"),
        ("armor_flame_mage_feet", "feet"),
        ("acc_flame_mage_cloak_4", "cloak"),
        ("acc_flame_mage_necklace_4", "necklace"),
        ("acc_flame_mage_ring_1_4", "ring_1"),
        ("acc_flame_mage_ring_2_4", "ring_2"),
        ("acc_flame_mage_trinket_4", "special_trinket"),
        ("acc_flame_mage_badge_4", "badge"),
    };
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestFormalProjectionAndDamageProfile();
            TestCanonicalAttackChecksConsumeSpellBonuses();
            TestCanonicalFireballReadinessAndRefund();
            TestDiscountIsUsedByAffordabilityGate();
            TestCastingReductionQuotesCommitAndInterrupt();
            TestBurningRingCommandTransaction();
            TestEquipmentBottleIsIsolated();
            TestCommittedPendingCastKeepsSnapshotButCannotRenewAfterUnequip();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Flame Mage set regression"));
    }

    private void TestCanonicalAttackChecksConsumeSpellBonuses()
    {
        using FlameFixture fixture = FlameFixture.Build();
        BattleUnitState caster = fixture.BuildSetUnit("attack_checks", level: 0);
        PrimeCaster(caster, mp: 500);
        BattleUnitState enemy = Enemy("attack_check_enemy", new Vector2I(3, 3), 500);
        BattleState state = fixture.SetupBattle("flame_attack_checks", caster, enemy);
        SkillDefinition fireAttack = BuildAttackProbe(
            "test_flame_attack_check_fire",
            "fire"
        );
        SkillDefinition ordinaryAttack = fixture.Skills[SoulCageId];
        SkillDefinition equipmentInternal = fixture.Skills[AshBottleId];

        int fireWithSet = BuildAttackCheck(
            fixture,
            state,
            caster,
            enemy,
            fireAttack
        ).SituationalAttackBonus;
        int ordinaryWithSet = BuildAttackCheck(
            fixture,
            state,
            caster,
            enemy,
            ordinaryAttack
        ).SituationalAttackBonus;
        int internalWithSet = BuildAttackCheck(
            fixture,
            state,
            caster,
            enemy,
            equipmentInternal
        ).SituationalAttackBonus;

        foreach ((StringName _, StringName slot) in Members)
            caster.GetEquipmentView().PopEquippedInstance(slot);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(caster);

        int fireWithoutSet = BuildAttackCheck(
            fixture,
            state,
            caster,
            enemy,
            fireAttack
        ).SituationalAttackBonus;
        int ordinaryWithoutSet = BuildAttackCheck(
            fixture,
            state,
            caster,
            enemy,
            ordinaryAttack
        ).SituationalAttackBonus;
        int internalWithoutSet = BuildAttackCheck(
            fixture,
            state,
            caster,
            enemy,
            equipmentInternal
        ).SituationalAttackBonus;

        _test.Eq(fireWithSet - fireWithoutSet, 4,
            "canonical fire spell AttackCheck must receive the formal +4 set bonus.");
        _test.Eq(ordinaryWithSet - ordinaryWithoutSet, 3,
            "canonical non-fire spell AttackCheck must receive the formal +3 set bonus.");
        _test.Eq(internalWithSet - internalWithoutSet, 0,
            "equipment-internal skills must not receive normal-spell AttackCheck bonuses.");
    }

    private void TestFormalProjectionAndDamageProfile()
    {
        using FlameFixture fixture = FlameFixture.Build();
        BattleUnitState caster = fixture.BuildSetUnit("profile", level: 0);
        GearSetActivationSummary set = GearSetEvaluationService
            .Evaluate(caster.GetEquipmentView(), fixture.Items, fixture.GearSets)
            .ActiveSets.Single(summary => summary.GearSetId == "flame_mage_set");
        _test.Eq(set.EquippedPieceCount, 10, "正式十实例应投影为十件套。");
        _test.True(set.Thresholds.All(threshold => threshold.IsActive), "3/6/9/10 四档应全部激活。");
        _test.Eq(caster.GetEquipmentView().GetEquippedCount(), 10, "战斗单位应保留十个正式装备实例。");

        SkillDefinition fireball = fixture.Skills[FireballId];
        BattleEquipmentSpellCast fire = BattleEquipmentSpellRules.Capture(
            fixture.Runtime._equipment_ability_runtime_service,
            caster,
            fireball
        );
        _test.True(fire.IsSpell && fire.IsDirectSpell && fire.Tags.Contains("fire"), "生产火球应被识别为直接火法。");
        _test.Eq(fire.DamageBonus("fire"), 50, "满套火焰伤害倍率应取最高+50%。");
        _test.Eq(fire.MpCost(100), 80, "满套火球报价应为80 MP。");
        CombatEffectDefinition fireEffect = fireball.CombatProfile.EffectDefinitions.Single(effect => effect.MinSkillLevel <= 0 && effect.MaxSkillLevel == 0 && effect.EffectType == "damage");
        _test.Eq(fire.SaveBonus(fireEffect), 3, "满套火焰动态伤害DC应为+3。");
        _test.Eq(SumAttackBonus(fire, "fire"), 4, "满套火法命中应为+4。");
        _test.Eq(SumMainFlat(fire, "fire"), 6, "护腕与燃烧戒指固定火伤应累计+6。");
        _test.True(fire.Sources.Any(source => source.Modifier.MainDamageDiceCount == 1 && source.Modifier.MainDamageDiceSides == 4), "焰冠1D4应进入正式施法 profile。");

        SkillDefinition nonFire = fixture.Skills["mage_arcane_missile"];
        BattleEquipmentSpellCast ordinary = BattleEquipmentSpellRules.Capture(
            fixture.Runtime._equipment_ability_runtime_service,
            caster,
            nonFire
        );
        _test.Eq(ordinary.DamageBonus("force"), 20, "满套非火法术伤害应为+20%。");
        int ordinaryBaseCost = nonFire.CombatProfile.MpCost;
        int ordinaryExpectedCost = ordinaryBaseCost <= 0 ? 0 : Math.Max(1, (ordinaryBaseCost * 90 + 99) / 100);
        _test.Eq(ordinary.MpCost(ordinaryBaseCost), ordinaryExpectedCost, "非火法术应按10%减耗向上取整。");
        _test.Eq(SumAttackBonus(ordinary, "force"), 3, "普通法术命中应为+3。");
    }

    private void TestCanonicalFireballReadinessAndRefund()
    {
        using FlameFixture fixture = FlameFixture.Build();
        BattleUnitState caster = fixture.BuildSetUnit("chain", level: 3);
        PrimeCaster(caster, mp: 500);
        BattleUnitState first = Enemy("chain_first", new Vector2I(4, 3), 1200);
        BattleUnitState second = Enemy("chain_second", new Vector2I(4, 4), 1200);
        BattleState state = fixture.SetupBattle("flame_chain", caster, first, second);
        SkillDefinition fireball = fixture.Skills[FireballId];
        BattleEquipmentSpellCast profile = BattleEquipmentSpellRules.Capture(
            fixture.Runtime._equipment_ability_runtime_service, caster, fireball
        );
        BattleEquipmentSpellSource followup = profile.Sources.Single(source => source.Modifier.FollowupDamageDiceCount > 0);
        BattleEquipmentSpellSource refund = profile.Sources.Single(source => source.Modifier.RefundPaidMpPercent > 0);

        int previousHp = first.GetCurrentHp();
        int previousMp = caster.GetCurrentMp();
        int[] castTimes = { 0, 60, 120, 240, 360 };
        for (int castIndex = 0; castIndex < castTimes.Length; castIndex++)
        {
            state.timeline.current_tu = castTimes[castIndex];
            ResetActivation(caster, state);
            BattlePreview preview = fixture.Runtime.PreviewCommand(FireballCommand(caster, first.GetAnchorCoord()));
            _test.True(preview?.allowed == true, $"第{castIndex + 1}次火球预览应允许。");
            _test.Eq(preview.DamagePreviewTyped?.MaxDamage ?? 0, castIndex == 1 || castIndex == 2 ? 87 : 69, "HUD原始伤害上限必须包含本次倍率、主附伤与余烬。");
            BattleEventBatch batch = fixture.Runtime.IssueCommand(FireballCommand(caster, first.GetAnchorCoord()));
            if (!preview.allowed || previousHp - first.GetCurrentHp() != (castIndex == 1 || castIndex == 2 ? 87 : 69)) GD.Print($"flame cast={castIndex},level={caster.GetKnownSkillLevelTyped(FireballId)},phase={state.phase},preview={string.Join(" | ",preview.LogLinesTyped)},batch={string.Join(" | ",batch.LogLinesTyped)}");
            int dealt = previousHp - first.GetCurrentHp();
            _test.Eq(fixture.Resolver.LastOrigin, BattleDamageOriginKind.MainDirectEffect, "即时地面技能单位原生段必须标为主直接伤害。");
            if (castIndex == 0 || castIndex >= 3)
                _test.Eq(dealt, 69, "无准备或120TU到期后的6D6火球取得固定+6、1D4与50%倍率，不得自用新余烬。");
            else
                _test.Eq(dealt, 87, "后续火球应消费既有每目标2D6余烬并在完成后续接。");
            int expectedSpend = castIndex == 0 || castIndex == 2 || castIndex == 3 ? 68 : 80;
            _test.Eq(previousMp - caster.GetCurrentMp(), expectedSpend, $"第{castIndex + 1}次双敌火球的实付/退款不符。");
            _test.True(caster.GetPerBattleChargeTyped(followup.StateKey("followup")) > state.timeline.current_tu, "合格火球完成后应续接120 TU余烬。");
            if (castIndex == 0)
            {
                BattleStatusSourceIdentity identity = BattleStatusSourceIdentity.Skill(
                    caster.unit_id,
                    FireballId
                );
                BattleStatusSourceContributionState contribution = first
                    .GetStatusEffect("burning")
                    ?.GetSourceContributionTyped(identity);
                _test.Eq(contribution?.SpellDamagePercentBonus ?? -1, 50,
                    "production fireball must freeze the full-set multiplier into its burning source.");
                _test.True(contribution?.SpellIgnoreHalfResistance == true,
                    "production fireball must freeze half-resistance bypass into its burning source.");
            }
            previousHp = first.GetCurrentHp();
            previousMp = caster.GetCurrentMp();
        }
        _test.Eq(caster.GetPerBattleChargeTyped(refund.StateKey("refund_uses")), 3, "群体回蓝每战最多消费三次。");
        _test.Eq(caster.GetPerBattleChargeTyped(refund.StateKey("refund_cooldown")), 360, "第三次回蓝应写入120 TU冷却到360；第四次不得刷新。");
    }

    private void TestCastingReductionQuotesCommitAndInterrupt()
    {
        using FlameFixture fixture = FlameFixture.Build(includeCastingProbes: true);
        BattleUnitState caster = fixture.BuildSetUnit("casting_reduction", level: 0);
        PrimeCaster(caster, mp: 500);
        caster.AddKnownActiveSkill(FlameFixture.FifteenTuProbeId);
        caster.AddKnownActiveSkill(FlameFixture.FiveTuProbeId);
        BattleUnitState enemy = Enemy("casting_reduction_enemy", new Vector2I(4, 3), 1000);
        BattleState state = fixture.SetupBattle("flame_casting_reduction", caster, enemy);
        SkillDefinition fireball = fixture.Skills[FireballId];
        SkillDefinition fifteen = fixture.Skills[FlameFixture.FifteenTuProbeId];
        SkillDefinition five = fixture.Skills[FlameFixture.FiveTuProbeId];
        BattleEquipmentSpellCast profile = BattleEquipmentSpellRules.Capture(
            fixture.Runtime._equipment_ability_runtime_service,
            caster,
            fireball
        );
        BattleEquipmentSpellSource acceleration = profile.Sources.Single(
            source => source.Modifier.NextCastReductionTu > 0
        );
        BattleEquipmentSpellSource followup = profile.Sources.Single(
            source => source.Modifier.FollowupDamageDiceCount > 0
        );
        BattleEquipmentSpellSource refund = profile.Sources.Single(
            source => source.Modifier.RefundPaidMpPercent > 0
        );

        fixture.Runtime.IssueCommand(FireballCommand(caster, enemy.GetAnchorCoord()));
        _test.Eq(
            BattleEquipmentSpellOptionRules.QueryCastingReductionTu(
                fixture.Runtime._equipment_ability_runtime_service,
                caster,
                fifteen,
                null,
                state.timeline.current_tu
            ),
            10,
            "HUD casting quote must expose the armed 10 TU reduction."
        );

        ResetActivation(caster, state);
        fixture.Runtime.IssueCommand(
            GroundKnownCommand(caster, FlameFixture.FifteenTuProbeId, enemy.GetAnchorCoord())
        );
        _test.Eq(caster.pending_cast?.BaseCastingTimeTu ?? -1, 5,
            "a 15 TU spell must commit as a 5 TU pending cast.");
        _test.Eq(caster.GetPerBattleChargeTyped(acceleration.StateKey("casting")), 0,
            "positive casting reduction must be consumed at commit.");
        ConfirmFacingIfNeeded(fixture.Runtime, state, caster);
        fixture.Runtime.IssueCommand(CancelCastCommand(caster));
        _test.False(caster.HasPendingCast(), "manual interruption must clear the reduced pending cast.");
        _test.Eq(caster.GetPerBattleChargeTyped(acceleration.StateKey("casting")), 0,
            "an interrupted cast must not renew acceleration readiness.");
        _test.Eq(caster.GetPerBattleChargeTyped(followup.StateKey("followup")), 0,
            "an interrupted cast must not renew ember readiness.");
        _test.Eq(caster.GetPerBattleChargeTyped(refund.StateKey("refund_uses")), 0,
            "an interrupted cast must not consume a refund use.");

        ResetActivation(caster, state);
        fixture.Runtime.IssueCommand(FireballCommand(caster, enemy.GetAnchorCoord()));
        ResetActivation(caster, state);
        fixture.Runtime.IssueCommand(
            GroundKnownCommand(caster, FlameFixture.FiveTuProbeId, enemy.GetAnchorCoord())
        );
        _test.Eq(caster.pending_cast?.BaseCastingTimeTu ?? -1, 1,
            "a 5 TU spell must respect the minimum 1 TU casting floor.");
        _test.Eq(caster.GetPerBattleChargeTyped(acceleration.StateKey("casting")), 0,
            "the minimum-floor cast must consume the same readiness.");
        ConfirmFacingIfNeeded(fixture.Runtime, state, caster);
        fixture.Runtime.IssueCommand(CancelCastCommand(caster));
    }

    private void TestBurningRingCommandTransaction()
    {
        using FlameFixture fixture = FlameFixture.Build(includeCastingProbes: true);
        BattleUnitState caster = fixture.BuildSetUnit("burning_ring", level: 3);
        PrimeCaster(caster, mp: 500);
        caster.AddKnownActiveSkill(FlameFixture.FifteenTuProbeId);
        BattleUnitState first = Enemy("burning_ring_first", new Vector2I(4, 3), 1000);
        BattleUnitState second = Enemy("burning_ring_second", new Vector2I(4, 4), 1000);
        BattleState state = fixture.SetupBattle("flame_burning_ring", caster, first, second);
        SkillDefinition fireball = fixture.Skills[FireballId];
        BattleCommand firstCommand = FireballCommand(caster, first.GetAnchorCoord());
        firstCommand.equipment_spell_modifier_id = BurningRingModifierId;

        BattlePreview previewOne = fixture.Runtime.PreviewCommand(firstCommand);
        BattlePreview previewTwo = fixture.Runtime.PreviewCommand(firstCommand);
        _test.True(previewOne?.allowed == true && previewTwo?.allowed == true,
            "repeated selected-ring previews must remain legal before commit.");
        _test.Eq(previewOne?.DamagePreviewTyped?.MaxDamage ?? 0, 78,
            "selected burning ring must add one 1D6 package to the first target preview.");
        _test.Eq(RemainingBurningRingUses(fixture, caster, fireball), 3,
            "preview must not consume a daily burning-ring use.");

        int firstHp = first.GetCurrentHp();
        int secondHp = second.GetCurrentHp();
        fixture.Runtime.IssueCommand(firstCommand);
        _test.Eq(firstHp - first.GetCurrentHp(), 78,
            "the first AOE target must receive one selected-ring 1D6 package.");
        _test.Eq(secondHp - second.GetCurrentHp(), 78,
            "the second AOE target must independently receive one selected-ring 1D6 package.");
        _test.Eq(RemainingBurningRingUses(fixture, caster, fireball), 2,
            "a multi-target command must consume exactly one daily use.");

        ResetActivation(caster, state);
        BattleCommand pendingCommand = GroundKnownCommand(
            caster,
            FlameFixture.FifteenTuProbeId,
            first.GetAnchorCoord()
        );
        pendingCommand.equipment_spell_modifier_id = BurningRingModifierId;
        fixture.Runtime.IssueCommand(pendingCommand);
        _test.True(caster.HasPendingCast(),
            "the selected option must commit with a positive casting-time spell.");
        _test.Eq(RemainingBurningRingUses(fixture, caster, fireball), 1,
            "pending-cast commit must consume its daily use immediately.");
        ConfirmFacingIfNeeded(fixture.Runtime, state, caster);
        fixture.Runtime.IssueCommand(CancelCastCommand(caster));
        _test.Eq(RemainingBurningRingUses(fixture, caster, fireball), 1,
            "interrupting an already committed spell must not refund the daily use.");

        ResetActivation(caster, state);
        BattleCommand thirdCommand = FireballCommand(caster, first.GetAnchorCoord());
        thirdCommand.equipment_spell_modifier_id = BurningRingModifierId;
        fixture.Runtime.IssueCommand(thirdCommand);
        _test.Eq(RemainingBurningRingUses(fixture, caster, fireball), 0,
            "the third committed command must exhaust the daily budget.");

        ResetActivation(caster, state);
        BattleCommand exhausted = FireballCommand(caster, first.GetAnchorCoord());
        exhausted.equipment_spell_modifier_id = BurningRingModifierId;
        int apBefore = caster.GetCurrentAp();
        int mpBefore = caster.GetCurrentMp();
        BattlePreview exhaustedPreview = fixture.Runtime.PreviewCommand(exhausted);
        fixture.Runtime.IssueCommand(exhausted);
        _test.False(exhaustedPreview?.allowed == true,
            "the fourth selected command must be rejected in preview.");
        _test.Eq(caster.GetCurrentAp(), apBefore,
            "an exhausted selected option must reject before AP payment.");
        _test.Eq(caster.GetCurrentMp(), mpBefore,
            "an exhausted selected option must reject before MP payment.");
    }

    private void TestDiscountIsUsedByAffordabilityGate()
    {
        using FlameFixture fixture = FlameFixture.Build();
        BattleUnitState caster = fixture.BuildSetUnit("afford", level: 0);
        PrimeCaster(caster, mp: 80);
        BattleUnitState enemy = Enemy("afford_enemy", new Vector2I(4, 3), 500);
        BattleState state = fixture.SetupBattle("flame_afford", caster, enemy);
        SkillDefinition fireball = fixture.Skills[FireballId];
        _test.Eq(fixture.Runtime._skill_turn_resolver.GetEffectiveSkillResourceCosts(caster, fireball).MpCost, 80, "正式报价应在可用性门禁前降到80 MP。");
        BattlePreview preview = fixture.Runtime.PreviewCommand(FireballCommand(caster, enemy.GetAnchorCoord()));
        _test.True(preview?.allowed == true, "仅有80 MP时原价100不足，但折后火球应可提交。");
        int hpBefore = enemy.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(FireballCommand(caster, enemy.GetAnchorCoord()));
        if (!preview.allowed || enemy.GetCurrentHp() == hpBefore) GD.Print($"flame afford preview={string.Join(" | ",preview.LogLinesTyped)},batch={string.Join(" | ",batch.LogLinesTyped)}");
        _test.Eq(caster.GetCurrentMp(), 0, "提交应扣折后80 MP。");
        _test.True(enemy.GetCurrentHp() < hpBefore, "折后可提交火球应真实结算伤害。");
    }

    private void TestEquipmentBottleIsIsolated()
    {
        using FlameFixture fixture = FlameFixture.Build();
        BattleUnitState caster = fixture.BuildSetUnit("bottle", level: 0);
        PrimeCaster(caster, mp: 200);
        BattleUnitState enemy = Enemy("bottle_enemy", new Vector2I(4, 3), 500);
        BattleState state = fixture.SetupBattle("flame_bottle", caster, enemy);
        BattleAvailableSkillEntry entry = FindEquipmentSkill(fixture, caster, state, AshBottleId);
        _test.True(entry?.IsSelectable == true, "十件套应提供每日一次灰烬之瓶入口。");
        if (entry == null) return;
        int hpBefore = enemy.GetCurrentHp();
        BattleEventBatch batch = fixture.Runtime.IssueCommand(GroundEquipmentCommand(caster, entry, enemy.GetAnchorCoord()));
        if (hpBefore - enemy.GetCurrentHp() != 30) GD.Print($"flame bottle batch={string.Join(" | ",batch.LogLinesTyped)}");
        _test.Eq(hpBefore - enemy.GetCurrentHp(), 30, "装备瓶应保持裸3D10，不取得固定伤害、骰或50%倍率。");
        _test.Eq(caster.GetCurrentMp(), 200, "装备瓶应保持0 MP。");
        _test.Eq(fixture.Resolver.LastOrigin, BattleDamageOriginKind.EquipmentTriggeredSkill, "装备主动入口必须保持装备技能origin，禁止触发原生主段增益。");
        BattleEquipmentSpellCast nextFireball = BattleEquipmentSpellRules.Capture(
            fixture.Runtime._equipment_ability_runtime_service, caster, fixture.Skills[FireballId]
        );
        _test.Eq(nextFireball.ReadySources.Count, 0, "装备内部瓶技能不得生成余烬。");
        BattleEquipmentSpellSource refund = nextFireball.Sources.Single(source => source.Modifier.RefundPaidMpPercent > 0);
        _test.Eq(caster.GetPerBattleChargeTyped(refund.StateKey("refund_uses")), 0, "装备内部瓶技能不得消费回蓝次数。");
    }

    private void TestCommittedPendingCastKeepsSnapshotButCannotRenewAfterUnequip()
    {
        using FlameFixture fixture = FlameFixture.Build(includePendingProbe: true);
        BattleUnitState caster = fixture.BuildSetUnit("pending", level: 0);
        PrimeCaster(caster, mp: 200);
        BattleUnitState enemy = Enemy("pending_enemy", new Vector2I(4, 3), 500);
        BattleState state = fixture.SetupBattle("flame_pending", caster, enemy);
        // Keep this probe's HP below the real equipment projection cap. Otherwise the
        // artificial PrimeCaster 500 HP is clamped during unequip and correctly prompts
        // the unrelated pending-cast HP-loss maintenance check.
        caster.SetCurrentHp(1);
        caster.AddKnownActiveSkill(FlameFixture.PendingProbeId);
        BattleCommand command = GroundKnownCommand(caster, FlameFixture.PendingProbeId, enemy.GetAnchorCoord());
        BattleEventBatch batch = fixture.Runtime.IssueCommand(command);
        if (!caster.HasPendingCast()) GD.Print($"flame pending start={string.Join(" | ",batch.LogLinesTyped)}");
        _test.True(caster.HasPendingCast(), "10 TU火法应通过正式命令建立 pending cast。");
        _test.Eq(caster.pending_cast?.CostTransaction?.EquipmentSpellCast?.DamageBonus("fire") ?? -1, 50, "已提交 pending 应冻结满套50%火伤快照。");

        foreach (StringName slot in new StringName[] { "badge", "special_trinket", "ring_2", "ring_1", "necklace" })
            caster.GetEquipmentView().PopEquippedInstance(slot);
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(caster);
        BattleEquipmentSpellCast live = BattleEquipmentSpellRules.Capture(
            fixture.Runtime._equipment_ability_runtime_service, caster, fixture.Skills[FlameFixture.PendingProbeId]
        );
        _test.Eq(live.DamageBonus("fire"), 0, "拆到五件后新报价应立即失去6/10件伤害倍率。");
        int hpBefore = enemy.GetCurrentHp();
        BattleEventBatch completed = AdvanceTimelineTu(fixture.Runtime, state, 10);
        if (hpBefore - enemy.GetCurrentHp() != 45) GD.Print($"flame pending finish={string.Join(" | ", completed.LogLinesTyped)}");
        _test.False(caster.HasPendingCast(), "pending 应在10 TU后完成。");
        _test.Eq(fixture.Resolver.LastEffectOrigin, new StringName("player_command"), "读条恢复必须保留原命令origin，不能被调度器timeline origin覆盖。");
        _test.Eq(hpBefore - enemy.GetCurrentHp(), 45, "已提交20点探针仍应按冻结的固定+6、1D4与50%倍率结算。");
        _test.Eq(BattleEquipmentSpellRules.Capture(fixture.Runtime._equipment_ability_runtime_service, caster, fixture.Skills[FlameFixture.PendingProbeId]).ReadySources.Count, 0, "完成时已失去阈值来源，不得续接余烬。");
    }

    private static int SumAttackBonus(BattleEquipmentSpellCast cast, StringName tag) =>
        cast.Sources.Where(source => cast.Applies(source.Modifier, tag)).Sum(source => source.Modifier.AttackBonus);
    private static int SumMainFlat(BattleEquipmentSpellCast cast, StringName tag) =>
        cast.Sources.Where(source => cast.Applies(source.Modifier, tag)).Sum(source => source.Modifier.MainDamageFlatBonus);

    private static SkillDefinition BuildAttackProbe(StringName skillId, StringName damageTag) =>
        TestSkillDefinitionProjection.BuildSkill(
            skillId,
            "Flame attack-check probe",
            tags: new[] { new StringName("magic"), damageTag },
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                skillId,
                effects: new[]
                {
                    TestSkillDefinitionProjection.BuildEffect(
                        "damage",
                        effectTargetTeamFilter: "enemy",
                        damageTag: damageTag,
                        power: 1
                    ),
                },
                targetMode: "unit",
                targetTeamFilter: "enemy",
                attackResolutionMode: "fate_attack"
            )
        );

    private static AttackCheckInput BuildAttackCheck(
        FlameFixture fixture,
        BattleState state,
        BattleUnitState caster,
        BattleUnitState target,
        SkillDefinition skill
    )
    {
        BattleAttackCheckPolicyService policy = fixture.Runtime.GetAttackCheckPolicyService();
        BattleAttackCheckPolicyContext context = policy.BuildSkillDefinitionAttackContext(
            state,
            caster,
            target,
            skill,
            "skill_attack_check",
            "flame_spell_modifier",
            force_hit_no_crit: false
        );
        return policy.BuildAttackCheck(context, 0, 0);
    }

    private static int RemainingBurningRingUses(
        FlameFixture fixture,
        BattleUnitState caster,
        SkillDefinition fireball
    ) => BattleEquipmentSpellOptionRules.Query(
        fixture.Runtime._equipment_ability_runtime_service,
        caster,
        fireball,
        null,
        worldStep: 27
    ).RemainingUses;

    private static void ConfirmFacingIfNeeded(
        BattleRuntimeModule runtime,
        BattleState state,
        BattleUnitState caster
    )
    {
        if (state.PhaseKind != BattlePhaseKind.ChoosingFacing)
            return;
        runtime.IssueCommand(new BattleCommand
        {
            CommandKind = BattleCommandKind.ConfirmFacing,
            unit_id = caster.unit_id,
            Facing = caster.Facing,
        });
    }

    private static BattleCommand CancelCastCommand(BattleUnitState caster) => new()
    {
        CommandKind = BattleCommandKind.CancelCast,
        unit_id = caster.unit_id,
    };

    private static void PrimeCaster(BattleUnitState caster, int mp)
    {
        caster.attribute_snapshot.SetValue(AttributeService.HP_MAX, 500);
        caster.attribute_snapshot.SetValue(AttributeService.MP_MAX, Math.Max(mp, 500));
        caster.attribute_snapshot.SetValue(AttributeService.SPELL_PROFICIENCY_BONUS, 2);
        caster.attribute_snapshot.SetValue("intelligence", 16);
        caster.SetCombatResources(500, mp, 30, 0, 3, 4);
        caster.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Mp));
        caster.AddKnownActiveSkill(FireballId);
    }

    private static BattleUnitState Enemy(StringName id, Vector2I coord, int hp)
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(id, "enemy", coord, currentHp: hp);
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, hp);
        unit.attribute_snapshot.SetValue(
            AttributeService.ARMOR_CLASS,
            AttributeService.BASE_ARMOR_CLASS
        );
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.SetEquipmentView(new EquipmentState());
        return unit;
    }

    private static void ResetActivation(BattleUnitState caster, BattleState state)
    {
        caster.SetCombatResources(caster.GetCurrentHp(), caster.GetCurrentMp(), 30, 0, 3, 4);
        caster.SetCooldownTyped(FireballId, 0);
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = caster.unit_id;
    }

    private static BattleCommand FireballCommand(BattleUnitState caster, Vector2I coord) => GroundKnownCommand(caster, FireballId, coord);
    private static BattleCommand GroundKnownCommand(BattleUnitState caster, StringName skillId, Vector2I coord)
    {
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = caster.unit_id, skill_entry_id = BattleSkillEntryIds.KnownSkill(skillId), skill_id = skillId, target_coord = coord };
        command.AddTargetCoord(coord);
        return command;
    }
    private static BattleCommand GroundEquipmentCommand(BattleUnitState caster, BattleAvailableSkillEntry entry, Vector2I coord)
    {
        var command = new BattleCommand { CommandKind = BattleCommandKind.Skill, unit_id = caster.unit_id, skill_entry_id = entry.EntryRef.SkillEntryId, skill_id = entry.EntryRef.SkillId, target_coord = coord };
        command.AddTargetCoord(coord);
        return command;
    }

    private static BattleAvailableSkillEntry FindEquipmentSkill(FlameFixture fixture, BattleUnitState caster, BattleState state, StringName skillId) =>
        new BattleSkillAvailabilityService(fixture.Skills, fixture.Bindings, fixture.Items)
            .BuildView(new BattleSkillAvailabilityQuery { User = caster, IncludeKnownSkills = false, IncludeEquipmentSkills = true, Consumer = BattleSkillAvailabilityConsumer.ManualSelection, WorldStep = 27, BattleState = state })
            .SkillEntries.FirstOrDefault(entry => entry?.EntryRef.SkillId == skillId);

    private static BattleEventBatch AdvanceTimelineTu(BattleRuntimeModule runtime, BattleState state, int totalTu)
    {
        state.phase = "timeline_running";
        state.active_unit_id = "";
        state.timeline.ready_unit_ids.Clear();
        state.timeline.tu_per_tick = 5;
        foreach (BattleUnitState unit in state.GetUnitsTyped()) unit.SetActionThresholdTyped(1_000_000);
        return runtime.advance(totalTu / 5);
    }

    private sealed class FlameFixture : IDisposable
    {
        internal static readonly StringName PendingProbeId = "test_flame_pending_probe";
        internal static readonly StringName FifteenTuProbeId = "test_flame_casting_probe_15";
        internal static readonly StringName FiveTuProbeId = "test_flame_casting_probe_5";
        private readonly CharacterManagementModule _characters;
        private readonly PartyState _party;
        private bool _disposed;
        private FlameFixture(CharacterManagementModule characters, PartyState party, BattleRuntimeModule runtime, ContentSnapshot snapshot, IReadOnlyDictionary<StringName, SkillDefinition> skills)
        {
            _characters = characters; _party = party; Runtime = runtime; Items = snapshot.Items; GearSets = snapshot.GearSets; Bindings = snapshot.EquipmentAbilityBindings; Skills = skills;
        }
        internal BattleRuntimeModule Runtime { get; }
        internal FailedSaveMaxDamageResolver Resolver => (FailedSaveMaxDamageResolver)Runtime.GetDamageResolver();
        internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
        internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }
        internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }

        internal static FlameFixture Build(
            bool includePendingProbe = false,
            bool includeCastingProbes = false
        )
        {
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            var skills = new Dictionary<StringName, SkillDefinition>(snapshot.Skills);
            if (includePendingProbe) skills[PendingProbeId] = BuildPendingProbe();
            if (includeCastingProbes)
            {
                skills[FifteenTuProbeId] = BuildCastingProbe(FifteenTuProbeId, 15);
                skills[FiveTuProbeId] = BuildCastingProbe(FiveTuProbeId, 5);
            }
            PartyState party = BuildParty();
            var characters = new CharacterManagementModule();
            BattleRuntimeModule runtime = null;
            try
            {
                characters.setup(party, skills, snapshot.Professions, snapshot.Achievements, snapshot.Items, snapshot.Quests, snapshot.Traits, null, new ProgressionIdentityCatalogData(), snapshot.GearSets);
                runtime = new BattleRuntimeModule();
                runtime.setup(characters, skills, item_defs: snapshot.Items, trait_defs: snapshot.Traits, equipment_ability_bindings: snapshot.EquipmentAbilityBindings);
                BattleTestFixture.ConfigureDamageResolverForTests(runtime, new FailedSaveMaxDamageResolver());
                runtime.ConfigureHitResolverForTests(new FixedHitResolver(10));
                return new FlameFixture(characters, party, runtime, snapshot, skills);
            }
            catch { BattleTestFixture.DisposeRuntime(runtime); characters.Dispose(); throw; }
        }

        internal BattleUnitState BuildSetUnit(string label, int level)
        {
            PartyMemberState member = _party.GetMemberState("hero");
            member.equipment_state = BuildEquipment(label);
            IReadOnlyList<BattleUnitState> units = Runtime._unit_factory.BuildAllyUnits(_party, null);
            if (units.Count != 1) throw new InvalidOperationException("Flame fixture must build one ally.");
            BattleUnitState caster = units[0];
            caster.faction_id = "ally";
            caster.AddKnownActiveSkill(FireballId);
            caster.SetKnownSkillLevelTyped(FireballId, level, preserveZero: level == 0);
            caster.SetAnchorCoord(new Vector2I(1, 3));
            return caster;
        }

        internal BattleState SetupBattle(StringName id, BattleUnitState caster, params BattleUnitState[] enemies)
        {
            BattleState state = BattleTestFixture.BuildFlatState(id, new Vector2I(8, 8));
            state.ReplaceEnvironmentSnapshot(BattleEnvironmentSnapshot.FromBattleStartContext(
                new Godot.Collections.Dictionary { ["world_step"] = 27 }));
            BattleTestFixture.InstallUnits(state, new[] { caster }, enemies);
            Runtime.SetupStateForTests(state);
            ResetActivation(caster, state);
            return state;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            BattleTestFixture.DisposeBattleFixture(Runtime, Runtime?.GetState());
            _characters.Dispose();
        }

        private static EquipmentState BuildEquipment(string label)
        {
            var equipment = new EquipmentState();
            foreach ((StringName item, StringName slot) in Members)
                equipment.SetEquippedEntry(slot, item, new[] { slot }, EquipmentInstanceState.CreateInstance(item, $"eq_{label}_{item}"));
            return equipment;
        }
        private static PartyState BuildParty()
        {
            var party = new PartyState();
            party.SetMemberState(new PartyMemberState { member_id = "hero", display_name = "Hero", progression = new UnitProgress { unit_id = "hero", display_name = "Hero" }, equipment_state = new EquipmentState() });
            party.active_member_ids.Add("hero"); party.leader_member_id = "hero"; return party;
        }
        private static SkillDefinition BuildPendingProbe()
        {
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect("damage", effectTargetTeamFilter: "enemy", damageTag: "fire", power: 20);
            return TestSkillDefinitionProjection.BuildSkill(PendingProbeId, "Pending Flame Probe", tags: new[] { new StringName("magic"), new StringName("fire") }, combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(PendingProbeId, effects: new[] { effect }, targetMode: "ground", targetTeamFilter: "enemy", targetSelectionMode: "single_coord", rangeValue: 6, apCost: 1, mpCost: 10, castingTimeTu: 10, attackResolutionMode: "direct_effect", areaPattern: "single"));
        }

        private static SkillDefinition BuildCastingProbe(StringName skillId, int castingTimeTu)
        {
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                effectTargetTeamFilter: "enemy",
                damageTag: "fire",
                power: 20
            );
            return TestSkillDefinitionProjection.BuildSkill(
                skillId,
                $"Casting Probe {castingTimeTu}",
                tags: new[] { new StringName("magic"), new StringName("fire") },
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                    skillId,
                    effects: new[] { effect },
                    targetMode: "ground",
                    targetTeamFilter: "enemy",
                    targetSelectionMode: "single_coord",
                    rangeValue: 6,
                    apCost: 1,
                    mpCost: 10,
                    castingTimeTu: castingTimeTu,
                    attackResolutionMode: "direct_effect",
                    areaPattern: "single"
                )
            );
        }
    }

    private sealed partial class FailedSaveMaxDamageResolver : FixedHitMaxDamageResolver
    {
        internal BattleDamageOriginKind LastOrigin { get; private set; }
        internal StringName LastEffectOrigin { get; private set; } = "";
        internal override AttackEffectResolutionResult ResolveEffects(BattleUnitState source, BattleUnitState target, IEnumerable<CombatEffectDefinition> effects, DamageResolutionContext context)
        {
            LastOrigin = context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown;
            LastEffectOrigin = context?.DamageApplicationHookOrigin?.OriginKind ?? new StringName("");
            return base.ResolveEffects(source, target, effects, (context ?? DamageResolutionContext.Empty()).WithSaveRollOverrides(new[] { 1, 1, 1, 1 }));
        }
    }
}
