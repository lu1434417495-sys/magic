# 战斗 AI 与模拟模块：按文件分析

分析日期：2026-09-19。工作区：`E:/game/magic`；基准 HEAD：`9d71a0f425e82c4412c7f36b046e555c29a47c9e`。分析对象是当前共享工作区内容，包含未提交修改，不是仅分析 diff，也不是该 HEAD 的干净副本。

覆盖 `scripts/systems/battle/ai` 的 72 个 C# 文件、41,407 行，以及 `scripts/systems/battle/sim` 的 34 个 C# 文件、9,268 行，共 106 文件、50,675 行。清单的“结构分析”表示核对实际类型、入口与直接依赖；“关键链复核”表示另追踪核心分支/直接调用者/相关测试。没有宣称逐行穷尽这 50,675 行。

本分报告只新增本 Markdown 与配套 JSON；未修改运行代码，未执行模拟、benchmark 或测试。根分析任务的构建/测试证据请以总报告为准。

## 发现

### F-AI-01 [P2] 普通单体攻击的快速预览没有提供命中率，AI 因而按 100% 命中评价

定位：[BattleAiTypedActionHelper.cs:31](E:/game/magic/scripts/systems/battle/ai/BattleAiTypedActionHelper.cs:31)、[BattleAiUnitSkillCandidateEvaluator.cs:646](E:/game/magic/scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs:646)。

触发：普通 `UseUnitSkill` 候选，战场没有 layered barrier，技能既非装备授予也没有强制 canonical preview 的特殊 profile/effect。例如生产 `basic_attack`（`data/configs/json/skills/misc_01.json:4`）的普通相邻攻击，目标 AC 或 Facing 不同。

证据链：

1. `BattleAiUnitSkillCandidateEvaluator.Evaluate` 在第 179—194 行先调用 `BuildFastUnitSkillPreview`，再由 helper 决定是否调用 canonical preview。fast builder 第 597—665 行只校验 context、存活、阵营、射程，并填写目标 ID、格子、resolved anchor，没有 `hit_preview`。
2. `BattleAiTypedActionHelper.ResolveBarrierAwareUnitSkillPreview` 第 25—41 行在上述触发条件下直接返回 fast preview。`RequiresCanonicalUnitSkillPreview` 第 44—100 行的列举没有普通 attack-check/fate-attack 技能。
3. 正式 runtime 的 `_ai_skill_score_input_callback` 由 `BattleRuntimeModule.cs:384` 绑定，经 `BattleAiDecisionBindingService.BuildAiSkillScoreInput`、`BattleAiDecisionBindingBridgeService.cs:131` 直接传给 scorer，途中不补命中预览；`BattleAiScoreContextAdapter` 也只校验与转发。
4. `BattleAiScoreService.cs:1211` 从 `preview.hit_preview` 取命中率；`BattleAiScoreService.Position.cs:15` 的空预览分支返回 100。`BattleAiScoreService.cs:1348` 到 `1358` 再用这个值折算普通 damage payoff，`BuildProfileScoreAdjustment` 也消费这个命中率。
5. effects 评分虽然复用正式伤害预览（`BattleAiScoreService.Effects.cs:1443` → `BattleAiScoreService.Scoring.cs:770` → `BattleDamageResolver.cs:1398`），该层负责伤害/豁免/护盾，并不运行攻击 AC 检定，不能弥补这处缺失。真正的攻击预览由 `BattleSkillPreviewService.cs:594` 到 `613` 建立。

影响：普通攻击候选对高 AC、前/侧/背击、攻击优势/劣势的命中收益不能与执行保持一致；有强制 canonical preview 的技能与普通技能还会处于不同的概率口径，影响选择。并不是实际攻击必中，也不影响正式执行的命中规则。

建议：让需要攻击检定的单位候选消费同一个 canonical hit preview；如果继续保留快速路径，应由正式攻击规则提供可证明等价的 typed 命中事实。加入“正式 evaluator → score”的 AC/朝向/优势概率对照，不能只直接调用 scorer。

验证边界：本发现为完整静态调用链证据，未在本分任务添加或运行复现。已有 `tests/battle_runtime/runtime/run_battle_facing_regression.cs:209` 到 `220` 先手工调用 `runtime.PreviewCommand` 再将其交给 scorer，能够验证 scorer 消费正确预览，但覆盖不到这里的 evaluator 分流。

## 当前决策链与所有权

