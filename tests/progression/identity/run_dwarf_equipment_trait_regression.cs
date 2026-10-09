using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_dwarf_equipment_trait_regression : LifecycleTestSceneTree
{
    private const string PlainClothesId = "test_dwarf_plain_clothes";
    private const string TrainingShieldId = "test_dwarf_training_shield";
    private readonly TestHarness _test = new();
    private ContentSnapshot _content;
    private IReadOnlyDictionary<StringName, ItemDefinition> _itemDefinitions;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            _content = GameSessionTestFactory.GetProcessSnapshot();
            _itemDefinitions = BuildItemDefinitions();
            TestShieldDwarfEquipmentViewConditions();
            TestShieldDwarfBattleRefreshAndDefenseModes();
            TestGoldDwarfHpPercentComposesWithFixedEquipmentHp();
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Dwarf equipment trait regression"));
        }
    }

    private void TestShieldDwarfEquipmentViewConditions()
    {
        PartyMemberState member = CreateMember("shield_dwarf", agility: 12);
        if (member == null)
        {
            _test.Fail("盾矮人装备条件回归前置：正式建卡应成功。" );
            return;
        }

        PartyState party = BuildParty(member);
        using CharacterManagementModule manager = BuildManager(party);

        AssertEquipmentSnapshot(
            manager,
            member.member_id,
            new EquipmentState(),
            expectedArmorComponent: 0,
            expectedShieldComponent: 0,
            expectedArmorClass: 9,
            "裸体"
        );
        AssertEquipmentSnapshot(
            manager,
            member.member_id,
            Equip(PlainClothesId, "body"),
            expectedArmorComponent: 0,
            expectedShieldComponent: 0,
            expectedArmorClass: 9,
            "无护甲贡献的普通衣服"
        );
        AssertEquipmentSnapshot(
            manager,
            member.member_id,
            Equip(TrainingShieldId, "off_hand"),
            expectedArmorComponent: 0,
            expectedShieldComponent: 2,
            expectedArmorClass: 11,
            "只持盾"
        );
        AssertEquipmentSnapshot(
            manager,
            member.member_id,
            Equip("leather_jerkin", "body"),
            expectedArmorComponent: 3,
            expectedShieldComponent: 0,
            expectedArmorClass: 12,
            "正式轻甲"
        );
        AssertEquipmentSnapshot(
            manager,
            member.member_id,
            Equip("iron_scale_mail", "body"),
            expectedArmorComponent: 5,
            expectedShieldComponent: 0,
            expectedArmorClass: 14,
            "正式中甲"
        );
        AssertEquipmentSnapshot(
            manager,
            member.member_id,
            Equip("armor_phoenix_rebirth_body", "body"),
            expectedArmorComponent: 7,
            expectedShieldComponent: 0,
            expectedArmorClass: 16,
            "正式重甲"
        );

        _test.False(CharacterTraitService.HasEffectiveBodyArmor(
            Equip("iron_scale_mail", "body", durability: 0), id => _itemDefinitions[id]),
            "人工构造的零耐久残留视图也不能激活披甲条件。" );
        _test.False(CharacterTraitService.HasEffectiveBodyArmor(
            Equip("armor_phoenix_rebirth_head", "body"), id => _itemDefinitions[id]),
            "把有护甲贡献的头盔非法映射到身体槽不能激活披甲条件。" );
    }

    private void TestShieldDwarfBattleRefreshAndDefenseModes()
    {
        PartyMemberState member = CreateMember("shield_dwarf", agility: 12);
        if (member == null)
        {
            _test.Fail("盾矮人BattleUnit刷新回归前置：正式建卡应成功。" );
            return;
        }

        PartyState party = BuildParty(member);
        using CharacterManagementModule manager = BuildManager(party);
        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _itemDefinitions);
            BattleUnitState unit = runtime._unit_factory.BuildAllyUnits(
                party,
                new GDictionary()
            ).Single();

            unit.SetEquipmentView(Equip("iron_scale_mail", "body"));
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            AssertUnitArmor(unit, armorComponent: 5, armorClass: 14,
                "首次装备正式中甲后应只取得一次条件护甲+1。" );
            AssertDefenseModes(unit, normalAc: 14, touchAc: 9, flatFootedAc: 13);

            runtime._unit_factory.RefreshEquipmentProjection(unit);
            AssertUnitArmor(unit, armorComponent: 5, armorClass: 14,
                "重复刷新同一装备视图不得叠加第二次条件护甲。" );

            unit.SetEquipmentView(Equip(PlainClothesId, "body"));
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            AssertUnitArmor(unit, armorComponent: 0, armorClass: 9,
                "换成普通衣服后应移除条件护甲与原身体护甲。" );

            unit.SetEquipmentView(Equip("iron_scale_mail", "body", durability: 1));
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            AssertUnitArmor(unit, armorComponent: 5, armorClass: 14,
                "仍有一点耐久的中甲应正常激活披甲收益。" );
            using (var durabilityFixture = new CombatEffectDef
            {
                effect_type = "equipment_durability_damage",
                power = 100,
                equipment_durability_slot_weights = new Godot.Collections.Array<CombatEffectSlotWeightDef>
                {
                    new() { slot_id = "body", weight = 1 },
                },
                @params = new GDictionary
                {
                    ["max_damaged_items"] = 1,
                    ["target_slots"] = new Godot.Collections.Array<StringName> { "body" },
                },
            })
            {
                CombatEffectDefinition destruction = CombatEffectDefinition.FromDiagnosticFixture(
                    durabilityFixture, "test.dwarf.body_armor_destruction");
                runtime.GetDamageResolver().ResolveEffects(unit, unit, new[] { destruction });
            }
            _test.True(unit.GetEquipmentView().GetEntryForSlot("body") == null,
                "正式耐久摧毁应移除身体护甲条目。" );
            AssertUnitArmor(unit, armorComponent: 0, armorClass: 9,
                "正式耐久摧毁后应自动同时移除装备护甲与盾矮人条件+1。" );

            unit.SetEquipmentView(Equip("iron_scale_mail", "body"));
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            AssertUnitArmor(unit, armorComponent: 5, armorClass: 14,
                "重新穿戴有效护甲后应恢复一次披甲收益。" );

            unit.SetEquipmentView(new EquipmentState());
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            AssertUnitArmor(unit, armorComponent: 0, armorClass: 9,
                "卸下身体护甲后BattleUnit刷新应移除全部护甲分量。" );
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void TestGoldDwarfHpPercentComposesWithFixedEquipmentHp()
    {
        PartyMemberState member = CreateMember("gold_dwarf", agility: 10);
        if (member == null)
        {
            _test.Fail("黄金矮人生命管线回归前置：正式建卡应成功。" );
            return;
        }
        member.SetRacialGrowth("gold_dwarf_growth", 50, 0);

        PartyState party = BuildParty(member);
        using CharacterManagementModule manager = BuildManager(party);
        AttributeSnapshot baseSnapshot = manager.GetMemberAttributeSnapshotForEquipmentView(
            member.member_id,
            new EquipmentState()
        );
        _test.Eq(baseSnapshot.GetValue("hp_max"), 21,
            "黄金矮人G50不得重复叠加20%生命，裸体上限仍应为21。" );
        _test.Eq(baseSnapshot.GetValue("perception"), 12,
            "黄金矮人G50应保留独立感知+2成熟收益。" );

        EquipmentState ring = Equip("acc_phoenix_rebirth_ring_1", "ring_1");
        AttributeSnapshot equippedSnapshot = manager.GetMemberAttributeSnapshotForEquipmentView(
            member.member_id,
            ring
        );
        _test.Eq(equippedSnapshot.GetValue("hp_max"), 33,
            "黄金矮人应先合并正式装备固定HP+10，再由同一通用百分比池计算20%。" );

        var runtime = new BattleRuntimeModule();
        try
        {
            runtime.setup(manager, _content.Skills, item_defs: _itemDefinitions);
            BattleUnitState unit = runtime._unit_factory.BuildAllyUnits(
                party,
                new GDictionary()
            ).Single();
            _test.Eq(unit.attribute_snapshot.GetValue("hp_max"), 21,
                "无装备的黄金矮人BattleUnit应从正式属性管线取得21生命上限。" );
            unit.SetCurrentHp(15);

            unit.SetEquipmentView(ring);
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            _test.Eq(unit.attribute_snapshot.GetValue("hp_max"), 33,
                "BattleUnit装备刷新应得到放大后的33生命上限。" );
            _test.Eq(unit.GetCurrentHp(), 15,
                "生命上限提高不得治疗已经受伤的黄金矮人。" );

            runtime._unit_factory.RefreshEquipmentProjection(unit);
            _test.Eq(unit.attribute_snapshot.GetValue("hp_max"), 33,
                "重复装备刷新不得重复叠加黄金矮人生命百分比。" );
            _test.Eq(unit.GetCurrentHp(), 15,
                "重复装备刷新不得返还生命。" );

            unit.SetCurrentHp(32);
            unit.SetEquipmentView(new EquipmentState());
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            _test.Eq(unit.attribute_snapshot.GetValue("hp_max"), 21,
                "卸下固定HP装备后应恢复21生命上限。" );
            _test.Eq(unit.GetCurrentHp(), 21,
                "当前生命超过降低后的上限时应夹取到21。" );

            unit.SetEquipmentView(ring);
            runtime._unit_factory.RefreshEquipmentProjection(unit);
            _test.Eq(unit.attribute_snapshot.GetValue("hp_max"), 33,
                "重新装备固定HP装备应再次得到33上限。" );
            _test.Eq(unit.GetCurrentHp(), 21,
                "重新提高生命上限不得把当前生命补满。" );
        }
        finally
        {
            runtime.dispose();
        }
    }

    private void AssertEquipmentSnapshot(
        CharacterManagementModule manager,
        StringName memberId,
        EquipmentState equipment,
        int expectedArmorComponent,
        int expectedShieldComponent,
        int expectedArmorClass,
        string label
    )
    {
        AttributeSnapshot snapshot = manager.GetMemberAttributeSnapshotForEquipmentView(
            memberId,
            equipment
        );
        _test.Eq(snapshot.GetValue(AttributeContentRules.ArmorAcBonus), expectedArmorComponent,
            $"{label}的armor_ac_bonus应来自正式装备视图且条件trait最多应用一次。" );
        _test.Eq(snapshot.GetValue(AttributeContentRules.ShieldAcBonus), expectedShieldComponent,
            $"{label}不得把盾牌分量误当作身体护甲激活条件。" );
        _test.Eq(snapshot.GetValue(AttributeService.ToStringName(AttributeIdKind.ArmorClass)), expectedArmorClass,
            $"{label}应得到正式总AC。" );
    }

    private void AssertUnitArmor(
        BattleUnitState unit,
        int armorComponent,
        int armorClass,
        string message
    )
    {
        _test.Eq(unit.attribute_snapshot.GetValue(AttributeContentRules.ArmorAcBonus), armorComponent,
            message);
        _test.Eq(unit.attribute_snapshot.GetValue(
            AttributeService.ToStringName(AttributeIdKind.ArmorClass)), armorClass, message);
    }

    private void AssertDefenseModes(
        BattleUnitState target,
        int normalAc,
        int touchAc,
        int flatFootedAc
    )
    {
        using var resolver = new BattleHitResolver();
        BattleUnitState source = new()
        {
            unit_id = "dwarf_armor_attack_source",
            faction_id = "enemy",
        };
        source.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.BaseAttackBonus),
            0
        );
        source.attribute_snapshot.SetValue(
            AttributeService.ToStringName(AttributeIdKind.AttackBonus),
            0
        );

        _test.Eq(TargetAc(resolver, source, target, "normal"), normalAc,
            "普通攻击应同时保留身体护甲、盾矮人条件护甲与敏捷分量。" );
        _test.Eq(TargetAc(resolver, source, target, "touch"), touchAc,
            "接触攻击应忽略身体护甲分量，包括盾矮人条件护甲。" );
        _test.Eq(TargetAc(resolver, source, target, "flat_footed"), flatFootedAc,
            "措手不及应移除正敏捷分量并保留身体护甲与盾矮人条件护甲。" );
    }

    private static int TargetAc(
        BattleHitResolver resolver,
        BattleUnitState source,
        BattleUnitState target,
        StringName mode
    )
    {
        SkillDefinition skill = TestSkillDefinitionProjection.BuildSkill(
            $"dwarf_armor_{mode}",
            combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                $"dwarf_armor_{mode}",
                attackDefenseMode: mode
            )
        );
        return resolver.BuildSkillDefinitionAttackCheck(source, target, skill, 0, 0)
            .TargetArmorClass;
    }

    private CharacterManagementModule BuildManager(PartyState party)
    {
        CharacterManagementModule manager = new();
        manager.setup(
            party,
            _content.Skills,
            _content.Professions,
            _content.Achievements,
            _itemDefinitions,
            _content.Quests,
            _content.Traits,
            null,
            _content.IdentityCatalog
        );
        return manager;
    }

    private IReadOnlyDictionary<StringName, ItemDefinition> BuildItemDefinitions()
    {
        var definitions = new Dictionary<StringName, ItemDefinition>(_content.Items)
        {
            [PlainClothesId] = BuildFixtureEquipment(
                PlainClothesId,
                "body",
                ItemEquipmentTypeKind.Armor,
                Array.Empty<AttributeModifierDefinition>(),
                "body",
                "cloth"
            ),
            [TrainingShieldId] = BuildFixtureEquipment(
                TrainingShieldId,
                "off_hand",
                ItemEquipmentTypeKind.Armor,
                new[]
                {
                    Modifier(AttributeContentRules.ShieldAcBonus, 2, TrainingShieldId),
                },
                "shield"
            ),
        };
        return definitions;
    }

    private static ItemDefinition BuildFixtureEquipment(
        StringName itemId,
        string slotId,
        ItemEquipmentTypeKind equipmentType,
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        params StringName[] tags
    )
    {
        using var builder = new TestItemDefinitionBuilder
        {
            item_id = itemId,
            display_name = itemId.ToString(),
            description = "Regression-only equipment view fixture.",
            is_stackable = false,
            max_stack = 1,
            CategoryKind = ItemCategoryKind.Equipment,
            EquipmentTypeKind = equipmentType,
            max_dex_bonus = 6,
        };
        builder.equipment_slot_ids.Add(slotId);
        foreach (StringName tag in tags)
            builder.tags.Add(tag);
        foreach (AttributeModifierDefinition modifier in modifiers)
            builder.attribute_modifiers.Add(modifier);
        return builder.ToDefinition();
    }

    private static AttributeModifierDefinition Modifier(
        StringName attributeId,
        int value,
        StringName sourceId
    ) => new(
        attributeId,
        AttributeModifierContentRules.ToStringName(AttributeModifierMode.Flat),
        value,
        0,
        "equipment",
        sourceId
    );

    private static EquipmentState Equip(
        StringName itemId,
        StringName slotId,
        int durability = -1
    )
    {
        var state = new EquipmentState();
        EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(
            itemId,
            $"eq_dwarf_{itemId}_{slotId}"
        );
        if (durability >= 0)
            instance.current_durability = durability;
        if (!state.SetEquippedEntry(slotId, itemId, new[] { slotId }, instance))
            throw new InvalidOperationException($"Failed to equip {itemId} in {slotId}.");
        return state;
    }

    private PartyMemberState CreateMember(StringName subraceId, int agility)
    {
        GDictionary payload = new()
        {
            ["display_name"] = "Dwarf Equipment Trait Test",
            ["race_id"] = "dwarf",
            ["subrace_id"] = subraceId,
            ["age_years"] = 18,
            ["biological_age_years"] = 18,
            ["astral_memory_years"] = 0,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = "dwarf_age_profile",
            ["natural_age_stage_id"] = "child",
            ["effective_age_stage_id"] = "child",
            ["effective_age_stage_source_type"] = "",
            ["effective_age_stage_source_id"] = "",
            ["strength"] = 10,
            ["agility"] = agility,
            ["constitution"] = 10,
            ["perception"] = 10,
            ["intelligence"] = 10,
            ["willpower"] = 10,
            ["action_threshold"] = 30,
            ["reroll_count"] = 0,
        };
        return CharacterCreationService.CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
            $"dwarf_equipment_{subraceId}",
            payload,
            _content.IdentityCatalog
        );
    }

    private static PartyState BuildParty(PartyMemberState member)
    {
        PartyState party = new()
        {
            leader_member_id = member.member_id,
            main_character_member_id = member.member_id,
            active_member_ids = new StringNameList { member.member_id },
        };
        party.SetMemberState(member);
        return party;
    }
}
