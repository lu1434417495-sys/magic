# 装备能力系统当前实现

## 2026-11-13 驻足、团队自由与固定治疗区

`check_auras.require_stationary` 由 `BattleEquipmentCheckAuraRules.CoversTarget/CoversCell` 统一检查来源的完整正常行动驻足事实，覆盖伤害、攻击、豁免、预览与领域格展示。纯AC/控制的 `fortress_form` 可把guard与暴击降级配置为0；没有减伤的形态不进入整次guard候选。大地守护者使用该合同，并非具体装备ID分支。

`temporary_ally_defense` 支持 `include_source`、`single_target`、`clear_status_ids`、`status_immunity_ids`、`movement_capacity_bonus`、`opportunity_attack_immunity` 与显式 `source_bound`。受益者在施放时经阵营、观察、半径与可达视线规则采样；单体模式的目标合法性在支付前检查。清理共享 `BattleHealingRules` 的保护状态选择；持续增益保存到typed `BattleEquipmentTimedDefenseGrant`，同组容量取最高，不补当前移动点、不解锁行动。纯净化只允许duration0，持续收益必须正时长。默认已授予快照增益在卸装后持续至到期，`source_bound=true` 的北风自由/图腾才额外随来源失效清理；受益者死亡与绝对期限结束统一清理，离开采样半径不取消既得状态。时间线在新TU的状态阶段前仅刷新到期防御及免疫，保留其他状态的末次tick。

`healing_areas` 与 `stationary_healing` 经strict DTO/import/validator投影为只读定义；`BattleEquipmentHealingRuntime` 在 `BattleEquipmentTemporalState` 管理战斗内typed时钟与clone/snapshot。治疗区固定于施法时持有者地格，按绝对TU、目标上限、最低生命百分比和单位ID选择当前可见通路内存活友方；时间静滞目标跳过本跳，区域时钟继续。驻足自疗由真实移动epoch重置，个人时间静滞平移其下一次期限。治疗复用周期恢复抑制与最大HP截断；末跳先结算再移除，来源失效先清理后推进。

固定治疗区的canonical preview输出中心、半径、时限及按当前站位估计的首跳潜在恢复，属于延迟预测，不并入即时生命恢复。AI仅折扣一跳潜在收益。组合召唤/区域要求同来源、实例、binding和state key的召唤确实创建，预览遵守相同门槛；召唤门禁与执行使用召唤体本身的体型/移动标签判断落位，不隐式继承穿戴者飞行或游泳。自然之语内容与实际验收范围见[当前实现](../progression/natures_whisper_set.md)；北风同理见[当前实现](../progression/northwind_traveler_set.md)。

赏金猎人 v3 为 `hunt_profiles` 增加目标绑定进度、本人原生伤害/控制收入、根接受快照和两档有限收网。`BattleHuntProgressState` 持有战斗账本，`BattleHuntRootPlan` 保存报价、首阶段与待提交事实；费用/延迟根、detached预览、玩家选项及AI共用typed合同，不新增世界存档字段。具体所有权、内容与本轮验收边界见[赏金猎人当前实现](../progression/bounty_hunter_set.md)。

> 状态：`Current / Implemented`
> 核对日期：`2026-08-23`（2026-10-19 补发布合同、条件三态与类型化 kind；2026-10-20 补生成登记、闭集词汇与 payload 字段拷贝）

## 定位

本文记录当前已经落地的装备能力内容 ABI、内容快照、战斗投影、技能入口和 typed action 执行链。原始 V1/V2/V3 方案仍在 [`../../proposals/battle/equipment_ability/`](../../proposals/battle/equipment_ability/)；其中未实现机制不属于当前能力。

## 2026-11-03 跨单位准备移动与定向豁免加值

- `prepare_targeted_movement` 是严格发布的套装阈值授予动作，显式声明受益者上限、来源能力、绝对时限、距离强化和空受益者门禁。`BattleEquipmentTemporalState.PreparedMovement` 持有准备、grant 序号与独立正常行动额度；`BattlePreparedMovementRules` 拥有观察后合法性、来源资格、窗口及组内替换，预览不能消费真实账本或 RNG。
- `prepared_move` 命令复用正式地面步进与地形接触，`BattleSpecialStepKind` 区分普通、旧额外撤步和准备移动：准备移动不继承穿单位能力，也不消费旧撤步机会。普通移动锁与登船额度独立；控制跳过不绑定使用窗口，读条/蓄力禁止插入；旧撤步完成后的显式 Wait 与自动 AP 耗尽保留不同结束意图。
- action preview 的 typed `PreparedMovements` 与 `BlocksCommand/LegalityReason` 向命令合法性、受益者高亮、AI 和文本投影公开同一结果。临时检定光环的范围显示与正式检定共用来源、绝对期限、LOS 与屏障规则。
- `apply_status.save_bonus_by_tag` 为只读的定向豁免映射，省略为空，显式 null 和未知标签/越界值仍由严格入口拒绝；`forced_move` 同时登记于技能导入和运行时豁免词汇。`performance` 由正式 `AbilityCheckService` 以意志解析，装备检定与队伍探索菜单共同消费。

首个消费者、具体数值和实际验收范围见[黑帆接舷·海盗船长](../progression/pirate_captain_set.md)。

## 2026-11-02 复合藏刺、伏击状态与撤步

- `stealth_profiles` 的 `smoke_hide` 同一提交先铺烟再做一次正式隐匿检定，失败检定仍消耗原费用/尝试并保留烟场。烟场保留生成者、来源组/子组，`ignore_own_smoke_group_id` 只移除本人同组烟的视觉遮蔽贡献，不改变隐藏发现或Unknown目标资格。费用覆盖继续沿有效AP记账，零AP藏刺不新增也不解除行动锁。
- `add_damage_dice.ambush` 可声明未察觉/普通命令门禁、赢家状态消费、实际伤害类型与冻结DC的完成状态。候选保留独立的每命令/每正常行动预算；整体替换不丢弃仍合法的淬刃。根完成后以赢家自身的实际类型HP事实施加一次主/附加状态豁免；expected分支、HUD和AI读取同一typed状态概率。
- `bonus_step` profile 经普通主动近战命中生成战斗机会，稳定实例账本持有冷却。`BattleRuntimeModule.BonusStep` 在原根反应完成后接入独立撤步/跳过命令，`ChoosingBonusStep` 只处理这两类意图；结束前恢复原面向流程。逐格通行、途中接触、真实移动表现及单次借机豁免共用移动owner；落沙只在实际步行与反应结束后提交。
- 反毒 `require_actual_hp_loss` 可读取主攻击完整伤害包、嵌套装备触发前冻结的实际HP损失；省略时沿原命中门禁。精确净化的逐来源权限与中毒刷新合同见[技能运行时](skill_runtime.md)。

具体内容、获取与验证边界见[沙漠蝎刺v2](../progression/desert_scorpion_set.md)。

## 2026-10-30 猎物、周期伤口与材质

- `hunt_profiles` 经严格 DTO/import、不可变定义与引用校验发布。现有 target mark 增加稳定逻辑组和绝对到期；阈值换锚不重建猎物。主动武器每个主直接段冻结等级、感知、目标身份与来源，附伤按整包替换组取最高。`BattleAttackSegmentRole.SkillMilestoneReward` 区分技能奖励攻击；旧装备默认交互保留，新 `require_primary_attack_segment` 可明确排除它。
- `HuntBindings` 保存内容目录中的候选定义。命令级预览通过 `BattleEquipmentHuntRules.GetActiveProfiles` 按当前战斗状态检查施法者的有效来源及形态期限，再决定猎杀次数或收网额度是否需要联合推演。没有生效来源的单位仍可按既有防守条件独立推演各目标。
- 接猎由现有 equipment temporal owner 保存正常行动序号、凭证及本行动消费记录；死亡清理前冻结观察资格，反应及复起排空后发放。正常行动开始/结束含控制跳过，卸装清票但不清同一行动的已消费记录。费用、预览和手动命令使用同一规则。
- 周期恢复通过 typed origin 区分再生、HoT、直接治疗、吸血、伤害转换与装备恢复。独立来源伤口仅匹配两类周期恢复，与通用减疗取最小倍率后统一舍入，按绝对期限和净化解除，施加者死亡或卸装不撤回伤口。敌人模板 `regeneration` 提供真实时间轴生产者。时间静滞同时冻结有限 HoT 的到期和下一次 tick，保留部分间隔；银创贡献仍按绝对战场期限清理，不随目标个人时钟延期。
- 武器 `material` 与 overlay `material_override` 使用独立材质域；`non_silver_physical_resistance` 只允许银质绕过该项明确声明的条件抗性，其他抗性照常结算。额外伤害不会继承主段银质。`see_invisible` 装备操作复用个人观察、作用线、期限和来源清理；状态驱动的武器 overlay 从基础投影重建，不累乘。

内容、具体数值与验证范围见[血月猎人](../progression/blood_moon_hunter_set.md)。

## 2026-10-21 固定自然骰与致命临时生命

