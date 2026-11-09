using System;
using System.IO;
using System.Numerics;
using Godot;

public sealed class PracticeTrackSnapshot
{
    public PracticeGrowthResource Resource { get; init; }
    public StringName SkillId { get; init; }
    public string DisplayName { get; init; }
    public int Level { get; init; }
    public int Capacity { get; init; }
    public int Threshold { get; init; }
    public decimal DailyWork { get; init; }
    public decimal DailyRecovery { get; init; }
    public int Current { get; init; }
    public int EffectiveMaximum { get; init; }
    public decimal Mastery { get; init; }
    public decimal MasteryRequired { get; init; }
    public int NextFocusStep { get; init; }
    internal BigInteger WorkFine { get; init; }
    internal BigInteger RecoveryFine { get; init; }
}

public sealed partial class PracticeGrowthService
{
    private PracticeCatalogDefinition _practice;
    private ProgressionIdentityCatalogData _identity;

    internal void Configure(PracticeCatalogDefinition practice, ProgressionIdentityCatalogData identity)
    { _practice = practice; _identity = identity; }

    internal static PracticeTrackState Track(UnitProgress progress, PracticeGrowthResource resource) =>
        resource == PracticeGrowthResource.Mp ? progress.PracticeState.Mp : progress.PracticeState.Aura;

    internal static StringName ResourceAttribute(PracticeGrowthResource resource) =>
        resource == PracticeGrowthResource.Mp ? MpMaxAttr : AuraMaxAttr;

    internal PracticeTrackSnapshot Describe(PartyMemberState member, PracticeGrowthResource resource,
        AttributeSnapshot permanent, AttributeSnapshot effective)
    {
        var progress = member.progression;
        var trackName = resource == PracticeGrowthResource.Mp ? TrackMeditation : TrackCultivation;
        var active = GetActivePracticeSkillIds(progress, trackName);
        if (active.Count > 1)
            throw new InvalidDataException("More than one learned method in a practice track.");
        if (active.Count == 0)
            return null;
        StringName skillId = active[0];
        if (_practice == null || !_practice.Methods.TryGetValue(skillId, out var method)
            || !_practice.Identities.TryGetValue(member.subrace_id, out var identity)
            || identity.RaceId != member.race_id)
            throw new InvalidDataException($"Missing practice content for {skillId}/{member.subrace_id}.");
        StringName stageId;
        if (identity.StageBasis == PracticeStageBasis.Growth)
        {
            var profile = RacialGrowthRules.ResolveGrowthProfile(_identity, member.race_id, member.subrace_id);
            stageId = RacialGrowthRules.ResolveStage(profile, member.racial_growth_points)?.StageId ?? "";
        }
        else
            stageId = RacialGrowthRules.ResolveNaturalAgeStage(
                RacialGrowthRules.ResolveAgeProfile(_identity, member.race_id, member.subrace_id), member.biological_age_years);
        if (!identity.Stages.TryGetValue(stageId, out var stage))
            throw new InvalidDataException($"Missing practice stage {member.subrace_id}/{stageId}.");
        var skill = GetSkillDefinition(skillId);
        var learned = progress.GetSkillProgress(skillId);
        int tier = GetPracticeTier(skillId), level = learned.skill_level;
        int racial = resource == PracticeGrowthResource.Mp ? identity.MpPercent : identity.AuraPercent;
        int maturity = resource == PracticeGrowthResource.Mp ? stage.MpPercent : stage.AuraPercent;
        int will = permanent.GetValue("willpower");
        int main = permanent.GetValue(UnitBaseAttributes.ToStringName(method.MainAttribute));
        decimal efficiency = PracticeGrowthRules.AttributeEfficiency(main, will,
            method.MainAttribute == UnitBaseAttributeKind.Willpower);
        int characterLevel = Math.Clamp(progress.character_level, 1, 20);
        int threshold = PracticeGrowthRules.Threshold(resource, tier, level, characterLevel,
            racial, maturity, method.CapacityPercent[level]);
        BigInteger work = PracticeGrowthRules.QuantizeDailyWork(resource, tier, level, characterLevel,
            racial, maturity, method.SpeedPercent[level], efficiency);
        StringName attr = ResourceAttribute(resource);
        int recoveryPercent = resource == PracticeGrowthResource.Mp ? 12 + 2 * tier + level : 20 + 3 * tier + level;
        decimal recovery = ((decimal)permanent.GetValue(attr) * recoveryPercent / 100m + Math.Max(will / 5, 0))
            * method.RecoveryPercent / 100m;
        return new PracticeTrackSnapshot
        {
            Resource = resource, SkillId = skillId, DisplayName = skill.DisplayName, Level = level,
            Capacity = progress.unit_base_attributes.GetAttributeValue(attr), Threshold = threshold,
            WorkFine = work, RecoveryFine = PracticeGrowthRules.QuantizeWork(recovery),
            DailyWork = (decimal)work / (decimal)PracticeGrowthRules.FineUnitsPerWork, DailyRecovery = recovery,
            Current = resource == PracticeGrowthResource.Mp ? member.current_mp : member.current_aura,
            EffectiveMaximum = effective.GetValue(attr), Mastery = skill.MasteryPoints(learned.current_mastery),
            MasteryRequired = level >= 5 ? 0m : skill.MasteryPoints(skill.GetMasteryRequiredForLevel(level)),
            NextFocusStep = progress.PracticeState.NextFocusStep,
        };
    }

