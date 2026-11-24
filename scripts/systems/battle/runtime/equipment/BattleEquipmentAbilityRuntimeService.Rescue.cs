using System;
using System.Collections.Generic;
using Godot;

internal sealed partial class BattleEquipmentAbilityRuntimeService
{
    void IBattleFatalInterceptArbiter.AfterFatalProtection(BattleFatalInterceptContext context) =>
        ResolvePostProtectionRelocations(context);

    internal bool ResolvePostProtectionRelocations(BattleFatalInterceptContext context, Vector2I? frozenOrigin = null)
    {
        var unit = context?.TargetUnit;
        if (unit?.IsAlive() != true || context.BattleState == null) return false;
        Vector2I origin = frozenOrigin ?? context.OriginalAnchor ?? unit.GetAnchorCoord();
        if (unit.GetAnchorCoord() != origin) return false;
        foreach (var active in CollectActiveBindings(unit))
        {
            foreach (var relocation in active.Binding.GetProfiles<EquipmentRescueRelocationDefinition>())
            {
                if (relocation.DamageTag != "" && relocation.DamageTag != context.DamageTag) continue;
                if (!EquipmentAbilityUsageRuntime.IsPeriodUseAvailable(unit, active.Source.SourceEquipmentInstanceId,
                    relocation.UsageKey, relocation.UsagePeriodKind, relocation.MaxUsesPerPeriod, context.WorldStep)) continue;
                if (!TryRelocateAfterRescue(context, origin, relocation.Radius)) continue;
                EquipmentAbilityUsageRuntime.TryCommitPeriodUse(unit, active.Source.SourceEquipmentInstanceId,
                    relocation.UsageKey, relocation.UsagePeriodKind, relocation.MaxUsesPerPeriod, context.WorldStep);
                return true;
            }
        }
        return false;
    }

    private bool TryRelocateAfterRescue(BattleFatalInterceptContext context, Vector2I origin, int radius)
    {
        var grid = _runtime?.GetGridService() ?? new BattleGridService();
        if (!BattleSafeRescueRelocationRules.TryFind(context.BattleState, grid, context.TargetUnit,
                origin, radius, out Vector2I landing)) return false;
        var oldCoords = new List<Vector2I>(context.TargetUnit.GetOccupiedCoordsTyped());
        using var capture = context.Batch != null
            ? new BattleTeleportPresentationCapture(context.BattleState, context.TargetUnit, context.Batch) : null;
        capture?.CaptureBoundary();
        if (!grid.MoveUnitForce(context.BattleState, context.TargetUnit, landing)) return false;
        capture?.CaptureLanding();
        foreach (var coord in oldCoords) context.Batch?.AddChangedCoord(coord);
        foreach (var coord in context.TargetUnit.GetOccupiedCoordsTyped()) context.Batch?.AddChangedCoord(coord);
        context.Batch?.AddChangedUnitId(context.TargetUnit.unit_id);
        context.Batch?.AddLogLine($"{context.TargetUnit.display_name} 脱险传送至 ({landing.X}, {landing.Y})。");
        return true;
    }

    private void ResolveRescueExtensions(ActiveFatalInterceptCandidate candidate, BattleFatalInterceptContext context)
    {
        Vector2I origin = context.OriginalAnchor ?? context.TargetUnit.GetAnchorCoord();
        var intercept = candidate.Intercept;
        if (intercept.UpgradeTraitId != "" && context.TargetUnit.HasEffectiveTrait(intercept.UpgradeTraitId))
            TryRelocateAfterRescue(context, origin, intercept.UpgradedSafeTeleportRadius);
        ResolvePostProtectionRelocations(context, origin);
        ResolveOriginBurst(candidate, context, origin, preview: false);
    }

