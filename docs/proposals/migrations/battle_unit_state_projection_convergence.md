# BattleUnitState 状态投影收敛方案

日期：2026-10-16；实施授权与审查修正：2026-10-17。状态：核心字段投影收敛已实现并通过定向验证；诊断转发整理单独保留。

本方案只处理 BattleUnitState 的字段声明、边界编码/解码和相关验证，不依赖战斗运行时组合根重构。设计基线包括当时共享工作树中未提交的装备状态改动；下列问题盘点描述重构前状态，当前实现见 [unit_state_codec.md](../../design/battle/unit_state_codec.md)。执行证据见文末实施记录。

## 目标与重构前事实

让一个已登记的 unit 字段只声明一次 key、顺序、投影范围及值 codec，由正式编码和解码共同消费。typed 状态 owner、gameplay gateway 和 AI raw 诊断语义继续保持各自职责。

- `scripts/systems/battle/core/BattleUnitState.cs` 的 `ToDictFields` 和 `BuildSnapshotPlain()` 各自手写 74 个根 key，`FromDictionary()` 再独立读取和校验。
- `scripts/systems/battle/core/BattleUnitStatePlainSnapshot.cs` 当时写入同一组 74 个字段，加上前置的 `equipment_charge_state`、`equipment_temporal_state`，共 76 项。
- `BattleDamagePreviewBranchSignature.Build()`（`scripts/systems/battle/rules/BattleDamagePreviewResult.cs`）调用 detached writer 做预览分支判等。因此不能为了恢复旧测试期望而删除两个扩展字段。
- AI mutation snapshot 还保留 raw 值、owner presence、runtime-only 状态；它不是 canonical codec 的另一个输出格式。
- 两个现有 projection lease 测试仍期待旧的 detached 根字段顺序。这是静态可见的不一致，尚未执行测试确认进程结果。
- 共同字段中有一项已确认的可达模式差异：canonical 原样输出 `display_name`，detached 将 `null` 输出为空串。首轮保留这两个行为，在该字段的唯一 codec 中显式表达模式策略，不借重构改变输入/输出合同。
- 原 `battle_runtime_architecture_convergence.md` §6.5 的 codec 提取方向可以沿用，但其中 70-key 是历史数字；仅把方法搬到新文件不解决重复声明。

## 推荐结构

### 1. 一份有序、强类型的字段定义

采用 code-owned、初始化后不可变的 C# 字段定义，不在运行时反射 private 成员，不从 JSON 加载运行时对象布局。定义至少拥有：

| 项目 | 职责 |
| --- | --- |
| key | 唯一 wire 名称，生产读写不再散布同名字符串 |
| 顺序 | 保留当前各输出的实际根字段顺序 |
| scope | 闭集 `Shared` 或 `DetachedOnly`；诊断 exact 不加入该枚举 |
| typed accessor | 从现有 owner/read view 读取值，不创建第二套长期状态 |
| value codec | 编码容器、元素类型、键类型、空值策略及当前字段读取规则 |

同一有序定义可先登记两个 DetachedOnly 字段，再登记 74 个 Shared 字段。canonical 过滤为 Shared，detached 使用全部定义，分别保持当前 74/76 字段顺序。这里的数量用于此次迁移验收，不成为永久硬编码上限。

字段的 CLR 类型不能代替边界规则。例如 `StringName` 键与 string 键、空 owner 与空集合，以及现有 malformed bonus map 回落为空的行为，都必须由对应 codec 表达。不能把所有字段统一成“类型不符就拒绝”而改变当前读取契约。

### 2. 一个共同 writer，两个投影范围

`BuildSnapshotPlain()` 和 `BuildPlainSnapshotDetached()` 保留当前正式入口及返回约定，内部委托同一 writer，选择对应范围。删除第二份 74-key initializer。

writer 先按既有顺序完成 canonical preparation，再遍历字段定义直接写出最终 plain graph：

- 保留 geometry invariant 校验、默认 combat resource unlock 同步、weapon normalization 等现有步骤及副作用边界；本次不顺带将它们改成其他时机。
- 各 owner 的 read view/snapshot 可在一次调用内捕获并复用；使用现有 typed 类型，不新建拥有 74 个平铺属性的持久镜像 DTO。
- 不通过 Godot Dictionary 往返来获得 detached 结果，也不先复制完整 canonical graph 再复制一次。
- 结果对可变集合深度隔离；共享只能针对现有明确不可变对象，不能把 owner 的 mutable collection 直接放进输出。
- 根字段统一之外，重复的 equipment、trait、tag/map 等 nested encoder 也按实际语义合并，避免只收敛最外层字符串。
- 两个模式若确实存在当前可达的值差异，放在该字段唯一 codec 的显式策略中，不保留两个完整 writer。先证明差异是否可达，再决定是否需要策略。

