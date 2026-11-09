using System.Collections.Generic;
using Godot;

public partial class PartyMemberState
{
    private static readonly string[] TO_DICT_FIELDS =
    {
        "member_id",
        "display_name",
        "faction_id",
        "portrait_id",
        "progression",
        "equipment_state",
        "control_mode",
        "current_hp",
        "current_mp",
        "current_aura",
        "starting_boon",
        "is_dead",
        "race_id",
        "subrace_id",
        "origin_id",
        "racial_growth_profile_id",
        "racial_growth_points",
        "racial_growth_year_boundary_world_step",
        "age_year_boundary_world_step",
        "age_years",
        "birth_at_world_step",
        "age_profile_id",
        "natural_age_stage_id",
        "effective_age_stage_id",
        "effective_age_stage_source_type",
        "effective_age_stage_source_id",
        "body_size",
        "body_size_category",
        "versatility_pick",
        "active_stage_advancement_modifier_ids",
        "bloodline_id",
        "bloodline_stage_id",
        "ascension_id",
        "ascension_stage_id",
        "ascension_started_at_world_step",
        "original_race_id_before_ascension",
        "biological_age_years",
        "astral_memory_years",
        "trait_instances",
        "contingency_matrix_setups",
    };

    public StringName member_id = "";
    public string display_name = "";
    public StringName faction_id = "player";
    public StringName portrait_id = "";
    public UnitProgress progression;
    public EquipmentState equipment_state = new EquipmentState();
    public List<TraitInstanceState> trait_instances = new();
    public StringName control_mode = "manual";
    internal BattleUnitControlMode ControlModeKind
    {
        get => BattleTypedNames.ToControlMode(control_mode);
        set => control_mode = BattleTypedNames.ToStringName(value);
    }
    public int current_hp { get; internal set; } = 1;
    public int current_mp { get; internal set; }
    public int current_aura { get; internal set; }
    internal StartingBoonReceipt StartingBoon { get; set; }
    public bool is_dead => current_hp <= 0;
    public StringName race_id { get; internal set; } = "human";
    public StringName subrace_id { get; internal set; } = "common_human";
    public StringName origin_id { get; internal set; } = "";
    public StringName racial_growth_profile_id { get; internal set; } = "";
    public int racial_growth_points { get; internal set; }
    public int racial_growth_year_boundary_world_step { get; internal set; }
    public int age_year_boundary_world_step { get; internal set; }
    public int age_years { get; internal set; } = 24;
    public int birth_at_world_step { get; internal set; }
    public StringName age_profile_id { get; internal set; } = "human_age_profile";
    public StringName natural_age_stage_id { get; internal set; } = "adult";
    public StringName effective_age_stage_id { get; internal set; } = "adult";
    public StringName effective_age_stage_source_type { get; internal set; } = "";
    public StringName effective_age_stage_source_id { get; internal set; } = "";
    public int body_size { get; internal set; } = 2;
    public StringName body_size_category { get; internal set; } = "medium";
    public StringName versatility_pick { get; internal set; } = "";
    public StringNameList active_stage_advancement_modifier_ids { get; internal set; } = new();
    public StringName bloodline_id { get; internal set; } = "";
    public StringName bloodline_stage_id { get; internal set; } = "";
    public StringName ascension_id { get; internal set; } = "";
    public StringName ascension_stage_id { get; internal set; } = "";
    public int ascension_started_at_world_step { get; internal set; } = -1;
    public StringName original_race_id_before_ascension { get; internal set; } = "";
    public int biological_age_years { get; internal set; } = 24;
    public int astral_memory_years { get; internal set; }
    private List<ContingencyMatrixSetupState> _contingencyMatrixSetups = new();

    public PartyMemberState()
    {
        progression = new UnitProgress();
    }

    internal IReadOnlyList<ContingencyMatrixSetupState> GetContingencySetupsTyped()
    {
        List<ContingencyMatrixSetupState> result = new();
        foreach (ContingencyMatrixSetupState setup in _contingencyMatrixSetups)
            if (setup != null)
                result.Add(setup.DuplicateState());
        return result;
    }

    internal bool TryGetContingencySetupTyped(
        StringName setupId,
        out ContingencyMatrixSetupState setup
    )
    {
        setup = null;
        if (setupId == "")
            return false;
        foreach (ContingencyMatrixSetupState candidate in _contingencyMatrixSetups)
        {
            if (candidate == null || candidate.SetupId != setupId)
                continue;
            setup = candidate.DuplicateState();
            return true;
        }
        return false;
    }

