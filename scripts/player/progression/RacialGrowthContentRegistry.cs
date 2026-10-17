using System.Collections.Generic;
using Godot;

public sealed class RacialGrowthContentRegistry : IdentityContentRegistryBase
{
    private const string ConfigDirectory =
        ProfessionIdentityJsonDomains.RacialGrowthProfileDirectory;

    private readonly Dictionary<StringName, RacialGrowthProfileDefinition> _definitions = new();
    private readonly IContentJsonSourceReader _jsonSourceReader;

    internal RacialGrowthContentRegistry(bool loadDefaultContent = true)
        : this(new GodotContentJsonSourceReader(), loadDefaultContent) { }

    internal RacialGrowthContentRegistry(
        IContentJsonSourceReader jsonSourceReader,
        bool loadDefaultContent = true
    )
        : base()
    {
        _jsonSourceReader = jsonSourceReader
            ?? throw new System.ArgumentNullException(nameof(jsonSourceReader));
        _registry_label = "RacialGrowthContentRegistry";
        if (loadDefaultContent)
            Rebuild();
    }

    public void Rebuild() => LoadFromDirectory(ConfigDirectory);

    public void LoadFromDirectory(string directoryPath)
    {
        _definitions.Clear();
        _validation_errors.Clear();

        ContentImportBatch<RacialGrowthProfileImportModel> batch =
            ProfessionIdentityJsonImport
                .CreateRacialGrowthProfileDescriptor(directoryPath, _jsonSourceReader)
                .Import();
        foreach (ContentJsonDiagnostic diagnostic in batch.Diagnostics)
            _validation_errors.Add(ProfessionIdentityJsonImport.FormatDiagnostic(diagnostic));
        foreach (ContentImportEntry<RacialGrowthProfileImportModel> entry in batch.Entries)
        {
            try
            {
                RacialGrowthProfileDefinition definition =
                    ProfessionIdentityDefinitionProjector.Project(entry.Import);
                if (!_definitions.TryAdd(definition.ProfileId, definition))
                    _validation_errors.Add(
                        $"Duplicate racial growth profile_id registered: {definition.ProfileId}"
                    );
            }
            catch (System.Exception exception)
                when (exception is System.IO.InvalidDataException
                    or System.InvalidOperationException)
            {
                _validation_errors.Add(
                    $"Racial growth JSON {entry.Context.SourceLabel} projection failed: {exception.GetType().Name}: {exception.Message}"
                );
            }
        }

        AppendDefinitionErrors();
    }

    public IReadOnlyDictionary<StringName, RacialGrowthProfileDefinition> GetDefinitionsTyped() =>
        _snapshot_definitions(_definitions);

    protected override void ClearRegistryData() => _definitions.Clear();

    private void AppendDefinitionErrors()
    {
        foreach (string profileKey in _sorted_registry_keys(_definitions.Keys))
        {
            StringName profileId = new(profileKey);
            RacialGrowthProfileDefinition profile = _definitions[profileId];
            string ownerLabel = $"RacialGrowthProfile {profileId}";
            _append_string_name_field_error(
                _validation_errors,
                ownerLabel,
                "profile_id",
                profile.ProfileId
            );
            _append_string_name_field_error(
                _validation_errors,
                ownerLabel,
                "race_id",
                profile.RaceId
            );
            if (profile.Cap <= 0)
                _validation_errors.Add($"{ownerLabel}.cap must be > 0.");
            if (profile.InitialPoints < 0 || profile.InitialPoints > profile.Cap)
                _validation_errors.Add(
                    $"{ownerLabel}.initial_points must be between 0 and cap ({profile.Cap})."
                );
            if (profile.Stages.Count == 0)
            {
                _validation_errors.Add($"{ownerLabel}.stages must not be empty.");
                continue;
            }

            var seenStageIds = new HashSet<StringName>();
            int previousMinimum = -1;
            int? previousExplicitHitDieCount = null;
            for (int index = 0; index < profile.Stages.Count; index++)
            {
                RacialGrowthStageDefinition stage = profile.Stages[index];
                string stageLabel = $"{ownerLabel}.stages[{index}]";
                _append_string_name_field_error(
                    _validation_errors,
                    stageLabel,
                    "stage_id",
                    stage.StageId
                );
                if (stage.StageId != "" && !seenStageIds.Add(stage.StageId))
                    _validation_errors.Add(
                        $"{ownerLabel} declares duplicate stage_id {stage.StageId}."
                    );
                _append_required_string_field_error(
                    _validation_errors,
                    stageLabel,
                    "display_name",
                    stage.DisplayName
                );
                if (index == 0 && stage.MinimumPoints != 0)
                    _validation_errors.Add(
                        $"{stageLabel}.minimum_points must start at 0."
                    );
                if (index > 0 && stage.MinimumPoints <= previousMinimum)
                    _validation_errors.Add(
                        $"{stageLabel}.minimum_points must be greater than {previousMinimum}."
                    );
                previousMinimum = stage.MinimumPoints;
                if (stage.RacialHitDieCount is int hitDieCount)
                {
                    if (hitDieCount <= 0)
                    {
                        _validation_errors.Add(
                            $"{stageLabel}.racial_hit_die_count must be > 0."
                        );
                    }
                    if (
                        previousExplicitHitDieCount.HasValue
                        && hitDieCount < previousExplicitHitDieCount.Value
                    )
                    {
                        _validation_errors.Add(
                            $"{stageLabel}.racial_hit_die_count must not be less than the previous explicit count {previousExplicitHitDieCount.Value}."
                        );
                    }
                    previousExplicitHitDieCount = hitDieCount;
                }
                _append_attribute_modifier_array_errors(
                    _validation_errors,
                    stageLabel,
                    stage.AttributeModifiers,
                    "attribute_modifiers"
                );
                for (
                    int modifierIndex = 0;
                    modifierIndex < stage.AttributeModifiers.Count;
                    modifierIndex++
                )
                {
                    AttributeModifierDefinition modifier = stage.AttributeModifiers[modifierIndex];
                    if (modifier == null)
                        continue;
                    string modifierLabel =
                        $"{stageLabel}.attribute_modifiers[{modifierIndex}]";
                    if (modifier.SourceType != new StringName("racial_growth"))
                    {
                        _validation_errors.Add(
                            $"{modifierLabel}.source_type must be racial_growth, got {modifier.SourceType}."
                        );
                    }
                    if (modifier.SourceId != profile.ProfileId)
                    {
                        _validation_errors.Add(
                            $"{modifierLabel}.source_id must match profile_id {profile.ProfileId}, got {modifier.SourceId}."
                        );
                    }
                }
            }
            if (profile.Stages[^1].MinimumPoints != profile.Cap)
                _validation_errors.Add(
                    $"{ownerLabel} final stage minimum_points must equal cap ({profile.Cap})."
                );
        }
    }
}
