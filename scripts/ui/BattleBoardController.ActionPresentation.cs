using System;
using System.Collections.Generic;
using Godot;

public sealed partial class BattleBoardController : IBattlePresentationStage
{
    private readonly Queue<BattleActionPresentation> _actionPresentations = new();
    private IBattleActionPresentationPlayer _actionPlayer;
    internal BattleAnimationProfiles AnimationProfiles { get; set; }
    internal BattlePresentationPlaybackOptions PlaybackOptions { get; } = new();

    internal bool IsPresentationPlaying => IsMovementPlaying
        || _actionPlayer?.IsPlaying == true || _actionPresentations.Count > 0;
    internal BattleActionPresentationStage CurrentActionStage =>
        _actionPlayer?.Stage ?? BattleActionPresentationStage.None;
    internal bool PresentationImpactApplied => _actionPlayer?.ImpactApplied == true;
    // Observation seam for playback tests; production code never inspects a concrete player.
    internal IBattleActionPresentationPlayer CurrentActionPlayer => _actionPlayer;

    internal bool PlayPresentation(IReadOnlyList<BattleActionPresentation> facts)
    {
        if (IsPresentationPlaying || _snapshot == null || facts == null)
            return false;
        _playedBarrierContacts.Clear();
        foreach (BattleActionPresentation fact in facts)
            if (fact != null) _actionPresentations.Enqueue(fact);
        BeginNextPresentation();
        return IsPresentationPlaying;
    }

    private void BeginNextPresentation()
    {
        ResumeWindupVisuals();
        while (_actionPresentations.TryDequeue(out BattleActionPresentation fact))
        {
            if (fact is BattleMovementPresentation movement)
            {
                if (PlayMovements(new[] { movement })) return;
                continue;
            }
            _actionPlayer?.Dispose();
            _actionPlayer = CreateActionPlayer(fact);
            if (_actionPlayer?.IsPlaying == true) return;
        }
    }

    // The single fact-to-player registry. A fact whose style has no artwork plays nothing.
    private IBattleActionPresentationPlayer CreateActionPlayer(BattleActionPresentation fact) => fact.FollowUps.Count > 0
        ? new BattleReactionSequencePresentationPlayer(this, fact, CreateActionPlayer)
        : CreateSingleActionPlayer(fact);

    private IBattleActionPresentationPlayer CreateSingleActionPlayer(BattleActionPresentation fact) => fact switch
    {
        BattleBarrierPresentation barrier => new BattleBarrierPresentationPlayer(this, barrier),
        BattleBlinkStrikePresentation blink => new BattleActionPresentationPlayer(this, blink),
        BattleTeleportPresentation teleport => new BattleTeleportPresentationPlayer(this, teleport, PlaybackOptions),
        BattleJumpPresentation jump => new BattleJumpPresentationPlayer(this, jump, PlaybackOptions),
        BattlePositionSwapPresentation swap => new BattlePositionSwapPresentationPlayer(this, swap, PlaybackOptions),
        BattleChainPresentation or BattleGroundImpactPresentation or BattleRangedShotPresentation or BattleUnitSpellPresentation or BattleOrderedProjectilePresentation or BattleEnergySlashPresentation or BattleDirectionalBeamPresentation or BattleSequentialLancePresentation => BattleAnimationTemplate.Create(this, fact,
            AnimationProfiles ?? BattleAnimationProfiles.Production, PlaybackOptions),
        BattleMeleeStrikePresentation melee => new BattleMeleeStrikePresentationPlayer(this, melee),
        BattlePathSweepPresentation sweep => new BattlePathSweepPresentationPlayer(this, sweep),
        BattleRepeatAttackPresentation repeat => BattleAnimationTemplate.Create(this, repeat,
            AnimationProfiles ?? BattleAnimationProfiles.Production, PlaybackOptions),
        BattleWindupPresentation windup => new BattleHeavyBlowPresentationPlayer(this, windup),
        BattleOrbitFormationPresentation formation => new BattleOrbitFormationPresentationPlayer(this, formation,
            (AnimationProfiles ?? BattleAnimationProfiles.Production).Resolve(formation.AnimationProfileId, BattleAnimationTemplateKind.Orbit), PlaybackOptions),
        BattleOrbitReactionPresentation reaction => new BattleOrbitReactionPresentationPlayer(this, reaction,
            (AnimationProfiles ?? BattleAnimationProfiles.Production).Resolve(reaction.AnimationProfileId, BattleAnimationTemplateKind.Orbit), PlaybackOptions),
        _ => null,
    };

    internal void AdvancePresentation(double delta)
    {
        if (_actionPlayer?.IsPlaying == true) _actionPlayer.Advance(delta);
        else if (IsMovementPlaying) AdvanceMovement(delta);
        if (_actionPlayer?.IsPlaying != true && !IsMovementPlaying)
            BeginNextPresentation();
    }