    internal int GetTotalReservedMpMax()
    {
        int total = 0;
        foreach (ContingencyMatrixSetupState setup in _contingencyMatrixSetups)
            if (setup != null && setup.Charged)
                total += Mathf.Max(setup.ReservedMpMax, 0);
        return total;
    }

    internal int GetChargedContingencySetupCount()
    {
        int count = 0;
        foreach (ContingencyMatrixSetupState setup in _contingencyMatrixSetups)
            if (setup != null && setup.Charged)
                count += 1;
        return count;
    }

    internal PartyMemberState WithContingencySetupsForMutation(
        IReadOnlyList<ContingencyMatrixSetupState> setups
    )
    {
        PartyMemberState copy = DuplicateState();
        copy._contingencyMatrixSetups = DuplicateContingencySetups(setups);
        return copy;
    }

    public PartyMemberState DuplicateState()
    {
        return new PartyMemberState
        {
            member_id = member_id,
            display_name = display_name,
            faction_id = faction_id,
            portrait_id = portrait_id,
            progression = progression?.DuplicateState() ?? new UnitProgress(),
            equipment_state = equipment_state?.DuplicateState() ?? new EquipmentState(),
            control_mode = control_mode,
            current_hp = current_hp,
            current_mp = current_mp,
            current_aura = current_aura,
            StartingBoon = StartingBoon,
            race_id = race_id,
            subrace_id = subrace_id,
            origin_id = origin_id,
            racial_growth_profile_id = racial_growth_profile_id,
            racial_growth_points = racial_growth_points,
            racial_growth_year_boundary_world_step = racial_growth_year_boundary_world_step,
            age_year_boundary_world_step = age_year_boundary_world_step,
            age_years = age_years,
            birth_at_world_step = birth_at_world_step,
            age_profile_id = age_profile_id,
            natural_age_stage_id = natural_age_stage_id,
            effective_age_stage_id = effective_age_stage_id,
            effective_age_stage_source_type = effective_age_stage_source_type,
            effective_age_stage_source_id = effective_age_stage_source_id,
            body_size = body_size,
            body_size_category = body_size_category,
            versatility_pick = versatility_pick,
            active_stage_advancement_modifier_ids =
                active_stage_advancement_modifier_ids?.Duplicate() ?? new StringNameList(),
            bloodline_id = bloodline_id,
            bloodline_stage_id = bloodline_stage_id,
            ascension_id = ascension_id,
            ascension_stage_id = ascension_stage_id,
            ascension_started_at_world_step = ascension_started_at_world_step,
            original_race_id_before_ascension = original_race_id_before_ascension,
            biological_age_years = biological_age_years,
            astral_memory_years = astral_memory_years,
            trait_instances = TraitInstanceCollection.Duplicate(trait_instances),
            _contingencyMatrixSetups = DuplicateContingencySetups(_contingencyMatrixSetups),
        };
    }

    public int GetHiddenLuckAtBirth()
    {
        var a = _get_unit_base_attributes();
        return a?.GetHiddenLuckAtBirth() ?? 0;
    }

    public int GetFaithLuckBonus()
    {
        var a = _get_unit_base_attributes();
        return a?.GetFaithLuckBonus() ?? 0;
    }

    public int GetEffectiveLuck()
    {
        var a = _get_unit_base_attributes();
        return a?.GetEffectiveLuck() ?? 0;
    }

    public int GetCombatLuckScore()
    {
        var a = _get_unit_base_attributes();
        return a?.GetCombatLuckScore() ?? 0;
    }

    public int GetDropLuck()
    {
        var a = _get_unit_base_attributes();
        return a?.GetDropLuck() ?? 0;
    }

    public int GetCurrentHp() => current_hp;

    public int GetCurrentMp() => current_mp;

    public int GetCurrentAura() => current_aura;

    public bool IsDead() => is_dead;

    public void SetCurrentHp(int hp)
    {
        current_hp = Mathf.Max(hp, 0);
    }

    public void SetCurrentMp(int mp)
    {
        current_mp = Mathf.Max(mp, 0);
    }

    public void SetCurrentAura(int aura)
    {
        current_aura = Mathf.Max(aura, 0);
    }

    public void SetVitals(int hp, int mp, int aura)
    {
        current_hp = Mathf.Max(hp, 0);
        current_mp = Mathf.Max(mp, 0);
        current_aura = Mathf.Max(aura, 0);
    }

