#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json.Serialization;
#if !CONTENT_JSON_OFFLINE
using Godot;
#endif

[Description("One human starting-boon reward selected from a birth-luck tier.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class StartingBoonJsonDto
{
    [JsonPropertyName("boon_id"), JsonRequired]
    public string BoonId { get; init; } = "";

    [JsonPropertyName("tier_id"), JsonRequired]
    [ContentJsonSchemaStableStringValues(typeof(StartingBoonTierSchemaValues))]
    public string TierId { get; init; } = "";

    [JsonPropertyName("race_id"), JsonRequired]
    public string RaceId { get; init; } = "";

    [JsonPropertyName("display_name"), JsonRequired]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("description"), JsonRequired]
    public string Description { get; init; } = "";

    [JsonPropertyName("effect_summary")]
    [ContentJsonSchemaDisallowExplicitNull]
    public string? EffectSummary { get; init; }

    internal string NormalizedEffectSummary => EffectSummary ?? "";

    [JsonPropertyName("reward_kind"), JsonRequired]
    [ContentJsonSchemaStableStringValues(typeof(StartingBoonRewardKindSchemaValues))]
    public string RewardKind { get; init; } = "";

    [JsonPropertyName("reward_id"), JsonRequired]
    public string RewardId { get; init; } = "";

    [JsonPropertyName("amount")]
    [ContentJsonSchemaDisallowExplicitNull]
    public int? Amount { get; init; }

    internal int EffectiveAmount => Amount ?? 1;

    [JsonPropertyName("skill_level")]
    public int SkillLevel { get; init; }

    [JsonPropertyName("initial_aura")]
    public int InitialAura { get; init; }

    [JsonPropertyName("daily_aura_recovery")]
    public int DailyAuraRecovery { get; init; }

    [JsonPropertyName("support_weapon_id")]
    public string SupportWeaponId { get; init; } = "";

    [JsonPropertyName("bypass_initial_learning_requirements")]
    public bool BypassInitialLearningRequirements { get; init; }
}

[Description("Strict starting-boon authoring document with file-local templates.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class StartingBoonJsonDocumentDto
{
    [JsonPropertyName("schema"), JsonRequired]
    [ContentJsonSchemaConst(StartingBoonJsonDomain.SchemaVersion)]
    public int Schema { get; init; }

    [JsonPropertyName("domain"), JsonRequired]
    [ContentJsonSchemaConst(StartingBoonJsonDomain.DomainId)]
    public string Domain { get; init; } = "";

    [JsonPropertyName("family"), JsonRequired]
    public string Family { get; init; } = "";

    [JsonPropertyName("templates"), JsonRequired]
    [ContentJsonSchemaPartialObjectValues(typeof(ContentJsonTemplateReferenceSchemaDto))]
    public IReadOnlyDictionary<string, StartingBoonJsonDto> Templates { get; init; } =
        new ReadOnlyDictionary<string, StartingBoonJsonDto>(
            new Dictionary<string, StartingBoonJsonDto>()
        );

    [JsonPropertyName("entries"), JsonRequired]
    [ContentJsonSchemaEntryControlMembers(
        typeof(ContentJsonTemplateReferenceSchemaDto),
        StartingBoonJsonDomain.EntryIdPropertyName,
        "template"
    )]
    public IReadOnlyList<StartingBoonJsonDto> Entries { get; init; } =
        Array.Empty<StartingBoonJsonDto>();
}

internal sealed class StartingBoonTierSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } = Array.AsReadOnly(
        new[] { "legendary", "extraordinary", "fortunate", "turning_point", "ordinary" }
    );
}

internal sealed class StartingBoonRewardKindSchemaValues : IContentJsonSchemaStableStringValues
{
    public IReadOnlyList<string> Values { get; } =
        Array.AsReadOnly(new[] { "trait", "skill", "equipment", "gold" });
}

internal static class StartingBoonJsonRules
{
    internal const string InvalidDto = "starting_boons.dto.invalid_entry";
    internal const string InvalidId = "starting_boons.validation.id";
    internal const string InvalidText = "starting_boons.validation.text";
    internal const string InvalidTier = "starting_boons.validation.tier";
    internal const string InvalidRewardKind = "starting_boons.validation.reward_kind";
    internal const string InvalidRewardCombination = "starting_boons.validation.reward_combination";

    private static readonly HashSet<string> Tiers = new(
        new StartingBoonTierSchemaValues().Values,
        StringComparer.Ordinal
    );
    private static readonly HashSet<string> RewardKinds = new(
        new StartingBoonRewardKindSchemaValues().Values,
        StringComparer.Ordinal
    );

    internal static bool IsTier(string value) => Tiers.Contains(value ?? "");
    internal static bool IsRewardKind(string value) => RewardKinds.Contains(value ?? "");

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
                return false;
        }
        return true;
    }
}

