# 晨光圣骑士实施验收与详细测试用例

日期：2026-10-18。范围：[v6 详细设计](../proposals/inventory/dawn_paladin_set_detailed_design.md)的生产内容、运行时、获取和回归。以下区分**测试用例的预期**与末尾的**实际执行记录**；不能用用例已编写代替运行通过。

## 固定验收基线

- 世界唯一传奇十件，槽位和基础价格总和 132,000 不变；新世界全部进入既有随机唯一实例池，无等级、章节、件数门槛或专属保底。
- 项链固定 MP+150，两戒各固定 MP+100；二件套 MP+10%，先固定后百分比；不因穿戴回满资源。
- 门槛 2/5/8/10；攻击与豁免光环各自同组取最高，救援同一 HP 变化八件优先胸甲，光耀附伤每指令每目标最多一包。
- 临时生命是独立池：护盾→装备充能吸收→临时生命→实际 HP→致死仲裁→越线救援。它不是治疗、最大 HP 或额外复活。
- 戒指首次失败重掷沿用优势/劣势，第二结果必须接受；同一物品实例在一战中转移不恢复用量。
- 用户已确认删除护手原稿“被擒抱／束缚目标力量检定+2”；最终保留护甲AC+1、攻击检定+1、合格近战主段附加1D6光耀。该条不再属于待接入范围。

## 内容、属性与获取

主入口：`tests/progression/schema/run_dawn_paladin_content_regression.cs`、`tests/equipment/run_dawn_paladin_acquisition_regression.cs`。

| 编号 | 操作／输入 | 明确预期 |
|---|---|---|
| C01 | 从正式 Process ContentSnapshot 读取套装 | 十个冻结物品 ID、十个槽位、四个门槛齐全，价格合计132000 |
| C02 | 逐个生成传奇实例 | 传奇品质、基础耐久200，不滚随机固定能力 |
| C03 | 汇总单件固定属性 | 护甲AC10、偏斜AC1、HP50、攻击2、MP350、意志2、移动上限1 |
| C04 | 基础MP100，仅穿项链 | 最大MP250，单件没有百分比MP |
| C05 | C04再穿一件无MP配件 | 二件套生效，最大MP275 |
| C06 | 基础MP100，项链+双戒／十件全套 | 两种均为最大MP495，百分比不被重复累计 |
| C07 | 从两件拆到一件 | 二件奖励消失，项链单件回到250 |
| C08 | 穿1/2/4/5/7/8/9/10件 | 只激活已达到的2/5/8/10门槛 |
| C09 | 新世界初始化 | 十个不同晨光实例同时可用，不按进度分批加入 |
| C10 | 通过唯一池取出、转移、返还实例 | 同一物理实例身份不变，无重复铸造 |
| C11 | 普通随机装备生成尝试创建世界唯一成员 | 拒绝绕过唯一池复制 |

## 临时生命与救援

主入口：`run_battle_temporary_hit_points_regression.cs`、`run_equipment_temporary_hp_rescue_regression.cs`、`run_dawn_paladin_set_regression.cs`。

| 编号 | 操作／输入 | 明确预期 |
|---|---|---|
| T01 | 空池授予、大池替换、小池覆盖尝试 | 空池建立；更大池替换；较小池不改变当前池 |
| T02 | 等值池具有更晚／更早到期TU | 仅更晚时延长；不叠加池值 |
| T03 | 同次伤害具有护盾、充能吸收和临时池 | 按固定顺序吸收；各通道独立报告，最终才扣真实HP |
| T04 | 伤害完全被临时池吸收 | HP伤害为0，不计治疗／吸血；仍保留接触、熟练与耐久语义 |
| T05 | 实际HP从阈值恰好跨到下方／仍在阈值 | 仅严格跨线触发，不用浮点近似 |
| T06 | 已低于阈值继续受伤／致死／友伤 | 不补触发、不复活、不消费次数 |
| T07 | 只有护盾减少或只有临时池减少 | 未发生HP跨线，不触发救援 |
| T08 | 敌方持续伤害造成合法跨线 | 可触发；同一效果序列的后续伤害能吸收新池 |
| T09 | 半径内超过四个友方 | 触发受伤者优先，随后真实HP比例、稳定ID排序，最多四名 |
| T10 | 同一变化同时符合胸甲与八件 | 八件胜出，只消费胜出来源；八件不可用时胸甲才参与 |
| T11 | 所有候选已有更强池 | 没有实际改善，不消耗救援次数 |
| T12 | 八件计数锚点装备换实例／拆装 | 同单位同套装本战次数不刷新 |
| T13 | 正式八件，目标H300，来源W4 | 获得72；H50触及下限40；H1000触及上限120 |
| T14 | 施放后来源拆装／死亡 | 已授予他人的临时池保留到消耗或到期 |
| T15 | 目标死亡、战斗解绑、到期TU | 目标池清空；不带入下一场战斗 |
| T16 | detached预览引发救援 | 克隆全队得到正确池，正式队伍、日用量和战斗次数不改变 |
| T17 | canonical装备主动预览授予两名队友 | 分目标输出授予前后池、到期TU；AI只计算实际边际保护值，治疗量为0 |