    public void ClampVitals(int hpMax, int mpMax, int auraMax)
    {
        current_hp = ClampResource(current_hp, hpMax);
        current_mp = ClampResource(current_mp, mpMax);
        current_aura = ClampResource(current_aura, auraMax);
    }

    public void RestoreVitals(int hpMax, int mpMax, int auraMax)
    {
        SetVitals(Mathf.Max(hpMax, 1), Mathf.Max(mpMax, 0), Mathf.Max(auraMax, 0));
    }

    public void MarkDead()
    {
        current_hp = 0;
        current_mp = 0;
        current_aura = 0;
    }

    public void ReviveWithVitals(int hp, int mp, int aura)
    {
        SetVitals(Mathf.Max(hp, 1), mp, aura);
    }

    public void SetIdentity(StringName raceId, StringName subraceId)
    {
        if (raceId != "")
            race_id = raceId;
        if (subraceId != "")
            subrace_id = subraceId;
    }

    public void SetOriginId(StringName originId)
    {
        origin_id = originId;
    }

    public bool SetRacialGrowth(StringName profileId, int points, int yearBoundaryWorldStep)
    {
        if (points < 0 || yearBoundaryWorldStep < 0
            || (profileId == "" && (points != 0 || yearBoundaryWorldStep != 0)))
            return false;
        racial_growth_profile_id = profileId;
        racial_growth_points = points;
        racial_growth_year_boundary_world_step = yearBoundaryWorldStep;
        return true;
    }

    public bool SetAgeYearBoundary(int worldStep)
    {
        if (worldStep < 0)
            return false;
        age_year_boundary_world_step = worldStep;
        return true;
    }

    public void SetAgeProjection(
        int ageYears,
        int biologicalAgeYears,
        int astralMemoryYears,
        int birthAtWorldStep
    )
    {
        age_years = Mathf.Max(ageYears, 0);
        biological_age_years = Mathf.Max(biologicalAgeYears, 0);
        astral_memory_years = Mathf.Max(astralMemoryYears, 0);
        birth_at_world_step = Mathf.Max(birthAtWorldStep, 0);
    }

    public void SetAgeStageProjection(
        StringName ageProfileId,
        StringName naturalAgeStageId,
        StringName effectiveAgeStageId,
        StringName effectiveAgeStageSourceType,
        StringName effectiveAgeStageSourceId
    )
    {
        if (ageProfileId != "")
            age_profile_id = ageProfileId;
        if (naturalAgeStageId != "")
            natural_age_stage_id = naturalAgeStageId;
        SetEffectiveAgeStage(
            effectiveAgeStageId,
            effectiveAgeStageSourceType,
            effectiveAgeStageSourceId
        );
    }

    public void SetEffectiveAgeStage(
        StringName stageId,
        StringName sourceType,
        StringName sourceId
    )
    {
        if (stageId != "")
            effective_age_stage_id = stageId;
        effective_age_stage_source_type = sourceType;
        effective_age_stage_source_id = sourceId;
    }

    public void SetVersatilityPick(StringName versatilityPick)
    {
        versatility_pick = versatilityPick;
    }

    public void SetActiveStageAdvancementModifierIds(IEnumerable<StringName> modifierIds)
    {
        active_stage_advancement_modifier_ids = new StringNameList();
        if (modifierIds == null)
            return;

        HashSet<StringName> seen = new();
        foreach (StringName modifierId in modifierIds)
        {
            if (modifierId == "" || !seen.Add(modifierId))
                continue;
            active_stage_advancement_modifier_ids.Add(modifierId);
        }
    }

    public bool SetBodySizeCategory(StringName category)
    {
        if (!BodySizeContentRules.IsValidBodySizeCategory(category))
            return false;
        body_size_category = category;
        body_size = BodySizeContentRules.GetBodySizeForCategory(category);
        return true;
    }

    public bool SetBloodline(StringName bloodlineId, StringName stageId)
    {
        if ((bloodlineId == "") != (stageId == ""))
            return false;
        bloodline_id = bloodlineId;
        bloodline_stage_id = bloodlineId == "" ? "" : stageId;
        return true;
    }

    public void ClearBloodline()
    {
        bloodline_id = "";
        bloodline_stage_id = "";
    }

