# 装备模块架构独立复审（Claude）

本文是对 [复审材料](2026-10-17_equipment_architecture_claude_review_packet.md) 的独立复审，对象包括原始报告和 Codex 核实结论。结论允许推翻任一方。本轮为只读审查，没有修改实现。

## 结论摘要

- 两份材料都漏掉了**阵亡成员装备回收**这条持久写入路径。它绕过仓库容量，可使下一场战斗的回写校验失败。这是本轮唯一沿正常输入可达、可能阻塞结算的故障链（P1，已由回归 `tests/runtime/facade/run_battle_death_salvage_capacity_regression.cs` 复现，并已按战利品溢出规则修复，见 F1）。
- C04 的争论双方都只说对了一半。Codex 正确指出，改为“非装备属性”会改变已写入测试的契约；但现行契约只在装备时检查一次，卸下提供属性的装备后从不复核，因此需求能否满足取决于操作顺序。当前生产内容中没有任何装备、套装或 trait 提供 strength，两种规则在现有内容上没有玩法差异。该问题应由产品层决定，不能把现状当作必须保持的正确规则。
- C07a 的结论应上调。随机词条的触发依赖服务装配顺序，而 `PartyEquipmentService.Setup` 会把共享仓库服务上的词条服务清空。商店、锻造和任务奖励铸造的装备因此不会抽词条，战斗掉落会抽。当前没有任何物品配置 `trait_roll_groups`，所以该缺口潜伏未发作。
- Codex 关于“同步刷新”的方向正确，但当前实现并非每次变更后立即刷新，而是每次攻击结束时刷新：耐久摧毁后，同一次攻击的命中后与受击反应仍读取旧投影。另外，`RefreshBattleUnit` 是第二条刷新路径，不包含来源失效清理。
- 收紧 getter 有一个前置约束：战斗耐久、usage 与持久计数目前就是通过泄露的 live getter 写入的。只读化必须同时提供 owner 范围内的 typed 变更入口，否则要么破坏这些写入，要么只换了一层外壳。

## 证据边界

| 项目 | 内容 |
| --- | --- |
| 审查对象 | 2026-10-17 当前磁盘工作区（`main` 7374e9b 加大量未提交改动）；`PartyMemberState.cs`、`BattleUnitFactory.cs`、`CharacterManagementModule.cs`、`CharacterTraitService.cs` 等在工作区处于修改状态，按当前磁盘内容审查 |
| 证据类型 | 生产源码调用链、生产 JSON 内容统计、测试源码断言位置 |
| 已执行 | F1 回归的复现与修复验证、facade 领域 sweep 与相关回归（见 F1）；其余 finding 均为静态证据 |
| 未执行 | 其他 Godot 回归、领域 sweep、原生实战 |
| 推断强度 | “静态链成立”表示每一环都有代码位置，但没有经过运行验证；“未证实”表示没有找到触发链，不代表安全 |

## Findings（按严重度排序）

### F1 [P1，正常输入可达（已复现、已修复）] 阵亡装备回收绕过容量，下一场战斗回写失败

调用链：

1. 结算顺序为：战斗本地视图回写并校验容量（`scripts/systems/game_runtime/GameRuntimeFacade.BattleResolution.cs:266`），然后提交战利品，超出容量的部分作为 overflow 丢弃（`:323`），最后执行 `EndBattle`（`:352`）。
2. `EndBattle` 对非存活单位调用 `CommitBattleDeath`（`scripts/systems/battle/runtime/BattleRuntimeModule.cs:1835`），进入 `CharacterBattleWritebackService.CommitDeath` 与 `SalvageMemberEquipment`（`scripts/systems/progression/CharacterBattleWritebackService.cs:174`、`:216`）。
3. 回收逐件调用 `DepositEquipmentInstance` 并忽略返回值（`:227`）。该方法完全不检查容量（`scripts/systems/inventory/PartyWarehouseService.cs:583-610`）。
4. 阵亡成员只会从编队中移除（`scripts/player/progression/PartyState.cs:147-156`），仍保留在 `member_states` 中，`storage_space` 也继续计入容量（`PartyWarehouseService.cs:136-150`），所以容量不变，而占用增加了 k 件。
5. 下一场战斗开始时，背包视图直接复制仓库（`BattleRuntimeModule.cs:820`）。结算回写按绝对值检查 `usedSlots > capacity`（`scripts/systems/game_runtime/GameRuntimeBattleWritebackService.cs:404-419`），不判断占用是否由本场战斗造成。如果本场没有消耗足够物品，回写返回 `battle_local_writeback_capacity_mismatch`，结算回滚并保留战斗上下文（`GameRuntimeFacade.BattleResolution.cs:270-282`）。

