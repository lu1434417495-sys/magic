using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class run_storm_walker_item_icons_native_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    private static readonly IconExpectation[] ExpectedIcons =
    {
        new("head", "armor_storm_walker_head", "item.storm_walker.head"),
        new("body", "armor_storm_walker_body", "item.storm_walker.body"),
        new("hands", "armor_storm_walker_hands", "item.storm_walker.hands"),
        new("feet", "armor_storm_walker_feet", "item.storm_walker.feet"),
        new("cloak", "acc_storm_walker_cloak_6", "item.storm_walker.cloak"),
        new(
            "necklace",
            "acc_storm_walker_necklace_6",
            "item.storm_walker.necklace"
        ),
        new("ring_1", "acc_storm_walker_ring_1_6", "item.storm_walker.ring_1"),
        new("ring_2", "acc_storm_walker_ring_2_6", "item.storm_walker.ring_2"),
        new(
            "trinket",
            "acc_storm_walker_trinket_6",
            "item.storm_walker.trinket"
        ),
        new("badge", "acc_storm_walker_badge_6", "item.storm_walker.badge"),
    };

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        PartyWarehouseWindow window = null;
        Control overview = null;
        try
        {
            Root.ContentScaleSize = new Vector2I(1280, 720);
            Root.Size = new Vector2I(1280, 720);

            ContentSnapshot content = GameSessionTestFactory.GetProcessSnapshot();
            IReadOnlyList<ItemDefinition> definitions = ResolveFormalDefinitions(content);
            WarehouseWindowData windowData = BuildWindowData(definitions);
            string captureDirectory = ResolveCaptureDirectory();

            window = GD.Load<PackedScene>("res://scenes/ui/party_warehouse_window.tscn")
                .Instantiate<PartyWarehouseWindow>();
            window.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            Root.AddChild(window);
            await Frames();

            window.ShowWarehouse(windowData);
            await Frames();
            _test.True(window.Visible, "风暴行者十件装备应进入正式共享仓库窗口。 ");
            _test.Eq(window.stack_list.ItemCount, ExpectedIcons.Length, "仓库应逐项列出风暴行者十件装备。 ");

            var presentedTextures = new List<Texture2D>(ExpectedIcons.Length);
            var textureInstanceIds = new HashSet<ulong>();
            for (int index = 0; index < ExpectedIcons.Length; index++)
            {
                IconExpectation expected = ExpectedIcons[index];
                ItemDefinition definition = definitions[index];
                await SelectWarehouseEntry(window, index);

                Texture2D presented = window.item_icon.Texture;
                Texture2D canonical = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                    window,
                    expected.IconAssetId
                );
                _test.True(presented != null, $"{definition.DisplayName} 的正式仓库详情应显示图标。 ");
                _test.True(canonical != null, $"{expected.IconAssetId} 应解析为正式 Texture2D。 ");
                _test.Eq(
                    presented?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"{definition.DisplayName} 的仓库详情应消费其 canonical 图标 ID。"
                );
                _test.Eq(
                    canonical?.ResourcePath ?? "",
                    expected.ResourcePath,
                    $"{expected.IconAssetId} 应指向风暴行者套装的正式贴图路径。"
                );
                _test.True(
                    window.details_label.Text.Contains(definition.DisplayName, StringComparison.Ordinal),
                    $"选择索引 {index} 后仓库详情应对应 {definition.DisplayName}。"
                );
                _test.True(
                    window.item_icon.GetParent<Control>().Visible,
                    $"{definition.DisplayName} 的 96x96 图标框应可见。"
                );
                Control iconFrame = window.item_icon.GetParent<Control>();
                _test.True(
                    Mathf.IsEqualApprox(iconFrame.Size.X, 96.0f)
                        && Mathf.IsEqualApprox(iconFrame.Size.Y, 96.0f),
                    $"{definition.DisplayName} 的正式详情图标外框应为 96x96，实际 {iconFrame.Size}。"
                );
                _test.True(
                    Mathf.IsEqualApprox(window.item_icon.Size.X, 94.0f)
                        && Mathf.IsEqualApprox(window.item_icon.Size.Y, 94.0f)
                        && iconFrame.GetGlobalRect().Encloses(window.item_icon.GetGlobalRect()),
                    $"{definition.DisplayName} 的贴图应填满扣除四边1px边框后的94x94内容区，实际 {window.item_icon.Size}。"
                );
                _test.True(
                    presented != null && presented.GetWidth() > 0 && presented.GetHeight() > 0,
                    $"{definition.DisplayName} 的正式贴图必须包含有效像素尺寸。"
                );

                if (presented != null)
                {
                    presentedTextures.Add(presented);
                    textureInstanceIds.Add(presented.GetInstanceId());
                }

                if (!string.IsNullOrEmpty(captureDirectory))
                {
                    await Capture(
                        captureDirectory,
                        $"storm_walker_{expected.Slot}_warehouse_detail_1280x720.png"
                    );
                }
            }

            _test.Eq(
                textureInstanceIds.Count,
                ExpectedIcons.Length,
                "风暴行者十件装备应解析为十张不同的 canonical Texture2D，而不是复用默认图标。"
            );

            if (!string.IsNullOrEmpty(captureDirectory))
            {
                window.HideWindow();
                overview = BuildOverview(definitions, presentedTextures);
                Root.AddChild(overview);
                overview.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                await Frames();
                await Capture(
                    captureDirectory,
                    "storm_walker_item_icons_96_64_overview_1280x720.png"
                );
            }
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled storm walker item icon exception: {exception}");
        }
        finally
        {
            overview?.QueueFree();
            if (window != null)
            {
                window.HideWindow();
                window.QueueFree();
            }
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
            RequestTestExit(_test.Finish("Storm Walker item icons native regression"));
        }
    }

    private IReadOnlyList<ItemDefinition> ResolveFormalDefinitions(ContentSnapshot content)
    {
        var result = new List<ItemDefinition>(ExpectedIcons.Length);
        var iconIds = new HashSet<StringName>();
        foreach (IconExpectation expected in ExpectedIcons)
        {
            bool found = content.Items.TryGetValue(expected.ItemId, out ItemDefinition definition);
            _test.True(found, $"正式 ContentSnapshot 应包含 {expected.ItemId}。 ");
            if (!found || definition == null)
                continue;

            _test.Eq(
                definition.IconAssetId,
                expected.IconAssetId.ToString(),
                $"{expected.ItemId} 应绑定独立的风暴行者图标 ID。"
            );
            _test.True(
                definition.IconAssetId != EngineAssetIds.DefaultItemIcon,
                $"{expected.ItemId} 不得继续使用默认物品图标。"
            );
            _test.True(
                iconIds.Add(new StringName(definition.IconAssetId)),
                $"{definition.IconAssetId} 不得被风暴行者套装其他部件重复使用。"
            );
            result.Add(definition);
        }
        _test.Eq(result.Count, ExpectedIcons.Length, "应从正式快照解析全部十件风暴行者装备。 ");
        return result;
    }

    private static WarehouseWindowData BuildWindowData(
        IReadOnlyList<ItemDefinition> definitions
    )
    {
        var entries = new List<WarehouseInventoryEntrySnapshot>(definitions.Count);
        for (int index = 0; index < definitions.Count; index++)
        {
            ItemDefinition definition = definitions[index];
            entries.Add(
                new WarehouseInventoryEntrySnapshot
                {
                    ItemId = definition.ItemId,
                    DisplayName = definition.DisplayName,
                    Description = definition.Description,
                    Icon = definition.IconAssetId,
                    Quantity = 1,
                    TotalQuantity = 1,
                    IsStackable = false,
                    StackLimit = 1,
                    ItemCategory = definition.ItemCategory,
                    IsSkillBook = false,
                    GrantedSkillId = "",
                    GrantedSkillName = "",
                    StorageMode = "instance",
                    InstanceId = $"test_storm_walker_icon_{ExpectedIcons[index].Slot}",
                    Rarity = 4,
                    CurrentDurability = 200,
                    HasEquipmentInstance = true,
                }
            );
        }

        return new WarehouseWindowData(
            "风暴行者套装图标验收",
            "正式 ContentSnapshot · PartyWarehouseWindow",
            "十件装备 · 逐项检查 96x96 详情图标",
            "只读视觉验收，不写入玩家仓库",
            new WarehouseWindowSnapshot(
                true,
                entries.Count,
                entries.Count,
                0,
                false,
                "风暴行者图标验收",
                "",
                Array.Empty<WarehouseTargetMemberSnapshot>(),
                entries
            )
        );
    }

    private async Task SelectWarehouseEntry(PartyWarehouseWindow window, int index)
    {
        window.stack_list.Select(index);
        window.stack_list.EmitSignal(ItemList.SignalName.ItemSelected, index);
        await Frames(3);
    }

    private static Control BuildOverview(
        IReadOnlyList<ItemDefinition> definitions,
        IReadOnlyList<Texture2D> textures
    )
    {
        var background = new ColorRect
        {
            Color = new Color(0.035f, 0.055f, 0.086f, 1.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        background.AddChild(center);

        var layout = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(1160, 680),
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        layout.AddThemeConstantOverride("separation", 10);
        center.AddChild(layout);

        var title = new Label
        {
            Text = "风暴行者十件套 · 正式仓库绑定图标 96 / 64 可读性总览",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        layout.AddChild(title);

        var grid = new GridContainer
        {
            Columns = 5,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 10);
        layout.AddChild(grid);

        for (int index = 0; index < definitions.Count && index < textures.Count; index++)
        {
            var card = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(214, 258),
                Alignment = BoxContainer.AlignmentMode.Center,
            };
            card.AddThemeConstantOverride("separation", 5);
            grid.AddChild(card);

            var iconRow = new HBoxContainer
            {
                CustomMinimumSize = new Vector2(214, 108),
                Alignment = BoxContainer.AlignmentMode.Center,
            };
            iconRow.AddThemeConstantOverride("separation", 12);
            card.AddChild(iconRow);
            iconRow.AddChild(BuildOverviewIcon(textures[index], 96));
            iconRow.AddChild(BuildOverviewIcon(textures[index], 64));

            var sizes = new Label
            {
                Text = "96px        64px",
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            sizes.AddThemeFontSizeOverride("font_size", 12);
            card.AddChild(sizes);

            var name = new Label
            {
                Text = definitions[index].DisplayName,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            name.AddThemeFontSizeOverride("font_size", 16);
            card.AddChild(name);

            var id = new Label
            {
                Text = ExpectedIcons[index].IconAssetId,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            id.AddThemeFontSizeOverride("font_size", 11);
            card.AddChild(id);
        }
        return background;
    }

    private static TextureRect BuildOverviewIcon(Texture2D texture, int size)
    {
        return new TextureRect
        {
            CustomMinimumSize = new Vector2(size, size),
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    private string ResolveCaptureDirectory()
    {
        if (DisplayServer.GetName() == "headless")
            return "";
        string configured = OS.GetEnvironment("MAGIC_STORM_WALKER_ICON_CAPTURE_DIR").Trim();
        if (string.IsNullOrEmpty(configured))
            return "";
        if (!Path.IsPathFullyQualified(configured))
            throw new InvalidOperationException(
                "MAGIC_STORM_WALKER_ICON_CAPTURE_DIR must be an absolute path."
            );

        string captureDirectory = Path.GetFullPath(configured).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar
        );
        string projectDirectory = Path.GetFullPath(ProjectSettings.GlobalizePath("res://"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (
            string.Equals(captureDirectory, projectDirectory, StringComparison.OrdinalIgnoreCase)
            || captureDirectory.StartsWith(
                projectDirectory + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "MAGIC_STORM_WALKER_ICON_CAPTURE_DIR must remain outside the repository."
            );
        }

        Directory.CreateDirectory(captureDirectory);
        return captureDirectory;
    }

    private async Task Capture(string directory, string fileName)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = Root.GetTexture().GetImage();
        string path = Path.Combine(directory, fileName);
        _test.Eq(image.SavePng(path), Error.Ok, $"保存风暴行者装备图标原生截图 {fileName}。 ");
        ConsoleProcessOutput.WriteStandard($"STORM_WALKER_ITEM_ICON_CAPTURE={path}");
    }

    private async Task Frames(int count = 6)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private sealed record IconExpectation(
        string Slot,
        StringName ItemId,
        StringName IconAssetId
    )
    {
        internal string ResourcePath =>
            $"res://assets/main/items/storm_walker_set/{Slot}.png";
    }
}
