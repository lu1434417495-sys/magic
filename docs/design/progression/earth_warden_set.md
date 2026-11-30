# 大地守护者首版战斗核心

> 2026-11-13 验收：生产战斗与获取两项runner已实际通过（exit 0，严格输出及生命周期检查）；构建0警告/0错误。综合平衡与最终检查范围见[本轮记录](../../reviews/2026_11_13_four_set_landing_balance.md)。

更新：2026-11-13。正式 ID：`earth_warden_set`，展示名“磐石之环·不动山岳”。当前为 v3 内容与运行时接入；验证结果由本轮协调者的实际构建/runner记录给出，本文不把编写回归等同于执行通过。

## 生产内容与规则

十原成员：头冠、板甲、拳套、重靴，以及尾缀 `_5` 的斗篷、项链、磐石戒、扎根戒、种子袋、徽章。基础买价总125000，卖价为基础买价50%。正式文件位于 `data/configs/json/{items,traits,equipment_abilities,gear_sets}/earth_warden_set.json`，技能位于 `skills/equipment_earth_warden.json`；strict JSON进入进程ContentSnapshot，不使用生产`.tres`。

四件：HP上限10；驻足者自身物理主直接伤害DR1。六件：力量豁免2；驻足者1格内其他友方同组DR1。八件：1格内敌方攻击-1，同组每来源取最高且至多两个来源。十件：每战一次2 AP的山岳堡垒240 TU，自身额外AC1，2格内全体友方物理DR3，其他友方免疫倒地和强制位移。DR共组取最高，至少保留1点正伤害。

板甲驻足AC2与扎根戒驻足AC1共组取最高。驻足由`BattleEquipmentDefenseState`完整正常行动/成功位移事实维护；`check_auras.require_stationary`通过`BattleEquipmentCheckAuraRules.CoversTarget/CoversCell`统一门禁，执行、预览、AI复用正式查询。`fortress_form`的友方AC可为0但控制免疫必非空。本套没有百分比整次guard或暴击降级。

头冠体质豁免2、重靴力量豁免2。重靴无条件免疫倒地与强制位移，扎根戒在驻足时提供相同免疫。拳套只替换真实徒手基础骰为1D8钝击，主手持武器时不追加骰；本版不额外声明魔法攻击抗性绕过。

## 主动、预览与生命周期

| 动作 | 正式消费与行为 |
|---|---|
| `equipment_earth_stone_skin` | 磐石戒每日一次，1 AP；12临时生命120 TU，使用既有唯一临时生命池 |
| `equipment_earth_healing_flower` | 种子袋每日一次，2 AP；自身半径1存活友方恢复2D8 |
| `equipment_earth_fortress` | 套装每战一次，2 AP；绑定来源形态240 TU、同源状态门禁的DR3与真实控制领域 |
| `equipment_earth_grasp` | 每日一次，2 AP；满套且形态存在才可提交，自身半径3敌方力量豁免失败定身60 TU，DC=8+力量调整值+人物等级熟练 |

形态与束缚分开binding：形态binding仅授予形态技能，其无条件后置reaction允许现有detached激活预览与AI读取实际DR增益；束缚binding以正式availability condition查询形态，避免束缚误刷新形态。命令提交再次走同一个availability校验。状态只限制现有`rooted`移动规则，不禁止攻击、施法，也不产生强制位移免疫。

形态采用`gear_set_battle`用量owner，拆穿/切换锚点不会补充次数；每日动作用实例账本，世界日变化才恢复。形态到期、来源失效、死亡与战斗退出按既有temporal/defense owner清理。已完成的治疗不回滚，岩甲不是源绑定池；已施加的定身保留至自身到期/驱散。

每日恢复与正常行动限次分别生效：日界不会让本次正常行动已用过的同一授予动作再次可用，下一次正常行动开始后才可使用新一天的额度。

## 获取与明确范围

`minimum_main_character_highest_profession_rank=12`；新档唯一池只mint十个原始成员，商店与掉落转移原实例，普通随机装备生成拒绝复制。最高单职业rank属于主角，不接受队友等级、角色总等级或多个职业相加代替。无旧档补发。职业设计与当前生产配置上限均为rank20；rank12门槛的规则验证不替代自然获取或平衡验收。

v2复杂震反替换为邻敌威压，自动全钝击吸收替换为主动临时生命，种子三选一缩为治疗花。六件位移距离减半、倒地豁免优势、世界震感、灾害预警、荆棘场与真正树干掩体均未实现；本版不把它们写作有效能力。数值及取舍见`docs/proposals/inventory/earth_warden_balanced_landing_v3.md`。

聚焦回归：`tests/battle_runtime/runtime/run_earth_warden_set_regression.cs`覆盖生产成员/阈值、真实伤害、驻足、主动执行、状态门禁、AI入口、预览不变、到期与来源清理；`tests/equipment/run_earth_warden_acquisition_regression.cs`覆盖新档唯一实例、rank12商店和掉落门槛。未执行全量回归、BattleSim、原生视觉或自然成长获取验证。
