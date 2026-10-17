# 装备模块架构分析与 Claude 独立复审材料

本材料汇总用户提供的装备模块架构报告、Codex 对当前代码的核实结论，以及需要 Claude 独立复审的争议点。原始报告全文保留在文末，前面的核实结论与改进建议不替代原文。

Codex 的主要判断是：原报告发现了可变状态外露、换装编排重复、隐藏接口依赖等真实架构债务，但部分故障推断缺少可达调用链证据。原方案中“需求只看非装备属性”和不加约束的惰性刷新会改变现有规则或时序，不能作为纯架构整理直接实施。Claude 应同时审查原报告和 Codex 的判断，允许推翻任一方。

## 审查范围与证据边界

| 项目 | 内容 |
| --- | --- |
| 整理日期 | 2026-10-17，Asia/Shanghai |
| 仓库 | `E:\game\magic`，Godot 4.6 C# |
| 分支与 HEAD | `main`，`7374e9bbcbfe405bb7e08591ddc8f6f5d71c7d9b` |
| 实际审查对象 | 当前磁盘工作区，包含大量已修改与未跟踪文件；不能仅检出上述 HEAD 就认为复现了本轮审查对象 |
| 原始材料 | 用户附件 `已粘贴的文本.txt`；作者身份及其具体审查版本未由附件证明 |
| 原附件 SHA256 | `5E066EE0345688C384E0A3E6A36F0099319B44C03FEB95A89CB305B00B19F646` |
| 本轮授权 | 分析与复审材料整理，不包含修改装备实现 |
| 已有证据 | 当前源码、生产内容、调用链、现有测试的断言与当前设计文档 |
| 未执行 | 本轮没有运行 build、Godot 回归、完整测试、原生实战或存档重载验收 |

本文代码路径均相对于仓库根目录，`文件:行号` 是当前查阅定位。工作区可能继续变化，复审时应通过方法名与调用关系重新定位。测试文件存在或包含某条断言，不代表本轮执行通过。

先读取 `AGENTS.md` 与 `docs/design/project_context_units.md`。主要上下文是 CU-10 装备仓库、CU-11 成员状态、CU-12 角色桥接、CU-15 战斗编排、CU-16 战斗规则；实例生成与回写涉及 CU-02。

## 可直接交给 Claude 的复审请求

> 请对本文件中的原始报告和 Codex 核实结论进行独立复审，重点检查装备模块与人物交互接口、状态所有权、换装规则、实例流转、同步刷新和事务边界。
>
> 当前任务是只读审查，不实施重构。不要把原报告或 Codex 的判断视为已确认事实。请追踪生产调用方、共享规则、实际写入对象及异常退出路径；区分正常输入可达故障、损坏或手改状态下的故障、未来扩展风险和纯维护问题。
>
> 对争议结论给出支持或反驳的 `path:line`、调用链、必要前提与最小反例。特别复查“需求只看非装备属性”“全部写入收编进 PartyEquipmentService”“事件化或惰性刷新”“统一创建必抽词条”“机械改用仓库 batch commit”是否改变玩法、状态归属或执行时序。
>
> 输出优先级排序的 findings，再给逐项判定表和修订后的改进顺序。若 Codex 关于当前故障不可达、已有共享规则或现有校验的判断不成立，请直接指出。没有找到反例时，只说未证实，不推导为绝对安全。
>
> 如需运行验证，先说明验证目标并遵守仓库规则：C# 变更后先 build，序列化共享 build/Godot 输出，不修改正式存档，不清理无关或 Git 忽略的生产媒体。静态证据、测试源码、实际执行结果和原生验收应分别报告。

## Codex 认为最重要的四项修正

### 装备需求规则不能在解耦时改变

**[P1，方案风险，C04]** `scripts/systems/inventory/PartyEquipmentService.cs:351` 当前先调用 `DuplicateWithoutOccupiedSlots`，移除候选最终占槽会替换的旧装备，再计算稳定属性。候选装备自身没有加入该视图，其他不冲突装备仍参与属性、trait 和套装计算。

例如基础力量 17、非冲突护符提供力量 3 时，可以满足力量 20 的武器需求；如果力量 3 来自被替换的旧武器，则不能通过。新武器自己的力量加成同样不能自举。这是现有测试明确表达的契约，不只是注释：`tests/equipment/run_party_equipment_regression.cs:734`，其中 `:827` 验证非冲突装备贡献，`:863` 验证候选不能自举。

因此，改为“完全不含装备修正的属性”会改变规则。可以抽出纯属性投影服务来整理依赖，但输入仍须包含移除被替换项后的装备视图。预先计算一份统一的“非装备属性”快照不能等价替代该输入。

### 不同生命周期应有不同的受控写入口

**[P2，方案风险，C01]** 初始化、玩家换装、战斗内换装、摧毁、战后回写不是同一种操作。公开可变状态确实需要收紧，但不能据此要求所有路径执行一次仓库换装命令。

原报告引用的 `scripts/systems/game_runtime/GameRuntimeBattleWritebackService.cs:297` 是在候选队伍副本内赋值；`:301` 校验候选状态，`:305` 才正式应用。`:321` 起检查实例归属、重复 ID 和仓库容量等。它没有重新执行全部穿戴需求与槽位兼容检查，但也不是“无校验覆盖正式成员”。

