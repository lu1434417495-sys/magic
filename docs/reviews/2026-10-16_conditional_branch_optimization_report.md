# 条件分支优化审查报告

日期：2026-10-16。范围：`E:\game\magic` 当前工作区，`main`，HEAD `7374e9bbcbfe405bb7e08591ddc8f6f5d71c7d9b`，包含现有未提交与未跟踪源码。

本报告主体保留首次源码审查及候选优化建议：首次交付时没有修改生产代码、配置、存档或测试。后续按用户要求实施了 O1，测试先行过程与结果见文末；其余建议未实施。主体统计及源码行号反映首次审查状态。优先级表示优化顺序，不表示已确认的缺陷严重性。

## 主要结论

**有明确的可维护性优化空间，应优先消除重复规则和重复类型识别；目前没有证据证明 `if/else` 数量导致了运行性能瓶颈。**

全量语法扫描得到 28,183 个 `if`，其中 16,675 个是无 `else`、正文仅含一条 `return / continue / break / throw` 的短出口，占 59.2%。这些包含合法性校验、空值检查、失败处理及简单分派，不能一概删除。真正连续的 `else if` 只有 646 个，占 `if` 节点的 2.3%。

值得处理的是以下三类结构：

1. 相同业务条件在多个 owner 中重复，修改时容易漏掉一个入口。
2. 固定类型已经在内容层验证，进入运行时后仍反复识别字符串或 `StringName`。
3. 一个方法同时承担分类、校验、执行及结果累计，改一个分支必须理解整条流程。

建议第一轮只做 **O1 动画类型映射** 与 **O2 阶段提升适用条件**：改动边界清楚、收益容易验收。随后处理任务目标和装备能力。伤害结算、预览、AI 与寻路的共同规则应放在后面单独处理。

| 编号 | 候选 | 收益 | 改动规模 / 回归风险 | 建议顺序 |
|---|---|---|---|---|
| O1 | 76 条动画模板条件链，提取纯类型映射 | 降低新动画类型接入成本 | 小至中 / 低至中 | 第一轮 |
| O2 | 阶段提升身份条件双份实现 | 写入与实际生效共用规则 | 小 / 低 | 第一轮 |
| O3 | 任务目标类型在投影、校验、运行时重复分类 | 降低新增目标类型漏改风险 | 中 / 中 | 第二轮 |
| O4 | 装备 action 在多个触发上下文重复分派 | 明确类型与上下文支持范围 | 中至大 / 高 | 第二轮，独立实施 |
| O5 | 装备 fact 已封闭，但仍运行时逐项识别 | 降低重复解析，便于检查支持范围 | 中 / 中 | 第二轮，可先于 O4 |
| O6 | 战斗效果语义分类分散 | 降低执行、预览与 AI 的分类漂移风险 | 大 / 高 | 第三轮 |
| O7 | 物品导入与运行时词汇表双份维护 | 减少槽位和类别集合漂移 | 中 / 中，涉及独立校验器边界 | 第三轮 |
| O8 | 任务窗口状态字符串重复判断 | 统一状态事实与通用展示 | 中 / 中 | 第三轮 |

## 统计口径与规模

使用本机 .NET SDK 8.0.421 所带 Roslyn 解析 `scripts/**/*.cs`，而非直接数文本关键字。解析符号为 `DEBUG`、`TRACE`、`MAGIC_AI_MUTATION_DIAGNOSTICS`；统计排除注释、字符串内容和该符号组合下未激活的预处理分支。没有运行游戏项目构建。

