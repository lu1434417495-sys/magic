using System;
using System.Collections.Generic;
using System.IO;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class BattleAnimationPreview : Control, IApplicationShutdownParticipant
{
    private readonly Dictionary<string, SpinBox> _numbers = new();
    private BattleBoard2D _board;
    private SubViewport _viewport;
    private SubViewportContainer _canvas;
    private BattleAnimationPreviewPlayback _playback;
    private BattleAnimationProfiles _profiles;
    private OptionButton _kind, _result, _appearance, _facing, _coverage, _speed, _preset, _sound;
    private CheckButton _loop, _mute;
    private Button _play;
    private HSlider _timeline;
    private ColorPickerButton _tint;
    private LineEdit _path;
    private LineEdit _newPresetId, _atlasId, _soundAsset;
    private string _profileId = "fireball";
    private BattleAnimationSound _editorSound;
    private Label _status, _clock;
    private BattleAnimationPreviewKind _editorKind;
    private BattleAnimationPreviewSettings _framingSettings;
    private bool _updating, _running, _closed;
    private double _pendingTime, _loopWait;
    private ApplicationLifetimeCoordinator _coordinator;

    internal BattleAnimationPreviewPlayback Playback => _playback;
    internal BattleBoard2D Board => _board;
    internal BattleAnimationProfiles Profiles => _profiles;
    internal bool Running => _running;
    internal string StatusText => _status.Text;
    string IApplicationShutdownParticipant.ShutdownParticipantId => $"animation-preview:{GetInstanceId()}";
    ApplicationShutdownParticipantStage IApplicationShutdownParticipant.ShutdownStage => ApplicationShutdownParticipantStage.Runtime;
    int IApplicationShutdownParticipant.ShutdownOrder => 0;
    ValueTask IApplicationShutdownParticipant.CloseForApplicationShutdownAsync(ShutdownReport report)
    {
        Close();
        return ValueTask.CompletedTask;
    }

    public override void _Ready()
    {
        _coordinator = GetNode<ApplicationLifetimeCoordinator>("/root/ApplicationLifetimeCoordinator");
        _coordinator.RegisterParticipant(this);
        BuildInterface();
        _playback = new(_board);
        try
        {
            _profiles = BattleAnimationProfiles.Load(BattleAnimationProfiles.DefaultPath);
            _profiles.ValidateAssets();
            RefreshPresets();
            ReadProfile();
            Replay();
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void BuildInterface()
    {
        var background = new ColorRect { Color = BattleUiTheme.PANEL_BG_DEEP(), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(background); background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var margin = new MarginContainer(); AddChild(margin); margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 18);
        var root = new VBoxContainer(); root.AddThemeConstantOverride("separation", 12); margin.AddChild(root);
        var heading = new HBoxContainer(); root.AddChild(heading);
        var title = Text("动画预览", 25); title.SizeFlagsHorizontal = SizeFlags.ExpandFill; heading.AddChild(title);
        AddButton(heading, "Screenshot", "保存截图", () => _ = SaveScreenshotAsync());
        AddButton(heading, "Exit", "退出", () => _coordinator.RequestExit());
        root.AddChild(Text("制作样例 · 正式棋盘与播放器 · 中键拖动 / 滚轮缩放", 15));
        var body = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 18); root.AddChild(body);
        var scroll = new ScrollContainer { CustomMinimumSize = new(338, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        body.AddChild(scroll);
        var form = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        form.AddThemeConstantOverride("separation", 9); scroll.AddChild(form);
        _kind = Choice(form, "AnimationKind", "动作", new[] { "火球", "连锁雷电", "精准射击", "钉射", "破甲箭", "奥术飞弹", "轨道法珠·召唤", "轨道法珠·反击", "斗气斩", "苍龙贯日", "力场矛", "绝零坍缩", "女妖哀嚎", "寒冰锥", "焚掌喷流", "圣剑连斩", "箭雨", "天际远射", "焰星坠", "冰雹阵", "晶簇突刺", "重压塌陷", "唤雷术", "黑曜石碎群", "冻雾爆", "沙暴术", "奥能崩解", "墓雾", "风暴环", "日耀焚弹", "地脉脉冲", "雷暴震响", "球形闪电", "暴雪迷界", "炫尘术", "终焉言灵", "蜃景场", "活化陨核", "流沙陷区", "寂声法球", "天穹裂雷", "星门陨落", "静电场", "暴风核心", "枯朽领域", "霜爆回响", "驱散波", "永冻地面", "奥术圣域", "法泉术", "群体催眠", "禁魔区", "沉眠粉雾", "咒能图腾", "法术结界", "电网术", "地裂线", "炎枪术", "冰棱穿刺", "相位射线", "魂锁术", "乱心波", "棱镜喷射", "灼流波", "雪幕致盲", "炽柱爆发", "泥潮术", "凤焰弧", "等离子光束", "岩刺术", "惊雷贯枪", "虚蚀尖刺", "灰烬雷", "符印陷阱", "蚀法孢子", "烬痕烙印", "冥火术", "巨岩投射", "余烬飞弹", "导电印记", "寒锁术", "地脉束缚", "以太牵引", "惊惧耳语", "冰牢术", "衰弱诅咒", "冰枪术", "法涌爆裂", "记忆针刺", "棱镜碎反", "幻刃诱杀", "暗蚀飞弹", "碎晶枪", "电矛术", "裂咒术", "骨寒术", "生命虹吸", "幻牢术", "束缚印", "灵魂囚笼", "缓时术", "奥术炮台", "晶盾守卫", "余烬灵", "霜灵" });
        _preset = Choice(form, "Preset", "动画预设", Array.Empty<string>());
        _result = Choice(form, "Result", "结果样例", new[] { "标准伤害", "豁免成功", "护盾吸收", "击倒", "屏障阻断", "施放失败", "未命中", "暴击", "满级踉跄", "满级破甲" });
        _appearance = Choice(form, "Appearance", "施法者外观", new[] { "战士", "法师", "弓箭手", "枪兵", "盾战士", "术士", "刺客", "狂战士", "骑士", "巨剑战士" });
        _appearance.Select(1);
        _facing = Choice(form, "Facing", "方向", new[] { "右前", "左前", "左后", "右后" });
        Number(form, "Distance", "距离 / 格", 1, 6, 1, 3);
        Number(form, "Height", "目标地形高度", -1, 4, 1, 0);
        Number(form, "Count", "目标数 / 段数", 1, 6, 1, 4);
        _coverage = Choice(form, "ArrowRainCoverage", "箭雨覆盖样例", new[] { "低级 4 格", "高级完整范围" });
        form.AddChild(new HSeparator());
        form.AddChild(Text("表现参数", 20));
        Number(form, "Charge", "聚集 / 秒", 0.08, 2, 0.01);
        Number(form, "Flight", "飞行时长倍率", 0.5, 3, 0.01);
        Number(form, "Recovery", "收势 / 秒", 0.2, 3, 0.01);
        Number(form, "Hold", "接触停顿 / 秒", 0, 0.3, 0.01);
        Number(form, "Scale", "特效大小倍率", 0.25, 2, 0.01);
        Number(form, "Shake", "震动倍率", 0, 3, 0.1);
        Number(form, "Volume", "音量增益 / dB", -40, 6, 1);
        var tintRow = Row(form, "特效乘色");
        _tint = new ColorPickerButton { Name = "Tint", EditAlpha = false, CustomMinimumSize = new(120, 32) }; tintRow.AddChild(_tint);
        _atlasId = new LineEdit { Name = "AtlasAsset", PlaceholderText = "图集 asset_id" }; form.AddChild(_atlasId);
        _sound = Choice(form, "SoundCue", "音效槽", Array.Empty<string>());
        _soundAsset = new LineEdit { Name = "SoundAsset", PlaceholderText = "音效 asset_id" }; form.AddChild(_soundAsset);
        AddButton(form, "Apply", "应用参数并重播", Replay);
        _newPresetId = new LineEdit { Name = "NewPresetId", PlaceholderText = "新预设名称，例如 golden_orb" }; form.AddChild(_newPresetId);
        AddButton(form, "DuplicatePreset", "复制为新预设", DuplicatePreset);
        form.AddChild(new HSeparator());
        form.AddChild(Text("参数文件", 18));
        _path = new LineEdit { Name = "ProfilePath", Text = BattleAnimationProfiles.DefaultPath,
            TooltipText = BattleAnimationProfiles.DefaultPath, CustomMinimumSize = new(300, 0) }; form.AddChild(_path);
        var files = new HBoxContainer(); form.AddChild(files);
        AddButton(files, "Reload", "重新加载", ReloadProfiles);
        AddButton(files, "Save", "保存参数", SaveProfiles);
        var hint = Text("保存到默认路径会用于之后启动的游戏。\n可改为 user:// 路径保存试验版本。", 13);
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart; form.AddChild(hint);

        var stage = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; body.AddChild(stage);
        _canvas = new SubViewportContainer { Name = "PreviewCanvas", Stretch = true,
            SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new(360, 220) };
        stage.AddChild(_canvas);
        _viewport = new SubViewport { Name = "PreviewViewport", Disable3D = true, GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always, HandleInputLocally = false };
        _canvas.AddChild(_viewport);
        _board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>("res://scenes/ui/battle_board_2d.tscn")
            .Instantiate<BattleBoard2D>();
        _viewport.AddChild(_board);
        _board.MinimumCameraZoom = 0.35f;
        _canvas.Resized += ResizeBoard;
        _canvas.GuiInput += CanvasInput;
        ResizeBoard();
        _clock = Text("准备播放", 17); stage.AddChild(_clock);
        _timeline = new HSlider { Name = "Timeline", MinValue = 0, MaxValue = 3, Step = 1.0 / 120 };
        stage.AddChild(_timeline);
        _timeline.ValueChanged += seconds =>
        {
            if (_updating || _playback == null) return;
            SetRunning(false); _playback.Seek(seconds); UpdateClock();
        };
        var transport = new HBoxContainer(); stage.AddChild(transport);
        _play = AddButton(transport, "PlayPause", "暂停", () =>
        {
            if (_playback == null) return;
            if (_playback.Finished) Replay(); else SetRunning(!_running);
        });
        AddButton(transport, "Restart", "回到起点", () => Seek(0));
        AddButton(transport, "Step", "逐帧", () =>
        {
            if (_playback == null) return;
            SetRunning(false); _playback.SetAudio(true, true);
            _playback.AdvanceFrame(); _playback.AdvanceFrame(); UpdateClock();
        });
        AddButton(transport, "Frame", "适配画面", () => _playback?.FrameView());
        _speed = new OptionButton { Name = "Speed" };
        foreach (string speed in new[] { "0.25×", "0.5×", "1×", "2×" }) _speed.AddItem(speed);
        _speed.Select(2); transport.AddChild(_speed);
        _loop = new CheckButton { Name = "Loop", Text = "循环" }; transport.AddChild(_loop);
        _mute = new CheckButton { Name = "Mute", Text = "静音" }; transport.AddChild(_mute);
        _mute.Toggled += _ => _playback?.SetAudio(_mute.ButtonPressed, !_running);
        _status = Text("", 14); _status.AutowrapMode = TextServer.AutowrapMode.WordSmart; root.AddChild(_status);

        _kind.ItemSelected += _ =>
        {
            if (_profiles == null) return;
            try
            {
                StoreProfile(); _editorKind = (BattleAnimationPreviewKind)_kind.Selected;
                _profileId = _editorKind switch { BattleAnimationPreviewKind.Fireball => "fireball",
                    BattleAnimationPreviewKind.ChainLightning => "chain_lightning",
                    BattleAnimationPreviewKind.ArcaneMissile => "arcane_missile",
                    BattleAnimationPreviewKind.EnergySlash => "aura_slash",
                    BattleAnimationPreviewKind.SaintBladeCombo => "saint_blade_combo",
                    BattleAnimationPreviewKind.AzureDragon => "azure_dragon",
                    BattleAnimationPreviewKind.ForceLance => "force_lance",
                    BattleAnimationPreviewKind.FrostCollapse => "absolute_zero",
                    BattleAnimationPreviewKind.BansheeWail => "banshee_wail",
                    BattleAnimationPreviewKind.FrostCone => "frost_cone",
                    BattleAnimationPreviewKind.BurningHands => "burning_hands",
                    BattleAnimationPreviewKind.ArrowRain => "arrow_rain",
                    BattleAnimationPreviewKind.FarHorizon => "far_horizon",
                    BattleAnimationPreviewKind.CometDrop => "comet_drop",
                    BattleAnimationPreviewKind.HailStorm => "hail_storm",
                    BattleAnimationPreviewKind.CrystalPike => "crystal_pike",
                    BattleAnimationPreviewKind.GravitySink => "gravity_sink",
                    BattleAnimationPreviewKind.StormCall => "storm_call",
                    BattleAnimationPreviewKind.ObsidianShards => "obsidian_shards",
                    BattleAnimationPreviewKind.RimeBurst => "rime_burst",
                    BattleAnimationPreviewKind.Sandstorm => "sandstorm",
                    BattleAnimationPreviewKind.ArcaneCataclysm => "arcane_cataclysm",
                    BattleAnimationPreviewKind.GraveMist => "grave_mist",
                    BattleAnimationPreviewKind.TempestRing => "tempest_ring",
                    BattleAnimationPreviewKind.SunflareBomb => "sunflare_bomb",
                    BattleAnimationPreviewKind.TerraPulse => "terra_pulse",
                    BattleAnimationPreviewKind.Thunderclap => "thunderclap",
                    BattleAnimationPreviewKind.BallLightning => "ball_lightning",
                    BattleAnimationPreviewKind.Whiteout => "whiteout",
                    BattleAnimationPreviewKind.GlitterDust => "glitter_dust",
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
                    BattleAnimationPreviewKind.ColdSnap => "cold_snap",
                    BattleAnimationPreviewKind.DispelWave => "dispel_wave",
                    BattleAnimationPreviewKind.PermafrostField => "permafrost_field",
                    BattleAnimationPreviewKind.ArcaneAegis => "arcane_aegis",
                    BattleAnimationPreviewKind.ManaFont => "mana_font",
                    BattleAnimationPreviewKind.MassHypnosis => "mass_hypnosis",
                    BattleAnimationPreviewKind.NullZone => "null_zone",
                    BattleAnimationPreviewKind.SleepDust => "sleep_dust",
                    BattleAnimationPreviewKind.SpellTotem => "spell_totem",
                    BattleAnimationPreviewKind.Spellward => "spellward",
                    BattleAnimationPreviewKind.ArcNet => "arc_net",
                    BattleAnimationPreviewKind.FaultLine => "fault_line",
                    BattleAnimationPreviewKind.FlameSpear => "flame_spear",
                    BattleAnimationPreviewKind.GlacierEdge => "glacier_edge",
                    BattleAnimationPreviewKind.PhaseBeam => "phase_beam",
                    BattleAnimationPreviewKind.SoulChain => "soul_chain",
                    BattleAnimationPreviewKind.ConfusionWave => "confusion_wave",
                    BattleAnimationPreviewKind.PrismSpray => "prism_spray",
                    BattleAnimationPreviewKind.ScorchWave => "scorch_wave",
                    BattleAnimationPreviewKind.InfernoPillar => "inferno_pillar",
                    BattleAnimationPreviewKind.MudWave => "mud_wave",
                    BattleAnimationPreviewKind.PhoenixArc => "phoenix_arc",
                    BattleAnimationPreviewKind.PlasmaBeam => "plasma_beam",
                    BattleAnimationPreviewKind.StoneSpike => "stone_spike",
                    BattleAnimationPreviewKind.ThunderLance => "thunder_lance",
                    BattleAnimationPreviewKind.VoidSpike => "void_spike",
                    BattleAnimationPreviewKind.EmberMine => "ember_mine",
                    BattleAnimationPreviewKind.RunicTrap => "runic_trap",
                    BattleAnimationPreviewKind.ManaLeech => "mana_leech",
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
        BattleAnimationPreviewKind.BoneChill => "bone_chill",
        BattleAnimationPreviewKind.LifeDrain => "life_drain",
        BattleAnimationPreviewKind.PhantomCage => "phantom_cage",
        BattleAnimationPreviewKind.SealOfBinding => "seal_of_binding",
        BattleAnimationPreviewKind.SoulCage => "soul_cage",
        BattleAnimationPreviewKind.TimeDilate => "time_dilate",
        BattleAnimationPreviewKind.ArcaneTurret => "arcane_turret",
        BattleAnimationPreviewKind.CrystalSentinel => "crystal_sentinel",
        BattleAnimationPreviewKind.EmberWisp => "ember_wisp",
        BattleAnimationPreviewKind.FrostSprite => "frost_sprite",
                    BattleAnimationPreviewKind.Snowblind => "snowblind",
                    BattleAnimationPreviewKind.ArcaneOrbit or BattleAnimationPreviewKind.ArcaneOrbitReaction => "arcane_orbit",
                    BattleAnimationPreviewKind.PinningShot => "pinning_shot",
                    BattleAnimationPreviewKind.ArmorPiercer => "armor_piercer", _ => "aimed_shot" };
                _appearance.Select(_editorKind is BattleAnimationPreviewKind.EnergySlash or BattleAnimationPreviewKind.AzureDragon or BattleAnimationPreviewKind.SaintBladeCombo ? 0 : IsRangedShot || _editorKind == BattleAnimationPreviewKind.ArrowRain ? 2 : 1);
                _result.Select(0);
                RefreshPresets(); ReadProfile(); Replay();
            }
            catch (Exception exception) { _kind.Select((int)_editorKind); ShowError(exception); }
        };
        _preset.ItemSelected += index =>
        {
            try { StoreProfile(); _profileId = _preset.GetItemText((int)index); ReadProfile(); Replay(); }
            catch (Exception exception) { RefreshPresets(); ShowError(exception); }
        };
        _sound.ItemSelected += index =>
        {
            try
            {
                StoreProfile(); _editorSound = (BattleAnimationSound)_sound.GetItemId((int)index);
                _soundAsset.Text = CurrentProfile.Assets.Sounds[_editorSound];
            }
            catch (Exception exception) { ShowError(exception); }
        };
        foreach (var choice in new[] { _result, _appearance, _facing }) choice.ItemSelected += _ => Replay();
        _coverage.ItemSelected += _ =>
        {
            if (_editorKind != BattleAnimationPreviewKind.ArrowRain) return;
            _updating = true;
            SyncArrowRainCoverageCount();
            _updating = false;
            Replay();
        };
        foreach (string field in new[] { "Distance", "Height", "Count" })
            _numbers[field].ValueChanged += _ => { if (!_updating) Replay(); };
    }

    private static Label Text(string text, int size)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", BattleUiTheme.TEXT_PRIMARY());
        return label;
    }

    private static HBoxContainer Row(Node parent, string caption)
    {
        var row = new HBoxContainer(); parent.AddChild(row);
        var label = Text(caption, 16); label.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(label);
        return row;
    }

    private OptionButton Choice(Node parent, string name, string caption, string[] items)
    {
        var row = Row(parent, caption);
        var button = new OptionButton { Name = name, CustomMinimumSize = new(160, 32) };
        foreach (string item in items) button.AddItem(item);
        row.AddChild(button); return button;
    }

    private void Number(Node parent, string name, string caption, double min, double max, double step, double value = 0)
    {
        var row = Row(parent, caption);
        var spin = new SpinBox { Name = name, MinValue = min, MaxValue = max, Step = step,
            Value = value, CustomMinimumSize = new(120, 32) };
        row.AddChild(spin); _numbers.Add(name, spin);
    }

    private static Button AddButton(Node parent, string name, string caption, Action action)
    {
        var button = new Button { Name = name, Text = caption, CustomMinimumSize = new(84, 34) };
        parent.AddChild(button); button.Pressed += action; return button;
    }

    private void ReadProfile()
    {
        _editorKind = (BattleAnimationPreviewKind)_kind.Selected;
        var profile = CurrentProfile;
        _numbers["Charge"].Value = profile.ChargeSeconds; _numbers["Flight"].Value = profile.FlightTimeScale;
        _numbers["Recovery"].Value = profile.RecoverySeconds; _numbers["Hold"].Value = profile.ImpactHoldSeconds;
        _numbers["Scale"].Value = profile.EffectScale; _numbers["Shake"].Value = profile.ShakeScale;
        _numbers["Volume"].Value = profile.VolumeDb; _tint.Color = profile.EffectTint;
        bool orbit = _editorKind is BattleAnimationPreviewKind.ArcaneOrbit or BattleAnimationPreviewKind.ArcaneOrbitReaction;
        bool formation = _editorKind == BattleAnimationPreviewKind.ArcaneOrbit;
        _numbers["Count"].MinValue = formation ? 2 : 1;
        bool beam = _editorKind == BattleAnimationPreviewKind.AzureDragon;
        bool lance = _editorKind == BattleAnimationPreviewKind.ForceLance;
        bool auraRepeat = _editorKind == BattleAnimationPreviewKind.SaintBladeCombo;
        bool arrowRain = _editorKind == BattleAnimationPreviewKind.ArrowRain;
        bool groundArea = (_editorKind == BattleAnimationPreviewKind.CrystalPike
                || _editorKind == BattleAnimationPreviewKind.GravitySink
                || _editorKind == BattleAnimationPreviewKind.StormCall
                || _editorKind == BattleAnimationPreviewKind.ObsidianShards
                || _editorKind == BattleAnimationPreviewKind.RimeBurst
                || _editorKind == BattleAnimationPreviewKind.Sandstorm
                || _editorKind == BattleAnimationPreviewKind.ArcaneCataclysm
                || _editorKind == BattleAnimationPreviewKind.GraveMist
                || _editorKind == BattleAnimationPreviewKind.TempestRing
                || _editorKind == BattleAnimationPreviewKind.SunflareBomb
                || _editorKind == BattleAnimationPreviewKind.TerraPulse
                || _editorKind == BattleAnimationPreviewKind.Thunderclap
                || _editorKind == BattleAnimationPreviewKind.BallLightning
                || _editorKind == BattleAnimationPreviewKind.Whiteout
                || _editorKind == BattleAnimationPreviewKind.GlitterDust
                || _editorKind == BattleAnimationPreviewKind.ApocalypseWord
                || _editorKind == BattleAnimationPreviewKind.HallucinatoryField
                || _editorKind == BattleAnimationPreviewKind.LivingMeteor
                || _editorKind == BattleAnimationPreviewKind.Quicksand
                || _editorKind == BattleAnimationPreviewKind.SilenceOrb
                || _editorKind == BattleAnimationPreviewKind.Skybreaker
                || _editorKind == BattleAnimationPreviewKind.StarfallGate
                || _editorKind == BattleAnimationPreviewKind.StaticField
                || _editorKind == BattleAnimationPreviewKind.StormNexus
                || _editorKind == BattleAnimationPreviewKind.WitherField
                || _editorKind == BattleAnimationPreviewKind.ColdSnap
                || _editorKind == BattleAnimationPreviewKind.DispelWave
                || _editorKind == BattleAnimationPreviewKind.PermafrostField
                || _editorKind == BattleAnimationPreviewKind.ArcaneAegis
                || _editorKind == BattleAnimationPreviewKind.ManaFont
                || _editorKind == BattleAnimationPreviewKind.MassHypnosis
                || _editorKind == BattleAnimationPreviewKind.NullZone
                || _editorKind == BattleAnimationPreviewKind.SleepDust
                || _editorKind == BattleAnimationPreviewKind.SpellTotem
                || _editorKind == BattleAnimationPreviewKind.Spellward
                || BattleAnimationPreviewSample.IsDirectionalTen(_editorKind)
                || BattleAnimationPreviewSample.IsElementalTen(_editorKind)
                || BattleAnimationPreviewSample.IsSpectralGround(_editorKind));
        bool selfCentered = _editorKind is BattleAnimationPreviewKind.TempestRing or BattleAnimationPreviewKind.TerraPulse or BattleAnimationPreviewKind.Thunderclap;
        _coverage.GetParent<Control>().Visible = arrowRain;
        _numbers["Distance"].MinValue = selfCentered ? 0 : arrowRain ? 2 : 1;
        _numbers["Distance"].Editable = !auraRepeat && _editorKind is not (BattleAnimationPreviewKind.TempestRing or BattleAnimationPreviewKind.TerraPulse or BattleAnimationPreviewKind.Thunderclap or BattleAnimationPreviewKind.BansheeWail or BattleAnimationPreviewKind.FrostCone or BattleAnimationPreviewKind.BurningHands);
        _numbers["Distance"].MaxValue = _editorKind == BattleAnimationPreviewKind.Skybreaker ? 7 : _editorKind is BattleAnimationPreviewKind.ApocalypseWord or BattleAnimationPreviewKind.StarfallGate or BattleAnimationPreviewKind.StormNexus ? 6 : selfCentered ? 0 : _editorKind is BattleAnimationPreviewKind.ArcaneCataclysm or BattleAnimationPreviewKind.SunflareBomb or BattleAnimationPreviewKind.Whiteout ? 6 : auraRepeat ? 1 : _editorKind is BattleAnimationPreviewKind.FrostCone or BattleAnimationPreviewKind.BurningHands ? 1 : beam ? 8 : _editorKind == BattleAnimationPreviewKind.FarHorizon ? 7 : _editorKind is BattleAnimationPreviewKind.FrostCollapse or BattleAnimationPreviewKind.CometDrop or BattleAnimationPreviewKind.HailStorm ? 6 : lance ? 6 : 5;
        if (arrowRain) SyncArrowRainCoverageCount();
        else _numbers["Count"].MaxValue = auraRepeat ? 8 : lance ? 3 : orbit ? 4 : beam ? 8 : _editorKind == BattleAnimationPreviewKind.ArcaneMissile ? 6 : 5;
        if (BattleAnimationPreviewSample.IsSupportControl(_editorKind))
            _numbers["Distance"].MaxValue = BattleAnimationPreviewSample.SupportRange(_editorKind);
        if (BattleAnimationPreviewSample.IsDirectionalTen(_editorKind))
            _numbers["Distance"].MaxValue = BattleAnimationPreviewSample.DirectionalRange(_editorKind);
        if (BattleAnimationPreviewSample.IsElementalTen(_editorKind))
            _numbers["Distance"].MaxValue = BattleAnimationPreviewSample.ElementalRange(_editorKind);
        _numbers["Count"].Editable = groundArea || _editorKind is BattleAnimationPreviewKind.CometDrop or BattleAnimationPreviewKind.HailStorm || arrowRain || auraRepeat || lance || beam || orbit || _editorKind is BattleAnimationPreviewKind.BurningHands or BattleAnimationPreviewKind.FrostCone or BattleAnimationPreviewKind.BansheeWail or BattleAnimationPreviewKind.FrostCollapse or BattleAnimationPreviewKind.ChainLightning or BattleAnimationPreviewKind.ArcaneMissile;
        if (BattleAnimationPreviewSample.IsSpectralGround(_editorKind))
            _numbers["Distance"].MaxValue = BattleAnimationPreviewSample.SpectralRange(_editorKind);
        bool unitSpell = BattleAnimationPreviewSample.IsUnitSpellSample(_editorKind);
        if (unitSpell)
        {
            _numbers["Distance"].MaxValue = BattleAnimationPreviewSample.IsSpectralUnit(_editorKind)
                ? BattleAnimationPreviewSample.SpectralRange(_editorKind)
                : _editorKind == BattleAnimationPreviewKind.EarthenGrasp ? 6 : 7;
            _numbers["Count"].MaxValue = 1;
            _numbers["Count"].Value = 1;
        }
        bool shot = auraRepeat || IsRangedShot || arrowRain || _editorKind == BattleAnimationPreviewKind.EnergySlash;
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Fizzle, shot || orbit);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Blocked, orbit);
        bool pureStatus = BattleAnimationPreviewSample.IsPureStatus(_editorKind);
        bool beneficial = BattleAnimationPreviewSample.IsBeneficialSupport(_editorKind);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Shield, formation || pureStatus);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Save, unitSpell || beneficial || beam || lance || orbit || shot || _editorKind == BattleAnimationPreviewKind.ArcaneMissile);
        _result.SetItemText((int)BattleAnimationPreviewResult.Damage, pureStatus ? "状态生效" : "标准伤害");
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Kill, formation || pureStatus);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Miss, !unitSpell && !shot && !lance && _editorKind != BattleAnimationPreviewKind.ArcaneOrbitReaction);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Critical, !unitSpell && !shot && !lance);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.Stagger, _editorKind != BattleAnimationPreviewKind.PinningShot);
        _result.SetItemDisabled((int)BattleAnimationPreviewResult.DeepArmorBreak, _editorKind != BattleAnimationPreviewKind.ArmorPiercer);
        _atlasId.Text = profile.Assets.Atlas;
        _atlasId.Editable = profile.Template is BattleAnimationTemplateKind.ProjectileBurst or BattleAnimationTemplateKind.DirectionalBeam
            or BattleAnimationTemplateKind.RadialWave or BattleAnimationTemplateKind.FlameCone;
        _sound.Clear();
        foreach (var cue in profile.Assets.Sounds.Keys) _sound.AddItem(cue.ToString(), (int)cue);
        _sound.Select(0); _editorSound = (BattleAnimationSound)_sound.GetItemId(0);
        _soundAsset.Text = profile.Assets.Sounds[_editorSound];
    }

    private bool IsRangedShot => _editorKind is BattleAnimationPreviewKind.AimedShot
        or BattleAnimationPreviewKind.PinningShot or BattleAnimationPreviewKind.ArmorPiercer or BattleAnimationPreviewKind.FarHorizon;

    private void SyncArrowRainCoverageCount()
    {
        SpinBox count = _numbers["Count"];
        count.MaxValue = _coverage.Selected == 1 ? 9 : 4;
        count.Value = Math.Clamp(count.Value, count.MinValue, count.MaxValue);
    }

    private BattleAnimationTemplateKind EditorTemplate => _editorKind switch
    {
        BattleAnimationPreviewKind.Fireball => BattleAnimationTemplateKind.ProjectileBurst,
        BattleAnimationPreviewKind.ChainLightning => BattleAnimationTemplateKind.Chain,
        BattleAnimationPreviewKind.ArcaneMissile => BattleAnimationTemplateKind.OrderedProjectiles,
        BattleAnimationPreviewKind.EnergySlash => BattleAnimationTemplateKind.EnergySlash,
        BattleAnimationPreviewKind.SaintBladeCombo => BattleAnimationTemplateKind.AuraRepeatAttack,
        BattleAnimationPreviewKind.AzureDragon => BattleAnimationTemplateKind.DirectionalBeam,
        BattleAnimationPreviewKind.ForceLance => BattleAnimationTemplateKind.SequentialLance,
        BattleAnimationPreviewKind.FrostCollapse => BattleAnimationTemplateKind.FrostCollapse,
        BattleAnimationPreviewKind.BansheeWail => BattleAnimationTemplateKind.RadialWave,
        BattleAnimationPreviewKind.FrostCone => BattleAnimationTemplateKind.FrostCone,
        BattleAnimationPreviewKind.BurningHands => BattleAnimationTemplateKind.FlameCone,
        BattleAnimationPreviewKind.ArrowRain => BattleAnimationTemplateKind.ArrowRain,
        BattleAnimationPreviewKind.CometDrop => BattleAnimationTemplateKind.MeteorFall,
        BattleAnimationPreviewKind.HailStorm => BattleAnimationTemplateKind.HailStorm,
        BattleAnimationPreviewKind.CrystalPike => BattleAnimationTemplateKind.CrystalPike,
        BattleAnimationPreviewKind.GravitySink => BattleAnimationTemplateKind.GravitySink,
        BattleAnimationPreviewKind.StormCall => BattleAnimationTemplateKind.StormCall,
        BattleAnimationPreviewKind.ObsidianShards => BattleAnimationTemplateKind.ObsidianShards,
        BattleAnimationPreviewKind.RimeBurst => BattleAnimationTemplateKind.RimeBurst,
        BattleAnimationPreviewKind.Sandstorm => BattleAnimationTemplateKind.Sandstorm,
        BattleAnimationPreviewKind.ArcaneCataclysm => BattleAnimationTemplateKind.ArcaneCataclysm,
        BattleAnimationPreviewKind.GraveMist => BattleAnimationTemplateKind.GraveMist,
        BattleAnimationPreviewKind.TempestRing => BattleAnimationTemplateKind.TempestRing,
        BattleAnimationPreviewKind.SunflareBomb => BattleAnimationTemplateKind.SunflareBomb,
        BattleAnimationPreviewKind.TerraPulse => BattleAnimationTemplateKind.TerraPulse,
        BattleAnimationPreviewKind.Thunderclap => BattleAnimationTemplateKind.Thunderclap,
        BattleAnimationPreviewKind.BallLightning => BattleAnimationTemplateKind.BallLightning,
        BattleAnimationPreviewKind.Whiteout => BattleAnimationTemplateKind.Whiteout,
        BattleAnimationPreviewKind.GlitterDust => BattleAnimationTemplateKind.GlitterDust,
        BattleAnimationPreviewKind.ApocalypseWord => BattleAnimationTemplateKind.ApocalypseWord,
        BattleAnimationPreviewKind.HallucinatoryField => BattleAnimationTemplateKind.HallucinatoryField,
        BattleAnimationPreviewKind.LivingMeteor => BattleAnimationTemplateKind.LivingMeteor,
        BattleAnimationPreviewKind.Quicksand => BattleAnimationTemplateKind.Quicksand,
        BattleAnimationPreviewKind.SilenceOrb => BattleAnimationTemplateKind.SilenceOrb,
        BattleAnimationPreviewKind.Skybreaker => BattleAnimationTemplateKind.Skybreaker,
        BattleAnimationPreviewKind.StarfallGate => BattleAnimationTemplateKind.StarfallGate,
        BattleAnimationPreviewKind.StaticField => BattleAnimationTemplateKind.StaticField,
        BattleAnimationPreviewKind.StormNexus => BattleAnimationTemplateKind.StormNexus,
        BattleAnimationPreviewKind.WitherField => BattleAnimationTemplateKind.WitherField,
        BattleAnimationPreviewKind.ColdSnap => BattleAnimationTemplateKind.ColdSnap,
        BattleAnimationPreviewKind.DispelWave => BattleAnimationTemplateKind.DispelWave,
        BattleAnimationPreviewKind.PermafrostField => BattleAnimationTemplateKind.PermafrostField,
        BattleAnimationPreviewKind.ArcaneAegis => BattleAnimationTemplateKind.ArcaneAegis,
        BattleAnimationPreviewKind.ManaFont => BattleAnimationTemplateKind.ManaFont,
        BattleAnimationPreviewKind.MassHypnosis => BattleAnimationTemplateKind.MassHypnosis,
        BattleAnimationPreviewKind.NullZone => BattleAnimationTemplateKind.NullZone,
        BattleAnimationPreviewKind.SleepDust => BattleAnimationTemplateKind.SleepDust,
        BattleAnimationPreviewKind.SpellTotem => BattleAnimationTemplateKind.SpellTotem,
        BattleAnimationPreviewKind.Spellward => BattleAnimationTemplateKind.Spellward,
        BattleAnimationPreviewKind.ArcNet => BattleAnimationTemplateKind.ArcNet,
        BattleAnimationPreviewKind.FaultLine => BattleAnimationTemplateKind.FaultLine,
        BattleAnimationPreviewKind.FlameSpear => BattleAnimationTemplateKind.FlameSpear,
        BattleAnimationPreviewKind.GlacierEdge => BattleAnimationTemplateKind.GlacierEdge,
        BattleAnimationPreviewKind.PhaseBeam => BattleAnimationTemplateKind.PhaseBeam,
        BattleAnimationPreviewKind.SoulChain => BattleAnimationTemplateKind.SoulChain,
        BattleAnimationPreviewKind.ConfusionWave => BattleAnimationTemplateKind.ConfusionWave,
        BattleAnimationPreviewKind.PrismSpray => BattleAnimationTemplateKind.PrismSpray,
        BattleAnimationPreviewKind.ScorchWave => BattleAnimationTemplateKind.ScorchWave,
        BattleAnimationPreviewKind.Snowblind => BattleAnimationTemplateKind.Snowblind,
        BattleAnimationPreviewKind.InfernoPillar => BattleAnimationTemplateKind.InfernoPillar,
        BattleAnimationPreviewKind.MudWave => BattleAnimationTemplateKind.MudWave,
        BattleAnimationPreviewKind.PhoenixArc => BattleAnimationTemplateKind.PhoenixArc,
        BattleAnimationPreviewKind.PlasmaBeam => BattleAnimationTemplateKind.PlasmaBeam,
        BattleAnimationPreviewKind.StoneSpike => BattleAnimationTemplateKind.StoneSpike,
        BattleAnimationPreviewKind.ThunderLance => BattleAnimationTemplateKind.ThunderLance,
        BattleAnimationPreviewKind.VoidSpike => BattleAnimationTemplateKind.VoidSpike,
        BattleAnimationPreviewKind.EmberMine => BattleAnimationTemplateKind.EmberMine,
        BattleAnimationPreviewKind.RunicTrap => BattleAnimationTemplateKind.RunicTrap,
        BattleAnimationPreviewKind.ManaLeech => BattleAnimationTemplateKind.ManaLeech,
        BattleAnimationPreviewKind.AshenMark => BattleAnimationTemplateKind.AshenMark,
        BattleAnimationPreviewKind.BlackFlame => BattleAnimationTemplateKind.BlackFlame,
        BattleAnimationPreviewKind.BoulderThrow => BattleAnimationTemplateKind.BoulderThrow,
        BattleAnimationPreviewKind.CinderBolt => BattleAnimationTemplateKind.CinderBolt,
        BattleAnimationPreviewKind.ConductiveMark => BattleAnimationTemplateKind.ConductiveMark,
        BattleAnimationPreviewKind.CryoLock => BattleAnimationTemplateKind.CryoLock,
        BattleAnimationPreviewKind.EarthenGrasp => BattleAnimationTemplateKind.EarthenGrasp,
        BattleAnimationPreviewKind.EtherPull => BattleAnimationTemplateKind.EtherPull,
        BattleAnimationPreviewKind.FearWhisper => BattleAnimationTemplateKind.FearWhisper,
        BattleAnimationPreviewKind.GlacialPrison => BattleAnimationTemplateKind.GlacialPrison,
        BattleAnimationPreviewKind.HexOfFrailty => BattleAnimationTemplateKind.HexOfFrailty,
        BattleAnimationPreviewKind.IceLance => BattleAnimationTemplateKind.IceLance,
        BattleAnimationPreviewKind.ManaBurst => BattleAnimationTemplateKind.ManaBurst,
        BattleAnimationPreviewKind.MemorySpike => BattleAnimationTemplateKind.MemorySpike,
        BattleAnimationPreviewKind.MirrorShard => BattleAnimationTemplateKind.MirrorShard,
        BattleAnimationPreviewKind.PhantasmalBlade => BattleAnimationTemplateKind.PhantasmalBlade,
        BattleAnimationPreviewKind.ShadowBolt => BattleAnimationTemplateKind.ShadowBolt,
        BattleAnimationPreviewKind.ShatterLance => BattleAnimationTemplateKind.ShatterLance,
        BattleAnimationPreviewKind.SparkJavelin => BattleAnimationTemplateKind.SparkJavelin,
        BattleAnimationPreviewKind.Spellbreaker => BattleAnimationTemplateKind.Spellbreaker,
        BattleAnimationPreviewKind.BoneChill => BattleAnimationTemplateKind.BoneChill,
        BattleAnimationPreviewKind.LifeDrain => BattleAnimationTemplateKind.LifeDrain,
        BattleAnimationPreviewKind.PhantomCage => BattleAnimationTemplateKind.PhantomCage,
        BattleAnimationPreviewKind.SealOfBinding => BattleAnimationTemplateKind.SealOfBinding,
        BattleAnimationPreviewKind.SoulCage => BattleAnimationTemplateKind.SoulCage,
        BattleAnimationPreviewKind.TimeDilate => BattleAnimationTemplateKind.TimeDilate,
        BattleAnimationPreviewKind.ArcaneTurret => BattleAnimationTemplateKind.ArcaneTurret,
        BattleAnimationPreviewKind.CrystalSentinel => BattleAnimationTemplateKind.CrystalSentinel,
        BattleAnimationPreviewKind.EmberWisp => BattleAnimationTemplateKind.EmberWisp,
        BattleAnimationPreviewKind.FrostSprite => BattleAnimationTemplateKind.FrostSprite,
        BattleAnimationPreviewKind.ArcaneOrbit or BattleAnimationPreviewKind.ArcaneOrbitReaction => BattleAnimationTemplateKind.Orbit,
        _ => BattleAnimationTemplateKind.RangedShot,
    };
    private BattleSpellVisualProfile CurrentProfile => _profiles.Resolve(_profileId, EditorTemplate);

    private void RefreshPresets()
    {
        _preset.Clear();
        foreach (var (id, profile) in _profiles.All)
        {
            if (profile.Template != EditorTemplate) continue;
            _preset.AddItem(id);
            if (id == _profileId) _preset.Select(_preset.ItemCount - 1);
        }
    }

    private void DuplicatePreset()
    {
        try
        {
            StoreProfile();
            string id = _newPresetId.Text.Trim();
            if (_profiles.All.Any(pair => pair.Key == id)) throw new InvalidDataException("此预设名称已存在。");
            _profiles = _profiles.WithProfile(id, CurrentProfile);
            _profileId = id; RefreshPresets(); ReadProfile(); Replay();
            _status.Text = "新预设已创建。保存参数后，可通过技能的 animation_profile_id 引用。";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void StoreProfile()
    {
        var sounds = new Dictionary<BattleAnimationSound, string>(CurrentProfile.Assets.Sounds)
            { [_editorSound] = _soundAsset.Text.Trim() };
        var profile = CurrentProfile with
        {
            Assets = CurrentProfile.Assets with { Atlas = _atlasId.Text.Trim(),
                Sounds = new ReadOnlyDictionary<BattleAnimationSound, string>(sounds) },
            ChargeSeconds = _numbers["Charge"].Value, FlightTimeScale = _numbers["Flight"].Value,
            RecoverySeconds = _numbers["Recovery"].Value, ImpactHoldSeconds = _numbers["Hold"].Value,
            EffectScale = (float)_numbers["Scale"].Value, ShakeScale = (float)_numbers["Shake"].Value,
            VolumeDb = (float)_numbers["Volume"].Value, Tint = "#" + _tint.Color.ToHtml(false),
        };
        profile.Validate();
        var candidate = _profiles.WithProfile(_profileId, profile);
        candidate.ValidateAssets();
        _profiles = candidate;
    }

    internal void Replay()
    {
        if (_profiles == null || _playback == null) return;
        try
        {
            StoreProfile();
            var settings = new BattleAnimationPreviewSettings((BattleAnimationPreviewKind)_kind.Selected,
                (BattleAnimationPreviewResult)_result.Selected, BattleUnitFacingArt.Appearances[_appearance.Selected],
                (BattleFacing)_facing.Selected, (int)_numbers["Distance"].Value, (int)_numbers["Height"].Value,
                (int)_numbers["Count"].Value, _profileId, _coverage.Selected == 1);
            _playback.Load(BattleAnimationPreviewSample.Create(settings), _profiles, _mute.ButtonPressed);
            if (_framingSettings != settings) _playback.FrameView();
            _framingSettings = settings;
            _pendingTime = _loopWait = 0; SetRunning(true); UpdateClock();
            _status.Text = "参数已应用。拖动时间条定位；修改左侧表现参数后点击“应用参数并重播”。";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    internal void Seek(double seconds)
    {
        if (_playback == null) return;
        SetRunning(false); _playback.Seek(seconds); _pendingTime = 0; UpdateClock();
    }

    internal void ReloadProfiles()
    {
        try
        {
            var loaded = BattleAnimationProfiles.Load(_path.Text.Trim());
            loaded.ValidateAssets();
            _ = loaded.Resolve(_profileId, EditorTemplate);
            _profiles = loaded; RefreshPresets(); ReadProfile(); Replay(); _status.Text = "参数文件已重新加载。";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void SaveProfiles()
    {
        try
        {
            StoreProfile();
            string path = ProjectSettings.GlobalizePath(_path.Text.Trim());
            // The temp file stays beside the destination so replace is atomic on the same volume.
            string temporary = path + ".preview-" + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(temporary, _profiles.ToJson()); File.Move(temporary, path, overwrite: true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            _status.Text = "参数已保存：" + _path.Text.Trim();
        }
        catch (Exception exception) { ShowError(exception); }
    }

    internal async Task SaveScreenshotAsync()
    {
        if (DisplayServer.GetName() == "headless") { _status.Text = "截图需要原生渲染窗口。"; return; }
        try
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (_closed) return;
            string directory = ProjectSettings.GlobalizePath("user://animation_preview");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"{_editorKind}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
            using Image image = GetViewport().GetTexture().GetImage();
            Error error = image.SavePng(path);
            _status.Text = error == Error.Ok ? "截图已保存：" + path : "截图失败：" + error;
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void SetRunning(bool running)
    {
        _running = running; _play.Text = running ? "暂停" : "播放";
        _playback?.SetAudio(_mute.ButtonPressed, !running);
    }

    public override void _Process(double delta)
    {
        if (!_running || _playback == null || _closed) return;
        if (_playback.Finished)
        {
            if (!_loop.ButtonPressed) { SetRunning(false); return; }
            _loopWait += delta;
            if (_loopWait >= 0.45) Replay();
            return;
        }
        double speed = _speed.Selected switch { 0 => 0.25, 1 => 0.5, 3 => 2, _ => 1 };
        _pendingTime += Math.Min(delta, 0.1) * speed;
        while (_pendingTime >= BattleAnimationPreviewPlayback.StepSeconds && !_playback.Finished)
        {
            _playback.AdvanceFrame(); _pendingTime -= BattleAnimationPreviewPlayback.StepSeconds;
        }
        UpdateClock();
    }

    private void UpdateClock()
    {
        if (_playback == null) return;
        _updating = true; _timeline.MaxValue = _playback.Duration; _timeline.Value = _playback.Time; _updating = false;
        string stage = _playback.Stage switch
        {
            BattleActionPresentationStage.Anticipation => "起手 / 聚集",
            BattleActionPresentationStage.Strike => "飞行 / 传导",
            BattleActionPresentationStage.Arrival => "接触前",
            BattleActionPresentationStage.Impact => "接触",
            BattleActionPresentationStage.Recovery => "收势",
            _ => _playback.Finished ? "完成" : "准备",
        };
        _clock.Text = $"{_playback.Time:0.000} / {_playback.Duration:0.000} 秒     {stage}";
    }

    private void ResizeBoard()
    {
        _board?.SetViewportSize(_canvas.Size);
        _playback?.FrameView();
    }

    private void CanvasInput(InputEvent input)
    {
        if (input is InputEventMouseButton mouse)
        {
            if (mouse.ButtonIndex == MouseButton.Middle)
            { if (mouse.Pressed) _board.BeginViewportPan(mouse.Position); else _board.EndViewportPan(); }
            if (mouse.Pressed && mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                _board.ZoomViewport(mouse.ButtonIndex == MouseButton.WheelUp ? 1 : -1, mouse.Position);
        }
        else if (input is InputEventMouseMotion motion)
            _board.HandleViewportMouseMotion(motion.Position, (int)motion.ButtonMask);
    }

    private void ShowError(Exception exception) => _status.Text = "未应用：" + exception.Message;

    public override void _ExitTree() => Close();

    private void Close()
    {
        if (_closed) return;
        _closed = true; SetProcess(false);
        _playback?.Dispose(); _playback = null;
        if (_board != null && GodotObject.IsInstanceValid(_board))
        { _board.GetParent()?.RemoveChild(_board); _board.Free(); }
        _board = null;
        _profiles = null;
        _coordinator?.UnregisterParticipant(this);
    }
}
