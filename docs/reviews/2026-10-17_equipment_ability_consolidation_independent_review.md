# 装备能力收敛方案独立审查

日期：2026-10-17。审查对象：[装备能力分派与事实求值收敛方案](../archive/implementation-plans/landed/2026-10-17-equipment-ability-dispatch-fact-consolidation.md)。

结论：分阶段收敛、保留三个内容类型边界、runtime handler 与内容元数据分离的方向可行，但方案仍需补齐条件失败传播、真实调用者依赖、容器支持范围与生成闭环，才适合整体实施。以下问题都依据当前源码核查；没有发现需要推翻总体架构的证据。

三个子代理以 `fork_turns=none`、`gpt-5.6-sol / high` 独立启动，只收到方案路径和各自审查范围，没有继承此前对话、核查结论或彼此意见。分别阅读分派时序、fact/availability、内容/schema/离线边界。协调者复核下述关键源码，补充测试可行性检查，并合并重复意见。本轮没有修改原方案或生产代码。

基准：`E:\game\magic`，`main`，HEAD `7374e9bbcbfe405bb7e08591ddc8f6f5d71c7d9b`，无 upstream，工作区存在既有修改。被审方案为 244 行，SHA-256 `157aac2514e60998a6322990da4d60d5f329be4caeb69354ff37ae3dc8dcebc6`。方案行号均针对这一版本。

## 需要修订的问题

### R1 [P2] unavailable 缺少贯穿条件树的传播规则

方案位置：167–169、196–208 行。

方案要求区分“无法读取”和“读取到 0”，但没有定义该结果如何穿过 compare、all/any、子组和 negate。当前两个 evaluator 都只返回 bool，查询失败变成 false，最后再取反。仅让 fact resolver 返回 unavailable，并不能阻止上层把它当 false 后变成 true。

证据：[EquipmentAbilityUsageRuntime.cs:98](E:/game/magic/scripts/systems/battle/rules/EquipmentAbilityUsageRuntime.cs:98) 的组遍历及 144 行 negate；[BattleEquipmentAbilityConditionEvaluator.cs:113](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs:113) 的组遍历与 169 行返回。

具体反例：缺少战场而无法计算召唤数量时，对 `summoned_unit_count > 0` 的取反不应被解释为“已经确认没有召唤物”。非法 subject 或缺少 catalog 也存在同类问题。

建议：为阶段 3 明确 `Pass / Fail / Unavailable(reason)` 或等价结果，规定 all、any、negate 的完整真值表与 disabled reason。建议 all 遇到确定 Fail 可得 Fail，否则有未知则为 Unavailable；any 遇到确定 Pass 可得 Pass，否则有未知则为 Unavailable；negate 只反转已知真假。结果可确定不意味着提前停止遍历，仍应保留现有完整求值顺序和空组规则。阶段 1 保持旧行为，阶段 3 用缺失上下文、嵌套 all/any/negate 的反例单独验收，避免把语义修复混入提取。

### R2 [P2] 首批基线漏掉手动选择器缺少 item catalog 的现有差异

方案位置：193–196、234–235 行。

[GameRuntimeBattleSelection.cs:3339](E:/game/magic/scripts/systems/game_runtime/GameRuntimeBattleSelection.cs:3339) 的三个 availability service 构造点只传 skill catalog 和 binding，未传 item definitions；[IGameRuntimeBattleSelectionPort.cs:4](E:/game/magic/scripts/systems/game_runtime/IGameRuntimeBattleSelectionPort.cs:4) 也没有对应查询。service 在 [BattleSkillAvailabilityService.cs:121](E:/game/magic/scripts/systems/battle/runtime/BattleSkillAvailabilityService.cs:121) 将缺失参数替换为空表。`has_equipment_tag` 随后在 [EquipmentAbilityUsageRuntime.cs:220](E:/game/magic/scripts/systems/battle/rules/EquipmentAbilityUsageRuntime.cs:220) 返回 false。