| 指标 | 结果 | 含义 |
|---|---:|---|
| C# 文件 | 1,575 | 包括当前未跟踪源码，也包括 `scripts` 内开发工具及 BattleSim |
| 物理行 | 474,920 | 含注释、空行；不是有效代码行 |
| `if` 语法节点 | 28,183 | 已包含下面的 `else if` 节点 |
| `else if` | 646 | `if` 直接位于 `else` 中 |
| 末端 `else` | 543 | `else` 正文不是另一个 `if` |
| 单条短出口 `if` | 16,675 | 仅说明结构，不代表都可删除或都是空值检查 |
| `switch` 语句 / 表达式 | 214 / 694 | 项目已经广泛使用其他分派形式 |
| 三元表达式 | 6,586 | 说明替换语法不等于消除业务决策 |
| 连续至少 4 条 / 至少 6 条条件的链 | 33 / 14 | 按链统计，包含开发工具；不是圈复杂度 |
| 最大连续条件链 | 76 | 动画模板引用校验 |
| 解析诊断错误 | 0 | 仅语法解析，不代表编译或运行通过 |

排除 `scripts/dev_tools`、`scripts/tools`、`scripts/systems/battle/sim` 后，余下 1,530 个 C# 文件含 27,678 个 `if`、630 个 `else if`、16,440 个短出口。该子集仍不等于“全部都是每帧执行的代码”。

主要分布如下。这里只表示源码规模，不能据此判断哪个模块耗时最高。

| 模块 | 文件 | `if` | `else if` |
|---|---:|---:|---:|
| `scripts/systems/battle/runtime` | 164 | 4,770 | 108 |
| `scripts/ui` | 278 | 4,383 | 80 |
| `scripts/systems/game_runtime` | 83 | 2,532 | 27 |
| `scripts/systems/battle/ai` | 76 | 2,513 | 50 |
| `scripts/player/progression` | 199 | 2,455 | 69 |
| `scripts/systems/battle/rules` | 112 | 2,116 | 52 |
| `scripts/systems/content` | 149 | 2,022 | 156 |
| `scripts/systems/battle/core` | 187 | 1,647 | 9 |
| `scripts/systems/progression` | 62 | 1,528 | 31 |

## 候选优化及代码证据

### O1：把动画模板校验中的纯映射与有顺序的推断分开

证据：[BattleAnimationProfiles.ValidateSkillReferences](E:/game/magic/scripts/systems/content/presentation/BattleAnimationProfiles.cs:340) 的连续条件链从 347 行至 498 行，包含 **68 个 GroundPresentationStyle 映射**，随后是 **8 个依赖效果或能力的判断**。正式调用来自 [ProcessContentHost 的发布校验](E:/game/magic/scripts/systems/content/ProcessContentHost.cs:202)。这是内容发布路径，不是每帧路径。

相邻消费者还维护了地面表现类型集合：[BattleGroundImpactPresentationCapture.Begin](E:/game/magic/scripts/systems/battle/runtime/BattleGroundImpactPresentationCapture.cs:49) 与 [BattleAnimationTemplate.Create](E:/game/magic/scripts/ui/BattleAnimationTemplate.cs:4)。前者判断应生成哪类表现事实，后者创建具体播放器，职责不同。

**建议：**在内容/表现语义层提取纯 typed 查询 `TryGetGroundTemplate(style, out kind)`，用显式 `switch` 表达式或不可变映射拥有这 68 对关系；校验方法先查该映射，再按现有顺序处理 8 个推断分支。相邻消费者只复用确实相同的类型关系，不把 UI 播放器构造移到内容层。

必须保留 ground style 优先、链式雷电推断、单体法术预设查询及 orbit 匹配的先后关系，以及未知组合严格报错。不能通过两个枚举数值强转或同名反射推导关系，`Fireball → ProjectileBurst` 已说明二者并非简单同名映射。

收益是接入和审查成本下降；不承诺帧率提升。验收应覆盖 68 对映射、未支持类型、错误模板拒绝，以及后续推断的优先级。已有入口：[动画预设回归](E:/game/magic/tests/battle_runtime/presentation/run_battle_animation_preview_regression.cs:179)。本轮未执行。

### O2：阶段提升的适用条件共用一个纯规则

