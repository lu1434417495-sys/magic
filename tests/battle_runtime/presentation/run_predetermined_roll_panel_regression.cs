using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class run_predetermined_roll_panel_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene PanelScene = GD.Load<PackedScene>(
        "res://scenes/ui/battle_map_panel.tscn"
    );
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleMapPanel panel = null;
        BattleTestFixture fixture = null;
        try
        {
            var wait = new E2eWait(this);
            Root.Size = new Vector2I(1280, 720);
            BattleUnitState caster = Unit("predetermined_panel_caster", "player", "观星者", new(2, 2));
            BattleUnitState ally = Unit("predetermined_panel_ally", "player", "盟友", new(3, 2));
            BattleUnitState enemy = Unit("predetermined_panel_enemy", "enemy", "敌方目标", new(5, 2));
            BattleUnitState hiddenEnemy = Unit(
                "predetermined_panel_hidden_enemy",
                "enemy",
                "未发现敌人",
                new(7, 4)
            );
            fixture = BattleTestFixture.CreateFlatBattle(
                "predetermined_panel_native",
                new Vector2I(8, 5),
                new[] { caster, ally },
                new[] { enemy, hiddenEnemy }
            );
            CombatEffectDefinition saveDamage = TestSkillDefinitionProjection.BuildEffect(
                "damage",
                damageTag: "arcane",
                power: 10,
                saveDc: 15,
                saveAbility: "agility",
                saveTag: "magic"
            );
            SkillDefinition previewSkill = TestSkillDefinitionProjection.BuildSkill(
                "predetermined_panel_save_spell",
                "预兆豁免测试",
                TestSkillDefinitionProjection.BuildCombatProfile(
                    "predetermined_panel_save_spell",
                    effects: new[] { saveDamage },
                    targetMode: "unit",
                    targetTeamFilter: "enemy",
                    rangeValue: 8
                ),
                tags: new[] { new StringName("spell") }
            );
            caster.AddKnownActiveSkill(previewSkill.SkillId);
            caster.SetKnownSkillLevelTyped(previewSkill.SkillId, 1);
            fixture.Runtime.setup(
                skill_definitions: new Dictionary<StringName, SkillDefinition>
                {
                    [previewSkill.SkillId] = previewSkill,
                }
            );
            fixture.Runtime.SetupStateForTests(fixture.State);
            fixture.State.active_unit_id = caster.unit_id;
            fixture.State.PhaseKind = BattlePhaseKind.UnitActing;
            new BattleConcealmentService(
                fixture.State,
                fixture.Runtime.GetGridService(),
                () => 20
            ).GrantInvisibility(hiddenEnemy, "predetermined_panel_hidden", durationTu: 360);
            long activation = fixture.State.PredeterminedRolls.BeginNormalActivation(
                caster.unit_id
            );
            BattlePredeterminedRollOption assignedOption = Option(
                "fixture:assigned-low",
                "星织者预兆",
                1,
                allowEnemySave: true
            );
            _test.True(
                BattlePredeterminedRollRules.TryAssign(
                    fixture.State,
                    caster,
                    enemy,
                    new BattlePredeterminedRollSelection(
                        assignedOption.OptionId,
                        PredeterminedCheckKind.SavingThrow
                    ),
                    activation,
                    assignedOption,
                    "",
                    "",
                    "",
                    0,
                    null,
                    out _
                ),
                "fixture should assign the hover mark through the production rule"
            );
            fixture.State.timeline.current_tu = 120;
            var savePreviewCommand = new BattleCommand
            {
                CommandKind = BattleCommandKind.Skill,
                unit_id = caster.unit_id,
                skill_id = previewSkill.SkillId,
                skill_entry_id = BattleSkillEntryIds.KnownSkill(previewSkill.SkillId),
                target_unit_id = enemy.unit_id,
                target_coord = enemy.GetAnchorCoord(),
            };
            BattlePreview savePreview = fixture.Runtime.PreviewCommand(savePreviewCommand);
            try
            {
                _test.True(savePreview.allowed, "production spell preview should accept the marked target");
                _test.True(
                    savePreview.SaveBranchPreviewTyped?.SummaryText.Contains("自然骰 1") == true
                        && savePreview.SaveBranchPreviewTyped.SummaryText.Contains("加值 +0")
                        && savePreview.SaveBranchPreviewTyped.SummaryText.Contains("DC 15")
                        && savePreview.SaveBranchPreviewTyped.SummaryText.Contains("重掷锁定"),
                    $"production save preview should expose deterministic roll math, actual={savePreview.SaveBranchPreviewTyped?.SummaryText}"
                );
            }
            finally
            {
                BattleTestFixture.DisposeBattlePreview(savePreview);
            }
            panel = PanelScene.Instantiate<BattleMapPanel>();
            Root.AddChild(panel);
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            panel.ShowBattle(
                fixture.State,
                caster.GetAnchorCoord(),
                "",
                "",
                "",
                Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(),
                0,
                Array.Empty<StringName>(),
                ""
            );
            await wait.UntilAsync(
                () => panel.IsBattleRenderContentReady()
                    && !panel.IsLoadingBattle()
                    && !panel.IsPresentationBusy,
                3000,
                5000,
                "predetermined-roll panel render content with loading and presentation idle"
            );
            await wait.FramesAsync(2);

            BattlePredeterminedRollOption[] options =
            {
                Option("pool:low", "星织者预兆", 1, allowEnemySave: true),
                Option("pool:high-a", "星织者预兆", 20, allowEnemySave: true),
                Option("pool:high-b", "星织者预兆", 20, allowEnemySave: true),
            };
            panel.ShowPredeterminedRollDialogForTest(
                options,
                fixture.State,
                command => Preview(command, caster, enemy)
            );
            await Frames(3);

            PopupPanel popup = panel.GetNode<PopupPanel>("PredeterminedRollPopup");
            OptionButton optionPicker = popup.FindChild(
                "PredeterminedRollOptionPicker",
                recursive: true,
                owned: false
            ) as OptionButton;
            OptionButton kindPicker = popup.FindChild(
                "PredeterminedRollKindPicker",
                recursive: true,
                owned: false
            ) as OptionButton;
            OptionButton targetPicker = popup.FindChild(
                "PredeterminedRollTargetPicker",
                recursive: true,
                owned: false
            ) as OptionButton;
            Label previewLabel = popup.FindChild(
                "PredeterminedRollPreviewLabel",
                recursive: true,
                owned: false
            ) as Label;
            Button confirm = popup.FindChild(
                "PredeterminedRollConfirmButton",
                recursive: true,
                owned: false
            ) as Button;
            _test.True(
                popup.Visible
                    && optionPicker != null
                    && kindPicker != null
                    && targetPicker != null
                    && previewLabel != null
                    && confirm != null,
                "production BattleMapPanel should render the predetermined-roll dialog"
            );
            _test.True(
                popup.Size.Y < Root.Size.Y && popup.Position.Y > 0,
                $"predetermined-roll dialog should stay compact and vertically centered; actual size={popup.Size}, position={popup.Position}, root={Root.Size}"
            );
            _test.True(
                Enumerable.Range(0, optionPicker.ItemCount)
                    .Select(optionPicker.GetItemText)
                    .Any(text => text.Contains("自然骰 1"))
                    && Enumerable.Range(0, optionPicker.ItemCount)
                        .Select(optionPicker.GetItemText)
                        .Any(text => text.Contains("自然骰 20")),
                "dialog should present at least two distinct natural-roll values"
            );
            _test.True(
                Enumerable.Range(0, optionPicker.ItemCount)
                    .Select(optionPicker.GetItemText)
                    .Count(text => text.Contains("自然骰 20") && text.Contains("槽")) == 2,
                "equal natural values should remain visibly independent slots"
            );
            _test.False(
                Enumerable.Range(0, targetPicker.ItemCount)
                    .Select(targetPicker.GetItemText)
                    .Any(text => text.Contains("未发现敌人")),
                "the predetermined-roll target picker must not disclose an invisible unobserved enemy"
            );

            BattleCommand attack = panel.SelectPredeterminedRollForTest(
                "pool:high-a",
                PredeterminedCheckKind.Attack,
                ally.unit_id
            );
            _test.Eq(attack.CommandKind, BattleCommandKind.PrepareRoll, "attack selection should create the typed command");
            _test.Eq(attack.target_unit_id, ally.unit_id, "attack selection should accept an ally target");
            _test.Eq(attack.GetPredeterminedRollSelection().CheckKind, PredeterminedCheckKind.Attack, "attack category should be preserved");
            _test.True(
                !confirm.Disabled
                    && previewLabel.Text.Contains("自然骰 20")
                    && previewLabel.Text.Contains("0 AP")
                    && previewLabel.Text.Contains("不推进 TU"),
                "canonical allowed preview should enable the free preparation button and state its costs; "
                    + $"actual disabled={confirm.Disabled}, loading={panel.IsLoadingBattle()}, "
                    + $"presentation_busy={panel.IsPresentationBusy}, text={previewLabel.Text}"
            );

            BattleCommand savingThrow = panel.SelectPredeterminedRollForTest(
                "pool:low",
                PredeterminedCheckKind.SavingThrow,
                enemy.unit_id
            );
            _test.Eq(savingThrow.target_unit_id, enemy.unit_id, "save selection should expose an allowed enemy target");
            _test.Eq(
                savingThrow.GetPredeterminedRollSelection().CheckKind,
                PredeterminedCheckKind.SavingThrow,
                "save category should be preserved in the typed selection"
            );
            _test.True(
                !confirm.Disabled
                    && previewLabel.Text.Contains("自然骰 1")
                    && previewLabel.Text.Contains("敌方目标"),
                "enemy-save preview should remain explicitly reviewable before submission; "
                    + $"actual disabled={confirm.Disabled}, loading={panel.IsLoadingBattle()}, "
                    + $"presentation_busy={panel.IsPresentationBusy}, text={previewLabel.Text}"
            );
            await CaptureIfRequested("predetermined_roll_dialog_1280x720.png");
            optionPicker.ShowPopup();
            await Frames(2);
            _test.True(
                optionPicker.GetPopup().Visible,
                "the native option menu should open for duplicate-slot visual verification"
            );
            await CaptureIfRequested("predetermined_roll_options_1280x720.png");
            optionPicker.GetPopup().Hide();
            await Frames(1);

            popup.Hide();
            await Frames(2);
            using (var adapter = new BattleHudAdapter())
            {
                adapter.SetupRuntimeContext(new AssignmentHudContext(fixture.Runtime));
                BattleHoverSnapshot hover = adapter.BuildHoverPreview(
                    fixture.State,
                    enemy.GetAnchorCoord(),
                    "",
                    "",
                    Array.Empty<Vector2I>(),
                    null
                );
                _test.True(
                    hover.TargetUnit.StatusEffects.Any(status =>
                        status.Label.Contains("豁免 1")
                        && status.RemainingTu == 240
                        && status.TooltipText.Contains("固定自然骰 1")
                    ),
                    "formal HUD adapter should project fixed die, category, and remaining TU"
                );
                panel.hover_overlay.ApplyPreview(hover);
            }
            await Frames(3);
            Label statusName = panel.hover_overlay.FindChild(
                "StatusName",
                recursive: true,
                owned: false
            ) as Label;
            Label statusDetail = panel.hover_overlay.FindChild(
                "StatusDetail",
                recursive: true,
                owned: false
            ) as Label;
            _test.True(
                panel.hover_overlay.Visible
                    && statusName?.Text.Contains("预兆 · 豁免 1") == true
                    && statusName.Text.Contains("剩余 240 TU")
                    && statusDetail?.Text.Contains("下一次豁免：固定自然骰 1") == true,
                "production hover overlay should show the target's assigned fixed roll"
            );
            await CaptureIfRequested("predetermined_roll_hover_1280x720.png");
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled exception: {exception}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(panel))
                panel.QueueFree();
            await Frames(2);
            fixture?.Dispose();
            RequestTestExit(_test.Finish("Predetermined roll panel regression"));
        }
    }

    private static BattleUnitState Unit(
        StringName unitId,
        StringName factionId,
        string displayName,
        Vector2I coord
    )
    {
        BattleUnitState unit = BattleTestFixture.BuildUnit(unitId, factionId, coord);
        unit.display_name = displayName;
        unit.ControlModeKind = factionId == new StringName("player")
            ? BattleUnitControlMode.Manual
            : BattleUnitControlMode.Ai;
        return unit;
    }

    private static BattlePredeterminedRollOption Option(
        string id,
        string displayName,
        int naturalRoll,
        bool allowEnemySave
    ) =>
        new(id, displayName, naturalRoll, true, "", allowEnemySave)
        {
            Range = 8,
            DurationTu = 360,
            RemainingUses = 1,
        };

    private static BattlePreview Preview(
        BattleCommand command,
        BattleUnitState caster,
        BattleUnitState enemy
    )
    {
        bool isSave = command?.GetPredeterminedRollSelection()?.CheckKind
            == PredeterminedCheckKind.SavingThrow;
        bool allowed = command?.CommandKind == BattleCommandKind.PrepareRoll
            && command.unit_id == caster.unit_id
            && (command.target_unit_id != enemy.unit_id || isSave);
        var preview = new BattlePreview { allowed = allowed };
        preview.AddLogLine(
            allowed
                ? $"{(isSave ? "豁免" : "攻击")}预兆将分配给 {(command.target_unit_id == enemy.unit_id ? "敌方目标" : "盟友")}。"
                : "此阵营不能接受该类别的预兆。"
        );
        return preview;
    }

    private async Task Frames(int count)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private async Task CaptureIfRequested(string fileName)
    {
        string directory = OS.GetEnvironment(
            "MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR"
        ).Trim();
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
            return;
        if (!Path.IsPathRooted(directory))
            throw new InvalidOperationException(
                "MAGIC_ANIMATION_PREVIEW_CAPTURE_DIR must be absolute."
            );
        string repositoryRoot = ProjectSettings.GlobalizePath("res://").TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string fullDirectory = Path.GetFullPath(directory);
        if (fullDirectory.StartsWith(repositoryRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Predetermined-roll native captures must stay outside the repository."
            );
        Directory.CreateDirectory(fullDirectory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image capture = Root.GetTexture().GetImage();
        _test.Eq(
            capture.SavePng(Path.Combine(fullDirectory, fileName)),
            Error.Ok,
            $"native predetermined-roll capture should save: {fileName}"
        );
    }

    private sealed class AssignmentHudContext : IBattleHudContext
    {
        private readonly BattleRuntimeModule _runtime;

        internal AssignmentHudContext(BattleRuntimeModule runtime)
        {
            _runtime = runtime;
        }

        public BattleState GetBattleState() => _runtime?.GetState();

        public IReadOnlyDictionary<StringName, EquipmentAbilityBindingDefinition>
            GetEquipmentAbilityBindings() =>
                new Dictionary<StringName, EquipmentAbilityBindingDefinition>();

        public int GetBattleWorldStep() => 0;

        public BattlePreview PreviewBattleCommand(BattleCommand command) => null;

        public IReadOnlyDictionary<StringName, ItemDefinition> GetItemDefinitions() =>
            new Dictionary<StringName, ItemDefinition>();

        public IReadOnlyDictionary<StringName, SkillDefinition> GetSkillDefinitions() =>
            new Dictionary<StringName, SkillDefinition>();

        public ISkillCatalog GetSkillCatalog() => null;

        public PartyMemberState GetPartyMemberState(StringName memberId) => null;

        public AttributeSnapshot GetMemberAttributeSnapshotForEquipmentView(
            StringName memberId,
            EquipmentState equipmentView
        ) => null;

        public string GetBattleSkillCastBlockMessage(
            BattleUnitState activeUnit,
            StringName skillId
        ) => "";

        public IReadOnlyList<BattlePredeterminedRollAssignmentView>
            GetPredeterminedRollAssignments(StringName targetUnitId) =>
                _runtime?.GetPredeterminedRollAssignments(targetUnitId)
                ?? Array.Empty<BattlePredeterminedRollAssignmentView>();
    }
}