这不是只存在于构造测试中的问题。生产凤凰手套的“主手未装备”和月蚀技能的“未穿重甲”都使用 `negate + has_equipment_tag`，分别见 [equipment_abilities.json:1552](E:/game/magic/data/configs/json/equipment_abilities/equipment_abilities.json:1552) 与 [11360](E:/game/magic/data/configs/json/equipment_abilities/equipment_abilities.json:11360)。缺失 catalog 会让条件错误通过。HUD、preview、执行则传入真实 item definitions，见 [BattleHudAdapter.cs:1251](E:/game/magic/scripts/systems/battle/presentation/BattleHudAdapter.cs:1251)、[BattleCommandPreviewBridgeService.cs:131](E:/game/magic/scripts/systems/battle/runtime/BattleCommandPreviewBridgeService.cs:131)、[BattleSkillExecutionOrchestrator.cs:613](E:/game/magic/scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.cs:613)。

失败场景：主手已有武器或已经穿重甲时，手动选择解析可认为装备技能可用，HUD/预览/提交却判不可用。当前证据是源码调用链，不是原生 UI 实测；提交复核仍可阻止非法执行。

建议：阶段 0 记录这一已知差异，单独补全 selection port 的依赖注入，并通过真实 `GameRuntimeBattleSelection` 路径验证与 preview/commit 一致。不要把它冻结成“必须保持”的目标行为，也不要仅用直接注入 Items 的服务 fixture 声称 facade 已覆盖。

### R3 [P2] 条件支持矩阵漏掉 weapon profile overlay 消费者

方案位置：62–71、123–131、193–208 行。

[EquipmentWeaponProfileOverlayService.cs:245](E:/game/magic/scripts/systems/battle/rules/EquipmentWeaponProfileOverlayService.cs:245) 还有一套条件组遍历；283 行的单条件求值只处理 `has_equipment_tag`。但是 [EquipmentAbilityBindingValidator.cs:1639](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs:1639) 对 overlay 只调用通用 `ValidateConditionGroup`，没有实现代码注释所称的专用 condition 限制。

反例：overlay 的 condition 使用合法 `compare_fact` 或 `has_status`，通用校验可以接受，runtime 却直接返回 false；若该组带 negate，还可能反向启用 overlay。它不是第三套完整 fact 解释器，但属于必须纳入支持合同的条件消费者。

建议：支持合同增加明确的 condition consumer/container，至少区分 reaction/action、granted availability、weapon-profile overlay。overlay 保持当前有限能力，不因共用解释器而自动获得新条件。添加受支持条件的正例及 unsupported condition 的内容发布拒绝例，并复用 `tests/battle_runtime/runtime/run_equipment_weapon_profile_overlay_regression.cs`。不要把 runtime 中识别的 `self/holder` 自动扩展为 JSON 新别名。

共享遍历还应接收 typed leaf evaluator：当前叶子包含 `compare_fact`、`has_status`、`has_equipment_tag`，只有 fact adapter 不能消除后两种条件的重复分派。另需区分“求值域”和“调用表面”：现有 [EquipmentAbilityConsumerKind](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityRuntimeDefinitions.cs:125) 是 Execution/Preview/AiScoring 等，而 [BattleSkillAvailabilityConsumer](E:/game/magic/scripts/systems/battle/runtime/BattleSkillAvailabilityService.cs:5) 是 ManualSelection/Hud/AiPlanning 等，不能直接视为同一枚举。先定义 Reaction、GrantedAvailability、Overlay 的求值合同，再明确不同调用表面如何映射到这些合同。

### R4 [P2] action 合同需要容器维度，不能只依赖 trigger/timing

方案位置：126–131、193–199、208 行。

当前 `world_effects` 持有通用 action 列表，[EquipmentAbilityBindingValidator.cs:1660](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs:1660) 会校验 trigger/timing 和普通 action，但未发现 `EquipmentWorldEffectDefinition` 的执行消费者。现有非空拒绝位于 [同文件:199](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs:199)，仅适用于 status-activated binding，不能作为普通 binding 的通用拒绝证据。

反例：普通 binding 在 `world_effects` 中放入 reaction 本来支持的 `(trigger,timing,kind)`，若只按这一键验证就会接受一条没有执行入口的动作。七份生产 JSON 的该容器当前为空，因此只扫描非空生产组合无法证明所有允许的内容形状都可执行。

建议：矩阵区分普通 reaction、outcome action、fatal success、world effect 和 query lane。对尚无 owner 的普通 world effects 明确拒绝非空内容，或明确排除该机制并保留专门的拒绝测试；本次收敛不应扩张为实现世界效果系统。对所有 schema 允许的 action 容器建立最小正/负例。

### R5 [P2] fatal success 的 condition 行为尚未固定

