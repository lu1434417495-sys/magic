# P1：隔离预览的按需复制方案

> 状态：Proposal / 未实施
> 日期：2026-10-05（第五轮修订：根底层分类与借用纪元、调用方分类前移、`FromDetachedState` 入口、边缓存对齐目标、Fork 去重、句柄检测与读时写入口）
> 范围：当前工作树的 P1 全量预览复制问题；不包含悬停目标缓存、地形 AI 基线缓存或评分规则调整。
> 本次证据：静态源码核查与文档复核。未运行构建、回归或性能基准，以下性能目标不是实测结果。

## 结论

采用预览专用的只读底层与私有覆盖层。预览创建时不深拷贝全部单位、格子或重建整张地图的格柱；首次取得某个对象的可写句柄时，才复制该对象。分支复制当前已改动集合，保持各分支独立。

正确性需要同时满足写入隔离与完整逻辑状态合同：任何可变入口都不返回底层对象，替换、删除和释放也只清理本分支拥有的对象；所有状态查询都读取同一份“底层＋覆盖－删除”的逻辑状态，包括只返回 ID、数量和布尔值的入口，以及在首次私有化之前已经取得的只读句柄。只有真实战斗状态可以作为被借用的根底层；全量副本及其他预览状态一律走 Fork，任何根底层在被借用期间都不得写入。覆盖层与统一分叉入口必须一起落地，再把热点读取迁到只读入口来减少复制，不按技能或路径逐个启用隔离。

先消除 required units 的重复复制、拆出显式全量副本入口，并在入口语义切换前完成全部调用方分类，作为可单独验证的前置步骤；P1 的最终验收必须包括消除普通伤害预览的全场深拷贝。暂不采用在真实战斗状态上修改后撤销的方案。异常、递归装备反应、派生缓存与并存的豁免分支都会扩大撤销的正确性负担。

## 当前复制点

| 位置 | 当前行为 |
| --- | --- |
| `BattleDetachedPreviewState.Create`（`rules/BattleDetachedPreviewState.cs:49-76`） | 全部表层格 `DuplicateCell`；`SetCells` 触发 `RebuildCellColumns`，按表层格新建堆叠格柱后再经 `ReplaceCellColumns` → `DuplicateCellColumn` 复制一遍；全部单位 `DuplicateForPreview`；required units 再复制一次并覆盖同 ID。格子侧开销约为表层格数 + 2 × 格柱层数。 |
| `BattleDamagePreviewWorkingSet.CreateDetached`（`rules/BattleDamagePreviewResult.cs:29-50`） | 每个 working set 一次 `Create`。AI 入口：`BattleAiScoreService.Scoring.cs:733`、`Effects.cs:1176-1177`（一次推进两份）、`Vulnerability.cs:103`。一次性便利入口 `PreviewDamageEffectTyped`（`BattleDamageResolver.cs:1357`）在本次静态搜索中只有测试/分析 runner 调用，没有生产调用方，仍须纳入统一入口合同，但不计入生产迁移或性能收益。其余调用点逐项见下表。注释"clone each unit once"与实现不符。 |
| 分支原地续算 `BattleDamagePreviewWorkingSet.FromDetachedState`（`rules/BattleDamagePreviewResult.cs:53`） | 不复制，直接包装传入的状态。`ResolveDamagePreviewCoreAcrossContinuationBranches`（`rules/BattleDamageResolver.Preview.cs:341`）用它在每个 continuation 分支自己的状态上原地结算下一个效果。这是第三个 working set 入口，必须纳入入口合同。 |
| 豁免分支 `BuildSaveBranchLethalEstimate`（`rules/BattleDamageResolver.Preview.cs:709-720`） | 在已分离的预览状态上再 `CreateDetached` 两次，每次都是全场复制。 |
| 保命链 `CloneFatalPreviewBranch`（`runtime/BattleEquipmentAbilityRuntimeService.cs:3014`，调用点 `:2846/2914/2942/2957`） | initial 一次；每个候选的 failure、success 各一次；success 承诺失败时 unavailable 再复制一次。均为全场复制。 |
| `BattleDamagePreviewBranchSignature.Build`（`rules/BattleDamagePreviewResult.cs:148-172`） | 不复制，但每个分支序列化全部单位的 plain snapshot 与 charges，开销同样随整场规模增长。 |
| 玩家持续伤害提前结算预览（`runtime/BattleSkillPreviewService.cs:1943-1945`） | 每个目标创建平均/最小/最大三份 working set，各自在后续效果间继续复用。 |
| 提前 tick 便利入口（`rules/BattleDamageResolver.StatusTickAdvance.cs:61`） | 入口内调用 `CreateDetached`，来源参数可能是预览；本次静态调用搜索中该便利入口只有测试/分析 runner 使用，生产玩家与 AI 走 `PreviewStatusTickAdvanceOnWorkingSetTyped`。仍须纳入统一入口合同。 |
| 嵌套装备触发技能（`runtime/BattleEquipmentSkillTriggerActionResolver.cs:281`） | 从传入的当前分支状态创建 working set，伤害 context 使用 `depth + 1`；保命成功动作会传入已经改变 HP、状态或次数的预览分支，不能从真实战斗重新开始。 |
| 流星群范围估算（`runtime/BattleMeteorSwarmResolver.cs:1178/1180`） | 期望/最坏各用一份不传 state 的 `CreateDetached`，分别采用平均/最大伤害，当前为空状态加来源/目标两个 required units（同 ID 去重），看不到第三方光环；必须保留可空底层。 |
| 其他通用调用方 | `runtime/BattleCommandPreviewService.cs:195`、`rules/BattleWindPushRules.cs:60`、`ai/BattleAiScoreService.TerrainFields.cs:63`，以及 `run_ground_control_mastery_regression.cs`、`run_ground_field_lifecycle_payment_regression.cs`。命令预览的授予技能路径把该状态交给装备反应循环：预览模式下必定触发的 apply_status 会写入该状态（`runtime/BattleEquipmentAbilityRuntimeService.cs:1325`），同一循环中的 trigger_skill 随后经 `BattleEquipmentSkillTriggerActionResolver.cs:281` 以该状态创建 working set（`:1348` 分派），之后循环仍继续写入。 |

不能退化为"只复制来源/目标、致死时才建完整副本"：普通非致死伤害也会经 `AppendEquipmentAbilityMitigationAuraSources`（`rules/BattleDamageResolver.Mitigation.cs:157` 的 `CollectMitigationAuras`）枚举其他单位的装备光环，而来源/目标可能已被前序效果改变位置或状态。语义上需要"私有投影单位 + 其余读底层"的组合视图，即本方案的覆盖层。

