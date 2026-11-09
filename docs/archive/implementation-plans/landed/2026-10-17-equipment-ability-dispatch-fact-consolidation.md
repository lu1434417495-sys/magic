# 装备能力分派与事实求值收敛方案

日期：2026-10-17，2026-10-18 补阶段 1、2 记录，2026-10-19 补阶段 3a、3b 与类型化合同记录，2026-10-20 补阶段 4 及其后一小批记录。版本：独立审查修订版，已补测试设计及落地前复核。状态：阶段 0b 修复随 `62b3270` 提交；阶段 0a 基线用例（见测试设计末尾状态表）与[阶段 0a 清单](2026-10-17-equipment-ability-dispatch-fact-consolidation-stage0a-inventory.md)（静态扫描，行号只对该文记录的文件摘要有效）随 `1fc6054` 提交；P1、P2 已并入正文。阶段 1 的条件规则提取与阶段 2 的动作分派收敛（含两处 executor B† 的独立修正批）已提交（`46fbd93`、`c55daaa`、`c027a1b`）；阶段 3a 的发布合同收紧、bool literal 独立修复、阶段 3b 的三态和共享 fact owner（含 core 事件事实）与类型化 kind/fact 合同随 `255f032` 提交，见下文“阶段 3a 实施记录”“阶段 3b 实施记录”“类型化 kind/fact 合同实施记录”。阶段 4 的登记生成（manifest、生成器、生成文件、共享 targets 与 C09–C13/G01–G04）与同一冻结窗口内的后一小批（字段级同构拷贝、闭集词汇与 trigger-timing 表迁入 manifest）于 2026-10-20 实施，随 `ae937e6` 提交，见下文“阶段 4 实施记录”“阶段 4 后一小批实施记录”；D07/D09/D11/S05 遗留用例随 `8cf5ba4` 提交。同日关闭最后一个遗留观察项：进入半径 lane 不再接受 `add_damage_dice`，随 `6ae5478` 提交，见“进入半径附伤合同修复记录”。方案已全部实施并提交。2026-10-25 补上阶段 3a 顺延的 availability 来源绑定状态条件校验，见“availability 来源绑定状态条件合同修复记录”。

归档：2026-10-25 连同测试设计与阶段 0a 清单从 `docs/proposals/battle/equipment_ability/` 移入本目录，正文未改写。文中的阶段顺序、行号、文件规模和“当前”表述只用于追溯；现行 owner 见[装备能力运行时](../../../design/battle/equipment_ability_runtime.md)与 [`project_context_units.md`](../../../design/project_context_units.md)，登记源与生成规则见[生成器说明](../../../../tools/equipment_ability_contract_codegen/README.md)。各状态表中反复记为“与本方案无关”的 5 个既有失败，2026-10-24 的后续定位见测试设计末节。

本版吸收[独立审查报告](../../../reviews/2026-10-17_equipment_ability_consolidation_independent_review.md)的 R1–R10 和五组验收补充。审查报告保留为修订前版本的证据，报告中的方案行号不适用于本版。下文明确区分当前行为、等价迁移约束和计划中的语义修复；修改本文不表示已实施任何代码变更。

具体输入、入口、断言、旧实现预期与阶段门禁见[测试用例设计](2026-10-17-equipment-ability-dispatch-fact-consolidation-test-cases.md)。测试设计进一步发现 selection/HUD 没有完整消费 entry 可用性，阶段 0b 已补入对应修复。各阶段新增用例的编写与运行结果见测试设计末尾的状态表。

初次核查对象是 `E:\game\magic` 工作区，分支 `main`，HEAD `7374e9bbcbfe405bb7e08591ddc8f6f5d71c7d9b`，无 upstream。相关 service、evaluator、usage 文件已有未提交修改；下方规模、数量和行号固定为初次审计快照，不代表 HEAD 的内容。

测试设计期间共享工作区继续更新。收尾复核时service为4,122行，出现`ResolveUnitEnterRadius`及`ResolveEquipmentActionTarget`，evaluator为894行；本任务未写这些源文件。因此不再把下方3,820行及对应位置称为最新工作区统计。测试文档记录两个时点的源码摘要，并核对新增入口；实施前必须固定实际revision/dirty范围，按最新支持面建立基线。

新增的`OnUnitEnterRadius/AfterUnitEnter` lane、`entered_unit_id`和`weapon_profile_kind`须加入阶段/事实合同，不能沿旧数量写死allowlist。进入者通过现有`target`角色传递，不新增`entered_unit` selector。测试设计D12/C06补入该路径；D04/D08显式关闭无关的新cooldown/rescue扩展，以保留原基线的诊断能力。

结论：重复分派、重复 fact 解释和多处手工登记确实存在，但“56 个执行分派点”“三大链 846 行”“四层 payload 类型”“HP 公式逐字相同”需要修正。建议先建立执行阶段与 fact 支持合同，收敛 fact 的公共计算，再按阶段迁移动作分派，最后减少内容层的机械登记。三个内容类型边界保留，战斗查询与副作用执行继续分离。

## 落地前复核（2026-10-17 午）

对当前工作区（service 4,153 行、8 份装备能力 JSON / 244 个 binding / 62 个 `(trigger,timing,kind)` 组合）复核后，阶段 0b 的缺陷全部在源码中确认并已实施；其余阶段开工前须先修正以下问题。

| # | 问题 | 影响阶段 | 处理 |
|---|---|---|---|
| P1 | 分层门禁冲突。方案把 `EquipmentAbilityActionKind/FactKind` 与生成的 support contract 放在 `scripts/systems/content/equipment_abilities/`，该目录在 [`layer_rules.json`](../../../../tools/architecture/layer_rules.json) 中属 `content_authoring`。runtime（`battle/runtime` = `application`）与 rules（`battle/rules` = `domain_runtime`）被 `application-to-view-or-root`、`domain-runtime-to-upper-layer` 禁止依赖 `content_authoring`，且 baseline 必须为空。“生产 runtime 不再以 wire 字符串比较 Definition.Kind”与拟议落点直接冲突 | 1、2、3a、4 | 纯 CLR 合同仍放 content 目录供 CLI 链接，但 runtime 可见的 enum、`ToWireId` 映射及 support contract 类型须经 `symbolOverrides` 映射为 `content_definition`（已有 `SkillTypeKind` 等先例），已并入正文“分层落点（P1）”：逐类型 `symbolOverrides`，不做整目录路径降级；生成器只读校验 override 集合；以 analyzer 零 `MAGICARCH` 诊断为验收项 |
| P2 | 共享 runner 的门禁序列缺项。当前命中链的实际顺序是 once_scope → reaction cooldown → condition → RollGate → 动作；once_scope 在 condition 之前消费，condition 失败也已消耗；`add_damage_dice`、`apply_edge_feature` 在各自 executor 内消费 once_scope。cooldown 在 AttackCheck、TurnEnd、伤害完成、授予技能、击杀与命中各链都有独立 check，并在 condition 与 RollGate 均通过后、handler 之前 commit。reaction 还新增了 `cooldown_tu`、`once_scope`、`radius`、`target_team_filter`、`requires_player_confirmation`（V1 由 validator 拒绝）、`projected_effect_categories`（query 侧消费）。上文的 runner 图、阶段合同和支持矩阵都未列出这些项，测试设计 D04/D08 还显式把 cooldown 置 0，没有任何基线保护其时序 | 0a、2、3a | 已并入正文“门禁序列合同（P2）”逐链表；同时记录两处 executor 约定不一致（B†）。0a 基线见测试设计 EA-D13 |
| P3 | 测试设计 EA-S03 的 HUD oracle 错误。HUD 技能槽 `DisabledReason` 由 `BattleSkillTooltipPanel` 原样显示给玩家，与普通施法阻止原因同为玩家文案；填入 `equipment_skill_availability_blocked` 会把内部码暴露给玩家，与“不改变 HUD 玩家文案”矛盾 | 0b | 已按实施修正：HUD 槽显示既有的 `技能入口当前不可用。`（与 preview/commit 同源常量 `BattleSkillAvailabilityService.SkillEntryDisabledMessage`），内部码保留在 `BattleAvailableSkillEntry.DisabledReason` |
| P4 | CI 验收不可执行。仓库无 git remote，`.github/workflows/ci.yml` 的新 job 不会运行 | 4 | 验收以本地命令为准；CI job 可保留为配置，但不能作为完成证据 |
| P5 | 并发编辑。service、evaluator、DTO/ImportModel/mapper/projection/validator 于当日 11:34 被并行工作批量修改，装备内容到 12:53 仍在写入。阶段 1/2/4 会大面积改写这些文件 | 1、2、3a、4 | 开工前与并行工作确认冻结窗口或合并顺序；每阶段开工时重新记录 revision/dirty 范围。2026-10-18 阶段 1 期间，并行的 Iron Bulwark 工作仍在新增 service 的 `.Defense` partial、validator/projection 的 Defense partial、内容 DTO/mapper 与 schema，并在验证批次中途重建程序集；阶段 1 只改了对方未在改的条件求值段落。阶段 2 经确认在共享工作区实施，对方 18:46 恢复写入后，归因与修正批验证改在工作区外的隔离副本中进行；阶段 3a/4 仍须等冻结窗口 |

复核同时确认：当前生产内容不触发 3a 拟收紧的任何规则（无非空 `world_effects`、fatal success 无 condition/gate、授予技能 reaction 无 gate/outcome、AttackCheck/TurnEnd 无 outcome），收紧不会误拒现有内容。阶段 4 的 `BeforeTargets=CoreCompile` 检查也会作用于 Godot 编辑器触发的 C# 构建（不属于 `DesignTimeBuild`），Python 将成为编辑器构建的前置依赖，须作为显式决定写入工具说明。

### 阶段 0b 实施记录

- `IGameRuntimeBattleSelectionPort.GetItemDefinitions()` 由 facade 从 battle runtime 的 item 索引提供（无 runtime 时回到 content catalog）；`GameRuntimeBattleSelection` 的三处 availability 构造统一经 `CreateSkillAvailabilityService()` 注入。接口不提供空表默认实现，7 个测试 port 显式实现。
- `SelectBattleSkillSlotTyped` 在普通施法阻止检查之后拒绝 `IsSelectable=false` 的 entry；已选技能的再次点击仍按原逻辑取消选择。`SyncSelectedBattleSkillState` 在 entry 变为不可选时清除选择。
- `BattleHudAdapter.BuildSkillSlots` 仅在普通施法检查允许时用 entry 可用性禁用槽位，普通原因优先。
- 回归：[`run_equipment_granted_skill_selection_regression.cs`](../../../../tests/runtime/facade/run_equipment_granted_skill_selection_regression.cs) 经真实 selection、HUD、preview 与 commit 覆盖 S01、S02、S03、S04（凤凰与生命重燃）、S06（以生产的生命重燃 HP≤50% 条件代替合成 grant）。S05 的 AI 新 fixture 未编写，既有 `run_battle_ai_equipment_granted_skill_regression.cs` 通过。

### 阶段 1 实施记录（2026-10-18）

起点为 HEAD `3c6c208` 加共享工作区未提交修改。当时并行的 Dawn Paladin / Iron Bulwark 工作仍在写 service、evaluator、内容 DTO/mapper/projection/validator 与 schema；本批只改下列文件，service 与 evaluator 中对方的 hunk 原样保留。

- 新增 [`EquipmentAbilityConditionRules`](../../../../scripts/systems/battle/rules/EquipmentAbilityConditionRules.cs)（`battle/rules`，只依赖 Definition 与 `ProgressionDataUtils`）。它拥有条件树遍历（先 conditions 后子组、不短路、空组为真后再 negate），按 kind 与 payload 类型分派到 `IEquipmentConditionLeafEvaluator` 的 `CompareFact`、`HasStatus`、`HasEquipmentTag` 三个叶子入口，以及 `GroupReferencesFact`、`CompareInt`、`SetContains`、`StringNamesEqual`、`HpPercentBp`、`ApplyFactIntAggregation`、`ClampFactInt`。
- 未知非空 mode 的旧差异以 `EquipmentConditionUnknownModePolicy` 显式表达：reaction 用 `FailGroup`（不读叶子、不应用 negate，直接失败）；availability 与 overlay 用 `CombineAsAll`。阶段 3a 发布拒绝未知 mode 后删除该枚举。
- 三个求值域各用一个只读 struct 实现叶子入口并以 `ref` 传入，避免每次求值分配：reaction 的 `ReactionLeafEvaluator`、availability 的 `AvailabilityLeafEvaluator`、overlay 的 `OverlayLeafEvaluator`（`compare_fact`/`has_status` 直接失败）。overlay 原注释称内容校验会拒绝其他叶子，与 validator 实际只做通用条件校验不符，已改正。
- 删除的重复实现：service 的 `CompareInt`（service 内 roll gate、fatal gate、gate 概率估算三处，以及 evaluator 与 area 检定的调用改用 rules）、evaluator 的 `ConditionGroupReferencesFact`、`ApplyFactIntAggregation` 与三个条件 kind 常量、availability 的 `CompareInt`/`ApplyFactIntAggregation`/`ClampFactInt`、state resolver 的 `ClampFactInt`。
- fact 获取分支全部留在两侧 adapter，没有统一计数算法。HP 只共享算式：reaction 在缺属性快照时仍以 max HP 1 计算，availability 仍失败；两侧都继续用 int 乘法。`contains` 只有 reaction 读取任意集合，availability 仍只接受 `battle_environment_tag` 与字符串字面量。
- 顺延项。`battle/core/EquipmentAbilityEventFacts`：阶段 1 没有 rules 读取事件值，提前拆出 `EquipmentAbilityFactContext` 要改写 hub 中 12 个工厂方法，而该文件正被并行修改；改在阶段 3b 首个共享 fact owner（`current_tu` 的事件优先级）需要事件值时引入。类型化 `EquipmentAbilityActionKind/FactKind` 与 P1 的 `symbolOverrides`：它们在投影边界改变 `Definition.Kind` 的类型，涉及的 RuntimeDefinitions/DefinitionProjection 正被并行修改，留到 P5 冻结窗口内与阶段 2 一起做。
- 测试（阶段 1）：fact runner 新增 `TestEvaluationReadOrder`（EA-F03 的阶段 1 读取顺序部分：两种 mode 策略下外层 all/any 均按 0、1、2、3 完整读取；`FailGroup` 遇未知 mode 不读叶子）、`TestSharedComparisonAndArithmetic`（比较闭集、`contains`/`eq` 空值、HP 下界与钳制、aggregation）、`TestMissingAttributeSnapshotDivergence`（B†：缺属性快照时 reaction 为 10000bp、availability 失败，阶段 3b 改为两侧 Unavailable）。验证结果见测试设计状态表。

