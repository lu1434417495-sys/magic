using System;
using System.Collections.Generic;

// Typed fact-to-template binding. Presets never inspect a skill id or run combat rules.
internal static class BattleAnimationTemplate
{
    internal static readonly float[] SupportedPlaybackSpeeds = { 1.0f, 2.0f, 4.0f };
    private static float _playbackSpeedMultiplier = 1.0f;

    internal static float PlaybackSpeedMultiplier
    {
        get => _playbackSpeedMultiplier;
        set => _playbackSpeedMultiplier = NormalizePlaybackSpeed(value);
    }

    internal static float NormalizePlaybackSpeed(float value)
    {
        if (!float.IsFinite(value) || value < 1.5f)
            return 1.0f;
        if (value < 3.0f)
            return 2.0f;
        return 4.0f;
    }

    internal static float CyclePlaybackSpeed()
    {
        _playbackSpeedMultiplier = _playbackSpeedMultiplier switch
        {
            < 1.5f => 2.0f,
            < 3.0f => 4.0f,
            _ => 1.0f,
        };
        return _playbackSpeedMultiplier;
    }

    internal static string FormatPlaybackSpeedLabel(float speed)
    {
        float normalized = NormalizePlaybackSpeed(speed);
        return $"{(int)MathF.Round(normalized)}×";
    }

    internal static double ScaleDurationSeconds(double baseDurationSeconds)
    {
        if (baseDurationSeconds <= 0.0)
            return 0.0;
        return _playbackSpeedMultiplier == 1.0f
            ? baseDurationSeconds
            : baseDurationSeconds / _playbackSpeedMultiplier;
    }

    internal static double ScaleDeltaSeconds(double deltaSeconds)
    {
        if (deltaSeconds <= 0.0 || !double.IsFinite(deltaSeconds))
            return 0.0;
        return _playbackSpeedMultiplier == 1.0f
            ? deltaSeconds
            : deltaSeconds * _playbackSpeedMultiplier;
    }

    private delegate IBattleActionPresentationPlayer GroundImpactPlayerFactory(
        IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact,
        BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options
    );

    private delegate IBattleActionPresentationPlayer UnitSpellPlayerFactory(
        IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact,
        BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options
    );

    private sealed record GroundImpactBinding(
        BattleAnimationTemplateKind Template,
        GroundImpactPlayerFactory Factory
    );

    private static readonly IReadOnlyDictionary<BattleGroundPresentationStyle, GroundImpactBinding>
        GroundImpactBindings = BuildGroundImpactBindings();

