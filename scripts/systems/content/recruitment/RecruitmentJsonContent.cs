#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text.Json.Serialization;
#if !CONTENT_JSON_OFFLINE
using Godot;
#endif

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class RecruitmentEquipmentJsonDto
{
    [JsonPropertyName("slot_id"), JsonRequired]
    public string SlotId { get; init; } = "";

    [JsonPropertyName("item_id"), JsonRequired]
    public string ItemId { get; init; } = "";
}

[Description("Strict authored recruitment candidate with a playable starting loadout.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class RecruitmentCandidateJsonDto
{
    [JsonPropertyName("candidate_id"), JsonRequired]
    public string CandidateId { get; init; } = "";

    [JsonPropertyName("member_id"), JsonRequired]
    public string MemberId { get; init; } = "";

    [JsonPropertyName("display_name"), JsonRequired]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("summary_text"), JsonRequired]
    public string SummaryText { get; init; } = "";

    [JsonPropertyName("details_text"), JsonRequired]
    public string DetailsText { get; init; } = "";

    [JsonPropertyName("cost_gold"), JsonRequired]
    public int CostGold { get; init; }

    [JsonPropertyName("available_world_generation_ids"), JsonRequired]
    public IReadOnlyList<string> AvailableWorldGenerationIds { get; init; } =
        Array.Empty<string>();

    [JsonPropertyName("faction_id"), JsonRequired]
    public string FactionId { get; init; } = "";

    [JsonPropertyName("portrait_id"), JsonRequired]
    public string PortraitId { get; init; } = "";

    [JsonPropertyName("control_mode"), JsonRequired]
    public string ControlMode { get; init; } = "";

    [JsonPropertyName("race_id"), JsonRequired]
    public string RaceId { get; init; } = "";

    [JsonPropertyName("subrace_id"), JsonRequired]
    public string SubraceId { get; init; } = "";

    [JsonPropertyName("origin_id"), JsonRequired]
    public string OriginId { get; init; } = "";

    [JsonPropertyName("versatility_pick"), JsonRequired]
    public string VersatilityPick { get; init; } = "";

    [JsonPropertyName("age_years"), JsonRequired]
    public int AgeYears { get; init; }

    [JsonPropertyName("age_profile_id"), JsonRequired]
    public string AgeProfileId { get; init; } = "";

    [JsonPropertyName("natural_age_stage_id"), JsonRequired]
    public string NaturalAgeStageId { get; init; } = "";

    [JsonPropertyName("effective_age_stage_id"), JsonRequired]
    public string EffectiveAgeStageId { get; init; } = "";

    [JsonPropertyName("body_size_category"), JsonRequired]
    public string BodySizeCategory { get; init; } = "";

    [JsonPropertyName("current_mp"), JsonRequired]
    public int CurrentMp { get; init; }

    [JsonPropertyName("storage_space"), JsonRequired]
    public int StorageSpace { get; init; }

    [JsonPropertyName("base_attributes"), JsonRequired]
    public IReadOnlyDictionary<string, int> BaseAttributes { get; init; } =
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>());

    [JsonPropertyName("skill_ids"), JsonRequired]
    public IReadOnlyList<string> SkillIds { get; init; } = Array.Empty<string>();

    [JsonPropertyName("equipment"), JsonRequired]
    public IReadOnlyList<RecruitmentEquipmentJsonDto> Equipment { get; init; } =
        Array.Empty<RecruitmentEquipmentJsonDto>();
}

