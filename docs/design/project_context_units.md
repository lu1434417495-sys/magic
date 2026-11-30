# 当前 Godot 项目的上下文装载单元

更新日期：`2026-09-16`

## 文档定位

- 这份文档只用于划分“改一类问题时应该先读哪些文件”。
- 这不是系统设计说明，也不是实现细节、迁移状态、测试清单或变更日志。
- 这里描述的是项目架构边界、职责归属、依赖关系和推荐读图组合。
- 具体规则、数值、运行时细节、回归入口，放在 `docs/design/<system>/` 下对应的当前实现文档、源码或测试目录内。
- `docs/proposals/`、`docs/discussions/`、`docs/reviews/` 和 `docs/archive/` 都不代表当前实现。

## 使用规则

- 优先按“推荐装载组合”选读。
- 没有命中时，从“单元总览”中选择 1 个桥接单元，再补 1 到 2 个叶子单元。
- 先读“文件”列表；只有确认跨边界时，才补读“邻接单元”。
- 需要方法链、数据形状或聚焦回归时，再读对应 CU 的“细节文档”；当前实现文档总索引见 `docs/design/README.md`。
- 方案设计只能作为意图输入。若细节文档与 `docs/proposals/` 中的计划冲突，以当前源码、测试和 `docs/design/` 为准。
- 涉及 save/schema/兼容策略时，先结合 `AGENTS.md` 的兼容性约束判断，不自行扩散到无关单元。
- 常规回归不默认包含 battle simulation、balance simulation、benchmark 或交互式工具入口。

## 全局架构纪律

以下是贯穿全项目的通用纪律，各单元不再逐条重复；字段级 owner、方法名与回归入口一律放源码、当前实现文档与 `tests/`，迁移状态只放 proposal/plan/archive。

- 运行时业务态由 plain C# typed owner（DTO / 服务 / typed 集合）承载；`Godot.Collections.Dictionary` / `Array` 只在 save/schema、UI/window、资源导入、Godot API 这些边界短暂投影，不作为长期真相源。
- runtime helper / service 默认是 plain C# `IDisposable`，不用 `RefCounted` / `GlobalClass` 或 GodotObject validity/dispose 生命周期（少数声明 Godot Signal 的除外）。
- fixed schema 名称（枚举式固定值）优先由 enum/typed 规则拥有，不恢复 public GD helper 或字符串白名单；正式内容 key 是 `StringName`，不从 string key 或 value 内 id 回建索引。
- 静态 gameplay/config 内容经各 `*ContentRegistry` 从 code-owned strict JSON 载入、校验并投影为 typed 定义，再由进程级 `ContentSnapshot` 冻结发布；session、catalog、runtime 与 BattleSim 只借用 typed definition 索引。Godot Resource authoring 只保留 engine-asset catalog。

## 全局排除

- `.godot/`
- 所有 `.uid`
- `prompts/`
- `example/`
- `.vscode/`
- 捕获图、临时导出物、个人分析包

## 架构分层

```text
启动与入口
  CU-01 登录壳 / 世界预设 / 存档选择

持久化与静态内容
  CU-02 Save / Session / Registry
  CU-03 世界配置
  CU-13 Progression 内容定义
  CU-20 敌方与 AI 内容定义

世界侧运行时
  CU-04 世界生成
  CU-05 世界网格与迷雾
  CU-06 Runtime 总编排
  CU-07 世界地图渲染
  CU-08 据点窗口

角色与仓库侧
  CU-09 队伍管理窗口
  CU-10 背包 / 装备 / 物品
  CU-11 队伍与成员状态模型
  CU-12 CharacterManagement 桥接
  CU-14 Progression 规则与属性服务

战斗侧
  CU-15 战斗运行时总编排
  CU-16 战斗规则 / AI / 伤害
  CU-17 地形 / roster / prop 注入
  CU-18 战斗展示

验证与自动化
  CU-19 回归与截图辅助
  CU-21 Headless runtime / 文本命令 / 快照
```

## 关键桥接链

```text
LoginScreen -> GameSession
ApplicationLifetimeCoordinator -> ProcessContentHost -> immutable ContentSnapshot
ContentSnapshot -> GameSession -> GameRoot -> GameContentCatalog -> typed definition indices
GameSession -> GameRuntimeFacade -> WorldMapRuntimeProxy -> WorldMapSystem
GameRuntimeFacade -> BattleSessionFacade -> BattleRuntimeModule
GameRuntimeFacade -> CharacterManagementModule -> Progression / Equipment / Attribute services
WorldMapSystem -> BattleMapPanel -> BattleBoard2D -> BattleBoardController
HeadlessGameTestSession -> GameSession + GameRuntimeFacade -> GameTextCommandRunner
```

## 单元总览

### 跨窗口共享呈现读集

- 修改 CU-01、CU-08、CU-09、CU-10 或 CU-18 的弹窗样式时，先读 `docs/design/ui/in_game_window_presentation.md`、`scripts/ui/components/ModalWindowShell.cs`、`ChronicleWindowDecoration.cs`、`UiListTheme.cs`、`SelectionCardBuilder.cs` 与 `scenes/ui/styles/chronicle_*.tres`。
- 功能弹窗保留原场景背景；插画只在面板标题区绘制，输入和业务状态仍由各窗口及原有 runtime owner 负责。角色创建使用独立呈现 owner。

### CU-01 登录壳、世界预设、存档选择、显示设置

- 文件：
  - `project.godot`
  - `scenes/main/login_screen.tscn`
  - `scenes/ui/styles/login_theme.tres`
  - `assets/main/login/menu_veil.gdshader`
  - `scripts/ui/LoginScreen.cs`
  - `scenes/ui/world_preset_picker_window.tscn`
  - `scripts/ui/WorldPresetPickerWindow.cs`
  - `scenes/ui/save_list_window.tscn`
  - `scripts/ui/SaveListWindow.cs`
  - `scenes/ui/display_settings_window.tscn`
  - `scripts/ui/DisplaySettingsWindow.cs`
  - `scenes/ui/character_creation_window.tscn`
  - `scripts/ui/CharacterCreationWindow.cs`
  - `scripts/ui/CharacterCreationWindow.Layout.cs`
  - `scripts/ui/CharacterCreationWindow.Appearance.cs`
  - `scripts/systems/progression/CharacterCreationDraft.cs`
  - `scripts/systems/progression/SealedNewGameSubmission.cs`
  - `scenes/ui/styles/character_creation_theme.tres`
  - `assets/ui/character_creation/*`
  - `scripts/ui/UiDisplayLabels.cs`
  - `scripts/ui/DisplaySettingsService.cs`
  - `scripts/systems/content/world/WorldContentRegistry.cs`
  - `scripts/systems/content/world/WorldJsonContracts.cs`
  - `scripts/systems/content/world/WorldJsonImport.cs`
  - `scripts/systems/world/WorldPresetDefinition.cs`
  - `data/configs/json/world_presets/*.json`
- 负责：启动入口、世界预设入口、存档选择、显示设置、建卡入口。主页的游戏设置和退出游戏均保留在主菜单中；主页主题与背景阅读遮罩仅由登录场景持有，不改变子窗口主题。退出请求交给 `scripts/systems/lifecycle/ApplicationLifetimeCoordinator.cs` 的统一关闭管线，菜单不直接终止 SceneTree。
- 启动显示：`project.godot` 以全屏创建主窗口；登录入口调用 `DisplaySettingsService.ApplyStartupSettings`，每次打开均使用当前显示器的系统分辨率全屏，已保存的窗口模式和尺寸不覆盖启动策略。启动后仍可通过设置手动切换窗口模式和尺寸。全屏每次应用时重新查询屏幕尺寸，不先切回窗口模式。`DisplaySettingsWindow` 展示该尺寸并只在窗口模式开放分辨率选择。`tests/e2e/run_cold_boot_e2e.cs` 验证已有窗口模式配置时的启动行为，原生运行时额外验证实际窗口模式和尺寸。
- 显示布局：`DisplaySettingsService` 保留所选物理分辨率，CanvasItems 的逻辑高度在高分屏限制为 1080（4K 为 2 倍 UI）；建卡各阶段的正文位于滚动容器，底部操作行独立保留在可视区。`UiDisplayLabels` 只处理玩家可见名称，不改变运行时标识或规则。
- 建卡呈现：`CharacterCreationWindow.Appearance` 与专用 `character_creation_theme.tres` 拥有当前章节标题、局部样式、选项布局及阶段淡入；插画背景由场景引用，`Layout` 按视口调整右侧阅读区和渐变遮罩。界面仅在确认当前选择后展示下一阶段，没有步骤导航或未来阶段标签；各阶段提供当前确认及放弃创建，后续阶段也可返回修改前序选择。返回保留草稿中的原始六维与重掷次数。种族 / 年龄选项以原生 Button 接收指针与键盘确认，继续调用窗口原有身份选择与 payload 流程。该窗口的样式不修改其他选择卡片或全局主题。详见 `docs/design/ui/character_creation_presentation.md`。
- 适合：开始菜单、建卡 UI、预设入口、存档列表、显示设置。
- 邻接单元：CU-02、CU-03、CU-14。

### CU-02 GameSession、存档、序列化、进程内容快照

- 文件：
  - `project.godot`
  - `scripts/systems/lifecycle/*.cs`
  - `scripts/systems/persistence/*.cs`（save schema 版本号唯一权威：`SaveSchemaVersions.cs`）
  - `scripts/systems/persistence/GameSession.RuntimeSaveCheckpoint.cs`
  - `scripts/systems/world/WorldRuntimeData.cs`
  - `scripts/systems/world/WorldRuntimeSaveSchema.cs`
  - `scripts/systems/world/WorldUniqueEquipmentPoolState.cs`
  - `scripts/systems/content/ProcessContentHost.cs`
  - `scripts/systems/content/ContentSnapshot.cs`
  - `scripts/systems/content/ContentSnapshotBuilder.cs`
  - `scripts/systems/content/BarrierSkillContentValidator.cs`
  - `scripts/systems/content/SkillIconAssetCatalogValidator.cs`
  - `scripts/systems/content/EngineAssetResolver.cs`
  - `scripts/systems/content/assets/*.cs`
  - `scripts/systems/content/json/*.cs`
  - `data/configs/engine_assets/*.tres`
  - `data/schemas/content/*.schema.json`
  - `scripts/systems/content/GameRoot.cs`
  - `scripts/systems/content/GameContentCatalog.cs`
  - `scripts/systems/content/skills/*.cs`
  - `scripts/systems/content/world/*.cs`
  - `scripts/player/progression/*ContentRegistry.cs`
  - `scripts/player/warehouse/*ContentRegistry.cs`
  - `scripts/enemies/EnemyContentRegistry.cs`
  - `scripts/systems/content/enemies/*.cs`
  - `scripts/systems/content/EnemySpriteAssetCatalogValidator.cs`
  - `scripts/enemies/definitions/*.cs`
  - `scripts/systems/battle/core/special_profiles/BattleSpecialProfileRegistry.cs`
  - `scripts/systems/platform/GodotObjectOwnership.cs`
  - `scripts/systems/platform/NativeLeaseScope.cs`
  - `scripts/systems/platform/GodotProjectionLease.cs`
  - `scripts/systems/platform/RuntimePlainPayload.cs`
  - `scripts/systems/platform/GodotObjectLifecycle.cs`
  - `scripts/systems/platform/GameLog.cs`
  - `scripts/systems/platform/GameLogSinks.cs`
  - `tests/runtime/lifecycle/*.cs`
- 细节文档：
  - `docs/design/platform/godotsharp_lifecycle.md`
- 负责：application shutdown、active save、slot meta、save payload/index、进程内容构建与全局会话边界。
- 内容快照边界：`ApplicationLifetimeCoordinator` 拥有唯一 `ProcessContentHost`；host 从 `EngineAssetCatalogBootstrap` 唯一代码路径加载并锚定 typed engine-asset catalog root，resolver 发布 `asset_id -> (canonical path, declared type)` 描述索引，再调用 `ContentSnapshotBuilder`。所有 gameplay/config registry 只从 code-owned strict JSON discovery 进入 plain ImportModel/Definition；builder 在同一个同步作用域完成校验与 typed 投影，`ContentIconAssetCatalogValidator` 与 `EnemySpriteAssetCatalogValidator` 随后通过引用校验确认 item/skill icon 和 enemy sprite 的非空 asset ID 已登记且声明类型为 `Texture2D`，全部成功后才 seal 跨 session 复用的 immutable `ContentSnapshot`。这些校验不实例化媒体资源；失败不能发布 snapshot、epoch 或 sealed 状态。`ProcessContentHost` 不拥有 content root map、Resource loader/discovery、adapter 或 authored-path reverse index，只保留 snapshot publication 与 engine-asset owner。`GameSession`、`GameRoot`、`GameContentCatalog`、world/battle runtime 与 BattleSim 不持有 raw registry、JSON DTO/import model 或 authored Resource mirror。
- engine-asset 解析边界：entry 只保存 `asset_id` 和 `resource_path`；发布时验证路径存在及声明类型，并记录完整 typed ID 集，不预加载媒体。内容消费者只以 `StringName asset_id` 请求 typed resolver，首次 resolve 才加载并借用 canonical path 缓存资源；Quiescing 后可继续借用已加载资源，但不能触发新加载。代码自有 scene/shader/bootstrap 路径只走分名的 `res://` 入口；item `icon_asset_id`、skill `icon_id` 与 enemy `battle_sprite_asset_id` 不得回退到内容 id、拼接内容路径或经过 authored-path migration seam。`data/configs/` 只有 engine-asset catalog 使用 Godot Resource authoring。
- 生命周期边界：`ApplicationLifetimeCoordinator` 是进程内 shutdown state、owner drain、finalizer barrier 与最终 `SceneTree.Quit` 的唯一 owner，拥有并关闭唯一 `ProcessContentHost`，按 Runtime、Session 阶段关闭顶层 participant；退出后的 stderr、进程返回码与 GodotSharp fatal marker 由 CU-19 的外层 runner 判定，不回写进程内 report。`GameSession` 只登记为 snapshot borrower，关闭时先解绑 `GameRoot` / `GameContentCatalog` 再注销 borrower，不重建任何 content registry。`NativeLeaseScope` 显式拥有 runtime 创建的 pathless native wrapper 并逆序 Dispose，`GodotProjectionLease` 显式拥有短期 Godot collection 投影；两者不维护全局 ownership 表，lifecycle audit 只逐个登记 scope/lease 并按 domain 计数 owned wrapper，不遍历对象图。finalizer barrier 总在 Quit 前运行，审计失败只令 report 与 exit code 失败、不跳过 barrier。`WorldMapSystem` / `HeadlessGameTestSession` 作为 Runtime participant 登记到 coordinator 并关闭各自持有的 runtime graph，`GameSession` 作为 Session participant 关闭 session graph，子服务由这些顶层 owner 递归释放而不独立注册。`GameSession` 是会话根、持有 `GameRoot`；`GameContentCatalog` 是正式内容类型的组合根读入口，借用 process snapshot 并带 revision，生命周期绑定 owning `GameRoot`（root dispose 后 catalog 失效）。
- 持久化边界：`SaveRepository` 拥有底层 save 文件 IO，`GameSession` 拥有 active save / schema / meta / index 归并；原子替换成功的 `<save_id>.dat` 是唯一权威提交点，`index.dat` 只是可从合法 payload 重建的派生缓存。payload 提交后 index 写失败只记录稳定 warning、失效 session cache 并等待后续列表读取重建，不得向调用方报告保存失败或触发运行时事务回滚。save/slot-index 的 session cache 与读回结果保持 plain C# graph，写入时才创建 Request-domain `GodotProjectionLease`，每个 nested collection 由同一 lease 显式拥有；`FileAccess` / `DirAccess` 由 Request-domain `NativeLeaseScope` 拥有，并在 remove/rename 前显式关闭文件句柄。`GetVar(false)` 结果必须在 file/Variant 仍存活时立即还原为 plain/typed state，不让 raw Godot payload 逃逸。`world_data` 的 runtime owner 是 `WorldRuntimeData`，只在 save payload 入口/出口投影。子 payload 破坏性 schema 变化时同步升级 owning save version，且只接受当前版本、不做 legacy 兼容迁移。`GameSession.SetPartyState` 以存档往返校验（`SaveSerializer.NormalizePartyState`）作为写入闸门：往返失败返回 `Error.InvalidData`、保留上一份 `_party_state` 并记录 `session.party.normalize_failed`，绝不替换成空队伍再报成功——`RuntimeTransaction` 会因该错误码跳过 `CommitRuntimeState`，避免把清空后的队伍落盘。读档、重置、还原等 session 侧替换不清空旧 `PartyState` 图，只把它登记为 retired；`SetPartyState` 拒绝写回 retired 图（`session.party.retired_graph`），仍持有旧图的 runtime 必须重新 adopt `GetPartyState()`。存档解码的每条拒绝路径都必须带 `SaveDecodeResult.RejectionReason`（`save_version_mismatch` 等），读档失败时由 `session.save.load.decode_rejected` 记录；开发期 SaveVersion bump 造成的弃档因此可与真正的存档损坏区分。索引重建跳过任一存档文件时必须记录 `session.save.index.rebuild_skipped`，不允许静默 `continue`——否则存档文件仍在磁盘上却从读档列表消失且无任何线索；save 目录存在但打不开属于真实 IO 故障，直接抛出而非返回空列表。存档解码链上的 `FromDictionary`（`PartyState` / `PartyMemberState` / `QuestState` / `WorldRuntimeData` / `UnitBaseAttributes` / `UnitReputationState`）一律提供 `out string failureReason` 重载：无参重载保留 null 返回给既有调用点，带 reason 的重载沿解码树逐层拼接失败字段路径，最终由 `SaveDecodeResult.RejectionReason` 带到 `session.save.load.decode_rejected`。新增解码分支必须给出自己的 reason，不允许再出现裸 `return null`。
- `world_data` 根字段集合由 `scripts/systems/world/WorldRuntimeSaveSchema.cs` 唯一声明，`WorldRuntimeData` 的读写与 `SaveSerializer` 的边界校验共同消费该 owner；字段语义与 nested record 校验继续归各自 typed world owner。
- 世界唯一装备持久化边界：`WorldRuntimeData` 可选持有 `WorldUniqueEquipmentPoolState`，其 `reserve/shop` location 与原始 `EquipmentInstanceState` 一起进入 `unique_equipment_pool`；`GameSession.InitializeNewWorldUniqueEquipmentPool()` 只由新档创建链调用。缺少该可选字段的旧档不回填；save decode 只校验 pool 自身的当前结构，不跨仓库、角色装备或其他位置扫描/去重实例。
- 持久化性能边界：runtime 内部提交以 typed `PartyState` / `WorldRuntimeData` 的 detached plain snapshot 进入 trusted serializer path，避免已经由 canonical owner 保证有效的状态再次往返 Godot collection；公开 Dictionary 写入口、磁盘读回与 schema decode 仍执行严格归一化和校验。save schema/version 不因这条内部快路径改变。
- 日志边界：C# 诊断统一构造 typed `GameLogRecord` 并由 `GameLog` 负责等级过滤、单行格式化和线程安全的 sink 分发；`ConsoleLogSink` 是结构化日志的唯一进程输出实现，`GameSessionLogSink` 只把同一条记录复制到 owning `GameSession` 的 `GameLogService`，供 `RuntimeLogDock`、snapshot 和可选 JSONL 使用。会话/玩法 feed 事件直接调用 typed `GameSession.RecordLogEvent(...)`，避免再次经过全局分发；生命周期报告和测试协议等必须保持精确文本的机器可读输出统一经过 `ConsoleProcessOutput`，不混入结构化 sink。
- 物品内容边界：`ItemContentRegistry` / `RecipeContentRegistry` 只从 strict JSON 进入 plain ImportModel，再投影递归只读的 `ItemDefinition` / `RecipeDefinition`。`ContentSnapshotBuilder` 显式先构建 item、再把 item definition 索引传给 recipe registry。`GameSession`、`GameContentCatalog`、runtime、battle、settlement 与 UI 只借用 definition 索引，不保留 raw registry mirror，也不把 definition 回投为 Godot Dictionary。
- 适合：save schema、序列化、内容接入、全局注册表问题。
- 邻接单元：CU-01、CU-03、CU-04、CU-10、CU-11、CU-13、CU-20、CU-21。

#### Unique World Equipment Pool（世界唯一装备池）

- State/save owner：`WorldRuntimeData` → `WorldUniqueEquipmentPoolState`；根字段 owner：`WorldRuntimeSaveSchema.UniqueEquipmentPool`。
- 内容派生与校验 owner：`WorldUniqueEquipmentContentRules` 自动从正式内容收集 `world_unique_equipment` 套装与成员（发布为 `ContentSnapshot.WorldUniqueGearSetIds`，无硬编码白名单）；`GearSetContentRegistry` 校验唯一装备与套装获取规则的一致性。
- 新档 mint owner：`GameSession.CreateNewSave(...)` → `GameSession.InitializeNewWorldUniqueEquipmentPool()`；旧档 load 不调用该入口。
- 商店转移与获取规则 owner：`SettlementShopService` + `GameRuntimeServiceWindowCommandHandler` + `WorldUniqueEquipmentAcquisitionRules`；`BattleRuntimeLootResolver` 只冻结随机装备 request，随机装备实例选择与转移 owner 是 `GameRuntimeFacade.BattleLootPort` + `GameRuntimeBattleLootCommitService`。
- Recommended reads before changes:
  - `scripts/systems/persistence/GameSession.UniqueEquipment.cs`
  - `scripts/systems/world/WorldUniqueEquipmentPoolState.cs`
  - `scripts/systems/world/WorldRuntimeData.cs`
  - `scripts/systems/world/WorldRuntimeSaveSchema.cs`
  - `scripts/systems/settlement/SettlementShopService.cs`
  - `scripts/systems/inventory/WorldUniqueEquipmentAcquisitionRules.cs`
  - `scripts/systems/battle/runtime/settlement/BattleRuntimeLootResolver.cs`
  - `scripts/systems/game_runtime/GameRuntimeFacade.BattleLootPort.cs`
  - `scripts/systems/inventory/PartyWarehouseService.cs`
  - `scripts/player/warehouse/WorldUniqueEquipmentContentRules.cs`
  - `tests/equipment/run_world_unique_pool_p0_fixes_regression.cs`
  - `tests/equipment/run_phoenix_rebirth_unique_acquisition_regression.cs`

#### Quest Content（任务内容）

- Source: `data/configs/json/quests/*.json`
- Loader: `QuestContentRegistry` (called from `ProgressionContentRegistry.Build`)
- Authoring schema/import owner: `QuestJsonContentDomain`; runtime value owner: `QuestDefinition`
- Validator: `QuestContentValidator`
- Objective kind traits owner: `QuestObjectiveContentRules`（Godot-free，离线 CLI 共用）；JSON 导入、定义投影、内容校验与 `QuestProgressService` 匹配都读取它的 target/遭遇绑定/anchor/单场性质，各层保留自己的诊断。
- Accept requirement evaluator: `QuestAcceptRequirementEvaluator`
- Scope owner: `QuestListingScopeRules`; generation/template scope is checked by provider handlers and the quest command port. Quest-owned battle completion uses `QuestEncounterIdentity` plus `encounter_success` events.
- 接取遭遇绑定：击败目标可在 objective 中成对声明 `encounter_profile_id` / `encounter_display_name`；正式内容快照交叉校验 battle encounter 引用，运行时由 quest command port 创建稳定 encounter anchor。
- Recommended reads before changes:
  - `scripts/player/progression/QuestObjectiveContentRules.cs`
  - `scripts/player/progression/QuestJsonContent.cs`
  - `scripts/player/progression/QuestContentRegistry.cs`
  - `scripts/player/progression/ProgressionContentRegistry.cs`
  - `scripts/player/progression/QuestContentValidator.cs`
  - `scripts/player/progression/QuestProviderContentRules.cs`
  - `scripts/systems/progression/QuestAcceptRequirementEvaluator.cs`

- 事务边界：session 拥有不透明的保存 checkpoint，runtime 事务不读取保存锁、dirty 或重试标记的内部字段。完整快照接纳队伍后，由 runtime 同步采用 session 的 canonical party 并重绑角色与仓库服务；该接纳动作不受事务 dirty scope 限制。

### CU-03 世界 JSON 配置与预设数据

- 文件：
  - `scripts/systems/content/world/WorldJsonContracts.cs`
  - `scripts/systems/content/world/WorldJsonImport.cs`
  - `scripts/systems/content/world/WorldContentRegistry.cs`
  - `scripts/systems/world/*Definition.cs`
  - `scripts/systems/content/ContentSnapshot.cs`
  - `scripts/systems/content/ContentSnapshotBuilder.cs`
  - `data/configs/json/world_presets/*.json`
  - `data/configs/json/world_generations/*.json`
  - `data/configs/json/world_shared/*.json`
  - `data/schemas/content/world_*.schema.json`
- 细节文档：
  - `docs/design/world/world_map_module.md`
- 负责：world preset、世界生成配置、据点/设施/野外遭遇的严格 JSON authoring、跨域引用与内容校验。
- 边界：`WorldContentRegistry` 是三个 world JSON 域的唯一导入/投影入口；它在 seal 前解析 `shared_content_id`、preset/mounted generation ID，检测缺失引用与 generation cycle，并生成完整 immutable definition graph。据点名称池以 `SettlementTierKind` 为唯一键，重复 tier 拒绝发布；野怪规则以 `WorldVerticalBandKind` 分带，procedural 与 guaranteed-starting 路径均按 typed band 选择，不读取数组位置。`WorldMapContentValidator` 的正式入口只校验 typed graph；`GameSession` 只保存 `world_generation_id` 并借用 snapshot 中的 definition，`WorldMapDataContext`、spawn/runtime/facade/UI 不加载或保留 authored DTO、import model、Resource 或路径。旧 `.tres` world authoring 与路径 fallback 已删除。
- 适合：世界预设、设施分布、遭遇配置、世界内容校验。
- 邻接单元：CU-01、CU-02、CU-04。

### CU-04 世界生成、据点服务注入、遭遇锚点

- 文件：
  - `scripts/systems/world/WorldMapSpawnSystem.cs`
  - `scripts/systems/world/WorldStartingAreaDefinition.cs`
  - `scripts/systems/world/WorldStartingAreaRules.cs`
  - `scripts/systems/world/EncounterChallengeCatalog.cs`
  - `scripts/systems/world/WorldMapSpawnProjection.cs`
  - `scripts/systems/world/WorldMapSettlementStateData.cs`
  - `scripts/systems/world/EncounterAnchorData.cs`
  - `scripts/systems/world/WorldMapResourceNodeData.cs`
  - `scripts/systems/world/WildEncounterGrowthSystem.cs`
  - `scripts/systems/world/WorldEventDefinition.cs`
  - `scripts/systems/world/MountedSubmapDefinition.cs`
- 细节文档：
  - `docs/design/world/world_map_module.md`
  - `docs/design/world/settlement_module.md`
- 负责：世界生成、据点注入、挂载子地图事件、遭遇锚点、野外资源点、世界初始状态。
- 起始遭遇与出生区域由 CU-03 的世界 definition 指定；`EncounterChallengeCatalog` 从 CU-20 的敌人挑战等级和 roster 阶段投影数值索引，`WorldStartingAreaRules` 共用于新世界生成、巢穴成长与任务遭遇放置。`WorldMapDataContext` 以存档实际出生坐标应用该规则并守住遭遇写入口。见 `docs/design/world/world_map_module.md`。
- 边界：`WorldMapSpawnSystem.WorldBuildData` 与各 spawn instance data 是世界生成阶段的 typed 真相源；`WorldMapSpawnProjection` 通过 `WorldMapSettlementStateData.Create(...)` 生成符合当前完整 schema 的据点默认状态，再一次构造正式递归 plain C# world graph，settlement、NPC、anchor、resource node、event 与 mounted submap 不先经过 Godot collection。只有同步 Godot API/schema consumer 调用 `ProjectLease(...)` 创建 Request-domain 短租约。
- 适合：世界生成规则、起始遭遇、据点生成、submap 入口。
- 邻接单元：CU-02、CU-03、CU-05、CU-06、CU-20。

### CU-05 世界网格与迷雾基础设施

- 文件：
  - `scripts/systems/world/WorldMapGridSystem.cs`
  - `scripts/systems/world/WorldMapFogSystem.cs`
  - `scripts/systems/world/WorldMapFogFactionState.cs`
  - `scripts/systems/world/WorldMapCellData.cs`
  - `scripts/systems/world/VisionSourceData.cs`
- 负责：世界格网、坐标、视野来源、迷雾状态。
- 边界：`WorldMapFogSystem` 以 CLR Dictionary 管理 faction state，`WorldMapFogFactionState` 以 `HashSet<Vector2I>` 持有 visible/explored 坐标；persistent revision 跟踪需要持久化的 fog graph 变化，普通可见性重建不把 fog snapshot 写回 world owner。`fog_states` v2 的 `explored` / `revealed` plain 数组直接保存原生 `Vector2I`，save schema 与 runtime reader 都拒绝字符串或 `{x,y}` Dictionary 坐标。`WorldMapDataContext` 以 owner/map/revision gate 在 save、地图切换和事务边界才调用 `BuildPersistentStatePlain()`，并与 `WorldRuntimeData` 的 fog canonical state/save snapshot 保持递归 plain；事务回滚必须从 root owner 重新加载 active context/fog。Godot Array/Dictionary 只在 fog 的同步 setup/load adapter 或 CU-06 world projection 边界短暂出现，不能缓存回 fog system。
- 适合：世界移动判定、迷雾刷新、地图 cell 数据。
- 邻接单元：CU-04、CU-06、CU-07。

### CU-06 世界/战斗运行时总编排与场景适配

- 文件：
  - `scenes/main/world_map.tscn`
  - `scripts/systems/game_runtime/*.cs`
  - `scripts/systems/game_runtime/GameRuntimePromotionNotifications.cs`
  - `scripts/systems/world/WorldMapDataContext.cs`
  - `scripts/systems/world/WorldRuntimeData.cs`
  - `scripts/systems/world/WorldRuntimeSaveSchema.cs`
  - `scripts/systems/world/WorldUniqueEquipmentPoolState.cs`
  - `scripts/systems/world/WorldMapSettlementStateData.cs`
  - `scripts/systems/world/WorldMapDataProjection.cs`
  - `scripts/systems/world/WorldTimeSystem.cs`
  - `scripts/systems/world/WorldWeatherScheduleService.cs`
  - `scripts/systems/game_runtime/WorldMapSystem.cs`
  - `scripts/systems/game_runtime/GameRuntimeFacade.Exploration.cs`
  - `scripts/systems/settlement/*.cs`
  - `scripts/ui/RuntimeLogDock.cs`
  - `scripts/ui/SubmapEntryWindow.cs`
  - `scripts/ui/NpcQuestOfferDialog.cs`
  - `scenes/ui/npc_quest_offer_dialog.tscn`
- 细节文档：
  - `docs/design/world/world_map_module.md`
  - `docs/design/world/world_weather_and_ability_checks.md`
  - `docs/design/world/settlement_module.md`
  - `docs/design/battle/runtime_module.md`
