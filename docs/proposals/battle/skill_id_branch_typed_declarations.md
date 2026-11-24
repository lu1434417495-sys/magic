# 战斗共享规则中的技能 ID 特判收敛方案

> 状态：Proposal，待用户确认。基线：2026-11-11 `E:\game\magic` 当前工作树（含并行未提交改动）。
>
> 范围：`SkillPassiveResolver`、`BattleSkillMasteryService`、`BattleDamageResolver`（不屈两处）与 `BattleNineEchoFinalHammerResolver` 中按技能 ID 写死的分支。武器训练（`BattleWeaponTrainingRules` 的 sword/bow/unarmed）另案挂起，不在本文范围。
>
> 本文不改代码与内容。文中标为"既有缺陷"的条目都是代码阅读结论，实施第一步先写能在旧代码上失败的回归来确认。行号以基线工作树为准。

## 1. 结论摘要

| # | 特判 | 现状要点 | 推荐 typed 声明 | 声明类型 | 可观察行为变化 |
|---|---|---|---|---|---|
| P | `SkillPassiveResolver` 的三个被动 | 每个技能一个硬编码同步方法；金刚不坏的全部数值写在代码里，JSON 没有 combat_profile；不屈与射击专精各自只取第一条 battle_start 状态；等级上限 9/5/7 写死 | 通用"开战被动状态投影"：消费任意被动技能 `passive_effect_defs` 中 `trigger_condition = battle_start` 的状态效果，按等级窗选取、按 `SkillEffectiveMaxLevelRules` 定级、复用状态语义表的 effect→status 字段投影，并按来源层清理重建 | 已有字段，加一个新 effect 字段 `forced_move_immune` | 默认等价；连带修正一个缺陷（B1）；会激活一个休眠技能（D1） |
| L | 不屈的致死保护优先级（`BattleDamageResolver.cs:3615-3621`）与熟练度（`BattleDamageResolver.Effects.cs:948`） | 优先级靠"状态是 `death_ward` 且来源技能是 `warrior_last_stand`"兜底；熟练度的技能 ID 写死，而且来源类型被归一成 `training` 后全部被拒收 | 在 battle_start 状态效果上写 `death_prevention_priority: 100`；熟练度改成"解析器发布事实、熟练度服务路由"，技能取自状态来源，接收条件由新的 `mastery_trigger_mode = fatal_protection` 声明 | 已有字段，加一个新熟练度触发模式 | 优先级等价；熟练度从"永不增长"变为可增长（D3） |
| V | 金刚不坏受击熟练度（`BattleSkillMasteryService.cs:362-426`） | 按 `vajra_body` 状态 ID 门控、技能 ID 写死；"重击"靠技能 ID 含 `heavy` 或显示名含"重击"来识别 | 新 `mastery_trigger_mode = incoming_high_damage_roll`，按状态的来源技能路由（与现成的 `IncomingAttackDisadvantage` 写法一致）；重击识别只认 `heavy` 标签 | 新熟练度触发模式，加已有 tags | 数值等价；来源标签可能变化（D9） |
| G | 格挡受击熟练度（`BattleSkillMasteryService.cs:428-483`） | 身上有任意来源的 `guarding`，就给 `warrior_guard` 记熟练度 | 已有的 `incoming_physical_hit` 改为按状态的来源技能路由 | 已有字段，无 JSON 改动 | 其他四个技能施加的 `guarding` 不再训练格挡（D5） |
| N | 九响终槌（`BattleNineEchoFinalHammerResolver.cs`） | 整个类按 SkillId 门控；3/6/9 阈值、三种状态及时长、3 倍追加攻击全部写死 | 新 `combat_profile.target_hit_milestones`：每目标成功命中里程碑，含嵌套状态子效果与可选追加攻击；解析器按定义是否声明里程碑来门控 | 新 typed 子定义 | 默认等价；"免强制位移"是否算倒地免疫待定（D7） |

推荐顺序：P → L/V/G（共享"受击熟练度事实"改造）→ N。P 与 L 共享不屈的状态投影；L、V、G 共享熟练度服务与刷新端口改名；N 与前两批只在内容链共享文件上有交集。

## 2. 选型原则

项目里已有几种"由内容声明行为"的做法。本方案按以下顺序选用：

1. 已有 typed 字段能表达的，直接写内容。例如 `passive_reduction`、`control_save_bonus`、`death_prevention_priority`、`range_bonus`、`lock_*`、`min_skill_level` / `max_skill_level`。
2. 只缺一个字段的，在现有 DTO → import model → projector → Definition → validator 链上补这个 typed 字段（本文的 `forced_move_immune`）。
3. 某类事件的熟练度归属，用闭集 `mastery_trigger_mode` 声明。先例是 `incoming_attack_disadvantage` 与 `incoming_physical_hit`。
4. 数据形状的附加机制、且仍走标准执行链的，用 typed 子定义。先例是 `save_failure_status_outcomes` 的嵌套 `status_effect`，以及 `approach_attack`、`line_through_attack`。
5. 必须由专用代码整体接管的特殊分派，用 `runtime_behavior`（`SkillRuntimeBehaviorKind`）。整体替代 effect_defs 执行的，用 `special_resolution_profile_id` 加 manifest/profile JSON（陨星雨）。

九响终槌的基础执行完全是标准 random_chain 加 effect_defs，只有"命中计数奖励"是附加的。special profile 会接管整条执行，不适合。`runtime_behavior` 只能把门控从技能 ID 换成枚举，数值仍留在代码里，所以列为备选（D6）。

## 3. 逐项方案

### 3.1 P：开战被动状态投影（金刚不坏 / 不屈 / 射击专精）

#### 现状

