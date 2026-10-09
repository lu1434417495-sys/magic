using System;
using System.Collections.Generic;
using Godot;

internal partial class BattleBarrierService
{
    private BattleBarrierVisualSnapshot CaptureVisual(BattleBarrierInstanceState barrier) =>
        BattleBarrierVisualSnapshotCapture.Capture(_GetBattleState(), barrier);

    private BattleBarrierPresentation RecordContact(BattleBarrierInstanceState barrier,
        BattleBarrierVisualSnapshot before, BattleBarrierPresentationKind kind, StringName layerId,
        Vector2 point, BattleEventBatch batch, BattleActionUnitSnapshot unitBefore = null,
        BattleActionUnitSnapshot unitAfter = null, bool groundContact = false)
    {
        var fact = new BattleBarrierPresentation(kind, before, CaptureVisual(barrier), layerId, point,
            _GetBattleState()?.GetCell((Vector2I)point.Round())?.current_height ?? before.AnchorHeight,
            unitBefore, unitAfter) { IsGroundContact = groundContact };
        batch?.AddActionPresentation(fact);
        return fact;
    }

    private void PublishGroundContacts(BattleBarrierInstanceState barrier, BattleBarrierVisualSnapshot before,
        List<BattleGroundBarrierContact> contacts, int first, bool brokeLayer, BattleEventBatch batch)
    {
        var events = new Dictionary<StringName, BattleBarrierPresentation>();
        for (int i = first; i < contacts.Count; i++)
        {
            var contact = contacts[i];
            if (!events.TryGetValue(contact.LayerId, out var fact))
            {
                fact = RecordContact(barrier, before, brokeLayer ? BattleBarrierPresentationKind.LayerBroken
                    : BattleBarrierPresentationKind.Blocked, contact.LayerId, contact.ContactCoord, batch, groundContact: true);
                events.Add(contact.LayerId, fact);
            }
            contacts[i] = contact with { Presentation = fact };
        }
    }

    private BattleBarrierPresentation RecordPassage(BattleUnitState unit, BattleBarrierInstanceState barrier,
        StringName layerId, Vector2 point, Vector2I from, Vector2I to, bool stopped,
        BattleActionUnitSnapshot before, BattleEventBatch batch, bool creator = false)
    {
        var visual = CaptureVisual(barrier);
        var after = BattleActionUnitSnapshotCapture.Snapshot(_GetBattleState(), unit);
        if (_GetBattleState().GetUnit(unit.unit_id) == null) after = after with { IsAlive = false };
        var fact = new BattleBarrierPresentation(creator ? BattleBarrierPresentationKind.CreatorPassage
            : BattleBarrierPresentationKind.Passage, visual, visual, layerId, point,
            _GetBattleState()?.GetCell((Vector2I)point.Round())?.current_height ?? visual.AnchorHeight,
            before, after) { PassageFrom = from, PassageTo = to, PassageStopped = stopped };
        batch?.AddActionPresentation(fact);
        return fact;
    }

    private static Vector2 PassagePoint(IReadOnlyList<Vector2I> from, Vector2I displacement,
        IReadOnlyList<Vector2I> boundary)
    {
        Vector2? nearest = null;
        float distance = float.MaxValue;
        foreach (var coord in from)
        {
            var crossing = BattleBarrierGeometryService.FirstBoundaryCrossingPoint(coord, coord + displacement, boundary);
            if (crossing == null) continue;
            float candidate = crossing.Value.DistanceSquaredTo(coord);
            if (candidate < distance) { nearest = crossing; distance = candidate; }
        }
        return nearest ?? (Vector2)from[0] + (Vector2)displacement * .5f;
    }
}