证据：[StageAdvancementApplyService.ModifierAppliesToMember](E:/game/magic/scripts/systems/progression/StageAdvancementApplyService.cs:43) 与 [AgeStageResolver._modifier_applies_to_member](E:/game/magic/scripts/systems/progression/AgeStageResolver.cs:151) 都根据种族、亚种、血脉、升格四个列表执行同样的匹配。

前者决定能否写入 `active_stage_advancement_modifier_ids`，后者决定已存 modifier 是否影响有效年龄阶段。当前没有证明二者已经不同，但以后只改一处会产生“写入成功却不生效”等一致性问题。

**建议：**提取 progression 域内的 `StageAdvancementApplicabilityRules.AppliesToMember`，复用现有 immutable `StageAdvancementDefinition`。两处调用同一个谓词，不新建通用条件系统。

保留四维条件之间的 AND 语义、空列表不限制、无效输入拒绝及当前应用顺序。验收直接对比“准入”和“解析生效”，覆盖四维正反例。已有入口：[血脉升格回归](E:/game/magic/tests/progression/identity/run_bloodline_ascension_regression.cs:100)、[年龄身份回归](E:/game/magic/tests/progression/identity/run_age_identity_without_growth_regression.cs:160)。

### O3：任务目标类型已有 typed owner，应继续收敛共同语义

证据：已有 [QuestContentKinds](E:/game/magic/scripts/player/progression/QuestContentKinds.cs:3)，但是否要求 target、哪些类型允许 encounter 绑定等性质仍在 [QuestDefinition 投影](E:/game/magic/scripts/player/progression/definitions/QuestDefinition.cs:417) 与 [QuestContentValidator](E:/game/magic/scripts/player/progression/QuestContentValidator.cs:629) 中分别判断。[QuestProgressService](E:/game/magic/scripts/systems/progression/QuestProgressService.cs:984) 又用 objective token 建立运行时标志。

当前工作区新增 `EncounterSuccess` 的改动涉及多个位置，证明这类扩展需要同步维护多处；这不等于已经发现行为不一致。

**建议：**在现有 `QuestContentKinds` 或相邻窄规则中集中 `RequiresTargetId`、`SupportsEncounterBinding`、`RequiresEncounterAnchor` 等类型性质；运行时投影直接接收 `QuestObjectiveKind`，在 Dictionary/JSON 边界解析 token。各层仍保留自己的形状校验、错误路径和诊断文本。

目标是共享“目标类型具有什么性质”，不是把投影、严格校验、事件匹配与进度推进合成一个方法。必须保留 encounter anchor 匹配、single-battle 语义、错误优先级和当前保存格式，不添加兼容 fallback。

已有入口：[任务进度回归](E:/game/magic/tests/progression/core/run_quest_progress_service_regression.cs)、[遭遇成功内容回归](E:/game/magic/tests/progression/core/run_quest_encounter_success_content_regression.cs)、[typed 任务校验回归](E:/game/magic/tests/runtime/validation/run_quest_content_validator_typed_regression.cs)。验收重点是同一种目标在内容接入、事件推进、拒绝路径上的一致性。

### O4：装备 action 先明确类型和上下文，再整理分派

证据：[EquipmentAbilityActionDefinition](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityRuntimeDefinitions.cs:375) 的 `Kind` 仍是 `StringName`，[投影](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityDefinitionProjection.cs:426) 复制该值，而 [BindingValidator](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs:799) 已按 action spec 限定类型并校验 payload。

同一 action 类型在运行时多个上下文重复分派：

| 当前方法 | 条件链长度 | 源码入口 |
|---|---:|---|
| `ResolveActions` | 14 | [2270 行](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:2270) |
| `ResolveGrantedSkillUsed` | 11 | [1562 行](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:1562) |
| `ResolveOnKillActions` | 9 | [1939 行](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:1939) |
| `ResolveFinalizedDamageReaction` | 7 | [1290 行](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:1290) |

