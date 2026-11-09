using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;

public partial class CharacterManagementModule
{
    private PracticeCatalogDefinition _practice_definitions;
    internal void ConfigurePractice(PracticeCatalogDefinition definitions) => _practice_definitions = definitions;

    internal AttributeSnapshot GetPermanentPracticeAttributes(StringName memberId)
    {
        var member = GetMemberState(memberId);
        var context = build_attribute_source_context(memberId, new EquipmentState());
        context.equipment_state = Array.Empty<AttributeModifierDefinition>();
        context.passive_state = Array.Empty<AttributeModifierDefinition>();
        context.temporary_effects = Array.Empty<AttributeModifierDefinition>();
        context.reserved_mp_max = 0;
        context.SetEffectiveAgeStage(RacialGrowthRules.ResolveAgeRule(
            RacialGrowthRules.ResolveAgeProfile(_progression_identity_catalog, member.race_id, member.subrace_id),
            member.biological_age_years), "", "");
        context.trait_attribute_modifiers = CharacterTraitService.ResolveIdentityAttributeModifiers(
            context, _trait_def_index.Values, member.trait_instances);
        var service = new AttributeService();
        service.SetupContext(context);
        return service.GetSnapshot();
    }

    internal PracticeTrackSnapshot GetPracticeSnapshot(StringName memberId, PracticeGrowthResource resource)
    {
        var member = GetMemberState(memberId);
        if (member?.progression == null || _practice_definitions == null) return null;
        return _build_practice_growth_service().Describe(member, resource,
            GetPermanentPracticeAttributes(memberId), GetMemberAttributeSnapshot(memberId));
    }

    private PracticeSkillLearnStatus ValidatePracticeLearning(PartyMemberState member, StringName skillId,
        PracticeSkillLearnStatus status)
    {
        if (!status.IsPracticeSkill || (!status.CanLearn && !status.NeedsReplacement)) return status;
        var service = _build_practice_growth_service();
        int tier = service.GetPracticeTier(skillId);
        string error = "";
        if (Math.Max(1, member.progression.character_level) < new[] { 1, 5, 10, 15 }[tier])
            error = "practice_character_level_required";
        else if (tier > 0 && _practice_definitions != null
            && _practice_definitions.Methods.TryGetValue(skillId, out var method))
        {
            var permanent = GetPermanentPracticeAttributes(member.member_id);
            int requirement = new[] { 0, 12, 14, 16 }[tier];
            if (permanent.GetValue(UnitBaseAttributes.ToStringName(method.MainAttribute)) < requirement
                && permanent.GetValue("willpower") < requirement)
                error = "practice_permanent_attribute_required";
        }
        return error.Length == 0 ? status : PracticeSkillLearnStatus.Practice(
            status.TrackType, false, false, status.ExistingSkillId, error);
    }

    internal void AdvancePracticeAndNaturalProgression(int oldStep, int newStep)
    {
        if (_party_state == null || newStep <= oldStep) return;
        var service = _build_practice_growth_service();
        for (int step = checked(oldStep + 1); ; step++)
        {
            foreach (string key in _party_state.member_states.GetSortedIdStrings())
            {
                var member = GetMemberState(new StringName(key));
                if (member?.progression == null) continue;
                var progress = member.progression;
                AttributeSnapshot permanent = null, effective = null;
                if (!member.is_dead && _practice_definitions != null)
                {
                    permanent = GetPermanentPracticeAttributes(member.member_id);
                    effective = GetMemberAttributeSnapshot(member.member_id);
                }
                foreach (var resource in new[] { PracticeGrowthResource.Mp, PracticeGrowthResource.Aura })
                {
                    var state = PracticeGrowthService.Track(progress, resource);
                    if (step <= state.LastSettledWorldStep) continue;
                    if (member.is_dead)
                        PracticeGrowthService.DiscardUnpaidRecovery(state);
                    else if (_practice_definitions != null)
                    {
                        var snapshot = service.Describe(member, resource, permanent, effective);
                        if (snapshot != null)
                        {
                            BigInteger work = PracticeGrowthService.StepShare(snapshot.WorkFine, state.WorkStepRemainder, out int workRemainder);
                            state.WorkStepRemainder = workRemainder;
                            PracticeGrowthService.ApplyWork(member, resource, snapshot.Threshold, work);
                            BigInteger recovery = PracticeGrowthService.StepShare(snapshot.RecoveryFine, state.RecoveryStepRemainder, out int recoveryRemainder);
                            state.RecoveryStepRemainder = recoveryRemainder;
                            int maximum = GetMemberAttributeSnapshot(member.member_id).GetValue(PracticeGrowthService.ResourceAttribute(resource));
                            PracticeGrowthService.ApplyRecovery(member, resource, recovery, maximum);
                            if (snapshot.Level < 5)
                                GrantSkillMasteryFromSource(member.member_id, snapshot.SkillId, 4, "training");
                        }
                    }
                    state.LastSettledWorldStep = step;
                }
                if (!member.is_dead && step % WorldTimeSystem.StepsPerDay == 0)
                    _starting_boon_resource_support_service.ApplyDailyRecovery(member, _starting_boon_definition_index, 1,
                        GetMemberAttributeSnapshot(member.member_id).GetValue(AttributeService.AURA_MAX));
            }
            AdvanceNaturalProgressionToWorldStep(step);
            foreach (string key in _party_state.member_states.GetSortedIdStrings())
                CompletePracticeFocus(GetMemberState(new StringName(key)), step);
            if (step == newStep) break;
        }
    }