### 阶段 2 实施记录（2026-10-18）

起点为阶段 1 收尾后的工作区（service 4,148 行，SHA-256 前缀 `6ba6b4dc482a`）。并行的 Iron Bulwark 工作 06:04 起停写，18:46 恢复，其后改 AI 评分、伤害/豁免 resolver 与防御预览，未改本批文件；本批未触及其任何 hunk。

- 新增 service partial [`ReactionRunner`](../../../../scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.ReactionRunner.cs)：`RunReactions`/`RunBindingReactions` 沿用 `CollectActiveBindings` 的候选与排序，按 authored 顺序遍历 reaction，再按封闭的 `EquipmentReactionGatePolicy`（`Hit`、`Checked`、`FinalizedDamage`、`GrantedSkill`）执行“门禁序列合同（P2）”逐链表的 reaction 层与 action 层顺序、once_scope 消费点、cooldown check/commit 时点、RollGate 的 forced 值与记录 sink、preview 概率估算和 raw-only 过滤；`Hit` 在第一个 action 前抽 outcome table。事件以只读 struct `EquipmentReactionEvent` 携带 owner/event target/事实/门禁输入，各链 adapter 以 `ref` 传入的 struct 实现 `IEquipmentReactionPhase`，不分配、不装箱。
- 新增 [`ReactionPhases`](../../../../scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.ReactionPhases.cs)：各链的 kind 分派原样迁入，`AbilityStatePhase`（AttackCheck 与 TurnEnd 共用，保留 no-op `modify_ability_state` 报 changed、空消费不报 changed）、`HitPhase` 与 `UnitEnterRadiusPhase`（共用命中分派，后者以 `AcceptsReaction` 承担 radius/team/越界判定）、`OnKillPhase`、`FinalizedDamagePhase`、`GrantedSkillPhase`。返回值、changed unit 写入、preview sink 与 unsupported reason 不变。授予技能入口自行过滤 binding 后逐个调用 `RunBindingReactions`；fatal success 与 mark 到期保留专用 adapter。
- 主 service 由 4,148 行降至 2,595 行（runner 与 phases 两个 partial 另计）；删除 `ResolveActions`、`ResolveOnKillActions` 及六条链各自的遍历与门禁代码。
- 等价性依据：各链事件 context 均为 init-only，事实上下文只读 `timeline.current_tu`，而 TU 只由 `BattleTimelineDriver` 推进，故事件内一次构造与原先逐 reaction/action 重建等值；进入半径链原先每个被接受的 reaction 新建一个丢弃的 hit result，现为每个来源单位一个，handler 只向其追加、不回读，不可观察。
- 独立修正批（原 D13 两处 B†，配旧实现失败的反例）：`Hit` 策略不再在 `apply_edge_feature` 的 handler 之前提交 cooldown，由 executor 在落点检查、once_scope 消费与 cooldown 复查之后、放置成功时提交（`ActionCommitsCooldownItself`）；`ResolveAddDamageDiceAction` 新增 reaction 参数，在提交路径于条件与 RollGate 之后消费 once_scope，与伤害 query lane 一致。两处未统一顺序，各 executor 保留各自时点。
- 验证见测试设计“2026-10-18 阶段 2 状态”。

### 阶段 3a 实施记录（2026-10-18 实施，2026-10-19 复核）

起点为阶段 2 提交 `c027a1b` 加共享工作区未提交修改。并行的 stealth/ambush 工作 20:46 起写入，使共享工作区一度无法构建，本批先在工作区外的隔离副本（HEAD 加本批 hunk）验证；该工作 22:13 后停写，2026-10-19 在共享工作区复跑，结果见测试设计“2026-10-19 阶段 3a 状态”。期间并行工作已直接扩展支持合同（`finalized_damage.qualified_command` lane、`command_summoned_units`、`original_type_hp_damage`、attack-roll query 与 AttackCheck lane 捕获 `skill_id`），说明该表已是新增 kind/lane 的共享登记点。

- 新增 [`EquipmentAbilitySupportContract`](../../../../scripts/systems/content/equipment_abilities/EquipmentAbilitySupportContract.cs)（纯 CLR，content 目录，经 CLI glob 链接）。lane 表按 `(trigger, timing)` 登记每个真实执行或 query 入口：可分派的 action kind、是否读取 reaction/action RollGate、outcome、once_scope、cooldown，以及该入口实际捕获的事件 fact。lane 名称对应 owner 方法（如 `hit.on_hit`、`damage_roll_query.bonus_dice`、`hit_bonus_damage_linked_state`）。另登记 fatal success 允许集、reaction/holder 两组主体、42 个 wire fact 的值类型/subject 策略/是否事件 fact/是否可用于 availability、两个 runtime-only fact 与可聚合 fact。表只描述 runtime 当前读取什么，不新增能力。
- 新增 [`EquipmentAbilityPureContractValidator`](../../../../scripts/systems/content/equipment_abilities/EquipmentAbilityPureContractValidator.cs)：先跑既有 vocabulary 校验（闭集错误继续用 `equipment_ability.vocabulary.*`，不新增同义码），再逐容器检查 lane、门禁与 fact。新 rule 共 23 个，前缀 `equipment_ability.contract.`：action 的 `lane_unsupported`/`gate_unsupported`/`outcome_unsupported`；reaction 的 `trigger_timing_unsupported`/`once_scope_unsupported`/`cooldown_unsupported`/`projected_effect_categories_unsupported`；`roll_gate.invalid`、`outcome_table.invalid`；`world_effect.unsupported`；fatal success 的 `condition_group_unsupported`/`roll_gate_unsupported`；`overlay.condition_leaf_unsupported`；condition 的 `subject_unsupported`/`compare_unsupported`/`parameter_invalid`；fact 的 `domain_unsupported`/`subject_unsupported`/`value_type_mismatch`/`parameter_invalid`/`parameter_unsupported`/`use_site_unsupported`/`event_unavailable`。reaction 级字段要求该 reaction 所有 action 落到的 lane 都读取它；事件 fact 必须被每个相关 lane 捕获，否则恒读默认值。
- 接入点四处，只有入口前缀不同：JSON authoring domain 的 domain-local validation（`/entries/N`）；`EquipmentAbilityContentRegistry.Rebuild` 在投影前对直接 ImportModel 运行（`/packs/N`，错误与 catalog 校验错误合并后一并拒绝，保留上次成功 snapshot）；装备闭包生成的校验服务；离线 CLI。`EquipmentAbilityImportVocabularyValidator.Validate` 改收 source label 与 base pointer，不再依赖 JSON entry context。
- RollGate 校验 compare 闭集、非空 `rng_stream`、骰子结构（正数个数/面数、无 count 缩放、≤64 颗）。仓库没有 stream 标签闭集，只要求非空，不赋予 `RngStream` 新语义。`count_bonus_fact` 只有 `add_damage_dice` 读取，其他骰子容器非 null 即以 `fact.use_site_unsupported` 拒绝。
- 两处接线修正：CLI 项目改用 `scripts/systems/content/equipment_abilities/**/*.cs` 单一 glob（HEAD 的逐文件清单漏 8 个文件，CLI 在 HEAD 即无法构建）；nullability 表补 reaction 与 outcome action 级 `roll_gate/roll/terms/*/count_bonus_fact` 两条路径，此前 JSON 无法写出任何 action 级 gate。
- 测试 fixture 调整：registry 回归的 `immediate_weapon_attack` 原挂在 on_hit，runtime 只在 on_kill 执行，改为 on_kill/after_kill。
- 放弃一项拟定校验：availability 忽略 `require_source_binding_match`，但该字段只存在于未提交的并行工作，拒绝规则随该特性落地。（该特性随 `255f032` 提交后规则一直未补，2026-10-25 补上，见“availability 来源绑定状态条件合同修复记录”。）
- 独立修复批（bool literal）：两侧 evaluator 原以 `IntLiteral` 读取 `value_kind=bool` 的 literal（恒 0）。未提交的 Dawn Paladin 内容有 5 条附伤以 `is_opposing_faction eq bool:true` 判定，结果对盟友触发、对敌人永不触发。两侧改经 `EquipmentAbilityConditionRules.LiteralInt` 读取；fact runner `TestBoolLiteralReadsItsBoolField` 在旧代码失败、修复后通过。已提交内容未使用 bool literal。
- 2026-10-19 复核时另修两项既有失败，均与 3a 无关：ranged modifier 的 6 个可选骰子 DTO 加 `JsonIgnore(WhenWritingNull)`，canonical 写出不再产生 nullability 表不允许的显式 null（HEAD 即失败）；JSON 回归的 payload kind 总数随并行工作新增的 `command_summoned_units` 由 30 改为 31。

### 阶段 3b 实施记录（2026-10-19）

起点为阶段 3a 复核后的共享工作区（并行工作 10-18 22:13 后停写，本批期间无外部写入）。本批改写 evaluator、availability 与 overlay 的叶子 adapter 及 service 的 `EquipmentAbilityFactContext`，并行工作在这些文件中的 hunk（has_status 的来源/时限校验、`original_type_hp_damage`、`AttackAction` 与 root-command once scope）原样迁入新结构。

- 三态。[`EquipmentAbilityConditionRules`](../../../../scripts/systems/battle/rules/EquipmentAbilityConditionRules.cs) 改为返回 `EquipmentConditionResult`（`Pass/Fail/Unavailable` 加 reason 与组内相对路径），叶子接口同步改为三态；聚合按上文真值表，仍完整读取全部叶子与子组，可选的诊断列表按 authored 顺序收集每个不可读取项，结果为 Unavailable 时主原因取首个。`EquipmentConditionUnknownModePolicy` 删除：未知非空 mode 在读完子项后为 Unavailable，三个域一致；内容发布由 vocabulary 校验拒绝（3a 起直接 Rebuild 同样经过）。bool 入口只在 Pass 时放行；availability 外部 reason 仍是 `equipment_skill_availability_blocked`，HUD/text 无变化。
- 共享 fact owner。新增 [`EquipmentAbilitySharedFacts`](../../../../scripts/systems/battle/rules/EquipmentAbilitySharedFacts.cs)（`battle/rules`）：七项交集与 `has_equipment_tag` 各一个计算入口，另含召唤匹配谓词与 `EquipmentSummonCountQuery`（由既有 `IntLiteral`/`ValueKind` 派生半径与 anchor 主体，不存 unit 引用、不改 JSON/Definition）。新增 [`EquipmentAbilityStateRules`](../../../../scripts/systems/battle/rules/EquipmentAbilityStateRules.cs)：state schema、存储类型、charge/counter 键与读值规则，runtime 的 `BattleEquipmentAbilityStateResolver` 只保留写侧并改用它，availability 删除自己的副本。召唤 resolver 的匹配谓词改用共享谓词，计数、消费与条件读取因此共用一个过滤。两侧 adapter 只负责主体、binding、catalog 与注入状态的映射。
- 事件事实。新增 [`battle/core/EquipmentAbilityEventFacts`](../../../../scripts/systems/battle/core/EquipmentAbilityEventFacts.cs)，只承载事件捕获值和可选的事件自身 TU；`EquipmentAbilityFactContext` 改为“事件事实 + 显式注入的 `BattleState`”，`CurrentTu` 成为派生属性（事件 TU 优先，否则注入战场 TU），`WithEventTu` 显式设定事件 TU。现有工厂都不设事件 TU，因此生产读值与原来相同。evaluator 不再持有主 service 与召唤 resolver 引用。
- 逐项语义变化（旧 → 新）：
  - `hp_percent_bp`：缺属性快照时 reaction 由“max HP 按 1 计算”、availability 由“失败”统一为 Unavailable；算式、max 下界与 int 运算不变。
  - `current_tu`、`battle_environment_tag`、`source_status_total_stacks`、`summoned_unit_count`：reaction 不再回退读取 runtime 的 live state，未注入战场为 Unavailable；availability 无战场时由“读作 0”改为 Unavailable。
  - `source_status_total_stacks`：availability 由“只按聚合 `source_unit_id`”改为与 reaction 相同的三种来源模型（有明细只计持有者明细，无明细才按来源计全部层数）。受影响生产内容为 Starfell 的 `star_map_guidance`、`starfall` 两个授予技能，只在多个持有者向同一状态贡献层数时结果不同。
  - `summoned_unit_count`：带半径时 reaction 的 anchor 缺失由“退成全场计数”改为 Unavailable；availability 由“忽略半径”改为以持有者为 anchor 计数，并只接受 `value_kind=source`。3a 原先以 `fact.parameter_unsupported` 拒绝 availability 的任何半径，现改为对非 `source` anchor 报 `fact.parameter_invalid`。生产的 Ravenplume 均为 0 半径，结果不变。
  - `status_stacks`：要求来源匹配但来源单位缺失时由 0 改为 Unavailable；`equipment_ability_state` 读值不变，缺 binding/来源/实例为 Unavailable。
  - `has_equipment_tag`：三个域共用一个实现。空槽为 Fail（不需要 catalog）；槽位有物品但缺 catalog 或缺该物品定义由 Fail 改为 Unavailable，negate 后不再放行。
  - 其他 reaction fact 未迁入共享 owner，原“读取失败”分支统一映射为 Unavailable（主体、属性快照、target mark 等）；`weapon_item_tags` 缺 catalog 或物品定义由空集合改为 Unavailable。`nearby_*` 计数与 `weapon_item_tags` 的物品索引仍从 runtime 读取，不属于本批。比较两侧类型不符（含 string literal 进入整数比较）为 Unavailable，发布期已由 3a 拒绝。