最小反例：两名成员，容量 24，仓库已用 20。一名非主角队友装备 6 件后在战斗中阵亡，回收后占用变为 26/24。下一场战斗中只要不消耗物品，结算就无法完成。

佐证：存档解码不校验容量，所以读档不会暴露这个状态；战斗外卸装和一换一换装在超容时也会被拒（`PartyEquipmentService.cs:536-541` 与 batch preview），玩家只能在据点出售或丢弃。此前 `tests/` 中没有涉及回收或 `capacity_mismatch` 的用例。

执行证据（2026-10-17）：新增 `tests/runtime/facade/run_battle_death_salvage_capacity_regression.cs`，沿用 `run_battle_permadeath_regression.cs` 的 facade 结算夹具，并按正式开战方式复制背包视图和装备视图。场景为测试世界主角加一名带 3 件装备的队友，仓库填到容量减 1；第一场战斗中队友阵亡，第二场战斗只有主角且没有消耗。运行结果：所有前置断言通过，第一场后仓库为 used=14、capacity=12；第二场 `FinalizeBattleResolution` 返回 false，错误码为 `battle_local_writeback_capacity_mismatch {"capacity":12,"used_slots":14}`，状态文本为“战斗结算失败：战斗内队伍状态回写失败，已保留战斗上下文。”。runner 以 exit 1 结束，原因只有这一条断言失败，生命周期正常关闭（`reason=TestComplete failures=0`）。日志中写回失败路径的 `Debug.Fail` 堆栈属于该失败分支的预期诊断输出。该回归的期望与超容策略无关，三种修复方案都应让它通过。

修复（2026-10-17，用户选择按战利品溢出规则处理）：
- `CharacterBattleWritebackService.SalvageMemberEquipment` 按槽位顺序入库；仓库没有空位，或入库返回失败时，该件记为 overflow 丢弃。
- `CommitDeath` 返回 typed `BattleDeathCommitResult`，网关新增带默认实现的 `CommitBattleDeathTyped`，因此现有测试替身无需改动。
- `EndBattle` 把结果汇总到 `BattleEndResult.DeathCommitResults`。facade 把它们投影为 `DeathSalvage` 来源的 overflow 条目，追加到 `BattleResolutionResult.overflow_entries`，进入掉落快照，并在状态文本中追加“阵亡队员未装下的装备”。
- 由于战利品先提交，空位优先给掉落。溢出的世界唯一原实例与随机装备掉落 overflow 一样退回隐藏储备池（首版修复误作直接丢弃，已更正）。规则说明已写入 `docs/design/inventory/warehouse_equipment_module.md`。
- 回归同时补充了策略断言：第一场后仓库刚好满，没有超容；按槽位顺序只有第一件入库；被丢弃的两件以实例 ID 和来源成员出现在 overflow 中，其中凤凰项链原实例退回唯一池并随存档持久化；状态文本含提示。修复后该回归通过，exit 0，没有 error 输出。

构建备注：复现时，工作区中一个不相关的未跟踪文件 `tests/battle_runtime/runtime/run_equipment_unit_enter_radius_regression.cs:565`（`StringName onceScope = ""`，CS1750）导致整体 build 失败。本次用临时 `magic.csproj.user` 把它排除在本次编译之外，构建完成后已删除该文件，没有修改那份并行工作。

