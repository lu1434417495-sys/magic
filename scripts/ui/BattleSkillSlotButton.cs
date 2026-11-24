using System;
using System.Collections.Generic;
using Godot;

public partial class BattleSkillSlotButton : Button
{
    private const double InitialHoverDelaySeconds = 0.30;
    private const double SwitchHoverDelaySeconds = 0.12;
    private const double HideDelaySeconds = 0.18;
    private const float FlushGap = 1.0f;
    private const float EdgeMargin = 8.0f;
    private const float CorridorLateralPadding = 6.0f;
    private const float CorridorSeamOverlap = 4.0f;

    // Single shared tooltip owner tracker per viewport (weak references avoid leaking freed nodes).
    private static readonly Dictionary<ulong, WeakReference<BattleSkillSlotButton>> ActiveOwnersByViewport = new();

    private BattleHudSkillSlotSnapshot _snapshot;
    private Timer _showTimer;
    private Timer _hideTimer;
    private CanvasLayer _tooltipLayer;
    private BattleSkillTooltipPanel _tooltip;
    private Vector2 _pointerPosition;
    private Viewport _viewport;
    private ulong _viewportInstanceId;
    internal event Action<BattleHudTemporarySkillSnapshot> DiscardRequested;

    internal void SetSnapshot(BattleHudSkillSlotSnapshot snapshot)
    {
        _snapshot = snapshot;
        bool isDisabled = snapshot == null || snapshot.IsEmpty || snapshot.IsDisabled;
        Disabled = isDisabled;
        MouseDefaultCursorShape = isDisabled ? CursorShape.Arrow : CursorShape.PointingHand;
        if (snapshot == null || snapshot.IsEmpty)
            CloseTooltip();
    }

    public override void _Ready()
    {
        _showTimer = new Timer { OneShot = true, WaitTime = InitialHoverDelaySeconds };
        _hideTimer = new Timer { OneShot = true, WaitTime = HideDelaySeconds };
        AddChild(_showTimer);
        AddChild(_hideTimer);
        _showTimer.Timeout += ShowTooltip;
        _hideTimer.Timeout += CloseIfPointerOutside;
        MouseEntered += BeginHover;
        MouseExited += EndHover;
        Pressed += CloseTooltip;
        VisibilityChanged += CloseWhenHidden;
        _viewport = GetViewport();
        if (_viewport != null)
        {
            _viewportInstanceId = _viewport.GetInstanceId();
            _viewport.SizeChanged += CloseTooltip;
        }
        SetProcessInput(false);
    }

    public override void _ExitTree()
    {
        if (_viewport != null && GodotObject.IsInstanceValid(_viewport))
            _viewport.SizeChanged -= CloseTooltip;
        CloseTooltip();
        _viewport = null;
        _viewportInstanceId = 0;
    }

    private void BeginHover()
    {
        _pointerPosition = GetGlobalRect().GetCenter();
        _hideTimer?.Stop();
        SetProcessInput(true);
        if (_tooltip == null && _showTimer?.IsInsideTree() == true)
        {
            _showTimer.WaitTime = HasAnotherOpenTooltipOnViewport()
                ? SwitchHoverDelaySeconds
                : InitialHoverDelaySeconds;
            _showTimer.Start();
        }
    }

    private void EndHover()
    {
        // MouseExited can fire after child timers have left the tree during a grid rebuild.
        if (_hideTimer?.IsInsideTree() != true)
            return;
        _showTimer?.Stop();
        _hideTimer.Start();
    }

