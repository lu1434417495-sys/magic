using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_temporary_skill_progression_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            CheckDelayedProgressionAndRefresh();
            CheckUndefinedRefreshAndSourceContributions();
            CheckDirectProgressionAndScope();
        }
        catch (Exception error) { _test.Fail(error.ToString()); }
        RequestTestExit(_test.Finish("Temporary skill progression regression"));
    }

    private void CheckDelayedProgressionAndRefresh()
    {
        SkillDefinition blur = TestSkillDefinitionProjection.LoadSkillDefinition("mage_blur");
        var owner = Unit("owner", "player");
        owner.AddKnownActiveSkill(blur.SkillId);
        var attacker = Unit("enemy", "enemy");
        var definitions = new Dictionary<StringName, SkillDefinition> { [blur.SkillId] = blur };
        using var resolver = new BattleDamageResolver();
        using var mastery = new BattleSkillMasteryService();
        CombatEffectDefinition effect = blur.CombatProfile.EffectDefinitions.First(e => e.IsUnlockedAtSkillLevel(0));
        void Apply(SkillProgressionEligibility eligibility)
        {
            using var scope = owner.EnterSkillProgressionScope(eligibility);
            resolver.ResolveEffects(owner, owner, new[] { effect }, DamageResolutionContext.ForSkill(blur.SkillId));
        }
        bool CanReward() => mastery.BuildIncomingAttackDisadvantageGrant(owner, attacker,
            owner.GetStatusEffect(effect.StatusId), definitions) != null;

        Apply(SkillProgressionEligibility.Ineligible);
        _test.False(CanReward(), "temporary cast of already learned blur never earns delayed mastery");
        Apply(SkillProgressionEligibility.Eligible);
        _test.True(CanReward(), "normal refresh restores a normal contribution");
        BattleStatusDurationRules.AdvanceUnitProjection(owner, 20);
        Apply(SkillProgressionEligibility.Ineligible);
        _test.True(CanReward(), "temporary refresh preserves unexpired normal contribution");
        BattleStatusEffectState mixed = owner.GetStatusEffect(effect.StatusId);
        _test.Eq(mixed.ProgressionEligibleRemainingTu, effect.DurationTu - 20,
            "temporary refresh does not renew normal mastery lifetime");
        using (var payload = mixed.ToDictionaryLease())
        {
            var restored = BattleStatusEffectState.FromDictionary(payload.Value);
            _test.True(restored != null, "strict state round trip accepts current progression schema");
            _test.Eq(restored.ProgressionEligibleRemainingTu, mixed.ProgressionEligibleRemainingTu,
                "strict state round trip preserves mixed source deadline");
            payload.Value.Remove("skill_progression_remaining_tu");
            _test.True(BattleStatusEffectState.FromDictionary(payload.Value) == null,
                "strict state rejects a missing progression deadline");
        }
        var clone = owner.DuplicateForPreview();
        BattleStatusDurationRules.AdvanceUnitProjection(clone, effect.DurationTu - 20);
        _test.False(clone.GetStatusEffect(effect.StatusId).HasEligibleProgression,
            "detached state expires mastery while temporary effect remains active");
        _test.True(CanReward(), "detached time advancement cannot change live mastery eligibility");
        BattleStatusDurationRules.AdvanceUnitProjection(owner, effect.DurationTu - 20);
        _test.True(owner.HasStatusEffect(effect.StatusId), "temporary extension still has gameplay effect");
        _test.False(CanReward(), "exact normal expiry TU grants no mastery");
        owner.EraseStatusEffect(effect.StatusId);
        Apply(SkillProgressionEligibility.Ineligible);
        _test.False(CanReward(), "removed ordinary contribution cannot be resurrected by temporary reapplication");
        owner.SetKnownActiveSkillIds(Array.Empty<StringName>());
        _test.False(CanReward(), "temporary unlearned skill also earns no delayed mastery");
        owner.AddKnownActiveSkill(blur.SkillId);
        Apply(SkillProgressionEligibility.Eligible);
        BattleStatusDurationRules.AdvanceUnitProjection(owner, 20);
        Apply(SkillProgressionEligibility.Eligible);
        _test.Eq(owner.GetStatusEffect(effect.StatusId).ProgressionEligibleRemainingTu, effect.DurationTu,
            "a genuine normal recast renews its own eligibility");
    }

    private void CheckUndefinedRefreshAndSourceContributions()
    {
        BattleStatusEffectState Merge(string statusId, int duration, BattleStatusEffectState previous,
            SkillProgressionEligibility eligibility) => BattleStatusSemanticTable.MergeStatus(
                BattleRuntimeEffectDefinitions.Status(statusId, 1, duration), "caster", previous,
                sourceIdentity: BattleStatusSourceIdentity.Skill("caster", "source_skill"),
                progressionEligibility: eligibility);
        var status = Merge("progression_window_fixture", 100, null, SkillProgressionEligibility.Eligible);
        status.source_skill_id = "source_skill";
        status = Merge("progression_window_fixture", 20, status, SkillProgressionEligibility.Ineligible);
        _test.Eq(status.duration, 20, "undefined status follows native shortening refresh");
        _test.Eq(status.ProgressionEligibleRemainingTu, 20, "normal eligibility is clamped to shortened actual effect");
        var burning = Merge("burning", 60, null, SkillProgressionEligibility.Eligible);
        BattleStatusSemanticTable.AdvanceTimelineDurationResult(burning, 20);
        burning = Merge("burning", 100, burning, SkillProgressionEligibility.Ineligible);
        var contribution = burning.GetSourceContributionTyped(BattleStatusSourceIdentity.Skill("caster", "source_skill"));
        _test.True(contribution != null, "burning uses native source contributions");
        _test.Eq(contribution.ProgressionEligibleRemainingTu, 40, "temporary stack does not extend ordinary contribution eligibility");
        using var payload = burning.ToDictionaryLease();
        var restored = BattleStatusEffectState.FromDictionary(payload.Value);
        _test.Eq(restored.GetSourceContributionTyped(contribution.Identity).ProgressionEligibleRemainingTu,
            40, "source contribution codec retains ordinary eligibility lifetime");
    }

    private void CheckDirectProgressionAndScope()
    {
        var source = Unit("source", "player");
        var target = Unit("target", "enemy");
        var skill = TestSkillDefinitionProjection.LoadSkillDefinition("mage_bone_chill");
        source.AddKnownActiveSkill(skill.SkillId);
        using var mastery = new BattleSkillMasteryService();
        var result = new AttackEffectResolutionResult { AttackSuccess = true, Applied = true, Damage = 10 };
        mastery.RecordBonus(source, target, skill, 1);
        _test.True(mastery.ResolveActiveSkillMasteryAmount() > 0, "normal learned skill earns direct mastery");
        mastery.Clear();
        using (source.EnterSkillProgressionScope(SkillProgressionEligibility.Ineligible))
        {
            mastery.RecordTargetResult(source, target, skill, result);
            mastery.RecordBonus(source, target, skill, 1);
            _test.Eq(mastery.ResolveActiveSkillMasteryAmount(), 0, "temporary learned skill cannot earn direct or bonus mastery");
            using (source.EnterSkillProgressionScope(SkillProgressionEligibility.Eligible)) { }
            _test.Eq(source.CurrentSkillProgressionEligibility, SkillProgressionEligibility.Ineligible,
                "nested execution restores outer eligibility");
        }
        _test.Eq(source.CurrentSkillProgressionEligibility, SkillProgressionEligibility.Eligible,
            "command scope restores ordinary entry");
    }

    private static BattleUnitState Unit(string id, string faction)
    {
        var unit = BattleUnitTestBuilder.Create(id).InFaction(faction).At(Vector2I.Zero)
            .WithVitals(100, 100).WithResources(ap: 2, mp: 100, stamina: 100, movePoints: 8).Build();
        unit.source_member_id = faction == "player" ? "member_" + id : "";
        return unit;
    }
}
