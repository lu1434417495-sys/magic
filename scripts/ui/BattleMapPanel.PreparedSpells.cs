using Godot;

public partial class BattleMapPanel
{
    private CheckButton _prepared_spell_option_toggle;
    private bool _show_prepared_spell_option;

    private void InitializePreparedSpellOption()
    {
        _prepared_spell_option_toggle = GetNode<CheckButton>("%PreparedSpellOptionToggle");
        _prepared_spell_option_toggle.Toggled += enabled =>
            EmitSignal(SignalName.battle_prepared_spell_option_toggled, enabled);
    }

    private void ApplyPreparedSpellOption(BattlePreparedSpellOptionSnapshot option)
    {
        if (_prepared_spell_option_toggle == null) return;
        option ??= BattlePreparedSpellOptionSnapshot.None;
        _prepared_spell_option_toggle.SetPressedNoSignal(option.Selected && option.Available);
        _prepared_spell_option_toggle.Text = option.IsValid ? option.Label : "预习减耗";
        _prepared_spell_option_toggle.TooltipText = option.TooltipText;
        // An exhausted allowance stays visible to explain why this battle's option is disabled.
        _show_prepared_spell_option = option.IsValid;
        _prepared_spell_option_toggle.Visible = _show_prepared_spell_option;
        _prepared_spell_option_toggle.Disabled = !option.Available;
    }
}
