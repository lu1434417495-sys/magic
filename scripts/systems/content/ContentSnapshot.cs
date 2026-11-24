using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;

/// <summary>
/// Process-scoped, immutable projection of authored JSON content. Runtime owners may
/// borrow this graph, but they never receive mutable import registries or engine assets.
/// </summary>
internal sealed class ContentSnapshot
{
    internal ContentSnapshot(
        long epoch,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        IReadOnlyDictionary<StringName, ProfessionDefinition> professions,
        IReadOnlyDictionary<StringName, AchievementDefinition> achievements,
        IReadOnlyDictionary<StringName, QuestDefinition> quests,
        IReadOnlyDictionary<StringName, RaceDefinition> races,
        IReadOnlyDictionary<StringName, SubraceDefinition> subraces,
        IReadOnlyDictionary<StringName, AgeProfileDefinition> ageProfiles,
        IReadOnlyDictionary<StringName, BloodlineDefinition> bloodlines,
        IReadOnlyDictionary<StringName, BloodlineStageDefinition> bloodlineStages,
        IReadOnlyDictionary<StringName, AscensionDefinition> ascensions,
        IReadOnlyDictionary<StringName, AscensionStageDefinition> ascensionStages,
        IReadOnlyDictionary<StringName, StageAdvancementDefinition> stageAdvancements,
        IReadOnlyDictionary<StringName, FaithDeityDefinition> faithDeities,
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierProfiles,
        IReadOnlyDictionary<StringName, ContingencySetupTemplateDefinition> contingencyTemplates,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSets,
        IReadOnlyDictionary<StringName, RecipeDefinition> recipes,
        IReadOnlyDictionary<StringName, EquipmentAbilityContentPackDefinition> equipmentAbilityPacks,
        IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> equipmentAbilityBindings,
        IReadOnlyDictionary<StringName, WorldPresetDefinition> worldPresets,
        IReadOnlyDictionary<StringName, WorldGenerationDefinition> worldGenerations,
        IBattleSpecialProfileView battleSpecialProfiles,
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> enemyTemplates = null,
        IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> enemyBrains = null,
        IReadOnlyDictionary<StringName, WildEncounterRosterDefinition> encounterRosters = null,
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> battleEncounters = null,
        IReadOnlyDictionary<StringName, BattleSimProfileDefinition> battleSimProfiles = null,
        GameplayConfigurationDefinition gameplayConfiguration = null,
        IReadOnlyDictionary<StringName, OriginDefinition> origins = null,
        IReadOnlyDictionary<StringName, RacialGrowthProfileDefinition> racialGrowthProfiles = null,
        IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> recruitmentCandidates = null,
        IReadOnlyDictionary<StringName, StartingBoonDefinition> startingBoons = null,
        PracticeCatalogDefinition practice = null
    )
    {
        if (epoch <= 0)
            throw new ArgumentOutOfRangeException(nameof(epoch), epoch, "Snapshot epoch must be positive.");

        Epoch = epoch;
        Skills = Freeze(skills);
        Traits = Freeze(traits);
        Professions = Freeze(professions);
        Achievements = Freeze(achievements);
        Quests = Freeze(quests);
        RecruitmentCandidates = Freeze(recruitmentCandidates);
        StartingBoons = Freeze(startingBoons);
        Practice = practice;
        Races = Freeze(races);
        Subraces = Freeze(subraces);
        Origins = Freeze(origins);
        RacialGrowthProfiles = Freeze(racialGrowthProfiles);
        AgeProfiles = Freeze(ageProfiles);
        Bloodlines = Freeze(bloodlines);
        BloodlineStages = Freeze(bloodlineStages);
        Ascensions = Freeze(ascensions);
        AscensionStages = Freeze(ascensionStages);
        StageAdvancements = Freeze(stageAdvancements);
        IdentityCatalog = new ProgressionIdentityCatalogData(
            Races,
            Subraces,
            AgeProfiles,
            Bloodlines,
            BloodlineStages,
            Ascensions,
            AscensionStages,
            StageAdvancements,
            Origins,
            RacialGrowthProfiles,
            Traits
        );
        FaithDeities = Freeze(faithDeities);
        BarrierProfiles = Freeze(barrierProfiles);
        ContingencyTemplates = Freeze(contingencyTemplates);
        Items = Freeze(items);
        GearSets = Freeze(gearSets);
        WorldUniqueGearSetIds = WorldUniqueEquipmentContentRules.CollectWorldUniqueGearSetIds(
            GearSets,
            Items
        );
        Recipes = Freeze(recipes);
        EquipmentAbilityPacks = Freeze(equipmentAbilityPacks);
        EquipmentAbilityBindings = Freeze(equipmentAbilityBindings);
        WorldPresets = Freeze(worldPresets);
        WorldGenerations = Freeze(worldGenerations);
        BattleSpecialProfiles = battleSpecialProfiles ?? BattleSpecialProfileRuntimeView.Empty;
        EnemyTemplates = Freeze(enemyTemplates);
        EnemyBrains = Freeze(enemyBrains);
        EncounterRosters = Freeze(encounterRosters);
        BattleEncounters = Freeze(battleEncounters);
        BattleSimProfiles = Freeze(battleSimProfiles);
        GameplayConfiguration = gameplayConfiguration;
    }

