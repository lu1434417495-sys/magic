using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_iron_bulwark_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "iron_bulwark_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        try
        {
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            IReadOnlyDictionary<StringName, ItemDefinition> items = session.GetItemDefsTyped();
            IReadOnlyDictionary<StringName, TraitDefinition> traits = session.GetTraitDefsTyped();
            IReadOnlyDictionary<StringName, GearSetDefinition> sets =
                session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            IReadOnlyDictionary<StringName, SkillDefinition> skills = session.GetSkillDefinitionsTyped();
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                session.GetEquipmentAbilityBindingDefinitionsTyped();

            _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "铁壁套装应通过正式内容快照加载。");
            if (set == null)
                return;

            StringName[] expectedIds =
            {
                "armor_iron_bulwark_head", "armor_iron_bulwark_body", "armor_iron_bulwark_hands",
                "armor_iron_bulwark_feet", "acc_iron_bulwark_cloak_9", "acc_iron_bulwark_necklace_9",
                "acc_iron_bulwark_ring_1_9", "acc_iron_bulwark_ring_2_9", "acc_iron_bulwark_trinket_9",
                "acc_iron_bulwark_badge_9",
            };
            string[] expectedSlots =
            {
                "head", "body", "hands", "feet", "cloak", "necklace", "ring_1", "ring_2",
                "special_trinket", "badge",
            };
            _test.True(set.MemberItemIds.SequenceEqual(expectedIds), "铁壁套装应固定包含十件指定装备且顺序稳定。");
            ItemDefinition[] members = expectedIds.Select(id => items.GetValueOrDefault(id)).Where(item => item != null).ToArray();
            _test.Eq(members.Length, 10, "十件铁壁装备都应存在于正式物品快照。");
            _test.Eq(members.Sum(item => item.BasePrice), 126000, "十件铁壁装备总价应为126000。");
            _test.Eq(SumModifier(members, "armor_ac_bonus"), 12, "铁壁静态护甲应合计+12。");
            _test.Eq(SumModifier(members, "deflection_bonus"), 1, "铁壁偏斜应合计+1。");
            _test.Eq(SumModifier(members, "hp_max"), 40, "铁壁固定最大生命应合计+40。");
            _test.Eq(SumModifier(members, "mp_max"), 10, "铁壁固定最大MP应合计+10。");
            _test.Eq(SumModifier(members, "constitution"), 1, "铁壁体质应合计+1。");

            AssertItemDefinition(items, "armor_iron_bulwark_head", "head", 19000, 0,
                ("armor_ac_bonus", 2), ("hp_max", 5));
            AssertItemDefinition(items, "armor_iron_bulwark_body", "body", 35000, 0,
                ("armor_ac_bonus", 8), ("hp_max", 15));
            AssertItemDefinition(items, "armor_iron_bulwark_hands", "hands", 15000, -1,
                ("armor_ac_bonus", 1));
            AssertItemDefinition(items, "armor_iron_bulwark_feet", "feet", 15000, -1,
                ("armor_ac_bonus", 1));
            AssertItemDefinition(items, "acc_iron_bulwark_cloak_9", "cloak", 10000, -1,
                ("deflection_bonus", 1), ("hp_max", 10));
            AssertItemDefinition(items, "acc_iron_bulwark_necklace_9", "necklace", 8000, -1,
                ("constitution", 1), ("hp_max", 10));
            AssertItemDefinition(items, "acc_iron_bulwark_ring_1_9", "ring_1", 6000, -1,
                ("mp_max", 5));
            AssertItemDefinition(items, "acc_iron_bulwark_ring_2_9", "ring_2", 6000, -1,
                ("mp_max", 5));
            AssertItemDefinition(items, "acc_iron_bulwark_trinket_9", "special_trinket", 7000, -1);
            AssertItemDefinition(items, "acc_iron_bulwark_badge_9", "badge", 5000, -1);

            AssertFixedSaves(items, traits, "armor_iron_bulwark_head", 0, 0);
            AssertFixedSaves(items, traits, "armor_iron_bulwark_body", 0, 0);
            AssertFixedSaves(items, traits, "armor_iron_bulwark_hands", 2, 0);
            AssertFixedSaves(items, traits, "armor_iron_bulwark_feet", 0, 2);
            AssertFixedSaves(items, traits, "acc_iron_bulwark_cloak_9", 0, 0);
            AssertFixedSaves(items, traits, "acc_iron_bulwark_necklace_9", 2, 0);
            AssertFixedSaves(items, traits, "acc_iron_bulwark_ring_1_9", 1, 0);
            AssertFixedSaves(items, traits, "acc_iron_bulwark_ring_2_9", 0, 1);
            AssertFixedSaves(items, traits, "acc_iron_bulwark_trinket_9", 0, 0);
            AssertFixedSaves(items, traits, "acc_iron_bulwark_badge_9", 0, 0);

            for (int index = 0; index < expectedIds.Length; index++)
            {
                ItemDefinition item = items.GetValueOrDefault(expectedIds[index]);
                if (item == null)
                    continue;
                _test.True(item.Tags.Contains(SetId), $"{item.ItemId} 应携带铁壁套装标签。");
                _test.True(item.Tags.Contains(new StringName("world_unique_equipment")), $"{item.ItemId} 应为世界唯一装备。");
                _test.True(item.EquipmentSlotIds.SequenceEqual(new[] { expectedSlots[index] }), $"{item.ItemId} 的装备槽位应固定。");
                _test.Eq(item.TraitRollGroups.Count, 0, $"{item.ItemId} 不应生成随机词条。");
                _test.True(item.IconAssetId != "", $"{item.ItemId} 应通过正式图标目录交叉验证。");
                _test.False(item.Description.Contains("站起", StringComparison.Ordinal), $"{item.ItemId} 不应宣称暂缓的站起检定优势。");
            }

            int conSave = SumSaveBonus(members, traits, "constitution");
            int strSave = SumSaveBonus(members, traits, "strength");
            _test.Eq(conSave, 5, "铁壁固定特性应合计提供体质豁免+5。");
            _test.Eq(strSave, 3, "铁壁固定特性应合计提供力量豁免+3。");

            _test.True(set.Thresholds.Select(entry => entry.RequiredPieceCount).SequenceEqual(new[] { 4, 6, 8, 10 }),
                "铁壁套装阈值应严格为4/6/8/10件。");
            GearSetThresholdDefinition fourPiece = set.Thresholds[0];
            _test.True(fourPiece.AttributeModifiers.Any(modifier =>
                    modifier.AttributeId == "character_hp_max_percent_bonus"
                    && modifier.Mode == "flat" && modifier.Value == 20),
                "四件套应使用纯人物生命百分比字段提供20%。");
            foreach (int pieceCount in new[] { 3, 4, 5, 6, 7, 8, 9, 10 })
                AssertThresholdActivation(items, set, pieceCount);
            AssertInvalidMembersDoNotCount(items, set);
            AssertCharacterHp(items, set, 4, 140, "四件套只放大100点人物生命，再叠加20点装备生命");
            AssertCharacterHp(items, set, 10, 160, "十件套只放大100点人物生命，再叠加40点装备生命");

            AssertSkill(skills, "equipment_iron_bulwark_raise_guard", 1, "self", 0, "self");
            AssertSkill(skills, "equipment_iron_bulwark_cover", 1, "ally", 1, "single_unit");
            AssertSkill(skills, "equipment_iron_bulwark_shield_wall", 2, "self", 0, "self");
            AssertSkill(skills, "equipment_iron_bulwark_sacrifice", 1, "ally", 1, "single_unit");
            AssertSkill(skills, "equipment_iron_bulwark_rally", 2, "self", 0, "self");
            AssertSkill(skills, "equipment_iron_bulwark_hold_ground", 1, "self", 0, "self");
            AssertSkill(skills, "equipment_iron_bulwark_fortress_form", 2, "self", 0, "self");

            AssertBindings(bindings);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            if (session != null)
            {
                session.UnloadActiveWorld();
                session.Dispose();
            }
            RequestTestExit(_test.Finish("Iron Bulwark production content regression"));
        }
    }

    private void AssertBindings(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        EquipmentCriticalDowngradeDefenseDefinition head = RequireProfile<EquipmentCriticalDowngradeDefenseDefinition>(bindings, "iron_bulwark_head_critical_downgrade");
        _test.Eq(head?.ChanceBasisPoints ?? 0, 5000, "头盔暴击降级概率应为50%。");

        EquipmentAdjacentArmorClassDefenseDefinition body = RequireProfile<EquipmentAdjacentArmorClassDefenseDefinition>(bindings, "iron_bulwark_body_formation");
        _test.True(body != null && body.TeamFilter == EquipmentDefenseTeamFilterKind.Ally && body.Radius == 1
            && body.MinUnitCount == 1 && body.MaxUnitCount == 2 && body.BonusPerUnit == 1 && body.MaximumBonus == 2,
            "胸甲应按1格内至多两个其他友方各提供AC+1。");

        EquipmentPreparedGuardDefenseDefinition hands = RequireProfile<EquipmentPreparedGuardDefenseDefinition>(bindings, "iron_bulwark_hands_raise_guard");
        _test.True(hands != null && hands.ActivationSkillId == "equipment_iron_bulwark_raise_guard"
            && hands.SelfReductionBasisPoints == 5000 && hands.MeleeOnly && hands.CooldownTu == 0,
            "护手应配置1 AP近战命中减半预备。");

        EquipmentControlImmunityDefenseDefinition feet = RequireProfile<EquipmentControlImmunityDefenseDefinition>(bindings, "iron_bulwark_feet_control_immunity");
        _test.True(feet != null && feet.ForcedMoveImmune && feet.ProneImmune && !feet.ShoveOnly,
            "重靴应免疫全部敌方强制位移与倒地。");

        EquipmentAbilityBindingDefinition cloak = RequireBinding(bindings, "iron_bulwark_cloak_defense");
        EquipmentAdjacentArmorClassDefenseDefinition encirclement = cloak?.GetProfiles<EquipmentDefenseProfileDefinition>().OfType<EquipmentAdjacentArmorClassDefenseDefinition>().SingleOrDefault();
        EquipmentCoverInterceptionDefenseDefinition cover = cloak?.GetProfiles<EquipmentDefenseProfileDefinition>().OfType<EquipmentCoverInterceptionDefenseDefinition>().SingleOrDefault();
        _test.True(encirclement != null && encirclement.TeamFilter == EquipmentDefenseTeamFilterKind.Enemy
            && encirclement.MinUnitCount == 2 && encirclement.MaxUnitCount == 3 && encirclement.MaximumBonus == 3,
            "斗篷应在相邻敌人达到2名后按敌人数提供至多AC+3。");
        _test.True(cover != null && cover.ActivationSkillId == "equipment_iron_bulwark_cover"
            && cover.TargetRadius == 1 && cover.CancelDirectHit, "斗篷掩护应取消1格友方下一次直接命中。");

        EquipmentLowHpRecoveryDefenseDefinition recovery = RequireProfile<EquipmentLowHpRecoveryDefenseDefinition>(bindings, "iron_bulwark_necklace_unyielding_soul");
        _test.True(recovery != null && recovery.ThresholdPercent == 20
            && recovery.UsagePeriodKind == "per_world_day" && recovery.MaxUsesPerPeriod == 1
            && recovery.UsageKey == "bulwark.necklace.unyielding_soul"
            && recovery.ExternalPositiveDamageOnly && recovery.RequireSurviving,
            "项链应配置真实跨越20%阈值、存活且每日一次的外部正伤害恢复。");
        _test.True(recovery?.RecoveryDice?.Terms.Count == 1
            && recovery.RecoveryDice.Terms[0].DiceCount == 2 && recovery.RecoveryDice.Terms[0].DiceSides == 10,
            "项链恢复骰应为2D10。");

        EquipmentAbilityBindingDefinition ring1 = RequireBinding(bindings, "iron_bulwark_ring_1_stand_and_wall");
        EquipmentStationaryDefenseDefinition stationary = ring1?.GetProfiles<EquipmentDefenseProfileDefinition>().OfType<EquipmentStationaryDefenseDefinition>().SingleOrDefault();
        EquipmentTemporaryAllyDefenseDefinition wall = ring1?.GetProfiles<EquipmentDefenseProfileDefinition>().OfType<EquipmentTemporaryAllyDefenseDefinition>().SingleOrDefault();
        _test.True(stationary != null && stationary.ArmorClassBonus == 1 && !stationary.ForcedMoveImmune && !stationary.ProneImmune,
            "坚守戒指的驻足效果应只提供AC+1。");
        _test.True(wall != null && wall.Radius == 3 && wall.DurationTu == 300 && wall.ArmorClassBonus == 1
            && wall.ForcedMoveImmune && !wall.ProneImmune && wall.ShoveOnly,
            "盾墙应为3格内其他友方提供300 TU的AC+1与推搡免疫。");

        EquipmentDamageRedirectDefenseDefinition sacrifice = RequireProfile<EquipmentDamageRedirectDefenseDefinition>(bindings, "iron_bulwark_ring_2_sacrifice");
        _test.True(sacrifice != null && sacrifice.TargetRadius == 1 && sacrifice.AttackBonusOnHpLoss == 2,
            "牺牲应保护1格友方，并在穿戴者实际失血后提供攻击+2。");

        EquipmentTemporaryAllyRallyDefinition rally = RequireProfile<EquipmentTemporaryAllyRallyDefinition>(bindings, "iron_bulwark_trinket_rally");
        _test.True(rally != null && rally.Radius == 3 && rally.DurationTu == 300
            && rally.AttackBonus == 2 && rally.SaveBonus == 2,
            "鼓舞应为3格内其他友方提供300 TU攻击与六类属性豁免+2。");

        EquipmentControlSaveBonusDefenseDefinition set4 = RequireProfile<EquipmentControlSaveBonusDefenseDefinition>(bindings, "iron_bulwark_4_iron_bone_oath");
        _test.True(set4 != null && set4.Bonus == 2 && set4.ForcedMove && set4.Prone,
            "四件套应为强制位移与倒地正式豁免提供+2。");
        EquipmentStationaryDefenseDefinition set6 = RequireProfile<EquipmentStationaryDefenseDefinition>(bindings, "iron_bulwark_6_unretreating_formation");
        _test.True(set6 != null && set6.ArmorClassBonus == 1 && set6.ForcedMoveImmune && set6.ProneImmune,
            "六件套驻足时应提供AC+1并免疫强制位移与倒地。");
        EquipmentPreparedGuardDefenseDefinition set8 = RequireProfile<EquipmentPreparedGuardDefenseDefinition>(bindings, "iron_bulwark_8_hold_the_line");
        _test.True(set8 != null && set8.ActivationSkillId == "equipment_iron_bulwark_hold_ground"
            && set8.SelfReductionBasisPoints == 5000 && set8.AllyReductionBasisPoints == 2500
            && set8.AllyRadius == 2 && set8.MaxAllies == 3 && set8.FrontOnly && set8.CooldownTu == 120,
            "八件套应配置前方整次保护、50%/25%减伤、至多3名友方及120 TU冷却。");
        EquipmentFortressFormDefenseDefinition set10 = RequireProfile<EquipmentFortressFormDefenseDefinition>(bindings, "iron_bulwark_10_last_wall");
        _test.True(set10 != null && set10.DurationTu == 300 && set10.AuraRadius == 2
            && set10.AuraReplacementGroupId == "bulwark_aura_ac"
            && set10.AllyArmorClassBonus == 1 && set10.ForcedMoveImmune && set10.ProneImmune
            && set10.AutoGuardIntervalTu == 60 && set10.SelfReductionBasisPoints == 5000
            && set10.AllyReductionBasisPoints == 2500 && set10.MaxAllies == 3 && set10.FrontOnly
            && set10.CriticalDowngradeChanceBasisPoints == 5000,
            "十件套移动要塞的300 TU光环、AC替换组、60 TU自动防守及50%暴击降级应完整投影。");

        AssertGrant(bindings, "iron_bulwark_hands_raise_guard", "equipment_iron_bulwark_raise_guard", EquipmentAbilityUsagePeriodKind.None, 0);
        AssertGrant(bindings, "iron_bulwark_cloak_defense", "equipment_iron_bulwark_cover", EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        AssertGrant(bindings, "iron_bulwark_ring_1_stand_and_wall", "equipment_iron_bulwark_shield_wall", EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        AssertGrant(bindings, "iron_bulwark_ring_2_sacrifice", "equipment_iron_bulwark_sacrifice", EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        AssertGrant(bindings, "iron_bulwark_trinket_rally", "equipment_iron_bulwark_rally", EquipmentAbilityUsagePeriodKind.PerWorldDay, 1);
        AssertGrant(bindings, "iron_bulwark_8_hold_the_line", "equipment_iron_bulwark_hold_ground", EquipmentAbilityUsagePeriodKind.None, 0);
        AssertGrant(bindings, "iron_bulwark_10_last_wall", "equipment_iron_bulwark_fortress_form", EquipmentAbilityUsagePeriodKind.PerBattle, 1);

        EquipmentAbilityBindingDefinition trinket = RequireBinding(bindings, "iron_bulwark_trinket_rally");
        EquipmentAbilityBindingDefinition badge = RequireBinding(bindings, "iron_bulwark_badge_checks");
        AssertExploration(trinket, "persuasion", 2, "bulwark_persuasion");
        AssertExploration(trinket, "athletics", 2, "bulwark_athletics");
        AssertExploration(badge, "intimidation", 2, "bulwark_intimidation");
        AssertExploration(badge, "persuasion", 2, "bulwark_persuasion");
    }

    private T RequireProfile<T>(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, StringName bindingId)
        where T : EquipmentDefenseProfileDefinition
    {
        EquipmentAbilityBindingDefinition binding = RequireBinding(bindings, bindingId);
        T profile = binding?.GetProfiles<EquipmentDefenseProfileDefinition>().OfType<T>().SingleOrDefault();
        _test.True(profile != null, $"{bindingId} 应投影 {typeof(T).Name}。");
        return profile;
    }

    private EquipmentAbilityBindingDefinition RequireBinding(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName bindingId
    )
    {
        _test.True(bindings.TryGetValue(bindingId, out EquipmentAbilityBindingDefinition binding), $"正式快照应包含绑定 {bindingId}。");
        return binding;
    }

    private void AssertGrant(
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings,
        StringName bindingId,
        StringName skillId,
        EquipmentAbilityUsagePeriodKind period,
        int maxUses
    )
    {
        EquipmentGrantedActionDefinition grant = RequireBinding(bindings, bindingId)?.GrantedActions.SingleOrDefault();
        _test.True(grant != null && grant.SkillId == skillId && grant.UsagePeriodKind == period
            && grant.MaxUsesPerPeriod == maxUses, $"{bindingId} 的授予技能、周期与次数应匹配设计。");
    }

    private void AssertExploration(EquipmentAbilityBindingDefinition binding, StringName checkKind, int bonus, StringName group)
    {
        _test.True(binding?.GetProfiles<EquipmentExplorationModifierDefinition>().Any(modifier => modifier.CheckKind == checkKind
            && modifier.Bonus == bonus && modifier.ReplacementGroupId == group) == true,
            $"{binding?.BindingId} 应提供 {checkKind}+{bonus} 并使用替换组 {group}。");
    }

    private void AssertSkill(
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        StringName skillId,
        int ap,
        StringName team,
        int range,
        StringName selection
    )
    {
        _test.True(skills.TryGetValue(skillId, out SkillDefinition skill), $"正式技能快照应包含 {skillId}。");
        CombatSkillDefinition combat = skill?.CombatProfile;
        _test.True(combat != null && combat.ApCost == ap && combat.MpCost == 0
            && combat.TargetTeamFilter == team && combat.RangeValue == range
            && combat.TargetSelectionMode == selection && combat.CastingTimeTu == 0
            && combat.RequiresLos == (selection == new StringName("single_unit")),
            $"{skillId} 的AP、MP、读条、LOS、目标阵营、射程与目标模式应正确。");
    }

    private void AssertThresholdActivation(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set,
        int pieceCount
    )
    {
        EquipmentState equipment = BuildEquipment(items, set, pieceCount, out _);
        GearSetEvaluationSnapshot snapshot = GearSetEvaluationService.Evaluate(equipment, items,
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set });
        bool[] actual = snapshot.ActiveSets.Single().Thresholds.Select(entry => entry.IsActive).ToArray();
        bool[] expected = { pieceCount >= 4, pieceCount >= 6, pieceCount >= 8, pieceCount >= 10 };
        _test.True(actual.SequenceEqual(expected), $"正式套装计算器应在{pieceCount}件时只激活对应阈值。");
    }

    private void AssertCharacterHp(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set,
        int pieceCount,
        int expectedHp,
        string label
    )
    {
        EquipmentState equipment = BuildEquipment(items, set, pieceCount, out List<AttributeModifierDefinition> direct);
        GearSetEvaluationSnapshot snapshot = GearSetEvaluationService.Evaluate(equipment, items,
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set });
        direct.AddRange(snapshot.AttributeModifiers);
        UnitProgress progress = new() { unit_id = $"iron_bulwark_hp_{pieceCount}" };
        progress.unit_base_attributes.SetAttributeValue(AttributeService.HP_MAX, 100);
        AttributeService attributes = new();
        attributes.SetupContext(new AttributeSourceContext { unit_progress = progress, equipment_state = direct });
        _test.Eq(attributes.GetTotalValue(AttributeService.HP_MAX), expectedHp, label);
    }

    private void AssertInvalidMembersDoNotCount(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set
    )
    {
        EquipmentState broken = BuildEquipment(items, set, 4, out _);
        broken.GetEquippedInstance("head").current_durability = 0;
        GearSetEvaluationSnapshot brokenSnapshot = GearSetEvaluationService.Evaluate(broken, items,
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set });
        _test.Eq(brokenSnapshot.ActiveSets.Single().EquippedPieceCount, 3,
            "耐久归零的铁壁成员不得计入套装件数。");
        _test.False(brokenSnapshot.ActiveSets.Single().Thresholds[0].IsActive,
            "四件中一件破损时不得激活四件套。");

        EquipmentState wrongFootprint = BuildEquipment(items, set, 3, out _);
        StringName headId = set.MemberItemIds[0];
        EquipmentInstanceState duplicateHead = EquipmentInstanceState.CreateInstance(headId, "iron_bulwark_wrong_footprint");
        duplicateHead.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
        duplicateHead.current_durability = 200;
        _test.True(wrongFootprint.SetEquippedEntry("cloak", headId, new[] { new StringName("cloak") }, duplicateHead),
            "测试夹具应能构造错误槽位与footprint的边界输入。");
        GearSetEvaluationSnapshot wrongSnapshot = GearSetEvaluationService.Evaluate(wrongFootprint, items,
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set });
        _test.Eq(wrongSnapshot.ActiveSets.Single().EquippedPieceCount, 3,
            "重复物品ID且槽位/footprint错误的条目不得增加套装件数。");
        _test.False(wrongSnapshot.ActiveSets.Single().Thresholds[0].IsActive,
            "错误槽位或重复ID不得伪造四件套。");
    }

    private EquipmentState BuildEquipment(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set,
        int pieceCount,
        out List<AttributeModifierDefinition> modifiers
    )
    {
        EquipmentState equipment = new();
        modifiers = new List<AttributeModifierDefinition>();
        for (int index = 0; index < pieceCount; index++)
        {
            StringName itemId = set.MemberItemIds[index];
            ItemDefinition item = items[itemId];
            StringName slot = item.EquipmentSlotIds[0];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(itemId, $"iron_bulwark_{pieceCount}_{index}");
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            _test.True(equipment.SetEquippedEntry(slot, itemId, item.GetEquipmentSlotIdsTyped(), instance), $"应能装备测试成员 {itemId}。");
            modifiers.AddRange(item.AttributeModifiers);
        }
        return equipment;
    }

    private static int SumModifier(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId && modifier.Mode == "flat")
            .Sum(modifier => modifier.Value);

    private static int SumSaveBonus(
        IEnumerable<ItemDefinition> items,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        StringName saveAbility
    ) => items.SelectMany(item => item.TraitIds)
        .Where(traits.ContainsKey)
        .SelectMany(traitId => traits[traitId].SaveBonusEntries)
        .Where(entry => entry.SaveAbility == saveAbility)
        .Sum(entry => entry.Bonus);

    private void AssertItemDefinition(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        StringName itemId,
        string slotId,
        int price,
        int maxDexBonus,
        params (StringName AttributeId, int Value)[] modifiers
    )
    {
        _test.True(items.TryGetValue(itemId, out ItemDefinition item), $"正式快照缺少铁壁成员 {itemId}。");
        if (item == null)
            return;
        _test.True(item.EquipmentSlotIds.SequenceEqual(new[] { slotId }), $"{itemId} 应只允许 {slotId} 槽位。");
        _test.Eq(item.BasePrice, price, $"{itemId} 基础价格不符。");
        _test.Eq(item.BuyPrice, price, $"{itemId} 买价不符。");
        _test.Eq(item.SellPrice, price / 2, $"{itemId} 卖价应为买价一半。");
        _test.Eq(item.MaxDexBonus, maxDexBonus, $"{itemId} 最大敏捷AC加值上限不符。");
        _test.Eq(item.AttributeModifiers.Count, modifiers.Length, $"{itemId} 固定属性数量不符。");
        foreach ((StringName attributeId, int value) in modifiers)
        {
            _test.True(item.AttributeModifiers.Any(modifier => modifier.AttributeId == attributeId
                    && modifier.Mode == "flat" && modifier.Value == value),
                $"{itemId} 缺少固定属性 {attributeId}={value}。");
        }
        _test.Eq(item.TraitIds.Count, 1, $"{itemId} 应恰好引用一个固定能力trait。");
    }

    private void AssertFixedSaves(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        StringName itemId,
        int constitution,
        int strength
    )
    {
        ItemDefinition item = items.GetValueOrDefault(itemId);
        if (item == null)
            return;
        TraitSaveBonusEntryDefinition[] entries = item.TraitIds
            .Where(traits.ContainsKey)
            .SelectMany(traitId => traits[traitId].SaveBonusEntries)
            .ToArray();
        _test.Eq(entries.Where(entry => entry.SaveAbility == "constitution").Sum(entry => entry.Bonus),
            constitution, $"{itemId} 固定体质豁免值不符。");
        _test.Eq(entries.Where(entry => entry.SaveAbility == "strength").Sum(entry => entry.Bonus),
            strength, $"{itemId} 固定力量豁免值不符。");
        _test.Eq(entries.Length, (constitution == 0 ? 0 : 1) + (strength == 0 ? 0 : 1),
            $"{itemId} 不应夹带其他固定豁免条目。");
    }
}
