# 铁壁要塞实施验收与详细测试用例

日期：2026-10-18。范围：[详细设计](../proposals/inventory/iron_bulwark_set_detailed_design.md)的生产内容、唯一获取、日次数写回、七个主动技能、探索入口与战中防守摘要。19个独立专项及相关runner已全部通过严格生命周期检查，两项Vulkan原生呈现runner也已通过并完成人工检查。

后续子代理复核发现 AI 候选、特殊技能倍率、豁免期望值与两项伤害顺序缺口；本页保留首次验收记录，不能代替修复后的证据。问题、追加测试及当前验证结果见[复核修复记录](iron_bulwark_review_fixes_2026-10-18.md)。

## 固定验收基线

- 十件世界唯一传奇装备，基础耐久200，价格合计126000；静态合计为护甲AC+12、偏斜AC+1、HP+40、MP+10、体质+1、体质豁免+5、力量豁免+3。
- 阈值为4/6/8/10；四件只放大纯人物最大生命，六件提供驻足防守，八件为主动整次保护，十件为每战一次的300 TU移动要塞。
- 七个主动技能都走正式 command preview/issue；非法目标不扣AP或次数。日次数沿真实装备实例写回，世界日跨越后重置。
- 盾墙和鼓舞是两个独立300 TU状态，授予后离开范围或来源卸装不取消；预备、形态和动态光环仍随来源移除。
- 说服两项+2同组只取最高+2；运动使用正式 Athletics 检定。站起检定优势暂缓，不属于本轮验收。

## 逐件行为矩阵

| 编号 | 装备与行为 | 测试方法 | 状态 |
|---|---|---|---|
| I01 | 头盔：静态AC/HP/敏捷上限；暴击50%降级且同组只判一次 | 正式 ContentSnapshot 检查固定属性和 `critical_downgrade` typed profile；战斗防守规则以可控随机输入验证暴击降级 | PASS |
| I02 | 板甲：1格内其他存活友方每名AC+1，最多+2；敌人、死亡与范围外不计 | 内容回归检查 `adjacent_armor_class` payload；防守行为 runner 构造0/1/2/3名合法友方及非法候选 | PASS |
| I03 | 臂铠：1 AP预备；下一次命中近战主直接伤害减50%；消耗机会 | 七主动真实命令 runner 检查preview、AP、预备建立、100→50与消费；内容回归核对体质豁免+2 | PASS |
| I04 | 重靴：力量豁免+2；敌方强制位移和倒地免疫，自愿移动不受限 | 内容回归检查 save/profile；防守行为 runner 分别提交推拉、倒地、推搡与自愿移动 | PASS |
| I05 | 斗篷：至少2个相邻敌人时AC增加且上限3；掩护只选1格内其他友方，每日一次 | 内容回归核对 typed profile；七主动 runner 检查敌人/自己非法不耗资源、合法提交、下一次直接命中取消、准备消费与同日禁用 | PASS |
| I06 | 项链：真实外部伤害跨20%且存活时恢复2D10，每世界日一次 | 被动行为 runner 在300最大HP、当前60时承受1点敌方伤害，以受控2D10=20断言结算至79；另断言 detached preview 的最小/平均/最大恢复为2/11/20、同日次数、非外部伤害、致死与次日边界。写回 runner另以100最大HP的真实随机2D10验证21..39及保存链 | PASS |
| I07 | 坚守戒：驻足AC+1；盾墙2 AP、每日一次、3格其他友方、300 TU | 内容与防守行为 runner 检查驻足替换组；真实命令检查AP/次数/受益者冻结、AC+1、只免推搡、离开/卸装保留和300 TU到期 | PASS |
| I08 | 牺牲戒：1 AP为1格内其他友方代下一次实际入血包；自身失血后攻击+2 | 七主动 runner 检查远距/自己非法不耗资源、合法预备、40点父包转移、攻击+2、下次正常行动结束清除、同日禁用与来源移除 | PASS |
| I09 | 军旗碎片：说服/运动+2；鼓舞2 AP、每日一次、3格其他友方、300 TU | 内容回归核对 exploration modifiers；ability-check runner 经生产装备binding验证Athletics/Persuasion实际消费及卸装清除；七主动 runner 检查鼓舞数值、独立状态、来源卸装/离开保留和到期 | PASS |
| I10 | 徽章：威吓/说服+2；发冷无额外战斗规则 | ability-check runner 经生产装备binding验证Intimidation/Persuasion实际消费、两件说服同组只取+2及卸装清除 | PASS |

## 套装阈值矩阵