```text
strict enemy brain/action JSON → immutable EnemyAiBrainDefinition
  → BattleAiActionAssembler + SkillAvailability + AffordanceClassifier
  → 每单位 BattleAiRuntimeActionPlan
  → BattleAiDecisionBindingService / Bridge 绑定本次 context
  → BattleAiService.BeginDecisionScope
  → ObjectiveActionEvaluator 优先 / StateResolver / DecisionEngine kind 分派
  → action evaluator → 正式规则查询或快速预览 → ScoreService
  → SafetyGate → CandidateOrdering → DecisionResult.Capture
  → finally ClearRuntimeBindings + EndDecisionScope
  → runtime 消费 detached command，正式命令链再验证执行
```

- **决策状态和正式状态分离**：StateResolver 返回 transition；DecisionCommitter 只在提交边界写 brain/state/blackboard。不可把它误认为技能执行器。
- **结果生命期明确**：DecisionResult 复制命令、目标集合、装备实例、score 和 trace；原候选随后清引用，context 不随结果逃逸。手写 clone/trace/fingerprint 字段表较多，是每次新机制扩展的维护风险。
- **修改检测是可选诊断**：`BattleAiService` 默认 Disabled；FullSnapshotDiagnostic 依赖 `MAGIC_AI_MUTATION_DIAGNOSTICS`。开启后正常和异常路径均检查，违规抛出并保留原异常，不执行回滚。stable snapshot 已包括 Facing、objective 各 subtype、屏障和 nested state，但覆盖精度依赖新增字段同步。
- **缓存按有效作用域分层**：Context 目标/affordance 缓存及 ScoreService 的威胁/效果缓存在 decision 结束清空；RuntimeActionPlan 跨决策复用，通过技能 entry/等级与 brain shape 判断过期，建立在 battle 内借用的内容 definition 不可变这一前提上；movement topology 的跨决策 owner 在 rules 层。
- **朝向链**：AI command clone、unit snapshot、mutation snapshot 与效果缓存签名已包含 Facing；结束行动的朝向选择由 runtime 负责。上述 F-AI-01 是“字段齐全但普通评价路径没有读取正式命中”的缺口。
- **大型热点**：MoveToRangeActionEvaluator 2,549 行；ScoreService.Effects 2,258 行；GroundSkillActionEvaluator 1,900 行；MutationStableProjection 1,869 行；MutationSnapshots 1,716 行。大小不是缺陷本身，审查应按候选生成、合法性、收益、诊断和借用生命周期分别追踪。

## 模拟链与证据边界

```text
ContentSnapshot + scenario/profile JSON definitions
  → BattleSimOverrideApplier (copy-on-write)
  → profile × seed → BattleSimRunner
  → fresh BattleStartUnitRoster + context lease → BattleRuntimeModule
  → BattleSimExecutionLoop
  → BattleSimRunReport + detached metrics / final units / traces
  → ReportBuilder → file projections / writer / compact summary
```

- 每次 run 的 mutable unit 都重新物化；BattleSimUnitDefinition 额外保存装备能力 projection seed，避免 canonical plain snapshot 刻意省略的 runtime-only 信息丢失。
- 普通 Runner 当前用 Elimination objective 开战；FormalCombatFixture 负责正式建卡/装备/技能/敌方factory注入，不能用普通 scenario 的合成 roster 代表所有生产开战路径。
- ExecutionLoop 明确区分 BattleEnded、IdleStall、IterationBudgetExhausted、InvalidRuntime，并核对 runtime 仍持有同一 state。ChoosingFacing 的手动策略自动提交当前 Facing。
- ReportBuilder 仅统计真正结束且有 FinalDecision 的样本。比较结果保留双方 run/completed counts；如果完成率不同，仅看 win-rate/均值会产生选择偏差，分析方仍须先判断批次完整性。
- `generation/*Gate` 是生成内容的显式强度实验入口；本轮没有运行，不能记为常规回归覆盖或数值平衡证据。

## 文件清单

“主要边界/观察”包含确定的所有权及需要维持的合同，不表示每行都是缺陷。只有上面的 F-AI-01 列为已确认静态问题。

