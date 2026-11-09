using System;
using System.Collections.Generic;
using Godot;

public partial class BattleDamageResolver
{
    private IBattleIncomingAttackSpatialReactionPort _incomingAttackSpatialReactionPort;

    internal void SetIncomingAttackSpatialReactionPort(
        IBattleIncomingAttackSpatialReactionPort port
    ) => _incomingAttackSpatialReactionPort = port;

    internal bool TryResolveIncomingAttackSpatialReactionPreview(
        BattleDamagePreviewWorkingSet workingSet,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        DamageResolutionContext damageContext,
        Action<string> limitationSink = null
    )
    {
        if (
            workingSet?.BattleState == null
            || workingSet.SourcePreview == null
            || workingSet.TargetPreview == null
            || skill == null
        )
            return true;
        BattleAttackActionContext action = damageContext?.AttackAction
            ?.CloneForDetachedPreview(workingSet.RootDamageState);
        if (action == null)
        {
            BattleAttackDeliveryKind delivery = BattleAttackDeliveryRules.Resolve(
                skill,
                effects ?? Array.Empty<CombatEffectDefinition>(),
                new BattleUnitReadView(workingSet.SourcePreview)
            );
            if (delivery == BattleAttackDeliveryKind.Unknown)
                delivery = BattleAttackDeliveryKind.NonWeapon;
            action = new BattleAttackActionContext(
                new BattleAttackActionId(1),
                1,
                BattleEffectOrigin.PlayerCommand(),
                delivery,
                workingSet.RootDamageState
            );
        }
        var attackContext = new AttackContext
        {
            BattleState = workingSet.BattleState,
            SkillId = skill.SkillId,
            IsPreview = true,
            IsDetachedPreview = true,
            PreviewLimitationSink = limitationSink,
            DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
            Action = action,
        };
        return TryResolveIncomingAttackSpatialReaction(
            workingSet.SourcePreview,
            workingSet.TargetPreview,
            effects ?? Array.Empty<CombatEffectDefinition>(),
            new AttackCheckInput(skillId: skill.SkillId),
            attackContext
        );
    }

    internal bool TryResolveIncomingAttackSpatialReactionPreview(
        BattleDamagePreviewWorkingSet workingSet,
        StringName skillId,
        IReadOnlyList<CombatEffectDefinition> effects,
        DamageResolutionContext damageContext,
        Action<string> limitationSink = null
    ) =>
        !_skillDefinitionIndex.TryGetValue(skillId, out SkillDefinition skill)
        || TryResolveIncomingAttackSpatialReactionPreview(
            workingSet,
            skill,
            effects,
            damageContext,
            limitationSink
        );

    private DamageResolutionContext ResolveCanonicalDamageSourceFacts(
        DamageResolutionContext context
    )
    {
        context ??= DamageResolutionContext.Empty();
        BattleDamageSourceFacts existing = context.SourceFacts;
        if (!_skillDefinitionIndex.TryGetValue(context.SkillId, out SkillDefinition skill))
            return context;
        CombatSkillDefinition profile = skill.CombatProfile;
        bool singleUnit =
            profile?.TargetModeKind == BattleTargetMode.Unit
            && profile.TargetSelectionModeKind == BattleTargetSelectionMode.SingleUnit
            && profile.MinTargetCount == 1
            && profile.MaxTargetCount == 1;
        bool normalRoot =
            context.DamageOriginKind == BattleDamageOriginKind.MainDirectEffect
            && context.AttackAction?.Origin?.OriginKind == "player_command"
            && context.AttackAction.RootBoundaryId > 0;
        bool normalSpell = BattleSkillSpellClassificationRules.IsNormalSpell(skill);
        var facts = new BattleDamageSourceFacts(
            existing.DamageNature == DamageNatureKind.Unknown && normalSpell
                ? DamageNatureKind.Magical
                : existing.DamageNature,
            normalSpell,
            singleUnit,
            normalRoot,
            existing.ExcludeFromSpellAbsorption
        ) { HuntPlan = existing.HuntPlan, WeaponMaterial = existing.WeaponMaterial };
        return context.WithDamageSourceFacts(facts);
    }

    private DamageNatureKind ResolveDamageNature(
        BattleUnitState sourceUnit,
        CombatEffectDefinition effectDefinition,
        DamageResolutionContext damageContext
    )
    {
        if (effectDefinition == null)
            return DamageNatureKind.Unknown;
        if (effectDefinition.DamageNature != DamageNatureKind.Unknown)
            return effectDefinition.DamageNature;
        if (damageContext?.SourceFacts.DamageNature is DamageNatureKind.Nonmagical or DamageNatureKind.Magical)
            return damageContext.SourceFacts.DamageNature;
        return ShouldUseWeaponPhysicalDamageTag(effectDefinition)
            ? sourceUnit?.WeaponDamageNature ?? DamageNatureKind.Unknown
            : DamageNatureKind.Unknown;
    }

