using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal sealed record BattleBarrierVisualLayer(StringName LayerId, string DisplayName, int Order, bool Broken);
internal sealed record BattleBarrierVisualCell(Vector2I Coord, int Height);

// A detached field, including its real clipped footprint. No live barrier/layer is borrowed.
internal sealed class BattleBarrierVisualSnapshot
{
    internal BattleBarrierVisualSnapshot(StringName instanceId, StringName ownerId, string displayName,
        Vector2I anchor, int anchorHeight, int remainingTu,
        IEnumerable<BattleBarrierVisualCell> cells, IEnumerable<BattleBarrierVisualLayer> layers)
    {
        InstanceId = instanceId; OwnerId = ownerId; DisplayName = displayName;
        Anchor = anchor; AnchorHeight = anchorHeight; RemainingTu = remainingTu;
        Cells = Array.AsReadOnly(cells.ToArray());
        Layers = Array.AsReadOnly(layers.ToArray());
        ActiveLayers = Array.AsReadOnly(Layers.Where(layer => !layer.Broken).ToArray());
    }
    internal StringName InstanceId { get; }
    internal StringName OwnerId { get; }
    internal string DisplayName { get; }
    internal Vector2I Anchor { get; }
    internal int AnchorHeight { get; }
    internal int RemainingTu { get; }
    internal IReadOnlyList<BattleBarrierVisualCell> Cells { get; }
    internal IReadOnlyList<BattleBarrierVisualLayer> Layers { get; }
    internal IReadOnlyList<BattleBarrierVisualLayer> ActiveLayers { get; }
    internal int ActiveLayerCount => ActiveLayers.Count;
    internal BattleBarrierVisualLayer OuterLayer => ActiveLayers.Count > 0 ? ActiveLayers[0] : null;
}

internal enum BattleBarrierPresentationKind { Created, Expired, Blocked, LayerBroken, Passage, CreatorPassage }

// Contact facts can be embedded in an attack's impact. The standalone queue entry is
// retained only when that attack has no native player; the same fact never plays twice.
internal sealed record BattleBarrierPresentation(
    BattleBarrierPresentationKind Kind,
    BattleBarrierVisualSnapshot Before,
    BattleBarrierVisualSnapshot After,
    StringName LayerId,
    Vector2 ContactCoord,
    int ContactHeight,
    BattleActionUnitSnapshot UnitBefore = null,
    BattleActionUnitSnapshot UnitAfter = null) : BattleActionPresentation
{
    internal bool IsGroundContact { get; init; }
    internal Vector2I? PassageFrom { get; init; }
    internal Vector2I? PassageTo { get; init; }
    internal bool PassageStopped { get; init; }
    internal static IReadOnlyList<BattleBarrierPresentation> Freeze(IEnumerable<BattleBarrierPresentation> contacts) =>
        Array.AsReadOnly(contacts.Where(contact => contact != null).Distinct().ToArray());
    internal static IReadOnlyList<BattleBarrierPresentation> FromGround(IEnumerable<BattleGroundBarrierContact> contacts) =>
        Freeze(contacts.Select(contact => contact.Presentation));
    internal StringName InstanceId => (After ?? Before).InstanceId;
    internal override IEnumerable<StringName> PresentedUnitIds =>
        new[] { UnitBefore?.UnitId ?? (After ?? Before).OwnerId };
}