结论：这是本轮唯一可能阻塞流程的发现。修复前需要先确定超容策略，可选方案有：回收按战利品规则产生 overflow；允许软超容，并把回写校验改为“本场不增加超容”；或者回收前预留容量。随后补一条在旧行为下会失败的回归。

### F2 [P2，规则漏洞/产品待定] 装备需求只在装备时检查，卸下前置装备后不复核

- 装备需求只有两个消费者：`scripts/systems/inventory/PartyEquipmentService.cs:351` 与 `scripts/systems/battle/runtime/BattleChangeEquipmentResolver.cs:1243`。卸装（`PartyEquipmentService.cs:520-564`）、战斗内卸装、属性下降和读档都不会重新评估已穿戴装备的需求，也没有任何运行时规则会因需求不满足而让装备失效。
- 结果是操作顺序决定合法性。例如，先装备提供 +3 力量的护符，再装备力量需求 20 的武器（`tests/equipment/run_party_equipment_regression.cs:827` 断言允许这一步），然后卸下护符，武器仍保持装备，而此时同一个门槛会拒绝它。两件互为前置的装备还能在移除最初的前置装备后互相支撑。
- 当前内容事实：只有裂山者 `weapon_unique_greataxe_mountainbreaker` 有属性需求（strength 20，`data/configs/json/items/items.json:5017`），只有 `weapon_unique_greatsword_giants_heel_024` 有体型需求；物品、套装和 trait 中都没有 strength 加成。因此“非冲突装备可贡献属性”这一条款目前只被测试使用，生产内容没有用到。
- 同时存在第二种需求语义：泰坦之弓用持续惩罚表达力量门槛（`data/configs/json/traits/traits.json:4292`，低于 18 时攻击 -4），裂山者则用一次性装备门槛（`:3125` 的 trait 文本与 `equip_requirement` 重复）。

判定：Codex 说得对，改用非装备属性会改变规则；但原报告的建议有一个 Codex 没有考虑的优点：需求结果不再依赖装备顺序，也不会因卸装而被绕过。在抽取 `EquipmentChangePlan` 之前应先做产品决定：A 保持一次性门槛并写进设计文档；B 改为持续不变式，卸下前置装备时阻止或连带卸下依赖项，并定义属性下降时如何处理；C 改为非装备属性。选择 B 会改变计划的输入，因为必须评估全部剩余装备，而不只是候选装备。

### F3 [P2，已证实的装配缺口，内容未触发] 随机词条服务被换装服务的 Setup 清空

- `PartyWarehouseService.Setup` 的词条服务参数默认为 null（`scripts/systems/inventory/PartyWarehouseService.cs:82-97`）。`PartyEquipmentService.Setup` 用三个参数重新调用共享仓库服务的 Setup，导致它的词条服务被清空（`PartyEquipmentService.cs:167-171`）。
- facade 的装配顺序都是先带词条服务配置仓库，再执行换装服务的 Setup：初始化见 `scripts/systems/game_runtime/GameRuntimeFacade.cs:328-345`，`SyncPartyStateServices` 见 `:2451-2466`，每次 `StagePartyStateInternal` 之后都会执行；战后回写同步见 `GameRuntimeFacade.BattleWritebackPort.cs:42-80`。打开仓库窗口时也会用三个参数重新配置（`GameRuntimeFacade.WarehousePort.cs:110`）。角色管理模块的仓库服务从未带过词条服务（`scripts/systems/progression/CharacterManagementModule.cs:359`、`:460`）。
- 受影响的铸造入口：商店购买走 `AddItemTyped`（`scripts/systems/settlement/SettlementShopService.cs:325`），锻造走 `CommitBatchSwapEntriesTyped`（`SettlementForgeService.cs:112`），任务奖励由角色管理模块的仓库服务提交（`CharacterManagementModule.cs:1047`）。它们都会进入 `_create_equipment_instance`，只有在词条服务非空时才抽词条（`PartyWarehouseService.cs:1071`）。
- 战斗掉落提交前会重新带上词条服务（`GameRuntimeFacade.BattleLootPort.cs:45`），所以掉落会抽词条。同一件物品通过不同渠道获得时，抽词条行为会不一致。
- 当前 `items.json` 中 `trait_roll_groups` 非空的物品数为 0，`MintWithRolls` 会提前返回（`scripts/systems/inventory/EquipmentTraitRollService.cs:53`），因此目前没有实际损失。词条回归直接构造带词条服务的仓库（`tests/equipment/run_equipment_trait_roll_regression.cs:121`、`:174`），覆盖不到生产装配。

