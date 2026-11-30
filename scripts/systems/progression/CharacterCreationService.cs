using System.Collections.Generic;
using Godot;

public sealed class CharacterCreationOptions
{
    public static readonly CharacterCreationOptions Default = new();

    public bool BakeRerollLuck { get; }

    public CharacterCreationOptions(bool bakeRerollLuck = false)
    {
        BakeRerollLuck = bakeRerollLuck;
    }
}

public sealed class CharacterCreationService
{
    private const int HIDDEN_LUCK_AT_BIRTH_MAX = 2,
        HIDDEN_LUCK_AT_BIRTH_MIN = -6,
        INITIAL_HP_BASE = 6,
        MAXIMUM_REROLL_TIER_MINIMUM = 10_000_000;
    internal static readonly StringName DefaultSourceId = "birth_roll";
    private static readonly string[] IDENTITY_BODY_SIZE_SOURCE_FIELDS =
    {
        "race_id",
        "subrace_id",
        "origin_id",
        "versatility_pick",
        "bloodline_id",
        "bloodline_stage_id",
        "ascension_id",
        "ascension_stage_id",
        "body_size",
        "body_size_category",
    };
    private static readonly string[] CREATION_OWNED_GROWTH_FIELDS =
    {
        "racial_growth_profile_id",
        "racial_growth_points",
        "racial_growth_year_boundary_world_step",
        "age_year_boundary_world_step",
    };

    public static int CalculateInitialHpMax(
        int racialHitDieCount,
        int racialHitDieSides,
        int constitutionValue
    )
    {
        System.ArgumentOutOfRangeException.ThrowIfNegativeOrZero(racialHitDieCount);
        System.ArgumentOutOfRangeException.ThrowIfNegativeOrZero(racialHitDieSides);
        return Mathf.Max(
            1,
            INITIAL_HP_BASE + racialHitDieCount * racialHitDieSides
                + ProgressionService.CalculateConstitutionModifier(constitutionValue) * 2
        );
    }

    internal static int CalculateInitialHpMax(CharacterHealthGrowthContext health) =>
        CalculateInitialHpMax(
            health.RacialHitDieCount,
            health.RacialHitDieSides,
            health.ConstitutionValue
        );

    public static PartyMemberState CreateMemberFromCharacterCreationPayloadWithoutContentSource(
        StringName memberId,
        Godot.Collections.Dictionary payload,
        CharacterCreationOptions options = null
    ) => CreateMemberFromCharacterCreationPayload(
        memberId,
        payload,
        ProgressionContentSourceRef.Empty,
        options
    );

    internal static PartyMemberState CreateMemberFromCharacterCreationPayloadForIdentityCatalog(
        StringName memberId,
        Godot.Collections.Dictionary payload,
        ProgressionIdentityCatalogData progressionContentSource,
        CharacterCreationOptions options = null,
        int creationWorldStep = 0
    ) => CreateMemberFromCharacterCreationPayload(
        memberId,
        payload,
        ProgressionContentSourceRef.FromIdentityCatalog(progressionContentSource),
        options,
        creationWorldStep
    );

    private static PartyMemberState CreateMemberFromCharacterCreationPayload(
        StringName memberId,
        Godot.Collections.Dictionary payload,
        ProgressionContentSourceRef progressionContentSource,
        CharacterCreationOptions options = null,
        int creationWorldStep = 0
    )
    {
        options ??= CharacterCreationOptions.Default;
        var ms = new PartyMemberState { member_id = memberId };
        ms.progression = new UnitProgress
        {
            unit_id = memberId,
            unit_base_attributes = new UnitBaseAttributes(),
        };
        return ApplyCharacterCreationPayloadToMember(
            ms,
            payload,
            progressionContentSource,
            options,
            creationWorldStep
        )
            ? ms
            : null;
    }

    public static bool ApplyCharacterCreationPayloadToMemberWithoutContentSource(
        PartyMemberState memberState,
        Godot.Collections.Dictionary payload,
        CharacterCreationOptions options = null
    ) => ApplyCharacterCreationPayloadToMember(
        memberState,
        payload,
        ProgressionContentSourceRef.Empty,
        options
    );

