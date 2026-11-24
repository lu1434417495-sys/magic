# 亡灵收割者套装当前实现

> 状态：`Current / Implemented`。2026-10-17 三阶段验收通过（内容校验、构建 0 错误、`run_death_reaper_set_regression` 全绿）。
>
> 设计来源：[亡灵收割者套装完整落地方案](../../proposals/inventory/death_reaper_set_full_landing.md)（决策项 1-8 确认）。8 件拓扑（原附录 A 十件裁掉戒二/徽章）、阈值 2/4/6/8、底盘 AC8/HP10/MP25 为 2026-10-17 拓扑裁决。

## 当前内容入口

- `data/configs/json/items/death_reaper_set.json`
- `data/configs/json/traits/death_reaper_set.json`
- `data/configs/json/gear_sets/death_reaper_set.json`
- `data/configs/json/equipment_abilities/death_reaper_set.json`
- `data/configs/json/skills/equipment_death_reaper.json`（五技能；死亡之握延期，见下方"已知边界"）

套装 id 为 `death_reaper_set`，次数锚点是长袍 `armor_death_reaper_body`。阈值 8 授予 `per_world_day` 动作（收割者显形），因此按通用规则锚点必须带 `world_unique_equipment`（`GearSetContentRegistry` 的 per_world_day 阈值⇒锚点唯一校验）。长袍由通用 `world_unique_equipment` 规则纳入新世界唯一装备池，经随机商店/装备掉落转移，不设置角色等级门槛；其余 7 件为普通装备，进入城市市场与大拍卖行随机货池。

## 通用口径

- **击杀判定**：`on_damage_applied / after_damage` 反应以 `hp_before <= hp_damage` 判定该伤害段击杀（过量伤害击杀仍触发；非击杀段 `hp_damage < hp_before` 不触发）。装备 `on_kill` trigger 的运行时分发不执行 `heal` 动作，击杀治疗统一走 finalized-damage 入口。
- **击杀治疗互斥**：长袍 1D8+4、戒一 1D8、4 件档 1D6+意志修正三档互斥——长袍/4 件 trait 各携带一个 `passive_status_effects` marker 状态，低档治疗动作以 `has_status` 条件排除高档在场，4 件档无条件最高；三反应各带 `cooldown_tu 120`。互斥保证一次 kill 只结算一档，per-binding 冷却键在行为上等价于全组共享冷却。
- **残血附伤**：`hp_percent_bp(target) <= 5000` + `weapon_range_type(source) = melee`。附伤查询在伤害段结算前执行，目标当前 HP 百分比即"该段结算前"百分比；per-effect 加骰查询的事实上下文不携带 `hp_before`（`FromDirectDamage` 只带 skill/save/origin），因此不使用 `hp_before_percent_bp`。
- **save DC 合同**：全部 `caster_spell` 效果的 `save_dc_source_ability = willpower`（DC = 8 + 意志修正 + 熟练）；目标检定轴按效果原文（恐惧脉冲 = willpower，延期中的死亡之握 = constitution）。
- **克制矩阵**：死灵系伤害与恐惧对无形亡灵（尸妖/幽灵/幽魂，`negative_energy` 与 `frightened` 均 immune）无效；2 件攻击加值、击杀治疗、收割标记对它们仍然有效。物品与套装描述如实披露。

## 成员与基础属性

| 物品 | 槽位 | 价格 | typed 基础属性 | trait |
|---|---|---:|---|---|
| 亡灵收割者兜帽 | head | 16,500 | AC +2，敏捷上限 3 | `negative_energy` 半伤；猎亡 |
| 亡灵收割者长袍 | body | 29,000 | AC +4，`hp_max +10`，敏捷上限 3；`world_unique_equipment` | `negative_energy` 半伤；收割者之触·长袍 |
| 亡灵收割者手套 | hands | 12,500 | AC +1，`attack_bonus +1` | 亡者之触 |
| 亡灵收割者软靴 | feet | 12,500 | AC +1 | — |
| 亡灵收割者斗篷 | cloak | 10,000 | — | `negative_energy` 半伤（与兜帽/长袍同层不叠加） |
| 亡灵收割者项链 | necklace | 8,000 | `intelligence +1`，`mp_max +15` | — |
| 亡灵收割者戒指·收割 | ring_1 | 6,000 | `attack_bonus +1`，`mp_max +5` | 生命收割 |
| 亡灵收割者灵魂沙漏 | special_trinket | 7,000 | — | 释放灵魂 |

八件基础价格合计 101,500。原稿的 `stealth_bonus`（软靴/斗篷）、see-undead（项链）、`religion_bonus`/`medicine_bonus`（沙漏）没有正式属性 owner，未投影；被裁 2 件（戒二/徽章）未创建。

## 套装门槛

