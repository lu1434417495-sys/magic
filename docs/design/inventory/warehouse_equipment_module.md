# 仓库与装备模块可重建规格说明

> 状态：`Current / Implemented`
> 核对日期：`2026-08-19`

更新日期：`2026-06-17`

## 目标与边界

本文描述队伍共享仓库、物品定义、装备实例、装备/卸装、物品使用、商店/战利品接入的可重建规格。覆盖 `PartyWarehouseService`、`PartyEquipmentService`、`PartyItemUseService`、`GameRuntimeWarehouseHandler`、`GameRuntimePartyCommandHandler` 与仓库 UI 的正式契约。

## 模块拓扑

```text
GameContentCatalog.GetItemDefsTyped / GetSkillDefinitionsTyped
  -> PartyWarehouseService(WarehouseState + ItemDefinition + equipment id allocator)
  -> PartyEquipmentService(PartyState + EquipmentState + Warehouse)
  -> PartyItemUseService(PartyState + ItemDefinition + SkillDefinition + CharacterManagement)
GameRuntimeWarehouseHandler -> PartyWarehouseWindow
GameRuntimePartyCommandHandler -> IGameRuntimePartyCommandPort -> PartyManagementWindow
GameRuntimeBattleLootCommitService -> IGameRuntimeBattleLootCommitPort -> facade-owned warehouse/session/drop capabilities
Warehouse mutations -> facade party staging -> GameSession pending dirty -> canonical flush
Other facade-owned semantic mutations -> existing runtime transaction / party persistence owner
```

仓库真实状态在 `PartyState.warehouse` 与成员 `EquipmentState`；窗口只展示 handler 构建的数据。正式内容读取必须用 typed item/skill catalog，不恢复 string-key fallback。

## 静态内容契约

正式 item authoring 位于 `data/configs/json/items/` 的 family documents。`ItemContentJsonAuthoringDomain` 通过 strict DTO、plain `ItemImportModel`、domain validator 与 `ItemDefinitionProjector` 生成 133 个 immutable `ItemDefinition`；旧 item template 已在转换时完全展开，production 不再执行 template merge。装备类物品必须能创建 `EquipmentInstanceState`，非装备类只以 stack 数量存在。

`ItemPriceRules` 是物品价格 basis-point 缩放的唯一规则 owner。价格与倍率先归一化为非负值，乘法与 half-up 舍入全部使用 `long`；若结果超出公开 `int` 价格接口的表达范围则饱和到 `int.MaxValue`，不得回绕为负数。正式运行时 `ItemDefinition` 只委托该规则，不维护第二套公式。

正式 recipe JSON 经 `RecipeContentJsonAuthoringDomain` 投影为 `RecipeDefinition`；`ContentSnapshotBuilder` 通过 `RecipeContentRegistry.Setup(itemDefinitions)` 显式提供 item catalog 并校验输入/输出 ID。forge 服务调用 warehouse batch 预览/提交时 entry 必须是 `{ item_id = StringName, quantity = int }` 等正式字典，不用裸 Variant item id。

item、weapon profile/dice、trait-roll group 与 equipment requirement 的 authoring Resource、TRES adapter/converter、`MergeWithTemplate` 和 Resource→Definition 兼容桥均已删除；session/runtime/UI 只持有 Definition。

## 运行时状态

- `WarehouseState`：存 stack entries 与 equipment instances；容量/堆叠规则由 service 解释。
- `WarehouseStackState`：`item_id` + `quantity`。
- `EquipmentInstanceState`：实例 id、item id、rarity、durability、rolled affixes/weapon data 等；装备实例必须有唯一 id。
- `EquipmentState`：成员各装备槽位到 equipment instance 的引用。

装备实例 id 由 `GameSession.AllocateEquipmentInstanceId` 分配。正式 runtime 的仓库、装备、战利品和据点入口统一通过 facade 的分配桥，以 runtime/session 两侧较新的序号为下界，并将新序号同步到 runtime root；后续完整保存不能把序号覆回旧值。据点不再为读取一个序号复制 session 全世界。预览仍使用独立的预览分配路径。

## 仓库服务行为

`PartyWarehouseService.Setup(partyState, itemDefs, equipmentInstanceIdAllocator)` 后才能操作。核心行为：