    internal void CancelPresentation()
    {
        ClearFacingLockReleases();
        _actionPresentations.Clear();
        _actionPlayer?.Dispose();
        _actionPlayer = null;
        SetPresentationShake(Vector2.Zero);
        CancelMovement();
    }

    internal void AddPresentationNode(Node node) => _unit_layer.AddChild(node);

    internal Vector2? PresentationCastPoint(Node2D token)
    {
        if (token == null || !GodotObject.IsInstanceValid(token) || token.TokenBody() is not { } body
            || body.Texture is not BattleUnitSpriteTexture { HasCastPoint: true } art)
            return null;
        // Unit bodies are centred sprites; the authored point is in atlas-region pixels.
        return token.Transform * (body.Transform * (art.CastPoint - art.GetSize() * 0.5f));
    }

    // The board lives alone in its SubViewport, so a canvas offset moves terrain, units
    // and effects together without touching the pan/zoom camera the player controls.
    private Viewport _shakeViewport;
    private Transform2D _shakeBase;

    internal void SetPresentationShake(Vector2 offset)
    {
        if (_shakeViewport != null && !GodotObject.IsInstanceValid(_shakeViewport)) _shakeViewport = null;
        if (offset == Vector2.Zero)
        {
            if (_shakeViewport != null) _shakeViewport.CanvasTransform = _shakeBase;
            _shakeViewport = null;
            return;
        }
        if (_unit_layer == null || !GodotObject.IsInstanceValid(_unit_layer) || !_unit_layer.IsInsideTree()) return;
        if (_shakeViewport == null)
        {
            _shakeViewport = _unit_layer.GetViewport();
            _shakeBase = _shakeViewport.CanvasTransform;
        }
        Vector2 canvasOffset = _unit_layer.GetGlobalTransform().BasisXform(offset);
        _shakeViewport.CanvasTransform = new Transform2D(_shakeBase.X, _shakeBase.Y, _shakeBase.Origin + canvasOffset);
    }

    internal float PresentationTileWidth => _get_board_tile_size().X;
    internal Vector2 PresentationTileSize => _get_board_tile_size();
    internal Vector2 PresentationGroundBias => new(0, -_get_unit_anchor_bias().Y);

    internal Vector2 PresentationGroundPosition(Vector2I coord, int height) =>
        _get_cell_anchor_position(coord, height);

    internal Vector2 PresentationGroundPosition(Vector2 coord, int height)
    {
        var anchor = new Vector2I(Mathf.FloorToInt(coord.X), Mathf.FloorToInt(coord.Y));
        Vector2 origin = _get_cell_anchor_position(anchor, height);
        return origin + (_get_cell_plane_position(anchor + Vector2I.Right) - _get_cell_plane_position(anchor))
            * (coord.X - anchor.X) + (_get_cell_plane_position(anchor + Vector2I.Down) - _get_cell_plane_position(anchor))
            * (coord.Y - anchor.Y);
    }

    internal Vector2 PresentationBodyCenter(Node2D token)
    {
        var sprite = token?.TokenBody();
        if (sprite?.Texture == null)
            return PresentationGroundBias + new Vector2(0, -PresentationTileWidth * 0.28f);
        Rect2I visible = GetUnitSpriteVisibleRect(sprite.Texture);
        Vector2 center = (Vector2)visible.Position + (Vector2)visible.Size * new Vector2(0.5f, 0.48f);
        return sprite.Position + (center - sprite.Texture.GetSize() * 0.5f) * sprite.Scale;
    }

    // Capture once at contact, independently of attack direction and body recoil.
    internal Vector2 PresentationCaptionAnchor(Node2D token)
    {
        var bar = token.TokenHealthBar();
        return _unit_layer.ToLocal(bar.GetGlobalTransform() * new Vector2(bar.Size.X * 0.5f, 0));
    }

    private BattleBoardUnitSnapshot ToBoardUnit(BattleActionUnitSnapshot unit)
    {
        var occupied = new List<Vector2I>();
        for (int y = 0; y < Math.Max(1, unit.Footprint.Y); y++)
            for (int x = 0; x < Math.Max(1, unit.Footprint.X); x++)
                occupied.Add(unit.Anchor + new Vector2I(x, y));
        StringName appearance = unit.SpriteAssetId;
        if (appearance == "") appearance = _snapshot?.GetUnit(unit.UnitId)?.BattleSpriteAssetId ?? "";
        return new(unit.UnitId, unit.DisplayName, unit.FactionId, unit.IsAlive,
            unit.Anchor, occupied, appearance, unit.Hp, unit.MaxHp, unit.Facing, unit.FacingLocked,
            statusVisuals: unit.StatusVisuals, currentShield: unit.Shield, maxShield: unit.ShieldMax);
    }

