using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed class PromotionTagRequirementProgress
{
    public TagRequirementDefinition Requirement { get; }
    public int CurrentCount { get; }
    public int ProjectedCount { get; }
    public int Deficit => Math.Max(0, Requirement.Count - ProjectedCount);

    internal PromotionTagRequirementProgress(TagRequirementDefinition requirement, int current, int projected)
    {
        Requirement = requirement;
        CurrentCount = current;
        ProjectedCount = projected;
    }
}

public sealed class PromotionRequirementProgress
{
    public int TargetRank { get; }
    public StringName TriggerSkillId { get; }
    public int TriggerLevel { get; }
    public int TriggerMilestoneLevel { get; }
    public bool TriggerReady { get; }
    public IReadOnlyList<PromotionTagRequirementProgress> TagRequirements { get; }

    internal PromotionRequirementProgress(int rank, StringName triggerId, int level, int milestone,
        bool ready, IEnumerable<PromotionTagRequirementProgress> requirements)
    {
        TargetRank = rank;
        TriggerSkillId = triggerId;
        TriggerLevel = level;
        TriggerMilestoneLevel = milestone;
        TriggerReady = ready;
        TagRequirements = Array.AsReadOnly(requirements.ToArray());
    }
}
