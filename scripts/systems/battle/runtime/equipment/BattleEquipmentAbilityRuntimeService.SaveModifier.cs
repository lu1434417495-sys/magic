using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal IBattleEquipmentSaveModifierQuery SaveModifierQuery => _attackModifierResolver;

    internal IBattleEquipmentSaveModifierSink SaveModifierSink => _attackModifierResolver;

    internal IReadOnlyList<BattleEquipmentSaveModifierCandidate> CollectSaveModifiers(
        BattleEquipmentSaveModifierContext context
    )
    {
        var result = new List<BattleEquipmentSaveModifierCandidate>();
        if (
            context?.TargetUnit?.IsAlive() != true
            || context.TargetUnit.faction_id == ""
        )
        {
            return result;
        }

        int worldStep = context.BattleState?.GetEnvironmentSnapshot()?.WorldStep ?? -1;
        foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(context.TargetUnit))
        {
            foreach (
                EquipmentSaveModifierDefinition definition in
                    active.Binding?.SaveModifiers ?? Array.Empty<EquipmentSaveModifierDefinition>()
            )
            {
                if (
                    definition == null
                    || definition.ModifierId == ""
                    || (!definition.GrantAdvantage && !definition.RerollOnFailure)
                    || !SourceTeamFilterMatches(context, definition.SourceTeamFilter)
                    || !ContainsAllDamageTags(
                        context.DamageTags,
                        definition.RequiredDamageTags
                    )
                    || !EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(
                        context.TargetUnit,
                        active.Source.SourceEquipmentInstanceId,
                        definition.ModifierId,
                        definition.UsagePeriod,
                        definition.MaxUses,
                        worldStep,
                        context.BattleState
                    )
                )
                {
                    continue;
                }

                result.Add(
                    new BattleEquipmentSaveModifierCandidate
                    {
                        SourceKey = $"{active.Source.SourceEquipmentInstanceId}::{active.Binding.BindingId}::{definition.ModifierId}",
                        BindingId = active.Binding.BindingId,
                        EquipmentInstanceId = active.Source.SourceEquipmentInstanceId,
                        Definition = definition,
                    }
                );
            }
        }
        result.Sort(
            static (left, right) =>
            {
                int priority = right.Definition.Priority.CompareTo(left.Definition.Priority);
                return priority != 0
                    ? priority
                    : StringComparer.Ordinal.Compare(left.SourceKey, right.SourceKey);
            }
        );
        return result.AsReadOnly();
    }

    internal bool TryCommitSaveModifier(
        BattleEquipmentSaveModifierContext context,
        BattleEquipmentSaveModifierCandidate candidate
    )
    {
        if (context == null || context.IsPreview || candidate?.Definition == null)
            return false;

        bool remainsAvailable = false;
        foreach (BattleEquipmentSaveModifierCandidate current in CollectSaveModifiers(context))
        {
            if (current.SourceKey == candidate.SourceKey)
            {
                remainsAvailable = true;
                break;
            }
        }
        if (!remainsAvailable)
            return false;

        EquipmentSaveModifierDefinition definition = candidate.Definition;
        int worldStep = context.BattleState?.GetEnvironmentSnapshot()?.WorldStep ?? -1;
        return EquipmentAbilityUsageRuntime.TryCommitPeriodUse(
            context.TargetUnit,
            candidate.EquipmentInstanceId,
            definition.ModifierId,
            definition.UsagePeriod,
            definition.MaxUses,
            worldStep,
            context.BattleState
        );
    }

    private static bool ContainsAllDamageTags(
        IReadOnlyList<StringName> actual,
        IReadOnlyList<StringName> required
    )
    {
        if (required == null || required.Count == 0)
            return true;
        if (actual == null || actual.Count == 0)
            return false;

        foreach (StringName requiredTag in required)
        {
            bool found = false;
            foreach (StringName actualTag in actual)
            {
                if (actualTag == requiredTag)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
                return false;
        }
        return true;
    }

    private static bool SourceTeamFilterMatches(
        BattleEquipmentSaveModifierContext context,
        StringName sourceTeamFilter
    )
    {
        if (context?.TargetUnit == null)
            return false;
        if (context.SourceUnit == null)
            return sourceTeamFilter == "any";
        return BattleTargetTeamRules.IsUnitValidForFilter(
            context.TargetUnit,
            context.SourceUnit,
            sourceTeamFilter
        );
    }
}

internal sealed partial class BattleEquipmentAttackModifierResolver
    : IBattleEquipmentSaveModifierQuery,
      IBattleEquipmentSaveModifierSink
{
    IReadOnlyList<BattleEquipmentSaveModifierCandidate>
        IBattleEquipmentSaveModifierQuery.CollectSaveModifiers(
            BattleEquipmentSaveModifierContext context
        ) => _owner?.CollectSaveModifiers(context)
            ?? Array.Empty<BattleEquipmentSaveModifierCandidate>();

    bool IBattleEquipmentSaveModifierSink.TryCommitSaveModifier(
        BattleEquipmentSaveModifierContext context,
        BattleEquipmentSaveModifierCandidate candidate
    ) => _owner?.TryCommitSaveModifier(context, candidate) ?? false;
}