    public bool SetAscension(
        StringName ascensionId,
        StringName stageId,
        int startedAtWorldStep,
        StringName originalRaceIdBeforeAscension
    )
    {
        if ((ascensionId == "") != (stageId == ""))
            return false;
        ascension_id = ascensionId;
        ascension_stage_id = ascensionId == "" ? "" : stageId;
        ascension_started_at_world_step = ascensionId == ""
            ? -1
            : Mathf.Max(startedAtWorldStep, 0);
        original_race_id_before_ascension = ascensionId == ""
            ? ""
            : originalRaceIdBeforeAscension;
        return true;
    }

    public void ClearAscension()
    {
        ascension_id = "";
        ascension_stage_id = "";
        ascension_started_at_world_step = -1;
        original_race_id_before_ascension = "";
    }

    public Godot.Collections.Dictionary ToDictionary()
    {
        return new Godot.Collections.Dictionary
        {
            { "member_id", (string)member_id },
            { "display_name", display_name },
            { "faction_id", (string)faction_id },
            { "portrait_id", (string)portrait_id },
            { "progression", progression?.ToDictionary() ?? new Godot.Collections.Dictionary() },
            { "equipment_state", equipment_state?.ToDictionary() ?? new Godot.Collections.Dictionary() },
            { "control_mode", (string)control_mode },
            { "current_hp", current_hp },
            { "current_mp", current_mp },
            { "current_aura", current_aura },
            {
                "starting_boon",
                StartingBoon?.ToDictionary() ?? new Godot.Collections.Dictionary()
            },
            { "is_dead", is_dead },
            { "race_id", (string)race_id },
            { "subrace_id", (string)subrace_id },
            { "origin_id", (string)origin_id },
            { "racial_growth_profile_id", (string)racial_growth_profile_id },
            { "racial_growth_points", racial_growth_points },
            { "racial_growth_year_boundary_world_step", racial_growth_year_boundary_world_step },
            { "age_year_boundary_world_step", age_year_boundary_world_step },
            { "age_years", age_years },
            { "birth_at_world_step", birth_at_world_step },
            { "age_profile_id", (string)age_profile_id },
            { "natural_age_stage_id", (string)natural_age_stage_id },
            { "effective_age_stage_id", (string)effective_age_stage_id },
            { "effective_age_stage_source_type", (string)effective_age_stage_source_type },
            { "effective_age_stage_source_id", (string)effective_age_stage_source_id },
            { "body_size", body_size },
            { "body_size_category", (string)body_size_category },
            { "versatility_pick", (string)versatility_pick },
            {
                "active_stage_advancement_modifier_ids",
                ProgressionDataUtils.string_name_array_to_string_array(
                    active_stage_advancement_modifier_ids
                )
            },
            { "bloodline_id", (string)bloodline_id },
            { "bloodline_stage_id", (string)bloodline_stage_id },
            { "ascension_id", (string)ascension_id },
            { "ascension_stage_id", (string)ascension_stage_id },
            { "ascension_started_at_world_step", ascension_started_at_world_step },
            { "original_race_id_before_ascension", (string)original_race_id_before_ascension },
            { "biological_age_years", biological_age_years },
            { "astral_memory_years", astral_memory_years },
            { "trait_instances", TraitInstanceCollection.ToPayloadArray(trait_instances) },
            { "contingency_matrix_setups", ContingencySetupsToPayloadArray() },
        };
    }

    internal static bool TryReadMemberPayload(object rawValue, out PartyMemberState value)
    {
        value = null;
        switch (rawValue)
        {
            case null:
                return false;
            case PartyMemberState member:
                value = member;
                return value != null;
            case Variant variantValue when variantValue.VariantType == Variant.Type.Dictionary:
                value = FromDictionary(variantValue.AsGodotDictionary());
                return value != null;
            case Godot.Collections.Dictionary payload:
                value = FromDictionary(payload);
                return value != null;
            default:
                return false;
        }
    }

    public static PartyMemberState FromDictionary(Godot.Collections.Dictionary data) =>
        FromDictionary(data, out _);

    /// <paramref name="failureReason"/> 说明是哪个字段让解码失败（成功时为空）。
    /// 上层只拿得到 "member_states[hero_01] has invalid member payload"，没有这一层就止步于此。
    public static PartyMemberState FromDictionary(
        Godot.Collections.Dictionary data,
        out string failureReason
    )
    {
        failureReason = DecodeInto(data, out PartyMemberState result);
        return result;
    }