初始授予不必先塞进仓库再取出；摧毁不能变成卸下后返还仓库；战斗操作不能提前修改持久装备。适合统一的是底层规则和受控写权限，各生命周期保留明确的提交入口。

### 投影刷新承担同步副作用

**[P2，方案风险，C05/C06]** 持久装备、战斗独立装备、派生投影分别属于不同生命周期，不应统称为三个同时竞争的真相。

`scripts/systems/battle/runtime/BattleUnitFactory.cs:396` 的刷新除了重建属性、trait 和装备能力，还会清理失去来源的标记及状态。正式换装在 `BattleChangeEquipmentResolver.cs:213` 安装战斗装备和背包后同步刷新；耐久摧毁通过 `BattleEquipmentTargetMarkResolver.cs:680` 同步刷新。

如果把处理延后，后续同步伤害或装备反应可能继续读到已消失来源。若让普通 getter 惰性重建正式状态，预览和 AI 查询可能发生写副作用。可接受的方向是把装备变更和同步刷新收进同一提交操作，返回前完成全部必要清理；版本号可用于检测遗漏，但不是遗漏写入入口的自动补救。

当前调用链没有发现已证实的漏刷入口；这不证明未来新增入口不会遗漏。同步约束也应以当前代码核对，索引定位为 `docs/design/project_context_units.md:718`。

### 回滚脆弱性与当前可达的数据丢失应分开

**[P2，证据不足，C10]** `scripts/systems/inventory/PartyEquipmentService.cs:465` 的失败分支只恢复当前被替换项，没有恢复此前已经移走的全部项，并忽略新实例再次入库的返回值。这是值得整理的防御性缺口。

但 `scripts/systems/inventory/PartyWarehouseService.cs:583` 对已有非空稳定 ID 的实例直接入库并成功返回，不会因容量或 ID 分配失败而返回 false。当前正常换装使用这类实例，容量由前面的批量预览检查。因此“第 N 项因容量入库失败，导致装备丢失”尚未建立合法生产输入下的触发链。

`EquipItemTyped` 在内部重新执行预览，然后同步提交，没有发现异步挂起或生产回调修改装备的插入点。因此“预览和执行之间无锁”本身不能证明当前存在 TOCTOU。Claude 应继续查找重入、异常、其他合法写入口或共享对象别名，不能把这项静态判断当作安全证明。

## 原报告逐项判定

状态说明：“属实”指所述代码事实成立，不自动等于高优先级故障；“部分属实”表示事实与推断混合；“未证实”表示本轮没有建立实际触发证据；“不成立”限于表中指出的具体主张。

