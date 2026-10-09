using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Godot;

internal enum BattleAnimationTemplateKind { ProjectileBurst, Chain, RangedShot, OrderedProjectiles, Orbit, EnergySlash, DirectionalBeam, FrostCollapse, RadialWave, FrostCone, FlameCone, SequentialLance, AuraRepeatAttack, ArrowRain, MeteorFall, HailStorm, CrystalPike, GravitySink, StormCall, ObsidianShards, RimeBurst, Sandstorm, ArcaneCataclysm, GraveMist, TempestRing, SunflareBomb, TerraPulse, Thunderclap, BallLightning, Whiteout, GlitterDust, ApocalypseWord, HallucinatoryField, LivingMeteor, Quicksand, SilenceOrb, Skybreaker, StarfallGate, StaticField, StormNexus, WitherField, ColdSnap, DispelWave, PermafrostField, ArcaneAegis, ManaFont, MassHypnosis, NullZone, SleepDust, SpellTotem, Spellward, ArcNet, FaultLine, FlameSpear, GlacierEdge, PhaseBeam, SoulChain, ConfusionWave, PrismSpray, ScorchWave, Snowblind, InfernoPillar, MudWave, PhoenixArc, PlasmaBeam, StoneSpike, ThunderLance, VoidSpike, EmberMine, RunicTrap, ManaLeech, AshenMark, BlackFlame, BoulderThrow, CinderBolt, ConductiveMark, CryoLock, EarthenGrasp, EtherPull, FearWhisper, GlacialPrison, HexOfFrailty, IceLance, ManaBurst, MemorySpike, MirrorShard, PhantasmalBlade, ShadowBolt, ShatterLance, SparkJavelin, Spellbreaker, BoneChill, LifeDrain, PhantomCage, SealOfBinding, SoulCage, TimeDilate, ArcaneTurret, CrystalSentinel, EmberWisp, FrostSprite }
internal enum BattleAnimationSound { Charge, Flight, Burst, Arc, Impact, Blocked, Tail, Fizzle }

// Where the visible material comes from before the single committed contact.
internal enum BattleOrganicOrigin { Hand, Sky, Ground, InPlace }
// How the already-committed contact is staggered across allowed cells; never a second settlement.
internal enum BattleOrganicSpread { Simultaneous, CenterOut, EdgeIn, Sweep, Scatter }
internal enum BattleOrganicCasterPose { Swing, Raise, Slam, Channel }
// Body feedback for units whose committed result is visible at contact.
internal enum BattleOrganicTargetReaction { Recoil, Lift, Sink, Sway }

// Motion grammar for the shared organic ground player. Shaders own material; this owns staging.
internal sealed record BattleOrganicMotion
{
    internal const double MaxSpreadSeconds = 0.26;

    public required BattleOrganicOrigin Origin { get; init; }
    public required BattleOrganicSpread Spread { get; init; }
    public required double SpreadSeconds { get; init; }
    public required BattleOrganicCasterPose CasterPose { get; init; }
    public required BattleOrganicTargetReaction TargetReaction { get; init; }
    public required float SoundPitch { get; init; }

    internal static bool AppliesTo(BattleAnimationTemplateKind template) => (template == BattleAnimationTemplateKind.ApocalypseWord
                || template == BattleAnimationTemplateKind.HallucinatoryField
                || template == BattleAnimationTemplateKind.LivingMeteor
                || template == BattleAnimationTemplateKind.Quicksand
                || template == BattleAnimationTemplateKind.SilenceOrb
                || template == BattleAnimationTemplateKind.Skybreaker
                || template == BattleAnimationTemplateKind.StarfallGate
                || template == BattleAnimationTemplateKind.StaticField
                || template == BattleAnimationTemplateKind.StormNexus
                || template == BattleAnimationTemplateKind.WitherField
                || template == BattleAnimationTemplateKind.ColdSnap
                || template == BattleAnimationTemplateKind.DispelWave
                || template == BattleAnimationTemplateKind.PermafrostField
                || template == BattleAnimationTemplateKind.ArcaneAegis
                || template == BattleAnimationTemplateKind.ManaFont
                || template == BattleAnimationTemplateKind.MassHypnosis
                || template == BattleAnimationTemplateKind.NullZone
                || template == BattleAnimationTemplateKind.SleepDust
                || template == BattleAnimationTemplateKind.SpellTotem
                || template == BattleAnimationTemplateKind.Spellward);