入口链：`BattleUnitFactory._sync_passive_battle_statuses`（`BattleUnitFactory.cs:1433-1453`）→ `PassiveStatusOrchestrator.ApplyToUnit`（`PassiveStatusOrchestrator.cs:19`）→ `SkillPassiveResolver.ApplyToUnit`。

刷新点有四个：建单位（`BattleUnitFactory.cs:798`）、`RefreshBattleUnit`（`:370`）、`RefreshKnownSkills`（`:388`）、`RefreshEquipmentProjection`（`:489`）。其中 `RefreshKnownSkills` 在每次熟练度增量写回后由 `BattleRuntimeModule.RuntimeEffects.cs:516` 触发，所以被动状态在单场战斗内会反复重算。

| 技能 | 代码行为（`SkillPassiveResolver.cs`） | 内容声明（JSON） |
|---|---|---|
| 金刚不坏 `vajra_body`（`misc_02.json:891`） | `:51-90`：状态 `vajra_body`，power = passive_reduction = ⌊(L+1)/2⌋+1，即 L0…L10 依次为 1,2,2,3,3,4,4,5,5,6,6；L7-8 控制豁免 +1、L9-10 +2；L10 `forced_move_immune`。`:92-116` 等级经 `SkillEffectiveMaxLevelRules` 夹取，缺定义时回退 9/10 | **没有 combat_profile**，数值全部在代码里；描述没有提到控制豁免加值 |
| 不屈 `warrior_last_stand`（`warrior_08.json:263`） | `:223-313`：本场已消耗则跳过；等级上限 `is_core ? 7 : 5`；只取第一条等级窗命中的 battle_start 状态，只投影 power 与 payload；缺定义时回退 `death_ward`（power = 等级） | 已有 battle_start `death_ward` 与 on_fatal_damage 效果链 |
| 射击专精 `archer_shooting_specialization`（`archer_01.json:3015`） | `:118-195`：要求职业授予来源处于激活状态（`IsSkillPassiveActive`，`:197-221`）；取第一条 battle_start 状态（不看等级窗）的 power、range_bonus（≤0 时补 1）与 payload | 已有 battle_start 状态，power 1、range_bonus 1 |

`BuildPassiveSkillStatus`（`:315-337`）只投影 payload，不经过 `BattleStatusSemanticTable` 的 effect→status 字段投影（`BattleStatusSemanticTable.cs:658` 起的 `BuildMergedStatusEffectState`）。这就是不屈必须在伤害解析器里按技能 ID 兜底优先级的原因：即使 JSON 写了 `death_prevention_priority`，被动投影也会把它丢掉。

#### 目标声明

通用规则替换三个同步方法。`SkillPassiveResolver.ApplyToUnit` 签名不变，调用方不动。

1. 先移除本单位所有 `source_layer_id = skill_passive_status` 的状态，不再按状态 ID 擦除。先例是 `BattleTraitPassiveProjectionService` 的 `trait_passive_status` 层（`BattleTraitPassiveProjectionService.cs:7,223`）。
2. 遍历单位已学技能，要求定义存在、`skill_type = passive`、被动处于激活。把 `IsSkillPassiveActive` 提升为通用规则：没有职业授予来源即激活；职业授予的，要求该职业激活、未隐藏且 rank > 0。
3. 等级 = `clamp(skill_level, 0, SkillEffectiveMaxLevelRules.GetEffectiveMaxLevel(...))`。
4. 对每条 `trigger_condition = battle_start`、`effect_type ∈ {status, apply_status}` 且等级窗命中的被动效果：如果 `(来源技能, status_id)` 已在本场"已消耗"账本中，跳过；否则新建状态，设 `source_unit_id = 自身`、`source_skill_id` / `source_skill_level`、`stacks = 1`、`duration = -1`、`power = effect.Power`、`source_layer_id = skill_passive_status`，再调用从 `BuildMergedStatusEffectState` 抽出的同一份 effect 字段投影（`passive_reduction`、`control_save_bonus`、`range_bonus`、`death_prevention_priority`、`forced_move_immune`、豁免标签、锁定位等）与 payload 投影。整场被动每次刷新都是清空后新建，不套用 `MergeStatus` 的叠层与重复施加语义。
5. 取消"缺定义回退"。生产路径总是带定义索引。

新增 typed 字段 `forced_move_immune`（bool，只允许 status / apply_status）：DTO → import model → normalizer → canonical schema → projector → `CombatEffectDefinition.ForcedMoveImmune` → 抽出的字段投影写入 `BattleStatusEffectState.forced_move_immune`。下游 `BattleSpecialSkillResolver.BlocksEnemyForcedMove`、`BattleWindPushRules`、`BattleAirbornePullRules`、`BattlePullTowardSourceRules`、`BattlePullTowardCoordRules` 已经按状态字段读取，无需改动。

"本场已消耗"账本：用一个 battle-local typed owner（例如 `BattleUnitPassiveStatusConsumptionState`，键为来源技能加状态 ID）替代 `BattleUnitState.death_ward_consumed_this_battle`（`BattleUnitState.cs:271`）。由 `TriggerLastStand` 在消耗触发状态时写入；克隆（`BattleUnitState.cs:2067`）与 AI mutation snapshot（`BattleAiMutationSnapshots.cs:1064,1386`）同步替换。它和现字段一样不进存档。

内容改动（金刚不坏新增 combat_profile；不屈补优先级；射击专精不动）：