    private void ShowTooltip()
    {
        if (_snapshot == null || _snapshot.IsEmpty || !IsVisibleInTree() || _tooltip != null)
            return;
        ClaimSharedTooltipOwner(this);
        Vector2 viewportSize = GetViewportRect().Size;
        Vector2 maxSize = BattleSkillTooltipPanel.ResolveFrameSize(viewportSize);
        Texture2D icon = string.IsNullOrEmpty(_snapshot.IconKey)
            ? null
            : EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(this, _snapshot.IconKey);
        _tooltip = BattleSkillTooltipPanel.Create(_snapshot, icon, maxSize, () =>
        {
            BattleHudTemporarySkillSnapshot temporary = _snapshot?.Tooltip?.TemporarySkill;
            CloseTooltip();
            if (temporary?.CanDiscard == true)
                DiscardRequested?.Invoke(temporary);
        });
        // Below battle modals; this layer is owned by this slot and leaves with it.
        _tooltipLayer = new CanvasLayer { Name = "SkillTooltipLayer", Layer = 19 };
        AddChild(_tooltipLayer);
        _tooltipLayer.AddChild(_tooltip);

        Vector2 adaptiveSize = BattleSkillTooltipPanel.ResolveAdaptiveSize(viewportSize, _tooltip);
        _tooltip.Position = ResolveFlushTooltipPosition(GetGlobalRect(), adaptiveSize, viewportSize);
        _tooltip.MouseEntered += OnTooltipMouseEntered;
        _tooltip.MouseExited += EndHover;
    }

    private void OnTooltipMouseEntered()
    {
        _hideTimer?.Stop();
    }

    public override void _Input(InputEvent input)
    {
        if (input is InputEventMouseMotion motion)
        {
            _pointerPosition = motion.Position;
            if (PointerInside())
                _hideTimer?.Stop();
            else if (_hideTimer?.IsInsideTree() == true && _hideTimer.IsStopped())
                _hideTimer.Start();
        }
        else if (input is InputEventMouseButton { Pressed: true } button)
        {
            _pointerPosition = button.Position;
            if (!PointerInside())
                CloseTooltip();
        }
        else if (input is InputEventKey { Pressed: true, Keycode: Key.Escape } && _tooltip != null)
        {
            CloseTooltip();
            GetViewport()?.SetInputAsHandled();
        }
    }

    private bool PointerInside()
    {
        Rect2 slotRect = GetGlobalRect();
        if (slotRect.Grow(2.0f).HasPoint(_pointerPosition))
            return true;
        if (_tooltip == null || !GodotObject.IsInstanceValid(_tooltip))
            return false;
        Rect2 tooltipRect = _tooltip.GetGlobalRect();
        if (tooltipRect.Grow(2.0f).HasPoint(_pointerPosition))
            return true;
        return IsPointInBridgeCorridor(slotRect, tooltipRect, _pointerPosition);
    }

    private static Vector2 ResolveFlushTooltipPosition(
        Rect2 source,
        Vector2 size,
        Vector2 viewportSize
    )
    {
        float maxX = Mathf.Max(EdgeMargin, viewportSize.X - size.X - EdgeMargin);
        float maxY = Mathf.Max(EdgeMargin, viewportSize.Y - size.Y - EdgeMargin);
        float centeredX = Mathf.Clamp(source.GetCenter().X - size.X * 0.5f, EdgeMargin, maxX);

        // Preferred for bottom skill bar: flush directly above the hovered slot.
        float aboveY = source.Position.Y - size.Y - FlushGap;
        if (aboveY >= EdgeMargin)
            return new Vector2(Mathf.Round(centeredX), Mathf.Round(aboveY));

        // Fallback 1: flush to the right of the slot.
        float rightX = source.End.X + FlushGap;
        if (rightX + size.X <= viewportSize.X - EdgeMargin)
        {
            float sideY = Mathf.Clamp(source.End.Y - size.Y, EdgeMargin, maxY);
            return new Vector2(Mathf.Round(rightX), Mathf.Round(sideY));
        }

        // Fallback 2: flush to the left of the slot.
        float leftX = source.Position.X - size.X - FlushGap;
        if (leftX >= EdgeMargin)
        {
            float sideY = Mathf.Clamp(source.End.Y - size.Y, EdgeMargin, maxY);
            return new Vector2(Mathf.Round(leftX), Mathf.Round(sideY));
        }

        // Fallback 3: flush below the slot (clamped inside viewport).
        float belowY = Mathf.Clamp(source.End.Y + FlushGap, EdgeMargin, maxY);
        return new Vector2(Mathf.Round(centeredX), Mathf.Round(belowY));
    }

