# 50×50 Release 战斗性能修复与配对实测

## 热点和改动

原报告记录一场 50×50、120 单位的自然结束战斗。Godot PID 26856、战斗主线程 TID 34408，主线程有 1,044,768 个 CPU 样本，整局 6,324 次决策、1,049.742 秒。按本次要求直接采用该次 PerfView 归因。下表的 CPU 样本按栈包含的方法计数，父子范围有重叠。分配量是 `GCAllocationTick` 按字节估算，进程分母为 1,887,042 个事件、约 188.08 GiB。[原报告及采集条件](2026-11-30-50x50-perfview-complete.md#源码级归因)

| 路径 | 原报告实测 | 开工时源码与本次修复 |
| --- | --- | --- |
| 命令提交后的观察 | `IssueCommand` 的 433,420 个样本中，257,213 个进入观察刷新（59.34%）。在这 257,213 个样本内，220,911 个进入目标视线（85.89%），172,784 个进入逐边检查（67.18%）。时间推进和单位技能提交分别触发 103,834 和 70,722 个刷新样本，移动落点与位置回调也会触发。 | 原行 429、210、41/359。工作树已有位置回执和无集合分配的布尔射线。同一几何输入仍会逐对重算。本次为每场观察服务复用有方向的单位对视线，并在首次看到新标签序列时复制阵营知识。[观察刷新](../../scripts/systems/battle/runtime/movement/BattleConcealmentService.cs#L430) · [几何缓存](../../scripts/systems/battle/rules/BattleSkillLineOfSightRules.cs#L15) |
| 防御预览的分支签名 | 最慢选招窗口 21.483610 秒，基准最大值 21.485374 秒，相差 1.764 ms。窗口 21,244 个主线程样本中，18,935 个经过装备防御投影（89.13%），10,918 个经过签名（51.39%）。签名路径约占该窗口 4.77 GiB 分配中的 3.47 GiB。 | 原行 267、341、472。已有的 `BuildScope` 用于后续伤害分支，本次接入装备期望预览。每批先取同根分支所改单位的并集。需沿用旧完整键的批次回到全量计算。[期望分支合并](../../scripts/systems/battle/rules/BattleEquipmentDefenseCommandPreviewRules.Expected.cs#L267) · [签名范围](../../scripts/systems/battle/rules/BattleDamagePreviewResult.cs#L341) |
| 同一窗口的堡垒免疫 | 7,130 / 21,244 个样本（33.56%）经过光环刷新。该窗口合计 GC 停顿 1.627 秒。轨迹未记录行动单位或技能 ID。 | 原行 203、194、207。旧实现为每个存活目标重扫全体来源。现在每次刷新先收集已生效的堡垒，再为每个目标检查这些来源。保留每个伤害分支结算后的刷新。[分支结算](../../scripts/systems/battle/rules/BattleEquipmentDefenseCommandPreviewRules.Expected.cs#L203) · [光环刷新](../../scripts/systems/battle/rules/BattleEquipmentDefenseRules.cs#L207) |
| 根伤害命令的起始快照 | 最近项目调用归因约 6.79 GiB，其中选招约 5.81 GiB。 | 原行 203。只读遍历已存在。现在为空状态单位省去集合，按单位数预留死亡序列表，分支共享构造时冻结的状态与死亡序列。后续伤害记录和反应预留由各分支分别持有。[根命令](../../scripts/systems/battle/core/BattleAttackActionContext.cs#L203) · [职业受击记录](../../scripts/systems/battle/core/BattleRootDamageCommandState.Profession.cs) |
| 装备绑定结果 | 最近项目调用归因约 5.98 GiB，其中结果数组约 5.47 GiB。报告将调用定位到命令装备对账和预览减伤光环。 | 原行 73。绑定索引已支持传入结果列表。本次在减伤光环、移动区域、空间、治疗和时序装备的遍历中，每次调用复用一个局部列表。各次嵌套调用独立持有结果，优先级和绑定 ID 排序沿用索引实现。[绑定索引](../../scripts/systems/battle/runtime/equipment/BattleEquipmentAbilityRuntimeService.BindingIndex.cs#L73) · [减伤光环](../../scripts/systems/battle/runtime/equipment/BattleEquipmentAttackModifierResolver.cs#L1256) |
| 猎取绑定的特性门槛 | 最近项目调用归因约 5.73 GiB，分配类型均为 `Enumerator<Godot.StringName>`。其中选招中经 `AcceptRoot → ReconcileProgress → GetActiveProfiles` 的两条特性路径合计约 2.35 GiB。 | 原行 61、63。属性声明为只读集合，正式投影由 `HashSet` 包装。现在空集合直接通过，正式非空集合用值类型枚举器，按原顺序在第一个不合格特性处返回。[特性门槛](../../scripts/systems/battle/rules/BattleEquipmentHuntRules.cs#L102) · [值类型枚举器](../../scripts/player/progression/equipment_abilities/EquipmentAbilityRuntimeDefinitions.cs#L1168) |

### 行为边界

整局选招共 513,303 个主线程样本，其中 64,538 个经过防御投影，41,333 个经过分支签名。最慢窗口的 89.13% 适用于该窗口，整局命令提交的 59.34% 适用于提交范围。下文的前后差值衡量整组修复。[源码级归因](2026-11-30-50x50-perfview-complete.md#源码级归因)

每格落点先执行位置提交及装备反应，脚步和声音记忆随后更新。技能提交还会揭露施法者或发声，时间推进可以使隐匿、搜索或声音到期。这些边界都继续执行观察。缓存只保存方向固定的几何结果，两端实际占位、观察者跨地形能力、地形、临时边或地图变化会触发重算。隐匿检测、真视、阵营分享及最后已知坐标和时间继续按原观察者顺序求值。[移动和时间推进](../../scripts/systems/battle/runtime/movement/BattleConcealmentService.cs) · [技能提交](../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Stealth.cs) · [阵营观察](../../scripts/systems/battle/rules/BattleObservationRules.cs)

签名仍包含根命令预留、重掷账本、随机链选择、护卫反应状态和累计结果。共根检查同时验证观察投影和单位、格子清空标志。任一分支改过格子，或无法安全省略共同根状态时，期望预览回到原完整键。分支继续按首次出现顺序保留，等价分支累加原整数概率。堡垒来源收集从每个目标一次缩为每次刷新一次，目标仍逐项检查同阵营、距离、视线和屏障，只有免疫标志变化才触发写时复制。来源死亡或形态到期时，原刷新边界仍能撤销免疫。[原有写时复制实现](../../scripts/systems/battle/core/BattleState.PreviewBacking.cs) · [防御期望回归](../../tests/battle_runtime/ai/run_equipment_defense_ai_damage_projection_regression.cs)

### 代码来源

工作目录为 `E:/game/magic`，分支 `main`、HEAD `d1049c03ab5c387157f33eae897028680fe31256`。基线冻结了 4,204 个源文件和配置输入，同时复制生产资源与 Godot 导入缓存。冻结时工作树共 494 个已修改或未跟踪条目。开工前核对了报告涉及的 13 个源码文档，均匹配采集用 portable PDB 的文档校验和。原采集 Release DLL 的 SHA-256 为 `4788142e0756564b8a16df990689be8130daae3504531a0e7e9644ab74346847`，PDB 为 `85857b2660822fee0c9e116cb024c3c1678b0ff5948dcbc889b47446cb14714b`。原采集使用默认随机源，默认 CLR 事件在 Finalizer 线程上有可见开销。下述对照单独使用无采集进程。

## 配对结果

固定种子 16811，修复前后都在第 5,813 次决策自然结束。整局缩短 292.842 秒，其中提交命令累计缩短 207.710 秒，选招累计缩短 66.074 秒。每侧各实测一局。[修复前原始结果](evidence/50x50-release-paired-fixes-2026-11-30/before.json) · [修复后原始结果](evidence/50x50-release-paired-fixes-2026-11-30/after.json)

| 指标 | 修复前 | 修复后 | 下降 |
| --- | ---: | ---: | ---: |
| 整局墙钟 | 771.575 s | 478.733 s | 37.95% |
| 选招累计 | 368.743 s | 302.669 s | 17.92% |
| 选招 P95 | 147.660 ms | 126.307 ms | 14.46% |
| 选招最大值 | 33.437620 s | 7.952505 s | 76.22% |
| 提交累计 | 346.774 s | 139.065 s | 59.90% |
| 提交 P95 | 116.719 ms | 46.161 ms | 60.45% |
| 提交最大值 | 973.193 ms | 296.038 ms | 69.58% |
| 战斗主线程累计分配 | 172.436 GiB | 142.208 GiB | 17.53% |

选招和提交各有 5,813 个计时样本。技能预览两侧均调用 42,238 次，累计 215.458 → 151.715 秒。主线程分配原值为 185,151,252,840 → 152,694,771,512 B。Gen0 / Gen1 / Gen2 的收集增量为 11,149 / 4,873 / 122 → 9,201 / 4,875 / 114。启动器存续时间为 777.060 → 484.271 秒，两侧进程退出码均为 0，生命周期 `effective=0`、`failures=0`。

两侧均为 `battle_ended`、敌方获胜，敌方存活 29、阵亡 31、实际承伤 9,049，玩家存活 0、阵亡 60、实际承伤 12,519。常规决策 3,368、复杂决策 2,445，终局 4,695 TU、9,160 次迭代、939 次时间线推进。22 个中间战况检查点逐条相同，终局指标、移动计数和决策探针的调用计数也一致。两侧均为 `trace_balanced=true`、`trace_truncated=false`。[身份、退出状态和检查点校验记录](evidence/50x50-release-paired-fixes-2026-11-30/verification.json)

| 实测程序集 | MVID | DLL SHA-256 |
| --- | --- | --- |
| 修复前 Release | `1885c003-bda0-46d9-b071-e4007fbb1070` | `63563b781f17ff373b4879b8065a26f9a9781bc0076b95c0f521df3decbc4713` |
| 修复后 Release | `a53962ca-b346-4528-addb-000c75e8b339` | `20dbb48c18b678b2b1af93c0a9ddab3b6e8a658bd2bedb1cfa2c6a65748c225a` |

两侧隔离副本的完整 Release 编译均退出 0，出现相同的两项警告。CS8034 表示临时目录内的架构分析器未能加载，CS0649 对应关闭借用诊断后保持默认值的 `_rootWriteEpoch`。修复版随后关闭共享编译器重新完整构建，退出 0，三份产物均与实测时逐字节一致。校验记录包含 PDB 和 runtimeconfig 哈希、冻结输入摘要、逐文件变更摘要及 19 项运行结果。[构建与验证记录](evidence/50x50-release-paired-fixes-2026-11-30/verification.json)

## 行为验证

当前工作树的 `dotnet build magic.csproj -c Debug -p:UseSharedCompilation=false` 和离线内容校验 CLI 构建均退出 0，均为 0 警告、0 错误。随后用官方 Godot 4.6.2 Mono 在该工作树逐项执行专项 runner，参数为 `--jobs 1 --fail-on-output-error --lifecycle-correctness`。19 项全部退出 0，每个进程的 shutdown report 都是 `effective=0`、`failures=0`、`barrier_skipped=False`，外层检查无退出后致命标记。

| 覆盖范围 | 项数 | 核对内容 |
| --- | ---: | --- |
| 视线、隐匿与移动 | 5 | 临时墙生效与到期、地形、观察者飞行、直接改坐标与体型、移动提交、同阵营后序观察者发现隐藏目标并分享标签。[几何专项](../../tests/battle_runtime/runtime/run_observation_target_line_cache_regression.cs) · [隐匿与位置回执](../../tests/battle_runtime/runtime/run_battle_concealment_regression.cs) |
| 防御分支与根命令 | 5 | 顺序豁免、有限重掷、合并概率、分支上限、原盘隔离、堡垒来源死亡与精确到期、职业死亡序列及致死拦截。[防御期望预览](../../tests/battle_runtime/ai/run_equipment_defense_ai_damage_projection_regression.cs) · [写时复制分支](../../tests/battle_runtime/rules/run_battle_state_cow_preview_regression.cs) |
| 猎取和特性筛选 | 3 | 猎取、捕获及状态派生绑定的特性门槛。[猎取运行时](../../tests/battle_runtime/runtime/run_equipment_hunt_regression.cs) · [捕获契约](../../tests/battle_runtime/rules/run_hunt_capture_v3_regression.cs) |
| 减伤光环及装备对账 | 6 | 减伤、移动光环、空间、时序、治疗和光环移动。[减伤光环](../../tests/battle_runtime/runtime/run_equipment_mitigation_aura_regression.cs) · [空间对账](../../tests/battle_runtime/runtime/run_equipment_spatial_runtime_regression.cs) |

## 无采集 Release 对照条件

两侧在同一隔离副本运行同一版本的 50×50 夹具和生产内容。修复侧在冻结输入上替换本次 18 个运行时文件和 2 个专项测试文件。每侧通过 `dotnet build magic.csproj -c Release` 构建，在副本的 Debug 加载目录部署并核验 Release DLL、portable PDB 和 runtimeconfig，最终恢复该目录的原始三文件。原工作树的采集用 Release DLL 和 PDB 留在原位。

每侧各用一个新的官方无头进程，.NET 8.0.34、x64、32 个逻辑处理器，夹具版本 3，72 个常规单位和 48 个复杂单位。进程模块清单显示修复侧加载了宿主的 `GodotSharp/Api/Debug/GodotSharp.dll`。两侧均开启夹具内建的决策和距离带探针，关闭突变、借用、复制诊断以及僵局日志，启用严格生命周期检查。整局计时和主线程分配分别取 `runs_meta[].elapsed_seconds` 和 `total_allocated_bytes`，提交计时取 `advance:issue_ai_command`。GC 取该局进程各代收集计数增量。

配对使用正整数种子 16811。夹具在每次运行开头同时重置 `GD.Seed` 与 `TrueRandomSeedService`。两侧均为零热身、一场实测，决策与迭代上限为 `Int32.MaxValue`，每 256 次决策记录公开的阵营战况。相同参数可通过以下入口重放。[基准代码](../../tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs#L139)

```powershell
$env:AI_LARGE_BENCH_FIXED_SEED = '16811'
$env:AI_LARGE_BENCH_WARMUP_AI_TURNS = '0'
$env:AI_LARGE_BENCH_MEASURED_RUNS = '1'
$env:AI_LARGE_BENCH_MAX_AI_TURNS = '2147483647'
$env:AI_LARGE_BENCH_MAX_ITERATIONS = '0'
$env:AI_LARGE_BENCH_PROGRESS_EVERY = '256'
$env:AI_LARGE_BENCH_TOP_HOTSPOTS = '25'
$env:AI_LARGE_BENCH_MUTATION_GUARD_ENABLED = '0'
$env:AI_LARGE_BENCH_MUTATION_GUARD_ABORT_PROCESS = '0'
$env:MAGIC_LIFECYCLE_STRICT = '1'
$env:MAGIC_LIFECYCLE_TRACE = '1'
$env:AI_LARGE_BENCH_OUTPUT_FILE = Join-Path $env:TEMP ('magic-50x50-' + [guid]::NewGuid() + '.json')
godot_console --headless --path . --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs
```
