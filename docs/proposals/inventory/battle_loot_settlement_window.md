# 战后战利品结算窗口

状态：用户已于 2026-10-17 确认产品决策，同日已实施（尚未提交）。当前行为见 `docs/design/inventory/warehouse_equipment_module.md` 的“战后战利品结算”一节，本文保留为设计依据。

实施与本文的差异：headless 命令为 `loot confirm` 与 `loot confirm take=<id,...> [discard=<item[:instance],...>]`；开战拦截不经过 `HandleBattleStartFailure`，否则会关闭结算窗口；未新增“全部放弃”按钮，取消勾选全部条目即可达到同样效果。

## 已确认的决策

1. 每场胜利结束后都弹出结算窗口。没有战利品时也显示总览，一键确认即可。
2. 窗口内允许丢弃共享仓库中已有的物品来腾出空位，丢弃语义与仓库窗口完全一致；不提供出售。
3. 战斗掉落与阵亡队员的遗留装备放在同一个列表里选择。
4. 待领取列表写入存档，读档后重新弹出窗口。SaveVersion 从 29 升到 30，旧存档按开发期惯例拒绝读取，不提供迁移。

由第 3 条推出的默认规则：非胜利结局（主角存活）如果产生了阵亡回收的装备，也会弹出窗口，否则这些装备没有地方可选。主角死亡进入 Game Over 时，不生成待领取列表。

## 当前行为

- 战斗结束后，`BattleSessionFacade.cs:700-701` 自动调用 `ResolveActiveBattleTyped()`。`FinalizeBattleResolution` 在一个事务里依次完成：本地视图回写、命运结算、战利品按掉落顺序直接入库（放不下的作为 overflow 放弃，唯一装备退回唯一池）、`EndBattle`（阵亡回收同样按溢出规则处理）、任务推进、存档和 flush。
- 玩家只能在大地图状态栏看到一行文字。`_last_battle_loot_snapshot` 只被 headless 快照读取，没有窗口，也没有对应的 `RuntimeModalKind`。

## 方案

### 数据：`PendingBattleLootState`

- 位于 player 层，作为 `PartyState.pending_battle_loot` 进入 Party 存档图。没有待领取时编码为空字典；存在时按严格字段集编码：`battle_label`、`entries`。
- 每个条目 `PendingBattleLootEntryState` 包含：`entry_id`（列表内唯一）、`origin_kind`（`battle_loot` 或 `death_salvage`）、`origin_id`（阵亡成员 id；战斗掉落为空）、`origin_label`、`item_id`、`quantity`、`equipment_instance`（装备条目必填，存完整实例；堆叠条目为空字典）。
- 装备条目一律是已具有稳定 `instance_id` 的完整实例。随机装备在战斗结算阶段就生成稳定 ID、品质、耐久和词条，玩家选择时看到的就是最终实例；世界唯一装备此时已从唯一池中取出。
- 待领取实例属于队伍持有的位置：存档实例 ID 唯一性校验（`PartyState._has_unique_equipment_instance_ids`）和 session 分配器去重（`GameSession.CollectPersistentEquipmentInstanceIds`）都把它计入。
- 同一时间最多存在一批。存在待领取列表时拒绝开始新的战斗。

### 第一阶段：战斗结算（事务边界不变）

- `GameRuntimeBattleLootCommitService` 的掉落规则（合并、致命与非致命判定、灾厄碎片章节上限、唯一池取用）保持不变，只是写入目标改为一个**没有容量上限的暂存仓库**：`PartyWarehouseService` 新增一个暂存视图，复用同一套铸造路径，包括分配器、词条服务和唯一装备失败关闭。这一阶段不会产生溢出。
- 阵亡回收不再入库。`CharacterBattleWritebackService` 只负责从阵亡成员身上取下装备，结果交给 facade，以 `death_salvage` 条目追加到待领取列表。F1 的容量约束移到确认阶段。
- facade 把暂存仓库与回收结果整理成 `PendingBattleLootState`，写入 `PartyState`，然后照常持久化和 flush。结算失败时整体回滚，待领取列表也随之回滚。
- 结算成功后，进入结算窗口（`RuntimeModalKind.BattleLoot`）。角色奖励窗口排在它之后。

### 第二阶段：结算窗口（世界侧命令）

- 确认命令 `CommandConfirmBattleLootTyped(takeEntryIds, discardRefs)` 在一个仓库事务快照内依次执行：
  1. 按仓库窗口的丢弃语义移除玩家勾选丢弃的仓库物品；
  2. 按待领取顺序把选中条目入库：装备走 `AddEquipmentInstanceTyped`，保留原 ID；堆叠走 `AddItemTyped`，自动合并；
  3. 任一项放不下，就恢复快照并返回失败，提示还缺几格，不做部分提交；
  4. 未选中的条目：世界唯一原实例退回唯一池的 reserve，其余销毁；
  5. 清空待领取列表，stage party 与 world，然后 flush。stage 失败时整体恢复。
- 窗口不可直接关闭，必须确认。读档时如果存在待领取列表，优先弹出结算窗口，再弹角色奖励。
- 默认选择：按条目顺序勾选，直到填满当前空位，结果等价于旧的“按序入库、放不下就放弃”。“一键确认”使用默认选择。

### 窗口

- 新增 `scenes/ui/battle_loot_settlement_window.tscn` 与 `scripts/ui/BattleLootSettlementWindow.cs`，继承 `ModalWindowShell`，遵循 `docs/design/ui/in_game_window_presentation.md` 的 Chronicle 样式。
- 布局：左列是待领取条目，可勾选拿取，并标注来源（战利品或某阵亡队员）；右列是共享仓库条目，可勾选丢弃；下方是详情（品质、耐久、词条）以及“确认后占用 / 容量”。按钮有“按顺序选满”和“确认”。超出容量时“确认”禁用，并给出提示。
- 运行时只提供 detached `BattleLootSettlementWindowData`；选择状态只保存在窗口里，确认时一次性提交。

### Headless 与快照

- 快照新增 `battle_loot` 段：可见性、条目、仓库条目、容量。
- 文本命令：`loot confirm`（默认选择）、`loot confirm take=<id,...> discard=<item_id[:instance_id],...>`。

## 受影响的回归

- 更新 `run_battle_death_salvage_capacity_regression`：阵亡装备进入待领取列表，确认后不超容，下一场战斗能完成结算。
- 更新战利品提交、掉落运气、灾厄掉落、各唯一装备获取回归：这些回归原本断言掉落直接进入仓库，改为先进入待领取列表、确认后入库，未选中的唯一装备回池。各唯一获取回归里写死的套装数量是既有失败，不在本次范围内。
- 新增 `run_battle_loot_settlement_regression`：默认选择、容量内拿取、丢弃腾位、超容拒绝且不部分提交、未选唯一装备回池、带待领取列表存档重载后重新弹窗、stage 失败回滚、存在待领取列表时拒绝开战。
- 原生窗口检查：用正式场景打开结算窗口并截图，确认布局、勾选和容量提示。

## 不在本次范围

- 直接装备到成员、出售、堆叠物品的部分数量拿取（堆叠条目只能整条拿取或放弃）。