    private static bool IsPointInBridgeCorridor(Rect2 slotRect, Rect2 tooltipRect, Vector2 point)
    {
        Vector2 slotCenter = slotRect.GetCenter();

        // Tooltip placed above slot: trapezoid corridor from slot center up to tooltip bottom edge.
        if (tooltipRect.End.Y <= slotRect.Position.Y + CorridorSeamOverlap)
        {
            float topY = tooltipRect.End.Y - CorridorSeamOverlap;
            float bottomY = slotCenter.Y;
            if (point.Y >= topY && point.Y <= bottomY)
            {
                float denom = Mathf.Max(bottomY - tooltipRect.End.Y, 1.0f);
                float t = Mathf.Clamp((point.Y - tooltipRect.End.Y) / denom, 0.0f, 1.0f);
                float minX = Mathf.Lerp(
                    tooltipRect.Position.X - CorridorLateralPadding,
                    slotRect.Position.X - CorridorLateralPadding,
                    t
                );
                float maxX = Mathf.Lerp(
                    tooltipRect.End.X + CorridorLateralPadding,
                    slotRect.End.X + CorridorLateralPadding,
                    t
                );
                return point.X >= minX && point.X <= maxX;
            }
            return false;
        }

        // Tooltip placed below slot: trapezoid corridor from slot center down to tooltip top edge.
        if (tooltipRect.Position.Y >= slotRect.End.Y - CorridorSeamOverlap)
        {
            float topY = slotCenter.Y;
            float bottomY = tooltipRect.Position.Y + CorridorSeamOverlap;
            if (point.Y >= topY && point.Y <= bottomY)
            {
                float denom = Mathf.Max(tooltipRect.Position.Y - topY, 1.0f);
                float t = Mathf.Clamp((point.Y - topY) / denom, 0.0f, 1.0f);
                float minX = Mathf.Lerp(
                    slotRect.Position.X - CorridorLateralPadding,
                    tooltipRect.Position.X - CorridorLateralPadding,
                    t
                );
                float maxX = Mathf.Lerp(
                    slotRect.End.X + CorridorLateralPadding,
                    tooltipRect.End.X + CorridorLateralPadding,
                    t
                );
                return point.X >= minX && point.X <= maxX;
            }
            return false;
        }

        // Tooltip placed right of slot: horizontal trapezoid corridor.
        if (tooltipRect.Position.X >= slotRect.End.X - CorridorSeamOverlap)
        {
            float leftX = slotCenter.X;
            float rightX = tooltipRect.Position.X + CorridorSeamOverlap;
            if (point.X >= leftX && point.X <= rightX)
            {
                float denom = Mathf.Max(tooltipRect.Position.X - leftX, 1.0f);
                float t = Mathf.Clamp((point.X - leftX) / denom, 0.0f, 1.0f);
                float minY = Mathf.Lerp(
                    slotRect.Position.Y - CorridorLateralPadding,
                    tooltipRect.Position.Y - CorridorLateralPadding,
                    t
                );
                float maxY = Mathf.Lerp(
                    slotRect.End.Y + CorridorLateralPadding,
                    tooltipRect.End.Y + CorridorLateralPadding,
                    t
                );
                return point.Y >= minY && point.Y <= maxY;
            }
            return false;
        }

        // Tooltip placed left of slot: horizontal trapezoid corridor.
        if (tooltipRect.End.X <= slotRect.Position.X + CorridorSeamOverlap)
        {
            float leftX = tooltipRect.End.X - CorridorSeamOverlap;
            float rightX = slotCenter.X;
            if (point.X >= leftX && point.X <= rightX)
            {
                float denom = Mathf.Max(rightX - tooltipRect.End.X, 1.0f);
                float t = Mathf.Clamp((point.X - tooltipRect.End.X) / denom, 0.0f, 1.0f);
                float minY = Mathf.Lerp(
                    tooltipRect.Position.Y - CorridorLateralPadding,
                    slotRect.Position.Y - CorridorLateralPadding,
                    t
                );
                float maxY = Mathf.Lerp(
                    tooltipRect.End.Y + CorridorLateralPadding,
                    slotRect.End.Y + CorridorLateralPadding,
                    t
                );
                return point.Y >= minY && point.Y <= maxY;
            }
            return false;
        }

        return false;
    }

    private void CloseIfPointerOutside()
    {
        if (!PointerInside())
            CloseTooltip();
    }

    private void CloseWhenHidden()
    {
        if (!IsVisibleInTree())
            CloseTooltip();
    }

