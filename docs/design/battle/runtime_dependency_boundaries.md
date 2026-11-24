# 战斗预览与运行时依赖边界

本文描述当前代码中的依赖方向与物理目录划分，不包含未来拆分计划。

## 技能预览、统一期望模型与 AI 评分

- `BattleRuntimeModule` 直接持有 `BattleSkillPreviewService`（位于 `runtime/preview/`），不再挂在 `BattleSkillExecutionOrchestrator` 下。所有后置预览逻辑（含装备伏击、防守、缉捕、仪式与法术/远程/近战装备强化预览）全部收拢到 `BattleSkillPreviewService`（主文件与 `.Augments.cs` / `.Targeting.cs` / `.Healing.cs` / `.SaveModifier.cs`），`BattleSkillExecutionOrchestrator` 仅负责正式执行期编排。
- `BattleSkillPreviewService` 在 canonical preview 阶段调用共享计算器 `BattleSkillExpectedOutcomeCalculator`（`rules/`）生成结构化 `BattleSkillExpectedOutcomePreview`（`core/BattleSkillExpectedOutcomeContracts.cs`），挂载到 `BattlePreview.ExpectedOutcomeTyped`。
- `BattleAiScoreService` 直接消费 `BattlePreview.ExpectedOutcomeTyped` 中的逐目标伤害、治疗、护盾、状态/控制、斩杀、改道/代伤、装备附带状态与伏击收益，不再重遍历 `effectDefinitions` 重复推导预览期望；仅在测试直接传入裸 `new BattlePreview()` 且未附带 `ExpectedOutcomeTyped`、或调用方在 `PreviewCommand` 后原地修改战斗状态导致 `StateFingerprint` 失效时调用共享计算器补建。
- `BattleAiTypedActionHelper.ResolveCanonicalUnitSkillPreview(...)` 不再维护手写 `RequiresCanonicalUnitSkillPreview` 白名单；只要快速前置预览合法且存在 `preview_command_callback`，统一经由 canonical preview 产出结构化期望。
- Unit / Multi-Unit / Ground 三类 AI 技能评估器共用 `BattleAiEquipmentAugmentSearcher`（`ai/`）完成装备法术强化、近战强化、远程强化与缉捕选项的统一贪心搜索。

目标校验（`BattleSkillTargetValidationService`，位于 `runtime/skills/`）拥有随机链候选池构建，随机链执行只消费候选池并按原顺序抽样、结算。校验器仅注入 `IBattleSkillTargetValidationRuntimePort` 与单一当前命令技能等级查询委托，销毁时清除两者引用。

共享规则与契约归属如下：

| 规则或契约 | 当前 owner | 消费者 |
| --- | --- | --- |
| 技能结构化期望结果契约 | `core/BattleSkillExpectedOutcomeContracts.cs` | preview、规则计算器、AI 评分 |
| 技能统一期望结果计算器 | `rules/BattleSkillExpectedOutcomeCalculator.cs` | `BattleSkillPreviewService`、`BattleAiScoreService`（裸预览回退） |
| 装备强化选项共用搜索器 | `ai/BattleAiEquipmentAugmentSearcher.cs` | Unit / Multi-Unit / Ground AI 评估器 |
| 效果目标筛选、稳定目标顺序、目标计划 | `BattleSkillTargetPlanRules` | 目标校验、执行、预览、地面效果 |
| 连锁伤害准备计划 | `BattleChainDamagePreparationRules` | 连锁执行、预览 bridge |
| 屏障裁剪结果合并 | `BattleGroundEffectClipRules` | 地面执行、地面预览 |
| 连击段效果及整数衰减 | `BattleRepeatAttackEffectRules` | 连击执行、预览、AI |
| 方向贯穿伤害倍率 | `BattleDirectionalPiercingRules` | 贯穿执行、预览、AI |
| 武器训练技能识别 | `BattleWeaponTrainingRules` | 熟练度结算、反击契约校验 |
| 伤害范围 | `core/BattleDamagePreviewContracts.cs` | preview、规则、HUD、AI、投影 codec |
| 地面屏障裁剪事实 | `core/BattleGroundEffectBarrierClipContext.cs` | 执行、预览、裁剪规则 |
| 连锁准备结果 | `core/BattlePreparedChainDamage.cs` | 执行、预览 |

预览端口只提供 `BattleStateReadView` 和按用途划分的规则查询，不返回真实 `BattleState`。单位 read view 不提供恢复可写 owner 的入口；需要可写输入的数值探针显式取得 detached 单位或 working set。精密射击等连续预览消耗由同一个 `BattleDetachedUnitPreviewScope` 维护，嵌套调用结束后恢复父作用域，避免同一预览内多副本破坏消耗顺序。预览不消费正式 RNG、资源、状态次数或装备 usage。同步伤害与装备反应的嵌套调用顺序保持同步。

## 运行时物理目录与窄端口隔离

`scripts/systems/battle/runtime/` 根目录不再保留平铺 `.cs` 文件，所有文件按架构层级与职责划入子目录，并与 `tools/architecture/layer_rules.json` 的目录 glob 一一对应：