- 生产内容影响核查：扫描全部生产 JSON 中带 negate 的条件组，叶子只有持有者状态、`target` 的 creature tag、战场环境 tag、target mark 与持有者主手/身体装备。它们所在 lane 的主体都存在（含 Blood Knight 两个授予技能，均为敌方单体目标技能），catalog 由阶段 0b 起注入，因此 Unavailable 传播不改变已发布内容的结果。
- 测试与验证见测试设计“2026-10-19 阶段 3b 状态”。

### 类型化 kind/fact 合同实施记录（2026-10-19）

阶段 1 顺延、本应与阶段 2 同批的类型化合同，在阶段 3b 之后、同一停写窗口内实施。

- 新增 `EquipmentAbilityKinds.cs`（纯 CLR，content 目录，CLI 经 glob 链接；阶段 4 删除，enum 与 wire 表改由 [`EquipmentAbilitySupportContract.Generated.cs`](../../../../scripts/systems/content/equipment_abilities/generated/EquipmentAbilitySupportContract.Generated.cs) 生成，手写 helper 在 [`EquipmentAbilityKindWire.cs`](../../../../scripts/systems/content/equipment_abilities/EquipmentAbilityKindWire.cs)）：`EquipmentAbilityActionKind`（28 项）、`EquipmentAbilityConditionKind`（3 项）、`EquipmentAbilityFactKind`（42 个 wire fact 加 `effect_categories`、`damage_origin_kind` 两个 runtime-only 项；`None` 表示 literal query），以及唯一的 wire 映射 `EquipmentAbilityKindWire`（`ToWireId`、`TryParse*`、`IsWireAuthorable`）。四个类型按 P1 以 `T:` 登记到 `layer_rules.json` 的 `symbolOverrides`，层为 `content_definition`；构建无 `MAGICARCH` 诊断，`layer_baseline.json` 仍为空。
- `EquipmentAbilityActionDefinition.Kind`、`EquipmentAbilityConditionDefinition.Kind` 与 `EquipmentAbilityFactQueryDefinition.FactId` 改为上述 enum。投影边界（`EquipmentAbilityDefinitionProjection.Kinds.cs`）严格解析：projection 只在 binding validator 通过后运行，因此未知 kind 或 fact query 的未知/runtime-only fact 直接抛出，暴露校验缺口而不是发布无类型 Definition；literal query 的 fact 恒为 `None`。`EquipmentAbilityClosedVocabulary.FactIdValues` 改为直接取 `AuthorableFactWireIds`，fact 闭集只有一份。
- runtime 与 rules 的全部 kind/fact 读取改为 enum：主 service 的 28 个 `ActionKind*` `StringName` 常量（含并行工作新增的 `command_summoned_units`）、evaluator 的 `Fact*` 常量和 condition rules 的三个 kind 常量删除，`GroupReferencesFact` 改收 `EquipmentAbilityFactKind`。preview/结果 DTO 的 `ActionKind` 仍是 wire id，统一经 `ToWireId` 写出（`damage_aura`、`moving_area` 等非 action 结果标识不变）。content 层（DTO、ImportModel、mapper、validator、support contract）继续使用 wire id。
- 生产 runtime 已无 `Definition.Kind`/`FactId` 与 wire 字符串的比较；enum 化后这类比较无法通过编译，所有残留读取点由编译器定位。测试 fixture 同步迁移：直接构造的 Definition 写 enum；以 wire id 描述 fact 的 fixture builder 在自身边界解析（`ParseTestFact`），读取生产内容的断言改为比较 enum。
- 验证：publish-contract runner 新增 kind 表与 payload catalog、条件 catalog 的双向相等，以及全部 fact 的 wire 往返与 authorable 判定；结果见测试设计“2026-10-19 类型化合同状态”。

### 阶段 4 实施记录（2026-10-20）

冻结窗口：开工时三个目标目录（content、progression 的 `equipment_abilities` 与 `tests`）最后写入为 10-19 06:42，套装工作已全部提交（HEAD `594cbae`），共享工作区只有本方案两份文档的未提交修改；实施期间无外部写入。起点即 HEAD `594cbae`。

- 登记源。[`equipment_ability_contract.json`](../../../../tools/equipment_ability_contract_codegen/equipment_ability_contract.json)（schema 1，SHA-256 前缀 `a1e02dc9cc8d`）登记 3 个 condition、28 个 action（wire id、显式 order、enum、DTO/ImportModel/Definition 类型名、命名转换与 validator 入口及参数、consumer support、state access、fatal success）、44 个 fact（42 个 wire fact 与 2 个 runtime-only）、20 条 lane、比较符、三组 subject、40 个非 payload 的 `[JsonSerializable]` 根，以及 nullability 的 4 个命名 shape、4 个容器、3 条 wrapper 规则、4 条 payload 规则与 14 条直接路径。迁移时用临时脚本把 manifest 与 HEAD 的手写表逐项比对：lane、fact、wire 表、catalog、handler spec、`JsonSerializable` 集合及 35 条 null 路径全部相等。
- 生成器。[`generate_equipment_ability_contract.py`](../../../../tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py)（标准库）先完整校验 manifest（未知键、重复 order/wire/enum/类型、未知 shape/container/action、非法路径与符号、入口参数闭集）再渲染全部输出；`--write` 逐文件“临时文件 + 原子 rename”，只删带本工具头且不在输出清单中的文件；`--check` 只读。退出码 0/1/2，错误用 MSBuild 规范格式 `origin : error EACGnnn : message`。输出 UTF-8 无 BOM、LF、单末尾换行，两行头记录生成器版本、manifest schema 版本与 manifest 字节（LF 归一）的 SHA-256。`--repo-root` 下 manifest 与输出目录都按固定相对路径解析，并经包含性 guard。
- 生成文件（content 5 个，progression 3 个）：`EquipmentAbilitySupportContract.Generated.cs`（三个 kind enum、`EquipmentAbilityKindWire` 的 wire 表与 `IsWireAuthorable`、支持合同全部数据表）、`EquipmentAbilityPayloadKindCatalog.Generated.cs`、`EquipmentAbilityImportGraphMapper.Generated.cs`（`TryFromDto*Payload` 与 `ToDto*Payload`）、`EquipmentAbilityJsonSerializerContext.Generated.cs`、`EquipmentAbilityNullabilityPaths.Generated.cs`；`EquipmentAbilityBuiltInHandlerSpecs.Generated.cs`、`EquipmentAbilityDefinitionProjection.Generated.cs`、`EquipmentAbilityBindingValidator.Generated.cs`。它们只路由到具名手写方法；`EquipmentAbilityKinds.cs` 删除，手写 helper 移到 `EquipmentAbilityKindWire.cs`（partial）。
- 删除的手写登记：kind 表、支持合同数据表、catalog 两张表与 schema branch、mapper 的四段 kind 分派（非对象/未知 kind/DTO 不匹配的诊断策略留在手写 `FromDto*Payload`）、`[JsonSerializable]` 列表与 context 声明、authoring domain 的 35 条 null 路径、handler spec 两张表、projection 的两段 switch、binding validator 的 condition/action 分派。projection 的 30 个 switch 分支机械转为 `ProjectPayload(XImportModel)` 具名重载（command summoned units 沿用已有具名方法）；validator 中原内联的 has_status、compare_fact、add_damage_dice（含 inherit_primary 触发器检查）、attack_roll_bonus（含开指令状态检查）四段业务校验拆为具名方法，其余 action 直接路由到 `EquipmentAbilityPayloadValidators` 既有方法。手写文件净减约 1,000 行。
- 实施中定下的三项约束，均写入生成器与工具说明：
  - System.Text.Json 源生成器（.NET 8 SDK）拒绝分散在多个 partial 声明上的 `[JsonSerializable]`（hintName 冲突，context 不生成），因此生成文件承载 context 的唯一声明与全部 71 个登记，manifest 也登记非 payload 的根类型。
  - C# 不保证不同 partial 文件的静态初始化顺序，因此生成 partial 拥有该类型的全部静态数据字段（含派生的索引与 schema branch），手写 partial 只保留方法。
  - Roslyn 把 `*.Generated.cs` 视为生成代码，而架构 analyzer 以 `GeneratedCodeAnalysisFlags.None` 跳过生成代码。实测：在生成文件中加一个 content_authoring → application 的引用，不加配置时构建 0 错误。生成器因此在两个生成目录各输出受管的 `.editorconfig`（`generated_code = false`），同一探针随即报出 `MAGICARCH001`。生成 partial 与手写部分同层：progression 的 `*Definition*` 为 `content_definition`，其余为 `content_authoring`。runtime 可见类型仍是既有的四个 override，`--check` 比对 `layer_rules.json` 中生成类型的 override 集合，缺失或多余退出 1，不写该文件。
- 构建接线。[`EquipmentAbilityContractCodegen.targets`](../../../../tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets) 由 `magic.csproj` 与 CLI 项目各导入一次，`BeforeTargets="CoreCompile"`，仅 `DesignTimeBuild=true` 跳过，无 Inputs/Outputs；仓库根由 targets 自身位置解析，Python 由 `MagicEquipmentAbilityContractPython`（默认 `python`）配置，路径以正斜杠传入以免末尾反斜杠吞掉引号。“正式构建（含 Godot 编辑器触发的 C# 构建）需要 Python 3.9+”已写入[生成器说明](../../../../tools/equipment_ability_contract_codegen/README.md)与 [CLI 说明](../../../../tools/content_json_validation/README.md)。CLI 的 content 目录本就是单一 glob，自动包含 `generated/`；progression 的生成文件不进入 CLI。`.github/workflows/ci.yml` 新增 `content-contracts` job，`regressions` 依赖它，`validate` 同时要求两者成功；按 P4 只作配置，不作完成证据。
- 未做与偏差：
  - 字段级同构拷贝的“后一小批”、`EquipmentAbilityClosedVocabulary` 迁入 manifest、`BuildTriggerTimingSpecs` 生成三项本批未做，已由下文“阶段 4 后一小批实施记录”完成。
  - “各 availability 调用表面的域映射”在代码中没有消费者，未登记，以免新增无人校验的第二份声明。
  - runtime 没有按 kind 注册的 delegate 表（分派在各 phase 的 switch 中），C13 的“运行期 delegate 对照”不适用；lane 与 runtime 注册的对照沿用 `TestContractMatchesRuntimeRegistrations`。
- 测试与验证见测试设计“2026-10-20 阶段 4 状态”。

### 阶段 4 后一小批实施记录（2026-10-20）

起点为阶段 4 未提交的工作区；三个目标目录自阶段 4 后无外部写入。生成器、manifest 与 C# 改动先在工作区外的源码副本中完成并编译，期间共享工作区只有并行编写 D07/D09/D11/S05 回归的一个 writer（只写四个 runner），等其完成后再整体同步回共享工作区验证。manifest schema 与生成器版本均升为 2，只接受 2，不保留旧版读取。

- 字段级同构拷贝。manifest 的 condition/action 条目新增可选 `fields`：每个字段的 `name` 同时是 JSON 属性、ImportModel 成员与 JSON pointer 段，DTO/Definition 成员取其 PascalCase；`codec` 是生成器内封闭的六种规则（`value`、`text`、`string_names`、`object`、`object_list`、`named`），每种固定 DTO→ImportModel、ImportModel→DTO、ImportModel→Definition 三个方向的表达式，修饰符只允许 `default`、`to_dto_coalesce`、`project_coalesce`、`project_min` 与具名 `project`/`from_dto`/`to_dto` 方法（以 SYMBOL 校验，不接受任意表达式）。带 `fields` 的 kind 必须使用默认入口，生成 `FromDto`/`ToDto`（content 的 `EquipmentAbilityImportGraphMapper.Payloads.Generated.cs`）与 `ProjectPayload`（progression 的 `EquipmentAbilityDefinitionProjection.Payloads.Generated.cs`，按路径属 content_definition，与手写部分同层）。
- 迁移范围：除 `command_summoned_units`（已有独立具名转换）外的 30 个 kind、289 个字段全部落入上述规则；临时脚本从手写代码抽取并分类，无法分类即中止，结果没有需要保留手写的字段。手写侧删除 90 个方法，新增 3 个具名转换（`ProjectDamageTypeMode`、`ProjectHealingCapKind`、`ClampMirrorStatusHealMultiplierPercent`），其主体就是原内联表达式。嵌套类型（骰子、fact query、AC 组件倍率、槽位权重、伏击）的转换仍手写，由 `object`/`object_list`/`named` 按名调用。
- 等价性依据：另一临时脚本把 90 个生成方法与删除前的手写方法逐一比较（折叠空白、统一参数名，三个新具名转换展开回原表达式），全部相等；字段顺序沿用原初始化器顺序，因此嵌套诊断的产生顺序不变。完整性由 C13 新断言保证：每个带 `fields` 的 kind，字段集合必须分别等于 DTO 的 `JsonPropertyName` 集合、ImportModel 的声明成员与 Definition 的可初始化属性；临时从 manifest 删去 `heal.clamp_attribute_bonus_at_zero` 后，三条断言同时失败。
- 闭集词汇。manifest 新增 `vocabulary`（trigger/timing 带 enum 名，另含 condition group mode、fact query kind、subject、aggregation、value kind），生成 content 的 `EquipmentAbilityClosedVocabulary.Generated.cs`（列表、集合与 `IsKnown*`，API 不变）；progression 的手写 `EquipmentAbilityClosedVocabulary.cs` 删除，CLI 不再显式链接它（content 目录 glob 已包含生成文件）。生成器新增交叉校验：每条 lane 的 trigger/timing 必须在词汇内、每个 trigger/timing 至少有一条 lane，合同 subject 组与 fact 值类型必须是词汇允许的取值。
- trigger-timing 表。`BuildTriggerTimingSpecs` 改由 lane 的 trigger/timing 对生成（handler spec 生成文件），与手写表逐项比较 13 个 trigger 的 timing 列表完全一致；字典插入顺序改为词汇顺序，消费者只做查找与集合比较。trigger/timing enum 与投影的 `TryParseTrigger`/`TryParseTiming` 仍手写，C13 断言它们与 manifest 的 wire/enum 配对一一对应。
- 验证见测试设计“2026-10-20 阶段 4 后一小批与遗留用例状态”。