    private void CloseTooltip()
    {
        _showTimer?.Stop();
        _hideTimer?.Stop();
        if (_tooltip != null && GodotObject.IsInstanceValid(_tooltip))
        {
            _tooltip.MouseEntered -= OnTooltipMouseEntered;
            _tooltip.MouseExited -= EndHover;
            _tooltip.Visible = false;
        }
        if (_tooltipLayer != null && GodotObject.IsInstanceValid(_tooltipLayer))
        {
            _tooltipLayer.Visible = false;
            _tooltipLayer.QueueFree();
        }
        _tooltipLayer = null;
        _tooltip = null;
        ReleaseSharedTooltipOwner(this);
        SetProcessInput(false);
    }

    private bool HasAnotherOpenTooltipOnViewport()
    {
        ulong key = ResolveViewportKey();
        if (key == 0 || !ActiveOwnersByViewport.TryGetValue(key, out WeakReference<BattleSkillSlotButton> weakRef))
            return false;
        if (weakRef.TryGetTarget(out BattleSkillSlotButton owner) && GodotObject.IsInstanceValid(owner))
            return owner != this && owner._tooltip != null && GodotObject.IsInstanceValid(owner._tooltip);
        ActiveOwnersByViewport.Remove(key);
        return false;
    }

    private ulong ResolveViewportKey()
    {
        if (_viewportInstanceId != 0)
            return _viewportInstanceId;
        Viewport vp = _viewport ?? GetViewport();
        if (vp != null && GodotObject.IsInstanceValid(vp))
        {
            _viewport = vp;
            _viewportInstanceId = vp.GetInstanceId();
        }
        return _viewportInstanceId;
    }

    private static void ClaimSharedTooltipOwner(BattleSkillSlotButton nextOwner)
    {
        PruneStaleOwners();
        ulong key = nextOwner.ResolveViewportKey();
        if (key == 0)
            return;
        if (
            ActiveOwnersByViewport.TryGetValue(key, out WeakReference<BattleSkillSlotButton> existingRef)
            && existingRef.TryGetTarget(out BattleSkillSlotButton previousOwner)
            && GodotObject.IsInstanceValid(previousOwner)
            && previousOwner != nextOwner
        )
        {
            previousOwner.CloseTooltip();
        }
        ActiveOwnersByViewport[key] = new WeakReference<BattleSkillSlotButton>(nextOwner);
    }

    private static void ReleaseSharedTooltipOwner(BattleSkillSlotButton owner)
    {
        ulong key = owner._viewportInstanceId;
        if (key == 0)
            return;
        if (
            ActiveOwnersByViewport.TryGetValue(key, out WeakReference<BattleSkillSlotButton> existingRef)
            && (!existingRef.TryGetTarget(out BattleSkillSlotButton current) || current == owner || !GodotObject.IsInstanceValid(current))
        )
        {
            ActiveOwnersByViewport.Remove(key);
        }
    }

    private static void PruneStaleOwners()
    {
        if (ActiveOwnersByViewport.Count <= 4)
            return;
        var staleKeys = new List<ulong>();
        foreach (KeyValuePair<ulong, WeakReference<BattleSkillSlotButton>> entry in ActiveOwnersByViewport)
        {
            if (
                !entry.Value.TryGetTarget(out BattleSkillSlotButton target)
                || !GodotObject.IsInstanceValid(target)
                || !target.IsInsideTree()
            )
            {
                staleKeys.Add(entry.Key);
            }
        }
        foreach (ulong staleKey in staleKeys)
            ActiveOwnersByViewport.Remove(staleKey);
    }

    internal static void CloseActiveTooltipForViewport(Viewport viewport)
    {
        if (viewport == null || !GodotObject.IsInstanceValid(viewport))
            return;
        ulong key = viewport.GetInstanceId();
        if (
            ActiveOwnersByViewport.TryGetValue(key, out WeakReference<BattleSkillSlotButton> existingRef)
            && existingRef.TryGetTarget(out BattleSkillSlotButton owner)
            && GodotObject.IsInstanceValid(owner)
        )
        {
            owner.CloseTooltip();
        }
        ActiveOwnersByViewport.Remove(key);
    }
}
