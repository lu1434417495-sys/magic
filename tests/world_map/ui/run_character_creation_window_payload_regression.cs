using System;
using System.Threading.Tasks;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

public partial class run_character_creation_window_payload_regression : LifecycleTestSceneTree
{
    private static readonly PackedScene CharacterCreationScene = GD.Load<PackedScene>(
        "res://scenes/ui/character_creation_window.tscn"
    );

    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        try
        {
            await TestConfirmationPayloadIncludesRolledAttributesAndIdentity();
            await TestIdentityCardsPopulate();
            await TestHumanOriginSelectionContract();
            await TestReversibleBackNavigationPreservesRoll();
            await TestResponsiveLayoutAcrossDisplaySizes();
        }
        catch (Exception ex)
        {
            _test.Fail(ex.ToString());
        }
        finally
        {
            RequestTestExit(_test.Finish("Character creation window payload regression"));
        }
    }

    private async Task TestConfirmationPayloadIncludesRolledAttributesAndIdentity()
    {
        CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        await ToSignal(this, SignalName.ProcessFrame);

        GameSession gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
        _test.True(gameSession != null, "建卡窗口回归应能取得 canonical GameSession。");
        GameContentCatalog contentCatalog = gameSession?.GetContentCatalogTyped();
        _test.True(contentCatalog != null, "建卡窗口回归应注入当前 process content catalog。");
        if (contentCatalog != null)
            window.SetContentCatalog(contentCatalog);

        GDictionary capturedPayload = null;
        window.character_confirmed += payload => capturedPayload = payload;

        window.ShowWindow();
        _test.True(window.name_phase.IsVisibleInTree(), "创建初始阶段应只展示姓名输入。");
        AssertUnrevealedContentHidden(window, "属性", "种族", "亚种", "出身", "年龄", "身份");
        window.name_input.Text = "Payload Probe";
        window._on_name_confirmed();
        AssertUnrevealedContentHidden(window, "种族", "亚种", "出身", "年龄", "身份");
        window._enter_race_phase();
        window._enter_age_phase();
        window._enter_identity_options_phase();
        window._on_confirm_pressed();

        _test.True(capturedPayload != null, "建卡确认应发出 payload。");
        _test.Eq(DictString(capturedPayload, "display_name"), "Payload Probe", "建卡 payload 应保留输入角色名。");
        foreach (string attributeId in new[]
        {
            "strength",
            "agility",
            "constitution",
            "perception",
            "intelligence",
            "willpower",
        })
        {
            _test.True(
                DictInt(capturedPayload, attributeId) >= 4,
                $"建卡 payload 应包含有效属性：{attributeId}。"
            );
        }
        _test.True(DictStringName(capturedPayload, "race_id") != "", "建卡 payload 应包含 race_id。");
        _test.True(DictStringName(capturedPayload, "subrace_id") != "", "建卡 payload 应包含 subrace_id。");
        _test.True(DictStringName(capturedPayload, "origin_id") != "", "默认人类建卡 payload 应包含 origin_id。");
        _test.True(DictStringName(capturedPayload, "natural_age_stage_id") != "", "建卡 payload 应包含 age stage。");

        window.QueueFree();
        await ToSignal(this, SignalName.ProcessFrame);
    }

    private async Task TestIdentityCardsPopulate()
    {
        CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        await ToSignal(this, SignalName.ProcessFrame);

        GameSession gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
        GameContentCatalog contentCatalog = gameSession?.GetContentCatalogTyped();
        if (contentCatalog != null)
            window.SetContentCatalog(contentCatalog);

        window.ShowWindow();
        window.name_input.Text = "Card Probe";
        window._on_name_confirmed();
        window._enter_race_phase();
        _test.True(
            window.race_card_flow.GetChildCount() > 0,
            "进入种族阶段后应渲染至少一张种族卡片。"
        );
        for (int i = 0; i < 5; i++) await ToSignal(this, SignalName.ProcessFrame);
        Control panel = window.GetNode<Control>("CenterContainer/Panel");
        _test.True(panel.GetGlobalRect().Position.Y >= 0 && panel.GetGlobalRect().End.Y <= window.Size.Y + 1,
            "完整种族列表不应把建卡弹窗撑出屏幕。");
        _test.True(window.race_next_button.GetGlobalRect().End.Y <= window.Size.Y,
            "种族页下一步按钮必须始终留在屏幕内。");
        var scroll = window.race_phase.GetNode<ScrollContainer>("BodyScroll");
        _test.True(scroll.Size.Y > 100, "种族卡片区应获得可滚动的有效高度。");

        var input = new E2eInputDriver(this, new E2eWait(this));
        var firstChoice = window.race_card_flow.GetChild<PanelContainer>(0).GetNode<Button>("Select");
        StringName originalRace = window._selected_race_id;
        await input.ClickAsync(firstChoice);
        StringName clickedRace = window._selected_race_id;
        _test.True(clickedRace != originalRace, "点击种族选项应穿过展示文字并切换正式身份选择。");
        await input.ClickAsync(window.race_card_flow.GetChild<PanelContainer>(0).GetNode<Button>("Select"));
        _test.Eq(window._selected_race_id, clickedRace, "再次点击已选种族不应取消选择。");

        var secondChoice = window.race_card_flow.GetChild<PanelContainer>(1).GetNode<Button>("Select");
        secondChoice.GrabFocus();
        await input.TapKeyAsync(Key.Space);
        _test.True(window._selected_race_id != clickedRace, "键盘确认应能切换种族选项。");
        _test.True(window._build_selected_identity_payload().Count > 0,
            "鼠标和键盘选择后仍应生成有效的创建身份 payload。");

        window._enter_age_phase();
        _test.True(
            window.age_stage_card_flow.GetChildCount() > 0,
            "进入年龄阶段后应渲染至少一张阶段卡片。"
        );

        int cancelledCount = 0;
        window.cancelled += () => cancelledCount++;
        for (int i = 0; i < 3; i++) await ToSignal(this, SignalName.ProcessFrame);
        await input.ClickAsync(window.age_cancel_button);
        _test.Eq(cancelledCount, 1, "当前阶段的放弃创建应发出一次取消信号。");
        _test.False(window.Visible, "放弃创建后应关闭创建界面。");

        window.QueueFree();
        await ToSignal(this, SignalName.ProcessFrame);
    }

    private async Task TestHumanOriginSelectionContract()
    {
        CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        await ToSignal(this, SignalName.ProcessFrame);

        GameSession gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
        GameContentCatalog contentCatalog = gameSession?.GetContentCatalogTyped();
        _test.True(contentCatalog != null, "出身 UI 回归应取得正式 content catalog。");
        if (contentCatalog == null)
        {
            window.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
            return;
        }

        window.SetContentCatalog(contentCatalog);
        window.ShowWindow();
        window.name_input.Text = "出身预览";
        window._on_name_confirmed();
        foreach (StringName attributeId in new StringName[]
        {
            "strength", "agility", "constitution", "perception", "intelligence", "willpower",
        })
            window._rolled_attributes[attributeId] = 8;
        window._select_race_card("human");
        window._enter_race_phase();

        ProgressionIdentityCatalogData identity = contentCatalog.GetProgressionIdentityCatalogTyped();
        var humanOrigins = CharacterCreationIdentityOptionService.CollectOriginIdsForRace(
            identity,
            "human"
        );
        _test.Eq(humanOrigins.Count, 6, "人类建卡应显示六个互斥出身。");
        _test.True(window.origin_variant_button.GetParent<Control>().Visible, "人类应显示独立出身下拉。");
        _test.Eq(window.origin_variant_button.ItemCount, 6, "出身下拉应完整投影六项正式内容。");
        _test.True(window.race_preview_label.Text.Contains("六项基础属性任选一项 +1"),
            "自由民在种族阶段应说明尚待选择的单次属性加成。");
        _test.Eq(CountOccurrences(window._build_attribute_preview_text(), " -> "), 1,
            "自由民属性预览应只增加一个基础属性点。");
        window._enter_identity_options_phase();
        await WaitFrames(2);
        _test.True(
            window.identity_options_label.Text.Contains("获得的技能熟练度翻倍")
                && window.identity_options_label.Text.Contains("所有来源"),
            "人类身份摘要应明确说明人类多才作用于所有技能熟练度来源。"
        );
        string selectedAttributeBonus =
            $"{CharacterAttributeDisplayText.GetLabel(window._selected_versatility_pick)} +1";
        _test.Eq(
            CountOccurrences(window.identity_options_label.Text, selectedAttributeBonus),
            1,
            "自由民最终摘要应只显示一次已选属性加成。"
        );
        await CaptureOriginWindow(window, "freeman");

        int choiceOriginCount = 0;
        StringName fixedOriginId = "";
        foreach (StringName originId in humanOrigins)
        {
            OriginDefinition origin = identity.OriginDefs[originId];
            if (origin.AllowsAttributeChoice)
                choiceOriginCount++;
            else if (fixedOriginId == (StringName)"")
                fixedOriginId = originId;
        }
        _test.Eq(choiceOriginCount, 1, "六个出身中应只有自由民允许自选属性。");
        int fixedOriginIndex = FindOptionIndex(window.origin_variant_button, fixedOriginId);
        _test.True(fixedOriginIndex >= 0, "出身下拉应包含固定属性出身。");
        if (fixedOriginIndex >= 0)
            window._on_origin_variant_selected(fixedOriginIndex);
        GDictionary fixedPayload = window._build_selected_identity_payload();
        _test.Eq(DictStringName(fixedPayload, "origin_id"), fixedOriginId,
            "切换出身后 payload 应保留正式 origin_id。");
        _test.Eq(DictStringName(fixedPayload, "versatility_pick"), new StringName(""),
            "固定属性出身不得保留自选属性。");
        _test.False(window.versatility_variant_button.GetParent<Control>().Visible,
            "固定属性出身应隐藏适应属性选择。");
        _test.True(window.race_preview_label.Text.Contains(identity.OriginDefs[fixedOriginId].DisplayName),
            "种族阶段预览应显示当前出身名称。");
        AttributeModifierDefinition fixedBaseModifier = null;
        foreach (AttributeModifierDefinition modifier in identity.OriginDefs[fixedOriginId].AttributeModifiers)
        {
            if (modifier != null && UnitBaseAttributes.IsBaseAttributeId(modifier.AttributeId))
            {
                fixedBaseModifier = modifier;
                break;
            }
        }
        _test.True(fixedBaseModifier != null, "固定出身应声明唯一基础属性修正。");
        if (fixedBaseModifier != null)
        {
            string fixedAttributeText = $"{CharacterAttributeDisplayText.GetLabel(fixedBaseModifier.AttributeId)} {fixedBaseModifier.GetValueForRank(1):+0;-0;0}";
            _test.True(window.race_preview_label.Text.Contains(fixedAttributeText),
                "种族阶段应明确显示固定出身的基础属性加成。");
            _test.Eq(CountOccurrences(window._build_attribute_preview_text(), " -> "), 1,
                "固定出身属性预览应只增加一个基础属性点。");
        }
        await WaitFrames(2);
        await CaptureOriginWindow(window, "fixed");

        StringName nonHumanRaceId = "";
        foreach (StringName raceId in CharacterCreationIdentityOptionService.CollectCreationRaceIds(identity))
        {
            if (raceId != (StringName)"human"
                && CharacterCreationIdentityOptionService.CollectOriginIdsForRace(identity, raceId).Count == 0)
            {
                nonHumanRaceId = raceId;
                break;
            }
        }
        _test.True(nonHumanRaceId != (StringName)"", "正式内容应有无出身候选的非人类种族用于边界回归。");
        if (nonHumanRaceId != (StringName)"")
        {
            window._select_race_card(nonHumanRaceId);
            GDictionary nonHumanPayload = window._build_selected_identity_payload();
            _test.False(window.origin_variant_button.GetParent<Control>().Visible,
                "无候选出身的非人类应隐藏出身下拉。");
            _test.Eq(window._selected_origin_id, new StringName(""), "非人类选择应清空 origin_id。");
            _test.Eq(window._selected_versatility_pick, new StringName(""),
                "非人类选择应同时清空自选属性。");
            _test.Eq(DictStringName(nonHumanPayload, "origin_id"), new StringName(""),
                "非人类 payload 不应伪造出身。");
        }

        window.QueueFree();
        await ToSignal(this, SignalName.ProcessFrame);
    }

    private async Task TestReversibleBackNavigationPreservesRoll()
    {
        CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
        Root.AddChild(window);
        try
        {
            await ToSignal(this, SignalName.ProcessFrame);
            GameSession gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
            GameContentCatalog contentCatalog = gameSession?.GetContentCatalogTyped();
            if (contentCatalog != null)
                window.SetContentCatalog(contentCatalog);

            var draft = new CharacterCreationDraft();
            window.BindDraft(draft);
            window.ShowWindow();
            window.name_input.Text = "初始旅者";
            window._on_name_confirmed();

            var initialRaw = new System.Collections.Generic.Dictionary<StringName, int>(window._rolled_attributes);
            int initialRerollCount = window._reroll_count;
            _test.Eq(initialRaw.Count, 6, "进入属性页后应具备六项基础属性。");
            _test.Eq(initialRerollCount, 0, "首次进入属性页不应消耗重掷次数。");

            window._enter_race_phase();
            window._enter_age_phase();
            window._enter_identity_options_phase();
            _test.True(window.identity_options_phase.Visible, "应到达最终确认页。");

            window.options_back_button.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.age_phase.Visible, "options_back_button 应返回年龄阶段。");

            window.age_back_button.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.race_phase.Visible, "age_back_button 应返回种族阶段。");

            window.race_back_button.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.attribute_phase.Visible, "race_back_button 应返回属性阶段。");

            window.attribute_back_button.EmitSignal(Button.SignalName.Pressed);
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.name_phase.Visible, "attribute_back_button 应返回姓名阶段。");
            _test.Eq(window.name_input.Text, "初始旅者", "返回姓名阶段应保留原有角色名。");

            window.name_input.Text = "改名旅者";
            window._on_name_confirmed();
            await ToSignal(this, SignalName.ProcessFrame);
            _test.True(window.attribute_phase.Visible, "改名确认后应回到属性阶段。");
            _test.Eq(window._player_name, "改名旅者", "改名确认后应更新角色名。");
            _test.Eq(window._reroll_count, initialRerollCount, "返回修改姓名再确认不得消耗重掷次数。");
            _test.Eq(draft.RerollCount, initialRerollCount, "draft 中的重掷次数应保持不变。");
            foreach (var pair in initialRaw)
            {
                _test.Eq(
                    window._rolled_attributes[pair.Key],
                    pair.Value,
                    $"返回修改姓名不得改变已掷属性 {pair.Key}。"
                );
            }
        }
        finally
        {
            window.QueueFree();
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private static int FindOptionIndex(OptionButton button, StringName id)
    {
        for (int index = 0; index < button.ItemCount; index++)
        {
            if (UiOptionButtonUtils.GetIdAt(button, index) == id)
                return index;
        }
        return -1;
    }

    private static int CountOccurrences(string text, string value)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(value))
            return 0;
        int count = 0;
        int start = 0;
        while ((start = text.IndexOf(value, start, StringComparison.Ordinal)) >= 0)
        {
            count++;
            start += value.Length;
        }
        return count;
    }

    private async Task TestResponsiveLayoutAcrossDisplaySizes()
    {
        Vector2I originalSize = Root.Size;
        Vector2I originalContentScaleSize = Root.ContentScaleSize;
        Window.ModeEnum originalMode = Root.Mode;
        try
        {
            foreach (Vector2I physicalSize in new[] { new Vector2I(1280, 720), new Vector2I(3840, 2160) })
            {
                new DisplaySettingsService().ApplySettings(
                    new DisplaySettingsService.DisplaySettings(physicalSize, false),
                    Root
                );
                await ToSignal(this, SignalName.ProcessFrame);

                CharacterCreationWindow window = CharacterCreationScene.Instantiate<CharacterCreationWindow>();
                Root.AddChild(window);
                try
                {
                    await ToSignal(this, SignalName.ProcessFrame);
                    GameSession gameSession = Root.GetNodeOrNull<GameSession>("GameSession");
                    GameContentCatalog contentCatalog = gameSession?.GetContentCatalogTyped();
                    _test.True(contentCatalog != null, $"{physicalSize} 建卡布局应取得正式 content catalog。");
                    if (contentCatalog != null)
                        window.SetContentCatalog(contentCatalog);

                    window.ShowWindow();
                    await WaitFrames(2);
                    AssertPhaseActionsInsideViewport(
                        window,
                        new Control[] { window.name_cancel_button, window.name_confirm_button },
                        $"{physicalSize} 姓名阶段操作行"
                    );

                    window.name_input.Text = "Layout Probe";
                    window._on_name_confirmed();
                    await WaitFrames(2);
                    AssertAttributeRowsAndActions(window, physicalSize);

                    window._enter_race_phase();
                    await WaitFrames(2);
                    await AssertControlReachableInScroll(
                        window.race_phase,
                        window.origin_variant_button,
                        $"{physicalSize} 出身下拉"
                    );
                    await CaptureOriginWindow(window, "race-freeman");
                    AssertPhaseActionsInsideViewport(
                        window,
                        new Control[] { window.race_cancel_button, window.race_next_button },
                        $"{physicalSize} 种族阶段操作行"
                    );

                    window._enter_age_phase();
                    await WaitFrames(2);
                    AssertPhaseActionsInsideViewport(
                        window,
                        new Control[] { window.age_cancel_button, window.age_next_button },
                        $"{physicalSize} 年龄阶段操作行"
                    );

                    window._enter_identity_options_phase();
                    await WaitFrames(2);
                    _test.Eq(window.versatility_variant_button.ItemCount, 6,
                        $"{physicalSize} 自由民应提供全部六项基础属性选择。");
                    await AssertControlReachableInScroll(
                        window.identity_options_phase,
                        window.versatility_variant_button,
                        $"{physicalSize} 适应属性下拉"
                    );
                    AssertPhaseActionsInsideViewport(
                        window,
                        new Control[] { window.options_cancel_button, window.final_confirm_button },
                        $"{physicalSize} 身份摘要操作行"
                    );
                }
                finally
                {
                    window.QueueFree();
                    await ToSignal(this, SignalName.ProcessFrame);
                }
            }
        }
        finally
        {
            Root.Mode = Window.ModeEnum.Windowed;
            Root.ContentScaleSize = originalContentScaleSize;
            Root.Size = originalSize;
            Root.Mode = originalMode;
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private void AssertAttributeRowsAndActions(CharacterCreationWindow window, Vector2I physicalSize)
    {
        var scroll = window.attribute_phase.GetNode<ScrollContainer>("BodyScroll");
        Rect2 scrollRect = scroll.GetGlobalRect();
        foreach (string rowName in new[]
        {
            "%StrengthRow",
            "%AgilityRow",
            "%ConstitutionRow",
            "%PerceptionRow",
            "%IntelligenceRow",
            "%WillpowerRow",
        })
        {
            Rect2 rowRect = window.GetNode<PanelContainer>(rowName).GetGlobalRect();
            _test.True(rowRect.Size.X > 0 && rowRect.Size.Y > 0,
                $"{physicalSize} 属性行应有有效尺寸：{rowName}。");
            _test.True(rowRect.Position.X >= scrollRect.Position.X - 1
                && rowRect.Position.Y >= scrollRect.Position.Y - 1
                && rowRect.End.X <= scrollRect.End.X + 1
                && rowRect.End.Y <= scrollRect.End.Y + 1,
                $"{physicalSize} 六项属性行都应处于 BodyScroll 可视区：{rowName}。"
            );
        }
        AssertPhaseActionsInsideViewport(
            window,
            new Control[]
            {
                window.reroll_button,
                window.stop_button,
                window.attribute_cancel_button,
                window.confirm_button,
            },
            $"{physicalSize} 属性阶段操作行"
        );
    }

    private async Task AssertControlReachableInScroll(
        Control phase,
        Control control,
        string label
    )
    {
        var scroll = phase.GetNode<ScrollContainer>("BodyScroll");
        _test.True(control.IsVisibleInTree(), $"{label} 应显示。");
        _test.True(control.GetGlobalRect().Size.X > 0 && control.GetGlobalRect().Size.Y > 0,
            $"{label} 应有有效尺寸。");
        scroll.EnsureControlVisible(control);
        await WaitFrames(2);
        Rect2 scrollRect = scroll.GetGlobalRect();
        Rect2 controlRect = control.GetGlobalRect();
        _test.True(
            controlRect.Position.X >= scrollRect.Position.X - 1
                && controlRect.Position.Y >= scrollRect.Position.Y - 1
                && controlRect.End.X <= scrollRect.End.X + 1
                && controlRect.End.Y <= scrollRect.End.Y + 1,
            $"{label} 应能通过正文滚动完整显示。"
        );
    }

    private async Task CaptureOriginWindow(CharacterCreationWindow window, string branch)
    {
        string directory = OS.GetEnvironment("MAGIC_CHARACTER_CREATION_ORIGIN_CAPTURE_DIR");
        if (DisplayServer.GetName() == "headless" || string.IsNullOrWhiteSpace(directory))
            return;
        System.IO.Directory.CreateDirectory(directory);
        await WaitFrames(2);
        using Image image = window.GetViewport().GetTexture().GetImage();
        string fileName = $"character-creation-origin-{branch}-{image.GetWidth()}x{image.GetHeight()}.png";
        _test.Eq(
            image.SavePng(System.IO.Path.Combine(directory, fileName)),
            Error.Ok,
            $"保存{branch}出身原生窗口截图。"
        );
    }

    private void AssertPhaseActionsInsideViewport(
        CharacterCreationWindow window,
        Control[] controls,
        string label
    )
    {
        Rect2 viewportRect = window.GetViewport().GetVisibleRect();
        foreach (Control control in controls)
        {
            Rect2 rect = control.GetGlobalRect();
            _test.True(control.IsVisibleInTree(), $"{label} 应显示 {control.Name}。");
            _test.True(rect.Size.X > 0 && rect.Size.Y > 0,
                $"{label} 的 {control.Name} 应有有效尺寸。");
            _test.True(viewportRect.Encloses(rect),
                $"{label} 的 {control.Name} 应保持在逻辑视口内。");
        }
    }

    private async Task WaitFrames(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(this, SignalName.ProcessFrame);
    }

    private void AssertUnrevealedContentHidden(CharacterCreationWindow window, params string[] hiddenTopics)
    {
        foreach (Node node in window.FindChildren("*", "Control", true, false))
        {
            if (node is not Control control || !control.IsVisibleInTree())
                continue;
            string text = control switch { Label label => label.Text, Button button => button.Text, _ => "" };
            _test.False(text.Contains("上一步") || text.Contains("下一步"),
                "创建界面不应显示向导式上一步 / 下一步导航。");
            foreach (string topic in hiddenTopics)
                _test.False(text.Contains(topic), $"确认当前阶段之前不能预告后续内容：{topic}。");
        }
    }

    private static string DictString(GDictionary data, string key)
    {
        if (data == null || !data.ContainsKey(key))
            return "";
        Variant value = data[key];
        return value.VariantType switch
        {
            Variant.Type.String => value.AsString(),
            Variant.Type.StringName => value.AsStringName().ToString(),
            _ => "",
        };
    }

    private static StringName DictStringName(GDictionary data, string key)
    {
        if (data == null || !data.ContainsKey(key))
            return "";
        Variant value = data[key];
        return value.VariantType switch
        {
            Variant.Type.StringName => value.AsStringName(),
            Variant.Type.String => new StringName(value.AsString()),
            _ => new StringName(""),
        };
    }

    private static int DictInt(GDictionary data, string key)
    {
        if (data == null || !data.ContainsKey(key))
            return 0;
        Variant value = data[key];
        return value.VariantType switch
        {
            Variant.Type.Int => value.AsInt32(),
            Variant.Type.Float => (int)value.AsDouble(),
            _ => 0,
        };
    }
}
