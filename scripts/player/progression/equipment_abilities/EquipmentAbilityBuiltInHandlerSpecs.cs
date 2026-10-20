using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

/// <summary>
/// Built-in handler metadata. The trigger-timing table and the condition/action spec tables
/// are generated from tools/equipment_ability_contract_codegen/equipment_ability_contract.json
/// and route through <see cref="Condition"/> and <see cref="Action"/> below.
/// </summary>
internal static partial class EquipmentAbilityBuiltInHandlerSpecs
{
    private static EquipmentAbilityHandlerSpec Condition(
        StringName handlerId,
        System.Type payloadDefinitionType
    )
    {
        if (
            !EquipmentAbilityPayloadKindCatalog.TryGetCondition(
                handlerId.ToString(),
                out EquipmentAbilityPayloadKindSpec payloadSpec
            )
        )
        {
            throw new InvalidOperationException($"Condition handler {handlerId} is not aligned with the canonical payload kind catalog.");
        }
        return new EquipmentAbilityHandlerSpec
        {
            HandlerId = handlerId,
            HandlerKind = EquipmentAbilityHandlerKind.Condition,
            Origin = EquipmentAbilityHandlerOriginKind.Builtin,
            PayloadJsonDtoType = payloadSpec.JsonDtoType,
            PayloadImportModelType = payloadSpec.ImportModelType,
            PayloadDefinitionType = payloadDefinitionType,
            MutationPolicy = EquipmentAbilityMutationPolicyKind.None,
            ConsumerSupport = ConsumerSupport(includePreview: true),
            StateAccess = EquipmentAbilityStateAccessSpec.Empty,
        };
    }

    private static EquipmentAbilityHandlerSpec Action(
        StringName handlerId,
        System.Type payloadDefinitionType,
        EquipmentAbilityStateAccessSpec stateAccess = null,
        IReadOnlyList<EquipmentAbilityConsumerSupportSpec> consumerSupport = null
    )
    {
        if (
            !EquipmentAbilityPayloadKindCatalog.TryGetAction(
                handlerId.ToString(),
                out EquipmentAbilityPayloadKindSpec payloadSpec
            )
        )
        {
            throw new InvalidOperationException($"Action handler {handlerId} is not aligned with the canonical payload kind catalog.");
        }
        return new EquipmentAbilityHandlerSpec
        {
            HandlerId = handlerId,
            HandlerKind = EquipmentAbilityHandlerKind.Action,
            Origin = EquipmentAbilityHandlerOriginKind.Builtin,
            PayloadJsonDtoType = payloadSpec.JsonDtoType,
            PayloadImportModelType = payloadSpec.ImportModelType,
            PayloadDefinitionType = payloadDefinitionType,
            MutationPolicy = EquipmentAbilityMutationPolicyKind.Mutating,
            ConsumerSupport = consumerSupport ?? ConsumerSupport(includePreview: false),
            StateAccess = stateAccess ?? EquipmentAbilityStateAccessSpec.Empty,
        };
    }

    private static EquipmentAbilityStateAccessSpec WritesDeclaredBindingState()
    {
        return new EquipmentAbilityStateAccessSpec
        {
            Writes = new[]
            {
                new EquipmentAbilityStateContract
                {
                    OwnerKind = EquipmentAbilityStateOwnerKind.BindingState,
                    ValueKind = EquipmentAbilityStateValueKind.Int,
                    LifetimeKind = EquipmentAbilityStateLifetimeKind.Battle,
                    StateKeyPayloadMemberName = "state_key",
                    StateKeyMustBeDeclaredInBinding = true,
                    SourceLifecycleCleanupRequired = true,
                },
            },
        };
    }

    private static EquipmentAbilityStateAccessSpec WritesDeclaredTargetMark()
    {
        return new EquipmentAbilityStateAccessSpec
        {
            Writes = new[]
            {
                new EquipmentAbilityStateContract
                {
                    OwnerKind = EquipmentAbilityStateOwnerKind.TargetMark,
                    ValueKind = EquipmentAbilityStateValueKind.Int,
                    LifetimeKind = EquipmentAbilityStateLifetimeKind.Battle,
                    StateKeyPayloadMemberName = "state_key",
                    StateKeyMustBeDeclaredInBinding = true,
                    SourceLifecycleCleanupRequired = true,
                },
            },
        };
    }

    private static IReadOnlyList<EquipmentAbilityConsumerSupportSpec> ConsumerSupport(
        bool includePreview
    )
    {
        var support = new List<EquipmentAbilityConsumerSupportSpec>
        {
            Support(
                EquipmentAbilityConsumerKind.Execution,
                EquipmentAbilityConsumerSupportKind.Exact
            ),
            Support(
                EquipmentAbilityConsumerKind.Trace,
                EquipmentAbilityConsumerSupportKind.TraceOnly
            ),
        };
        if (includePreview)
        {
            support.Add(
                Support(
                    EquipmentAbilityConsumerKind.Preview,
                    EquipmentAbilityConsumerSupportKind.Approximate,
                    EquipmentAbilityPreviewRollPolicyKind.ExpectedValue
                )
            );
            support.Add(
                Support(
                    EquipmentAbilityConsumerKind.AiScoring,
                    EquipmentAbilityConsumerSupportKind.Approximate,
                    EquipmentAbilityPreviewRollPolicyKind.ExpectedValue
                )
            );
            support.Add(
                Support(
                    EquipmentAbilityConsumerKind.Snapshot,
                    EquipmentAbilityConsumerSupportKind.TraceOnly
                )
            );
        }
        return new ReadOnlyCollection<EquipmentAbilityConsumerSupportSpec>(support);
    }

    private static EquipmentAbilityConsumerSupportSpec Support(
        EquipmentAbilityConsumerKind consumer,
        EquipmentAbilityConsumerSupportKind supportKind,
        EquipmentAbilityPreviewRollPolicyKind rollPolicy = EquipmentAbilityPreviewRollPolicyKind.None
    )
    {
        return new EquipmentAbilityConsumerSupportSpec
        {
            Consumer = consumer,
            SupportKind = supportKind,
            RollPolicy = rollPolicy,
            UnsupportedPolicy = supportKind == EquipmentAbilityConsumerSupportKind.UnsupportedBlocking
                ? EquipmentAbilityUnsupportedConsumerPolicyKind.RejectContent
                : EquipmentAbilityUnsupportedConsumerPolicyKind.Ignore,
        };
    }

    private static IReadOnlyDictionary<StringName, EquipmentAbilityHandlerSpec> ReadOnly(
        Dictionary<StringName, EquipmentAbilityHandlerSpec> source
    )
    {
        return new ReadOnlyDictionary<StringName, EquipmentAbilityHandlerSpec>(source);
    }

    private static IReadOnlyDictionary<EquipmentAbilityTriggerKind, EquipmentAbilityTriggerTimingSpec> ReadOnly(
        Dictionary<EquipmentAbilityTriggerKind, EquipmentAbilityTriggerTimingSpec> source
    )
    {
        return new ReadOnlyDictionary<
            EquipmentAbilityTriggerKind,
            EquipmentAbilityTriggerTimingSpec
        >(source);
    }
}