## 当前入口与约束

- `scripts/systems/battle/rules/BattleDetachedPreviewState.cs`：`Create` 复制全员及全部表层格，然后再次复制 required units。
- `scripts/systems/battle/core/BattleState.cs`：`SetCells` 重建格柱；`GetUnit`、`GetCell`、`Units`、`Cells` 和 entry 枚举返回可变对象，不能直接用真实对象填入预览集合。`UnitIndex`、`CellIndex`（`:150-151`）、`ProjectCellColumnsTyped()`（`:813`）、`ProjectRuntimeEdgeFaces()`（`:870`）与 `LayeredBarrierStore` 直接暴露内部容器。
- `scripts/systems/battle/core/BattleStateReadView.cs`：已有 read view 可复用其查询面，但 `BattleUnitReadView` 当前直接保存 `_unit`（`:71-85`），`BattleState.GetUnitView`（`:533`）也只是包装 `GetUnit` 的结果，尚不满足覆盖层的句柄寿命规则。`UnsafeUnitForReadOnlyRules` 以及部分内部调用仍需逐个核查；包装类型本身不证明传递只读或读取无副作用。
- `scripts/systems/battle/rules/BattleDamagePreviewResult.cs`：working set 保留多效果连续状态及 continuation branches；required units 可以是已经改变 HP、状态或位置的同 ID 投影。
- `scripts/systems/battle/rules/BattleDamageResolver.Preview.cs`：成功/失败豁免和保命分支依赖分叉时刻状态，不能从原战斗状态重新开始。
- `scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs`：保命成功动作可以对第三方单位施加状态；嵌套技能继续调用伤害预览。

数值公式、取整规则、效果顺序、原始分支概率、目标顺序、RNG 行为和玩家合法性保持原有语义。继续复用正式伤害 resolver，不新增 AI 简化伤害公式。若完整签名揭示旧实现错误合并了不同状态，按“分支签名与合并”中的正确性修复边界单列差异，不要求错误的合并结果继续保持。

## 状态组织

建议在 `BattleState` 增加一个可空的 preview backing 字段：正式战斗为 null，读取路径只多一次空判断；不派生子类，不改变正式战斗的存储与序列化。实际类型与文件拆分沿现有 partial 约定确定。不要把按需复制逻辑散落到每种技能。

覆盖层持有：

- 根底层读取入口：只能指向真实战斗状态（见下文“根底层分类与借用”），借用期间不得提交真实战斗命令、推进时间或以其他方式写入根底层。底层可以为空：无来源状态的预览只有 required units 和本分支新增状态，不能自动连接当前真实战斗。
- 按单位 ID、格子坐标索引的私有对象覆盖表，以及必要的删除标记。
- 私有的运行元数据及派生查询缓存；timeline、环境、临时边、屏障等分别遵循其真实可变性管理，不把可变对象伪装成可共享常量。

### 根底层分类与借用

统一入口按来源状态的类别决定行为。判定以 preview backing 为准，因此凡是不属于真实战斗、又可能在借用期被写入的状态（如全量副本）都必须带 backing，不能以普通 `BattleState` 的形态进入通用入口，否则会被误当成可借用的真实战斗：

| 来源类别 | 判定 | `Create` / `CreateDetached` 的行为 |
| --- | --- | --- |
| 真实战斗状态 | 无 preview backing；测试 fixture 构造的普通状态也归此类，同样受借用不变量约束 | 建立根覆盖层，借用它作为根底层 |
| 预览状态 | 有 preview backing，包括空根预览和 `CreateFullCopy` 产物 | 自动 `Fork`，不作为根底层被借用 |
| null | 无来源 | 空根底层，只含 required units |

第 4、5 步落地时，`CreateFullCopy` 的产物同步改为“空根底层、全部对象归本层所有”的预览状态。它的读写不再触发复制（对象已归本层所有），在它上面嵌套创建 working set 时自动 Fork，成本与旧实现的全场复制持平；这几条路径（强制位移、地形比较、命令预览）不是本方案的热点。典型场景是命令预览的装备反应循环：trigger_skill 在该状态上创建 working set 之后，同一循环仍继续写入 apply_status；若全量副本被当成根底层借用，已创建的 working set 及其结果就会读到后续写入。第 2 步拆入口时全量副本仍是普通深拷贝，但已不经过通用入口，语义切换不会波及它。

借用不变量：任何被借用的根底层，在借用它的覆盖层、分支或对外结果仍可能被读取期间，不得被写入。结果对象会把分支状态带出调用，例如 public 的 `BattleFatalInterceptPreviewResult.ContinuationBranches`（`rules/BattleFatalInterceptContracts.cs:102`）持有 `BattleState`，因此借用期不能只按调用栈界定。

借用纪元（诊断构建）：根状态的 BattleState 级写入口（单位、格子、格柱、边、屏障、标记、临时边的 Set / Put / Remove / Replace / Clear，以及 snapshot 恢复入口）递增写纪元；覆盖层创建时记录根纪元，每次读穿时校验，纪元变化即报诊断失败。该检查使用独立编译开关（拟名 `MagicEnablePreviewBorrowDiagnostics` → `MAGIC_PREVIEW_BORROW_DIAGNOSTICS`），沿用 mutation diagnostics 的编译方式，Debug 默认开启、Release 默认关闭。直接修改单位或格子对象（如 `SetCurrentHp`）绕过 BattleState，纪元无法发现；这部分仍由 AI mutation snapshot 与“预览结束后修改真实战斗，不改变已返回的预览结果”的回归覆盖，纪元检查通过不等于借用安全已被完整证明。

### 安全不变量

预览模式下，返回可变对象的入口一律先私有化再返回，包括 `GetUnit`、`TryGetUnitTyped`、`GetAliveUnit`、`GetCell`、`TryGetCellTyped`，以及 `Units`、`AliveUnits`、`Cells`、`UnitEntries`、`CellEntries`、`GetUnitsTyped`、`GetUnitEntriesTyped`、`GetCellEntriesTyped` 等枚举。保守私有化保证这些入口的写入隔离，但全员枚举会退化为全员复制；热点目标筛选、范围、光环和地形读取改为只读入口，先枚举 ID/坐标，确定需要修改的对象后才申请写权限。