    internal Node2D PreparePresentationToken(BattleActionUnitSnapshot unit)
    {
        if (unit == null || _unit_layer == null) return null;
        SuspendWindupVisual(unit.UnitId);
        if (!_unitNodesById.TryGetValue(unit.UnitId, out var token)
            || !GodotObject.IsInstanceValid(token))
        {
            token = _create_unit_token(ToBoardUnit(unit));
            _unit_layer.AddChild(token);
            _unitNodesById[unit.UnitId] = token;
        }
        SetPresentationPose(token, unit);
        SetPresentationHealth(token, unit);
        token.Visible = unit.IsAlive;
        return token;
    }

    internal Vector2 PresentationPosition(BattleActionUnitSnapshot unit)
    {
        Vector2 sum = Vector2.Zero;
        int count = 0;
        for (int y = 0; y < Math.Max(1, unit.Footprint.Y); y++)
            for (int x = 0; x < Math.Max(1, unit.Footprint.X); x++)
            {
                sum += _get_cell_anchor_position(unit.Anchor + new Vector2I(x, y),
                    PresentationHeight(unit, count));
                count++;
            }
        return sum / count + _get_unit_anchor_bias();
    }

    private static int PresentationHeight(BattleActionUnitSnapshot unit, int index) =>
        unit.FootprintHeights != null && index < unit.FootprintHeights.Count
            ? unit.FootprintHeights[index] : unit.Height;

    internal void SetPresentationPose(Node2D token, BattleActionUnitSnapshot unit)
    {
        if (token == null || !GodotObject.IsInstanceValid(token) || unit == null) return;
        token.Position = PresentationPosition(unit);
        int depth = int.MinValue;
        int index = 0;
        for (int y = 0; y < Math.Max(1, unit.Footprint.Y); y++)
            for (int x = 0; x < Math.Max(1, unit.Footprint.X); x++)
                depth = Math.Max(depth, _get_cell_render_depth(unit.Anchor + new Vector2I(x, y),
                    PresentationHeight(unit, index++)));
        token.ZIndex = depth;
        token.SetMeta("board_coord", unit.Anchor);
        token.SetMeta("sort_anchor_y", token.Position.Y);
        token.SetMeta("sort_depth", token.ZIndex);
        BattleBoardUnitSnapshot boardUnit = ToBoardUnit(unit);
        UpdateTokenFootprintMetadata(token, boardUnit);
        ApplyFacingVisual(token, boardUnit, unit.Facing);
        SetPresentationFacingLock(token, unit.FacingLocked, unit.Facing);
    }

    internal void SetPresentationAttackFacing(Node2D token, BattleActionUnitSnapshot unit, BattleFacing facing)
    {
        if (token == null || !GodotObject.IsInstanceValid(token) || unit == null) return;
        ApplyFacingVisual(token, ToBoardUnit(unit), facing, preserveDefenseMarker: true);
    }

    internal void SetPresentationFacingLock(Node2D token, bool locked, BattleFacing defenseFacing)
    {
        if (token?.TokenDirectionMarker() is not { } marker) return;
        marker.SetFacingLocked(locked);
        marker.SetFacing(defenseFacing);
    }

    internal void SetPresentationHealth(Node2D token, BattleActionUnitSnapshot unit)
    {
        if (token == null || !GodotObject.IsInstanceValid(token) || unit == null) return;
        SetOrbitVisual(token, unit.IsAlive ? unit.StatusVisuals : null);
        SetFrostVisual(token, unit.IsAlive ? unit.StatusVisuals : null);
        SetFearVisual(token, unit.IsAlive ? unit.StatusVisuals : null);
        if (!unit.IsAlive) ClearWindupVisual(unit.UnitId);
        if (token.TokenHealthBar() is Panel healthBar)
            _apply_unit_health_bar_state(healthBar, unit.FactionId, unit.Hp, Math.Max(1, unit.MaxHp), unit.Shield);
    }

    internal int PresentationDepth(Vector2 coord) =>
        _get_cell_render_depth(new Vector2I(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)), 0);

    internal int PresentationGroundOverlayDepth(Vector2 coord) =>
        GetGroundOverlayDrawDepth(new Vector2I(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)));

    internal int PresentationGroundOverlayDetailDepth(Vector2 coord) =>
        GetGroundOverlayDetailDrawDepth(new Vector2I(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)));

    internal int PresentationGroundHighlightDepth(Vector2 coord) =>
        GetGroundHighlightDrawDepth(new Vector2I(Mathf.RoundToInt(coord.X), Mathf.RoundToInt(coord.Y)));
}