    /// 返回空字符串表示解码成功；否则返回失败字段的说明。
    private static string DecodeInto(
        Godot.Collections.Dictionary data,
        out PartyMemberState result
    )
    {
        result = null;
        if (data.Count == 0)
            return "member: payload dictionary is empty";
        if (!_has_exact_fields(data, TO_DICT_FIELDS))
            return "member: field set does not match the current schema";
        if (!TryGetDictionary(data, "progression", out Godot.Collections.Dictionary progData))
            return "progression: expected a dictionary";
        if (!TryGetDictionary(data, "equipment_state", out Godot.Collections.Dictionary esData))
            return "equipment_state: expected a dictionary";
        var memberId = _parse_string_name_field(data["member_id"], false, out bool o1);
        if (!o1)
            return "member_id: not a usable string name";
        if (!TryGetStrictString(data, "display_name", out string displayName))
            return "display_name: expected a string";
        if (displayName.StripEdges().Length == 0)
            return "display_name: must not be blank";
        var factionId = _parse_string_name_field(data["faction_id"], false, out bool o2);
        if (!o2)
            return "faction_id: not a usable string name";
        var portraitId = _parse_string_name_field(data["portrait_id"], true, out bool o3);
        if (!o3)
            return "portrait_id: not a usable string name";
        var ctrl = _parse_string_name_field(data["control_mode"], false, out bool o4);
        if (!o4)
            return "control_mode: not a usable string name";
        if (BattleTypedNames.ToControlMode(ctrl) == BattleUnitControlMode.Unknown)
            return $"control_mode: '{ctrl}' is not a known control mode";
        if (!TryGetStrictInt(data, "current_hp", out int currentHp))
            return "current_hp: expected an int";
        if (currentHp < 0)
            return $"current_hp: {currentHp} is out of range";
        if (!TryGetStrictInt(data, "current_mp", out int currentMp))
            return "current_mp: expected an int";
        if (currentMp < 0)
            return $"current_mp: {currentMp} is out of range";
        if (!TryGetStrictInt(data, "current_aura", out int currentAura))
            return "current_aura: expected an int";
        if (currentAura < 0)
            return $"current_aura: {currentAura} is out of range";
        if (
            !StartingBoonReceipt.TryFromPayload(
                data["starting_boon"],
                out StartingBoonReceipt startingBoon,
                out string startingBoonFailure
            )
        )
            return startingBoonFailure;
        if (!TryReadBoolField(data, "is_dead", out bool isDeadValue))
            return "is_dead: expected a bool";
        if (isDeadValue != (currentHp <= 0))
            return $"is_dead: {isDeadValue} contradicts current_hp={currentHp}";
        var raceId = _parse_string_name_field(data["race_id"], false, out bool o5);
        if (!o5)
            return "race_id: not a usable string name";
        var subraceId = _parse_string_name_field(data["subrace_id"], false, out bool o6);
        if (!o6)
            return "subrace_id: not a usable string name";
        var originId = _parse_string_name_field(data["origin_id"], true, out bool originOk);
        if (!originOk)
            return "origin_id: not a usable string name";
        var growthProfileId = _parse_string_name_field(data["racial_growth_profile_id"], true, out bool growthProfileOk);
        if (!growthProfileOk)
            return "racial_growth_profile_id: not a usable string name";
        if (!TryGetStrictInt(data, "racial_growth_points", out int growthPoints) || growthPoints < 0)
            return "racial_growth_points: expected a nonnegative int";
        if (!TryGetStrictInt(data, "racial_growth_year_boundary_world_step", out int growthYearBoundary) || growthYearBoundary < 0)
            return "racial_growth_year_boundary_world_step: expected a nonnegative int";
        if (growthProfileId == "" && (growthPoints != 0 || growthYearBoundary != 0))
            return "racial_growth_profile_id: required for nonempty growth state";
        if (!TryGetStrictInt(data, "age_year_boundary_world_step", out int ageYearBoundary) || ageYearBoundary < 0)
            return "age_year_boundary_world_step: expected a nonnegative int";
        if (!TryGetStrictInt(data, "age_years", out int ageYears))
            return "age_years: expected an int";
        if (ageYears < 0)
            return $"age_years: {ageYears} is out of range";
        if (!TryGetStrictInt(data, "birth_at_world_step", out int birthAtWorldStep))
            return "birth_at_world_step: expected an int";
        if (birthAtWorldStep < 0)
            return $"birth_at_world_step: {birthAtWorldStep} is out of range";
        var ageProfId = _parse_string_name_field(data["age_profile_id"], false, out bool o7);
        if (!o7)
            return "age_profile_id: not a usable string name";
        var natAgeStage = _parse_string_name_field(
            data["natural_age_stage_id"],
            false,
            out bool o8
        );
        if (!o8)
            return "natural_age_stage_id: not a usable string name";
        var effAgeStage = _parse_string_name_field(
            data["effective_age_stage_id"],
            false,
            out bool o9
        );
        if (!o9)
            return "effective_age_stage_id: not a usable string name";
        var effAgeSrcType = _parse_string_name_field(
            data["effective_age_stage_source_type"],
            true,
            out bool o10
        );
        if (!o10)
            return "effective_age_stage_source_type: not a usable string name";
        var effAgeSrcId = _parse_string_name_field(
            data["effective_age_stage_source_id"],
            true,
            out bool o11
        );
        if (!o11)
            return "effective_age_stage_source_id: not a usable string name";
        if (!TryGetStrictInt(data, "body_size", out int bsVal))
            return "body_size: expected an int";
        if (bsVal < 1)
            return $"body_size: {bsVal} must be >= 1";
        var bsCat = _parse_string_name_field(data["body_size_category"], false, out bool o12);
        if (!o12)
            return "body_size_category: not a usable string name";
        if (!BodySizeContentRules.IsValidBodySizeCategory(bsCat))
            return $"body_size_category: '{bsCat}' is not a known category";
        if (!BodySizeContentRules.BodySizeMatchesCategory(bsCat, bsVal))
            return $"body_size_category: '{bsCat}' does not match body_size={bsVal}";
        var versPick = _parse_string_name_field(data["versatility_pick"], true, out bool o13);
        if (!o13)
            return "versatility_pick: not a usable string name";
        if (!TryGetArray(
                data,
                "active_stage_advancement_modifier_ids",
                out Godot.Collections.Array activeStageModifierIdValues
            ))
            return "active_stage_advancement_modifier_ids: expected an array";
        var asami = _parse_unique_string_name_array(activeStageModifierIdValues);
        if (asami == null)
            return "active_stage_advancement_modifier_ids: not a unique string-name array";
        var blId = _parse_string_name_field(data["bloodline_id"], true, out bool o14);
        if (!o14)
            return "bloodline_id: not a usable string name";
        var blStId = _parse_string_name_field(data["bloodline_stage_id"], true, out bool o15);
        if (!o15)
            return "bloodline_stage_id: not a usable string name";
        var ascId = _parse_string_name_field(data["ascension_id"], true, out bool o16);
        if (!o16)
            return "ascension_id: not a usable string name";
        var ascStId = _parse_string_name_field(data["ascension_stage_id"], true, out bool o17);
        if (!o17)
            return "ascension_stage_id: not a usable string name";
        if (
            !TryGetStrictInt(
                data,
                "ascension_started_at_world_step",
                out int ascensionStartedAtWorldStep
            )
        )
            return "ascension_started_at_world_step: expected an int";
        if (ascensionStartedAtWorldStep < -1)
            return $"ascension_started_at_world_step: {ascensionStartedAtWorldStep} must be >= -1";
        var origRace = _parse_string_name_field(
            data["original_race_id_before_ascension"],
            true,
            out bool o18
        );
        if (!o18)
            return "original_race_id_before_ascension: not a usable string name";
        if (!TryGetStrictInt(data, "biological_age_years", out int biologicalAgeYears))
            return "biological_age_years: expected an int";
        if (biologicalAgeYears < 0)
            return $"biological_age_years: {biologicalAgeYears} is out of range";
        if (!TryGetStrictInt(data, "astral_memory_years", out int astralMemoryYears))
            return "astral_memory_years: expected an int";
        if (astralMemoryYears < 0)
            return $"astral_memory_years: {astralMemoryYears} is out of range";
        var traitInstances = TraitInstanceCollection.FromPayloadArray(
            data["trait_instances"],
            TraitSourceKind.Character
        );
        if (traitInstances == null)
            return "trait_instances: decode failed";
        if (!TryGetArray(data, "contingency_matrix_setups", out Godot.Collections.Array setupPayloads))
            return "contingency_matrix_setups: expected an array";
        List<ContingencyMatrixSetupState> contingencySetups =
            ParseContingencySetups(setupPayloads);
        if (contingencySetups == null)
            return "contingency_matrix_setups: decode failed";

        var ms = new PartyMemberState
        {
            member_id = memberId,
            display_name = displayName,
            faction_id = factionId,
            portrait_id = portraitId,
            control_mode = ctrl,
            current_hp = currentHp,
            current_mp = currentMp,
            current_aura = currentAura,
            StartingBoon = startingBoon,
            race_id = raceId,
            subrace_id = subraceId,
            origin_id = originId,
            racial_growth_profile_id = growthProfileId,
            racial_growth_points = growthPoints,
            racial_growth_year_boundary_world_step = growthYearBoundary,
            age_year_boundary_world_step = ageYearBoundary,
            age_years = ageYears,
            birth_at_world_step = birthAtWorldStep,
            age_profile_id = ageProfId,
            natural_age_stage_id = natAgeStage,
            effective_age_stage_id = effAgeStage,
            effective_age_stage_source_type = effAgeSrcType,
            effective_age_stage_source_id = effAgeSrcId,
            body_size = bsVal,
            body_size_category = bsCat,
            versatility_pick = versPick,
            active_stage_advancement_modifier_ids = asami,
            bloodline_id = blId,
            bloodline_stage_id = blStId,
            ascension_id = ascId,
            ascension_stage_id = ascStId,
            ascension_started_at_world_step = ascensionStartedAtWorldStep,
            original_race_id_before_ascension = origRace,
            biological_age_years = biologicalAgeYears,
            astral_memory_years = astralMemoryYears,
            trait_instances = traitInstances,
            _contingencyMatrixSetups = contingencySetups,
        };
        ms.progression = UnitProgress.FromDictionary(progData, out string progressionFailure);
        ms.equipment_state = EquipmentState.FromDictionary(esData);
        if (ms.progression == null)
            return $"progression: {progressionFailure}";
        if (ms.equipment_state == null)
            return "equipment_state: decode failed";
        if (ms.progression.unit_id == "")
            return "progression.unit_id: must not be empty";
        if (ms.progression.unit_id != ms.member_id)
            return $"progression.unit_id: '{ms.progression.unit_id}' != member_id '{ms.member_id}'";
        if (ms.progression.display_name.StripEdges().Length == 0)
            return "progression.display_name: must not be blank";
        result = ms;
        return "";
    }