- `AddItemTyped(itemId, quantity)`：非装备按 stack 叠加；装备 item 应创建 equipment instance 并加入实例表；数量 <= 0 失败。
- `RemoveItemTyped(itemId, quantity)`：只对可堆叠/普通物品扣数量，数量不足失败。
- `RemoveEquipmentInstanceTyped(itemId, instanceId)`：装备必须按 instance id 删除，避免删错同名装备。
- discard one/all：handler 根据 item 是否装备选择 stack remove 或 instance remove。
- batch preview/commit：先完整校验容量、数量、item id，再一次性提交；失败不应部分写入。

所有结果应是 typed result，handler 只负责转 status/window refresh。

## 装备服务行为

`PartyEquipmentService` 负责装备/卸装：

1. 校验 member id、item id、instance id、item def、装备类型和目标槽位。
2. 校验职业/属性/等级/标签需求。
3. 装备时从 warehouse 移除实例并写入成员 `EquipmentState`；如果目标槽已有装备，先卸回仓库或按服务规则交换。
4. 卸装时从成员槽位移除并加入 warehouse。
5. 成功后重算角色属性、武器投影和 UI summary；失败不改状态。

`EquipmentRules` 拥有装备槽位和 equipment type 映射；不要在 UI 或 handler 复制合法槽位 HashSet。

### 装备需求的属性真相

属性门槛不得直接读取 `UnitBaseAttributes`。`PartyEquipmentService.Setup(...)` 由角色管理层注入 `GetMemberAttributeSnapshotForEquipmentView(memberId, equipmentView)`，装备预览以该入口得到稳定有效属性快照：基础属性、身份/年龄/血脉/升华、职业与技能、永久奖励、角色 trait，以及仍然保留的装备 modifier/trait 都参与计算；战斗临时 status/effect 不参与。

需求计算使用候选装备写入前的 detached 装备视图：复制成员当前 `EquipmentState`，按候选最终占用槽位整项移除会被替换的装备，再构建快照。候选装备本身不写入该视图，不能用自己的 modifier 反向满足自己的门槛；不冲突的现有装备仍保留并可以贡献属性。`EquipItemTyped(...)` 必须复用 `PreviewEquipTyped(...)` 的结果，保证 preview/commit 一致。存在属性需求但未接入稳定快照 provider 时失败关闭，不允许退回基础属性近似值。

## 物品使用

`PartyItemUseService` 通过 typed `PartyItemUseOptions` / `PartyItemUseResult` 接入：

- 消耗品可恢复资源、添加状态、推进任务或触发角色成长。
- 技能书使用需要 item def 映射 skill id，并通过 `CharacterManagementModule.LearnSkillOptionsData` 学习技能。
- 心印秘卷通过 `granted_practice_affix_id` 指向世界秘传词条。角色学习网关核对存活状态并写入感悟库。重复领悟会恢复原仓库状态，队伍暂存失败会同时回滚感悟和消耗。
- 使用成功后扣除 warehouse 物品并刷新正式 `_render_from_runtime()`。
- 使用失败不得扣物品。

## UI / runtime handler

`GameRuntimeWarehouseHandler`：打开仓库、提交 discard/use/add typed intent、解释 typed mutation result、构建 window data，并按 entry label 区分“据点服务/队伍管理”。它只弱借 `IGameRuntimeWarehousePort`，不读取 `PartyState`、仓库/物品使用 service、`GameSession`、world context 或内容 catalog。port 返回 detached `WarehouseCommandContextSnapshot` / `WarehouseWindowSnapshot`，window snapshot 已包含最终成员、容量、inventory scalar facts、trait detail 文本和技能显示名；handler 只在同步 UI/plain 输出边界生成原 payload。`PartyWarehouseWindow` 不直接修改 party state。

仓库 mutation 的事务 owner 在 `GameRuntimeFacade.WarehousePort`。加入、使用和丢弃统一复用 `RuntimeTransactionRollbackState`：mutation 前按 scope 捕获 typed runtime 状态，同时捕获 session 自有的 `RuntimeStagingCheckpoint`。丢弃、技能书使用与普通堆叠加入捕获 party；装备加入还捕获 runtime world，以恢复实例分配序号。selected member 由仓库事务外壳保存。成功后仍只调用 `StagePartyStateInternal()`，不立即写盘。

