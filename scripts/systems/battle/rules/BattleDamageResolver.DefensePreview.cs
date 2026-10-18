using System;
using System.Collections.Generic;

internal readonly record struct BattleDefenseSavePreviewBranch(
    int ProbabilityBasisPoints, int[] Rolls, BattleEquipmentSaveModifierCandidate ConsumedReroll,
    BattleEquipmentSaveModifierCandidate ConsumedAdvantage = null);

public partial class BattleDamageResolver
{
    internal bool SupportsIndependentDefensePreview(BattleUnitState unit) =>
        _equipment_ability_damage_query?.SupportsIndependentDefensePreview(unit)
            ?? unit.GetEquipmentAbilitySourcesReadViewTyped().Count == 0;

    // Use the same probability owner as the compact damage preview. Keep initial
    // success distinct from reroll success: the latter spends a persistent budget.
    internal IReadOnlyList<BattleDefenseSavePreviewBranch> BuildDefenseSavePreviewBranches(
        BattleUnitState source, BattleUnitState target, CombatEffectDefinition effect,
        DamageResolutionContext context)
    {
        var probability = BattleSaveResolver.EstimateSaveSuccessProbabilityResult(
            source, target, effect, EquipmentSaveContext(context));
        if (!probability.HasSave || probability.Immune)
            return new[] { new BattleDefenseSavePreviewBranch(10000, new[] { 20, 20, 20, 20 }, null) };
        var branches = new List<BattleDefenseSavePreviewBranch>();
        int firstSuccess = probability.RerollCandidate != null
            ? probability.SingleRollSuccessProbabilityBasisPoints : probability.SuccessProbabilityBasisPoints;
        Add(firstSuccess, 20, 20, null);
        int failure = 10000 - firstSuccess;
        if (probability.RerollCandidate != null)
        {
            int rerollSuccess = ScaleBasisPoints(failure, probability.RerollSuccessProbabilityBasisPoints);
            Add(rerollSuccess, 1, 20, probability.RerollCandidate);
            Add(failure - rerollSuccess, 1, 1, probability.RerollCandidate);
        }
        else Add(failure, 1, 1, null);
        return branches;

        void Add(int weight, int first, int reroll, BattleEquipmentSaveModifierCandidate candidate)
        {
            if (weight <= 0) return;
            bool twoDice = probability.AdvantageState == "advantage" || probability.AdvantageState == "disadvantage";
            branches.Add(new(weight, twoDice ? new[] { first, first, reroll, reroll }
                : new[] { first, reroll, reroll, reroll }, candidate, probability.AdvantageCandidate));
        }
    }

    internal void CommitDefensePreviewReroll(BattleUnitState source, BattleUnitState target,
        BattleState state, BattleRootDamageCommandState root, BattleDefenseSavePreviewBranch branch)
    {
        if (branch.ConsumedAdvantage != null)
            CommitPreviewRerollUse(BattleDamagePreviewWorkingSet.FromDetachedState(source, target, state, root),
                branch.ConsumedAdvantage);
        if (branch.ConsumedReroll != null)
            CommitPreviewRerollUse(BattleDamagePreviewWorkingSet.FromDetachedState(source, target, state, root),
                branch.ConsumedReroll);
    }
}
