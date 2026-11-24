using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_rusted_gear_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "rusted_gear_set";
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
                "锈蚀齿轮装备能力包应成功发布。");

            AssertItems(itemDefs);
            AssertThresholds(sets.GetDefinitionsTyped(), traits);
            AssertSkills(skills);
            AssertBindings(bindings);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Rusted Gear production content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> allItems)
    {
        var expected = new (string Id, string Slot, int Price, int MaxDex)[]
        {
            ("armor_rusted_gear_head", "head", 14000, 3),
            ("armor_rusted_gear_body", "body", 26000, 3),
            ("armor_rusted_gear_hands", "hands", 11000, -1),
            ("armor_rusted_gear_feet", "feet", 11000, -1),
            ("acc_rusted_gear_cloak", "cloak", 12000, -1),
            ("acc_rusted_gear_necklace", "necklace", 10000, -1),
            ("acc_rusted_gear_ring_1", "ring_1", 8000, -1),
            ("acc_rusted_gear_ring_2", "ring_2", 8000, -1),
            ("acc_rusted_gear_trinket", "special_trinket", 10000, -1),
            ("acc_rusted_gear_badge", "badge", 9000, -1),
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
        _test.Eq(members.Sum(item => item.BasePrice), 119000, "十件基础总价应为119000。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 10, "静态护甲 AC 应合计+10。");
        _test.Eq(SumAttribute(members, "hp_max"), 40, "静态最大生命应合计+40。");
        _test.Eq(SumAttribute(members, "mp_max"), 10, "静态最大 MP 应合计+10。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 1, "常驻移动容量应合计+1。");
    }

    private void AssertThresholds(
        IReadOnlyDictionary<StringName, GearSetDefinition> sets,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式套装快照应包含锈蚀齿轮。");
        if (set == null)
            return;
        _test.Eq(set.MemberItemIds.Count, 10, "套装应包含十个成员。");
        _test.Eq(set.UsageAnchorItemId, "armor_rusted_gear_body", "次数锚点应为机械铠甲。");
        _test.True(set.Thresholds.Select(value => value.RequiredPieceCount)
            .SequenceEqual(new[] { 3, 5, 7, 10 }), "套装阈值应为3/5/7/10。");
        _test.Eq(set.MinimumMainCharacterHighestProfessionRank, 12, "获取门槛应为主角最高单职业rank 12。");
        foreach (GearSetThresholdDefinition threshold in set.Thresholds)
            foreach (StringName traitId in threshold.GrantedTraitIds)
                _test.True(traits.ContainsKey(traitId), $"阈值 {threshold.ThresholdId} 的trait {traitId} 应存在。");
        _test.True(traits["equipment.rusted_gear.cloak"].DamageResistanceEntries.Any(entry =>
            entry.DamageTag == "acid" && entry.MitigationTier == "half"), "披风应提供酸性伤害减半。");
        _test.True(traits["gear_set.rusted_gear.7.riveted_shell"].DamageResistanceEntries.Any(entry =>
            entry.DamageTag == "poison" && entry.MitigationTier == "half"), "七件trait应提供毒性伤害减半。");
    }

    private void AssertSkills(IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        string[] ids =
        {
            "equipment_rusted_gear_emergency_plating", "equipment_rusted_gear_life_support",
            "equipment_rusted_gear_raven_strike", "equipment_rusted_gear_prime",
            "equipment_rusted_gear_pressure_guard", "equipment_rusted_gear_steam_boost",
            "equipment_rusted_gear_pressure_vent", "equipment_rusted_gear_overdrive",
        };
        foreach (string id in ids)
        {
            _test.True(skills.TryGetValue(id, out SkillDefinition skill), $"正式技能快照缺少 {id}。");
            _test.True(skill?.IconId != null && skill.IconId != "", $"技能 {id} 应引用正式技能图标资产。");
        }
        SkillDefinition raven = skills.GetValueOrDefault("equipment_rusted_gear_raven_strike");
        _test.True(raven?.CombatProfile?.ApCost == 1 && raven.CombatProfile.RangeValue == 6
            && raven.CombatProfile.EffectDefinitions.Single().DiceCount == 3
            && raven.CombatProfile.EffectDefinitions.Single().DiceSides == 6
            && raven.CombatProfile.EffectDefinitions.Single().DamageTag == "physical_pierce"
            && raven.CombatProfile.EffectDefinitions.Single().SaveDc == 18
            && raven.CombatProfile.EffectDefinitions.Single().SaveFailureStatusId == "armor_weakened",
            "乌鸦啄击应以单次敏捷豁免同时决定半伤或 AC−1。");
    }

    private void AssertBindings(IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings)
    {
        EquipmentAbilityBindingDefinition source = bindings.Values.SingleOrDefault(binding =>
            binding.GetProfiles<EquipmentBattleResourceProfileDefinition>().Count > 0);
        _test.True(source != null, "三件阈值应声明共享压力池profile。");
        if (source == null)
            return;
        EquipmentBattleResourceProfileDefinition profile = source.GetProfiles<EquipmentBattleResourceProfileDefinition>().Single();
        _test.True(profile.GearSetId == SetId && profile.PoolId == "rusted_gear_pressure"
            && profile.Capacity == 6 && profile.InitialAmount == 2 && profile.GainCooldownTu == 30
            && profile.FormDurationTu == 180 && profile.CoolingDurationTu == 60
            && profile.FormCostReduction == 1 && profile.MinimumCost == 1
            && profile.FormTempHp == 40 && profile.FormArmorClassBonus == 2
            && profile.FormAttackBonus == 2 && profile.FormStatusImmunityId == "poisoned",
            "压力池上限、开战初值、过载与冷却字段应完整。");
        _test.True(profile.Actions.Select(action => action.Kind).ToHashSet().SetEquals(new[]
        {
            EquipmentBattleResourceActionKind.Gain,
            EquipmentBattleResourceActionKind.TemporaryHitPoints,
            EquipmentBattleResourceActionKind.MovementPreparation,
            EquipmentBattleResourceActionKind.Damage,
            EquipmentBattleResourceActionKind.Overdrive,
        }), "压力profile应声明装填、护板、推进、排汽与过载动作。");
        EquipmentAbilityBindingDefinition ring = bindings.Values.SingleOrDefault(binding =>
            binding.GetProfiles<EquipmentNormalWeaponHitBonusDefinition>().Any(value => value.ProfileId == "rusted_gear_ring_acid"));
        _test.True(ring != null, "锈蚀之戒应声明正常行动首命中酸蚀附伤。");
        _test.True(ring?.GetProfiles<EquipmentNormalWeaponHitBonusDefinition>().Single().Priority == 10
            && ring.GetProfiles<EquipmentNormalWeaponHitBonusDefinition>().Single().DiceCount == 1
            && ring.GetProfiles<EquipmentNormalWeaponHitBonusDefinition>().Single().DiceSides == 4,
            "戒指附伤应为优先级10的1D4。");
        EquipmentAbilityBindingDefinition badge = bindings.Values.SingleOrDefault(binding =>
            binding.GetProfiles<EquipmentCheckAuraDefinition>().Any(aura => aura.AuraId == "rusted_gear_badge_constitution_save"));
        _test.True(badge?.GetProfiles<EquipmentCheckAuraDefinition>().Single().ExcludeSourceUnit == true,
            "徽章光环应排除佩戴者，只保护其他友方。");
        EquipmentGrantedActionDefinition overdrive = source.GrantedActions.SingleOrDefault(action =>
            action.GrantedActionId == "grant.rusted_gear.overdrive");
        _test.True(overdrive?.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
            && overdrive.MaxUsesPerPeriod == 1
            && overdrive.UsageOwnerKind == EquipmentAbilityUsageOwnerKind.GearSetBattle,
            "过载应由套装战斗账本限制为每战一次。");
        EquipmentAbilityBindingDefinition trinket = bindings.Values.SingleOrDefault(binding =>
            binding.GrantedActions.Any(action => action.GrantedActionId == "grant.rusted_gear.raven_strike"));
        EquipmentGrantedActionDefinition raven = trinket?.GrantedActions.SingleOrDefault(action =>
            action.GrantedActionId == "grant.rusted_gear.raven_strike");
        _test.True(raven?.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay
            && raven.MaxUsesPerPeriod == 3,
            "乌鸦啄击应正式授予且每日三次。");
        EquipmentAbilityReactionDefinition formStatus = source.Reactions.SingleOrDefault(reaction =>
            reaction.ReactionId == "reaction.rusted_gear.overdrive.apply_status");
        var statusPayload = formStatus?.Actions.SingleOrDefault()?.PayloadDefinition as ApplyStatusActionPayloadDefinition;
        _test.True(formStatus?.Trigger == EquipmentAbilityTriggerKind.OnGrantedSkillUsed
            && statusPayload?.StatusId == "rusted_gear_overdrive"
            && statusPayload.DurationTu == 180,
            "过载 grant 应在三件资源binding授予拥有180 TU时效的正式状态。");
        EquipmentAbilityBindingDefinition body = bindings.Values.SingleOrDefault(binding =>
            binding.GrantedActions.Any(action => action.GrantedActionId == "grant.rusted_gear.emergency_plating"));
        EquipmentGrantedActionDefinition plating = body?.GrantedActions.SingleOrDefault(action =>
            action.GrantedActionId == "grant.rusted_gear.emergency_plating");
        _test.True(plating?.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerBattle
            && plating.MaxUsesPerPeriod == 2,
            "应急装甲应正式授予且每战两次。");
        EquipmentAbilityBindingDefinition necklace = bindings.Values.SingleOrDefault(binding =>
            binding.GrantedActions.Any(action => action.GrantedActionId == "grant.rusted_gear.life_support"));
        EquipmentGrantedActionDefinition lifeSupport = necklace?.GrantedActions.SingleOrDefault(action =>
            action.GrantedActionId == "grant.rusted_gear.life_support");
        _test.True(lifeSupport?.UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay
            && lifeSupport.MaxUsesPerPeriod == 2,
            "应急维生应正式授予且每日两次。");
    }

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId)
            .Sum(modifier => modifier.Value);
}
