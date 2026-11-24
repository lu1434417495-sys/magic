using System.Collections.Generic;
using Godot;

// Query-only capabilities: a preview cannot obtain a bound executor, rebind it,
// dispose it, or commit through the returned object.
internal interface IBattleSkillBarrierPreviewQuery
{
    BattleBarrierPreviewSession BeginSkillBarrierPreviewSession();
    BattleBarrierInteractionResult PreviewSkillBarrierInteractionResult(BattleUnitReadView sourceUnit,
        BattleUnitReadView targetUnit, SkillDefinition skillDefinition, IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleBarrierPreviewSession previewSession = null, CombatCastVariantDefinition castVariantDefinition = null);
    BattleBarrierInteractionResult PreviewSkillBarrierInteractionBetweenCoordsResult(BattleUnitReadView sourceUnit,
        Vector2I effectOriginCoord, BattleUnitReadView targetUnit, Vector2I effectTargetCoord,
        SkillDefinition skillDefinition, IEnumerable<CombatEffectDefinition> effectDefinitions,
        BattleBarrierPreviewSession previewSession = null, CombatCastVariantDefinition castVariantDefinition = null);
    BattleGroundEffectBarrierClipResult PreviewGroundEffectBarrierClipResult(BattleUnitReadView sourceUnit,
        SkillDefinition skillDefinition, IReadOnlyList<CombatEffectDefinition> unitEffectDefinitions,
        IReadOnlyList<CombatEffectDefinition> terrainEffectDefinitions, IReadOnlyList<Vector2I> effectCoords,
        CombatCastVariantDefinition castVariantDefinition = null);
}

internal interface IBattleSkillResolutionPreviewQuery
{
    BattleSkillResolutionPolicy BuildSkillResolutionPolicy(SkillDefinition skillDefinition, BattleUnitReadView activeUnit,
        StringName skillVariantId = default, IEnumerable<StringName> targetUnitIdsOption = null, BattleUnitReadView targetUnit = default);
    CombatCastVariantDefinition ResolveUnitCastVariantDefinition(SkillDefinition skillDefinition, BattleUnitReadView activeUnit,
        StringName skillVariantId = default);
    CombatCastVariantDefinition ResolveGroundCastVariantDefinition(SkillDefinition skillDefinition, BattleUnitReadView activeUnit,
        StringName skillVariantId = default);
    bool ShouldResolveUnitSkillAsFateAttack(BattleUnitReadView activeUnit, BattleUnitReadView targetUnit,
        SkillDefinition skillDefinition, IEnumerable<CombatEffectDefinition> effectDefinitions);
    bool IsForceHitNoCritSkill(SkillDefinition skillDefinition, BattleUnitReadView activeUnit);
    List<CombatEffectDefinition> CollectUnitSkillEffectDefinitions(SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant, BattleUnitReadView activeUnit);
    List<CombatEffectDefinition> CollectGroundUnitEffectDefinitions(SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant, BattleUnitReadView activeUnit);
    StringName ResolveEffectTargetFilter(SkillDefinition skillDefinition, CombatEffectDefinition effectDefinition);
}