| 编号 | 阈值与行为 | 测试方法 | 状态 |
|---|---|---|---|
| S04 | 4件：纯人物最大HP+20%，装备固定HP不被再次放大；强制位移/倒地豁免+2 | ContentSnapshot + `AttributeService`：基础100、4件固定HP20得到140；防守行为 runner检查 `control_save_bonus` 双标签单次只加2 | PASS |
| S06 | 6件：驻足AC+1及强制位移/倒地免疫；与戒指/重靴按组取高或并集 | 3/4/5/6/7/8/9/10件阈值边界；正式移动/正常行动与防守query检查驻足建立、打断和替换组 | PASS |
| S08 | 8件：1 AP预备前方攻击；自身50%、2格内至多3友方25%；120 TU冷却与来源清理 | 七主动 runner 以同一防守事件断言100→50/75、预备消费；卸下来源后未触发预备撤销；行为 runner补朝向、名额和冷却 | PASS |
| S10 | 10件：2 AP、每战一次、300 TU；2格友方AC/控制免疫；每60 TU自动保护；50%暴击降级 | 七主动 runner 检查命令、次数、形态期限、首次50/75、60 TU前不再触发、60 TU恢复及来源移除清形态/aura；防守行为 runner补暴击与动态范围 | PASS |

## 内容、获取、写回与呈现

| 编号 | 行为 | 测试方法 | 状态 |
|---|---|---|---|
| C01 | 十个精确ID/槽位、世界唯一传奇、耐久200、总价126000、无随机词条 | `tests/progression/schema/run_iron_bulwark_content_regression.cs` 从正式进程 ContentSnapshot 读取 | PASS |
| C02 | 静态属性、四个阈值、错误槽位/footprint、重复ID和0耐久不计件 | 同一内容回归使用正式套装评价与角色属性聚合 | PASS |
| C03 | 七技能AP/MP/读条/目标/LOS/范围和四个每日、一个每战次数协议准确 | 同一内容回归读取正式 skill definition、grant与typed profile | PASS |
| C04 | 防守authoring为12种closed kind；非法跨kind字段、缺失光环替换组、越界数值、未知技能、动态恢复骰、重复profile等严格拒绝 | `tests/progression/schema/run_equipment_defense_schema_regression.cs` 经正式descriptor、registry与ContentSnapshot验证正例和严格负例 | PASS |
| A01 | 新档唯一池铸造十件且保留既有注册；随机选择可到达本套 | `tests/equipment/run_iron_bulwark_acquisition_regression.cs` 经正式 GameSession/唯一池API检查 | PASS |
| A02 | 商店转移、返还保持instance id且不能复制 | 同一获取回归走正式唯一池转移路径 | PASS |
| W01 | 项链日次数经战斗写回和SaveSerializer规范化保存；次日恢复 | `tests/runtime/facade/run_iron_bulwark_usage_writeback_regression.cs` | PASS |
| K01 | 七主动真实command的AP、目标、次数、状态、timer、预备消费与来源移除 | `tests/battle_runtime/skills/run_iron_bulwark_active_skills_regression.cs`，共享 `IronBulwarkBattleFixture` | PASS |
| K02 | 防守伤害包顺序：同一攻击的群体guard冻结、重叠guard取高、掩护取消命中伤害与控制、代伤只转实际入血且依次经过保护者护盾/临时HP、控制留在原目标、转换伤害份额保留 | `tests/battle_runtime/runtime/run_iron_bulwark_damage_contract_regression.cs` 走正式攻击、防守事件和damage report | PASS |
| K03 | AI伤害投影消费群体guard、代伤保护者实际损血和低血恢复净损血；随机链保留既有候选期望fallback | `tests/battle_runtime/ai/run_equipment_defense_ai_damage_projection_regression.cs` 走正式preview与score input | PASS |
| U01 | Athletics选项提交正确kind；同组说服详情显示+2而非+4 | `tests/world_map/ui/run_party_exploration_tools_regression.cs`，正式 PartyManagementWindow 与 AbilityCheckService | PASS |
| U01a | 军旗和徽章生产装备binding实际投影Persuasion/Athletics/Intimidation +2，卸装后清除 | `tests/progression/core/run_ability_check_service_regression.cs`，正式 EquipmentExplorationModifierResolver 与 AbilityCheckService | PASS |
| U02 | typed防守摘要与BattleMapPanel标签一致；八件预备/十件形态显示当前朝向、前方90°、2格内候选友方、每次名额与同次受击条件；1920×1080不越界 | `tests/battle_runtime/presentation/run_iron_bulwark_hud_regression.cs`；原生截图由外部capture目录生成并人工检查 | PASS |

