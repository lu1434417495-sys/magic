using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;

public partial class CharacterManagementModule
{
    private const int FocusMasteryCentipoints = 12_000;
    private const int StandardAttunementSteps = 15;
    private const int FastAttunementSteps = 3;
    private PracticeCatalogDefinition _practice_definitions;

    internal void ConfigurePractice(PracticeCatalogDefinition definitions) =>
        _practice_definitions = definitions;

    internal AttributeSnapshot GetPermanentPracticeAttributes(StringName memberId)
    {
        PartyMemberState member = GetMemberState(memberId);
        AttributeSourceContext context = build_attribute_source_context(memberId, new EquipmentState());
        context.equipment_state = Array.Empty<AttributeModifierDefinition>();
        context.passive_state = Array.Empty<AttributeModifierDefinition>();
        context.temporary_effects = Array.Empty<AttributeModifierDefinition>();
        context.reserved_mp_max = 0;
        context.SetEffectiveAgeStage(
            RacialGrowthRules.ResolveAgeRule(
                RacialGrowthRules.ResolveAgeProfile(
                    _progression_identity_catalog,
                    member.race_id,
                    member.subrace_id
                ),
                member.biological_age_years
            ),
            "",
            ""
        );
        context.trait_attribute_modifiers = CharacterTraitService.ResolveIdentityAttributeModifiers(
            context,
            _trait_def_index.Values,
            member.trait_instances
        );
        var service = new AttributeService();
        service.SetupContext(context);
        return service.GetSnapshot();
    }

    internal PracticeTrackSnapshot GetPracticeSnapshot(
        StringName memberId,
        PracticeGrowthResource resource
    )
    {
        PartyMemberState member = GetMemberState(memberId);
        if (member?.progression == null || _practice_definitions == null)
            return null;
        return _build_practice_growth_service().Describe(
            member,
            resource,
            GetPermanentPracticeAttributes(memberId),
            GetMemberAttributeSnapshot(memberId)
        );
    }

    internal bool TryConfigurePracticeSlot(
        StringName memberId,
        StringName skillId,
        int slotIndex,
        StringName affixId,
        int worldStep,
        out string reason
    )
    {
        reason = string.Empty;
        PartyMemberState member = GetMemberState(memberId);
        if (member?.progression == null || member.is_dead)
        {
            reason = "请选择一名存活的队伍成员。";
            return false;
        }
        if (_practice_definitions == null
            || !_practice_definitions.Methods.TryGetValue(skillId, out PracticeMethodDefinition method))
        {
            reason = "请选择一门有效的已学功法。";
            return false;
        }

        UnitProgress progress = member.progression;
        UnitSkillProgress learned = progress.GetSkillProgress(skillId);
        PracticeGrowthService service = _build_practice_growth_service();
        StringName trackName = service.GetTrackTypeForSkill(skillId);
        PracticeGrowthResource resource = PracticeGrowthService.ToTrackKind(trackName) switch
        {
            PracticeTrackKind.Meditation => PracticeGrowthResource.Mp,
            PracticeTrackKind.Cultivation => PracticeGrowthResource.Aura,
            _ => (PracticeGrowthResource)(-1),
        };
        if (learned?.is_learned != true || !Enum.IsDefined(resource))
        {
            reason = "只能调整已经学会的冥想或斗气功法。";
            return false;
        }
        PracticeTrackState track = PracticeGrowthService.Track(progress, resource);
        if (worldStep < 0 || track.LastSettledWorldStep < worldStep)
        {
            reason = "修炼进度尚未结算到当前世界时间。";
            return false;
        }

        if (!progress.PracticeState.MethodStates.TryGetValue(skillId, out PracticeMethodState methodState))
        {
            reason = "该功法缺少修炼状态。";
            return false;
        }
        if (!PracticeSlotRules.ValidateSlotOverride(
                method,
                service.GetPracticeTier(skillId),
                learned.skill_level,
                methodState,
                progress.PracticeState.ComprehendedAffixIds,
                _practice_definitions.Affixes,
                resource,
                slotIndex,
                affixId,
                out string errorCode
            ))
        {
            reason = PracticeSlotErrorText(errorCode);
            return false;
        }

        StringName previous = methodState.GetCustomSlotAffix(slotIndex);
        methodState.SetCustomSlotAffix(slotIndex, affixId);
        try
        {
            if (track.ActiveMethodId == skillId)
                RepricePracticeCurves(member, service);
        }
        catch
        {
            methodState.SetCustomSlotAffix(slotIndex, previous);
            throw;
        }
        return true;
    }