```jsonc
// misc_02.json vajra_body：新增
"combat_profile": {
  "skill_id": "vajra_body",
  "target_team_filter": "self",
  "target_selection_mode": "self",
  "range_value": 0,
  "ap_cost": 0,
  "mastery_trigger_mode": "incoming_high_damage_roll",   // 见 3.3
  "passive_effect_defs": [
    { "effect_type": "status", "trigger_condition": "battle_start", "status_id": "vajra_body", "payload": {},
      "max_skill_level": 0, "power": 1, "passive_reduction": 1 },
    { /* 同上 */ "min_skill_level": 1, "max_skill_level": 2, "power": 2, "passive_reduction": 2 },
    { /* 同上 */ "min_skill_level": 3, "max_skill_level": 4, "power": 3, "passive_reduction": 3 },
    { /* 同上 */ "min_skill_level": 5, "max_skill_level": 6, "power": 4, "passive_reduction": 4 },
    { /* 同上 */ "min_skill_level": 7, "max_skill_level": 8, "power": 5, "passive_reduction": 5, "control_save_bonus": 1 },
    { /* 同上 */ "min_skill_level": 9, "max_skill_level": 9, "power": 6, "passive_reduction": 6, "control_save_bonus": 2 },
    { /* 同上 */ "min_skill_level": 10, "power": 6, "passive_reduction": 6, "control_save_bonus": 2, "forced_move_immune": true }
  ]
}

// warrior_08.json warrior_last_stand：battle_start 的 death_ward 效果补一项
"death_prevention_priority": 100   // = BattleDeathResolutionRules.NormalFatalPriority
```

金刚不坏逐级取值与现公式逐一对齐，用回归锁定。

校验（`SkillDefinitionCombatProfileValidator`）新增四条：

- battle_start 效果只能出现在 `skill_type = passive` 的技能上，且只能是 status / apply_status 并带 `status_id`。
- 同一技能内，相同 `status_id` 的 battle_start 效果等级窗不得重叠。
- battle_start 效果不得带 `duration_tu`，整场生效由规则决定。
- `forced_move_immune` 只能用于 status / apply_status。

#### 消费者矩阵

| 路径 | 消费者 | 变化 |
|---|---|---|
| 定义 | 上述 JSON；effect 的 DTO、import model、normalizer、canonical schema、projector、`CombatEffectDefinition`；诊断 fixture 投影（`SkillDiagnosticFixtureProjection.Effects.cs`、`CombatEffectDef.cs`）；导出的 `data/schemas/content/skills.schema.json` | 新字段与内容 |
| 合法性/预览 | 强制位移合法性与落点（上列五个规则类，AI 与预览共用）；`BattleRangeService.cs:689-711` 读射击专精状态 ID 与弓族；伤害预览读 `passive_reduction`（`BattleDamageResolver.Mitigation.cs:642-674`）；豁免预览读 `control_save_bonus`（`BattleSaveResolver.cs:1177`） | 无代码改动，字段来源变为内容 |
| 执行 | `SkillPassiveResolver`（重写为通用循环）；`BattleStatusSemanticTable` 抽出字段投影；`BattleUnitState` 消耗账本 | 主要改动 |
| HUD/文本 | 状态列表按通用状态展示；金刚不坏描述需补 7/9 级控制豁免（D8） | 文本 |
| AI | 只按状态字段读取（效果指纹 `BattleAiScoreService.Effects.cs:1247-1250`，位移规则共用）；mutation snapshot 字段替换 | 指纹随 `death_prevention_priority` 变化，只影响缓存 |

#### 行为差异与连带修正

- **连带修正 B1（既有缺陷）**：`SyncLastStandStatus` 对未学不屈的单位会擦除任何 `death_ward`（`SkillPassiveResolver.cs:234-239`）。法术结界 `mage_spellward`（`mage_06.json`）施加的负能量免疫状态也叫 `death_ward`，所以友军在结界持续期间只要获得一次熟练度或换装，结界的负能量免疫就会被擦掉。改为按来源层清理后，这个问题自然消失。
- **D1**：`warrior_unbending_rise`（`warrior_15.json`，不屈复起）也写了 battle_start `death_ward` 与 on_fatal_damage 效果链，但不在硬编码名单里，至今从未生效。生产 JSON 中没有职业、任务、物品或开局奇缘授予它的引用；随机技能书候选是否包含被动，实施时再核实。通用投影会让它生效。它与不屈共用 `death_ward`，同时学会时后投影的会覆盖先投影的。
- **D2**：不屈等级上限由"是否核心"改为项目统一的 `SkillEffectiveMaxLevelRules`（非核心上限加成长触发）。两者只在"已用成长触发、升到 6–7 级之后又不再是核心"时结果不同。
- 不屈 battle_start 状态的 power 现在是 0（JSON 未写），投影后仍取 `effect.Power`，不变。

### 3.2 L：不屈的致死保护优先级与熟练度

#### 现状