stage 失败时，公共回滚分别恢复 runtime mutation 与 session 暂存基线；不会把 session 中较旧的世界覆盖到未声明改变的 runtime 世界。session 检查点保存世界/metadata 顶层私有快照、坐标和保存 bookkeeping，依赖 session 嵌套 plain 图按整体替换的所有权约束，避免完整世界的 plain/Godot 往返。替换 party 时退休旧图，随后统一重绑 canonical party 与服务；保存锁、dirty scopes、错误和 post-decode 标记保留。技能学习成功但扣书失败同样回滚。handler 不持有 rollback snapshot，也不能单独调用 service 后再决定是否 stage；窗口开关的既有顺序保持。

`GameRuntimePartyCommandHandler`：队伍编成、选择成员、装备与卸装。它只弱借 `IGameRuntimePartyCommandPort`，查询使用 detached `PartyCommandSnapshot`，mutation 由 facade 的语义 port 执行；handler 不拥有仓库入口。队伍管理中的“仓库”动作仍走 `WorldMapSystem -> WorldMapRuntimeProxy -> GameRuntimeFacade.CommandOpenPartyWarehouseTyped() -> GameRuntimeWarehouseHandler`。装备错误消息由 detached `PartyEquipmentCommandResult` 解释，不从 UI payload 推断。

## 事务与持久化

仓库、装备、物品使用成功后必须沿各自 facade/handler 的既有事务边界同步 canonical state：

1. 更新 `PartyState` 内存对象。
2. 由 facade owner 同步 character management 或重算成员摘要。
3. 仓库直接加入、丢弃和技能书使用由 `IGameRuntimeWarehousePort` 的 facade 实现调用 `StagePartyStateInternal()`，把当前 `PartyState` 交给 `GameSession.SetPartyState(...)` 并标记 `party_state` pending dirty；这些普通运行态命令不调用 `CommitRuntimeState(...)`，也不自行建立磁盘保存点。
4. 返回标题、runtime dispose、主动保存或世界卸载等 canonical flush 时机负责同步全部 canonical owner 并写入完整存档。
5. 其他明确要求立即提交的语义 mutation 继续进入既有 runtime transaction / party persistence owner。
6. 刷新仓库/队伍窗口。

队长/编成 mutation 在 party port 内同步 canonical party 并持久化；装备/卸装把 service mutation 与持久化封装成单一 port 操作。装备 mutation 成功而持久化失败时不回滚内存状态，typed command 仍保持成功结果，并在 status 中明确追加“队伍状态持久化失败”。仓库 discard/use/add 仍保留 mutation snapshot，只在 session staging 失败、无法维持 canonical party owner 一致时回滚；磁盘 I/O 不再参与这些仓库命令的成功判定。

战斗战利品提交不复用普通仓库命令的 stage transaction。`GameRuntimeBattleLootCommitService` 经 `IGameRuntimeBattleLootCommitPort` 操作同一个 warehouse owner：每条掉落建立 opaque checkpoint，用于丢弃无定义或 payload 不合法的单条奖励；整批另有 checkpoint，在装备随机服务不可用这类致命错误时恢复此前全部掉落与 fate flags。service 不持有 `PartyState`、仓库/session/drop service 或 item catalog；战斗终局随后统一执行 party/world staging 与 canonical flush，任一步失败仍由外围 battle finalization transaction 完整回滚。

### 战后战利品结算

战斗掉落不再在战斗结算时直接入库，而是先交给玩家确认：

