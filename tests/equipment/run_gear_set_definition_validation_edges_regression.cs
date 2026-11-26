using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_gear_set_definition_validation_edges_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private static readonly StringName AnchorId = "gear_anchor";
    private static readonly StringName MemberId = "gear_member";
    private static readonly StringName SetTraitId = "trait.set_edge";

    public override void _Initialize() => Run();

    private void Run()
    {
        try
        {
            TestPersistentUsageRequiresUniqueAnchorAcrossEveryPublishedCarrier();
            TestInstanceAnchoredPerBattleUsageRequiresStableOwnership();
            TestDefinitionLookupEdges();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("Gear-set definition validation edge regression"));
    }

    private void TestPersistentUsageRequiresUniqueAnchorAcrossEveryPublishedCarrier()
    {
        var cases = new List<(string Name, EquipmentAbilityBindingDefinition Binding)>
        {
            ("granted action", PersistentBinding(grantedActions: new[] { new EquipmentGrantedActionDefinition { GrantedActionId = "g", UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay } })),
            ("fatal intercept", PersistentBinding(fatalIntercepts: new[] { new EquipmentFatalInterceptDefinition { InterceptId = "f", UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldMonth } })),
            ("state reset", PersistentBinding(stateSchemas: new[] { new EquipmentAbilityStateSchemaDefinition { StateKey = "s", ResetTiming = "per_world_day" } })),
            ("persistent instance state", PersistentBinding(stateSchemas: new[] { new EquipmentAbilityStateSchemaDefinition { StateKey = "s", OwnerScope = "equipment_instance", ResetTiming = "never" } })),
            ("reaction once scope", PersistentBinding(reactions: new[] { new EquipmentAbilityReactionDefinition { OnceScope = "per_world_month" } })),
            ("reaction state action", PersistentReactionBinding(useOutcome: false)),
            ("outcome state action", PersistentReactionBinding(useOutcome: true)),
            ("low-hp recovery", DefenseProfileBinding(new EquipmentLowHpRecoveryDefenseDefinition { UsagePeriodKind = "per_world_day" })),
            ("incoming conversion", ProfileBinding(new EquipmentIncomingDamageConversionDefinition { UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldMonth })),
            ("predetermined roll", ProfileBinding(new EquipmentPredeterminedRollProfileDefinition { UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay })),
            ("rescue relocation", ProfileBinding(new EquipmentRescueRelocationDefinition { UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldDay })),
            ("retaliation", ProfileBinding(new EquipmentRetaliationDefinition { UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerWorldMonth })),
            ("temporary hit points", ProfileBinding(new EquipmentTemporaryHitPointDefinition { UsagePeriod = EquipmentAbilityUsagePeriodKind.PerWorldDay })),
            ("melee burst", ProfileBinding(new EquipmentMeleeBurstDefinition { UsagePeriod = EquipmentAbilityUsagePeriodKind.PerWorldMonth })),
            ("save modifier", ProfileBinding(new EquipmentSaveModifierDefinition { UsagePeriod = EquipmentAbilityUsagePeriodKind.PerWorldDay })),
            ("spell absorption", ProfileBinding(new EquipmentSpellAbsorptionProfileDefinition { UsagePeriod = "per_world_month" })),
        };

        foreach ((string name, EquipmentAbilityBindingDefinition binding) in cases)
        {
            IReadOnlyList<string> errors = ValidateOrdinaryAnchor(binding, fullSet: true);
            _test.True(
                errors.Any(error => error.Contains("usage_anchor_item_id", StringComparison.Ordinal)
                    && error.Contains("must be tagged", StringComparison.Ordinal)),
                $"Persistent {name} requires a world-unique usage ledger anchor. errors={string.Join(" | ", errors)}"
            );
        }

        EquipmentAbilityBindingDefinition nonPersistent = PersistentBinding(
            grantedActions: new[]
            {
                new EquipmentGrantedActionDefinition
                {
                    GrantedActionId = "battle",
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                    UsageOwnerKind = EquipmentAbilityUsageOwnerKind.GearSetBattle,
                },
            }
        );
        IReadOnlyList<string> nonPersistentErrors = ValidateOrdinaryAnchor(nonPersistent, fullSet: true);
        _test.False(
            nonPersistentErrors.Any(error => error.Contains("must be tagged", StringComparison.Ordinal)),
            $"Gear-set-owned per-battle usage does not require a world-unique anchor. errors={string.Join(" | ", nonPersistentErrors)}"
        );
    }

    private void TestInstanceAnchoredPerBattleUsageRequiresStableOwnership()
    {
        EquipmentAbilityBindingDefinition instanceAction = PersistentBinding(
            grantedActions: new[]
            {
                new EquipmentGrantedActionDefinition
                {
                    GrantedActionId = "instance_action",
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                    UsageOwnerKind = EquipmentAbilityUsageOwnerKind.EquipmentInstance,
                },
            }
        );
        IReadOnlyList<string> actionErrors = ValidateOrdinaryAnchor(instanceAction, fullSet: false);
        AssertContains(actionErrors, "instance-anchored per_battle ability before the full-set threshold", "Partial thresholds must bind instance-ledger actions to a mandatory anchor.");
        AssertContains(actionErrors, "instance-anchored per_battle ability on non-unique anchor", "Replaceable anchors cannot reset a per-battle instance ledger.");

        EquipmentAbilityBindingDefinition intercept = PersistentBinding(
            fatalIntercepts: new[]
            {
                new EquipmentFatalInterceptDefinition
                {
                    InterceptId = "instance_intercept",
                    UsagePeriodKind = EquipmentAbilityUsagePeriodKind.PerBattle,
                },
            }
        );
        IReadOnlyList<string> interceptErrors = ValidateOrdinaryAnchor(intercept, fullSet: false);
        AssertContains(interceptErrors, "instance-anchored per_battle ability", "Fatal intercepts share the stable per-battle ownership rule.");
    }

    private void TestDefinitionLookupEdges()
    {
        GearSetDefinition set = new(
            "lookup_set",
            "Lookup",
            "fixture",
            new StringName[] { AnchorId, MemberId },
            AnchorId,
            4,
            new GearSetThresholdDefinition[]
            {
                null,
                new("two", 2, "Two", "", Array.Empty<StringName>(), Array.Empty<AttributeModifierDefinition>(), new StringName[] { "trait.two" }),
            },
            new GearSetMemberAcquisitionGateDefinition[]
            {
                null,
                new(MemberId, 8),
            }
        );
        _test.Eq(set.GetMinimumMainCharacterHighestProfessionRankForMember(MemberId), 8, "Member gate overrides the set rank.");
        _test.Eq(set.GetMinimumMainCharacterHighestProfessionRankForMember(AnchorId), 4, "Ungated member uses the set rank.");
        _test.True(set.GetThresholdById("two") != null, "Threshold lookup skips null entries and finds the id.");
        _test.True(set.GetThresholdById("missing") == null, "Unknown threshold id returns null.");
        _test.True(set.GetThresholdByTraitId("trait.two") != null, "Trait lookup finds a granted threshold trait.");
        _test.True(set.GetThresholdByTraitId("missing") == null, "Trait lookup skips null thresholds and returns null when absent.");
    }

    private IReadOnlyList<string> ValidateOrdinaryAnchor(
        EquipmentAbilityBindingDefinition binding,
        bool fullSet
    )
    {
        GearSetDefinition set = new(
            "persistent_set",
            "Persistent",
            "fixture",
            new StringName[] { AnchorId, MemberId },
            AnchorId,
            0,
            new[]
            {
                new GearSetThresholdDefinition(
                    "threshold",
                    fullSet ? 2 : 1,
                    "Threshold",
                    "fixture",
                    Array.Empty<StringName>(),
                    Array.Empty<AttributeModifierDefinition>(),
                    new StringName[] { SetTraitId }
                ),
            }
        );
        return GearSetContentRegistry.ValidateDefinitionsTyped(
            new Dictionary<StringName, GearSetDefinition> { [set.GearSetId] = set },
            new Dictionary<StringName, ItemDefinition>
            {
                [AnchorId] = BuildItem(AnchorId, ItemCategoryKind.Equipment, false),
                [MemberId] = BuildItem(MemberId, ItemCategoryKind.Equipment, false),
            },
            new Dictionary<StringName, TraitDefinition>
            {
                [SetTraitId] = BuildTrait(SetTraitId, Array.Empty<AttributeModifierDefinition>(), new StringName[] { "gear_set_threshold" }),
            },
            new Dictionary<StringName, EquipmentAbilityBindingDefinition>
            {
                [binding.BindingId] = binding,
                ["binding.target"] = new EquipmentAbilityBindingDefinition
                {
                    BindingId = "binding.target",
                    TraitId = "trait.target",
                    StateSchemas = new[]
                    {
                        new EquipmentAbilityStateSchemaDefinition
                        {
                            StateKey = "persistent_state",
                            OwnerScope = "equipment_instance",
                            ResetTiming = "never",
                        },
                    },
                },
            }
        );
    }

    private static EquipmentAbilityBindingDefinition PersistentBinding(
        IReadOnlyList<EquipmentGrantedActionDefinition> grantedActions = null,
        IReadOnlyList<EquipmentFatalInterceptDefinition> fatalIntercepts = null,
        IReadOnlyList<EquipmentAbilityStateSchemaDefinition> stateSchemas = null,
        IReadOnlyList<EquipmentAbilityReactionDefinition> reactions = null
    ) => new()
    {
        BindingId = "binding.persistent",
        TraitId = SetTraitId,
        AllowedSourceKinds = EquipmentAbilityReadOnlySet<StringName>.From(
            new StringName[] { "gear_set_threshold" }
        ),
        GrantedActions = grantedActions ?? Array.Empty<EquipmentGrantedActionDefinition>(),
        FatalIntercepts = fatalIntercepts ?? Array.Empty<EquipmentFatalInterceptDefinition>(),
        StateSchemas = stateSchemas ?? Array.Empty<EquipmentAbilityStateSchemaDefinition>(),
        Reactions = reactions ?? Array.Empty<EquipmentAbilityReactionDefinition>(),
    };

    private static EquipmentAbilityBindingDefinition PersistentReactionBinding(bool useOutcome)
    {
        var action = new EquipmentAbilityActionDefinition
        {
            PayloadDefinition = new ModifyAbilityStateActionPayloadDefinition
            {
                BindingId = "binding.target",
                StateKey = "persistent_state",
            },
        };
        var reaction = new EquipmentAbilityReactionDefinition
        {
            Actions = useOutcome ? Array.Empty<EquipmentAbilityActionDefinition>() : new[] { action },
            OutcomeTable = useOutcome
                ? new EquipmentOutcomeTableDefinition
                {
                    Entries = new EquipmentOutcomeEntryDefinition[]
                    {
                        null,
                        new() { Actions = new[] { action } },
                    },
                }
                : null,
        };
        return PersistentBinding(reactions: new[] { reaction });
    }

    private static EquipmentAbilityBindingDefinition ProfileBinding<T>(T profile)
        where T : class => new()
    {
        BindingId = $"binding.{typeof(T).Name}",
        TraitId = SetTraitId,
        AllowedSourceKinds = EquipmentAbilityReadOnlySet<StringName>.From(
            new StringName[] { "gear_set_threshold" }
        ),
        Profiles = EquipmentAbilityBindingProfileSet.Of(profile),
    };

    private static EquipmentAbilityBindingDefinition DefenseProfileBinding(
        EquipmentDefenseProfileDefinition profile
    ) => new()
    {
        BindingId = "binding.defense_profile",
        TraitId = SetTraitId,
        AllowedSourceKinds = EquipmentAbilityReadOnlySet<StringName>.From(
            new StringName[] { "gear_set_threshold" }
        ),
        Profiles = EquipmentAbilityBindingProfileSet.Of<EquipmentDefenseProfileDefinition>(
            new[] { profile }
        ),
    };

    private static ItemDefinition BuildItem(
        StringName itemId,
        ItemCategoryKind category,
        bool stackable,
        params StringName[] traitIds
    ) => new(
        itemId: itemId,
        displayName: itemId.ToString(),
        description: "gear-set validation fixture",
        iconAssetId: "",
        isStackable: stackable,
        basePrice: 0,
        buyPrice: 0,
        sellPrice: 0,
        sellable: true,
        maxStack: stackable ? 10 : 1,
        itemCategory: category == ItemCategoryKind.Equipment ? "equipment" : "misc",
        tags: Array.Empty<StringName>(),
        craftingGroups: Array.Empty<StringName>(),
        questGroups: Array.Empty<StringName>(),
        traitIds: traitIds,
        traitRollGroups: Array.Empty<TraitRollGroupDefinition>(),
        equipmentSlotIds: category == ItemCategoryKind.Equipment ? new[] { "head" } : Array.Empty<string>(),
        attributeModifiers: Array.Empty<AttributeModifierDefinition>(),
        grantedSkillId: "",
        occupiedSlotIds: Array.Empty<string>(),
        equipRequirement: null,
        equipmentTypeId: category == ItemCategoryKind.Equipment ? "armor" : "",
        weaponProfile: null,
        maxDexBonus: 0
    );

    private static TraitDefinition BuildTrait(
        StringName traitId,
        IReadOnlyList<AttributeModifierDefinition> modifiers,
        IReadOnlyList<StringName> allowedSources
    ) => new(
        traitId,
        traitId.ToString(),
        "fixture",
        Array.Empty<StringName>(),
        allowedSources,
        "attribute_modifier",
        "passive",
        "unique_by_trait",
        "none",
        "none",
        "",
        0,
        0,
        modifiers,
        Array.Empty<StringName>(),
        Array.Empty<StringName>(),
        Array.Empty<StringName>(),
        Array.Empty<TraitDamageResistanceEntryDefinition>(),
        Array.Empty<TraitSaveBonusEntryDefinition>(),
        Array.Empty<TraitSaveTagBonusEntryDefinition>(),
        Array.Empty<TraitPassiveStatusEffectDefinition>(),
        Array.Empty<TraitRollValueSchemaEntryDefinition>()
    );

    private void AssertContains(IReadOnlyList<string> errors, string fragment, string message)
    {
        _test.True(
            errors.Any(error => error.Contains(fragment, StringComparison.Ordinal)),
            $"{message} expected_fragment={fragment} errors={string.Join(" | ", errors)}"
        );
    }
}