    internal static bool ApplyCharacterCreationPayloadToMemberForIdentityCatalog(
        PartyMemberState memberState,
        Godot.Collections.Dictionary payload,
        ProgressionIdentityCatalogData progressionContentSource,
        CharacterCreationOptions options = null,
        int creationWorldStep = 0
    ) => ApplyCharacterCreationPayloadToMember(
        memberState,
        payload,
        ProgressionContentSourceRef.FromIdentityCatalog(progressionContentSource),
        options,
        creationWorldStep
    );

    private static bool ApplyCharacterCreationPayloadToMember(
        PartyMemberState memberState,
        Godot.Collections.Dictionary payload,
        ProgressionContentSourceRef progressionContentSource,
        CharacterCreationOptions options = null,
        int creationWorldStep = 0
    )
    {
        options ??= CharacterCreationOptions.Default;
        if (memberState == null || payload == null || payload.Count == 0)
            return false;
        if (
            !_validate_payload_identity_before_mutation(
                memberState,
                payload,
                progressionContentSource
            )
        )
            return false;
        if (memberState.progression == null)
        {
            memberState.progression = new UnitProgress();
        }
        if (memberState.progression.unit_id == "")
            memberState.progression.unit_id = memberState.member_id;
        if (memberState.progression.unit_base_attributes == null)
            memberState.progression.unit_base_attributes = new UnitBaseAttributes();
        string dn = payload.ContainsKey("display_name")
            ? payload["display_name"].AsString().StripEdges()
            : memberState.display_name;
        if (dn.Length > 0)
        {
            memberState.display_name = dn;
            memberState.progression.display_name = dn;
        }
        var ba = memberState.progression.unit_base_attributes;
        foreach (
            string aid in new[]
            {
                "strength",
                "agility",
                "constitution",
                "perception",
                "intelligence",
                "willpower",
            }
        )
            if (payload.ContainsKey(aid))
                ba.SetAttributeValue(new StringName(aid), payload[aid].AsInt32());
        if (!_apply_identity_payload_to_member(
            memberState,
            payload,
            progressionContentSource,
            creationWorldStep
        ))
            return false;
        var at = AttributeService.ToStringName(AttributeIdKind.ActionThreshold);
        if (payload.ContainsKey((string)at))
            ba.SetAttributeValue(at, payload[(string)at].AsInt32());
        if (options.BakeRerollLuck)
        {
            var asv = new AttributeService();
            asv.Setup(memberState.progression);
            var cc = new CharacterCreationService();
            if (!TryReadRerollCount(payload, out int rerollCount))
                return false;
            cc.BakeHiddenLuckAtBirth(asv, rerollCount);
        }
        InitializeBirthHealth(memberState, progressionContentSource.IdentityCatalog);
        return true;
    }

    internal static void InitializeBirthHealth(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog
    )
    {
        AttributeSourceContext context = BuildCreationAttributeContext(member, catalog);
        CharacterHealthGrowthContext health = CharacterHealthGrowthRules.ResolveContext(context);
        var attributes = new AttributeService();
        attributes.SetupContext(context);
        member.progression.unit_base_attributes.SetAttributeValue(
            "hp_max",
            CalculateInitialHpMax(health)
        );
        attributes.InvalidateSnapshot();
        member.SetCurrentHp(attributes.GetTotalValue("hp_max"));
    }

