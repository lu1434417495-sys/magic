using System;
using System.Linq;
using Godot;

public partial class BattleMapPanel
{
    [Signal]
    public delegate void battle_hunt_capture_mode_selectedEventHandler(int mode);

    private VBoxContainer _huntCaptureRow;
    private Label _huntCaptureSummary;
    private OptionButton _huntCaptureSelector;
    private bool _applyingHuntCapture;

    private void InitializeHuntCaptureSelection()
    {
        _huntCaptureRow = GetNode<VBoxContainer>("%HuntCaptureRow");
        _huntCaptureSummary = GetNode<Label>("%HuntCaptureSummary");
        _huntCaptureSelector = GetNode<OptionButton>("%HuntCaptureSelector");
        _huntCaptureSelector.ItemSelected += index =>
        {
            if (!_applyingHuntCapture)
                EmitSignal(SignalName.battle_hunt_capture_mode_selected, _huntCaptureSelector.GetItemId((int)index));
        };
    }

    private void RefreshHuntCaptureSelection() => ApplyHuntCaptureSelection(
        _runtime_proxy?.GetHuntCaptureSelection() ?? BattleHuntCaptureSelectionSnapshot.Empty);

    internal void ApplyHuntCaptureSelection(BattleHuntCaptureSelectionSnapshot selection)
    {
        if (_huntCaptureRow == null) return;
        selection ??= BattleHuntCaptureSelectionSnapshot.Empty;
        _huntCaptureRow.Visible = selection.Visible;
        _huntCaptureSummary.Text = selection.Summary;
        _huntCaptureSummary.TooltipText = selection.Summary;
        _applyingHuntCapture = true;
        _huntCaptureSelector.Clear();
        _huntCaptureSelector.AddItem("不发动收网 · 保留缉捕与压制", (int)EquipmentHuntCaptureMode.None);
        foreach (var quote in selection.Options)
            _huntCaptureSelector.AddItem(BattleHuntCaptureSelectionSnapshot.Describe(quote), (int)quote.Mode);
        int selected = _huntCaptureSelector.GetItemIndex((int)selection.SelectedMode);
        if (selected < 0 && selection.SelectedMode != EquipmentHuntCaptureMode.None)
        {
            _huntCaptureSelector.AddItem("已选收网报价过期 · 请重选", (int)selection.SelectedMode);
            selected = _huntCaptureSelector.ItemCount - 1;
        }
        _huntCaptureSelector.Select(Math.Max(selected, 0));
        _huntCaptureSelector.TooltipText = "随普通攻击或单目标武器技能声明，无额外 AP。只作用首阶段，落空不后移；收网根不生产进度。\n"
            + "完整收网耗 3 点；简式耗 2 点且目标 HP≤50%。每战共享两次，每目标一次。支付后失去缉捕压制条件 AC。\n"
            + string.Join("\n", selection.Options.Select(BattleHuntCaptureSelectionSnapshot.Describe));
        _applyingHuntCapture = false;
        _update_hud_layout();
    }
}