| ID | 原报告主张 | Codex 判定 | 当前证据与边界 |
| --- | --- | --- | --- |
| C01a | `PartyMemberState.equipment_state` 是 public 可变字段 | 属实，封装债务 | `scripts/player/progression/PartyMemberState.cs:54`；不仅字段可替换，部分 getter 还返回内部可变 entry/instance。 |
| C01b | 建卡、恩惠、招募绕过装备需求校验 | 部分属实 | `GameSession.CharacterCreation.cs:572`、`GameSession.StartingBoons.cs:108`、`RecruitmentService.cs:335` 直接创建并装入实例；类型和槽位检查不等于人物需求检查。当前检查到的相关初始内容没有装备需求，但未来加入合法需求配置可暴露缺口。是否允许初始授予豁免需明确产品契约。 |
| C01c | 战后赋值与战斗摧毁属于无校验绕过 | 表述失真 | 战后在副本上校验再提交；摧毁是独立战斗状态操作，并通过 typed 事件触发刷新。两者不能直接套用仓库换装不变式。 |
| C01d | `GetEquipmentState` 没有生产调用，接口名存实亡 | 不成立 | `PartyEquipmentService.cs:191` 经 `GetEquippedEntriesTyped` 使用，后者由 `GameRuntimeFacade.cs:916` 调用。没有外部直接调用不等于没有生产用途；返回 live 可变态才是值得解决的问题。 |
| C02 | 属性上下文的 `equipment_state` 实际是 modifier 列表 | 属实，P3 | `scripts/systems/attributes/AttributeSourceContext.cs:25`、`AttributeService.cs:146`。改名 `equipment_modifiers` 合理，不涉及玩法调整。 |
| C03 | 战斗与队伍各有一套换装实现，仅靠门禁保证一致 | 部分属实 | 提交编排、部分校验与重载重复；但已共享 `EquipmentRules`、`ItemDefinition`、`EquipmentRequirementDefinition.CheckResult` 和稳定属性投影。尚未发现当前合法性分叉。 |
| C04 | 需求校验有回调依赖，应改为非装备属性 | 依赖存在，建议不等价 | `CharacterManagementModule.cs:578` 会借助装备 modifier、trait 与套装计算；回调返回的装备视图不含候选和被替换项。依赖环不是无限递归，也不是候选自举。 |
| C05 | 三层副本和手动刷新构成三层真相，读投影与扫 view 冲突 | 部分属实 | 多层状态和手动刷新存在，但分别是持久 owner、本场战斗 owner 和派生结果。usage/耐久读取实例与能力查询读取投影回答不同问题，不能仅凭来源不同判为不一致。本轮未发现正式入口漏刷。 |
| C06a | 0 耐久时清槽，party 尚未回写，构成错误窗口 | 未证实为故障 | 清槽属实，战斗与持久状态暂时不同是既有隔离。必须找到战斗中错误使用旧 party 装备的实际消费者，才能证明串读故障。 |
| C06b | 销毁只有 report，依赖实例 ID 扫描自然回收 | 不准确 | 存在 `EquipmentDurabilityEventResult`，进入 `AttackEffectResolutionResult.EquipmentDurabilityEvents` 并驱动刷新。持久结果是装备从写回状态消失；`CollectPersistentEquipmentInstanceIds` 用于 ID 分配去重，不是回收 owner。 |
| C07a | trait mint 与稳定 ID 的契约分散，空 ID 时静默跳过 | 事实成立，风险须分层 | `EquipmentTraitRollService.cs:46` 对空 ID 返回；正式 caller 先分配稳定 ID，临时掉落延后抽词条有测试契约。不能据此断言当前已漏抽词条。 |
| C07b | 三个 ID allocator 会造成正常流程实例冲突 | 未证实，原推断过重 | `GameSession.cs:983` 与 `GameSession.UniqueEquipment.cs:98` 共用持久序号；生产仓库注入 session allocator。本地 allocator 是未注入时的路径。全持久位置的跨域去重仍可独立审查，尤其手改序号和唯一池。 |
| C08a | 大量复制导致多个 canonical owner | 不成立为一般结论 | 深拷贝服务于战斗隔离、预览、快照与转移，实例 ID 承担值身份。真正的封装缺口是 getter 逸出 live 可变对象；不应为消除复制而共享同一实例引用。 |
| C08b | Godot Dictionary 与 plain 存档编码并行维护 | 属实为维护风险 | `EquipmentInstanceState.cs:86`、`:100` 和 `PartyState.SaveSnapshot.cs:318` 有相关路径。尚未发现当前字段漂移导致实际数据错误，不应写成已发生存档故障。 |
| C09 | 同一 PartyState 的多套服务导致 serial、背包分裂 | 多实例属实，故障未证实 | facade 与角色模块各有服务，但生产 setup 共享 `PartyState` 并注入同一 allocator；并非各自维护独立库存。fallback 构造和所有权表达仍可收敛。 |
| C10a | displaced 入库失败不完整回滚，可能丢新实例 | 分支脆弱，正常触发未证实 | `PartyEquipmentService.cs:465` 确实未完整恢复；`PartyWarehouseService.cs:583` 对非空稳定 ID 当前直接成功。应补真实触发条件或明确作为防御性改进。 |
| C10b | preview 后无锁造成 TOCTOU | 未证实 | `PartyEquipmentService.cs:440` 在执行内部同步重新预览。需要证明线程、重入或别名写入能穿过该边界；缺少锁不等于已有竞态。 |
| C10c | getter 会补建装备状态 | 属实，低风险设计问题 | `PartyEquipmentService.cs:191`、`:569`；正常成员默认非空，合法解码拒绝无效状态。getter 应尽量只读，修复应明确放到初始化或恢复入口。 |
| C11 | 字符串错误码分散维护 | 基本属实，P3 | 服务和展示层依赖字符串，可改领域枚举并在边界映射。`SettlementShopService.cs:795` 处理仓库删除错误，不是重复实现全部换装错误契约。 |

表中仅写类文件名的项，可从后面的源码索引或 `rg --files scripts` 获取完整路径；所有主张均应追踪正式消费者，而不是根据类名判断。

## 次要架构主张

| ID | 主张 | Codex 判定与建议 |
| --- | --- | --- |
| S01 | 伤害 resolver 通过 `as/is` 获取额外装备能力接口 | 属实，P2 维护债务。`BattleDamageResolver.Charges.cs:25`、`:46`、`EquipmentSpell.cs:13` 等依赖具体 provider 兼具其他接口。当前 composition root 提供了这些能力，但换实现或测试替身时可能静默降级。应显式注入或声明组合契约，并明确哪些能力可选。 |
| S02 | `IBattleRuntimeCharacterGateway` 混合查询与写入 | 属实，P2 权限面问题。定义在 `scripts/systems/battle/rules/IBattleRatingCharacterGateway.cs:88` 附近；`GetPartyState/GetMemberState` 与资源、死亡、奖励写入共存。可按消费者拆查询与写入能力，但仅拆接口而继续返回 live 对象不能完成只读约束。 |
| S03 | 多处 `new BattleEquipmentDurabilityResolver()` 违反组成边界 | 不能据此判错。该 resolver 没有实例状态，AI 与预览使用同一算法。共享实例可作为风格整理，但没有已证实生命周期或规则分叉问题。 |
| S04 | `BattleUnitState/BattleUnitReadView` 两份大段孪生校验 | 属实，P2 维护债务。`BattleChangeEquipmentResolver.cs:300` 与 `:482`，需求规则也有近似重载。可转成共同的只读输入再调用纯规则，不应为消除重载向只读端暴露可变单位。 |
| S05 | 槽位词表写在代码中违反 JSON authoring 边界 | 不成立。固定 schema 词表由 typed 规则拥有，见 `project_context_units.md:29`；JSON 配置物品到槽位的绑定。中文 label 归属可作为本地化问题讨论。 |
| S06 | `EquipmentDropService.RollDrops` 是空桩 | 属实，P3。`scripts/systems/inventory/EquipmentDropService.cs:39` 恒定空结果，未找到调用方；正式流程使用 `RollItemInstances`。可删除未使用 API，不能据此认定正式掉落为空。 |
| S07 | `drop_luck` Release 没有钳制 | API 自身只有断言，但正常生产属性读取已在 `scripts/player/progression/UnitBaseAttributes.cs:157` 钳制到 -6 至 +5。需要新的非法输入入口才能证明当前生产故障。 |