- 负责：world/battle 切换、窗口互斥、命令编排、场景同步、战后回写、运行时总入口。
- 世界画面状态由正式 `StatusPanel/StatusMargin/StatusLabel` 消费 `WorldRuntimeViewModel.StatusText`，进入战斗时隐藏；人物、仓库、据点与战斗的窗口信号仍提交原始 typed 标识，显示名称转换仅限 UI。
- 世界天气由 `WorldWeatherScheduleService` 以 world seed、8×8 区域、3-step 段和 world step 纯确定性派生；预测查询复用同一时间表且不消费 RNG。`GameRuntimeFacade.Exploration` 装配当前位置上下文并向世界状态栏、人物管理探索页及 battle-start 调用方发布 typed 天气/tag。缺少正式室外暴露元数据的 submap 按 Unknown fail closed，不生成自然雷暴。通用手动检定由 `AbilityCheckService` 结算，装备加值和预测能力只从有效装备 binding 的 `exploration_modifiers` 读取。
- 边界：`GameRuntimeFacade` 通过当前 root/session 解析 `GameContentCatalog`，只在仍绑定当前 session（`IsBoundToSession`）时复用，用 revision 校验有效性。`WorldMapSystem` 是 coordinator 登记的顶层 Runtime participant：shutdown 先断开 scene/UI borrower，再关闭 `WorldMapRuntimeProxy` 与它拥有的 `GameRuntimeFacade`；facade 递归关闭 battle/world 子服务，但不拥有 application shutdown state。headless 路径由 CU-21 的 `HeadlessGameTestSession` 承担同级 participant 职责。`BattleSessionFacade` 只弱借 `IGameRuntimeBattleSessionPort`，不持有 facade、battle module、grid、party 或 catalog owner；selection 经 `IBattleSelectionSessionSurface` 暴露会话所需的受限能力，开战、推进、preview/command、promotion 与结算的实际 owner 接线留在 facade port。`GameRuntimeSettlementCommandHandler` 及其 contract board、NPC offer、service window、window-data 子处理器只通过按 state/content/transaction/modal/world 分组的 `IGameRuntimeSettlementCommandPort` 借用结算能力；它们不持有或向下暴露 facade、session、character-management、fog owner，也不直接读取 settlement-entry 私有字段。事务 capture/commit/rollback 的时机、action dispatch 与反馈仍归主 handler，concrete runtime rollback 由 facade port 适配。其注入的 `IBattleSeedSource` 只用于 battle map / terrain seed 的确定性组合与测试 seam，production 默认仍为 `TrueRandomBattleSeedSource`；命中、伤害、豁免、随机目标等 combat RNG 不消费这个 seed，必须保持 `TrueRandomSeedService` 的独立随机。`RuntimeCommandResult` / `RuntimeCommandCode` 是独立 runtime command contract，不由 facade 嵌套拥有。世界运行态 owner 是 `WorldRuntimeData`（settlement / submap / encounter anchors / world events / fog 等先进 typed owner），其 canonical save graph 由 plain `BuildSaveSnapshotPlain()` 生成，Godot API/window/proxy 仍经 `WorldMapDataProjection` 做短期投影。headless/runtime snapshot 的 canonical graph 由 `GameRuntimeSnapshotBuilder.BuildHeadlessSnapshotPlain()` 生成；`IGameRuntimeSnapshotSource` 只暴露 detached plain facts 或 borrowed typed domain state，不暴露 Godot collection，facade/proxy 的 Godot collection 消费者只在同步边界持有整根 Request-domain projection lease。pending battle context、encounter loot、runtime log 与 settlement/window snapshot 继续以 detached plain graph 跨模块传递；contract board、shop、forge、stagecoach 的 facade 长期 modal 状态共用同一个 immutable `SettlementServiceWindowData`（replace-whole 更新，rollback snapshot 直接借用旧引用），据点总览为 `SettlementOverviewWindowData`，仓库窗口为 `WarehouseWindowData`；这三类 window DTO 不持有 `PartyState` 或 property bag，headless plain 快照由它们单向投影。低幸运据点奖励端口以 typed `LowLuckSettlementActionInput` / `LowLuckEventResult` 出入，不再往返字典。battle/world promotion prompt 的长期 owner 是不可变 `GameRuntimePromotionPromptContext` / `GameRuntimePromotionChoiceContext`，`GameRuntimeRewardFlowHandler` 只弱借 `IGameRuntimeRewardFlowPort` 并直接消费 typed member/profession/selection，plain prompt 仅由 headless snapshot、proxy 或 UI 同步边界按原 schema 投影。battle resolution、runtime dispose 与 world promotion 完成分别清理所属 context；handler dispose 断开 weak port，不拥有 facade。结构化诊断经 CU-02 的 `GameLog` sink 只进入 session 一次；`GameRuntimeCommandLogger` 只弱借 `IGameRuntimeCommandLogPort`，消费 detached runtime/battle/unit facts、拥有 command scope 与 pending battle batch 聚合，并直接提交 typed session event，不读取 facade/session/world/battle owner。相关 Godot API 只在同步调用内创建短租约。`GameRuntimeBattleSelection` 只弱借 `IGameRuntimeBattleSelectionPort`，从端口消费 typed battle/grid/catalog facts、选择状态与 preview/command/status 意图，不直接持有 facade、battle runtime 或 authored content；技能定义经 `ISkillCatalog` 读取，preview 与正式 command 提交保持两次独立校验。selection dispose 只清本地隐式 variant cache 并断开弱端口，battle/selection state 的生命周期仍由 facade owner 管理。跨 party/world/coord 的提交统一走 `RuntimeTransaction` stage + `CommitRuntimeState`；`PartyState` 替换必须保持 session/runtime/services canonical root 一致，root 替换走 `RuntimeTransaction` / facade rebind。命令输入以 typed request（`SettlementActionRequest` / `PromotionCommitRequest` / `PartyItemUseOptions` 等）为正式边界。
- 世界事务与物化边界：active submap 的完整 typed map state 与 fog 只在 save、切图、战斗结算、事务捕获和 teardown 等持久化边界 splice 回 root owner，不能把 active submap payload 当成 root rollback snapshot。`RuntimeTransaction` 的 mutation flags 只决定需要捕获和恢复的 rollback scope；serializer 写入的是 total snapshot，所以每次 commit 都必须先 stage party/world/coord 全部 canonical owner。settlement 奖励、任务事件和成员成就等间接副作用也必须纳入 party rollback scope。
- GameOver 持久化边界：主角死亡会终止当前旅程并丢弃 pending save；`GameRuntimeFacade` 的返回标题 canonical flush 与 dispose flush 在 typed `RuntimeModalKind.GameOver` 下不得 stage 或提交 party/world/coord，磁盘上的战前存档保持不变，随后只卸载当前运行时世界。
- 事务恢复边界：`RuntimeTransactionRollbackState` 分别持有按 mutation scope 捕获的 runtime 状态与 session 自有 `RuntimeStagingCheckpoint`。完整提交的 session world/coord/metadata 暂存无论 mutation scope 都必须恢复；runtime world 仅在相应 scope 中恢复，不能用 session 较旧的世界覆盖 runtime。party 恢复退休旧根并重绑 canonical services。调用者继续决定失败时是否撤销业务，仓库 stage-only 与战斗终局的分阶段提交保持各自语义。
- 任务接取遭遇事务：`GameRuntimeQuestCommandHandler` 只通过 `IGameRuntimeQuestCommandPort` 编排“创建绑定 encounter anchor -> 接受任务 -> party + world 同事务提交”；放置、内容索引、稳定 anchor id 与 rollback 的具体能力归 facade 适配，NPC 与任务板不得复制该接线。
- 仓库保存边界：`GameRuntimeWarehouseHandler` 只弱借 `IGameRuntimeWarehousePort`，消费 detached command/window snapshot 并提交 typed intent，不直接读取 `PartyState`、warehouse/item-use service、session、world context 或 catalog。直接加入、丢弃和技能书使用的 service mutation、party stage 与失败 rollback 归 facade port；成功后只把当前 `PartyState` stage 到 `GameSession` 并标记 `party_state` pending dirty，不立即调用完整存档提交，返回标题、runtime dispose、主动保存或世界卸载等 canonical flush 再同步全部 owner 并落盘。facade-private warehouse mutation snapshot 只处理 session staging 失败，原子恢复 runtime/party/world/selection owner，不把磁盘 I/O 失败解释为库存操作失败。
- 据点状态边界：`WorldMapSettlementRecordData` 持有完整不可变 `WorldMapSettlementStateData`，其商店子树由 `SettlementShopStateData` / `SettlementShopStockEntryData` typed 持有；每个商店独立拥有自身的 seed、刷新步数和库存，据点层不保存共享镜像。`WorldRuntimeData` 只替换完整聚合，单字段更新走 `With*`。`SettlementShopService` 接收当前 world step 的显式参数并返回更新后的完整状态；world step 与 modal feedback 不写入持久化 `settlement_state`。该子 schema 精确校验并归属当前顶层 save version；只接受当前精确 schema，不做旧版迁移、缺字段补齐或额外字段透传。
- 世界唯一装备流转边界：`WorldUniqueEquipmentPoolState` 是 reserve/shop location 与原始实例的唯一 world owner。`SettlementShopService` 在库存刷新时仅将 `allow_random_acquisition: true` 的未售出原实例退回 reserve（玩家售出的 `allow_random_acquisition: false` 唯一件保留在商店库存并可回购），再按当前商店 `SettlementShopDefinition.UniqueEquipmentOfferChancePercent`（来自 `gameplay_configuration` 的分级配置）与 `WorldUniqueEquipmentAcquisitionRules` 双轨门槛（主角最高单职业 rank 达标，或经 `QuestDangerRatingResolver` 完成对应 4★/5★ 高难度任务提前解锁）及套装亲和权重决定是否从 reserve 转出一个实例到具体 settlement/shop；商店目录、库存、价格倍率、刷新周期与唯一装备入口概率均来自 `gameplay_configuration`。购买、出售失败和刷新都以原实例转移/回滚，不重新 mint。`GameRuntimeFacade.BattleLootPort` 的普通随机装备掉落入口归战利品规则 owner，按 `WorldUniqueEquipmentAcquisitionRules.ResolveBattleRandomDropChancePercent` 随主角最高单职业 rank 或已完成高难任务星级分档并应用套装亲和权重，同时把 pool 纳入战利品 checkpoint；命中世界唯一成员时不调用普通 `EquipmentDropService` 生成副本。
- 适合：runtime 接线、模式切换、世界场景同步、据点/仓库/奖励/任务命令入口。
- 晋升提示边界：CharacterManagement 提供当前资格与成长变化 revision，`GameRuntimePromotionNotifications` 拥有会话内的展示去重与待展示成员；facade 在命令、战斗 batch 和空闲调度边界自动打开。`WorldMapSystem` 只投影常驻提示与窗口，暂缓不改资格或存档。具体流程见 `docs/design/progression/skill_driven_promotion.md`。
- 邻接单元：CU-02、CU-04、CU-05、CU-07、CU-08、CU-09、CU-10、CU-12、CU-15、CU-18、CU-21。

#### Settlement Runtime Commands（据点运行时命令）

- Unified quest board modal (ContractBoard + BountyBoard): `GameRuntimeSettlementCommandHandler` + `QuestBoardOfferService` -> `QuestBoardWindowData` -> `QuestBoardWindow` (`scenes/ui/quest_board_window.tscn`), wired by `WorldMapSystem`
- Shared quest display text formatter: `QuestDisplayTextFormatter` (used by `QuestBoardOfferService`, `GameRuntimeQuestJournalBuilder`, `GameRuntimeFacade.QuestReward`)
- NPC quest offer modal: `GameRuntimeSettlementCommandHandler` -> `NpcQuestOfferWindowData` -> `NpcQuestOfferDialog`, wired by `WorldMapSystem`
- NPC 对话边界：`GameRuntimeNpcQuestOfferCommandHandler` 按可领奖/可操作/进行中选择打开默认话题，并持有提交后的选中任务与确认状态；`NpcQuestOfferDialog` 只显示对白与回应（不提醒前置条件），多个可操作/进行中任务以话题回应切换，点击动作才提交所选 ID。目标和奖励在独立全屏任务日志中阅读，具体行为见 `docs/design/world/settlement_module.md`。
- 任务日志边界：`GameRuntimeFacade.QuestJournal.cs` 拥有打开命令、追踪任务会话态与只读查询，`GameRuntimeQuestJournalBuilder` 将 `PartyState` canonical journal、catalog definitions 与当前 `WorldRuntimeData` 投影为 detached `QuestJournalWindowData`；`WorldMapRuntimeProxy` / `WorldMapSystem` 接线大地图按钮、J 键、常驻追踪器、追踪/定位/放弃回调与 `QuestJournalWindow.closed`，`RuntimeModalKind.QuestJournal` 阻止世界移动及冲突窗口。`scripts/ui/QuestJournalWindow.cs` / `scenes/ui/quest_journal_window.tscn` 仅提交追踪/定位/放弃意图，不直接改存档。推荐同时读取 `docs/design/ui/quest_journal_presentation.md`、`tests/world_map/ui/run_quest_journal_window_regression.cs`、`tests/world_map/ui/run_quest_board_window_regression.cs` 与 proxy/NPC 聚焦回归。
- Accept availability: `QuestAcceptRequirementEvaluator` invoked by `QuestBoardOfferService` / handler (contract board, bounty board, and NPC quest offer; unmet `quest_completed` quests are hidden on boards)
- Confirmation state: modal context `pending_confirmation_quest_id/text/source` (unified across contract board, bounty board, and NPC quest offer, with explicit cancel confirmation)
- Owner 拆分：主 handler 保留 runtime/modal 可见性查询、命令分发、事务、持久化与 facade 桥接；`SettlementActionPayloadBuilder` 拥有 typed request 与 boundary/dispatch/validation payload 转换，`SettlementActionValidationPolicy` 拥有 service found/enabled 决策；合同板+悬赏板统一编排在 `QuestBoardOfferService.cs` 与 `GameRuntimeContractBoardCommandHandler.cs`、NPC 任务面板在 `GameRuntimeNpcQuestOfferCommandHandler.cs`、商店/锻造/驿站窗口在 `GameRuntimeServiceWindowCommandHandler.cs`、据点窗口数据构建在 `GameRuntimeSettlementWindowDataBuilder.cs`（主 handler 构造函数统一接线）。
- Recommended reads before changes:
  - `scripts/systems/game_runtime/GameRuntimeSettlementCommandHandler.cs`
  - `scripts/systems/game_runtime/QuestBoardOfferService.cs`
  - `scripts/systems/game_runtime/QuestDisplayTextFormatter.cs`
  - `scripts/systems/game_runtime/GameRuntimeContractBoardCommandHandler.cs`
  - `scripts/systems/game_runtime/GameRuntimeNpcQuestOfferCommandHandler.cs`
  - `scripts/systems/game_runtime/GameRuntimeServiceWindowCommandHandler.cs`
  - `scripts/systems/game_runtime/GameRuntimeSettlementWindowDataBuilder.cs`
  - `scripts/player/progression/QuestProviderContentRules.cs`
  - `scripts/systems/settlement/QuestBoardWindowData.cs`
  - `scripts/ui/QuestBoardWindow.cs`
  - `scenes/ui/quest_board_window.tscn`
  - `scripts/systems/settlement/NpcQuestOfferWindowData.cs`
  - `scripts/ui/NpcQuestOfferDialog.cs`
  - `scenes/ui/npc_quest_offer_dialog.tscn`
  - `scripts/systems/game_runtime/WorldMapSystem.cs`
  - `scripts/ui/ShopWindow.cs`
  - `docs/design/ui/in_game_window_presentation.md`（共享弹窗主题与商店图标呈现）
  - `scripts/systems/content/EngineAssetAccess.cs`（从进程资产目录借用 UI 纹理）

### CU-07 世界地图渲染叶子单元

- 文件：
  - `scripts/ui/WorldMapView.cs`
  - `scripts/ui/WorldMapRenderSnapshot.cs`（单帧只读渲染快照：缓存阵营迷雾集合、预解析任务目标与可见遭遇 CR 档位）
  - `scripts/ui/WorldMapHoverTooltip.cs`
  - `scripts/ui/WorldMapMinimap.cs`
  - `scripts/ui/WorldMapLegendOverlay.cs`
  - `scripts/ui/WorldMapChronicleSkin.cs`、`WorldMapChronicleFrame.cs`、`WorldMapChronicleDivider.cs`（上述三件浮层共享的配色、面板框饰与分隔线）
  - `scenes/ui/styles/chronicle_hud_bar.tres`、`scenes/ui/styles/chronicle_hud_card.tres`（大地图 HUD 顶/底栏与浮卡共享样式资产）
  - `assets/ui/world_map/*.png`（羊皮纸底图、罗盘、角饰与面板纹理，由 `tools/assets/process_chronicle_ui_textures.py` 处理）
  - `assets/main/basic_map/*.png`
- 负责：大地图绘制（含单帧只读渲染快照、多格据点统一城墙/领地外框与已访问/未访问等级徽记、暗黑编年史风格遭遇/NPC/事件图章与已探索残影、邻格 bitmask 羽化战争迷雾与烛火暖金视野等高线）、缩放平移与 HUD 安全区居中、悬停高亮与就地信息卡、虚线路径预览、离屏任务方向箭头、编年史小地图/全图总览与图例浮层。
- 适合：地图视觉、事件图标、地图交互与空间指引表现。
- 邻接单元：CU-05、CU-06。

### CU-08 据点窗口与人物信息窗口

- 文件：
  - `scenes/ui/settlement_window.tscn`
  - `scripts/ui/SettlementWindow.cs`
  - `scenes/ui/shop_window.tscn`
  - `scripts/ui/ShopWindow.cs`
  - `scripts/systems/settlement/SettlementOverviewWindowData.cs`
  - `scripts/systems/settlement/SettlementServiceWindowData.cs`
  - `scripts/systems/settlement/SettlementServiceActionRequests.cs`
  - `scripts/systems/settlement/SettlementPanelKind.cs`
  - `scripts/systems/settlement/SettlementSubmissionSource.cs`
  - `scenes/ui/character_info_window.tscn`
  - `scripts/ui/CharacterInfoWindow.cs`
  - `scripts/systems/game_runtime/GameRuntimeCharacterInfoBuilder.cs`
  - `scripts/systems/game_runtime/GameRuntimeCharacterInfoBuilder.Details.cs`
  - `scripts/systems/game_runtime/CharacterAttributeDisplayText.cs`
  - `scripts/systems/game_runtime/CharacterTraitDisplayText.cs`
- 细节文档：
  - `docs/design/world/settlement_module.md`
  - `docs/design/ui/character_info_presentation.md`
- 负责：据点服务窗口、商店窗口、人物信息展示。
- 人物详情边界：`GameRuntimeCharacterInfoBuilder` 通过窄查询接口读取内容定义，把战斗单位当前属性快照和有效 trait 实例投影为只读展示段落；`CharacterInfoWindow` 只负责布局、滚动与关闭。属性名称由 `CharacterAttributeDisplayText` 持有，队伍属性页共用，不在窗口重新计算属性或聚合 trait。
- 边界：窗口输入是 runtime 构建的 detached immutable DTO，经普通 C# `ShowXxx(dto)` 直达 UI——据点总览读 `SettlementOverviewWindowData`，商店/任务板/锻造/驿站四面板共用 `SettlementServiceWindowData`，人物信息读 `GameRuntimeCharacterInfoContext`；窗口不持有 `PartyState`，也不再解析 `GDictionary` payload。提交侧 `ShopWindow` 以 `SettlementShopActionRequest` / `SettlementContractBoardActionRequest` / `ForgeActionRequest` / `SettlementStagecoachActionRequest` 四个 typed C# event 上报，只携带稳定 id；价格、库存、quest state、recipe 与 destination 由 runtime 在提交时重查。`SettlementWindow.action_requested` 仍是只传 primitive 的真实 signal 边界。
- 适合：据点 UI、服务反馈、人物信息展示。
- 招募入口：`RecruitmentJsonDomain` / `RecruitmentContentRegistry` → `ContentSnapshot.RecruitmentCandidates` → `GameRuntimeRecruitmentCommandHandler` / `RecruitmentService`；候选人窗口复用 `ShopWindow`，成员创建与保存归 runtime，不归 UI。
- 邻接单元：CU-06、CU-12、CU-14。

### CU-09 队伍管理、成就摘要、转职、角色奖励窗口层

- 文件：
  - `scenes/ui/party_management_window.tscn`
  - `scripts/ui/PartyManagementWindow.cs`
  - `scripts/ui/PartyManagementWindow.Details.cs`
  - `scripts/systems/game_runtime/PartyManagementViewData.cs`
  - `scripts/systems/game_runtime/ContingencySetupViewData.cs`
  - `scripts/systems/progression/CharacterManagementModule.PartyPresentation.cs`
  - `scripts/systems/progression/PartyRosterRules.cs`
  - `docs/design/ui/party_management_data_boundary.md`
  - `scenes/ui/contingency_setup_window.tscn`
  - `scripts/ui/ContingencySetupWindow.cs`
  - `scenes/ui/promotion_choice_window.tscn`
  - `scripts/ui/PromotionChoiceWindow.cs`
  - `scenes/ui/mastery_reward_window.tscn`
  - `scripts/ui/MasteryRewardWindow.cs`
- 负责：队伍编成、转职选择、奖励弹窗、角色摘要展示、触发术 setup 窗口。
- 人物档案：队伍窗口按概览、属性、种族、职业、技能、装备、特性、成就组织成员详情；`WorldMapSystem` 注入身份内容目录及成就定义，种族资料、有效特性、属性与晋升数量通过 `PartyManagementViewBuilder` 在发布快照时读取 `IPartyManagementViewQuery`；成就页读取成员副本的 `UnitProgress` 成就状态。`CharacterTraitDisplayText` 与战斗人物详情共用来源和效果文字，窗口不重新计算叠层或聚合规则。当前呈现细节见 `docs/design/ui/character_info_presentation.md`。
- 名称投影：`WorldMapSystem` 向 `ContingencySetupWindow.SetDisplayDefinitions(...)` 注入已有 skill/item definition 索引；窗口与 `UiDisplayLabels` 只翻译玩家可读名称，列表 metadata 和提交 ID 不变。
- 边界：窗口只渲染当前状态并通过 signal 提交意图，不直接改 `PartyMemberState`；`PartyManagementWindow` 只接收 detached `PartyManagementViewData`，装备页读取快照构建器预先查询的套装评价，不持有真实 `PartyState` 或 `CharacterManagementModule`，并与战斗人物信息共用 `GameRuntimeCharacterInfoBuilder.BuildGearSetEntries(...)` 的套装摘要投影，granted action 剩余次数/disabled reason 经 `GearSetGrantedActionProjection`（bindings 与 world step 由 `WorldMapSystem` 注入窗口）计算，不在 UI 内复制成员计数或阈值规则。`PromotionChoiceWindow` 直接读取递归 plain promotion prompt，并把 choice/selection 保存在 CLR graph 中。卡片构建只在同步 `SelectionCardBuilder.BuildCard(...)` 调用期间创建 Request-domain projection lease；selection signal 也只在同步 subscriber 回调内投影，当前 `WorldMapSystem` consumer 必须在回调返回前转成 `PromotionCommitRequest`，wrapper 不得逃逸到 deferred connection 或下一帧。
- 适合：队伍窗口、转职 UI、触发术 setup UI、角色奖励弹窗。
- 邻接单元：CU-06、CU-10、CU-11、CU-12、CU-14。

- 触发术窗口边界：`WorldMapRuntimeProxy` 经 `ContingencySetupViewBuilder` 捕获不可变展示事实，窗口只接收 `ContingencySetupViewData`，不借用成员或角色管理服务。模板切换继续使用同一份捕获的成员属性，提交只发送稳定 ID。

### CU-10 队伍共享背包、物品定义与装备基础流转

- 文件：
  - `scripts/player/equipment/*.cs`
  - `scripts/player/warehouse/WarehouseState.cs`
  - `scripts/player/warehouse/WarehouseStackState.cs`
  - `scripts/player/warehouse/ItemDefinition.cs`
  - `scripts/player/warehouse/ItemPriceRules.cs`
  - `scripts/player/warehouse/RecipeDefinition.cs`
  - `scripts/player/warehouse/TraitRollGroupDefinition.cs`
  - `scripts/player/warehouse/TraitRollGroupEntryDefinition.cs`
  - `scripts/player/warehouse/WeaponProfileDefinition.cs`
  - `scripts/player/warehouse/WeaponDamageDiceDefinition.cs`
  - `scripts/player/warehouse/ItemContentRegistry.cs`
  - `scripts/player/warehouse/RecipeContentRegistry.cs`
  - `scripts/systems/content/items/*.cs`
  - `scripts/systems/content/recipes/*.cs`
  - `scripts/systems/content/gear_sets/*.cs`
  - `scripts/systems/content/ContentSnapshot.cs`
  - `scripts/player/equipment/EquipmentRequirementDefinition.cs`
  - `scripts/player/equipment/EquipmentAttributeRequirementDefinition.cs`
  - `scripts/player/warehouse/ItemTraitContentValidator.cs`
  - `scripts/player/warehouse/WorldUniqueEquipmentContentRules.cs`
  - `scripts/systems/inventory/PartyWarehouseService.cs`
  - `scripts/systems/inventory/*.cs`
  - `scripts/systems/inventory/GearSetEvaluationService.cs`
  - `scripts/systems/world/WorldUniqueEquipmentPoolState.cs`
  - `tests/equipment/run_phoenix_rebirth_unique_acquisition_regression.cs`
  - `scenes/ui/party_warehouse_window.tscn`
  - `scripts/ui/PartyWarehouseWindow.cs`
  - `scripts/systems/game_runtime/WarehouseWindowData.cs`
  - `data/configs/json/items/*.json`
  - `data/configs/json/recipes/*.json`
  - `data/configs/json/gear_sets/*.json`
- 细节文档：
  - `docs/design/inventory/warehouse_equipment_module.md`
  - `docs/design/battle/weapon_dice_and_equipment.md`
  - `docs/design/battle/equipment_ability_runtime.md`
  - `docs/design/progression/equipment_sets.md`
  - `docs/design/abyss_gazer_set.md`（洞见、仪式、角色余痕、限定观察与读心作者事实的跨单元入口）
  - `docs/design/foundations/content_json_authoring.md`
- 负责：共享背包、堆叠/容量、物品与配方定义、装备实例、装备/卸装、物品使用、战后待领取战利品的结算规则（`BattleLootSettlementService`）。
- 边界：`WarehouseState` / `EquipmentState` / `EquipmentInstanceState` 家族是 plain C# runtime/save owner。item、weapon profile/dice、trait-roll group、equipment requirement 与 recipe 的 production authoring 只存在于 JSON；strict DTO 经 plain ImportModel/domain validator 和唯一 projector 进入递归只读 `ItemDefinition` / `RecipeDefinition`。133 个 item 已展开旧 31 个 template，production 不执行模板 merge，也没有 Resource adapter、路径 provenance 或 Resource→Definition fallback。`ContentSnapshotBuilder` 先构建 item definition，再通过 `RecipeContentRegistry.Setup(itemDefinitions)` 显式编排 recipe 引用；session、runtime、battle、settlement 与 UI 只借用同一个 definition 索引。item 的非空 `icon_asset_id` 在 snapshot publication 前必须解析为已登记 `Texture2D`，UI 只走 typed asset-ID resolver。物品价格的 basis-point 缩放由 `ItemPriceRules` 唯一实现，以 `long` 完成乘法和 half-up 舍入并饱和到 `int`。物品内容（category / equipment type / 伤害标签 / 固定 trait ids / trait roll groups）跨 trait 规则由 `ItemTraitContentValidator` 校验；装备 trait mint 时机由 `EquipmentRules` / `EquipmentTraitRollService` 拥有。套装不是持久装备类型；`GearSetEvaluationService` 只从当前 `EquipmentState`、只读 item/set definition 计算不同有效成员、阈值属性和阈值 trait，结果不写入装备或存档。
- 唯一实例与背包边界：世界唯一装备只在新档初始化时由 `GameSession` 按通用 `world_unique_equipment` 内容规则 mint；进入商店、战利品或共享仓库后仍是同一 `EquipmentInstanceState.instance_id`，购买/出售不得重置耐久或 trait roll。通用 `world_unique_equipment` 内容 tag 由 `WorldUniqueEquipmentContentRules` 识别，`PartyWarehouseService` 对 raw item-id mint、空 instance id 和 force-new id 路径 fail closed，只接受已经具有稳定实例 id 的转移。`WarehouseState` 不承担全世界唯一性扫描，`WorldUniqueEquipmentPoolState` 也不扫描玩家持有位置；系统保证的是正常生成链只创建一套，不拒绝玩家手改存档产生的额外实例。
- 仓库窗口边界：`GameRuntimeWarehouseHandler` 只构建一次 `WarehouseWindowData`（标题/摘要/状态文案 + 借用的 `WarehouseWindowSnapshot`），窗口直接消费 typed snapshot 条目，headless plain 快照由同一 DTO 单向投影；presentation 文案不下沉进 `WarehouseWindowSnapshot` 领域快照。
- 心印秘卷通过 `ItemDefinition` 引用 CU-13 的世界秘传词条。`ContentSnapshotBuilder` 校验引用，`PartyItemUseService` 经 CU-12 的角色学习网关处理领悟，与仓库消耗一起进入现有队伍暂存事务。
- 适合：物品内容、装备流转、仓库规则、仓库窗口。
- 邻接单元：CU-02、CU-06、CU-09、CU-11、CU-12、CU-19、CU-21。

### CU-11 队伍与角色成长运行时数据模型

- 文件：
  - `scripts/player/progression/PartyState.cs`
  - `scripts/player/progression/PartyState.SaveSnapshot.cs`
  - `scripts/player/progression/PartyMemberStateCollection.cs`
  - `scripts/player/progression/PartyMemberState.cs`
  - `scripts/player/progression/Contingency*State.cs`
  - `scripts/player/progression/ContingencyContractRules.cs`
  - `scripts/player/progression/CharacterPracticeState.cs`
  - `scripts/player/progression/TraitInstanceState.cs`
  - `scripts/player/progression/TraitInstanceCollection.cs`
  - `scripts/player/progression/AttributeSnapshot.cs`
  - `scripts/player/progression/Unit*.cs`
  - `scripts/player/progression/ProfessionPromotionRecord.cs`
  - `scripts/player/progression/UnitCustomStatMap.cs`
  - `scripts/player/progression/UnitReputationMap.cs`
  - `scripts/player/progression/AchievementProgressState.cs`
  - `scripts/player/progression/QuestState.cs`
  - `scripts/player/progression/QuestJournalState.cs`
  - `scripts/player/progression/QuestObjectiveProgressState.cs`
  - `scripts/player/progression/QuestProgressContext.cs`
  - `scripts/player/progression/PendingCharacterReward*.cs`
  - `scripts/systems/progression/CharacterProgressionDelta.cs`
- 细节文档：
  - `docs/design/progression/character_module.md`
  - `docs/design/progression/skill_driven_promotion.md`
  - `docs/design/progression/trait_system.md`
  - `docs/design/progression/fate_runtime.md`
- 负责：队伍状态、成员状态、成长状态、任务状态、角色奖励载体。
- 边界：`PartyState.member_states` owner 是 `PartyMemberStateCollection`；任务所属阶段由 `PartyState` 内部的 `QuestJournalState` 唯一拥有，active、claimable、failed 与 rewarded id 的迁移必须经该聚合原子完成，任务查询只返回 detached `QuestState`，不能凭外部引用改写 canonical journal。`PartyMemberState` 持有 `ContingencyMatrixSetupState`（只承载战斗外 setup / 充能 / 消耗回写事实，不承载战斗内 release queue / hook）。contingency trigger/timing/target-resolver 的闭集映射与精确字段集合由 `ContingencyContractRules` 唯一声明，runtime state decoder 与 authoring definition projection 共同消费，不能分别维护字符串分支。其余成长、任务、奖励状态都是 plain C# runtime/save DTO；`PendingCharacterReward` / `PendingCharacterRewardEntry` 与其 payload codec 同归 `scripts/player/progression/` 的 Party save graph owner，奖励生成与应用逻辑仍留在 progression service。`PartyState.BuildSaveSnapshotPlain()` 是 Party save graph 的 canonical 序列化源，Godot Dictionary 边界投影也从该 plain snapshot 构建，避免并行 schema 源。角色 trait 与装备 roll trait 的持久实例边界是 `TraitInstanceState` / `TraitInstanceCollection`：成员实例只承载 `character` source、装备实例只承载 `equipment_roll` source，反序列化按严格字段集与 source kind 校验。
- 适合：party schema、角色状态字段、奖励队列、成长状态序列化。
- 邻接单元：CU-02、CU-09、CU-10、CU-12、CU-13、CU-14、CU-19。

### CU-12 CharacterManagement、成就记录、奖励归并桥

- 文件：
  - `scripts/systems/progression/CharacterManagementModule.cs`
  - `scripts/systems/progression/ProgressionContentCatalog.cs`
  - `scripts/systems/progression/CharacterTraitService.cs`
  - `scripts/systems/progression/PartyContingencySetupService.cs`
  - `scripts/systems/progression/ContingencySetupMutationResult.cs`
  - `scripts/systems/progression/CharacterBattleWritebackService.cs`
  - `scripts/systems/progression/CharacterManagementModule.RacialGrowth.cs`
  - `scripts/systems/progression/RacialGrowthService.cs`
  - `scripts/systems/progression/AbilityCheckService.cs`
  - `scripts/systems/progression/EquipmentExplorationModifierResolver.cs`
  - `scripts/systems/progression/*ApplyService.cs`
  - `scripts/systems/progression/QuestProgressService.cs`
  - `scripts/systems/progression/QuestFailureRequest.cs`
  - `scripts/systems/progression/FaithService.cs`
  - `scripts/systems/progression/PracticeGrowthService.cs`
  - `scripts/systems/progression/PracticeGrowthService.Settlement.cs`
  - `scripts/systems/progression/PracticeGrowthRules.cs`
  - `scripts/systems/progression/CharacterManagementModule.Practice.cs`
  - `scripts/systems/progression/NaturalAgeProgressionService.cs`
  - `scripts/systems/game_runtime/GameRuntimeFacade.cs`
  - `scripts/systems/world/WorldTimeSystem.cs`
  - `scripts/systems/attributes/AttributeSourceContext.cs`
  - `scripts/systems/attributes/AttributePermanentChangeSource.cs`
- 细节文档：
  - `docs/design/progression/character_module.md`
  - `docs/design/progression/skill_driven_promotion.md`
  - `docs/design/progression/trait_system.md`
  - `docs/design/progression/faith_system.md`
  - `docs/design/progression/fate_runtime.md`
  - `docs/design/world/world_weather_and_ability_checks.md`
  - `docs/design/progression/equipment_sets.md`
- 负责：角色管理门面、奖励归并、成就/任务推进、身份与成长桥接。
- 修炼资源链：CU-13 的 `PracticeContentRegistry` 发布不可变方法、身份系数、词条与共鸣配置。CU-11 的 `CharacterPracticeState` 保存两轨主修、各法配槽、投入和潜修事实。世界步进经角色模块按步先结修炼、再结年龄/G，潜修使用开始快照。CU-06 据点命令拥有换法、配槽、潜修与旅店的事务提交；永久自身输入与真实可用池均复用 CU-14 属性投影。细节与验证入口见 `docs/design/progression/practice_growth.md`。
- 出身读集：CU-13 的 `OriginDefinition` / `OriginContentRegistry` 经 `ProgressionIdentityCatalogData.OriginDefs` 接入 CU-01 建卡、CU-11 `PartyMemberState`、本单元属性与 trait 聚合。出身 trait 使用 `Identity` 来源；熟练度收益倍率在角色奖励授予入口消费有效 trait，随后调用 CU-14 成长规则。字段与当前人类内容见 `docs/design/progression/human_origins.md`。
- 自然年龄与种族成长入口：`GameRuntimeFacade` 的世界步进经 `CharacterManagementModule.AdvanceNaturalProgressionToWorldStep` 分别调用 `NaturalAgeProgressionService` 与 `RacialGrowthService`。所有有年龄 profile 的成员沿独立年龄年度游标每 5400 步增加一年实际／生理年龄；只有有成长 profile 的成员沿成长年度游标增加 1 点 G。CU-13 的 `RacialGrowthContentRegistry` 发布成长 profile，`RacialGrowthRules` 统一解析 race 默认与 subrace 覆盖，并把 CU-11 已保存成长度投影为 CU-14 独立属性来源。角色模块刷新自然／有效年龄阶段及属性投影、按有效上限裁剪当前资源；G 达上限不停止年龄推进。任务 `racial_growth` 奖励沿既有 claim／pending／保存链入账，不重置年龄游标。没有新增寿终或长期休养入口。年度状态与存档边界见 `docs/design/progression/character_module.md`。
- 边界：`QuestProgressService` 是 accept/progress/complete/claim/fail 的业务编排 owner；失败输入使用 typed `QuestFailureRequest`，失败重启只消费内容 definition 投影出的 `CanRestartAfterFailure`，不复用成功后的 `is_repeatable`。`PartyContingencySetupService` 是世界侧 contingency setup save/charge/clear/status mutation owner；setup 模板来自 `data/configs/json/contingency_templates/*.json`，由 `ContingencyTemplateContentRegistry` 导入 immutable Definition，充能材料与预留 MP 公式的单一出处是 `ContingencyContentRules`。充能事务中的合法失败（材料不足、写入失败、后置条件不成立）回滚后返回 typed 失败结果；事务体内抛出的异常只可能是代码缺陷，回滚后记录 `progression.contingency.charge_transaction_failed` 并原样上抛，不得压成失败错误码。`CharacterBattleWritebackService` 拥有战斗结束后 consumed setup 与战后 HP/MP/death/装备回收/roster 移除的写回。`CharacterManagementModule` 经 `ProgressionServiceFactory` 构建 transient `ProgressionService` 图，是门面而非规则宿主。`CharacterTraitService.BuildEffectiveTraits(...)` 在显式 battle-local equipment override 上重新评估套装阈值，并以 `GearSetThreshold` source 和稳定 threshold key 合入有效 trait；`CharacterManagementModule` 同步把激活阈值属性并入角色属性快照，不缓存另一份套装状态。
- 单场任务目标边界：`defeat_enemy_in_single_battle` 只消费带非空 encounter id 的单场 `defeat_enemy` 聚合事件；本场 delta 未达到正式 target 时不写部分进度，达到时一次写满。普通 `defeat_enemy` 继续跨事件累计。
- 世界唯一物品任务奖励：角色模块预览并移交 CU-02 世界唯一池的 reserve 原始实例，经 CU-06 任务领取入口将队伍与世界放入同一保存／回滚事务；不得按物品 ID 另造奖励实例。来源配置与读集见 `docs/design/progression/sets_31_40_acquisition.md`。
- 适合：奖励入账、任务推进、成就记录、跨系统成长接线。
- 邻接单元：CU-06、CU-08、CU-09、CU-10、CU-11、CU-13、CU-14、CU-15、CU-19。

### CU-13 progression 内容定义、条件模型、seed 内容

- 背面切入内容：`CombatRearAttackDefinition`、`CombatRearAttackDefinitionValidationRules` 与 `rear_attack_profile` 的 DTO/import/canonical/projector；影袭等级、背击追加武器骰与伤害熟练度见 [优先切背攻击](battle/rear_attack.md)。

- 来源状态分组的内容语义归 `CombatStatusSourceContentRules`；`advance_status_ticks` 通过闭合 payload 投影并校验组合，关联执行读集见[来源状态提前结算](battle/status_tick_advance.md)。

