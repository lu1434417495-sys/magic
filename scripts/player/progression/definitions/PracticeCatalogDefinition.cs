// scripts/player/progression/definitions/PracticeCatalogDefinition.cs
#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal enum PracticeStageBasis
{
    Age,
    Growth,
}

internal sealed class PracticeMethodDefinition
{
    internal PracticeMethodDefinition(
        StringName skillId,
        UnitBaseAttributeKind primaryAttribute,
        UnitBaseAttributeKind? secondaryAttribute,
        int velocityPercent,
        int recoveryPercent,
        int[] unlockLevels,
        StringName[] defaultSlotAffixIds
    )
    {
        SkillId = skillId;
        PrimaryAttribute = primaryAttribute;
        SecondaryAttribute = secondaryAttribute;
        VelocityPercent = velocityPercent;
        RecoveryPercent = recoveryPercent;
        UnlockLevels = Array.AsReadOnly((int[])unlockLevels.Clone());
        DefaultSlotAffixIds = Array.AsReadOnly((StringName[])defaultSlotAffixIds.Clone());
    }

    internal StringName SkillId { get; }
    internal UnitBaseAttributeKind PrimaryAttribute { get; }
    internal UnitBaseAttributeKind? SecondaryAttribute { get; }
    internal int VelocityPercent { get; }
    internal int RecoveryPercent { get; }
    internal IReadOnlyList<int> UnlockLevels { get; }
    internal IReadOnlyList<StringName> DefaultSlotAffixIds { get; }
}

internal sealed class PracticeStageDefinition
{
    internal PracticeStageDefinition(StringName stageId, int mpPercent, int auraPercent)
    {
        StageId = stageId;
        MpPercent = mpPercent;
        AuraPercent = auraPercent;
    }

    internal StringName StageId { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
}

internal sealed class PracticeIdentityDefinition
{
    internal PracticeIdentityDefinition(
        StringName subraceId,
        StringName raceId,
        PracticeStageBasis stageBasis,
        StringName profileId,
        int raceMpPercent,
        int raceAuraPercent,
        int mpPercent,
        int auraPercent,
        Dictionary<StringName, PracticeStageDefinition> stages
    )
    {
        SubraceId = subraceId;
        RaceId = raceId;
        StageBasis = stageBasis;
        ProfileId = profileId;
        RaceMpPercent = raceMpPercent;
        RaceAuraPercent = raceAuraPercent;
        MpPercent = mpPercent;
        AuraPercent = auraPercent;
        Stages = new ReadOnlyDictionary<StringName, PracticeStageDefinition>(
            new Dictionary<StringName, PracticeStageDefinition>(stages)
        );
    }

    internal StringName SubraceId { get; }
    internal StringName RaceId { get; }
    internal PracticeStageBasis StageBasis { get; }
    internal StringName ProfileId { get; }
    internal int RaceMpPercent { get; }
    internal int RaceAuraPercent { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
    internal IReadOnlyDictionary<StringName, PracticeStageDefinition> Stages { get; }
}

internal sealed class MonsterPracticeIdentityDefinition
{
    internal MonsterPracticeIdentityDefinition(
        StringName archetypeId,
        int mpPercent,
        int auraPercent,
        Dictionary<StringName, PracticeStageDefinition> stages
    )
    {
        ArchetypeId = archetypeId;
        MpPercent = mpPercent;
        AuraPercent = auraPercent;
        Stages = new ReadOnlyDictionary<StringName, PracticeStageDefinition>(
            new Dictionary<StringName, PracticeStageDefinition>(stages)
        );
    }

    internal StringName ArchetypeId { get; }
    internal int MpPercent { get; }
    internal int AuraPercent { get; }
    internal IReadOnlyDictionary<StringName, PracticeStageDefinition> Stages { get; }
}

internal sealed class PracticeCatalogDefinition
{
    internal PracticeCatalogDefinition(
        Dictionary<StringName, PracticeMethodDefinition> methods,
        Dictionary<StringName, PracticeIdentityDefinition> identities,
        Dictionary<StringName, MonsterPracticeIdentityDefinition> monsterIdentities,
        Dictionary<StringName, PracticeAffixDefinition> affixes,
        HarmonyResonanceDefinition harmony
    )
    {
        Methods = new ReadOnlyDictionary<StringName, PracticeMethodDefinition>(
            new Dictionary<StringName, PracticeMethodDefinition>(methods)
        );
        Identities = new ReadOnlyDictionary<StringName, PracticeIdentityDefinition>(
            new Dictionary<StringName, PracticeIdentityDefinition>(identities)
        );
        MonsterIdentities = new ReadOnlyDictionary<StringName, MonsterPracticeIdentityDefinition>(
            new Dictionary<StringName, MonsterPracticeIdentityDefinition>(monsterIdentities)
        );
        Affixes = new ReadOnlyDictionary<StringName, PracticeAffixDefinition>(
            new Dictionary<StringName, PracticeAffixDefinition>(affixes)
        );
        Harmony = harmony ?? throw new ArgumentNullException(nameof(harmony));
    }

    internal IReadOnlyDictionary<StringName, PracticeMethodDefinition> Methods { get; }
    internal IReadOnlyDictionary<StringName, PracticeIdentityDefinition> Identities { get; }
    internal IReadOnlyDictionary<StringName, MonsterPracticeIdentityDefinition> MonsterIdentities { get; }
    internal IReadOnlyDictionary<StringName, PracticeAffixDefinition> Affixes { get; }
    internal HarmonyResonanceDefinition Harmony { get; }

    internal bool TryResolveIdentityOrMonsterStage(
        StringName identityOrArchetypeId,
        StringName stageId,
        out int mpPercent,
        out int auraPercent,
        out int stageMpPercent,
        out int stageAuraPercent
    )
    {
        if (Identities.TryGetValue(identityOrArchetypeId, out PracticeIdentityDefinition? identity)
            && identity.Stages.TryGetValue(stageId, out PracticeStageDefinition? identityStage))
        {
            mpPercent = identity.MpPercent;
            auraPercent = identity.AuraPercent;
            stageMpPercent = identityStage.MpPercent;
            stageAuraPercent = identityStage.AuraPercent;
            return true;
        }
        if (MonsterIdentities.TryGetValue(identityOrArchetypeId, out MonsterPracticeIdentityDefinition? monster)
            && monster.Stages.TryGetValue(stageId, out PracticeStageDefinition? monsterStage))
        {
            mpPercent = monster.MpPercent;
            auraPercent = monster.AuraPercent;
            stageMpPercent = monsterStage.MpPercent;
            stageAuraPercent = monsterStage.AuraPercent;
            return true;
        }
        mpPercent = auraPercent = stageMpPercent = stageAuraPercent = 0;
        return false;
    }
}
