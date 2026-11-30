// scripts/systems/content/practice/PracticeContentRegistry.cs
#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

internal sealed class PracticeContentRegistry
{
    private const int ExpectedAffixCount = 48;
    private const int ExpectedSecretAffixCount = 8;
    private const int ExpectedMonsterIdentityCount = 4;

    private readonly IContentJsonSourceReader _reader;
    private readonly List<string> _errors = new();
    private PracticeCatalogDefinition? _definition;

#if !CONTENT_JSON_OFFLINE
    internal PracticeContentRegistry() : this(new GodotContentJsonSourceReader()) { }
#endif
    internal PracticeContentRegistry(IContentJsonSourceReader reader) =>
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));

    internal PracticeCatalogDefinition? GetDefinition() => _definition;
    internal IReadOnlyList<string> GetValidationErrors() => _errors.AsReadOnly();

    internal void Rebuild(
        IReadOnlyDictionary<StringName, SkillDefinition> skills,
        ProgressionIdentityCatalogData identityCatalog
    )
    {
        _errors.Clear();
        _definition = null;

        var rawMethodEntries = new List<(string FilePath, PracticeMethodDto Dto)>();
        var rawIdentityEntries = new List<(string FilePath, PracticeIdentityDto Dto)>();
        var rawMonsterIdentityEntries = new List<(string FilePath, MonsterPracticeIdentityDto Dto)>();
        var rawAffixEntries = new List<(string FilePath, PracticeAffixDto Dto)>();
        HarmonyResonanceDto? rawHarmony = null;
        string harmonyFile = string.Empty;

        try
        {
            var files = _reader.ReadUtf8Documents("res://data/configs/json/practice");
            if (files.Count == 0)
            {
                _errors.Add("Practice catalog has no JSON documents.");
                return;
            }

            foreach (var file in files)
            {
                using var document = JsonDocument.Parse(file.Utf8Json);
                if (PracticeJsonRules.HasDuplicateKeys(document.RootElement))
                {
                    _errors.Add($"{file.FilePath}: duplicate JSON property.");
                    continue;
                }
                var dto = JsonSerializer.Deserialize<PracticeCatalogDocumentDto>(file.Utf8Json);
                if (dto == null
                    || (dto.Methods == null && dto.Identities == null && dto.MonsterIdentities == null && dto.Affixes == null && dto.Harmony == null))
                {
                    _errors.Add($"{file.FilePath}: empty practice document.");
                    continue;
                }

                if (dto.Methods != null)
                    foreach (var m in dto.Methods) rawMethodEntries.Add((file.FilePath, m));
                if (dto.Identities != null)
                    foreach (var i in dto.Identities) rawIdentityEntries.Add((file.FilePath, i));
                if (dto.MonsterIdentities != null)
                    foreach (var i in dto.MonsterIdentities) rawMonsterIdentityEntries.Add((file.FilePath, i));
                if (dto.Affixes != null)
                    foreach (var a in dto.Affixes) rawAffixEntries.Add((file.FilePath, a));
                if (dto.Harmony != null)
                {
                    if (rawHarmony != null)
                        _errors.Add($"{file.FilePath}: duplicate harmony resonance block.");
                    else
                    {
                        rawHarmony = dto.Harmony;
                        harmonyFile = file.FilePath;
                    }
                }
            }

            var affixes = BuildAffixes(rawAffixEntries);
            var methods = BuildMethods(rawMethodEntries, skills, affixes);
            var identities = BuildIdentities(rawIdentityEntries, identityCatalog);
            var monsterIdentities = BuildMonsterIdentities(rawMonsterIdentityEntries);
            HarmonyResonanceDefinition? harmony = BuildHarmony(rawHarmony, harmonyFile, methods, skills);

            ValidateCrossCatalogInvariants(skills, identityCatalog, methods, identities, affixes);

            if (_errors.Count == 0 && harmony != null)
                _definition = new PracticeCatalogDefinition(methods, identities, monsterIdentities, affixes, harmony);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            _errors.Add($"Practice catalog import failed: {ex.Message}");
        }
    }

    private Dictionary<StringName, PracticeAffixDefinition> BuildAffixes(
        List<(string FilePath, PracticeAffixDto Dto)> entries
    )
    {
        var affixes = new Dictionary<StringName, PracticeAffixDefinition>();
        int secretCount = 0;
        foreach (var (file, a) in entries)
        {
            if (a == null || string.IsNullOrWhiteSpace(a.Id) || string.IsNullOrWhiteSpace(a.Name)
                || string.IsNullOrWhiteSpace(a.Dimension) || a.CooldownTu < 0)
            {
                _errors.Add($"{file}: invalid affix entry.");
                continue;
            }
            StringName id = new(a.Id);
            if (!PracticeAffixDefinition.TryResolveKind(id, out PracticeAffixKind kind))
            {
                _errors.Add($"{file}: unknown practice affix id '{a.Id}'.");
                continue;
            }
            PracticeAffixTrackKind? track = a.Track switch
            {
                "mp" => PracticeAffixTrackKind.Mp,
                "aura" => PracticeAffixTrackKind.Aura,
                "dual" => PracticeAffixTrackKind.Dual,
                _ => null,
            };
            PracticeAffixTierKind? tier = a.Tier switch
            {
                "basic" => PracticeAffixTierKind.Basic,
                "intermediate" => PracticeAffixTierKind.Intermediate,
                "advanced" => PracticeAffixTierKind.Advanced,
                "keystone" => PracticeAffixTierKind.Keystone,
                _ => null,
            };
            if (track == null || tier == null)
            {
                _errors.Add($"{file}: affix '{a.Id}' has invalid track or tier.");
                continue;
            }
            if (a.WorldSecret) secretCount++;
            var def = new PracticeAffixDefinition(
                id, kind, a.Name, new StringName(a.Dimension),
                track.Value, tier.Value, a.WorldSecret,
                a.CooldownTu, a.PrimaryValue, a.SecondaryValue
            );
            if (!affixes.TryAdd(id, def))
                _errors.Add($"{file}: duplicate affix '{a.Id}'.");
        }

        if (affixes.Count != ExpectedAffixCount)
            _errors.Add($"Practice catalog must define all {ExpectedAffixCount} affixes, got {affixes.Count}.");
        if (secretCount != ExpectedSecretAffixCount)
            _errors.Add($"Practice catalog must define {ExpectedSecretAffixCount} world secret affixes, got {secretCount}.");
        return affixes;
    }

    private Dictionary<StringName, PracticeMethodDefinition> BuildMethods(
        List<(string FilePath, PracticeMethodDto Dto)> entries,
        IReadOnlyDictionary<StringName, SkillDefinition>? skills,
        Dictionary<StringName, PracticeAffixDefinition> affixes
    )
    {
        var methods = new Dictionary<StringName, PracticeMethodDefinition>();
        var claimedDefaultAffixes = new HashSet<StringName>();

        foreach (var (file, m) in entries)
        {
            if (m == null || string.IsNullOrWhiteSpace(m.SkillId)
                || m.VelocityPercent <= 0 || m.RecoveryPercent <= 0
                || m.UnlockLevels == null || m.DefaultSlots == null)
            {
                _errors.Add($"{file}: invalid method.");
                continue;
            }

            UnitBaseAttributeKind primary = ParseBaseAttribute(m.PrimaryAttribute);
            UnitBaseAttributeKind? secondary = null;
            if (!string.IsNullOrWhiteSpace(m.SecondaryAttribute))
            {
                UnitBaseAttributeKind parsedSec = ParseBaseAttribute(m.SecondaryAttribute);
                if (parsedSec == UnitBaseAttributeKind.Unknown || parsedSec == primary)
                {
                    _errors.Add($"{file}: method '{m.SkillId}' has invalid or duplicate secondary_attribute.");
                    continue;
                }
                secondary = parsedSec;
            }

            StringName id = new(m.SkillId);
            if (primary == UnitBaseAttributeKind.Unknown
                || skills == null || !skills.TryGetValue(id, out var skill) || skill == null
                || skill.MaxLevel != 5 || skill.NonCoreMaxLevel != 5
                || skill.SkillType != "passive" || skill.LearnSource != "book"
                || skill.MasterySources.Count != 1 || skill.MasterySources[0] != "training"
                || !TryResolveTierIndex(skill.PracticeTier, out int tierIndex)
                || !HasExpectedMasteryCurve(skill)
                || new PracticeGrowthServiceTrackLookup(skill).Track == "")
            {
                _errors.Add($"{file}: method '{m.SkillId}' references an invalid practice skill or attribute.");
                continue;
            }

            int expectedSlotCount = tierIndex + 1;
            if (m.UnlockLevels.Length != expectedSlotCount || m.DefaultSlots.Length != expectedSlotCount
                || m.UnlockLevels[0] != 0)
            {
                _errors.Add($"{file}: method '{m.SkillId}' slot count must equal {expectedSlotCount} with slot[0] unlocked at 0.");
                continue;
            }

            for (int i = 1; i < expectedSlotCount; i++)
            {
                if (m.UnlockLevels[i] <= m.UnlockLevels[i - 1] || m.UnlockLevels[i] > 5)
                    _errors.Add($"{file}: method '{m.SkillId}' unlock_levels must strictly increase within 0..5.");
            }

            StringName track = new PracticeGrowthServiceTrackLookup(skill).Track;
            bool isMp = track == "meditation";
            var slotNames = new StringName[expectedSlotCount];
            for (int i = 0; i < expectedSlotCount; i++)
            {
                StringName slotId = new(m.DefaultSlots[i] ?? string.Empty);
                if (!affixes.TryGetValue(slotId, out PracticeAffixDefinition? affix))
                {
                    _errors.Add($"{file}: method '{m.SkillId}' references unknown affix '{slotId}'.");
                    continue;
                }
                if (affix.IsWorldSecret)
                    _errors.Add($"{file}: method '{m.SkillId}' cannot bind world_secret affix '{slotId}' as default.");
                bool trackCompatible = affix.Track == PracticeAffixTrackKind.Dual
                    || (isMp && affix.Track == PracticeAffixTrackKind.Mp)
                    || (!isMp && affix.Track == PracticeAffixTrackKind.Aura);
                if (!trackCompatible)
                    _errors.Add($"{file}: method '{m.SkillId}' affix '{slotId}' violates track boundary.");
                if (!claimedDefaultAffixes.Add(slotId))
                    _errors.Add($"{file}: default affix '{slotId}' is duplicated across methods.");
                slotNames[i] = slotId;
            }

            var methodDef = new PracticeMethodDefinition(
                id, primary, secondary, m.VelocityPercent, m.RecoveryPercent,
                m.UnlockLevels, slotNames
            );
            if (!methods.TryAdd(id, methodDef))
                _errors.Add($"{file}: duplicate method '{m.SkillId}'.");
        }
        return methods;
    }

    private Dictionary<StringName, PracticeIdentityDefinition> BuildIdentities(
        List<(string FilePath, PracticeIdentityDto Dto)> entries,
        ProgressionIdentityCatalogData? catalog
    )
    {
        var identities = new Dictionary<StringName, PracticeIdentityDefinition>();
        foreach (var (file, i) in entries)
            AddIdentity(i, catalog, identities, file);
        return identities;
    }

    private Dictionary<StringName, MonsterPracticeIdentityDefinition> BuildMonsterIdentities(
        List<(string FilePath, MonsterPracticeIdentityDto Dto)> entries
    )
    {
        var identities = new Dictionary<StringName, MonsterPracticeIdentityDefinition>();
        foreach (var (file, identity) in entries)
        {
            if (identity == null || string.IsNullOrWhiteSpace(identity.ArchetypeId)
                || identity.Mp <= 0 || identity.Aura <= 0 || identity.Stages == null
                || identity.Stages.Count == 0)
            {
                _errors.Add($"{file}: invalid monster practice identity.");
                continue;
            }
            var stages = new Dictionary<StringName, PracticeStageDefinition>();
            foreach (PracticeStageDto stage in identity.Stages)
            {
                if (stage == null || string.IsNullOrWhiteSpace(stage.StageId)
                    || stage.Mp <= 0 || stage.Aura <= 0)
                {
                    _errors.Add($"{file}: monster identity '{identity.ArchetypeId}' has an invalid stage.");
                    continue;
                }
                StringName stageId = new(stage.StageId);
                if (!stages.TryAdd(stageId, new PracticeStageDefinition(stageId, stage.Mp, stage.Aura)))
                    _errors.Add($"{file}: monster identity '{identity.ArchetypeId}' has duplicate stage '{stage.StageId}'.");
            }
            StringName archetypeId = new(identity.ArchetypeId);
            if (!identities.TryAdd(archetypeId, new MonsterPracticeIdentityDefinition(archetypeId, identity.Mp, identity.Aura, stages)))
                _errors.Add($"{file}: duplicate monster practice identity '{identity.ArchetypeId}'.");
        }
        if (identities.Count != ExpectedMonsterIdentityCount)
        {
            _errors.Add(
                $"Practice catalog must define all {ExpectedMonsterIdentityCount} monster identities, got {identities.Count}."
            );
        }
        return identities;
    }

    private HarmonyResonanceDefinition? BuildHarmony(
        HarmonyResonanceDto? dto,
        string file,
        Dictionary<StringName, PracticeMethodDefinition> methods,
        IReadOnlyDictionary<StringName, SkillDefinition>? skills
    )
    {
        if (dto?.Tiers == null || dto.Tiers.Count != 4 || dto.AspectMatrix == null)
        {
            _errors.Add("Practice catalog requires a valid 4-tier harmony block and aspect_matrix.");
            return null;
        }

        var tiers = new List<HarmonyTierGateDefinition>(4);
        for (int index = 0; index < 4; index++)
        {
            HarmonyTierGateDto t = dto.Tiers[index];
            if (t == null || t.Tier != index + 1 || t.MinCapacity <= 0
                || t.MinMethodTier is < 0 or > 3 || t.MinMethodLevel is < 0 or > 5
                || t.MinBalancePermil is <= 0 or > 1000)
            {
                _errors.Add($"{file}: invalid harmony tier gate at index {index}.");
                return null;
            }
            tiers.Add(new HarmonyTierGateDefinition(
                t.Tier, t.MinCapacity, t.MinMethodTier, t.MinMethodLevel, t.MinBalancePermil));
        }

        var mpMethods = new List<StringName>();
        var auraMethods = new List<StringName>();
        if (skills != null)
        {
            foreach (var id in methods.Keys)
            {
                if (!skills.TryGetValue(id, out var s) || s == null) continue;
                var track = new PracticeGrowthServiceTrackLookup(s).Track;
                if (track == "meditation") mpMethods.Add(id);
                else if (track == "cultivation") auraMethods.Add(id);
            }
        }

        var matrix = new Dictionary<StringName, Dictionary<StringName, PrimalAspectKind>>();
        foreach (var (mpRaw, innerRaw) in dto.AspectMatrix)
        {
            StringName mpId = new(mpRaw);
            if (innerRaw == null || !mpMethods.Contains(mpId))
            {
                _errors.Add($"{file}: aspect_matrix contains invalid meditation key '{mpRaw}'.");
                continue;
            }
            var inner = new Dictionary<StringName, PrimalAspectKind>();
            foreach (var (auraRaw, aspectText) in innerRaw)
            {
                StringName auraId = new(auraRaw);
                PrimalAspectKind aspect = aspectText switch
                {
                    "judgement_blade" => PrimalAspectKind.JudgementBlade,
                    "adamant_bastion" => PrimalAspectKind.AdamantBastion,
                    "eternal_spring" => PrimalAspectKind.EternalSpring,
                    "starfire_cataclysm" => PrimalAspectKind.StarfireCataclysm,
                    _ => PrimalAspectKind.None,
                };
                if (!auraMethods.Contains(auraId) || aspect == PrimalAspectKind.None)
                {
                    _errors.Add($"{file}: aspect_matrix entry '{mpRaw}' x '{auraRaw}' is invalid.");
                    continue;
                }
                inner[auraId] = aspect;
            }
            if (inner.Count != auraMethods.Count)
                _errors.Add($"{file}: aspect_matrix row '{mpRaw}' does not cover all cultivation methods.");
            matrix[mpId] = inner;
        }
        if (matrix.Count != mpMethods.Count)
            _errors.Add($"{file}: aspect_matrix does not cover all meditation methods.");

        return new HarmonyResonanceDefinition(tiers, matrix);
    }

    private void ValidateCrossCatalogInvariants(
        IReadOnlyDictionary<StringName, SkillDefinition>? skills,
        ProgressionIdentityCatalogData? identityCatalog,
        Dictionary<StringName, PracticeMethodDefinition> methods,
        Dictionary<StringName, PracticeIdentityDefinition> identities,
        Dictionary<StringName, PracticeAffixDefinition> affixes
    )
    {
        if (methods.Count == 0)
            _errors.Add("Practice catalog has no methods.");
        if (skills != null)
        {
            foreach (var pair in skills)
            {
                if (pair.Value != null
                    && pair.Value.SkillType == "passive"
                    && (pair.Value.HasTag("meditation") || pair.Value.HasTag("cultivation"))
                    && !methods.ContainsKey(pair.Key))
                {
                    _errors.Add($"Practice skill {pair.Key} has no method definition.");
                }
            }
        }
        if (identityCatalog == null)
        {
            _errors.Add("Practice identity catalog is missing.");
        }
        else
        {
            foreach (var id in identityCatalog.SubraceDefs.Keys)
            {
                if (!identities.ContainsKey(id))
                    _errors.Add($"Missing practice identity {id}.");
            }
        }

        if (affixes.Count == ExpectedAffixCount && methods.Count > 0)
        {
            var referenced = new HashSet<StringName>();
            foreach (var m in methods.Values)
                foreach (var s in m.DefaultSlotAffixIds) referenced.Add(s);
            foreach (var affix in affixes.Values)
            {
                if (!affix.IsWorldSecret && !referenced.Contains(affix.AffixId))
                    _errors.Add($"Non-secret affix '{affix.AffixId}' is not assigned to any method blueprint.");
            }
        }
    }

    private static UnitBaseAttributeKind ParseBaseAttribute(string? raw) =>
        raw switch
        {
            "strength" => UnitBaseAttributeKind.Strength,
            "agility" or "dexterity" => UnitBaseAttributeKind.Agility,
            "constitution" => UnitBaseAttributeKind.Constitution,
            "perception" => UnitBaseAttributeKind.Perception,
            "intelligence" => UnitBaseAttributeKind.Intelligence,
            "willpower" => UnitBaseAttributeKind.Willpower,
            _ => UnitBaseAttributeKind.Unknown,
        };

    private static bool TryResolveTierIndex(StringName tierName, out int tierIndex)
    {
        tierIndex = tierName.ToString() switch
        {
            "basic" => 0,
            "intermediate" => 1,
            "advanced" => 2,
            "ultimate" => 3,
            _ => -1,
        };
        return tierIndex >= 0;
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

    private void AddIdentity(
        PracticeIdentityDto? i,
        ProgressionIdentityCatalogData? catalog,
        Dictionary<StringName, PracticeIdentityDefinition> target,
        string file
    )
    {
        if (i == null || string.IsNullOrWhiteSpace(i.SubraceId) || string.IsNullOrWhiteSpace(i.RaceId)
            || string.IsNullOrWhiteSpace(i.ProfileId) || i.Mp <= 0 || i.Aura <= 0
            || i.Stages == null || i.Stages.Count == 0 || catalog == null)
        {
            _errors.Add($"{file}: invalid identity.");
            return;
        }
        StringName sub = new(i.SubraceId), race = new(i.RaceId), profile = new(i.ProfileId);
        if (!catalog.SubraceDefs.TryGetValue(sub, out var subDef) || subDef.ParentRaceId != race
            || !catalog.RaceDefs.TryGetValue(race, out var raceDef))
        {
            _errors.Add($"{file}: invalid subrace {sub}.");
            return;
        }

        var expected = new HashSet<StringName>();
        PracticeStageBasis basis;
        if (i.StageBasis == "growth")
        {
            basis = PracticeStageBasis.Growth;
            var resolvedProfile = subDef.RacialGrowthProfileIdOverride != ""
                ? subDef.RacialGrowthProfileIdOverride : raceDef.RacialGrowthProfileId;
            if (resolvedProfile != profile
                || !catalog.RacialGrowthProfileDefs.TryGetValue(profile, out var p)
                || p.RaceId != race)
            {
                _errors.Add($"{file}: invalid growth profile for {sub}.");
                return;
            }
            foreach (var s in p.Stages) expected.Add(s.StageId);
        }
        else if (i.StageBasis == "age")
        {
            basis = PracticeStageBasis.Age;
            var resolvedProfile = subDef.AgeProfileIdOverride != ""
                ? subDef.AgeProfileIdOverride : raceDef.AgeProfileId;
            if (resolvedProfile != profile
                || !catalog.AgeProfileDefs.TryGetValue(profile, out var p)
                || p.RaceId != race)
            {
                _errors.Add($"{file}: invalid age profile for {sub}.");
                return;
            }
            expected.UnionWith(new StringName[]
            {
                new("child"), new("teen"), new("young_adult"), new("adult"),
                new("middle_age"), new("old"), new("venerable"),
            });
        }
        else
        {
            _errors.Add($"{file}: invalid stage basis for {sub}.");
            return;
        }

        var stages = new Dictionary<StringName, PracticeStageDefinition>();
        foreach (var s in i.Stages)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.StageId) || s.Mp <= 0 || s.Aura <= 0
                || !stages.TryAdd(new StringName(s.StageId), new PracticeStageDefinition(new StringName(s.StageId), s.Mp, s.Aura)))
            {
                _errors.Add($"{file}: invalid stage for {sub}.");
                continue;
            }
        }
        if (!expected.SetEquals(stages.Keys))
            _errors.Add($"{file}: stages do not match profile for {sub}.");

        int raceMp = i.RaceMp > 0 ? i.RaceMp : i.Mp;
        int raceAura = i.RaceAura > 0 ? i.RaceAura : i.Aura;
        if (!target.TryAdd(sub, new PracticeIdentityDefinition(sub, race, basis, profile, raceMp, raceAura, i.Mp, i.Aura, stages)))
            _errors.Add($"{file}: duplicate identity {sub}.");
    }
}

internal readonly struct PracticeGrowthServiceTrackLookup
{
    internal PracticeGrowthServiceTrackLookup(SkillDefinition skill)
    {
        Track = skill.Tags.Count == 1 && skill.HasTag(new StringName("meditation"))
            ? new StringName("meditation")
            : skill.Tags.Count == 1 && skill.HasTag(new StringName("cultivation"))
                ? new StringName("cultivation")
                : new StringName("");
    }

    internal StringName Track { get; }
}