    internal void Validate()
    {
        if (!Enum.IsDefined(Origin) || !Enum.IsDefined(Spread) || !Enum.IsDefined(CasterPose)
            || !Enum.IsDefined(TargetReaction))
            throw new InvalidDataException("motion 含未登记的取值。");
        if (!double.IsFinite(SpreadSeconds) || SpreadSeconds < 0 || SpreadSeconds > MaxSpreadSeconds)
            throw new InvalidDataException($"motion.spread_seconds 必须在 0–{MaxSpreadSeconds} 之间。");
        if ((Spread == BattleOrganicSpread.Simultaneous) != (SpreadSeconds == 0))
            throw new InvalidDataException("只有 simultaneous 展开使用 0 秒错峰。");
        if (!float.IsFinite(SoundPitch) || SoundPitch < 0.5f || SoundPitch > 1.6f)
            throw new InvalidDataException("motion.sound_pitch 必须在 0.5–1.6 之间。");
    }
}

internal sealed record BattleAnimationAssets
{
    public required string Atlas { get; init; }
    public required IReadOnlyDictionary<BattleAnimationSound, string> Sounds { get; init; }
}

// Presentation-only authoring data. Each player keeps one immutable profile for its lifetime.
internal sealed record BattleSpellVisualProfile
{
    public required BattleAnimationTemplateKind Template { get; init; }
    public required BattleAnimationAssets Assets { get; init; }
    public required double ChargeSeconds { get; init; }
    public required double FlightTimeScale { get; init; }
    public required double RecoverySeconds { get; init; }
    public required double ImpactHoldSeconds { get; init; }
    public required float EffectScale { get; init; }
    public required float ShakeScale { get; init; }
    public required float VolumeDb { get; init; }
    public required string Tint { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BattleOrganicMotion Motion { get; init; }

    internal Color EffectTint => Color.FromHtml(Tint);

    internal void Validate()
    {
        if (!Enum.IsDefined(Template)) throw new InvalidDataException("未登记的动画模板。");
        if (Assets?.Atlas == null || Assets.Sounds == null) throw new InvalidDataException("缺少动画素材配置。");
        bool textured = Template is BattleAnimationTemplateKind.ProjectileBurst or BattleAnimationTemplateKind.DirectionalBeam
            or BattleAnimationTemplateKind.RadialWave or BattleAnimationTemplateKind.FlameCone;
        if (textured && string.IsNullOrWhiteSpace(Assets.Atlas))
            throw new InvalidDataException("纹理动画模板需要有效的纹理 asset_id。");
        if (!textured && Assets.Atlas != "")
            throw new InvalidDataException("程序绘制模板不接受图集。");
        BattleAnimationSound[] required = Template == BattleAnimationTemplateKind.ProjectileBurst
            ? new[] { BattleAnimationSound.Charge, BattleAnimationSound.Flight, BattleAnimationSound.Burst, BattleAnimationSound.Fizzle }
            : (Template == BattleAnimationTemplateKind.RangedShot
                || Template == BattleAnimationTemplateKind.OrderedProjectiles
                || Template == BattleAnimationTemplateKind.Orbit
                || Template == BattleAnimationTemplateKind.EnergySlash
                || Template == BattleAnimationTemplateKind.DirectionalBeam
                || Template == BattleAnimationTemplateKind.FrostCollapse
                || Template == BattleAnimationTemplateKind.RadialWave
                || Template == BattleAnimationTemplateKind.FrostCone
                || Template == BattleAnimationTemplateKind.FlameCone
                || Template == BattleAnimationTemplateKind.SequentialLance
                || Template == BattleAnimationTemplateKind.AuraRepeatAttack
                || Template == BattleAnimationTemplateKind.ArrowRain
                || Template == BattleAnimationTemplateKind.MeteorFall
                || Template == BattleAnimationTemplateKind.HailStorm
                || Template == BattleAnimationTemplateKind.CrystalPike
                || Template == BattleAnimationTemplateKind.GravitySink
                || Template == BattleAnimationTemplateKind.StormCall
                || Template == BattleAnimationTemplateKind.ObsidianShards
                || Template == BattleAnimationTemplateKind.RimeBurst
                || Template == BattleAnimationTemplateKind.Sandstorm
                || Template == BattleAnimationTemplateKind.ArcaneCataclysm
                || Template == BattleAnimationTemplateKind.GraveMist
                || Template == BattleAnimationTemplateKind.TempestRing
                || Template == BattleAnimationTemplateKind.SunflareBomb
                || Template == BattleAnimationTemplateKind.TerraPulse
                || Template == BattleAnimationTemplateKind.Thunderclap
                || Template == BattleAnimationTemplateKind.BallLightning
                || Template == BattleAnimationTemplateKind.Whiteout
                || Template == BattleAnimationTemplateKind.GlitterDust
                || Template == BattleAnimationTemplateKind.ApocalypseWord
                || Template == BattleAnimationTemplateKind.HallucinatoryField
                || Template == BattleAnimationTemplateKind.LivingMeteor
                || Template == BattleAnimationTemplateKind.Quicksand
                || Template == BattleAnimationTemplateKind.SilenceOrb
                || Template == BattleAnimationTemplateKind.Skybreaker
                || Template == BattleAnimationTemplateKind.StarfallGate
                || Template == BattleAnimationTemplateKind.StaticField
                || Template == BattleAnimationTemplateKind.StormNexus
                || Template == BattleAnimationTemplateKind.WitherField
                || Template == BattleAnimationTemplateKind.ColdSnap
                || Template == BattleAnimationTemplateKind.DispelWave
                || Template == BattleAnimationTemplateKind.PermafrostField
                || Template == BattleAnimationTemplateKind.ArcaneAegis
                || Template == BattleAnimationTemplateKind.ManaFont
                || Template == BattleAnimationTemplateKind.MassHypnosis
                || Template == BattleAnimationTemplateKind.NullZone
                || Template == BattleAnimationTemplateKind.SleepDust
                || Template == BattleAnimationTemplateKind.SpellTotem
                || Template == BattleAnimationTemplateKind.Spellward
                || Template == BattleAnimationTemplateKind.ArcNet
                || Template == BattleAnimationTemplateKind.FaultLine
                || Template == BattleAnimationTemplateKind.FlameSpear
                || Template == BattleAnimationTemplateKind.GlacierEdge
                || Template == BattleAnimationTemplateKind.PhaseBeam
                || Template == BattleAnimationTemplateKind.SoulChain
                || Template == BattleAnimationTemplateKind.ConfusionWave
                || Template == BattleAnimationTemplateKind.PrismSpray
                || Template == BattleAnimationTemplateKind.ScorchWave
                || Template == BattleAnimationTemplateKind.Snowblind
                || Template == BattleAnimationTemplateKind.InfernoPillar
                || Template == BattleAnimationTemplateKind.MudWave
                || Template == BattleAnimationTemplateKind.PhoenixArc
                || Template == BattleAnimationTemplateKind.PlasmaBeam
                || Template == BattleAnimationTemplateKind.StoneSpike
                || Template == BattleAnimationTemplateKind.ThunderLance
                || Template == BattleAnimationTemplateKind.VoidSpike
                || Template == BattleAnimationTemplateKind.EmberMine
                || Template == BattleAnimationTemplateKind.RunicTrap
                || Template == BattleAnimationTemplateKind.ManaLeech
                || Template == BattleAnimationTemplateKind.ArcaneTurret
                || Template == BattleAnimationTemplateKind.CrystalSentinel
                || Template == BattleAnimationTemplateKind.EmberWisp
                || Template == BattleAnimationTemplateKind.FrostSprite
                || BattleUnitSpellTemplateRules.Contains(Template))
            ? new[] { BattleAnimationSound.Charge, BattleAnimationSound.Flight, BattleAnimationSound.Impact,
                BattleAnimationSound.Blocked, BattleAnimationSound.Fizzle }
            : new[] { BattleAnimationSound.Charge, BattleAnimationSound.Arc, BattleAnimationSound.Impact,
                BattleAnimationSound.Blocked, BattleAnimationSound.Tail, BattleAnimationSound.Fizzle };
        if (Assets.Sounds.Count != required.Length || required.Any(cue =>
            !Assets.Sounds.TryGetValue(cue, out string id) || string.IsNullOrWhiteSpace(id)))
            throw new InvalidDataException("音效槽必须完整匹配所选模板。");
        Range(ChargeSeconds, 0.08, 2, nameof(ChargeSeconds));
        Range(FlightTimeScale, 0.5, 3, nameof(FlightTimeScale));
        Range(RecoverySeconds, 0.2, 3, nameof(RecoverySeconds));
        Range(ImpactHoldSeconds, 0, 0.3, nameof(ImpactHoldSeconds));
        Range(EffectScale, 0.25, 2, nameof(EffectScale));
        Range(ShakeScale, 0, 3, nameof(ShakeScale));
        Range(VolumeDb, -40, 6, nameof(VolumeDb));
        if (Tint == null || !Regex.IsMatch(Tint, "^#[0-9a-fA-F]{6}$"))
            throw new InvalidDataException("tint 必须为 #RRGGBB 颜色。");
        if (BattleOrganicMotion.AppliesTo(Template) != (Motion != null))
            throw new InvalidDataException("motion 只用于有机材质模板，且这些模板必须声明。");
        Motion?.Validate();
    }

    private static void Range(double value, double min, double max, string name)
    {
        if (!double.IsFinite(value) || value < min || value > max)
            throw new InvalidDataException($"{name} 必须在 {min}–{max} 之间。");
    }
}

internal sealed record BattleAnimationProfiles
{
    internal const string DefaultPath = "res://data/configs/json/presentation/battle_animations.json";
    private static readonly Lazy<BattleAnimationProfiles> Defaults = new(() => Load(DefaultPath));
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    public required BattleSpellVisualProfile Fireball { get; init; }
    public required BattleSpellVisualProfile ChainLightning { get; init; }
    public required IReadOnlyDictionary<string, BattleSpellVisualProfile> Variants { get; init; }
    public required IReadOnlyDictionary<string, string> OrbitStatusProfiles { get; init; }
    internal static BattleAnimationProfiles Production => Defaults.Value;

