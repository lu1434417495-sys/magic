using System.Collections.Generic;
using Godot;

internal sealed partial class BattleSkillPreviewBridgeService
{
    BattleBarrierPreviewSession IBattleSkillBarrierPreviewQuery.BeginSkillBarrierPreviewSession() =>
        _runtime?._layered_barrier_service?.BeginSkillBarrierPreviewSession();
    BattleBarrierInteractionResult IBattleSkillBarrierPreviewQuery.PreviewSkillBarrierInteractionResult(
        BattleUnitReadView sourceUnit, BattleUnitReadView targetUnit, SkillDefinition skillDefinition,
        IEnumerable<CombatEffectDefinition> effectDefinitions, BattleBarrierPreviewSession previewSession,
        CombatCastVariantDefinition castVariantDefinition) =>
        _runtime?._layered_barrier_service?.PreviewSkillBarrierInteractionResult(sourceUnit, targetUnit,
            skillDefinition, effectDefinitions, previewSession, castVariantDefinition) ?? default;
    BattleBarrierInteractionResult IBattleSkillBarrierPreviewQuery.PreviewSkillBarrierInteractionBetweenCoordsResult(
        BattleUnitReadView sourceUnit, Vector2I effectOriginCoord, BattleUnitReadView targetUnit,
        Vector2I effectTargetCoord, SkillDefinition skillDefinition, IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleBarrierPreviewSession previewSession, CombatCastVariantDefinition castVariantDefinition) =>
        _runtime?._layered_barrier_service?.PreviewSkillBarrierInteractionBetweenCoordsResult(sourceUnit, effectOriginCoord,
            targetUnit, effectTargetCoord, skillDefinition, effectDefinitions, previewSession, castVariantDefinition) ?? default;
    BattleGroundEffectBarrierClipResult IBattleSkillBarrierPreviewQuery.PreviewGroundEffectBarrierClipResult(
        BattleUnitReadView sourceUnit, SkillDefinition skillDefinition, IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions, IReadOnlyList<Vector2I> effectCoords,
        CombatCastVariantDefinition castVariantDefinition) =>
        _runtime?._layered_barrier_service?.PreviewGroundEffectBarrierClipResult(sourceUnit, skillDefinition,
            unitEffectDefinitions, terrainEffectDefinitions, effectCoords, castVariantDefinition) ?? default;

    BattleSkillResolutionPolicy IBattleSkillResolutionPreviewQuery.BuildSkillResolutionPolicy(
        SkillDefinition skillDefinition, BattleUnitReadView activeUnit, StringName skillVariantId,
        IEnumerable<StringName> targetUnitIdsOption, BattleUnitReadView targetUnit) =>
        _runtime?._skill_resolution_rules?.BuildSkillResolutionPolicy(skillDefinition, activeUnit,
            skillVariantId, targetUnitIdsOption, targetUnit);
    CombatCastVariantDefinition IBattleSkillResolutionPreviewQuery.ResolveUnitCastVariantDefinition(
        SkillDefinition skillDefinition, BattleUnitReadView activeUnit, StringName skillVariantId) =>
        _runtime?._skill_resolution_rules?.ResolveUnitCastVariantDefinition(skillDefinition, activeUnit, skillVariantId);
    CombatCastVariantDefinition IBattleSkillResolutionPreviewQuery.ResolveGroundCastVariantDefinition(
        SkillDefinition skillDefinition, BattleUnitReadView activeUnit, StringName skillVariantId) =>
        _runtime?._skill_resolution_rules?.ResolveGroundCastVariantDefinition(skillDefinition, activeUnit, skillVariantId);
    bool IBattleSkillResolutionPreviewQuery.ShouldResolveUnitSkillAsFateAttack(BattleUnitReadView activeUnit,
        BattleUnitReadView targetUnit, SkillDefinition skillDefinition, IEnumerable<CombatEffectDefinition> effectDefinitions) =>
        _runtime?._skill_resolution_rules?.ShouldResolveUnitSkillAsFateAttack(activeUnit, targetUnit, skillDefinition, effectDefinitions) == true;
    bool IBattleSkillResolutionPreviewQuery.IsForceHitNoCritSkill(SkillDefinition skillDefinition, BattleUnitReadView activeUnit) =>
        _runtime?._skill_resolution_rules?.IsForceHitNoCritSkill(skillDefinition, activeUnit) == true;
    List<CombatEffectDefinition> IBattleSkillResolutionPreviewQuery.CollectUnitSkillEffectDefinitions(
        SkillDefinition skillDefinition, CombatCastVariantDefinition castVariant, BattleUnitReadView activeUnit) =>
        _runtime?._skill_resolution_rules?.CollectUnitSkillEffectDefinitions(skillDefinition, castVariant, activeUnit) ?? new();
    List<CombatEffectDefinition> IBattleSkillResolutionPreviewQuery.CollectGroundUnitEffectDefinitions(
        SkillDefinition skillDefinition, CombatCastVariantDefinition castVariant, BattleUnitReadView activeUnit) =>
        _runtime?._skill_resolution_rules?.CollectGroundUnitEffectDefinitions(skillDefinition, castVariant, activeUnit) ?? new();
    StringName IBattleSkillResolutionPreviewQuery.ResolveEffectTargetFilter(SkillDefinition skillDefinition,
        CombatEffectDefinition effectDefinition) =>
        _runtime?._skill_resolution_rules?.ResolveEffectTargetFilter(skillDefinition, effectDefinition) ?? "";
}