- **优先级**：`ResolveDeathPreventionPriority`（`BattleDamageResolver.cs:3605-3623`）先读状态的 `death_prevention_priority`。为 0 时，如果状态是 `death_ward` 且来源技能是 `warrior_last_stand`，返回 `NormalFatalPriority = 100`（`BattleDeathResolutionRules.cs:18`）。这个兜底用来区分不屈的免死与法术结界同名的负能量免疫；`run_prismatic_sphere_regression.cs:1805-1827` 断言后者不阻止死亡。
- **触发**：`TriggerLastStand`（`BattleDamageResolver.Effects.cs:958-1025`）已经是通用写法：读状态的来源技能，执行其 on_fatal_damage 被动效果（按 `trigger_status_id` 与等级窗筛选）。剩下的只有状态 ID 字面量 `death_ward`（`:964,1021`）和熟练度记录。
- **熟练度**：`RecordLastStandMastery`（`BattleDamageResolver.Effects.cs:933-956`）写死了技能 ID 与标签"不屈"。记录有两个来源：任何单位单次受到不少于最大生命 60% 的 HP 伤害时记 `critical_survival` 20（`BattleDamageResolver.cs:3165-3168`，不要求学会不屈）；免死触发成功时记 `last_stand_triggered` 50（`BattleDamageResolver.Effects.cs:1020`）。记录经 `_flush_last_stand_mastery_records`（`BattleRuntimeModule.RuntimeEffects.cs:489-503`，orchestrator 与 ground effect 端口另有转发）落账。
- **既有缺陷 B2**：落账走 `GrantSkillMasteryFromSource` → `_resolve_mastery_source_type`（`CharacterManagementModule.cs:2642-2663`）。该方法只把 battle/training 的别名和金刚不坏的三个来源映射为自身，其余一律归为 `training`。而不屈的 `mastery_sources` 只有 `last_stand_triggered` 与 `critical_survival`，于是 `ProgressionService.GrantSkillMastery`（`ProgressionService.cs:219-223`）全部拒收。训练来源同样不在它的 `mastery_sources` 里；被动技能也不会进入战斗评分的施放计数。结论是：按当前代码，不屈没有任何正常成长途径，Lv5 清除负面与 Lv7 余威都无法达到。
- **预览风险**：预览分支同样会进入 `ApplyDamageToTargetResult`（例如 `BattleDamageResolver.ChargesPreview.cs:82`），而 3167 处的记录没有 `IsPreview` 守卫。目前因为 B2 全部被拒收，所以看不出来；一旦修复 B2，预览就会泄漏成真实熟练度。

#### 目标声明

1. **优先级**：内容写 `death_prevention_priority: 100`（3.1 已包含），删除 3615-3621 的兜底。AI 的处决保护估算本来就只读这个字段（`BattleAiScoreService.Effects.cs:2325-2345`），执行与 AI 从此同源。
2. **触发查找**：`TryGetBlockingDeathWard` 与 `TriggerLastStand` 改为在目标状态中选取满足两个条件的状态：`death_prevention_priority > 0`，且来源技能声明了以该状态为 `trigger_status_id` 的 on_fatal_damage 被动效果。由此去掉 `death_ward` 字面量；多个候选时按优先级、再按状态 ID 序数稳定决胜。本次不改状态 ID（见 F1）。
3. **熟练度**：解析器只发布 typed 事实，例如 `BattleIncomingMasteryFact`，种类为闭集 `CriticalSurvival` / `FatalProtectionTriggered`，携带目标、来源单位，以及事件发生时冻结的保护状态来源技能 ID 与等级；不再构造带技能 ID 的 grant。事实只在正式结算（`!IsPreview`）时产生。`BattleSkillMasteryService` 负责路由：只有技能定义声明 `mastery_trigger_mode = fatal_protection`（新闭集值）才接收；数量沿用现常量 20 / 50；标签取技能显示名，原因文本按事件种类生成。`_flush_last_stand_mastery_records` 一族改为通用名，涉及 `BattleRuntimeModule.RuntimeEffects.cs:489`、`BattleSkillExecutionOrchestrator.cs:622,2882`、`BattleGroundEffectService.cs:300,904,1339`、`BattleGroundEffectBridgeService.cs:179`、`IBattleGroundEffectRuntimePort.cs:127`。
4. **来源词表**：把战斗受击类来源（`heavy_hit_taken`、`max_damage_die_taken`、`elite_or_boss_damage_taken`、`critical_survival`、`last_stand_triggered`）做成一个闭集 typed 词表，`_resolve_mastery_source_type` 与熟练度服务共用。现有 wire 字符串保持不变，不改名，因此不涉及存档迁移。可选加固：内容校验拒绝 `mastery_sources` 中的未知值。
5. **JSON**：不屈的 `mastery_trigger_mode` 由 `effect_applied`（对被动无意义）改为 `fatal_protection`。

#### 消费者矩阵

| 路径 | 消费者 |
|---|---|
| 定义 | `warrior_08.json`（优先级、触发模式）；`CombatMasteryTriggerImportKind`（`SkillRootCombatImportValueRules.cs`）、`CombatSkillMasteryTriggerMode` 及 wire 映射（`BattleTypedEnums.cs`）、`SkillCanonicalJsonSchema.Combat.cs:212` |
| 合法性/预览 | `BattleDeathResolutionRules.CanDeathPreventionBlock` 不变；致死预览走同一 `ApplyDamageToTargetResult` 分支，必须不产生熟练度事实 |
| 执行 | `BattleDamageResolver.cs:3162-3168, 3214-3224, 3572-3623`；`BattleDamageResolver.Effects.cs:933-1025`；六处 flush 端口；`BattleSkillMasteryService` 路由；`CharacterManagementModule._resolve_mastery_source_type` |
| HUD/文本 | 熟练度变化事实的标签与原因文本；战斗日志 |
| AI | `EstimateDeathProtectionPenaltyBasisPoints` 只读优先级；mutation snapshot 的消耗账本 |

#### 熟练度节奏卡（修复 B2 后，供 D3 决策）

| 项 | 值 |
|---|---|
| 起点 | 学会时 0 级；前置为 `warrior_battle_recovery` 3 级、体质与意志 14 |
| 曲线（升到下一级所需） | 60 / 150 / 350 / 600 / 900 / 1200 / 1600；累计到 5 级（非核心上限）2060，到 7 级 4860 |
| 合格事实 | 单次 HP 伤害不少于最大生命 60%，每次命中 +20；免死触发成功 +50，每场至多一次 |
| 去重单位 | 每个伤害事件；触发每场一次 |
| 频率假设 | 未经模拟验证。若硬仗平均有 1 次重创、偶发触发，约 20–70 点/场：1 级约 1–3 场，5 级约 30–100 场 |
| 其他来源 | 训练与战斗评分目前都进不来（受 `mastery_sources` 限定）；是否放开训练是另一个产品问题 |