清理所有权同样是写入隔离的一部分。替换、删除、清空或释放预览时，只能清理本分支拥有的对象及其深拷贝子容器；读穿的真实战斗对象或其他分支对象一律不清理。`DisposeStoredCellColumn(s)` 等清理 helper 必须只访问本地拥有表，不能经合并查询取得待清理对象，也不应为删除一个底层对象而先复制再清理它；写删除标记即可。当前 `PutCellColumn`、`RemoveCellColumnPayload`、`ReplaceCellColumns`、`ClearBattleTopology` 会清理旧格柱（`BattleState.cs:859/866/820/658`），最终 `BattleCellState.DisposeRuntimeGraph`（`:717-727`）会清空 `timed_terrain_effects`、`prop_ids`、`terrain_effect_ids`。`BattleGridService.SyncColumnFromSurfaceCell`（`:1780-1797`）会从地形变化进入这些写入口，必须连同批量替换和 snapshot 专用入口一起收口。

### 完整逻辑状态查询合同

可变对象不泄漏只保证写入隔离，不保证查询结果完整。所有入口都必须按同一规则解析：删除标记优先，其次本分支覆盖，最后是本预览允许访问的根底层；侧状态可见范围仍由下表决定，不因此自动暴露旧预览不可见的状态。

| 查询或写入类别 | 必须满足的语义 |
| --- | --- |
| ID/坐标枚举，包括 `GetUnitIdsTyped` | 返回底层键与覆盖键的去重并集，再排除删除键；覆盖同 ID 不产生第二项。`sorted: true` 继续使用既有排序规则；无排序枚举保留原位置上的覆盖项及新加入项的插入顺序，不用无序集合改变目标顺序。 |
| `ContainsUnit` / `ContainsCell`、单对象查询 | 对同一个键给出一致的存在性；仅在底层存在的对象也可查询，已删除对象不能从底层重新出现。只读句柄每次访问都按所属状态与 ID/坐标解析当前覆盖值，不固定读取取得句柄时的对象。 |
| `UnitCount` / `CellCount` 及格柱、边等计数 | 统计该查询面实际可见的逻辑集合，不返回覆盖字典大小，不把覆盖项与底层同键重复计数；派生缓存计数须与其可查询数据和初始化门禁一致。 |
| 对象枚举、索引、snapshot / mutation 观察 | 与上述键集合和存在性一致；返回可变元素时继续遵守私有化要求。不能让 ID 枚举看见的单位在索引或快照中消失。 |
| `Set` / `Remove` / `Clear` 及批量替换 | 写入覆盖或删除标记，保持相应查询面一致。删除底层对象也应成功；重新写入同键要解除删除标记；清空或替换后的旧底层对象不得再次读穿出现。只清理本分支拥有的旧副本及子容器，绝不清理从根底层读穿得到的对象。 |

当前 `BattleState.GetUnitIdsTyped`（`:962-977`）直接枚举 `_unitsById.Keys`，`UnitCount` / `CellCount`（`:152-153`）及 `Contains`（`:509-514`）也直接读本地容器，都必须接入这份逻辑状态。`CollectMitigationAuras`（`runtime/BattleEquipmentAttackModifierResolver.cs:1075`）依赖完整单位 ID 集；漏接会遗漏未私有化的光环来源并算错伤害。`BattleEdgeService`（`:315`）和 `BattleGridService`（`:1806`）依赖格子/格柱计数，也不能把覆盖字典为空理解成地图为空。

该合同应集中由 preview backing 提供合并解析、键集合和数量语义，现有 API 委托它；不能分别为光环、寻路或某个技能拼接底层与覆盖层。

直接暴露内部容器的入口不能简单私有化，预览模式下需逐个处理，未处理的不得读到底层字典：

| 入口 | 已知直接用户 | 预览模式要求 |
| --- | --- | --- |
| `UnitIndex` / `CellIndex` | `BattleGroundImpactPresentationCapture.cs:143`、`BattleEdgeService.cs:39`、`BattleAiMutationSnapshots.cs:81/90` | 预览模式下返回合并后的只读视图，或拒绝调用并给出诊断。`BattleAiMutationSnapshots` 快照的是决策输入，即真实根状态（无 backing），必须直接读取根自身容器，不得经过任何预览合并视图，否则会掩盖对根的误写；只有对预览状态取快照的测试或诊断才读合并视图。 |
| `ProjectCellColumnsTyped()` | `BattleEdgeService.cs:41`、`BattleAiMutationSnapshots.cs:86` | 同上；格柱覆盖按坐标合并。 |
| `ProjectRuntimeEdgeFaces()` | `BattleEdgeService.cs:108/129`、`BattleMovementQueryService.cs:1183` | 预览未改动几何时，只读返回根底层的有效缓存；一旦改动几何（判定见侧状态表 runtime edge faces 行），改为返回预览自有的整图派生缓存，不与根缓存逐键混合。计数与查询一致，不能暴露可写的底层边对象。 |
| `LayeredBarrierStore` | `BattleBarrierBoundaryRules.cs:20/47`、`BattleBarrierService.cs:1346`、`BattleBarrierVisualSnapshotCapture.cs:22`、`BattleAiLayeredBarrierProjection.cs:144`、`BattleAiScoreService.TerrainFields.cs:64-65`、`BattleAiMutationSnapshots.cs:477`、`BattleHudAdapter.cs:329` | 先按侧状态表确定预览是否可见屏障，再决定读穿或私有；AI 投影与 HUD 的可见范围保持一致，mutation snapshot 直接读根自身的屏障存储。TerrainFields 在创建克隆后显式填入屏障的行为保留。 |

`BattleUnitReadView` / `BattleCellReadView` 的只读解析不得调用会私有化的 getter 或可变枚举。`UnsafeUnitForReadOnlyRules` 的每个调用点都要确认不写入、不触发底层规范化，并且不把返回的对象引用保留到任何后续写操作之后；需要写入时按 ID 经写入口取私有实例。

### 只读句柄寿命

本方案选择动态解析：预览模式下的单位/格子只读句柄保存所属 `BattleState` 与单位 ID/坐标，每次属性或方法访问都经同一个只读合并解析器定位当前对象。首次私有化、同键替换后，早先取得的句柄必须看到新值；删除后 `IsValid` 为 false，其他查询沿既有缺失值约定返回，不能读回旧对象。重新加入同键后解析新对象。`GetAliveUnit` 的存活门禁也必须按访问时的当前状态判断。

该规则覆盖 `BattleStateReadView` 的单项查询与枚举、`GetUnitView` / `GetCellView`，以及由它们交给反应循环的视图。仅用 `BattleUnitState` 构造或隐式转换得到的视图无法表达 preview owner，不能作为跨写入的预览句柄；调用方必须改从所属状态创建。嵌套的集合/子视图也不能缓存旧对象跨写入：要么继续携带 owner 与键动态解析，要么明确为本次读取的值快照并在写后重新获取。只有顶层视图动态解析而内部仍缓存旧引用不满足合同。

