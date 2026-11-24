# 41–50 套装落地、强度预算与验收（2026-11-14）

本轮由三个子代理分别负责41–44、45–47和48–50，协调者统一审查职业适配、强度、共享注册及验收。新增十套、100件正式装备，完成物品、特性、套装阈值、装备能力、装备技能和新档世界唯一池接线。全部沿用现有typed机制，没有新增套装ID运行时分支、框架字段、存档版本、兼容迁移或媒体资源。

落地前方案：[41–44](../proposals/inventory/sets_41_44_balanced_landing_2026_11_14.md)、[45–47](../proposals/inventory/sets_45_47_balanced_landing_2026_11_14.md)、[48–50](../proposals/inventory/sets_48_50_balanced_landing_2026_11_14.md)。当前内容：[41–44](../design/progression/sets_41_44.md)、[45–47](../design/progression/sets_45_47.md)、[48–50](../design/progression/sets_48_50.md)。原作者稿是意图来源，实际效果以生产JSON和当前内容说明为准。

## 职业适配与强度约束

职业设计范围为1–20，rank12是获取门槛。各套十件世界唯一，2/4/7/10件累计阈值，满套必须包含徽章；星辰四件预兆也必须包含徽章，并由该物理实例承担每日次数。无职业穿戴锁，以下是适配建议而非新增职业或专属限制。静态AC/HP/MP包含物品和阈值的直接平面加值，不包含职业基础、敏捷AC、条件减伤、临时生命或治疗。

| 号 / 套装 | 主要适配 | 满套AC / HP / MP | 核心收益与约束 |
|---|---|---|---|
| 41 太阳圣骑士 | 圣武士、战士；牧师支援 | 6 / 50 / 20 | 近战主动武器每指令每目标额外1D4光辉；每战单体光辉；每日单体15%最大HP临时生命和AC2，120 TU |
| 42 虚空守望者 | 战士、圣武士；重甲法师 | 6 / 50 / 20 | 心灵半伤、恐惧豁免；有限击退与每日3格合法传送，不免疫全部物理或强制位移 |
| 43 自然守护者 | 牧师、控场法师；弓箭手支援 | 4 / 50 / 20 | 单件每日有限近疗、毒素豁免；每战单体缠绕；每日最多四名可见友方各10%最大HP治疗 |
| 44 符文铁匠 | 战士、圣武士；守点法师 | 4 / 50 / 20 | 驻足AC2、每战力场震荡；每日120 TU驻足斩刺钝DR2；移动和元素伤害反制 |
| 45 灵魂收割者 | 战士、狂战士、盗贼；负能法师 | 5 / 30 / 10 | 本人杀死敌方后2D6恢复、120 TU冷却；保命存活和无灵类别不兑现；负能法术DC1及有限范围释放 |
| 46 时空旅者 | 法师、牧师、弓箭手；盗贼 | 5 / 20 / 30 | 开战进度5、有限60 TU减速、120 TU免借机；每日3D8自疗和60 TU AC2，不回滚资源 |
| 47 梦境织者 | 智力法师；有智力投入的牧师 | 5 / 20 / 35 | 每战两次豁免睡眠120 TU，正伤害醒转并清醒防链；每日只对睡眠敌人的3D8心灵入侵 |
| 48 深渊潜行者 | 力量战士、力量盗贼；敏捷盗贼取伏击 | 5 / 50 / 10 | 隐匿或背面近战每正常行动一次1D6寒伤；力量施术的有限单体束缚；低力量构筑控制DC较低 |
| 49 星辰观测者 | 法师；预兆支援牧师 | 5 / 20 / 55 | 徽章每日一次自然15预兆，仍需达到正式检定目标；每日半径1陨星，只伤敌人 |
| 50 混沌使者 | 智力法师；有智力投入的牧师 | 5 / 20 / 55 | 每战火焰弹、普通火焰法术DC1；每日闪电伤害豁免失败后等概率三种60 TU控制，预览展示概率 |

41–45的物品常驻攻击加值各1，其余为0；没有常驻额外AP或通用法术DC。45/47/50的DC1只作用于对应伤害类型的普通非装备法术，不回加到本套装备动作。41–44采用固定DC16；45–50动态动作沿`8 + 对应属性修正 + spell_proficiency_bonus`，48取力量，其余动态动作取智力。控制的目标豁免属性另由技能声明，不能与施术属性混同。敏捷盗贼、低智力牧师等构筑的收益需据此折减。

静态预算不把几何覆盖格数当目标数：3D6均值10.5，2D8为9，3D8为13.5，4D6为14；成功半伤按最终整数向下取整时分别为5、4.25、6.5、6.75。单目标限次动作面对三个敌人仍仅影响其中一人。符文4D6范围命中1/3人时未豁免上界14/42，星辰3D8范围为13.5/40.5；这些数值尚未计抗性、豁免、溢出或站位成本。

以动态DC15、目标豁免3的受控探针计算，失败率55%；3D6半伤动作期望8.025/目标，3D8期望10.35/目标。60/120 TU状态在80/160/320 TU观察窗最多覆盖60/60/60或80/120/120 TU，实际行动次数还取决于时间相位。束缚不是震慑，免借机不抵消一般攻击，固定自然15不等于自动命中。太阳附伤按指令而非正常行动限次；独立近战指令可以分别触发，深渊伏击则有正常行动账本。

移除了旧稿无界时间回溯、自动成功/失手、无限附伤、多召唤、任意附魔解锁和叙事物品生成。治疗受缺失HP封顶，临时生命不创造可无限叠加的第二资源池，限次与冷却分别核算。本轮给出可复算预算和受控行为证据，没有把它们称作全职业实战平衡通过。