### 进入半径附伤合同修复记录（2026-10-20）

后一小批的验证记下一个观察项：`hit.unit_enter_radius` lane 接受 `add_damage_dice`，但 runtime 只把骰子追加到 after-hit 结果并消费 once_scope，没有调用方把这些骰子结算为伤害。按阶段 3a 的原则（只放行有实际消费者的组合），本批在合同中拒绝，不补结算：

- 理由：`add_damage_dice` 的语义是扩展一次伤害骰，进入事件没有伤害骰可扩展。补结算等于给它新增“直接造成伤害”的玩法语义，而这已由 `deal_damage` 承担。生产内容（Death Reaper 唯一的进入半径反应只用 `has_status` 与 `trigger_skill`）不受影响。
- 改动：manifest 的 `hit.unit_enter_radius` 删去 `add_damage_dice` 并补 note，`hit.on_hit` 的 note 同步改写（schema 不变，SHA-256 前缀 `9e8bee16ea69`）；`--write` 只改了生成文件的头 hash 与 support contract 的 lane 表及注释。runtime 不变：`HandleHitAction` 在 `ApplyDamageDiceActions=true` 时的附伤分支保留，生产中已无内容能到达，仍由直接构造 after-hit context 的测试使用。
- 回归：publish-contract runner 原有的 `AssertValid("outcome add_damage_dice on unit entry")` 断言的正是旧行为，现改为普通 actions 与 outcome actions 两条 `equipment_ability.contract.action.lane_unsupported` 负例（三个入口一致），另加 outcome `heal` 正例，表明 lane 本身仍支持 outcome。
- 验证见测试设计“2026-10-20 进入半径附伤合同修复状态”。

### availability 来源绑定状态条件合同修复记录（2026-10-25）

阶段 3a 顺延的最后一项。`has_status.require_source_binding_match` 已随 `255f032` 落地，但只有 reaction 叶子读取它（层数大于 0，再核对来源 provenance 与时限）；granted availability 的叶子只判断持有者身上有该状态，配置该字段时恒被忽略。按 3a 原则拒绝，不为 availability 新增来源匹配能力：

- 改动：`EquipmentAbilityPureContractValidator` 在非 reaction 域遇到 `require_source_binding_match=true` 时报新规则 `equipment_ability.contract.condition.parameter_unsupported`，pointer 指向该字段（与 `fact.parameter_unsupported` 同义，表示该域不读取的参数）。overlay 域此前已整体拒绝 `has_status`，实际只影响 granted availability。runtime、manifest 与生成文件不变。
- 生产内容：唯一的 availability `has_status`（Frost Warden 龙形）未设该字段；含共享工作区未提交内容在内全部通过 `TestProductionContentSatisfiesContract`。
- 未处理：两域 `has_status` 对 0 层状态的判定仍不同（reaction 为 Fail，availability 为 Pass）。据 2026-10-24 的定位，生产路径创建状态时层数为 1、降到 0 即删除，因此不可观察；本批不改语义。
- 验证见测试设计“2026-10-25 归档复核”。

## 事实核查

本节是初次审计的固定快照；“当前”等相对表述均指该时点，不能用于推断共享工作区后续变更。

### 主 service 的规模与分派

[`BattleEquipmentAbilityRuntimeService.cs`](../../../../scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs) 当前为 3,820 个物理行，最后一行是类闭合括号。共 52 个 `action.Kind ==` 和 4 个 `action?.Kind ==`，合计 56 个比较表达式。它们分布在八个主要分派方法中，其中 49 个是主链分支，另 7 个是伤害完成预览内部的能力判断。

| 方法 | 行范围 | 方法行数 | 主链分支数 |
|---|---:|---:|---:|
| `ResolveAttackCheck` | 857–952 | 96 | 2 |
| `ResolveTurnEnd` | 1013–1105 | 93 | 2 |
| `ResolveFinalizedDamageReaction` | 1124–1479 | 356 | 7 |
| `ResolveGrantedSkillUsed` | 1504–1842 | 339 | 11 |
| `ResolveOnKillActions` | 1908–2056 | 149 | 9 |
| `ResolveActions` | 2234–2453 | 220 | 14 |
| `ResolveFatalInterceptSuccessActions` | 2763–2827 | 65 | 2 |
| `PreviewFatalInterceptSuccessActions` | 3161–3286 | 126 | 2 |

按完整方法统计，最大的三个为 356 + 339 + 220 = **915 行**；若选伤害完成、授予技能和击杀三个方法，则为 **844 行**。原说法的 846 行未按一致口径复现。以上是源码规模，不是耗时或可直接删除的行数。

恰有 11 个 kind 出现在至少两条链：`apply_status`、`consume_status_stacks`、`modify_ability_state`、`trigger_skill`、`clear_status`、`heal`、`heal_from_fact`、`modify_action_points`、`deal_damage`、`mark_target`、`summon_units`。

这八条链不是整个装备 runtime 的完整矩阵。攻击/伤害只读 modifier 已由 `BattleEquipmentAttackModifierResolver` 消费；target-mark expiry、fatal、charge、temporal 等另有 owner。27 个 action kind 也不等于 27 个通用副作用 handler：其中包含只读查询型动作，以及同时参与查询和提交的附伤动作。

当前分派支持表如下。Q=独立查询，H=共用命中后动作，C=攻击检查后，T=回合末，D=伤害完成，G=授予技能使用后，K=击杀，M=mark 到期，F=fatal 成功动作。表中“有入口”不代表该动作在所有 preview 模式都能执行。

| kind | 有分派的路径 |
|---|---|
| `add_damage_dice` | Q、H（有防重门禁） |
| `immediate_weapon_attack`、`loot_quantity_multiplier`、`schedule_area_effect` | K |
| `deal_damage`、`mark_target` | H、G |
| `heal`、`heal_from_fact`、`clear_status` | H、D、G |
| `attack_roll_bonus`、`attack_roll_advantage`、`critical_hit_override`、`attack_defense_modifier` | Q |
| `damage_roll_mode_override`、`damage_reduction`、`grant_mitigation_tier`、`summoned_unit_attack_roll_modifier` | Q |
| `apply_status` | H、D、G、K、F |
| `modify_action_points` | H、G、K |
| `apply_battle_terrain_effect_after_check`、`apply_edge_feature`、`equipment_durability_damage` | H |
| `modify_ability_state`、`consume_status_stacks` | H、C、T、D、G、K |
| `trigger_skill` | H、D、K、M、F |
| `summon_units` | G、K |
| `consume_summoned_units` | G |

`add_damage_dice` 在正式伤害 query 中已收集，`BattleDamageResolver` 的三个 after-hit context 会设置 `ApplyDamageDiceActions=false`，避免 H 再算一次。支持合同必须精确到 kind×路径×能力，不能把每个 kind 简单标成 query 或 mutation 二选一。此防重门禁必须原样保留。

### 重复编排并不完全等价

- 命中链先通过 reaction gate，再调用 `CollectReactionActions`；该方法在执行第一个动作前就抽取 outcome table，然后按“普通 actions → 被选 outcome actions”的顺序运行。动作逐个检查 condition 和 action gate，不能改成先执行普通动作、再抽表。证据：主 service 769–793、2234–2268、2455–2517。
- 授予技能链只遍历 `reaction.Actions`，检查 reaction/action condition，没有消费 reaction/action RollGate，也没有选 outcome table。证据：1504–1560。对目录中七份生产 JSON 的静态扫描发现 31 条授予技能 reaction，均未配置这些门禁；这是潜在内容合同缺口，不能据此断言当前装备概率失效。
- 伤害完成入口还有 `raw_damage` 专用门禁、来源/受击者角色转换、预览概率与 branch-local 状态。预览不能通过执行 `RollGatePasses` 来复用主流程。证据：1124–1286、1295–1312。
- fatal 的概率与 usage 由 intercept 仲裁拥有；success actions 只支持 `apply_status` / `trigger_skill`，执行和 preview 均不读取 action condition 或 action RollGate，其主体顺序是“受救者作为 owner，伤害来源作为 event target”。当前 validator 却接受这些字段；四个生产 success actions 均未配置它们。恢复、搬移、原点爆发和成功动作有既定先后，不能直接套入普通 reaction。证据：2763–2827、3161–3286。
- AttackCheck/TurnEnd 直接遍历 `reaction.Actions`，不选 outcome table。TurnEnd 的 `modify_ability_state` 即使 resolver 无实际改动也返回 changed；`consume_status_stacks` 仅在实际影响单位时返回 changed。`BattleTimelineDriver` 据此写 changed units，并在低血量厄运之后、正常回合状态消耗之前调用该入口。证据：857–952、1013–1105；[`BattleTimelineDriver.cs`](../../../../scripts/systems/battle/runtime/BattleTimelineDriver.cs) 569–600。
- `CollectActiveBindings` 先收集候选列表，按 binding 的全部 reaction 的最小 priority、再按 BindingId ordinal 排序；binding 内按原始 reaction/action 列表顺序遍历。不是按当前匹配 reaction 的 priority 全局排序。证据：主 service 3635–3737。
- 当前设计文档记录过命中后 `heal_from_fact` / `mark_target` 被静默跳过后补齐的历史；当前预览也有明确的 unsupported/conditional 路径。前者证明漏分派风险，后者不应全部判为 bug。见[当前实现文档](../../../../docs/design/battle/equipment_ability_runtime.md)的“2026-10-15 反应动作补齐”和预览边界。

对七份生产 JSON 的静态 action/阶段扫描得到 61 个 `(trigger,timing,kind)` 组合，未发现落在当前已知 query、reaction、target-mark 执行路径之外的组合；fatal success 的四个动作也都在专用允许集合内。这只验证配置存在对应分派路径，不证明每个分支的实际效果、预览和完整战斗行为已经运行通过。

### 两套 fact 求值与一套校验词汇

主要求值器有两个：

1. `BattleEquipmentAbilityConditionEvaluator`：reaction/action 条件及战斗查询，读取事件事实、来源状态和战场。
2. `EquipmentAbilityUsageRuntime`：装备授予技能 availability，供显示、预览、AI 与提交复核使用，只有 holder 与有限上下文。

所谓“半套”更准确地说是 `EquipmentAbilityClosedVocabulary` 与 `EquipmentAbilityBindingValidator` 的独立语义声明和校验。它们不计算 fact。Definition projection 只是转换；preview 复用上述求值路径及 detached state，不构成第三套完整解释器。另有 [`EquipmentWeaponProfileOverlayService`](../../../../scripts/systems/battle/rules/EquipmentWeaponProfileOverlayService.cs) 的条件树遍历，只实现 `has_equipment_tag`；它不是第三套完整 fact 求值器，但必须纳入条件支持合同。当前 overlay 校验仅调用通用条件校验，尚未拒绝其他合法词汇条件。

两个求值器共同支持七项：`battle_environment_tag`、`current_tu`、`hp_percent_bp`、`equipment_ability_state`、`status_stacks`、`source_status_total_stacks`、`summoned_unit_count`。

| 差异 | reaction 求值 | availability 求值 | 影响 |
|---|---|---|---|
| HP 百分比 | `Math.Clamp`；无属性快照时以最大 HP 为 1 继续计算 | `Mathf.Clamp`；无属性快照直接失败 | 正常输入算式重复，缺失输入不等价 |
| subject | source/attacker/owner，及多种 target 身份；空值失败 | 空/source/self/holder；拒绝 owner/target | 不能把两套别名直接取并集 |
| 状态总层数 | 有 contribution 时按来源求和；无明细时按 `source_unit_id/stacks` 计入 | 主要按 `status.source_unit_id` 汇总 | 多来源状态会产生不同结果；无明细状态仍由生产代码创建 |
| 召唤数量 | 支持查询半径与 anchor | 未应用同样的半径/anchor 语义 | 带查询参数的同一 fact 可能不同 |
| 缺少 battle/state | 若依赖无法满足则解析失败 | 部分计数仍返回成功的 0 | `eq 0` 的条件结果可能相反 |
| 当前 TU | 优先事件上下文，部分路径允许 runtime fallback | 显式 battleState | 预览不能从 live runtime 补上下文 |

直接证据：

