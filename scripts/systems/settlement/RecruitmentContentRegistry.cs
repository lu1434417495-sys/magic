using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Godot;

internal sealed class RecruitmentContentRegistry : IDisposable
{
    private readonly IContentJsonSourceReader _sourceReader;
    private readonly string _configDirectoryPath;
    private readonly Dictionary<StringName, RecruitmentCandidateDefinition> _definitions = new();
    private readonly List<string> _loadValidationErrors = new();
    private bool _disposed;

    internal RecruitmentContentRegistry(
        string configDirectoryPath = RecruitmentJsonDomain.ProductionDirectory,
        IContentJsonSourceReader sourceReader = null
    )
    {
        if (string.IsNullOrWhiteSpace(configDirectoryPath))
            throw new ArgumentException(
                "Recruitment config directory must be non-empty.",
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
        ContentImportBatch<RecruitmentCandidateJsonDto> batch =
            RecruitmentJsonDomain.CreateDescriptor(
                _configDirectoryPath,
                _sourceReader
            ).Import();
        foreach (ContentJsonDiagnostic diagnostic in batch.Diagnostics)
        {
            _loadValidationErrors.Add(
                $"{diagnostic.RuleId} {diagnostic.SourceLabel}{diagnostic.JsonPointer}: {diagnostic.Message}"
            );
        }
        if (batch.HasErrors)
            return;

        foreach (ContentImportEntry<RecruitmentCandidateJsonDto> entry in batch.Entries)
        {
            RecruitmentCandidateDefinition definition =
                RecruitmentDefinitionProjector.Project(entry.Import);
            if (_definitions.ContainsKey(definition.CandidateId))
            {
                _loadValidationErrors.Add(
                    $"Duplicate candidate_id {definition.CandidateId} at {entry.Context.SourceLabel}."
                );
                continue;
            }
            if (_definitions.Values.Any(value => value.MemberId == definition.MemberId))
            {
                _loadValidationErrors.Add(
                    $"Recruitment member_id {definition.MemberId} is used by more than one candidate."
                );
                continue;
            }
            _definitions.Add(definition.CandidateId, definition);
        }
    }

    internal IReadOnlyDictionary<StringName, RecruitmentCandidateDefinition>
        GetDefinitionsTyped()
    {
        ThrowIfDisposed();
        return new ReadOnlyDictionary<StringName, RecruitmentCandidateDefinition>(
            new Dictionary<StringName, RecruitmentCandidateDefinition>(_definitions)
        );
    }

    internal IReadOnlyList<string> ValidateTyped(
        IReadOnlyDictionary<StringName, WorldGenerationDefinition> worldGenerations,
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        IReadOnlyDictionary<StringName, ItemDefinition> items,
        IReadOnlyDictionary<StringName, RaceDefinition> races,
        IReadOnlyDictionary<StringName, SubraceDefinition> subraces,
        IReadOnlyDictionary<StringName, OriginDefinition> origins,
        IReadOnlyDictionary<StringName, AgeProfileDefinition> ageProfiles
    )
    {
        ThrowIfDisposed();
        var errors = new List<string>(_loadValidationErrors);
        foreach (RecruitmentCandidateDefinition definition in _definitions.Values.OrderBy(
            value => value.CandidateId.ToString(),
            StringComparer.Ordinal
        ))
        {
            string owner = $"Recruitment candidate {definition.CandidateId}";
            foreach (StringName worldGenerationId in definition.AvailableWorldGenerationIds)
            {
                if (worldGenerations == null || !worldGenerations.ContainsKey(worldGenerationId))
                    errors.Add(
                        $"{owner} references missing world generation {worldGenerationId}."
                    );
            }
            if (skills == null)
            {
                errors.Add($"{owner} cannot validate skills because the skill catalog is missing.");
            }
            else
            {
                foreach (StringName skillId in definition.SkillIds)
                {
                    if (!skills.ContainsKey(skillId))
                        errors.Add($"{owner} references missing skill {skillId}.");
                }
            }
            if (races == null || !races.ContainsKey(definition.RaceId))
                errors.Add($"{owner} references missing race {definition.RaceId}.");
            if (
                subraces == null
                || !subraces.TryGetValue(
                    definition.SubraceId,
                    out SubraceDefinition subrace
                )
                || subrace.ParentRaceId != definition.RaceId
            )
            {
                errors.Add(
                    $"{owner} references subrace {definition.SubraceId} outside race {definition.RaceId}."
                );
            }
            if (
                origins == null
                || !origins.TryGetValue(definition.OriginId, out OriginDefinition origin)
                || !origin.AllowedRaceIds.Contains(definition.RaceId)
            )
            {
                errors.Add(
                    $"{owner} references origin {definition.OriginId} outside race {definition.RaceId}."
                );
            }
            if (ageProfiles == null || !ageProfiles.ContainsKey(definition.AgeProfileId))
                errors.Add(
                    $"{owner} references missing age profile {definition.AgeProfileId}."
                );

            var occupiedSlots = new HashSet<StringName>();
            foreach (RecruitmentEquipmentDefinition equipment in definition.Equipment)
            {
                if (
                    items == null
                    || !items.TryGetValue(equipment.ItemId, out ItemDefinition item)
                    || item == null
                    || !item.IsEquipment()
                    || item.IsStackable
                )
                {
                    errors.Add(
                        $"{owner} equipment {equipment.ItemId} must be registered non-stackable equipment."
                    );
                    continue;
                }
                if (
                    !EquipmentRules.IsValidSlot(equipment.SlotId)
                    || !item.GetEquipmentSlotIdsTyped().Contains(equipment.SlotId)
                )
                {
                    errors.Add(
                        $"{owner} cannot equip {equipment.ItemId} in slot {equipment.SlotId}."
                    );
                    continue;
                }
                foreach (
                    StringName occupiedSlot in item.GetFinalOccupiedSlotIdsTyped(
                        equipment.SlotId
                    )
                )
                {
                    if (!occupiedSlots.Add(occupiedSlot))
                    {
                        errors.Add(
                            $"{owner} loadout overlaps equipment slot {occupiedSlot}."
                        );
                    }
                }
            }
        }
        return new ReadOnlyCollection<string>(errors);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
