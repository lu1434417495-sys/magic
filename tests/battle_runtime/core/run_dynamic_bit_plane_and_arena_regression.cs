using System;
using System.Collections.Generic;
using System.Numerics;
using Godot;

public partial class run_dynamic_bit_plane_and_arena_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            TestDynamicBitPlaneArbitraryWidthsAndSimdParity();
            TestDynamicBitPlaneTailMaskAndWrapExisting();
            TestDynamicBitPlane2DAndGridHelper();
            TestDynamicBitPlaneDisposeIdempotency();
            TestTransientEvalArenaExceptionSafetyAndReuse();
            TestReusableStampArrayResetAndWrapAround();
            TestRadixBucketQueueMonotoneAndWrapAround();
            TestDualRevisionSplitSemantics();
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure($"DynamicBitPlane and TransientEvalArena regression crashed: {exception}");
            _test.Fail($"Unhandled exception: {exception}");
        }

        RequestTestExit(_test.Finish("DynamicBitPlane and TransientEvalArena regression"));
    }

    private void TestDynamicBitPlaneArbitraryWidthsAndSimdParity()
    {
        int[] widths = { 0, 1, 7, 63, 64, 65, 128, 255, 256, 257, 2500, 5000 };
        var rng = new Random(20261125);

        foreach (int width in widths)
        {
            bool[] refA = new bool[width];
            bool[] refB = new bool[width];
            bool[] refOr = new bool[width];
            bool[] refAnd = new bool[width];
            bool[] refAndNot = new bool[width];
            bool[] refNot = new bool[width];

            DynamicBitPlane planeA = DynamicBitPlane.Rent(width);
            DynamicBitPlane planeB = DynamicBitPlane.Rent(width);
            DynamicBitPlane work = DynamicBitPlane.Rent(width);
            try
            {
                _test.Eq(planeA.BitCapacity, width, $"Rent({width}) should preserve BitCapacity.");
                _test.Eq(planeA.WordCount, width == 0 ? 0 : (width + 63) >> 6, $"Rent({width}) should compute exact WordCount.");
                _test.False(planeA.Any(), $"Freshly rented plane ({width}) should be empty.");
                _test.Eq(planeA.PopCount(), 0, $"Freshly rented plane ({width}) should have PopCount 0.");
                _test.Eq(planeA.NextSetBit(0), -1, $"Freshly rented plane ({width}) should have NextSetBit(0) == -1.");

                int expectedIntersection = 0;
                for (int i = 0; i < width; i++)
                {
                    bool a = (rng.Next(3) == 0) || i == 0 || i == width - 1 || (i % 64 == 63);
                    bool b = (rng.Next(3) == 0) || i == width - 1 || (i % 64 == 0);
                    refA[i] = a;
                    refB[i] = b;
                    refOr[i] = a | b;
                    refAnd[i] = a & b;
                    refAndNot[i] = a & !b;
                    refNot[i] = !a;
                    if (a && b)
                        expectedIntersection++;

                    if (a)
                        planeA.Set(i);
                    if (b)
                        planeB.Set(i);
                }

                // ClearBit check on a sample index when width > 0
                if (width > 0)
                {
                    int toggleIndex = width / 2;
                    planeA.Set(toggleIndex);
                    _test.True(planeA.Test(toggleIndex), $"Test({toggleIndex}) after Set should be true for width={width}.");
                    planeA.ClearBit(toggleIndex);
                    _test.False(planeA.Test(toggleIndex), $"Test({toggleIndex}) after ClearBit should be false for width={width}.");
                    if (refA[toggleIndex])
                        planeA.Set(toggleIndex);
                }

                AssertMatchesReference(in planeA, refA, $"initial A width={width}");
                AssertMatchesReference(in planeB, refB, $"initial B width={width}");

                _test.Eq(
                    planeA.CountIntersection(in planeB),
                    expectedIntersection,
                    $"CountIntersection should match reference without mutating planes (width={width})."
                );
                AssertMatchesReference(in planeA, refA, $"A unchanged after CountIntersection width={width}");
                AssertMatchesReference(in planeB, refB, $"B unchanged after CountIntersection width={width}");

                // OrWith
                work.CopyFrom(in planeA);
                work.OrWith(in planeB);
                AssertMatchesReference(in work, refOr, $"OrWith width={width}");

                // AndWith
                work.CopyFrom(in planeA);
                work.AndWith(in planeB);
                AssertMatchesReference(in work, refAnd, $"AndWith width={width}");

                // AndNotWith
                work.CopyFrom(in planeA);
                work.AndNotWith(in planeB);
                AssertMatchesReference(in work, refAndNot, $"AndNotWith width={width}");

                // Not
                work.CopyFrom(in planeA);
                work.Not();
                AssertMatchesReference(in work, refNot, $"Not width={width}");

                // SetAll tail masking
                work.SetAll();
                _test.Eq(work.PopCount(), width, $"SetAll().PopCount() must equal exact width={width}.");
                _test.Eq(work.Any(), width > 0, $"SetAll().Any() must match width > 0 for width={width}.");
                int iteratedAll = 0;
                for (int bit = work.NextSetBit(0); bit >= 0; bit = work.NextSetBit(bit + 1))
                {
                    _test.Eq(bit, iteratedAll, $"SetAll NextSetBit sequence mismatch at {iteratedAll} for width={width}.");
                    iteratedAll++;
                }
                _test.Eq(iteratedAll, width, $"SetAll NextSetBit count must equal width={width}.");

                // Clear
                work.Clear();
                _test.False(work.Any(), $"Clear() should leave Any()==false for width={width}.");
                _test.Eq(work.PopCount(), 0, $"Clear() should leave PopCount()==0 for width={width}.");
            }
            finally
            {
                planeA.Dispose();
                planeB.Dispose();
                work.Dispose();
            }
        }
    }

    private void TestDynamicBitPlaneTailMaskAndWrapExisting()
    {
        // Buffer has dirty bits above BitCapacity (65 bits -> 2 words, only bit 0 of word 1 is valid).
        ulong[] dirtyBuffer = { 0UL, ulong.MaxValue ^ 1UL };
        DynamicBitPlane wrapped = DynamicBitPlane.WrapExisting(dirtyBuffer, 65);
        try
        {
            _test.False(wrapped.Any(), "WrapExisting must ignore unused high tail bits in Any().");
            _test.Eq(wrapped.PopCount(), 0, "WrapExisting must ignore unused high tail bits in PopCount().");
            _test.Eq(wrapped.NextSetBit(0), -1, "WrapExisting must ignore unused high tail bits in NextSetBit().");

            wrapped.Set(64);
            _test.True(wrapped.Any(), "Bit 64 should be visible in 65-bit wrapped plane.");
            _test.Eq(wrapped.PopCount(), 1, "PopCount should be 1 when only bit 64 is set.");
            _test.Eq(wrapped.NextSetBit(0), 64, "NextSetBit(0) should return 64.");
            _test.Eq(wrapped.NextSetBit(65), -1, "NextSetBit(65) should return -1.");
        }
        finally
        {
            wrapped.Dispose();
        }
    }

    private void TestDynamicBitPlane2DAndGridHelper()
    {
        const int width = 50;
        const int height = 50;
        DynamicBitPlane flat = DynamicBitPlane.Rent(width * height);
        DynamicBitPlaneGrid grid = DynamicBitPlaneGrid.Rent(width, height);
        try
        {
            flat.Set(0, 0, width);
            flat.Set(49, 49, width);
            flat.Set(17, 31, width);
            _test.True(flat.Test(0, 0, width), "2D Set/Test at (0,0) should succeed.");
            _test.True(flat.Test(49, 49, width), "2D Set/Test at (49,49) should succeed.");
            _test.True(flat.Test(17, 31, width), "2D Set/Test at (17,31) should succeed.");
            _test.Eq(flat.PopCount(), 3, "Flat 2D plane should have 3 set bits.");

            flat.ClearBit(17, 31, width);
            _test.False(flat.Test(17, 31, width), "2D ClearBit at (17,31) should clear bit.");
            _test.Eq(flat.PopCount(), 2, "Flat 2D plane should have 2 set bits after ClearBit.");

            grid.Set(12, 34);
            grid.Set(49, 0);
            _test.True(grid.InBounds(12, 34), "Grid InBounds(12,34) should be true.");
            _test.False(grid.InBounds(50, 0), "Grid InBounds(50,0) should be false.");
            _test.True(grid.Test(12, 34), "DynamicBitPlaneGrid.Test(12,34) should be true.");
            _test.Eq(grid.PopCount(), 2, "DynamicBitPlaneGrid.PopCount() should be 2.");
            grid.ClearBit(12, 34);
            _test.False(grid.Test(12, 34), "DynamicBitPlaneGrid.ClearBit(12,34) should clear bit.");
        }
        finally
        {
            flat.Dispose();
            grid.Dispose();
        }
    }

    private void TestDynamicBitPlaneDisposeIdempotency()
    {
        DynamicBitPlane plane = DynamicBitPlane.Rent(130);
        plane.Set(129);
        plane.Dispose();
        _test.True(plane.IsDisposed, "Plane should report IsDisposed after first Dispose.");
        plane.Dispose();
        _test.True(plane.IsDisposed, "Second Dispose should remain idempotent without throwing.");

        bool threwDisposed = false;
        try
        {
            plane.Test(0);
        }
        catch (ObjectDisposedException)
        {
            threwDisposed = true;
        }
        _test.True(threwDisposed, "Accessing a disposed DynamicBitPlane should throw ObjectDisposedException.");
    }

    private void TestTransientEvalArenaExceptionSafetyAndReuse()
    {
        var arena = new TransientEvalArena();
        try
        {
            bool caughtSimulatedError = false;
            try
            {
                try
                {
                    int[] ints = arena.RentIntArray(128, clear: true);
                    short[] shorts = arena.RentShortArray(64, clear: true);
                    ushort[] ushorts = arena.RentUShortArray(64, clear: true);
                    ulong[] ulongs = arena.RentUlongArray(16, clear: true);
                    byte[] bytes = arena.RentByteArray(256, clear: true);
                    DynamicBitPlane bitPlane = arena.RentBitPlane(2500);

                    _test.True(ints.Length >= 128, "RentIntArray should return at least requested length.");
                    _test.True(shorts.Length >= 64, "RentShortArray should return at least requested length.");
                    _test.True(ushorts.Length >= 64, "RentUShortArray should return at least requested length.");
                    _test.True(ulongs.Length >= 16, "RentUlongArray should return at least requested length.");
                    _test.True(bytes.Length >= 256, "RentByteArray should return at least requested length.");
                    _test.Eq(bitPlane.BitCapacity, 2500, "RentBitPlane should return exact requested BitCapacity.");
                    _test.False(bitPlane.IsOwned, "Arena-rented DynamicBitPlane should be non-owning so arena controls return.");
                    _test.Eq(arena.ActiveRentalCount, 6, "Arena should track all 6 active rentals including bit plane backing.");

                    bitPlane.Set(0);
                    bitPlane.Set(2499);
                    _test.Eq(bitPlane.PopCount(), 2, "Arena-rented bit plane should be functional before exception.");

                    throw new InvalidOperationException("Simulated mid-evaluation failure.");
                }
                finally
                {
                    arena.ReturnAll();
                }
            }
            catch (InvalidOperationException)
            {
                caughtSimulatedError = true;
            }

            _test.True(caughtSimulatedError, "Simulated exception should propagate out of try/finally.");
            _test.Eq(arena.ActiveRentalCount, 0, "ReturnAll() in finally must return every rental even after exception.");

            // Arena remains reusable after ReturnAll() before Dispose().
            DynamicBitPlane reusedPlane = arena.RentBitPlane(65);
            int[] zeroLen = arena.RentIntArray(0);
            _test.Eq(zeroLen.Length, 0, "RentIntArray(0) should return empty array without tracking a rental.");
            _test.Eq(arena.ActiveRentalCount, 1, "Reused arena should track only non-empty rentals.");
            reusedPlane.Set(64);
            _test.True(reusedPlane.Test(64), "Reused arena bit plane should work cleanly.");
        }
        finally
        {
            arena.Dispose();
        }

        _test.True(arena.IsDisposed, "Arena should be marked disposed.");
        _test.Eq(arena.ActiveRentalCount, 0, "Dispose() must leave ActiveRentalCount == 0.");
        arena.Dispose();
    }

    private void TestReusableStampArrayResetAndWrapAround()
    {
        using var stamps = new ReusableStampArray(32);
        stamps.Mark(0);
        stamps.Mark(15);
        stamps.Mark(31);
        _test.True(stamps.IsMarked(0), "Index 0 should be marked.");
        _test.True(stamps.IsMarked(15), "Index 15 should be marked.");
        _test.False(stamps.IsMarked(14), "Index 14 should not be marked.");

        stamps.Unmark(15);
        _test.False(stamps.IsMarked(15), "Unmark(15) should clear mark.");

        // O(1) reset
        int stampBefore = stamps.CurrentStamp;
        stamps.NextStamp();
        _test.Eq(stamps.CurrentStamp, stampBefore + 1, "NextStamp should increment stamp by 1.");
        _test.False(stamps.IsMarked(0), "Index 0 should be cleared after NextStamp.");
        _test.False(stamps.IsMarked(31), "Index 31 should be cleared after NextStamp.");

        // Grow capacity while preserving current marks
        stamps.Mark(5);
        stamps.EnsureCapacity(2500);
        _test.True(stamps.Capacity >= 2500, "EnsureCapacity(2500) should expand capacity.");
        _test.True(stamps.IsMarked(5), "Existing mark should survive EnsureCapacity growth.");
        _test.False(stamps.IsMarked(2499), "Newly expanded indices should start unmarked.");

        // Wrap-around at int.MaxValue
        stamps.SetStampForTesting(int.MaxValue);
        stamps.Mark(0);
        stamps.Mark(1234);
        stamps.Mark(2499);
        _test.True(stamps.IsMarked(1234), "Index 1234 should be marked at int.MaxValue stamp.");

        stamps.NextStamp();
        _test.Eq(stamps.CurrentStamp, 1, "NextStamp at int.MaxValue must wrap back to 1.");
        _test.False(stamps.IsMarked(0), "Wrap-around must clear previously marked index 0.");
        _test.False(stamps.IsMarked(1234), "Wrap-around must clear previously marked index 1234.");
        _test.False(stamps.IsMarked(2499), "Wrap-around must clear previously marked index 2499.");

        stamps.Mark(1234);
        _test.True(stamps.IsMarked(1234), "Marking after wrap-around should work cleanly.");
    }

    private void TestRadixBucketQueueMonotoneAndWrapAround()
    {
        // 1. Circular ring wrap-around without resizing: maxStepCost=8 across costs 0..500
        using (var queue = new RadixBucketQueue(maxStepCost: 8, initialEntryCapacity: 16))
        {
            int initialBucketCount = queue.BucketCount;
            int lastPoppedCost = -1;
            int poppedCount = 0;

            queue.Push(0, 0);
            int nextNodeId = 1;
            while (queue.TryPop(out int node, out int cost))
            {
                _test.True(
                    cost >= lastPoppedCost,
                    $"Monotone wrap-around pop must be non-decreasing: prev={lastPoppedCost}, curr={cost}."
                );
                lastPoppedCost = cost;
                poppedCount++;

                if (cost < 500)
                {
                    int step1 = (node % 4) + 1;
                    int step2 = (node % 7) + 2;
                    if (cost + step1 <= 500 && nextNodeId < 600)
                        queue.Push(nextNodeId++, cost + step1);
                    if (cost + step2 <= 500 && nextNodeId < 600)
                        queue.Push(nextNodeId++, cost + step2);
                }
            }

            _test.Eq(poppedCount, nextNodeId, "Queue should pop every pushed node exactly once.");
            _test.Eq(
                queue.BucketCount,
                initialBucketCount,
                "Monotone Dijkstra within maxStepCost should wrap around without resizing buckets."
            );
            _test.True(queue.IsEmpty, "Queue should be empty after draining.");
        }

        // 2. Wide cost spread 0..500 pushed out-of-order all at once -> dynamic ring growth + exact non-decreasing order
        using (var queue = new RadixBucketQueue(maxStepCost: 16, initialEntryCapacity: 32))
        {
            var rng = new Random(991177);
            var expectedCosts = new List<int>();
            for (int i = 0; i <= 500; i++)
            {
                int c = rng.Next(0, 501);
                queue.Push(i, c);
                expectedCosts.Add(c);
            }
            // Ensure boundary costs 0 and 500 are explicitly present
            queue.Push(1000, 0);
            expectedCosts.Add(0);
            queue.Push(1001, 500);
            expectedCosts.Add(500);

            expectedCosts.Sort();

            var actualCosts = new List<int>(expectedCosts.Count);
            while (queue.TryPop(out int _, out int cost))
                actualCosts.Add(cost);

            _test.Eq(actualCosts.Count, expectedCosts.Count, "Wide-spread queue should pop exact number of elements.");
            for (int i = 0; i < expectedCosts.Count; i++)
            {
                if (actualCosts[i] != expectedCosts[i])
                {
                    _test.Fail($"Wide-spread RadixBucketQueue cost mismatch at index {i}: actual={actualCosts[i]} expected={expectedCosts[i]}.");
                    break;
                }
            }

            // Clear and reuse check
            queue.Push(42, 123);
            queue.Clear();
            _test.True(queue.IsEmpty, "Clear() should empty the queue.");
            _test.False(queue.TryPop(out int _, out int _), "TryPop() after Clear() should return false.");
            queue.Push(7, 9);
            _test.True(queue.TryPop(out int reusedNode, out int reusedCost), "Queue should be reusable after Clear().");
            _test.Eq(reusedNode, 7, "Reused node mismatch.");
            _test.Eq(reusedCost, 9, "Reused cost mismatch.");
        }
    }

    private void TestDualRevisionSplitSemantics()
    {
        BattleState state = BattleTestFixture.BuildFlatState("dual_revision_split", new Vector2I(5, 5));
        var grid = new BattleGridService();
        BattleUnitState u1 = BattleTestFixture.BuildUnit("u1", "player", new Vector2I(1, 1), currentAp: 2, currentHp: 30);
        BattleUnitState u2 = BattleTestFixture.BuildUnit("u2", "player", new Vector2I(3, 1), currentAp: 2, currentHp: 30);
        BattleTestFixture.InstallUnits(state, new[] { u1, u2 }, Array.Empty<BattleUnitState>());

        AssertRevisionSumInvariant(state, "after initial setup");

        // 1. Unit move bumps ONLY OccupancyRevision, NOT TerrainTopologyRevision.
        long terrainBefore = state.TerrainTopologyRevision;
        long occBefore = state.OccupancyRevision;
        _test.True(grid.MoveUnit(state, u1, new Vector2I(2, 1)), "MoveUnit should succeed on flat open grid.");
        _test.Eq(state.TerrainTopologyRevision, terrainBefore, "MoveUnit must not bump TerrainTopologyRevision.");
        _test.True(state.OccupancyRevision > occBefore, "MoveUnit must bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after MoveUnit");

        // 2. Unit spawn (SetUnit) bumps ONLY OccupancyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        BattleUnitState u3 = BattleTestFixture.BuildUnit("u3", "hostile", new Vector2I(4, 4), currentAp: 2, currentHp: 20);
        state.SetUnit(u3);
        grid.SetOccupant(state, new Vector2I(4, 4), u3.unit_id);
        _test.Eq(state.TerrainTopologyRevision, terrainBefore, "SetUnit/SetOccupant without temp edges must not bump TerrainTopologyRevision.");
        _test.True(state.OccupancyRevision > occBefore, "SetUnit/SetOccupant must bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after SetUnit");

        // 3. Position swap bumps ONLY OccupancyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        BattlePositionSwapPlan swapPlan = BattlePositionSwapRules.BuildPlan(state, grid, u1, u2);
        _test.True(swapPlan.Allowed, "Position swap between two adjacent allies should be allowed.");
        _test.True(BattlePositionSwapRules.Commit(state, grid, u1, u2, swapPlan), "Position swap commit should succeed.");
        _test.Eq(state.TerrainTopologyRevision, terrainBefore, "Position swap must not bump TerrainTopologyRevision.");
        _test.True(state.OccupancyRevision > occBefore, "Position swap must bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after PositionSwap");

        // 4. Unit removal (no unit-bound temporary edge) bumps ONLY OccupancyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        grid.ClearUnitOccupancy(state, u3);
        _test.True(state.RemoveUnit(u3.unit_id), "RemoveUnit(u3) should succeed.");
        _test.Eq(state.TerrainTopologyRevision, terrainBefore, "RemoveUnit without unit-bound temp edge must not bump TerrainTopologyRevision.");
        _test.True(state.OccupancyRevision > occBefore, "RemoveUnit must bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after RemoveUnit(u3)");

        // 5. SetBaseTerrain bumps TerrainTopologyRevision (and not OccupancyRevision).
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        _test.True(
            grid.SetBaseTerrain(state, new Vector2I(0, 0), BattleTerrainRules.ToStringName(BattleTerrainKind.ShallowWater)),
            "SetBaseTerrain should succeed."
        );
        _test.True(state.TerrainTopologyRevision > terrainBefore, "SetBaseTerrain must bump TerrainTopologyRevision.");
        _test.Eq(state.OccupancyRevision, occBefore, "SetBaseTerrain must not bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after SetBaseTerrain");

        // 6. SetHeightOffset and ApplyHeightDelta bump TerrainTopologyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        _test.True(grid.SetHeightOffset(state, new Vector2I(0, 0), 2), "SetHeightOffset should succeed.");
        _test.True(state.TerrainTopologyRevision > terrainBefore, "SetHeightOffset must bump TerrainTopologyRevision.");
        _test.Eq(state.OccupancyRevision, occBefore, "SetHeightOffset must not bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after SetHeightOffset");

        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        _test.True(grid.ApplyHeightDelta(state, new Vector2I(0, 0), -1), "ApplyHeightDelta should succeed.");
        _test.True(state.TerrainTopologyRevision > terrainBefore, "ApplyHeightDelta must bump TerrainTopologyRevision.");
        _test.Eq(state.OccupancyRevision, occBefore, "ApplyHeightDelta must not bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after ApplyHeightDelta");

        // 7. PutTemporaryEdgeFeature bumps TerrainTopologyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        var tempEdge = new BattleTemporaryEdgeFeatureState
        {
            OriginCoord = new Vector2I(1, 1),
            Direction = Vector2I.Right,
            SourceUnitId = u1.unit_id,
            BindingId = "dual_rev_bind",
            ActionId = "dual_rev_action",
            CreatedAtTu = 0,
            ExpiresAtTu = 10,
            Feature = new BattleEdgeFeatureState
            {
                feature_kind = "wall",
                blocks_move = true,
                state_tag = "wall",
            },
        };
        _test.True(state.PutTemporaryEdgeFeature(tempEdge, refreshExisting: true, maxActiveEdges: 4), "PutTemporaryEdgeFeature should succeed.");
        _test.True(state.TerrainTopologyRevision > terrainBefore, "PutTemporaryEdgeFeature must bump TerrainTopologyRevision.");
        _test.Eq(state.OccupancyRevision, occBefore, "PutTemporaryEdgeFeature must not bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after PutTemporaryEdgeFeature");

        // 8. Removing a unit that owns a unit-bound temporary edge bumps BOTH TerrainTopologyRevision and OccupancyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        _test.True(state.RemoveUnit(u1.unit_id), "RemoveUnit(u1) with unit-bound temp edge should succeed.");
        _test.True(state.TerrainTopologyRevision > terrainBefore, "Removing unit-bound temp-edge source must bump TerrainTopologyRevision.");
        _test.True(state.OccupancyRevision > occBefore, "Removing unit-bound temp-edge source must also bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after RemoveUnit(u1 temp-edge source)");

        // 9. RemoveExpiredTemporaryEdgeFeatures bumps TerrainTopologyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        int expiredRemoved = state.RemoveExpiredTemporaryEdgeFeatures();
        _test.True(expiredRemoved > 0, "RemoveExpiredTemporaryEdgeFeatures should prune orphaned temporary edge.");
        _test.True(state.TerrainTopologyRevision > terrainBefore, "RemoveExpiredTemporaryEdgeFeatures must bump TerrainTopologyRevision.");
        _test.Eq(state.OccupancyRevision, occBefore, "RemoveExpiredTemporaryEdgeFeatures must not bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after RemoveExpiredTemporaryEdgeFeatures");

        // 10. Mutation snapshot emits all three keys with exact values.
        StableMap snapshotMap = BattleStateFieldsSnapshot.Capture(state).ToStableMap();
        _test.True(
            snapshotMap.TryGet("terrain_topology_revision", out StableValue snapTerrain)
            && snapTerrain.ScalarEquals(StableValue.FromInteger(state.TerrainTopologyRevision)),
            "Mutation snapshot must emit exact terrain_topology_revision."
        );
        _test.True(
            snapshotMap.TryGet("occupancy_revision", out StableValue snapOcc)
            && snapOcc.ScalarEquals(StableValue.FromInteger(state.OccupancyRevision)),
            "Mutation snapshot must emit exact occupancy_revision."
        );
        _test.True(
            snapshotMap.TryGet("movement_geometry_revision", out StableValue snapMov)
            && snapMov.ScalarEquals(StableValue.FromInteger(state.MovementGeometryRevision)),
            "Mutation snapshot must emit exact movement_geometry_revision == sum."
        );

        // 11. ClearBattleTopology bumps BOTH TerrainTopologyRevision and OccupancyRevision.
        terrainBefore = state.TerrainTopologyRevision;
        occBefore = state.OccupancyRevision;
        state.ClearBattleTopology();
        _test.True(state.TerrainTopologyRevision > terrainBefore, "ClearBattleTopology must bump TerrainTopologyRevision.");
        _test.True(state.OccupancyRevision > occBefore, "ClearBattleTopology must bump OccupancyRevision.");
        AssertRevisionSumInvariant(state, "after ClearBattleTopology");
    }

    private void AssertRevisionSumInvariant(BattleState state, string stage)
    {
        _test.Eq(
            state.MovementGeometryRevision,
            unchecked(state.TerrainTopologyRevision + state.OccupancyRevision),
            $"MovementGeometryRevision must equal TerrainTopologyRevision + OccupancyRevision ({stage})."
        );
    }

    private void AssertMatchesReference(in DynamicBitPlane plane, bool[] reference, string label)
    {
        int expectedPopCount = 0;
        var expectedSetBits = new List<int>();

        for (int i = 0; i < reference.Length; i++)
        {
            bool actual = plane.Test(i);
            if (actual != reference[i])
            {
                _test.Fail($"{label}: Test({i}) mismatch (actual={actual}, expected={reference[i]}).");
                return;
            }
            if (reference[i])
            {
                expectedPopCount++;
                expectedSetBits.Add(i);
            }
        }

        _test.Eq(plane.PopCount(), expectedPopCount, $"{label}: PopCount mismatch.");
        _test.Eq(plane.Any(), expectedPopCount > 0, $"{label}: Any() mismatch.");

        var actualSetBits = new List<int>(expectedPopCount);
        for (int bit = plane.NextSetBit(0); bit >= 0; bit = plane.NextSetBit(bit + 1))
            actualSetBits.Add(bit);

        _test.Eq(actualSetBits.Count, expectedSetBits.Count, $"{label}: NextSetBit iteration count mismatch.");
        int compareCount = Math.Min(actualSetBits.Count, expectedSetBits.Count);
        for (int i = 0; i < compareCount; i++)
        {
            if (actualSetBits[i] != expectedSetBits[i])
            {
                _test.Fail($"{label}: NextSetBit mismatch at ordinal {i}: actual={actualSetBits[i]} expected={expectedSetBits[i]}.");
                return;
            }
        }
    }
}
