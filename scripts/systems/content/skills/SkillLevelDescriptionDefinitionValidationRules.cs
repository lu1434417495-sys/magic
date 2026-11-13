#nullable enable

using System;
using System.Collections.Generic;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal static class SkillLevelDescriptionDefinitionValidationRules
{
    internal static IReadOnlyList<string> CollectValidationErrors(
        StringName skillId,
        SkillDefinition skill
    )
    {
        var errors = new List<string>();
        if (skill == null)
            return errors;

        string template = (skill.LevelDescriptionTemplate ?? "").Trim();
        IReadOnlyDictionary<int, SkillDescriptionVariables> configs =
            skill.LevelDescriptionConfigs;
        bool hasTemplate = template.Length > 0;
        bool hasConfigs = configs.Count > 0;
        if (!hasTemplate && !hasConfigs)
            return errors;
        if (hasTemplate && !hasConfigs)
        {
            errors.Add(
                $"Skill {skillId} level_description_configs must be non-empty when level_description_template is set."
            );
            return errors;
        }
        if (!hasTemplate)
        {
            errors.Add(
                $"Skill {skillId} level_description_template must be non-empty when level_description_configs is set."
            );
            return errors;
        }

        AppendExpressionValidationErrors(skillId, template, errors);

        int lowestDeclaredLevel = int.MaxValue;
        int highestDeclaredLevel = int.MinValue;
        bool hasDynamicMaxLevel = skill.DynamicMaxLevelStatId != "";
        foreach (int level in configs.Keys)
        {
            lowestDeclaredLevel = Math.Min(lowestDeclaredLevel, level);
            highestDeclaredLevel = Math.Max(highestDeclaredLevel, level);
            if (level < 0)
            {
                errors.Add(
                    $"Skill {skillId} level_description_configs key {level} must be a non-negative integer string."
                );
                continue;
            }
            if (!hasDynamicMaxLevel && skill.MaxLevel >= 0 && level > skill.MaxLevel)
            {
                errors.Add(
                    $"Skill {skillId} level_description_configs[{level}] must be <= max_level {skill.MaxLevel}."
                );
            }
        }

        if (lowestDeclaredLevel == int.MaxValue)
            return errors;
        for (int level = lowestDeclaredLevel; level <= highestDeclaredLevel; level++)
        {
            if (!configs.ContainsKey(level))
            {
                errors.Add(
                    $"Skill {skillId} level_description_configs must include level {level}."
                );
            }
        }
        return errors;
    }

    private static void AppendExpressionValidationErrors(
        StringName skillId,
        string template,
        List<string> errors
    )
    {
        int searchIndex = 0;
        while (true)
        {
            int tokenStart = template.IndexOf("{=", searchIndex, StringComparison.Ordinal);
            if (tokenStart < 0)
                return;
            int tokenEnd = template.IndexOf('}', tokenStart + 2);
            if (tokenEnd < 0)
            {
                errors.Add(
                    $"Skill {skillId} level_description_template expression starting at index {tokenStart} is missing a closing brace."
                );
                return;
            }
            string expressionText = template[
                (tokenStart + 2)..tokenEnd
            ].Trim();
            if (expressionText.Length == 0)
            {
                errors.Add(
                    $"Skill {skillId} level_description_template expression at index {tokenStart} must not be empty."
                );
                searchIndex = tokenEnd + 1;
                continue;
            }

            AppendExpressionLexicalErrors(skillId, expressionText, errors);
#if !CONTENT_JSON_OFFLINE
            using var expressionScope = new NativeLeaseScope(
                "skill-level-description-definition-validation",
                LifetimeDomain.Request
            );
            Expression expression = expressionScope.Own(
                new Expression(),
                "SkillLevelDescriptionDefinitionValidationRules.expression"
            );
            if (expression.Parse(expressionText, System.Array.Empty<string>()) != Error.Ok)
            {
                errors.Add(
                    $"Skill {skillId} level_description_template expression '{{={expressionText}}}' is invalid: {expression.GetErrorText()}"
                );
            }
#endif
            searchIndex = tokenEnd + 1;
        }
    }

    private static void AppendExpressionLexicalErrors(
        StringName skillId,
        string expression,
        List<string> errors
    )
    {
        var delimiters = new Stack<char>();
        char quote = '\0';
        bool escaped = false;
        foreach (char character in expression)
        {
            if (quote != '\0')
            {
                if (escaped) escaped = false;
                else if (character == '\\') escaped = true;
                else if (character == quote) quote = '\0';
                continue;
            }
            if (character is '\'' or '"') quote = character;
            else if (character is '(' or '[') delimiters.Push(character);
            else if (character is ')' or ']')
            {
                char expected = character == ')' ? '(' : '[';
                if (delimiters.Count == 0 || delimiters.Pop() != expected)
                {
                    errors.Add($"Skill {skillId} level_description_template expression has mismatched delimiters.");
                    return;
                }
            }
            else if (char.IsControl(character) && !char.IsWhiteSpace(character))
            {
                errors.Add($"Skill {skillId} level_description_template expression contains a control character.");
                return;
            }
        }
        if (quote != '\0' || delimiters.Count != 0)
            errors.Add($"Skill {skillId} level_description_template expression has an unclosed quote or delimiter.");
    }
}
