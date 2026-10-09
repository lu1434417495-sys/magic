using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

[GlobalClass]
public partial class CharacterCreationWindow : Control
{
    [Signal]
    public delegate void character_confirmedEventHandler(GDictionary payload);

    [Signal]
    public delegate void cancelledEventHandler();

    private static readonly StringName[] AttributeOrder =
    {
        "strength",
        "agility",
        "constitution",
        "perception",
        "intelligence",
        "willpower",
    };

    private static readonly Dictionary<StringName, string> AttributeDisplayNames = new()
    {
        ["strength"] = "力量",
        ["agility"] = "敏捷",
        ["constitution"] = "体质",
        ["perception"] = "感知",
        ["intelligence"] = "智力",
        ["willpower"] = "意志",
    };

    private const int DiceCount = 5;
    private const int DiceSides = 3;
    private const int DiceOffset = -1;
    private const int DiceValueFloor = 4;
    private const int DiceMinTotal = DiceValueFloor;
    private const int DiceMaxTotal = DiceCount * DiceSides + DiceOffset;
    private const string DefaultName = "主角";
    private static readonly StringName DefaultCreationRaceId = "human";
    private static readonly StringName DefaultCreationAgeStageId = "adult";

    private const ulong LabelRefreshIntervalMs = 60;
    private const int TumbleSteps = 6;
    private const double TumbleIntervalSec = 0.05;
    private const double RowFlashDurationSec = 0.6;
    private const double ScanLightPeriodSec = 0.7;

    public ColorRect shade;
    public Control name_phase;
    public Control attribute_phase;
    public LineEdit name_input;
    public Button name_confirm_button;
    public Button name_cancel_button;
    public VBoxContainer content_root;
    public Label reroll_count_label;
    public Label luck_tier_label;
    public Label name_preview_label;
    public Button reroll_button;
    public Button stop_button;
    public Button confirm_button;
    public Button attribute_cancel_button;
    public Control scan_container;
    public ColorRect scan_light;