1. **暂存。** `GameRuntimeBattleLootCommitService` 的掉落规则保持不变，包括合并、致命与非致命判定、灾厄碎片章节上限、唯一池取用与回滚检查点。facade 的 `IGameRuntimeBattleLootCommitPort` 把写入目标改为 `PartyWarehouseService.SetupUnboundedStaging(...)` 建立的暂存仓库。这个暂存仓库不受容量限制，并复用同一套分配器、词条服务和唯一装备失败关闭规则，因此随机装备在此时就生成稳定 ID、品质、耐久与词条，世界唯一原实例也在此时从唯一池取出。
2. **阵亡回收。** `BattleRuntimeModule.EndBattle` 对非存活的持久队员调用 `IBattleRuntimeCharacterGateway.CommitBattleDeathTyped(...)`。`CharacterBattleWritebackService` 按 `EquipmentRules` 槽位顺序取下全部装备，经 typed `BattleDeathCommitResult` 与 `BattleEndResult.DeathCommitResults` 交回 facade，不再入库。`CharacterManagementModule` 显式实现的无返回值 `CommitBattleDeath` 会直接抛出异常，防止这些装备被静默丢弃。
3. **生成待领取批次。** facade 的 `StagePendingBattleLoot(...)` 把暂存的堆叠、装备实例和阵亡遗物整理为 `PartyState.PendingBattleLoot`（`PendingBattleLootState`），随战后队伍状态一起持久化。待领取批次在 SaveVersion 30 引入。每场胜利都会生成批次，即使没有物品；非胜利只在有阵亡遗物时生成。存在批次时，`BeginBattleStart` 拒绝开始新的战斗。待领取的装备实例计入存档实例 ID 唯一性校验与 session 分配器去重。
4. **结算窗口。** `RuntimeModalKind.BattleLoot`（`battle_loot`）的优先级高于晋升与角色奖励，读档后同样会先弹出。该窗口不可直接关闭；窗口打开期间，换装也被阻止。`BattleLootSettlementWindow` 只持有本次勾选状态：玩家勾选要拿取的待领取条目，以及要丢弃的仓库物品（装备按实例丢弃，堆叠按物品丢弃全部数量，与仓库窗口语义一致）。容量预览来自 `BattleLootSettlementService.Preview(...)`，它在不受容量限制的副本上模拟“先丢弃、再按待领取顺序入库”，得到确认后的精确占用。默认选择按待领取顺序贪心装满剩余空位。
5. **确认。** `CommandConfirmBattleLootTyped(...)` 先要求预览不超容，再在 party 与 world 的 `RuntimeTransaction` 中执行 `BattleLootSettlementService.Apply(...)`：装备保留原实例 ID，堆叠自动合并。未拿取的世界唯一原实例经 `TryReturnUniqueWorldEquipmentLoot` 退回隐藏储备池，其余放弃。之后清空批次并提交；提交失败时整体回滚，批次保留，可以重新确认。headless 可用 `loot confirm [take=...] [discard=...]`，快照中对应 `battle_loot` 段。

## 回归入口

```bash
godot --headless -s res://tests/world_map/schema/run_world_map_low_level_defensive_regression.cs
godot --headless -s res://tests/world_map/runtime/run_world_map_runtime_proxy_regression.cs
godot --headless -s res://tests/world_map/runtime/run_game_runtime_party_command_handler_regression.cs
godot --headless -s res://tests/world_map/ui/run_party_management_window_regression.cs
godot --headless -s res://tests/equipment/run_party_equipment_regression.cs
godot --headless -s res://tests/runtime/facade/run_battle_death_salvage_capacity_regression.cs
godot --headless -s res://tests/runtime/facade/run_battle_loot_settlement_regression.cs
```

## 安全约束

- 不恢复 GDictionary setup string-key fallback。
- 不用裸 item id Variant 作为 batch entry。
- 不在 UI 里改 warehouse/equipment state。
- 不绕过 equipment instance id allocator。

## 实现级补充：ItemDefinition 判定

消费 `ItemDefinition` 时必须使用 typed helper，而不是让调用方猜字段：

- `IsEquipment()`：由 item category / equipment type 判定。
- `GetStackLimit()`：非装备可堆叠，装备通常 stack limit = 1 且进入 equipment instance 表。
- `GetEquipmentType()`：返回 enum/typed equipment type。
- `GetUseKind()`：消耗品、技能书、材料、不可使用。
- `GetWeaponProfile()`：武器类装备投影为 battle weapon projection。

item id 一律用 `StringName` 正式 key。display name 只用于 UI，不用于业务匹配。

## 实现级补充：WarehouseState 不变量

- stack quantity 永远 > 0；扣到 0 时移除 stack entry。
- equipment instance id 全局唯一；同一个 instance 不能同时在 warehouse 和成员装备槽。
- warehouse 中装备 instance 的 `item_id` 必须存在且 item def 是 equipment。
- stack item 不允许出现在 equipment instance 表。
- capacity 若启用，应按 stack entry 和 equipment instance 分别计数；preview 必须先检查容量。

## 实现级补充：Add / Remove 事务

### AddItemTyped

1. 校验 item id 非空、item def 存在、quantity > 0。
2. 若 item 是装备：循环 quantity 次分配 equipment instance id，创建 `EquipmentInstanceState`，加入 warehouse instance 表。
3. 若 item 非装备：按 stack limit 拆分/合并数量。
4. 任一装备 instance 分配失败时整个 add 失败，不应部分添加。

### RemoveItemTyped

1. 仅用于非装备 stack。
2. 校验数量充足。
3. 从最合适 stack 扣减；扣到 0 删除。
4. 返回 removed summary，供 UI/log 使用。

### RemoveEquipmentInstanceTyped

