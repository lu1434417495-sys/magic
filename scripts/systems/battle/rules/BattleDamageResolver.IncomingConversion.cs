using System;
using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    private BattleIncomingDamageConversionRollSnapshot CreateIncomingConversionRollSnapshot(
        BattleUnitState source, BattleUnitState target, DamageResolutionContext context,
        StringName damageTag, int rawDamage)
    {
        if (context?.IncomingConversionRollSnapshot != null)
            return context.IncomingConversionRollSnapshot;
        if (rawDamage < 2 || context?.IsPreview == true
            || _equipment_ability_damage_query is not IBattleEquipmentIncomingDamageConversionQuery query)
            return null;
        var candidates = query.CollectIncomingDamageConversions(new BattleIncomingDamageConversionContext
        {
            SourceUnit = source, TargetUnit = target, BattleState = context?.BattleState,
            SkillId = context?.SkillId ?? new StringName(""), DamageTag = damageTag,
            DamageOriginKind = context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown,
        });
        return (candidates?.Count ?? 0) > 0 ? new BattleIncomingDamageConversionRollSnapshot() : null;
    }

    private sealed record IncomingConversionPlan(
        BattleIncomingDamageConversionContext Context,
        BattleIncomingDamageConversionCandidate Candidate,
        int PrimaryDamage,
        int ConvertedDamage,
        MitigationTierKind PrimaryTier,
        MitigationTierKind ConvertedTier,
        int TierAdjustedDamage,
        int FixedMitigationTotal
    )
    {
        public int PreSaveDamage => PrimaryDamage + ConvertedDamage;
    }

    private sealed class IncomingConversionBudget
    {
        public string Key;
        public int PrimaryAmount;
        public int ConvertedAmount;
        public bool Stance;
        public int CategoryOrder;
        public int SourceOrder;
    }

    private IReadOnlyList<IncomingConversionPlan> BuildIncomingConversionPlans(
        BattleUnitState source, BattleUnitState target, CombatEffectDefinition effect,
        DamageResolutionContext context, StringName originalTag, int rawDamage,
        MitigationTierResolution originalTier, FixedMitigationResult originalMitigation,
        BattleIncomingDamageConversionRollSnapshot rolls,
        IReadOnlyList<StringName> bypassTags = null,
        IReadOnlyList<StringName> bypassTiers = null,
        bool applyFixedMitigation = true)
    {
        if (rawDamage < 2 || target == null
            || _equipment_ability_damage_query is not IBattleEquipmentIncomingDamageConversionQuery query)
            return null;
        var queryContext = new BattleIncomingDamageConversionContext
        {
            SourceUnit = source, TargetUnit = target, BattleState = context?.BattleState,
            SkillId = context?.SkillId ?? new StringName(""), DamageTag = originalTag,
            DamageOriginKind = context?.DamageOriginKind ?? BattleDamageOriginKind.Unknown,
            IsPreview = context?.IsPreview == true,
        };
        var candidates = new List<BattleIncomingDamageConversionCandidate>();
        foreach (var candidate in query.CollectIncomingDamageConversions(queryContext)
            ?? Array.Empty<BattleIncomingDamageConversionCandidate>())
        {
            var definition = candidate?.Definition;
            if (definition == null || definition.FromDamageTag != originalTag
                || definition.ToDamageTag == originalTag
                || definition.ConvertedPercentBasisPoints <= 0
                || definition.ConvertedPercentBasisPoints >= 10000
                || definition.ChanceBasisPoints <= 0
                || (definition.MainDirectOnly
                    && queryContext.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect))
                continue;
            candidates.Add(candidate);
        }
        candidates.Sort((a, b) =>
        {
            int priority = b.Definition.Priority.CompareTo(a.Definition.Priority);
            return priority != 0 ? priority : string.CompareOrdinal(a.SourceKey, b.SourceKey);
        });
        var plans = new List<IncomingConversionPlan>();
        // Cache type snapshots: all candidates of a given type see exactly the
        // same mitigation snapshot, including random equipment query gates.
        var defenses = new Dictionary<StringName, (MitigationTierResolution Tier, FixedMitigationResult Fixed)>();
        foreach (var candidate in candidates)
        {
            var definition = candidate.Definition;
            if (!defenses.TryGetValue(definition.ToDamageTag, out var defense))
            {
                var tier = ResolveMitigationTierResult(target, definition.ToDamageTag,
                    bypassTags ?? effect?.MitigationBypassDamageTags,
                    bypassTiers ?? effect?.MitigationBypassTiers,
                    context?.BattleState, source, context, effect, rolls);
                var fixedResult = applyFixedMitigation
                    ? BuildFixedMitigation(source, target, effect, definition.ToDamageTag, context, rolls)
                    : new FixedMitigationResult();
                defense = (tier, fixedResult);
                defenses.Add(definition.ToDamageTag, defense);
            }
            int convertedRaw = (int)((long)rawDamage * definition.ConvertedPercentBasisPoints / 10000);
            if (convertedRaw <= 0 || convertedRaw >= rawDamage)
                continue;
            var primaryTier = AttackEffectResolutionResultReader.ParseMitigationTier(originalTier.Tier);
            var convertedTier = AttackEffectResolutionResultReader.ParseMitigationTier(defense.Tier.Tier);
            int primary = ApplyConversionResistance(rawDamage - convertedRaw, primaryTier);
            int converted = ApplyConversionResistance(convertedRaw, convertedTier);
            int tierAdjusted = primary + converted;
            int fixedTotal = ApplyConversionBudgets(ref primary, ref converted,
                primaryTier, convertedTier, originalMitigation, defense.Fixed);
            plans.Add(new IncomingConversionPlan(queryContext, candidate, primary, converted,
                primaryTier, convertedTier, tierAdjusted, fixedTotal));
        }
        return plans.Count == 0 ? null : plans;
    }

    private static int ApplyConversionResistance(int damage, MitigationTierKind tier) => tier switch
    {
        MitigationTierKind.Immune => 0,
        MitigationTierKind.Half => damage / 2,
        _ => damage,
    };

    private static int ApplyConversionBudgets(ref int primary, ref int converted,
        MitigationTierKind primaryTier, MitigationTierKind convertedTier,
        FixedMitigationResult original, FixedMitigationResult secondary)
    {
        var budgets = new List<IncomingConversionBudget>();
        AddConversionBudgets(budgets, original, false);
        AddConversionBudgets(budgets, secondary, true);
        budgets.Sort((left, right) => left.CategoryOrder != right.CategoryOrder
            ? left.CategoryOrder.CompareTo(right.CategoryOrder)
            : left.SourceOrder.CompareTo(right.SourceOrder));
        // Guard ignore is also one parent budget. Apply it to the merged source
        // budgets before distributing their remaining reduction across types.
        int remainingIgnore = Math.Max(original?.GuardIgnoreApplied ?? 0, 0);
        foreach (int category in new[] { 4, 1 }) // canonical guard block, then stance
        {
            foreach (var budget in budgets)
            {
                if (budget.CategoryOrder != category || remainingIgnore <= 0) continue;
                int ignored = Math.Min(remainingIgnore, Math.Max(budget.PrimaryAmount, budget.ConvertedAmount));
                budget.PrimaryAmount = Math.Max(budget.PrimaryAmount - ignored, 0);
                budget.ConvertedAmount = Math.Max(budget.ConvertedAmount - ignored, 0);
                remainingIgnore -= ignored;
            }
        }
        int tierAdjusted = primary + converted;
        int nonStanceTotal = 0;
        int total = 0;
        int stanceTotal = 0;
        foreach (var budget in budgets)
        {
            int amount = Math.Max(budget.PrimaryAmount, budget.ConvertedAmount);
            total += amount;
            if (budget.Stance) stanceTotal += amount;
            else nonStanceTotal += amount;
            int primarySpent = Math.Min(primary, budget.PrimaryAmount);
            primary -= primarySpent;
            int convertedSpent = Math.Min(converted,
                Math.Min(budget.ConvertedAmount, Math.Max(amount - primarySpent, 0)));
            converted -= convertedSpent;
        }
        int floor = ResolveFixedMitigationDamageFloor(tierAdjusted,
            new FixedMitigationResult { StanceReduction = stanceTotal, EquipmentReduction = nonStanceTotal });
        if (primary + converted < floor)
        {
            if (primaryTier != MitigationTierKind.Immune) primary += floor - primary - converted;
            else if (convertedTier != MitigationTierKind.Immune) converted += floor - primary - converted;
        }
        return total;
    }

    private static void AddConversionBudgets(List<IncomingConversionBudget> budgets,
        FixedMitigationResult mitigation, bool converted)
    {
        if (mitigation == null) return;
        var remainingByKind = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["buff_reduction"] = mitigation.BuffReduction,
            ["stance_reduction"] = mitigation.StanceReduction,
            ["passive_reduction"] = mitigation.PassiveReduction,
            ["content_dr"] = mitigation.ContentDr,
            ["guard_block"] = mitigation.GuardBlock,
            ["equipment_reduction"] = mitigation.EquipmentReduction,
        };
        foreach (var source in mitigation.Sources)
        {
            if (!remainingByKind.TryGetValue(source.Type, out int remaining) || remaining <= 0)
                continue;
            int value = Math.Min(Math.Max(source.Value, 0), remaining);
            remainingByKind[source.Type] = remaining - value;
            if (value == 0) continue;
            string key = source.Type + ":" + source.StatusId;
            var budget = budgets.Find(entry => entry.Key == key);
            if (budget == null)
            {
                budget = new IncomingConversionBudget
                {
                    Key = key, Stance = source.Type == "stance_reduction", SourceOrder = budgets.Count,
                    CategoryOrder = source.Type switch
                    {
                        "buff_reduction" => 0, "stance_reduction" => 1, "passive_reduction" => 2,
                        "content_dr" => 3, "guard_block" => 4, _ => 5,
                    },
                };
                budgets.Add(budget);
            }
            if (converted) budget.ConvertedAmount += value;
            else budget.PrimaryAmount += value;
        }
    }

    private static int ConversionDamageAfterSave(IncomingConversionPlan plan, bool success, bool partial)
    {
        var components = ConversionComponentsAfterSave(plan,success,partial);
        return (int)Math.Min((long)components.Primary + components.Converted,int.MaxValue);
    }

    private static (int Primary,int Converted) ConversionComponentsAfterSave(IncomingConversionPlan plan, bool success, bool partial)
    {
        int primary = plan.PrimaryDamage;
        int converted = plan.ConvertedDamage;
        if (success)
        {
            if (!partial) return (0,0);
            int total = (primary + converted) / 2;
            int primaryHalf = primary / 2;
            int convertedHalf = converted / 2;
            // Largest remainder, original type wins equal remainders.
            if (primaryHalf + convertedHalf < total)
            {
                if (primary % 2 >= converted % 2) primaryHalf++;
                else convertedHalf++;
            }
            primary = primaryHalf;
            converted = convertedHalf;
        }
        return (ApplyPostSaveVulnerability(primary, plan.PrimaryTier),
            ApplyPostSaveVulnerability(converted, plan.ConvertedTier));
    }

    private static IncomingConversionPlan SelectBeneficialIncomingConversion(
        DamageOutcomeResult outcome, bool success, bool partial)
    {
        int original = success ? (partial ? outcome.ResolvedDamage / 2 : 0) : outcome.ResolvedDamage;
        original = ApplyPostSaveVulnerability(original, outcome.Event.MitigationTier);
        foreach (var plan in outcome.IncomingConversions ?? Array.Empty<IncomingConversionPlan>())
            if (ConversionDamageAfterSave(plan, success, partial) < original)
                return plan;
        return null;
    }

    private DamageOutcomeResult ResolveIncomingConversionAfterSave(
        DamageOutcomeResult original, BattleSaveResult save, CombatEffectDefinition effect)
    {
        bool success = save.HasSave && save.Success;
        bool partial = effect?.SavePartialOnSuccess == true && !save.Immune;
        var plan = SelectBeneficialIncomingConversion(original, success, partial);
        if (plan == null || plan.Context.IsPreview
            || _equipment_ability_damage_query is not IBattleEquipmentIncomingDamageConversionSink sink
            || !sink.TryCommitIncomingDamageConversion(plan.Context, plan.Candidate))
            return FinalizeOriginalIncomingDamage(original, save, effect);
        return FinalizeConvertedIncomingDamage(original, plan, save, effect);
    }

    private static DamageOutcomeResult FinalizeOriginalIncomingDamage(
        DamageOutcomeResult outcome, BattleSaveResult save, CombatEffectDefinition effect)
    {
        DamageEventResult result = outcome.Event;
        int damage = ApplySaveResultToDamageEvent(ref result, save, effect, outcome.ResolvedDamage);
        return WithPostSaveVulnerability(outcome with { Event = result, ResolvedDamage = damage });
    }

    private static DamageOutcomeResult FinalizeConvertedIncomingDamage(
        DamageOutcomeResult outcome, IncomingConversionPlan plan,
        BattleSaveResult save, CombatEffectDefinition effect)
    {
        DamageEventResult result = outcome.Event;
        result.TierAdjustedDamage = plan.TierAdjustedDamage;
        result.FixedMitigationTotal = plan.FixedMitigationTotal;
        ApplySaveResultToDamageEvent(ref result, save, effect, plan.PreSaveDamage);
        int damage = ConversionDamageAfterSave(plan, save.HasSave && save.Success,
            effect?.SavePartialOnSuccess == true && !save.Immune);
        result.ResolvedDamage = damage;
        var components = ConversionComponentsAfterSave(plan,save.HasSave && save.Success,
            effect?.SavePartialOnSuccess == true && !save.Immune);
        result.ConvertedDamageTag = plan.Candidate.Definition.ToDamageTag;
        result.OriginalTypeResolvedDamage = components.Primary;
        result.ConvertedTypeResolvedDamage = components.Converted;
        return outcome with { Event = result, ResolvedDamage = damage, IncomingConversions = null };
    }

    private static FixedMitigationResult CopyConversionMitigation(FixedMitigationResult source)
    {
        var copy = new FixedMitigationResult
        {
            BuffReduction = source.BuffReduction, StanceReduction = source.StanceReduction,
            PassiveReduction = source.PassiveReduction, ContentDr = source.ContentDr,
            GuardBlock = source.GuardBlock, EquipmentReduction = source.EquipmentReduction,
            GuardIgnoreApplied = source.GuardIgnoreApplied,
        };
        copy.Sources.AddRange(source.Sources);
        return copy;
    }
}