- `predetermined_roll_profiles` 为 Pool、Fixed、Recovery 三类严格定义。`BattleState.PredeterminedRolls` 持有开战资格、稳定槽、行动额度和兑现账本，目标自身持有攻击／豁免标记；`BattleRuntimeModule.PredeterminedRolls` 处理独立 `PrepareRoll` 命令的来源、窗口和目标校验。分配不消耗行动资源，但每次被 timeline 接受的正常行动最多一次，实际检定才消费固定值。
- `BattleHitResolver` 与 `BattleSaveResolver` 在 canonical 自然 d20 阶段使用标记并抑制普通优势／劣势及重掷。高幸运 gate 保留自身规则；免疫或 gate 提前决定而未进入自然检定时不消费。`BattlePredeterminedRollRules` 在消费时冻结并提交原分配者的一次性 MP 恢复；detached preview、clone、codec、AI mutation snapshot 均包含这些状态和第三方分配者。
- `temporary_hit_points.trigger=fatal_intercept` 必须引用同 binding 中的拦截 ID，只由实际成功的胜者授予，复用现有单一临时生命池。执行与 detached fatal preview 共用规则。
- 技能效果 `damage_save_failed` 后继条件与 `pull_toward_source` 模式复用伤害的失败豁免，不重新投骰。导入限定单敌方目标、一个带豁免的伤害和一个拉近后继；`IncludesForcedMoveRider` 将适用控制豁免加值纳入同次伤害检定。

首个消费者、完整数值和验收边界见[命运之织·未竟星图](../progression/star_weaver_11_set.md)。

## 2026-10-20 帝王套通用扩展

- `coordinated_weapon_attacks` 在授予技能后置 lane 中冻结满足站位、武器和作用线条件的其他友方，按距离及 unit ID 稳定选择有限人数。执行借用 `BattleImmediateWeaponAttackService` 的标准攻击计划，保持装备来源、不扣行动者资源；每次攻击前复核来源、目标和候选合法性。preview 在同一 detached 状态上顺序预算生命／护盾，返回逐行动者命中率与伤害；后续攻击显式依赖前击结果及反应。AI 目前保守计入首击命中期望，不为未知的后续继续概率编造权重。
- 授予动作可声明 `usage_owner_kind=gear_set_battle`，严格限制为套装阈值的每战动作。`BattleEquipmentUsageOwnerKey` 区分实例账本与佩戴者／套装账本，后者保存次数和 TU 冷却；detached preview 复制账本，换锚不刷新，战斗结束清除。默认仍为 `equipment_instance`。
- `prepare_command_support` 的闭集种类为 `guard`、`pursuit`；准备由 `BattleEquipmentTemporalState` 持有来源实例、受益者和绝对到期 TU。`BattleEquipmentCommandSupportRules` 查询来源资格并清理失效准备；伤害包提交负责保护消费，`BattleEquipmentCommandSupportRuntime` 在普通主动武器根命令完成时提交追击。snapshot／clone 保留该状态；typed preview 输出目标、种类和前后到期 TU，AI 将新增或延长按有益状态计值，不提前兑现尚未触发的伤害／减伤。
- `check_auras` 可要求作用线，可按目标的可空 CR 限制攻击加值，并向敌方提供独立的情境 AC 减值。攻击、豁免、敌方 AC 各自按替换组取最高值。CR 从敌方模板投影到战斗事实，保留小数，缺值不等于 0。
- 防御 profile `ranged_weapon_armor_class` 读取正式攻击投送类别；`save_modifiers.required_save_tags` 限制优势的豁免标签；`add_damage_dice.target_radius` 与 `require_target_line_of_sight` 共用于执行及预览查询。已知装备来源在预览中同样不满足 `require_active_command`。

具体内容与验收边界见[万民之冠·不落王庭](../progression/ancient_emperor_set.md)。

## 2026-10-19 发布合同、条件三态与类型化 kind

- 发布合同：`EquipmentAbilitySupportContract`（纯 CLR）按 `(trigger, timing)` 登记每个真实执行或 query lane 可分派的 action kind、是否读取 reaction/action RollGate、outcome、once_scope、cooldown 与捕获的事件 fact，并登记 fatal success 允许集、各条件域主体和 fact 的值类型/subject/参数。`EquipmentAbilityPureContractValidator` 先跑闭集校验，再按该表拒绝 runtime 会静默忽略的内容（规则前缀 `equipment_ability.contract.`）。JSON domain（`/entries/N`）、`EquipmentAbilityContentRegistry.Rebuild` 的直接 ImportModel（`/packs/N`，投影前）、装备闭包生成与离线 CLI 四处调用同一入口。该表的数据与 kind 表、闭集词汇 `EquipmentAbilityClosedVocabulary`、payload catalog、mapper/projection/validator 的 kind 路由、payload 的逐字段 DTO↔ImportModel↔Definition 拷贝（封闭 codec，嵌套类型与少数字段走具名手写转换）、trigger-timing 表与 handler spec、`[JsonSerializable]` 登记和显式 null 路径一起，由 [`equipment_ability_contract.json`](../../../tools/equipment_ability_contract_codegen/equipment_ability_contract.json) 生成到 content 与 progression 的 `equipment_abilities/generated/`；新增 lane 或 kind 改 manifest 后运行生成器（见[生成器说明](../../../tools/equipment_ability_contract_codegen/README.md)），`magic.csproj` 与离线 CLI 在 CoreCompile 前只读检查生成结果，构建因此需要 Python。
- 条件三态：`EquipmentAbilityConditionRules.Evaluate` 返回 `Pass/Fail/Unavailable`（含原因与组内路径），完整读取全部叶子；all 有 Fail 即 Fail、否则有 Unavailable 即 Unavailable，any 有 Pass 即 Pass、否则同理，negate 不改变 Unavailable，未知 mode 为 Unavailable。只有 Pass 放行；availability 对外 reason 仍为 `equipment_skill_availability_blocked`。缺主体、属性快照、战场、catalog、anchor 或来源为 Unavailable；成功读到的 0、空集合、空槽是正常值。
- 共享 fact：`battle/rules` 的 `EquipmentAbilitySharedFacts` 是 `battle_environment_tag`、`current_tu`、`hp_percent_bp`、`equipment_ability_state`、`status_stacks`、`source_status_total_stacks`、`summoned_unit_count` 与 `has_equipment_tag` 的唯一计算 owner；`EquipmentAbilityStateRules` 拥有能力状态的存储与读值规则，`BattleEquipmentAbilityStateResolver` 只写。reaction、granted availability 与武器 overlay 三个 adapter 只映射主体、binding、catalog 和显式注入的 `BattleState`，这七项不回退读取 runtime 的 live state。状态来源总层数在有明细时只计持有者明细；召唤半径的 anchor 每次求值解析，缺失为 Unavailable，availability 只能以持有者为 anchor。`has_status` 不在共享 owner：reaction 叶子要求层数大于 0，`require_source_binding_match` 时再核对来源 provenance 与时限；granted availability 只判断持有者身上有该状态，发布合同以 `condition.parameter_unsupported` 拒绝其 `require_source_binding_match`。
- 事件事实：`battle/core/EquipmentAbilityEventFacts` 只承载事件捕获值与可选的事件自身 TU；`EquipmentAbilityFactContext` 是事件事实加注入的战场。
- 类型化 kind：action/condition Definition 的 `Kind` 与 fact query 的 `FactId` 是 `EquipmentAbilityActionKind`、`EquipmentAbilityConditionKind`、`EquipmentAbilityFactKind`，由 `EquipmentAbilityKindWire` 唯一映射 wire id；投影边界严格解析，preview/结果 DTO 的 `ActionKind` 经 `ToWireId` 写回 wire id。runtime 不再以字符串比较 kind 或 fact。

## 2026-10-18 检定光环、临时生命与失败重掷

- `check_auras` 按当前有效来源、占格半径、环境、状态与目标种类提供攻击／豁免加值，同 replacement group 取最高。`has_status.require_source_binding_match` 要求精确来源provenance；有时限状态还复核同源BoundStatus的绝对到期TU。
- `temporary_hit_points` 声明目标最大HP及来源属性公式、范围／人数、触发和次数。`BattleUnitTemporaryHitPointState` 持有受益者唯一池，`BattleTemporaryHitPointService` 负责替换、延时、消耗和到期；`BattleEquipmentTemporaryHitPointResolver` 读取当前有效装备能力来源，处理伤害阈值、主动授予、致死保护授池与预览，并在来源失效时按原始来源身份清理绑定的池。装备救援在真实HP最终变化后执行，主动授予复用正式装备技能后置时点。池不写长期存档。
- `save_modifiers.reroll_on_failure` 与授予优势互斥；首次真实失败后提交一次用量，再沿用原修正重掷并接受第二结果。BattleState的实例用量账本防止同战转移装备刷新，detached预览复制账本并按初次成功／重掷成功／重掷失败延续独立分支。
- `add_damage_dice.once_per_command_target` 由根伤害指令状态按目标和替换组记次；`melee_only`、`require_charge_opportunity` 与 binding 的 `charge_range_bonus` 使用通用投送／冲锋规则。预览分支继承已领取组，miss不占组频率，免疫归零仍占频率；冲锋机会在首次近战尝试时消耗。
- 授予临时生命的preview公开每目标前后池和到期TU，AI独立计新增保护收益；浮字、报告和悬浮详情分别展示吸收与当前余量。具体数值及验收边界见[晨光圣骑士](../progression/dawn_paladin_set.md)。

## 2026-10-15 通用扩展