另有 fatal success 执行和预览分派。实际消费者包括伤害结算、技能执行、击杀掉落与命令预览；因此新增 action 漏掉某个上下文的风险比普通 UI 映射高。

**建议：**投影为内部 `EquipmentAbilityActionKind`，用 typed 支持关系明确“哪些 action 可用于哪些上下文”；各上下文保留小型分派并继续调用现有 resolver。不要一次性建立万能 context 或每种 action 一个策略类。应先盘点现有 consumer/handler 支持声明，避免再造一份重复矩阵。

必须保持 binding 优先级、内容配置中的 action 顺序、概率门取样次数和次序、同步嵌套反应、状态提交、日志与 batch 顺序。遇到重复分支时先判断其参数、事实来源及副作用是否真的相同，再决定是否抽 helper。

已有入口：[装备预览完整性](E:/game/magic/tests/battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs)、[致死拦截](E:/game/magic/tests/battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs)、[条件减伤](E:/game/magic/tests/battle_runtime/runtime/run_equipment_conditional_mitigation_tier_regression.cs)。新增验证应覆盖各上下文支持范围，以及同输入下状态、RNG 消耗和事件顺序不变。

### O5：装备 fact 在投影时分类，运行时读取最新事实

证据：[EquipmentAbilityClosedVocabulary](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityClosedVocabulary.cs:25) 已封闭 fact 标识集合，但 [FactQueryDefinition](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityRuntimeDefinitions.cs:357) 仍只保存 `StringName FactId`。[TryResolveFactInt](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs:341) 方法有 58 个 `if`，其中既有 fact 分派，也有空值和业务守卫；不能把它称为 58 种 fact。集合与字符串 fact 另有分派。

该路径被装备条件组、攻击检查、伤害和减伤查询重复调用，值得作为后续性能测量候选。

**建议：**在 definition 投影阶段解析为内部 `EquipmentAbilityFactKind`，按标量、集合、字符串事实进行 typed 分派。JSON 标识与边界诊断保持不变；未知标识继续拒绝。闭集的解析和支持范围应共享同一个 owner。

**不要顺便缓存事实值。**附近单位、状态层数、能力状态等可能在同一反应栈内变化。类型可以提前解析，值仍要从当前上下文获取。将来若需要缓存，必须有明确的不变快照或失效规则。

已有入口：[装备内容注册回归](E:/game/magic/tests/progression/schema/run_equipment_ability_content_registry_regression.cs:172)、[伤害恢复回归](E:/game/magic/tests/battle_runtime/runtime/run_equipment_damage_recovery_regression.cs)、[最终伤害状态回归](E:/game/magic/tests/battle_runtime/runtime/run_equipment_finalized_damage_status_ac_regression.cs)。性能验收应比较真实调用次数、耗时和分配量；本轮没有测量结果。

### O6：共享战斗效果的共同性质，保留执行与 AI 的独立策略

证据：[ResolveEffectsDefinitionCore](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.cs:1595) 有 45 个 `if`、最长 12 条条件链；[BuildTargetEffectMetricsImpl](E:/game/magic/scripts/systems/battle/ai/BattleAiScoreService.Effects.cs:1322) 有 42 个 `if`、最长 13 条条件链。其他分类存在于 [BattleTypedEnums](E:/game/magic/scripts/systems/battle/_interop/BattleTypedEnums.cs:1048)、[BattleAiActionIntent](E:/game/magic/scripts/systems/battle/ai/BattleAiActionIntent.cs:192)、[BattleAiSkillAffordanceClassifier](E:/game/magic/scripts/systems/battle/ai/BattleAiSkillAffordanceClassifier.cs:374)。

这些分类用途并不完全相同。AI 的控制价值、技能合法性、效果 payload 类型和实际执行方式不应强制共享一张“总分类表”。

**建议：**先逐项确认共同语义，只把真正相同的性质收敛到纯规则，例如直接伤害类、状态类、payload 域等。执行 handler、AI 意图与评分仍由各自 owner 拥有。随后可把较长执行方法拆成按 kind 的局部 helper，显式传递累计结果。