1. 校验 instance id 非空。
2. 查 instance；校验 item id 匹配（如果调用方传了 item id）。
3. 删除 instance 并返回 removed equipment snapshot。
4. 找不到 instance 时 failure，不删除其他同名装备。

## 实现级补充：batch swap

Batch swap 用于 forge、商店、任务提交等“扣多个输入、给多个输出”的事务：

- Preview 阶段构建 normalized entries：`item_id: StringName`、`quantity:int`、可选 `instance_id:StringName`。
- Preview 必须验证所有输入数量、所有输出 item def、装备实例容量和 allocator 可用性。
- Commit 必须基于 preview 结果执行；不要在 commit 重新解释 UI payload。
- 任一输入/输出失败则整体失败，不能先扣材料后失败。

## 实现级补充：装备槽位

`EquipmentRules` 拥有：

- equipment type -> allowed slots。
- main hand/off hand/two hand 冲突。
- armor/accessory 多槽规则。
- occupied slot 列表，用于 battle-local change equipment preview。

装备时如果装备占多个槽，必须一次性占用；卸装也必须释放所有占用槽。双手武器应阻止 offhand 同时装备，或按规则自动卸下冲突装备并回仓库。

## 实现级补充：属性/战斗投影

装备改变后必须让 CharacterManagement/AttributeService 重新计算：

- attribute snapshot。
- weapon projection / weapon dice。
- armor / resistance / tags。
- battle unit factory 使用的 equipment view。

不要让 battle runtime 直接读取 warehouse state 推断装备；battle 只接收角色管理层给出的装备/武器投影。

## 实现级补充：物品使用结果

`PartyItemUseResult` 应表达：成功/失败、消耗数量、目标 member、learned skill、resource delta、quest/achievement events、message。使用技能书时：

1. item def 解析 skill id。
2. member 存在且可学习。
3. 如需替换 practice/skill slot，必须由 typed options 明确确认。
4. 成功后扣物品、写 UnitProgress、刷新窗口。

## 实现级补充：UI payload

仓库窗口 entry 建议字段：`item_id`、`display_name`、`quantity`、`is_equipment`、`instance_id`、`rarity`、`durability`、`equipped_by`、`can_use`、`can_discard`。按钮回传必须带 item id 和 instance id（装备必带），不能只回传列表 index。

## 实现级补充：回归映射

| 行为 | 回归 |
|---|---|
| strict typed warehouse/equipment boundary | `run_world_map_low_level_defensive_regression.cs` |
| party command equip/unequip | `run_game_runtime_party_command_handler_regression.cs` |
| party UI projection | `run_party_management_window_regression.cs` |
| forge batch service | `run_settlement_forge_service_regression.cs` |

## 源码级重建清单：仓库/装备文件与 surface

以下清单用于弥补纯设计文档遗漏：重建时必须逐项恢复这些 owner 文件、公开/内部 typed surface 与职责边界；若实现拆文件，仍要保留等价 API 与行为。

### `scripts/systems/inventory/PartyWarehouseService.cs`

- `public partial class PartyWarehouseService : RefCounted`
- `internal sealed class WarehouseBatchItemEntry`
- `internal sealed class WarehouseBatchSwapResult`
- `internal Godot.Collections.Dictionary ToDictionary() =>`
- `public static WarehouseBatchSwapResult Success() => new(true, "", "", "");`
- `internal sealed class WarehouseAddItemResult`
- `internal Godot.Collections.Dictionary ToDictionary()`
- `internal sealed class WarehouseRemoveItemResult`
- `internal Godot.Collections.Dictionary ToDictionary()`
- `public WarehouseRemoveItemResult WithError(string errorCode) =>`
- `public void Setup(PartyState partyState) =>`
- `public int GetTotalCapacity()`
- `public int GetUsedSlots()`
- `public int GetFreeSlots() => Mathf.Max(GetTotalCapacity() - GetUsedSlots(), 0);`
- `public bool IsOverCapacity() => GetUsedSlots() > GetTotalCapacity();`
- `public int CountItem(StringName itemId)`
- `internal IReadOnlyList<WarehouseInventoryEntry> GetInventoryEntriesTyped()`
- `public ItemDefinition GetItemDef(StringName itemId)`
- `internal WarehouseAddItemResult PreviewAddItemTyped(StringName itemId, int quantity) =>`
- `internal WarehouseAddItemResult AddItemTyped(StringName itemId, int quantity) =>`
- `internal WarehouseRemoveItemResult RemoveItemTyped(StringName itemId, int quantity)`
- `public bool HasEquipmentInstance(StringName instanceId, StringName expectedItemId = default) =>`
- `public EquipmentInstanceState TakeEquipmentInstanceByItem(StringName itemId)`
- `public bool DepositEquipmentInstance(EquipmentInstanceState instance)`