- `spell_modifiers` 经严格 DTO/import/immutable definition 进入 `BattleEquipmentSpellRules`。普通主动法术在提交时冻结 `BattleEquipmentSpellCast`，成本、命中、动态豁免、逐段伤害和完成后的准备/返还共用该快照；`IBattleEquipmentSpellQuery` 为规则层提供只读查询。持续伤害把倍率与减半穿透冻结到各自 status source contribution，装备内部技能不继承普通法术加成。具体满套数值见 [`../progression/flame_mage_set.md`](../progression/flame_mage_set.md)。
- 可选同次施法附伤由 `BattleEquipmentSpellOptionRules` 查询，HUD 选择与 AI 候选携带同一个 command modifier id；最终提交复核真实装备日账本。准备状态由有效来源持有，换装/失效清除；已提交读条保存冻结快照。每战退款配额不随卸装重置。
- 合格效果可按伤害标签与 effect category 的并集查询；命中和成本专精要求该命令全部敌对主效果合格，DC 按实际效果判定。洞见由 `BattleEquipmentInsightState` 持有，提交时冻结一个目标及首个合格 Will 效果；普通施法、装备主动与反应来源分别判定，免疫不消费。`BattleRootDamageCommandState` 保留待完成 cast；`BattleAttackActionCoordinator` 排空初始反应、执行 `RootCompleted` 的反噬／追击并再次排空后，才由 `RootSettled` 结算标记、返还和仪式准备。具体消费者见[深渊套装](../abyss_gazer_set.md)。
- 普通致死候选支持最低恢复生命、有效 trait 升级、安全传送与原点内部爆发；`BattleSafeRescueRelocationRules` 复用正式占格/屏障/危险地形/近战威胁判断。`rescue_relocations` 只在已有保护救活后尝试，实际移动才消费次数；预览在 detached continuation 上处理，原始装备账本与棋盘不变。
- `OnDamageTakenFinalized` 的 `hp_damage` 是致死恢复前的实际生命损失，`is_opposing_faction` 区分外部敌方来源。该入口支持 `clear_status`，让准备型伤害转治疗在取整为零时仍消费一次准备。
- `incoming_damage_conversions` 由 binding DTO/import 投影为不可变定义。`IBattleEquipmentIncomingDamageConversionQuery` 提供候选，独立 sink 只提交实际选中来源的概率和次数。`BattleDamageResolver.IncomingConversion` 保持父段一次固定减伤预算、一次豁免和一次护盾/HP/致死提交；不同伤害类型分别计算抗性与豁免后的弱点。无严格减伤收益时不消耗次数，预览按概率分支并保留 detached usage，不推进正式 RNG。
- `movement_cost_auras` 与 `ignored_terrain_move_cost_surcharges` 通过 `IBattleEquipmentMovementQuery` 注入移动服务。光环从来源的占格到路径边起点计算距离；离开范围的第一步仍支付领域加耗，下一步恢复。声明同类的状态与领域取最大值；冰雪豁免只取消指定地形的额外费用。死亡、来源失效、换装和状态变化立即反映在查询及 AI 移动缓存键中。
- `weapon_profile_kind` 与 `weapon_item_tags` 读取实际武器投影及其物品定义；不从名称推断材质。`skill_id` 在装备授予技能使用事实中记录实际提交的技能，用于一个 binding 内多个授予入口的条件区分。
- 装备授予技能的 availability 支持 `has_status`，以当前 source/self/holder 的 typed 状态判定；正式提交会重新构造可用入口，形态失效、次数耗尽或来源卸下后，旧入口不能绕过检查。
- 技能状态 payload 的 `completion_heal` 由 `BattleStatusCompletionHealingService` 拥有完成事务；状态记录激活键、绝对到期 TU、完成标记和治疗骰。自然到期与成功战斗退出共用一次领取，死亡取消，已触发的独立保护不随卸装消失。`skip_turn` 进入时清空 AP/移动，并接入移动、指令和读条控制。

具体霜冻守望者内容、验证证据及仍未接入的探索系统见 [`../progression/frost_warden_set.md`](../progression/frost_warden_set.md)。

## 2026-10-15 反应动作补齐

- 命中后反应（`on_hit`、`on_attack_hit`、`on_hit_received` 共用的动作执行器）现在执行 `heal_from_fact` 与 `mark_target`；此前两者会被静默跳过。`heal_from_fact` 读取该次命中的 `hp_damage` 事实；`mark_target` 经 `BattleEquipmentTargetMarkResolver` 不依赖授予技能上下文的入口提交。
- 装备授予技能结算后的反应执行 `heal_from_fact`，读取正式技能结果事实。命令预览对“单目标、`direct_effect`、全部效果均为伤害”的授予技能复用正式伤害解析器，在同一 detached working set 中按平均骰与期望豁免逐段结算抗性、免疫、护盾和实际 HP 损失，再把 `skill_hp_damage_dealt` 交给 `heal_from_fact`；因此吸血只按预期实际 HP 伤害显示并修改预览副本。带攻击检定、多目标或混合非伤害效果的授予技能尚不生成该事实，动作以 typed unsupported reason 返回，避免用全局伤害范围猜测治疗。
- 授予技能 availability 支持 `status_stacks`（source/self/holder）。
- 内容 validator 仍不检查“某 action 在某 trigger 下是否有 runtime handler”；新增内容必须用行为回归证明每个动作确实执行。血骑士内容与回归见 [`../progression/blood_knight_set.md`](../progression/blood_knight_set.md)。

## 2026-10-17 反应冷却、半径进入与治疗/标记字段扩展

四个通用 ABI 随亡灵收割者套落地（内容与回归见 [`../progression/death_reaper_set.md`](../progression/death_reaper_set.md)）：

- reaction `cooldown_tu`（int，0 = 无冷却，默认）：DTO `EquipmentAbilityJsonDtos.cs:179`，validator 要求非负（`EquipmentAbilityBindingValidator.cs:549`）。冷却键为 `(owner source key, source instance, binding id, reaction id, action id)`（`BattleEquipmentAbilityStateResolver.cs:279`），值 `last_triggered_tu` 记录在 source unit 的 battle-local per-battle charge map 上，随 `DuplicateState` / AI mutation-exact 投影一起复制，不进世界存档。各链的门禁顺序由 `BattleEquipmentAbilityRuntimeService.ReactionRunner.cs` 的 `EquipmentReactionGatePolicy` 拥有：命中链为 `once_scope → cooldown_tu → 条件组 → RollGate → 提交 cooldown → 动作`，AttackCheck/TurnEnd/击杀无 once_scope，伤害完成与授予技能在 preview 中不提交；`add_damage_dice` 与 `apply_edge_feature` 由 executor 消费 once_scope（附伤在条件与 RollGate 之后，地形边在落点检查之后），`apply_edge_feature` 的 cooldown 也由 executor 在放置成功后提交。`ReactionActionCooldownPasses` 只读，`current_tu - last_triggered_tu >= cooldown_tu` 放行；`CommitReactionActionCooldown` 写入，preview 与 AI 估值走同一只读 gate、绝不写冷却。
- trigger `on_unit_enter_radius` + timing `after_unit_enter`（契约 manifest 的 `vocabulary`，生成到 `EquipmentAbilityClosedVocabulary.Generated.cs`），reaction 级 `radius`（int 格）与 `target_team_filter`（`enemy | ally`）字段（`EquipmentAbilityJsonDtos.cs:182-186`；validator 要求 `radius > 0` 且 filter 合法，`EquipmentAbilityBindingValidator.cs:599`）。运行时 `BattleEquipmentAbilityRuntimeService.ResolveUnitEnterRadius`（`:1154`）实现跨越语义：仅"上一步锚点在半径外、本步落点在半径内"构成进入事件；部署/生成无位置 commit，不触发；已在半径内移动不重复触发。正式移动逐步提交后调用（`BattleMovementService.cs:1198`），forced move（含 airborne pull）落点提交同样调用（`BattleSpecialSkillResolver.cs:1238,1338`）。对进入者检查全战场声明该触发的 source，条件/动作的 target 寻址可经 fact `entered_unit_id` 指向进入者；频控由 reaction `cooldown_tu` 承担。
- heal 动作 `attribute_modifier_id` + `clamp_attribute_bonus_at_zero`（`EquipmentAbilityJsonDtos.cs:552-556`）：源单位该属性快照修正值加入治疗量，clamp 为 true 时负修正按 0 计；validator 要求 `dice` 与 `attribute_modifier_id` 至少其一（`EquipmentAbilityPayloadValidators.cs:270`）。读取点 `BattleEquipmentDirectEffectActionResolver.cs:316`。
- mark 动作 `mirror_status_heal_multiplier_percent`（int 0..100，必须伴随 `mirror_status_id` 声明，`EquipmentAbilityJsonDtos.cs:992-993`）：`RefreshTargetMarkMirrorStatus` 构造 mirror status 时写入 `status.heal_multiplier_percent`（`BattleEquipmentTargetMarkResolver.cs:168,234`），消费走既有 `BattleStatusModifierRules.ApplyHealMultiplier` MIN 管道（技能与装备治疗共用）；多 mark 竞争沿用"剩余 TU 最长者胜出"，不回改竞争语义。
- `EquipmentAbilityBindingDefinition` / `EquipmentAbilityReactionDefinition` 为 sealed record（值相等语义，`EquipmentAbilityRuntimeDefinitions.cs:191,247`）；`BattleUnitState.RemoveStatusEffect` 为状态移除透传入口（`BattleUnitState.cs:1750`）。

## 当前所有权

