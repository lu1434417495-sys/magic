# 支援与控制技能规范化

本文记录当前生产规则与文案，覆盖 `mage_cold_snap`、`mage_dispel_wave`、`mage_permafrost_field`、`mage_arcane_aegis`、`mage_mana_font`、`mage_mass_hypnosis`、`mage_null_zone`、`mage_sleep_dust`、`mage_spell_totem`、`mage_spellward`。真值来自 `data/configs/json/skills/mage_01.json` 至 `mage_06.json` 的技能条目与 typed combat profile。

## 共用施法与成长

十项均为立即结算的地面范围施法：选一个坐标、以目标格为范围中心、`direct_effect`，不作攻击检定。友方支援技能显式筛选友军，伤害或控制技能显式筛选敌军。半径、射程和资源值按等级覆盖后的有效值列在下表；数字序列均按技能等级 0 至 7 排列。范围类型全为半径。

这批技能均以 5 级为普通上限、7 级为绝对上限，成长阶为 `advanced`，属性成长总预算为 180。除霜爆回响外，熟练度曲线为 `400/1000/2200/4000/6500/9500/13000`；霜爆回响保留 `60/100/150/210/280/380/500`。熟练度触发仍由各技能 combat profile 声明或按 schema 默认值处理；本批不改触发方式或曲线。

| 技能 | 熟练度触发 | 属性成长预算 |
| --- | --- | --- |
| 霜爆回响 | `damage_dealt`、`per_target_rank`、基础值 1 | INT 110、PER 20、WIL 50 |
| 驱散波 | schema 默认 `skill_damage_dice_max` | INT 110、PER 20、WIL 50 |
| 永冻地面 | schema 默认 `skill_damage_dice_max` | INT 110、PER 20、WIL 50 |
| 奥术圣域 | `effect_applied` | CON 20、INT 60、WIL 100 |
| 法泉术 | `effect_applied` | INT 90、PER 20、WIL 70 |
| 群体催眠 | `status_applied` | INT 110、PER 20、WIL 50 |
| 禁魔区 | `status_applied` | INT 110、PER 20、WIL 50 |
| 沉眠粉雾 | `status_applied` | INT 110、PER 20、WIL 50 |
| 咒能图腾 | `effect_applied` | INT 90、PER 20、WIL 70 |
| 法术结界 | `status_applied` | CON 20、INT 60、WIL 100 |