已核对的区别：`display_name = null` 需要保留模式策略；trait roll encoder 的未知 kind 分支虽然分别返回 null/抛异常，但两边先调用的 `TraitInstanceState.NormalizeRollValues` 已过滤未知 kind，不能把这一不可达差异扩大成通用兼容模式。

### 3. 白名单与单字段读取由同一声明驱动

`ToDictFields` 不再是另一份维护清单。strict decoder 从 Shared 定义取得允许字段、数量和读取 codec，继续拒绝缺少、多出及不符合当前契约的 payload。

解码分两层：

1. 字段定义负责单字段读取和当前值转换规则；group decoder 使用字段描述对象取得 typed 值，不重新写 key 和容器类型判断。
2. 少量语义组保留现有跨字段验证，并在全部成功后构造 unit/owner。例如 geometry 的 body/footprint/occupied 一致性、effective trait instances 与 ids 的一致性。武器类型合法的 raw cross-state 仍允许读入，包括负 attack range、grip 与 uses-two-hands 不一致；武器规范化仍发生在原 canonical/clone 边界，解码不新增组合拒绝或提前修正。

禁止逐字段调用 gameplay setter 构造半合法的可见 unit。解析失败不得发布半成品，不能把 strict load 替换为 normal setter 的静默修复。

不引入旧 schema 兼容分支、不增加 save migration；当前 API 是委托入口，不是新增 legacy alias。canonical unit codec 也不因此被扩大成完整战斗持久存档。

### 4. 私有成员访问与文件边界

首轮建议将 codec 作为 `BattleUnitState` 的嵌套私有类型，放入新的 `BattleUnitState.Codec.cs` partial 文件。这样可直接接线现有 private owner、准备步骤和原子 load construction，不需要公开所有 owner，或新建一套 74-field getter/setter 接口。

嵌套 codec 拥有有序字段定义与 encode/decode 编排；现有主类入口只委托。仅当分组逻辑确实独立复杂时，再拆少量 grouped helper，不按 21 个子类逐个建薄 codec 文件。

`BattleUnitStatePlainSnapshot` 的外部包装类继续负责 `Build`/projection lease 适配，删除其重复的根布局与可以共用的 nested helper。

这与旧提案中的顶层 `BattleUnitStateCodec` 物理结构不同，目的是缩小 private state 暴露面；若以后需要顶层 owner，应先证明有独立调用需求，再设计最小 typed port。

## AI exact 与转发样板

首轮保持 AI mutation snapshot 的独立合同及既有 owner-local exact capture seam。它必须继续发现 owner 缺失、null/raw、顺序、重复项、非法哨兵和 runtime-only 状态变化；不能消费规范化后的 canonical graph 代替 raw capture。

Capture/Restore 样板属于后续独立整理：

- 先核对生产与测试调用，不能因为它看起来机械就删除恢复 owner presence 的语义。
- 18 个 MissingOwner capture 可作为一种模式评估，status collection、charge map、reaction/counterattack 的不同形状分别处理。
- 首轮不为了缩短几行代码增加通用 owner 容器、接口层或反射注册表。
- 首轮不承诺一个新增 owner 只改一个文件。业务不变量、clone、AI diagnostic 和实际消费者仍可能需要显式接线。

## 实施顺序与每步出口

### A. 固定投影契约与基线

确认当前 74 个 Shared 与两个 DetachedOnly 字段及顺序，保留两个扩展对预览分支判等的作用。针对已确认的新增字段修正现有 golden，而不是删字段或放宽为“只检查部分 key”。记录改动前的构建/定向回归结果，区分现有 shared-worktree 失败和此次重构引入的失败。

### B. 共用字段声明与写侧

先用 save-modifier 的五个字段验证 typed field/value codec 形状，再迁完全部共同字段和 detached 扩展；该试点只是实现检查点，不作为完成交付。迁完后只能存在一份根字段编码声明，两个入口输出保持各自原值、类型、顺序和隔离语义。

### C. strict reader 与白名单收口

让 exact key 校验、单字段读取消费同一声明，保留分组不变量与原子构造。删除旧 `ToDictFields` 手工清单、迁出的类型分组清单及不再使用的重复 helper。B+C 完成才算本问题的核心修复结束。

### D. 诊断样板单独处理

只有明确收益与调用证据后才整理 exact forwarding。它不是 B+C 的前置依赖，也不应扩大为 AI 全面重构。

## 验证设计

沿用既有 runner，不为文档变更运行 Godot。实现时遵循 `godot-test-writing`，先 build，再串行运行相关 headless runner。