## 证据边界

内容矩阵验证严格authoring与生产投影，不能单独证明战斗伤害顺序。七主动回归验证真实command和防守事件，但不等同于自主AI在所有局面都会选择这些动作。写回回归覆盖战斗写回、存档模型规范化和重新建战，不等同于玩家在原生存档菜单完成退出程序后的长期读取。HUD runner的布局断言也不能替代最终截图人工检查。

本轮19个runner是铁壁专项及直接相关契约集合，不是仓库全量回归、覆盖率报告或完整玩家流程验收。两项原生截图已经人工检查；临时截图与日志按仓库规范清理，不保留可能失效的证据链接。

暴击降级当前覆盖实际执行、canonical hit preview中的 `DefenderCriticalDowngradeBasisPoints` 标记，以及HUD的概率提示。既有普通 damage preview 与AI伤害估值没有计算暴击概率或强制暴击的完整伤害期望；其中的伤害数字仍是普通命中条件场景。因此本轮不能宣称完整暴击概率树或AI期望值已经落地。

当前战中装备摘要能显示驻足、防守机会、冷却、预备、形态剩余TU和低血日次数；八件预备与十件形态还会按typed profile、正式可达规则和当前朝向，列出前方90°来袭条件、2格内可能受益友方、每次最多名额及必须同次受击的条件。单位棋子保留通用朝向标记。这是现有装备面板中的文字提示，与专用棋盘格扇区overlay属于不同的呈现形式；本轮没有新增后者。

专属图标尚未制作；当前复用已登记图标只验证资源引用可加载。站起检定优势没有正式消费入口，继续暂缓。

## 实际执行记录

| 检查 | 实际结果 |
|---|---|
| `dotnet build magic.csproj` | 最终native fixture补正后完整构建PASS，13.17秒，退出0，0 warning / 0 error；此前全部专项完成后的CLI增量重编1.75秒亦为0 warning / 0 error |
| 五份正式JSON导入 | PASS，均退出0且无diagnostic；items=10、traits=14、gear sets=1、ability pack=1、skills=7 |
| `equipment_abilities` 正式 `--write-domains` 生成 | PASS，退出0 |
| `run_iron_bulwark_hud_regression.cs`（严格生命周期） | PASS，退出0；覆盖typed文字提示、正式BattleMapPanel和1920×1080边界；原生截图已完成人工检查 |
| `run_iron_bulwark_damage_contract_regression.cs`（严格生命周期） | PASS，退出0 |
| `run_iron_bulwark_passives_regression.cs`（严格生命周期） | PASS，退出0；覆盖头盔、板甲/斗篷动态AC、驻足、重靴、四件豁免与项链恢复 |
| `run_iron_bulwark_active_skills_regression.cs`（严格生命周期） | PASS，23.77秒，退出0；覆盖7技能、重叠替换、冷却/到期及正式移动后的动态光环刷新 |
| `run_equipment_defense_schema_regression.cs`（严格生命周期） | PASS，退出0；覆盖12种closed kind及严格负例 |
| `run_equipment_defense_ai_damage_projection_regression.cs`（严格生命周期） | PASS，退出0 |
| `run_ability_check_service_regression.cs`（严格生命周期） | PASS，退出0；覆盖军旗/徽章生产装备binding与卸装清除 |
| 六项共享契约回归（严格生命周期） | PASS，均退出0：attack policy parity、typed damage context、equipment temporal、equipment ability preview integrity、equipment fatal intercept runtime、battle temporary hit points |
| `run_party_exploration_tools_regression.cs`（严格生命周期） | PASS，24.32秒，退出0 |
| `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`（严格生命周期） | PASS，23.57秒，退出0 |
| schema export回归（严格生命周期） | PASS，23.85秒，退出0 |
| 最终19个独立runner | PASS，全部退出0；这是铁壁专项集合，不是仓库全套回归 |
| 原生HUD（Vulkan，1920×1080） | PASS，runner严格生命周期退出0；人工确认中文装备名与头/身/手/脚列表正常，防守状态、右前朝向、前方90°、盾卫甲/乙及至多3人条件完整换行且未越界 |
| 原生探索页（Vulkan，1920×1080） | PASS，runner严格生命周期requested=0、effective=0、failures=0、exit=0；人工确认运动检定选择、力量来源、装备+2与运动d20结果一致，换行正常且无重叠 |
| `git diff --check` | PASS，退出0；仅既有CRLF提示 |
