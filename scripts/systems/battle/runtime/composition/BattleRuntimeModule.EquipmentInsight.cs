public sealed partial class BattleRuntimeModule
{
    internal BattleEquipmentSpellCast CaptureEquipmentInsightCommandCast(BattleUnitState wearer, BattleCommand command) =>
        _skill_orchestrator.CaptureEquipmentInsightCommandCast(wearer, command);
}