## 改进方案修订

### 优先收紧状态写权限

建立真正只读的装备查询面，同时限制字段替换、槽位修改、实例内容修改的入口。不能仅给 `EquipmentState` 加一个接口，却继续返回可修改的 `EquipmentEntryState`、`EquipmentInstanceState`、trait 列表或 usage 列表。

`scripts/player/equipment/EquipmentState.cs:21` 与 `:27` 返回内部实例或 entry；`EquipmentEntryState.cs:7` 与 `:14` 又公开嵌套可变对象。这比“外部直接读取字段次数很多”更能说明需要收紧的边界。

| 操作 | 应拥有的写入范围 | 不应混入的语义 |
| --- | --- | --- |
| 初始创建与招募授予 | 创建完整实例并放入初始槽位，执行明确的初始需求策略 | 不必伪装成仓库提取交易 |
| 战斗外换装 | 角色装备与共享仓库之间的完整实例转移 | 不修改战斗独立状态 |
| 战斗内换装 | 本场装备与本场背包、AP、同步派生刷新 | 不提前提交到持久角色 |
| 装备摧毁 | 移除本场装备、同步清理失效来源、记录 typed 结果 | 不返还仓库，不套用玩家卸装命令 |
| 战后回写 | 汇总并验证候选队伍，统一提交或回滚 | 不重新创建实例，不自动重抽词条 |
| 读档恢复 | 当前 schema 的严格解码与状态恢复 | 不调用随机创建逻辑，不新增未经确认的旧档兼容 |

### 共享换装计算而非合并全部提交逻辑

可以提取 `EquipmentChangePlan` 或同等纯规则，统一目标槽位、占用槽、被替换项、需求输入、实例归属和容量变化。该名称是改进建议，不是当前已存在类。

队伍与战斗分别在自己的状态 owner 上应用计划。保留“移除被替换项、排除候选自举、允许其他装备贡献、排除临时战斗属性”的现有需求契约。不要为去除回调直接替换成非装备属性。

### 装备变更返回前完成同步刷新

把换装、摧毁与来源失效清理收进明确的操作边界，降低调用方遗漏刷新步骤的机会。事件只可承担有明确顺序的同步通知，不能未经验证改为延迟队列。

版本号首先用于检测投影是否与装备一致。若进一步采用惰性计算，必须定义分支状态、缓存所有权、失效依赖与只读查询合同，证明预览和 AI 不会更新正式单位；不能只给装备数量或槽位加版本就假定 trait、usage、状态来源等全部自动一致。

### 工厂区分创建策略与实例转移

统一分配 ID、确定稀有度、初始化耐久和词条的入口是合理方向，但需要明确创建策略：临时掉落、无随机词条的起始装备、随机取得装备、固定世界唯一装备等。

“完整”应指符合该创建策略的契约，不代表每个实例都有随机词条。稳定 ID 前延后词条生成、固定装备无随机词条和既有实例转移不重抽，都有现有测试或内容约束。恢复存档、复制快照和转移位置必须保留实例身份及全部持久字段。

### 事务必须转移完整实例

不能直接将当前装备预览的条目传给 `CommitBatchSwapEntriesTyped`。`PartyEquipmentService.cs:392` 构造的入库条目只有 `ItemId + InstanceId`，没有完整 `EquipmentInstance`；`PartyWarehouseService.cs:647` 根据是否存在完整实例选择分支，`:705` 的普通分支会重新创建。

正确方向是把装备与仓库的变更纳入同一事务：在副本上执行完整实例转移，验证后统一发布，失败时恢复全部参与状态。成功转移必须保留 ID、稀有度、耐久、词条、使用次数和持久计数。若要通过注入失败来验证原子性，应明确这是新事务的故障测试，不冒充当前生产已可达故障。

### 最后处理低风险治理事项

在上述契约稳定后，再统一服务组成与所有权、收敛默认自建服务路径、改名 modifier 字段、引入领域内错误枚举、显式注入额外能力接口、删除死桩并合并孪生校验。不要将这些整理包装为已经修复了当前未证实的运行故障。

## Claude 应重点挑战的问题

