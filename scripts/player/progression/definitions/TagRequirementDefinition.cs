using System;
using Godot;

internal enum TagRequirementLearnSourceFilter
{
    Unknown = 0,
    Any,
    Book,
}

public sealed class TagRequirementDefinition
{
    private static readonly StringName OriginFilterAny = "any";
    private static readonly StringName OriginFilterUnmergedOnly = "unmerged_only";
    private static readonly StringName OriginFilterMergedOnly = "merged_only";
    private static readonly StringName SelectionRoleAssignedCore = "assigned_core";
    private static readonly StringName SelectionRoleQualifier = "qualifier";

    public TagRequirementDefinition(
        StringName tag,
        int count,
        StringName skillState,
        StringName originFilter,
        StringName selectionRole,
        StringName learnSourceFilter = default,
        bool requirePreviousProfessionPromotion = false,
        int minSkillLevel = 0
    )
    {
        Tag = tag;
        Count = count;
        SkillState = skillState;
        OriginFilter = originFilter;
        SelectionRole = selectionRole;
        LearnSourceFilter = learnSourceFilter ?? new StringName("any");
        RequirePreviousProfessionPromotion = requirePreviousProfessionPromotion;
        MinSkillLevel = minSkillLevel;
    }

    public StringName Tag { get; }
    public int Count { get; }
    public StringName SkillState { get; }
    public StringName OriginFilter { get; }
    public StringName SelectionRole { get; }
    public StringName LearnSourceFilter { get; }
    public bool RequirePreviousProfessionPromotion { get; }
    public int MinSkillLevel { get; }

    internal TagRequirementLearnSourceFilter LearnSourceFilterKind => TagRequirement.ToLearnSourceFilter(LearnSourceFilter);

    internal TagRequirementSkillState SkillStateKind => ToSkillState(SkillState);
    internal TagRequirementOriginFilter OriginFilterKind => ToOriginFilter(OriginFilter);
    internal TagRequirementSelectionRole SelectionRoleKind => ToSelectionRole(SelectionRole);

    internal static TagRequirementDefinition FromDiagnosticFixture(TagRequirement source, string path)
    {
        ArgumentNullException.ThrowIfNull(source);
        ProgressionDefinitionProjection.RequireKnown(
            source.SkillStateKind != TagRequirementSkillState.Unknown,
            $"{path}.skill_state",
            source.skill_state
        );
        ProgressionDefinitionProjection.RequireKnown(
            source.OriginFilterKind != TagRequirementOriginFilter.Unknown,
            $"{path}.origin_filter",
            source.origin_filter
        );
        ProgressionDefinitionProjection.RequireKnown(
            source.SelectionRoleKind != TagRequirementSelectionRole.Unknown,
            $"{path}.selection_role",
            source.selection_role
        );
        ProgressionDefinitionProjection.RequireKnown(
            source.LearnSourceFilterKind != TagRequirementLearnSourceFilter.Unknown,
            $"{path}.learn_source_filter",
            source.learn_source_filter
        );
        return new TagRequirementDefinition(
            source.tag,
            source.count,
            source.skill_state,
            source.origin_filter,
            source.selection_role,
            source.learn_source_filter,
            source.require_previous_profession_promotion,
            source.min_skill_level
        );
    }

    private static TagRequirementSkillState ToSkillState(StringName value) => TagRequirement.ToSkillState(value);

    private static TagRequirementOriginFilter ToOriginFilter(StringName value)
    {
        if (value == OriginFilterAny)
            return TagRequirementOriginFilter.Any;
        if (value == OriginFilterUnmergedOnly)
            return TagRequirementOriginFilter.UnmergedOnly;
        if (value == OriginFilterMergedOnly)
            return TagRequirementOriginFilter.MergedOnly;
        return TagRequirementOriginFilter.Unknown;
    }

    private static TagRequirementSelectionRole ToSelectionRole(StringName value)
    {
        if (value == SelectionRoleAssignedCore)
            return TagRequirementSelectionRole.AssignedCore;
        if (value == SelectionRoleQualifier)
            return TagRequirementSelectionRole.Qualifier;
        return TagRequirementSelectionRole.Unknown;
    }
}
