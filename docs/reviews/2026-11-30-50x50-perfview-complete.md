# 50×50 Release 完整战斗 PerfView 分析

## 战斗结果

50×50 地图的 120 个单位从开局运行到 `battle_ended`，敌方获胜，存活 24 个单位，玩家方存活 0 个。战斗耗时 1,049.742 秒（17 分 29.742 秒），共 6,324 次 AI 决策，其中常规 3,141 次、复杂 3,183 次，最终 5,540 TU、9,983 次迭代。压测报告为 `trace_balanced=true`、`trace_truncated=false`，生命周期报告的 `effective=0`、`failures=0`。

## 采集条件

- 从 `E:/game/magic` 的 `main` 工作区（`d1049c03ab5c387157f33eae897028680fe31256`，含本地改动）构建 Release，构建退出 0、0 警告、0 错误。跑在官方 Godot 4.6.2 Mono 无头进程和 .NET 8.0.34 上，已核对实际加载的 `magic.dll` 为 Release，MVID 为 `362bfa98-edab-4ca0-8e3b-a634d7fac025`，SHA-256 为 `4788142e0756564b8a16df990689be8130daae3504531a0e7e9644ab74346847`。
- 夹具版本 3，默认随机源，1 局、0 热身，AI 决策与迭代上限均为 `Int32.MaxValue`，未开启僵局日志。启用基准的决策及距离带探针。运行结束后逐个还原并核对 `.godot/mono/temp/bin/Debug` 下的 `magic.dll`、`magic.pdb`、`magic.runtimeconfig.json`。
- PerfView 在启动 Godot 前采集 `Default+Profile` 内核事件及 `Default` CLR 事件，无时限、无循环覆盖。初次 `stop` 的位置参数被拒绝，改用 `/DataFile` 后停止。三个原始分卷的 ETW 头均报告 0 个丢失事件。ETLX 含 537,278,328 条全系统事件，未截断。采集写入停止后读取原始分卷，按实际 Godot 进程 PID 26856 过滤。其存续时间为 21:59:50.775–22:17:28.703，进程和控制台启动器的 ETW 退出码均为 0。
- 进程加载了 `GodotSharp/Api/Debug/GodotSharp.dll`，原生 Godot 可执行文件缺少 PDB。默认 CLR 事件可能带来额外开销，本页墙钟数字适用于此无头压测的采集条件。

## 基准计时与分配

| 指标 | 累计墙钟 | 平均 | P95 | 最大值 |
| --- | ---: | ---: | ---: | ---: |
| AI 步骤 | 976.78 s | 154.46 ms | 338.71 ms | 21.558 s |
| `ChooseCommand` | 532.43 s | 84.19 ms | 200.27 ms | 21.485 s |
| `IssueCommand` | 440.60 s | 69.67 ms | 139.01 ms | 1.037 s |
| `preview:skill` | 324.25 s | 7.11 ms | 20.77 ms | 7.011 s |
| `decide:ground_skill` | 202.45 s | 16.84 ms | 67.05 ms | 12.893 s |

计时表含嵌套范围。复杂单位 `ChooseCommand` 的 P95 为 409.47 ms，常规单位为 116.11 ms。距离带查询 2,198 次，累计 2.12 秒，约为整局墙钟的 0.20%。

主线程累计分配 201,238,920,696 B（187.42 GiB）。单次 AI 步骤平均分配 28.67 MiB，P95 为 64.47 MiB。基准期间 `GC.CollectionCount` 的 Gen0/1/2 增量为 12,149 / 4,320 / 156，这组计数按收集所涉及的各代累计。

## ETW 主线程 CPU

采样间隔 1 ms。Godot 进程有 1,653,935 个 CPU 样本，其中战斗主线程有 1,044,768 个，占 63.17%。主线程样本中 97.79% 的调用栈包含基准的 `RunPass`。按栈顶模块统计如下。

| 栈顶模块 | 样本 | 主线程占比 |
| --- | ---: | ---: |
| GodotSharp | 350,764 | 33.57% |
| `magic` | 215,498 | 20.63% |
| CoreCLR / JIT | 201,808 | 19.32% |
| .NET BCL | 196,881 | 18.84% |
| 无法归属的模块 | 33,067 | 3.17% |
| Windows / 内核 | 30,708 | 2.94% |
| 原生 Godot | 10,617 | 1.02% |
| 其他模块及缺栈样本 | 5,425 | 0.52% |

