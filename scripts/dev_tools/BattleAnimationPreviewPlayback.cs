using System;
using System.Collections.Generic;
using Godot;

// A fixed presentation clock makes pause, stepping and backward seeks reproducible.
internal sealed class BattleAnimationPreviewPlayback : IDisposable
{
    internal const double StepSeconds = 1.0 / 120;
    private readonly BattleBoard2D _board;
    private BattleAnimationPreviewSample _sample;
    private BattleAnimationProfiles _profiles;
    private int _frame;
    private bool _disposed;
    internal double Time => _frame * StepSeconds;
    internal double Duration { get; private set; }
    internal bool Finished => _sample == null || !_board._controller.IsPresentationPlaying;
    internal BattleActionPresentationStage Stage => _board._controller.CurrentActionStage;

    internal BattleAnimationPreviewPlayback(BattleBoard2D board) => _board = board;

    internal void Load(BattleAnimationPreviewSample sample, BattleAnimationProfiles profiles, bool muted)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        profiles.Validate();
        _sample = sample;
        _profiles = profiles;
        string orbitProfile = sample.Action switch
        {
            BattleOrbitFormationPresentation formation => formation.AnimationProfileId,
            BattleOrbitReactionPresentation reaction => reaction.AnimationProfileId,
            _ => null,
        };
        if (orbitProfile != null)
            _profiles = profiles with { OrbitStatusProfiles = new Dictionary<string, string>(profiles.OrbitStatusProfiles)
                { ["arcane_orbit_ready"] = orbitProfile } };
        Rebuild(muted);
    }

    private void Rebuild(bool muted)
    {
        _board._controller.CancelPresentation();
        _board._controller.ClearTerrainFieldVisuals();
        _board._controller.AnimationProfiles = _profiles;
        _board._controller.PlaybackOptions.Muted = muted;
        _board._controller.PlaybackOptions.ManualVisualClock = true;
        _board.Configure(_sample.Board, _sample.Focus);
        _board._controller.PlayPresentation(new[] { _sample.Action });
        double duration = _board._controller.CurrentActionPlayer switch
        {
            BattleFireballPresentationPlayer fireball => fireball.DurationSeconds,
            BattleFrostCollapsePresentationPlayer frost => frost.DurationSeconds,
            BattleRadialWavePresentationPlayer radial => radial.DurationSeconds,
            BattleFrostConePresentationPlayer cone => cone.DurationSeconds,
            BattleFlameConePresentationPlayer flame => flame.DurationSeconds,
            BattleArrowRainPresentationPlayer arrowRain => arrowRain.DurationSeconds,
            BattleMeteorFallPresentationPlayer meteor => meteor.DurationSeconds,
            BattleHailStormPresentationPlayer hail => hail.DurationSeconds,
            BattleCrystalPikePresentationPlayer crystal => crystal.DurationSeconds,
            BattleGravitySinkPresentationPlayer gravity => gravity.DurationSeconds,
            BattleStormCallPresentationPlayer storm => storm.DurationSeconds,
            BattleObsidianShardsPresentationPlayer obsidianShards => obsidianShards.DurationSeconds,
            BattleRimeBurstPresentationPlayer rimeBurst => rimeBurst.DurationSeconds,
            BattleSandstormPresentationPlayer sandstorm => sandstorm.DurationSeconds,
            BattleArcaneCataclysmPresentationPlayer arcanecataclysm => arcanecataclysm.DurationSeconds,
            BattleGraveMistPresentationPlayer gravemist => gravemist.DurationSeconds,
            BattleTempestRingPresentationPlayer tempestring => tempestring.DurationSeconds,
            BattleSunflareBombPresentationPlayer sunflarebomb => sunflarebomb.DurationSeconds,
            BattleTerraPulsePresentationPlayer terrapulse => terrapulse.DurationSeconds,
            BattleThunderclapPresentationPlayer thunderclap => thunderclap.DurationSeconds,
            BattleBallLightningPresentationPlayer balllightning => balllightning.DurationSeconds,
            BattleWhiteoutPresentationPlayer whiteout => whiteout.DurationSeconds,
            BattleGlitterDustPresentationPlayer glitterdust => glitterdust.DurationSeconds,
            BattleArcNetPresentationPlayer arc_net => arc_net.DurationSeconds,
            BattleFaultLinePresentationPlayer fault_line => fault_line.DurationSeconds,
            BattleFlameSpearPresentationPlayer flame_spear => flame_spear.DurationSeconds,
            BattleGlacierEdgePresentationPlayer glacier_edge => glacier_edge.DurationSeconds,
            BattlePhaseBeamPresentationPlayer phase_beam => phase_beam.DurationSeconds,
            BattleSoulChainPresentationPlayer soul_chain => soul_chain.DurationSeconds,
            BattleConfusionWavePresentationPlayer confusion_wave => confusion_wave.DurationSeconds,
            BattlePrismSprayPresentationPlayer prism_spray => prism_spray.DurationSeconds,
            BattleScorchWavePresentationPlayer scorch_wave => scorch_wave.DurationSeconds,
            BattleInfernoPillarPresentationPlayer inferno_pillar => inferno_pillar.DurationSeconds,
            BattleMudWavePresentationPlayer mud_wave => mud_wave.DurationSeconds,
            BattlePhoenixArcPresentationPlayer phoenix_arc => phoenix_arc.DurationSeconds,
            BattlePlasmaBeamPresentationPlayer plasma_beam => plasma_beam.DurationSeconds,
            BattleStoneSpikePresentationPlayer stone_spike => stone_spike.DurationSeconds,
            BattleThunderLancePresentationPlayer thunder_lance => thunder_lance.DurationSeconds,
            BattleVoidSpikePresentationPlayer void_spike => void_spike.DurationSeconds,
            BattleArcaneTurretPresentationPlayer arcane_turret => arcane_turret.DurationSeconds,
            BattleCrystalSentinelPresentationPlayer crystal_sentinel => crystal_sentinel.DurationSeconds,
            BattleEmberWispPresentationPlayer ember_wisp => ember_wisp.DurationSeconds,
            BattleFrostSpritePresentationPlayer frost_sprite => frost_sprite.DurationSeconds,
            BattleEmberMinePresentationPlayer ember_mine => ember_mine.DurationSeconds,
            BattleRunicTrapPresentationPlayer runic_trap => runic_trap.DurationSeconds,
            BattleManaLeechPresentationPlayer mana_leech => mana_leech.DurationSeconds,
            BattleSnowblindPresentationPlayer snowblind => snowblind.DurationSeconds,
            BattleOrganicBurstPresentationPlayer organic => organic.DurationSeconds,
            BattleChainPresentationPlayer chain => chain.DurationSeconds,
            BattleUnitSpellPresentationPlayerBase unitSpell => unitSpell.DurationSeconds,
            BattleRangedShotPresentationPlayer shot => shot.DurationSeconds,
            BattleEnergySlashPresentationPlayer slash => slash.DurationSeconds,
            BattleDirectionalBeamPresentationPlayer beam => beam.DurationSeconds,
            BattleSequentialLancePresentationPlayer lance => lance.DurationSeconds,
            BattleOrderedProjectilePresentationPlayer ordered => ordered.DurationSeconds,
            BattleOrbitFormationPresentationPlayer formation => formation.DurationSeconds,
            BattleOrbitReactionPresentationPlayer reaction => reaction.DurationSeconds,
            BattleRepeatAttackPresentationPlayer repeat => repeat.DurationSeconds,
            _ => 0,
        };
        // Reserve two presentation ticks for event-boundary quantization.
        Duration = Math.Ceiling(duration / StepSeconds + 2) * StepSeconds;
        _frame = 0;
    }

    internal void AdvanceFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Finished) return;
        _board._controller.AdvancePresentation(StepSeconds);
        _board._controller.AdvanceOrbitVisuals(StepSeconds);
        _board._controller.AdvanceTerrainFieldVisuals(StepSeconds);
        _frame++;
    }

    internal void Seek(double seconds)
    {
        if (!double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (_sample == null) return;
        int frame = (int)Math.Round(Math.Clamp(seconds, 0, Duration) / StepSeconds);
        // Reset even when seeking forward: no sound bursts or stale state from a prior replay.
        Rebuild(muted: true);
        for (int i = 0; i < frame && !Finished; i++) AdvanceFrame();
    }

    internal void SetAudio(bool muted, bool paused)
    {
        _board._controller.PlaybackOptions.Muted = muted;
        VisitAudio(_board, muted, paused);
    }

    internal void FrameView()
    {
        if (_sample == null) return;
        Rect2 bounds = default;
        bool hasBounds = false;
        foreach (var unit in _sample.Before)
        {
            var token = _board.unit_layer.GetNodeOrNull<Node2D>(unit.UnitId.ToString());
            if (token?.TokenBody() is not { } body) continue;
            Rect2 rect = body.GetRect();
            Transform2D transform = token.Transform * body.Transform;
            foreach (Vector2 point in new[] { rect.Position, rect.End,
                new Vector2(rect.Position.X, rect.End.Y), new Vector2(rect.End.X, rect.Position.Y) })
            {
                Vector2 corner = transform * point;
                bounds = hasBounds ? bounds.Expand(corner) : new Rect2(corner, Vector2.Zero);
                hasBounds = true;
            }
        }
        if (_board._controller.CurrentActionPlayer is BattleRadialWavePresentationPlayer radial)
        {
            bounds = bounds.Expand(radial.ApparitionBounds.Position).Expand(radial.ApparitionBounds.End);
        }
        if (_sample.Action is BattleGroundImpactPresentation ground)
            foreach (var cell in ground.RawCells)
            {
                Vector2 point = _board._controller.PresentationGroundPosition(cell.Coord, cell.Height);
                bounds = bounds.Expand(point - _board._controller.PresentationTileSize * .5f)
                    .Expand(point + _board._controller.PresentationTileSize * .5f);
            }
        float overhead = _sample.Action is BattleUnitSpellPresentation
            ? _board._controller.PresentationTileWidth * 1.65f
            : _sample.Action is BattleGroundImpactPresentation { Style: BattleGroundPresentationStyle.StormCall
                or BattleGroundPresentationStyle.InfernoPillar or BattleGroundPresentationStyle.PhoenixArc
                or BattleGroundPresentationStyle.StoneSpike or BattleGroundPresentationStyle.EmberMine
                or BattleGroundPresentationStyle.ManaLeech
                or BattleGroundPresentationStyle.ArcaneTurret or BattleGroundPresentationStyle.CrystalSentinel
                or BattleGroundPresentationStyle.EmberWisp or BattleGroundPresentationStyle.FrostSprite }
            ? _board._controller.PresentationTileWidth * 2.65f
            : _sample.Action is BattleGroundImpactPresentation { Style: BattleGroundPresentationStyle.ArrowRain
                or BattleGroundPresentationStyle.MeteorFall or BattleGroundPresentationStyle.HailStorm } ? 400 : 110;
        if (hasBounds) _board.FrameViewportBounds(bounds.GrowIndividual(90, overhead, 90, 100));
    }

    private static void VisitAudio(Node node, bool muted, bool paused)
    {
        if (node is AudioStreamPlayer audio)
        {
            if (muted) audio.Stop();
            else audio.StreamPaused = paused;
        }
        foreach (Node child in node.GetChildren()) VisitAudio(child, muted, paused);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _board._controller?.CancelPresentation();
        _board._controller?.ClearTerrainFieldVisuals();
        if (_board._controller != null) _board._controller.AnimationProfiles = null;
        _sample = null;
        _profiles = null;
    }
}
