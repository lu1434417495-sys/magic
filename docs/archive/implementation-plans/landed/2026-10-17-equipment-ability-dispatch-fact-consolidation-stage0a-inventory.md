# 装备能力收敛阶段 0a：容器扫描与 kind/fact 读取点清单

日期：2026-10-17。状态：阶段 0a 的两份非测试交付物，均为静态扫描结果。本文没有运行 build、Godot、CLI 或回归，也没有修改生产代码、JSON 和 schema。

对应[收敛方案](2026-10-17-equipment-ability-dispatch-fact-consolidation.md)“实施顺序与验收”表 0a 行中的两项：“扫描生产及 schema 允许的 action/condition 容器、嵌套 query”和“形成全部 kind 读取点清单”。行为基线用例见[测试用例设计](2026-10-17-equipment-ability-dispatch-fact-consolidation-test-cases.md)。阶段 1 的 typed 合同和阶段 2 的 runtime 迁移以本文第 3、4 节为输入。

开工前已检查 `docs/`、`tests/`、`tools/` 和 `docs/reviews/`。其中没有同类清单，只有方案正文和审查报告的局部统计（“62 个组合”“56 个比较表达式”）。本文覆盖并更新这些统计。

## 1. 扫描时点

方案 P5 指出 service、evaluator 等文件仍在被并行修改，所以下文所有行号只对下表的文件摘要有效。使用前先比对 SHA-256，不一致就重新运行第 2 节的命令。

- 仓库：`E:\game\magic`，分支 `main`，HEAD `7374e9bbcbfe405bb7e08591ddc8f6f5d71c7d9b`，无 upstream。
- 扫描时间：2026-10-17 22:13–22:40（+0800）。
- dirty 范围：`git status --short --untracked-files=all` 共 772 项，其中 406 个已跟踪文件被修改、366 个未跟踪文件。按目录统计，前几位是 `scripts/systems/battle`（172）、`data/configs/json`（85）、`tests/battle_runtime/presentation`（70）、`scripts/player/progression`（50）、`scripts/systems/game_runtime`（41）、`scripts/systems/content`（31）、`tests/battle_runtime/runtime`（30）。下表所列的被扫描文件中，大多数相对 HEAD 已修改或未跟踪。
- 主 service 的 mtime 为 21:43，也就是扫描开始前半小时内仍有写入。扫描结束时（22:40）重新计算，下面两张表中全部 35 个文件的摘要均未变。

| 被扫描文件 | git | 行数 | SHA-256 前 12 位 |
|---|---|---:|---|
| `scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.cs` | M | 4154 | `7ef68ebc677b` |
| `scripts/systems/battle/runtime/BattleEquipmentAbilityRuntimeService.Rescue.cs` | ?? | 126 | `f063e90bdede` |
| `scripts/systems/battle/runtime/BattleEquipmentAbilityConditionEvaluator.cs` | M | 894 | `bacf4f257077` |
| `scripts/systems/battle/rules/EquipmentAbilityUsageRuntime.cs` | M | 1081 | `2b7202ece698` |
| `scripts/systems/battle/rules/EquipmentWeaponProfileOverlayService.cs` | M | 395 | `483c7361dcd4` |
| `scripts/systems/battle/runtime/BattleEquipmentAttackModifierResolver.cs` | M | 1335 | `0b5af1c6d60b` |
| `scripts/systems/battle/runtime/BattleEquipmentDirectEffectActionResolver.cs` | M | 881 | `27653e747b7c` |
| `scripts/systems/battle/runtime/BattleEquipmentSummonResolver.cs` | clean | 733 | `67e530635fab` |
| `scripts/systems/battle/runtime/BattleEquipmentTargetMarkResolver.cs` | M | 909 | `871c48234e2e` |
| `scripts/systems/battle/runtime/BattleEquipmentAreaActionResolver.cs` | M | 432 | `67e464e55ec6` |
| `scripts/systems/battle/runtime/BattleCommandPreviewBridgeService.cs` | M | 86 | `77d082755eee` |
| `scripts/systems/battle/runtime/BattleEquipmentSkillTriggerActionResolver.cs` | clean | 425 | `f8eb7cf6ab6b` |
| `scripts/systems/battle/runtime/BattleSkillExecutionOrchestrator.cs` | M | 3121 | `ded633fc199e` |
| `scripts/systems/battle/rules/BattleDamageResolver.cs` | M | 3211 | `ecfcfb7b1908` |
| `scripts/systems/battle/core/BattleEquipmentAbilityReactionContracts.cs` | M | 363 | `80778e29588b` |
| `scripts/systems/battle/core/BattleEquipmentAbilityPreviewProjection.cs` | clean | 145 | `cdf783fb0f94` |
| `scripts/player/progression/equipment_abilities/EquipmentAbilityClosedVocabulary.cs` | M | 79 | `d31da0d4c78b` |
| `scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs` | M | 1914 | `2c72752db73d` |
| `scripts/player/progression/equipment_abilities/EquipmentAbilityBuiltInHandlerSpecs.cs` | M | 425 | `ba594b348d5d` |
| `scripts/player/progression/equipment_abilities/EquipmentAbilityDefinitionProjection.cs` | M | 1330 | `94b5332af283` |
| `scripts/player/progression/equipment_abilities/EquipmentAbilityRuntimeDefinitions.cs` | M | 1136 | `defaf3731045` |
| `scripts/systems/content/equipment_abilities/EquipmentAbilityPayloadKindCatalog.cs` | clean | 103 | `9443fa61e9ec` |
| `scripts/systems/content/equipment_abilities/EquipmentAbilityImportGraphMapper.cs` | M | 2506 | `b6fa75e132d3` |
| `scripts/systems/content/equipment_abilities/EquipmentAbilityJsonDtos.cs` | M | 2171 | `756f9021f1b3` |
| `scripts/systems/content/equipment_abilities/EquipmentAbilityContentJsonAuthoringDomain.cs` | M | 236 | `56635b5e75eb` |
| `scripts/systems/content/equipment_abilities/EquipmentAbilityImportVocabularyValidator.cs` | clean | 162 | `1b8f5c03ebc4` |
| `data/schemas/content/equipment_abilities.schema.json` | M | 3991 | `a26053dca389` |

| 生产 JSON（`data/configs/json/equipment_abilities/`） | git | binding | 行数 | SHA-256 前 12 位 |
|---|---|---:|---:|---|
| `blood_knight_set.json` | ?? | 10 | 3384 | `e8c707dbb0ff` |
| `death_reaper_set.json` | ?? | 9 | 1778 | `fe156114733e` |
| `dragon_scale_set.json` | clean | 3 | 795 | `2f3ffde85509` |
| `equipment_abilities.json` | clean | 170 | 28233 | `1e728a504e0e` |
| `flame_mage_set.json` | ?? | 14 | 888 | `f7e88cac94e0` |
| `frost_warden_set.json` | ?? | 9 | 951 | `175006faba91` |
| `silvermoon_ranger_set.json` | ?? | 15 | 711 | `2e21ceed5401` |
| `storm_walker_set.json` | ?? | 14 | 1219 | `b78b4ac0ebb4` |

下文的源码证据写成“文件名:行”，文件名对应上表的完整路径；JSON 证据写成“JSON 文件名:行”，行号是该对象左花括号所在的行。

## 2. 方法与可复现命令

扫描脚本只读，使用 Python 3.14 标准库。脚本放在会话 scratchpad 中，同时复制到共享笔记目录，没有放入仓库。在仓库根目录执行：

```powershell
$d = "C:\Users\lu\AppData\Roaming\Claude\side-session-notes\local_87203c40-59d1-4679-bf3a-57f40c0015a1\stage0a_scan_scripts"
python -I $d\schema_refs.py . edges                              # schema 中可到达 action/condition/fact/dice 的边
python -I $d\scan_equipment_ability_json.py .                    # 生产 JSON：文件、容器、组合、reaction 字段、叶子、嵌套 fact
python -I $d\render_inventory_tables.py .                        # 3.2 组合表与 3.4 叶子表
python -I $d\lane_matrix.py .                                    # 3.7 kind × trigger/timing 矩阵
python -I $d\scan_lane_fact_capture.py .                         # 3.6 事件 fact 与 lane context 捕获核对
python -I $d\scan_kind_read_sites.py . kind_sites_prod.md prod   # 第 4 节候选读取点
python -I $d\scan_test_fixtures.py . test_fixtures.md            # 4.6 显式类型构造（目标类型 new() 另用下列 grep）
```

测试中 `Kind =` / `FactId =` 初始化赋值的扫描命令（bash）：

```bash
cd tests && grep -n -H -E "^\s*(Kind|FactId)\s*=\s*|[{,]\s*(Kind|FactId)\s*=\s*[^=]" $(grep -rl --include=*.cs -E "EquipmentAbility(Action|Condition|FactQuery|Reaction|Binding)Definition|EquipmentConditionGroupDefinition|EquipmentFatalInterceptDefinition" .)
```

JSON 扫描使用自写的带行号解析器，不做模板合并。8 个生产文件的 `templates` 均为空对象，entries 已展开，无需合并。源码读取点先用正则取候选，再逐行人工核对：排除敌方 AI、技能 effect、探索修正等同名 `Kind`，并补齐 `ActionKind = action.Kind` 这类输出、经局部变量的比较和 payload 类型分派。测试 fixture 里有目标类型 `new()`，按类型名匹配会漏掉，因此在引用装备 Definition 类型的测试文件中另行扫描 `Kind =` / `FactId =` 初始化赋值，包括行首与行内两种写法。

“lane”采用方案的记号：Q=独立查询，H=共用命中后动作（`ResolveActions`），C=攻击检查后，T=回合末，D=伤害完成，G=授予技能使用后，K=击杀，M=mark 到期，F=fatal 成功动作。本文另加两个记号：

- **H‡**：仅进入半径入口在 H 内执行 `add_damage_dice` 的提交路径。
- **Q†**：附伤 query lane 中按 `operation=set` 执行的 `modify_ability_state`（见 3.7）。

## 3. 容器扫描（交付物 1）

### 3.1 schema/DTO 允许的 action、condition 与嵌套 fact 容器

正式 schema 由 DTO 导出，但当前跟踪的 schema 文件比 DTO 旧（见第 5 节第 1 条），因此容器形状以 DTO 为准，并与 schema 的 `$ref` 边交叉核对。schema 中能到达 `EquipmentAbilityActionJsonDto`、`EquipmentAbilityConditionGroupJsonDto`、`EquipmentAbilityFactQueryJsonDto` 的边见 `schema_refs.py . edges` 的输出，与下表一致。binding 的其余数组（charge、melee burst、resonance、temporal、exploration、save 等）不引用这三类定义。