    internal bool TrySwitchActivePracticeMethod(
        StringName memberId,
        PracticeGrowthResource resource,
        StringName targetMethodId,
        int worldStep,
        out string reason
    )
    {
        reason = string.Empty;
        PartyMemberState member = GetMemberState(memberId);
        if (member?.progression == null || member.is_dead || !Enum.IsDefined(resource)
            || _practice_definitions == null)
        {
            reason = "请选择一名存活的队伍成员和有效的修炼轨道。";
            return false;
        }
        UnitProgress progress = member.progression;
        PracticeGrowthService service = _build_practice_growth_service();
        StringName expectedTrack = resource == PracticeGrowthResource.Mp
            ? PracticeGrowthService.TrackMeditation : PracticeGrowthService.TrackCultivation;
        if (service.GetTrackTypeForSkill(targetMethodId) != expectedTrack
            || progress.GetSkillProgress(targetMethodId)?.is_learned != true
            || !progress.PracticeState.MethodStates.ContainsKey(targetMethodId))
        {
            reason = "只能切换到同一轨道已学的功法。";
            return false;
        }
        PracticeTrackState track = PracticeGrowthService.Track(progress, resource);
        if (worldStep < 0 || track.LastSettledWorldStep < worldStep)
        {
            reason = "修炼进度尚未结算到当前世界时间。";
            return false;
        }
        if (track.ActiveMethodId == targetMethodId)
            return true;

        PracticeTrackSnapshot previous = GetPracticeSnapshot(memberId, resource);
        bool fastAttunement = member.race_id == "human"
            || progress.PracticeState.ComprehendedAffixIds.Contains("af_grand_overflow")
            || (previous?.HasAffix(PracticeAffixKind.GrandOverflow) ?? false);
        track.ActiveMethodId = targetMethodId;
        track.AttunementRemainingSteps = previous == null ? 0 : fastAttunement ? FastAttunementSteps
            : previous.Harmony.Tier >= 3 ? (StandardAttunementSteps + 1) / 2 : StandardAttunementSteps;
        RepricePracticeCurves(member, service);
        return true;
    }

    internal bool ClearPracticeAttunement(StringName memberId)
    {
        PartyMemberState member = GetMemberState(memberId);
        if (member?.progression == null)
            return false;
        bool changed = false;
        PracticeGrowthService service = _build_practice_growth_service();
        foreach (PracticeGrowthResource resource in PracticeResources)
        {
            PracticeTrackState track = PracticeGrowthService.Track(member.progression, resource);
            if (track.AttunementRemainingSteps <= 0)
                continue;
            track.AttunementRemainingSteps = 0;
            changed = true;
        }
        if (changed)
            RepricePracticeCurves(member, service);
        return changed;
    }

    private PracticeSkillLearnStatus ValidatePracticeLearning(
        PartyMemberState member,
        StringName skillId,
        PracticeSkillLearnStatus status
    )
    {
        if (!status.IsPracticeSkill || !status.CanLearn)
            return status;
        PracticeGrowthService service = _build_practice_growth_service();
        int tier = service.GetPracticeTier(skillId);
        string error = string.Empty;
        if (Math.Max(1, member.progression.character_level) < new[] { 1, 5, 10, 15 }[tier])
            error = "practice_character_level_required";
        else if (tier > 0 && _practice_definitions != null
            && _practice_definitions.Methods.TryGetValue(skillId, out PracticeMethodDefinition method))
        {
            AttributeSnapshot permanent = GetPermanentPracticeAttributes(member.member_id);
            int requirement = new[] { 0, 12, 14, 16 }[tier];
            if (permanent.GetValue(UnitBaseAttributes.ToStringName(method.PrimaryAttribute)) < requirement)
                error = "practice_permanent_attribute_required";
        }
        return error.Length == 0
            ? status
            : PracticeSkillLearnStatus.Practice(status.TrackType, false, status.ExistingSkillId, error);
    }

