using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_flame_mage_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "flame_mage_set";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        try
        {
            using var progression = new ProgressionContentRegistry(loadDefaultContent: false);
            progression.Rebuild();
            using var items = new ItemContentRegistry();
            items.Rebuild();
            using var sets = new GearSetContentRegistry();
            sets.Rebuild();
            IReadOnlyDictionary<StringName, SkillDefinition> skillDefs = progression.GetSkillDefinitionsTyped();
            IReadOnlyDictionary<StringName, TraitDefinition> traitDefs = progression.GetTraitDefsTyped();
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings = progression.GetEquipmentAbilityBindingDefinitionsTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = items.GetItemDefsTyped();

            AssertNoErrors("progression", progression.ValidateTyped());
            AssertNoErrors("items", items.ValidateTyped());
            AssertNoErrors("item-trait", ItemTraitContentValidator.Validate(itemDefs, traitDefs, "flame_mage_set"));
            AssertNoErrors("gear-set", sets.ValidateTyped(itemDefs, traitDefs, bindings));
            _test.True(progression.GetEquipmentAbilityLastBuildResultTyped().Success, "装备能力 registry 应成功发布。");
            AssertItems(itemDefs);
            AssertSet(sets.GetDefinitionsTyped(), traitDefs);
            AssertBindings(progression.GetEquipmentAbilityPackDefinitionsTyped(), bindings);
            AssertSkills(skillDefs);
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Flame Mage production content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> allItems)
    {
        var expected = new (string Id, string Name, string Slot, int Price, int MaxDex)[]
        {
            ("armor_flame_mage_head", "烈焰法师兜帽", "head", 15000, 6),
            ("armor_flame_mage_body", "烈焰法袍", "body", 26000, 6),
            ("armor_flame_mage_hands", "烈焰法师护腕", "hands", 11000, -1),
            ("armor_flame_mage_feet", "烈焰法师便鞋", "feet", 11000, -1),
            ("acc_flame_mage_cloak_4", "烈焰法师斗篷", "cloak", 10000, -1),
            ("acc_flame_mage_necklace_4", "烈焰法师项链", "necklace", 8000, -1),
            ("acc_flame_mage_ring_1_4", "烈焰法师戒指·燃烧", "ring_1", 6000, -1),
            ("acc_flame_mage_ring_2_4", "烈焰法师戒指·转化", "ring_2", 6000, -1),
            ("acc_flame_mage_trinket_4", "烈焰法师灰烬之瓶", "special_trinket", 7000, -1),
            ("acc_flame_mage_badge_4", "烈焰法师徽章", "badge", 5000, -1),
        };
        var members = new List<ItemDefinition>();
        foreach (var row in expected)
        {
            _test.True(allItems.TryGetValue(row.Id, out ItemDefinition item), $"正式 item registry 缺少 {row.Id}。");
            if (item == null) continue;
            members.Add(item);
            _test.Eq(item.DisplayName, row.Name, $"{row.Id} 名称应保持批准版本。");
            _test.Eq(item.BasePrice, row.Price, $"{row.Id} 基础价格不符。");
            _test.Eq(item.SellPrice, row.Price / 2, $"{row.Id} 出售价格应为一半。");
            _test.Eq(item.MaxDexBonus, row.MaxDex, $"{row.Id} 最大敏捷加值不符。");
            _test.True(item.EquipmentSlotIds.Count == 1 && item.EquipmentSlotIds[0] == row.Slot, $"{row.Id} 应只占据 {row.Slot}。");
            _test.True(!item.IsStackable && item.MaxStack == 1, $"{row.Id} 应不可堆叠。");
            _test.True(item.Tags.Contains(SetId) && item.Tags.Contains(new StringName("world_unique_equipment")), $"{row.Id} 应携带套装与世界唯一标签。");
            _test.Eq(item.TraitRollGroups.Count, 0, $"{row.Id} 不得随机词条。");
            _test.Eq(item.TraitIds.Count, 1, $"{row.Id} 应只有固定装备能力 trait。");
        }
        _test.Eq(members.Count, 10, "正式 registry 应加载灰烬之环十件成员。");
        _test.Eq(members.Sum(item => item.BasePrice), 105000, "十件基础总价应为105000。");
        _test.Eq(members.Sum(item => item.SellPrice), 52500, "十件出售总价应为52500。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 5, "固定 AC 总计应为5。");
        _test.Eq(SumAttribute(members, "mp_max"), 45, "固定最大法力总计应为45。");
        _test.Eq(SumAttribute(members, "intelligence"), 1, "固定智力总计应为1。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 1, "固定移动力总计应为1。");
        string[] weak = { "spell_attack_bonus", "arcana", "investigation", "persuasion", "intimidation" };
        _test.False(members.SelectMany(item => item.AttributeModifiers).Any(modifier => weak.Contains(modifier.AttributeId.ToString())), "未接入或弱属性不得伪装为已生效数值。");
    }

    private void AssertSet(IReadOnlyDictionary<StringName, GearSetDefinition> sets, IReadOnlyDictionary<StringName, TraitDefinition> traits)
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式 gear set registry 应包含灰烬之环。");
        if (set == null) return;
        _test.Eq(set.MemberItemIds.Count, 10, "套装应有十个成员。");
        _test.Eq(set.UsageAnchorItemId, new StringName("armor_flame_mage_body"), "套装次数锚点应为法袍。");
        var expected = new (string Threshold, int Count, string Trait)[]
        {
            ("ashen_law", 3, "gear_set.flame_mage.3.ashen_law"),
            ("hearth_transmission", 6, "gear_set.flame_mage.6.hearth_transmission"),
            ("ember_return", 9, "gear_set.flame_mage.9.ember_return"),
            ("undying_spark", 10, "gear_set.flame_mage.10.undying_spark"),
        };
        foreach (var row in expected)
        {
            GearSetThresholdDefinition threshold = set.GetThresholdById(row.Threshold);
            _test.True(threshold != null, $"缺少 {row.Threshold} 阈值。");
            if (threshold == null) continue;
            _test.Eq(threshold.RequiredPieceCount, row.Count, $"{row.Threshold} 件数不符。");
            _test.True(threshold.GrantedTraitIds.SequenceEqual(new[] { new StringName(row.Trait) }), $"{row.Threshold} 应只授予批准 trait。");
            TraitDefinition trait = traits[new StringName(row.Trait)];
            _test.True(trait.Categories.Contains(new StringName("gear_set_bonus")) && trait.Categories.Contains(new StringName("equipment_ability")), $"{row.Trait} 应声明套装与装备能力类别。");
            _test.True(trait.AllowedSourceKinds.SequenceEqual(new[] { new StringName("gear_set_threshold") }), $"{row.Trait} 只能来自 gear_set_threshold。");
            _test.Eq(trait.StackPolicy, new StringName("unique_by_trait"), $"{row.Trait} 应按 trait 唯一。");
        }
        AssertFireHalf(traits["equipment.flame_mage.body"], "法袍");
        AssertFireHalf(traits["equipment.flame_mage.cloak"], "披肩");
        AssertFireHalf(traits["gear_set.flame_mage.3.ashen_law"], "三件套");
    }

    private void AssertBindings(IReadOnlyDictionary<StringName, EquipmentAbilityContentPackDefinition> packs, IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        _test.True(packs.TryGetValue("equipment_ability.gear_set.flame_mage", out EquipmentAbilityContentPackDefinition pack), "正式能力包应存在。");
        _test.Eq(pack?.Bindings.Count ?? 0, 14, "能力包应有十单件加四阈值绑定。");
        EquipmentAbilityBindingDefinition[] own = bindings.Values.Where(binding => binding.BindingId.ToString().Contains("flame_mage", StringComparison.Ordinal)).ToArray();
        _test.Eq(own.Length, 14, "正式 binding registry 应发布14条灰烬绑定。");
        _test.True(own.All(binding => binding.GetProfiles<EquipmentIncomingDamageConversionDefinition>().Count == 0), "灰烬绑定不得残留冰转伤模板。");
        _test.True(own.Count(binding => binding.AllowedSourceKinds.Contains(new StringName("equipment_fixed"))) == 10 && own.Count(binding => binding.AllowedSourceKinds.Contains(new StringName("gear_set_threshold"))) == 4, "十单件与四阈值 binding 应使用各自正式来源。");

        AssertModifier(bindings, "binding.equipment.flame_mage.head", "flame_head_attack", modifier => modifier.AttackBonus == 1 && modifier.DamageTag == "");
        AssertModifier(bindings, "binding.equipment.flame_mage.head", "flame_head_d4", modifier => modifier.MainDamageDiceCount == 1 && modifier.MainDamageDiceSides == 4 && modifier.DamageTag == "fire");
        AssertModifier(bindings, "binding.equipment.flame_mage.hands", "flame_hands_flat", modifier => modifier.MainDamageFlatBonus == 3 && modifier.DamageTag == "fire");
        AssertModifier(bindings, "binding.equipment.flame_mage.hands", "flame_hands_accel", modifier => modifier.NextCastReductionTu == 10 && modifier.NextCastDurationTu == 120 && modifier.DamageTag == "fire");
        AssertModifier(bindings, "binding.equipment.flame_mage.cloak", "flame_cloak_attack", modifier => modifier.AttackBonus == 1 && modifier.DamageTag == "");
        AssertModifier(bindings, "binding.equipment.flame_mage.ring_1", "flame_ring_1_flat", modifier => modifier.MainDamageFlatBonus == 3 && modifier.DamageTag == "fire");
        AssertModifier(bindings, "binding.equipment.flame_mage.ring_1", "flame_ring_1_optional", modifier => modifier.OptionalDamageDiceCount == 1 && modifier.OptionalDamageDiceSides == 6 && modifier.OptionalUsesPerDay == 3 && modifier.OptionalUsageKey == "flame_ring_1_command");
        AssertModifier(bindings, "binding.equipment.flame_mage.ring_2", "flame_ring_2_fire_dc", modifier => modifier.DynamicSaveDcBonus == 1 && modifier.DamageTag == "fire" && modifier.DamageSaveOnly);
        AssertModifier(bindings, "binding.gear_set.flame_mage.3.ashen_law", "flame_set3_all", modifier => modifier.AttackBonus == 1 && modifier.DynamicSaveDcBonus == 1 && modifier.DamageTag == "");
        AssertModifier(bindings, "binding.gear_set.flame_mage.3.ashen_law", "flame_set3_fire", modifier => modifier.AttackBonus == 1 && modifier.DynamicSaveDcBonus == 1 && modifier.DamageTag == "fire");
        AssertModifier(bindings, "binding.gear_set.flame_mage.6.hearth_transmission", "flame_set6_all", modifier => modifier.DamagePercentBonus == 10 && modifier.DamageTag == "");
        AssertModifier(bindings, "binding.gear_set.flame_mage.6.hearth_transmission", "flame_set6_fire", modifier => modifier.DamagePercentBonus == 25 && modifier.FollowupDamageDiceCount == 2 && modifier.FollowupDamageDiceSides == 6 && modifier.FollowupDurationTu == 120);
        AssertModifier(bindings, "binding.gear_set.flame_mage.9.ember_return", "flame_set9_all", modifier => modifier.MpCostReductionPercent == 10 && modifier.DamageTag == "");
        AssertModifier(bindings, "binding.gear_set.flame_mage.9.ember_return", "flame_set9_fire", modifier => modifier.MpCostReductionPercent == 20 && modifier.RefundPaidMpPercent == 25 && modifier.RefundMinDamagedEnemies == 2 && modifier.RefundMaxMp == 12 && modifier.RefundCooldownTu == 120 && modifier.RefundMaxUsesPerBattle == 3);
        AssertModifier(bindings, "binding.gear_set.flame_mage.10.undying_spark", "flame_set10_all", modifier => modifier.DamagePercentBonus == 20 && modifier.DamageTag == "");
        AssertModifier(bindings, "binding.gear_set.flame_mage.10.undying_spark", "flame_set10_fire", modifier => modifier.DamagePercentBonus == 50 && modifier.IgnoreHalfResistance);

        EquipmentFatalInterceptDefinition fatal = bindings["binding.equipment.flame_mage.body"].FatalIntercepts.Single();
        _test.True(fatal.RecoveryPercentBasisPoints == 2000 && fatal.RecoveryMinimumHp == 1 && fatal.UpgradedRecoveryMinimumHp == 10 && fatal.UpgradedSafeTeleportRadius == 3 && fatal.OriginBurstSkillId == "equipment_flame_mage_origin_burst", "法袍复生数值与满套升级应完整且只有一个逻辑拦截。");
        EquipmentRescueRelocationDefinition rescue = bindings["binding.equipment.flame_mage.feet"].GetProfiles<EquipmentRescueRelocationDefinition>().Single();
        _test.True(rescue.DamageTag == "fire" && rescue.Radius == 6 && rescue.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay && rescue.MaxUsesPerPeriod == 1, "便鞋应为火焰致死后每日一次半径6安全转移。");

        EquipmentAbilityBindingDefinition ring = bindings["binding.equipment.flame_mage.ring_2"];
        _test.Eq(ring.GrantedActions.Single().SkillId, new StringName("equipment_flame_mage_ring_2_ready"), "回焰戒应授予准备技能。");
        EquipmentAbilityReactionDefinition prepare = ring.Reactions.Single(reaction => reaction.ReactionId == "reaction.flame_mage.ring_2.prepare");
        ApplyStatusActionPayloadDefinition status = prepare.Actions.Single().PayloadDefinition as ApplyStatusActionPayloadDefinition;
        _test.True(prepare.Trigger == EquipmentAbilityTriggerKind.OnGrantedSkillUsed && prepare.Timing == EquipmentAbilityTimingKind.AfterSkill && status != null && status.DurationTu == 120 && status.RemoveOnSourceDeactivated, "回焰准备必须由 binding 施加120 TU source-bound状态。");
        EquipmentAbilityReactionDefinition heal = ring.Reactions.Single(reaction => reaction.ReactionId == "reaction.flame_mage.ring_2.after_damage");
        HealFromFactActionPayloadDefinition healPayload = heal.Actions[0].PayloadDefinition as HealFromFactActionPayloadDefinition;
        ClearStatusActionPayloadDefinition clearPayload = heal.Actions[1].PayloadDefinition as ClearStatusActionPayloadDefinition;
        _test.True(heal.Trigger == EquipmentAbilityTriggerKind.OnDamageTakenFinalized && heal.Timing == EquipmentAbilityTimingKind.AfterDamage && heal.ConditionGroup.Conditions.Count == 4 && heal.Actions.Count == 2 && heal.Actions[0].Kind == EquipmentAbilityActionKind.HealFromFact && heal.Actions[1].Kind == EquipmentAbilityActionKind.ClearStatus, "回焰应由准备、正HP伤害、敌对、非自伤四条件限定，并先治疗再消费状态。");
        _test.True(healPayload != null && healPayload.TargetSelector == "source" && healPayload.MultiplierPercent == 50 && healPayload.AmountFact.FactId == EquipmentAbilityFactKind.HpDamage, "回焰应治疗实际HP伤害的50%。");
        _test.True(clearPayload != null && clearPayload.StatusId == "flame_mage_ring_2_ready" && clearPayload.RequireSourceUnitMatch && !clearPayload.ClearTargetMark, "回焰只应消费本来源准备状态。");
    }

    private void AssertSkills(IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        SkillDefinition ash = skills["equipment_flame_mage_ash_bottle"];
        AssertGroundBurst(ash, 6, 2, 3, 10, "灰烬之瓶");
        _test.True(ash.CombatProfile.RequiresLos, "灰烬之瓶应要求正式视线校验。");
        SkillDefinition origin = skills["equipment_flame_mage_origin_burst"];
        AssertGroundBurst(origin, 0, 0, 3, 6, "原点复生爆发");
        SkillDefinition ready = skills["equipment_flame_mage_ring_2_ready"];
        _test.True(ready.CombatProfile.TargetMode == "unit" && ready.CombatProfile.TargetSelectionMode == "self" && ready.CombatProfile.TargetTeamFilter == "self" && ready.CombatProfile.ApCost == 1 && ready.CombatProfile.MpCost == 0 && ready.CombatProfile.EffectDefinitions.Count == 0, "回焰准备技能应只支付1 AP，状态由装备 binding 施加。");
        _test.True(new[] { ash, origin, ready }.All(skill => !BattleEquipmentSpellRules.IsNormalSpell(skill)), "三项装备内部技能不得取得普通法术套装增益。");
        _test.Eq(skills.Values.Count(skill => skill.Tags.Contains(SetId)), 3, "flame_mage_set 标签下应只有三项批准装备技能。");
    }

    private void AssertGroundBurst(SkillDefinition skill, int range, int ap, int diceCount, int diceSides, string label)
    {
        CombatSkillDefinition profile = skill.CombatProfile;
        _test.True(profile.TargetMode == "ground" && profile.TargetSelectionMode == "single_coord" && profile.TargetTeamFilter == "enemy", $"{label} 应选择地面落点并只影响敌人。");
        _test.True(profile.RangeValue == range && profile.ApCost == ap && profile.MpCost == 0 && profile.AreaPattern == "radius" && profile.AreaValue == 3 && profile.AreaOriginMode == "target", $"{label} 的射程、消耗与半径原点不符。");
        CombatEffectDefinition effect = profile.EffectDefinitions.Single();
        _test.True(effect.EffectType == "damage" && effect.DamageTag == "fire" && effect.DiceCount == diceCount && effect.DiceSides == diceSides && effect.SaveDc == 16 && effect.SaveAbility == "agility" && effect.SavePartialOnSuccess && effect.EffectTargetTeamFilter == "enemy", $"{label} 的伤害与豁免结构不符。");
    }

    private void AssertModifier(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings, StringName bindingId, StringName modifierId, Func<EquipmentSpellModifierDefinition, bool> predicate)
    {
        EquipmentSpellModifierDefinition modifier = bindings[bindingId].GetProfiles<EquipmentSpellModifierDefinition>().SingleOrDefault(candidate => candidate.ModifierId == modifierId);
        _test.True(modifier != null && predicate(modifier), $"{bindingId}/{modifierId} 数值不符。");
    }

    private void AssertFireHalf(TraitDefinition trait, string label) =>
        _test.True(trait.DamageResistanceEntries.Any(entry => entry.DamageTag == "fire" && entry.MitigationTier == "half"), $"{label} 应提供火焰减半。");

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers).Where(modifier => modifier.AttributeId == attributeId).Sum(modifier => modifier.Value);
}