| 容器（JSON 路径） | DTO 证据 | 发布校验入口 | runtime 消费者 | 生产实例 |
|---|---|---|---|---|
| reaction actions：`/bindings/*/reactions/*/actions/*` | `EquipmentAbilityJsonDtos.cs:208-210` | `EquipmentAbilityBindingValidator.cs:579` → `ValidateAction` 842–974 | 各 lane，见 3.7 | 302 个 action / 235 个 reaction |
| outcome entries actions：`…/reactions/*/outcome_table/entries/*/actions/*` | `EquipmentAbilityJsonDtos.cs:1739` | `ValidateOutcomeTable` 976–997（任何 trigger 均调用，581–587） | 仅 `CollectReactionActions` / `SelectOutcomeTableActions`（`BattleEquipmentAbilityRuntimeService.cs:2728-2791`），只被 `ResolveActions` 使用 | 1 张表、20 个 action（`equipment_abilities.json:22124`） |
| fatal success actions：`/bindings/*/fatal_intercepts/*/success_actions/*` | `EquipmentAbilityJsonDtos.cs:1603` | `EquipmentAbilityBindingValidator.cs:1198-1228`（仅 `apply_status`/`trigger_skill`；再以 `OnDamageTakenFinalized` 调用 `ValidateAction`） | `ResolveFatalInterceptSuccessActions` 3036–3101；preview `TryCommitFatalPreviewAttempt` 3421 起 | 6 个 intercept、4 个 success action |
| world effect actions（普通 binding）：`/bindings/*/world_effects/*/actions/*` | `EquipmentAbilityJsonDtos.cs:1850-1854` | `EquipmentAbilityBindingValidator.cs:1715-1758`：trigger/timing、条件组、逐个 `ValidateAction` | **无**。只投影到 Definition（`EquipmentAbilityDefinitionProjection.cs:72`），`scripts/` 中没有 `.WorldEffects` 读取者 | 0 |
| world effect actions（status-activated binding） | 同上 | 非空即拒绝：`EquipmentAbilityBindingValidator.cs:222-229` | 无 | 0（3 个 status-activated binding 均无 world effect） |
| world effect 条件组：`/bindings/*/world_effects/*/condition_group` | `EquipmentAbilityJsonDtos.cs:1850` | `EquipmentAbilityBindingValidator.cs:1749-1754` | 无 | 0 |
| reaction 条件组：`…/reactions/*/condition_group` | `EquipmentAbilityJsonDtos.cs:194` | `EquipmentAbilityBindingValidator.cs:569` → `ValidateConditionGroup` 767 | reaction evaluator（`BattleEquipmentAbilityConditionEvaluator.cs:114-246`） | 143 个非 null，92 个 null |
| action 条件组（reaction / outcome / fatal / world） | `EquipmentAbilityJsonDtos.cs:425` | 随 `ValidateAction` | reaction evaluator；fatal success 不读（方案已记录） | reaction 72/302、outcome 6/20、fatal 0/4 个非 null |
| granted availability：`/bindings/*/granted_actions/*/availability_conditions` | `EquipmentAbilityJsonDtos.cs:1829` | 通用条件校验；status-activated binding 不得有 granted action（`EquipmentAbilityBindingValidator.cs:213-220`） | `EquipmentAbilityUsageRuntime.cs:117` → `AvailabilityConditionPasses` 147–218 | 65 个 granted action，18 个非 null |
| weapon profile overlay：`/bindings/*/weapon_profile_overlays/*/condition_group` | `EquipmentAbilityJsonDtos.cs:1450` | `ValidateWeaponProfileOverlays`（`EquipmentAbilityBindingValidator.cs:1693`） | `EquipmentWeaponProfileOverlayService.cs:262` → `OverlayConditionPasses` 283–295 | 0（244 个 binding 的数组全为空） |
| `compare_fact.left/right` | `EquipmentAbilityJsonDtos.cs:271`、`279` | `EquipmentAbilityBindingValidator.cs:812-822` → `ValidateFactQuery` 1778 | reaction evaluator / availability | 见 3.4 |
| `heal_from_fact.amount_fact` | `EquipmentAbilityJsonDtos.cs:569` | `EquipmentAbilityPayloadValidators.cs:317-326` | `BattleEquipmentDirectEffectActionResolver.cs:225-231`（`TryResolveFactInt`） | 8 个（见 3.5） |
| `DiceExpressionTerm.count_bonus_fact`（所有骰子） | `EquipmentAbilityJsonDtos.cs:395` | 仅 vocabulary 校验（`EquipmentAbilityImportVocabularyValidator.cs:31-137` 反射遍历全部嵌套 query）；fatal 骰子 `EquipmentAbilityBindingValidator.cs:1575-1591`、ranged 骰子 `EquipmentAbilityBindingValidator.Ranged.cs:41-49` 拒绝非 null | **只有** `add_damage_dice` 读取：`BattleEquipmentDirectEffectActionResolver.cs:799-807`。overlay 遇非 null 就放弃该骰子（`EquipmentWeaponProfileOverlayService.cs:383`），其他骰子经 `RollDiceExpression`（`BattleEquipmentAbilityRuntimeService.cs:3868-3881`）时忽略 | 1 个（`equipment_abilities.json:16840`） |

`count_bonus_fact` 的承载位置包括：action payload 的 `dice`（`add_damage_dice` 442、`deal_damage` 522、`heal` 550）、`summon_units.count_dice` 1076 与 `natural_weapon_damage_dice` 1160、reaction/action `roll_gate.roll` 1536、`outcome_table.roll` 1718、fatal `recovery_dice` 1585 与 `roll_gate.roll`、`movement_trails.damage_dice` 1693、weapon overlay `dice_override` 1523、`ranged_modifiers` 的六个骰子（`EquipmentRangedModifierJson.cs:21-45`）。以上行号均在 `EquipmentAbilityJsonDtos.cs` 中，最后一项除外。

显式 null 许可由 `ContentJsonNullabilityPolicy` 按完整路径登记（`EquipmentAbilityContentJsonAuthoringDomain.cs:28-63`）。登记范围包括 reaction actions、outcome entries actions 和 fatal success actions 的 `condition_group` / `roll_gate`，部分 payload 骰子，以及 `granted_actions/*/availability_conditions`。`world_effects/*` 的任何字段、`weapon_profile_overlays/*/condition_group`、`heal_from_fact` 的 `amount_fact` 都不在其中，这些位置只能写空对象或完整对象。

### 3.2 生产 `(容器, trigger, timing, kind)` 组合

总量：8 个文件、244 个 binding（3 个 status-activated）、235 个 reaction、326 个 action。其中 reaction actions 302 个，outcome entries actions 20 个，fatal success actions 4 个；world effect action 为 0。reaction actions 中有 **62** 个不同的 `(trigger,timing,kind)`，与方案“落地前复核”的 62 一致。加上 outcome 的 2 个与 fatal 的 2 个后，`(容器,trigger,timing,kind)` 共 66 个；按 binding 种类拆开为下表 68 行。