- [`BattleEquipmentAbilityConditionEvaluator.cs`](../../../../scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs) 365–370、632–725、841–866。
- [`EquipmentAbilityUsageRuntime.cs`](../../../../scripts/systems/battle/rules/EquipmentAbilityUsageRuntime.cs) 173–190、253–423；HP 算式当前在 **284 行**，原引用 268 行已过时。
- 主 service 3573–3591 的 `ResolveSubject`。

两处 HP 乘法都是 `int`，而 `hp_before_percent_bp` 已使用 `long`。本轮没有证明生产 HP 到达溢出区间；加宽运算可以作为独立数值修复，但不能悄悄混入“逐输入保持行为”的重构。

availability 共享了服务，并不代表调用者提供了相同依赖。当前 [`GameRuntimeBattleSelection.cs`](../../../../scripts/systems/game_runtime/GameRuntimeBattleSelection.cs) 3339–3407 的三处构造缺少 item definitions，service 以空表替代，使 `has_equipment_tag` 返回 false；生产凤凰手套的主手限制、月蚀的重甲限制经 negate 后可能错误通过。HUD、AI、preview、提交路径传入真实 item definitions。该差异已由源码调用链确认，尚未动态复现 UI 操作；应单独修复，不能当作要保持的等价基线。

测试设计追加核查：有完整 catalog 也不保证调用者消费可用性。`SelectBattleSkillSlotTyped` 与 `SyncSelectedBattleSkillState` 仅以查到 entry 为依据，未检查 `entry.IsSelectable`；[`BattleHudAdapter.BuildSkillSlots`](../../../../scripts/systems/battle/presentation/BattleHudAdapter.cs) 也只使用普通施法/资源检查得到的 slot 状态，未合并 entry 的禁用标记。`TryGetSkillEntryBySlot/TryResolveSkillEntry` 的成功只表示找到 entry。阶段 0b 因而必须同时修复依赖与这三处消费；用仅受 HP availability 条件控制、普通技能规则允许的合成 grant 排除其他门禁遮蔽。以上同样是静态发现。

当前 closed vocabulary 实际声明 **40 个 fact**，不是旧文档的 35 个。主 evaluator 还识别 `effect_categories` 与 `damage_origin_kind`，但词汇表不允许这两项进入正式 JSON。这是校验与运行时覆盖集合不一致，不能仅靠新增 enum 解决。`run_equipment_conditional_mitigation_tier_regression.cs:1080` 已有直接构造 `damage_origin_kind` 的 fixture，因此类型化阶段不能按 40 项词汇表直接删运行时支持。先在内部 typed 合同中保留已实现项及其当前 consumer 范围；是否正式开放两项 JSON 能力属于阶段 3 的独立合同修复，不随等价提取自动发生。

### 内容类型与新增 kind 成本

生产 payload 是三层：

```text
strict JSON DTO → plain ImportModel → immutable Definition
```

例如 `ApplyStatusActionPayloadJsonDto` → `ApplyStatusActionPayloadImportModel` → `ApplyStatusActionPayloadDefinition`，分别位于 DTO 718 行、ImportModels 257 行、RuntimeDefinitions 540 行。没有第四层 authoring Resource；mapper 赋值语句和 runtime resolver 参数不算独立数据类型。

这三层各有作用：DTO 拥有 JSON 形状与必填/未知字段规则；ImportModel 供离线校验与同步内容构建使用；Definition 拥有运行时只读集合、`StringName` 与 typed 语义。离线 CLI 在 [`Magic.ContentJsonValidation.Cli.csproj`](../../../../tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj) 60–70 行链接 DTO、ImportModel、mapper、catalog，但不链接 runtime Definition/projector。直接删 ImportModel 会改变这条依赖边界。

“新增 kind 登记五处”低估了完整接入成本。仅通用手写登记/分派就有六处，另外还有三个 payload 类型声明与 `[JsonSerializable]` 登记：

| 登记或分派 | 当前 owner |
|---|---|
| kind → DTO/ImportModel | `EquipmentAbilityPayloadKindCatalog.Actions`，23–58 行 |
| kind → Definition 与消费者元数据 | `EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs`，29–156 行 |
| kind → DTO 解析及 ImportModel | `EquipmentAbilityImportGraphMapper.FromDtoActionPayload`，2239 行起 |
| ImportModel → DTO | 同文件 `ToDtoActionPayload`，2459 行起 |
| ImportModel → Definition | `EquipmentAbilityDefinitionProjection.ProjectActionPayload`，455–808 行 |
| ImportModel → validator | `EquipmentAbilityBindingValidator.ValidateAction`，788–916 行 |

需要声明状态的 action 还可能触及 `EquipmentAbilityStatusDeclarationCatalog`。[`EquipmentAbilityContentJsonAuthoringDomain.cs`](../../../../scripts/systems/content/equipment_abilities/EquipmentAbilityContentJsonAuthoringDomain.cs) 还维护按完整容器路径登记的 `ContentJsonNullabilityPolicy`，模板合并在反序列化前按此表判断显式 null，不能由 DTO 可空声明代替。运行时 handler 接入与对应回归另计。schema 是生成产物，不应当作另一份手写 kind 真相源。

## 推荐设计

### 一份声明式支持合同和运行时专用 handler 表

引入不依赖 Godot/battle runtime 的封闭 `EquipmentAbilityActionKind` 与 `EquipmentAbilityFactKind`，声明放在纯 CLR content 合同层。JSON 的现有 kind/fact 字符串保持不变，在投影边界严格转换；未知值和 kind/payload 不匹配不得进入 ContentSnapshot。程序化 Definition 构造、测试 fixture 与所有 kind 读取点同步迁移，不增加并行字符串属性或字符串 fallback。preview/report 对外仍使用现有 wire id，由唯一 `ToWireId` 映射输出。

**分层落点（P1）。** 纯 CLR 合同文件放在 `scripts/systems/content/equipment_abilities/`，供离线 CLI 链接。按 [`layer_rules.json`](../../../../tools/architecture/layer_rules.json)，该路径属 `content_authoring`；而消费 kind/fact 的 `battle/runtime`（`application`，preview 服务为 `battle_runtime_isolated`）与 `battle/rules`（`domain_runtime`）都被 deny rule 禁止依赖 `content_authoring`。层违规由 analyzer 以 `MAGICARCH001` error 报出，会直接中断 `dotnet build magic.csproj`，`layer_baseline.json` 也必须保持为空。处理规则如下：

- runtime 可见的合同类型逐个以 `T:` 文档 id 登记到 `symbolOverrides`，层为 `content_definition`。这些类型包括 `EquipmentAbilityActionKind`、`EquipmentAbilityFactKind`、wire 映射静态类，以及 lane/阶段/门禁策略/条件域/use-site 等 enum 和只读合同记录。做法与已有的 `T:SkillTypeKind` 相同：它声明在 `content_authoring` 路径的 `scripts/player/progression/SkillDef.cs`，经 override 归入 `content_definition`。
- 不对整个目录做 `pathMappings` 降级，否则 DTO、ImportModel、mapper、payload catalog 和纯 validator 也会被 runtime 合法引用。这些类型保持 `content_authoring`，runtime、rules 和 preview 不得引用。
- 被 override 的类型只能依赖 BCL 和其他同样被 override 的合同类型，不能引用 DTO、ImportModel、mapper 或 validator。analyzer 不拦截 `content_definition → content_authoring`，这一条由代码审查及下述生成检查保证。
- `EquipmentAbilityConditionRules`（`battle/rules`）与 `battle/core/EquipmentAbilityEventFacts`（`domain_state`）只读取 override 后的合同类型和 Definition。runtime handler registry 在 `application` 层构造，覆盖检查读取的也是 override 后的支持合同。
- 每批新增类型时，同批提交对应 override。阶段 1 起每个引入合同类型的批次都要验收：`dotnet build magic.csproj` 无 `MAGICARCH001/002/003` 诊断，`layer_baseline.json` 仍为空。阶段 4 的生成器在 manifest 中标出 runtime 可见类型，`--check` 只读比对 `layer_rules.json` 中的 override 集合，缺失或多余均以退出码 1 失败；生成器不写 `layer_rules.json`。

本期保证经过正式内容发布的 Definition 合法；enum 本身不保证程序化对象的 kind/payload 配对。现有程序化测试构造必须显式校验或经过共享 fixture；不为此新增全项目 typed factory，也不把其安全性写成已经获得的保证。

支持合同至少描述：

- action kind、payload 类型、所需上下文；
- action 容器、实际执行/query lane、trigger/timing 或 fatal success 等专用阶段；
- query、commit、detached 确定投影、概率摘要、明确 unsupported 等模式；
- reaction/action RollGate、outcome table 在该阶段是否支持；
- fact 的值类型、允许求值域/subject、使用位置、必要参数和缺失规则；
- condition 叶子在各求值域中的支持范围，以及显式 null 的合法字段与容器路径。

现有 `EquipmentAbilityHandlerSpec.ConsumerSupport` 只按 consumer 描述支持，没有完整阶段矩阵。应扩展/组合该元数据，不另建一份互不校验的 allowlist。纯 CLR 离线 validator、进程内 validator 与 runtime registration 覆盖检查消费同一声明合同；item/skill/status 等外部 catalog membership 仍由进程内校验拥有。

容器与执行能力按以下规则拆开，不能只按 `(trigger,timing,kind)` 判定：

| 容器/路径 | 等价迁移阶段 | 合同收紧后的发布规则 |
|---|---|---|
| reaction 普通 actions | 保持各阶段原有 condition、gate、选取顺序 | 仅允许有实际 lane 的 kind；授予技能链不支持的 gate/outcome 配置拒绝 |
| outcome entries actions | 保持原有抽表时点与普通 actions 之后的执行顺序 | 仅允许实际支持 outcome 的阶段；不能自动为 AttackCheck/TurnEnd 等入口启用 |
| fatal success actions | 使用独立 policy，不求 action condition/gate | 只允许既有两种 kind；`condition_group` 或 `roll_gate` 非 null 即拒绝，包括空条件组；本期不新增其门禁语义 |
| world effects | 不接入共享 runner，记录普通 binding 的现有校验缺口 | 阶段 3 起普通与 status-activated binding 的非空 `world_effects` 均拒绝；当前无执行 owner，本期不实现世界效果系统 |
| modifier/query lane | 仍由原 query resolver 计算 | 按真实 query 入口校验；`add_damage_dice` 的 query/commit 双路径与防重合同单独登记 |
| target-mark 到期等专用路径 | 保留既有 adapter | 按真实 owner 的能力校验，不因主 runner 缺分支误拒绝 |

`world_effects` 的现有非空拒绝只覆盖 status-activated binding，普通 binding 仍可通过通用校验；生产容器为空不能证明机制已落地。阶段 0 的测试必须构造所有 schema 允许容器的最小输入，不能仅扫描已有非空 JSON。

对允许 RollGate 的普通路径，纯合同校验还需覆盖 compare 闭集、骰子结构/范围与已有 stream 标签词汇，不能只检查“该阶段允许 gate”。这些结构校验不赋予 `RngStream` 当前没有的独立随机流行为。

条件求值域拟定义为 `Reaction`、`GrantedAvailability`、`WeaponProfileOverlay`。它与调用表面分开：现有 `EquipmentAbilityConsumerKind` 的 Execution/Preview/AiScoring/Snapshot/Trace 是执行能力描述；方案将 `BattleSkillAvailabilityConsumer` 的 ManualSelection/Hud/TextSnapshot/AiPlanning 等统一映射到 `GrantedAvailability` 域，使用各调用者显式提供的状态。这是待实施的合同映射，必须逐个核对调用依赖，不能从 enum 名称推断已一致。detached preview 是隔离状态和结果策略，不另授予一套 fact 权限。overlay 仅允许当前支持的 `has_equipment_tag` 和合法主体，不因复用遍历而获得 `compare_fact` 或 `has_status`。

fact 使用位置拟定义 `CompareOperand`、`HealAmount`、`DiceCountBonus`。compare 两侧必须满足所选操作符的类型规则；heal/dice 要求整数 fact。校验从 condition、`heal_from_fact.amount_fact`、每个允许动态查询的 `DiceExpressionTerm.CountBonusFact` 递归进入，检查类型、求值域、主体和参数组合。其他骰子容器中现有禁止动态 fact 的约束保留，不通过公共类型统一放开。错误必须定位到具体嵌套 JSON pointer。

**runtime delegate 不挂入内容 catalog。** `EquipmentAbilityPayloadKindCatalog` 是离线工具依赖，不能引用战斗服务或 Definition 类型。实际 handler registry 由 battle runtime 在 setup 时构造，dispose 时解除引用；静态内容只携带声明式合同。其 handler 继续委托已有 status/direct-effect/skill/area/state/mark/summon resolver，不重写伤害、豁免、移动与死亡算法。

### 统一动作遍历，保留阶段 adapter

目标是“一份副作用动作遍历核心 + 各阶段适配 + typed handler 表”，不是把所有 27 种能力都送入同一个战斗执行器。

```text
事件入口 / query 入口
  ├─ query → 既有 attack/damage modifier resolver → canonical rule
  └─ reaction 阶段 adapter
       → 事件角色和 fact context
       → 本阶段 reaction 门禁与 action 选取
       → 共享有序 action runner
           → 动作 condition / 本阶段 action gate policy
           → kind 对应 handler
           → 既有 canonical resolver
           → 本阶段 typed result、原 batch、preview sink
```

第一批迁移共用的 condition/dispatch 编排，后续再合并已证明相同的 gate 代码。阶段 adapter 保留 reaction 筛选、binding 选择、outcome 选择时点、fatal 仲裁和结果归并。runner 的 gate 策略应是封闭 typed policy，不堆积互相组合的布尔开关。

