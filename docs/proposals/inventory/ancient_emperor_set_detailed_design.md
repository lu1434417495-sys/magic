# 古代帝王十件套详细设计：万民之冠·不落王庭

> 状态：第一版历史提案，未落地；已于 2026-10-20 被[第二版完整设计](ancient_emperor_set_detailed_design_v2.md)替代。本页只保留设计沿革，不再作为实施依据。
> 核对日期：2026-10-19；依据当前共享工作树，基准 HEAD 为 `c027a1be5bf79bd9a9404a574d920ee0685d74ab`。
> 本轮只新增本稿。原作者资料、中央奖励候选表、生产 JSON、运行时与存档均不修改。本文中的新增类型名、技能 ID 和规则均是拟定合同，不代表已存在的字段。

## 1. 选题、定位与输入

选择 Set 10 **古代帝王**，`ancient_emperor_set`；建议整套展示名为 **万民之冠·不落王庭**。

定位：中甲前线指挥者。靠近敌阵制造威压，为队友创造命中窗口；关键时刻展开随身王域。武器和盾由玩家自由选择，十件成员不占武器或盾槽。核心玩法是站位与号令，不以直接治疗或自身伤害作为主要卖点。

本次检索 `ancient_emperor` / `古代帝王`，生产 `gear_sets/items/traits/equipment_abilities/skills`、`scripts/`、`tests/` 均无命中；`docs/proposals/inventory/` 此前也没有专项设计稿。它已有作者单件和中央奖励草案，所以本稿是在既有主题上完成可实施设计，并非新造第 101 套装备。

设计输入：

- [四件护甲作者资料](../../content/equipment_sets/sets_06_to_10.md)：Set 10，冠冕、铠甲、护手、战靴。
- [六件饰品作者资料](../../content/equipment_sets/sets_06_to_10_accessories.md)：Set 10，斗篷、项链、左右戒、玉玺、徽章；能力也藏在描述正文中。
- [中央奖励候选](../../content/equipment_sets/existing_set_bonus_redesign_01_34.md)：Set 10 的 `2/5/8/10` 拓扑。本稿细化其含糊处；旧四件“帝王威仪”不额外叠加。
- [属性映射提案](../../content/equipment_sets/existing_set_attribute_optimization.md)：旧字段向当前六维、资源属性和检定的映射意图。
- [套装当前实现](../../design/progression/equipment_sets.md)、[装备能力当前实现](../../design/battle/equipment_ability_runtime.md)：实际可用能力仍以源码为准。

保留十件的 ID、槽位、单件名称和基础价格。传奇世界唯一获取、下文精确时序与未实现能力的范围，都是本稿建议。中央表中“尚缺持久套装次数”等历史文字不再作为新建系统的依据。

## 2. 十件装备与完整底盘

共同规则：不可堆叠，无随机词条；沿用现有传奇装备实例及耐久流程，建议初始耐久 200。四件中甲，冠冕与铠甲 `max_dex_bonus=2`；其他部件不新增敏捷上限或职业限制。全套设计考察职业等级 1–20，当前生产职业内容的等级 5 上限不是设计上限。

拟采用当前 authoring 字段：`max_hp → hp_max`、`max_mana → mp_max`、`charisma_bonus → willpower`、旧移动 5 尺 → `move_point_capacity_bonus +1`；斗篷 AC 转为 `deflection_bonus`。这是新内容的字段映射，不新增旧字段别名或读取兼容。检定加值进入 typed exploration modifier，不塞进无消费者的属性键。