| # | 容器 | binding | trigger / timing | kind | 数量 | 带 action condition | 实际 lane | JSON 证据 |
|---:|---|---|---|---|---:|---:|---|---|
| 1 | reaction.actions | normal | `on_hit/before_hit` | `attack_defense_modifier` | 2 | 0 | Q | `equipment_abilities.json:2134`, `equipment_abilities.json:12183` |
| 2 | reaction.actions | normal | `on_hit/before_hit` | `attack_roll_advantage` | 4 | 1 | Q | `equipment_abilities.json:14134`, `equipment_abilities.json:24291` 等 4 处 |
| 3 | reaction.actions | normal | `on_hit/before_hit` | `attack_roll_bonus` | 35 | 11 | Q | `blood_knight_set.json:458`, `blood_knight_set.json:572` 等 35 处 |
| 4 | reaction.actions | normal | `on_hit/before_hit` | `critical_hit_override` | 1 | 0 | Q | `equipment_abilities.json:4819` |
| 5 | reaction.actions | normal | `on_hit/before_hit` | `summoned_unit_attack_roll_modifier` | 1 | 0 | Q | `equipment_abilities.json:21280` |
| 6 | reaction.actions | normal | `on_hit/after_hit` | `add_damage_dice` | 65 | 20 | Q | `equipment_abilities.json:263`, `equipment_abilities.json:424` 等 65 处 |
| 7 | reaction.actions | status | `on_hit/after_hit` | `add_damage_dice` | 2 | 0 | Q | `equipment_abilities.json:1844`, `equipment_abilities.json:2049` |
| 8 | reaction.actions | normal | `on_hit/after_hit` | `apply_battle_terrain_effect_after_check` | 1 | 0 | H | `equipment_abilities.json:8176` |
| 9 | reaction.actions | normal | `on_hit/after_hit` | `apply_edge_feature` | 1 | 0 | H | `equipment_abilities.json:10511` |
| 10 | reaction.actions | normal | `on_hit/after_hit` | `apply_status` | 35 | 0 | H | `blood_knight_set.json:1796`, `blood_knight_set.json:2917` 等 35 处 |
| 11 | reaction.actions | normal | `on_hit/after_hit` | `clear_status` | 2 | 0 | H | `equipment_abilities.json:5931`, `equipment_abilities.json:21089` |
| 12 | reaction.actions | normal | `on_hit/after_hit` | `consume_status_stacks` | 3 | 0 | H | `equipment_abilities.json:2955`, `equipment_abilities.json:4708` 等 3 处 |
| 13 | reaction.actions | normal | `on_hit/after_hit` | `deal_damage` | 1 | 0 | H | `equipment_abilities.json:21103` |
| 14 | reaction.actions | normal | `on_hit/after_hit` | `equipment_durability_damage` | 2 | 0 | H | `equipment_abilities.json:9183`, `equipment_abilities.json:21847` |
| 15 | reaction.actions | normal | `on_hit/after_hit` | `heal_from_fact` | 4 | 3 | H | `blood_knight_set.json:290`, `blood_knight_set.json:331` 等 4 处 |
| 16 | reaction.actions | normal | `on_hit/after_hit` | `mark_target` | 1 | 0 | H | `blood_knight_set.json:1369` |
| 17 | reaction.actions | normal | `on_hit/after_hit` | `modify_ability_state` | 2 | 0 | H；其中 19490 另有 Q† | `equipment_abilities.json:19490`, `equipment_abilities.json:25565` |
| 18 | reaction.actions | normal | `on_hit/after_hit` | `modify_action_points` | 1 | 0 | H | `equipment_abilities.json:2883` |
| 19 | reaction.actions | normal | `on_hit/after_hit` | `trigger_skill` | 6 | 6 | H | `equipment_abilities.json:5204`, `equipment_abilities.json:5303` 等 6 处 |
| 20 | reaction.actions | normal | `on_attack_hit/after_hit` | `consume_status_stacks` | 1 | 0 | H | `dragon_scale_set.json:733` |
| 21 | reaction.actions | normal | `on_attack_hit/after_hit` | `heal` | 1 | 0 | H | `dragon_scale_set.json:746` |
| 22 | reaction.actions | normal | `on_hit_received/after_hit_received` | `apply_status` | 1 | 0 | H | `equipment_abilities.json:11775` |
| 23 | reaction.actions | normal | `on_hit_received/after_hit_received` | `deal_damage` | 2 | 0 | H | `blood_knight_set.json:3054`, `equipment_abilities.json:10430` |
| 24 | reaction.actions | status | `on_hit_received/after_hit_received` | `deal_damage` | 1 | 0 | H | `equipment_abilities.json:1401` |
| 25 | reaction.actions | normal | `on_unit_enter_radius/after_unit_enter` | `trigger_skill` | 1 | 0 | H | `death_reaper_set.json:1596` |
| 26 | reaction.actions | normal | `on_attack_check/after_attack_check` | `consume_status_stacks` | 1 | 0 | C | `equipment_abilities.json:23636` |
| 27 | reaction.actions | normal | `on_turn_end/after_turn` | `consume_status_stacks` | 1 | 1 | T | `equipment_abilities.json:19075` |
| 28 | reaction.actions | normal | `on_turn_end/after_turn` | `modify_ability_state` | 5 | 2 | T | `equipment_abilities.json:19172`, `equipment_abilities.json:19641` 等 5 处 |
| 29 | reaction.actions | normal | `on_damage_roll/before_damage` | `add_damage_dice` | 14 | 2 | Q | `blood_knight_set.json:698`, `blood_knight_set.json:831` 等 14 处 |
| 30 | reaction.actions | normal | `on_damage_roll/before_damage` | `damage_reduction` | 4 | 1 | Q | `equipment_abilities.json:8646`, `equipment_abilities.json:10708` 等 4 处 |
| 31 | reaction.actions | normal | `on_damage_roll/before_damage` | `damage_roll_mode_override` | 2 | 0 | Q | `equipment_abilities.json:10289`, `equipment_abilities.json:26826` |
| 32 | reaction.actions | normal | `on_damage_roll/before_damage` | `grant_mitigation_tier` | 1 | 0 | Q | `dragon_scale_set.json:545` |
| 33 | reaction.actions | normal | `on_damage_applied/after_damage` | `apply_status` | 8 | 2 | D | `equipment_abilities.json:6991`, `equipment_abilities.json:10769` 等 8 处 |
| 34 | reaction.actions | normal | `on_damage_applied/after_damage` | `consume_status_stacks` | 4 | 0 | D | `equipment_abilities.json:6693`, `equipment_abilities.json:11301` 等 4 处 |
| 35 | reaction.actions | normal | `on_damage_applied/after_damage` | `heal` | 4 | 2 | D | `death_reaper_set.json:322`, `death_reaper_set.json:742` 等 4 处 |
| 36 | reaction.actions | normal | `on_damage_applied/after_damage` | `heal_from_fact` | 1 | 0 | D | `equipment_abilities.json:6835` |
| 37 | reaction.actions | normal | `on_damage_applied/after_damage` | `modify_ability_state` | 5 | 2 | D | `equipment_abilities.json:15745`, `equipment_abilities.json:18881` 等 5 处 |
| 38 | reaction.actions | normal | `on_damage_taken_finalized/after_damage` | `apply_status` | 2 | 1 | D | `equipment_abilities.json:162`, `equipment_abilities.json:1185` |
| 39 | reaction.actions | normal | `on_damage_taken_finalized/after_damage` | `clear_status` | 1 | 0 | D | `flame_mage_set.json:591` |
| 40 | reaction.actions | normal | `on_damage_taken_finalized/after_damage` | `heal` | 1 | 0 | D | `equipment_abilities.json:140` |
| 41 | reaction.actions | normal | `on_damage_taken_finalized/after_damage` | `heal_from_fact` | 1 | 0 | D | `flame_mage_set.json:564` |
| 42 | reaction.actions | normal | `on_damage_taken_finalized/after_damage` | `modify_ability_state` | 2 | 0 | D | `equipment_abilities.json:222`, `equipment_abilities.json:922` |
| 43 | reaction.actions | normal | `on_damage_taken_finalized/after_damage` | `trigger_skill` | 1 | 0 | D | `equipment_abilities.json:907` |
| 44 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `apply_status` | 17 | 8 | G | `blood_knight_set.json:958`, `blood_knight_set.json:3139` 等 17 处 |
| 45 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `clear_status` | 4 | 0 | G | `equipment_abilities.json:336`, `equipment_abilities.json:1245` 等 4 处 |
| 46 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `consume_status_stacks` | 4 | 0 | G | `blood_knight_set.json:1991`, `blood_knight_set.json:2252` 等 4 处 |
| 47 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `consume_summoned_units` | 1 | 0 | G | `equipment_abilities.json:21342` |
| 48 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `deal_damage` | 7 | 4 | G | `blood_knight_set.json:2106`, `blood_knight_set.json:2179` 等 7 处 |
| 49 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `heal` | 3 | 3 | G | `blood_knight_set.json:1857`, `blood_knight_set.json:1924` 等 3 处 |
| 50 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `heal_from_fact` | 2 | 1 | G | `blood_knight_set.json:2367`, `death_reaper_set.json:530` |
| 51 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `mark_target` | 3 | 0 | G | `death_reaper_set.json:1367`, `equipment_abilities.json:5041` 等 3 处 |
| 52 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `modify_ability_state` | 11 | 1 | G | `equipment_abilities.json:15582`, `equipment_abilities.json:24219` 等 11 处 |
| 53 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `modify_action_points` | 2 | 0 | G | `equipment_abilities.json:13395`, `equipment_abilities.json:13465` |
| 54 | reaction.actions | normal | `on_granted_skill_used/after_skill` | `summon_units` | 1 | 0 | G | `equipment_abilities.json:12646` |
| 55 | reaction.actions | normal | `on_kill/after_kill` | `apply_status` | 2 | 0 | K | `equipment_abilities.json:3446`, `equipment_abilities.json:13296` |
| 56 | reaction.actions | normal | `on_kill/after_kill` | `consume_status_stacks` | 2 | 1 | K | `equipment_abilities.json:19283`, `equipment_abilities.json:19296` |
| 57 | reaction.actions | normal | `on_kill/after_kill` | `immediate_weapon_attack` | 2 | 0 | K | `equipment_abilities.json:17367`, `equipment_abilities.json:20096` |
| 58 | reaction.actions | normal | `on_kill/after_kill` | `loot_quantity_multiplier` | 1 | 0 | K | `equipment_abilities.json:3235` |
| 59 | reaction.actions | normal | `on_kill/after_kill` | `modify_ability_state` | 1 | 0 | K | `equipment_abilities.json:16562` |
| 60 | reaction.actions | normal | `on_kill/after_kill` | `modify_action_points` | 1 | 0 | K | `equipment_abilities.json:7807` |
| 61 | reaction.actions | normal | `on_kill/after_kill` | `schedule_area_effect` | 1 | 0 | K | `equipment_abilities.json:8418` |
| 62 | reaction.actions | normal | `on_kill/after_kill` | `summon_units` | 1 | 0 | K | `equipment_abilities.json:21184` |
| 63 | reaction.actions | normal | `on_kill/after_kill` | `trigger_skill` | 1 | 0 | K | `equipment_abilities.json:4967` |
| 64 | reaction.actions | normal | `on_target_mark_expired/after_status_expired` | `trigger_skill` | 1 | 0 | M | `equipment_abilities.json:6004` |
| 65 | outcome_table.entries.actions | normal | `on_hit/after_hit` | `apply_status` | 12 | 0 | H | `equipment_abilities.json:22383`, `equipment_abilities.json:22429` 等 12 处 |
| 66 | outcome_table.entries.actions | normal | `on_hit/after_hit` | `deal_damage` | 8 | 6 | H | `equipment_abilities.json:22170`, `equipment_abilities.json:22243` 等 8 处 |
| 67 | fatal_intercepts.success_actions | normal | — | `apply_status` | 1 | 0 | F | `equipment_abilities.json:1950` |
| 68 | fatal_intercepts.success_actions | normal | — | `trigger_skill` | 3 | 0 | F | `equipment_abilities.json:1492`, `equipment_abilities.json:1996` 等 3 处 |

所有生产 action 的 `roll_gate` 均为 null（0/326）。

### 3.3 reaction 级门禁与字段

| 字段 | trigger / timing | 数量 | 证据 |
|---|---|---:|---|
| reaction `roll_gate` 非 null | `on_hit/after_hit` | 4 | `equipment_abilities.json:9136`, `equipment_abilities.json:11461` 等 4 处 |
| `outcome_table` 非 null | `on_hit/after_hit` | 1 | `equipment_abilities.json:22124` |
| `once_scope=turn` | `on_hit/after_hit` | 4 | `equipment_abilities.json:3533`, `equipment_abilities.json:10499` 等 4 处 |
| `cooldown_tu>0` | `on_damage_applied/after_damage` | 3 | `death_reaper_set.json:139`, `death_reaper_set.json:559` 等 3 处 |
| `cooldown_tu>0`、`radius>0`、`target_team_filter=enemy` | `on_unit_enter_radius/after_unit_enter` | 1 | `death_reaper_set.json:1567` |
| `projected_effect_categories` 非空 | `on_hit/after_hit` | 5 | `equipment_abilities.json:11577`, `equipment_abilities.json:11625` 等 5 处 |
| `requires_player_confirmation=true` | — | 0 | — |
| fatal intercept `roll_gate` 非 null | —（intercept 仲裁） | 2 | `equipment_abilities.json:939`, `equipment_abilities.json:1463` |

以上结果复核了方案中“收紧不会误拒现有内容”的结论：授予技能、AttackCheck、TurnEnd 的 reaction 都没有 gate 或 outcome，fatal success 都没有 condition 或 gate，world effect 为空。

### 3.4 各容器中的 condition 叶子与 fact