典型回归是：先取得装备持有者只读句柄，再按 ID 取得可写副本并扣一次次数，最后通过原句柄判断剩余次数，必须看到扣减后的值，不能重复使用同一次数。格子视图补对应的先读后写回归。句柄只在所属预览状态对根底层的借用期内有效（见“根底层分类与借用”）；跨 Fork 继续结算必须取得子分支自己的句柄，对外返回仍固化为独立快照。首轮不采用“旧句柄失效后由所有调用方重取”的代数方案，避免只在诊断构建里发现陈旧读取。

检测：`BattleUnitState → BattleUnitReadView` 的隐式转换（`core/BattleStateReadView.cs:82`）是当前主要的构造方式，共 67 个文件引用该类型，`BattleState` 内部 `:421`、`:1567` 也直接从对象构造；运行期无法分辨一个视图是否从所属状态创建。第 4 步移除该隐式转换，改为显式命名的对象视图工厂（拟名 `BattleUnitReadView.FromUnitObject`），以移除后的编译错误作为迁移清单逐点分类：预览可达的规则代码改从所属状态创建，确属值快照或非预览路径的保留显式工厂。`BattleCellReadView` 没有隐式转换，但 `BattleStateReadView.Cells()` 与 `BattleState.GetCellView` 同样直接用对象构造，按同一规则处理。现有架构 analyzer 只做分层依赖门禁，不支持成员级白名单，首轮不新增 analyzer 规则；显式名称使后续新增调用可检索、可审查。

开销：动态解析使视图结构体变大，并在每次属性访问多一次模式分支，正式战斗也承担这部分开销；预览模式下每次访问还要依次查删除标记、覆盖和根底层。诊断计数增加句柄解析次数；AI baseline 单列非预览路径的前后对比，作为整体证据。

### 对象同一性

覆盖层上线后，只读入口优先解析当前覆盖，尚未覆盖时才读取底层；可写入口取得私有副本。首次私有化前后取得的引用可能不同。凡是比较两条路径所得对象引用（`==`、`ReferenceEquals`、以对象为键的字典或集合）的代码，可能把同一单位误判为不同单位。收口时需按 ID 比较，或保证比较双方来自同一入口。

### 侧状态表

实施前把下表补全为复制/读取/写入表，确认每项在覆盖层下的策略。"旧 `Create`"列已按当前源码核实；凡是旧实现不复制、覆盖层读穿后变为可见的项，都属于可见性变化，必须单列核实，不能混作性能等价收益。

| 侧状态 | 旧 `Create` | 备注 |
| --- | --- | --- |
| 单位 | 全部深拷贝，required 再覆盖 | 覆盖层：写时复制 |
| 表层格 | 全部深拷贝 | 覆盖层：写时复制 |
| 格柱 | 从表层格重建，不复制源格柱 | 读穿后看到的是源格柱本身；需核实源格柱是否总等于表层格重建结果（`BattleGridService.cs:1789-1793` 会按坐标单独写格柱） |
| 临时边特性 | 深拷贝；下一序号重算为最大序号 + 1，不复制源计数器 | 需核实预览内是否新增临时边、序号差异是否可见 |
| runtime edge faces | 不复制，`runtime_edges_dirty` 默认 true，查询时按预览格子整图重建 | 现有 `BattleEdgeService.EnsureRuntimeEdgeFaces`（`:27-45`）只按单个 dirty 位整图重建，仓库中没有局部边失效。P1 对齐目标：预览未改动几何时只读复用根底层的有效缓存，整图重建 0 次；预览改动格子、格柱、临时边或临时边来源的存活状态后，在预览自有派生缓存中整图重建（与旧实现每次预览整图重建持平），不写真实状态。局部重建不属于 P1，另行立项。临时边投影按来源单位存活过滤（`BattleState.cs:1155-1159`），而 `MarkDead`（`BattleUnitState.cs:1019`）不会标脏，因此预览中打死临时边来源时必须由覆盖层判定为几何改动；旧实现的结果取决于首次边查询发生在死亡之前还是之后，按可见性变化登记。根底层缓存无效（冷缓存）时，在 AI 决策作用域入口（`ai/BattleAiScoreService.cs:272` 的 `BeginDecisionScope`）和玩家预览入口经正常查询路径预热真实状态的缓存，不让每个预览各自整图重建；边缓存属派生数据，`BattleAiMutationSnapshots` 当前不包含它 |
| 层叠屏障 | 不复制，预览内不可见 | 读穿后预览开始看到屏障，影响屏障裁剪与边界判定 |
| equipment target marks | 不复制，预览内不可见 | 部分 marked-target 处理（如 `BattleEquipmentTargetMarkResolver.cs:585-602`）会删除标记，不能穿透到底层 |
| objective state / final decision | 不复制 | 需核实预览路径是否读取 |
| timeline / environment / 攻击劣势标签 / 阵营 ID 列表 | 深拷贝 | 私有元数据 |
| `attack_roll_nonce` / `terrain_field_creation_sequence` / terrain mastery | 值复制 | 私有元数据，写入不得穿透 |
| `_next_cast_sequence` / movement geometry revision | 不复制，取新状态初始值 | 需核实预览是否分配施法序号；revision 作为缓存键时不能与底层冲突 |
| 日志、报告、晋升队列、队伍背包视图 | 不复制 | 预览不应写入；写入时应诊断而非静默丢弃 |

读入口中会初始化或规范化状态的操作必须转入预览拥有的派生数据，或先取得私有对象；读穿根底层时不得触发这些写入。已知点名项：

- `BattleUnitReadView.DuplicateEquipmentView()`（`core/BattleStateReadView.cs:249-250`）调用 `GetEquipmentView()`，后者在空值时写入 `equipment_view`（`core/BattleUnitState.cs:1595-1601`）。读穿时这个只读视图方法会写进真实战斗单位。
- `BattleState.GetPartyBackpackView()`（`:440-445`）在空值时写入。
- `BattleGridService`（`:1806`）与 `BattleEdgeService`（`:315`）的 `EnsureCellColumns` 按计数门禁整图重建格柱；`EnsureRuntimeEdgeFaces`（`:27-45`）写入边缓存。

只读路径对空值返回空视图而不初始化，派生重建只写预览自有缓存。格子内容修改只使相关格柱与查询缓存失效（格柱已有按坐标更新的 `SyncColumnFromSurfaceCell`），边缓存按上表处理，不调用全图 `SetCells` 重建。现有 grid/LOS 的惰性缓存尤其需要覆盖这一检查。

## required units 与分叉