    internal bool TryStartPracticeFocus(IReadOnlyDictionary<StringName, PracticeGrowthResource> selections,
        int worldStep, out string reason)
    {
        reason = "";
        if (worldStep < 0 || worldStep > int.MaxValue - WorldTimeSystem.StepsPerDay)
        { reason = "当前世界时间无法开始潜修。"; return false; }
        if (selections == null || selections.Count == 0) { reason = "请选择潜修成员和功法。"; return false; }
        var starts = new List<(PartyMemberState Member, PracticeFocusState Focus)>();
        foreach (var selection in selections)
        {
            var member = GetMemberState(selection.Key);
            if (member?.progression == null || member.is_dead
                || !Enum.IsDefined(selection.Value)) { reason = "潜修成员或功法无效。"; return false; }
            var state = member.progression.PracticeState;
            if (worldStep < state.NextFocusStep || state.Focus?.Status == PracticeFocusStatus.Running)
            { reason = "成员尚未结束潜修间隔。"; return false; }
            var snapshot = GetPracticeSnapshot(selection.Key, selection.Value);
            if (snapshot == null) { reason = "成员尚未学习对应功法。"; return false; }
            starts.Add((member, new PracticeFocusState
            {
                FocusId = $"{selection.Key}:{worldStep}", SkillId = snapshot.SkillId, Resource = selection.Value,
                StartStep = worldStep, CompletesStep = checked(worldStep + 3), Status = PracticeFocusStatus.Running,
                Threshold = snapshot.Threshold, DailyWork = snapshot.WorkFine, DailyRecovery = snapshot.RecoveryFine,
            }));
        }
        foreach (var start in starts)
        {
            start.Member.progression.PracticeState.Focus = start.Focus;
            start.Member.progression.PracticeState.NextFocusStep = checked(worldStep + WorldTimeSystem.StepsPerDay);
        }
        return true;
    }

    private void CompletePracticeFocus(PartyMemberState member, int worldStep)
    {
        var focus = member?.progression?.PracticeState.Focus;
        if (focus == null || focus.Status != PracticeFocusStatus.Running || focus.PayoutApplied) return;
        if (member.is_dead) { focus.Status = PracticeFocusStatus.Cancelled; return; }
        if (worldStep < focus.CompletesStep) return;
        PracticeGrowthService.ApplyWork(member, focus.Resource, focus.Threshold, focus.DailyWork);
        int maximum = GetMemberAttributeSnapshot(member.member_id).GetValue(PracticeGrowthService.ResourceAttribute(focus.Resource));
        PracticeGrowthService.ApplyRecovery(member, focus.Resource, focus.DailyRecovery, maximum);
        var learned = member.progression.GetSkillProgress(focus.SkillId);
        if (learned?.is_learned == true && learned.skill_level < 5)
            GrantSkillMasteryFromSource(member.member_id, focus.SkillId, 120, "training");
        focus.PayoutApplied = true;
        focus.Status = PracticeFocusStatus.Completed;
    }
}