    private UnitBaseAttributes _get_unit_base_attributes() => progression?.unit_base_attributes;

    private Godot.Collections.Array<Godot.Collections.Dictionary> ContingencySetupsToPayloadArray()
    {
        var result = new Godot.Collections.Array<Godot.Collections.Dictionary>();
        foreach (ContingencyMatrixSetupState setup in _contingencyMatrixSetups)
        {
            if (setup != null)
            {
                using GodotProjectionLease<Godot.Collections.Dictionary> lease =
                    setup.ToDictionaryLease();
                result.Add(lease.Value);
            }
        }
        return result;
    }

    private static List<ContingencyMatrixSetupState> DuplicateContingencySetups(
        IReadOnlyList<ContingencyMatrixSetupState> setups
    )
    {
        List<ContingencyMatrixSetupState> result = new();
        if (setups == null)
            return result;
        foreach (ContingencyMatrixSetupState setup in setups)
            if (setup != null)
                result.Add(setup.DuplicateState());
        return result;
    }

    private static List<ContingencyMatrixSetupState> ParseContingencySetups(
        Godot.Collections.Array setupPayloads
    )
    {
        List<ContingencyMatrixSetupState> result = new();
        HashSet<StringName> seenSetupIds = new();
        int chargedCount = 0;
        foreach (Variant rawSetup in setupPayloads)
        {
            if (rawSetup.VariantType != Variant.Type.Dictionary)
                return null;
            ContingencyMatrixSetupState setup = ContingencyMatrixSetupState.FromDictionary(
                rawSetup.AsGodotDictionary()
            );
            if (setup == null || !seenSetupIds.Add(setup.SetupId))
                return null;
            if (setup.Charged)
                chargedCount += 1;
            if (chargedCount > 1)
                return null;
            result.Add(setup);
        }
        return result;
    }

