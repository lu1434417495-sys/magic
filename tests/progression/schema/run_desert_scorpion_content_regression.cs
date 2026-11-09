using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_desert_scorpion_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "desert_scorpion_set";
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
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = items.GetItemDefsTyped();
            IReadOnlyDictionary<StringName, TraitDefinition> traits = progression.GetTraitDefsTyped();
            IReadOnlyDictionary<StringName, SkillDefinition> skills = progression.GetSkillDefinitionsTyped();
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                progression.GetEquipmentAbilityBindingDefinitionsTyped();

            AssertNoErrors("progression", progression.ValidateTyped());
            AssertNoErrors("items", items.ValidateTyped());
            AssertNoErrors("item-trait", ItemTraitContentValidator.Validate(itemDefs, traits, SetId));
            AssertNoErrors("gear-set", sets.ValidateTyped(itemDefs, traits, bindings));
            _test.True(progression.GetEquipmentAbilityLastBuildResultTyped().Success,
                "沙漠蝎刺装备能力包应成功发布。");

            AssertItems(itemDefs);
            AssertThresholds(sets.GetDefinitionsTyped(), traits);
            var antidote = skills.GetValueOrDefault("equipment_scorpion_antidote");
            _test.True(antidote?.CombatProfile?.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.DispelMagic && effect.DispelRequiredStatusId == "poisoned" && effect.MaxStatusRemoved == 1) == true, "拔毒应只移除一个中毒来源。");
            foreach (string id in new[] { "equipment_scorpion_sand_hide", "equipment_scorpion_hide", "equipment_scorpion_heat_recovery", "equipment_scorpion_antidote", "equipment_scorpion_claw", "equipment_scorpion_fang", "equipment_scorpion_coating", "equipment_scorpion_prepare" })
            {
                _test.True(skills.TryGetValue(id, out SkillDefinition skill), $"正式技能快照缺少 {id}。");
                _test.True(skill?.NonCoreMaxLevel == 1, $"{id} 应固定一级。");
            }
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Desert Scorpion production content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> allItems)
    {
        var expected = new (string Id, string Slot, int Price, int MaxDex)[]
        {
            ("armor_desert_scorpion_head", "head", 16000, 4),
            ("armor_desert_scorpion_body", "body", 28000, 4),
            ("armor_desert_scorpion_hands", "hands", 12000, -1),
            ("armor_desert_scorpion_feet", "feet", 12000, -1),
            ("acc_desert_scorpion_cloak", "cloak", 11000, -1),
            ("acc_desert_scorpion_necklace", "necklace", 9000, -1),
            ("acc_desert_scorpion_ring_1", "ring_1", 7000, -1),
            ("acc_desert_scorpion_ring_2", "ring_2", 7000, -1),
            ("acc_desert_scorpion_trinket", "special_trinket", 8000, -1),
            ("acc_desert_scorpion_badge", "badge", 6000, -1),
        };
        var members = new List<ItemDefinition>();
        foreach ((string id, string slot, int price, int maxDex) in expected)
        {
            _test.True(allItems.TryGetValue(id, out ItemDefinition item), $"正式物品快照缺少 {id}。");
            if (item == null)
                continue;
            members.Add(item);
            _test.Eq(item.BasePrice, price, $"{id} 基础价格不符。");
            _test.Eq(item.SellPrice, price / 2, $"{id} 卖价应为基础价格一半。");
            _test.Eq(item.MaxDexBonus, maxDex, $"{id} 最大敏捷加值不符。");
            _test.True(item.EquipmentSlotIds.Select(value => value.ToString()).SequenceEqual(new[] { slot }),
                $"{id} 应只占据 {slot}。");
            _test.True(!item.IsStackable && item.MaxStack == 1, $"{id} 应不可堆叠。");
            _test.True(item.Tags.Contains(SetId) && item.Tags.Contains("world_unique_equipment"),
                $"{id} 应携带套装与世界唯一标签。");
            _test.Eq(item.TraitRollGroups.Count, 0, $"{id} 不得有随机词条。");
            _test.Eq(item.TraitIds.Count, 1, $"{id} 应只有一个固定 trait。");
        }
        _test.Eq(members.Count, 10, "正式物品快照应加载全套十件。");
        _test.Eq(members.Sum(item => item.BasePrice), 116000, "十件基础总价应为116000。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 10, "静态护甲 AC 应合计+10。");
        _test.Eq(SumAttribute(members, "hp_max"), 5, "静态最大生命应合计+5。");
        _test.Eq(SumAttribute(members, "mp_max"), 10, "静态最大 MP 应合计+10。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 2, "常驻移动容量应合计+2。");
    }

    private void AssertThresholds(
        IReadOnlyDictionary<StringName, GearSetDefinition> sets,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式套装快照应包含沙漠蝎刺。");
        if (set == null)
            return;
        _test.Eq(set.MemberItemIds.Count, 10, "套装应包含十个成员。");
        _test.Eq(set.UsageAnchorItemId, "acc_desert_scorpion_badge", "次数锚点应为徽章。");
        _test.True(set.Thresholds.Select(value => value.RequiredPieceCount)
            .SequenceEqual(new[] { 2, 3, 6, 9, 10 }), "套装阈值应为2/3/6/9/10。");
        _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "获取门槛应为主角最高单职业rank 12。");
        foreach (GearSetThresholdDefinition threshold in set.Thresholds)
            foreach (StringName traitId in threshold.GrantedTraitIds)
                _test.True(traits.ContainsKey(traitId), $"阈值 {threshold.ThresholdId} 的trait {traitId} 应存在。");
        _test.True(set.Thresholds.Single(value => value.RequiredPieceCount == 9).MandatoryMemberItemIds.Contains(new StringName("acc_desert_scorpion_badge")), "九件须包含徽章。");
        _test.True(traits["equipment.desert_scorpion.cloak"].DamageResistanceEntries.Any(entry =>
            entry.DamageTag == "fire" && entry.MitigationTier == "half"), "斗篷提供火伤减半。");
    }

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId)
            .Sum(modifier => modifier.Value);
}