`(mode=any)` 和 `(negate=true)` 的统计包含嵌套子组。“主体/比较/对侧”中，`∅` 表示 `subject` 为空，“对侧”表示 compare 另一侧是 literal 还是 fact。三个求值域在源码中支持的叶子与 fact 如下：

- **reaction 域**（`BattleEquipmentAbilityConditionEvaluator.cs`）：三种叶子都支持（219–244），未知 kind 返回 false（245）。fact 共 43 个，即 41 个词汇项加 `effect_categories`、`damage_origin_kind` 两个 runtime-only 项，分支位置见 4.3。
- **availability 域**（`EquipmentAbilityUsageRuntime.cs:147-218`）：
  - `has_equipment_tag` 与 `has_status` 只接受主体 `""`/`source`/`self`/`holder`。
  - `compare_fact contains` 只支持 `battle_environment_tag`（181–191）。
  - 整数比较只支持 `current_tu`、`hp_percent_bp`、`equipment_ability_state`、`status_stacks`、`source_status_total_stacks`、`summoned_unit_count`（271–349），其余 fact 返回 false。
- **overlay 域**（`EquipmentWeaponProfileOverlayService.cs:283-295`）：只支持 `has_equipment_tag`。

生产内容使用的叶子和 fact 都在所在求值域的支持范围内。overlay 在生产中没有实例。world effect 条件组在生产中为 0，表中没有对应行。

| 容器 | 叶子 | fact | 主体/比较/对侧 | 数量 | 证据 |
|---|---|---|---|---:|---|
| `granted_actions.availability_conditions` | `(negate=true)` | — | — | 2 | `equipment_abilities.json:1552`, `equipment_abilities.json:11360` |
| `granted_actions.availability_conditions` | `compare_fact` | `battle_environment_tag` | source/contains/literal | 1 | `storm_walker_set.json:355` |
| `granted_actions.availability_conditions` | `compare_fact` | `current_tu` | ∅/gte/literal | 1 | `equipment_abilities.json:27400` |
| `granted_actions.availability_conditions` | `compare_fact` | `equipment_ability_state` | source/gte/literal | 4 | `equipment_abilities.json:25656`, `equipment_abilities.json:25771` 等 4 处 |
| `granted_actions.availability_conditions` | `compare_fact` | `hp_percent_bp` | source/lte/literal | 4 | `blood_knight_set.json:1025`, `equipment_abilities.json:476` 等 4 处 |
| `granted_actions.availability_conditions` | `compare_fact` | `source_status_total_stacks` | source/gte/literal | 2 | `equipment_abilities.json:24395`, `equipment_abilities.json:24510` |
| `granted_actions.availability_conditions` | `compare_fact` | `status_stacks` | source/gte/literal | 2 | `blood_knight_set.json:2024`, `blood_knight_set.json:2285` |
| `granted_actions.availability_conditions` | `compare_fact` | `summoned_unit_count` | source/gte/literal | 1 | `equipment_abilities.json:21465` |
| `granted_actions.availability_conditions` | `has_equipment_tag` | — | source/body, source/main_hand | 2 | `equipment_abilities.json:1556`, `equipment_abilities.json:11364` |
| `granted_actions.availability_conditions` | `has_status` | — | source:frost_warden_dragon_form | 1 | `frost_warden_set.json:918` |
| `outcome_table.entries.actions › action.condition_group` | `(mode=any)` | — | — | 4 | `equipment_abilities.json:22268`, `equipment_abilities.json:22625` 等 4 处 |
| `outcome_table.entries.actions › action.condition_group` | `compare_fact` | `status_stacks` | target/gte/literal | 12 | `equipment_abilities.json:22199`, `equipment_abilities.json:22272` 等 12 处 |
| `reaction.actions › action.condition_group` | `(mode=any)` | — | — | 15 | `blood_knight_set.json:583`, `blood_knight_set.json:861` 等 15 处 |
| `reaction.actions › action.condition_group` | `(negate=true)` | — | — | 11 | `blood_knight_set.json:314`, `blood_knight_set.json:553` 等 11 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `attribute_value` | target/eq/literal, target/gte/literal, target/lte/literal | 10 | `equipment_abilities.json:5220`, `equipment_abilities.json:5259` 等 10 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `battle_environment_tag` | source/contains/literal, ∅/contains/literal | 15 | `equipment_abilities.json:13615`, `equipment_abilities.json:13654` 等 15 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `creature_type_tags` | target/contains/literal | 13 | `blood_knight_set.json:2400`, `blood_knight_set.json:2439` 等 13 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `equipment_ability_state` | source/eq/literal, source/gte/literal, source/lt/literal | 11 | `equipment_abilities.json:17454`, `equipment_abilities.json:19128` 等 11 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `hp_percent_bp` | source/gt/literal, source/lte/literal, target/gt/literal, target/lte/literal | 12 | `blood_knight_set.json:473`, `blood_knight_set.json:512` 等 12 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `nearby_enemy_count` | source/eq/literal, source/gte/literal | 4 | `equipment_abilities.json:26955`, `equipment_abilities.json:27014` 等 4 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `nearby_unit_count` | source/gte/literal | 3 | `equipment_abilities.json:19722`, `equipment_abilities.json:19781` 等 3 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `skill_damaged_target_count` | ∅/gte/literal | 6 | `equipment_abilities.json:3799`, `equipment_abilities.json:3890` 等 6 处 |
| `reaction.actions › action.condition_group` | `compare_fact` | `skill_killed_target_count` | ∅/gte/literal | 1 | `equipment_abilities.json:18290` |
| `reaction.actions › action.condition_group` | `compare_fact` | `status_stacks` | source/gte/literal, target/gte/literal | 23 | `blood_knight_set.json:1880`, `blood_knight_set.json:1947` 等 23 处 |
| `reaction.actions › action.condition_group` | `has_status` | — | source:blood_knight_blood_frenzy, source:death_reaper_body_kill_heal_active, source:death_reaper_set_kill_heal_active, source:phoenix_form_golden | 10 | `blood_knight_set.json:318`, `blood_knight_set.json:359` 等 10 处 |
| `reaction.condition_group` | `(mode=any)` | — | — | 16 | `blood_knight_set.json:121`, `blood_knight_set.json:1200` 等 16 处 |
| `reaction.condition_group` | `(negate=true)` | — | — | 18 | `blood_knight_set.json:121`, `blood_knight_set.json:1200` 等 18 处 |
| `reaction.condition_group` | `compare_fact` | `attribute_value` | source/lt/literal | 2 | `equipment_abilities.json:12247`, `equipment_abilities.json:14664` |
| `reaction.condition_group` | `compare_fact` | `battle_environment_tag` | source/contains/literal, ∅/contains/literal | 7 | `equipment_abilities.json:9410`, `equipment_abilities.json:10170` 等 7 处 |
| `reaction.condition_group` | `compare_fact` | `body_size` | source/gte/literal, target/gte/literal | 4 | `equipment_abilities.json:12060`, `equipment_abilities.json:13997` 等 4 处 |
| `reaction.condition_group` | `compare_fact` | `creature_type_tags` | target/contains/literal | 56 | `blood_knight_set.json:125`, `blood_knight_set.json:164` 等 56 处 |
| `reaction.condition_group` | `compare_fact` | `critical_hit` | ∅/eq/literal | 5 | `equipment_abilities.json:5158`, `equipment_abilities.json:9689` 等 5 处 |
| `reaction.condition_group` | `compare_fact` | `current_action_points` | target/gte/literal, target/lte/literal | 2 | `equipment_abilities.json:2693`, `equipment_abilities.json:2837` |
| `reaction.condition_group` | `compare_fact` | `damage_tag` | source/eq/literal | 1 | `equipment_abilities.json:1061` |
| `reaction.condition_group` | `compare_fact` | `equipment_ability_state` | source/eq/literal, source/gte/literal | 12 | `equipment_abilities.json:94`, `equipment_abilities.json:861` 等 12 处 |
| `reaction.condition_group` | `compare_fact` | `equipment_target_mark_matches` | target/eq/literal | 6 | `blood_knight_set.json:1443`, `death_reaper_set.json:1404` 等 6 处 |
| `reaction.condition_group` | `compare_fact` | `equipment_target_mark_stacks` | ∅/gte/literal | 1 | `equipment_abilities.json:20996` |
| `reaction.condition_group` | `compare_fact` | `expired_target_mark_matches` | target/eq/literal | 1 | `equipment_abilities.json:5958` |
| `reaction.condition_group` | `compare_fact` | `hp_before` | target/lte/fact | 3 | `death_reaper_set.json:151`, `death_reaper_set.json:571` 等 3 处 |
| `reaction.condition_group` | `compare_fact` | `hp_before_percent_bp` | source/gt/literal | 1 | `equipment_abilities.json:783` |
| `reaction.condition_group` | `compare_fact` | `hp_damage` | source/gt/literal, target/gt/literal, target/lte/fact, ∅/gt/literal, ∅/gte/literal | 20 | `blood_knight_set.json:80`, `blood_knight_set.json:1159` 等 20 处 |
| `reaction.condition_group` | `compare_fact` | `hp_percent_bp` | source/lt/literal, source/lte/literal, target/eq/literal, target/gt/literal, target/lt/literal, target/lte/literal | 11 | `blood_knight_set.json:2861`, `death_reaper_set.json:1193` 等 11 处 |
| `reaction.condition_group` | `compare_fact` | `is_equipment_generated` | source/eq/literal | 2 | `equipment_abilities.json:705`, `equipment_abilities.json:1100` |
| `reaction.condition_group` | `compare_fact` | `is_opposing_faction` | source/eq/literal | 1 | `flame_mage_set.json:479` |
| `reaction.condition_group` | `compare_fact` | `is_self_damage` | source/eq/literal | 3 | `equipment_abilities.json:744`, `equipment_abilities.json:1139` 等 3 处 |
| `reaction.condition_group` | `compare_fact` | `kill_source_binding_matches` | ∅/eq/literal | 1 | `equipment_abilities.json:4921` |
| `reaction.condition_group` | `compare_fact` | `kill_source_equipment_instance_matches` | ∅/eq/literal | 5 | `equipment_abilities.json:4882`, `equipment_abilities.json:7761` 等 5 处 |
| `reaction.condition_group` | `compare_fact` | `kill_source_is_attack` | ∅/eq/literal | 5 | `equipment_abilities.json:4843`, `equipment_abilities.json:7722` 等 5 处 |
| `reaction.condition_group` | `compare_fact` | `nearby_ally_count` | source/eq/literal, source/gte/literal, source/lt/literal, target/gte/literal, target/lt/literal | 6 | `equipment_abilities.json:12468`, `equipment_abilities.json:12541` 等 6 处 |
| `reaction.condition_group` | `compare_fact` | `nearby_unit_count` | source/gte/literal, source/lt/literal | 4 | `equipment_abilities.json:19928`, `equipment_abilities.json:20050` 等 4 处 |
| `reaction.condition_group` | `compare_fact` | `raw_damage` | source/gt/literal | 2 | `equipment_abilities.json:666`, `equipment_abilities.json:1022` |
| `reaction.condition_group` | `compare_fact` | `save_tag` | ∅/eq/literal | 1 | `dragon_scale_set.json:499` |
| `reaction.condition_group` | `compare_fact` | `skill_damaged_target_count` | ∅/gte/literal | 1 | `equipment_abilities.json:9811` |
| `reaction.condition_group` | `compare_fact` | `skill_id` | source/eq/literal | 4 | `flame_mage_set.json:326`, `frost_warden_set.json:695` 等 4 处 |
| `reaction.condition_group` | `compare_fact` | `skill_unmoved_target_count` | ∅/gte/literal | 1 | `equipment_abilities.json:9850` |
| `reaction.condition_group` | `compare_fact` | `status_stacks` | skill_target/gte/literal, source/gte/literal, source/lt/literal, target/gte/literal, target/lt/literal | 36 | `equipment_abilities.json:2654`, `equipment_abilities.json:2798` 等 36 处 |
| `reaction.condition_group` | `compare_fact` | `summoned_unit_count` | source/gte/literal | 1 | `equipment_abilities.json:21546` |
| `reaction.condition_group` | `compare_fact` | `unit_distance` | source/lte/literal | 1 | `equipment_abilities.json:11729` |
| `reaction.condition_group` | `compare_fact` | `weapon_item_tags` | source/contains/literal | 1 | `frost_warden_set.json:120` |
| `reaction.condition_group` | `compare_fact` | `weapon_profile_kind` | source/eq/literal | 2 | `frost_warden_set.json:81`, `frost_warden_set.json:268` |
| `reaction.condition_group` | `compare_fact` | `weapon_range_type` | source/eq/literal, target/eq/literal | 20 | `blood_knight_set.json:41`, `blood_knight_set.json:412` 等 20 处 |
| `reaction.condition_group` | `has_equipment_tag` | — | target/body, target/off_hand | 3 | `equipment_abilities.json:9101`, `equipment_abilities.json:9147` 等 3 处 |
| `reaction.condition_group` | `has_status` | — | source:cowardice_counter_ready, source:death_reaper_reaper_manifest, source:dragon_scale_dragon_blood_boil, source:flame_mage_ring_2_ready, source:frost_warden_dragon_form, source:phoenix_form_ember, source:phoenix_form_golden, target:blood_knight_bloodletting, target:frightened | 11 | `blood_knight_set.json:2900`, `death_reaper_set.json:1581` 等 11 处 |