1. C04 的“被替换项不计、候选不计、非冲突装备可计”是否在 party、battle、UI preview 和执行端都一致？套装阈值与装备 trait 是否可能形成遗漏的自举或差异？
2. C10 中“正常输入下 deposit 失败未证实”是否遗漏了重入、异常、live 引用被修改、零 ID、错误 item definition 或其他生产调用？如果存在，请提供最小调用链与输入，区分是否必须先破坏状态不变式。
3. C05/C06 的战斗隔离是否真的被所有相关消费者遵守？有无战斗内读取 party 旧装备，从而影响伤害、被动、usage、展示或结算的实际路径？
4. 战后候选验证覆盖了什么、缺少什么？缺失的检查是否应由上游拥有，还是确有合法输入可穿透到错误持久状态？不能把“有部分校验”夸大成“全部规则都校验”。
5. 多服务实例是否存在遗漏的 setup/rebind、错误 allocator 注入或 battle backpack 绑定？目前共享状态的结论是否适用于全部正式构建入口？
6. world unique 与 session 共享序号能否覆盖全部持久位置？有无正常操作会回退序号、绕过唯一池或生成重复实例，而不依赖手改存档？
7. 如果引入只读接口、共同换装计划和实例工厂，是否只是换了 API 外壳而继续泄露 nested mutable 对象？是否不必要地扩大了依赖方向或把本场战斗状态交给持久服务？
8. 原文“短期不会出事故”和 Codex“当前未发现可达故障”各自有什么证据限度？最终结论应避免把未发现问题等同于安全保证。

## 验证矩阵与现有测试定位

以下为测试源码定位，不是本轮 PASS 记录。Claude 可先检查断言是否真正经过正式入口；若后续实施修复，再选择与改动匹配的执行验证。

| 验证目标 | 现有入口或需要补充的证据 |
| --- | --- |
| 需求排除旧装备和候选自举，允许非冲突装备 | `tests/equipment/run_party_equipment_regression.cs:734` |
| 战斗需求与稳定属性、临时战斗加成排除 | `tests/battle_runtime/runtime/run_battle_change_equipment_requirement_regression.cs`；`tests/battle_runtime/rules/run_battle_equipment_requirement_rules_regression.cs` |
| 战中隔离与战后换装写回 | `tests/text_runtime/commands/run_battle_equipment_text_command_regression.cs:687` |
| 摧毁后能力、mark、status 立即移除 | `tests/battle_runtime/runtime/run_executioner_axe_weapon_ability_regression.cs:830` |
| typed 摧毁事件与零耐久清槽 | `tests/battle_runtime/skills/run_spell_disjunction_equipment_durability_regression.cs` |
| 词条生成时机、既有实例入库不重抽 | `tests/equipment/run_equipment_trait_roll_regression.cs` |
| 临时掉落延后词条生成 | `tests/equipment/run_equipment_drop_service_regression.cs:72` |
| 初始装备普通品质、满耐久、无随机词条 | `tests/runtime/persistence/run_game_session_random_start_skill_regression.cs:199` |
| 仓库批量操作失败不部分提交 | `tests/warehouse/run_party_warehouse_batch_swap_regression.cs`；不能由此推断装备与仓库跨 owner 事务已经被同一测试覆盖 |
| 完整实例在换装、卸装、存取间保留字段 | `tests/equipment/run_party_equipment_regression.cs` 的实例 ID、稀有度、耐久与存档往返用例；新 usage/counter 字段需单独核对覆盖 |
| 玩家装备被摧毁后结束战斗并重载存档 | 本轮未找到覆盖完整连续路径的单一端到端回归；应明确是否需要补充，不认定已有持久化故障 |
| 初始授予带需求装备时的处理 | 明确 starter/recruit/boon 的需求策略后，以有需求内容验证成功和拒绝路径，不能只验证当前无需求装备 |
| 新事务的后段失败原子性 | 若实施事务改造，覆盖两件以上被替换装备、失败后完整恢复及原实例所有字段保留 |
| 查询不污染正式状态 | 若实施只读门面或版本缓存，覆盖保留旧 read view、detached preview、AI 查询、分支刷新与正式状态不变 |

## 关键源码索引