[Description("Recruitment candidate authoring document with file-local templates.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class RecruitmentJsonDocumentDto
{
    [JsonPropertyName("schema"), JsonRequired]
    [ContentJsonSchemaConst(RecruitmentJsonDomain.SchemaVersion)]
    public int Schema { get; init; }

    [JsonPropertyName("domain"), JsonRequired]
    [ContentJsonSchemaConst(RecruitmentJsonDomain.DomainId)]
    public string Domain { get; init; } = "";

    [JsonPropertyName("family"), JsonRequired]
    public string Family { get; init; } = "";

    [JsonPropertyName("templates"), JsonRequired]
    [ContentJsonSchemaPartialObjectValues(typeof(ContentJsonTemplateReferenceSchemaDto))]
    public IReadOnlyDictionary<string, RecruitmentCandidateJsonDto> Templates { get; init; } =
        new ReadOnlyDictionary<string, RecruitmentCandidateJsonDto>(
            new Dictionary<string, RecruitmentCandidateJsonDto>()
        );

    [JsonPropertyName("entries"), JsonRequired]
    [ContentJsonSchemaEntryControlMembers(
        typeof(ContentJsonTemplateReferenceSchemaDto),
        RecruitmentJsonDomain.EntryIdPropertyName,
        "template"
    )]
    public IReadOnlyList<RecruitmentCandidateJsonDto> Entries { get; init; } =
        Array.Empty<RecruitmentCandidateJsonDto>();
}

internal static class RecruitmentJsonRules
{
    internal const string InvalidDto = "recruitment.dto.invalid_entry";
    internal const string InvalidId = "recruitment.validation.id";
    internal const string InvalidValue = "recruitment.validation.value";
    internal const string DuplicateId = "recruitment.validation.duplicate_id";

    internal static bool IsStableId(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 160 || value[0] is < 'a' or > 'z')
            return false;
        foreach (char character in value)
        {
            if (
                !(character is >= 'a' and <= 'z')
                && !char.IsAsciiDigit(character)
                && character != '_'
                && character != '.'
            )
            {
                return false;
            }
        }
        return true;
    }
}

internal static class RecruitmentJsonValidator
{
    private static readonly string[] BaseAttributeIds =
    {
        "strength",
        "agility",
        "constitution",
        "perception",
        "intelligence",
        "willpower",
    };

    internal static IReadOnlyList<ContentJsonDiagnostic> Validate(
        JsonContentEntryContext context,
        RecruitmentCandidateJsonDto dto
    )
    {
        var diagnostics = new List<ContentJsonDiagnostic>();
        RequireId(context, diagnostics, dto.CandidateId, "/candidate_id");
        RequireId(context, diagnostics, dto.MemberId, "/member_id");
        RequireText(context, diagnostics, dto.DisplayName, "/display_name");
        RequireText(context, diagnostics, dto.SummaryText, "/summary_text");
        RequireText(context, diagnostics, dto.DetailsText, "/details_text");
        if (dto.CostGold < 0)
            Invalid(context, diagnostics, "/cost_gold", "must be non-negative");
        ValidateUniqueIds(
            context,
            diagnostics,
            dto.AvailableWorldGenerationIds,
            "/available_world_generation_ids",
            requireNonEmpty: true
        );
        foreach (
            (string value, string pointer) in new[]
            {
                (dto.FactionId, "/faction_id"),
                (dto.ControlMode, "/control_mode"),
                (dto.RaceId, "/race_id"),
                (dto.SubraceId, "/subrace_id"),
                (dto.OriginId, "/origin_id"),
                (dto.AgeProfileId, "/age_profile_id"),
                (dto.NaturalAgeStageId, "/natural_age_stage_id"),
                (dto.EffectiveAgeStageId, "/effective_age_stage_id"),
                (dto.BodySizeCategory, "/body_size_category"),
            }
        )
        {
            RequireId(context, diagnostics, value, pointer);
        }
        if (!string.IsNullOrEmpty(dto.VersatilityPick))
            RequireId(context, diagnostics, dto.VersatilityPick, "/versatility_pick");
        if (dto.AgeYears < 0 || dto.CurrentMp < 0 || dto.StorageSpace < 0)
            Invalid(context, diagnostics, "", "numeric values must be non-negative");
        foreach (string attributeId in BaseAttributeIds)
        {
            if (!dto.BaseAttributes.ContainsKey(attributeId))
                Invalid(
                    context,
                    diagnostics,
                    "/base_attributes",
                    $"missing {attributeId}"
                );
        }
        foreach (string attributeId in dto.BaseAttributes.Keys)
        {
            if (!BaseAttributeIds.Contains(attributeId, StringComparer.Ordinal))
                Invalid(
                    context,
                    diagnostics,
                    "/base_attributes/" + attributeId,
                    "unsupported base attribute"
                );
        }
        ValidateUniqueIds(
            context,
            diagnostics,
            dto.SkillIds,
            "/skill_ids",
            requireNonEmpty: true
        );
        if (dto.Equipment.Count == 0)
            Invalid(context, diagnostics, "/equipment", "must not be empty");
        var occupiedSlots = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < dto.Equipment.Count; index++)
        {
            RecruitmentEquipmentJsonDto equipment = dto.Equipment[index];
            string pointer = $"/equipment/{index}";
            RequireId(context, diagnostics, equipment.SlotId, pointer + "/slot_id");
            RequireId(context, diagnostics, equipment.ItemId, pointer + "/item_id");
            if (!string.IsNullOrEmpty(equipment.SlotId) && !occupiedSlots.Add(equipment.SlotId))
                diagnostics.Add(
                    Diagnostic(
                        context,
                        RecruitmentJsonRules.DuplicateId,
                        $"Duplicate equipment slot '{equipment.SlotId}'.",
                        pointer + "/slot_id"
                    )
                );
        }
        return new ReadOnlyCollection<ContentJsonDiagnostic>(diagnostics);
    }

    private static void ValidateUniqueIds(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        IReadOnlyList<string> values,
        string pointer,
        bool requireNonEmpty
    )
    {
        if (values == null || (requireNonEmpty && values.Count == 0))
        {
            Invalid(context, diagnostics, pointer, "must not be empty");
            return;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < values.Count; index++)
        {
            string value = values[index] ?? "";
            RequireId(context, diagnostics, value, $"{pointer}/{index}");
            if (!string.IsNullOrEmpty(value) && !seen.Add(value))
            {
                diagnostics.Add(
                    Diagnostic(
                        context,
                        RecruitmentJsonRules.DuplicateId,
                        $"Duplicate ID '{value}'.",
                        $"{pointer}/{index}"
                    )
                );
            }
        }
    }

    private static void RequireId(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string value,
        string pointer
    )
    {
        if (!RecruitmentJsonRules.IsStableId(value))
            diagnostics.Add(
                Diagnostic(
                    context,
                    RecruitmentJsonRules.InvalidId,
                    "Stable ID is required.",
                    pointer
                )
            );
    }

    private static void RequireText(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string value,
        string pointer
    )
    {
        if (string.IsNullOrWhiteSpace(value))
            Invalid(context, diagnostics, pointer, "non-blank text is required");
    }

    private static void Invalid(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string pointer,
        string message
    ) => diagnostics.Add(
        Diagnostic(context, RecruitmentJsonRules.InvalidValue, message, pointer)
    );

    private static ContentJsonDiagnostic Diagnostic(
        JsonContentEntryContext context,
        string rule,
        string message,
        string pointer
    ) => new(rule, message, context.SourceLabel, context.JsonPointer + pointer);
}