生产内容使用了 39 个 fact。词汇表中的 41 个里，`skill_moved_target_count` 和 `entered_unit_id` 没有生产使用；runtime-only 的 `effect_categories` 和 `damage_origin_kind` 也不在生产 JSON 中。

### 3.5 嵌套 fact query

| 读取位置（use-site） | fact | 数量 | JSON 证据 | runtime 读取 |
|---|---|---:|---|---|
| `heal_from_fact.amount_fact`（H，`on_hit/after_hit`） | `hp_damage`（∅） | 3 | `blood_knight_set.json:295`, `blood_knight_set.json:336`, `equipment_abilities.json:16625` | `BattleEquipmentAbilityRuntimeService.cs:2586-2602` → `BattleEquipmentDirectEffectActionResolver.cs:225-231`，上下文为 `FromAfterHit`（2598） |
| `heal_from_fact.amount_fact`（H，`on_hit/after_hit`） | `equipment_ability_state`（source，state_key） | 1 | `equipment_abilities.json:17431` | 同上 |
| `heal_from_fact.amount_fact`（D） | `hp_damage`（∅ 1：`on_damage_applied`；source 1：`on_damage_taken_finalized`） | 2 | `equipment_abilities.json:6840`, `flame_mage_set.json:569` | D 分支 1580 起，上下文为 `FromDamageApplied`（1303） |
| `heal_from_fact.amount_fact`（G） | `skill_hp_damage_dealt`（∅） | 2 | `blood_knight_set.json:2372`, `death_reaper_set.json:535` | G 分支 1881 起，上下文为 `FromGrantedSkillUsed`（1694） |
| `add_damage_dice.payload.dice.terms[].count_bonus_fact`（Q） | `equipment_ability_state`（source，state_key） | 1 | `equipment_abilities.json:16840` | `BattleEquipmentDirectEffectActionResolver.cs:799-807`（`BuildBonusDamageDiceResults` 780–855） |
| `compare_fact.left/right` | 见 3.4 | — | — | reaction 与 availability 两套求值器 |

其余骰子（roll gate、outcome roll、fatal recovery、movement trail、ranged、overlay dice、summon 骰子、`deal_damage`/`heal` 骰子）在生产中没有非 null 的 `count_bonus_fact`。

### 3.6 事件 fact 与各 lane 的 fact context

同一 `(trigger,timing)` 下，不同 kind 走不同 lane，各 lane 构造的 `EquipmentAbilityFactContext` 并不相同。事件 fact 是 `hp_damage`、`raw_damage`、`hp_before`、`hp_before_percent_bp`、`critical_hit`、`damage_tag`、`is_equipment_generated`、`is_self_damage`、`skill_*`、`kill_source_*`、`expired_target_mark_matches`、`skill_id`、`save_tag`、`effect_categories`、`damage_origin_kind`、`entered_unit_id` 这类只来自事件上下文的值，在没有捕获它们的 lane 中读到的是默认值（0、空串或 false）。工厂定义见 `BattleEquipmentAbilityRuntimeService.cs:82-251`。

| lane（工厂调用点） | 工厂 | 捕获的事件字段（`current_tu` 均有） |
|---|---|---|
| Q `on_hit/before_hit`：攻击骰修正、暴击覆盖、攻防修正（`BattleEquipmentAttackModifierResolver.cs:227/297/406/476`）、召唤攻击骰（`BattleEquipmentSummonResolver.cs:63`） | `FromBattleState` | 无 |
| Q `on_hit/after_hit` 附伤与 linked set（`BattleEquipmentAttackModifierResolver.cs:741`、`BattleEquipmentDirectEffectActionResolver.cs:462/613`） | `FromBonusDamageDice` | critical_hit |
| Q `on_damage_roll/before_damage` 附伤（`BattleEquipmentAttackModifierResolver.cs:794`） | `FromDirectDamage` | critical_hit、skill_id、save_tag、effect_categories、damage_origin_kind |
| Q 伤害骰模式（868/895） | `FromDamageRollMode` | critical_hit |
| Q 减伤（930） | `FromDamageReduction` | critical_hit |
| Q 减免档位（1018） | `FromMitigationTier` | skill_id、save_tag、effect_categories、damage_origin_kind |
| H（`BattleEquipmentAbilityRuntimeService.cs:777/835/1004/1219/2515`） | `FromAfterHit` | critical_hit、hp_damage（取 `WeaponHpDamage`）、skill_id、damage_origin_kind、entered_unit_id |
| C（870） | `FromAttackCheck` | critical_hit |
| T（1054/1081/1089/1111） | `FromBattleState` | 无 |
| D（1303） | `FromDamageApplied` | raw_damage、hp_damage、hp_before、damage_tag、is_equipment_generated、is_self_damage |
| G（1694） | `FromGrantedSkillUsed` | skill_* 五项、skill_id |
| K（2082/2112/2139） | `FromOnKill` | kill provenance |
| M（`BattleEquipmentTargetMarkResolver.cs:485/532/551`） | `FromTargetMarkExpired` | expired mark |

逐个 action 核对了生产 reaction 条件、action 条件和嵌套 payload query 中的事件 fact（`scan_lane_fact_capture.py`），**没有发现**某个事件 fact 落在不捕获它的 lane 上。生产内容实际用到的事件 fact 与 lane 的对应关系如下：

- Q `on_hit/after_hit` 附伤：只用 `critical_hit`。
- Q `on_damage_roll` 附伤：只用 `skill_id`。
- Q 减免档位：只用 `save_tag`。
- 其他事件 fact 都落在 H、D、G、K、M 中捕获它们的 lane 上。

schema 与 validator 不检查这种对应关系。例如在 `damage_reduction` 的条件里写 `hp_damage`，可以通过发布，但条件永远读到 0。这是阶段 3a fact use-site/lane 合同需要覆盖的部分。

### 3.7 与方案“当前分派支持表”比对

validator 不按 kind×lane 校验：

- `ValidateAction`（`EquipmentAbilityBindingValidator.cs:842-974`）只检查 spec 是否存在（854）、payload 类型和 state access。
- `trigger` 参数只用于 `add_damage_dice` 的 `inherit_primary` 规则（883–890）。
- trigger 与 timing 的配对由 `BuildTriggerTimingSpecs`（`EquipmentAbilityBuiltInHandlerSpecs.cs:158-253`）限定为 13 对，经 `ValidateTriggerTiming`（`EquipmentAbilityBindingValidator.cs:1893-1913`）校验。

下表列出这 13 对与 27 个 kind 组成的 reaction actions 矩阵。lane 由源码入口过滤和分派分支确定：

- `on_hit/before_hit` 的 Q：`BattleEquipmentAttackModifierResolver.cs:221-222/291-292/400-401/470-471`，`BattleEquipmentSummonResolver.cs:57-58`。
- `on_hit/after_hit` 的 H：`ResolveAfterHit` 771–772；附伤 Q：`BattleEquipmentAttackModifierResolver.cs:734-736`。
- `on_attack_hit/after_hit`：829–830。
- C：880–881。
- `on_hit_received/after_hit_received`：998–999。
- T：1048–1049。
- `on_unit_enter_radius/after_unit_enter`：1199–1200。
- D：1269/1276/1322–1323。
- G：1707–1708。
- K：2076–2077。
- M：`BattleEquipmentTargetMarkResolver.cs:479-480`。
- `on_damage_roll/before_damage` 的 Q：`BattleEquipmentAttackModifierResolver.cs:804-805/862-863/942-943/1030-1031`。

各 lane 的 kind 分支行号见 4.1。

