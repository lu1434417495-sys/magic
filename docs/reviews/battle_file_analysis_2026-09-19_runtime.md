# 战斗 runtime 文件粒度分析（2026-09-19）

本报告只分析当前工作区 `scripts/systems/battle/runtime/*.cs`。初次清点为 130 文件；分析期间其他任务新增 `BattleBlinkStrikePresentationCapture.cs`，并修改了切入攻击执行器，本报告落盘清点为 **131 文件、68,427 行**。HEAD 初始与落盘均为 `9d71a0f425e82c4412c7f36b046e555c29a47c9e`；工作区已有大量未提交/未跟踪改动。本次仅写本报告及同名 JSON，未修改战斗源码，未运行 build/测试。

“结构分析”表示检查类型、公开/内部入口、实际符号依赖和代表性实现；“关键链复核”表示额外跟踪下面注明的跨文件执行顺序与状态所有权，**不表示逐行读完该大文件或整个目录**。共有 19 文件做了关键链复核，其余为结构分析。JSON 保留逐文件行数与 SHA-256；工作区继续变化时这些数据只代表落盘快照。

## 发现

### [P2] 临时召唤的 TU 到期仅在行动结束清理，过期单位仍能进入下一次行动

定位：`scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:1000`；协作证据为 `BattleEquipmentSummonResolver.cs:363`、`:495` 与 `BattleTimelineDriver.cs:203`、`:357`、`:574`。

`BuildSummonedUnit` 将到期时间设为 `current_tu + DurationTu`，`RemoveExpiredSummonedUnits` 在 TU 达标时清除单位；但全仓唯一生产调用位于 `ResolveTurnEnd`。时间轴推进并未调用到期清理，ready 收集与激活只检查 alive/stasis。因此召唤物到期时，只要尚未有任何单位结束行动，它仍被视为存活、继续占格、计入目标/胜负判断；若该召唤物先获得行动，还可以在自己的结束钩子清理前多行动一次。这不是只有自造内容才能触发：正式装备配置包含狼灵 `duration_tu=60`（`data/configs/json/equipment_abilities/equipment_abilities.json:12666`）和乌鸦 `duration_tu=60`（同文件 `:21204`）。

现有 `tests/battle_runtime/runtime/run_wolf_bow_weapon_ability_regression.cs:263`–`:287` 手工设置 TU 后直接调用 `ResolveTurnEnd`，覆盖清理器本身，却绕过了真实 timeline 调度缺口。修复方向是让 timeline 在到期 TU 的统一 timed-effects 阶段提交召唤清理，传入当前 batch，在 ready 收集/激活前使其失效，并补“恰好到期且召唤物优先 ready”的真实推进回归。这里为静态调用链证据，未声称动态复现。

## 关键调用链与状态 owner

1. **开战与内容**：`BattleSessionFacade` → `BattleRuntimeModule.StartBattle*` → `BattleUnitFactory` / `BattleStartUnitRoster` → `BattleSpawnPlacementService` + reachability → `BattleRuntimeModule.Objectives.InitializeBattleObjective`。`BattleState` 是战斗状态权威；roster 只交接 fresh unit graph，内容 definition 从 process snapshot 借用，runtime 不重新加载 authored Resource。
2. **命令与反应**：`BattleRuntimeModule.IssueCommand` → objective mutation scope → `IssueCommandCore` reaction root + player origin → `ExecuteCommandCoreIntoBatch` → movement/skill/equipment/objective owner → reaction drain → `CompleteCommandOrRequestFacing` → 统一 objective 求值。`BattleAttackActionCoordinator` 管 root/action/depth，`BattleEffectExecutionContextService` 管 origin，两者职责不同。
3. **技能 preview/execute**：`BattleCommandPreviewService` → entry availability → `BattleSkillPreviewService` + `BattleSkillTargetValidationService` + shared rules；正式执行仍由 `BattleSkillExecutionOrchestrator` 扣费、分派效果、提交 mastery/死亡/反应。Preview 服务不持有执行器。目标计划/裁剪/伤害结果逐步变为独立 typed 契约，但 mutable/read-view 重载和专用 partial 仍需成对审查。
4. **移动与切背**：普通 Move → `BattleMovementService.HandleMoveCommand` → shared path query → 逐格 movement/barrier/terrain contact → 实际路径进 batch。切背 → shared `BattleRearAttackRules.BuildPlan` → preview 投影落位副本 → 扣费后 `BattleMovementService.RearAttack.ExecuteRearAttackLanding` 重验冻结目的地 → contingency position hook → 再验实际落点 → 正式武器伤害。它不是第二次普通 Move，也不额外扣移动点。
5. **朝向与时钟**：`BattleRuntimeModule.Facing` 只在主动命令提交阶段转向目标，manual 行动耗尽 AP/Wait 后进入 `ChoosingFacing`；confirm 后 `BattleTimelineDriver.EndActiveTurn` 才跑 turn-end hooks。driver 持有 TU/phase/ready 的推进顺序；`BattleRuntimeSkillTurnResolver` 持有 cooldown/status tick/duration/turn-start 调度；`BattleCastingTimeService` 持有 pending cast。每个 step 先冻结 stasis/pending 集合，避免状态在本步末到期后获得整步进度。
6. **装备与反击**：rules 只借 equipment query/sink 端口；装备 runtime 聚合 trigger 再派发 state/status/direct/area/summon/mark 等 resolver。DamageResolver 发布攻击 fact → CounterattackSystem 去重排队 → drain 时 QueryService 重验 → ImmediateWeaponAttackService → WeaponAttackOutcomeCommitter；attempt cost 在 eligibility 后、chance RNG 前提交。
7. **释放顺序**：module Dispose 先结束 decision borrower/AI plans、停止 reaction、清 contingency capability，再逆序关闭 16 个 module borrower，释放 sidecars/领域服务，解绑装备端口，清 content/state，最后关闭 owned terrain native resource。`BattleRuntimeServices` 的 battle cache 生命周期与 decision callback 生命周期明确分开。

