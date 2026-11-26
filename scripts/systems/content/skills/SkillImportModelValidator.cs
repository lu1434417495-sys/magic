#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

/// <summary>
/// Domain-local skill validation entry point for the normalized plain import graph.
/// Production JSON and diagnostic fixtures share this exact validator. The immutable
/// definition used by rule evaluators is produced only by the canonical import-model projector.
/// </summary>
internal sealed class SkillImportModelValidator
{
    internal const string DomainRuleId = "skill.validation.domain_rule";
    internal const string AttributeGrowthTotalRuleId =
        "skill.validation.attribute_growth_total";
    internal const string MasteryCurveLengthRuleId = "skill.validation.mastery_curve_length";
    internal const string MasteryThresholdRuleId = "skill.validation.mastery_threshold";

    private sealed record ValidationIssue(
        string Message,
        string RuleId = DomainRuleId,
        string RelativePointer = "",
        string Expected = "",
        string Actual = ""
    );

    // Existing nested rules append ordinary messages. Rules with field metadata
    // record it at the failure site, without interpreting the rendered message.
    private sealed class ValidationMessages : Collection<string>
    {
        internal List<ValidationIssue> Issues { get; } = new();
        internal void AddIssue(ValidationIssue issue)
        {
            base.InsertItem(Count, issue.Message);
            Issues.Add(issue);
        }
        protected override void InsertItem(int index, string message)
        {
            base.InsertItem(index, message);
            Issues.Insert(index, new ValidationIssue(message));
        }
        protected override void SetItem(int index, string message)
        {
            base.SetItem(index, message);
            Issues[index] = new ValidationIssue(message);
        }
        protected override void RemoveItem(int index)
        {
            base.RemoveItem(index);
            Issues.RemoveAt(index);
        }
        protected override void ClearItems()
        {
            base.ClearItems();
            Issues.Clear();
        }
    }
    private static readonly StringName[] PracticeTrackTags =
    {
        "meditation",
        "cultivation",
    };

    private readonly SkillDefinitionDamageEffectValidator _damage = new();
    private readonly SkillDefinitionExecuteEffectValidator _execute = new();
    private readonly SkillDefinitionCombatProfileValidator _combat;

    internal SkillImportModelValidator()
    {
        _combat = new SkillDefinitionCombatProfileValidator(_damage, _execute);
    }

    internal IReadOnlyList<ContentJsonDiagnostic> ValidateDomainLocal(
        JsonContentEntryContext context,
        SkillImportModel import
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(import);
        ValidationMessages messages = CollectMessages(import);
        return new ReadOnlyCollection<ContentJsonDiagnostic>(
            messages.Issues.Select(issue => new ContentJsonDiagnostic(
                issue.RuleId, issue.Message, context.SourceLabel,
                context.JsonPointer + issue.RelativePointer, issue.Expected, issue.Actual))
                .ToList()
        );
    }

    private static void AddIssue(ICollection<string> errors, ValidationIssue issue)
    {
        if (errors is ValidationMessages messages) messages.AddIssue(issue);
        else errors.Add(issue.Message);
    }

    internal IReadOnlyList<string> ValidateMessages(SkillImportModel import)
    {
        return System.Array.AsReadOnly(CollectMessages(import).ToArray());
    }

    private ValidationMessages CollectMessages(SkillImportModel import)
    {
        ArgumentNullException.ThrowIfNull(import);
        var errors = new ValidationMessages();
        AppendSkillValidationErrors(errors, SkillDefinitionProjector.Project(import));
        return errors;
    }

    internal IReadOnlyList<string> ValidateBatchMessages(
        IReadOnlyDictionary<StringName, SkillImportModel> imports
    )
    {
        ArgumentNullException.ThrowIfNull(imports);
        var errors = new List<string>();
        var definitions = new Dictionary<StringName, SkillDefinition>();
        foreach ((StringName skillId, SkillImportModel import) in imports)
        {
            foreach (string message in ValidateMessages(import))
                errors.Add(message);
            definitions.Add(skillId, SkillDefinitionProjector.Project(import));
        }
        foreach ((StringName skillId, SkillDefinition skill) in definitions)
            AppendSpellReactionReferenceValidationErrors(errors, skillId, skill, definitions);
        return errors.AsReadOnly();
    }

