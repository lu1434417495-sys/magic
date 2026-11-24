using System;
using System.Collections.Generic;
using Godot;

internal sealed class BattleTargetSelectionStageHandler : IBattleSelectionStageHandler
{
    private static readonly StringName StatusBlackStarBrandElite = "black_star_brand_elite";
    private static readonly StringName EnemyFilter = "enemy";
    private static readonly StringName BasicSkillTag = "basic";
    private static readonly StringName InnateLearnSource = "innate";
    private static readonly StringName EquipmentSkillTag = "equipment";
    private readonly GameRuntimeBattleSelection _selection;
    private readonly BattleTargetCollectionService _targetCollectionService = new();
    private readonly Dictionary<StringName, CombatCastVariantDefinition> _implicitGroundCastVariantsBySkillId =
        new();

    internal BattleTargetSelectionStageHandler(GameRuntimeBattleSelection selection)
    {
        _selection = selection;
    }

    internal void ClearCachedVariants() => _implicitGroundCastVariantsBySkillId.Clear();

    public bool CanHandle(GameRuntimeBattleSelectionStage stage) =>
        stage == GameRuntimeBattleSelectionStage.Target;

    public bool TryCancelStage() => false;

    public BattleRefreshMode HandleClick(BattleUnitState activeUnit, Vector2I targetCoord)
    {
        if (IsSelectedGroundSkillReady(activeUnit))
        {
            return HandleSelectedGroundSkillClick(activeUnit, targetCoord);
        }

        BattleUnitState targetUnit = _selection.GetRuntimeUnitAtCoord(targetCoord);
        if (targetUnit != null)
        {
            BattleRefreshMode selectedSkillResult = HandleSelectedUnitSkillClick(
                activeUnit,
                targetUnit
            );
            if (selectedSkillResult != BattleRefreshMode.None)
            {
                return selectedSkillResult;
            }

            BattleCommand selectedSkillCommand = BuildSelectedSkillCommand(activeUnit, targetUnit);
            if (selectedSkillCommand != null)
            {
                return _selection.IssueBattleCommand(selectedSkillCommand);
            }
        }
        else if (
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit)
            == BattleTargetSelectionMode.MultiUnit
        )
        {
            SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(
                activeUnit
            );
            CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
            if (combatProfile != null)
            {
                int minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
                if (_selection.GetTargetUnitIdsStateTyped().Count >= minTargetCount)
                {
                    return IssueSelectedMultiUnitSkill(activeUnit, skillDefinition);
                }
            }
        }

        BattleCommand interactionCommand = BuildObjectiveInteractionCommand(
            activeUnit,
            targetCoord,
            targetUnit
        );
        if (interactionCommand != null)
        {
            BattlePreview interactionPreview = _selection.PreviewBattleCommand(interactionCommand);
            if (interactionPreview?.allowed == true)
                return _selection.IssueBattleCommand(interactionCommand);
        }

        if (targetUnit != null && _selection.GetSelectedSkillId() == "")
        {
            BattleCommand autoSkillCommand = BuildSkillCommand(activeUnit, targetUnit);
            if (autoSkillCommand != null)
            {
                return _selection.IssueBattleCommand(autoSkillCommand);
            }
            if (targetUnit.IsAlive() && targetUnit.faction_id != activeUnit.faction_id)
            {
                _selection.SetBattleSelectedCoord(targetCoord);
                _selection.RefreshBattleSelectionState();
                _selection.UpdateStatus("请先选择技能或靠近目标进行普通攻击。");
                return BattleRefreshMode.Overlay;
            }
        }