| 验证面 | 要证明的行为 |
| --- | --- |
| 共同字段值 | 同一合法 unit 的 canonical 与 detached 共享字段递归一致，包括 nested key/value 类型；对 `display_name = null` 单独验证 canonical null / detached 空串的已确认策略；保留各模式已有外部容器约定 |
| 投影隔离 | snapshot 后修改原 unit、修改 snapshot 嵌套集合、再次投影，均不交叉污染 |
| strict decode | roundtrip；缺少/多出字段；非法类型；已存在的字段特定回落；现有拒绝的跨字段冲突仍拒绝，现有接受的武器 raw cross-state 仍接受并保留 |
| detached 扩展 | canonical 不输出且 strict codec 拒绝两个扩展；detached 包含它们；只改变 equipment charge/temporal 状态会改变预览分支签名 |
| 原子 owner | geometry、trait、save modifier 等分组状态构造保持旧语义，失败不产生可见半成品 |
| AI exact | 相同正常投影下的 raw/owner presence 差异仍可被发现，采集不修复或污染原状态 |
| Godot 边界 | 原 projection lease 对整根 nested graph 的生命周期与释放检查继续通过 |

具体复用：

- `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`
- `tests/battle_runtime/state_schema/run_battle_unit_state_owner_api_regression.cs`
- `tests/battle_runtime/state_schema/run_battle_counterattack_state_regression.cs`
- `tests/battle_runtime/runtime/run_battle_projection_lease_regression.cs`
- `tests/battle_runtime/ai/run_battle_ai_trace_projection_lease_regression.cs`
- `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs`

分支签名补充用现有 fixture 和最小 typed state 设置，不为此运行数值 BattleSim。若后续修改 preview branch 合并逻辑，才追加对应 fatal-intercept 场景回归。

可由生产字段声明驱动“逐项移除/错误输入”的测试遍历，但测试期望不能全部由同一声明计算。保留既有独立的 schema/字段值断言与手写的业务不变量案例；不再为每个测试复制一份根白名单，也不以源代码字符串扫描证明运行时行为。

## 为什么首轮不用 source generator

本问题的第一收益来自消除重复声明，而不是引入构建期代码生成。静态 typed 描述可以直接达到共享编码、解码和白名单的目标，且单步调试和错误归因更直接。

只有实际实现显示大量完全机械的重复，或边界投影的调度成本成为有证据的热点，才在已稳定的同一声明上生成直线代码。generator 不得再拥有第二份字段清单，也不能自动生成所有验收期望。

本方案不会消除真实业务差异或所有未来漏接线；它收口的是已经登记的 canonical/detached 字段与 strict decoder。完成判断以删除重复布局和保持行为为准，不以类数量、主文件行数或新增框架数量为准。

## 实施记录（2026-10-17）

核心 B+C 已实现：`BattleUnitState.Codec.cs` 内的私有 `UnitCodec` 以单一 `Field<T>` 声明驱动两个写侧、严格单字段读取及允许键集合；`BattleUnitState.Codec.Values.cs` 承接值转换规则。旧根白名单、重复布局和可以共用的 nested encoder 已移除。新增回归保留独立期望，覆盖 74/76 字段范围、值/类型/顺序、双向深隔离、装备扩展分支签名和特殊转换。

独立代理复核生产代码与测试增量，未发现可操作问题。重构前与集成后的 `dotnet build magic.csproj --nologo` 均 exit 0，0 警告、0 错误；未执行重构前的整组 Godot 回归。

首次定向运行中，schema、owner API、counterattack、AI mutation guard 四项通过；两个 projection lease runner 暴露陈旧预期：HEAD 已有的两项地形预览字段、工作树已有的装备命令前缀，以及 detached 装备扩展。临时诊断核对了新增字段的 fixture 值，再仅从实际 JSON 的指定路径删除新增字段、保持其他原始字节不变：preview 减少 75 字符、damage result 减少 584 字符，均精确恢复旧长度及 SHA256。因此仅更新相应完整 golden，未删除生产字段或放宽断言。临时诊断代码已撤销，正式增量经独立复核通过。

最终重新构建 exit 0，0 警告、0 错误；仅复跑受影响的两个 projection lease runner，分别 exit 0（27.04 秒、26.86 秒）。结合此前四项结果，本方案列出的六个定向 runner 均已通过。运行使用 `--jobs 1 --fail-on-output-error --lifecycle-correctness --test-timeout-seconds 180`，六项 shutdown report 均 `failures=0`、`duplicates=0`、`barrier_skipped=False`。这是定向进程及生命周期证据，不代表全量回归或性能测量。

当前实现文档、CU-16 读取入口和旧架构提案的 Slice 8 已同步。D 阶段 Capture/Restore forwarding 保留为独立后续事项；本次未改 AI exact、typed gameplay gateway 或持久存档格式，也未开展性能优化或全量回归。