- `BattleRuntimeModule` 应用绑定目录时发布不可变活动绑定索引，预计算每条绑定的最小反应优先级、ordinal ID、能力和触发器掩码。战斗查询按单位投影中的绑定 ID 查普通装备来源，只在单位持有状态时检查单独的状态激活绑定列表。状态绑定的必需及排斥 trait 仍读取单位当下的有效 trait。
- 检定光环、减伤光环和阈值临时生命扫描复用绑定结果列表。预览中的名册查询保留借用单位，伤害转移、临时生命授池或次数消费到提交时才取得对应的可写单位。

### 2026-10-16 充能、时限与探索扩展

- `charge_profiles`、`melee_bursts`、`damage_resonances`、`temporal_profiles`、`save_modifiers`、`exploration_modifiers` 经 strict JSON/import/immutable definition 接入真实消费者。`BattleEquipmentChargeState` 与 `BattleEquipmentTemporalState` 是单位战斗状态 owner；克隆、plain 诊断和 AI mutation snapshot 同时包含它们，战斗退出清空，实例日次数仍由原装备 usage 账本保存。
- `BattleEquipmentMeleeCommandRules` 和 `BattleEquipmentMeleeOptionRules` 同时约束 HUD、预览、AI 与最终提交。放电及有限附伤选择写入 command；预留随 cost transaction 保留到延迟施法完成或中断，未提交的段不消费次数。原生主段及同步反应结束后依次提交放电、基础附伤、有限附伤和一次父包共鸣，每包重新检查目标及来源，不把新增骰变成可递归主段。
- 雷伤吸收在抗性、豁免与父护盾之后执行；转换伤害保留原类型/转换类型两份已结算预算，原类型优先占用父护盾。吸收和受击充能只看原生合格类型的 HP 份额，不吞掉同包其他伤害。预览分支使用 detached owner，不推进真实 RNG 或账本。
- `BattleEquipmentTemporalRuntimeService` 协调开战进度、下次激活移动准备、分组移动容量、来源绑定状态与逐目标光环时钟。时限使用绝对 TU；状态须匹配单位、binding、有效实例键与来源类型。死亡、卸装、到期撤销对应贡献；原子换位完成后才通知光环，普通/强制实际落点均接入格位提交入口。光环复用伤害、视线和屏障规则。
- 装备授予技能 availability 支持正式战斗环境 tag 的 `compare_fact.contains`；豁免 modifier 经共享 query/sink 分离无副作用预测与实际日用消费。状态攻击/豁免加值由既有命中与豁免 owner 消费。
- 世界天气由 `WorldWeatherScheduleService` 产生，正式开战冻结同一环境；通用检定由 `AbilityCheckService` 与 `EquipmentExplorationModifierResolver` 消费装备投影。详见 [风暴行者套装](../progression/storm_walker_set.md) 与 [世界天气和检定](../world/world_weather_and_ability_checks.md)。

| 层 | 当前 owner | 职责 |
|---|---|---|
| Authoring | `data/configs/json/equipment_abilities/*.json`、`EquipmentAbilityJsonDtos` | 以 56 packs / 173 bindings 声明装备来源、状态激活、动态减伤光环、移动足迹、触发、条件、typed payload、认知上限、致死拦截、授予技能和附伤替换组 |
| 校验与投影 | `EquipmentAbilityContentJsonAuthoringDomain`、`EquipmentAbilityImportGraphMapper`、`EquipmentAbilityImportVocabularyValidator`、`EquipmentAbilityClosedVocabulary`、`EquipmentAbilityPayloadKindCatalog`、`EquipmentAbilityDefinitionProjection`、`EquipmentAbilityContentRegistry` | strict DTO → plain ImportModel → domain/cross-domain validation → immutable Definition；production 不构造或加载 payload Resource |
| 共享属性契约 | `AttributeContentRules` | 定义五种 AC component 的 typed kind、稳定 id、只读顺序和 membership，供 authoring 校验与 attribute/world/battle 共同消费 |
| 进程内容 | `ContentSnapshotBuilder`、`ContentSnapshot`、`GameContentCatalog` | 发布 binding/pack definition 索引，session 与 battle 只借用 |
| 战斗投影 | `BattleEquipmentAbilityProjectionService`、`BattleUnitEquipmentAbilityProjectionState`、`BattleUnitFactory`、`EncounterRosterBuilder` | 纯计算玩家/敌方 sources、temporal modifiers 与 cognition ceiling modifiers，并由 battle-unit owner 原子安装不可变读视图 |
| 技能入口 | `BattleSkillAvailabilityService`、`BattleSkillEntryIds` | 将装备授予技能与已学技能合成为稳定、带来源的 battle entry；手动选择、选择同步、HUD 技能槽、preview/commit 与 AI 均以同一份 item definitions 构造，并消费 entry 的 `IsSelectable`。HUD 仅在普通施法检查允许时以 `技能入口当前不可用。` 禁用槽位，普通原因优先 |
| 执行与 usage | `BattleEquipmentAbilityRuntimeService`、`BattleEquipmentAttackModifierResolver`、`EquipmentAbilityUsageRuntime` | 按 trigger/condition/fact 执行 typed action，收集只读 aura/附伤规则，提供 fatal-intercept 仲裁，并提交 per-battle/per-world usage 与 battle state/event batch |
| 附伤互斥 | `BattleEquipmentAbilityBonusDamageReplacementRules` | 以 action bundle 为单位仲裁同一 replacement group，并在 query/after-hit 两条结果链保持一致 |
| 移动足迹 | `BattleMovementService`、`BattleChargeResolver`、`BattleTerrainEffectSystem`、`BattleBoardRenderProfile` | 在正式移动/冲锋提交后按离开格生成同源时限地形，由 canonical contact-damage 链结算，并把已登记的 `render_overlay_id` 投影为对应高度的棋盘 overlay source |
| 通用桥接 | `BattleDamageResolver`、`BattleAttackCheckPolicyService`、`BattleSkillExecutionOrchestrator`、`BattleRuntimeSkillTurnResolver` | 复用命中、伤害、技能、耐久、时间线和状态规则 |

## 主链

```text
equipment ability JSON
  -> strict DTO / EquipmentAbilityImportGraphMapper
  -> EquipmentAbilityImportVocabularyValidator
  -> EquipmentAbilityDefinitionProjection
  -> EquipmentAbilityContentRegistry indexes
  -> ContentSnapshot / GameContentCatalog
  -> BattleEquipmentAbilityProjectionService
  -> BattleUnitEquipmentAbilityProjectionState
       (sources + temporal progress modifiers + cognition ceiling modifiers)
  -> BattleSkillAvailabilityService and/or trigger dispatch
  -> BattleEquipmentAbilityRuntimeService
  -> canonical battle services + BattleEventBatch
```

## 当前能力边界

虚空行者十件套对空间状态、吞法蓄能、命令类别封锁、资源虹吸与伤害性质合同的生产映射见[当前实现文档](../progression/void_walker_set.md)。

- 临时召唤期限由 `BattleTimelineDriver` 在 TU 推进和 Control 区间计分后，经 `IBattleTimelineRuntimePort` / `BattleTimelineBridgeService` 调用 `BattleEquipmentAbilityRuntimeService.RemoveExpiredSummonedUnits`，再由召唤 resolver 复用正式移除入口。到期先于状态周期、地形、读条完成和 ready 激活；静滞不延长绝对 TU 期限，turn-end 不再兼任清理。变化与日志进入当前 batch，自然到期不授予击杀或掉落。

