using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    internal IReadOnlyList<BattleAmbushHitCompletion> GetAmbushStatusCompletions(BattleState state,
        BattleUnitState actor, BattleAmbushCommandPlan plan)
    {
        var result = new List<BattleAmbushHitCompletion>();
        if (state == null || plan == null || actor?.IsAlive() != true) return result;
        var current = _equipment_ability_damage_query?.CaptureAmbushPlan(state, actor,
            new Dictionary<StringName, bool>(), true);
        foreach (var hit in plan.HitCompletions())
        {
            if (!hit.QualifiedHpDamage || state.GetUnit(hit.TargetUnitId)?.IsAlive() != true
                || string.IsNullOrEmpty(hit.Candidate.Ambush.CompletionStatusId)) continue;
            foreach (var candidate in current?.Candidates ?? System.Array.Empty<BattleAmbushCandidate>())
                if (candidate.SourceKey == hit.Candidate.SourceKey && candidate.BindingId == hit.Candidate.BindingId
                    && candidate.ReactionId == hit.Candidate.ReactionId && candidate.ActionId == hit.Candidate.ActionId)
                { result.Add(hit); break; }
        }
        return result;
    }
    internal bool ResolveDetachedPreviewBarrier(BattleState state, BattleUnitState actor, BattleUnitState target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects) =>
        _equipment_ability_damage_query?.ResolveDetachedPreviewBarrier(state, actor, target, skill, effects) == true;
    internal int GetAmbushCompletionDuration(BattleState state, BattleUnitState actor, BattleAmbushCommandPlan plan)
    {
        if (plan == null || actor?.IsAlive() != true || BattleStatusSemanticTable.HasSkipTurnControl(actor)) return 0;
        var current = _equipment_ability_damage_query?.CaptureAmbushPlan(state, actor,
            new Dictionary<StringName, bool>(), true);
        int duration = 0;
        foreach (var request in plan.CompletionRequests())
            foreach (var candidate in current?.Candidates ?? System.Array.Empty<BattleAmbushCandidate>())
                if (candidate.SourceKey == request.SourceKey && candidate.BindingId == request.BindingId
                    && candidate.ReactionId == request.ReactionId && candidate.ActionId == request.ActionId
                    && candidate.Ambush.CompletionEffectGroupId == request.EffectGroupId
                    && candidate.Ambush.CompletionInvisibilityDurationTu == request.DurationTu)
                    duration = System.Math.Max(duration, request.DurationTu);
        return duration;
    }

    internal AttackPreviewData BuildAmbushAttackPreview(BattleState state, BattleUnitState actor, BattleUnitState target,
        SkillDefinition skill, IReadOnlyList<CombatEffectDefinition> effects, BattleGridService grid)
    {
        using var hit = new BattleHitResolver();
        using var resolution = new BattleSkillResolutionRules();
        var policy = new BattleAttackCheckPolicyService();
        policy.Setup(hit, _equipment_ability_damage_query as IBattleEquipmentAttackCheckQuery, grid);
        try
        {
            return policy.BuildAttackPreview(BattleAttackCheckPolicyService.AsPrimaryCommandPreview(policy.BuildSkillDefinitionAttackContext(state, actor, target, skill,
                "skill_attack_preview", "ambush_expected_damage", resolution.IsForceHitNoCritSkill(skill, actor), effects)));
        }
        finally { policy.Dispose(); }
    }

    internal BattleAmbushCommandPlan CaptureAmbushPreviewPlan(BattleState state, BattleUnitState actor,
        SkillDefinition skill, bool ownNormalAction, bool ordinaryMeleeCommand = true)
    {
        if (state == null || actor == null || skill == null || skill.LearnSourceKind == SkillLearnSourceKind.Internal
            || BattleSkillSpellClassificationRules.IsNormalSpell(skill)) return null;
        using var grid = new BattleGridService();
        var unseen = new Dictionary<StringName, bool>();
        foreach (var unit in state.EnumerateUnitsReadOnly())
            unseen[unit.unit_id] = BattleConcealmentRules.CaptureQualification(state, grid, actor, unit).HasUnseenQualification;
        return _equipment_ability_damage_query?.CaptureAmbushPlan(state, actor, unseen, ownNormalAction)
            ?.Clone(ordinaryMeleeCommand);
    }
}