| 部件 / item_id | 槽位 | 固定属性 | 单件特殊能力及边界 | 基础买价 / 建议卖价 |
|---|---|---|---|---:|
| 古代帝王冠冕 `armor_ancient_emperor_head` | head | 护甲 AC +2；说服 +3 | 对较低 CR 目标的社交检定再 +3：保留意图，目标化社交入口缺失，见 §6 | 22,000 / 11,000 |
| 古代帝王铠甲 `armor_ancient_emperor_body` | body | 护甲 AC +6；HP 上限 +10；意志 +1 | 1 格内每有一个存活敌方单位，情境 AC +1，最多 +2，见 §4.2 | 40,000 / 20,000 |
| 古代帝王护手 `armor_ancient_emperor_hands` | hands | 护甲 AC +1；攻击检定 +1 | 对较低 CR 敌方攻击 +2；与两件套的条件 +1 同组取最高 | 17,000 / 8,500 |
| 古代帝王战靴 `armor_ancient_emperor_feet` | feet | 护甲 AC +1；移动点容量 +1 | 永恒王朝故土全部检定 +1：保留意图，故土和通用检定上下文缺失 | 17,000 / 8,500 |
| 古代帝王斗篷 `acc_ancient_emperor_cloak_10` | cloak | 偏斜 AC +1；说服 +3 | 描述中的“敌人越多越沉重、越明亮”是叙事，不另加负重惩罚或一份邻敌 AC | 12,000 / 6,000 |
| 古代帝王项链 `acc_ancient_emperor_necklace_10` | necklace | 意志 +1；MP 上限 +10 | 每日一次魅力类检定优势、领导 +3：保留为探索后续范围，见 §6 | 10,000 / 5,000 |
| 古代帝王戒指·征服 `acc_ancient_emperor_ring_1_10` | ring_1 | 说服 +2；MP 上限 +5 | 每日一次可说服/威吓目标自动成功；历史 +3：保留意图，不能以当前手动投骰冒充对话结果 | 8,000 / 4,000 |
| 古代帝王戒指·立法 `acc_ancient_emperor_ring_2_10` | ring_2 | 洞察 +2；MP 上限 +5 | 洞察另 +3、每日一次法律/道德建议：均需探索后续范围；固定洞察 +2 同样尚无 consumer | 8,000 / 4,000 |
| 古代帝王传国玉玺 `acc_ancient_emperor_trinket_10` | special_trinket | 说服 +3；历史 +3 | 战斗“临时法令”每日三选一，见 §4.4；智慧检定 guidance 保留意图，历史固定加值也待检定入口 | 9,000 / 4,500 |
| 古代帝王徽章 `acc_ancient_emperor_badge_10` | badge | 威吓 +2；说服 +3 | 抉择时变重为故事，不推断玩家的善恶、不新增惩罚 | 7,000 / 3,500 |

十件买价合计 **150,000**；建议卖价按 50% 为 **75,000**，实际商店倍率交由现有价格规则。

完整作者底盘为：**护甲 AC +10、偏斜 AC +1、攻击 +1、HP 上限 +10、MP 上限 +20、意志 +2、移动容量 +1；说服 +14、威吓 +2、历史 +6、洞察 +5、领导 +3**。后三种检定合计包含描述中的单件能力，当前不能作为已可用收益宣传。说服满两件另 +3，合计 +17；冠冕的条件社交 +3 尚未包含在内。

固定 HP +10 只是保留单件底盘，不承担后期坦度设计。意志 +2 是基础属性加值，不能直接写成命中或豁免 +2；其调整值由正式属性系统派生。

## 3. 套装奖励

成员由 `GearSetDefinition.MemberItemIds` 显式列出上表十项；不按 tag 计数。破损、错误槽位、重复物品 ID 按现有评价规则处理。各阈值累计，只有下表注明的同组数值替换。

| 件数 / 拟定阈值 ID | 名称 | 精确效果 |
|---|---|---|
| 2 / `imperial_presence` | 帝王之仪 | 说服检定 +3；自身对较低 CR 敌方攻击检定 +1。后者与护手条件 +2 进入 `emperor_lower_cr_attack`，只取 +2，不能得到 +3。 |
| 5 / `imperial_majesty` | 众敌俯首 | 以穿戴者为中心的 2 格动态领域：较低 CR 敌方的总 AC −1。只影响领域内目标，不要求攻击者也在领域内；同组 `emperor_enemy_ac_penalty` 只取最强压制。 |
| 8 / `imperial_edict` | 帝王敕令 | 主动 1 AP、0 MP、0 体力、无读条、每场战斗 1 次。3 格内至多 4 名其他存活友方获得“受命”：120 TU 内下一次合格攻击命令命中 +2；同时 3 格内可见且作用线合法的敌方进行意志豁免，失败恐惧 60 TU。恐惧不受低 CR 条件限制。 |
| 10 / `imperial_domain` | 不落王庭 | 主动 2 AP、0 MP、0 体力、无读条、每世界日 1 次，持续 300 TU。王域随穿戴者移动，半径 4 格：自身与友方攻击及六类属性豁免 +1；较低 CR 敌方 AC 压制改为 −2；穿戴者攻击王域内较低 CR 敌方时，每个合格主直接伤害段附加 1D6 光耀。 |

