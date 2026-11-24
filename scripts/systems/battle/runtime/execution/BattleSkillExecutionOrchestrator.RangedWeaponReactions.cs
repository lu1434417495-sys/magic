using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleSkillExecutionOrchestrator
    : IBattleRangedWeaponAttackReactionSink
{
    void IBattleRangedWeaponAttackReactionSink.ResolveRangedWeaponAttackReaction(
        BattleRangedWeaponAttackReactionContext context
    )
    {
        ResolveRangedWeaponAttackReaction(context);
    }

    internal void ResolveRangedWeaponAttackReaction(
        BattleRangedWeaponAttackReactionContext context
    )
    {
        BattleUnitState attacker = context?.Attacker;
        BattleUnitState defender = context?.Defender;
        BattleRangedWeaponAttackSnapshot snapshot =
            context?.WeaponSnapshot ?? BattleRangedWeaponAttackSnapshot.Empty;
        if (
            Runtime == null
            || attacker?.IsAlive() != true
            || defender?.IsAlive() != true
            || attacker.unit_id == defender.unit_id
            || attacker.faction_id == ""
            || defender.faction_id == ""
            || attacker.faction_id == defender.faction_id
            || !snapshot.IsUsable
        )
        {
            return;
        }

        RangedWeaponReactionCandidate candidate = FindRangedWeaponReactionCandidate(
            defender,
            snapshot.WeaponFamily,
            context.TriggeringAttackSucceeded
        );
        if (candidate == null)
            return;

        Vector2I attackerAnchorBeforeReaction = attacker.GetAnchorCoord();
        BattleGridService gridService = Runtime.GetGridService();
        bool attackerOccupiedBeforeReaction = ReferenceEquals(
            gridService?.GetUnitAtCoord(context.BattleState, attackerAnchorBeforeReaction),
            attacker
        );

        bool presentsOrbit = context.Batch != null && BattleOrbitContentRules.Supports(candidate.SkillDefinition);
        BattleActionUnitSnapshot sourceBefore = presentsOrbit
            ? BattleActionUnitSnapshotCapture.Snapshot(context.BattleState, defender) : null;
        BattleActionUnitSnapshot targetBefore = presentsOrbit
            ? BattleActionUnitSnapshotCapture.Snapshot(context.BattleState, attacker) : null;
        using var orbitParticipants = presentsOrbit
            ? new BattlePresentationParticipantCapture(context.BattleState, context.Batch, defender, attacker) : null;
        orbitParticipants?.Checkpoint(BattlePresentationCheckpointKind.Prelude);

        ConsumeReadinessStacks(
            defender,
            candidate.Status,
            candidate.Profile.ConsumeStatusStacks
        );
        Runtime._append_changed_unit_id(context.Batch, defender.unit_id);
        context.Batch?.AddLogLine(
            $"{ReactionDisplayName(defender)} 的{candidate.SkillDefinition.DisplayName}被 {ReactionDisplayName(attacker)} 的{FormatWeaponFamily(snapshot.WeaponFamily)}攻击触发，消耗{candidate.Profile.ConsumeStatusStacks}次反应准备。"
        );

        BattleAttackCheckPolicyService attackPolicy =
            Runtime.GetAttackCheckPolicyService();
        BattleAttackCheckPolicyContext policyContext =
            attackPolicy.BuildSkillDefinitionAttackContext(
                context.BattleState,
                defender,
                attacker,
                candidate.SkillDefinition,
                "ranged_weapon_reaction",
                "execute",
                false
            );
        AttackCheckInput attackCheck = attackPolicy.BuildAttackCheck(
            policyContext,
            candidate.Profile.GetAttackRollBonus(candidate.SkillLevel),
            0
        );
        if (!candidate.Profile.AllowCritical)
            attackCheck = BattleAttackCheckInputRules.LockCritical(attackCheck);

        CombatEffectDefinition reactionDamage = BattleRuntimeEffectDefinitions.Damage(
            candidate.Profile.DamageTag,
            snapshot.TotalDiceCount,
            snapshot.DiceSides,
            0
        );
        using BattleLogicalAttackScope logicalAttack = BeginLogicalAttackForEffects(
            defender, new[] { reactionDamage }
        );
        try
        {
            var attackContext = new AttackContext
            {
                BattleState = context.BattleState,
                SkillId = candidate.SkillDefinition.SkillId,
                EventBatch = context.Batch,
                Action = logicalAttack.Context,
                DamageOriginKind = BattleDamageOriginKind.MainDirectEffect,
            };
            using BattleMeleeStrikePresentationCapture attackPresentation =
                presentsOrbit ? null : BattleMeleeStrikePresentationCapture.TryCreate(context.BattleState, defender,
                    attacker, context.Batch, new[] { reactionDamage });
            AttackEffectResolutionResult result = Runtime._damage_resolver.ResolveAttackEffects(
                defender,
                attacker,
                new[] { reactionDamage },
                attackCheck,
                attackContext
            );
            attackPresentation?.CaptureAttack(result);
            if (result.Applied)
                Runtime._append_changed_unit_id(context.Batch, attacker.unit_id);

            bool attackerOccupiesCurrentFootprint = false;
            foreach (Vector2I occupiedCoord in attacker.GetOccupiedCoordsReadViewTyped())
            {
                if (
                    ReferenceEquals(
                        gridService?.GetUnitAtCoord(context.BattleState, occupiedCoord),
                        attacker
                    )
                )
                {
                    attackerOccupiesCurrentFootprint = true;
                    break;
                }
            }
            bool defeatAlreadyCommitted =
                Runtime._looted_defeated_unit_ids.Contains(attacker.unit_id)
                || (attackerOccupiedBeforeReaction && !attackerOccupiesCurrentFootprint);
            if (!attacker.IsAlive() && !defeatAlreadyCommitted)
            {
                Runtime.HandleUnitDefeatedByRuntimeEffect(
                    attacker,
                    defender,
                    context.Batch,
                    $"{attacker.display_name} 被击倒。",
                    new BattleDefeatHandlingOptions(
                        recordEnemyDefeatedAchievement: true,
                        killProvenance: BattleKillProvenance.None
                    )
                );
            }

            string damageLabel = FormatDamageTag(candidate.Profile.DamageTag);
            string defenseLabel = FormatAttackDefenseMode(
                candidate.Profile.AttackDefenseModeKind
            );
            string resultLabel = result.AttackSuccess
                ? $"命中，造成{Math.Max(result.HpDamage, 0)}点{damageLabel}生命伤害"
                : "未命中";
            context.Batch?.AddLogLine(
                $"{candidate.SkillDefinition.DisplayName}以 {snapshot.TotalDiceCount}D{snapshot.DiceSides} 进行独立{defenseLabel}攻击：{resultLabel}；本次反击{(candidate.Profile.AllowCritical ? "可暴击" : "不能暴击")}。"
            );
            logicalAttack.Complete();
            orbitParticipants?.Checkpoint(BattlePresentationCheckpointKind.Contact);
            orbitParticipants?.Complete(new BattleOrbitReactionPresentation(sourceBefore, targetBefore,
                BattleActionUnitSnapshotCapture.Snapshot(context.BattleState, defender),
                BattleActionUnitSnapshotCapture.Snapshot(context.BattleState, attacker),
                result.AttackSuccess, result.HpDamage, result.ShieldAbsorbed, result.AnyImmune,
                candidate.SkillDefinition.CombatProfile.AnimationProfileId)
                { DamagePresentation = BattleDamagePresentation.From(result) });
        }
        catch
        {
            Runtime?.AbortActiveReactionBoundary();
            throw;
        }
    }

    private RangedWeaponReactionCandidate FindRangedWeaponReactionCandidate(
        BattleUnitState defender,
        StringName weaponFamily,
        bool triggeringAttackSucceeded
    )
    {
        foreach (StringName statusId in defender.GetSortedStatusEffectIdsTyped())
        {
            BattleStatusEffectState status = defender.GetStatusEffect(statusId);
            if (
                status == null
                || status.stacks <= 0
                || status.duration == 0
                || status.source_skill_id == ""
                || status.source_unit_id != defender.unit_id
            )
            {
                continue;
            }
            SkillDefinition skillDefinition = Runtime.GetSkillDefinitionTyped(
                status.source_skill_id
            );
            CombatRangedWeaponReactionDefinition profile =
                skillDefinition?.CombatProfile?.RangedWeaponReaction;
            if (
                profile == null
                || profile.ReadinessStatusId != status.status_id
                || !profile.SupportsWeaponFamily(weaponFamily)
                || status.stacks < profile.ConsumeStatusStacks
                || (triggeringAttackSucceeded && !profile.TriggerOnHit)
                || (!triggeringAttackSucceeded && !profile.TriggerOnMiss)
            )
            {
                continue;
            }
            int skillLevel = Math.Max(
                status.source_skill_level
                    ?? defender.GetKnownSkillLevelTyped(skillDefinition.SkillId, fallback: 0),
                0
            );
            return new RangedWeaponReactionCandidate(
                status,
                skillDefinition,
                profile,
                skillLevel
            );
        }
        return null;
    }

    private static void ConsumeReadinessStacks(
        BattleUnitState defender,
        BattleStatusEffectState status,
        int consumeCount
    )
    {
        int remaining = Math.Max(status?.stacks ?? 0, 0) - Math.Max(consumeCount, 1);
        if (remaining > 0)
            status.stacks = remaining;
        else if (status != null)
            defender.EraseStatusEffect(status.status_id);
    }

    private static string FormatWeaponFamily(StringName family) =>
        family == new StringName("bow")
            ? "弓"
            : family == new StringName("crossbow")
                ? "弩"
                : family.ToString();

    private static string FormatAttackDefenseMode(
        CombatSkillAttackDefenseMode defenseMode
    ) =>
        defenseMode switch
        {
            CombatSkillAttackDefenseMode.Touch => "接触",
            CombatSkillAttackDefenseMode.FlatFooted => "措手不及AC",
            CombatSkillAttackDefenseMode.Normal => "普通AC",
            _ => "配置AC",
        };

    private static string FormatDamageTag(StringName damageTag) =>
        damageTag == new StringName("force")
            ? "力场"
            : damageTag == new StringName("fire")
                ? "火焰"
                : damageTag == new StringName("cold")
                    ? "寒冷"
                    : damageTag.ToString();

    private sealed record RangedWeaponReactionCandidate(
        BattleStatusEffectState Status,
        SkillDefinition SkillDefinition,
        CombatRangedWeaponReactionDefinition Profile,
        int SkillLevel
    );
}