| 文件 | 复审定位 |
| --- | --- |
| `scripts/player/progression/PartyMemberState.cs` | `:54` 装备字段；复制与解码路径 |
| `scripts/player/equipment/EquipmentState.cs` | `:21` 实例 getter、`:27` entry getter、`:47` 设置、`:199` 附近移除占槽副本 |
| `scripts/player/equipment/EquipmentEntryState.cs` | `:7` 嵌套可变字段、`:14` live instance getter、`:16` 设置时复制 |
| `scripts/player/warehouse/EquipmentInstanceState.cs` | `:53` 起实例字段、`:86` Godot 编码、`:100` plain 编码 |
| `scripts/player/equipment/EquipmentRequirementDefinition.cs` | `:26` `CheckResult`，职业、体型与稳定属性需求 |
| `scripts/systems/inventory/PartyEquipmentService.cs` | `:191` 查询、`:351` 需求、`:392` batch preview 条目、`:440` 执行内预览、`:465` 转移和失败路径、`:569` 补建状态 |
| `scripts/systems/inventory/PartyWarehouseService.cs` | `:82` setup、`:583` deposit、`:647` 完整实例分支、`:705` 普通创建分支、`:722` 仓库副本事务、`:1076` allocator |
| `scripts/systems/progression/CharacterManagementModule.cs` | `:353` 服务 setup、`:578` 指定装备视图的属性源、`:1146` 稳定属性快照 |
| `scripts/systems/progression/CharacterTraitService.cs` | `:48` trait 聚合与 override、`:134` 身体装备有效性 |
| `scripts/systems/attributes/AttributeSourceContext.cs` | `:25` 名为 `equipment_state` 的 modifier 列表 |
| `scripts/systems/attributes/AttributeService.cs` | `:146` 同名字段、`:459` modifier 消费 |
| `scripts/systems/game_runtime/GameRuntimeFacade.cs` | `:916` 装备条目生产读取、`:2429` 服务 setup 与 session allocator 注入 |
| `scripts/systems/game_runtime/GameRuntimeFacade.PartyCommandPort.cs` | `:103` 装备命令与持久化结果边界 |
| `scripts/systems/game_runtime/GameRuntimePartyCommandHandler.cs` | `:159` 战斗中门禁、`:350` 错误文案 |
| `scripts/systems/battle/runtime/BattleChangeEquipmentResolver.cs` | `:153` detached 应用、`:213` 安装及刷新、`:300`/`:482` 重载、`:1095` 需求规则 |
| `scripts/systems/battle/runtime/BattleUnitFactory.cs` | `:396` 装备刷新、`:1202` 首次取得装备视图 |
| `scripts/systems/battle/core/BattleUnitState.cs` | `:1616` 设置装备视图时复制 |
| `scripts/systems/battle/rules/BattleEquipmentDurabilityResolver.cs` | `:31` 无字段 resolver、`:342`/`:391` 耐久摧毁分支 |
| `scripts/systems/battle/runtime/BattleEquipmentTargetMarkResolver.cs` | `:680` 摧毁后的同步刷新 |
| `scripts/systems/battle/rules/BattleDamageResolver.Charges.cs` | `:25`/`:46` 附加能力接口查询 |
| `scripts/systems/battle/rules/BattleDamageResolver.EquipmentSpell.cs` | `:13` 附加 spell query |
| `scripts/systems/battle/rules/IBattleRatingCharacterGateway.cs` | `:88` 附近 `IBattleRuntimeCharacterGateway` 的查询与写入权限 |
| `scripts/systems/game_runtime/GameRuntimeBattleWritebackService.cs` | `:196` 起候选回写、`:284` 复制装备、`:301` 验证、`:305` 应用、`:321` 验证内容 |
| `scripts/systems/game_runtime/GameRuntimeFacade.BattleResolution.cs` | `:255`/`:388` 附近终局提交与失败回滚 |
| `scripts/systems/persistence/GameSession.CharacterCreation.cs` | `:572` 起始装备创建和槽位写入 |
| `scripts/systems/persistence/GameSession.StartingBoons.cs` | `:108` 恩惠装备创建和写入 |
| `scripts/systems/settlement/RecruitmentService.cs` | `:335` 招募成员装备创建和写入 |
| `scripts/systems/persistence/GameSession.cs` | `:983` 实例 ID 分配、`:1196` 持久已持有 ID 收集 |
| `scripts/systems/persistence/GameSession.UniqueEquipment.cs` | `:61` 唯一装备创建、`:98` 共用序号分配 |
| `scripts/systems/inventory/EquipmentTraitRollService.cs` | `:46` 空 ID 跳过与 mint |
| `scripts/systems/inventory/EquipmentDropService.cs` | `:39` 空桩、`:58` 正式实例掉落、`:108` luck 断言 |
| `scripts/player/progression/UnitBaseAttributes.cs` | `:157` `GetDropLuck` 范围钳制 |
| `scripts/systems/settlement/SettlementShopService.cs` | `:795` 仓库删除错误的出售文案映射 |

可辅助理解当前意图的文档：`docs/design/inventory/warehouse_equipment_module.md`、`docs/design/battle/weapon_dice_and_equipment.md`、`docs/design/battle/equipment_ability_runtime.md`。这些文档也可能含历史计数或旧签名，发生冲突时以当前生产源码和实际消费者为准。

## 原始报告全文

以下保留用户附件的全部文本，包括原始时间标记、代码定位和评价。它是待复审材料，不代表 Codex 认可其中全部主张。