| 件数 | 名称 | 当前效果 |
|---:|---|---|
| 2 | 亡者的低语 | `negative_energy` 伤害 `half`；对亡灵攻击检定 +1：与兜帽 +2 共用同一 action id（`action.death_reaper.undead_attack_bonus`）经 `stack_mode = max` 取最高，完整命中线 +2，不叠加。 |
| 4 | 收割者之触 | 击杀活体或亡灵敌人（构装/元素/泥怪除外）后治疗 `1D6 + 意志修正`（`attribute_modifier_id = willpower_modifier`、`clamp_attribute_bonus_at_zero`，负修正按 0 计），120 TU 冷却。残血收割：目标 HP ≤ 50% 的 melee 主直接段附加 1D4 `negative_energy`（替换组 `death_lowhp_die` 优先级 100）。 |
| 6 | 收割标记 | 授予技能 `gear_set_death_reaper_harvest_mark`：1 AP、每场战斗 1 次、6 格单体；`on_granted_skill_used` 反应施加装备标记 `death_reaper_mark` 180 TU，mirror status `death_reaper_harvest_mark_status` 携带 `mirror_status_heal_multiplier_percent = 50`（目标受到的技能与装备治疗均减半），`unique_per_source` + `remove_on_target_defeated` + 换目标清除旧标记。穿戴者对被标记目标攻击检定 +1（`equipment_target_mark_matches` 条件）。 |
| 8 | 收割者显形 | 授予技能 `gear_set_death_reaper_reaper_manifest`：2 AP、每世界日 1 次（锚点长袍实例账本）、300 TU 形态（`remove_on_source_deactivated`）。形态内：4 件残血附伤升档为 1D8（同组优先级 200，形态结束自动回落 1D4）；恐惧光环——`on_unit_enter_radius(radius 2, enemy, after_unit_enter)` 反应以穿戴者为源触发正式技能 `gear_set_death_reaper_fear_pulse`（0 AP、自身中心半径 2、意志豁免失败 `frightened` 60 TU），反应 `cooldown_tu 120` 节流，部署/开战已在半径内的敌人不触发，效果覆盖半径内全体敌人。 |

## 单件当前效果

| 物品 | 当前效果 |
|---|---|
| 兜帽 · 猎亡 | 对亡灵攻击检定 +2（`require_weapon_damage = false`，法术攻击同样读取；与非亡灵条件组 `creature_type_tags contains undead`）。 |
| 长袍 · 收割者之触 | 击杀活体或亡灵敌人后治疗 1D8+4，120 TU 冷却；与 4 件档、戒一互斥只结算最高档（见通用口径）。 |
| 手套 · 亡者之触 | 近战武器、徒手或接触性法术命中的每个 qualifying 主直接伤害段附加 1D6 `negative_energy`（显式 tag、无替换组）。 |
| 戒指 · 生命收割 | 授予技能 1 AP、每世界日 3 次（跟戒指实例走）：触碰 2D6 `negative_energy`（直接效果无命中检定），`on_granted_skill_used` 反应按正式技能结果 `skill_hp_damage_dealt` 的 100% 自疗、`max_amount 12` 封顶。另击杀活体或亡灵敌人后治疗 1D8，120 TU 冷却（同互斥组）。 |
| 沙漏 · 释放灵魂 | 授予技能 1 AP、每世界日 1 次（跟沙漏实例走）、3 格单体任意阵营：敌方受 3D10 `negative_energy`，友方恢复 3D10 HP（`effect_target_team_filter` enemy/ally 双分支挂同一技能）。 |

## 已知边界

- **死亡之握延期**：8 件签名主动（4D10 `negative_energy` + 失败拉近 2 格）未落地。技能内容模型中 `airborne_pull` 为纯控制——`SkillDefinitionCombatProfileValidator` 禁止其与独立结算的伤害效果同技能（`warrior_spin_throw_mv` 式"伤害+击退"只适用于远离源的 knockback/retreat，方向不可反转），装备侧亦无 forced_move 动作可拆分。技能与授予入口均不落地，见 [落地方案 §3.6-1](../../proposals/inventory/death_reaper_set_full_landing.md)。
- 击杀治疗三档为固定优先级互斥（长袍档 > 4 件档 > 戒一档），非设计稿设想的"实掷取最高"；高意志 build 下 4 件档反超长袍档的语义未实现。
- 恐惧光环与标记技能的 AI 估值未做验证；技能本体无直接效果（效果在装备反应里），AI 无法从技能 effect 推断用途。
- 获取不再依赖结社宝库任务。唯一池按通用 `world_unique_equipment` tag 自动派生，只纳入长袍（rank ≥10），其余七件继续按普通装备生成，不受唯一掉落分支或 rank 门槛拦截。既有世界不补发新唯一实例。

## 代表性回归

- `tests/battle_runtime/runtime/run_death_reaper_set_regression.cs`
- `tests/equipment/run_gear_set_evaluation_regression.cs`

通用套装合同见 [`equipment_sets.md`](equipment_sets.md)，装备能力 ABI 见 [`../battle/equipment_ability_runtime.md`](../battle/equipment_ability_runtime.md)。
