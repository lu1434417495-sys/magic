using System.Collections.Generic;
using Godot;
using GStringNameArray = Godot.Collections.Array<Godot.StringName>;

[GlobalClass]
public partial class run_character_management_weapon_projection_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        TestWeaponPhysicalDamageTagUsesTypedEquipmentState();
        TestWeaponPhysicalDamageTagRejectsBadMainHandStates();
        TestWeaponProjectionForEquipmentViewUsesTypedDto();

        RequestTestExit(_test.Finish("Character management weapon projection regression"));
    }

    private void TestWeaponPhysicalDamageTagUsesTypedEquipmentState()
    {
        PartyState party = BuildPartyWithMember("hero");
        TestItemDefinitionBuilder spear = MakeWeapon(
            "test_spear",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Pierce)
        );
        CharacterManagementModule manager = BuildManager(party, spear);

        _test.Eq(
            manager.GetMemberWeaponPhysicalDamageTag("missing"),
            new StringName(""),
            "missing member should not report an unarmed damage tag."
        );
        _test.Eq(
            manager.GetMemberWeaponPhysicalDamageTag("hero"),
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Blunt),
            "empty main hand should use the unarmed physical damage tag."
        );

        EquipMainHand(party.GetMemberState("hero"), spear.item_id);

        _test.Eq(
            manager.GetMemberWeaponPhysicalDamageTag("hero"),
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Pierce),
            "equipped weapon should expose its typed physical damage tag."
        );
    }

    private void TestWeaponPhysicalDamageTagRejectsBadMainHandStates()
    {
        PartyState party = BuildPartyWithMember("hero");
        TestItemDefinitionBuilder ore = new()
        {
            item_id = "iron_ore",
            display_name = "Iron Ore",
            CategoryKind = ItemCategoryKind.Misc,
        };
        TestItemDefinitionBuilder invalidWeapon = MakeWeapon("invalid_blade", "elemental_fire");
        CharacterManagementModule manager = BuildManager(party, ore, invalidWeapon);

        EquipMainHand(party.GetMemberState("hero"), "missing_sword");
        _test.Eq(
            manager.GetMemberWeaponPhysicalDamageTag("hero"),
            new StringName(""),
            "main-hand item without an item definition should not default to unarmed."
        );

        EquipMainHand(party.GetMemberState("hero"), ore.item_id);
        _test.Eq(
            manager.GetMemberWeaponPhysicalDamageTag("hero"),
            new StringName(""),
            "main-hand non-weapon item should not expose a damage tag."
        );

        EquipMainHand(party.GetMemberState("hero"), invalidWeapon.item_id);
        _test.Eq(
            manager.GetMemberWeaponPhysicalDamageTag("hero"),
            new StringName(""),
            "weapon with invalid physical damage tag should fail closed."
        );
    }

    private void TestWeaponProjectionForEquipmentViewUsesTypedDto()
    {
        PartyState party = BuildPartyWithMember("hero");
        TestItemDefinitionBuilder longsword = MakeWeapon(
            "training_longsword",
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash)
        );
        TestWeaponProfileDefinitionBuilder weaponProfile = longsword.weapon_profile as TestWeaponProfileDefinitionBuilder;
        weaponProfile.attack_range = 2;
        weaponProfile.family = "sword";
        weaponProfile.weapon_type_id = "longsword";
        weaponProfile.damage_nature = DamageNatureKind.Nonmagical;
        weaponProfile.one_handed_dice = new TestWeaponDamageDiceDefinitionBuilder
        {
            dice_count = 1,
            dice_sides = 8,
            flat_bonus = 2,
        };
        CharacterManagementModule manager = BuildManager(party, longsword);

        WeaponProjection unarmed = manager.GetMemberWeaponProjectionForEquipmentViewTyped(
            "hero",
            party.GetMemberState("hero").equipment_state
        );
        _test.Eq(
            unarmed.weapon_profile_kind,
            BattleUnitState.ToStringName(BattleWeaponProfileKind.Unarmed),
            "empty main hand should project typed unarmed weapon state."
        );
        _test.Eq(
            unarmed.weapon_physical_damage_tag,
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Blunt),
            "typed unarmed projection should keep the blunt damage tag."
        );
        _test.Eq(
            unarmed.weapon_damage_nature,
            DamageNatureKind.Nonmagical,
            "ordinary unarmed projection should explicitly declare nonmagical damage."
        );

        EquipMainHand(party.GetMemberState("hero"), longsword.item_id);
        WeaponProjection equipped = manager.GetMemberWeaponProjectionForEquipmentViewTyped(
            "hero",
            party.GetMemberState("hero").equipment_state
        );
        _test.Eq(
            equipped.weapon_profile_kind,
            BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
            "equipped main hand should project an equipped weapon DTO."
        );
        _test.Eq(
            equipped.weapon_item_id,
            longsword.item_id,
            "typed weapon projection should preserve the equipped item id."
        );
        _test.Eq(
            equipped.weapon_family,
            new StringName("sword"),
            "typed weapon projection should preserve the weapon family."
        );
        _test.Eq(
            equipped.weapon_attack_range,
            2,
            "typed weapon projection should preserve attack range."
        );
        _test.Eq(
            equipped.weapon_one_handed_dice.dice_sides,
            8,
            "typed weapon projection should preserve one-handed dice."
        );
        _test.Eq(
            equipped.weapon_physical_damage_tag,
            TestItemDefinitionBuilder.ToStringName(WeaponPhysicalDamageTagKind.Slash),
            "typed weapon projection should preserve physical damage tag."
        );
        _test.Eq(
            equipped.weapon_damage_nature,
            DamageNatureKind.Nonmagical,
            "typed weapon projection should preserve explicit damage nature."
        );
    }

    private static CharacterManagementModule BuildManager(
        PartyState party,
        params TestItemDefinitionBuilder[] itemDefs
    )
    {
        Dictionary<StringName, ItemDefinition> indexedItemDefs = new();
        foreach (TestItemDefinitionBuilder itemDef in itemDefs)
        {
            if (itemDef != null)
                indexedItemDefs[itemDef.item_id] = itemDef.ToDefinition();
        }

        CharacterManagementModule manager = new();
        manager.setup(
            party,
            new Dictionary<StringName, SkillDefinition>(),
            new Dictionary<StringName, ProfessionDefinition>(),
            new Dictionary<StringName, AchievementDefinition>(),
            indexedItemDefs
        );
        return manager;
    }

    private static PartyState BuildPartyWithMember(string memberId)
    {
        PartyState party = new();
        PartyMemberState member = new()
        {
            member_id = memberId,
            display_name = memberId,
        };
        party.SetMemberState(member);
        party.active_member_ids.Add(member.member_id);
        return party;
    }

    private static TestItemDefinitionBuilder MakeWeapon(StringName itemId, StringName damageTag) =>
        new()
        {
            item_id = itemId,
            display_name = itemId.ToString(),
            CategoryKind = ItemCategoryKind.Equipment,
            is_stackable = false,
            equipment_slot_ids = new Godot.Collections.Array<string> { "main_hand" },
            EquipmentTypeKind = ItemEquipmentTypeKind.Weapon,
            weapon_profile = new TestWeaponProfileDefinitionBuilder
            {
                weapon_type_id = "test_weapon_type",
                family = "test_family",
                range_type = "melee",
                damage_tag = damageTag,
                attack_range = 1,
                one_handed_dice = new TestWeaponDamageDiceDefinitionBuilder(),
            },
        };

    private void EquipMainHand(PartyMemberState member, StringName itemId)
    {
        _test.True(member != null, "test setup should find party member.");
        if (member == null)
            return;

        _test.True(
            member.equipment_state.SetEquippedEntry(
                "main_hand",
                itemId,
                new GStringNameArray { "main_hand" },
                EquipmentInstanceState.CreateInstance(itemId, $"eq_{itemId}")
            ),
            $"test setup should equip {itemId}."
        );
    }


}