1. 建立 required unit 的最终覆盖映射，保留当前按参数顺序后项覆盖前项的语义。
2. 同 ID 的来源、目标解析到同一个私有实例；调用方提供的投影优先于底层同 ID 状态。
3. 同一目标的多效果继续复用一个 working set，护盾损耗、状态移除和次数消耗顺序不变。
4. 读取只有两层：本分支覆盖、根底层，并优先应用本分支删除标记。`Fork` 把父分支覆盖中的对象、删除标记和私有元数据复制进子分支，可变对象深拷贝，不建立父子共享的冻结层。父分支在分叉后仍会继续写入：`ResolveDamagePreviewCoreSinglePath` 在豁免估算后，会对主 working set 再执行一次伤害（`Preview.cs:252`）。首轮不引入持久化容器。
5. 豁免成功/失败、保命成功/失败，以及平均/最小/最大伤害各有独立覆盖层。Fork 时复制父分支已经私有化的集合；对尚未私有化的根底层对象，子分支仍只在首次写入时复制。分支记录保存自己的 preview owner 和来源/目标 ID，分叉后按 ID 解析子分支对象，不携带父级的可变单位引用或只读句柄。概率为 10000 的唯一分支接替 working set 的现有行为保留。
6. 统一分叉入口：`BattleDetachedPreviewState.Create` / `BattleDamagePreviewWorkingSet.CreateDetached` 按“根底层分类与借用”识别来源状态。真实战斗来源建立根覆盖层；预览来源（含空根预览与 `CreateFullCopy` 产物）自动走 `Fork`：先确定 required units 的最终覆盖映射，凡 ID 在该映射中的单位只从 required 对象复制一次，不再先深拷贝父层同 ID 项；其余父层覆盖、删除标记和私有元数据深拷贝，继续使用相同的可空根底层。豁免分支（`Preview.cs:710/716`）与 `CloneFatalPreviewBranch` 传入的 required units 正是父层覆盖中的对象；若按“先拷父层、再应用 required”的顺序，每次 Fork 都会把它们复制两遍。required ID 在父层带删除标记时，以 required 对象重新加入并解除标记，与旧实现“先复制来源全员、再 `SetUnit` required”的结果一致。禁止把仍会继续写入的状态作为读穿底层。显式分支调用（豁免与 `CloneFatalPreviewBranch`）改用 `Fork`，嵌套装备触发（`BattleEquipmentSkillTriggerActionResolver.cs:281`）和持续伤害提前结算（`BattleDamageResolver.StatusTickAdvance.cs:61`）即使保留通用入口也得到同样的隔离保证。该规则从覆盖层改变 `Create` / `CreateDetached` 语义的同一次落地起生效。
7. 原地续算入口：`FromDetachedState`（`rules/BattleDamagePreviewResult.cs:53`）不复制，供 continuation 分支在自身状态上继续结算（`Preview.cs:341`）。覆盖层下这样做仍然正确，前提是传入状态由该分支独占；诊断构建拒绝没有 preview backing 的状态，防止原地续算写入根底层。分支的 Source/Target 按该分支 owner 与 ID 解析；合并时被丢弃的分支状态不再被其他分支引用。
8. 内部 continuation state 保留到该效果序列结束；同一 working set 内保留现有引用复用约定。内部连续状态与外部结果分开，在真正对外返回或投影的边界固化单位快照与数值事实，不携带可继续访问真实底层的预览状态，不在每个效果中途强制 snapshot。

`CreateFullCopy` 的产物在第 4、5 步落地后属于预览状态（见“根底层分类与借用”）。它读取预览来源时必须通过只读的合并键/对象枚举，把可见状态复制到新 owner；不得调用来源的 `GetUnitsTyped`、`GetCellEntriesTyped` 等可变枚举，先把来源预览全体私有化再复制一遍。完整副本的状态可见范围仍按侧状态表和调用方合同确定，不以“完整”之名新增旧入口未复制的屏障、标记等状态；地形 AI 随后显式补入屏障的行为需保留。

### 保命提交与概率回退的已核实边界

当前保命链在来源分支先检查可用（`BattleEquipmentAbilityRuntimeService.cs:2874-2881`），随后精确复制装备与次数状态；`TryCommitFatalPreviewAttempt` 转发的 `TryCommitFatalInterceptAttempt`（`rules/EquipmentAbilityUsageRuntime.cs:589-590`）首先复查可用性。在当前同步调用、可用检查通过、克隆内容相同且中间没有写入的条件下，提交失败的 unavailable 分支不可达，原“须先核实失败是否改动克隆”的待核实项关闭。正常路径不会发生 unavailable 的额外复制，不能把删除它计作已证实的性能收益。若保留防御回退，只在实际失败时从 active 重新 Fork，并赋予 `successPathProbability`；不预建这个分支，也不把“不可达”推广成对任意失败克隆均可安全复用的合同。

这个结论限于上述调用链，不推广为 helper 对任意输入都保证“返回 false 无写入”：持久次数的可用性查询会经 `FindEquipmentInstance` 调用 `BattleUnitState.GetEquipmentView`，后者在空值时会初始化容器（`:1595-1601`）。该输入在当前父级可用检查处已经被挡住；以后若改动前置检查、克隆完整性或提交顺序，必须重新验证失败快照和原子性，不能只凭 `:589` 的早返回推断。

统一 Fork 时同时修正防御回退的概率归属：失败分支在 `:2936` 的 `Add(active)` 携带整个父概率，而此时成功分支仍会继续，不能照搬。若保留该回退，须从 active 创建概率为 `failurePathProbability` 的独立分支；success unavailable 只携带 `successPathProbability`。只有分裂前已判定 unavailable 的 `:2884` 可以保留整个 active。每个候选处理后，继续与终结子分支的概率之和必须等于输入父概率；当前防御失败未证实可达，不把这项写成已观察到的伤害故障。

### 分支签名与合并

分支合并保留原始候选顺序、原始分支概率及既有概率求和/余量分配规则。余量归第一分支（`ReplaceContinuationBranches`），因此分组变化可能影响最终数值；验收分为两类，不能无条件要求所有场景保持旧的合并结果。

- 性能等价场景：预览可见状态及后续规则语义未改变，且旧签名足以区分会影响后续效果的状态。在这些场景中，合并分支数、稳定顺序、概率分配和最终结果必须与旧实现一致；增加键并集或改变遍历方式不能改变合并结论。
- 正确性修复场景：旧签名将单位、charges、WorldStep 相同，但格子、标记或其他后续可见状态不同的分支错误合并。新实现必须保留这些分支独立，将必要的分组、合并后概率以及后续结果差异单列为正确性修复，不计入性能等价收益，也不为通过旧断言而恢复错误合并。用明确 fixture 记录旧误合并、新分支状态和逐分支继续结算的预期结果；总概率及既有取整/余量规则仍须满足合同。