- Binding、reaction、condition、fact query、action payload 和 state schema 都在加载期转为 typed definition；handler kind、fact、trigger 与 timing 由 manifest 生成的 typed kind 表（`EquipmentAbilitySupportContract.Generated.cs`）、闭集词汇与 trigger-timing/handler spec 驱动，数量以源文件为准。未知、ghost 或 consumer 不支持的 handler 必须在 import/registry 阶段拒绝，运行时不做字符串 fallback。
- `add_damage_dice` 只扩展一次伤害骰：它只出现在伤害查询 lane（`hit_bonus_damage_query`、`damage_roll_query.bonus_dice`），四条命中/进入半径 lane 都不接受，进入半径反应中的附伤以 `equipment_ability.contract.action.lane_unsupported` 拒绝。进入事件没有伤害骰可附加，after-hit 结果中的骰子也没有调用方结算为伤害；进入时的直接伤害用 `deal_damage`。`HandleHitAction` 在 `ApplyDamageDiceActions=true` 时的附伤分支仍保留，只服务于直接构造 after-hit context 的测试。
- 旧 equipment `.tres`、authoring Resource C#、TRES adapter/converter、loader constructor、ResourcePath provenance 与 Resource→Definition 兼容桥均已删除。runtime 只保留 immutable definitions、handler metadata/spec 和 battle consumers。
- `EquipmentAbilityContentValidationContext` 的 trait、skill、外部 status 三个 open-content catalog 都是必填合同；`null` 表示生产构建缺失依赖并返回 `EQA_VALIDATION_CONTEXT_INCOMPLETE`，非 null 空集合表示目录权威为空，不能用于关闭校验。damage tag 与 equipment slot 属于 closed domain，分别直接调用 `DamageTagContentRules` 与 `EquipmentRules`，不在 context 里复制可选白名单。
- Status 采用声明/引用两阶段校验。外部声明来自 `StatusContentRules` 的系统状态、技能 effect 和 trait passive status；battle 的 `BattleStatusSemanticTable` 消费系统状态声明并附加运行时语义，不反向拥有内容 ID。装备 pack 内的 `apply_status`（包括 fatal-intercept `success_actions`）、下一回合 AP 归零标记、target mark 镜像状态和区域接触状态先由 `EquipmentAbilityStatusDeclarationCatalog` 汇总，随后 `activation_status_id` 与所有 condition/fact/clear/consume 等引用再统一做 membership 校验。因此 pack 顺序不影响合法引用，未声明拼写不能进入 process snapshot。
- Binding 的 `activation_status_id` 不负责创建状态；它只在单位已经持有对应已声明状态时，投影稳定的 `battle_status:<unit_id>:<binding_id>` 装备能力来源。状态来源与原装备来源解耦，因此已施加到受益者的状态可在原装备卸下后继续提供自己的 reaction/fatal-intercept，直到状态正常到期或被移除。
- Binding 级 `mitigation_auras` 由 `BattleEquipmentAttackModifierResolver` 在每次伤害查询时从当前存活来源、阵营过滤和单位 footprint 格距动态收集，再经 `IBattleEquipmentDamageQuery` 合入 `BattleDamageResolver` 的 canonical immune/half/double/bypass 仲裁。光环不写受益者状态；来源死亡、来源投影移除或目标离开范围会在下一次查询立即反映，多个同层 `half` 只形成同一减伤层而不会连续折半。
- Binding 级 `movement_trails` 声明 trail id、替换组/优先级、可选 required skill、持续 TU、阵营、单一固定骰与伤害 tag。普通移动和 charge 共用同一选择规则：每个离开格生成同一 `field_instance_id` 的时限地形；接触伤害按每个单位、每个 field、每次移动命令最多一次，并标记 `BattleEffectOrigin.EquipmentAbility()`，因此不会被再次视为外部伤害触发装备递归。required skill 的高优先级轨迹只替换本次对应技能移动的低优先级足迹。战斗快照只携带 active terrain effect 的 `render_overlay_id`；是否可画由 `BattleBoardRenderProfile` 的 source spec 决定，未登记 id 保持不绘制，已登记但暂无专用贴图的 source 使用通用可见 generated fallback。
- `ignored_ac_components` / `ac_component_multipliers` 的合法 id 由 `AttributeContentRules` 校验；同一规则也驱动属性汇总、敌方属性投影、战斗单位构建和命中时 AC component 调整，不从 `AttributeService` 反向读取或复制白名单。
- 装备授予主动技能不写入角色 `known_active_skill_ids`。`SkillEntryId` 同时贯穿 HUD、选择态、命令、preview、execution、AI 与 scoped auto-cast。
- 套装阈值能力不伪装成普通固定装备 trait。`GearSetEvaluationService` 产生 `gear_set_threshold` 有效 trait，`BattleEquipmentAbilityProjectionService` 将其投影为 `PlayerPersistentGearSetThreshold` source，并把套装定义选出的真实 usage-anchor 装备实例用于 per-battle/per-world usage。换装后整份有效 trait 与能力来源原子重算。
- 玩家装备能力通过当前 battle-local equipment view 投影；敌方装备能力由 `EncounterRosterBuilder` 生成 battle-only source。`BattleEquipmentAbilityProjectionService` 只返回纯 `BattleEquipmentAbilityProjectionResult`，不回写单位；`BattleUnitEquipmentAbilityProjectionState` 深拷贝并一次替换 sources、binding 级 temporal modifiers 与 cognition ceiling modifiers，异常时保留旧投影。正式 encounter roster 启动由 `BattleRuntimeModule` 直接消费 builder 返回的 typed `BattleUnitState` 列表，不借道 canonical Godot payload，因而三个 runtime-only 组件保持同一 owner 生命周期。plain/programmatic BattleSim definition 也可从已投影单位捕获私有的规范化 seed，每局重建 canonical unit 后重新原子安装，并经 fresh typed `BattleStartUnitRoster` 一次性交给 runtime；该 seed 不进入 70-key codec，也不复用 AI mutation 的 raw-exact diagnostic snapshot。formal fixture 的 hostile 同样经 enemy-only typed roster 移交，不再走 canonical `enemy_units`；两个实际 formal benchmark已通过 process snapshot 注入 trait/equipment-binding catalog，但当前 authored `BattleSimUnitSpec` 不生成非空 seed，默认 loadout 本身也不保证产生 temporal 或 cognition modifier，因此不能推定每次默认模拟都存在非空装备能力投影。context-only `battle_party` / `enemy_units` 继续是 canonical 70-key 合同，只携带持久的单位基础认知与既有装备能力来源，不携带两个 runtime-only modifier 组件；需要保留完整投影的进程内调用方必须使用 typed roster。需要 Godot collection 的同步调用方才使用 projection lease。规则只消费 owner 的不可变 scalar read view；timeline/casting 读取 owner 在替换时按 `ModifierId` ordinal 预选的 action/cast 项，同 ID 仍由投影顺序中的第一项获胜，掷骰和属性读取仍按每次进度结算执行。
- Binding 级 `cognition_ceiling_modifiers` 只表达“这件装备处于投影来源中时，有效认知不能高于某级”。加载期要求 `modifier_id` 在 binding 内唯一、`ceiling` 为已知封闭认知值，并投影来源装备 instance id 与 binding id。多个装备、状态与基础认知同时存在时，`BattleCognitionRules` 取最低上限；换装、摧毁或来源刷新后由完整 equipment projection 原子重算，不把派生有效认知写入单位存档，也不靠状态镜像模拟“装备中”。
- `BattleEquipmentAbilityRuntimeService` 负责 reaction 时序、fact 查询、target mark、状态栈、召唤、立即武器攻击、内部技能、伤害/治疗、AP、临时边特征和能力状态；其中召唤职责拆分为其持有的 `BattleEquipmentSummonResolver`、target mark 生命周期职责拆分为 `BattleEquipmentTargetMarkResolver`、reaction 域的条件叶子与 fact 读取拆分为 `BattleEquipmentAbilityConditionEvaluator`（三态条件树遍历及比较/算术由 `EquipmentAbilityConditionRules` 统一拥有，七项共享 fact 与 `has_equipment_tag` 由 `EquipmentAbilitySharedFacts` 计算，granted availability 与武器 overlay 共用）、反应动作执行拆分为 `BattleEquipmentStatusActionResolver` / `BattleEquipmentSkillTriggerActionResolver` / `BattleEquipmentAreaActionResolver` / `BattleEquipmentDirectEffectActionResolver`、能力状态机拆分为 `BattleEquipmentAbilityStateResolver`、攻击修正收集拆分为 `BattleEquipmentAttackModifierResolver`（Setup 时相互接线，主服务保留事件入口、roll gate 与对外 internal 委托入口）。各 reaction 链的 binding/reaction 遍历、门禁顺序与 cooldown/once_scope 的消费提交点由 `BattleEquipmentAbilityRuntimeService.ReactionRunner.cs` 的封闭门禁策略统一拥有，`…ReactionPhases.cs` 共用能力状态修改、状态栈消费、行动点修改和清状态的动作分派，由各事件处理自身的预览、changed 与批次结果。fatal success 与 mark 到期保留专用路径。具体伤害、命中、技能、位移与死亡规则仍交给 canonical service。内部技能、区域动作解析器依赖具体结算服务与显式事件状态。目标标记解析器收拢标记执行、到期反应、移除及镜像重建，状态动作解析器负责状态执行、栈消费与来源失效清理；二者不持有 runtime 或主服务实例，战场、豁免与重掷日志上下文由调用方显式传入，来源、门禁、冷却和状态计时通过具体服务或窄委托接线，DisposeRuntime 清空借用引用。标记自然到期仍先执行反应再移除，卸装、死亡与清状态仅按既有来源规则清理并重建镜像，不派发到期反应。装备耐久摧毁后的工厂刷新协调归主服务。召唤解析器统一两类事件的容量检查、数量计算和原子创建，持有明确的 grid/damage 服务与来源查询；主服务只通过窄提交入口处理正式召唤移除和仪式开始/刷新，副本仍沿自己的状态清除单位与占格。直接效果解析器复用 canonical damage、目标标记和状态/条件服务，显式区分目标查询状态与传入伤害上下文的原始状态；门禁、冷却、状态计时和耐久摧毁后的刷新通过窄委托接线。二者不持有 runtime/主服务实例，DisposeRuntime 断开全部借用，保留原掷骰、到期、来源失效和正式/预览边界。能力状态解析器只查询当前 binding 索引。
- `BattleEquipmentAttackModifierResolver` 只借用具体 grid、条件/动作解析器以及来源、物品、门禁和业务查询委托，不持有主服务实例。`BattleEquipmentAbilityConditionEvaluator` 只借用动态物品目录与状态/标记解析器，不定位 runtime；条件树和事实比较仍由原 canonical rules 执行。组合根的 `EquipmentQueryPorts` 装配 `IBattleEquipmentAttackCheckQuery`、`IBattleEquipmentDamageQuery` 及原有法术、充能、普通命中附伤、伤害转换、豁免与光环能力接口，将必要的 fallback 战场作为独立实参传给计算模块。`BattleEquipmentAbilityRuntimeService` 继续显式实现写侧 `IBattleEquipmentCombatReactionSink`。`BattleAttackCheckPolicyService` 只注入 attack-check query，`BattleDamageResolver` 分别注入 damage query 与 reaction sink，冲锋机会消费与本次攻击预留由 reaction sink 提交，不再经 `BattleRuntimeModule` 或 12-member 聚合接口定位能力。
- `BattleRuntimeModule.BindEquipmentRulePorts()` 装配上述查询与提交端口，并把 `BattleEquipmentSpellAbsorptionResolver` 经独立的 `IBattleEquipmentPreShieldSpellAbsorptionPort` 注入伤害结算。该 resolver 处理法术吸收的准备、储能、释放、有效来源刷新、到期、死亡与战斗退出清理。装配时先完成装备 runtime/child resolver 接线，再原子绑定 policy 与 damage resolver。`GetAttackCheckPolicyService()` / `GetEquipmentAbilityRuntimeService()` 是无副作用 getter；测试替换 damage/hit resolver 必须走显式 configure 入口，不能靠 getter 隐式重新 `Setup`。
- `BattleAttackCheckPolicyContext.battle_state` 与 `DamageResolutionContext.BattleState` 是装备 query/reaction 的显式状态来源；屏障直伤、坠落伤害与免死后的递归 effect 也由调用方继续传递同一 state。端口不提供 `GetBattleState()`，规则模块也不保存 runtime owner；调用方不改写原始 primary state，仅目标标记和 nearby count 沿用独立显式 fallback，TU、环境等共享事实在 primary state 缺失时继续返回 Unavailable。Spell capture 仍在组合根按原 live TU 读取，查询中的 RollGate、once-scope、cooldown 和状态提交时点不变。
- `EquipmentAbilityTriggerKind.OnDamageTakenFinalized` 是 defender 侧正式伤害后触发点，在致死 trait / Last Stand / equipment fatal intercept 全部处理完且目标仍存活时读取最终生命。fact 同时提供 `raw_damage`、`damage_tag`、`hp_before`、`hp_before_percent_bp`、`hp_percent_bp`、`is_equipment_generated` 与 `is_self_damage`；最终 HP 伤害为 0 但正原始伤害存在时，只有 condition/action 显式引用 `raw_damage` 的反应才允许执行，既有只依赖最终伤害的内容不会被免疫伤害误触。Preview 在当前规则所需的 detached battle 子集上计算离散 roll-gate 概率，不消费正式随机队列；确定且受支持的动作只写 detached state，条件动作只报告概率，`modify_ability_state`、ground/mixed trigger skill 等无法安全投影的动作以 typed unsupported reason 返回。
- `ApplyStatusActionPayloadDefinition.ArmorClassBonusPerStack` 进入 typed status；`BattleHitResolver` 只汇总仍有效且 stack count 为正的状态层数，并做整数溢出保护。该字段表达状态 AC，不回写持久属性快照。
- `EquipmentAbilityBindingDefinition.RequiredEffectiveTraitIds` 是能力源投影前置门槛。`BattleEquipmentAbilityProjectionService` 用单位本次换装后重算的完整有效 trait 集合逐项复核；任一前置缺失时不投影该 binding 的 source、modifier 或技能入口。固定装备 binding 仍保留原装备实例作为 usage owner，因此可用套装阈值 trait 解锁单件能力而不把账本迁移到 gear-set usage anchor。
- `fatal_intercepts` 投影为不可变 `EquipmentFatalInterceptDefinition` 候选。`BattleDamageResolver` 先按 normal protection priority 复核旧式 fatal trait，再处理 Last Stand 和 `IBattleFatalInterceptArbiter`；因此高优先级死亡来源不会在装备仲裁前被普通致死特性截走。候选按 `resolution_order` 与稳定来源键排序，逐个复核 protection priority、来源、usage 和 roll gate。`consume_on_attempt` 可让失败掷骰消耗次数并继续后序候选；首个成功候选先恢复生命，再按声明顺序执行仅允许为 `apply_status` / `trigger_skill` 的 `success_actions`，随后终止本次仲裁。Preview 为每个候选返回 reach/success/contribution 概率、期望恢复和成功动作摘要；只有 branch-local 100% 且处于受支持安全子集的动作会应用到对应 detached branch，对外概率动作仍保持 conditional，内部技能递归预览有显式深度上限。带 saving throw 的伤害分别预览成功/失败分支，再按分支概率合并 fatal 候选与动作，不能用平均伤害决定是否丢弃致死摘要。多段伤害沿 `BattleDamagePreviewWorkingSet` 的 continuation frontier 延续每个分支的 HP/status/usage，`consume_on_attempt` 与 consume-on-success 分别按正式时点提交到 branch-local clone；即使分支已经死亡，只要后续段仍可能重新触发未消耗候选就继续保留。整个过程不推进正式 RNG、usage 或真实单位状态。`per_world_month` usage 直接使用 `WorldTimeSystem.StepToMonth(world_step)`，当前世界历法每月为 15 × 30 = `450 world steps`。
- 装备耐久使用 selector 与 `BattleDamageResolver.ApplyEquipmentDurabilityDamageToSelection(...)` 的 selected-target commit，不能在能力 handler 中二次随机或直接改 `EquipmentInstanceState.current_durability`。
- `AddDamageDiceActionPayloadDefinition.RequireWeaponDamage` 默认 true，保持既有武器能力只对含武器伤害的攻击生效。内容只有显式设为 false 时，才允许徒手或法术攻击的主直接伤害段取得该装备附伤；miss、DOT、地形、反射和装备产生的额外段仍由既有伤害段规则排除。
- `AddDamageDiceActionPayloadDefinition.ReplacementGroupId` 非空时，`BattleEquipmentAbilityBonusDamageReplacementRules` 对同组 action bundle 只保留最高 `ReplacementPriority`；同优先级按 binding id、action id ordinal 稳定决胜。不同组与未分组附伤仍可叠加，获胜动作的全部骰项作为一包保留；高优先级来源消失后，低优先级候选在下次只读收集时自动恢复。
- 来源消失、换装或装备摧毁后，`BattleUnitFactory.RefreshEquipmentProjection(...)` 先原子提交完整 equipment-ability projection，再由 runtime service 清理声明了 source-missing 语义的 target mark，并同步 changed unit/event facts。
- Preview 与 commit 共用只读规则收集；`BattleDetachedPreviewState` 深复制当前装备/致死规则需要的 units、cells、temporary edge、layered barrier、environment 与 world step，并由显式 required source/target clone 覆盖同 ID 的通用副本。objective、target mark、backpack/report 等尚未进入该 detached owner，因此新增依赖这些事实的预览规则前必须先扩展 clone 合同。装备授予技能在基础 canonical `PreviewCommand` 通过后，于新的 detached state 复用正式 `ResolveGrantedSkillUsed` 后置动作，向预览公开 reaction action summaries 与 `source_preview_after`，但不提交 usage 或真实 store；该来源快照不合并基础技能自身造成的 HP/status 变化，后者仍由基础 skill preview 字段单独表达。AI mutation guard 通过共同 owner 的 raw exact snapshot 保留 owner 缺失、三个组件各自的 null/empty、null entry、嵌套字段 null 和原始顺序，并输出 `equipment_ability_sources` / `temporal_progress_modifiers` / `cognition_ceiling_modifiers` 三个 stable key；它必须检测装备能力来源、认知上限、状态、mark、召唤、cells、environment、world step 和相关计数的非法变化并立即失败，不承担状态回滚。
- Continuation branch 只在全部 unit detached plain snapshot、全部 per-battle charge 与 world step 的 future-observable signature 一致时合并并累加概率；finalized reaction 中 branch-local 确定的 `modify_ability_state` 会写入 branch，从而阻止后续伤害段重复触发一次性能力。当前 frontier 没有硬上限；本地 roll gate 处于 `(0,10000)` 的 finalized 状态动作只生成条件摘要，不再把其状态分裂继续传给后续段。正式凤凰内容的 finalized 动作本地概率均为 `10000`，因此本套的连续伤害预览走精确分支；新增本地概率状态动作或大量 fatal 来源前必须先补 bounded/truncated 合同。

