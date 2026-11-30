# 深渊之眼·第七重回望：当前实现

> 状态：`Current / Implemented in working tree`
>
> 更新日期：2026-10-24
>
> 设计依据：[深渊凝视十件套第二版](../proposals/inventory/abyss_gazer_set_detailed_design_v2.md)。本文记录当前生产内容、typed owner、已执行验证及未验证边界。
>
> 水下能力状态：足部的 `water_pressure_adapted` 与十件仪式的临时水下呼吸来源已接入 typed facts；缺氧、压强伤害及完整水下环境 consumer 仍按[水下环境与水域战斗规则设计](../proposals/battle/underwater_environment_design.md)后续落地，当前不宣称完整实效。

## 定位与生产入口

`abyss_gazer_set` 是面向 15–20 级成型、12 级起分批获取的世界唯一传奇十件套，主适配心灵／幻术控制法师。套装没有职业穿戴锁；获取按主角最高单职业 rank 分批开放，取得后按普通装备规则转交。

职业设计与当前生产职业配置均为最高 20 级；12／14／15 获取门槛的受控回归仍不等于完整自然收集、构筑或平衡验收。本轮不评估这些端到端范围。

生产内容入口：

- `data/configs/json/items/abyss_gazer_set.json`
- `data/configs/json/traits/abyss_gazer_set.json`
- `data/configs/json/gear_sets/abyss_gazer_set.json`
- `data/configs/json/equipment_abilities/abyss_gazer_set.json`
- `data/configs/json/skills/equipment_abyss_gazer.json`
- `data/configs/json/enemies/brains/abyss_summoned_aberration.json`

十件总买价 123,000、总卖价 61,500。单件 MP 上限百分比合计 +16%，三件阈值再加 +4%；当前内容没有任何百分比伤害增幅。

## 成员与获取

| rank 门槛 | 成员 | 槽位 | 固定收益 | 主要能力 |
|---:|---|---|---|---|
| 12 | `armor_abyss_gazer_head` | head | AC +2、MP +2%、感知检定 +3 | 正常主动法术动态 DC +1 |
| 12 | `armor_abyss_gazer_body` | body | AC +5、HP +40、MP +4%、psychic half | charm／dominate 免疫、frightened save -1；每世界日一次吸收首个合格 psychic 正伤害段并储能 |
| 12 | `armor_abyss_gazer_hands` | hands | AC +1、洞悉检定 +3 | 正常主动法术攻击 +2；消除侧背 AC 减罚并阻止突袭资格；每日三次读心 |
| 12 | `armor_abyss_gazer_feet` | feet | AC +1、移动容量 +1、隐匿检定 +2 | 明确可攀边攀行、水面步行、水压适应 |
| 12 | `acc_abyss_gazer_cloak` | cloak | HP +20、psychic half、威吓检定 +2、恐惧免疫 | 受到合格攻击尝试时 25% 深渊反击；每目标冷却 60 TU |
| 12 | `acc_abyss_gazer_necklace` | necklace | INT +2、MP +2%、奥秘 +3、洞悉 +2 | 每世界日两次深渊凝视；实际施加的同源恐惧提供非致死资格 |
| 14 | `acc_abyss_gazer_ring_1` | ring_1 | 欺瞒检定 +2 | 每世界日一次深渊低语 |
| 14 | `acc_abyss_gazer_ring_2` | ring_2 | 隐匿检定 +2、意志豁免 +2 | 纯常驻防护，无主动动作或额外视觉能力 |
| 14 | `acc_abyss_gazer_trinket` | special_trinket | MP +8% | 每世界日一次深渊映像 |
| 15 | `acc_abyss_gazer_badge` | badge | 奥秘与威吓检定 +1 | 游泳；2 格作用线内友方 psychic half；每日一次深渊领域；套装 usage anchor |

`GearSetDefinition.MemberAcquisitionGates` 保存成员级门槛。`WorldUniqueEquipmentAcquisitionRules` 对同一成员的本套基线、成员 override 和跨套装门槛取最大值；商店刷新／购买和战利品提交复用同一查询。`GameSession.UniqueEquipment` 在正式唯一目录中登记十个物理实例。

## 3 / 6 / 9 / 10 阈值