- 范围：根底层相同的分支之间，未进入任何分支覆盖且未被删除的对象必然相同。签名只需覆盖参与比较的各分支覆盖键与删除键的并集，每个键按所在分支解析（未改动的解析到底层，已删除的记录缺失）。不能只用本分支自己的改动键：某分支改过但结果与底层相同的单位，会和未改动的分支产生不同签名，丢掉本应保持的合并。当前 `ReplaceContinuationBranches` 逐个分支即时构建签名并查表，需改为两遍：先收集本批全部分支的键并集，再构建签名。对本批全部分支取并集是两两并集的超集，额外的键在两侧都解析到底层，不改变比较结论。
- 内容：目前签名主要覆盖 units 与 charges；若某条分支可以改变格子、标记或其他侧状态，必须把会影响后续效果的完整差异纳入签名，不能直接沿用原签名。
- 入口：签名与装备目标选择器的枚举必须使用只读入口，避免全量复制转移到签名计算。
- 不能证明等价的分支保留独立，并记录原因与分支数量；在性能等价场景中意外丢失合并仍属于未通过验收，不能把未知差异直接归为正确性修复。暂不以未经证明完备的哈希，或仅比较目标 HP 来判断分支等价。

## 实施顺序

1. 建立两层基线。新增独立编译期开关（拟名 `MagicEnablePreviewCopyDiagnostics` → `MAGIC_PREVIEW_COPY_DIAGNOSTICS`），在 Debug、Release 下均默认关闭，只在计数构建显式开启；默认正式构建不包含计数代码。借鉴现有 mutation diagnostics 的编译方式，不照抄其 Debug 默认开启的条件（`magic.csproj:6-11`）。计数包括单位/格子深拷贝、格柱创建/复制、签名单位序列化，以及 `BattleEdgeService.EnsureRuntimeEdgeFaces`（`:27-45`）触发的整图重建次数、处理格子数和生成边面数；根底层缓存复用与预览自有缓存的整图重建分开计数。第 4 步起再加只读句柄解析次数。新增独立 opt-in 的单次预览微基准，按下文矩阵验证每次调用的规模关系；保留 `tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs` 测量整体 AI 命令选择耗时与分配。两类输出都记录构建配置、复制计数，以及 `MagicEnableAiMutationDiagnostics` 和第 5 步借用诊断开关的实际状态。现有 AI runner 的三个场景均为 20×14，且运行整场战斗，不能单独证明每次预览的复制量与地图/无关单位数量无关。新增微基准不进入日常回归套件。
2. 拆入口并去重。
   - 新增一个显式命名的全量副本入口（如 `CreateFullCopy`），把 `BattleWindPushRules`、`BattleAiScoreService.TerrainFields`、`BattleCommandPreviewService` 和两个测试无条件迁过去。这样后续改变通用入口语义时，不会静默改变它们的隔离行为。命令预览的反应循环会写入该状态，并在其上嵌套创建 working set，必须在语义切换前离开通用入口；它能否回到覆盖层，在第 6 步验证后单独决定。
   - 全量副本读取预览来源时只用只读合并枚举；`TerrainFields.cs:64-65` 在克隆后显式复制屏障的步骤保留，不因拆入口而丢失。
   - 消除 required units 的重复克隆，补同 ID、投影覆盖及顺序回归。
   - 该步不声称已解决全场复制，性能收益预期可忽略。
3. 调用方分类，必须在第 4、5 步改变入口语义之前完成。按“当前复制点”的完整清单审查 `BattleDetachedPreviewState.Create`、`CreateFullCopy`、`BattleDamagePreviewWorkingSet.CreateDetached`、`FromDetachedState` 及两种重载的全部生产与测试调用方，逐项登记：
   - 来源类别：真实战斗、预览或 null；
   - working set 或结果存活期间是否继续写入来源；
   - 结果是否把分支状态带出调用；
   - 应走根覆盖层、Fork 还是全量副本。

   除装备授予技能、强制位移、地形比较和命令预览外，必须覆盖玩家侧每目标三份 working set、嵌套装备触发、持续伤害提前结算、保命链、豁免分支、continuation 原地续算，以及流星群无来源状态路径。流星群保留空根底层，不引入第三方光环可见性。测试调用方另查是否在 working set 存活期间修改 fixture 状态，这属于借用期间写根。需要全量副本的调用方在本步迁到第 2 步的独立入口，不做静默回退，也不宣称这些路径已按需复制。分类表随实现提交登记。
4. 与第 5 步作为同一次落地增加覆盖层，接通隔离不变量、只读句柄寿命和完整逻辑状态查询合同。处理范围包括：值/键查询、计数、增删替换与清理所有权、内部容器外露入口、读时写入口和对象同一性。同时移除 `BattleUnitReadView` 的隐式转换并按编译错误清单分类；伤害 working set 改走覆盖层。`Create` / `CreateDetached` 此时就必须按根底层分类自动 Fork，不能留下借用可变状态的中间版本。

   普通单目标伤害、连续效果、光环和范围计算的热点读取同步迁到只读入口，至少包括：
   - `CollectMitigationAuras` 对每个 ID 的 `TryGetUnitTyped`（`:1075-1078`）；
   - `BattleState` 内部无接收者前缀的读取：`_count_adjacent_enemy_units` / `IsAttackDisadvantage` 链（`:1547/1566`）、`:380/421/1157`；
   - 格子侧汇聚点：`BattleGridService.GetCell(state, coord)`（`:2621`）把 31 个调用行汇到可变 getter，拆成只读与可写两个 helper；攻击检定地形修正 `BattleAttackCheckPolicyService.CollectTerrainModifierCandidates`（`:771`）同类。普通伤害路径不经过 grid，这一项不影响普通路径的硬性验收；但风推、地形、命令预览与嵌套触发技能中的视线、寻路和范围查询，会沿查询路径逐个私有化格子。

   只把外部调用改成只读不算完成。边缓存按侧状态表落地：未改几何时复用根缓存，改动后在预览自有缓存整图重建；在 AI 决策作用域入口与玩家预览入口预热真实状态的边缓存。
5. 与第 4 步一起统一显式分叉调用，覆盖豁免、保命、第三方状态动作、嵌套技能和持续伤害提前结算。同一次落地还包括：
   - `CreateFullCopy` 产物改为空根、全部对象归本层所有的预览状态；
   - Fork 时 required ID 只复制一次；
   - `FromDetachedState` 加独占预览状态检查；
   - 新增借用纪元诊断开关；
   - 分支签名改为两遍构建的改动键并集。

   并验证分叉后父预览继续写入、继续通过旧只读句柄读取。步骤编号只用于分工，不代表可分别启用两种入口语义。
