using System.Collections.Generic;
using Godot;

internal enum PracticeTrackKind
{
    Unknown = 0,
    Meditation,
    Cultivation,
}

public sealed partial class PracticeGrowthService
{
    internal static readonly StringName TrackMeditation = "meditation";
    internal static readonly StringName TrackCultivation = "cultivation";
    private static readonly StringName AuraActivationSkillId = "aura_activation";
    private static readonly HashSet<StringName> PracticeTracks = new()
    {
        TrackMeditation,
        TrackCultivation,
    };

    private const int TierBasic = 0;
    private const int TierIntermediate = 1;
    private const int TierAdvanced = 2;
    private const int TierUltimate = 3;

    private static readonly StringName MpMaxAttr = "mp_max";
    private static readonly StringName AuraMaxAttr = "aura_max";

    private readonly Dictionary<StringName, SkillDefinition> _skillDefinitions = new();

    internal static StringName ToStringName(PracticeTrackKind kind)
    {
        return kind switch
        {
            PracticeTrackKind.Meditation => TrackMeditation,
            PracticeTrackKind.Cultivation => TrackCultivation,
            _ => "",
        };
    }

    internal static PracticeTrackKind ToTrackKind(StringName trackType)
    {
        if (trackType == TrackMeditation)
            return PracticeTrackKind.Meditation;
        if (trackType == TrackCultivation)
            return PracticeTrackKind.Cultivation;
        return PracticeTrackKind.Unknown;
    }

    public void Setup(
        IReadOnlyDictionary<StringName, SkillDefinition> skillDefinitions,
        IReadOnlyDictionary<StringName, ProfessionDefinition> _professionDefs
    )
    {
        _skillDefinitions.Clear();
        if (skillDefinitions == null)
            return;
        foreach (KeyValuePair<StringName, SkillDefinition> pair in skillDefinitions)
        {
            if (pair.Key != "" && pair.Value != null)
                _skillDefinitions[pair.Key] = pair.Value;
        }
    }