**门禁序列合同（P2）。** typed gate policy 必须逐链复现下表的顺序及“消费/提交”时点，不能只描述成“condition + gate”。once_scope（`turn`）与 reaction cooldown 都按 `(来源 instance, binding, reaction, action)` 计账，账本挂在能力拥有者单位上：once_scope 写 per-turn charge，cooldown 写 per-battle 的 `last_triggered_tu`。cooldown 的 check 是只读的，commit 才写入；preview 和 AI 估值只允许 check。

| 链 | reaction 层 | action 层（逐 action） |
|---|---|---|
| 命中 `on_hit/after_hit`、`on_attack_hit`、`on_hit_received`；`on_unit_enter_radius` 复用同一 action 层 | condition → RollGate（显式 forced 值优先）；进入半径先检查 radius、team、旧锚点在半径外、新位置在半径内；outcome 在第一个 action 前抽取 | once_scope 消费 → cooldown check → condition → RollGate → cooldown commit → handler。once_scope 在 condition 之前消费，所以 cooldown、condition 或 gate 失败时，本回合次数也已用掉。`add_damage_dice` 与 `apply_edge_feature` 跳过这一步，交由 executor 处理 |
| `apply_edge_feature` executor | — | 先做落点和既有 face 等合法性检查 → once_scope 消费 → 再次 cooldown check → 放置 |
| `add_damage_dice` 的伤害 query lane（`CollectBonusDamageDiceActions`） | 由调用方筛选 | `require_weapon_damage` → condition → RollGate → once_scope 消费 → cooldown check → 追加结果 → cooldown commit。once_scope 在 condition 与 gate 之后才消费，和命中链相反 |
| AttackCheck、TurnEnd | condition → RollGate（forced 0）；不抽 outcome | cooldown check → condition → RollGate → commit → handler；无 once_scope |
| 伤害完成 | `raw_damage` 专用过滤 → condition → RollGate；preview 改为概率估算 | cooldown check → raw-only 过滤 → condition → RollGate（preview 为概率）→ 非 preview 时 commit |
| 授予技能使用后 | 只检查 condition，无 gate、无 outcome | cooldown check → condition → 非 preview 时 commit → handler；无 gate、无 once_scope |
| 击杀 | condition → RollGate（forced 0） | cooldown check → condition → RollGate → commit → handler |
| fatal success | 由 intercept 仲裁 | 无 condition、gate、cooldown 或 once_scope |

reaction 上的其余字段归属如下：`radius` 与 `target_team_filter` 只由进入半径 adapter 读取；`projected_effect_categories` 由 `BattleEquipmentAttackModifierResolver` 的 query 侧读取；`requires_player_confirmation` 在 V1 由 validator 拒绝，没有运行时消费者。阶段合同需按实际 lane 登记这四项，不能把它们算作通用 runner 的 gate。

当前有两处与“executor 自行消费”约定不一致，阶段 0a 以 B† 记录现状，不当作目标行为：

- `apply_edge_feature` 配置 `cooldown_tu > 0` 时，外层在调用 executor 前已在同一 TU commit 了 cooldown，executor 的第二次 check 必然失败，地形边永远不会放置。
- `add_damage_dice` 走提交路径时（`ApplyDamageDiceActions=true`，例如进入半径 context），外层跳过 once_scope，`ResolveAddDamageDiceAction` 也不消费，结果 `once_scope=turn` 不生效。

生产内容目前不触发这两种组合：`void.boundary_cut` 只用 once_scope 不用 cooldown，带 once_scope 的附伤都走伤害 query lane。修复属于阶段 2 的独立修正批，需配旧实现失败的反例；不能借共享 runner 的重排顺带改变，也不能让共享 runner 统一这两处的顺序。（2026-10-18 已按此修正，见“阶段 2 实施记录”。）

handler 拿到的是明确的 ability owner、event target、来源 binding/instance、事件事实与所需窄接口；不得把来源/目标重新猜一遍。区分能力拥有者和原始伤害攻击者，避免受击/fatal 上下文反转。每种 payload 保留强类型处理入口；统一入口可用 typed adapter，不用 `Dictionary<string, object>` 或运行时反射。

本次设计不新建 event bus，不将同步嵌套反应排队异步化，不在 handler 内创建新 batch。after-hit、on-kill 等既有专属结果继续通过 typed adapter 输出；不为了统一返回类型而丢掉 Roll 记录、loot、召唤、状态、技能结果或事件顺序。

preview 至少区分“确定投影到独立分支”“只返回条件概率摘要”“不支持”。不能使用仅有 `IsPreview` 的统一 dry-run 来推断所有能力，也不能在没有结果 fact 时编造 `hp_damage`。现有 unsupported reason、递归深度和 branch-local usage 语义保留。

候选与读取时点固定如下：

1. 每次入口枚举 active bindings 时，沿用现有收集和排序方法；捕获的是候选 binding/来源集合，不是整场状态深拷贝。
2. 保留“全部 reaction 的最小 priority → BindingId ordinal → binding 内 authored reaction/action 顺序”；不按当前匹配 reaction 重排，也不新增并列项排序规则。
3. 当前候选执行中发生装备破坏、投影刷新或状态移除，不逐 action 重新收集来源或取消已经选中的动作。下一次嵌套/后续事件按原入口重新收集。
4. condition 的实时 fact 仍在原位置重新读取，因此候选集合固定不意味着 HP、状态、装备等值固定。来源是否合法在原 owner 的既有检查点处理，不新增统一的逐动作检查。

结果与 batch 继续同步提交。不得先缓存所有 handler 结果、最后统一写 batch；`ReserveActionPresentation`、aggregation、participant capture、`FollowUps` 的父子关系和顺序属于验收合同。on-kill 沿用调用者 batch，保留 `BattleRuntimeLootResolver` 在触发 reaction 之前登记死亡目标已处理的顺序，嵌套击杀不得重复结算战利品。异常、reaction boundary 和 preview teardown 仍由既有 owner 结束。

AttackCheck/TurnEnd 试点的返回值由 phase adapter 按各入口基线保留。其中 TurnEnd 的 `modify_ability_state` 即使无实际改动也报告 `changed=true`，`consume_status_stacks` 仅在实际影响单位时报告 changed，不统一改成由通用 mutation 结果决定。AttackCheck 的返回值与 gate 顺序在阶段 0 逐项固定；TurnEnd 的 caller batch 以及相对厄运、AI turn cleanup、正常状态消耗的位置不移动。

随机值归属固定为以下合同；共享 runner 只委托现有入口，不新建 RNG 框架：

| 使用位置 | 当前入口/优先级 | 迁移约束 |
|---|---|---|
| 命中类 reaction/action gate | 同一个 context `ForcedRollValue > 0` → 通用 forced-gate 测试队列 → `RollDiceExpression` | 显式值可被多个 gate 重用，不变成一次性队列项 |
| AttackCheck、TurnEnd、OnKill、FinalizedDamage 正式 gate | `RollGatePasses(..., forcedRollValue: 0)` | 通用 gate 队列优先于真实随机；FinalizedDamage preview 仍走概率估算 |
| outcome table | `ResolveRollGateValue(0, table.Roll)` | 在第一个动作前抽取；不继承 context 显式 forced 值 |
| fatal intercept gate | `ResolveRollGateValue(0, intercept.RollGate.Roll)` | 仍由 intercept 仲裁控制尝试顺序和 usage |
| fatal recovery dice | 专用 fatal-recovery 队列 → `RollDiceExpression` | 百分比恢复不取骰；success action 不额外取 gate |
| 地形动作能力检定 | 专用 ability-check 队列 → `TrueRandomSeedService.RandiRange(1, 20)` | 不与通用 gate/recovery 队列合并 |
| canonical hit/save/damage | 既有 canonical resolver 的入口 | runner 不抢先取样或转移这些队列的所有权 |
| preview/概率摘要 | 当前确定投影、概率估算或 unsupported 路径 | 不消费上述正式 RNG 或测试 forced 队列 |

当前 `RngStream` 没有选择独立随机源的行为，本期只维持已有词汇及配置校验，不赋予其新随机流语义。复用 `TrueRandomSeedService.ConfigureDeterministicForTests` 和现有专用队列做顺序断言，测试结束恢复全局 seam。

### 共享 fact 语义，保持上下文边界

在 `battle/rules` 放置 `EquipmentAbilityConditionRules` 和逐步收敛的 fact 计算。共享条件树算法接收 typed leaf evaluator，分别处理 `compare_fact`、`has_status`、`has_equipment_tag`；不能只提供 fact adapter 后让 rules 再寻找 item catalog 或 runtime。两侧 adapter 获取所需依赖，overlay 只提交其合法的叶子类型。

不要把现有 `EquipmentAbilityFactContext` 原样搬入 core：它还持有 `BattleState`。新建不依赖 runtime 的 `battle/core/EquipmentAbilityEventFacts`，只承载事件捕获值；需要逃逸的集合明确复制并冻结。战场、状态、mark、召唤等实时读取经 adapter 的窄查询接口提供，不能让 rules 引用主 service。

分两步推进：

1. **行为等价提取。** 只共享已解析 typed value 的纯比较、条件组遍历和已证明等价的算术。adapter 先检查求值域、解析 query/subject、按当前时点读取；旧 bool 结果可提升为 Pass/Fail，但此阶段不启用新的 Unavailable 传播。不能因共享 `contains` 而让 availability 获得原来不支持的任意集合查询。HP helper 只接收 adapter 已决定的 current/effective-max 值。七项 fact 的获取分支暂时保留，尤其不能提前统一状态来源、召唤半径或 state-key/storage/aggregation。
2. **明确语义修复。** 阶段 3 才启用下述三态、状态来源、召唤参数规则。每项列出旧值、新值及受影响生产 binding，在独立修复批中配旧实现失败的反例。availability 的 fact/subject/参数支持也在这一批收紧，拒绝运行时必失败的组合。

条件组抽取保留“先 conditions、后 child groups”、不短路、最后 negate；空组（包括空 `any`）当前先得到 true，再应用 negate。阶段 1 暂保留未知非空 mode 的现有差异：reaction 失败，availability 按 all 处理；阶段 3 统一拒绝未知 mode，并保留对应反例。覆盖 `""`、all、any、未知值、空组、空且 negate 六类，不能按普通集合直觉改变空 any 的结果。

阶段 3 的条件结果拟为 `Pass / Fail / Unavailable(reason, queryPath)`。已成功读取的 0、空集合或确认没有装备属于正常值，不能自动归为 Unavailable；缺必要属性、战场、catalog、主体或锚点才是不可读取。compare 任一必要操作数不可读取时返回 Unavailable，`has_status`/`has_equipment_tag` 的依赖缺失也遵守同一规则。

| 聚合 | 全部子结果确定 | 含 Unavailable |
|---|---|---|
| all | 任一 Fail 则 Fail，否则 Pass | 有确定 Fail 则 Fail，否则 Unavailable |
| any（非空） | 任一 Pass 则 Pass，否则 Fail | 有确定 Pass 则 Pass，否则 Unavailable |
| negate | Pass ↔ Fail | Unavailable 保持不变 |
| 空组/未配置组 | 保留当前 Pass；空组再应用 negate | 没有子项，不产生 Unavailable |

即使结果已经可确定，也完整求值剩余叶子和子组，保持读取顺序。诊断按 authored 顺序保留；聚合结果仍为 Unavailable 时以首个不可读取项提供主原因，避免不稳定错误选择。只允许 Pass 触发动作或启用能力；Fail 和 Unavailable 都阻止执行，但内部保留不同状态及原因。granted availability 的外部 disabled reason 继续使用现有 `equipment_skill_availability_blocked`，typed 求值结果用于诊断和测试，不改变 HUD/text 的现有字段及玩家文案。阶段 3 完成后，所有 availability 调用表面应使用同一结果映射；selection 依赖缺失已在阶段 0b 单独修复。

七项交集的共同目标规则：

| fact | 阶段 3 的共同计算合同 |
|---|---|
| `battle_environment_tag` | 从显式战场环境读取；没有战场为 Unavailable，存在战场但没有 tag 为成功的空集合 |
| `current_tu` | 显式事件 TU 优先，否则显式注入的战场 TU；不可从 detached preview 回查 live runtime |
| `hp_percent_bp` | current HP 与有效 max HP 的同一公式；缺属性统一为 Unavailable。阶段 1 仍保留 reaction 缺属性按 maxHp=1 继续算、availability 失败的差异。保留当前 clamp、max 下界及 int 算术；溢出加宽另列修复 |
| `equipment_ability_state` | 一个 typed state 查询 owner；保持绑定/来源 instance、state key、storage、aggregation 的既有含义，不能仅按 key 合并来源 |
| `status_stacks` | 对合法主体上的目标状态读取；主体存在但无状态为成功的 0，主体缺失为 Unavailable |
| `source_status_total_stacks` | 状态有 contribution 明细时按查询来源求和；无明细时仅在 `source_unit_id` 匹配时计入 `stacks`。不同时累加两者 |
| `summoned_unit_count` | 复用同一召唤匹配/计数 owner，保留存活、来源单位、装备 instance、binding/state key 过滤；半径规则如下 |

无 contribution 的状态仍由 `BattleDamageResolver.Effects` 的正式路径创建，以上单来源分支是当前模型语义，不是新增旧数据兼容。必须覆盖多来源明细、无明细的单来源、聚合 source id 为空但明细存在三种情况。