    internal static AttributeSourceContext BuildCreationAttributeContext(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog
    )
    {
        var context = new AttributeSourceContext
        {
            unit_progress = member?.progression,
            versatility_pick = member?.versatility_pick ?? new StringName(),
        };
        if (member == null)
            return context;
        if (catalog != null)
        {
            catalog.RaceDefs.TryGetValue(member.race_id, out context.race_def);
            catalog.SubraceDefs.TryGetValue(member.subrace_id, out context.subrace_def);
            catalog.OriginDefs.TryGetValue(member.origin_id, out context.origin_def);
            catalog.BloodlineDefs.TryGetValue(member.bloodline_id, out context.bloodline_def);
            catalog.BloodlineStageDefs.TryGetValue(member.bloodline_stage_id, out context.bloodline_stage_def);
            catalog.AscensionDefs.TryGetValue(member.ascension_id, out context.ascension_def);
            catalog.AscensionStageDefs.TryGetValue(member.ascension_stage_id, out context.ascension_stage_def);
            if (catalog.AgeProfileDefs.TryGetValue(member.age_profile_id, out var ageProfile))
            {
                StringName stageId = member.effective_age_stage_id != ""
                    ? member.effective_age_stage_id : member.natural_age_stage_id;
                foreach (var stage in ageProfile.StageRules)
                    if (stage.StageId == stageId)
                    {
                        context.SetEffectiveAgeStage(stage, member.effective_age_stage_source_type,
                            member.effective_age_stage_source_id);
                        break;
                    }
            }
            RacialGrowthRules.ApplyAttributeSources(context, member, catalog);
            context.trait_attribute_modifiers = CharacterTraitService.ResolveIdentityAttributeModifiers(
                context, catalog.TraitDefs.Values, member.trait_instances
            );
        }
        return context;
    }

    internal static bool InitializeCreationGrowth(
        PartyMemberState member,
        ProgressionIdentityCatalogData catalog,
        int creationWorldStep,
        IReadOnlyDictionary<StringName, SkillDefinition> skills = null
    )
    {
        if (member == null || catalog == null || creationWorldStep < 0)
            return false;
        member.SetAgeYearBoundary(creationWorldStep);
        if (member.progression != null)
        {
            member.progression.PracticeState.Mp.LastSettledWorldStep = creationWorldStep;
            member.progression.PracticeState.Mp.AttunementRemainingSteps = 0;
            member.progression.PracticeState.Aura.LastSettledWorldStep = creationWorldStep;
            member.progression.PracticeState.Aura.AttunementRemainingSteps = 0;
            if (skills != null)
                RandomStartingSkillResourceSupportService.ReconcileInitialPracticeBindings(member.progression, skills);
        }
        RacialGrowthProfileDefinition profile = RacialGrowthRules.ResolveGrowthProfile(
            catalog,
            member.race_id,
            member.subrace_id
        );
        return profile == null
            ? member.SetRacialGrowth("", 0, 0)
            : member.SetRacialGrowth(
                profile.ProfileId,
                profile.InitialPoints,
                creationWorldStep
            );
    }

    public static int MapRerollCountToHiddenLuckAtBirth(int rerollCount) =>
        _map_integer_reroll_count(rerollCount);

