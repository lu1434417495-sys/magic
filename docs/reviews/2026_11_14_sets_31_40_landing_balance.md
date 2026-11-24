# 套装31–40：平衡与落地验收

起始基线为 `main` / `3888b8a` 的共享脏工作区。验收期间其他并行工作将共享分支推进至 `39a97b3`；本轮证据针对实际工作区输入，最终构建后没有更新的C#输入，不能把共享分支的其他提交当成本轮提交。本轮新增十套正式内容；此前已经实现的套装不计入十套。沿用原作者资料的100个物品ID、中文名、价格和槽位，重新制定数值与机制；旧设计中的未实现效果不作为本轮完成声明。

## 本轮范围

- 100件装备、10套定义、42档阈值、112个trait、10个装备能力包、29个固定一级装备技能。
- 生产内容分布于 `data/configs/json/{items,gear_sets,traits,equipment_abilities,skills}/`，没有新增装备能力handler或具体物品ID的战斗规则分支。
- `GameSession.UniqueEquipment.cs` 将十套加入现有新世界唯一装备注册表。获取门槛是主角最高单职业rank12，全部使用稳定原实例；没有旧档补发或迁移。
- 两个内容子代理与协调者并行开发，实际分工为31–35、36/37/40、38/39；另有独立测试与静态核对。协调者负责全局注册、集成和统一验证。

## 强度预算与职业适配

表中AC/HP/MP仅为十件物品的直接静态合计，不包括条件防护、套装阈值和角色本体。职业为战术适配，不是穿戴限制；当前正式职业只有弓箭手、狂战士、法师、圣骑士、牧师、盗贼和战士。吟游诗人与咒术师是套装主题。

| 套装 | AC / HP / MP | 适用构筑 | 核心收益与约束 |
|---|---|---|---|
| 31 风语者 | 6 / 30 / 25 | 弓箭手、机动法师 | 风刃、远程武器防护、团队转位；4D6直线伤害需2AP且每战1次；常规近战和法术绕过远程武器防护 |
| 32 水波行者 | 7 / 40 / 20 | 控场战士、近中距法师 | 有限水压倒地、寒冷减半；翻浪伤害与倒地各有独立豁免；终极锥形3AP且每日1次 |
| 33 地震先知 | 9 / 50 / 20 | 守点战士、守点法师 | 驻足AC与物理DR2、范围震波；真实移动立即解除驻足条件，元素伤害绕过物理减伤 |
| 34 夜幕吟游诗人 | 6 / 30 / 40 | 支援法师、团队支援构筑 | 雷鸣、心灵挽歌、近距鼓舞；鼓舞不含自身，2格内采样，120TU；攻击加值最高+2而非逐档相加 |
| 35 白鸦信使 | 6 / 30 / 25 | 盗贼、弓箭手、队伍侦察位 | 短传送、识隐、安全行动；传送需可见合法空位，不提供飞行或地图信号系统 |
| 36 红狐盗贼 | 6 / 30 / 10 | 近战盗贼，战士次选 | 单件另有攻击+1、敏捷+1；合格近战伏击1D6、限次闪步与隐形；远程不享受背刺 |
| 37 青蛇刺客 | 8 / 20 / 10 | 近战盗贼、战士 | 单件另有攻击+1；主动近战每命令每目标1D4毒，命令开始已中毒再加1D6；毒抗与体质豁免反制 |
| 38 金蝶幻术师 | 5 / 25 / 40 | 智力法师控制 | 幻觉混乱或震慑后恐惧；两动作共用每日一次池，意志成功全免；不生成幻象实体 |
| 39 紫晶心灵师 | 5 / 20 / 45 | 智力法师心灵输出 | 普通非装备心灵法术DC+1；2D8每战一次、4D10每日一次；意志成功半伤，装备动作不享受该普通法术DC加值 |
| 40 黑铁咒术师 | 9 / 25 / 30 | 近距法师、近战牧师 | 实际负能伤害转治疗、有限随身领域；无血目标不治疗且反噬；普通负能法术DC加值不作用无豁免汲取 |