### `scripts/systems/inventory/PartyEquipmentService.cs`

- `public class PartyEquipmentService`
- `internal sealed class EquipmentDisplacedEntry`
- `internal sealed class EquipmentEquipPreviewResult`
- `internal sealed class EquipmentActionResult`
- `internal sealed class EquipmentViewEntry`
- `public PartyEquipmentService()`
- `public void Dispose()`
- `public ItemDefinition GetItemDef(StringName itemId)`
- `public EquipmentState GetEquipmentState(StringName memberId)`
- `internal List<EquipmentViewEntry> GetEquippedEntriesTyped(StringName memberId)`
- `internal EquipmentActionResult EquipItemTyped(StringName memberId, StringName itemId) =>`
- `internal EquipmentActionResult UnequipItemTyped(StringName memberId, StringName slotId)`

### `scripts/systems/inventory/PartyItemUseService.cs`

- `public class PartyItemUseService`
- `internal sealed class PartyItemUseOptions`
- `public PartyItemUseOptions(bool confirmPracticeReplacement = false)`
- `public CharacterManagementModule.LearnSkillOptionsData ToLearnSkillOptions() =>`
- `internal sealed class PartyItemUseResult`
- `public static PartyItemUseResult Create(StringName itemId, StringName memberId) =>`
- `public PartyItemUseResult WithReason(string reason)`
- `public PartyItemUseResult WithSkill(StringName skillId)`
- `public PartyItemUseResult WithConfirmationRequired(PracticeSkillLearnStatus status)`
- `public PartyItemUseResult WithSuccess(int consumedQuantity)`
- `internal GDictionary ToDictionary() =>`
- `public void Dispose()`

### `scripts/systems/inventory/EquipmentDropService.cs`

- `public class EquipmentDropService`
- `public EquipmentDropService()`
- `public EquipmentDropService(RandomNumberGenerator rng)`
- `public void SetRngForTesting(RandomNumberGenerator rng)`
- `internal void SetRollRangeForTesting(Func<int, int, int> rollRange)`
- `public List<object> RollDrops(StringName dropTableId, int dropLuck)`
- `public int RollDropRarity(int dropLuck)`

### `scripts/player/warehouse/WarehouseState.cs`

- `public partial class WarehouseState : RefCounted`
- `public IReadOnlyList<WarehouseStackState> GetStacksTyped()`
- `public IReadOnlyList<WarehouseStackState> GetNonEmptyStacksTyped()`
- `public WarehouseStackState GetStackAt(int index)`
- `public void AddStack(WarehouseStackState stack)`
- `public bool RemoveStackAt(int index)`
- `public void ReplaceStacks(IEnumerable<WarehouseStackState> values)`
- `public IReadOnlyList<EquipmentInstanceState> GetEquipmentInstancesTyped()`
- `public IReadOnlyList<EquipmentInstanceState> GetNonEmptyEquipmentInstancesTyped()`
- `public EquipmentInstanceState GetEquipmentInstanceAt(int index)`
- `public void AddEquipmentInstance(EquipmentInstanceState instance)`
- `public EquipmentInstanceState RemoveEquipmentInstanceAt(int index)`
- `public void ReplaceEquipmentInstances(IEnumerable<EquipmentInstanceState> values)`
- `public WarehouseState DuplicateState()`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public static WarehouseState FromDictionary(Godot.Collections.Dictionary payload)`

### `scripts/player/warehouse/EquipmentInstanceState.cs`

- `public partial class EquipmentInstanceState : RefCounted`
- `public static EquipmentInstanceState CreateInstance(StringName pItemId, StringName pInstanceId)`
- `public static EquipmentInstanceState CreateTransientInstance(StringName pItemId)`
- `public static StringName FormatInstanceId(int serial) =>`
- `public static StringName FormatPreviewInstanceId(int serial) =>`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public EquipmentInstanceState DuplicateState()`
- `public static EquipmentInstanceState FromDictionary(Godot.Collections.Dictionary data) =>`
- `public static EquipmentInstanceState FromTransientLootDictionary(Godot.Collections.Dictionary data) =>`
- `public static bool IsValidRarity(int value) =>`