    public StringName GetTrackTypeForSkill(StringName skillId)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        return skillDefinition != null ? GetExclusivePracticeTrack(skillDefinition) : "";
    }

    public int GetPracticeTier(StringName skillId)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        if (skillDefinition == null)
            return -1;
        return ResolveTierValue(skillDefinition.PracticeTier);
    }

    public static int ResolveTierValue(StringName tierName)
    {
        return ResolveTierValue(SkillDefinition.ToPracticeTier(tierName));
    }

    public static StringName ResolveTierName(int tierValue)
    {
        return tierValue switch
        {
            TierBasic => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Basic),
            TierIntermediate => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Intermediate),
            TierAdvanced => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Advanced),
            TierUltimate => SkillDefinition.ToPracticeTierName(SkillPracticeTierKind.Ultimate),
            _ => "",
        };
    }

    public StringName GetActivePracticeSkill(UnitProgress unitProgress, StringName trackType)
    {
        var state = unitProgress?.PracticeState;
        StringName active = ToTrackKind(trackType) switch
        {
            PracticeTrackKind.Meditation => state?.Mp.ActiveMethodId ?? "",
            PracticeTrackKind.Cultivation => state?.Aura.ActiveMethodId ?? "",
            _ => "",
        };
        return active != "" && unitProgress.GetSkillProgress(active)?.is_learned == true
            && GetTrackTypeForSkill(active) == trackType ? active : "";
    }

    internal IReadOnlyList<StringName> GetLearnedPracticeSkills(UnitProgress progress, StringName track)
    {
        var result = new List<StringName>();
        foreach (StringName id in progress.GetSortedSkillIdsTyped())
        {
            if (progress.GetSkillProgress(id)?.is_learned == true && GetTrackTypeForSkill(id) == track)
                result.Add(id);
        }
        return result.AsReadOnly();
    }

    internal static bool SyncAuraActivationUnlock(UnitProgress progress, IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        if (!skills.ContainsKey(AuraActivationSkillId)
            || progress.GetSkillProgress(AuraActivationSkillId)?.is_learned == true
            || progress.PracticeState.Aura.ActiveMethodId == "")
            return false;
        bool qualified = progress.unit_base_attributes.GetAttributeValue(AuraMaxAttr) >= 120;
        foreach (StringName id in progress.GetSortedSkillIdsTyped())
        {
            if (qualified)
                break;
            if (progress.GetSkillProgress(id) is not { is_learned: true } learned
                || !skills.TryGetValue(id, out SkillDefinition definition)
                || GetExclusivePracticeTrack(definition) != TrackCultivation)
                continue;
            int tier = ResolveTierValue(definition.PracticeTier);
            qualified = tier > TierBasic || (tier == TierBasic && learned.skill_level >= 3);
        }
        if (!qualified)
            return false;
        progress.SetSkillProgress(new UnitSkillProgress
        {
            skill_id = AuraActivationSkillId,
            is_learned = true,
            skill_level = 1,
            granted_source_type = UnitSkillProgress.ToStringName(UnitSkillGrantSourceType.Player),
        });
        progress.UnlockCombatResource(CombatResourceIds.ToStringName(CombatResourceIdKind.Aura));
        return true;
    }

    public PracticeSkillLearnStatus GetSkillLearnedStatusTyped(
        StringName skillId,
        UnitProgress unitProgress
    )
    {
        StringName track = GetTrackTypeForSkill(skillId);
        if (track == "")
            return PracticeSkillLearnStatus.NonPractice();

        StringName active = GetActivePracticeSkill(unitProgress, track);
        if (unitProgress == null || !HasValidPracticeTier(skillId))
            return PracticeSkillLearnStatus.Practice(track, false, active);
        if (unitProgress.GetSkillProgress(skillId)?.is_learned == true)
            return PracticeSkillLearnStatus.Practice(track, false, active, "practice_already_learned");

        int tier = GetPracticeTier(skillId);
        if (tier == TierBasic)
            return PracticeSkillLearnStatus.Practice(track, true, active);

        bool hasFoundation = false;
        foreach (StringName knownId in GetLearnedPracticeSkills(unitProgress, track))
        {
            hasFoundation = true;
            if (GetPracticeTier(knownId) == tier - 1 && unitProgress.GetSkillProgress(knownId).skill_level >= 3)
                return PracticeSkillLearnStatus.Practice(track, true, active);
        }

        return PracticeSkillLearnStatus.Practice(track, false, active,
            hasFoundation ? "insufficient_practice_depth" : "basic_practice_required");
    }

    internal static void BindLearnedMethod(UnitProgress progress, SkillDefinition skill)
    {
        PracticeTrackState track = ToTrackKind(GetExclusivePracticeTrack(skill)) switch
        {
            PracticeTrackKind.Meditation => progress.PracticeState.Mp,
            PracticeTrackKind.Cultivation => progress.PracticeState.Aura,
            _ => null,
        };
        if (track == null)
            return;

        progress.PracticeState.GetOrCreateMethodState(skill.SkillId);
        if (track.ActiveMethodId == "")
            track.ActiveMethodId = skill.SkillId;
    }

    internal bool ValidateSavedMethods(UnitProgress progress, PracticeCatalogDefinition catalog, out string reason)
    {
        reason = string.Empty;
        var state = progress.PracticeState;
        foreach (StringName skillId in progress.GetSortedSkillIdsTyped())
        {
            var skill = progress.GetSkillProgress(skillId);
            if (!skill.is_learned || !catalog.Methods.TryGetValue(skillId, out var method))
                continue;

            StringName trackName = GetTrackTypeForSkill(skillId);
            if (!state.MethodStates.TryGetValue(skillId, out var methodState)
                || GetActivePracticeSkill(progress, trackName) == "")
            {
                reason = $"Learned practice '{skillId}' requires a method state and a main method for its track.";
                return false;
            }

            var resource = trackName == TrackMeditation ? PracticeGrowthResource.Mp : PracticeGrowthResource.Aura;
            for (int slot = 1; slot < PracticeMethodState.MaxSlotCount; slot++)
            {
                StringName affixId = methodState.GetCustomSlotAffix(slot);
                if (affixId != "" && !PracticeSlotRules.ValidateSlotOverride(method, GetPracticeTier(skillId),
                    skill.skill_level, methodState, state.ComprehendedAffixIds, catalog.Affixes,
                    resource, slot, affixId, out string error))
                {
                    reason = $"Practice '{skillId}' slot {slot}: {error}";
                    return false;
                }
            }
        }
        foreach (StringName methodId in state.MethodStates.Keys)
        {
            if (!catalog.Methods.ContainsKey(methodId))
            {
                reason = $"Unknown practice method '{methodId}'.";
                return false;
            }
        }
        if ((state.Mp.ActiveMethodId != "" && GetTrackTypeForSkill(state.Mp.ActiveMethodId) != TrackMeditation)
            || (state.Aura.ActiveMethodId != "" && GetTrackTypeForSkill(state.Aura.ActiveMethodId) != TrackCultivation))
        {
            reason = "Practice main method is assigned to the wrong track.";
            return false;
        }
        if (state.Focus is { } focus && (!state.MethodStates.ContainsKey(focus.SkillId)
            || GetTrackTypeForSkill(focus.SkillId) != (focus.Resource == PracticeGrowthResource.Mp ? TrackMeditation : TrackCultivation)))
        {
            reason = "Practice focus references a method outside its learned track.";
            return false;
        }
        return true;
    }

    public bool InjectFirstUnlockStartingValues(PartyMemberState memberState, StringName trackType)
    {
        if (memberState?.progression == null || GetActivePracticeSkill(memberState.progression, trackType) == "")
            return false;
        bool mp = ToTrackKind(trackType) == PracticeTrackKind.Meditation;
        var state = mp ? memberState.progression.PracticeState.Mp : memberState.progression.PracticeState.Aura;
        if (state.SeedGranted)
            return false;
        var attrs = memberState.progression.unit_base_attributes;
        StringName attribute = mp ? MpMaxAttr : AuraMaxAttr;
        int previous = attrs.GetAttributeValue(attribute);
        int seed = mp ? 100 : 80;
        attrs.SetAttributeValue(attribute, System.Math.Max(previous, seed));
        state.SeedGranted = true;
        return previous == 0;
    }

    public static string GetTrackDisplayName(StringName trackType)
    {
        return ToTrackKind(trackType) == PracticeTrackKind.Meditation ? "冥想" : "修炼";
    }

    public static string GetTierDisplayName(int tierValue)
    {
        return tierValue switch
        {
            TierBasic => "基础",
            TierIntermediate => "进阶",
            TierAdvanced => "高阶",
            TierUltimate => "终极",
            _ => "",
        };
    }

    private SkillDefinition GetSkillDefinition(StringName skillId)
    {
        return _skillDefinitions.TryGetValue(skillId, out SkillDefinition skillDefinition)
            ? skillDefinition
            : null;
    }

    private static StringName GetExclusivePracticeTrack(SkillDefinition skillDefinition)
    {
        if (skillDefinition == null)
            return "";

        StringName matchedTrack = "";
        int matchedCount = 0;
        foreach (StringName trackType in PracticeTracks)
        {
            if (skillDefinition.HasTag(trackType))
            {
                matchedTrack = trackType;
                matchedCount += 1;
            }
        }
        if (matchedCount != 1 || skillDefinition.Tags.Count != 1)
            return "";
        return matchedTrack;
    }

    private bool HasValidPracticeTier(StringName skillId)
    {
        SkillDefinition skillDefinition = GetSkillDefinition(skillId);
        return skillDefinition != null && ResolveTierValue(skillDefinition.PracticeTier) >= 0;
    }

    private static int ResolveTierValue(SkillPracticeTierKind tierKind)
    {
        return tierKind switch
        {
            SkillPracticeTierKind.Basic => TierBasic,
            SkillPracticeTierKind.Intermediate => TierIntermediate,
            SkillPracticeTierKind.Advanced => TierAdvanced,
            SkillPracticeTierKind.Ultimate => TierUltimate,
            _ => -1,
        };
    }

}
