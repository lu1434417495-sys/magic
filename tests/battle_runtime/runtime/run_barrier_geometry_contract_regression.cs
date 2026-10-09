using System;
using System.Collections.Generic;
using Godot;

public partial class run_barrier_geometry_contract_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        TestFootprintTransitionDetectsLargeUnitBoundaryCrossing();
        TestFootprintTransitionDoesNotBlockInsideToInside();
        TestProjectedLineContract();
        TestProjectedContactPoint();
        TestCoordInsideBarrierContract();
        RequestTestExit(_test.Finish("Barrier geometry contract regression"));
    }

    private void TestFootprintTransitionDetectsLargeUnitBoundaryCrossing()
    {
        List<Vector2I> barrierCoords = DiamondArea(new Vector2I(2, 2), 2);
        List<Vector2I> fromFootprint = Footprint(new Vector2I(5, 1), new Vector2I(2, 2));
        List<Vector2I> toFootprint = Footprint(new Vector2I(4, 1), new Vector2I(2, 2));

        BattleBarrierFootprintTransition transition =
            BattleBarrierGeometryService.ClassifyFootprintTransition(
                fromFootprint,
                toFootprint,
                barrierCoords
            );

        _test.True(
            transition.CrossesBoundary,
            "Large footprint crossing must trigger even when anchor-only checks would miss it."
        );
        _test.False(
            transition.FromInside,
            "The large unit source footprint starts outside the barrier."
        );
        _test.True(
            transition.ToInside,
            "The large unit destination footprint overlaps the barrier."
        );
    }

    private void TestFootprintTransitionDoesNotBlockInsideToInside()
    {
        List<Vector2I> barrierCoords = DiamondArea(new Vector2I(2, 2), 2);
        List<Vector2I> fromFootprint = Footprint(new Vector2I(2, 2), Vector2I.One);
        List<Vector2I> toFootprint = Footprint(new Vector2I(3, 2), Vector2I.One);

        BattleBarrierFootprintTransition transition =
            BattleBarrierGeometryService.ClassifyFootprintTransition(
                fromFootprint,
                toFootprint,
                barrierCoords
            );

        _test.False(
            transition.CrossesBoundary,
            "Inside-to-inside footprint transitions must not trigger barrier passage."
        );
        _test.True(transition.FromInside, "Source footprint must be classified inside.");
        _test.True(transition.ToInside, "Destination footprint must be classified inside.");
    }

    private void TestProjectedLineContract()
    {
        List<Vector2I> barrierCoords = DiamondArea(new Vector2I(2, 2), 2);
        _test.True(
            BattleBarrierGeometryService.LineCrossesBarrierArea(
                new Vector2I(2, 2),
                new Vector2I(5, 2),
                barrierCoords
            ),
            "Inside-to-outside projected lines must be blocked by the boundary."
        );
        _test.True(
            BattleBarrierGeometryService.LineCrossesBarrierArea(
                new Vector2I(5, 2),
                new Vector2I(2, 2),
                barrierCoords
            ),
            "Outside-to-inside projected lines must be blocked by the boundary."
        );
        _test.True(
            BattleBarrierGeometryService.LineCrossesBarrierArea(
                new Vector2I(5, 2),
                new Vector2I(-1, 2),
                barrierCoords
            ),
            "Outside-to-outside projected lines that pass through the barrier must be blocked."
        );
        _test.False(
            BattleBarrierGeometryService.LineCrossesBarrierArea(
                new Vector2I(5, 4),
                new Vector2I(6, 4),
                barrierCoords
            ),
            "Outside-to-outside projected lines that miss the barrier must not be blocked."
        );
        _test.False(
            BattleBarrierGeometryService.LineCrossesBarrierArea(
                new Vector2I(2, 2),
                new Vector2I(3, 2),
                barrierCoords
            ),
            "Inside-to-inside projected lines must not be blocked by the boundary."
        );
    }

    private void TestCoordInsideBarrierContract()
    {
        List<Vector2I> barrierCoords = DiamondArea(new Vector2I(2, 2), 2);
        _test.True(
            BattleBarrierGeometryService.CoordInsideBarrier(new Vector2I(2, 2), barrierCoords),
            "Barrier center must be inside the barrier."
        );
        _test.False(
            BattleBarrierGeometryService.CoordInsideBarrier(new Vector2I(6, 6), barrierCoords),
            "Uncovered coord must be outside the barrier."
        );
    }

    private void TestProjectedContactPoint()
    {
        List<Vector2I> area = DiamondArea(new Vector2I(2, 2), 2);
        _test.Eq(BattleBarrierGeometryService.FirstBoundaryCrossingPoint(new(5, 2), new(2, 2), area),
            (Vector2?)new Vector2(4.5f, 2), "入界电弧停在覆盖格边缘，不延伸到目标身体。");
        _test.Eq(BattleBarrierGeometryService.FirstBoundaryCrossingPoint(new(2, 2), new(5, 2), area),
            (Vector2?)new Vector2(4.5f, 2), "出界电弧停在离开屏障的边缘。");
        _test.Eq(BattleBarrierGeometryService.FirstBoundaryCrossingPoint(new(5, 2), new(-1, 2), area),
            (Vector2?)new Vector2(4.5f, 2), "穿过整个屏障时使用沿投射方向遇到的第一个边界。");
        _test.Eq(BattleBarrierGeometryService.FirstBoundaryCrossingPoint(new(-1, 2), new(5, 2), area),
            (Vector2?)new Vector2(-0.5f, 2), "反向投射使用另一侧首先遇到的边界。");
        _test.False(BattleBarrierGeometryService.FirstBoundaryCrossingPoint(new(2, 2), new(3, 2), area).HasValue,
            "屏障内移动符合既有规则，不伪造阻断点。");
        _test.False(BattleBarrierGeometryService.FirstBoundaryCrossingPoint(new(5, 4), new(6, 4), area).HasValue,
            "没有交叉的投射不产生接触点。");
    }

    private static List<Vector2I> Footprint(Vector2I anchor, Vector2I size)
    {
        var coords = new List<Vector2I>();
        Vector2I normalizedSize = new(Math.Max(size.X, 1), Math.Max(size.Y, 1));
        for (int y = 0; y < normalizedSize.Y; y++)
        {
            for (int x = 0; x < normalizedSize.X; x++)
            {
                coords.Add(anchor + new Vector2I(x, y));
            }
        }
        return coords;
    }

    private static List<Vector2I> DiamondArea(Vector2I center, int radius)
    {
        var coords = new List<Vector2I>();
        for (int y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (int x = center.X - radius; x <= center.X + radius; x++)
            {
                Vector2I coord = new(x, y);
                if (Math.Abs(coord.X - center.X) + Math.Abs(coord.Y - center.Y) <= radius)
                {
                    coords.Add(coord);
                }
            }
        }
        return coords;
    }

}