金蝶与紫晶单件还各有移动容量+1、意志豁免合计+2；其他检定、条件AC、阈值奖励见两份当前实现文档。十套总价依次为99k、99k、103k、99k、99k、99k、109k、99k、109k、110k。

### 数值收敛和替换关系

本轮v3明确替换原设计的玩法数值与阈值方案。31–35使用2/4/7/10四档，36为2/3/6/9/10，37为2/4/6/8/10，38/39为3/6/9/10，40为2/5/8/10；不把旧阈值与新阈值同时注册。旧文档保留为作者意图资料，不代表当前实现。

设计审查将风语者候选的1AP/6D6范围爆发收敛为2AP/4D6/每战一次；轻甲法系HP收敛至20–30，水波40、驻足前排50。金蝶两种控制共用每日一次额度，避免满套在同一日连续兑现两个长控制。夜幕同类鼓舞取最高，不叠加为攻击+3；移容奖励不补当前移动点，也不解除行动锁。

黑铁领域故意沿用 `abyss_oppression_attack` 替换组，与深渊凝视沿用现有同类压制上限：同一来源同组取最高，跨来源最多选两个来源，因此两名来源可合计攻击-2，不会因每套各建一个组而突破此组来源上限。其他新usage group与旧套没有同名冲突。

### 可复算收益与限制

- 骰面均值：2D6=7、3D6=10.5、4D6=14、2D8=9、4D10=22。范围按实际覆盖1/3名敌人分别计量，例如4D6为14/42未豁免均值，不能按全部几何格数算人数；命中、幸运、豁免、抗性、溢出沿正式运行时处理。
- 120TU持续在80/160/320TU窗口的单次覆盖上限为80/120/120TU。40TU行动间隔、首事件5TU时，最多覆盖2/3/3次事件；时间相位、驱散、来源失效和站位都会降低实际收益。
- 驻足物理DR2在上述每名敌人各一次攻击事件假设下，上限分别4/6/6HP；三敌压力分别12/18/18HP。移动或元素攻击时为0，不将AC已经避免的攻击再次计为DR收益。
- 混乱改变武器行动，并不等于取消全部行动；震慑60TU与恐惧60TU分段计量。金蝶没有附赠混乱周期伤害，成功豁免没有控制收益。
- 每战与世界日次数分别核算，普通职业资源与AP不任意折算。装备技能固定一级，不新增职业熟练度或永久成长奖励。

这些是预算与受控场景分析，没有已校准的全职业、全阶段合格区间。强度结论限于本轮数值约束、反制与功能验证，不宣称BattleSim胜率或全职业平衡通过。

## 落地时发现并修复的缺陷

- 新套装最初没有加入显式新世界注册表。集成回归证明其既未生成唯一实例，也未进入阶位查询；补齐十个ID后，100件生成、rank11阻断/rank12原实例转移及重复获取失败均已验证。
- 红狐伏击payload显式声明 `require_unseen=true` 和 `require_ordinary_command=true`。正式正面/背面攻击对照抓到省略字段时正面也取得附伤的问题；当前要求未察觉或背面近战，保留每正常行动一次预算。
- 青蛇起手中毒同时取得同poison标签的1D4和1D6时，通用合并池用 `Sides=0` 表示异面骰，但二次聚合入口使用 `HasDice` 误判为空，导致两份附伤全部丢失。`BattleDamageResolver.Dice.cs` 改为已有的 `DicePoolRollIsEmpty` 判空；不改变全局 `HasDice`、掷骰规则、来源、减伤顺序或持久状态。生产普通攻击回归在旧行为失败；当前同时检查canonical preview的最大伤害增量及正式最大骰伤害增量为6。
- 新文件清理了会被canonical writer省略的空属性数组，原有Item JSON回归保持严格，不放宽断言。