判定：原报告说的“契约分散”确实存在，但原报告和 Codex 都指错了位置。问题不在空 ID 跳过，而在装配顺序。这也说明 Codex 提出的“按创建策略建工厂”方向是必要的：词条服务应当是铸造入口的必需依赖，不能靠 Setup 顺序保证。

### F4 [P2，时序] 耐久摧毁后，同一次攻击内的反应仍读取旧投影

- 在 `BattleDamageResolver.cs:749-786` 中，耐久伤害在 `ResolveEffectsDefinitionCore` 内结算，之后才依次执行命中反应、命中后反应和目标侧受击反应（`:1098` `ResolveHitReceived`，以目标为来源单位），最后在 `:782` 执行 `ReconcileEquipmentProjectionAfterDurabilityEvents`。命中后反应自身产生的耐久事件也会在受击反应之后才统一刷新（`:1120-1123` 合并）。
- `CollectActiveBindings` 只读取投影里的来源，不确认实例是否仍在装备视图中（`scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:3635-3671`）。因此，被摧毁装备的受击 binding 仍可能在这一击中最后触发一次。
- 还存在第二条刷新路径。`RefreshBattleUnit`（`scripts/systems/battle/runtime/BattleUnitFactory.cs:324-368`）用于战中晋升（`BattleRuntimeModule.cs:1546`）和 contingency overlay（`BattleContingencyBridgeService.cs:224`）。它会重建 trait 与装备能力投影，但不执行 `RefreshEquipmentProjection` 中的 target mark 与来源状态清理、trait 充能对账和 temporal 对账（`BattleUnitFactory.cs:433-454`、`:476`）。
- 现有内容中尚未找到实际触发组合：破甲（`warrior_guard_break`）摧毁 body 槽，而受击 binding 位于血骑士披风或状态派生来源。

判定：Codex 说“未发现正式入口漏刷”是对的，但“刷新在返回前完成全部清理”还不是当前状态。建议的“装备变更即提交”操作需要明确一次攻击内的顺序，即先失效、再执行受击反应，或者在 binding 收集时校验实例仍在装备视图中；同时应合并两条刷新路径的清理步骤。

### F5 [P2，改进前置约束] 战斗 owner 依赖泄露的 live getter 写入实例

- 耐久经 `entry.GetEquipmentInstance()` 或 selection 取得的实例直接写 `current_durability`（`scripts/systems/battle/rules/BattleEquipmentDurabilityResolver.cs:357`、`:432`）。
- usage 与持久计数经 `EquipmentAbilityUsageRuntime.FindEquipmentInstance`（`scripts/systems/battle/rules/EquipmentAbilityUsageRuntime.cs:832-848`）拿到 live 实例，再追加或修改 `ability_usage_periods`（`:672-681`、`:805`）。
- `BattleUnitState.GetEquipmentView()` 在约 44 处被调用，以只读用途为主（AI、HUD、条件求值、overlay）；`EquipmentEntryState` 的 `item_id`、`instance_id`、`equipment_instance` 和 `occupied_slot_ids` 都是 public 可写字段（`scripts/player/equipment/EquipmentEntryState.cs:6-9`），外部写入可能使它们与 `_slot_to_entry_slot` 索引不一致。

判定：问题 7 的担忧成立。只读视图必须和 owner 范围内的 typed 变更入口一起提供，例如“按 entry 与 expected instance id 更新耐久”“记录 usage”“修改持久计数”。只读接口应放在 `EquipmentState` 所在的 player 层，不应放进 `PartyEquipmentService`，否则战斗规则会反向依赖库存服务。

### F6 [P3，需破坏不变式] 回写只校验唯一性与容量，不校验实例守恒