## 光环、状态和附伤

主入口：`run_equipment_check_aura_regression.cs`、`run_equipment_direct_effect_bonus_dice_regression.cs`、`run_dawn_paladin_set_regression.cs`。

| 编号 | 操作／输入 | 明确预期 |
|---|---|---|
| A01 | 世界日step1/2/3进入战斗 | 仅step2有黎明标签；战斗按入口环境结算 |
| A02 | 同组普通+1、黎明+2同时适用 | 得到+2，攻击与豁免分别选高 |
| A03 | 友方在半径边界／外一格；大型占格 | 使用实际占格距离；边界包含，外侧不包含 |
| A04 | 敌人是邪魔／亡灵／普通生物 | 仅反邪候选受生物类型限制 |
| A05 | 来源死亡、复活、装备来源移除 | 光环随当前合法来源动态变化，不留缓存 |
| A06 | 伪造同名化身状态 | 无同装备binding来源，不获得化身光环或附伤 |
| A07 | 真实化身到期恰好300TU但尚未reconcile | 状态限定光环及附伤立即失效 |
| A08 | 同指令同目标六段主伤害 | 光耀候选只领取一次；第二目标可独立领取一次 |
| A09 | 新指令／首段miss／有效包被免疫归零 | 新指令重置；miss不占附伤频率；免疫归零仍占频率 |
| A10 | 伤害预览先产生豁免分支再有后续段 | 每个分支都继承已使用附伤组，不在后续段重复领取 |
| A11 | 冲锋后远程攻击、首次近战、近战miss | 远程不耗机会；首次近战尝试必耗，包括miss |
| A12 | 冲锋首击被更高档光耀替换／多目标 | 机会仍耗；胫甲2D6仅属于首次近战的首目标 |
| A13 | 正式冲锋距离边界 | 胫甲只增加正式冲锋范围2；预览／AI使用同一范围规则 |
| A14 | 正式徽章受到无豁免／frightened／龙威恐惧 | 都阻止恐惧；不消费戒指、不免疫同技能独立伤害 |

## 豁免重掷与主动技能

主入口：`run_equipment_save_modifier_regression.cs`、`run_dawn_paladin_active_skills_regression.cs`。

| 编号 | 操作／输入 | 明确预期 |
|---|---|---|
| S01 | 首次实际失败、初次成功、免疫 | 只有失败重掷并消费；成功和免疫不消费 |
| S02 | 第二结果更差／优势／劣势 | 必须接受第二完整结果；每次沿用原优势劣势 |
| S03 | 同次豁免多个来源或嵌套反应 | 一次最多重掷一次，原一次性优势不二次扣费 |
| S04 | 单次基础成功率50%，普通／优势／劣势 | 可用重掷时成功率75%／93.75%／43.75% |
| S05 | 三次基础50%豁免共享一次重掷 | 各次边际成功率75%／62.5%／56.25%；全成功31.25%；预览不扣正式用量 |
| S06 | 已用戒指转给另一单位、原持有者死亡 | 同一战仍耗尽；新战斗恢复 |
| S07 | 非伤害状态豁免、耐久／地形等正式入口 | 经统一装备query/sink，不能只在普通伤害生效 |
| K01 | 黎明威压范围内有超过四个合格敌人 | 选择距离最近四名；距离相同按稳定ID；玩家与AI同一选择规则 |
| K02 | 遮挡／屏障／范围外／非邪魔亡灵 | 自动目标集排除非法目标 |
| K03 | 无合法目标提交 | 拒绝命令，AP/MP/每日次数不变 |
| K04 | 目标全部恐惧免疫 | 仍可合法施放并造成光耀伤害，不施加恐惧 |
| K05 | 失败／成功意志豁免 | 3D8全伤+恐惧60TU／半伤无恐惧；动态DC使用施放者意志及熟练 |
| K06 | 装备授予入口、AI单目标seed、手动空目标命令 | 经canonical附近目标选择并提交同一目标集 |
| K07 | 晨光化身启动 | 2AP、0MP、每日一次；真实装备状态与团队临时池都生效 |
| K08 | 拆到九件、死亡后复活、同日再次施放 | 化身不被恢复或免费再开；仍合法的十件常驻奖励独立存在 |

