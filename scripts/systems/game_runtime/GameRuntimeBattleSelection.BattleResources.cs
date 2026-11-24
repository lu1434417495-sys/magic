using Godot;

public sealed partial class GameRuntimeBattleSelection
{
    // This is the quote actually shown by the hover/HUD path. Availability and
    // target-enumeration probes must never replace it with an unseen newer price.
    private sealed record DisplayedBattleResourceQuote(StringName UnitId, StringName EntryId,
        StringName VariantId, StringName TargetUnitId, Vector2I TargetCoord,
        BattleEquipmentResourceActionStamp Stamp);
    private DisplayedBattleResourceQuote _displayedBattleResourceQuote;

    private void RememberDisplayedBattleResourceQuote(BattleCommand command, BattlePreview preview)
    {
        _displayedBattleResourceQuote = command?.GetBattleResourceStamp() is { } stamp && preview?.allowed == true
            ? new(command.unit_id, command.skill_entry_id, command.skill_variant_id,
                command.target_unit_id, command.target_coord, stamp) : null;
    }

    private void ApplyDisplayedBattleResourceQuote(BattleCommand command)
    {
        DisplayedBattleResourceQuote quote = _displayedBattleResourceQuote;
        ClearDisplayedBattleResourceQuote();
        if (command == null || quote == null || command.CommandKind != BattleCommandKind.Skill
            || command.unit_id != quote.UnitId || command.skill_entry_id != quote.EntryId
            || command.skill_variant_id != quote.VariantId || command.target_unit_id != quote.TargetUnitId
            || command.target_coord != quote.TargetCoord) return;
        // A freshly rebuilt click command may already have undergone a legality
        // probe. Retain the displayed quote so the final transaction can reject a
        // cost/tier change between that preview and this click.
        command.SetBattleResourceStamp(quote.Stamp);
    }

    internal void ClearDisplayedBattleResourceQuote() => _displayedBattleResourceQuote = null;
}
