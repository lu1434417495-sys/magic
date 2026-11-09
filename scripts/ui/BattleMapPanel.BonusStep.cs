using System.Collections.Generic;
using Godot;

public partial class BattleMapPanel
{
    private MenuButton _bonusStepButton;
    private Button _skipBonusStepButton;
    private readonly Dictionary<long, BattleCommand> _bonusStepMenuCommands = new();
    private BattleHudBonusStepSnapshot _bonusStepDock = BattleHudBonusStepSnapshot.Empty;

    private void CreateBonusStepControls(HBoxContainer parent)
    {
        _bonusStepButton = new MenuButton { Name = "BonusStepButton", Text = "撤步 · 0 AP", Visible = false };
        _skipBonusStepButton = _create_dock_button("SkipBonusStepButton", "跳过撤步");
        _skipBonusStepButton.Visible = false;
        _bonusStepButton.AboutToPopup += RebuildBonusStepMenu;
        _bonusStepButton.GetPopup().IdPressed += id =>
        {
            if (_bonusStepMenuCommands.TryGetValue(id, out var command)) SubmitBonusStep(command);
        };
        _skipBonusStepButton.Pressed += () =>
        {
            SubmitBonusStep(new BattleCommand
            { CommandKind = BattleCommandKind.SkipBonusStep, unit_id = _bonusStepDock.ActorId });
        };
        parent.AddChild(_bonusStepButton);
        parent.AddChild(_skipBonusStepButton);
    }

    private void RebuildBonusStepMenu()
    {
        var menu = _bonusStepButton.GetPopup();
        menu.Clear(); _bonusStepMenuCommands.Clear();
        int id = 0;
        foreach (var choice in _bonusStepDock.Choices)
        {
            menu.AddItem(choice.Label, id);
            menu.SetItemDisabled(id, !choice.Allowed);
            _bonusStepMenuCommands[id++] = new BattleCommand { CommandKind = BattleCommandKind.BonusStep,
                unit_id = _bonusStepDock.ActorId, target_coord = choice.Destination };
        }
    }

    private void RefreshBonusStepControls()
    {
        if (_bonusStepButton == null) return;
        bool visible = _bonusStepDock.Visible;
        bool enabled = visible && !IsPresentationBusy && !IsLoadingBattle() && _bonusStepDock.Enabled;
        _bonusStepButton.Visible = visible;
        _bonusStepButton.Text = _bonusStepDock.CooldownRemainingTu > 0 && !_bonusStepDock.HasOpportunity
            ? $"撤步 · {_bonusStepDock.CooldownRemainingTu} TU" : "撤步 · 0 AP";
        _bonusStepButton.TooltipText = _bonusStepDock.DisabledReason;
        _skipBonusStepButton.Visible = visible && (_bonusStepDock.HasOpportunity || _bonusStepDock.Choosing);
        _bonusStepButton.Disabled = !enabled || _bonusStepDock.Choices.Count == 0;
        _skipBonusStepButton.Disabled = !enabled;
        if (_searchButton != null) _searchButton.Visible = !_bonusStepDock.Choosing;
        if (_bonusStepDock.Choosing)
        {
            if (resolve_button != null) { resolve_button.Text = "跳过撤步 ⏎"; resolve_button.Disabled = !enabled; }
            if (skill_panel != null) skill_panel.Visible = false;
            if (hint_label != null)
            {
                hint_label.Text = "撤步：点击远离目标的落点；Enter / Esc 跳过。";
                hint_label.Visible = true;
            }
        }
    }

    private void SubmitBonusStep(BattleCommand command)
    {
        if (IsPresentationBusy || _runtime_proxy == null) return;
        _runtime_proxy.IssueBattleCommand(command);
        RefreshBonusStepControls();
    }
}
