using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Numerics;
using Godot;

public sealed record PracticeMethodCandidateSnapshot(
    StringName SkillId,
    string DisplayName,
    int Tier,
    int Level,
    StringName PrimaryAttributeId,
    StringName SecondaryAttributeId,
    int VelocityPercent,
    int RecoveryPercent,
    StringName InnateAffixId,
    string InnateAffixDisplayName,
    bool IsActive,
    StringName IconId = null,
    string Description = ""
);

public sealed record PracticeAffixOptionSnapshot(
    StringName AffixId,
    string DisplayName,
    string TierLabel,
    string TrackLabel,
    bool IsWorldSecret
);

public sealed record PracticeSlotSnapshot(
    int SlotIndex,
    int UnlockLevel,
    bool IsUnlocked,
    bool IsEffective,
    StringName DefaultAffixId,
    StringName SelectedAffixId,
    string DisplayName,
    bool IsOverride,
    IReadOnlyList<PracticeAffixOptionSnapshot> AllowedOverrides = null
)
{
    public IReadOnlyList<PracticeAffixOptionSnapshot> AllowedOverrides { get; init; } =
        AllowedOverrides ?? Array.Empty<PracticeAffixOptionSnapshot>();
}

public sealed record PracticeHarmonySnapshot(
    int Tier,
    bool IsSkewedFallback,
    PrimalAspectKind PrimalAspect
);

public sealed class PracticeTrackSnapshot
{
    public PracticeGrowthResource Resource { get; init; }
    public StringName SkillId { get; init; }
    public string DisplayName { get; init; }
    public StringName IconId { get; init; } = new StringName("");
    public string Description { get; init; } = "";
    public int Tier { get; init; }
    public int Level { get; init; }
    public int Capacity { get; init; }
    public int Threshold { get; init; }
    public PracticeCurveFlags CurveFlags { get; init; }
    public decimal DailyWork { get; init; }
    public decimal DailyRecovery { get; init; }
    public int Current { get; init; }
    public int EffectiveMaximum { get; init; }
    public decimal Mastery { get; init; }
    public decimal MasteryRequired { get; init; }
    public int NextFocusStep { get; init; }
    public int AttunementRemainingSteps { get; init; }
    public int PostBattleWeaknessSteps { get; init; }
    public IReadOnlyList<StringName> LearnedMethodIds { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<StringName> ComprehendedAffixIds { get; init; } = Array.Empty<StringName>();
    public IReadOnlyList<PracticeMethodCandidateSnapshot> LearnedMethods { get; init; } =
        Array.Empty<PracticeMethodCandidateSnapshot>();
    public IReadOnlyList<PracticeAffixOptionSnapshot> ComprehendedAffixes { get; init; } =
        Array.Empty<PracticeAffixOptionSnapshot>();
    public int SwitchAttunementSteps { get; init; }
    public bool IsAttuning => AttunementRemainingSteps > 0;
    public IReadOnlyList<PracticeSlotSnapshot> Slots { get; init; } =
        Array.Empty<PracticeSlotSnapshot>();
    public IReadOnlyList<StringName> ActiveAffixIds { get; init; } =
        Array.Empty<StringName>();
    public PracticeHarmonySnapshot Harmony { get; init; } = new(0, false, PrimalAspectKind.None);
    internal BigInteger WorkFine { get; init; }
    internal BigInteger RecoveryFine { get; init; }
    internal int MethodRecoveryPercent { get; init; }
    internal int StepMasteryCentipoints { get; init; }
    internal ulong EffectiveAffixMask { get; init; }
    internal bool HasAffix(PracticeAffixKind kind) => (EffectiveAffixMask & (1UL << (int)kind)) != 0;
}

public sealed partial class PracticeGrowthService
{
    private PracticeCatalogDefinition _practice;
    private ProgressionIdentityCatalogData _identity;

    internal void Configure(PracticeCatalogDefinition practice, ProgressionIdentityCatalogData identity)
    {
        _practice = practice;
        _identity = identity;
    }

    internal static PracticeTrackState Track(UnitProgress progress, PracticeGrowthResource resource) =>
        resource == PracticeGrowthResource.Mp ? progress.PracticeState.Mp : progress.PracticeState.Aura;