### `scripts/player/warehouse/ItemDefinition.cs`

- `public sealed class ItemDefinition`
- `public int GetEffectiveMaxStack()`
- `public int GetBasePrice()`
- `public int GetBuyPrice()`
- `public int GetBuyPrice(int price_basis_points)`
- `public int GetSellPrice()`
- `public int GetSellPrice(int price_basis_points)`
- `public List<StringName> GetTagsTyped() => NormalizeStringNameList(tags);`
- `public List<StringName> GetCraftingGroupsTyped() =>`
- `public List<StringName> GetQuestGroupsTyped() =>`
- `public StringName GetItemCategoryNormalized()`
- `public bool HasEquipmentCategory()`
- `public List<StringName> GetEquipmentSlotIdsTyped()`
- `public bool IsEquipment()`
- `public StringName GetEquipmentTypeIdNormalized()`
- `public bool HasValidEquipmentType()`
- `public bool IsWeapon()`
- `public int GetWeaponAttackRange()`
- `public StringName GetWeaponPhysicalDamageTag()`
- `internal WeaponPhysicalDamageTagKind GetWeaponPhysicalDamageTagKind()`
- `public bool IsArmor()`
- `public int GetMaxDexBonus()`
- `public bool IsAccessory()`
- `public bool IsSkillBook()`
- `public List<AttributeModifierDefinition> GetAttributeModifiersTyped()`
- `public List<StringName> GetFinalOccupiedSlotIdsTyped(StringName entry_slot_id)`
- `internal static ItemCategoryKind ToItemCategoryKind(StringName value)`
- `internal static ItemEquipmentTypeKind ToEquipmentTypeKind(StringName value)`
- `internal static WeaponPhysicalDamageTagKind ToWeaponPhysicalDamageTagKind(StringName value)`
- `internal static StringName ToStringName(ItemCategoryKind kind)`
- `internal static StringName ToStringName(ItemEquipmentTypeKind kind)`
- `internal static StringName ToStringName(WeaponPhysicalDamageTagKind kind)`

### `scripts/player/equipment/EquipmentRules.cs`

- `public static class EquipmentRules`
- `public static IReadOnlyList<StringName> GetAllSlotIdsTyped()`
- `public static bool IsValidSlot(StringName slot_id)`
- `public static string GetSlotLabel(StringName slot_id)`
- `internal static EquipmentSlotKind ToSlotKind(StringName value)`
- `internal static StringName ToStringName(EquipmentSlotKind kind)`

### `scripts/player/equipment/EquipmentState.cs`

- `public partial class EquipmentState : RefCounted`
- `public StringName GetEquippedItemId(StringName slot_id)`
- `public StringName GetEquippedInstanceId(StringName slot_id)`
- `public EquipmentInstanceState GetEquippedInstance(StringName slot_id)`
- `public EquipmentEntryState GetEntry(StringName entry_slot_id)`
- `public EquipmentEntryState GetEntryForSlot(StringName slot_id)`
- `public IReadOnlyList<StringName> GetOccupiedSlotIdsForEntryTyped(StringName entry_slot_id)`
- `public void ClearSlot(StringName slot_id)`
- `public void ClearEntrySlot(StringName entry_slot_id)`
- `public EquipmentInstanceState PopEquippedInstance(StringName entry_slot_id)`
- `public StringName GetEntrySlotForSlot(StringName slot_id) =>`
- `public IReadOnlyList<StringName> GetEntrySlotIdsTyped()`
- `public IReadOnlyList<StringName> GetFilledSlotIdsTyped()`
- `public int GetEquippedCount() => GetEntrySlotIdsTyped().Count;`
- `public EquipmentState DuplicateState()`
- `public Godot.Collections.Dictionary ToDictionary()`
- `public static EquipmentState FromDictionary(Godot.Collections.Dictionary data)`

### `scripts/systems/game_runtime/GameRuntimeWarehouseHandler.cs`

