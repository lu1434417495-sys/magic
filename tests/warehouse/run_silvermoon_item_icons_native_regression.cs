using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class run_silvermoon_item_icons_native_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    private static readonly IconExpectation[] ExpectedIcons =
    {
        new("head", "armor_silvermoon_ranger_head", "item.silvermoon_ranger.head"),
        new("body", "armor_silvermoon_ranger_body", "item.silvermoon_ranger.body"),
        new("hands", "armor_silvermoon_ranger_hands", "item.silvermoon_ranger.hands"),
        new("feet", "armor_silvermoon_ranger_feet", "item.silvermoon_ranger.feet"),
        new("cloak", "acc_silvermoon_ranger_cloak", "item.silvermoon_ranger.cloak"),
        new(
            "necklace",
            "acc_silvermoon_ranger_necklace",
            "item.silvermoon_ranger.necklace"
        ),
        new("ring_1", "acc_silvermoon_ranger_ring_1", "item.silvermoon_ranger.ring_1"),
        new("ring_2", "acc_silvermoon_ranger_ring_2", "item.silvermoon_ranger.ring_2"),
        new(
            "trinket",
            "acc_silvermoon_ranger_trinket",
            "item.silvermoon_ranger.trinket"
        ),
        new("badge", "acc_silvermoon_ranger_badge", "item.silvermoon_ranger.badge"),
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
            _test.True(window.Visible, "银月十件装备应进入正式共享仓库窗口。 ");
            _test.Eq(window.OccupiedSlotCount, ExpectedIcons.Length, "仓库应逐项列出银月十件装备。 ");

            var presentedTextures = new List<Texture2D>(ExpectedIcons.Length);
            var textureInstanceIds = new HashSet<ulong>();
            for (int index = 0; index < ExpectedIcons.Length; index++)
            {
                IconExpectation expected = ExpectedIcons[index];
                ItemDefinition definition = definitions[index];
                await SelectWarehouseEntry(window, index);

                PartyWarehouseSlotTile tile = window.GetSlotTileForEntry(index);
                Texture2D tilePresented = tile?.IconTexture;
                Texture2D previewPresented = window.item_icon.Texture;
                Texture2D tooltipPresented = window.hover_tooltip.IconRect.Texture;
                Texture2D canonical = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                    window,
                    expected.IconAssetId
                );
                _test.True(tile != null && tilePresented != null, $"{definition.DisplayName} 的正式方格槽位应显示图标。 ");
                _test.True(previewPresented != null, $"{definition.DisplayName} 的底部选中预览应显示图标。 ");
                _test.True(
                    window.hover_tooltip.Visible && tooltipPresented != null,
                    $"{definition.DisplayName} 的悬停提示卡应可见并显示图标。 "
                );
                _test.True(canonical != null, $"{expected.IconAssetId} 应解析为正式 Texture2D。 ");
                _test.Eq(
                    tilePresented?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"{definition.DisplayName} 的方格槽位应消费其 canonical 图标 ID。"
                );
                _test.Eq(
                    tooltipPresented?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"{definition.DisplayName} 的悬停提示卡应消费其 canonical 图标 ID。"
                );
                _test.Eq(
                    previewPresented?.GetInstanceId() ?? 0UL,
                    canonical?.GetInstanceId() ?? 0UL,
                    $"{definition.DisplayName} 的底部选中预览应消费其 canonical 图标 ID。"
                );
                _test.Eq(
                    window.hover_tooltip.TitleLabel.Text,
                    definition.DisplayName,
                    $"悬停索引 {index} 后提示卡标题应对应 {definition.DisplayName}。"
                );
                _test.True(
                    tile != null
                        && Mathf.IsEqualApprox(tile.Size.X, PartyWarehouseSlotTile.TileSize)
                        && Mathf.IsEqualApprox(tile.Size.Y, PartyWarehouseSlotTile.TileSize),
                    $"{definition.DisplayName} 的方格槽位应为 {PartyWarehouseSlotTile.TileSize}x{PartyWarehouseSlotTile.TileSize} 正方形，实际 {tile?.Size}。"
                );
                Control tooltipIconFrame = window.hover_tooltip.IconFrame;
                _test.True(
                    tooltipIconFrame != null && tooltipIconFrame.Visible,
                    $"{definition.DisplayName} 的悬停提示卡 64x64 图标框应可见。"
                );
                _test.True(
                    tooltipIconFrame != null
                        && Mathf.IsEqualApprox(tooltipIconFrame.Size.X, 64.0f)
                        && Mathf.IsEqualApprox(tooltipIconFrame.Size.Y, 64.0f),
                    $"{definition.DisplayName} 的悬停提示卡图标外框应为 64x64，实际 {tooltipIconFrame?.Size}。"
                );
                _test.True(
                    tooltipIconFrame != null
                        && tooltipIconFrame.GetGlobalRect().Encloses(window.hover_tooltip.IconRect.GetGlobalRect()),
                    $"{definition.DisplayName} 的提示卡贴图应完整位于 64x64 图标框内。"
                );
                _test.True(
                    tilePresented != null && tilePresented.GetWidth() > 0 && tilePresented.GetHeight() > 0,
                    $"{definition.DisplayName} 的正式贴图必须包含有效像素尺寸。"
                );

                if (tilePresented != null)
                {
                    presentedTextures.Add(tilePresented);
                    textureInstanceIds.Add(tilePresented.GetInstanceId());
                }

                if (!string.IsNullOrEmpty(captureDirectory))
                {
                    await Capture(
                        captureDirectory,
                        $"silvermoon_{expected.Slot}_warehouse_detail_1280x720.png"
                    );
                }
            }

            _test.Eq(
                textureInstanceIds.Count,
                ExpectedIcons.Length,
                "银月十件装备应解析为十张不同的 canonical Texture2D，而不是复用默认图标。"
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
                    "silvermoon_item_icons_overview_1280x720.png"
                );
            }
        }
        catch (Exception exception)
        {
            _test.Fail($"Unhandled silvermoon item icon exception: {exception}");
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
            RequestTestExit(_test.Finish("Silvermoon item icons native regression"));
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
                $"{expected.ItemId} 应绑定独立的银月图标 ID。"
            );
            _test.True(
                definition.IconAssetId != EngineAssetIds.DefaultItemIcon,
                $"{expected.ItemId} 不得继续使用默认物品图标。"
            );
            _test.True(
                iconIds.Add(new StringName(definition.IconAssetId)),
                $"{definition.IconAssetId} 不得被银月套装其他部件重复使用。"
            );
            result.Add(definition);
        }
        _test.Eq(result.Count, ExpectedIcons.Length, "应从正式快照解析全部十件银月装备。 ");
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
                    InstanceId = $"test_silvermoon_icon_{ExpectedIcons[index].Slot}",
                    Rarity = 5,
                    CurrentDurability = 100,
                    HasEquipmentInstance = true,
                }
            );
        }

        return new WarehouseWindowData(
            "银月游侠套装图标验收",
            "正式 ContentSnapshot · PartyWarehouseWindow",
            "十件装备 · 逐项检查 96x96 详情图标",
            "只读视觉验收，不写入玩家仓库",
            new WarehouseWindowSnapshot(
                true,
                entries.Count,
                entries.Count,
                0,
                false,
                "银月图标验收",
                "",
                Array.Empty<WarehouseTargetMemberSnapshot>(),
                entries
            )
        );
    }

    private async Task SelectWarehouseEntry(PartyWarehouseWindow window, int index)
    {
        window.SelectEntry(index);
        window.HoverEntry(index);
        await Frames(3);
    }

    private static Control BuildOverview(
        IReadOnlyList<ItemDefinition> definitions,
        IReadOnlyList<Texture2D> textures
    )
    {
        var background = new ColorRect
        {
            Color = new Color(0.063f, 0.09f, 0.133f, 1.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        background.AddChild(center);

        var layout = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(1080, 620),
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        layout.AddThemeConstantOverride("separation", 14);
        center.AddChild(layout);

        var title = new Label
        {
            Text = "银月游侠十件套 · 正式仓库绑定图标总览",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        layout.AddChild(title);

        var grid = new GridContainer
        {
            Columns = 5,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        };
        grid.AddThemeConstantOverride("h_separation", 18);
        grid.AddThemeConstantOverride("v_separation", 14);
        layout.AddChild(grid);

        for (int index = 0; index < definitions.Count && index < textures.Count; index++)
        {
            var card = new VBoxContainer
            {
                CustomMinimumSize = new Vector2(194, 226),
                Alignment = BoxContainer.AlignmentMode.Center,
            };
            card.AddThemeConstantOverride("separation", 6);
            grid.AddChild(card);

            var iconCenter = new CenterContainer
            {
                CustomMinimumSize = new Vector2(194, 108),
            };
            card.AddChild(iconCenter);
            var icon = new TextureRect
            {
                CustomMinimumSize = new Vector2(96, 96),
                Texture = textures[index],
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            iconCenter.AddChild(icon);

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
            id.AddThemeFontSizeOverride("font_size", 12);
            card.AddChild(id);
        }
        return background;
    }

    private string ResolveCaptureDirectory()
    {
        if (DisplayServer.GetName() == "headless")
            return "";
        string configured = OS.GetEnvironment("MAGIC_SILVERMOON_ITEM_ICON_CAPTURE_DIR").Trim();
        if (string.IsNullOrEmpty(configured))
            return "";
        if (!Path.IsPathFullyQualified(configured))
            throw new InvalidOperationException(
                "MAGIC_SILVERMOON_ITEM_ICON_CAPTURE_DIR must be an absolute path."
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
                "MAGIC_SILVERMOON_ITEM_ICON_CAPTURE_DIR must remain outside the repository."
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
        _test.Eq(image.SavePng(path), Error.Ok, $"保存银月装备图标原生截图 {fileName}。 ");
        ConsoleProcessOutput.WriteStandard($"SILVERMOON_ITEM_ICON_CAPTURE={path}");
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
    );
}