    internal void AdvancePracticeAndNaturalProgression(int oldStep, int newStep)
    {
        if (_party_state == null || newStep <= oldStep)
            return;
        PracticeGrowthService service = _build_practice_growth_service();
        IReadOnlyList<string> memberIds = _party_state.member_states.GetSortedIdStrings();
        var stepCache = new Dictionary<StringName, PracticeStepInput>();
        for (int step = checked(oldStep + 1); ; step++)
        {
            foreach (string key in memberIds)
            {
                PartyMemberState member = GetMemberState(new StringName(key));
                if (member?.progression == null)
                    continue;
                UnitProgress progress = member.progression;
                PracticeStepInput input = null;
                if (!member.is_dead && _practice_definitions != null)
                {
                    if (!stepCache.TryGetValue(member.member_id, out input)
                        || input.Age != member.biological_age_years || input.Growth != member.racial_growth_points)
                    {
                        AttributeSnapshot permanent = GetPermanentPracticeAttributes(member.member_id);
                        AttributeSnapshot effective = GetMemberAttributeSnapshot(member.member_id);
                        input = new PracticeStepInput(
                            member.biological_age_years, member.racial_growth_points,
                            service.Describe(member, PracticeGrowthResource.Mp, permanent, effective),
                            service.Describe(member, PracticeGrowthResource.Aura, permanent, effective));
                        stepCache[member.member_id] = input;
                    }
                }
                int mpAtStart = member.current_mp;
                int auraAtStart = member.current_aura;
                bool reprice = false;
                bool advanced = false;
                foreach (PracticeGrowthResource resource in PracticeResources)
                {
                    PracticeTrackState state = PracticeGrowthService.Track(progress, resource);
                    if (step <= state.LastSettledWorldStep)
                        continue;
                    advanced = true;
                    if (member.is_dead)
                    {
                        PracticeGrowthService.DiscardUnpaidRecovery(state);
                    }
                    else if (input != null)
                    {
                        bool mp = resource == PracticeGrowthResource.Mp;
                        PracticeTrackSnapshot snapshot = mp ? input.Mp : input.Aura;
                        if (snapshot != null)
                        {
                            if (ApplyPracticeStep(member, snapshot, mp ? input.Aura : input.Mp,
                                    mp ? mpAtStart : auraAtStart, mp ? auraAtStart : mpAtStart))
                                stepCache.Remove(member.member_id);
                        }
                    }
                    state.LastSettledWorldStep = step;
                    if (state.AttunementRemainingSteps > 0 && --state.AttunementRemainingSteps == 0)
                        reprice = true;
                }
                if (reprice)
                {
                    RepricePracticeCurves(member, service);
                    stepCache.Remove(member.member_id);
                }
                if (advanced && !member.is_dead && progress.PracticeState.PostBattleWeaknessSteps > 0)
                {
                    var practice = progress.PracticeState;
                    bool springMarch = (input?.Mp ?? input?.Aura)?.HasAffix(PracticeAffixKind.SpringMarch) == true;
                    int relief = springMarch && step % WorldTimeSystem.StepsPerDay == 0 ? 2 : 1;
                    practice.PostBattleWeaknessSteps = Math.Max(0, practice.PostBattleWeaknessSteps - relief);
                    if (practice.PostBattleWeaknessSteps == 0)
                        stepCache.Remove(member.member_id);
                }
                if (!member.is_dead && step % WorldTimeSystem.StepsPerDay == 0)
                {
                    _starting_boon_resource_support_service.ApplyDailyRecovery(
                        member,
                        _starting_boon_definition_index,
                        1,
                        GetMemberAttributeSnapshot(member.member_id).GetValue(AttributeService.AURA_MAX)
                    );
                }
            }
            AdvanceNaturalProgressionToWorldStep(step);
            foreach (string key in memberIds)
            {
                PartyMemberState member = GetMemberState(new StringName(key));
                if (member?.progression?.PracticeState.Focus is { Status: PracticeFocusStatus.Running } focus
                    && (member.is_dead || step >= focus.CompletesStep))
                {
                    CompletePracticeFocus(member, step);
                    stepCache.Clear();
                }
            }
            if (step == newStep)
                break;
        }
    }