十件领域是五件领域的升级：激活时半径由 2 格变 4 格、压制由 −1 变 −2；结束后恢复五件效果。不是两圈各减一次 AC。十件附伤仅在王域期间、目标也在王域内时生效，防止远距离攻击取得未展示的领域收益。

王域友方攻击/豁免分别使用 `emperor_domain_attack`、`emperor_domain_save`；同套多来源取最高，其他套装的不同组仍按当前通用规则组合。八件“受命”是独立的一次命令奖励，可与领域 +1 叠加为该命令 +3。这里不凭套装名禁止其他职业技能加成；组合上限属于后续平衡验收。

### 3.1 玩家实际获得的增量

- 护手已装备时，两件套的条件攻击 +1没有新增战斗收益；其价值是未集齐护手时提前获得威压，以及完整的说服 +3。这一重叠按原候选方案保留并显式列出。
- 五件常态：低 CR 敌方 AC −1，队友也能利用；铠甲的邻敌 AC 是单件效果，不能再次计入五件奖励。
- 八件：最多四名队友各一次攻击命令 +2，且能恐惧高 CR 敌人；不是给四名队友各额外行动。
- 十件对低 CR 敌方：普通攻击的条件加值仍最多 +2；新增领域攻击 +1、目标 AC 压制 −2、每个合格伤害段平均 3.5 点光耀（抗性与暴击前）。不能把护手 +2 全算作满套新增。
- 十件面对 CR 不低于穿戴者等级的首领：没有低 CR 攻击加值、AC 压制或光耀附伤；仍有领域攻击/豁免 +1、敕令与玉玺。这是明确的弱项，当前设计不能宣称首领输出套。

普通 d20 区间内，攻击 +1/目标 AC −1各通常对应约 5 个百分点命中率变化；临界命中、优势、自然骰和正式命中规则会改变结果。这里只解释价值，不把它当作已测 DPS。后续数值验证至少覆盖等级 1/5/10/20、单敌首领/多个低 CR 敌人、单人/四名队友三组差异。

## 4. 关键机制的无歧义合同

### 4.1 “较低 CR”

精确条件为 **目标正式模板 CR < 穿戴者正式角色等级**，严格小于，CR 保留小数。等级取 `UnitProgress.character_level` 投影出的 `BattleUnitState.CharacterLevel`，不取某一职业 rank、物品等级、技能等级或装备数量；不把角色等级强行封顶到 20，多职业仍遵循当前角色等级定义。

目标 CR 来自 `EnemyTemplateDefinition.ChallengeRating`，必须以只读 typed fact 送入战斗。普通敌人使用其模板值；装备召唤目前没有战斗 CR 投影，只有未来显式声明 CR 的召唤才参与比较。玩家/队友没有 CR 定义时返回不可用。CR=0 是合法数值，缺值不能用 0 代替；内容校验要求 CR 有限且不小于 0。攻击者缺少明确角色等级或等级小于 1 时也返回不可用，不能拿目标等级或默认 1 猜测；正式敌方等级来自 `CreatureLevel` 的现有投影，不自行改成 CR。