    public bool BakeHiddenLuckAtBirth(
        AttributeService attributeService,
        int rerollCount,
        StringName sourceId = default
    )
    {
        if (attributeService == null)
            return false;
        sourceId = sourceId == "" ? DefaultSourceId : sourceId;
        int targetHL = MapRerollCountToHiddenLuckAtBirth(rerollCount);
        int currentHL = attributeService.GetBaseValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.HiddenLuckAtBirth));
        int delta = targetHL - currentHL;
        if (delta == 0)
            return true;
        return attributeService.ApplyPermanentAttributeChange(
            UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.HiddenLuckAtBirth),
            delta,
            new AttributePermanentChangeSource(
                AttributePermanentChangeSourceKind.CharacterCreation,
                sourceId,
                true
            )
        );
    }

    private static int _map_integer_reroll_count(int rc)
    {
        if (rc <= 0)
            return HIDDEN_LUCK_AT_BIRTH_MAX;
        if (rc >= MAXIMUM_REROLL_TIER_MINIMUM)
            return HIDDEN_LUCK_AT_BIRTH_MIN;
        return 2 - rc.ToString().Length;
    }

    private static bool TryReadRerollCount(Godot.Collections.Dictionary payload, out int rerollCount)
    {
        rerollCount = 0;
        if (payload == null || !payload.ContainsKey("reroll_count"))
            return true;
        var value = payload["reroll_count"];
        if (value.VariantType != Variant.Type.Int)
        {
            return false;
        }
        rerollCount = value.AsInt32();
        return true;
    }

    private static bool _apply_identity_payload_to_member(
        PartyMemberState ms,
        Godot.Collections.Dictionary payload,
        ProgressionContentSourceRef pcs,
        int creationWorldStep
    )
    {
        bool srf = _payload_requires_body_size_identity_source(payload);
        ms.SetIdentity(
            _rpsn(payload, "race_id", ms.race_id, false),
            _rpsn(payload, "subrace_id", ms.subrace_id, false)
        );
        ms.SetAgeProjection(
            _rpnni(payload, "age_years", ms.age_years),
            ms.biological_age_years,
            ms.astral_memory_years,
            _rpnni(payload, "birth_at_world_step", ms.birth_at_world_step)
        );
        AgeProfileDefinition ageProfile = RacialGrowthRules.ResolveAgeProfile(
            pcs.IdentityCatalog,
            ms.race_id,
            ms.subrace_id
        );
        if (!TryResolveCreationAgeStage(ageProfile, ms.age_years, out StringName naturalStageId))
            return false;
        ms.SetAgeStageProjection(
            ageProfile.ProfileId,
            naturalStageId,
            naturalStageId,
            "",
            ""
        );
        ms.SetVersatilityPick(_rpsn(payload, "versatility_pick", ms.versatility_pick, true));
        ms.SetOriginId(_rpsn(payload, "origin_id", ms.origin_id, true));
        if (
            payload.ContainsKey("active_stage_advancement_modifier_ids")
            && payload["active_stage_advancement_modifier_ids"].VariantType == Variant.Type.Array
        )
            ms.SetActiveStageAdvancementModifierIds(
                ProgressionDataUtils.to_string_name_array(
                    payload["active_stage_advancement_modifier_ids"]
                )
            );
        if (!ms.SetBloodline(
            _rpsn(payload, "bloodline_id", ms.bloodline_id, true),
            _rpsn(payload, "bloodline_stage_id", ms.bloodline_stage_id, true)
        ))
            return false;
        StringName ascensionId = _rpsn(payload, "ascension_id", ms.ascension_id, true);
        StringName ascensionStageId = _rpsn(payload, "ascension_stage_id", ms.ascension_stage_id, true);
        int ascensionStartedAtWorldStep =
            payload.ContainsKey("ascension_started_at_world_step")
            && payload["ascension_started_at_world_step"].VariantType == Variant.Type.Int
                ? Mathf.Max(
                payload["ascension_started_at_world_step"].AsInt32(),
                -1
            )
                : ms.ascension_started_at_world_step;
        StringName originalRaceIdBeforeAscension = _rpsn(
            payload,
            "original_race_id_before_ascension",
            ms.original_race_id_before_ascension,
            true
        );
        if (!ms.SetAscension(
            ascensionId,
            ascensionStageId,
            ascensionStartedAtWorldStep,
            originalRaceIdBeforeAscension
        ))
            return false;
        ms.SetAgeProjection(ms.age_years, ms.age_years, 0, ms.birth_at_world_step);
        if (!InitializeCreationGrowth(ms, pcs.IdentityCatalog, creationWorldStep))
            return false;
        if (srf)
            return pcs.RefreshMemberBodySize(ms);
        return true;
    }

    private static bool _validate_payload_identity_before_mutation(
        PartyMemberState ms,
        Godot.Collections.Dictionary payload,
        ProgressionContentSourceRef pcs
    )
    {
        foreach (string field in CREATION_OWNED_GROWTH_FIELDS)
            if (payload.ContainsKey(field))
                return false;
        if (!pcs.HasSource)
            return false;
        foreach (string field in new[] { "origin_id", "versatility_pick" })
            if (payload.ContainsKey(field)
                && payload[field].VariantType != Variant.Type.String
                && payload[field].VariantType != Variant.Type.StringName)
                return false;
        if (PayloadHasInvalidIdentityPairs(ms, payload))
            return false;
        var c = _build_identity_candidate_from_payload(ms, payload);
        if (!ValidateAndApplyCreationAgeCandidate(c, payload, pcs.IdentityCatalog))
            return false;
        if (!InitializeCreationGrowth(c, pcs.IdentityCatalog, 0))
            return false;
        var errors = pcs.ValidateMemberIdentity(c);
        if (errors.Count > 0)
            return false;
        if (c.origin_id == "" && CharacterCreationIdentityOptionService.CollectOriginIdsForRace(
            pcs.IdentityCatalog, c.race_id).Count > 0)
            return false;
        return pcs.ResolveBodySizeCategory(c) != "";
    }

    private static PartyMemberState _build_identity_candidate_from_payload(
        PartyMemberState ms,
        Godot.Collections.Dictionary payload
    )
    {
        var c = new PartyMemberState { member_id = ms.member_id };
        c.SetIdentity(
            _rpsn(payload, "race_id", ms.race_id, false),
            _rpsn(payload, "subrace_id", ms.subrace_id, false)
        );
        c.SetBloodline(
            _rpsn(payload, "bloodline_id", ms.bloodline_id, true),
            _rpsn(payload, "bloodline_stage_id", ms.bloodline_stage_id, true)
        );
        c.SetOriginId(_rpsn(payload, "origin_id", ms.origin_id, true));
        c.SetVersatilityPick(_rpsn(payload, "versatility_pick", ms.versatility_pick, true));
        c.SetAscension(
            _rpsn(payload, "ascension_id", ms.ascension_id, true),
            _rpsn(payload, "ascension_stage_id", ms.ascension_stage_id, true),
            ms.ascension_started_at_world_step,
            ms.original_race_id_before_ascension
        );
        return c;
    }

    private static bool ValidateAndApplyCreationAgeCandidate(
        PartyMemberState candidate,
        Godot.Collections.Dictionary payload,
        ProgressionIdentityCatalogData catalog
    )
    {
        if (candidate == null || payload == null || catalog == null)
            return false;
        foreach (string field in new[]
        {
            "age_years",
            "birth_at_world_step",
            "biological_age_years",
            "astral_memory_years",
        })
        {
            if (payload.ContainsKey(field) && payload[field].VariantType != Variant.Type.Int)
                return false;
        }
        foreach (string field in new[]
        {
            "age_profile_id",
            "natural_age_stage_id",
            "effective_age_stage_id",
            "effective_age_stage_source_type",
            "effective_age_stage_source_id",
        })
        {
            if (
                payload.ContainsKey(field)
                && payload[field].VariantType != Variant.Type.String
                && payload[field].VariantType != Variant.Type.StringName
            )
                return false;
        }

        int ageYears = _rpnni(payload, "age_years", candidate.age_years);
        if (
            payload.ContainsKey("biological_age_years")
            && payload["biological_age_years"].AsInt32() != ageYears
        )
            return false;
        if (
            payload.ContainsKey("astral_memory_years")
            && payload["astral_memory_years"].AsInt32() != 0
        )
            return false;

        AgeProfileDefinition ageProfile = RacialGrowthRules.ResolveAgeProfile(
            catalog,
            candidate.race_id,
            candidate.subrace_id
        );
        if (ageProfile == null)
            return false;
        if (!TryResolveCreationAgeStage(ageProfile, ageYears, out StringName naturalStageId))
            return false;
        if (
            payload.ContainsKey("age_profile_id")
            && _rpsn(payload, "age_profile_id", "", true) != ageProfile.ProfileId
        )
            return false;
        foreach (string stageField in new[] { "natural_age_stage_id", "effective_age_stage_id" })
            if (
                payload.ContainsKey(stageField)
                && _rpsn(payload, stageField, "", true) != naturalStageId
            )
                return false;
        foreach (string sourceField in new[]
        {
            "effective_age_stage_source_type",
            "effective_age_stage_source_id",
        })
            if (
                payload.ContainsKey(sourceField)
                && _rpsn(payload, sourceField, "", true) != ""
            )
                return false;

        int birthAtWorldStep = _rpnni(
            payload,
            "birth_at_world_step",
            candidate.birth_at_world_step
        );
        candidate.SetAgeProjection(ageYears, ageYears, 0, birthAtWorldStep);
        candidate.SetAgeStageProjection(
            ageProfile.ProfileId,
            naturalStageId,
            naturalStageId,
            "",
            ""
        );
        return true;
    }

    private static bool TryResolveCreationAgeStage(
        AgeProfileDefinition profile,
        int ageYears,
        out StringName stageId
    )
    {
        stageId = "";
        if (profile == null)
            return false;
        StringName naturalStageId = RacialGrowthRules.ResolveNaturalAgeStage(profile, ageYears);
        if (
            naturalStageId == ""
            || !ContainsId(profile.CreationStageIds, naturalStageId)
            || !profile.DefaultAgeByStage.TryGetValue(naturalStageId, out int defaultAge)
            || defaultAge != ageYears
        )
        {
            return false;
        }
        stageId = naturalStageId;
        return true;
    }

    private static bool ContainsId(IReadOnlyList<StringName> values, StringName expected)
    {
        if (values == null)
            return false;
        foreach (StringName value in values)
            if (value == expected)
                return true;
        return false;
    }

    private static bool PayloadHasInvalidIdentityPairs(
        PartyMemberState ms,
        Godot.Collections.Dictionary payload
    )
    {
        StringName bloodlineId = _rpsn(payload, "bloodline_id", ms.bloodline_id, true);
        StringName bloodlineStageId = _rpsn(
            payload,
            "bloodline_stage_id",
            ms.bloodline_stage_id,
            true
        );
        if ((bloodlineId == "") != (bloodlineStageId == ""))
            return true;

        StringName ascensionId = _rpsn(payload, "ascension_id", ms.ascension_id, true);
        StringName ascensionStageId = _rpsn(
            payload,
            "ascension_stage_id",
            ms.ascension_stage_id,
            true
        );
        return (ascensionId == "") != (ascensionStageId == "");
    }

    private static bool _payload_requires_body_size_identity_source(
        Godot.Collections.Dictionary payload
    )
    {
        foreach (string fn in IDENTITY_BODY_SIZE_SOURCE_FIELDS)
            if (payload.ContainsKey(fn))
                return true;
        return false;
    }

    private static StringName _rpsn(
        Godot.Collections.Dictionary payload,
        string fn,
        StringName fb,
        bool ae
    )
    {
        if (!payload.ContainsKey(fn))
            return fb;
        var v = payload[fn];
        if (v.VariantType != Variant.Type.String && v.VariantType != Variant.Type.StringName)
            return fb;
        var p = ProgressionDataUtils.to_string_name(v);
        if (p == "" && !ae)
            return fb;
        return p;
    }

    private static int _rpnni(Godot.Collections.Dictionary payload, string fn, int fb)
    {
        if (!payload.ContainsKey(fn) || payload[fn].VariantType != Variant.Type.Int)
            return fb;
        return Mathf.Max(payload[fn].AsInt32(), 0);
    }

    private readonly struct ProgressionContentSourceRef
    {
        internal static readonly ProgressionContentSourceRef Empty = new();

        private readonly ProgressionIdentityCatalogData _identityCatalog;

        private ProgressionContentSourceRef(ProgressionIdentityCatalogData identityCatalog)
        {
            _identityCatalog = identityCatalog;
        }

        internal bool HasSource => _identityCatalog != null;
        internal ProgressionIdentityCatalogData IdentityCatalog => _identityCatalog;

        internal static ProgressionContentSourceRef FromIdentityCatalog(
            ProgressionIdentityCatalogData contentSource
        )
        {
            return contentSource != null ? new ProgressionContentSourceRef(contentSource) : Empty;
        }

        internal IReadOnlyList<string> ValidateMemberIdentity(PartyMemberState memberState)
        {
            return IdentityPayloadValidator.ValidateMemberIdentityTyped(
                memberState,
                _identityCatalog
            );
        }

        internal StringName ResolveBodySizeCategory(PartyMemberState memberState)
        {
            return IdentityPayloadValidator.ResolveBodySizeCategoryForMemberTyped(
                memberState,
                _identityCatalog
            );
        }

        internal bool RefreshMemberBodySize(PartyMemberState memberState)
        {
            return IdentityPayloadValidator.RefreshMemberBodySizeFromIdentityTyped(
                memberState,
                _identityCatalog
            );
        }
    }
}
