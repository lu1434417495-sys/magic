# 复杂回合制战棋 AI 模块架构与代码优化分步执行 Task 清单（v2.1）

> **文档状态**：根据 [v2.1 规范](./battle_ai_architecture_optimization_spec_v2_1.md)形成的任务分解。Phase 0 与 Phase 1 的 `T0.1`–`T0.4`、`T1.1`–`T1.5` 已有代码落地，`T1.6` 已验收但未达标，Phase 2–4 尚未启动。逐卡状态见下文“实施状态”；任务卡正文保留原设计与验收目标。
> **方案日期**：`2026-11-24`；**进展核对**：`2026-11-30`
> **适用对象**：人类工程师与多 Agent 协作开发（每张卡片按 `1`–`3` 天可独立验证交付粒度拆解，满足单路径单写者、零跨层违例）
> **全局红线**：
> 1. 所有 C# 代码严守 `.NET 8` 零 `unsafe`（[magic.csproj](../../../magic.csproj) 未启用 `AllowUnsafeBlocks`）与 [Magic.ArchitectureAnalyzers](../../../tools/architecture/Magic.ArchitectureAnalyzers/Magic.ArchitectureAnalyzers.csproj) **0 豁免**分层门禁（[layer_rules.json](../../../tools/architecture/layer_rules.json)、[layer_baseline.json](../../../tools/architecture/layer_baseline.json)）；
> 2. 离线纯 CLR 校验链（[Magic.ContentJsonValidation.Cli.csproj](../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj)，`TreatWarningsAsErrors=true`）不得引入 Godot 依赖或仅挂载在 `magic.csproj` 的代码生成器依赖；
> 3. **构建与 Godot 进程必须串行**（共享本工作区程序集输出），修改 C# 后先 `dotnet build` 再跑 `godot --headless --script ...`；
> 4. Text-Only Git（严禁 `.nupkg`、二进制或临时基准图入库）；不做静默双 Schema 旧兼容层。

---

## 实施状态（2026-11-30 核对）

