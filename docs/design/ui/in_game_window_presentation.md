# 游戏功能弹窗呈现

更新日期：2026-09-15

## 范围与显示边界

普通游戏功能窗口以居中弹窗覆盖当前场景。世界地图、战斗棋盘或登录场景保留在后方，窗口只通过半透明 Shade 降低背景亮度。插画限于面板右上角，最大 320 × 96 逻辑像素，不承担全屏背景职责。

任务日志是明确的全屏阅读页面：`quest_journal_window.tscn` 使用铺满视口的 `FullPanel` 与不透明背景，覆盖地图和 HUD，不使用居中面板或标题插画。大地图按钮 / J 打开，Esc / J / 返回按钮关闭。NPC 交谈继续使用居中对白窗口；任务详情转入日志。见 [任务日志呈现](quest_journal_presentation.md)。

以下 14 个场景根引用 `scenes/ui/styles/chronicle_theme.tres`：

- 队伍、共享仓库、据点、商店 / 锻造 / 驿站 / 合约服务。
- 人物信息、触发术、转职、成长奖励。
- 悬赏、NPC 委托、区域进入确认。
- 存档列表、世界预设、显示设置。

`BattleMapPanel.Equipment.cs` 动态创建的战中背包使用同一主题与局部装饰。角色创建界面继续由独立的 `character_creation_theme.tres` 和 `CharacterCreationWindow.Appearance.cs` 拥有，见 [角色创建呈现](character_creation_presentation.md)。

## 呈现 owner

| 文件 | 当前职责 |
| --- | --- |
| `scenes/ui/styles/chronicle_theme.tres` | 深色正文、象牙白文字、金色选中态、标题字体、按钮、列表、标签页、输入控件、滚动条 |
| `scenes/ui/styles/chronicle_panel.tres` | 面板填充、细边、阴影与圆角 |
| `scripts/ui/components/ModalWindowShell.cs` | 原有遮罩 / Escape 关闭语义；读取场景 `HeaderArtwork`，挂载装饰，管理 0.18 秒面板淡入 |
| `scripts/ui/components/ChronicleWindowDecoration.cs` | 仅在面板内部绘制角饰与标题插画；所有装饰节点忽略鼠标，父节点裁剪内容 |
| `scenes/ui/styles/chronicle_header_material.tres`、`assets/ui/windows/header_vignette.gdshader` | 路径资源形式共享的插画边缘淡出材质 |
| `scripts/ui/components/UiListTheme.cs` | 动态 ItemList 与场景列表复用相同选中、悬停和键盘焦点样式 |
| `scripts/ui/components/SelectionCardBuilder.cs` | 转职等选择卡片的薄底线、选中侧线、低对比正文底色 |
| `scripts/ui/components/ItemSlotTile.cs`、`ItemTooltipPanel.cs`、`ItemSlotVisualData.cs`、`ItemUiStyleFactory.cs` | 共享仓库、据点商店与战后战利品结算共用的 BG3 风格 76 × 76 正方形物品槽位、悬浮详情卡（`BbcodeEnabled=false`）与凹槽/底栏/筛选样式工厂 |

场景仍保留根 `Shade` 和 `CenterContainer/Panel` 路径。`HeaderArtwork` 是脚本导出属性，在 `.tscn` 中写于 `script` 绑定之后。装饰作为 PanelContainer 的首个子节点参与填充，实际内容在其后绘制。淡入仅改变面板透明度，不延迟按钮输入；隐藏与离树时取消 tween。

`NpcQuestOfferDialog` 覆写 `AnimateEntrance=false`，场景使用独立不透明面板样式，因此对白从出现的第一帧起不透出地图。普通窗口仍默认淡入。

`ChronicleTitle` 使用衬线标题，`ChronicleSection` 用于区块标题，`ChroniclePrimary` 表示提交动作，`ChronicleQuiet` 用于关闭等次要动作。主题绑定在窗口，不修改项目全局 Theme。

## 输入和数据边界