## 写回与呈现

主入口：`run_dawn_paladin_usage_writeback_regression.cs`、`run_dawn_paladin_active_skills_regression.cs`、`run_battle_hud_typed_projection_regression.cs`、`run_battle_unit_hover_details_regression.cs`。

| 编号 | 操作／输入 | 明确预期 |
|---|---|---|
| P01 | 正式胸甲H300/W4，HP75受到敌方1伤害 | HP74、临时生命44、装备实例日用量1 |
| P02 | 将P01战斗写回PartyState并经SaveSerializer规范化后重新开战 | 临时池为0；同日再次越线不给池；实例日用量仍为1 |
| P03 | P02后世界推进15步再开战越线 | 新日可重新授予44，并在新周期记录用量1 |
| P04 | 正式化身施放后战斗写回与存档规范化 | 同日恢复出的装备技能入口耗尽，不免费重开形态 |
| P05 | HUD typed投影读取临时生命与剩余TU | 两个字段齐全，不与实际HP／护盾合并 |
| P06 | 原生战斗悬浮友方，1280×720及3840×2160 | 显示临时生命18、剩余120TU；面板内容在屏幕内，切换敌人不残留 |
| P07 | 初掷失败，第二完整豁免更差／更好 | 战斗记录展示两次总值，并明确采用第二结果 |
| P08 | 临时池已到期但尚未执行清理时查询或预览 | 查询视为0，不改正式raw状态；正式时钟／吸收路径负责清理 |

P02/P04验证正式写回与序列化模型，不等同于在原生存档菜单手动保存、退出程序、加载的全流程验收。

## 用例与证据范围

矩阵列出65项验收用例。自动化执行记录以末尾runner结果为准，不能将每行的全部组合都视为已经端到端验证：

- T08直接通过敌方`TimelineUpkeep`来源的同一次多段伤害结算，验证越线后立即授池、后续段吸收；不等同于原生长时间战斗中等待全部持续伤害轮次。
- T12通过同单位装备投影从`instance_a`换至`instance_b`验证套装次数不刷新；未执行玩家侧反复8→7→8件换装全流程。
- T04对独立吸收通道有直接断言；熟练与耐久沿已接入的结果字段消费，未把所有相关成长入口逐一与临时池串联测试。
- S03验证同一次完整重掷与原优势／劣势保持；未穷举多装备来源和嵌套反应的所有排列。S07直接验证普通伤害、非伤害状态和地形接触入口，其他豁免入口以统一query/sink接线及相邻回归为证据。
- K06验证AI可用性分类、AI形式单目标seed、自动目标选择和正式提交；未断言自主AI planner在任意局势下一定选择该主动技能。
- P02/P04只包含正式写回、存档模型规范化和重新建立战斗。完整存档菜单操作、长期随机获取体验和职业1–20级实战平衡不属于本次自动化结果。

## 严格内容合同

`run_equipment_ability_content_registry_regression.cs` 覆盖非法光环半径、缺少组、无收益、self-only半径冲突、无对应效果却写条件、重复标签；临时生命覆盖零阈值、负半径、零人数、反向上下限、未知触发、每日次数配战斗scope等拒绝输入。拒绝发生在发布不可变定义之前。

## 执行记录

2026-10-18，本次实现范围完成下列验证。65项是上述验收矩阵的条目数；29项是实际执行的独立runner数，两者不是一一对应关系。

| 检查 | 实际结果 |
|---|---|
| `dotnet build magic.csproj` | 最终构建退出0，0警告、0错误 |
| 离线严格JSON导入 | 全部731项技能、63个装备能力包零诊断；晨光10件物品、14项特性、1套定义、2个主动技能各自零诊断 |
| 规范schema导出与一致性 | 导出退出0；内容schema与技能canonical schema回归通过 |
| 下表28项headless runner | 全部完成且退出0；启用输出错误检查及严格生命周期检查，最终运行无输出错误或生命周期失败 |
| 原生悬浮详情runner | 完成且退出0，输出错误0；生命周期effective=0、duplicates=0、failures=0 |
| 原生视觉检查 | 已逐张检查6张截图，3张1280×720、3张3840×2160；尺寸读取确认，见下文 |
| 差异格式检查 | `git -c core.safecrlf=false diff --check`通过 |