    internal long Epoch { get; }
    internal IReadOnlyDictionary<StringName, SkillDefinition> Skills { get; }
    internal IReadOnlyDictionary<StringName, TraitDefinition> Traits { get; }
    internal IReadOnlyDictionary<StringName, ProfessionDefinition> Professions { get; }
    internal IReadOnlyDictionary<StringName, AchievementDefinition> Achievements { get; }
    internal IReadOnlyDictionary<StringName, QuestDefinition> Quests { get; }
    internal IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition> RecruitmentCandidates { get; }
    internal IReadOnlyDictionary<StringName, StartingBoonDefinition> StartingBoons { get; }
    internal PracticeCatalogDefinition Practice { get; }
    internal IReadOnlyDictionary<StringName, RaceDefinition> Races { get; }
    internal IReadOnlyDictionary<StringName, SubraceDefinition> Subraces { get; }
    internal IReadOnlyDictionary<StringName, OriginDefinition> Origins { get; }
    internal IReadOnlyDictionary<StringName, RacialGrowthProfileDefinition> RacialGrowthProfiles { get; }
    internal IReadOnlyDictionary<StringName, AgeProfileDefinition> AgeProfiles { get; }
    internal IReadOnlyDictionary<StringName, BloodlineDefinition> Bloodlines { get; }
    internal IReadOnlyDictionary<StringName, BloodlineStageDefinition> BloodlineStages { get; }
    internal IReadOnlyDictionary<StringName, AscensionDefinition> Ascensions { get; }
    internal IReadOnlyDictionary<StringName, AscensionStageDefinition> AscensionStages { get; }
    internal IReadOnlyDictionary<StringName, StageAdvancementDefinition> StageAdvancements { get; }
    internal ProgressionIdentityCatalogData IdentityCatalog { get; }
    internal IReadOnlyDictionary<StringName, FaithDeityDefinition> FaithDeities { get; }
    internal IReadOnlyDictionary<StringName, BarrierProfileDefinition> BarrierProfiles { get; }
    internal IReadOnlyDictionary<StringName, ContingencySetupTemplateDefinition> ContingencyTemplates { get; }
    internal IReadOnlyDictionary<StringName, ItemDefinition> Items { get; }
    internal IReadOnlyDictionary<StringName, GearSetDefinition> GearSets { get; }
    internal IReadOnlyList<StringName> WorldUniqueGearSetIds { get; }
    internal IReadOnlyDictionary<StringName, RecipeDefinition> Recipes { get; }
    internal IReadOnlyDictionary<StringName, EquipmentAbilityContentPackDefinition> EquipmentAbilityPacks { get; }
    internal IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition> EquipmentAbilityBindings { get; }
    internal IReadOnlyDictionary<StringName, WorldPresetDefinition> WorldPresets { get; }
    internal IReadOnlyDictionary<StringName, WorldGenerationDefinition> WorldGenerations { get; }
    internal IBattleSpecialProfileView BattleSpecialProfiles { get; }
    internal IReadOnlyDictionary<StringName, EnemyTemplateDefinition> EnemyTemplates { get; }
    internal IReadOnlyDictionary<StringName, EnemyAiBrainDefinition> EnemyBrains { get; }
    internal IReadOnlyDictionary<StringName, WildEncounterRosterDefinition> EncounterRosters { get; }
    internal IReadOnlyDictionary<StringName, BattleEncounterDefinition> BattleEncounters { get; }
    internal IReadOnlyDictionary<StringName, BattleSimProfileDefinition> BattleSimProfiles { get; }
    internal GameplayConfigurationDefinition GameplayConfiguration { get; }

    private static IReadOnlyDictionary<TKey, TValue> Freeze<TKey, TValue>(
        IReadOnlyDictionary<TKey, TValue> source,
        IEqualityComparer<TKey> comparer = null
    )
        where TValue : class
    {
        var copy = comparer == null
            ? new Dictionary<TKey, TValue>()
            : new Dictionary<TKey, TValue>(comparer);
        if (source != null)
        {
            foreach ((TKey key, TValue value) in source)
            {
                if (key == null || value == null)
                    throw new ArgumentException("Snapshot dictionaries cannot contain null keys or values.", nameof(source));
                copy.Add(key, value);
            }
        }
        return new ReadOnlyDictionary<TKey, TValue>(copy);
    }
}