    internal static StringName ResourceAttribute(PracticeGrowthResource resource) =>
        resource == PracticeGrowthResource.Mp ? MpMaxAttr : AuraMaxAttr;

    internal PracticeTrackSnapshot Describe(
        PartyMemberState member,
        PracticeGrowthResource resource,
        AttributeSnapshot permanent,
        AttributeSnapshot effective
    )
    {
        if (!TryResolveTrackFacts(member, resource, permanent, out TrackFacts facts))
            return null;

        PracticeTrackState track = Track(member.progression, resource);
        UnitSkillProgress learned = member.progression.GetSkillProgress(facts.SkillId);
        SkillDefinition skill = GetSkillDefinition(facts.SkillId);
        PracticeMethodState methodState = member.progression.PracticeState.MethodStates.TryGetValue(
            facts.SkillId,
            out PracticeMethodState storedMethodState
        ) ? storedMethodState : null;

        var affixIds = new List<StringName>();
        ulong effectiveMask = 0;
        PracticeSlotRules.AppendActiveTrackAffixes(
            facts.Method,
            facts.Level,
            track.AttunementRemainingSteps > 0,
            methodState,
            _practice.Affixes,
            ref effectiveMask,
            affixIds
        );
        effectiveMask = ResolveMemberEffectiveAffixMask(member.progression);
        PracticeCurveFlags curveFlags = ResolveCurveFlags(resource, effectiveMask);
        bool weakened = member.progression.PracticeState.PostBattleWeaknessSteps > 0;
        decimal growth = PermilleMultiplier(permanent, resource == PracticeGrowthResource.Mp
            ? AttributeService.PRACTICE_MP_GROWTH_PERMIL_BONUS : AttributeService.PRACTICE_AURA_GROWTH_PERMIL_BONUS);
        BigInteger work = PracticeGrowthRules.QuantizeDailyWork(
            resource,
            facts.Tier,
            facts.Level,
            facts.IdentityPercent,
            facts.StagePercent,
            facts.Method.VelocityPercent,
            facts.BindAttribute,
            growth * (weakened ? 0.50m : 1m)
        );
        decimal recovery = PracticeGrowthRules.DailyRecovery(
            resource,
            facts.Capacity,
            facts.Tier,
            facts.Level,
            facts.Attributes.Willpower,
            facts.Method.RecoveryPercent,
            ((effectiveMask & (1UL << (int)PracticeAffixKind.SpringMarch)) != 0 ? 1.25m : 1m)
                * (weakened ? 0.70m : 1m)
        );

        HarmonyEvaluationResult harmony = ResolveHarmony(member, permanent);
        var comprehended = new List<StringName>(member.progression.PracticeState.ComprehendedAffixIds);
        comprehended.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.ToString(), b.ToString()));
        IReadOnlyList<StringName> learnedMethodIds = GetLearnedPracticeSkills(member.progression, facts.TrackType);
        return new PracticeTrackSnapshot
        {
            Resource = resource,
            SkillId = facts.SkillId,
            DisplayName = skill.DisplayName,
            IconId = skill?.IconId ?? new StringName(""),
            Description = skill?.Description ?? "",
            Tier = facts.Tier,
            Level = facts.Level,
            Capacity = facts.Capacity,
            Threshold = facts.Threshold,
            CurveFlags = curveFlags,
            WorkFine = work,
            RecoveryFine = PracticeGrowthRules.QuantizeWork(recovery),
            MethodRecoveryPercent = facts.Method.RecoveryPercent,
            DailyWork = (decimal)work / (decimal)PracticeGrowthRules.FineUnitsPerWork,
            DailyRecovery = recovery,
            Current = resource == PracticeGrowthResource.Mp ? member.current_mp : member.current_aura,
            EffectiveMaximum = effective.GetValue(ResourceAttribute(resource)),
            Mastery = skill.MasteryPoints(learned.current_mastery),
            MasteryRequired = facts.Level >= 5
                ? 0m
                : skill.MasteryPoints(skill.GetMasteryRequiredForLevel(facts.Level)),
            NextFocusStep = member.progression.PracticeState.NextFocusStep,
            AttunementRemainingSteps = track.AttunementRemainingSteps,
            PostBattleWeaknessSteps = member.progression.PracticeState.PostBattleWeaknessSteps,
            LearnedMethodIds = learnedMethodIds,
            ComprehendedAffixIds = comprehended.AsReadOnly(),
            LearnedMethods = BuildLearnedMethodCandidates(member.progression, learnedMethodIds, facts.SkillId),
            ComprehendedAffixes = BuildComprehendedAffixSnapshots(comprehended),
            SwitchAttunementSteps = ResolveSwitchAttunementSteps(
                member,
                (effectiveMask & (1UL << (int)PracticeAffixKind.GrandOverflow)) != 0,
                harmony.Tier
            ),
            Slots = BuildSlotSnapshots(
                facts.Method,
                facts.Tier,
                facts.Level,
                resource,
                track.AttunementRemainingSteps > 0,
                methodState,
                member.progression.PracticeState.ComprehendedAffixIds,
                comprehended
            ),
            ActiveAffixIds = new ReadOnlyCollection<StringName>(affixIds),
            EffectiveAffixMask = effectiveMask,
            Harmony = new PracticeHarmonySnapshot(harmony.Tier, harmony.IsSkewedFallback, harmony.PrimalAspect),
            StepMasteryCentipoints = PracticeGrowthRules.ComputeStepMasteryCentipoints(
                1,
                facts.PrimaryAttribute,
                facts.SecondaryAttribute,
                facts.Tier,
                ResolveHighestLearnedTier(member.progression, facts.TrackType)
            ),
        };
    }

    internal const int StandardAttunementSteps = 15;
    internal const int FastAttunementSteps = 3;

    internal static int ResolveSwitchAttunementSteps(
        PartyMemberState member,
        bool hasGrandOverflow,
        int harmonyTier
    )
    {
        bool fastAttunement = member != null
            && (member.race_id == "human"
                || member.progression?.PracticeState.ComprehendedAffixIds.Contains("af_grand_overflow") == true
                || hasGrandOverflow);
        if (fastAttunement)
            return FastAttunementSteps;
        return harmonyTier >= 3 ? (StandardAttunementSteps + 1) / 2 : StandardAttunementSteps;
    }

    internal PracticeCurveFlags ResolveActiveCurveFlags(
        UnitProgress progress,
        PracticeGrowthResource resource
    ) => ResolveCurveFlags(resource, ResolveMemberEffectiveAffixMask(progress));

    private ulong ResolveMemberEffectiveAffixMask(UnitProgress progress)
    {
        if (progress == null || _practice == null)
            return 0;
        ulong mask = 0;
        AppendActiveTrackAffixes(progress, PracticeGrowthResource.Mp, ref mask);
        AppendActiveTrackAffixes(progress, PracticeGrowthResource.Aura, ref mask);
        return mask;
    }

    private void AppendActiveTrackAffixes(UnitProgress progress, PracticeGrowthResource resource, ref ulong mask)
    {
        PracticeTrackState track = Track(progress, resource);
        if (track.ActiveMethodId == ""
            || !_practice.Methods.TryGetValue(track.ActiveMethodId, out PracticeMethodDefinition method))
            return;
        UnitSkillProgress learned = progress.GetSkillProgress(track.ActiveMethodId);
        if (learned?.is_learned != true)
            return;
        progress.PracticeState.MethodStates.TryGetValue(track.ActiveMethodId, out PracticeMethodState methodState);
        PracticeSlotRules.AppendActiveTrackAffixes(
            method,
            learned.skill_level,
            track.AttunementRemainingSteps > 0,
            methodState,
            _practice.Affixes,
            ref mask
        );
    }

    internal static BigInteger StepShare(BigInteger daily, int remainder, out int nextRemainder)
    {
        BigInteger share = BigInteger.DivRem(daily + remainder, WorldTimeSystem.StepsPerDay, out BigInteger rest);
        nextRemainder = (int)rest;
        return share;
    }

    internal static bool ApplyWork(
        PartyMemberState member,
        PracticeGrowthResource resource,
        int threshold,
        PracticeCurveFlags curveFlags,
        BigInteger work
    )
    {
        UnitProgress progress = member.progression;
        PracticeTrackState state = Track(progress, resource);
        int capacity = progress.unit_base_attributes.GetAttributeValue(ResourceAttribute(resource));
        PracticeCurveFlags savedFlags = (PracticeCurveFlags)state.PricingCurveFlags;
        if (state.PricingThreshold != 0
            && state.InvestedWork >= PracticeGrowthRules.Price(capacity, state.PricingThreshold, savedFlags))
            throw new InvalidDataException("Practice unfinished work exceeds its saved point price.");
        if (state.PricingThreshold != 0
            && (state.PricingThreshold != threshold || savedFlags != curveFlags))
        {
            state.InvestedWork = PracticeGrowthRules.Reprice(
                state.InvestedWork,
                state.PricingThreshold,
                savedFlags,
                threshold,
                curveFlags,
                capacity
            );
        }
        PracticeGrowthAdvanceResult result = PracticeGrowthRules.AddWork(
            capacity,
            state.InvestedWork,
            threshold,
            work,
            curveFlags
        );
        bool capacityChanged = result.Capacity != capacity;
        if (capacityChanged)
            progress.unit_base_attributes.SetAttributeValue(ResourceAttribute(resource), result.Capacity);
        state.InvestedWork = result.InvestedWork;
        state.PricingThreshold = threshold;
        state.PricingCurveFlags = (int)curveFlags;
        return capacityChanged;
    }

    internal static void ApplyRecovery(
        PartyMemberState member,
        PracticeGrowthResource resource,
        BigInteger recovery,
        int maximum
    )
    {
        PracticeTrackState state = Track(member.progression, resource);
        BigInteger whole = BigInteger.DivRem(
            state.RecoveryWork + recovery,
            PracticeGrowthRules.FineUnitsPerWork,
            out BigInteger rest
        );
        int current = resource == PracticeGrowthResource.Mp ? member.current_mp : member.current_aura;
        int missing = Math.Max(0, maximum - current);
        int amount = (int)BigInteger.Min(whole, missing);
        int next = Math.Min(maximum, checked(current + amount));
        if (resource == PracticeGrowthResource.Mp)
            member.SetCurrentMp(next);
        else
            member.SetCurrentAura(next);
        state.RecoveryWork = next >= maximum ? BigInteger.Zero : rest;
        if (next >= maximum)
            state.RecoveryStepRemainder = 0;
    }

    internal static void DiscardUnpaidRecovery(PracticeTrackState state)
    {
        state.RecoveryWork = BigInteger.Zero;
        state.RecoveryStepRemainder = 0;
    }

    private bool TryResolveTrackFacts(
        PartyMemberState member,
        PracticeGrowthResource resource,
        AttributeSnapshot permanent,
        out TrackFacts facts
    )
    {
        facts = default;
        UnitProgress progress = member?.progression;
        if (progress == null || _practice == null || permanent == null)
            return false;
        StringName trackType = resource == PracticeGrowthResource.Mp ? TrackMeditation : TrackCultivation;
        StringName skillId = GetActivePracticeSkill(progress, trackType);
        if (skillId == "")
            return false;
        UnitSkillProgress learned = progress.GetSkillProgress(skillId);
        if (learned?.is_learned != true
            || !_practice.Methods.TryGetValue(skillId, out PracticeMethodDefinition method)
            || !_practice.Identities.TryGetValue(member.subrace_id, out PracticeIdentityDefinition identity)
            || identity.RaceId != member.race_id)
            throw new InvalidDataException($"Missing practice content for {skillId}/{member.subrace_id}.");

        StringName stageId;
        if (identity.StageBasis == PracticeStageBasis.Growth)
        {
            RacialGrowthProfileDefinition profile = RacialGrowthRules.ResolveGrowthProfile(
                _identity,
                member.race_id,
                member.subrace_id
            );
            stageId = RacialGrowthRules.ResolveStage(profile, member.racial_growth_points)?.StageId ?? "";
        }
        else
        {
            stageId = RacialGrowthRules.ResolveNaturalAgeStage(
                RacialGrowthRules.ResolveAgeProfile(_identity, member.race_id, member.subrace_id),
                member.biological_age_years
            );
        }
        if (!identity.Stages.TryGetValue(stageId, out PracticeStageDefinition stage))
            throw new InvalidDataException($"Missing practice stage {member.subrace_id}/{stageId}.");

        var attributes = new PermanentSixDimensions(
            permanent.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength)),
            permanent.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility)),
            permanent.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)),
            permanent.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception)),
            permanent.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence)),
            permanent.GetValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower))
        );
        int identityPercent = resource == PracticeGrowthResource.Mp ? identity.MpPercent : identity.AuraPercent;
        int stagePercent = resource == PracticeGrowthResource.Mp ? stage.MpPercent : stage.AuraPercent;
        int primary = permanent.GetValue(UnitBaseAttributes.ToStringName(method.PrimaryAttribute));
        int? secondary = method.SecondaryAttribute is UnitBaseAttributeKind secondaryKind
            ? permanent.GetValue(UnitBaseAttributes.ToStringName(secondaryKind))
            : null;
        int capacity = progress.unit_base_attributes.GetAttributeValue(ResourceAttribute(resource));
        int threshold = PracticeGrowthRules.Threshold(
            resource,
            attributes,
            identityPercent,
            stagePercent,
            PermilleMultiplier(
                permanent,
                resource == PracticeGrowthResource.Mp
                    ? AttributeService.PRACTICE_MP_HORIZON_PERMIL_BONUS
                    : AttributeService.PRACTICE_AURA_HORIZON_PERMIL_BONUS
            )
        );
        facts = new TrackFacts(
            trackType,
            skillId,
            method,
            GetPracticeTier(skillId),
            learned.skill_level,
            capacity,
            threshold,
            identityPercent,
            stagePercent,
            attributes,
            primary,
            secondary,
            PracticeGrowthRules.BindAttribute(primary, secondary)
        );
        return true;
    }

    private HarmonyEvaluationResult ResolveHarmony(PartyMemberState member, AttributeSnapshot permanent)
    {
        if (!TryResolveTrackFacts(member, PracticeGrowthResource.Mp, permanent, out TrackFacts mp)
            || !TryResolveTrackFacts(member, PracticeGrowthResource.Aura, permanent, out TrackFacts aura))
            return new HarmonyEvaluationResult(0, false, PrimalAspectKind.None);
        return PracticeSlotRules.EvaluateHarmonyResonance(
            _practice.Harmony,
            mp.SkillId,
            mp.Tier,
            mp.Level,
            mp.Capacity,
            mp.Threshold,
            Track(member.progression, PracticeGrowthResource.Mp).AttunementRemainingSteps > 0,
            aura.SkillId,
            aura.Tier,
            aura.Level,
            aura.Capacity,
            aura.Threshold,
            Track(member.progression, PracticeGrowthResource.Aura).AttunementRemainingSteps > 0
        );
    }

    private IReadOnlyList<PracticeMethodCandidateSnapshot> BuildLearnedMethodCandidates(
        UnitProgress progress,
        IReadOnlyList<StringName> learnedMethodIds,
        StringName activeSkillId
    )
    {
        var candidates = new List<PracticeMethodCandidateSnapshot>(learnedMethodIds.Count);
        foreach (StringName id in learnedMethodIds)
        {
            SkillDefinition skillDef = GetSkillDefinition(id);
            if (skillDef == null || !_practice.Methods.TryGetValue(id, out PracticeMethodDefinition methodDef))
                continue;
            UnitSkillProgress skillProgress = progress.GetSkillProgress(id);
            int tier = GetPracticeTier(id);
            int level = skillProgress?.skill_level ?? 0;
            StringName primaryAttributeId = UnitBaseAttributes.ToStringName(methodDef.PrimaryAttribute);
            StringName secondaryAttributeId = methodDef.SecondaryAttribute is UnitBaseAttributeKind sec
                ? UnitBaseAttributes.ToStringName(sec)
                : new StringName("");
            StringName innateAffixId = methodDef.DefaultSlotAffixIds.Count > 0
                ? methodDef.DefaultSlotAffixIds[0]
                : new StringName("");
            string innateAffixDisplayName = innateAffixId != ""
                && _practice.Affixes.TryGetValue(innateAffixId, out PracticeAffixDefinition innateAffix)
                ? innateAffix.DisplayName
                : innateAffixId.ToString();
            candidates.Add(new PracticeMethodCandidateSnapshot(
                id,
                skillDef.DisplayName,
                tier,
                level,
                primaryAttributeId,
                secondaryAttributeId,
                methodDef.VelocityPercent,
                methodDef.RecoveryPercent,
                innateAffixId,
                innateAffixDisplayName,
                id == activeSkillId,
                skillDef.IconId,
                skillDef.Description ?? ""
            ));
        }
        candidates.Sort(static (a, b) =>
        {
            int activeCmp = b.IsActive.CompareTo(a.IsActive);
            if (activeCmp != 0)
                return activeCmp;
            int tierCmp = b.Tier.CompareTo(a.Tier);
            if (tierCmp != 0)
                return tierCmp;
            int levelCmp = b.Level.CompareTo(a.Level);
            if (levelCmp != 0)
                return levelCmp;
            return StringComparer.Ordinal.Compare(a.SkillId.ToString(), b.SkillId.ToString());
        });
        return new ReadOnlyCollection<PracticeMethodCandidateSnapshot>(candidates);
    }

    private IReadOnlyList<PracticeAffixOptionSnapshot> BuildComprehendedAffixSnapshots(
        IReadOnlyList<StringName> sortedComprehended
    )
    {
        var result = new List<PracticeAffixOptionSnapshot>(sortedComprehended.Count);
        foreach (StringName affixId in sortedComprehended)
        {
            if (_practice.Affixes.TryGetValue(affixId, out PracticeAffixDefinition affix))
                result.Add(BuildAffixOptionSnapshot(affixId, affix));
        }
        return new ReadOnlyCollection<PracticeAffixOptionSnapshot>(result);
    }

    private static PracticeAffixOptionSnapshot BuildAffixOptionSnapshot(
        StringName affixId,
        PracticeAffixDefinition affix
    )
    {
        string tierLabel = affix.Tier switch
        {
            PracticeAffixTierKind.Basic => "基础",
            PracticeAffixTierKind.Intermediate => "进阶",
            PracticeAffixTierKind.Advanced => "高阶",
            PracticeAffixTierKind.Keystone => "枢要",
            _ => "",
        };
        string trackLabel = affix.Track switch
        {
            PracticeAffixTrackKind.Mp => "冥想",
            PracticeAffixTrackKind.Aura => "斗气",
            PracticeAffixTrackKind.Dual => "双轨",
            _ => "",
        };
        return new PracticeAffixOptionSnapshot(
            affixId,
            affix.DisplayName,
            tierLabel,
            trackLabel,
            affix.IsWorldSecret
        );
    }

    private IReadOnlyList<PracticeSlotSnapshot> BuildSlotSnapshots(
        PracticeMethodDefinition method,
        int methodTier,
        int level,
        PracticeGrowthResource resource,
        bool isAttuning,
        PracticeMethodState methodState,
        IReadOnlySet<StringName> comprehendedSet,
        IReadOnlyList<StringName> sortedComprehended
    )
    {
        var result = new List<PracticeSlotSnapshot>(method.DefaultSlotAffixIds.Count);
        PracticeMethodState validationState = methodState ?? new PracticeMethodState { MethodId = method.SkillId };
        for (int index = 0; index < method.DefaultSlotAffixIds.Count; index++)
        {
            StringName defaultId = method.DefaultSlotAffixIds[index];
            StringName selectedId = index == 0 || methodState == null
                ? defaultId
                : methodState.ResolveSlotAffix(method, index);
            _practice.Affixes.TryGetValue(selectedId, out PracticeAffixDefinition affix);
            bool unlocked = level >= method.UnlockLevels[index];
            bool isOverride = index > 0 && methodState != null && methodState.GetCustomSlotAffix(index) != "";
            IReadOnlyList<PracticeAffixOptionSnapshot> allowedOverrides = index > 0 && unlocked
                ? BuildAllowedOverrides(
                    method,
                    methodTier,
                    level,
                    resource,
                    validationState,
                    comprehendedSet,
                    sortedComprehended,
                    index,
                    defaultId,
                    selectedId,
                    isOverride
                )
                : Array.Empty<PracticeAffixOptionSnapshot>();
            result.Add(new PracticeSlotSnapshot(
                index,
                method.UnlockLevels[index],
                unlocked,
                unlocked && (!isAttuning || index == 0),
                defaultId,
                selectedId,
                affix?.DisplayName ?? selectedId.ToString(),
                isOverride,
                allowedOverrides
            ));
        }
        return new ReadOnlyCollection<PracticeSlotSnapshot>(result);
    }

    private IReadOnlyList<PracticeAffixOptionSnapshot> BuildAllowedOverrides(
        PracticeMethodDefinition method,
        int methodTier,
        int level,
        PracticeGrowthResource resource,
        PracticeMethodState validationState,
        IReadOnlySet<StringName> comprehendedSet,
        IReadOnlyList<StringName> sortedComprehended,
        int slotIndex,
        StringName defaultId,
        StringName selectedId,
        bool isOverride
    )
    {
        var allowed = new List<(PracticeAffixTierKind Tier, PracticeAffixOptionSnapshot Snapshot)>();
        var seen = new HashSet<StringName>();
        foreach (StringName affixId in sortedComprehended)
        {
            if (affixId == "" || !seen.Add(affixId))
                continue;
            if (affixId == defaultId && !(isOverride && selectedId == defaultId))
                continue;
            if (!_practice.Affixes.TryGetValue(affixId, out PracticeAffixDefinition affixDef))
                continue;
            if (!PracticeSlotRules.ValidateSlotOverride(
                    method,
                    methodTier,
                    level,
                    validationState,
                    comprehendedSet,
                    _practice.Affixes,
                    resource,
                    slotIndex,
                    affixId,
                    out _
                ))
                continue;
            allowed.Add((affixDef.Tier, BuildAffixOptionSnapshot(affixId, affixDef)));
        }
        allowed.Sort(static (a, b) =>
        {
            int tierCmp = a.Tier.CompareTo(b.Tier);
            if (tierCmp != 0)
                return tierCmp;
            return StringComparer.Ordinal.Compare(
                a.Snapshot.AffixId.ToString(),
                b.Snapshot.AffixId.ToString()
            );
        });
        var snapshots = new List<PracticeAffixOptionSnapshot>(allowed.Count);
        foreach (var entry in allowed)
            snapshots.Add(entry.Snapshot);
        return new ReadOnlyCollection<PracticeAffixOptionSnapshot>(snapshots);
    }

    private int ResolveHighestLearnedTier(UnitProgress progress, StringName trackType)
    {
        int highest = -1;
        foreach (StringName skillId in progress.GetSortedSkillIdsTyped())
        {
            UnitSkillProgress learned = progress.GetSkillProgress(skillId);
            if (learned is { is_learned: true, skill_level: >= 3 } && GetTrackTypeForSkill(skillId) == trackType)
                highest = Math.Max(highest, GetPracticeTier(skillId));
        }
        return highest;
    }

    private static PracticeCurveFlags ResolveCurveFlags(PracticeGrowthResource resource, ulong mask)
    {
        PracticeCurveFlags flags = PracticeCurveFlags.None;
        if (resource == PracticeGrowthResource.Mp && (mask & (1UL << (int)PracticeAffixKind.GentleSlope)) != 0)
            flags |= PracticeCurveFlags.GentleSlope;
        if ((mask & (1UL << (int)PracticeAffixKind.HorizonBreach)) != 0)
            flags |= PracticeCurveFlags.HorizonBreach;
        return flags;
    }

    private static decimal PermilleMultiplier(AttributeSnapshot snapshot, StringName attribute)
    {
        int permille = snapshot?.GetValue(attribute) ?? 0;
        return Math.Max(100L, 1000L + permille) / 1000m;
    }

    private readonly record struct TrackFacts(
        StringName TrackType,
        StringName SkillId,
        PracticeMethodDefinition Method,
        int Tier,
        int Level,
        int Capacity,
        int Threshold,
        int IdentityPercent,
        int StagePercent,
        PermanentSixDimensions Attributes,
        int PrimaryAttribute,
        int? SecondaryAttribute,
        decimal BindAttribute
    );
}