| 技能 | 目标 | 射程（0–7） | 半径（0–7） | 每级费用 | 冷却 TU（0–7） | 当前结算 |
| --- | --- | --- | --- | --- | --- | --- |
| 霜爆回响 `mage_cold_snap`（mage_01） | 敌军 | 4,4,5,5,5,5,5,5 | 1,1,1,1,1,2,2,2 | AP 2；MP 70,65,65,65,65,65,60,60 | 120,120,120,120,80,80,80,80 | 寒冰伤害 4D6（0–2）、6D6（3–6）、8D6（7）；体质魔法豁免成功减半。伤害后，存活且已有至少 2 层寒蚀的目标获得 60 TU `freeze_vulnerability`；无额外豁免、不消耗或刷新寒蚀，后续寒冰伤害在豁免后翻倍，再由护盾吸收。 |
| 驱散波 `mage_dispel_wave`（mage_02） | 敌军 | 4,4,4,5,5,5,5,5 | 1,1,1,1,1,1,1,2 | AP 2；MP 80（全级） | 10,10,10,10,10,5,5,5 | 力场伤害 4–8D6，敏捷魔法豁免成功减半；3 级起另作意志魔法豁免，失败附加 `marked`（强度 2/2/3，持续 80/100/120 TU），使后续承伤增加 10%。不清除增益或减益。 |
| 永冻地面 `mage_permafrost_field`（mage_04） | 敌军 | 4,4,4,5,5,5,5,5 | 2,2,2,2,2,2,2,3 | AP 3；MP 80（全级） | 15,15,15,15,15,10,10,10 | 一次寒冰伤害 3/4/5/6/7D6，体质魔法豁免成功减半；3 级起另作意志魔法豁免，失败附加 `slow`（强度 2/2/3，持续 80/100/120 TU）。不生成持续地形、移动惩罚或回合末伤害。 |
| 奥术圣域 `mage_arcane_aegis`（mage_01） | 友军 | 4,4,4,5,5,5,5,6 | 1,1,1,1,1,1,1,1 | AP 3；MP 100（全级） | 20,20,20,20,20,15,15,15 | 附加 `magic_shield` 状态，强度 1/1/2/2/3，持续 60/60/80/100/120 TU。该技能没有声明护盾容量、减伤或净化字段；状态名本身不定义这些效果。 |
| 法泉术 `mage_mana_font`（mage_03） | 友军 | 4,4,4,5,5,5,5,6 | 1,1,1,1,1,1,1,1 | AP 2；MP 80（全级） | 15,15,15,15,15,10,10,10 | 附加裸 `willpower_save_bonus_up` 状态，强度 1/1/2/2/3，持续 60/60/80/100/120 TU。当前效果未声明豁免加值或回复 MP 数值，也不创建持续法泉。 |
| 群体催眠 `mage_mass_hypnosis`（mage_03） | 敌军 | 5,5,5,6,6,6,6,7 | 2,2,2,2,2,2,2,2 | AP 3；MP 100（全级）；斗气 1（全级） | 20,20,20,20,20,15,15,15 | 意志魅惑豁免失败时附加 `rooted`（强度 1/1/2/2/3，持续 60/60/80/100/120 TU），阻止主动移动；不是睡眠，也没有按生命或意志排序目标的规则。 |
| 禁魔区 `mage_null_zone`（mage_04） | 敌军 | 4,4,4,5,5,5,5,6 | 1,1,1,1,1,1,1,1 | AP 2；MP 80（全级） | 15,15,15,15,15,10,10,10 | 力量魔法豁免失败时附加 `rooted`（强度 1/1/2/2/3，持续 60/60/80/100/120 TU），阻止主动移动；不增加技能消耗、不压低施法命中。 |
| 沉眠粉雾 `mage_sleep_dust`（mage_05） | 敌军 | 4,4,4,5,5,5,5,6 | 1,1,1,1,1,1,1,1 | AP 1（schema 默认）；MP 60,60,55,55,55,50,50,50；体力 15,15,15,15,12,12,10,10 | 160,160,160,160,160,160,160,160 | 意志 `sleep` 豁免失败时附加 `sleeping`（持续 60/60/80/100/120 TU）：跳过行动并锁定反击、格挡、闪避加值；睡眠期间免疫再次睡眠。实际生命伤害或护盾吸收伤害会解除睡眠；状态移除后施加 `wakeful`，完成一次正常行动前免疫睡眠。技能不造成伤害。 |
| 咒能图腾 `mage_spell_totem`（mage_06） | 友军 | 4,4,4,5,5,5,5,6 | 1,1,1,1,1,1,1,1 | AP 2；MP 80（全级） | 15,15,15,15,15,10,10,10 | 附加裸 `willpower_save_bonus_up` 状态，强度 1/1/2/2/3，持续 60/60/80/100/120 TU。当前效果未声明豁免加值、咏唱或 MP 回复数值，也不创建持续图腾。 |
| 法术结界 `mage_spellward`（mage_06） | 友军 | 4,4,4,5,5,5,5,6 | 1,1,1,1,1,1,1,1 | AP 2；MP 80（全级） | 15,15,15,15,15,10,10,10 | 同时附加 `spellward`（魔法类别伤害减半）与 `death_ward`（负能量伤害免疫）。两者持续时间均为 60/60/80/100/120 TU。 |

沉眠粉雾的 AP profile 未显式填写，严格 JSON 导入默认值为 1；表中按导入后的有效值列出。伤害技能各级伤害与豁免见上表；状态豁免与伤害豁免分开结算。纯状态技能只报告已声明的状态与豁免，不从状态 ID、技能名或旧描述推导额外数值效果。

`rooted` 的显示名为“束缚”，当前移动规则会阻止主动移动。`marked` 的承伤倍率由战斗伤害结算消费。`magic_shield` 与 `willpower_save_bonus_up` 在这批 effect 定义中只是状态 ID：没有护盾点数、伤害减免、豁免加值或控制豁免加值字段，故正文和等级文案只陈述状态施加及其强度/持续时间。

## 代码与验证边界

生产入口为 `SkillJsonImportParser`、`SkillDefinitionProjector` 和 `SkillDefinitionCombatProfileValidator`；AP 缺省值 1 由 `SkillJsonImportParser` 的当前 schema 导入规则提供。`BattleStatusSemanticTable` 声明状态语义，`BattleDamageResolver` / `BattleRuntimeSkillTurnResolver` 消费伤害与行动效果；正式命令事实负责目标、豁免与结算。聚焦验证入口是 `tests/battle_runtime/skills/run_support_control_normalization_regression.cs`，沉眠粉雾和霜爆回响另有技能回归。动画事实与原生表现回归是独立验收面；主工程的实际执行结果、日志与证据范围见 [2026-10-04 验收](../../../reviews/2026-10-04-support-control-animations.md)。