internal static class RecruitmentJsonDomain
{
    internal const string DomainId = "recruitment";
    internal const int SchemaVersion = 1;
    internal const string EntryIdPropertyName = "candidate_id";
    internal const string ProductionDirectory = "res://data/configs/json/recruitment";

    internal static ContentJsonSchemaDomainRegistration SchemaRegistration { get; } = new(
        DomainId,
        SchemaVersion,
        typeof(RecruitmentJsonDocumentDto),
        "Magic recruitment JSON authoring schema",
        "Stable recruit candidates with identity, skills, equipment, availability and cost.",
        "res://data/schemas/content/recruitment.schema.json",
        "/data/configs/json/recruitment/**/*.json"
    );

    internal static JsonContentDomainDescriptor<
        RecruitmentCandidateJsonDto,
        RecruitmentCandidateJsonDto
    > CreateDescriptor(string sourceDirectory, IContentJsonSourceReader sourceReader) => new(
        DomainId,
        SchemaVersion,
        EntryIdPropertyName,
        sourceDirectory,
        sourceReader,
        new ContentJsonNullabilityPolicy(Array.Empty<string>()),
        Parse,
        static (_, dto) =>
            ContentImportStageResult<RecruitmentCandidateJsonDto>.Success(dto),
        RecruitmentJsonValidator.Validate
    );

    internal static IContentJsonOfflineValidationDomain CreateOfflineValidationDomain() =>
        new OfflineDomain();

    private static ContentImportStageResult<RecruitmentCandidateJsonDto> Parse(
        JsonContentEntryContext context,
        string json
    ) => ContentJsonStrictDtoParser.Parse(
        context,
        json,
        RecruitmentJsonSerializerContext.Default.RecruitmentCandidateJsonDto,
        RecruitmentJsonRules.InvalidDto
    );

    private sealed class OfflineDomain : IContentJsonOfflineValidationDomain
    {
        public string DomainId => RecruitmentJsonDomain.DomainId;

        public ContentJsonOfflineValidationReport Validate(
            string sourceDirectory,
            IContentJsonSourceReader sourceReader
        )
        {
            ContentImportBatch<RecruitmentCandidateJsonDto> batch = CreateDescriptor(
                sourceDirectory,
                sourceReader
            ).Import();
            return new ContentJsonOfflineValidationReport(
                DomainId,
                batch.Entries.Count,
                batch.Diagnostics
            );
        }
    }
}

#if !CONTENT_JSON_OFFLINE
internal static class RecruitmentDefinitionProjector
{
    internal static RecruitmentCandidateDefinition Project(RecruitmentCandidateJsonDto dto) =>
        new(
            dto.CandidateId,
            dto.MemberId,
            dto.DisplayName,
            dto.SummaryText,
            dto.DetailsText,
            dto.CostGold,
            dto.AvailableWorldGenerationIds.Select(id => new StringName(id)).ToArray(),
            dto.FactionId,
            dto.PortraitId,
            dto.ControlMode,
            dto.RaceId,
            dto.SubraceId,
            dto.OriginId,
            dto.VersatilityPick,
            dto.AgeYears,
            dto.AgeProfileId,
            dto.NaturalAgeStageId,
            dto.EffectiveAgeStageId,
            dto.BodySizeCategory,
            dto.CurrentMp,
            dto.StorageSpace,
            dto.BaseAttributes.ToDictionary(
                pair => new StringName(pair.Key),
                pair => pair.Value
            ),
            dto.SkillIds.Select(id => new StringName(id)).ToArray(),
            dto.Equipment.Select(entry =>
                new RecruitmentEquipmentDefinition(entry.SlotId, entry.ItemId)
            ).ToArray()
        );
}
#endif

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.Unspecified,
    GenerationMode = JsonSourceGenerationMode.Metadata
)]
[JsonSerializable(typeof(RecruitmentCandidateJsonDto))]
internal partial class RecruitmentJsonSerializerContext : JsonSerializerContext { }
