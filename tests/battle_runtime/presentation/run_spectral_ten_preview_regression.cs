using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Environment = System.Environment;

// Detached art samples exercise production players, seeking and temporary ownership.
// The formal command matrices independently verify gameplay capture.
public partial class run_spectral_ten_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleAnimationPreview _preview;
    private BattleAnimationProfiles _profiles;
    private E2eWait _wait;
    private int _cases;
    private static readonly BattleAnimationPreviewResult[] Common =
    {
        BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Shield,
        BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Blocked,
        BattleAnimationPreviewResult.Fizzle,
    };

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
            var baseline = BattleAnimationPreviewSample.Create(new(BattleAnimationPreviewKind.Fireball,
                BattleAnimationPreviewResult.Damage, "battle.unit.player.mage", BattleFacing.East, 4, 0, 3));
            _preview.Playback.Load(baseline, _profiles, muted: true);
            var before = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            var allKinds = Enum.GetValues<BattleAnimationPreviewKind>().Where(k =>
                BattleAnimationPreviewSample.IsSpectralUnit(k) || BattleAnimationPreviewSample.IsSpectralGround(k)).ToArray();
            CheckProductionFacts(allKinds);
            var kinds = allKinds;
            _test.Eq(kinds.Length, 10, "all ten independent preview entries exist");
            string selected = Environment.GetEnvironmentVariable("MAGIC_SPECTRAL_PREVIEW_KINDS");
            if (!string.IsNullOrWhiteSpace(selected))
            {
                var requested = selected.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                kinds = kinds.Where(kind => requested.Contains(kind.ToString(), StringComparer.Ordinal)).ToArray();
                _test.Eq(kinds.Length, requested.Distinct(StringComparer.Ordinal).Count(), "every requested preview is registered");
            }
            foreach (var kind in kinds)
            {
                int index = Array.IndexOf(allKinds, kind);
                var results = Common.Concat(BattleAnimationPreviewSample.IsSpectralUnit(kind)
                    ? new[] { BattleAnimationPreviewResult.Miss, BattleAnimationPreviewResult.Critical }
                    : new[] { BattleAnimationPreviewResult.Save });
                foreach (var result in results) await Check(kind, result, index);
            }
            _test.Eq(_cases, kinds.Sum(k => BattleAnimationPreviewSample.IsSpectralUnit(k) ? 7 : 6),
                "all supported outcomes complete for the selected samples");
            _preview.Playback.Load(baseline, _profiles, muted: true);
            var after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(after.ActiveOwnerCount, before.ActiveOwnerCount, "switching all samples releases temporary owners");
            _test.Eq(after.ActiveScopeCount, before.ActiveScopeCount, "switching all samples releases material scopes");
            _test.Eq(after.ActiveLeaseCount, before.ActiveLeaseCount, "switching all samples releases material leases");
        }
        catch (Exception e) { _test.Fail(e.ToString()); }
        finally
        {
            _preview?.Free();
            if (_wait != null) await _wait.FramesAsync(2);
            RequestTestExit(_test.Finish("Spectral ten preview regression"));
        }
    }

    private void CheckProductionFacts(IEnumerable<BattleAnimationPreviewKind> kinds)
    {
        using var grid = new BattleGridService();
        foreach (BattleAnimationPreviewKind kind in kinds)
        {
            SkillDefinition skill = TestSkillDefinitionProjection.LoadSkillDefinition(SkillId(kind));
            SkillEffectiveCombatDefinition effective = SkillEffectiveCombatDefinition.BuildUncached(skill, 7);
            CombatEffectDefinition damage = skill.CombatProfile.EffectDefinitions.Single(effect =>
                effect.IsUnlockedAtSkillLevel(7) && effect.EffectKind == BattleEffectKind.Damage);
            int resolvedDamage = checked(damage.DiceCount * damage.DiceSides + damage.DiceBonus);
            BattleAnimationPreviewSample sample = BattleAnimationPreviewSample.Create(new(kind,
                BattleAnimationPreviewResult.Shield, "battle.unit.player.mage",
                BattleFacing.East, effective.RangeValue, 0, 5));
            _test.Eq(BattleAnimationPreviewSample.SpectralRange(kind), effective.RangeValue,
                $"{kind} preview control uses production L7 range");

            BattleActionUnitSnapshot source = sample.Action switch
            {
                BattleUnitSpellPresentation unit => unit.SourceBefore,
                BattleGroundImpactPresentation ground => ground.SourceBefore,
                _ => throw new InvalidOperationException("Unexpected spectral presentation contract"),
            };
            Vector2I target = sample.Action switch
            {
                BattleUnitSpellPresentation unit => unit.TargetBefore.Anchor,
                BattleGroundImpactPresentation ground => ground.TargetCoord,
                _ => Vector2I.Zero,
            };
            _test.Eq(grid.GetDistance(source.Anchor, target), effective.RangeValue,
                $"{kind} sample reaches the production maximum range");
            _test.True(sample.Board.ContainsCell(source.Anchor), $"{kind} maximum-range source stays on board");

            if (sample.Action is BattleUnitSpellPresentation unitSpell)
            {
                _test.Eq(unitSpell.Damage + unitSpell.ShieldAbsorbed,
                    Math.Min(resolvedDamage, unitSpell.TargetBefore.Hp + unitSpell.TargetBefore.Shield),
                    $"{kind} shield absorbs first and overflow reaches HP");
            }
            else if (sample.Action is BattleGroundImpactPresentation ground)
            {
                var state = new BattleState { map_size = sample.Board.MapSize };
                var expected = grid.GetAreaCoords(state, ground.TargetCoord,
                    effective.AreaPattern, effective.AreaValue).ToHashSet();
                _test.True(expected.SetEquals(ground.RawCells.Select(cell => cell.Coord)),
                    $"{kind} raw cells match the production L7 footprint");
                foreach (BattleGroundImpactTarget impact in ground.Targets)
                {
                    _test.Eq(impact.Damage + impact.ShieldAbsorbed,
                        Math.Min(resolvedDamage,
                            impact.TargetBefore.Hp + impact.TargetBefore.Shield),
                        $"{kind} shield absorbs first and overflow reaches HP");
                }
            }
        }
    }

    private static string SkillId(BattleAnimationPreviewKind kind) => kind switch
    {
        BattleAnimationPreviewKind.BoneChill => "mage_bone_chill",
        BattleAnimationPreviewKind.LifeDrain => "mage_life_drain",
        BattleAnimationPreviewKind.PhantomCage => "mage_phantom_cage",
        BattleAnimationPreviewKind.SealOfBinding => "mage_seal_of_binding",
        BattleAnimationPreviewKind.SoulCage => "mage_soul_cage",
        BattleAnimationPreviewKind.TimeDilate => "mage_time_dilate",
        BattleAnimationPreviewKind.ArcaneTurret => "mage_arcane_turret",
        BattleAnimationPreviewKind.CrystalSentinel => "mage_crystal_sentinel",
        BattleAnimationPreviewKind.EmberWisp => "mage_ember_wisp",
        BattleAnimationPreviewKind.FrostSprite => "mage_frost_sprite",
        _ => throw new ArgumentException("Unsupported spectral preview kind", nameof(kind)),
    };

    private async Task Check(BattleAnimationPreviewKind kind, BattleAnimationPreviewResult result, int index)
    {
        var sample = BattleAnimationPreviewSample.Create(new(kind, result, "battle.unit.player.mage",
            (BattleFacing)(index % 4), 2 + index % 4, index % 3, 3));
        string profile = sample.Action switch
        {
            BattleUnitSpellPresentation unit => unit.AnimationProfileId,
            BattleGroundImpactPresentation ground => ground.AnimationProfileId,
            _ => throw new InvalidOperationException("Unexpected presentation contract"),
        };
        _preview.Playback.Load(sample, _profiles, muted: true);
        _preview.Playback.FrameView();
        var player = _preview.Board._controller.CurrentActionPlayer;
        _test.Eq(player.GetType().Name, $"Battle{kind}PresentationPlayer", "sample dispatches to its own player");
        double duration = _preview.Playback.Duration;
        _test.True(duration > .5, "sample has a finite readable timeline");
        AssertHealth(sample.Before, "pre-contact health");
        var owners = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        if (result != BattleAnimationPreviewResult.Fizzle)
        {
            string shader = $"res://assets/shaders/battle_{profile}.gdshader";
            if (result != BattleAnimationPreviewResult.Blocked || sample.Action is BattleUnitSpellPresentation)
                _test.True(_preview.Board.FindChildren("*", "", true, false).OfType<CanvasItem>()
                    .Any(n => (n.Material as ShaderMaterial)?.Shader?.ResourcePath == shader), "dedicated shader is active");
        }
        _preview.Seek(duration - .10);
        _test.Eq(_preview.Board._controller.CurrentActionPlayer?.ImpactApplied == true,
            result != BattleAnimationPreviewResult.Fizzle, "only a released sample makes contact");
        _preview.Seek(duration);
        _test.True(_preview.Playback.Finished, "forward seek completes");
        AssertHealth(sample.After, "terminal health");
        _test.Eq(TransientCount(_preview.Board), 0, "completion removes effects and audio");
        _preview.Seek(0);
        _test.Eq(_preview.Board._controller.CurrentActionPlayer.GetType(), player.GetType(), "backward seek rebuilds the same player");
        AssertHealth(sample.Before, "backward seek restores pre-contact health");
        var rebuilt = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(rebuilt.ActiveOwnerCount, owners.ActiveOwnerCount, "seek does not grow owners");
        _test.Eq(rebuilt.ActiveLeaseCount, owners.ActiveLeaseCount, "seek does not grow leases");
        if (result == BattleAnimationPreviewResult.Damage) await CaptureMotion(kind, profile, duration);
        _preview.Seek(duration * .51);
        _preview.Seek(0);
        _preview.Seek(duration);
        AssertHealth(sample.After, "repeated seeks preserve final state");
        _cases++;
    }

    private void AssertHealth(IEnumerable<BattleActionUnitSnapshot> units, string label)
    {
        foreach (var unit in units)
        {
            var token = _preview.Board.unit_layer.GetNode<Node2D>(unit.UnitId.ToString());
            _test.Eq(token.TokenHealthText()?.Text, $"{unit.Hp}/{unit.MaxHp}", label);
        }
    }

    private static int TransientCount(Node node)
    {
        int count = node is BattleUnitSpellEffect or BattleArcaneTurretEffect or BattleCrystalSentinelEffect
            or BattleEmberWispEffect or BattleFrostSpriteEffect or BattleDamageCaption or AudioStreamPlayer ? 1 : 0;
        foreach (Node child in node.GetChildren()) count += TransientCount(child);
        return count;
    }

    private async Task CaptureMotion(BattleAnimationPreviewKind kind, string profile, double duration)
    {
        string root = Environment.GetEnvironmentVariable("MAGIC_SPECTRAL_PREVIEW_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(root)) return;
        string directory = Path.Combine(root, profile);
        Directory.CreateDirectory(directory);
        int frames = (int)Math.Ceiling(duration * 30);
        for (int frame = 0; frame <= frames; frame++)
        {
            _preview.Seek(Math.Min(duration, frame / 30.0));
            await _wait.NextFrameAsync();
            RenderingServer.ForceDraw();
            using Image image = _preview.Board.GetViewport().GetTexture().GetImage();
            _test.Eq(image.SavePng(Path.Combine(directory, $"frame_{frame:D3}.png")), Error.Ok, "native production-player capture");
        }
        File.WriteAllText(Path.Combine(directory, "timing.json"),
            System.Text.Json.JsonSerializer.Serialize(new { profile, fps = 30, frames = frames + 1, duration }));
    }
}