headless runner均通过既有串行入口执行；将`<runner-path>`替换为下表路径即可重跑单项。C#修改后先构建，保持Godot与构建串行。

```powershell
dotnet build magic.csproj
python tests/run_regression_suite.py --pattern <runner-path> --fail-on-output-error --lifecycle-correctness --verbose
```

| runner路径 | 结果 |
|---|---|
| `tests/battle_runtime/ai/run_battle_ai_charge_path_aoe_behavior_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/ai/run_battle_ai_melee_charge_behavior_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/ai/run_battle_ai_score_save_probability_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/presentation/run_battle_hud_typed_projection_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/rules/run_battle_damage_resolver_preview_contract_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/rules/run_battle_report_formatter_contract_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/rules/run_battle_temporary_hit_points_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/rules/run_equipment_charge_command_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_battle_shield_service_typed_context_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_dawn_paladin_set_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_aura_movement_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_check_aura_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_direct_effect_bonus_dice_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_save_modifier_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_temporal_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_equipment_temporary_hp_rescue_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/runtime/run_frost_warden_set_regression.cs` | PASS，退出0 |
| `tests/battle_runtime/skills/run_dawn_paladin_active_skills_regression.cs` | PASS，退出0 |
| `tests/equipment/run_dawn_paladin_acquisition_regression.cs` | PASS，退出0 |
| `tests/progression/core/run_ability_check_service_regression.cs` | PASS，退出0 |
| `tests/progression/schema/run_charge_skill_schema_regression.cs` | PASS，退出0 |
| `tests/progression/schema/run_dawn_paladin_content_regression.cs` | PASS，退出0 |
| `tests/progression/schema/run_equipment_ability_content_registry_regression.cs` | PASS，退出0 |
| `tests/runtime/facade/run_dawn_paladin_usage_writeback_regression.cs` | PASS，退出0 |
| `tests/runtime/validation/run_content_json_schema_export_regression.cs` | PASS，退出0 |
| `tests/runtime/validation/run_skill_canonical_json_schema_regression.cs` | PASS，退出0 |
| `tests/world_map/schema/run_world_time_system_regression.cs` | PASS，退出0 |

原生runner为`tests/world_map/runtime/run_battle_unit_hover_details_regression.cs`。通过既有`prepare_user_data_env`隔离用户数据，`run_godot_process(..., headless=False)`启动；开启`MAGIC_LIFECYCLE_STRICT=1`与`MAGIC_LIFECYCLE_TRACE=1`，将`MAGIC_BATTLE_HUD_CAPTURE_DIR`指向本任务外部临时目录。实际使用Godot 4.6.2、Vulkan Forward+、RTX 5090 D v2，通过正式world_map→BattleMap→HUD路径和视口输入检查。

两种分辨率分别捕获友方、敌方、多状态三种画面。目视确认：友方显示“临时生命18（剩余120TU）”，HP／临时生命文字和状态区完整可读，面板留在屏幕内；切换敌人后不残留友方临时生命；多状态列表滚动正常。runner同时断言投影值、面板边界及悬浮不改变单位选择。此项只验证相关界面，不代表套装获取、全场战斗或原生存档菜单的完整玩家流程。

整合中修复了装备主动技能无基础效果时被错误拒绝的问题、过期临时池只读查询修改正式状态的问题；补齐正式冲锋范围、地形重掷、八件／胸甲竞争和每日用量跨战斗写回用例。schema及HUD快照还补入了HEAD中已有而旧测试遗漏的字段，未以删断言绕过这些差异。以上表格均记录修复后的最终结果，早期失败不算通过。

未执行全量回归、BattleSim、职业1–20级长期实战平衡、原生存档菜单保存退出再加载或长期随机收集体验。

用户随后确认删除护手条件力量检定条目。生产JSON和玩家说明此前就只包含护甲AC+1、攻击检定+1与近战1D6光耀，因此此次仅同步设计、内容作者文档、实现说明和验收范围；定向核对生产配置及文档一致性，不改C#或JSON，也不重复运行上述29项回归。

检查完成后尝试按仓库规则清理本任务临时脚本、日志、隔离用户数据和六张截图。删除前已验证两个绝对目录位于TEMP内、与本任务路径完全相等且不是重解析点；自动审批仍拒绝了删除操作，仅返回`blocked by policy`，因此不能声称清理完成。遗留仅位于仓库外的`%TEMP%\magic-animation\dawn-paladin-20261018-01a145fb\`和`%TEMP%\magic-dawn-validation-20261018-01a145fb\`。本文件保留执行结论和可重跑入口，不依赖这些临时文件长期保留。