**D4**：保护状态被消耗后，同场后续的"极限承伤"是否仍计熟练度。推荐按"事件发生时目标身上仍有该技能投影的致死保护状态"判定，实现最简单，也与现成的状态来源路由一致；这意味着消耗后不再计（致死那一击本身仍计，因为记录发生在保护消耗之前）。备选是按"本场投影过该被动"判定，需要额外记录被动投影来源。

### 3.3 V：金刚不坏受击熟练度

#### 现状

调用链：`BattleSkillExecutionOrchestrator._apply_unit_skill_result`（`:2732` 起，`:3045` 调用）与 `BattleGroundEffectService._apply_ground_unit_effects_result`（`:592` 起，`:738` 调用）→ runtime（`BattleRuntimeModule.cs:2370`）→ `BattleSpecialSkillGateService.cs:359` → `BattleSpecialSkillResolver.cs:1559-1577` → `BattleSkillMasteryService.BuildVajraBodyMasteryGrantTyped`（`:362-426`）。ground 路径还经过 `IBattleGroundEffectRuntimePort.cs:99` 与 `BattleGroundEffectBridgeService.cs:130`。

规则：

- 目标是队员、存活、与攻击者敌对，身上有带成长资格的 `vajra_body` 状态。
- 合格命中数 = 带高点数伤害骰且 HP 伤害 > 0 的伤害事件数（`:1213`）。
- 倍率：攻击者为首领 3、精英 2、普通 1；命中后生命低于 1/3 再 ×2（`:757-778`）。
- 来源按"重击 → 最大伤害骰 → 精英/首领"的顺序，取第一个被技能 `mastery_sources` 接受的（`:690-734`）。
- 处于低血窗口时，另记成就事件 `near_death_unbroken_manual`（`:424`）。

"重击"识别（`:746-755`）：技能 ID 含 `heavy`、或显示名含"重击"、或带 `heavy` 标签。扫描生产 JSON，有 7 个技能因 ID 或显示名命中，没有一个带 `heavy` 标签：`warrior_cliff_heavy_strike`、`warrior_heavy_armor_spin`、`warrior_heavy_blow`、`warrior_heavy_pressure_slash`、`warrior_heavy_strike`、`warrior_heavy_weapon_root`、`weapon_axe_storms_eye_cloudsplitter_heavy_chop`。`heavy` 技能标签目前没有其他消费者。

另外，`BattleSpecialSkillResolver.cs:40` 的 `STATUS_VAJRA_BODY` 已无引用。

#### 目标声明

- 新闭集 `mastery_trigger_mode = incoming_high_damage_roll`。上面的合格命中、倍率、低血窗口与来源选择都成为这个模式的通用语义，以代码常量表达，不含技能 ID。
- 路由与 `BuildIncomingAttackDisadvantageGrant`（`BattleSkillMasteryService.cs:148-167`）相同：遍历目标状态，取有成长资格、`source_unit_id` 为目标自身、来源技能定义为该模式的状态，向 `status.source_skill_id` 记熟练度。允许返回多条。
- 重击识别只认 `heavy` 标签。D9 推荐给上列 7 个技能补 `heavy` 标签，使来源标签与现状一致。熟练度数量不受影响，因为金刚不坏接受全部三种来源。
- 原因文本去掉技能名，改为"承受重击或高威胁命中"；标签沿用"战斗受击"。
- 可选的链路简化：入口不再绕行特殊技能 resolver/gate，改为 runtime 的熟练度应用（同 `_apply_source_bound_weapon_bonus_mastery_grants`，`BattleRuntimeModule.RuntimeEffects.cs:436-456`），方法名去掉 VajraBody。

#### 消费者矩阵

| 路径 | 消费者 |
|---|---|
| 定义 | `misc_02.json`（触发模式；combat_profile 见 3.1）；7 个技能补 `heavy` 标签（D9）；触发模式枚举链同 3.2 |
| 合法性/预览 | 无：熟练度是正式结算后的成长事实，预览与 AI 不产生 |
| 执行 | 上述调用链（orchestrator、ground effect、bridge、端口、runtime、gate、special resolver）与 `BattleSkillMasteryService` |
| HUD/文本 | 熟练度变化的标签与原因文本 |
| AI | 无 |

范围外记录（F2）：成就"濒死未倒"（`gameplay_configuration/core.json:43`，事件 `near_death_unbroken_manual`）是学习金刚不坏的前置条件，但这个事件只会在已持有金刚不坏的单位获得熟练度时产生。除人类开局奇缘的豁免授予外，无法正常习得。本次保持事件与该熟练度模式绑定，行为不变，另案处理。

### 3.4 G：格挡受击熟练度

#### 现状

`BuildGuardMasteryGrantFromIncomingHitTyped`（`BattleSkillMasteryService.cs:428-483`；orchestrator 在 `:2883` 调用、`:3268` 落账）的条件是：目标身上有任意来源、带成长资格的 `guarding`；攻击效果含三种物理伤害标签之一（`:655-668` 写死标签字符串）；攻击命中。满足时，如果 `warrior_guard` 定义的模式是 `incoming_physical_hit`，就向 `warrior_guard` 记熟练度（首领 3、精英 2、普通 1）。

施加 `guarding` 的生产技能有 5 个：`warrior_guard`（`warrior_06.json`）、`warrior_blade_wall_stance`（`warrior_02.json`）、`warrior_shield_dash_save` 与 `warrior_shield_wall`（`warrior_12.json`）、`warrior_stone_skin`（`warrior_13.json`）。因此，只要学会了格挡，其他四个技能施加的 `guarding` 也在训练格挡。目前只有 `warrior_guard` 声明了 `incoming_physical_hit`。

#### 目标声明