拟新增一个带 `HasValue` 的战斗挑战等级事实和通用比较条件；共享 runtime 不出现 `ancient_emperor` ID 分支。所有 player/enemy/summon/preview/AI/战斗种子复制路径必须明确保留缺值，不增加全局 CR 回退规则。HUD 不额外公开原始 CR 数值；对玩家已经能够观察和预览的目标，允许显示真实派生 AC、命中率、附伤和“威压生效”标签，因此玩家可以推断条件成立。尚未观察到的单位不被新增目标列表、领域日志或标签暴露；信息过滤仍交给现有 observation owner，不以伪造可见目标的预览数值保密。

### 4.2 邻敌 AC、距离与光环

铠甲复用已有 `adjacent_armor_class`：按完整占格的最小地格距离，距离 ≤1 的不同存活敌方单位各计一次，上限两个；大型单位不能按占格重复计数，己方、尸体、地形物不计数。该情境防御只按距离判定，不额外要求作用线，隔墙但满足地格距离的敌人也计数。它是当前正式防御查询的总 AC 加值，normal/touch/flat-footed 均生效；与物品固定的护甲 AC +6 分开，不新增 AC 组成类型。

五件和十件的敌方 AC 压制属于总 AC 修正，经正式 AC 规则作用到 normal/touch/flat-footed，不能只修改某个显示面板。多来源取绝对值最大的一个，不能将 −1 与 −2相加。读取目标当前阵营、位置和存活状态；每次攻击检定重新查询，无需给所有敌人常驻写一份负面状态。

所有半径统一使用正式占格距离服务，不手写曼哈顿距离。领域作用线由正式 barrier/LOS 规则裁决；进出、传送、强制位移、源倒下或卸装后立即重算。现有友方检定光环尚不能据此宣称已实现“敌方 AC + CR + 作用线”这一组合。

### 4.3 帝王敕令和下一次攻击命令

拟定技能 ID：`equipment_ancient_emperor_edict`。以施法者为中心选择受益友方，不要求玩家逐个点选四人。优先未持有同组“受命”的合法友方，再按距离、`unit_id` ordinal 排序，最多四名；排除自己，包含友方召唤物。预览明确高亮实际受益者，不用 AI 的目标价值改变玩家的实际名单。

同源或异源的“受命”都只保留一份 +2、一次使用机会；再次施加只把到期时间延长至较晚者，不增加命令次数。同值来源按稳定来源键选胜者并保留完整 provenance；败者不保留待重新生效的备用令牌。敌方恐惧按目标分别结算，免疫或豁免成功不影响友方受命。DC 由正式 `caster_spell` 规则使用意志与熟练度计算，拟定为 `8 + willpower_modifier + proficiency_bonus`，不硬写 DC 15。

“下一次攻击命令”限定为玩家或 AI 正式提交、包含攻击检定的主动根命令。普通攻击、武器主动技能、需攻击检定的主动法术均可；不包含自动反击、借机攻击、装备触发技能、持续伤害、无需命中检定的直接效果。一次连击、多段或多目标命令中，所有主攻击检定都得到同一份冻结 +2；不是每段消耗一层，也不把它再次传给派生反应。

时序：预览只读取；最终合法性通过后，在根命令提交时原子消费“受命”，并将 +2冻结进该命令上下文。取消或最终合法性失败不消费；已提交后未命中、被中断或目标死亡不返还。读条命令按开始提交时消费，之后状态自然到期不撤销已冻结命令。源装备失效会清除未消费的受命，已提交命令正常完成。

施法者至少需要一个合法受益友方或可作用敌方才可提交敕令；不因为 AI 判断收益低而禁止玩家释放。已存在受命且仍可刷新期限的友方也是合法目标。所有敌人豁免成功仍消耗本次 AP 和每战次数。

### 4.4 玉玺：临时法令

将原文“例如”收敛成三个明确选项，属于本稿拟定内容。每日共用一次，不是三个技能各一次。选择 3 格内可见、作用线合法的一名存活友方；允许自身。1 AP、0 MP、0 体力、无读条，提交时复核目标与选项。