    private bool TryResolveIncomingAttackSpatialReaction(
        BattleUnitState attacker,
        BattleUnitState target,
        IReadOnlyList<CombatEffectDefinition> effects,
        AttackCheckInput attackCheck,
        AttackContext attackContext
    )
    {
        BattleAttackActionContext action = attackContext?.Action;
        BattleState state = attackContext?.BattleState;
        StringName skillId = attackContext?.SkillId ?? new StringName("");
        if (skillId == "")
            skillId = attackCheck.SkillId;
        if (
            _incomingAttackSpatialReactionPort == null
            || state == null
            || attacker?.IsAlive() != true
            || target?.IsAlive() != true
            || attacker.faction_id == ""
            || target.faction_id == ""
            || attacker.faction_id == target.faction_id
            || action == null
            || action.RootBoundaryId <= 0
            || action.Origin?.OriginKind != "player_command"
            || attackContext.DamageOriginKind != BattleDamageOriginKind.MainDirectEffect
            || !_skillDefinitionIndex.TryGetValue(skillId, out SkillDefinition skill)
            || skill.SkillTypeKind != SkillTypeKind.Active
            || skill.LearnSourceKind == SkillLearnSourceKind.Internal
            || skill.CombatProfile?.TargetModeKind != BattleTargetMode.Unit
            || skill.CombatProfile.TargetSelectionModeKind
                != BattleTargetSelectionMode.SingleUnit
            || skill.CombatProfile.MinTargetCount != 1
            || skill.CombatProfile.MaxTargetCount != 1
            || !ShouldResolveSpatialReactionAsAttack(attacker, skill, effects)
        )
            return true;

        bool IsLegalInDetachedState(
            BattleState detachedState,
            BattleUnitState detachedAttacker,
            BattleUnitState detachedTarget
        )
        {
            if (
                detachedState == null
                || detachedAttacker?.IsAlive() != true
                || detachedTarget?.IsAlive() != true
                || !BattleTargetTeamRules.IsUnitValidForFilter(
                    detachedAttacker,
                    detachedTarget,
                    skill.CombatProfile.TargetTeamFilter
                )
                || !BattleObservationRules.CanTarget(
                    detachedState,
                    _defenseGrid,
                    detachedAttacker,
                    detachedTarget
                )
                || (
                    skill.CombatProfile.RequiresLos
                    && !BattleSkillLineOfSightRules.HasClearTargetLine(
                        detachedState,
                        _defenseGrid,
                        detachedAttacker,
                        detachedTarget
                    )
                )
            )
                return false;
            int range = BattleRangeService.GetEffectiveSkillRange(detachedAttacker, skill);
            return _defenseGrid.GetDistanceBetweenUnits(detachedAttacker, detachedTarget) <= range;
        }

        bool reacted = _incomingAttackSpatialReactionPort.TryReact(
            new BattleIncomingAttackSpatialReactionContext
            {
                BattleState = state,
                Attacker = attacker,
                Target = target,
                Skill = skill,
                Effects = effects,
                AttackContext = attackContext,
                RootActionId = action.RootBoundaryId,
                Batch = attackContext.EventBatch,
                IsPreview = attackContext.IsPreview,
                IsDetachedPreview = attackContext.IsDetachedPreview,
                PreviewLimitationSink = attackContext.PreviewLimitationSink,
                IncomingAttackLegalInDetachedState = IsLegalInDetachedState,
            }
        );
        return !reacted || IsLegalInDetachedState(state, attacker, target);
    }

    private static bool ShouldResolveSpatialReactionAsAttack(
        BattleUnitState attacker,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects
    )
    {
        CombatSkillDefinition profile = skill?.CombatProfile;
        if (attacker == null || profile == null)
            return false;
        CombatSkillAttackResolutionMode resolutionMode =
            profile.GetEffectiveAttackResolutionMode(
                Math.Max(attacker.GetKnownSkillLevelTyped(skill.SkillId), 0)
            );
        if (resolutionMode == CombatSkillAttackResolutionMode.DirectEffect)
            return false;
        foreach (
            CombatEffectDefinition effect
            in effects ?? Array.Empty<CombatEffectDefinition>()
        )
        {
            if (
                effect != null
                && (
                    effect.EffectKind == BattleEffectKind.Damage
                    || (
                        effect.EffectKind == BattleEffectKind.Execute
                        && effect.ResolveAsWeaponAttack
                    )
                )
                && effect.SaveDcModeKind != BattleSaveDcMode.CasterSpell
                && effect.SaveDc <= 0
            )
                return true;
        }
        return false;
    }
}
