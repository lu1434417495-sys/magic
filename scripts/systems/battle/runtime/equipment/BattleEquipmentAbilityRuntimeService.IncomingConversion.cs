using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal bool HasIncomingDamageConversionSource(BattleUnitState targetUnit)
    {
        if (targetUnit == null) return false;
        foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(targetUnit))
            if ((active.Binding.GetProfiles<EquipmentIncomingDamageConversionDefinition>()?.Count ?? 0) > 0)
                return true;
        return false;
    }

    internal IReadOnlyList<BattleIncomingDamageConversionCandidate> CollectIncomingDamageConversions(
        BattleIncomingDamageConversionContext context)
    {
        var result = new List<BattleIncomingDamageConversionCandidate>();
        if (context?.TargetUnit == null || !context.TargetUnit.IsAlive())
            return result;
        int worldStep = context.BattleState?.GetEnvironmentSnapshot()?.WorldStep ?? -1;
        foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(context.TargetUnit))
        {
            foreach (EquipmentIncomingDamageConversionDefinition definition in active.Binding.GetProfiles<EquipmentIncomingDamageConversionDefinition>())
            {
                if (definition.FromDamageTag != context.DamageTag
                    || (definition.MainDirectOnly && context.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect)
                    || !EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(context.TargetUnit,
                        active.Source.SourceEquipmentInstanceId, definition.UsageKey,
                        definition.UsagePeriodKind, definition.MaxUsesPerPeriod, worldStep))
                    continue;
                result.Add(new BattleIncomingDamageConversionCandidate
                {
                    SourceKey = $"{active.Source.SourceEquipmentInstanceId}::{active.Binding.BindingId}::{definition.ConversionId}",
                    BindingId = active.Binding.BindingId,
                    EquipmentInstanceId = active.Source.SourceEquipmentInstanceId,
                    Definition = definition,
                });
            }
        }
        result.Sort((a, b) =>
        {
            int order = b.Definition.Priority.CompareTo(a.Definition.Priority);
            return order != 0 ? order : StringComparer.Ordinal.Compare(a.SourceKey, b.SourceKey);
        });
        return result.AsReadOnly();
    }

    internal bool TryCommitIncomingDamageConversion(BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate, bool preview)
    {
        if (context == null || context.IsPreview != preview || candidate?.Definition == null)
            return false;
        bool active = false;
        foreach (BattleIncomingDamageConversionCandidate current in CollectIncomingDamageConversions(context))
            if (current.SourceKey == candidate.SourceKey)
            {
                active = true;
                break;
            }
        if (!active)
            return false;
        EquipmentIncomingDamageConversionDefinition definition = candidate.Definition;
        if (!preview && definition.ChanceBasisPoints < 10000 && !RollGatePasses(new EquipmentRollGateDefinition
        {
            RngStream = "equipment_incoming_conversion",
            Roll = new DiceExpressionDefinition
            {
                Terms = Array.AsReadOnly(new[] { new DiceExpressionTermDefinition { DiceCount = 1, DiceSides = 10000 } }),
            },
            Compare = "lte", Threshold = definition.ChanceBasisPoints,
        }, candidate.BindingId, definition.ConversionId, "", 0, null))
            return false;
        return EquipmentAbilityUsageRuntime.TryCommitPeriodUse(context.TargetUnit, candidate.EquipmentInstanceId,
            definition.UsageKey, definition.UsagePeriodKind, definition.MaxUsesPerPeriod,
            context.BattleState?.GetEnvironmentSnapshot()?.WorldStep ?? -1);
    }

    internal bool TryPrepareIncomingDamageConversion(
        BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate
    )
    {
        if (context == null || context.IsPreview || candidate?.Definition == null)
            return false;
        bool active = false;
        foreach (BattleIncomingDamageConversionCandidate current in CollectIncomingDamageConversions(context))
            if (current.SourceKey == candidate.SourceKey)
            {
                active = true;
                break;
            }
        if (!active)
            return false;
        EquipmentIncomingDamageConversionDefinition definition = candidate.Definition;
        return definition.ChanceBasisPoints >= 10000
            || RollGatePasses(new EquipmentRollGateDefinition
            {
                RngStream = "equipment_incoming_conversion",
                Roll = new DiceExpressionDefinition
                {
                    Terms = Array.AsReadOnly(new[]
                    {
                        new DiceExpressionTermDefinition
                        {
                            DiceCount = 1,
                            DiceSides = 10000,
                        },
                    }),
                },
                Compare = "lte",
                Threshold = definition.ChanceBasisPoints,
            }, candidate.BindingId, definition.ConversionId, "", 0, null);
    }

    internal bool CommitPreparedIncomingDamageConversion(
        BattleIncomingDamageConversionContext context,
        BattleIncomingDamageConversionCandidate candidate
    )
    {
        if (context == null || context.IsPreview || candidate?.Definition == null)
            return false;
        bool active = false;
        foreach (BattleIncomingDamageConversionCandidate current in CollectIncomingDamageConversions(context))
            if (current.SourceKey == candidate.SourceKey)
            {
                active = true;
                break;
            }
        if (!active)
            return false;
        EquipmentIncomingDamageConversionDefinition definition = candidate.Definition;
        return EquipmentAbilityUsageRuntime.TryCommitPeriodUse(
            context.TargetUnit,
            candidate.EquipmentInstanceId,
            definition.UsageKey,
            definition.UsagePeriodKind,
            definition.MaxUsesPerPeriod,
            context.BattleState?.GetEnvironmentSnapshot()?.WorldStep ?? -1
        );
    }
}
