# 银月游侠·满月狩猎：战斗实现

更新：2026-10-15。用户确认先落地完整战斗套装，世界能力后续单独实现。本页对应正式 JSON 与 typed runtime；前期测试原型及其数值报告不作为正式实现验收证据。

## 内容与获取

`silvermoon_ranger_set` 有十个独立成员，槽位为头、身、手、脚、披风、项链、两枚戒指、吊坠、徽章，武器槽空出。总基础价格 127,000。新存档在通用世界唯一装备池生成每件一个传奇实例，耐久 200；商店与战利品沿既有 reserve 转移链获取实际实例，不重新生成副本，也不向旧存档补发。

静态收益为护甲 AC +9、闪避 AC +2、通用攻击检定 +2、HP +5、MP +20、移动点上限 +2；吊坠另提供法术攻击检定 +1、动态法术豁免 DC +1。头冠与链甲的最大敏捷加值为 4。链甲在全部占用格为森林时提供额外 AC +2；斗篷在任一占用格受月光照射时提供额外 AC +3，两者同组取较高值。

生产入口为 `items/silvermoon_ranger_set.json`、`traits/silvermoon_ranger_set.json`、`gear_sets/silvermoon_ranger_set.json`、`equipment_abilities/silvermoon_ranger_set.json` 与 `skills/equipment_silvermoon_ranger.json`，均位于 `data/configs/json/`。

## 套装阈值

| 件数 | 战斗效果 |
|---:|---|
| 2 | 远程武器攻击检定 +1。 |
| 3 | 有效远程武器射程 +3 格，不扩大技能固定射程、范围或额外目标数量。 |
| 6 | 套装远程命中由 +1 升为 +2；自然 d20 暴击阈值降低 1，较大命运门骰仍要求最大点，禁止暴击优先。 |
| 9 | 原命令及其反应结束后，对一名仍存活的实际命中敌人建立 60 TU 月标，冷却 120 TU。后续独立命令首次合格命中消费月标并追加 1D6 光耀。 |
| 10 | 原生远程直接伤害 ×1.5；每条原始命令对每名敌人首次命中追加独立 2D8 光耀；每战三次月神齐射。 |

2/6 件同组取最高档，手套与月痕戒指的通用攻击加值分别保留。正常主动命令必须具有远程武器投送，并持有实际使用的远程装备或天生武器来源；固定伤害箭技使用正式 `attack_delivery_kind: ranged_weapon`。自动反应、装备内部技能、DOT、地形、自伤和友伤不取得十件增伤。

月辉与齐射不暴击、不继承主段倍率、不吃攻击方伤害倍率；目标抗性、固定减伤、护盾和承伤规则照常处理。月标继承消耗它的原主段倍率，但不乘十件 1.5。吊坠仅使月标与月光致盲增加固定 1 点光耀。

## 月神齐射

提交射击前可选择不附加、集火或散射。两种齐射共享每战三次，不另收 AP、MP 或体力；原技能费用、冷却和蓄力照常。

- 集火：原攻击命中且原目标仍存活时，追加 6D8 光耀。
- 散射：对原目标以及首次命中位置 2 格内至多两名预选敌人，各追加 3D8 光耀。额外敌人必须显式选择，失效目标跳过，不自动改选或升级成集火。
- 夜间或射手受到局部月光照射时，上述骰数分别为 8D8 / 4D8。
- 接受命令时预留次数，延迟攻击保留命令身份、武器来源、目标列表和每目标命中账本。中断、来源丢失、全部未命中或无合法齐射目标时释放预留；命中后光耀免疫仍消耗次数。
- 后置结算顺序为原命令全部阶段及既有反应 → 建立新月标 → 齐射及其反应。齐射不会再次产生月辉、月标或齐射。

## 两个每日技能

斗篷的月光致盲：1 AP、6 格，2D8 光耀，体质 DC 14 成功半伤，失败承受全伤并致盲 60 TU。吊坠的动态法术 DC 加值不改写这个固定 DC。

吊坠的人工月光：1 AP，在 6 格内有视线的可用地格指定固定光源，曼哈顿半径 3、持续 300 TU。照射按实体格与遮挡视线的边裁剪，重叠不叠加。施放者移动或卸装不会搬动或删除已建立的光源；人工月光不改变全局昼夜。战斗棋盘与悬停文字共用 `BattleLocalIlluminationRules`，显示照射区域、固定光源、半径和剩余 TU。

两个技能各每日一次，使用次数保存在各自实际装备实例的既有账本内。保存、读回、换装不刷新次数；按正式世界日恢复。月标、战斗齐射额度与命令预留仅属于当前战斗，不新增长期存档字段或兼容迁移。

## 装备图标

十件装备分别绑定 `item.silvermoon_ranger.{head,body,hands,feet,cloak,necklace,ring_1,ring_2,trinket,badge}`，经 `engine_asset_catalog.tres` 解析独立 Texture2D。正式 PNG 位于 `assets/main/items/silvermoon_ranger/`，为 1254×1254 透明图像；[生成记录](../../../assets/main/items/silvermoon_ranger/generation.json) 保存内置 image_gen 的完整提示词与来源文件名。

视觉采用银白金属、深蓝皮革和冰蓝月光石。月痕戒指用弯月圆石，星痕戒指用蓝色星芒；项链以链环轮廓、吊坠以竖向泪滴晶体区分。仓库按正式图标 ID 显示在 96×96 外框中，内图像区域为 94×94。

## 状态归属与范围

`BattleEquipmentRangedRuntimeService` 持有远程命令生命周期与补伤编排；`BattleEquipmentRangedRuntimeState` / `BattleEquipmentRangedCommandState` 是单位拥有的 typed 战斗状态。pending cast 的成本事务携带命令快照，preview 与 AI mutation snapshot 保留分支所需的账本。普通命中、伤害与抵抗继续由 canonical attack/damage owners 处理。

`EquipmentRangedModifierDefinition` 与 `EquipmentEnvironmentalModifierDefinition` 经严格 JSON、validator、不可变定义与装备来源投影接入；共享规则不按银月物品或技能 ID 分支。局部月光查询读取既有 timed terrain field 的 `moonlight` 标签与半径。

世界感知、月相、可见星座、世界技能检定、远距传讯和按小时治疗仍为提案。当前战斗没有昏暗命中惩罚 producer，因此不把“忽略昏暗惩罚”作为已落地收益展示。自然月光 producer 留待世界能力接入。

相关源设计与历史数值实验见 [详细提案](../../proposals/inventory/silvermoon_ranger_set_detailed_design.md)；通用机制见 [装备能力运行时](../battle/equipment_ability_runtime.md)；本次已执行检查及证据边界见 [落地验收](../../reviews/2026-10-15_silvermoon_combat_landing.md)。
