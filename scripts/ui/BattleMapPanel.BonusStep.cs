public partial class BattleMapPanel
{
    private BattleHudBonusStepSnapshot _bonusStepDock
    {
        get => _tacticalGearActionPresenter?.BonusStepDock ?? BattleHudBonusStepSnapshot.Empty;
        set
        {
            if (_tacticalGearActionPresenter != null)
                _tacticalGearActionPresenter.BonusStepDock = value;
        }
    }

    private void RefreshBonusStepControls() =>
        _tacticalGearActionPresenter?.RefreshBonusStepControls();
}