## 结构性观察与未验证风险

- 当前有 **20 个文件超过 1000 行**。最大文件是 `BattleEquipmentAbilityRuntimeService.cs`（3688）、module 主体（3201）、技能执行主文件、turn resolver、movement query；这说明后续深审的预算热点，不单凭体量判为 bug。尤其多个 partial 是同一个类/同一个状态 owner，物理拆文件本身不能证明低耦合。
- `BattleLayeredBarrierService.cs` 只有一个空派生声明，真实实现集中于 `BattleBarrierService.cs`；读调用者时应跳转到后者。
- `IssueCommandCore` 第二个 `completionBoundary`（当前 `BattleRuntimeModule.cs:1280` 附近）创建时外层 using 仍未 Dispose。`CompleteBoundary` 只有深度 1 才 drain，所以这个新 scope 本身不产生第二次 drain。当前 turn-end 分支仅做状态/计数/召唤清理，尚未确认可触发新的武器攻击，因此本次**不把它列为行为 bug**；若扩展 turn-end 攻击/反应，必须先厘清该 scope 协议。
- `BattleCommandPreviewService` 可对非 active unit 建候选 preview，执行入口则严格限制当前 active；这服务 AI/hover 查询，不能简单以这项差异认定 bug。真正需保持一致的是同一合法提交时点的目标、费用、路径、命中/伤害和效果规则。
- 切背展示 capture 是分析期间新增内容；此处补做结构检查，未验证它与最新 UI/presentation 消费者的完整集成，也未拿瞬时新增状态当稳定缺陷上报。
- 测试仅做定位与断言阅读：facing、shadow strike、wolf bow、既有反应与生命周期读集。没有运行 focused suite/full suite/coverage/native UI，因此没有这些维度的 PASS 或覆盖率结论。

## 每文件覆盖表

所有文件均位于 `scripts/systems/battle/runtime/`；链接指向当前工作区原文件。