必须保持配置效果的顺序、save/伤害/护盾等累计事实，以及 AI 的提前返回语义。不并行化效果执行，不通过无序注册表遍历 handler，也不把 AI 认为“无价值”变成玩家禁止操作。

已有入口：[伤害预览契约](E:/game/magic/tests/battle_runtime/rules/run_battle_damage_resolver_preview_contract_regression.cs)、[支持控制规范化](E:/game/magic/tests/battle_runtime/skills/run_support_control_normalization_regression.cs)、[AI 指标回归](E:/game/magic/tests/battle_runtime/ai/run_battle_ai_score_input_metrics_regression.cs)。这是跨执行、预览和 AI 的独立重构，不适合与第一轮清理同时提交。

### O7：收敛物品闭集词汇时，先守住独立校验器边界

证据：[ItemImportValueRules](E:/game/magic/scripts/systems/content/items/ItemImportModels.cs:155) 维护导入层的类别、装备类型、伤害标签、距离类型和 12 个装备槽位；运行时另有 [EquipmentRules](E:/game/magic/scripts/player/equipment/EquipmentRules.cs:4) 与 [ItemDefinition](E:/game/magic/scripts/player/warehouse/ItemDefinition.cs:231) 的 typed 往返。[现有诊断回归](E:/game/magic/tests/runtime/validation/run_item_validator_diagnostic_golden_regression.cs:38) 已对两边槽位集合做一致性检查。

这里不主要是长 `else if`，而是“校验接受集”与“运行时解释集”需要同时维护。现有 parity 测试是保护措施，应保留。

**建议：**把确认相同的 token/enum 往返放到不依赖 Godot 的共享内容词汇 owner，由导入层与运行时适配层共用。先从槽位集合开始，再评估其余类别。

不能直接让独立内容校验器引用整个 `EquipmentRules`：该文件依赖 Godot，可能破坏其纯 CLR 编译边界。也不要从 item importer 反向依赖 battle runtime 的距离分类。本轮没有完整审查独立 CLI 的源码依赖图，因此该边界必须在实施时先确认，不能视为即刻可安全替换。

已有入口：[物品诊断 golden 回归](E:/game/magic/tests/runtime/validation/run_item_validator_diagnostic_golden_regression.cs)、[物品 JSON 内容回归](E:/game/magic/tests/runtime/validation/run_item_json_content_regression.cs)。验收保留所有合法 token、未知 token 拒绝和精确诊断，再检查独立校验器构建。

### O8：任务窗口统一状态事实，保留不同入口的动作差异

证据：[ContractBoard 状态解析](E:/game/magic/scripts/systems/game_runtime/GameRuntimeContractBoardCommandHandler.cs:713) 已有集中入口，但 `available / repeatable / active / claimable / completed / failed` 等字符串继续在窗口条目、标签、禁用原因与提交动作中分别判断；[NPC 任务入口](E:/game/magic/scripts/systems/game_runtime/GameRuntimeNpcQuestOfferCommandHandler.cs:141) 也消费类似状态。

**建议：**使用内部 enum 或只读状态事实表示，统一通用标签与状态性质。状态获取仍从现有 party/quest owner 读取，不新增一份可变任务状态。

不能把所有动作合并：NPC 的 active 状态可能允许提交物品，contract/bounty 的 active 状态则不能再次接取。还要保留 active 优先于 claimable 的查询顺序、失败可重启与可重复任务的区别，以及 modal/context/provider 校验顺序。

已有入口：[NPC 任务回归](E:/game/magic/tests/world_map/runtime/run_npc_quest_offer_regression.cs)、[据点命令回归](E:/game/magic/tests/world_map/runtime/run_game_runtime_settlement_command_handler_regression.cs)。验收应分别覆盖 NPC、contract、bounty 的可用动作和禁用原因。

