using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

// 亡灵收割者套装真实战斗回归。
// 内容：8 件成员 slot/价格/modifier/trait、2/4/6/8 阈值、五技能与次数周期。
// 套装：2 件 negative_energy 半伤 + 对 undead 攻击 +1（与兜帽 +2 同组取最高）；
// 4 件击杀治疗 1D6+意志（clamp）120 TU 冷却，与长袍 1D8+4/戒指 1D8 互斥只结算最高档，
// 残血（目标 HP≤50%）近战主直接段 +1D4 negative_energy；
// 6 件收割标记 180 TU（mirror 治疗倍率 50%）+ 对标记目标攻击 +1，每场 1 次；
// 8 件收割者显形 300 TU（每日 1 次跟锚点长袍走）：残血附伤升 1D8、
// 2 格进入触发恐惧脉冲（120 TU 节流、部署不触发、frightened 免疫无效）。
// 单件：头 +2/抗性；胸 1D8+4 击杀治疗/抗性；手近战 +1D6 negative_energy；
// 戒一生命收割 3/日 + 击杀治疗 1D8；沙漏释放灵魂敌伤/友治双分支 1/日。
// 延期：8 件「死亡之握」（4D10+拉近 2 格）——airborne_pull 为纯控制，
// 技能内容模型禁止与伤害同技能（SkillDefinitionCombatProfileValidator），缺口已记录。
public partial class run_death_reaper_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "death_reaper_set";
    private static readonly StringName HeadItemId = "armor_death_reaper_head";
    private static readonly StringName BodyItemId = "armor_death_reaper_body";
    private static readonly StringName HandsItemId = "armor_death_reaper_hands";
    private static readonly StringName FeetItemId = "armor_death_reaper_feet";
    private static readonly StringName CloakItemId = "acc_death_reaper_cloak_7";
    private static readonly StringName NecklaceItemId = "acc_death_reaper_necklace_7";
    private static readonly StringName RingItemId = "acc_death_reaper_ring_1_7";
    private static readonly StringName TrinketItemId = "acc_death_reaper_trinket_7";

    private static readonly StringName HeadBindingId = "binding.death_reaper.head.death_sight";
    private static readonly StringName BodyHarvestBindingId = "binding.death_reaper.body.soul_harvest";
    private static readonly StringName HandsBindingId = "binding.death_reaper.hands.death_touch";
    private static readonly StringName RingBindingId = "binding.death_reaper.ring_1.soul_drain";
    private static readonly StringName TrinketBindingId = "binding.death_reaper.trinket.soul_release";
    private static readonly StringName GraveWhisperBindingId = "binding.gear_set.death_reaper.2.grave_whisper";
    private static readonly StringName SoulHarvestBindingId = "binding.gear_set.death_reaper.4.soul_harvest";
    private static readonly StringName HarvestMarkBindingId = "binding.gear_set.death_reaper.6.harvest_mark";
    private static readonly StringName ManifestBindingId = "binding.gear_set.death_reaper.8.reaper_manifest";

    private static readonly StringName HarvestMarkSkillId = "gear_set_death_reaper_harvest_mark";
    private static readonly StringName ManifestSkillId = "gear_set_death_reaper_reaper_manifest";
    private static readonly StringName FearPulseSkillId = "gear_set_death_reaper_fear_pulse";
    private static readonly StringName RingDrainSkillId = "equipment_death_reaper_ring_drain";
    private static readonly StringName SoulReleaseSkillId = "equipment_death_reaper_soul_release";

    private static readonly StringName ManifestStatusId = "death_reaper_reaper_manifest";
    private static readonly StringName MarkMirrorStatusId = "death_reaper_harvest_mark_status";
    private static readonly StringName BodyMarkerStatusId = "death_reaper_body_kill_heal_active";
    private static readonly StringName SetMarkerStatusId = "death_reaper_set_kill_heal_active";
    private static readonly StringName FrightenedStatusId = "frightened";
    private static readonly StringName TestSkillId = "test_death_reaper_hit";

    private const int HeadIndex = 0;
    private const int BodyIndex = 1;
    private const int HandsIndex = 2;
    private const int FeetIndex = 3;
    private const int CloakIndex = 4;
    private const int NecklaceIndex = 5;
    private const int RingIndex = 6;
    private const int TrinketIndex = 7;

    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_death_reaper_head", "head"),
        ("armor_death_reaper_body", "body"),
        ("armor_death_reaper_hands", "hands"),
        ("armor_death_reaper_feet", "feet"),
        ("acc_death_reaper_cloak_7", "cloak"),
        ("acc_death_reaper_necklace_7", "necklace"),
        ("acc_death_reaper_ring_1_7", "ring_1"),
        ("acc_death_reaper_trinket_7", "special_trinket"),
    };

    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestContentDefinitions();
            TestPieceCountThresholds();
            TestUndeadAttackBonus();
            TestKillHealGroupSingleSettlement();
            TestKillHealCooldownWindow();
            TestFourPieceKillHealPriorityAndClamp();
            TestHandsAndLowHpBonusDice();
            TestManifestFormAndLowHpUpgrade();
            TestFearAuraEnterRadius();
            TestFearAuraThrottleAndImmunity();
            TestHarvestMark();
            TestRingDrainDaily();
            TestSoulReleaseBranches();
            TestImmuneMatrix();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
        }
        RequestTestExit(_test.Finish("Death Reaper set regression"));
    }

    private void TestContentDefinitions()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        _test.True(
            fixture.GearSets.TryGetValue(SetId, out GearSetDefinition set),
            "真实内容快照应注册亡灵收割者套装。"
        );
        if (set == null)
            return;
        _test.Eq(set.MemberItemIds.Count, 8, "亡灵收割者应有八件成员。");
        for (int index = 0; index < Members.Length; index++)
            _test.Eq(set.MemberItemIds[index], Members[index].ItemId, $"第 {index + 1} 件成员顺序不符。");
        _test.Eq(set.UsageAnchorItemId, BodyItemId, "亡灵收割者应以长袍作为次数锚点。");
        _test.Eq(set.Thresholds.Count, 4, "应声明 2/4/6/8 四个阈值。");
        int[] counts = { 2, 4, 6, 8 };
        for (int index = 0; index < counts.Length; index++)
            _test.Eq(set.Thresholds[index].RequiredPieceCount, counts[index], $"第 {index + 1} 个阈值件数不符。");
        foreach (StringName traitId in new StringName[]
        {
            "gear_set.death_reaper.2.grave_whisper",
            "gear_set.death_reaper.4.soul_harvest",
            "gear_set.death_reaper.6.harvest_mark",
            "gear_set.death_reaper.8.reaper_manifest",
        })
            _test.True(fixture.Traits.ContainsKey(traitId), $"阈值 trait {traitId} 应已注册。");

        AssertItem(fixture, HeadItemId, "head", 16500, 3, ("armor_ac_bonus", 2));
        AssertItem(fixture, BodyItemId, "body", 29000, 3, ("armor_ac_bonus", 4), ("hp_max", 10));
        AssertItem(fixture, HandsItemId, "hands", 12500, -1, ("armor_ac_bonus", 1), ("attack_bonus", 1));
        AssertItem(fixture, FeetItemId, "feet", 12500, -1, ("armor_ac_bonus", 1));
        AssertItem(fixture, CloakItemId, "cloak", 10000, -1);
        AssertItem(fixture, NecklaceItemId, "necklace", 8000, -1, ("intelligence", 1), ("mp_max", 15));
        AssertItem(fixture, RingItemId, "ring_1", 6000, -1, ("attack_bonus", 1), ("mp_max", 5));
        AssertItem(fixture, TrinketItemId, "special_trinket", 7000, -1);
        _test.True(
            ContainsStringName(fixture.Items[BodyItemId].Tags, "world_unique_equipment"),
            "长袍是套装锚点且阈值授予每日动作，应声明 world_unique_equipment。"
        );

        foreach (StringName traitId in new StringName[]
        {
            "equipment.death_reaper.head.negative_energy_resistance",
            "equipment.death_reaper.body.negative_energy_resistance",
            "equipment.death_reaper.cloak.negative_energy_resistance",
        })
        {
            TraitDefinition resistance = fixture.Traits[traitId];
            _test.Eq(resistance.DamageResistanceEntries.Count, 1, $"{traitId} 应声明一条负能抗性。");
            _test.Eq(resistance.DamageResistanceEntries[0].DamageTag, new StringName("negative_energy"), $"{traitId} 应抵抗 negative_energy。");
            _test.Eq(resistance.DamageResistanceEntries[0].MitigationTier, new StringName("half"), $"{traitId} 应为 half。");
        }
        _test.True(
            ContainsStringName(fixture.Items[HeadItemId].TraitIds, "equipment.death_reaper.head.death_sight"),
            "头盔应挂猎亡 trait，否则对 undead 攻击加值绑定不会激活。"
        );
        _test.True(
            fixture.Traits["equipment.death_reaper.body.soul_harvest"].PassiveStatusEffects.Any(
                entry => entry.StatusId == BodyMarkerStatusId
            ),
            "长袍击杀治疗 trait 应携带互斥 marker 被动状态。"
        );
        _test.True(
            fixture.Traits["gear_set.death_reaper.4.soul_harvest"].PassiveStatusEffects.Any(
                entry => entry.StatusId == SetMarkerStatusId
            ),
            "4件阈值 trait 应携带互斥 marker 被动状态。"
        );

        AssertGrant(fixture, HarvestMarkBindingId, HarvestMarkSkillId, EquipmentAbilityUsagePeriodKind.PerBattle, 1);
        AssertGrant(fixture, ManifestBindingId, ManifestSkillId, EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        AssertGrant(fixture, RingBindingId, RingDrainSkillId, EquipmentAbilityUsagePeriodKind.PerWorldDay, 3);
        AssertGrant(fixture, TrinketBindingId, SoulReleaseSkillId, EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        _test.Eq(fixture.Bindings[ManifestBindingId].GrantedActions.Count, 1, "8件绑定只授予收割者显形（死亡之握延期，不得残留授予）。");
        _test.False(fixture.Skills.ContainsKey("gear_set_death_reaper_death_grip"), "死亡之握技能应随缺口延期，不在快照中。");

        AssertSkillCost(fixture, HarvestMarkSkillId, 1);
        AssertSkillCost(fixture, ManifestSkillId, 2);
        AssertSkillCost(fixture, FearPulseSkillId, 0);
        AssertSkillCost(fixture, RingDrainSkillId, 1);
        AssertSkillCost(fixture, SoulReleaseSkillId, 1);
        _test.Eq(fixture.Skills[FearPulseSkillId].CombatProfile.AreaValue, 2, "恐惧脉冲应为自身中心半径 2。");
        _test.Eq(fixture.Skills[FearPulseSkillId].CombatProfile.RangeValue, 0, "恐惧脉冲射程应为 0。");

        // §6.4 save DC 内容合同：全部 caster_spell 效果的 save_dc_source_ability 一律 willpower。
        foreach (KeyValuePair<StringName, SkillDefinition> pair in fixture.Skills)
        {
            if (!pair.Key.ToString().Contains("death_reaper"))
                continue;
            CombatSkillDefinition combat = pair.Value.CombatProfile;
            if (combat == null)
                continue;
            foreach (CombatEffectDefinition effect in combat.EffectDefinitions)
            {
                if (effect.SaveDcModeKind != BattleSaveDcMode.CasterSpell)
                    continue;
                _test.Eq(
                    effect.SaveDcSourceAbility,
                    new StringName("willpower"),
                    $"{pair.Key} 效果的 save_dc_source_ability 必须为 willpower（§6.4 内容合同）。"
                );
            }
        }
        CombatEffectDefinition fearSave = fixture.Skills[FearPulseSkillId].CombatProfile.EffectDefinitions[0];
        _test.Eq(fearSave.SaveAbility, new StringName("willpower"), "恐惧脉冲目标检定轴应为意志。");
        _test.Eq(fearSave.SaveFailureStatusId, FrightenedStatusId, "恐惧脉冲失败应施加 frightened。");
        _test.Eq(fearSave.DurationTu, 60, "恐惧脉冲 frightened 应为 60 TU。");
    }

    private void TestPieceCountThresholds()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        for (int count = 0; count <= Members.Length; count++)
        {
            var equipment = new EquipmentState();
            for (int index = 0; index < count; index++)
            {
                (StringName itemId, StringName slotId) = Members[index];
                equipment.SetEquippedEntry(
                    slotId,
                    itemId,
                    new StringName[] { slotId },
                    EquipmentInstanceState.CreateInstance(itemId, $"eq_count_{count}_{itemId}")
                );
            }
            GearSetEvaluationSnapshot snapshot = GearSetEvaluationService.Evaluate(
                equipment,
                fixture.Items,
                fixture.GearSets
            );
            if (count == 0)
            {
                _test.Eq(snapshot.ActiveSets.Count, 0, "0 件时不应出现激活套装。");
                continue;
            }
            GearSetActivationSummary summary = snapshot.ActiveSets[0];
            _test.Eq(summary.EquippedPieceCount, count, $"{count} 件时计数不符。");
            for (int threshold = 0; threshold < 4; threshold++)
                _test.Eq(
                    summary.Thresholds[threshold].IsActive,
                    count >= counts[threshold],
                    $"{count} 件时阈值 {counts[threshold]} 状态不符。"
                );
            int expectedTraits =
                count >= 8 ? 4 : count >= 6 ? 3 : count >= 4 ? 2 : count >= 2 ? 1 : 0;
            _test.Eq(
                snapshot.DerivedTraitInstances.Count,
                expectedTraits,
                $"{count} 件时派生阈值 trait 数应累计且低档保留。"
            );
        }
    }

    private void TestUndeadAttackBonus()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState headOnly = fixture.BuildSetUnit("sight_head", new[] { HeadIndex });
        PrimeMelee(headOnly, hp: 100, maxHp: 100);
        BattleUnitState undead = BuildEnemyUnit("sight_undead", new Vector2I(4, 3), "undead");
        BattleUnitState beast = BuildEnemyUnit("sight_beast", new Vector2I(3, 4));
        BattleState state = fixture.SetupBattle("death_reaper_sight", headOnly, undead, beast);
        _test.Eq(AttackBonusDelta(fixture, state, headOnly, undead), 2, "单头盔对 undead 应 +2。");
        _test.Eq(AttackBonusDelta(fixture, state, headOnly, beast), 0, "单头盔对非 undead 应为 0。");

        using DeathReaperFixture twoFixture = DeathReaperFixture.Build();
        BattleUnitState twoPiece = twoFixture.BuildSetUnit("sight_two", new[] { CloakIndex, NecklaceIndex });
        PrimeMelee(twoPiece, hp: 100, maxHp: 100);
        BattleUnitState twoUndead = BuildEnemyUnit("sight_two_undead", new Vector2I(4, 3), "undead");
        BattleState twoState = twoFixture.SetupBattle("death_reaper_sight_two", twoPiece, twoUndead);
        _test.Eq(AttackBonusDelta(twoFixture, twoState, twoPiece, twoUndead), 1, "仅 2 件对 undead 应 +1。");

        using DeathReaperFixture fullFixture = DeathReaperFixture.Build();
        BattleUnitState full = fullFixture.BuildSetUnit("sight_full", AllMembers());
        PrimeMelee(full, hp: 100, maxHp: 100);
        BattleUnitState fullUndead = BuildEnemyUnit("sight_full_undead", new Vector2I(4, 3), "undead");
        BattleState fullState = fullFixture.SetupBattle("death_reaper_sight_full", full, fullUndead);
        _test.Eq(
            AttackBonusDelta(fullFixture, fullState, full, fullUndead),
            2,
            "头盔 +2 与 2件 +1 同组取最高，应为 +2 而不是 +3。"
        );
    }

    private void TestKillHealGroupSingleSettlement()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("kill_body_ring", new[] { BodyIndex, RingIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        _test.True(holder.HasStatusEffect(BodyMarkerStatusId), "穿长袍应携带长袍击杀治疗 marker。");
        BattleUnitState enemy = BuildEnemyUnit("kill_target", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("death_reaper_kill", holder, enemy);

        ResolveKillBlow(fixture, holder, enemy, state, hpBefore: 300, hpDamage: 300);
        _test.Eq(holder.GetCurrentHp(), 62, "长袍+戒指一次击杀只应结算最高档 1D8+4=12。");

        using DeathReaperFixture ringFixture = DeathReaperFixture.Build();
        BattleUnitState ringOnly = ringFixture.BuildSetUnit("kill_ring", new[] { RingIndex });
        PrimeMelee(ringOnly, hp: 50, maxHp: 100);
        BattleUnitState ringEnemy = BuildEnemyUnit("kill_ring_target", new Vector2I(4, 3));
        BattleState ringState = ringFixture.SetupBattle("death_reaper_kill_ring", ringOnly, ringEnemy);
        ResolveKillBlow(ringFixture, ringOnly, ringEnemy, ringState, hpBefore: 300, hpDamage: 300);
        _test.Eq(ringOnly.GetCurrentHp(), 58, "仅戒指时应结算 1D8=8。");

        using DeathReaperFixture constructFixture = DeathReaperFixture.Build();
        BattleUnitState constructHolder = constructFixture.BuildSetUnit("kill_construct", new[] { BodyIndex });
        PrimeMelee(constructHolder, hp: 50, maxHp: 100);
        BattleUnitState construct = BuildEnemyUnit("kill_construct_target", new Vector2I(4, 3), "construct");
        BattleState constructState = constructFixture.SetupBattle("death_reaper_kill_construct", constructHolder, construct);
        ResolveKillBlow(constructFixture, constructHolder, construct, constructState, hpBefore: 300, hpDamage: 300);
        _test.Eq(constructHolder.GetCurrentHp(), 50, "构装体击杀不触发击杀治疗。");

        using DeathReaperFixture overFixture = DeathReaperFixture.Build();
        BattleUnitState overHolder = overFixture.BuildSetUnit("kill_over", new[] { BodyIndex });
        PrimeMelee(overHolder, hp: 50, maxHp: 100);
        BattleUnitState overEnemy = BuildEnemyUnit("kill_over_target", new Vector2I(4, 3));
        BattleState overState = overFixture.SetupBattle("death_reaper_kill_over", overHolder, overEnemy);
        ResolveKillBlow(overFixture, overHolder, overEnemy, overState, hpBefore: 10, hpDamage: 400);
        _test.Eq(overHolder.GetCurrentHp(), 62, "过量伤害击杀仍应触发击杀治疗。");

        using DeathReaperFixture woundFixture = DeathReaperFixture.Build();
        BattleUnitState woundHolder = woundFixture.BuildSetUnit("kill_wound", new[] { BodyIndex });
        PrimeMelee(woundHolder, hp: 95, maxHp: 100);
        BattleUnitState woundEnemy = BuildEnemyUnit("kill_wound_target", new Vector2I(4, 3));
        BattleState woundState = woundFixture.SetupBattle("death_reaper_kill_wound", woundHolder, woundEnemy);
        ResolveKillBlow(woundFixture, woundHolder, woundEnemy, woundState, hpBefore: 300, hpDamage: 120);
        _test.Eq(woundHolder.GetCurrentHp(), 95, "非击杀伤害段（hp_damage < hp_before）不触发击杀治疗。");
    }

    private void TestKillHealCooldownWindow()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("kill_cd", new[] { BodyIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        BattleState state = fixture.SetupBattle("death_reaper_kill_cd", holder);
        state.timeline.current_tu = 0;

        ResolveKillBlow(fixture, holder, FreshEnemy(fixture, state, "kill_cd_a", new Vector2I(4, 3)), state, 300, 300);
        _test.Eq(holder.GetCurrentHp(), 62, "TU 0 击杀应结算 1D8+4。");

        state.timeline.current_tu = 119;
        ResolveKillBlow(fixture, holder, FreshEnemy(fixture, state, "kill_cd_b", new Vector2I(4, 4)), state, 300, 300);
        _test.Eq(holder.GetCurrentHp(), 62, "119 TU 时仍在 120 TU 冷却内，不得再次结算。");

        state.timeline.current_tu = 120;
        ResolveKillBlow(fixture, holder, FreshEnemy(fixture, state, "kill_cd_c", new Vector2I(4, 5)), state, 300, 300);
        _test.Eq(holder.GetCurrentHp(), 74, "恰在第 120 TU 边界冷却恢复，应再次结算。");
    }

    private void TestFourPieceKillHealPriorityAndClamp()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("kill_four", new[] { BodyIndex, CloakIndex, NecklaceIndex, RingIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        _test.True(holder.HasStatusEffect(SetMarkerStatusId), "4件阈值应携带套装击杀治疗 marker。");
        _test.True(holder.HasStatusEffect(BodyMarkerStatusId), "长袍 marker 与套装 marker 应共存。");
        BattleUnitState enemy = BuildEnemyUnit("kill_four_target", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("death_reaper_kill_four", holder, enemy);

        ResolveKillBlow(fixture, holder, enemy, state, 300, 300);
        _test.Eq(
            holder.GetCurrentHp(),
            56,
            "4件在场时长袍与戒指应被互斥抑制，只结算 1D6+意志修正（意志 10 修正 0，固定骰 6）。"
        );

        using DeathReaperFixture clampFixture = DeathReaperFixture.Build();
        BattleUnitState clampHolder = clampFixture.BuildSetUnit("kill_clamp", new[] { CloakIndex, NecklaceIndex, RingIndex, FeetIndex });
        PrimeMelee(clampHolder, hp: 50, maxHp: 100);
        clampHolder.attribute_snapshot.SetValue("willpower_modifier", -3);
        BattleUnitState clampEnemy = BuildEnemyUnit("kill_clamp_target", new Vector2I(4, 3));
        BattleState clampState = clampFixture.SetupBattle("death_reaper_kill_clamp", clampHolder, clampEnemy);
        ResolveKillBlow(clampFixture, clampHolder, clampEnemy, clampState, 300, 300);
        _test.Eq(
            clampHolder.GetCurrentHp(),
            56,
            "clamp_attribute_bonus_at_zero：意志修正 -3 应按 0 计，治疗为 1D6=6 而非 3。"
        );

        using DeathReaperFixture willFixture = DeathReaperFixture.Build();
        BattleUnitState willHolder = willFixture.BuildSetUnit("kill_will", new[] { CloakIndex, NecklaceIndex, RingIndex, FeetIndex });
        PrimeMelee(willHolder, hp: 40, maxHp: 100);
        willHolder.attribute_snapshot.SetValue("willpower_modifier", 4);
        BattleUnitState willEnemy = BuildEnemyUnit("kill_will_target", new Vector2I(4, 3));
        BattleState willState = willFixture.SetupBattle("death_reaper_kill_will", willHolder, willEnemy);
        ResolveKillBlow(willFixture, willHolder, willEnemy, willState, 300, 300);
        _test.Eq(
            willHolder.GetCurrentHp(),
            50,
            "意志修正 +4 应加入治疗量：1D6+4=10。"
        );
    }

    private void TestHandsAndLowHpBonusDice()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("dice_hands", new[] { HandsIndex });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemyUnit("dice_hands_target", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("death_reaper_dice_hands", holder, enemy);
        _test.Eq(BonusDiceTotal(fixture, state, holder, enemy), 6, "近战命中应附加 1D6 negative_energy（固定骰 6）。");
        ApplyRangedWeaponProjection(holder);
        _test.Eq(BonusDiceTotal(fixture, state, holder, enemy), 0, "远程武器不得触发亡者之触。");

        using DeathReaperFixture lowFixture = DeathReaperFixture.Build();
        BattleUnitState lowHolder = lowFixture.BuildSetUnit("dice_low", new[] { CloakIndex, NecklaceIndex, FeetIndex, HeadIndex });
        PrimeMelee(lowHolder, hp: 100, maxHp: 100);
        BattleUnitState wounded = BuildEnemyUnit("dice_low_wounded", new Vector2I(4, 3));
        BattleUnitState healthy = BuildEnemyUnit("dice_low_healthy", new Vector2I(3, 4));
        BattleState lowState = lowFixture.SetupBattle("death_reaper_dice_low", lowHolder, wounded, healthy);
        wounded.SetCurrentHp(140);
        _test.Eq(BonusDiceTotal(lowFixture, lowState, lowHolder, wounded), 4, "目标 HP≤50% 时近战应附加 1D4（固定骰 4）。");
        _test.Eq(BonusDiceTotal(lowFixture, lowState, lowHolder, healthy), 0, "目标 HP>50% 时不得附加残血附伤。");
        ApplyRangedWeaponProjection(lowHolder);
        _test.Eq(BonusDiceTotal(lowFixture, lowState, lowHolder, wounded), 0, "远程武器不得触发残血附伤。");
    }

    private void TestManifestFormAndLowHpUpgrade()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("manifest", AllMembers());
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState wounded = BuildEnemyUnit("manifest_wounded", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("death_reaper_manifest", holder, wounded);
        wounded.SetCurrentHp(140);

        _test.Eq(BonusDiceTotal(fixture, state, holder, wounded), 10, "显形前残血附伤应为 1D4，与手套 1D6 合计 10。");
        ApplyStatus(holder, ManifestStatusId, 300);
        _test.Eq(BonusDiceTotal(fixture, state, holder, wounded), 14, "显形形态内残血附伤应升级为 1D8，与手套 1D6 合计 14。");
        holder.EraseStatusEffect(ManifestStatusId);
        _test.Eq(BonusDiceTotal(fixture, state, holder, wounded), 10, "形态结束后应回落为 1D4（合计 10）。");

        using DeathReaperFixture ledgerFixture = DeathReaperFixture.Build();
        BattleUnitState ledgerHolder = ledgerFixture.BuildSetUnit("manifest_ledger", AllMembers());
        PrimeMelee(ledgerHolder, hp: 100, maxHp: 100);
        BattleState ledgerState = ledgerFixture.SetupBattle("death_reaper_manifest_ledger", ledgerHolder);
        BattleAvailableSkillEntry entry = FindEntry(ledgerFixture, ledgerHolder, ledgerState, ManifestSkillId, ManifestBindingId);
        _test.True(entry?.IsSelectable == true, "收割者显形应可用。");
        if (entry == null)
            return;
        IssueSkill(ledgerFixture, ledgerHolder, ledgerHolder, entry, ManifestSkillId, ledgerState);
        _test.Eq(ledgerHolder.GetCurrentAp(), 1, "收割者显形应消耗 2 AP。");
        BattleStatusEffectState form = ledgerHolder.GetStatusEffect(ManifestStatusId);
        _test.True(form != null, "收割者显形应施加形态状态。");
        _test.Eq(form?.duration ?? -1, 300, "显形形态应持续 300 TU。");
        _test.True(form?.remove_on_source_deactivated == true, "显形应声明 source 失效即清除（opt-in）。");
        _test.True(
            FindEntry(ledgerFixture, ledgerHolder, ledgerState, ManifestSkillId, ManifestBindingId)?.IsSelectable == false,
            "收割者显形每日只能使用一次（锚点实例账本）。"
        );
    }

    private void TestFearAuraEnterRadius()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("aura", AllMembers());
        PrimeMelee(holder, hp: 100, maxHp: 100);
        holder.SetAnchorCoord(new Vector2I(3, 3));
        BattleUnitState deployed = BuildEnemyUnit("aura_deployed", new Vector2I(4, 3));
        BattleUnitState walker = BuildEnemyUnit("aura_walker", new Vector2I(1, 1));
        holder.attribute_snapshot.SetValue("willpower", 22);
        walker.attribute_snapshot.SetValue("willpower", 1);
        BattleState state = fixture.SetupBattle("death_reaper_aura", holder, deployed, walker);
        state.timeline.current_tu = 0;
        ApplyStatus(holder, ManifestStatusId, 300);

        _test.False(deployed.HasStatusEffect(FrightenedStatusId), "开战时已处于半径内的敌人不得触发进入事件。");
        _test.False(walker.HasStatusEffect(FrightenedStatusId), "半径外敌人不应受影响。");

        TrueRandomSeedService.ConfigureDeterministicForTests(29); // 首个豁免骰为自然 1。
        MoveAlongPath(fixture, state, walker, new Vector2I(1, 1), new Vector2I(1, 2), new Vector2I(1, 3));
        TrueRandomSeedService.ClearDeterministicForTests();
        BattleStatusEffectState frightened = walker.GetStatusEffect(FrightenedStatusId);
        _test.True(frightened != null, "敌人走进半径应触发恐惧脉冲并恐惧。");
        _test.Eq(FrightenedDurationTu(walker, holder), 60, "恐惧脉冲 frightened 应为 60 TU。");
        _test.True(
            deployed.HasStatusEffect(FrightenedStatusId),
            "光环脉冲应覆盖半径内全体敌人（不止进入者）。"
        );
    }

    private void TestFearAuraThrottleAndImmunity()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("aura_throttle", AllMembers());
        PrimeMelee(holder, hp: 100, maxHp: 100);
        holder.SetAnchorCoord(new Vector2I(3, 3));
        BattleUnitState walker = BuildEnemyUnit("aura_throttle_walker", new Vector2I(1, 1));
        holder.attribute_snapshot.SetValue("willpower", 22);
        walker.attribute_snapshot.SetValue("willpower", 1);
        BattleState state = fixture.SetupBattle("death_reaper_aura_throttle", holder, walker);
        state.timeline.current_tu = 0;
        ApplyStatus(holder, ManifestStatusId, 300);

        TrueRandomSeedService.ConfigureDeterministicForTests(29);
        MoveAlongPath(fixture, state, walker, new Vector2I(1, 1), new Vector2I(1, 2), new Vector2I(1, 3));
        int firstDuration = FrightenedDurationTu(walker, holder);
        _test.Eq(firstDuration, 60, "首次进入应恐惧 60 TU。");

        MoveAlongPath(fixture, state, walker, new Vector2I(1, 3), new Vector2I(1, 2));
        MoveAlongPath(fixture, state, walker, new Vector2I(1, 2), new Vector2I(1, 3));
        _test.Eq(
            FrightenedDurationTu(walker, holder),
            60,
            "冷却窗口内走出再走入不得重复触发（120 TU 节流）。"
        );
        TrueRandomSeedService.ClearDeterministicForTests();

        state.timeline.current_tu = 120;
        TrueRandomSeedService.ConfigureDeterministicForTests(29);
        MoveAlongPath(fixture, state, walker, new Vector2I(1, 3), new Vector2I(1, 2));
        MoveAlongPath(fixture, state, walker, new Vector2I(1, 2), new Vector2I(1, 3));
        TrueRandomSeedService.ClearDeterministicForTests();
        _test.Eq(
            FrightenedDurationTu(walker, holder),
            60,
            "120 TU 冷却后重新进入应再次触发并刷新恐惧。"
        );

        using DeathReaperFixture noFormFixture = DeathReaperFixture.Build();
        BattleUnitState noFormHolder = noFormFixture.BuildSetUnit("aura_noform", AllMembers());
        PrimeMelee(noFormHolder, hp: 100, maxHp: 100);
        noFormHolder.SetAnchorCoord(new Vector2I(3, 3));
        BattleUnitState noFormWalker = BuildEnemyUnit("aura_noform_walker", new Vector2I(1, 1));
        noFormHolder.attribute_snapshot.SetValue("willpower", 22);
        noFormWalker.attribute_snapshot.SetValue("willpower", 1);
        BattleState noFormState = noFormFixture.SetupBattle("death_reaper_aura_noform", noFormHolder, noFormWalker);
        MoveAlongPath(noFormFixture, noFormState, noFormWalker, new Vector2I(1, 1), new Vector2I(1, 2), new Vector2I(1, 3));
        _test.False(
            noFormWalker.HasStatusEffect(FrightenedStatusId),
            "未处于显形形态时进入半径不得触发恐惧脉冲。"
        );

        using DeathReaperFixture immuneFixture = DeathReaperFixture.Build();
        BattleUnitState immuneHolder = immuneFixture.BuildSetUnit("aura_immune", AllMembers());
        PrimeMelee(immuneHolder, hp: 100, maxHp: 100);
        immuneHolder.SetAnchorCoord(new Vector2I(3, 3));
        BattleUnitState immuneWalker = BuildEnemyUnit("aura_immune_walker", new Vector2I(1, 1));
        immuneHolder.attribute_snapshot.SetValue("willpower", 22);
        immuneWalker.attribute_snapshot.SetValue("willpower", 1);
        immuneWalker.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = "death_reaper_fright_immune_fixture",
                stacks = 1,
                duration = 500,
                save_immunity_tags = new List<StringName> { "frightened" },
            }
        );
        BattleState immuneState = immuneFixture.SetupBattle("death_reaper_aura_immune", immuneHolder, immuneWalker);
        ApplyStatus(immuneHolder, ManifestStatusId, 300);
        MoveAlongPath(immuneFixture, immuneState, immuneWalker, new Vector2I(1, 1), new Vector2I(1, 2), new Vector2I(1, 3));
        _test.False(
            immuneWalker.HasStatusEffect(FrightenedStatusId),
            "frightened 免疫目标应自动通过意志豁免，不获得恐惧。"
        );
    }

    private void TestHarvestMark()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit(
            "mark",
            new[] { HeadIndex, HandsIndex, FeetIndex, CloakIndex, NecklaceIndex, TrinketIndex }
        );
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState first = BuildEnemyUnit("mark_first", new Vector2I(4, 3));
        BattleUnitState second = BuildEnemyUnit("mark_second", new Vector2I(3, 4));
        BattleState state = fixture.SetupBattle("death_reaper_mark", holder, first, second);

        _test.Eq(AttackBonusDelta(fixture, state, holder, first), 0, "标记前对目标攻击加值应为 0。");
        BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, HarvestMarkSkillId, HarvestMarkBindingId);
        _test.True(entry?.IsSelectable == true, "收割标记应可用。");
        if (entry == null)
            return;
        IssueSkill(fixture, holder, first, entry, HarvestMarkSkillId, state);
        _test.Eq(holder.GetCurrentAp(), 2, "收割标记应消耗 1 AP。");
        BattleStatusEffectState mirror = first.GetStatusEffect(MarkMirrorStatusId);
        _test.True(mirror != null, "收割标记应在目标上施加 mirror status。");
        _test.Eq(mirror?.duration ?? -1, 180, "收割标记应持续 180 TU。");
        _test.Eq(
            mirror?.heal_multiplier_percent ?? -1,
            50,
            "mirror status 应携带 50% 治疗压制倍率。"
        );
        _test.Eq(AttackBonusDelta(fixture, state, holder, first), 1, "对标记目标攻击应 +1。");
        _test.Eq(AttackBonusDelta(fixture, state, holder, second), 0, "对非标记目标攻击加值应为 0。");
        _test.True(
            FindEntry(fixture, holder, state, HarvestMarkSkillId, HarvestMarkBindingId)?.IsSelectable == false,
            "收割标记每场战斗只能使用一次。"
        );
        StartNextTurn(holder);
        _test.True(
            FindEntry(fixture, holder, state, HarvestMarkSkillId, HarvestMarkBindingId)?.IsSelectable == false,
            "新回合后收割标记仍不可用（per_battle 归 battle 计数）。"
        );

        // per_battle 1：同一战斗内不存在"换目标再标记"场景；换目标语义
        // （unique_per_source + clear on replace）由内容定义保证，静态校验已锁定。
        // 这里验证新战斗中重新武装并可标记另一个目标。
        using DeathReaperFixture rearmFixture = DeathReaperFixture.Build();
        BattleUnitState rearmHolder = rearmFixture.BuildSetUnit(
            "mark_rearm",
            new[] { HeadIndex, HandsIndex, FeetIndex, CloakIndex, NecklaceIndex, TrinketIndex }
        );
        PrimeMelee(rearmHolder, hp: 100, maxHp: 100);
        BattleUnitState rearmTarget = BuildEnemyUnit("mark_rearm_target", new Vector2I(3, 4));
        BattleState rearmState = rearmFixture.SetupBattle("death_reaper_mark_rearm", rearmHolder, rearmTarget);
        BattleAvailableSkillEntry rearmEntry = FindEntry(
            rearmFixture,
            rearmHolder,
            rearmState,
            HarvestMarkSkillId,
            HarvestMarkBindingId
        );
        _test.True(rearmEntry?.IsSelectable == true, "新战斗中收割标记应重新可用。");
        if (rearmEntry == null)
            return;
        IssueSkill(rearmFixture, rearmHolder, rearmTarget, rearmEntry, HarvestMarkSkillId, rearmState);
        _test.True(rearmTarget.HasStatusEffect(MarkMirrorStatusId), "新战斗中应可标记另一目标。");
        _test.Eq(AttackBonusDelta(rearmFixture, rearmState, rearmHolder, rearmTarget), 1, "新目标应获得攻击加值。");
    }

    private void TestRingDrainDaily()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("drain", new[] { RingIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        BattleUnitState enemy = BuildEnemyUnit("drain_target", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("death_reaper_drain", holder, enemy);

        BattleAvailableSkillEntry previewEntry = FindEntry(
            fixture,
            holder,
            state,
            RingDrainSkillId,
            RingBindingId
        );
        _test.True(previewEntry?.IsSelectable == true, "生命收割首次正式命令预览前应可用。");
        if (previewEntry == null)
            return;
        BattlePreview preview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(
                holder,
                enemy,
                previewEntry,
                RingDrainSkillId
            )
        );
        BattleEquipmentHealingGrantPreview previewHealing = preview?.EquipmentAbilityPreviewTyped
            .Actions.SelectMany(action => action.HealingGrants)
            .SingleOrDefault(grant => grant.TargetUnitId == holder.unit_id);
        _test.True(preview?.allowed == true, "生命收割正式命令预览应允许。");
        _test.Eq(preview?.DamagePreviewTyped?.MinDamage ?? -1, 2, "生命收割预览应保留2D6最低伤害。");
        _test.Eq(preview?.DamagePreviewTyped?.MaxDamage ?? -1, 12, "生命收割预览应保留2D6最高伤害。");
        _test.Eq(previewHealing?.ExpectedAmount ?? -1, 7, "生命收割应按2D6期望伤害显示7点自疗。");
        _test.Eq(
            preview?.EquipmentAbilityPreviewTyped.SourceUnitAfter?.GetCurrentHp() ?? -1,
            57,
            "生命收割装备反应预览副本应结算7点自疗。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "生命收割预览不得治疗正式战斗单位。");
        _test.Eq(enemy.GetCurrentHp(), 300, "生命收割预览不得伤害正式目标。");

        BattleDetachedPreviewState zeroDamageState = BattleDetachedPreviewState.Create(state, holder);
        var zeroDamageActions = new List<BattleEquipmentAbilityActionPreviewResult>();
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ResolveGrantedSkillUsed(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = zeroDamageState.GetUnit(holder.unit_id),
                TargetUnit = zeroDamageState.GetUnit(enemy.unit_id),
                BattleState = zeroDamageState.State,
                BindingId = previewEntry.EquipmentBindingId,
                GrantedActionId = previewEntry.EquipmentGrantedActionId,
                SkillId = RingDrainSkillId,
                SkillEntryId = previewEntry.EntryRef.SkillEntryId,
                SkillOutcome = BattleEquipmentSkillUseOutcome.Empty,
                IsPreview = true,
                IsDetachedPreview = true,
                PreviewActionSink = zeroDamageActions.Add,
            }
        );
        _test.False(
            zeroDamageActions.SelectMany(action => action.HealingGrants).Any(),
            "生命收割伤害结果为0时不得生成自疗预览。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "0伤害反应预览不得修改正式战斗单位。");

        for (int use = 1; use <= 3; use++)
        {
            BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, RingDrainSkillId, RingBindingId);
            _test.True(entry?.IsSelectable == true, $"生命收割第 {use} 次应可用。");
            int enemyHpBefore = enemy.GetCurrentHp();
            IssueSkill(fixture, holder, enemy, entry, RingDrainSkillId, state);
            _test.Eq(
                enemyHpBefore - enemy.GetCurrentHp(),
                12,
                $"生命收割第 {use} 次应造成 2D6=12 negative_energy。"
            );
            _test.Eq(
                holder.GetCurrentHp(),
                Math.Min(50 + 12 * use, 100),
                $"生命收割第 {use} 次应按实际伤害自疗（MaxAmount 12 封顶）。"
            );
            if (use < 3)
                StartNextTurn(holder);
        }
        _test.True(
            FindEntry(fixture, holder, state, RingDrainSkillId, RingBindingId)?.IsSelectable == false,
            "生命收割每日最多 3 次（跟戒指实例走）。"
        );
    }

    private void TestSoulReleaseBranches()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("soul", new[] { TrinketIndex });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemyUnit("soul_enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("death_reaper_soul", holder, enemy);

        BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, SoulReleaseSkillId, TrinketBindingId);
        _test.True(entry?.IsSelectable == true, "释放灵魂应可用。");
        if (entry == null)
            return;
        IssueSkill(fixture, holder, enemy, entry, SoulReleaseSkillId, state);
        _test.Eq(enemy.GetCurrentHp(), 270, "对敌方释放灵魂应造成 3D10=30 negative_energy。");
        _test.True(
            FindEntry(fixture, holder, state, SoulReleaseSkillId, TrinketBindingId)?.IsSelectable == false,
            "释放灵魂每日 1 次：对敌使用后同日不可用。"
        );

        using DeathReaperFixture allyFixture = DeathReaperFixture.Build();
        BattleUnitState allyHolder = allyFixture.BuildSetUnit("soul_ally", new[] { TrinketIndex });
        PrimeMelee(allyHolder, hp: 40, maxHp: 100);
        BattleUnitState woundedAlly = BattleTestFixture.BuildUnit("soul_wounded_ally", "ally", new Vector2I(4, 3), currentAp: 2, currentHp: 40);
        woundedAlly.attribute_snapshot.SetValue(AttributeService.HP_MAX, 100);
        woundedAlly.faction_id = "ally";
        BattleState allyState = allyFixture.SetupBattleAllies("death_reaper_soul_ally", allyHolder, woundedAlly);
        BattleAvailableSkillEntry allyEntry = FindEntry(allyFixture, allyHolder, allyState, SoulReleaseSkillId, TrinketBindingId);
        IssueSkill(allyFixture, allyHolder, woundedAlly, allyEntry, SoulReleaseSkillId, allyState);
        _test.Eq(woundedAlly.GetCurrentHp(), 70, "对友方释放灵魂应恢复 3D10=30 HP。");
    }

    private void TestImmuneMatrix()
    {
        using DeathReaperFixture fixture = DeathReaperFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("immune", new[] { RingIndex, HandsIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        BattleUnitState wraithLike = BuildEnemyUnit("immune_wraith", new Vector2I(4, 3));
        wraithLike.SetDamageResistanceTyped(new StringName("negative_energy"), new StringName("immune"));
        BattleState state = fixture.SetupBattle("death_reaper_immune", holder, wraithLike);

        BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, RingDrainSkillId, RingBindingId);
        _test.True(entry?.IsSelectable == true, "生命收割对免疫目标仍合法（伤害为 0 是结算结果）。");
        if (entry == null)
            return;
        IssueSkill(fixture, holder, wraithLike, entry, RingDrainSkillId, state);
        _test.Eq(wraithLike.GetCurrentHp(), 300, "negative_energy 免疫目标受到的生命收割伤害应为 0。");
        _test.Eq(holder.GetCurrentHp(), 50, "伤害为 0 时不得自疗。");

        _test.Eq(BonusDiceTotal(fixture, state, holder, wraithLike), 6, "附伤骰照常生成（免疫在结算段归 0）。");
    }

    private static readonly int[] counts = { 2, 4, 6, 8 };

    private BattleUnitState FreshEnemy(DeathReaperFixture fixture, BattleState state, StringName unitId, Vector2I coord)
    {
        BattleUnitState enemy = BuildEnemyUnit(unitId, coord);
        state.SetUnit(enemy);
        return enemy;
    }

    private static void ResolveKillBlow(
        DeathReaperFixture fixture,
        BattleUnitState holder,
        BattleUnitState target,
        BattleState state,
        int hpBefore,
        int hpDamage
    )
    {
        using var batch = new BattleEventBatch();
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ResolveDamageApplied(
            new BattleEquipmentAbilityDamageAppliedContext
            {
                SourceUnit = holder,
                TargetUnit = target,
                BattleState = state,
                Batch = batch,
                RawDamage = hpDamage,
                HpDamage = hpDamage,
                HpBefore = hpBefore,
            }
        );
    }

    private static int FrightenedDurationTu(BattleUnitState unit, BattleUnitState source)
    {
        // frightened 以 canonical 语义落地：时长在状态本体 duration 上（非 source 贡献）。
        BattleStatusEffectState status = unit.GetStatusEffect(FrightenedStatusId);
        return status?.duration ?? -1;
    }

    private static void MoveAlongPath(DeathReaperFixture fixture, BattleState state, BattleUnitState mover, params Vector2I[] path)
    {
        if (mover == null || path == null || path.Length < 2)
            return;
        using var batch = new BattleEventBatch();
        fixture.Runtime._movement_service.MoveUnitAlongValidatedPathTyped(
            mover,
            path,
            path[^1],
            batch
        );
    }

    private void AssertItem(
        DeathReaperFixture fixture,
        StringName itemId,
        string slotId,
        int price,
        int maxDexBonus,
        params (StringName AttributeId, int Value)[] modifiers
    )
    {
        _test.True(fixture.Items.TryGetValue(itemId, out ItemDefinition item), $"真实内容快照缺少成员 {itemId}。");
        if (item == null)
            return;
        _test.Eq(item.EquipmentSlotIds.Count, 1, $"{itemId} 应只有一个允许槽位。");
        _test.Eq(item.EquipmentSlotIds[0], slotId, $"{itemId} 应落在 {slotId} 槽位。");
        _test.Eq(item.BuyPrice, price, $"{itemId} 买入价格不符。");
        _test.Eq(item.SellPrice, price / 2, $"{itemId} 卖出价格不符。");
        _test.Eq(item.MaxDexBonus, maxDexBonus, $"{itemId} max_dex_bonus 不符。");
        _test.True(ContainsStringName(item.Tags, SetId), $"{itemId} 应带 death_reaper_set 检索标签。");
        _test.Eq(item.AttributeModifiers.Count, modifiers.Length, $"{itemId} 静态 modifier 数不符。");
        foreach ((StringName attributeId, int value) in modifiers)
        {
            bool found = item.AttributeModifiers.Any(
                modifier => modifier.AttributeId == attributeId && modifier.Value == value
            );
            _test.True(found, $"{itemId} 缺少 modifier {attributeId}={value}。");
        }
        foreach (StringName traitId in item.TraitIds)
            _test.True(fixture.Traits.ContainsKey(traitId), $"{itemId} 引用的 trait {traitId} 应已注册。");
    }

    private void AssertGrant(
        DeathReaperFixture fixture,
        StringName bindingId,
        StringName skillId,
        EquipmentAbilityUsagePeriodKind period,
        int uses
    )
    {
        _test.True(fixture.Bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding), $"{bindingId} 应注册。");
        if (binding == null)
            return;
        _test.True(binding.GrantedActions.Any(grant => grant.SkillId == skillId), $"{bindingId} 应授予 {skillId}。");
        EquipmentGrantedActionDefinition granted = binding.GrantedActions.First(grant => grant.SkillId == skillId);
        _test.Eq(granted.UsagePeriodKind, period, $"{bindingId} 次数周期不符。");
        _test.Eq(granted.MaxUsesPerPeriod, uses, $"{bindingId} 次数上限不符。");
    }

    private void AssertSkillCost(DeathReaperFixture fixture, StringName skillId, int apCost)
    {
        _test.True(fixture.Skills.TryGetValue(skillId, out SkillDefinition skill), $"{skillId} 应注册。");
        if (skill == null)
            return;
        _test.Eq(skill.CombatProfile.ApCost, apCost, $"{skillId} AP 消耗不符。");
        _test.Eq(skill.CombatProfile.MpCost, 0, $"{skillId} 不应消耗法力。");
        _test.Eq(skill.CombatProfile.StaminaCost, 0, $"{skillId} 不应消耗体力。");
    }

    private void IssueSkill(
        DeathReaperFixture fixture,
        BattleUnitState holder,
        BattleUnitState target,
        BattleAvailableSkillEntry entry,
        StringName skillId,
        BattleState state
    )
    {
        if (entry?.IsSelectable != true)
            throw new InvalidOperationException($"{skillId} must be selectable in this scenario.");
        ForceUnitActing(state, holder);
        BattleEventBatch batch = fixture.Runtime.IssueCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, target, entry, skillId)
        );
        if (batch == null)
            throw new InvalidOperationException($"{skillId} command must return a batch.");
    }

    private static int AttackBonusDelta(
        DeathReaperFixture fixture,
        BattleState state,
        BattleUnitState holder,
        BattleUnitState target
    )
    {
        SkillDefinition attackSkill = TestSkillDefinitionProjection.BuildSkill(
            TestSkillId,
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                TestSkillId,
                effects: new[] { BuildWeaponEffect(4) }
            )
        );
        BattleAttackCheckPolicyService policy = fixture.Runtime.GetAttackCheckPolicyService();
        return policy
            .BuildModifierBundle(
                policy.BuildSkillDefinitionAttackContext(
                    state,
                    holder,
                    target,
                    attackSkill,
                    "skill_attack_check",
                    "death_reaper_attack_bonus",
                    force_hit_no_crit: false
                )
            )
            .GetEffectiveModifierDelta();
    }

    private static int BonusDiceTotal(
        DeathReaperFixture fixture,
        BattleState state,
        BattleUnitState holder,
        BattleUnitState target
    )
    {
        // 服务级直连 per-effect 加骰查询并应用 replacement group 取最高（与正式结算管线
        // 同一 collector/replacement 规则；固定骰取 max 等价 FixedRollDamageResolver）。
        IReadOnlyList<BattleEquipmentAbilityBonusDamageDiceResult> collected =
            fixture.Runtime.GetEquipmentAbilityRuntimeService().CollectBonusDamageDiceForEffect(
                new BattleEquipmentAbilityDirectDamageContext
                {
                    SourceUnit = holder,
                    TargetUnit = target,
                    BattleState = state,
                    SkillId = TestSkillId,
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                    IsMainDirectEffect = true,
                    IncludesWeaponDamage = true,
                    HasAttackCheck = true,
                    AttackSucceeded = true,
                }
            );
        var resolved = new List<BattleEquipmentAbilityBonusDamageDiceResult>();
        foreach (BattleEquipmentAbilityBonusDamageDiceResult candidate in collected)
        {
            BattleEquipmentAbilityBonusDamageReplacementRules.AddCandidateBundle(
                resolved,
                new[] { candidate }
            );
        }
        int total = 0;
        foreach (BattleEquipmentAbilityBonusDamageDiceResult result in resolved)
            total += Math.Max(result.DiceCount, 0) * Math.Max(result.DiceSides, 0) + Math.Max(result.FlatBonus, 0);
        return total;
    }

    private static BattleAvailableSkillEntry FindEntry(
        DeathReaperFixture fixture,
        BattleUnitState holder,
        BattleState state,
        StringName skillId,
        StringName bindingId
    )
    {
        BattleSkillAvailabilityView view = new BattleSkillAvailabilityService(
            fixture.Skills,
            fixture.Bindings,
            fixture.Items
        ).BuildView(
            new BattleSkillAvailabilityQuery
            {
                User = holder,
                IncludeKnownSkills = false,
                IncludeEquipmentSkills = true,
                Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                WorldStep = 27,
                BattleState = state,
            }
        );
        return view.SkillEntries.FirstOrDefault(
            entry => entry?.EntryRef.SkillId == skillId && entry.EquipmentBindingId == bindingId
        );
    }

    private static CombatEffectDefinition BuildWeaponEffect(int power) =>
        TestSkillDefinitionProjection.BuildEffect(
            "damage",
            damageTag: "physical_slash",
            power: power,
            addWeaponDice: true
        );

    private static void ApplyStatus(BattleUnitState unit, StringName statusId, int durationTu)
    {
        unit.SetStatusEffect(
            new BattleStatusEffectState
            {
                status_id = statusId,
                source_unit_id = unit.unit_id,
                duration = durationTu,
                stacks = 1,
            }
        );
    }

    private static int[] AllMembers() =>
        Enumerable.Range(0, Members.Length).ToArray();

    private static bool ContainsStringName(IEnumerable<StringName> values, StringName expected) =>
        values?.Any(value => value == expected) == true;

    private static void StartNextTurn(BattleUnitState unit)
    {
        unit.SetCurrentAp(3);
        unit.ResetPerTurnCharges();
    }

    private static void ForceUnitActing(BattleState state, BattleUnitState unit)
    {
        state.PhaseKind = BattlePhaseKind.UnitActing;
        state.active_unit_id = unit.unit_id;
    }

    private static void PrimeMelee(BattleUnitState unit, int hp, int maxHp)
    {
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
        unit.SetCombatResources(hp, mp: 30, stamina: 30, aura: 0, ap: 3, movePoints: 4);
        unit.SetAnchorCoord(new Vector2I(3, 3));
        unit.SetUnarmedWeaponProjectionTyped(
            "physical_slash",
            new WeaponDice { dice_count = 1, dice_sides = 6, flat_bonus = 0 },
            1
        );
    }

    private static void ApplyRangedWeaponProjection(BattleUnitState unit)
    {
        unit.ApplyWeaponProjectionTyped(
            new WeaponProjection
            {
                weapon_profile_kind = "equipped",
                weapon_item_id = "death_reaper_test_bow",
                weapon_profile_type_id = "longbow",
                weapon_range_type = "ranged",
                weapon_family = "bow",
                weapon_current_grip = "two_handed",
                weapon_attack_range = 6,
                weapon_two_handed_dice = new WeaponDice { dice_count = 1, dice_sides = 6 },
                weapon_uses_two_hands = true,
                weapon_physical_damage_tag = "physical_slash",
            }
        );
    }

    private static BattleUnitState BuildEnemyUnit(
        StringName unitId,
        Vector2I coord,
        StringName creatureTag = default
    )
    {
        var unit = new BattleUnitState
        {
            unit_id = unitId,
            display_name = unitId.ToString(),
            faction_id = "enemy",
        };
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 300);
        unit.attribute_snapshot.SetValue("agility", 10);
        unit.attribute_snapshot.SetValue("constitution", 10);
        unit.attribute_snapshot.SetValue("willpower", 10);
        unit.SetCombatResources(300, mp: 0, stamina: 0, aura: 0, ap: 2, movePoints: 6);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped();
        unit.SetEquipmentView(new EquipmentState());
        if (creatureTag != null && creatureTag != "")
            unit.ReplaceCreatureTypeTagsTyped(new StringName[] { creatureTag });
        return unit;
    }

    private sealed class DeathReaperFixture : IDisposable
    {
        private readonly CharacterManagementModule _characterManagement;
        private readonly PartyState _partyState;
        private bool _disposed;

        private DeathReaperFixture(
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
            Traits = snapshot.Traits;
            GearSets = snapshot.GearSets;
            Bindings = snapshot.EquipmentAbilityBindings;
        }

        internal BattleRuntimeModule Runtime { get; }
        internal FixedRollDamageResolver Resolver { get; }
        internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
        internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
        internal IReadOnlyDictionary<StringName, TraitDefinition> Traits { get; }
        internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
        internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> Bindings { get; }

        internal static DeathReaperFixture Build()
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
                using GArray rollPayload = new();
                var resolver = new FixedRollDamageResolver(rollPayload);
                BattleTestFixture.ConfigureDamageResolverForTests(runtime, resolver);
                return new DeathReaperFixture(characterManagement, partyState, runtime, resolver, snapshot);
            }
            catch
            {
                BattleTestFixture.DisposeRuntime(runtime);
                characterManagement?.Dispose();
                throw;
            }
        }

        internal BattleUnitState BuildSetUnit(string label, IReadOnlyList<int> memberIndexes)
        {
            PartyMemberState member = _partyState.GetMemberState("hero");
            member.equipment_state = new EquipmentState();
            foreach (int index in memberIndexes ?? Array.Empty<int>())
            {
                (StringName itemId, StringName slotId) = Members[index];
                member.equipment_state.SetEquippedEntry(
                    slotId,
                    itemId,
                    new[] { slotId },
                    EquipmentInstanceState.CreateInstance(itemId, $"eq_{label}_{itemId}")
                );
            }
            IReadOnlyList<BattleUnitState> units = Runtime._unit_factory.BuildAllyUnits(
                _partyState,
                null
            );
            if (units.Count != 1)
                throw new InvalidOperationException("Death reaper fixture must build exactly one ally.");
            units[0].faction_id = "ally";
            return units[0];
        }

        internal BattleState SetupBattle(
            StringName battleId,
            BattleUnitState ally,
            params BattleUnitState[] enemies
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(8, 8));
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 27 }
                )
            );
            InstallUnitsOnRuntimeGrid(state, new[] { ally }, enemies);
            Runtime.SetupStateForTests(state);
            return state;
        }

        internal BattleState SetupBattleAllies(
            StringName battleId,
            BattleUnitState ally,
            params BattleUnitState[] allies
        )
        {
            BattleState state = BattleTestFixture.BuildFlatState(battleId, new Vector2I(8, 8));
            state.ReplaceEnvironmentSnapshot(
                BattleEnvironmentSnapshot.FromBattleStartContext(
                    new Godot.Collections.Dictionary { ["world_step"] = 27 }
                )
            );
            InstallUnitsOnRuntimeGrid(state, new[] { ally }.Concat(allies).ToArray(), Array.Empty<BattleUnitState>());
            Runtime.SetupStateForTests(state);
            return state;
        }

        // InstallUnits 用一次性 BattleGridService 放置单位，运行时网格不可见；
        // 移动提交与进入触发走 Runtime.GetGridService()，必须用同一份网格放置。
        private void InstallUnitsOnRuntimeGrid(
            BattleState state,
            IReadOnlyList<BattleUnitState> allies,
            IReadOnlyList<BattleUnitState> enemies
        )
        {
            state.ClearUnits();
            state.ally_unit_ids = new Godot.Collections.Array<StringName>();
            state.enemy_unit_ids = new Godot.Collections.Array<StringName>();
            BattleGridService gridService = Runtime.GetGridService();
            foreach (BattleUnitState unit in allies ?? Array.Empty<BattleUnitState>())
            {
                state.SetUnit(unit);
                gridService.PlaceUnit(state, unit, unit.GetAnchorCoord(), ignore_height: true);
                state.ally_unit_ids.Add(unit.unit_id);
            }
            foreach (BattleUnitState unit in enemies ?? Array.Empty<BattleUnitState>())
            {
                state.SetUnit(unit);
                gridService.PlaceUnit(state, unit, unit.GetAnchorCoord(), ignore_height: true);
                state.enemy_unit_ids.Add(unit.unit_id);
            }
            state.active_unit_id =
                state.ally_unit_ids.Count > 0 ? state.ally_unit_ids[0] : new StringName("");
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
                progression = new UnitProgress
                {
                    unit_id = "hero",
                    display_name = "Hero",
                },
                equipment_state = new EquipmentState(),
            };
            party.SetMemberState(member);
            party.active_member_ids.Add("hero");
            party.leader_member_id = "hero";
            return party;
        }
    }
}