    private sealed record PracticeStepInput(int Age, int Growth, PracticeTrackSnapshot Mp, PracticeTrackSnapshot Aura);

    internal bool TryStartPracticeFocus(
        IReadOnlyDictionary<StringName, PracticeGrowthResource> selections,
        int worldStep,
        out string reason
    )
    {
        reason = string.Empty;
        if (worldStep < 0 || worldStep > int.MaxValue - WorldTimeSystem.StepsPerDay)
        {
            reason = "当前世界时间无法开始潜修。";
            return false;
        }
        if (selections == null || selections.Count == 0)
        {
            reason = "请选择潜修成员和功法。";
            return false;
        }
        var starts = new List<(PartyMemberState Member, PracticeFocusState Focus)>();
        foreach (KeyValuePair<StringName, PracticeGrowthResource> selection in selections)
        {
            PartyMemberState member = GetMemberState(selection.Key);
            if (member?.progression == null || member.is_dead || !Enum.IsDefined(selection.Value))
            {
                reason = "潜修成员或功法无效。";
                return false;
            }
            CharacterPracticeState practiceState = member.progression.PracticeState;
            if (worldStep < practiceState.NextFocusStep
                || practiceState.Focus?.Status == PracticeFocusStatus.Running)
            {
                reason = "成员尚未结束潜修间隔。";
                return false;
            }
            PracticeTrackSnapshot snapshot = GetPracticeSnapshot(selection.Key, selection.Value);
            if (snapshot == null)
            {
                reason = "成员尚未学习对应功法。";
                return false;
            }
            BigInteger dailyWork = snapshot.WorkFine;
            if (snapshot.HasAffix(PracticeAffixKind.FellowResonance)
                && GetFellowPractitioners(member, selection.Value).Count != 0)
                dailyWork = dailyWork * 120 / 100;

            starts.Add((member, new PracticeFocusState
            {
                FocusId = $"{selection.Key}:{worldStep}",
                SkillId = snapshot.SkillId,
                Resource = selection.Value,
                StartStep = worldStep,
                CompletesStep = checked(worldStep + 3),
                Status = PracticeFocusStatus.Running,
                Threshold = snapshot.Threshold,
                PricingCurveFlags = (int)snapshot.CurveFlags,
                DailyWork = dailyWork,
                DailyRecovery = snapshot.RecoveryFine,
                MasteryCentipoints = FocusMasteryCentipoints,
            }));
        }
        foreach ((PartyMemberState member, PracticeFocusState focus) in starts)
        {
            member.progression.PracticeState.Focus = focus;
            member.progression.PracticeState.NextFocusStep = checked(worldStep + WorldTimeSystem.StepsPerDay);
        }
        return true;
    }