依据 HEAD `d1049c03` 加未提交改动的工作树源码、[开发会话纪要](../../operations/session_log.md)和规范的[实施进展](./battle_ai_architecture_optimization_spec_v2_1.md#〇实施进展2026-11-30-核对)核对。“已落地”表示主体代码和关键符号存在；除特别注明外，各卡 DoD 未逐条复核。

| Task | 状态 | 依据与缺口 |
| :--- | :--- | :--- |
| `T0.1` | 已落地 | [`ai_baseline.json`](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json) 于 `2026-11-24 22:40` 重采（`82795afe`）；[50×50 压测](../../../tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs)已入库，夹具现为版本 3 |
| `T0.2` | 已落地 | `ClearRuntimeBindings` 与 `ClearCatalogBindings` 分开，目录按 revision 缓存；`BattleSkillAvailabilityView` 已接入 |
| `T0.3` | 部分核对 | 零隐匿时跳过 `CreateObservedPreviewState`，`BattleState` 支持共享只读 `_runtimeEdgeFaces`；预览停建 `cell_columns` 未单独核对 |
| `T0.4` | 已完成 | 已核对源码：AI 无活体 `SetOccupantsTyped`；`BattleAiObservationScope` 已删除，回合末朝向使用 `SanitizedBattleView`；`ThreatProfileCacheKey` 含防守者 ID |
| `T0.5` | 未见记录 | 没有独立的 Phase 0 对比封板报告；11-28 的 Phase 1 验收直接对比入库基线 |
| `T1.1` | 已落地 | `BattleState.PreviewBacking` 写时复制、借用诊断开关 `MAGIC_PREVIEW_BORROW_DIAGNOSTICS`、ReadView 读口 |
| `T1.2` | 已落地 | `SanitizedBattleView`、`IBattleAiPreviewPort`、`scripts/systems/battle/ai/_sanitized_bridge/` |
| `T1.4` | 已落地 | `TerrainTopologyRevision`、`OccupancyRevision`、`DynamicBitPlane` |
| `T1.5` | 已落地 | `MacroNavigationField`、`ActorNavigationGrid` 和有界跨回合 A*（生产距离带上限 384 节点）；清退 6 处野生 BFS 未逐处核对 |
| `T1.3` | 已完成 | 已核对：`MAGICARCH004`（`AiSanitizedViewAnalyzer`，Error，默认启用）生效，`battle/ai/` 白名单外引用 `BattleState` / `BattleDetachedPreviewState` 为 0 处 |
| `T1.6` | **未通过** | [Phase 1 验收](../../reviews/2026-11-28-battle-ai-phase1-acceptance.md)：6v40 `decision_wall` 12.005 ms（目标 `< 0.6 ms`），分配 +51.38%（目标 −90%），50×50 正式采样超时；完整 routine 1,028/1,047 通过 |
| `T2.1`–`T2.5` | 未启动 | Gate D1 未决；源码中无 `CanonicalOrderKey`、`[InlineArray(13)]`、Milli-TEU |
| `T3.1`–`T3.6` | 未启动 | 源码中无 `ITacticalOracle`、`EmpowermentExpansionStage` |
| `T4.1`–`T4.3` | 未启动 | Gate D2 未决 |

**T1.6 之后的进展**：11-29 的性能专项（[P1](../../reviews/2026-11-29-battle-ai-p1-threat-budget-performance.md)、[P3](../../reviews/2026-11-29-battle-ai-p3-decision-preview-performance.md)、[P2](../../reviews/2026-11-29-battle-ai-p2-preview-performance.md)）将 6v40 `decision_wall` 降至 6.522 ms，选招均值降至 6.053 ms、1.361 MB/决策，仍远高于 Phase 1 目标；P3 记录剩余耗时以技能预览和选择阶段为主。50×50 寻路与 Macro 命中率尚无合格实测。

**下一步**：
1. 继续 `T1.6`：重新采集 6v40 与 50×50 的绝对指标，决定是否继续压降或重新标定 Phase 1 目标；
2. 启动 Phase 2 前，按 11-30 落地的接敌、撤退和[候选动作比较顺序](../../design/battle/balance_simulation.md#候选动作比较顺序)重新核对 `T2.1`–`T2.2` 的排序与门禁设计，并拍板 Gate D1。

---

## 一、执行总览与依赖拓扑

### 1.1 全阶段 25 张 Task 总表

| Task ID | 阶段 | 标题 | 前置依赖 | 并行组 | 独立合入边界 | 阻塞门禁 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`T0.1`** | Phase 0 | 刷新 AI 性能基线与新建 50×50 / 120 实体压测夹具 | 无 | `G0-A` | 独立 PR 可合主干 | 无 |
| **`T0.2`** | Phase 0 | 修复 L0 目录每决策误清与激活级共享 `BattleSkillAvailabilityView` | 无 | `G0-B` | 独立 PR 可合主干 | 无 |
| **`T0.3`** | Phase 0 | 停建预览格柱、共享只读边缓存与零隐匿免整图克隆 | 无 | `G0-C` | 独立 PR 可合主干 | 无 |
| **`T0.4`** | Phase 0 | 修复 3 处活跃安全缺陷（活体写占位、3 处隐匿泄露、3 处威胁串味） | 无 | `G0-D` | 独立 PR 可合主干 | 无 |
| **`T0.5`** | Phase 0 | Phase 0 快赢对比验收与新基线封板 | `T0.1`–`T0.4` | 串行收口 | 独立 PR 可合主干 | 无 |
| **`T1.1`** | Phase 1 | `BattleState` 根底层 CoW、借用纪元诊断与热读 ReadView 迁移 | `T0.5` | 串行基石 | 独立 PR 可合主干 | 无 |
| **`T1.2`** | Phase 1 | 入口唯一 `SanitizedBattleView`、白名单桥接与 `IBattleAiPreviewPort` | `T1.1` | `G1-A` | 独立 PR 可合主干 | 无 |
| **`T1.4`** | Phase 1 | 拆分双 Revision（地形拓扑/占位）与 `DynamicBitPlane` + L3 池化原语 | `T1.1` | `G1-B` | 独立 PR 可合主干 | 无 |
| **`T1.5`** | Phase 1 | 5 档体型双步耗表分别滑窗预烘焙、快慢双层寻路与清退 6 处野生 BFS（含 5 寻路 AI 文件脱敏迁移） | `T1.2`, `T1.4` | 串行汇聚 | 独立 PR 可合主干 | 无 |
| **`T1.3`** | Phase 1 | 清扫剩余 ~35 个 AI 文件直访 `BattleState` 并当期启用 `MAGICARCH004` Roslyn 守卫 | `T1.5` | 串行锁死 | 独立 PR 可合主干 | 无 |
| **`T1.6`** | Phase 1 | Phase 1 分流回归验证（性能等价 vs 行为修复）与 SLA 达标验收 | `T1.3` | 串行收口 | 独立 PR 可合主干 | 无 |
| **`T2.1`** | Phase 2 | `[InlineArray(13)]` 双载体、13 维 `content_definition` 与 `CanonicalOrderKey` | `T1.6` | 特性分支起手 | **Phase 2 原子分支内部提交** | **Gate D1** |
| **`T2.2`** | Phase 2 | 双尺度 Milli-TEU 估值消费层（对接联合引擎 + 补全 12+ 非 HP 机制） | `T2.1` | `G2-A` | **Phase 2 原子分支内部提交** | **Gate D1** |
| **`T2.3`** | Phase 2 | 严格 Schema、离线 CLI 5 链接文件、17 份 JSON 与哨兵/连续调制迁移 | `T2.1` | `G2-B` | **Phase 2 原子分支内部提交** | **Gate D1** |
| **`T2.4`** | Phase 2 | BattleSim 覆盖/调参目录、Python Tuner 16 脚本与生成门禁重标定 | `T2.3` | `G2-B` | **Phase 2 原子分支内部提交** | **Gate D1** |
| **`T2.5`** | Phase 2 | Phase 2 全栈联调、22+ 强耦合与 34 FSM 测试迁移及原子 PR 合入 | `T2.2`, `T2.4` | 串行收口 | **整支 Phase 2 单次原子 PR 合主干** | **Gate D1** |
| **`T3.1`** | Phase 3 | 两级分层四算子 `ITacticalOracle` 与完备 `IncomingThreatKey`（护栏 #3） | `T2.5` | `G3-A` | 独立 PR 可合主干 | 无 |
| **`T3.2`** | Phase 3 | 健全空间/组合搜索漏斗与统一 `EmpowermentExpansionStage`（护栏 #4） | `T2.5` | `G3-B` | 独立 PR 可合主干 | 无 |
| **`T3.3`** | Phase 3 | 双语义动态路径风险与合法三类有预算 `D=2` 联合规划（护栏 #1/#2） | `T3.1`, `T3.2` | 串行汇聚 | 独立 PR 可合主干 | 无 |
| **`T3.4`** | Phase 3 | 完整硬契约控制层与 10–12 类正交战术拓扑生成器收敛 | `T3.3`, `T3.5` | 串行汇聚 | 独立 PR 可合主干 | 无 |
| **`T3.5`** | Phase 3 | 剥离黑板 4 玩法标志 + 阵营级 `IBattleStateComponent` 协同 + L2 热力图 | `T2.5` | `G3-C` | 独立 PR 可合主干 | 无 |
| **`T3.6`** | Phase 3 | Phase 3 2500 格 / 120 实体全机制压测与 4 条硬算力护栏 SLA 验收 | `T3.4` | 串行收口 | 独立 PR 可合主干 | 无 |
| **`T4.1`** | Phase 4 | 剩余核心非组件子态收敛至 `IBattleStateComponent<TSnapshot>` | `T3.6` | 串行基石 | 独立 PR 可合主干 | **Gate D2** |
| **`T4.2`** | Phase 4 | 确定性落盘代码生成（`*.Generated.cs` + `--check`）与漏标编译守卫 | `T4.1` | 串行构建 | 独立 PR 可合主干 | **Gate D2** |
| **`T4.3`** | Phase 4 | 手工镜像样板裁撤、净删达标核验与全量 Routine + Lifecycle 终验 | `T4.2` | 串行收口 | 独立 PR 可合主干 | **Gate D2** |

> **并行路径互斥说明**：同阶段以不同字母泳道区分可并行开发（如 `G0-A` / `G0-B` / `G0-C` / `G0-D`；`G1-A` 与 `G1-B`；`G2-A` 与 `G2-B`；`G3-A` / `G3-B` / `G3-C`），同一泳道字母内为串行链。跨泳道卡片已按精确文件路径完全错开写权，可安全并行编写（本地构建与 Godot 验证按全局红线串行执行）。

### 1.2 依赖拓扑图（DAG）

```mermaid
flowchart TD
    subgraph P0["Phase 0: 止血、快赢与新基线 (立即可启)"]
        T0_1["T0.1 刷新基线与50x50压测夹具"]
        T0_2["T0.2 修L0目录误清与共享Availability"]
        T0_3["T0.3 停建预览格柱与零隐匿免克隆"]
        T0_4["T0.4 修活体占位写、隐匿泄露与串味"]
        T0_5["T0.5 Phase 0对比验收与基线封板"]
        T0_1 --> T0_5
        T0_2 --> T0_5
        T0_3 --> T0_5
        T0_4 --> T0_5
    end

    subgraph P1["Phase 1: CoW + 脱敏守卫 + 双层寻路底座 (无需等待Gate)"]
        T1_1["T1.1 BattleState根底层CoW与热读ReadView"]
        T1_2["T1.2 SanitizedBattleView与跨域窄端口"]
        T1_4["T1.4 双Revision与DynamicBitPlane/L3池"]
        T1_5["T1.5 双步耗分别滑窗与双层寻路/清6处BFS"]
        T1_3["T1.3 清扫剩余AI直访BattleState并启用Roslyn守卫"]
        T1_6["T1.6 分流回归验证与Phase 1 SLA验收"]
        T1_1 --> T1_2
        T1_1 --> T1_4
        T1_2 --> T1_5
        T1_4 --> T1_5
        T1_5 --> T1_3
        T1_3 --> T1_6
    end

    GD1{"Gate D1: 确认是否保留Boss离散Phase字段"}

    subgraph P2["Phase 2: 单次原子内容契约切换 (同分支开发、T2.5统一合入)"]
        T2_1["T2.1 InlineArray13 + 13维定义 + CanonicalOrderKey"]
        T2_2["T2.2 双尺度Milli-TEU消费层与12+非HP机制"]
        T2_3["T2.3 严格Schema/CLI/17 JSON/哨兵与连续调制"]
        T2_4["T2.4 BattleSim/Tuner16脚本/生成门禁重标定"]
        T2_5["T2.5 全栈联调与测试迁移(单次原子PR)"]
        T2_1 --> T2_2
        T2_1 --> T2_3
        T2_3 --> T2_4
        T2_2 --> T2_5
        T2_4 --> T2_5
    end

    subgraph P3["Phase 3: 分层Oracle + 健全搜索/D=2 + 硬契约与阵营协同"]
        T3_1["T3.1 两级ITacticalOracle与完备键(护栏#3)"]
        T3_2["T3.2 健全搜索漏斗与统一强化门禁(护栏#4)"]
        T3_5["T3.5 剥离黑板标志+阵营组件协同+L2热力图"]
        T3_3["T3.3 动态路径风险与有预算D=2规划(护栏#1/#2)"]
        T3_4["T3.4 完整硬契约层与10-12类生成器收敛"]
        T3_6["T3.6 2500格/120实体全机制压测与SLA验收"]
        T3_1 --> T3_3
        T3_2 --> T3_3
        T3_3 --> T3_4
        T3_5 --> T3_4
        T3_4 --> T3_6
    end

    GD2{"Gate D2: 确认MutationExact畸形哨兵选项A/B"}

    subgraph P4["Phase 4: P8组件化收尾与确定性落盘代码生成"]
        T4_1["T4.1 剩余核心子态收敛至IBattleStateComponent"]
        T4_2["T4.2 落盘*.Generated.cs生成器与漏标守卫"]
        T4_3["T4.3 裁撤旧手工镜像与全量Routine/Lifecycle终验"]
        T4_1 --> T4_2
        T4_2 --> T4_3
    end

    T0_5 --> T1_1
    T1_6 --> GD1
    GD1 --> T2_1
    T2_5 --> T3_1
    T2_5 --> T3_2
    T2_5 --> T3_5
    T3_6 --> GD2
    GD2 --> T4_1
```

---

## 二、Decision Gates（产品/架构拍板门禁）

> **立即可动原则**：**Phase 0（`T0.1`–`T0.5`）与 Phase 1（`T1.1`–`T1.6`）合计 11 张卡片均为零 Schema 变更、纯正确性与底座性能优化，完全无需等待任何产品裁决即可立即启动。**

| 门禁 ID | 触发节点 | 需用户拍板的事项 | 可选方案与影响 | 默认推荐 |
| :--- | :--- | :--- | :--- | :--- |
| **Gate D1** | Phase 2（`T2.1` 启动前） | `enemy_ai_brains.schema.json` 是否保留轻量**可选 Boss 离散 Phase 开关**字段 | **选项 A**：在单次原子 Schema 切换中同步预留不可逆 Boss 离散 Phase 字段（支撑未来 HP 阈值切阶段/解锁新技能集）；<br>**选项 B**：本期彻底移除状态切换字段，仅保留连续态势调制（未来需 Boss 阶段时再做一次 Schema 升级）。 | **选项 A**（避免未来二次 Schema 旗帜日切换） |
| **Gate D2** | Phase 4（`T4.1` 启动前） | `MutationExact` 中 12+ 类 `<missing-*-owner>` 畸形诊断哨兵契约（[BattleAiMutationSnapshots.cs](../../../scripts/systems/battle/ai/BattleAiMutationSnapshots.cs)、5,630 行 [run_battle_ai_mutation_guard_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs)）的保留策略 | **选项 A**：完整保留畸形哨兵诊断契约，Phase 4 务实净删目标锁定 **`2,500`–`4,000` 行**；<br>**选项 B**：明文批准降级非组件畸形哨兵为标准组件快照语义并同步更新守卫回归，以换取 **`5,000+` 行**净裁撤。 | **选项 A**（保住现有完整变异检测精度） |

---

## 三、分阶段可独立执行的 Task 卡片

### Phase 0：止血、快赢与新基线（零 Schema 变更，无阻塞）

#### `T0.1` 刷新 AI 性能基线与新建 50×50 / 120 实体压测夹具
- **① 目标与完成定义（DoD）**：
  - 在当前干净/最新工作树上重新运行 [run_battle_ai_performance_baseline.cs](../../../tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs)，替换已陈旧 4+ 个月的 `2026-07-12` 基线数据 [ai_baseline.json](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json)；
  - 新建独立 opt-in 压测脚本 `tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs`，覆盖 `50×50`（2500 格）、`120` 动态实体（含 4–6 技能高阶单位、装备能力、7 层屏障与定时地形场），可分别输出常规单位与复杂高阶单位的 `avg` / `p95` / `max` 耗时及 GC 分配统计，并严格与 routine 回归隔离。
- **② 前置依赖与并行关系**：前置无；属于并行组 `G0-A`，可与 `T0.2` / `T0.3` / `T0.4` 完全并行。
- **③ 精确可写路径边界与架构层归属**：
  - `tests` 层：[run_battle_ai_performance_baseline.cs](../../../tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs)、[ai_baseline.json](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json)、新增 `tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs`。
- **④ 关键实现要点与防踩雷约束**：
  - 遵循 `AGENTS.md` 性能回归边界：压测脚本放在 `tests/battle_runtime/benchmarks/` 保持 opt-in，严禁进入 `run_regression_suite.py` 默认 routine 套件；
  - 区分完整战斗基线与 bounded diagnostic，输出通过 `ConsoleProcessOutput` 协议，不直接调用 `GD.Print*`；
  - 禁止将任何临时捕获图或大日志写入仓库。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs
  python tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline_check.py
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs
  ```
- **⑥ 合并 / 回滚切面**：纯 `tests/battle_runtime/benchmarks/` 改动，独立 PR 合主干，回滚零业务影响。

---

#### `T0.2` 修复 L0 目录每决策误清与激活级共享 `BattleSkillAvailabilityView`
- **① 目标与完成定义（DoD）**：
  - 取消 [BattleAiContext.cs](../../../scripts/systems/battle/ai/BattleAiContext.cs) 与 [BattleAiQueryService.cs](../../../scripts/systems/battle/ai/BattleAiQueryService.cs) 在每决策末 `ClearRuntimeBindings()` 中清空 960 条不可变技能定义（`_skillDefinitionsSource`/`_skillDefinitionsById`/`_barrierProfileDefinitionsById`/`_skillRecordCache`）的误操作，跨决策复用进程级 [ContentSnapshot.cs](../../../scripts/systems/content/ContentSnapshot.cs) 借用引用（仅在 snapshot revision 变化或战斗 `DisposeRuntime()` 时解绑）；
  - 将当前散落于 AI 层的 8 处独立 `new BattleSkillAvailabilityService(...).BuildView(...)` 收敛为单次 `choose_command` 激活级共享 1 份只读 `BattleSkillAvailabilityView`。
- **② 前置依赖与并行关系**：前置无；属于并行组 `G0-B`，与 `T0.1`（`G0-A`）/ `T0.3`（`G0-C`）/ `T0.4`（`G0-D`）写路径互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleAiContext.cs](../../../scripts/systems/battle/ai/BattleAiContext.cs)、[BattleAiQueryService.cs](../../../scripts/systems/battle/ai/BattleAiQueryService.cs)、[BattleAiService.cs](../../../scripts/systems/battle/ai/BattleAiService.cs)、[BattleAiRuntimeActionPlan.cs](../../../scripts/systems/battle/ai/BattleAiRuntimeActionPlan.cs)、[BattleAiSelectedSkillScoreContext.cs](../../../scripts/systems/battle/ai/BattleAiSelectedSkillScoreContext.cs)、[BattleAiTypedActionHelper.cs](../../../scripts/systems/battle/ai/BattleAiTypedActionHelper.cs)、[BattleAiActionAssembler.cs](../../../scripts/systems/battle/ai/BattleAiActionAssembler.cs)；
  - `tests` 层：更新/新增回归覆盖 [run_battle_ai_query_service_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_query_service_regression.cs)、[run_battle_ai_decision_lifetime_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_decision_lifetime_regression.cs)。
- **④ 关键实现要点与防踩雷约束**：
  - 严守决策生命周期边界：`BattleAiDecisionResult` 返回后仍不得持有 `BattleState`、plan 或 Godot collection 别名，复用仅限于进程级不可变 `ContentSnapshot` 索引（需按 snapshot revision 校验失效，确保 `Dispose()` / rebind 彻底清引用）；
  - 不修改 `BattleAiScoreService.BattleResources.cs` / `Projection.cs`（由 `T0.4` 独占，避免写冲突；这两处改为消费 `context` 注入的只读 view 接口或在 `T0.5` 后微调）。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_decision_lifetime_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_query_service_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_runtime_action_plan_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_action_assembler_plan_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：纯 AI 上下文与查询缓存修复，零 Schema 变更，独立 PR 合主干，可单 PR 秒级回滚。

---

#### `T0.3` 停建预览格柱、共享只读边缓存与零隐匿免整图克隆
- **① 目标与完成定义（DoD）**：
  - [BattleDetachedPreviewState.cs](../../../scripts/systems/battle/rules/BattleDetachedPreviewState.cs) 构造预览态时传 `rebuildColumns: false`，废除单次预览重建 `10–18×W×H` 层格柱对象的浪费；
  - [BattleEdgeService.cs](../../../scripts/systems/battle/terrain/BattleEdgeService.cs) 改由 `surfaceCell.current_height` 直读顶层高度，且在预览态未修改临时边或地形高度时只读复用根底层的有效 `_runtimeEdgeFaces`（避免首次查边重建 `2×W×H` 边对象）；
  - [BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs) 用 [BattleObservationRules](../../../scripts/systems/battle/rules/BattleObservationRules.cs) 的决策视图作为观察边界，在场上无隐匿单位时跳过 `CreateObservedPreviewState` 整图克隆。
- **② 前置依赖与并行关系**：前置无；属于并行组 `G0-C`，与 `T0.1`（`G0-A`）/ `T0.2`（`G0-B`）/ `T0.4`（`G0-D`）写路径互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleDetachedPreviewState.cs](../../../scripts/systems/battle/rules/BattleDetachedPreviewState.cs)、[BattleEdgeService.cs](../../../scripts/systems/battle/terrain/BattleEdgeService.cs)；
  - `battle_runtime_isolated` 层：[BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs)；
  - `tests` 层：新增先红后绿用例覆盖预览停建格柱与零隐匿跳过克隆，回归验证 [run_battle_edge_face_service_regression.cs](../../../tests/battle_runtime/terrain/run_battle_edge_face_service_regression.cs)、[run_battle_board_regression.cs](../../../tests/battle_runtime/rendering/run_battle_board_regression.cs)。
- **④ 关键实现要点与防踩雷约束**：
  - **绝不破坏活体棋盘 `cell_columns` 契约**（[run_battle_board_regression.cs](../../../tests/battle_runtime/rendering/run_battle_board_regression.cs) 校验活体棋盘），停建仅作用于 detached 预览态；
  - 预览态一旦写入临时边或改变高度，必须立刻标记本预览边缓存脏并私有化重建，严禁向根底层只读 `_runtimeEdgeFaces` 写入。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/terrain/run_battle_edge_face_service_regression.cs
  godot --headless --script tests/battle_runtime/terrain/run_battle_cell_state_owner_api_regression.cs
  godot --headless --script tests/battle_runtime/rendering/run_battle_board_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_concealment_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，零 Schema 变更，为 `T1.1` CoW 扫清最大格柱/边克隆障碍。

---

#### `T0.4` 修复 3 处活跃安全缺陷（活体写占位、3 处隐匿泄露、3 处威胁缓存串味）
- **① 目标与完成定义（DoD）**：
  - **红线 1 止血**：消除 [BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs) 掩护评估中对活体 `BattleState` 调用 `SetOccupantsTyped(..., mark_revision: false)` 再 `finally` 恢复的就地写行为，改为纯只读占位模拟或 detached 查询；
  - **隐匿信息泄露止血（3 处）**：修复 [BattleAiScoreService.Projection.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Projection.cs) `GetHostileThreatUnitsForActor` 将未观测隐匿敌军写入 `_hostileUnitsByActorFactionCache` 的缓存污染；修复 [BattleRuntimeModule.Facing.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Facing.cs) 与 [BattleFacingRules.cs](../../../scripts/systems/battle/rules/BattleFacingRules.cs) 回合末 AI 自动朝向直读活体 `_state` 导致面向隐匿敌军转身的问题；同步修复相位寻路读活体占用泄露；
  - **威胁缓存跨单位抗性串味止血（3 处）**：为 `_threatProfileCache` 引入防御者维度键（临时键含 `(threatUnitId, defenderUnitId)`），消除 `PositionSwap`、[BattleAiScoreService.EquipmentDefense.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.EquipmentDefense.cs)（`CoverInterception`）与 [BattleAiScoreService.BattleResources.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.BattleResources.cs) 误用施法者抗性评估受保护友军/敌方换位目标的串味。
- **② 前置依赖与并行关系**：前置无；属于并行组 `G0-D`，与 `T0.1`（`G0-A`）/ `T0.2`（`G0-B`）/ `T0.3`（`G0-C`）写路径互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs)、[BattleAiScoreService.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.cs)、[BattleAiScoreService.Projection.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Projection.cs)、[BattleAiScoreService.EquipmentDefense.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.EquipmentDefense.cs)、[BattleAiScoreService.BattleResources.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.BattleResources.cs)、[BattleFacingRules.cs](../../../scripts/systems/battle/rules/BattleFacingRules.cs)、[BattleMovementQueryService.Spatial.cs](../../../scripts/systems/battle/runtime/queries/BattleMovementQueryService.Spatial.cs)；
  - `composition` 层：[BattleRuntimeModule.Facing.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Facing.cs)；
  - `tests` 层：新增先红后绿回归（覆盖活体零写、AI 朝向不泄露隐匿敌人、换位与装备掩护抗性隔离）。
- **④ 关键实现要点与防踩雷约束**：
  - `BattleAiMutationGuard` 在 `FullSnapshotDiagnostic` 模式下对掩护评估场景必须 100% 零差异通过；
  - 修复 `BattleFacingRules.ChooseDefensiveFacing` 时注意保持玩家手动/常规朝向语义不变，仅按观察者过滤不可见敌军。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_facing_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_concealment_regression.cs
  godot --headless --script tests/battle_runtime/skills/run_mage_dimension_swap_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_equipment_defense_ai_damage_projection_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_equipment_battle_resource_ai_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：纯正确性与安全隔离修复，独立 PR 合主干。

---

#### `T0.5` Phase 0 快赢对比验收与新基线封板
- **① 目标与完成定义（DoD）**：
  - 合入 `T0.1`–`T0.4` 后，复跑 `280 格 6v40` 与 `50×50 / 120 实体` 两套压测夹具，量化记录目录重装（目标消除 `~16%` 总战时）与预览克隆耗时下降幅度，并作为 Phase 1 对比基线封板；
  - 完成 AI 全域常规回归验证无退化。
- **② 前置依赖与并行关系**：前置 `T0.1`、`T0.2`、`T0.3`、`T0.4`；Phase 0 串行收口。
- **③ 精确可写路径边界与架构层归属**：
  - `tests` 层：[ai_baseline.json](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json)（更新为 Phase 0 后基线，或记录对比摘要到本提案阶段报告）。
- **④ 关键实现要点与防踩雷约束**：必须确保 `T0.4` 修复的 3 类活跃安全回归全部先红后绿且在常规套件中纳入自动化执行。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  python tests/run_regression_suite.py --pattern tests/battle_runtime/ai
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs
  ```
- **⑥ 合并 / 回滚切面**：Phase 0 里程碑封板点，为 Phase 1 提供干净对比基线。

---

### Phase 1：CoW + 强制脱敏 + 双层寻路底座（同期上 Roslyn 守卫，零 Schema 变更）

#### `T1.1` `BattleState` 根底层 CoW、借用纪元诊断与热读 ReadView 迁移
- **① 目标与完成定义（DoD）**：
  - 按 [detached_preview_copy_on_write_plan.md](./detached_preview_copy_on_write_plan.md) 在 `public partial class BattleState`（[BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs)）落地可空 `_previewBacking` 根底层分类（真实活体态为 `null`、全量副本与嵌套预览自动 `Fork`）、删除墓碑 + 覆盖层完整逻辑查询合同（`GetUnitIdsTyped`/`ContainsUnit`/`UnitCount`/`CellCount`/`UnitIndex`/`CellIndex`）、所有权安全清理、8 个 `IBattleStateComponent` 与 10+ 非组件可变子态（屏障/临时边/目标标记/背包等）的 `Get*ForWrite` 入口，以及 Debug 默认开启的 `MAGIC_PREVIEW_BORROW_DIAGNOSTICS` 借用纪元守卫；
  - 保留遗留可变入口（`GetUnit`/`GetCell`/`Units`/`Cells`）在预览模式下的保守私有化不变量，并将高频只读热路径（光环收集、网格查询、屏障边界、观察与 LOS）迁至动态解析只读视图（[BattleStateReadView.cs](../../../scripts/systems/battle/core/BattleStateReadView.cs)），消除普通伤害/技能预览的全场深拷贝。
- **② 前置依赖与并行关系**：前置 `T0.5`；Phase 1 串行基石（独占 `BattleState*.cs` 写权，杜绝与 `T1.4` 冲突）。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：[BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs)（及新增 `BattleState.PreviewBacking.cs` partial）、[BattleStateReadView.cs](../../../scripts/systems/battle/core/BattleStateReadView.cs)；
  - `domain_runtime` 层：[BattleDetachedPreviewState.cs](../../../scripts/systems/battle/rules/BattleDetachedPreviewState.cs)、[BattleDamagePreviewResult.cs](../../../scripts/systems/battle/rules/BattleDamagePreviewResult.cs)、[BattleDamageResolver.Mitigation.cs](../../../scripts/systems/battle/rules/BattleDamageResolver.Mitigation.cs)、[BattleBarrierBoundaryRules.cs](../../../scripts/systems/battle/rules/BattleBarrierBoundaryRules.cs)、[BattleObservationRules.cs](../../../scripts/systems/battle/rules/BattleObservationRules.cs)、[BattleSkillLineOfSightRules.cs](../../../scripts/systems/battle/rules/BattleSkillLineOfSightRules.cs)、[BattleGridService.cs](../../../scripts/systems/battle/terrain/BattleGridService.cs)；
  - `battle_runtime_isolated` 层：[BattleEquipmentAttackModifierResolver.cs](../../../scripts/systems/battle/runtime/equipment/BattleEquipmentAttackModifierResolver.cs)；
  - `tests` 层：新增 CoW 隔离/借用纪元/Fork 独立性/预览后改活体不影响结果回归。
- **④ 关键实现要点与防踩雷约束**：
  - 严格采用非 nullable `public partial class BattleState`（无 `?` 触发 `CS8632`），零 `unsafe`；
  - `BattleAiMutationSnapshots` 对真实活体根必须直读根自身容器，绝不经过合并视图，避免掩盖对根的误写；
  - 严禁跨层 `partial`（`MAGICARCH002`），全部 `BattleState` partial 留在 `scripts/systems/battle/core/`（`domain_state`）。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_preview_ai_unified_expected_outcome_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_phoenix_rebirth_body_cloak_behavior_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_barrier_store_typed_regression.cs
  godot --headless --script tests/battle_runtime/terrain/run_ground_field_lifecycle_payment_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：CoW 核心机制单 PR 合入主干，所有测试通过且 Debug 借用纪元 0 告警。

---

#### `T1.2` 入口唯一 `SanitizedBattleView`、白名单桥接与 `IBattleAiPreviewPort`
- **① 目标与完成定义（DoD）**：
  - 在 `domain_state`（`scripts/systems/battle/runtime/contracts/`）定义 `readonly struct SanitizedBattleView` 与跨域窄端口 `IBattleAiPreviewPort`（彻底规避 `domain_runtime -> battle_runtime_isolated` 禁令）；
  - 在 `composition` 入口（[BattleRuntimeModule.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.cs) / [BattleRuntimeServices.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeServices.cs) / [BattleAiDecisionBindingBridgeService.cs](../../../scripts/systems/battle/runtime/bridges/BattleAiDecisionBindingBridgeService.cs)）进入 AI 决策前一次性构造唯一 `SanitizedBattleView`（无隐匿单位时零拷贝包装活体只读视图），同步注入 `AiQuery`、`AiMovementQuery`、`AiScoreContextAdapter`、`IBattleAiPreviewPort` 与回合末 `ChooseDefensiveFacing`，**彻底删除 `BattleAiObservationScope` 中途切态**；
  - 在 `scripts/systems/battle/ai/_sanitized_bridge/` 建立约 300–500 行极薄白名单适配层，对外仅收 `SanitizedBattleView` / CoW 分支句柄，内部复用 `T1.1` 已迁至 ReadView 的热读规则接口。
- **② 前置依赖与并行关系**：前置 `T1.1`；属于并行组 `G1-A`，与 `T1.4`（`G1-B`）写路径完全互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：新增 `scripts/systems/battle/runtime/contracts/SanitizedBattleView.cs`、`IBattleAiPreviewPort.cs`；
  - `composition` 层：[BattleRuntimeModule.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.cs)、[BattleRuntimeModule.Facing.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Facing.cs)、[BattleRuntimeServices.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeServices.cs)、[BattleAiDecisionBindingBridgeService.cs](../../../scripts/systems/battle/runtime/bridges/BattleAiDecisionBindingBridgeService.cs)；
  - `battle_runtime_isolated` 层：[BattleAiDecisionBindingService.cs](../../../scripts/systems/battle/runtime/ai/BattleAiDecisionBindingService.cs)、[IBattleAiDecisionBindingRuntimePort.cs](../../../scripts/systems/battle/runtime/ai/IBattleAiDecisionBindingRuntimePort.cs)；
  - `domain_runtime` 层：新增 `scripts/systems/battle/ai/_sanitized_bridge/*.cs`；更新 [BattleAiService.cs](../../../scripts/systems/battle/ai/BattleAiService.cs)、[BattleAiContext.cs](../../../scripts/systems/battle/ai/BattleAiContext.cs)、[BattleAiQueryService.cs](../../../scripts/systems/battle/ai/BattleAiQueryService.cs)、[BattleAiScoreContextAdapter.cs](../../../scripts/systems/battle/ai/BattleAiScoreContextAdapter.cs)，移除 `BattleAiObservationScope` 中途切态。
- **④ 关键实现要点与防踩雷约束**：
  - `SanitizedBattleView` 不向 `battle/ai/**` 暴露任何公开解包 `BattleState` 属性（仅 `internal` 供白名单桥接访问），否则 `T1.3` Roslyn 守卫将失去约束力；
  - 严守 [layer_rules.json](../../../tools/architecture/layer_rules.json)：`battle/ai/**`（`domain_runtime`）只引用 `runtime/contracts/`（`domain_state`），不引用 `runtime/preview/` 或 `runtime/movement/`。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_score_context_adapter_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_decision_lifetime_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_concealment_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_observation_senses_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_facing_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，合入后与 `T1.4` 汇聚进入 `T1.5`，再由 `T1.3` 全量启用编译期守卫。

---

#### `T1.4` 拆分双 Revision（地形拓扑/占位）与 `DynamicBitPlane` + L3 池化原语
- **① 目标与完成定义（DoD）**：
  - 将 [BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs) 与 [BattleGridService.cs](../../../scripts/systems/battle/terrain/BattleGridService.cs) 中的 `MovementGeometryRevision` 拆分为 **`TerrainTopologyRevision`**（仅 `SetBaseTerrain` / `SetHeightOffset` / `ApplyHeightDelta` / `PutTemporaryEdgeFeature` / 临时边到期或来源死亡清理时递增）与 **`OccupancyRevision`**（单位移动/生成/移除时递增），确保普通单位移动不再触发地形拓扑失效；
  - 落地纯托管 `.NET 8` 零 `unsafe` 原语：`DynamicBitPlane`（`ArrayPool<ulong>.Shared` + `Vector<ulong>` + `BitOperations.PopCount`）与 `TransientEvalArena`（L3 池化租借与 `finally` 统一归还容器，含 `stamp` 复用数组与基数桶队列）。
- **② 前置依赖与并行关系**：前置 `T1.1`（避免与 `T1.1` 争写 `BattleState.cs`）；属于并行组 `G1-B`，与 `T1.2`（`G1-A`）写路径互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：[BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs)（仅 revision 字段与递增口）、新增 `scripts/systems/battle/core/DynamicBitPlane.cs`、`TransientEvalArena.cs`；
  - `domain_runtime` 层：[BattleGridService.cs](../../../scripts/systems/battle/terrain/BattleGridService.cs)（仅 revision 标记处）；
  - `battle_runtime_isolated` 层：[BattleGroundEffectService.cs](../../../scripts/systems/battle/runtime/ground/BattleGroundEffectService.cs)（地形/高度改写触发 `TerrainTopologyRevision`）；
  - `tests` 层：新增单元测试覆盖 `DynamicBitPlane` 任意位宽（含 2500 格 / 128 单位）、SIMD 与标量尾部一致性、异常安全归还，以及双 Revision 精确递增语义。
- **④ 关键实现要点与防踩雷约束**：
  - 严禁硬编码 64 单位或 320 格定长上限；
  - 确认现有 `BattleState.MovementGeometryRevision` 消费者在 `T1.5` 切完前可平滑读取 `TerrainTopologyRevision + OccupancyRevision` 组合版本，保证本 PR 单独合入时行为不退化。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/terrain/run_battle_terrain_topology_service_regression.cs
  godot --headless --script tests/battle_runtime/terrain/run_battle_grid_service_pathfinding_invariants_typed.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_movement_query_service_lifecycle_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：纯基础设施原语与 Revision 拆分，独立 PR 合主干。

---

#### `T1.5` 5 档体型双步耗表分别滑窗预烘焙、快慢双层寻路与清退 6 处野生 BFS（含 5 寻路 AI 文件脱敏迁移）
- **① 目标与完成定义（DoD）**：
  - 在 `L2` 实现激活初一次 `O(WH + |U_aura|)` 预烘焙 `ActorNavigationGrid`：
    1. **双步耗表分离**：`DestTerrainCost[to]` + `OriginStatusAuraDelta[from]`（单次散射移动光环并按 [BattleEquipmentMovementCostRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentMovementCostRules.cs) 的 `DoesNotStackWithStatusIds` 非加性合并），边权 `max(1, DestTerrainCost[to] + OriginStatusAuraDelta[from])`；
    2. **5 档方形体型（`1×1`–`5×5`）分别二维单调队列滑窗**：先分别对 `BaseTerrainCost` 与 `TimedTerrainDelta` 滑窗求 max 再相加（严守 `max(base) + max(timed)` 源码规则）；
    3. **格级 + 定向边级位平面**：`CanPassAnchorMask`、`CanStandAnchorMask`（并入 $S\times S$ 内部阻断边与内部高差 `> 1`，不泄隐匿敌人）、体型定向边 `CanStepEastMask` / `CanStepSouthMask`（补齐 `climb` 标签与分层屏障穿越边）；相位穿墙沿用 `(cell, wallsRemaining)` 扁平状态；
  - 在 `L1` 实现按 `(TerrainTopologyRevision, MovementTraitSig, BodySize)` 缓存的慢层 `MacroNavigationField`（纳入装备地形豁免下界保证 A* 容许性）；快层本回合有界 Dijkstra（**严禁混入 $\Delta_{\text{crowd}}$**）+ 跨回合长距有界 A*（上限 `384` 节点，远端友军赋有限 $\Delta_{\text{crowd}}$，本回合落脚仍严守 `CanStandAnchorMask`）；
  - 清退 AI 侧 **6 处绕过主寻路服务的野生 BFS / 无缓存寻路**（4 处手写队列 + 2 处直调无缓存 `BattleGridService`），统一收敛至 `ActorNavigationGrid` / [BattleMovementQueryService.cs](../../../scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs)，并**同步将这 6 个文件中直接引用 `BattleState` 的 5 个文件（共 25 处）迁至 `SanitizedBattleView` / `_sanitized_bridge/`**，为 `T1.3` 零冲突启用 Roslyn 守卫铺平道路。
- **② 前置依赖与并行关系**：前置 `T1.2`、`T1.4`；Phase 1 串行汇聚任务（先于 `T1.3` 执行，彻底消除 5 文件写路径冲突）。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleMovementQueryService.cs](../../../scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs)、[BattleMovementQueryService.Spatial.cs](../../../scripts/systems/battle/runtime/queries/BattleMovementQueryService.Spatial.cs)、新增 `scripts/systems/battle/runtime/queries/ActorNavigationGrid.cs`、`MacroNavigationField.cs`；以及清退 6 处野生寻路涉及的 [BattleAiActionEvaluatorUtilities.cs](../../../scripts/systems/battle/ai/BattleAiActionEvaluatorUtilities.cs)、[BattleAiMoveToAdvantageActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToAdvantageActionEvaluator.cs)、[BattleAiMoveToMultiUnitSkillPositionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToMultiUnitSkillPositionEvaluator.cs)、[BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs)、[BattleAiMoveToRangeCandidateEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeCandidateEvaluator.cs)、[BattleAiScoreService.TerrainFields.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.TerrainFields.cs)（地形绕路改走局部窗口寻路，废除 `int.MaxValue/4` 全图双倍 Dijkstra）；
  - `tests` 层：新增专项等价校验测试（对比预烘焙步耗/边通行与正式 `BattleMovementService.GetMoveCostForUnitStep` 在 `1×1`–`5×5`、泥沼+蛛网混合、`climb`、装备地形豁免、移动光环 `fromCoord` 场景下 100% 数值一致）。
- **④ 关键实现要点与防踩雷约束**：
  - **绝对禁止单张 `ushort[W*H]` 混存起/终点光环与地形费**，否则必然与正式移动扣费漂移；
  - **绝对禁止先 `base + timed` 再滑窗**，必须分别 2D 滑窗后相加；
  - 严禁将 `DynamicBitPlane` 8×8 活跃块用作寻路图硬裁剪边界；
  - `BattleAiMoveToRangeCandidateEvaluator.cs` 同步替换为 `DynamicBitPlane` 消除每次堆分配 `new ulong[_laneCount]`。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/rules/run_equipment_movement_aura_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_equipment_aura_movement_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_battle_barrier_move_cost_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_movement_query_typed_result_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_move_to_range_progress_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_retreat_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_advantage_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_ground_field_ai_marginal_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 合主干；合入前必须通过步耗/边通行 100% 规则等价差分测试。

---

#### `T1.3` 清扫剩余 ~35 个 AI 文件直访 `BattleState` 并当期启用 `MAGICARCH004` Roslyn 守卫
- **① 目标与完成定义（DoD）**：
  - 仓库 `scripts/systems/battle/ai/` 现状共 45 个文件直接引用 `BattleState`；在 `T1.2`（入口 4 文件）与 `T1.5`（寻路 5 文件）完成脱敏迁移后，本任务系统性将**剩余约 35 个 AI 文件**中的活体 `BattleState` 引用与可变写口全量迁移至 `SanitizedBattleView` / `ai/_sanitized_bridge/`（除显式白名单 `_sanitized_bridge/` 与 `BattleAiMutation*.cs` 诊断守卫外实现 0 直访）；
  - 在现有 [Magic.ArchitectureAnalyzers.csproj](../../../tools/architecture/Magic.ArchitectureAnalyzers/Magic.ArchitectureAnalyzers.csproj)（`netstandard2.0` + `IsRoslynComponent=true` + NuGet `Microsoft.CodeAnalysis.CSharp` `PackageReference`，零 `.nupkg` 入库）中新增 `DiagnosticAnalyzer` 规则（如 `MAGICARCH004`，默认 Error 级别）正式锁死脱敏边界；
  - 在 [Magic.ArchitectureAnalyzers.Tests.csproj](../../../tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj) 中补充正向（合法经 `SanitizedBattleView`/桥接调用）与负向（AI 评估器直访 `BattleState.GetUnit` 报 Error）合成编译测试，并确认 `dotnet build magic.csproj` 在 0 豁免（[layer_baseline.json](../../../tools/architecture/layer_baseline.json) 保持空）下全绿。
- **② 前置依赖与并行关系**：前置 `T1.5`；Phase 1 串行锁死任务（无并发写者覆盖 `scripts/systems/battle/ai/**/*.cs`）。
- **③ 精确可写路径边界与架构层归属**：
  - `tooling`（分析器工程）：`tools/architecture/Magic.ArchitectureAnalyzers/`（新增 `AiSanitizedViewAnalyzer.cs`）、[Program.cs](../../../tools/architecture/Magic.ArchitectureAnalyzers.Tests/Program.cs)（及新增测试类）；
  - `domain_runtime` 层：`scripts/systems/battle/ai/**/*.cs`（除 `_sanitized_bridge/` 与 `BattleAiMutation*.cs` 白名单外，全量清扫剩余 ~35 个文件的 `BattleState` 直接引用）。
- **④ 关键实现要点与防踩雷约束**：
  - 严禁在 `layer_baseline.json` 增加新豁免债；
  - 诚实按 ~35 文件全量清扫排期（可拆 1–2 个内部 commit：先迁剩余 AI 文件、再开 `MAGICARCH004=Error` 锁死，确保单 PR 干净合入）；
  - 确保新增分析器不影响 [Magic.ContentJsonValidation.Cli.csproj](../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj) 的离线构建。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet run --project tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj
  dotnet build magic.csproj
  dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
  python tests/run_regression_suite.py --pattern tests/battle_runtime/ai
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 合主干；自 Phase 1 起锁死全 AI 目录脱敏边界，杜绝 Phase 1–3 裸奔与 Phase 4 返工。

---

#### `T1.6` Phase 1 分流回归验证（性能等价 vs 行为修复）与 SLA 达标验收
- **① 目标与完成定义（DoD）**：
  - **显式区分两类回归基线**（不笼统宣称全 68 个 AI 回归逐命令不变）：
    1. **性能等价回归集**：验证规则数值、合法性、借用纪元、隐匿隔离与 MutationGuard 零回归；
    2. **CoW 可见性 / 寻路修复回归集**：逐条审计因清退 6 处野生 BFS、修复 `climb` 漏检、引入 `MacroNavigationField` 与 CoW 可见性修复引起的多路径平局/择路变更，确认全部为正向规则修复并固化新断言；
  - 运行双基准压测，验收硬指标：**280 格 6v40 决策均耗 `< 0.6 ms`**、**2500 格 / 120 实体单次寻路 `< 0.4 ms`**、**`MacroNavigationField` 跨步命中率 `> 90%`**、**评估热路径 GC Gen0 分配下降 `> 90%`**。
- **② 前置依赖与并行关系**：前置 `T1.3`；Phase 1 串行收口。
- **③ 精确可写路径边界与架构层归属**：
  - `tests` 层：受寻路平局/修复影响的个别 `tests/battle_runtime/ai/*.cs` 断言微调 + 更新阶段基准对比记录。
- **④ 关键实现要点与防踩雷约束**：所有常规回归与生命周期审计须零错误退出，架构分析器测试与 `Magic.ArchitectureAnalyzers` 保持 0 豁免。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  dotnet run --project tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj
  python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --log-file "$env:TEMP\magic-ai-phase1-suite.log"
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs
  ```
- **⑥ 合并 / 回滚切面**：Phase 1 里程碑封板；进入 Phase 2 前确认 **Gate D1** 已拍板。

---

### Phase 2：单次原子内容契约切换（Milli-TEU + 全序 + 13 维原型 + 哨兵清理/连续调制）

> **⚠️ Phase 2 原子合入铁律**：受 `AGENTS.md` 严禁静默双 Schema 兼容层与 CI `content-contracts` 阻断门禁约束，**`T2.1`–`T2.4` 必须在同一条 Phase 2 特性分支（如 `feat/ai-v21-phase2-atomic-contract`）内按依赖协作完成，绝不向主干拆分合入半成品；由 `T2.5` 全栈联调通过后作为单次原子 PR 一次性合入主干。**

#### `T2.1` `[InlineArray(13)]` 双载体、13 维 `content_definition` 与 `CanonicalOrderKey`
- **① 目标与完成定义（DoD）**：
  - 在 `content_definition` 层（[BattleAiScoreProfileDefinition.cs](../../../scripts/enemies/definitions/BattleAiScoreProfileDefinition.cs) 及新定义文件）确立 13 维定点整数（千分比 `Permille`，基准 `1000`）原型权重矩阵 `ArchetypeWeightMatrix13` 与连续态势调制配置（并按 **Gate D1** 决定是否预留可选 Boss 离散 Phase 开关）；
  - 实现纯安全 `.NET 8 [InlineArray(13)]` 的 `ChannelBuffer13` + `ChannelAccumulator`（104 B 栈布局、零 `unsafe`、`HasAnyPositiveTacticalValue()` 显式排除 `StickinessAntiOsc`）与决策作用域内池化、返回前经 [BattleAiDecisionResult.cs](../../../scripts/systems/battle/ai/BattleAiDecisionResult.cs) 物化为不可变 plain 快照的 `PooledFactTraceBuffer`；
  - 落地唯一严格全序 `CanonicalOrderKey`（含参数化友军致死门禁 `ExceedsAllowedAllyFatalGate`/`ExcessAllyFatalPermille` 与拆分安全→必死边际语义的 `SelfLethalTransitionPenalty`，全部字段均与 `other.*` 比较），废除 [BattleAiCandidateOrdering.cs](../../../scripts/systems/battle/ai/BattleAiCandidateOrdering.cs)、[BattleAiScoreOrdering.cs](../../../scripts/systems/battle/ai/BattleAiScoreOrdering.cs)、[MoveToRangeScoreOrdering.cs](../../../scripts/systems/battle/ai/MoveToRangeScoreOrdering.cs) 等 5+ 套分叉排序器。
- **② 前置依赖与并行关系**：前置 `T1.6` + **Gate D1 拍板**；Phase 2 特性分支起手任务。
- **③ 精确可写路径边界与架构层归属**：
  - `content_definition` 层：[BattleAiScoreProfileDefinition.cs](../../../scripts/enemies/definitions/BattleAiScoreProfileDefinition.cs)（新增 13 维原型定义）、新增 `scripts/enemies/definitions/BattleAiUtilityChannel.cs`、`ArchetypeWeightMatrix13.cs`；
  - `domain_runtime` 层：新增 `scripts/systems/battle/ai/ChannelAccumulator.cs`、`PooledFactTraceBuffer.cs`、`CanonicalOrderKey.cs`；重构/清理 [BattleAiScoreInput.cs](../../../scripts/systems/battle/ai/BattleAiScoreInput.cs)、[BattleAiCandidateOrdering.cs](../../../scripts/systems/battle/ai/BattleAiCandidateOrdering.cs)、[BattleAiScoreOrdering.cs](../../../scripts/systems/battle/ai/BattleAiScoreOrdering.cs)、[MoveToRangeScoreOrdering.cs](../../../scripts/systems/battle/ai/MoveToRangeScoreOrdering.cs)、[BattleAiDecisionResult.cs](../../../scripts/systems/battle/ai/BattleAiDecisionResult.cs)、[BattleAiSafetyGate.cs](../../../scripts/systems/battle/ai/BattleAiSafetyGate.cs)。
- **④ 关键实现要点与防踩雷约束**：
  - **严禁使用 `fixed long _channels[13]` 或开启 `AllowUnsafeBlocks`**，严格使用 `[InlineArray(13)]`；
  - 新权重定义必须放在 `content_definition`，不得让 `battle/ai/**`（`domain_runtime`）反向依赖 `content_authoring`；
  - `CanonicalOrderKey` 所有候选必须统一具备一致的威胁投影基准（无投影时显式置确定零值而非跳过比较），彻底根除非传递环。
- **⑤ 精确构建与验证命令**（特性分支内局部编译验证，待 `T2.2`–`T2.4` 补齐调用方后执行全量运行）：
  ```powershell
  # 在 T2.1 完成后立即由 T2.2 与 T2.3 并行适配调用方，再于 T2.5 统一全栈构建验收
  dotnet build magic.csproj
  ```
- **⑥ 合并 / 回滚切面**：仅提交至 Phase 2 特性分支，随 `T2.5` 单次原子 PR 合入主干。

---

#### `T2.2` 双尺度 Milli-TEU 估值消费层（对接联合引擎 + 补全 12+ 非 HP 机制）
- **① 目标与完成定义（DoD）**：
  - 在 `L1` 落地抗畸变标准血量基准 `EHP_std`（读取 [EnemyBattleEquipmentProjectionService.cs](../../../scripts/systems/battle/rules/EnemyBattleEquipmentProjectionService.cs) 的 `boss_target` 排除 Boss、召唤物与 1-HP 物件，对 `BodySize >= Large` 单格等效血量归一化，支持波次增援刷新）与读取 L2 `BattleSkillAvailabilityView` + 装备被动防守/光环/吞法的全源角色威胁乘子 $\omega_{\text{role}}(u)$；
  - 实现 $C^1$ 凹函数 $\Psi(e)$（严格按临时生命 `max` 覆写不叠加口径）与含蓄力 `DelayedResolutionTu` 的 $F_{\text{cost}}$；
  - **保留上游联合预期引擎再做 Milli-TEU 估值消费**：完整对接 [BattleSkillExpectedOutcomeCalculator.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.cs) 及专项预览（9 处跨目标耦合 + 四档 `GradedSaveExecute` + 多段致死拦截），全段对称按分支概率 $P_{k,b}$ 折算（修复后段 25+ 特征未乘命中率的截断偏差）；
  - 完整实现 v2.1 表 3.1.6 中的 **12+ 非 HP 战斗机制**换算：复活独立定价（严禁按 `DeltaHp=1`）、吞法负向资敌充能、来源状态提前结算 `RetimedDamage` 防重计、装备耐久/摧毁、随机状态池与净化、7 层屏障破层、召唤、嘲讽/格挡/锁向/装备防守/反应、接力易伤/协同攻击/指令支援/治疗抑制/光环、缉捕/伏击/装备战斗资源/吸蓝回蓝/洞察/仪式攻击、地形场与射线劣势，全部投递至 `ChannelAccumulator`。
- **② 前置依赖与并行关系**：前置 `T2.1`；属于并行组 `G2-A`，与 `T2.3`–`T2.4`（`G2-B`）写路径互斥，在 Phase 2 特性分支内并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleAiScoreService.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.cs) 及全部 `BattleAiScoreService.*.cs`（`Scoring`、`Effects`、`Position`、`TemporaryHitPoints`、`ForcedMove`、`LineThroughAttack`、`SequentialLineHit`、`Ambush`、`HuntCapture`、`BattleResources`、`ResourceSiphon`、`GrantedResourceRecovery`、`EquipmentInsight`、`CoordinatedWeaponAttacks`、`CommandSupport`、`Ritual`、`SaveModifier`、`PreparedMovement`、`CommandEquipmentStatus` 等）；必要时在 [BattleSkillExpectedOutcomeCalculator.TargetMetrics.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.TargetMetrics.cs) 补只读投影字段（不改写正式伤害数值规则）。
- **④ 关键实现要点与防踩雷约束**：
  - 绝对禁止用朴素 `O(K)` 独立逐目标循环替代 `BattleSkillExpectedOutcomeCalculator` 的 9 处跨目标耦合；
  - 复活必须独立读取复活后目标预期有效血池与 $\omega_{\text{role}}$，不得误沿用 `healing += 1`；
  - 保持零内容 ID 硬编码，全机制经 typed definition / projection 消费。
- **⑤ 精确构建与验证命令**：
  - **本卡并行期（`G2-A` 单独完成、尚未与 `G2-B` 合流时）**：因 `T2.1` 无旧 Schema 兼容层且 `T2.3`/`T2.4` 尚在同步迁移内容投影与 BattleSim 调用方，`magic.csproj` 暂不可单独编译；本卡聚焦完成 `BattleAiScoreService*.cs` 内部契约对齐与静态自检后推送至特性分支；
  - **与 `G2-B`（`T2.3` + `T2.4`）在 Phase 2 特性分支合流后执行本卡聚焦验证**：
    ```powershell
    dotnet build magic.csproj
    godot --headless --script tests/battle_runtime/ai/run_battle_ai_score_input_metrics_regression.cs
    godot --headless --script tests/battle_runtime/ai/run_battle_ai_role_threat_scoring_regression.cs
    godot --headless --script tests/battle_runtime/ai/run_battle_ai_score_execute_regression.cs
    godot --headless --script tests/battle_runtime/ai/run_battle_ai_score_save_probability_regression.cs
    godot --headless --script tests/battle_runtime/ai/run_phantasmal_kill_ai_regression.cs
    godot --headless --script tests/battle_runtime/skills/run_warrior_heavy_blow_windup_regression.cs
    ```
- **⑥ 合并 / 回滚切面**：提交至 Phase 2 特性分支，随 `T2.5` 原子合入。

---

#### `T2.3` 严格 Schema、离线 CLI 5 链接文件、17 份 JSON 与哨兵/连续调制迁移
- **① 目标与完成定义（DoD）**：
  - 一次性升级内容契约：权重配置从 72 维切换为 13 维定点原型矩阵；在 `BattleAiIntent` 中显式新增 `Auto` 并彻底清除 7 处 `!= BattleAiActionIntent.Positioning` 哨兵黑魔法；常规 FSM 切换为连续态势调制（并按 **Gate D1** 决定是否保留可选 Boss 离散 Phase 开关）；
  - 同步更新全部 9 个内容 DTO/解析/投影/校验文件（严格保障链接进 `Magic.ContentJsonValidation.Cli.csproj` 的 **5 个纯 CLR 文件**零 Godot 依赖、零警告通过编译）；
  - 重新导出并校验 2 个严格 JSON Schema（[enemy_ai_brains.schema.json](../../../data/schemas/content/enemy_ai_brains.schema.json)、[battle_sim_profiles.schema.json](../../../data/schemas/content/battle_sim_profiles.schema.json)）byte-exact 一致；
  - 全量迁移 **17 份生产 JSON**（13 个 `data/configs/json/enemies/brains/*.json` + 4 个 `data/configs/json/battle_sim/profiles/*.json`）。
- **② 前置依赖与并行关系**：前置 `T2.1`；属于并行组 `G2-B`，与 `T2.2`（`G2-A`）写路径互斥，在 Phase 2 特性分支内并行。
- **③ 精确可写路径边界与架构层归属**：
  - **严格 Schema (2)**：[enemy_ai_brains.schema.json](../../../data/schemas/content/enemy_ai_brains.schema.json)、[battle_sim_profiles.schema.json](../../../data/schemas/content/battle_sim_profiles.schema.json)；
  - **离线 CLI 链接纯 CLR 文件 (5，属 `content_authoring`)**：[EnemyContentJsonContracts.cs](../../../scripts/systems/content/enemies/EnemyContentJsonContracts.cs)、[EnemyContentJsonImportParser.cs](../../../scripts/systems/content/enemies/EnemyContentJsonImportParser.cs)、[EnemyContentJsonAuthoringDomains.cs](../../../scripts/systems/content/enemies/EnemyContentJsonAuthoringDomains.cs)、[EnemyContentImportValidator.Rules.cs](../../../scripts/systems/content/enemies/EnemyContentImportValidator.Rules.cs)、[BattleSimJsonContent.cs](../../../scripts/systems/content/battle_sim/BattleSimJsonContent.cs)；
  - **`magic.csproj` 内容投影文件 (4)**：[EnemyContentDefinitionProjector.cs](../../../scripts/systems/content/enemies/EnemyContentDefinitionProjector.cs)（`content_authoring`）、[BattleAiScoreProfileDefinition.cs](../../../scripts/enemies/definitions/BattleAiScoreProfileDefinition.cs)（`content_definition`）、[BattleAiScoreProfile.cs](../../../scripts/systems/battle/ai/BattleAiScoreProfile.cs)（`content_authoring`）、[BattleAiScoreProjection.cs](../../../scripts/systems/battle/ai/BattleAiScoreProjection.cs)（`domain_runtime`）；
  - **状态调制与 7 处哨兵清理**：[EnemyAiTransitionKinds.cs](../../../scripts/enemies/definitions/EnemyAiTransitionKinds.cs)（`content_definition`）、[BattleAiStateResolver.cs](../../../scripts/systems/battle/ai/BattleAiStateResolver.cs) 及 7 处 `!= Positioning` 调用点（[BattleAiActionAssembler.cs](../../../scripts/systems/battle/ai/BattleAiActionAssembler.cs)、[BattleAiUnitSkillCandidateEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs)、[BattleAiGroundSkillActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs)、[BattleAiChargeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiChargeActionEvaluator.cs)、[BattleAiChargePathAoeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiChargePathAoeActionEvaluator.cs)、[BattleAiMultiUnitSkillEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMultiUnitSkillEvaluator.cs)、[BattleAiRandomChainSkillEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiRandomChainSkillEvaluator.cs)，`domain_runtime`）；
  - **生产 JSON (17)**：`data/configs/json/enemies/brains/*.json`（13 个）、`data/configs/json/battle_sim/profiles/*.json`（4 个）。
- **④ 关键实现要点与防踩雷约束**：
  - 严禁保留旧 72 维字段或 `JsonUnmappedMemberHandling` 静默跳过兼容逻辑；
  - 导出 Schema 必须通过正式工具 [run_content_json_schema_export.cs](../../../scripts/tools/run_content_json_schema_export.cs) 生成，严禁手改破坏 byte-exact 回归。
- **⑤ 精确构建与验证命令**：
  - **本卡即时可独立验证项**（离线 CLI 仅编译 5 个纯 CLR 链接文件，不依赖 `G2-A`）：
    ```powershell
    dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
    python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'
    ```
  - **与 `G2-A`（`T2.2`）及 `T2.4` 在 Phase 2 特性分支合流后执行 `magic.csproj` 构建与 Schema 导出验证**：
    ```powershell
    dotnet build magic.csproj
    godot --headless --script scripts/tools/run_content_json_schema_export.cs
    godot --headless --script tests/runtime/validation/run_content_json_schema_export_regression.cs
    godot --headless --script tests/runtime/validation/run_content_json_offline_validation_regression.cs
    godot --headless --script tests/runtime/validation/run_enemy_content_registry_typed_regression.cs
    ```
- **⑥ 合并 / 回滚切面**：提交至 Phase 2 特性分支，为 `T2.4` 解锁 BattleSim 与 Tuner 迁移。

---

#### `T2.4` BattleSim 覆盖/调参目录、Python Tuner 16 脚本与生成门禁重标定
- **① 目标与完成定义（DoD）**：
  - 将 BattleSim 覆盖通道（9 个 C# 文件）全部切换为 13 维定点千分比权重与新原型覆盖路径，移除对旧 72 维、`bucket_priorities`、`action_base_scores` 及废除的 FSM transition override 的依赖；
  - 同步更新 `tools/battle_sim_tuner/` 下 [score_weight_space.json](../../../tools/battle_sim_tuner/score_weight_space.json)、[score_weight_catalog.py](../../../tools/battle_sim_tuner/score_weight_catalog.py)、[search_space.py](../../../tools/battle_sim_tuner/search_space.py)、[export_score_profile.py](../../../tools/battle_sim_tuner/export_score_profile.py)、[evaluator.py](../../../tools/battle_sim_tuner/evaluator.py) 等 16 个脚本（清理 12 维 `MAGE_PARAMS` 零梯度补丁）；
  - 重标定 [SkillGenerationBattleSimGate.cs](../../../scripts/systems/battle/sim/generation/SkillGenerationBattleSimGate.cs) 与 [EquipmentClosureGenerationBattleSimGate.cs](../../../scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimGate.cs) 的默认基线表现。
- **② 前置依赖与并行关系**：前置 `T2.3`；在 Phase 2 特性分支内执行（与 `T2.2` 无路径冲突）。
- **③ 精确可写路径边界与架构层归属**：
  - `tooling` 层：[BattleSimOverrideApplier.cs](../../../scripts/systems/battle/sim/BattleSimOverrideApplier.cs)、[BattleSimTuningParameterCatalog.cs](../../../scripts/systems/battle/sim/BattleSimTuningParameterCatalog.cs)、[BattleSimOverrideApplyResult.cs](../../../scripts/systems/battle/sim/BattleSimOverrideApplyResult.cs)、[BattleSimReportProjection.cs](../../../scripts/systems/battle/sim/BattleSimReportProjection.cs)、[BattleSimFilePayloadProjection.cs](../../../scripts/systems/battle/sim/BattleSimFilePayloadProjection.cs)、[BattleSimRunner.cs](../../../scripts/systems/battle/sim/BattleSimRunner.cs)、[SkillGenerationBattleSimGate.cs](../../../scripts/systems/battle/sim/generation/SkillGenerationBattleSimGate.cs)、[EquipmentClosureGenerationBattleSimGate.cs](../../../scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimGate.cs)；
  - `content_definition` 层：[BattleSimProfileDefinition.cs](../../../scripts/systems/battle/sim/BattleSimProfileDefinition.cs)；
  - Python 工具：`tools/battle_sim_tuner/*.py` 与 [score_weight_space.json](../../../tools/battle_sim_tuner/score_weight_space.json)。
- **④ 关键实现要点与防踩雷约束**：
  - 维持 `score_weight_space.json` 作为 Python 与 C# 共享的唯一权重空间真相源，不在任一端扫描另一端源码推断契约；
  - 废弃历史 72 维 `dataset/samples.jsonl` 缓存（不入 Git）。
- **⑤ 精确构建与验证命令**：
  - **本卡即时可独立验证项**（Python Tuner 空间目录静态自检，不依赖 `G2-A`）：
    ```powershell
    python -c "import sys; sys.path.insert(0, 'tools/battle_sim_tuner'); import score_weight_catalog, search_space; print('tuner_dims=', len(score_weight_catalog.load_score_weight_specs()))"
    ```
  - **与 `G2-A`（`T2.2`）在 Phase 2 特性分支合流后执行 `magic.csproj` 与 BattleSim 聚焦验证**：
    ```powershell
    dotnet build magic.csproj
    godot --headless --script tests/battle_runtime/simulation/run_battle_sim_override_applier_regression.cs
    godot --headless --script tests/runtime/validation/run_battle_sim_definition_patch_regression.cs
    godot --headless --script tests/battle_runtime/simulation/run_battle_sim_json_catalog_regression.cs
    godot --headless --script tests/battle_runtime/simulation/run_skill_generation_battle_sim_gate_regression.cs
    godot --headless --script tests/battle_runtime/simulation/run_equipment_closure_generation_battle_sim_gate_regression.cs
    ```
- **⑥ 合并 / 回滚切面**：提交至 Phase 2 特性分支，交给 `T2.5` 统一收口。

---

#### `T2.5` Phase 2 全栈联调、22+ 强耦合与 34 FSM 测试迁移及单次原子 PR 合入
- **① 目标与完成定义（DoD）**：
  - 完成 22+ 强耦合评分/排序/覆盖测试、34 个断言 FSM 状态/转换字段的测试及 [TestEnemyDefinitionFactory.cs](../../../tests/shared/TestEnemyDefinitionFactory.cs) 的契约迁移；
  - 新增随机三元组 Fuzz 测试，验证 `CanonicalOrderKey` 非传递环违例率 **`0%`**，且 `ChannelAccumulator` 拷贝/价值底线漏字段 **`0`**；
  - 跑通 1–20 级与 Boss/杂兵混编 [run_battle_balance_simulation.cs](../../../tests/battle_runtime/simulation/run_battle_balance_simulation.cs) 胜率不退化，全套 CI 门禁（`content-contracts` + 架构分析器 + 完整 routine & lifecycle 回归）全绿后，**将整支 Phase 2 特性分支作为单次原子 PR 合入主干**。
- **② 前置依赖与并行关系**：前置 `T2.2`、`T2.4`；Phase 2 串行原子合入收口。
- **③ 精确可写路径边界与架构层归属**：
  - `tests` 层：受契约切换影响的 `tests/battle_runtime/ai/*.cs`（如 [run_battle_ai_score_ordering_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_score_ordering_regression.cs)、[run_battle_ai_score_selection_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_score_selection_regression.cs)、[run_battle_ai_action_intent_safety_gate_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_action_intent_safety_gate_regression.cs)、[run_battle_ai_state_resolver_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_state_resolver_regression.cs)、[run_enemy_ai_transition_schema_regression.cs](../../../tests/battle_runtime/ai/run_enemy_ai_transition_schema_regression.cs)、[run_battle_ai_trace_projection_lease_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_trace_projection_lease_regression.cs)、[run_meteor_swarm_ai_regression.cs](../../../tests/battle_runtime/ai/run_meteor_swarm_ai_regression.cs)）、`tests/battle_runtime/simulation/*.cs`、`tests/runtime/validation/*.cs`、[TestEnemyDefinitionFactory.cs](../../../tests/shared/TestEnemyDefinitionFactory.cs)。
- **④ 关键实现要点与防踩雷约束**：
  - 必须确认 `AllowFriendlyLethal`/`Reckless`/流星爆 15% 回归（[run_meteor_swarm_ai_regression.cs](../../../tests/battle_runtime/ai/run_meteor_swarm_ai_regression.cs)）与“本已必死时允许换伤”（[run_battle_ai_action_intent_safety_gate_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_action_intent_safety_gate_regression.cs)）均按参数化门禁通过；
  - 严禁拆成多个半成品 PR 合主干，确保主干任意提交点 CI `content-contracts` 均绿。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
  python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'
  dotnet run --project tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj
  dotnet build magic.csproj
  python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --log-file "$env:TEMP\magic-ai-phase2-suite.log"
  godot --headless --script tests/battle_runtime/simulation/run_battle_balance_simulation.cs
  ```
- **⑥ 合并 / 回滚切面**：**整支 Phase 2 特性分支单次原子 PR 合主干**；如需回滚则整体 revert 该原子合并提交。

---

### Phase 3：分层 `ITacticalOracle` + 健全搜索/有预算 `D=2` + 完整硬契约与协同（零外部 Schema 变更）

#### `T3.1` 两级分层四算子 `ITacticalOracle` 与完备 `IncomingThreatKey`（落地硬算力护栏 #3）
- **① 目标与完成定义（DoD）**：
  - 在 `domain_state`（`scripts/systems/battle/runtime/contracts/`）定义 `ITacticalOracle` 四算子接口与完备 `IncomingThreatKey`（含 `BoardTopologyAndBarrierHash`、`DefenderSlotIndex`、`DefenderDefenseStateSig`、`StandCell`、`EffectiveFacing`、`LocalZoneAuraCoverSig`、`ActiveTauntRoutingSig`）；
  - 实现**硬算力护栏 #3（两级分层威胁评估）**：初筛调用 `QueryCoarseCellThreatMilliTeu`（L2 预建同阵营共享空间威胁场 `O(1)`），仅决赛圈 `Top-4`–`6` 候选调用 `QueryIncomingEnvelope` 跑多代表技能（最高单段破甲 + 最高多段连击 + 最高威胁控制）TU 轴序贯模拟，**单次决策缓存未命中硬上限 `<= 6` 次**；
  - `QueryEnemyHealSuppressionMilliTeu` 接入 L2 预聚合 `FactionHasAnyHealingSource`（覆盖技能 + 周期恢复/再生 + 装备治疗区 + 状态完成治疗 + 致死拦截回血）全源短路；
  - `QueryZoneAndAuraDelta` 补齐 18 地形场入格接触伤与拦停、沙尘射线、烟雾创建者豁免、照明/黑暗视觉压制、减伤/豁免/移动光环及局部窗口溢出衔接 `MacroNavigationField`；
  - 彻底替换 `BattleAiScoreService` 中分散的 **11 套手写小模拟器**。
- **② 前置依赖与并行关系**：前置 `T2.5`；属于并行组 `G3-A`，与 `T3.2`（`G3-B`）、`T3.5`（`G3-C`）三路写路径完全互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：新增 `scripts/systems/battle/runtime/contracts/ITacticalOracle.cs`、`TacticalOracleContracts.cs`；
  - `domain_runtime` 层：新增 `scripts/systems/battle/ai/oracle/*.cs`；重构替换 [BattleAiScoreService.Projection.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Projection.cs)、[BattleAiScoreService.Guard.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Guard.cs)、[BattleAiScoreService.Taunt.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Taunt.cs)、[BattleAiScoreService.IncomingDefense.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.IncomingDefense.cs)、[BattleAiScoreService.FacingLock.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.FacingLock.cs)、[BattleAiScoreService.EquipmentDefense.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.EquipmentDefense.cs)、[BattleAiScoreService.RangedWeaponReaction.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.RangedWeaponReaction.cs)、[BattleAiScoreService.HealingSuppression.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.HealingSuppression.cs)、[BattleAiScoreService.TerrainFields.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.TerrainFields.cs)、[BattleAiScoreService.EquipmentAura.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.EquipmentAura.cs)、[BattleAiScoreService.Vulnerability.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Vulnerability.cs)（**不触碰 `Effects.cs`**，由 `T3.5` 独占）；
  - `composition` 层：在 [BattleRuntimeServices.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeServices.cs) / [BattleAiDecisionBindingBridgeService.cs](../../../scripts/systems/battle/runtime/bridges/BattleAiDecisionBindingBridgeService.cs) 注入 Oracle 宿主端口；
  - `tests` 层：新增推/拉/换位/破障场景防脏缓存回归、非技能治疗源禁疗不误短路回归、Oracle 未命中预算 `<= 6` 断言。
- **④ 关键实现要点与防踩雷约束**：
  - 锁向或受控单位必须使用真实 `EffectiveFacing`，不得假设可自由选择 `OptimalFacing`；
  - 推/拉/换位/破障分支必须刷新 `BoardTopologyAndBarrierHash`，杜绝命中动作前过期威胁；
  - 严守 `MAGICARCH001`：`ai/oracle/` 只依赖 `domain_state` 契约与 `_sanitized_bridge/`，不直引 `battle_runtime_isolated`。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/skills/run_mage_dimension_swap_regression.cs
  godot --headless --script tests/battle_runtime/skills/run_mage_blur_regression.cs
  godot --headless --script tests/battle_runtime/skills/run_mage_cold_snap_regression.cs
  godot --headless --script tests/battle_runtime/rules/run_post_save_vulnerability_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_facing_lock_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_equipment_defense_ai_damage_projection_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_iron_bulwark_ai_action_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_ground_field_ai_marginal_regression.cs
  godot --headless --script tests/battle_runtime/terrain/run_battle_local_illumination_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，零 Schema 变更。

---

#### `T3.2` 健全空间/组合搜索漏斗与统一 `EmpowermentExpansionStage`（落地硬算力护栏 #4）
- **① 目标与完成定义（DoD）**：
  - **AoE 逆投影与健全懒去重（落地硬算力护栏 #4）**：8×8 活跃块仅作局部候选空间索引（显式并入 Objective / 线索 / 最大射程+AoE 半径块，不裁剪寻路图）；严格**禁止对普通地面 AoE 加 Supercover LOS**，仅执行 7 层屏障 2D Bresenham 裁剪（独立追踪 `unitEffects`/`terrainEffects` 双屏障掩码）；校验通过后再按完备分桶键去重（区分中心相对位移/距离参考、全定向几何轴/垂直线/变长线、双屏障掩码、控场补格）；单列 `Line2`/`Square2`/`CoordPair` 多格选区生成器；
  - **多意图稀疏空地生成（`<= 16` 锚点）**：删除不存在的建墙逻辑，远程烟雾/沙尘干扰按多格单位间**全部** Supercover 射线阻断选点；
  - **重复目标有序槽位（`OrderedSlots`）微型背包 DP + 非分离束搜索**：单目标序贯仿真计算 $G(i, m)$ 并遍历全部合法总槽数 $s \in [S_{\min}, S_{\max}]$；命中以下 6 项非分离条件之一自动切换 `B = 8` 非交换多项式滚动哈希束搜索（①施法者固定攻击骰仅第 1 槽消耗、②装备掩护共享拦截池、③近战充能逐槽传递、④`ResourceSiphon` 缺蓝饱和、⑤法术返蓝 distinct-target 门槛、⑥命令级附伤上限 + 屏障/链式耦合）；
  - **统一 `EmpowermentExpansionStage` 与前置准备探针**：删除不存在的 `GeometryExtending`，将 [BattlePreparedSpellRules.cs](../../../scripts/systems/battle/rules/BattlePreparedSpellRules.cs) 省蓝前置至骨架合法化门禁前；骨架保留 4 个命令结构字段与 `RangedAugment.Scatter` 并增加至多 2 个斩杀翻盘保底骨架；统一为 **7/7 全部技能评估器**接入 6 类 `IBattleCommandAugment` 与 `CanonicalOrderKey` 友伤门禁；在候选入口注入 0-AP 确定性准备（`PrepareRoll`/`PrepareTemporarySkill`）前置联合种子取代事后劫持；顺带修复 [BattleAiSkillAffordanceClassifier.cs](../../../scripts/systems/battle/ai/BattleAiSkillAffordanceClassifier.cs) 漏登 `"nearby_units"`。
- **② 前置依赖与并行关系**：前置 `T2.5`；属于并行组 `G3-B`，与 `T3.1`（`G3-A`）、`T3.5`（`G3-C`）写路径互斥可并行。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleAiGroundSkillActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs)、[BattleAiMultiUnitSkillEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMultiUnitSkillEvaluator.cs)、[BattleAiRandomChainSkillEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiRandomChainSkillEvaluator.cs)、[BattleAiChargeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiChargeActionEvaluator.cs)、[BattleAiChargePathAoeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiChargePathAoeActionEvaluator.cs)、[BattleAiGroundRepositionActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiGroundRepositionActionEvaluator.cs)、[BattleAiUnitSkillCandidateEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs)、[BattleAiEquipmentAugmentSearcher.cs](../../../scripts/systems/battle/ai/BattleAiEquipmentAugmentSearcher.cs)、[BattleAiEquipmentRangedAugmentPolicy.cs](../../../scripts/systems/battle/ai/BattleAiEquipmentRangedAugmentPolicy.cs)、[BattleAiEquipmentSpellModifierPolicy.cs](../../../scripts/systems/battle/ai/BattleAiEquipmentSpellModifierPolicy.cs)、[BattleAiPredeterminedRollPolicy.cs](../../../scripts/systems/battle/ai/BattleAiPredeterminedRollPolicy.cs)、[BattleAiSkillAffordanceClassifier.cs](../../../scripts/systems/battle/ai/BattleAiSkillAffordanceClassifier.cs)，以及新增 `EmpowermentExpansionStage.cs`；
  - `tests` 层：新增 AoE 预去重不再误杀跨崖/屏障解回归、重复槽 DP vs 暴搜一致及固定骰非交换束搜索回归、7/7 评估器强化与友伤门禁覆盖回归。
- **④ 关键实现要点与防踩雷约束**：
  - 严禁对普通 AoE 加 Supercover LOS（否则误杀跨悬崖/水面合法施法）；
  - 严禁对重复槽或 7 层屏障使用 XOR Zobrist 哈希（偶数重复自消），必须用非交换多项式滚动哈希；
  - `PreparedSpell` 省蓝必须在骨架合法性过滤**之前**评估，避免 MP 不足骨架被提前裁掉。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_enemy_multi_unit_skill_command_regression.cs
  godot --headless --script tests/battle_runtime/skills/run_mage_arcane_missile_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_prepared_spell_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_predetermined_roll_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_flame_mage_spell_command_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_highland_eagle_ranged_ai_policy_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_highland_eagle_ranged_ai_positive_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_ground_field_geometry_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_skill_affordance_classifier_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_random_chain_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_charge_path_aoe_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_ground_reposition_behavior_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，零 Schema 变更。

---

#### `T3.3` 双语义动态路径风险与合法三类有预算 `D=2` 联合规划（落地硬算力护栏 #1 / #2）
- **① 目标与完成定义（DoD）**：
  - **两级路径风险模型**：废除 64-bit 定长 `ulong VisitedFieldInstancesMask`，改用溢出安全动态位集并分开追踪“伤害去重（`step > 0`）”与“拦停去重（含起格 `step == 0` 的 `terrain_recheck_from_inside`）”；OA 按真实规则检查 `EquipmentStealthState.OpportunityAvailable` 与体力（不读反击预算）；移距增伤双路径显式追踪 `(lastDir, straightSteps)` 匹配流血规则；随身伤害领域按命令末终点结算而非途经逐格伤；仅 `Top-M`（`M <= 4`）终点进稀疏 CoW 精校；
  - **合法三类有预算 `D=2` 规划（落地硬算力护栏 #1 与 #2）**：
    - **护栏 #1**：单次决策同源 CoW `PreviewCommand` 总调用硬上限 **`<= 16`–`24` 次**（预算耗尽安全回退至代理最佳合法候选，附 Trace 计数）；
    - **护栏 #2**：序列 1 `Move(0 AP -> Top-3/4 代理筛后锚点) + Skill(<= CurrentAP)` 先经 L2 几何射程反投 + 粗威胁代理压缩至 `Top-3/4` 锚点，且仅对高阶单位/高价值技能启用，普通杂兵不展开全套 `D=2`（明确 Move 留在同一次 `UnitActing` activation）；
    - 序列 2 严格限定为真正 `0 AP` 无反应的 `PrepareRoll` / `PrepareTemporarySkill` + `Skill`（严禁把耗 AP 自增益法术伪装为确定性前摇）；
    - 序列 3 `Skill + LegalPostSkillRetreat` 仅在存在规则合法后撤途径（`source_retreat_direction` / `ChoosingBonusStep` / 装备可选侧步 / `PreparedMove` / `AllowsLockedMovement`）时展开（严守 [BattleUnitTurnState.cs](../../../scripts/systems/battle/core/BattleUnitTurnState.cs) 施法后普通移动锁死规则）。
- **② 前置依赖与并行关系**：前置 `T3.1`、`T3.2`；消费分层 Oracle 粗威胁代理与健全漏斗。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：新增 `scripts/systems/battle/ai/planning/*.cs`；更新 [BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs)、[BattleAiRetreatActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiRetreatActionEvaluator.cs)、[BattleAiMoveToAdvantageActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToAdvantageActionEvaluator.cs)、[BattleAiMoveToMultiUnitSkillPositionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToMultiUnitSkillPositionEvaluator.cs)；
  - `tests` 层：新增 `D=2` 三类合法连招回归、施法锁移边界负向测试、超过 64 活跃地形场溢出测试、移距连续直线步数流血测试与 CoW 预览硬预算 `<= 24` 断言。
- **④ 关键实现要点与防踩雷约束**：
  - 严禁为普通移动生成 `Skill -> NormalMove` 非法连招；
  - 严禁把带 `"spell"` 标签的自增益技能放入确定性 `D=2`（会触发扰咒箭/施法反应与 `Contingency`）。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/skills/run_archer_tripwire_arrow_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_movement_attack_preparation_regression.cs
  godot --headless --script tests/battle_runtime/runtime/run_prepared_targeted_movement_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_equipment_movement_followup_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_temporary_skill_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_predetermined_roll_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_move_to_range_progress_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，零 Schema 变更。

---

#### `T3.5` 剥离黑板 4 玩法标志 + 阵营级 `IBattleStateComponent` 协同 + L2 热力图
- **① 目标与完成定义（DoD）**：
  - 将混杂在单单位 [BattleAiBlackboard.cs](../../../scripts/systems/battle/core/BattleAiBlackboard.cs) 中的 4 个非 AI 玩法标志（`madness_ai_control`、`madness_target_any_team`、`meteor_protected_ally`、`protected_ally`）剥离迁至 `BattleUnitState` 独立玩法组件，并同步切换 [BattleRuntimeSkillTurnResolver.cs](../../../scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs)、[BattleSkillTargetPlanRules.cs](../../../scripts/systems/battle/rules/BattleSkillTargetPlanRules.cs)、[BattleStateReadView.cs](../../../scripts/systems/battle/core/BattleStateReadView.cs) 与 [BattleAiScoreService.Effects.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Effects.cs) 读取入口；
  - 在 `BattleState` 新增阵营级 `IBattleStateComponent`（`BattleFactionCoopState`），通过提交点 `DeterministicBlackboardPatch`（[BattleAiDecisionCommitter.cs](../../../scripts/systems/battle/ai/BattleAiDecisionCommitter.cs)）写入跨激活协同态：`FocusFireLedger`（带 `ExpiresAtTu` 与存活/可见校验的待收割目标意向预约，不叠加历史伤害）与 `ChokepointSlotClaim`（带 TTL 及被控/位移/死亡即时失效，防僵尸占坑），并完整接入 CoW、克隆与 [BattleAiMutationSnapshots.cs](../../../scripts/systems/battle/ai/BattleAiMutationSnapshots.cs)；
  - 在 `L2` 激活快照实现纯派生实时计算的 `AntiClumpHeatmap`（基于当前可见敌军 AoE 最大半径用 `DynamicBitPlane` 统计邻域友军密度，落点覆盖 `>= 3` 友军施加递增惩罚，**严禁写入黑板**）。
- **② 前置依赖与并行关系**：前置 `T2.5`；属于并行组 `G3-C`，与 `T3.1`（`G3-A`）、`T3.2`（`G3-B`）写路径完全互斥，三路并行！
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：[BattleAiBlackboard.cs](../../../scripts/systems/battle/core/BattleAiBlackboard.cs)、[BattleUnitState.cs](../../../scripts/systems/battle/core/BattleUnitState.cs)、[BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs)、[BattleStateReadView.cs](../../../scripts/systems/battle/core/BattleStateReadView.cs)、新增 `scripts/systems/battle/core/BattleFactionCoopState.cs`、`DeterministicBlackboardPatch.cs`；
  - `battle_runtime_isolated` 层：[BattleRuntimeSkillTurnResolver.cs](../../../scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs)；
  - `domain_runtime` 层：[BattleSkillTargetPlanRules.cs](../../../scripts/systems/battle/rules/BattleSkillTargetPlanRules.cs)、[BattleAiScoreService.Effects.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Effects.cs)、[BattleAiDecisionCommitter.cs](../../../scripts/systems/battle/ai/BattleAiDecisionCommitter.cs)、[BattleAiMutationSnapshots.cs](../../../scripts/systems/battle/ai/BattleAiMutationSnapshots.cs)、新增 `scripts/systems/battle/ai/coop/AntiClumpHeatmap.cs`；
  - `tests` 层：新增阵营协同 TTL 失效/死亡清理回归、评估期只读 MutationGuard 回归与百单位反 AoE 扎堆密度验证。
- **④ 关键实现要点与防踩雷约束**：
  - 严禁将 `FocusFireLedger`/`ChokepointSlotClaim` 塞入单单位 `BattleUnitState.ai_blackboard`；
  - 严禁将 `AntiClumpHeatmap` 写入黑板或持久态；
  - 剥离 4 玩法标志后须同步更新 `BattleAiMutationGuard` 白名单与 `run_battle_ai_mutation_guard_regression.cs`，并确认 `scripts/systems/persistence/` 仍 0 引用战斗黑板。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_meteor_swarm_ai_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_melee_screening_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_decision_lifetime_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，零存档/内容 Schema 变更。

---

#### `T3.4` 完整硬契约控制层与 10–12 类正交战术拓扑生成器收敛
- **① 目标与完成定义（DoD）**：
  - 在 [BattleAiDecisionEngine.cs](../../../scripts/systems/battle/ai/BattleAiDecisionEngine.cs) 顶层确立完整硬契约前置控制层，显式覆盖：**异常控制**（`ForcedWeaponConfusion`/`MadnessFallback`）、**强制模态**（`ChoosingBonusStep` + 保留脱敏版回合末 `ChoosingFacing`）、**全 9 类 `BattleObjectiveMode`**（4 类 NPC 硬角色 + `Escape`/`NodeOperation`/`Control` 3 类主动行动 + `Boss`/`Defense`/`Intercept` 目标优先偏置）、**隐匿 `Observation` 搜寻**以及 **5 项免费/准备策略挂点**；
  - 将原 16 个评估器 + 9 个策略单元收敛为 v2.1 节 6.1 定义的 **10–12 类正交战术拓扑生成器**（显式拆分 `OrderedSlots`、`UnitSpatial`、`MultiCoord/CoordPair`、`Charge`/`ChargePathAoe`）+ `EmpowermentExpansionStage` + `PreviewAndScorePipeline` + `CanonicalSelector`（消费 `T3.5` 的 `AntiClumpHeatmap` 与输出 `DeterministicBlackboardPatch`）。
- **② 前置依赖与并行关系**：前置 `T3.3`、`T3.5`；Phase 3 主干架构收敛任务。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_runtime` 层：[BattleAiDecisionEngine.cs](../../../scripts/systems/battle/ai/BattleAiDecisionEngine.cs)、[BattleAiActionAssembler.cs](../../../scripts/systems/battle/ai/BattleAiActionAssembler.cs)、[BattleAiRuntimeActionPlan.cs](../../../scripts/systems/battle/ai/BattleAiRuntimeActionPlan.cs)、[BattleAiObjectiveActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiObjectiveActionEvaluator.cs)、[BattleAiObservationActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiObservationActionEvaluator.cs)、[BattleAiBonusStepPolicy.cs](../../../scripts/systems/battle/ai/BattleAiBonusStepPolicy.cs)、[BattleAiMovementFollowupPolicy.cs](../../../scripts/systems/battle/ai/BattleAiMovementFollowupPolicy.cs)、[BattleAiPreparedMovementPolicy.cs](../../../scripts/systems/battle/ai/BattleAiPreparedMovementPolicy.cs)、新增 `scripts/systems/battle/ai/generators/*.cs`；
  - `tests` 层：补齐全 9 类 Objective、混乱/疯狂、`ChoosingBonusStep`、隐匿搜寻与 `CoordPair` 双点门径专项验证。
- **④ 关键实现要点与防踩雷约束**：
  - 绝不为硬凑“10”把模态策略、Objective 路由或二级空间选择强行塞回单一生成器；
  - 保持零内容 ID 硬编码，所有生成器按 typed 拓扑属性分发。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_objective_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_action_assembler_plan_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_unit_skill_candidate_evaluator_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_wait_behavior_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_dawn_paladin_ai_action_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_bounty_hunter_ai_regression.cs
  godot --headless --script tests/battle_runtime/skills/run_shadow_strike_facing_regression.cs
  godot --headless --script tests/battle_runtime/skills/run_mage_gust_of_wind_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 合主干，完整收口 AI 决策流水线。

---

#### `T3.6` Phase 3 2500 格 / 120 实体全机制压测与 4 条硬算力护栏 SLA 验收
- **① 目标与完成定义（DoD）**：
  - 运行 `tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs` 与 [run_battle_ai_performance_baseline.cs](../../../tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs)，硬指标验收：
    - 常规 / 简单单位（2–3 技能）：**`0.5`–`1.5 ms`（P95 `< 3 ms`）**；
    - 复杂高阶单位 / Boss（4–6 技能 + 套装 / 7 层屏障 / 地形场）：**`1.5`–`3.0 ms`（P95 `< 5 ms`）**；
    - 4 条硬算力护栏实测生效（CoW 预览 `<= 24`、`D=2` 锚点 `<= 4`、Oracle 精确模拟未命中 `<= 6`、8×8 零寻路误裁）；
    - AoE 合法解误剪枝 **`0%`**，推/拉/换位脏缓存与抗性串味 **`0%`**，百单位同屏 3+ 友军扎堆吃敌方 AoE 频次较 Phase 0 基线下降 **`> 60%`**。
- **② 前置依赖与并行关系**：前置 `T3.4`；Phase 3 串行收口。
- **③ 精确可写路径边界与架构层归属**：
  - `tests` 层：压测断言与基线数据更新（[ai_baseline.json](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json)）。
- **④ 关键实现要点与防踩雷约束**：若复杂单位 P95 超出 `5 ms`，必须凭 profile 热点定位并收紧 4 条护栏阈值（严禁通过关闭规则同源或跳过友伤校验凑数）。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --log-file "$env:TEMP\magic-ai-phase3-suite.log"
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs
  ```
- **⑥ 合并 / 回滚切面**：Phase 3 里程碑封板；进入 Phase 4 前确认 **Gate D2** 已拍板。

---

### Phase 4：P8 组件化收尾与确定性落盘代码生成（受 Gate D2 控制）

#### `T4.1` 剩余核心非组件子态收敛至 `IBattleStateComponent<TSnapshot>`
- **① 目标与完成定义（DoD）**：
  - 将 [BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs) 与 [BattleUnitState.cs](../../../scripts/systems/battle/core/BattleUnitState.cs) 中尚未组件化的剩余可变子态收敛为统一 `IBattleStateComponent<TSnapshot>` / `IBattleUnitStateComponent<TSnapshot>`（在已有 26 个组件基础上补齐剩余核心子态），只读子快照采用不可变 `record` / `readonly record struct`，消除散落手工字段同步点。
- **② 前置依赖与并行关系**：前置 `T3.6` + **Gate D2 拍板**；Phase 4 基石。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：`scripts/systems/battle/core/`（[BattleStateComponentContracts.cs](../../../scripts/systems/battle/core/BattleStateComponentContracts.cs)、[BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs)、[BattleUnitState.cs](../../../scripts/systems/battle/core/BattleUnitState.cs) 及新增组件文件）；
  - `tests` 层：补齐新增组件 clone / detached / mutation guard 回归。
- **④ 关键实现要点与防踩雷约束**：
  - 不破坏 [BattleUnitState.Codec.cs](../../../scripts/systems/battle/core/BattleUnitState.Codec.cs) Godot Variant strict 协议及既有存档/快照契约；
  - 严禁把离线 CLI 链接的纯 CLR 文件纳入核心战斗状态组件依赖。
- **⑤ 精确构建与验证命令**：
  ```powershell
  dotnet build magic.csproj
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs
  godot --headless --script tests/battle_runtime/ai/run_battle_ai_unit_snapshot_regression.cs
  godot --headless --script tests/battle_runtime/state_schema/run_battle_terrain_effect_state_schema_regression.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，纯内部状态组件化重构。

---

#### `T4.2` 确定性落盘代码生成（`*.Generated.cs` + `--check`）与漏标编译守卫
- **① 目标与完成定义（DoD）**：
  - 沿用仓内已验证范式（[equipment_ability_contract_codegen/README.md](../../../tools/equipment_ability_contract_codegen/README.md) 与 [EquipmentAbilityContractCodegen.targets](../../../tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets)），新增 `tools/battle_state_mirror_codegen/` 确定性落盘生成器，针对标记镜像策略的核心状态组件在各自同层 `generated/` 子目录生成 `*.Generated.cs`（覆盖 `DuplicateForPreview`、常规 `StableProjection` 与 `ComputeStateFingerprint`），并在生成目录落盘局部 `.editorconfig`（`scripts/systems/battle/core/generated/.editorconfig` 与 `scripts/systems/battle/ai/generated/.editorconfig`，配置 `generated_code = false`——严禁新建影响全仓的根目录 `.editorconfig`），确保 `Magic.ArchitectureAnalyzers` 对生成代码 100% 可见审查（彻底规避纯内存 `IIncrementalGenerator` 绕过 `MAGICARCH001` 的盲区）；
  - 在 `Magic.ArchitectureAnalyzers` 中新增编译期守卫规则（默认 Error），拦截任何新增核心状态字段未声明镜像语义特性；在 [ci.yml](../../../.github/workflows/ci.yml) 与 [magic.csproj](../../../magic.csproj) 接入 `--check` 一致性门禁与生成器单元测试。
- **② 前置依赖与并行关系**：前置 `T4.1`；Phase 4 工具链构建。
- **③ 精确可写路径边界与架构层归属**：
  - `tooling` 层：新增 `tools/battle_state_mirror_codegen/*`、`tests/tooling/test_battle_state_mirror_codegen.py`；
  - 生成目录局部配置与构建/CI 契约：[magic.csproj](../../../magic.csproj)、[.github/workflows/ci.yml](../../../.github/workflows/ci.yml)、新增 `scripts/systems/battle/core/generated/.editorconfig` 与 `scripts/systems/battle/ai/generated/.editorconfig`；
  - 分析器工程：`tools/architecture/Magic.ArchitectureAnalyzers/` 与 [Magic.ArchitectureAnalyzers.Tests.csproj](../../../tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj)。
- **④ 关键实现要点与防踩雷约束**：
  - **绝不向 [Magic.ContentJsonValidation.Cli.csproj](../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj) 导入本 `.targets`**，离线 CLI 链接文件保持零生成器依赖；
  - 严禁跨层 `partial`（`MAGICARCH002`）：`core/` 生成文件只落在 `core/`（`domain_state`），`ai/` 投影生成文件只落在 `ai/`（`domain_runtime`）。
- **⑤ 精确构建与验证命令**：
  ```powershell
  python tools/battle_state_mirror_codegen/generate_battle_state_mirror.py --check
  python -m unittest discover -s tests/tooling -p 'test_battle_state_mirror_codegen.py'
  dotnet run --project tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj
  dotnet build magic.csproj
  dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 可合主干，先与手工实现并行校验等价性后再进入 `T4.3` 裁撤。

---

#### `T4.3` 手工镜像样板裁撤、净删达标核验与全量 Routine + Lifecycle 终验
- **① 目标与完成定义（DoD）**：
  - 将 [BattleUnitState.cs](../../../scripts/systems/battle/core/BattleUnitState.cs) `DuplicateStateCore`、[BattleAiMutationStableProjection.cs](../../../scripts/systems/battle/ai/BattleAiMutationStableProjection.cs)、[BattleAiMutationSnapshots.cs](../../../scripts/systems/battle/ai/BattleAiMutationSnapshots.cs)（常规组件投影部分）与 [BattleSkillExpectedOutcomeCalculator.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.cs) `ComputeStateFingerprint` 切换至 `T4.2` 生成代码并删除旧手工样板；
  - 实测核验净代码行裁撤达标：**Gate D2 选项 A 达 `2,500`–`4,000` 行**（完整保留 12+ `<missing-*-owner>` 畸形哨兵与 5,630 行守卫回归），或 **选项 B 达 `5,000+` 行**；
  - 构造临时负向编译测试验证：新增未标镜像语义字段编译期报错拦截率 **`100%`**；
  - 全量 CI 链路（`content-contracts`、架构分析器、完整 routine + `--fail-on-output-error --lifecycle-correctness`、280 格与 2500 格压测）全绿终验。
- **② 前置依赖与并行关系**：前置 `T4.2`；全项目收尾任务。
- **③ 精确可写路径边界与架构层归属**：
  - `domain_state` 层：`scripts/systems/battle/core/BattleState*.cs`、`BattleUnitState*.cs`（及对应 `*.Generated.cs`）；
  - `domain_runtime` 层：`scripts/systems/battle/ai/BattleAiMutation*.cs`（及对应 `*.Generated.cs`）、[BattleSkillExpectedOutcomeCalculator.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.cs)；
  - `tests` 层：[run_battle_ai_mutation_guard_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs)（选项 A 保持只读验证通过，选项 B 按裁决同步更新）。
- **④ 关键实现要点与防踩雷约束**：
  - 保留 `StableValue`/`Diff` 引擎、Guard/PayloadGuard/DecisionResult、Trace 业务格式与 `BattleUnitState.Codec` Godot Variant strict 协议不被误删；
  - 交付前检查未跟踪与忽略文件，绝不残留临时日志或测试产物。
- **⑤ 精确构建与验证命令**：
  ```powershell
  python tools/battle_state_mirror_codegen/generate_battle_state_mirror.py --check
  python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check
  dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
  python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'
  dotnet run --project tools/architecture/Magic.ArchitectureAnalyzers.Tests/Magic.ArchitectureAnalyzers.Tests.csproj
  dotnet build magic.csproj
  python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --log-file "$env:TEMP\magic-ai-phase4-final-suite.log"
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_performance_baseline.cs
  godot --headless --script tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs
  ```
- **⑥ 合并 / 回滚切面**：独立 PR 合主干，标志 v2.1 工程规范全量闭环落地。

---

## 四、推荐的最小闭环启动顺序（本周即可开跑的 Phase 0 执行清单）

> **历史计划**：本节为 2026-11-24 制定的 Phase 0 启动顺序，Phase 0 修复项现已落地。当前下一步见[实施状态](#实施状态2026-11-30-核对)。

Phase 0 **零 Schema 变更、零 Gate 阻塞、风险最低、见效最快**（单周内即可立减 ~16% 目录重装战时、清零 3 类活跃红线缺陷并拿到 50×50 / 120 实体真实基准）。推荐按以下 3 步开跑：

1. **Day 1（4 路并行起跑，写路径 100% 互斥）**：
   - **Slot A → `T0.1`**：刷新 [ai_baseline.json](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json) 并落地 `run_battle_ai_large_scale_50x50_benchmark.cs`（拿到改造前真实对照数字）；
   - **Slot B → `T0.2`**：修 `ClearRuntimeBindings()` 误清 960 技能目录 + 激活级共享 `BattleSkillAvailabilityView`；
   - **Slot C → `T0.3`**：预览态停建 `cell_columns` + 共享只读 `_runtimeEdgeFaces` + 零隐匿跳过 `CreateObservedPreviewState`；
   - **Slot D → `T0.4`**：修掩护评估就地改写活体占位格、修 3 处隐匿泄露与 3 处 `_threatProfileCache` 串味，并补齐先红后绿回归。
2. **Day 2–3（串行构建、各自回归、逐卡合主干）**：
   - 按 `T0.1 → T0.4 → T0.3 → T0.2` 顺序逐一 `dotnet build magic.csproj` + 跑对应聚焦回归并合入主干（确保每次合入均为干净独立提交）。
3. **Day 3 末（`T0.5` 封板 + 顺手推进 `T1.1`）**：
   - 跑通 `python tests/run_regression_suite.py --pattern tests/battle_runtime/ai` 与双压测夹具，记录 Phase 0 实测收益；
   - 无需等待任何 Gate，直接派发 `T1.1` 启动 Phase 1，并同步向产品/架构负责人征询 **Gate D1** 拍板意见（以便 Phase 1 收口时无缝衔接 Phase 2）。
