using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

/// <summary>Native, non-saving capture of the production character-creation boon preview.</summary>
public partial class capture_human_starting_boon_creation_preview : LifecycleTestSceneTree
{
    private static readonly PackedScene CreationScene = GD.Load<PackedScene>(
        "res://scenes/ui/character_creation_window.tscn"
    );
    private static readonly PackedScene WorldPresetPickerScene = GD.Load<PackedScene>(
        "res://scenes/ui/world_preset_picker_window.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        CharacterCreationWindow window = null;
        CharacterCreationWindow r1Window = null;
        StartingBoonReceiptOverlay receiptOverlay = null;
        WorldPresetPickerWindow presetPicker = null;
        try
        {
            if (DisplayServer.GetName() == "headless")
                throw new InvalidOperationException("The human boon preview capture requires a native display.");
            string outputDirectory = ResolveCaptureDirectory();
            using GameSession contentSession = GameSessionTestFactory.CreateBorrowingProcessSnapshot();
            GameContentCatalog catalog = contentSession.GetContentCatalogTyped();
            _test.True(catalog != null, "Native boon preview needs the process content catalog.");
            if (catalog == null)
                return;

            var display = new DisplaySettingsService();
            var hd720 = new Vector2I(1280, 720);
            var uhd4k = new Vector2I(3840, 2160);

            display.ApplySettings(
                new DisplaySettingsService.DisplaySettings(hd720, false),
                Root
            );
            await WaitForResolution(hd720);

            // 1. WorldPresetPickerWindow (1280x720)
            presetPicker = WorldPresetPickerScene.Instantiate<WorldPresetPickerWindow>();
            Root.AddChild(presetPicker);
            await ToSignal(this, SignalName.ProcessFrame);
            var presets = new Godot.Collections.Array();
            foreach (WorldPresetDefinition presetData in contentSession.GetWorldPresets().Values)
            {
                if (presetData.PresetId == "test")
                    continue;
                presets.Add(new Godot.Collections.Dictionary
                {
                    ["preset_id"] = presetData.PresetId,
                    ["display_name"] = presetData.DisplayName,
                    ["size_label"] = presetData.SizeLabel,
                    ["world_generation_id"] = presetData.GenerationId,
                });
            }
            presetPicker.ShowWindow(presets, "small");
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image pickerImage = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "world-preset-picker-1280x720.png");
                _test.Eq(pickerImage.SavePng(path), Error.Ok, "WorldPresetPicker capture should save.");
                ConsoleProcessOutput.WriteStandard($"WORLD_PRESET_PICKER_CAPTURE={path}");
            }
            presetPicker.HideWindow();

