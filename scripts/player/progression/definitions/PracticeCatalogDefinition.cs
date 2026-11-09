using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

internal enum PracticeStageBasis { Age, Growth }

internal sealed class PracticeMethodDefinition
{
    internal PracticeMethodDefinition(StringName skillId, UnitBaseAttributeKind mainAttribute,
        int[] capacityPercent, int[] speedPercent, int recoveryPercent)
    {
        SkillId = skillId; MainAttribute = mainAttribute;
        CapacityPercent = Array.AsReadOnly((int[])capacityPercent.Clone());
        SpeedPercent = Array.AsReadOnly((int[])speedPercent.Clone());
        RecoveryPercent = recoveryPercent;
    }
    internal StringName SkillId { get; }
    internal UnitBaseAttributeKind MainAttribute { get; }
    internal IReadOnlyList<int> CapacityPercent { get; }
    internal IReadOnlyList<int> SpeedPercent { get; }
    internal int RecoveryPercent { get; }
}

internal sealed class PracticeStageDefinition
{
    internal PracticeStageDefinition(StringName stageId, int mpPercent, int auraPercent)
    { StageId = stageId; MpPercent = mpPercent; AuraPercent = auraPercent; }
    internal StringName StageId { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
}

internal sealed class PracticeIdentityDefinition
{
    internal PracticeIdentityDefinition(StringName subraceId, StringName raceId, PracticeStageBasis stageBasis,
        StringName profileId, int mpPercent, int auraPercent, Dictionary<StringName, PracticeStageDefinition> stages)
    {
        SubraceId = subraceId; RaceId = raceId; StageBasis = stageBasis; ProfileId = profileId;
        MpPercent = mpPercent; AuraPercent = auraPercent;
        Stages = new ReadOnlyDictionary<StringName, PracticeStageDefinition>(new Dictionary<StringName, PracticeStageDefinition>(stages));
    }
    internal StringName SubraceId { get; }
    internal StringName RaceId { get; }
    internal PracticeStageBasis StageBasis { get; }
    internal StringName ProfileId { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
    internal IReadOnlyDictionary<StringName, PracticeStageDefinition> Stages { get; }
}

internal sealed class PracticeCatalogDefinition
{
    internal PracticeCatalogDefinition(Dictionary<StringName, PracticeMethodDefinition> methods,
        Dictionary<StringName, PracticeIdentityDefinition> identities)
    {
        Methods = new ReadOnlyDictionary<StringName, PracticeMethodDefinition>(new Dictionary<StringName, PracticeMethodDefinition>(methods));
        Identities = new ReadOnlyDictionary<StringName, PracticeIdentityDefinition>(new Dictionary<StringName, PracticeIdentityDefinition>(identities));
    }
    internal IReadOnlyDictionary<StringName, PracticeMethodDefinition> Methods { get; }
    internal IReadOnlyDictionary<StringName, PracticeIdentityDefinition> Identities { get; }
}