```text
重点分析装备模块，找到架构上的不合理之处，包括装备和人物的交互接口


00:59
我先摸清装备模块的代码分布，再深入分析架构问题。

三份调查报告与核心文件的抽查都核实了。下面是完整分析。

装备模块架构分析
现状边界（先建立事实图）
                        ┌─ GameSession.CharacterCreation / StartingBoons ─┐
                        ├─ RecruitmentService                              │
                        │      （直接 SetEquippedEntry，不过校验）           │
                        ├─ GameRuntimeBattleWritebackService:297           │  5 条绕过
                        │      （整体替换 equipment_state 引用）            │  写入路径
                        ▼                                                  │
PartyMemberState.equipment_state  ←──── PartyEquipmentService（唯一带校验）──┘
 (player 层, public 字段)                        │
   ├─ 被 UI / Trait 聚合 / 探索 / 厄运 hook / fate / 存档 等 15+ 处直读
   ▼ 深拷贝
BattleUnitState.equipment_view（battle-local 副本，战斗中唯一真相）
   ├─ attribute_snapshot（属性）
   ├─ effective_trait_state（特性）
   └─ equipment_ability_projection_state（装备能力投影） ← 手动 Refresh 重建
一、装备 ↔ 人物交互接口的核心问题
1. 不存在交互接口——暴露的是 public 可变字段
PartyMemberState.equipment_state 是一个 public 字段（PartyMemberState.cs:54），装备域没有定义任何"角色装备面"抽象。后果不是风格问题，而是已经发生的现实：

生产代码 20+ 处直接读写该字段，其中 5 条写入路径完全绕过 PartyEquipmentService：GameSession.CharacterCreation.cs:595、GameSession.StartingBoons.cs:135、RecruitmentService.cs:357 直接 SetEquippedEntry；GameRuntimeBattleWritebackService.cs:297 整体替换引用；战斗内 BattleEquipmentDurabilityResolver.cs:353/428 直接在 view 上 ClearEntrySlot 销毁装备。

service 里维护的所有不变式——装备需求（EquipmentRequirementDefinition）、仓库容量、置换回滚——对这些路径没有约束力。建卡、招募、起始恩惠装备不检查属性/职业/体型需求，靠的是"配置跨域校验保证"这句注释。

PartyEquipmentService.GetEquipmentState（PartyEquipmentService.cs:191）这个本该是读取门面的方法是 public 的，却没有一个生产调用方——所有读取方都选择了更短的直读路径。接口已经名存实亡。

2. 字段命名撞车，同名异义
AttributeSourceContext.equipment_state（AttributeSourceContext.cs:25）和 AttributeService._equipment_state 的类型是 IReadOnlyList<AttributeModifierDefinition>——不是装备状态，是装备修正列表。与 PartyMemberState.equipment_state（真状态）同名异义。任何人沿着"装备状态流向属性"的思路读代码都会被误导。

3. 换装语义存在第二份实现，仅靠门禁互斥
战斗中换装走 BattleChangeEquipmentResolver（BattleRuntimeModule.cs:1422），它是完全独立的实现：自己的视图交换、自己的实例唯一归属校验、自己的背包容量校验（:664-822、:1329、:1420），不复用 PartyEquipmentService 的 preview/需求/置换逻辑。而 party 命令层又禁止战斗中走 service 路径（GameRuntimePartyCommandHandler.cs:171-180）。两个子系统对"什么是一次合法换装"各持一份答案，目前只靠互斥保证不冲突，法务概念（槽位占用、实例身份）事实上存在双份。

4. 环形回调依赖
CharacterManagementModule ──注入 GetMemberAttributeSnapshotForEquipmentView──▶ PartyEquipmentService
        ▲                                                                          │
        └──── ICharacterTraitGateway 回取 equipment_state ◀── CharacterTraitService ◀┘
                                        （PreviewEquip 需求校验时回调构建假想视图）
装备需求校验在概念上是装备域规则，却需要人物属性域的完整投影（含特性、套装阈值的假想换装视图）才能计算。模块、装备服务、特性服务三者构成运行期环，且需求校验本质上要求"先算出换装后的属性才能决定能否换装"——这个耦合方向是设计出来的，值得重新审视（例如需求只基于白字属性，或基于稳定的非装备属性）。

二、状态生命周期：三层副本 + 手动刷新链
5. 装备事实是系统里少有的"三层真相"
L1 持久：member.equipment_state

L2 battle-local：unit.equipment_view（BattleUnitFactory.cs:1211 深拷贝，_ensure_unit_equipment_view 意味着战斗开始后战斗外的装备变化不再进入本场战斗）

L3 派生产物：attribute snapshot / effective trait / equipment ability projection

L2→L3 靠 RefreshEquipmentProjection 手动触发，全库只有 3 个调用点（换装、耐久摧毁后、unit refresh）。漏调即投影与 view 脱节；且查询路径分裂——多数能力查询读投影（GetEquipmentAbilitySourcesReadViewTyped），但条件求值、武器 overlay、使用次数、耐久又直接扫 equipment_view（BattleEquipmentAbilityConditionEvaluator.cs:275、EquipmentWeaponProfileOverlayService.cs:126、EquipmentAbilityUsageRuntime.cs:235 等）。没有单一查询门面回答"这个单位当前有效的装备事实是什么"。

6. 0 耐久的语义窗口不一致
聚合层把 current_durability <= 0 当"无效护甲"（CharacterTraitService.cs:138 判无甲、套装评估跳过），但战斗 resolver 在 after <= 0 时直接 ClearEntrySlot 销毁条目。在 battle view 已清除、party state 尚未回写的窗口期内，同一装备对"是否存在"有两个答案。摧毁也没有独立通道记录——只进 report 事件，实例从 view 消失后被 CollectPersistentEquipmentInstanceIds 自然回收。

7. "实例带 trait"与"instance_id 唯一"是隐式契约
trait roll 只在仓库亲自分配新稳定 id 时触发（PartyWarehouseService.cs:558）。预分配 id 的路径各自为政：招募/建卡/SupportWeapon 没有 trait（合理与否另说，但无人强制声明），世界唯一池自己手动 roll（GameSession.UniqueEquipment.cs:62-77）。MintWithRolls 对空 id 静默 no-op（EquipmentTraitRollService.cs:48）。四个调用点自觉维护同一条契约。

instance_id 唯一性三处维护：GameSession.AllocateEquipmentInstanceId（扫仓库+已装备，不扫唯一池）、仓库本地 serial 回退（只查仓库）、AllocateNewWorldEquipmentInstanceIdUnchecked（同 serial key、零去重）。

8. 复制语义泛滥 + 存取双格式
每次 SetEquippedEntry/SetEquipmentView/take/deposit 都 DuplicateState，同一 instance_id 全程按值流动、存在 N 份副本；这与 public 可变字段组合后，"手里的对象是不是 canonical 那份"完全无保障。编解码也是两套平行实现：运行时 Godot Dictionary 往返 + 存档 plain Dictionary，长段逐键 Variant 检查样板。

三、服务治理
9. 同一 PartyState 上并存多个服务实例
GameRuntimeFacade 持一套、CharacterManagementModule 持一套（:358-371、:460-472 各自 Setup）；PartyEquipmentService 未注入仓库时自建并 own 一个仓库（PartyEquipmentService.cs:143-148）。仓库服务带本地 serial 和背包视图状态，多实例下这些本地状态分裂，一致性纯靠"都指向同一 PartyState"的约定。

10. 事务与回滚不完整
Preview 与执行之间无锁定，preview 后状态可被其他路径改动（TOCTOU）；CommitBatchSwapTyped 存在但 equip 路径不走它，而是 take/deposit 直接落在仓库上。

displaced 逐个 deposit，第 N 个失败时前 N-1 个已 deposit 的不回滚（PartyEquipmentService.cs:465-496）；回滚路径里的第二次 deposit 若再失败，新实例直接丢失。

_ensure_equipment_state 在 getter 路径给 member 补建状态——读操作有写副作用。

11. 错误码与文档化契约弱类型
17+ 个裸字符串错误码（member_not_found、warehouse_blocked_swap……）在 service、command handler 文案（GameRuntimePartyCommandHandler.cs:342-418）、商店文案（SettlementShopService.cs:804-806）三处平行维护。

四、战斗集成面的次要问题
端口契约靠 as 转型说谎：BattleDamageResolver 声明窄接口 query，5 处 as IBattleEquipmentChargeDamagePort / IBattleEquipmentSpellQuery / IBattleEquipmentIncomingDamageConversionQuery 转型拿真实能力（Charges.cs:25、IncomingConversion.cs:14,59,267、EquipmentSpell.cs:13）——真实契约是"实现窄接口的对象通常还实现了某几个宽接口"。

读写同接口：IBattleRuntimeCharacterGateway 把返回 live 引用的 GetMemberState 和 CommitBattleDeath 等写操作放一起，无 read-only 变体。

绕过组成 new：BattleAiScoreService.Effects.cs:1645、BattleDamageResolver.cs:438 直接 new BattleEquipmentDurabilityResolver()。

孪生代码：BattleChangeEquipmentResolver 有 BattleUnitState/BattleUnitReadView 两个近 200 行孪生重载（:300-480 vs :482-662）。

槽位词表在代码不在内容：EquipmentRules 硬编码 12 槽 + 中文 label，与项目"production authoring 只存在于 JSON"的自身边界声明不一致（影响较轻，但信号不统一）。

死代码：EquipmentDropService.RollDrops 是返回 List<object> 的死桩；drop_luck 范围只有 Debug.Assert，release 无钳制。

建议的改进方向（按优先级，仅方向不实施）
给装备域一个真正的角色交互接口：定义 ICharacterEquipmentView（只读）+ 变更走 PartyEquipmentService 单一入口（或按路径分派的小服务集合）；把 5 条绕过路径收编进 service（需求校验可配置跳过，但仓库/槽位不变式不能跳）。

消除 L2/L3 的手动刷新：换装/摧毁后的事件化失效，或投影改为惰性按需+版本号校验，消灭 3 个手工调用点。

把 trait roll 和 id 分配从隐式时机改为显式工厂：EquipmentInstanceFactory 统一"创建即完整"（id + rarity + durability + trait），仓库只接受完整实例。

斩断需求校验环：需求校验基于不含装备修正的稳定属性视图（或在 CharacterManagement 侧预计算"非装备属性快照"供 service 同步读取），消除回调。

小项：改名 AttributeSourceContext.equipment_state → equipment_modifiers；错误码改 closed enum；统一服务实例所有权；删除/收敛 as 转型端口。

整体评价：这套装备系统的单机正确性靠"按需重建 + 结束时整包写回 + 严格存档校验"兜住了，短期内不会出事故；真正的架构债务集中在接口缺失导致的写入路径分裂和三层副本的手动协调上——这两处都是"下一个加功能的人必须知道全部暗坑"的类型，随装备能力（56 packs/173 bindings）继续膨胀，维护成本会非线性上升。

01:09


```
