# 战斗模块按文件分析

分析日期：2026-09-19；工作区：`E:/game/magic`；HEAD：`9d71a0f425e82c4412c7f36b046e555c29a47c9e`。分析包含未提交修改和未跟踪源文件，仅新增此报告、分册及覆盖清单，没有修改生产代码。

**已建立 573 个文件的职责与边界清单，其中 110 个进一步复核关键调用链；发现 3 项 P2 行为问题。** 这是一份文件级架构与风险分析，不是 226,352 行代码的穷尽逐行审计。

## 需要优先处理的 3 个问题

| 优先级 | 定位 | 触发与影响 | 修复方向 |
|---|---|---|---|
| P2 | [BattleAiTypedActionHelper.cs:31](E:/game/magic/scripts/systems/battle/ai/BattleAiTypedActionHelper.cs:31)；[BattleAiUnitSkillCandidateEvaluator.cs:646](E:/game/magic/scripts/systems/battle/ai/BattleAiUnitSkillCandidateEvaluator.cs:646) | 无分层屏障的普通单体攻击，例如 basic_attack，快速预览没有 hit_preview；评分把空预览当 100% 命中。普通攻击的伤害收益因此未体现目标 AC、前侧背面与命中优劣势。实际执行仍正常掷骰。 | 为需要攻击检定的快速候选提供与 canonical 一致的命中事实；补 evaluator→score 对照测试。 |
| P2 | [BattleDetachedPreviewState.cs:48](E:/game/magic/scripts/systems/battle/rules/BattleDetachedPreviewState.cs:48) | detached 棋盘复制格子与单位时遗漏独立临时边。虚空斧创建墙后，强风预览可以显示跨墙推动；真实执行会被墙挡住，导致 HUD/AI 的推动距离判断失真。 | 复制 traversal 所需临时边并重建派生缓存；补临时墙下 preview/commit 一致性测试。 |
| P2 | [BattleEquipmentAbilityRuntimeService.cs:1000](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:1000)；[BattleEquipmentSummonResolver.cs:363](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentSummonResolver.cs:363) | 限时召唤仅在 ResolveTurnEnd 清理。timeline 达到 expires TU 后、下一次结束行动前，召唤物仍可占位；若先 ready，还能额外行动。 | 在 timeline 的 timed-effects 阶段、收集或激活 ready 单位前清理，并写入同一 batch。 |

三项均由当前源码及上下游调用链交叉核实，**未新增动态复现**。完整证据、正式内容例子、现有测试为什么漏掉此组合，分别见 AI、规则和 runtime 分册。P2 表示应该修复的正常玩法问题，不表示整个战斗系统不可用。

## 文件清单与阅读入口

四个分册对每个文件分别列出行数、职责、边界/观察和分析深度；同名 JSON 记录逐文件 SHA256。`partial` 文件分别列出，但按同一个类和同一个状态 owner 理解。

| 分册 | 文件数 | 关键链复核数 |
|---|---:|---:|
| [核心状态、展示与应用桥接](E:/game/magic/docs/reviews/battle_file_analysis_2026-09-19_core_presentation.md) | 213 | 19 |
| [战斗运行时](E:/game/magic/docs/reviews/battle_file_analysis_2026-09-19_runtime.md) | 131 | 19 |
| [规则、地形、命运与内容](E:/game/magic/docs/reviews/battle_file_analysis_2026-09-19_rules_terrain.md) | 123 | 22 |
| [AI 与模拟](E:/game/magic/docs/reviews/battle_file_analysis_2026-09-19_ai_sim.md) | 106 | 50 |

“结构分析”核对实际类型、入口及依赖边界，用于文件导航；“关键链复核”额外阅读具体方法体、调用者及相关测试，不代表穷尽文件全部分支。没有把自动统计的行数当作审查完成的行覆盖率。

范围包含整个 `scripts/systems/battle/**/*.cs`，以及 `scripts/ui/Battle*.cs`、`scripts/systems/game_runtime/*Battle*.cs` 和 3 个直接战斗场景。`WorldMapSystem`、`WorldMapRuntimeProxy`、敌方内容、角色成长、装备定义、JSON、tests 作为跨边界证据按需读取，不计为这些外部目录的全文件审查；shader、图片、音频及普通 tools 代码不在逐文件范围。

| 区域 | 文件数 | 文件总行数 |
|---|---:|---:|
| 场景 | 3 | 791 |
| core | 155 | 35,380 |
| presentation | 6 | 5,018 |
| 应用桥接 | 22 | 7,688 |
| UI | 27 | 9,805 |
| runtime | 131 | 68,427 |
| _interop | 1 | 1,081 |
| content | 5 | 1,374 |
| fate | 14 | 3,833 |
| objectives | 1 | 539 |
| rules | 91 | 33,263 |
| terrain | 11 | 8,478 |
| ai | 72 | 41,407 |
| sim | 34 | 9,268 |
| 合计 | 573 | 226,352 |

