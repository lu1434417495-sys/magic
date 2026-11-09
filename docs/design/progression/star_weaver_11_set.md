# 命运之织·未竟星图

> 集成日期：2026-10-21。生产定义、运行时、存档写回及界面已接入，专项与相邻回归、原生界面检查完成。
> 设计依据：[星辰织者 Set 11 强化版](../../proposals/inventory/star_weaver_11_set_detailed_design.md)。

## 定位与正式内容

`star_weaver_11_set` 是十件世界唯一传奇，主适配法师、次适配牧师。散件适用于 12–16 级，六件核心适用于 15–18 级，满套按 18–20 级设计。没有职业穿戴锁，不占武器槽。总基础买价 120,000，总基础卖价 60,000。

正式内容在 `data/configs/json/` 下的 `items/star_weaver_11_set.json`、`traits/star_weaver_11_set.json`、`gear_sets/star_weaver_11_set.json`、`equipment_abilities/star_weaver_11_set.json`、`skills/equipment_star_weaver_11.json`。四件护甲 ID 使用 `_11` 后缀，六件饰品保留 `acc_star_weaver_11_*`，与尚未落地的 Set 95 身份分开。

| 部件 | 固定收益 | 装备能力 |
|---|---|---|
| 星冠 | 护甲 AC +2、MP +10、感知检定 +4 | 夜间感知再 +4 |
| 星袍 | 护甲 AC +4、HP +30、MP +40 | 正常法术动态 DC +2 |
| 星纹护腕 | 护甲 AC +1、奥秘 +4 | 正常法术攻击 +2 |
| 星步靴 | 护甲 AC +1、移动容量 +2 | 适用的强制位移与倒地豁免 +3 |
| 星图披风 | 感知 +3、生存 +3 | 星辰步：1 AP、每日 3 次，传送至 8 格内可见合法空地 |
| 北极星项链 | HP +20、MP +20、生存 +3、医疗 +4 | 北极星光：1 AP、每日 3 次，6 格内自身或存活友方恢复 6D8+20 HP，清除恐惧、疯狂、目盲 |
| 流星之戒 | 全部正式攻击检定 +1 | 流星坠：2 AP、每日 3 次，8 格内可见地格半径 2，敌方受到 10D6 光耀；敏捷 DC22 成功半伤，失败且存活则倒地 120 TU |
| 银河之戒 | 六类豁免 +2 | 银河引力：2 AP、每日 3 次，8 格内单个敌人受到 8D8 钝击；力量 DC22 成功半伤，失败且存活则向施术者拉近最多 3 格 |
| 观星镜 | MP +30 | 观星定数：免费准备、每日 2 次，8 格内自身或友方下一次攻击或豁免使用自然骰 20，持续 360 TU |
| 徽章 | 感知 +2、生存 +2 | 全天半径 3 格自身与友方攻击 +1；星光庇护：1 AP、每日 2 次，为同范围存活友方提供 40 临时 HP，持续 360 TU |

所有装备动作消耗 0 MP。星冠、星袍为轻甲，敏捷 AC 上限为 6。固定总计护甲 AC +8、HP +50、物品 MP +100。满套含三件奖励后 MP +120；正常法术攻击合计 +6、动态 DC +4；徽章范围内自身六类豁免合计 +5。

## 3 / 6 / 9 / 10 阈值

| 件数 | 收益 |
|---:|---|
| 3 | MP +20，正常法术攻击 +2、动态 DC +2 |
| 6 | 正常法术伤害 +30%；开战时已满足条件者取得四枚预兆 `[3,8,15,19]`，启用编入星图 |
| 9 | 正常法术 MP 费用减 30%；半径 3 格自身与友方六类豁免 +3；满足授权条件的套装预兆实际用于检定后，原分配者恢复 10 MP |
| 10 | 正常法术伤害升级至 +50%，替换 +30%；开战池升级为 `[1,1,15,18,20,20]`；每日一次正常致命伤害拦截，恢复至最大 HP 的 35%，至少 30 且不超过上限，再授予 40 临时 HP / 360 TU |

