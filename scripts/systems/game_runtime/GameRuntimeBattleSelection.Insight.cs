using System;
using System.Linq;
using Godot;

public sealed partial class GameRuntimeBattleSelection
{
    internal BattleEquipmentInsightSelection GetEquipmentInsightSelection()
    {
        var wearer = GetManualActiveUnit();
        var skill = GetSelectedBattleSkillDefinition(wearer);
        if (wearer == null || skill == null) return BattleEquipmentInsightSelection.Empty;
        var effects = GetSelectedBattleSkillVariant(wearer)?.EffectDefinitions ?? skill.CombatProfile?.EffectDefinitions;
        var options = Port?.QueryEquipmentInsightTargets(wearer, skill, effects) ?? Array.Empty<BattleEquipmentInsightTargetOption>();
        if (options.Count > 0)
        {
            var command = BuildSelectedSkillPreviewCommand(wearer, Port?.GetBattleSelectedCoord() ?? new Godot.Vector2I(-1, -1));
            var preview = command == null ? null : PreviewBattleCommand(command);
            options = preview?.allowed == true
                ? options.Where(o => preview.ContainsTargetUnitId(o.UnitId)).ToArray()
                : Array.Empty<BattleEquipmentInsightTargetOption>();
        }
        StringName selected = Port?.GetSelectedEquipmentInsightTargetId() ?? new StringName("");
        if (!options.Any(o => o.UnitId == selected)) { selected = ""; Port?.SetSelectedEquipmentInsightTargetId(""); }
        return new(selected, options);
    }

    internal void SetEquipmentInsightTarget(StringName targetId)
    {
        var options = GetEquipmentInsightSelection();
        if (targetId != "" && !options.Targets.Any(o => o.UnitId == targetId)) return;
        Port?.SetSelectedEquipmentInsightTargetId(targetId);
        RefreshBattleSelectionState();
    }
    BattleEquipmentInsightSelection IBattleSelectionSessionSurface.GetEquipmentInsightSelection() => GetEquipmentInsightSelection();
    void IBattleSelectionSessionSurface.SetEquipmentInsightTarget(StringName targetId) => SetEquipmentInsightTarget(targetId);
}