共享仓库窗口（`party_warehouse_window.tscn` / `PartyWarehouseWindow.cs`）、据点商店模式（`shop_window.tscn` / `ShopWindow.cs` 在 `SettlementPanelKind.Shop` 下）与战后战利品结算窗口（`battle_loot_settlement_window.tscn` / `BattleLootSettlementWindow.cs`）共用同一套 BG3 风格正方形物品槽位网格（`ItemSlotTile`，固定 76 × 76 逻辑像素，按稀有度着色，支持角标、数量/价格角签、空容量方格与无图标字标回退）和视口边界内悬浮详情卡（`ItemTooltipPanel`，64 × 64 图标框、纯文本说明 `BbcodeEnabled=false`、三列指标与提示条），复用既有 `chronicle_theme.tres`、`chronicle_panel.tres`、`travel_kit_vignette.png` 与 `EngineAssetAccess` 物品图标，不新增额外图片素材。

- 据点商店在 `SettlementPanelKind.Shop` 下切换为左右双栏（商店货物购买 / 行囊物品出售）方格网格、分类筛选与底栏选中预览；`SettlementShopService` 将物品图标与稀有度/耐久/分类展示事实投影到 detached 条目，不改动交易提交与 headless 快照契约。`ShopWindow` 共用的非商店服务（合约板、锻造、驿站、招募）保持原有列表与详情布局不变。相关回归见 `tests/world_map/ui/run_settlement_shop_window_schema_regression.cs`。
- 战后战利品结算采用左右双栏（本场战利品拿取/放弃、共享仓库保留/丢弃腾位）方格网格、容量预览条与底栏操作区，保持强制确认（`DismissOnShade=false`、`DismissOnEscape=false`）与原有 `selection_changed` / `confirm_requested` 信号契约。相关回归见 `tests/world_map/ui/run_battle_loot_settlement_window_schema_regression.cs`。
- 共享仓库相关回归见 `tests/warehouse/run_party_warehouse_window_schema_regression.cs`。

窗口的确认、取消、保存、换装与服务请求仍由原有 signal / typed C# event 提交。装饰组件不持有业务数据，不发布 gameplay signal，不改变必选奖励的关闭限制。

战中背包根路径仍为 `HudRoot/BattleEquipmentOverlay`。其 `ModalCanvas`（CanvasLayer 20）拥有遮罩和居中面板，面板路径为 `ModalCanvas/BattleEquipmentCenter/BattleEquipmentPanel`。Canvas 的可见性跟随弹窗在树中的可见性；关闭背包或隐藏战斗时一起隐藏。独立 canvas 同时确定绘制和 GUI 输入优先级，避免后加入的 RuntimeLogDock 拦截前方关闭按钮；单独提高 ZIndex 不能解决输入排序。

`WorldMapSystem` 通过 `ContingencySetupWindow.SetDisplayDefinitions(...)` 注入已有 catalog 的只读 skill/item definition 索引。窗口只用 DisplayName 和 typed trigger/target/release 值生成玩家可读文字；列表 metadata 和保存 signal 继续携带稳定 ID。`UiDisplayLabels` 拥有触发条件、释放方式和目标的名称映射，不拥有可用性、消耗或保存规则。

据点窗口保留 DTO 中的状态信息，在标题下合并为紧凑行；成员区只显示当前成员状态，费用区只在存在费用文字时占位。人物详情滚动内容使用水平 ExpandFill，避免值列被压成逐字换行。

## 聚焦检查入口

- `tests/world_map/ui/run_chronicle_window_presentation_regression.cs`：14 个场景在 720p 内的面板范围、插画范围、装饰鼠标过滤、淡入取消、人物详情行宽。
- `tests/world_map/ui/run_contingency_setup_window_regression.cs`：玩家可读名称与稳定 metadata / 提交 ID。
- `tests/world_map/ui/run_modal_window_shell_regression.cs`：普通弹窗与强制确认窗口的关闭语义。
- `tests/battle_runtime/runtime/run_battle_map_panel_schema_regression.cs`：后置 HUD 重叠时真实鼠标关闭背包，关闭或隐藏战斗后恢复底层输入。
- `tests/e2e/`：新建 / 读取存档与进入战斗的应用级输入流程。

视觉验收需使用原生渲染器查看 3840 × 2160 全屏与 1280 × 720 窗口截图。Headless 的尺寸断言不能证明字体、材质或插画观感。素材与生成提示见 [窗口插画记录](../../content/ui/in_game_window_art.md)。