正常法术伤害取最高档，满套不会叠成 +80%。减耗向上取整，正费用至少为 1。两枚戒指的固定 DC22 与装备来源伤害不会再吃本套正常法术 DC、伤害增幅。致命恢复按现有百分比四舍五入。临时生命使用现有单一池，较小授予不覆盖较大剩余量，不新增第二个可叠加生命池。

## 预兆状态与命令

`EquipmentPredeterminedRollProfileDefinition` 为 Pool、Fixed、Recovery 三种类型。`BattleState.PredeterminedRolls` 持有开战资格、稳定槽、已分配记录、正常行动序号、准备额度、兑现记录与变更通知；`BattleUnitState.PredeterminedRolls` 持有目标的攻击／豁免标记。`BattleRuntimeModule.PredeterminedRolls` 负责当前来源、目标、视线、距离与行动窗口验证，`BattlePredeterminedRollRules` 提交分配、消费与一次性恢复。

`PrepareRoll` 是独立战术准备命令。它不消耗 AP、MP、移动力或 TU，不触发施法后效果，也不结束当前行动。只有已被 timeline 接受的自身正常行动、命令空闲时可用；即使剩余 AP 为 0，也不能重新打开已经结束的行动。观星镜与套装池共用每次正常行动一次的额度。面向选择、打开界面、反击、复活和换装都不增加该序号。

目标为 8 格内可见存活单位，采用正式视线、屏障与占格距离。自身／友方可选下一次攻击或豁免；套装预兆可给敌方下一次豁免，观星镜不能用于敌方。同一目标、同一检定类别只能持有一个标记，不能覆盖；攻击与豁免可各有一个。验证全部通过后才一起提交槽／日次数、准备额度与标记。

仅初始 roster 存活且达到六件的角色获得本场池。首次战中凑齐、迟到或接收装备不能生成新池。六至九件使用原四槽；满套提升未分配原槽并追加两个稳定槽。降档禁用高档槽，重新凑齐只恢复剩余槽的可用性，不恢复已经花掉的槽；已授予目标的数值不随换装改变。

真正进入攻击或豁免检定时才使用固定自然 d20；优势／劣势、自然 1 重掷和失败重掷均被本次固定值取代。自然 1/20、AC/DC、属性与暴击规则仍由原 resolver 决定。高幸运 gate 独立结算；若它已经提前决定攻击结果而没有进入自然攻击 d20，预兆保留。完全免疫或无检定效果也不消费。

目标死亡、离场或 360 TU 到期使标记失效，不退款。原分配者死亡或卸装不会撤销已经授予的标记。只有分配时已达到九件的套装标记携带一次性 10 MP 授权；镜子没有。实际检定提交时先提交消费／兑现账本和 MP 变更，再通知批次刷新。来源必须仍存活，恢复不超过当前上限；溢出、来源死亡或失效标记均不补领。

## 技能与临时生命接线

北极星光将提案的“混乱”对应到现有真实状态 `madness`（疯狂）：它降低认知并可导致敌我不分行动。净化只清除 `frightened`、`madness`、`blind`，不会清除通用 `marked` 标记或其他减益；未新增无消费者的 `confused` 状态。

流星伤害上的 `save_failure_status_id=prone` 复用同一次敏捷豁免。银河使用通用 `damage_save_failed` 后继条件和 `pull_toward_source` 位移模式，单一伤害豁免失败且目标存活后才启动逐格拉近，不额外掷骰。当前该后继合同限定一个敌方目标、一个带豁免的伤害效果和一个拉近效果。路径使用正式遍历、占格、屏障和逐格地形接触；混合伤害／位移检定显式携带 `IncludesForcedMoveRider`，使适用控制豁免加成进入同一个检定。

满套保命使用通用 `temporary_hit_points.trigger=fatal_intercept`，引用本 binding 内的致命拦截 ID，只有实际成功的胜者恢复 HP 后才能授予临时生命。它替代提案中设想的内部 `trigger_skill` 形式，避免用普通护盾冒充临时 HP；玩家效果不变。正式执行与 detached preview 复用该授予规则。

## UI、预览和 AI