- 文件：
  - `scripts/player/progression/*Def.cs`
  - `scripts/player/progression/*Requirement.cs`
  - `scripts/player/progression/*ContentRegistry.cs`
  - `scripts/player/progression/*ContentRules.cs`
  - `scripts/player/progression/equipment_abilities/*.cs`
  - `scripts/player/progression/gear_sets/*.cs`
  - `scripts/systems/content/traits/*.cs`
  - `scripts/systems/content/practice/*.cs`
  - `scripts/player/progression/definitions/PracticeCatalogDefinition.cs`
  - `data/configs/json/practice/*.json`
  - `scripts/systems/content/equipment_abilities/*.cs`
  - `scripts/systems/content/gear_sets/*.cs`
  - `scripts/systems/content/generation/*.cs`
  - `scripts/player/progression/QuestContentValidator.cs`
  - `scripts/systems/progression/*ContentValidator.cs`
  - `scripts/systems/content/ContentSnapshot.cs`
  - `scripts/systems/content/ContentSnapshotBuilder.cs`
  - `scripts/systems/content/SkillIconAssetCatalogValidator.cs`
  - `scripts/systems/content/ItemIconAssetCatalogValidator.cs`
  - `scripts/systems/content/skills/BattleAttackRollModifierSpec.cs`
  - `scripts/systems/content/skills/CombatSkillAttackDefenseMode.cs`
  - `scripts/systems/content/skills/PendingCastBindingModeKind.cs`
  - `scripts/systems/content/skills/BattleWindupPresentationStyle.cs`
  - `scripts/systems/content/skills/SkillTypedLevelValueModels.cs`
  - `scripts/systems/content/skills/SkillJsonImportContracts.cs`
  - `scripts/systems/content/skills/SkillJsonImportParser.cs`
  - `scripts/systems/content/skills/SkillDiagnosticFixtureProjection*.cs`（仅 diagnostic/test）
  - `scripts/systems/content/skills/SkillCanonicalJsonSchema*.cs`
  - `scripts/systems/content/skills/SkillImportCanonicalJson.cs`
  - `scripts/systems/content/skills/SkillContentJsonAuthoringDomain.cs`
  - `scripts/systems/content/skills/generation/*.cs`
  - `scripts/player/progression/CombatRangedWeaponReactionDef.cs`
  - `scripts/player/progression/SkillDefinition.cs`
  - `scripts/player/progression/definitions/CombatEffectPayloadDefinition.cs`
  - `scripts/player/progression/CombatChainDamageDefinition.cs`
  - `scripts/systems/content/skills/SkillDefinitionProjector.cs`
  - `scripts/systems/content/skills/SkillDefinition*Validator.cs`
  - `scripts/systems/content/skills/CombatDirectionalPiercingDefinition.cs`
  - `scripts/systems/content/skills/CombatApproachAttackDefinition.cs`
  - `data/configs/json/skills/*.json`
  - `data/configs/json/items/*.json`
  - `data/configs/json/traits/*.json`
  - `data/configs/json/equipment_abilities/*.json`
  - `data/configs/json/gear_sets/*.json`
  - `data/configs/json/recipes/*.json`
  - `data/configs/json/{professions,races,subraces,age_profiles,bloodlines,ascensions,stage_advancements,faith}/**/*.json`
  - `data/configs/json/{barriers,barrier_layers,quests,contingency_templates}/**/*.json`
  - `data/configs/json/skill_special_profiles/{manifests,profiles}/**/*.json`
- 细节文档：
  - `docs/design/progression/half_orc_initial_identity.md`
  - `docs/design/progression/orc_initial_identity.md`
  - `docs/design/progression/trait_system.md`
  - `docs/design/progression/faith_system.md`
  - `docs/design/battle/skill_runtime.md`
  - `docs/design/battle/equipment_ability_runtime.md`
  - `docs/design/progression/equipment_sets.md`
  - `docs/design/foundations/content_json_authoring.md`
- 负责：技能、职业、种族、通用 trait、任务、血脉、升华、信仰等静态内容与内容校验。
- 技能强度作者读集：`docs/content/skills/skill_power_assessment.md` 与 repo-local `design-godot-skill` 下的评估脚本、固定场景和版本化基准；仅计算显式输入的边际结果与时间/资源约束，不发布内容或替代 CU-16 的正式战斗规则。常规单技能迭代复用局部基准，新增机制或依赖变更时才扩展读集。
- 承受攻击劣势内容边界：`incoming_attack_roll_disadvantage` 仅用于正持续时间的 status/apply-status，strict JSON/import/immutable definition 与诊断 fixture 同步投影；闭合熟练度触发 `incoming_attack_disadvantage` 由真实攻击事件消费，主动施加结果不直接发奖。作者评估还需覆盖熟练度触发频率、逐级成本及独立评级来源；运行链见 `docs/design/battle/incoming_attack_defense.md`。
- 内容图标边界：`SkillDefinition.IconId` 与 `ItemDefinition.IconAssetId` 只表示 engine-asset catalog ID；空值明确表示无图标。process snapshot 发布前由 `ContentIconAssetCatalogValidator` 校验所有非空 ID 已登记为 `Texture2D`，不把资源路径或 Godot wrapper 带入 definition graph。
- 边界：技能、items、traits、equipment abilities、gear sets、recipes、身份/成长、任务、信仰、屏障、特殊技能 profile、contingency template 与 `gameplay_configuration` 的 production authoring 均从 code-owned JSON 经 strict DTO、plain import model、domain validator 与唯一 projector 发布 immutable Definition；JSON 跨域关系只保存内容 ID，不保存 Resource path、类型名或 authored Resource。`GameplayConfigurationDefinition` 集中拥有成就、据点商店、新游戏队伍/起始武器标签规则、身体防具及生成 BattleSim 基准角色；`ProgressionContentRegistry`、`GameSession`、`SettlementShopService` 与生成门禁不得另存 seed、固定 ID 或按 ID 前缀推断行为。任务失败后的重启规则由 quest closed import kind（`terminal/restartable`）唯一拥有，`QuestDefinition` 只向上层投影 `CanRestartAfterFailure` 语义事实，不能用 `is_repeatable` 代替。contingency template 投影/充能公式归 `ContingencyContentRules`；技能的特殊运行时分派由 closed `runtime_behavior` 投影为 `SkillRuntimeBehaviorKind`，不能按 `skill_id` 文本识别；时间状态 id/tag/release-effect 判定归 `TemporalStatusContentRules`。各 JSON registry 只存在于 `ContentSnapshotBuilder` 的同步构建作用域；跨表校验完成后 process host seal 一个共享 snapshot。`BarrierSkillContentValidator` 在 seal 前用 projected definition 索引双向校验 `layered_barrier` 的 profile 引用与屏障层 breaker skill 引用。session/runtime/UI 只借用同一 epoch 的 immutable Definition graph。只供通用运行时内部结算引用、不得进入任何学习路径的技能使用 `learn_source = internal`。
- gameplay configuration 组合边界：`ContentSnapshotBuilder` 单点导入 `gameplay_configuration`，先暴露其诊断，再把成就 Definition 注入 progression registry。`GameplayConfigurationDefinition.BattleSkillRoles` 是基础攻击角色的唯一配置源；enemy registry、encounter builder、battle runtime、AI、mastery、summon 与生成门禁只消费该 snapshot 投影，不以技能 ID 字面量分派。敌方单位没有配置主动技能时的兜底由 `BattleEnemyDefaultSkillRules` 唯一拥有：优先该基础攻击角色，否则按技能 id 序数取第一个可对敌方单体使用的主动技能，`EncounterRosterBuilder` 与 `BattleUnitFactory` 共用。contingency 的 charge material item 引用由 `ContingencyTemplateCrossDomainValidator` 在 snapshot seal 前校验。
- 技能加载/校验/投影边界：`SkillContentRegistry` 只从 `data/configs/json/skills` 导入 family JSON，负责 import/definition 索引和错误编排。`SkillJsonImportParser` 是 production source 到 `SkillImportModel` 的唯一入口；业务规则唯一从 `SkillImportModelValidator` 进入 Definition validator 组，Definition 字段映射唯一归 `SkillDefinitionProjector`。正式 session/catalog/runtime 只读 process `ContentSnapshot.Skills`。`SkillDiagnosticFixtureProjection` 只把测试专用 `RefCounted` fixture 同步映射到相同 import model，再复用同一 normalizer 与 Definition validator；它不属于 authoring、加载或 publication gate。测试经 `TestSkillDefinitionProjection.ValidateSyntheticSkillFixture` / `ValidateSyntheticEffectFixture` / `ValidateSyntheticCombatProfileFixture` 进入同一路径，不保留基于 authored fixture 的第二套 validator。
- 生成技能验证边界：`SkillGenerationValidationService` 按 schema/strict import → domain-local definition rules → process snapshot 跨域引用 → 注入的 BattleSim gate 固定顺序短路；每段拒绝使用独立非零退出码。schema 门复用 `SkillContentJsonAuthoringDomain` 的 document/template/parser 组合但不重复业务校验；导出 schema 的 `mp_cost`、damage/save tag、effect category 与 attribute-growth 描述同时承担生成约束提示。domain 的通用错误仍保留 `skill.validation.domain_rule`，成长预算使用稳定 `skill.validation.attribute_growth_total` 并定位 `/attribute_growth_progress`、给出期望/实际总量。跨域门只消费 candidate definition 与已发布 `ContentSnapshot`，不会发布或修改 snapshot。`SkillGenerationValidationProtocol` 的独立 v1 JSON/NDJSON 把 stage、`file.json#entry_id`、JSON pointer、稳定 rule ID、expected/actual 固定为机器修复契约，既有离线 validation v1 文本不随之漂移。BattleSim 具体采样和异常阈值由 CU-20 的 adapter 拥有，不能加入 routine regression。
- 施法变体边界：附加配置由 strict import model 经唯一 `SkillDefinitionProjector` 映射为 `CombatCastVariantDefinition` 的不可变 typed 值；地面范围服务的 state/read-view 入口共享该定义，不另存字符串键参数包。字段契约见 `docs/design/battle/skill_runtime.md`。
- 屏障层复用边界：canonical barrier layer 位于 `data/configs/json/barrier_layers/`，profile JSON 只按 `layer_id` 引用；`BarrierDefinitionProjector` 是解析 ID 并组合 immutable layer/profile Definition 的唯一 owner。完整屏障与单层技能不得各复制一份阻挡类别、破解技能或穿越结果。
- CombatEffect 内容边界：JSON `payload` 的 9 种闭集 shape 由 `SkillDefinitionProjector` 一次投影为 immutable `ICombatEffectPayloadDefinition` union；`CombatEffectDefinition`、Definition validator、battle runtime、AI 与描述 formatter 只按具体 payload 类型消费，不保留 `IReadOnlyDictionary<string, object>`、字符串键 getter 或第二条 payload projector。只有进入明确的 battle state / presentation codec 时才允许生成 plain dictionary。多伤害段与目标分类倍率必须走 `CombatDamageSegmentDef` / `CombatTargetDamageMultiplierRuleDef` → `CombatEffectDefinition.ExtraDamageSegments` / `TargetDamageMultiplierRules` typed 投影；`chain_damage` 的基础/导电跳距、包含主目标的目标上限、导电状态/地形与反噬跳距加值走 `CombatEffectDef.chain_*` → immutable `CombatChainDamageDefinition`，旧连锁 `params` 不提供兼容别名；来源绑定的武器额外骰走 `CombatEffectDef.source_bound_weapon_bonus_damage_dice_*` → `BattleStatusEffectState`，由 `BattleDamageResolver` 按状态 `source_unit_id` 与真实武器伤害结算；只对特定心智生效的效果走 `CombatEffectDef.required_target_min_cognition` → `CombatEffectDefinition.RequiredTargetMinCognition` 封闭投影，不从 INT、tag 或描述文本推断；使用者主动直线后撤走 `CombatEffectDef.source_retreat_distance` → `CombatEffectDefinition.SourceRetreatDistance`，方向属于单次 `BattleCommand`，不得塞进 `params` 或技能 id 文本；production 内容校验由 `SkillImportModelValidator` 及其 Definition validator 组负责。
- 状态生命周期内容边界：status/apply-status 的行动跳过、正伤害解除和解除后 successor 必须走 `CombatEffectDef.skip_turn` / `break_on_positive_damage` / `on_removed_status_*` → immutable `CombatEffectDefinition`；successor 豁免 tag、不可驱散与正常行动后消费均是 typed 字段。校验拒绝非状态效果携带、缺失/递归 successor 及非法 save tag；正式转换、伤害/护盾触发、timeline 消费、preview 与 AI 归 CU-15/CU-16，不按技能 id 分支。
- 豁免失败随机状态内容边界：伤害效果可用 `CombatEffectDef.save_failure_status_outcomes` 配置 `CombatWeightedStatusOutcomeDef` 加权池，并投影为递归只读的 `CombatWeightedStatusOutcomeDefinition`；每个 outcome 必须有唯一 id、正权重和单个无独立触发/等级窗/嵌套豁免的 status/apply_status 子效果，且与旧的单一 `save_failure_status_id` 互斥。池只声明通用内容，不从技能 id、状态显示名或描述文本推断分支。
- Shield 内容边界：护盾家族、属性调整值与共享/逐目标投骰分别由 `CombatEffectDef.shield_family`、`shield_attribute_modifier_id`、`shield_roll_per_target` 投影到 immutable `CombatEffectDefinition`；属性只允许六项基础属性的 modifier id，旧 `params.shield_family`、非 shield effect 携带护盾字段以及无骰池的逐目标投骰均由 `SkillDefinitionCombatProfileValidator` 拒绝。护盾数值、替换、preview 与 AI 边际收益归 CU-16。
- 地形移动接触内容边界：移动拦停使用 closed `terrain_contact_mode = interrupt_movement_on_failed_save`，有效触发数、接地要求、格内起步重判、同源实例上限与替换策略均由 `CombatEffectDef` typed 字段投影到 immutable `CombatEffectDefinition`；完整范围、空地、通行与垂直于目标向量的 line 布置由 `CombatSkillDef` typed 字段声明。内容校验拒绝未知模式、缺失豁免、非正触发数、混入伤害/状态 payload 或不一致的实例策略，不在 `params`、描述或技能 id 中编码。
- 索钩登高内容边界：地面登高位移使用 closed `forced_move_mode = grapple_ascent`；水平上限继续由 `forced_move_distance = 1` 表达，垂直上限必须走 `CombatEffectDef.grapple_max_height_gain` → `CombatEffectDefinition.GrappleMaxHeightGain`。逐级高度变化使用互斥的 effect `min_skill_level/max_skill_level` 窗口，不把高度塞进 `params`、射程或技能 id 分支。
- 攻击检定修正契约边界：`BattleAttackRollModifierSpec` 是 skill content-definition owner 下的 plain C# 数据契约，只负责 typed 字段、枚举映射、克隆和字典编解码；`CombatEffectDef`、projected definition、terrain/equipment/runtime 与 AI 共享该契约，但战斗筛选、叠加和生效规则仍由 battle rules/runtime owner 执行。
- 历史物理拆分（零行为变化，2026-07-19/20）：原 registry 的 combat profile/effect 校验拆分为现行 `SkillDefinitionCombatProfileValidator`、`SkillDefinitionDamageEffectValidator` 与 `SkillDefinitionExecuteEffectValidator`；这些 validator 现只接受 plain import/definition graph。equipment ability 的 DTO/payload shape 由 strict parser 拒绝，closed vocabulary 由 `EquipmentAbilityImportVocabularyValidator` 负责，binding/reference 业务校验由 `EquipmentAbilityBindingValidator` 负责，ImportModel→Definition 唯一投影归 `EquipmentAbilityDefinitionProjection`。
- 技能等级值图边界：`CombatSkillLevelOverrideImportModel` 以 nullable typed 字段保留“缺席”与显式零值差异，closed 字段在 JSON parser 边界映射为 CLR enum。`SkillJsonImportParser` 对 level key、null、空 override、字符串值和 closed business string fail closed；effect payload 的 parser-only carrier 不得逃逸到 import model。若 diagnostic fixture 需要构造 JSON 无法表示的非法状态，只能经测试专用 `SkillDiagnosticFixtureProjection` 同步投影到同一 import model/normalizer；不得恢复 Resource loader、TRES adapter 或第二套业务映射。
- 技能 JSON 作者工具边界：`SkillContentJsonAuthoringDomain.CreateImportDescriptor(...)` 是 document load、file-local template merge、strict parser、identity normalize 与 domain-local validation 的唯一组合入口；schema exporter 从完整 `SkillJsonDto` 生成 full entry、schema-only `template` control 与递归 partial template view。阶段 2 完成后转换器和 `.tres` source 已删除，family JSON 是唯一 production authoring truth。
- CombatSkill 边界：`CombatSkillDef.attack_resolution_mode`（authoring）与 `SkillDefinition.AttackResolutionModeKind`（runtime DTO）唯一由 `BattleSkillResolutionRules` 解释为 direct effect / fate attack / force-hit-no-crit。`CombatSkillDef.attack_defense_mode` 经 `CombatSkillAttackDefenseMode` 封闭投影为 `normal/touch/flat_footed`，只声明该技能攻击检定所对抗的 AC 组成，不从投射物种类、职业、标签或技能 id 推断。`CombatSkillDef.projectile_kind` / `CombatCastVariantDef.projectile_kind_override` 由 `CombatProjectileContentRules` 校验并投影；技能级合法值为 `none/nonmagical/magical/current_weapon`，变体空值表示继承且可用显式 `none` 关闭。装备必中主动技能应配 `attack_resolution_mode = &"direct_effect"`，再由 combat effect 的 target/status requirement 与 `BattleDamageResolver` 决定是否生效，不在装备能力 service、技能 id、状态 params 里硬编码“必中”。`CombatWindupDef` / `CombatWindupDefinition` 声明蓄力每挡费用、技能等级挡位上限、基础武器骰倍率、每挡武器骰增量与显式 `BattleWindupPresentationStyle`；样式经 StringName 诊断边界和 strict JSON/import/canonical/projector 转为 immutable `PresentationStyle`，动作时序与图形由 CU-18 拥有，不由技能 ID 推断。`CombatDirectionalPiercingDef` / `CombatDirectionalPiercingDefinition` 只声明逐级基础倍率、成功命中衰减下限、动态体力参数与允许高度差；`CombatApproachAttackDef` / `CombatApproachAttackDefinition` 只声明相对起始格的最大路径高度差，最大推进距离继续使用等级化 `range_value`，目标枚举使用 `current_weapon_plus_configured`。直线路径、绝对高度、阻挡、最短推进、正式武器攻击与 AI 最终位置评分归 CU-15/CU-16；力量/体质换算、蓄力挡位合法性、结算 snapshot 和打断语义同样归 CU-15/CU-16。
- CombatSkill 目标类型边界：`CombatSkillDef.excluded_target_creature_type_tags` 进入 import model 后由 `SkillDefinitionCombatProfileValidator` 校验非空且唯一，再由唯一 projector 投影为 immutable `CombatSkillDefinition.ExcludedTargetCreatureTypeTags`；目标合法性、canonical preview 与 AI 候选共同消费该排除集合，不能用单个 effect 的正向 tag 门禁或技能 id 特例替代。随机书技能候选以实际起始等级和一槽费用排除 MP 消耗超过 40 的内容，选中耗蓝技能后 `RandomStartingSkillResourceSupportService` 将随机法力池抬到至少可支付一次该技能。
- 主动施法反应内容边界：`CombatSpellReactionDef` 进入 import model 后经 `SkillDefinitionCombatProfileValidator` 校验并由唯一 projector 投影为 `CombatSpellReactionDefinition`，只拥有精确待机状态、触发投送类别、反应技能、所需武器族、维持豁免公式及逐级命中/DC 曲线；`SkillImportModelValidator.ValidateBatchMessages(...)` 还校验反应技能引用存在且是包含武器骰伤害的主动 unit skill。状态生命周期、触发时序、标准攻击结算、法术中断和 AI 收益归 CU-15/CU-16，不按具体弓手技能 id 分支。
- 远程武器受击反应内容边界：`CombatRangedWeaponReactionDef` 进入 import model 后经 `SkillDefinitionCombatProfileValidator` 校验并由唯一 projector 投影为 `CombatRangedWeaponReactionDefinition`，只拥有精确待机状态、允许武器族、反应伤害标签、独立攻击防御模式、逐级命中曲线、命中/未命中触发开关、单次层数消耗和暴击许可；法珠数量与持续时间继续由逐级唯一 active status effect 声明。主武器骰快照、触发时序、状态消费、正式反击、preview/HUD 与 AI 边际估值归 CU-15/CU-16，不按法师技能 id 分支。
- 装备能力内容边界：`EquipmentAbilityContentJsonAuthoringDomain` 只从 expanded JSON 导入 strict DTO；`EquipmentAbilityImportGraphMapper` 映射 plain ImportModel，`EquipmentAbilityPureContractValidator` 先以 `EquipmentAbilityImportVocabularyValidator`（复用 `EquipmentAbilityClosedVocabulary` / `EquipmentAbilityPayloadKindCatalog`）做 domain 闭集校验，再按 `EquipmentAbilitySupportContract` 的 lane/门禁/fact 合同拒绝 runtime 会忽略的内容；JSON domain、registry 直接 ImportModel `Rebuild`、装备闭包生成与离线 CLI 共用这一入口。kind 表、支持合同数据、闭集词汇、payload catalog、mapper/projection/validator 的 kind 路由与 payload 逐字段拷贝、trigger-timing 与 handler spec、`[JsonSerializable]` 与显式 null 路径由 `tools/equipment_ability_contract_codegen/equipment_ability_contract.json` 生成到两个 `equipment_abilities/generated/` 目录，`magic.csproj` 与离线 CLI 在 CoreCompile 前只读检查（构建需要 Python）；新增 kind 先改 manifest。`EquipmentAbilityDefinitionProjection` 是进入 immutable runtime Definition 的唯一投影，经 `EquipmentAbilityKindWire` 把 kind/fact wire id 解析为 typed enum（类型以 `symbolOverrides` 归入 content_definition）。词表与正式规模以源文件和 production JSON 为准，不在此写死。trait、skill、windup skill 与外部 status catalog 是生产构建必填依赖；status 仍由系统声明、技能 effect、trait passive status 与全部 pack 创建型 action 组成两阶段目录，再校验 condition/fact/action 引用。召唤、附近单位、追击、时间进度、认知、减伤、伤害转治疗、状态栈、随机分支、临时边与成长状态都必须走对应 plain payload ImportModel→Definition，不从技能/装备名字推导。`grant_skill`、`on_battle_end`/`after_battle` ghost、全部 authoring Resource/TRES adapter/converter 与 Resource fallback 均已删除；battle/runtime 只接受 Definition/spec。
- 装备能力状态/aura/fatal/替换 ABI：binding 的 `activation_status_id` 只引用已声明状态，并把该状态投影为独立稳定能力来源；`mitigation_auras` 声明 aura id、格半径、阵营、damage tag 与 mitigation tier；fatal intercept 的 `success_actions` 只允许 `apply_status` / `trigger_skill`，其中创建状态也进入两阶段声明目录；`add_damage_dice` 的 `replacement_group_id/replacement_priority` 声明附伤 action bundle 的互斥组与优先级。四类字段都由 `EquipmentAbilityBindingValidator` / `EquipmentAbilityPayloadValidators` fail closed，并经 `EquipmentAbilityDefinitionProjection` 投影，不从状态名、技能名或装备名推断。
- 属性内容规则边界：`AttributeContentRules` 是 armor/shield/dodge/deflection/natural-armor 五种 AC component id、typed kind、双向映射、只读顺序与 membership 的唯一 owner；`AttributeModifierContentRules` 唯一拥有 flat/percent modifier mode 双向映射，authored Resource、typed definition、属性服务与装备服务共同消费，不由 `AttributeModifier` Resource 反向向 runtime 提供 converter。装备能力 authoring 校验和属性、world、battle 消费者共同依赖这些 content-definition 规则，不在 runtime service 或 validator 内复制白名单。
- 装备能力状态/后置动作边界：状态锁定（如 counterattack/guard/dodge bonus）、强制位移免疫等由 `ApplyStatusActionPayloadDefinition` typed 字段进入 runtime status；`after_skill` / `after_damage` 的直接伤害、治疗、清状态、按 fact 治疗、状态栈消费等继续消费 typed action Definition。有时限 target mark 自己持有剩余 TU 并随目标状态时间线推进；同一 `mirror_status_id` 只聚合展示，不合并多个来源时钟。到期通过 `on_target_mark_expired/after_status_expired` 分发一次反应；授予技能和击杀来源条件消费 shared fact query，不从授予技能 id 或武器 id 推导特例。
- 装备能力来源生命周期边界：`BattleEquipmentAbilityProjectionService` 纯计算 sources、binding 级 temporal modifiers 与 cognition ceiling modifiers，不原地改写单位；`BattleUnitFactory.RefreshEquipmentProjection(...)` 由 `BattleUnitEquipmentAbilityProjectionState` 深拷贝并一次提交三个组件，计算或提交失败时旧投影保持完整。认知上限 modifier 必须使用封闭 `BattleCognitionKind`，按来源装备 instance/binding 随完整投影建立和移除，不把派生有效认知写进持久状态。提交后才由 `BattleEquipmentAbilityRuntimeService`（经其持有的 `BattleEquipmentTargetMarkResolver`）按来源单位、装备实例和 binding 清理已经失去投影来源且声明 `remove_on_source_missing` 的 typed target mark；这类来源移除只重建或删除镜像状态，不分发自然到期反应。同一刷新边界还由 `BattleEquipmentStatusActionResolver` 清除声明 `remove_on_source_deactivated` 且 typed provenance（source kind + effective source key + binding）精确匹配失效来源的 status，provenance 是 `BattleStatusEffectState` 上的 battle-local 字段，不进状态字典 codec。正式换装直接消费刷新结果；装备耐久摧毁则由 `BattleDamageResolver.ResolveEffects/ResolveAttackEffects` 在完整效果结算后统一触发刷新，因此普通技能、冲锋/连击、ground effect、内部技能与装备立即攻击共享同一清理边界；可用的 `BattleEventBatch` 同步记录受影响的来源/目标单位。
- 装备能力 fact 来源隔离边界：`status_stacks` 可通过 `EquipmentAbilityFactQueryDefinition.RequireSourceUnitMatch` 要求目标状态的 `source_unit_id` 与当前装备能力来源单位一致；不匹配时返回 0。需要来源私有的命中、追加骰、消费或击杀条件时复用该 fact，不按具体状态或武器 id 增加运行时分支。
- 装备投射类别边界：`BattleEffectCategoryResolver` 只从 typed `projectile_kind` 与当前 cast variant override 派生 `projectile` + `magical_projectile/nonmagical_projectile`；这些派生类别不得直接写入 `delivery_categories/effect_categories`，也不得从职业、magic tag、射程、伤害、豁免或技能 id 推断。`current_weapon` 仅在本次 effect 含武器伤害且当前运行态与正式物品定义均确认主手为 ranged 时派生非魔法投射；显式 `magical` 不会再补成非魔法投射。可能随远程武器命中穿越屏障的毒素、石化等附加类别仍由 reaction 的 `projected_effect_categories` 显式声明，`EquipmentAbilityContentRegistry` 在加载期校验它覆盖可从 typed damage/save payload 推导出的类别；运行时不从具体武器 id 兜底推导。
- 适合：新增或修改 progression 内容、条件模型、静态内容引用。
- 邻接单元：CU-02、CU-11、CU-12、CU-14、CU-15、CU-16、CU-19。

### CU-14 progression 规则与跨系统属性服务

- 文件：
  - `scripts/systems/progression/ProgressionService*.cs`
  - `scripts/systems/progression/Promotion*.cs`
  - `scripts/systems/progression/Profession*.cs`
  - `scripts/systems/progression/SkillMergeService.cs`
  - `scripts/systems/progression/AttributeGrowthService.cs`
  - `scripts/systems/progression/CharacterCreationService.cs`
  - `scripts/systems/persistence/GameSession.StartingBoons.cs`
  - `scripts/systems/progression/StartingBoonResourceSupportService.cs`
  - `scripts/systems/progression/CharacterHealthGrowthRules.cs`
  - `scripts/systems/progression/CharacterCreationIdentityOptionService.cs`
  - `scripts/systems/progression/CharacterProgressionCapabilities.cs`
  - `scripts/systems/progression/RacialGrowthService.cs`
  - `scripts/systems/game_runtime/GameRuntimeFacade.cs`
  - `scripts/systems/world/WorldTimeSystem.cs`
  - `scripts/player/progression/AttributeContentRules.cs`
  - `scripts/player/progression/ActionCadenceContentRules.cs`
  - `scripts/systems/attributes/AttributeService.cs`
  - `scripts/systems/attributes/AttributePermanentChangeSource.cs`
- 细节文档：
  - `docs/design/progression/character_module.md`
  - `docs/design/progression/half_orc_initial_identity.md`
  - `docs/design/progression/skill_driven_promotion.md`
  - `docs/design/progression/profession_ranks_1_20.md`
  - `docs/design/progression/warrior_rank_features.md`
  - `docs/design/progression/trait_system.md`
  - `docs/design/progression/faith_system.md`
  - `docs/design/progression/fate_runtime.md`
  - `docs/design/battle/counterattack_system.md`
  - `docs/design/battle/action_cadence.md`
- 负责：成长公式、职业规则、技能规则、建卡规则、属性计算。
- 通用能力检定：`AbilityCheckService` 只结算 d20、明确属性调整、typed equipment exploration bonus 与 DC；`EquipmentExplorationModifierResolver` 从 CharacterManagement 的有效特性投影和真实装备来源筛选 binding，不把检定 bonus 写入六维基础属性。正式玩家入口在人物管理窗口“探索”页，结果无任务、奖励或资源副作用。
- 年龄与成长度：`CharacterCreationService`、`IdentityPayloadValidator` 的年龄一致性校验和 `RacialGrowthRules.ApplyAttributeSources` 的年龄投影独立于可选 G profile；无 G 身份也走同一年龄合同，不以空收益成长条绕过。自然步进由 CU-12 的 `RacialGrowthService` 经 `GameRuntimeFacade` 接入，奖励 G 复用角色奖励事务；寿终与长期休养仍未新增。
- 身份 trait 属性链：`ContentSnapshot.Traits` 冻结后注入 `ProgressionIdentityCatalogData.TraitDefs`；`CharacterCreationService` 通过 `CharacterTraitService` 的共享身份与character特性收集／堆叠规则构建出生属性上下文。装备条件 trait 使用 `CharacterManagementModule` 同一次上下文中的有效装备视图，人物详情与战斗装备刷新复用该条件，不在 UI 或种族 ID 分支另算。详见 `docs/design/progression/dwarf_initial_identity.md`。
- 人类开局奇遇：strict JSON → `StartingBoonContentRegistry` → `ContentSnapshot.StartingBoons`；登录壳持有建卡草稿与封存提交，`GameSession` 在最终确认时抽取并事务授予，`PartyMemberState` 保存历史凭据，斗气配套复用 CU-12 的世界日结算。详见 `docs/design/progression/human_starting_boons.md`。
- 生命成长：严格种族定义 `RaceDefinition.HitDieSides` 与职业生命骰共同参与晋升；`CharacterHealthGrowthRules` 从角色身份属性上下文解析晋升前的自身体质，不读取装备或临时增益。建卡按种族骰满值初始化，晋升只累计一次持久 HP；正式 fixture 与晋升预览消费同一骰档。公式与存档边界见 `docs/design/progression/character_module.md`。
- 边界：promotion 完整提交由 immutable `PromotionCommitRequest` 承载；`PromotionEligibilityRules` 区分基础成长资格与实际满级，`ProgressionService.PreparePromotion` 在 UnitProgress 副本完成结算，CharacterManagement 一次发布。职业晋升历史是唯一消费事实，临时 prompt 由 runtime 持有并在打开时重新查询；人物管理与 G 入口共用该链，暂缓恢复世界／战斗流程。永久属性写入授权由 `AttributePermanentChangeSource` 承载（protected custom stat 仅 CharacterCreation 或显式授权 StoryScript 可写）。建卡候选、建卡提交与 identity payload 校验只接收 process snapshot 的不可变 `ProgressionIdentityCatalogData`，不得接收或回查加载期 `ProgressionContentRegistry`；registry → definition 投影只发生在 CU-13 的 snapshot 构建边界。技能书只通过 `ICharacterSkillLearningGateway` 查询功法学习资格并提交学习，黑兆只通过 `ICharacterMemberStateQuery` 查询成员，Fate guidance 只通过 `IFateCharacterGateway` 读取队伍/成员并提交成就；这些 domain service 不持有或向下转型 `CharacterManagementModule` composition root。默认建档角色不预置职业进度或职业核心技能；随机书技能候选排除起始等级一槽 MP 消耗超过 40 的内容，`RandomStartingSkillResourceSupportService` 在选中耗蓝技能时原子授予 0 级 `basic_meditation`、解锁 MP，并把初始 `mp_max/current_mp` 设为该技能实际消耗至 40 的闭区间内随机值。`ProgressionService` 的 selection、tag deficit、dedupe、preview 与晋升候选副本 全部使用 `List` / `HashSet` / typed CLR Dictionary；顺序由 List 保留，HashSet 只做 membership，持久字段显式写入 `StringNameList`，业务算法和晋升候选副本不创建 Godot Array/Dictionary。`ProgressionService` 的手动学习入口拒绝 `internal` 以及职业/身份授予来源；内部 SkillDef 只能由明确持有其定义的运行时服务直接结算。`AttributeService` / inventory / trait / character-management 运行时只消费 plain `AttributeModifierDefinition`、CLR-backed `DerivedAttributeRule` 与 `AttributeContentRules` 固定属性契约；authored `AttributeModifier : Resource` 只在内容投影输入端存在，不由运行时动态创建。generic trait 属性入口是 `trait_attribute_modifiers`（保留 modifier 自身 source_type/source_id，不并入 equipment/passive 默认来源）；基础六维派生的 `*_modifier` 可被 modifier overlay 叠加但不回写基础属性或成长事实；AC component 的集合与 membership 由 `AttributeContentRules` 拥有，`AttributeService` 只负责汇总计算；BAB 直接消费 `ProfessionBaseAttackProgression`。
- Weapon-training 晋升边界：`SkillProfessionPromotionRules` 是带 `weapon_training` 标签的技能能否触发职业升级的唯一判定。该类技能仍可学习、设为 core、增长 mastery/skill level，但 `PromotionEligibilityRules.IsReadyTrigger` 统一消费此规则，候选发现与 `ProgressionService.PreparePromotion` 都不能把它作为成长触发技能；`CharacterManagementModule` 只过滤本次 weapon-training mastery delta 产生的 pending choice/modal，不删除 canonical owner 中由其他技能产生的既有 choice。
- 适合：成长规则、属性公式、建卡候选、职业/技能规则。
- 职业特性链：strict职业JSON的rank_features进入不可变ProfessionRankFeatureDefinition；ProfessionRankFeatureRules从有效职业派生，AttributeService消费固定属性，PassiveSourceContext向CU-15的BattleUnitFactory投影同一特性和核心归属。BattleProfessionFeatureState的防御间隔／恢复次数由战斗拥有，clone／codec／AI snapshot共用；展示与晋升缺口详见战士特性文档，不写入已学技能或永久属性。
- 邻接单元：CU-01、CU-09、CU-11、CU-12、CU-13、CU-15、CU-19。

### CU-15 战斗运行时总编排

- 修炼入战与终局边界由 `BattleUnitFactory`、`EncounterRosterBuilder` 和 `BattlePracticeLifecycleHook` 衔接。友方通过 CU-12 角色网关读取 CU-14 双轨快照，敌方通过 CU-13 内容快照解析已配置的成熟阶段与标志词条。冻结头随战斗单位投影，终局资源写回经同一角色网关递交修炼事实。预览、费用和伤害读集见 [修炼资源闭环](progression/practice_growth.md)。

- 装配边界：组合根先绑定全部 runtime ports，再注入消费者；消费者不操作根的 borrower set。技能预览只借用 `BattleStateReadView` 和窄查询，需修改的模拟显式使用 detached scope，不从 read view 取回真实可写 owner。

- 跨单位准备移动：`BattleEquipmentAbilityRuntimeService.PreparedMovement` 发放来源明确的准备，`BattlePreparedMovementRules` 与 `BattleEquipmentTemporalState.PreparedMovement` 拥有观察后合法性、正常行动窗口和独立额度；`BattleRuntimeModule.PreparedMovement` 通过正式移动链提交。命令、HUD/文本、AI 与范围绘制消费同一规则，旧额外撤步保留独立机会与结束意图。具体读集、生命周期和验证见[海盗船长](progression/pirate_captain_set.md)。

- 额外撤步：`BattleRuntimeModule.BonusStep` 在命令根反应排空后持有原行动的待完成意图；`ChoosingBonusStep` 只接受撤步/跳过，再恢复原面向/结束流程。`BattleBonusStepRules`/移动服务拥有逐格合法性与接触，`BattleSessionFacade`、`GameRuntimeBattleSelection`、`BattleMapPanel.BonusStep`与AI共用该命令/预览。来源与状态规则见[沙漠蝎刺](progression/desert_scorpion_set.md)。

