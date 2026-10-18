# 血骑士套装当前实现

> 状态：`Current / Implemented`。战斗内容与随机商店获取已接入；原生交互和平衡模拟仍需独立验收。
>
> 设计来源：[既有套装 1–34 重设计 · Set 29](../../content/equipment_sets/existing_set_bonus_redesign_01_34.md#set-29-血骑士blood_knight_set)。成员由原 10 件缩减为 6 件、门槛 2/4/6，是用户确认的定位调整（高级、非顶级）。

## 当前内容入口

- `data/configs/json/items/blood_knight_set.json`
- `data/configs/json/traits/blood_knight_set.json`
- `data/configs/json/gear_sets/blood_knight_set.json`
- `data/configs/json/equipment_abilities/blood_knight_set.json`
- `data/configs/json/skills/equipment_blood_knight.json`

套装 id 为 `blood_knight_set`，次数锚点是链甲 `armor_blood_knight_body`。成员不带 `world_unique_equipment`；套装阈值只授予每场战斗次数，因此不需要世界唯一锚点。

## 通用口径

- **有血目标**：不带 `undead`、`construct`、`elemental`、`ooze` 生物类型标签的单位。
- **近战武器命中**：`on_hit / after_hit`，即带武器伤害的攻击命中，且攻击者 `weapon_range_type = melee`；需要“造成实际伤害”的效果另判 `hp_damage > 0`。法术、远程武器、持续伤害、反伤与装备技能伤害都不会触发这些效果，因此各件之间不会递归。
- 吸血与回复都经过目标的正式治疗倍率。

## 成员与基础属性

| 物品 | 槽位 | 价格 | typed 基础属性 | trait |
|---|---|---:|---|---|
| 血骑士头盔 | head | 17,000 | AC +2，敏捷上限 3 | `negative_energy` 半伤；品血 |
| 血骑士链甲 | body | 30,000 | AC +5，`hp_max +10`，敏捷上限 3 | 储血；血能倾泻 |
| 血骑士手套 | hands | 13,000 | AC +1，`attack_bonus +1` | 血吸 |
| 血骑士软靴 | feet | 13,000 | AC +1 | 循血 |
| 血骑士斗篷 | cloak | 11,000 | — | `negative_energy` 半伤（与头盔同层不叠加）；血液反噬 |
| 血骑士项链 | necklace | 9,000 | `constitution +1`，`hp_max +10` | 心脉共振 |

原稿中的 `movement_speed`（软靴）、`intimidation_bonus`（斗篷）没有正式属性 owner，未投影，也未改写成近似属性。原稿的獠牙戒、契约戒、血瓶、徽章已移出套装且未创建。

## 套装门槛

| 件数 | 名称 | 当前效果 |
|---:|---|---|
| 2 | 血饮 | `hp_max +10`（阈值直接属性）；近战武器命中有血目标并造成实际伤害后，按本次武器 HP 伤害的 20% 回复，向下取整，每击最多 6。处于血之狂怒时改为 30%、每击最多 10，两档互斥。 |
| 4 | 血怒 | 体质豁免 +2。自身 HP ≤ 50% 时近战武器攻击检定 +1、主伤害段附加 1D4 `negative_energy`；≤ 25% 或处于血之狂怒时改为 +2 与 2D4。攻击加值两档用互斥条件，附伤用替换组 `blood_knight_fury_die`，都只取一档。 |
| 6 | 血之狂怒 | 授予技能 `gear_set_blood_knight_blood_frenzy`：1 AP、每场战斗 1 次、仅自身 HP ≤ 50% 可用；施加 120 TU 状态 `blood_knight_blood_frenzy`（`remove_on_source_deactivated`），不足 6 件时立即清除。 |

## 单件当前效果

| 物品 | 当前效果 |
|---|---|
| 头盔 · 品血 | 近战武器命中有血目标并造成实际伤害后，以 `mark_target` 将其标记为猎物 120 TU（每个来源唯一，命中新目标即转移）。对猎物的近战武器攻击检定 +1，`stack_mode = add`，与血怒相加。 |
| 链甲 · 储血 | 近战武器命中有血目标并造成实际伤害后，获得 1 层 `blood_knight_blood_reserve`（最多 3 层，每次获得刷新为 600 TU）。 |
| 链甲 · 血能回流 / 血能倾泻 | 两个授予技能共用血能层数，各自 1 AP、每场战斗 2 次，可用条件为血能 ≥ 1。回流：技能本体回复 1D8，第 2、3 层由反应各追加 1D8；倾泻：对相邻有血敌人技能本体 1D6 `negative_energy`，第 2、3 层各追加 1D6。两者结算后消耗全部血能。 |
| 手套 · 血吸 | 1 AP、每场战斗 2 次，对相邻敌人 2D6 `negative_energy`（直接效果，无命中检定），按技能实际 HP 伤害 100% 回复；目标无血时不回复，并对自身造成 1D6 `psychic`。对无血目标仍是合法命令。 |
| 软靴 · 循血 | 近战武器命中 HP ≤ 50% 或带「放血」的目标后，获得 80 TU `blood_knight_blood_trail`：移动点上限 +1，刷新不叠加。 |
| 斗篷 · 血液反噬 | 被近战武器攻击命中后，攻击者受到 1D6 `negative_energy`（装备生成伤害）。 |
| 斗篷 · 血雾 | 2 AP、每世界日 1 次，以自身为中心半径 2 格：施放时范围内敌方获得 120 TU「血雾遮蔽」（攻击检定 -2），区域生成 120 TU、移动加耗 +1 的地形 `blood_knight_blood_mist`。遮蔽是施放时的快照，不对之后进入的单位生效。 |
| 项链 · 心脉共振 | 1 AP、每场战斗 1 次，4 格内有血敌人（无血生物不是合法目标）；体质豁免 DC 14（`magic` 标签），失败获得 120 TU「放血」：每 40 TU 受到 1D6 `negative_energy`。 |

## 运行时修补

落地时补齐了以下原先会被静默跳过的通用接线（内容导入不会报错，但运行时不执行）：

- 命中后反应（`on_hit` / `on_attack_hit` / `on_hit_received`）现在执行 `heal_from_fact` 与 `mark_target`。前者同时修复了忆噬藤蔓「共生虹吸」「黑花觉醒」此前不生效的命中回复。
- 装备授予技能结算后的反应执行 `heal_from_fact`，事实来自正式技能结果（如 `skill_hp_damage_dealt`）；预览中以 `granted_skill_heal_from_fact_requires_effect_outcome` 报告不支持，不结算。
- 授予技能的可用条件支持 `status_stacks`（source/self/holder），可选的 `require_source_unit_match` 与战斗条件求值保持一致。
- `BattleEquipmentTargetMarkResolver` 增加不依赖授予技能上下文的标记入口，供命中后反应复用。

## 已知边界

- 获取：六件均进入城市市场和大拍卖行的随机货池，不设置角色等级门槛；沿用正式价格、库存刷新、购买和实例存档链，不保证每次刷新出现。
- 血之狂怒与心脉共振的技能本体没有 effect，效果都在装备反应里，AI 无法从技能 effect 推断其用途；未对 AI 使用这些装备技能做验证。
- 血能倾泻追加段、血吸回复与反噬在命令预览中不结算；基础技能段照常预览。

## 代表性回归

- `tests/battle_runtime/runtime/run_blood_knight_set_regression.cs`
- `tests/equipment/run_gear_set_evaluation_regression.cs`

通用套装合同见 [`equipment_sets.md`](equipment_sets.md)，装备能力合同见 [`../battle/equipment_ability_runtime.md`](../battle/equipment_ability_runtime.md)。