6. 验证后收尾。按第 3 步分类表复核留在全量副本的调用方；命令预览等是否回到覆盖层，属于单独变更，须重新跑对应回归。更新性能契约注释，含 `CreateDetached` 当前与实现不符的注释；若读写 owner 关系变化，再更新 context index 与当前实现文档。

## 验收

正确性：

- 性能等价场景中，普通伤害、护盾、多效果、豁免、保命次数及持续伤害的结果与旧实现一致。侧状态可见性变化（屏障、target marks、格柱来源等）与完整签名修复旧误合并的场景分别登记新旧差异和预期结果，不计入无条件的旧结果一致性断言。
- 一个分支的 HP、状态、装备次数或第三方单位变化不影响父分支、兄弟分支、下一候选或真实战斗。
- 先取得单位只读句柄，再将同一单位私有化并修改，原句柄必须看到新 HP/装备剩余次数；装备反应循环不得再次消费已扣减的次数。格子视图同样验证；同键替换、删除、重新加入后句柄与当前查询一致，父子分支各自的句柄只跟随所属分支。
- 只存在于底层的单位/格子在 ID 枚举、`Contains`、计数、索引及快照中一致可见；覆盖同键不重复，新增、删除、重新加入和清空后的这些查询仍一致，Fork 保留各自删除语义。
- 未私有化的第三方光环来源仍参与减伤；来源被覆盖或删除后，光环查询读取新状态。仅枚举来源 ID 不应触发全员深拷贝。
- 分叉后父分支继续写入，不影响已分叉子分支。
- 分别从真实战斗、覆盖层预览、`CreateFullCopy` 产物和 null 来源调用 `Create` / `CreateDetached`，验证根覆盖层、自动 Fork（两种预览来源）、空底层三种行为；嵌套触发和提前 tick 使用预览来源时不共享可变父状态。`CreateFullCopy` 对预览来源的读取不增加来源覆盖数量，也不改写来源内容；地形 AI 的显式屏障复制仍生效。
- 命令预览的授予技能反应循环中，trigger_skill 创建 working set 后同一循环继续写入 apply_status，已创建的 working set 及其结果不受后续写入影响。
- 借用纪元：诊断构建中，根状态经 BattleState 级写入口写入后，更早创建的覆盖层再读穿必须报诊断；直接修改对象的写入不在纪元覆盖范围内，由“预览结束后修改真实战斗”一条覆盖。
- `FromDetachedState` 在诊断构建中拒绝没有 preview backing 的状态；continuation 分支原地续算的结果与旧实现一致。
- Fork 时 required ID 只复制一次；required ID 在父层带删除标记时重新加入，结果与旧实现一致。
- `equipment_view` 为空的根底层单位，经 `DuplicateEquipmentView` 等只读入口读穿后，根单位字段仍为空；队伍背包视图同理。
- 预览未改动几何时复用根边缓存；预览中打死临时边来源后，预览内边查询不再包含该来源的临时边，根缓存与 dirty 标记不变。该项按可见性变化登记。
- 流星群两参数预览仍只包含来源/目标的去重集合；即使真实战斗另有减伤光环单位，也不能从无底层路径看见它。
- 玩家每目标平均/最小/最大三份提前 tick working set 各自连续推进且互不污染；保命候选每轮的输入/输出概率守恒。若保留提交失败防御回退，用可控失败验证它从 active 重新 Fork，状态快照与 active 相同，且仅携带对应子分支概率，不重新加入整个父概率。
- 性能等价场景中，合并分支数、合并顺序与概率分配不变；包含“改过但恢复为底层值”与“从未改动”的分支仍应合并。
- 正确性修复场景中，旧签名相同但后续可见侧状态不同的分支保持独立；用逐分支预期结果验证必要差异、概率总量及余量规则，不套用旧误合并的数量或伤害断言。
- 保留 required 投影覆盖、来源等于目标、临时墙/屏障、地形和占位查询语义。
- 对读穿格柱执行替换、删除、批量替换、清空和预览释放，真实战斗与其他分支的格柱内容保持不变。mutation snapshot 必须逐层比较 `timed_terrain_effects`（含元素内容）、`prop_ids`、`terrain_effect_ids` 的完整内容与顺序，不能只比较键或格柱数量；覆盖 `SyncColumnFromSurfaceCell` 的实际写入链。
- 连续执行预览及预览中途异常后，完整 mutation snapshot、RNG 计数和事件批次保持预览前状态；snapshot 直接读取根自身的容器，不经过预览合并视图。runtime edge faces 属派生缓存，不在 mutation snapshot 中，另行验证预览前后根状态的边缓存与 dirty 标记未被预览改写。
- 预览结束后修改真实战斗，不改变已经返回的预览结果。

优先扩充并运行现有 `run_equipment_ability_preview_integrity_regression.cs`、`run_equipment_fatal_intercept_runtime_regression.cs`、`run_battle_ai_mutation_guard_regression.cs`、`run_battle_damage_preview_range_contract_regression.cs`，补充只读句柄先读后写、格柱清理所有权、完整查询/增删、根底层分类与自动 Fork、借用纪元、`FromDetachedState` 独占检查、Fork 去重、命令预览反应循环、读时写入口、临时边来源死亡、空底层、全量副本只读来源、光环来源可见性及两类分支合并回归，再按实际改动补持续伤害、位移和地形回归。修改 C# 后先 build，再串行运行 Godot。

性能：

- 无第三方反应的普通单目标伤害：工作集初始化只复制来源/目标的去重集合；深拷贝格子数和格柱重建数为零。分支内部可能复制这份小集合，不承诺整次预览固定只有两次复制。
- 在相同命中/效果条件下增加无关单位或扩大地图，普通路径与固定分支路径在初始化、后续计算、结果固化每一阶段及整次调用的单位/格子深拷贝、格柱创建/复制和签名序列化数量，都不随整场规模增长。光环循环逐个使用可变 getter 导致的全员复制必须使验收失败，即使初始化只有两份。合法性、视线、范围与光环查询仍可能需要扫描，不能据此承诺总耗时为 O(1)。
- 第三方反应只增加实际需要可写访问的单位或格子副本；真实范围效果允许随实际影响范围增长。
- 固定构建、warmup、样本和场景，比较总预览时间、总 AI 选择时间、分配字节、复制计数及签名序列化计数。不用 7 月历史基线计算此次收益，不预先承诺加速倍数。
- 固定分支 fixture 中，每次 Fork 对 required ID 只产生一次单位复制。
- 只读句柄解析次数记入诊断计数；AI baseline 单列非预览路径的前后对比，作为整体证据，不设硬阈值。