            // 2. CharacterCreationWindow: NamePhase (1280x720)
            window = CreationScene.Instantiate<CharacterCreationWindow>();
            Root.AddChild(window);
            await ToSignal(this, SignalName.ProcessFrame);
            window.SetContentCatalog(catalog);
            window.SetStartingBoonDefinitionsTyped(catalog.GetStartingBoonDefinitionsTyped());
            window.BindDraft(new CharacterCreationDraft());
            window.ShowWindow();
            window.name_input.Text = "开局奇遇预览";
            window.name_input.EmitSignal(LineEdit.SignalName.TextChanged, window.name_input.Text);
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image nameImage = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-name-1280x720.png");
                _test.Eq(nameImage.SavePng(path), Error.Ok, "Name phase capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_NAME_CAPTURE={path}");
            }

            // 3. AttributePhase (1280x720 / 1920x1080 / 3840x2160)
            window._on_name_confirmed();
            var initialRaw = new Dictionary<StringName, int>(window._rolled_attributes);
            int initialRerollCount = window._reroll_count;

            foreach (Vector2I resolution in new[]
            {
                hd720,
                new Vector2I(1920, 1080),
                uhd4k,
            })
            {
                display.ApplySettings(
                    new DisplaySettingsService.DisplaySettings(resolution, false),
                    Root
                );
                await WaitForResolution(resolution);
                await WaitForStableAttributeLabels(window, initialRaw);
                AssertCreationRawUnchanged(window, initialRaw, initialRerollCount, resolution);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using Image frame = Root.GetTexture().GetImage();
                _test.Eq(frame.GetSize(), resolution, "Native capture must preserve the requested viewport pixels.");
                string path = Path.Combine(
                    outputDirectory,
                    $"human-boon-attributes-{resolution.X}x{resolution.Y}.png"
                );
                _test.Eq(frame.SavePng(path), Error.Ok, "Native boon preview capture should save outside the repository.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_PREVIEW_CAPTURE={path}");
            }

            // 4. RacePhase (1280x720 showing live attribute impact card) & AgePhase (1280x720)
            display.ApplySettings(
                new DisplaySettingsService.DisplaySettings(hd720, false),
                Root
            );
            await WaitForResolution(hd720);
            window._enter_race_phase();
            await ToSignal(this, SignalName.ProcessFrame);
            ScrollContainer raceScroll = window.race_phase.GetNode<ScrollContainer>("BodyScroll");
            raceScroll.GetVScrollBar().Value = raceScroll.GetVScrollBar().MaxValue;
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image raceImage = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-race-1280x720.png");
                _test.Eq(raceImage.SavePng(path), Error.Ok, "Race phase capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_RACE_CAPTURE={path}");
            }

            window._enter_age_phase();
            window._select_age_stage_card("young_adult");
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image ageImage = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-age-1280x720.png");
                _test.Eq(ageImage.SavePng(path), Error.Ok, "Age phase capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_AGE_CAPTURE={path}");
            }

            // 5. Final Confirm R=0 (1280x720 top & bottom + 3840x2160)
            window._enter_identity_options_phase();
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            ScrollContainer finalPageScroll = window.identity_options_phase.GetNode<ScrollContainer>(
                "BodyScroll"
            );
            Godot.Collections.Array<Node> boonCards = window.FindChildren(
                "Boon_*",
                nameof(PanelContainer),
                true,
                false
            );
            _test.Eq(boonCards.Count, 3, "Final preview should show the three real candidates from the current human tier.");
            _test.True(window.final_confirm_button.Visible, "The final world-entry button must remain visible while cards scroll.");
            using (Image finalTop = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-final-cards-top-1280x720.png");
                _test.Eq(finalTop.SavePng(path), Error.Ok, "The final boon cards top capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_FINAL_CARDS_TOP={path}");
            }
            finalPageScroll.GetVScrollBar().Value = finalPageScroll.GetVScrollBar().MaxValue;
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image finalBottom = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-final-cards-bottom-1280x720.png");
                _test.Eq(finalBottom.SavePng(path), Error.Ok, "The final boon cards bottom capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_FINAL_CARDS_BOTTOM={path}");
            }

            display.ApplySettings(
                new DisplaySettingsService.DisplaySettings(uhd4k, false),
                Root
            );
            await WaitForResolution(uhd4k);
            finalPageScroll.GetVScrollBar().Value = 0;
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image final4k = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-final-cards-3840x2160.png");
                _test.Eq(final4k.SavePng(path), Error.Ok, "The final boon cards 4K capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_FINAL_CARDS_4K={path}");
            }

            // 6. Final Confirm R=1 (1280x720 top & bottom + 3840x2160)
            display.ApplySettings(
                new DisplaySettingsService.DisplaySettings(hd720, false),
                Root
            );
            await WaitForResolution(hd720);
            var r1Raw = new Dictionary<string, int>();
            foreach (KeyValuePair<StringName, int> attribute in window._rolled_attributes)
                r1Raw[attribute.Key.ToString()] = attribute.Value;
            var r1Draft = new CharacterCreationDraft();
            r1Draft.Update(
                "人类高阶技能卡预览",
                0,
                true,
                r1Raw,
                "human",
                "",
                "",
                0,
                "adult",
                "strength",
                CharacterCreationDraft.CreationPhase.Attributes
            );
            r1Window = CreationScene.Instantiate<CharacterCreationWindow>();
            Root.AddChild(r1Window);
            await ToSignal(this, SignalName.ProcessFrame);
            r1Window.SetContentCatalog(catalog);
            r1Window.SetStartingBoonDefinitionsTyped(catalog.GetStartingBoonDefinitionsTyped());
            r1Window.BindDraft(r1Draft);
            r1Window.ShowWindow();
            r1Window.reroll_button.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.Eq(r1Draft.RerollCount, 1, "The production reroll control should move the formal draft to R=1.");
            _test.Eq(
                CharacterCreationService.MapRerollCountToHiddenLuckAtBirth(r1Draft.RerollCount),
                1,
                "R=1 must select the human luck +1 boon tier."
            );
            r1Window._enter_race_phase();
            r1Window._enter_age_phase();
            r1Window._select_age_stage_card("young_adult");
            r1Window._enter_identity_options_phase();
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            ScrollContainer r1Scroll = r1Window.identity_options_phase.GetNode<ScrollContainer>("BodyScroll");
            Godot.Collections.Array<Node> r1Cards = r1Window.FindChildren(
                "Boon_*",
                nameof(PanelContainer),
                true,
                false
            );
            _test.Eq(r1Cards.Count, 3, "R=1 capture should show all three formal human +1 tier candidates.");
            IReadOnlyList<StartingBoonDefinition> r1Candidates = StartingBoonRules.GetCandidates(
                catalog.GetStartingBoonDefinitionsTyped(),
                "human",
                1
            );
            _test.Eq(r1Candidates.Count, 3, "The +1 tier should have three real candidates in the process snapshot.");
            foreach (StartingBoonDefinition candidate in r1Candidates)
            {
                bool titleFound = false;
                foreach (Node card in r1Cards)
                    foreach (Node labelNode in card.FindChildren("*", nameof(Label), true, false))
                        if (labelNode is Label label && label.Text == candidate.DisplayName + " · 1/3")
                            titleFound = true;
                _test.True(titleFound, $"R=1 card should show the real candidate {candidate.DisplayName}.");
            }
            using (Image r1Top = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-r1-advanced-cards-top-1280x720.png");
                _test.Eq(r1Top.SavePng(path), Error.Ok, "The R=1 high-tier boon-card top capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_R1_CARDS_TOP={path}");
            }
            r1Scroll.GetVScrollBar().Value = r1Scroll.GetVScrollBar().MaxValue;
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image r1Bottom = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-r1-advanced-cards-bottom-1280x720.png");
                _test.Eq(r1Bottom.SavePng(path), Error.Ok, "The R=1 high-tier boon-card bottom capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_R1_CARDS_BOTTOM={path}");
            }

            display.ApplySettings(
                new DisplaySettingsService.DisplaySettings(uhd4k, false),
                Root
            );
            await WaitForResolution(uhd4k);
            r1Scroll.GetVScrollBar().Value = 0;
            await ToSignal(this, SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using (Image r14k = Root.GetTexture().GetImage())
            {
                string path = Path.Combine(outputDirectory, "human-boon-r1-advanced-cards-3840x2160.png");
                _test.Eq(r14k.SavePng(path), Error.Ok, "The R=1 high-tier boon-card 4K capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_R1_CARDS_4K={path}");
            }

            // 7. StartingBoonReceiptOverlay (1280x720 & 3840x2160)
            IReadOnlyList<StartingBoonDefinition> legendaryBoons = StartingBoonRules.GetCandidates(
                catalog.GetStartingBoonDefinitionsTyped(),
                "human",
                2
            );
            if (legendaryBoons.Count == 0)
                throw new InvalidOperationException("The process snapshot has no real legendary human boon for the receipt capture.");
            StartingBoonDefinition capturedBoon = legendaryBoons[0];
            var submission = new SealedNewGameSubmission
            {
                IsPersisted = true,
                Boon = capturedBoon,
                Receipt = new StartingBoonReceipt(
                    "native-capture-starting-boon",
                    capturedBoon.TierId,
                    capturedBoon.Id,
                    2
                ),
            };
            receiptOverlay = new StartingBoonReceiptOverlay();
            Root.AddChild(receiptOverlay);
            LoginScreen.ShowStartingBoonReceipt(receiptOverlay, submission);

            foreach (Vector2I resolution in new[] { hd720, uhd4k })
            {
                display.ApplySettings(
                    new DisplaySettingsService.DisplaySettings(resolution, false),
                    Root
                );
                await WaitForResolution(resolution);
                await ToSignal(this, SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using Image receiptImage = Root.GetTexture().GetImage();
                _test.Eq(receiptImage.GetSize(), resolution, "Receipt capture must match requested resolution.");
                string path = Path.Combine(
                    outputDirectory,
                    $"human-boon-receipt-{resolution.X}x{resolution.Y}.png"
                );
                _test.Eq(receiptImage.SavePng(path), Error.Ok, "The production receipt overlay capture should save.");
                ConsoleProcessOutput.WriteStandard($"HUMAN_BOON_RECEIPT_CAPTURE={path}");
            }
        }
        catch (Exception error)
        {
            _test.Fail(error.ToString());
        }
        finally
        {
            receiptOverlay?.QueueFree();
            presetPicker?.QueueFree();
            r1Window?.QueueFree();
            window?.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
            RequestTestExit(_test.Finish("Human starting boon creation native preview capture"));
        }
    }

    private async Task WaitForResolution(Vector2I expected)
    {
        for (int frame = 0; frame < 120; frame++)
        {
            if (Root.Size == expected)
                return;
            await ToSignal(this, SignalName.ProcessFrame);
        }
        throw new TimeoutException($"Native window did not reach {expected}.");
    }

    private async Task WaitForStableAttributeLabels(
        CharacterCreationWindow window,
        IReadOnlyDictionary<StringName, int> expected
    )
    {
        string[] labelPaths =
        {
            "%StrengthValueLabel",
            "%AgilityValueLabel",
            "%ConstitutionValueLabel",
            "%PerceptionValueLabel",
            "%IntelligenceValueLabel",
            "%WillpowerValueLabel",
        };
        string[] attributeIds =
        {
            "strength", "agility", "constitution", "perception", "intelligence", "willpower",
        };
        int stableFrames = 0;
        for (int frame = 0; frame < 180; frame++)
        {
            bool allMatch = true;
            for (int index = 0; index < labelPaths.Length; index++)
            {
                var attributeId = new StringName(attributeIds[index]);
                if (!expected.TryGetValue(attributeId, out int value)
                    || window.GetNode<Label>(labelPaths[index]).Text != value.ToString())
                {
                    allMatch = false;
                    break;
                }
            }
            stableFrames = allMatch ? stableFrames + 1 : 0;
            if (stableFrames >= 10)
                return;
            await ToSignal(this, SignalName.ProcessFrame);
        }
        throw new TimeoutException("The six displayed attributes did not settle to the persisted RAW values.");
    }

    private void AssertCreationRawUnchanged(
        CharacterCreationWindow window,
        IReadOnlyDictionary<StringName, int> expected,
        int rerollCount,
        Vector2I resolution
    )
    {
        _test.Eq(window._reroll_count, rerollCount, $"Resizing to {resolution} must not consume a reroll.");
        _test.Eq(window._rolled_attributes.Count, expected.Count, $"Resizing to {resolution} must preserve all six RAW values.");
        foreach (KeyValuePair<StringName, int> attribute in expected)
            _test.Eq(
                window._rolled_attributes[attribute.Key],
                attribute.Value,
                $"Resizing to {resolution} must not reroll {attribute.Key}."
            );
    }

    private static string ResolveCaptureDirectory()
    {
        string configured = OS.GetEnvironment("MAGIC_HUMAN_BOON_CAPTURE_DIR").Trim();
        string directory = configured.Length > 0
            ? configured
            : Path.Combine(
                Path.GetTempPath(),
                "magic-animation",
                "human-boons-20261015",
                "captures"
            );
        if (!Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("MAGIC_HUMAN_BOON_CAPTURE_DIR must be an absolute path.");
        string fullDirectory = Path.GetFullPath(directory);
        string projectRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(ProjectSettings.GlobalizePath("res://"))
        );
        string projectPrefix = projectRoot + Path.DirectorySeparatorChar;
        if (fullDirectory.StartsWith(projectPrefix, StringComparison.OrdinalIgnoreCase)
            || string.Equals(fullDirectory, projectRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Native preview captures must stay outside the repository.");
        Directory.CreateDirectory(fullDirectory);
        return fullDirectory;
    }
}
