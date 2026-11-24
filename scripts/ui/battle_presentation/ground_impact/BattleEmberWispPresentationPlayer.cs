using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A short-lived flame spirit loops above every committed cell and dives into
// one frozen contact. Smoke and warm light dissipate with the action.
internal sealed class BattleEmberWispPresentationPlayer : BattleGroundImpactPresentationPlayerBase
{
    private const string ShaderPath = "res://assets/shaders/battle_ember_wisp.gdshader";

    private static readonly BattleGroundImpactTiming Timing = new()
    {
        ContactDelay = .54,
        FizzleRecoverySeconds = .22,
        UseAllowedCellsFallbackDirection = true,
        CasterPose = new(.18, .50, .13, .31, .52, .72),
        CasterLean = new(-.082f, .022f),
        Recoil = new(3.4f, .10f, .043f, .014f, new Color(1.34f, .48f, .08f), .56f, 1.34f),
        ChargeSound = new(-6, 1.18f),
        ReleaseSound = new(-6, 1.22f),
        ImpactSound = new(-4, 1.12f),
        BlockedSound = new(-4, .82f),
        Shake = new(.012f, new BattlePresentationShake.Wave(.14, 211, 181, .22f, .98f, .36f)),
    };

    private readonly List<BattleEmberWispEffect> _ground = new();
    private readonly List<BattleEmberWispEffect> _barriers = new();
    private readonly BattleEmberWispEffect _casterEffect;
    private Texture2D _apparitionTexture;

    internal bool UsesEmberWispShader => UsesShaderMaterials;
    internal int GroundEffectCount => _ground.Count;

    internal BattleEmberWispPresentationPlayer(IBattlePresentationStage stage,
        BattleGroundImpactPresentation fact, BattleSpellVisualProfile profile,
        BattlePresentationPlaybackOptions options)
        : base(stage, fact, profile, options,
            BattleGroundPresentationStyle.EmberWisp,
            BattleAnimationTemplateKind.EmberWisp, Timing)
    {
        float width = stage.PresentationTileWidth * Math.Min(profile.EffectScale, 1.12f);
        if (fact.Released)
        {
            PreloadShader(ShaderPath);
            _apparitionTexture = EngineAssetAccess.ResolveCodeAssetBorrowed<Texture2D>(
                "res://assets/main/battle/effects/ember_wisp_apparition.png");
            float maxDistance = fact.AllowedCells.Count == 0 ? 0 : fact.AllowedCells.Max(cell =>
                (stage.PresentationGroundPosition(cell.Coord, cell.Height) - TargetGround).Length());
            foreach (BattleGroundImpactCell cell in fact.AllowedCells)
            {
                Vector2 position = stage.PresentationGroundPosition(cell.Coord, cell.Height);
                float distance = (position - TargetGround).Length();
                float distanceRatio = maxDistance <= .01f ? 0 : distance / maxDistance;
                float variation = CoordinateVariation(cell.Coord);
                bool isPrimary = cell.Coord == fact.TargetCoord;
                float prominence = isPrimary ? 1 : .18f + (1 - distanceRatio) * .22f;
                float spiritScale = isPrimary ? 1.34f
                    : (.56f + (1 - distanceRatio) * .14f) * (.90f + variation * .18f);
                float delay = isPrimary ? 0 : distanceRatio * .22f + variation * .045f;
                _ground.Add(AddEffect(BattleEmberWispEffectKind.Cell, position,
                    stage.PresentationDepth(cell.Coord) + 4, cell.Coord.X * 173 + cell.Coord.Y * 233,
                    width * spiritScale, $"EmberWispCell{cell.Coord.X}_{cell.Coord.Y}", delay,
                    OwnShaderMaterial(ShaderPath, $"ember wisp {cell.Coord.X},{cell.Coord.Y}"),
                    prominence, isPrimary ? _apparitionTexture : null));
                TrackVisualCell(cell.Coord);
            }
            foreach (BattleGroundBarrierContact contact in DistinctBarrierContacts())
            {
                _barriers.Add(AddEffect(BattleEmberWispEffectKind.Barrier,
                    stage.PresentationGroundPosition(contact.ContactCoord, contact.Height),
                    stage.PresentationDepth(contact.ContactCoord) + 5,
                    contact.TargetCoord.X * 179 + contact.TargetCoord.Y * 239, width,
                    $"EmberWispBarrier{contact.BarrierId}_{contact.TargetCoord.X}_{contact.TargetCoord.Y}"));
            }
        }
        _casterEffect = AddEffect(BattleEmberWispEffectKind.Caster, CasterCastPoint(),
            SourceToken.ZIndex + 4, 1409, stage.PresentationTileWidth * profile.EffectScale,
            "EmberWispCaster");
        BeginPlayback();
    }

    private static float CoordinateVariation(Vector2I coord)
    {
        uint value = unchecked((uint)(coord.X * 73856093 ^ coord.Y * 19349663));
        value ^= value >> 16; value *= 0x7feb352d; value ^= value >> 15;
        return (value & 0xffff) / 65535f;
    }

    private BattleEmberWispEffect AddEffect(BattleEmberWispEffectKind kind, Vector2 position,
        int depth, int seed, float width, string name, float delay = 0, ShaderMaterial material = null,
        float prominence = 0, Texture2D apparitionTexture = null)
    {
        var effect = Resources.Add(new BattleEmberWispEffect
        {
            Name = name,
            Position = position,
            ZIndex = depth,
            Material = kind == BattleEmberWispEffectKind.Caster ? Resources.AdditiveMaterial : null,
        });
        effect.Configure(kind, width, Profile.EffectTint, seed, CastDirection, delay, material,
            prominence, apparitionTexture);
        return effect;
    }

    protected override void SeekEffects(BattleGroundImpactFrame frame)
    {
        _casterEffect.Position = CasterCastPoint();
        _casterEffect.Seek(frame.Time, frame.Gather, frame.Released && Fact.Released,
            frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleEmberWispEffect effect in _ground)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
        foreach (BattleEmberWispEffect effect in _barriers)
            effect.Seek(frame.Time, frame.Gather, frame.Released,
                frame.Travel, frame.Contact, frame.Impact, frame.Fade);
    }

    protected override void OnDisposing() => _apparitionTexture = null;
}