Runtime、facade、HUD 与 BattleMapPanel 共用 typed 选项和目标标记查询。选项显示自然骰、独立槽、剩余次数及不可用原因，选择检定类别和目标后经 canonical Preview/Issue 提交。重复数值的槽保持独立身份。目标悬停展示下一次检定的固定值与剩余 TU。

预览使用 detached state；池、已授予标记、原分配者和兑现记录均被复制。连续攻击的高幸运分支区分尚未消费与已经消费的预兆，避免每一段都重复使用同一个固定骰。预览不改变正式 RNG、日次数、额度、MP 或标记。

AI 首版限定已选定且可执行法术的两步场景：给实际需要豁免、非免疫敌方准备自然 1，或给当前命中不足 100% 的自身攻击准备自然 20。它随后重新评估法术，不把准备本身算成立即伤害、硬控或回蓝；中间骰值、队友未来计划和跨轮资源优化由玩家安排。

## 世界获取与保存

新档注册十个世界唯一实例并存放在 reserve，主角最高单职业 rank ≥12 时才允许正式商店／战利品路径取出。门槛不合计多个职业，也不读取队友等级。日次数沿原装备实例的 usage/save/writeback 持久化，装备转交不重置。战斗预兆池、标记和准备额度离战清除，不新增世界存档版本或旧档补发。

当前生产职业配置最高 rank 仍为 5，设计上限为 20；自然流程获得本套仍依赖 12 级及以上成长内容开放。功能验收不代表 18–20 级完整构筑、自然收集或长期平衡已验收。

## 验证记录

- 最终 `dotnet build magic.csproj --no-restore` 退出 0，0 警告、0 错误；正式内容加载及 `skills,equipment_abilities` Schema 导出成功。
- 八项新增专项 runner 最终均通过并正常退出 0：`run_star_weaver_content_regression`、`run_star_weaver_equipment_skills_regression`、`run_star_weaver_fatal_protection_regression`、`run_star_weaver_acquisition_persistence_regression`、`run_predetermined_roll_regression`、`run_predetermined_roll_command_regression`、`run_predetermined_roll_ai_regression`、`run_predetermined_roll_panel_regression`。
- 七项相邻 runner 最终均通过并正常退出 0：`run_equipment_spell_modifiers_regression`、`run_equipment_save_modifier_regression`、`run_battle_unit_state_schema_contract_regression`、`run_battle_ai_mutation_guard_regression`、`run_ability_check_service_regression`、`run_equipment_ability_json_content_regression`、`run_content_json_schema_export_regression`。Headless 执行使用 `--fail-on-output-error --lifecycle-correctness`；AI mutation guard 中主动触发的负例诊断与失败断言分开判定。
- 正式十件内容经 CharacterManagement／BattleUnitFactory 和真实技能命令验证传送、精准净化、流星同次豁免倒地、银河同次豁免拉拽、固定 DC22、装备伤害不吃正常法术倍率与单一临时生命池。补充验证银河的位移加值不污染途中地形豁免，屏障预览与实际可穿越路径一致。
- 新档唯一实例与正式战利品入口验证主角最高单职业 rank 11 拒绝、12 允许。真实镜子准备两次，经战斗结算写回和磁盘卸载重载后保持同实例、同日额度耗尽及其余九件 reserve；次日恢复两次。等级门槛探测结束后恢复合法成长记录再保存，未放宽生产存档校验。
- 最终原生 Vulkan／Forward+ `run_predetermined_roll_panel_regression` 退出 0，shutdown failures=0。已检查 1280×720 的正式 BattleMapPanel 确定性场景：620×390 居中弹窗、重复 20 独立槽、攻击／豁免选择、隐藏敌人不出现在目标列表、目标固定值与剩余 TU。此证据是正式渲染路径的场景夹具，不是自然玩家旅程。
- 首轮发现的配置错误、测试夹具成长记录／控制 flag／加载等待问题，以及新增 codec 字段的计数合同均已修正并复验。临时截图与日志检查后清理，不作为长期交付文件。
- 未运行完整常规套件、BattleSim 或 1–20 级自然收集旅程；当前职业 rank 5 上限与本套 rank 12 获取门槛的生产缺口仍按上节说明保留。