`ChooseCommand` 和 `IssueCommand` 分别出现在 49.13% 和 41.48% 的主线程样本栈中。`PreviewSkillCommand` 外层为 29.85%，`RefreshObservations` 为 26.05%，`HasClearTargetLine` 为 22.39%。这些是包含子调用的占比，调用范围可以重叠。栈顶热点包括 `StringName.Equals`（6.84%）、`godot_string_name.movable.get_DangerousSelfRef`（6.11%）、`BattleSkillLineOfSightRules.ClearEdge`（3.76%）和 `BattleEquipmentResourceRules.Reconcile`（2.54%）。原生 Godot 的 1.02% 采用栈顶模块口径。

## GC 与分配来源

- `SuspendForGC` 和 `SuspendForGCPrep` 合计暂停 114.342 秒，占 1,057.922 秒采样跨度的 10.81%，最长一次 108.24 ms。ETW 捕获 12,203 次有配对起止事件的 GC，按收集深度计数为 Gen0 7,846、Gen1 4,179、Gen2 178。GC 起止时间含并发工作，暂停时间按 `SuspendEE` 至 `RestartEEStop` 计算。
- Finalizer 线程占进程样本的 35.48%，其中 93.3% 的栈经过 `SendFinalizeObjectEvent`。这部分体现默认 CLR 采集的事件写入开销。本次使用带采样的墙钟时间。
- 1,887,042 个 `GCAllocationTick` 对应约 188.08 GiB 的进程分配估计。最高的三类是 `DecoderReplacementFallbackBuffer`（8.37%）、`Enumerator<Godot.StringName>`（5.84%）、`System.String`（5.65%）。按栈中最近的 `magic` 方法归因，前三项是 `BattleRootDamageCommandState` 构造（约 6.79 GiB）、`ActiveBindingIndex.Collect`（约 5.98 GiB）和 `BattleEquipmentHuntRules.TryResolveActiveBindingKey`（约 5.73 GiB）。

这局的主要成本集中在选招和提交命令。性能数据把 CPU 热点落到了技能预览、观察刷新及视线判定，把分配热点落到了根伤害状态和装备绑定路径。距离带查询占墙钟 0.20%，原生 Godot 占主线程 CPU 栈顶样本 1.02%。结果来自默认随机源的一局战斗和无头宿主。


## 源码级归因

复用同一份 ETLX，重放了 Godot PID 26856 的 1,887,042 个分配事件，并筛选战斗线程 TID 34408 的 1,044,768 个 CPU 样本。代码定位使用采集时同一份 Release portable PDB，核对了下列源码的文档校验和。表内按调用栈包含的方法计数，只有明确标为互斥的分组可直接相加。JIT 内联和返回地址可能让序列点落在相邻语句，下面以调用链和语句共同定位。

### 最慢选招卡在装备防御预览

ETW 中最长的连续选招窗口为采集后 116.426–137.910 秒，跨度 21.483610 秒，与基准记录的 21.485374 秒最慢选招相差 1.764 ms。该窗口有 21,244 个主线程样本，其中地面技能候选占 13,857 个，单位技能候选占 6,802 个。轨迹未记录该回合的行动者 ID、具体技能 ID 或候选数量。

| 预览路径 | 窗口样本 | 占窗口样本 |
| --- | ---: | ---: |
| 装备防御期望投影 | 18,935 | 89.13% |
| 合并防御期望分支 | 11,034 | 51.94% |
| 生成分支状态签名 | 10,918 | 51.39% |
| 刷新堡垒光环免疫 | 7,130 | 33.56% |