    private static readonly IReadOnlyDictionary<BattleAnimationTemplateKind, UnitSpellPlayerFactory>
        UnitSpellFactories = new Dictionary<BattleAnimationTemplateKind, UnitSpellPlayerFactory>
        {
            [BattleAnimationTemplateKind.AshenMark] = (s, f, p, o) => new BattleAshenMarkPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.BlackFlame] = (s, f, p, o) => new BattleBlackFlamePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.BoulderThrow] = (s, f, p, o) => new BattleBoulderThrowPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.CinderBolt] = (s, f, p, o) => new BattleCinderBoltPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.ConductiveMark] = (s, f, p, o) => new BattleConductiveMarkPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.CryoLock] = (s, f, p, o) => new BattleCryoLockPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.EarthenGrasp] = (s, f, p, o) => new BattleEarthenGraspPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.EtherPull] = (s, f, p, o) => new BattleEtherPullPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.FearWhisper] = (s, f, p, o) => new BattleFearWhisperPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.GlacialPrison] = (s, f, p, o) => new BattleGlacialPrisonPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.HexOfFrailty] = (s, f, p, o) => new BattleHexOfFrailtyPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.IceLance] = (s, f, p, o) => new BattleIceLancePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.ManaBurst] = (s, f, p, o) => new BattleManaBurstPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.MemorySpike] = (s, f, p, o) => new BattleMemorySpikePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.MirrorShard] = (s, f, p, o) => new BattleMirrorShardPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.PhantasmalBlade] = (s, f, p, o) => new BattlePhantasmalBladePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.ShadowBolt] = (s, f, p, o) => new BattleShadowBoltPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.ShatterLance] = (s, f, p, o) => new BattleShatterLancePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.SparkJavelin] = (s, f, p, o) => new BattleSparkJavelinPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.BoneChill] = (s, f, p, o) => new BattleBoneChillPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.LifeDrain] = (s, f, p, o) => new BattleLifeDrainPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.PhantomCage] = (s, f, p, o) => new BattlePhantomCagePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.SealOfBinding] = (s, f, p, o) => new BattleSealOfBindingPresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.SoulCage] = (s, f, p, o) => new BattleSoulCagePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.TimeDilate] = (s, f, p, o) => new BattleTimeDilatePresentationPlayer(s, f, p, o),
            [BattleAnimationTemplateKind.Spellbreaker] = (s, f, p, o) => new BattleSpellbreakerPresentationPlayer(s, f, p, o),
        };

    internal static IBattleActionPresentationPlayer Create(IBattlePresentationStage stage,
        BattleActionPresentation fact, BattleAnimationProfiles profiles, BattlePresentationPlaybackOptions options) => fact switch
    {
        BattleRepeatAttackPresentation repeat => new BattleRepeatAttackPresentationPlayer(stage, repeat,
            string.IsNullOrEmpty(repeat.AnimationProfileId) ? null
                : profiles.Resolve(repeat.AnimationProfileId, BattleAnimationTemplateKind.AuraRepeatAttack), options),
        BattleGroundImpactPresentation ground => CreateGroundImpact(stage, ground, profiles, options),
        BattleDirectionalBeamPresentation beam => new BattleDirectionalBeamPresentationPlayer(stage, beam,
            profiles.Resolve(beam.AnimationProfileId, BattleAnimationTemplateKind.DirectionalBeam), options),
        BattleChainPresentation chain => new BattleChainPresentationPlayer(stage, chain,
            profiles.Resolve(chain.AnimationProfileId, BattleAnimationTemplateKind.Chain), options),
        BattleUnitSpellPresentation unitSpell => CreateUnitSpell(stage, unitSpell, profiles, options),
        BattleRangedShotPresentation shot => new BattleRangedShotPresentationPlayer(stage, shot,
            profiles.Resolve(shot.AnimationProfileId, BattleAnimationTemplateKind.RangedShot), options),
        BattleEnergySlashPresentation slash => new BattleEnergySlashPresentationPlayer(stage, slash,
            profiles.Resolve(slash.AnimationProfileId, BattleAnimationTemplateKind.EnergySlash), options),
        BattleOrderedProjectilePresentation ordered => new BattleOrderedProjectilePresentationPlayer(stage, ordered,
            profiles.Resolve(ordered.AnimationProfileId, BattleAnimationTemplateKind.OrderedProjectiles), options),
        BattleSequentialLancePresentation lance => new BattleSequentialLancePresentationPlayer(stage, lance,
            profiles.Resolve(lance.AnimationProfileId, BattleAnimationTemplateKind.SequentialLance), options),
        _ => null,
    };

    private static IBattleActionPresentationPlayer CreateGroundImpact(
        IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact,
        BattleAnimationProfiles profiles,
        BattlePresentationPlaybackOptions options
    )
    {
        if (GroundImpactBindings.TryGetValue(fact.Style, out GroundImpactBinding binding))
        {
            BattleSpellVisualProfile profile = profiles.Resolve(fact.AnimationProfileId, binding.Template);
            return binding.Factory(stage, fact, profile, options);
        }
        return new BattleFireballPresentationPlayer(
            stage,
            fact,
            profiles.Resolve(fact.AnimationProfileId, BattleAnimationTemplateKind.ProjectileBurst),
            options
        );
    }

    private static IBattleActionPresentationPlayer CreateUnitSpell(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleAnimationProfiles profiles, BattlePresentationPlaybackOptions options)
    {
        if (!profiles.Variants.TryGetValue(fact.AnimationProfileId, out var profile))
            throw new System.IO.InvalidDataException($"Unknown unit spell profile: {fact.AnimationProfileId}");
        if (!UnitSpellFactories.TryGetValue(profile.Template, out UnitSpellPlayerFactory factory))
            throw new System.IO.InvalidDataException("Unit spell requires a registered unit spell template.");
        return factory(stage, fact, profile, options);
    }

    private static IReadOnlyDictionary<BattleGroundPresentationStyle, GroundImpactBinding> BuildGroundImpactBindings()
    {
        var map = new Dictionary<BattleGroundPresentationStyle, GroundImpactBinding>
        {
            [BattleGroundPresentationStyle.ArcaneTurret] = new(BattleAnimationTemplateKind.ArcaneTurret, (s, f, p, o) => new BattleArcaneTurretPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.CrystalSentinel] = new(BattleAnimationTemplateKind.CrystalSentinel, (s, f, p, o) => new BattleCrystalSentinelPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.EmberWisp] = new(BattleAnimationTemplateKind.EmberWisp, (s, f, p, o) => new BattleEmberWispPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.FrostSprite] = new(BattleAnimationTemplateKind.FrostSprite, (s, f, p, o) => new BattleFrostSpritePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.SunflareBomb] = new(BattleAnimationTemplateKind.SunflareBomb, (s, f, p, o) => new BattleSunflareBombPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.TerraPulse] = new(BattleAnimationTemplateKind.TerraPulse, (s, f, p, o) => new BattleTerraPulsePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.Thunderclap] = new(BattleAnimationTemplateKind.Thunderclap, (s, f, p, o) => new BattleThunderclapPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.BallLightning] = new(BattleAnimationTemplateKind.BallLightning, (s, f, p, o) => new BattleBallLightningPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ArcNet] = new(BattleAnimationTemplateKind.ArcNet, (s, f, p, o) => new BattleArcNetPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.FaultLine] = new(BattleAnimationTemplateKind.FaultLine, (s, f, p, o) => new BattleFaultLinePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.FlameSpear] = new(BattleAnimationTemplateKind.FlameSpear, (s, f, p, o) => new BattleFlameSpearPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.GlacierEdge] = new(BattleAnimationTemplateKind.GlacierEdge, (s, f, p, o) => new BattleGlacierEdgePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.PhaseBeam] = new(BattleAnimationTemplateKind.PhaseBeam, (s, f, p, o) => new BattlePhaseBeamPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.SoulChain] = new(BattleAnimationTemplateKind.SoulChain, (s, f, p, o) => new BattleSoulChainPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ConfusionWave] = new(BattleAnimationTemplateKind.ConfusionWave, (s, f, p, o) => new BattleConfusionWavePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.PrismSpray] = new(BattleAnimationTemplateKind.PrismSpray, (s, f, p, o) => new BattlePrismSprayPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ScorchWave] = new(BattleAnimationTemplateKind.ScorchWave, (s, f, p, o) => new BattleScorchWavePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.InfernoPillar] = new(BattleAnimationTemplateKind.InfernoPillar, (s, f, p, o) => new BattleInfernoPillarPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.MudWave] = new(BattleAnimationTemplateKind.MudWave, (s, f, p, o) => new BattleMudWavePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.PhoenixArc] = new(BattleAnimationTemplateKind.PhoenixArc, (s, f, p, o) => new BattlePhoenixArcPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.PlasmaBeam] = new(BattleAnimationTemplateKind.PlasmaBeam, (s, f, p, o) => new BattlePlasmaBeamPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.StoneSpike] = new(BattleAnimationTemplateKind.StoneSpike, (s, f, p, o) => new BattleStoneSpikePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ThunderLance] = new(BattleAnimationTemplateKind.ThunderLance, (s, f, p, o) => new BattleThunderLancePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.VoidSpike] = new(BattleAnimationTemplateKind.VoidSpike, (s, f, p, o) => new BattleVoidSpikePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.EmberMine] = new(BattleAnimationTemplateKind.EmberMine, (s, f, p, o) => new BattleEmberMinePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.RunicTrap] = new(BattleAnimationTemplateKind.RunicTrap, (s, f, p, o) => new BattleRunicTrapPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ManaLeech] = new(BattleAnimationTemplateKind.ManaLeech, (s, f, p, o) => new BattleManaLeechPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.Snowblind] = new(BattleAnimationTemplateKind.Snowblind, (s, f, p, o) => new BattleSnowblindPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.Whiteout] = new(BattleAnimationTemplateKind.Whiteout, (s, f, p, o) => new BattleWhiteoutPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.GlitterDust] = new(BattleAnimationTemplateKind.GlitterDust, (s, f, p, o) => new BattleGlitterDustPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ArrowRain] = new(BattleAnimationTemplateKind.ArrowRain, (s, f, p, o) => new BattleArrowRainPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.MeteorFall] = new(BattleAnimationTemplateKind.MeteorFall, (s, f, p, o) => new BattleMeteorFallPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.HailStorm] = new(BattleAnimationTemplateKind.HailStorm, (s, f, p, o) => new BattleHailStormPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.CrystalPike] = new(BattleAnimationTemplateKind.CrystalPike, (s, f, p, o) => new BattleCrystalPikePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.GravitySink] = new(BattleAnimationTemplateKind.GravitySink, (s, f, p, o) => new BattleGravitySinkPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ObsidianShards] = new(BattleAnimationTemplateKind.ObsidianShards, (s, f, p, o) => new BattleObsidianShardsPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.RimeBurst] = new(BattleAnimationTemplateKind.RimeBurst, (s, f, p, o) => new BattleRimeBurstPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.Sandstorm] = new(BattleAnimationTemplateKind.Sandstorm, (s, f, p, o) => new BattleSandstormPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.ArcaneCataclysm] = new(BattleAnimationTemplateKind.ArcaneCataclysm, (s, f, p, o) => new BattleArcaneCataclysmPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.GraveMist] = new(BattleAnimationTemplateKind.GraveMist, (s, f, p, o) => new BattleGraveMistPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.TempestRing] = new(BattleAnimationTemplateKind.TempestRing, (s, f, p, o) => new BattleTempestRingPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.StormCall] = new(BattleAnimationTemplateKind.StormCall, (s, f, p, o) => new BattleStormCallPresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.FlameCone] = new(BattleAnimationTemplateKind.FlameCone, (s, f, p, o) => new BattleFlameConePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.FrostCone] = new(BattleAnimationTemplateKind.FrostCone, (s, f, p, o) => new BattleFrostConePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.RadialWave] = new(BattleAnimationTemplateKind.RadialWave, (s, f, p, o) => new BattleRadialWavePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.FrostCollapse] = new(BattleAnimationTemplateKind.FrostCollapse, (s, f, p, o) => new BattleFrostCollapsePresentationPlayer(s, f, p, o)),
            [BattleGroundPresentationStyle.Fireball] = new(BattleAnimationTemplateKind.ProjectileBurst, (s, f, p, o) => new BattleFireballPresentationPlayer(s, f, p, o)),
        };

        BattleGroundPresentationStyle[] organicStyles =
        {
            BattleGroundPresentationStyle.ApocalypseWord,
            BattleGroundPresentationStyle.HallucinatoryField,
            BattleGroundPresentationStyle.LivingMeteor,
            BattleGroundPresentationStyle.Quicksand,
            BattleGroundPresentationStyle.SilenceOrb,
            BattleGroundPresentationStyle.Skybreaker,
            BattleGroundPresentationStyle.StarfallGate,
            BattleGroundPresentationStyle.StaticField,
            BattleGroundPresentationStyle.StormNexus,
            BattleGroundPresentationStyle.WitherField,
            BattleGroundPresentationStyle.ColdSnap,
            BattleGroundPresentationStyle.DispelWave,
            BattleGroundPresentationStyle.PermafrostField,
            BattleGroundPresentationStyle.ArcaneAegis,
            BattleGroundPresentationStyle.ManaFont,
            BattleGroundPresentationStyle.MassHypnosis,
            BattleGroundPresentationStyle.NullZone,
            BattleGroundPresentationStyle.SleepDust,
            BattleGroundPresentationStyle.SpellTotem,
            BattleGroundPresentationStyle.Spellward,
        };
        foreach (BattleGroundPresentationStyle style in organicStyles)
        {
            map[style] = new(
                BattleOrganicBurstPresentationPlayer.TemplateFor(style),
                (s, f, p, o) => new BattleOrganicBurstPresentationPlayer(s, f, p, o)
            );
        }
        return map;
    }
}

// Per-board controls; preview seeking never changes audio on another board.
internal sealed class BattlePresentationPlaybackOptions
{
    internal bool Muted { get; set; }
    internal bool ManualVisualClock { get; set; }
    // Diagnostic observer only. Every requested cue is recorded, including muted
    // and headless playback; recording never changes what is played.
    internal BattlePresentationSoundRecord SoundRecord { get; set; }
}

internal readonly record struct BattlePresentationSoundEntry(
    string Owner, BattleAnimationSound Cue, float VolumeDb, float Pitch);

internal sealed class BattlePresentationSoundRecord
{
    private readonly List<BattlePresentationSoundEntry> _entries = new();
    internal IReadOnlyList<BattlePresentationSoundEntry> Entries => _entries;
    internal void Add(BattlePresentationSoundEntry entry) => _entries.Add(entry);
    internal void Clear() => _entries.Clear();
}