- 远程装备命令读集：`BattleEquipmentRangedRuntimeService` 与单位的 `BattleEquipmentRangedRuntimeState` / `BattleEquipmentRangedCommandState` 拥有每命令命中账本、月标、齐射预留和完成时序；pending transaction 携带命令快照，CU-16 的伤害、预览与 AI 消费 typed 补伤事实。局部月光由 CU-16 的 `BattleLocalIlluminationRules` 查询既有 timed terrain field，CU-18 的棋盘与悬停复用查询。具体合同见 `docs/design/progression/silvermoon_ranger_combat_set.md` 与 `docs/design/battle/equipment_ability_runtime.md`。
- 装备命令预览与统一期望模型边界：`BattleSkillPreviewService`（位于 `runtime/preview/`，由 `BattleRuntimeModule` 直接持有）在 detached 命令作用域内完成全部装备/伏击/防守/缉捕/仪式后置预览，并经 `BattleSkillExpectedOutcomeCalculator` 产出结构化 `BattlePreview.ExpectedOutcomeTyped`；`BattleSkillExecutionOrchestrator` 不再执行后置预览覆写。`BattleAiScoreService` 直接消费 canonical preview 的 `ExpectedOutcomeTyped`，`BattleAiTypedActionHelper` 取消 `RequiresCanonicalUnitSkillPreview` 白名单并对所有合法单位技能走 canonical preview，Unit/Multi-Unit/Ground AI 评估器共用 `BattleAiEquipmentAugmentSearcher` 搜索装备强化选项。CU-06 的选择预览保留已确定的原技能目标与落区，并仅在临时命令中加入悬停的齐射锚点或散射次目标。

- 装备转换与状态完成读集：CU-16 的 `BattleDamageResolver.IncomingConversion*.cs` 通过独立查询/提交端口扩展父伤害包；`BattleStatusCompletionHealingService` 由本单元组装，在时间线到期、死亡及成功退出资源写回前处理一次性状态完成。`IBattleEquipmentMovementQuery` 由装备适配器注入移动服务，路径边起点费用由执行、预览与 AI 共用。字段和来源边界见 `docs/design/battle/equipment_ability_runtime.md` 与 `docs/design/progression/frost_warden_set.md`。
- 命令级附伤与随身领域读集：`BattleRootDamageCommandState` 拥有起手状态及每命令/目标额度，`BattleDamageResolver.CommandDamage` 在完整伤害包后发布合格HP事实；`BattleEquipmentTemporalRuntimeService` 消费 `EquipmentMovingAreaDefinition`，战斗级激活/接触节流归 `BattleEquipmentMovingAreaState`。领域范围展示与伤害/容量判定共用 `BattleEquipmentMovingAreaRules`；免疫边际恢复归 CU-16 的 `BattleDamageResolver.ImmunityRecovery`，头巾/披风式反噬仲裁与冷却归装备 runtime 及 `BattleEquipmentRetaliationState`。来源生命周期和内容例见 [蛇母遗赠](progression/vipers_kiss_set.md)。
- 固定治疗区与团队自由读集：`BattleEquipmentHealingRuntime` 消费装备治疗定义，在 `BattleEquipmentTemporalState` 保存固定中心和驻留时钟，时间线统一推进并复用周期治疗抑制。`BattleEquipmentDefenseRuntime` 管理施放时采样的来源绑定团队增益；移动容量、指定状态免疫和借机免疫分别由现有 temporal、状态应用与移动查询消费。字段及预览/AI边界见 [装备能力运行时](battle/equipment_ability_runtime.md)，内容例见 [自然之语](progression/natures_whisper_set.md)和[北风旅者](progression/northwind_traveler_set.md)。

- 路径旋斩读集：`BattleChargeResolver` 在真实推挤、进格、地形接触、逐格 AOE 与路径收尾处经 `BattlePathSweepPresentationCapture` 发布不可变 `BattlePathSweepPresentation`；`Moved` 与 `AttackExecuted` 分开记录，公共聚合作用域收拢内部反应。`BattlePathSweepPresentationRules` 按 typed 冲锋 / 武器路径攻击选择样式，CU-18 只播放事实。见 [战斗地图呈现](ui/battle_map_presentation.md)。

- 重复攻击表现读集：`BattleRepeatAttackResolver` 同步结算并通过 `BattleRepeatAttackPresentationCapture` 冻结逐段接触与段后参与者状态；`BattleEventBatch` 的嵌套聚合作用域收拢子动作表现，保留规则结果、日志与 dirty facts。样式由 `BattleRepeatAttackPresentationRules` 按 typed 效果与近战武器选择，交给 CU-18 播放，详见 [战斗地图呈现](ui/battle_map_presentation.md)。

- 背面切入：`BattleRearAttackRules` 共用背面→侧面→正面的只读落点计划；`BattleMovementService.RearAttack` 在扣费后重验证并落位，`BattleSkillExecutionOrchestrator` 再运行普通武器链；预览使用落点副本。条件伤害 `target_rear` 由 `BattleDamageBonusConditionRules` 统一读取来源和目标方位；选定目标的伤害范围预览纳入额外武器骰。入口与验证见 [优先切背攻击](battle/rear_attack.md)。

- 面向读集：`docs/design/battle/facing.md`、`scripts/systems/battle/core/BattleFacing.cs`、`scripts/systems/battle/runtime/composition/BattleRuntimeModule.Facing.cs`。结束命令先排空反应，再进入 `ChoosingFacing`；确认后才运行回合结束钩子。

- 文件：
  - `docs/design/battle/runtime_dependency_boundaries.md`
  - `scripts/systems/battle/runtime/composition/*.cs`（`BattleRuntimeModule*.cs`、`BattleRuntimeModuleBorrowerSet.cs`、`BattleRuntimeServices.cs`、`IBattleLifecycleHook.cs`）
  - `scripts/systems/battle/runtime/bridges/*.cs`（`*BridgeService*.cs`，`composition` 层窄端口实现）
  - `scripts/systems/battle/runtime/execution/*.cs`（`BattleSkillExecutionOrchestrator*.cs`、连锁/随机链/九响执行及 `IBattleSkillExecutionRuntimePort.cs`，`battle_skill_execution` 层）
  - `scripts/systems/battle/runtime/{preview,timeline,ground,movement,ai,reactions,barriers,equipment,setup,settlement,skills}/*.cs`（`battle_runtime_isolated` 层按职责分子目录，均通过 `IBattle*RuntimePort` 解耦，无 `composition` 反向直连）
  - `scripts/systems/battle/runtime/{contracts,presentation_capture,queries}/*.cs`（`domain_state` / `domain_runtime`）
  - `scripts/systems/battle/rules/BattleSkillTargetPlanRules.cs`
  - `scripts/systems/battle/rules/BattleChainDamagePreparationRules.cs`
  - `scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator*.cs`
  - `scripts/systems/battle/core/BattleDamagePreviewContracts.cs`
  - `scripts/systems/battle/core/BattleSkillExpectedOutcomeContracts.cs`
  - `scripts/systems/battle/fate/*.cs`
  - `scripts/systems/battle/terrain/*.cs`
  - `scripts/systems/battle/core/BattleCommand.cs`
  - `scripts/systems/battle/core/BattlePreview.cs`
  - `scripts/systems/battle/core/BattlePreviewProjection.cs`
  - `scripts/systems/battle/core/AutoCastRequest.cs`
  - `scripts/systems/battle/core/Contingency*.cs`
  - `scripts/systems/battle/core/BattleChangeFlags.cs`
  - `scripts/systems/battle/core/BattleObjectiveRuntimeContracts.cs`
  - `scripts/systems/battle/core/BattleObjectiveRuntimeCodec.cs`
  - `scripts/systems/battle/core/BattleObjectiveRuntimeStateFactory.cs`
  - `scripts/systems/battle/core/BattleObjectiveProgressSnapshot.cs`
  - `scripts/systems/battle/core/BattleScenarioActorSpawnRequest.cs`
  - `scripts/systems/battle/core/BattleEventBatch.cs`
  - `scripts/systems/battle/core/BattleEventBatchProjection.cs`
  - `scripts/systems/battle/rules/Battle*.cs`
  - `scripts/systems/game_runtime/BattleSessionFacade.cs`
  - `scripts/systems/game_runtime/GameRuntimeBattleLootCommitService.cs`
  - `scripts/systems/game_runtime/IGameRuntimeBattleLootCommitPort.cs`
  - `scripts/systems/battle/sim/*.cs`
- 细节文档：
  - `docs/design/battle/runtime_module.md`
  - `docs/design/progression/half_orc_initial_identity.md`
  - `docs/design/battle/objective_runtime.md`
  - `docs/design/battle/skill_runtime.md`
  - `docs/design/battle/equipment_ability_runtime.md`
  - `docs/design/progression/equipment_sets.md`
  - `docs/design/battle/counterattack_system.md`
  - `docs/design/progression/fate_runtime.md`
- 负责：开战、时间轴、命令 preview/issue、技能执行、typed objective 求值、原子终局、战斗结算与战斗内运行时编排。
- 召唤到期边界：`BattleTimelineDriver` 先推进 TU 并计入刚过去的 Control 占领区间，再经 `IBattleTimelineRuntimePort` / `BattleTimelineBridgeService` 调用装备召唤清理；清理先于状态周期、地形、读条和 ready，静滞不延长绝对 TU 期限。沿用正式召唤移除入口，同 batch 发布单位/占格变化与日志，不产生击杀/掉落，整批结束后统一判断 objective 终局。推荐同时读取狼弓、temporal status 与 objective 回归。
- Objective 初始化边界：Elimination、Boss、Rescue、Escape、Escort、Defense、Intercept、NodeOperation、Control 共享同一原子终局管线；具体 objective runtime 必须在地形格、双方单位和 scenario actor 放置完成后绑定。Boss/Intercept 由 roster actor id 在敌方 active index 唯一解析目标 unit 并冻结初始持久队员；Rescue/Escort/Defense 由 encounter `scenario_actors` 以 enemy template 只读投影构建 `source_member_id == ""` 的 battle-only 友方 AI 单位，并按类型化入口边/纵深放置，objective 再以稳定 actor id 唯一绑定。Rescue 只允许初始持久队员相邻交互，Escort/Intercept 目标自动寻路到类型化出口并在阻路时等待重寻路，Defense 冻结开战 TU/deadline 并要求目标存活到时。Escape 由类型化 map edge/depth 解析冻结出口格，以正式 footprint 地形/内部阻断边规则验证全体必需队员可同时无重叠落位；Escort/Intercept 同样验证目标完整 footprint 可进入出口。NodeOperation 为任意正数个 authored node 冻结唯一、可通行且初始化时未占用的实际坐标，只允许初始持久队员在同格或相邻格以 typed Interact 消耗 1 AP 推进完成位。Control 冻结任意正数个互不重叠的可通行边缘区域，验证双方至少一个完整 footprint 合法落点，并由 timeline driver 按每个独占区与 `tu_delta` 推进双方分数；争夺/中立不计分，同刻达标为 Draw。地形相关绑定失败先参加既有 terrain/placement 重试；每轮 failure snapshot 取最新 attempt，终端绑定或普通布阵穷尽必须清 pending loading、释放 battle save lock，延迟终端失败还要执行 canonical world-sync flush，且不得回退为歼灭。只有显式声明空地形代表异步 pending 的生成器可跨 frame 重试。
- Typed 模拟开战边界：`BattleStartUnitRoster` 只接收调用方刚创建且不再保留的 mutable `BattleUnitState`，复制列表容器后由 `BattleRuntimeModule` 在 start 内一次性消费；空列表仍作为显式提供并进入既有开战单位校验，重复消费或同一阵营同时出现在 context canonical payload 与 typed roster 中会被拒绝。普通 `BattleSimRunner` 的 start context 只保留地形、出生点和选项，双方单位经该 typed 通道交接，runtime 不复制 unit graph，也不把它们重新 strict parse。`BattleSimFormalCombatFixture` 由 `BattleSimFormalRuntimeStartInput` 绑定 caller-owned context lease 与同批构建的 enemy-only roster：敌方保留 factory 已生成的 runtime-only projection，友方继续由 character gateway/party active roster 构造；context 必须完全省略 `enemy_units`，不能形成同侧双重真相。
- 物理拆分与 owner 收敛（2026-07-19/21/24）：`BattleSkillExecutionOrchestrator` 的技能预览链拆分为 `BattleSkillPreviewService`、目标校验（含死者目标/execute/体型门槛）拆分为 `BattleSkillTargetValidationService`、链式伤害拆分为 `BattleChainDamageService`、随机链目标抽样拆分为 `BattleRandomChainSkillService`；orchestrator 持有这四个子 service，子 service 借用 runtime，并在 teardown 时断开 borrower。预览只消费 runtime 查询端口和目标校验器，不持有执行器；目标校验拥有随机链候选池，只通过单一委托查询 scoped skill level。共享目标计划、连锁准备、地面裁剪归规则层，伤害/裁剪/连锁结果归 core 独立契约。详见 `docs/design/battle/runtime_dependency_boundaries.md`。`BattleRuntimeModule` 第一批拆出 spawn 放置（`BattleSpawnPlacementService`）、特殊技能门禁与状态写入（`BattleSpecialSkillGateService`）、移动与强制位移（`BattleMovementCommandService`）、metrics/报告/effect origin（`BattleMetricsReportService`），第二批拆出 AI 决策绑定（`BattleAiDecisionBindingService`）、contingency 桥（`BattleContingencyBridgeService`）与只读命令 preview/entry 校验（`BattleCommandPreviewService`）。七个 module-owned service 都弱借用 module，并由 owner-local `BattleRuntimeModuleBorrowerSet` 作为唯一有序组合源正序绑定、逆序解绑；原 `BattleTimelineStatusBridgeService` 因没有独立状态或 capability 已删除，纯转发直接归回既有 owner。teardown 先关闭 AI callback consumer，再断开该 borrower set，最后释放底层 sidecar。`BattleGroundEffectService` 持有的 coord/relocation/validation 子服务同样由 parent 正序接线、逆序断开 runtime/owner/sibling borrower。主文件保留生命周期、命令入口与真正的跨 owner 编排，不再拥有 AI/timeline/contingency 的具体桥接实现。装备技能 usage 与 granted-skill reaction 的真实提交归 `BattleSkillExecutionOrchestrator`，preview service 不执行提交副作用；回合开始的 contingency/auto-cast 编排仍归 module/timeline owner，metrics service 只记录指标。装备规则依赖由 `BattleRuntimeModule.BindEquipmentRulePorts()` 集中装配：`BattleEquipmentAttackModifierResolver` 显式实现 `IBattleEquipmentAttackCheckQuery` / `IBattleEquipmentDamageQuery`，`BattleEquipmentAbilityRuntimeService` 显式实现 `IBattleEquipmentCombatReactionSink`；rules 不引用 module/concrete runtime，getter 不执行 setup/rebind，teardown 先解绑 query/sink consumer 再释放 provider。
- Contingency capability 边界：`BattleContingencySystem` 只弱借用 `IBattleContingencyRuntimePort`；该端口由 `BattleContingencyBridgeService` 实现，集中提供当前 state/grid/skill 查询、玩家学习来源复核、source-event 编号、同步 auto-cast 与 owner overlay 刷新。system 不再反向依赖 `BattleRuntimeModule`，但 auto-cast 仍在原调用栈内使用同一个 `BattleEventBatch` 直接进入 orchestrator，保留递归 reaction 的可见顺序与 effect-origin scope；module teardown 在解绑 bridge borrower 前先清除此端口。
- 反击编排边界：`BattleAttackActionCoordinator` 唯一拥有 reaction root batch、root/action ID、logical-action stack、depth/work guard 与最外层 drain；`BattleEffectExecutionContextService` 唯一拥有 effect-origin stack。`BattleDamageResolver` 只发布 immutable `BattleAttackResolutionFact`，`BattleCounterattackSystem` 按 `(ActionId, attacker, defender)` 去重并 FIFO 排空，`BattleCounterattackQueryService`/`BattleCounterattackRules` 在 drain 时复核 capability、单位、控制、反应预算和正式即时攻击 availability。counterattack origin 禁止直接再次触发反击，但保留 contingency/equipment 同步递归；command、timeline、AutoCast、repeat、charge、ground 与 equipment immediate 全部复用当前 root 的同一 `BattleEventBatch`。`BattleImmediateWeaponAttackService` 与 `BattleWeaponAttackOutcomeCommitter` 是 counterattack/equipment immediate 以及标准武器 outcome 的共享 typed owner；反击 definition availability 与正式施法共同消费 CU-16 的 `BattleSkillWeaponRequirementRules`，门槛失败发生在 attempt cost/chance RNG 前。preview 链不查询或投影反击 capability/readiness/risk，真实反击只由正式提交后的攻击事实触发。生产内容当前不自动安装 capability。
- Terrain/Fate capability 边界：`BattleTerrainEffectSystem` 只弱借 `IBattleTerrainEffectRuntime`，通过该端口读取 state/grid/damage resolver 并提交 changed facts、状态时钟、日志、击倒与贡献；`FateRuntimeModule` / `MisfortuneGuidanceService` 只借 `IMisfortuneGuidanceBattleQuery` 查询 calamity snapshot 与 reason。两个 domain owner 都不持有或接收 `BattleRuntimeModule` concrete composition root；显式端口实现集中在 `BattleRuntimeModule.DomainPorts.cs`，调用顺序仍保持同步。
- 地形移动接触运行时边界：`BattleGroundSkillValidationService` 对 preview/commit 共用完整面积、占用、footprint 与 layered barrier 校验；`BattleTerrainEffectSystem` 唯一拥有 timed field 的命令内去重、豁免、有效触发递减、同源替换与整组移除。普通 Move 失败仍按原选定路径全额支付并锁定；`BattleMovementService` 的技能步进、`BattleChargeResolver` 的冲锋和 `BattleSpecialSkillResolver` 的非 blink/jump 强制位移均在每步提交后调用同一接触 owner，格内起步按 authored 开关重判。飞行豁免只由接地开关决定，传送/交换/生成/复活不接入；来源倒下不清 timed field。canonical preview 通过 typed `BattleTerrainContactPreviewData` 暴露 DC、次数、持续时间和接触条件，熟练度只在失败实际拦停时由 terrain runtime port 提交。
- 装备移动轨迹边界：`EquipmentMovementTrailDef` 投影离开格、持续 TU、接触伤害与 usage；普通 Move 和装备冲锋都由正式移动提交生成 terrain trail。命令级 replacement 只保留最高优先级轨迹，避免同次冲锋重复留下普通与强化轨迹；接触伤害携带 `BattleEffectOrigin.EquipmentAbility()`，不会回流触发只接受外部伤害的装备反应。
- 装备空间与吞法边界：`BattleEquipmentSpatialRuntime` 消费正式自愿传送完成事实并拥有权限、用量和定时检查；`BattleGroundRelocationService` 负责落位及接触顺序，`BattleGridService` / `BattleMovementQueryService` 共用相位路径预算。`BattleDamageResolver` 在攻击检定前调用空间反应端口，在减伤后、护盾前调用吞法端口；`BattleEquipmentSpellAbsorptionResolver` 经独立的 `IBattleEquipmentPreShieldSpellAbsorptionPort` 接入，统一处理准备、吸收、释放、来源刷新、到期及死亡/退出清理。预览只作用于 detached state，HUD 与 AI 消费相同规则及明确的接触不确定性。内容合同与限制见 [虚空行者](progression/void_walker_set.md)。
- 战利品提交边界：`BattleRuntimeLootResolver` 对 `random_equipment` 只输出包含 `item_id / quantity / drop_luck` 的 typed request，不在战斗结算阶段预生成实例。`GameRuntimeBattleLootCommitService` 只弱借 `IGameRuntimeBattleLootCommitPort`，拥有掉落合并、灾厄碎片章节上限、随机装备请求提交、fatal/non-fatal 判定；facade port 把掉落写入不受容量限制的战后暂存仓库（复用同一 warehouse 铸造路径），在同时拥有 world unique-pool、session 与 equipment-drop service 的事务边界决定转移唯一原实例或生成普通装备，并拥有 opaque 暂存+fate+unique-pool checkpoint 的捕获与恢复；暂存掉落与 `BattleDeathCommitResult` 阵亡遗物由 facade 整理为持久化的 `PartyState.PendingBattleLoot`，经 `battle_loot` 结算窗口与 CU-10 的 `BattleLootSettlementService` 由玩家确认后才按容量入库。单条非法掉落只恢复 entry checkpoint 并记录丢弃，致命失败恢复整批 checkpoint；外围 battle finalization transaction 继续负责角色/世界 staging 与 flush 失败的完整回滚。
- Timeline/status owner 边界：`BattleTimelineDriver` 真实拥有 timeline phase、current TU、`tu_per_tick`、ready unit、action-threshold 校验/日志、stamina 与 Control objective 分数推进；`BattleStaminaRecoveryRules` 唯一提供 stamina tick 数、体质/恢复百分比与休息倍率换算，timeline 提交与 AI 只读未来投影共同消费，不再各写一套公式；`BattleUnitActionClockState` 唯一持有 unit action progress、threshold 与 action-rate remainder，并原子累计余数和扣除全部 crossing，`BattleTemporalStatusService` 只决定进度倍率与运行时状态操作，时间状态 id/tag 与 release-effect 闭集判定由 CU-13 的 `TemporalStatusContentRules` 唯一拥有；`BattleUnitCooldownState` 唯一持有 unit cooldown map 与 last-turn TU anchor，并原子执行 anchor 重基准、粒度判定与合法冷却推进；`BattleRuntimeSkillTurnResolver` 真实拥有 current-TU/静滞/turn-start 调度、非法粒度日志、turn timer 与状态周期 tick/duration/turn-start 规则，并按状态应用时的 current TU 初始化 `next_tick_at_tu`，同时在非静滞单位的 status phase 调度 `BattleUnitShieldState` 原子推进/到期清空护盾 duration。step 开始时已处于 `time_stasis` 的单位整步冻结护盾 duration，即使静滞在该 step 末到期也从下一 step 才恢复。`BattleRuntimeModule.MarkAppliedStatusesForTurnTiming(...)` 只保留“先初始化 tick anchor，再通知 Fate”的跨 owner 编排。timeline step 继续按 current TU → Control 区域归属/计分 → 状态 tick/duration → 场地时效 → pending cast → ready collection/sort 推进；unit activation 继续按 trait turn-start → cooldown/turn timer → metrics/contingency/sequential auto-cast → AP/移动点重置 → turn-start status/control 推进。
- Source-scoped 状态聚合边界：状态 state 保存各来源独立的层数、时长与 tick anchor，turn resolver 分别推进和结算；聚合层只供存在性、驱散、HUD 与通用查询。canonical preview 与 AI 使用同一纯合并语义计算候选来源的边际变化，来源倒下不会清除既有贡献，驱散聚合状态会一次移除全部来源。主动技能的默认高伤骰熟练度由 `BattleSkillMasteryService` 统一消费 damage result 的 4/5 理论最大值或暴击事实，并要求目标有实际 HP 伤害或护盾吸收；范围目标分别计量，状态周期伤害不再次入账。
- 承受攻击劣势运行时边界：`BattleIncomingAttackDisadvantageRules` 为正式命中 metadata 与 fate-aware preview 统一合并目标防护，来源已有劣势和强制命中不产生新增贡献。`BattleDamageResolver` 每次检定捕获唯一状态来源，经 `IBattleIncomingAttackDisadvantageSink` / `BattleSkillExecutionOrchestrator.IncomingDefense` 在伤害及反应后提交 typed 熟练度；runtime 负责 sink 绑定/释放。`BattleAiScoreService.IncomingDefense` 用只读状态投影与 canonical 概率差估计下一次敌方行动的边际防护预算，不计固定状态/控制分。推荐读集及局限见 `docs/design/battle/incoming_attack_defense.md`，专项为 `run_mage_blur_regression.cs`。
- 蓄力 pending 边界：`BattleCommand.windup_tier` 只表达确认前的本次选择；确认后由 `BattleCastingTimeService` 把挡位、属性、总 TU、动态体力、武器骰倍率和武器签名冻结到 battle-only `BattleWindupSnapshot`。`BattleTimelineDriver` 对所有 pending 冻结 action progress，但只把普通读条单位排除在 stamina recovery 之外，因此蓄力单位在非静滞时继续按常规非休息规则恢复体力，完成 tick 亦相同。蓄力不可手动取消；本地硬控、施术者位移、武器变化或目标失效打断并启动完整冷却，HP 损失本身不触发维持检定。目标移动不打断，完成时由 canonical target validation 忽略已清零 AP 但重验其余目标规则，失败记为落空。
- 主动后撤边界：`BattleCommand.source_retreat_direction` 只表达玩家或 AI 对本次 unit skill 选择的精确单位正交方向；`BattleSourceRetreatRules` 以攻击前目标坐标、typed 距离、移动锁定状态、grid step 与 layered barrier 边界构造 preview/execution 共用的直线路径，物理阻挡只缩短位移而不拒绝攻击。`BattleMovementService` 提交实际路径而不扣移动力或记录第二次 action，仍应用经过地格的 terrain contact、changed coords 与 position-changed；手动选择由 `GameRuntimeBattleSelection` 分成目标/方向两阶段，AI unit-skill evaluator 枚举远离目标的方向后逐个进入 canonical preview。需要读条、蓄力、variant、special/random-chain 或自动选向的调用路径不支持该效果。
- 空中牵引边界：`CombatEffectDef.forced_move_mode = airborne_pull`、`forced_move_distance` 与 `forced_move_max_target_body_size` 经 immutable effect definition 投影；单次 `BattleCommand.forced_move_destination_coord` 只保存玩家或 AI 明确选择的最终落点。`BattleAirbornePullRules` 是 mutable/read-view 共用真相，统一检查目标状态、体型、强制位移免疫、曼哈顿距离、向施法者靠近、完整 footprint 空落点与 layered barrier；它有意忽略中间单位和普通高度差。正式 execution 直接迁移到落点，只在那里结算一次 terrain contact，再以通用 `forced_move_applied` 触发后置状态效果；canonical preview 通过 `BattleForcedMovePreviewData` 投影同一计划。`GameRuntimeBattleSelection` 只提供“目标后一次落点”流程；AI 枚举并评分目标-落点组合，评分事实归 CU-20，运行时不得按技能 id 自动牵引。
- 地面强风边界：`wind_push` 的距离、目标体型上限和豁免经 `CombatEffectDefinition` 投影；`BattleGroundRelocationService` 只收集风区内目标并按风向由远到近交给通用 `BattleSpecialSkillResolver`，范围外占位只能阻挡。`BattleWindPushRules` 用 detached state 生成逐目标失败分支落点、豁免概率和阻断原因，`BattleSkillPreviewService` / HUD / `BattleAiScoreService.ForcedMove` 共同消费，AI 按失败概率折算位移、接战、地形、高度和暴露价值。涉及该模式时，推荐同时读取 `CombatEffectDef` / `SkillDefinition` / `SkillDefinitionCombatProfileValidator`、`BattleWindPushRules`、`BattleGroundEffectService` / `BattleGroundRelocationService`、`BattleSpecialSkillResolver`、`BattleSkillPreviewService`、`BattleForcedMovePreviewData` / `BattlePreviewProjection`、`BattleHudAdapter`、`BattleAiGroundSkillActionEvaluator` / `BattleAiScoreService.ForcedMove` 与技能专项回归。
- 踏步攻击边界：`CombatSkillDefinition.ApproachAttack` 标识需要先推进再攻击的 single-unit 武器技能；`BattleApproachAttackRules` 以当前武器射程、等级化推进距离、正交目标、完整 footprint、grid step、layered barrier 与起始 anchor 高度构造 preview/execution 共用的最短直线路径。路径中每一步的全部占用格都按 profile 与起始高度做绝对差比较，`maximum_path_height_delta_from_origin = 0` 因而拒绝任何上坡、下坡或多格单位局部异高。合法性在付费前校验；付费后由 `BattleMovementService` 逐步提交且不扣普通移动力，terrain/barrier/位置变化造成的动态中断会取消攻击但不退款，成功到位后重新校验目标、武器与正式攻击距离，再进入标准武器攻击链。`BattlePreview.source_advance_path` 和 `resolved_anchor_coord` 向 HUD/AI 暴露同一计划；AI 强制走 canonical preview，并以既有伤害、资源与最终位置风险评分，不按技能 id 分支。
- 穿身攻击边界：`CombatSkillDefinition.LineThroughAttack` 标识以直线末端敌人为主目标的 typed 武器技能；`BattleLineThroughAttackRules` 用配置射程、最大允许武器攻击距离、正交关系、完整 footprint、阻挡边/layered barrier、途中单位阵营与敌后空落点构造 preview/execution 共用的有序计划。途中敌人各独立走标准武器攻击，未命中不停止；等级曲线只用整数武器骰组、非负攻击检定加值与成功命中 cap 增长终点的一次主攻击，途中结果不记录技能熟练度。终点命中才由 `BattleMovementService` 重新验证冻结路径和落点并直接提交穿越位移。`BattlePreview.target_unit_ids/source_advance_path/resolved_anchor_coord/hit_preview.Stages` 向 HUD 与 AI 暴露同一目标顺序、落点和 capped-success DP；AI 按阶段概率估值且不按技能 id 分支。涉及该 profile 时，推荐同时读取 `CombatLineThroughAttackDef/Definition/ContentRules`、`BattleLineThroughAttackRules`、`BattleSkillExecutionOrchestrator.LineThroughAttack`、`BattleSkillPreviewService`、`BattleAiScoreService.LineThroughAttack` 与对应技能回归。
- 单位换位边界：`CombatEffectDef.effect_type = position_swap` 经 `BattleEffectKind.PositionSwap` 投影并进入共享 unit execution allow-list；`BattlePositionSwapRules` 是 preview/commit 共用的目标、双方 footprint、占位、静滞、敌方强制位移免疫与 layered-barrier boundary owner，成功时原子交换两方 anchor，不走路径和地形接触。敌方换位使用 effect 自带的 caster-spell 意志豁免，友军自愿换位不豁免。`BattlePositionSwapPreviewData` 同时向 HUD 和 AI 暴露双方落点及成功概率，`BattleAiScoreService` 按目标威胁差、施法者新位置风险和豁免失败率评分。涉及该效果时，推荐同时读取 `CombatEffectDef` / `CombatSkillDef` / `SkillDefinition`、`BattlePositionSwapRules`、`BattleSkillTargetValidationService`、`BattleSpecialSkillResolver`、`BattleSkillPreviewService`、`BattlePreview` / `BattlePreviewProjection`、`BattleAiSkillAffordanceClassifier` / `BattleAiScoreService` 与技能专项回归。
- 索钩登高运行时边界：`BattleGridService.CanGrappleAscent(...)` 是 mutable/read-view 共用的落点真相，要求锚点正交相邻、目标支撑面比当前占用面至少高2层且不超过 effect 上限、落点可占用，并拒绝显式阻挡移动/占位的 edge feature；普通高度步行限制不参与该特例。`BattleGroundSkillValidationService`、`BattleGroundRelocationService` 与 `GameRuntimeBattleSelection` 按单位真实技能等级选取唯一 active effect，preview 与执行共用该规则；提交仍走地面强制位移、屏障边界与 changed-coord 链，不消耗移动力。
- 主动施法反应边界：`BattleSkillExecutionOrchestrator` 只在手动/AI 主动法术已提交 AP、资源与冷却后、应用法术效果前读取状态来源技能的 `CombatSpellReactionDefinition`，按 action progress 与稳定单位顺序执行当前武器仍合法且标准攻击目标校验通过的反应。反应射击复用正式基础攻击、命中、伤害、装备能力、死亡和日志链；只有实际 HP 损失才进入正式体质维持豁免，失败或击倒施法者会中断本次法术且不退款。未触发的后序待机状态保留；自动施法、Contingency、装备触发和 direct auto-effect 不调用该触发点。`BattleRuntimeSkillTurnResolver` 在反应者下一行动开始时清除仍未触发的待机状态，`BattleAiScoreService` 只按当前武器范围内已知主动法术威胁估值。
- 远程武器受击反应边界：`BattleDamageResolver` 在每个独立远程武器攻击检定前冻结实际主武器基础骰与本次 main W 倍率，在原攻击命中或未命中的全部正式结算完成后，经 `IBattleRangedWeaponAttackReactionSink` 同步通知 `BattleSkillExecutionOrchestrator`。orchestrator 只消费由状态来源技能投影出的 `CombatRangedWeaponReactionDefinition`，原子扣除配置层数后建立独立、禁止暴击的攻击检定，并把冻结骰池转换为配置伤害标签；不复制属性/固定加值、暴击骰、bonus W、装备附伤或其他段，也不重检原弹道距离与视线。动态伤害仍经过正式护盾、抗性、死亡和日志链，反应自身不含武器骰标记，因而不递归触发。`BattleRangedWeaponReactionPreviewBuilder` / HUD 公开公式，`BattleAiScoreService.RangedWeaponReaction` 只按持续窗口内可用弓弩威胁、法珠 cap 和现存法珠计算边际期望伤害。
- 桥接：通用 trait 进战斗为 `IBattleRuntimeCharacterGateway.BuildEffectiveTraitProjectionForEquipmentView(...)` → `BattleUnitFactory` → `BattleUnitEffectiveTraitState`（以 battle-local `EquipmentState` 重算，normal 写只接收 instances 并原子派生 ids；战斗规则不反查 trait/item catalog 或角色装备源），再由 `BattleTraitPassiveProjectionService` 将 trait typed passive 投影到 `BattleUnitSaveModifierState`、`BattleUnitDamageResistanceState` 与 `BattleStatusEffectCollection`，其中 trait 被动状态使用 `trait_passive_status` source layer 以便刷新装备投影时清理重建。套装阈值 trait 走同一 bridge，但保留 `gear_set_threshold` source、threshold-scoped effective key 和真实 usage-anchor 装备实例；换装刷新会从 battle-local equipment view 同步重算套装阈值、属性和能力来源。伤害抗性由 `BattleUnitState` typed gateway 访问；race/subrace 的后写覆盖、trait 的 stronger-only 覆盖与 strict codec 校验仍由各自调用边界持有，伤害规则以单 tag 查询读取 owner。装备能力进战斗为 `GameContentCatalog.GetEquipmentAbilityBindingDefinitionsTyped/GetTraitDefsTyped` → `BattleRuntimeModule` typed 索引 → `BattleEquipmentAbilityProjectionService` 纯结果 → `BattleUnitEquipmentAbilityProjectionState`；projection 会先以本次换装后完整有效 trait 集合复核 binding 的 `required_effective_trait_ids`，缺任一前置时不生成该 source 或 modifier，满足时仍保留原 trait/装备来源作为 usage owner。共同 owner 原子持有 sources、temporal modifiers 与 cognition ceiling modifiers，向 equipment runtime/技能入口提供不可变来源视图，并缓存 action/cast 各自按 `ModifierId` ordinal 最小、同 ID 首项优先的 temporal scalar 视图供 timeline/casting 零扫描读取，实际掷骰与属性读取仍留在 `BattleTemporalStatusService`。canonical/strict/detached 包含持久的 `cognition_kind` 与既有 `equipment_ability_sources` 字段，strict load 必须收到已知认知值且把 runtime-only temporal/cognition modifier 组件置空；不提供缺字段、未知字符串或旧 payload fallback。因此正式 encounter roster 启动直接消费 `EncounterRosterBuilder` 返回的 typed unit 列表，不以 canonical payload 作为 world→battle 内部传递通道。AI exact 用三个 stable key 分别保留三个装备投影组件的 raw 语义，并用 `cognition_kind` 覆盖基础认知。角色装备武器的 `range_type` 通过 `WeaponProjection` 进入 `BattleUnitWeaponProjectionState`，由不可变 read view 供装备能力 fact 读取；敌人经 `EncounterRosterBuilder` 投 battle-only source；战斗规则只从 `BattleUnitState` typed gateway 读 effective trait、伤害抗性、装备能力源、时间进度 modifier、有效认知、武器 range type 与 `creature_type_tags`。装备能力召唤的战斗内单位由 `BattleEquipmentSummonResolver`（`BattleEquipmentAbilityRuntimeService` 持有的 summon 职责拆分类）创建为 battle-only `BattleUnitState`，从 `SummonUnitsActionPayloadDefinition` 投影基础认知、基础技能与天生武器，占用 `BattleState`/grid 并通过 `BattleAiBlackboard` 记录来源单位、装备实例、binding、state key 与过期 TU。
- 装备能力运行时动作边界：`BattleEquipmentAbilityRuntimeService` 解析 before-hit / after-hit / after-skill / after-kill / after-damage / after-attack-check / after-status-expired 的 typed action payload 并写入 `BattleEventBatch` / `BattleState`，包括强制暴击来源、内部 `SkillDefinition` 结算、直接伤害、治疗、按 fact 治疗、清状态/target mark、状态栈消费、授予技能、召唤单位、召唤物消费、临时边特征、持久装备 counter 修改、持久状态同步与立即武器追击；其中召唤/召唤物消费职责拆分为 `BattleEquipmentSummonResolver`、target mark 生命周期职责拆分为 `BattleEquipmentTargetMarkResolver`、reaction 域的条件叶子与 fact 读取（compare_fact、has_status、nearby 计数、typed fact 读取）拆分为 `BattleEquipmentAbilityConditionEvaluator`（三态 Pass/Fail/Unavailable 条件树遍历及比较/算术由 `battle/rules` 的 `EquipmentAbilityConditionRules` 统一拥有，七项共享 fact 与 has_equipment_tag 的计算归 `EquipmentAbilitySharedFacts`、能力状态存储与读值归 `EquipmentAbilityStateRules`，事件捕获值在 `battle/core` 的 `EquipmentAbilityEventFacts`；granted availability 与武器 overlay 也经它们求值，各域只提供叶子 adapter 与显式注入的战场）、反应动作执行拆分为 `BattleEquipmentStatusActionResolver`（apply/clear status、状态栈消费）、`BattleEquipmentSkillTriggerActionResolver`（trigger_skill 内部技能）、`BattleEquipmentAreaActionResolver`（schedule area/terrain/edge feature）与 `BattleEquipmentDirectEffectActionResolver`（伤害/治疗/AP/耐久/add_damage_dice）、能力状态机拆分为 `BattleEquipmentAbilityStateResolver`（modify_ability_state、derived state 同步、once-scope/per-battle charge、persistent counter、state schema 查询）、攻击修正收集拆分为 `BattleEquipmentAttackModifierResolver`（attack roll/defense 修正、强制暴击、投射类别、bonus damage dice 收集、damage roll mode、固定减伤、loot 倍率），全部由主服务持有并在 `Setup` 接线。内部技能与区域动作解析器使用调用方传入的战场和所需规则服务；目标标记与状态动作解析器同样不持有 runtime/主服务实例，显式接收战场、豁免及日志批次，通过窄委托查询来源、执行门禁与提交计时/冷却；清状态关联的标记移除和镜像重建统一由目标标记解析器处理，耐久摧毁后的工厂刷新由主服务协调。召唤和直接效果解析器也只借用具体规则服务及窄查询/提交委托；召唤的容量、生成和来源/到期清理在同一机制内，正式移除与仪式提交由主服务桥接，副本保留本地移除路径；直接效果显式接收目标查询状态和原始结算状态。攻击修正与条件求值模块也不持有主服务/runtime 实例；组合根查询端口保留原有各机制接口能力，并单独传入目标标记/nearby 所需 fallback，不覆盖其它事实的显式战场。条件模块仅借用动态目录、状态与标记解析器。能力状态解析器只查询当前 binding 索引，主服务保留事件入口、roll gate 与对外 internal 委托入口，各 reaction 链（命中/进入半径、AttackCheck/TurnEnd/击杀、伤害完成、授予技能）经同一 partial 的共享 runner（`…ReactionRunner.cs`：binding/reaction 遍历、按链的封闭门禁策略、outcome 抽取）调用 `…ReactionPhases.cs` 的分链动作分派，fatal success 与 mark 到期保留专用 adapter；有时限 target mark 的剩余 TU 存在 `BattleEquipmentTargetMarkState`，由 `BattleRuntimeSkillTurnResolver` 与目标状态时钟同步推进。`BattleAttackCheckPolicyService` 把强制暴击及来源装备实例/binding/action 写入本次 `AttackCheckInput`，未命中不升级；预览只有在 `CritLocked`/force-hit-no-crit 均未生效时才公开“命中后必定暴击”，命中后的击杀归因沿该来源进入 on-kill；`BattleDamageResolver` 在真实武器攻击检定提交后分发 after-attack-check，并把声明合并的内部技能结果并回父攻击；`BattleSkillExecutionOrchestrator` 负责装备技能 entry revalidation、usage commit，并向装备能力 runtime 提交通用目标结果摘要和 `BattleKillProvenance`；`BattleCommandPreviewService` 只做只读 preview/entry 校验。装备授予技能入口取 binding 固定 `skill_level` 与角色已学同名技能等级的较高值；来源绑定武器追加伤害通过伤害事件携带来源技能 id，只有角色已学该技能时才向该技能熟练度写入，不按具体武器分支。
- 状态激活与 fatal-success 运行时边界：`BattleEquipmentAbilityRuntimeService.CollectActiveBindings(...)` 把单位当前 `activation_status_id` 状态投影为 `battle_status:<unit_id>:<binding_id>` 来源，不依赖最初施加状态的装备仍然存在；状态到期/移除后来源自然消失。fatal 候选恢复成功后，主 service 才按声明顺序委托 `BattleEquipmentStatusActionResolver` / `BattleEquipmentSkillTriggerActionResolver` 执行 `success_actions`，并沿同一 `BattleState`、save context 与 `BattleEventBatch` 结算；preview 不执行这些动作。persistent fatal usage 由 `EquipmentAbilityUsageRuntime` 写回来源装备实例，`per_world_month` 的 period index 直接消费 `WorldTimeSystem.StepToMonth(world_step)`。
- 武器面板 overlay 边界：binding 级 `weapon_profile_overlays` 是 projection-only 改写，不作为 dispatcher action；`EquipmentWeaponProfileOverlayService` 是唯一合成点，玩家侧由 `BattleUnitFactory._apply_member_weapon_projection(...)`、敌方侧由 `EncounterRosterBuilder.ApplyEnemyWeaponProjection(...)` 在取得 base `WeaponProjection` 后调用，按 priority → 装备槽位顺序 → binding id → overlay id 稳定排序在 fresh base 副本上合成 range/dice/damage tag/grip 改写，再由 owner 单次 `ApplyWeaponProjectionTyped(...)` normalize 写回，换装/来源失效/重复刷新均从 base 重算，不叠加。overlay 的 `condition_group` 只支持 source 侧 `has_equipment_tag`：发布期由 `EquipmentAbilityPureContractValidator` 以 `contract.overlay.condition_leaf_unsupported` 拒绝其他叶子，绕过发布的程序化叶子在 overlay adapter 中为 Unavailable；非法 mode/grip/tag/clamp/dice 组合分别由 `EQA_OVERLAY_*` 诊断码拒绝。preview、range、AI threat range 只读合成后的 `BattleUnitState.weapon_*`，不各自重算 overlay。
- Reaction budget 边界：`BattleUnitReactionState` 唯一拥有 capacity、remaining charge、recharge interval 与未来 `NextRechargeAtTu`；`BattleUnitCounterattackCapabilityState` 唯一拥有 battle-local capability instances。`BattleReactionBudgetRules.InitializeUnitForAdmission` 在单位写入 `BattleState` 前初始化两个 owner；召唤 preview 在其克隆 state 上调用同一规则；clone、strict codec、canonical/detached 与 AI mutation-exact 保留 presence/raw 语义，但两者不进入持久存档。恢复粒度只消费 `BattleTimeRules.TuGranularity`（运行时与离线 JSON 校验共享的纯规则）；`time_stasis` 整步平移未来 recharge anchor，不追赶补 charge。
- 强制暴击击杀归因边界：`BattleKillProvenance` 只在最终 `AttackEffectResolutionResult.CriticalHit` 为真时保留 forced-critical 的装备实例/binding/action；禁暴击或其他后续规则把结果降为普通命中时，击杀按实际主手攻击归因，不得误触发依赖 forced-critical binding 的 on-kill 反应。装备能力发起的立即武器攻击可以提供外层 provenance 作为 fallback：最终强制暴击来源优先覆盖它，未形成强制暴击时仍保留外层 binding/action 的 on-kill 语义。
- 装备能力 AP 恢复边界：`ModifyActionPointsActionPayloadDefinition.Mode = restore_current_action_points_capped` 可在 after-kill 等通用 action 阶段恢复指定单位的当前 AP，并以该单位 `attribute_snapshot[action_points]` 为正常上限；已达到或超过上限时不增加也不反向降低。触发次数限制若需要必须由内容显式声明，运行时不默认附加 once-per-turn。
- 边界：`BattleEventBatch` / `BattlePreview` 的 canonical state 与 report facts 保持 plain C# 只读视图；只有同步 Godot 消费边界通过 Request-domain `BattleEventBatchProjection` / `BattlePreviewProjection` 构建短期 root lease，damage/range/save-branch 等 nested collection 由同一 lease 在创建时显式拥有。objective mutation 以完整 command、timeline step、start-confirm reaction 或 promotion choice 为根，嵌套同步反应只标 dirty；最外层成功结束后统一 flush，并最多锁存一个含 objective mode/outcome/end reason/decision TU 的 `BattleFinalDecision`。`winner_faction_id` 与 `encounter_resolution` 仅是只读投影。battle lifetime 内创建的 pathless native wrapper 由 Battle-domain `NativeLeaseScope` / projection lease 显式拥有，不能逃逸到 session 或下一场战斗。headless 等 caller 已持有 context projection lease 时，`BattleRuntimeModule.StartBattleBorrowingContext(...)` 只在同步 start 调用期间 borrow，不重复 claim 或保存 raw context，并必须显式传入从正式 encounter 解析的 objective；原有 `StartBattle(...)` 仍接管 unowned raw context，并由 start scope 关闭。`BattleRuntimeModule.Dispose()` 按 decision/context → action plan → AI/service sidecar → content borrower/index → state/topology → owned terrain 的顺序 best-effort 关闭，先断开 borrower 再释放 owner，首个异常保留堆栈重抛且重复关闭幂等；content rebind 也先清旧 borrower/action plan，失败时不保留半绑定状态。读条 / pending cast 是 runtime-only battle state（不进 save），由 `BattleCastingTimeService` / `BattleTimelineDriver` / `BattleRuntimeSkillTurnResolver` / `BattleSkillExecutionOrchestrator` 协作，manual cancel 走 typed command path。标准地面 AoE 的预览、手动施法、`AutoCastRequest` 与 pending cast 在 unit/terrain effect 消费前共用同一个屏障地格裁剪上下文；单位命中按裁剪后占用格相交，地形效果消费独立的裁剪结果，Contingency 只接收裁剪后可见地格与实际单位。冲锋自身和被推单位在每步位移前复用单位边界穿越结算，路径步 AoE 以当前路径锚点逐格裁剪且预览只读；重复攻击在共享 resolver 内统一检查，连锁伤害保留实际跳跃起点；`meteor_swarm` 作为垂直坠落灾害显式豁免水平投射屏障。contingency 战斗侧由 `BattleContingencySystem` 从 persistent setup 初始化、经 `ContingencyTargetResolverService` 解析目标、排队执行 `AutoCastRequest`；consumed 单一真相是 `BattleUnitState.MarkContingencySetupConsumed`，写回契约是 `IBattleRuntimeCharacterGateway.Validate/CommitContingencyConsumedSetups`，失败随 finalization rollback。temporal 状态族（`time_stasis` / `time_slow` / `time_reverberation`）与装备投影出的时间进度倍率规则归属 `BattleTemporalStatusService`，由 timeline / casting / turn-resolver / grid 协作执行；下一回合 AP 清零这类 turn-start AP 规则归属 `BattleStatusSemanticTable` + `BattleRuntimeSkillTurnResolver`，不在具体武器技能里硬编码。
- 事件增量边界：batch 在写入 changed units/coords/log/report、timeline、phase、modal 等事实时同步维护 typed `BattleChangeFlags`；多段命令通过 `MergeFrom(...)` 聚合后再生成一次 presentation delta，不能只靠集合是否为空判断是否有更新。
- 有序单位目标槽位边界：`CombatSkillDef.unit_target_resolution_mode = ordered_slots` 经 `CombatUnitTargetResolutionContentRules` 与 immutable `CombatSkillDefinition` 投影后，由 `BattleSkillTargetValidationService`、`BattleSkillPreviewService`、`BattleSkillExecutionOrchestrator.OrderedUnitSlots`、`BattleRuntimeSkillTurnResolver`、`GameRuntimeBattleSelection` 和 `BattleAiMultiUnitSkillEvaluator` 共同消费。重复单位 id 与手动顺序不得聚合；每槽独立走屏障/效果链，死亡后的既定槽位消散且不重选；法力和体力按实际槽位数线性定价，preview/commit/HUD/AI 共享 `BattleTargetSlotCostRules`。`BattleAiScoreService` 对该模式保留重复目标并逐槽累计收益，不能在 effect plan 后按单位 id 去重。`ProgressionService`、`RandomStartingSkillResourceSupportService`、`EncounterRosterBuilder` 与 `GameSession.CharacterCreation` 也必须通过同一规则读取最低一槽费用，不能把基础费用为零误判为不消耗资源。涉及该模式时，推荐同时读取 `CombatUnitTargetSlotRules.cs`、上述 runtime/AI/UI/progression owners、`tests/battle_runtime/skills/run_mage_arcane_missile_regression.cs` 与 `tests/battle_runtime/ai/run_enemy_multi_unit_skill_command_regression.cs`。
- 屏障与装备桥接边界：`BattleEquipmentAbilityRuntimeService` 只有在本次 effect 含武器伤害、能力来源匹配当前主手、weapon projection read view 的 range type 与正式 `ItemDefinition` 都确认为 `ranged` 时，才把 `current_weapon` 的 `projectile/nonmagical_projectile` 与 `on_hit/after_hit` 的 `projected_effect_categories` 合入 `BattleBarrierService` 的 unit effect 分类；显式 `none/nonmagical/magical` 由 `BattleEffectCategoryResolver` 直接解释，不接受手写派生类别。近战武器在读取任何装备附加投射类别之前即被硬排除，非当前主手、非武器伤害与 terrain effect 也一律不继承；选中 cast variant 沿 preview、commit、ground clip、repeat attack 与 chain damage 传入同一分类链。单位技能预览对手动排序/重复目标在一次 command 内共享 detached barrier preview session，以本地破层模拟保持逐槽顺序且不写真实 store；随机链继续保留真实抽样候选池，并单独记录经屏障过滤的 impact candidates，breaker 首击被挡后的候选只有在同一随机链仍存在可达后续命中时才进入 impact 集合。AI 的 unit/multi/random-chain fast preview 只在场上存在 layered barrier 时委托 canonical `PreviewCommand`，不得在 evaluator 内复制色层或装备类别规则；候选池与候选组上限只统计 canonical preview 后仍可影响目标的候选，不能让被屏障完全阻挡的前排目标耗尽上限。
- 适合：战斗流程、战斗结算、特殊技能流程、战斗内事务。
- 邻接单元：CU-02、CU-10、CU-11、CU-12、CU-13、CU-14、CU-16、CU-17、CU-18、CU-20、CU-21。

