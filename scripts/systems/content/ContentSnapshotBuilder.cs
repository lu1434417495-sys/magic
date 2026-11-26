using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Godot;

internal sealed class ContentSnapshotBuilder
{
    internal ContentSnapshot Build(long epoch)
    {
        if (epoch <= 0)
            throw new ArgumentOutOfRangeException(nameof(epoch), epoch, "Snapshot epoch must be positive.");

        var gameplayConfiguration = new GameplayConfigurationContentRegistry();
        gameplayConfiguration.Rebuild();
        ThrowIfInvalid(gameplayConfiguration.GetValidationErrors());
        GameplayConfigurationDefinition gameplayConfigurationDefinition =
            gameplayConfiguration.GetDefinition();

        using var progression = new ProgressionContentRegistry(loadDefaultContent: false);
        progression.RebuildWithAchievements(gameplayConfigurationDefinition.Achievements);
        // Diagnose the producing import before dependent enemy/quest projections report
        // hundreds of missing references from a rejected progression graph.
        ThrowIfInvalid(progression.ValidateTyped());
        using var barrier = new BarrierContentRegistry();
        using var items = new ItemContentRegistry();
        using var gearSets = new GearSetContentRegistry();
        using var recipes = new RecipeContentRegistry();
        using var specialProfiles = new BattleSpecialProfileRegistry();
        using var enemies = new EnemyContentRegistry(loadDefaultContent: false);
        using var battleEncounters = new BattleEncounterContentRegistry();
        using var recruitment = new RecruitmentContentRegistry();
        using var startingBoons = new StartingBoonContentRegistry();
        var faith = new FaithContentRegistry();

        items.Rebuild();
        gearSets.Rebuild();
        recipes.Setup(items.GetItemDefsTyped());
        faith.Rebuild();
        recruitment.Rebuild();
        startingBoons.Rebuild();
        specialProfiles.Rebuild(progression.GetSkillDefinitionsTyped());

        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions =
            progression.GetSkillDefinitionsTyped();
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefinitions =
            progression.GetTraitDefsTyped();
        IReadOnlyDictionary<StringName, BarrierProfileDefinition> barrierDefinitions =
            barrier.GetProfileDefsTyped();
        var itemDefinitionIndex = new Dictionary<StringName, ItemDefinition>(
            items.GetItemDefsTyped()
        );
        foreach (
            (StringName itemId, ItemDefinition definition) in SkillBookItemFactory
                .BuildGeneratedItemDefinitions(skillDefinitions, itemDefinitionIndex)
        )
        {
            itemDefinitionIndex[itemId] = definition;
        }
        IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
            new ReadOnlyDictionary<StringName, ItemDefinition>(itemDefinitionIndex);
        IReadOnlyDictionary<StringName, GearSetDefinition> gearSetDefinitions =
            gearSets.GetDefinitionsTyped();
        var practice = new PracticeContentRegistry();
        practice.Rebuild(skillDefinitions, progression.GetIdentityCatalogTyped());
        ThrowIfInvalid(practice.GetValidationErrors());
        enemies.Rebuild(
            new EnemyContentValidationContext(
                itemDefinitions,
                skillDefinitions,
                gameplayConfigurationDefinition.BattleSkillRoles.BasicAttackSkillId,
                practice.GetDefinition()
            )
        );
        EnemyContentDefinitionGraph enemyDefinitions = enemies.ProjectDefinitions(
            itemDefinitions
        );
        battleEncounters.Rebuild(
            enemyDefinitions.EncounterRosters,
            enemyDefinitions.EnemyTemplates
        );
        IReadOnlyList<string> battleEncounterValidationErrors =
            battleEncounters.ValidateTyped();
        IReadOnlyDictionary<StringName, BattleEncounterDefinition> battleEncounterDefinitions =
            battleEncounterValidationErrors.Count == 0
                ? battleEncounters.ProjectDefinitions()
                : new ReadOnlyDictionary<StringName, BattleEncounterDefinition>(
                    new Dictionary<StringName, BattleEncounterDefinition>()
                );
        var battleSimProfiles = new BattleSimProfileContentRegistry();
        battleSimProfiles.Rebuild();
        IReadOnlyDictionary<StringName, BattleSimProfileDefinition> simulationProfileDefinitions =
            battleSimProfiles.GetDefinitions();
        var worlds = new WorldContentRegistry();
        worlds.Rebuild();
        IReadOnlyDictionary<StringName, WorldPresetDefinition> worldPresets = worlds.GetPresets();
        IReadOnlyDictionary<StringName, WorldGenerationDefinition> worldGenerations =
            worlds.GetGenerations();

        var validationErrors = new List<string>();
        AppendErrors(validationErrors, progression.ValidateTyped());
        AppendErrors(validationErrors, barrier.ValidateTyped());
        AppendErrors(validationErrors, items.ValidateTyped());
        AppendErrors(
            validationErrors,
            gearSets.ValidateTyped(
                itemDefinitions,
                traitDefinitions,
                progression.GetEquipmentAbilityBindingDefinitionsTyped()
            )
        );
        AppendErrors(validationErrors, recipes.ValidateTyped());
        AppendErrors(validationErrors, GearSetContentRegistry.ValidateTemporarySkillModeReferences(
            gearSetDefinitions, itemDefinitions, progression.GetEquipmentAbilityBindingDefinitionsTyped()));
        AppendErrors(validationErrors, BattleEquipmentResourceContentValidator.Validate(
            gearSetDefinitions, progression.GetEquipmentAbilityBindingDefinitionsTyped()));
        AppendErrors(validationErrors, faith.GetValidationErrors());
        AppendErrors(validationErrors, specialProfiles.ValidateTyped());
        AppendErrors(validationErrors, enemies.ValidateTyped());
        AppendErrors(validationErrors, battleEncounterValidationErrors);
        AppendErrors(validationErrors, battleSimProfiles.GetValidationErrors());
        AppendErrors(validationErrors, worlds.GetValidationErrors());
        AppendErrors(validationErrors, recruitment.ValidateTyped(
            worldGenerations, skillDefinitions, itemDefinitions,
            progression.GetRaceDefsTyped(), progression.GetSubraceDefsTyped(),
            progression.GetOriginDefsTyped(), progression.GetAgeProfileDefsTyped()));
        AppendErrors(validationErrors, startingBoons.ValidateTyped(
            skillDefinitions, itemDefinitions, traitDefinitions,
            progression.GetRaceDefsTyped()));
        AppendErrors(
            validationErrors,
            ItemTraitContentValidator.Validate(itemDefinitions, traitDefinitions)
        );
        AppendErrors(
            validationErrors,
            SkillBookItemContentValidator.Validate(itemDefinitions, skillDefinitions)
        );
        AppendErrors(
            validationErrors,
            PracticeAffixItemContentValidator.Validate(itemDefinitions, practice.GetDefinition())
        );
        AppendErrors(
            validationErrors,
            BarrierSkillContentValidator.Validate(skillDefinitions, barrierDefinitions)
        );
        IReadOnlySet<StringName> knownNpcInteractionIds =
            QuestContentValidator.CollectKnownNpcInteractionIds(worldGenerations);
        AppendErrors(
            validationErrors,
            QuestContentValidator.ValidateTyped(
                progression.GetQuestDefsTyped(),
                itemDefinitions,
                skillDefinitions,
                enemyDefinitions.EnemyTemplates,
                progression.GetQuestRegistrationErrorsTyped(),
                battleEncounterDefinitions,
                enemyDefinitions.EncounterRosters,
                knownNpcInteractionIds
            )
        );
        AppendErrors(validationErrors, QuestContentValidator.ValidateRacialGrowthRewards(
            progression.GetQuestDefsTyped(), progression.GetRacialGrowthProfileDefsTyped()));
        AppendErrors(validationErrors, QuestContentValidator.ValidateListingScopes(
            progression.GetQuestDefsTyped(), worldGenerations));
        AppendWorldValidationErrors(
            validationErrors,
            worldGenerations,
            battleEncounterDefinitions.Keys.ToArray()
        );
        AppendErrors(
            validationErrors,
            GameplayConfigurationCrossDomainValidator.Validate(
                gameplayConfigurationDefinition,
                skillDefinitions,
                itemDefinitions,
                enemyDefinitions.EnemyBrains,
                progression.GetRaceDefsTyped(),
                progression.GetSubraceDefsTyped(),
                progression.GetAgeProfileDefsTyped()
            )
        );
        AppendErrors(
            validationErrors,
            ContingencyTemplateCrossDomainValidator.Validate(
                progression.GetContingencySetupTemplatesTyped(),
                itemDefinitions
            )
        );
        ThrowIfInvalid(validationErrors);

        return new ContentSnapshot(
            epoch,
            skillDefinitions,
            traitDefinitions,
            progression.GetProfessionDefsTyped(),
            progression.GetAchievementDefsTyped(),
            progression.GetQuestDefsTyped(),
            progression.GetRaceDefsTyped(),
            progression.GetSubraceDefsTyped(),
            progression.GetAgeProfileDefsTyped(),
            progression.GetBloodlineDefsTyped(),
            progression.GetBloodlineStageDefsTyped(),
            progression.GetAscensionDefsTyped(),
            progression.GetAscensionStageDefsTyped(),
            progression.GetStageAdvancementDefsTyped(),
            faith.GetFaithDeityDefsTyped(),
            barrierDefinitions,
            progression.GetContingencySetupTemplatesTyped(),
            itemDefinitions,
            gearSetDefinitions,
            recipes.GetRecipeDefsTyped(),
            progression.GetEquipmentAbilityPackDefinitionsTyped(),
            progression.GetEquipmentAbilityBindingDefinitionsTyped(),
            worldPresets,
            worldGenerations,
            specialProfiles.BuildRuntimeProfileView(),
            enemyDefinitions.EnemyTemplates,
            enemyDefinitions.EnemyBrains,
            enemyDefinitions.EncounterRosters,
            battleEncounterDefinitions,
            simulationProfileDefinitions,
            gameplayConfigurationDefinition,
            progression.GetOriginDefsTyped(),
            progression.GetRacialGrowthProfileDefsTyped(),
            recruitment.GetDefinitionsTyped(),
            startingBoons.GetDefinitionsTyped(),
            practice.GetDefinition()
        );
    }

    private static void AppendWorldValidationErrors(
        ICollection<string> errors,
        IReadOnlyDictionary<StringName, WorldGenerationDefinition> worldGenerations,
        IReadOnlyCollection<StringName> battleEncounterIds
    )
    {
        var validator = new WorldMapContentValidator();
        foreach ((StringName generationId, WorldGenerationDefinition definition) in worldGenerations)
        {
            AppendErrors(
                errors,
                validator.ValidateGenerationConfigTyped(
                    definition,
                    generationId.ToString(),
                    battleEncounterIds
                )
            );
        }
    }

    private static void AppendErrors(ICollection<string> target, IEnumerable<string> source)
    {
        if (source == null)
            return;
        foreach (string error in source)
        {
            if (!string.IsNullOrWhiteSpace(error))
                target.Add(error.Trim());
        }
    }

    private static void ThrowIfInvalid(IEnumerable<string> validationErrors)
    {
        string[] errors = validationErrors
            .Where(error => !string.IsNullOrWhiteSpace(error))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(error => error, StringComparer.Ordinal)
            .ToArray();
        if (errors.Length == 0)
            return;
        throw new InvalidDataException(
            $"Process content validation failed with {errors.Length} error(s):\n"
                + string.Join("\n", errors)
        );
    }

}