方案位置：57、139–158、193–208 行。

方案已经指出 fatal success 不单独掷 action RollGate，但遗漏了它目前也不求值 `action.ConditionGroup`。执行与预览均直接按 kind 调用，见 [BattleEquipmentAbilityRuntimeService.cs:2763](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:2763)、[3161](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:3161)。validator 却在 [EquipmentAbilityBindingValidator.cs:1145](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs:1145) 复用普通 `ValidateAction`，从而允许带 condition 的 success action。

反例：fatal success 的 `apply_status` 带一个确定为 false 的条件，当前仍执行。若共享 runner 一律套用动作 condition，新实现会跳过它；若同时补上 gate，还会改变 RNG 消耗。当前生产 success actions 未证明触发了这一缺口，不能写成已观察到的装备故障。

建议：阶段 0 加该反例，明确“普通动作门禁”和“fatal success 门禁”是不同 phase policy。阶段 3 推荐拒绝当前不支持的 success action condition/roll gate；若要启用，作为独立语义变更定义事实来源、读取时点和 preview 行为。

### R6 [P2] fact 合同漏掉嵌套载体和使用位置

方案位置：129、166–173、193–209 行。

fact 不只出现于 condition 的左右操作数。[BattleEquipmentDirectEffectActionResolver.cs:731](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentDirectEffectActionResolver.cs:731) 将 `DiceExpressionTermDefinition.CountBonusFact` 作为整数解析，失败便不增加骰子。对应 [EquipmentAbilityPayloadValidators.cs:129](E:/game/magic/scripts/player/progression/equipment_abilities/EquipmentAbilityPayloadValidators.cs:129) 只检查骰数和面数，没有该嵌套 fact 的语义校验。生产配置确有非空 `count_bonus_fact`，见 [equipment_abilities.json:16840](E:/game/magic/data/configs/json/equipment_abilities/equipment_abilities.json:16840)。

反例：把合法的 string/set fact 配到需要整数的 count bonus，词汇合法却无法执行，附加骰被静默忽略。consumer/subject 检查本身不能证明 fact 适合该使用位置。

建议：加入 compare operand、heal amount、dice count bonus 等 `FactUseSite` 或等价约束，遍历嵌套 query，并检查期望值类型、允许上下文、参数和缺失语义。保留当前生产加骰基线，增加合法 fact 但错误位置/值类型的拒绝例。对于其他骰子容器，应分别检查当前是否允许动态 fact，不能统一放开。

### R7 [P2] 生成范围漏掉显式 null 的独立路径表

方案位置：104–115、177–187、197、209 行。

[EquipmentAbilityContentJsonAuthoringDomain.cs:28](E:/game/magic/scripts/systems/content/equipment_abilities/EquipmentAbilityContentJsonAuthoringDomain.cs:28) 维护独立的 `ContentJsonNullabilityPolicy`，按 reaction/outcome/fatal 等完整容器路径列出允许 null 的字段。[ContentJsonTemplateMerger.cs:415](E:/game/magic/scripts/systems/content/json/ContentJsonTemplateMerger.cs:415) 在 DTO 反序列化之前就使用该表拒绝 null。

反例：新增 payload 的可空子对象，即使 DTO、schema、catalog 和映射全部正确，漏掉某个容器的 nullability 路径仍会先产生 `null_not_allowed`。因此“单一登记源”不能只覆盖方案列出的六处分派。

建议：由同一合同清单生成 nullable 字段到各合法容器的路径，或明确保留该手写面及覆盖检查。为缺失、显式 null、默认实例分别验证，并覆盖所有允许承载该 payload 的容器。不能假定 DTO 的可空声明自动覆盖模板合并边界。

### R8 [P2] 生成器与离线校验的强制入口尚未落定

方案位置：177–187、197、209 行。

这是实施设计未决，不是当前游戏运行故障。方案提出 `--check`，但没有确定生成器形态、输入/输出位置、生成源码是否提交、哪条构建/CI 命令强制检查，以及主项目/CLI 如何同时包含生成文件。[magic.csproj:13](E:/game/magic/magic.csproj:13) 当前没有该 codegen 接线；[Magic.ContentJsonValidation.Cli.csproj:15](E:/game/magic/tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj:15) 使用显式文件清单，不会自动包含新的 generated source。

