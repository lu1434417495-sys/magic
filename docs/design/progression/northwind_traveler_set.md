# 北风旅者：当前生产内容

> 2026-11-13 验收：生产战斗与获取两项runner已实际通过（exit 0，严格输出及生命周期检查）；自由/图腾显式`source_bound=true`，既有钢墙快照增益的卸装后持续合同也已恢复回归通过。综合平衡与检查范围见[本轮记录](../../reviews/2026_11_13_four_set_landing_balance.md)。

核对日期：2026-11-13。本页描述本轮 v3 的生产JSON及其真实通用消费者；执行验收结果由本轮协调者的构建/回归记录提供。数值取舍见[平衡v3](../../proposals/inventory/northwind_traveler_balanced_landing_v3.md)，旧详细设计中的自动脱缚、移动末端追加格和攻击前自动闪步未实现，也不属于本版文案。

## 内容与定位

`northwind_traveler_set` 为世界唯一十件轻装机动支援套装。四甲六饰品，不占武器槽，不限职业；盗贼、弓箭手主适配，战士追击及施法者支援也可选。设计职业范围1–20；新档获取使用主角最高单职业rank12。当前职业最高rank5的生产缺口意味着该门槛尚未自然可达，不能把手配回归当作自然获取验证。

| 槽 | 成员ID | 主要生产收益 |
|---|---|---|
| head | armor_northwind_traveler_head | AC1，生存/感知各2 |
| body | armor_northwind_traveler_body | AC3、HP40、闪避AC1 |
| hands | armor_northwind_traveler_hands | AC1、运动2，风刃 |
| feet | armor_northwind_traveler_feet | AC1、同组移动容量1，顺风准备 |
| cloak | acc_northwind_traveler_cloak | 生存3、寒冷half、远程武器情境AC1 |
| necklace | acc_northwind_traveler_necklace | 自然3、生存2，冰晶庇护 |
| ring_1 | acc_northwind_traveler_ring_1 | 攻击1、近战攻击可选冻伤1D6，每战3个命中段 |
| ring_2 | acc_northwind_traveler_ring_2 | 敏捷1、敏捷豁免2 |
| special_trinket | acc_northwind_traveler_trinket | MP20，冰狼引路 |
| badge | acc_northwind_traveler_badge | HP20、自然/生存各1，出发信号 |

四甲AC6、HP60、MP20、闪避AC1、攻击1、敏捷1；总买价114000、基础卖价57000。头/身体敏捷上限6。图标借用已登记的现有纹理，未制作独立媒体。

## 动作和阈值

| 来源 | 动作/奖励 | 正式限制 |
|---|---|---|
| 手套 | 风刃 | 1AP，6格单敌方，3D6挥砍，敏捷DC16成功半伤，日3 |
| 鞋 | 顺风而行 | 1AP，准备下一次正常行动容量额外+1，战1 |
| 项链 | 冰晶庇护 | 1AP，4格自身/单友方，15%目标最大HP临时生命与AC2，120TU，日2 |
| 图腾 | 冰狼引路 | 2AP，4格单个其他友方，净化rooted/pinned/slow、容量额外+3，120TU，战1 |
| 徽章 | 出发信号 | 1AP，自身及2格友方攻击/豁免1，120TU，战1 |
| 2件 | 顺风之路 | 同组容量2取代鞋1；雪/泥/浅水基础移动加耗豁免 |
| 3件 | 行者脱缚 | 1AP，自身净化rooted/pinned/slow，战2 |
| 6件 | 余风续步 | 1AP，选6格敌人和远离它的正交方向，直线撤步至多3格，战2 |
| 9件 | 北风闪步 | 1AP，主动3格合法可见格blink，战2 |
| 10件 | 自由之风 | 2AP，日1，自身与施放时2格可见友方净化指定控制；240TU额外容量1、精确rooted/pinned/slow免疫与借机免疫 |

图腾与自由之风的移动贡献共用替换组，取最大值，不相加；与静态两件及鞋的下一行动准备分别聚合。所有容量变化只改变容量，不恢复当前移动点、清行动锁或重开行动。团队受益者离开范围仍保留，后来进入者不补发。普通净化保留不可净化聚合状态，免疫不隐式删除旧控制；眩晕、恐惧、静滞与强制位移不在免疫范围内。

六件遵循已有source_retreat的逐步地面/占格/屏障/接触规则；九件遵循正式blink落位和可见性规则。前者不花普通移动点，后者不是攻击前反应。两件不消除状态/领域附加费用，不允许非法深水或穿墙。霜冻戒为近战burst，弓箭手的远程攻击不获取该附伤。

## 数据、状态与生命周期

- `data/configs/json/{items,traits,gear_sets,equipment_abilities}/northwind_traveler_set.json` 发布十成员、静态属性/抗性、阈值、bindings与授予动作；技能发布于 `data/configs/json/skills/equipment_northwind_traveler.json`。
- 实际动作从`BattleSkillAvailabilityService`进入canonical preview/IssueCommand；伤害/豁免、撤步、blink、临时生命分别复用既有正式owner。图腾与三/十件由扩展后的typed `temporary_ally_defense`执行。
- 三/六/九件采用`gear_set_battle`用量owner；单件次数绑定稳定实例，十件每日额度锚定唯一徽章。预览不消费正式次数，卸装重装不返还。正常日界线/战斗写回沿已有账本，不增加套装持久状态或旧档迁移。
- 临时团队贡献使用绝对TU，保存明确来源key；来源死亡/移除、失去阈值或到期时跨单位清除，detached clone持有独立可变状态。临时生命是单池，卸下项链清除该来源的临时生命和AC贡献。
- 十件必须包含徽章。有效件数来自不同、正确槽位、耐久大于零的成员，不能靠tag或重复成员刷阈值。

## 回归与已知边界

`tests/battle_runtime/runtime/run_northwind_traveler_set_regression.cs` 覆盖生产十成员/五阈值、分组容量与地形费用、真实风刃/霜冻戒执行、鞋下一行动准备、选定友方临时生命、主动撤步/blink、精确净化/受保护状态、真实用量、克隆/重复预览无污染、团队施放快照、到期与来源失效。

`tests/equipment/run_northwind_traveler_acquisition_regression.cs` 通过新档唯一池、正式商店与指定/随机战利品路径验证十个稳定实例、主角rank11拒绝/rank12放行；角色总等级、队友等级和多职业等级和不能绕过门禁。协调者负责将本套加入新档唯一套装注册并串行构建/运行。

没有完整世界环境保护/旅行/导航、飞行、冰狼实体召唤或旧档自动补发。未以该回归证明战斗平衡、性能、自然rank12获取、完整整局AI策略或原生视觉效果。当前分支最终构建与runner退出状态以本轮交付说明为准。