| 选项 / 拟定技能 ID | 效果 | 精确边界 |
|---|---|---|
| 赈济 / `equipment_ancient_emperor_edict_heal` | 恢复 2D10 HP | 走正式治疗、治疗上限与禁疗规则；不复活、不产生临时生命。满血目标仍按通用治疗合法性处理，AI 可判断无收益。 |
| 赦免 / `equipment_ancient_emperor_edict_guard` | 获得 120 TU 的一次伤害豁免准备 | 只免疫下一次敌方主直接伤害结算包；同包多个伤害类型一起免疫，多段命令后续包不免疫；DOT、反射、自伤、环境伤害不消耗也不受保护。正式防御后伤害本来为零时不消费。必须接入通用防御包仲裁。 |
| 征伐 / `equipment_ancient_emperor_edict_assault` | 获得 120 TU 的一次追击准备 | 受益者下一次正式主动武器攻击根命令完成后，对该命令第一个实际命中的、仍存活且仍在合法攻击范围/作用线内的敌方，追加一次标准武器攻击，0额外 AP/MP/体力；无符合目标则保留准备至到期。 |

征伐追击使用受益者当前正式武器档、命中与伤害服务；来源标为装备生成攻击，不触发另一份征伐、王域主段附伤或依赖主命令的装备循环。追击不能再消费另一枚“受命”；也不生成新的普通行动机会。每个受益者同一根命令只允许一次此类法令追击，实际提交追击才消费准备；稳定仲裁排除重复来源，不修改其他技能独立规定的连击次数。

玉玺三项共用实际玉玺实例，granted action 分别配置 `usage_group_id=imperial_seal_edict`、`usage_period_kind=per_world_day`、`max_uses_per_period=1`；不是拼成一个复合字符串键。选择取消、合法性失败不花次数；成功授予准备即消耗日用量，准备未触发便到期也不退款。已授予准备在玉玺卸下/损坏、来源死亡、受益者死亡、战斗结束时清除。赦免和征伐均是需要单独验收的框架扩展，不能用文本标签伪装实现；若实施分批，应明确只有赈济可用的阶段不等于玉玺完整落地。

### 4.5 王域附伤与时钟

拟定技能 ID：`equipment_ancient_emperor_domain`；每世界日键 `imperial_domain`，锚点冠冕。300 TU 从正式状态提交时开始，按绝对到期 TU 结束，不等同“3 回合”。时钟和动态字段归 battle-local typed owner；退出战斗后不保留领域。

附伤条件：穿戴者为来源、目标敌对且在 4 格有效领域内、CR 比较通过、属于主动根命令的真实主直接伤害段。武器、徒手、需攻击检定或直接伤害的普通主动法术均可；排除装备生成攻击、触发技能、额外伤害段、DOT、反射、地形和自伤。每个真实主段独立结算，不用按根命令去重掩盖连击差异。骰子加入同一正式伤害包，按其光耀抗性结算；本提案规定附伤骰不因暴击额外翻倍，实施必须使用或扩展明确的 typed 骰子暴击策略。

多来源 `emperor_domain_radiant` 取最高 1D6，不递归触发自身。无有效伤害段就没有附伤；预览用期望值，不抽正式随机数、不消费日用次数、不写状态。

## 5. 次数、获取、存档与清理

日用量使用现有装备实例 usage；每战量扩展现有 battle-local 账本的 typed owner key。不采用旧中央草案里新建 `PartyMemberState.GearSetUsageState` 的建议，也不把周期、上限拼入 usage ID。

| 内容 | owner / 键 | 失效与恢复 |
|---|---|---|
| 八件敕令次数 | 本场 battle 账本，拟定 typed owner 为 `GearSetBattle(wearer_unit_id, gear_set_id)`；`usage_group_id=imperial_edict`、`usage_period_kind=per_battle`、`max_uses_per_period=1` | 投影锚点仍优先冠冕，否则按现有规则选成员；使用量不再由该物理锚点决定。换装换锚不刷新，跨战重置。 |
| 十件王域次数 | 冠冕实际装备实例；`usage_group_id=imperial_domain`、`usage_period_kind=per_world_day`、`max_uses_per_period=1` | 十件天然含冠冕；跨战、换人、买卖、卸装、保存读取不刷新，按正式世界日边界刷新。 |
| 玉玺三选一次数 | 玉玺实际实例；`usage_group_id=imperial_seal_edict`、`usage_period_kind=per_world_day`、`max_uses_per_period=1` | 三个授予技能入口共享同一实例和 usage group。 |
| 受命、赦免、征伐准备、王域 | 战斗状态，含来源单位、实例、binding、到期 TU | 来源失效、死亡、相应阈值不足、到期、战斗销毁清理；只删匹配 provenance 的来源。 |
| 条件 AC 与攻击、光环结果 | 纯派生查询 | 不写存档，不缓存第二套实际属性。 |

