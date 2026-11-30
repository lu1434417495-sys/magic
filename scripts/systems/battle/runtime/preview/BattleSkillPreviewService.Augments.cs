using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed partial class BattleSkillPreviewService
{
    private sealed class DetachedEquipmentSpellScope : IDisposable
    {
        private readonly BattleUnitState _unit;
        private readonly BattleEquipmentSpellCast _previous;

        internal DetachedEquipmentSpellScope(BattleUnitState unit, BattleEquipmentSpellCast cast)
        {
            _unit = unit;
            _previous = unit?.EquipmentSpellCast;
            if (unit != null)
            {
                unit.EquipmentSpellCast = cast;
            }
        }

        public void Dispose()
        {
            if (_unit != null)
            {
                _unit.EquipmentSpellCast = _previous;
            }
        }
    }

    internal void PreviewSkillCommand(
        BattleUnitReadView activeUnit,
        BattleCommand command,
        BattlePreview preview,
        BattleAvailableSkillEntry skillEntry = null,
        bool includePostPreviewAugments = true
    )
    {
        if (preview == null)
        {
            return;
        }
        BattleDetachedUnitPreviewScope previewScope;
        using (
            BattleAiDecisionProbe.BeginDetail(
                BattleAiDecisionProbe.Detail.DetachedUnitScope
            )
        )
        {
            previewScope = new BattleDetachedUnitPreviewScope(activeUnit);
        }
        using var ownedPreviewScope = previewScope;
        BattleUnitState detached = previewScope.Actor;
        // This detached actor is the command's effective-level projection, never the learned-skill owner.
        if (skillEntry != null && detached != null)
        {
            detached.ProfessionStartupDiscountEligible =
                skillEntry.EntryRef.SourceKind == BattleSkillEntrySourceKind.KnownSkill;
            detached.CurrentSkillProgressionEligibility = ResolveEntryProgressionEligibility(
                detached,
                skillEntry
            );
            detached.SetKnownSkillLevelTyped(skillEntry.EntryRef.SkillId, skillEntry.SkillLevel);
        }

        IBattleSkillPreviewRuntimePort runtime = Runtime;
        SkillDefinition skill = runtime?.GetSkillDefinition(command?.skill_id ?? new StringName(""));
        BattleSkillResolutionPolicy policy = skill == null
            ? null
            : runtime?.GetSkillResolutionQuery()?.BuildSkillResolutionPolicy(
                skill,
                previewScope.ReadView,
                command?.skill_variant_id ?? new StringName(""),
                _targetValidationService?._normalize_target_unit_ids(
                    command,
                    skill.CombatProfile?.AllowRepeatTarget == true
                )
            );

        // Pre-preview augment scopes in canonical order:
        // 100 Melee -> 200 Hunt -> 300 Equipment Spell/Insight -> 350 Equipment Ranged -> validate.
        if (
            command?.GetEquipmentMeleeAugment()?.HasAny == true
            && runtime?.TryBeginMeleePreview(detached, command, out StringName meleeReason) == false
        )
        {
            preview.AddLogLine($"装备附伤选项不可用：{meleeReason}。");
            return;
        }

        if (command?.GetHuntCaptureAugment()?.IsActive == true)
        {
            if (
                runtime == null
                || !runtime.TryQuoteHuntCapturePreview(
                    detached,
                    command,
                    skill,
                    policy?.EffectDefinitions,
                    out BattleHuntCaptureQuote huntQuote
                )
            )
            {
                preview.AddLogLine("收网选择不可用或报价已过期。");
                return;
            }
            detached.EquipmentTemporalState.HuntPreviewQuote = huntQuote;
        }

        BattleEquipmentSpellCast spellCast = runtime?.CaptureEquipmentSpellPreviewCast(
            detached,
            command,
            skill,
            policy
        );
        using var spellScope = new DetachedEquipmentSpellScope(detached, spellCast);

        IDisposable rangedScope = null;
        if (
            runtime != null
            && !runtime.TryBeginEquipmentRangedPreview(
                detached,
                command,
                skill,
                policy?.EffectDefinitions,
                out rangedScope
            )
        )
        {
            rangedScope?.Dispose();
            preview.AddLogLine("本次远程装备强化选择无效或次数已耗尽。");
            return;
        }
        using IDisposable ownedRangedScope = rangedScope;

        if (
            runtime != null
            && !runtime.IsEquipmentSpellOptionalAvailable(detached?.EquipmentSpellCast, detached)
        )
        {
            preview.AddLogLine("本次法术强化不可用或每日次数已用尽。");
            return;
        }

        _preview_skill_command(previewScope, command, preview, skillEntry);

        // Damage projection belongs to the command scope: spell options and prepared
        // bonuses must remain frozen until every projection has finished. The generic
        // projection includes the frozen ranged main multiplier but not its post-hit
        // supplements; ApplyEquipmentRangedPreview appends those once, after this base projection.
        IReadOnlyList<CombatEffectDefinition> effectivePreviewEffects = policy?.EffectDefinitions;
        if (preview.allowed)
        {
            // Reprojection must use the same effective level, costs and W quote as
            // the initial preview, while leaving the resolution policy unchanged.
            if (skill?.CombatProfile?.Windup != null)
            {
                if (
                    !BattleWindupRules.TryBuildQuote(
                        detached,
                        skill,
                        command.windup_tier,
                        out BattleWindupQuote windupQuote,
                        out string windupBlockReason
                    )
                )
                {
                    preview.allowed = false;
                    preview.AddLogLine(windupBlockReason);
                    return;
                }
                effectivePreviewEffects = BattleWindupRules.ApplyWeaponDiceMultiplier(
                    effectivePreviewEffects,
                    windupQuote.WeaponDiceMultiplier
                );
            }
            if (includePostPreviewAugments)
            {
                ProjectPostPreviewAugments(
                    detached,
                    command,
                    skill,
                    policy,
                    effectivePreviewEffects,
                    preview
                );
            }
        }

        runtime?.ApplyEquipmentRangedPreview(detached, effectivePreviewEffects, preview);
    }

    private void ProjectPostPreviewAugments(
        BattleUnitState detachedActor,
        BattleCommand command,
        SkillDefinition skill,
        BattleSkillResolutionPolicy policy,
        IReadOnlyList<CombatEffectDefinition> effectiveEffects,
        BattlePreview preview
    )
    {
        using var detail = BattleAiDecisionProbe.BeginDetail(
            BattleAiDecisionProbe.Detail.PostPreviewAugments
        );
        IBattleSkillPreviewRuntimePort runtime = Runtime;
        if (runtime == null || detachedActor == null || preview == null)
        {
            return;
        }

        // Order 100: Defense damage range / equipment melee damage range
        bool hasMeleeOptions = command?.GetEquipmentMeleeAugment()?.HasAny == true;
        bool hasEquipmentDamage = hasMeleeOptions || runtime.HasEquipmentDamageBindings(detachedActor);
        bool defenseProjected =
            (
                runtime.HasRelevantDefensePreview()
                || runtime.RequiresCommandScopedDamagePreview(detachedActor)
            )
            && ProjectDefenseDamageRange(detachedActor, command, skill, effectiveEffects, preview);
        if (!defenseProjected && hasEquipmentDamage)
        {
            ProjectEquipmentDamageRange(detachedActor, command, skill, effectiveEffects, preview);
        }

        // Order 200: Hunt capture expected damage
        ProjectHuntCaptureExpectedDamage(detachedActor, command, skill, effectiveEffects, preview);

        // Order 400: Ritual attack preview
        ProjectRitualAttackPreview(detachedActor, skill, effectiveEffects, preview);

        // Order 450: Canonical structured expected outcome + stealth/ambush benefits.
        // ExpectedOutcome runs on a clean clone without ranged/hunt overrides so AI
        // consumes canonical base expectations while incremental ranged/hunt previews
        // stay additive without double counting.
        bool ordinaryMeleeCommand = runtime.IsBonusStepEligibleCommand(command);
        BattleAmbushCommandPlan ambushPlan = skill == null
            ? null
            : runtime.CaptureAmbushPreviewPlan(detachedActor, skill, ordinaryMeleeCommand);
        BattleSkillExpectedOutcomePreview expectedOutcome = BuildCanonicalExpectedOutcome(
            detachedActor,
            command,
            skill,
            policy,
            effectiveEffects,
            preview,
            ambushPlan
        );
        preview.SetExpectedOutcome(expectedOutcome);

        ProjectStealthBenefits(
            detachedActor,
            skill,
            effectiveEffects,
            preview,
            ambushPlan,
            expectedOutcome
        );

        // Order 500: Equipment insight log lines (after ritual and stealth previews)
        ProjectEquipmentInsightLogLines(detachedActor, command, preview);
    }

    private BattleSkillExpectedOutcomePreview BuildCanonicalExpectedOutcome(
        BattleUnitState detachedActor,
        BattleCommand command,
        SkillDefinition skill,
        BattleSkillResolutionPolicy policy,
        IReadOnlyList<CombatEffectDefinition> effectiveEffects,
        BattlePreview preview,
        BattleAmbushCommandPlan ambushPlan
    )
    {
        using var detail = BattleAiDecisionProbe.BeginDetail(
            BattleAiDecisionProbe.Detail.ExpectedOutcome
        );
        IBattleSkillPreviewRuntimePort runtime = Runtime;
        if (runtime == null || detachedActor == null || skill?.CombatProfile == null || preview == null)
        {
            return null;
        }
        bool requiresCleanActor =
            detachedActor.EquipmentRangedCommandState != null
            || detachedActor.EquipmentTemporalState.HuntPreviewQuote != null;
        BattleUnitState expectedActor = detachedActor;
        if (requiresCleanActor)
        {
            expectedActor = detachedActor.DuplicateForPreview();
            expectedActor.EquipmentRangedCommandState = null;
            expectedActor.EquipmentTemporalState.HuntPreviewQuote = null;
        }

        IReadOnlyList<CombatEffectDefinition> outcomeEffects = effectiveEffects
            ?? Array.Empty<CombatEffectDefinition>();
        if (policy != null && !policy.RoutesToUnitTargeting && policy.GroundCastVariantDefinition != null)
        {
            IReadOnlyList<CombatEffectDefinition> terrainEffects =
                runtime.CollectGroundTerrainEffectDefinitions(
                    skill,
                    policy.GroundCastVariantDefinition,
                    new BattleUnitReadView(expectedActor)
                );
            if (terrainEffects != null && terrainEffects.Count > 0)
            {
                var combined = new List<CombatEffectDefinition>(outcomeEffects.Count + terrainEffects.Count);
                combined.AddRange(outcomeEffects);
                combined.AddRange(terrainEffects);
                outcomeEffects = combined;
            }
        }

        int knownSkillLevel = expectedActor.GetKnownSkillLevelTyped(skill.SkillId);
        int skillLevel = knownSkillLevel > 0
            ? knownSkillLevel
            : expectedActor.KnowsActiveSkill(skill.SkillId)
                ? 1
                : 0;
        return runtime.BuildExpectedOutcomePreview(
            expectedActor,
            skill,
            command,
            preview,
            outcomeEffects,
            skillLevel,
            ambushPlan
        );
    }

    private static SkillProgressionEligibility ResolveEntryProgressionEligibility(
        BattleUnitState unit,
        BattleAvailableSkillEntry entry
    ) =>
        entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.TemporaryStudy
        || entry.EntryRef.SourceKind == BattleSkillEntrySourceKind.EquipmentSkill
            && !UnitHasLearnedActiveSkill(unit, entry.EntryRef.SkillId)
            ? SkillProgressionEligibility.Ineligible
            : SkillProgressionEligibility.Eligible;

    private static bool UnitHasLearnedActiveSkill(BattleUnitState unit, StringName skillId)
    {
        if (unit == null || skillId == "")
        {
            return false;
        }
        return unit.KnowsActiveSkill(skillId) || unit.GetKnownSkillLevelTyped(skillId, 0) > 0;
    }

    private string ResolvePreviewUnitDisplayName(StringName unitId)
    {
        BattleUnitReadView unitView = Runtime?.GetStateView().GetUnit(unitId) ?? default;
        return unitView.IsValid ? unitView.DisplayName : unitId.ToString();
    }

    private void ProjectEquipmentInsightLogLines(
        BattleUnitState detachedActor,
        BattleCommand command,
        BattlePreview preview
    )
    {
        if (
            detachedActor?.EquipmentSpellCast
                is { InsightTargetId: var insightTarget, InsightProfile: not null } insightCast
            && insightTarget != ""
        )
        {
            string name = ResolvePreviewUnitDisplayName(insightTarget);
            preview.AddLogLine(
                $"洞见：{name} 本次第一次符合条件的意志豁免 -{insightCast.InsightProfile.InsightSavePenalty}；免疫不消耗。"
            );
        }
        else if (command.GetEquipmentInsightTargetId() != "")
        {
            preview.AddLogLine("所选洞见目标不在本次可作用目标中，本次不消耗洞见。");
        }
    }

    private void ProjectEquipmentDamageRange(
        BattleUnitState actor,
        BattleCommand command,
        SkillDefinition previewSkill,
        IReadOnlyList<CombatEffectDefinition> commandEffects,
        BattlePreview preview
    )
    {
        if (preview.TargetUnitIdsTyped.Count == 0)
        {
            return;
        }
        IReadOnlyList<CombatEffectDefinition> effects = commandEffects
            ?? Array.Empty<CombatEffectDefinition>();
        CombatEffectDefinition repeat = effects.FirstOrDefault(effect =>
            effect.EffectKind is BattleEffectKind.RepeatAttackUntilFail
                or BattleEffectKind.FixedRepeatAttack
        );
        if (repeat != null)
        {
            effects = BattleRepeatAttackEffectRules.BuildPreviewEffects(
                effects,
                repeat,
                Runtime.ResolveRepeatAttackPreviewStageCount(actor, previewSkill, repeat)
            );
        }
        if (!effects.Any(effect => effect.EffectKind == BattleEffectKind.Damage))
        {
            return;
        }

        (int Damage, int Drained, int Restored, StringName Kind) Estimate(
            BattleDamagePreviewRollMode mode
        )
        {
            BattleDetachedPreviewState detached = Runtime.CreateDetachedPreviewState(actor);
            if (detached == null)
            {
                return default;
            }
            BattleUnitState source = detached.GetUnit(actor.unit_id);
            BattleAttackActionContext ambushAction = Runtime.BuildAmbushPreviewAction(
                source,
                command,
                effects
            );
            int total = 0;
            int totalDrained = 0;
            int totalRestored = 0;
            StringName resourceKind = "";
            foreach (StringName id in preview.TargetUnitIdsTyped)
            {
                BattleUnitState target = detached.GetUnit(id);
                if (target?.IsAlive() != true)
                {
                    continue;
                }
                BattleDamagePreviewWorkingSet working = BattleDamagePreviewWorkingSet.FromDetachedState(
                    source,
                    target,
                    detached.State
                );
                DamageResolutionContext context = DamageResolutionContext.Create(
                        false,
                        true,
                        true,
                        skillId: command.skill_id
                    )
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithBattleState(detached.State)
                    .WithAttackCheck()
                    .WithAttackAction(ambushAction)
                    .WithDetachedPreviewMode();
                if (
                    !Runtime.TryResolveIncomingAttackSpatialReactionPreview(
                        working,
                        previewSkill,
                        effects,
                        context,
                        line => preview.AddLogLine(line)
                    )
                )
                {
                    continue;
                }
                foreach (CombatEffectDefinition effect in effects)
                {
                    if (effect.EffectKind != BattleEffectKind.Damage)
                    {
                        continue;
                    }
                    if (!working.TargetPreview.IsAlive() || !working.SourcePreview.IsAlive())
                    {
                        break;
                    }
                    BattleDamagePreviewResult effectPreview = Runtime.PreviewDamageEffectOnWorkingSet(
                        working,
                        effect,
                        context,
                        mode
                    );
                    if (effectPreview == null)
                    {
                        continue;
                    }
                    total += effectPreview.HpDamage;
                    totalDrained += effectPreview.ResourceDrained;
                    totalRestored += effectPreview.ResourceRestored;
                    if (effectPreview.ResourceTransferKind != "")
                    {
                        resourceKind = effectPreview.ResourceTransferKind;
                    }
                }
                source = working.SourcePreview;
            }
            return (total, totalDrained, totalRestored, resourceKind);
        }

        var minimum = Estimate(BattleDamagePreviewRollMode.Minimum);
        var maximum = Estimate(BattleDamagePreviewRollMode.Maximum);
        StringName resourceKind = maximum.Kind != "" ? maximum.Kind : minimum.Kind;
        preview.SetDamagePreview(
            new BattleSkillDamagePreview(
                minimum.Damage > 0 || maximum.Damage > 0,
                minimum.Damage,
                Math.Max(minimum.Damage, maximum.Damage),
                Array.Empty<BattleDamageEffectRange>(),
                resourceKind,
                minimum.Drained,
                Math.Max(minimum.Drained, maximum.Drained),
                minimum.Restored,
                Math.Max(minimum.Restored, maximum.Restored)
            )
        );
    }

    private bool ProjectDefenseDamageRange(
        BattleUnitState source,
        BattleCommand command,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattlePreview preview
    )
    {
        effects ??= Array.Empty<CombatEffectDefinition>();
        if (!effects.Any(e => e.EffectKind == BattleEffectKind.Damage))
        {
            return false;
        }
        IReadOnlyList<StringName> defenseTargets =
            skill?.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain
                ? preview.RandomChainImpactCandidateUnitIdsTyped
                : preview.TargetUnitIdsTyped;
        bool commandScoped = Runtime.RequiresCommandScopedDamagePreview(source, defenseTargets);
        if (!commandScoped && !Runtime.HasRelevantDefensePreview(defenseTargets))
        {
            return false;
        }
        CombatEffectDefinition repeat = effects.FirstOrDefault(e =>
            e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail
        );
        int stages = repeat == null
            ? 1
            : Runtime.ResolveRepeatAttackPreviewStageCount(source, skill, repeat);
        bool attack = preview.hit_preview != null;
        bool ordinaryMeleeCommand = Runtime.IsBonusStepEligibleCommand(command);
        if (skill?.CombatProfile?.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain)
        {
            // Candidate IDs are alternatives for the next random hop, never a frozen AOE.
            foreach (StringName id in preview.RandomChainImpactCandidateUnitIdsTyped)
            {
                BattleEquipmentDefenseCommandProjection next = Runtime.ResolveDefenseScenarioPreview(
                    source,
                    skill,
                    effects,
                    new[] { id },
                    BattleDamagePreviewRollMode.Average,
                    10,
                    stages,
                    attack,
                    ambushPlan: Runtime.CaptureAmbushPreviewPlan(source, skill, ordinaryMeleeCommand)
                );
                BattleEquipmentDefenseUnitProjection row = next.Units[id];
                if (
                    row.DefenseReduction > 0
                    || row.CancelledHits > 0
                    || row.RecoveryHealing > 0
                    || next.Units.Values.Any(r => r.RedirectedHpDamage > 0)
                )
                {
                    preview.AddLogLine(
                        $"随机下一跳若选中 {ResolvePreviewUnitDisplayName(id)}：平均骰情景受伤 {row.DirectHpDamage}、恢复 {row.RecoveryHealing}，结算生命 {row.HpAfter}；后续随机路线将重新判断防守。"
                    );
                }
                foreach (
                    BattleEquipmentDefenseUnitProjection receiver in next.Units.Values.Where(r =>
                        r.RedirectedHpDamage > 0
                    )
                )
                {
                    preview.AddLogLine(
                        $"{ResolvePreviewUnitDisplayName(receiver.UnitId)}：上述下一跳的代伤情景损失 {receiver.RedirectedHpDamage} 生命、恢复 {receiver.RecoveryHealing}，结算生命 {receiver.HpAfter}。"
                    );
                }
            }
            // Candidate notes do not replace the command's original damage range.
            return false;
        }
        BattleEquipmentDefenseCommandProjection minimum = Runtime.ResolveDefenseScenarioPreview(
            source,
            skill,
            effects,
            preview.TargetUnitIdsTyped,
            BattleDamagePreviewRollMode.Minimum,
            20,
            stages,
            attack,
            ambushPlan: Runtime.CaptureAmbushPreviewPlan(source, skill, ordinaryMeleeCommand)
        );
        BattleEquipmentDefenseCommandProjection maximum = Runtime.ResolveDefenseScenarioPreview(
            source,
            skill,
            effects,
            preview.TargetUnitIdsTyped,
            BattleDamagePreviewRollMode.Maximum,
            1,
            stages,
            attack,
            ambushPlan: Runtime.CaptureAmbushPreviewPlan(source, skill, ordinaryMeleeCommand)
        );
        bool changesDamage = minimum.Units.Values
            .Concat(maximum.Units.Values)
            .Any(row =>
                row.DefenseReduction > 0
                || row.CancelledHits > 0
                || row.RedirectedHpDamage > 0
                || row.RecoveryHealing > 0
            );
        if (!changesDamage && !commandScoped)
        {
            return false;
        }
        BattleDefenseResourceTransfer lowTransfer = minimum.ResourceTransfer;
        BattleDefenseResourceTransfer highTransfer = maximum.ResourceTransfer;
        StringName transferKind = lowTransfer.GetSharedKind(highTransfer);
        if (transferKind == null)
        {
            lowTransfer = highTransfer = default;
        }
        int maxDamage = Math.Max(minimum.DirectTargetHpDamage, maximum.DirectTargetHpDamage);
        preview.SetDamagePreview(
            new BattleSkillDamagePreview(
                maxDamage > 0
                    || minimum.HasHpDamageEvent
                    || maximum.HasHpDamageEvent
                    || transferKind != "mp",
                Math.Min(minimum.DirectTargetHpDamage, maximum.DirectTargetHpDamage),
                maxDamage,
                Array.Empty<BattleDamageEffectRange>(),
                transferKind,
                Math.Min(lowTransfer.Drained, highTransfer.Drained),
                Math.Max(lowTransfer.Drained, highTransfer.Drained),
                Math.Min(lowTransfer.Restored, highTransfer.Restored),
                Math.Max(lowTransfer.Restored, highTransfer.Restored)
            )
        );
        foreach (KeyValuePair<StringName, BattleEquipmentDefenseUnitProjection> pair in maximum.Units)
        {
            BattleEquipmentDefenseUnitProjection high = pair.Value;
            BattleEquipmentDefenseUnitProjection low = minimum.Units[pair.Key];
            if (
                high.RedirectedHpDamage == 0
                && low.RedirectedHpDamage == 0
                && high.DefenseReduction == 0
                && low.DefenseReduction == 0
                && high.CancelledHits == 0
                && low.CancelledHits == 0
                && high.RecoveryHealing == 0
                && low.RecoveryHealing == 0
            )
            {
                continue;
            }
            string name = ResolvePreviewUnitDisplayName(pair.Key);
            if (high.CancelledHits > 0 || low.CancelledHits > 0)
            {
                preview.AddLogLine($"{name}：掩护可取消下一次命中。");
            }
            if (high.DefenseReduction > 0 || low.DefenseReduction > 0)
            {
                preview.AddLogLine(
                    $"{name}：本次主伤害防守减少 {Math.Min(low.DefenseReduction, high.DefenseReduction)}—{Math.Max(low.DefenseReduction, high.DefenseReduction)}。"
                );
            }
            if (high.RecoveryHealing > 0 || low.RecoveryHealing > 0)
            {
                preview.AddLogLine(
                    $"{name}：伤害后恢复 {Math.Min(low.RecoveryHealing, high.RecoveryHealing)}—{Math.Max(low.RecoveryHealing, high.RecoveryHealing)} 生命；低伤害情景结算生命 {low.HpAfter}，高伤害情景结算生命 {high.HpAfter}。"
                );
            }
            if (high.RedirectedHpDamage > 0 || low.RedirectedHpDamage > 0)
            {
                preview.AddLogLine(
                    $"{name}：代伤可能损失 {Math.Min(low.RedirectedHpDamage, high.RedirectedHpDamage)}—{Math.Max(low.RedirectedHpDamage, high.RedirectedHpDamage)} 生命；低伤害情景结算生命 {low.HpAfter}，高伤害情景结算生命 {high.HpAfter}{(Math.Min(low.HpAfter, high.HpAfter) <= 0 ? "，存在倒下风险" : "")}。"
                );
            }
        }
        return true;
    }

    private void ProjectHuntCaptureExpectedDamage(
        BattleUnitState actor,
        BattleCommand command,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattlePreview preview
    )
    {
        if (
            actor.EquipmentTemporalState.HuntPreviewQuote == null
            || effects == null
            || preview.hit_preview == null
        )
        {
            return;
        }
        CombatEffectDefinition repeat = effects.FirstOrDefault(e =>
            e.EffectKind is BattleEffectKind.FixedRepeatAttack or BattleEffectKind.RepeatAttackUntilFail
        );
        int stages = repeat == null
            ? 1
            : Runtime.ResolveRepeatAttackPreviewStageCount(actor, skill, repeat);
        BattleEquipmentDefenseCommandProjection capture = Runtime.ResolveDefenseExpectedPreview(
            actor,
            skill,
            effects,
            preview.TargetUnitIdsTyped,
            stages,
            true,
            hitProbabilities: preview.hit_preview
        );
        BattleUnitState ordinaryActor = actor.DuplicateForPreview();
        ordinaryActor.EquipmentTemporalState.HuntPreviewQuote = null;
        BattleCommand ordinaryCommand = command.Clone();
        ordinaryCommand.RemoveAugment<BattleHuntCaptureCommandAugment>();
        var ordinaryPreview = new BattlePreview();
        using var ordinaryScope = new BattleDetachedUnitPreviewScope(ordinaryActor);
        _preview_skill_command(ordinaryScope, ordinaryCommand, ordinaryPreview);
        BattleEquipmentDefenseCommandProjection ordinary = Runtime.ResolveDefenseExpectedPreview(
            ordinaryActor,
            skill,
            effects,
            preview.TargetUnitIdsTyped,
            stages,
            true,
            hitProbabilities: ordinaryPreview.hit_preview
        );
        preview.HuntCaptureExpectedTotalDamage = capture.DirectTargetHpDamage;
        preview.HuntCaptureExpectedAdditionalDamage = Math.Max(
            capture.DirectTargetHpDamage - ordinary.DirectTargetHpDamage,
            0
        );
        preview.AddLogLine("收网仅限首个原始武器阶段；落空、取消或拦截不后移。支付后本根不产生缉捕进度。");
    }

    private void ProjectRitualAttackPreview(
        BattleUnitState actor,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattlePreview preview
    )
    {
        if (
            preview?.allowed != true
            || skill == null
            || actor?.SummonState?.IsSummoned != true
            || preview.hit_preview == null
        )
        {
            return;
        }
        var rows = new List<BattleEquipmentRitualTargetPreview>();
        int commandMinimum = 0;
        int commandMaximum = 0;
        foreach (StringName id in preview.TargetUnitIdsTyped)
        {
            BattleEquipmentRitualAttackEffects rider = Runtime.CaptureRitualAttackPreview(
                actor,
                id,
                skill.SkillId
            );
            if (rider.Preparation == null && rider.OnHitStatus == null)
            {
                continue;
            }
            BattleRitualPreviewSequenceResult average = Runtime.ResolveRitualPreviewSequence(
                actor,
                id,
                skill,
                effects,
                rider,
                BattleDamagePreviewRollMode.Average
            );
            BattleRitualPreviewSequenceResult minimum = rider.Preparation == null
                ? default
                : Runtime.ResolveRitualPreviewSequence(
                    actor,
                    id,
                    skill,
                    effects,
                    rider,
                    BattleDamagePreviewRollMode.Minimum
                );
            BattleRitualPreviewSequenceResult maximum = rider.Preparation == null
                ? default
                : Runtime.ResolveRitualPreviewSequence(
                    actor,
                    id,
                    skill,
                    effects,
                    rider,
                    BattleDamagePreviewRollMode.Maximum
                );
            commandMinimum += Math.Min(minimum.TotalDamage, maximum.TotalDamage);
            commandMaximum += Math.Max(minimum.TotalDamage, maximum.TotalDamage);
            rows.Add(
                new BattleEquipmentRitualTargetPreview(
                    id,
                    average.Damage,
                    Math.Min(minimum.Damage, maximum.Damage),
                    Math.Max(minimum.Damage, maximum.Damage),
                    rider.OnHitStatus?.StatusId ?? new StringName(""),
                    rider.OnHitStatus?.DurationTu ?? 0,
                    average.StatusProbability
                )
            );
            if (rider.Preparation != null)
            {
                preview.AddLogLine(
                    $"触须准备：本次命中后额外造成 {Math.Min(minimum.Damage, maximum.Damage)}—{Math.Max(minimum.Damage, maximum.Damage)} 生命伤害；合法出手即消耗准备。"
                );
            }
            if (rider.OnHitStatus != null)
            {
                preview.AddLogLine(
                    $"触须命中追加：{rider.OnHitStatus.StatusId} {rider.OnHitStatus.DurationTu} TU，命中后生效概率 {average.StatusProbability / 100.0:0.##}%。"
                );
            }
        }
        preview.RitualAttackPreview = new BattleEquipmentRitualAttackPreview
        {
            Targets = rows.AsReadOnly(),
        };
        if (rows.Any(row => row.PreparationMaximumHpDamage > 0) && preview.DamagePreviewTyped is { } damage)
        {
            preview.SetDamagePreview(
                damage with
                {
                    MinDamage = commandMinimum,
                    MaxDamage = commandMaximum,
                }
            );
        }
    }

    private void ProjectStealthBenefits(
        BattleUnitState actor,
        SkillDefinition skill,
        IReadOnlyList<CombatEffectDefinition> effects,
        BattlePreview preview,
        BattleAmbushCommandPlan plan,
        BattleSkillExpectedOutcomePreview expectedOutcome
    )
    {
        if (skill == null)
        {
            return;
        }
        preview.StealthBenefit = Runtime.BuildStealthBenefitPreview(actor, skill.SkillId);
        BattleStealthBenefitPreview benefit = preview.StealthBenefit;
        preview.AmbushPreparationBenefit = Runtime.BuildAmbushPreparationPreview(actor, skill);
        if (preview.AmbushPreparationBenefit.IsUseful)
        {
            preview.AddLogLine(
                $"准备：当前可达伏击预计增加 {preview.AmbushPreparationBenefit.ExpectedAdditionalDamage} 点伤害。"
            );
        }
        if (benefit.DurationTu > 0)
        {
            preview.AddLogLine(
                $"{(benefit.IsInvisibility ? "隐形" : "隐匿")}生效概率 {benefit.ProbabilityBasisPoints / 100.0:0.##}%，持续 {benefit.DurationTu} TU（按当前已知观察者估计）。"
            );
        }
        if (
            plan?.Candidates.Any(c =>
                c.Ambush.CompletionInvisibilityDurationTu > 0
                || !string.IsNullOrEmpty(c.Ambush.CompletionStatusId)
            ) != true
            || plan.Candidates.All(c =>
                c.Ambush.ChecksAcceptedActionBudget && plan.IsConsumed(actor, c.GroupId)
            )
            || effects?.Any(e => e.EffectKind == BattleEffectKind.Damage) != true
        )
        {
            return;
        }
        int completionInvisibilityProbability;
        IReadOnlyList<BattleAmbushStatusPreview> ambushStatusPreviews;
        bool hasRangedOrHuntPreviewState =
            actor?.EquipmentRangedCommandState != null
            || actor?.EquipmentTemporalState?.HuntPreviewQuote != null;
        if (hasRangedOrHuntPreviewState && skill.CombatProfile != null)
        {
            BattleUnitState ambushActor = actor;
            if (
                (
                    skill.CombatProfile.RearAttack != null
                    || skill.CombatProfile.ApproachAttack != null
                )
                && preview.resolved_anchor_coord != new Vector2I(-1, -1)
            )
            {
                ambushActor = BattleRearAttackRules.ProjectSource(
                    ambushActor,
                    preview.resolved_anchor_coord
                );
            }
            bool random =
                skill.CombatProfile.TargetSelectionModeKind
                == BattleTargetSelectionMode.RandomChain;
            IReadOnlyList<StringName> targets = random
                ? preview.RandomChainCandidateUnitIdsTyped
                : preview.TargetUnitIdsTyped;
            int attempts =
                skill.CombatProfile.RandomChainAttackCount > 0
                    ? skill.CombatProfile.RandomChainAttackCount
                    : targets.Count * Math.Max(skill.CombatProfile.MaxHitsPerTarget, 1);
            BattleEquipmentDefenseCommandProjection projection =
                Runtime.ResolveDefenseExpectedPreview(
                    ambushActor,
                    skill,
                    effects,
                    targets,
                    Math.Max(preview.hit_preview?.StageCount ?? 1, 1),
                    preview.hit_preview != null,
                    ambushPlan: plan,
                    hitProbabilities: preview.hit_preview,
                    resolveRandomChain: random,
                    randomChainAttempts: attempts
                );
            completionInvisibilityProbability =
                projection?.CompletionInvisibilityProbabilityBasisPoints ?? 0;
            ambushStatusPreviews =
                projection?.AmbushStatusPreviews
                ?? Array.Empty<BattleAmbushStatusPreview>();
        }
        else
        {
            completionInvisibilityProbability =
                expectedOutcome?.AmbushOutcome?.CompletionInvisibilityProbabilityBasisPoints ?? 0;
            ambushStatusPreviews =
                expectedOutcome?.AmbushOutcome?.StatusPreviews
                ?? Array.Empty<BattleAmbushStatusPreview>();
        }
        int duration = plan.Candidates.Max(c => c.Ambush.CompletionInvisibilityDurationTu);
        preview.AmbushCompletionBenefit = new BattleStealthBenefitPreview(
            completionInvisibilityProbability,
            duration,
            true
        );
        preview.AmbushStatusPreviews = ambushStatusPreviews;
        if (duration > 0)
        {
            preview.AddLogLine(
                $"再隐形：预计 {completionInvisibilityProbability / 100.0:0.##}%（按平均伤害估算），持续 {duration} TU。"
            );
        }
    }
}