- 装备激活与光环协调读集：`BattleEquipmentTemporalRuntimeService` / `BattleRuntimeModule.EquipmentTemporal` 从 CU-16 的 typed 电荷/时间状态消费定义；经 timeline bridge、格位提交、装备重投影触发生命周期。领域命令规则和伤害顺序由 `BattleEquipmentMeleeCommandRules` / `BattleDamageResolver` 拥有，规格与验收见 `docs/design/progression/storm_walker_set.md`。
- 装备防守读集：`EquipmentDefenseProfileDefinitions` 从严格内容投影进入 `BattleEquipmentDefenseState`；`BattleEquipmentDefenseRuntime` 协调来源、授予技能与时限，`BattleEquipmentDefenseRules` / `BattleEquipmentDefenseEventRules` 拥有相邻、防位移、驻足和同次攻击减伤规则。`DefenseEventId` 属于 logical attack 内的独立命中/波次，不进入单位存档；父伤害包与代伤由 `BattleDamageResolver.DefensePacket` 统一提交。`BattleEquipmentDefenseCommandPreviewRules` 为命令预览和 AI 共用 detached 状态与防守事件，豁免分支的概率来自 `BattleSaveResolver`；特殊技能的目标顺序与逐击倍率仍归各自技能规则。装备防守主动的 AI 候选从实际来源的 typed profile 经 `BattleAiSkillAffordanceClassifier` / `BattleAiActionAssembler` 生成，激活收益由 `BattleAiScoreService.EquipmentDefense` 消费；展示读取 `BattleEquipmentDefensePresentation`。具体合同见 [装备能力运行时](battle/equipment_ability_runtime.md) 与 [铁壁要塞](progression/iron_bulwark_set.md)。

### CU-16 战斗状态模型、边规则、伤害、AI 规则层

- 移动后奖励决策：`BattleAiMovementFollowupPolicy` 只为有效侧步机会枚举候选，通过 canonical preview 和既有移动/威胁评分与普通动作竞争；追击仍走标准装备技能 action plan。来源赢家与 granted entry 可属于不同 binding，二者由 `BattleEquipmentMovementFollowupRules` 的只读机会查询统一衔接。

- 移动蓄势与奖励动作读集：`BattleEquipmentTemporalState.MovementAttack/MovementFollowup` 拥有正常行动准备、成功额度与有限追击记忆，`BattleMovementAttackCommandPlan` 冻结命令伤害包；`BattleEquipmentMovementAttackRules` 和 `BattleEquipmentMovementFollowupRules` 共享来源、命中、路径及机会规则。CU-15 的技能费用、根完成、pending cast 与正常行动接入这些 owner；授予技能可用性、canonical preview、HUD 与 AI 共用入口和动态机会版本。字段、生命周期和实现范围见[丛林猎豹战斗核心](progression/jungle_panther_set.md)。

- 战斗瞬态账本：`BattleUnitState` 独立拥有 `BattleRelicUsageState` 与 `BattleSummonState`；遗物次数、召唤身份和寿命不归 AI 黑板。单位复制与 mutation diagnostics 保留这些账本，canonical unit seed 继续省略战斗瞬态。

- 伏击完成与精确净化：`BattleAmbushCommandPlan` 冻结整包/等级/DC并区分普通命中与赢家类型HP事实；完成状态的expected分支、HUD与AI共用`BattleAmbushStatusPreview`。`poisoned` 的独立来源/期限与逐贡献驱散权限由`CombatStatusSourceContentRules`、`BattleStatusSemanticTable`、`BattleStatusSourceContributionState`拥有；字段与回归见[沙漠蝎刺](progression/desert_scorpion_set.md)，不在此索引复制清单。

- 猎物与周期恢复：`BattleEquipmentHuntRules` 扩展现有 target mark 的逻辑来源与绝对期限；`BattleEquipmentTemporalState.Hunt` 保存正常行动序号和转标凭证，`BattleRuntimeModule.Hunt` 在死亡清理前捕获观察资格并于根结算后发布。`BattlePeriodicHealingRules` / `BattlePeriodicHealingSuppressionRules` 处理恢复来源、周期生产与独立伤口；`BattleWeaponMaterialRules` 消费武器材质与显式条件抗性。命令费用、detached preview、AI 与 HUD 共用这些事实。具体合同见[血月猎人](progression/blood_moon_hunter_set.md)。
- 个人缉捕读集：`BattleHuntProgressState` 持有目标进度/连续性与战斗记忆，`BattleHuntRootPlan` 冻结报价和原生伤害/本人控制事实；`BattleSkillExecutionOrchestrator.Hunt` 接入费用和延迟根，`BattleEquipmentHuntRules` 根后提交收入，CU-18 的 `GameRuntimeBattleSelection.HuntCapture` / `BattleMapPanel.HuntCapture` 与 AI 共用正式选项和预览。字段与验收见[赏金猎人 v3](progression/bounty_hunter_set.md)。

- 固定自然骰：`BattleState.PredeterminedRolls` 拥有开战池、正常行动额度与兑现账本，目标单位持有待用标记；`BattlePredeterminedRollRules` 在正式攻击／豁免检定提交消费和恢复。CU-15 的 `BattleRuntimeModule.PredeterminedRolls` 通过独立 `PrepareRoll` 命令校验并分配，CU-18 的 HUD／`BattleMapPanel.PredeterminedRolls` 与 AI 共用 typed 选项和 canonical preview。detached state 包括第三方分配者，详情见 [命运之织](progression/star_weaver_11_set.md)。
- 装备每战限次：`BattleState.EquipmentUsage` 通过 typed owner 区分默认装备实例账本与显式启用的佩戴者／套装账本，授予技能与致死拦截经 `EquipmentAbilityUsageRuntime` 读写；后者同时持有套装动作冷却，换锚不刷新。分离预览复制，战斗 HUD/角色摘要只读同一账本；日/月限次仍由装备实例持久化。详细合同见 [套装系统](progression/equipment_sets.md)。
- 装备战斗资源：`EquipmentBattleResourceProfileDefinition` 经严格发布校验进入 `BattleState.EquipmentResources` 的佩戴者／套装／池账本；`BattleEquipmentResourceRules` 统一档位、费用、目标与绝对时钟查询，正式成本提交和最终原生伤害事实分别负责支出与收入。`BattleState.NormalWeaponHitBonuses` 保存正常行动武器附伤额度；detached 复制、伤害分支签名和 AI mutation guard 包含两类账本。`GameRuntimeBattleSelection` 保留玩家实际看到的资源报价并在提交重验。具体读集与生命周期见 [锈蚀齿轮](progression/rusted_gear_set.md)。
- 装备协同与命令准备：授予技能后置的协同动作由 `BattleEquipmentAbilityRuntimeService.CoordinatedAttacks` 冻结候选并借用 `BattleImmediateWeaponAttackService`，preview/AI 消费逐行动者正式命中与伤害摘要。`BattleEquipmentTemporalState` 持有保护／追击准备，`BattleEquipmentCommandSupportRuntime` 在伤害包提交或普通主动武器根命令完成时消费；来源失效和战斗结束清理。具体合同见 [装备能力运行时](battle/equipment_ability_runtime.md)。

- 隐匿与观察边界：`BattleConcealmentService` 维护战斗内隐匿、魔法隐形、阵营观察、声音线索、搜索与浓烟；`BattleObservationRules` 向目标合法性、路径预览、AI 和 HUD 提供观察投影，真实移动仍使用完整占用并在碰撞时揭示。观察预览在裁剪名册前冻结阵营观察结果，借用单位的冻结结果由 `BattleState` 的预览 backing 持有，分支共用不可变数据，单位物化时继承对应结果。`BattleObservedLogProjection` 隔离玩家日志中的未知身份，原始日志仍留作诊断。装备操作由 `EquipmentStealthProfileDefinition` 声明，CU-15 的 `BattleRuntimeModule.Stealth` 负责提交、来源清理与生命周期衔接。
- 装备照明边界：`EquipmentIlluminationAuraDefinition` 经 CU-13 内容链进入 immutable binding，`BattleUnitFactory` 与 CU-15 初始化／召唤入口安装候选投影。`BattleEquipmentIlluminationRules` 从实时来源、状态及绝对期限查询亮光与局部压暗，`BattleObservationRules.GetIllumination` 仲裁魔法黑暗、普通光和月光；detached 只保留隐藏源的匿名覆盖。CU-18 的 `BattleBoardRenderSnapshot`、units-only 光照更新与 HUD 共用查询，具体合同见 `docs/design/progression/lightbringer_set.md`。
- 背刺与移动反应边界：`BattleAmbushCommandPlan` 在提交时冻结资格和伤害档位，`BattleEquipmentAmbushRules` 消费正常行动额度；根命令排空后的隐形由 `BattleAttackActionCoordinator` 完成回调提交。蓄力计划随 `SkillCostTransaction` 保留；借机攻击由 `BattleMovementService.Opportunity` 执行，穿单位中转占用由 `BattleGridService.UnitTransit` 管理。具体内容和入口读集见[暗影刺客套装](progression/shadow_assassin_set.md)。

- 单位字段 codec：`BattleUnitState.Codec.cs` / `.Codec.Values.cs` 的嵌套私有 `UnitCodec` 统一拥有根字段声明、canonical/detached 编码与 strict 单字段读取；主类和 `BattleUnitStatePlainSnapshot` 保留委托/lease 入口。typed owner 与 AI mutation-exact 继续独立，原有 raw load 和规范化边界不变。字段合同及回归读集见 [`battle/unit_state_codec.md`](battle/unit_state_codec.md)。

- 推拉抵抗：`BattleTraitPassiveProjectionService` 将有效 trait 的最高减距投影到既有派生状态层，`BattleForcedMoveResistanceRules` 统一查询；`BattleSpecialSkillResolver`、`BattleWindPushRules`、`BattleAirbornePullRules`、技能预览与 AI 共用请求距离裁剪，避免正式执行和落点枚举分叉。读取这条链时补 `CharacterTraitService` 与 `docs/design/progression/dwarf_initial_identity.md`；不由种族 ID 或动画反算距离。

- 锁向状态：`BattleStatusApplicationRules` 统一无豁免免疫、存活与重复提交门禁；`BattleFacingRules` 统一防御朝向许可，AI 的 `BattleAiScoreService.FacingLock` 经 runtime 投影目标校验估算侧背机会，不计硬控分。内容、生命周期、预览与表现读集见 [`battle/facing_lock.md`](battle/facing_lock.md)。

- 背面切入 AI：`BattleAiTypedActionHelper` 强制 canonical preview，`BattleAiScoreService.Effects` 从预览落点副本估算；对应 `run_shadow_strike_facing_regression.cs` 验证候选合法性、只读性与命中一致性。

- 面向规则：`BattleFacingRules` 以双方占地中心划分前/侧/后，`BattleHitResolver` 为本次 AC 检定施加侧面 −1 / 背面 −2；真实 Facing 进入 clone、codec、AI snapshot / mutation guard。详见 `docs/design/battle/facing.md`。

- 来源状态提前结算：`BattleStatusTickAdvanceRules` 拥有未来 tick 计划/消费，`BattleDamageResolver.StatusTickAdvance` 复用逐跳伤害及 detached 分支预览；目标门禁和 AI 消费同一规则。完整读集及与自然时间轴的边界见[来源状态提前结算](battle/status_tick_advance.md)。

- 状态层数与易伤：`BattleDamageResolver.TargetStatusRequirementPasses`供执行、`BattleSkillPreviewService`和AI共享；`BattleStatusSemanticTable`拥有叠层与刷新。`DamageOutcome`处理免疫/抵抗及固定减伤，`SaveBranch`在豁免后应用double，`Preview`逐豁免分支复用；`BattleAiScoreService.Vulnerability`只估算有限后续攻击边际，`Scoring`保留canonical致死结果。推荐读集见[状态条件与豁免后易伤](battle/status_vulnerability.md)，专项回归为`run_post_save_vulnerability_regression.cs`和`run_mage_cold_snap_regression.cs`。

- 文件：
  - `scripts/systems/battle/core/*.cs`
  - `scripts/systems/battle/terrain/Battle*.cs`
  - `scripts/systems/battle/rules/*.cs`
  - `scripts/systems/battle/rules/DamageApplicationProjection.cs`
  - `scripts/systems/battle/rules/IBattleDamageApplicationHook.cs`
  - `scripts/systems/battle/ai/*.cs`
  - `scripts/enemies/definitions/*.cs`
  - `scripts/enemies/definitions/*ActionDefinition.cs`
  - `scripts/systems/battle/sim/BattleSimContentProvider.cs`
  - `scripts/systems/battle/sim/BattleSimFormalCombatFixture.cs`
  - `scripts/systems/battle/sim/BattleSimProfileDefinition.cs`
  - `scripts/systems/battle/sim/BattleSimOverride*.cs`
  - `scripts/player/progression/CombatEffectDef.cs`
  - `scripts/player/progression/SkillDefinition.cs`
  - `scripts/player/warehouse/Weapon*.cs`
- 细节文档：
  - `docs/design/battle/skill_runtime.md`
  - `docs/design/progression/half_orc_initial_identity.md`
  - `docs/design/battle/equipment_ability_runtime.md`
  - `docs/design/battle/weapon_dice_and_equipment.md`
  - `docs/design/battle/counterattack_system.md`
  - `docs/design/battle/ai_score_parameters.md`
  - `docs/design/progression/fate_runtime.md`