    public bool _rerolling;
    public bool _stop_requested;
    public int _reroll_count;
    public readonly Dictionary<StringName, int> _rolled_attributes = new();
    public string _player_name = "";
    public StringName _selected_race_id = "";
    public StringName _selected_subrace_id = "";
    public StringName _selected_origin_id = "";
    public StringName _selected_age_stage_id = "";
    public int _selected_age_years;
    public StringName _selected_versatility_pick = UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength);
    private readonly List<PanelContainer> _raceCards = new();
    private readonly List<StringName> _raceCardIds = new();
    private readonly List<PanelContainer> _ageStageCards = new();
    private readonly List<StringName> _ageStageCardIds = new();
    private StyleBoxFlat _identityCardStyleNormal;
    private StyleBoxFlat _identityCardStyleSelected;

    public VBoxContainer race_phase;
    public VBoxContainer age_phase;
    public VBoxContainer identity_options_phase;
    public HFlowContainer race_card_flow;
    public OptionButton subrace_variant_button;
    public OptionButton origin_variant_button;
    public HFlowContainer age_stage_card_flow;
    public OptionButton versatility_variant_button;
    public Label race_preview_label;
    public Label age_preview_label;
    public Label identity_options_label;
    public Label final_attribute_preview_label;
    public Button race_cancel_button;
    public Button race_next_button;
    public Button age_cancel_button;
    public Button age_next_button;
    public Button options_cancel_button;
    public Button final_confirm_button;

    private readonly RuntimeRandom _rng = new(TrueRandomSeedService.GenerateSeed());
    private readonly Dictionary<StringName, Label> _attributeValueLabels = new();
    private readonly Dictionary<StringName, SpinBox> _attributeThresholdSpinboxes = new();
    private readonly Dictionary<StringName, PanelContainer> _attributeRowPanels = new();
    private readonly Dictionary<StringName, bool> _rowPreviousMet = new();
    private readonly Dictionary<StringName, Tween> _rowValueTweens = new();
    private Tween _scanTween;
    private ulong _lastLabelRefreshMsec;
    private StyleBoxFlat _rowStyleNormal;
    private StyleBoxFlat _rowStyleMet;
    private GameContentCatalog _contentCatalog;
    private List<StringName> _raceIds = new();
    private List<StringName> _subraceIds = new();
    private List<StringName> _originIds = new();
    private List<StringName> _ageStageIds = new();
    private HBoxContainer _originVariantRow;
    private HBoxContainer _versatilityVariantRow;

    public override void _Ready()
    {
        _rng.Reseed(TrueRandomSeedService.GenerateSeed());
        _build_row_styles();
        _cache_attribute_rows();
        _build_identity_phase_nodes();
        _configure_responsive_phases();
        _configure_creation_appearance();
        _apply_button_palettes();

        name_confirm_button.Pressed += _on_name_confirmed;
        name_cancel_button.Pressed += _cancel;
        name_input.TextSubmitted += _on_name_text_submitted;
        reroll_button.Pressed += _on_reroll_pressed;
        stop_button.Pressed += _on_stop_pressed;
        confirm_button.Pressed += _on_attribute_next_pressed;
        attribute_cancel_button.Pressed += _cancel;
        scan_container.Resized += _on_scan_container_resized;

        HideWindow();
    }

    public void SetContentCatalog(GameContentCatalog catalog)
    {
        if (catalog == null)
            return;
        _contentCatalog = catalog;
        _rebuild_creation_identity_options();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible)
            return;
        if (@event is not InputEventKey keyEvent)
            return;
        if (!keyEvent.Pressed || keyEvent.Echo)
            return;
        if (keyEvent.Keycode != Key.Escape)
            return;

        GetViewport()?.SetInputAsHandled();
        _cancel();
    }

    public void ShowWindow()
    {
        Visible = true;
        _rerolling = false;
        _stop_requested = false;
        _reroll_count = 0;
        _rolled_attributes.Clear();
        _rowPreviousMet.Clear();
        _player_name = "";
        _rebuild_creation_identity_options();
        name_input.Text = "";
        foreach (StringName attributeId in AttributeOrder)
        {
            if (_attributeThresholdSpinboxes.TryGetValue(attributeId, out SpinBox spinbox))
                spinbox.Value = DiceMinTotal;
            if (_attributeValueLabels.TryGetValue(attributeId, out Label label))
            {
                label.Text = "—";
                label.AddThemeColorOverride("font_color", new Color(0.7f, 0.75f, 0.85f));
            }
            if (_attributeRowPanels.TryGetValue(attributeId, out PanelContainer panel))
                panel.Modulate = Colors.White;
            _apply_row_state(attributeId, false);
        }
        name_phase.Visible = true;
        attribute_phase.Visible = false;
        _hide_identity_phases();
        _refresh_reroll_count_label();
        _refresh_luck_tier_indicator();
        _set_rerolling_visuals(false);
        _update_button_states();
        name_input.GrabFocus();
    }

    public void HideWindow()
    {
        Visible = false;
        _rerolling = false;
        _stop_requested = false;
        _reroll_count = 0;
        _rolled_attributes.Clear();
        _player_name = "";
        _hide_identity_phases();
        _set_rerolling_visuals(false);
        _kill_all_value_tweens();
        foreach (StringName attributeId in AttributeOrder)
        {
            if (_attributeRowPanels.TryGetValue(attributeId, out PanelContainer panel))
                panel.Modulate = Colors.White;
        }
    }

    private void _cache_attribute_rows()
    {
        shade = GetNode<ColorRect>("Shade");
        name_phase = GetNode<Control>("%NamePhase");
        attribute_phase = GetNode<Control>("%AttributePhase");
        name_input = GetNode<LineEdit>("%NameInput");
        name_confirm_button = GetNode<Button>("%NameConfirmButton");
        name_cancel_button = GetNode<Button>("%NameCancelButton");
        content_root = GetNode<VBoxContainer>("CenterContainer/Panel/Margin/Content");
        reroll_count_label = GetNode<Label>("%RerollCountLabel");
        luck_tier_label = GetNode<Label>("%LuckTierLabel");
        name_preview_label = GetNode<Label>("%NamePreviewLabel");
        reroll_button = GetNode<Button>("%RerollButton");
        stop_button = GetNode<Button>("%StopButton");
        confirm_button = GetNode<Button>("%ConfirmButton");
        attribute_cancel_button = GetNode<Button>("%AttributeCancelButton");
        scan_container = GetNode<Control>("%ScanContainer");
        scan_light = GetNode<ColorRect>("%ScanLight");

        _attributeValueLabels.Clear();
        _attributeValueLabels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength)] = GetNode<Label>(
            "%StrengthValueLabel"
        );
        _attributeValueLabels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility)] = GetNode<Label>("%AgilityValueLabel");
        _attributeValueLabels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)] = GetNode<Label>(
            "%ConstitutionValueLabel"
        );
        _attributeValueLabels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception)] = GetNode<Label>(
            "%PerceptionValueLabel"
        );
        _attributeValueLabels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence)] = GetNode<Label>(
            "%IntelligenceValueLabel"
        );
        _attributeValueLabels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower)] = GetNode<Label>(
            "%WillpowerValueLabel"
        );

        _attributeThresholdSpinboxes.Clear();
        _attributeThresholdSpinboxes[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength)] = GetNode<SpinBox>(
            "%StrengthThresholdSpinBox"
        );
        _attributeThresholdSpinboxes[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility)] = GetNode<SpinBox>(
            "%AgilityThresholdSpinBox"
        );
        _attributeThresholdSpinboxes[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)] = GetNode<SpinBox>(
            "%ConstitutionThresholdSpinBox"
        );
        _attributeThresholdSpinboxes[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception)] = GetNode<SpinBox>(
            "%PerceptionThresholdSpinBox"
        );
        _attributeThresholdSpinboxes[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence)] = GetNode<SpinBox>(
            "%IntelligenceThresholdSpinBox"
        );
        _attributeThresholdSpinboxes[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower)] = GetNode<SpinBox>(
            "%WillpowerThresholdSpinBox"
        );

        _attributeRowPanels.Clear();
        _attributeRowPanels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength)] = GetNode<PanelContainer>(
            "%StrengthRow"
        );
        _attributeRowPanels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility)] = GetNode<PanelContainer>("%AgilityRow");
        _attributeRowPanels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)] = GetNode<PanelContainer>(
            "%ConstitutionRow"
        );
        _attributeRowPanels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception)] = GetNode<PanelContainer>(
            "%PerceptionRow"
        );
        _attributeRowPanels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence)] = GetNode<PanelContainer>(
            "%IntelligenceRow"
        );
        _attributeRowPanels[UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower)] = GetNode<PanelContainer>(
            "%WillpowerRow"
        );

        foreach (StringName attributeId in AttributeOrder)
        {
            if (_attributeThresholdSpinboxes.TryGetValue(attributeId, out SpinBox spinbox))
            {
                spinbox.MinValue = DiceMinTotal;
                spinbox.MaxValue = DiceMaxTotal;
                spinbox.Step = 1;
                spinbox.Rounded = true;
                spinbox.AllowGreater = false;
                spinbox.AllowLesser = false;
                spinbox.Value = DiceMinTotal;
                SpinBox capturedSpinbox = spinbox;
                spinbox.ValueChanged += value =>
                    _on_threshold_value_changed(value, capturedSpinbox);
            }
            _apply_row_state(attributeId, false);
        }
    }

    private void _build_row_styles()
    {
        _rowStyleNormal = (StyleBoxFlat)Theme.GetStylebox("normal", "CreationAttribute");
        _rowStyleMet = (StyleBoxFlat)Theme.GetStylebox("met", "CreationAttribute");
    }

    private void _apply_button_palettes()
    {
        foreach (Button button in new[] { name_confirm_button, confirm_button,
            race_next_button, age_next_button, final_confirm_button })
        {
            button.ThemeTypeVariation = "CreationPrimaryButton";
            button.CustomMinimumSize = new Vector2(192, 54);
        }
        foreach (Button button in new[] { name_confirm_button, name_cancel_button,
            attribute_cancel_button, reroll_button, stop_button, confirm_button,
            race_cancel_button, race_next_button, age_cancel_button, age_next_button,
            options_cancel_button, final_confirm_button })
        {
            if (button.ThemeTypeVariation != "CreationPrimaryButton")
                button.CustomMinimumSize = new Vector2(90, 44);
            button.MouseDefaultCursorShape = CursorShape.PointingHand;
        }
        foreach (Button button in new[] { name_cancel_button, attribute_cancel_button,
            race_cancel_button, age_cancel_button, options_cancel_button })
        {
            button.Text = "放弃创建";
            button.ThemeTypeVariation = "CreationQuietButton";
            var row = (HBoxContainer)button.GetParent();
            row.Alignment = BoxContainer.AlignmentMode.Begin;
            var space = new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddChild(space);
            row.MoveChild(space, 1);
        }
        reroll_button.Text = "重新掷骰";
        stop_button.Text = "停止";
        name_confirm_button.Text = "铭刻姓名";
        confirm_button.Text = "接受天赋";
        race_next_button.Text = "确认血脉";
        age_next_button.Text = "确定年龄";
        final_confirm_button.Text = "踏入世界";
    }

    public void _on_name_text_submitted(string _text)
    {
        _on_name_confirmed();
    }

    public void _on_name_confirmed()
    {
        if (_rerolling || !name_phase.Visible)
            return;
        _player_name = _resolve_name_input();
        _enter_attribute_phase();
    }

    private string _resolve_name_input()
    {
        string text = name_input.Text.StripEdges();
        return string.IsNullOrEmpty(text) ? DefaultName : text;
    }

    private void _enter_attribute_phase()
    {
        name_phase.Visible = false;
        attribute_phase.Visible = true;
        _hide_identity_phases();
        name_preview_label.Text = $"角色名：{_player_name}";
        _reroll_count = 0;
        _rowPreviousMet.Clear();
        _roll_once_silent();
        _refresh_reroll_count_label();
        _refresh_luck_tier_indicator();
        _animate_all_value_tumbles();
        _update_button_states();
        reroll_button.GrabFocus();
    }

    private void _roll_once_silent()
    {
        foreach (StringName attributeId in AttributeOrder)
            _rolled_attributes[attributeId] = _roll_attribute_value();
    }

    private int _roll_attribute_value()
    {
        int total = DiceOffset;
        for (int i = 0; i < DiceCount; i++)
            total += _rng.RandiRange(1, DiceSides);
        return Mathf.Max(DiceValueFloor, total);
    }

    private int RolledAttributeValue(StringName attributeId)
    {
        return _rolled_attributes.TryGetValue(attributeId, out int value) ? value : 0;
    }

    private void _refresh_attribute_value_labels()
    {
        foreach (StringName attributeId in AttributeOrder)
        {
            int value = RolledAttributeValue(attributeId);
            _set_value_label(attributeId, value, true);
            bool met = _row_meets_threshold(attributeId);
            bool wasMet = _rowPreviousMet.TryGetValue(attributeId, out bool previous) && previous;
            _apply_row_state(attributeId, met);
            if (met && !wasMet && !_rerolling)
                _flash_row(attributeId);
            _rowPreviousMet[attributeId] = met;
        }
    }

    private void _set_value_label(StringName attributeId, int value, bool finalValue)
    {
        if (!_attributeValueLabels.TryGetValue(attributeId, out Label label))
            return;
        label.Text = value.ToString();
        label.AddThemeColorOverride(
            "font_color",
            finalValue ? _value_tier_color(value) : new Color(0.78f, 0.82f, 0.92f)
        );
    }

    private static Color _value_tier_color(int value)
    {
        if (value <= 6)
            return new Color(0.6f, 0.62f, 0.66f);
        if (value <= 9)
            return new Color(0.92f, 0.94f, 0.97f);
        if (value <= 11)
            return new Color(0.95f, 0.85f, 0.55f);
        if (value <= 13)
            return new Color(1.0f, 0.8f, 0.3f);
        return new Color(1.0f, 0.66f, 0.2f);
    }

    private bool _row_meets_threshold(StringName attributeId)
    {
        if (!_attributeThresholdSpinboxes.TryGetValue(attributeId, out SpinBox spinbox))
            return false;
        int threshold = (int)spinbox.Value;
        if (threshold <= DiceMinTotal)
            return false;
        return RolledAttributeValue(attributeId) >= threshold;
    }

    private void _apply_row_state(StringName attributeId, bool met)
    {
        if (_attributeRowPanels.TryGetValue(attributeId, out PanelContainer panel))
            panel.AddThemeStyleboxOverride("panel", met ? _rowStyleMet : _rowStyleNormal);
    }

    private void _flash_row(StringName attributeId)
    {
        if (!_attributeRowPanels.TryGetValue(attributeId, out PanelContainer panel))
            return;
        panel.Modulate = new Color(1.55f, 1.4f, 1.05f);
        Tween tween = CreateTween();
        tween
            .TweenProperty(panel, "modulate", Colors.White, RowFlashDurationSec)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
    }

    private void _animate_all_value_tumbles()
    {
        foreach (StringName attributeId in AttributeOrder)
            _animate_value_tumble(attributeId, RolledAttributeValue(attributeId));
    }

    private void _kill_all_value_tweens()
    {
        foreach (StringName attributeId in AttributeOrder)
        {
            if (
                _rowValueTweens.TryGetValue(attributeId, out Tween existing)
                && existing != null
                && existing.IsValid()
            )
                existing.Kill();
            _rowValueTweens[attributeId] = null;
        }
    }

    private void _animate_value_tumble(StringName attributeId, int targetValue)
    {
        if (!_attributeValueLabels.ContainsKey(attributeId))
            return;
        if (
            _rowValueTweens.TryGetValue(attributeId, out Tween existing)
            && existing != null
            && existing.IsValid()
        )
            existing.Kill();
        Tween tween = CreateTween();
        _rowValueTweens[attributeId] = tween;
        for (int i = 0; i < TumbleSteps; i++)
        {
            int sample = _rng.RandiRange(DiceValueFloor, DiceMaxTotal);
            tween.TweenCallback(Callable.From(() => _set_value_label(attributeId, sample, false)));
            tween.TweenInterval(TumbleIntervalSec);
        }
        tween.TweenCallback(Callable.From(() => _set_value_label(attributeId, targetValue, true)));
        tween.TweenCallback(Callable.From(() => _finalize_row_state(attributeId)));
    }

    private void _finalize_row_state(StringName attributeId)
    {
        bool met = _row_meets_threshold(attributeId);
        bool wasMet = _rowPreviousMet.TryGetValue(attributeId, out bool previous) && previous;
        _apply_row_state(attributeId, met);
        if (met && !wasMet)
            _flash_row(attributeId);
        _rowPreviousMet[attributeId] = met;
    }

    private void _refresh_reroll_count_label()
    {
        reroll_count_label.Text = $"重掷次数：{_reroll_count}";
    }

    private void _refresh_luck_tier_indicator()
    {
        int tier = CharacterCreationService.MapRerollCountToHiddenLuckAtBirth(_reroll_count);
        luck_tier_label.Text = $"出生运势 {tier:+0;-0;0}  {_luck_tier_glyphs(tier)}";
        luck_tier_label.AddThemeColorOverride("font_color", _luck_tier_color(tier));
    }

    private static string _luck_tier_glyphs(int tier)
    {
        if (tier >= 2)
            return "✦✦✦✦✦";
        if (tier == 1)
            return "✦✦✦✦·";
        if (tier == 0)
            return "✦✦✦··";
        if (tier == -1)
            return "✦✦···";
        if (tier == -2)
            return "✦····";
        return "·····";
    }

    private static Color _luck_tier_color(int tier)
    {
        if (tier >= 2)
            return new Color(1.0f, 0.85f, 0.4f);
        if (tier == 1)
            return new Color(0.95f, 0.85f, 0.55f);
        if (tier == 0)
            return new Color(0.92f, 0.93f, 0.95f);
        if (tier == -1)
            return new Color(0.7f, 0.7f, 0.7f);
        if (tier == -2)
            return new Color(0.6f, 0.55f, 0.5f);
        return new Color(0.7f, 0.4f, 0.35f);
    }

    private void _update_button_states()
    {
        reroll_button.Disabled = _rerolling;
        stop_button.Disabled = !_rerolling;
        confirm_button.Disabled = _rerolling;
        attribute_cancel_button.Disabled = _rerolling;
        name_confirm_button.Disabled = _rerolling;
        name_cancel_button.Disabled = _rerolling;
        foreach (StringName attributeId in AttributeOrder)
        {
            if (_attributeThresholdSpinboxes.TryGetValue(attributeId, out SpinBox spinbox))
                spinbox.Editable = !_rerolling;
        }

        bool identityValid = _build_selected_identity_payload().Count > 0;
        if (race_next_button != null)
            race_next_button.Disabled = !identityValid;
        if (age_next_button != null)
            age_next_button.Disabled = !identityValid;
        if (final_confirm_button != null)
            final_confirm_button.Disabled = !identityValid;
    }

    private bool _has_any_threshold()
    {
        foreach (StringName attributeId in AttributeOrder)
        {
            if (
                _attributeThresholdSpinboxes.TryGetValue(attributeId, out SpinBox spinbox)
                && (int)spinbox.Value > DiceMinTotal
            )
                return true;
        }
        return false;
    }

    private bool _meets_thresholds()
    {
        foreach (StringName attributeId in AttributeOrder)
        {
            if (!_attributeThresholdSpinboxes.TryGetValue(attributeId, out SpinBox spinbox))
                continue;
            int threshold = (int)spinbox.Value;
            if (threshold <= DiceMinTotal)
                continue;
            if (RolledAttributeValue(attributeId) < threshold)
                return false;
        }
        return true;
    }

    public void _on_threshold_value_changed(double value, SpinBox spinbox)
    {
        if (spinbox == null)
            return;
        int clampedValue = Mathf.Clamp(Mathf.RoundToInt(value), DiceMinTotal, DiceMaxTotal);
        if ((int)spinbox.Value == clampedValue)
            return;
        spinbox.SetValueNoSignal(clampedValue);
    }

    public async void _on_reroll_pressed()
    {
        if (_rerolling)
            return;
        if (_has_any_threshold())
        {
            await _run_continuous_reroll();
            return;
        }
        _reroll_count += 1;
        _roll_once_silent();
        _refresh_reroll_count_label();
        _refresh_luck_tier_indicator();
        _animate_all_value_tumbles();
    }

    public void _on_stop_pressed()
    {
        if (_rerolling)
            _stop_requested = true;
    }

    private async Task _run_continuous_reroll()
    {
        _rerolling = true;
        _stop_requested = false;
        _lastLabelRefreshMsec = 0;
        _kill_all_value_tweens();
        _set_rerolling_visuals(true);
        _update_button_states();
        while (true)
        {
            _reroll_count += 1;
            _roll_once_silent();
            if (_meets_thresholds() || _stop_requested)
                break;
            ulong now = Time.GetTicksMsec();
            if (now - _lastLabelRefreshMsec >= LabelRefreshIntervalMs)
            {
                _refresh_attribute_value_labels();
                _refresh_reroll_count_label();
                _refresh_luck_tier_indicator();
                _lastLabelRefreshMsec = now;
            }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        _rerolling = false;
        _stop_requested = false;
        _set_rerolling_visuals(false);
        _refresh_attribute_value_labels();
        _refresh_reroll_count_label();
        _refresh_luck_tier_indicator();
        _update_button_states();
    }

    private void _set_rerolling_visuals(bool active)
    {
        if (scan_light == null || scan_container == null)
            return;
        if (_scanTween != null && _scanTween.IsValid())
        {
            _scanTween.Kill();
            _scanTween = null;
        }
        scan_light.Visible = active;
        if (active)
            _start_scan_tween();
    }

    public void _on_scan_container_resized()
    {
        if (!_rerolling)
            return;
        if (_scanTween != null && _scanTween.IsValid())
        {
            _scanTween.Kill();
            _scanTween = null;
        }
        _start_scan_tween();
    }

    private void _start_scan_tween()
    {
        if (scan_light == null || scan_container == null)
            return;
        float maxX = Mathf.Max(scan_container.Size.X - scan_light.Size.X, 0.0f);
        scan_light.Position = new Vector2(0.0f, scan_light.Position.Y);
        _scanTween = CreateTween().SetLoops();
        _scanTween
            .TweenProperty(scan_light, "position:x", maxX, ScanLightPeriodSec)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        _scanTween
            .TweenProperty(scan_light, "position:x", 0.0f, ScanLightPeriodSec)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
    }

    private void _build_identity_phase_nodes()
    {
        _identityCardStyleNormal = (StyleBoxFlat)Theme.GetStylebox("normal", "CreationChoice");
        _identityCardStyleSelected = (StyleBoxFlat)Theme.GetStylebox("selected", "CreationChoice");

        race_phase = _make_phase_container("RaceAndSubracePhase");
        race_phase.AddChild(_make_phase_label("种族、亚种与出身", 20));
        race_card_flow = _make_identity_card_flow("RaceCardFlow");
        subrace_variant_button = _make_variant_button();
        origin_variant_button = _make_variant_button();
        race_phase.AddChild(race_card_flow);
        race_phase.AddChild(_make_labeled_variant_row("亚种", subrace_variant_button));
        _originVariantRow = _make_labeled_variant_row("出身", origin_variant_button);
        race_phase.AddChild(_originVariantRow);
        race_preview_label = _make_phase_label("", 14);
        race_phase.AddChild(race_preview_label);
        HBoxContainer raceButtons = _make_button_row();
        race_cancel_button = _make_phase_button("放弃创建");
        race_next_button = _make_phase_button("确认血脉");
        raceButtons.AddChild(race_cancel_button);
        raceButtons.AddChild(race_next_button);
        race_phase.AddChild(raceButtons);
        content_root.AddChild(race_phase);

        age_phase = _make_phase_container("AgePhase");
        age_phase.AddChild(_make_phase_label("年龄阶段", 20));
        age_stage_card_flow = _make_identity_card_flow("AgeStageCardFlow");
        age_phase.AddChild(age_stage_card_flow);
        age_preview_label = _make_phase_label("", 14);
        age_phase.AddChild(age_preview_label);
        HBoxContainer ageButtons = _make_button_row();
        age_cancel_button = _make_phase_button("放弃创建");
        age_next_button = _make_phase_button("确定年龄");
        ageButtons.AddChild(age_cancel_button);
        ageButtons.AddChild(age_next_button);
        age_phase.AddChild(ageButtons);
        content_root.AddChild(age_phase);

        identity_options_phase = _make_phase_container("IdentityOptionsPhase");
        identity_options_phase.AddChild(_make_phase_label("身份选项", 20));
        versatility_variant_button = _make_variant_button();
        _versatilityVariantRow = _make_labeled_variant_row("适应属性", versatility_variant_button);
        identity_options_phase.AddChild(_versatilityVariantRow);
        identity_options_label = _make_phase_label("", 14);
        final_attribute_preview_label = _make_phase_label("", 14);
        identity_options_phase.AddChild(identity_options_label);
        identity_options_phase.AddChild(final_attribute_preview_label);
        HBoxContainer optionsButtons = _make_button_row();
        options_cancel_button = _make_phase_button("放弃创建");
        final_confirm_button = _make_phase_button("确认");
        optionsButtons.AddChild(options_cancel_button);
        optionsButtons.AddChild(final_confirm_button);
        identity_options_phase.AddChild(optionsButtons);
        content_root.AddChild(identity_options_phase);

        subrace_variant_button.ItemSelected += index => _on_subrace_variant_selected((int)index);
        origin_variant_button.ItemSelected += index => _on_origin_variant_selected((int)index);
        versatility_variant_button.ItemSelected += index =>
            _on_versatility_variant_selected((int)index);
        race_cancel_button.Pressed += _cancel;
        race_next_button.Pressed += _enter_age_phase;
        age_cancel_button.Pressed += _cancel;
        age_next_button.Pressed += _enter_identity_options_phase;
        options_cancel_button.Pressed += _cancel;
        final_confirm_button.Pressed += _on_confirm_pressed;
    }

    private static VBoxContainer _make_phase_container(string nodeName)
    {
        return new VBoxContainer { Name = nodeName, Visible = false }.WithSeparation(12);
    }

    private static Label _make_phase_label(string text, int fontSize)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private static OptionButton _make_variant_button()
    {
        return new OptionButton
        {
            CustomMinimumSize = new Vector2(280, 36),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
    }

    private static HBoxContainer _make_labeled_variant_row(
        string labelText,
        OptionButton optionButton
    )
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        var label = new Label
        {
            CustomMinimumSize = new Vector2(96, 0),
            Text = labelText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
        label.AddThemeFontSizeOverride("font_size", 16);
        row.AddChild(label);
        row.AddChild(optionButton);
        return row;
    }

    private static HBoxContainer _make_button_row()
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 12);
        return row;
    }

    private static Button _make_phase_button(string text)
    {
        return new Button { CustomMinimumSize = new Vector2(120, 40), Text = text };
    }

    private void _hide_identity_phases()
    {
        if (race_phase != null)
            race_phase.Visible = false;
        if (age_phase != null)
            age_phase.Visible = false;
        if (identity_options_phase != null)
            identity_options_phase.Visible = false;
    }

    public void _rebuild_creation_identity_options()
    {
        ProgressionIdentityCatalogData identityCatalog = GetIdentityCatalog();
        if (identityCatalog == null)
        {
            _raceIds.Clear();
            _subraceIds.Clear();
            _originIds.Clear();
            _ageStageIds.Clear();
            _selected_race_id = "";
            _selected_subrace_id = "";
            _selected_origin_id = "";
            _selected_age_stage_id = "";
            _selected_age_years = 0;
            _refresh_identity_variant_controls();
            return;
        }

        _raceIds = new List<StringName>(
            CharacterCreationIdentityOptionService.CollectCreationRaceIds(
                identityCatalog
            )
        );
        _selected_race_id = _choose_race_id(_selected_race_id);
        _selected_subrace_id = _choose_subrace_id(_selected_subrace_id);
        _selected_origin_id = _choose_origin_id(_selected_origin_id);
        _refresh_age_stage_selection();
        _refresh_versatility_selection();
        _refresh_identity_variant_controls();
    }

    public void _refresh_identity_variant_controls()
    {
        _refresh_race_options();
        _refresh_subrace_options();
        _refresh_origin_options();
        _refresh_age_stage_options();
        _refresh_versatility_options();
        _refresh_identity_previews();
        _update_button_states();
    }

    private StringName _choose_race_id(StringName currentId)
    {
        return CharacterCreationIdentityOptionService.ChooseRaceId(
            GetIdentityCatalog(),
            currentId,
            DefaultCreationRaceId
        );
    }

    private StringName _choose_subrace_id(StringName currentId)
    {
        _subraceIds = _collect_subrace_ids_for_race(_selected_race_id);
        return CharacterCreationIdentityOptionService.ChooseSubraceId(
            GetIdentityCatalog(),
            _selected_race_id,
            currentId
        );
    }

    private List<StringName> _collect_subrace_ids_for_race(StringName raceId)
    {
        return new List<StringName>(
            CharacterCreationIdentityOptionService.CollectSubraceIdsForRace(
                GetIdentityCatalog(),
                raceId
            )
        );
    }

    private StringName _choose_origin_id(StringName currentId)
    {
        _originIds = new List<StringName>(
            CharacterCreationIdentityOptionService.CollectOriginIdsForRace(
                GetIdentityCatalog(),
                _selected_race_id
            )
        );
        return CharacterCreationIdentityOptionService.ChooseOriginId(
            GetIdentityCatalog(),
            _selected_race_id,
            currentId
        );
    }

    private void _refresh_age_stage_selection()
    {
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        _ageStageIds = _collect_creation_age_stage_ids(ageProfile);
        if (_ageStageIds.Contains(_selected_age_stage_id))
        {
            _selected_age_years = _resolve_default_age_for_stage(
                ageProfile,
                _selected_age_stage_id
            );
            return;
        }
        if (_ageStageIds.Contains(DefaultCreationAgeStageId))
            _selected_age_stage_id = DefaultCreationAgeStageId;
        else if (_ageStageIds.Count > 0)
            _selected_age_stage_id = _ageStageIds[0];
        else
            _selected_age_stage_id = "";
        _selected_age_years = _resolve_default_age_for_stage(ageProfile, _selected_age_stage_id);
    }

    private List<StringName> _collect_creation_age_stage_ids(
        AgeProfileDefinition ageProfile
    )
    {
        var ids = new List<StringName>();
        if (ageProfile == null)
            return ids;
        foreach (StringName stageId in ageProfile.CreationStageIds)
        {
            AgeStageRuleDefinition stageRule = _get_age_stage_rule(ageProfile, stageId);
            if (stageRule != null && stageRule.SelectableInCreation && !ids.Contains(stageId))
                ids.Add(stageId);
        }
        if (ids.Count == 0)
        {
            foreach (AgeStageRuleDefinition rule in ageProfile.StageRules)
            {
                if (rule != null && rule.SelectableInCreation && !ids.Contains(rule.StageId))
                    ids.Add(rule.StageId);
            }
        }
        return ids;
    }

    private void _refresh_versatility_selection()
    {
        if (!_selected_origin_allows_attribute_choice())
        {
            _selected_versatility_pick = "";
            return;
        }
        if (!AttributeContains(_selected_versatility_pick))
            _selected_versatility_pick = UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength);
    }

    private void _refresh_race_options()
    {
        if (race_card_flow == null)
            return;
        _rebuild_identity_cards(
            race_card_flow,
            _raceCards,
            _raceCardIds,
            _raceIds,
            raceId =>
            {
                RaceDefinition raceDef = _get_race_def(raceId);
                return (_identity_label(raceDef, raceId), raceDef?.Description ?? "");
            },
            _select_race_card
        );
        _apply_identity_card_selection(_raceCards, _raceCardIds, _selected_race_id);
    }

    private void _refresh_subrace_options()
    {
        if (subrace_variant_button == null)
            return;
        var options = new List<(StringName Id, string Label)>();
        foreach (StringName subraceId in _subraceIds)
        {
            SubraceDefinition subraceDef = _get_subrace_def(subraceId);
            options.Add((subraceId, _identity_label(subraceDef, subraceId)));
        }
        UiOptionButtonUtils.Populate(subrace_variant_button, options, _selected_subrace_id);
        subrace_variant_button.Disabled = subrace_variant_button.ItemCount <= 1;
    }

    private void _refresh_origin_options()
    {
        if (origin_variant_button == null || _originVariantRow == null)
            return;
        bool hasOrigins = _originIds.Count > 0;
        _originVariantRow.Visible = hasOrigins;
        if (!hasOrigins)
        {
            _selected_origin_id = "";
            _selected_versatility_pick = "";
            origin_variant_button.Clear();
            return;
        }
        var options = new List<(StringName Id, string Label)>();
        foreach (StringName originId in _originIds)
        {
            OriginDefinition originDef = _get_origin_def(originId);
            options.Add((originId, _identity_label(originDef, originId)));
        }
        UiOptionButtonUtils.Populate(origin_variant_button, options, _selected_origin_id);
        origin_variant_button.Disabled = origin_variant_button.ItemCount <= 1;
    }

    private void _refresh_age_stage_options()
    {
        if (age_stage_card_flow == null)
            return;
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        RacialGrowthProfileDefinition growthProfile = _get_selected_growth_profile();
        _rebuild_identity_cards(
            age_stage_card_flow,
            _ageStageCards,
            _ageStageCardIds,
            _ageStageIds,
            stageId =>
            {
                AgeStageRuleDefinition stageRule = _get_age_stage_rule(ageProfile, stageId);
                int age = _resolve_default_age_for_stage(ageProfile, stageId);
                string summary = $"固定开局年龄 {age} 岁";
                if (growthProfile != null)
                {
                    int points = growthProfile.InitialPoints;
                    RacialGrowthStageDefinition growthStage = RacialGrowthRules.ResolveStage(
                        growthProfile,
                        points
                    );
                    summary += $" · G {points}/{growthProfile.Cap} · {_growth_stage_label(growthStage)}";
                }
                return (_identity_label(stageRule, stageId), summary);
            },
            _select_age_stage_card
        );
        _apply_identity_card_selection(_ageStageCards, _ageStageCardIds, _selected_age_stage_id);
    }

    private void _refresh_versatility_options()
    {
        if (versatility_variant_button == null)
            return;
        bool allowsAttributeChoice = _selected_origin_allows_attribute_choice();
        if (_versatilityVariantRow != null)
            _versatilityVariantRow.Visible = allowsAttributeChoice;
        if (!allowsAttributeChoice)
        {
            versatility_variant_button.Clear();
            return;
        }
        var options = new List<(StringName Id, string Label)>();
        foreach (StringName attributeId in AttributeOrder)
            options.Add((attributeId, _attribute_display_name(attributeId)));
        UiOptionButtonUtils.Populate(
            versatility_variant_button,
            options,
            _selected_versatility_pick
        );
        versatility_variant_button.Disabled = false;
    }

    private static HFlowContainer _make_identity_card_flow(string nodeName)
    {
        var flow = new HFlowContainer { Name = nodeName };
        flow.AddThemeConstantOverride("h_separation", 12);
        flow.AddThemeConstantOverride("v_separation", 12);
        return flow;
    }

    // Creation choices use the local theme and a real button for mouse/keyboard activation.
    private void _rebuild_identity_cards(
        HFlowContainer cardFlow,
        List<PanelContainer> cards,
        List<StringName> cardIds,
        IReadOnlyList<StringName> optionIds,
        System.Func<StringName, (string Title, string Summary)> buildSpec,
        System.Action<StringName> onSelected
    )
    {
        foreach (Node child in cardFlow.GetChildren())
        {
            cardFlow.RemoveChild(child);
            child.QueueFree();
        }
        cards.Clear();
        cardIds.Clear();
        foreach (StringName optionId in optionIds)
        {
            (string title, string summary) = buildSpec(optionId);
            PanelContainer card = _build_creation_choice(title, summary);
            StringName capturedId = optionId;
            card.GetNode<Button>("Select").Pressed += () => onSelected(capturedId);
            cardFlow.AddChild(card);
            cards.Add(card);
            cardIds.Add(optionId);
        }
        _size_creation_choices(cardFlow);
    }

    private void _apply_identity_card_selection(
        List<PanelContainer> cards,
        List<StringName> cardIds,
        StringName selectedId
    )
    {
        for (int index = 0; index < cards.Count; index++)
        {
            if (!GodotObject.IsInstanceValid(cards[index]))
                continue;
            cards[index]
                .AddThemeStyleboxOverride(
                    "panel",
                    cardIds[index] == selectedId
                        ? _identityCardStyleSelected
                        : _identityCardStyleNormal
                );
            bool selected = cardIds[index] == selectedId;
            var marker = cards[index].GetNode<Label>("Margin/Details/Heading/SelectionMark");
            marker.Text = selected ? "●" : "○";
            marker.AddThemeColorOverride("font_color", _creation_color(selected ? "accent" : "muted"));
        }
    }

    public void _select_race_card(StringName raceId)
    {
        if (raceId == (StringName)"" || raceId == _selected_race_id)
            return;
        _selected_race_id = raceId;
        _selected_subrace_id = _choose_subrace_id("");
        _selected_origin_id = _choose_origin_id("");
        _selected_age_stage_id = "";
        _refresh_age_stage_selection();
        _refresh_versatility_selection();
        _refresh_identity_variant_controls();
        int selectedIndex = _raceCardIds.IndexOf(_selected_race_id);
        if (selectedIndex >= 0)
            _raceCards[selectedIndex].GetNode<Button>("Select").GrabFocus();
    }

    public void _on_subrace_variant_selected(int index)
    {
        StringName subraceId = UiOptionButtonUtils.GetIdAt(subrace_variant_button, index);
        if (subraceId == (StringName)"")
            return;
        _selected_subrace_id = subraceId;
        _selected_age_stage_id = "";
        _refresh_age_stage_selection();
        _refresh_versatility_selection();
        _refresh_identity_variant_controls();
    }

    public void _on_origin_variant_selected(int index)
    {
        StringName originId = UiOptionButtonUtils.GetIdAt(origin_variant_button, index);
        if (originId == (StringName)"" || !_originIds.Contains(originId))
            return;
        _selected_origin_id = originId;
        _refresh_versatility_selection();
        _refresh_identity_variant_controls();
    }

    public void _select_age_stage_card(StringName stageId)
    {
        if (stageId == (StringName)"")
            return;
        _selected_age_stage_id = stageId;
        _selected_age_years = _resolve_default_age_for_stage(_get_selected_age_profile(), stageId);
        _apply_identity_card_selection(_ageStageCards, _ageStageCardIds, stageId);
        _refresh_identity_previews();
        _update_button_states();
    }

    public void _on_versatility_variant_selected(int index)
    {
        _selected_versatility_pick = UiOptionButtonUtils.GetIdAt(
            versatility_variant_button,
            index
        );
        _refresh_identity_previews();
    }

    public void _on_attribute_next_pressed()
    {
        if (_rerolling || _rolled_attributes.Count == 0)
            return;
        _enter_race_phase();
    }

    public void _enter_race_phase()
    {
        if (_build_selected_identity_payload().Count == 0)
            _rebuild_creation_identity_options();
        name_phase.Visible = false;
        attribute_phase.Visible = false;
        _hide_identity_phases();
        race_phase.Visible = true;
        _refresh_identity_variant_controls();
        race_next_button.GrabFocus();
    }

    public void _enter_age_phase()
    {
        name_phase.Visible = false;
        attribute_phase.Visible = false;
        _hide_identity_phases();
        age_phase.Visible = true;
        _refresh_identity_variant_controls();
        age_next_button.GrabFocus();
    }

    public void _enter_identity_options_phase()
    {
        name_phase.Visible = false;
        attribute_phase.Visible = false;
        _hide_identity_phases();
        identity_options_phase.Visible = true;
        _refresh_identity_variant_controls();
        final_confirm_button.GrabFocus();
    }

    private void _refresh_identity_previews()
    {
        GDictionary identityPayload = _build_selected_identity_payload();
        if (race_preview_label != null)
            race_preview_label.Text = _build_race_preview_text(identityPayload);
        if (age_preview_label != null)
            age_preview_label.Text = _build_age_preview_text(identityPayload);
        if (identity_options_label != null)
            identity_options_label.Text = _build_identity_options_text(identityPayload);
        if (final_attribute_preview_label != null)
            final_attribute_preview_label.Text = _build_attribute_preview_text();
    }

    public GDictionary _build_selected_identity_payload()
    {
        if (
            !CharacterCreationIdentityOptionService.IsValidCreationRaceSubracePair(
                GetIdentityCatalog(),
                _selected_race_id,
                _selected_subrace_id
            )
        )
        {
            return new GDictionary();
        }

        RaceDefinition raceDef = _get_selected_race_def();
        SubraceDefinition subraceDef = _get_selected_subrace_def();
        OriginDefinition originDef = _get_selected_origin_def();
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        AgeStageRuleDefinition ageStageRule = _get_age_stage_rule(
            ageProfile,
            _selected_age_stage_id
        );
        if (
            raceDef == null
            || subraceDef == null
            || (_originIds.Count > 0 && originDef == null)
            || (originDef != null && !_originIds.Contains(originDef.OriginId))
            || (
                originDef?.AllowsAttributeChoice == true
                && !AttributeContains(_selected_versatility_pick)
            )
            || ageProfile == null
            || ageStageRule == null
        )
            return new GDictionary();

        StringName bodySizeCategory = _resolve_body_size_category_for_selection(
            raceDef,
            subraceDef
        );
        int bodySize = BodySizeContentRules.GetBodySizeForCategory(bodySizeCategory);
        if (bodySizeCategory == (StringName)"" || bodySize <= 0)
            return new GDictionary();

        int ageYears = _selected_age_years;
        if (ageYears <= 0)
            ageYears = _resolve_default_age_for_stage(ageProfile, ageStageRule.StageId);
        StringName versatilityPick = originDef?.AllowsAttributeChoice == true
            ? _selected_versatility_pick
            : new StringName("");

        return new GDictionary
        {
            ["race_id"] = raceDef.RaceId,
            ["subrace_id"] = subraceDef.SubraceId,
            ["origin_id"] = originDef?.OriginId ?? new StringName(""),
            ["age_years"] = ageYears,
            ["birth_at_world_step"] = 0,
            ["age_profile_id"] = ageProfile.ProfileId,
            ["natural_age_stage_id"] = ageStageRule.StageId,
            ["effective_age_stage_id"] = ageStageRule.StageId,
            ["effective_age_stage_source_type"] = new StringName(""),
            ["effective_age_stage_source_id"] = new StringName(""),
            ["body_size"] = bodySize,
            ["body_size_category"] = bodySizeCategory,
            ["versatility_pick"] = versatilityPick,
            ["active_stage_advancement_modifier_ids"] = new GArray(),
            ["bloodline_id"] = new StringName(""),
            ["bloodline_stage_id"] = new StringName(""),
            ["ascension_id"] = new StringName(""),
            ["ascension_stage_id"] = new StringName(""),
            ["ascension_started_at_world_step"] = -1,
            ["original_race_id_before_ascension"] = new StringName(""),
            ["biological_age_years"] = ageYears,
            ["astral_memory_years"] = 0,
        };
    }

    public string _build_race_preview_text(GDictionary identity_payload)
    {
        if (identity_payload == null || identity_payload.Count == 0)
            return "身份内容无效，无法继续建卡。";
        RaceDefinition raceDef = _get_selected_race_def();
        SubraceDefinition subraceDef = _get_selected_subrace_def();
        OriginDefinition originDef = _get_selected_origin_def();
        var lines = new List<string>
        {
            $"种族：{_identity_label(raceDef, _selected_race_id)}",
            $"亚种：{_identity_label(subraceDef, _selected_subrace_id)}",
            $"体型：{UiDisplayLabels.BodySize(DictString(identity_payload, "body_size_category", ""))}（{DictInt(identity_payload, "body_size", 0)}）",
        };
        if (originDef != null)
        {
            lines.Insert(2, $"出身：{_identity_label(originDef, _selected_origin_id)}");
            if (!string.IsNullOrWhiteSpace(originDef.Description))
                lines.Add(originDef.Description.Trim());
        }
        List<string> traitLines = _collect_trait_summary_lines(false);
        if (traitLines.Count > 0)
            lines.Add($"特性：{string.Join("；", traitLines)}");
        return string.Join("\n", lines);
    }

    public string _build_age_preview_text(GDictionary identity_payload)
    {
        if (identity_payload == null || identity_payload.Count == 0)
            return "年龄内容无效，无法继续建卡。";
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        AgeStageRuleDefinition ageStageRule = _get_age_stage_rule(
            ageProfile,
            _selected_age_stage_id
        );
        var lines = new List<string>
        {
            $"固定开局年龄：{DictInt(identity_payload, "age_years", 0)} 岁",
            $"自然阶段：{_identity_label(ageStageRule, _selected_age_stage_id)}",
            $"有效阶段：{_identity_label(ageStageRule, _selected_age_stage_id)}",
        };
        RacialGrowthProfileDefinition growthProfile = _get_selected_growth_profile();
        if (growthProfile != null)
        {
            int points = growthProfile.InitialPoints;
            RacialGrowthStageDefinition growthStage = RacialGrowthRules.ResolveStage(
                growthProfile,
                points
            );
            lines.Add($"种族成长度：G {points}/{growthProfile.Cap}");
            lines.Add($"成熟阶段：{_growth_stage_label(growthStage)}");
        }
        List<string> ageTraits = _collect_age_trait_summary_lines();
        if (ageTraits.Count > 0)
            lines.Add($"阶段特性：{string.Join("；", ageTraits)}");
        return string.Join("\n", lines);
    }

    public string _build_identity_options_text(GDictionary identity_payload)
    {
        if (identity_payload == null || identity_payload.Count == 0)
            return "身份内容无效，无法继续建卡。";
        RaceDefinition raceDef = _get_selected_race_def();
        SubraceDefinition subraceDef = _get_selected_subrace_def();
        OriginDefinition originDef = _get_selected_origin_def();
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        AgeStageRuleDefinition ageStageRule = _get_age_stage_rule(
            ageProfile,
            _selected_age_stage_id
        );
        var lines = new List<string>
        {
            $"姓名：{_player_name}",
            $"身份：{_identity_label(raceDef, _selected_race_id)} / {_identity_label(subraceDef, _selected_subrace_id)} / {_identity_label(ageStageRule, _selected_age_stage_id)}",
            $"体型：{UiDisplayLabels.BodySize(DictString(identity_payload, "body_size_category", ""))}（{DictInt(identity_payload, "body_size", 0)}）",
        };
        if (originDef != null)
            lines.Insert(2, $"出身：{_identity_label(originDef, _selected_origin_id)}");
        if (_selected_origin_allows_attribute_choice())
            lines.Add(
                $"适应属性：{_attribute_display_name(DictStringName(identity_payload, "versatility_pick"))} +1"
            );
        RacialGrowthProfileDefinition growthProfile = _get_selected_growth_profile();
        if (growthProfile != null)
        {
            int points = growthProfile.InitialPoints;
            lines.Add(
                $"种族成长：G {points}/{growthProfile.Cap} · {_growth_stage_label(RacialGrowthRules.ResolveStage(growthProfile, points))}"
            );
        }
        List<string> traitLines = _collect_trait_summary_lines(true);
        if (traitLines.Count > 0)
            lines.Add($"特性：{string.Join("；", traitLines)}");
        return string.Join("\n", lines);
    }

    public string _build_attribute_preview_text()
    {
        if (_rolled_attributes.Count == 0)
            return "属性：尚未掷骰";
        PartyMemberState previewMember = _build_attribute_preview_candidate();
        ProgressionIdentityCatalogData identityCatalog = GetIdentityCatalog();
        if (previewMember == null || identityCatalog == null)
            return "属性：当前身份无法生成有效预览。";
        CharacterCreationService.InitializeBirthHealth(previewMember, identityCatalog);
        var attributeService = new AttributeService();
        attributeService.SetupContext(
            CharacterCreationService.BuildCreationAttributeContext(
                previewMember,
                identityCatalog
            )
        );
        AttributeSnapshot previewSnapshot = attributeService.GetSnapshot();
        var lines = new List<string> { "属性预览：" };
        foreach (StringName attributeId in AttributeOrder)
        {
            int baseValue = RolledAttributeValue(attributeId);
            int finalValue = previewSnapshot.GetValue(attributeId);
            if (finalValue == baseValue)
                lines.Add($"{_attribute_display_name(attributeId)}：{baseValue}");
            else
                lines.Add(
                    $"{_attribute_display_name(attributeId)}：{baseValue} -> {finalValue} ({finalValue - baseValue:+0;-0;0})"
                );
        }
        lines.Add("");
        lines.Add($"生命上限：{previewSnapshot.GetValue(AttributeService.HP_MAX)}");
        lines.Add($"行动点：{previewSnapshot.GetValue(AttributeService.ACTION_POINTS)}");
        int moveCapacityBonus = previewSnapshot.GetValue(
            AttributeContentRules.MovePointCapacityBonus
        );
        int moveCapacity = Mathf.Max(
            BattleUnitState.DefaultMovePointsPerTurn + moveCapacityBonus,
            0
        );
        lines.Add(
            moveCapacityBonus == 0
                ? $"移动点容量：{moveCapacity}"
                : $"移动点容量：{moveCapacity}（{moveCapacityBonus:+0;-0;0}）"
        );
        return string.Join("\n", lines);
    }

    private PartyMemberState _build_attribute_preview_candidate()
    {
        ProgressionIdentityCatalogData catalog = GetIdentityCatalog();
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        RacialGrowthProfileDefinition growthProfile = _get_selected_growth_profile();
        if (catalog == null || ageProfile == null)
            return null;
        int age = Mathf.Max(_selected_age_years, 0);
        StringName naturalStageId = growthProfile != null
            ? RacialGrowthRules.ResolveNaturalAgeStage(ageProfile, age)
            : _selected_age_stage_id;
        AgeStageRuleDefinition ageStage = _get_age_stage_rule(ageProfile, naturalStageId);
        if (ageStage == null)
            return null;

        var member = new PartyMemberState
        {
            member_id = "creation_preview",
            progression = new UnitProgress { unit_id = "creation_preview" },
        };
        foreach (StringName attributeId in AttributeOrder)
        {
            member.progression.unit_base_attributes.SetAttributeValue(
                attributeId,
                RolledAttributeValue(attributeId)
            );
        }
        member.SetIdentity(_selected_race_id, _selected_subrace_id);
        member.SetAgeProjection(age, age, 0, 0);
        member.SetAgeStageProjection(ageProfile.ProfileId, ageStage.StageId, ageStage.StageId, "", "");
        if (growthProfile != null
            && !member.SetRacialGrowth(
                growthProfile.ProfileId,
                growthProfile.InitialPoints,
                0
            ))
            return null;
        member.SetOriginId(_selected_origin_id);
        member.SetVersatilityPick(
            _selected_origin_allows_attribute_choice() ? _selected_versatility_pick : new StringName("")
        );
        return member;
    }

    private List<string> _collect_trait_summary_lines(bool includeOptions)
    {
        var lines = new List<string>();
        RaceDefinition raceDef = _get_selected_race_def();
        SubraceDefinition subraceDef = _get_selected_subrace_def();
        OriginDefinition originDef = _get_selected_origin_def();
        if (raceDef != null)
        {
            foreach (string line in raceDef.RacialTraitSummary)
            {
                if (!string.IsNullOrEmpty(line))
                    lines.Add(line);
            }
        }
        if (subraceDef != null)
        {
            foreach (string line in subraceDef.RacialTraitSummary)
            {
                if (!string.IsNullOrEmpty(line))
                    lines.Add(line);
            }
        }
        if (originDef != null)
        {
            if (originDef.AllowsAttributeChoice)
            {
                if (!includeOptions)
                    lines.Add("出身属性：六项基础属性任选一项 +1");
            }
            else
            {
                foreach (AttributeModifierDefinition modifier in originDef.AttributeModifiers)
                {
                    if (modifier == null || !UnitBaseAttributes.IsBaseAttributeId(modifier.AttributeId))
                        continue;
                    int value = modifier.GetValueForRank(1);
                    if (value != 0)
                    {
                        lines.Add(
                            $"出身属性：{_attribute_display_name(modifier.AttributeId)} {value:+0;-0;0}"
                        );
                    }
                }
            }
            foreach (StringName traitId in originDef.TraitIds)
            {
                TraitDefinition traitDef = _get_trait_def(traitId);
                if (traitDef == null)
                    continue;
                string traitLine = string.IsNullOrWhiteSpace(traitDef.Description)
                    ? traitDef.DisplayName
                    : $"{traitDef.DisplayName}：{traitDef.Description}";
                if (!string.IsNullOrWhiteSpace(traitLine))
                    lines.Add(traitLine.Trim());
            }
        }
        lines.AddRange(_collect_age_trait_summary_lines());
        return lines;
    }

    private List<string> _collect_age_trait_summary_lines()
    {
        var lines = new List<string>();
        AgeProfileDefinition ageProfile = _get_selected_age_profile();
        AgeStageRuleDefinition ageStageRule = _get_age_stage_rule(
            ageProfile,
            _selected_age_stage_id
        );
        if (ageStageRule == null)
            return lines;
        foreach (string line in ageStageRule.TraitSummary)
        {
            if (!string.IsNullOrEmpty(line))
                lines.Add(line);
        }
        return lines;
    }

    private bool _selected_origin_allows_attribute_choice() =>
        _get_selected_origin_def()?.AllowsAttributeChoice == true;

    private static StringName _resolve_body_size_category_for_selection(
        RaceDefinition raceDef,
        SubraceDefinition subraceDef
    )
    {
        if (
            subraceDef != null
            && subraceDef.BodySizeCategoryOverride != (StringName)""
            && BodySizeContentRules.IsValidBodySizeCategory(
                subraceDef.BodySizeCategoryOverride
            )
        )
        {
            return subraceDef.BodySizeCategoryOverride;
        }
        if (
            raceDef != null
            && BodySizeContentRules.IsValidBodySizeCategory(raceDef.BodySizeCategory)
        )
            return raceDef.BodySizeCategory;
        return "";
    }

    private RaceDefinition _get_selected_race_def() => _get_race_def(_selected_race_id);

    private SubraceDefinition _get_selected_subrace_def() =>
        _get_subrace_def(_selected_subrace_id);

    private OriginDefinition _get_selected_origin_def() =>
        _get_origin_def(_selected_origin_id);

    private AgeProfileDefinition _get_selected_age_profile()
    {
        return RacialGrowthRules.ResolveAgeProfile(
            GetIdentityCatalog(),
            _selected_race_id,
            _selected_subrace_id
        );
    }

    private RacialGrowthProfileDefinition _get_selected_growth_profile() =>
        RacialGrowthRules.ResolveGrowthProfile(
            GetIdentityCatalog(),
            _selected_race_id,
            _selected_subrace_id
        );

    private static string _growth_stage_label(RacialGrowthStageDefinition stage) =>
        stage == null || string.IsNullOrWhiteSpace(stage.DisplayName)
            ? "未知阶段"
            : stage.DisplayName;

    private RaceDefinition _get_race_def(StringName raceId)
    {
        ProgressionIdentityCatalogData identityCatalog = GetIdentityCatalog();
        if (raceId == (StringName)"" || identityCatalog == null)
            return null;
        IReadOnlyDictionary<StringName, RaceDefinition> raceDefs =
            identityCatalog.RaceDefs;
        return raceDefs.TryGetValue(raceId, out RaceDefinition raceDef) ? raceDef : null;
    }

    private SubraceDefinition _get_subrace_def(StringName subraceId)
    {
        ProgressionIdentityCatalogData identityCatalog = GetIdentityCatalog();
        if (subraceId == (StringName)"" || identityCatalog == null)
            return null;
        IReadOnlyDictionary<StringName, SubraceDefinition> subraceDefs =
            identityCatalog.SubraceDefs;
        return subraceDefs.TryGetValue(subraceId, out SubraceDefinition subraceDef)
            ? subraceDef
            : null;
    }

    private OriginDefinition _get_origin_def(StringName originId)
    {
        ProgressionIdentityCatalogData identityCatalog = GetIdentityCatalog();
        if (originId == (StringName)"" || identityCatalog == null)
            return null;
        return identityCatalog.OriginDefs.TryGetValue(
            originId,
            out OriginDefinition originDef
        )
            ? originDef
            : null;
    }

    private TraitDefinition _get_trait_def(StringName traitId)
    {
        if (traitId == (StringName)"" || _contentCatalog == null)
            return null;
        IReadOnlyDictionary<StringName, TraitDefinition> traitDefs =
            _contentCatalog.GetTraitDefsTyped();
        return traitDefs.TryGetValue(traitId, out TraitDefinition traitDef) ? traitDef : null;
    }

    private ProgressionIdentityCatalogData GetIdentityCatalog() =>
        _contentCatalog?.GetProgressionIdentityCatalogTyped();

    private static AgeStageRuleDefinition _get_age_stage_rule(
        AgeProfileDefinition ageProfile,
        StringName stageId
    )
    {
        if (ageProfile == null || stageId == (StringName)"")
            return null;
        foreach (AgeStageRuleDefinition rule in ageProfile.StageRules)
        {
            if (rule != null && rule.StageId == stageId)
                return rule;
        }
        return null;
    }

    private static int _resolve_default_age_for_stage(
        AgeProfileDefinition ageProfile,
        StringName stageId
    )
    {
        if (ageProfile == null || stageId == (StringName)"")
            return 0;
        if (ageProfile.DefaultAgeByStage.TryGetValue(stageId, out int defaultAge))
            return defaultAge;
        if (stageId == (StringName)"child")
            return ageProfile.ChildAge;
        if (stageId == (StringName)"teen")
            return ageProfile.TeenAge;
        if (stageId == (StringName)"young_adult")
            return ageProfile.YoungAdultAge;
        if (stageId == (StringName)"adult")
            return ageProfile.AdultAge;
        if (stageId == (StringName)"middle_age")
            return ageProfile.MiddleAge;
        if (stageId == (StringName)"old")
            return ageProfile.OldAge;
        if (stageId == (StringName)"venerable")
            return ageProfile.VenerableAge;
        return ageProfile.AdultAge;
    }

    private static string _identity_label(object definition, StringName fallbackId)
    {
        if (definition is RaceDefinition raceDef && !string.IsNullOrEmpty(raceDef.DisplayName))
            return raceDef.DisplayName;
        if (
            definition is SubraceDefinition subraceDef
            && !string.IsNullOrEmpty(subraceDef.DisplayName)
        )
            return subraceDef.DisplayName;
        if (
            definition is OriginDefinition originDef
            && !string.IsNullOrEmpty(originDef.DisplayName)
        )
            return originDef.DisplayName;
        if (
            definition is AgeStageRuleDefinition ageStageRule
            && !string.IsNullOrEmpty(ageStageRule.DisplayName)
        )
            return UiDisplayLabels.AgeStage(ageStageRule.DisplayName);
        return fallbackId.ToString();
    }

    private static string _attribute_display_name(StringName attributeId)
    {
        return AttributeDisplayNames.TryGetValue(attributeId, out string displayName)
            ? displayName
            : attributeId.ToString();
    }

    public void _on_confirm_pressed()
    {
        if (_rerolling || _rolled_attributes.Count == 0)
            return;
        GDictionary identityPayload = _build_selected_identity_payload();
        if (identityPayload.Count == 0)
        {
            GameLog.Warning(
                "CharacterCreationWindow: identity payload is invalid; confirmation blocked.",
                "ui.char_create.invalid_identity",
                "ui"
            );
            return;
        }

        var payload = new GDictionary
        {
            ["display_name"] = _player_name,
            ["reroll_count"] = _reroll_count,
            ["strength"] = RolledAttributeValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Strength)),
            ["agility"] = RolledAttributeValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Agility)),
            ["constitution"] = RolledAttributeValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Constitution)),
            ["perception"] = RolledAttributeValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Perception)),
            ["intelligence"] = RolledAttributeValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Intelligence)),
            ["willpower"] = RolledAttributeValue(UnitBaseAttributes.ToStringName(UnitBaseAttributeKind.Willpower)),
        };
        foreach (var key in identityPayload.Keys)
            payload[key] = identityPayload[key];
        HideWindow();
        EmitSignal(SignalName.character_confirmed, payload);
    }

    public void _cancel()
    {
        if (_rerolling)
        {
            _stop_requested = true;
            return;
        }
        HideWindow();
        EmitSignal(SignalName.cancelled);
    }

    private static bool AttributeContains(StringName attributeId)
    {
        foreach (StringName knownAttributeId in AttributeOrder)
        {
            if (knownAttributeId == attributeId)
                return true;
        }
        return false;
    }

    private static StringName DictStringName(GDictionary data, string key)
    {
        if (data == null || !data.ContainsKey(key))
            return "";
        return ProgressionDataUtils.to_string_name(data[key]);
    }

    private static int DictInt(GDictionary data, string key, int defaultValue)
    {
        if (data == null || !data.ContainsKey(key))
            return defaultValue;
        return data[key].AsInt32();
    }

    private static int DictInt(GDictionary data, StringName key, int defaultValue)
    {
        if (data == null || !data.ContainsKey(key))
            return defaultValue;
        return data[key].AsInt32();
    }

    private static string DictString(GDictionary data, string key, string defaultValue)
    {
        if (data == null || !data.ContainsKey(key))
            return defaultValue;
        return data[key].AsString();
    }

}

internal static class CharacterCreationWindowNodeExtensions
{
    public static VBoxContainer WithSeparation(this VBoxContainer container, int separation)
    {
        container.AddThemeConstantOverride("separation", separation);
        return container;
    }
}