上述通用修复只影响有效混骰池的聚合保留，玩家、敌方、预览及模拟沿用同一伤害owner；JSON ABI、定义、事件结构、存档结构和生命周期没有新增字段。AI/界面继续消费正式预览及来源定义，没有新增套装ID评分分支。未另行运行BattleSim或原生界面。

## 验证

2026-11-14最终验收结果：

- `dotnet build magic.csproj --nologo --verbosity quiet`：退出0，0警告、0错误。
- 重新构建当前离线CLI后，items、traits、gear_sets、equipment_abilities、skills五个完整生产域全部退出0、0诊断。
- 21项定向Godot回归全部正常结束、退出0；每项均启用 `--fail-on-output-error --lifecycle-correctness`，没有仅打印PASS后异常退出的结果。
- 100/100身份字段（ID、中文名、价格、槽位）与原作者资料一致；新文件均为文本。60个本轮路径的scoped `git diff --check` 退出0，保留两个共享C#文件中此前已有的修改。

| 回归范围 | 数量 | 入口 |
|---|---:|---|
| 本轮10套实际战斗、100件获取/阈值 | 3 | `run_sets_31_35_runtime_regression`、`run_sets_36_40_runtime_regression`、`run_sets_31_40_integration_regression` |
| 计数、次数摘要、旧套获取 | 5 | `run_gear_set_evaluation_regression`、`run_gear_set_battle_usage_summary_regression`、`run_high_tier_set_acquisition_regression`、`run_flame_mage_unique_acquisition_regression`、`run_northwind_traveler_acquisition_regression` |
| 内容与资源校验 | 4 | `run_gear_set_json_content_regression`、`run_item_json_content_regression`、`run_equipment_ability_content_registry_regression`、`run_resource_validation_regression` |
| 预览与AI | 3 | `run_equipment_ability_preview_integrity_regression`、`run_battle_ai_equipment_granted_skill_regression`、`run_equipment_defense_ai_damage_projection_regression` |
| 混骰与相关通用伤害 | 6 | `run_vipers_kiss_set_regression`、`run_equipment_spell_modifiers_regression`、`run_abyss_gazer_commands_regression`、`run_equipment_bonus_damage_replacement_regression`、`run_equipment_direct_effect_bonus_dice_regression`、`run_command_start_equipment_damage_regression` |

本轮新增入口可复跑：

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern run_sets_ --jobs 1 --fail-on-output-error --lifecycle-correctness --log-file <external-log-path>
```

新回归使用生产内容、真实装备来源和正式命令；覆盖方向/起手中毒、控制成功与失败分支、控制自然到期、不同伤害类型反制、站定/移动、来源失效、共享日额度、预览纯性及唯一原实例。通用AI回归不证明这29个动作在完整战斗中都能取得理想使用率；内容解析不替代战斗行为，测试中手设rank12不替代自然晋升获取。临时作者脚本和测试日志在核对后清理，结论保留于本文。

## 材料与范围限制

**每个职业最高rank为20，成长与完整强度评估按1–20设计；rank12只是本批套装的获取门槛。** 2026-11-14重新核对时，`data/configs/json/professions/content.json` 的七个职业仍配置为 `max_rank=5`，晋升条件覆盖至rank5；`ProfessionRuleService` 也按该配置拒绝超出 `ProfessionDefinition.MaxRank` 的晋升。这是当前配置未补齐6–20的实现缺口，不得表述为职业上限是5。rank12获取门禁已以受控状态验证，但本轮没有验证通过自然晋升取得套装。本轮没有改职业成长、旧档唯一池、专属装备美术或原生视觉效果；100件图标复用已有引擎资源。没有执行全量常规回归或BattleSim。

当前实现明细：[31–35](../design/progression/sets_31_35.md)、[36–40](../design/progression/sets_36_40.md)。设计与平衡输入：[31–35 v3](../proposals/inventory/sets_31_35_balanced_landing_2026_11_14.md)、[36–40](../proposals/inventory/sets_36_40_balanced_landing_2026_11_14.md)。
