# 复杂回合制战棋 AI 模块架构与代码优化技术规范（v2.1 纠偏落地版）

> **文档状态**：Proposal / 部分实施。Phase 0 与 Phase 1 的代码已落地，T1.6 的 Phase 1 SLA 验收未达标，Phase 2–4 尚未启动。
> **方案日期**：`2026-11-24`（v2.1 工程纠偏版，依据当日工作树静态源码核查）；**进展核对**：`2026-11-30`，见下文“〇、实施进展”。
> **前置依据**：[问题抽象评审](../../reviews/battle_ai_problem_abstraction_2026-11-24.md)、[隔离预览按需复制方案](./detached_preview_copy_on_write_plan.md)、[项目上下文装载单元](../../design/project_context_units.md)
> **阅读说明**：第一至六章和附录保留制定方案时的缺陷基线、规模口径与阶段目标，其中“现状”“活跃缺陷”等表述均指 2026-11-24 的仓库。当前状态以“〇、实施进展”为准。

- **目标规模**：常规图（`11×9`–`30×18`）至超大立体地形（`30×30`–`50×50+`、`900`–`2500+` 格）、同屏 `60`–`120+` 动态实体、跨 `1`–`20` 级全成长区间（HP `6`–`1000+`）
- **分级性能 SLA 与 4 条硬算力护栏**：
  - **常规 / 简单单位（2–3 技能，`280`–`2500` 格）**：单次 `choose_command` 均耗 **`0.5`–`1.5 ms`（P95 `< 3 ms`）**
  - **复杂高阶单位 / Boss（4–6 技能 + 套装 / 7 层屏障 / 地形场，`2500` 格 / `120` 实体）**：单次 `choose_command` 均耗 **`1.5`–`3.0 ms`（P95 `< 5 ms`）**，**达成前提是强制执行以下 4 条硬算力护栏**（无护栏时 8 锚点全展开将达 `8`–`25 ms`）：
    1. **同源 CoW 预览硬预算**：单次决策正式 `PreviewCommand` / 伤害工作集调用上限 **`<= 16`–`24` 次**；
    2. **`D=2` 锚点代理前筛**：先由 L2 几何/距离/粗威胁代理压至 **`Top-3/4`** 锚点，且仅对高阶单位/高价值技能启用，普通杂兵不展开全套 `D=2`；
    3. **`ITacticalOracle` 两级分层**：初筛查同阵营共享空间威胁场 `O(1)`，仅对决赛圈 `Top-4`–`6` 候选执行精确多代表技能 TU 轴模拟（单决策未命中硬上限 **`<= 6` 次**）；
    4. **8×8 活跃块限域使用**：仅用于局部候选空间索引（显式并入 Objective / 线索 / 最大射程块），不硬裁剪寻路图。
- **工程红线**：
  1. 纯托管 `.NET 8` C# + Godot 4.6 单程序集架构（[magic.csproj](../../../magic.csproj) 未开启 `AllowUnsafeBlocks`，全库 **0 处 `unsafe`**），零外部二进制入库（Text-Only Git；分析器仅通过 NuGet `PackageReference` 在 CI restore，绝不提交 `.nupkg`）；
  2. 严守 [Magic.ArchitectureAnalyzers](../../../tools/architecture/Magic.ArchitectureAnalyzers/Magic.ArchitectureAnalyzers.csproj) **0 豁免**分层门禁（[layer_baseline.json](../../../tools/architecture/layer_baseline.json)、[layer_rules.json](../../../tools/architecture/layer_rules.json)）与 [Magic.ContentJsonValidation.Cli](../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj) `TreatWarningsAsErrors=true` 离线无 Godot 校验链；
  3. 不重写核心战斗服务（仅前 6 大非 AI 核心服务即达 **46,823 行**，全 `battle/` 共 953 文件 / 271,054 行）为 `struct`，不拆独立仿真 DLL；
  4. 评估期 **100% 只读零副作用**、规则 **100% 同源**、严格确定性；
  5. 遵循 `AGENTS.md` 兼容性纪律：不做静默双 Schema 旧兼容层，内容契约变更收拢为单次原子切换。

---

## 〇、实施进展（2026-11-30 核对）