- 负责：BattleState、地形/边规则、伤害、命中、状态语义、AI definition 执行、评分与决策规则，以及 BattleSim typed override。
- 装备临时生命、光环与失败重掷：临时池由 `BattleUnitTemporaryHitPointState` 持有，`BattleTemporaryHitPointService` 处理授予、吸收与到期，CU-15 的 `BattleEquipmentTemporaryHitPointResolver` 编排救援、主动授池、致死保护预览和来源清理；检定光环经 `BattleEquipmentCheckAuraRules` 与装备 attack/save query 动态选择。实例跨持有者的每战豁免次数归 `BattleState.EquipmentUsage`，脱离正式状态的预览必须复制池与账本。详细合同与读集见 `docs/design/battle/equipment_ability_runtime.md`，具体内容见 `docs/design/progression/dawn_paladin_set.md`。
- AI definition/runtime 边界：CU-20 的 enemy brain/action 与 score profile production authoring 只来自 JSON strict import graph；进入 runtime 的正式输入是 `EnemyAiBrainDefinition`、具体 `*ActionDefinition` 与 `BattleAiScoreProfileDefinition`。`BattleAiActionAssembler` 从 definition graph 构建 managed `BattleAiRuntimeActionPlan`，各 `BattleAi*ActionEvaluator` 拥有实际决策算法；测试 fixture 只构造 strict DTO/import model 或 immutable Definition，不保留 test-only Resource authoring mirror、duplicate/instance-id 路径或第二套 projector。一次 AI 选择的 decision lifetime 以 `BattleAiDecisionResult` 为交付边界：结果只交出 deep-copied decision/command/score/trace，capture 的 `finally` 立即 clear context，之后不保留 state、plan、score profile 或 nested Godot collection alias；mutation guard 使用 typed `BattleAiMutationSnapshot` 覆盖 unit/status/cell/terrain/barrier/blackboard、target mark、temporary edge 与 allocator 等完整权威面，在决策边界比较后只报告差异并失败退出，不承担 gameplay 状态恢复。技能与 barrier profile definition index 都防御性复制并只暴露只读视图，guard 按 canonical key、成员与引用 identity 校验；`SkillDefinition` 及其 combat/variant/effect 嵌套 definition 必须防御性冻结公开构造输入，不能把调用方 mutable collection 或 modifier alias 留进 runtime graph。`BattleAiSkillAffordanceClassifier` 按每个效果经 `BattleTargetTeamRules` 解析后的正式目标阵营分别聚合 hostile/support affordance；混合技能保留 `mixed`，profile 级 `any` 或第一个效果不能遮蔽其余分支。装备授予技能经同一个 `BattleSkillAvailabilityService` 进入 action plan、查询、正式预览和评分；plan fingerprint 以 closed `EnemyAiActionKind` 的稳定 content ID 表示 action 形状，并纳入稳定装备技能入口形状，来源换装会使下次决策重建计划，HP/usage 等动态 `IsSelectable` 变化只在决策时重查。action plan generation 在 clear/rebind/dispose 时显式关闭。
- Shield runtime/preview/AI 边界：`BattleShieldPreviewRules` 唯一计算 typed 属性调整值、动态骰面、护盾区间/期望值、家族以及相对现有护盾的期望净增量；`BattleShieldService` 正式执行共享同一规则并按 definition 选择单次效果共享投骰或逐目标独立投骰，不能按技能 id 分支。canonical preview 与 HUD 投影该只读摘要；纯 shield 技能归 support，AI 把每个合法友军目标的期望净护盾写入 typed score input，复用 `heal_weight` 评分且不计泛化 control/status 收益。
- 装备耐久 preview/AI 边界：`BattleEquipmentDurabilityResolver` 从 typed effect、当前 `EquipmentState` 与 `BattleSaveResolver` 统一计算非随机候选、稀有度豁免加值、预期耐久损失和摧毁概率；canonical preview/HUD 只投影 `BattleEquipmentDurabilityPreviewData`，无匹配装备时保留合法技能并显示零收益。AI 把两项期望事实写入 `BattleAiScoreInput`、fingerprint、decision clone 与 trace，分别复用 damage/status 权重评分；不能按技能 id 或“目标有装备”增加候选过滤。
- 豁免失败随机状态 runtime/preview/AI 边界：`BattleWeightedStatusOutcomeRules` 唯一拥有正权重求和、正式 roll 选择和 basis-point 预览分配；`BattleDamageResolver` 只在真实豁免失败后消费一次 combat RNG 并把选中的 typed 子效果交给通用状态链，成功豁免不抽取。canonical damage/skill preview 与 HUD 同时展示伤害分支、各结果的条件概率及实际施加概率，不能抽样或修改目标；AI 将豁免失败概率作为期望控制 basis points 写入 score input、fingerprint、decision clone 与 trace，不把随机池计作必然控制，也不按技能 id 评分。
- 状态解除/后继 runtime 边界：`BattleStatusEffectState` 保存 typed 行动跳过、正伤害解除、解除后 successor 与正常行动消费事实；`BattleUnitState.EraseStatusEffect` 统一执行解除和 successor 合并，`ClearStatusEffects` 仅用于整体清空且不生成后继。`BattleDamageResolver` 只在实际 HP 伤害或正护盾吸收后触发解除，0 伤害不触发，并将解除 id 投影到 execution 与 canonical damage preview；`BattleRuntimeSkillTurnResolver` 跳过声明状态的 activation，`BattleTimelineDriver` 只在正常 activation 结束后消费 successor。AI 对带豁免的普通控制把边际控制乘正式失败概率，现有免疫使收益与有效目标数归零。
- 地面拦停 AI 边界：`BattleAiGroundSkillActionEvaluator` 仍枚举通用地格候选并逐个调用 canonical preview；垂直 line 方向与正式目标收集共用 `BattleTargetCollectionService.ResolveAreaDirection(...)`。`BattleAiScoreService` 从 typed terrain-contact definition 和 preview 地格计算路线威胁数、当回合可达数及有效触发数收益，飞行过滤服从接地开关；这些事实写入 `BattleAiScoreInput`、fingerprint、decision clone 与 trace，不按 `archer_tripwire_arrow` 或其他技能 id 分支。
- AI 地面转位目标边界：`UseGroundRepositionSkillAction.positioning_mode` 只接受 `escape/high_ground` 并投影进 immutable definition；默认 `escape` 保持既有安全距离与生存收益门槛，`high_ground` 不伪装成逃生动作，只枚举 `grapple_ascent` 的四个正交相邻候选、先过 typed 格子规则与 canonical preview，再按真实高差和 `high_ground_weight` 增加位置收益。候选不得按技能 id 判断登高规则。
- AI 命中评分与玩家决策边界：单体（`SingleUnit`）unit-skill 的 `damage` / `repeat_attack_until_fail` / `fixed_repeat_attack` 通过 `BattleAiTypedActionHelper` 取得 canonical `hit_preview`，不能因快速预览缺命中字段而按 100% 评分。AI 评分和收益门槛只影响 AI 选择，不向 HUD 新增内部评分事实，也不改变玩家合法目标；临时墙完整进入 detached 位移推演，强风零推动收益仍允许施放并正常付费。推荐读取 `run_battle_ai_unit_attack_preview_regression.cs` 与 `run_mage_gust_of_wind_regression.cs`。
- AI mutation guard 失败边界：`FullSnapshotDiagnostic` 是显式测试/诊断断言，不是事务；一次 AI 决策无论正常返回还是 evaluator 异常退出，都在 context 清理前比较完整权威 stable projection。正常返回后发现非豁免差异时立即记录并抛出 `BattleAiMutationViolationException`；异常退出且存在差异时同样抛出 guard exception，并把 evaluator 原异常保存在 `InnerException`，没有差异则原样重抛 evaluator 异常。失败 battle fixture 直接废弃，所有路径都不执行状态回滚。report 与 promotion queue 的所有键、嵌套值和类型身份都进入比较；可读 diff 的数量上限不能反向限制检测面。snapshot 层只保存 stable baseline，不保存整图恢复副本；owner-local mutation-exact capture seam 仅用于保留 canonical key、顺序、重复项、非法哨兵、null 与类型身份的检测精度。
- AI 挑衅评分边界：`BattleAiScoreService.Taunt` 只对挑衅到期前会行动、且届时真能施放的 attack-check 候选估算 `on_hit_damage * (p - p²)`。只读 projection 在 detached clone 上推进冷却、下一回合 AP、共享 stamina recovery 与状态 duration，再通过 `IBattleAiScoreContext.skill_cast_block_reason_callback` 复用 runtime canonical 门禁；`BattleAiScoreContextAdapter` 与正式 decision context 都必须绑定同一 callback。`direct_effect` 与所有 `BattleSkillResolutionRules.IsForceHitNoCritSkill(...)` 认定的攻击不受劣势影响，不能领取挑衅保护分。
- AI 性能与生命周期边界：production `BattleAiService` 默认关闭全状态 mutation snapshot；`FullSnapshotDiagnostic` 只作为显式正确性诊断 lane，并由真实 scorer/action 回归覆盖。`BattleMovementQueryService` 的 pure topology/path cache 可在同一 battle epoch 和 state/grid/delegate owner 身份不变时跨 decision 复用；epoch 或 owner 变化立即丢弃，`DisposeRuntime()` 只结束当前 battle cache，`Dispose()` 是不可逆的终止边界。AI 的 layered-barrier 评分从 decision context 借用 immutable `BarrierProfileDefinition` 索引，并结合 `BattleBarrierStore`、单位位置、现存层数与剩余 TU 生成 detached tactical projection；评分不按具体技能 id 分支，decision clear 后不保留 profile/state 引用。单位 `coord/body_size/body_size_category/footprint_size/occupied_coords` 的唯一存储归 plain C# `BattleUnitGeometryState`，anchor + body → footprint → occupied 的局部不变量由 owner 原子维护；cell occupant 拓扑、落点事务与 movement geometry revision 仍归 `BattleGridService` / `BattleState`。`BattleUnitState` setter 与 admission 是正式写入口；攻击、邻接、AI、grid、UI 等读路径只消费不可变 geometry read view，不执行 refresh/修复。clone、canonical 与 load 对 owner 缺失或不一致投影 fail-fast，mutation exact 单独保留 raw 诊断状态。
- BattleUnitState activation/action-clock/rest 边界：单次 activation 的行动、移动、锁定移动点授权与施法耗尽归 `BattleUnitTurnState`，timeline 只编排 activation 开始的整体 reset 与结束时的 casting clear；movement、metrics、special-skill 与 casting runtime 在各自提交点写入 turn owner。实际行动通过 `BattleUnitState.CommitActionTakenThisTurnTyped()` 跨 turn/rest owner 原子记录已行动并清除 resting；metrics 的非 wait、正 AP 行动与成功建立 pending cast 的 casting 提交点复用该网关，后者仍以真实 `apCost = 0` 记录 metrics。action progress、threshold 与 action-rate remainder 归 `BattleUnitActionClockState`，canonical/detached 继续投影原 progress/threshold flat key，runtime remainder 只进入 clone 与 AI exact。跨 activation 保留的 resting fact 独立归 `BattleUnitRestState`：timeline 在未行动回合结束时标记，stamina recovery 只读取该事实；原 `is_resting` codec/stable key 不变。casting remainder 仍是独立生命周期。
- BattleUnitState movement-tag 边界：地形移动能力的有序标签归 plain C# `BattleUnitMovementTagState`，不与 geometry、vision/proficiency/save tags 或 movement-query cache 合并；factory、summon 与 simulation 通过 typed gateway 写入，grid、charge、movement query 与 `BattleTerrainRules` 通过专用只读 view 消费。normal 写保持空值过滤、首次去重与顺序，strict codec、clone、canonical/detached 和 mutation exact 保留各自旧语义，原 `movement_tags` flat/stable key、位置与数组类型不变。当前生产写都发生在 `BattleState.SetUnit(...)` 前；未来若允许入场后动态修改，必须由 state-level gateway 同步推进 movement geometry revision。
- BattleUnitState vision/proficiency 边界：race/subrace 投影的两组有序标签归 plain C# `BattleUnitVisionProficiencyState`，共享刷新 owner 但保持独立组件；`RaceTraitResolver` 按 race → subrace 在临时集合归一化后原子替换，升格抑制路径同时清空。save tags、抗性、save bonus 与 effective trait 不属于该 owner。生产调用只走 typed gateway；strict codec、clone、canonical/detached 和 mutation exact 继续保留原两个 flat/stable key、逐组件 null/raw 语义、顺序与数组类型。
- BattleUnitState save-modifier 边界：单位静态的三组 save tag、ability bonus map 与 save-tag bonus map（`BonusByTag`）归 plain C# `BattleUnitSaveModifierState`；passive refresh 原子清空五组件，race/subrace 与 effective trait 继续按原先顺序追加，敌人模板只初始化 tag。trait 的 `save_tag_bonus_entries` 由 `BattleTraitPassiveProjectionService` 在 effective traits 刷新时跨 trait 聚合（同 tag 的 `add` 贡献 checked 求和、`highest` 贡献取最高正值、两类并存时相加），以原子 replace 写入 `BonusByTag`。`BattleSaveResolver` 总加值为 ability bonus +  unit `BonusByTag` + transient status bonus（status 仍按既有 Math.Max 语义），execute/preview/AI 共用同一 read view。`BattleSaveContentRules` 是 save tag 唯一 closed-domain owner，canonical `dragon_frightful_presence` 归为 control tag。AI effect signature 继续只覆盖原有三组 tag。damage resistance、effective trait 源事实以及 `BattleStatusEffectState` 上的动态 save tag/bonus 均不属于该 owner。strict codec、clone、canonical/detached 和 mutation exact 保留原五个 flat/stable key、相对顺序、逐组件 null/raw 及 malformed bonus map 回落为空的既有语义。
- BattleUnitState damage-resistance 边界：单位静态 damage tag → mitigation tier 映射归 plain C# `BattleUnitDamageResistanceState`，不与 save modifier、effective trait source、status effect 或 equipment projection 合并。normal owner 写只过滤空 key/value并允许后写覆盖；race/subrace 的覆盖顺序、trait 的 stronger-only 策略与 strict codec 的 tier 校验分别留在调用边界。伤害规则通过单 tag typed query 读取，不复制或遍历整表；clone、canonical/detached 与 mutation exact 继续保留原 `damage_resistances` flat/stable key及各自 null 归一/raw presence 语义，不提供旧 public map facade。
- BattleUnitState effective-trait 边界：battle-local effective instances 与其派生 trait ids 归 plain C# `BattleUnitEffectiveTraitState`，不与下游 save modifier、damage resistance、trait passive status、equipment ability source 或 charge counter 合并。normal replace 防御性深拷贝 instances、保留实例顺序与重复项，并从中生成 ordinal 排序且去重的 ids；生产消费者只读 immutable scalar view 或 `HasEffectiveTrait(...)`，不会取得 mutable entry/roll value。strict codec 继续校验 entry schema、effective key 唯一及 ids 集合等价，并 raw 安装以保留 payload ids 顺序；gameplay clone、canonical 与 detached 始终忽略 raw ids 并从 instances 重派生；mutation exact 独立保留 owner presence、instances/ids 的 null、顺序、重复、非法 nested sentinel 与 mismatch。原两个 flat/stable key、相对顺序和类型不变，不提供旧 public 字段 facade。
- BattleUnitState creature-type 边界：已 materialize 的有序生物分类归 plain C# `BattleUnitCreatureTypeState`，不与 movement/save/effective-trait 投影合并；encounter 与 summon 通过 typed gateway 写入，equipment/skill/damage rules 通过 readonly view 或 `HasCreatureTypeTag(...)` 读取，执行期不回查 enemy template、identity 或 item/trait catalog。`CombatEffectDef.required_target_creature_type_tag` 投影为 effect-local 单标签目标门禁，`BattleEffectTargetRequirementRules` 统一供地面技能 preview、正式执行与 AI 有效目标计数读取，不能只在表现层过滤。normal 写过滤空值、首次去重并保序，strict codec、gameplay clone 与 mutation exact 分别保留既有校验、null 归一和 raw 诊断语义；原 `creature_type_tags` codec/stable key、顺序与类型不变。
- BattleUnitState cognition 边界：基础认知由 `BattleUnitState` 以封闭 `BattleCognitionKind` 独立持有，顺序固定为 `mindless < instinctive < sapient`；`BattleCognitionRules` 只读基础认知、`BattleStatusSemanticTable` 提供的状态认知上限和 `BattleUnitEquipmentAbilityProjectionState` 的来源绑定认知上限并取最低值。认知不与 INT、creature tag 或 AI brain 合并，也不自行改变阵营、控制权或行动选择。`madness` 只把上限压到 `instinctive`；`taunted` 在有效认知低于 `sapient` 时保留状态和倒计时但暂停攻击劣势与 AI 强制目标，恢复后在原到期点前继续生效。`CombatEffectDef.required_target_min_cognition` 与 `BattleEffectTargetRequirementRules` 统一供 preview、execution 和 AI 消费。`cognition_kind` 是 canonical/strict/detached/clone/mutation 必填字段，strict load 对缺失或未知值 fail closed，不提供旧 payload 兼容。
- BattleUnitState known-skill 边界：有序 active ids、level map 与 lock-hit bonus map 归 `BattleUnitKnownSkillState`，三组件保持独立；active 首项仍表达 main skill，level missing 与显式 `0` 不合并。生产消费者只走 typed 单项 gateway 或零副本 struct view；canonical/detached 与 AI mutation snapshot 从借用只读组合视图直接填充最终容器，只有显式 mutation-exact seam 创建拥有型 raw 副本。旧三个 flat/stable key 与 AI unit snapshot 的 active/level 范围不变；mutation diagnostic 用内部 sentinel 区分 owner 缺失和 owner 存在但三个组件均为 null。
- BattleUnitState current-resource 边界：current hp/mp/stamina/aura/ap/move-points、hp 绑定的 alive fact 与 stamina recovery progress 归 `BattleUnitCombatResourceState` 原子持有。normal HP 写同步 alive，但默认态仍允许 `hp = 0 / alive = true`；Timeline 决定恢复规则输入，owner 原子推进 stamina/余数，resting 由独立 `BattleUnitRestState` 提供。canonical/detached、strict codec、clone 与 mutation exact 保持 raw 语义，strict 只额外拒绝负 move-points；旧八个 flat/stable key 的名称、顺序与类型不变。
- BattleUnitState combat-resource capability 边界：已解锁资源 id 的有序集合独立归 `BattleUnitCombatResourceUnlockState`，不与 current-resource owner 合并。normal 写过滤空值、未知值和重复项并在末尾补齐默认 `hp` / `stamina`；生产读取走单项 gateway 或零副本 struct view，canonical/detached、strict codec、clone 与 mutation exact 继续保留各自原有的默认同步、校验和 raw 诊断语义。旧 `unlocked_combat_resource_ids` flat/stable key 不变。
- BattleUnitState weapon-projection 边界：profile/item/type/range/family、grip/attack range、单手/双手骰、versatile/双手使用与物理伤害标签十二个既有字段，加上 battle-only 的装备实例 id 与 heavy 属性，归 `BattleUnitWeaponProjectionState` 原子持有。normal apply 复制 mutable dice 并规范化，canonical/detached/clone 继续先规范化 live unit，strict codec 安装已验证 raw values，mutation exact 保留 owner presence、nullable `StringName` 与 null/present/invalid dice 差异；生产规则只读不可变 value view。旧十二个 codec flat key不变，新增两项只进入运行时/AI stable projection，不加入存档 schema，也不提供旧字段兼容 facade。
- BattleUnitState reaction/counterattack 边界：`BattleUnitReactionState` 与 `BattleUnitCounterattackCapabilityState` 分别原子持有 TU 反应预算和 battle-local capability；两者统一使用 explicit owner presence，并进入 clone、strict codec、canonical/detached 与 AI mutation-exact，但不进入持久存档。`BattleAttackActionContext` / `BattleAttackResolutionFact` 是 core immutable 攻击契约，delivery kind 由 `BattleAttackDeliveryRules` 基于正式 effect 与冻结的 weapon projection 分类；`BattleCounterattackRules` 是 trigger、actor pair 与 readiness 的纯规则 owner。
- Objective AI 边界：AI 只读 `BattleObjectiveProgressSnapshot` 或 typed runtime facts。Boss/Intercept 模式在强制目标规则之后把正式目标 unit 排在首位但保留其他合法目标；Defense 模式同样让敌方优先选择受保护 unit，而防守目标自身固定等待；Escape 模式让自动控制的必需队员复用 `BattleMovementQueryService` 求到任一合法出口 anchor 的实际路径，允许绕障所需的等距步骤，无路时回退常规战斗 AI，完整进入后才等待其他队员；Rescue 的 battle-only 目标在 secured 前固定等待交互；Escort/Intercept 目标只执行到正式出口的寻路/等待，不借用模板 brain 转入普通攻击；NodeOperation 的初始持久队员相邻时提交 Interact，否则向任一未完成节点的合法 anchor 寻路，无路时回退常规战斗；Control 优先向敌占、中立、争夺区域移动，身处争夺区时回退常规战斗，己方占领区内可守点。mutation stable projection 必须覆盖每个已实现 objective subtype，并包含 Rescue 的 mutable secured bit、Escort/Intercept 的冻结出口事实、Defense 的 start/deadline TU、NodeOperation 的逐节点坐标/完成位与 Control 的冻结区域/双方分数。
- BattleSim override 边界：`BattleSimContentProvider` 与 `BattleSimFormalCombatFixture` 只借用 process snapshot 的 typed definitions；formal fixture 为每次 roster/runtime 复制自身需要的 skill、profession、achievement、item、trait 与 identity 索引，不重建 `ProgressionContentRegistry` / `ItemContentRegistry`。两个 formal benchmark 在 `BattleRuntimeModule.setup(...)` 同步注入 snapshot traits 与 equipment-ability bindings，runtime 自行复制 catalog 后再构建 typed hostile roster，使正式 factory 具备生成 equipment/temporal projection 的内容条件；默认 loadout 不伪造 temporal modifier。formal roster 的建卡属性、技能配置、核心技能与装备占位均由 CLR DTO/List 承载；只有同步调用遗留 `CharacterCreationService` payload API 时创建 Request-domain projection lease，并在该成员建卡返回前关闭。battle character gateway 的成就结果是 `IReadOnlyList<StringName>`，正式 `CharacterManagementModule` 仅在 Godot-facing 公共包装处投影 typed Array。`BattleSimOverrideApplier` 复制 definition 索引，并以新的 `SkillDefinition` / `EnemyAiBrainDefinition` / `EnemyAiActionDefinition` / `BattleAiScoreProfileDefinition` 值表达本次模拟 patch。override 结果只属于该次 simulation，不改写 process snapshot，也不对 authored Resource 调用 `Duplicate` / `Set`。
- 战斗规则边界：伤害上下文正式链是 `DamageResolutionContext`，写回前 hook 边界是 `DamageApplicationProjection` / `IBattleDamageApplicationHook`（hook / release suppression 由战斗 runtime 的 contingency owner 管理，不入 damage payload / AI 评分 / save schema）。`BattleUnitState` 状态效果正式源是 `BattleStatusEffectCollection`，状态上的一次性攻击优势、攻击/豁免加值与 `armor_class_bonus_per_stack` 由 `BattleStatusEffectState` typed 字段声明；真实攻击检定消耗和状态 AC 汇总归 `BattleDamageResolver` / `BattleHitResolver`，真实豁免消耗归 `BattleSaveResolver`，preview/probability 不消费。持续状态的 typed `upkeep_*` 配置和 `upkeep_elapsed_tu` 快照归 `BattleStatusEffectState`，定时扣费、硬控/断供终止、终止惩罚及终止冷却归 `BattleRuntimeSkillTurnResolver`，近战连击层的命中生成归 `BattleDamageResolver`、按层攻击检定归 `BattleHitResolver`；execute effect 的 `soul_fracture_duration_tu = 0` 明确表示不施加灵魂裂隙，正数才生成该状态；typed unit save modifier真相源是 `BattleUnitSaveModifierState`，damage mitigation 真相源是 `BattleUnitDamageResistanceState`；技能的 `requires_weapon` 效果要求 `equipped` 武器投影，或要求技能显式 `allows_natural_weapon` 且当前投影为 `natural`；若技能同时带 `melee` 标签，则 `BattleRangeService` 进一步要求武器投影的 `weapon_range_type == melee`，不再用射程阈值猜测近远程。`required_weapon_families` 用于宽泛武器家族门禁，`required_weapon_type_ids` 精确匹配战斗武器投影的 `weapon_profile_type_id`，两者均不替代近战类型判断；`vault_behind_target` 的落点与两段 edge/barrier 合法性唯一归 `BattleVaultBehindTargetRules`，`BattleSkillTargetValidationService` 在付费前校验并投影最终落点，`BattleSpecialSkillResolver` 只在命中后提交使用者移动，AI 对此效果强制走 canonical preview；layered barrier 真相源是 `BattleBarrierStore` / `BattleBarrierInstanceState`，单位边界穿越与投射逐格边界的只读判定由 `BattleBarrierBoundaryRules` 拥有，只消费调用方传入的 `BattleState` / `BattleGridService`；移动、位移、直线攻击规则与 AI 候选直接调用它，不持有屏障服务，也不经 `BattleRuntimeModule` 读取当前战场。`BattleBarrierService` 同时拥有单位边界穿越、投射效果显式起点检查、投射地面效果的逐格 allowed/blocked 裁剪、当前层破解提交、只读指定锚点预览判定与 special profile 豁免；barrier changed-coord 提交直接消费 CLR `IEnumerable<Vector2I>` typed overload，不创建临时 Godot Array，效果服务也不得按单位锚点或地形格再次复制屏障规则。临时边特征真相源是 `BattleTemporaryEdgeFeatureState`，由 `BattleEdgeService` 叠加进 runtime edge face，移动/占位/寻路仍消费统一 edge face；authored 格上边特征（墙/门/闸门）已于 2026-08-16 移除，游戏不再有任何 LOS 阻断机制。`BattleStatusSemanticTable` 拥有通用状态语义（如 `paralyzed` 的行动、移动与 pending cast 阻断），不在具体武器能力中硬编码。`BattleFateEventBus` 事件 surface 是 typed `BattleFateEventPayload`，misfortune 直接触发用 `MisfortuneTriggerRequest`。fixed schema 名称（combat resource id / damage tag / mitigation tier / target-team filter / save tag/ability / forced-move mode 等）由 enum/typed utility 解析；伤害 `bonus_condition` 闭集由 `BattleDamageBonusConditionKind` / `BattleTypedNames` 唯一投影，条件语义统一归 `BattleDamageBonusConditionRules`，正式伤害与 AI 估值共同消费该 owner，不各自维护字符串分支。
- 伤害来源上下文边界：`BattleDamageOriginKind` closed domain 归 `BattleDamageOriginContentRules`；`DamageResolutionContext` 默认携带 fail-closed 的 `Unknown` 并在不可变 clone 链中显式保留。`ResolveProducerOrigin(...)` 只把同一单位的显式 `MainDirectEffect` 规范化为 `SelfDamage`，不从 skill、item、binding id 或调用深度猜测来源。
- 蓄力规则边界：`BattleWindupRules` 唯一拥有自然挡位上限、力量 TU 阶梯、动态体力和最终 W 倍率换算；`BattleSkillPreviewService` 与正式开始共同消费同一 quote，正式完成只使用开始时冻结的 `BattleWindupSnapshot`。武器固定加值、装备附伤和反应不随 W 倍率复制；蓄力完成仍作为一次标准武器攻击经过命中、重击、护甲、格挡、装备 on-hit 与反击链。AI 为每个合法挡位建立独立 canonical-preview 候选，并显式计入动态体力与延迟代价；Contingency、装备即时攻击与 `trigger_skill` 自动路径不支持蓄力。
- 伤害应用生命周期边界：`DamageApplicationInput` / `DamageApplicationProjection` / hook context/result 与 `BattleDamagePreviewResult` 是 plain typed value，shield/hp/fatal preview、hook 和业务结果不长期保存 Godot Dictionary。仍要求 Dictionary 的同步 adapter 在入口立即归一化；caller 调用 `DamageApplicationInput.ToDictionaryLease()`，由该方法从 `BuildSnapshotPlain()` 创建 Request-domain projection lease，并在调用返回后关闭。preview/result payload 直接从 plain damage event 构造，不缓存 wrapper 到 `BattleDamageResolver`、event batch 或下一次效果结算。普通致死在 fatal trait 与 Last Stand 之后、唯一 `MarkDead` 之前调用 `IBattleFatalInterceptArbiter`；候选按显式 order 稳定排序，受 death protection priority、per-battle/per-world usage 和 roll gate 约束。preview 使用含 units/cells/temporary edges/environment/world step 的当前规则所需 `BattleDetachedPreviewState` 子集，按候选输出 reach/success/contribution 概率、期望恢复和动作摘要，不推进正式 RNG/usage；objective 与 report 等尚未进入该 detached owner；背包、屏障与目标标记由同一 detached snapshot 深拷贝，换装预览不得借用正式背包实例。saving throw 成功/失败分支分别推演后再按概率合并，不能以平均伤害抹去仅一条分支的致死候选。正式伤害与致死仲裁全部完成且目标仍存活后，defender 侧 `OnDamageTakenFinalized` reaction 才读取最终生命；typed fact 包含 raw/final damage、damage tag、伤害前 HP/百分比、equipment-generated 与 self-damage 来源标记。finalized preview 的确定动作只写 detached state，条件动作仅报告概率，无法安全投影的动作返回 typed unsupported reason。
- 多段致死预览边界：`BattleDamagePreviewWorkingSet` 保存 continuation frontier；每个分支在正式 consume-on-attempt / consume-on-success 时点只改自己的 detached usage，成功分支恢复并执行受支持 success/finalized 动作，失败或死亡分支只要未来仍可能拦截就继续进入下一段。完整 unit detached snapshot、per-battle charge 与 world step 构成当前等价签名。frontier 当前无硬上限；本地概率 finalized 状态动作只汇总 conditional action、不延续状态分裂。正式凤凰内容使用 branch-local 确定动作，已由连续致死与披风二段回归覆盖；未来扩展必须同时补 bounded/truncated 结果。
- 致死成功动作边界：equipment fatal arbiter 在候选恢复生命且确认目标存活后才执行受限的 `apply_status` / `trigger_skill` success action，然后返回首个成功候选；这些内部技能继续走 canonical effect、范围、减伤与死亡规则，但不会取得只面向攻击主直接伤害段的装备附伤。preview 只对 100% 且属于受支持安全子集的成功动作应用 detached 投影，概率动作保持 conditional，ground/mixed skill 与递归超过一层的内部技能明确 unsupported，不污染确定的 `target_preview_after`。
- 伤害段边界：`BattleDamageResolver` 负责把 `CombatEffectDefinition.ExtraDamageSegments` 结算为同一次 damage effect 下的额外 `DamageEventResult`；额外段复用该 effect 的 save result 与目标倍率规则，但不继承武器骰或装备追加骰。`CombatDamageSegmentDef.double_dice_on_critical` 默认 false；显式 true 时仅为该段自身骰池追加一组暴击骰，flat bonus 不重复。目标分类倍率只通过 `BattleUnitState.HasCreatureTypeTag(...)` 读取 `BattleUnitCreatureTypeState`，不回查敌人模板或物品/trait catalog。
- 装备伤害骰边界：装备能力 `add_damage_dice` 与状态来源绑定的武器额外骰由 `BattleDamageResolver` 统一结算；来源绑定骰只在状态 `source_unit_id` 匹配攻击者且本次 effect 实际包含武器伤害时触发，并入 bonus damage dice 以复用暴击额外骰路径；装备能力 `AddDamageDiceActionPayloadDefinition.RequireWeaponDamage` 默认 true 以保持既有武器内容语义，显式 false 才允许徒手或法术攻击的主直接段触发。装备能力骰数可由通用 fact（如装备能力状态 fact）按 JSON authoring 公式放大；`subtract=true` 的骰只扣减匹配主伤害标签的本次基础伤害，不生成负数额外伤害段。`CombatEffectDef.weapon_dice_multiplier` 只复制基础物理武器骰，不复制 flat bonus、装备追加骰或非物理附伤；`bonus_weapon_dice_multiplier` 在条件成立时生成独立伤害事件并继承本次重击；`bonus_damage_separate_event` 可把固定条件骰拆成独立伤害事件并继承重击。多次常规武器攻击仍逐击查询并结算装备附伤。
- 装备附伤替换边界：`BattleEquipmentAbilityBonusDamageReplacementRules` 在 damage-query 与 after-hit result 两条链上按 action bundle 仲裁 `replacement_group_id`；同组最高 `replacement_priority` 获胜，同优先级按 binding/action ordinal 稳定决胜，不同组与未分组结果继续叠加。winner 的全部骰项作为整体保留，来源失效后下一次收集自动回落到仍有效的低优先级候选。
- 桥接：装备能力的命中检定加值、优势、防御组件调整、命中后强制暴击与召唤物数量/距离修正由 `BattleEquipmentAttackModifierResolver` 从 `BattleUnitEquipmentAbilityProjectionState` 的不可变 source read view、`BattleUnitState.attribute_snapshot`、typed target mark 和 battle-only 召唤单位 blackboard 收集，经 `IBattleEquipmentAttackCheckQuery` 注入 `BattleAttackCheckPolicyService`，再由 `BattleHitResolver` 生成本次 `AttackCheckInput`；技能自身的 `attack_defense_mode` 也只在该 canonical check 内合并到同一防御调整，因此 execution、preview、repeat attack 与 AI 共用规则。bonus dice、damage roll mode 与固定减伤经 `IBattleEquipmentDamageQuery` 注入 `BattleDamageResolver`，冲锋机会消费、真实 after-attack-check/after-hit/hit-received/damage-applied 与耐久投影刷新经 `IBattleEquipmentCombatReactionSink` 同步提交。这些端口不提供 state getter，状态只来自 `BattleAttackCheckPolicyContext` / `DamageResolutionContext` / reaction context；反应 context/result plain DTO 归属 battle core，嵌套伤害仍保留当前同步调用栈。命中检定加值与强制暴击可用 `require_weapon_damage` 限定只作用于含武器伤害的攻击定义，也可通过 `attribute_modifier_id` 从使用者属性快照读取动态调整值。忽略 AC component 等规则只调整本次目标 AC，不改写目标 `attribute_snapshot[armor_class]`。召唤单位是否为 summoned 的规则只读 `BattleAiBlackboard` / 状态效果，不从武器内容表反查。
- 装备减伤光环桥接：`BattleEquipmentAttackModifierResolver` 经 `IBattleEquipmentDamageQuery.CollectMitigationAuras(...)` 从当前 `BattleState` 动态查询存活来源、目标阵营和 footprint 格距；`BattleDamageResolver` 把结果作为 `equipment_ability_aura` source 合入现有 immune/half/double/bypass 规则，不复制第二套火焰或距离特例。
- 装备条件减伤 tier 桥接：`IBattleEquipmentDamageQuery.CollectMitigationTiers(...)` 以贯通 SkillId/SaveTag/EffectCategories/DamageTag/DamageOriginKind 的 typed context 收集 defender 侧 `grant_mitigation_tier` action；`BattleDamageResolver.ResolveMitigationTierResult()` 在最终 tier 选择前把结果作为 `equipment_ability_mitigation_tier` source 与 status/aura/unit resistance 一起聚合，保持 immune 优先、half/double 抵消与多份 half 单次结算；报告 source id 保留 label 或 binding/action provenance。DamageOriginKind 的 closed domain 归 `BattleDamageOriginContentRules`，fail-closed，Unknown 不参与条件匹配。
- 每次主直接伤害结算加骰桥接：`IBattleEquipmentDamageQuery.CollectBonusDamageDiceForEffect(...)` 以 `BattleEquipmentAbilityDirectDamageContext`（含 PrimaryDamageTag/DamageOriginKind/SourceEffectOrdinal/攻击检定与暴击事实）在 canonical resolver 每次准备结算主 Damage effect 时纯读取查询一次；origin 只在显式 `main_direct_effect` 时触发（timeline/upkeep、地形、反射、自伤、equipment bonus、direct reaction、trigger-skill 均排除），miss 段不触发、豁免型主直接伤害不依赖攻击检定，repeat/chain 逐段重进 resolver 自然逐段触发且无跨段去重；`AddDamageDiceActionPayloadDefinition.DamageTypeMode`（closed：`explicit`/`inherit_primary`）决定显式 tag 或继承主 effect canonical tag，继承骰进入同段倍率/save/mitigation 且不被暴击复制；extra_damage_segments 与 equipment bonus 追加段不重复查询不递归。execute/preview/AI 共用同一 `ResolveDamageOutcome`/preview working-set 路径，回归为 `tests/battle_runtime/runtime/run_equipment_direct_effect_bonus_dice_regression.cs`。
- 通用 attack-hit reaction 桥接：typed trigger `on_attack_hit`（仅允许 `after_hit` timing）在真实攻击检定成功后、shield/HP commit 之后、kill/nested reactions 之前由 `BattleDamageResolver.ResolveAttackEffects` 经 `IBattleEquipmentCombatReactionSink.ResolveAttackHit` 每目标同步提交一次，不要求 weapon damage；miss 与无攻击检定的豁免型伤害不触发，context 携带 `SkillId`/`DamageOriginKind` provenance 与 event batch，action 复用 after-hit 的共享 reaction runner 与命中链分派；preview/AI 不挂载该 sink 因而不消费 charge。旧 `on_hit` 保持 weapon-hit 语义不扩宽。回归为 `tests/battle_runtime/runtime/run_equipment_attack_hit_reaction_regression.cs`。
- 目标过滤边界：死者单位默认不可被 unit skill 选中；只有 ally/self 且 effect 列表显式包含 `HealFatal` 才由 `BattleSkillTargetValidationService` 放开 dead target，普通 `Heal` 不推断复活语义。effect 级 `exclude_source` 同样在 target validation 阶段生效：若对自身所有可作用效果都排除 source，则付费前拒绝命令，不为具体装备技能 id 建特例。orchestrator 主文件的技能预览链（`BattleSkillPreviewService`）、目标校验（`BattleSkillTargetValidationService`）、链式伤害（`BattleChainDamageService`）与随机链抽样（`BattleRandomChainSkillService`）已物理拆分为四个弱借用 `BattleRuntimeModule` 的 service；连锁 service 在主目标结算前调用 `BattleChainDamageRules` 冻结逐跳路线，preview/execution 共用坐标对与 barrier 中止语义，AI 只消费 canonical preview。orchestrator 在 `Setup` 中接线，在 `DisposeRuntime` 中同时断开 runtime、owner 与 sibling borrower，对外 internal 入口由 orchestrator 保留窄委托。
- 治疗抑制与类型过滤边界：`BattleSkillCreatureTypeTargetRules` 在 mutable/read-only unit target validation 中消费 immutable 排除 tag，并在支付资源前拒绝；`BattleStatusModifierRules` 对独立状态取最低治疗倍率，同一 aggregate refresh 状态只刷新自身。`BattleSkillPreviewService` 仅把本次治疗抑制状态投影为 `BattleStatusContributionPreviewData`，HUD 不枚举其他减疗；`BattleAiScoreService.HealingSuppression` 按治疗能力、可恢复生命、命中率和逐状态剩余 TU 形成 `estimated_*_healing_denied` 边际事实，不复用普通 status/control 数量分。涉及该链时推荐同时读取 `CombatSkillDef` / `SkillDefinition` / `SkillDefinitionCombatProfileValidator`、`BattleSkillCreatureTypeTargetRules` / `BattleSkillTargetValidationService`、`BattleStatusSemanticTable` / `BattleStatusModifierRules`、`BattleSkillPreviewService` / `BattleStatusContributionPreviewData` / `BattlePreviewProjection`、`BattleAiScoreService.HealingSuppression` / `BattleAiScoreInput` 与 `tests/battle_runtime/skills/run_mage_bone_chill_regression.cs`。
- 适合：战斗规则、伤害链、AI 行为、状态语义、目标过滤、射程规则。
- 邻接单元：CU-13、CU-15、CU-17、CU-18、CU-20。

### CU-17 战斗地形 profile、敌人 roster、prop 注入

- 文件：
  - `scripts/enemies/definitions/WildEncounterRoster*.cs`
  - `scripts/systems/battle/content/BattleEncounter*.cs`
  - `scripts/systems/battle/content/BattleEncounterJson*.cs`
  - `scripts/systems/battle/content/BattleEncounterDefinitionProjector.cs`
  - `scripts/systems/battle/objectives/BattleEncounterDefinition.cs`
  - `scripts/systems/battle/terrain/BattleTerrainGenerator.cs`
  - `scripts/systems/battle/terrain/BattleTerrainLayout.cs`
  - `scripts/systems/battle/runtime/setup/BattleUnitFactory.cs`
  - `scripts/systems/world/EncounterRosterBuilder.cs`
  - `scripts/systems/world/WildEncounterGrowthSystem.cs`
  - `scripts/systems/battle/core/BattleBoardPropCatalog.cs`
  - `data/configs/json/enemies/rosters/*.json`
  - `data/configs/json/battle_encounters/*.json`
  - `assets/main/battle/terrain/canyon/*.png`
- 负责：正式 battle encounter、战斗地形生成、wild encounter roster 装配、prop 注入。
- 边界：`battle_encounters` strict JSON domain 是 roster/objective/world resolution 的遭遇级 authoring owner；九种 objective 以 `BattleObjectiveKind + payload` closed union 导入，`BattleEncounterDefinitionProjector` 是唯一 Definition 分派点。anchor 只持 `encounter_profile_id`，不得持有或回退到旧 `enemy_roster_template_id`。enemy roster 同样来自 stage 5 JSON Definition graph；`EncounterRosterBuilder`、`WildEncounterGrowthSystem` 与 battle runtime 只消费 `BattleEncounterDefinition` / `WildEncounterRosterDefinition` / `EnemyTemplateDefinition` / `EnemyAiBrainDefinition`，并生成 battle-only plain state，不保留 authored Resource。正式战斗通过 `BuildEnemyUnitStatesFromDefinitions(...)` 接收 typed unit；`BuildEnemyUnitsFromDefinitionsLease(...)` 只服务仍要求 Godot collection 的同步投影边界，不能作为 battle runtime 内部 handoff，否则会丢失 canonical schema 刻意不持有的 runtime-only 状态。
- 地形运行时边界：`BattleTerrainGenerator.GenerateTyped(...)` 从短期 Godot context 读取生成参数，但正式输出 owner 是 `BattleTerrainLayout`；surface cells、双方出生点、锚点、地图尺寸和 profile 全程保持 managed typed state，不得在生成器内部投影为 Godot Dictionary 后再解析。`BattleUnitFactory` 只把 context 中显式出生点覆盖复制为 `List<Vector2I>`；`BattleRuntimeModule` 通过 `TakeCells()` 一次性把 cell ownership 移交给 `BattleState`，由 `BattleState.SetCells(..., rebuildColumns: true)` 生成 canonical cell columns。未移交的 cells 由 layout 关闭，移交后 layout 只关闭出生点列表，禁止同一 cell graph 被双重释放。地形 seed 只决定地形生成，combat RNG 仍保持独立真随机。
- Objective 内容边界：Boss/Intercept authoring 引用 roster entry 的稳定 `actor_id`，非空 actor 在每个 stage 必须唯一且 `count == 1`，并投影为 battle-only `encounter_actor_id`，不替换运行时 unit id；managed definition 省略 actor 时必须规范化为空 `StringName`，不能把 null 带入 battle payload。Rescue/Escort/Defense authoring 引用 encounter 自有 `scenario_actor.actor_id`；scenario actor 必须引用正式 enemy template，并配置稳定入口 zone id、类型化边和纵深。Defense 还声明正数且按 5 TU 对齐的相对 `duration_tu`，不复用 actor 字段表达静态节点或波次。Escape/Escort/Intercept 出口同样只配置稳定 zone id、类型化边和纵深，不配置依赖地图尺寸的裸坐标。NodeOperation authoring 由 objective 自有的 `operation_nodes` 声明任意正数个稳定 node id、显示名、zone id、类型化边和纵深，拒绝空字段及重复 node id，不借用 scenario actor/unit 表示静态节点。Control authoring 由 `control_zones` 声明任意正数个稳定 zone id、显示名、类型化边和纵深，并声明按 5 TU 对齐的正数目标分；运行时再拒绝实际地图上重叠或双方无完整 footprint 合法落点的区域。默认世界随机权重与 canonical encounter seed 分开决策。
- 适合：canyon 地形、spawn/roster、战斗 props、地形 profile。
- 邻接单元：CU-15、CU-16、CU-18、CU-20。

