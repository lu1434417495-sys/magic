using System;
using System.Collections.Generic;
using Godot;

public partial class run_ability_check_service_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestKindsAndAttributeMappings();
            TestEquipmentAndStormOnlyBonuses();
            TestReplacementGroupTakesHighestBonus();
            TestProductionEquipmentExplorationBindings();
            TestProductionIronBulwarkExplorationBindings();
            TestInvalidRequestDoesNotRoll();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled ability check regression exception: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Ability check service regression"));
        }
    }

    private void TestKindsAndAttributeMappings()
    {
        var expected = new Dictionary<AbilityCheckKind, StringName>
        {
            [AbilityCheckKind.Strength] = "strength_modifier",
            [AbilityCheckKind.Perception] = "perception_modifier",
            [AbilityCheckKind.Arcana] = "intelligence_modifier",
            [AbilityCheckKind.Nature] = "willpower_modifier",
            [AbilityCheckKind.Intimidation] = "willpower_modifier",
            [AbilityCheckKind.Persuasion] = "willpower_modifier",
            [AbilityCheckKind.Religion] = "willpower_modifier",
            [AbilityCheckKind.Athletics] = "strength_modifier",
            [AbilityCheckKind.Investigation] = "intelligence_modifier",
        };
        foreach ((AbilityCheckKind kind, StringName modifierId) in expected)
        {
            _test.Eq(
                AbilityCheckService.Parse(AbilityCheckService.ToStringName(kind)),
                kind,
                $"{kind} 的稳定 check_kind 应可往返。 "
            );
            _test.Eq(
                AbilityCheckService.GetAttributeModifierId(kind),
                modifierId,
                $"{kind} 应使用已确认的属性调整来源。 "
            );
        }
    }

    private void TestReplacementGroupTakesHighestBonus()
    {
        AttributeSnapshot attributes = new();
        attributes.SetValue("willpower_modifier", 2);
        var bonuses = new AbilityCheckEquipmentBonus[]
        {
            new()
            {
                ModifierId = "trinket_persuasion",
                BindingId = "dawn_trinket_checks",
                SourceEquipmentInstanceId = "dawn_trinket_instance",
                CheckKind = AbilityCheckKind.Persuasion,
                Bonus = 3,
                ReplacementGroupId = "dawn_paladin_persuasion",
            },
            new()
            {
                ModifierId = "badge_persuasion",
                BindingId = "dawn_badge_checks",
                SourceEquipmentInstanceId = "dawn_badge_instance",
                CheckKind = AbilityCheckKind.Persuasion,
                Bonus = 3,
                ReplacementGroupId = "dawn_paladin_persuasion",
            },
            new()
            {
                ModifierId = "other_persuasion",
                BindingId = "other_checks",
                CheckKind = AbilityCheckKind.Persuasion,
                Bonus = 1,
            },
        };
        AbilityCheckResult result = AbilityCheckService.Resolve(
            AbilityCheckKind.Persuasion,
            16,
            attributes,
            bonuses,
            Array.Empty<StringName>(),
            new FixedRoller(10)
        );
        _test.Eq(result.EquipmentBonus, 4, "同组说服+3只取一份，独立来源+1仍叠加。 ");
        _test.Eq(result.AppliedEquipmentBonuses.Count, 2, "应用列表只保留同组胜者与未分组修正。 ");
        _test.Eq(result.AppliedEquipmentBonuses[0].BindingId, "dawn_badge_checks",
            "相同加值时按稳定 binding id 决胜。 ");
        _test.Eq(result.Total, 16, "替换组结果仍与意志调整值及 d20 正确相加。 ");
    }

    private void TestEquipmentAndStormOnlyBonuses()
    {
        AttributeSnapshot attributes = new();
        attributes.SetValue("strength", 14);
        var bonuses = new AbilityCheckEquipmentBonus[]
        {
            new()
            {
                ModifierId = "ring_strength",
                CheckKind = AbilityCheckKind.Strength,
                Bonus = 2,
            },
            new()
            {
                ModifierId = "crown_storm_strength",
                CheckKind = AbilityCheckKind.Strength,
                Bonus = 3,
                EnvironmentTag = "storm",
            },
        };

        AbilityCheckResult clear = AbilityCheckService.Resolve(
            AbilityCheckKind.Strength,
            20,
            attributes,
            bonuses,
            new[] { new StringName("clear") },
            new FixedRoller(12)
        );
        _test.Eq(clear.AttributeModifier, 2, "14 力量应提供 +2 属性调整。 ");
        _test.Eq(clear.EquipmentBonus, 2, "晴天只能应用常驻 +2 装备检定加值。 ");
        _test.Eq(clear.Total, 16, "晴天总值应为 12+2+2。 ");
        _test.False(clear.Success, "16 对 DC20 应失败。 ");

        AbilityCheckResult storm = AbilityCheckService.Resolve(
            AbilityCheckKind.Strength,
            19,
            attributes,
            bonuses,
            new[] { new StringName("rain"), new StringName("storm") },
            new FixedRoller(12)
        );
        _test.Eq(storm.EquipmentBonus, 5, "雷暴应叠加常驻 +2 与 storm-only +3。 ");
        _test.Eq(storm.Total, 19, "雷暴总值应为 12+2+5。 ");
        _test.True(storm.Success, "总值等于 DC 应成功。 ");
    }

    private void TestInvalidRequestDoesNotRoll()
    {
        var roller = new FixedRoller(20);
        AbilityCheckResult result = AbilityCheckService.Resolve(
            AbilityCheckKind.Unknown,
            10,
            new AttributeSnapshot(),
            System.Array.Empty<AbilityCheckEquipmentBonus>(),
            System.Array.Empty<StringName>(),
            roller
        );
        _test.False(result.IsValid, "未知检定类型应 fail closed。 ");
        _test.Eq(roller.RollCount, 0, "无效请求不得消耗检定随机数。 ");
    }

    private void TestProductionEquipmentExplorationBindings()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        EquipmentState equipment = new();
        var traits = new List<BattleEffectiveTraitInstanceState>();
        AddEquippedTrait(
            equipment,
            traits,
            "head",
            "armor_storm_walker_head",
            "equipment.storm_walker.head",
            "storm_head_instance"
        );
        AddEquippedTrait(
            equipment,
            traits,
            "ring_1",
            "acc_storm_walker_ring_1_6",
            "equipment.storm_walker.ring_1",
            "storm_ring_instance"
        );
        AddEquippedTrait(
            equipment,
            traits,
            "special_trinket",
            "acc_storm_walker_trinket_6",
            "equipment.storm_walker.trinket",
            "storm_trinket_instance"
        );
        AddEquippedTrait(
            equipment,
            traits,
            "badge",
            "acc_storm_walker_badge_6",
            "equipment.storm_walker.badge",
            "storm_badge_instance"
        );

        EquipmentExplorationModifierSnapshot resolved =
            EquipmentExplorationModifierResolver.Resolve(
                new BattleEffectiveTraitProjection(traits),
                equipment,
                content.EquipmentAbilityBindings,
                content.Traits,
                content.Items
            );
        _test.True(resolved.HasWeatherForecast, "正式风暴瓶装备 binding 应授予天气预测。 ");
        AssertEquipmentBonus(resolved, AbilityCheckKind.Strength, 2);
        AssertEquipmentBonus(resolved, AbilityCheckKind.Perception, 3, "storm");
        AssertEquipmentBonus(resolved, AbilityCheckKind.Arcana, 2);
        AssertEquipmentBonus(resolved, AbilityCheckKind.Nature, 2);
        AssertEquipmentBonus(resolved, AbilityCheckKind.Intimidation, 2);
        AssertEquipmentBonus(resolved, AbilityCheckKind.Persuasion, 2);

        equipment.ClearSlot("special_trinket");
        EquipmentExplorationModifierSnapshot withoutBottle =
            EquipmentExplorationModifierResolver.Resolve(
                new BattleEffectiveTraitProjection(traits),
                equipment,
                content.EquipmentAbilityBindings,
                content.Traits,
                content.Items
            );
        _test.False(
            withoutBottle.HasWeatherForecast,
            "卸下风暴瓶后，即使旧 trait 投影仍在，也不得继续显示天气预测。"
        );
    }

    private void TestProductionIronBulwarkExplorationBindings()
    {
        ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
        EquipmentState equipment = new();
        var traits = new List<BattleEffectiveTraitInstanceState>();
        AddEquippedTrait(
            equipment,
            traits,
            "special_trinket",
            "acc_iron_bulwark_trinket_9",
            "equipment.iron_bulwark.trinket",
            "iron_bulwark_trinket_instance"
        );
        AddEquippedTrait(
            equipment,
            traits,
            "badge",
            "acc_iron_bulwark_badge_9",
            "equipment.iron_bulwark.badge",
            "iron_bulwark_badge_instance"
        );

        EquipmentExplorationModifierSnapshot resolved =
            EquipmentExplorationModifierResolver.Resolve(
                new BattleEffectiveTraitProjection(traits),
                equipment,
                content.EquipmentAbilityBindings,
                content.Traits,
                content.Items
            );
        AssertResolvedEquipmentBonus(resolved, AbilityCheckKind.Persuasion, 2);
        AssertResolvedEquipmentBonus(resolved, AbilityCheckKind.Athletics, 2);
        AssertResolvedEquipmentBonus(resolved, AbilityCheckKind.Intimidation, 2);
        _test.Eq(
            AbilityCheckService.GetAppliedEquipmentBonuses(
                AbilityCheckKind.Persuasion,
                resolved.AbilityCheckBonuses,
                Array.Empty<StringName>()
            ).Count,
            1,
            "铁壁军旗与徽章的正式说服+2应按bulwark_persuasion组只应用一个来源。"
        );

        equipment.ClearSlot("special_trinket");
        EquipmentExplorationModifierSnapshot withoutTrinket =
            EquipmentExplorationModifierResolver.Resolve(
                new BattleEffectiveTraitProjection(traits),
                equipment,
                content.EquipmentAbilityBindings,
                content.Traits,
                content.Items
            );
        AssertResolvedEquipmentBonus(withoutTrinket, AbilityCheckKind.Persuasion, 2);
        AssertResolvedEquipmentBonus(withoutTrinket, AbilityCheckKind.Athletics, 0);
        AssertResolvedEquipmentBonus(withoutTrinket, AbilityCheckKind.Intimidation, 2);

        equipment.ClearSlot("badge");
        EquipmentExplorationModifierSnapshot withoutIronBulwark =
            EquipmentExplorationModifierResolver.Resolve(
                new BattleEffectiveTraitProjection(traits),
                equipment,
                content.EquipmentAbilityBindings,
                content.Traits,
                content.Items
            );
        AssertResolvedEquipmentBonus(withoutIronBulwark, AbilityCheckKind.Persuasion, 0);
        AssertResolvedEquipmentBonus(withoutIronBulwark, AbilityCheckKind.Athletics, 0);
        AssertResolvedEquipmentBonus(withoutIronBulwark, AbilityCheckKind.Intimidation, 0);
    }

    private void AssertResolvedEquipmentBonus(
        EquipmentExplorationModifierSnapshot snapshot,
        AbilityCheckKind kind,
        int expectedBonus
    )
    {
        AbilityCheckResult result = AbilityCheckService.Resolve(
            kind,
            10,
            new AttributeSnapshot(),
            snapshot.AbilityCheckBonuses,
            Array.Empty<StringName>(),
            new FixedRoller(10)
        );
        _test.True(result.IsValid, $"正式 {kind} 装备检定请求应有效。 ");
        _test.Eq(result.EquipmentBonus, expectedBonus,
            $"正式铁壁装备绑定应投影并消费 {kind} 加值。 ");
    }

    private void AssertEquipmentBonus(
        EquipmentExplorationModifierSnapshot snapshot,
        AbilityCheckKind kind,
        int expectedBonus,
        StringName expectedEnvironmentTag = default
    )
    {
        int total = 0;
        bool expectUnconditional = IsEmpty(expectedEnvironmentTag);
        bool foundEnvironment = false;
        foreach (AbilityCheckEquipmentBonus bonus in snapshot.AbilityCheckBonuses)
        {
            if (bonus.CheckKind != kind)
                continue;
            total += bonus.Bonus;
            if (
                expectUnconditional
                    ? IsEmpty(bonus.EnvironmentTag)
                    : bonus.EnvironmentTag == expectedEnvironmentTag
            )
                foundEnvironment = true;
        }
        _test.Eq(total, expectedBonus, $"正式 {kind} 装备检定加值应正确投影。 ");
        _test.True(foundEnvironment, $"正式 {kind} 装备检定环境条件应正确投影。 ");
    }

    private static bool IsEmpty(StringName value) =>
        value == null || string.IsNullOrEmpty(value.ToString());

    private static void AddEquippedTrait(
        EquipmentState equipment,
        ICollection<BattleEffectiveTraitInstanceState> traits,
        StringName slotId,
        StringName itemId,
        StringName traitId,
        StringName instanceId
    )
    {
        equipment.SetEquippedEntry(
            slotId,
            itemId,
            new[] { slotId },
            EquipmentInstanceState.CreateInstance(itemId, instanceId)
        );
        traits.Add(
            new BattleEffectiveTraitInstanceState
            {
                trait_id = traitId,
                effective_instance_key = $"{instanceId}:{traitId}",
                source_type = "equipment_fixed",
                source_id = instanceId,
            }
        );
    }

    private sealed class FixedRoller : IAbilityCheckD20Roller
    {
        private readonly int _value;
        internal FixedRoller(int value) => _value = value;
        internal int RollCount { get; private set; }

        public int RollD20()
        {
            RollCount++;
            return _value;
        }
    }
}
