using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_state_cow_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestCowIsolationAcrossRootAndSiblingForks();
            TestDynamicReadViewSeesPostPrivatizationWritesAndDeletions();
            TestFullLogicalQueryContractAndTombstones();
            TestColumnCleanupOwnershipPreservesRootColumns();
            TestBorrowEpochDiagnosticsAndFromDetachedStateGuard();
            TestRootClassificationAutoForkEmptyRootAndFullCopy();
            TestNoReadTimeMutationOnNullEquipmentViewAndPartyBackpack();
            TestTemporaryEdgeSourceDeathInvalidatesPreviewEdgesWithoutTouchingRoot();
            TestContinuationBranchNormalizationIsLazyAndKeepsContracts();
            TestTwoPassBranchSignatureMergesRestoredAndSeparatesSideStateDiffs();
            TestLargeRosterRedirectAndThresholdPathsOnlyOwnAffectedUnits();
            TestPostPreviewLiveMutationDoesNotAffectReturnedDamagePreview();

            RequestTestExit(_test.Finish("BattleState CoW preview regression"));
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"BattleState CoW preview regression crashed: {exception}"
            );
            RequestTestExit(_test.Finish("BattleState CoW preview regression", 1));
        }
    }

    private void TestCowIsolationAcrossRootAndSiblingForks()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out BattleUnitState bystander);
        BattleDetachedPreviewState preview = null;
        BattleDetachedPreviewState siblingA = null;
        BattleDetachedPreviewState siblingB = null;
        try
        {
            root.PutLayeredBarrierField("barrier_1", BuildBarrier("barrier_1", hero.unit_id, new Vector2I(1, 0)));
            root.SetEquipmentTargetMark(BuildMark(hero.unit_id, foe.unit_id, "mark_a"), uniquePerSource: true, out _);
            root.PutTemporaryEdgeFeature(BuildTemporaryWall(new Vector2I(0, 0), Vector2I.Right, hero.unit_id), false, 0);

            preview = BattleDetachedPreviewState.Create(root, hero);
            _test.True(preview.State.HasPreviewBacking, "Root-backed preview must carry preview backing.");
            _test.True(ReferenceEquals(preview.State.PreviewRootState, root), "Overlay preview should point to live root.");
            _test.Eq(preview.State.OwnedUnitOverlayCount, 1, "Only required hero unit should be privatized on Create.");
            _test.Eq(preview.State.OwnedCellOverlayCount, 0, "Zero cells should be privatized on Create.");

            // Pure read-only queries must keep untouched units and cells unprivatized.
            _test.True(preview.State.ContainsUnit(bystander.unit_id), "Read-only ContainsUnit should see root bystander.");
            _test.Eq(preview.State.GetUnitView(bystander.unit_id).CurrentHp, bystander.GetCurrentHp(), "ReadView should read root bystander HP.");
            _test.Eq(preview.State.GetCellView(new Vector2I(2, 0)).BaseTerrain, new StringName("land"), "ReadView should read root cell.");
            _test.Eq(preview.State.OwnedUnitOverlayCount, 1, "ReadView queries must not privatize untouched units.");
            _test.Eq(preview.State.OwnedCellOverlayCount, 0, "ReadView queries must not privatize untouched cells.");

            siblingA = BattleDetachedPreviewState.Fork(preview.State, hero);
            siblingB = BattleDetachedPreviewState.Fork(preview.State, hero);

            // Mutate unit, cell, component, barrier, mark, temp-edge in siblingA only.
            siblingA.State.GetUnitForWrite(hero.unit_id).SetCurrentHp(7);
            siblingA.State.GetUnitForWrite(foe.unit_id).SetCurrentHp(3);
            siblingA.State.GetCellForWrite(new Vector2I(1, 0)).SetBaseTerrain("mud");
            siblingA.State.TryCommitEquipmentPeriodUse("inst_1", "use_1", 2);
            siblingA.State.RemoveLayeredBarrierFieldPayload("barrier_1");
            siblingA.State.RemoveEquipmentTargetMark(hero.unit_id, "eq_1", "bind_1", "mark_a");
            siblingA.State.PutTemporaryEdgeFeature(BuildTemporaryWall(new Vector2I(1, 0), Vector2I.Right, hero.unit_id), false, 0);

            // Root and siblingB must remain completely unaffected.
            _test.Eq(root.GetUnit(hero.unit_id).GetCurrentHp(), 30, "Live root hero HP must be untouched.");
            _test.Eq(root.GetUnit(foe.unit_id).GetCurrentHp(), 25, "Live root foe HP must be untouched.");
            _test.Eq(root.GetCell(new Vector2I(1, 0)).base_terrain, new StringName("land"), "Live root cell terrain must be untouched.");
            _test.Eq(root.GetEquipmentPeriodUses("inst_1", "use_1"), 0, "Live root component usage must be untouched.");
            _test.Eq(root.LayeredBarrierFieldCount, 1, "Live root barrier count must be untouched.");
            _test.Eq(root.EquipmentTargetMarkCount, 1, "Live root target mark count must be untouched.");
            _test.Eq(root.TemporaryEdgeFeatureCount, 1, "Live root temporary edge count must be untouched.");

            _test.Eq(siblingB.State.GetUnitView(hero.unit_id).CurrentHp, 30, "Sibling fork hero HP must be isolated.");
            _test.Eq(siblingB.State.GetUnitView(foe.unit_id).CurrentHp, 25, "Sibling fork foe HP must be isolated.");
            _test.Eq(siblingB.State.GetCellView(new Vector2I(1, 0)).BaseTerrain, new StringName("land"), "Sibling fork cell must be isolated.");
            _test.Eq(siblingB.State.GetEquipmentPeriodUses("inst_1", "use_1"), 0, "Sibling fork component must be isolated.");
            _test.Eq(siblingB.State.LayeredBarrierFieldCount, 1, "Sibling fork barriers must be isolated.");
            _test.Eq(siblingB.State.EquipmentTargetMarkCount, 1, "Sibling fork target marks must be isolated.");
            _test.Eq(siblingB.State.TemporaryEdgeFeatureCount, 1, "Sibling fork temporary edges must be isolated.");
            _test.Eq(siblingB.State.OwnedUnitOverlayCount, 1, "Sibling fork must still not privatize untouched foe/bystander.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(siblingB?.State);
            BattleTestFixture.DisposeBattleState(siblingA?.State);
            BattleTestFixture.DisposeBattleState(preview?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestDynamicReadViewSeesPostPrivatizationWritesAndDeletions()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out _);
        BattleDetachedPreviewState preview = null;
        try
        {
            hero.SetPerBattleChargeTyped("charge_x", 2);
            hero.SetStatusEffect(new BattleStatusEffectState { status_id = "ward", stacks = 3, duration = 20 });

            preview = BattleDetachedPreviewState.Create(root);
            BattleStateReadView stateView = preview.State.AsReadView();

            // Acquire dynamic handles BEFORE any privatization occurs.
            BattleUnitReadView unitHandle = stateView.GetUnit(hero.unit_id);
            BattleUnitReadView aliveHandle = stateView.GetAliveUnit(hero.unit_id);
            BattleStatusReadView statusHandle = unitHandle.GetStatus("ward");
            BattleCellReadView cellHandle = stateView.GetCell(new Vector2I(1, 0));

            _test.Eq(preview.State.OwnedUnitOverlayCount, 0, "Acquiring ReadViews must not privatize units.");
            _test.Eq(preview.State.OwnedCellOverlayCount, 0, "Acquiring ReadViews must not privatize cells.");
            _test.Eq(unitHandle.CurrentHp, 30, "Initial handle HP should read root.");
            _test.Eq(unitHandle.GetPerBattleCharge("charge_x"), 2, "Initial handle charge should read root.");
            _test.Eq(statusHandle.Stacks, 3, "Initial status handle should read root stacks.");
            _test.Eq(cellHandle.BaseTerrain, new StringName("land"), "Initial cell handle should read root terrain.");

            // Privatize & mutate hero and cell on preview.
            BattleUnitState writableHero = preview.State.GetUnitForWrite(hero.unit_id);
            writableHero.SetCurrentHp(12);
            writableHero.SetPerBattleChargeTyped("charge_x", 1);
            writableHero.SetStatusEffect(new BattleStatusEffectState { status_id = "ward", stacks = 1, duration = 20 });

            BattleCellState writableCell = preview.State.GetCellForWrite(new Vector2I(1, 0));
            writableCell.SetBaseTerrain("water");
            writableCell.SetHeightOffset(2);

            // Earlier handles must dynamically reflect privatized values.
            _test.Eq(unitHandle.CurrentHp, 12, "Dynamic unit handle must see post-privatization HP.");
            _test.Eq(unitHandle.GetPerBattleCharge("charge_x"), 1, "Dynamic unit handle must see decremented charge.");
            _test.Eq(statusHandle.Stacks, 1, "Dynamic status handle must see updated stacks.");
            _test.Eq(cellHandle.BaseTerrain, new StringName("water"), "Dynamic cell handle must see post-privatization terrain.");
            _test.Eq(cellHandle.CurrentHeight, 2, "Dynamic cell handle must see post-privatization height.");

            // Mark dead -> aliveHandle becomes invalid, unitHandle sees IsAlive=false.
            writableHero.MarkDead();
            _test.False(aliveHandle.IsValid, "GetAliveUnit dynamic handle must become invalid after MarkDead.");
            _test.True(unitHandle.IsValid && !unitHandle.IsAlive, "GetUnit dynamic handle must remain valid with IsAlive=false.");

            // Remove unit and cell -> handles become invalid.
            _test.True(preview.State.RemoveUnit(hero.unit_id), "Removing unit on preview should succeed.");
            _test.True(preview.State.RemoveCell(new Vector2I(1, 0)), "Removing cell on preview should succeed.");
            _test.False(unitHandle.IsValid, "Removed unit handle must report IsValid=false.");
            _test.False(statusHandle.IsValid, "Removed unit's status handle must report IsValid=false.");
            _test.False(cellHandle.IsValid, "Removed cell handle must report IsValid=false.");

            // Re-add same keys -> handles dynamically resolve new objects.
            BattleUnitState reborn = BattleTestFixture.BuildUnit(hero.unit_id, "player", new Vector2I(0, 0));
            reborn.SetCurrentHp(19);
            preview.State.SetUnit(reborn);
            BattleCellState rebuiltCell = BuildCell(new Vector2I(1, 0), "mud");
            preview.State.SetCell(rebuiltCell);

            _test.True(unitHandle.IsValid && unitHandle.CurrentHp == 19, "Re-added unit must resolve through original handle.");
            _test.True(aliveHandle.IsValid, "Re-added alive unit must resolve through original alive handle.");
            _test.True(cellHandle.IsValid && cellHandle.BaseTerrain == "mud", "Re-added cell must resolve through original cell handle.");

            // Verify root was untouched.
            _test.Eq(root.GetUnit(hero.unit_id).GetCurrentHp(), 30, "Root unit HP must stay 30.");
            _test.Eq(root.GetUnit(hero.unit_id).GetPerBattleChargeTyped("charge_x"), 2, "Root unit charge must stay 2.");
            _test.Eq(root.GetCell(new Vector2I(1, 0)).base_terrain, new StringName("land"), "Root cell terrain must stay land.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(preview?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestFullLogicalQueryContractAndTombstones()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out BattleUnitState bystander);
        BattleDetachedPreviewState preview = null;
        BattleDetachedPreviewState forked = null;
        try
        {
            preview = BattleDetachedPreviewState.Create(root, hero);
            _test.Eq(preview.State.UnitCount, 3, "Overlay override must not double-count hero.");
            _test.Eq(preview.State.CellCount, root.CellCount, "CellCount must reflect root cells.");
            _test.Eq(preview.State.GetUnitIdsTyped().Count, 3, "GetUnitIdsTyped must return unique merged IDs.");
            _test.Eq(preview.State.UnitIndex.Count, 3, "UnitIndex must expose merged logical count.");
            _test.Eq(preview.State.CellIndex.Count, root.CellCount, "CellIndex must expose merged logical count.");

            // Add new unit & remove root unit.
            BattleUnitState summon = BattleTestFixture.BuildUnit("summon_1", "player", new Vector2I(2, 1));
            preview.State.SetUnit(summon);
            _test.Eq(preview.State.UnitCount, 4, "Adding new unit increments logical UnitCount.");
            _test.True(preview.State.ContainsUnit("summon_1"), "ContainsUnit sees newly added unit.");

            _test.True(preview.State.RemoveUnit(bystander.unit_id), "Removing root unit via tombstone should return true.");
            _test.False(preview.State.RemoveUnit(bystander.unit_id), "Removing already tombstoned unit should return false.");
            _test.False(preview.State.ContainsUnit(bystander.unit_id), "Tombstoned unit must not read through from root.");
            _test.Eq(preview.State.UnitCount, 3, "Tombstoned unit decrements UnitCount.");
            _test.False(preview.State.GetUnitIdsTyped().Contains(bystander.unit_id), "GetUnitIdsTyped must omit tombstoned unit.");
            _test.False(preview.State.UnitIndex.ContainsKey(bystander.unit_id), "UnitIndex must omit tombstoned unit.");

            // Fork preserves tombstone; passing tombstoned unit as required resurrects it in child only.
            forked = BattleDetachedPreviewState.Fork(preview.State, bystander);
            _test.True(forked.State.ContainsUnit(bystander.unit_id), "Fork with required unit must clear parent tombstone.");
            _test.False(preview.State.ContainsUnit(bystander.unit_id), "Parent preview tombstone must remain intact.");

            // ClearUnits / ClearCells must hide all root entries without touching root.
            preview.State.ClearUnits();
            preview.State.ClearCells();
            _test.Eq(preview.State.UnitCount, 0, "ClearUnits must hide root units.");
            _test.Eq(preview.State.CellCount, 0, "ClearCells must hide root cells.");
            _test.False(preview.State.ContainsUnit(foe.unit_id), "Cleared preview must not read through root units.");
            _test.False(preview.State.ContainsCell(new Vector2I(0, 0)), "Cleared preview must not read through root cells.");
            _test.Eq(root.UnitCount, 3, "Live root UnitCount must remain 3.");
            _test.True(root.CellCount > 0, "Live root CellCount must remain intact.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(forked?.State);
            BattleTestFixture.DisposeBattleState(preview?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestColumnCleanupOwnershipPreservesRootColumns()
    {
        BattleState root = BuildBoardWithUnits(out _, out _, out _);
        BattleDetachedPreviewState defaultPreview = null;
        BattleDetachedPreviewState borrowedColPreview = null;
        using var grid = new BattleGridService();
        try
        {
            Vector2I targetCoord = new(1, 0);
            BattleCellState rootSurface = root.GetCell(targetCoord);
            rootSurface.terrain_effect_ids.Add("mire_static");
            rootSurface.prop_ids.Add("boulder_prop");
            rootSurface.timed_terrain_effects.Add(new BattleTerrainEffectState
            {
                field_instance_id = "field_root_1",
                effect_id = "burning_ground",
                remaining_tu = 50,
                move_cost_delta = 1,
            });
            root.RebuildCellColumns();
            _test.True(root.CellColumnCount > 0, "Root should have populated cell columns.");

            // 1. Default preview preserves Phase 0 CellColumnCount == 0 while SyncColumnFromSurfaceCell stays isolated.
            defaultPreview = BattleDetachedPreviewState.Create(root);
            _test.Eq(defaultPreview.State.CellColumnCount, 0, "Default preview preserves Phase 0 CellColumnCount == 0.");
            grid.SetHeightOffset(defaultPreview.State, targetCoord, 2);
            _test.Eq(defaultPreview.State.CellColumnCount, 1, "SyncColumnFromSurfaceCell writes private column overlay.");
            defaultPreview.State.RemoveCellColumnPayload(targetCoord);
            defaultPreview.State.ReplaceCellColumns(null);
            defaultPreview.State.ClearBattleTopology();

            // 2. Borrowed-column preview reads through root columns and must never dispose root column graphs.
            borrowedColPreview = BattleDetachedPreviewState.CreateWithBorrowedColumns(root);
            _test.Eq(borrowedColPreview.State.CellColumnCount, root.CellColumnCount, "Borrowed-column preview should read logical column count.");
            grid.SyncColumnFromSurfaceCell(borrowedColPreview.State, targetCoord);
            borrowedColPreview.State.RemoveCellColumnPayload(targetCoord);
            borrowedColPreview.State.ReplaceCellColumns(null);
            borrowedColPreview.State.ClearBattleTopology();
            BattleTestFixture.DisposeBattleState(borrowedColPreview.State);
            borrowedColPreview = null;

            // Verify root's cell column contents (timed_terrain_effects, prop_ids, terrain_effect_ids) are 100% intact.
            IReadOnlyDictionary<Vector2I, List<BattleCellState>> rootCols = root.ProjectCellColumnsTyped();
            _test.True(rootCols.TryGetValue(targetCoord, out List<BattleCellState> col) && col != null && col.Count > 0,
                "Root cell column must survive preview column cleanup.");
            if (col != null && col.Count > 0)
            {
                BattleCellState top = col[^1];
                _test.True(top.terrain_effect_ids.Contains("mire_static"), "Root column terrain_effect_ids must remain intact.");
                _test.True(top.prop_ids.Contains("boulder_prop"), "Root column prop_ids must remain intact.");
                _test.Eq(top.timed_terrain_effects.Count, 1, "Root column timed_terrain_effects count must remain intact.");
                if (top.timed_terrain_effects.Count == 1)
                {
                    _test.Eq(top.timed_terrain_effects[0].field_instance_id, new StringName("field_root_1"),
                        "Root column timed_terrain_effects element must remain intact.");
                    _test.Eq(top.timed_terrain_effects[0].effect_id, new StringName("burning_ground"),
                        "Root column timed_terrain_effects effect_id must remain intact.");
                }
            }
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(borrowedColPreview?.State);
            BattleTestFixture.DisposeBattleState(defaultPreview?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestBorrowEpochDiagnosticsAndFromDetachedStateGuard()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out _);
        BattleDetachedPreviewState preview = null;
        try
        {
            preview = BattleDetachedPreviewState.Create(root);

            if (BattlePreviewCopyDiagnostics.IsBorrowDiagnosticsEnabled)
            {
                // FromDetachedState must reject a live root without preview backing.
                bool rejectedLive = false;
                try
                {
                    _ = BattleDamagePreviewWorkingSet.FromDetachedState(hero, foe, root);
                }
                catch (InvalidOperationException)
                {
                    rejectedLive = true;
                }
                _test.True(rejectedLive, "FromDetachedState must reject a live root under MAGIC_PREVIEW_BORROW_DIAGNOSTICS.");

                // Mutating live root via BattleState write must trip borrow epoch check on subsequent preview read-through.
                uint epochBefore = root.CaptureRootWriteEpoch();
                BattleCellState extraCell = BuildCell(new Vector2I(9, 9), "land");
                root.SetCell(extraCell);
                _test.True(root.CaptureRootWriteEpoch() != epochBefore, "Root BattleState write must increment _rootWriteEpoch.");

                bool threwOnStaleBorrow = false;
                try
                {
                    _ = preview.State.ContainsUnit(foe.unit_id);
                }
                catch (InvalidOperationException)
                {
                    threwOnStaleBorrow = true;
                }
                _test.True(threwOnStaleBorrow, "Reading through preview after live root write must throw under MAGIC_PREVIEW_BORROW_DIAGNOSTICS.");
            }
            else
            {
                // Non-diagnostic builds still accept valid detached states cleanly.
                BattleDamagePreviewWorkingSet ws = BattleDamagePreviewWorkingSet.FromDetachedState(
                    preview.GetUnit(hero.unit_id),
                    preview.GetUnit(foe.unit_id),
                    preview.State
                );
                _test.True(ws != null, "FromDetachedState should wrap a valid detached preview state.");
            }
        }
        finally
        {
            // Clear preview topology without reading through stale epoch, then dispose root.
            preview?.State?.ClearBattleTopology();
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestRootClassificationAutoForkEmptyRootAndFullCopy()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out BattleUnitState bystander);
        BattleDetachedPreviewState overlay = null;
        BattleDetachedPreviewState autoForkFromOverlay = null;
        BattleDetachedPreviewState fullCopy = null;
        BattleDetachedPreviewState autoForkFromFullCopy = null;
        BattleDetachedPreviewState emptyRoot = null;
        BattleUnitState heroOverride = null;
        try
        {
            // 1. Overlay from live root.
            overlay = BattleDetachedPreviewState.Create(root, hero);
            _test.True(ReferenceEquals(overlay.State.PreviewRootState, root), "Overlay borrows live root.");
            _test.Eq(overlay.State.OwnedUnitOverlayCount, 1, "Overlay starts with only required unit.");

            // 2. Create(overlay) auto-Forks instead of borrowing overlay as root.
            autoForkFromOverlay = BattleDetachedPreviewState.Create(overlay.State);
            _test.True(ReferenceEquals(autoForkFromOverlay.State.PreviewRootState, root),
                "Auto-Fork from overlay must share live root, never borrow the overlay preview.");
            overlay.State.GetUnitForWrite(hero.unit_id).SetCurrentHp(5);
            _test.Eq(autoForkFromOverlay.State.GetUnitView(hero.unit_id).CurrentHp, 30,
                "Post-fork writes to parent overlay must not leak into auto-forked child.");

            // 3. CreateFullCopy(overlay) reads overlay read-only without privatizing untouched units/cells.
            int overlayUnitsBefore = overlay.State.OwnedUnitOverlayCount;
            int overlayCellsBefore = overlay.State.OwnedCellOverlayCount;
            fullCopy = BattleDetachedPreviewState.CreateFullCopy(overlay.State);
            _test.Eq(overlay.State.OwnedUnitOverlayCount, overlayUnitsBefore,
                "CreateFullCopy must not privatize untouched units on preview source.");
            _test.Eq(overlay.State.OwnedCellOverlayCount, overlayCellsBefore,
                "CreateFullCopy must not privatize untouched cells on preview source.");
            _test.True(fullCopy.State.HasPreviewBacking && fullCopy.State.IsFullCopyPreview,
                "CreateFullCopy product must be marked as a preview state with preview backing.");
            _test.True(fullCopy.State.PreviewRootState == null,
                "CreateFullCopy product must have null PreviewRootState.");
            _test.Eq(fullCopy.State.GetUnitView(hero.unit_id).CurrentHp, 5,
                "CreateFullCopy must preserve overlay's modified hero HP.");
            _test.Eq(fullCopy.State.UnitCount, 3, "CreateFullCopy must contain all visible units.");

            // 4. Create(fullCopy) auto-Forks (never borrows fullCopy).
            autoForkFromFullCopy = BattleDetachedPreviewState.Create(fullCopy.State);
            fullCopy.State.GetUnitForWrite(foe.unit_id).SetCurrentHp(2);
            _test.Eq(autoForkFromFullCopy.State.GetUnitView(foe.unit_id).CurrentHp, 25,
                "Post-fork writes to CreateFullCopy product must not leak into nested preview.");

            // 5. Empty-root (null source) deduplicates required units with last-wins semantics.
            heroOverride = hero.DuplicateForPreview();
            heroOverride.SetCurrentHp(11);
            emptyRoot = BattleDetachedPreviewState.Create(null, hero, foe, heroOverride);
            _test.True(emptyRoot.State.HasPreviewBacking && emptyRoot.State.PreviewRootState == null,
                "Null-source preview must be empty-root.");
            _test.Eq(emptyRoot.State.UnitCount, 2, "Duplicate required unit IDs must be deduplicated.");
            _test.Eq(emptyRoot.State.GetUnitView(hero.unit_id).CurrentHp, 11,
                "Last-wins required unit override must win during deduplication.");
            _test.False(emptyRoot.State.ContainsUnit(bystander.unit_id),
                "Empty-root preview must not see live battle bystanders.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(heroOverride);
            BattleTestFixture.DisposeBattleState(emptyRoot?.State);
            BattleTestFixture.DisposeBattleState(autoForkFromFullCopy?.State);
            BattleTestFixture.DisposeBattleState(fullCopy?.State);
            BattleTestFixture.DisposeBattleState(autoForkFromOverlay?.State);
            BattleTestFixture.DisposeBattleState(overlay?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestNoReadTimeMutationOnNullEquipmentViewAndPartyBackpack()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out _, out _);
        BattleDetachedPreviewState preview = null;
        try
        {
            hero.equipment_view = null;
            hero.equipment_view_initialized = false;
            root.party_backpack_view = null;

            preview = BattleDetachedPreviewState.Create(root);
            EquipmentState dupEquip = preview.State.GetUnitView(hero.unit_id).DuplicateEquipmentView();
            WarehouseState dupBackpack = preview.State.AsReadView().DuplicatePartyBackpackView();
            WarehouseState previewWritableBackpack = preview.State.GetPartyBackpackView();

            _test.True(dupEquip != null, "DuplicateEquipmentView should return an empty EquipmentState when source is null.");
            _test.True(dupBackpack != null, "DuplicatePartyBackpackView should return an empty WarehouseState when source is null.");
            _test.True(previewWritableBackpack != null, "Preview GetPartyBackpackView should return a private WarehouseState.");
            _test.True(hero.equipment_view == null, "Read-through DuplicateEquipmentView must NOT initialize root unit equipment_view.");
            _test.True(root.party_backpack_view == null, "Preview backpack reads/writes must NOT initialize root party_backpack_view.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(preview?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestTemporaryEdgeSourceDeathInvalidatesPreviewEdgesWithoutTouchingRoot()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out _, out _);
        BattleDetachedPreviewState preview = null;
        try
        {
            var edgeService = new BattleEdgeService();
            root.PutTemporaryEdgeFeature(
                BuildTemporaryWall(new Vector2I(1, 0), Vector2I.Right, hero.unit_id),
                refreshExisting: false,
                maxActiveEdges: 0
            );
            _test.False(
                edgeService.IsTraversableBetween(root, new Vector2I(1, 0), new Vector2I(2, 0)),
                "Live root edge should be blocked by living caster's temporary wall."
            );
            IReadOnlyDictionary<Vector3I, BattleEdgeFaceState> rootEdgeCache = root.ProjectRuntimeEdgeFaces();

            preview = BattleDetachedPreviewState.Create(root, hero);
            _test.True(
                ReferenceEquals(preview.State.ProjectRuntimeEdgeFaces(), rootEdgeCache),
                "Unmodified preview should initially reuse live root edge cache."
            );

            // Kill caster directly via BattleUnitState.MarkDead() (which bypasses BattleState write APIs).
            preview.State.GetUnitForWrite(hero.unit_id).MarkDead();

            _test.True(
                edgeService.IsTraversableBetween(preview.State, new Vector2I(1, 0), new Vector2I(2, 0)),
                "Killing temporary-wall source in preview must invalidate borrowed edge cache and remove the wall."
            );
            _test.False(
                ReferenceEquals(preview.State.ProjectRuntimeEdgeFaces(), rootEdgeCache),
                "Preview must rebuild into its own private edge cache after source death."
            );

            // Live root edge cache and dirty bit must remain 100% untouched.
            _test.False(root.runtime_edges_dirty, "Live root runtime_edges_dirty must remain false.");
            _test.True(
                ReferenceEquals(root.ProjectRuntimeEdgeFaces(), rootEdgeCache),
                "Live root edge cache reference must remain unchanged."
            );
            _test.False(
                edgeService.IsTraversableBetween(root, new Vector2I(1, 0), new Vector2I(2, 0)),
                "Live root temporary wall must remain active."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(preview?.State);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestContinuationBranchNormalizationIsLazyAndKeepsContracts()
    {
        BattleState root = BuildBoardWithUnits(
            out BattleUnitState hero,
            out BattleUnitState foe,
            out _
        );
        BattleDamagePreviewWorkingSet workingSet = null;
        BattleState initialWorkingState = null;
        BattleDetachedPreviewState deterministic = null;
        BattleDetachedPreviewState first = null;
        BattleDetachedPreviewState second = null;
        BattleDetachedPreviewState equivalentFirst = null;
        BattleDetachedPreviewState equivalentSecond = null;
        try
        {
            workingSet = BattleDamagePreviewWorkingSet.CreateDetached(hero, foe, root);
            initialWorkingState = workingSet.BattleState;
            BattlePreviewCopyDiagnostics.Reset();
            workingSet.ReplaceContinuationBranches(
                new BattleFatalInterceptPreviewBranch[]
                {
                    null,
                    new()
                    {
                        ProbabilityBasisPoints = 0,
                        BattleState = workingSet.BattleState,
                        SourceUnit = workingSet.SourcePreview,
                        TargetUnit = workingSet.TargetPreview,
                    },
                }
            );
            _test.False(
                workingSet.HasContinuationState,
                "Zero valid continuations must clear continuation state."
            );
            _test.Eq(
                workingSet.ContinuationBranches.Count,
                0,
                "Zero valid continuations must remain empty when consumed."
            );
            if (BattlePreviewCopyDiagnostics.IsEnabled)
            {
                _test.Eq(
                    BattlePreviewCopyDiagnostics.Capture().SignatureUnitsSerialized,
                    0L,
                    "Replacing and reading zero valid continuations must not build a signature."
                );
            }

            deterministic = BattleDetachedPreviewState.Fork(
                workingSet.BattleState,
                hero,
                foe
            );
            var deterministicInput = new BattleFatalInterceptPreviewBranch
            {
                ProbabilityBasisPoints = 2500,
                BattleState = deterministic.State,
                SourceUnit = deterministic.GetUnit(hero.unit_id),
                TargetUnit = deterministic.GetUnit(foe.unit_id),
                Intercepted = true,
                WinningBindingId = "lazy_deterministic_binding",
            };

            BattlePreviewCopyDiagnostics.Reset();
            workingSet.ReplaceContinuationBranches(new[] { deterministicInput });
            BattlePreviewCopyDiagnosticsSnapshot afterSingleReplace =
                BattlePreviewCopyDiagnostics.Capture();
            IReadOnlyList<BattleFatalInterceptPreviewBranch> deterministicBranches =
                workingSet.ContinuationBranches;
            BattlePreviewCopyDiagnosticsSnapshot afterSingleRead =
                BattlePreviewCopyDiagnostics.Capture();

            if (BattlePreviewCopyDiagnostics.IsEnabled)
            {
                _test.Eq(
                    afterSingleReplace.SignatureUnitsSerialized,
                    0L,
                    "Replacing one valid continuation must not build a branch signature."
                );
                _test.Eq(
                    afterSingleRead.SignatureUnitsSerialized,
                    0L,
                    "Reading one valid continuation must not build a branch signature."
                );
            }
            _test.Eq(
                deterministicBranches.Count,
                1,
                "One valid continuation must remain one continuation."
            );
            _test.False(
                ReferenceEquals(deterministicBranches[0], deterministicInput),
                "Continuation replacement must retain its defensive branch copy."
            );
            _test.Eq(
                deterministicBranches[0].ProbabilityBasisPoints,
                10000,
                "One valid continuation must receive the missing probability remainder."
            );
            _test.True(
                ReferenceEquals(workingSet.BattleState, deterministic.State)
                    && ReferenceEquals(
                        workingSet.SourcePreview,
                        deterministicInput.SourceUnit
                    )
                    && ReferenceEquals(
                        workingSet.TargetPreview,
                        deterministicInput.TargetUnit
                    ),
                "A deterministic continuation must still advance the mutable working state."
            );

            first = BattleDetachedPreviewState.Fork(
                workingSet.BattleState,
                workingSet.SourcePreview,
                workingSet.TargetPreview
            );
            second = BattleDetachedPreviewState.Fork(
                workingSet.BattleState,
                workingSet.SourcePreview,
                workingSet.TargetPreview
            );
            var firstInput = new BattleFatalInterceptPreviewBranch
            {
                ProbabilityBasisPoints = 3000,
                BattleState = first.State,
                SourceUnit = first.GetUnit(hero.unit_id),
                TargetUnit = first.GetUnit(foe.unit_id),
                WinningBindingId = "lazy_first_binding",
            };
            var secondInput = new BattleFatalInterceptPreviewBranch
            {
                ProbabilityBasisPoints = 7000,
                BattleState = second.State,
                SourceUnit = second.GetUnit(hero.unit_id),
                TargetUnit = second.GetUnit(foe.unit_id),
                WinningBindingId = "lazy_second_binding",
            };

            BattlePreviewCopyDiagnostics.Reset();
            workingSet.ReplaceContinuationBranches(new[] { firstInput, secondInput });
            BattlePreviewCopyDiagnosticsSnapshot afterMultipleReplace =
                BattlePreviewCopyDiagnostics.Capture();
            _test.True(
                workingSet.HasContinuationState,
                "Pending lazy continuations must remain observable without forcing signatures."
            );
            BattlePreviewCopyDiagnosticsSnapshot afterHasStateRead =
                BattlePreviewCopyDiagnostics.Capture();
            if (BattlePreviewCopyDiagnostics.IsEnabled)
            {
                _test.Eq(
                    afterMultipleReplace.SignatureUnitsSerialized,
                    0L,
                    "Replacing multiple continuations must defer branch signatures."
                );
                _test.Eq(
                    afterHasStateRead.SignatureUnitsSerialized,
                    0L,
                    "HasContinuationState must not consume pending branch signatures."
                );
            }

            // Pending copies retain branch-local state references until the next segment consumes them.
            first.GetUnit(foe.unit_id).SetCurrentHp(13);
            BattleState distinctSummaryState = workingSet.BattleState;
            BattlePreviewCopyDiagnosticsSnapshot afterDistinctStateRead =
                BattlePreviewCopyDiagnostics.Capture();
            _test.True(
                ReferenceEquals(distinctSummaryState, deterministic.State),
                "A cheap proof of distinct branches must retain the existing summary owner."
            );
            if (BattlePreviewCopyDiagnostics.IsEnabled)
            {
                _test.Eq(
                    afterDistinctStateRead.SignatureUnitsSerialized,
                    0L,
                    "Reading summary state must skip signatures when target HP proves branches distinct."
                );
            }

            IReadOnlyList<BattleFatalInterceptPreviewBranch> normalized =
                workingSet.ContinuationBranches;
            BattlePreviewCopyDiagnosticsSnapshot afterMultipleRead =
                BattlePreviewCopyDiagnostics.Capture();
            if (BattlePreviewCopyDiagnostics.IsEnabled)
            {
                _test.True(
                    afterMultipleRead.SignatureUnitsSerialized > 0,
                    "The first continuation consumer must build deferred branch signatures."
                );
            }
            _test.Eq(normalized.Count, 2, "Distinct lazy continuations must remain distinct.");
            _test.True(
                ReferenceEquals(normalized[0].BattleState, first.State)
                    && ReferenceEquals(normalized[1].BattleState, second.State),
                "Lazy normalization must preserve first-seen branch order and mutable states."
            );
            _test.False(
                ReferenceEquals(normalized[0], firstInput)
                    || ReferenceEquals(normalized[1], secondInput),
                "Lazy normalization must not expose caller-owned branch containers."
            );
            _test.Eq(
                normalized[0].ProbabilityBasisPoints,
                3000,
                "Lazy normalization must preserve the first branch probability."
            );
            _test.Eq(
                normalized[1].ProbabilityBasisPoints,
                7000,
                "Lazy normalization must preserve the second branch probability."
            );

            BattleRootDamageCommandState promotedRootDamage =
                workingSet.RootDamageState.Clone();
            equivalentFirst = BattleDetachedPreviewState.Fork(
                workingSet.BattleState,
                workingSet.SourcePreview,
                workingSet.TargetPreview
            );
            equivalentSecond = BattleDetachedPreviewState.Fork(
                workingSet.BattleState,
                workingSet.SourcePreview,
                workingSet.TargetPreview
            );
            var equivalentFirstInput = new BattleFatalInterceptPreviewBranch
            {
                ProbabilityBasisPoints = 4500,
                BattleState = equivalentFirst.State,
                SourceUnit = equivalentFirst.GetUnit(hero.unit_id),
                TargetUnit = equivalentFirst.GetUnit(foe.unit_id),
                RootDamageState = promotedRootDamage,
            };
            var equivalentSecondInput = new BattleFatalInterceptPreviewBranch
            {
                ProbabilityBasisPoints = 5500,
                BattleState = equivalentSecond.State,
                SourceUnit = equivalentSecond.GetUnit(hero.unit_id),
                TargetUnit = equivalentSecond.GetUnit(foe.unit_id),
                RootDamageState = promotedRootDamage,
            };

            BattlePreviewCopyDiagnostics.Reset();
            workingSet.ReplaceContinuationBranches(
                new[] { equivalentFirstInput, equivalentSecondInput }
            );
            BattlePreviewCopyDiagnosticsSnapshot afterEquivalentReplace =
                BattlePreviewCopyDiagnostics.Capture();
            BattleUnitState promotedSource = workingSet.SourcePreview;
            BattlePreviewCopyDiagnosticsSnapshot afterPromotedSourceRead =
                BattlePreviewCopyDiagnostics.Capture();
            if (BattlePreviewCopyDiagnostics.IsEnabled)
            {
                _test.Eq(
                    afterEquivalentReplace.SignatureUnitsSerialized,
                    0L,
                    "Equivalent branches must remain lazy until summary state is consumed."
                );
                _test.True(
                    afterPromotedSourceRead.SignatureUnitsSerialized > 0,
                    "An uncertain summary-state read must resolve deferred equivalence."
                );
            }
            _test.True(
                ReferenceEquals(promotedSource, equivalentFirstInput.SourceUnit)
                    && ReferenceEquals(
                        workingSet.TargetPreview,
                        equivalentFirstInput.TargetUnit
                    )
                    && ReferenceEquals(workingSet.BattleState, equivalentFirst.State)
                    && ReferenceEquals(workingSet.RootDamageState, promotedRootDamage),
                "Equivalent branches must promote the first merged branch before summary fields are returned."
            );
            _test.Eq(
                workingSet.ContinuationBranches.Count,
                1,
                "Equivalent branches consumed through summary state must remain one continuation."
            );
            _test.Eq(
                workingSet.ContinuationBranches[0].ProbabilityBasisPoints,
                10000,
                "Equivalent summary branches must conserve their merged probability."
            );
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(equivalentSecond?.State);
            BattleTestFixture.DisposeBattleState(equivalentFirst?.State);
            BattleTestFixture.DisposeBattleState(second?.State);
            BattleTestFixture.DisposeBattleState(first?.State);
            BattleTestFixture.DisposeBattleState(deterministic?.State);
            BattleTestFixture.DisposeBattleState(initialWorkingState);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestTwoPassBranchSignatureMergesRestoredAndSeparatesSideStateDiffs()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out BattleUnitState bystander);
        BattleDamagePreviewWorkingSet workingSet = null;
        BattleDetachedPreviewState branchA = null;
        BattleDetachedPreviewState branchB = null;
        BattleDetachedPreviewState branchC = null;
        BattleDetachedPreviewState branchD = null;
        BattleDetachedPreviewState observed = null;
        BattleDetachedPreviewState unobserved = null;
        try
        {
            workingSet = BattleDamagePreviewWorkingSet.CreateDetached(hero, foe, root);

            // Case 1: Branch A mutates bystander then restores it to root value; Branch B never touches bystander.
            // Two-pass key union must merge A and B without privatizing bystander on B.
            branchA = BattleDetachedPreviewState.Fork(workingSet.BattleState, hero, foe);
            branchB = BattleDetachedPreviewState.Fork(workingSet.BattleState, hero, foe);
            BattleUnitState aBystander = branchA.State.GetUnitForWrite(bystander.unit_id);
            int origHp = aBystander.GetCurrentHp();
            aBystander.SetCurrentHp(1);
            aBystander.SetCurrentHp(origHp);

            int bOverlayBefore = branchB.State.OwnedUnitOverlayCount;
            workingSet.ReplaceContinuationBranches(new[]
            {
                new BattleFatalInterceptPreviewBranch
                {
                    ProbabilityBasisPoints = 4000,
                    BattleState = branchA.State,
                    SourceUnit = branchA.GetUnit(hero.unit_id),
                    TargetUnit = branchA.GetUnit(foe.unit_id),
                },
                new BattleFatalInterceptPreviewBranch
                {
                    ProbabilityBasisPoints = 6000,
                    BattleState = branchB.State,
                    SourceUnit = branchB.GetUnit(hero.unit_id),
                    TargetUnit = branchB.GetUnit(foe.unit_id),
                },
            });
            _test.Eq(branchB.State.OwnedUnitOverlayCount, bOverlayBefore,
                "Signature build must not privatize untouched units on Branch B.");
            _test.Eq(workingSet.ContinuationBranches.Count, 1,
                "Restored-to-root branch and untouched branch must merge into 1 branch.");
            _test.Eq(workingSet.ContinuationBranches[0].ProbabilityBasisPoints, 10000,
                "Merged branch probability must sum to 10000.");

            // Case 2: Identical units, but Branch C adds an equipment target mark while Branch D does not -> must stay separate!
            branchC = BattleDetachedPreviewState.Fork(workingSet.BattleState, hero, foe);
            branchD = BattleDetachedPreviewState.Fork(workingSet.BattleState, hero, foe);
            branchC.State.SetEquipmentTargetMark(BuildMark(hero.unit_id, foe.unit_id, "diff_mark"), uniquePerSource: true, out _);

            workingSet.ReplaceContinuationBranches(new[]
            {
                new BattleFatalInterceptPreviewBranch
                {
                    ProbabilityBasisPoints = 3500,
                    BattleState = branchC.State,
                    SourceUnit = branchC.GetUnit(hero.unit_id),
                    TargetUnit = branchC.GetUnit(foe.unit_id),
                },
                new BattleFatalInterceptPreviewBranch
                {
                    ProbabilityBasisPoints = 6500,
                    BattleState = branchD.State,
                    SourceUnit = branchD.GetUnit(hero.unit_id),
                    TargetUnit = branchD.GetUnit(foe.unit_id),
                },
            });
            _test.Eq(workingSet.ContinuationBranches.Count, 2,
                "Branches differing in equipment target marks must NOT be erroneously merged.");
            _test.Eq(
                workingSet.ContinuationBranches[0].ProbabilityBasisPoints
                    + workingSet.ContinuationBranches[1].ProbabilityBasisPoints,
                10000,
                "Separate branches must conserve total probability."
            );

            using var grid = new BattleGridService();
            observed = BattleObservationRules.CreateObservedPreviewState(root, grid, hero);
            unobserved = BattleDetachedPreviewState.Create(root);
            var observedBranch = new BattleFatalInterceptPreviewBranch { BattleState = observed.State };
            var unobservedBranch = new BattleFatalInterceptPreviewBranch { BattleState = unobserved.State };
            var scope = BattleDamagePreviewBranchSignature.BuildScope(new[]
            {
                observedBranch, unobservedBranch,
            });
            _test.True(BattleDamagePreviewBranchSignature.Build(observedBranch, scope)
                != BattleDamagePreviewBranchSignature.Build(unobservedBranch, scope),
                "A branch with frozen observations must remain distinct from one using live observation rules.");
            _test.Eq(observed.State.OwnedUnitOverlayCount, 0,
                "Serializing borrowed observations must keep the observed roster borrowed.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(unobserved?.State);
            BattleTestFixture.DisposeBattleState(observed?.State);
            BattleTestFixture.DisposeBattleState(branchD?.State);
            BattleTestFixture.DisposeBattleState(branchC?.State);
            BattleTestFixture.DisposeBattleState(branchB?.State);
            BattleTestFixture.DisposeBattleState(branchA?.State);
            BattleTestFixture.DisposeBattleState(workingSet?.BattleState);
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestPostPreviewLiveMutationDoesNotAffectReturnedDamagePreview()
    {
        BattleState root = BuildBoardWithUnits(out BattleUnitState hero, out BattleUnitState foe, out _);
        try
        {
            var resolver = new BattleDamageResolver();
            CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                damageTag: "fire",
                power: 10
            );
            BattleDamagePreviewResult previewResult = resolver.PreviewDamageEffectTyped(
                hero,
                foe,
                effect,
                DamageResolutionContext.Empty().WithBattleState(root),
                BattleDamagePreviewRollMode.Average,
                BattleDamagePreviewSaveMode.Expected
            );
            int hpDamageBefore = previewResult.HpDamage;
            int postSaveBefore = previewResult.PostSaveDamage;

            // Mutate live battle state AFTER preview returned.
            hero.SetCurrentHp(1);
            foe.SetCurrentHp(1);
            foe.MarkDead();
            root.RemoveUnit(foe.unit_id);

            _test.Eq(previewResult.HpDamage, hpDamageBefore, "Post-preview live mutation must not alter returned HpDamage.");
            _test.Eq(previewResult.PostSaveDamage, postSaveBefore, "Post-preview live mutation must not alter returned PostSaveDamage.");
        }
        finally
        {
            BattleTestFixture.DisposeBattleState(root);
        }
    }

    private void TestLargeRosterRedirectAndThresholdPathsOnlyOwnAffectedUnits()
    {
        var attacker = BattleTestFixture.BuildUnit("cow_attacker", "player", new(0, 0));
        var target = BattleTestFixture.BuildUnit("cow_target", "enemy", new(1, 0), currentHp: 25);
        var protector = BattleTestFixture.BuildUnit("cow_protector", "enemy", new(1, 1), currentHp: 40);
        var enemies = new List<BattleUnitState> { target, protector };
        for (int i = 0; i < 10; i++)
            enemies.Add(BattleTestFixture.BuildUnit($"cow_bystander_{i}", "enemy", new(3 + i % 5, i / 5)));

        using var fixture = BattleTestFixture.CreateFlatBattle(
            "cow_large_equipment_preview", new(8, 3), new[] { attacker }, enemies);
        BattleState root = fixture.State;
        BattleDamageResolver resolver = fixture.Runtime.GetDamageResolver();
        CombatEffectDefinition effect = TestSkillDefinitionProjection.BuildEffect(
            "damage", damageTag: "physical_blunt", power: 6);
        var context = new BattleAiContext { unit_state = attacker };
        var guard = new BattleAiMutationGuard();

        var canonical = BattleDamagePreviewWorkingSet.CreateDetached(attacker, target, root);
        try
        {
            _test.True(guard.Capture(context, root), "Capture the root before canonical preview.");
            var result = resolver.PreviewDamageEffectOnWorkingSetTyped(
                canonical,
                effect,
                DamageResolutionContext.Empty()
                    .WithBattleState(canonical.BattleState)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithDetachedPreviewMode());
            _test.Eq(result.HpDamage, 6, "Canonical preview must resolve damage on the large roster.");
            _test.Eq(canonical.BattleState.OwnedUnitOverlayCount, 2,
                "Canonical damage preview must own only attacker and target.");
            AssertRootUnchanged(guard, context, "Canonical damage preview");
        }
        finally { BattleTestFixture.DisposeBattleState(canonical.BattleState); }

        const string redirectSourceKey = "cow_redirect_source";
        protector.EquipmentDefenseState.Sources = new[]
        {
            new BattleEquipmentDefenseSource(
                redirectSourceKey,
                "cow_redirect_binding",
                new EquipmentDamageRedirectDefenseDefinition
                {
                    ProfileId = "cow_redirect_profile",
                    ReplacementGroupId = "cow_redirect_group",
                    ActivationSkillId = "cow_redirect_prepare",
                    TargetRadius = 1,
                },
                "cow_redirect_instance"),
        };
        protector.EquipmentDefenseState.Preparations[redirectSourceKey] =
            new BattleEquipmentDefensePreparation("cow_redirect_prepare", target.unit_id);

        var redirect = BattleDetachedPreviewState.Create(root, target);
        BattleUnitState detachedAttacker = attacker.DuplicateForPreview();
        try
        {
            _test.True(guard.Capture(context, root), "Capture the root before entering the redirect path.");
            _test.Eq(redirect.State.OwnedUnitOverlayCount, 1, "Protector must start borrowed.");
            resolver.ResolveEffects(
                detachedAttacker,
                redirect.GetUnit(target.unit_id),
                new[] { effect },
                DamageResolutionContext.Empty()
                    .WithBattleState(redirect.State)
                    .WithDamageOriginKind(BattleDamageOriginKind.MainDirectEffect)
                    .WithDetachedPreviewMode());
            _test.Eq(redirect.State.OwnedUnitOverlayCount, 2,
                "Redirect must materialize only the protector in addition to the target.");
            _test.Eq(redirect.GetUnit(protector.unit_id).GetCurrentHp(), 34,
                "Redirect must apply damage to the private protector.");
            AssertRootUnchanged(guard, context, "Redirect preview");
        }
        finally
        {
            BattleTestFixture.DisposeBattleUnit(detachedAttacker);
            BattleTestFixture.DisposeBattleState(redirect.State);
        }

        var thresholdProfile = new EquipmentTemporaryHitPointDefinition
        {
            ProfileId = "cow_threshold_pool",
            Trigger = EquipmentTemporaryHitPointTriggerKind.DamageThreshold,
            Radius = 1,
            MaxTargets = 1,
            ThresholdPercent = 50,
            Minimum = 7,
            Maximum = 7,
            DurationTu = 100,
            ReplacementGroupId = "cow_threshold_group",
            UsageKey = "cow_threshold_usage",
            UsagePeriod = EquipmentAbilityUsagePeriodKind.PerBattle,
            MaxUses = 1,
            PerBattleScopeId = "cow_threshold_scope",
        };
        BattleTestFixture.PublishEquipmentAbilityBinding(fixture.Runtime, new EquipmentAbilityBindingDefinition
        {
            BindingId = "cow_threshold_binding",
            Profiles = EquipmentAbilityBindingProfileSet.Of(new[] { thresholdProfile }),
        });
        protector.ReplaceEquipmentAbilityProjectionTyped(
            new[]
            {
                new BattleEquipmentAbilitySourceState
                {
                    EffectiveInstanceKey = "cow_threshold_source",
                    EquipmentDefId = "cow_threshold_item",
                    SourceEquipmentInstanceId = "cow_threshold_instance",
                    SourceKind = EquipmentAbilitySourceKind.PlayerPersistentEquipment,
                    AbilityIds = new List<StringName> { "cow_threshold_binding" },
                },
            },
            Array.Empty<BattleTemporalProgressModifierState>());

        var threshold = BattleDetachedPreviewState.Create(root, target);
        try
        {
            _test.True(guard.Capture(context, root), "Capture the root before the threshold reaction.");
            _test.Eq(threshold.State.OwnedUnitOverlayCount, 1, "Threshold holder must start borrowed.");
            BattleUnitState hurt = threshold.GetUnit(target.unit_id);
            hurt.SetCurrentHp(12);
            fixture.Runtime.GetEquipmentAbilityRuntimeService().ResolveDamageTakenFinalized(
                new BattleEquipmentAbilityDamageAppliedContext
                {
                    SourceUnit = hurt,
                    TargetUnit = attacker,
                    BattleState = threshold.State,
                    RawDamage = 1,
                    HpDamage = 1,
                    HpBefore = 13,
                    DamageTag = "physical_blunt",
                    IsPreview = true,
                    IsBranchLocalProjection = true,
                });
            _test.Eq(threshold.State.OwnedUnitOverlayCount, 2,
                "The threshold reaction must materialize only the protector in addition to the target.");
            _test.Eq(BattleTemporaryHitPointService.Read(hurt, 0).Remaining, 7,
                "The threshold reaction must grant temporary HP on the private target.");
            _test.Eq(threshold.GetUnit(protector.unit_id).GetPerBattleChargeTyped(
                    "equipment_scope::cow_threshold_scope::cow_threshold_usage", 1),
                0, "Threshold reaction must consume the private protector's allowance.");
            AssertRootUnchanged(guard, context, "Threshold preview");
        }
        finally { BattleTestFixture.DisposeBattleState(threshold.State); }
    }

    private void AssertRootUnchanged(BattleAiMutationGuard guard, BattleAiContext context, string operation)
    {
        List<string> violations = guard.ValidateTyped(context);
        _test.Eq(violations.Count, 0, $"{operation} mutated the root: {string.Join(" | ", violations)}");
        guard.Clear();
    }

    private static BattleState BuildBoardWithUnits(
        out BattleUnitState hero,
        out BattleUnitState foe,
        out BattleUnitState bystander
    )
    {
        var state = new BattleState
        {
            battle_id = "cow_preview_test",
            map_size = new Vector2I(4, 2),
        };
        var cells = new List<BattleCellState>();
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                cells.Add(BuildCell(new Vector2I(x, y), "land"));
            }
        }
        state.SetCells(cells, rebuildColumns: true);

        hero = BattleTestFixture.BuildUnit("hero", "player", new Vector2I(0, 0));
        hero.attribute_snapshot.SetValue("hp_max", 30);
        hero.SetCurrentHp(30);
        foe = BattleTestFixture.BuildUnit("foe", "enemy", new Vector2I(1, 0));
        foe.attribute_snapshot.SetValue("hp_max", 25);
        foe.SetCurrentHp(25);
        bystander = BattleTestFixture.BuildUnit("bystander", "enemy", new Vector2I(3, 1));
        bystander.attribute_snapshot.SetValue("hp_max", 40);
        bystander.SetCurrentHp(40);

        state.SetUnit(hero);
        state.SetUnit(foe);
        state.SetUnit(bystander);
        state.ally_unit_ids.Add(hero.unit_id);
        state.enemy_unit_ids.Add(foe.unit_id);
        state.enemy_unit_ids.Add(bystander.unit_id);
        return state;
    }

    private static BattleCellState BuildCell(
        Vector2I coord,
        StringName baseTerrain,
        int baseHeight = 0
    )
    {
        var cell = new BattleCellState();
        cell.SetCoord(coord);
        cell.SetBaseTerrain(baseTerrain);
        cell.SetBaseHeight(baseHeight);
        cell.SetPassable(true);
        return cell;
    }

    private static BattleBarrierInstanceState BuildBarrier(
        StringName id,
        StringName sourceUnitId,
        Vector2I anchor
    ) =>
        new()
        {
            BarrierInstanceId = id,
            ProfileId = "test_barrier",
            SourceUnitId = sourceUnitId,
            AnchorCoord = anchor,
            RadiusCells = 1,
            AreaPattern = "diamond",
            RemainingTu = 100,
        };

    private static BattleEquipmentTargetMarkState BuildMark(
        StringName sourceUnitId,
        StringName targetUnitId,
        StringName stateKey
    ) =>
        new()
        {
            SourceUnitId = sourceUnitId,
            TargetUnitId = targetUnitId,
            SourceEquipmentInstanceId = "eq_1",
            BindingId = "bind_1",
            StateKey = stateKey,
            Stacks = 1,
            ExpiresAtTu = 100,
        };

    private static BattleTemporaryEdgeFeatureState BuildTemporaryWall(
        Vector2I origin,
        Vector2I direction,
        StringName sourceUnitId
    ) =>
        new()
        {
            OriginCoord = origin,
            Direction = direction,
            SourceUnitId = sourceUnitId,
            BindingId = "wall_bind",
            ActionId = "wall_action",
            CreatedAtTu = 0,
            ExpiresAtTu = 100,
            Feature = BattleEdgeFeatureState.MakeWall(),
        };
}
