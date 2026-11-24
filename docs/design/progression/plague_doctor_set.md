# 瘟疫医生首版战斗核心

> 2026-11-13 验收：生产战斗与获取两项runner已实际通过（exit 0，严格输出及生命周期检查）；满套奥秘/调查固定检定独立于主动升级，并经真实生产投影断言。综合平衡与检查范围见[本轮记录](../../reviews/2026_11_13_four_set_landing_balance.md)。

更新：2026-11-13。正式ID：`plague_doctor_set`，展示名“乌鸦面具·瘟疫医生”。生产内容按已批准的`docs/proposals/inventory/plague_doctor_balanced_landing_v3.md`编写；本工作者没有启动build/Godot，实际验证结论以协调者本轮执行日志为准。

## 十成员与职业定位

四件护甲为`armor_plague_doctor_head/body/hands/feet`，六件饰品为`acc_plague_doctor_cloak/necklace/ring_1/ring_2/trinket/badge`。原ID、槽位、基础价格保留，总买价121000，卖价50%；头与身敏捷上限4。固定AC9、HP10、MP10，无永久六维或攻击加值。

头冠医学2与毒素豁免2；长袍毒伤减半；手套巧手2与有限缝合；鞋移动容量1；斗篷授予消毒雾；项链HP10与医学1；解剖戒巧手2、MP5与有限切割；药剂戒MP5与治疗/麻醉共享日选择；烧瓶奥秘/调查各2与有限感染；徽章授予有限安抚。两件医学3后全套医学6，巧手4，奥秘/调查各2。调查使用正式智力检定接口。

主适配智力法师的有限持续伤害副装、牧师的治疗与净化工具；其他职业可混搭单件，无职业硬锁。职业设计预算覆盖1–20，当前职业内容最高rank5是实现限制。

## 阈值与正式动作

| 件数 | 行为 |
|---:|---|
| 2 | 毒伤减半、医学3；与长袍同类抗性取有效最高，不反复减半 |
| 5 | 烧瓶在位时，每日共享3次医者之触：1 AP，相邻存活友方恢复2D6并净化中毒与本套感染 |
| 8 | 烧瓶在位时，3 AP，对4格内可见地格周围1格敌方施加感染；与烧瓶单件共用每日一次 |
| 10 | 替换8件感染，半径2、每次tick伤害2D6；不增加日次数 |

五、八、十件均明确`mandatory_member_item_ids=[acc_plague_doctor_trinket]`，用量锚点也是唯一烧瓶。五件的额外烧瓶约束来自当前registry对未满套每日动作的强制锚点合同，避免换锚刷新次数。

| 授予技能 | 费用/次数/真实效果 |
|---|---|
| `equipment_plague_stitch` | 1 AP、每日2次；相邻存活友方恢复2D6 |
| `equipment_plague_disinfect` | 2 AP、每日1次；自身半径2至多3友方恢复2D8并净化中毒与本套感染 |
| `equipment_plague_anatomy` | 1 AP、每日3次；相邻敌方受到1D6斩击 |
| `equipment_plague_potion_heal` | 1 AP，与麻醉共享每日1次；相邻友方恢复2D8 |
| `equipment_plague_potion_sleep` | 1 AP，与治疗共享每日1次；相邻敌方DC14体质毒素豁免，失败`sleeping`60 TU |
| `equipment_plague_culture` | 2 AP，4格内单敌感染；与8/10件共用烧瓶每日1次 |
| `equipment_plague_soothe` | 2 AP、每日1次；自身半径2至多3友方恢复1D10并净化恐惧 |
| `equipment_plague_medical_touch` | 五件动作，1 AP、每日共享3次；相邻存活友方恢复2D6并净化中毒与本套感染 |
| `equipment_plague_infection_8/10` | 3 AP，4格内可见地格半径1/2；1D6/2D6感染，与单件共享日1 |

## 感染、次数与跨路径

三个感染入口只施加同一`plague_infection`状态，无即时伤害、不留下固定或移动地格区域、不传播。目标独立进行体质毒素豁免，DC=8+智力调整值+人物等级熟练；失败持续120 TU，首次tick在+60，第二次在+120端点，之后到期。重复同ID刷新，不并行复制。

状态直接使用现有typed伤害骰、`tick_interval_tu=60`、`counts_as_debuff_override=true`及普通可净化/有害魔法标记。装备来源通过现有cast快照冻结为`timeline_equipment_generated`，tick走canonical毒伤抗性、护盾、临时生命、HP与死亡管线，不进入普通主动伤害/感染再传播路径。普通净化/驱散可提前终止，免疫/抗性不以特殊ID分支处理。

烧瓶单件binding排除8/10件trait，8件binding排除10件trait，因此手动、HUD、文本与AI availability仅提供最高感染入口。三者`usage_group_id=plague_culture`，均归真实烧瓶实例。治疗与麻醉`usage_group_id=plague_potion`，归药剂戒实例。医者之触归唯一烧瓶的独立日账本，所有患者合计3次。预览、非法命令和取消不消费；拆穿、降档、切换模式不补次数，世界日更新才恢复。

烧瓶的奥秘/调查检定使用独立、无高档排除条件的analysis binding；感染入口升级只抑制单件主动，不关闭固定检定加值。每个授予动作仍遵守既有每次正常行动一次的额度；同一世界日内的三次医者之触需要三个正常行动，日界也不补充尚未结束的当前行动额度。

治疗使用canonical直接治疗，不授予全局治疗骰增幅、不恢复0HP单位。净化使用`cleanse_harmful`，中毒入口只允许`poisoned/plague_infection`、安抚只允许`frightened`；`cleanse_exact_status_ids=false`，因此保留受保护或不可净化状态。项链没有额外未预算的净化主动。

## 获取与验证范围

十件进入新档世界唯一池，主角最高单职业rank12才可从正式商店/掉落入口获得，转移原实例；普通装备生成拒绝复制，不补旧档。当前rank5职业内容无法自然成长到rank12，规则回归不等于自然获取流程已可达。

聚焦runner：`tests/battle_runtime/runtime/run_plague_doctor_set_regression.cs`通过生产snapshot/装备factory/真实命令检查阈值、锚点、两档感染范围、首次/终点tick与到期、豁免成功、毒素豁免免疫和毒伤免疫、次数升级降档共用、治疗、净化与保护、睡眠/解剖/缝合及调查检定；`tests/equipment/run_plague_doctor_acquisition_regression.cs`覆盖新档唯一实例、rank门槛、商店和掉落流转。是否已通过由协调者实际运行结果决定。

疾病分类、空气传播/接触病原免疫、病原雷达、自动造药、污染地形探测、感染传播、濒死复活与固定毒区均不属于本版已实现行为。静态伤害预算没有代替BattleSim、原生视觉、完整回归或职业实战胜率验证。