## 远程命令补伤与环境修正

`ranged_modifiers` 经严格 JSON 导入 `EquipmentRangedModifierDefinition`，覆盖远程命中、武器射程、自然 d20 暴击阈值、原生主直接伤害倍率、每命令每目标补伤、后置月标和可选有限齐射。`BattleEquipmentRangedRuntimeService` 由 `BattleRuntimeModule` 装配，单位拥有 typed 命令账本与战斗来源状态；pending cost transaction 携带冻结的命令与实际武器来源。命令阶段结束先 drain 既有反应，随后建立新月标并执行齐射；补伤不递归产生本机制。

`environmental_modifiers` 通过 `BattleEquipmentEnvironmentalModifierResolver` 提供森林与月光条件 AC，同 replacement group 取最高；`BattleLocalIlluminationRules` 从既有 timed terrain field 读取局部月光，独立于全局 `night`。板面与悬停共用这个查询。`AddDamageDiceActionPayloadDefinition.AllowEquipmentTriggeredSkill` 默认 false，仅显式授权的动作可为装备授予技能增加伤害骰；银月吊坠用此字段强化斗篷技能，其他装备附伤保持原边界。

具体生产内容、数值、未落地的世界能力与测试边界见 [银月战斗套装](../progression/silvermoon_ranger_combat_set.md)。

## 装备防守定义与结算