    internal IEnumerable<KeyValuePair<string, BattleSpellVisualProfile>> All =>
        new[] { new KeyValuePair<string, BattleSpellVisualProfile>("fireball", Fireball),
            new KeyValuePair<string, BattleSpellVisualProfile>("chain_lightning", ChainLightning) }.Concat(Variants);

    internal BattleSpellVisualProfile Resolve(string id, BattleAnimationTemplateKind template)
    {
        if (string.IsNullOrEmpty(id)) id = template switch
        {
            BattleAnimationTemplateKind.ProjectileBurst => "fireball",
            BattleAnimationTemplateKind.Chain => "chain_lightning",
            _ => throw new InvalidDataException("远程射击动作需要显式动画预设。"),
        };
        BattleSpellVisualProfile profile = id switch
        {
            "fireball" => Fireball, "chain_lightning" => ChainLightning,
            _ => Variants.TryGetValue(id, out var variant) ? variant : throw new InvalidDataException($"未知动画预设：{id}"),
        };
        if (profile.Template != template) throw new InvalidDataException($"动画预设 {id} 与动作模板不匹配。");
        return profile;
    }

    internal BattleAnimationProfiles WithProfile(string id, BattleSpellVisualProfile profile)
    {
        if (id == "fireball") return this with { Fireball = profile };
        if (id == "chain_lightning") return this with { ChainLightning = profile };
        var variants = new Dictionary<string, BattleSpellVisualProfile>(Variants, StringComparer.Ordinal) { [id] = profile };
        var result = this with { Variants = new ReadOnlyDictionary<string, BattleSpellVisualProfile>(variants) };
        result.Validate();
        return result;
    }

