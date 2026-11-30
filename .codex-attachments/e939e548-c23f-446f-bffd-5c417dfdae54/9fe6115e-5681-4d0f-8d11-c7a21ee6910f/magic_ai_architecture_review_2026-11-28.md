# Magic 战棋 AI 架构重构独立检视报告

> 审查日期：2026-11-28（北京时间）  
> 指定重构提交：`82795afed7e2ad735d9b856adca98345d67b1af1`  
> 审查时 main：`f6be760de5f4462ee5f2dacc0e8f14b74786a5dc`  
> 证据范围：当前源码、测试与已入库历史基准；本轮未执行当前版本的 C# 回归或性能实测。  
> 本文件整理自本次独立审查答复，包含完整结论、源码引用、优化优先级和可交给 Codex 执行的验证命令。

## 目录

1. [审查结论与证据边界](#1-审查结论与证据边界)
2. [四项验收指标的证据状态](#2-四项验收指标的证据状态)
3. [旧基准的真实来源与含义](#3-旧基准的真实来源与含义)
4. [寻路实现与复杂度](#4-寻路实现与复杂度)
5. [缓存正确性风险](#5-缓存正确性风险)
6. [隐匿场景的跨步缓存与 CoW 成本](#6-隐匿场景的跨步缓存与-cow-成本)
7. [其他分配与重建成本](#7-其他分配与重建成本)
8. [验收仪表的测量边界](#8-验收仪表的测量边界)
9. [优化优先级](#9-优化优先级)
10. [可直接交给 Codex 的验证命令](#10-可直接交给-codex-的验证命令)

---

## 1. 审查结论与证据边界

**这次重构已落地重要基础设施，但目前不能签署 T1.6 性能验收。**

已经核对指定提交、当前 `main`、生产调用链、缓存实现和相关测试。最关键的发现是：**新的宏导航与有界跨步搜索已经实现，但主要的 AI 距离带查询仍走原有的堆式搜索；现有基准的 PASS 也没有覆盖 T1.6 的四项硬指标。**

另外，审查发现了两处需要先补回归确认的缓存正确性问题，以及一条在隐匿场景下同时放大缓存失效和 CoW 复制成本的生产路径。

### 1.1 版本与工作范围

- 审查时 `main` 为 `f6be760de5f4462ee5f2dacc0e8f14b74786a5dc`，其父提交就是指定的 `82795afed7e2ad735d9b856adca98345d67b1af1`。
- 后续提交只改了文档、内容评估与审计工具，AI 实现没有变化。
- 指定重构提交确实涉及 **207 个文件**。
- 本轮完成了源码与测试检查、调用链追踪、历史 JSON 重算及验证脚本参数核对。
- 审查期间没有修改运行时代码或测试代码；本文件是审查后的文档整理。

参考：[版本差异][src-compare]、[项目构建配置][src-project]。

### 1.2 实测限制

**本轮没有运行当前版本的 C# 回归或性能基准。**

审查执行环境没有 `dotnet`，安装的是 Godot 4.7.2 普通版；项目要求 `.NET 8` 和 `Godot.NET.Sdk/4.6.2`。因此本报告不会把静态分析写成当前版本的实测结果。

本文使用以下证据区分：

| 证据类别 | 含义 |
| --- | --- |
| 静态确定 | 可由已核对的源码、配置、调用链或测试断言直接确认 |
| 静态风险、待运行复现 | 触发路径与依赖缺失明确，但本轮没有执行 C# 最小复现 |
| 历史实测 | 仓库中已有、带来源信息的旧版本测量，不能替代当前版本测量 |
| 性能假设 | 源码显示存在工作量或分配，实际占比和优化收益仍需测量 |
| 未证实达标 | 缺少当前版本、相同口径下满足验收阈值的有效结果 |

---

## 2. 四项验收指标的证据状态

| T1.6 指标 | 当前实现与测试 | 独立审查结论 |
| --- | --- | --- |
| 280 格、6v40 决策均耗 **<0.6ms** | 有完整战斗基准；检查器比较新旧基准的相对变化 | **未证实达标。**没有 600µs 的绝对门禁，入库数值也不属于重构后的源码 |
| 2500 格、120 实体单次寻路 **<0.4ms** | 有 50×50/120 实体诊断压测；有 50×50 寻路正确性回归 | **未证实达标。**缺少明确计时边界与 400µs 门禁；寻路正确性用例实际只有两个单位 |
| `MacroNavigationField` 跨步命中率 **>90%** | 有一个超过 90% 的硬断言 | **只验证了狭窄场景。**测的是 12×12、两个单位、20 次移动的拓扑缓存命中率，没有覆盖生产距离场和实际决策绑定生命周期 |
| 评估热路径 Gen0 分配下降 **>90%** | 大压测记录线程分配字节数、GC 次数 | **缺少可比较的前后证据。**现有分配范围包含整个 `AdvanceStep`，旧基准没有对应的分配数据 |

“存在性能测试”“测试返回 0”“实现了池化与缓存”，都不能直接推导为这四项 SLA 已通过。任务书要求的是实际工作负载下的数值验收。

参考：[T1.6 原文][src-tasks]、[命中率回归][src-hit-test]、[大压测成功条件][src-large-pass]。

### 2.1 当前性能检查器没有检查 0.6ms

Python 包装脚本默认允许 **20% 相对退化**、设置 **500µs 绝对容差**，并跳过样本数不足的指标；底层比较器没有 600µs 的绝对上限。

举例说，若其他被检查指标都满足要求，`choose_command` 从旧基准的 37.788ms 变成 45ms，**这一层仍可能通过相对回归门禁**，但显然远高于 0.6ms。

参考：[检查器默认值][src-checker]、[基准比较逻辑][src-diff]。

### 2.2 缺数据也必须阻止验收

当前基准遇到未知场景名会跳过，比较器主要遍历当前报告中实际存在的场景与指标。正式 SLA 检查必须要求指定场景、必需指标和有效样本齐全，不能把“没有测到”当作通过。

新的 SLA 检查至少应拒绝：

- 必需场景不存在；
- 必需指标不存在；
- 样本数为零或不足；
- 要求完整战斗的运行没有正常完成；
- trace 不平衡或被截断；
- 进程异常退出、生命周期失败或超时；
- 缺少可核对的源码与程序集来源。

性能基准与常规正确性回归应分别出具结论。

---

## 3. 旧基准的真实来源与含义

当前 `ai_baseline.json` 记录的是：

- 源码版本：`cb1ceea`；
- 时间：**2026 年 11 月 24 日 22:40:24，北京时间**；
- Godot：4.6.2；
- 预热 1 轮、实测 3 轮；
- MutationGuard 关闭；
- 6v40 共计 4,118 次决策。

所以，这份文件虽然在 11 月 25 日提交中更新过，**内部记录的实测来源仍然是重构前的版本**。任务书中提到的“7 月旧基线”描述也已经落后于当前 JSON。

参考：[基准来源与数据][src-baseline]。

### 3.1 6v40 历史数据

| 指标 | 调用次数 | 平均 | p50 | p95 | 总耗时 |
| --- | ---: | ---: | ---: | ---: | ---: |
| `choose_command` | 4,118 | 37.788ms | 8.127ms | 134.762ms | 155.614s |
| `movement_distance_band_path_targets` | 3,857 | 21.092ms | 0.036ms | 100.170ms | 81.355s |

由这些数据可以得出三点：

1. **从历史均值 37.788ms 到 0.6ms，需要约 63 倍改善。**这是目标相对旧样本的幅度，不是当前版本的性能差距。
2. 两层调用次数不同，不能用 `21.092 / 37.788` 计算总耗时占比。按报告总量相除约为 **52.28%**，但仍需结合 span 的包含关系解释，不能把相互嵌套的 `move_to_range`、候选评估、距离带查询耗时相加。
3. 距离带查询的 p50 只有 0.036ms、p95 却达到 100.170ms，说明历史样本差异很大。后续应区分冷构建、热查询、特殊移动规则及不同候选规模，单报均值不足以解释瓶颈。

历史三轮的旧 `PathTargetCache` 都是零命中，共 3,857 次 miss。**这不是当前 `MacroNavigationField` 的命中率证据。**

### 3.2 对旧数据的使用原则

- 可以用它确定历史热点与后续优先测量的入口。
- 不能据此断言当前版本仍然需要 37.788ms。
- 不能仅凭新架构、类名或池化代码断言当前已降至 0.6ms。
- 不能从这份缺少分配字节指标的 JSON 直接计算 Gen0 分配下降比例。

---

## 4. 寻路实现与复杂度

### 4.1 生产 AI 距离带查询没有使用新的 384 节点跨步搜索

**证据类型：静态调用链确定。**

当前主要调用链是：

```text
BattleAiMoveToRangeCandidateEvaluator
  → CollectDistanceBandPathTargetsTyped
  → CollectDistanceBandPathTargetsFromBudget
  → BuildPathTargetCandidatesFromActorWorkspace
       或 BuildPathTargetCandidates
```

它们使用堆式 Dijkstra/workspace。新的 `FindCrossTurnApproachTargets` 有宏场启发式和默认 384 节点预算，但全仓调用检查显示，服务层这个入口目前只被测试使用，没有接入上述生产 AI 距离带路径。

参考：[AI 调用位置][src-move-evaluator]、[实际搜索分流][src-nav-dispatch]。

可复核：

```bash
rg -n 'FindCrossTurnApproachTargets|CollectDistanceBandPathTargetsTyped' \
  scripts tests/battle_runtime
```

这里还有两个容易被误读的预算：

- **`MaxNodes=0` 表示没有节点上限。**
- **`MaxCost` 限制本回合可以落在哪个位置，并不阻止继续向更远处搜索。**

第二点有跨回合接近目标的语义理由：需要知道后续路线，才能决定本回合走到哪里。不能简单加上“超过移动力立即剪枝”，否则会改变决策行为。

此外，候选数限制发生在搜索结果排序之后，限制最终输出数量，并不能等比例限制前面的搜索工作。

参考：[默认预算][src-default-budget]、[扩展逻辑][src-nav-budget]、[排序后截断候选][src-nav-dispatch]。

**优先建议：**先对实际生产入口输出 `SearchVisitedCount`、`RelaxCount`、`DestinationScanCount` 和 workspace 构建/复用次数，再决定怎样切换搜索方式。直接替换成 384 节点版本，会同时改变候选集合、拥挤代价及平局择路，需要独立做行为验证。

### 4.2 当前复杂度不能概括为“线性扫描最小点导致 O(V²)”

代码已经使用优先队列、桶队列、stamp 数组等结构。更准确的判断如下，其中 \(V\) 是格子数、\(E\) 是邻接边数：

| 路径 | 静态复杂度与额外成本 |
| --- | --- |
| 普通堆式最短路/距离带搜索 | 通常按 \(O((V+E)\log V)\) 分析；默认预算允许搜索扩展到大部分可达区域 |
| 当前回合桶队列可达域 | 还受整数代价范围影响，不能无条件写成 \(O(V)\)；有界小权重时更有优势 |
| 新的有界跨步 A* | 搜索扩展受节点预算约束；冷启动仍可能包含全图拓扑、目标场构建等成本 |
| Phase 穿墙距离带搜索 | 目前对每个目标分别搜索扩展状态图，存在明显的重复工作 |

### 4.3 Phase 应作为独立性能场景

`BuildSpatialPathTargets` 对每个候选目标单独调用寻路；内部每次按 `V × (wallBudget + 1)` 租用并初始化数组，再创建优先队列搜索。设目标数为 \(D\)、墙预算为 \(B\)，其最坏工作量可近似写为：

\[
O\!\left(D\cdot V(B+1)\log(V(B+1))\right)
\]

池化可以减少数组新分配，**不会消除每个目标重复初始化和搜索的 CPU 工作**。

参考：[逐目标 Phase 搜索][src-phase-loop]、[扩展状态数组与队列][src-phase-search]。

这里优先考虑一次多目标搜索，复用 `(cell, remainingWallBudget)` 状态空间；同时保留可穿行、不可停留、墙预算、本回合落点等规则。新的普通跨步入口也不能未经验证就替代 Phase 分支。

---

## 5. 缓存正确性风险

以下两项都有明确源码路径，**但本轮没有执行 C# 最小复现**；不能声称它们已经在当前 6v40 压测中触发。

### 5.1 宏拓扑容量淘汰可能使 L2 留下已释放对象

**触发条件：同一稳定 snapshot 中，超过 32 个不同的移动特性与体型组合。**

目前：

- L1 最多缓存 32 个宏拓扑。
- 插入第 33 个拓扑时，会清空并 `Dispose` 所有已有拓扑。
- L2 `ActorNavigationGrid` 仍保留这些拓扑的引用；L2 自身容量是 256。
- L2 命中会直接返回旧对象，没有与上述 L1 淘汰联动。

后续旧 actor 查询访问拓扑位面时，存在读取已释放位面的路径。

参考：[L1 淘汰与释放][src-macro-cache]、[L2 命中与缓存][src-actor-cache]。

**最小回归应这样构造：**

1. 事先放好至少 33 种 `traits × footprint` 组合。
2. 保持地图、占位和时间不变，依次构建 actor navigation grid。
3. 再查询第一个 actor。
4. 验证无 `ObjectDisposedException`，且结果与冷构建一致。

中途移动单位会刷新 snapshot，可能掩盖问题。

修复应统一 L1/L2 借用生命周期，例如同步失效引用者，或让仍被引用的拓扑延迟释放。只增加容量不能修复所有权问题。

### 5.2 距离场的缓存键没有覆盖实际 seed 集合

**影响范围：新跨步搜索入口，接入生产前尤其需要处理。**

宏距离场的 seed 来自 `CollectDistanceBandDestinationList`。这个函数通过 `CanPlaceWithOverlay` 过滤目标格，所以 seed 集合会随动态占位变化。

但 `MacroGoalFieldKey` 只有：

```text
TargetAnchorCoord
TargetFootprintSize
MinDistance
MaxDistance
```

缓存命中时不比较新的 `goalAnchors`。普通占位变化又被设计为保留 L1，因此同一个 key 可能复用旧 seed 集合生成的距离场。

参考：[动态目标集合构造][src-goals]、[距离场缓存键][src-macro-key]、[距离场查找][src-macro-cache]。

例如，近侧目标格最初被占据，只把远侧目标格作为 seed；阻挡单位移开后，近侧格成为合法目标，但缓存场在该格的距离仍可能大于零。这时它不再保证是当前目标集合的可采纳启发式。

**推荐方向：**L1 以静态合法的完整距离带建立 seeds，L2 再处理动态占位与落点合法性。若坚持使用动态 seeds，就必须把目标集合的变化纳入缓存合同，并重新评估命中率。

**回归要求：**固定目标位置和距离带，先占据近侧目标格并建场，再释放占位；验证新增合法目标的距离为零，并比较热缓存与冷缓存的搜索结果。

---

## 6. 隐匿场景的跨步缓存与 CoW 成本

### 6.1 新脱敏状态的对象身份会让跨决策缓存全部失效

**证据类型：完整生产调用链确定；具体时间收益未测。**

只要存在一个当前观察者不能看到的单位：

1. `CreateSanitizedView` 创建新的 detached observed state。
2. 绑定服务把这个新对象作为本次决策的 `effectiveState`。
3. `BattleMovementQueryService.Setup` 比较状态对象身份。
4. 身份变化触发 `ClearBattleCacheCore`。
5. 清理范围包括 L2、path workspace、path result，**也包括 L1 宏导航场和诊断计数**。

参考：[脱敏视图创建][src-observation]、[绑定 effectiveState][src-binding]、[移动缓存清理][src-nav-lifecycle]。

因此，连续隐匿决策即使来自同一个真实战斗、地形 revision 也没有变化，仍无法保留这部分跨决策缓存。无隐匿、直接借用 live state 的路径不受这一具体问题影响。

计数清零还意味着：战斗结束时读出的诊断值，可能只代表最后一次状态身份绑定期间的数据。

**优化方向不是简单取消身份检查。**应区分：

- 真实战斗的稳定身份；
- 决策级脱敏投影身份；
- 与观察者无关的静态拓扑；
- 必须隔离观察者、可见性和占位信息的动态缓存。

换真实 owner 必须失效的现有生命周期合同仍应保留。

### 6.2 脱敏先物化全部单位，候选预览再复制父 overlay

普通 `SanitizedBattleView.GetUnit` 返回的是 ReadView，不能把每次读取都算作深拷贝。真正的复制发生在下面这条链：

- `CreateObservedPreviewState` 遍历全部单位；
- 为写入 `FrozenObservationProjection`，调用 `detached.GetUnit`；
- 该方法走 `GetUnitForWrite`，从 root 克隆单位；
- 后续在这个脱敏状态上创建预览时，会自动进入 `Fork`；
- `Fork` 会深拷贝父 overlay 已经拥有的单位。

所以，在隐匿场景中，经过这条分叉路径的候选预览，复制量可能随**全部可见单位数**增长，而不只随该候选涉及的 source/target 数量增长。

参考：[观察事实物化][src-observation]、[Create 转 Fork][src-detached]、[父 overlay 单位复制][src-cow]。

此外，脱敏代码还会对每个不可见单位遍历地图，计算其照明对可观察地形的影响。这个逻辑有信息隔离用途，应通过更好的事实表示或缓存优化，不能直接删除。

### 6.3 建议做规模隔离实验

固定 actor、target、技能和候选数量，仅增加无关单位数量、地图格数，分别记录：

- `UnitClones` / `CellClones`；
- 脱敏耗时；
- 单个 preview 耗时；
- 每决策分配字节数。

这样才能判断 CoW 是否真正把成本限制在“本次触及的对象”上。

潜在改造方向包括：把冻结观察事实独立为只读 sidecar，或让 fork 共享不可变 overlay 并按写入复制。改造后仍需保持隐藏信息隔离、预览只读和 MutationGuard 回归。

---

## 7. 其他分配与重建成本

这些是**静态确认存在的工作，尚未证明是当前最大的耗时热点**。

| 位置 | 当前工作 | 优化前应测什么 |
| --- | --- | --- |
| `ComputeMoveCostCacheSignature` | 每次决策绑定后，对实际查询的 actor 重新排序单位 ID、遍历全体状态/装备、检查观察关系、扫描全图 timed terrain | 签名构造时间、分配量、不同失效原因 |
| L2 actor navigation 重建 | 占位 snapshot 更新会清 L2；即使 L1 拓扑命中，仍要处理 timed terrain、aura、屏障等动态表 | L1 查找和 L2 bake 分开计时 |
| aura 预烘焙 | 按覆盖区域散射，并为被覆盖格子建立列表、执行合并 | 覆盖格数、列表数量、合并耗时 |
| Phase 多目标搜索 | 每个目标重复初始化扩展状态数组和队列 | 每目标扩展数、初始化时间、总查询时间 |
| preview 元数据 | `Create/Fork` 仍复制 components、单位 ID 列表、timeline 等 | 根 CoW 之外的复制量 |
| 装备授予技能的 reaction preview | 有条件地调用 `CreateFullCopy`，复制完整单位和格子 | 此分支出现次数、全量复制耗时与字节数 |
| 路径结果与 workspace | 部分数组仍直接 `new`；缓存读写有逐候选防御性复制 | 结果数量、bytes/query、workspace 重建率 |

对应代码包括：[移动签名扫描][src-signature]、[动态导航表][src-nav-bake]、[预览元数据复制][src-detached]、[装备授予技能全量复制][src-full-copy]。

特别注意：`ComputeMoveCostCacheSignature` 在同一次绑定内按 actor 缓存，**不是每个 path query 都重新扫描**。优化应针对它真实的调用频率。若要改为 revision，应先把状态、aura、装备、观察性、时间与 terrain field 的失效矩阵补齐，避免用漏失效换高命中率。

### 7.1 已经落地、应保留的设计

静态检查确认了几项实质改进：

- `SanitizedBattleView` 与 `MAGICARCH004` 架构守卫已经存在。
- 地形拓扑 revision 与占位 revision 已拆开。
- 根 CoW、ReadView、位面池化、复用 stamp 和桶队列已实现。
- 静态地形费用与 timed terrain 附加费用分别做滑窗最大值，再相加，保留了规则语义。
- 无隐匿时存在免整图脱敏复制的路径。

这些为优化提供了基础，但需要生产接线和完整测量闭环来兑现收益。

参考：[架构守卫][src-analyzer]、[双费用滑窗实现][src-nav-bake]。

---

## 8. 验收仪表的测量边界

### 8.1 决策耗时漏了准备阶段

目前顺序是：

```text
ensure_ai_action_plan
CreateSanitizedView
create_ai_context
bind_ai_helpers
开始 advance:choose_command 计时
```

因此，`choose_command <600µs` 即使成立，也不能证明包含脱敏和绑定的完整决策成本低于 600µs。尤其本次发现的脱敏与缓存重绑定成本，就落在这个 span 之外。

参考：[实际计时位置][src-timing]。

建议保留旧 `choose_command` 口径用于历史对比，同时新增完整 `decision_wall`：覆盖动作计划准备、脱敏、上下文、绑定、选择和结果交付；命令执行另计。

### 8.2 分配统计包含了命令执行

大压测在整个 `executionLoop.AdvanceStep` 两侧调用 `GC.GetAllocatedBytesForCurrentThread()`，范围包括准备、决策、执行和 trace 等工作。

参考：[分配采样边界][src-allocation]。

建议明确区分：

| 指标 | 用途 |
| --- | --- |
| 评估段 `allocated_bytes / decision` | 验收评估分配下降 |
| 整个 `AdvanceStep` 的字节数与耗时 | 检查整体成本是否转移或反弹 |
| `GC.CollectionCount(0/1/2)` | 辅助观察回收行为 |
| 冷构建、热查询的寻路时间 | 解释缓存收益与最坏开销 |

`GC.CollectionCount(0)` 是回收次数，不是分配字节数。下降比例应以同口径数据计算：

\[
\text{分配下降比例}
=1-\frac{\text{新版本每次决策分配字节}}
        {\text{旧版本每次决策分配字节}}
\]

旧 JSON 缺少这些字节数据，因此目前无法直接计算“下降超过 90%”。

### 8.3 正式对照需要保存的来源信息

每组结果至少保存：

- 源码完整 SHA、工作树是否有改动；
- 构建命令、实际加载程序集路径与 hash；
- Godot、.NET、操作系统与 CPU 信息；
- 构建配置和有效诊断开关；
- fixture、场景、种子策略、预热与实测次数；
- 完成政策、样本数、退出码；
- 原始 JSON 与运行日志。

诊断构建和正式计时构建应分别报告。测试打印 PASS 后若进程异常退出或出现生命周期错误，不能记为完整成功。

---

## 9. 优化优先级

下面的 P0/P1/P2 表示建议执行顺序。

| 优先级 | 工作 | 完成标准 |
| --- | --- | --- |
| **P0** | 补齐 SLA 检查与测量来源 | 四项指标分别输出结果；缺数据、零样本、异常退出不能通过；记录源码、程序集、机器、构建与探针开关 |
| **P0** | 验证并修复宏拓扑释放、动态 goal seed 两个正确性风险 | 最小回归先失败、修复后通过；热缓存与冷缓存结果一致 |
| **P1** | 优化实际生产距离带路径 | 先测搜索节点与分段成本，再接入共享/有界搜索；保留 Phase、合法性与平局规则 |
| **P1** | 修复隐匿决策的缓存身份与 CoW 复制放大 | 连续脱敏决策能安全复用合适层级；固定候选下，无关单位扩容不再导致不必要的全体复制 |
| **P2** | 减少签名扫描、L2 全量重建和 Phase 重复搜索 | 根据分段数据消除重复工作，并完成对应失效与等价回归 |
| **P2** | 收紧剩余对象分配和结果物化 | 用 bytes/decision 证明收益；同时记录池保留容量与整体决策时间 |

目前不应承诺某一项优化能直接把 37.788ms 降到 0.6ms。这个幅度需要同机的新基准和分段结果支撑，尤其还要覆盖预览成本。

---

## 10. 可直接交给 Codex 的验证命令

以下为 **Bash**，在项目根目录执行。前提是机器已安装 **.NET 8、Godot 4.6.2 .NET 版**，并具备项目所需资源。构建与 Godot 执行保持串行。

**状态说明：下列命令是已核对入口与参数的待执行验证方案，不代表本轮已经执行并通过。**

### 10.1 A：记录环境，先跑正确性

```bash
set -euo pipefail

AI_REVIEW_OUT="$(mktemp -d /tmp/magic-ai-review.XXXXXX)"
export AI_REVIEW_OUT

git rev-parse HEAD > "$AI_REVIEW_OUT/head.txt"
git status --porcelain=v1 > "$AI_REVIEW_OUT/worktree-status.txt"
dotnet --info > "$AI_REVIEW_OUT/dotnet.txt"
godot --version > "$AI_REVIEW_OUT/godot.txt"
lscpu > "$AI_REVIEW_OUT/cpu.txt"

dotnet build magic.csproj -c Debug \
  -p:MagicEnableAiMutationDiagnostics=true \
  -p:MagicEnablePreviewBorrowDiagnostics=true \
  -p:MagicEnablePreviewCopyDiagnostics=true

dotnet run --project \
  tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj

dotnet build \
  tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj

for test_name in \
  run_battle_state_cow_preview_regression.cs \
  run_battle_ai_sanitized_view_regression.cs \
  run_battle_ai_phase0_safety_regression.cs \
  run_battle_ai_mutation_guard_regression.cs \
  run_actor_navigation_grid_equivalence_regression.cs \
  run_battle_movement_query_service_lifecycle_regression.cs \
  run_battle_grid_service_pathfinding_invariants_typed.cs \
  run_movement_query_contract_matrix_regression.cs
do
  python3 tests/run_regression_suite.py \
    --pattern "$test_name" \
    --jobs 1 \
    --fail-on-output-error \
    --lifecycle-correctness \
    --log-file "$AI_REVIEW_OUT/$test_name.log"
done
```

这八个文件名和参数均已核对。`--pattern` 是子串匹配，不支持用正则 `A|B` 合并这八项。

T1.6 最终收口还要求完整 routine/lifecycle 回归；在上述正确性诊断构建下运行：

```bash
python3 tests/run_regression_suite.py \
  --jobs 1 \
  --fail-on-output-error \
  --lifecycle-correctness \
  --log-file "$AI_REVIEW_OUT/routine.log"
```

### 10.2 B：采集当前 6v40 基准

先关闭诊断计数，避免把诊断构建的开销混入正式性能对照：

```bash
dotnet build magic.csproj -c Debug \
  -p:MagicEnableAiMutationDiagnostics=false \
  -p:MagicEnablePreviewBorrowDiagnostics=false \
  -p:MagicEnablePreviewCopyDiagnostics=false

timeout 45m python3 \
  tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline_check.py \
  --godot godot \
  --scenarios large_6v40 \
  --repeat-count 6 \
  --output "$AI_REVIEW_OUT/6v40.json" \
  2>&1 | tee "$AI_REVIEW_OUT/6v40.log"
```

这里是预热 1 轮、实测 5 轮。包装脚本会清除更新基准的环境变量，不会直接覆盖入库基线。

**这仍然是当前默认 headless 路径的 Debug 对照。**不能仅执行 `dotnet build -c Release`，随后照常启动 headless，就宣称测到了 Release。最终 SLA 若以优化构建为准，Codex 必须确认实际加载的程序集路径、配置和 hash，再建立对应对照。

参考：[构建诊断默认值][src-project]。

若相对回归门禁返回非零，应保留 JSON 单独检查绝对指标；若超时或异常退出，则本次运行不构成成功验收。上面的 `set -e` 会在非零退出时停止当前脚本，Codex 应读取日志、保留输出路径，并把下一个检查作为独立命令执行。`timeout` 返回 124 时应明确记录为超时。

### 10.3 C：对当前 JSON 加一道真正的 600µs 检查

这段可以直接执行，不依赖新增 C# 接口：

```bash
python3 - "$AI_REVIEW_OUT/6v40.json" <<'PY'
import json
import sys

with open(sys.argv[1], encoding="utf-8") as f:
    report = json.load(f)

scenario = report["scenarios"]["large_6v40"]
metric = scenario["layers"]["choose_command"]
runs = scenario["runs_meta"]

assert report["ai_mutation_guard_enabled"] is False
assert report["repeat_measured"] >= 3
assert len(runs) == report["repeat_measured"]
assert metric["call_count"] > 0
assert all(
    r["battle_ended"]
    and r["trace_balanced"]
    and not r["trace_truncated"]
    for r in runs
)

avg_us = metric["total_usec"] / metric["call_count"]
print(
    f"choose_command: avg={avg_us:.3f}us, "
    f"p95={metric['p95_usec']}us, n={metric['call_count']}"
)

if avg_us >= 600:
    raise SystemExit(
        f"T1.6 FAIL: choose_command average {avg_us:.3f}us >= 600us"
    )
PY
```

用 `total_usec / call_count`，避免只检查已经取整的 `avg_usec`。这验证的是现有 `choose_command` 边界；完整 `decision_wall` 仍需新增仪表。

本检查不能取代运行进程退出状态和程序集来源检查。只应对已确认正常完成、来源正确的当前 JSON 执行验收。

### 10.4 D：运行 50×50/120 实体诊断

```bash
timeout 45m env \
  AI_LARGE_BENCH_WARMUP_AI_TURNS=120 \
  AI_LARGE_BENCH_MAX_AI_TURNS=600 \
  AI_LARGE_BENCH_MEASURED_RUNS=3 \
  AI_LARGE_BENCH_MAX_ITERATIONS=50000 \
  AI_LARGE_BENCH_MUTATION_GUARD_ENABLED=false \
  AI_LARGE_BENCH_OUTPUT_FILE="$AI_REVIEW_OUT/50x50.json" \
  godot --headless --path . \
    --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs \
  2>&1 | tee "$AI_REVIEW_OUT/50x50.log"
```

这些环境变量是现有接口。120 次预热、600 次测量上限、3 轮是建议采样配置。

该脚本明确属于 **bounded diagnostic**。它目前不会自动验证 400µs、生产跨步命中率 90% 或分配下降 90%。

### 10.5 E：交给 Codex 补齐的验证工作

可直接按下面的范围派发：

> **固定审查版本与测量环境，先补验证，不以更新旧基线代替达标。**
>
> 1. 新增完整 `decision_wall`，保留原 `choose_command`。
> 2. 在实际生产距离带入口分段记录：签名构造、L2 bake、目标枚举、搜索、排序、结果物化；输出扩展节点数。
> 3. 分别输出 topology、distance-field、path-result 的 hit/miss；另计新决策首次查询的跨步命中，禁止用同决策重复查询抬高跨步比例。
> 4. 在相同评估边界采集 bytes/decision，并对前后版本运行相同 fixture、相同构建与探针配置。
> 5. 增加“第 33 个拓扑淘汰后重查旧 actor”和“占位释放新增 goal、热冷距离场一致”两条回归。
> 6. 增加连续隐匿决策、不同观察者、无关单位扩容的缓存与 CoW 回归。
> 7. SLA 检查对缺场景、缺指标、零样本、异常退出明确失败；将性能等价回归与规则修复导致的择路变化分别报告。

当前最值得推进的下一步，是把真实生产路径、正确性回归和四项验收计数接起来。这会直接决定后续应该优先削减搜索、修复缓存生命周期，还是处理预览复制，而不必继续依赖旧基准或类名推测性能。

---

## 源码引用说明

所有源码链接均固定到本次审查的 `f6be760de5f4462ee5f2dacc0e8f14b74786a5dc`，避免 `main` 后续变化导致引用漂移。版本差异链接固定比较指定重构提交与审查时的 main。

本报告提出的待补回归、待补指标与优化方案不代表当前已经存在、已经实施或已经通过。


[src-compare]: https://github.com/lu1434417495-sys/magic/compare/82795afed7e2ad735d9b856adca98345d67b1af1...f6be760de5f4462ee5f2dacc0e8f14b74786a5dc
[src-project]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/magic.csproj#L1-L21
[src-tasks]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/docs/proposals/battle/battle_ai_architecture_optimization_tasks_v2_1.md#L398-L416
[src-baseline]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tests/battle_runtime/benchmarks/baselines/ai_baseline.json#L1-L91
[src-checker]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline_check.py#L14-L18
[src-diff]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tests/battle_runtime/benchmarks/ai_baseline_diff.cs#L127-L194
[src-hit-test]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tests/battle_runtime/runtime/run_actor_navigation_grid_equivalence_regression.cs#L634-L743
[src-large-pass]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs#L217-L258
[src-move-evaluator]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/ai/BattleAiMoveToRangeCandidateEvaluator.cs#L262-L274
[src-nav-dispatch]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L925-L1009
[src-nav-budget]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L1972-L2049
[src-default-budget]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L2380-L2393
[src-phase-loop]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.Spatial.cs#L67-L113
[src-phase-search]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/ActorNavigationGrid.cs#L2351-L2437
[src-macro-cache]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/MacroNavigationField.cs#L440-L534
[src-macro-key]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/MacroNavigationField.cs#L6-L17
[src-actor-cache]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L344-L395
[src-goals]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L1197-L1242
[src-observation]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/rules/BattleObservationRules.cs#L13-L117
[src-binding]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/bridges/BattleAiDecisionBindingBridgeService.cs#L68-L118
[src-nav-lifecycle]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L532-L585
[src-detached]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/rules/BattleDetachedPreviewState.cs#L54-L248
[src-cow]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/core/BattleState.PreviewBacking.cs#L358-L380
[src-signature]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs#L1381-L1499
[src-nav-bake]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/queries/ActorNavigationGrid.cs#L1623-L2044
[src-full-copy]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/preview/BattleCommandPreviewService.cs#L221-L250
[src-analyzer]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tools/architecture/Magic.ArchitectureAnalyzers/AiSanitizedViewAnalyzer.cs#L13-L88
[src-timing]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/scripts/systems/battle/runtime/composition/BattleRuntimeModule.cs#L1068-L1110
[src-allocation]: https://github.com/lu1434417495-sys/magic/blob/f6be760de5f4462ee5f2dacc0e8f14b74786a5dc/tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs#L396-L424