    private BattleEquipmentAbilityActionPreviewResult ResolveOriginBurst(ActiveFatalInterceptCandidate candidate,
        BattleFatalInterceptContext context, Vector2I origin, bool preview,
        int probability = 10000, bool applyToDetachedState = false)
    {
        var skill = _runtime?.GetSkillDefinitionTyped(candidate.Intercept.OriginBurstSkillId);
        if (skill?.CombatProfile == null || context.BattleState == null || _damageResolver == null) return null;
        var grid = _runtime.GetGridService();
        var collection = _runtime.GetTargetCollectionService().CollectCombatProfileTargetCoords(
            context.BattleState, grid, origin, skill.CombatProfile, new[] { origin }, context.TargetUnit,
            targetUnits: null, skillLevel: 1);
        if (collection?.Handled != true) return null;
        var coords = new HashSet<Vector2I>(collection.TargetCoords);
        var previews = new List<BattleDamagePreviewResult>();
        bool supported = context.DetachedPreviewDepth < 1;
        foreach (var target in context.BattleState.GetUnitsTyped())
        {
            if (target?.IsAlive() != true || !BattleTargetTeamRules.IsUnitValidForFilter(context.TargetUnit,
                target, skill.CombatProfile.TargetTeamFilter)) continue;
            bool intersects = false;
            foreach (var coord in target.GetOccupiedCoordsTyped()) if (coords.Contains(coord)) { intersects = true; break; }
            if (!intersects) continue;
            var effects = new List<CombatEffectDefinition>();
            foreach (var effect in skill.CombatProfile.EffectDefinitions)
                if (effect != null && BattleTargetTeamRules.IsUnitValidForFilter(context.TargetUnit, target,
                    BattleTargetTeamRules.ResolveEffectTargetFilter(skill, effect))) effects.Add(effect);
            var damageContext = DamageResolutionContext.Create(criticalHit: false, attackSuccess: false,
                    secondaryHitSuccess: false, skillId: skill.SkillId, sourceSkillLevel: 1,
                    saveRollOverrides: context.SaveContext.SaveRollOverrides)
                .WithBattleState(context.BattleState).WithDamageOriginKind(BattleDamageOriginKind.EquipmentTriggeredSkill)
                .WithDamageApplicationHookContext(context.Batch, BattleEffectOrigin.EquipmentAbility());
            if (preview)
            {
                if (context.DetachedPreviewDepth >= 1) continue;
                var working = applyToDetachedState
                    ? BattleDamagePreviewWorkingSet.FromDetachedState(context.TargetUnit, target, context.BattleState)
                    : BattleDamagePreviewWorkingSet.CreateDetached(context.TargetUnit, target, context.BattleState);
                foreach (var effect in effects)
                {
                    var result = _damageResolver.PreviewDamageEffectOnWorkingSetTyped(working, effect,
                        damageContext.WithBattleState(working.BattleState).WithDetachedPreviewDepth(context.DetachedPreviewDepth + 1),
                        BattleDamagePreviewRollMode.Average, BattleDamagePreviewSaveMode.Expected);
                    if (result != null) previews.Add(result);
                    // A nested, conditional fatal chain requires another joint frontier.
                    // Keep its estimate explicit instead of claiming a deterministic continuation.
                    if (working.HasContinuationState) supported = false;
                }
            }
            else
            {
                _damageResolver.ResolveEffects(context.TargetUnit, target, effects, damageContext);
                context.Batch?.AddChangedUnitId(target.unit_id);
                if (!target.IsAlive()) _runtime.HandleUnitDefeatedByRuntimeEffect(target, context.TargetUnit, context.Batch,
                    $"{target.display_name} 被复生爆发击倒。", new BattleDefeatHandlingOptions(
                        collectLoot: false, recordEnemyDefeatedAchievement: false, killProvenance: BattleKillProvenance.None));
            }
        }
        return new BattleEquipmentAbilityActionPreviewResult
        {
            BindingId = candidate.Binding.BindingId, ActionId = "origin_burst", ActionKind = EquipmentAbilityKindWire.ToWireId(EquipmentAbilityActionKind.TriggerSkill),
            TriggerSkillId = skill.SkillId, TriggerProbabilityBasisPoints = probability,
            Guaranteed = probability >= 10000, Conditional = probability > 0 && probability < 10000,
            Applied = previews.Count > 0, Supported = supported,
            UnsupportedReason = supported ? "" : "origin_burst_nested_fatal_preview_frontier_limit",
            DamagePreviews = previews.AsReadOnly(),
        };
    }
}