1. **每个存活分支都重新生成签名。** 伤害效果按豁免结果分叉，阶段内在每个伤害效果结束后合并分支。合并对每个分支调用 Build，采集版本的该调用未传入 SignatureScope。BuildHash 因此重新取出并排序全体单位 ID，再逐个写入单位装备、状态和时序签名。带时序账本的单位还会进入 ToPlainSnapshot，其中 HuntPlainSnapshot 构造普通字典。签名路径在这个窗口内采样估算分配 3.47 GiB，仅最近调用为 HuntPlainSnapshot 的分配约 0.92 GiB。 [分支合并](../../scripts/systems/battle/rules/BattleEquipmentDefenseCommandPreviewRules.Expected.cs#L267) · [单位签名遍历](../../scripts/systems/battle/rules/BattleDamagePreviewResult.cs#L472) · [时序签名](../../scripts/systems/battle/core/BattleEquipmentTemporalState.cs#L20) · [猎取快照](../../scripts/systems/battle/core/BattleEquipmentTemporalState.Hunt.cs#L62)
2. **每个有效伤害分支都刷新整盘堡垒光环。** ResolveExpectedStages 在一次伤害分支结算后调用 RefreshAuraImmunities。外层遍历全体单位，每个存活目标在 FortressAuras 内再次遍历单位，检查同阵营、装备来源、生效状态和范围。写入已有变化检查，双层扫描发生在该检查前。 [分支结算后的刷新](../../scripts/systems/battle/rules/BattleEquipmentDefenseCommandPreviewRules.Expected.cs#L203) · [堡垒光环扫描](../../scripts/systems/battle/rules/BattleEquipmentDefenseRules.cs#L194)

该窗口主线程分配估计 4.77 GiB，GC 停顿合计 1.627 秒。全局选招中也能看到这些路径。选招 513,303 个样本按互斥的候选类型分为单位技能 248,479（48.41%）、地面技能 193,586（37.71%）、接近射程 49,016（9.55%）及其他。防御投影在整个选招范围出现 64,538 次，分支签名出现 41,333 次。 [单位技能正式预览](../../scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs#L207) · [地面技能正式预览](../../scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs#L318) · [装备防御投影](../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.cs#L866)

### 整局命令提交卡在逐对刷新视线

IssueCommand 的 433,420 个样本中，257,213 个（59.34%）进入 RefreshObservations。同一批刷新样本中，220,911 个（85.89%）进入 HasClearTargetLine，172,784 个（67.18%）进入 ClearEdge。提交范围之外还有 14,930 个观察刷新样本。主要触发路径为提交内推进隐匿时间（103,834 个刷新样本）、单位技能提交的隐匿处理（70,722 个），以及移动格落点和位置变更回调。 [观察刷新双层循环](../../scripts/systems/battle/runtime/movement/BattleConcealmentService.cs#L429) · [提交技能刷新](../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Stealth.cs#L112)

最热的操作是 RefreshObservations 内对每个目标和对方存活观察者调用 HasObservablePath，进而遍历占位格配对，再沿射线逐边查边缓存和单格可进入性。提交中的 ClearEdge 子树有 37,007 个栈顶样本落在方法本身，有 23,295 个落在 Vector3I 字典的 FindValue。可见标签列表复制也发生在观察者循环内部。 [观察入口](../../scripts/systems/battle/rules/BattleObservationRules.cs#L210) · [占位格配对](../../scripts/systems/battle/rules/BattleSkillLineOfSightRules.cs#L41) · [逐边热点](../../scripts/systems/battle/rules/BattleSkillLineOfSightRules.cs#L359)

装备资源对账另占提交样本的 8.94%（38,749）；其中 34,167 个样本映射到遍历全体单位和所有绑定的两层循环。 [装备资源对账](../../scripts/systems/battle/rules/BattleEquipmentResourceRules.cs#L104)

### 分配落点

- BattleRootDamageCommandState 构造约 6.79 GiB，约 5.81 GiB 在选招内。构造函数遍历全体单位，为每个单位建立初始状态集合，并写死亡序列。主要入口包括对候选威胁预算和目标伤害期望的估算。 [根状态构造](../../scripts/systems/battle/core/BattleAttackActionContext.cs#L203) · [威胁预算入口](../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.TargetMetrics.cs#L626)
- ActiveBindingIndex.Collect 约 5.98 GiB，其中约 5.47 GiB 为 ActiveEquipmentAbilityBinding[]。命令提交中常见调用者为移动范围、空间和治疗装备对账，选招中常见调用者为减伤光环查询。 [装备绑定列表](../../scripts/systems/battle/runtime/equipment/BattleEquipmentAbilityRuntimeService.BindingIndex.cs#L73)
- TryResolveActiveBindingKey 约 5.73 GiB，最近调用归因全部落在 StringName 枚举器。PDB 将热点落在 RequiredEffectiveTraitIds 和 ExcludedEffectiveTraitIds 两个 foreach。选招中仅 AcceptRoot → ReconcileProgress → GetActiveProfiles 的这两条路径就估算分配 2.35 GiB。 [猎取绑定枚举](../../scripts/systems/battle/rules/BattleEquipmentHuntRules.cs#L52)


## GC 停顿和分配细查

按采集中的首末 BattleRuntimeModule.advance 样本界定战斗段，1,048.949 秒内有 12,305 次完整 GC 暂停，累计 113.336 秒（10.80%），P95 为 17.67 ms、P99 为 25.45 ms，最长 86.40 ms。全进程最长 108.24 ms 出现在退出时 GodotObjectLifecycle.CollectPendingFinalizers 的显式回收，次长 98.25 ms 出现在开战前的技能内容投影。12,203 次 GCStart 中有 12,184 次 AllocSmall（99.84%）、17 次 Induced、2 次 AllocLarge。GCHeapStats 的回收后堆大小中位数为 153.37 MiB，最大 210.78 MiB。 [退出终结器屏障](../../scripts/systems/platform/GodotObjectLifecycle.cs#L16) · [.NET GC 事件字段](https://learn.microsoft.com/en-us/dotnet/fundamentals/diagnostics/runtime-garbage-collection-events)

用停顿前后各 5 ms 内最近主线程样本判定所处阶段，只在两侧均能归入同一阶段时统计。选招期间约 79.43 秒，提交期间约 20.70 秒，其他约 5.39 秒，归属不明 8.83 秒。选招样本两侧均有技能预览时累计约 42.35 秒，两侧均有威胁投影时累计约 10.43 秒。子树可重叠，这些数据表示停顿发生时的调用路径。21.484 秒选招窗口内 GC 暂停为 1.627 秒。

| 采集时分配路径 | GCAllocationTick 估计 | 口径 |
| --- | ---: | --- |
| 选招 | 136.74 GiB | 进程累计估计的 72.70% |
| 提交命令 | 39.55 GiB | 进程累计估计的 21.03% |
| 选招中的技能预览 | 82.83 GiB | 含子调用 |
| 选招中的单位复制 | 47.15 GiB | 含子调用，与预览可重叠 |
| 选招中的威胁投影 | 16.69 GiB | 含子调用，约 16.29 GiB 的栈经过威胁伤害估算 |
| 选招中的分支签名 | 12.06 GiB | 含子调用 |
| 选招中归属于纯 AI 模块的分配 | 8.97 GiB | 按最近项目帧，约占选招分配 6.56% |

纯 AI 里最大的两个最近分配点是 GroundTargetCoordSet 构造（0.82 GiB）和 EnumerateGroundTargetCoordSetsTyped（0.70 GiB）。后者先生成坐标列表，前者再逐格复制入自身的 List。评分输入指纹整条调用链估计约 0.12 GiB。 [候选坐标复制](../../scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs#L25) · [候选坐标生成](../../scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs#L1904)

### 当前工作树复核

采集后，根伤害状态已改为按需建立状态集合，猎取特性已改用具体值类型枚举器，观察刷新会比较标签后再复制，期望分支合并已能在满足条件时共用签名 scope。以上是源码对照，改动后的分配量和停顿需要新采集。 [根伤害状态](../../scripts/systems/battle/core/BattleAttackActionContext.cs#L200) · [猎取特性](../../scripts/systems/battle/rules/BattleEquipmentHuntRules.cs#L102) · [标签更新](../../scripts/systems/battle/runtime/movement/BattleConcealmentService.cs#L472) · [分支签名 scope](../../scripts/systems/battle/rules/BattleEquipmentDefenseCommandPreviewRules.Expected.cs#L267)

当前可继续核查三处。ActiveBindingIndex.Collect 仍在未提供 destination 时初始化 List 和底层数组，旧采集估计 5.98 GiB，其中数组 5.47 GiB。GetSortedStatusEffectIds 的比较器仍对两个 StringName 调用 ToString，旧采集最近帧中的解码缓冲和字符串合计约 4.33 GiB。时序签名遇到非空账本仍调用 ToPlainSnapshot，HuntPlainSnapshot 仍构造字典和数组，旧采集只归到该方法的估计为约 2.93 GiB。 [装备绑定列表](../../scripts/systems/battle/runtime/equipment/BattleEquipmentAbilityRuntimeService.BindingIndex.cs#L73) · [状态 ID 排序](../../scripts/systems/battle/core/BattleStatusEffectCollection.cs#L68) · [时序签名](../../scripts/systems/battle/core/BattleEquipmentTemporalState.cs#L29) · [猎取快照](../../scripts/systems/battle/core/BattleEquipmentTemporalState.Hunt.cs#L62)

二次分析明细在采集目录的 source-attribution/gc-code.log、gc-runtime-summary.log 和 gc-boundaries.log。

## 复核文件

本次运行目录为 `C:/Users/14344/AppData/Local/Temp/magic-perfview-full/20261130-215945-940cdd/`。`benchmark.json` 记录战斗终局与计时，`trace-metadata.json` 记录 ETW 覆盖和退出码，`perfview-analysis.log` 包含转换诊断与分层汇总。二次分析的范围计数、PDB 调用点、最长窗口和分配栈见 `source-attribution/source-attribution.log` 与 `source-attribution/focus.log`。`split-trace/` 保留三份原始 ETL 及可直接打开的 ETLX。TraceEvent 从基础 ETL 发现内核和 CLR 分卷。 [TraceEvent 分卷读取源代码](https://github.com/microsoft/perfview/blob/main/src/TraceEvent/ETWTraceEventSource.cs#L651-L669)