| 物理目录 | 架构层 | 职责与内容 |
| --- | --- | --- |
| `runtime/composition/` | `composition` | `BattleRuntimeModule*.cs`、`BattleRuntimeModuleBorrowerSet.cs`、`BattleRuntimeServices.cs`、`IBattleLifecycleHook.cs` |
| `runtime/bridges/` | `composition` | 所有 `*BridgeService*.cs` 与 `BattleRuntimeCounterattackWeaponAttackDefinitionBridge.cs`（`BattleRuntimeModuleBorrower` 纯适配器） |
| `runtime/contracts/` | `domain_state` | `BattleBarrierStore.cs`、`BattleMovePathResult.cs`、`BattleMovePathResultProjection.cs` |
| `runtime/presentation_capture/` | `domain_runtime` | 各类 `*PresentationCapture.cs`、`BattlePresentationParticipantCapture.cs`、`BattleActionUnitSnapshotCapture.cs`、`BattleBarrierVisualSnapshotCapture.cs`、`BattleOrbitFormationCapture.cs` |
| `runtime/queries/` | `domain_runtime` | `BattleMovementQueryService*.cs`、`BattleSkillAvailabilityService.cs` |
| `runtime/execution/` | `battle_skill_execution` | `BattleSkillExecutionOrchestrator*.cs`、`BattleChainDamageService.cs`、`BattleRandomChainSkillService.cs`、`BattleNineEchoFinalHammerResolver.cs`、`IBattleSkillExecutionRuntimePort.cs` |
| `runtime/preview/` | `battle_runtime_isolated` | 命令/技能预览服务、预览端口与预览规则 |
| `runtime/timeline/` | `battle_runtime_isolated` | 时间轴驱动、施法读条、回合/状态结算、延迟区域、目标求值及端口 |
| `runtime/ground/` | `battle_runtime_isolated` | 地面效果、坐标收集、位移重定位、校验及端口 |
| `runtime/movement/` | `battle_runtime_isolated` | 移动执行、命令、冲锋、强制位移上下文、隐匿及端口 |
| `runtime/ai/` | `battle_runtime_isolated` | AI 决策绑定服务及端口 |
| `runtime/reactions/` | `battle_runtime_isolated` | 触发法术、反击、即时武器攻击、武器攻击提交、动作协调器、效果上下文及端口 |
| `runtime/barriers/` | `battle_runtime_isolated` | 屏障、分层屏障、屏障结果解析及端口 |
| `runtime/equipment/` | `battle_runtime_isolated` | 装备能力/远程/时间/移动领域/换装/防守/治疗/洞察/仪式/空间运行时及端口 |
| `runtime/setup/` | `battle_runtime_isolated` | 布阵、单位工厂、可达性、开战快照/花名册、被动/特性投影及端口 |
| `runtime/settlement/` | `battle_runtime_isolated` | 战报指标、评分、贡献账本、战利品结算及端口 |
| `runtime/skills/` | `battle_runtime_isolated` | 目标校验、结果提交、特殊技能、连击、陨星雨、护盾、熟练度、魔法反噬、目标收集及端口 |

## 模块绑定与生命周期

`BattleRuntimeModule.BindRuntimeSidecars()` 集中绑定模块级服务，在构造完成、`FinishSetup` 和显式更换 damage resolver 时调用。`BattleRuntimeModuleBorrowerSet` 仅持有 `runtime/bridges/` 下的纯 bridge 适配器，按依赖正序绑定、逆序解绑；所有 `battle_runtime_isolated` 与 `battle_skill_execution` 服务只通过各自 `IBattle*RuntimePort` 窄端口借用运行时能力，不持有 `BattleRuntimeModule` 引用也不继承 `BattleRuntimeModuleBorrower`。

普通查询与命令入口调用 `AssertRuntimeAvailable()`，只检查模块生命周期和是否完成组合，不重新调用整组 `Setup`。`RuntimeSidecarBindingGeneration` 用于观察显式重新组合；反复移动查询不会增加该值。

战斗状态切换仍由 `BindRuntimeBattleState` 关闭上一战斗的反应边界、清理 AI 决策上下文并开始新的 cache epoch。`Dispose` 按 borrower 逆序解除引用，查询不得使已销毁的服务恢复可用。

## 编译期门禁

`tools/architecture/layer_rules.json` 的编译期 Roslyn 语义门禁：

- `scripts/systems/battle/runtime/` 不再有文件落入 `application` 层；全部通过物理子目录映射至 `composition`、`domain_state`、`domain_runtime`、`battle_skill_execution` 或 `battle_runtime_isolated`。
- `battle-isolated-to-hub` 同时禁止 `battle_runtime_isolated` 与 `battle_skill_execution` 引用 `composition`、`content_authoring`、`presentation`、`presentation_isolated`，彻底消除对 `BattleRuntimeModule` 与 bridge 层的反向直连。
- `preview-to-skill-execution` 继续禁止 `battle_runtime_isolated` 引用 `battle_skill_execution`。
- `tools/architecture/layer_baseline.json` 保持空表（0 条豁免）。

主项目构建执行这些语义检查；行为验证仍由正式回归测试与 `Magic.ArchitectureAnalyzers.Tests` 负责。