- 战后回写检查实例唯一归属和容量（`GameRuntimeBattleWritebackService.cs:321-421`），但不检查“开战前实例集合 - typed 摧毁事件 = 回写集合”，也不检查槽位合法性和 item def 是否存在。
- 两处写入忽略了 `SetEquippedEntry` 的返回值：`PartyEquipmentService.cs:497` 和 `BattleChangeEquipmentResolver.cs:744`。一旦失败，新实例已经离开仓库或背包却没有写入槽位，而唯一性校验仍会通过。目前触发它需要先出现空 ID 或 item 不匹配的实例，属于破坏不变式的前提。
- 战斗内的 `ChangeEquipment` 没有限制为持久队员单位（`BattleRuntimeModule.cs:1345-1366`）。如果物品没有需求，battle-only 单位也能从队伍背包装备物品（`BattleChangeEquipmentResolver.cs:1249-1256` 只在有需求时拒绝），而回写会跳过无 `source_member_id` 的单位（`GameRuntimeBattleWritebackService.cs:232`），导致实例消失。目前没有 AI 会发出 `ChangeEquipment`，HUD 也只对手动单位开放，因此只能视为防御性缺口。

建议：利用已有的 `EquipmentDurabilityEventResult` 做守恒校验，检查变更返回值，并在运行时入口把换装限制给持久队员。

### F7 [P3，维护风险，强化 C08b] 装备实例有三套编码器，跨两个存档子图流转

`EquipmentInstanceState.ToDictionary` 是 Godot 格式（`scripts/player/warehouse/EquipmentInstanceState.cs:86`）；实例级 plain 编码 `BuildSaveSnapshotPlain`（`:100`）供世界唯一池使用（`scripts/systems/world/WorldUniqueEquipmentPoolState.cs:343`）；队伍存档另有一份独立的 `BuildEquipmentInstanceStatePlain`（`scripts/player/progression/PartyState.SaveSnapshot.cs:345`、`:453`）。三者当前字段一致。但凤凰等唯一实例会在世界池、商店和队伍之间流转，以后新增字段时只要漏改一处，就会在流转后经存档丢失数据。

### F8 [P3，治理] 角色管理模块的 `PartyEquipmentService` 只是修正值计算器

这个实例的唯一用途是 `BuildAttributeModifiersTyped`（`CharacterManagementModule.cs:610`），它是只依赖 `EquipmentState` 与 item def 的纯函数；但它的 Setup 会顺带重新配置该模块的仓库服务。可以改为静态规则并删除这个实例，从而减少一处 F3 类型的装配副作用。

### F9 [P3，潜伏] 战中熟练度倍率读取持久装备

`ResolveSkillMasteryGain` 调用不带覆盖视图的 `BuildEffectiveTraits(memberId)`（`scripts/systems/progression/CharacterManagementModule.ContentDefs.cs:355`），回落到持久装备（`CharacterTraitService.cs:61-62`、`CharacterManagementModule.cs:84-85`）。该方法在战斗中被调用（`BattleRuntimeModule.RuntimeEffects.cs:476`）。目前唯一带倍率的 trait 是身份来源的 `human_versatility`，而 `SkillMasteryGainMultiplier` 没有来源限制。这是问题 3 的全仓排查中唯一找到的“战中读取持久装备”路径；其余战中消费者都读取战斗本地视图，或在回写之后才读取持久状态，例如 fate 结算位于 `BattleResolution.cs:288`，即回写之后。

## 对五个争议方案的判定