按 `IncomingAttackDisadvantage` 的写法通用化：遍历目标状态，取有成长资格、`source_unit_id` 为目标自身、来源技能已学且模式为 `incoming_physical_hit` 的状态，向该来源技能记熟练度，不再判断状态 ID 与技能 ID。JSON 不改。物理伤害判断改用伤害标签的 typed 规则（若已有对应 owner），不再比较三个字符串。

| 路径 | 消费者 |
|---|---|
| 定义 | `warrior_06.json` 不改 |
| 合法性/预览 | 无 |
| 执行 | `BattleSkillMasteryService.cs:428-483`；orchestrator `:2883`、`:3268` |
| HUD/文本 | 无变化 |
| AI | `BattleAiScoreService.Guard` 只读 `guarding` 状态语义，不受影响 |

**D5**：其他四个技能施加的 `guarding` 不再训练格挡。推荐这样做，让熟练度只归真正施放的技能。

### 3.5 N：九响终槌命中里程碑

#### 现状

`BattleRandomChainSkillService`（`:140-160`）在每个阶段命中后，以"本次施放中该目标的成功命中数"调用 `BattleNineEchoFinalHammerResolver.ApplySuccessfulHitReward`。后者在 `skillDefinition.SkillId != SkillId` 时直接返回（`:57-64`），否则：

- 命中数恰为 3：踉跄 60 TU。
- 命中数恰为 6：倒地 50 TU。"倒地免疫"判定为装备 `ProneImmune`，或任一状态带 `forced_move_immune`（`:191-206`）；免疫时记日志。
- 命中数恰为 9：震晕 30 TU，并锁定反击、格挡、闪避加成与重击。目标仍存活时，以 `SkillMilestoneReward` 段角色追加一次攻击：复制全部伤害效果，武器骰 ×3，`force_hit_allow_crit = true`（`:109-155, 208-229`）。

状态通过 `SetRuntimeStatusEffect` 直接写入，`counts_as_debuff` 写死为 true（`:172-185`）。日志文本写死"三响 / 六响 / 九响"。

预览、HUD 与 AI 都不感知里程碑：随机链 AI 只按候选池与期望命中估值（`BattleAiScoreService.cs:1109-1182`）；描述文字手写在 JSON。生产中只有这一个技能，敌方 brain 也没有使用它。

#### 目标声明（推荐）

```jsonc
// warrior_08.json warrior_nine_echo_final_hammer.combat_profile：新增
"target_hit_milestones": [
  { "successful_hit_count": 3,
    "status_effect": { "effect_type": "status", "status_id": "staggered", "power": 1, "duration_tu": 60, "payload": {},
                       "counts_as_debuff_override": true, "counts_as_debuff": true } },
  { "successful_hit_count": 6,
    "status_effect": { "effect_type": "status", "status_id": "prone", "power": 1, "duration_tu": 50, "payload": {},
                       "counts_as_debuff_override": true, "counts_as_debuff": true } },
  { "successful_hit_count": 9,
    "status_effect": { "effect_type": "status", "status_id": "stunned", "power": 1, "duration_tu": 30, "payload": {},
                       "counts_as_debuff_override": true, "counts_as_debuff": true,
                       "lock_counterattack": true, "lock_guard": true, "lock_dodge_bonus": true, "lock_crit": true },
    "follow_up_attack": { "weapon_dice_multiplier": 3, "force_hit_allow_crit": true } }
]
```

- **定义**：`CombatTargetHitMilestoneDef` → import model → projector → immutable `CombatTargetHitMilestoneDefinition`（含可空的 `CombatTargetHitFollowUpAttackDefinition`），挂在 `CombatSkillDefinition.TargetHitMilestones`。嵌套 `status_effect` 完全沿用 `save_failure_status_outcomes` 的 `CombatWeightedStatusOutcome*` 写法：同一 `CombatEffectJsonDto` 形状，同一子效果限制。诊断 fixture 投影按需同步。
- **校验**：
  - 只允许 `target_selection_mode = random_chain`。
  - `successful_hit_count` ≥ 1、严格递增、不超过 `max_hits_per_target`，也不超过各等级 `random_chain_attack_count` 的最大值，否则永远无法达到。
  - `status_effect` 必须是单个 status / apply_status，不带 trigger、等级窗与嵌套豁免。
  - `weapon_dice_multiplier` ≥ 2，且技能 effect_defs 至少有一条伤害效果。
- **执行**：`BattleNineEchoFinalHammerResolver` 改为通用的 `BattleTargetHitMilestoneResolver`，门控改为"声明了里程碑，且有一条恰好等于当前命中数"。状态子效果经 `BattleDamageResolver.ResolveEffects` 的正式状态链施加，与 `TriggerLastStand` 施加 on_fatal 效果的方式相同；免疫统一由 `BattleStatusApplicationRules.CanApply`（`BattleDamageResolver.DtoHelpers.cs:1116`）判定，之后按施加结果调用 `MarkAppliedStatusesForTurnTiming`。追加攻击沿用现有段角色与 `_apply_unit_skill_result(..., force_hit_allow_crit: true)`。日志改为由技能显示名、命中数与状态标签生成，保留"追加攻击必中"字样（现有回归断言依赖它）。
- **预览/HUD/AI**：保持现状，不支持里程碑；在 `docs/design/battle/skill_runtime.md` 中明确记为未支持路径。

| 路径 | 消费者 |
|---|---|
| 定义 | `warrior_08.json`；combat profile 的 DTO、import model、normalizer、canonical schema、projector、`CombatSkillDefinition`、validator；导出 schema |
| 合法性/预览 | 随机链预览只给候选池，不变 |
| 执行 | `BattleRandomChainSkillService.cs:140-160`；新解析器 |
| HUD/文本 | 日志生成方式；描述手写，不变 |
| AI | `BattleAiScoreService.PopulateRandomChainMetrics` 不读里程碑，保持未支持 |