internal static class StartingBoonJsonValidator
{
    internal static IReadOnlyList<ContentJsonDiagnostic> Validate(
        JsonContentEntryContext context,
        StartingBoonJsonDto dto
    )
    {
        var diagnostics = new List<ContentJsonDiagnostic>();
        RequireId(context, diagnostics, dto.BoonId, "/boon_id");
        RequireId(context, diagnostics, dto.RaceId, "/race_id");
        RequireText(context, diagnostics, dto.DisplayName, "/display_name");
        RequireText(context, diagnostics, dto.Description, "/description");
        if (dto.EffectSummary != null)
            RequireText(context, diagnostics, dto.EffectSummary, "/effect_summary");
        if (!StartingBoonJsonRules.IsTier(dto.TierId))
            Add(context, diagnostics, StartingBoonJsonRules.InvalidTier, "/tier_id", "Unknown starting-boon tier.");
        if (!StartingBoonJsonRules.IsRewardKind(dto.RewardKind))
        {
            Add(context, diagnostics, StartingBoonJsonRules.InvalidRewardKind, "/reward_kind", "Unknown starting-boon reward kind.");
            return new ReadOnlyCollection<ContentJsonDiagnostic>(diagnostics);
        }
        if (dto.EffectiveAmount <= 0)
            InvalidCombination(context, diagnostics, "/amount", "amount must be positive");
        if (dto.SkillLevel < 0 || dto.InitialAura < 0 || dto.DailyAuraRecovery < 0)
            InvalidCombination(context, diagnostics, "", "skill and aura support values must be non-negative");
        if (!string.IsNullOrEmpty(dto.SupportWeaponId))
            RequireId(context, diagnostics, dto.SupportWeaponId, "/support_weapon_id");

        switch (dto.RewardKind)
        {
            case "trait":
            case "equipment":
                RequireId(context, diagnostics, dto.RewardId, "/reward_id");
                RequireDefaultSupportFields(context, diagnostics, dto);
                break;
            case "skill":
                RequireId(context, diagnostics, dto.RewardId, "/reward_id");
                if (dto.EffectiveAmount != 1)
                    InvalidCombination(context, diagnostics, "/amount", "skill amount must be 1");
                if (dto.SkillLevel != 0)
                    InvalidCombination(
                        context,
                        diagnostics,
                        "/skill_level",
                        "starting-boon skills currently grant level 0 only"
                    );
                if ((dto.InitialAura == 0) != (dto.DailyAuraRecovery == 0))
                {
                    InvalidCombination(
                        context,
                        diagnostics,
                        "",
                        "initial_aura and daily_aura_recovery must both be zero or both be positive"
                    );
                }
                break;
            case "gold":
                if (!string.IsNullOrEmpty(dto.RewardId))
                    InvalidCombination(context, diagnostics, "/reward_id", "gold reward_id must be empty");
                if (
                    dto.SkillLevel != 0
                    || dto.InitialAura != 0
                    || dto.DailyAuraRecovery != 0
                    || !string.IsNullOrEmpty(dto.SupportWeaponId)
                    || dto.BypassInitialLearningRequirements
                )
                    InvalidCombination(context, diagnostics, "", "gold cannot declare skill support fields");
                break;
        }
        return new ReadOnlyCollection<ContentJsonDiagnostic>(diagnostics);
    }

    private static void RequireDefaultSupportFields(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        StartingBoonJsonDto dto
    )
    {
        if (dto.EffectiveAmount != 1)
            InvalidCombination(context, diagnostics, "/amount", "trait and equipment amount must be 1");
        if (
            dto.SkillLevel != 0
            || dto.InitialAura != 0
            || dto.DailyAuraRecovery != 0
            || !string.IsNullOrEmpty(dto.SupportWeaponId)
            || dto.BypassInitialLearningRequirements
        )
            InvalidCombination(context, diagnostics, "", "non-skill rewards cannot declare skill support fields");
    }

