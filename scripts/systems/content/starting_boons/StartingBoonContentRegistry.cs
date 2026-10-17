using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Godot;

internal sealed class StartingBoonContentRegistry : IDisposable
{
    private readonly IContentJsonSourceReader _sourceReader;
    private readonly string _configDirectoryPath;
    private readonly Dictionary<StringName, StartingBoonDefinition> _definitions = new();
    private readonly List<string> _loadValidationErrors = new();
    private bool _disposed;

    internal StartingBoonContentRegistry(
        string configDirectoryPath = StartingBoonJsonDomain.ProductionDirectory,
        IContentJsonSourceReader sourceReader = null
    )
    {
        if (string.IsNullOrWhiteSpace(configDirectoryPath))
            throw new ArgumentException(
                "Starting-boon config directory must be non-empty.",
                nameof(configDirectoryPath)
            );
        _configDirectoryPath = configDirectoryPath.TrimEnd('/');
        _sourceReader = sourceReader ?? new GodotContentJsonSourceReader();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _definitions.Clear();
        _loadValidationErrors.Clear();
        GC.SuppressFinalize(this);
    }

    internal void Rebuild()
    {
        ThrowIfDisposed();
        _definitions.Clear();
        _loadValidationErrors.Clear();
        ContentImportBatch<StartingBoonJsonDto> batch = StartingBoonJsonDomain
            .CreateDescriptor(_configDirectoryPath, _sourceReader)
            .Import();
        foreach (ContentJsonDiagnostic diagnostic in batch.Diagnostics)
        {
            _loadValidationErrors.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        if (batch.HasErrors)
            return;

        foreach (ContentImportEntry<StartingBoonJsonDto> entry in batch.Entries)
        {
            StartingBoonDefinition definition = StartingBoonDefinitionProjector.Project(
                entry.Import
            );
            if (!_definitions.TryAdd(definition.Id, definition))
            {
                _loadValidationErrors.Add(
                    $"Duplicate starting-boon boon_id {definition.Id} at {entry.Context.SourceLabel}."
                );
            }
        }
    }

    internal IReadOnlyDictionary<StringName, StartingBoonDefinition> GetDefinitionsTyped()
    {
        ThrowIfDisposed();
        return new ReadOnlyDictionary<StringName, StartingBoonDefinition>(
            new Dictionary<StringName, StartingBoonDefinition>(_definitions)
        );
    }

    internal IReadOnlyList<string> ValidateTyped(
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, TraitDefinition> traits,
        IReadOnlyDictionary<StringName, RaceDefinition> races
    )
    {
        ThrowIfDisposed();
        var errors = new List<string>(_loadValidationErrors);
        if (_definitions.Count == 0 && _loadValidationErrors.Count == 0)
            errors.Add("Starting-boon content must define at least one reward.");
        foreach (
            StartingBoonDefinition definition in _definitions.Values.OrderBy(
                value => value.Id.ToString(),
                StringComparer.Ordinal
            )
        )
        {
            string owner = $"Starting boon {definition.Id}";
            if (races == null || !races.ContainsKey(definition.RaceId))
                errors.Add($"{owner} references missing race {definition.RaceId}.");

            switch (definition.RewardKind)
            {
                case StartingBoonRewardKind.Trait:
                    ValidateTraitReward(errors, owner, definition, traits);
                    break;
                case StartingBoonRewardKind.Skill:
                    ValidateSkillReward(errors, owner, definition, skills, items);
                    break;
                case StartingBoonRewardKind.Equipment:
                    ValidateEquipmentReward(errors, owner, definition, items);
                    break;
                case StartingBoonRewardKind.Gold:
                    break;
                default:
                    errors.Add($"{owner} has unsupported reward kind {definition.RewardKind}.");
                    break;
            }
        }

        foreach (
            IGrouping<StringName, StartingBoonDefinition> raceGroup in _definitions.Values.GroupBy(
                definition => definition.RaceId
            )
        )
        {
            foreach (StringName tierId in StartingBoonRules.TierIds)
            {
                int count = raceGroup.Count(definition => definition.TierId == tierId);
                if (count != StartingBoonRules.CandidatesPerTier)
                {
                    errors.Add(
                        $"Starting-boon race {raceGroup.Key} tier {tierId} must contain exactly {StartingBoonRules.CandidatesPerTier} rewards, found {count}."
                    );
                }
            }
        }
        return new ReadOnlyCollection<string>(errors);
    }

    private static void ValidateTraitReward(
        ICollection<string> errors,
        string owner,
        StartingBoonDefinition definition,
        IReadOnlyDictionary<StringName, TraitDefinition> traits
    )
    {
        StringName expectedTraitId = new(definition.Id.ToString() + "_trait");
        if (definition.RewardId != expectedTraitId)
            errors.Add($"{owner} trait reward must use matching ID {expectedTraitId}.");
        if (
            traits == null
            || !traits.TryGetValue(definition.RewardId, out TraitDefinition trait)
        )
        {
            errors.Add($"{owner} references missing trait {definition.RewardId}.");
            return;
        }
        if (!trait.IsSourceKindAllowed(TraitSourceKind.Character))
            errors.Add($"{owner} trait {definition.RewardId} must allow character source.");
    }

    private static void ValidateSkillReward(
        ICollection<string> errors,
        string owner,
        StartingBoonDefinition definition,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ItemDefinition> items
    )
    {
        if (
            skills == null
            || !skills.TryGetValue(definition.RewardId, out SkillDefinition skill)
        )
        {
            errors.Add($"{owner} references missing skill {definition.RewardId}.");
        }
        else if (
            definition.SkillLevel > skill.MaxLevel
            && skill.DynamicMaxLevelStatId == ""
        )
        {
            errors.Add(
                $"{owner} skill level {definition.SkillLevel} exceeds {definition.RewardId} max level {skill.MaxLevel}."
            );
        }
        else
        {
            int auraCost = skill.CombatProfile
                ?.GetEffectiveResourceCostValues(definition.SkillLevel).AuraCost ?? 0;
            if (
                auraCost > 0
                && (
                    definition.InitialAura < auraCost
                    || definition.DailyAuraRecovery < auraCost
                )
            )
            {
                errors.Add(
                    $"{owner} aura support must cover one level-{definition.SkillLevel} cast of {definition.RewardId} (cost {auraCost}, initial {definition.InitialAura}, daily {definition.DailyAuraRecovery})."
                );
            }
        }

        if (definition.SupportWeaponId == "")
            return;
        if (
            items == null
            || !items.TryGetValue(definition.SupportWeaponId, out ItemDefinition item)
            || item == null
            || !item.IsWeapon()
            || item.GetWeaponRangeType() != "melee"
        )
        {
            errors.Add(
                $"{owner} support weapon {definition.SupportWeaponId} must be registered melee weapon equipment."
            );
        }
    }

    private static void ValidateEquipmentReward(
        ICollection<string> errors,
        string owner,
        StartingBoonDefinition definition,
        IReadOnlyDictionary<StringName, ItemDefinition> items
    )
    {
        if (
            items == null
            || !items.TryGetValue(definition.RewardId, out ItemDefinition item)
            || item == null
            || !item.IsEquipment()
            || item.IsStackable
        )
        {
            errors.Add(
                $"{owner} reward {definition.RewardId} must be registered non-stackable equipment."
            );
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
