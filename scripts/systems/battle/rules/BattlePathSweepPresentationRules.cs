using System.Collections.Generic;
using System.Linq;

internal static class BattlePathSweepPresentationRules
{
    internal static BattlePathSweepPresentationStyle Resolve(BattleUnitState source,
        IReadOnlyList<CombatEffectDefinition> effects, CombatEffectDefinition sweep)
        => source != null && BattleRangeService.UnitHasMeleeWeapon(source)
            && effects?.Any(e => e.EffectKind == BattleEffectKind.Charge) == true
            && sweep?.EffectKind == BattleEffectKind.PathStepAoe && sweep.ResolveAsWeaponAttack
            ? BattlePathSweepPresentationStyle.MeleeWhirl : BattlePathSweepPresentationStyle.None;
}