任何失败提交需恢复本次 AP/次数/准备的共同原子边界；不能因预览访问或 UI 展开写入账本。已经提交并产生正式结果后发生的后续错误，不凭空宣称整条命令已经回滚；沿用当前命令错误边界并增加针对性验证。

建议采用现有新档世界唯一装备池：十件显式登记在 `GameSession.UniqueEquipment`，每件只 mint 一个原始实例，经商店/战利品转移同一 `instance_id`；不借普通随机生成复制。保留现有获取机制，不新增未核实的“帝陵任务”或改动首战奖励。旧存档不会自动补发；本稿不包含迁移或兼容逻辑。

战斗结束由既有用量写回将王域和玉玺消耗落到原装备实例；保存失败按现有事务边界回滚。装备交换后谁持有实例不改变该实例的日用量。

当前 `BattleState.EquipmentUsage` 以实例身份区分用量，无法自动保证八件换锚不刷新。本稿明确要求扩展其 typed owner key，区分既有 `EquipmentInstance(instance_id)` 与新增 `GearSetBattle(wearer_unit_id, gear_set_id)`，再与独立 `usage_group_id` 组合查账。只对套装的每战动作使用后者；物品自身每战量、套装每日量继续用实例身份。来源重建仅改变绑定到哪个有效实例，不复制、删除或重置已存在的套装战斗账本；受益者换成另一名角色时按另一名角色自己的每战账本计算。新键参与 detached clone、AI mutation snapshot 和正式战斗转移路径，战斗结束销毁，不进入长期 save。取消/失败不得新建一条已消费记录。这样既不强加冠冕穿戴门槛，也不创建并行的套装持久化框架。

## 6. 探索能力：保留的意图与真正缺口

当前 `AbilityCheckService` 有说服、威吓等闭集检定，`GameRuntimeFacade.RunManualAbilityCheck` / 人物探索面板提供手动 DC 投骰入口。**这不等于 NPC 对话、任务交涉或国家统治已经接入这些装备效果。**

可随首批战斗内容接入：所有无条件说服/威吓加值和两件说服 +3，使用现有 exploration modifier→有效装备投影→人物面板→手动检定链。不同单件加值按原文相加，同一实例不能重复投影。

以下不得写成首批玩家已生效描述，也不得静默删除原作者意图：

| 原效果 | 本稿处理 | 后续真正需要的入口 |
|---|---|---|
| 冠冕对较低 CR 生物社交 +3 | 待目标化社交；届时只对说服/威吓/其他正式社交 kind 生效 | 带目标身份、CR、可交涉状态与来源的 typed 检定请求；当前手动 DC 窗口无目标 |
| 项链魅力类优势每日一次 | 不把魅力类偷偷改成全部意志检定；拟将正式说服/威吓归入此类，其他未来 kind 显式登记 | 两次 d20 取高、结果记录、提交型日用量和真实社交 consumer |
| 领导 +3、历史 +6、洞察 +5 | 数值保留在本稿，首批不注册不可消费的 modifier | 检定 kind、属性映射、结果/UI 与至少一个正式调用者；只扩 enum 不算落地 |
| 征服戒指自动成功 | 仅限明确可交涉目标，不能击穿敌对锁定、任务前置或必败剧情；未设计完整前不启用 | 对话/任务结果提交事务、不可尝试与可投骰的区分、日用量及回滚 |
| 立法戒指“最公正、最合法方案” | 保留叙事，不承诺自动判断任何情境的客观答案 | 有作者提供答案的具体事件/选项入口；不新建“全知裁判” |
| 玉玺重大决策 guidance | 保留意图；不等同每次意志豁免优势 | 可请求的决策检定类别、使用条件与次数合同；旧稿未给出频率，不凭空当作无限优势 |
| 故土全部检定 +1 | 待世界设定确认及区域数据；不把任意遗迹/城镇视作故土 | 正式历史国域标记和检查上下文；攻击、豁免、探索的明确适用集 |

