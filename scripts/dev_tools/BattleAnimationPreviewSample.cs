using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

internal enum BattleAnimationPreviewKind { Fireball, ChainLightning, AimedShot, PinningShot, ArmorPiercer, ArcaneMissile, ArcaneOrbit, ArcaneOrbitReaction, EnergySlash, AzureDragon, ForceLance, FrostCollapse, BansheeWail, FrostCone, BurningHands, SaintBladeCombo, ArrowRain, FarHorizon, CometDrop, HailStorm, CrystalPike, GravitySink, StormCall, ObsidianShards, RimeBurst, Sandstorm, ArcaneCataclysm, GraveMist, TempestRing, SunflareBomb, TerraPulse, Thunderclap, BallLightning, Whiteout, GlitterDust, ApocalypseWord, HallucinatoryField, LivingMeteor, Quicksand, SilenceOrb, Skybreaker, StarfallGate, StaticField, StormNexus, WitherField, ColdSnap, DispelWave, PermafrostField, ArcaneAegis, ManaFont, MassHypnosis, NullZone, SleepDust, SpellTotem, Spellward, ArcNet, FaultLine, FlameSpear, GlacierEdge, PhaseBeam, SoulChain, ConfusionWave, PrismSpray, ScorchWave, Snowblind, InfernoPillar, MudWave, PhoenixArc, PlasmaBeam, StoneSpike, ThunderLance, VoidSpike, EmberMine, RunicTrap, ManaLeech, AshenMark, BlackFlame, BoulderThrow, CinderBolt, ConductiveMark, CryoLock, EarthenGrasp, EtherPull, FearWhisper, GlacialPrison, HexOfFrailty, IceLance, ManaBurst, MemorySpike, MirrorShard, PhantasmalBlade, ShadowBolt, ShatterLance, SparkJavelin, Spellbreaker, BoneChill, LifeDrain, PhantomCage, SealOfBinding, SoulCage, TimeDilate, ArcaneTurret, CrystalSentinel, EmberWisp, FrostSprite }
internal enum BattleAnimationPreviewResult { Damage, Save, Shield, Kill, Blocked, Fizzle, Miss, Critical, Stagger, DeepArmorBreak }

internal sealed record BattleAnimationPreviewSettings(
    BattleAnimationPreviewKind Kind, BattleAnimationPreviewResult Result,
    StringName Appearance, BattleFacing Facing, int Distance, int Height, int Count, string ProfileId = "",
    bool FullCoverage = false);

