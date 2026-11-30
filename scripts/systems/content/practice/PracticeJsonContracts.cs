#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeCatalogDocumentDto
{
    [JsonPropertyName("methods")] public List<PracticeMethodDto>? Methods { get; init; }
    [JsonPropertyName("identities")] public List<PracticeIdentityDto>? Identities { get; init; }
    [JsonPropertyName("monster_identities")] public List<MonsterPracticeIdentityDto>? MonsterIdentities { get; init; }
    [JsonPropertyName("affixes")] public List<PracticeAffixDto>? Affixes { get; init; }
    [JsonPropertyName("harmony")] public HarmonyResonanceDto? Harmony { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeMethodDto
{
    [JsonPropertyName("skill_id"), JsonRequired] public string? SkillId { get; init; }
    [JsonPropertyName("primary_attribute"), JsonRequired] public string? PrimaryAttribute { get; init; }
    [JsonPropertyName("secondary_attribute")] public string? SecondaryAttribute { get; init; }
    [JsonPropertyName("velocity_percent"), JsonRequired] public int VelocityPercent { get; init; }
    [JsonPropertyName("recovery_percent"), JsonRequired] public int RecoveryPercent { get; init; }
    [JsonPropertyName("unlock_levels"), JsonRequired] public int[]? UnlockLevels { get; init; }
    [JsonPropertyName("default_slots"), JsonRequired] public string[]? DefaultSlots { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeAffixDto
{
    [JsonPropertyName("id"), JsonRequired] public string? Id { get; init; }
    [JsonPropertyName("name"), JsonRequired] public string? Name { get; init; }
    [JsonPropertyName("dimension"), JsonRequired] public string? Dimension { get; init; }
    [JsonPropertyName("track"), JsonRequired] public string? Track { get; init; }
    [JsonPropertyName("tier"), JsonRequired] public string? Tier { get; init; }
    [JsonPropertyName("world_secret"), JsonRequired] public bool WorldSecret { get; init; }
    [JsonPropertyName("cooldown_tu"), JsonRequired] public int CooldownTu { get; init; }
    [JsonPropertyName("primary_value"), JsonRequired] public int PrimaryValue { get; init; }
    [JsonPropertyName("secondary_value"), JsonRequired] public int SecondaryValue { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HarmonyResonanceDto
{
    [JsonPropertyName("tiers"), JsonRequired] public List<HarmonyTierGateDto>? Tiers { get; init; }
    [JsonPropertyName("aspect_matrix"), JsonRequired]
    public Dictionary<string, Dictionary<string, string>>? AspectMatrix { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class HarmonyTierGateDto
{
    [JsonPropertyName("tier"), JsonRequired] public int Tier { get; init; }
    [JsonPropertyName("min_capacity"), JsonRequired] public int MinCapacity { get; init; }
    [JsonPropertyName("min_method_tier"), JsonRequired] public int MinMethodTier { get; init; }
    [JsonPropertyName("min_method_level"), JsonRequired] public int MinMethodLevel { get; init; }
    [JsonPropertyName("min_balance_permil"), JsonRequired] public int MinBalancePermil { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeIdentityDto
{
    [JsonPropertyName("subrace_id"), JsonRequired] public string? SubraceId { get; init; }
    [JsonPropertyName("race_id"), JsonRequired] public string? RaceId { get; init; }
    [JsonPropertyName("stage_basis"), JsonRequired] public string? StageBasis { get; init; }
    [JsonPropertyName("profile_id"), JsonRequired] public string? ProfileId { get; init; }
    [JsonPropertyName("race_mp_percent")] public int RaceMp { get; init; }
    [JsonPropertyName("race_aura_percent")] public int RaceAura { get; init; }
    [JsonPropertyName("mp_percent"), JsonRequired] public int Mp { get; init; }
    [JsonPropertyName("aura_percent"), JsonRequired] public int Aura { get; init; }
    [JsonPropertyName("stages"), JsonRequired] public List<PracticeStageDto>? Stages { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class MonsterPracticeIdentityDto
{
    [JsonPropertyName("archetype_id"), JsonRequired] public string? ArchetypeId { get; init; }
    [JsonPropertyName("mp_percent"), JsonRequired] public int Mp { get; init; }
    [JsonPropertyName("aura_percent"), JsonRequired] public int Aura { get; init; }
    [JsonPropertyName("stages"), JsonRequired] public List<PracticeStageDto>? Stages { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeStageDto
{
    [JsonPropertyName("stage_id"), JsonRequired] public string? StageId { get; init; }
    [JsonPropertyName("mp_percent"), JsonRequired] public int Mp { get; init; }
    [JsonPropertyName("aura_percent"), JsonRequired] public int Aura { get; init; }
}

internal static class PracticeJsonRules
{
    internal static bool HasDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
                if (!keys.Add(property.Name) || HasDuplicateKeys(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in element.EnumerateArray())
                if (HasDuplicateKeys(value)) return true;
        }
        return false;
    }
}
