public partial class BattleMapPanel
{
    private void ApplyPreparedSpellOption(BattlePreparedSpellOptionSnapshot option) =>
        _castModifierStripPresenter?.ApplyPreparedSpellOption(option);
}
