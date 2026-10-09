using System;
using Godot;

internal static class BattlePresentationDeltaFactory
{
    internal static BattlePresentationDelta Create(BattleEventBatch batch)
    {
        if (batch == null)
            return BattlePresentationDelta.None;

        BattleChangeFlags changeFlags = batch.ChangeFlags;
        BattlePresentationDirtyFlags dirtyFlags = BattlePresentationDirtyFlags.None;
        if ((changeFlags & BattleChangeFlags.Log) != 0)
            dirtyFlags |= BattlePresentationDirtyFlags.Log;
        if ((changeFlags & BattleChangeFlags.Objective) != 0)
        {
            dirtyFlags |=
                BattlePresentationDirtyFlags.Hud
                | BattlePresentationDirtyFlags.Selection
                | BattlePresentationDirtyFlags.FullBoard;
        }
        if (
            (changeFlags
                & (
                    BattleChangeFlags.UnitState
                    | BattleChangeFlags.Timeline
                )) != 0
        )
        {
            dirtyFlags |= BattlePresentationDirtyFlags.Hud | BattlePresentationDirtyFlags.Units;
        }
        if ((changeFlags & BattleChangeFlags.Phase) != 0)
        {
            dirtyFlags |=
                BattlePresentationDirtyFlags.Hud
                | BattlePresentationDirtyFlags.Selection
                | BattlePresentationDirtyFlags.Units
                | BattlePresentationDirtyFlags.FullBoard;
        }
        if (
            (changeFlags
                & (
                    BattleChangeFlags.AffectedCoords
                    | BattleChangeFlags.UnitPlacement
                    | BattleChangeFlags.CellState
                    | BattleChangeFlags.PropState
                    | BattleChangeFlags.BattleLifecycle
                    | BattleChangeFlags.Modal
                    | BattleChangeFlags.Progression
                )) != 0
        )
        {
            dirtyFlags |=
                BattlePresentationDirtyFlags.Hud
                | BattlePresentationDirtyFlags.Selection
                | BattlePresentationDirtyFlags.Units
                | BattlePresentationDirtyFlags.FullBoard;
        }

        if (dirtyFlags == BattlePresentationDirtyFlags.None)
            return BattlePresentationDelta.None;
        return new BattlePresentationDelta(
            dirtyFlags,
            CopyUnitIds(batch.ChangedUnitIdsTyped),
            CopyCoords(batch.ChangedCoordsTyped),
            CopyActions(batch.ActionPresentations)
        );
    }

    internal static BattlePresentationDelta FromRefreshMode(BattleRefreshMode refreshMode) =>
        refreshMode switch
        {
            BattleRefreshMode.Full => BattlePresentationDelta.Full,
            BattleRefreshMode.Overlay => BattlePresentationDelta.Overlay,
            _ => BattlePresentationDelta.None,
        };

    private static System.Collections.Generic.IReadOnlyList<BattleActionPresentation> CopyActions(
        System.Collections.Generic.IReadOnlyList<BattleActionPresentation> source)
    {
        var embedded = new System.Collections.Generic.HashSet<BattleBarrierPresentation>(
            System.Collections.Generic.ReferenceEqualityComparer.Instance);
        void Collect(BattleActionPresentation fact)
        {
            if (fact == null) return;
            foreach (var contact in fact.BarrierInteractions) embedded.Add(contact);
            foreach (var child in fact.FollowUps) Collect(child);
        }
        foreach (var fact in source) Collect(fact);
        var result = new System.Collections.Generic.List<BattleActionPresentation>();
        foreach (var fact in source)
            if (fact != null && !(fact is BattleBarrierPresentation contact && embedded.Contains(contact)))
                result.Add(fact);
        return result.AsReadOnly();
    }

    private static System.Collections.Generic.IReadOnlyList<T> CopyFacts<T>(
        System.Collections.Generic.IReadOnlyList<T> source) where T : class
    {
        var result = new System.Collections.Generic.List<T>(source.Count);
        foreach (T item in source)
            if (item != null) result.Add(item);
        return result.AsReadOnly();
    }

    private static StringName[] CopyUnitIds(System.Collections.Generic.IReadOnlyList<StringName> source)
    {
        if (source == null || source.Count == 0)
            return Array.Empty<StringName>();
        var result = new StringName[source.Count];
        for (int index = 0; index < source.Count; index++)
            result[index] = source[index];
        return result;
    }

    private static Vector2I[] CopyCoords(System.Collections.Generic.IReadOnlyList<Vector2I> source)
    {
        if (source == null || source.Count == 0)
            return Array.Empty<Vector2I>();
        var result = new Vector2I[source.Count];
        for (int index = 0; index < source.Count; index++)
            result[index] = source[index];
        return result;
    }
}