| 文件 | 行数 | 职责 | 主要边界/观察 | 分析深度 |
|---|---:|---|---|---|
| [scripts/systems/battle/ai/BattleAiActionAssembler.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiActionAssembler.cs) | 1145 | 把 brain authored actions 与 generation slots、可用技能合成每单位 action plan | 依赖 SkillAvailability 和 AffordanceClassifier；生成定义后由 DecisionEngine 分派，不直接提交战斗命令 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiActionEvaluatorUtilities.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiActionEvaluatorUtilities.cs) | 415 | 共享移动候选、可达成本、目标距离和评分元数据构建 | CollectReachableAnchorCosts 使用 CanUnitStepBetweenAnchors；fast move preview 本身只验证落点，必须由调用者提供合法路径与预算 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiActionIntent.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiActionIntent.cs) | 254 | 动作意图闭集、默认值及技能效果到进攻/生存等意图的推断 | 是 SafetyGate 的输入分类，不负责目标合法性；新增 effect 必须核对意图推断 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiCandidateEvaluationService.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiCandidateEvaluationService.cs) | 160 | 校验 typed candidate request 并分派 evaluator | 内建 move_to_range 不可覆盖；返回的 score 只作 fingerprint seal，不是不可变对象 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiCandidateOrdering.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiCandidateOrdering.cs) | 364 | 正式候选排序及 trace 同序 facts | 先比较友伤和生存风险，再比较击杀、收益与成本；与 ScoreOrdering 的较小规则表不同 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiCandidateRequest.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiCandidateRequest.cs) | 303 | 候选请求和 move_to_range 的战术、预算、元数据 DTO | TryValidateCommon/TryValidateMoveToRange 提供契约检查；Clone 需随新字段更新 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiChargeActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiChargeActionEvaluator.cs) | 808 | 枚举 charge 目标落点，评估直线突进技能 | 先调用 PreviewCommand，仅缺 callback 结果时回退 fast preview；正式 runtime 必须持续绑定 canonical callback | 结构分析 |
| [scripts/systems/battle/ai/BattleAiChargePathAoeActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiChargePathAoeActionEvaluator.cs) | 849 | 评估冲锋路径沿途范围攻击与重复命中收益 | 按路径构建命中次数元数据，调用 canonical preview；多格体型、路径裁剪及重复计数是重点回归面 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiContext.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiContext.cs) | 1366 | 单次决策借用 battle/unit/grid/content、回调、缓存与 trace | ResetForDecision/ClearRuntimeBindings 控制借用生命期；finally 清 callback、内容索引、目标缓存与 trace | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiDecision.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiDecision.cs) | 53 | 内部候选结果：命令、score、state transition、patch | ClearOwnedRuntimeReferences 主动断开 preview/command 引用；交出前应经 DecisionResult.Capture 深复制 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiDecisionCommitter.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiDecisionCommitter.cs) | 186 | 生成并提交 AI brain/state/blackboard 的决策 patch | 只改 AI bookkeeping，不执行技能；实际命令仍由 runtime 重新验证提交 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiDecisionEngine.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiDecisionEngine.cs) | 514 | 目标模式优先、解析 brain state、枚举动作并选择胜者 | typed kind switch 覆盖12种 action；SafetyGate 后走 CandidateOrdering，空候选退 Wait | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiDecisionResult.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiDecisionResult.cs) | 653 | 把候选和 turn trace 捕获为脱离 context 的结果 | 复制命令集合、装备实例、score 与 trace；包含 Facing；Capture finally 清原候选引用 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiFailurePolicy.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiFailurePolicy.cs) | 178 | AI 合同/动作/修改违规的日志与失败策略 | 全局 mode 和 LastFailure 属诊断入口；不能把 report-only 与抛错/退出视为同一种保障 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiGroundRepositionActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiGroundRepositionActionEvaluator.cs) | 380 | 地面位移技能的落点集合枚举与评分 | 通过 ground evaluator 构建命令；canonical preview 过滤落地，缺 callback 的 fast 路径是测试/特殊绑定风险面 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiGroundSkillActionEvaluator.cs) | 1900 | 地面技能、方向/范围/多格候选、有效目标与友伤门槛 | 正式路径优先 PreviewCommand；大文件混合枚举、预筛、评分门槛和 trace，新增形状要复核 canonical 方向一致性 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiLayeredBarrierProjection.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiLayeredBarrierProjection.cs) | 276 | 从现存屏障及新 definition 构建屏障战术价值 | 读取 immutable profile、剩余TU/层数/位置并返回 detached projection；不消费层数 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMoveToAdvantageActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMoveToAdvantageActionEvaluator.cs) | 679 | 接敌之外的有利位置/安全位置移动候选 | fast move preview 前有路径候选和逐步可行性过滤；不同 positioning mode 的同分排序需保持稳定 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMoveToMultiUnitSkillPositionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMoveToMultiUnitSkillPositionEvaluator.cs) | 790 | 为多目标技能寻找能覆盖目标组的移动位置 | 自己做可达锚点与目标组计数；这属于未来施法机会估值，不能当未来命令已获合法授权 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs) | 2549 | 距离契约、screening、路径预算及 move_to_range action 入口 | 同时保留 candidate request 与旧路径式求值分支，2549行是职责和行为等价审查热点 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMoveToRangeCandidateEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMoveToRangeCandidateEvaluator.cs) | 1131 | 用只读 query、单位 snapshot 和路径候选计算距离移动 | 地面 AoE setup 用位图/局部几何估计机会；合法移动依赖 movement query，机会收益不代替施法 preview | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMultiUnitSkillEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMultiUnitSkillEvaluator.cs) | 1190 | 构造多目标组合、限制候选池/组合数并评分 | 可分离效果可按单目标估值筛选，不可分离效果须保留整体 preview；fast/canonical 分流与单目标共享 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiMutationBarrierSnapshots.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationBarrierSnapshots.cs) | 234 | 分层屏障、每层和 outcome 的 exact snapshot | 保留屏障运行期状态供 mutation diff；新增 barrier 字段要同步稳定投影 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMutationGuard.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationGuard.cs) | 189 | 捕获、比较决策前后状态并构建违规报告 | 显式豁免 AI bookkeeping；报告最多64条，但任何已发现差异仍触发违规；不是回滚事务 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiMutationGuardMode.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationGuardMode.cs) | 5 | mutation 检查模式枚举 | Disabled 与 FullSnapshotDiagnostic 两种，是否编译诊断代码由构建开关决定 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiMutationSnapshot.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationSnapshot.cs) | 31 | 对 SnapshotState 的单次快照门面 | 只保存 baseline，Validate/CompareCurrentState 重新投影当前状态；不保存恢复副本 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiMutationSnapshotModel.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationSnapshotModel.cs) | 833 | 稳定值树、类型区分、复制与精确 diff 基础模型 | 避免使用 canonical serializer 丢失 null/顺序/类型诊断差异；约833行的自定义比较基础设施 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiMutationSnapshots.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationSnapshots.cs) | 1716 | 捕获 battle/unit/timeline/cell/装备/状态等权威字段 | SnapshotState 覆盖本体及格列；Facing 在 unit snapshot 中；新增 owner 字段必须显式扩展 capture/projection | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiMutationStableProjection.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationStableProjection.cs) | 1869 | 把嵌套状态、objective、装备与运行期状态投影稳定树 | 按各 objective subtype 穷尽投影；owner raw capture 用于保留 null/非法哨兵等诊断语义 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiMutationViolation.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiMutationViolation.cs) | 123 | 违规异常、报告以及 action/callsite metadata | 异常路径可保留 evaluator 原异常为 InnerException；报告属于 detached 诊断值 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiObjectiveActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiObjectiveActionEvaluator.cs) | 538 | Rescue/Escape/Escort/Defense/Intercept/NodeOperation/Control 的目标意图 | 先于 brain 求值；出口移动复用 query，节点交互先 preview；固定目标等待与寻路失败回退按模式区分 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiPayloadGuard.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiPayloadGuard.cs) | 599 | 对 command/preview/score/trace 等跨决策值执行 forbidden-object 检查 | 保证 payload 不含运行期 borrower 的诊断防线；手工 typed overload 需随 DTO 新字段维护 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiQueryService.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiQueryService.cs) | 803 | 提供单位 snapshot、技能记录、距离与正式 movement query 的只读入口 | Setup 清决策缓存并按内容 owner/revision 失效技能缓存；ClearRuntimeBindings 清所有借用与缓存 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiRandomChainSkillEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiRandomChainSkillEvaluator.cs) | 777 | 随机链候选池、有效人数和重复命中机会评分 | 不抽取正式随机目标；候选池与 random-chain metadata 必须对应正式规则 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiRetreatActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiRetreatActionEvaluator.cs) | 231 | 从当前可达锚点选择更安全的撤退落点 | 调用共享可达成本与 fast move preview；Escape SafetyGate 要求伤害威胁实际降低 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiRuntimeActionEntry.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiRuntimeActionEntry.cs) | 21 | immutable action definition 与运行期 metadata 的配对 | 不存场景节点或运行期 state；Metadata 仍是内部可变值，需要克隆边界 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiRuntimeActionPlan.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiRuntimeActionPlan.cs) | 638 | 每单位、每brain-state的 authored/generated action 缓存 | fingerprint 包含技能entry/等级和brain形状；依赖内容 definition 在 battle 内不变，Dispose 清借用 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiSafetyGate.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiSafetyGate.cs) | 75 | 按 offense/escape/survival/positioning/control/wait 拒绝危险候选 | 只读 score 的威胁投影；不同意图允许的风险不同，评分字段缺失会直接影响候选集 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreContextAdapter.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreContextAdapter.cs) | 348 | 把 query 的评分请求绑定到窄 score context | 校验 actor/skill/preview metadata 后转发 score service，不补建攻击命中预览 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreInput.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreInput.cs) | 1320 | 评分事实、各分项、命令/预览、fingerprint 和 trace 表面 | 大而可变的内部 DTO，新增事实需同时更新 seal、decision clone、trace；目前 Facing 进入命令 fingerprint | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreOrdering.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreOrdering.cs) | 60 | 较简洁的桶/击杀/总分/命中/成本排序入口 | 不是 DecisionEngine 正式使用的完整 CandidateOrdering；消费方必须按语义选择，不能随意替换 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreProfile.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreProfile.cs) | 393 | 诊断 fixture 用的可变评分参数与 ToDefinition | 生产作者是真实 JSON→immutable definition；不要把本类型当生产可变配置owner | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreProjection.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreProjection.cs) | 283 | score/profile 到 plain map 或 Request lease 的投影 | 显示/导出边界，不做战斗计算；新增分项需与 ScoreInput trace/clone 同步 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreRuntimeMetadata.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreRuntimeMetadata.cs) | 410 | 生成动作和评价过程的 typed metadata、trace转换与克隆 | 替代运行期散乱 metadata key；仍需维护 FromMetadata 与 ToTraceDictionary 双向字段表 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreService.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.cs) | 1656 | 评分主流程、profile选择、缓存作用域和总分聚合 | Begin/EndDecisionScope 清缓存；先 PopulateHitMetrics 再附加专项收益，普通fast预览命中问题见F-AI-01 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.Effects.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Effects.cs) | 2258 | 逐目标效果计划、伤害/治疗/状态/处决/友伤收益 | 调用正式 damage preview；伤害层不负责攻击AC命中检定；cache signature 包括 Facing | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.ForcedMove.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.ForcedMove.cs) | 359 | 位移落点的接战、地形、高度和施法者风险评分 | 消费 canonical ForcedMovePreview，wind push 按逐目标失败概率折算，不提交移动 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreService.Guard.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Guard.cs) | 492 | guarding 减伤窗口、进攻威胁预算与时间估计 | 按到下次行动TU和现有防护基线求边际；属于下一激活机会估值，非完整多回合模拟 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreService.HealingSuppression.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.HealingSuppression.cs) | 231 | 减疗的分时间段边际拒疗量 | 消费 StatusContributionPreview，考虑已有更强减疗/缺失HP/命中概率；不领取普通控制分 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.Helpers.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Helpers.cs) | 423 | 评分共享集合、footprint距离、位置目标与资源成本等工具 | 缓存仅在 decision scope 内复用；读取 geometry read view，不应隐式修复单位几何 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreService.IncomingDefense.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.IncomingDefense.cs) | 107 | incoming disadvantage 的下一敌方激活减伤机会 | 在 detached 单位上推进状态，复用 hit resolver 对比有无保护；固定位置/单次最佳威胁的边界须保留 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.LineThroughAttack.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.LineThroughAttack.cs) | 90 | 贯穿攻击途中与终点的成功数状态期望伤害 | 消费每阶段 reach/hit概率，按 weapon multiplier 缩放damage；主评分禁止再整体乘一次命中率 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.Position.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Position.cs) | 831 | 位置、距离、威胁、命中预览解释和资源百分比 | 空 hit_preview 默认100%，是F-AI-01最后的放大点；普通数值估计不拥有攻击规则 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.Projection.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Projection.cs) | 668 | 行动前后威胁与存活风险的 detached 投影 | 关联 SafetyGate，可改变最终候选集；是有限视野的机会投影，不是正式未来执行 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreService.RangedWeaponReaction.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.RangedWeaponReaction.cs) | 260 | 准备型远程武器反应的触发收益/威胁机会 | 读取 typed effect、status、weapon 与命中规则，不消耗反应次数 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiScoreService.Scoring.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Scoring.cs) | 1425 | damage/save估值、逐段路径收益及标准化辅助 | 正式 DamageResolver compact preview 只管伤害与豁免，不会回填 fast command 的攻击命中率 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.SequentialLineHit.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.SequentialLineHit.cs) | 44 | 顺序连击按到达概率和当前段命中率求期望 | 按 stage target index 缩放damage；缺stage返回空效果，避免假定后续必达 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.Taunt.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Taunt.cs) | 465 | 挑衅在下次敌方激活前对盟友的伤害缓解 | projection 推进冷却/AP/体力/状态，再通过 canonical cast-block callback；排除强制命中与direct effect | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiScoreService.Vulnerability.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Vulnerability.cs) | 116 | 易伤给其他盟友下一激活的最高可支付单体伤害增量 | 比较 detached 目标前后 canonical damage，固定位置且不模拟完整护盾消耗；这类限定不能被泛化为全战斗期望 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiService.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiService.cs) | 279 | AI 服务总入口、profile作用域与mutation诊断包装 | 正常/异常路径均 finally 清context并 EndDecisionScope；diagnostic违规抛错而不回滚 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiSkillAffordanceClassifier.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiSkillAffordanceClassifier.cs) | 472 | 从技能类型、目标模式和effect role归纳动作族 | 供 action生成和state条件消费；必须随新effect/variant更新，不能按具体skill id补规则 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiSkillAffordanceRecord.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiSkillAffordanceRecord.cs) | 87 | 一个技能的目标模式、作用角色、动作族和variant分类值 | Clone 用于plan/context隔离；是分类结果，不含执行授权 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiSkillCandidateScoreFacts.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiSkillCandidateScoreFacts.cs) | 9 | 蓄力等候选的最终体力与延迟TU事实 | 小型只读record；evaluator从canonical quote提供，不在scorer复制蓄力公式 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiStateResolver.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiStateResolver.cs) | 459 | 基于HP、距离、状态和affordance选择brain transition | 返回TransitionResult及条件trace，不在评估时提交单位状态；由Committer最终写入 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiTurnTracePayloadProjection.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiTurnTracePayloadProjection.cs) | 77 | turn trace 的 plain/Request lease 输出边界 | 投影遵守lease作用域；不可把Godot wrapper跨帧保存 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiTurnTraceProjection.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiTurnTraceProjection.cs) | 338 | 决策、transition、单位结果、execution result 的detached trace DTO | Clone复制score/trace，结果可在context清理后保存；字段变更要联动报告消费 | 结构分析 |
| [scripts/systems/battle/ai/BattleAiTypedActionHelper.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiTypedActionHelper.cs) | 878 | 技能availability、target排序、command构建、effect收集与canonical分流 | F-AI-01：只有屏障/特定机制/装备技能强制preview，普通unit攻击留下空hit_preview | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs) | 796 | 单体技能×目标×variant×蓄力×位移选项的候选评价 | F-AI-01：fast preview只做存活/阵营/范围/目标格，没有正式攻击命中事实 | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiUnitSnapshot.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiUnitSnapshot.cs) | 270 | 查询层单位/blackboard的plain快照 | FromUnit复制geometry/resources/skills与Facing；不暴露mutable BattleUnitState | 关键链复核 |
| [scripts/systems/battle/ai/BattleAiWaitActionEvaluator.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiWaitActionEvaluator.cs) | 310 | 主动休息、体力恢复目标和无可用攻击时待机 | HasAffordableLegalHostileSkill只读可用性/快速目标检查；rest阈值与正式恢复规则关联 | 结构分析 |
| [scripts/systems/battle/ai/IBattleAiScoreContext.cs](E:/game/magic/scripts/systems/battle/ai/IBattleAiScoreContext.cs) | 21 | 评分所需state/unit/grid/catalog/cast-block的最小接口 | 同时由Context与Adapter实现，Taunt/防护projection必须获得同一canonical callback | 关键链复核 |
| [scripts/systems/battle/ai/MoveToRangeScoreOrdering.cs](E:/game/magic/scripts/systems/battle/ai/MoveToRangeScoreOrdering.cs) | 347 | 距离移动候选的专用事实比较顺序 | 支持typed score与snapshot facts；与最终action跨族排序职责不同 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimAnalysisOutput.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimAnalysisOutput.cs) | 162 | 分析产物写入结果和批次退出码策略 | 区分完整批次、产物失败与未完成批次；不能把成功写文件等同模拟完成 | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimContentCatalog.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimContentCatalog.cs) | 67 | 加载/验证scenario JSON并维护definition索引 | 经strict content domain导入，诊断错误单独收集；不是运行期可变battle state | 结构分析 |
| [scripts/systems/battle/sim/BattleSimContentDefinitionProjector.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimContentDefinitionProjector.cs) | 280 | scenario/unit import model到immutable运行定义 | 投影基础属性、武器与地图格覆盖；作者默认与正式属性算法需要保持一致 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimContentProvider.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimContentProvider.cs) | 122 | 从process ContentSnapshot借用simulation所需definition | Dispose结束借用，不重建生产内容registry；提供skills/items/traits/bindings/brains/barriers | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimExecutionLoop.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimExecutionLoop.cs) | 361 | 推进simulation phase并判定结束/停滞/预算/无效runtime | ChoosingFacing手动单位自动ConfirmFacing，保留原Facing；使用runtime-state identity防旧state继续跑 | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimFactionMetricSummary.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimFactionMetricSummary.cs) | 94 | 阵营累计伤害、治疗、行动与技能计数 | 从指标payload汇总，计数归report层而非正式战斗状态 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimFilePayloadProjection.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimFilePayloadProjection.cs) | 356 | JSON文件需要的scenario/profile/run/summary facts | 输出层组装plain map和lease，与runtime diagnostic projection形状不同 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimFormalCombatFixture.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimFormalCombatFixture.cs) | 1532 | 用正式建卡、成长、装备与factory构建可重复roster | 内容definition按fixture复制索引；敌方typed roster保留runtime-only projection；大型测试基础设施需维护teardown | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimMetricsSnapshot.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimMetricsSnapshot.cs) | 228 | 冻结每单位/阵营指标及plain/lease输出 | Capture复制计数映射，避免runtime dispose后report仍借用metrics owner | 结构分析 |
| [scripts/systems/battle/sim/BattleSimOutputFiles.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimOutputFiles.cs) | 11 | 报告、trace和summary输出路径DTO | 只记录产物位置，不表示写入成功或样本完整 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimOverrideApplier.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimOverrideApplier.cs) | 515 | 对skills/brain/actions/profile做simulation-local copy-on-write patch | 复制索引且替换immutable definition；错误累积后runner拒绝开跑，不修改process snapshot | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimOverrideApplyResult.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimOverrideApplyResult.cs) | 32 | patch后的skills/brains/profile/faction profiles与错误 | 用于把新definition图交给单次runtime；Errors必须在Run前处理 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimOverridePatchDefinition.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimOverridePatchDefinition.cs) | 30 | 一个override的target/path/value及action定位 | 作者数据契约，实际支持路径及类型校验归OverrideApplier | 结构分析 |
| [scripts/systems/battle/sim/BattleSimProfileComparison.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimProfileComparison.cs) | 42 | baseline与candidate的计数/均值/胜率差DTO | 需同时阅读双方CompletedRunCount，部分完成样本差不应作为平衡结论 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimProfileDefinition.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimProfileDefinition.cs) | 28 | 冻结score profile与override patches | FreezeList持有immutable patch图，生产profile来源为content snapshot | 结构分析 |
| [scripts/systems/battle/sim/BattleSimProfileReportEntry.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimProfileReportEntry.cs) | 11 | profile、summary与逐seed run报告容器 | 按profile组织汇总和详细证据；不自行聚合数值 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimProfileSummary.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimProfileSummary.cs) | 57 | completed/unfinished分类及均值/胜率/技能总数 | CompletedRunCount是统计分母；RunCount包含失败与未完成样本 | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimReportBuilder.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimReportBuilder.cs) | 369 | 逐run归类后汇总profile，计算基线比较 | 只有BattleEnded且有FinalDecision进入均值；idle/budget/invalid分别计数，比较不能掩盖完成率差异 | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimReportFileWriter.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimReportFileWriter.cs) | 283 | 唯一产物路径、文件sink和报告/trace/summary写入 | 异常会清理本次不完整产物；I/O不是事务，外层仍需按输出失败退出码处理 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimReportProjection.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimReportProjection.cs) | 704 | 面向Godot边界的report/scenario/profile/metrics投影 | 大量显式字段映射，新增报告字段要同步FilePayloadProjection及trace summary | 结构分析 |
| [scripts/systems/battle/sim/BattleSimRunner.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimRunner.cs) | 464 | profile×seed批次编排、runtime setup/start/loop/report/销毁 | typed roster与context分离；catch保留运行失败并聚合dispose失败；普通scenario启动Elimination objective | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimRunReport.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimRunReport.cs) | 184 | 单次run终止状态、冻结终局、指标、trace和最终单位 | SetFinalDecision复制objective/outcome事实；完成需终止类型与final decision同时成立 | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimScenarioDefinition.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimScenarioDefinition.cs) | 239 | 冻结地图、单位定义、seed、时间和迭代参数 | 每run重建fresh units，经BattleStartUnitRoster交接；runtime context不重复塞双方unit payload | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimScenarioReport.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimScenarioReport.cs) | 66 | 批次profile报告、比较与输出路径 | HasIncompleteRuns等聚合事实向命令入口报告未完成，不只看胜负 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimScenarioUnitEntry.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimScenarioUnitEntry.cs) | 32 | 一个单位definition和坐标的scenario条目 | FromProjectedState/DeepClone隔离作者输入；生产运行期不会共用mutable unit | 结构分析 |
| [scripts/systems/battle/sim/BattleSimTerminationKind.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimTerminationKind.cs) | 20 | BattleEnded/IdleStall/IterationBudgetExhausted/InvalidRuntime闭集 | ToWireValue决定外部报告协议，不能把budget耗尽编码为平局或通过 | 关键链复核 |
| [scripts/systems/battle/sim/BattleSimTraceSummaryBuilder.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimTraceSummaryBuilder.cs) | 1552 | 将逐turn trace压缩为动作/失败/技能/最终事实摘要 | 1552行报告构建器，需保留与完整trace可追溯性；不能用摘要覆盖缺失的完整样本 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimTuningParameterCatalog.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimTuningParameterCatalog.cs) | 125 | 从统一JSON目录加载可调字段路径和边界 | 供C#调参验证，与Python侧共用数据目录；不从另一端源码反推参数 | 结构分析 |
| [scripts/systems/battle/sim/BattleSimUnitDefinition.cs](E:/game/magic/scripts/systems/battle/sim/BattleSimUnitDefinition.cs) | 73 | 冻结unit plain snapshot及运行期装备能力projection seed | CreateRuntimeState每次严格重建并重施projection seed；避免plain snapshot丢runtime-only能力 | 关键链复核 |
| [scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimGate.cs](E:/game/magic/scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimGate.cs) | 307 | 对生成装备闭包执行指定simulation gate并形成指标判定 | 生成内容诊断入口，不能混入常规回归suite；配置控制profile/seed/fixture | 结构分析 |
| [scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimScenarioFactory.cs](E:/game/magic/scripts/systems/battle/sim/generation/EquipmentClosureGenerationBattleSimScenarioFactory.cs) | 268 | 构造候选装备、baseline装备和控制敌方scenario | 正式装备投影后的ally与控制组需匹配，避免把fixture偏差当装备收益 | 结构分析 |
| [scripts/systems/battle/sim/generation/SkillGenerationBattleSimGate.cs](E:/game/magic/scripts/systems/battle/sim/generation/SkillGenerationBattleSimGate.cs) | 228 | 对生成技能执行scenario/profile/seed并收集gate结果 | 只在显式内容生成/强度验收中运行；失败与未完成样本须阻断证据结论 | 结构分析 |
| [scripts/systems/battle/sim/generation/SkillGenerationBattleSimScenarioFactory.cs](E:/game/magic/scripts/systems/battle/sim/generation/SkillGenerationBattleSimScenarioFactory.cs) | 323 | 判断可支持技能形状并生成强度对照scenario | IsSupportedCandidate限制实验适用面；不等于全部生产技能均得到模拟覆盖 | 结构分析 |
| [scripts/systems/battle/sim/generation/SkillGenerationBattleSimStrengthProjector.cs](E:/game/magic/scripts/systems/battle/sim/generation/SkillGenerationBattleSimStrengthProjector.cs) | 103 | 从profile summary映射技能强度sample | 消费aggregate数值，不拥有战斗算法；sample解释受完成率、scenario条件和baseline约束 | 结构分析 |

