using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed class BattleRangedAugmentSelectionStageHandler : IBattleSelectionStageHandler
{
    private readonly GameRuntimeBattleSelection _selection;

    internal BattleRangedAugmentSelectionStageHandler(GameRuntimeBattleSelection selection)
    {
        _selection = selection;
    }

    public bool CanHandle(GameRuntimeBattleSelectionStage stage) =>
        stage == GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor
        || stage == GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets;

    public bool TryCancelStage()
    {
        if (_selection.GetSelectedSkillId() == "")
            return false;
        _selection.ClearBattleSkillTargetSelection();
        if (_selection.IsBattleActive())
            _selection.RefreshBattleSelectionState();
        return true;
    }

    public BattleRefreshMode HandleClick(BattleUnitState activeUnit, Vector2I targetCoord)
    {
        return _selection.GetSelectionStage()
            == GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor
            ? HandleAnchorClick(activeUnit, targetCoord)
            : HandleScatterTargetClick(activeUnit, targetCoord);
    }

    public BattleCommand BuildPreviewCommand(BattleUnitState activeUnit, Vector2I coord)
    {
        BattleCommand command = BuildQueuedSelectedSkillCommand(activeUnit);
        if (command == null || !HasSelectedAugment())
            return command;

        BattleUnitState hoveredUnit = _selection.GetRuntimeUnitAtCoord(coord);
        StringName anchorId = GetAnchorUnitId();
        bool choosingAnchor =
            _selection.GetSelectionStage()
            == GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor;
        if (choosingAnchor)
        {
            // The original target set is already fixed. Hover only chooses its
            // augment anchor, without adding another target to the base skill.
            BattlePreview basePreview = _selection.PreviewBattleCommand(command);
            if (
                hoveredUnit == null
                || basePreview?.allowed != true
                || !basePreview.ContainsTargetUnitId(hoveredUnit.unit_id)
            )
            {
                return null;
            }
            anchorId = hoveredUnit.unit_id;
        }
        else if (anchorId == "")
        {
            anchorId = command.target_unit_id;
        }

        var additionalTargets = new List<StringName>(GetTargetUnitIds());
        if (
            !choosingAnchor
            && hoveredUnit != null
            && !additionalTargets.Contains(hoveredUnit.unit_id)
        )
        {
            BattleEquipmentRangedAugmentSelectionSnapshot selection = GetSelection();
            int limit = Math.Min(Math.Max(selection.Option?.AdditionalTargetLimit ?? 0, 0), 2);
            if (
                additionalTargets.Count < limit
                && _selection.ActivePort?.CanSelectEquipmentRangedScatterAdditionalTarget(
                    activeUnit,
                    _selection.GetBattleUnitById(anchorId),
                    hoveredUnit,
                    additionalTargets,
                    selection.Option.ScatterRadius
                ) == true
            )
            {
                additionalTargets.Add(hoveredUnit.unit_id);
            }
        }
        ApplyAugment(command, anchorId, additionalTargets);
        return command;
    }

    public List<Vector2I> CollectValidTargetCoords(BattleUnitState activeUnit)
    {
        return _selection.GetSelectionStage()
            == GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor
            ? CollectAnchorCoords(activeUnit)
            : CollectScatterTargetCoords(activeUnit);
    }

    internal void ApplyPreviewAugmentForBaseStage(BattleCommand command)
    {
        if (command == null || !HasSelectedAugment())
            return;
        StringName anchorId = GetAnchorUnitId();
        if (anchorId == "")
            anchorId = command.target_unit_id;
        ApplyAugment(command, anchorId, GetTargetUnitIds());
    }

    internal BattleEquipmentRangedAugmentSelectionSnapshot GetSelection()
    {
        BattleUnitState activeUnit = _selection.GetManualActiveUnit();
        SkillDefinition skill = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        if (activeUnit == null || skill == null)
            return BattleEquipmentRangedAugmentSelectionSnapshot.Empty;
        CombatCastVariantDefinition variant = _selection.GetSelectedBattleSkillVariant(activeUnit);
        using var rules = new BattleSkillResolutionRules();
        IReadOnlyList<CombatEffectDefinition> effects =
            rules.CollectUnitSkillEffectDefinitions(skill, variant, activeUnit);
        BattleUnitState anchor = _selection.GetBattleUnitById(GetAnchorUnitId());
        IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot> options =
            _selection.ActivePort?.QueryEquipmentRangedAugmentOptions(
                activeUnit,
                skill,
                effects,
                anchor
            ) ?? Array.Empty<BattleEquipmentRangedAugmentOptionSnapshot>();
        StringName selectedModifierId = GetModifierId();
        BattleEquipmentRangedAugmentOptionSnapshot option = null;
        foreach (BattleEquipmentRangedAugmentOptionSnapshot candidate in options)
        {
            if (candidate == null || candidate.ModifierId == "")
                continue;
            option ??= candidate;
            if (selectedModifierId != "" && candidate.ModifierId == selectedModifierId)
            {
                option = candidate;
                break;
            }
        }
        if (
            selectedModifierId != ""
            && (option == null || option.ModifierId != selectedModifierId || !option.Available)
        )
        {
            ClearSelection();
        }
        return option == null
            ? BattleEquipmentRangedAugmentSelectionSnapshot.Empty
            : new BattleEquipmentRangedAugmentSelectionSnapshot(
                option,
                GetMode(),
                anchor?.unit_id ?? new StringName(""),
                anchor?.display_name ?? "",
                new List<StringName>(GetTargetUnitIds()),
                _selection.GetSelectionStage()
            );
    }

    internal void SetMode(BattleEquipmentRangedAugmentMode mode)
    {
        bool hadPendingAugmentSelection = CanHandle(_selection.GetSelectionStage());
        if (mode == BattleEquipmentRangedAugmentMode.None)
        {
            ClearSelection();
            if (hadPendingAugmentSelection)
                _selection.ClearBattleSkillTargetSelection();
            _selection.RefreshBattleSelectionState();
            return;
        }
        BattleEquipmentRangedAugmentSelectionSnapshot selection = GetSelection();
        if (selection.Option == null || !selection.Option.Available)
        {
            _selection.UpdateStatus(
                selection.Option?.UnavailableReason ?? "当前射击不能发动月神齐射。"
            );
            _selection.RefreshBattleSelectionState();
            return;
        }
        if (
            (selection.Option.IsBurst && mode != BattleEquipmentRangedAugmentMode.Burst)
            || (
                !selection.Option.IsBurst
                && mode != BattleEquipmentRangedAugmentMode.Focus
                && mode != BattleEquipmentRangedAugmentMode.Scatter
            )
        )
        {
            return;
        }
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentModifierId(
            selection.Option.ModifierId
        );
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentMode(mode);
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentAnchorUnitId("");
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentTargetUnitIds(
            Array.Empty<StringName>()
        );
        _selection.ActivePort?.SetQueuedSourceRetreatDirection(Vector2I.Zero);
        _selection.ActivePort?.SetQueuedForcedMoveDestinationCoord(new Vector2I(-1, -1));
        if (hadPendingAugmentSelection)
            _selection.ClearBattleSkillTargetSelection();
        else
            _selection.SetSelectionStage(GameRuntimeBattleSelectionStage.Target);
        _selection.RefreshBattleSelectionState();
        _selection.UpdateStatus(
            mode == BattleEquipmentRangedAugmentMode.Burst
                ? "俯击已准备，请选择本次射击目标。"
                : mode == BattleEquipmentRangedAugmentMode.Focus
                    ? "月神齐射已设为集火，请选择本次射击目标。"
                    : "月神齐射已设为散射，请先选择本次射击目标。"
        );
    }

    internal BattleRefreshMode ConfirmScatter()
    {
        BattleUnitState activeUnit = _selection.GetManualActiveUnit();
        if (
            activeUnit == null
            || GetMode() != BattleEquipmentRangedAugmentMode.Scatter
            || GetAnchorUnitId() == ""
        )
        {
            _selection.UpdateStatus("请先选择散射的原攻击目标。");
            return BattleRefreshMode.Overlay;
        }
        BattleCommand command = BuildQueuedSelectedSkillCommand(activeUnit);
        if (command == null)
        {
            _selection.UpdateStatus("当前射击选择已经失效，请重新选择目标。");
            return BattleRefreshMode.Error;
        }
        ApplyAugment(command);
        BattlePreview preview = _selection.PreviewBattleCommand(command);
        if (preview?.allowed == true)
            return _selection.IssueBattleCommand(command);
        _selection.RefreshBattleSelectionState();
        _selection.UpdateStatus(
            preview != null && preview.LogLinesTyped.Count > 0
                ? preview.LogLinesTyped[^1]
                : "当前散射目标组合无效。"
        );
        return BattleRefreshMode.Error;
    }

    internal bool HasSelectedAugment() =>
        GetModifierId() != "" && GetMode() != BattleEquipmentRangedAugmentMode.None;

    internal void PrepareAnchor(BattleUnitState targetUnit)
    {
        if (!HasSelectedAugment() || targetUnit == null)
            return;
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentAnchorUnitId(targetUnit.unit_id);
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentTargetUnitIds(
            Array.Empty<StringName>()
        );
    }

    internal void ApplyAugment(BattleCommand command) =>
        ApplyAugment(command, GetAnchorUnitId(), GetTargetUnitIds());

    internal void ApplyAugment(
        BattleCommand command,
        StringName anchorUnitId,
        IEnumerable<StringName> additionalTargetIds
    )
    {
        if (command == null || !HasSelectedAugment())
            return;
        if (anchorUnitId == "")
            return;
        command.target_unit_id = anchorUnitId;
        command.SetEquipmentRangedAugment(GetModifierId(), GetMode(), additionalTargetIds);
    }

    internal void ClearSelection()
    {
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentModifierId("");
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.None
        );
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentAnchorUnitId("");
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentTargetUnitIds(
            Array.Empty<StringName>()
        );
        _selection.ActivePort?.SetQueuedSourceRetreatDirection(Vector2I.Zero);
        _selection.ActivePort?.SetQueuedForcedMoveDestinationCoord(new Vector2I(-1, -1));
        if (CanHandle(_selection.GetSelectionStage()))
        {
            _selection.SetSelectionStage(GameRuntimeBattleSelectionStage.Target);
        }
    }

    private StringName GetModifierId() =>
        _selection.ActivePort?.GetSelectedEquipmentRangedAugmentModifierId() ?? new StringName("");

    private BattleEquipmentRangedAugmentMode GetMode() =>
        _selection.ActivePort?.GetSelectedEquipmentRangedAugmentMode()
        ?? BattleEquipmentRangedAugmentMode.None;

    private StringName GetAnchorUnitId() =>
        _selection.ActivePort?.GetSelectedEquipmentRangedAugmentAnchorUnitId()
        ?? new StringName("");

    private IReadOnlyList<StringName> GetTargetUnitIds() =>
        _selection.ActivePort?.GetSelectedEquipmentRangedAugmentTargetUnitIds()
        ?? Array.Empty<StringName>();

    private BattleRefreshMode HandleAnchorClick(
        BattleUnitState activeUnit,
        Vector2I selectedCoord
    )
    {
        BattleUnitState anchor = _selection.GetRuntimeUnitAtCoord(selectedCoord);
        BattleCommand command = BuildQueuedSelectedSkillCommand(activeUnit);
        BattlePreview basePreview = _selection.PreviewBattleCommand(command);
        if (
            anchor == null
            || basePreview?.allowed != true
            || !basePreview.ContainsTargetUnitId(anchor.unit_id)
        )
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("请选择本次原技能已覆盖的合法敌人作为齐射锚点。");
            return BattleRefreshMode.Overlay;
        }

        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentAnchorUnitId(anchor.unit_id);
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentTargetUnitIds(
            Array.Empty<StringName>()
        );
        if (GetMode() == BattleEquipmentRangedAugmentMode.Scatter)
        {
            _selection.SetSelectionStage(
                GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets
            );
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                $"散射锚点：{anchor.display_name}。请点选至多两名次目标，再点击确认散射。"
            );
            return BattleRefreshMode.Overlay;
        }

        ApplyAugment(command);
        BattlePreview preview = _selection.PreviewBattleCommand(command);
        if (preview?.allowed == true)
            return _selection.IssueBattleCommand(command);
        _selection.RefreshBattleSelectionState();
        _selection.UpdateStatus(
            preview != null && preview.LogLinesTyped.Count > 0
                ? preview.LogLinesTyped[^1]
                : "当前集火锚点无效。"
        );
        return BattleRefreshMode.Error;
    }

    private BattleRefreshMode HandleScatterTargetClick(
        BattleUnitState activeUnit,
        Vector2I selectedCoord
    )
    {
        BattleUnitState anchor = _selection.GetBattleUnitById(GetAnchorUnitId());
        BattleUnitState candidate = _selection.GetRuntimeUnitAtCoord(selectedCoord);
        if (activeUnit == null || anchor == null || candidate == null)
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("请选择散射锚点附近的合法敌人。");
            return BattleRefreshMode.Overlay;
        }
        if (candidate.unit_id == anchor.unit_id)
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("原攻击目标已作为散射锚点，无需重复选择。");
            return BattleRefreshMode.Overlay;
        }

        var selectedIds = new List<StringName>(GetTargetUnitIds());
        if (selectedIds.Remove(candidate.unit_id))
        {
            _selection.ActivePort?.SetSelectedEquipmentRangedAugmentTargetUnitIds(selectedIds);
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus($"已取消散射次目标：{candidate.display_name}。");
            return BattleRefreshMode.Overlay;
        }

        BattleEquipmentRangedAugmentSelectionSnapshot selection = GetSelection();
        int limit = Math.Min(Math.Max(selection.Option?.AdditionalTargetLimit ?? 0, 0), 2);
        if (selectedIds.Count >= limit)
        {
            _selection.UpdateStatus($"散射最多选择 {limit} 名次目标；点击已选目标可取消。");
            return BattleRefreshMode.Overlay;
        }
        if (
            _selection.ActivePort?.CanSelectEquipmentRangedScatterAdditionalTarget(
                activeUnit,
                anchor,
                candidate,
                selectedIds,
                selection.Option.ScatterRadius
            ) != true
        )
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("该单位不在散射的合法范围或可知范围内。");
            return BattleRefreshMode.Overlay;
        }

        selectedIds.Add(candidate.unit_id);
        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentTargetUnitIds(selectedIds);
        _selection.RefreshBattleSelectionState();
        _selection.UpdateStatus(
            $"已选择散射次目标 {selectedIds.Count} / {limit}：{candidate.display_name}。"
        );
        return BattleRefreshMode.Overlay;
    }

    private BattleCommand BuildQueuedSelectedSkillCommand(BattleUnitState activeUnit)
    {
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (activeUnit == null || combatProfile == null)
            return null;

        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        BattleTargetSelectionMode selectionMode =
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit);
        BattleTargetMode targetMode = castVariant?.TargetModeKind
            ?? combatProfile.TargetModeKind;
        BattleCommand command;
        if (selectionMode == BattleTargetSelectionMode.MultiUnit)
        {
            IReadOnlyList<StringName> targetUnitIds = _selection.GetTargetUnitIdsStateTyped();
            if (targetUnitIds.Count == 0)
                return null;
            command = _selection.BuildSelectedSkillCommandBase(
                activeUnit,
                _selection.GetSelectedSkillVariantId()
            );
            command.target_unit_ids = GameRuntimeBattleSelection.DuplicateStringNameArray(
                targetUnitIds
            );
            BattleUnitState firstTarget = _selection.GetBattleUnitById(targetUnitIds[0]);
            if (firstTarget != null)
                command.target_coord = firstTarget.GetAnchorCoord();
        }
        else if (targetMode == BattleTargetMode.Ground)
        {
            IReadOnlyList<Vector2I> targetCoords = _selection.GetTargetCoordsStateTyped();
            if (targetCoords.Count == 0)
                return null;
            command = _selection.BuildSelectedSkillCommandBase(
                activeUnit,
                castVariant?.VariantId ?? _selection.GetSelectedSkillVariantId()
            );
            command.target_coords = GameRuntimeBattleSelection.DuplicateVector2IArray(
                targetCoords
            );
            command.target_coord = targetCoords[^1];
        }
        else
        {
            BattleUnitState target = _selection.GetBattleUnitById(GetAnchorUnitId());
            command = _selection.TargetHandler.BuildSelectedSkillCommand(activeUnit, target);
            if (command == null)
                return null;
        }

        Vector2I sourceRetreatDirection =
            _selection.ActivePort?.GetQueuedSourceRetreatDirection() ?? Vector2I.Zero;
        if (sourceRetreatDirection != Vector2I.Zero)
            command.source_retreat_direction = sourceRetreatDirection;
        Vector2I forcedMoveDestination =
            _selection.ActivePort?.GetQueuedForcedMoveDestinationCoord() ?? new Vector2I(-1, -1);
        if (forcedMoveDestination != new Vector2I(-1, -1))
            command.forced_move_destination_coord = forcedMoveDestination;
        return command;
    }

    private List<Vector2I> CollectAnchorCoords(BattleUnitState activeUnit)
    {
        var result = new HashSet<Vector2I>();
        BattleCommand command = BuildQueuedSelectedSkillCommand(activeUnit);
        BattlePreview preview = _selection.PreviewBattleCommand(command);
        if (preview?.allowed != true)
            return new List<Vector2I>();
        foreach (StringName targetUnitId in preview.TargetUnitIdsTyped)
        {
            BattleUnitState target = _selection.GetBattleUnitById(targetUnitId);
            if (target == null)
                continue;
            foreach (Vector2I coord in target.GetOccupiedCoordsReadViewTyped())
                result.Add(coord);
        }
        return GameRuntimeBattleSelection.SortCoordsTyped(result);
    }

    private List<Vector2I> CollectScatterTargetCoords(BattleUnitState activeUnit)
    {
        var result = new HashSet<Vector2I>();
        BattleState state = _selection.GetBattleState();
        BattleUnitState anchor = _selection.GetBattleUnitById(GetAnchorUnitId());
        if (state == null || activeUnit == null || anchor == null)
            return new List<Vector2I>();
        IReadOnlyList<StringName> selectedIds = GetTargetUnitIds();
        int radius = GetSelection().Option?.ScatterRadius ?? 0;
        BattleGridService grid = _selection.GetBattleGridService();
        foreach (BattleUnitState candidate in state.GetUnitsTyped())
        {
            if (
                candidate == null
                || candidate.unit_id == anchor.unit_id
                || !BattleObservationRules.CanTarget(state, grid, activeUnit, candidate)
            )
                continue;
            bool selected = selectedIds.Contains(candidate.unit_id);
            if (
                !selected
                && _selection.ActivePort?.CanSelectEquipmentRangedScatterAdditionalTarget(
                    activeUnit,
                    anchor,
                    candidate,
                    selectedIds,
                    radius
                ) != true
            )
            {
                continue;
            }
            foreach (Vector2I coord in candidate.GetOccupiedCoordsReadViewTyped())
                result.Add(coord);
        }
        return GameRuntimeBattleSelection.SortCoordsTyped(result);
    }
}
