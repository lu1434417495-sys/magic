using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    internal BattleEquipmentAbilityAfterHitResult ResolveRetaliations(
        BattleEquipmentAbilityAfterHitContext context,
        BattleEquipmentAbilityAfterHitResult result
    )
    {
        result ??= new BattleEquipmentAbilityAfterHitResult();
        foreach (var candidate in SelectAndCommitRetaliations(context))
            ResolveRetaliationDamage(context, candidate);
        return result;
    }

    IReadOnlyList<CombatEffectDefinition> IBattleEquipmentCombatReactionSink.CollectHitReceivedRetaliationPreviewEffects(
        BattleEquipmentAbilityAfterHitContext context) => context?.IsDetachedPreview == true
            ? SelectAndCommitRetaliations(context).Select(candidate => BuildRetaliationEffect(context.SourceUnit, candidate.Definition)).ToArray()
            : Array.Empty<CombatEffectDefinition>();

    private IEnumerable<RetaliationCandidate> SelectAndCommitRetaliations(BattleEquipmentAbilityAfterHitContext context)
    {
        if (!IsQualifiedRetaliationHit(context))
            yield break;

        List<RetaliationCandidate> candidates = CollectRetaliationCandidates(context).ToList();
        foreach (
            IGrouping<StringName, RetaliationCandidate> group in candidates.GroupBy(
                candidate => candidate.Definition.ReplacementGroupId
            )
        )
        {
            RetaliationCandidate winner = group
                .Where(candidate => IsRetaliationAvailable(context, candidate))
                .OrderByDescending(candidate => candidate.Definition.Priority)
                .ThenBy(candidate => candidate.Binding.BindingId.ToString(), StringComparer.Ordinal)
                .ThenBy(candidate => candidate.Definition.ReactionId.ToString(), StringComparer.Ordinal)
                .ThenBy(candidate => candidate.Source.SourceEquipmentInstanceId.ToString(), StringComparer.Ordinal)
                .FirstOrDefault();
            if (winner == null || !CommitRetaliation(context, winner))
                continue;

            ClaimReplacementGroupCooldowns(context, group, winner.Definition.ReplacementGroupId);
            yield return winner;
        }
    }

    private IEnumerable<RetaliationCandidate> CollectRetaliationCandidates(
        BattleEquipmentAbilityAfterHitContext context
    )
    {
        foreach (ActiveEquipmentAbilityBinding active in CollectActiveBindings(context.SourceUnit))
        {
            foreach (
                EquipmentRetaliationDefinition definition in
                active.Binding?.GetProfiles<EquipmentRetaliationDefinition>() ?? Array.Empty<EquipmentRetaliationDefinition>()
            )
            {
                if (
                    definition == null
                    || definition.ReactionId == ""
                    || definition.ReplacementGroupId == ""
                    || active.Source?.SourceEquipmentInstanceId == ""
                )
                {
                    continue;
                }
                yield return new RetaliationCandidate(active.Source, active.Binding, definition);
            }
        }
    }

    private bool IsRetaliationAvailable(
        BattleEquipmentAbilityAfterHitContext context,
        RetaliationCandidate candidate
    )
    {
        EquipmentRetaliationDefinition definition = candidate.Definition;
        if (definition.RequireActualHpLoss && context.ActualAttackHpDamage <= 0)
            return false;
        if (
            definition.RequiresMeleeHit
            && context.DeliveryKind != BattleAttackDeliveryKind.MeleeWeapon
        )
        {
            return false;
        }
        if (
            definition.Radius <= 0
            || !BattleTargetTeamRules.IsUnitValidForFilter(
                context.SourceUnit,
                context.TargetUnit,
                definition.TargetTeamFilter
            )
            || !BattleEquipmentDefenseRules.InReach(
                context.BattleState,
                _runtime?.GetGridService(),
                context.SourceUnit,
                context.TargetUnit,
                definition.Radius
            )
        )
        {
            return false;
        }

        int now = context.BattleState.timeline?.current_tu ?? 0;
        if (
            definition.TargetCooldownTu > 0
            && context.BattleState.EquipmentRetaliationState.NextEligibleTuBySourceReactionAttacker
                .TryGetValue(CooldownKey(candidate, context.TargetUnit.unit_id), out int due)
            && now < due
        )
        {
            return false;
        }

        return EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(
            context.SourceUnit,
            candidate.Source.SourceEquipmentInstanceId,
            definition.UsageKey,
            definition.UsagePeriodKind,
            definition.MaxUsesPerPeriod,
            _runtime?.GetBattleWorldStep() ?? -1,
            context.BattleState
        );
    }

    private bool CommitRetaliation(
        BattleEquipmentAbilityAfterHitContext context,
        RetaliationCandidate candidate
    )
    {
        EquipmentRetaliationDefinition definition = candidate.Definition;
        return EquipmentAbilityUsageRuntime.TryCommitPeriodUse(
            context.SourceUnit,
            candidate.Source.SourceEquipmentInstanceId,
            definition.UsageKey,
            definition.UsagePeriodKind,
            definition.MaxUsesPerPeriod,
            _runtime?.GetBattleWorldStep() ?? -1,
            context.BattleState
        );
    }

    private static void ClaimReplacementGroupCooldowns(
        BattleEquipmentAbilityAfterHitContext context,
        IEnumerable<RetaliationCandidate> candidates,
        StringName replacementGroupId
    )
    {
        int now = context.BattleState.timeline?.current_tu ?? 0;
        foreach (RetaliationCandidate candidate in candidates)
        {
            EquipmentRetaliationDefinition definition = candidate.Definition;
            if (
                definition.ReplacementGroupId != replacementGroupId
                || definition.TargetCooldownTu <= 0
            )
            {
                continue;
            }
            string key = CooldownKey(candidate, context.TargetUnit.unit_id);
            int due = checked(now + definition.TargetCooldownTu);
            Dictionary<string, int> ledger = context.BattleState.EquipmentRetaliationState
                .NextEligibleTuBySourceReactionAttacker;
            ledger[key] = Math.Max(ledger.GetValueOrDefault(key), due);
        }
    }

    private void ResolveRetaliationDamage(
        BattleEquipmentAbilityAfterHitContext context,
        RetaliationCandidate candidate
    )
    {
        CombatEffectDefinition effect = BuildRetaliationEffect(context.SourceUnit, candidate.Definition);
        AttackEffectResolutionResult damageResult = _damageResolver.ResolveEffects(
            context.SourceUnit,
            context.TargetUnit,
            new[] { effect },
            DamageResolutionContext.Empty()
                .WithBattleState(context.BattleState)
                .WithDamageOriginKind(BattleDamageOriginKind.EquipmentDirectReaction)
                .WithDamageApplicationHookContext(
                    context.Batch,
                    BattleEffectOrigin.EquipmentDirectReaction()
                )
        );
        context.Batch?.AddChangedUnitId(context.TargetUnit.unit_id);
        _runtime?.AppendDamageResultLogLines(
            context.Batch,
            "装备反噬",
            context.TargetUnit.display_name,
            damageResult
        );
        if (context.TargetUnit.IsAlive())
            return;
        _runtime?.HandleUnitDefeatedByRuntimeEffect(
            context.TargetUnit,
            context.SourceUnit,
            context.Batch,
            $"{context.TargetUnit.display_name} 被装备反噬击倒。",
            new BattleDefeatHandlingOptions(recordEnemyDefeatedAchievement: true)
        );
    }

    private static CombatEffectDefinition BuildRetaliationEffect(BattleUnitState source,
        EquipmentRetaliationDefinition definition)
    {
        bool bypassHalf = definition.MitigationBypassRequiredTraitId != ""
            && source.HasEffectiveTrait(
                definition.MitigationBypassRequiredTraitId
            );
        IReadOnlyList<StringName> bypassDamageTags = bypassHalf
            ? new[] { definition.DamageTag }
            : Array.Empty<StringName>();
        IReadOnlyList<StringName> bypassTiers = bypassHalf
            ? new[] { new StringName("half") }
            : Array.Empty<StringName>();
        return BattleRuntimeEffectDefinitions.Create(
            effectType: "damage",
            damageTag: definition.DamageTag,
            diceCount: definition.DamageDiceCount,
            diceSides: definition.DamageDiceSides,
            mitigationBypassDamageTags: bypassDamageTags,
            mitigationBypassTiers: bypassTiers,
            payload: EmptyCombatEffectPayloadDefinition.Instance
        );
    }

    private static bool IsQualifiedRetaliationHit(BattleEquipmentAbilityAfterHitContext context) =>
        context?.AttackSucceeded == true
        && context.SourceUnit?.IsAlive() == true
        && context.TargetUnit?.IsAlive() == true
        && context.BattleState != null
        && (context.Batch != null || context.IsDetachedPreview)
        && context.DeliveryKind == BattleAttackDeliveryKind.MeleeWeapon
        && context.DamageOriginKind != BattleDamageOriginKind.Unknown
        && context.DamageOriginKind
            is not BattleDamageOriginKind.EquipmentBonus
                and not BattleDamageOriginKind.EquipmentDirectReaction
                and not BattleDamageOriginKind.EquipmentTriggeredSkill
                and not BattleDamageOriginKind.EquipmentAura;

    private static string CooldownKey(
        RetaliationCandidate candidate,
        StringName attackerUnitId
    ) => BattleEquipmentRetaliationState.CooldownKey(
        candidate.Source.SourceEquipmentInstanceId,
        candidate.Binding.BindingId,
        candidate.Definition.ReactionId,
        attackerUnitId
    );

    private sealed record RetaliationCandidate(
        BattleEquipmentAbilitySourceReadView Source,
        EquipmentAbilityBindingDefinition Binding,
        EquipmentRetaliationDefinition Definition
    );
}
