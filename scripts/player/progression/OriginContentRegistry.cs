using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed class OriginContentRegistry : IdentityContentRegistryBase
{
    private const string OriginJsonDirectory = ProfessionIdentityJsonDomains.OriginDirectory;

    private readonly Dictionary<StringName, OriginDefinition> _originDefs = new();
    private readonly IContentJsonSourceReader _jsonSourceReader;

    internal OriginContentRegistry(bool loadDefaultContent = true)
        : this(new GodotContentJsonSourceReader(), loadDefaultContent) { }

    internal OriginContentRegistry(
        IContentJsonSourceReader jsonSourceReader,
        bool loadDefaultContent = true
    )
        : base()
    {
        _jsonSourceReader = jsonSourceReader
            ?? throw new System.ArgumentNullException(nameof(jsonSourceReader));
        _registry_label = "OriginContentRegistry";
        if (loadDefaultContent)
            Rebuild();
    }

    public void Rebuild() => LoadFromDirectory(OriginJsonDirectory);

    public void LoadFromDirectory(string directoryPath) =>
        LoadFromDirectories(new Godot.Collections.Array<string> { directoryPath });

    public void LoadFromDirectories(Godot.Collections.Array<string> directoryPaths)
    {
        _originDefs.Clear();
        _validation_errors.Clear();

        foreach (string directoryPath in directoryPaths)
            ImportDirectory(directoryPath);

        foreach (string error in CollectValidationErrors())
            _validation_errors.Add(error);
    }

    public IReadOnlyDictionary<StringName, OriginDefinition> GetOriginDefsTyped() =>
        _snapshot_definitions(_originDefs);

    protected override void ClearRegistryData() => _originDefs.Clear();

    private void ImportDirectory(string directoryPath)
    {
        ContentImportBatch<OriginImportModel> batch = ProfessionIdentityJsonImport
            .CreateOriginDescriptor(directoryPath, _jsonSourceReader)
            .Import();
        foreach (ContentJsonDiagnostic diagnostic in batch.Diagnostics)
            _validation_errors.Add(ProfessionIdentityJsonImport.FormatDiagnostic(diagnostic));
        foreach (ContentImportEntry<OriginImportModel> entry in batch.Entries)
        {
            try
            {
                OriginDefinition definition = ProfessionIdentityDefinitionProjector.Project(
                    entry.Import
                );
                if (!_originDefs.TryAdd(definition.OriginId, definition))
                    _validation_errors.Add(
                        $"Duplicate origin_id registered: {definition.OriginId}"
                    );
            }
            catch (System.Exception exception)
                when (exception is System.IO.InvalidDataException
                    or System.InvalidOperationException)
            {
                _validation_errors.Add(
                    $"Origin JSON {entry.Context.SourceLabel} projection failed: {exception.GetType().Name}: {exception.Message}"
                );
            }
        }
    }

    private IReadOnlyList<string> CollectValidationErrors()
    {
        var errors = new List<string>();
        HashSet<StringName> baseAttributeIds = UnitBaseAttributes
            .GetBaseAttributeIdsTyped()
            .ToHashSet();

        foreach (string originKey in _sorted_registry_keys(_originDefs.Keys))
        {
            var originId = new StringName(originKey);
            OriginDefinition origin = _originDefs[originId];
            string label = $"Origin {originId}";

            _append_string_name_field_error(errors, label, "origin_id", origin.OriginId);
            _append_required_string_field_error(
                errors,
                label,
                "display_name",
                origin.DisplayName
            );
            _append_required_string_field_error(
                errors,
                label,
                "description",
                origin.Description
            );
            _append_string_name_array_errors(
                errors,
                label,
                origin.AllowedRaceIds,
                "allowed_race_ids"
            );
            if (origin.AllowedRaceIds.Count == 0)
                errors.Add($"{label}.allowed_race_ids must contain at least one race.");
            if (origin.AllowedRaceIds.Distinct().Count() != origin.AllowedRaceIds.Count)
                errors.Add($"{label}.allowed_race_ids must not contain duplicates.");

            _append_attribute_modifier_array_errors(
                errors,
                label,
                origin.AttributeModifiers,
                "attribute_modifiers"
            );
            for (int index = 0; index < origin.AttributeModifiers.Count; index++)
            {
                AttributeModifierDefinition modifier = origin.AttributeModifiers[index];
                if (modifier == null)
                    continue;
                string modifierLabel = $"{label}.attribute_modifiers[{index}]";
                if (modifier.SourceType != new StringName("origin"))
                {
                    errors.Add(
                        $"{modifierLabel}.source_type must be origin, got {modifier.SourceType}."
                    );
                }
                if (modifier.SourceId != origin.OriginId)
                {
                    errors.Add(
                        $"{modifierLabel}.source_id must match origin_id {origin.OriginId}, got {modifier.SourceId}."
                    );
                }
                if (modifier.ValuePerRank != 0)
                    errors.Add($"{modifierLabel}.value_per_rank must be 0 for an origin.");
                if (modifier.Value == 0)
                    errors.Add($"{modifierLabel}.value must be non-zero.");
            }
            _append_string_name_array_errors(errors, label, origin.TraitIds, "trait_ids");

            if (
                origin.AllowsAttributeChoice
                && origin.AttributeModifiers.Any(modifier =>
                    modifier != null && baseAttributeIds.Contains(modifier.AttributeId)
                )
            )
            {
                errors.Add(
                    $"{label}.allows_attribute_choice cannot be combined with a fixed base-attribute modifier."
                );
            }
        }

        return errors;
    }
}