同时，离线 validator 当前仅调用 [EquipmentAbilityImportVocabularyValidator](E:/game/magic/scripts/systems/content/equipment_abilities/EquipmentAbilityContentJsonAuthoringDomain.cs:98)。只让 CLI 编译通过，不能证明它消费新支持矩阵。即使进程内 ContentSnapshot 校验能拒绝非法组合，离线工具仍可能给出不同结论。

建议：明确纯 CLR 的闭集/容器支持合同由离线与进程内 validator 共用，外部 item/skill/status membership 保留在进程内。为生成器 `--check` 设置必跑入口，明确双项目的文件包含方式；对离线负例实际检查非零退出、稳定 rule id 与 JSON pointer，而不只检查编译。若刻意让离线工具只做词汇验证，则缩小方案中的一致性承诺并说明边界。

### R9 [P2] 共享循环尚未明确 binding 排序与候选快照时点

方案位置：135–158、193–208 行。

[CollectActiveBindings](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:3635) 先收集完整候选列表，再排序和逐项返回。排序依据是每个 binding 的**全部 reaction 中最小 priority**，相同优先级再按 BindingId 的 ordinal 顺序；不是当前事件所匹配 reaction 的 priority，见 [同文件:3709](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:3709)。binding 内 reaction 保持原列表顺序。

反例：A 有一个不匹配当前事件、但 priority 很小的 reaction，B 的匹配 reaction 优先级更高。若新 runner 扁平化后按匹配 reaction 排序，A/B 的执行和取样顺序会翻转。此外，动作可能在执行中改变状态或刷新装备投影，例如 [耐久破坏后的刷新](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentDirectEffectActionResolver.cs:607)；每个 action 后重新收集或重新验证来源，会改变已经选入列表的后续动作是否执行。

建议：阶段 0 明确候选列表在枚举开始时捕获、binding 排序、binding 内 reaction/action 顺序、后续 live fact 读取之间的区别。共享 runner 使用既有候选顺序，不自行全局排序，不因投影变化擅自取消已选动作。增加“不匹配 reaction 影响 binding 顺序”以及“执行中撤销来源但仍有后续动作”的顺序测试。若希望改变这些规则，另列语义变更。

### R10 [P2] 状态来源与召唤半径的统一规则还需具体化

方案位置：167–173、196、205–208 行。

方案建议统一为 canonical source contribution，但不能把没有 contribution 明细的状态视为旧数据并直接忽略。主 evaluator 的现行规则是：存在 contribution 明细时按来源求和；否则匹配 `source_unit_id` 后计入 `stacks`，见 [BattleEquipmentAbilityConditionEvaluator.cs:632](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs:632)。[BattleDamageResolver.Effects.cs:883](E:/game/magic/scripts/systems/battle/rules/BattleDamageResolver.Effects.cs:883) 及 899 行仍在正式生产路径创建只有 `source_unit_id/stacks` 的状态，因此后一分支属于当前数据模型。

建议保留该完整规则作为两消费者的共同目标，并分别覆盖多来源 contribution、无 contribution 的单来源状态、聚合 `source_unit_id` 为空但明细存在三种情况。这不是新增历史兼容逻辑。

召唤数量也不止“补上 radius”：[主 evaluator:683](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs:683) 用 `IntLiteral > 0` 表示半径，借 `ValueKind` 解析锚点；[SummonResolver:662](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentSummonResolver.cs:662) 只有锚点存在才执行距离过滤。正半径加无效或缺失锚点，当前会静默退成全战场计数。availability 则未实现该半径语义。

建议在内部投影出明确的召唤计数参数，定义正半径必须有合法锚点；内容非法时拒绝发布，合法配置在运行时缺少锚点时返回 Unavailable。同时明确零/负半径的当前含义并保留现有生产配置的基线。可先复用现有 wire 字段，不必把这次收敛扩张为 JSON schema 迁移。

## 验收与实施清单补充

以下属于应补充的实施证据，不能直接当作已经存在的运行时 bug。