## 次选项及暂不处理的热点

| 切片 | 判断与边界 |
|---|---|
| [BattleGridService 的 mutable/read-view 寻路](E:/game/magic/scripts/systems/battle/terrain/BattleGridService.cs:1018) | 两套 step/A* 核心存在维护漂移风险。可研究共同只读核心，但需先证明两种视图的读取、占位和成本语义相同；并测适配开销。现有 [路径不变量回归](E:/game/magic/tests/battle_runtime/terrain/run_battle_grid_service_pathfinding_invariants_typed.cs:96) 不能直接视为两种 overload 的完整等价证据。 |
| [immune/half 换算](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.DamageOutcome.cs:331) | 多处重复可考虑纯 helper，保留 ignore-half 在前、固定减伤在后的次序。可维护性收益明确，速度收益未测。 |
| [PracticeGrowthService](E:/game/magic/scripts/systems/progression/PracticeGrowthService.cs:230) | 已有 `PracticeTrackKind`，每入口解析一次即可；资源和主属性选择可局部收敛。当前只有两轨道，不值得做注册框架。Unknown 的显示行为若调整应明确作为行为修正，不能藏在等价重构中。 |
| [GameTextCommandRunner.ExecuteBattleCommand](E:/game/magic/scripts/systems/game_runtime/headless/GameTextCommandRunner.cs:710) | 已经是 `switch`，主要问题是参数解析与调用混在同一长方法。按子命令提取 helper 可降低阅读成本；不是本轮最紧迫的 if 优化。保留 `face` 阶段检查、参数错误、别名和帧推进顺序。 |
| [PartyManagementWindow 标签映射](E:/game/magic/scripts/ui/PartyManagementWindow.cs:1095) | 小型固定标签映射可交给现有 UI 展示工具；未证明跨文件大面积重复，收益低，不必为三四条分支引入策略类。 |
| [SkillDefinitionCombatProfileValidator](E:/game/magic/scripts/systems/content/skills/SkillDefinitionCombatProfileValidator.cs:1778) | 单方法 134 个 if、最长链 16。属于后续应按 effect 家族细审的热点；当前未逐条证明其校验可合并。严格字段检查本身不能因数量多而删去。 |

## 哪些分支应保留

- **严格输入/存档校验。**例如 [SaveSerializer 的 resource node 校验](E:/game/magic/scripts/systems/persistence/SaveSerializer.cs:1266) 检查字段、类型、kind/yield 配对与范围，已经复用 world typed owner。这些分支保护当前 schema，不能为了变短改成宽松默认。
- **有优先级和副作用的结算。**[ApplyDamageToTargetResult](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.cs:2577) 的静态最大 if 嵌套为 8 层，涉及最低 HP、死亡保护、致死拦截与预览分支。可以在单独设计中提取阶段 helper，但先保证顺序，不能直接表驱动或早返回跳过后续提交。
- **命令门禁与阶段检查。**[BattleRuntimeModule](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeModule.cs:1320) 中 facing、cancel、phase 等判断表达命令语义，不应为统一分派而重排。
- **同名但不同领域的转换。**[TraitContentRules.ToEffectKind](E:/game/magic/scripts/player/progression/TraitContentRules.cs:180) 与 [BattleTypedNames.ToEffectKind](E:/game/magic/scripts/systems/battle/_interop/BattleTypedEnums.cs:603) 分别处理 trait effect 与 combat effect，不是重复词汇表。
- **简短的固定算法选择。**面积几何、少量 enum 分派和正常 guard 直接写分支往往更清楚。函数少几行、if 数量减少不构成验收目标。

## 实施方式与验收标准

建议按领域逐项实施，避免全仓库机械替换。第一轮只处理 O1/O2；后续每项单独形成可审查的改动。O4/O5 共用装备 definition 文件，若并行推进必须指定一个写入 owner，构建和 Godot 验证串行执行。

选择手段时使用以下边界：

