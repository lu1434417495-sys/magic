#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeCatalogDto
{
    [JsonPropertyName("methods"), JsonRequired] public List<PracticeMethodDto>? Methods { get; init; }
    [JsonPropertyName("identities"), JsonRequired] public List<PracticeIdentityDto>? Identities { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeMethodDto
{
    [JsonPropertyName("skill_id"), JsonRequired] public string? SkillId { get; init; }
    [JsonPropertyName("main_attribute"), JsonRequired] public string? MainAttribute { get; init; }
    [JsonPropertyName("capacity_percent"), JsonRequired] public int[]? Capacity { get; init; }
    [JsonPropertyName("speed_percent"), JsonRequired] public int[]? Speed { get; init; }
    [JsonPropertyName("recovery_percent"), JsonRequired] public int Recovery { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class PracticeIdentityDto
{
    [JsonPropertyName("subrace_id"), JsonRequired] public string? SubraceId { get; init; }
    [JsonPropertyName("race_id"), JsonRequired] public string? RaceId { get; init; }
    [JsonPropertyName("stage_basis"), JsonRequired] public string? StageBasis { get; init; }
    [JsonPropertyName("profile_id"), JsonRequired] public string? ProfileId { get; init; }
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

internal sealed class PracticeContentRegistry
{
    private readonly IContentJsonSourceReader _reader;
    private readonly List<string> _errors = new();
    private PracticeCatalogDefinition? _definition;
    internal PracticeContentRegistry() : this(new GodotContentJsonSourceReader()) { }
    internal PracticeContentRegistry(IContentJsonSourceReader reader) => _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    internal PracticeCatalogDefinition? GetDefinition() => _definition;
    internal IReadOnlyList<string> GetValidationErrors() => _errors.AsReadOnly();
    internal void Rebuild(IReadOnlyDictionary<StringName, SkillDefinition> skills, ProgressionIdentityCatalogData identityCatalog)
    {
        _errors.Clear(); _definition = null;
        var methods = new Dictionary<StringName, PracticeMethodDefinition>();
        var identities = new Dictionary<StringName, PracticeIdentityDefinition>();
        try
        {
            var files = _reader.ReadUtf8Documents("res://data/configs/json/practice");
            if (files.Count == 0) { _errors.Add("Practice catalog has no JSON documents."); return; }
            foreach (var file in files)
            {
                using var document = JsonDocument.Parse(file.Utf8Json);
                if (HasDuplicateKeys(document.RootElement))
                { _errors.Add($"{file.FilePath}: duplicate JSON property."); continue; }
                var dto = JsonSerializer.Deserialize<PracticeCatalogDto>(file.Utf8Json);
                if (dto?.Methods == null || dto.Identities == null) { _errors.Add($"{file.FilePath}: null catalog arrays."); continue; }
                foreach (var m in dto.Methods)
                {
                    if (m == null || string.IsNullOrWhiteSpace(m.SkillId) || m.Capacity?.Length != 6 || m.Speed?.Length != 6 || m.Recovery <= 0
                        || Array.Exists(m.Capacity, x => x <= 0) || Array.Exists(m.Speed, x => x <= 0))
                    { _errors.Add($"{file.FilePath}: invalid method."); continue; }
                    UnitBaseAttributeKind attr = m.MainAttribute switch
                    {
                        "strength" => UnitBaseAttributeKind.Strength, "agility" => UnitBaseAttributeKind.Agility,
                        "constitution" => UnitBaseAttributeKind.Constitution, "perception" => UnitBaseAttributeKind.Perception,
                        "intelligence" => UnitBaseAttributeKind.Intelligence, "willpower" => UnitBaseAttributeKind.Willpower,
                        _ => UnitBaseAttributeKind.Unknown,
                    };
                    StringName id = m.SkillId;
                    if (attr == UnitBaseAttributeKind.Unknown || skills == null || !skills.TryGetValue(id, out var skill)
                        || skill == null || skill.MaxLevel != 5 || skill.NonCoreMaxLevel != 5
                        || skill.SkillType != "passive" || skill.LearnSource != "book"
                        || skill.MasterySources.Count != 1 || skill.MasterySources[0] != "training"
                        || (skill.PracticeTier != "basic" && skill.PracticeTier != "intermediate" && skill.PracticeTier != "advanced" && skill.PracticeTier != "ultimate")
                        || !HasExpectedMasteryCurve(skill)
                        || new PracticeGrowthServiceTrackLookup(skill).Track == "")
                    { _errors.Add($"{file.FilePath}: method {m.SkillId} references an invalid practice skill or attribute."); continue; }
                    if (!methods.TryAdd(id, new PracticeMethodDefinition(id, attr, m.Capacity, m.Speed, m.Recovery)))
                        _errors.Add($"{file.FilePath}: duplicate method {m.SkillId}.");
                }
                foreach (var i in dto.Identities)
                    AddIdentity(i, identityCatalog, identities, file.FilePath);
            }
            if (methods.Count == 0) _errors.Add("Practice catalog has no methods.");
            if (skills != null)
                foreach (var pair in skills)
                    if (pair.Value != null && (pair.Value.HasTag("meditation") || pair.Value.HasTag("cultivation")) && !methods.ContainsKey(pair.Key))
                        _errors.Add($"Practice skill {pair.Key} has no method definition.");
            if (identityCatalog == null) _errors.Add("Practice identity catalog is missing.");
            if (identityCatalog != null)
                foreach (var id in identityCatalog.SubraceDefs.Keys)
                    if (!identities.ContainsKey(id)) _errors.Add($"Missing practice identity {id}.");
            if (_errors.Count == 0) _definition = new PracticeCatalogDefinition(methods, identities);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        { _errors.Add($"Practice catalog import failed: {ex.Message}"); }
    }

    private static bool HasDuplicateKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
                if (!keys.Add(property.Name) || HasDuplicateKeys(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var value in element.EnumerateArray())
                if (HasDuplicateKeys(value)) return true;
        return false;
    }

    private static bool HasExpectedMasteryCurve(SkillDefinition skill)
    {
        if (skill.MasteryUnitScale != 2 || skill.MasteryCurve.Count != 5) return false;
        int[] expected = skill.PracticeTier.ToString() switch
        {
            "basic" => new[] { 200, 500, 1100, 2000, 3200 },
            "intermediate" => new[] { 250, 625, 1375, 2500, 4000 },
            "advanced" => new[] { 300, 750, 1650, 3000, 4800 },
            "ultimate" => new[] { 400, 1000, 2200, 4000, 6400 },
            _ => Array.Empty<int>(),
        };
        if (expected.Length != skill.MasteryCurve.Count) return false;
        for (int index = 0; index < expected.Length; index++)
            if (skill.MasteryCurve[index] != expected[index]) return false;
        return true;
    }

    private void AddIdentity(PracticeIdentityDto? i, ProgressionIdentityCatalogData catalog,
        Dictionary<StringName, PracticeIdentityDefinition> target, string file)
    {
        if (i == null || string.IsNullOrWhiteSpace(i.SubraceId) || string.IsNullOrWhiteSpace(i.RaceId)
            || string.IsNullOrWhiteSpace(i.ProfileId) || i.Mp <= 0 || i.Aura <= 0 || i.Stages == null || i.Stages.Count == 0 || catalog == null)
        { _errors.Add($"{file}: invalid identity."); return; }
        StringName sub = i.SubraceId, race = i.RaceId, profile = i.ProfileId;
        if (!catalog.SubraceDefs.TryGetValue(sub, out var subDef) || subDef.ParentRaceId != race
            || !catalog.RaceDefs.TryGetValue(race, out var raceDef))
        { _errors.Add($"{file}: invalid subrace {sub}."); return; }
        var expected = new HashSet<StringName>();
        PracticeStageBasis basis;
        if (i.StageBasis == "growth")
        {
            basis = PracticeStageBasis.Growth;
            var resolvedProfile = subDef.RacialGrowthProfileIdOverride != "" ? subDef.RacialGrowthProfileIdOverride : raceDef.RacialGrowthProfileId;
            if (resolvedProfile != profile || !catalog.RacialGrowthProfileDefs.TryGetValue(profile, out var p) || p.RaceId != race)
            { _errors.Add($"{file}: invalid growth profile for {sub}."); return; }
            foreach (var s in p.Stages) expected.Add(s.StageId);
        }
        else if (i.StageBasis == "age")
        {
            basis = PracticeStageBasis.Age;
            var resolvedProfile = subDef.AgeProfileIdOverride != "" ? subDef.AgeProfileIdOverride : raceDef.AgeProfileId;
            if (resolvedProfile != profile || !catalog.AgeProfileDefs.TryGetValue(profile, out var p) || p.RaceId != race)
            { _errors.Add($"{file}: invalid age profile for {sub}."); return; }
            expected.UnionWith(new StringName[] { "child", "teen", "young_adult", "adult", "middle_age", "old", "venerable" });
        }
        else { _errors.Add($"{file}: invalid stage basis for {sub}."); return; }
        var stages = new Dictionary<StringName, PracticeStageDefinition>();
        foreach (var s in i.Stages)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.StageId) || s.Mp <= 0 || s.Aura <= 0 || !stages.TryAdd(s.StageId, new PracticeStageDefinition(s.StageId, s.Mp, s.Aura)))
            { _errors.Add($"{file}: invalid stage for {sub}."); continue; }
        }
        if (!expected.SetEquals(stages.Keys)) _errors.Add($"{file}: stages do not match profile for {sub}.");
        if (!target.TryAdd(sub, new PracticeIdentityDefinition(sub, race, basis, profile, i.Mp, i.Aura, stages)))
            _errors.Add($"{file}: duplicate identity {sub}.");
    }
}

internal readonly struct PracticeGrowthServiceTrackLookup
{
    internal PracticeGrowthServiceTrackLookup(SkillDefinition skill)
    {
        Track = skill.Tags.Count == 1 && skill.HasTag("meditation") ? new StringName("meditation")
            : skill.Tags.Count == 1 && skill.HasTag("cultivation") ? new StringName("cultivation") : new StringName("");
    }
    internal StringName Track { get; }
}
