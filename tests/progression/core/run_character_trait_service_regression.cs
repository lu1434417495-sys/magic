using System;
using System.Collections.Generic;
using Godot;

public partial class run_character_trait_service_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestAggregatesIdentityCharacterAndEquipmentSources();
            TestStackPoliciesCollapseOrPreserveKeys();
            TestTraitAttributeModifiersUseEffectiveSourceKeys();
            TestEquipmentOverrideIgnoresBrokenTraits();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unexpected character trait failure: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Character trait service regression"));
        }
    }

    private void TestAggregatesIdentityCharacterAndEquipmentSources()
    {
        var service = BuildService();
        EffectiveTraitSet set = service.BuildEffectiveTraits("hero");

        _test.True(
            set.TryGetByKey("identity_watch", out _),
            "unique identity trait should collapse to trait_id key."
        );
        _test.True(
            set.TryGetByKey("character_grit", out _),
            "character unique trait should collapse to trait_id key."
        );
        _test.True(
            set.TryGetByKey("fixed_guard", out _),
            "equipment fixed unique trait should collapse to trait_id key."
        );
        _test.True(
            set.TryGetByKey("eq_000001_t01", out _),
            "stack_by_instance equipment roll should keep trait instance id key."
        );
    }

    private void TestStackPoliciesCollapseOrPreserveKeys()
    {
        var service = BuildService();
        EffectiveTraitSet set = service.BuildEffectiveTraits("hero");

        var lucky = set.GetByTraitId("lucky_roll");
        var additive = set.GetByTraitId("additive_power");
        _test.Eq(lucky.Count, 1, "highest_roll should collapse to one effective instance.");
        _test.Eq(additive.Count, 1, "additive should collapse to one effective instance.");
        _test.Eq(
            lucky.Count == 1 ? lucky[0].TraitInstance.GetIntRoll("amount", -1) : -1,
            6,
            "highest_roll should keep the highest roll value."
        );
        _test.Eq(
            additive.Count == 1 ? additive[0].Stacks : -1,
            2,
            "additive should sum stacks into one effective instance."
        );
        _test.Eq(
            set.GetByTraitId("sharp_edge").Count,
            1,
            "stack_by_instance should preserve the equipment roll entry."
        );
    }

    private void TestTraitAttributeModifiersUseEffectiveSourceKeys()
    {
        var service = BuildService();
        EffectiveTraitSet set = service.BuildEffectiveTraits("hero");
        IReadOnlyList<AttributeModifierDefinition> modifiers =
            service.ResolveTraitAttributeModifiers(set);

        AttributeModifierDefinition attack = FindModifier(modifiers, "armor_class");
        _test.True(attack != null, "Trait attribute modifiers should include armor_class.");
        if (attack == null)
            return;
        _test.Eq(
            attack.Value,
            4,
            "additive trait modifier should multiply base value by effective stacks."
        );
        _test.Eq(
            attack.SourceType,
            new StringName("trait_character"),
            "character trait modifier should use trait source type."
        );
        _test.Eq(
            attack.SourceId,
            new StringName("additive_power"),
            "collapsed modifier source_id should be final effective key."
        );
    }

    private void TestEquipmentOverrideIgnoresBrokenTraits()
    {
        var gateway = new FakeGateway();
        CharacterTraitService service = BuildService(gateway);
        EffectiveTraitSet original = service.BuildEffectiveTraits("hero");
        EquipmentState preview = gateway.GetEquipmentStateForTraitAggregation("hero").DuplicateState();
        EquipmentInstanceState broken = preview.GetEntryForSlot("main_hand").GetEquipmentInstance();
        broken.current_durability = 0;
        _test.True(preview.SetEquippedEntry("main_hand", broken.item_id, new StringName[] { "main_hand" }, broken),
            "The equipment preview still holds the broken instance.");

        EffectiveTraitSet withoutBrokenTraits = service.BuildEffectiveTraits("hero", preview);
        _test.True(original.TryGetByKey("fixed_guard", out _) && original.TryGetByKey("eq_000001_t01", out _),
            "The intact sword contributes its fixed and rolled traits.");
        _test.False(withoutBrokenTraits.TryGetByKey("fixed_guard", out _)
            || withoutBrokenTraits.TryGetByKey("eq_000001_t01", out _)
            || withoutBrokenTraits.GetByTraitId("lucky_roll").Count != 0,
            "A broken weapon contributes neither fixed nor rolled traits to the preview.");
        _test.True(withoutBrokenTraits.TryGetByKey("identity_watch", out _), "The preview keeps identity traits.");
        AttributeModifierDefinition modifier = FindModifier(
            service.ResolveTraitAttributeModifiers(withoutBrokenTraits, preview), "armor_class");
        _test.Eq(modifier?.Value ?? -1, 4, "The preview keeps the two permanent character stacks.");

        EffectiveTraitSet after = service.BuildEffectiveTraits("hero");
        _test.True(after.TryGetByKey("fixed_guard", out _) && after.GetByTraitId("lucky_roll").Count == 1,
            "Evaluating a broken equipment override leaves live trait resolution intact.");
    }

    private static CharacterTraitService BuildService(FakeGateway gateway = null)
    {
        return new CharacterTraitService(
            BuildTraitDefs().Values,
            gateway ?? new FakeGateway()
        );
    }

    private static Dictionary<StringName, TraitDefinition> BuildTraitDefs() =>
        new()
        {
            ["identity_watch"] = BuildTrait("identity_watch", "identity", "unique_by_trait"),
            ["character_grit"] = BuildTrait("character_grit", "character", "unique_by_trait"),
            ["fixed_guard"] = BuildTrait("fixed_guard", "equipment_fixed", "unique_by_trait"),
            ["sharp_edge"] = BuildRollTrait("sharp_edge", "stack_by_instance", "amount"),
            ["lucky_roll"] = BuildRollTrait("lucky_roll", "highest_roll", "amount"),
            [
                "additive_power"
            ] = BuildTrait("additive_power", "character", "additive", "armor_class", 2),
        };

    private static TraitDefinition BuildTrait(
        string traitId,
        string sourceKind,
        string stackPolicy,
        string attributeId = "",
        int value = 0
    )
    {
        IReadOnlyList<TraitAttributeModifierImportModel> modifiers =
            string.IsNullOrEmpty(attributeId)
                ? System.Array.Empty<TraitAttributeModifierImportModel>()
                : new[]
                {
                    new TraitAttributeModifierImportModel(
                        attributeId,
                        "flat",
                        value,
                        0,
                        "",
                        ""
                    ),
                };
        return TraitTestData.Definition(
            traitId,
            new[] { sourceKind },
            stackPolicy: stackPolicy,
            attributeModifiers: modifiers
        );
    }

    private static TraitDefinition BuildRollTrait(
        string traitId,
        string stackPolicy,
        string compareKey
    ) => TraitTestData.Definition(
        traitId,
        new[] { "equipment_roll" },
        stackPolicy: stackPolicy,
        chargeScope: "per_turn",
        chargeResetTiming: "turn_start",
        highestRollCompareKey: compareKey,
        rollValueSchema: new[]
        {
            new TraitRollValueSchemaEntryImportModel(
                compareKey,
                "int",
                0,
                20,
                System.Array.Empty<string>()
            ),
        }
    );

    private static AttributeModifierDefinition FindModifier(
        IEnumerable<AttributeModifierDefinition> modifiers,
        StringName attributeId
    )
    {
        if (modifiers == null)
            return null;
        foreach (AttributeModifierDefinition modifier in modifiers)
        {
            if (modifier != null && modifier.AttributeId == attributeId)
                return modifier;
        }
        return null;
    }

    private sealed class FakeGateway : CharacterTraitService.ICharacterTraitGateway
    {
        public OriginDefinition GetOriginDefForTraitAggregation(StringName memberId) => null;
        private readonly PartyMemberState _member;
        private readonly EquipmentState _equipment;
        private readonly Dictionary<StringName, ItemDefinition> _items = new();
        private readonly RaceDefinition _raceDefinition;

        public FakeGateway()
        {
            _member = new PartyMemberState
            {
                member_id = "hero",
                display_name = "Hero",
            };
            _raceDefinition = new RaceDefinition(
                "human",
                "Human",
                "Test-only human race.",
                "",
                "",
                System.Array.Empty<StringName>(),
                "medium",
                6,
                8,
                System.Array.Empty<AttributeModifierDefinition>(),
                new[] { new StringName("identity_watch") },
                System.Array.Empty<RacialGrantedSkillDefinition>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<StringName>(),
                new Dictionary<StringName, StringName>(),
                System.Array.Empty<StringName>(),
                System.Array.Empty<string>()
            );
            _member.trait_instances.Add(
                TraitInstanceState.Create(
                    "hero_trait_001",
                    "character_grit",
                    TraitSourceKind.Character,
                    "hero"
                )
            );
            _member.trait_instances.Add(
                TraitInstanceState.Create(
                    "hero_trait_002",
                    "additive_power",
                    TraitSourceKind.Character,
                    "hero"
                )
            );
            _member.trait_instances.Add(
                TraitInstanceState.Create(
                    "hero_trait_003",
                    "additive_power",
                    TraitSourceKind.Character,
                    "hero"
                )
            );

            using var itemResource = new TestItemDefinitionBuilder
            {
                item_id = "iron_sword",
                CategoryKind = ItemCategoryKind.Equipment,
                equipment_slot_ids = { "main_hand" },
                trait_ids = new Godot.Collections.Array<StringName> { "fixed_guard" },
            };
            _items["iron_sword"] = itemResource.ToDefinition();

            EquipmentInstanceState equipmentInstance =
                EquipmentInstanceState.CreateInstance("iron_sword", "eq_000001");
            equipmentInstance.trait_instances.Add(
                TraitInstanceState.Create(
                    "eq_000001_t01",
                    "sharp_edge",
                    TraitSourceKind.EquipmentRoll,
                    "eq_000001",
                    rollValues: TraitTestData.RollValues(TraitTestData.IntRoll("amount", 4))
                )
            );
            equipmentInstance.trait_instances.Add(
                TraitInstanceState.Create(
                    "eq_000001_t02",
                    "lucky_roll",
                    TraitSourceKind.EquipmentRoll,
                    "eq_000001",
                    rollValues: TraitTestData.RollValues(TraitTestData.IntRoll("amount", 3))
                )
            );
            equipmentInstance.trait_instances.Add(
                TraitInstanceState.Create(
                    "eq_000001_t03",
                    "lucky_roll",
                    TraitSourceKind.EquipmentRoll,
                    "eq_000001",
                    rollValues: TraitTestData.RollValues(TraitTestData.IntRoll("amount", 6))
                )
            );

            _equipment = new EquipmentState();
            _equipment.SetEquippedEntry(
                "main_hand",
                "iron_sword",
                new[] { new StringName("main_hand") },
                equipmentInstance
            );
        }

        public RaceDefinition GetRaceDefForTraitAggregation(StringName memberId) =>
            _raceDefinition;

        public SubraceDefinition GetSubraceDefForTraitAggregation(StringName memberId) => null;

        public BloodlineDefinition GetBloodlineDefForTraitAggregation(StringName memberId) => null;

        public BloodlineStageDefinition GetBloodlineStageDefForTraitAggregation(StringName memberId) => null;

        public AscensionDefinition GetAscensionDefForTraitAggregation(StringName memberId) => null;

        public AscensionStageDefinition GetAscensionStageDefForTraitAggregation(StringName memberId) => null;

        public PartyMemberState GetMemberStateForTraitAggregation(StringName memberId) =>
            memberId == _member.member_id ? _member : null;

        public EquipmentState GetEquipmentStateForTraitAggregation(StringName memberId) =>
            memberId == _member.member_id ? _equipment : null;

        public ItemDefinition GetItemDefForTraitAggregation(StringName itemId) =>
            _items.TryGetValue(itemId, out ItemDefinition itemDefinition)
                ? itemDefinition
                : null;

        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefsForTraitAggregation() =>
            _items;
    }
}