#### 行为差异

- **D7**：现实现把"免疫强制位移"当作倒地免疫，而装备框架中 `prone_immune` 与 `forced_move_immune` 是两个独立字段。改走正式状态链后，只有 `prone_immune`（以及状态语义表声明的免疫标签）能挡住六响倒地；金刚不坏 10 级这类"只免强制位移"的目标会被击倒。推荐接受通用语义。若要保留现状，就在里程碑上加一个显式的 typed 开关，而不是修改全局倒地免疫。
- 状态合并改按状态语义表的刷新与叠层规则。目标已有同名状态时，持续时间可能与现在的直接覆盖不同。
- 日志措辞变化。

#### 备选（D6 = runtime_behavior）

新增 `runtime_behavior: "nine_echo_final_hammer"` → `SkillRuntimeBehaviorKind.NineEchoFinalHammer`，解析器门控改读枚举，常量与现有行为完全不变。改动只涉及 import 枚举、projector 映射与一处门控，大约是推荐方案的五分之一。代价是数值仍在代码里，等于把技能 ID 换成一个只服务一个技能的枚举值，HUD 与 AI 将来也读不到里程碑数据。

## 4. 需要你确认的选择

| # | 问题 | 推荐 | 备选 |
|---|---|---|---|
| D1 | `warrior_unbending_rise` 的休眠被动 | 本次从其 JSON 去掉 battle_start 与 on_fatal 被动效果，运行时保持"不生效"的现状；另开重设计（描述承诺的格挡也未实现） | 直接激活现有数据（与不屈共用 `death_ward`，同时学会会互相覆盖） |
| D2 | 不屈等级上限口径 | 统一用 `SkillEffectiveMaxLevelRules` | 保留 `is_core ? 7 : 5` |
| D3 | 不屈熟练度（当前永不增长） | 修复来源词表，按 3.2 的节奏卡开始成长 | 维持现状，只做去技能 ID 的等价改写 |
| D4 | 保护消耗后的"极限承伤"是否计熟练度 | 不计（按事件发生时状态是否存在判定） | 计（按本场是否投影过该被动判定） |
| D5 | 其他技能施加的 `guarding` 是否训练格挡 | 不训练 | 保留现状（需另设 typed 声明来表达"受益于任意来源的 guarding"） |
| D6 | 九响终槌的声明方式 | typed `target_hit_milestones` | `runtime_behavior` 枚举 |
| D7 | 免强制位移是否挡六响倒地 | 不挡（走通用免疫） | 保留，加里程碑级 typed 开关 |
| D8 | 金刚不坏 7/9 级控制豁免加值（代码有、描述无） | 保留数值并补描述 | 删除加值 |
| D9 | 重击识别改用 `heavy` 标签 | 给 7 个技能补标签，来源标签不变 | 不补标签，接受来源标签变化 |

D2、D8、D9 若无异议按推荐执行。其余会改变玩家可见的结果或成长节奏，需要明确答复。

## 5. 范围外发现（建议另案）

- **F1**：`death_ward` 状态 ID 由不屈（免死）与法术结界（负能量免疫）共用。结界施加到持有不屈的友军时，会经状态合并覆盖来源与优先级，期间失去免死；结界到期后状态被移除（代码阅读推断）。建议给被动致死保护换专用状态 ID，并增加"battle_start 被动状态 ID 不得被其他技能施加"的跨技能校验。
- **F2**："濒死未倒"成就只能由已持有金刚不坏的单位产生（见 3.3）。
- **F3**：被动状态被驱散后，同场下一次刷新（获得熟练度或换装）会重新授予。`death_ward` 在语义表中是可驱散增益（`BattleStatusSemanticTable.cs:135`）。驱散是否应持续到战斗结束，是一个产品问题。
- **F4**：`BattleRangeService.cs:689-711` 以状态 ID `archer_shooting_specialization` 加武器族 `bow` 写死射程加值条件。这是状态 ID 特判而非技能 ID 特判，可以改为状态上的 typed 武器族与适用技能范围字段。
- **F5**：陨星雨 special profile 的 AI 侧仍有 `meteor_swarm` 字面量（`BattleAiActionAssembler.cs:1125`、`BattleAiSkillAffordanceClassifier.cs:309`、`EnemyAiActionSkillCompatibilityRules.cs:65`）。
- 武器训练（`BattleWeaponTrainingRules`）按原约定继续挂起。
- 与 [`../progression/warrior_profession_abilities.md`](../progression/warrior_profession_abilities.md) 的关系：该提案要求新增职业被动"补通用 typed 投影，不能继续复制按技能 ID 判断的分支"，并要求"投影刷新不得刷新额度"。本文的通用投影与消耗账本正是它的前置条件。

## 6. 实施切片与协调

| 切片 | 内容 | 依赖 | 建议执行者（AGENTS 分级） |
|---|---|---|---|
| S0 | 为 B1（结界 `death_ward` 被刷新擦除）与 B2（不屈熟练度被拒收）写在旧代码上失败的回归 | 无 | terra，medium |
| S1 | P 与 L 的优先级、触发查找：`forced_move_immune` 全链、字段投影抽取、通用被动投影、消耗账本、金刚不坏与不屈 JSON、校验、D1 的内容处理 | S0 | 协调者（状态投影是共享契约） |
| S2 | L 的熟练度、V、G：受击熟练度事实、两个新触发模式、来源闭集词表、刷新端口改名、预览守卫、D9 标签 | S1（不屈 JSON 与触发查找） | 协调者或 sol，high（熟练度路由与时序） |
| S3 | N：里程碑定义全链、通用解析器、JSON、校验 | 与 S1/S2 只在内容链共享文件上交集 | sol，medium（内容链），terra 负责回归 |
| S4 | 文档：`docs/design/battle/skill_runtime.md` 补"开战被动状态投影""受击熟练度路由""命中里程碑"；`docs/design/battle/runtime_module.md` 同步方法改名；CU-13/15 各补一行边界 | S1–S3 | luna 或 terra |