| 实际问题 | 优先手段 | 不宜采用 |
|---|---|---|
| 固定的一对一值映射 | typed switch 或不可变映射 | 按枚举数值强转、反射猜测 |
| 完全相同的业务条件重复 | 一个域内纯规则 | 全局万能条件引擎 |
| 封闭 token 反复解析 | 在边界投影为 enum | 热路径字符串链、无依据全局缓存 |
| 一个方法混合不同职责 | 命名 helper、窄 request/result | 仅移动到 partial 文件、巨型 context |
| 不同行为有独立依赖与生命周期 | 经证据确认后拆 handler/策略 | 每个 if 都建一个类 |
| 状态转移确实复杂 | 显式状态与转移规则 | 为消除普通判断引入状态机 |

验收看三件事：

1. **修改传播范围减少。**同一性质只有一个权威定义；新增一个类型时，必要消费者可明确检查，不靠搜索全仓库补字符串。
2. **行为等价。**合法/非法输入、错误优先级、结果顺序、资源消耗、随机数取样、预览隔离与保存格式保持约定。若故意修正行为，单列为行为变更。
3. **性能主张有测量。**只有涉及热路径时才比较相同输入和配置下的调用数、耗时、分配量；不要用源码 if 数量作为性能指标。静态调用链只能指出测量候选。

实施 C# 变更后先构建，再运行对应聚焦回归；本报告中列出的现有 runner 是后续验证入口，不代表已经执行，也不代表现有断言足以覆盖所有新拆分。没有具体变化和风险前，不需要先跑全套、BattleSim 或原生动画验收。

## 覆盖与证据边界

本轮完成了全 `scripts` C# 语法统计，并按上下文单元深读热点及相邻调用链；**不是对 1,575 个文件逐行做了完整正确性审查**。

| 上下文单元 / 切片 | 本轮证据 | 覆盖状态 |
|---|---|---|
| 全 `scripts/**/*.cs` | 语法节点、链长、方法热点、文件内容哈希 | 全量静态统计；未证明运行时可达性 |
| CU-02/13：动画内容发布与引用校验 | `ProcessContentHost`、`BattleAnimationProfiles`，相邻 capture/factory | O1 已核对；未遍历全部播放器 |
| CU-11/14：阶段提升 | apply、age resolver、definition 与相邻回归切片 | O2 已核对 |
| CU-13/14：任务目标 | kind owner、definition、validator、progress service | O3 已核对；未穷尽所有任务内容 |
| CU-13/15/16：装备 action/fact | closed vocabulary、definition/projector/validator、runtime service/evaluator、调用者 | O4/O5 已核对；未逐种装备动态执行 |
| CU-16：效果分类 | damage resolver、AI metrics/intent/affordance、typed enum 分类 | O6 已核对；未穷尽全部效果路径 |
| CU-02/10：物品词汇 | import model、typed definition/slot owner、parity 测试切片 | O7 已核对；独立 CLI 全依赖图未审完 |
| CU-06/08：任务窗口 | contract board、NPC、settlement caller | O8 已核对；未做原生 UI 验收 |
| CU-09/21：展示标签与文本命令 | PartyManagementWindow、UiDisplayLabels、GameTextCommandRunner | 次选切片已读 |
| CU-16/17：寻路与减伤 | mutable/read-view 双实现、减伤换算及相邻调用 | 抽样审查；未证明全路径等价 |
| 其他 C#、完整 schema/关卡/内容/scene 图 | 仅纳入相关语法统计或引用检索 | 未做全面语义审查 |
| `scripts/tools` 的两个 `.gd` | 确认是素材烘焙工具 | 不属于本轮运行时优化；未计入 C# 指标 |
| 根 `tools/`、生成物、媒体、测试源码整体 | 不纳入运行时分支总量；仅引用相关测试入口 | 排除；未运行素材工具 |