召唤 query 在内容边界验证，并在 typed 投影中形成 `SummonedUnitCountParameters`（owner、binding/state key、可选 radius/anchor）。保持现有 JSON 字段：`IntLiteral <= 0` 表示无半径过滤；`IntLiteral > 0` 时将 `ValueKind` 解释为 anchor subject，必须属于该求值域可解析的主体集合。配置缺失/非法 anchor 在发布前失败；合法 anchor 在实际场景不存在时为 Unavailable，不能退成全场计数。无半径查询不新增 anchor 要求，现有 Ravenplume 的 0 半径配置保持全场计数。typed 参数不保存 BattleUnit 引用，anchor 在每次求值时解析；不引入新 JSON 字段或 schema 兼容迁移。

七项交集各有一个实际计算 owner，是语义修复完成后的目标，不是阶段 1 的承诺。完成某项收敛后，adapter 只负责把已支持上下文映射到该 owner，不再各自实现计数和公式。事件 fact（如本次 `hp_damage`）从事件捕获值读取，单位当前状态 fact 每次求值重新读取。不得在一轮 reaction 开始时缓存所有 fact，否则前一个 action 改 HP/层数后，后一个 action 会看到旧值。

阶段 3 先逐项统一七项交集，再按需要迁移其他事实。availability 不需要获得 kill provenance 等完整战斗事件能力。`self/holder` 不在当前 JSON vocabulary，不能因为旧 runtime 分支识别它们就新增内容别名。当前 scripts/tests/生产 JSON 检索未发现此类 query 构造；若实施时发现程序化调用者，应在合同收紧时迁到合法 subject，不预设存在兼容需求。两个 runtime-only fact 以 `WireAuthorable=false` 保留在内部 typed 合同，不能因生成 enum 而自动开放 JSON。

手动选择与 HUD 单独修复：在 `IGameRuntimeBattleSelectionPort` 增加只读 item-definition 查询，由现有 runtime/session 内容 owner 提供，并传给三处 availability service 构造。`SelectBattleSkillSlotTyped` 拒绝禁用 entry；`SyncSelectedBattleSkillState` 在 entry 变为不可选时清除旧选择；HUD 将 entry 的可用性合并到 slot，保留普通成本/cooldown 的禁用行为。若两者都阻止，沿用普通 slot 原因优先；普通检查允许时才以 entry 原因禁用。不以空表替代正式依赖，也不在 evaluator 中定位 ContentSnapshot。真实 selection 路径覆盖主手占用/空闲、重甲/非重甲、仅 availability 条件阻止及选择后失效，与 HUD/preview/commit/AI 对照，再以修复后的结果作为阶段 1 的等价基线。

### 减少内容登记，保留三层数据类型

采用一个装备能力专用的 Python 标准库生成器、一个提交入库的 JSON manifest，以及提交入库的 generated C#。不建设全项目生成框架，不使用 Roslyn Source Generator，不在普通 build 中自动改写源码。以下路径和接线已于 2026-10-20 按本节落地，实施中的补充约束与偏差见上文“阶段 4 实施记录”。

| 位置 | 职责 |
|---|---|
| `tools/equipment_ability_contract_codegen/equipment_ability_contract.json` | 构建期唯一登记源，显式 schema 版本、稳定顺序与支持合同 |
| `tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py` | `--write` 生成；`--check` 只比较，不加载 runtime 类型或 Godot |
| `tools/equipment_ability_contract_codegen/EquipmentAbilityContractCodegen.targets` | 两个项目共用的编译前只读检查 |
| `tests/tooling/test_equipment_ability_contract_codegen.py` | 生成器确定性、非法清单、遗漏/过期生成文件和 nullability 展开测试 |
| `scripts/systems/content/equipment_abilities/generated/` | 纯 CLR 合同、catalog、双向 mapper 分派、JsonSerializable 和 nullability 路径 |
| `scripts/player/progression/equipment_abilities/generated/` | handler spec、Definition projector 与业务 payload validator 分派 |

manifest 保存 action 的 wire id、显式 order、三个类型符号名、命名转换/validator 入口、容器/lane/阶段/模式及门禁能力；保存 fact 的值类型、求值域、use-site、主体、参数、不可读取策略与 `WireAuthorable`。另保存 condition-domain 合同、各 availability 调用表面的域映射以及 nullable 路径规则。它不包含 runtime delegate、resolver 实例、外部 catalog 内容或任意可执行代码。stage 4 完成时删除对应手写登记，不能让 manifest 与旧表并行维护。

先生成六类登记/分派骨架：content catalog、progression handler spec、DTO→ImportModel、ImportModel→DTO、ImportModel→Definition、ImportModel→validator；另生成 `JsonSerializable` 登记、typed 支持合同和 nullability 表。生成方法只路由到有名字的手写转换/业务 validator，必要时将现有类拆为 partial；不生成业务算法。三个 payload 类型声明、字段转换函数、业务 validator 和 runtime handler 初期仍显式手写。这样 kind 的注册真相源只有一个，不再靠手动补齐六处分派；这不意味着新增 action 只需写一行配置。

固定生成文件为 content 下的 `EquipmentAbilitySupportContract.Generated.cs`、`EquipmentAbilityPayloadKindCatalog.Generated.cs`、`EquipmentAbilityImportGraphMapper.Generated.cs`、`EquipmentAbilityJsonSerializerContext.Generated.cs`、`EquipmentAbilityNullabilityPaths.Generated.cs`，以及 progression 下的 `EquipmentAbilityBuiltInHandlerSpecs.Generated.cs`、`EquipmentAbilityDefinitionProjection.Generated.cs`、`EquipmentAbilityBindingValidator.Generated.cs`。符号迁移时确保同一方法/属性只有一个定义；旧手写业务主体保留，旧路由删除。enum/wire 映射包含在纯 CLR support contract 中，其 runtime 可见类型按上文 P1 规则登记 override。生成的 partial 文件必须与其手写部分落在同一层：progression 下 `*Definition*` 文件属 `content_definition`，其余属 `content_authoring`。跨层 partial 会触发 `MAGICARCH002`。

清单仅作为生成器输入，不作为运行时或离线 CLI 的 catalog。三个类型的符号名只在构建期使用，生成后是各层直接引用具体类型的 C# 源码，不在运行时按字符串找类型、反射构造或调用 validator。

字段级手工同构映射作为后一小批处理（2026-10-20 已实施，见“阶段 4 后一小批实施记录”）：从已有 DTO 字段及显式转换声明生成纯拷贝部分；`StringName` 转换、只读集合深复制、默认值/缺失值与嵌套投影必须有命名转换规则，业务 validator 和 runtime handler 不生成。无法证明等价的字段保留手写转换，不以反射映射回避问题。

生成源码提交入库，可在干净 checkout 检查和编译。输出固定为 UTF-8 无 BOM、LF；头部记录 manifest schema 版本、manifest SHA-256、生成器版本，不写时间戳或机器路径。使用显式 order 保持 catalog/schema 分支顺序，nullability 集合去重后稳定排序。`--write` 先验证完整清单并渲染全部结果，再原子替换单文件；只允许删除两个固定 generated 目录内、带本生成器受管头且已不在输出清单中的旧文件。遇到其他多余文件报错并保留，不覆写或删除人工文件。`--check` 不写文件，缺失、内容不同或受管目录存在多余生成文件时退出 1，清单/工具输入错误退出 2。所有写入/删除前校验解析后的路径仍在固定输出目录内。

为隔离生成器测试，提供显式 `--repo-root <path>`；所有失败注入与 `--write` 测试使用测试拥有的临时根。输出目录固定相对此根解析并进行包含性检查，不允许清单任意选择写入位置。正式 MSBuild targets 始终传入自身解析出的真实仓库根，只执行 `--check`。单文件替换原子性不等于跨文件事务；发生 I/O 失败后必须报错，后续 check 必须识别任何尚未完成的一致性修复。

输出树内的未受管文件属于漂移，check/write 均退出 1 且不修改文件；清单或工具输入无效才退出 2。生成完整性测试直接读取 manifest 声明与产物比较，另用测试专属小清单和固定预期输出验证生成算法，避免同一项从全部生成文件同时遗漏却通过互相比对。

保持 JSON wire 格式、schema 形状、错误路径与 immutable Definition 的隔离。schema 仍由既有 exporter 从正式 DTO/catalog 生成，不引入第二套 schema 生成器。阶段 4 以阶段 3 结束后的 schema/诊断作为字节基线，不把阶段 3 的有意语义拒绝与生成器造成的格式漂移混为一谈。本方案不修改存档字段、不新增兼容迁移。

生成器不改变 wire kind、字段名、必填/拒绝未知字段、schema `oneOf` 分支和错误 JSON pointer。骰子表达式、召唤的技能/武器/认知、AC component、嵌套地形接触以及只读集合深复制使用显式转换；状态声明收集、source-bound 状态、state-access 合同、fatal 专用允许集合和 effect-category 复核继续由语义 owner 处理，不能从类型名自动推导。

### nullability、离线校验与构建接线

nullable 规则必须显式登记，不能从 C# `?`、反射或 DTO 复用关系自动推出。manifest 描述四类数据：

1. 容器 prefix：reaction actions、outcome entries actions、fatal success actions、world effect actions。
2. wrapper 字段：例如 `condition_group`、`roll_gate` 的 nullable 许可。
3. payload 相对路径：例如 `payload/dice/terms/*/count_bonus_fact`；每条规则显式指定适用容器。
4. action 之外的完整路径：例如 recovery dice、granted availability、ranged modifier dice、movement trail dice。

生成器展开为与现有 `ContentJsonNullabilityPolicy` 同格式的精确路径，`*` 只用于规定的数组位置，不引入无限 payload 通配。manifest 给 nullable shape 命名，生成器拒绝未知 shape/container/action 引用、空/非法路径和重复规则；它不解析 C# 源码，也不声称能证明字符串路径对应真实 DTO 属性。DTO 符号由生成 C# 编译检查，字段路径由显式 null fixture 和正式 schema 字节对照检查。wrapper/direct-path 规则独立于 action-kind 规则校验，避免漏掉容器自身字段。模板合并发生在判别 payload 前，现有表按路径匹配、不能识别 kind；继续由之后的严格 DTO 分支拒绝错误字段，不在本期改造为 kind-aware merger。

阶段 4 原样保留阶段 3 后已有 null 路径集合。world effect 等容器不得因共享 DTO 自动获得 reaction 的 null 许可，也不能因为语义上禁止非空而擅自删除已有 wire 形状许可；其不可执行性由阶段 3 的语义 validator 拒绝。测试同时覆盖缺失、显式 null、默认空对象、未声明路径的 `null_not_allowed`，以及正确 kind/错误 kind 的 payload，保持形状与语义校验分层。

纯 CLR `EquipmentAbilityPureContractValidator`（拟新增，位于 `scripts/systems/content/equipment_abilities/`）在阶段 3 接入 `EquipmentAbilityContentJsonAuthoringDomain` 的 domain-local validation，负责 action 容器/lane/阶段、condition 域、fact use-site/type/subject/参数及不支持门禁的拒绝。离线 CLI/JSON import 通过该边界调用；`EquipmentAbilityContentRegistry.Rebuild(packs, context)` 也必须在投影前调用同一 validator，覆盖装备闭包生成等直接提供 ImportModel、绕过 JSON descriptor 的入口。`RebuildFromJson` 导入失败即停止，成功时再次执行纯检查可以接受，不重复产生失败诊断。registry 随后叠加完整外部 catalog membership 和 Definition 图校验，不复制一份支持矩阵。只编译 CLI、只运行 vocabulary validator 或只得到 schema PASS，都不算此项完成。

纯 validator 返回结构化 rule/path 诊断并接受调用入口前缀；JSON/CLI 使用 `/entries/<index>`，直接 ImportModel 使用 `/packs/<index>`。回归比较相同 rule 和相对路径。registry 现有字符串 Errors 可以继续由该结果格式化，测试不解析错误文案来假装已经有结构化接口；发布失败和上次成功 snapshot 保留另行验证。

未知 mode/fact 等既有闭集错误复用 `equipment_ability.vocabulary.*` 常量和字段路径，不新增同义 contract 错误码；新增 domain/container/use-site 规则才使用新的合同诊断。runtime-only fact 的内部 typed Definition fixture 不是合法内容 ImportModel，不因保留内部支持而允许 JSON/直接内容重建发布。

具体项目接线：

- `magic.csproj` 已默认包含 `scripts/**/*.cs`，不重复添加 generated 的 Compile Include；导入共享 targets。
- `Magic.ContentJsonValidation.Cli.csproj` 将装备能力 content 目录的逐文件条目替换为 `../../scripts/systems/content/equipment_abilities/**/*.cs` 的单一包含项；保持该目录纯 CLR，progression 下 Definition/projector/spec 的生成文件不进入 CLI。原有显式链接的纯 CLR closed vocabulary 在迁移到生成合同前保留，迁移后移除重复登记。
- 同时核对现有 Charge/Ranged/Environmental 等纯 CLR 分拆已进入 CLI；当前清单存在漏列风险，本次未运行 CLI，不能宣称当前构建成功或失败。之后 CLI 构建本身作为禁止该 content 目录引用 Godot、StringName、runtime Definition 的约束。
- 两个项目导入同一个 `EquipmentAbilityContractCodegen.targets`；在 `BeforeTargets="CoreCompile"` 执行 `python .../generate_equipment_ability_contract.py --check`，工作目录固定为由 targets 路径解析的仓库根。仅 `DesignTimeBuild=true` 跳过，不设置普通 build 的默认跳过开关，也不按时间戳跳过一致性检查。
- Python 可执行路径用单独 MSBuild 属性配置、默认 `python`；路径含空格时正确引用。正式 build 因此新增 Python 依赖，应写入工具说明。当前回归/CI 已使用 Python，但不能假定每个只装 .NET 的环境都满足要求。

