using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_dawn_paladin_content_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        GameSession session = null;
        try
        {
            session = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            var items = session.GetContentCatalogTyped().GetItemDefsTyped();
            var traits = session.GetTraitDefsTyped();
            var sets = session.GetContentCatalogTyped().GetGearSetDefinitionsTyped();
            StringName setId = "dawn_paladin_set";
            GearSetDefinition set = sets.GetValueOrDefault(setId);
            _test.True(set != null, "Dawn gear set must load through the published process snapshot.");
            if (set == null)
                return;

            StringName[] expectedIds =
            {
                "armor_dawn_paladin_helm", "armor_dawn_paladin_body", "armor_dawn_paladin_hands",
                "armor_dawn_paladin_feet", "acc_dawn_paladin_cloak_1", "acc_dawn_paladin_necklace_1",
                "acc_dawn_paladin_ring_1_1", "acc_dawn_paladin_ring_2_1", "acc_dawn_paladin_trinket_1",
                "acc_dawn_paladin_badge_1",
            };
            _test.Eq(set.MemberItemIds.Count, 10, "Dawn set must declare ten unique members.");
            _test.Eq(set.MemberItemIds.Sum(id => items.TryGetValue(id, out ItemDefinition item) ? item.BasePrice : 0), 132000,
                "Dawn member prices must preserve the v6 132,000 total.");
            _test.True(expectedIds.All(set.MemberItemIds.Contains), "Gear set members must match all ten frozen v6 IDs.");
            ItemDefinition[] members = expectedIds.Select(id => items.TryGetValue(id, out ItemDefinition item) ? item : null)
                .Where(item => item != null).ToArray();
            _test.Eq(SumModifier(members, "armor_ac_bonus"), 10, "Armor contribution must total +10.");
            _test.Eq(SumModifier(members, "deflection_bonus"), 1, "Deflection contribution must total +1.");
            _test.Eq(SumModifier(members, "hp_max"), 50, "Maximum HP contribution must total +50.");
            _test.Eq(SumModifier(members, "attack_bonus"), 2, "Static attack contribution must total +2.");
            _test.Eq(SumModifier(members, "mp_max"), 350, "Fixed MP contribution must total +350.");
            _test.Eq(SumModifier(members, "willpower"), 2, "Static Will contribution must total +2.");
            _test.Eq(SumModifier(members, "move_point_capacity_bonus"), 1, "Movement-point capacity contribution must total +1.");

            string[] expectedSlots = { "head", "body", "hands", "feet", "cloak", "necklace", "ring_1", "ring_2", "special_trinket", "badge" };
            for (int index = 0; index < expectedIds.Length; index++)
            {
                _test.True(items.TryGetValue(expectedIds[index], out ItemDefinition item), $"Snapshot item exists: {expectedIds[index]}.");
                if (!items.TryGetValue(expectedIds[index], out item))
                    continue;
                _test.True(item.Tags.Contains(new StringName("world_unique_equipment")), $"{expectedIds[index]} is world unique.");
                _test.True(item.Tags.Contains(new StringName("dawn_paladin_set")), $"{expectedIds[index]} carries its set tag.");
                _test.True(item.EquipmentSlotIds.Contains(expectedSlots[index]), $"{expectedIds[index]} uses its frozen slot.");
                _test.Eq(item.TraitRollGroups.Count, 0, $"{expectedIds[index]} has no random trait rolls.");
            }

            AssertModifier(items["acc_dawn_paladin_necklace_1"], "mp_max", "flat", 150);
            AssertModifier(items["acc_dawn_paladin_ring_1_1"], "mp_max", "flat", 100);
            AssertModifier(items["acc_dawn_paladin_ring_2_1"], "mp_max", "flat", 100);
            int[] thresholdCounts = set.Thresholds.Select(entry => entry.RequiredPieceCount).ToArray();
            _test.True(thresholdCounts.SequenceEqual(new[] { 2, 5, 8, 10 }), "Dawn thresholds must be 2/5/8/10.");
            GearSetThresholdDefinition twoPiece = set.Thresholds[0];
            _test.True(twoPiece.AttributeModifiers.Any(modifier => modifier.AttributeId == "mp_max"
                && modifier.Mode == "percent" && modifier.Value == 10), "Two-piece threshold must grant only 10% MP.");
            _test.True(traits["equipment.dawn_paladin.badge"].SaveImmunityTags.Contains(new StringName("frightened")),
                "Badge trait must project wearer fear immunity through the typed save-immunity field.");
            _test.True(traits["equipment.dawn_paladin.body"].DamageResistanceEntries.Any(entry => entry.DamageTag == "radiant" && entry.MitigationTier == "half"),
                "Chest trait must carry the formal radiant half-resistance entry.");
            _test.True(traits["equipment.dawn_paladin.cloak"].DamageResistanceEntries.Any(entry => entry.DamageTag == "radiant" && entry.MitigationTier == "half")
                && traits["equipment.dawn_paladin.cloak"].DamageResistanceEntries.Any(entry => entry.DamageTag == "negative_energy" && entry.MitigationTier == "half"),
                "Cloak trait must carry separate radiant and negative-energy half-resistance entries.");

            TestMpCombinations(items, set);
        }
        catch (Exception exception)
        {
            _test.Fail(exception.ToString());
        }
        finally
        {
            if (session != null)
                CleanupSession(session);
            RequestTestExit(_test.Finish("Dawn Paladin production content regression"));
        }
    }

    private void TestMpCombinations(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set
    )
    {
        AssertMp(items, set, new[] { "acc_dawn_paladin_necklace_1" }, 250, "single necklace");
        AssertMp(items, set, new[] { "acc_dawn_paladin_necklace_1", "armor_dawn_paladin_helm" }, 275, "two-piece threshold");
        AssertMp(items, set, new[] { "acc_dawn_paladin_necklace_1", "acc_dawn_paladin_ring_1_1", "acc_dawn_paladin_ring_2_1" }, 495, "all three flat MP pieces");
        AssertMp(items, set, set.MemberItemIds.Select(id => id.ToString()).ToArray(), 495, "full ten-piece set");
        AssertMp(items, set, new[] { "acc_dawn_paladin_necklace_1" }, 250, "removing below two pieces disables percentage");
        foreach (int pieceCount in new[] { 1, 2, 4, 5, 7, 8, 9, 10 })
            AssertThresholdActivation(items, set, pieceCount);
    }

    private void AssertThresholdActivation(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set,
        int pieceCount
    )
    {
        EquipmentState equipment = new();
        for (int index = 0; index < pieceCount; index++)
        {
            StringName id = set.MemberItemIds[index];
            ItemDefinition item = items[id];
            StringName slot = item.EquipmentSlotIds[0];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(id, $"dawn_threshold_{pieceCount}_{index}");
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = 200;
            _test.True(equipment.SetEquippedEntry(slot, id, item.GetEquipmentSlotIdsTyped(), instance), $"Equip threshold fixture member {id}.");
        }
        GearSetEvaluationSnapshot snapshot = GearSetEvaluationService.Evaluate(equipment, items,
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set });
        bool[] active = snapshot.ActiveSets[0].Thresholds.Select(entry => entry.IsActive).ToArray();
        bool[] expected = { pieceCount >= 2, pieceCount >= 5, pieceCount >= 8, pieceCount >= 10 };
        _test.True(active.SequenceEqual(expected), $"Actual gear-set thresholds activate correctly at {pieceCount} pieces.");
    }

    private static int SumModifier(IEnumerable<ItemDefinition> items, StringName attributeId) =>
        items.SelectMany(item => item.AttributeModifiers)
            .Where(modifier => modifier.AttributeId == attributeId && modifier.Mode == "flat")
            .Sum(modifier => modifier.Value);

    private void AssertMp(
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        GearSetDefinition set,
        string[] itemIds,
        int expected,
        string label
    )
    {
        EquipmentState equipment = new();
        var direct = new List<AttributeModifierDefinition>();
        int ordinal = 0;
        foreach (string rawId in itemIds)
        {
            StringName id = rawId;
            ItemDefinition item = items[id];
            StringName slot = item.EquipmentSlotIds[0];
            EquipmentInstanceState instance = EquipmentInstanceState.CreateInstance(id, $"dawn_mp_{ordinal++}");
            instance.rarity = (int)EquipmentInstanceState.RarityTier.LEGENDARY;
            instance.current_durability = EquipmentDurabilityRules.GetDefaultCurrentDurability(instance.rarity);
            _test.Eq(instance.current_durability, 200, $"Legendary item durability is 200: {id}.");
            _test.True(equipment.SetEquippedEntry(slot, id, item.GetEquipmentSlotIdsTyped(), instance), $"Equip {id} in {slot}.");
            direct.AddRange(item.AttributeModifiers);
        }
        GearSetEvaluationSnapshot setSnapshot = GearSetEvaluationService.Evaluate(equipment, items,
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set });
        direct.AddRange(setSnapshot.AttributeModifiers);
        UnitProgress progress = new() { unit_id = "dawn_mp_test" };
        progress.unit_base_attributes.SetAttributeValue(AttributeService.MP_MAX, 100);
        AttributeService attributes = new();
        attributes.SetupContext(new AttributeSourceContext { unit_progress = progress, equipment_state = direct });
        _test.Eq(attributes.GetTotalValue(AttributeService.MP_MAX), expected, $"Actual AttributeService MP result: {label}.");
        _test.Eq(setSnapshot.ActiveSets.Count > 0 ? setSnapshot.ActiveSets[0].EquippedPieceCount : 0,
            itemIds.Length, $"Actual gear-set evaluator piece count: {label}.");
    }

    private void AssertModifier(ItemDefinition item, StringName id, StringName mode, int value)
    {
        AttributeModifierDefinition modifier = item.AttributeModifiers.FirstOrDefault(entry => entry.AttributeId == id);
        _test.True(modifier != null && modifier.Mode == mode && modifier.Value == value,
            $"{item.ItemId} should carry {id} {mode} {value} in the imported definition.");
    }

    private void CleanupSession(GameSession session)
    {
        session.UnloadActiveWorld();
        session.Dispose();
    }
}
