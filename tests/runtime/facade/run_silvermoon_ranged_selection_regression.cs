using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class run_silvermoon_ranged_selection_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestFocusSelectionSubmitsTypedCommand();
            TestScatterSelectionAndConfirmationSubmitTypedTargets();
            TestScatterTargetCoordsHideUnknownSelectedUnit();
            TestMultiTargetAnchorHoverPreservesQueuedTargets();
            TestGroundAnchorAndScatterHoverPreserveQueuedArea();
            TestVariantSkillSyncClearsUnavailableAugment();
            TestCancelSkillChangeEquipmentLossAndBattleResetClearSelection();
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled silvermoon ranged selection exception: {exception}");
        }

        RequestTestExit(_test.Finish("Silvermoon ranged selection regression"));
    }

    private void TestFocusSelectionSubmitsTypedCommand()
    {
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_focus_anchor",
            coord: new Vector2I(4, 3)
        );
        using var fixture = new SelectionFixture(anchor);

        fixture.SelectSkill("basic_attack");
        BattlePreview baselinePreview = fixture.Selection.PreviewSelectedBattleSkillAtCoord(
            anchor.GetAnchorCoord()
        );
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Focus
        );
        BattleEquipmentRangedAugmentSelectionSnapshot selected =
            fixture.Selection.GetSelectedEquipmentRangedAugmentSelection();
        int remainingBefore = selected.Option?.RemainingUses ?? -1;
        int anchorHpBefore = anchor.GetCurrentHp();
        _test.True(
            selected.IsValid
                && selected.SelectedMode == BattleEquipmentRangedAugmentMode.Focus,
            "typed selection应保存集火模式与正式银月选项。"
        );

        BattlePreview focusPreview = fixture.Selection.PreviewSelectedBattleSkillAtCoord(
            anchor.GetAnchorCoord()
        );
        BattleCommand hoverCommand = fixture.Port.LastPreviewCommand;
        _test.True(
            focusPreview?.allowed == true
                && focusPreview.DamagePreviewTyped?.MaxDamage > baselinePreview?.DamagePreviewTyped?.MaxDamage,
            "集火悬停应通过正式预览显示高于普通射击的伤害。"
        );
        _test.True(
            hoverCommand?.GetEquipmentRangedAugmentMode() == BattleEquipmentRangedAugmentMode.Focus
                && hoverCommand.target_unit_id == anchor.unit_id,
            "未点击锚点前的悬停命令也应携带已选集火模式。"
        );
        _test.True(
            fixture.Port.SelectionState.selected_equipment_ranged_augment_anchor_unit_id == ""
                && anchor.GetCurrentHp() == anchorHpBefore
                && fixture.Selection.GetSelectedEquipmentRangedAugmentSelection().Option.RemainingUses == remainingBefore,
            "悬停不得提交锚点、扣除齐射次数或造成实际伤害。"
        );

        BattleRefreshMode refresh = fixture.Selection.AttemptBattleMoveTo(
            anchor.GetAnchorCoord()
        );

        _test.Eq(refresh, BattleRefreshMode.Full, "集火目标点击应提交正式战斗命令。 ");
        _test.Eq(fixture.Port.IssueCount, 1, "集火目标点击只能提交一条命令。 ");
        _test.Eq(
            fixture.Port.LastIssuedCommand?.GetEquipmentRangedAugmentMode()
                ?? BattleEquipmentRangedAugmentMode.None,
            BattleEquipmentRangedAugmentMode.Focus,
            "最终命令应携带Focus枚举。"
        );
        _test.True(
            fixture.Port.LastIssuedCommand?.GetEquipmentRangedAugmentModifierId() != ""
                && fixture.Port.LastIssuedCommand.target_unit_id == anchor.unit_id
                && fixture.Port.LastIssuedCommand.GetEquipmentRangedAugmentTargetUnitIds().Count
                    == 0,
            "集火命令应携带正式modifier与锚点，且不伪造散射次目标。"
        );
        _test.True(anchor.GetCurrentHp() < anchorHpBefore, "集火提交不得停留在命令捕获层。 ");
        _test.Eq(
            fixture.RuntimeFixture.Runtime
                .CollectEquipmentRangedAugmentOptions(
                    fixture.RuntimeFixture.Source,
                    fixture.RuntimeFixture.Skills["basic_attack"],
                    fixture.RuntimeFixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
                    anchor
                )
                .Single()
                .RemainingUses,
            remainingBefore - 1,
            "集火实际执行应消耗一次齐射额度。"
        );
    }

    private void TestScatterSelectionAndConfirmationSubmitTypedTargets()
    {
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_scatter_anchor",
            coord: new Vector2I(4, 3)
        );
        BattleUnitState secondaryA = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_scatter_a",
            coord: new Vector2I(4, 4)
        );
        BattleUnitState secondaryB = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_scatter_b",
            coord: new Vector2I(5, 3)
        );
        BattleUnitState distant = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_scatter_distant",
            coord: new Vector2I(9, 8)
        );
        using var fixture = new SelectionFixture(anchor, secondaryA, secondaryB, distant);

        fixture.SelectSkill("basic_attack");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Scatter
        );
        int remainingBefore = fixture.Selection
            .GetSelectedEquipmentRangedAugmentSelection()
            .Option
            .RemainingUses;
        int anchorHpBefore = anchor.GetCurrentHp();
        int secondaryAHpBefore = secondaryA.GetCurrentHp();
        int secondaryBHpBefore = secondaryB.GetCurrentHp();
        _test.Eq(
            fixture.Selection.AttemptBattleMoveTo(anchor.GetAnchorCoord()),
            BattleRefreshMode.Overlay,
            "散射第一次点击应预选原攻击锚点，不应立即提交。"
        );
        _test.Eq(fixture.Port.IssueCount, 0, "散射锚点预选不得提前提交命令。 ");
        _test.Eq(
            fixture.Port.SelectionState.selection_stage,
            GameRuntimeBattleSelectionStage.EquipmentRangedScatterTargets,
            "合法锚点后应进入散射次目标阶段。"
        );

        fixture.Selection.AttemptBattleMoveTo(distant.GetAnchorCoord());
        _test.Eq(
            fixture.Port.SelectionState.selected_equipment_ranged_augment_target_unit_ids.Count,
            0,
            "半径外目标不得进入散射预选。"
        );
        fixture.Selection.AttemptBattleMoveTo(secondaryA.GetAnchorCoord());
        fixture.Selection.AttemptBattleMoveTo(secondaryA.GetAnchorCoord());
        _test.Eq(
            fixture.Port.SelectionState.selected_equipment_ranged_augment_target_unit_ids.Count,
            0,
            "再次点击已选次目标应取消该预选。"
        );
        fixture.Selection.AttemptBattleMoveTo(secondaryA.GetAnchorCoord());
        BattlePreview scatterHover = fixture.Selection.PreviewSelectedBattleSkillAtCoord(
            secondaryB.GetAnchorCoord()
        );
        BattleCommand hoverCommand = fixture.Port.LastPreviewCommand;
        _test.True(
            scatterHover?.allowed == true
                && scatterHover.ContainsTargetUnitId(anchor.unit_id)
                && scatterHover.ContainsTargetUnitId(secondaryA.unit_id)
                && scatterHover.ContainsTargetUnitId(secondaryB.unit_id)
                && hoverCommand.target_unit_id == anchor.unit_id
                && hoverCommand.GetEquipmentRangedAugmentMode() == BattleEquipmentRangedAugmentMode.Scatter
                && hoverCommand.GetEquipmentRangedAugmentTargetUnitIds().SequenceEqual(
                    new[] { secondaryA.unit_id, secondaryB.unit_id }
                ),
            "散射悬停应保留原锚点和已选次目标，并预览合法悬停次目标。"
        );
        _test.True(
            fixture.Port.SelectionState.selected_equipment_ranged_augment_target_unit_ids.SequenceEqual(
                new[] { secondaryA.unit_id }
            ) && fixture.Port.IssueCount == 0
                && anchor.GetCurrentHp() == anchorHpBefore
                && secondaryB.GetCurrentHp() == secondaryBHpBefore
                && fixture.Selection.GetSelectedEquipmentRangedAugmentSelection().Option.RemainingUses == remainingBefore,
            "散射悬停不能改写预选目标、提交命令或消耗次数。"
        );
        fixture.Selection.AttemptBattleMoveTo(secondaryB.GetAnchorCoord());
        BattleEquipmentRangedAugmentSelectionSnapshot pending =
            fixture.Selection.GetSelectedEquipmentRangedAugmentSelection();
        _test.True(
            pending.CanConfirmScatter && pending.AdditionalTargetUnitIds.Count == 2,
            "两个合法次目标应形成可确认的typed散射快照。"
        );

        BattleRefreshMode refresh = fixture.Selection.ConfirmSelectedEquipmentRangedScatter();

        _test.Eq(refresh, BattleRefreshMode.Full, "确认散射应提交正式战斗命令。 ");
        _test.Eq(fixture.Port.IssueCount, 1, "确认散射只能提交一条命令。 ");
        BattleCommand command = fixture.Port.LastIssuedCommand;
        _test.True(
            command != null
                && command.GetEquipmentRangedAugmentMode()
                    == BattleEquipmentRangedAugmentMode.Scatter
                && command.target_unit_id == anchor.unit_id
                && command.GetEquipmentRangedAugmentTargetUnitIds().SequenceEqual(
                    new[] { secondaryA.unit_id, secondaryB.unit_id }
                ),
            "最终散射命令应保留锚点及显式次目标顺序。"
        );
        _test.True(
            anchor.GetCurrentHp() < anchorHpBefore
                && secondaryA.GetCurrentHp() < secondaryAHpBefore
                && secondaryB.GetCurrentHp() < secondaryBHpBefore,
            "散射确认后的实际命令应伤害锚点和两个次目标。"
        );
        _test.Eq(
            fixture.RuntimeFixture.Runtime
                .CollectEquipmentRangedAugmentOptions(
                    fixture.RuntimeFixture.Source,
                    fixture.RuntimeFixture.Skills["basic_attack"],
                    fixture.RuntimeFixture.Skills["basic_attack"].CombatProfile.EffectDefinitions,
                    anchor
                )
                .Single()
                .RemainingUses,
            remainingBefore - 1,
            "散射实际执行应只消耗一次共享齐射额度。"
        );
    }

    private void TestScatterTargetCoordsHideUnknownSelectedUnit()
    {
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_hidden_anchor",
            coord: new Vector2I(4, 3)
        );
        BattleUnitState concealed = SilvermoonSetTestFixture.Enemy(
            "silvermoon_hidden_scatter",
            coord: new Vector2I(5, 3)
        );
        using var fixture = new SelectionFixture(anchor, concealed);
        fixture.SelectSkill("basic_attack");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Scatter
        );
        fixture.Selection.AttemptBattleMoveTo(anchor.GetAnchorCoord());
        fixture.Selection.AttemptBattleMoveTo(concealed.GetAnchorCoord());
        _test.True(
            fixture.Port.SelectionState.selected_equipment_ranged_augment_target_unit_ids
                .Contains(concealed.unit_id),
            "夹具应先在可见时预选散射次目标。"
        );

        concealed.ConcealmentState.Invisible = new BattleConcealmentSource
        {
            SourceKey = "silvermoon_hidden_scatter",
            ExpiresAtTu = 600,
        };
        _test.False(
            BattleObservationRules.CanTarget(
                fixture.RuntimeFixture.State,
                fixture.RuntimeFixture.Runtime.GetGridService(),
                fixture.RuntimeFixture.Source,
                concealed
            ),
            "隐匿夹具必须使已预选次目标变为未知。"
        );
        IReadOnlyList<Vector2I> validCoords =
            fixture.Selection.GetSelectedBattleSkillValidTargetCoordsSnapshotPlain();
        IReadOnlyList<Vector2I> selectedCoords =
            fixture.Selection.GetSelectedBattleSkillTargetCoordsSnapshotPlain();
        foreach (Vector2I coord in concealed.GetOccupiedCoordsReadViewTyped())
        {
            _test.False(validCoords.Contains(coord),
                "散射有效目标坐标不得泄漏未知隐匿单位位置。 ");
            _test.False(selectedCoords.Contains(coord),
                "已预选单位转为未知后，选中坐标也不得泄漏其位置。 ");
        }
    }

    private void TestMultiTargetAnchorHoverPreservesQueuedTargets()
    {
        BattleUnitState first = SilvermoonSetTestFixture.Enemy("selection_multi_first", coord: new Vector2I(4, 3));
        BattleUnitState second = SilvermoonSetTestFixture.Enemy("selection_multi_second", coord: new Vector2I(4, 4));
        BattleUnitState outside = SilvermoonSetTestFixture.Enemy("selection_multi_outside", coord: new Vector2I(5, 3));
        using var fixture = new SelectionFixture(first, second, outside);
        fixture.RuntimeFixture.Learn("archer_multishot");
        fixture.SelectSkill("archer_multishot");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode.Focus);
        fixture.Selection.AttemptBattleMoveTo(first.GetAnchorCoord());
        fixture.Selection.AttemptBattleMoveTo(second.GetAnchorCoord());
        fixture.Selection.AttemptBattleMoveTo(fixture.RuntimeFixture.Source.GetAnchorCoord());
        _test.Eq(
            fixture.Port.SelectionState.selection_stage,
            GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor,
            "连珠箭确认原目标后应进入齐射锚点阶段。"
        );

        BattlePreview preview = fixture.Selection.PreviewSelectedBattleSkillAtCoord(second.GetAnchorCoord());
        BattleCommand hoverCommand = fixture.Port.LastPreviewCommand;
        _test.True(
            preview?.allowed == true
                && hoverCommand.target_unit_id == second.unit_id
                && hoverCommand.GetEquipmentRangedAugmentMode() == BattleEquipmentRangedAugmentMode.Focus
                && hoverCommand.target_unit_ids.SequenceEqual(new[] { first.unit_id, second.unit_id }),
            "锚点悬停应保留完整原技能目标和顺序，仅选择本次集火锚点。"
        );
        _test.True(
            fixture.Selection.PreviewSelectedBattleSkillAtCoord(outside.GetAnchorCoord()) == null,
            "锚点阶段悬停未被原技能选中的单位，不得扩大原技能目标集。"
        );
        _test.True(
            fixture.Port.SelectionState.selected_equipment_ranged_augment_anchor_unit_id == ""
                && fixture.Port.IssueCount == 0,
            "锚点悬停不得写回选择或提交命令。"
        );
        fixture.Selection.AttemptBattleMoveTo(second.GetAnchorCoord());
        _test.True(
            fixture.Port.LastIssuedCommand?.target_unit_id == hoverCommand.target_unit_id
                && fixture.Port.LastIssuedCommand.GetEquipmentRangedAugmentMode() == hoverCommand.GetEquipmentRangedAugmentMode()
                && fixture.Port.LastIssuedCommand.target_unit_ids.SequenceEqual(hoverCommand.target_unit_ids),
            "选择同一锚点后的正式命令必须与悬停预览保持一致。"
        );
    }

    private void TestGroundAnchorAndScatterHoverPreserveQueuedArea()
    {
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy("selection_ground_anchor", coord: new Vector2I(4, 3));
        BattleUnitState secondary = SilvermoonSetTestFixture.Enemy("selection_ground_secondary", coord: new Vector2I(6, 3));
        using var fixture = new SelectionFixture(anchor, secondary);
        fixture.RuntimeFixture.Learn("archer_arrow_rain");
        fixture.SelectSkill("archer_arrow_rain");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode.Scatter);
        Vector2I areaAnchor = anchor.GetAnchorCoord();
        fixture.Selection.AttemptBattleMoveTo(areaAnchor);
        _test.Eq(
            fixture.Port.SelectionState.selection_stage,
            GameRuntimeBattleSelectionStage.EquipmentRangedAugmentAnchor,
            "箭雨选定落区后应进入齐射锚点阶段。"
        );
        BattlePreview anchorPreview = fixture.Selection.PreviewSelectedBattleSkillAtCoord(anchor.GetAnchorCoord());
        _test.True(
            anchorPreview?.allowed == true
                && fixture.Port.LastPreviewCommand.target_coords.SequenceEqual(new[] { areaAnchor })
                && fixture.Port.LastPreviewCommand.GetEquipmentRangedAugmentMode() == BattleEquipmentRangedAugmentMode.Scatter,
            "地面技能锚点预览应使用已确定的原始落区和散射模式。"
        );
        fixture.Selection.AttemptBattleMoveTo(anchor.GetAnchorCoord());
        BattlePreview scatterPreview = fixture.Selection.PreviewSelectedBattleSkillAtCoord(secondary.GetAnchorCoord());
        BattleCommand hoverCommand = fixture.Port.LastPreviewCommand;
        _test.True(
            scatterPreview?.allowed == true
                && hoverCommand.target_unit_id == anchor.unit_id
                && hoverCommand.target_coord == areaAnchor
                && hoverCommand.target_coords.SequenceEqual(new[] { areaAnchor })
                && hoverCommand.GetEquipmentRangedAugmentTargetUnitIds().SequenceEqual(new[] { secondary.unit_id }),
            "散射次目标悬停不能将箭雨落区移动到次目标位置。"
        );
        _test.Eq(fixture.Port.SelectionState.selected_equipment_ranged_augment_target_unit_ids.Count, 0,
            "地面散射悬停不应直接提交次目标选择。");
        fixture.Selection.AttemptBattleMoveTo(secondary.GetAnchorCoord());
        fixture.Selection.ConfirmSelectedEquipmentRangedScatter();
        _test.True(
            fixture.Port.LastIssuedCommand?.target_coord == hoverCommand.target_coord
                && fixture.Port.LastIssuedCommand.target_coords.SequenceEqual(hoverCommand.target_coords)
                && fixture.Port.LastIssuedCommand.GetEquipmentRangedAugmentTargetUnitIds().SequenceEqual(
                    hoverCommand.GetEquipmentRangedAugmentTargetUnitIds()
                ),
            "地面散射执行必须保留悬停预览的原落区与次目标。"
        );
    }

    private void TestVariantSkillSyncClearsUnavailableAugment()
    {
        foreach (string skillId in new[] { "archer_multishot", "archer_arrow_rain" })
        {
            BattleUnitState anchor = SilvermoonSetTestFixture.Enemy("selection_variant_loss", coord: new Vector2I(4, 3));
            using var fixture = new SelectionFixture(anchor);
            fixture.RuntimeFixture.Learn(skillId);
            fixture.SelectSkill(skillId);
            fixture.Selection.SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode.Scatter);
            EquipmentState equipment = fixture.RuntimeFixture.Source.GetEquipmentView().DuplicateState();
            equipment.ClearSlot("head");
            fixture.RuntimeFixture.Source.SetEquipmentView(equipment);
            fixture.RuntimeFixture.Runtime._unit_factory.RefreshEquipmentProjection(fixture.RuntimeFixture.Source);

            fixture.Selection.SyncSelectedBattleSkillState();

            AssertRangedSelectionCleared(fixture, $"{skillId} 失去十件套后的正式同步");
            _test.Eq(fixture.Port.SelectionState.selected_skill_id, new StringName(skillId),
                "失去齐射来源不应清除仍可使用的弓箭技能。");
        }
    }

    private void TestCancelSkillChangeEquipmentLossAndBattleResetClearSelection()
    {
        BattleUnitState anchor = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_clear_anchor",
            coord: new Vector2I(4, 3)
        );
        BattleUnitState secondary = SilvermoonSetTestFixture.Enemy(
            "silvermoon_selection_clear_secondary",
            coord: new Vector2I(4, 4)
        );
        using var fixture = new SelectionFixture(anchor, secondary);
        fixture.RuntimeFixture.Learn("mage_arcane_missile");

        fixture.SelectSkill("basic_attack");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Scatter
        );
        fixture.Selection.AttemptBattleMoveTo(anchor.GetAnchorCoord());
        fixture.Selection.AttemptBattleMoveTo(secondary.GetAnchorCoord());
        fixture.Selection.ClearBattleSkillSelection(true);
        _test.True(
            fixture.Port.SelectionState.selected_skill_id == "basic_attack"
                && fixture.Port.SelectionState.selected_equipment_ranged_augment_mode
                    == BattleEquipmentRangedAugmentMode.Scatter
                && fixture.Port.SelectionState.selected_equipment_ranged_augment_anchor_unit_id
                    == ""
                && fixture.Port.SelectionState
                        .selected_equipment_ranged_augment_target_unit_ids.Count
                    == 0
                && fixture.Port.SelectionState.selection_stage
                    == GameRuntimeBattleSelectionStage.Target,
            "第一次Escape取消应从散射预选退回技能目标阶段，并保留当前技能与散射模式。"
        );
        fixture.Selection.ClearBattleSkillSelection(true);
        AssertRangedSelectionCleared(fixture, "第二次Escape取消");
        _test.Eq(
            fixture.Port.SelectionState.selected_skill_id,
            new StringName(""),
            "第二次Escape取消应完全清除当前技能。"
        );

        fixture.SelectSkill("basic_attack");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Focus
        );
        fixture.SelectSkill("mage_arcane_missile");
        AssertRangedSelectionCleared(fixture, "切换技能");

        fixture.SelectSkill("basic_attack");
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Focus
        );
        EquipmentState equippedView = fixture.RuntimeFixture.Source
            .GetEquipmentView()
            .DuplicateState();
        fixture.RuntimeFixture.Source.SetEquipmentView(new EquipmentState());
        fixture.RuntimeFixture.Runtime._unit_factory.RefreshEquipmentProjection(
            fixture.RuntimeFixture.Source
        );
        _test.True(
            !fixture.Selection.GetSelectedEquipmentRangedAugmentSelection().IsValid,
            "装备来源失效后正式查询应返回空齐射选择。"
        );
        AssertRangedSelectionCleared(fixture, "失去装备来源");

        fixture.RuntimeFixture.Source.SetEquipmentView(equippedView);
        fixture.RuntimeFixture.Runtime._unit_factory.RefreshEquipmentProjection(
            fixture.RuntimeFixture.Source
        );
        fixture.Selection.SetSelectedEquipmentRangedAugmentMode(
            BattleEquipmentRangedAugmentMode.Focus
        );
        fixture.Port.SelectionState.ResetForBattleEnd();
        AssertRangedSelectionCleared(fixture, "换战重置");
        _test.Eq(
            fixture.Port.SelectionState.selected_skill_id,
            new StringName(""),
            "换战重置应同时清除技能选择。"
        );
        _test.Eq(
            fixture.Port.SelectionState.last_manual_unit_id,
            new StringName(""),
            "换战重置应清除上一名手动单位。"
        );
    }

    private void AssertRangedSelectionCleared(SelectionFixture fixture, string action)
    {
        GameRuntimeBattleSelectionState state = fixture.Port.SelectionState;
        _test.True(
            state.selected_equipment_ranged_augment_modifier_id == ""
                && state.selected_equipment_ranged_augment_mode
                    == BattleEquipmentRangedAugmentMode.None
                && state.selected_equipment_ranged_augment_anchor_unit_id == ""
                && state.selected_equipment_ranged_augment_target_unit_ids.Count == 0
                && state.selection_stage == GameRuntimeBattleSelectionStage.Target,
            $"{action}应清除modifier、模式、锚点、次目标与选择阶段。"
        );
    }

    private sealed class SelectionFixture : IDisposable
    {
        internal SelectionFixture(params BattleUnitState[] enemies)
        {
            RuntimeFixture = new SilvermoonSetTestFixture();
            RuntimeFixture.Setup(false, enemies);
            Catalog = new SnapshotSkillCatalog(RuntimeFixture.Skills);
            Port = new SilvermoonSelectionPort(RuntimeFixture, Catalog);
            Selection = new GameRuntimeBattleSelection();
            Selection.Setup(Port);
            Port.RefreshSelection = Selection.SyncSelectedBattleSkillState;
            Selection.SyncSelectedBattleSkillState();
        }

        internal SilvermoonSetTestFixture RuntimeFixture { get; }
        internal SnapshotSkillCatalog Catalog { get; }
        internal SilvermoonSelectionPort Port { get; }
        internal GameRuntimeBattleSelection Selection { get; }

        internal void SelectSkill(StringName skillId)
        {
            int slot = Port.FindSkillSlot(skillId);
            if (slot < 0)
                throw new InvalidOperationException($"Missing manual skill slot for {skillId}.");
            BattleSelectionCommandResult result = Selection.SelectBattleSkillSlotTyped(slot);
            if (!result.Ok)
                throw new InvalidOperationException($"Failed to select {skillId}: {result.Message}");
        }

        public void Dispose()
        {
            Selection.Dispose();
            RuntimeFixture.Dispose();
        }
    }

    private sealed class SilvermoonSelectionPort : IGameRuntimeBattleSelectionPort
    {
        private readonly SilvermoonSetTestFixture _fixture;
        private readonly ISkillCatalog _catalog;

        internal SilvermoonSelectionPort(
            SilvermoonSetTestFixture fixture,
            ISkillCatalog catalog
        )
        {
            _fixture = fixture;
            _catalog = catalog;
        }

        internal GameRuntimeBattleSelectionState SelectionState { get; } = new();
        internal int IssueCount { get; private set; }
        internal BattleCommand LastIssuedCommand { get; private set; }
        internal BattleCommand LastPreviewCommand { get; private set; }
        internal Action RefreshSelection { get; set; }

        internal int FindSkillSlot(StringName skillId)
        {
            var service = new BattleSkillAvailabilityService(
                _catalog,
                _fixture.Skills,
                _fixture.Bindings,
                _fixture.Items
            );
            BattleSkillAvailabilityView view = service.BuildView(
                new BattleSkillAvailabilityQuery
                {
                    User = _fixture.Source,
                    IncludeKnownSkills = true,
                    IncludeEquipmentSkills = true,
                    Consumer = BattleSkillAvailabilityConsumer.ManualSelection,
                    WorldStep = GetBattleWorldStep(),
                    BattleState = _fixture.State,
                }
            );
            for (int index = 0; index < view.SkillEntries.Count; index++)
            {
                if (view.SkillEntries[index]?.EntryRef.SkillId == skillId)
                    return index;
            }
            return -1;
        }

        public Vector2I GetBattleSelectedCoord() => SelectionState.battle_selected_coord;
        public BattleUnitState GetManualBattleUnit() => _fixture.Source;
        public BattleUnitState GetRuntimeBattleActiveUnit() => _fixture.Source;
        public BattleUnitState GetRuntimeBattleUnitAtCoord(Vector2I coord) =>
            _fixture.State.GetUnitsTyped().FirstOrDefault(unit => unit?.OccupiesCoord(coord) == true);
        public BattleUnitState GetRuntimeBattleUnitById(StringName unitId) =>
            _fixture.State.GetUnit(unitId);
        public BattleState GetBattleState() => _fixture.State;
        public BattleGridService GetBattleGridService() => _fixture.Runtime.GetGridService();
        public ISkillCatalog GetSkillCatalog() => _catalog;
        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() => _fixture.Bindings;
        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() => _fixture.Items;
        public int GetBattleWorldStep() => _fixture.State.GetEnvironmentSnapshot().WorldStep;
        public BattleEquipmentSpellOptionSnapshot QueryEquipmentSpellOption(
            BattleUnitState unit,
            SkillDefinition skill,
            IReadOnlyList<CombatEffectDefinition> effects
        ) => BattleEquipmentSpellOptionSnapshot.None;
        public IReadOnlyList<BattleEquipmentRangedAugmentOptionSnapshot>
            QueryEquipmentRangedAugmentOptions(
                BattleUnitState unit,
                SkillDefinition skill,
                IReadOnlyList<CombatEffectDefinition> effects,
                BattleUnitState anchor
            ) => _fixture.Runtime.CollectEquipmentRangedAugmentOptions(
                unit,
                skill,
                effects,
                anchor
            );
        public bool CanSelectEquipmentRangedScatterAdditionalTarget(
            BattleUnitState source,
            BattleUnitState anchor,
            BattleUnitState candidate,
            IReadOnlyCollection<StringName> selectedIds,
            int radius
        ) => _fixture.Runtime.CanSelectEquipmentRangedScatterAdditionalTarget(
            source,
            anchor,
            candidate,
            selectedIds,
            radius
        );
        public BattlePreview PreviewBattleCommand(BattleCommand command)
        {
            LastPreviewCommand = command?.Clone();
            return _fixture.Runtime.PreviewCommand(command);
        }
        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => "";
        public BattleRefreshMode IssueBattleCommand(BattleCommand command)
        {
            IssueCount++;
            LastIssuedCommand = command?.Clone();
            using BattleEventBatch batch = _fixture.Runtime.IssueCommand(command);
            return BattleRefreshMode.Full;
        }
        public void RefreshBattleSelectionState() => RefreshSelection?.Invoke();
        public void UpdateStatus(string message) { }
        public string FormatCoord(Vector2I coord) => coord.ToString();
        public bool IsBattleActive() =>
            _fixture.State.PhaseKind != BattlePhaseKind.BattleEnded;

        public StringName GetSelectedSkillId() => SelectionState.selected_skill_id;
        public StringName GetSelectedSkillEntryId() => SelectionState.selected_skill_entry_id;
        public void SetSelectedSkillEntryId(StringName value) =>
            SelectionState.selected_skill_entry_id = value;
        public void SetSelectedSkillId(StringName value) =>
            SelectionState.selected_skill_id = value;
        public StringName GetSelectedSkillVariantId() => SelectionState.selected_skill_variant_id;
        public void SetSelectedSkillVariantId(StringName value) =>
            SelectionState.selected_skill_variant_id = value;
        public StringName GetSelectedEquipmentSpellModifierId() =>
            SelectionState.selected_equipment_spell_modifier_id;
        public void SetSelectedEquipmentSpellModifierId(StringName value) =>
            SelectionState.selected_equipment_spell_modifier_id = value;
        public StringName GetSelectedEquipmentRangedAugmentModifierId() =>
            SelectionState.selected_equipment_ranged_augment_modifier_id;
        public void SetSelectedEquipmentRangedAugmentModifierId(StringName value) =>
            SelectionState.selected_equipment_ranged_augment_modifier_id = value;
        public BattleEquipmentRangedAugmentMode GetSelectedEquipmentRangedAugmentMode() =>
            SelectionState.selected_equipment_ranged_augment_mode;
        public void SetSelectedEquipmentRangedAugmentMode(BattleEquipmentRangedAugmentMode value) =>
            SelectionState.selected_equipment_ranged_augment_mode = value;
        public StringName GetSelectedEquipmentRangedAugmentAnchorUnitId() =>
            SelectionState.selected_equipment_ranged_augment_anchor_unit_id;
        public void SetSelectedEquipmentRangedAugmentAnchorUnitId(StringName value) =>
            SelectionState.selected_equipment_ranged_augment_anchor_unit_id = value;
        public IReadOnlyList<StringName> GetSelectedEquipmentRangedAugmentTargetUnitIds() =>
            SelectionState.selected_equipment_ranged_augment_target_unit_ids;
        public void SetSelectedEquipmentRangedAugmentTargetUnitIds(IEnumerable<StringName> values) =>
            SelectionState.SetEquipmentRangedAugmentTargetUnitIds(values);
        public Vector2I GetQueuedSourceRetreatDirection() =>
            SelectionState.queued_source_retreat_direction;
        public void SetQueuedSourceRetreatDirection(Vector2I value) =>
            SelectionState.queued_source_retreat_direction = value;
        public Vector2I GetQueuedForcedMoveDestinationCoord() =>
            SelectionState.queued_forced_move_destination_coord;
        public void SetQueuedForcedMoveDestinationCoord(Vector2I value) =>
            SelectionState.queued_forced_move_destination_coord = value;
        public int GetSelectedWindupTier() => SelectionState.selected_windup_tier;
        public void SetSelectedWindupTier(int value) =>
            SelectionState.selected_windup_tier = value;
        public GameRuntimeBattleSelectionStage GetSelectionStage() =>
            SelectionState.selection_stage;
        public void SetSelectionStage(GameRuntimeBattleSelectionStage value) =>
            SelectionState.selection_stage = value;
        public StringName GetLastManualUnitId() => SelectionState.last_manual_unit_id;
        public void SetLastManualUnitId(StringName value) =>
            SelectionState.last_manual_unit_id = value;
        public IReadOnlyList<Vector2I> GetTargetCoords() => SelectionState.queued_target_coords;
        public void SetTargetCoords(IEnumerable<Vector2I> values) =>
            SelectionState.SetTargetCoords(values);
        public IReadOnlyList<StringName> GetTargetUnitIds() =>
            SelectionState.queued_target_unit_ids;
        public void SetTargetUnitIds(IEnumerable<StringName> values) =>
            SelectionState.SetTargetUnitIds(values);
        public void SetBattleSelectedCoord(Vector2I value) =>
            SelectionState.battle_selected_coord = value;
    }

    private sealed class SnapshotSkillCatalog : ISkillCatalog
    {
        private readonly IReadOnlyDictionary<StringName, SkillDefinition> _definitions;

        internal SnapshotSkillCatalog(
            IReadOnlyDictionary<StringName, SkillDefinition> definitions
        )
        {
            _definitions = definitions;
        }

        public long GetRevision() => 1;
        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitionsTyped() =>
            _definitions;
        public bool HasSkill(StringName skillId) => _definitions.ContainsKey(skillId);
        public bool TryGetSkillDefinition(
            StringName skillId,
            out SkillDefinition definition
        ) => _definitions.TryGetValue(skillId, out definition);
        public SkillEffectiveCombatDefinition GetEffectiveCombatDefinition(
            StringName skillId,
            int level
        ) => TryGetSkillDefinition(skillId, out SkillDefinition definition)
            ? SkillEffectiveCombatDefinition.BuildUncached(definition, level)
            : SkillEffectiveCombatDefinition.BuildMissing(level);
        public CombatSkillResourceCosts GetEffectiveResourceCostValues(
            StringName skillId,
            int level
        ) => GetEffectiveCombatDefinition(skillId, level).ResourceCosts;
        public int GetEffectiveAttackRollBonus(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).AttackRollBonus;
        public StringName GetEffectiveAreaPattern(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).AreaPattern;
        public int GetEffectiveAreaValue(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).AreaValue;
        public int GetEffectiveRangeValue(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).RangeValue;
        public int GetEffectiveMaxTargetCount(StringName skillId, int level) =>
            GetEffectiveCombatDefinition(skillId, level).MaxTargetCount;
        public IReadOnlyList<CombatCastVariantDefinition> GetUnlockedCastVariantDefinitions(
            StringName skillId,
            int level
        ) => GetEffectiveCombatDefinition(skillId, level).UnlockedCastVariants;
    }
}