本节依据 HEAD `d1049c03` 加未提交改动的工作树源码，以及下列审查记录和[开发会话纪要](../../operations/session_log.md)核对。任务卡逐项状态见 [Task 清单](./battle_ai_architecture_optimization_tasks_v2_1.md#实施状态2026-11-30-核对)。

### 0.1 阶段状态

| 阶段 | 状态 | 依据 |
| :--- | :--- | :--- |
| **Phase 0** | 修复项已落地；未见 T0.5 独立的 Phase 0 对比封板记录 | 0.2 所列源码现状；[`ai_baseline.json`](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json) 已于 `2026-11-24 22:40` 重采（`82795afe`）；[50×50 / 120 实体压测](../../../tests/battle_runtime/benchmarks/run_battle_ai_large_scale_50x50_benchmark.cs)已入库 |
| **Phase 1** | 底座代码已落地；**T1.6 SLA 验收未通过** | 根底层 CoW 与借用诊断（`BattleState.PreviewBacking`）、`SanitizedBattleView` + `IBattleAiPreviewPort`、`TerrainTopologyRevision` / `OccupancyRevision`、`DynamicBitPlane`、`MacroNavigationField` / `ActorNavigationGrid`、`MAGICARCH004`；[Phase 1 验收](../../reviews/2026-11-28-battle-ai-phase1-acceptance.md) |
| **Phase 2** | 未启动；Gate D1 未决 | 源码中无 `CanonicalOrderKey`、`[InlineArray(13)]`、Milli-TEU 实现 |
| **Phase 3** | 未启动 | 源码中无 `ITacticalOracle`、`EmpowermentExpansionStage`、`PooledFactTraceBuffer` |
| **Phase 4** | 未启动；Gate D2 未决 | — |

### 0.2 §1.1 所列缺陷的当前状态

| §1.1 缺陷 | 2026-11-30 源码现状 |
| :--- | :--- |
| 每决策清空技能目录（`create_ai_context` 占 15.97%） | 已修复。`BattleAiContext` / `BattleAiQueryService` 将 `ClearRuntimeBindings` 与 `ClearCatalogBindings` 分开，目录按 revision 缓存，仅在 `DisposeRuntime` 时清空 |
| 1. 掩护评估就地改写活体占位格 | 已修复。`scripts/systems/battle/ai/` 已无 `SetOccupantsTyped` 调用 |
| 2. 零隐匿单位仍整图深拷贝 | 已修复。[BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs) 的两处 `CreateObservedPreviewState` 均以 `HasConcealedUnitForObserver` 为前提 |
| 3. 三处隐匿信息泄露 | 已修复。`BattleAiObservationScope` 已删除；决策入口和回合末 `ChooseDefensiveFacing` 都改用 `SanitizedBattleView`；`MAGICARCH004`（`AiSanitizedViewAnalyzer`，Error）禁止 `battle/ai/` 在 `_sanitized_bridge/` 与 `BattleAiMutation*.cs` 之外引用 `BattleState` / `BattleDetachedPreviewState`，当前违例 0 处 |
| 4. 威胁缓存跨单位抗性串味 | 已修复。`_threatProfileCache` 键为 `ThreatProfileCacheKey(ThreatUnitId, DefenderUnitId)` |

### 0.3 性能实测与 Phase 1 硬指标

| Phase 1 指标 | 目标 | 最新记录 | 结论 |
| :--- | :--- | :--- | :--- |
| 6v40 单次决策 | `< 0.6 ms` | 11-28 验收的 `decision_wall` 为 12.005 ms（入库基线 `choose_command` 37.788 ms）；之后 [P3](../../reviews/2026-11-29-battle-ai-p3-decision-preview-performance.md) 将 `decision_wall` 降至 6.522 ms，[P2](../../reviews/2026-11-29-battle-ai-p2-preview-performance.md) 将选招均值降至 6.053 ms（均为 Debug、双种子） | 未达标 |
| 评估热路径分配 | 下降 `> 90%` | 11-28 相对 `3621abd` 增加 51.38%；P3 后 1.791 MB/决策，P2 后 1.361 MB/决策 | 未达标 |
| 50×50 单次寻路 / Macro 跨步命中 | `< 0.4 ms` / `> 90%` | 11-28 正式采样超时（返回 124）；48 决策短诊断的实际搜索查询均值 5.505 ms，距离场首查命中 3/30 | 无合格实测 |

本节第一至六章中的 `3.08 ms` 等数字来自 2026-07-12 旧基线。该基线已被 11-24 重采结果替换，两者夹具口径不同，不能直接对比。

### 0.4 方案外的后续工作

- **性能**：[装备绑定索引与预览 CoW](../../reviews/2026-11-29-equipment-binding-preview-cow-performance.md)、[P1 行动后威胁预算](../../reviews/2026-11-29-battle-ai-p1-threat-budget-performance.md)、P3 决策与技能预览、P2 棋盘扫描与伤害预览、[位置观察刷新](../../reviews/2026-11-29-battle-ai-position-observation-refresh.md)、[视线逐边单格](../../reviews/2026-11-30-sight-single-cell-50x50.json)与[布尔视线提前返回](../../reviews/2026-11-30-boolean-sight-50x50-1280.json)。这些是针对实测热点的局部优化，不对应本方案的任务卡。
- **AI 行为**：50×50 Release 压测暴露[撤退双格折返导致的僵局](../../reviews/2026-11-30-50x50-ai-stalemate.md)。随后修复了近战冲锋折返、射手射程契约和撤退原地基准，并新增 `BattleAiHostileAttackPolicy`、`BattleAiEngagementPolicy`、`BattleAiCombatRecovery`，调整 `BattleAiDecisionEngine` 的跨动作优先级。最终版 [Release 压测](../../reviews/evidence/50x50-release-aggressive-engagement-2026-11-30/final-benchmark.json)在第 6,555 次决策自然结束。
- **对 Phase 2 的影响**：现行双方共用的[候选动作比较顺序](../../design/battle/balance_simulation.md#候选动作比较顺序)已与 §3.2 制定时的排序器不同。启动 T2.1 前须按现行顺序重新核对 `CanonicalOrderKey` 的分层与门禁。

---

## 一、全局问题映射、现状纠偏与核心收益总览

### 1.1 现状规模核实与 v2.0 事实纠偏

经全量静态源码审计，2026-11-24 时 AI 与战斗状态现状的精确口径如下（并显式剔除 v2.0 中与源码不符的 3 项误指控，补入 4 项新证实的活跃缺陷）。规模数字为当日快照；下列缺陷截至 2026-11-30 均已修复，见 [0.2](#02-11-所列缺陷的当前状态)：

- **代码规模**：AI 模块（`scripts/systems/battle/ai/` 104 文件 43,274 行 + `runtime/ai/` 2 文件 331 行 + `scripts/enemies/` 39 文件 4,979 行）共 **145 文件 / 48,584 行**；AI 回归测试 `tests/battle_runtime/ai/` 占 **68 文件 / 36,914 行**。已有 **26 个**组件实现 [BattleStateComponentContracts.cs](../../../scripts/systems/battle/core/BattleStateComponentContracts.cs)（`IBattleStateComponent` 8 个 + `IBattleUnitStateComponent` 18 个）。
- **技能与目录基线**：唯一技能源 `data/configs/json/skills/` 实为 **79 文件 / 960 条技能**（+35 variants；v2.0 误计为 `~1,900` 系因每条技能在根与 `combat_profile` 出现两次 `"skill_id"` 共 1,898 处）。但 [BattleAiContext.cs](../../../scripts/systems/battle/ai/BattleAiContext.cs) 与 [BattleAiQueryService.cs](../../../scripts/systems/battle/ai/BattleAiQueryService.cs) 每决策末清空目录缓存导致 `advance:create_ai_context` 占总战时 **15.97%** 的问题在制定方案时 **100% 属实**（已修复）。
- **剔除 3 项不实指控**（非现行仓库代码缺陷，v2.1 已从痛点基线中删除）：
  1. 仓库**不存在 `0.95` 阶跃硬截断**（现行硬阶跃为 `10000` bp = 100% 与流星爆 15% 友军致死阈值）；
  2. 仓库**不存在护盾 `e > 1` 导数翻负**（现行 [BattleShieldPreviewRules.cs](../../../scripts/systems/battle/rules/BattleShieldPreviewRules.cs) 为纯线性 `estimatedShieldGainBasisPoints * HealWeight / 10000L`）；
  3. 仓库**不存在 `F_cost` 以当前剩余资源 `r_cur` 作分母的除零奇点**（[BattleAiScoreService.Position.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Position.cs) 早已按 `max` 归一化且有 `max <= 0` 守卫）。
- **纳入 Phase 0 立即止血的 4 项严重缺陷（制定方案时活跃，现均已修复）**：
  1. **活体占位格就地改写（违背评估只读红线）**：[BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs) 掩护评估直接对活体 `BattleState` 调用 `SetOccupantsTyped(..., mark_revision: false)` 再 `finally` 还原；
  2. **零隐匿单位仍无条件整图深拷贝**：[BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs) 每次寻路无条件调用 `CreateObservedPreviewState` 触发全图 + 5–9 层格柱重建；
  3. **制定方案时确认的 3 处隐匿信息泄露**：`BattleAiObservationScope` 仅替换 `context.state`/`unit_state` 未重绑 `AiScoreContextAdapter`/`AiQuery`/`AiMovementQuery`，[BattleAiScoreService.Projection.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.Projection.cs) 将隐匿敌军写入决策级缓存污染同回合后续评估；且 [BattleRuntimeModule.Facing.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Facing.cs) 回合末朝向直读活体 `_state` 使 AI 转向隐匿敌人；
  4. **3 处威胁缓存跨单位抗性串味**：`_threatProfileCache` 仅以攻击者 ID 建键，除 `PositionSwap` 外，[BattleAiScoreService.EquipmentDefense.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.EquipmentDefense.cs)（`CoverInterception`）与 [BattleAiScoreService.BattleResources.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.BattleResources.cs) 均误用施法者抗性评估受保护友军。

### 1.2 P1–P8 问题映射与务实收益总览

| 问题编号与核实症结 | v2.1 纠偏后核心代码优化手段 | 复杂度 / 开销变化 | 务实量化收益 |
| :--- | :--- | :--- | :--- |
| **P4** 整图 + 10–18× 格柱克隆、960 技能每动重装、寻路每边全扫 46 单位光环、路径缓存 0/604 命中 | 复用 `ContentSnapshot` 作 L0 + `TerrainTopologyRevision`/`OccupancyRevision` 拆分 + 分级稀疏 CoW（与既有 CoW 方案合轨）+ `DynamicBitPlane` + 双步耗表分别滑窗预烘焙 + 快慢双层寻路 | 预览克隆从 `O(10WH + N)` 降至 `O(\|\Delta U\| + \|\Delta C\|)`；边松弛光环扫描从 `O(N)` 降至 `O(1)` | 立减 ~16% 目录重装战时；280 格 6v40 由 3.08 ms 降至 `< 0.6 ms`；2500 格寻路 `< 0.4 ms` |
| **P8** 10.3k–11.3k 行镜像/投影/Trace 代码（未组件化字段手工同步 7–8 处） | 剩余子态收敛至 `IBattleStateComponent<TSnapshot>` + 不可变 `record` + 沿用仓内落盘 `.Generated.cs` + `--check`（或修正后的 `netstandard2.0` Roslyn 分析器） | 新增状态字段维护点从 7–8 处收敛至 1 处声明 | **务实净删 `2,500`–`4,000` 行**（刚性底座 + `MutationExact` 12+ 哨兵约占 6,000+ 行）；漏字段编译期 100% 拦截 |
| **P1** 15–19 层非传递字典序环、5+ 分叉排序器、4× 护盾/临生差、双生存 100% 共线、命中率半段截断、116× 血池稀释、72 维退化参数 | 加固 `EHP_std` + $C^1$ 凹函数 $\Psi(e)$ + 保留上游联合预期引擎再折算 Milli-TEU + 补全 12+ 非 HP 机制 + 参数化门禁 `CanonicalOrderKey` + 13 维定点原型矩阵 | 排序非传递违例率降至严格全序 `0%`；调参空间由 72 维（29 维默认 0）收敛至 13 维正交整数轴 | 消除候选顺序依赖与跨等级稀释；单次原子切换全栈 Schema/Tuner/BattleSim |
| **P7** 4 套封闭枚举、16 评估器 + 9 Policy、129+2 可变属性评分包（深拷贝漏 3 / 底线漏 ≥8） | 完整硬契约控制层 + 10–12 类正交拓扑生成器 + `.NET 8 [InlineArray(13)]` 零 `unsafe` 评分累加器 + 决策域内物化 `PooledFactTraceBuffer` | 新增战术机制从跨改多套枚举/评估器收敛至单类注册 | 评分包拷贝 `O(1)` 零分配、零 `unsafe`、零漏字段 |
| **P2** 单步贪心、固定骰事后劫持、路径风险无实例去重与步数追踪 | 动态去重路径风险（拆伤害/拦停双语义）+ `(lastDir, straightSteps)` 双路径 + 有预算合法三类 `D=2` 联合规划 | 严守施法锁移与反应边界，仅对 `Top-3/4` 代理锚点展开合法序列 | 打通“移→施 / 0-AP 准备→施 / 技能→合法撤步”连招且不产生规则幻觉 |
| **P3** AoE 预去重误杀、4/7 评估器漏强化、5/7 漏友伤、重复槽仅枚举 4 种模式 | 逆模板投影 + 仅屏障 Bresenham 校验后懒去重 + 完备分桶键 + 序列化重复槽 DP/非分离门禁束搜索 + `PreparedSpell` 前置合法化 + 统一 `EmpowermentExpansionStage` | 地面枚举从 `O(WH)` 降至 `O(\|E_{\text{in}}\| \cdot \|\text{Shape}\|)`；重复槽 `O(\|E_{\text{in}}\| \cdot S^2)` | 100% 恢复裁剪健全性；7/7 技能拓扑补齐装备强化与友伤硬门禁 |
| **P6** 11 套手写小模拟器、3 处威胁缓存抗性串味、地形场全图双倍 Dijkstra | 两级分层四算子 `ITacticalOracle` + 绑定棋盘拓扑/屏障版本与全量防御态的完备缓存键 | 消除评分内层整图克隆与全图无界 Dijkstra | 彻底消除 3 处抗性串味与推/拉/换位脏缓存；单决策精确模拟受硬预算保护 |
| **P5** 观察裂脑（3 处隐匿泄露）、6 谓词 AND FSM、`action_intent="positioning"` 哨兵过载、百单位扎堆 | 入口唯一 `SanitizedBattleView` + 极薄白名单桥接 + Phase 1 即上 Roslyn 禁访守卫 + 完整 9 类 Objective 硬契约 + 阵营级 `IBattleStateComponent` 协同 | 跨激活协同 `O(\|U\|)` 位运算级，评估期零活体写入 | 100% 堵死隐匿泄露与活体改写；阵营协同不再错挂单单位黑板 |

---

## 二、纯 `.NET 8` 高性能状态隔离、动态位平面与双层寻路底座（P4 + P8）

### 2.1 四级缓存生命周期拆分与双 Revision 失效机制

1. **`L0: ProcessImmutableCatalog`（直接复用既有进程快照，零新建副本）**
   - **现状与做法**：进程级不可变内容目录已由 [ContentSnapshot.cs](../../../scripts/systems/content/ContentSnapshot.cs) 冻结发布（涵盖 960 条技能、35 个变体、屏障定义、10 种地面形状偏移表与能力分类）。**无需另建第二套进程目录**；根治 15.97% 开销只需取消 [BattleAiContext.cs](../../../scripts/systems/battle/ai/BattleAiContext.cs) 与 [BattleAiQueryService.cs](../../../scripts/systems/battle/ai/BattleAiQueryService.cs) 在 `ClearRuntimeBindings()` 中清空 `_skillDefinitionsSource`/`_skillDefinitionsById`/`_barrierProfileDefinitionsById`/`_skillRecordCache` 的误操作，跨决策复用不可变引用（仅在 `ContentSnapshot` revision 切换或战斗释放时解绑）。
2. **`L1: BattleTopologyCache`（单场战斗级，绑定 `TerrainTopologyRevision` 惰性刷新）**
   - **关键纠偏**：游戏中**不存在静态 authored 墙/门/闸门**（[BattleEdgeService.cs](../../../scripts/systems/battle/terrain/BattleEdgeService.cs)），且基础地形与格高度在战斗中**动态可变**（[BattleGroundEffectService.cs](../../../scripts/systems/battle/runtime/ground/BattleGroundEffectService.cs) `SetBaseTerrain`/`ApplyHeightDelta`、临时边特征具有到期 TU 且来源死亡即失效）。因此 **L1 绝不能开局永久冻结**。
   - **双 Revision 拆分**：将现行 `BattleState.MovementGeometryRevision` 拆为：
     - `TerrainTopologyRevision`：仅在 `SetBaseTerrain`、`SetHeightOffset`、`ApplyHeightDelta`、`PutTemporaryEdgeFeature`、临时边到期/来源死亡清理或永久障碍变化时递增；
     - `OccupancyRevision`：普通单位移动、生成、移除时递增。
   - **缓存内容**：地表高度 `short[W * H]`、基础地形/阻断边位平面、加固版 `EHP_std`（见 3.1）、按 `(TerrainTopologyRevision, MovementTraitSig, BodySize)` 索引的静态测地场 `MacroNavigationField`（普通单位移动**绝不触发失效**，彻底修复当前 `0/604` 命中率）。
3. **`L2: ActivationSnapshot`（单次 `choose_command` 激活级只读）**
   - **内容**：入口一次性构造的唯一 `SanitizedBattleView`、当前激活单位的**唯一一份 `BattleSkillAvailabilityView`**（合并当前散落 8 处重复 `new BattleSkillAvailabilityService(...).BuildView(...)` 的构建开销）、双步耗预烘焙寻路网格 `ActorNavigationGrid`、L2 实时派生的 `AntiClumpHeatmap` 与 `FactionHasAnyHealingSource` 标志、懒加载分层 `ITacticalOracle`。
4. **`L3: TransientEvalArena`（单次候选评估级池化内存）**
   - **内容**：基数桶队列、`stamp` 数组、`DynamicBitPlane` 缓冲、候选列表与诊断 `PooledFactTraceBuffer`。
   - **生命周期纪律**：全量从 `ArrayPool<T>.Shared` 租借，并在 `ChooseCommand` 最外层 `finally` 统一归还；任何需要返回给调用方的 Trace/结果对象必须在归还池前物化为独立 plain 不可变快照，严禁池化缓冲逃逸决策作用域。

---

### 2.2 与既有设计合轨的分级稀疏 CoW（放弃“零外部签名改动”幻想）

全库 **186 个文件**直接调用 [BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs) 的 `GetUnit`/`GetCell`/`Units`/`Cells` 取得可变对象引用并就地修改，且 `BattleState` 除单位与地格外，还持有 **8 个 `IBattleStateComponent`**（terrain mastery、equipment usage/resources/normal weapon bonuses、bonus step、temporary skill modes、predetermined rolls、moving areas、retaliation）与 **10+ 个非组件可变子态**（`_layeredBarrierStore`、`_temporaryEdgeFeatures`、`_equipmentTargetMarks`、`timeline`、`_objectiveRuntimeState`、`party_backpack_view`、`ally_unit_ids`/`enemy_unit_ids`、`attack_disadvantage_tags`、`_runtimeEdgeFaces`、创建序列号等）。**声称“不改外部签名即可安全读穿”在语义上不成立**——读穿返回父引用必然写穿活体状态，读即克隆则退化为 100% 整图深拷贝。

因此，本规范与仓内已迭代 5 轮的 [detached_preview_copy_on_write_plan.md](./detached_preview_copy_on_write_plan.md) 正式合轨，采用 **Root-Backed Preview Backing + 显式读写分离 + 分级 CoW**：

1. **Phase 0 立即可落的零风险快赢**：
   - [BattleDetachedPreviewState.cs](../../../scripts/systems/battle/rules/BattleDetachedPreviewState.cs) 构造预览态时传 `rebuildColumns: false`（废除每次预览重建 `5–9` 层 [BattleCellState.cs](../../../scripts/systems/battle/core/BattleCellState.cs) 格柱后再 `DuplicateCellColumn` 二次克隆的 `10–18×W×H` 分配；[BattleEdgeService.cs](../../../scripts/systems/battle/terrain/BattleEdgeService.cs) 改为直读 `surfaceCell.current_height`）；
   - 无临时边/高度变更时，预览态只读共享根底层的有效 `_runtimeEdgeFaces`（省去首次查边时重建 `2×W×H` 个 `BattleEdgeFaceState`）；
   - [BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs) 在场上无隐匿单位时直接跳过 `CreateObservedPreviewState`。
2. **核心状态组织（零外部 API 泄漏 + 完整逻辑状态合同）**：
   - 在 `BattleState` 内部引入可空 `_previewBacking`（正式活体战斗为 `null`，零额外存储开销；任何全量副本与嵌套预览均带 backing，通过 `Create`/`Fork` 自动分叉，**只有真实活体战斗允许被借用为根底层**）；
   - **保守私有化与热点读迁移**：保留 `GetUnit`/`GetCell`/`Units`/`Cells` 等遗留可变入口的**先私有化再返回**安全不变量（确保不改写 326 个非热点规则方法也绝不污染活体态）；同时按 [detached_preview_copy_on_write_plan.md](./detached_preview_copy_on_write_plan.md) 清单将**高频只读热路径**（光环收集、网格查询、屏障边界、观察与 LOS）迁至动态解析只读视图（[BattleStateReadView.cs](../../../scripts/systems/battle/core/BattleStateReadView.cs) / `BattleUnitReadView` / `BattleCellReadView`），读穿零拷贝；写路径显式经 `GetUnitForWrite`、`GetCellForWrite`、`GetComponentForWrite<T>`、`GetBarrierStoreForWrite` 触发单对象/单组件 CoW；
   - **完整逻辑查询与所有权安全清理**：`GetUnitIdsTyped`、`ContainsUnit`、`UnitCount`/`CellCount`、`UnitIndex`/`CellIndex` 统一按“删除墓碑 > 本分支覆盖 > 根底层”逻辑合并（`BattleAiMutationSnapshots` 对活体根直接读根容器，防遮蔽误写）；`Remove`/`Clear`/`Dispose` 仅释放本分支拥有对象，绝不清理根底层对象；
   - **诊断期借用纪元守卫（`MAGIC_PREVIEW_BORROW_DIAGNOSTICS`）**：Debug 默认开启、Release 关闭，根底层任何 `BattleState` 级写入口递增 `_rootWriteEpoch`，预览读穿时校验一致性以捕获悬垂借用。

```csharp
// 位于 domain_state（scripts/systems/battle/core/），零 unsafe、满足 MAGICARCH001（沿用项目非 nullable 上下文与 partial 声明）
public partial class BattleState
{
    private BattlePreviewBacking _previewBacking; // 活体态为 null；预览/分支/全量副本非 null
    private uint _rootWriteEpoch;

    // 热点只读入口：零拷贝读穿（删除墓碑 -> 本地覆盖 -> 根底层），Debug 校验借用纪元
    public bool TryGetUnitReadView(StringName unitId, out BattleUnitReadView view)
    {
        if (_previewBacking != null)
        {
            _previewBacking.AssertBorrowEpochUnchanged();
            return _previewBacking.TryResolveUnitReadView(unitId, out view);
        }
        if (_unitsById.TryGetValue(unitId, out BattleUnitState unit))
        {
            view = BattleUnitReadView.FromLive(unit);
            return true;
        }
        view = default;
        return false;
    }

    // 显式写入入口：仅在写前私有化单个单位，确保与根底层/父分支彻底隔离
    public BattleUnitState GetUnitForWrite(StringName unitId)
    {
        if (_previewBacking != null)
        {
            _previewBacking.AssertBorrowEpochUnchanged();
            return _previewBacking.MaterializeUnitForWrite(unitId);
        }
        return _unitsById.TryGetValue(unitId, out BattleUnitState unit) ? unit : null;
    }

    // 组件级 CoW 入口：覆盖 8 个 IBattleStateComponent 及屏障/临时边/目标标记等可变子态
    public TComponent GetComponentForWrite<TComponent>()
        where TComponent : class, IBattleStateComponent
        => _previewBacking != null
            ? _previewBacking.MaterializeComponentForWrite<TComponent>()
            : GetLiveComponent<TComponent>();

    // 兼容未迁移的遗留可变入口：预览模式下保守私有化，杜绝别名写穿活体态
    public BattleUnitState GetUnit(StringName unitId)
        => _previewBacking != null ? GetUnitForWrite(unitId) : GetLiveUnitOrNull(unitId);
}
```

---

### 2.3 无定长上限 `DynamicBitPlane` 与严格限域的 8×8 活跃空间索引

1. **`DynamicBitPlane`（完全可行，纯托管 `.NET 8` SIMD）**：
   - 基于 `ArrayPool<ulong>.Shared` 租借 `wordCount = (bitCapacity + 63) >> 6` 个 `ulong`（`50×50 = 2500` 格仅占 40 个 `ulong` = 320 B，`128` 单位仅占 2 个 `ulong`），用 `Vector<ulong>` 加速按位运算与 `BitOperations.PopCount` 计数，替代 [BattleAiMoveToRangeCandidateEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeCandidateEvaluator.cs) 中每次堆分配 `new ulong[_laneCount]` 的手写掩码。
   - 所有租借必须由 `L3: TransientEvalArena` 或显式 `using` 作用域管理，防止异常路径泄漏池数组。
2. **8×8 空间宏块严格限域（严禁裁剪寻路图）**：
   - **纠偏原因**：仓库技能 `range_value` 实测最大 **12**（叠加 AoE 半径可达 14–16 格，横跨 2–3 个 8×8 块）；且 `Escape`（边缘出口）、`Escort`/`Intercept`（跨图路线）、`Control`（边缘占领区）、`NodeOperation`（离散节点）、隐匿线索搜寻与 U 型绕路天然跨越交战团外围，硬裁剪寻路图会截断唯一合法通路。
   - **正确边界**：8×8 宏块**仅用于局部 AoE / 伤害 / 光环候选空间索引裁剪**，且活跃块集合必须显式并入：交战单位所在块 + Objective 锚点块 + 最后目击线索块 + 按当前单位最大射程与 AoE 半径外扩的包围块。

---

### 2.4 修正版 5 档体型预烘焙步耗表 + 防堵死快慢双层寻路

针对 [BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs) 每边松弛堆分配且经 [BattleEquipmentAttackModifierResolver.Movement.cs](../../../scripts/systems/battle/runtime/equipment/BattleEquipmentAttackModifierResolver.Movement.cs) 全表排序扫描 46 单位光环的 2.58 ms 瓶颈，以及 6 处绕过主寻路服务的野生 BFS / 无缓存寻路（4 处手写队列：[BattleAiActionEvaluatorUtilities.cs](../../../scripts/systems/battle/ai/BattleAiActionEvaluatorUtilities.cs)、[BattleAiMoveToAdvantageActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToAdvantageActionEvaluator.cs)、[BattleAiMoveToMultiUnitSkillPositionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToMultiUnitSkillPositionEvaluator.cs)、[BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs)；2 处直调无缓存 `BattleGridService`：[BattleAiMoveToRangeActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs)、[BattleAiScoreService.TerrainFields.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.TerrainFields.cs)），按以下纠偏规则重构：

#### 1. 激活初一次预烘焙 `ActorNavigationGrid`（严格同源，修复单表 3 项规则冲突）
在单位激活入口执行 1 次 `O(WH + |U_aura|)` 零分配预烘焙：
- **双步耗表分离（修复起/终点光环混用）**：源码规则中，基础地形与限时地形场费按**终点 `to`** 求值，而移动光环按**起点 `from`** 求值并与单位自身状态按 `DoesNotStackWithStatusIds` 非加性合并（[BattleEquipmentMovementCostRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentMovementCostRules.cs)）。因此必须烘焙两张扁平数组：
  - `ushort[] DestTerrainCost`（按终点锚点索引）；
  - `short[] OriginStatusAuraDelta`（单次散射场上活跃移动光环并按非加性语义与自身状态合并，按起点锚点索引）。
  - 寻路松弛边权公式：`stepCost(from -> to) = Math.Max(1, DestTerrainCost[to] + OriginStatusAuraDelta[from])`。
- **多格体型（`1×1`–`5×5`）分别滑窗后再相加（修复 `max(base)+max(timed) != max(base+timed)`）**：源码 [BattleMovementService.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.cs) 与 [BattleTerrainEffectSystem.cs](../../../scripts/systems/battle/terrain/BattleTerrainEffectSystem.cs) 在 $S\times S$ 脚印内分别取最大基础地形费与最大限时地形费再相加。对 `S > 1` 必须先分别对 `BaseTerrainCost` 和 `TimedTerrainDelta` 运行二维行列单调队列滑窗，再令 `DestTerrainCost[anchor] = MaxBase[anchor] + MaxTimed[anchor]`。
- **补齐格级与定向边级位平面（修复 1×1 格掩码丢失边约束）**：
  - `CanPassAnchorMask` / `CanStandAnchorMask`：除合并可见敌方阻挡与友军可穿不可停（`IgnoreUnitObstacles` 需严格区分穿过与落脚，且**严禁把未观测的隐匿敌人写入阻挡掩码**，见 [BattleMovementQueryService.cs](../../../scripts/systems/battle/runtime/queries/BattleMovementQueryService.cs)）外，还必须并入 $S\times S$ 脚印**内部阻断边与内部高差 `> 1`** 的滑窗校验结果（[BattleGridService.cs](../../../scripts/systems/battle/terrain/BattleGridService.cs)）；
  - **`CanStepEastMask` / `CanStepSouthMask` 体型定向边位平面**：预聚合跨步前缘 $S$ 条边的 `!BlocksMove && (dh <= 1 || (hasClimb && EdgeIsClimbableBetween))`（顺带修复现行 `BattleMovementQueryService` 漏检 `climb` 标签的缺陷），以及分层屏障穿越边标记（[BattleBarrierBoundaryRules.cs](../../../scripts/systems/battle/rules/BattleBarrierBoundaryRules.cs)）。
  - 常规 4 向正交寻路（朝向零消耗）全程退化为纯数组下标与位测试；仅启用相位穿墙时切换至 `(cell, wallsRemaining)` 扁平状态数组（匹配 [BattleGridService.Spatial.cs](../../../scripts/systems/battle/terrain/BattleGridService.Spatial.cs)）。

#### 2. 快慢双层寻路（确保 A* 容许性与本回合合法性严格隔离）
- **慢层 `MacroNavigationField`（L1 按 `(TerrainTopologyRevision, MovementTraitSig, BodySize)` 缓存）**：
  - 忽略动态单位占位，使用 `ArrayPool` 基数桶队列跑多源反向 Dijkstra 产出静态测地距离 $D_{\text{macro}}(c)$。
  - **容许性纠偏**：若单位携带降低地形步耗至 `1` 的装备地形豁免（[BattleTerrainRules.cs](../../../scripts/systems/battle/terrain/BattleTerrainRules.cs)），`MovementTraitSig` 必须纳入地形豁免签名（或采用豁免后下界步耗构建启发场），杜绝高估步耗破坏 A* 容许性。
- **快层有界动态寻路**：
  - **本回合机动圈**：在 `MovePoints` 预算内跑零分配有界 Dijkstra（带 `stamp` 防清空），**严禁在本回合合法移动路径中混入友军软代价 $\Delta_{\text{crowd}}$**（执行期友军占位为硬不可停约束），落脚点严格受 `CanStandAnchorMask` 门禁。
  - **跨回合长距机动**：以 $h(c) = D_{\text{macro}}(c)$ 运行有界 A*（最大展开节点上限 `384`）；仅在跨回合远端规划阶段对远端友军占据格赋予有限拥挤软代价 $\Delta_{\text{crowd}}$（本回合截断落脚格仍严格校验 `CanStandAnchorMask`），彻底解决窄桥拥堵死锁。
- **统一收口**：清退上述 6 处 AI 侧野生寻路绕过点，全部收敛至 `ActorNavigationGrid` 查询接口。

---

### 2.5 P8 状态镜像减税与确定性代码生成（修正工具链与净删上限）

1. **现状与不可删减底座精确盘点**：
   - `10.3k` 行口径对应：AI 镜像/守卫/投影/Trace 15 文件（7,750 行）+ `scripts/enemies/` Trace 4 文件（1,177 行）+ [BattleUnitState.Codec.cs](../../../scripts/systems/battle/core/BattleUnitState.Codec.cs) 族（1,180 行）+ `BattleObjectiveRuntimeCodec`（105 行）+ `BattleDetachedPreviewState`（90 行）= **10,302 行**（若含 `BattleRuntimeModule.AiTrace` 等扩展项共 11,330 行）。
   - **刚性底座约 `6,000+` 行无法通过简单反射/代码生成消除**：`StableValue`/`Diff` 引擎（833 行）+ Guard/PayloadGuard/DecisionResult（1,543 行）+ Trace/ScoreProjection 业务格式（~2,285 行）+ Godot Variant strict 协议 `UnitCodec`（1,180 行）+ [BattleAiMutationSnapshots.cs](../../../scripts/systems/battle/ai/BattleAiMutationSnapshots.cs) 中 **12+ 类显式 `<missing-*-owner>` 畸形/raw/null 诊断哨兵**（被 5,630 行 [run_battle_ai_mutation_guard_regression.cs](../../../tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs) 强锁）。
   - **务实净删目标**：将剩余未组件化状态收敛至 `IBattleStateComponent<TSnapshot>` + 生成 `DuplicateForPreview` / 常规 `StableProjection` / `ComputeStateFingerprint`，净裁撤目标从不切实际的 `> 7,500 行` 修正为 **`2,500`–`4,000` 行**（若项目明文裁定降级 `MutationExact` 畸形哨兵契约，才可进一步逼近 `5,000+` 行，见附录 B）。
2. **工具链与架构门禁合规路径（纠偏 v2.0 两项失实前提）**：
   - **依赖纠偏**：`.NET 8 SDK` 不向 `netstandard2.0` 分析器提供 `Microsoft.CodeAnalysis.CSharp` 框架引用。任何新增分析器/守卫（如 Phase 1 禁访 `BattleState` 的 `DiagnosticAnalyzer`）必须直接复用 [Magic.ArchitectureAnalyzers.csproj](../../../tools/architecture/Magic.ArchitectureAnalyzers/Magic.ArchitectureAnalyzers.csproj) 的既有模式：`TargetFramework=netstandard2.0` + `IsRoslynComponent=true` + NuGet `<PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="4.8.0" PrivateAssets="all" />`（零 `.nupkg` 入 Git，在 `magic.csproj` 增加 `<Compile Remove>` 并放 `.gdignore`）。
   - **解决架构门禁对内存生成树失明**：[LayerDependencyAnalyzer.cs](../../../tools/architecture/Magic.ArchitectureAnalyzers/LayerDependencyAnalyzer.cs) 设为 `GeneratedCodeAnalysisFlags.None`，且 [ArchitectureConfiguration.cs](../../../tools/architecture/Magic.ArchitectureAnalyzers/ArchitectureConfiguration.cs) 对无磁盘路径的内存生成树返回 `null`，纯内存 `IIncrementalGenerator` 会静默绕过 `MAGICARCH001` 分层检查！因此**状态镜像代码生成优先沿用仓内已验证的确定性落盘范式**（参考 [equipment_ability_contract_codegen/README.md](../../../tools/equipment_ability_contract_codegen/README.md) 与 [EquipmentAbilityContractCodegen.targets](../../../tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets)）：确定性生成落盘 `*.Generated.cs` + `.editorconfig` 设 `generated_code = false` 让 `Magic.ArchitectureAnalyzers` 全量审查 + MSBuild `--check` 门禁校验同步；同时确保任何被 [Magic.ContentJsonValidation.Cli.csproj](../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj) 链接的纯 CLR 文件**绝不依赖**仅挂载于 `magic.csproj` 的生成器，且严格禁止跨层 `partial`（`MAGICARCH002`）。

---

## 三、双尺度 Milli-TEU 效用核、严格全序安全键与 13 维定点原型（P1 + P7）

### 3.1 双尺度战术等效效用（Dual-Scale Milli-TEU）数学体系

建立全局统一的定点整数效用单位 **毫-TEU（`1 TEU = 1000 Milli-TEU`）**，消除跨 1–20 级血池稀释（当前 101 敌人模板 HP 从 Lv1 普通 `6 HP` 跨至 Lv20 普通 `253 HP`、大型非 Boss 精英 `hill_giant 492 HP`、Boss `red_dragon 696 HP`，跨度 116×）、护盾/临时生命 4× 权重差、双生存紧急度 100% 共线与命中率半段截断。

#### 1. 抗畸变标准血量基准 $\text{EHP}_{\text{std}}$
- 在战斗第 0 帧计算并存于 `L1`：利用 [EnemyBattleEquipmentProjectionService.cs](../../../scripts/systems/battle/rules/EnemyBattleEquipmentProjectionService.cs) 已映射的 `boss_target` 标记识别 Boss（HP 派生口径对齐 [EnemyTemplateProjectionRules.cs](../../../scripts/enemies/definitions/EnemyTemplateProjectionRules.cs)），**排除 Boss、召唤物与 1-HP 物件**，并对 `BodySize >= Large` 的多格精英按单格等效血量归一化（防止 2×2 体型 4× 血量放大在小规模遭遇中拉偏中位数），取截尾中位数；若非 Boss 集合为空，安全回退至 $\min(\min_u \text{MaxHP}_u, \text{StdHp}(\bar{L}))$ 的正值。
- 当多波次增援改变战场主体构成时，允许在**波次入场边界**显式刷新一次 `EHP_std`（常规单波战斗全程冻结，防杂兵阵亡引发尺度漂移）。

#### 2. 全源角色威胁乘子 $\omega_{\text{role}}(u)$（零 ID 硬编码）
- 修复现行仅读 `GetKnownActiveSkillsViewTyped()` 的盲区：改为从 L2 的 [BattleSkillAvailabilityService.cs](../../../scripts/systems/battle/runtime/queries/BattleSkillAvailabilityService.cs) 读取单位全部可用能力（含**装备授予技能**与**临时/准备技能**），并叠加**装备被动防守 / 减伤光环 / 吞法**角色特征：
$$\omega_{\text{role}}(u) = 1 + w_{\text{dps}}\hat{D}(u) + w_{\text{heal}}\hat{H}(u) + w_{\text{ctrl}}\hat{C}(u) + w_{\text{sum}}\hat{S}(u) + w_{\text{prot}}\hat{P}_{\text{equip}}(u) + w_{\text{obj}}\mathbb{I}_{\text{obj}}(u)$$

#### 3. 全局 $C^1$ 严格凹饱和生存函数 $\Psi(e)$（补齐临时生命不叠加口径）
- 有效生命比定义为：
$$e = \frac{\text{HP} + \text{Shield} + \gamma_{\text{dur}}\text{TempHP}}{\text{MaxHP}}, \quad \gamma_{\text{dur}} \in [0.8, 1.0]$$
- 授予临时生命计算边际收益时，严格遵循现行**同池 `max` 覆写不叠加**语义（`TempHP_after = max(TempHP_before, granted)`），且护盾与临时生命并存时在同一 `e` 轴上计算连续边际差分 $\Psi(e_1) - \Psi(e_0)$。
- 取 $\kappa_s = 0.25$：
$$\Psi(e) = \begin{cases} (1 - \kappa_s)(2e - e^2) + \kappa_s e, & 0 \le e \le 1 \\ 1 + \kappa_s \ln(e), & e > 1 \end{cases}$$
在 $e = 1$ 处 $\Psi(1)=1$、$\Psi'_-(1)=\Psi'_+(1)=0.25>0$ 连续可微，$e>1$ 导数恒正且平滑递减，自然统一治疗、护盾与临时生命的优先级，并彻底废除原版 100% 共线的双生存紧急度叠加。

#### 4. 双尺度生命价值换算与“上游联合投影 → Milli-TEU 估值消费层”边界（关键纠偏）
- 单目标状态从 $e_0 \to e_1$ 的基础价值融合相对生命压制与绝对当量：
$$v_{\text{hp}}(u; e_0 \to e_1) = \omega_{\text{role}}(u)\left[\alpha_{\text{rel}}\big(\Psi(e_0) - \Psi(e_1)\big) + (1 - \alpha_{\text{rel}})\frac{\text{EHP}_0 - \text{EHP}_1}{\text{EHP}_{\text{std}}} + \beta_{\text{kill}}\mathbb{I}(e_1 = 0)\right]$$
- **严禁以朴素 `O(K)` 逐目标独立循环替代上游联合预期引擎**：现行源码存在 **9 处跨目标 / 序列化耦合**（[BattleSkillExpectedOutcomeCalculator.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.cs)：①装备近战充能跨目标变更、②装备掩护/转移共享拦截池、③`SequentialLineHit` 到达概率链、④`LineThroughAttack` 终点骰数依赖中段命中分布、⑤`DirectionalPiercing` 衰减链、⑥`RandomChain` 击杀缩池、⑦[BattleAiScoreService.ForcedMove.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.ForcedMove.cs) `WindPush` 由远及近碰撞仿真、⑧`ResourceSiphon` 共享施法者缺失蓝上限、⑨`TerrainFields` 顶替旧场）以及**四档分级豁免即死（`GradedSaveExecute`）**和**多段致死拦截（`FatalInterceptProbabilityBasisPoints`/`ExpectedSurvivalHp`）**。
- **正确职责分层**：由现有上游联合预期引擎（[BattleSkillExpectedOutcomeCalculator.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.cs) 及专项规则预览）产出每名受影响单位的**精确边际结果分布**（保留上述 9 处耦合、四档分级豁免与多段致死拦截），再交由 Milli-TEU 估值层按各分支概率 $P_{k,b}$ **全段对称折算**伤害、破盾、控制、位移与附加效果（彻底修复现行后段 25+ 特征未乘命中率的截断偏差）。

#### 5. $R_{\max}$ 归一化资源与延迟结算成本 $F_{\text{cost}}$（补齐蓄力成本）
$$F_{\text{cost}} = \eta_{\text{context}} \cdot \left[ c_1 \frac{\Delta r}{R_{\max}} + c_2 \max\left(0, \tau_{\text{low}} - \frac{r_{\text{cur}} - \Delta r}{R_{\max}}\right)^2 + c_{\text{delay}} \frac{\text{DelayedResolutionTu}}{\text{TurnScaleTu}} \right]$$
- 统一覆盖 MP、体力（含蓄力动态体力 `BattleWindupQuote`）、斗气与装备战斗资源；显式纳入蓄力延迟结算 `DelayedResolutionTu` 的时间与被打断风险；达成斩杀或解除己方必死危机时赋予 $\eta_{\text{context}} = 0.15$ 豁免。

#### 6. 全量非直接 HP 战斗机制统一换算表（补齐 12+ 现存遗漏机制）
| 机制类别 | 毫-TEU 定量折算语义（与正式规则同源） | 投递通道 |
| :--- | :--- | :--- |
| **复活（`HealFatalDeadOnly`）** | **严禁按 `DeltaHp=1` 折算**！独立按恢复后单位的标准有效战力 $\omega_{\text{role}}(u) \cdot (\text{BaseReviveTeu} + \text{PostReviveHpRatio}) \cdot (1 - \text{ImmediateReDeathRisk})$ 定价 | `AllySustain` |
| **吞法（`BattleEquipmentSpellAbsorption`）** | 被吸收伤害清零外，额外扣减**资敌充能负项**（反映敌方 `stored_spell_energy` 解锁反击的期望代价） | `DirectOffense` / `SelfSurvival` |
| **来源状态提前结算（`AdvanceStatusTicks`）** | 延续 [BattleSkillExpectedOutcomeCalculator.TargetMetrics.cs](../../../scripts/systems/battle/rules/BattleSkillExpectedOutcomeCalculator.TargetMetrics.cs) 契约：扣除已自然发生的 `RetimedDamage` 防重复计分，仅计**提前破盾 / 提前斩杀 / 提早减员**的时序增量 | `DirectOffense` / `KillConfirm` |
| **硬控 / 打断 / 绊线 / 减速 / 随机状态池 / 净化** | 硬控与随机状态池（`SaveFailureStatusOutcomes`）均按正式豁免失败概率加权行动/移动损失；`CleanseHarmful` 按被清除有害状态的剩余控制/持续伤害当量计正值 | `ControlDisrupt` / `AllySustain` |
| **装备耐久削减 / 摧毁** | 复用 `BattleEquipmentDurabilityPreviewData` 的预期耐久损失与摧毁概率折算敌方战力折损 | `ControlDisrupt` / `DirectOffense` |
| **剥离 7 层有序屏障色层** | 破除当前外层后，经 `ITacticalOracle` 测算本轮后续友军对屏障后敌人的新增可达伤害期望 | `ControlDisrupt` / `TeamSynergySetup` |
| **战场召唤物生成** | $\omega_{\text{role}}(\text{sum}) \cdot \gamma_{\text{ttl}} \cdot \frac{\text{EHP}_{\text{sum}}}{\text{EHP}_{\text{std}}} + \text{驻场牵制当量}$ | `BattlefieldZone` |
| **嘲讽 / 逐段格挡 / 锁向侧背 / 装备防守 / 受击劣势 / 远程与法术反应** | 经分层 `ITacticalOracle` 测算下一轮敌方多代表技能包络对己方团队的期望净减伤与反击伤害期望 | `SelfSurvival` / `AllyProtection` |
| **友军接力易伤 / 协同攻击 / 指令支援 / 敌方治疗抑制 / 装备光环** | 经 `QueryAllyRelayMilliTeu` / `QueryEnemyHealSuppressionMilliTeu` 与装备协同/光环投影折算至目标下动前的净增伤、禁疗减补与团队收益 | `TeamSynergySetup` / `AllyProtection` |
| **缉捕标记 / 伏击潜行 / 装备战斗资源 / 吸蓝回蓝 / 洞察退蓝 / 仪式攻击** | 复用各自正式预览数据（`HuntCapture` 含维持 >=2 点防守约束、`Ambush` 潜行增益、`BattleResources` 充能/过载与冷却中断、吸蓝回蓝按 `R_max` 折算、仪式攻击按延迟+爆发折算） | `TeamSynergySetup` / `ResourceConservation` |
| **地形场封路接触 / 烟雾黑暗与沙尘射线劣势** | 经 `QueryZoneAndAuraDelta` 合并入格接触伤与拦停期望 + 绕路新增步耗折算 + 完整 footprint 射线命中折损（单次计权） | `BattlefieldZone` |

> **显式策略层边界**：`PrepareRoll`（0 费二阶期望改写）、强制模态 `ChoosingBonusStep`、`Objective` 专属行动（含 `NodeOperation`/`Control`/`Escape`）、`Observation` 隐匿搜寻与装备可选侧步 `MovementFollowup`，保留在单动作 Milli-TEU 之外的**硬契约/组合策略层**（见第 4.2、5.3 节），不强行扭曲为单动作瞬时 HP 差。

---

### 3.2 严格全序三层比较键 `CanonicalOrderKey`（修复硬门禁与必死反击冲突）

废除 [BattleAiCandidateOrdering.cs](../../../scripts/systems/battle/ai/BattleAiCandidateOrdering.cs) 15–19 层非传递字典序（因 `HasPostActionThreatProjection == false` 跳过比较可构造 `A > B > C > A` 环）以及现行 **5+ 套分叉排序器**（`BattleAiScoreOrdering`、`MoveToRangeScoreOrdering`、`BattleAiMoveToMultiUnitSkillPositionEvaluator`、`BattleAiMoveToAdvantageActionEvaluator` 等），统一为唯一严格全序键：

```csharp
public readonly record struct CanonicalOrderKey(
    byte ViolatesProtectedAlly,           // 第1层-A: 0=合规, 1=违背受保护NPC/硬保护契约
    byte ExceedsAllowedAllyFatalGate,     // 第1层-B: 0=(ExpectedAllyFatalPermille <= AllowedAllyFatalPermille), 1=超限
    int ExcessAllyFatalPermille,          // 第1层-C: 超限时的超额期望友军致死千分比（越小越优；未超限时固定为0）
    byte SelfLethalTransitionPenalty,     // 第1层-D: 0=安全或已处于必死态(允许反击换伤), 1=从安全主动踏入必死(!preLethal && postLethal), 2=确定性自杀(地形/反伤自毙)
    long TotalMilliTeu,                   // 第2层:   13维定点原型加权总效用（所有候选强制具备一致威胁投影基准，杜绝跳平环）
    int NegWastedTargetSlots,             // 第3层-A: -浪费的有效目标槽位数
    int NegApCost,                        // 第3层-B: -消耗AP
    int NegEffectiveMoveCost,             // 第3层-C: -消耗有效移动步耗
    ulong DeterministicCommandId          // 第3层-D: 动作拓扑+稳定目标ID+坐标生成的唯一确定性哈希
) : IComparable<CanonicalOrderKey>
{
    public int CompareTo(CanonicalOrderKey other)
    {
        int c = other.ViolatesProtectedAlly.CompareTo(ViolatesProtectedAlly);
        if (c != 0) return c;
        c = other.ExceedsAllowedAllyFatalGate.CompareTo(ExceedsAllowedAllyFatalGate);
        if (c != 0) return c;
        c = other.ExcessAllyFatalPermille.CompareTo(ExcessAllyFatalPermille);
        if (c != 0) return c;
        c = other.SelfLethalTransitionPenalty.CompareTo(SelfLethalTransitionPenalty);
        if (c != 0) return c;

        c = TotalMilliTeu.CompareTo(other.TotalMilliTeu);
        if (c != 0) return c;

        c = NegWastedTargetSlots.CompareTo(other.NegWastedTargetSlots);
        if (c != 0) return c;
        c = NegApCost.CompareTo(other.NegApCost);
        if (c != 0) return c;
        c = NegEffectiveMoveCost.CompareTo(other.NegEffectiveMoveCost);
        if (c != 0) return c;
        return other.DeterministicCommandId.CompareTo(DeterministicCommandId);
    }
}
```

- **门禁纠偏说明**：
  1. **参数化友军致死阈值**：`AllowedAllyFatalPermille` 默认 `0`，但允许 `UseUnitSkillActionDefinition` / `UseGroundSkillActionDefinition` 的 `AllowFriendlyLethal`、`BattleAiMeteorFriendlyFireProfile.Reckless` 与流星爆 `150` 千分比（15%）策略显式放宽，避免 1‰ 暴击友伤误杀既有流星爆/鲁莽策略回归；
  2. **保留必死反击契约**：匹配 [BattleAiSafetyGate.cs](../../../scripts/systems/battle/ai/BattleAiSafetyGate.cs) 语义——`SelfLethalTransitionPenalty` 区分“确定性自杀（2）”、“安全→必死主动送死（1）”与“本已必死（0，允许继续反击换伤）”，防止濒死单位退化为发呆；
  3. **零非传递环**：所有候选必须统一计算或显式置零 `SelfSurvival` 威胁基线，严禁在比较器中因某一方缺字段而跳过返回 `0`。

---

### 3.3 13 维定点原型矩阵、零 `unsafe` 双载体评分包与 Schema 原子切换面（P7）

1. **13 维正交定点整数通道（单位：千分比 `Permille`，基准 `1000 = 1.0×`，无缝复用现有纯整数模拟覆盖通道）**：
   `DirectOffense`、`KillConfirm`、`ControlDisrupt`、`AllySustain`、`SelfSurvival`、`AllyProtection`、`FriendlyFirePenalty`、`BattlefieldZone`、`TeamSynergySetup`、`ObjectiveProgress`、`PositioningMobility`、`ResourceConservation`、`StickinessAntiOsc`。
   - **架构落位**：新 13 维原型与权重定义必须落入 **`content_definition`**（如 `scripts/enemies/definitions/`），满足 [layer_rules.json](../../../tools/architecture/layer_rules.json) 中 `domain_runtime` 禁止引用 `content_authoring` 的零豁免约束（现行 `BattleAiScoreProfile.cs` 属 `content_authoring`，不得由 `battle/ai/` 直引）。
2. **安全 `.NET 8 [InlineArray(13)]` 双载体结构（彻底替换无法编译的 `fixed long _channels[13]`）**：
   - 取代 [BattleAiScoreInput.cs](../../../scripts/systems/battle/ai/BattleAiScoreInput.cs) 的 129+2 个可变属性，根除 [BattleAiDecisionResult.cs](../../../scripts/systems/battle/ai/BattleAiDecisionResult.cs) 深拷贝漏 3 字段与 [BattleAiGroundSkillActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs) 价值底线白名单漏 ≥8 字段的历史缺陷：

```csharp
using System.Runtime.CompilerServices;

public enum BattleAiUtilityChannel : byte
{
    DirectOffense = 0, KillConfirm = 1, ControlDisrupt = 2, AllySustain = 3,
    SelfSurvival = 4, AllyProtection = 5, FriendlyFirePenalty = 6, BattlefieldZone = 7,
    TeamSynergySetup = 8, ObjectiveProgress = 9, PositioningMobility = 10,
    ResourceConservation = 11, StickinessAntiOsc = 12,
    Count = 13
}

[InlineArray((int)BattleAiUtilityChannel.Count)]
public struct ChannelBuffer13
{
    private long _element0;
}

// 纯安全托管值类型（104 B 栈布局、零堆分配、赋值即 O(1) 完整拷贝、无需 AllowUnsafeBlocks）
public struct ChannelAccumulator
{
    private ChannelBuffer13 _channels;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(BattleAiUtilityChannel ch, long milliTeu) => _channels[(int)ch] += milliTeu;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly long Get(BattleAiUtilityChannel ch) => _channels[(int)ch];

    // 价值底线判定：排除 StickinessAntiOsc 等纯决胜微调通道，防零战术收益技能被黏性分放行
    public readonly bool HasAnyPositiveTacticalValue()
    {
        for (int i = 0; i < (int)BattleAiUtilityChannel.StickinessAntiOsc; i++)
            if (_channels[i] > 0) return true;
        return false;
    }

    public readonly long ComputeWeightedTotal(in ArchetypeWeightMatrix13 weightsPermille)
    {
        long total = 0;
        for (int i = 0; i < (int)BattleAiUtilityChannel.Count; i++)
            total += (_channels[i] * weightsPermille[i]) / 1000L;
        return total;
    }
}
```

   - **冷路径 `PooledFactTraceBuffer` 生命周期硬约束**：仅在诊断 Trace 开启或为最终 Top-3 候选生成解释时记录细粒度因子；在归还 `ArrayPool` 前必须经 `BattleAiDecisionResult.Capture` 物化为独立不可变 plain 快照，确保满足决策生命周期与租约回归。
3. **72→13 维单次原子内容契约切换精确冲击面（在 Phase 2 与哨兵清理/连续调制合并一次性交付）**：
   - **严格 Schema (2)**：[enemy_ai_brains.schema.json](../../../data/schemas/content/enemy_ai_brains.schema.json)、[battle_sim_profiles.schema.json](../../../data/schemas/content/battle_sim_profiles.schema.json)（同步校验导出脚本 byte-exact 一致）；
   - **内容 DTO / 解析 / 投影 / 校验 (9，其中前 5 个纯 CLR 文件链接进 `TreatWarningsAsErrors=true` 的 [Magic.ContentJsonValidation.Cli.csproj](../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj))**：[EnemyContentJsonContracts.cs](../../../scripts/systems/content/enemies/EnemyContentJsonContracts.cs)、[EnemyContentJsonImportParser.cs](../../../scripts/systems/content/enemies/EnemyContentJsonImportParser.cs)、[EnemyContentJsonAuthoringDomains.cs](../../../scripts/systems/content/enemies/EnemyContentJsonAuthoringDomains.cs)、[EnemyContentImportValidator.Rules.cs](../../../scripts/systems/content/enemies/EnemyContentImportValidator.Rules.cs)、[BattleSimJsonContent.cs](../../../scripts/systems/content/battle_sim/BattleSimJsonContent.cs)，以及仅编入 `magic.csproj` 的 [EnemyContentDefinitionProjector.cs](../../../scripts/systems/content/enemies/EnemyContentDefinitionProjector.cs)、[BattleAiScoreProfileDefinition.cs](../../../scripts/enemies/definitions/BattleAiScoreProfileDefinition.cs)、[BattleAiScoreProfile.cs](../../../scripts/systems/battle/ai/BattleAiScoreProfile.cs)、[BattleAiScoreProjection.cs](../../../scripts/systems/battle/ai/BattleAiScoreProjection.cs)；
   - **生产 JSON (17)**：4 个 `data/configs/json/battle_sim/profiles/*.json`（原硬写 75 旧字段与 transition patches）+ 13 个 `data/configs/json/enemies/brains/*.json`；
   - **BattleSim 与生成门禁 C# (9)**：[BattleSimOverrideApplier.cs](../../../scripts/systems/battle/sim/BattleSimOverrideApplier.cs)、[BattleSimTuningParameterCatalog.cs](../../../scripts/systems/battle/sim/BattleSimTuningParameterCatalog.cs) 等 7 文件 + [SkillGenerationBattleSimGate.cs](../../../scripts/systems/battle/sim/generation/SkillGenerationBattleSimGate.cs) 与 [EquipmentClosureGenerationBattleSimGate.cs](../../../scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimGate.cs)（重标定阈值）；
   - **Python Tuner 工具链 (16)**：[score_weight_space.json](../../../tools/battle_sim_tuner/score_weight_space.json) 及 `tools/battle_sim_tuner/` 下 15 个脚本；
   - **回归测试**：22+ 个评分/排序/覆盖强耦合测试 + 34 个断言 FSM 字段的测试同步更新契约，~65 个 AI 行为回归全量复核标定。

---

## 四、面向真实规则的健全分层搜索与有预算 `D=2` 联合规划（P2 + P3）

### 4.1 五项健全空间与组合裁剪规则（修正 LOS、分桶、DP 与强化截断）

1. **逆模板投影 + 仅按真实屏障规则校验后懒去重（修复 AoE 误杀与 Supercover 错配）**
   - **严禁对普通地面 AoE 统一加 Supercover LOS 校验**：源码 [BattleGroundSkillValidationService.cs](../../../scripts/systems/battle/runtime/ground/BattleGroundSkillValidationService.cs) 对普通地面 AoE 即使 `RequiresLos=true` 也**只检验 7 层屏障的 2D Bresenham 裁剪**（[BattleBarrierGeometryService.cs](../../../scripts/systems/battle/rules/BattleBarrierGeometryService.cs)），不运行 [BattleSkillLineOfSightRules.cs](../../../scripts/systems/battle/rules/BattleSkillLineOfSightRules.cs) 的 Supercover（Supercover 仅适用于明确声明的锁向/复活/切背/`NearbyUnits`/烟雾与沙尘射线劣势）。
   - **逆投影与多格选区覆盖**：10 种 `BattleAreaPattern`（[BattleTypedEnums.cs](../../../scripts/systems/battle/_interop/BattleTypedEnums.cs)）常规单中心技能以 `DynamicBitPlane` 围绕射程内有效目标反向展开；对 **`Line2` / `Square2` / `CoordPair` 多格选区**（如 `mage_portal_step`）单独走多格选区生成器，不硬塞入单格逆模板。
   - **完备防误杀分桶键**：去重必须发生在精确合法性校验**通过之后**，且仅在满足以下全部条件时才允许同桶去重：
     - 不含中心相对位移（`pull_toward_coord`/`knockback`/`wind_push`）且无 `DistanceReference == TargetCoord` 位置敏感评分；
     - 不启用 `allow_ground_control_supplement_partial_hits`（地形控场补格会令同命中集产生不同封路价值）；
     - 桶键完整包含：`OrderedHitUnits` + **完整定向几何签名**（涵盖 `Cone`/`NarrowCone`/`FrontArc`/`Line`/`TargetVectorPerpendicular` 90° 旋转及变长 `CasterTargetVectorLine`，见 [BattleAreaDirectionRules.cs](../../../scripts/systems/battle/rules/BattleAreaDirectionRules.cs)、[BattleTargetCollectionService.cs](../../../scripts/systems/battle/runtime/skills/BattleTargetCollectionService.cs)）+ **双屏障裁剪掩码**（[BattleBarrierService.cs](../../../scripts/systems/battle/runtime/barriers/BattleBarrierService.cs) 独立裁剪 `unitEffects` 与 `terrainEffects`）。
2. **多意图稀疏空地候选生成器（删去不存在的建墙技能，补齐多格射线阻断）**
   - 生产无主动建墙技能（临时边特征仅 1 条装备命中裂隙墙且 `blocks_los: false`）。空地生成面向地形场、烟雾、沙尘与召唤，提取 `<= 16` 个高价值锚点：①敌军接近走廊 `MacroNavigationField` 咽喉格；②敌远程核心对己方核心**完整多格 footprint 全部 Supercover 射线**（[BattleTerrainAttackDisadvantageRules.cs](../../../scripts/systems/battle/rules/BattleTerrainAttackDisadvantageRules.cs)）的共享中段阻断格；③交战目标 1–2 格战术邻接环代表点；④隐匿搜寻严格求交 `最后目击扩散圈 ∩ 可达搜寻射程` 的质心与边界点。
3. **重复目标有序槽位（`[A, A, B]`）序列化背包 DP + 完备非分离束搜索门禁**
   - 现状 [BattleAiMultiUnitSkillEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiMultiUnitSkillEvaluator.cs) 仅枚举全聚焦与 3 组轮转。
   - **可分离快路径（微型背包 DP）**：对每个目标 $u_i$ 通过单目标**序贯仿真**计算承受 $m \in [1..S]$ 发命中的净收益 $G(i, m)$（准确捕捉第 $m$ 发破盾/击杀后后续槽位**消散但仍付线性 MP/体力**的规则，见 [BattleSkillExecutionOrchestrator.OrderedUnitSlots.cs](../../../scripts/systems/battle/runtime/execution/BattleSkillExecutionOrchestrator.OrderedUnitSlots.cs)、[CombatUnitTargetSlotRules.cs](../../../scripts/systems/content/skills/CombatUnitTargetSlotRules.cs)），运行 $dp[i][s] = \max_{0 \le m \le s}(dp[i-1][s-m] + G(i,m))$ 并**遍历全部合法总槽数 $s \in [S_{\min}, S_{\max}]$**（防过度消耗线性资源）。
   - **非分离有序束搜索（束宽 `B = 8`，非交换多项式滚动哈希 `h = h * 1000003UL + slotUnitId`）**：除 7 层屏障逐发破层与链式耦合外，**只要触发以下 6 项中任一项，必须自动切换至有序束搜索**（杜绝 DP 破坏顺序/跨目标耦合）：①施法者持有**固定攻击骰**（仅第 1 槽消耗，[BattlePredeterminedRollRules.cs](../../../scripts/systems/battle/rules/BattlePredeterminedRollRules.cs)）；②目标存在装备掩护/转移共享拦截池；③施法者有近战充能逐槽传递；④存在 `ResourceSiphon` 缺蓝饱和上限；⑤存在 `EquipmentSpellModifierDefinition.RefundMinDamagedEnemies` 不同敌人数返蓝门槛（[BattleEquipmentSpellRules.cs](../../../scripts/systems/battle/runtime/equipment/BattleEquipmentSpellRules.cs)）；⑥存在命令级附伤上限。
4. **统一的 `EmpowermentExpansionStage`（修复 4/7 漏强化、5/7 漏友伤与 Top-6 误杀）**
   - 核实源码 [EquipmentSpellModifierDefinition.cs](../../../scripts/player/progression/equipment_abilities/EquipmentSpellModifierDefinition.cs) **不存在 `GeometryExtending` 法术增幅**；真正改变合法性或目标数的是 [BattlePreparedSpellRules.cs](../../../scripts/systems/battle/rules/BattlePreparedSpellRules.cs)（省蓝让 MP 不足的骨架变为合法）与 `RangedAugment.Scatter`（额外加选 `<= 2` 目标，[BattleAiEquipmentRangedAugmentPolicy.cs](../../../scripts/systems/battle/ai/BattleAiEquipmentRangedAugmentPolicy.cs)）。
   - **修正后两段流水线**：
     - **骨架合法化阶段**：将 `BattlePreparedSpellRules` 省蓝前置至可用性/合法性门禁之前；将 `BattleCommand` 4 个几何/结构字段（`skill_variant_id`、`windup_tier`、`source_retreat_direction`、`forced_move_destination_coord`）与 `RangedAugment.Scatter` 留在骨架层枚举；按代理/基础估值提取 `Top-K`（`K = 6`，另额外保留至多 2 个“叠加可用爆发增幅/缉捕可跨斩杀线”的保底骨架，防 Top-6 误杀斩杀翻盘解）；
     - **统一强化展开阶段**：对选定骨架统一展开全部 6 类 `IBattleCommandAugment`（[BattleCommandAugments.cs](../../../scripts/systems/battle/core/BattleCommandAugments.cs)：Spell、Ranged、Melee、HuntCapture、BattleResource、PredeterminedRoll），并**强制 7/7 全部技能拓扑流经标准同源预览与 `CanonicalOrderKey` 友伤门禁**（根治现行 4/7 漏强化、5/7 漏友伤）。
5. **前置准备探针**：在候选生成入口为 0-AP 确定性准备（`PrepareRoll`、`PrepareTemporarySkill`）注入前置联合种子，彻底取代 [BattleAiPredeterminedRollPolicy.cs](../../../scripts/systems/battle/ai/BattleAiPredeterminedRollPolicy.cs) 的事后劫持。

---

### 4.2 两级路径风险建模与严格合法的三类有预算 `D=2` 联合规划

#### 1. 修正版两级路径风险与双路径形态保留
- **一级内联采集（有界 Dijkstra 松弛期）**：
  - **动态去重地形接触（废除 64-bit 定长掩码）**：`field_instance_id` 由递增序列生成（[BattleState.cs](../../../scripts/systems/battle/core/BattleState.cs)），大地图 + 移动轨迹可超过 64 个活跃实例。改用活跃场局部索引动态小位集（超过 64 时平滑溢出），并严格按 [BattleBonusStepTerrainPreview.cs](../../../scripts/systems/battle/rules/BattleBonusStepTerrainPreview.cs) 将**伤害去重（`step > 0`）**与**拦停去重（含起格 `step == 0` 的 `terrain_recheck_from_inside`，失败第 0 步即扣全程移动力）**分开追踪；
  - **OA 消耗按真实规则建模**：借机攻击消耗观察者布尔 `EquipmentStealthState.OpportunityAvailable` 与体力，**不消耗反击 `BattleUnitReactionState` 预算**（[BattleMovementService.Opportunity.cs](../../../scripts/systems/battle/runtime/movement/BattleMovementService.Opportunity.cs)）；
  - **匹配真实装备规则的双路径变体**：对携带移距增伤装备（[BattleEquipmentMovementAttackRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentMovementAttackRules.cs)）的单位，额外追踪 `(lastDir, straightSteps)` 以准确满足 `Steps >= MinSteps` 与流血所需的连续同向直线步数 `StraightSteps >= BleedStraightSteps`；明确随身伤害领域（[BattleEquipmentMovingAreaRuntimeService.cs](../../../scripts/systems/battle/runtime/equipment/BattleEquipmentMovingAreaRuntimeService.cs)）在命令末按**终点**结算而非途经逐格伤害，移动轨迹（`EquipmentMovementTrailDef`）留在离开格供后续接触。
- **二级同源精校**：仅对筛选后的 `Top-M`（`M <= 4`）候选移动终点在稀疏 CoW 分支上运行正式移动预览，核验完整接触/屏障/反应与终点防御朝向。

#### 2. 三类严格符合源码规则的有预算 `D=2` 联合序列
先纠偏 v2.0 的 3 项硬规则错误：①普通 `Move` 耗 `0 AP` 扣 `MovePoints`，但留在**同一次 `UnitActing` activation**（[BattleRuntimeModule.Facing.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.Facing.cs)），不触发 0 TU 重激活；②[BattleUnitTurnState.cs](../../../scripts/systems/battle/core/BattleUnitTurnState.cs) 定义 `IsNormalMovementLocked() => _hasTakenActionThisTurn || _hasMovedThisTurn`，**施放技能后普通移动默认锁死**；③自增益技能走完整 reaction boundary，带 `"spell"` 标签会触发主动施法反应/扰咒箭（[BattleSkillExecutionOrchestrator.SpellReactions.cs](../../../scripts/systems/battle/runtime/execution/BattleSkillExecutionOrchestrator.SpellReactions.cs)）、`Contingency` 与 `OnGrantedSkillUsed` 并锁死普通移动，**不是确定性无反应动作**。

纠偏后收敛为以下三类严格合法的 `D=2` 序列（受总预算 `<= 16–24` 次 CoW 预览硬上限约束）：
- **序列 1：`Move(0 AP -> Top-3/4 代理筛后锚点 m) + Skill(<= CurrentAP)`**
  - 先用 L2 零分配几何射程反投 + 粗威胁代理从可达格筛出互补 `Top-3/4` 锚点（高阶单位/关键技能启用，普通杂兵不展开全套 `D=2`）；在稀疏 CoW 分支落位至 `m`（保留真实高差、烟雾、光环与 `(Steps, StraightSteps)` 移距增伤，并计入移动后自动朝向）搜索最优二步技能 $a_2^*$。若联合键胜出则先提交 `Move(m)` 并在同一次 `UnitActing` 激活的下次决策中验证续行（遇隐匿碰撞或绊线打断则按新态重规划）。
- **序列 2：`ZeroApReactionFreePrep(PrepareRoll / PrepareTemporarySkill) + Skill(<= CurrentAP)`**
  - 严格限定为真正 `0 AP` 且位于 reaction boundary 之外、确定性无反应的 [BattleRuntimeModule.PredeterminedRolls.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.PredeterminedRolls.cs) 与 [BattleRuntimeModule.TemporarySkillPreparation.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.TemporarySkillPreparation.cs)；在 1 层 CoW 分支应用准备后直接搜索剩余动作，不把含反应风险的耗 AP 自增益法术伪装为确定性前摇。
- **序列 3：`Skill(AP) + LegalPostSkillRetreat`**
  - 仅在单位具备**规则允许的技能后位移途径**时联合计入撤离后 `SelfSurvival` 改善：包括命令内嵌 `source_retreat_direction`（[BattleSourceRetreatRules.cs](../../../scripts/systems/battle/rules/BattleSourceRetreatRules.cs)）、近战命中后可选/强制额外步（[BattleRuntimeModule.BonusStep.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.BonusStep.cs) / [BattleAiMovementFollowupPolicy.cs](../../../scripts/systems/battle/ai/BattleAiMovementFollowupPolicy.cs)）、[BattleRuntimeModule.PreparedMovement.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.PreparedMovement.cs) 或装备显式解锁的 `AllowsLockedMovement`；处于 `ChoosingBonusStep` 强制模态时由硬契约层直接接管。

---

## 五、强制脱敏视图、分层 `ITacticalOracle`、完整硬契约与阵营协同（P5 + P6）

### 5.1 强制唯一观察门面 `SanitizedBattleView` 与合规 Roslyn 守卫（Phase 1 同步落地）

针对观察裂脑导致的 3 处隐匿泄露（制定方案时活跃，现已修复，见 [0.2](#02-11-所列缺陷的当前状态)），以及规则层 76 文件 / 326 方法直收 `BattleState` 与 `MAGICARCH001`（`domain_runtime` 禁引 `battle_runtime_isolated`）的硬约束，采用三层自洽方案：

1. **入口一次性构建，彻底删除中途切换**：在 `battle/runtime/composition`（[BattleRuntimeModule.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.cs) / [BattleRuntimeServices.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeServices.cs)）进入 AI 决策前即基于 CoW/观察过滤构建唯一的 `readonly struct SanitizedBattleView`（无隐匿单位时零拷贝包装活体只读视图），**同步注入 `AiQuery`、`AiMovementQuery`、`AiScoreContextAdapter`、`PreviewPort` 以及回合末自动朝向 `ChooseDefensiveFacing`**，彻底删除 `BattleAiObservationScope` 的中途替换。
2. **极薄白名单桥接 + 跨域窄端口（不重写 326 个规则签名、0 违例通过 `MAGICARCH001`）**：
   - 在 `scripts/systems/battle/ai/_sanitized_bridge/`（或 `rules/` 侧，约 300–500 行）建立唯一白名单桥接，对外只接受 `SanitizedBattleView` / CoW 分支句柄，内部调用已迁至 ReadView 的 `rules/` 热读接口（与 2.2 CoW 机制合一，无整图拷贝退化）；
   - 在 `scripts/systems/battle/runtime/contracts/`（`domain_state` 层）定义 `IBattleAiPreviewPort` 与 `IBattleAiOracleHostPort`，由 `composition` 层实现并注入，使 `battle/ai/` 无需直引 `BattleSkillPreviewService` 或 `BattleMovementService`。
3. **Phase 1 即启用 Roslyn 禁访守卫**：在 `Magic.ArchitectureAnalyzers`（或同构 `netstandard2.0` 分析器工程）中新增规则，禁止 `scripts/systems/battle/ai/**`（除 `_sanitized_bridge/` 白名单外）直接引用活体 `BattleState` 及 `BattleUnitState` 可变写口，杜绝 Phase 1–3 裸奔与 Phase 4 返工。

---

### 5.2 两级分层四算子 `ITacticalOracle` 与完备防串味缓存键

合并现行 11 套分散在 `BattleAiScoreService.*.cs` 中的小模拟器，消除 3 处 `_threatProfileCache` 抗性串味与地形场全图双倍 Dijkstra，并按以下纠偏落地：

```csharp
// 位于 domain_state（scripts/systems/battle/runtime/contracts/），满足 MAGICARCH001
public interface ITacticalOracle
{
    // 两级接口：初筛 O(1) 查同阵营空间威胁场（defenderSlotIndex 为 L2 激活内致密单位槽位索引）；决赛圈 Top-4~6 跑精确多代表技能 TU 轴模拟
    long QueryCoarseCellThreatMilliTeu(int defenderSlotIndex, Vector2I standCell);
    IncomingThreatSummary QueryIncomingEnvelope(in IncomingThreatKey key);

    // 友军接力易伤 / 破防 / 换位露背 / 破除7层屏障解锁友军火力 / 协同攻击
    long QueryAllyRelayMilliTeu(in AllyRelayKey key);

    // 敌方治疗抑制（含技能、周期恢复/再生、装备治疗区、状态完成治疗、致死拦截回血）
    long QueryEnemyHealSuppressionMilliTeu(in HealSuppressionKey key);

    // 地形场入格接触伤与拦停、局部窗口绕路重松弛、烟雾/沙尘/照明射线劣势、减伤/豁免/移动光环
    ZoneCounterfactualSummary QueryZoneAndAuraDelta(in ZoneDeltaKey key);
}

// 完备防串味、防拓扑脏命中缓存键
public readonly record struct IncomingThreatKey(
    ulong BoardTopologyAndBarrierHash,   // 必填：敌军坐标/状态、屏障层数、临时边变化即切分，防推/拉/换位/破障脏读
    int DefenderSlotIndex,               // L2 激活内致密单位槽位索引（由 StringName unit_id 映射），避免热键字符串哈希分配
    ulong DefenderDefenseStateSig,       // 覆盖：HP/TempHP/护盾/AC/抗性/闪避/隐匿/受击劣势/装备防守(含Stationary)/吞法容量与首段标记
    Vector2I StandCell,
    byte EffectiveFacing,                // 锁向/受控不可选向时为真实锁死朝向，可自由选向时为最优防御朝向
    ulong LocalZoneAuraCoverSig,         // 覆盖：邻近护卫友军坐标与冷却(CoverInterception/DamageRedirect)、有效光环/烟雾/黑暗与照明压制
    ulong ActiveTauntRoutingSig
);
```

- **两级性能预算护栏**：基准棋盘上 `BoardTopologyAndBarrierHash` 为常量（静态移位查询命中率 `> 85%`）；推/拉（51 个 `forced_move` 技能）/换位/破障分支切分独立 hash 防脏读。初筛全走 `QueryCoarseCellThreatMilliTeu`（L2 预建/同阵营复用），仅对进入决赛圈的 `Top-4`–`6` 候选调用 `QueryIncomingEnvelope`（单次决策缓存未命中硬上限 `<= 6` 次），每次模拟涵盖敌方最高单段破甲、最高多段连击、最高威胁控制技沿 TU 轴结算逐段格挡、护盾、吞法与远程受击反击。
- **`QueryEnemyHealSuppressionMilliTeu` 全源短路纠偏**：实查敌方 101 模板仅 3/101 含治疗技能（`2.97%`），但全库含 40 治疗技、周期恢复/再生（[BattlePeriodicHealingRules.cs](../../../scripts/systems/battle/rules/BattlePeriodicHealingRules.cs)）、装备治疗区（[BattleAiScoreService.EquipmentHealing.cs](../../../scripts/systems/battle/ai/BattleAiScoreService.EquipmentHealing.cs)）、状态完成治疗与致死拦截回血（BattleSim/疯狂 AI 控制玩家角色时高频出现）。L2 必须预聚合 **`FactionHasAnyHealingSource`**（全 5 类治疗源并集）才允许 $O(1)$ 短路返回 `0`。
- **`QueryZoneAndAuraDelta` 全量规则补齐**：
  1. 完整计入 18 个地形场技能的入格接触伤害与定身拦停期望（`BattleTerrainContactPreviewData`）；
  2. 射线劣势同时覆盖沙尘等 `timed_terrain_effects` 叠加（[BattleTerrainAttackDisadvantageRules.cs](../../../scripts/systems/battle/rules/BattleTerrainAttackDisadvantageRules.cs)）、烟雾创建者豁免 `IgnoreOwnSmokeGroupId`（[BattleObservationRules.cs](../../../scripts/systems/battle/rules/BattleObservationRules.cs)）、装备照明/月光压制黑暗（[BattleEquipmentIlluminationRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentIlluminationRules.cs)）与 `darkvision`/`IgnoreMagicalDarkness`；
  3. 光环覆盖控制豁免差、减伤光环、带 `RequireStationary`/`RequireLineOfSight`/`ReplacementGroupId` 的攻击与豁免光环（[BattleEquipmentCheckAuraRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentCheckAuraRules.cs)）、移动领域（[BattleEquipmentMovingAreaRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentMovingAreaRules.cs)）及免疫刷新光环（[BattleEquipmentDefenseRules.cs](../../../scripts/systems/battle/rules/BattleEquipmentDefenseRules.cs)）；
  4. 地形场局部窗口重松弛设溢出标记：当封路迫使绕行超出局部窗口时，衔接慢层 `MacroNavigationField` 或有界 A* 给出真实绕路步耗上限。

---

### 5.3 完整硬契约前置层、连续态势调制与正确分层的百单位协同（P5）

1. **完整硬契约前置隔离层（补全 v2.0 遗漏的 7 类现存契约）**
   按优先级在进入通用效用池前显式路由或挂接：
   - **异常控制覆盖**：`ForcedWeaponConfusion` 与无 brain 的 `MadnessFallbackCommand`（[BattleRuntimeModule.cs](../../../scripts/systems/battle/runtime/composition/BattleRuntimeModule.cs)）；
   - **强制模态阶段**：`ChoosingBonusStep`（[BattleAiBonusStepPolicy.cs](../../../scripts/systems/battle/ai/BattleAiBonusStepPolicy.cs)），并保留 AI 回合末 `ChoosingFacing` 自动落定边界（修好其脱敏读取）；
   - **全 9 类 `BattleObjectiveMode` 契约**（[BattleEncounterDefinition.cs](../../../scripts/systems/battle/objectives/BattleEncounterDefinition.cs)、[BattleAiObjectiveActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiObjectiveActionEvaluator.cs)）：
     - 4 类剧情 NPC 硬角色（`Rescue` 待救、`Defense` 受保护目标待机、`Escort`/`Intercept` 目标专用寻路撤离）；
     - **3 类主动 Objective 行动契约**（`Escape` 自动控制必需队员寻路撤离/进区等待、`NodeOperation` 相邻 `Interact` 或寻路未完成节点、`Control` 占敌/中立/争夺区或己占守点）；
     - **目标优先偏置**（`Boss`/`Defense`/`Intercept` 攻防首要目标排序，见 [BattleAiTypedActionHelper.cs](../../../scripts/systems/battle/ai/BattleAiTypedActionHelper.cs)）；
   - **隐匿搜索/调查硬契约**：无可见敌军时由 [BattleAiObservationActionEvaluator.cs](../../../scripts/systems/battle/ai/BattleAiObservationActionEvaluator.cs) 按线索发起 `Search` 或向最后目击点推进；
   - **独立免费/准备策略挂点**：保留 [BattleAiPreparedMovementPolicy.cs](../../../scripts/systems/battle/ai/BattleAiPreparedMovementPolicy.cs)、[BattleAiMovementFollowupPolicy.cs](../../../scripts/systems/battle/ai/BattleAiMovementFollowupPolicy.cs)、[BattleAiPredeterminedRollPolicy.cs](../../../scripts/systems/battle/ai/BattleAiPredeterminedRollPolicy.cs)（前置联合种子）、`BattleAiHuntCapturePolicy` 与 `BattleAiTemporarySkillPreparationEvaluator`。
2. **清理 `action_intent` 哨兵过载 + 连续态势调制（保留可选 Boss 离散 Phase 开关）**
   - 核实全部 13 个 brain JSON 被迫将所有动作写成 `"action_intent": "positioning"`，再由 7 个 C# 文件以 `!= Positioning` 当自动推断哨兵（[EnemyContentJsonContracts.cs](../../../scripts/systems/content/enemies/EnemyContentJsonContracts.cs)、[EnemyContentImportValidator.Rules.cs](../../../scripts/systems/content/enemies/EnemyContentImportValidator.Rules.cs)）。Phase 2 在 `BattleAiIntent` 显式引入 `Auto` 彻底消除 7 处哨兵黑魔法。
   - 核实当前 FSM 确为 6 谓词纯 AND（[EnemyAiTransitionKinds.cs](../../../scripts/enemies/definitions/EnemyAiTransitionKinds.cs)、[BattleAiStateResolver.cs](../../../scripts/systems/battle/ai/BattleAiStateResolver.cs)），13 个脑中 5 个单状态、8 个为同质模板。常规行为切换升级为基于战场态势（双方总有效 TEU 比、自身 `e`、占点/回合紧迫度）对 13 维权重施加平滑连续调制；同时在 Schema 中**保留可选的 Boss 离散 Phase 开关**（仅用于不可逆阶段解锁新技能集/机制，不堵死未来 Boss 机制设计）。
3. **正确分层的百单位确定性协同（修复黑板挂载层级与职责混杂）**
   - **剥离 `BattleAiBlackboard` 中的非 AI 玩法标志**：当前 [BattleAiBlackboard.cs](../../../scripts/systems/battle/core/BattleAiBlackboard.cs) 是**单单位字段**（[BattleUnitState.cs](../../../scripts/systems/battle/core/BattleUnitState.cs)），且混入 `madness_ai_control`、`madness_target_any_team`、`meteor_protected_ally`、`protected_ally` 4 个被核心规则读取的玩法标志（[BattleRuntimeSkillTurnResolver.cs](../../../scripts/systems/battle/runtime/timeline/BattleRuntimeSkillTurnResolver.cs)、[BattleSkillTargetPlanRules.cs](../../../scripts/systems/battle/rules/BattleSkillTargetPlanRules.cs)）。须先将这 4 个标志迁移至 `BattleUnitState` 独立玩法组件（注：召唤物已独立迁至 [BattleSummonState.cs](../../../scripts/systems/battle/core/BattleSummonState.cs)）。
   - **阵营级 `IBattleStateComponent` 承载跨激活协同（经提交点 `DeterministicBlackboardPatch` 写入）**：
     - `FocusFireLedger`（适配敌方 100% 瞬发环境）：挂载在 **`BattleState` 阵营级组件**上，只记录带 `ExpiresAtTu` 与存活/可见校验的“待收割目标意向预约”（绝不重复叠加已瞬时扣减的历史伤害，目标阵亡/隐匿/脱战即刻失效）；
     - `ChokepointSlotClaim`：同挂 **`BattleState` 阵营级组件**，高防近战优先认领咽喉格，绑定 TTL（下次激活 TU 或认领者被控/位移/死亡即失效，防止僵尸占坑死锁）；
     - 两项阵营组件均接入 `BattleState` CoW、克隆与 `BattleAiMutationSnapshots` 以保证评估期 100% 只读与确定性重放（`scripts/systems/persistence/` 0 处引用战斗黑板，无存档 Schema 风险）。
   - **`AntiClumpHeatmap` 下沉至 `L2` 实时计算，严禁写入黑板**：战场阵型每次移动/击退后瞬间变化，激活初基于当前可见敌军 AoE 最大半径用 `DynamicBitPlane` 实时计算邻域友军密度，落点使单个敌方 AoE 可同时覆盖 `>= 3` 名友军时施加递增惩罚。

---

## 六、管道收敛与 Phase 0 + 四阶段重排交付路线图

### 6.1 收敛为“硬契约控制层 + 10–12 类正交战术拓扑生成器”四段流水线

避免为了硬凑“10 类”将模态控制、Objective 策略或二级空间搜索强行塞回单一评估器，统一收敛为：

1. **硬契约控制前置层**：覆盖异常控制（`ForcedWeaponConfusion`/`Madness`）、强制模态（`ChoosingBonusStep`）、全 9 类 Objective 行动与偏置、隐匿 `Observation` 搜寻、独立 0-AP 准备策略（`PreparedMovement` / `MovementFollowup` / `PrepareRoll` / `PrepareTemporarySkill`）。
2. **`ICommandCandidateGenerator`（10–12 类正交战术拓扑生成器）**：
   - ① 单体常规及蓄力/换位/越背/踏步/穿身；
   - ② 单体 × 二级空间选点（`SourceRetreat` 4 向、`AirbornePull` 落点）；
   - ③ 多单位无重聚合（`Aggregate`）与施法者中心 `NearbyUnits`（顺带修复 [BattleAiSkillAffordanceClassifier.cs](../../../scripts/systems/battle/ai/BattleAiSkillAffordanceClassifier.cs) 漏登 `"nearby_units"`）；
   - ④ 可重复有序多槽（`OrderedSlots`，接微型背包 DP / 束搜索）；
   - ⑤ 随机弹射链（`RandomChain`）；
   - ⑥ 10 种单中心地面与定向形状（含 `DirectionalPiercing`/`SequentialLineHit`/`MeteorSwarm` 特例规则接口）；
   - ⑦ 多格选区地面（`Line2` / `Square2` / `CoordPair` 双点门径）；
   - ⑧ 直线冲锋（`Charge`）与路径旋斩（`ChargePathAoe`）；
   - ⑨ 地面转位与索钩登高（`GroundReposition` 下 `Escape` 与 `GrappleAscent`）；
   - ⑩ 0-AP 常规移动、战术走位（含受预算保护的 `D=2` 锚点联合）与待机/交互。
3. **`EmpowermentExpansionStage`**：`PreparedSpell` 前置合法化 + Top-K（含斩杀保底）统一展开 6 类 `IBattleCommandAugment` + 全拓扑统一友伤门禁。
4. **`PreviewAndScorePipeline` → `CanonicalSelector`**：在稀疏 CoW 分支执行上游联合预期 + 分层 `ITacticalOracle`，经模块化 `IScoreContributor` 写入 `[InlineArray(13)]` `ChannelAccumulator`，由唯一 `CanonicalOrderKey` 裁决输出命令与提交点 `DeterministicBlackboardPatch`。

---

### 6.2 Phase 0 + 四阶段重排交付计划与硬验收门禁

为规避多次全仓 Schema 旗帜日重构、消除 Phase 1–3 无脱敏守卫窗口、并确保每阶段可独立构建验证，重排为 **Phase 0 + 4 阶段**。下表为制定方案时的计划与目标，各阶段当前完成度见 [0.1](#01-阶段状态)：

| 交付阶段 | 核心工程任务 | Schema / 兼容与架构门禁 | 实测验收硬指标 |
| :--- | :--- | :--- | :--- |
| **Phase 0：止血、快赢与新基线** | 1. 刷新 `2026-07-12` 陈旧 [ai_baseline.json](../../../tests/battle_runtime/benchmarks/baselines/ai_baseline.json)，新建 `50×50 / 120 实体`（含套装/屏障/地形场）压测夹具<br>2. 取消 `ClearRuntimeBindings()` 清空 L0 不可变目录 + 激活级共享 `BattleSkillAvailabilityView`<br>3. 修复 `BattleMovementService` 零隐匿时无条件整图克隆<br>4. 修复 `BattleAiMoveToRangeActionEvaluator` 掩护评估就地改写活体占位格<br>5. 修复 `BattleRuntimeModule.Facing` 与 `Projection` 3 处隐匿泄露及 3 处 `_threatProfileCache` 串味<br>6. 预览停建 `cell_columns` 并共享只读 `_runtimeEdgeFaces` | **零 Schema 变更**；现有全量常规回归与 `Magic.ArchitectureAnalyzers` 保持全绿 | - 消除 ~16% 目录重装战时<br>- 活跃红线违例（活体改写/隐匿泄露/抗性串味）**100% 清零**<br>- 产出当前工作树最新 `280 格` 与 `2500 格 / 120 实体` 正式对比基线 |
| **Phase 1：CoW + 强制脱敏 + 双层寻路底座（同期上 Roslyn 守卫）** | 1. 按 [detached_preview_copy_on_write_plan.md](./detached_preview_copy_on_write_plan.md) 落地根底层 CoW + 热点 `rules/` 迁至 ReadView + 显式 `*ForWrite` + 借用纪元诊断<br>2. 在 `composition` 入口建唯一 `SanitizedBattleView` 删 `BattleAiObservationScope`，落 `ai/_sanitized_bridge/` + `runtime/contracts/IBattleAiPreviewPort` + **当期启用 `netstandard2.0` Roslyn 禁访 `BattleState` 守卫**<br>3. 拆 `TerrainTopologyRevision`/`OccupancyRevision`；落地 `DynamicBitPlane`、双步耗表 + 分别滑窗 + 体型定向边/内部边/屏障位平面 + 容许性 `MacroNavigationField` + 清退 6 处野生 BFS | **零 Schema 变更**；0 豁免通过 `MAGICARCH001-003`；测试验收显式区分“**性能等价回归**”与“**CoW 可见性/寻路修复回归**”（不宣称无条件逐命令一致） | - `280 格 6v40` 决策均耗由 `3.08 ms` 降至 **`< 0.6 ms`**<br>- `2500 格 / 120 实体` 单次寻路 **`< 0.4 ms`**，`MacroNavigationField` 跨步命中率 **`> 90%`**<br>- 评估热路径 GC Gen0 分配下降 **`> 90%`** |
| **Phase 2：单次原子内容契约切换（Milli-TEU + 全序 + 13 维 + 哨兵/连续调制）** | 1. 落地加固 `EHP_std`、$\Psi(e)$、`[InlineArray(13)]` `ChannelAccumulator` + 池化 Trace、保留上游联合引擎再进 Milli-TEU、补全 12+ 非 HP 机制<br>2. 全系统切换参数化门禁 `CanonicalOrderKey`（废除 5+ 分叉排序器）<br>3. 合并 72→13 维权重、`action_intent=Auto` 消 7 处哨兵、连续调制（含可选 Boss 离散 Phase 开关）为**单次原子契约切换** | 同步更新 2 Schema、9 个内容 DTO/解析/投影/校验文件（其中 5 个纯 CLR 链接文件通过 `Magic.ContentJsonValidation.Cli` CI `content-contracts` 零警告检查）、17 生产 JSON、9 BattleSim/Gate C#、16 Tuner 脚本、22+ 强耦合测试与 34 FSM 断言测试（**零旧兼容层**） | - 随机三元组 Fuzz 非传递环违例率 **`0%`**<br>- 评分深拷贝漏字段与价值底线漏字段缺陷 **`100%` 清零**<br>- `1`–`20` 级与 Boss/杂兵混编 BattleSim 胜率稳步提升，`Skill/EquipmentClosure` 生成门禁重标定通过 |
| **Phase 3：分层 `ITacticalOracle` + 健全漏斗与有预算 `D=2` + 完整硬契约与协同** | 1. 落地两级分层四算子 `ITacticalOracle`（完备键含拓扑/屏障 hash、全源治疗短路、全量地形接触/射线/光环）替换 11 套小模拟器<br>2. 落地纠偏版搜索漏斗（AoE 禁加 Supercover、完备分桶、`PreparedSpell` 前置、序列化重复槽 DP/非分离束搜索、7/7 统一强化与友伤门禁）+ 合法三类有预算 `D=2`（受 4 条硬算力护栏约束）<br>3. 收敛“完整硬契约控制层 + 10–12 类拓扑生成器”；剥离黑板 4 玩法标志，阵营 `FocusFireLedger`/`ChokepointSlotClaim` 挂 `BattleState` 级 `IBattleStateComponent`，`AntiClumpHeatmap` 下沉 L2 | **零外部 Schema 变更**；全量覆盖 9 类 Objective、模态、混乱/疯狂与 5 项免费/准备策略 | - `2500 格 / 120 实体` 压测：常规单位 **`0.5`–`1.5 ms`（P95 `< 3 ms`）**，复杂单位/Boss **`1.5`–`3.0 ms`（P95 `< 5 ms`）**<br>- AoE 合法解误剪枝率 **`0%`**，换位/推拉脏缓存与抗性串味率 **`0%`**<br>- 百单位同屏 3+ 友军扎堆吃敌方 AoE 频次下降 **`> 60%`** |
| **Phase 4：P8 组件化收尾与确定性代码生成** | 1. 剩余核心状态子对象全部收敛至 `IBattleStateComponent<TSnapshot>`<br>2. 按仓内确定性落盘范式（`*.Generated.cs` + `.editorconfig generated_code = false` + MSBuild `--check`）生成 `DuplicateForPreview`/`StableProjection`/`StateFingerprint` 并接入新增字段漏标编译期拦截 | 0 豁免通过 `MAGICARCH001-003`；不污染离线 CLI 链接源码 | - 务实净裁撤手工状态镜像代码 **`2,500`–`4,000` 行**（按 `MutationExact` 哨兵裁决结果界定最终上限）<br>- 新增状态字段未声明镜像策略的编译期拦截率 **`100%`** |

> **构建与验证纪律（每阶段通用）**：先运行 `dotnet build magic.csproj`（含 `Magic.ArchitectureAnalyzers` 0 豁免检查）与 `dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj`（对齐 CI `content-contracts` 离线校验链），再执行领域回归 `python tests/run_regression_suite.py --pattern tests/battle_runtime/ai`；阶段收口及 Phase 2 契约切换必须执行完整 routine 回归 `python tests/run_regression_suite.py --fail-on-output-error --lifecycle-correctness --log-file <log-path>`，性能压测走 opt-in benchmark 独立汇报，不混入 routine 套件。

---

## 附录 A：10 大设计雷区与 v2.0 → v2.1 纠偏核对表

| 序号 | 设计雷区红线 | v2.0 遗留问题（源码审计实锤） | v2.1 纠偏后合规实现 |
| :--- | :--- | :--- | :--- |
| 1 | 禁重写核心为 `struct` / 拆 DLL / 入库 `.nupkg` / 破架构门禁 | 误称 `.NET 8 SDK` 内置分析器依赖；内存生成器被 `GeneratedCodeAnalysisFlags.None` 绕过；未解 `domain_runtime -> battle_runtime_isolated` 禁令 | 分析器沿用 `netstandard2.0` + NuGet `PackageReference`；代码生成优先用落盘 `.Generated.cs` + `generated_code=false` + `--check`；跨层接口落 `runtime/contracts/`（`domain_state`） |
| 2 | 禁现阶段 C++20 FFI，坚持纯安全 `.NET 8` | `fixed long _channels[13]` 需 `unsafe`，在无 `AllowUnsafeBlocks` 下报 `CS0227` | 改用安全 `.NET 8 [InlineArray(13)]`，零 `unsafe`、同布局零分配 |
| 3 | 禁定长位掩码与伪 CoW | “零外部签名改动 CoW”在 186 文件可变调用下必致别名写穿或全图退化；漏 8 组件+10+非组件子态；路径风险用 `ulong` 复引入 64 场上限 | 与 `./detached_preview_copy_on_write_plan.md` 合轨（ReadView 读穿透 + 保守私有化 + `*ForWrite` + 全子态）；路径去重改溢出安全动态位集并拆伤害/拦停双追踪 |
| 4 | 禁 `F_cost` 残蓝除零奇点 | 原仓库本未以 `r_cur` 作分母；`F_cost` 漏蓄力动态体力与 `DelayedResolutionTu` | 保留 $R_{\max}$ 归一化并补入 `DelayedResolutionTu` 延迟/打断成本 |
| 5 | 禁粗糙硬阶跃与 $O(4^K)$ 分支爆炸 | 仓库无 `0.95`；朴素 `O(K)` 独立循环击穿 9 处跨目标耦合及四档分级豁免/多段致死拦截 | 保留 `BattleSkillExpectedOutcomeCalculator` 等上游联合预期引擎，Milli-TEU 只做估值消费层 |
| 6 | 效用函数、基准、门禁与非 HP 覆盖完备性 | `ExpectedAllyFatalPermille==0` 撞碎 `AllowFriendlyLethal`/`Reckless`/15%；自杀门禁误杀必死反击；`EHP_std` 易被 2×2 非 Boss 拉偏；6 类表漏复活等 12+ 机制 | 参数化友军致死门禁 + 拆分安全→必死边际语义；单格归一化防拉偏 + 波次刷新；全源 $\omega_{\text{role}}$；补全 12+ 非 HP 机制（复活独立定价） |
| 7 | 禁伪几何去重与 XOR 哈希 | 对 AoE 统一加 Supercover 违背源码规则（误杀合法解）；分桶键漏多项定向/位移/双屏障/控场补格；单格逆投影漏 `Line2`/`Square2`/`CoordPair` | AoE 严格仅跑 7 层屏障 2D Bresenham 裁剪；补全分桶键与多格选区生成器；重复槽 DP 序列化 $G(i,m)$ 并补齐 6 项非分离束搜索门禁 |
| 8 | 禁失效 B&B 与截断误杀 | 仓库无 `GeometryExtending` 法术增幅；先截 Top-6 误杀 `PreparedSpell` 省蓝合法化与斩杀翻盘强化 | `PreparedSpell` 前置至合法性门禁前；骨架保留几何字段与 `Scatter` + 斩杀保底；7/7 评估器统一展开 6 类 Augment 与友伤门禁 |
| 9 | 禁随机攻击幻觉搜索，收窄至合法 `D=2` | 误设 `Move` 后 0 TU 重激活、施法后普通移动可用、自增益法术无反应、随身领域逐格伤 | 严守同一次 `UnitActing` 与施法锁移规则；`D=2` 收敛至 `Move->Skill`、`0-AP无反应Prep->Skill`、`Skill->合法规则撤步`；补 `(lastDir, straightSteps)` |
| 10 | 禁 `1-BestSkill`、静态封路与不完备硬契约 | `IncomingThreatKey` 漏棋盘/屏障拓扑与多项防御态（推/拉/换位脏命中）；治疗短路漏 4 类非技能治疗；硬契约漏 7 类机制；协同错挂单单位黑板 | 完备 `IncomingThreatKey` + 两级分层受预算保护；L2 全源 `FactionHasAnyHealingSource` 短路；补齐全 9 类 Objective/模态/观察/混乱与免费策略；阵营协同挂 `BattleState` 级组件、`AntiClumpHeatmap` 下沉 L2 |

---

## 附录 B：立项前待确认决策清单

1. ~~**是否立即启动 Phase 0 止血与新基线？**~~ **已执行**（2026-11-30 核对，见 [0.1](#01-阶段状态)）。
   - 原说明：Phase 0 零 Schema 变更，可直接修复活跃红线违例（就地改写活体占位格、3 处隐匿泄露、3 处威胁串味）、砍掉 ~16% 目录重装开销，并补齐 `50×50 / 120 实体` 压测夹具与最新实测基线。
2. **`MutationExact` 12+ 畸形哨兵契约（Phase 4，Gate D2）的保留与否**（未决）：
   - **选项 A（默认推荐）**：保留全部 `MutationExact` 诊断哨兵与 5,630 行守卫回归契约，Phase 4 务实净删目标锁定 **`2,500`–`4,000` 行**；
   - **选项 B**：明文批准重构降级非组件畸形哨兵为标准组件快照语义，以换取 `5,000+` 行净裁撤（需同步调整 `run_battle_ai_mutation_guard_regression.cs`）。
3. **Phase 2 原子切换中“可选 Boss 离散 Phase 开关”的 Schema 范围**（Gate D1，未决）：
   - 确认是在 Phase 2 同步为 `enemy_ai_brains.schema.json` 保留轻量不可逆 Phase 切换字段（供未来多阶段 Boss 使用），还是本期暂完全移除状态机字段待未来 Boss 需求再显式引入。