## 实现与修正

- 正式链为strict JSON → immutable `ContentSnapshot` → 有效装备/阈值投影 → canonical命令预览与提交 → 既有HUD/AI、状态和写回消费者。共享生产C#仅在`GameSession.UniqueEquipment.cs`增加十个新档注册ID。
- 时间减缓最初尝试自定义状态加移动参数；核对后改用正式`slow`语义和`power=1`，以实际移动成本查询验证+1，保留攻击检定-1。没有新增无效字段或放宽schema。
- 灵魂治疗要求敌对目标、致死伤害事实及最终目标HP为0。伤害链先完成致死拦截，再检查最终HP；同阵营死亡和被保命效果救回都不恢复生命，也不抢占冷却。
- 星辰固定预兆只能使用`equipment_fixed`来源，故绑定物理徽章并以有效四件trait为门禁；四件阈值也强制徽章，避免换用量锚刷新每日次数。
- 虚空击退的豁免走独立special技能链，首轮测试未能通过伤害resolver控制其骰值。改用正式预兆设置下一次豁免自然1/20后，推开与抵抗分支均被验证；未改弱断言或取消豁免。
- 装备图标复用已存在的引擎槽位资源，没有制作专属美术。没有修改职业晋升、旧档唯一池、掉落概率或无关脏工作树内容。
- 物品canonical回归发现45–47三份JSON含七处空`attribute_modifiers`数组；当前schema的OptionalList规范写出会省略空数组，现已删除并复验。没有改数值、断言、schema或默认语义。

## 验证

最终`dotnet build magic.csproj --nologo --verbosity quiet`退出0，0警告、0错误。主工程构建先于所有最终Godot运行。

七项`run_sets_`回归最终全部通过、正常退出0，启用`--fail-on-output-error --lifecycle-correctness`，shutdown报告failures均为0：

- 三个新增战斗入口：`run_sets_41_44_runtime_regression`、`run_sets_45_47_runtime_regression`、`run_sets_48_50_runtime_regression`。
- 新增`run_sets_41_50_integration_regression`：100件新档唯一实例、磁盘保存卸载重载后的同身份、准确件数阈值、损坏/非法槽/卸装、正式战斗来源及技能可用性、rank11阻断/rank12原实例获取、重复获取拒绝。
- 三个相邻批次入口：`run_sets_31_35_runtime_regression`、`run_sets_36_40_runtime_regression`、`run_sets_31_40_integration_regression`。

新增战斗证据包括实际伤害/治疗、附伤方向和每行动额度、成功与失败豁免、范围敌我筛选、预兆实际消费及自然15仍失败、随机控制概率投影、睡眠醒转、防护到期、真实移动取消驻足、来源清理、同阵营和保命反例。未将只读取JSON或状态存在视为以上全部行为的证明。

另外14项相邻回归最终均正常退出0、无输出错误或lifecycle失败，合计21个唯一入口通过。物品canonical检查首轮失败，按上节修复后独立复跑通过；没有把失败首轮记成通过。

| 相邻范围 | 数量 | 入口 |
|---|---:|---|
| 套装评估、用量摘要、旧套获取 | 3 | `run_gear_set_evaluation_regression`、`run_gear_set_battle_usage_summary_regression`、`run_high_tier_set_acquisition_regression` |
| 严格内容与资源发布 | 4 | `run_gear_set_json_content_regression`、`run_item_json_content_regression`、`run_equipment_ability_content_registry_regression`、`run_resource_validation_regression` |
| 预览与AI | 3 | `run_equipment_ability_preview_integrity_regression`、`run_battle_ai_equipment_granted_skill_regression`、`run_equipment_defense_ai_damage_projection_regression` |
| 预兆、伏击、来源绑定与既有日次数持久化 | 4 | `run_predetermined_roll_command_regression`、`run_equipment_ambush_regression`、`run_equipment_source_bound_status_cleanup_regression`、`run_star_weaver_acquisition_persistence_regression` |

重新构建离线CLI后，items / traits / gear_sets / equipment_abilities / skills五个完整生产域均退出0、0诊断；最终各域分别发布598 / 903 / 49 / 103 / 959项。离线CLI只证明域内schema与局部规则；跨表引用、引擎资源和正式快照由Godot内容回归另行验证。100/100新物品的ID、中文名、基础价格和槽位与原作者两份资料一致。

交付检查覆盖本轮63个路径，无空白错误；与任务前副本比较，共享注册文件仅增加十个ID、未删除原内容。新增61个工作树条目均属于本轮正式文本内容、说明或回归，没有新增媒体或临时报表。保留共享工作树既有改动。临时作者脚本、核对副本和完整运行日志在核对后删除，本记录保留命令、退出状态和结论，不提供失效的截图或日志链接。

复跑核心入口：

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern run_sets_ --jobs 1 --fail-on-output-error --lifecycle-correctness --log-file <external-log-path>
```

## 范围限制

当前七个职业的生产晋升配置仍只覆盖至rank5，职业设计上限为rank20。测试中受控设置rank12只证明获取门禁和唯一实例流转，不代表自然晋升或收集旅程已打通。没有旧档补发或迁移；这些新套装进入新世界的唯一池。

没有执行BattleSim、完整常规套件、自然rank12玩家旅程、专属美术或原生HUD/4K验收；各新套装日动作的完整跨战/跨日玩家旅程也不是本轮新增runner的全部覆盖范围。原有通用日次数持久化回归与本轮同战额度检查应分开理解。