    private bool ApplyPracticeStep(
        PartyMemberState member,
        PracticeTrackSnapshot snapshot,
        PracticeTrackSnapshot other,
        int currentAtStart,
        int otherAtStart
    )
    {
        UnitProgress progress = member.progression;
        PracticeGrowthResource resource = snapshot.Resource;
        PracticeTrackState state = PracticeGrowthService.Track(progress, resource);
        BigInteger work = PracticeGrowthService.StepShare(
            snapshot.WorkFine,
            state.WorkStepRemainder,
            out int workRemainder
        );
        state.WorkStepRemainder = workRemainder;
        bool capacityChanged = PracticeGrowthService.ApplyWork(
            member, resource, snapshot.Threshold, snapshot.CurveFlags, work);

        BigInteger recovery = PracticeGrowthService.StepShare(
            snapshot.RecoveryFine,
            state.RecoveryStepRemainder,
            out int recoveryRemainder
        );
        state.RecoveryStepRemainder = recoveryRemainder;
        if (snapshot.Harmony.Tier >= 1 && other != null && snapshot.EffectiveMaximum > 0 && other.EffectiveMaximum > 0
            && (long)otherAtStart * 1000 / other.EffectiveMaximum > (long)currentAtStart * 1000 / snapshot.EffectiveMaximum + 100)
            recovery += other.RecoveryFine * 15 / (100 * WorldTimeSystem.StepsPerDay);
        int maximum = capacityChanged
            ? GetMemberAttributeSnapshot(member.member_id).GetValue(PracticeGrowthService.ResourceAttribute(resource))
            : snapshot.EffectiveMaximum;
        PracticeGrowthService.ApplyRecovery(member, resource, recovery, maximum);
        UnitSkillProgress learned = progress.GetSkillProgress(snapshot.SkillId);
        int previousLevel = learned.skill_level;
        int overflow = GrantPracticeMasteryCentipoints(progress, snapshot.SkillId, snapshot.StepMasteryCentipoints);
        if (overflow > 0 && snapshot.HasAffix(PracticeAffixKind.GrandOverflow))
        {
            BigInteger bonus = BigInteger.Min(snapshot.WorkFine * overflow * 15 / 1_000_000,
                snapshot.WorkFine / (2 * WorldTimeSystem.StepsPerDay));
            if (snapshot.Harmony.Tier >= 4 && snapshot.Capacity >= snapshot.Threshold
                && other != null && other.Capacity < other.Threshold)
            {
                BigInteger echo = bonus / 2;
                capacityChanged |= PracticeGrowthService.ApplyWork(member, other.Resource, other.Threshold, other.CurveFlags, echo);
                bonus -= echo;
            }
            capacityChanged |= PracticeGrowthService.ApplyWork(member, resource, snapshot.Threshold, snapshot.CurveFlags, bonus);
        }
        if (capacityChanged)
            PracticeGrowthService.SyncAuraActivationUnlock(progress, _skill_definition_index);
        return capacityChanged || learned.skill_level != previousLevel;
    }

    private void CompletePracticeFocus(PartyMemberState member, int worldStep)
    {
        PracticeFocusState focus = member?.progression?.PracticeState.Focus;
        if (focus == null || focus.Status != PracticeFocusStatus.Running || focus.PayoutApplied)
            return;
        if (member.is_dead)
        {
            focus.Status = PracticeFocusStatus.Cancelled;
            return;
        }
        if (worldStep < focus.CompletesStep)
            return;
        PracticeGrowthService.ApplyWork(
            member,
            focus.Resource,
            focus.Threshold,
            (PracticeCurveFlags)focus.PricingCurveFlags,
            focus.DailyWork
        );
        int maximum = GetMemberAttributeSnapshot(member.member_id).GetValue(
            PracticeGrowthService.ResourceAttribute(focus.Resource)
        );
        PracticeGrowthService.ApplyRecovery(member, focus.Resource, focus.DailyRecovery, maximum);
        GrantPracticeMasteryCentipoints(member.progression, focus.SkillId, focus.MasteryCentipoints);
        ClearPracticeAttunement(member.member_id);
        PracticeTrackSnapshot primary = GetPracticeSnapshot(member.member_id, focus.Resource);
        if (primary?.HasAffix(PracticeAffixKind.FellowResonance) == true)
        {
            foreach (var fellow in GetFellowPractitioners(member, focus.Resource))
                GrantPracticeMasteryCentipoints(fellow.Member.progression, fellow.MethodId, 3_000);
        }
        if (primary is { Harmony.Tier: >= 1 })
        {
            var otherResource = focus.Resource == PracticeGrowthResource.Mp ? PracticeGrowthResource.Aura : PracticeGrowthResource.Mp;
            PracticeTrackSnapshot other = GetPracticeSnapshot(member.member_id, otherResource);
            if (other != null)
            {
                PracticeGrowthService.ApplyWork(member, otherResource, other.Threshold, other.CurveFlags, other.WorkFine * 35 / 100);
                GrantPracticeMasteryCentipoints(member.progression, other.SkillId, 4_000);
            }
        }
        PracticeGrowthService.SyncAuraActivationUnlock(member.progression, _skill_definition_index);
        focus.PayoutApplied = true;
        focus.Status = PracticeFocusStatus.Completed;
    }