列编号：1 `on_hit/before_hit`，2 `on_hit/after_hit`，3 `on_attack_hit/after_hit`，4 `on_hit_received/after_hit_received`，5 `on_unit_enter_radius/after_unit_enter`，6 `on_attack_check/after_attack_check`，7 `on_turn_end/after_turn`，8 `on_damage_roll/before_damage`，9 `on_damage_applied/after_damage`，10 `on_damage_taken_finalized/after_damage`，11 `on_granted_skill_used/after_skill`，12 `on_kill/after_kill`，13 `on_target_mark_expired/after_status_expired`。● 表示生产使用，— 表示 validator 接受但没有实际 lane（动作被静默跳过）。

| kind | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 13 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `add_damage_dice` | — | Q● | — | — | H‡ | — | — | Q● | — | — | — | — | — |
| `attack_roll_bonus` | Q● | — | — | — | — | — | — | — | — | — | — | — | — |
| `attack_roll_advantage` | Q● | — | — | — | — | — | — | — | — | — | — | — | — |
| `critical_hit_override` | Q● | — | — | — | — | — | — | — | — | — | — | — | — |
| `attack_defense_modifier` | Q● | — | — | — | — | — | — | — | — | — | — | — | — |
| `summoned_unit_attack_roll_modifier` | Q● | — | — | — | — | — | — | — | — | — | — | — | — |
| `damage_roll_mode_override` | — | — | — | — | — | — | — | Q● | — | — | — | — | — |
| `damage_reduction` | — | — | — | — | — | — | — | Q● | — | — | — | — | — |
| `grant_mitigation_tier` | — | — | — | — | — | — | — | Q● | — | — | — | — | — |
| `deal_damage` | — | H● | H | H● | H | — | — | — | — | — | G● | — | — |
| `heal` | — | H | H● | H | H | — | — | — | D● | D● | G● | — | — |
| `heal_from_fact` | — | H● | H | H | H | — | — | — | D● | D● | G● | — | — |
| `apply_status` | — | H● | H | H● | H | — | — | — | D● | D● | G● | K● | — |
| `clear_status` | — | H● | H | H | H | — | — | — | D | D● | G● | — | — |
| `consume_status_stacks` | — | H● | H● | H | H | C● | T● | — | D● | D | G● | K● | — |
| `modify_ability_state` | — | H+Q†● | H | H | H | C | T● | — | D● | D● | G● | K● | — |
| `modify_action_points` | — | H● | H | H | H | — | — | — | — | — | G● | K● | — |
| `mark_target` | — | H● | H | H | H | — | — | — | — | — | G● | — | — |
| `trigger_skill` | — | H● | H | H | H● | — | — | — | D | D● | — | K● | M● |
| `equipment_durability_damage` | — | H● | H | H | H | — | — | — | — | — | — | — | — |
| `apply_battle_terrain_effect_after_check` | — | H● | H | H | H | — | — | — | — | — | — | — | — |
| `apply_edge_feature` | — | H● | H | H | H | — | — | — | — | — | — | — | — |
| `summon_units` | — | — | — | — | — | — | — | — | — | — | G● | K● | — |
| `consume_summoned_units` | — | — | — | — | — | — | — | — | — | — | G● | — | — |
| `immediate_weapon_attack` | — | — | — | — | — | — | — | — | — | — | — | K● | — |
| `loot_quantity_multiplier` | — | — | — | — | — | — | — | — | — | — | — | K● | — |
| `schedule_area_effect` | — | — | — | — | — | — | — | — | — | — | — | K● | — |

统计：

- reaction actions：351 格中 102 格有 lane，**249 格 validator 接受但没有实际 lane**。生产的 62 个组合都落在有 lane 的格子里，与方案“未发现落在已知路径之外的组合”一致。
- outcome entries actions：只有 `ResolveActions` 经 `CollectReactionActions` 读取 outcome。因此只有列 2–5 的 H kind 有 lane（3×13 + 14 = 53 格），其余 298 格没有 lane：
  - 列 1、6–13 的 outcome 表整体被忽略：C 902、T 1070、D 1352、G 1721、K 2115、M `BattleEquipmentTargetMarkResolver.cs:535` 以及各 Q 收集器都只遍历 `reaction.Actions`。
  - 列 2–4 中 outcome 内的 `add_damage_dice` 也没有 lane。H 被调用方关掉（`BattleDamageResolver.cs:1025/1090/1106` 置 `ApplyDamageDiceActions=false`），Q 只读 `reaction.Actions`（`BattleEquipmentDirectEffectActionResolver.cs:451`，`HasAddDamageDiceAction` 867–880）。
- world effect actions：普通 binding 的 351 格全部没有 lane，status-activated binding 由 validator 拒绝。
- fatal success actions：`apply_status`、`trigger_skill` 两种为 F，其余 kind 由 validator 拒绝。

逐 kind 与方案支持表的差异如下。方案表未写 trigger/timing，下面的“一致”指 lane 字母一致。

| kind | 方案表 | 源码实际 | 判定 |
|---|---|---|---|
| `add_damage_dice` | Q、H（有防重门禁） | 分两种情况：<br>• Q 分两条：列 2 为 `CollectBonusDamageDiceOnHit`（`BattleEquipmentAttackModifierResolver.cs:710-771` → `BattleEquipmentDirectEffectActionResolver.cs:442-535`，消费 once_scope、check/commit cooldown，并执行 linked set）；列 8 为 `CollectBonusDamageDiceForEffect`（773–842 → 540–593，纯查询，不消费 once_scope）。<br>• H 分支（`BattleEquipmentAbilityRuntimeService.cs:2551-2559`）只在 `ApplyDamageDiceActions=true` 时执行。该值默认 true（`BattleEquipmentAbilityReactionContracts.cs:12`），只有进入半径 context（1243–1250）沿用默认值，列 2–4 的三个调用方都置 false | 补充：H 只在列 5 生效（H‡），列 3、4 没有任何 lane |
| `modify_ability_state` | H、C、T、D、G、K | 方案所列 lane 都在；另有 Q†：`ResolveBonusDamageLinkedSetStateActions`（`BattleEquipmentDirectEffectActionResolver.cs:595-641`），在同一 reaction 产出附伤后执行 `operation=set` 的状态写入（606–608） | **方案表遗漏**。生产 `binding.weapon.sword.eternity_edge.time_loop`（`equipment_abilities.json:19401` 的 reaction，action 在 19490）同时走 Q† 与 H（H 在 2672–2684 再执行一次） |
| `attack_roll_bonus`、`attack_roll_advantage`、`critical_hit_override`、`attack_defense_modifier`、`summoned_unit_attack_roll_modifier` | Q | 仅列 1 | 一致；合同需写明 trigger/timing |
| `damage_roll_mode_override`、`damage_reduction`、`grant_mitigation_tier` | Q | 仅列 8 | 一致；同上 |
| `deal_damage`、`mark_target` | H、G | H（列 2–5）、G | 一致 |
| `heal`、`heal_from_fact`、`clear_status` | H、D、G | H、D（列 9、10）、G | 一致 |
| `apply_status` | H、D、G、K、F | 同左 | 一致 |
| `modify_action_points` | H、G、K | 同左 | 一致 |
| `apply_battle_terrain_effect_after_check`、`apply_edge_feature`、`equipment_durability_damage` | H | 同左 | 一致 |
| `consume_status_stacks` | H、C、T、D、G、K | 同左 | 一致 |
| `trigger_skill` | H、D、K、M、F | 同左（G 没有分支） | 一致 |
| `summon_units` / `consume_summoned_units` | G、K / G | 同左 | 一致 |
| `immediate_weapon_attack`、`loot_quantity_multiplier`、`schedule_area_effect` | K | K。loot 的倍率在 K 中收集（2164），由 `BattleEquipmentAttackModifierResolver.cs:1261-1321` 应用 | 一致 |

以上内容需要在阶段 1 合同中按 lane 登记，不按 kind 粗分：

- D 的 preview 条件分支另有能力区分：1416–1433 对 `trigger_skill` 做投影；1436–1441 把 5 个 kind 判为 supported；1456–1458 给 `modify_ability_state` 一个专用的 unsupported reason。
- `apply_edge_feature` 与 `add_damage_dice` 在 H 中跳过 once_scope（`ActionConsumesOnceScopeItself` 2457–2461）。

## 4. kind 与 fact 读取点（交付物 2）

### 4.1 action `Definition.Kind`：生产 runtime

`EquipmentAbilityActionDefinition.Kind` 的类型是 `StringName`（`EquipmentAbilityRuntimeDefinitions.cs:389`）。reaction 的 `Trigger`/`Timing` 已经是 enum（250–251），不在本清单内。runtime 中所有 wire 常量都定义在主 service 的 `BattleEquipmentAbilityRuntimeService.cs:333-370`，共 27 个 `StringName` 常量，跨文件使用的 11 个为 `internal`：

- AddDamageDice
- AttackRollBonus、AttackRollAdvantage、CriticalHitOverride、AttackDefenseModifier
- DamageRollModeOverride、DamageReduction、GrantMitigationTier
- ModifyAbilityState、TriggerSkill、SummonedUnitAttackRollModifier

