using Godot;
using System.Linq;

public sealed partial class GameRuntimeBattleSelection
{
    internal static bool HasDeadOnlyRevivalEffect(BattleUnitState source, SkillDefinition skill,
        CombatCastVariantDefinition variant)
    {
        if (source == null || skill?.CombatProfile == null) return false;
        using var rules = new BattleSkillResolutionRules();
        return rules.CollectUnitSkillEffectDefinitions(skill, variant, source)
            .Any(effect => effect?.HealFatalDeadOnly == true);
    }

    internal BattleAvailableSkillEntry GetAffordanceSkillEntry(BattleUnitState source, StringName skillId)
    {
        BattleSkillAvailabilityView view = BuildSkillAvailabilityView(source, BattleSkillAvailabilityConsumer.PreviewExecution);
        if (GetSelectedSkillId() == skillId && GetSelectedSkillEntryId() != "")
            return view.SkillEntries.FirstOrDefault(entry => entry.EntryRef.SkillEntryId == GetSelectedSkillEntryId());
        return view.SkillEntries.FirstOrDefault(entry => entry.EntryRef.SkillId == skillId && entry.IsSelectable);
    }

    internal BattleUnitState FindSelectedRevivalTargetAtCoord(Vector2I coord)
    {
        BattleState state = GetBattleState();
        BattleUnitState source = GetManualActiveUnit();
        SkillDefinition skill = GetSelectedBattleSkillDefinition(source);
        CombatCastVariantDefinition variant = GetSelectedBattleSkillVariant(source);
        if (state == null || !HasDeadOnlyRevivalEffect(source, skill, variant)) return null;
        foreach (StringName id in state.GetUnitIdsTyped(sorted: true))
        {
            BattleUnitState target = state.GetUnit(id);
            if (target?.IsAlive() != false || !target.OccupiesCoord(coord)
                || !BattleObservationRules.IsKnownToPlayer(state, target)) continue;
            // The same full preview gates range, allegiance, corpse placement, AP and the selected entry.
            if (_targetHandler.CanSkillTargetUnit(source, target, skill, variant)) return target;
        }
        return null;
    }
}
