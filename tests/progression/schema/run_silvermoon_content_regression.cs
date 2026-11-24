using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_silvermoon_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "silvermoon_ranger_set";
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            using var progression = new ProgressionContentRegistry(loadDefaultContent: false);
            progression.Rebuild();
            using var items = new ItemContentRegistry();
            items.Rebuild();
            using var sets = new GearSetContentRegistry();
            sets.Rebuild();

            IReadOnlyDictionary<StringName, TraitDefinition> traits = progression.GetTraitDefsTyped();
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                progression.GetEquipmentAbilityBindingDefinitionsTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = items.GetItemDefsTyped();

            AssertNoErrors("progression", progression.ValidateTyped());
            AssertNoErrors("items", items.ValidateTyped());
            AssertNoErrors("item-trait", ItemTraitContentValidator.Validate(itemDefs, traits, "silvermoon_ranger_set"));
            AssertNoErrors("gear-set", sets.ValidateTyped(itemDefs, traits, bindings));
            AssertItems(itemDefs);
            AssertSet(sets.GetDefinitionsTyped(), traits);
            AssertBindings(bindings);
            AssertInvalidModifierGroupsAreRejected();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Silvermoon Ranger content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> itemDefs)
    {
        var expected = new (string Id, string Name, string Slot, int Price, int MaxDex)[]
        {
            ("armor_silvermoon_ranger_head", "银月游侠头冠", "head", 17000, 4),
            ("armor_silvermoon_ranger_body", "银月游侠链甲", "body", 30000, 4),
            ("armor_silvermoon_ranger_hands", "银月游侠手套", "hands", 13000, -1),
            ("armor_silvermoon_ranger_feet", "银月游侠软靴", "feet", 13000, -1),
            ("acc_silvermoon_ranger_cloak", "银月游侠斗篷", "cloak", 12000, -1),
            ("acc_silvermoon_ranger_necklace", "银月游侠项链", "necklace", 10000, -1),
            ("acc_silvermoon_ranger_ring_1", "银月游侠戒指·月痕", "ring_1", 8000, -1),
            ("acc_silvermoon_ranger_ring_2", "银月游侠戒指·星痕", "ring_2", 8000, -1),
            ("acc_silvermoon_ranger_trinket", "银月游侠月影吊坠", "special_trinket", 9000, -1),
            ("acc_silvermoon_ranger_badge", "银月游侠徽章", "badge", 7000, -1),
        };
        var members = new List<ItemDefinition>();
        foreach (var row in expected)
        {
            _test.True(itemDefs.TryGetValue(row.Id, out ItemDefinition item), $"正式 item registry 缺少 {row.Id}。");
            if (item == null)
                continue;
            members.Add(item);
            _test.Eq(item.DisplayName, row.Name, $"{row.Id} 名称不符。");
            _test.Eq(item.BasePrice, row.Price, $"{row.Id} 基础价格不符。");
            _test.Eq(item.SellPrice, row.Price / 2, $"{row.Id} 出售价格应为一半。");
            _test.Eq(item.MaxDexBonus, row.MaxDex, $"{row.Id} 最大敏捷加值不符。");
            _test.True(item.EquipmentSlotIds.Count == 1 && item.EquipmentSlotIds[0] == row.Slot, $"{row.Id} 应只占据 {row.Slot}。");
            _test.True(!item.IsStackable && item.MaxStack == 1, $"{row.Id} 应不可堆叠。");
            _test.True(item.Tags.Contains(SetId) && item.Tags.Contains(new StringName("world_unique_equipment")), $"{row.Id} 应携带银月与世界唯一标签。");
            _test.Eq(item.TraitIds.Count, 1, $"{row.Id} 应只有一个固定装备 trait。");
        }
        _test.Eq(members.Count, 10, "正式 registry 应加载银月游侠十件成员。");
        _test.Eq(members.Sum(item => item.BasePrice), 127000, "十件基础总价应为127000。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 9, "固定护甲 AC 总计应为9。");
        _test.Eq(SumAttribute(members, "dodge_bonus"), 2, "固定闪避 AC 总计应为2。");
        _test.Eq(SumAttribute(members, "attack_bonus"), 2, "固定攻击检定总计应为2。");
        _test.Eq(SumAttribute(members, "hp_max"), 5, "固定最大生命总计应为5。");
        _test.Eq(SumAttribute(members, "mp_max"), 20, "固定最大法力总计应为20。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 2, "固定移动点上限总计应为2。");
    }

    private void AssertSet(
        IReadOnlyDictionary<StringName, GearSetDefinition> sets,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式 gear set registry 应包含银月游侠。");
        if (set == null)
            return;
        _test.Eq(set.DisplayName, "银月游侠·满月狩猎", "套装显示名称不符。");
        _test.Eq(set.MemberItemIds.Count, 10, "银月套装应有十个成员。");
        _test.Eq(set.UsageAnchorItemId, new StringName("armor_silvermoon_ranger_body"), "套装锚点应为链甲。");
        var expected = new (string Threshold, int Count, string Trait)[]
        {
            ("moon_hunter", 2, "gear_set.silvermoon_ranger.2.moon_hunter"),
            ("long_night", 3, "gear_set.silvermoon_ranger.3.long_night"),
            ("silver_aim", 6, "gear_set.silvermoon_ranger.6.silver_aim"),
            ("moon_mark", 9, "gear_set.silvermoon_ranger.9.moon_mark"),
            ("full_moon_hunt", 10, "gear_set.silvermoon_ranger.10.full_moon_hunt"),
        };
        foreach (var row in expected)
        {
            GearSetThresholdDefinition threshold = set.GetThresholdById(row.Threshold);
            _test.True(threshold != null, $"缺少 {row.Threshold} 阈值。");
            if (threshold == null)
                continue;
            _test.Eq(threshold.RequiredPieceCount, row.Count, $"{row.Threshold} 件数不符。");
            _test.True(threshold.GrantedTraitIds.SequenceEqual(new[] { new StringName(row.Trait) }), $"{row.Threshold} 应只授予批准 trait。");
            _test.True(traits.TryGetValue(row.Trait, out TraitDefinition trait), $"缺少 {row.Trait} trait。");
            if (trait == null)
                continue;
            _test.True(trait.Categories.Contains(new StringName("gear_set_bonus")) && trait.Categories.Contains(new StringName("equipment_ability")), $"{row.Trait} 类别不完整。");
            _test.True(trait.AllowedSourceKinds.SequenceEqual(new[] { new StringName("gear_set_threshold") }), $"{row.Trait} 来源不符。");
            _test.Eq(trait.StackPolicy, new StringName("unique_by_trait"), $"{row.Trait} 应按 trait 唯一。");
        }
    }

    private void AssertBindings(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        var own = bindings.Values.Where(b => b.BindingId.ToString().Contains("silvermoon_ranger", StringComparison.Ordinal)).ToArray();
        _test.Eq(own.Length, 15, "十单件和五档阈值均进入正式能力目录。");
        EquipmentRangedModifierDefinition Ranged(string suffix) =>
            bindings[new StringName("binding.gear_set.silvermoon_ranger." + suffix)].GetProfiles<EquipmentRangedModifierDefinition>().Single();
        _test.Eq(Ranged("2.moon_hunter").AttackRollBonus, 1, "两件远程命中。");
        _test.Eq(Ranged("3.long_night").AttackRangeBonus, 3, "三件武器射程。");
        _test.Eq(Ranged("6.silver_aim").AttackRollBonus, 2, "六件命中升级。");
        _test.Eq(Ranged("6.silver_aim").NaturalD20CritThresholdReduction, 1, "六件自然d20暴击阈值。");
        var mark = Ranged("9.moon_mark");
        _test.True(mark.MarkDurationTu == 60 && mark.MarkCooldownTu == 120 && mark.MarkDamageTag == "radiant",
            "月标存续、冷却与伤害类型。");
        AssertDice(mark.MarkBonusDice, 1, 6);
        var full = Ranged("10.full_moon_hunt");
        _test.Eq(full.MainDirectDamageMultiplierPercent, 150, "十件原生伤害倍率。");
        AssertDice(full.FirstHitBonusDice, 2, 8);
        _test.True(full.VolleyUsesPerBattle == 3 && full.ScatterRadius == 2 && full.ScatterAdditionalTargetLimit == 2,
            "两模式共享三次，散射最多两名次目标。");
        AssertDice(full.FocusDice, 6, 8); AssertDice(full.EnhancedFocusDice, 8, 8);
        AssertDice(full.ScatterDice, 3, 8); AssertDice(full.EnhancedScatterDice, 4, 8);
        var pendant = bindings["binding.equipment.silvermoon_ranger.trinket"];
        _test.True(pendant.GetProfiles<EquipmentSpellModifierDefinition>().Single().AttackBonus == 1
            && pendant.GetProfiles<EquipmentSpellModifierDefinition>().Single().DynamicSaveDcBonus == 1
            && pendant.GetProfiles<EquipmentRangedModifierDefinition>().Single().MarkDamageFlatBonus == 1, "吊坠分别投影法术和月标共鸣。");
        var skills = GameSessionTestFactory.GetProcessSnapshot().Skills;
        var fixedArrow = skills["archer_far_horizon"].CombatProfile;
        _test.Eq(fixedArrow.AttackDeliveryKind, BattleSpellAttackDeliveryKind.RangedWeapon,
            "固定伤害箭有正式投送分类。");
        _test.Eq(fixedArrow.EffectDefinitions.Single().Power, 15, "分类补充不能变更固定伤害。");
        _test.False(BattleAttackDeliveryRules.IncludesWeaponDamage(fixedArrow.EffectDefinitions),
            "分类补充不能偷偷增加武器骰。");
    }

    private void AssertDice(DiceExpressionDefinition dice, int count, int sides) =>
        _test.True(dice?.Terms.Count == 1 && dice.Terms[0].DiceCount == count && dice.Terms[0].DiceSides == sides
            && dice.FlatBonus == 0 && dice.Terms[0].CountBonusFact == null, $"固定骰必须为{count}D{sides}。");

    private void AssertInvalidModifierGroupsAreRejected()
    {
        var context = new EquipmentAbilityContentValidationContext
        {
            KnownTraitIds = new HashSet<StringName> { "test_ranged" },
            KnownSkillDefinitions = new Dictionary<StringName, SkillDefinition>(),
            KnownStatusIds = new HashSet<StringName>(),
        };
        using var registry = new EquipmentAbilityContentRegistry();
        foreach (var invalid in new[]
        {
            new EquipmentRangedModifierImportModel { modifier_id = "bad", main_direct_damage_multiplier_percent = 0 },
            new EquipmentRangedModifierImportModel { modifier_id = "bad", volley_uses_per_battle = 3 },
            new EquipmentRangedModifierImportModel { modifier_id = "bad", mark_duration_tu = 60, mark_cooldown_tu = 120 },
            new EquipmentRangedModifierImportModel { modifier_id = "bad", natural_d20_crit_threshold_reduction = 20 },
        })
        {
            var result = registry.Rebuild(new[] { new EquipmentAbilityContentPackImportModel
            {
                pack_id = "test_ranged", schema_version = 1, bindings = new[] { new EquipmentAbilityBindingImportModel
                {
                    binding_id = "test_ranged", trait_id = "test_ranged", override_mode = "add",
                    allowed_source_kinds = new[] { "equipment_fixed" },
                    ranged_modifiers = new[] { invalid },
                } },
            } }, context);
            _test.False(result.Success, "不完整或越界的远程修正必须拒绝发布。");
            _test.True(result.Errors.Any(e => e.Contains("EQA_RANGED_MODIFIER_INVALID", StringComparison.Ordinal)),
                "失败必须来自远程修正校验。");
            _test.Eq(registry.GetBindingDefinitionsTyped().Count, 0, "无效能力不能泄漏进正式目录。");
        }
    }

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers).Where(modifier => modifier.AttributeId == attributeId).Sum(modifier => modifier.Value);
}