| 方案 | 判定 | 理由 |
| --- | --- | --- |
| 需求只看非装备属性 | 改变契约，但当前内容零差异；现行契约本身有漏洞 | 见 F2。应由产品决定，不能作为架构整理顺带修改，也不能把现状视为必须保持的正确规则。 |
| 全部写入收编进 `PartyEquipmentService` | 同意 Codex 反对 | 生命周期表还应补上“阵亡回收”和“战斗实例级写入（耐久、usage、计数）”。回收需要单独的容量策略，也就是 F1。 |
| 事件化或惰性刷新 | 同意 Codex 反对延迟队列和惰性 getter | 补充 F4：当前刷新粒度是一次攻击，不是一次变更；刷新路径有两条，清理不一致。 |
| 统一创建必抽词条 | 同意 Codex 的创建策略分层 | 补充 F3：当前抽词条依赖装配顺序，并且已经在大多数铸造入口失效；工厂必须把词条服务列为必需依赖。 |
| 机械改用仓库 batch commit | 同意 Codex 反对，并补充一个更直接的阻断 | commit 路径的 `consumeAllocator=true` 会让只带 item id 的世界唯一入库条目失败关闭（`PartyWarehouseService.cs:956-976`），因此替下凤凰装备的换装会被阻止；普通装备则会以新 ID 重建，实例身份丢失。 |

## 原报告与 Codex 逐项判定

| ID | Codex 判定 | Claude 判定 | 依据与修正 |
| --- | --- | --- | --- |
| C01a | 属实 | 属实，P2 | 另见 F5：战斗 owner 依赖这些泄露写入，收紧时必须同时设计变更入口。 |
| C01b | 部分属实 | 同意 | 招募的槽位与重叠有跨域校验（`scripts/systems/settlement/RecruitmentContentRegistry.cs:156-195`），起始恩惠只放入空闲的合法槽位（`GameSession.StartingBoons.cs:128-140`）；只缺需求策略。当前恩惠只授予无需求的凤凰装备。 |
| C01c | 表述失真 | 同意，并指出两方清单都不完整 | 两份清单都漏掉了 `SalvageMemberEquipment`，而它是唯一带可达缺陷的绕过路径（F1）。 |
| C01d | 不成立 | 同意 | 无补充。 |
| C02 | 属实，P3 | 同意 | 无补充。 |
| C03 | 部分属实 | 同意，并补充一个正向事实 | 战斗路径是“副本上执行、成功后提交”（`BattleChangeEquipmentResolver.cs:162-214`），队伍路径直接改 live 状态。两份孪生重载经 diff 比对，只有访问器不同。共享计划同时能让队伍路径获得原子性。 |
| C04 | 依赖存在，方案不等价 | 部分同意 | 回调是同步纯计算，不构成问题，这一点同意。party、battle 执行、battle 预览与 HUD 共用同一 provider、`CheckResult` 和移除被替换项的规则，未发现分叉；套装与装备 trait 只来自剩余装备，候选装备无法自举。但 F2 的顺序依赖两方都没有发现。 |
| C05 | 部分属实 | 同意，补充 F4 | 不是“三层真相互相竞争”，但刷新粒度和清理一致性是真实缺口。 |
| C06a | 未证实为故障 | 同意 | 全仓排查只找到 F9 这一条潜伏路径。 |
| C06b | 不准确 | 同意 | typed 摧毁事件存在，并驱动刷新（`BattleDamageResolver.cs:917-945`）。 |
| C07a | 风险须分层 | 上调为已证实的装配缺口（潜伏） | 见 F3。 |
| C07b | 未证实 | 同意 | 分配器去重只扫描队伍状态（`GameSession.cs:1196-1214`），不扫描唯一池和商店库存；但它与唯一池共用世界数据里单调递增的序号（`GameSession.UniqueEquipment.cs:98-112`），而且结算失败时世界和队伍一起回滚（`BattleResolution.cs:255-262`）。未找到正常操作下的重复 ID。 |
| C08a | 不成立为一般结论 | 同意 | 无补充。 |
| C08b | 维护风险 | 同意，并上调为三套编码 | 见 F7。 |
| C09 | 多实例属实，故障未证实 | 同意，分配器注入一致；词条服务注入不一致 | 见 F3、F8。 |
| C10a | 分支脆弱，正常触发未证实 | 同意 | 补充：`:497` 忽略 `SetEquippedEntry` 返回值，这个分支比入库失败分支更糟，后者至少把已替下的装备留在仓库里，没有丢失（F6）。 |
| C10b | 未证实 | 同意 | 预览与变更之间唯一的回调是需求 provider，它在预览阶段、取出实例之前执行。 |
| C10c | 属实，低风险 | 同意 | 无补充。 |
| C11 | 基本属实，P3 | 同意 | 无补充。 |
| S01–S05 | 见材料 | 同意 | S02 补充：战中晋升和熟练度经同一 gateway 直接写持久 progression，权限拆分时要计入。 |
| S06–S07 | 见材料 | 未复核 | 无补充。 |