        if (activeUnit.OccupiesCoord(targetCoord))
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("已选中当前行动单位。");
            return BattleRefreshMode.Overlay;
        }

        var moveCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.Move,
            unit_id = activeUnit.unit_id,
            target_coord = targetCoord,
        };
        BattlePreview preview = _selection.PreviewBattleCommand(moveCommand);
        if (preview != null && preview.allowed)
        {
            return _selection.IssueBattleCommand(moveCommand);
        }

        _selection.RefreshBattleSelectionState();
        if (preview != null && preview.LogLinesTyped.Count > 0)
        {
            _selection.UpdateStatus(preview.LogLinesTyped[preview.LogLinesTyped.Count - 1]);
        }
        else
        {
            _selection.UpdateStatus($"已选中战斗格 {_selection.FormatCoord(targetCoord)}。");
        }
        return BattleRefreshMode.Overlay;
    }

    public BattleCommand BuildPreviewCommand(BattleUnitState activeUnit, Vector2I coord)
    {
        BattleCommand command = _selection.BuildSelectedSkillPreviewCommandBase(activeUnit, coord);
        if (command == null)
            return null;

        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        BattleTargetSelectionMode selectionMode =
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit);
        if (selectionMode == BattleTargetSelectionMode.NearbyUnits)
        {
            command.target_coord = activeUnit.GetAnchorCoord();
            command.target_unit_ids = new StringNameList();
            return command;
        }
        if (selectionMode == BattleTargetSelectionMode.MultiUnit)
        {
            return BuildSelectedMultiUnitPreviewCommand(
                command,
                activeUnit,
                skillDefinition,
                coord
            );
        }

        BattleTargetMode targetMode = castVariant?.TargetModeKind
            ?? combatProfile.TargetModeKind;
        if (targetMode == BattleTargetMode.Ground)
        {
            return BuildSelectedGroundPreviewCommand(command, castVariant, coord);
        }

        BattleUnitState targetUnit = _selection.GetRuntimeUnitAtCoord(coord);
        if (
            targetUnit == null
            && (
                selectionMode == BattleTargetSelectionMode.Self
                || combatProfile.TargetTeamFilter == GameRuntimeBattleSelection.SelfSelectionMode
            )
        )
        {
            targetUnit = activeUnit;
        }
        if (targetUnit == null)
            return null;

        command.target_unit_id = targetUnit.unit_id;
        command.target_coord = targetUnit.GetAnchorCoord();
        return command;
    }

    public List<Vector2I> CollectValidTargetCoords(BattleUnitState activeUnit)
    {
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            return new List<Vector2I>();
        }
        BattleTargetSelectionMode selectionMode =
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit);
        if (selectionMode == BattleTargetSelectionMode.NearbyUnits)
        {
            return new List<Vector2I>();
        }
        if (
            selectionMode == BattleTargetSelectionMode.MultiUnit
            || combatProfile.TargetModeKind == BattleTargetMode.Unit
        )
        {
            return CollectValidUnitSkillTargetCoords(
                activeUnit,
                skillDefinition,
                _selection.GetTargetUnitIdsStateTyped()
            );
        }
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        if (castVariant == null || castVariant.TargetModeKind != BattleTargetMode.Ground)
        {
            return new List<Vector2I>();
        }
        return CollectValidGroundSkillTargetCoords(activeUnit, skillDefinition, castVariant);
    }

    internal bool TryExecuteImmediateSkill(
        BattleUnitState activeUnit,
        BattleAvailableSkillEntry skillEntry,
        out BattleSelectionCommandResult result
    )
    {
        SkillDefinition skillDefinition = skillEntry?.SkillDefinition;
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            result = default;
            return false;
        }
        StringName skillId = skillEntry.EntryRef.SkillId;
        StringName skillEntryId = skillEntry.EntryRef.SkillEntryId;
        if (combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.RandomChain)
        {
            var chainCommand = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = activeUnit.unit_id,
                skill_entry_id = skillEntryId,
                skill_id = skillId,
                skill_variant_id = _selection.GetDefaultUnitSkillVariantId(
                    activeUnit,
                    skillDefinition
                ),
                target_unit_ids = new StringNameList(),
            };
            BattlePreview chainPreview = _selection.PreviewBattleCommand(chainCommand);
            if (chainPreview != null && chainPreview.allowed)
            {
                _selection.IssueBattleCommand(chainCommand);
                result = BattleSelectionCommandResult.Success();
                return true;
            }
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                chainPreview != null && chainPreview.LogLinesTyped.Count > 0
                    ? chainPreview.LogLinesTyped[chainPreview.LogLinesTyped.Count - 1]
                    : "无法执行连锁攻击。"
            );
            result = BattleSelectionCommandResult.Failure("无法执行连锁攻击。");
            return true;
        }
        if (combatProfile.TargetSelectionModeKind == BattleTargetSelectionMode.NearbyUnits)
        {
            var nearbyCommand = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = activeUnit.unit_id,
                skill_entry_id = skillEntryId,
                skill_id = skillId,
                skill_variant_id = _selection.GetDefaultUnitSkillVariantId(
                    activeUnit,
                    skillDefinition
                ),
                target_coord = activeUnit.GetAnchorCoord(),
                target_unit_ids = new StringNameList(),
            };
            BattlePreview nearbyPreview = _selection.PreviewBattleCommand(nearbyCommand);
            try
            {
                if (nearbyPreview != null && nearbyPreview.allowed)
                {
                    _selection.IssueBattleCommand(nearbyCommand);
                    result = BattleSelectionCommandResult.Success();
                    return true;
                }
                _selection.RefreshBattleSelectionState();
                string nearbyFailure =
                    nearbyPreview != null && nearbyPreview.LogLinesTyped.Count > 0
                        ? nearbyPreview.LogLinesTyped[nearbyPreview.LogLinesTyped.Count - 1]
                        : "范围内没有符合条件的单位目标。";
                _selection.UpdateStatus(nearbyFailure);
                result = BattleSelectionCommandResult.Failure(nearbyFailure);
                return true;
            }
            finally
            {
                BattleRuntimeModule.DisposeBattlePreview(nearbyPreview);
            }
        }
        result = default;
        return false;
    }

    internal BattleCommand BuildSkillCommand(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    )
    {
        if (activeUnit == null || targetUnit == null)
        {
            return null;
        }

        BattleSkillAvailabilityView availabilityView = _selection.BuildSkillAvailabilityView(
            activeUnit,
            BattleSkillAvailabilityConsumer.ManualSelection
        );
        foreach (BattleAvailableSkillEntry skillEntry in availabilityView.SkillEntries)
        {
            if (!IsDefaultBasicAttackEntry(skillEntry))
            {
                continue;
            }
            StringName skillId = skillEntry.EntryRef.SkillId;
            SkillDefinition skillDefinition = skillEntry.SkillDefinition;
            CombatSkillDefinition combatProfile = skillDefinition.CombatProfile;
            if (!string.IsNullOrEmpty(_selection.GetSkillCastBlockMessage(activeUnit, skillDefinition)))
            {
                continue;
            }
            if (_selection.DisplacementHandler.GetSourceRetreatEffect(activeUnit, skillDefinition) != null)
            {
                continue;
            }
            if (_selection.DisplacementHandler.GetAirbornePullEffect(activeUnit, skillDefinition) != null)
            {
                continue;
            }
            CombatCastVariantDefinition castVariant = GameRuntimeBattleSelection.GetCastVariant(
                combatProfile,
                _selection.GetDefaultUnitSkillVariantId(activeUnit, skillDefinition)
            );
            if (!CanSkillTargetUnit(activeUnit, targetUnit, skillDefinition, castVariant))
            {
                continue;
            }
            return new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = activeUnit.unit_id,
                skill_entry_id = skillEntry.EntryRef.SkillEntryId,
                skill_id = skillId,
                skill_variant_id = _selection.GetDefaultUnitSkillVariantId(
                    activeUnit,
                    skillDefinition
                ),
                windup_tier = 0,
                target_unit_id = targetUnit.unit_id,
                target_coord = targetUnit.GetAnchorCoord(),
            };
        }
        return null;
    }

    private static bool IsDefaultBasicAttackEntry(BattleAvailableSkillEntry skillEntry)
    {
        if (
            skillEntry == null
            || !skillEntry.IsSelectable
            || skillEntry.EntryRef.SourceKind != BattleSkillEntrySourceKind.KnownSkill
            || skillEntry.IsTemporaryPreparation
            || skillEntry.BattleResourceAction != null
        )
        {
            return false;
        }

        SkillDefinition skillDefinition = skillEntry.SkillDefinition;
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (
            combatProfile == null
            || combatProfile.TargetModeKind != BattleTargetMode.Unit
            || combatProfile.TargetSelectionModeKind != BattleTargetSelectionMode.SingleUnit
            || combatProfile.Windup != null
        )
        {
            return false;
        }

        int skillLevel = Math.Max(skillEntry.SkillLevel, 0);
        CombatSkillResourceCosts resourceCosts = combatProfile.GetEffectiveResourceCostValues(
            skillLevel
        );
        if (
            resourceCosts.CooldownTu > 0
            || resourceCosts.MpCost > 0
            || resourceCosts.AuraCost > 0
            || combatProfile.GetEffectiveCastingTimeTu(skillLevel) > 0
        )
        {
            return false;
        }

        bool hasBasicTag = false;
        foreach (StringName tag in skillDefinition.Tags)
        {
            if (tag == EquipmentSkillTag)
                return false;
            if (tag == BasicSkillTag)
                hasBasicTag = true;
        }

        if (hasBasicTag)
            return true;

        return skillDefinition.LearnSource == InnateLearnSource
            && skillDefinition.MaxLevel == 0
            && combatProfile.TargetFilterKind == BattleTargetFilter.Enemy;
    }

    internal BattleCommand BuildSelectedSkillCommand(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    )
    {
        if (
            activeUnit == null
            || targetUnit == null
            || _selection.GetSelectedSkillId() == ""
        )
        {
            return null;
        }

        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null || combatProfile.TargetModeKind != BattleTargetMode.Unit)
        {
            return null;
        }
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        if (!CanSkillTargetUnit(activeUnit, targetUnit, skillDefinition, castVariant))
        {
            return null;
        }
        BattleCommand command = _selection.BuildSelectedSkillCommandBase(
            activeUnit,
            _selection.GetSelectedSkillVariantId()
        );
        command.target_unit_id = targetUnit.unit_id;
        command.target_coord = targetUnit.GetAnchorCoord();
        return command;
    }

    internal string BuildMultiUnitTargetStatus(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int minTargetCount,
        int maxTargetCount
    )
    {
        int selectedCount = _selection.GetTargetUnitIdsStateTyped().Count;
        string title = skillDefinition?.DisplayName ?? "技能";
        bool allowRepeat =
            skillDefinition?.CombatProfile != null
            && skillDefinition.CombatProfile.AllowRepeatTarget;
        string cancelHint = allowRepeat ? "点击已选目标可追加" : "点击已选目标可取消";
        string costSuffix = BuildOrderedTargetSlotCostStatus(
            activeUnit,
            skillDefinition,
            selectedCount
        );
        if (selectedCount <= 0)
        {
            return $"已选择技能 {title}。左键逐个点选单位目标，{cancelHint}，Esc 清除选择。{costSuffix}";
        }
        if (selectedCount < minTargetCount)
        {
            return $"已选择 {title}，已选择 {selectedCount} / {minTargetCount} 个单位目标。继续点选，{cancelHint}，Esc 清除选择。{costSuffix}";
        }
        if (selectedCount < maxTargetCount)
        {
            return $"已选择 {title}，已选择 {selectedCount} / {maxTargetCount} 个单位目标。还可继续添加，{cancelHint}，Esc 清除选择。{costSuffix}";
        }
        string maxHint = allowRepeat ? "按 Esc 清除选择。" : "点击已选目标可取消，Esc 清除选择。";
        return $"已选择 {title}，已选择 {selectedCount} / {maxTargetCount} 个单位目标。已达到上限，{maxHint}{costSuffix}";
    }

    private BattleCommand BuildObjectiveInteractionCommand(
        BattleUnitState activeUnit,
        Vector2I targetCoord,
        BattleUnitState targetUnit
    )
    {
        if (activeUnit == null || _selection.GetSelectedSkillId() != "")
        {
            return null;
        }

        BattleObjectiveRuntimeState objective = _selection.GetBattleState()?.ObjectiveRuntimeState;
        if (
            objective is BattleRescueObjectiveRuntimeState rescueObjective
            && targetUnit != null
            && !rescueObjective.TargetSecured
            && rescueObjective.TargetUnitId == targetUnit.unit_id
        )
        {
            return new BattleCommand
            {
                CommandKind = BattleCommandKind.Interact,
                unit_id = activeUnit.unit_id,
                target_unit_id = targetUnit.unit_id,
                target_coord = targetUnit.GetAnchorCoord(),
            };
        }
        if (
            objective is BattleNodeOperationObjectiveRuntimeState nodeObjective
            && nodeObjective.TryGetNodeAtCoord(
                targetCoord,
                out BattleOperationNodeRuntimeState node
            )
            && !node.IsCompleted
        )
        {
            return new BattleCommand
            {
                CommandKind = BattleCommandKind.Interact,
                unit_id = activeUnit.unit_id,
                target_coord = targetCoord,
            };
        }
        return null;
    }

    private BattleCommand BuildSelectedMultiUnitPreviewCommand(
        BattleCommand command,
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        Vector2I coord
    )
    {
        if (command == null)
            return null;

        var targetUnitIds = new List<StringName>(_selection.GetTargetUnitIdsStateTyped());
        BattleUnitState hoveredUnit = _selection.GetRuntimeUnitAtCoord(coord);
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        if (
            hoveredUnit != null
            && !targetUnitIds.Contains(hoveredUnit.unit_id)
            && CanSkillTargetUnit(activeUnit, hoveredUnit, skillDefinition, castVariant)
        )
        {
            targetUnitIds.Add(hoveredUnit.unit_id);
        }
        if (targetUnitIds.Count == 0)
            return null;

        command.target_unit_ids = GameRuntimeBattleSelection.DuplicateStringNameArray(
            targetUnitIds
        );
        BattleUnitState firstTarget = _selection.GetBattleUnitById(targetUnitIds[0]);
        if (firstTarget != null)
        {
            command.target_coord = firstTarget.GetAnchorCoord();
        }
        return command;
    }

    private BattleCommand BuildSelectedGroundPreviewCommand(
        BattleCommand command,
        CombatCastVariantDefinition castVariant,
        Vector2I coord
    )
    {
        if (command == null || castVariant == null)
            return null;

        var targetCoords = new List<Vector2I>(_selection.GetTargetCoordsStateTyped());
        if (coord.X >= 0 && coord.Y >= 0 && !targetCoords.Contains(coord))
        {
            targetCoords.Add(coord);
        }

        int requiredCoordCount = Math.Max(castVariant.RequiredCoordCount, 1);
        if (targetCoords.Count > requiredCoordCount)
        {
            targetCoords = targetCoords.GetRange(
                targetCoords.Count - requiredCoordCount,
                requiredCoordCount
            );
        }
        if (targetCoords.Count == 0)
            return null;

        command.target_coords = GameRuntimeBattleSelection.DuplicateVector2IArray(targetCoords);
        command.target_coord = targetCoords[targetCoords.Count - 1];
        return command;
    }

    private bool IsSelectedGroundSkillReady(BattleUnitState activeUnit)
    {
        if (
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit)
            == BattleTargetSelectionMode.MultiUnit
        )
        {
            return false;
        }
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        return castVariant != null && castVariant.TargetModeKind == BattleTargetMode.Ground;
    }

    private BattleRefreshMode HandleSelectedGroundSkillClick(
        BattleUnitState activeUnit,
        Vector2I targetCoord
    )
    {
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        if (castVariant == null || skillDefinition == null)
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus("当前地面技能形态不可用。");
            return BattleRefreshMode.Overlay;
        }

        string blockReason = _selection.GetSkillCastBlockMessage(activeUnit, skillDefinition);
        if (!string.IsNullOrEmpty(blockReason))
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(blockReason);
            return BattleRefreshMode.Error;
        }

        int requiredCoordCount = Math.Max(castVariant.RequiredCoordCount, 1);
        List<Vector2I> queuedTargetCoords = _selection.GetTargetCoordsStateTyped();
        List<Vector2I> previousTargets = new(queuedTargetCoords);
        int existingIndex = queuedTargetCoords.IndexOf(targetCoord);
        if (existingIndex >= 0)
        {
            queuedTargetCoords.RemoveAt(existingIndex);
            _selection.SetTargetCoordsStateTyped(queuedTargetCoords);
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus($"已取消目标格 {_selection.FormatCoord(targetCoord)}。");
            return BattleRefreshMode.Overlay;
        }

        if (requiredCoordCount == 1)
        {
            _selection.SetTargetCoordsStateTyped(new[] { targetCoord });
        }
        else
        {
            if (queuedTargetCoords.Count >= requiredCoordCount)
            {
                _selection.UpdateStatus(
                    $"该技能形态最多选择 {requiredCoordCount} 个地格；点击已选地格可取消。"
                );
                return BattleRefreshMode.Overlay;
            }
            queuedTargetCoords.Add(targetCoord);
            _selection.SetTargetCoordsStateTyped(queuedTargetCoords);
        }

        List<Vector2I> resolvedTargetCoords = _selection.GetTargetCoordsStateTyped();
        if (resolvedTargetCoords.Count < requiredCoordCount)
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                $"{GameRuntimeBattleSelection.BuildSkillVariantDisplayName(skillDefinition, castVariant)}：已选择 {resolvedTargetCoords.Count} / {requiredCoordCount} 个地格。"
            );
            return BattleRefreshMode.Overlay;
        }

        BattleCommand skillCommand = _selection.BuildSelectedSkillCommandBase(
            activeUnit,
            castVariant.VariantId,
            includeWindupTier: false
        );
        skillCommand.target_coords = GameRuntimeBattleSelection.DuplicateVector2IArray(
            resolvedTargetCoords
        );
        skillCommand.target_coord = targetCoord;

        if (
            TryIssueOrEnterRangedAugmentAnchor(
                skillCommand,
                "射击范围已确定，请从本次合法目标中选择月神齐射锚点。",
                out BattleRefreshMode result,
                out BattlePreview preview
            )
        )
        {
            return result;
        }

        _selection.SetTargetCoordsStateTyped(
            requiredCoordCount > 1 ? previousTargets : Array.Empty<Vector2I>()
        );
        _selection.RefreshBattleSelectionState();
        if (preview != null && preview.LogLinesTyped.Count > 0)
        {
            _selection.UpdateStatus(preview.LogLinesTyped[preview.LogLinesTyped.Count - 1]);
        }
        else
        {
            _selection.UpdateStatus("当前地面技能目标无效。");
        }
        return BattleRefreshMode.Overlay;
    }

    private BattleRefreshMode HandleSelectedUnitSkillClick(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    )
    {
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            return BattleRefreshMode.None;
        }
        string blockReason = _selection.GetSkillCastBlockMessage(activeUnit, skillDefinition);
        if (!string.IsNullOrEmpty(blockReason))
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(blockReason);
            return BattleRefreshMode.Error;
        }

        BattleTargetSelectionMode selectionMode = combatProfile.TargetSelectionModeKind;
        if (selectionMode == BattleTargetSelectionMode.MultiUnit)
        {
            return ToggleSelectedMultiUnitSkillTarget(activeUnit, targetUnit, skillDefinition);
        }
        if (combatProfile.TargetModeKind != BattleTargetMode.Unit)
        {
            return BattleRefreshMode.None;
        }

        CombatEffectDefinition sourceRetreatEffect =
            _selection.DisplacementHandler.GetSourceRetreatEffect(activeUnit, skillDefinition);
        if (sourceRetreatEffect != null)
        {
            CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
                activeUnit
            );
            if (!CanSkillTargetUnit(activeUnit, targetUnit, skillDefinition, castVariant))
            {
                return BattleRefreshMode.None;
            }
            _selection.SetTargetUnitIdsStateTyped(new[] { targetUnit.unit_id });
            _selection.SetTargetCoordsStateTyped(new[] { targetUnit.GetAnchorCoord() });
            _selection.RangedAugmentHandler.PrepareAnchor(targetUnit);
            _selection.SetSelectionStage(GameRuntimeBattleSelectionStage.SourceRetreatDirection);
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                $"已选择 {targetUnit.display_name}，请选择一个远离目标的直线后撤方向。"
            );
            return BattleRefreshMode.Overlay;
        }

        CombatEffectDefinition airbornePullEffect =
            _selection.DisplacementHandler.GetAirbornePullEffect(activeUnit, skillDefinition);
        if (airbornePullEffect != null)
        {
            CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
                activeUnit
            );
            if (!CanSkillTargetUnit(activeUnit, targetUnit, skillDefinition, castVariant))
                return BattleRefreshMode.None;
            _selection.SetTargetUnitIdsStateTyped(new[] { targetUnit.unit_id });
            _selection.SetTargetCoordsStateTyped(new[] { targetUnit.GetAnchorCoord() });
            _selection.RangedAugmentHandler.PrepareAnchor(targetUnit);
            _selection.SetSelectionStage(GameRuntimeBattleSelectionStage.ForcedMoveDestination);
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                $"已选择 {targetUnit.display_name}，请选择一次最终牵引落点。"
            );
            return BattleRefreshMode.Overlay;
        }

        BattleCommand skillCommand = BuildSelectedSkillCommand(activeUnit, targetUnit);
        if (skillCommand == null)
            return BattleRefreshMode.None;
        if (!_selection.RangedAugmentHandler.HasSelectedAugment())
            return _selection.IssueBattleCommand(skillCommand);

        _selection.ActivePort?.SetSelectedEquipmentRangedAugmentAnchorUnitId(targetUnit.unit_id);
        if (
            (_selection.ActivePort?.GetSelectedEquipmentRangedAugmentMode()
                ?? BattleEquipmentRangedAugmentMode.None)
            == BattleEquipmentRangedAugmentMode.Scatter
        )
        {
            BattlePreview basePreview = _selection.PreviewBattleCommand(skillCommand);
            if (basePreview?.allowed != true)
                return BattleRefreshMode.None;
            _selection.SetSelectionStage(
                GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets
            );
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                $"散射锚点：{targetUnit.display_name}。请点选至多两名次目标，再点击确认散射。"
            );
            return BattleRefreshMode.Overlay;
        }
        _selection.RangedAugmentHandler.ApplyAugment(skillCommand);
        return _selection.IssueBattleCommand(skillCommand);
    }

    private BattleRefreshMode ToggleSelectedMultiUnitSkillTarget(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (activeUnit == null || combatProfile == null)
        {
            return BattleRefreshMode.Overlay;
        }
        string blockReason = _selection.GetSkillCastBlockMessage(activeUnit, skillDefinition);
        if (!string.IsNullOrEmpty(blockReason))
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(blockReason);
            return BattleRefreshMode.Overlay;
        }

        int minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
        SkillEffectiveCombatDefinition effectiveProfile = _selection.GetEffectiveCombatProfileForUnit(
            activeUnit,
            skillDefinition
        );
        int maxTargetCount = Math.Max(effectiveProfile.MaxTargetCount, minTargetCount);
        List<StringName> queuedTargetUnitIds = _selection.GetTargetUnitIdsStateTyped();
        if (targetUnit == null)
        {
            if (queuedTargetUnitIds.Count >= minTargetCount)
            {
                return IssueSelectedMultiUnitSkill(activeUnit, skillDefinition);
            }
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                BuildMultiUnitTargetStatus(
                    activeUnit,
                    skillDefinition,
                    minTargetCount,
                    maxTargetCount
                )
            );
            return BattleRefreshMode.Overlay;
        }

        StringName targetUnitId = targetUnit.unit_id;
        int existingIndex = queuedTargetUnitIds.IndexOf(targetUnitId);
        bool allowRepeat = combatProfile.AllowRepeatTarget;
        int maxHitsPerTarget = Math.Max(combatProfile.MaxHitsPerTarget, 0);
        int existingCount = 0;
        foreach (StringName queuedId in queuedTargetUnitIds)
        {
            if (queuedId == targetUnitId)
            {
                existingCount += 1;
            }
        }

        if (existingIndex >= 0 && !allowRepeat)
        {
            queuedTargetUnitIds.RemoveAt(existingIndex);
            _selection.SetTargetUnitIdsStateTyped(queuedTargetUnitIds);
            RefreshSelectedUnitTargetCoordsFromQueue();
            SyncMultiUnitConfirmFocus(activeUnit, minTargetCount, maxTargetCount);
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                BuildMultiUnitTargetStatus(
                    activeUnit,
                    skillDefinition,
                    minTargetCount,
                    maxTargetCount
                )
            );
            return BattleRefreshMode.Overlay;
        }

        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        BattleUnitSkillTargetAffordance affordance = GetUnitSkillTargetAffordance(
            activeUnit,
            targetUnit,
            skillDefinition,
            castVariant
        );
        if (!affordance.Allowed)
        {
            if (
                targetUnit.unit_id == activeUnit.unit_id
                && queuedTargetUnitIds.Count >= minTargetCount
            )
            {
                return IssueSelectedMultiUnitSkill(activeUnit, skillDefinition);
            }
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                string.IsNullOrEmpty(affordance.Reason)
                    ? "该单位不是当前技能的合法目标。"
                    : affordance.Reason
            );
            return BattleRefreshMode.Overlay;
        }
        if (maxHitsPerTarget > 0 && existingCount >= maxHitsPerTarget)
        {
            _selection.UpdateStatus($"该目标已达到最大命中次数限制 ({maxHitsPerTarget} 次)。");
            return BattleRefreshMode.Overlay;
        }
        if (queuedTargetUnitIds.Count >= maxTargetCount)
        {
            string hint = allowRepeat ? "按 Esc 清除选择。" : "点击已选目标可取消。";
            _selection.UpdateStatus($"该技能最多选择 {maxTargetCount} 个单位目标；{hint}");
            return BattleRefreshMode.Overlay;
        }

        queuedTargetUnitIds.Add(targetUnitId);
        _selection.SetTargetUnitIdsStateTyped(queuedTargetUnitIds);
        RefreshSelectedUnitTargetCoordsFromQueue();
        if (queuedTargetUnitIds.Count >= maxTargetCount)
        {
            return IssueSelectedMultiUnitSkill(activeUnit, skillDefinition);
        }
        SyncMultiUnitConfirmFocus(activeUnit, minTargetCount, maxTargetCount);
        _selection.RefreshBattleSelectionState();
        _selection.UpdateStatus(
            BuildMultiUnitTargetStatus(
                activeUnit,
                skillDefinition,
                minTargetCount,
                maxTargetCount
            )
        );
        return BattleRefreshMode.Overlay;
    }

    internal bool HasConfirmableMultiUnitSelection(BattleUnitState activeUnit)
    {
        if (
            activeUnit == null
            || _selection.GetSelectionStage() != GameRuntimeBattleSelectionStage.Target
        )
        {
            return false;
        }
        if (
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit)
            != BattleTargetSelectionMode.MultiUnit
        )
        {
            return false;
        }
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            return false;
        }
        int minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
        return _selection.GetTargetUnitIdsStateTyped().Count >= minTargetCount;
    }

    internal BattleRefreshMode TryConfirmSelectedMultiUnitSkill(BattleUnitState activeUnit)
    {
        if (
            activeUnit == null
            || _selection.GetSelectionStage() != GameRuntimeBattleSelectionStage.Target
        )
        {
            return BattleRefreshMode.Error;
        }
        if (
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit)
            != BattleTargetSelectionMode.MultiUnit
        )
        {
            return BattleRefreshMode.Error;
        }
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null)
        {
            return BattleRefreshMode.Error;
        }
        string blockReason = _selection.GetSkillCastBlockMessage(activeUnit, skillDefinition);
        if (!string.IsNullOrEmpty(blockReason))
        {
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(blockReason);
            return BattleRefreshMode.Error;
        }
        int minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
        if (_selection.GetTargetUnitIdsStateTyped().Count < minTargetCount)
        {
            SkillEffectiveCombatDefinition effectiveProfile =
                _selection.GetEffectiveCombatProfileForUnit(activeUnit, skillDefinition);
            int maxTargetCount = Math.Max(effectiveProfile.MaxTargetCount, minTargetCount);
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(
                BuildMultiUnitTargetStatus(
                    activeUnit,
                    skillDefinition,
                    minTargetCount,
                    maxTargetCount
                )
            );
            return BattleRefreshMode.Error;
        }
        return IssueSelectedMultiUnitSkill(
            activeUnit,
            skillDefinition,
            reportFailureAsError: true
        );
    }

    private BattleRefreshMode IssueSelectedMultiUnitSkill(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        bool reportFailureAsError = false
    )
    {
        if (activeUnit == null || skillDefinition == null)
        {
            return reportFailureAsError ? BattleRefreshMode.Error : BattleRefreshMode.Overlay;
        }

        BattleCommand skillCommand = _selection.BuildSelectedSkillCommandBase(
            activeUnit,
            _selection.GetSelectedSkillVariantId()
        );
        skillCommand.target_unit_ids = GameRuntimeBattleSelection.DuplicateStringNameArray(
            _selection.GetTargetUnitIdsStateTyped()
        );
        if (skillCommand.target_unit_ids.Count > 0)
        {
            BattleUnitState firstTarget = _selection.GetBattleUnitById(
                skillCommand.target_unit_ids[0]
            );
            if (firstTarget != null)
            {
                skillCommand.target_coord = firstTarget.GetAnchorCoord();
            }
        }

        if (
            TryIssueOrEnterRangedAugmentAnchor(
                skillCommand,
                "原技能目标已确定，请从本次合法目标中选择月神齐射锚点。",
                out BattleRefreshMode result,
                out BattlePreview preview
            )
        )
        {
            return result;
        }

        _selection.RefreshBattleSelectionState();
        if (preview != null && preview.LogLinesTyped.Count > 0)
        {
            _selection.UpdateStatus(preview.LogLinesTyped[preview.LogLinesTyped.Count - 1]);
        }
        else
        {
            _selection.UpdateStatus("当前单位技能目标无效。");
        }
        return reportFailureAsError ? BattleRefreshMode.Error : BattleRefreshMode.Overlay;
    }

    private bool TryIssueOrEnterRangedAugmentAnchor(
        BattleCommand skillCommand,
        string anchorPrompt,
        out BattleRefreshMode result,
        out BattlePreview preview
    )
    {
        preview = _selection.PreviewBattleCommand(skillCommand);
        if (
            preview?.allowed == true
            && preview.TargetUnitIdsTyped.Count > 0
            && _selection.RangedAugmentHandler.HasSelectedAugment()
        )
        {
            _selection.SetSelectionStage(
                GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor
            );
            _selection.RefreshBattleSelectionState();
            _selection.UpdateStatus(anchorPrompt);
            result = BattleRefreshMode.Overlay;
            return true;
        }
        if (preview != null && preview.allowed)
        {
            result = _selection.IssueBattleCommand(skillCommand);
            return true;
        }
        result = BattleRefreshMode.Overlay;
        return false;
    }

    private void SyncMultiUnitConfirmFocus(
        BattleUnitState activeUnit,
        int minTargetCount,
        int maxTargetCount
    )
    {
        if (activeUnit == null)
        {
            return;
        }
        int selectedCount = _selection.GetTargetUnitIdsStateTyped().Count;
        if (selectedCount >= minTargetCount && selectedCount < maxTargetCount)
        {
            _selection.SetBattleSelectedCoord(activeUnit.GetAnchorCoord());
        }
    }

    private string BuildOrderedTargetSlotCostStatus(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        int selectedCount
    )
    {
        if (
            activeUnit == null
            || !BattleTargetSlotCostRules.UsesOrderedTargetSlots(skillDefinition)
        )
        {
            return "";
        }
        SkillEffectiveCombatDefinition effectiveProfile = _selection.GetEffectiveCombatProfileForUnit(
            activeUnit,
            skillDefinition
        );
        int mpPerSlot = Math.Max(effectiveProfile.MpCostPerTargetSlot, 0);
        int staminaPerSlot = Math.Max(effectiveProfile.StaminaCostPerTargetSlot, 0);
        if (selectedCount <= 0)
        {
            return $" 单发消耗 {mpPerSlot} 法力/{staminaPerSlot} 体力。";
        }
        CombatSkillResourceCosts selectedCosts =
            effectiveProfile.GetResourceCostsForTargetSlots(selectedCount);
        return $" 单发 {mpPerSlot} 法力/{staminaPerSlot} 体力；当前合计 {selectedCosts.MpCost} 法力/{selectedCosts.StaminaCost} 体力。";
    }

    internal void RefreshSelectedUnitTargetCoordsFromQueue()
    {
        var targetCoords = new List<Vector2I>();
        BattleState battleState = _selection.GetBattleState();
        if (battleState == null)
        {
            _selection.SetTargetCoordsStateTyped(targetCoords);
            return;
        }
        foreach (StringName targetUnitId in _selection.GetTargetUnitIdsStateTyped())
        {
            BattleUnitState targetUnit = _selection.GetBattleUnitById(targetUnitId);
            if (targetUnit != null)
            {
                targetCoords.Add(targetUnit.GetAnchorCoord());
            }
        }
        _selection.SetTargetCoordsStateTyped(GameRuntimeBattleSelection.SortCoordsTyped(targetCoords));
    }

    private List<Vector2I> CollectValidUnitSkillTargetCoords(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        IEnumerable<StringName> excludedUnitIds
    )
    {
        var coordSet = new HashSet<Vector2I>();
        BattleState battleState = _selection.GetBattleState();
        if (battleState == null || activeUnit == null || skillDefinition == null)
        {
            return new List<Vector2I>();
        }

        var excludedUnitIdSet = new HashSet<StringName>();
        foreach (StringName excludedUnitId in excludedUnitIds ?? Array.Empty<StringName>())
        {
            excludedUnitIdSet.Add(excludedUnitId);
        }
        bool useAnchorCoords =
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit)
            == BattleTargetSelectionMode.MultiUnit;
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(
            activeUnit
        );
        foreach (BattleUnitState targetUnit in battleState.GetUnitsTyped())
        {
            if (targetUnit == null || excludedUnitIdSet.Contains(targetUnit.unit_id))
            {
                continue;
            }
            if (!CanSkillTargetUnit(activeUnit, targetUnit, skillDefinition, castVariant))
            {
                continue;
            }
            if (useAnchorCoords)
            {
                coordSet.Add(targetUnit.GetAnchorCoord());
            }
            else
            {
                foreach (Vector2I occupiedCoord in targetUnit.GetOccupiedCoordsReadViewTyped())
                {
                    coordSet.Add(occupiedCoord);
                }
            }
        }
        return GameRuntimeBattleSelection.SortCoordsTyped(coordSet);
    }

    private List<Vector2I> CollectValidGroundSkillTargetCoords(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant
    )
    {
        var coordSet = new HashSet<Vector2I>();
        BattleState battleState = _selection.GetBattleState();
        if (
            battleState == null
            || activeUnit == null
            || skillDefinition == null
            || castVariant == null
        )
        {
            return new List<Vector2I>();
        }
        if (!string.IsNullOrEmpty(_selection.GetSkillCastBlockMessage(activeUnit, skillDefinition)))
        {
            return new List<Vector2I>();
        }

        List<Vector2I> queuedCoords = _selection.GetTargetCoordsStateTyped();
        foreach (BattleState.BattleCellEntry cellEntry in battleState.GetCellEntriesTyped())
        {
            Vector2I targetCoord = cellEntry.Coord;
            if (queuedCoords.Contains(targetCoord))
            {
                continue;
            }
            if (
                !IsNextGroundTargetCoordSelectable(
                    activeUnit,
                    skillDefinition,
                    castVariant,
                    queuedCoords,
                    targetCoord
                )
            )
            {
                continue;
            }
            coordSet.Add(targetCoord);
        }
        return GameRuntimeBattleSelection.SortCoordsTyped(coordSet);
    }

    private bool IsNextGroundTargetCoordSelectable(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IReadOnlyList<Vector2I> queuedCoords,
        Vector2I candidateCoord
    )
    {
        if (!string.IsNullOrEmpty(_selection.GetSkillCastBlockMessage(activeUnit, skillDefinition)))
        {
            return false;
        }
        var nextCoords = new List<Vector2I>(queuedCoords ?? Array.Empty<Vector2I>());
        nextCoords.Add(candidateCoord);
        if (
            !AreGroundTargetCoordsIndividuallyValid(
                activeUnit,
                skillDefinition,
                castVariant,
                nextCoords
            )
        )
        {
            return false;
        }
        int requiredCoordCount = Math.Max(castVariant.RequiredCoordCount, 1);
        if (nextCoords.Count >= requiredCoordCount)
        {
            return IsGroundTargetComboAllowed(
                activeUnit,
                skillDefinition,
                castVariant,
                nextCoords
            );
        }
        if (castVariant.FootprintPatternKind == CombatCastFootprintPattern.Unordered)
        {
            return true;
        }
        foreach (IReadOnlyList<Vector2I> fullCoords in BuildGroundCompletionSets(castVariant, nextCoords))
        {
            if (
                !AreGroundTargetCoordsIndividuallyValid(
                    activeUnit,
                    skillDefinition,
                    castVariant,
                    fullCoords
                )
            )
            {
                continue;
            }
            if (IsGroundTargetComboAllowed(activeUnit, skillDefinition, castVariant, fullCoords))
            {
                return true;
            }
        }
        return false;
    }

    private bool AreGroundTargetCoordsIndividuallyValid(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IReadOnlyList<Vector2I> targetCoords
    )
    {
        BattleState battleState = _selection.GetBattleState();
        BattleGridService battleGridService = _selection.GetBattleGridService();
        if (
            battleState == null
            || battleGridService == null
            || activeUnit == null
            || skillDefinition?.CombatProfile == null
            || castVariant == null
        )
        {
            return false;
        }

        CombatEffectDefinition relocationEffectDefinition = ResolveGroundRelocationEffectDef(
            skillDefinition,
            castVariant,
            Math.Max(activeUnit.GetKnownSkillLevelTyped(skillDefinition.SkillId), 1)
        );
        var seenCoords = new HashSet<Vector2I>();
        foreach (Vector2I coord in targetCoords ?? Array.Empty<Vector2I>())
        {
            if (!seenCoords.Add(coord))
            {
                return false;
            }
            int targetDistance =
                relocationEffectDefinition != null
                    ? battleGridService.GetChebyshevDistance(
                        activeUnit.GetAnchorCoord(),
                        coord
                    )
                    : battleGridService.GetDistanceFromUnitToCoord(activeUnit, coord);
            if (targetDistance > GetEffectiveSkillRange(activeUnit, skillDefinition))
            {
                return false;
            }
            if (!battleState.TryGetCellTyped(coord, out BattleCellState cell))
            {
                return false;
            }
            if (castVariant.AllowedBaseTerrains.Count > 0)
            {
                bool normalizedAllowed = false;
                StringName normalizedCellTerrain = BattleTerrainRules.NormalizeTerrainId(
                    cell.base_terrain
                );
                foreach (StringName allowedTerrain in castVariant.AllowedBaseTerrains)
                {
                    if (
                        BattleTerrainRules.NormalizeTerrainId(allowedTerrain)
                        == normalizedCellTerrain
                    )
                    {
                        normalizedAllowed = true;
                        break;
                    }
                }
                if (!normalizedAllowed)
                {
                    return false;
                }
            }
            if (
                IsCrownBreakSkill(skillDefinition)
                && !IsCrownBreakTargetEligible(
                    activeUnit,
                    _selection.GetRuntimeUnitAtCoord(coord)
                )
            )
            {
                return false;
            }
            if (
                relocationEffectDefinition != null
                && !CanUseGroundRelocation(
                    battleState,
                    battleGridService,
                    activeUnit,
                    coord,
                    relocationEffectDefinition
                )
            )
            {
                return false;
            }
        }
        return true;
    }

    private static CombatEffectDefinition ResolveGroundRelocationEffectDef(
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        int skillLevel
    )
    {
        if (castVariant != null)
        {
            foreach (CombatEffectDefinition effectDefinition in castVariant.EffectDefinitions)
            {
                if (
                    IsGroundRelocationEffect(effectDefinition)
                    && effectDefinition.IsUnlockedAtSkillLevel(skillLevel)
                )
                {
                    return effectDefinition;
                }
            }
        }
        if (skillDefinition?.CombatProfile != null)
        {
            foreach (
                CombatEffectDefinition effectDefinition
                in skillDefinition.CombatProfile.EffectDefinitions
            )
            {
                if (
                    IsGroundRelocationEffect(effectDefinition)
                    && effectDefinition.IsUnlockedAtSkillLevel(skillLevel)
                )
                {
                    return effectDefinition;
                }
            }
        }
        return null;
    }

    private static bool IsGroundRelocationEffect(CombatEffectDefinition effectDefinition)
    {
        if (effectDefinition == null || effectDefinition.EffectKind != BattleEffectKind.ForcedMove)
        {
            return false;
        }
        return effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.Jump
            || effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.Blink
            || effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.GrappleAscent;
    }

    private static bool CanUseGroundRelocation(
        BattleState battleState,
        BattleGridService battleGridService,
        BattleUnitState activeUnit,
        Vector2I coord,
        CombatEffectDefinition effectDefinition
    )
    {
        if (effectDefinition == null)
        {
            return false;
        }
        if (effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.Jump)
        {
            return battleGridService.CanJumpArc(battleState, activeUnit, coord, effectDefinition);
        }
        if (effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.Blink)
        {
            return battleGridService.CanBlinkToCoord(battleState, activeUnit, coord, effectDefinition);
        }
        if (effectDefinition.ForcedMoveModeKind == BattleForcedMoveMode.GrappleAscent)
        {
            return battleGridService.CanGrappleAscent(
                battleState,
                activeUnit,
                coord,
                effectDefinition
            );
        }
        return false;
    }

    private bool IsGroundTargetComboAllowed(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant,
        IReadOnlyList<Vector2I> targetCoords
    )
    {
        if (activeUnit == null || skillDefinition == null || castVariant == null)
        {
            return false;
        }
        List<Vector2I> sortedTargetCoords = GameRuntimeBattleSelection.SortCoordsTyped(targetCoords);
        var skillCommand = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = activeUnit.unit_id,
            skill_entry_id = BattleSkillEntryIds.KnownSkill(skillDefinition.SkillId),
            skill_id = skillDefinition.SkillId,
            skill_variant_id = castVariant.VariantId,
            target_coords = GameRuntimeBattleSelection.DuplicateVector2IArray(sortedTargetCoords),
        };
        if (sortedTargetCoords.Count > 0)
        {
            skillCommand.target_coord = sortedTargetCoords[sortedTargetCoords.Count - 1];
        }
        BattlePreview preview = _selection.PreviewBattleCommand(skillCommand);
        return preview != null && preview.allowed;
    }

    private static IEnumerable<List<Vector2I>> BuildGroundCompletionSets(
        CombatCastVariantDefinition castVariant,
        IReadOnlyList<Vector2I> partialCoords
    )
    {
        if (castVariant == null)
        {
            yield break;
        }
        int requiredCoordCount = Math.Max(castVariant.RequiredCoordCount, 1);
        if (partialCoords.Count > requiredCoordCount)
        {
            yield break;
        }
        if (castVariant.FootprintPatternKind == CombatCastFootprintPattern.Single)
        {
            if (partialCoords.Count == 1)
            {
                yield return GameRuntimeBattleSelection.SortCoordsTyped(partialCoords);
            }
            yield break;
        }
        if (castVariant.FootprintPatternKind == CombatCastFootprintPattern.Line2)
        {
            foreach (List<Vector2I> completionSet in BuildLine2CompletionSets(partialCoords))
            {
                yield return completionSet;
            }
            yield break;
        }
        if (castVariant.FootprintPatternKind == CombatCastFootprintPattern.Square2)
        {
            foreach (List<Vector2I> completionSet in BuildSquare2CompletionSets(partialCoords))
            {
                yield return completionSet;
            }
            yield break;
        }
        if (
            castVariant.FootprintPatternKind == CombatCastFootprintPattern.Unordered
            && partialCoords.Count == requiredCoordCount
        )
        {
            yield return GameRuntimeBattleSelection.SortCoordsTyped(partialCoords);
        }
    }

    private static IEnumerable<List<Vector2I>> BuildLine2CompletionSets(
        IReadOnlyList<Vector2I> partialCoords
    )
    {
        var seenSignatures = new HashSet<string>();
        Vector2I[] directions = { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down };
        foreach (Vector2I origin in partialCoords)
        {
            foreach (Vector2I direction in directions)
            {
                List<Vector2I> candidatePair = GameRuntimeBattleSelection.SortCoordsTyped(
                    new[] { origin, origin + direction }
                );
                if (!CoordArrayContainsAll(candidatePair, partialCoords))
                {
                    continue;
                }
                string signature = BuildCoordSignature(candidatePair);
                if (seenSignatures.Add(signature))
                {
                    yield return candidatePair;
                }
            }
        }
    }

    private static IEnumerable<List<Vector2I>> BuildSquare2CompletionSets(
        IReadOnlyList<Vector2I> partialCoords
    )
    {
        var seenSignatures = new HashSet<string>();
        var candidateOrigins = new HashSet<Vector2I>();
        foreach (Vector2I coord in partialCoords)
        {
            foreach (
                Vector2I offset in new[]
                {
                    Vector2I.Zero,
                    Vector2I.Left,
                    Vector2I.Up,
                    new Vector2I(-1, -1),
                }
            )
            {
                candidateOrigins.Add(coord + offset);
            }
        }
        foreach (Vector2I origin in candidateOrigins)
        {
            List<Vector2I> blockCoords = GameRuntimeBattleSelection.SortCoordsTyped(
                new[]
                {
                    origin,
                    origin + Vector2I.Right,
                    origin + Vector2I.Down,
                    origin + Vector2I.One,
                }
            );
            if (!CoordArrayContainsAll(blockCoords, partialCoords))
            {
                continue;
            }
            string signature = BuildCoordSignature(blockCoords);
            if (seenSignatures.Add(signature))
            {
                yield return blockCoords;
            }
        }
    }

    private static bool CoordArrayContainsAll(
        IReadOnlyCollection<Vector2I> fullCoords,
        IEnumerable<Vector2I> partialCoords
    )
    {
        var coordSet = new HashSet<Vector2I>(fullCoords);
        foreach (Vector2I coord in partialCoords)
        {
            if (!coordSet.Contains(coord))
            {
                return false;
            }
        }
        return true;
    }

    private static string BuildCoordSignature(IEnumerable<Vector2I> targetCoords)
    {
        var segments = new List<string>();
        foreach (Vector2I coord in GameRuntimeBattleSelection.SortCoordsTyped(targetCoords))
        {
            segments.Add($"{coord.X}:{coord.Y}");
        }
        return string.Join("|", segments);
    }

    internal CombatCastVariantDefinition BuildImplicitGroundCastVariant(SkillDefinition skillDefinition)
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (combatProfile == null || combatProfile.TargetModeKind != BattleTargetMode.Ground)
        {
            return null;
        }
        StringName skillId = ProgressionDataUtils.to_string_name(skillDefinition.SkillId);
        if (
            skillId != ""
            && _implicitGroundCastVariantsBySkillId.TryGetValue(
                skillId,
                out CombatCastVariantDefinition cachedVariant
            )
        )
        {
            return cachedVariant;
        }

        var variant = new CombatCastVariantDefinition(
            "",
            "",
            "",
            0,
            BattleTypedNames.TargetModeGround,
            CombatSkillTargetingContentRules.ToFootprintPatternId(
                CombatCastFootprintPattern.Single
            ),
            1,
            Array.Empty<StringName>(),
            combatProfile.EffectDefinitions,
            null
        );
        if (skillId != "")
            _implicitGroundCastVariantsBySkillId[skillId] = variant;
        return variant;
    }

    internal bool CanSkillTargetUnit(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null
    )
    {
        if (activeUnit == null || targetUnit == null || skillDefinition?.CombatProfile == null)
        {
            return false;
        }
        if (
            !targetUnit.IsAlive()
            && !GameRuntimeBattleSelection.HasDeadOnlyRevivalEffect(
                activeUnit,
                skillDefinition,
                castVariant
            )
        )
        {
            return false;
        }
        return GetUnitSkillTargetAffordance(activeUnit, targetUnit, skillDefinition, castVariant)
            .Allowed;
    }

    internal string BuildBattleSkillSelectionStatus(
        SkillDefinition skillDefinition,
        BattleUnitState activeUnit
    )
    {
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (skillDefinition == null || combatProfile == null)
        {
            return "当前技能不可用。";
        }

        string blockReason = _selection.GetSkillCastBlockMessage(activeUnit, skillDefinition);
        if (!string.IsNullOrEmpty(blockReason))
        {
            return $"{blockReason}按 Esc 清除选择。";
        }
        if (
            combatProfile.Windup != null
            && BattleWindupRules.TryBuildQuote(
                activeUnit,
                skillDefinition,
                _selection.ActivePort?.GetSelectedWindupTier() ?? 1,
                out BattleWindupQuote windupQuote,
                out _,
                requireAffordable: false
            )
        )
        {
            return
                $"已选择 {skillDefinition.DisplayName}：蓄力 {windupQuote.Tier} 挡，{windupQuote.TotalWindupTu} TU，{windupQuote.TotalStaminaCost} 体力，{windupQuote.WeaponDiceMultiplier}W。Q/E 调整挡位，左键选择目标；确认后不能主动取消，Esc 仅清除尚未确认的选择。";
        }
        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(activeUnit);
        StringName selectionMode = _selection.GetSelectedBattleSkillTargetSelectionMode(activeUnit);
        BattleTargetSelectionMode selectionModeKind =
            _selection.GetSelectedBattleSkillTargetSelectionModeKind(activeUnit);
        if (selectionModeKind == BattleTargetSelectionMode.RandomChain)
        {
            return $"已选择技能 {skillDefinition.DisplayName}，将自动攻击范围内随机敌军。Esc 清除选择。";
        }
        if (selectionModeKind == BattleTargetSelectionMode.NearbyUnits)
        {
            return $"已选择技能 {skillDefinition.DisplayName}，将自动选择施法者附近的合格单位。Esc 清除选择。";
        }
        if (selectionModeKind == BattleTargetSelectionMode.MultiUnit)
        {
            int minTargetCount = Math.Max(combatProfile.MinTargetCount, 1);
            SkillEffectiveCombatDefinition effectiveProfile =
                _selection.GetEffectiveCombatProfileForUnit(activeUnit, skillDefinition);
            int maxTargetCount = Math.Max(effectiveProfile.MaxTargetCount, minTargetCount);
            return BuildMultiUnitTargetStatus(
                activeUnit,
                skillDefinition,
                minTargetCount,
                maxTargetCount
            );
        }
        if (castVariant == null)
        {
            if (
                combatProfile.TargetModeKind == BattleTargetMode.Unit
                && (
                    selectionMode == GameRuntimeBattleSelection.SelfSelectionMode
                    || combatProfile.TargetTeamFilter == GameRuntimeBattleSelection.SelfSelectionMode
                )
            )
            {
                return $"已选择技能 {skillDefinition.DisplayName}。点击自身即可施放，Esc 清除选择。";
            }
            return $"已选择技能 {skillDefinition.DisplayName}。左键选择目标单位施放，Esc 清除选择。";
        }
        if (combatProfile.TargetModeKind == BattleTargetMode.Unit)
        {
            if (
                selectionMode == GameRuntimeBattleSelection.SelfSelectionMode
                || combatProfile.TargetTeamFilter == GameRuntimeBattleSelection.SelfSelectionMode
            )
            {
                return $"已选择 {GameRuntimeBattleSelection.BuildSkillVariantDisplayName(skillDefinition, castVariant)}，点击自身即可施放，Esc 清除选择。";
            }
            return $"已选择 {GameRuntimeBattleSelection.BuildSkillVariantDisplayName(skillDefinition, castVariant)}，左键选择目标单位施放，Esc 清除选择。";
        }
        return $"已选择 {GameRuntimeBattleSelection.BuildSkillVariantDisplayName(skillDefinition, castVariant)}，需目标 {castVariant.RequiredCoordCount} 格。左键逐格选点，Q/E 切换形态，Esc 清除选择。";
    }

    internal List<Vector2I> CollectSelectedBattleSkillTargetCoordsTyped()
    {
        if (_selection.GetTargetUnitIdsStateTyped().Count > 0)
        {
            RefreshSelectedUnitTargetCoordsFromQueue();
        }

        BattleUnitState activeUnit = _selection.GetManualActiveUnit();
        SkillDefinition skillDefinition = _selection.GetSelectedBattleSkillDefinition(activeUnit);
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        List<Vector2I> targetCoords = _selection.GetTargetCoordsStateTyped();
        if (activeUnit == null || combatProfile == null)
        {
            return new List<Vector2I>(targetCoords);
        }

        CombatCastVariantDefinition castVariant = _selection.GetSelectedBattleSkillVariant(activeUnit);
        if (combatProfile.TargetModeKind == BattleTargetMode.Ground)
        {
            if (castVariant == null || castVariant.TargetModeKind != BattleTargetMode.Ground)
            {
                return new List<Vector2I>(targetCoords);
            }
            if (targetCoords.Count < Math.Max(castVariant.RequiredCoordCount, 1))
            {
                return new List<Vector2I>(targetCoords);
            }
        }

        int skillLevel = _selection.GetUnitSkillLevel(activeUnit, skillDefinition.SkillId);
        BattleTargetCollectionResult collectedTargetCoords =
            _targetCollectionService.CollectCombatProfileTargetCoords(
                _selection.GetBattleState(),
                _selection.GetBattleGridService(),
                activeUnit.GetAnchorCoord(),
                combatProfile,
                targetCoords,
                activeUnit,
                CollectSelectedTargetUnits(activeUnit, skillDefinition),
                skillLevel
            );
        if (collectedTargetCoords.Handled)
        {
            return GameRuntimeBattleSelection.SortCoordsTyped(collectedTargetCoords.TargetCoords);
        }
        return new List<Vector2I>(targetCoords);
    }

    private List<BattleUnitState> CollectSelectedTargetUnits(
        BattleUnitState activeUnit,
        SkillDefinition skillDefinition
    )
    {
        var targetUnits = new List<BattleUnitState>();
        CombatSkillDefinition combatProfile = skillDefinition?.CombatProfile;
        if (activeUnit == null || combatProfile == null)
        {
            return targetUnits;
        }
        foreach (StringName targetUnitId in _selection.GetTargetUnitIdsStateTyped())
        {
            BattleUnitState targetUnit = _selection.GetBattleUnitById(targetUnitId);
            if (targetUnit != null)
            {
                targetUnits.Add(targetUnit);
            }
        }
        if (targetUnits.Count > 0)
        {
            return targetUnits;
        }
        if (
            _selection.GetSelectedBattleSkillTargetSelectionMode(activeUnit)
                == GameRuntimeBattleSelection.SelfSelectionMode
            || combatProfile.TargetTeamFilter == GameRuntimeBattleSelection.SelfSelectionMode
            || combatProfile.AreaPattern == GameRuntimeBattleSelection.SelfSelectionMode
        )
        {
            targetUnits.Add(activeUnit);
        }
        return targetUnits;
    }

    private BattleUnitSkillTargetAffordance GetUnitSkillTargetAffordance(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit,
        SkillDefinition skillDefinition,
        CombatCastVariantDefinition castVariant = null,
        bool requireAp = true
    )
    {
        if (activeUnit == null || targetUnit == null || skillDefinition?.CombatProfile == null)
        {
            return BattleUnitSkillTargetAffordance.Denied("技能目标无效。");
        }
        string blockReason = requireAp
            ? _selection.GetSkillCastBlockMessage(activeUnit, skillDefinition)
            : "";
        if (!string.IsNullOrEmpty(blockReason))
        {
            return BattleUnitSkillTargetAffordance.Denied(blockReason);
        }
        BattleAvailableSkillEntry skillEntry = _selection.GetAffordanceSkillEntry(
            activeUnit,
            skillDefinition.SkillId
        );
        if (skillEntry?.IsSelectable != true)
            return BattleUnitSkillTargetAffordance.Denied("技能入口当前不可用。");
        var command = new BattleCommand
        {
            CommandKind = BattleCommandKind.Skill,
            unit_id = activeUnit.unit_id,
            skill_entry_id = skillEntry.EntryRef.SkillEntryId,
            skill_id = skillDefinition.SkillId,
            skill_variant_id =
                castVariant?.VariantId
                ?? _selection.GetDefaultUnitSkillVariantId(activeUnit, skillDefinition),
            target_unit_id = targetUnit.unit_id,
            target_coord = targetUnit.GetAnchorCoord(),
        };
        if (_selection.DisplacementHandler.GetSourceRetreatEffect(activeUnit, skillDefinition) != null)
        {
            foreach (Vector2I direction in BattleSourceRetreatRules.CardinalDirections)
            {
                if (
                    !BattleSourceRetreatRules.IncreasesDistanceFromTarget(
                        activeUnit.GetAnchorCoord(),
                        targetUnit.GetAnchorCoord(),
                        direction
                    )
                )
                {
                    continue;
                }
                command.source_retreat_direction = direction;
                break;
            }
        }
        CombatEffectDefinition airbornePullEffect =
            _selection.DisplacementHandler.GetAirbornePullEffect(activeUnit, skillDefinition);
        if (airbornePullEffect != null)
        {
            IReadOnlyList<Vector2I> destinations =
                BattleAirbornePullRules.CollectLegalDestinations(
                    _selection.GetBattleState(),
                    _selection.GetBattleGridService(),
                    activeUnit,
                    targetUnit,
                    airbornePullEffect
                );
            if (destinations.Count == 0)
                return BattleUnitSkillTargetAffordance.Denied("目标附近没有合法牵引落点。");
            command.forced_move_destination_coord = destinations[0];
        }
        BattlePreview preview = _selection.PreviewBattleCommand(command);
        if (preview != null && preview.allowed)
        {
            return BattleUnitSkillTargetAffordance.AllowedResult();
        }
        string reason =
            preview != null && preview.LogLinesTyped.Count > 0
                ? preview.LogLinesTyped[preview.LogLinesTyped.Count - 1]
                : "技能目标无效。";
        return BattleUnitSkillTargetAffordance.Denied(reason);
    }

    private int GetEffectiveSkillRange(BattleUnitState activeUnit, SkillDefinition skillDefinition) =>
        BattleRangeService.GetEffectiveSkillRange(
            activeUnit,
            skillDefinition,
            _selection.GetSkillCatalog()
        );

    private static bool IsCrownBreakSkill(SkillDefinition skillDefinition) =>
        skillDefinition?.RuntimeBehaviorKind == SkillRuntimeBehaviorKind.CrownBreak;

    private static bool IsCrownBreakTargetEligible(
        BattleUnitState activeUnit,
        BattleUnitState targetUnit
    ) =>
        targetUnit != null
        && BattleTargetTeamRules.IsUnitValidForFilter(
            activeUnit,
            targetUnit,
            EnemyFilter,
            default
        )
        && targetUnit.HasStatusEffect(StatusBlackStarBrandElite);
}