`defense_profiles` 是十二种互斥的 typed profile：相邻 AC、驻足防守、控制免疫、控制豁免、暴击降级、防守预备、堡垒形态、掩护、代伤、临时友方防御、临时友方鼓舞、跨低血线恢复。严格 DTO/import/validator 拒绝混合种类字段、未知引用、无消费者的组合与动态治疗骰；状态声明仍先收集再校验引用。`EquipmentAbilityDefinitionProjection.Defense` 冻结为 `EquipmentDefenseProfileDefinition` 派生记录。非预备/形态的修正按替换组取数值最高；预备/形态候选另用显式优先级，不按装备 ID 分支。

`BattleEquipmentDefenseState` 只保存本场驻足移动 epoch、已接受正常行动序号、准备、冷却、形态和已经授予的定时加值；移动由实际坐标提交打断。正常行动开始必须在控制跳过判定之后调用 `OnEquipmentActivationAccepted`，跳过不能恢复机会或消耗准备。装备重投影清理依赖来源的准备/形态；定时加值显式记录来源单位，`source_bound=true` 时在来源死亡、正式移除或绑定失效时跨单位撤销，false 时按授予快照独立持续。致死保护完成后、后续伤害反应前即执行同一撤销规则，正式执行与 detached 致死分支共享语义；观察裁剪省略来源不等于来源失效。授予、撤销和到期同步更新已计入移动容量的定时防御贡献，并传播受益者的 batch/装备刷新变化，不恢复移动点或改变行动锁。每日使用量仍落到真实装备实例；按战次数与冷却不会因重投影刷新。单位预览、detached owner 和 AI mutation snapshot 均携带本场防守状态，不将攻击内临时计划序列化为角色存档。

`BattleEquipmentDefenseEventRules.Begin` 在一段命中/连击阶段/连锁跳跃/地面波次前，冻结具有合格主伤害 effect 的目标和至多三名保护对象；相同逻辑攻击的不同阶段有独立 `DefenseEventId`。首次实际正减伤才提交机会和冷却；提交前来源丢失取消，提交后同一事件余下目标沿冻结计划结算。减伤在抗性、豁免和固定减伤之后、护盾之前，向上取整，1点未减小不能消费。掩护在成功命中确认后取消本次伤害和附随负面 effect，不产生一次“闪避成功”或命中失败装备反应。

`BattleDamageResolver.DefensePacket` 为同一父伤害 effect 的原始/转换伤害和已声明内联附段建立 `DamagePacketId`，聚合原目标防御与护盾后实际入血预算。代伤将预算一次提交给保护者的护盾、临时生命、生命和致死保护；不再次计算保护者抗性、固定减伤、暴击、转换或递归代伤。报告分别记录原目标伤害、保护者实际失血和各段预算；真实死亡沿窄 `IBattleEquipmentDefenseTransferSink` 回到正式单位死亡处理。来源角色、原目标控制效果和后置独立装备反应保留自己的归属。

直接伤害和 timeline 伤害均须在豁免结果触发 incoming conversion 前建立防御包。转换此时只预留次数，待实际伤害应用钩子与守护仲裁完成后提交；被归零或由守护替代的包不扣转换次数。

命令预览与 AI 通过 `BattleEquipmentDefenseCommandPreviewRules.ResolveScenario` 共用完整目标计划和 detached 状态，公开原目标与代伤者的生命变化，禁止写真实机会、日次数、状态或随机数。最小/最大骰与成功/失败豁免是命中条件下的显式情景；命中概率单独展示，不把两个情景宣称为所有随机组合的穷举。暴击预览单独公开防守方暴击降级概率；实际判定先落最终普通命中/暴击，再交后续伤害、反应和击杀归因。具体数值和逐件验证见 [铁壁要塞](../progression/iron_bulwark_set.md)。

临时友方防御的纯目标查询允许战场中同 ID 的 detached 评分角色，并使用其投影位置；实际授予入口独立检查来源对象与战场 owner 的引用身份。评分沿同一范围、观察与屏障规则查询，不向真实战场写入增益。

## 命令起手条件、随身领域与免疫恢复

`required_target_status_at_command_start` 与 `require_active_command` 使附伤/命中修正查询根命令开始时的目标状态；`BattleRootDamageCommandState` 持有冻结快照与每命令/目标替换组额度。伤害来源组单独保留，不能把装备附毒与普通武器毒伤合并后借用穿透。`on_qualified_command_damage` 等同一主效果及附段全部结算后，再按实际原始类型HP损失及存活状态消费 `root_command` 机会。canonical预览克隆命令额度并保留多目标命中分支，不修改真实RNG或次数。

`moving_areas` 经严格JSON投影到 `EquipmentMovingAreaDefinition`；激活、接触节流与截止时间归 `BattleEquipmentMovingAreaState`，由 `BattleEquipmentTemporalRuntimeService` 在技能提交、位移、生成、时间推进和来源变更边界消费。激活冻结DC，高档只替换同组低档；覆盖检查与战场范围显示共用 `BattleEquipmentMovingAreaRules`。`[start, expiry)` 内才允许接触跳伤，到期不额外补跳。来源失效取消领域，换持有人不能继承旧来源的状态或刷新使用次数。

`immunity_recoveries` 只允许声明本binding免疫贡献。`BattleDamageResolver.ImmunityRecovery` 使用同次原始骰、豁免及伤害预算，移除本binding的免疫后重算边际阻止量，保留其他免疫、半抗与固定减伤。完整父包及致死仲裁结束且目标仍存活才恢复；先计算基础治疗上限，再应用通用治疗倍率及生命钳制。转换进来的毒伤、装备生成伤害、自伤、友伤与自己的召唤物不提供恢复；预览公开独立治疗结果。

`retaliations` 提供相邻近战命中后的同组优先级和按攻击者冷却。战斗账本按装备实例、binding、reaction、攻击者持有，来源交换不清零。装备授予技能的每战共享使用量归 `BattleState` 的实例/usage账本，单位charge只作投影；detached预览复制账本，退出战斗才清理。`command_summoned_units` 只改变同源召唤物的优先目标，不发额外行动。

首个完整消费者及未接入的探索能力见[蛇母遗赠·万毒归一](../progression/vipers_kiss_set.md)。

## 代表性回归

- `tests/progression/schema/run_equipment_ability_content_registry_regression.cs`
- `tests/runtime/validation/run_equipment_ability_json_content_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_reaction_cooldown_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_unit_enter_radius_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_heal_attribute_modifier_regression.cs`
- `tests/battle_runtime/runtime/run_mark_mirror_status_heal_multiplier_regression.cs`
- `tests/battle_runtime/rules/run_equipment_durability_selected_target_regression.cs`
- `tests/battle_runtime/rules/run_attack_policy_parity_regression.cs`
- `tests/battle_runtime/rules/run_damage_context_typed_regression.cs`
- `tests/battle_runtime/runtime/run_executioner_axe_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_sands_time_weapon_ability_regression.cs`
- `tests/battle_runtime/ai/run_enemy_template_runtime_start_regression.cs`
- `tests/battle_runtime/state_schema/run_battle_unit_state_owner_api_regression.cs`
- `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`
- `tests/battle_runtime/runtime/run_lumberjack_axe_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_fatal_intercept_runtime_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_mitigation_aura_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_bonus_damage_replacement_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_movement_trail_regression.cs`
- `tests/battle_runtime/rendering/run_equipment_movement_trail_overlay_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_finalized_damage_status_ac_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_ability_preview_integrity_regression.cs`
- `tests/battle_runtime/runtime/run_phoenix_rebirth_set_regression.cs`
- `tests/battle_runtime/ai/run_battle_ai_equipment_granted_skill_regression.cs`
- `tests/runtime/facade/run_equipment_granted_skill_selection_regression.cs`
- `tests/battle_runtime/runtime/run_gorgon_crossbow_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_scorpion_bow_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_ravenplume_weapon_ability_regression.cs`
- `tests/battle_runtime/runtime/run_wolf_bow_weapon_ability_regression.cs`
- `tests/battle_runtime/skills/run_warrior_taunt_cognition_regression.cs`

## 2026-10-18 隐匿、行动背刺与共享使用次数

`stealth_profiles` 经严格 DTO、plain import 与 immutable `EquipmentStealthProfileDefinition` 声明隐匿、隐形、搜索、消音、感知遮蔽、浓烟，以及行动额度、AP 覆盖和移动权限。`BattleRuntimeModule.Stealth` 在正式技能提交和装备来源刷新边界调用 `BattleConcealmentService`；观察投影由 `BattleObservationRules` 供预览、AI、目标选择和 HUD 共用。来源移除清除随身效果，已投浓烟保留自己的期限。

`add_damage_dice.ambush` 声明成长骰、敏捷倍率、真实背面资格、正常行动额度及根命令完成后的隐形。`BattleAmbushCommandPlan` 在提交揭示前冻结资格、等级、敏捷和替换组赢家；正式主直接近战伤害在首次命中时消费，未命中不消费，免疫仍消费。连击与多个目标共享命令内机会；声明正常行动限制的档位还与同一行动的后续命令共享额度。蓄力通过 `SkillCostTransaction` 保留原计划。后置隐形必须等根命令反应排空并确认对应主段或附伤造成实际 HP 损失，再核对来源仍有效。

`granted_actions.usage_group_id` 可令同一装备实例的多个授予入口共享周期次数，仍沿既有战斗写回和世界日账本保存。攻击检定的有门控/无门控查询统一使用 `EquipmentAbilityFactContext.FromAttackCheck` 携带真实 `skill_id`，不会从当前 UI 选择猜测技能。新增可选 DTO 属性必须保留当前 schema 默认值；省略字段的源生成反序列化由 `run_equipment_json_optional_defaults_regression` 验证，不以放宽非法引用解决默认值丢失。

