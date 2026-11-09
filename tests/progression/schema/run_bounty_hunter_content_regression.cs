using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

public partial class run_bounty_hunter_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "bounty_hunter_set";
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
            ContentSnapshot snapshot = GameSessionTestFactory.GetProcessSnapshot();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = snapshot.Items;
            IReadOnlyDictionary<StringName, TraitDefinition> traits = snapshot.Traits;
            IReadOnlyDictionary<StringName, SkillDefinition> skills = snapshot.Skills;
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                snapshot.EquipmentAbilityBindings;

            AssertNoErrors("progression", progression.ValidateTyped());
            AssertNoErrors("items", items.ValidateTyped());
            AssertNoErrors("item-trait", ItemTraitContentValidator.Validate(itemDefs, traits, SetId));
            AssertNoErrors("gear-set", sets.ValidateTyped(itemDefs, traits, bindings));
            _test.True(progression.GetEquipmentAbilityLastBuildResultTyped().Success,
                "赏金猎人装备能力包应成功发布。");

            AssertItems(itemDefs);
            AssertThresholds(snapshot.GearSets, traits);
            AssertCharacterLevelSaveDc(skills);
            foreach (string id in new[] { "equipment_bounty_hunter_rope", "equipment_bounty_hunter_net", "equipment_bounty_hunter_eye", "equipment_bounty_hunter_manacles", "equipment_bounty_hunter_mark" })
            {
                _test.True(skills.TryGetValue(id, out SkillDefinition skill), $"正式技能快照缺少 {id}。");
                _test.True(skill?.NonCoreMaxLevel == 1, $"{id} 应固定一级。");
            }
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Bounty Hunter production content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> allItems)
    {
        var expected = new (string Id, string Slot, int Price, int MaxDex)[]
        {
            ("armor_bounty_hunter_head", "head", 16000, 4),
            ("armor_bounty_hunter_body", "body", 28000, 4),
            ("armor_bounty_hunter_hands", "hands", 12000, -1),
            ("armor_bounty_hunter_feet", "feet", 12000, -1),
            ("acc_bounty_hunter_cloak", "cloak", 11000, -1),
            ("acc_bounty_hunter_necklace", "necklace", 9000, -1),
            ("acc_bounty_hunter_ring_1", "ring_1", 7000, -1),
            ("acc_bounty_hunter_ring_2", "ring_2", 7000, -1),
            ("acc_bounty_hunter_trinket", "special_trinket", 8000, -1),
            ("acc_bounty_hunter_badge", "badge", 6000, -1),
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
        }
        _test.Eq(members.Count, 10, "正式物品快照应加载全套十件。");
        _test.Eq(members.Sum(item => item.BasePrice), 116000, "十件基础总价应为116000。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 9, "静态护甲 AC 应合计+9。");
        _test.Eq(SumAttribute(members, "hp_max"), 80, "静态最大生命应合计+80。");
        _test.Eq(SumAttribute(members, "stamina_max"), 20, "静态最大体力应合计+20。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 2, "常驻移动容量应合计+2。");
    }

    private void AssertThresholds(
        IReadOnlyDictionary<StringName, GearSetDefinition> sets,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式套装快照应包含赏金猎人。");
        if (set == null)
            return;
        var expectedMembers = new StringName[]
        {
            "armor_bounty_hunter_head", "armor_bounty_hunter_body", "armor_bounty_hunter_hands", "armor_bounty_hunter_feet",
            "acc_bounty_hunter_cloak", "acc_bounty_hunter_necklace", "acc_bounty_hunter_ring_1", "acc_bounty_hunter_ring_2",
            "acc_bounty_hunter_trinket", "acc_bounty_hunter_badge",
        };
        _test.Eq(set.MemberItemIds.Count, 10, "套装应包含十个成员。");
        _test.True(set.MemberItemIds.ToHashSet().SetEquals(expectedMembers), "成员身份应与十件物品一致。");
        _test.True(set.Thresholds.Select(value => value.RequiredPieceCount)
            .SequenceEqual(new[] { 2, 4, 6, 8, 10 }), "套装阈值应为 2/4/6/8/10。");
        _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "获取门槛应为主角最高单职业 rank 12。");
        foreach (int count in new[] { 2, 4, 6, 8, 10 })
        {
            StringName id = $"bounty_hunter_set_{count}";
            _test.True(traits.ContainsKey(id), $"正式特性应包含 {id}。");
            _test.True(set.Thresholds.Single(value => value.RequiredPieceCount == count).GrantedTraitIds.Contains(id),
                $"{count} 件阈值应授予 {id}。");
        }
    }

    private void AssertCharacterLevelSaveDc(IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        foreach ((string id, int first) in new[]
        {
            ("equipment_bounty_hunter_rope", 17),
            ("equipment_bounty_hunter_net", 17),
            ("equipment_bounty_hunter_manacles", 19),
        })
        {
            if (!skills.TryGetValue(id, out SkillDefinition skill) || skill.CombatProfile?.EffectDefinitions.Count != 1)
            {
                _test.Fail($"{id} should publish exactly one control effect");
                continue;
            }
            CombatEffectDefinition effect = skill.CombatProfile.EffectDefinitions[0];
            _test.Eq(effect.SaveDcMode.ToString(), "character_level", $"{id} must use character level");
            foreach ((int level, int expected) in new[] { (0, first), (1, first), (10, first), (11, first + 2), (16, first + 2), (17, first + 4), (20, first + 4), (21, first + 4) })
            {
                var source = new BattleUnitState { CharacterLevel = level };
                _test.Eq(BattleSaveResolver.ResolveSaveDc(source, effect), expected, $"{id} level {level} DC");
            }
            var acceptedSource = new BattleUnitState { unit_id = "dc_owner", CharacterLevel = 20 };
            var root = new BattleRootDamageCommandState();
            root.AcceptedCharacterLevels[acceptedSource.unit_id] = 10;
            var frozen = BattleSaveContext.ForSkill(id).WithRootCommand(root);
            _test.Eq(BattleSaveResolver.ResolveSaveDc(acceptedSource, effect, frozen), first,
                $"{id} must retain the accepted character level");
        }
    }

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId)
            .Sum(modifier => modifier.Value);
}