| 件数 | 当前正式效果 |
|---:|---|
| 3：幕后之眼 | MP 上限 +4%；正常主动法术攻击 +1、动态 DC +1；合格 psychic 或 mental-attack 主效果再获得 DC +1。 |
| 6：真相凝视 | 合格专精法术攻击再 +2；正常法术实际造成心灵 HP 伤害或有效精神控制时建立 120 TU 洞见，后续合格意志检定可消费一枚使该次豁免 -2；每战一次震慑凝视。 |
| 9：深渊压迫 | 正常主动法术 MP 降低 10%，合格命令取 25% 高档；洞见消费时按实付 MP 的 20% 返还，每战最多三次、冷却 60 TU；3 格内敌方攻击 -1。 |
| 10：第七重回望 | 每世界日一次凝视深渊仪式；召唤异体 300 TU，期间佩戴者 6 格内看破隐形／魔法黑暗并取得临时水下呼吸，洞见可准备异体下一次触须的 3D6 psychic 附伤。 |

三件与六件的合格效果采用 `qualified_damage_tags_any=[psychic]` 与 `qualified_effect_categories_any=[mental_attack]` 的并集；普通法术修正和专精修正分别计算并可叠加。九件减耗采用高档替换，不叠成 35%。洞见返还只按实际支付成本计算，不制造固定 MP 或百分比伤害收益。

## 主动技能

| skill_id | 费用／目标 | 当前效果与次数 owner |
|---|---|---|
| `equipment_abyss_gazer_stunning_gaze` | 1 AP，4 格单敌 | 2D8 psychic，意志施术 DC+2，成功半伤；失败恐惧 60 TU。六件套每战一次。 |
| `equipment_abyss_gazer_abyssal_gaze` | 2 AP，6 格单敌 | 4D10 psychic，意志施术 DC+2，成功半伤；失败恐惧 120 TU并带同源非致死资格。项链实例每日两次。 |
| `equipment_abyss_gazer_abyssal_whisper` | 2 AP，6 格单敌 | 意志施术 DC+2；失败获得独立 `abyss_gazer_confusion` 120 TU，至多两次正常激活各受 1D10 psychic。疯狂之戒实例每日一次。 |
| `equipment_abyss_gazer_abyssal_image` | 2 AP，6 格单敌 | 意志施术 DC+3；失败震慑 60 TU，只有自然到期才转为恐惧 120 TU。镜子实例每日一次。 |
| `equipment_abyss_gazer_stored_rebuke` | 1 AP，3 格锥形 | 消耗铠甲当前战斗的一份储能；2D10 psychic，意志成功半伤，失败恐惧 60 TU。技能本身没有第二个日次数池。 |
| `equipment_abyss_gazer_abyssal_domain` | 2 AP，自身移动区域 | 徽章实例每日一次；t0 与 t60 各脉冲一次，区域内敌方攻击 -1，持续至 120 TU。 |
| `equipment_abyss_gazer_abyssal_touch` | 1 AP，相邻单目标 | 严格读取作者事实；无事实时拒绝且不付费。护手实例每日三次。 |
| `equipment_abyss_gazer_gaze_into_abyss` | 3 AP，3 格合法空地 | 召唤一只异体并启动统一仪式生命周期。徽章实例每日一次。 |

异体使用内部技能 `equipment_abyss_gazer_tentacle`：2 AP、2 格普通自然武器攻击，基础 2D8 physical_blunt。基础 HP 60、AC 16、攻击 +5、AP 2、移动 4、行动阈值 40 TU；等级缩放和 psychic half 由召唤 payload 冻结。专用 brain `abyss_summoned_aberration` 以 2 格距离追猎并使用触须。

## Typed owner 与消费链