首个内容消费者与验收范围见[暗影刺客套装](../progression/shadow_assassin_set.md)。技能共用合同见 [`skill_runtime.md`](skill_runtime.md)，套装阈值来源见 [`../progression/equipment_sets.md`](../progression/equipment_sets.md)，武器投影见 [`weapon_dice_and_equipment.md`](weapon_dice_and_equipment.md)。架构装载范围见 [`../project_context_units.md`](../project_context_units.md) 的 CU-10、CU-13、CU-15 和 CU-16。

## 装备光环、后置反应与恢复合同

`excluded_effective_trait_ids` 与必需特性共同过滤绑定，战斗与探索投影共用语义；未知、重复及同时必需/排除的特性在发布前拒绝。同名非空 `usage_group_id` 的周期、最大次数、owner 必须跨绑定一致。技能 tooltip 从既有实例/战斗账本读取剩余数，不建立 UI 用量状态。

`check_auras` 支持友方 `armor_class_bonus`、主直接伤害 `damage_reduction` 及可选 `damage_tags`；`hostile_creature_tags` 过滤被压制的敌方单位，与攻击目标类型筛选分开。光环固定 DR 同组取最高，使用主伤害管线内的后置预算，在豁免与伤害倍率后结算且保留正伤最低 1；不增加最终 HP 的第二次扣减阶段。需要状态的光环使用同来源 provenance 与 `temporal_profiles` 的绝对期限。

`temporary_hit_points.granted_selected_target` 只用于单目标装备动作，保持正式技能选择的目标与 profile 距离约束，不改选最低血量单位。来源绑定状态的清理由换装、死亡及 roster 移除入口执行；独立授予队友的状态和临时生命沿自己的期限保留。

`on_granted_skill_used / after_root_settled` 是仅允许 `apply_status` 的后置反应阶段。根命令保存纯 ID、精确装备来源和已结算结果标量；全部反应结束后重查施术者存活与来源绑定，再执行原条件/用量门控并登记状态绝对期限。失败、取消及根结束清理待执行项，克隆不继承待激活状态。当前预览明确标记条件结果，不推测根反击后的存活概率，也不提前把新光环纳入本次反击减伤。

`spell_modifiers.direct_heal_percent_bonus` 仅增强普通主动法术主直接治疗。技能治疗通过 `BattleHealingRules` 组合最大生命比例与提交时冻结的意志修正，并应用正式减疗和缺血截断。净化共享该 owner 的有序白名单与种类上限；死亡专用 `heal_fatal_dead_only` 经 `BattleRevivalRules` 校验 roster/完整 footprint，恢复 1 HP、当前 AP/移动为 0 并重新参与正常时间轴。死亡入口立即取消读条，复起不恢复死前待执行动作或刷新用量。复起与临时生命属于仍保留的通用合同，本次持灯人 v2 不授予这些动作；当前具体内容见 [持灯人](../progression/lightbringer_set.md)。


## 持灯人 v2 的通用合同扩展

`illumination_auras` 为 binding 提供半径、视线要求及 `suppress_magical_darkness`；普通装备光与月光严格分开。状态派生光源核对实际装备来源、provenance 和绝对到期，隐藏来源在 detached 查询中转为带期限的匿名覆盖。工厂、初始化与召唤安装只读候选，观察、棋盘及 HUD 读取相同光照结果；单位更新也携带格光照，覆盖改变时才重绘地形。

`cleanse_exact_status_ids` 仅允许与 `cleanse_harmful` 及非空 `cleanse_allowed_status_ids` 配合，用于明确 ID 的所有状态贡献清除；默认净化仍遵守可驱散和数量限制。`frightened_then_lowest_hp_percent_then_unit_id` 为有界救护提供稳定目标顺序，治疗与净化共用冻结目标计划。正常直接治疗加成继续排除装备授予动作。

检定光环的主直接伤害减伤按 replacement group 取最高，在豁免及伤害倍率后消费，并保留 1 点正伤害；不会把免疫的 0 抬高。转换伤害用同组父段预算，预览和执行共用时序，其他既有固定减伤规则不随此合同改变。领域激活预览通过 detached 条件状态对比当前防御与新防御，AI 仅评价净增收益，并标示根结算后存活这一条件。

每战授予动作可用 `usage_owner_kind=gear_set_battle`，由 `BattleState.EquipmentUsage` 保存穿戴者／套装／组的次数与绝对冷却 TU；当前授予技能的 `cooldown_tu` 同步提交，不依赖可更换的装备锚。真实装备实例每日账本继续由原持久化路径处理。正式内容及本轮执行证据见 [持灯人套装](../progression/lightbringer_set.md)。

## 移动准备与有限后续动作

`movement_attack_profiles` 经 strict DTO、ImportModel、validator 和 immutable `EquipmentMovementAttackProfileDefinition` 发布；配置声明成长骰、替换组、移动门槛、条件形态、有限流血和后续技能。`BattleEquipmentTemporalState.MovementAttack` 保存成功普通步进、末段直线、正常行动额度和冷却；`BattleMovementAttackCommandPlan` 在付费提交时冻结等级、属性与整包赢家，延迟施放沿 `SkillCostTransaction` 保存同一计划。主直接原生近战首个合格命中消费额度，附伤实际 HP 归因单独记录。流血沿正式伤害/状态时间线，刷新保留未到来的 tick 与原伤口归因。

`BattleEquipmentTemporalState.MovementFollowup` 保存侧步行动额度、形态总额度、目标记忆和版本化机会，根完成只生成待用描述；正式授予技能再选择落点或目标。`BattleEquipmentMovementFollowupRules` 共用来源、行动、控制、可见性和逐格路径门禁；预览与执行都在消费前查询终点普通攻击合法性。奖励移动只豁免冻结触发目标的借机攻击，其他威胁、地形、屏障和中断继续走正式移动链。追击用装备来源的普通武器攻击，不重新领取原生命令奖励。机会版本进入技能入口 ID，陈旧入口不能兑现新机会；卸装只清机会，不退还本行动或本场额度。

形态剩余移动许可由当前有效来源查询贡献，不改写共享许可布尔值或返还移动点；暂态状态进入 clone、detached preview 和 mutation diagnostics，不加入长期角色存档。环境修正支持显式 `always` 条件与 `attack_roll_bonus`，徒手 profile overlay 可声明 `required_profile_kind`，不会覆盖持有武器的基础攻击。具体配置、验证及未覆盖的探索/表现见[丛林猎豹 v3 战斗核心](../progression/jungle_panther_set.md)。

## 永恒学徒的临时法术与资源恢复

永恒学徒 v2「无限之塔·未完之书」的 `temporary_skill_profiles` 由 `EquipmentTemporarySkillProfileDefinition` 承载个人观察范围/容量、允许目录和临摹／预置研习 granted action；旧温故动作已移除。目录校验覆盖声明支持的完整等级形态，包括多槽位、持续状态、解除魔法及 generic blink，拒绝未知或未支持的结构，不再限制为即时伤害／状态白名单。`BattleTemporarySkillState` 拥有本场观察和同时最多一页、每页一发的访问权限，`BattleSkillAvailabilityService` 将其投影为 `TemporaryStudy` 独立入口，沿原技能的预览、费用、目标、冷却和执行路径使用，不修改永久技能集合。

观察在普通法术根命令完整结束、反应排空后读取本人视线、感官及距离并记录；个人视觉不借用队友的真视，复现不生成新观察。`BattleState.TemporarySkillModes` 拥有开战冻结的每日戒指／满套每战模式及真实戒指实例占用标记，`BattleState.EquipmentUsage` 拥有满套两页用量，日模式继续使用实例日账本。`PrepareTemporarySkill` 免费签页，不推进正常行动时序；确认消费一页，弃置／到期不返还。正式施法费用提交消费一发，pending cast 持有独立 `BattleTemporarySkillCastOrigin`，合法开始后不因页到期或用尽取消，但死亡或必要来源失效仍取消。已施加的原法术效果保留其生命周期与无成长 origin；`SkillProgressionEligibility` 和状态来源贡献隔离正式／临时成长资格。重投影、转交、复活或重绑定不重发模式额度。

预习批注是 `BattlePreparedSpellRules` 管理的独立可选费用项，可与合法附伤选项共存；先按正常修正计算聚合 MP费用，再减半并向上取整，与页和正式费用共同校验、提交，每战两次。袍的首次正 MP完成庇护沿根完成事实及 `BattleEquipmentSpellCompletionGuardRules` 消费机会，不在内部装备动作或打断时触发。

`granted_resource_recoveries` 由 `EquipmentGrantedResourceRecoveryDefinition` 为指定授予动作提供固定 MP、最大 HP百分比或最大 MP百分比三种互斥公式；百分比向下取整并钳制缺口，不复活，也不解锁 MP。执行、入口门禁和 detached preview 共用计算，预览通过 `mp_recovery`／`HealingGrants` 输出实际恢复量供 AI消费。普通固定动作使用既有装备次数账本；临时命令的异常成本恢复仅覆盖资源、冷却和相关次数 owner。生产配置、聚焦验证入口及未验证面以[永恒学徒当前实现文档](../inventory/eternal_apprentice_set.md)为准，本节不追加测试或原生呈现结论。