因此后续“实现本稿”应以战斗核心与已有手动检定入口为首批范围；上表探索项是明确待设计/待系统入口范围，不能宣布十件所有历史功能已完整落地。若要求连同社交、故土功能全部完成，需要先设计其实际使用场景，而非仅增加装备 JSON。

## 7. 已有能力与最小扩展

以下以本次源码读取为证据，既有测试文件只是后续复用入口，本轮未执行。

| 面 | 当前证据 | 本套需要做的事 |
|---|---|---|
| 成员与阈值 | `scripts/systems/inventory/GearSetEvaluationService.cs`、`scripts/player/progression/gear_sets/GearSetContentRegistry.cs` | 复用十件显式 membership、阈值 trait、锚点校验；新增内容即可 |
| CR 与角色等级 | `scripts/enemies/definitions/EnemyTemplateDefinition.cs` 有 `ChallengeRating`；`scripts/systems/battle/runtime/BattleUnitFactory.cs` 投影 `CharacterLevel`；敌方投影的是 `CreatureLevel` | 补战斗 CR 事实、缺值合同、比较条件及 read view/codec/preview/AI snapshot/种子复制路径；不能将模板字段当成现成 reaction fact |
| 友军攻/豁免光环 | `scripts/player/progression/equipment_abilities/EquipmentCheckAuraDefinition.cs`、`scripts/systems/battle/runtime/BattleEquipmentAttackModifierResolver.CheckAura.cs`、`scripts/systems/battle/rules/BattleEquipmentCheckAuraRules.cs` | 复用最高组规则；补本稿需要的作用线条件及相同 preview 支持，不新增另一套 buff 循环 |
| 邻敌 AC | `EquipmentAdjacentArmorClassDefenseDefinition`、`BattleEquipmentDefenseRules.ArmorClassBonus`、实际 `BattleEquipmentAttackModifierResolver` 消费者均已有；铁壁专项有对应回归入口 | 直接配置 enemy、radius=1、每单位+1、maximum_bonus=2；无需再造邻域计数机制 |
| 敌方 AC 压制 | 当前 check aura 只有攻击/豁免；`EquipmentAttackDefenseAdjustment.AddArmorClassBonus` 把负数钳为0 | 扩展 typed hostile AC aura/penalty query，在正式攻击策略独立减AC；阵营、CR、作用线、替换策略显式声明，不能把负数塞进正加值接口 |
| 受命与法令准备 | `BattleAttackActionCoordinator`、正式状态/防御/立即武器攻击链为接点；现有 `consume_on_next_attack_check` 按单次检定删状态 | 根命令增益仿现有 AmbushPlan/command plan，在接受命令时捕获并消费，跟随 pending/preview 克隆；单次检定消费不能满足多段。防御包拦截、命令后追击也须完成正式消费者 |
| 伤害与恐惧 | 正式 `BattleDamageResolver`、`BattleSaveResolver`、`BattleStatusSemanticTable` 已存在 | 普通主动技能声明恐惧和动态 DC，附伤复用 typed origin 和 canonical damage；检查附伤骰暴击策略是否完整 |
| 探索检定 | `scripts/systems/progression/AbilityCheckService.cs`、`EquipmentExplorationModifierResolver.cs`、`scripts/systems/game_runtime/GameRuntimeFacade.Exploration.cs` | 只接已支持 kind，另列目标化/优势/自动成功缺口；显示不可冒充实际对话结果 |
| 用量与展示 | `scripts/systems/game_runtime/GearSetGrantedActionProjection.cs`、现有装备实例用量及 battle writeback；`BattleState.EquipmentUsage` 当前按实例查账 | 两个日用量复用正式读写 owner；按 §5 扩展稳定套装战斗 owner key，availability/commit/preview/HUD 都读同一账本，不只在按钮上隐藏已用次数 |
| 获取 | `scripts/systems/persistence/GameSession.UniqueEquipment.cs`、现有 unique pool / shop / loot | 加十件显式登记和转移测试，保留实例身份 |