    private void AppendSkillValidationErrors(
        ICollection<string> errors,
        SkillDefinition skill
    )
    {
        StringName skillId = skill.SkillId;
        if (skill.RuntimeBehaviorKind == SkillRuntimeBehaviorKind.PracticeAuraActivation
            && (skill.LearnSource != "internal"
                || skill.CombatProfile is not { } aura
                || aura.TargetSelectionModeKind != BattleTargetSelectionMode.Self
                || aura.TargetTeamFilter != "self"
                || aura.EffectDefinitions.Count != 0
                || aura.CastVariants.Count != 0
                || aura.GetEffectiveCastingTimeTu(1) > 0
                || aura.Windup != null))
        {
            errors.Add($"Skill {skillId} practice_aura_activation requires an internal, immediate self skill with no effects or variants.");
        }
        if ((skill.DisplayName ?? "").Trim().Length == 0)
            errors.Add($"Skill {skillId} is missing display_name.");
        if (skill.MaxLevel < 0 && skill.DynamicMaxLevelStatId == "")
            errors.Add($"Skill {skillId} must have max_level >= 0.");
        if (skill.NonCoreMaxLevel < 0)
            errors.Add($"Skill {skillId} non_core_max_level must be >= 0.");
        if (
            skill.NonCoreMaxLevel > skill.MaxLevel
            && skill.MaxLevel >= 0
            && skill.DynamicMaxLevelStatId == ""
        )
        {
            errors.Add($"Skill {skillId} non_core_max_level must be <= max_level.");
        }
        if (
            skill.MasteryCurve.Count != skill.MaxLevel
            && skill.MaxLevel >= 0
            && skill.DynamicMaxLevelStatId == ""
        )
        {
            AddIssue(errors, new ValidationIssue(
                $"Skill {skillId} mastery_curve size must match max_level.",
                MasteryCurveLengthRuleId, "/mastery_curve",
                $"{skill.MaxLevel} thresholds", $"{skill.MasteryCurve.Count} thresholds"));
        }
        AppendDynamicMaxLevelValidationErrors(errors, skillId, skill);
        if (skill.MasteryCurve.Any(value => value <= 0))
            AddIssue(errors, new ValidationIssue(
                $"Skill {skillId} has a non-positive mastery threshold.",
                MasteryThresholdRuleId, "/mastery_curve", "positive thresholds"));
        if (skill.MasteryUnitScale != 1 && skill.MasteryUnitScale != 2)
            errors.Add($"Skill {skillId} mastery_unit_scale must be 1 or 2.");

        if (skill.SkillTypeKind == SkillTypeKind.Unknown)
            errors.Add($"Skill {skillId} uses unsupported skill_type {skill.SkillType}.");
        if (skill.SkillTypeKind == SkillTypeKind.Active && skill.CombatProfile == null)
            errors.Add($"Skill {skillId} is active but missing combat_profile.");

        AppendPracticeSkillValidationErrors(errors, skillId, skill);
        AppendAttributeGrowthValidationErrors(errors, skillId, skill);
        foreach (
            string message in SkillLevelDescriptionDefinitionValidationRules
                .CollectValidationErrors(skillId, skill)
        )
        {
            errors.Add(message);
        }
        _combat.AppendPhantasmalKillLevelDescriptionValidationErrors(
            errors,
            skillId,
            skill
        );
        _combat.AppendPhantasmalKillCombatProfileValidationErrors(
            errors,
            skillId,
            skill
        );
        if (skill.CombatProfile != null)
        {
            _combat.AppendCombatProfileValidationErrors(
                errors,
                skillId,
                skill.CombatProfile,
                skill
            );
        }
    }

    private static void AppendDynamicMaxLevelValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skill
    )
    {
        if (skill.DynamicMaxLevelStatId == "")
        {
            if (skill.DynamicMaxLevelBase != 0)
            {
                errors.Add(
                    $"Skill {skillId} dynamic_max_level_base requires dynamic_max_level_stat_id."
                );
            }
            if (skill.DynamicMaxLevelPerStat != 0)
            {
                errors.Add(
                    $"Skill {skillId} dynamic_max_level_per_stat requires dynamic_max_level_stat_id."
                );
            }
            return;
        }
        if (skill.DynamicMaxLevelBase <= 0)
            errors.Add($"Skill {skillId} dynamic_max_level_base must be >= 1.");
        if (skill.DynamicMaxLevelPerStat == 0)
        {
            errors.Add(
                $"Skill {skillId} dynamic_max_level_per_stat must not be 0 when dynamic_max_level_stat_id is set."
            );
        }
    }

    private static void AppendPracticeSkillValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skill
    )
    {
        int trackCount = PracticeTrackTags.Count(skill.HasTag);
        if (trackCount == 0)
        {
            if (skill.PracticeTierKind != SkillPracticeTierKind.None)
            {
                errors.Add(
                    $"Skill {skillId} practice_tier requires meditation or cultivation tag."
                );
            }
            return;
        }
        if (trackCount != 1)
            errors.Add($"Skill {skillId} must use exactly one practice track tag.");
        if (skill.Tags.Count != 1)
        {
            errors.Add(
                $"Skill {skillId} practice tags must be exclusive; tags must contain only meditation or cultivation."
            );
        }
        if (
            skill.PracticeTierKind
            is SkillPracticeTierKind.None or SkillPracticeTierKind.Unknown
        )
        {
            errors.Add(
                $"Skill {skillId} practice_tier must be one of basic, intermediate, advanced, ultimate."
            );
        }
    }

    private static void AppendAttributeGrowthValidationErrors(
        ICollection<string> errors,
        StringName skillId,
        SkillDefinition skill
    )
    {
        if (skill.AttributeGrowthProgress.Count == 0 && skill.GrowthTier == "")
            return;
        if (!AttributeGrowthContentRules.IsValidGrowthTier(skill.GrowthTier))
        {
            errors.Add(
                $"Skill {skillId} uses unsupported growth_tier {skill.GrowthTier}."
            );
            return;
        }
        long progressTotal = 0;
        foreach ((StringName attributeId, int amount) in skill.AttributeGrowthProgress)
        {
            if (!AttributeGrowthContentRules.IsValidAttributeId(attributeId))
            {
                errors.Add(
                    $"Skill {skillId} attribute_growth_progress references invalid attribute {attributeId}."
                );
            }
            if (amount <= 0)
            {
                errors.Add(
                    $"Skill {skillId} attribute_growth_progress for {attributeId} must be a positive int."
                );
            }
            progressTotal += amount;
        }
        int expectedTotal = AttributeGrowthContentRules.GetTierBudget(skill.GrowthTier);
        if (progressTotal != expectedTotal)
        {
            AddIssue(errors, new ValidationIssue(
                $"Skill {skillId} attribute_growth_progress total must equal {expectedTotal} for growth_tier {skill.GrowthTier}.",
                AttributeGrowthTotalRuleId, "/attribute_growth_progress",
                $"sum equal to {expectedTotal} for growth_tier {skill.GrowthTier}",
                $"sum={progressTotal}"));
        }
    }

    private static void AppendSpellReactionReferenceValidationErrors(
        List<string> errors,
        StringName skillId,
        SkillDefinition skill,
        IReadOnlyDictionary<StringName, SkillDefinition> definitions
    )
    {
        StringName reactionSkillId =
            skill.CombatProfile?.SpellReaction?.ReactionSkillId
            ?? new StringName("");
        if (reactionSkillId == "")
            return;
        if (!definitions.TryGetValue(reactionSkillId, out SkillDefinition? reactionSkill))
        {
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile references missing reaction skill {reactionSkillId}."
            );
            return;
        }
        bool hasWeaponDamage = reactionSkill.CombatProfile?.EffectDefinitions.Any(
            effect => effect?.EffectKind == BattleEffectKind.Damage && effect.AddWeaponDice
        ) == true;
        if (
            reactionSkill.SkillTypeKind != SkillTypeKind.Active
            || reactionSkill.CombatProfile == null
            || reactionSkill.CombatProfile.TargetModeKind != BattleTargetMode.Unit
            || !hasWeaponDamage
        )
        {
            errors.Add(
                $"Skill {skillId} combat_profile.spell_reaction_profile reaction skill {reactionSkillId} must be an active unit skill with weapon-dice damage."
            );
        }
    }
}