### CU-18 战斗展示主链

- 单体法术展示读集：CU-15 的 `BattleUnitSpellContentRules` / `BattleUnitSpellPresentationCapture` 冻结一次魔法投射的真实接触、状态与参与者快照；CU-18 的 `BattleUnitSpellPresentationPlayerBase` 负责结果投影和清理，各独立 `Battle*PresentationPlayer` / `Battle*Effect` 拥有动作与材质。资格、制作预览及验证入口见[十项单体法术](battle/skills/unit_spell_ten_normalization.md)。

- 十项元素与符印技能（炽柱爆发至蚀法孢子）沿冻结地面事实链分别接入独立播放器、效果节点和材质；单格/十字等级范围及直线/扇形资格不改变结算 owner。新增制作入口、读集与聚焦验证见[元素与符印技能规范化](battle/skills/elemental_ten_normalization.md)。

- 十项方向技能（电网术至雪幕致盲）沿现有冻结地面事实链路，各自拥有独立播放器、效果节点和 shader；没有统一替换到范围爆发播放器。规范、独立视觉与聚焦验证读集见 [十项方向技能](battle/skills/directional_ten_normalization.md)。

- 十项范围材质动画由 `scripts/ui/battle_presentation/ground_impact/BattleOrganicBurstPresentationPlayer.cs` 共用冻结事实的单次接触与清理，`BattleOrganicBurstEffect.cs` 把局部阶段交给各自 code-owned shader；预设/严格资格、动作事实、棋盘、制作预览仍沿既有 CU-13 → CU-15 → CU-18 链路。读集见 `docs/design/battle/skills/ten_skill_normalization.md` 与 `docs/content/ui/battle_animation_templates.md`，正式命令/原生验证入口为 `tests/world_map/runtime/run_ten_skill_presentation_regression.cs`。

- 球形闪电、暴雪迷界与炫尘术：复用冻结的单次地面接触事实，独立播放器与 shader 消费实际格位、高差、伤害和状态；制作预览沿用正式播放器。生产规范、成长与聚焦验证读集见 [三技能规范化](battle/skills/ball_whiteout_glitter_normalization.md)。

- 日耀焚弹、地脉脉冲、雷暴震响：现有 `BattleGroundImpactPresentationCapture` 冻结三种单次范围样式，独立 `Battle*PresentationPlayer` / `Battle*Effect` 使用实际格位、高度、结果与材质 lease；制作预览共用正式播放器。范围、状态、成长与验证读集见 [三技能规范化](battle/skills/sunflare_terra_thunder_normalization.md)。

- 贴地碎刃与雾尘：`BattleGroundImpactPresentationCapture` 沿既有地面单次接触合同冻结 `ObsidianShards` / `RimeBurst` / `Sandstorm` 的有效格、高度与结果，各自 `Battle*PresentationPlayer` / `Battle*Effect` 消费事实并按地形深度绘制。预设、制作预览与聚焦验收读集见 [黑曜石碎群](ui/obsidian_shards_presentation.md)、[冻雾爆](ui/rime_burst_presentation.md)、[沙暴术](ui/sandstorm_presentation.md)。

- 圣剑连斩沿现有连击事实传递 `AnimationProfileId`，由 `BattleAnimationTemplate` 绑定 `aura_repeat_attack` 预设，播放器附加随人物移动的临时斗气层；普通连击保留默认表现。内容资格、预览和验证读集见[圣剑连斩动画](ui/saint_blade_combo_presentation.md)。

- 力场矛读集：`BattleSequentialLancePresentationCapture` 在 CU-15 连续直线结算中冻结实际接触和 typed 停止终点，公共队列交给 `BattleSequentialLancePresentationPlayer` / `BattleSequentialLanceEffect`。预览复用正式播放器，具体接线与验收见 [力场矛动画](ui/force_lance_presentation.md)。

- 定向寒流：现有 `BattleGroundImpactPresentationCapture` 发布 `FrostCone` 的有效格、屏障和附加状态事实，`BattleFrostConePresentationPlayer` / `BattleFrostConeEffect` 按实际高度绘制窄锥，复用单次地面接触与共享资源清理。制作和验收读集见[寒冰锥动画](ui/cone_of_cold_presentation.md)。
- 定向喷焰：同一地面捕获发布 `FlameCone`，`BattleFlameConePresentationPlayer` / `BattleFlameConeEffect` 消费宽锥有效格、屏障和伤害/燃烧事实；法师双掌图像资源只属于此显示路径，结算保持单次地面接触。读集见[焚掌喷流动画](ui/burning_hands_presentation.md)。

- 分层屏障读集：CU-15 的 `BattleBarrierService` 经 `BattleBarrierVisualSnapshotCapture` 冻结真实覆盖格、高度、七层状态与接触前后事实；`BattleBoardSnapshotBuilder` 的完整 / 增量投影携带常驻场，CU-18 的 `BattleBoardController.Barriers` / `BattleBarrierVisual` 绘制穹顶与固定晶冠。`BattleBarrierPresentation` 接入公共队列，攻击与位移在各自接触阶段消费子事实，取消后由宿主同步最终快照。说明与验收入口见 [虹光法球原生表现](ui/prismatic_sphere_presentation.md)。

- 冰霜范围表现：`BattleGroundImpactPresentationCapture` 捕获 `FrostCollapse` 的有效格、等级和逐目标附加状态；`BattleFrostCollapsePresentationPlayer` 消费脱离运行时的事实，`BattleBoardController.Frost` 按状态快照投影持续冰壳。数据、预览/AI 与表现读集见[绝零坍缩](battle/skills/mage_absolute_zero.md)。

- 自身魂波表现：同一 ground-impact 捕获发布 `RadialWave`，由 `BattleRadialWavePresentationPlayer` / `BattleRadialWaveEffect` 消费实际格与单次接触快照；透明女妖悬于施法者血条上方，`BattleBoardController.Fear` 从状态快照投影肩侧魂丝。范围、预览/AI 与制作入口见[女妖哀嚎](battle/skills/mage_banshee_wail.md)。

- 直线贯穿读集：`BattleGroundEffectCoordService` 提供 caster-line 稳定目标顺序；`BattleDirectionalBeamPresentationCapture` 冻结实际路径、高度、屏障和逐目标参与者阶段，经公共队列交给 `BattleDirectionalBeamPresentationPlayer` / `BattleDirectionalBeamEffect`。`directional_beam` 模板、苍龙预设、制作入口与验证边界见 [苍龙贯日表现](ui/azure_dragon_presentation.md)。

- 单目标斗气斩波读集：`BattleEnergySlashContentRules` / `BattleEnergySlashPresentationCapture` 冻结立即单段斩击的真实结果，公共队列交给 `BattleEnergySlashPresentationPlayer` / `BattleEnergySlashEffect`；四向刃口标定、预览工具和专项入口见 `docs/design/ui/aura_slash_presentation.md`。

- 有序飞弹读集：`BattleOrderedProjectileContentRules` / `BattleOrderedProjectilePresentationCapture` 从 CU-15 有序目标槽冻结逐发伤害、屏障和消散事实；`BattleOrderedProjectilePresentationPlayer` / `BattleOrderedProjectileEffect` 通过 `ordered_projectiles` 模板接入公共动作队列和动画制作工具。所有权与验证入口见 `docs/design/ui/arcane_missile_presentation.md`。

- 单发远程读集：`BattleRangedShotContentRules` 限定立即单目标武器伤害及可选钉足 / 踉跄 / 破甲的表现接入，`BattleRangedShotPresentationCapture` 在正式命令 / 自动技能入口冻结攻击、实际状态、护盾及屏障事实，破甲减值借用 CU-15 的 `BattleHitResolver.GetArmorBreakPenalty`；经公共队列交给 `BattleRangedShotPresentationPlayer` / `BattleRangedShotEffect`。`ranged_shot` 模板的 `aimed_shot` / `pinning_shot` / `armor_piercer` 预设复用制作工具、参与者与清理组件；四向弓箭手 Contact 帧的 `ProjectilePoint` 定位弓口，天生武器保留自身轮廓。说明见 `docs/design/ui/battle_map_presentation.md` 与 `docs/content/ui/battle_animation_templates.md`。

- 闪现位移读集：CU-15 的 `BattleGroundRelocationService` / `BattleTeleportPresentationCapture` 发布真实空间位移与边界反应；`BattleTeleportPresentation` 经共同动作队列交给 `BattleTeleportPresentationPlayer` / `BattleTeleportEffect`，复用公共姿态、参与者与资源组件。时序、原生验证入口与清理契约见 `docs/design/ui/battle_map_presentation.md`。

- 双人换位读集：CU-15 的 `BattleSpecialSkillResolver` / `BattlePositionSwapPresentationCapture` 在既有豁免与原子换位提交周围冻结双方起止快照和真实结果；`BattlePositionSwapPresentation` 经共同动作队列交给 `BattlePositionSwapPresentationPlayer` / `BattlePositionSwapEffect`，同步消隐、同时落位并恢复双方终态。说明与验证入口见 [移形换位动画](ui/dimension_swap_presentation.md)。

- 共享播放组件：`BattlePresentationResources` 统一火球、雷电、近战、重击、连击和路径旋斩的临时节点清理；`BattlePresentationBodyPose` / `BattlePresentationHitFeedback` 与 `BattlePresentationEventCursor<T>` 分别复用连击、旋斩的站姿恢复、受击反馈和有序阶段推进；`IBattleActionPresentationPlayer` 统一声明 `DurationSeconds` 供制作预览读取；`BattleGroundImpactPresentationPlayerBase` 拥有地面单次接触播放器的事实投影、飘字、受击反馈与清理（已迁入除 `BattleFireballPresentationPlayer` 外的全部 47 个地面播放器，含 `BattleOrganicBurstPresentationPlayer`）。动作事实与最终状态仍归 CU-15，具体编排仍归各播放器；读集见 `docs/design/ui/battle_presentation_components.md`。

- 动画制作预览与模板：`scripts/dev_tools/BattleAnimationPreview.cs` / `BattleAnimationPreviewPlayback.cs` / `BattleAnimationPreviewSample.cs` 与 `scenes/dev_tools/battle_animation_preview.tscn` 复用正式棋盘和火球 / 雷电 / 单发远程播放器。`scripts/systems/content/presentation/BattleAnimationProfiles.cs` 从表现 JSON 加载不可变命名预设，CU-02 的 `ProcessContentHost` 在发布前校验素材及技能引用；CU-13 的 `animation_profile_id` 经 CU-15 的冻结事实交给 `scripts/ui/BattleAnimationTemplate.cs`，按事实种类选择投射爆发 / 链式 / 单发远程模板。播放器借用 `BattlePresentationResources` 的临时节点、音源、材质、停顿与震屏组件；预览按棋盘注入独立配置，可复制预设并替换已登记素材。工具不拥有战斗规则或存档，说明见 `docs/design/ui/battle_animation_preview.md`，制作约定见 `docs/content/ui/battle_animation_templates.md`。

- 巨剑外观：`BattleBoardSnapshotBuilder` 在固定外观缺省时从队员当前 `greatsword` 武器类型投影 `battle.unit.player.greatsword_warrior`；完整 / 增量棋盘与公共动作播放器共享该外观，保持普通人物单格占地。素材见 `docs/content/ui/battle_player_attack_art.md`，外观和回旋登记分别归 `BattleUnitFacingArt` / `BattleBoardController.WhirlArt`。

- 路径旋斩读集：`BattlePathSweepPresentationPlayer` / `BattlePathSweepVisualProfile` / `BattleWhirlwindEffect` 消费 CU-15 的逐阶段路径快照；`BattleBoardController.WhirlArt` 从七种外观的 `{kind}_whirl/` 图集借用八相位帧，起手与收势复用四向攻击帧。脚锚、方向标记、血条与身体相位独立；取消恢复真实最终状态并清理瞬时声音。素材与生成脚本见 `docs/content/ui/battle_whirlwind_art.md`，事实与原生场景专项为 `run_whirlwind_presentation_facts_regression.cs` / `run_whirlwind_presentation_regression.cs`。

- 伤害飘字读集：CU-15 的捕获器以 `BattleDamagePresentation` 冻结已结算事件的伤害类型及生命 / 护盾分量，随动作或逐接触事实交给 CU-18。`BattleBoardController.ActionPresentation.PresentationCaptionAnchor` 读取目标血条顶部，各动作播放器统一创建 `BattleDamageCaption`；组件拥有类型配色、中文标注、混合分项、字号、描边、前景层与上浮淡出，播放器只提供事实和进度并负责清理。合同与验证入口见 [战斗播放公共组件](ui/battle_presentation_components.md)。

- 连击读集：CU-15 的 `BattleRepeatAttackPresentationCapture` 发布不可变 `BattleRepeatAttackPresentation`，公共动作队列分派到 `BattleRepeatAttackPresentationPlayer`；`BattleRepeatAttackVisualProfile` 与 `BattleRepeatAttackEffect` 拥有节奏和程序轨迹。`BattleUnitAttackArt` 与 `BattleUnitFacingArt` 共用十种基础外观和四向索引，`BattleBoardController.AttackArt` 借用逐帧贴图并以固定尺度、独立脚锚播放；素材在 `assets/main/battle/units/player/{kind}_attack/`，`tools/assets/build_player_attack_frames.py` 生成姿势和配套 Guard 站姿元数据，标定与提示见 `docs/content/ui/battle_player_attack_art.md`。普通攻击帧由连击及路径旋斩起手 / 收势消费，外观覆盖不扩大技能机制范围。展示按开始 / 接触 / 段末事件消费全部事实，收势和取消恢复正式朝向贴图，结束由宿主重投影正式状态；详见 [战斗地图呈现](ui/battle_map_presentation.md)。

- 锁向动作读集：`BattleMeleeStrikePresentationCapture` / `BattleMeleeStrikePresentation` 保存真实防御方向与临时攻击方向，`BattleMeleeStrikePresentationPlayer` 消费事实并恢复站姿；移动事实逐步携带真实朝向与锁向标记。状态标记与解除反馈仅消费 detached board 快照，详见 [`battle/facing_lock.md`](battle/facing_lock.md)。

- 面向展示：`BattleUnitFacingArt`、`BattleBoardController.Facing`、`BattleMapPanel.Facing` 消费 detached 朝向；移动逐段换贴图，结束面向按钮悬停只做本地预览，确认经 facade/command 写回。独立 `BattleDirectionMarker` 节点统一绘制所有单位与 `BattleFacingDirectionButton` 的同高棋盘投影箭形、底板及锁向提示；单位组件挂在装饰子树并继承动画显隐，HUD 接线转换格位、缩放和显示坐标。详见 `docs/design/battle/facing.md`。
- 技能动作表现读集：内容样式读取 CU-13 的 `BattleBlinkStrikePresentationStyle.cs`、`CombatRearAttackDefinition` 与严格 JSON profile；闭集样式枚举独立于 runtime / Godot，由正式项目和离线内容验证 CLI 链接同一源。执行事实读取 CU-15 的 `BattleBlinkStrikePresentationCapture` / `BattleMovementService.RearAttack` / `BattleSkillExecutionOrchestrator`；展示消费 `BattleBlinkStrikePresentation`、共同动作队列和独立播放器。时序、接触快照、资源与清理契约见 `docs/design/ui/battle_map_presentation.md`。
- 连锁雷电读集：`BattleChainPresentationCapture` 从 CU-15 的真实首击、逐跳结算与屏障结果收集事实；`BattleChainPresentation` 经共同动作队列交给 `BattleChainPresentationPlayer` / `BattleLightningEffect`。影袭与连锁共用 `BattleActionUnitSnapshot` 和 `BattleActionUnitSnapshotCapture` 的 detached 单位接触快照；样式按 typed 效果组合选择，展示不按技能 ID 重算路线。屏障接触点由 `BattleBarrierService` / `BattleBarrierGeometryService` 提供。连锁还借用 `BattleBoardController.AttackArt` 的施法帧，经 `IBattlePresentationStage.PresentationCastPoint` 定位法杖出电、`SetPresentationShake` 驱动首击轻震；播放器拥有局部光晕材质 lease，并在完成 / 取消时恢复站姿与画布、先释放借用节点再关闭 lease。详见同一战斗展示文档。
- 地面爆发读集：CU-13 的 `BattleGroundPresentationStyle` 经严格内容链选择样式；CU-15 的 `BattleGroundImpactPresentationCapture` / `BattleGroundEffectService` 捕获真实释放阶段、统一受击前快照和独立逐目标结果，公共动作聚合作用域收拢同步反应参与者，统一交付 `UnitsAtImpact`，避免内部动作重复回放；`BattleBarrierService` 提供实际裁剪格与接触点。`BattleGroundImpactPresentation` 经公共队列交给 `BattleFireballPresentationPlayer` / `BattleFireballEffect`；展示只投影冻结地格与高差，同一范围接触不改变正式逐目标结算顺序。详见 `docs/design/ui/battle_map_presentation.md`。 箭雨复用同一事实与聚合接触，额外保存逐目标武器命中 / 暴击结果，由 `BattleArrowRainPresentationPlayer` 消费实际落区与屏障裁剪；制作入口与边界见 [箭雨表现](ui/arrow_rain_presentation.md)。
- 持续控制场读集：CU-15 的 `BattleTerrainEffectState` / `BattleTerrainEffectSystem` 与移动支付、射线干扰策略拥有业务寿命和来源；`BattleTerrainFieldVisualSnapshotCapture` 生成 detached 场地快照，经 action 接触与 board 更新交给 `BattleTerrainFieldPresentationController`，持续层独立于短动作门控。HUD 只投影正式受扰射线格。规则、熟练度去重、克隆与战中存档边界见 [三种地面技能与持续控制场](battle/ground_trio_control_fields.md)。
- 蓄力重击读集：内容样式归 CU-13 的 `BattleWindupPresentationStyle` 与 `CombatWindupDefinition`；CU-15 的 `BattleCastingTimeService` / `BattleSkillExecutionOrchestrator` 经 `BattleWindupPresentationCapture` 发布按 cast sequence 关联的 started / interrupted / released 事实，沿共同 action 队列分派至 `BattleHeavyBlowPresentationPlayer`。`BattleBoardSnapshotBuilder` 从 pending 与 `BattleMapPanel` 借用的 `ISkillCatalog` 投影 detached `BattleWindupVisualSnapshot`，完整刷新和单位增量共用。持续 `BattleWindupIndicator` 独立于短动作门控，不推进准备量；受击动作暂挂并恢复该姿态，临时攻击朝向只改画面并保留正式防御面向。静态四向人物、draw-only VFX、短音频与清理边界见 `docs/design/ui/battle_map_presentation.md`，不增加战斗规则或存档状态。

- 文件：
  - `scenes/ui/battle_map_panel.tscn`
  - `scripts/ui/BattleMapPanel.cs`
  - `scripts/ui/BattleMapPanel.SkillGrid.cs`
  - `scripts/ui/BattleMapPanel.CommandDock.cs`
  - `scripts/ui/BattleMapPanel.TimelineBadges.cs`
  - `scripts/ui/RuntimeLogDock.cs`
  - `scripts/ui/BattleSkillSlotButton.cs`
  - `scripts/ui/BattleSkillTooltipPanel.cs`
  - `scripts/ui/BattleMapPanel.Equipment.cs`
  - `scripts/ui/BattleMapPanel.Movement.cs`
  - `scripts/ui/battle_presentation/actions/BattleActionPresentationPlayer.cs`
  - `scripts/ui/battle_presentation/actions/BattleShadowStrikeEffect.cs`
  - `scripts/ui/battle_presentation/actions/BattleChainPresentationPlayer.cs`
  - `scripts/ui/battle_presentation/actions/BattleLightningEffect.cs`
  - `scripts/ui/battle_presentation/actions/BattleHeavyBlowPresentationPlayer.cs`
  - `scripts/ui/BattleHeavyBlowVisualProfile.cs`
  - `scripts/ui/battle_presentation/actions/BattleHeavyBlowEffect.cs`
  - `scripts/ui/BattleWindupIndicator.cs`
  - `scripts/ui/BattleWindupChargeCells.cs`（消费 detached 准备量，每 5 TU 一格；满格释放仍由真实动作事实驱动）
  - `scripts/ui/BattleBoardController.Windup.cs`
  - `scripts/ui/IBattleActionPresentationPlayer.cs`
  - `scripts/ui/BattlePresentationParticipantPlayer.cs`
  - `scripts/ui/battle_presentation/actions/BattleReactionSequencePresentationPlayer.cs`（来袭动作接触同帧交接反击，接触前保持反击前的珠数与生命；转交的来袭飘字归序列清理）
  - `scripts/ui/BattleOrbitVisual.cs`、`scripts/ui/BattleOrbitVisualProjection.cs`（只由 detached 状态层数驱动的常驻环绕，详见 `docs/design/ui/arcane_orbit_presentation.md`）
  - `scripts/systems/battle/core/BattleOrbitPresentation.cs`、`scripts/systems/battle/core/BattleStatusVisualSnapshot.cs`（召唤/反击及原始状态显示事实；运行层不读取动画预设）
  - `scripts/systems/battle/core/BattlePresentationParticipantTimeline.cs`
  - `scripts/systems/battle/runtime/presentation_capture/BattlePresentationParticipantCapture.cs`
  - `scripts/systems/battle/core/BattleActionUnitSnapshot.cs`
  - `scripts/systems/battle/core/BattleChainPresentation.cs`
  - `scripts/systems/battle/core/BattleWindupPresentation.cs`
  - `scripts/systems/battle/runtime/presentation_capture/BattleActionUnitSnapshotCapture.cs`
  - `scripts/systems/battle/runtime/presentation_capture/BattleChainPresentationCapture.cs`
  - `scripts/systems/battle/runtime/presentation_capture/BattleWindupPresentationCapture.cs`
  - `scripts/systems/battle/core/BattleMovementPresentation.cs`
  - `scripts/systems/battle/core/BattleBlinkStrikePresentation.cs`
  - `scripts/systems/battle/core/BattleEventBatch.cs`
  - `scripts/systems/battle/presentation/BattleHudAdapter.cs`
  - `scripts/systems/battle/presentation/BattleHud*Projector.cs` / `BattleHudFormatting.cs`
  - `scripts/systems/battle/presentation/BattleHudSnapshot.cs`
  - `scripts/systems/battle/core/BattleObjectiveProgressSnapshot.cs`
  - `scripts/systems/battle/presentation/BattleHoverSnapshot.cs`
  - `scripts/systems/battle/presentation/BattleBoardRenderSnapshot.cs`
  - `scripts/systems/game_runtime/BattlePresentationDelta*.cs`
  - `scenes/ui/battle_board_2d.tscn`
  - `scripts/ui/BattleBoard2D.cs`
  - `scripts/ui/BattleUiTheme.cs`
  - `scripts/ui/BattleBoardRenderProfile.cs`
  - `scripts/ui/BattleBoardController.cs`
  - `scripts/ui/BattleBoardController.Movement.cs`
  - `scripts/ui/BattleBoardController.ActionPresentation.cs`
  - `scripts/ui/BattleBoardController.TerrainArt.cs`
  - `scripts/ui/BattleBoardController.Hover.cs`
  - `scripts/ui/BattleHoverPreviewOverlay.cs`
  - `tests/world_map/runtime/run_battle_unit_hover_details_regression.cs`
  - `scripts/ui/BattleBoardController.Obstacles.cs`
  - `scripts/ui/BattleTerrainPaintLayer.cs`
  - `tests/battle_runtime/rendering/run_battle_board_terrain_mutation_regression.cs`
  - `tests/battle_runtime/rendering/run_battle_board_camera_regression.cs`
  - `tests/battle_runtime/presentation/run_battle_action_participant_playback_regression.cs`
  - `tests/world_map/runtime/run_battle_height_skill_presentation_regression.cs`
  - `tests/battle_runtime/rendering/run_battle_obstacle_readability_regression.cs`
  - `scripts/ui/BattleUnitTokenDecoration.cs`
  - `scripts/ui/BattleUnitSpriteTexture.cs`
  - `assets/main/battle/units/player/basic_*.png`
  - `assets/main/battle/units/player/basic_*.tres`
  - `docs/content/ui/battle_player_art.md`
  - `tests/battle_runtime/rendering/run_battle_player_sprite_regression.cs`
  - `assets/shaders/battle_painted_*.gdshader`
  - `assets/shaders/battle_tactical_marker.gdshader`
  - `assets/shaders/battle_tactical_grid.gdshader`
  - `assets/shaders/battle_shadow_dissolve.gdshader`
  - `assets/main/battle/effects/shadow_strike/`
  - `assets/main/battle/effects/chain_lightning/`
  - `assets/main/battle/effects/heavy_blow/`
  - `tools/assets/generate_heavy_blow_audio.py`
  - `tests/world_map/runtime/run_chain_lightning_presentation_regression.cs`
  - `tests/world_map/runtime/run_shadow_strike_presentation_regression.cs`
  - `tests/world_map/runtime/run_battle_movement_presentation_regression.cs`
  - `assets/main/battle/terrain/canyon_painted/*.png`
  - `scenes/ui/styles/battle_*_material.tres`
  - `scenes/common/battle_board_prop.tscn`
  - `scripts/ui/BattleBoardProp.cs`
- 细节文档：
  - `docs/design/battle/counterattack_system.md`
  - `docs/design/ui/battle_map_presentation.md`
- 负责：battle HUD、棋盘绘制、单位/prop 渲染、相机、overlay、hover 展示。
- 动态高度：CU-17 的 `BattleTerrainGenerator` 保持正式初始高度 4～8；`BattleCellState` 拥有技能升降的 -5～8 层合法范围，grid 与 render profile 共用。外围岩壁保留原 0 层基底，不能随正高度最低地面抬升；地面降到 0 或负值时才向下延伸剖面。场景和绘制使用全部有符号高度，数组下标单独转换。`BattleGroundEffectService` 的 changed coords 经 `BattlePresentationDeltaFactory` 触发 FullBoard，重建地面、跨零岩壁、格线、树木、单位与拾取位置；正负高度命令和资源回收由 terrain mutation 渲染回归覆盖，正式生成高度与原生 HUD 施法后的底座由 height skill presentation 回归覆盖。
- 玩家基础外观：`BattleBoardSnapshotBuilder` 对没有显式 sprite ID 的持久队员按当前 weapon family 投影战士 / 法师 / 弓箭手的已登记 engine asset ID；只存在于 detached 展示快照，换装随 unit delta 刷新，不写回 runtime 或 save。正式指定贴图始终优先。
- 人物落地：`BattleUnitSpriteTexture` 以图集逻辑像素保存左右脚底接触点；controller 把双脚中点对齐格子表面，并使用同一锚点计算血条顶部和鞋底接触阴影。单位不绘制阵营光圈。素材轮廓的底边只负责无人工落点的普通贴图定位。
- 前后遮挡与格线：`BattleBoardController.TerrainArt` 按地图前后对角线建立地面、岩壁、树木、地面效果与标记的统一绘制顺序，单位 / 道具沿用同一深度；高度只改变几何位置，后方高台不再切掉前方树冠。TileMap 保留格子和 source 表示，地面效果 / 标记的可见 Sprite2D 借用原 atlas 与材质。常驻格线与实际表面重合，位于树木下方；`BattleBoard2D` 拾取采用相同前后顺序。shader 按物理像素保持边界宽度，unit delta 不重建地形与格线。
- 阻挡辨识：`BattleBoardSnapshotBuilder` 从 `BattleEdgeService.IsTraversableBetween` 投影 detached `BlocksMovement`，同时保留背向镜头、没有可见岩面的上坡阻挡边；`BattleBoardController.Obstacles` 在相邻表面内侧绘制断行边线，临时墙沿边界向上生成墙身与顶盖。深水独占地形数据图最高水域编码，以深蓝区别可普通通行的浅水 / 普通水域；展示不把森林、碎石或整座可行走高台改成障碍。地形刷新统一释放旧墙体与阻挡提示。
- 棋盘呈现：`BattleBoardController.TerrainArt` 从 detached cell / edge snapshot 构建跨格连续取样的手绘表面、岩壁和装饰，`BattleTerrainPaintLayer` 保存绘制命令；`BattleBoardRenderProfile` 指定素材目录、80 像素视觉高度步长、战术 marker 材质与棋盘 / 面板共用的外围纯色底色。board lease 拥有一个地形数据 `ImageTexture` 和共享 `ShaderMaterial`，路径素材与 shader 仍从 process engine asset owner 借用。`BattleUnitTokenDecoration` 拥有 draw-only 脚底标记和无贴图单位徽牌。相机、拾取和手绘顶点共享 render profile，详见 `docs/design/ui/battle_map_presentation.md`。
- 技能悬停：`BattleHudAdapter` 从有效技能等级、canonical 射程 / 消耗 owner 和 `SkillLevelDescriptionFormatter` 的 plain context 入口投影 `BattleHudSkillTooltipSnapshot`，通过既有 member 查询读取角色成长 owner 的熟练度，并用 `SkillEffectiveMaxLevelRules` 判定当前等级上限；`BattleSkillTooltipPanel` 只排版已冻结的等级说明、战斗数值与熟练度，普通描述保留在人物详情技能页。技能网格缓存覆盖详情数据；`BattleSkillSlotButton` 拥有悬停计时、viewport 内定位与节点生命周期，鼠标可进入固定图框滚动正文。详见 `docs/design/ui/battle_skill_tooltip.md`。
- 人物悬停：`BattleBoardController.Hover` 使用人物实际贴图的 alpha 位图与 atlas margin 识别身体，并遵循前方地面 / 岩壁遮挡；`BattleBoard2D` 将人物锚点送入既有 cell-hover 信号。`BattleHudAdapter` 投影 `BattleHoverTargetUnitSnapshot` 的资源、基础属性和完整状态说明，`BattleHoverPreviewOverlay` 在人物旁展示并限制长状态列表滚动。鼠标可移入详情阅读，离开人物和浮层后短延迟收起；`WorldMapSystem` 在正式展示刷新后重投影当前悬停详情，鼠标不动也能更新 HP / 状态，不逐帧查询战斗数据。
- 战中背包：`BattleMapPanel.Equipment` 的 `BattleEquipmentOverlay/ModalCanvas` 同时承载局部弹窗的绘制与 GUI 输入层，避免后置日志 HUD 拦截弹窗控件；可见性跟随背包根，隐藏战斗时同步关闭。局部主题与装饰见跨窗口共享呈现读集。
- 高分屏布局：`MapViewportHost` 只参与逻辑排版，内部 `SubViewportContainer` 按实际 stretch transform 计算物理渲染尺寸并反向缩放；鼠标输入使用同一容器的局部像素坐标。棋盘铺满战斗面板，HUD 独立悬浮并由可见控件拦截输入，信息更新不缩小地图或重设相机。技能网格省略空槽但保留原始命令索引，由 `SkillScroll` 限制常驻高度；角色资源、状态与指令采用紧凑呈现。`RuntimeLogDock` 在战斗中提供紧凑折叠入口，沿用现有布局信号交给 `WorldMapSystem` 定位。细节见 `docs/design/ui/battle_map_presentation.md`。
- 边界：`BattleHudAdapter` 通过只读/preview `IBattleHudContext` 把 runtime facts 转成 detached `BattleHudSnapshot` / `BattleHoverSnapshot`，不持有 `GameRuntimeFacade` 或 `GameSession`；context 只提供 battle state、content、member facts、cast gating 与 preview 能力，包括从 `BattleBarrierStore` 投影出的 active layered-barrier 摘要和从 `BattleObjectiveProgressSnapshot` 投影出的目标标题/进度。技能槽原样携带 `SkillDefinition.IconId`：非空值由 `BattleMapPanel.SkillGrid` 只通过 `EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>` 解析，空值使用短名 glyph；展示层不拼接技能图标路径，也不回退到 `skill_id`、其他技能图标或 authored-path migration seam。`BattleBoardSnapshotBuilder` 在同步展示边界把 cell、edge、unit、terrain overlay 与 objective marker facts 投影为 immutable `BattleBoardRenderSnapshot`，单位增量只生成 `BattleBoardUnitUpdateSnapshot` 并由当前 board snapshot 合并。`BattleMapPanel` 在异步首帧 reveal 开始前完成 HUD/board 投影，pending payload 不保存 live `BattleState`；`BattleBoard2D` 与 `BattleBoardController` 只持有 detached snapshot。Escape/Escort/Intercept 的冻结出口格、NodeOperation 的未完成节点与 Control 的全部占领格由 board snapshot 提供独立 marker source；Rescue HUD 提示持久队员移动到目标相邻位置并点击交互；Defense HUD 显示受保护单位和当前/开始/截止/剩余 TU；NodeOperation HUD/快照显示逐节点坐标、完成位和完成数；Control HUD/快照显示双方分数、目标分与逐区域归属。规则真相仍在 objective runtime。UI 不解析或长期保存 Godot collection，也不拥有命中、伤害、射程或目标合法性计算。`BattleMapPanel` 对 pathless shader material 使用 scene-domain lease，并先清空 `TextureRect` 的 material/texture borrower 再关闭 owner；path-backed shader/texture/scene 始终借用。`BattleBoardController` 每次 bind 持有一个 render-generation `NativeLeaseScope`，只拥有 pathless `TileSet` / atlas / `Image` / `ImageTexture` / `ShaderMaterial` / style box，`Clear()`、rebind 与 `BattleBoard2D._ExitTree()` 都先清 borrower 再幂等关闭该 lease。`BattleBoardProp` 为按需创建的 pathless `CircleShape2D` 建立独立 SceneTree-domain lease，离树时先禁用 area、清 `CollisionShape2D.Shape` borrower，再关闭 shape owner；展示主链不再启用 production quarantine，lease owner/scope 计数在 clear/rebind/exit 后回到调用前向量。
- 展示增量边界：advance、命令、cancel 与多段 tick 统一生成 typed `BattlePresentationDelta`。`BattleEventBatch.ActionPresentations` / delta 保序承载不可变动作事实，`BattleBoardController.ActionPresentation` 共用队列分派普通移动及各类动作播放器。`BattleMapPanel.Movement` 拥有播放会话与最终同步屏障：`IsPresentationBusy` 在播放和等待完整棋盘/HUD投影期间暂停 proxy 推进、后续命令与 hover；typed 同步请求经 World 校验 battleId/generation 后重投影 runtime，完整应用后才通知完成并解锁。隐藏、重建、取消和场景退出清理队列与临时资源，controller 不回调 runtime。`BattlePresentationParticipantCapture` 在同步动作开始时冻结基线，按前导、落位、逐接触和收尾保存实际参与者快照；只有发布父事实时才消费内部子动作，否则保留子队列。播放器应用 detached checkpoints，不结算战斗规则或保存 live battle state。内部反应仍聚合到所属阶段，未拆成独立 VFX 时间线，详见 `docs/design/ui/battle_map_presentation.md`。log-only 只刷新日志文本；unit-state delta 只替换目标 token，并在没有 log/full-board fact 时跳过 runtime log 全表扫描；timeline 变化可刷新全部 unit token但不重建 TileMap；placement/full-board 才走保守全刷新。hover 每次输入最多计算一次 preview，并只在同一 selected-preview key 命中时复用缓存，cache miss 回退普通 overlay。
- 地形 overlay source 边界：`BattleBoardSnapshotBuilder` 只投影 active terrain effect 的 `render_overlay_id` 与优先级；`BattleBoardRenderProfile` 是 id 到 overlay layer/source spec 的唯一展示映射，`BattleBoardController` 把已登记 source 写入对应地形高度的 `OverlayH`。未登记 id 保持不可见，已登记但无专用贴图的 source 可显式启用通用 generated fallback；运行时地形系统不按装备或技能 id 创建 UI 节点。
- 反击展示边界：预览层不传递反击风险。`BattleCommandPreviewService` / `BattleSkillPreviewService` 不查询反击 capability/readiness，不计算概率、期望次数或伤害；`BattlePreview`、public projection、`BattleHudAdapter` 与 `BattleHudSnapshot` 不含反击风险字段。HUD 只对 party-backed focus unit 显示其自身 detached reaction budget，非 party-backed 精确预算固定隐藏；该预算不是当前命令的风险推导。真实反击只由正式攻击提交后的 `BattleAttackResolutionFact` 触发并在 drain 时复核。`BattlePresentationDelta` 携带 dirty facts 与已登记动作的 detached 表现事实，不加入反击风险推导。
- 适合：battle HUD、棋盘视觉、TileMap、相机、目标浮标。
- 邻接单元：CU-06、CU-15、CU-16、CU-17、CU-19、CU-20。