`.github/workflows/ci.yml` 拟新增 `content-contracts` job，在 .NET/Python 准备后执行生成检查、生成器测试、CLI build 和 CLI 正/负例；`regressions` 依赖该 job。当前 `test_run_*suite.py` 模式不覆盖 CLI/codegen 测试，必须分别显式发现，不能只新增文件。最终汇总 job 仍必须拒绝任一前置失败。建议的检查入口如下，均为实施后命令：

```powershell
python tools/equipment_ability_contract_codegen/generate_equipment_ability_contract.py --check
python -m unittest discover -s tests/tooling -p 'test_equipment_ability_contract_codegen.py'
dotnet build tools/content_json_validation/Magic.ContentJsonValidation.Cli.csproj
python -m unittest discover -s tests/tooling -p 'test_content_json_validation_cli.py'
dotnet build magic.csproj
```

CLI 测试实际调用现有 `--domain equipment_abilities --input <fixture> --format json`：合法输入退出 0；语义负例退出 1 并验证稳定 rule id、精确 JSON pointer；工具/输入边界错误仍退出 2，协议保持 `magic.content_json.validation/v1`。测试 fixture 放在现有测试源布局，临时文件写入测试拥有的临时目录。随后通过既有 Godot schema exporter/regression 验证正式 schema 字节一致，并检查 catalog/mapper/projector/validator/handler registration 对声明的双射。离线成功仅证明形状及域内合同，不代替外部引用、实际执行或 preview 验收。

## 实施顺序与验收

| 阶段 | 主要改动 | 完成条件 |
|---|---|---|
| 0a 固定事实与合同 | 新增聚焦 fact/动作顺序回归，包括逐链门禁序列（once_scope 消费点、cooldown check/commit 时点）；扫描生产及 schema 允许的 action/condition 容器、嵌套 query；形成全部 kind 读取点清单 | 既有支持行为先在原实现通过；已知无消费者/错误门禁及两处 executor 约定不一致另存 B† 反例，不能写成目标行为 |
| 0b 独立修复可用性消费 | 为 selection port 与三处 availability 构造注入 item definitions；选择/同步/HUD 消费 entry 可用性 | 凤凰主手、月蚀重甲及仅 availability 条件的正/负例与 HUD/preview/commit/AI 一致；选择后失效会清除，普通成本/cooldown 禁用不回退；该修复单独成批 |
| 1 fact 等价提取 | rules 共享条件遍历和纯比较/算术，core 事件捕获值，两侧保留 fact 获取 adapter | 七项交集的已支持输入、缺失输入、主体与读取时点和基线一致；不提前统一不同计数算法；无 rules→runtime 依赖 |
| 2 动作分派收敛 | 先用 AttackCheck/TurnEnd 验证 runner，再迁击杀及命中/授予技能/伤害完成；fatal/mark 到期保留专用 adapter，只有基线证明等价才共享其内部部分 | 候选/排序、返回值、状态清理时点、RNG、嵌套 batch/表现/loot、防重及 preview 均与阶段 0b 后基线一致 |
| 3a 发布合同收紧 | 离线、JSON import 与直接 ImportModel rebuild 共用 action×容器×lane、condition 域、fact use-site/type/subject/参数校验 | overlay 不支持叶子、非空 world effects、fatal condition/gate、不支持的 outcome/gate、嵌套错误类型分别以稳定 rule id/pointer 拒绝；直接 rebuild 负例同样失败；现有生产内容仍全部合法 |
| 3b fact 语义修复 | 启用三态传播，逐项统一七项交集的计算 owner；按明确规则处理 source contribution、radius/anchor 和必要依赖 | 每项行为变化有独立旧实现失败用例和消费者对照；live fact 不缓存，缺失不同于 0；不自动扩大支持集合 |
| 4 内容登记生成 | 单清单生成登记/分派、JsonSerializable 与 nullability；后一小批才处理机械字段拷贝 | 强制生成检查、双项目 build、真实 CLI 正/负例、正式 schema 字节比较、JSON roundtrip、Definition 深复制及 registration 双射全部通过 |

阶段 0 即建立支持矩阵，阶段 3 才收紧此前能加载却无消费者的非法组合。阶段 1/2 的 invalid-content 基线仅用于证明重构没有偷偷改变旧分支，阶段 3 用发布拒绝断言取代其有效内容预期，不建立长期兼容通道。当前已合法且能执行的内容不得因矩阵漏项而失效。特别是 query-only kind 必须映射到其真实 query lane，不能按主 service 的分支清单误报 unsupported。

阶段 0–3 由一个显式 typed 合同表拥有声明，validator/runtime 覆盖测试共用；阶段 4 将该表机械迁入 manifest 并由生成表替代，删除旧手写登记，不长期保留两份需要同步的真相源。语义修复批不能与该机械生成批混合。

新增回归至少验证这些可观察行为，而不是只断言 registry 条目数量：

- 同一 reaction 中先修改 HP/状态/能力状态，后续 condition 读取新值；交换 action 顺序产生对应不同结果。
- 逐链门禁序列：命中链 condition 或 gate 失败仍消耗 once_scope；附伤 query lane 中 condition 或 gate 失败不消耗；任何链在 condition/gate 失败时都不 commit cooldown；cooldown 到期前同一 action 被拒、到期后放行；preview 与授予技能 preview 不写 cooldown。
- 不匹配当前事件的低 priority reaction 仍影响 binding 排序；执行中来源移除后当前候选按既有规则完成，下一次事件重新收集。
- reaction gate、outcome 抽样、action gate、嵌套伤害的调用顺序和取样次数；显式 forced 值与测试队列同时存在时检查复用和剩余项；preview 不消费 forced-roll 队列或正式 RNG。
- AttackCheck/TurnEnd 的直接 actions 与 outcome 区别、reaction/action gate、no-op 状态修改的 changed=true、空状态消费的 false、caller batch 和相对状态清理时序。
- after-hit/on-kill/finalized/granted/fatal 各阶段输出的 HP、状态来源、usage、changed unit/coord、日志及详细结果；source 与 target 相同/相反身份的情况；`ActionPresentations`、`FollowUps`、participant checkpoints 的结构/顺序，嵌套击杀一次结算和异常清理。
- 概率型预览不能写真实状态，也不能把 conditional 动作标成 guaranteed；fatal 多段、豁免分支、重复查询保持账本与递归边界。
- 七项 fact 的 subject、缺失属性/战场/catalog/anchor 与成功读取 0 的区别；嵌套 all/any/negate、无 contribution/多来源/聚合空 source、召唤范围、事件 TU。对两个 evaluator 做同输入对照，并验证仍被禁止的域/类型没有自动开放。
- 错误 kind/payload、合法 kind 但不支持的容器/lane/trigger/timing、overlay 其他叶子、availability 不支持的 fact/subject、fatal condition/gate、普通 world effects 非空，以及 count bonus 中的 string/set fact，均在发布前失败。
- 离线 CLI 真实运行正例和负例：负例非零退出、稳定 rule id 与精确 JSON pointer；与进程内 JSON 导入及直接 ImportModel rebuild 对同一纯 CLR 约束作一致裁决。外部 catalog membership 仍单独测试。
- DTO↔ImportModel roundtrip 和 Definition 投影保持字段值、列表顺序、缺失/显式 null/默认实例区别与深复制；遍历所有相关容器，错误诊断保留对应字段路径。

可复用的现有回归入口：

- `tests/runtime/validation/run_equipment_ability_json_content_regression.cs`
- `tests/progression/schema/run_equipment_ability_content_registry_regression.cs`
- `tests/runtime/validation/run_content_json_offline_validation_regression.cs`
- `tests/runtime/validation/run_content_json_schema_export_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_attack_hit_reaction_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_conditional_mitigation_tier_regression.cs`
- `tests/battle_runtime/runtime/run_executioner_axe_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_threadweaver_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_void_axe_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_blood_knight_set_regression.cs`

审查后补充的现有入口及需补断言：

| 现有 runner（均为 `tests/` 下相对路径） | 对应基线/新增断言 |
|---|---|
| `battle_runtime/runtime/run_smiths_regret_weapon_ability_regression.cs`、`run_eternity_edge_weapon_ability_regression.cs` | AttackCheck/TurnEnd 试点、no-op 返回值、门禁与 caller 时序 |
| `battle_runtime/runtime/run_phoenix_rebirth_single_item_behavior_regression.cs`、`run_lunareclipse_weapon_ability_regression.cs` | HP/状态/装备限制；补真实 selection port 调用，不能只直接构造完整依赖的 service |
| `battle_runtime/runtime/run_starfell_stardust_weapon_ability_regression.cs` | 状态来源三种模型、多来源合计，reaction/availability 对照 |
| `battle_runtime/runtime/run_ravenplume_weapon_ability_regression.cs` | 现有全场计数、正半径/合法 anchor、缺失 anchor，不混淆 0 与 Unavailable |
| `battle_runtime/runtime/run_equipment_weapon_profile_overlay_regression.cs` | 受支持叶子正例；其他叶子发布拒绝 |
| `battle_runtime/presentation/run_battle_action_participant_playback_regression.cs` | 父子表现、FollowUps、participant checkpoints 的真实 batch 结构 |

通用三态/阶段排序的组合用例可分别新增到 `tests/battle_runtime/runtime/run_equipment_ability_fact_contract_regression.cs`、`tests/battle_runtime/runtime/run_equipment_ability_dispatch_contract_regression.cs`（拟新增），只补现有 runner 无法表达的缺口。阶段 0 为每个验收项登记对应测试方法和反例，不以“列出 runner 名称”视为覆盖。AI 的装备授予技能入口、事件 TU、usage writeback 的相邻用例按实际受影响调用点选取，不默认扩大成 BattleSim 或完整玩家流程。

C# 修改后先 build，再串行运行对应聚焦回归。按迁移阶段选择受影响套装、授予技能与 usage writeback 回归；不把本次设计静态核查写成这些测试已经通过，也不将全量模拟、性能基准或原生视觉验收设为例行门禁。单纯减小文件行数不构成验收。

## 跨系统边界和交付范围

| 消费面 | 方案影响 |
|---|---|
| 内容构建与 snapshot | 新增支持合同校验及登记生成；保持一次校验后发布不可变内容 |
| 玩家/敌方装备投影、刷新 | 来源 identity 与原子安装不变；保留原 source validity 检查点和当前候选快照语义，不新增逐动作来源重验 |
| 手动执行与 granted availability | selection port 补 item definitions，选择/同步/HUD 消费 entry 可用性；与 preview、提交、AI 一致；提交重新验证，不能缓存 preview 的可用性 |
| preview 与 AI | 消费同一事实/可用性和现有 canonical preview；保留 mutation guard |
| turn/status expiry | 保留 TurnEnd 返回值及 cleanup 相对顺序；召唤/mark/temporal 清理继续由原 owner 执行 |
| 保存、战后写回、回滚 | 数据格式不变；确认 handler 无额外 usage 消耗或实例键变化 |
| HUD/文本/报告 | kind 统一映射回原 wire id；Fail/Unavailable 继续输出既有 blocked reason，内部诊断区分原因；表现事实父子顺序保持 |
| BattleSim typed roster | 内容/核心规则间接受影响；seed 与转移格式不改，不以数值模拟代替回归 |
| setup/dispose | runtime handler 的引用寿命绑定装备服务，解绑不留下 resolver/preview 引用 |

实施时预计新增 rules/core 合同与 runtime dispatcher/phase adapter，修改两个 fact 消费者、overlay 校验、selection port、内容 catalog/spec/validator/projector 和相关测试。kind 迁移清单包含主 service 之外的 `BattleEquipmentAttackModifierResolver`、`BattleEquipmentDirectEffectActionResolver`、`BattleEquipmentSummonResolver`、`BattleEquipmentTargetMarkResolver`、`BattleCommandPreviewBridgeService` 及直接构造 Definition 的 fixture；完成条件包括生产 runtime 不再直接以 wire 字符串比较 Definition.Kind。现有 resolver 保留为行为 owner。只有真正改变 owner 或推荐读集后才更新 `project_context_units.md`。

## 审查意见落点

| 审查项 | 本版决定与验收位置 |
|---|---|
| R1 三态传播 | 条件结果真值表、顺序、诊断与外部 reason 映射；阶段 3b |
| R2 selection 依赖 | port 注入、选择/同步/HUD 消费可用性与真实调用路径对照；阶段 0b 独立修复 |
| R3 overlay/leaf/consumer | 求值域与调用表面分离、typed leaf evaluator、overlay 支持限制；阶段 1/3a |
| R4 action 容器 | 容器/lane 矩阵，普通非空 world effects 拒绝；阶段 3a |
| R5 fatal condition/gate | 等价阶段保留专用 policy，收紧阶段拒绝不支持字段；阶段 0a/2/3a |
| R6 fact 使用位置 | CompareOperand/HealAmount/DiceCountBonus 与嵌套遍历；阶段 3a |
| R7 nullability | 生成清单包含字段与容器路径，缺失/null/默认实例对照；阶段 4 |
| R8 生成器/CLI | 具体接线、强制 check、双项目编译与真实离线负例；阶段 3a/4 |
| R9 排序/候选快照 | 保留原收集与排序、实时 fact 重读、来源变化用例；阶段 0a/2 |
| R10 状态/召唤语义 | 来源三种模型、typed radius/anchor 和不可读取结果；阶段 3b |
| 五组验收补充 | 表现/重入、RNG 归属、外部 kind 消费者、相邻 fact 回归、AttackCheck/TurnEnd 基线均纳入上文 |

“推荐设计”以下的正文定稿于审查修订版，当时仅修订提案，静态证据来自源码、内容 JSON、项目接线与测试断言审查。各阶段的实际改动、偏差与验证以文首各实施记录和测试设计的状态表为准。
