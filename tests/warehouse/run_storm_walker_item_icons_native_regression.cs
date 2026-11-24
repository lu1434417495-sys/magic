using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

public partial class run_storm_walker_item_icons_native_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    private static readonly IconSet StormWalkerIconSet = new(
        "storm_walker",
        "storm_walker_set",
        "Storm Walker",
        "风暴行者",
        new IconExpectation[]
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
        }
    );

    private static readonly IconSet ThunderGodIconSet = new(
        "thunder_god",
        "thunder_god_set",
        "Thunder God",
        "雷神之锤",
        new IconExpectation[]
        {
            new("head", "armor_thunder_god_head", "item.thunder_god.head"),
            new("body", "armor_thunder_god_body", "item.thunder_god.body"),
            new("hands", "armor_thunder_god_hands", "item.thunder_god.hands"),
            new("feet", "armor_thunder_god_feet", "item.thunder_god.feet"),
            new("cloak", "acc_thunder_god_cloak", "item.thunder_god.cloak"),
            new("necklace", "acc_thunder_god_necklace", "item.thunder_god.necklace"),
            new("ring_1", "acc_thunder_god_ring_1", "item.thunder_god.ring_1"),
            new("ring_2", "acc_thunder_god_ring_2", "item.thunder_god.ring_2"),
            new("trinket", "acc_thunder_god_trinket", "item.thunder_god.trinket"),
            new("badge", "acc_thunder_god_badge", "item.thunder_god.badge"),
        }
    );

    private IconSet _iconSet = StormWalkerIconSet;

    private IconExpectation[] ExpectedIcons => _iconSet.ExpectedIcons;

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private static IconSet ResolveIconSet()
    {
        string[] arguments = OS.GetCmdlineUserArgs();
        if (arguments.Length == 0)
            return StormWalkerIconSet;
        if (arguments.Length == 1 && arguments[0] == "thunder_god")
            return ThunderGodIconSet;

        throw new InvalidOperationException(
            "Expected no user arguments for Storm Walker, or '-- thunder_god' for Thunder God."
        );
    }

    private async void Run()
    {
        PartyWarehouseWindow window = null;
        Control overview = null;
        try
        {
            _iconSet = ResolveIconSet();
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
            _test.True(window.Visible, $"{_iconSet.ChineseName}十件装备应进入正式共享仓库窗口。");
            _test.Eq(window.OccupiedSlotCount, ExpectedIcons.Length, $"仓库应逐项列出{_iconSet.ChineseName}十件装备。");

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
                    canonical?.ResourcePath ?? "",
                    GetResourcePath(expected),
                    $"{expected.IconAssetId} 应指向{_iconSet.ChineseName}套装的正式贴图路径。"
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
                        $"{_iconSet.CapturePrefix}_{expected.Slot}_warehouse_detail_1280x720.png"
                    );
                }
            }

            _test.Eq(
                textureInstanceIds.Count,
                ExpectedIcons.Length,
                $"{_iconSet.ChineseName}十件装备应解析为十张不同的 canonical Texture2D。"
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
                    $"{_iconSet.CapturePrefix}_item_icons_96_64_overview_1280x720.png"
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
            RequestTestExit(_test.Finish($"{_iconSet.DisplayName} item icons native regression"));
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
                $"{expected.ItemId} 应绑定独立的{_iconSet.ChineseName}图标 ID。"
            );
            _test.True(
                definition.IconAssetId != EngineAssetIds.DefaultItemIcon,
                $"{expected.ItemId} 不得继续使用默认物品图标。"
            );
            _test.True(
                iconIds.Add(new StringName(definition.IconAssetId)),
                $"{definition.IconAssetId} 不得被{_iconSet.ChineseName}套装其他部件重复使用。"
            );
            result.Add(definition);
        }
        _test.Eq(result.Count, ExpectedIcons.Length, $"应从正式快照解析全部十件{_iconSet.ChineseName}装备。");
        return result;
    }

    private string GetResourcePath(IconExpectation expected) =>
        $"res://assets/main/items/{_iconSet.AssetDirectory}/{expected.Slot}.png";

    private WarehouseWindowData BuildWindowData(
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
                    InstanceId = $"test_{_iconSet.CapturePrefix}_icon_{ExpectedIcons[index].Slot}",
                    Rarity = 4,
                    CurrentDurability = 200,
                    HasEquipmentInstance = true,
                }
            );
        }

        return new WarehouseWindowData(
            $"{_iconSet.ChineseName}套装图标验收",
            "正式 ContentSnapshot · PartyWarehouseWindow",
            "十件装备 · 逐项检查 96x96 详情图标",
            "只读视觉验收，不写入玩家仓库",
            new WarehouseWindowSnapshot(
                true,
                entries.Count,
                entries.Count,
                0,
                false,
                $"{_iconSet.ChineseName}图标验收",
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

    private Control BuildOverview(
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
            Text = $"{_iconSet.ChineseName}十件套 · 正式仓库绑定图标 96 / 64 可读性总览",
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
        _test.Eq(image.SavePng(path), Error.Ok, $"保存{_iconSet.ChineseName}装备图标原生截图 {fileName}。");
        ConsoleProcessOutput.WriteStandard($"STORM_WALKER_ITEM_ICON_CAPTURE={path}");
    }

    private async Task Frames(int count = 6)
    {
        for (int index = 0; index < count; index++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }

    private sealed record IconSet(
        string CapturePrefix,
        string AssetDirectory,
        string DisplayName,
        string ChineseName,
        IconExpectation[] ExpectedIcons
    );

    private sealed record IconExpectation(string Slot, StringName ItemId, StringName IconAssetId);
}