| 设计合同 | 当前 owner | 实现边界 |
|---|---|---|
| 内容与 binding | strict items／traits／gear_sets／skills／equipment_abilities domains；`EquipmentAbilityDefinitionProjection` | 14 个 trait 与 14 个 binding 一一对应；八个玩家动作由正式 grant 发布。 |
| 成员获取 | `GearSetDefinition`、`WorldUniqueEquipmentAcquisitionRules`、`GameSession.UniqueEquipment` | 12／14／15 成员 override 与跨套装从严最大值进入商店和战利品正式入口。 |
| 被动防护 | `TraitDefinition`、`BattleTraitPassiveProjectionService`、`BattleInnateTraitRules` | charm／dominate、frightened save -1、侧背 AC 与突袭资格分别使用正式 typed 查询，不互相代替。 |
| 正常法术与专精 | `EquipmentSpellModifierDefinition`、`BattleEquipmentSpellRules`、攻击／豁免 preview 与执行链 | 普通攻击／DC、qualified union、减耗和洞见修正都从同一 binding definition 读取。 |
| 洞见 | `BattleEquipmentInsightState`、`BattleEquipmentInsightRules`、`BattleEquipmentInsightRuntime`、正式选择 UI | 标记、消费、返蓝与异体准备为 battle-local typed state；preview 使用 detached state。 |
| 控制状态 | skill effect definition、`BattleStatusSemanticTable`、自然到期后继与 forced-weapon-confusion runtime | 镜子净化／提前移除不转恐惧；低语不用旧 madness；非致死资格只来自项链实际存在的同源恐惧。 |
| psychic 吸收 | `BattleEquipmentSpellAbsorptionState`、pre-shield absorption contracts、spell-absorption runtime | 每世界日一次资格绑定铠甲实例；储能绑定持有者、实例与当前战斗，释放后消费。 |
| 披风反击 | attack-attempt retaliation definition／runtime | 普通主动武器攻击尝试触发，未命中也可进入 25% 检查；同一目标 60 TU 冷却。 |
| 领域与压迫 | check aura、moving-area state、attack modifier resolver | 徽章领域与九件光环同 replacement group；每 wearer 最大 1，跨 wearer 最多 2。 |
| psychic 防护光环 | mitigation aura definition／runtime | 2 格、友方、需要作用线；同类 half 不重复折半。 |
| 仪式与异体 | `BattleEquipmentRitualState`、`BattleEquipmentRitualRuntime`、`BattleEquipmentSummonResolver` | 到期、主人／异体死亡、来源失效或战斗结束走统一清理；观察、呼吸、准备和召唤共享同一仪式效期。 |
| 有限观察 | `BattleConcealmentState`、`BattleObservationRules` | 只在佩戴者 6 格内忽略 invisible 与 magical darkness；实体遮挡、烟雾和普通潜行规则保留。 |
| 读心 | `AuthoredMindReadFactsDefinition`、敌人／设施 NPC strict authoring、battle 与 settlement mind-read runtime | 作者合同已接入；当前生产敌人和 NPC 没有授权的 `mind_read_facts`，因此不能宣称已有自然 NPC 读心内容。 |
| 攀行 | `BattleEdgeFeatureState.climbable`、`BattleGridService`、正式移动 path／preview／AI | 只有带 `climb` 的单位可越过明确标记的可攀边；未标记墙仍阻挡。费用仍取目标地形正常移动成本。当前实现不证明自然场景已经作者化可攀边。 |
| 水环境 facts | `BattleEnvironmentSnapshot`、`BattleAquaticEnvironmentRules`、`BattleRuntimeModule.AquaticEnvironment` | 已区分 `underwater`、`water_pressure`、临时呼吸与 `water_pressure_adapted`。当前只有 typed facts／query，没有正式玩法 consumer 施加缺氧或水压后果，因此不能称为完整水下玩法。 |

## 生命周期与保存边界

- 日次数由物理装备实例或徽章 usage anchor 的现有装备能力账本持久化。六件每战动作、洞见、储能、领域、短控制、召唤和仪式为 battle-local state。
- 洞见标记、返还与召唤准备在整次命令的反应、反噬和追击排空后统一结算。命令保留自己的 cast；结算时再次检查存活与来源，死亡立即清除自身标记及其他人指向死者的标记。
- 仪式余痕随存档 v31 引入，继续由 `UnitProgress` 的严格字段 `persistent_hp_max_penalty` 持有。正式读取按 [SaveSchemaVersions](../../scripts/systems/persistence/SaveSchemaVersions.cs) 校验顶层版本。只有存活角色在正式城镇完整长休时先清除余痕、再恢复资源；跨日、普通恢复、换装与战斗写回不会清除。
- 来源失效会撤销来源绑定的被动、光环、观察、临时呼吸、洞见资格、储能和仪式实体；已经合法施加到目标的短状态按自己的清理规则结束。
- 九件光环、领域、psychic half、披风反击、洞见和仪式均使用通用 typed definition／runtime；共享代码不按本套具体 item 或 skill ID 分支。
- 正式 preview、AI 与 detached clone 应读取同一 definition 和状态副本，不支付真实 AP／MP／次数，不推进真实 RNG，也不写回正式仪式或洞见状态。