### CU-19 自动化回归与截图辅助

- 文件：
  - `magic.sln`
  - `magic.code-workspace`
  - `export_presets.cfg`
  - `.github/workflows/ci.yml`
  - `.config/dotnet-tools.json`
  - `tests/run_regression_suite.py`
  - `tests/run_coverage_suite.py`
  - `tests/coverage.runsettings`
  - `tests/tooling/test_run_regression_suite.py`
  - `tests/run_e2e_suite.py`
  - `tests/tooling/test_run_e2e_suite.py`
  - `tests/e2e/**/*`
  - `tests/export/**/*`
  - `tests/shared/*`
  - `tests/shared/LifecycleTestSceneTree.cs`
  - `tests/shared/TestExitCoordinator.cs`
  - `tests/shared/LifecycleMeasurementBarrier.cs`
  - `tests/shared/TestResourceOwnership.cs`
  - `scripts/systems/platform/TrueRandomSeedService.cs`
- 细节文档：
  - `docs/design/platform/godotsharp_lifecycle.md`
  - `docs/design/platform/code_coverage.md`
  - `tests/shared/TestWorldGenerationDefinitionFactory.cs`
  - `tests/shared/TestSkillDefinitionProjection.cs`
  - `tests/equipment/*`
  - `tests/warehouse/*`
  - `tests/battle_runtime/**/*`
  - `tests/battle_runtime/skills/run_mage_arcane_orbit_regression.cs`
  - `tests/progression/**/*`
  - `tests/runtime/**/*`
  - `tests/runtime/validation/run_engine_asset_catalog_regression.cs`
  - `tests/runtime/validation/run_skill_icon_asset_catalog_validator_regression.cs`
  - `tests/runtime/validation/run_item_icon_asset_catalog_validator_regression.cs`
  - `tests/runtime/validation/run_content_json_schema_export_regression.cs`
  - `tests/runtime/validation/run_content_json_offline_validation_regression.cs`
  - `tests/runtime/validation/run_*_json_content_regression.cs`
  - `tests/runtime/validation/run_equipment_closure_generation_*_regression.cs`
  - `tests/text_runtime/**/*`
  - `tests/world_map/**/*`
  - `scripts/dev_tools/*.cs`
  - `scripts/tools/run_content_json_schema_export.cs`
  - `scripts/tools/run_equipment_closure_generation_catalog_export.cs`
  - `scripts/systems/content/generation/*.cs`
  - `tools/*.py`
  - `tools/*.gd`
  - `tools/content_json_validation/**/*`
  - `tools/architecture/**`
- 负责：headless 回归、application E2E、contract 验证、fixture、截图/签名辅助。
- content JSON schema 作者工具边界：exporter 只反射代码侧 DTO metadata 与 closed-kind spec，生成每域受版本控制的 canonical schema；routine regression 对重新生成结果与 tracked schema 做 byte-exact check，`magic.code-workspace` 只通过 glob 关联内容文件与 schema。该工具不是 runtime JSON binder，也不拥有内容导入或业务校验。
- content JSON 离线校验边界：`tools/content_json_validation` 是不引用 Godot 的独立 .NET 进程，通过 linked compile 复用 `scripts/systems/content/json` 的纯 CLR document/template/import contract；host reader 只改变单文件或目录的稳定 `.json` 枚举范围，随后仍走同一条 document load → file-local template merge → strict DTO parse → domain-local validation 链。每个域必须在 `ContentJsonOfflineValidationCatalog` 显式注册 source-generated `JsonTypeInfo<TDto>` parse、typed import normalize 与 domain validator delegate；工具输出同一 `ContentJsonDiagnostic` provenance 的 v1 JSON/NDJSON，不构建 `ContentSnapshot`、不做跨域校验，也不通过反射发现 DTO。
- content JSON 终态边界：一次性 TRES converter、Resource adapter、content Resource loader/discovery、反向路径索引与 migration inventory 已删除；全部 gameplay/config domains 从 strict JSON direct-load。只有 engine-asset catalog 及其 typed entry 保留 Godot Resource authoring。
- application E2E 边界：`tests/e2e` 从 `project.godot` 的正式 main scene 启动，键盘/action 经 `Input.ParseInputEvent`、指针经 `Viewport.PushInput`，不直接调用 UI callback 或 gameplay command。`run_e2e_suite.py` 串行编排独立 Godot 进程，为每个 scenario group 创建隔离的 XDG/AppData；建档与冷启动加载只在同组共享该临时 `user://`。只有显式声明 seed 且通过隔离目录校验的 scenario 才能在 main scene 启动前启用 `TrueRandomSeedService` 的 internal 确定性测试流；该 seam 只固定随机序列，不注入命令或强制结果，未启用时 production 仍走无锁 crypto 路径。普通 `run_regression_suite.py` 明确排除 E2E，退出仍复用 `LifecycleTestSceneTree` 到 coordinator 的正式 shutdown pipeline。
- 边界：`TestHarness.Finish(...)` 只冻结断言并生成 `TestResult`；C# runner 统一继承 `LifecycleTestSceneTree`，先由 `TestResourceOwnership.Close()` 关闭当前测试显式拥有的 pathless GodotObject fixture，再由 `TestExitCoordinator` 把结果提交给 `ApplicationLifetimeCoordinator`，owner teardown、production finalizer barrier 与最终退出均由同一 shutdown pipeline 负责。`LifecycleMeasurementBarrier` 只服务同进程 soak 的周期量测。外层 `run_regression_suite.py --lifecycle-correctness` 强制 strict/trace，并把 GodotSharp fatal marker 判为失败。确定性 lifecycle soak 单进程执行 110 周期，记录逐周期 owner/engine-asset/lease 完整向量、activity 增量与 managed/private memory 统计。业务 fixture 优先用 immutable Definition/CLR builder；正式 skill 从 JSON catalog 读取，刻意非法的 validator fixture 通过 `SkillDiagnosticFixtureProjection` 汇入同一 DTO/import-model normalize 边界，不写盘或加载 `.tres`。
- engine-asset catalog 回归边界：正式 bootstrap root 与测试 catalog fixture 都通过被测 `EngineAssetResolver` 以 `CacheMode.Ignore` 独立加载根与内嵌 metadata entry；发布校验不实例化目标资源，首次 typed resolve 才加载并按 canonical path 缓存。fixture 覆盖四类 typed array、完整声明 ID 集、共享图集底图及借用方释放，并在 resolver dispose 后恢复 process-root、violation 与 legacy-debt 基线；snapshot projection 失败不得留下 partial descriptor index。
- content-icon catalog 回归边界：正式 process snapshot 分别锁定 skill/item 非空图标 occurrence 与唯一 asset ID 数，并用真实 resolver 逐项验证 `Texture2D`；unknown 与已登记 wrong-type ID 必须经 `ProcessContentHost` 实际 publication preflight 失败，证明 rollback 后没有 snapshot、epoch 或 sealed partial publish。HUD/warehouse 回归同时覆盖登记 ID、空 ID 表现与 unknown/path-like 非空 ID 无路径或默认图标回退。
- 覆盖率边界：`run_coverage_suite.py` 先还原本地 `dotnet-coverage` 工具并构建项目，再以唯一 session 静态插桩 Godot 实际加载的 `magic.dll`，启动 collector server 后复用 `run_regression_suite.py --jobs` 并发执行，最后无论成功或失败都先 shutdown collector、再 uninstrument 恢复 DLL。Cobertura 分母只包含 `magic.dll` 中非 `tests/`、非 `tools/`、非 `.godot/` 的 production source；空报告、缺失 production sequence point 或测试源码泄漏进入分母均 fail closed。Microsoft Cobertura 未提供 branch counters 时只报告真实 line coverage，并明确把 branch coverage 标为 unavailable。
- CI 分组边界：`run_regression_suite.py` 在正式过滤后将排序清单按 shard index / count 轮流分配，各组互斥且并集完整；`.github/workflows/ci.yml` 用四个隔离 job 执行同一 strict suite。必需检查 `Build and Headless Smoke` 只在四组全部成功、四份 Cobertura 合并并通过 production 分母校验后成功；分组不增加 simulation、benchmark 或 E2E。
- 架构依赖门禁边界：`tools/architecture/Magic.ArchitectureAnalyzers` 按实际源码路径与少量 mixed-file symbol override 分层，配置、partial owner 与未分类源码均 fail closed；`layer_baseline.json` 只允许精确 `(rule, source symbol, target symbol)` 旧债。`magic.csproj` 以 analyzer 引用和 `AdditionalFiles` 正式执行门禁，CI 独立运行 analyzer 合成编译测试；完整 SARIF/确定性 JSON 清单仍通过外置 `Magic.ArchitectureInventory.targets` opt-in 生成，不进入 Godot 游戏全量回归。
- 慢例 fixture 边界：同一 runner 内反复构建独立业务 runtime、但只读正式静态内容时，在 coordinator `_Ready()` 完成后的首个 `ProcessFrame` 借用进程级 immutable `ContentSnapshot`，不为每个 case 重建 content registry；runner 使用强类型 C# 事件的一次性回调，不使用字符串 deferred method dispatch。每个 case 仍独立创建并释放 `PartyState`、`CharacterManagementModule`、`BattleRuntimeModule` 与 battle state，不能共享可变运行态换取速度。
- 输出协议边界：C# runner、benchmark、capture 和交互工具不直接调用 `GD.Print*` / `GD.Push*` 或散落的 `Console.Write*`。断言与结构化诊断走 `GameLog`；PASS/FAIL、shutdown report、外层 runner marker、交互式 REPL 等要求原样保留或供机器解析的行统一走 `ConsoleProcessOutput`，其文本不进入 session sink，也不受结构化日志格式或等级过滤影响。
- 性能回归边界：performance baseline/benchmark 是 opt-in 诊断入口，不进入 routine full suite；正式比较必须区分完整战斗基线与 bounded diagnostic，不能用 iteration-budget 提前结束的样本覆盖 formal baseline。
- Windows 导出 smoke 边界：受版本控制的 `export_presets.cfg` 显式包含没有 `.import` sidecar 的 JSON 非资源文件；`tests/export` 只从真实 Windows Desktop 导出 EXE/PCK 启动，工作目录与源码树隔离，并验证 production typed engine-asset catalog、`ui.item.icon.default`、包内 items/traits/equipment abilities/gear sets/recipes 五个阶段 4 JSON 域的真实复读计数，以及 world 三个 JSON 域的 registry rebuild、preset/root/mounted/shared 稳定 ID 闭包和预期失败退出码。官方 release template 不开放 editor-only `--script`/scene override，因此 runner 只在临时导出目录生成 `override.cfg`，把 main scene 与两个 autoload 指向 test-only owner，不修改 production project/lifecycle；导出二进制与 override 只存在于系统临时目录，不进入版本控制。
- 适合：补回归、跑局部验证、定位改动影响面。
- 邻接单元：按业务域补 CU-10、CU-12、CU-15、CU-17、CU-18、CU-21。

### CU-20 敌方模板、AI brain/action、roster 与 BattleSim 内容

- 敌人模板的独立挑战等级由严格 JSON 内容定义拥有；CU-04 通过 roster 阶段消费它进行出生区域过滤，不从生物等级或敌人数推算。当前规则见 `docs/design/world/world_map_module.md`，内容评级见 `docs/content/enemy_challenge_ratings.md`。

- 文件：
  - `scripts/enemies/*.cs`
  - `scripts/enemies/definitions/*.cs`
  - `scripts/systems/battle/ai/BattleAiScoreProfile.cs`
  - `scripts/systems/content/battle_sim/BattleSimProfileContentRegistry.cs`
  - `scripts/systems/content/battle_sim/BattleSimProfileDefinitionProjector.cs`
  - `scripts/systems/battle/sim/BattleSimProfileDefinition.cs`
  - `scripts/systems/battle/sim/BattleSimOverridePatchDefinition.cs`
  - `scripts/systems/battle/sim/BattleSimTuningParameterCatalog.cs`
  - `scripts/systems/battle/sim/BattleSimContentCatalog.cs`
  - `scripts/systems/battle/sim/BattleSimContentDefinitionProjector.cs`
  - `scripts/systems/battle/sim/BattleSimScenarioDefinition.cs`
  - `scripts/systems/battle/sim/BattleSimScenarioUnitEntry.cs`
  - `scripts/systems/battle/sim/BattleSimUnitDefinition.cs`
  - `scripts/systems/battle/sim/BattleSimExecutionLoop.cs`
  - `scripts/systems/battle/sim/BattleSimTerminationKind.cs`
  - `scripts/systems/battle/sim/BattleSimRunReport.cs`
  - `scripts/systems/battle/sim/BattleSimProfileSummary.cs`
  - `scripts/systems/battle/sim/BattleSimReportBuilder.cs`
  - `scripts/systems/battle/sim/BattleSimScenarioReport.cs`
  - `scripts/systems/battle/sim/BattleSimRunner.cs`
  - `scripts/systems/battle/sim/BattleSimReportFileWriter.cs`
  - `scripts/systems/battle/sim/BattleSimAnalysisOutput.cs`
  - `scripts/systems/battle/sim/BattleSim*Projection.cs`
  - `scripts/systems/battle/sim/generation/*.cs`
  - `scripts/systems/content/ContentSnapshot.cs`
  - `scripts/systems/content/ContentSnapshotBuilder.cs`
  - `scripts/systems/content/enemies/*.cs`
  - `scripts/systems/content/EnemySpriteAssetCatalogValidator.cs`
  - `scripts/systems/world/EncounterRosterBuilder.cs`
  - `data/configs/json/enemies/brains/*.json`
  - `data/configs/json/enemies/templates/*.json`
  - `data/configs/json/enemies/rosters/*.json`
  - `data/schemas/content/enemy_ai_brains.schema.json`
  - `data/schemas/content/enemy_templates.schema.json`
  - `data/schemas/content/encounter_rosters.schema.json`
  - `data/configs/json/battle_sim/profiles/*.json`
  - `data/configs/json/battle_sim/scenarios/*.json`
  - `scripts/systems/content/battle_sim/*.cs`
  - `tools/battle_sim_tuner/score_weight_catalog.py`
  - `tools/battle_sim_tuner/score_weight_space.json`
- 细节文档：
  - `docs/design/battle/ai_score_parameters.md`
  - `docs/design/battle/balance_simulation.md`
- 负责：敌方模板、AI brain/state/action、generation slot、transition rule、wild encounter roster，以及 BattleSim profile/scenario/unit 的 authoring schema、加载期校验与 immutable definition 投影。
- 敌方内容边界：production discovery 由 `EnemyContentJsonDomains` 固定拥有三个 JSON 目录；`EnemyContentRegistry` 分别运行 strict DTO parser、plain import validator 与 `EnemyContentDefinitionProjector`，直接发布 `EnemyTemplateDefinition`、`EnemyAiBrainDefinition`、具体 `*ActionDefinition`、generation/transition definitions 与 `WildEncounterRosterDefinition`。template 的武器、派生 HP 与攻击加值统一归 plain typed `EnemyTemplateProjectionRules`，projector 直接取得 immutable weapon/derived facts，不构造 Godot Dictionary、Variant 或任何 authoring Resource 中转。`EnemyContentRegistry.ValidateProjectedGraph(...)` 复用 production 的 Definition 图校验，供纯 DTO/Definition fixture 验证跨域引用；`TestEnemyDefinitionFactory` 与 plain `TestEnemyTemplateDefinitionBuilder` 只构造 immutable Definition，后者委托同一个 projection-rule owner，不形成第二套 projector。三个域不存在 seed、目录扫描配置、`.tres` source、Resource adapter 或 test-only Resource 旁路。`ContentSnapshot` 冻结这些索引后，session、catalog、world、battle 与 headless runtime 只借用同一 definition graph，不持有 JSON DTO/import model 或 session 级 registry mirror。
- 敌方战斗装备边界：template JSON 的 `battle_equipment_entries` 逐项声明装备槽、正式 item、稀有度与该稀有度允许范围内的初始耐久，并投影为 immutable `EnemyBattleEquipmentDefinition`；槽位兼容、占用冲突和 item 引用在内容加载期 fail closed。`EncounterRosterBuilder` 通过 `EnemyBattleEquipmentProjectionService` 为每个敌方单位创建带稳定 battle-only instance id 的独立 `EquipmentState`，并把装备属性并入初始快照；摧毁后 `BattleUnitFactory.RefreshEquipmentProjection(...)` 重新计算敌方属性与装备能力来源。该状态只属于本场战斗，不写回模板、战利品或下一场战斗。
- AI authoring 边界：brain JSON action 固定为 `kind + payload`，`EnemyAiActionClosedKindSchemaSpec` 对十二种 `EnemyAiActionKind` 提供穷尽且互斥的 payload DTO，`EnemyContentDefinitionProjector` 是 payload 到具体 definition 类型的唯一分派点；`EnemyAiBrainDefinition` 冻结 state/action/generation/transition 与 score profile 图。新 action 类型需要同时更新 closed schema、严格 parser、Definition projector 以及 CU-16 的 assembler/evaluator/dispatch；实际战斗算法只属于 CU-16，不能放回导入 DTO。
- BattleSim profile 边界：`BattleSimProfileContentRegistry` 从 `battle_sim_profiles` strict JSON domain 导入 plain model，`BattleSimProfileDefinitionProjector` 唯一投影 `BattleSimProfileDefinition` / typed override patch；enemy brain 与 BattleSim 的 `BattleAiScoreProfileJsonDto` 统一复用 `EnemyContentDefinitionProjector.ProjectScoreProfile(...)` 的显式字段投影，authoring projection 不通过反射或 `TryWithScalar(...)` 静默跳过字段，后者只用于 simulation-local typed override。正式 profile 随 process snapshot 发布，simulation runtime 与 report 只传递 definition。具体 patch 的 typed copy-on-write 规则归 CU-16。AI score tuner 的标量路径与搜索边界由 `score_weight_space.json` 统一拥有，Python `score_weight_catalog.py` 与 C# `BattleSimTuningParameterCatalog` 都只把该结构化目录投影为各自的 typed spec，不扫描另一端源码来推断契约。
- BattleSim scenario/unit 边界：`BattleSimContentCatalog` 只从 `battle_sim_scenarios` strict JSON domain 按 ID 发现 scenario，入口经 plain import model 和 `BattleSimContentDefinitionProjector` 深拷贝、冻结为 `BattleSimScenarioDefinition` / `BattleSimUnitDefinition`。unit definition 同时持有 canonical plain snapshot 与私有的规范化 equipment-projection seed；后者只保存 normal runtime 语义，不复用 mutation-exact diagnostic，也不扩 70-key codec。plain/programmatic producer 通过 `BattleSimScenarioUnitEntry.FromProjectedState(...)` 才能把已存在的非空 seed 带入 scenario。runner、execution loop、report/file/trace projection 与 benchmark 在投影后只持有 definition；普通 Runner 每次 run 从单位 definition 重建互不共享的 `BattleUnitState`，重新安装 seed后为双方建立 fresh typed roster。scenario catalog 是 opt-in tooling owner，不进入 routine regression，也不存在 path-backed scenario Resource 生命周期。
- BattleSim 结果有效性边界：`BattleSimExecutionLoop` 是单局终止类别的唯一 owner，明确区分 battle ended、idle stall、iteration budget exhausted 与 invalid runtime；run/report projection 保留所有尝试供诊断，但 `BattleSimReportBuilder` 的正常胜率、均值、技能/action/faction totals 只消费 battle-ended runs。`run_count` 表示尝试数，`completed_run_count` 才是统计分母；任何 unfinished run 都使 scenario `is_complete=false`，正式 balance CLI 写完诊断报告后以非零退出。
- 生成技能 BattleSim 门禁边界：`scripts/systems/battle/sim/generation` 是 content 层 `ISkillGenerationBattleSimulationGate` 的唯一 tooling adapter；`BattleSimContentProvider` 可借用同一 snapshot 的敌人、屏障与 profile，同时用只读 combined skill index 覆盖技能视图，不修改或重新发布 process snapshot。每个可采样的 enemy-targeted damage candidate 与同 surface benchmark 使用相同单位 id、属性、武器、AI brain、地图和 20 个固定 seed，各自进入现有 `BattleSimRunner`；ground、multi-unit、普通远程/魔法 unit、近战 unit 分别绑定 `mage_fireball`、`mage_arcane_missile`、`mage_frost_bolt`、`basic_attack`，multi-unit 使用真正声明对应 action family 的 `ranged_archer` brain。双方资源按 candidate 1 级单次完整成本提供三次容量（资源最低 120、最高 10000，AP 最高 8），iteration budget 固定 2000；资源只保证可测，不改技能成本。只有双方至少各 20 个 completed samples 且 candidate 至少被尝试 3 次才进入强度判定。比较口径固定为 ally win-rate delta basis points 与 ally damage-per-completed-run ratio basis points；高离群阈值为 `+3500 bp / 22500 bp`，低离群阈值为 `-3500 bp / 4500 bp`，任一越界均产生定位到 candidate `combat_profile` 的稳定诊断。该 runner 只由 opt-in `/simulation/` 回归和生成验证工具调用，不进入 routine regression。
- 装备闭包生成门禁边界：`EquipmentClosureGenerationCatalog` 只导出五个阶段 4 schema domain 名与已发布 skill/profession/item/trait/equipment pack/binding/gear-set/recipe/Texture2D asset ID 列表，不导出 `res://` 或 `.tres`。候选 items、traits、equipment abilities、gear sets、recipes 依次通过 strict schema、domain validator、与 process snapshot 合并后的 cross-domain contract、真实 `EquipmentClosureGenerationBattleSimGate`；cross-domain 层复用正式 item-trait、skill-book 与 gear-set business validator，并保留字段 JSON pointer。BattleSim 以 immutable combined definition 覆盖 provider，默认最多按 ordinal 抽 8 件候选装备、12 个固定 seed，逐件与同类型正式基线比较完成样本、胜率差和每局伤害比；不会重发布 snapshot。该模拟属于 opt-in generation gate，不进入 routine regression。
- BattleSim 文件输出边界：`BattleSimRunner` 只编排正式报告生成并在成功后公布路径，`BattleSimReportFileWriter` 是正式 report、trace 与 trace summary 的写盘 owner；它为每批输出分配同秒不冲突的唯一名称，检查打开、逐次写入与 flush 结果，失败时恢复报告输出状态并清理本批次残缺文件。专项 analysis/benchmark 的 main、trace 与 profile 产物统一委托 `BattleSimAnalysisArtifactFileWriter` 复用同一个 checked `GodotBattleSimOutputFileSink`，再由 plain typed completion status 裁决退出码；任一必需产物失败优先返回 `1`，批次未完成但产物完整返回 `2`。
- 跨表校验边界：敌方内容需要 skill/item catalog 时只消费加载边界已经投影好的 `SkillDefinition` / `ItemDefinition` 索引。AI brain/action import 与 definition 校验负责不随单位等级变化的 action kind、target route、selection mode 与 cast-option 形状契约；template import/definition 边界再以 `skill_ids` / `skill_level_map` 对实际会使用的 action-skill 对执行等级校验。unit effect 可执行集合由内容定义层的 `scripts/systems/content/skills/BattleUnitSkillDefinitionExecutionRules.cs` 唯一声明，内容校验与正式 orchestrator 共享该谓词，避免两套 allow-list 漂移。
- 敌方技能等级生成边界：模板显式 `skill_level_map` 仍表示固定等级；`generated_core_skill_count` 声明需要从非基础、可升级技能中随机达到核心等级的数量。`EncounterRosterBuilder` 在构建 `BattleUnitState` 时把 battle seed、模板 id 与单位序号交给通用 `EnemySkillLevelGenerationService`，服务按每项技能自己的 `non_core_max_level/max_level` 生成等级，只把确定性随机结果写入该单位的 known-skill level state，不按具体敌人 id 分支，也不回写 authored Resource/immutable definition。相同 battle seed 必须可复现，不同 seed 或同场不同单位可形成不同组合；生成后的技能等级随既有 unit snapshot/save 路径持久化，AI、preview 与执行只读取冻结后的单位状态。
- 敌方认知与贴图边界：每个 template JSON 必须显式声明封闭 `cognition_kind` 并投影为 `EnemyTemplateDefinition.CognitionKind`，`EncounterRosterBuilder` 再写入单位基础认知；不能按 INT、creature tag、AI brain 或模板名称推断。非空 `battle_sprite_asset_id` 必须在 engine asset catalog 登记为 `Texture2D`，沿 template Definition、roster builder、`BattleUnitState`、canonical/detached/mutation projection、render snapshot 到 battle board 始终传递 ID，运行时状态不保存 `res://` 路径。召唤动作同样必须显式声明召唤单位基础认知。当前正式内容以亡灵躯壳为 `mindless`、普通野兽与元素生物为 `instinctive`、能理解语义和意图的敌人为 `sapient`；具体模板仍逐项 author，不由分类规则自动继承。
- 适合：新敌人、敌方技能表、AI 状态与动作、roster 内容、BattleSim profile/scenario/unit authoring。
- 邻接单元：CU-02、CU-10、CU-15、CU-16、CU-17、CU-18。

### CU-21 Headless runtime、文本命令与快照渲染

- 文件：
  - `scripts/systems/game_runtime/headless/*.cs`
  - `scripts/systems/game_runtime/headless/GameTextSnapshotRenderer.cs`
  - `tests/text_runtime/commands/run_contingency_text_commands_regression.cs`
  - `tests/text_runtime/commands/run_*.cs`
  - `tests/text_runtime/headless/run_*.cs`
  - `tests/text_runtime/tools/run_*.cs`
  - `tests/text_runtime/README.md`
- 负责：无 UI session、文本命令、expect 断言、文本/结构化快照。
- 边界：`HeadlessGameTestSession` 持有 typed `GameSession` / plain C# `GameRuntimeFacade`，并作为顶层 Runtime participant 登记到 `ApplicationLifetimeCoordinator`；shutdown 时先卸载 world/runtime graph，只对通过 `BindOwnedGameSessionForTests(...)` 显式注入的 test-owned session 执行 `GameSession.Dispose()`，canonical autoload session 由 coordinator 的 Session 阶段关闭。headless C# runner 与其他回归一样通过共享 `LifecycleTestSceneTree` / `TestExitCoordinator` 委托同一 application shutdown pipeline，外层进程结果再由 CU-19 lifecycle correctness profile 判定，headless session 不自行执行 GC、retry 或 post-exit 日志过滤。session/runtime 的结构化 snapshot 保持递归 plain C# graph，`GameTextSnapshotRenderer` 直接读取 plain facts；`GameTextCommandResult` 也只保存 managed snapshot/assertion facts，`SnapshotTyped` 与 `AssertionFactsTyped` 每次都返回隔离的 deep copy。只有需要 Godot collection 的同步测试/API 边界才创建整根 projection lease，并由同一 lease 递归拥有 nested collection。`GameTextCommandRunner` 的核心命令直接走 typed `GameRuntimeFacade` gateway；battle snapshot 的 contingency surface 包括 `battle.contingency` sidecar snapshot、unit overlay 的 contingency 字段与 `battle.report_entries` 结构化条目，objective surface 由 `battle.objective` 输出 mode、Boss target、必需队员、出口、节点、占领区/双方分数与当前进度；套装 surface 由 party 成员 `gear_sets` 字段与 `battle.hud.gear_set_summaries` 输出 typed 件数/阈值激活/granted action 剩余次数与 disabled reason（同一 `GearSetGrantedActionProjection`，battle 侧读 battle-local 装备视图）。
- 适合：headless 指令域、snapshot schema、REPL/脚本回归、agent 自动化入口。
- 邻接单元：CU-02、CU-06、CU-10、CU-15、CU-16、CU-19、CU-20。

## 推荐装载组合

### 只改开始菜单、预设、显示设置

- 必带：CU-01、CU-02
- 按需补：CU-03、CU-14

### 只改世界生成、设施服务、起始遭遇

- 必带：CU-03、CU-04
- 按需补：CU-02、CU-05、CU-06、CU-20、CU-21

### 只改 world / battle runtime 接线、窗口互斥、场景同步

- 必带：CU-06
- 按需补：CU-07、CU-08、CU-09、CU-15、CU-18、CU-21

### 只改大地图迷雾、选中、渲染

- 必带：CU-05、CU-06、CU-07
- 按需补：CU-04

### 只改据点服务、人物信息、服务反馈

- 必带：CU-06、CU-08
- 按需补：CU-04、CU-12、CU-14

### 只改队伍编成、转职或角色奖励弹窗

- 必带：CU-06、CU-09、CU-11
- 按需补：CU-10、CU-12、CU-14

### 只改共享背包、物品内容、装备基础流转、仓库窗口

- 必带：CU-10、CU-11、CU-19
- 按需补：CU-02、CU-06、CU-09、CU-12、CU-21

### 只改世界唯一装备池、商店刷新或随机掉落转移

- 必带：CU-02、CU-06、CU-10、CU-19
- 实现必读：`docs/design/progression/equipment_sets.md` 的“凤凰唯一获取链”与 CU-02 的 Unique World Equipment Pool read set
- 按需补：CU-08（商店展示）、CU-15（战利品提交）、CU-21（headless runtime）

### 只做装备耐久、装备实例化前置或战斗内装备损坏

- 必带：CU-10、CU-11、CU-12、CU-15、CU-16、CU-19
- 按需补：CU-06、CU-21

### 只改装备能力框架、内容 ABI、validator、战斗投影或装备授予技能

- 必带：CU-10、CU-13、CU-15、CU-16、CU-19
- 实现必读：`docs/design/battle/equipment_ability_runtime.md`、`docs/design/battle/skill_runtime.md`
- 法术装备修正与同次施法选用还需读取 `BattleEquipmentSpellRules`、`BattleEquipmentSpellCast`、`IBattleEquipmentSpellQuery` 和 `BattleEquipmentSpellOptionRules`；它们把来源投影连接到提交快照、规则查询、HUD/AI 选择与持续伤害来源快照。具体内容例见 `docs/design/progression/flame_mage_set.md`。
- 装备临时法术还需读取 `EquipmentTemporarySkillProfileDefinition`、`BattleTemporarySkillState`、`BattleState.TemporarySkillModes`、`BattleTemporarySkillRules`、`BattleTemporarySkillObservationRules` 与 `BattleSkillAvailabilityService`：个人观察在根命令及反应完整结束后记录；战斗模式 owner 冻结日／战资格和真实实例占用，免费签页通过独立命令创建一发访问权限，pending cast 独立持有 `BattleTemporarySkillCastOrigin`。预习独立费用选项由 `BattlePreparedSpellRules` 连接正常算价与提交，百分比资源恢复由 `EquipmentGrantedResourceRecoveryDefinition` 共用执行／预览计算；`SkillProgressionEligibility` 将临时来源的无成长资格带入状态贡献。v2「未完之书」内容、完整目录与验证边界见 `docs/design/inventory/eternal_apprentice_set.md`。
- 百分比与意志组合治疗、有限净化和死亡目标复起还需读取 `BattleHealingRules`、`BattleRevivalRules`、`BattleSkillPreviewService.Healing` 与 `BattleCastingTimeService.CancelForDeath`；定义、执行、预览和 AI 共用选择与恢复规则。圣光使者内容及独立日用量见 `docs/design/progression/lightbringer_set.md`。
- 按需补：CU-06、CU-11、CU-12、CU-18、CU-20、CU-21

### 只改角色成长、成就、奖励归并

- 必带：CU-11、CU-12、CU-13、CU-14
- 按需补：CU-09、CU-15、CU-19

### 只改敌方模板、敌方技能表、AI brain/action 或 roster 内容

- 必带：CU-20、CU-02
- AI action、transition、score 或 evaluator 必补：CU-16
- 按需补：CU-10（item/weapon 投影）、CU-15（battle 接线）、CU-17（roster/growth）、CU-18（展示）、CU-19（回归）

### 只改 BattleSim profile、scenario/unit definition、override 或 simulation content provider

- 必带：CU-02、CU-16、CU-20
- 实现必读：`docs/design/battle/balance_simulation.md`
- 按需补：CU-15、CU-17、CU-19

### 只改战斗规则、伤害、AI、terrain effect

- 必带：CU-15、CU-16
- 排查战斗脑在攻击、恢复与接敌之间的选择时，先读 `BattleAiDecisionEngine` 和[跨动作排序](battle/balance_simulation.md#候选动作比较顺序)，再顺着对应的伤害、走位或恢复策略核对正式预览。
- AI definition/evaluator 改动必补：CU-20；若触及 process snapshot 或 BattleSim profile，再补 CU-02
- 按需补：CU-13、CU-17、CU-18、CU-19

### 只改战斗地形、props、battle build

- 必带：CU-17、CU-18、CU-19
- 按需补：CU-15、CU-20

### 只改 battle HUD、棋盘、TileMap、相机

- 必带：CU-18、CU-19
- 按需补：CU-15、CU-16、CU-17

### 只改 save payload、party schema、reward queue

- 必带：CU-02、CU-11
- 按需补：CU-10、CU-12

### 只改 headless 文本命令、快照、REPL 或脚本化回归

- 必带：CU-21、CU-19
- 按需补：CU-06，以及对应业务单元

### 只改正式启动、跨场景 UI 或 user data E2E

- 必带：CU-01、CU-02、CU-06、CU-19
- E2E 必读：`project.godot`、`tests/e2e/README.md`、`tests/e2e/shared/*`、`tests/run_e2e_suite.py`
- 按需补：被覆盖用户旅程对应的业务单元；battle 入口补 CU-15、CU-17、CU-18

### 只改 GodotSharp 生命周期、内容 owner、projection lease 或退出屏障

- 必带：CU-02、CU-19
- 实现必读：`docs/design/platform/godotsharp_lifecycle.md`
- 启动必读：`project.godot`
- 退出/量测必读：`tests/shared/LifecycleTestSceneTree.cs`、`tests/shared/TestExitCoordinator.cs`、`tests/shared/LifecycleMeasurementBarrier.cs`
- 验收必读：`tests/runtime/validation/run_runtime_lifecycle_*.cs`、`tests/runtime/lifecycle/*.cs`、`tests/run_regression_suite.py`、`tests/tooling/test_run_regression_suite.py`、`.github/workflows/ci.yml`
- 按需补：CU-06、CU-15、CU-16、CU-18、CU-20、CU-21；涉及敌方/AI/BattleSim 内容快照时同时读取 CU-16 与 CU-20

## 不推荐的切法

- 不要把这份文档写成实现迁移备忘录。
- 不要在单元描述里记录具体 typed 改造状态、字段级约束或 API 细节。
- 不要在这里维护具体回归脚本名单；测试入口留给对应 `tests/` 目录和 README。
- 不要把单个运行时 helper 当成独立架构层；优先按系统边界读图。
- 不要一次性装载 CU-02、CU-06、CU-12、CU-15、CU-18，除非任务确实跨越存档、世界、角色、战斗和展示整条链。