    internal static BigInteger StepShare(BigInteger daily, int remainder, out int nextRemainder)
    {
        BigInteger share = BigInteger.DivRem(daily + remainder, WorldTimeSystem.StepsPerDay, out var rest);
        nextRemainder = (int)rest;
        return share;
    }

    internal static void ApplyWork(PartyMemberState member, PracticeGrowthResource resource, int threshold, BigInteger work)
    {
        var progress = member.progression;
        var state = Track(progress, resource);
        int capacity = progress.unit_base_attributes.GetAttributeValue(ResourceAttribute(resource));
        if (state.PricingThreshold != 0 && state.InvestedWork >= PracticeGrowthRules.Price(capacity, state.PricingThreshold))
            throw new InvalidDataException("Practice unfinished work exceeds its saved point price.");
        if (state.PricingThreshold != 0 && state.PricingThreshold != threshold)
            state.InvestedWork = PracticeGrowthRules.Reprice(state.InvestedWork, state.PricingThreshold, threshold, capacity);
        var result = PracticeGrowthRules.AddWork(capacity, state.InvestedWork, threshold, work);
        progress.unit_base_attributes.SetAttributeValue(ResourceAttribute(resource), result.Capacity);
        state.InvestedWork = result.InvestedWork;
        state.PricingThreshold = threshold;
    }

    internal static void ApplyRecovery(PartyMemberState member, PracticeGrowthResource resource, BigInteger recovery, int maximum)
    {
        var state = Track(member.progression, resource);
        BigInteger whole = BigInteger.DivRem(state.RecoveryWork + recovery, PracticeGrowthRules.FineUnitsPerWork, out var rest);
        int current = resource == PracticeGrowthResource.Mp ? member.current_mp : member.current_aura;
        int missing = Math.Max(0, maximum - current);
        int amount = (int)BigInteger.Min(whole, missing);
        int next = Math.Min(maximum, checked(current + amount));
        if (resource == PracticeGrowthResource.Mp) member.SetCurrentMp(next);
        else member.SetCurrentAura(next);
        state.RecoveryWork = next >= maximum ? BigInteger.Zero : rest;
        if (next >= maximum) state.RecoveryStepRemainder = 0;
    }

    internal static void DiscardUnpaidRecovery(PracticeTrackState state)
    {
        state.RecoveryWork = BigInteger.Zero;
        state.RecoveryStepRemainder = 0;
    }
}