| 文件 | 方法（起始行） | 比较行 | kind | 类别 |
|---|---|---|---|---|
| `BattleEquipmentAbilityRuntimeService.cs` | `ResolveAttackCheck`（861） | 942、956 | modify_ability_state、consume_status_stacks | C 分派 |
| 同上 | `ResolveTurnEnd`（1033） | 1117、1131 | 同上 | T 分派 |
| 同上 | `ResolveFinalizedDamageReaction`（1281），preview 条件分支 | 1416、1437、1438、1439、1440、1441、1456 | trigger_skill；apply_status、heal_from_fact、heal、consume_status_stacks、clear_status；modify_ability_state | D preview 能力判断 |
| 同上 | 同上，执行分支 | 1467、1501、1529、1565、1580、1597、1622 | modify_ability_state、apply_status、trigger_skill、clear_status、heal_from_fact、heal、consume_status_stacks | D 分派 |
| 同上 | `ResolveGrantedSkillUsed`（1680） | 1758、1773、1787、1801、1814、1852、1881、1920、1940、1970、1999 | modify_ability_state、mark_target、summon_units、consume_summoned_units、deal_damage、heal、heal_from_fact、modify_action_points、clear_status、apply_status、consume_status_stacks | G 分派 |
| 同上 | `ResolveOnKillActions`（2103） | 2164、2178、2185、2192、2206、2220、2238、2254、2267 | loot_quantity_multiplier、apply_status、schedule_area_effect、summon_units、immediate_weapon_attack、trigger_skill、modify_action_points、modify_ability_state、consume_status_stacks | K 分派 |
| 同上 | `ActionConsumesOnceScopeItself`（2457） | 2459（取局部 `kind`）、2460 | add_damage_dice、apply_edge_feature | H 门禁策略 |
| 同上 | `ResolveActions`（2463） | 2545、2554、2561、2573、2587、2604、2620、2627、2645、2659、2673、2686、2700、2714 | equipment_durability_damage、add_damage_dice、deal_damage、heal、heal_from_fact、mark_target、apply_status、trigger_skill、apply_battle_terrain_effect_after_check、apply_edge_feature、modify_ability_state、modify_action_points、clear_status、consume_status_stacks | H 分派 |
| 同上 | `ResolveFatalInterceptSuccessActions`（3036） | 3054、3082 | apply_status、trigger_skill | F 执行 |
| 同上 | `TryCommitFatalPreviewAttempt`（3421） | 3478、3523 | apply_status、trigger_skill | F preview |
| `BattleEquipmentAttackModifierResolver.cs` | `ResolveCriticalHitOverride`（205） | 238 | critical_hit_override | Q |
| 同上 | `CollectAttackRollBonusActions`（275） | 308 | attack_roll_bonus | Q |
| 同上 | `CollectAttackRollAdvantageActions`（384） | 417 | attack_roll_advantage | Q |
| 同上 | `CollectAttackDefenseModifierActions`（455） | 487 | attack_defense_modifier | Q |
| 同上 | `ResolveDamageRollModeOverride`（843） | 888 | damage_roll_mode_override | Q |
| 同上 | `CollectDamageReductions`（920） | 962 | damage_reduction | Q |
| 同上 | `CollectMitigationTiers`（997） | 1050 | grant_mitigation_tier | Q |
| `BattleEquipmentDirectEffectActionResolver.cs` | `CollectBonusDamageDiceActions`（442） | 455 | add_damage_dice | Q（列 2） |
| 同上 | `CollectBonusDamageDiceForEffectActions`（540） | 553 | add_damage_dice | Q（列 8） |
| 同上 | `ResolveBonusDamageLinkedSetStateActions`（595） | 606 | modify_ability_state | Q† |
| 同上 | `HasAddDamageDiceAction`（867） | 872 | add_damage_dice | Q 预筛（被 `BattleEquipmentAttackModifierResolver.cs:736` 使用） |
| `BattleEquipmentSummonResolver.cs` | `CollectSummonedUnitAttackRollModifierActions` | 74 | summoned_unit_attack_roll_modifier | Q |
| `BattleEquipmentTargetMarkResolver.cs` | `ResolveTargetMarkExpiredActions`（524） | 575 | trigger_skill | M |

合计：

- 主 service 有 58 个比较：52 个 `action.Kind ==`、4 个 `action?.Kind ==`、2 个经局部变量的 `kind ==`。方案正文统计的 56 个就是前两类之和，这里多出的 2 个是 `ActionConsumesOnceScopeItself`。
- 其余 resolver 共 13 个：AttackModifier 7 个、DirectEffect 4 个、Summon 1 个、TargetMark 1 个。

方案指名的其余文件中没有 `Definition.Kind` 读取：

- `BattleEquipmentAreaActionResolver.cs`：只接收 typed payload，0 处。
- `BattleCommandPreviewBridgeService.cs`：0 处，只在 55 行转调 `ResolveGrantedSkillUsed` 做 G 的 preview。
- `BattleEquipmentStatusActionResolver.cs`、`BattleEquipmentAbilityStateResolver.cs`：0 处。

wire id 外流（输出）与常量输出共 11 处，阶段 1 需要改走唯一的 `ToWireId` 映射：

| 位置 | 内容 |
|---|---|
| `BattleEquipmentAbilityRuntimeService.cs:1447`、`1478`、`1642`、`1825`、`1892`、`2024`、`3513`、`3548` | `ActionKind = action.Kind`，写入 preview/结果 DTO |
| `BattleEquipmentSkillTriggerActionResolver.cs:155` | `ActionKind = action?.Kind ?? ""`，后续 164–305 复制到各结果 |
| `BattleEquipmentAbilityRuntimeService.Rescue.cs:118` | origin burst 结果写死 `ActionKind = ActionKindTriggerSkill` |
| `BattleEquipmentTemporalRuntimeService.cs:138` | `ActionKind = "damage_aura"`。这不是 action kind 词汇，但写入同一字段 |

下游消费者：`BattleEquipmentAbilityPreviewProjection.cs:112` 写入 `entry["action_kind"]`；`BattleDamageResolver.Preview.cs:1295` 复制该值，1318 比较两侧的 ActionKind 是否相等。

payload 类型分派不经过 wire 字符串，不属于迁移的硬性范围，但阶段 2 抽取 runner 时需要知道这些位置。它们都只遍历 `reaction.Actions`，不读 outcome entries：

- `BattleSkillExecutionOrchestrator.cs:110-114`：用 `AddDamageDiceActionPayloadDefinition` 判断是否需要做装备伤害区间投影。
- `BattleEquipmentTargetMarkResolver.cs:274`、`606`、`805`、`871`、`891`：按 `MarkTargetActionPayloadDefinition` 查找 mark 配置。
- 主 service 内另有 50 处 `is …PayloadDefinition`，都与上表的 kind 比较成对出现。

### 4.2 condition `Definition.Kind`

`EquipmentAbilityConditionDefinition.Kind` 同为 `StringName`（`EquipmentAbilityRuntimeDefinitions.cs:338`）。

| 文件 | 位置 | 内容 |
|---|---|---|
| `BattleEquipmentAbilityConditionEvaluator.cs` | 常量 37–39 | compare_fact、has_status、has_equipment_tag |
| 同上 | `ConditionGroupReferencesFact` 187 | compare_fact |
| 同上 | `ConditionPasses` 219、226、233 | has_equipment_tag、has_status、compare_fact |
| `EquipmentAbilityUsageRuntime.cs` | `AvailabilityConditionPasses` 158、169、181、193 | 字面量 has_equipment_tag、has_status、compare_fact（contains）、compare_fact（int） |
| `EquipmentWeaponProfileOverlayService.cs` | `OverlayConditionPasses` 290 | 字面量 has_equipment_tag |

### 4.3 `FactId`

`EquipmentAbilityFactQueryDefinition.FactId` 为 `StringName`（`EquipmentAbilityRuntimeDefinitions.cs:371`）。scripts 中只有下列 runtime 文件比较 FactId，另有投影赋值 `EquipmentAbilityDefinitionProjection.cs:899`。

**reaction 域**：`BattleEquipmentAbilityConditionEvaluator.cs`。常量在 40–91（41 个 `Fact*`），另有 2 个字面量。分支如下：

| 值类型 | 方法 | fact → 行 |
|---|---|---|
| int | `TryResolveFactInt` 342–727 | critical_hit 361、current_tu 366、current_action_points 373、kill_source_is_attack 381、kill_source_equipment_instance_matches 390、kill_source_binding_matches 402、hp_damage 413、raw_damage 418、hp_before 423、is_equipment_generated 428、is_self_damage 433、is_opposing_faction 438、skill_damaged_target_count 449、skill_killed_target_count 454、skill_hp_damage_dealt 459、skill_moved_target_count 464、skill_unmoved_target_count 469、body_size 474、attribute_value 482、equipment_ability_state 491、equipment_target_mark_matches/stacks 530–531 与 549、expired_target_mark_matches 557、status_stacks 575、nearby_enemy/unit/ally_count 604–606 与 618/620、unit_distance 626、source_status_total_stacks 633、summoned_unit_count 669、hp_before_percent_bp 698、hp_percent_bp 719（`!=` 不匹配则返回 false） |
| string_name_set | `ResolveFactStringNameSet` 806–847 | creature_type_tags 818、`"weapon_item_tags"` 825（字面量）、battle_environment_tag 836、effect_categories 842（runtime-only） |
| string_name | `ResolveFactStringName` 849–893 | damage_tag 860、skill_id 862、save_tag 864、damage_origin_kind 866（runtime-only）、weapon_range_type 868、entered_unit_id 877、`"weapon_profile_kind"` 881（字面量）；不匹配时退回集合的第一个元素（886–892） |
| 引用检查 | `ConditionGroupReferencesFact` 173–206 | `Left/Right.FactId == factId`（190–191） |

evaluator 共识别 43 个 fact，即 41 个词汇项加 2 个 runtime-only 项。词汇表在 `EquipmentAbilityClosedVocabulary.cs:27-39`。

**间接 FactId 比较**（主 service）：伤害完成 lane 的 raw-only 过滤会把 `FactRawDamage` 传入 `ConditionGroupReferencesFact`，位置在 1316–1318、1326–1328、1375–1378；另有 `ReactionActionsReferenceFact` 1657–1679（1668）。

**availability 域**：`EquipmentAbilityUsageRuntime.cs`。`compare_fact contains` 只判断 `battle_environment_tag`（187–188，同时比较 QueryKind/ValueKind）；`TryResolveAvailabilityFactInt` 255–366 处理 literal 266、current_tu 271、hp_percent_bp 276、equipment_ability_state 287、status_stacks 322、source_status_total_stacks 344、summoned_unit_count 349。全部用字面量比较，没有常量。

**fact 使用位置**：这些地方取 fact 值但不比较 FactId，对应方案中的 HealAmount 与 DiceCountBonus。

- `BattleEquipmentDirectEffectActionResolver.cs:225-231`：amount_fact。
- `BattleEquipmentDirectEffectActionResolver.cs:799-807`：count_bonus_fact。
- `EquipmentWeaponProfileOverlayService.cs:383`：遇到非 null 的 count_bonus_fact 时放弃该骰子。

### 4.4 相邻的 wire 字符串

typed 合同会一并处理下列字段，这里只列入口：

| 字段 | 位置 |
|---|---|
| QueryKind（`fact`/`literal`） | evaluator 常量 92–93，354、359、815、858–881；`EquipmentAbilityUsageRuntime.cs:187-188/266-349` |
| compare 运算符 | evaluator 299（contains）、323（eq）；`CompareInt`（`BattleEquipmentAbilityRuntimeService.cs:3894-3905`，switch lte/lt/gte/gt/eq）；`EquipmentAbilityUsageRuntime.cs:564` |
| 条件组 mode | evaluator 124–126 |
| subject | `ResolveSubject`（`BattleEquipmentAbilityRuntimeService.cs:3907-3926`）；availability 175、228–229 及 `TryResolveAvailabilityFactInt` 内 278–279、324–326 |
| aggregation | `ApplyFactIntAggregation`（evaluator 95–112） |
| ValueKind | evaluator 685（召唤 anchor 复用 ValueKind 作 subject）；`EquipmentAbilityUsageRuntime.cs:188` |