    private static void RequireId(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string value,
        string pointer
    )
    {
        if (!StartingBoonJsonRules.IsStableId(value))
            Add(context, diagnostics, StartingBoonJsonRules.InvalidId, pointer, "Stable lowercase ID is required.");
    }

    private static void RequireText(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string value,
        string pointer
    )
    {
        if (string.IsNullOrWhiteSpace(value))
            Add(context, diagnostics, StartingBoonJsonRules.InvalidText, pointer, "Non-blank text is required.");
    }

    private static void InvalidCombination(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string pointer,
        string message
    ) => Add(context, diagnostics, StartingBoonJsonRules.InvalidRewardCombination, pointer, message);

    private static void Add(
        JsonContentEntryContext context,
        ICollection<ContentJsonDiagnostic> diagnostics,
        string rule,
        string pointer,
        string message
    ) => diagnostics.Add(new ContentJsonDiagnostic(rule, message, context.SourceLabel, context.JsonPointer + pointer));
}

internal static class StartingBoonJsonDomain
{
    internal const string DomainId = "starting_boons";
    internal const int SchemaVersion = 1;
    internal const string EntryIdPropertyName = "boon_id";
    internal const string ProductionDirectory = "res://data/configs/json/starting_boons";

    internal static ContentJsonSchemaDomainRegistration SchemaRegistration { get; } = new(
        DomainId,
        SchemaVersion,
        typeof(StartingBoonJsonDocumentDto),
        "Magic starting-boon JSON authoring schema",
        "Birth-luck tier rewards granted once to a newly created main character.",
        "res://data/schemas/content/starting_boons.schema.json",
        "/data/configs/json/starting_boons/**/*.json"
    );

    internal static JsonContentDomainDescriptor<StartingBoonJsonDto, StartingBoonJsonDto>
        CreateDescriptor(string sourceDirectory, IContentJsonSourceReader sourceReader) => new(
            DomainId,
            SchemaVersion,
            EntryIdPropertyName,
            sourceDirectory,
            sourceReader,
            new ContentJsonNullabilityPolicy(Array.Empty<string>()),
            Parse,
            static (_, dto) => ContentImportStageResult<StartingBoonJsonDto>.Success(dto),
            StartingBoonJsonValidator.Validate
        );

    internal static IContentJsonOfflineValidationDomain CreateOfflineValidationDomain() =>
        new OfflineDomain();

    private static ContentImportStageResult<StartingBoonJsonDto> Parse(
        JsonContentEntryContext context,
        string json
    ) => ContentJsonStrictDtoParser.Parse(
        context,
        json,
        StartingBoonJsonSerializerContext.Default.StartingBoonJsonDto,
        StartingBoonJsonRules.InvalidDto
    );

    private sealed class OfflineDomain : IContentJsonOfflineValidationDomain
    {
        public string DomainId => StartingBoonJsonDomain.DomainId;

        public ContentJsonOfflineValidationReport Validate(
            string sourceDirectory,
            IContentJsonSourceReader sourceReader
        )
        {
            ContentImportBatch<StartingBoonJsonDto> batch = CreateDescriptor(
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
internal static class StartingBoonDefinitionProjector
{
    internal static StartingBoonDefinition Project(StartingBoonJsonDto dto) => new(
        dto.BoonId,
        dto.TierId,
        dto.RaceId,
        dto.DisplayName,
        dto.Description,
        dto.NormalizedEffectSummary,
        dto.RewardKind switch
        {
            "trait" => StartingBoonRewardKind.Trait,
            "skill" => StartingBoonRewardKind.Skill,
            "equipment" => StartingBoonRewardKind.Equipment,
            "gold" => StartingBoonRewardKind.Gold,
            _ => throw new ArgumentOutOfRangeException(nameof(dto), dto.RewardKind, "Unknown reward kind."),
        },
        dto.RewardId,
        dto.EffectiveAmount,
        dto.SkillLevel,
        dto.InitialAura,
        dto.DailyAuraRecovery,
        dto.SupportWeaponId,
        dto.BypassInitialLearningRequirements
    );
}
#endif

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.Unspecified,
    GenerationMode = JsonSourceGenerationMode.Metadata
)]
[JsonSerializable(typeof(StartingBoonJsonDto))]
internal partial class StartingBoonJsonSerializerContext : JsonSerializerContext { }