    private List<(PartyMemberState Member, StringName MethodId)> GetFellowPractitioners(
        PartyMemberState member, PracticeGrowthResource resource)
    {
        var fellows = new List<(PartyMemberState Member, StringName MethodId)>();
        foreach (string id in _party_state.member_states.GetSortedIdStrings())
        {
            PartyMemberState fellow = GetMemberState(new StringName(id));
            if (fellow?.progression == null || fellow.is_dead || fellow.member_id == member.member_id)
                continue;
            StringName methodId = PracticeGrowthService.Track(fellow.progression, resource).ActiveMethodId;
            if (methodId != "" && fellow.progression.GetSkillProgress(methodId)?.is_learned == true)
                fellows.Add((fellow, methodId));
        }
        return fellows;
    }

    private static void RepricePracticeCurves(PartyMemberState member, PracticeGrowthService service)
    {
        foreach (PracticeGrowthResource resource in PracticeResources)
            RepriceActiveTrackCurve(member, resource, service.ResolveActiveCurveFlags(member.progression, resource));
    }

    private static void RepriceActiveTrackCurve(
        PartyMemberState member,
        PracticeGrowthResource resource,
        PracticeCurveFlags nextFlags
    )
    {
        PracticeTrackState state = PracticeGrowthService.Track(member.progression, resource);
        PracticeCurveFlags previousFlags = (PracticeCurveFlags)state.PricingCurveFlags;
        if (previousFlags == nextFlags)
            return;
        int capacity = member.progression.unit_base_attributes.GetAttributeValue(
            PracticeGrowthService.ResourceAttribute(resource)
        );
        if (state.PricingThreshold != 0)
        {
            state.InvestedWork = PracticeGrowthRules.Reprice(
                state.InvestedWork,
                state.PricingThreshold,
                previousFlags,
                state.PricingThreshold,
                nextFlags,
                capacity
            );
        }
        state.PricingCurveFlags = (int)nextFlags;
    }

    private static string PracticeSlotErrorText(string errorCode) => errorCode switch
    {
        "practice_slot_out_of_range" => "该功法没有这个拓印槽。",
        "practice_slot_zero_locked" => "功法本印槽不可改写。",
        "practice_slot_level_locked" => "功法等级尚未解锁这个拓印槽。",
        "practice_affix_not_comprehended" => "尚未感悟所选词条。",
        "practice_affix_unknown" => "所选词条不存在。",
        "practice_affix_track_mismatch" => "所选词条不适用于这条修炼轨道。",
        "practice_keystone_requires_ultimate_slot4" => "枢要词条只能放入合法的终极槽位。",
        "practice_affix_exceeds_slot_tier" => "词条品阶超过该槽位承载范围。",
        "practice_duplicate_affix_in_method" => "同一门功法不能重复装备同一词条。",
        _ => "无法调整这个拓印槽。",
    };

    private static readonly PracticeGrowthResource[] PracticeResources =
    {
        PracticeGrowthResource.Mp,
        PracticeGrowthResource.Aura,
    };
}
