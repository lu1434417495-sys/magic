using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;

// 血骑士套装真实战斗回归。
// 内容：六件成员 slot/价格/modifier/trait、2/4/6 阈值、六个装备技能与次数周期。
// 套装：2 件近战武器吸血 20%/每击 6、无血与远程不吸、狂怒 30%/每击 10；
// 4 件 HP≤50% +1/1D4、≤25% +2/2D4 两档互斥；6 件仅 HP≤50% 可用、每场一次、
// 狂怒期间血怒锁定最高档、拆套立即清除。
// 单件：头盔猎物标记与 +1、换目标转移；链甲血能 3 层上限、回流/倾泻按层缩放并消耗、每场 2 次；
// 手套血吸按实际伤害回血、无血目标反噬、预览不结算；软靴循血；斗篷反噬与血雾；
// 项链心脉共振豁免失败才放血、无血目标不可选。
public partial class run_blood_knight_set_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "blood_knight_set";
    private static readonly StringName HeadItemId = "armor_blood_knight_head";
    private static readonly StringName BodyItemId = "armor_blood_knight_body";
    private static readonly StringName HandsItemId = "armor_blood_knight_hands";
    private static readonly StringName FeetItemId = "armor_blood_knight_feet";
    private static readonly StringName CloakItemId = "acc_blood_knight_cloak";
    private static readonly StringName NecklaceItemId = "acc_blood_knight_necklace";

    private static readonly StringName DrinkingBindingId = "binding.gear_set.blood_knight.2.blood_drinking";
    private static readonly StringName FuryBindingId = "binding.gear_set.blood_knight.4.blood_fury";
    private static readonly StringName FrenzyBindingId = "binding.gear_set.blood_knight.6.blood_frenzy";
    private static readonly StringName ReserveBindingId = "binding.blood_knight.body.blood_reserve";
    private static readonly StringName LanceBindingId = "binding.blood_knight.body.blood_lance";
    private static readonly StringName SiphonBindingId = "binding.blood_knight.hands.blood_siphon";
    private static readonly StringName BacklashBindingId = "binding.blood_knight.cloak.blood_backlash";
    private static readonly StringName HeartBindingId = "binding.blood_knight.necklace.heart_resonance";

    private static readonly StringName FrenzySkillId = "gear_set_blood_knight_blood_frenzy";
    private static readonly StringName MendSkillId = "equipment_blood_knight_blood_reserve_mend";
    private static readonly StringName LanceSkillId = "equipment_blood_knight_blood_reserve_lance";
    private static readonly StringName SiphonSkillId = "equipment_blood_knight_blood_siphon";
    private static readonly StringName MistSkillId = "equipment_blood_knight_blood_mist";
    private static readonly StringName HeartSkillId = "equipment_blood_knight_heart_resonance";

    private static readonly StringName FrenzyStatusId = "blood_knight_blood_frenzy";
    private static readonly StringName PreyStatusId = "blood_knight_prey";
    private static readonly StringName ReserveStatusId = "blood_knight_blood_reserve";
    private static readonly StringName TrailStatusId = "blood_knight_blood_trail";
    private static readonly StringName BleedStatusId = "blood_knight_bloodletting";
    private static readonly StringName MistStatusId = "blood_knight_blood_mist";
    private static readonly StringName TestSkillId = "test_blood_knight_hit";

    private const int HeadIndex = 0;
    private const int BodyIndex = 1;
    private const int HandsIndex = 2;
    private const int FeetIndex = 3;
    private const int CloakIndex = 4;
    private const int NecklaceIndex = 5;

    private static readonly (StringName ItemId, StringName SlotId)[] Members =
    {
        ("armor_blood_knight_head", "head"),
        ("armor_blood_knight_body", "body"),
        ("armor_blood_knight_hands", "hands"),
        ("armor_blood_knight_feet", "feet"),
        ("acc_blood_knight_cloak", "cloak"),
        ("acc_blood_knight_necklace", "necklace"),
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
            TestTwoPieceLifesteal();
            TestFourPieceFuryTiers();
            TestSixPieceFrenzy();
            TestHeadPreyMark();
            TestBodyBloodReserve();
            TestHandsBloodSiphon();
            TestFeetBloodTrail();
            TestCloakBacklashAndMist();
            TestNecklaceHeartResonance();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            TrueRandomSeedService.ClearDeterministicForTests();
        }
        RequestTestExit(_test.Finish("Blood Knight set regression"));
    }

    private void TestContentDefinitions()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        _test.True(
            fixture.GearSets.TryGetValue(SetId, out GearSetDefinition set),
            "真实内容快照应注册血骑士套装。"
        );
        if (set == null)
            return;
        _test.Eq(set.MemberItemIds.Count, 6, "血骑士应只有六件成员。");
        for (int index = 0; index < Members.Length; index++)
            _test.Eq(set.MemberItemIds[index], Members[index].ItemId, $"第 {index + 1} 件成员顺序不符。");
        _test.Eq(set.UsageAnchorItemId, BodyItemId, "血骑士应以链甲作为次数锚点。");
        _test.Eq(set.Thresholds.Count, 3, "血骑士应声明 2/4/6 三个阈值。");
        int[] counts = { 2, 4, 6 };
        for (int index = 0; index < counts.Length; index++)
            _test.Eq(set.Thresholds[index].RequiredPieceCount, counts[index], $"第 {index + 1} 个阈值件数不符。");
        _test.Eq(set.Thresholds[0].AttributeModifiers.Count, 1, "2 件阈值应只有 hp_max 一条直接属性。");
        _test.Eq(set.Thresholds[0].AttributeModifiers[0].AttributeId, AttributeService.HP_MAX, "2 件阈值直接属性应为 hp_max。");
        _test.Eq(set.Thresholds[0].AttributeModifiers[0].Value, 10, "2 件阈值 hp_max 应为 +10。");

        AssertItem(fixture, HeadItemId, "head", 17000, 3, ("armor_ac_bonus", 2));
        AssertItem(fixture, BodyItemId, "body", 30000, 3, ("armor_ac_bonus", 5), ("hp_max", 10));
        AssertItem(fixture, HandsItemId, "hands", 13000, -1, ("armor_ac_bonus", 1), ("attack_bonus", 1));
        AssertItem(fixture, FeetItemId, "feet", 13000, -1, ("armor_ac_bonus", 1));
        AssertItem(fixture, CloakItemId, "cloak", 11000, -1);
        AssertItem(fixture, NecklaceItemId, "necklace", 9000, -1, ("constitution", 1), ("hp_max", 10));

        TraitDefinition fury = fixture.Traits["gear_set.blood_knight.4.blood_fury"];
        _test.Eq(fury.SaveBonusEntries.Count, 1, "4 件 trait 应声明一条豁免加值。");
        _test.Eq(fury.SaveBonusEntries[0].SaveAbility, new StringName("constitution"), "4 件豁免加值应为体质。");
        _test.Eq(fury.SaveBonusEntries[0].Bonus, 2, "4 件体质豁免加值应为 +2。");
        foreach (StringName traitId in new StringName[]
        {
            "equipment.blood_knight.head.negative_energy_resistance",
            "equipment.blood_knight.cloak.negative_energy_resistance",
        })
        {
            TraitDefinition resistance = fixture.Traits[traitId];
            _test.Eq(resistance.DamageResistanceEntries[0].DamageTag, new StringName("negative_energy"), $"{traitId} 应抵抗 negative_energy。");
            _test.Eq(resistance.DamageResistanceEntries[0].MitigationTier, new StringName("half"), $"{traitId} 应为 half。");
        }

        AssertGrant(fixture, FrenzyBindingId, FrenzySkillId, EquipmentAbilityUsagePeriodKind.PerBattle, 1);
        AssertGrant(fixture, ReserveBindingId, MendSkillId, EquipmentAbilityUsagePeriodKind.PerBattle, 2);
        AssertGrant(fixture, LanceBindingId, LanceSkillId, EquipmentAbilityUsagePeriodKind.PerBattle, 2);
        AssertGrant(fixture, SiphonBindingId, SiphonSkillId, EquipmentAbilityUsagePeriodKind.PerBattle, 2);
        AssertGrant(fixture, BacklashBindingId, MistSkillId, EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        AssertGrant(fixture, HeartBindingId, HeartSkillId, EquipmentAbilityUsagePeriodKind.PerBattle, 1);

        AssertSkillCost(fixture, FrenzySkillId, 1);
        AssertSkillCost(fixture, MendSkillId, 1);
        AssertSkillCost(fixture, LanceSkillId, 1);
        AssertSkillCost(fixture, SiphonSkillId, 1);
        AssertSkillCost(fixture, MistSkillId, 2);
        AssertSkillCost(fixture, HeartSkillId, 1);
        _test.True(
            ContainsStringName(fixture.Skills[HeartSkillId].CombatProfile.ExcludedTargetCreatureTypeTags, "undead"),
            "心脉共振应把无血生物排除在合法目标外。"
        );
        _test.False(
            ContainsStringName(fixture.Skills[SiphonSkillId].CombatProfile.ExcludedTargetCreatureTypeTags, "undead"),
            "血吸对无血生物仍合法，由反噬表达代价。"
        );
    }

    private void TestPieceCountThresholds()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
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
            _test.Eq(summary.Thresholds[0].IsActive, count >= 2, $"{count} 件时 2 件阈值状态不符。");
            _test.Eq(summary.Thresholds[1].IsActive, count >= 4, $"{count} 件时 4 件阈值状态不符。");
            _test.Eq(summary.Thresholds[2].IsActive, count >= 6, $"{count} 件时 6 件阈值状态不符。");
            _test.Eq(
                snapshot.DerivedTraitInstances.Count,
                count >= 6 ? 3 : (count >= 4 ? 2 : (count >= 2 ? 1 : 0)),
                $"{count} 件时派生阈值 trait 数应累计。"
            );
        }
    }

    private void TestTwoPieceLifesteal()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("drink", new[] { CloakIndex, NecklaceIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        BattleUnitState living = BuildEnemyUnit("drink_living", new Vector2I(4, 3));
        BattleUnitState undead = BuildEnemyUnit("drink_undead", new Vector2I(3, 4), "undead");
        BattleState state = fixture.SetupBattle("blood_knight_drink", holder, living, undead);
        // Admission reconciles the authored weapon projection. This damage fixture
        // deliberately uses a fixed D6, so install it after that reconciliation.
        SetFixedMeleeWeapon(holder);

        ResolveWeaponHit(fixture, holder, living, state, power: 4);
        _test.Eq(living.GetCurrentHp(), 290, "吸血比例夹具应先实际造成10点生命伤害。");
        _test.Eq(holder.GetCurrentHp(), 52, "近战命中有血目标 10 点伤害应吸血 floor(20%)=2。");

        ResolveWeaponHit(fixture, holder, undead, state, power: 4);
        _test.Eq(holder.GetCurrentHp(), 52, "不死目标无血，不得吸血。");

        ResolveWeaponHit(fixture, holder, living, state, power: 40);
        _test.Eq(holder.GetCurrentHp(), 58, "46 点伤害 20% 为 9，应被每击上限 6 截断。");

        ApplyRangedWeaponProjection(holder);
        ResolveWeaponHit(fixture, holder, living, state, power: 4);
        _test.Eq(holder.GetCurrentHp(), 58, "远程武器命中不得吸血。");

        PrimeMelee(holder, hp: 50, maxHp: 100);
        ApplyStatus(holder, FrenzyStatusId, 120);
        ResolveWeaponHit(fixture, holder, living, state, power: 4);
        _test.Eq(holder.GetCurrentHp(), 53, "狂怒期间 10 点伤害应按 30% 吸血 3，且不与 20% 叠加。");
        ResolveWeaponHit(fixture, holder, living, state, power: 40);
        _test.Eq(holder.GetCurrentHp(), 63, "狂怒期间每击上限应为 10。");
    }

    private void TestFourPieceFuryTiers()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit(
            "fury",
            new[] { BodyIndex, FeetIndex, CloakIndex, NecklaceIndex }
        );
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState enemy = BuildEnemyUnit("fury_enemy", new Vector2I(4, 3));
        BattleState state = fixture.SetupBattle("blood_knight_fury", holder, enemy);

        (int hp, int attack, int dice, string label)[] cases =
        {
            (100, 0, 0, "满血"),
            (51, 0, 0, "51%"),
            (50, 1, 4, "50%"),
            (26, 1, 4, "26%"),
            (25, 2, 8, "25%"),
            (1, 2, 8, "1%"),
        };
        foreach ((int hp, int attack, int dice, string label) in cases)
        {
            holder.SetCurrentHp(hp);
            _test.Eq(AttackBonusDelta(fixture, state, holder, enemy), attack, $"{label} 时血怒攻击加值不符（两档只取其一）。");
            _test.Eq(BonusDiceTotal(fixture, state, holder, enemy), dice, $"{label} 时血怒附伤不符（替换组只取最高）。");
        }

        holder.SetCurrentHp(25);
        ApplyRangedWeaponProjection(holder);
        _test.Eq(AttackBonusDelta(fixture, state, holder, enemy), 0, "远程武器不得获得血怒攻击加值。");
        _test.Eq(BonusDiceTotal(fixture, state, holder, enemy), 0, "远程武器不得获得血怒附伤。");
    }

    private void TestSixPieceFrenzy()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("frenzy", AllMembers());
        PrimeMelee(holder, hp: 80, maxHp: 100);
        BattleUnitState enemy = BuildEnemyUnit("frenzy_enemy", new Vector2I(4, 3));
        BattleUnitState unmarked = BuildEnemyUnit("frenzy_unmarked", new Vector2I(3, 4));
        BattleState state = fixture.SetupBattle("blood_knight_frenzy", holder, enemy, unmarked);

        BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, FrenzySkillId, FrenzyBindingId);
        _test.True(entry != null && !entry.IsSelectable, "HP 高于 50% 时血之狂怒应可见但不可用。");

        holder.SetCurrentHp(40);
        entry = FindEntry(fixture, holder, state, FrenzySkillId, FrenzyBindingId);
        _test.True(entry?.IsSelectable == true, "HP 不高于 50% 时血之狂怒应可用。");
        if (entry == null)
            return;
        IssueSkill(fixture, holder, holder, entry, FrenzySkillId, state);
        _test.Eq(holder.GetCurrentAp(), 2, "血之狂怒应消耗 1 AP。");
        BattleStatusEffectState frenzy = holder.GetStatusEffect(FrenzyStatusId);
        _test.True(frenzy != null, "血之狂怒应施加形态状态。");
        _test.Eq(frenzy?.duration ?? -1, 120, "血之狂怒应持续 120 TU。");
        _test.True(frenzy?.remove_on_source_deactivated == true, "血之狂怒应在套装失效时清除。");
        _test.True(
            FindEntry(fixture, holder, state, FrenzySkillId, FrenzyBindingId)?.IsSelectable == false,
            "血之狂怒每场战斗只能使用一次。"
        );

        holder.SetCurrentHp(100);
        _test.Eq(AttackBonusDelta(fixture, state, holder, enemy), 2, "狂怒期间满血也应锁定血怒 +2。");
        _test.Eq(BonusDiceTotal(fixture, state, holder, enemy), 8, "狂怒期间满血也应锁定血怒 2D4。");

        holder.SetCurrentHp(50);
        ResolveWeaponHit(fixture, holder, enemy, state, power: 40);
        _test.Eq(holder.GetCurrentHp(), 60, "狂怒期间吸血应按 30% 且每击最多 10。");

        EquipmentInstanceState necklace = holder.GetEquipmentView().PopEquippedInstance("necklace");
        _test.True(necklace != null, "前提：项链应已装备。");
        fixture.Runtime._unit_factory.RefreshEquipmentProjection(holder);
        _test.False(holder.HasStatusEffect(FrenzyStatusId), "不足 6 件时血之狂怒应立即结束。");
        holder.SetCurrentHp(100);
        _test.Eq(AttackBonusDelta(fixture, state, holder, unmarked), 0, "拆套后满血不应保留血怒加值。");
        _test.Eq(AttackBonusDelta(fixture, state, holder, enemy), 1, "拆套后头盔对已标记猎物的 +1 仍独立生效。");
    }

    private void TestHeadPreyMark()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("prey", new[] { HeadIndex });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        _test.Eq(MitigationOrEmpty(holder, "negative_energy"), new StringName("half"), "头盔应提供 negative_energy 半伤。");
        BattleUnitState first = BuildEnemyUnit("prey_first", new Vector2I(4, 3));
        BattleUnitState second = BuildEnemyUnit("prey_second", new Vector2I(3, 4));
        BattleUnitState undead = BuildEnemyUnit("prey_undead", new Vector2I(2, 3), "undead");
        BattleState state = fixture.SetupBattle("blood_knight_prey", holder, first, second, undead);

        _test.Eq(AttackBonusDelta(fixture, state, holder, first), 0, "未标记前不应有猎物加值。");
        ResolveWeaponHit(fixture, holder, first, state, power: 4);
        _test.True(first.HasStatusEffect(PreyStatusId), "近战命中有血目标后应标记为猎物。");
        _test.Eq(first.GetStatusEffect(PreyStatusId)?.duration ?? -1, 120, "猎物标记应持续 120 TU。");
        _test.Eq(AttackBonusDelta(fixture, state, holder, first), 1, "对猎物的近战武器攻击应 +1。");
        _test.Eq(AttackBonusDelta(fixture, state, holder, second), 0, "非猎物目标不应获得加值。");

        ResolveWeaponHit(fixture, holder, second, state, power: 4);
        _test.True(second.HasStatusEffect(PreyStatusId), "命中新目标应转移猎物标记。");
        _test.False(first.HasStatusEffect(PreyStatusId), "同一时间只能有一个猎物。");
        _test.Eq(AttackBonusDelta(fixture, state, holder, first), 0, "旧猎物不应保留加值。");

        ResolveWeaponHit(fixture, holder, undead, state, power: 4);
        _test.False(undead.HasStatusEffect(PreyStatusId), "无血目标不得被品血标记。");
        _test.True(second.HasStatusEffect(PreyStatusId), "命中无血目标不应夺走现有猎物。");
    }

    private void TestBodyBloodReserve()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("reserve", new[] { BodyIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        BattleUnitState enemy = BuildEnemyUnit("reserve_enemy", new Vector2I(4, 3));
        BattleUnitState undead = BuildEnemyUnit("reserve_undead", new Vector2I(3, 4), "undead");
        BattleState state = fixture.SetupBattle("blood_knight_reserve", holder, enemy, undead);

        BattleAvailableSkillEntry mend = FindEntry(fixture, holder, state, MendSkillId, ReserveBindingId);
        _test.True(mend != null && !mend.IsSelectable, "没有血能时血能回流不可用。");

        ResolveWeaponHit(fixture, holder, undead, state, power: 4);
        _test.Eq(ReserveStacks(holder), 0, "命中无血目标不得积累血能。");
        for (int hit = 1; hit <= 4; hit++)
            ResolveWeaponHit(fixture, holder, enemy, state, power: 4);
        _test.Eq(ReserveStacks(holder), 3, "血能最多 3 层。");
        _test.Eq(holder.GetStatusEffect(ReserveStatusId)?.duration ?? -1, 600, "每次获得血能应刷新为 600 TU。");

        mend = FindEntry(fixture, holder, state, MendSkillId, ReserveBindingId);
        _test.True(mend?.IsSelectable == true, "有血能时血能回流应可用。");
        if (mend == null)
            return;
        BattlePreview preview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, holder, mend, MendSkillId)
        );
        _test.True(preview?.allowed == true, $"血能回流预览应允许。logs={JoinLogs(preview)}");
        _test.Eq(holder.GetCurrentHp(), 50, "预览不得治疗。");
        _test.Eq(ReserveStacks(holder), 3, "预览不得消耗血能。");

        IssueSkill(fixture, holder, holder, mend, MendSkillId, state);
        _test.Eq(holder.GetCurrentHp(), 74, "3 层血能回流应恢复 3D8（固定骰 8+8+8）。");
        _test.Eq(ReserveStacks(holder), 0, "血能回流应消耗全部血能。");

        StartNextTurn(holder);
        ResolveWeaponHit(fixture, holder, enemy, state, power: 4);
        ResolveWeaponHit(fixture, holder, enemy, state, power: 4);
        BattleAvailableSkillEntry lance = FindEntry(fixture, holder, state, LanceSkillId, LanceBindingId);
        _test.True(lance?.IsSelectable == true, "有血能时血能倾泻应可用。");
        if (lance == null)
            return;
        int enemyHpBefore = enemy.GetCurrentHp();
        IssueSkill(fixture, holder, enemy, lance, LanceSkillId, state);
        _test.Eq(enemyHpBefore - enemy.GetCurrentHp(), 12, "2 层血能倾泻应造成 2D6（固定骰 6+6）。");
        _test.Eq(ReserveStacks(holder), 0, "血能倾泻应消耗全部血能。");
        _test.True(
            FindEntry(fixture, holder, state, MendSkillId, ReserveBindingId) != null,
            "倾泻后回流入口仍应存在（两者共用血能层数、各自计次）。"
        );

        StartNextTurn(holder);
        ResolveWeaponHit(fixture, holder, enemy, state, power: 4);
        mend = FindEntry(fixture, holder, state, MendSkillId, ReserveBindingId);
        IssueSkill(fixture, holder, holder, mend, MendSkillId, state);
        StartNextTurn(holder);
        ResolveWeaponHit(fixture, holder, enemy, state, power: 4);
        _test.True(
            FindEntry(fixture, holder, state, MendSkillId, ReserveBindingId)?.IsSelectable == false,
            "血能回流每场战斗最多两次。"
        );
    }

    private void TestHandsBloodSiphon()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("siphon", new[] { HandsIndex });
        PrimeMelee(holder, hp: 50, maxHp: 100);
        BattleUnitState living = BuildEnemyUnit("siphon_living", new Vector2I(4, 3));
        BattleUnitState undead = BuildEnemyUnit("siphon_undead", new Vector2I(3, 4), "undead");
        BattleState state = fixture.SetupBattle("blood_knight_siphon", holder, living, undead);

        BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, SiphonSkillId, SiphonBindingId);
        _test.True(entry?.IsSelectable == true, "血吸应可用。");
        if (entry == null)
            return;

        living.ReplaceShieldStateTyped(
            20,
            20,
            100,
            "blood_siphon_preview_shield",
            living.unit_id,
            "test"
        );
        BattlePreview shieldPreview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, living, entry, SiphonSkillId)
        );
        _test.False(
            shieldPreview?.EquipmentAbilityPreviewTyped.Actions
                .SelectMany(action => action.HealingGrants)
                .Any() == true,
            "血吸伤害被护盾完全吸收时不得显示自疗。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "护盾分支预览不得治疗正式施法者。");
        _test.Eq(living.GetCurrentHp(), 300, "护盾分支预览不得伤害正式目标。");
        _test.Eq(living.GetShieldStateTyped().CurrentHp, 20, "护盾分支预览不得消耗正式护盾。");
        living.ReplaceShieldStateTyped(0, 0, -1, "", "", "");

        living.SetDamageResistanceTyped("negative_energy", "immune");
        BattlePreview immunePreview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, living, entry, SiphonSkillId)
        );
        _test.False(
            immunePreview?.EquipmentAbilityPreviewTyped.Actions
                .SelectMany(action => action.HealingGrants)
                .Any() == true,
            "血吸目标免疫 negative_energy 时不得显示自疗。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "免疫分支预览不得治疗正式施法者。");
        _test.Eq(living.GetCurrentHp(), 300, "免疫分支预览不得伤害正式目标。");
        living.ResetDamageResistancesTyped();

        living.SetCurrentHp(3);
        BattlePreview overkillPreview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, living, entry, SiphonSkillId)
        );
        BattleEquipmentHealingGrantPreview overkillHealing = overkillPreview
            ?.EquipmentAbilityPreviewTyped.Actions
            .SelectMany(action => action.HealingGrants)
            .SingleOrDefault(grant => grant.TargetUnitId == holder.unit_id);
        _test.Eq(overkillHealing?.ExpectedAmount ?? -1, 3, "血吸过量伤害只能按目标剩余3 HP显示自疗。");
        _test.Eq(
            overkillPreview?.EquipmentAbilityPreviewTyped.SourceUnitAfter?.GetCurrentHp() ?? -1,
            53,
            "血吸过量伤害应只把3点实际 HP 损失结算到预览副本。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "过量伤害分支预览不得治疗正式施法者。");
        _test.Eq(living.GetCurrentHp(), 3, "过量伤害分支预览不得击杀正式目标。");
        living.SetCurrentHp(300);

        BattlePreview preview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, living, entry, SiphonSkillId)
        );
        _test.True(preview?.allowed == true, $"血吸预览应允许。logs={JoinLogs(preview)}");
        BattleEquipmentHealingGrantPreview previewHealing = preview?.EquipmentAbilityPreviewTyped
            .Actions.SelectMany(action => action.HealingGrants)
            .SingleOrDefault(grant => grant.TargetUnitId == holder.unit_id);
        _test.Eq(preview?.DamagePreviewTyped?.MinDamage ?? -1, 2, "血吸预览应保留2D6最低伤害。");
        _test.Eq(preview?.DamagePreviewTyped?.MaxDamage ?? -1, 12, "血吸预览应保留2D6最高伤害。");
        _test.Eq(previewHealing?.ExpectedAmount ?? -1, 7, "血吸应按正式伤害预览的2D6期望值显示7点自疗。");
        _test.Eq(
            preview?.EquipmentAbilityPreviewTyped.SourceUnitAfter?.GetCurrentHp() ?? -1,
            57,
            "血吸装备反应预览副本应结算7点自疗。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "预览不得结算吸血。");
        _test.Eq(living.GetCurrentHp(), 300, "预览不得伤害目标。");

        BattleDetachedPreviewState zeroDamageState = BattleDetachedPreviewState.Create(state, holder);
        var zeroDamageActions = new List<BattleEquipmentAbilityActionPreviewResult>();
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ResolveGrantedSkillUsed(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = zeroDamageState.GetUnit(holder.unit_id),
                TargetUnit = zeroDamageState.GetUnit(living.unit_id),
                BattleState = zeroDamageState.State,
                BindingId = entry.EquipmentBindingId,
                GrantedActionId = entry.EquipmentGrantedActionId,
                SkillId = SiphonSkillId,
                SkillEntryId = entry.EntryRef.SkillEntryId,
                SkillOutcome = BattleEquipmentSkillUseOutcome.Empty,
                IsPreview = true,
                IsDetachedPreview = true,
                PreviewActionSink = zeroDamageActions.Add,
            }
        );
        _test.False(
            zeroDamageActions.SelectMany(action => action.HealingGrants).Any(),
            "血吸伤害结果为0时不得生成自疗预览。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "0伤害反应预览也不得修改正式战斗单位。");

        BattleDetachedPreviewState unsupportedState = BattleDetachedPreviewState.Create(state, holder);
        var unsupportedActions = new List<BattleEquipmentAbilityActionPreviewResult>();
        fixture.Runtime.GetEquipmentAbilityRuntimeService().ResolveGrantedSkillUsed(
            new BattleEquipmentAbilityGrantedSkillUsedContext
            {
                SourceUnit = unsupportedState.GetUnit(holder.unit_id),
                TargetUnit = unsupportedState.GetUnit(living.unit_id),
                BattleState = unsupportedState.State,
                BindingId = entry.EquipmentBindingId,
                GrantedActionId = entry.EquipmentGrantedActionId,
                SkillId = SiphonSkillId,
                SkillEntryId = entry.EntryRef.SkillEntryId,
                SkillOutcome = new BattleEquipmentSkillUseOutcome { HpDamageDealt = 12 },
                PreviewSkillOutcomeSupported = false,
                PreviewSkillOutcomeUnsupportedReason =
                    "granted_skill_outcome_preview_requires_single_target_direct_effect",
                IsPreview = true,
                IsDetachedPreview = true,
                PreviewActionSink = unsupportedActions.Add,
            }
        );
        BattleEquipmentAbilityActionPreviewResult unsupportedHeal = unsupportedActions
            .SingleOrDefault(action => action.ActionKind == new StringName("heal_from_fact"));
        _test.True(unsupportedHeal != null, "不支持的伤害形状仍应返回吸血动作预览结果。");
        _test.False(unsupportedHeal?.Supported == true, "不支持的伤害形状不得伪造吸血预览。");
        _test.Eq(
            unsupportedHeal?.UnsupportedReason ?? "",
            "granted_skill_outcome_preview_requires_single_target_direct_effect",
            "不支持的伤害形状应保留 typed reason。"
        );
        _test.False(
            unsupportedHeal?.HealingGrants.Any() == true,
            "不支持的伤害形状不得生成治疗授予。"
        );
        _test.Eq(holder.GetCurrentHp(), 50, "不支持分支预览不得修改正式战斗单位。");

        IssueSkill(fixture, holder, living, entry, SiphonSkillId, state);
        _test.Eq(living.GetCurrentHp(), 288, "血吸应造成 2D6（固定骰 12）。");
        _test.Eq(holder.GetCurrentHp(), 62, "血吸应恢复等同实际伤害的 12 HP。");

        StartNextTurn(holder);
        entry = FindEntry(fixture, holder, state, SiphonSkillId, SiphonBindingId);
        IssueSkill(fixture, holder, undead, entry, SiphonSkillId, state);
        _test.Eq(undead.GetCurrentHp(), 288, "血吸对无血生物仍造成伤害。");
        _test.Eq(holder.GetCurrentHp(), 56, "对无血生物使用不回血，并受到 1D6 psychic 反噬（固定骰 6）。");
        _test.True(
            FindEntry(fixture, holder, state, SiphonSkillId, SiphonBindingId)?.IsSelectable == false,
            "血吸每场战斗最多两次。"
        );
    }

    private void TestFeetBloodTrail()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("trail", new[] { FeetIndex });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState healthy = BuildEnemyUnit("trail_healthy", new Vector2I(4, 3));
        BattleUnitState wounded = BuildEnemyUnit("trail_wounded", new Vector2I(3, 4));
        BattleState state = fixture.SetupBattle("blood_knight_trail", holder, healthy, wounded);
        wounded.SetCurrentHp(140);

        ResolveWeaponHit(fixture, holder, healthy, state, power: 4);
        _test.False(holder.HasStatusEffect(TrailStatusId), "命中生命高于 50% 的目标不应循血。");

        ApplyStatus(healthy, BleedStatusId, 120);
        ResolveWeaponHit(fixture, holder, healthy, state, power: 4);
        _test.True(holder.HasStatusEffect(TrailStatusId), "命中正在放血的目标应循血。");
        holder.EraseStatusEffect(TrailStatusId);

        ResolveWeaponHit(fixture, holder, wounded, state, power: 4);
        BattleStatusEffectState trail = holder.GetStatusEffect(TrailStatusId);
        _test.True(trail != null, "命中生命不高于 50% 的目标应循血。");
        _test.Eq(trail?.duration ?? -1, 80, "循血应持续 80 TU。");
        _test.Eq(trail?.move_point_capacity_delta ?? 0, 1, "循血应使移动点上限 +1。");
    }

    private void TestCloakBacklashAndMist()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("cloak", new[] { CloakIndex });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        _test.Eq(MitigationOrEmpty(holder, "negative_energy"), new StringName("half"), "斗篷应提供 negative_energy 半伤。");
        BattleUnitState melee = BuildEnemyUnit("cloak_melee", new Vector2I(4, 3));
        BattleUnitState archer = BuildEnemyUnit("cloak_archer", new Vector2I(3, 5));
        BattleUnitState far = BuildEnemyUnit("cloak_far", new Vector2I(6, 3));
        ApplyRangedWeaponProjection(archer);
        BattleState state = fixture.SetupBattle("blood_knight_cloak", holder, melee, archer, far);

        ResolveWeaponHit(fixture, melee, holder, state, power: 4);
        _test.Eq(melee.GetCurrentHp(), 294, "近战命中斗篷持有者的攻击者应受到 1D6（固定骰 6）反噬。");
        ResolveWeaponHit(fixture, archer, holder, state, power: 4);
        _test.Eq(archer.GetCurrentHp(), 300, "远程攻击者不受反噬。");

        StartNextTurn(holder);
        BattleAvailableSkillEntry mist = FindEntry(fixture, holder, state, MistSkillId, BacklashBindingId);
        _test.True(mist?.IsSelectable == true, "血雾应可用。");
        if (mist == null)
            return;
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = holder.unit_id,
            skill_entry_id = mist.EntryRef.SkillEntryId,
            skill_id = MistSkillId,
            target_coord = holder.GetAnchorCoord(),
        };
        ForceUnitActing(state, holder);
        fixture.Runtime.IssueCommand(command);
        _test.Eq(holder.GetCurrentAp(), 1, "血雾应消耗 2 AP。");
        BattleStatusEffectState shrouded = melee.GetStatusEffect(MistStatusId);
        _test.True(shrouded != null, "半径 2 格内的敌人应获得血雾遮蔽。");
        _test.Eq(shrouded?.duration ?? -1, 120, "血雾遮蔽应持续 120 TU。");
        _test.True(archer.HasStatusEffect(MistStatusId), "距离 2 格的敌人同样在血雾范围内。");
        _test.False(far.HasStatusEffect(MistStatusId), "半径外的敌人不受影响。");
        _test.False(holder.HasStatusEffect(MistStatusId), "穿戴者自身不受血雾遮蔽。");
        _test.True(
            HasTimedTerrain(state, holder.GetAnchorCoord(), MistStatusId),
            "血雾中心格应成为困难地形。"
        );
        _test.True(
            FindEntry(fixture, holder, state, MistSkillId, BacklashBindingId)?.IsSelectable == false,
            "血雾每世界日只能使用一次。"
        );
    }

    private void TestNecklaceHeartResonance()
    {
        using BloodKnightFixture fixture = BloodKnightFixture.Build();
        BattleUnitState holder = fixture.BuildSetUnit("heart", new[] { NecklaceIndex });
        PrimeMelee(holder, hp: 100, maxHp: 100);
        BattleUnitState target = BuildEnemyUnit("heart_target", new Vector2I(6, 3));
        BattleUnitState undead = BuildEnemyUnit("heart_undead", new Vector2I(3, 6), "undead");
        BattleState state = fixture.SetupBattle("blood_knight_heart", holder, target, undead);

        BattleAvailableSkillEntry entry = FindEntry(fixture, holder, state, HeartSkillId, HeartBindingId);
        _test.True(entry?.IsSelectable == true, "心脉共振应可用。");
        if (entry == null)
            return;
        BattlePreview undeadPreview = fixture.Runtime.PreviewCommand(
            WeaponAbilityCommandTestSupport.BuildUnitSkillCommand(holder, undead, entry, HeartSkillId)
        );
        _test.False(undeadPreview?.allowed == true, "无血生物不是心脉共振的合法目标。");

        TrueRandomSeedService.ConfigureDeterministicForTests(17); // 首个豁免骰为自然 20。
        IssueSkill(fixture, holder, target, entry, HeartSkillId, state);
        TrueRandomSeedService.ClearDeterministicForTests();
        _test.False(target.HasStatusEffect(BleedStatusId), "豁免成功时不得放血。");
        _test.True(
            FindEntry(fixture, holder, state, HeartSkillId, HeartBindingId)?.IsSelectable == false,
            "心脉共振每场战斗只能使用一次。"
        );

        using BloodKnightFixture failFixture = BloodKnightFixture.Build();
        BattleUnitState failHolder = failFixture.BuildSetUnit("heart_fail", new[] { NecklaceIndex });
        PrimeMelee(failHolder, hp: 100, maxHp: 100);
        BattleUnitState failTarget = BuildEnemyUnit("heart_fail_target", new Vector2I(6, 3));
        BattleState failState = failFixture.SetupBattle("blood_knight_heart_fail", failHolder, failTarget);
        BattleAvailableSkillEntry failEntry = FindEntry(failFixture, failHolder, failState, HeartSkillId, HeartBindingId);
        TrueRandomSeedService.ConfigureDeterministicForTests(29); // 首个豁免骰为自然 1。
        IssueSkill(failFixture, failHolder, failTarget, failEntry, HeartSkillId, failState);
        TrueRandomSeedService.ClearDeterministicForTests();
        BattleStatusEffectState bleed = failTarget.GetStatusEffect(BleedStatusId);
        _test.True(bleed != null, "豁免失败应放血。");
        _test.Eq(bleed?.duration ?? -1, 120, "放血应持续 120 TU。");
        _test.Eq(bleed?.tick_interval_tu ?? -1, 40, "放血应每 40 TU 结算一次。");
        _test.Eq(bleed?.timeline_damage_dice_count ?? -1, 1, "放血每跳应为 1D6。");
        _test.Eq(bleed?.timeline_damage_dice_sides ?? -1, 6, "放血每跳应为 1D6。");
    }

    private void AssertItem(
        BloodKnightFixture fixture,
        StringName itemId,
        string slotId,
        int price,
        int maxDexBonus,
        params (StringName AttributeId, int Value)[] modifiers
    )
    {
        _test.True(fixture.Items.TryGetValue(itemId, out ItemDefinition item), $"真实内容快照缺少血骑士成员 {itemId}。");
        if (item == null)
            return;
        _test.Eq(item.EquipmentSlotIds.Count, 1, $"{itemId} 应只有一个允许槽位。");
        _test.Eq(item.EquipmentSlotIds[0], slotId, $"{itemId} 应落在 {slotId} 槽位。");
        _test.Eq(item.BuyPrice, price, $"{itemId} 买入价格不符。");
        _test.Eq(item.SellPrice, price / 2, $"{itemId} 卖出价格不符。");
        _test.Eq(item.MaxDexBonus, maxDexBonus, $"{itemId} max_dex_bonus 不符。");
        _test.True(ContainsStringName(item.Tags, SetId), $"{itemId} 应带 blood_knight_set 检索标签。");
        _test.False(
            ContainsStringName(item.Tags, WorldUniqueEquipmentContentRules.WorldUniqueEquipmentTag),
            $"{itemId} 是高级普通装备，不应声明世界唯一。"
        );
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
        BloodKnightFixture fixture,
        StringName bindingId,
        StringName skillId,
        EquipmentAbilityUsagePeriodKind period,
        int uses
    )
    {
        _test.True(fixture.Bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding), $"{bindingId} 应注册。");
        if (binding == null)
            return;
        _test.Eq(binding.GrantedActions.Count, 1, $"{bindingId} 应只授予一个主动动作。");
        _test.Eq(binding.GrantedActions[0].SkillId, skillId, $"{bindingId} 授予技能不符。");
        _test.Eq(binding.GrantedActions[0].UsagePeriodKind, period, $"{bindingId} 次数周期不符。");
        _test.Eq(binding.GrantedActions[0].MaxUsesPerPeriod, uses, $"{bindingId} 次数上限不符。");
    }

    private void AssertSkillCost(BloodKnightFixture fixture, StringName skillId, int apCost)
    {
        _test.True(fixture.Skills.TryGetValue(skillId, out SkillDefinition skill), $"{skillId} 应注册。");
        if (skill == null)
            return;
        _test.Eq(skill.CombatProfile.ApCost, apCost, $"{skillId} AP 消耗不符。");
        _test.Eq(skill.CombatProfile.MpCost, 0, $"{skillId} 不应消耗法力。");
        _test.Eq(skill.CombatProfile.StaminaCost, 0, $"{skillId} 不应消耗体力。");
    }

    private void IssueSkill(
        BloodKnightFixture fixture,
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

    private static void ResolveWeaponHit(
        BloodKnightFixture fixture,
        BattleUnitState attacker,
        BattleUnitState target,
        BattleState state,
        int power
    )
    {
        CombatEffectDefinition[] effects = { BuildWeaponEffect(power) };
        using var batch = new BattleEventBatch();
        BattleReactionRootTestHelper.ExecuteLogicalAttack(
            fixture.Runtime,
            batch,
            attacker,
            effects,
            actionContext => fixture.Resolver.ResolveAttackEffects(
                attacker,
                target,
                effects,
                new AttackCheckInput(forceHitNoCrit: true, skillId: TestSkillId),
                new AttackContext
                {
                    EventBatch = batch,
                    DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
                    Action = actionContext,
                    BattleState = state,
                    SkillId = TestSkillId,
                }
            )
        );
    }

    private static int AttackBonusDelta(
        BloodKnightFixture fixture,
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
                    "blood_knight_attack_bonus",
                    force_hit_no_crit: false
                )
            )
            .GetEffectiveModifierDelta();
    }

    private static int BonusDiceTotal(
        BloodKnightFixture fixture,
        BattleState state,
        BattleUnitState holder,
        BattleUnitState target
    )
    {
        AttackEffectResolutionResult result = fixture.Resolver.ResolveEffects(
            holder,
            target,
            new[] { BuildWeaponEffect(4) },
            DamageResolutionContext
                .Create(
                    criticalHit: false,
                    attackSuccess: true,
                    secondaryHitSuccess: false,
                    skillId: TestSkillId
                )
                .WithBattleState(state)
                .WithDamageOriginKind(
                    BattleDamageOriginContentRules.ResolveProducerOrigin(
                        BattleDamageOriginKind.MainDirectEffect,
                        holder,
                        target
                    )
                )
                .WithAttackCheck()
        );
        return (result.DamageEvents ?? Array.Empty<DamageEventResult>()).Sum(
            damageEvent => damageEvent.BonusDamageDice.Total
        );
    }

    private static BattleAvailableSkillEntry FindEntry(
        BloodKnightFixture fixture,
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

    private static bool HasTimedTerrain(BattleState state, Vector2I coord, StringName effectId)
    {
        BattleCellState cell = state.GetCell(coord);
        return cell?.timed_terrain_effects.Any(
            effect => effect?.effect_id == effectId && effect.move_cost_delta > 0
        ) == true;
    }

    private static int ReserveStacks(BattleUnitState unit) =>
        unit.GetStatusEffect(ReserveStatusId)?.stacks ?? 0;

    private static int[] AllMembers() =>
        Enumerable.Range(0, Members.Length).ToArray();

    private static bool ContainsStringName(IEnumerable<StringName> values, StringName expected) =>
        values?.Any(value => value == expected) == true;

    private static StringName MitigationOrEmpty(BattleUnitState unit, StringName damageTag) =>
        unit != null && unit.TryGetDamageResistanceTyped(damageTag, out StringName tier)
            ? ProgressionDataUtils.to_string_name(tier)
            : new StringName("");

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

    private static string JoinLogs(BattlePreview preview) =>
        string.Join(" | ", preview?.LogLinesTyped ?? Array.Empty<string>());

    private static void PrimeMelee(BattleUnitState unit, int hp, int maxHp)
    {
        unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, maxHp);
        unit.SetCombatResources(hp, mp: 30, stamina: 30, aura: 0, ap: 3, movePoints: 4);
        unit.SetAnchorCoord(new Vector2I(3, 3));
        SetFixedMeleeWeapon(unit);
    }

    private static void SetFixedMeleeWeapon(BattleUnitState unit)
    {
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
                weapon_item_id = "blood_knight_test_bow",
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
        unit.SetCombatResources(300, mp: 0, stamina: 0, aura: 0, ap: 2, movePoints: 2);
        unit.SetAnchorCoord(coord);
        unit.SetUnarmedWeaponProjectionTyped();
        unit.SetEquipmentView(new EquipmentState());
        if (creatureTag != null && creatureTag != "")
            unit.ReplaceCreatureTypeTagsTyped(new StringName[] { creatureTag });
        return unit;
    }

    private sealed class BloodKnightFixture : IDisposable
    {
        private readonly CharacterManagementModule _characterManagement;
        private readonly PartyState _partyState;
        private bool _disposed;

        private BloodKnightFixture(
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

        internal static BloodKnightFixture Build()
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
                return new BloodKnightFixture(characterManagement, partyState, runtime, resolver, snapshot);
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
                throw new InvalidOperationException("Blood knight fixture must build exactly one ally.");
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
            BattleTestFixture.InstallUnits(state, new[] { ally }, enemies);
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