## 八个挑战问题的回答

1. **需求在各路径是否一致？** 一致，未发现分叉；套装与 trait 不存在自举漏洞。但存在 F2 的“卸下前置装备后不复核”顺序依赖。
2. **C10 是否有遗漏的失败路径？** 没有重入或线程问题；`SetEquippedEntry` 被忽略的返回值和空 ID 实例都需要先破坏不变式（F6）。真正可达的“装备与仓库不一致”在阵亡回收（F1），不在换装事务。
3. **战斗隔离是否被遵守？** 基本遵守，唯一例外是 F9（潜伏）。
4. **战后回写覆盖了什么？** 覆盖唯一归属与容量；缺少守恒、槽位合法性和 item def 校验（F6）。容量检查还会被战斗外的回收超容误伤（F1）。
5. **多服务装配是否有遗漏？** 分配器注入正确；词条服务注入有缺口（F3）。
6. **唯一池与序号能否覆盖全部持久位置？** 去重扫描范围不完整，但依靠共用单调序号与联合回滚，未找到不依赖手改存档的重复 ID。
7. **只读接口会不会只是换壳？** 如果不同时提供 owner 范围内的变更入口，就会是换壳（F5）；接口应放在 player 层。
8. **两方证据的限度？** 原报告的“短期不会出事故”与 Codex 的“当前未发现可达故障”都已被 F1 的回归复现推翻。本文其余“未证实”项都不代表安全。

## 修订后的改进顺序

1. **F1 已修复，并已升级为战后战利品结算窗口。** 用户随后决定每场胜利都弹出结算窗口，阵亡遗物与掉落放在一起由玩家选择，待领取列表写入存档。此前“掉落优先占位”的遗留问题因此不再存在。设计见 `docs/proposals/inventory/battle_loot_settlement_window.md`，当前行为见 `docs/design/inventory/warehouse_equipment_module.md`。
2. **确定 F2 的需求语义（A、B 或 C）**，写进 `docs/design/inventory/warehouse_equipment_module.md`，并顺带修正该文档中“等级/标签需求”（`:64`，未实现）和“失败不改状态”（`:67`，多件替换失败分支违反）的漂移。
3. **修复 F3 装配。** 把词条服务改为铸造入口的必需依赖，或者让换装服务不再重新配置共享仓库；补一条通过 facade 装配走商店、锻造、任务奖励和掉落的回归，使用带 roll group 的测试物品。
4. **在 `EquipmentState` 层建立只读视图与 typed 实例变更入口（F5）。** 再把战斗耐久、usage 和计数迁移到这些入口，最后让 getter 返回只读视图。
5. **提取纯规则 `EquipmentChangePlan`。** 依据第 2 步确定的语义编写；队伍路径改为与战斗路径相同的“副本上执行、成功后提交”，即装备与仓库同一事务、实例完整转移。
6. **在战斗内实现“装备变更即提交”（F4）。** 统一两条刷新路径的清理，并明确一次攻击内“失效先于受击反应”的顺序。
7. **为回写增加实例守恒校验，并检查变更返回值（F6）。**
8. **建立按创建策略区分的实例工厂（采用 Codex 的划分），并统一三套实例编码器（F7）。**
9. **低风险治理。** 字段改名、引入领域错误枚举、显式注入额外能力接口、删除角色管理模块的换装服务实例（F8）、删除死代码（`EquipmentDropService.RollDrops`、未被调用的 `LowLuckRelicRules.MemberHasItem`）、在运行时入口限制换装单位（F6）。

第 1 步和第 3 步互相独立，可以并行；第 4 步要在第 5、6 步之前完成。
