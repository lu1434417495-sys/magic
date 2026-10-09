using System;
using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController
{
    private sealed class FacingLockReleaseVisual
    {
        internal BattleShadowStitchEffect Node;
        internal double Elapsed;
    }
    private readonly List<FacingLockReleaseVisual> _facingLockReleases = new();
    internal int FacingLockReleaseVisualCount => _facingLockReleases.Count;

    private static List<BattleBoardUnitSnapshot> CollectReleasedFacingLocks(
        BattleBoardRenderSnapshot before, BattleBoardRenderSnapshot after)
    {
        var released = new List<BattleBoardUnitSnapshot>();
        if (before == null || after == null || before.BattleId != after.BattleId) return released;
        foreach (var pair in after.Units)
            if (pair.Value.IsAlive && !pair.Value.FacingLocked && before.GetUnit(pair.Key)?.FacingLocked == true)
                released.Add(pair.Value);
        return released;
    }

    private void ShowReleasedFacingLocks(IReadOnlyList<BattleBoardUnitSnapshot> released)
    {
        foreach (BattleBoardUnitSnapshot unit in released)
        {
            if (!_unitNodesById.TryGetValue(unit.UnitId, out Node2D token) || !GodotObject.IsInstanceValid(token)) continue;
            var node = new BattleShadowStitchEffect { Name = "FacingLockRelease", Position = PresentationGroundBias, ZIndex = -1 };
            node.Configure(unit.Facing, PresentationTileWidth, releasing: true);
            token.AddChild(node);
            node.Seek(0);
            _facingLockReleases.Add(new FacingLockReleaseVisual { Node = node });
        }
    }

    internal bool AdvanceFacingLockReleases(double delta)
    {
        bool changed = _facingLockReleases.Count > 0;
        for (int index = _facingLockReleases.Count - 1; index >= 0; index--)
        {
            FacingLockReleaseVisual release = _facingLockReleases[index];
            release.Elapsed += Math.Clamp(delta, 0, 0.05);
            if (!GodotObject.IsInstanceValid(release.Node) || release.Elapsed >= 0.20)
            {
                FreeFacingRelease(release.Node);
                _facingLockReleases.RemoveAt(index);
                continue;
            }
            release.Node.Seek((float)(release.Elapsed / 0.20));
        }
        return changed;
    }

    private void ClearFacingLockReleases()
    {
        foreach (FacingLockReleaseVisual release in _facingLockReleases) FreeFacingRelease(release.Node);
        _facingLockReleases.Clear();
    }

    private static void FreeFacingRelease(Node node)
    {
        if (!GodotObject.IsInstanceValid(node)) return;
        node.GetParent()?.RemoveChild(node);
        node.Free();
    }
}