### 单次预览微基准矩阵

以下为待实现的 opt-in 验收，不是已存在的 runner 或已取得的测量结果。每个测量样本只执行一次固定预览请求，统计单位为一次调用；整场 AI 选择次数和候选数量不进入这个分母。

| 维度 | 固定或变化方式 |
| --- | --- |
| 地图规模 | 20×14、30×18；保持来源/目标及相关地形位置不变，只扩展无关区域。 |
| 无关单位数量 | 0、16、48；与地图规模做笛卡尔组合。新增单位无装备光环、标记、状态或其他会改变该预览的条件，且不改变相关占位、距离和视线。 |
| 边缓存前置条件 | 主矩阵在计时外准备有效根底层边缓存，验证预览复用；另列根底层未准备边缓存且确实触发边查询的冷缓存样本，报告首次构建成本，不能把主矩阵内的重复重建当成扫描或混入 warmup 隐去。 |
| 普通路径 | 固定来源、目标、单段无豁免非致死伤害，无第三方反应；验证普通工作集初始化与完整一次预览。 |
| 分支路径 | 独立固定 fixture 覆盖豁免成功/失败，以及会产生多条 continuation 并执行下一效果的保命链。保持每组的效果、概率、HP、护盾与分支数不随两个规模维度变化，确保签名计数不是因路径未触发而恒为零。 |

先在计时区间外确认同一 fixture 的全部规模组合具有相同预览结果；不一致时先修正“无关”数据或定位正确性差异，不能继续当作性能样本。fixture 构造、mutation snapshot、结果断言和清理放在计时区间外；每次调用从相同输入开始，不把前一次 working set 的变化带入下一次。

每个组合使用固定 warmup、测量批次与每批样本数，并在报告中记录这些参数、构建配置及三个诊断开关（复制计数、AI mutation、预览借用）的实际状态。按调用分别记录工作集初始化、后续效果/分支计算、对外结果固化三个阶段的单位/格子深拷贝、格柱创建/复制、签名单位序列化数量，以及整图边重建次数、处理格子数与生成边面数（根缓存复用与预览自有缓存重建分开）；完整预览记录分配字节、平均/p50/p95 耗时。两份来源/目标的初始化目标只约束初始化阶段，不能把最终结果固化产生的复制隐去，也不能据此宣称整次预览仅复制两次。

硬性验收以逐次调用计数和结果一致性为准，以下条件必须同时满足：

- 普通路径初始化只复制来源/目标的去重集合；整次普通预览的格子深拷贝与格柱创建/复制均为零。
- 普通路径与固定分支 fixture 的初始化、后续计算、结果固化三个阶段分别比较，并比较整次总量：单位/格子复制、格柱创建/复制、签名单位序列化数量在地图规模 × 无关单位数量的整个矩阵中保持不变。不得只核对初始化；`CollectMitigationAuras` 或 `BattleState` 内部枚举造成的全员复制直接判失败。
- 根底层边缓存有效且预览未改动几何时，整次预览的整图边重建次数为零。改动几何的预览在预览自有缓存中整图重建，次数单列、不随无关单位数量变化，且不修改根底层缓存。冷缓存样本单列其处理格子数、生成边面数与耗时，不宣称该样本的派生成本与地图规模无关。局部边重建不属于 P1 验收。

完整预览可能仍扫描地图/单位，因此不要求总耗时或所有临时分配恒定。计数开启的构建用于解释成本；复制计数在 Debug/Release 均默认关闭，计数微基准须显式开启，计时比较须使用前后相同的诊断配置。最终耗时再在关闭复制计数的同配置构建上验证，并记录 mutation 与借用诊断的实际状态，避免把开关差异或计数开销混入收益。

现有 AI baseline 只承担整体证据：在前后相同场景下比较每次命令选择的耗时分布、分配及整场完成情况。整场调用量和复制总量另列，不用它们替代上述单次预览规模验收。

## 风险边界

主要工作量在现有可变 getter、值/键查询、枚举、写入入口、清理所有权、内部容器外露和惰性派生数据的收口，不能只修改 `Create`。本次静态搜索复现带点接收者前缀的 376 个匹配行 / 133 个文件；用词边界替代点前缀、覆盖内部无接收者调用后，是 518 个匹配行 / 138 个文件。`rg -c` 数的是匹配行，同一行多个调用只计一次，且包含同名方法及无点搜索中的声明；这不是精确调用次数，也不是迁移工作量的上限，更未覆盖完整查询合同的全部入口。裸删点前缀而不加词边界会额外匹配更长方法名的后缀，不是这里的统计口径。

以下命令在仓库根目录执行，记录匹配行和文件数（当前工作树，2026-10-05）：

```powershell
$previewNames = '(GetUnit|GetAliveUnit|GetCell|TryGetUnitTyped|TryGetCellTyped|GetUnitsTyped|GetUnitEntriesTyped|GetCellEntriesTyped|Units|AliveUnits|Cells|UnitEntries|CellEntries)\('
foreach ($previewPrefix in @('\.', '\b')) {
    $previewCounts = @(rg -c --glob '*.cs' ($previewPrefix + $previewNames) scripts)
    $previewLineCount = ($previewCounts | ForEach-Object {
        [int](($_ -split ':')[-1])
    } | Measure-Object -Sum).Sum
    [pscustomobject]@{
        Prefix = $previewPrefix
        MatchingLines = $previewLineCount
        Files = $previewCounts.Count
    }
}
```

遗漏 ID、数量、存在性、清理或增删语义会破坏正确性，即使没有直接写入真实状态。只有完整读写合同、句柄寿命、内部容器和对象同一性已验证后，继续使用保守私有化入口的纯读调用才可归为性能遗漏；热点遗漏仍须按全阶段硬性计数判定失败。实施中必须证明所有从底层进入可写规则的对象都已私有化，所有清理对象都由本分支拥有。对外结果中的 continuation 生命周期也需要收口；不允许用跨决策缓存延长对真实状态的借用。借用纪元诊断只覆盖 BattleState 级写入口，直接修改对象的写入仍依赖 mutation snapshot 与回归，不能把纪元检查通过当作借用安全的完整证明。

范围外清理：`runtime/BattleChargeResolver.cs:912-958` 的 `DuplicateStateForPreview` 当前全仓库只有定义、没有调用方，是另一套未使用的全场克隆。可另行删除，不计入本方案生产调用迁移或性能收益；本次只记录，不修改运行时代码。

本方案不新增存档字段、旧格式兼容逻辑、技能 ID 分支或新的评分公式。尚未实施，代码和实测数据决定最终是否通过验收。
