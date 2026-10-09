using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Controlled production-renderer coverage for the ten single-unit spell players.
// Formal command capture and full real-game acceptance remain separate evidence.
public partial class run_unit_spell_preview_regression : LifecycleTestSceneTree
{
    private static readonly BattleAnimationPreviewResult[] Results =
    {
        BattleAnimationPreviewResult.Damage,
        BattleAnimationPreviewResult.Miss,
        BattleAnimationPreviewResult.Critical,
        BattleAnimationPreviewResult.Shield,
        BattleAnimationPreviewResult.Kill,
        BattleAnimationPreviewResult.Blocked,
        BattleAnimationPreviewResult.Fizzle,
    };

    private readonly TestHarness _test = new();
    private BattleAnimationPreview _preview;
    private BattleAnimationProfiles _profiles;
    private E2eWait _wait;
    private int _cases;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this);
            new DisplaySettingsService().ApplySettings(new(new(1600, 900), false), Root);
            _profiles = BattleAnimationProfiles.Load(BattleAnimationProfiles.DefaultPath);
            _preview = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/dev_tools/battle_animation_preview.tscn").Instantiate<BattleAnimationPreview>();
            Root.AddChild(_preview);
            _preview.SetProcess(false);
            await _wait.FramesAsync(4);

            BattleAnimationPreviewSample baselineSample = CreateBaselineSample();
            _preview.Playback.Load(baselineSample, _profiles, muted: true);
            _preview.Seek(0);
            LifecycleAuditSnapshot baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();

            bool distinctBatch = Environment.GetEnvironmentVariable("MAGIC_DISTINCT_SPELL_PREVIEW") == "1";
            BattleAnimationPreviewKind[] kinds = Enum.GetValues<BattleAnimationPreviewKind>()
                .Where(kind => distinctBatch ? BattleAnimationPreviewSample.IsDistinctSpellTen(kind)
                    : BattleAnimationPreviewSample.IsUnitSpellTen(kind)).ToArray();
            _test.Eq(kinds.Length, 10, "The preview catalog exposes all ten unit-spell samples.");
            foreach ((BattleAnimationPreviewKind kind, int index) in kinds.Select((kind, index) => (kind, index)))
                foreach (BattleAnimationPreviewResult result in Results)
                    await CheckCase(kind, result, index);

            _test.Eq(_cases, 70, "Every unit spell covers all seven supported result branches.");
            _preview.Playback.Load(baselineSample, _profiles, muted: true);
            _preview.Seek(0);
            LifecycleAuditSnapshot after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount,
                "Switching seventy unit-spell previews releases native owners.");
            _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount,
                "Switching seventy unit-spell previews releases material scopes.");
            _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount,
                "Switching seventy unit-spell previews releases native material leases.");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unit spell preview: {exception}");
        }
        finally
        {
            _preview?.Free();
            if (_wait != null) await _wait.FramesAsync(2);
            RequestTestExit(_test.Finish("Unit spell preview regression"));
        }
    }

    private async Task CheckCase(BattleAnimationPreviewKind kind,
        BattleAnimationPreviewResult result, int kindIndex)
    {
        BattleFacing facing = (BattleFacing)(kindIndex % 4);
        var settings = new BattleAnimationPreviewSettings(kind, result,
            "battle.unit.player.mage", facing, 2 + kindIndex % 6, kindIndex % 3, 1);
        BattleAnimationPreviewSample sample = BattleAnimationPreviewSample.Create(settings);
        var fact = sample.Action as BattleUnitSpellPresentation;
        _test.True(fact != null, $"{kind}/{result} creates a detached unit-spell fact.");
        if (fact == null) return;
        ValidateFact(kind, result, fact);

        _preview.Playback.Load(sample, _profiles, muted: true);
        _preview.Playback.FrameView();
        _preview.Seek(0);
        var player = _preview.Board._controller.CurrentActionPlayer as BattleUnitSpellPresentationPlayerBase;
        Type expectedType = ExpectedPlayerType(kind);
        _test.Eq(player?.GetType(), expectedType,
            $"{kind}/{result} dispatches to its independently authored player.");
        if (player == null) return;
        AssertOwnMaterial(kind);
        if (result == BattleAnimationPreviewResult.Miss)
        {
            Vector2 missOffset = player.VisualEndpoint - player.VisualAim;
            _test.True(missOffset.Dot(player.FlightDirection) > 0
                && missOffset.Length() > _preview.Board._controller.PresentationTileWidth * .4f,
                $"{kind} miss visibly travels past and clear of the target without a contact result.");
        }

        var initialPositions = sample.Before.ToDictionary(unit => unit.UnitId,
            unit => Token(unit.UnitId).Position);
        AssertHealth(sample.Before, $"{kind}/{result} begins from the detached pre-contact snapshot");
        LifecycleAuditSnapshot caseBaseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();

        double contactProbe = result == BattleAnimationPreviewResult.Fizzle
            ? Math.Max(0, _preview.Playback.Duration - .03)
            : Math.Max(0, _preview.Playback.Duration - .10);
        _preview.Seek(contactProbe);
        player = _preview.Board._controller.CurrentActionPlayer as BattleUnitSpellPresentationPlayerBase;
        if (result == BattleAnimationPreviewResult.Fizzle)
        {
            _test.True(player != null && !player.ImpactApplied,
                $"{kind} fizzle never fabricates a target contact.");
            _test.Eq(SpellCaptions(), 0, $"{kind} fizzle creates no result caption.");
        }
        else
        {
            _test.True(player != null && player.ImpactApplied,
                $"{kind}/{result} reaches the one frozen contact.");
            AssertOwnMaterial(kind);
            _test.True(SpellCaptions() > 0, $"{kind}/{result} displays its frozen result caption.");
            if (fact.Hit && !fact.Blocked)
                BattlePresentationTestFraming.CheckCaptions(_test, _preview.Board);
        }
        await Capture(kind, result);

        _preview.Seek(_preview.Playback.Duration);
        _test.True(_preview.Playback.Finished, $"{kind}/{result} forward seek completes.");
        AssertTerminal(sample, initialPositions, $"{kind}/{result}");
        _test.Eq(TemporarySpellNodes(_preview.Board), 0,
            $"{kind}/{result} completion removes effects, captions and audio.");

        _preview.Seek(0);
        var rebuilt = _preview.Board._controller.CurrentActionPlayer as BattleUnitSpellPresentationPlayerBase;
        _test.Eq(rebuilt?.GetType(), expectedType,
            $"{kind}/{result} backward seek rebuilds the same production player.");
        _test.True(rebuilt != null && !rebuilt.ImpactApplied,
            $"{kind}/{result} backward seek restores the pre-contact phase.");
        AssertHealth(sample.Before, $"{kind}/{result} backward seek restores pre-contact health");
        AssertOwnMaterial(kind);
        LifecycleAuditSnapshot caseRebuilt = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(caseRebuilt.ActiveOwnerCount, caseBaseline.ActiveOwnerCount,
            $"{kind}/{result} repeated seek does not grow native owners.");
        _test.Eq(caseRebuilt.ActiveScopeCount, caseBaseline.ActiveScopeCount,
            $"{kind}/{result} repeated seek does not grow material scopes.");
        _test.Eq(caseRebuilt.ActiveLeaseCount, caseBaseline.ActiveLeaseCount,
            $"{kind}/{result} repeated seek does not grow native leases.");

        _preview.Seek(_preview.Playback.Duration * .55);
        _preview.Seek(0);
        _preview.Seek(_preview.Playback.Duration);
        _test.True(_preview.Playback.Finished,
            $"{kind}/{result} remains deterministic after backward and forward seeks.");
        AssertTerminal(sample, initialPositions, $"{kind}/{result} repeated seek");
        _test.Eq(TemporarySpellNodes(_preview.Board), 0,
            $"{kind}/{result} repeated completion leaves no transient material owner.");
        _cases++;
    }

    private void ValidateFact(BattleAnimationPreviewKind kind,
        BattleAnimationPreviewResult result, BattleUnitSpellPresentation fact)
    {
        bool released = result != BattleAnimationPreviewResult.Fizzle;
        bool blocked = result == BattleAnimationPreviewResult.Blocked;
        bool hit = released && !blocked && result != BattleAnimationPreviewResult.Miss;
        _test.Eq(fact.Released, released, $"{kind}/{result} preserves released outcome.");
        _test.Eq(fact.Blocked, blocked, $"{kind}/{result} preserves barrier outcome.");
        _test.Eq(fact.Hit, hit, $"{kind}/{result} preserves the actual hit outcome.");
        _test.Eq(fact.CriticalHit, result == BattleAnimationPreviewResult.Critical,
            $"{kind}/{result} preserves the actual critical outcome.");
        if (result is BattleAnimationPreviewResult.Damage or BattleAnimationPreviewResult.Critical
            or BattleAnimationPreviewResult.Kill)
            _test.True(fact.Damage > 0 && fact.ShieldAbsorbed == 0,
                $"{kind}/{result} carries committed life damage only.");
        if (result == BattleAnimationPreviewResult.Shield)
            _test.True(fact.Damage == 0 && fact.ShieldAbsorbed > 0,
                $"{kind} shield branch carries only committed absorption.");
        if (!hit)
            _test.True(fact.Damage == 0 && fact.ShieldAbsorbed == 0
                && fact.AppliedStatuses.Count == 0,
                $"{kind}/{result} does not invent damage, shield loss or status.");
        if (result == BattleAnimationPreviewResult.Kill)
            _test.True(!fact.TargetAtImpact.IsAlive && fact.AppliedStatuses.Count == 0,
                $"{kind} kill branch does not attach a status to a dead target.");
    }

    private void AssertOwnMaterial(BattleAnimationPreviewKind kind)
    {
        string expectedPath = $"res://assets/shaders/battle_{ProfileId(kind)}.gdshader";
        int effects = _preview.Board.FindChildren("*", "", true, false)
            .OfType<BattleUnitSpellEffect>().Count();
        _test.Eq(effects, 1, $"{kind} owns exactly one current transient effect.");
        int materialCarriers = _preview.Board.FindChildren("*", "", true, false).OfType<CanvasItem>()
            .Count(item => (item.Material as ShaderMaterial)?.Shader?.ResourcePath == expectedPath);
        _test.True(materialCarriers > 0,
            $"{kind} uses its own code-owned shader material.");
        if (BattleAnimationPreviewSample.IsDistinctSpellTen(kind))
            _test.Eq(materialCarriers, 1, $"{kind} release reconfiguration reuses its one material carrier.");
    }

    private void AssertTerminal(BattleAnimationPreviewSample sample,
        IReadOnlyDictionary<StringName, Vector2> initialPositions, string label)
    {
        foreach (BattleActionUnitSnapshot unit in sample.After)
        {
            Node2D token = Token(unit.UnitId);
            _test.True(token.Position.IsEqualApprox(initialPositions[unit.UnitId]),
                $"{label} leaves committed unit positions unchanged.");
            _test.Eq(token.TokenHealthText()?.Text, $"{unit.Hp}/{unit.MaxHp}",
                $"{label} restores committed final health.");
            _test.Eq(token.Visible, unit.IsAlive, $"{label} restores committed survival visibility.");
        }
    }

    private void AssertHealth(IEnumerable<BattleActionUnitSnapshot> snapshots, string label)
    {
        foreach (BattleActionUnitSnapshot unit in snapshots)
            _test.Eq(Token(unit.UnitId).TokenHealthText()?.Text, $"{unit.Hp}/{unit.MaxHp}", label);
    }

    private Node2D Token(StringName id) =>
        _preview.Board.unit_layer.GetNode<Node2D>(id.ToString());

    private int SpellCaptions() => _preview.Board.FindChildren("*", "", true, false)
        .OfType<BattleDamageCaption>().Count();

    private static int TemporarySpellNodes(Node node)
    {
        int count = node is BattleUnitSpellEffect or BattleDamageCaption or AudioStreamPlayer ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TemporarySpellNodes(child);
        return count;
    }

    private static Type ExpectedPlayerType(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.AshenMark => typeof(BattleAshenMarkPresentationPlayer),
        BattleAnimationPreviewKind.BlackFlame => typeof(BattleBlackFlamePresentationPlayer),
        BattleAnimationPreviewKind.BoulderThrow => typeof(BattleBoulderThrowPresentationPlayer),
        BattleAnimationPreviewKind.CinderBolt => typeof(BattleCinderBoltPresentationPlayer),
        BattleAnimationPreviewKind.ConductiveMark => typeof(BattleConductiveMarkPresentationPlayer),
        BattleAnimationPreviewKind.CryoLock => typeof(BattleCryoLockPresentationPlayer),
        BattleAnimationPreviewKind.EarthenGrasp => typeof(BattleEarthenGraspPresentationPlayer),
        BattleAnimationPreviewKind.EtherPull => typeof(BattleEtherPullPresentationPlayer),
        BattleAnimationPreviewKind.FearWhisper => typeof(BattleFearWhisperPresentationPlayer),
        BattleAnimationPreviewKind.GlacialPrison => typeof(BattleGlacialPrisonPresentationPlayer),
        BattleAnimationPreviewKind.HexOfFrailty => typeof(BattleHexOfFrailtyPresentationPlayer),
        BattleAnimationPreviewKind.IceLance => typeof(BattleIceLancePresentationPlayer),
        BattleAnimationPreviewKind.ManaBurst => typeof(BattleManaBurstPresentationPlayer),
        BattleAnimationPreviewKind.MemorySpike => typeof(BattleMemorySpikePresentationPlayer),
        BattleAnimationPreviewKind.MirrorShard => typeof(BattleMirrorShardPresentationPlayer),
        BattleAnimationPreviewKind.PhantasmalBlade => typeof(BattlePhantasmalBladePresentationPlayer),
        BattleAnimationPreviewKind.ShadowBolt => typeof(BattleShadowBoltPresentationPlayer),
        BattleAnimationPreviewKind.ShatterLance => typeof(BattleShatterLancePresentationPlayer),
        BattleAnimationPreviewKind.SparkJavelin => typeof(BattleSparkJavelinPresentationPlayer),
        BattleAnimationPreviewKind.Spellbreaker => typeof(BattleSpellbreakerPresentationPlayer),
        _ => throw new ArgumentException("Not a unit-spell preview kind.", nameof(kind)),
    };

    private static string ProfileId(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.AshenMark => "ashen_mark",
        BattleAnimationPreviewKind.BlackFlame => "black_flame",
        BattleAnimationPreviewKind.BoulderThrow => "boulder_throw",
        BattleAnimationPreviewKind.CinderBolt => "cinder_bolt",
        BattleAnimationPreviewKind.ConductiveMark => "conductive_mark",
        BattleAnimationPreviewKind.CryoLock => "cryo_lock",
        BattleAnimationPreviewKind.EarthenGrasp => "earthen_grasp",
        BattleAnimationPreviewKind.EtherPull => "ether_pull",
        BattleAnimationPreviewKind.FearWhisper => "fear_whisper",
        BattleAnimationPreviewKind.GlacialPrison => "glacial_prison",
        BattleAnimationPreviewKind.HexOfFrailty => "hex_of_frailty",
        BattleAnimationPreviewKind.IceLance => "ice_lance",
        BattleAnimationPreviewKind.ManaBurst => "mana_burst",
        BattleAnimationPreviewKind.MemorySpike => "memory_spike",
        BattleAnimationPreviewKind.MirrorShard => "mirror_shard",
        BattleAnimationPreviewKind.PhantasmalBlade => "phantasmal_blade",
        BattleAnimationPreviewKind.ShadowBolt => "shadow_bolt",
        BattleAnimationPreviewKind.ShatterLance => "shatter_lance",
        BattleAnimationPreviewKind.SparkJavelin => "spark_javelin",
        BattleAnimationPreviewKind.Spellbreaker => "spellbreaker",
        _ => throw new ArgumentException("Not a unit-spell preview kind.", nameof(kind)),
    };

    private static BattleAnimationPreviewSample CreateBaselineSample() =>
        BattleAnimationPreviewSample.Create(new(BattleAnimationPreviewKind.Fireball,
            BattleAnimationPreviewResult.Damage, "battle.unit.player.mage",
            BattleFacing.East, 4, 0, 3));

    private async Task Capture(BattleAnimationPreviewKind kind, BattleAnimationPreviewResult result)
    {
        string directory = Environment.GetEnvironmentVariable("MAGIC_UNIT_SPELL_PREVIEW_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        await _wait.FramesAsync(2);
        RenderingServer.ForceDraw();
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(Path.Combine(directory, $"{ProfileId(kind)}_{result.ToString().ToLowerInvariant()}.png")),
            Error.Ok, "Save optional controlled unit-spell preview capture.");
    }
}