## 当前主链

```mermaid
flowchart TD
    Input[面板或文本命令] --> Session[BattleSessionFacade / BattleSelection]
    Session --> Runtime[BattleRuntimeModule]
    Runtime --> Preview[CommandPreview / SkillPreview / TargetValidation]
    Runtime --> Execute[SkillExecution / Movement / Equipment]
    Preview --> Rules[Hit / Damage / Grid / Terrain 规则]
    Execute --> Rules
    Execute --> State[BattleState / UnitState 组件]
    Runtime --> Timeline[TimelineDriver / SkillTurnResolver]
    Timeline --> State
    AI[AiService / Evaluators / ScoreService] --> Preview
    AI --> Rules
    AI --> Runtime
    Execute --> Batch[BattleEventBatch]
    Batch --> Delta[BattlePresentationDeltaFactory]
    Delta --> HUD[HudAdapter / BoardSnapshot]
    HUD --> Board[BattleMapPanel / Board2D / Controller]
```

建议按下表逐条阅读，先确认入口和状态，再深入某一种效果，不必从目录字母顺序开始。

| 读图顺序 | 文件 | 需要确认的问题 |
|---|---|---|
| 1 | [BattleSessionFacade.cs](E:/game/magic/scripts/systems/game_runtime/BattleSessionFacade.cs)、[BattleCommand.cs](E:/game/magic/scripts/systems/battle/core/BattleCommand.cs) | 哪些用户操作生成什么命令；应用层门禁在哪里。 |
| 2 | [BattleRuntimeModule.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.cs)及其 partial | 谁组合服务；命令、反应、面向、终局按什么顺序完成。 |
| 3 | [BattleState.cs](E:/game/magic/scripts/systems/battle/core/BattleState.cs)、[BattleUnitState.cs](E:/game/magic/scripts/systems/battle/core/BattleUnitState.cs)及组件 | 单位、格子、占用、时钟、资源和复制分别归谁。 |
| 4 | [BattleSkillPreviewService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillPreviewService.cs)、[BattleSkillExecutionOrchestrator.cs](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.cs) | 同一效果预览和执行共享了哪些规则，哪些分支仍各自实现。 |
| 5 | [BattleAttackCheckPolicyService.cs](E:/game/magic/scripts/systems/battle/rules/BattleAttackCheckPolicyService.cs)、[BattleHitResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleHitResolver.cs)、[BattleDamageResolver.cs](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.cs) | 命中策略、掷骰、伤害、状态、装备反应的先后与副作用。 |
| 6 | [BattleGridService.cs](E:/game/magic/scripts/systems/battle/terrain/BattleGridService.cs)、[BattleMovementService.cs](E:/game/magic/scripts/systems/battle/runtime/BattleMovementService.cs) | 路径合法性、完整 footprint、占用更新、边缓存和接触效果。 |
| 7 | [BattleTimelineDriver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleTimelineDriver.cs)、[BattleRuntimeSkillTurnResolver.cs](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeSkillTurnResolver.cs) | TU 推进、状态到期、读条完成与开始/结束行动的边界。 |
| 8 | [BattleAiService.cs](E:/game/magic/scripts/systems/battle/ai/BattleAiService.cs)与各 evaluator、ScoreService | 候选何时调用 canonical preview，何时走快速路径；缓存/borrower何时清理。 |
| 9 | [BattleEventBatch.cs](E:/game/magic/scripts/systems/battle/core/BattleEventBatch.cs)、[BattlePresentationDeltaFactory.cs](E:/game/magic/scripts/systems/game_runtime/BattlePresentationDeltaFactory.cs)、[BattleMapPanel.cs](E:/game/magic/scripts/ui/BattleMapPanel.cs) | 状态变更如何成为可播放、可刷新、独立于 live state 的展示事实。 |
| 10 | [GameRuntimeFacade.BattleResolution.cs](E:/game/magic/scripts/systems/game_runtime/GameRuntimeFacade.BattleResolution.cs)、写回/战利品服务 | 战斗结束如何原子提交回队伍、仓库和世界；失败如何回滚。 |

## 架构判断

