using System.Collections.Generic;

// Typed fact-to-template binding. Presets never inspect a skill id or run combat rules.
internal static class BattleAnimationTemplate
{
    internal static IBattleActionPresentationPlayer Create(IBattlePresentationStage stage,
        BattleActionPresentation fact, BattleAnimationProfiles profiles, BattlePresentationPlaybackOptions options) => fact switch
    {
        BattleRepeatAttackPresentation repeat => new BattleRepeatAttackPresentationPlayer(stage, repeat,
            string.IsNullOrEmpty(repeat.AnimationProfileId) ? null
                : profiles.Resolve(repeat.AnimationProfileId, BattleAnimationTemplateKind.AuraRepeatAttack), options),
        BattleGroundImpactPresentation arcane_turret when arcane_turret.Style == BattleGroundPresentationStyle.ArcaneTurret =>
            new BattleArcaneTurretPresentationPlayer(stage, arcane_turret, profiles.Resolve(arcane_turret.AnimationProfileId, BattleAnimationTemplateKind.ArcaneTurret), options),
        BattleGroundImpactPresentation crystal_sentinel when crystal_sentinel.Style == BattleGroundPresentationStyle.CrystalSentinel =>
            new BattleCrystalSentinelPresentationPlayer(stage, crystal_sentinel, profiles.Resolve(crystal_sentinel.AnimationProfileId, BattleAnimationTemplateKind.CrystalSentinel), options),
        BattleGroundImpactPresentation ember_wisp when ember_wisp.Style == BattleGroundPresentationStyle.EmberWisp =>
            new BattleEmberWispPresentationPlayer(stage, ember_wisp, profiles.Resolve(ember_wisp.AnimationProfileId, BattleAnimationTemplateKind.EmberWisp), options),
        BattleGroundImpactPresentation frost_sprite when frost_sprite.Style == BattleGroundPresentationStyle.FrostSprite =>
            new BattleFrostSpritePresentationPlayer(stage, frost_sprite, profiles.Resolve(frost_sprite.AnimationProfileId, BattleAnimationTemplateKind.FrostSprite), options),
        BattleGroundImpactPresentation sunflarebomb when sunflarebomb.Style == BattleGroundPresentationStyle.SunflareBomb =>
            new BattleSunflareBombPresentationPlayer(stage, sunflarebomb, profiles.Resolve(sunflarebomb.AnimationProfileId, BattleAnimationTemplateKind.SunflareBomb), options),
        BattleGroundImpactPresentation terrapulse when terrapulse.Style == BattleGroundPresentationStyle.TerraPulse =>
            new BattleTerraPulsePresentationPlayer(stage, terrapulse, profiles.Resolve(terrapulse.AnimationProfileId, BattleAnimationTemplateKind.TerraPulse), options),
        BattleGroundImpactPresentation thunderclap when thunderclap.Style == BattleGroundPresentationStyle.Thunderclap =>
            new BattleThunderclapPresentationPlayer(stage, thunderclap, profiles.Resolve(thunderclap.AnimationProfileId, BattleAnimationTemplateKind.Thunderclap), options),
        BattleGroundImpactPresentation balllightning when balllightning.Style == BattleGroundPresentationStyle.BallLightning =>
            new BattleBallLightningPresentationPlayer(stage, balllightning, profiles.Resolve(balllightning.AnimationProfileId, BattleAnimationTemplateKind.BallLightning), options),
        BattleGroundImpactPresentation arc_net when arc_net.Style == BattleGroundPresentationStyle.ArcNet =>
            new BattleArcNetPresentationPlayer(stage, arc_net, profiles.Resolve(arc_net.AnimationProfileId, BattleAnimationTemplateKind.ArcNet), options),
        BattleGroundImpactPresentation fault_line when fault_line.Style == BattleGroundPresentationStyle.FaultLine =>
            new BattleFaultLinePresentationPlayer(stage, fault_line, profiles.Resolve(fault_line.AnimationProfileId, BattleAnimationTemplateKind.FaultLine), options),
        BattleGroundImpactPresentation flame_spear when flame_spear.Style == BattleGroundPresentationStyle.FlameSpear =>
            new BattleFlameSpearPresentationPlayer(stage, flame_spear, profiles.Resolve(flame_spear.AnimationProfileId, BattleAnimationTemplateKind.FlameSpear), options),
        BattleGroundImpactPresentation glacier_edge when glacier_edge.Style == BattleGroundPresentationStyle.GlacierEdge =>
            new BattleGlacierEdgePresentationPlayer(stage, glacier_edge, profiles.Resolve(glacier_edge.AnimationProfileId, BattleAnimationTemplateKind.GlacierEdge), options),
        BattleGroundImpactPresentation phase_beam when phase_beam.Style == BattleGroundPresentationStyle.PhaseBeam =>
            new BattlePhaseBeamPresentationPlayer(stage, phase_beam, profiles.Resolve(phase_beam.AnimationProfileId, BattleAnimationTemplateKind.PhaseBeam), options),
        BattleGroundImpactPresentation soul_chain when soul_chain.Style == BattleGroundPresentationStyle.SoulChain =>
            new BattleSoulChainPresentationPlayer(stage, soul_chain, profiles.Resolve(soul_chain.AnimationProfileId, BattleAnimationTemplateKind.SoulChain), options),
        BattleGroundImpactPresentation confusion_wave when confusion_wave.Style == BattleGroundPresentationStyle.ConfusionWave =>
            new BattleConfusionWavePresentationPlayer(stage, confusion_wave, profiles.Resolve(confusion_wave.AnimationProfileId, BattleAnimationTemplateKind.ConfusionWave), options),
        BattleGroundImpactPresentation prism_spray when prism_spray.Style == BattleGroundPresentationStyle.PrismSpray =>
            new BattlePrismSprayPresentationPlayer(stage, prism_spray, profiles.Resolve(prism_spray.AnimationProfileId, BattleAnimationTemplateKind.PrismSpray), options),
        BattleGroundImpactPresentation scorch_wave when scorch_wave.Style == BattleGroundPresentationStyle.ScorchWave =>
            new BattleScorchWavePresentationPlayer(stage, scorch_wave, profiles.Resolve(scorch_wave.AnimationProfileId, BattleAnimationTemplateKind.ScorchWave), options),
        BattleGroundImpactPresentation inferno_pillar when inferno_pillar.Style == BattleGroundPresentationStyle.InfernoPillar =>
            new BattleInfernoPillarPresentationPlayer(stage, inferno_pillar, profiles.Resolve(inferno_pillar.AnimationProfileId, BattleAnimationTemplateKind.InfernoPillar), options),
        BattleGroundImpactPresentation mud_wave when mud_wave.Style == BattleGroundPresentationStyle.MudWave =>
            new BattleMudWavePresentationPlayer(stage, mud_wave, profiles.Resolve(mud_wave.AnimationProfileId, BattleAnimationTemplateKind.MudWave), options),
        BattleGroundImpactPresentation phoenix_arc when phoenix_arc.Style == BattleGroundPresentationStyle.PhoenixArc =>
            new BattlePhoenixArcPresentationPlayer(stage, phoenix_arc, profiles.Resolve(phoenix_arc.AnimationProfileId, BattleAnimationTemplateKind.PhoenixArc), options),
        BattleGroundImpactPresentation plasma_beam when plasma_beam.Style == BattleGroundPresentationStyle.PlasmaBeam =>
            new BattlePlasmaBeamPresentationPlayer(stage, plasma_beam, profiles.Resolve(plasma_beam.AnimationProfileId, BattleAnimationTemplateKind.PlasmaBeam), options),
        BattleGroundImpactPresentation stone_spike when stone_spike.Style == BattleGroundPresentationStyle.StoneSpike =>
            new BattleStoneSpikePresentationPlayer(stage, stone_spike, profiles.Resolve(stone_spike.AnimationProfileId, BattleAnimationTemplateKind.StoneSpike), options),
        BattleGroundImpactPresentation thunder_lance when thunder_lance.Style == BattleGroundPresentationStyle.ThunderLance =>
            new BattleThunderLancePresentationPlayer(stage, thunder_lance, profiles.Resolve(thunder_lance.AnimationProfileId, BattleAnimationTemplateKind.ThunderLance), options),
        BattleGroundImpactPresentation void_spike when void_spike.Style == BattleGroundPresentationStyle.VoidSpike =>
            new BattleVoidSpikePresentationPlayer(stage, void_spike, profiles.Resolve(void_spike.AnimationProfileId, BattleAnimationTemplateKind.VoidSpike), options),
        BattleGroundImpactPresentation ember_mine when ember_mine.Style == BattleGroundPresentationStyle.EmberMine =>
            new BattleEmberMinePresentationPlayer(stage, ember_mine, profiles.Resolve(ember_mine.AnimationProfileId, BattleAnimationTemplateKind.EmberMine), options),
        BattleGroundImpactPresentation runic_trap when runic_trap.Style == BattleGroundPresentationStyle.RunicTrap =>
            new BattleRunicTrapPresentationPlayer(stage, runic_trap, profiles.Resolve(runic_trap.AnimationProfileId, BattleAnimationTemplateKind.RunicTrap), options),
        BattleGroundImpactPresentation mana_leech when mana_leech.Style == BattleGroundPresentationStyle.ManaLeech =>
            new BattleManaLeechPresentationPlayer(stage, mana_leech, profiles.Resolve(mana_leech.AnimationProfileId, BattleAnimationTemplateKind.ManaLeech), options),
        BattleGroundImpactPresentation snowblind when snowblind.Style == BattleGroundPresentationStyle.Snowblind =>
            new BattleSnowblindPresentationPlayer(stage, snowblind, profiles.Resolve(snowblind.AnimationProfileId, BattleAnimationTemplateKind.Snowblind), options),
        BattleGroundImpactPresentation whiteout when whiteout.Style == BattleGroundPresentationStyle.Whiteout =>
            new BattleWhiteoutPresentationPlayer(stage, whiteout, profiles.Resolve(whiteout.AnimationProfileId, BattleAnimationTemplateKind.Whiteout), options),
        BattleGroundImpactPresentation glitterdust when glitterdust.Style == BattleGroundPresentationStyle.GlitterDust =>
            new BattleGlitterDustPresentationPlayer(stage, glitterdust, profiles.Resolve(glitterdust.AnimationProfileId, BattleAnimationTemplateKind.GlitterDust), options),
        BattleGroundImpactPresentation organic when (organic.Style == BattleGroundPresentationStyle.ApocalypseWord
                || organic.Style == BattleGroundPresentationStyle.HallucinatoryField
                || organic.Style == BattleGroundPresentationStyle.LivingMeteor
                || organic.Style == BattleGroundPresentationStyle.Quicksand
                || organic.Style == BattleGroundPresentationStyle.SilenceOrb
                || organic.Style == BattleGroundPresentationStyle.Skybreaker
                || organic.Style == BattleGroundPresentationStyle.StarfallGate
                || organic.Style == BattleGroundPresentationStyle.StaticField
                || organic.Style == BattleGroundPresentationStyle.StormNexus
                || organic.Style == BattleGroundPresentationStyle.WitherField
                || organic.Style == BattleGroundPresentationStyle.ColdSnap
                || organic.Style == BattleGroundPresentationStyle.DispelWave
                || organic.Style == BattleGroundPresentationStyle.PermafrostField
                || organic.Style == BattleGroundPresentationStyle.ArcaneAegis
                || organic.Style == BattleGroundPresentationStyle.ManaFont
                || organic.Style == BattleGroundPresentationStyle.MassHypnosis
                || organic.Style == BattleGroundPresentationStyle.NullZone
                || organic.Style == BattleGroundPresentationStyle.SleepDust
                || organic.Style == BattleGroundPresentationStyle.SpellTotem
                || organic.Style == BattleGroundPresentationStyle.Spellward) =>
            new BattleOrganicBurstPresentationPlayer(stage, organic,
                profiles.Resolve(organic.AnimationProfileId, BattleOrganicBurstPresentationPlayer.TemplateFor(organic.Style)), options),
        BattleGroundImpactPresentation rain when rain.Style == BattleGroundPresentationStyle.ArrowRain =>
            new BattleArrowRainPresentationPlayer(stage, rain, profiles.Resolve(rain.AnimationProfileId, BattleAnimationTemplateKind.ArrowRain), options),
        BattleGroundImpactPresentation meteor when meteor.Style == BattleGroundPresentationStyle.MeteorFall =>
            new BattleMeteorFallPresentationPlayer(stage, meteor, profiles.Resolve(meteor.AnimationProfileId, BattleAnimationTemplateKind.MeteorFall), options),
        BattleGroundImpactPresentation hail when hail.Style == BattleGroundPresentationStyle.HailStorm =>
            new BattleHailStormPresentationPlayer(stage, hail, profiles.Resolve(hail.AnimationProfileId, BattleAnimationTemplateKind.HailStorm), options),
        BattleGroundImpactPresentation crystal when crystal.Style == BattleGroundPresentationStyle.CrystalPike =>
            new BattleCrystalPikePresentationPlayer(stage, crystal, profiles.Resolve(crystal.AnimationProfileId, BattleAnimationTemplateKind.CrystalPike), options),
        BattleGroundImpactPresentation gravity when gravity.Style == BattleGroundPresentationStyle.GravitySink =>
            new BattleGravitySinkPresentationPlayer(stage, gravity, profiles.Resolve(gravity.AnimationProfileId, BattleAnimationTemplateKind.GravitySink), options),
        BattleGroundImpactPresentation obsidianShards when obsidianShards.Style == BattleGroundPresentationStyle.ObsidianShards =>
            new BattleObsidianShardsPresentationPlayer(stage, obsidianShards, profiles.Resolve(obsidianShards.AnimationProfileId, BattleAnimationTemplateKind.ObsidianShards), options),
        BattleGroundImpactPresentation rimeBurst when rimeBurst.Style == BattleGroundPresentationStyle.RimeBurst =>
            new BattleRimeBurstPresentationPlayer(stage, rimeBurst, profiles.Resolve(rimeBurst.AnimationProfileId, BattleAnimationTemplateKind.RimeBurst), options),
        BattleGroundImpactPresentation sandstorm when sandstorm.Style == BattleGroundPresentationStyle.Sandstorm =>
            new BattleSandstormPresentationPlayer(stage, sandstorm, profiles.Resolve(sandstorm.AnimationProfileId, BattleAnimationTemplateKind.Sandstorm), options),
        BattleGroundImpactPresentation arcanecataclysm when arcanecataclysm.Style == BattleGroundPresentationStyle.ArcaneCataclysm =>
            new BattleArcaneCataclysmPresentationPlayer(stage, arcanecataclysm, profiles.Resolve(arcanecataclysm.AnimationProfileId, BattleAnimationTemplateKind.ArcaneCataclysm), options),
        BattleGroundImpactPresentation gravemist when gravemist.Style == BattleGroundPresentationStyle.GraveMist =>
            new BattleGraveMistPresentationPlayer(stage, gravemist, profiles.Resolve(gravemist.AnimationProfileId, BattleAnimationTemplateKind.GraveMist), options),
        BattleGroundImpactPresentation tempestring when tempestring.Style == BattleGroundPresentationStyle.TempestRing =>
            new BattleTempestRingPresentationPlayer(stage, tempestring, profiles.Resolve(tempestring.AnimationProfileId, BattleAnimationTemplateKind.TempestRing), options),
        BattleGroundImpactPresentation storm when storm.Style == BattleGroundPresentationStyle.StormCall =>
            new BattleStormCallPresentationPlayer(stage, storm, profiles.Resolve(storm.AnimationProfileId, BattleAnimationTemplateKind.StormCall), options),
        BattleGroundImpactPresentation flame when flame.Style == BattleGroundPresentationStyle.FlameCone =>
            new BattleFlameConePresentationPlayer(stage, flame, profiles.Resolve(flame.AnimationProfileId, BattleAnimationTemplateKind.FlameCone), options),
        BattleGroundImpactPresentation cone when cone.Style == BattleGroundPresentationStyle.FrostCone =>
            new BattleFrostConePresentationPlayer(stage, cone, profiles.Resolve(cone.AnimationProfileId, BattleAnimationTemplateKind.FrostCone), options),
        BattleGroundImpactPresentation radial when radial.Style == BattleGroundPresentationStyle.RadialWave =>
            new BattleRadialWavePresentationPlayer(stage, radial, profiles.Resolve(radial.AnimationProfileId, BattleAnimationTemplateKind.RadialWave), options),
        BattleDirectionalBeamPresentation beam => new BattleDirectionalBeamPresentationPlayer(stage, beam,
            profiles.Resolve(beam.AnimationProfileId, BattleAnimationTemplateKind.DirectionalBeam), options),
        BattleGroundImpactPresentation frost when frost.Style == BattleGroundPresentationStyle.FrostCollapse =>
            new BattleFrostCollapsePresentationPlayer(stage, frost, profiles.Resolve(frost.AnimationProfileId, BattleAnimationTemplateKind.FrostCollapse), options),
        BattleGroundImpactPresentation ground => new BattleFireballPresentationPlayer(stage, ground,
            profiles.Resolve(ground.AnimationProfileId, BattleAnimationTemplateKind.ProjectileBurst), options),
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

    private static IBattleActionPresentationPlayer CreateUnitSpell(IBattlePresentationStage stage,
        BattleUnitSpellPresentation fact, BattleAnimationProfiles profiles, BattlePresentationPlaybackOptions options)
    {
        if (!profiles.Variants.TryGetValue(fact.AnimationProfileId, out var profile))
            throw new System.IO.InvalidDataException($"Unknown unit spell profile: {fact.AnimationProfileId}");
        return profile.Template switch
        {
            BattleAnimationTemplateKind.AshenMark => new BattleAshenMarkPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.BlackFlame => new BattleBlackFlamePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.BoulderThrow => new BattleBoulderThrowPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.CinderBolt => new BattleCinderBoltPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.ConductiveMark => new BattleConductiveMarkPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.CryoLock => new BattleCryoLockPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.EarthenGrasp => new BattleEarthenGraspPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.EtherPull => new BattleEtherPullPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.FearWhisper => new BattleFearWhisperPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.GlacialPrison => new BattleGlacialPrisonPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.HexOfFrailty => new BattleHexOfFrailtyPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.IceLance => new BattleIceLancePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.ManaBurst => new BattleManaBurstPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.MemorySpike => new BattleMemorySpikePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.MirrorShard => new BattleMirrorShardPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.PhantasmalBlade => new BattlePhantasmalBladePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.ShadowBolt => new BattleShadowBoltPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.ShatterLance => new BattleShatterLancePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.SparkJavelin => new BattleSparkJavelinPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.BoneChill => new BattleBoneChillPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.LifeDrain => new BattleLifeDrainPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.PhantomCage => new BattlePhantomCagePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.SealOfBinding => new BattleSealOfBindingPresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.SoulCage => new BattleSoulCagePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.TimeDilate => new BattleTimeDilatePresentationPlayer(stage, fact, profile, options),
            BattleAnimationTemplateKind.Spellbreaker => new BattleSpellbreakerPresentationPlayer(stage, fact, profile, options),
            _ => throw new System.IO.InvalidDataException("Unit spell requires a registered unit spell template."),
        };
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