    internal static BattleAnimationProfiles Load(string path)
    {
        if (!Godot.FileAccess.FileExists(path)) throw new FileNotFoundException($"找不到表现参数：{path}");
        return Parse(Godot.FileAccess.GetFileAsString(path));
    }

    internal static BattleAnimationProfiles Parse(string text)
    {
        using JsonDocument document = JsonDocument.Parse(text);
        RejectDuplicates(document.RootElement);
        if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in document.RootElement.EnumerateObject())
                if (property.Name is "fireball" or "chain_lightning") ValidateWireProfile(property.Value);
                else if (property.Name == "variants" && property.Value.ValueKind == JsonValueKind.Object)
                    foreach (var variant in property.Value.EnumerateObject()) ValidateWireProfile(variant.Value);
        }
        var profiles = JsonSerializer.Deserialize<BattleAnimationProfiles>(text, Json)
            ?? throw new InvalidDataException("表现参数不能为空。");
        profiles.Validate();
        static BattleSpellVisualProfile Freeze(BattleSpellVisualProfile profile) => profile with
        {
            Assets = profile.Assets with { Sounds = new ReadOnlyDictionary<BattleAnimationSound, string>(
                new Dictionary<BattleAnimationSound, string>(profile.Assets.Sounds)) },
        };
        return profiles with
        {
            Fireball = Freeze(profiles.Fireball), ChainLightning = Freeze(profiles.ChainLightning),
            Variants = new ReadOnlyDictionary<string, BattleSpellVisualProfile>(profiles.Variants
                .ToDictionary(pair => pair.Key, pair => Freeze(pair.Value), StringComparer.Ordinal)),
            OrbitStatusProfiles = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(profiles.OrbitStatusProfiles)),
        };
    }

    internal void Validate()
    {
        if (Fireball == null || ChainLightning == null || Variants == null || OrbitStatusProfiles == null)
            throw new InvalidDataException("缺少动画预设。");
        if (Fireball.Template != BattleAnimationTemplateKind.ProjectileBurst || ChainLightning.Template != BattleAnimationTemplateKind.Chain)
            throw new InvalidDataException("默认预设的模板不匹配。");
        Fireball.Validate();
        ChainLightning.Validate();
        foreach (var (id, profile) in Variants)
        {
            if (!Regex.IsMatch(id, "^[a-z][a-z0-9_]*$") || id is "fireball" or "chain_lightning" || profile == null)
                throw new InvalidDataException($"无效或保留的动画预设名称：{id}");
            profile.Validate();
        }
        foreach (var (status, profile) in OrbitStatusProfiles)
        {
            if (string.IsNullOrWhiteSpace(status) || string.IsNullOrWhiteSpace(profile))
                throw new InvalidDataException("环绕状态必须指定状态与预设。");
            _ = Resolve(profile, BattleAnimationTemplateKind.Orbit);
        }
    }

    internal void ValidateReferences(IReadOnlyDictionary<StringName, SkillDefinition> skills, EngineAssetResolver assets)
    {
        ValidateAssets(assets);
        ValidateSkillReferences(skills);
    }

    internal void ValidateAssets(EngineAssetResolver assets = null)
    {
        Validate();
        foreach (var (id, profile) in All)
        {
            if (profile.Template is BattleAnimationTemplateKind.ProjectileBurst or BattleAnimationTemplateKind.DirectionalBeam
                or BattleAnimationTemplateKind.RadialWave or BattleAnimationTemplateKind.FlameCone)
            {
                var atlas = assets != null ? assets.ResolveContentAssetBorrowed<Texture2D>(profile.Assets.Atlas)
                    : EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(profile.Assets.Atlas);
                if (profile.Template is BattleAnimationTemplateKind.ProjectileBurst or BattleAnimationTemplateKind.FlameCone
                    && (atlas.GetWidth() % 4 != 0 || atlas.GetHeight() % 5 != 0))
                    throw new InvalidDataException($"动画预设 {id} 需要 4 列 5 行图集。");
                if (profile.Template == BattleAnimationTemplateKind.DirectionalBeam && atlas.GetWidth() <= atlas.GetHeight())
                    throw new InvalidDataException($"动画预设 {id} 需要朝右的横向贯穿纹理。");
            }
            foreach (string sound in profile.Assets.Sounds.Values)
                _ = assets != null ? assets.ResolveContentAssetBorrowed<AudioStream>(sound)
                    : EngineAssetAccess.ResolveContentAssetBorrowed<AudioStream>(sound);
        }
    }

    internal void ValidateSkillReferences(IReadOnlyDictionary<StringName, SkillDefinition> skills)
    {
        foreach (var (id, skill) in skills)
        {
            var combat = skill.CombatProfile;
            if (combat == null || string.IsNullOrEmpty(combat.AnimationProfileId.ToString())) continue;
            BattleAnimationTemplateKind kind;
            if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Fireball)
                kind = BattleAnimationTemplateKind.ProjectileBurst;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ArcNet)
                kind = BattleAnimationTemplateKind.ArcNet;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.FaultLine)
                kind = BattleAnimationTemplateKind.FaultLine;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.FlameSpear)
                kind = BattleAnimationTemplateKind.FlameSpear;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.GlacierEdge)
                kind = BattleAnimationTemplateKind.GlacierEdge;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.PhaseBeam)
                kind = BattleAnimationTemplateKind.PhaseBeam;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.SoulChain)
                kind = BattleAnimationTemplateKind.SoulChain;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ConfusionWave)
                kind = BattleAnimationTemplateKind.ConfusionWave;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.PrismSpray)
                kind = BattleAnimationTemplateKind.PrismSpray;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ScorchWave)
                kind = BattleAnimationTemplateKind.ScorchWave;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.InfernoPillar)
                kind = BattleAnimationTemplateKind.InfernoPillar;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.MudWave)
                kind = BattleAnimationTemplateKind.MudWave;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.PhoenixArc)
                kind = BattleAnimationTemplateKind.PhoenixArc;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.PlasmaBeam)
                kind = BattleAnimationTemplateKind.PlasmaBeam;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.StoneSpike)
                kind = BattleAnimationTemplateKind.StoneSpike;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ThunderLance)
                kind = BattleAnimationTemplateKind.ThunderLance;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.VoidSpike)
                kind = BattleAnimationTemplateKind.VoidSpike;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ArcaneTurret)
                kind = BattleAnimationTemplateKind.ArcaneTurret;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.CrystalSentinel)
                kind = BattleAnimationTemplateKind.CrystalSentinel;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.EmberWisp)
                kind = BattleAnimationTemplateKind.EmberWisp;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.FrostSprite)
                kind = BattleAnimationTemplateKind.FrostSprite;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.EmberMine)
                kind = BattleAnimationTemplateKind.EmberMine;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.RunicTrap)
                kind = BattleAnimationTemplateKind.RunicTrap;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ManaLeech)
                kind = BattleAnimationTemplateKind.ManaLeech;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Snowblind)
                kind = BattleAnimationTemplateKind.Snowblind;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.RadialWave)
                kind = BattleAnimationTemplateKind.RadialWave;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.FrostCollapse)
                kind = BattleAnimationTemplateKind.FrostCollapse;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.FrostCone)
                kind = BattleAnimationTemplateKind.FrostCone;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.FlameCone)
                kind = BattleAnimationTemplateKind.FlameCone;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ArrowRain)
                kind = BattleAnimationTemplateKind.ArrowRain;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.MeteorFall)
                kind = BattleAnimationTemplateKind.MeteorFall;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.HailStorm)
                kind = BattleAnimationTemplateKind.HailStorm;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.CrystalPike)
                kind = BattleAnimationTemplateKind.CrystalPike;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.GravitySink)
                kind = BattleAnimationTemplateKind.GravitySink;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ObsidianShards)
                kind = BattleAnimationTemplateKind.ObsidianShards;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.RimeBurst)
                kind = BattleAnimationTemplateKind.RimeBurst;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Sandstorm)
                kind = BattleAnimationTemplateKind.Sandstorm;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ArcaneCataclysm)
                kind = BattleAnimationTemplateKind.ArcaneCataclysm;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.GraveMist)
                kind = BattleAnimationTemplateKind.GraveMist;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.TempestRing)
                kind = BattleAnimationTemplateKind.TempestRing;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.SunflareBomb)
                kind = BattleAnimationTemplateKind.SunflareBomb;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.TerraPulse)
                kind = BattleAnimationTemplateKind.TerraPulse;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Thunderclap)
                kind = BattleAnimationTemplateKind.Thunderclap;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.BallLightning)
                kind = BattleAnimationTemplateKind.BallLightning;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Whiteout)
                kind = BattleAnimationTemplateKind.Whiteout;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.GlitterDust)
                kind = BattleAnimationTemplateKind.GlitterDust;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ApocalypseWord)
                kind = BattleAnimationTemplateKind.ApocalypseWord;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.HallucinatoryField)
                kind = BattleAnimationTemplateKind.HallucinatoryField;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.LivingMeteor)
                kind = BattleAnimationTemplateKind.LivingMeteor;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Quicksand)
                kind = BattleAnimationTemplateKind.Quicksand;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.SilenceOrb)
                kind = BattleAnimationTemplateKind.SilenceOrb;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Skybreaker)
                kind = BattleAnimationTemplateKind.Skybreaker;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.StarfallGate)
                kind = BattleAnimationTemplateKind.StarfallGate;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.StaticField)
                kind = BattleAnimationTemplateKind.StaticField;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.StormNexus)
                kind = BattleAnimationTemplateKind.StormNexus;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.WitherField)
                kind = BattleAnimationTemplateKind.WitherField;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ColdSnap)
                kind = BattleAnimationTemplateKind.ColdSnap;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.DispelWave)
                kind = BattleAnimationTemplateKind.DispelWave;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.PermafrostField)
                kind = BattleAnimationTemplateKind.PermafrostField;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ArcaneAegis)
                kind = BattleAnimationTemplateKind.ArcaneAegis;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.ManaFont)
                kind = BattleAnimationTemplateKind.ManaFont;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.MassHypnosis)
                kind = BattleAnimationTemplateKind.MassHypnosis;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.NullZone)
                kind = BattleAnimationTemplateKind.NullZone;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.SleepDust)
                kind = BattleAnimationTemplateKind.SleepDust;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.SpellTotem)
                kind = BattleAnimationTemplateKind.SpellTotem;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.Spellward)
                kind = BattleAnimationTemplateKind.Spellward;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.StormCall)
                kind = BattleAnimationTemplateKind.StormCall;
            else if (combat.GroundPresentationStyle == BattleGroundPresentationStyle.DirectionalBeam)
                kind = BattleAnimationTemplateKind.DirectionalBeam;
            else if (combat.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.ChainDamage)
                && combat.EffectDefinitions.Any(effect => effect.EffectKind == BattleEffectKind.Damage && effect.DamageTag == "lightning"))
                kind = BattleAnimationTemplateKind.Chain;
            else if (BattleUnitSpellContentRules.Supports(skill)
                && Variants.TryGetValue(combat.AnimationProfileId, out var unitSpellProfile)
                && BattleUnitSpellTemplateRules.Contains(unitSpellProfile.Template))
                kind = unitSpellProfile.Template;
            else if (BattleRangedShotContentRules.Supports(skill)) kind = BattleAnimationTemplateKind.RangedShot;
            else if (BattleAuraRepeatAttackContentRules.Supports(skill)) kind = BattleAnimationTemplateKind.AuraRepeatAttack;
            else if (BattleEnergySlashContentRules.Supports(skill)) kind = BattleAnimationTemplateKind.EnergySlash;
            else if (BattleOrderedProjectileContentRules.Supports(skill)) kind = BattleAnimationTemplateKind.OrderedProjectiles;
            else if (BattleSequentialLanceContentRules.Supports(skill)) kind = BattleAnimationTemplateKind.SequentialLance;
            else if (combat.RangedWeaponReaction is { } reaction
                && OrbitStatusProfiles.TryGetValue(reaction.ReadinessStatusId, out string orbitProfile)
                && orbitProfile == combat.AnimationProfileId) kind = BattleAnimationTemplateKind.Orbit;
            else throw new InvalidDataException($"技能 {id} 的 animation_profile_id 没有对应的动作事实模板。");
            _ = Resolve(combat.AnimationProfileId, kind);
        }
    }

    internal string ToJson() { Validate(); return JsonSerializer.Serialize(this, Json) + "\n"; }

    // Explicit case-sensitive whitelist; avoid a deep is/or pattern in compiler flow analysis.
    private static readonly HashSet<string> WireTemplates = new(StringComparer.Ordinal)
    {
        "projectile_burst",
        "chain",
        "ranged_shot",
        "ordered_projectiles",
        "orbit",
        "energy_slash",
        "directional_beam",
        "frost_collapse",
        "radial_wave",
        "frost_cone",
        "flame_cone",
        "sequential_lance",
        "aura_repeat_attack",
        "arrow_rain",
        "meteor_fall",
        "hail_storm",
        "crystal_pike",
        "gravity_sink",
        "storm_call",
        "obsidian_shards",
        "rime_burst",
        "sandstorm",
        "arcane_cataclysm",
        "grave_mist",
        "tempest_ring",
        "sunflare_bomb",
        "terra_pulse",
        "thunderclap",
        "ball_lightning",
        "whiteout",
        "glitter_dust",
        "apocalypse_word",
        "hallucinatory_field",
        "living_meteor",
        "quicksand",
        "silence_orb",
        "skybreaker",
        "starfall_gate",
        "static_field",
        "storm_nexus",
        "wither_field",
        "cold_snap",
        "dispel_wave",
        "permafrost_field",
        "arcane_aegis",
        "mana_font",
        "mass_hypnosis",
        "null_zone",
        "sleep_dust",
        "spell_totem",
        "spellward",
        "arc_net",
        "fault_line",
        "flame_spear",
        "glacier_edge",
        "phase_beam",
        "soul_chain",
        "confusion_wave",
        "prism_spray",
        "scorch_wave",
        "snowblind",
        "inferno_pillar",
        "mud_wave",
        "phoenix_arc",
        "plasma_beam",
        "stone_spike",
        "thunder_lance",
        "void_spike",
        "ember_mine",
        "runic_trap",
        "mana_leech",
        "ashen_mark",
        "black_flame",
        "boulder_throw",
        "cinder_bolt",
        "conductive_mark",
        "cryo_lock",
        "earthen_grasp",
        "ether_pull",
        "fear_whisper",
        "glacial_prison",
        "hex_of_frailty",
        "ice_lance",
        "mana_burst",
        "memory_spike",
        "mirror_shard",
        "phantasmal_blade",
        "shadow_bolt",
        "shatter_lance",
        "spark_javelin",
        "spellbreaker",
        "bone_chill",
        "life_drain",
        "phantom_cage",
        "seal_of_binding",
        "soul_cage",
        "time_dilate",
        "arcane_turret",
        "crystal_sentinel",
        "ember_wisp",
        "frost_sprite",
    };

    private static void ValidateWireProfile(JsonElement profile)
    {
        if (profile.ValueKind != JsonValueKind.Object) return;
        if (profile.TryGetProperty("template", out var template) && (template.ValueKind != JsonValueKind.String
            || !WireTemplates.Contains(template.GetString())))
            throw new InvalidDataException("template 必须为已登记的动画模板，包括 directional_beam。");
        if (profile.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Object
            && assets.TryGetProperty("sounds", out var sounds) && sounds.ValueKind == JsonValueKind.Object)
            foreach (var cue in sounds.EnumerateObject())
                if (!Enum.GetValues<BattleAnimationSound>().Any(value =>
                    JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()) == cue.Name))
                    throw new InvalidDataException($"未登记的音效槽：{cue.Name}");
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return;
        var names = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name)) throw new InvalidDataException($"重复字段：{property.Name}");
            RejectDuplicates(property.Value);
        }
    }
}