协调事项：

- 基线工作树中 `BattleDamageResolver.cs`、`BattleSkillExecutionOrchestrator.cs`、`BattleRuntimeModule.cs`、`BattleAiScoreService.Effects.cs` 都有并行未提交改动。它们目前的 hunk（例如 `BattleDamageResolver.cs` 447–707 行）与本方案要改的行段不重叠，但文件相同。获批后另开 worktree 实施，或等并行改动提交后再基于新 HEAD 开工。
- S3 与 S1/S2 只在 `SkillDefinition.cs`、projector、validator、canonical schema 这类共享内容文件上交集，同一时间只能有一个写者。

## 7. 验证计划

构建：`dotnet build magic.csproj`。C# 改动后先构建，再跑 Godot runner。

| 切片 | 聚焦回归 | 新增或修改的断言 |
|---|---|---|
| S0–S1 | `tests/battle_runtime/skills/run_passive_status_orchestrator_regression.cs` | 金刚不坏 L0/1/2/6/7/8/9/10 的 power、passive_reduction、control_save_bonus、forced_move_immune；不屈 `death_ward` 带优先级 100，并按 `SkillEffectiveMaxLevelRules` 定级；射击专精不变；职业失活时不投影；消耗后刷新不补发；刷新不擦他源 `death_ward`（B1）；D1 的结果 |
| S1 | `tests/battle_runtime/runtime/run_battle_execute_lethal_regression.cs`、`tests/battle_runtime/skills/run_phantasmal_kill_regression.cs`、`tests/battle_runtime/runtime/run_prismatic_sphere_regression.cs`、`tests/battle_runtime/skills/run_trait_trigger_regression.cs`、`tests/battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs` | `run_prismatic_sphere_regression.cs:1858` 依赖技能 ID 兜底，需改为显式优先级或经投影获得；另外两个处决用例已显式设置优先级 |
| S1 | 强制位移：`tests/battle_runtime/skills/run_archer_repel_arrow_regression.cs` 等现有免疫用例，加一个"金刚不坏 10 级经被动投影免疫强制位移"的新用例 | 预览与执行一致 |
| S1/S3 | 内容链：`tests/runtime/validation/` 下的 `run_skill_json_import_contract_regression.cs`、`run_skill_json_directory_round_trip_regression.cs`、`run_skill_canonical_json_schema_regression.cs`、`run_content_json_schema_export_regression.cs`、`run_skill_definition_projector_parity_regression.cs`、`run_skill_generation_schema_guidance_regression.cs` | 新字段的正反例；校验负例（battle_start 用在主动技能、等级窗重叠、里程碑非递增、越界、没有伤害效果）；`fixtures/skill_projection_golden` 期望文件按需重新生成 |
| S2 | `tests/battle_runtime/skills/run_warrior_repeat_attack_mastery_bonus_regression.cs`（格挡用例需给 `guarding` 设来源技能）、`tests/progression/schema/run_skill_requirements_typed_regression.cs`，以及新增的受击熟练度回归 | 金刚不坏的倍率、低血窗口、来源标签与成就事件；不屈两类事实经正式落账真正入账（旧代码失败）；预览之后的正式 flush 不含预览事实；其他技能施加的 `guarding` 不训练格挡（D5）；他人施加的状态不参与路由 |
| S2 | `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs` | 消耗账本替换 `death_ward_consumed_this_battle` 的 stable key（`:2327-2329`） |
| S3 | `tests/battle_runtime/skills/run_warrior_nine_echo_final_hammer_regression.cs` | 合同改读 `TargetHitMilestones`；正式九击的期望不变（10 次命中检定、第 10 次武器骰 ×3、状态与锁定位、AP/斗气/冷却）；D7 用例；用一个带里程碑的合成 random_chain 技能证明不依赖技能 ID；无里程碑的随机链技能不受影响 |

收尾时扫一遍领域：`python tests/run_regression_suite.py --pattern tests/battle_runtime/skills`、`--pattern tests/runtime/validation`、`--pattern tests/progression`。

本方案不涉及画面，不需要原生截图；也不跑战斗模拟或平衡。D3 的节奏若需要量化，另走 battle-sim 流程。完整常规套件只在你要求时运行。

存档影响：无。新增字段都在内容快照与战斗内状态中；消耗账本与被替换的布尔字段一样不进存档；熟练度来源的 wire 字符串不改名；SaveVersion 不变。

## 8. 风险

| 风险 | 缓解 |
|---|---|
| 通用投影激活其他休眠内容 | 已全量扫描：带 battle_start 被动的生产技能只有 3 个（不屈、射击专精、不屈复起）；新校验把"写了却不执行"变成导入期错误 |
| 字段投影抽取影响普通状态施加 | 只做提取，不改字段集合；`MergeStatus` 路径由现有状态语义回归覆盖 |
| 修复 B2 后预览泄漏为真实熟练度 | 事实只在正式结算时生成；S2 加"预览后正式 flush 不含预览事实"的守卫回归 |
| 熟练度路由在单次命中内重复触发 | 按状态逐条路由，保留现有"每事件/每命中"计数；回归覆盖多段命中 |
| 与并行改动冲突 | 另开 worktree 或等其提交；同一路径同时只有一个写者 |
| 九响状态合并语义的细节变化 | 回归断言持续时间与锁定位；"目标已有同名状态"单独加用例 |