    private static int ClampResource(int value, int maxValue)
    {
        int normalizedMax = Mathf.Max(maxValue, 0);
        return normalizedMax > 0 ? Mathf.Clamp(value, 0, normalizedMax) : 0;
    }

    private static StringName _parse_string_name_field(object rawValue, bool allowEmpty, out bool ok)
    {
        ok = false;
        if (!TryAsStringLike(rawValue, out string rawText))
        {
            return new StringName("");
        }
        var p = new StringName(rawText);
        if (p == "" && !allowEmpty)
            return new StringName("");
        ok = true;
        return p;
    }

    private static StringNameList _parse_unique_string_name_array(
        Godot.Collections.Array a
    )
    {
        var r = new StringNameList();
        var s = new HashSet<StringName>();
        foreach (var raw in a)
        {
            var p = _parse_string_name_field(raw, false, out bool o);
            if (!o || !s.Add(p))
                return null;
            r.Add(p);
        }
        return r;
    }

    private static bool _has_exact_fields(
        Godot.Collections.Dictionary d,
        IReadOnlyCollection<string> e
    )
    {
        if (d.Count != e.Count)
            return false;
        HashSet<string> remainingFields = new(e);
        foreach (var k in d.Keys)
        {
            if (!TryAsStringLike(k, out string ks))
                return false;
            if (!remainingFields.Remove(ks))
                return false;
        }
        return remainingFields.Count == 0;
    }