- 核心状态已按 geometry、resource、clock、shield、reaction 等 typed owner 拆开；这些小文件具有明确的数据归属，不宜为了减少文件数量再合并。
- `rules` 目录包含真实写入和反应派发，不能把目录名视作纯函数保证。review 应看所借用的 query/sink 和具体提交入口。
- preview、execution、AI 三条路径最值得联合核查。当前前两项问题都来自快路径或副本未携带完整规则事实，继续物理拆文件不能消除该问题。
- `BattleUnitState.clone()` 会规范化来源对象，`DuplicateForPreview()` 用于不写来源的复制；read view 只是同步借用限制，detached snapshot 才是异步展示数据。新增机制必须同步这些不同语义的副本。
- `BattleRuntimeModule`、`BattleEquipmentAbilityRuntimeService`、`BattleDamageResolver`、`BattleAiScoreService` 和 `BattleGridService` 是职责集中的阅读热点。后续重构应收窄接口和状态写入口，保持调用顺序，不能只按行数继续切 partial。
- 生产配置和代码之间已有 strict JSON→definition→runtime 边界；sim 是该运行时的独立消费者。模拟胜率、普通回归 PASS、生命周期 PASS、代码覆盖率是不同证据。

## 本轮验证

1. 早期工作区执行 `dotnet build magic.csproj --no-restore`，成功，0 警告/0 错误。
2. 2026-09-19 11:56（Asia/Shanghai）完成下列 6 项聚焦 runner，均 `Passed: 1 / Failed: 0`，外层退出码 0；开启 `--fail-on-output-error --lifecycle-correctness`。
3. `git diff --check` 未发现 whitespace error；仅有已有 CRLF→LF 提示。所扫描源码/场景未发现行首合并冲突标记。

| 聚焦 runner | 结果 | 证明范围 |
|---|---|---|
| `run_battle_facing_regression` | PASS | 面向状态和直接传 canonical preview 的评分断言；不覆盖 F-AI-01 的 evaluator 快路径。 |
| `run_battle_unit_state_owner_api_regression` | PASS | 单位组件 owner API 合同。 |
| `run_battle_presentation_delta_regression` | PASS | 当时的 batch→delta 刷新合同。 |
| `run_battle_command_dock_snapshot_regression` | PASS | 当时的指令栏快照。 |
| `run_battle_movement_presentation_regression` | PASS | headless 场景中的移动与面向交互，含 1280×720/3840×2160 布局参数；不等于原生 4K 验收。 |
| `run_battle_hud_typed_projection_regression` | PASS | 当时的 HUD typed 投影。 |

命令模板：`python tests/run_regression_suite.py --pattern <runner名> --fail-on-output-error --lifecycle-correctness --log-file <日志路径>`。原始日志位于 `C:/Users/lu/AppData/Local/Temp/battle_analysis_<runner名>.log`。

**没有执行常规全量回归、simulation、benchmark、覆盖率采集或原生视觉验收。上述 PASS 不验证本报告的 3 个组合缺陷，也不自动覆盖之后并发加入的背刺动画。**

## 快照及未决边界

初始文件清点为 568 个；并发任务随后新增 5 个动画相关源码，本报告补做了结构分析，最终清单为 573 个。核验时间：`2026-09-19T12:07:10.979332+08:00`。清单无重复、无遗漏、无消失文件；初始 inventory 及各分册 SHA256 保留，不用 HEAD 冒充 dirty 文件版本。

下列文件在所属分册完成后又变化，保持为显式复核边界，不把后续版本静默算入结论：

- [BattleBlinkStrikePresentation.cs](E:/game/magic/scripts/systems/battle/core/BattleBlinkStrikePresentation.cs)：分析时 44 行，核验时 47 行；本轮分析及测试不覆盖后续修改。
- [BattleActionPresentationPlayer.cs](E:/game/magic/scripts/ui/BattleActionPresentationPlayer.cs)：分析时 359 行，核验时 364 行；本轮分析及测试不覆盖后续修改。
- [BattleBoardController.ActionPresentation.cs](E:/game/magic/scripts/ui/BattleBoardController.ActionPresentation.cs)：分析时 130 行，核验时 141 行；本轮分析及测试不覆盖后续修改。
- [BattleBlinkStrikePresentationCapture.cs](E:/game/magic/scripts/systems/battle/runtime/BattleBlinkStrikePresentationCapture.cs)：分析时 95 行，核验时 115 行；本轮分析及测试不覆盖后续修改。

机器可读核验：[coverage_check.json](E:/game/magic/docs/reviews/battle_file_analysis_2026-09-19_coverage_check.json)。上述 3 项 finding 的定位文件在本轮汇总核验中没有发生这种后续漂移。

未决项：本轮没有扩大兼容性、没有确认新动画的视觉体验，也没有逐组合穷举装备/地形/状态交互。下一步优先补齐 3 个缺陷的聚焦复现与修复；源码修改需另行授权。