| 文件 | 行数 | 职责 | 主要边界/观察 | 分析深度 |
|---|---:|---|---|---|
| [AscensionTraitResolver.cs](E:/game/magic/scripts/systems/battle/runtime/AscensionTraitResolver.cs) | 107 | 升华身份被动与种族技能次数投影 | 入口 ApplyToUnit；消费 PassiveSourceContext，不拥有战斗时钟 | 结构分析 |
| [BattleAiDecisionBindingBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleAiDecisionBindingBridgeService.cs) | 207 | AI 决策端口到 module 的适配 | 显式实现 IBattleAiDecisionBindingRuntimePort；borrower set 管理接线 | 结构分析 |
| [BattleAiDecisionBindingService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleAiDecisionBindingService.cs) | 246 | 每单位 AI action plan 与决策上下文绑定 | 持有 plan 表；通过弱端口读取内容/服务，ClearAiActionPlans 清理 | 结构分析 |
| [BattleAttackActionCoordinator.cs](E:/game/magic/scripts/systems/battle/runtime/BattleAttackActionCoordinator.cs) | 602 | 反应根 batch、logical attack 栈与排空边界 | 只有最外层 CompleteBoundary 调 Drain；限制嵌套深度与工作项 | 关键链复核 |
| [BattleBarrierOutcomeResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleBarrierOutcomeResolver.cs) | 584 | 屏障穿越的伤害、状态、放逐结果提交 | 弱借 module；伤害/豁免与单位清理仍委派正式 resolver | 结构分析 |
| [BattleBarrierService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleBarrierService.cs) | 1341 | 多层屏障创建、穿越、法术交互和地面裁剪 | preview session 克隆屏障以按命中顺序模拟破层；执行写真实 store | 结构分析 |
| [BattleBarrierStore.cs](E:/game/magic/scripts/systems/battle/runtime/BattleBarrierStore.cs) | 329 | 屏障实例的 typed 存储、克隆和 payload 边界 | 区分正式 snapshot 与 mutation exact snapshot；不能把投影当状态 owner | 结构分析 |
| [BattleBlinkStrikePresentationCapture.cs](E:/game/magic/scripts/systems/battle/runtime/BattleBlinkStrikePresentationCapture.cs) | 95 | 切入攻击的命令内展示事实捕获 | 分析期间新增；Dispose 发布 detached 前后快照，尚未做完整集成验证 | 结构分析 |
| [BattleCastingTimeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleCastingTimeService.cs) | 911 | 读条/蓄力启动、推进、中断和完成 | 冻结成本事务与风蓄快照；位置/控制/武器/目标失效重验 | 关键链复核 |
| [BattleChainDamageService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleChainDamageService.cs) | 200 | 连锁伤害准备结果的逐跳执行 | 准备委派 BattleChainDamagePreparationRules；执行需共用 action context | 结构分析 |
| [BattleChangeEquipmentResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleChangeEquipmentResolver.cs) | 1526 | 战斗中换装的校验、费用、状态和报告 | 同时触及成员装备视图与战斗投影；回滚/持久提交边界需联合 gateway 验证 | 结构分析 |
| [BattleChargeBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleChargeBridgeService.cs) | 248 | 冲锋 runtime capability 适配 | 显式实现 IBattleChargeRuntimePort；桥保留跨 owner 调用顺序 | 结构分析 |
| [BattleChargeResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleChargeResolver.cs) | 2506 | 冲锋路径、推挤、逐步 AoE 和攻击提交 | 2500+ 行并包含 preview 与 mutable/read-view 重载；分步屏障和接触是重点 | 结构分析 |
| [BattleCommandPreviewBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleCommandPreviewBridgeService.cs) | 85 | 命令 preview 的 module 适配 | 暴露状态、移动/技能/换装/目标交互查询；逻辑在服务和规则层 | 结构分析 |
| [BattleCommandPreviewService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleCommandPreviewService.cs) | 327 | 通用命令预览分发与技能入口检查 | 先 modal/存活 gate；装备技能反应使用 detached state；允许非 active unit 查询属现有查询契约 | 关键链复核 |
| [BattleContingencyBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleContingencyBridgeService.cs) | 297 | 预置法术事件、auto-cast 与角色写回桥 | 同步复用 batch；setup consumed 通过角色 gateway 验证/提交 | 结构分析 |
| [BattleContingencySystem.cs](E:/game/magic/scripts/systems/battle/runtime/BattleContingencySystem.cs) | 1195 | 预置法术实例、释放上下文与队列 | 弱借窄端口；拥有释放/排队状态，BeforeDamageResolved 介入伤害生命周期 | 结构分析 |
| [BattleContributionEvent.cs](E:/game/magic/scripts/systems/battle/runtime/BattleContributionEvent.cs) | 64 | 贡献事件及关系/来源枚举值映射 | plain 值模型；不自行执行奖励 | 结构分析 |
| [BattleContributionEventBuilder.cs](E:/game/magic/scripts/systems/battle/runtime/BattleContributionEventBuilder.cs) | 161 | 单位/字典到贡献事件转换 | 归一化关系和来源；Dictionary 解析属于边界 | 结构分析 |
| [BattleContributionEventProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleContributionEventProjection.cs) | 28 | 贡献事件的 Godot 字典投影 | 输出视图，不是 ledger owner | 结构分析 |
| [BattleContributionLedger.cs](E:/game/magic/scripts/systems/battle/runtime/BattleContributionLedger.cs) | 24 | 战斗贡献事件列表 | Clear/Add 单一集合 owner；奖励计算由 rating 消费 | 结构分析 |
| [BattleCounterattackQueryService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleCounterattackQueryService.cs) | 153 | 反击 actor pair、资格和即时攻击计划构建 | Drain 时重验当前事实，避免排队时快照过期 | 结构分析 |
| [BattleCounterattackSystem.cs](E:/game/magic/scripts/systems/battle/runtime/BattleCounterattackSystem.cs) | 297 | 攻击事实入队、去重和反击 drain | 按 action/attacker/defender 去重；资格后才扣 attempt cost、掷 chance | 关键链复核 |
| [BattleDelayedAreaEffectSystem.cs](E:/game/magic/scripts/systems/battle/runtime/BattleDelayedAreaEffectSystem.cs) | 249 | 装备延迟区域效果调度 | 按 current TU 到期物化 terrain effect；Dispose/clear 清运行时绑定 | 结构分析 |
| [BattleEffectExecutionContextService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEffectExecutionContextService.cs) | 88 | 效果来源的同步 LIFO scope 栈 | Clear 用 generation 使旧 scope 失效；攻击必须有显式 origin | 关键链复核 |
| [BattleEquipmentAbilityConditionEvaluator.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs) | 861 | 装备能力条件组与事实解析 | 支持事实数值聚合/状态/标签/邻近计数；借同级状态和标记 resolver | 结构分析 |
| [BattleEquipmentAbilityRuntimeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs) | 3688 | 装备触发总编排与 action 分发 | 3688 行最大单文件；按 trigger 的 action 子集分支，query/sink 端口需一致绑定 | 关键链复核 |
| [BattleEquipmentAbilityStateResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityStateResolver.cs) | 469 | 装备 ability state、usage/once scope 和派生状态 | 战斗内与持久计数分开；跨装备 instance/source 的键语义是主要边界 | 结构分析 |
| [BattleEquipmentAreaActionResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAreaActionResolver.cs) | 403 | 装备延迟区域、地形效果与边特征 action | 委派 terrain/grid；掷骰与创建必须在正式 action 中执行 | 结构分析 |
| [BattleEquipmentAttackModifierResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAttackModifierResolver.cs) | 1282 | 装备命中、AC、暴击、伤害修正查询 | 实现规则层 query 端口；攻击来源/主手匹配控制投射类别和附伤 | 结构分析 |
| [BattleEquipmentDirectEffectActionResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentDirectEffectActionResolver.cs) | 815 | 装备直接伤害/治疗/AP/耐久/附骰 action | 委派正式伤害 resolver；预览采用期望治疗分支 | 结构分析 |
| [BattleEquipmentSkillTriggerActionResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentSkillTriggerActionResolver.cs) | 425 | 装备触发技能的目标收集、过滤与执行/预览 | 需保持 trigger origin，避免把装备触发当玩家主动技能 | 结构分析 |
| [BattleEquipmentStatusActionResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentStatusActionResolver.cs) | 569 | 装备状态创建、清除、消层及来源绑定清理 | source-bound provenance 与装备移除联动；时间锚由 runtime 初始化 | 结构分析 |
| [BattleEquipmentSummonResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentSummonResolver.cs) | 733 | 召唤、消耗、过期、生成位置和来源索引 | 确认 P2：过期清理唯一 caller 在 turn end，而非 timeline 到期 | 关键链复核 |
| [BattleEquipmentTargetMarkResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentTargetMarkResolver.cs) | 867 | 装备目标标记、镜像状态、时效及过期 action | 标记与 status 是两套关联存储；死亡/换装清理须同步 | 结构分析 |
| [BattleForcedMoveContext.cs](E:/game/magic/scripts/systems/battle/runtime/BattleForcedMoveContext.cs) | 46 | 强制位移的方向/目的地 typed 输入 | 静态构造器归一化方向，不移动单位 | 结构分析 |
| [BattleGroundEffectApplicationResult.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundEffectApplicationResult.cs) | 17 | 地面单位/地形/推风效果结果值 | typed 结果记录承载变化，不持有运行时 owner | 结构分析 |
| [BattleGroundEffectApplicationResultProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundEffectApplicationResultProjection.cs) | 30 | 地面效果结果边界投影 | 仅字典输出适配 | 结构分析 |
| [BattleGroundEffectBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundEffectBridgeService.cs) | 460 | 地面效果 family 的 runtime 适配 | 端口较宽；包含伤害、目标计划、屏障、mastery 的跨 owner 转发 | 结构分析 |
| [BattleGroundEffectCoordService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundEffectCoordService.cs) | 393 | 地面效果坐标、目标计划与目标收集 | 弱借 runtime/parent；面积和 target plan 委派共享规则 | 结构分析 |
| [BattleGroundEffectService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundEffectService.cs) | 1494 | 地面技能单位效果/地形效果的执行总编排 | 拥有 coord/relocation/validation 子服务；teardown 需反序断开兄弟引用 | 结构分析 |
| [BattleGroundRelocationService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundRelocationService.cs) | 619 | 地面 blink/jump/retreat 等施术者移动 | 区分普通路径、跳跃和瞬移，不应统一套普通 Move 费用/朝向 | 结构分析 |
| [BattleGroundSkillValidationResult.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundSkillValidationResult.cs) | 132 | 地面校验结果与 payload 解码 | Allowed、坐标、费用、信息有 typed 表达；旧字典转换不等于兼容授权 | 结构分析 |
| [BattleGroundSkillValidationService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleGroundSkillValidationService.cs) | 1072 | 地面技能面积、占位、footprint 与特殊门槛校验 | 同时服务 mutable/read-view；与 coord/relocation family 弱借用 | 结构分析 |
| [BattleImmediateWeaponAttackService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleImmediateWeaponAttackService.cs) | 562 | 反击/装备即时武器攻击的准备与提交 | 资格查询、独立 attack plan、共用 outcome committer | 结构分析 |
| [BattleLayeredBarrierService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleLayeredBarrierService.cs) | 1 | BattleBarrierService 的空派生类型 | 只有 1 行，无独立行为 owner；类名不能被误当第二套屏障实现 | 结构分析 |
| [BattleMagicBacklashProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMagicBacklashProjection.cs) | 66 | 法术失控 typed 结果到 Godot 投影 | 仅边界转换 | 结构分析 |
| [BattleMagicBacklashResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMagicBacklashResolver.cs) | 334 | 法控检定后反噬、暴击奖励与地面漂移 | 在成本后执行；地面候选用 grid，单位资源变更需反馈 batch | 结构分析 |
| [BattleMeteorSwarmResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMeteorSwarmResolver.cs) | 2209 | 陨石群专用预览计划、命中和地形执行 | 2200+ 行且特例明确；水平投射屏障豁免不能推广到普通 AoE | 结构分析 |
| [BattleMetricsCollector.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMetricsCollector.cs) | 318 | 战斗统计计数器与 unit/faction entry | 弱借 module；只记录指标，不应触发 auto-cast | 结构分析 |
| [BattleMetricsProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMetricsProjection.cs) | 76 | 统计状态的 Godot 输出 | 按 entry/int map 投影 | 结构分析 |
| [BattleMetricsReportService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMetricsReportService.cs) | 170 | metrics/report/effect-origin 跨 owner 记录桥 | 来源附着与贡献记录集中，实际奖励仍由 rating/mastery owner | 结构分析 |
| [BattleMovementCommandService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovementCommandService.cs) | 157 | module 普通移动、交换与强制位移门面 | 弱借 module，真正路径提交在 MovementService/特殊位移 resolver | 结构分析 |
| [BattleMovementQueryService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovementQueryService.cs) | 2634 | AI 寻路 workspace、拓扑/目标/距离缓存 | battle epoch 与 decision 绑定分离；2634 行热路径应以 benchmark 证据判断性能 | 结构分析 |
| [BattleMovementService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovementService.cs) | 1029 | 普通移动和技能步进提交及移动费用 | preview/execute 共用路径；真实逐步路径进 batch，屏障/接触可能提前拦停 | 关键链复核 |
| [BattleMovementService.RearAttack.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovementService.RearAttack.cs) | 43 | 切背计划与扣费后的落点重验/提交 | 固定已选择目的地；落位后 contingency 再检，不给予第二次 blink | 关键链复核 |
| [BattleMovePathResult.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovePathResult.cs) | 30 | 移动合法性、成本、路径与执行结果值 | typed 路径输出；ToPathArray 是边界转换 | 结构分析 |
| [BattleMovePathResultProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovePathResultProjection.cs) | 79 | 路径、树和执行结果投影 | 输出仅用于外部消费者 | 结构分析 |
| [BattleNineEchoFinalHammerResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleNineEchoFinalHammerResolver.cs) | 228 | 九响终锤逐次命中/终击奖励 | 明确专用规则；debuff/终击伤害与 shared resolver 协作 | 结构分析 |
| [BattleObjectiveEvaluationService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleObjectiveEvaluationService.cs) | 469 | 九类 objective 的纯决策求值 | Evaluate 分派；终局提交归 module，不直接写世界状态 | 结构分析 |
| [BattleRandomChainSkillService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRandomChainSkillService.cs) | 210 | 随机链目标抽样与逐段执行 | 使用 target validation 候选池和 shared action context；preview 不随机抽样 | 结构分析 |
| [BattleRangedWeaponReactionPreviewBuilder.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRangedWeaponReactionPreviewBuilder.cs) | 108 | 远程武器反应技能的展示公式 | 输出武器族/防御/伤害标签说明，非反击概率预测 | 结构分析 |
| [BattleRatingMemberStats.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRatingMemberStats.cs) | 38 | 队员结算统计快照 | FromUnit 提取成员维度，不能把临时 summon 当持久成员 | 结构分析 |
| [BattleRatingProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRatingProjection.cs) | 52 | rating 统计字典投影 | 不执行熟练度奖励 | 结构分析 |
| [BattleRatingSystem.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRatingSystem.cs) | 511 | 贡献、评分、胜利成就和战后奖励 | 借角色 rating gateway；mastery 数量由统一服务换算 | 结构分析 |
| [BattleReactionBoundarySafetyRules.cs](E:/game/magic/scripts/systems/battle/runtime/BattleReactionBoundarySafetyRules.cs) | 23 | 反应嵌套/工作项限制与 drain 契约 | 异常即终止根边界，不能默默截断战斗结果 | 结构分析 |
| [BattleRepeatAttackResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRepeatAttackResolver.cs) | 1061 | 多次攻击阶段规格、费用与逐段结算 | 正式攻击保持单 logical action/多命中；preview stage 与 execution 段数须共享 | 结构分析 |
| [BattleRuntimeLootResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeLootResolver.cs) | 501 | 击倒掉落和战斗结算掉落请求 | 生成 typed request；随机装备实例化/唯一装备转移在 game_runtime 事务 | 结构分析 |
| [BattleRuntimeModule.AiTrace.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.AiTrace.cs) | 355 | AI 回合前后快照与执行 trace 投影 | trace 由 module 持有；记录不应改变决策结果 | 结构分析 |
| [BattleRuntimeModule.ContentSync.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.ContentSync.cs) | 376 | 内容索引替换、rebind 和 borrower 清理 | 先清 decision/plan；失败不保留半绑定 AI plan | 关键链复核 |
| [BattleRuntimeModule.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.cs) | 3201 | 战斗组合根、开战、advance/issue、结束与生命周期 | 拥有 state/服务；大的 partial family 仍是同一 owner，不能按文件数视为解耦 | 关键链复核 |
| [BattleRuntimeModule.DomainPorts.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.DomainPorts.cs) | 64 | terrain/fate 等领域窄端口的显式实现 | 领域 owner 不反向持有 concrete module | 结构分析 |
| [BattleRuntimeModule.Facing.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.Facing.cs) | 120 | 起始朝向、行动后选择朝向和主动技能转向 | reaction drain 后进入 ChoosingFacing；确认才运行 turn-end hooks | 关键链复核 |
| [BattleRuntimeModule.Helpers.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.Helpers.cs) | 159 | module 字典/数组边界转换 helper | 纯辅助 partial，非独立服务；plain/typed 主状态不要回退为动态 payload | 结构分析 |
| [BattleRuntimeModule.Objectives.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.Objectives.cs) | 501 | objective 初始化、场景 actor、交互和原子终局 | Begin/EndObjectiveMutation 延迟统一求值；失败不回退为歼灭 | 结构分析 |
| [BattleRuntimeModule.RuntimeEffects.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.RuntimeEffects.cs) | 727 | module 到各效果 owner 的运行时门面 | 地面/护盾/状态/伤害提交转发；不是独立效果存储 | 结构分析 |
| [BattleRuntimeModuleBorrowerSet.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModuleBorrowerSet.cs) | 162 | module-owned borrower 的固定拓扑 | 当前 16 个正序绑定、逆序释放；弱引用不能代替显式解绑 | 关键链复核 |
| [BattleRuntimeServices.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeServices.cs) | 475 | sidecar 与 decision-scoped AI helpers 组合 | EndBattle 清 AI 绑定/路径 epoch；Dispose 断开 owned sidecars，保留首个异常 | 关键链复核 |
| [BattleRuntimeSkillTurnResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeSkillTurnResolver.cs) | 2717 | 回合控制、冷却、状态 tick/duration 与费用事务 | 2717 行聚合多个时间职责；time-stasis、pending、AP-reset 相邻顺序敏感 | 结构分析 |
| [BattleShieldApplyResultProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleShieldApplyResultProjection.cs) | 14 | 护盾结果到字典的投影 | 不处理护盾存续时间 | 结构分析 |
| [BattleShieldService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleShieldService.cs) | 490 | 护盾值掷骰、来源和写入 | 预览依赖 ShieldPreviewRules；duration 推进归 turn/timeline | 结构分析 |
| [BattleSkillAvailabilityService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillAvailabilityService.cs) | 499 | 已学/装备授予技能入口、来源与可用性 | SkillEntryId/skill level/usage 是入口真相，不能只用 skill_id 判断 | 结构分析 |
| [BattleSkillExecutionOrchestrator.AutoCast.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.AutoCast.cs) | 563 | 同步自动施法的 unit/ground/特殊分派 | scoped skill level 用 IDisposable 恢复；不等同手动主动法术反应入口 | 结构分析 |
| [BattleSkillExecutionOrchestrator.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.cs) | 2832 | 技能成本后执行和 outcome 管线 | 拥有 preview/target/chain/random-chain 子服务；rear landing 后仍走正式武器链 | 关键链复核 |
| [BattleSkillExecutionOrchestrator.DefinitionGates.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.DefinitionGates.cs) | 63 | effect definition 能力门禁 | 共享 BattleUnitSkillDefinitionExecutionRules，避免执行器自己维护另一份白名单 | 结构分析 |
| [BattleSkillExecutionOrchestrator.DirectionalPiercing.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.DirectionalPiercing.cs) | 120 | 定向穿刺 command 执行 | typed 目标计划、成本/朝向/屏障/逐目标结果链 | 结构分析 |
| [BattleSkillExecutionOrchestrator.GroundBarrierClip.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.GroundBarrierClip.cs) | 90 | 地面效果屏障裁剪上下文与 mastery | 单位效果/地形效果消费各自裁剪结果，避免二次解释 | 结构分析 |
| [BattleSkillExecutionOrchestrator.Helpers.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.Helpers.cs) | 202 | orchestrator typed/字典转换 helper | 同一 partial owner 的边界辅助 | 结构分析 |
| [BattleSkillExecutionOrchestrator.IncomingDefense.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.IncomingDefense.cs) | 26 | 被攻击劣势贡献的熟练度 sink | 伤害/反应后消费 typed grant，避免没有边际劣势也计奖励 | 结构分析 |
| [BattleSkillExecutionOrchestrator.LineThroughAttack.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.LineThroughAttack.cs) | 165 | 穿线落位与经过目标攻击 | 共用 LineThroughAttackRules 计划；位移和伤害分段提交 | 结构分析 |
| [BattleSkillExecutionOrchestrator.OrderedUnitSlots.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.OrderedUnitSlots.cs) | 188 | 有序重复目标槽位执行 | 保留重复单位/手动顺序；费用按实际槽数，死者槽位消散 | 结构分析 |
| [BattleSkillExecutionOrchestrator.RangedWeaponReactions.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.RangedWeaponReactions.cs) | 219 | 远程武器受击后的冻结骰反应 | 独立无暴击检定；不复制原攻击属性/bonus W，不递归武器反应 | 结构分析 |
| [BattleSkillExecutionOrchestrator.SequentialLineHit.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.SequentialLineHit.cs) | 107 | 顺线命中的依次执行 | 共享 SequentialLineHitRules；任一段阻断与后段目标处理需专项验证 | 结构分析 |
| [BattleSkillExecutionOrchestrator.SpellReactions.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.SpellReactions.cs) | 334 | 玩家主动法术成本后的待机射击反应 | 稳定顺序、正式伤害后维持豁免；auto-cast 不调用这个触发点 | 结构分析 |
| [BattleSkillExecutionOrchestrator.TargetCollection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.TargetCollection.cs) | 196 | 目标效果定义/单位列表/面积/等级查询 | 共享 target-plan rules；scoped auto-cast level 不泄漏到下个技能 | 结构分析 |
| [BattleSkillMasteryService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillMasteryService.cs) | 1184 | 技能熟练度事件、武器训练与战斗评级换算 | 区分实际伤害/护盾贡献和纯检定；source-bound、反应奖励归一处 | 结构分析 |
| [BattleSkillOutcomeCommitter.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillOutcomeCommitter.cs) | 249 | 公共技能 outcome、状态锚和死亡结果提交 | meteor 等特殊 resolver 也归入统一贡献/死亡后处理 | 结构分析 |
| [BattleSkillPreviewBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillPreviewBridgeService.cs) | 222 | 技能预览服务的 runtime 查询适配 | 新 rear/retreat 查询进入同端口；预览服务不持有执行器 | 结构分析 |
| [BattleSkillPreviewService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillPreviewService.cs) | 2422 | unit/ground 技能 canonical preview | 目标校验后构造命中/伤害/屏障/连锁结果；rear 使用落位副本 | 关键链复核 |
| [BattleSkillPreviewService.Targeting.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillPreviewService.Targeting.cs) | 828 | 顺线/穿线/穿刺专用 preview 和命中构造 | 调用共享规则；大分支仍需与对应执行 partial 逐对维护 | 结构分析 |
| [BattleSkillTargetValidationService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillTargetValidationService.cs) | 1997 | 单位技能目标集、队伍/种类/武器/距离与特殊门槛 | mutable/read-view 双入口；rear branch 共用 BuildRearAttackPlan | 关键链复核 |
| [BattleSpawnPlacementService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSpawnPlacementService.cs) | 335 | 开战双方 footprint 出生落位与候选评分 | 失败清已放置单位；入场初始化 reaction budget | 结构分析 |
| [BattleSpawnReachabilityProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSpawnReachabilityProjection.cs) | 212 | 开战可达性失败报告/结果 payload 投影 | 供诊断与对外结果，不是寻路实现 | 结构分析 |
| [BattleSpawnReachabilityService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSpawnReachabilityService.cs) | 964 | 开战双方是否存在合法可攻击路径的验证 | 临时清/恢复 occupancy、枚举技能和 footprint；与战斗 AI 路径目标不同 | 结构分析 |
| [BattleSpecialProfileGate.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSpecialProfileGate.cs) | 136 | 特殊 profile 的 preflight/preview/execute gate | 只借 IBattleSpecialProfileView；缺 profile 应明确拒绝 | 结构分析 |
| [BattleSpecialSkillGateService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSpecialSkillGateService.cs) | 398 | 特殊技能与状态写入的 module 门面 | 名字匹配多数转交 SpecialSkillResolver；不是新增通用机制的首选 owner | 结构分析 |
| [BattleSpecialSkillResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSpecialSkillResolver.cs) | 1802 | 特殊状态、换位、强制位移与专用技能效果 | 1802 行；移动接触/屏障/目标状态需复用正式服务 | 结构分析 |
| [BattleStartUnitRoster.cs](E:/game/magic/scripts/systems/battle/runtime/BattleStartUnitRoster.cs) | 86 | fresh mutable unit graph 的单次交接 | 复制列表，不复制 unit；空列表仍是显式提供，二次消费抛错 | 关键链复核 |
| [BattleTargetCollectionResult.cs](E:/game/magic/scripts/systems/battle/runtime/BattleTargetCollectionResult.cs) | 36 | 效果坐标集合的 handled/unhandled 结果 | 构造时稳定排序，消除枚举顺序影响 | 结构分析 |
| [BattleTargetCollectionService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleTargetCollectionService.cs) | 454 | self/unit/ground 战斗 profile 坐标收集 | 共享面积方向与 grid；mutable/read-view 重载 | 结构分析 |
| [BattleTimelineBridgeService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleTimelineBridgeService.cs) | 169 | timeline driver 的 capability 适配 | 明确转发 turn/status/cast/objective；phase/TU owner 留在 driver | 结构分析 |
| [BattleTimelineDriver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleTimelineDriver.cs) | 753 | TU 步进、状态/场地/读条顺序、ready queue 和回合生命周期 | 整步捕获 stasis/pending；确认 P2：未将 summon expiry 纳入 tick | 关键链复核 |
| [BattleTraitPassiveProjectionService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleTraitPassiveProjectionService.cs) | 245 | 有效 trait 的 status/save/抵抗投影 | 先清旧被动再重建；MitigationRank 决定聚合强弱 | 结构分析 |
| [BattleUnitFactory.cs](E:/game/magic/scripts/systems/battle/runtime/BattleUnitFactory.cs) | 1484 | 友敌单位、装备/trait/技能投影与地形构建 | 借角色 gateway/内容 definition；刷新必须保留 runtime-only 状态 | 结构分析 |
| [BattleUnitSkillPreviewValidationResult.cs](E:/game/magic/scripts/systems/battle/runtime/BattleUnitSkillPreviewValidationResult.cs) | 38 | 只读单位目标校验结果 | TargetUnits 为 read view，区别执行返回的 mutable unit | 结构分析 |
| [BattleUnitSkillValidationResult.cs](E:/game/magic/scripts/systems/battle/runtime/BattleUnitSkillValidationResult.cs) | 46 | 执行单位目标校验结果与 affordance 值 | TargetUnits 是 canonical mutable 引用，消费者不可误用为 detached copy | 结构分析 |
| [BattleValidationResultProjection.cs](E:/game/magic/scripts/systems/battle/runtime/BattleValidationResultProjection.cs) | 99 | 校验/目标集合结果的 lease 投影 | GodotProjectionLease 包含边界所有权，不把 collection 泄漏回业务 | 结构分析 |
| [BattleWeaponAttackOutcomeCommitter.cs](E:/game/magic/scripts/systems/battle/runtime/BattleWeaponAttackOutcomeCommitter.cs) | 245 | 普通/即时武器结果与耐久事实统一提交 | RequireBoundAndActiveBatch 保证 root batch；terminal outcome 接死亡/贡献 | 结构分析 |
| [ContingencyTargetResolverService.cs](E:/game/magic/scripts/systems/battle/runtime/ContingencyTargetResolverService.cs) | 441 | 预置法术冻结单位/最近敌人/空格目标解析 | 输入含触发格与 owner；稳定评分选空格，委派 grid/terrain 合法性 | 结构分析 |
| [IBattleAiDecisionBindingRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleAiDecisionBindingRuntimePort.cs) | 77 | AI plan/context 绑定所需 capability 契约 | 用端口表达依赖，bridge 负责 concrete module 接线 | 结构分析 |
| [IBattleChargeRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleChargeRuntimePort.cs) | 138 | 冲锋执行和验证所需 capability 契约 | 接口较宽但集中表达状态/grid/攻击服务依赖 | 结构分析 |
| [IBattleCommandPreviewRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleCommandPreviewRuntimePort.cs) | 54 | 命令预览 capability 契约 | 入口查询与 sidecar readiness 分离于命令提交 | 结构分析 |
| [IBattleContingencyRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleContingencyRuntimePort.cs) | 21 | 预置法术系统窄 capability 契约 | 包含同步 auto-cast、skill/state/grid 查询和 overlay 刷新 | 结构分析 |
| [IBattleCounterattackChanceRoller.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleCounterattackChanceRoller.cs) | 16 | 反击机会骰 seam 与生产实现 | 可注入测试；生产返回 1..100，调用方验证范围 | 结构分析 |
| [IBattleCounterattackWeaponAttackDefinitionProvider.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleCounterattackWeaponAttackDefinitionProvider.cs) | 103 | 反击正式攻击定义与装备门槛解析 | provider 为 borrower；复用正式武器 requirement rules | 结构分析 |
| [IBattleGroundEffectRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleGroundEffectRuntimePort.cs) | 285 | 地面效果 family 的 capability 契约 | 285 行宽端口；职责集中但每子服务实际子集仍需维护 | 结构分析 |
| [IBattleSkillPreviewRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleSkillPreviewRuntimePort.cs) | 124 | 技能 preview 查询 capability 契约 | 接受 read view 并返回 typed plan/result；不应增加副作用提交方法 | 结构分析 |
| [IBattleTimelineRuntimePort.cs](E:/game/magic/scripts/systems/battle/runtime/IBattleTimelineRuntimePort.cs) | 93 | timeline 推进协作端口 | clock/phase 仍归 driver，领域效果/contingency 委派外部 owner | 结构分析 |
| [PassiveStatusOrchestrator.cs](E:/game/magic/scripts/systems/battle/runtime/PassiveStatusOrchestrator.cs) | 38 | 身份被动投影的统一顺序入口 | 先清身份，再按升华是否抑制原种族决定来源 | 结构分析 |
| [RaceTraitResolver.cs](E:/game/magic/scripts/systems/battle/runtime/RaceTraitResolver.cs) | 163 | 种族身份/能力/种族技能次数投影 | 消费 identity/passive context，无战斗命令分支 | 结构分析 |
| [SkillPassiveResolver.cs](E:/game/magic/scripts/systems/battle/runtime/SkillPassiveResolver.cs) | 351 | 已学技能常驻被动状态同步 | 包含金刚体/射击专精/背水状态投影；专用 ID 技术债需机制证据再迁移 | 结构分析 |