1. **表现事实与重入顺序。** 同一 `BattleEventBatch` 不自动保证表现等价。其 [Reserve/Aggregation/AddActionPresentation](E:/game/magic/scripts/systems/battle/core/BattleEventBatch.cs:179) 和 [BattlePresentationParticipantCapture](E:/game/magic/scripts/systems/battle/runtime/BattlePresentationParticipantCapture.cs:21) 共同保证父动作、递归反应与 `FollowUps` 顺序。[BattleRuntimeLootResolver.cs:101](E:/game/magic/scripts/systems/battle/runtime/BattleRuntimeLootResolver.cs:101) 先标记已处理目标，再调用 on-kill，且传入原 batch。除 HP、状态、日志和 changed units 外，增加 `ActionPresentations` / `FollowUps` / participant checkpoints 的结构断言，以及嵌套击杀只结算一次的断言。无须为此改变动画内容或默认启动全面原生视觉验收。
2. **随机值归属。** 当前 [TrueRandomSeedService.cs:14](E:/game/magic/scripts/systems/platform/TrueRandomSeedService.cs:14) 已有确定性测试入口。after-hit 的每个 action gate 都读取相同的 [context.ForcedRollValue](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:2258)，而 [outcome table](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:2488) 强制传 0；[通用取样](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:3525) 的顺序是显式 forced 值、测试队列、真实随机源。fatal recovery 和区域检定还有各自的测试队列。应补一张取样归属表，并测试显式值与队列同时存在、多 action、outcome 和 preview 的取样与剩余队列；不能把显式 forced 值改为只消费一次或自动传入 outcome，也不能顺手赋予现有 `RngStream` 新行为。复用现有 seam，测试结束恢复全局状态。
3. **程序化 Definition 和输出 ABI。** enum 迁移需要同步测试 fixture 及 runtime/query/preview/report 的 kind 输出。迁移清单除主 service 外，还应包含 AttackModifierResolver、DirectEffectActionResolver、SummonResolver、TargetMarkResolver、CommandPreviewBridgeService 的 kind 判断。保留唯一的 wire-id 映射；enum 本身不能阻止 kind 与 payload 类型错配。明确保证仅针对经过内容发布的对象，还是额外引入 typed factory 校验程序化构造，不要暗中扩大承诺。
4. **优先复用相邻事实回归。** 除方案现列的十二个入口，HP 阈值、TU、状态总层数、召唤数量与装备技能 AI 已有专项 runner。应在阶段 0 映射到具体断言，再添加两消费者对照、缺失依赖和真实 selection port 的缺口用例。
5. **首批 AttackCheck/TurnEnd 试点基线。** 这两条路径直接遍历 `reaction.Actions`，不能因 runner 统一而自动启用 outcome table。TurnEnd 的 [ModifyAbilityState 分支](E:/game/magic/scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs:1074) 即使没有实际数值变化也置 `changed=true`，ConsumeStatusStacks 则仅在确实影响单位时置 true。[BattleTimelineDriver.cs:569](E:/game/magic/scripts/systems/battle/runtime/BattleTimelineDriver.cs:569) 据此写入 changed units，且调用位于低血量厄运之后、正常回合状态消耗之前。这些都是可观察合同，不能简单改成“有 mutation 才返回 true”。基线应覆盖返回值、caller batch、状态消耗顺序及 reaction/action gate；优先补充 `run_smiths_regret_weapon_ability_regression.cs`、`run_eternity_edge_weapon_ability_regression.cs`。

文字校准：方案 173 行可将 `self/holder` 的“现有程序化调用者迁移”改为“若发现程序化调用者则迁移”。独立检索未发现当前 scripts/tests/生产 JSON 中的此类 query 构造；目前已确认的是 runtime 接受别名，而内容词汇拒绝它们。

## 可保留的设计决定

- DTO → ImportModel → immutable Definition 三层承担不同边界，当前没有理由直接删掉 ImportModel。
- runtime handler 表与内容元数据分开，内容 catalog 不持有战斗服务 delegate。
- query 与副作用分离，保留附伤的 `ApplyDamageDiceActions` 防重，按阶段保留 RollGate/outcome/fatal 语义。
- 先通过旧实现的行为基线，再做等价提取，最后逐项实施语义修复。
- 保留同步嵌套反应、既有 canonical resolver、caller batch 与 detached preview 生命周期。
- 不以源码行数下降、catalog 数量或 schema PASS 代替真实行为验收。

## 证据边界

本轮执行了源码、项目文件、生产 JSON、调用者与既有测试断言的静态审查。没有运行 build、Godot、CLI、回归、性能测试或原生 UI；没有声称所有反例均已动态复现。主方案和生产文件保持原样，仅保存本次审查报告。