新机制采用 strict JSON DTO→plain ImportModel→immutable Definition→ContentSnapshot；新 kind/fact 同时进入 `EquipmentAbilitySupportContract`、closed vocabulary、投影和实际执行/query lane。不能先让内容发布，再让运行时忽略不支持的字段。

拟定生产内容文件共五组：`items/ancient_emperor_set.json`、`gear_sets/ancient_emperor_set.json`、`traits/ancient_emperor_set.json`、`equipment_abilities/ancient_emperor_set.json`、`skills/equipment_ancient_emperor.json`，均位于 `data/configs/json/` 下。本轮没有创建这些文件。

## 8. 实施切片与验收边界

1. **内容与基本条件链**：十件、2/5/8/10 membership、固定属性/已有检定、世界唯一获取；补 CR 与 AC 查询合同。schema 必须拒绝缺失/非法 CR 条件、错误 aura 阵营和不支持的 query 组合。
2. **敕令与王域**：根命令增益、来源清理、动态敌方/友方领域、正式恐惧、附伤和日用量；同时完成命令预览、手动执行、AI、HUD、文本与种子/复制路径。
3. **玉玺三选一**：先验证同一日用量，再接治疗/单包免疫/追击的完整选择与消费；缺一项不能在文案里写“三选一已完成”。
4. **闭环验收与文档同步**：只有通过后才更新当前实现文档及原作者/中央表；探索后续项继续单独列明。

| 验收组 | 必须验证的可观察结果 |
|---|---|
| 内容与装备 | 十 ID、槽位、价格总和；1/2/4/5/7/8/9/10件；破损、重复、错槽、卸装；不同阈值显示与真实结果一致 |
| CR | 小数、相等、略低、较高、无 CR；角色/敌人/召唤物；缺等级；所有条件只在严格小于时通过 |
| AC | 邻敌0/1/2/3、多格单位、尸体、墙后单位；领域边缘进出/传送；normal/touch/flat-footed；−1升级−2而非−3；多来源不叠 |
| 敕令 | 受益排序、自身排除、召唤友军、免疫/豁免；取消、提交失败、命中/未命中/中断；多段同一命令全有+2且只消费一次；触发攻击不能偷走令牌 |
| 王域 | 300 TU边界、移动、死亡、失去十件；恢复五件；较高CR无附伤；每主段附伤且无递归；暴击不额外翻倍；不同套装光环组合 |
| 玉玺 | 三选一共享一次；取消不扣；防御包多类型/多段、零伤/免疫、DOT/反射；追击目标死亡/离开范围、失败不吞准备、一次命令仅一次追击 |
| 用量与存档 | 八件跨锚点仍已使用；换人/仓库/商店/战斗重建/保存读取日用量不刷新；世界日跨界；失败保存回滚；唯一实例不被重铸 |
| Preview / AI | canonical preview与实际结果一致；不推进RNG/usage/准备；AI使用相同合法入口、目标名单与低CR条件，不取得隐藏信息；新增状态纳入mutation guard |
| 生命周期与UI | 多来源只清自己的效果；无残留领域/准备/handler；装备页、战斗悬浮、日志显示真实条件、范围、次数；低收益合法技能不被AI判断封禁 |

C# 实现后先 build，再运行与改动相符的内容/战斗/用量回归；不以 BattleSim 代替回归，也不默认跑全量或数值调优。视觉落地时再通过正式场景查看范围边界、敕令目标高亮和状态倒计时；截图与临时输出遵循仓库外临时目录规则。

本轮验证仅为源码/生产目录核对、设计数值与引用检查；未执行 build、Godot、完整回归、原生视觉或平衡模拟。后续验收须分别报告这些证据。