## 尚未验证与后续优先级

1. 首先对 F-AI-01 做 evaluator 级最小复现，比较同一攻击面对不同 AC/朝向的 AI rate 与正式 preview。现有直接 scorer 回归通过不能排除此问题。
2. 多目标组合剪枝、地面候选预筛、charge fallback、move-to-range 双求值分支本轮只完成结构和选定规则复核，未做所有技能×地形×体型×屏障的穷尽证明。
3. mutation 手工字段清单和三套 score 数据传播（事实、clone/fingerprint、trace/report）应随字段变更逐项核验；本次确认 Facing 已覆盖，未声称所有未来字段自动获得覆盖。
4. sim 报告层与fixture属于实验基础设施；没有运行模拟或benchmark，没有新的性能结论，也没有当前工作区全量回归PASS结论。

本范围已有未提交修改：`BattleAiDecisionResult.cs`、`BattleAiMutationSnapshots.cs`、`BattleAiScoreInput.cs`、`BattleAiScoreService.Effects.cs`、`BattleAiScoreService.Position.cs`、`BattleAiScoreService.Scoring.cs`、`BattleAiTypedActionHelper.cs`、`BattleAiUnitSnapshot.cs`、`BattleSimExecutionLoop.cs`。本报告分析包含这些当前内容，没有替换、回滚或提交它们。