// Deliberately authored display samples, never a combat simulator or a save/session owner.
internal sealed partial record BattleAnimationPreviewSample(
    BattleBoardRenderSnapshot Board, BattleActionPresentation Action, Vector2I Focus,
    IReadOnlyList<BattleActionUnitSnapshot> Before, IReadOnlyList<BattleActionUnitSnapshot> After)
{
    private static BattleGroundPresentationStyle OrganicStyle(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.ApocalypseWord => BattleGroundPresentationStyle.ApocalypseWord,
        BattleAnimationPreviewKind.HallucinatoryField => BattleGroundPresentationStyle.HallucinatoryField,
        BattleAnimationPreviewKind.LivingMeteor => BattleGroundPresentationStyle.LivingMeteor,
        BattleAnimationPreviewKind.Quicksand => BattleGroundPresentationStyle.Quicksand,
        BattleAnimationPreviewKind.SilenceOrb => BattleGroundPresentationStyle.SilenceOrb,
        BattleAnimationPreviewKind.Skybreaker => BattleGroundPresentationStyle.Skybreaker,
        BattleAnimationPreviewKind.StarfallGate => BattleGroundPresentationStyle.StarfallGate,
        BattleAnimationPreviewKind.StaticField => BattleGroundPresentationStyle.StaticField,
        BattleAnimationPreviewKind.StormNexus => BattleGroundPresentationStyle.StormNexus,
        BattleAnimationPreviewKind.WitherField => BattleGroundPresentationStyle.WitherField,
        _ => throw new ArgumentException("Unsupported organic sample."),
    };

    private static string OrganicProfile(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.ApocalypseWord => "apocalypse_word",
        BattleAnimationPreviewKind.HallucinatoryField => "hallucinatory_field",
        BattleAnimationPreviewKind.LivingMeteor => "living_meteor",
        BattleAnimationPreviewKind.Quicksand => "quicksand",
        BattleAnimationPreviewKind.SilenceOrb => "silence_orb",
        BattleAnimationPreviewKind.Skybreaker => "skybreaker",
        BattleAnimationPreviewKind.StarfallGate => "starfall_gate",
        BattleAnimationPreviewKind.StaticField => "static_field",
        BattleAnimationPreviewKind.StormNexus => "storm_nexus",
        BattleAnimationPreviewKind.WitherField => "wither_field",
        _ => throw new ArgumentException("Unsupported organic sample."),
    };

    internal static BattleAnimationPreviewSample Create(BattleAnimationPreviewSettings settings)
    {
        if (IsSpectralGround(settings.Kind)) return CreateElementalTen(settings);
        if (IsUnitSpellSample(settings.Kind)) return CreateUnitSpellTen(settings);
        if (IsElementalTen(settings.Kind)) return CreateElementalTen(settings);
        if (IsDirectionalTen(settings.Kind)) return CreateDirectionalTen(settings);
        if (IsSupportControl(settings.Kind)) return CreateSupportControl(settings);
        // Authored preview facts, just like the sample HP values below. Production
        // captures obtain these types from committed DamageEvents instead.
        DamageTagKind sampleDamageKind = settings.Kind switch
        {
            BattleAnimationPreviewKind.ChainLightning or BattleAnimationPreviewKind.StormCall or BattleAnimationPreviewKind.TempestRing or BattleAnimationPreviewKind.Thunderclap or BattleAnimationPreviewKind.BallLightning => DamageTagKind.Lightning,
            BattleAnimationPreviewKind.GlitterDust or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.SilenceOrb => DamageTagKind.Psychic,
            BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.WitherField => DamageTagKind.NegativeEnergy,
            BattleAnimationPreviewKind.Quicksand => DamageTagKind.PhysicalBlunt,
            BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus => DamageTagKind.Lightning,
            BattleAnimationPreviewKind.TerraPulse => DamageTagKind.PhysicalBlunt,
            BattleAnimationPreviewKind.CrystalPike or BattleAnimationPreviewKind.ObsidianShards => DamageTagKind.PhysicalPierce,
            BattleAnimationPreviewKind.Sandstorm => DamageTagKind.PhysicalSlash,
            BattleAnimationPreviewKind.GravitySink => DamageTagKind.PhysicalBlunt,
            BattleAnimationPreviewKind.FrostCollapse or BattleAnimationPreviewKind.FrostCone or BattleAnimationPreviewKind.HailStorm or BattleAnimationPreviewKind.RimeBurst or BattleAnimationPreviewKind.Whiteout => DamageTagKind.Freeze,
            BattleAnimationPreviewKind.BansheeWail or BattleAnimationPreviewKind.GraveMist => DamageTagKind.NegativeEnergy,
            BattleAnimationPreviewKind.ArcaneCataclysm or BattleAnimationPreviewKind.ForceLance or BattleAnimationPreviewKind.AzureDragon
                or BattleAnimationPreviewKind.ArcaneMissile or BattleAnimationPreviewKind.ArcaneOrbitReaction => DamageTagKind.Force,
            BattleAnimationPreviewKind.EnergySlash or BattleAnimationPreviewKind.SaintBladeCombo => DamageTagKind.PhysicalSlash,
            BattleAnimationPreviewKind.AimedShot or BattleAnimationPreviewKind.PinningShot
                or BattleAnimationPreviewKind.ArmorPiercer or BattleAnimationPreviewKind.ArrowRain or BattleAnimationPreviewKind.FarHorizon => DamageTagKind.PhysicalPierce,
            _ => DamageTagKind.Fire,
        };
        BattleDamagePresentation SampleDamage(int hp, int shield) => hp > 0 || shield > 0
            ? new(new[] { new BattleDamageComponent(sampleDamageKind, hp, shield) }) : BattleDamagePresentation.Empty;
        Vector2I center = new(7, 7);
        Vector2I direction = BattleFacingRules.Direction(settings.Facing);
        Vector2I across = new(-direction.Y, direction.X);
        bool beam = settings.Kind == BattleAnimationPreviewKind.AzureDragon;
        bool lance = settings.Kind == BattleAnimationPreviewKind.ForceLance;
        bool frost = settings.Kind == BattleAnimationPreviewKind.FrostCollapse;
        bool radial = settings.Kind == BattleAnimationPreviewKind.BansheeWail;
        bool cone = settings.Kind == BattleAnimationPreviewKind.FrostCone;
        bool flame = settings.Kind == BattleAnimationPreviewKind.BurningHands;
        bool auraRepeat = settings.Kind == BattleAnimationPreviewKind.SaintBladeCombo;
        bool arrowRain = settings.Kind == BattleAnimationPreviewKind.ArrowRain;
        bool meteor = settings.Kind == BattleAnimationPreviewKind.CometDrop;
        bool hail = settings.Kind == BattleAnimationPreviewKind.HailStorm;
        bool crystal = settings.Kind == BattleAnimationPreviewKind.CrystalPike;
        bool gravity = settings.Kind == BattleAnimationPreviewKind.GravitySink;
        bool storm = settings.Kind == BattleAnimationPreviewKind.StormCall;
        bool obsidian = settings.Kind == BattleAnimationPreviewKind.ObsidianShards;
        bool rime = settings.Kind == BattleAnimationPreviewKind.RimeBurst;
        bool sandstorm = settings.Kind == BattleAnimationPreviewKind.Sandstorm;
        bool arcane = settings.Kind == BattleAnimationPreviewKind.ArcaneCataclysm;
        bool grave = settings.Kind == BattleAnimationPreviewKind.GraveMist;
        bool tempest = settings.Kind == BattleAnimationPreviewKind.TempestRing;
        bool sunflare = settings.Kind == BattleAnimationPreviewKind.SunflareBomb;
        bool terra = settings.Kind == BattleAnimationPreviewKind.TerraPulse;
        bool thunder = settings.Kind == BattleAnimationPreviewKind.Thunderclap;
        bool ball = settings.Kind == BattleAnimationPreviewKind.BallLightning;
        bool whiteout = settings.Kind == BattleAnimationPreviewKind.Whiteout;
        bool glitter = settings.Kind == BattleAnimationPreviewKind.GlitterDust;
        bool organic = settings.Kind is BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.LivingMeteor or BattleAnimationPreviewKind.Quicksand or BattleAnimationPreviewKind.SilenceOrb or BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StarfallGate or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus or BattleAnimationPreviewKind.WitherField;
        bool selfCentered = radial || tempest || terra || thunder;
        bool groundArea = crystal || gravity || storm || obsidian || rime || sandstorm || arcane || grave || tempest || sunflare || terra || thunder || ball || whiteout || glitter || organic;
        int distance = arrowRain ? Math.Max(settings.Distance, 2) : settings.Distance;
        IReadOnlyList<Vector2I> arrowRainOffsets = settings.FullCoverage
            ? Enumerable.Range(-1, 3).SelectMany(y => Enumerable.Range(-1, 3)
                .Select(x => new Vector2I(x, y))).ToArray()
            : new[] { new Vector2I(-1, -1), new Vector2I(0, -1), new Vector2I(-1, 0), Vector2I.Zero };
        var source = Unit("preview_caster", "施法者", "player", settings.Appearance,
            center - direction * (selfCentered ? 0 : cone || flame ? 1 : beam ? settings.Distance / 2 : distance), settings.Facing, 0, 100, 0);
        var before = new List<BattleActionUnitSnapshot> { source };
        var after = new List<BattleActionUnitSnapshot> { source };
        var cells = new Dictionary<Vector2I, BattleBoardCellSnapshot>();
        for (int y = 0; y < 15; y++)
            for (int x = 0; x < 15; x++)
            {
                var coord = new Vector2I(x, y);
                int height = Math.Abs(x - center.X) <= 2 && Math.Abs(y - center.Y) <= 2 ? settings.Height : 0;
                cells.Add(coord, new(coord, height, "land", null, null));
            }
        if (selfCentered) { source = source with { Height = settings.Height }; before[0] = source; after[0] = source; }
        cells[source.Anchor] = new(source.Anchor, selfCentered ? settings.Height : 0, "land", null, null);
        bool orbit = settings.Kind is BattleAnimationPreviewKind.ArcaneOrbit or BattleAnimationPreviewKind.ArcaneOrbitReaction;
        int count = arrowRain ? Math.Min(settings.Count, arrowRainOffsets.Count)
            : auraRepeat ? 1 : beam ? Math.Min(settings.Count, settings.Distance)
            : orbit ? 1 : frost || radial || cone || flame || meteor || hail || groundArea || settings.Kind == BattleAnimationPreviewKind.ChainLightning ? settings.Count
            : lance ? settings.Count
            : settings.Kind == BattleAnimationPreviewKind.ArcaneMissile ? 2
            : settings.Kind is BattleAnimationPreviewKind.AimedShot or BattleAnimationPreviewKind.PinningShot or BattleAnimationPreviewKind.ArmorPiercer or BattleAnimationPreviewKind.EnergySlash or BattleAnimationPreviewKind.FarHorizon ? 1 : 3;
        bool cancelled = settings.Result == BattleAnimationPreviewResult.Fizzle;
        bool blocked = settings.Result == BattleAnimationPreviewResult.Blocked;
        var hops = new List<BattleChainPresentationHop>();
        var targets = new List<BattleGroundImpactTarget>();
        BattleActionUnitSnapshot origin = source;
        for (int i = 0; i < count; i++)
        {
            Vector2I coord = center + across * (i == 0 ? 0 : i % 2 == 1 ? (i + 1) / 2 : -i / 2);
            if (selfCentered) coord = center + new[] { Vector2I.Left, Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.One }[i];
            if (cone) coord = center + new[] { Vector2I.Zero, across, -across, direction * 3, direction * 6 }[i];
            if (flame) coord = center + new[] { Vector2I.Zero, direction + across, direction - across, direction * 2, direction * 2 + across * 2 }[i];
            if (arrowRain) coord = center + arrowRainOffsets[i];
            if (beam) coord = source.Anchor + direction * (count == 1 ? settings.Distance
                : 1 + i * (settings.Distance - 1) / (count - 1));
            if (lance) coord = source.Anchor + direction * (settings.Distance + i);
            int hp = settings.Result == BattleAnimationPreviewResult.Kill
                ? settings.Kind == BattleAnimationPreviewKind.ArcaneMissile ? 8 : 18 : 100;
            int shield = settings.Result == BattleAnimationPreviewResult.Shield ? 40 : 0;
            var target = Unit($"preview_target_{i}", $"目标 {i + 1}", "enemy", "battle.unit.player.shield_warrior",
                coord, (BattleFacing)(((int)settings.Facing + 2) % 4), cells[coord].Height, hp, shield);
            if (obsidian && i == 0)
                target = target with
                {
                    StatusVisuals = Array.AsReadOnly(new[]
                    {
                        new BattleStatusVisualSnapshot("armor_break", 1),
                    }),
                };
            int damage = cancelled || blocked || shield > 0 || settings.Result == BattleAnimationPreviewResult.Miss
                ? 0 : settings.Result == BattleAnimationPreviewResult.Save ? 15 : Math.Min(hp, 30);
            int absorbed = cancelled || blocked ? 0 : Math.Min(shield, 30);
            var impact = target with { Hp = hp - damage, Shield = shield - absorbed, IsAlive = hp > damage };
            bool frozen = frost && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (frozen) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("frozen", 1) }) };
            bool frightened = radial && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (frightened) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("frightened", 1) }) };
            bool slowed = (cone || hail || whiteout) && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (slowed) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("slow", 3) }) };
            bool burning = (flame || sunflare) && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (burning) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("burning", sunflare ? 3 : 1) }) };
            bool marked = (meteor || crystal || gravity || arcane || terra || glitter || settings.Kind is BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.LivingMeteor or BattleAnimationPreviewKind.Quicksand or BattleAnimationPreviewKind.SilenceOrb or BattleAnimationPreviewKind.StarfallGate) && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (marked) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("marked", terra || glitter ? 3 : 2) }) };
            bool shocked = (storm || tempest || thunder || ball || settings.Kind is BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus) && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (shocked) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("shocked", 3) }) };
            bool frail = (grave || settings.Kind == BattleAnimationPreviewKind.WitherField) && !cancelled && !blocked && impact.IsAlive && settings.Result != BattleAnimationPreviewResult.Save;
            if (frail) impact = impact with { StatusVisuals = Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("hex_of_frailty", 3) }) };
            before.Add(target); after.Add(impact);
            bool saved = settings.Result == BattleAnimationPreviewResult.Save;
            if (!cancelled && (!blocked || i == 0))
            {
                hops.Add(new(origin, target, impact, origin.Anchor, target.Anchor, false, blocked,
                    blocked ? ((Vector2)origin.Anchor).Lerp(target.Anchor, 0.8f) : null,
                    damage, absorbed, saved, !blocked && !saved && shield == 0 && impact.IsAlive)
                    { DamagePresentation = SampleDamage(damage, absorbed) });
                origin = impact;
            }
            if (!cancelled && !blocked)
                targets.Add(new(target, impact, damage, absorbed, saved, flame || sunflare ? burning : arrowRain || meteor || hail || groundArea ? false : !saved && damage > 0 && impact.IsAlive,
                    false, Array.Empty<BattleGroundImpactSave>(), impact)
                    { DamagePresentation = SampleDamage(damage, absorbed),
                        HasAttackRoll = arrowRain, Hit = arrowRain && settings.Result != BattleAnimationPreviewResult.Miss,
                        Critical = arrowRain && settings.Result == BattleAnimationPreviewResult.Critical,
                        BonusConditionMet = obsidian && i == 0 && !saved && damage > 0,
                        AppliedStatusIds = frail ? Array.AsReadOnly(new StringName[] { "hex_of_frailty" }) : shocked ? Array.AsReadOnly(new StringName[] { "shocked" }) : marked ? Array.AsReadOnly(new StringName[] { "marked" }) : burning ? Array.AsReadOnly(new StringName[] { "burning" }) : slowed ? Array.AsReadOnly(new StringName[] { "slow" }) : frightened ? Array.AsReadOnly(new StringName[] { "frightened" }) : frozen ? Array.AsReadOnly(new StringName[] { "frozen" }) : Array.Empty<StringName>() });
        }

        BattleActionPresentation action;
        if (auraRepeat)
        {
            var stages = new List<BattleRepeatAttackPresentationStage>();
            var current = before[1];
            var reason = blocked ? BattleRepeatAttackPresentationEndReason.BarrierBlocked
                : BattleRepeatAttackPresentationEndReason.Completed;
            for (int i = 0; !blocked && !cancelled && current.IsAlive && i < Math.Clamp(settings.Count, 1, 8); i++)
            {
                bool hit = settings.Result != BattleAnimationPreviewResult.Miss;
                bool critical = settings.Result == BattleAnimationPreviewResult.Critical && i == 0;
                // Authored display values only; the formal command regression exercises real settlement.
                int amount = !hit ? 0 : critical ? 36 : 18;
                int absorbed = Math.Min(current.Shield, amount);
                int damage = Math.Min(current.Hp, amount - absorbed);
                var impact = current with { Hp = current.Hp - damage, Shield = current.Shield - absorbed,
                    IsAlive = current.Hp > damage };
                stages.Add(new(i, source, current, source, impact, Array.AsReadOnly(new[] { source, impact }),
                    hit, critical, false, damage, absorbed, false, 0, settings.Facing)
                    { DamagePresentation = SampleDamage(damage, absorbed) });
                current = impact;
                if (!hit) { reason = BattleRepeatAttackPresentationEndReason.Miss; break; }
                if (!impact.IsAlive) reason = BattleRepeatAttackPresentationEndReason.TargetDown;
            }
            after[1] = current;
            action = new BattleRepeatAttackPresentation(BattleRepeatAttackPresentationStyle.MeleeWeapon,
                source, before[1], stages.AsReadOnly(), after.AsReadOnly(), reason,
                blocked ? ((Vector2)source.Anchor).Lerp(before[1].Anchor, .55f) : null, CombatResourceKind.Aura)
                { AnimationProfileId = string.IsNullOrEmpty(settings.ProfileId) ? "saint_blade_combo" : settings.ProfileId };
        }
        else if (beam)
        {
            Vector2I endpoint = source.Anchor + direction * settings.Distance;
            var path = Enumerable.Range(1, settings.Distance).Select(i => source.Anchor + direction * i)
                .Select(c => new BattleGroundImpactCell(c, cells[c].Height)).ToArray();
            var contacts = new List<BattleDirectionalBeamContact>();
            var checkpoints = new List<BattlePresentationParticipantCheckpoint>();
            var current = before.ToArray();
            checkpoints.Add(new(BattlePresentationCheckpointKind.Prelude, 0, Array.AsReadOnly(current.ToArray())));
            for (int i = 1; !cancelled && !blocked && i < before.Count; i++)
            {
                checkpoints.Add(new(BattlePresentationCheckpointKind.BeforeContact, i - 1, Array.AsReadOnly(current.ToArray())));
                contacts.Add(new(before[i], after[i], before[i].Hp - after[i].Hp,
                    before[i].Shield - after[i].Shield, false, Array.FindIndex(path, c => c.Coord == before[i].Anchor))
                    { DamagePresentation = SampleDamage(before[i].Hp - after[i].Hp, before[i].Shield - after[i].Shield) });
                current[i] = after[i];
                checkpoints.Add(new(BattlePresentationCheckpointKind.Contact, i - 1, Array.AsReadOnly(current.ToArray())));
                checkpoints.Add(new(BattlePresentationCheckpointKind.Landing, i - 1, Array.AsReadOnly(current.ToArray())));
            }
            checkpoints.Add(new(BattlePresentationCheckpointKind.Terminal, 0, after.AsReadOnly()));
            var barriers = blocked ? new[] { new BattleGroundBarrierContact("preview_barrier", "layer", path[0].Coord,
                source.Anchor + (Vector2)direction * .5f, 0) } : Array.Empty<BattleGroundBarrierContact>();
            action = new BattleDirectionalBeamPresentation(source, source, settings.Facing, endpoint, cells[endpoint].Height,
                path, blocked ? Array.Empty<BattleGroundImpactCell>() : path, barriers, contacts.AsReadOnly(), 9, !cancelled,
                string.IsNullOrEmpty(settings.ProfileId) ? "azure_dragon" : settings.ProfileId)
                { Participants = new(before.AsReadOnly(), checkpoints.AsReadOnly()) };
        }
        else if (lance)
        {
            // The fixture deliberately materializes only resolved contacts. A miss ends at its target;
            // obstruction lands just beyond the first hit, so no unseen target can lose HP in a seek.
            int contactCount = cancelled ? 0 : blocked ? 1
                : settings.Result == BattleAnimationPreviewResult.Miss ? Math.Min(count, count == 1 ? 1 : 2) : count;
            var contacts = new List<BattleSequentialLanceContact>();
            var checkpoints = new List<BattlePresentationParticipantCheckpoint>();
            var current = before.ToArray();
            checkpoints.Add(new(BattlePresentationCheckpointKind.Prelude, 0, Array.AsReadOnly(current.ToArray())));
            for (int i = 0; i < contactCount; i++)
            {
                bool miss = settings.Result == BattleAnimationPreviewResult.Miss && i == contactCount - 1;
                var target = current[i + 1];
                int absorbed = miss ? 0 : Math.Min(target.Shield, 30);
                int damage = miss ? 0 : Math.Min(target.Hp, Math.Max(0,
                    (settings.Result == BattleAnimationPreviewResult.Critical ? 45 : 30) - absorbed));
                var impact = target with { Hp = target.Hp - damage, Shield = target.Shield - absorbed,
                    IsAlive = target.Hp > damage };
                checkpoints.Add(new(BattlePresentationCheckpointKind.BeforeContact, i, Array.AsReadOnly(current.ToArray())));
                contacts.Add(new(target, impact, miss ? BattleSequentialLanceOutcome.Miss : BattleSequentialLanceOutcome.Hit,
                    damage, absorbed, settings.Result == BattleAnimationPreviewResult.Critical && !miss, false)
                    { DamagePresentation = SampleDamage(damage, absorbed) });
                current[i + 1] = impact;
                checkpoints.Add(new(BattlePresentationCheckpointKind.Contact, i, Array.AsReadOnly(current.ToArray())));
                checkpoints.Add(new(BattlePresentationCheckpointKind.Landing, i, Array.AsReadOnly(current.ToArray())));
            }
            var unitsAfter = current.AsReadOnly();
            Vector2 terminal = contactCount == 0 ? source.Anchor : current[contactCount].Anchor;
            var stop = cancelled ? BattleSequentialLanceStop.Interrupted
                : blocked ? BattleSequentialLanceStop.Obstruction
                : settings.Result == BattleAnimationPreviewResult.Miss ? BattleSequentialLanceStop.Miss
                : BattleSequentialLanceStop.TargetLimit;
            if (blocked) terminal += (Vector2)direction * .5f;
            int terminalHeight = cells[contactCount == 0 ? source.Anchor : current[contactCount].Anchor].Height;
            checkpoints.Add(new(BattlePresentationCheckpointKind.Terminal, 0, unitsAfter));
            action = new BattleSequentialLancePresentation(source, contacts.AsReadOnly(), terminal, terminalHeight, stop,
                unitsAfter, string.IsNullOrEmpty(settings.ProfileId) ? "force_lance" : settings.ProfileId)
                { Participants = new(before.AsReadOnly(), checkpoints.AsReadOnly()) };
            after = current.ToList();
        }
        else if (orbit)
        {
            string profile = string.IsNullOrEmpty(settings.ProfileId) ? "arcane_orbit" : settings.ProfileId;
            bool formation = settings.Kind == BattleAnimationPreviewKind.ArcaneOrbit;
            source = source with { StatusVisuals = formation ? null : OrbitStatuses(settings.Count) };
            before[0] = source;
            after[0] = source with { StatusVisuals = OrbitStatuses(formation ? settings.Count : settings.Count - 1) };
            if (formation)
            {
                after[1] = before[1];
                action = new BattleOrbitFormationPresentation(source, after[0], profile);
            }
            else action = new BattleOrbitReactionPresentation(source, before[1], after[0], after[1],
                settings.Result != BattleAnimationPreviewResult.Miss, before[1].Hp - after[1].Hp,
                before[1].Shield - after[1].Shield, false, profile)
                { DamagePresentation = SampleDamage(before[1].Hp - after[1].Hp, before[1].Shield - after[1].Shield) };
        }
        else if (settings.Kind == BattleAnimationPreviewKind.EnergySlash)
            action = new BattleEnergySlashPresentation(source, before[1], source, after[1], after[1], settings.Facing,
                settings.Result != BattleAnimationPreviewResult.Miss && !blocked,
                settings.Result == BattleAnimationPreviewResult.Critical, before[1].Hp - after[1].Hp,
                before[1].Shield - after[1].Shield, blocked,
                blocked ? ((Vector2)source.Anchor).Lerp(center, 0.8f) : null, settings.Height,
                string.IsNullOrEmpty(settings.ProfileId) ? "aura_slash" : settings.ProfileId)
                { DamagePresentation = SampleDamage(before[1].Hp - after[1].Hp, before[1].Shield - after[1].Shield) };
        else if (settings.Kind == BattleAnimationPreviewKind.ArcaneMissile)
        {
            var slots = new List<BattleOrderedProjectileSlot>();
            var checkpoints = new List<BattlePresentationParticipantCheckpoint>();
            after = new(before);
            checkpoints.Add(new(BattlePresentationCheckpointKind.Prelude, 0, Array.AsReadOnly(after.ToArray())));
            for (int i = 0; i < (cancelled ? 0 : settings.Count); i++)
            {
                int targetIndex = 1 + i / 2 % 2;
                var target = after[targetIndex];
                checkpoints.Add(new(BattlePresentationCheckpointKind.BeforeContact, i, Array.AsReadOnly(after.ToArray())));
                var outcome = !target.IsAlive ? BattleOrderedProjectileOutcome.Fizzle : blocked
                    ? BattleOrderedProjectileOutcome.Blocked : BattleOrderedProjectileOutcome.Hit;
                int absorbed = outcome == BattleOrderedProjectileOutcome.Hit ? Math.Min(8, target.Shield) : 0;
                int damage = outcome == BattleOrderedProjectileOutcome.Hit ? Math.Min(target.Hp, 8 - absorbed) : 0;
                var impact = target with { Hp = target.Hp - damage, Shield = target.Shield - absorbed,
                    IsAlive = target.Hp > damage };
                slots.Add(new(source, target, impact, outcome, damage, absorbed, false,
                    blocked ? ((Vector2)source.Anchor).Lerp(target.Anchor, 0.75f) : null, settings.Height)
                    { DamagePresentation = SampleDamage(damage, absorbed) });
                after[targetIndex] = impact;
                checkpoints.Add(new(BattlePresentationCheckpointKind.Contact, i, Array.AsReadOnly(after.ToArray())));
                checkpoints.Add(new(BattlePresentationCheckpointKind.Landing, i, Array.AsReadOnly(after.ToArray())));
            }
            checkpoints.Add(new(BattlePresentationCheckpointKind.Terminal, 0, Array.AsReadOnly(after.ToArray())));
            action = new BattleOrderedProjectilePresentation(source, slots.AsReadOnly(), after.AsReadOnly(),
                string.IsNullOrEmpty(settings.ProfileId) ? "arcane_missile" : settings.ProfileId)
                { Participants = new(before.AsReadOnly(), checkpoints.AsReadOnly()) };
        }
        else if (settings.Kind is BattleAnimationPreviewKind.AimedShot or BattleAnimationPreviewKind.PinningShot or BattleAnimationPreviewKind.ArmorPiercer or BattleAnimationPreviewKind.FarHorizon)
        {
            bool pinning = settings.Kind == BattleAnimationPreviewKind.PinningShot;
            bool armorPiercer = settings.Kind == BattleAnimationPreviewKind.ArmorPiercer;
            bool deepArmorBreak = settings.Result == BattleAnimationPreviewResult.DeepArmorBreak;
            var control = !pinning ? BattleRangedShotControl.None : settings.Result == BattleAnimationPreviewResult.Stagger
                ? BattleRangedShotControl.Stagger : BattleRangedShotControl.Pin;
            bool applied = !blocked && !cancelled && after[1].IsAlive && settings.Result != BattleAnimationPreviewResult.Miss;
            string defaultProfile = settings.Kind == BattleAnimationPreviewKind.FarHorizon ? "far_horizon" : armorPiercer ? "armor_piercer" : pinning ? "pinning_shot" : "aimed_shot";
            action = new BattleRangedShotPresentation(source, before[1], source, after[1], after[1], settings.Facing,
                settings.Result != BattleAnimationPreviewResult.Miss && !blocked,
                settings.Result == BattleAnimationPreviewResult.Critical, before[1].Hp - after[1].Hp,
                before[1].Shield - after[1].Shield, blocked,
                blocked ? ((Vector2)source.Anchor).Lerp(center, 0.8f) : null,
                string.IsNullOrEmpty(settings.ProfileId) ? defaultProfile : settings.ProfileId)
                { DamagePresentation = SampleDamage(before[1].Hp - after[1].Hp, before[1].Shield - after[1].Shield),
                    BlockedHeight = settings.Height, ControlAttempt = control,
                    ControlApplied = pinning && applied ? control : BattleRangedShotControl.None,
                    ControlDurationTu = pinning && applied ? 40 : 0,
                    ArmorBreakAttempt = armorPiercer, ArmorBreakAtImpact = armorPiercer && applied
                        ? new(deepArmorBreak ? 4 : 2, deepArmorBreak ? 100 : 40) : null };
        }
        else if (settings.Kind == BattleAnimationPreviewKind.ChainLightning)
            action = new BattleChainPresentation(BattleChainPresentationStyle.Lightning, source, source,
                hops.AsReadOnly(), after.AsReadOnly(), cancelled, false) { AnimationProfileId = settings.ProfileId };
        else
        {
            var area = new List<BattleGroundImpactCell>();
            foreach (Vector2I offset in new[] { Vector2I.Zero, Vector2I.Right, Vector2I.Down, Vector2I.Left, Vector2I.Up })
                area.Add(new(center + offset, cells[center + offset].Height));
            if (frost || radial || meteor || hail || groundArea)
            {
                area.Clear();
                int radius = organic ? settings.Kind is BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StormNexus or BattleAnimationPreviewKind.WitherField ? 3 : 2 : sandstorm || arcane || tempest || sunflare || terra || whiteout ? 3 : obsidian || rime ? 1 : 2;
                for (int y = -radius; y <= radius; y++) for (int x = -radius; x <= radius; x++)
                { var coord = center + new Vector2I(x, y); area.Add(new(coord, cells[coord].Height)); }
            }
            var contacts = blocked ? new[] { new BattleGroundBarrierContact("preview_barrier", "layer", center,
                ((Vector2)source.Anchor).Lerp(center, 0.8f), settings.Height) } : Array.Empty<BattleGroundBarrierContact>();
            if (cone)
            {
                area.Clear();
                // Authored level-seven display fixture; runtime owns actual area selection.
                for (int step = 0; step <= 6; step++)
                {
                    int halfWidth = step <= 1 ? 1 : 0;
                    for (int side = -halfWidth; side <= halfWidth; side++)
                    {
                        Vector2I coord = center + direction * step + across * side;
                        area.Add(new(coord, cells[coord].Height));
                    }
                }
            }
            if (flame)
            {
                area.Clear();
                // Level-five-plus wide cone fixture. Formal commands own actual coverage.
                for (int step = 0; step <= 2; step++)
                    for (int side = -step; side <= step; side++)
                    {
                        Vector2I coord = center + direction * step + across * side;
                        area.Add(new(coord, cells[coord].Height));
                    }
            }
            if (arrowRain)
            {
                area.Clear();
                // The level-one fixture uses one authored 2x2 corner; level six uses the complete 3x3 radius.
                foreach (Vector2I offset in arrowRainOffsets) area.Add(new(center + offset, cells[center + offset].Height));
            }
            IReadOnlyList<BattleTerrainFieldVisualSnapshot> terrainFieldsAfter =
                !cancelled && !blocked && (rime || sandstorm)
                    ? Array.AsReadOnly(new[]
                    {
                        new BattleTerrainFieldVisualSnapshot(
                            rime ? "preview_rime_field" : "preview_sandstorm_field",
                            rime ? BattleTerrainFieldVisualKind.Rime : BattleTerrainFieldVisualKind.Sand,
                            source.UnitId,
                            rime ? "mage_rime_burst" : "mage_sandstorm",
                            7,
                            1,
                            rime ? 60 : 80,
                            rime ? 2 : 0,
                            rime ? "霜地" : "沙尘干扰",
                            area.AsReadOnly())
                    })
                    : Array.Empty<BattleTerrainFieldVisualSnapshot>();
            action = new BattleGroundImpactPresentation(organic ? OrganicStyle(settings.Kind) : ball ? BattleGroundPresentationStyle.BallLightning : whiteout ? BattleGroundPresentationStyle.Whiteout : glitter ? BattleGroundPresentationStyle.GlitterDust : sunflare ? BattleGroundPresentationStyle.SunflareBomb : terra ? BattleGroundPresentationStyle.TerraPulse : thunder ? BattleGroundPresentationStyle.Thunderclap : arcane ? BattleGroundPresentationStyle.ArcaneCataclysm : grave ? BattleGroundPresentationStyle.GraveMist : tempest ? BattleGroundPresentationStyle.TempestRing : obsidian ? BattleGroundPresentationStyle.ObsidianShards : rime ? BattleGroundPresentationStyle.RimeBurst : sandstorm ? BattleGroundPresentationStyle.Sandstorm : crystal ? BattleGroundPresentationStyle.CrystalPike : gravity ? BattleGroundPresentationStyle.GravitySink : storm ? BattleGroundPresentationStyle.StormCall : meteor ? BattleGroundPresentationStyle.MeteorFall : hail ? BattleGroundPresentationStyle.HailStorm : arrowRain ? BattleGroundPresentationStyle.ArrowRain : flame ? BattleGroundPresentationStyle.FlameCone : cone ? BattleGroundPresentationStyle.FrostCone : radial ? BattleGroundPresentationStyle.RadialWave : frost ? BattleGroundPresentationStyle.FrostCollapse : BattleGroundPresentationStyle.Fireball, source, source,
                center, center, settings.Height,
                cancelled ? flame ? BattleGroundImpactOutcome.Interrupted : BattleGroundImpactOutcome.ProtectedFumble : BattleGroundImpactOutcome.Released,
                area.AsReadOnly(), blocked ? Array.Empty<BattleGroundImpactCell>() : area.AsReadOnly(),
                blocked ? area.AsReadOnly() : Array.Empty<BattleGroundImpactCell>(), contacts,
                before.AsReadOnly(), after.AsReadOnly(), targets.AsReadOnly(), 0, 0, false, after.AsReadOnly())
                { AnimationProfileId = organic && string.IsNullOrEmpty(settings.ProfileId) ? OrganicProfile(settings.Kind) : ball && string.IsNullOrEmpty(settings.ProfileId) ? "ball_lightning" : whiteout && string.IsNullOrEmpty(settings.ProfileId) ? "whiteout" : glitter && string.IsNullOrEmpty(settings.ProfileId) ? "glitter_dust" : sunflare && string.IsNullOrEmpty(settings.ProfileId) ? "sunflare_bomb" : terra && string.IsNullOrEmpty(settings.ProfileId) ? "terra_pulse" : thunder && string.IsNullOrEmpty(settings.ProfileId) ? "thunderclap" : arcane && string.IsNullOrEmpty(settings.ProfileId) ? "arcane_cataclysm" : grave && string.IsNullOrEmpty(settings.ProfileId) ? "grave_mist" : tempest && string.IsNullOrEmpty(settings.ProfileId) ? "tempest_ring" : obsidian && string.IsNullOrEmpty(settings.ProfileId) ? "obsidian_shards" : rime && string.IsNullOrEmpty(settings.ProfileId) ? "rime_burst" : sandstorm && string.IsNullOrEmpty(settings.ProfileId) ? "sandstorm" : crystal && string.IsNullOrEmpty(settings.ProfileId) ? "crystal_pike" : gravity && string.IsNullOrEmpty(settings.ProfileId) ? "gravity_sink" : storm && string.IsNullOrEmpty(settings.ProfileId) ? "storm_call" : meteor && string.IsNullOrEmpty(settings.ProfileId) ? "comet_drop" : hail && string.IsNullOrEmpty(settings.ProfileId) ? "hail_storm" : arrowRain && string.IsNullOrEmpty(settings.ProfileId) ? "arrow_rain" : flame && string.IsNullOrEmpty(settings.ProfileId) ? "burning_hands" : cone && string.IsNullOrEmpty(settings.ProfileId) ? "frost_cone" : radial && string.IsNullOrEmpty(settings.ProfileId) ? "banshee_wail" : frost && string.IsNullOrEmpty(settings.ProfileId) ? "absolute_zero" : settings.ProfileId,
                    SkillLevel = arrowRain ? settings.FullCoverage ? 6 : 1 : groundArea ? 7 : meteor || hail ? 5 : frost || radial || cone || flame ? 7 : 0,
                    TerrainFieldsAfter = terrainFieldsAfter };
        }

        var units = before.ToDictionary(unit => unit.UnitId, unit => new BattleBoardUnitSnapshot(
            unit.UnitId, unit.DisplayName, unit.FactionId, unit.IsAlive, unit.Anchor, new[] { unit.Anchor },
            unit.SpriteAssetId, unit.Hp, unit.MaxHp, unit.Facing, statusVisuals: unit.StatusVisuals));
        var edges = new List<BattleBoardEdgeSnapshot>();
        foreach (var cell in cells.Values)
            foreach (Vector2I side in new[] { Vector2I.Right, Vector2I.Down })
            {
                Vector2I neighbor = cell.Coord + side;
                int low = cells.TryGetValue(neighbor, out var next) ? next.Height : -1;
                if (cell.Height <= low) continue;
                edges.Add(new(cell.Coord, neighbor, side, Enumerable.Range(low + 1, cell.Height - low),
                    BattleEdgeRenderKind.None, 0, cell.Height, false));
            }
        var board = new BattleBoardRenderSnapshot("animation_preview", new(15, 15), "canyon", source.UnitId,
            cells, units, edges, Array.Empty<Vector2I>(), new[] { source.UnitId });
        return new(board, action, beam || arrowRain ? center : center - direction * (settings.Distance / 2), before.AsReadOnly(), after.AsReadOnly());
    }

    private static IReadOnlyList<BattleStatusVisualSnapshot> OrbitStatuses(int count) => count > 0
        ? Array.AsReadOnly(new[] { new BattleStatusVisualSnapshot("arcane_orbit_ready", count) }) : Array.Empty<BattleStatusVisualSnapshot>();

    private static BattleActionUnitSnapshot Unit(string id, string name, string faction, StringName appearance,
        Vector2I coord, BattleFacing facing, int height, int hp, int shield) =>
        new(id, name, faction, appearance, coord, Vector2I.One, facing, height, hp, 100, shield, shield, true);
}