- `public sealed class GameRuntimeWarehouseHandler`
- `internal void Setup(IGameRuntimeWarehousePort port)`
- `public void Dispose()`
- `internal Dictionary GetWarehouseWindowData()`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandOpenPartyWarehouseTyped()`
- `public void OpenPartyWarehouseWindow(string entryLabel)`
- `public void OnPartyWarehouseWindowClosed()`

### `scripts/systems/game_runtime/IGameRuntimeWarehousePort.cs`

- `IGameRuntimeWarehousePort`：detached command/window query、modal open/close、status、add/discard/use typed mutation。
- `WarehouseWindowSnapshot`：容量、入口、默认目标、detached target member 与 inventory entry；不暴露 item definition、trait catalog 或 service。
- `WarehouseDiscardMutationResult` / `WarehouseUseMutationResult` / `WarehouseAddMutationResult`：以 typed failure kind 和显示 facts 表达 mutation/stage 结果，不向 handler 透传 service result。

### `scripts/systems/game_runtime/GameRuntimeFacade.WarehousePort.cs`

- 显式实现 `IGameRuntimeWarehousePort`，是仓库 command 的 query、mutation、stage 和 rollback capability owner。
- `WarehouseTransactionSnapshot` 为 facade-private；捕获 runtime、party、world 与 selected member，不能逃逸到 handler。
- window capture 在 facade 内读取 warehouse service 与 catalog，输出已脱离 owner 的 scalar snapshot。

### `scripts/systems/game_runtime/IGameRuntimePartyCommandPort.cs`

- `internal interface IGameRuntimePartyCommandQuery`
  - `PartyCommandSnapshot CapturePartyCommandSnapshot()`
  - `string GetMemberDisplayName(StringName memberId)`
  - `string GetItemDisplayName(StringName itemId)`
- `internal interface IGameRuntimePartyCommandMutationPort`
  - modal/selection：`OpenPartyManagement(...)`、`SelectPartyMember(...)`、`SetPartySelection(...)`
  - roster：`ApplyPartyLeaderChange(...)`、`ApplyPartyRosterChange(...)`
  - equipment transaction：`EquipPartyItemAndPersist(...)`、`UnequipPartyItemAndPersist(...)`
  - close/status：`ClosePartyManagementAndPresentPendingReward(...)`、`UpdatePartyStatus(...)`
- `internal interface IGameRuntimePartyCommandPort : IGameRuntimePartyCommandQuery, IGameRuntimePartyCommandMutationPort`
- `internal sealed class PartyCommandSnapshot`：复制 generation/party/battle/modal、存活主角、成员与 active/reserve 列表；只暴露 detached facts 和成员归属查询，不暴露 `PartyState`。
- `internal readonly struct PartyEquipmentCommandResult`：复制装备 mutation 的成员、槽位、物品、旧物品、显示文本与 `ErrorCode`，并用 `Error PersistenceError` 单独承载 mutation 成功后的持久化结果。

### `scripts/systems/game_runtime/GameRuntimePartyCommandHandler.cs`

- `public sealed class GameRuntimePartyCommandHandler`
- `internal void Setup(IGameRuntimePartyCommandPort port)`
- `public void Dispose()`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandOpenPartyTyped()`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandSelectPartyMemberTyped(StringName memberId)`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandSetPartyLeaderTyped(StringName memberId)`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandMoveMemberToActiveTyped(StringName memberId)`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandMoveMemberToReserveTyped(StringName memberId)`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandApplyPartyRosterTyped(Array<StringName> activeMemberIds, Array<StringName> reserveMemberIds)`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandPartyEquipItemTyped(...)`
- `internal GameRuntimeFacade.RuntimeCommandResult CommandPartyUnequipItemTyped(...)`
- `internal void OnPartyManagementWindowClosed()`

### `scripts/systems/game_runtime/GameRuntimeFacade.PartyCommandPort.cs`

- `public sealed partial class GameRuntimeFacade : IGameRuntimePartyCommandPort`
- query 采用显式接口实现并构建 detached `PartyCommandSnapshot`；显示名查询不交出 catalog/service owner。
- modal、selection、leader/roster、close/reward/status mutation 均由显式 `IGameRuntimePartyCommandMutationPort` 实现修改 facade-owned canonical state。
- `EquipPartyItemAndPersist(...)` / `UnequipPartyItemAndPersist(...)`：调用 `PartyEquipmentService`，成功后更新 selection、在持久化前捕获显示文本、调用 `PersistPartyStateInternal()`，最后返回 detached `PartyEquipmentCommandResult`。
- `private void ApplyPartyCommandStateToRuntime(string successMessage)`：leader/roster 成功后先把 canonical party 重新绑定到 character management，再持久化并更新状态。
- `private static PartyEquipmentCommandResult ToPartyEquipmentCommandResult(...)`：唯一的 service result -> command result 投影边界。