### 4.5 内容层登记（非 runtime，供阶段 4 对照）

方案“新增 kind 成本”表中引用的行号已经漂移，当前位置如下：

| 登记 | 当前位置 | 方案原引用 |
|---|---|---|
| kind → DTO/ImportModel | `EquipmentAbilityPayloadKindCatalog.Actions` 23–53 | 23–58 |
| kind → Definition 与 consumer 元数据 | `EquipmentAbilityBuiltInHandlerSpecs.BuildActionSpecs` 29–156；条件 8–27；trigger/timing 158–253 | 29–156 |
| DTO → ImportModel | `EquipmentAbilityImportGraphMapper.FromDtoActionPayload` 2251–2469；条件 2185 | 2239 起 |
| ImportModel → DTO | `ToDtoActionPayload` 2471–2504；条件 2239 | 2459 起 |
| ImportModel → Definition | `EquipmentAbilityDefinitionProjection.ProjectActionPayload` 460–837；`Kind =` 388（条件）、450（动作）；`FactId =` 899 | 455–808 |
| ImportModel → validator | `EquipmentAbilityBindingValidator.ValidateAction` 842–974；fatal 允许集 1209–1210 用字面量 | 788–916 |
| vocabulary | `EquipmentAbilityClosedVocabulary.cs` 10–50；`EquipmentAbilityImportVocabularyValidator.cs:125-137` | — |

`EquipmentAbilityPayloadValidators.cs:818` 的 `"apply_status"` 只是诊断前缀，不参与分派。

### 4.6 测试：直接构造 Definition 的 fixture（单列）

共 19 个测试文件：action `Kind` 赋值 35 处，condition `Kind` 赋值 14 处，`FactId` 赋值 13 处。其中有 4 处 `FactId` 和 1 处 `Kind` 由辅助方法的参数传入。表中 `RS.` 指 `BattleEquipmentAbilityRuntimeService.`。路径相对 `tests/`。

| 测试文件 | Action.Kind（行:值） | Condition.Kind | FactQuery.FactId |
|---|---|---|---|
| `battle_runtime/ai/run_battle_ai_equipment_granted_skill_regression.cs` | — | 565:compare_fact | 571:hp_percent_bp |
| `battle_runtime/runtime/run_equipment_ability_dispatch_contract_regression.cs` | 1266:参数 `kind`（辅助方法 `Action` 1256；27 次调用传入 modify_ability_state 9、apply_status 8、clear_status 3、consume_status_stacks 2、add_damage_dice 2、apply_battle_terrain_effect_after_check 1、deal_damage 1、apply_edge_feature 1） | 958:compare_fact、1330:has_status | 964:entered_unit_id |
| `battle_runtime/runtime/run_equipment_ability_fact_contract_regression.cs` | 369:apply_status（辅助方法 `Action` 361）、445:RS.ActionKindGrantMitigationTier | 180、337:compare_fact（辅助方法 `TrueLeaf`/`FalseLeaf`/`Compare` 323–350） | 127:summoned_unit_count、165:equipment_ability_state、186:battle_environment_tag、355:参数 `factId`（辅助方法 `IntFact` 351，传入 current_tu、hp_percent_bp、status_stacks、source_status_total_stacks） |
| `battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs` | 162、643、663:trigger_skill；514:clear_status；1272:apply_status（辅助方法 `ApplyStatus` 1265） | — | — |
| `battle_runtime/runtime/run_equipment_attack_hit_reaction_regression.cs` | 677:consume_status_stacks、689:heal、732:apply_status | 663:has_status | — |
| `battle_runtime/runtime/run_equipment_bonus_damage_replacement_regression.cs` | 281:RS.ActionKindAddDamageDice | — | — |
| `battle_runtime/runtime/run_equipment_conditional_mitigation_tier_regression.cs` | 948、1097:RS.ActionKindGrantMitigationTier；1038:damage_reduction | 980、1000、1074:compare_fact | 986:creature_type_tags、1006:save_tag、1080:damage_origin_kind（runtime-only） |
| `battle_runtime/runtime/run_equipment_damage_recovery_regression.cs` | 220:heal_from_fact、235:clear_status | 272:has_status、287:compare_fact（辅助方法 `IntFact` 280） | 227:hp_damage、293:参数 `factId` |
| `battle_runtime/runtime/run_equipment_direct_effect_bonus_dice_regression.cs` | 989、1033、1076:RS.ActionKindAddDamageDice | — | — |
| `battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs` | 472:apply_status | — | — |
| `battle_runtime/runtime/run_equipment_finalized_damage_status_ac_regression.cs` | 430、455:apply_status；478:trigger_skill | 528、553:compare_fact（辅助方法 `IntFact` 520、`StringFact` 546） | 534、559:参数 `factId` |
| `battle_runtime/runtime/run_equipment_heal_attribute_modifier_regression.cs` | 476、491:heal | — | — |
| `battle_runtime/runtime/run_equipment_reaction_cooldown_regression.cs` | 535、577:heal | — | — |
| `battle_runtime/runtime/run_equipment_rescue_regression.cs` | 462:apply_status（行内） | — | — |
| `battle_runtime/runtime/run_equipment_source_bound_status_cleanup_regression.cs` | 1016、1029:apply_status | — | — |
| `battle_runtime/runtime/run_equipment_unit_enter_radius_regression.cs` | 753:apply_status | — | — |
| `battle_runtime/runtime/run_equipment_weapon_profile_overlay_regression.cs` | — | 364:has_equipment_tag | — |
| `battle_runtime/runtime/run_mark_mirror_status_heal_multiplier_regression.cs` | 540:mark_target、588:heal | — | — |
| `battle_runtime/skills/run_combo_strike_presentation_facts_regression.cs` | 276:trigger_skill（行内） | — | — |

另外，有 12 个测试文件构造 ImportModel（`new EquipmentAbility{Action,Condition,FactQuery}ImportModel`）。它们经投影边界转换，不直接写 `Definition.Kind`，不在本表中。

测试中按 wire 字符串读取生产内容或结果的断言共 13 处。迁移时这些断言会随 enum 化一起改动：

| 位置 | 内容 |
|---|---|
| `battle_runtime/runtime/run_bonecrusher_weapon_ability_regression.cs:458` | `action?.Kind == "modify_action_points"` |
| `battle_runtime/runtime/run_glory_weapon_ability_regression.cs:265`、`273`、`279` | immediate_weapon_attack、attack_roll_bonus、add_damage_dice |
| `battle_runtime/runtime/run_shieldbreaker_guard_breaker_regression.cs:363`、`384` | attack_roll_bonus、equipment_durability_damage |
| `battle_runtime/runtime/run_titanbow_weapon_ability_regression.cs:387` | attack_roll_bonus |
| `battle_runtime/runtime/run_windbow_weapon_ability_regression.cs:505` | attack_roll_bonus |
| `battle_runtime/runtime/run_rustoath_weapon_ability_regression.cs:552` | `payload.Left?.FactId == "status_stacks"` |
| `progression/schema/run_flame_mage_content_regression.cs:152` | `AmountFact.FactId == "hp_damage"` |
| `battle_runtime/runtime/run_equipment_reaction_cooldown_regression.cs:141`、`176` | `entry.ActionKind == "heal"`（输出 ABI） |

## 5. 扫描中的其他发现（未修复，供后续阶段确认）

1. **跟踪的 schema 落后于 DTO。** `EquipmentAbilityReactionJsonDto` 已有 `cooldown_tu`、`radius`、`target_team_filter`（`EquipmentAbilityJsonDtos.cs:179-187`），但 `data/schemas/content/equipment_abilities.schema.json` 的 reaction 定义没有这三项，并且是 `additionalProperties:false`。schema 文件 mtime 为 10-16 08:08，DTO 为 10-17 11:34。生产 `death_reaper_set.json` 已有 13 个 reaction 写了 `cooldown_tu`（其中 4 个大于 0），另有 1 个写了 `radius`/`target_team_filter`（1567）。本文没有运行 schema export 回归，结论只来自静态对比。阶段 4 的“schema 字节基线”应以重新导出后的版本为准。
2. **`count_bonus_fact` 只有 `add_damage_dice` 消费。** 其余接受 dynamic count 的骰子（`deal_damage`/`heal` 骰子、roll gate、outcome roll、summon 骰子、movement trail）在发布时只经过 vocabulary 校验，runtime 会忽略这个字段。这对应方案“其他骰子容器中现有禁止动态 fact 的约束保留”一句，但当前只有 fatal 与 ranged 两处真正拒绝，其他位置既不拒绝也不消费。
3. **outcome 和 Q lane 的容器覆盖。** outcome 表只在 H 中生效。outcome 中的 `add_damage_dice` 在列 2–4 没有 lane。各处 payload 类型扫描也只遍历 `reaction.Actions`（4.1 末）。生产内容不触发这些问题，但它们属于阶段 3a“不支持的 outcome”需要拒绝的范围。
4. **eternity edge 的 `modify_ability_state(set)` 双 lane。** 同一 action 先在附伤 query 中写入，再在 H 中写入（3.7）。`set` 是幂等写入，但两次的条件求值时点和上下文不同（`FromBonusDamageDice` 与 `FromAfterHit`）。阶段 2 迁移时应作为单独的基线项处理，现有 `run_eternity_edge_weapon_ability_regression.cs` 是否锁定了这一时序本文没有核对。
5. **显式 null 许可不含 world effect、overlay 与 amount_fact 路径**（3.1 末）。阶段 4 生成 nullability 时应原样保留，不能因为共享 DTO 就自动放开。
6. **行号漂移。** 方案正文“事实核查”一节的 service 行号属于 3,820 行快照；当前位置见 4.1、4.5。测试设计中记录的 service 摘要（`34c190000b30`，4,122 行）也已过期，当前为 `7ef68ebc677b`（4,154 行）。

## 6. 局限

- 全部结论来自静态读码和正则扫描，没有用 Roslyn 做语义解析，也没有运行任何构建或测试。第 4 节的读取点经人工逐行核对；若存在本文未列出的间接读取方式（例如反射或经 `object` 转发），这种扫描发现不了。
- 生产内容只扫描了 `data/configs/json/equipment_abilities/`。`scripts/` 中没有程序化构造装备 Definition 或 ImportModel 的入口，投影与 mapper 除外。装备闭包生成等直接提供 ImportModel 的路径不在本次 JSON 扫描范围内。
- 3.7 的 lane 判定基于入口过滤和分派分支，不代表该 lane 在每种 preview 模式下都能执行。preview 能力以方案第 2 节和测试设计中的用例为准。