## 落盘时目录 Git 状态

```text
M scripts/systems/battle/runtime/BattleCastingTimeService.cs
 M scripts/systems/battle/runtime/BattleChargeResolver.cs
 M scripts/systems/battle/runtime/BattleCommandPreviewService.cs
 M scripts/systems/battle/runtime/BattleMovementService.cs
 M scripts/systems/battle/runtime/BattleRuntimeModule.cs
 M scripts/systems/battle/runtime/BattleRuntimeSkillTurnResolver.cs
 M scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.DirectionalPiercing.cs
 M scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.LineThroughAttack.cs
 M scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.OrderedUnitSlots.cs
 M scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.SequentialLineHit.cs
 M scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.cs
 M scripts/systems/battle/runtime/BattleSkillMasteryService.cs
 M scripts/systems/battle/runtime/BattleSkillPreviewBridgeService.cs
 M scripts/systems/battle/runtime/BattleSkillPreviewService.cs
 M scripts/systems/battle/runtime/BattleSkillTargetValidationService.cs
 M scripts/systems/battle/runtime/IBattleSkillPreviewRuntimePort.cs
?? scripts/systems/battle/runtime/BattleBlinkStrikePresentationCapture.cs
?? scripts/systems/battle/runtime/BattleMovementService.RearAttack.cs
?? scripts/systems/battle/runtime/BattleRuntimeModule.Facing.cs
```
