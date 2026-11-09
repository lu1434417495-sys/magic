using System;
using System.Collections.Generic;
using Godot;
using GDictionary = Godot.Collections.Dictionary;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

public partial class run_battle_unit_factory_weapon_projection_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private ContentSnapshot _contentSnapshot;

    public override void _Initialize()
    {
        ProcessFrame += RunOnFirstProcessFrame;
    }

    private void RunOnFirstProcessFrame()
    {
        ProcessFrame -= RunOnFirstProcessFrame;
        _contentSnapshot = GameSessionTestFactory.GetProcessSnapshot();
        try
        {
            TestBattleUnitFactoryProjectsLearnedActiveSkillLevel();
            TestBattleUnitFactoryProjectsPlayerWeaponProfiles();
            TestBattleUnitFactoryProjectsEffectiveTraits();
            TestBattleUnitFactoryRefreshesEffectiveTraitsFromBattleLocalEquipment();
            TestBattleUnitFactoryProjectsPlayerEquipmentAbilitySources();
            TestBattleUnitFactoryRefreshUsesBattleLocalEquipmentView();
            RequestTestExit(_test.Finish("Battle unit factory weapon projection regression"));
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
            RequestTestExit(_test.Finish("Battle unit factory weapon projection regression"));
        }
    }

    private void TestBattleUnitFactoryProjectsPlayerWeaponProfiles()
    {
        TestItemDefinitionBuilder bronzeSword = MakeWeapon(
            "bronze_sword",
            "shortsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Pierce),
            1,
            MakeWeaponDice(1, 6, 0),
            null,
            Array.Empty<StringName>()
        );
        TestItemDefinitionBuilder ironGreatsword = MakeWeapon(
            "iron_greatsword",
            "greatsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            1,
            null,
            MakeWeaponDice(2, 6, 0),
            new[] { new StringName("two_handed"), new StringName("heavy") }
        );
        TestItemDefinitionBuilder trainingLongsword = MakeWeapon(
            "training_longsword",
            "longsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            1,
            MakeWeaponDice(1, 8, 0),
            MakeWeaponDice(1, 10, 0),
            new[] { new StringName("versatile") }
        );
        TestItemDefinitionBuilder trainingShield = MakeOffHandEquipment("training_shield");

        using BattleRuntimeScope runtimeScope = BuildRuntimeWithMemberItems(
            bronzeSword,
            ironGreatsword,
            trainingLongsword,
            trainingShield
        );
        PartyState partyState = runtimeScope.PartyState;
        PartyMemberState memberState = partyState.GetMemberState("hero");
        BattleUnitFactory factory = runtimeScope.Runtime._unit_factory;

        memberState.equipment_state = new EquipmentState();
        BattleUnitState unarmed = BuildSingleAllyUnit(factory, partyState, "unarmed");
        BattleWeaponProjectionValues unarmedWeapon =
            unarmed?.GetWeaponProjectionReadViewTyped().Values ?? default;
        _test.Eq(
            unarmedWeapon.ProfileKind,
            BattleUnitState.ToStringName(BattleWeaponProfileKind.Unarmed),
            "unarmed player should project unarmed weapon kind."
        );
        _test.Eq(
            unarmedWeapon.ProfileTypeId,
            (StringName)"unarmed",
            "unarmed player should project unarmed profile type."
        );
        _test.Eq(
            unarmedWeapon.OneHandedDice.DiceSides,
            4,
            "unarmed player should project 1D4 weapon dice."
        );
        _test.Eq(
            unarmedWeapon.PhysicalDamageTag,
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Blunt),
            "unarmed player should project blunt damage tag."
        );
        _test.Eq(
            unarmedWeapon.DamageNature,
            DamageNatureKind.Nonmagical,
            "ordinary unarmed player attacks should explicitly project nonmagical damage."
        );
        _test.Eq(
            unarmedWeapon.AttackRange,
            1,
            "unarmed player should project range 1."
        );

        memberState.equipment_state = new EquipmentState();
        memberState.equipment_state.SetEquippedEntry(
            "main_hand",
            bronzeSword.item_id,
            SlotIds("main_hand"),
            MakeEquipmentInstance(bronzeSword.item_id, "weapon_projection_bronze")
        );
        BattleUnitState oneHanded = BuildSingleAllyUnit(factory, partyState, "one-handed");
        _test.True(oneHanded != null, "one-handed weapon fixture should build a battle unit.");
        if (oneHanded == null)
        {
            return;
        }

        BattleWeaponProjectionValues oneHandedWeapon =
            oneHanded.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            oneHandedWeapon.ProfileKind,
            BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
            "one-handed weapon should project equipped weapon kind."
        );
        _test.Eq(
            oneHandedWeapon.ItemId,
            bronzeSword.item_id,
            "one-handed weapon should preserve item id."
        );
        _test.Eq(
            oneHandedWeapon.ProfileTypeId,
            (StringName)"shortsword",
            "one-handed weapon should preserve profile type."
        );
        _test.Eq(
            oneHandedWeapon.OneHandedDice.DiceSides,
            6,
            "one-handed weapon should preserve 1D6 dice."
        );
        _test.True(
            !oneHandedWeapon.TwoHandedDice.HasUsableDice,
            "one-handed weapon should not project two-handed dice."
        );
        _test.Eq(
            oneHandedWeapon.PhysicalDamageTag,
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Pierce),
            "one-handed weapon should preserve damage tag."
        );
        _test.True(
            oneHanded != null && !oneHandedWeapon.UsesTwoHands,
            "one-handed weapon should not mark two-handed grip."
        );

        memberState.equipment_state = new EquipmentState();
        memberState.equipment_state.SetEquippedEntry(
            "main_hand",
            ironGreatsword.item_id,
            SlotIds("main_hand", "off_hand"),
            MakeEquipmentInstance(ironGreatsword.item_id, "weapon_projection_greatsword")
        );
        BattleUnitState twoHanded = BuildSingleAllyUnit(factory, partyState, "two-handed");
        _test.True(twoHanded != null, "two-handed weapon fixture should build a battle unit.");
        if (twoHanded == null)
        {
            return;
        }

        BattleWeaponProjectionValues twoHandedWeapon =
            twoHanded.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            twoHandedWeapon.ProfileTypeId,
            (StringName)"greatsword",
            "two-handed weapon should preserve greatsword profile."
        );
        _test.True(
            !twoHandedWeapon.OneHandedDice.HasUsableDice,
            "two-handed weapon should not project one-handed dice."
        );
        _test.Eq(
            twoHandedWeapon.TwoHandedDice.DiceCount,
            2,
            "two-handed weapon should preserve 2D6 dice count."
        );
        _test.Eq(
            twoHandedWeapon.PhysicalDamageTag,
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            "two-handed weapon should preserve slash damage tag."
        );
        _test.Eq(
            twoHandedWeapon.CurrentGrip,
            BattleUnitState.ToStringName(BattleWeaponGripKind.TwoHanded),
            "two-handed weapon should project two-handed grip."
        );
        _test.True(
            twoHanded != null && twoHandedWeapon.UsesTwoHands,
            "two-handed weapon should mark two-handed usage."
        );
        _test.Eq(
            twoHandedWeapon.InstanceId,
            (StringName)"weapon_projection_greatsword",
            "equipped weapon projection should preserve the concrete equipment instance id."
        );
        _test.True(
            twoHandedWeapon.IsHeavy,
            "heavy weapon property should survive character and battle-unit projection."
        );

        memberState.equipment_state = new EquipmentState();
        memberState.equipment_state.SetEquippedEntry(
            "main_hand",
            trainingLongsword.item_id,
            SlotIds("main_hand"),
            MakeEquipmentInstance(trainingLongsword.item_id, "weapon_projection_longsword")
        );
        BattleUnitState versatile = BuildSingleAllyUnit(factory, partyState, "versatile");
        BattleWeaponProjectionValues versatileWeapon =
            versatile?.GetWeaponProjectionReadViewTyped().Values ?? default;
        _test.True(
            versatile != null && versatileWeapon.IsVersatile,
            "versatile weapon should preserve versatile flag."
        );
        _test.Eq(
            versatileWeapon.OneHandedDice.DiceSides,
            8,
            "versatile weapon should preserve one-handed dice."
        );
        _test.Eq(
            versatileWeapon.TwoHandedDice.DiceSides,
            10,
            "versatile weapon should preserve two-handed dice."
        );
        _test.Eq(
            versatileWeapon.CurrentGrip,
            BattleUnitState.ToStringName(BattleWeaponGripKind.TwoHanded),
            "versatile weapon with empty off-hand should use two-handed grip."
        );
        _test.True(
            versatile != null && versatileWeapon.UsesTwoHands,
            "versatile weapon with empty off-hand should mark two-handed usage."
        );
        versatile?.GetEquipmentView()
            .SetEquippedEntry(
                "off_hand",
                trainingShield.item_id,
                SlotIds("off_hand"),
                MakeEquipmentInstance(trainingShield.item_id, "weapon_projection_shield")
            );
        factory.RefreshWeaponProjection(versatile);
        versatileWeapon =
            versatile?.GetWeaponProjectionReadViewTyped().Values ?? default;
        _test.Eq(
            versatileWeapon.CurrentGrip,
            BattleUnitState.ToStringName(BattleWeaponGripKind.OneHanded),
            "versatile weapon with occupied off-hand should fall back to one-handed grip."
        );
        _test.True(
            versatile != null && !versatileWeapon.UsesTwoHands,
            "versatile weapon with occupied off-hand should clear two-handed usage."
        );
        _test.Eq(
            versatileWeapon.TwoHandedDice.DiceSides,
            10,
            "versatile refresh should preserve two-handed dice for later switching."
        );
    }

    private void TestBattleUnitFactoryRefreshUsesBattleLocalEquipmentView()
    {
        TestItemDefinitionBuilder bronzeSword = MakeWeapon(
            "bronze_sword",
            "shortsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Pierce),
            1,
            MakeWeaponDice(1, 6, 0),
            null,
            Array.Empty<StringName>()
        );
        TestItemDefinitionBuilder ironGreatsword = MakeWeapon(
            "iron_greatsword",
            "greatsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            1,
            null,
            MakeWeaponDice(2, 6, 0),
            Array.Empty<StringName>()
        );

        using BattleRuntimeScope runtimeScope = BuildRuntimeWithMemberItems(
            bronzeSword,
            ironGreatsword
        );
        PartyState partyState = runtimeScope.PartyState;
        PartyMemberState memberState = partyState.GetMemberState("hero");
        memberState.equipment_state = new EquipmentState();
        memberState.equipment_state.SetEquippedEntry(
            "main_hand",
            bronzeSword.item_id,
            SlotIds("main_hand"),
            MakeEquipmentInstance(bronzeSword.item_id, "battle_start_sword")
        );

        BattleUnitFactory factory = runtimeScope.Runtime._unit_factory;
        BattleUnitState unit = BuildSingleAllyUnit(factory, partyState, "battle-local");
        BattleWeaponProjectionValues unitWeapon =
            unit?.GetWeaponProjectionReadViewTyped().Values ?? default;
        _test.True(unit != null, "test setup should build one ally unit.");
        if (unit == null)
        {
            return;
        }

        _test.True(
            !ReferenceEquals(unit.GetEquipmentView(), memberState.equipment_state),
            "battle unit should duplicate equipment view instead of sharing member state."
        );
        _test.Eq(
            unitWeapon.ItemId,
            bronzeSword.item_id,
            "initial weapon projection should come from battle-local equipment view."
        );
        unit.GetEquipmentView()
            .SetEquippedEntry(
                "main_hand",
                ironGreatsword.item_id,
                SlotIds("main_hand", "off_hand"),
                MakeEquipmentInstance(ironGreatsword.item_id, "battle_swap_greatsword")
            );

        factory.RefreshWeaponProjection(unit);
        unitWeapon = unit.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            unitWeapon.ItemId,
            ironGreatsword.item_id,
            "refresh_weapon_projection should continue reading battle-local equipment view."
        );
        _test.Eq(
            ProgressionDataUtils.to_string_name(
                memberState.equipment_state.GetEquippedItemId("main_hand")
            ),
            bronzeSword.item_id,
            "refresh_weapon_projection should not write back to member equipment state."
        );

        factory.RefreshBattleUnit(unit);
        unitWeapon = unit.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            unitWeapon.ItemId,
            ironGreatsword.item_id,
            "refresh_battle_unit should not rehydrate equipment view from member state."
        );
        _test.Eq(
            ProgressionDataUtils.to_string_name(
                unit.GetEquipmentView().GetEquippedInstanceId("main_hand")
            ),
            (StringName)"battle_swap_greatsword",
            "battle-local equipment view should keep the swapped instance id after refresh."
        );
    }

    private void TestBattleUnitFactoryProjectsEffectiveTraits()
    {
        using BattleRuntimeScope runtimeScope = BuildRuntimeWithMemberTrait();
        BattleUnitState unit = BuildSingleAllyUnit(
            runtimeScope.Runtime._unit_factory,
            runtimeScope.PartyState,
            "effective-traits"
        );

        _test.Eq(
            unit.GetEffectiveTraitInstanceCountTyped(),
            1,
            "BattleUnitFactory should project effective trait payload for player units."
        );
        BattleEffectiveTraitInstanceReadView first =
            unit.GetEffectiveTraitsReadViewTyped().Instances[0];
        _test.Eq(
            first.TraitId,
            new StringName("halfling_luck"),
            "effective trait payload should preserve trait id."
        );
        _test.Eq(
            first.EffectiveInstanceKey,
            new StringName("halfling_luck"),
            "unique character trait should collapse to trait id effective key."
        );
        _test.Eq(
            first.SourceType,
            new StringName("character"),
            "effective trait payload should preserve source type."
        );
        _test.True(
            unit.HasEffectiveTrait("halfling_luck"),
            "effective_trait_ids should be derived from projected effective payload."
        );
    }

    private void TestBattleUnitFactoryRefreshesEffectiveTraitsFromBattleLocalEquipment()
    {
        TestItemDefinitionBuilder luckySword = MakeWeapon(
            "lucky_sword",
            "shortsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            1,
            MakeWeaponDice(1, 6, 0),
            null,
            Array.Empty<StringName>()
        );
        luckySword.trait_ids = new GStringNameArray { "lucky_blade_trait" };

        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEquipmentTrait(luckySword);
        BattleUnitFactory factory = runtimeScope.Runtime._unit_factory;
        BattleUnitState unit = BuildSingleAllyUnit(factory, runtimeScope.PartyState, "equipment-traits");
        _test.Eq(
            unit.GetEffectiveTraitInstanceCountTyped(),
            0,
            "unit without equipped trait item should start with empty effective trait payload."
        );

        unit.GetEquipmentView()
            .SetEquippedEntry(
                "main_hand",
                luckySword.item_id,
                SlotIds("main_hand"),
                MakeEquipmentInstance(luckySword.item_id, "battle_lucky_sword")
            );
        factory.RefreshEquipmentProjection(unit);

        _test.Eq(
            unit.GetEffectiveTraitInstanceCountTyped(),
            1,
            "refresh_equipment_projection should rebuild effective trait payload from battle-local equipment view."
        );
        BattleEffectiveTraitInstanceReadView first =
            unit.GetEffectiveTraitsReadViewTyped().Instances[0];
        _test.Eq(
            first.TraitId,
            new StringName("lucky_blade_trait"),
            "refreshed equipment trait payload should preserve fixed trait id."
        );
        _test.Eq(
            first.SourceType,
            new StringName("equipment_fixed"),
            "refreshed equipment trait payload should preserve equipment fixed source type."
        );
        _test.Eq(
            first.SourceId,
            new StringName("battle_lucky_sword"),
            "refreshed equipment trait payload should use battle-local equipment instance id."
        );
        _test.True(
            unit.HasEffectiveTrait("lucky_blade_trait"),
            "refreshed effective_trait_ids should be derived from battle-local equipment payload."
        );
        _test.Eq(
            unit.GetPerTurnChargeTyped("lucky_blade_trait", -1),
            1,
            "refresh_equipment_projection should seed newly added per-turn trait charges."
        );

        unit.GetEquipmentView().ClearSlot("main_hand");
        factory.RefreshEquipmentProjection(unit);

        _test.Eq(
            unit.GetEffectiveTraitInstanceCountTyped(),
            0,
            "refresh_equipment_projection should clear effective trait payload after trait equipment removal."
        );
        _test.True(
            !unit.HasPerTurnChargeTyped("lucky_blade_trait"),
            "refresh_equipment_projection should clear removed trait per-turn charges."
        );
    }

    private void TestBattleUnitFactoryProjectsPlayerEquipmentAbilitySources()
    {
        TestItemDefinitionBuilder flameSword = MakeWeapon(
            "flame_sword",
            "shortsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            1,
            MakeWeaponDice(1, 6, 0),
            null,
            Array.Empty<StringName>()
        );
        flameSword.trait_ids = new GStringNameArray { "trait.weapon.flame" };
        flameSword.tags = new GStringNameArray { "blade" };

        using BattleRuntimeScope runtimeScope = BuildRuntimeWithEquipmentAbilityBinding(flameSword);
        BattleUnitFactory factory = runtimeScope.Runtime._unit_factory;
        PartyMemberState memberState = runtimeScope.PartyState.GetMemberState("hero");
        memberState.equipment_state = new EquipmentState();
        BattleUnitState unit = BuildSingleAllyUnit(factory, runtimeScope.PartyState, "equipment-ability");
        BattleWeaponProjectionValues baselineWeapon =
            unit.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            unit.GetEquipmentAbilitySourcesReadViewTyped().Count,
            0,
            "unit without equipped content should start without equipment ability sources."
        );
        _test.False(
            unit.HasEffectiveTrait("trait.weapon.flame"),
            "unit without equipped content should start without the equipment trait."
        );

        unit.GetEquipmentView()
            .SetEquippedEntry(
                "main_hand",
                flameSword.item_id,
                SlotIds("main_hand"),
                MakeEquipmentInstance(flameSword.item_id, "eq_flame_sword")
            );
        factory.RefreshBattleUnit(unit);

        BattleWeaponProjectionValues equippedWeapon =
            unit.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            equippedWeapon.ItemId,
            flameSword.item_id,
            "refresh_battle_unit should project the equipped battle-local weapon."
        );
        _test.True(
            unit.HasEffectiveTrait("trait.weapon.flame"),
            "refresh_battle_unit should project the equipped fixed trait."
        );
        _test.Eq(
            unit.GetEquipmentAbilitySourcesReadViewTyped().Count,
            1,
            "refresh_battle_unit should project the matching equipment ability source."
        );
        BattleEquipmentAbilitySourceReadView source =
            unit.GetEquipmentAbilitySourcesReadViewTyped()[0];
        _test.Eq(
            source.SourceKind,
            EquipmentAbilitySourceKind.PlayerPersistentEquipment,
            "player equipment ability source should be marked persistent."
        );
        _test.Eq(
            source.SourceEquipmentInstanceId,
            new StringName("eq_flame_sword"),
            "player equipment ability source should retain equipment instance id for writeback."
        );
        _test.Eq(
            source.EquipmentDefId,
            flameSword.item_id,
            "player equipment ability source should preserve source item id."
        );
        _test.True(
            source.AbilityIds.Contains("binding.weapon.flame"),
            "player equipment ability source should list matching binding id."
        );

        unit.GetEquipmentView().ClearSlot("main_hand");
        factory.RefreshBattleUnit(unit);

        BattleWeaponProjectionValues removedWeapon =
            unit.GetWeaponProjectionReadViewTyped().Values;
        _test.Eq(
            removedWeapon.ItemId,
            new StringName(""),
            "refresh_battle_unit should clear the removed weapon item id."
        );
        _test.Eq(
            removedWeapon.ProfileTypeId,
            baselineWeapon.ProfileTypeId,
            "refresh_battle_unit should restore the baseline weapon profile after removal."
        );
        _test.False(
            unit.HasEffectiveTrait("trait.weapon.flame"),
            "refresh_battle_unit should clear the removed equipment trait."
        );
        _test.Eq(
            unit.GetEquipmentAbilitySourcesReadViewTyped().Count,
            0,
            "refresh_battle_unit should clear ability sources after equipment removal."
        );
    }

    private void TestBattleUnitFactoryProjectsLearnedActiveSkillLevel()
    {
        var learnedActiveSkillId = new StringName("factory_level_probe");
        var unlearnedActiveSkillId = new StringName("factory_unlearned_probe");
        var passiveSkillId = new StringName("factory_passive_probe");
        var nonCombatActiveSkillId = new StringName("factory_non_combat_probe");
        var skillDefinitions = new Dictionary<StringName, SkillDefinition>
        {
            [learnedActiveSkillId] = TestSkillDefinitionProjection.BuildSkill(
                learnedActiveSkillId,
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                    learnedActiveSkillId
                ),
                maxLevel: 5,
                nonCoreMaxLevel: 5
            ),
            [unlearnedActiveSkillId] = TestSkillDefinitionProjection.BuildSkill(
                unlearnedActiveSkillId,
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                    unlearnedActiveSkillId
                )
            ),
            [passiveSkillId] = TestSkillDefinitionProjection.BuildSkill(
                passiveSkillId,
                combatProfile: TestSkillDefinitionProjection.BuildCombatProfile(
                    passiveSkillId
                ),
                skillType: "passive"
            ),
            [nonCombatActiveSkillId] = TestSkillDefinitionProjection.BuildSkill(
                nonCombatActiveSkillId
            ),
        };
        PartyState partyState = BuildPartyState("hero");
        PartyMemberState memberState = partyState.GetMemberState("hero");
        memberState.progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = learnedActiveSkillId,
                is_learned = true,
                skill_level = 4,
            }
        );
        memberState.progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = unlearnedActiveSkillId,
                is_learned = false,
                skill_level = 3,
            }
        );
        memberState.progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = passiveSkillId,
                is_learned = true,
                skill_level = 2,
            }
        );
        memberState.progression.SetSkillProgress(
            new UnitSkillProgress
            {
                skill_id = nonCombatActiveSkillId,
                is_learned = true,
                skill_level = 2,
            }
        );

        var characterManagement = new CharacterManagementModule();
        characterManagement.setup(
            partyState,
            skillDefinitions,
            _contentSnapshot.Professions,
            item_defs: new Dictionary<StringName, ItemDefinition>()
        );
        var runtime = new BattleRuntimeModule();
        runtime.setup(
            characterManagement,
            skillDefinitions,
            item_defs: new Dictionary<StringName, ItemDefinition>()
        );
        using BattleRuntimeScope scope =
            new(runtime, partyState, characterManagement);

        BattleUnitState unit = BuildSingleAllyUnit(
            runtime._unit_factory,
            partyState,
            "typed skill level"
        );

        _test.True(
            unit.KnowsActiveSkill(learnedActiveSkillId),
            "BuildAllyUnits 应把已学习且可用于战斗的 active skill 投影到战斗单位。"
        );
        _test.True(
            unit.HasKnownSkillLevelTyped(learnedActiveSkillId),
            "BuildAllyUnits 应为已学习 active skill 建立 typed 等级条目。"
        );
        _test.Eq(
            unit.GetKnownSkillLevelTyped(learnedActiveSkillId, fallback: -1),
            4,
            "BuildAllyUnits 应保留角色进度中的实际技能等级。"
        );
        _test.False(
            unit.KnowsActiveSkill(unlearnedActiveSkillId),
            "BuildAllyUnits 不应把未学习技能投影为可用 active skill。"
        );
        _test.False(
            unit.HasKnownSkillLevelTyped(unlearnedActiveSkillId),
            "BuildAllyUnits 不应为未学习技能建立 typed 等级条目。"
        );
        _test.False(
            unit.KnowsActiveSkill(passiveSkillId),
            "BuildAllyUnits 不应把 passive skill 投影为 active skill。"
        );
        _test.False(
            unit.HasKnownSkillLevelTyped(passiveSkillId),
            "BuildAllyUnits 不应把 passive skill 写入 active skill 等级投影。"
        );
        _test.False(
            unit.KnowsActiveSkill(nonCombatActiveSkillId),
            "BuildAllyUnits 不应把 CanUseInCombat=false 的 active definition 投影为可用技能。"
        );
    }

    private BattleRuntimeScope BuildRuntimeWithMemberItems(params TestItemDefinitionBuilder[] itemDefs)
    {
        PartyState partyState = BuildPartyState("hero");
        var typedItemDefs = new Dictionary<StringName, ItemDefinition>();
        foreach (TestItemDefinitionBuilder itemDef in itemDefs)
        {
            if (itemDef != null)
            {
                ItemDefinition itemDefinition = itemDef.ToDefinition();
                typedItemDefs[itemDefinition.ItemId] = itemDefinition;
            }
        }

        var characterManagement = new CharacterManagementModule();
        characterManagement.setup(
            partyState,
            _contentSnapshot.Skills,
            _contentSnapshot.Professions,
            item_defs: typedItemDefs
        );

        var runtime = new BattleRuntimeModule();
        runtime.setup(
            characterManagement,
            _contentSnapshot.Skills,
            item_defs: typedItemDefs
        );
        return new BattleRuntimeScope(runtime, partyState, characterManagement);
    }

    private BattleRuntimeScope BuildRuntimeWithMemberTrait()
    {
        PartyState partyState = BuildPartyState("hero");
        PartyMemberState member = partyState.GetMemberState("hero");
        member.trait_instances.Add(
            TraitInstanceState.Create(
                "hero_trait_001",
                "halfling_luck",
                TraitSourceKind.Character,
                "hero"
            )
        );

        var traitDefs = new Dictionary<StringName, TraitDefinition>
        {
            ["halfling_luck"] = BuildTraitDefinition(
                "halfling_luck",
                "Halfling Luck",
                "Fixture trait.",
                [new StringName("character")],
                "halfling_luck",
                "on_natural_one",
                "unique_by_trait",
                "per_turn",
                "turn_start"
            ),
        };

        var characterManagement = new CharacterManagementModule();
        characterManagement.setup(
            partyState,
            _contentSnapshot.Skills,
            _contentSnapshot.Professions,
            new Dictionary<StringName, AchievementDefinition>(),
            new Dictionary<StringName, ItemDefinition>(),
            new Dictionary<StringName, QuestDefinition>(),
            traitDefs,
            null,
            new ProgressionIdentityCatalogData()
        );

        var runtime = new BattleRuntimeModule();
        runtime.setup(
            characterManagement,
            _contentSnapshot.Skills,
            item_defs: new Dictionary<StringName, ItemDefinition>()
        );
        return new BattleRuntimeScope(runtime, partyState, characterManagement);
    }

    private BattleRuntimeScope BuildRuntimeWithEquipmentTrait(TestItemDefinitionBuilder itemDef)
    {
        PartyState partyState = BuildPartyState("hero");
        var itemDefs = new Dictionary<StringName, ItemDefinition>();
        if (itemDef != null)
        {
            ItemDefinition itemDefinition = itemDef.ToDefinition();
            itemDefs[itemDefinition.ItemId] = itemDefinition;
        }
        var traitDefs = new Dictionary<StringName, TraitDefinition>
        {
            ["lucky_blade_trait"] = BuildTraitDefinition(
                "lucky_blade_trait",
                "Lucky Blade",
                "Fixture equipment trait.",
                [new StringName("equipment_fixed")],
                "halfling_luck",
                "on_natural_one",
                "unique_by_trait",
                "per_turn",
                "turn_start"
            ),
        };

        var characterManagement = new CharacterManagementModule();
        characterManagement.setup(
            partyState,
            _contentSnapshot.Skills,
            _contentSnapshot.Professions,
            new Dictionary<StringName, AchievementDefinition>(),
            itemDefs,
            new Dictionary<StringName, QuestDefinition>(),
            traitDefs,
            null,
            new ProgressionIdentityCatalogData()
        );

        var runtime = new BattleRuntimeModule();
        runtime.setup(
            characterManagement,
            _contentSnapshot.Skills,
            item_defs: itemDefs
        );
        return new BattleRuntimeScope(runtime, partyState, characterManagement);
    }

    private BattleRuntimeScope BuildRuntimeWithEquipmentAbilityBinding(TestItemDefinitionBuilder itemDef)
    {
        PartyState partyState = BuildPartyState("hero");
        var itemDefs = new Dictionary<StringName, ItemDefinition>();
        if (itemDef != null)
        {
            ItemDefinition itemDefinition = itemDef.ToDefinition();
            itemDefs[itemDefinition.ItemId] = itemDefinition;
        }
        var traitDefs = new Dictionary<StringName, TraitDefinition>
        {
            ["trait.weapon.flame"] = BuildTraitDefinition(
                "trait.weapon.flame",
                "Flame Weapon",
                "Fixture equipment ability trait.",
                [new StringName("equipment_fixed")],
                "halfling_luck",
                "on_natural_one",
                "stack_by_instance",
                "none",
                "none",
                [new StringName("weapon_feat")]
            ),
        };
        var bindings = new Dictionary<StringName, EquipmentAbilityBindingDefinition>
        {
            ["binding.weapon.flame"] = new EquipmentAbilityBindingDefinition
            {
                BindingId = "binding.weapon.flame",
                TraitId = "trait.weapon.flame",
                AllowedSourceKinds = new HashSet<StringName> { "equipment_fixed" },
                RequiredTraitCategories = new HashSet<StringName> { "weapon_feat" },
                RequiredItemTags = new HashSet<StringName> { "blade" },
                SupportedEquipmentTypeIds = new HashSet<StringName> { "weapon" },
            },
        };

        var characterManagement = new CharacterManagementModule();
        characterManagement.setup(
            partyState,
            _contentSnapshot.Skills,
            _contentSnapshot.Professions,
            new Dictionary<StringName, AchievementDefinition>(),
            itemDefs,
            new Dictionary<StringName, QuestDefinition>(),
            traitDefs,
            null,
            new ProgressionIdentityCatalogData()
        );

        var runtime = new BattleRuntimeModule();
        runtime.setup(
            characterManagement,
            _contentSnapshot.Skills,
            item_defs: itemDefs,
            trait_defs: traitDefs,
            equipment_ability_bindings: bindings
        );
        return new BattleRuntimeScope(runtime, partyState, characterManagement);
    }

    private static BattleUnitState BuildSingleAllyUnit(
        BattleUnitFactory factory,
        PartyState partyState,
        string label
    )
    {
        var units = factory.BuildAllyUnits(partyState, new GDictionary());
        if (units.Count != 1)
        {
            throw new InvalidOperationException($"{label} scenario should build exactly one ally unit.");
        }
        return units[0];
    }

    private static TraitDefinition BuildTraitDefinition(
        StringName traitId,
        string displayName,
        string description,
        IReadOnlyList<StringName> allowedSourceKinds,
        StringName effectType,
        StringName triggerType,
        StringName stackPolicy,
        StringName chargeScope,
        StringName chargeResetTiming,
        IReadOnlyList<StringName> categories = null
    ) =>
        new(
            traitId,
            displayName,
            description,
            categories ?? Array.Empty<StringName>(),
            allowedSourceKinds,
            effectType,
            triggerType,
            stackPolicy,
            chargeScope,
            chargeResetTiming,
            "",
            0,
            0,
            Array.Empty<AttributeModifierDefinition>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<StringName>(),
            Array.Empty<TraitDamageResistanceEntryDefinition>(),
            Array.Empty<TraitSaveBonusEntryDefinition>(),
            Array.Empty<TraitSaveTagBonusEntryDefinition>(),
            Array.Empty<TraitPassiveStatusEffectDefinition>(),
            Array.Empty<TraitRollValueSchemaEntryDefinition>()
        );

    private static AttributeSnapshot BuildEnemyAttributeSnapshot(
        int hpMax,
        int mpMax,
        int staminaMax,
        int auraMax,
        int actionPoints
    )
    {
        var snapshot = new AttributeSnapshot();
        snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.HpMax), hpMax);
        snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.MpMax), mpMax);
        snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.StaminaMax), staminaMax);
        snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.AuraMax), auraMax);
        snapshot.SetValue(AttributeService.ToStringName(AttributeIdKind.ActionPoints), actionPoints);
        return snapshot;
    }

    private static PartyState BuildPartyState(StringName memberId)
    {
        var partyState = new PartyState();
        var memberState = new PartyMemberState
        {
            member_id = memberId,
            display_name = memberId.ToString(),
            progression = new UnitProgress(),
            equipment_state = new EquipmentState(),
        };
        partyState.SetMemberState(memberState);
        partyState.active_member_ids.Add(memberId);
        partyState.leader_member_id = memberId;
        return partyState;
    }

    private static TestItemDefinitionBuilder MakeWeapon(
        StringName itemId,
        StringName weaponTypeId,
        StringName damageTag,
        int attackRange,
        TestWeaponDamageDiceDefinitionBuilder oneHandedDice,
        TestWeaponDamageDiceDefinitionBuilder twoHandedDice,
        IReadOnlyList<StringName> properties
    )
    {
        var itemDef = new TestItemDefinitionBuilder
        {
            item_id = itemId,
            CategoryKind = ItemCategoryKind.Equipment,
            EquipmentTypeKind = ItemEquipmentTypeKind.Weapon,
            equipment_slot_ids = new Godot.Collections.Array<string> { "main_hand" },
            is_stackable = false,
            max_stack = 1,
            tags = new GStringNameArray { "melee" },
        };
        var profile = new TestWeaponProfileDefinitionBuilder
        {
            weapon_type_id = weaponTypeId,
            training_group = "martial",
            range_type = "melee",
            family = "sword",
            damage_tag = damageTag,
            attack_range = attackRange,
            one_handed_dice = oneHandedDice,
            two_handed_dice = twoHandedDice,
        };
        foreach (StringName property in properties ?? Array.Empty<StringName>())
        {
            if (property != "")
            {
                profile.properties.Add(property);
            }
        }
        itemDef.weapon_profile = profile;
        return itemDef;
    }

    private static TestItemDefinitionBuilder MakeOffHandEquipment(StringName itemId)
    {
        return new TestItemDefinitionBuilder
        {
            item_id = itemId,
            CategoryKind = ItemCategoryKind.Equipment,
            equipment_type_id = "shield",
            equipment_slot_ids = new Godot.Collections.Array<string> { "off_hand" },
            is_stackable = false,
            max_stack = 1,
        };
    }

    private static TestWeaponDamageDiceDefinitionBuilder MakeWeaponDice(int count, int sides, int bonus)
    {
        return new TestWeaponDamageDiceDefinitionBuilder
        {
            dice_count = count,
            dice_sides = sides,
            flat_bonus = bonus,
        };
    }

    private static EquipmentInstanceState MakeEquipmentInstance(StringName itemId, StringName instanceId)
    {
        return EquipmentInstanceState.CreateInstance(itemId, instanceId);
    }

    private static GStringNameArray SlotIds(params StringName[] values)
    {
        var result = new GStringNameArray();
        foreach (StringName value in values ?? Array.Empty<StringName>())
        {
            if (value != "")
            {
                result.Add(value);
            }
        }
        return result;
    }

    private static int DictInt(GDictionary source, StringName key, int fallback)
    {
        if (source == null || !source.ContainsKey(key))
            return fallback;
        return source[key].AsInt32();
    }

    private sealed class BattleRuntimeScope : IDisposable
    {
        internal BattleRuntimeScope(
            BattleRuntimeModule runtime,
            PartyState partyState,
            CharacterManagementModule characterManagement
        )
        {
            Runtime = runtime;
            PartyState = partyState;
            CharacterManagement = characterManagement;
        }

        internal BattleRuntimeModule Runtime { get; }

        internal PartyState PartyState { get; }

        private CharacterManagementModule CharacterManagement { get; }

        public void Dispose()
        {
            Runtime?.dispose();
            CharacterManagement?.Dispose();
        }
    }
}