执行结果：独立临时 Roslyn 扫描程序退出 0，C# 语法诊断错误 0；源码冲突标记检索未命中。扫描后对源码哈希复核未发现变化。没有构建 `magic.csproj`、运行 Godot、执行回归、采集性能基准或原生画面。未使用历史测试结果替代本次证据。

本次交付仅新增本报告。临时扫描工程和清单在检查结束后清理，不作为长期工具或可下载证据提供。

## O1 后续落实：先固定行为，再提取映射（2026-10-16）

本次仅实施 O1。先新增 [引用校验回归](E:/game/magic/tests/battle_runtime/presentation/run_battle_animation_profile_reference_regression.cs:7)，在未改动的原实现上构建并运行通过，再修改生产代码；改动后复用同一份测试，没有调整断言。测试文件前后 SHA-256 均为 `679D5E3C406A3B2D1290FE5A682AEDA1006B1ACCFD636D66B90CACF0EA1C3EEC`。

[BattleAnimationProfiles.ResolveGroundTemplate](E:/game/magic/scripts/systems/content/presentation/BattleAnimationProfiles.cs:341) 现在以同类私有 nullable enum switch 表达 68 对纯映射；[ValidateSkillReferences](E:/game/magic/scripts/systems/content/presentation/BattleAnimationProfiles.cs:415) 先查询映射，再走原有 8 段推断。`None` 和未知枚举值返回 null，因此保留原来的推断入口，没有使用枚举默认值作为模板。

静态比较确认：旧条件链与新 switch 的 68 对 style/template 完全一致；跳过条件、8 段推断的代码及顺序、异常和最终 `Resolve` 调用保持不变。没有修改公开 API、内容 JSON、动画播放器、素材、存档或其他 O 项。

| 保障用例 | 已执行的断言 |
|---|---|
| 全部 68 种地面样式 | 正式 ContentSnapshot 的技能覆盖所有非 None 枚举值；逐技能正常引用通过，替换为错误模板后严格拒绝。没有把生产映射表复制到测试。 |
| 全部 8 类推断 | chain、unit spell、ranged shot、aura repeat、energy slash、ordered projectiles、sequential lance、orbit 的正式技能样例均通过。 |
| 优先级 | ground 与 chain 同时成立时 ground 优先；ground 对应错误模板时不能退回 chain；正式 unit-spell/energy-slash 重叠样例保持 unit-spell 优先。 |
| None / 未知枚举 | 两者在有 chain facts 时继续推断；没有适用事实时抛原类别错误，不误选默认火球模板。 |
| 跳过与拒绝 | 无 combat、空 profile ID 跳过；引用不存在和模板不匹配均抛 `InvalidDataException`，保留相应诊断类别。 |

| 阶段 | 命令 / 检查 | 结果 |
|---|---|---|
| 修改前 | `dotnet build magic.csproj --no-restore` | 退出 0；0 警告、0 错误 |
| 修改前 | 新引用校验 runner，开启 `--fail-on-output-error --lifecycle-correctness` | 1/1 PASS，退出 0，24.19 秒；生命周期 failures=0 |
| 修改后 | `dotnet build magic.csproj --no-restore` | 退出 0；0 警告、0 错误 |
| 修改后 | 同一 runner、同一参数 | 1/1 PASS，退出 0，24.15 秒；生命周期 failures=0 |
| 修改后 | 映射逐对比较、剩余推断源码比较、独立 diff 审查 | 无差异或实质问题；相关 diff 空白检查通过 |

聚焦命令：

```powershell
python tests/run_regression_suite.py --pattern run_battle_animation_profile_reference_regression.cs --fail-on-output-error --lifecycle-correctness
```

本次证据支持 O1 引用校验的等价整理；测试包含真实内容发布和引用校验，但不代表全部战斗逻辑、行/分支覆盖率或原生动画验收。未运行全量套件、性能基准或原生画面，耗时记录不用于宣称性能改善。临时基线副本、生成脚本与日志在核对后清理，正式保留源码、回归和本记录。