    private static bool TryGetStrictString(
        Godot.Collections.Dictionary data,
        string key,
        out string value
    )
    {
        if (TryGetExactValue(data, key, out object rawValue)
            && TryAsStrictString(rawValue, out value))
        {
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryGetStrictInt(
        Godot.Collections.Dictionary data,
        string key,
        out int value
    )
    {
        if (TryGetExactValue(data, key, out object rawValue)
            && TryAsStrictInt(rawValue, out value))
        {
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryReadBoolField(
        Godot.Collections.Dictionary data,
        string key,
        out bool value
    )
    {
        if (TryGetExactValue(data, key, out object rawValue) && TryAsBool(rawValue, out value))
        {
            return true;
        }
        value = false;
        return false;
    }

    private static bool TryGetDictionary(
        Godot.Collections.Dictionary data,
        string key,
        out Godot.Collections.Dictionary value
    )
    {
        if (TryGetExactValue(data, key, out object rawValue)
            && TryAsDictionary(rawValue, out value))
        {
            return true;
        }
        value = new Godot.Collections.Dictionary();
        return false;
    }

    private static bool TryGetArray(
        Godot.Collections.Dictionary data,
        string key,
        out Godot.Collections.Array value
    )
    {
        if (TryGetExactValue(data, key, out object rawValue) && TryAsArray(rawValue, out value))
        {
            return true;
        }
        value = new Godot.Collections.Array();
        return false;
    }

    private static bool TryAsStringLike(object rawValue, out string value)
    {
        if (rawValue is Variant variant)
        {
            if (variant.VariantType == Variant.Type.String)
            {
                value = variant.AsString();
                return true;
            }
            if (variant.VariantType == Variant.Type.StringName)
            {
                value = variant.AsStringName().ToString();
                return true;
            }
            value = "";
            return false;
        }
        if (rawValue is string stringValue)
        {
            value = stringValue;
            return true;
        }
        if (rawValue is StringName stringNameValue)
        {
            value = stringNameValue.ToString();
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryAsStrictString(object rawValue, out string value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.String)
        {
            value = variant.AsString();
            return true;
        }
        if (rawValue is string stringValue)
        {
            value = stringValue;
            return true;
        }
        value = "";
        return false;
    }

    private static bool TryAsStrictInt(object rawValue, out int value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Int)
        {
            value = variant.AsInt32();
            return true;
        }
        if (rawValue is int intValue)
        {
            value = intValue;
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryAsBool(object rawValue, out bool value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Bool)
        {
            value = variant.AsBool();
            return true;
        }
        if (rawValue is bool boolValue)
        {
            value = boolValue;
            return true;
        }
        value = false;
        return false;
    }

    private static bool TryAsDictionary(
        object rawValue,
        out Godot.Collections.Dictionary value
    )
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Dictionary)
        {
            value = variant.AsGodotDictionary();
            return true;
        }
        if (rawValue is Godot.Collections.Dictionary dictionary)
        {
            value = dictionary;
            return true;
        }
        value = new Godot.Collections.Dictionary();
        return false;
    }

    private static bool TryAsArray(object rawValue, out Godot.Collections.Array value)
    {
        if (rawValue is Variant variant && variant.VariantType == Variant.Type.Array)
        {
            value = variant.AsGodotArray();
            return true;
        }
        if (rawValue is Godot.Collections.Array array)
        {
            value = array;
            return true;
        }
        value = new Godot.Collections.Array();
        return false;
    }

    private static bool TryGetExactValue(
        Godot.Collections.Dictionary data,
        string key,
        out object value
    )
    {
        if (data != null && data.ContainsKey(key))
        {
            value = data[key];
            return true;
        }
        value = null;
        return false;
    }
}
