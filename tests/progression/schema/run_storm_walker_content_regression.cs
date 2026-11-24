using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_storm_walker_content_regression : LifecycleTestSceneTree
{
    private static readonly StringName SetId = "storm_walker_set";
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

            IReadOnlyDictionary<StringName, SkillDefinition> skills =
                progression.GetSkillDefinitionsTyped();
            IReadOnlyDictionary<StringName, TraitDefinition> traits =
                progression.GetTraitDefsTyped();
            IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings =
                progression.GetEquipmentAbilityBindingDefinitionsTyped();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefs = items.GetItemDefsTyped();

            AssertNoErrors("progression", progression.ValidateTyped());
            AssertNoErrors("items", items.ValidateTyped());
            AssertNoErrors(
                "item-trait",
                ItemTraitContentValidator.Validate(itemDefs, traits, "storm_walker_set")
            );
            AssertNoErrors("gear-set", sets.ValidateTyped(itemDefs, traits, bindings));
            _test.True(
                progression.GetEquipmentAbilityLastBuildResultTyped().Success,
                "风暴行者装备能力包应成功发布。"
            );

            AssertItems(itemDefs);
            AssertSet(sets.GetDefinitionsTyped(), traits);
            AssertSkills(skills);
            AssertBindings(progression.GetEquipmentAbilityPackDefinitionsTyped(), bindings);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        RequestTestExit(_test.Finish("Storm Walker production content regression"));
    }

    private void AssertItems(IReadOnlyDictionary<StringName, ItemDefinition> allItems)
    {
        var expected = new (string Id, string Slot, int Price, int MaxDex)[]
        {
            ("armor_storm_walker_head", "head", 17500, 3),
            ("armor_storm_walker_body", "body", 31000, 3),
            ("armor_storm_walker_hands", "hands", 13500, -1),
            ("armor_storm_walker_feet", "feet", 13500, -1),
            ("acc_storm_walker_cloak_6", "cloak", 11000, -1),
            ("acc_storm_walker_necklace_6", "necklace", 9000, -1),
            ("acc_storm_walker_ring_1_6", "ring_1", 7000, -1),
            ("acc_storm_walker_ring_2_6", "ring_2", 7000, -1),
            ("acc_storm_walker_trinket_6", "special_trinket", 8000, -1),
            ("acc_storm_walker_badge_6", "badge", 6000, -1),
        };
        var members = new List<ItemDefinition>();
        foreach ((string id, string slot, int price, int maxDex) in expected)
        {
            _test.True(allItems.TryGetValue(id, out ItemDefinition item), $"正式 item registry 缺少 {id}。");
            if (item == null)
                continue;
            members.Add(item);
            _test.Eq(item.BasePrice, price, $"{id} 基础价格不符。");
            _test.Eq(item.SellPrice, price / 2, $"{id} 出售价格应为基础价格一半。");
            _test.Eq(item.MaxDexBonus, maxDex, $"{id} 最大敏捷加值不符。");
            _test.True(
                item.EquipmentSlotIds.Count == 1 && item.EquipmentSlotIds[0] == slot,
                $"{id} 应只占据 {slot}。"
            );
            _test.True(!item.IsStackable && item.MaxStack == 1, $"{id} 应不可堆叠。");
            _test.True(
                item.Tags.Contains(SetId)
                    && item.Tags.Contains(new StringName("world_unique_equipment")),
                $"{id} 应携带套装与世界唯一标签。"
            );
            _test.Eq(item.TraitRollGroups.Count, 0, $"{id} 不得随机词条。");
            _test.Eq(item.TraitIds.Count, 1, $"{id} 应只有一个固定 trait。");
        }
        _test.Eq(members.Count, 10, "正式 registry 应加载风暴行者十件成员。");
        _test.Eq(members.Sum(item => item.BasePrice), 123500, "十件基础总价应为123500。");
        _test.Eq(members.Sum(item => item.SellPrice), 61750, "十件出售总价应为61750。");
        _test.Eq(SumAttribute(members, "armor_ac_bonus"), 9, "固定 AC 总计应为9。");
        _test.Eq(SumAttribute(members, "attack_bonus"), 2, "固定攻击加值总计应为2。");
        _test.Eq(SumAttribute(members, "mp_max"), 25, "固定最大法力总计应为25。");
        _test.Eq(SumAttribute(members, "move_point_capacity_bonus"), 4, "固定移动容量总计应为4。");
    }

    private void AssertSet(
        IReadOnlyDictionary<StringName, GearSetDefinition> sets,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        _test.True(sets.TryGetValue(SetId, out GearSetDefinition set), "正式 gear set registry 应包含风暴行者。");
        if (set == null)
            return;
        _test.Eq(set.MemberItemIds.Count, 10, "套装应有十个成员。");
        _test.Eq(set.UsageAnchorItemId, new StringName("armor_storm_walker_body"), "次数锚点应为链甲。");
        var expected = new (string Threshold, int Count, string Trait)[]
        {
            ("thunder_omen", 3, "gear_set.storm_walker.3.thunder_omen"),
            ("thunder_fist", 5, "gear_set.storm_walker.5.thunder_fist"),
            ("storm_charge", 7, "gear_set.storm_walker.7.storm_charge"),
            ("avatar", 10, "gear_set.storm_walker.10.avatar"),
        };
        foreach ((string thresholdId, int count, string traitId) in expected)
        {
            GearSetThresholdDefinition threshold = set.GetThresholdById(thresholdId);
            _test.True(threshold != null, $"缺少 {thresholdId} 阈值。");
            if (threshold == null)
                continue;
            _test.Eq(threshold.RequiredPieceCount, count, $"{thresholdId} 件数不符。");
            _test.True(
                threshold.GrantedTraitIds.SequenceEqual(new[] { new StringName(traitId) }),
                $"{thresholdId} 应只授予批准 trait。"
            );
            TraitDefinition trait = traits[traitId];
            _test.True(
                trait.Categories.Contains(new StringName("gear_set_bonus"))
                    && trait.Categories.Contains(new StringName("equipment_ability")),
                $"{traitId} 应声明套装与装备能力类别。"
            );
        }
        AssertLightningHalf(traits["equipment.storm_walker.head"], "头冠");
        AssertLightningHalf(traits["equipment.storm_walker.body"], "链甲");
        AssertLightningHalf(traits["equipment.storm_walker.cloak"], "斗篷");
        AssertLightningHalf(traits["gear_set.storm_walker.3.thunder_omen"], "三件套");
    }

    private void AssertSkills(IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        string[] ids =
        {
            "equipment_storm_walker_call_lightning",
            "equipment_storm_walker_tailwind",
            "equipment_storm_walker_storm_bottle",
            "gear_set_storm_walker_avatar",
        };
        foreach (string id in ids)
            _test.True(skills.ContainsKey(id), $"正式 skill registry 缺少 {id}。");
        _test.Eq(skills.Values.Count(skill => skill.Tags.Contains(SetId)), 4, "套装标签下应只有四项主动技能。");

        CombatSkillDefinition call = skills[ids[0]].CombatProfile;
        _test.True(call.ApCost == 2 && call.RangeValue == 6 && call.RequiresLos, "引雷应为2 AP、6格且需要视线。");
        _test.True(call.EffectDefinitions.Count == 2, "引雷应拆为全额伤害与独立失败控制两项效果。");
        CombatEffectDefinition callDamage = call.EffectDefinitions[0];
        CombatEffectDefinition callControl = call.EffectDefinitions[1];
        _test.True(callDamage.DamageTag == "lightning" && callDamage.DiceCount == 3 && callDamage.DiceSides == 10 && callDamage.SaveDc == 0, "引雷3D10应不受豁免减伤。");
        _test.True(callControl.StatusId == "paralyzed" && callControl.DurationTu == 60 && callControl.DamageTag == "lightning" && callControl.SaveDc == 16 && callControl.SaveAbility == "agility", "引雷控制应仅在敏捷DC16失败后麻痹60TU。");

        CombatSkillDefinition bottle = skills[ids[2]].CombatProfile;
        CombatEffectDefinition bottleDamage = bottle.EffectDefinitions.Single();
        _test.True(bottle.ApCost == 3 && bottle.RangeValue == 0 && bottle.TargetSelectionMode == "single_coord" && bottle.AreaPattern == "radius" && bottle.AreaValue == 3 && bottle.AreaOriginMode == "caster" && bottle.TargetTeamFilter == "any", "风暴瓶应为3 AP、选取自身地格后以施法者为中心展开半径3且影响所有阵营。");
        _test.True(bottleDamage.DamageTag == "lightning" && bottleDamage.DiceCount == 2 && bottleDamage.DiceSides == 10 && bottleDamage.SaveDc == 16 && bottleDamage.SaveAbility == "strength" && !bottleDamage.SavePartialOnSuccess && bottleDamage.SaveFailureStatusId == "prone" && bottleDamage.DurationTu == 60, "风暴瓶应为力量DC16失败2D10并倒地60TU、成功零伤害。");
        _test.True(skills[ids[1]].CombatProfile.ApCost == 1 && skills[ids[1]].CombatProfile.EffectDefinitions.Count == 0, "顺风应由装备 temporal profile 消费1 AP并准备下次行动。");
        _test.True(skills[ids[3]].CombatProfile.ApCost == 1 && skills[ids[3]].CombatProfile.EffectDefinitions.Count == 0, "化身应由装备 binding 消费1 AP并施加状态。");
    }

    private void AssertBindings(
        IReadOnlyDictionary<StringName, EquipmentAbilityContentPackDefinition> packs,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> bindings
    )
    {
        _test.True(packs.TryGetValue("equipment_ability.gear_set.storm_walker", out EquipmentAbilityContentPackDefinition pack), "正式风暴行者能力包应存在。");
        _test.Eq(pack?.Bindings.Count ?? 0, 14, "能力包应有十单件加四阈值绑定。");
        EquipmentAbilityBindingDefinition[] own = bindings.Values
            .Where(binding => binding.BindingId.ToString().Contains("storm_walker", StringComparison.Ordinal))
            .ToArray();
        _test.Eq(own.Length, 14, "正式 registry 应发布14条风暴行者 binding。");

        EquipmentChargeProfileDefinition body = bindings["binding.equipment.storm_walker.body"].GetProfiles<EquipmentChargeProfileDefinition>().Single();
        _test.True(body.PoolId == "storm_charge" && body.Capacity == 3 && body.AbsorbChanceBasisPoints == 5000 && body.AllowsDischarge, "链甲应以50%吸收率向共享三层电池供能并允许放电。");
        EquipmentChargeProfileDefinition seven = bindings["binding.gear_set.storm_walker.7.storm_charge"].GetProfiles<EquipmentChargeProfileDefinition>().Single();
        _test.True(seven.InitialTokens == 1 && seven.MoveMinDistance == 3 && seven.MoveCooldownTu == 80 && seven.GainOnHpDamage && seven.DischargeDiceCount == 1 && seven.DischargeDiceSides == 6, "七件电池应包含开战层、移动冷却、受雷充能与1D6放电。");

        EquipmentAbilityBindingDefinition necklace = bindings["binding.equipment.storm_walker.necklace"];
        EquipmentDamageResonanceDefinition resonance = necklace.GetProfiles<EquipmentDamageResonanceDefinition>().Single();
        EquipmentSaveModifierDefinition warning = necklace.GetProfiles<EquipmentSaveModifierDefinition>().Single();
        _test.True(resonance.ParentDamageTag == "lightning" && resonance.EnvironmentTag == "storm" && resonance.DiceCount == 1 && resonance.DiceSides == 6, "项链应在雷暴中为雷电父包追加一次1D6共鸣。");
        _test.True(warning.RequiredDamageTags.SequenceEqual(new[] { new StringName("lightning") }) && warning.SourceTeamFilter == "enemy" && warning.GrantAdvantage && warning.UsagePeriod == EquipmentAbilityUsagePeriodKind.PerWorldDay && warning.MaxUses == 1, "预警应为敌方雷电豁免每日一次优势。");

        EquipmentMeleeBurstDefinition ring = bindings["binding.equipment.storm_walker.ring_1"].GetProfiles<EquipmentMeleeBurstDefinition>().Single();
        _test.True(ring.DiceCount == 1 && ring.DiceSides == 8 && ring.DamageTag == "lightning" && ring.UsagePeriod == EquipmentAbilityUsagePeriodKind.PerWorldDay && ring.MaxUses == 3, "雷霆戒指应每日为三个近战段追加1D8。");

        AddDamageDiceActionPayloadDefinition hands = bindings["binding.equipment.storm_walker.hands"]
            .Reactions.Single().Actions.Single().PayloadDefinition as AddDamageDiceActionPayloadDefinition;
        AddDamageDiceActionPayloadDefinition five = bindings["binding.gear_set.storm_walker.5.thunder_fist"]
            .Reactions.Single().Actions.Single().PayloadDefinition as AddDamageDiceActionPayloadDefinition;
        _test.True(hands != null && five != null && hands.ReplacementGroupId == "storm_melee_die" && five.ReplacementGroupId == "storm_melee_die" && hands.ReplacementPriority == 200 && five.ReplacementPriority == 300 && hands.Dice.Terms.Single().DiceSides == 4 && five.Dice.Terms.Single().DiceSides == 6, "护手1D4与五件1D6应在同一替换组取五件档。");

        EquipmentTemporalProfileDefinition feet = bindings["binding.equipment.storm_walker.feet"].GetProfiles<EquipmentTemporalProfileDefinition>().Single();
        EquipmentTemporalProfileDefinition cloak = bindings["binding.equipment.storm_walker.cloak"].GetProfiles<EquipmentTemporalProfileDefinition>().Single();
        _test.True(feet.EnvironmentTag == "storm" && cloak.EnvironmentTag == "storm" && feet.ReplacementGroupId == "storm_weather_move" && cloak.ReplacementGroupId == "storm_weather_move" && feet.MovementCapacityBonus == 3 && cloak.MovementCapacityBonus == 2, "雷暴移动候选应在同组取胫甲+3。");
        EquipmentTemporalProfileDefinition tailwind = bindings["binding.equipment.storm_walker.ring_2"].GetProfiles<EquipmentTemporalProfileDefinition>().Single();
        _test.True(tailwind.PreparedMoveSkillId == "equipment_storm_walker_tailwind" && tailwind.PreparedMoveBonus == 2, "顺风应为下一次行动准备移动容量+2。");
        _test.Eq(bindings["binding.gear_set.storm_walker.3.thunder_omen"].GetProfiles<EquipmentTemporalProfileDefinition>().Single().InitialActionProgress, 5, "三件套应只在开战提供行动进度+5。");

        EquipmentAbilityBindingDefinition trinket = bindings["binding.equipment.storm_walker.trinket"];
        _test.True(trinket.GetProfiles<EquipmentExplorationModifierDefinition>().Any(modifier => modifier.Kind == "weather_forecast"), "风暴瓶应公开未来一世界日天气预测能力。");
        _test.True(trinket.GetProfiles<EquipmentExplorationModifierDefinition>().Count(modifier => modifier.Kind == "ability_check_bonus" && modifier.Bonus == 2) == 2, "风暴瓶应分别提供奥秘、自然检定+2。");
        _test.True(bindings["binding.equipment.storm_walker.cloak"].GrantedActions.Single().UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay && bindings["binding.equipment.storm_walker.ring_2"].GrantedActions.Single().UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay && trinket.GrantedActions.Single().UsagePeriodKind == EquipmentAbilityUsagePeriodKind.PerWorldDay, "三个单件主动应按装备实例每日一次计费。");

        EquipmentTemporalProfileDefinition avatar = bindings["binding.gear_set.storm_walker.10.avatar"].GetProfiles<EquipmentTemporalProfileDefinition>().Single();
        _test.True(avatar.RequiredStatusId == "storm_walker_avatar" && avatar.RefillChargePoolId == "storm_charge" && avatar.RefillOnSkillId == "gear_set_storm_walker_avatar" && avatar.MovementCapacityBonus == 2 && avatar.DamageAuraRadius == 2 && avatar.DamageAuraDiceCount == 1 && avatar.DamageAuraDiceSides == 6 && avatar.DamageAuraIntervalTu == 120, "化身应补满电池并提供移动+2与每目标120TU一次的两格1D6光环。");
        EquipmentAbilityReactionDefinition reaction = bindings["binding.gear_set.storm_walker.10.avatar"].Reactions.Single();
        ApplyStatusActionPayloadDefinition form = reaction.Actions[0].PayloadDefinition as ApplyStatusActionPayloadDefinition;
        ApplyStatusActionPayloadDefinition storm = reaction.Actions[1].PayloadDefinition as ApplyStatusActionPayloadDefinition;
        _test.True(form != null && form.StatusId == "storm_walker_avatar" && form.DurationTu == 240 && form.RemoveOnSourceDeactivated, "化身主状态应持续240TU并随来源移除。");
        _test.True(storm != null && storm.StatusId == "storm_walker_avatar" && storm.DurationTu == 240 && storm.AttackRollBonus == 2 && storm.SaveBonus == 2 && storm.RemoveOnSourceDeactivated && reaction.Actions[1].ConditionGroup != null, "雷暴化身应复用主状态，并在环境条件成立时提供攻击与六类豁免+2。");
    }

    private void AssertLightningHalf(TraitDefinition trait, string label) =>
        _test.True(
            trait.DamageResistanceEntries.Any(entry =>
                entry.DamageTag == "lightning" && entry.MitigationTier == "half"
            ),
            $"{label} 应提供雷电减半。"
        );

    private void AssertNoErrors(string label, IReadOnlyList<string> errors) =>
        _test.Eq(errors.Count, 0, $"{label} 正式导入/跨表校验应通过：{string.Join(" | ", errors)}");

    private static int SumAttribute(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items
            .SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId)
            .Sum(modifier => modifier.Value);
}