## 当前验证边界

2026-10-24 在当前共享工作树串行执行：

- `dotnet build magic.csproj --no-restore`：退出 0，0 警告、0 错误。
- 装备合同生成器 `--check`：退出 0，13 个生成文件一致。strict schema 导出与比对 runner 通过。
- 29 个不同 headless runner 的最终结果全部 PASS、退出 0；重复修复复跑按同一个 runner 统计。每项使用 `tests/run_regression_suite.py --pattern <runner> --fail-on-output-error --lifecycle-correctness --test-timeout-seconds 180`，没有以打印 PASS 后异常退出或超时代替成功。

| 覆盖范围 | 已执行 runner（文件名前缀 `run_`、后缀 `_regression.cs`） |
|---|---|
| 生产十件、获取门槛、唯一池、商店／购买／战利品、MP 成长／穿脱、攀行与 aquatic facts | `abyss_gazer_acquisition` |
| 正式装备命令、普通范围法术、洞见与成本、根收尾、AI、选择状态 | `abyss_gazer_commands`、`equipment_insight`、`equipment_spell_modifiers`、`equipment_spell_root_completion`、`battle_ai_equipment_insight`、`equipment_spell_selection` |
| 仪式生命周期、正式触须执行／预览／AI、读心作者事实与共享账本 | `equipment_ritual`、`equipment_ritual_preview`、`equipment_mind_read` |
| 观察、混乱、镜子自然到期、非致死与反噬 | `observation_senses`、`control_status_contract`、`natural_expiry_status_transition`、`nonlethal_defeat`、`equipment_attack_attempt_retaliation` |
| 吸收、防御转换、伤害恢复、守护／追击、反击队列 | `void_walker_damage`、`equipment_incoming_conversion`、`equipment_damage_recovery`、`equipment_command_support`、`battle_counterattack_queue` |
| 长休、写回失败边界、战后结算与存档 | `game_runtime_settlement_command_handler`、`battle_local_writeback_failure_boundary`、`battle_loot_settlement`、`game_session_transaction`、`save_projection_lease` |
| typed 状态与内容 schema | `battle_unit_state_schema_contract`、`battle_status_effect_state_schema`、`battle_edge_feature_state_schema`、`content_json_schema_export` |

另以 Vulkan Forward+ 运行 `run_equipment_spell_option_ui_regression.cs`，退出 0，严格生命周期检查通过。实际查看 1280×720 的正式 `BattleMapPanel` 渲染：洞见目标／剩余 TU 下拉选择、装备状态摘要位于屏幕内；完整摘要 tooltip、显式选择保留及失效后隐藏通过断言。该检查是受控原生 UI 验证，不是自然玩家流程或 4K 验收。

临时文件清理未完成：自动审批策略阻止了对已核定任务目录的删除，仅返回 `blocked by policy`。检查过的截图、日志及临时运行脚本仍在 `%TEMP%\magic-animation\abyss-gazer-landing-20261024`，均未进入 Git；未删除其他任务目录或用户存档。

验证中修复了根反应结束前提前返还、范围目标遗漏、触须专用攻击不匹配、正式保存投影漏余痕字段，以及直接伤害包过晚建立导致零伤害仍扣转换次数的问题；相关路径修复后重跑通过。

本轮未运行完整 routine suite、BattleSim、覆盖率采集或自然 12–20 收集旅程。高等级平衡、长期经济、自然场景可攀边、NPC 作者读心内容及完整水下环境仍不由这些聚焦回归证明。八个玩家动作已进入生产内容与正式授予链，以上测试覆盖各自机制及代表性正式命令，不等于逐项完成自然游玩验收。
