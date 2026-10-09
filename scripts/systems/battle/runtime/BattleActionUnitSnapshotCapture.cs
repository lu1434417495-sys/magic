using System;
using System.Collections.Generic;
using Godot;

internal static class BattleActionUnitSnapshotCapture
{
    internal static BattleActionUnitSnapshot Snapshot(BattleState state, BattleUnitState unit)
    {
        if (unit == null) return null;
        BattleUnitShieldSnapshot shield = unit.GetShieldStateTyped();
        return new BattleActionUnitSnapshot(unit.unit_id, unit.display_name,
            unit.faction_id, unit.battle_sprite_asset_id, unit.GetAnchorCoord(),
            unit.GetFootprintSize(), unit.Facing,
            state?.GetCell(unit.GetAnchorCoord())?.current_height ?? 0,
            unit.GetCurrentHp(), BattleSkillTargetPlanRules.GetUnitMaxHp(unit),
            shield.CurrentHp, shield.MaxHp, unit.IsAlive(),
            FootprintHeights(state, unit.GetAnchorCoord(), unit.GetFootprintSize()),
            BattleFacingRules.IsFacingLocked(unit), StatusVisuals(unit));
    }

    internal static IReadOnlyList<BattleStatusVisualSnapshot> StatusVisuals(BattleUnitState unit)
    {
        var statuses = new List<BattleStatusVisualSnapshot>();
        if (unit?.IsAlive() == true)
            foreach (StringName id in unit.GetSortedStatusEffectIdsTyped())
                if (unit.GetStatusEffect(id) is { duration: not 0, stacks: > 0 } status)
                    statuses.Add(new(id, status.stacks));
        return statuses.AsReadOnly();
    }

    internal static IReadOnlyList<int> FootprintHeights(BattleState state,
        Vector2I anchor, Vector2I footprint)
    {
        int width = Math.Max(footprint.X, 1);
        int height = Math.Max(footprint.Y, 1);
        var heights = new int[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                heights[y * width + x] = state?.GetCell(anchor + new Vector2I(x, y))?.current_height ?? 0;
        return Array.AsReadOnly(heights);
    }
}
