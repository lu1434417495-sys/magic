using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_animation_preview_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    private BattleAnimationPreview _preview;
    private E2eWait _wait;
    private E2eInputDriver _input;
    private string _file;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            _wait = new E2eWait(this); _input = new E2eInputDriver(this, _wait);
            new DisplaySettingsService().ApplySettings(new(new(1600, 900), false), Root);
            ValidateProfiles();
            _preview = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/dev_tools/battle_animation_preview.tscn").Instantiate<BattleAnimationPreview>();
            Root.AddChild(_preview);
            _preview.SetProcess(false);
            await _wait.FramesAsync(4);
            _test.True(_preview.Playback != null, "预览场景成功启动正式棋盘和播放器。");
            _test.True(_preview.Board._controller.CurrentActionPlayer is BattleFireballPresentationPlayer,
                "火球预览使用正式播放器。");
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_ELEMENTAL_ONLY") == "1")
            {
                await CheckElementalTenPreviews();
                return;
            }
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_DIRECTIONAL_ONLY") == "1")
            {
                await CheckDirectionalTenPreviews();
                return;
            }
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_SUPPORT_ONLY") == "1")
            {
                await CheckSupportControlPreviews();
                return;
            }
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_NEW_SKILLS_ONLY") == "1")
            {
                await CheckNewSkillAnimationPreviews();
                return;
            }
            _preview.Seek(0);
            var baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            await CheckTransportAndProfiles();
            await CheckResultsAndSeeking();
            await CheckTemplatePresets();
            await CheckFileRoundTrip();
            await CheckAimedShotPreview();
            await CheckPinningShotPreview();
            await CheckArmorPiercerPreview();
            await CheckArcaneMissilePreview();
            await CheckArcaneOrbitPreview();
            await CheckBansheePreview();
            await CheckFrostCollapsePreview();
            await CheckFrostConePreview();
            await CheckBurningHandsPreview();
            await CheckSaintBladeComboPreview();
            await CheckSupportControlPreviews();
            await CheckNewSkillAnimationPreviews();
            await CheckDirectionalTenPreviews();
            await CheckElementalTenPreviews();
            for (int i = 0; i < 5; i++) { _preview.Replay(); _preview.Seek(0.4); _preview.Seek(0); }
            var after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
            _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount, "反复切换和重建不增长native owner。");
            _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount, "反复定位不残留资源scope。");
            _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount, "反复定位不残留native lease。");
            await Capture("final");
        }
        catch (Exception exception) { _test.Fail($"Animation preview: {exception}"); }
        finally
        {
            if (_input != null) await _input.ReleaseAllAsync();
            _preview?.Free();
            if (_wait != null) await _wait.FramesAsync(2);
            if (_file != null && File.Exists(_file)) File.Delete(_file);
            RequestTestExit(_test.Finish("Battle animation preview regression"));
        }
    }

    private Task CheckDirectionalTenPreviews() => CheckIndependentGroundPreviews(
        BattleAnimationPreviewSample.IsDirectionalTen, BattleAnimationPreviewSample.DirectionalRange);

    private Task CheckElementalTenPreviews() => CheckIndependentGroundPreviews(
        BattleAnimationPreviewSample.IsElementalTen, BattleAnimationPreviewSample.ElementalRange);

    private async Task CheckIndependentGroundPreviews(
        Func<BattleAnimationPreviewKind, bool> includes, Func<BattleAnimationPreviewKind, int> range)
    {
        var types = new System.Collections.Generic.HashSet<Type>();
        var baseline = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        foreach (var kind in Enum.GetValues<BattleAnimationPreviewKind>().Where(includes))
        {
            await Select(Control<OptionButton>("AnimationKind"), (int)kind);
            _test.Eq((int)Control<SpinBox>("Distance").MaxValue,
                range(kind), "preview range matches the authored level-seven range");
            Control<SpinBox>("Count").Value = 3;
            Control<SpinBox>("Height").Value = 2;
            foreach (var result in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
                BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill,
                BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
            {
                await Select(Control<OptionButton>("Result"), (int)result);
                _preview.Seek(0);
                var player = _preview.Board._controller.CurrentActionPlayer;
                _test.True(player != null && player is not BattleOrganicBurstPresentationPlayer,
                    "directional skill uses its independent production player");
                if (player == null) continue;
                types.Add(player.GetType());
                if (result == BattleAnimationPreviewResult.Damage)
                {
                    string wire = System.Text.RegularExpressions.Regex.Replace(kind.ToString(),
                        "(?<!^)([A-Z])", "_$1").ToLowerInvariant();
                    string expectedShader = $"res://assets/shaders/battle_{wire}.gdshader";
                    _test.True(_preview.Board.FindChildren("*", "", true, false).OfType<CanvasItem>()
                        .Any(item => (item.Material as ShaderMaterial)?.Shader?.ResourcePath == expectedShader),
                        $"{kind} renders its own shader instead of a copied sibling material");
                }
                _test.True(_preview.Playback.Duration > 0, "independent player exposes a seekable duration");
                _preview.Seek(_preview.Playback.Duration);
                _test.True(_preview.Playback.Finished, "forward seek completes every result branch");
                _preview.Seek(0);
                _test.False(_preview.Board._controller.CurrentActionPlayer.ImpactApplied, "backward seek restores the pre-contact state");
            }
        }
        _test.Eq(types.Count, 10, "ten skills dispatch to ten independent player implementations");
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0);
        _preview.Seek(0);
        var after = LifecycleAuditRegistry.Shared.CaptureSnapshot();
        _test.Eq(after.ActiveOwnerCount, baseline.ActiveOwnerCount, "directional seeking releases owners");
        _test.Eq(after.ActiveScopeCount, baseline.ActiveScopeCount, "directional seeking releases scopes");
        _test.Eq(after.ActiveLeaseCount, baseline.ActiveLeaseCount, "directional seeking releases leases");
    }

    private void ValidateProfiles()
    {
        var profiles = BattleAnimationProfiles.Load(BattleAnimationProfiles.DefaultPath);
        var fieldNamed = BattleAnimationProfiles.Parse(profiles.WithProfile("template", profiles.Fireball)
            .WithProfile("sounds", profiles.ChainLightning).ToJson());
        _test.Eq(fieldNamed.Resolve("template", BattleAnimationTemplateKind.ProjectileBurst).ChargeSeconds,
            profiles.Fireball.ChargeSeconds, "预设名称与字段同名时仍可保存重载。");
        _test.Eq(fieldNamed.Resolve("sounds", BattleAnimationTemplateKind.Chain).Template,
            BattleAnimationTemplateKind.Chain, "素材字段名也可作为独立预设名称。");
        _test.True(System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(BattleAnimationProfiles.Parse(profiles.ToJson()).ToJson()),
            System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson())), "表现参数与素材槽保存后可完整读回。");
        Reject("{}", "缺少动作参数必须失败。");
        var invalidTime = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        invalidTime["fireball"]["charge_seconds"] = -1;
        Reject(invalidTime.ToJsonString(), "非法时间必须失败。");
        var invalidColor = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        invalidColor["fireball"]["tint"] = "red";
        Reject(invalidColor.ToJsonString(), "非法颜色必须失败。");
        var invalidTemplate = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        invalidTemplate["fireball"]["template"] = "unknown";
        Reject(invalidTemplate.ToJsonString(), "未登记模板必须失败。");
        invalidTemplate["fireball"]["template"] = "chain";
        Reject(invalidTemplate.ToJsonString(), "模板与素材槽不匹配必须失败。");
        var missingSound = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        missingSound["fireball"]["assets"]["sounds"].AsObject().Remove("burst");
        Reject(missingSound.ToJsonString(), "缺少模板音效槽必须失败。");
        Reject(profiles.ToJson().Replace("\"fireball\": {", "\"fireball\": {\"unknown\": 1,"), "未知字段必须失败。");
        Reject(profiles.ToJson().Replace("\"fireball\": {", "\"fireball\": {\"charge_seconds\": 0.4,"),
            "重复字段不能静默覆盖。");
        Reject(profiles.ToJson().Replace("\"chain_lightning\": {", "\"chain_lightning\": null, \"unexpected\": {"),
            "空profile必须失败。");
        ValidateOrganicMotion(profiles);
        var skills = Root.GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator").ContentHost.GetSnapshot().Skills;
        profiles.ValidateSkillReferences(skills);
        var missing = profiles with { Variants = new System.Collections.Generic.Dictionary<string, BattleSpellVisualProfile>() };
        RejectReference(() => missing.ValidateSkillReferences(skills), "技能引用不存在的动画预设必须在发布前失败。");
        var wrongTemplate = profiles.WithProfile("searing_orb", profiles.ChainLightning);
        RejectReference(() => wrongTemplate.ValidateSkillReferences(skills), "投射爆发技能不能绑定链式模板。");
        var wrongAsset = profiles.WithProfile("searing_orb", profiles.Variants["searing_orb"] with
        { Assets = profiles.Fireball.Assets with { Atlas = "battle.animation.fireball_charge" } });
        RejectReference(() => wrongAsset.ValidateAssets(), "图集槽不能借用音频资源。");
    }

    // Shared-player presets must differ in staging, not only in shader colour.
    private void ValidateOrganicMotion(BattleAnimationProfiles profiles)
    {
        var organic = profiles.All.Where(pair => BattleOrganicMotion.AppliesTo(pair.Value.Template)).ToArray();
        _test.Eq(organic.Length, 20, "全部有机材质预设都声明了动作语法。");
        foreach (var group in organic.GroupBy(pair => (pair.Value.Motion.Origin, pair.Value.Motion.Spread,
            pair.Value.Motion.CasterPose, pair.Value.Motion.TargetReaction)).Where(group => group.Count() > 1))
            _test.Fail($"有机材质预设动作语法重复：{string.Join("、", group.Select(pair => pair.Key))}");
        foreach (var (id, profile) in organic.Where(pair => pair.Value.Assets.Sounds.Values
            .Any(sound => sound.StartsWith("battle.animation.chain_lightning", StringComparison.Ordinal))))
            _test.True(profile.Motion.TargetReaction != BattleOrganicTargetReaction.Lift,
                $"{id} 是友方增益，不能沿用雷击音效。");
        string organicId = organic[0].Key;
        var missingMotion = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        missingMotion["variants"][organicId].AsObject().Remove("motion");
        Reject(missingMotion.ToJsonString(), "有机材质预设缺少动作语法必须失败。");
        var strayMotion = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        strayMotion["fireball"]["motion"] = strayMotion["variants"][organicId]["motion"].DeepClone();
        Reject(strayMotion.ToJsonString(), "非有机模板不能声明动作语法。");
        var wideSpread = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        wideSpread["variants"][organicId]["motion"]["spread"] = "center_out";
        wideSpread["variants"][organicId]["motion"]["spread_seconds"] = BattleOrganicMotion.MaxSpreadSeconds + .1;
        Reject(wideSpread.ToJsonString(), "错峰窗口超过单次接触上限必须失败。");
        var unknownOrigin = System.Text.Json.Nodes.JsonNode.Parse(profiles.ToJson());
        unknownOrigin["variants"][organicId]["motion"]["origin"] = "underworld";
        Reject(unknownOrigin.ToJsonString(), "未登记的动作来源必须失败。");
    }

    private void RejectReference(Action action, string message)
    {
        try { action(); _test.Fail(message); }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException
            or System.Collections.Generic.KeyNotFoundException) { }
    }

    private void Reject(string json, string message)
    {
        try { BattleAnimationProfiles.Parse(json); _test.Fail(message); }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidDataException) { }
    }

    private async Task CheckTransportAndProfiles()
    {
        BattleSpellVisualProfile productionBefore = BattleAnimationProfiles.Production.Fireball;
        await Click("PlayPause");
        _test.True(_preview.Running, "真实按钮输入恢复播放。");
        _preview.SetProcess(true);
        await _wait.FramesAsync(8);
        await Click("PlayPause");
        double paused = _preview.Playback.Time;
        await _wait.FramesAsync(4);
        _test.Eq(_preview.Playback.Time, paused, "暂停期间时间不推进。");
        await Click("Step");
        _test.True(Math.Abs(_preview.Playback.Time - paused - 1.0 / 60) < 0.00001, "逐帧按钮只推进一帧。");
        _preview.SetProcess(false);
        Control<SpinBox>("Charge").Value = 0.8;
        await Click("Apply");
        _preview.Seek(0.5);
        _test.Eq(_preview.Playback.Stage, BattleActionPresentationStage.Anticipation,
            "调高聚集时间后正式火球在0.5秒仍处于起手。");
        _test.Eq(BattleAnimationProfiles.Production.Fireball, productionBefore,
            "预览独立参数不污染正式播放默认值。");
        await Capture("fireball-charge");
        _preview.Seek(0.95); await Capture("fireball-flight");
        _preview.Seek(1.2); await Capture("fireball-contact");
        _preview.Seek(1.55); await Capture("fireball-recovery");
        _preview.Seek(_preview.Playback.Duration);
        _test.True(_preview.Playback.Finished, "定位至末尾完整结束动作。");
        await Click("Restart");
        _test.Eq(_preview.Playback.Time, 0.0, "回到起点重建同一动作。");
        _test.Eq(Target().TokenHealthText().Text, "100/100", "倒退恢复接触前血量。");
    }

    private async Task CheckResultsAndSeeking()
    {
        var kind = Control<OptionButton>("AnimationKind");
        await Select(kind, 1);
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleChainPresentationPlayer,
            "动作选择通过UI分派到正式雷电播放器。");
        Control<SpinBox>("Charge").Value = 0.6;
        await Click("Apply");
        _preview.Seek(0.2); await Capture("chain-charge");
        _preview.Seek(0.66); await Capture("chain-contact");
        _preview.Seek(_preview.Playback.Duration - 0.1); await Capture("chain-recovery");
        _preview.Seek(_preview.Playback.Duration);
        _test.Eq(Target().TokenHealthText().Text, "70/100", "连锁接触后应用样例的实际结果快照。");
        _preview.Seek(0.65);
        string hp = Target().TokenHealthText().Text;
        Vector2 position = Target().Position;
        _preview.Seek(0); _preview.Seek(0.65);
        _test.Eq(Target().TokenHealthText().Text, hp, "同一时刻重复定位血量一致。");
        _test.True(Target().Position.IsEqualApprox(position), "同一时刻重复定位位置一致。");
        _test.False(_preview.Board.FindChildren("*", "AudioStreamPlayer", true, false)
            .OfType<AudioStreamPlayer>().Any(audio => audio.Playing), "时间定位不会重播音效。");
        foreach (int action in new[] { 0, 1 })
        {
            await Select(kind, action);
            foreach (int result in new[] { 1, 2, 3, 4, 5 })
            {
                await Select(Control<OptionButton>("Result"), result);
                _preview.Seek(_preview.Playback.Duration);
                _test.True(_preview.Playback.Finished, "每种结果样例都能结束。");
                _test.Eq(Target().TokenHealthText().Text, result switch { 1 => "85/100", 3 => "0/100", _ => "100/100" },
                    "播放结果与选择的豁免/护盾/死亡/阻断/失败样例对应。");
                _test.Eq(Target().Visible, result != 3, "死亡隐藏，其他结果保持可见。");
            }
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("Facing"), 2);
        Control<SpinBox>("Height").Value = 3;
        Control<SpinBox>("Distance").Value = 5;
        _preview.Seek(0.7); await Capture("chain-height-direction");
        await Select(Control<OptionButton>("Facing"), 0);
        Control<SpinBox>("Height").Value = 0;
        Control<SpinBox>("Distance").Value = 3;
        await Select(kind, 0);
        _preview.Seek(0);
    }

    private async Task CheckAimedShotPreview()
    {
        var kind = Control<OptionButton>("AnimationKind");
        await Select(kind, 2);
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleRangedShotPresentationPlayer,
            "精准射击选择使用正式远程播放器。");
        _test.Eq(Control<OptionButton>("Appearance").Selected, 2, "射击默认使用弓箭手外观。");
        _preview.Seek(0.3);
        _test.Eq(_preview.Playback.Stage, BattleActionPresentationStage.Anticipation, "瞄准期间未提前命中。");
        foreach (int result in new[] { 0, 2, 3, 4, 6, 7 })
        {
            await Select(Control<OptionButton>("Result"), result);
            _preview.Seek(_preview.Playback.Duration);
            _test.True(_preview.Playback.Finished, "射击所有结果能够结束。");
            _test.Eq(Target().TokenHealthText().Text, result switch { 0 or 7 => "70/100", 3 => "0/100", _ => "100/100" },
                "射击结果与伤害、暴击、护盾、击倒、阻挡或落空样例匹配。");
            _preview.Seek(0);
            _test.True(Target().Visible, "回到起点恢复目标可见性。");
        }
        await Select(kind, 0); _preview.Seek(0);
    }

    private async Task CheckPinningShotPreview()
    {
        var kind = Control<OptionButton>("AnimationKind");
        await Select(kind, 3);
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleRangedShotPresentationPlayer,
            "钉射复用正式远程播放器。");
        foreach (int result in new[] { 0, 2, 3, 4, 6, 7, 8 })
        {
            await Select(Control<OptionButton>("Result"), result);
            _preview.Seek(_preview.Playback.Duration - .3);
            string details = _preview.Board.unit_layer.GetNodeOrNull<BattleDamageCaption>("RangedShotResult")
                ?.GetNodeOrNull<Label>("Details")?.Text ?? "";
            _test.Eq(details.Contains("钉足"), result is 0 or 2 or 7, "钉射样例只在本次钉足生效时显示钉足。");
            _test.Eq(details.Contains("踉跄"), result == 8, "满级样例显示踉跄。");
            _preview.Seek(_preview.Playback.Duration);
            _test.True(_preview.Playback.Finished, "钉射样例完整结束。");
            _preview.Seek(0);
            _test.True(Target().Visible, "定位起点恢复钉射目标。");
        }
        await Select(kind, 0); _preview.Seek(0);
        _test.True(Control<OptionButton>("Result").IsItemDisabled(8), "其他动作不能选择满级钉射样例。");
    }

    private async Task CheckArmorPiercerPreview()
    {
        var kind = Control<OptionButton>("AnimationKind");
        await Select(kind, 4);
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleRangedShotPresentationPlayer,
            "破甲箭使用正式远程播放器。");
        foreach (int result in new[] { 0, 2, 3, 4, 6, 7, 9 })
        {
            await Select(Control<OptionButton>("Result"), result);
            _preview.Seek(_preview.Playback.Duration - .3);
            string details = _preview.Board.unit_layer.GetNodeOrNull<BattleDamageCaption>("RangedShotResult")
                ?.GetNodeOrNull<Label>("Details")?.Text ?? "";
            _test.Eq(details.Contains("破甲"), result is 0 or 2 or 7 or 9, "只有本次生效的破甲样例显示裂甲结果。");
            if (result is 0 or 2 or 7 or 9)
                _test.True(details.Contains(result == 9 ? "AC −4 · 100 TU" : "AC −2 · 40 TU"), "普通与满级破甲数据对应。");
            _test.False(details.Contains("钉足") || details.Contains("踉跄"), "破甲不误用控制提示。");
            _preview.Seek(_preview.Playback.Duration);
            _test.True(_preview.Playback.Finished, "破甲箭样例完成。");
            _preview.Seek(0);
            _test.True(Target().Visible, "回到起点恢复破甲箭目标。");
        }
        await Select(kind, 0); _preview.Seek(0);
        _test.True(Control<OptionButton>("Result").IsItemDisabled(9), "其他动作禁用满级破甲样例。");
    }

    private async Task CheckArcaneMissilePreview()
    {
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.ArcaneMissile);
        Control<SpinBox>("Count").Value = 6;
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleOrderedProjectilePresentationPlayer,
            "奥术飞弹选择正式逐发播放器。");
        _test.True(Control<OptionButton>("Result").IsItemDisabled((int)BattleAnimationPreviewResult.Save),
            "必中飞弹不提供豁免样例。");
        _preview.Seek(0.55); await Capture("arcane-flight");
        int count = ((BattleOrderedProjectilePresentationPlayer)_preview.Board._controller.CurrentActionPlayer).AppliedSlotCount;
        _preview.Seek(0); _preview.Seek(0.55);
        _test.Eq(((BattleOrderedProjectilePresentationPlayer)_preview.Board._controller.CurrentActionPlayer).AppliedSlotCount,
            count, "定位重建有序命中进度。");
        _preview.Seek(_preview.Playback.Duration);
        _test.True(_preview.Playback.Finished, "六发样例完整结束。");
        _test.Eq(Target().TokenHealthText().Text, "68/100", "重复目标四发按顺序累计样例伤害。");
        Control<SpinBox>("Hold").Value = 0.3;
        Control<SpinBox>("Recovery").Value = 0.2;
        await Click("Apply");
        _preview.Seek(_preview.Playback.Duration);
        _test.True(_preview.Playback.Finished, "长接触停顿和短收势组合也能完整结束。");
        _test.Eq(Target().TokenHealthText().Text, "68/100", "极端时序参数仍提交每发接触。");
        await Select(Control<OptionButton>("Result"), (int)BattleAnimationPreviewResult.Kill);
        _preview.Seek(_preview.Playback.Duration);
        _test.False(Target().Visible, "击倒后消散样例不复活目标。");
        await Select(Control<OptionButton>("Result"), 0);
        Control<SpinBox>("Hold").Value = 0.035;
        Control<SpinBox>("Recovery").Value = 0.48;
        await Click("Apply");
        await Select(Control<OptionButton>("AnimationKind"), 0);
        _preview.Seek(0);
    }

    private async Task CheckFrostCollapsePreview()
    {
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.FrostCollapse);
        Control<SpinBox>("Count").Value = 3;
        foreach (var outcome in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
            BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
        {
            await Select(Control<OptionButton>("Result"), (int)outcome);
            _preview.Seek(0);
            _test.True(_preview.Board._controller.CurrentActionPlayer is BattleFrostCollapsePresentationPlayer, "Frost preview selects the production player");
            _test.True(Target().GetNodeOrNull("FrostShell") == null, "Seeking back removes committed ice");
            _preview.Seek(_preview.Playback.Duration);
            _test.Eq(Target().GetNodeOrNull("FrostShell") != null,
                outcome is BattleAnimationPreviewResult.Damage or BattleAnimationPreviewResult.Shield, "Preview ice matches the selected result");
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0); _preview.Seek(0);
    }

    private async Task CheckSupportControlPreviews()
    {
        foreach (BattleAnimationPreviewKind kind in Enum.GetValues<BattleAnimationPreviewKind>()
            .Where(BattleAnimationPreviewSample.IsSupportControl))
        {
            await Select(Control<OptionButton>("AnimationKind"), (int)kind);
            bool pureStatus = BattleAnimationPreviewSample.IsPureStatus(kind);
            bool friendly = BattleAnimationPreviewSample.IsBeneficialSupport(kind);
            var resultChoice = Control<OptionButton>("Result");
            _test.Eq(resultChoice.IsItemDisabled((int)BattleAnimationPreviewResult.Shield), pureStatus,
                $"{kind} offers absorption samples only for damage skills");
            _test.Eq(resultChoice.IsItemDisabled((int)BattleAnimationPreviewResult.Kill), pureStatus,
                $"{kind} cannot manufacture kills from status samples");
            _test.Eq(resultChoice.IsItemDisabled((int)BattleAnimationPreviewResult.Save), friendly,
                $"{kind} offers saves only where the actual effect has them");
            Control<SpinBox>("Distance").Value = BattleAnimationPreviewSample.SupportRange(kind);
            Control<SpinBox>("Count").Value = 3;
            Control<SpinBox>("Height").Value = 2;
            foreach (BattleAnimationPreviewResult result in new[] { BattleAnimationPreviewResult.Damage,
                BattleAnimationPreviewResult.Save, BattleAnimationPreviewResult.Shield,
                BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
            {
                if (resultChoice.IsItemDisabled((int)result)) continue;
                await Select(resultChoice, (int)result);
                _preview.Seek(0);
                var player = _preview.Board._controller.CurrentActionPlayer as BattleOrganicBurstPresentationPlayer;
                _test.True(player != null, $"{kind} uses its production material player");
                if (player == null) continue;
                _test.True(player.UsesMaterialShader, $"{kind} loads its authored material");
                var sample = BattleAnimationPreviewSample.Create(new(kind, result, "battle.unit.player.mage",
                    BattleFacing.East, 3, 2, 3));
                var fact = (BattleGroundImpactPresentation)sample.Action;
                _test.True(fact.Targets.All(hit => !hit.HasAttackRoll), $"{kind} does not invent attack rolls");
                if (pureStatus)
                    _test.True(fact.Targets.All(hit => hit.Damage == 0 && hit.ShieldAbsorbed == 0
                        && hit.DamagePresentation.Components.Count == 0), $"{kind} sample has no invented damage");
                if (friendly)
                    _test.True(fact.Targets.All(hit => hit.TargetBefore.FactionId == fact.SourceBefore.FactionId),
                        $"{kind} sample targets friendlies");
                _preview.Seek(_preview.Playback.Duration);
                _test.True(_preview.Playback.Finished, $"{kind} forward seek completes cleanup");
                _preview.Seek(0);
                _test.False(_preview.Board._controller.CurrentActionPlayer.ImpactApplied,
                    $"{kind} backward seek recreates the pre-contact state");
                _preview.Seek(_preview.Playback.Duration * .70);
                await Capture($"{kind}-{result}");
            }
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0);
        _preview.Seek(0);
    }

    private async Task CheckNewSkillAnimationPreviews()
    {
        foreach (var kind in new[] { BattleAnimationPreviewKind.FarHorizon,
            BattleAnimationPreviewKind.CometDrop, BattleAnimationPreviewKind.HailStorm,
            BattleAnimationPreviewKind.CrystalPike, BattleAnimationPreviewKind.GravitySink, BattleAnimationPreviewKind.StormCall,
            BattleAnimationPreviewKind.ObsidianShards, BattleAnimationPreviewKind.RimeBurst, BattleAnimationPreviewKind.Sandstorm,
            BattleAnimationPreviewKind.ArcaneCataclysm, BattleAnimationPreviewKind.GraveMist, BattleAnimationPreviewKind.TempestRing,
            BattleAnimationPreviewKind.SunflareBomb, BattleAnimationPreviewKind.TerraPulse, BattleAnimationPreviewKind.Thunderclap, BattleAnimationPreviewKind.BallLightning, BattleAnimationPreviewKind.Whiteout, BattleAnimationPreviewKind.GlitterDust, BattleAnimationPreviewKind.ApocalypseWord, BattleAnimationPreviewKind.HallucinatoryField, BattleAnimationPreviewKind.LivingMeteor, BattleAnimationPreviewKind.Quicksand, BattleAnimationPreviewKind.SilenceOrb, BattleAnimationPreviewKind.Skybreaker, BattleAnimationPreviewKind.StarfallGate, BattleAnimationPreviewKind.StaticField, BattleAnimationPreviewKind.StormNexus, BattleAnimationPreviewKind.WitherField })
        {
            bool organic = kind is BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.LivingMeteor or BattleAnimationPreviewKind.Quicksand or BattleAnimationPreviewKind.SilenceOrb or BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StarfallGate or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus or BattleAnimationPreviewKind.WitherField;
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_TEN_ONLY") == "1" && !organic) continue;
            bool coloredTrio = kind is BattleAnimationPreviewKind.BallLightning or BattleAnimationPreviewKind.Whiteout or BattleAnimationPreviewKind.GlitterDust or BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.LivingMeteor or BattleAnimationPreviewKind.Quicksand or BattleAnimationPreviewKind.SilenceOrb or BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StarfallGate or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus or BattleAnimationPreviewKind.WitherField;
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_COLORED_TRIO_ONLY") == "1" && !coloredTrio) continue;
            bool normalizedTrio = kind is BattleAnimationPreviewKind.SunflareBomb
                or BattleAnimationPreviewKind.TerraPulse or BattleAnimationPreviewKind.Thunderclap;
            if (System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_NORMALIZED_TRIO_ONLY") == "1"
                && !normalizedTrio) continue;
            await Select(Control<OptionButton>("AnimationKind"), (int)kind);
            Control<SpinBox>("Distance").Value = kind == BattleAnimationPreviewKind.FarHorizon ? 7 : 5;
            Control<SpinBox>("Count").Value = 3;
            Control<SpinBox>("Height").Value = 2;
            bool groundArea = kind is BattleAnimationPreviewKind.CrystalPike
                or BattleAnimationPreviewKind.GravitySink or BattleAnimationPreviewKind.StormCall
                or BattleAnimationPreviewKind.ObsidianShards or BattleAnimationPreviewKind.RimeBurst or BattleAnimationPreviewKind.Sandstorm or BattleAnimationPreviewKind.ArcaneCataclysm or BattleAnimationPreviewKind.GraveMist or BattleAnimationPreviewKind.TempestRing
                or BattleAnimationPreviewKind.SunflareBomb or BattleAnimationPreviewKind.TerraPulse or BattleAnimationPreviewKind.Thunderclap or BattleAnimationPreviewKind.BallLightning or BattleAnimationPreviewKind.Whiteout or BattleAnimationPreviewKind.GlitterDust or BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.LivingMeteor or BattleAnimationPreviewKind.Quicksand or BattleAnimationPreviewKind.SilenceOrb or BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StarfallGate or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus or BattleAnimationPreviewKind.WitherField;
            var results = groundArea
                ? new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
                    BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill,
                    BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle }
                : new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Shield,
                    BattleAnimationPreviewResult.Blocked };
            foreach (var result in results)
            {
                await Select(Control<OptionButton>("Result"), (int)result);
                _preview.Seek(0);
                bool correctPlayer = kind switch
                {
                    BattleAnimationPreviewKind.FarHorizon => _preview.Board._controller.CurrentActionPlayer is BattleRangedShotPresentationPlayer,
                    BattleAnimationPreviewKind.CometDrop => _preview.Board._controller.CurrentActionPlayer is BattleMeteorFallPresentationPlayer,
                    BattleAnimationPreviewKind.HailStorm => _preview.Board._controller.CurrentActionPlayer is BattleHailStormPresentationPlayer,
                    BattleAnimationPreviewKind.CrystalPike => _preview.Board._controller.CurrentActionPlayer is BattleCrystalPikePresentationPlayer,
                    BattleAnimationPreviewKind.GravitySink => _preview.Board._controller.CurrentActionPlayer is BattleGravitySinkPresentationPlayer,
                    BattleAnimationPreviewKind.ObsidianShards => _preview.Board._controller.CurrentActionPlayer is BattleObsidianShardsPresentationPlayer,
                    BattleAnimationPreviewKind.RimeBurst => _preview.Board._controller.CurrentActionPlayer is BattleRimeBurstPresentationPlayer,
                    BattleAnimationPreviewKind.ArcaneCataclysm => _preview.Board._controller.CurrentActionPlayer is BattleArcaneCataclysmPresentationPlayer,
                    BattleAnimationPreviewKind.GraveMist => _preview.Board._controller.CurrentActionPlayer is BattleGraveMistPresentationPlayer,
                    BattleAnimationPreviewKind.TempestRing => _preview.Board._controller.CurrentActionPlayer is BattleTempestRingPresentationPlayer,
                    BattleAnimationPreviewKind.SunflareBomb => _preview.Board._controller.CurrentActionPlayer is BattleSunflareBombPresentationPlayer,
                    BattleAnimationPreviewKind.TerraPulse => _preview.Board._controller.CurrentActionPlayer is BattleTerraPulsePresentationPlayer,
                    BattleAnimationPreviewKind.Thunderclap => _preview.Board._controller.CurrentActionPlayer is BattleThunderclapPresentationPlayer,
                    BattleAnimationPreviewKind.BallLightning => _preview.Board._controller.CurrentActionPlayer is BattleBallLightningPresentationPlayer,
                    BattleAnimationPreviewKind.Whiteout => _preview.Board._controller.CurrentActionPlayer is BattleWhiteoutPresentationPlayer,
                    BattleAnimationPreviewKind.GlitterDust => _preview.Board._controller.CurrentActionPlayer is BattleGlitterDustPresentationPlayer,
                    BattleAnimationPreviewKind.Sandstorm => _preview.Board._controller.CurrentActionPlayer is BattleSandstormPresentationPlayer,
                    BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.HallucinatoryField or BattleAnimationPreviewKind.LivingMeteor or BattleAnimationPreviewKind.Quicksand or BattleAnimationPreviewKind.SilenceOrb or BattleAnimationPreviewKind.Skybreaker or BattleAnimationPreviewKind.StarfallGate or BattleAnimationPreviewKind.StaticField or BattleAnimationPreviewKind.StormNexus or BattleAnimationPreviewKind.WitherField => _preview.Board._controller.CurrentActionPlayer is BattleOrganicBurstPresentationPlayer,
                    _ => _preview.Board._controller.CurrentActionPlayer is BattleStormCallPresentationPlayer,
                };
                _test.True(correctPlayer, $"{kind} preview uses its production player.");
                double? nativeDuration = _preview.Board._controller.CurrentActionPlayer switch
                {
                    BattleThunderclapPresentationPlayer thunderclap => thunderclap.DurationSeconds,
                    BattleOrganicBurstPresentationPlayer organicPlayer => organicPlayer.DurationSeconds,
                    _ => null,
                };
                if (nativeDuration is double clipDuration)
                {
                    // Interrupted clips may be shorter than half a second. The tool
                    // must cover the actual player and allow only a small clock margin.
                    _test.True(_preview.Playback.Duration >= clipDuration
                        && _preview.Playback.Duration <= clipDuration + .05,
                        $"{kind}/{result} exposes its full playback duration: native={clipDuration:F6}, preview={_preview.Playback.Duration:F6}.");
                }
                else
                    _test.True(_preview.Playback.Duration > .5, $"{kind}/{result} exposes its full playback duration.");
                _preview.Seek(_preview.Playback.Duration);
                _test.True(_preview.Playback.Finished, $"{kind} forward seek reaches cleanup.");
                _preview.Seek(0);
                _test.True(!_preview.Playback.Finished && !_preview.Board._controller.CurrentActionPlayer.ImpactApplied,
                    $"{kind} backward seek recreates the pre-contact state.");
                _preview.Seek(_preview.Playback.Duration * .75);
                await Capture($"{kind}-{result}");
            }
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0);
        _preview.Seek(0);
    }

    private async Task CheckBurningHandsPreview()
    {
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.BurningHands);
        Control<SpinBox>("Count").Value = 3;
        for (int direction = 0; direction < 4; direction++)
        {
            await Select(Control<OptionButton>("Facing"), direction);
            foreach (var result in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
                BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
            {
                await Select(Control<OptionButton>("Result"), (int)result);
                _preview.Seek(0);
                var player = _preview.Board._controller.CurrentActionPlayer as BattleFlameConePresentationPlayer;
                _test.True(player != null, "Flame preview uses the production cone player.");
                if (player == null) continue;
                _test.Eq(player.CastFacing, (BattleFacing)direction, "Flame preview keeps each cast direction.");
                _test.Eq(player.VisualCellCoords.Count,
                    result is BattleAnimationPreviewResult.Blocked or BattleAnimationPreviewResult.Fizzle ? 0 : 9,
                    "Flame preview uses the wide nine-cell cone fixture.");
                double contact = player.ContactTime;
                _preview.Seek(result == BattleAnimationPreviewResult.Fizzle
                    ? Math.Max(0, player.DurationSeconds - BattleAnimationPreviewPlayback.StepSeconds * 2)
                    : contact + BattleAnimationPreviewPlayback.StepSeconds * 2);
                player = _preview.Board._controller.CurrentActionPlayer as BattleFlameConePresentationPlayer;
                _test.True(player != null && player.ImpactApplied == (result != BattleAnimationPreviewResult.Fizzle),
                    "Only released flame facts reach contact.");
                _preview.Seek(_preview.Playback.Duration);
                _test.True(_preview.Playback.Finished, "Flame preview completes and clears its player.");
                _preview.Seek(0);
                _test.True(_preview.Board._controller.CurrentActionPlayer is BattleFlameConePresentationPlayer,
                    "Backward seek rebuilds flame playback.");
            }
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0);
        _preview.Seek(0);
    }

    private async Task CheckFrostConePreview()
    {
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.FrostCone);
        Control<SpinBox>("Count").Value = 3;
        var outcomes = new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
            BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill,
            BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle };
        for (int direction = 0; direction < 4; direction++)
        {
            await Select(Control<OptionButton>("Facing"), direction);
            foreach (var outcome in outcomes)
            {
                await Select(Control<OptionButton>("Result"), (int)outcome);
                _preview.Seek(0);
                _test.True(_preview.Board._controller.CurrentActionPlayer is BattleFrostConePresentationPlayer,
                    "Frost cone preview selects the production player.");
                var player = (BattleFrostConePresentationPlayer)_preview.Board._controller.CurrentActionPlayer;
                _test.Eq(player.CastFacing, (BattleFacing)direction, "Frost cone preserves each authored direction.");
                _test.Eq(player.VisualCellCoords.Count > 0,
                    outcome is not (BattleAnimationPreviewResult.Blocked or BattleAnimationPreviewResult.Fizzle),
                    "Released cone previews expose authored fan cells; blocked/fizzle has no released cells.");
                double contactProbe = outcome == BattleAnimationPreviewResult.Fizzle
                    ? Math.Max(0, player.DurationSeconds - BattleAnimationPreviewPlayback.StepSeconds * 2)
                    : player.ContactTime + BattleAnimationPreviewPlayback.StepSeconds * 2;
                _preview.Seek(contactProbe);
                player = (BattleFrostConePresentationPlayer)_preview.Board._controller.CurrentActionPlayer;
                _test.True(player.ImpactApplied == (outcome is not BattleAnimationPreviewResult.Fizzle),
                    "Cone contact follows the selected released/fizzle result.");
                _preview.Seek(_preview.Playback.Duration);
                _test.True(_preview.Playback.Finished, "Frost cone preview completes for every result.");
                _preview.Seek(0);
                player = (BattleFrostConePresentationPlayer)_preview.Board._controller.CurrentActionPlayer;
                _test.True(player != null, "Seeking back rebuilds the production cone player.");
                _test.False(_preview.Playback.Finished, "Seeking back resumes a clean cone timeline.");
                var frostNodes = _preview.Board.FindChildren("*", "", true, false)
                    .Where(node => node.Name.ToString().StartsWith("FrostCone", StringComparison.Ordinal)).ToArray();
                _test.Eq(frostNodes.Count(node => node.Name.ToString().StartsWith("FrostConeFocus", StringComparison.Ordinal)), 1,
                    "Seeking back leaves one current cone focus.");
                _test.Eq(frostNodes.Count(node => node.Name.ToString().StartsWith("FrostConeCell", StringComparison.Ordinal)),
                    player.VisualCellCoords.Count, "Seeking back recreates exactly the current cone cells.");
            }
        }
        await Select(Control<OptionButton>("Facing"), (int)BattleFacing.West);
        await Select(Control<OptionButton>("Result"), (int)BattleAnimationPreviewResult.Damage);
        _preview.Seek(0.3); await Capture("frost_cone_west_charge");
        _preview.Seek(0.6); await Capture("frost_cone_west_flight");
        _preview.Seek(0.8); await Capture("frost_cone_west_impact");
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0); _preview.Seek(0);
    }

    private async Task CheckSaintBladeComboPreview()
    {
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.SaintBladeCombo);
        Control<SpinBox>("Count").Value = 3;
        foreach (var outcome in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Shield,
            BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Miss, BattleAnimationPreviewResult.Critical,
            BattleAnimationPreviewResult.Blocked })
        {
            await Select(Control<OptionButton>("Result"), (int)outcome);
            _preview.Replay(); _preview.Seek(0);
            var player = _preview.Board._controller.CurrentActionPlayer as BattleRepeatAttackPresentationPlayer;
            _test.True(player != null, "圣剑连斩预览使用正式逐段播放器。");
            _preview.Seek(_preview.Playback.Duration);
            _test.True(_preview.Playback.Finished, "所有连斩结果都可定位至完整收势。");
            _test.True(!_preview.Board._controller.IsPresentationPlaying, "完成后释放播放门控。");
            _preview.Seek(0);
            _test.True(Target().Visible, "倒退定位恢复接触前目标，包括击倒样例。");
            _test.Eq((_preview.Board._controller.CurrentActionPlayer as BattleRepeatAttackPresentationPlayer)?.AppliedRepeatStageCount,
                0, "倒退定位清除已播放段数。");
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0); _preview.Seek(0);
    }

    private async Task CheckBansheePreview()
    {
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.BansheeWail);
        Control<SpinBox>("Count").Value = 3;
        foreach (var outcome in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Save,
            BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill, BattleAnimationPreviewResult.Blocked, BattleAnimationPreviewResult.Fizzle })
        {
            await Select(Control<OptionButton>("Result"), (int)outcome);
            _preview.Seek(0);
            _test.True(_preview.Board._controller.CurrentActionPlayer is BattleRadialWavePresentationPlayer, "Radial preview selects the production player");
            _test.True(Target().GetNodeOrNull("FearWisps") == null, "Seeking back removes committed fear");
            _preview.Seek(_preview.Playback.Duration);
            _test.Eq(Target().GetNodeOrNull("FearWisps") != null,
                outcome is BattleAnimationPreviewResult.Damage or BattleAnimationPreviewResult.Shield, "Preview fear matches the selected result");
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0); _preview.Seek(0);
    }

    private async Task CheckArcaneOrbitPreview()
    {
        BattleOrbitVisual Visual() => _preview.Board.unit_layer.GetNodeOrNull<BattleOrbitVisual>("preview_caster/OrbitVisual");
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.ArcaneOrbit);
        Control<SpinBox>("Count").Value = 4;
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleOrbitFormationPresentationPlayer,
            "召唤预览复用正式播放器。");
        _preview.Seek(0.6);
        _test.Eq(Visual()?.Count ?? 0, 4, "结珠后显示四珠。");
        float phase = Visual().Phase;
        await _wait.FramesAsync(5);
        _test.Eq(Visual().Phase, phase, "暂停也停止常驻轨道时钟。");
        _preview.Seek(0); _preview.Seek(0.6);
        _test.Eq(Visual().Phase, phase, "倒退重建相同轨道相位。");
        _preview.Seek(_preview.Playback.Duration);
        _test.True(_preview.Playback.Finished, "召唤样例完整结束。");
        await Select(Control<OptionButton>("AnimationKind"), (int)BattleAnimationPreviewKind.ArcaneOrbitReaction);
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleOrbitReactionPresentationPlayer,
            "反击预览复用正式播放器。");
        foreach (var result in new[] { BattleAnimationPreviewResult.Damage, BattleAnimationPreviewResult.Miss,
            BattleAnimationPreviewResult.Shield, BattleAnimationPreviewResult.Kill })
        {
            await Select(Control<OptionButton>("Result"), (int)result);
            _preview.Seek(_preview.Playback.Duration);
            _test.True(_preview.Playback.Finished, "反击每个结果完整结束。");
            _test.Eq(Visual()?.Count ?? 0, 3, "每个结果均消耗一珠。");
            _test.Eq(Target().TokenHealthText().Text, result switch
                { BattleAnimationPreviewResult.Damage => "70/100", BattleAnimationPreviewResult.Kill => "0/100", _ => "100/100" },
                "伤害、护盾、落空和死亡投影正确。");
        }
        await Select(Control<OptionButton>("Result"), 0);
        await Select(Control<OptionButton>("AnimationKind"), 0); _preview.Seek(0);
    }

    private async Task CheckFileRoundTrip()
    {
        _file = Path.Combine(ProjectSettings.GlobalizePath("user://"), $"animation-preview-{Guid.NewGuid():N}.json");
        Control<LineEdit>("ProfilePath").Text = _file;
        await Click("Save");
        _test.True(File.Exists(_file), "参数保存按钮写出选定文件。");
        var saved = BattleAnimationProfiles.Parse(File.ReadAllText(_file));
        _test.True(Math.Abs(saved.Fireball.ChargeSeconds - 0.8) < 0.00001, "火球编辑值被保存。");
        _test.True(Math.Abs(saved.ChainLightning.ChargeSeconds - 0.6) < 0.00001, "切换动作保留并保存另一套编辑值。");
        _test.True(saved.Variants.ContainsKey("authoring_copy"), "新建预设随参数文件保存。");
        _test.Eq(saved.Variants["authoring_copy"].Assets.Sounds[BattleAnimationSound.Charge],
            "battle.animation.chain_lightning_charge", "替换的素材引用随预设保存。");
        File.WriteAllText(_file, (saved with { Fireball = saved.Fireball with { ChargeSeconds = 0.4 } }).ToJson());
        await Click("Reload");
        _test.Eq(_preview.Profiles.Fireball.ChargeSeconds, 0.4, "无需重新编译即可加载文件变更。");
        var accepted = _preview.Profiles;
        File.WriteAllText(_file, "{}");
        await Click("Reload");
        _test.Eq(_preview.Profiles, accepted, "非法重载保留上一份有效配置。");
        _test.True(_preview.StatusText.StartsWith("未应用："), "非法重载给出可见错误。");
        _preview.Seek(0);
    }

    private async Task CheckTemplatePresets()
    {
        var presets = Control<OptionButton>("Preset");
        int orb = Enumerable.Range(0, presets.ItemCount).Single(index => presets.GetItemText(index) == "searing_orb");
        await Select(presets, orb);
        _test.True(_preview.Board._controller.CurrentActionPlayer is BattleFireballPresentationPlayer,
            "第二个投射爆发预设复用同一个正式播放器。");
        _preview.Seek(0.1); await Capture("searing-orb-charge");
        _preview.Seek(0.2);
        _test.Eq(_preview.Playback.Stage, BattleActionPresentationStage.Strike, "新预设采用自己更短的起手节奏。");
        await Capture("searing-orb-flight");
        double contact = ((BattleFireballPresentationPlayer)_preview.Board._controller.CurrentActionPlayer).ContactTime;
        _preview.Seek(contact + 0.025); await Capture("searing-orb-contact");
        var original = _preview.Profiles.Variants["searing_orb"];
        Control<LineEdit>("NewPresetId").Text = "authoring_copy";
        await Click("DuplicatePreset");
        _test.True(_preview.Profiles.Variants.ContainsKey("authoring_copy"), "通过界面创建命名预设。");
        Control<SpinBox>("Scale").Value = 0.45;
        Control<LineEdit>("SoundAsset").Text = "battle.animation.chain_lightning_charge";
        await Click("Apply");
        _test.Eq(_preview.Profiles.Variants["searing_orb"].EffectScale, original.EffectScale, "修改副本不会污染原预设的尺寸。");
        _test.Eq(_preview.Profiles.Variants["searing_orb"].Assets.Sounds[BattleAnimationSound.Charge],
            original.Assets.Sounds[BattleAnimationSound.Charge], "修改副本不会污染原预设的素材。");
        _test.True(Math.Abs(_preview.Profiles.Variants["authoring_copy"].EffectScale - 0.45) < 0.00001,
            "新预设独立保存尺寸。");
        if (DisplayServer.GetName() != "headless")
            _test.True(_preview.Board.FindChildren("*", "AudioStreamPlayer", true, false).OfType<AudioStreamPlayer>()
                .Any(audio => audio.Stream?.ResourcePath.EndsWith("chain_lightning/charge.wav") == true),
                "原生播放器实际借用替换后的音效素材。");
        var accepted = _preview.Profiles;
        Control<LineEdit>("AtlasAsset").Text = "battle.animation.missing_atlas";
        await Click("Apply");
        _test.Eq(_preview.Profiles, accepted, "非法素材引用不能替换合法预设。");
        _test.True(_preview.StatusText.StartsWith("未应用："), "非法素材引用在预览中报错。");
        Control<LineEdit>("AtlasAsset").Text = original.Assets.Atlas;
        await Select(presets, 0);
        _preview.Seek(0);
    }

    private T Control<T>(string name) where T : Control => _preview.FindChild(name, true, false) as T
        ?? throw new InvalidOperationException("Missing preview control: " + name);

    private async Task Click(string name)
    {
        var control = Control<Control>(name);
        var scroll = _preview.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().First();
        if (scroll.IsAncestorOf(control)) { scroll.EnsureControlVisible(control); await _wait.FramesAsync(2); }
        await _input.ClickAsync(control);
    }

    private async Task Select(OptionButton choice, int index)
    {
        if (choice.Selected == index) return;
        var scroll = _preview.FindChildren("*", "ScrollContainer", true, false).OfType<ScrollContainer>().First();
        scroll.EnsureControlVisible(choice); await _wait.FramesAsync(2);
        // Open the native popup through keyboard focus. A mouse release pushed
        // to the root viewport after the popup opens can close its new window
        // before the first selection event reaches it.
        choice.GrabFocus();
        await _input.TapKeyAsync(Key.Space);
        var popup = choice.GetPopup();
        _test.True(popup.Visible, "选项按钮打开原生菜单。");
        for (int i = 0; i < choice.ItemCount * 2 && popup.GetFocusedItem() != index; i++)
            await PopupKey(popup, popup.GetFocusedItem() > index ? Key.Up : Key.Down);
        await PopupKey(popup, Key.Enter);
        _test.Eq(choice.Selected, index, "键盘选择传入预览控件。");
    }

    private async Task PopupKey(PopupMenu popup, Key key)
    {
        using var press = new InputEventKey { Keycode = key, Pressed = true, WindowId = popup.GetWindowId() };
        Input.ParseInputEvent(press);
        await _wait.NextFrameAsync();
        using var release = new InputEventKey { Keycode = key, Pressed = false, WindowId = popup.GetWindowId() };
        Input.ParseInputEvent(release);
        await _wait.NextFrameAsync();
    }

    private Node2D Target() => _preview.Board.unit_layer.GetNode<Node2D>("preview_target_0");

    private async Task Capture(string name)
    {
        string directory = System.Environment.GetEnvironmentVariable("MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        await _wait.FramesAsync(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        _test.Eq(image.SavePng(Path.Combine(directory, name + ".png")), Error.Ok, "保存原生预览画面。");
    }
}
