# 暗影刺客套装当前实现

> 当前实现文档，2026-10-18。套装 ID：`shadow_assassin_set`。完整展示名：**无声之刃·第二十七次寂静**。

暗影刺客是十件世界唯一传奇套装。生产内容位于：

- `data/configs/json/items/shadow_assassin_set.json`
- `data/configs/json/traits/shadow_assassin_set.json`
- `data/configs/json/gear_sets/shadow_assassin_set.json`
- `data/configs/json/equipment_abilities/shadow_assassin_set.json`
- `data/configs/json/skills/equipment_shadow_assassin.json`

## 十件成员

| 物品 ID | 槽位 | 基础价格 | 固定收益与单件能力 |
|---|---|---:|---|
| `armor_shadow_assassin_head` | head | 16000 | 护甲AC+1，敏捷AC上限6；隐匿+3，局部暗光/黑暗中本件改为+5 |
| `armor_shadow_assassin_body` | body | 28000 | 护甲AC+3、闪避AC+2，敏捷AC上限6；每条合格主动近战命令的隐匿/隐形首击1D6负能量 |
| `armor_shadow_assassin_hands` | hands | 12000 | 护甲AC+1、巧手+3；真实背面近战攻击检定+2 |
| `armor_shadow_assassin_feet` | feet | 12000 | 护甲AC+1、移动容量+2；自愿逐格移动免借机攻击 |
| `acc_shadow_assassin_cloak_2` | cloak | 11000 | 隐匿+3、巧手+2；授予藏锋 |
| `acc_shadow_assassin_necklace_2` | necklace | 9000 | 敏捷+1、最大MP+10；每日一次寂静领域 |
| `acc_shadow_assassin_ring_1_2` | ring_1 | 7000 | 巧手+2、最大MP+5；每日三次寂静行凶 |
| `acc_shadow_assassin_ring_2_2` | ring_2 | 7000 | 隐匿+2、最大MP+5；每日一次存在稀释 |
| `acc_shadow_assassin_trinket_2` | special_trinket | 8000 | 巧手+3、隐匿+2；毒针/钢丝/烟雾弹每日共享一次 |
| `acc_shadow_assassin_badge_2` | badge | 6000 | 威吓+2、隐匿+2；套装使用量锚点 |

十件基础总价固定为 **116000**。每件均带 `world_unique_equipment` 与 `shadow_assassin_set` 标签，只有一个固定装备能力 trait，不生成随机词条。

单件隐匿使用 `shadow_stealth_bonus` 替换组取最高值；两件套的 `shadow_set_stealth_bonus` 是独立来源。巧手加值没有替换组，不同单件相加。面罩的暗处+5只读取单位占地的局部 `Dim/Dark` 光照标签 `local_dim_or_dark`，全局夜晚不会直接替代局部光照判断。

## 套装阈值

| 件数 | 效果 |
|---:|---|
| 2 | **夜刃誓约**：敏捷+2；独立套装隐匿+2 |
| 3 | **掠影步**：1 AP、4格曼哈顿距离内可观察地面闪现、60 TU冷却，每次正常行动一次 |
| 6 | **无声处刑**：每次正常行动一次，隐匿、隐形或真实背面近战命中追加成长负能量伤害 |
| 9 | **收刀入影**：0 AP、120 TU冷却，获得60 TU魔法隐形 |
| 10 | **第二十七次寂静**：1 AP、每战一次、240 TU形态；启动影遁60 TU，强化背刺，掠影步变为0 AP；普通移动可穿过单位但不能停在占用格；本行动首次背刺造成实际HP损失并完成根命令后再次影遁60 TU |

皮甲、六件和十件背刺使用同一替换组 `shadow_hidden_opener_die`，优先级分别为100、200、300，只结算最高档完整伤害包：

- 皮甲：每条合格主动近战命令至多一次1D6负能量，只接受隐匿或魔法隐形资格。
- 六件：人物总等级1–4/5–10/11–16/17以上分别为2D6/3D6/4D6/5D6，并加一次非负敏捷调整值；真实背面也合格。
- 十件形态：对应3D6/4D6/5D6/6D6，并加两倍非负敏捷调整值；造成实际HP损失后请求根命令结束影遁。

三档均使用显式 `negative_energy` 类型和标签，不继承武器物理类型；允许徒手近战。装备触发技能、法术、反击和装备附加攻击不领取本包。皮甲按每条合格主动近战命令分别取得一次机会；六件与十件共享更严格的行动额度，只在正式 accepted 正常行动之间刷新，不按命令、命中段、目标或多击重复领取。

## 主动技能

| 技能 ID | 正式规则 |
|---|---|
| `equipment_shadow_hide` | 1 AP；合格环境中尝试藏锋120 TU，每正常行动一次 |
| `gear_set_shadow_step` | 1 AP，4格曼哈顿距离内完整占地可观察的地面Blink，60 TU冷却；十件形态中0 AP |
| `gear_set_shadow_veil` | 0 AP，120 TU冷却，魔法隐形60 TU；已有 `shadow_veil` 时不可重复提交 |
| `gear_set_shadow_assassin_form` | 1 AP，每战一次；来源绑定的 `shadow_assassin_form` 持续240 TU，启动影遁60 TU；形态期间普通移动可穿过单位但不能停在占用格 |
| `equipment_shadow_silence_field` | 1 AP，每世界日一次；自身1格随身消音领域180 TU |
| `equipment_shadow_silent_step` | 1 AP，每世界日三次；只压制自身声音，到下一次正常行动结束 |
| `equipment_shadow_presence_veil` | 1 AP，每世界日一次；6格内针对自身的感知-3，持续180 TU |
| `equipment_shadow_poison_needle` | 1 AP，4格敏捷远程攻击；命中2D6毒素，体质豁免只决定180 TU `poisoned` |
| `equipment_shadow_garrote` | 2 AP，1格敏捷近战攻击；仅未察觉且HP严格低于20%的目标可提交，命中后走普通致死保护链 |
| `equipment_shadow_smoke_bomb` | 1 AP，4格地面；半径3格浓烟60 TU |

毒针与钢丝的攻击检定通过通用 `attack_roll_bonus` 动作读取 `agility_modifier`，基础攻击公式仍由正式命中解析器计算。钢丝的严格生命比例和未察觉条件由 typed stealth profile 在合法性阶段读取；它使用 `attack_hit` 门控的无第二豁免处决，并以普通致死优先级进入现有免死链。

毒针、钢丝和烟雾弹的三个 grant 均为 `per_world_day`、上限1，并共享 `shadow_assassin_toolbox_daily`。`EquipmentAbilityUsageRuntime` 以真实暗影之匣实例和该组ID记账，因此任一入口提交后另两个入口在同日不可用；换主人、存放或商店转移不会重置日账本。

上述十个主动技能均由对应单件或套装阈值 binding 的 `granted_actions` 投影到正式技能栏。反隐形所需的通用搜索不是本套授予技能；战斗命令栏提供1 AP“搜索”按钮，并走 `BattleCommandKind.Search` 的正式预览与提交路径。

## 隐匿、声音与移动所有权

`BattleConcealmentService` 持有 hidden、invisible、观察关系、声音线索、搜索定位和浓烟。装备内容通过 `stealth_profiles` 声明操作、期限、半径、效果组及行动额度：

- 普通藏锋只在暗光、黑暗、浓烟或对全部敌方观察者完全遮挡时尝试检定。
- `shadow_veil` 是九件主动、十件启动和十件背刺后置共用的隐形效果组，刷新到当前TU+60，不叠加时长。
- 攻击与进攻性施法在提交后冻结背刺资格并揭示；后置影遁等待根命令及既有反应完成。
- 寂静领域、寂静行凶、存在稀释和烟雾均由 typed profile 触发，不从技能名称或描述猜测效果。
- 掠影步通过 `require_observed_landing` 追加完整占地可观察与曼哈顿4格门禁，再复用正式Blink合法落点校验；它本身是闪现。软靴的借机免疫和形态期间普通移动穿单位由通用移动查询读取。

## 玩家信息、预览与AI

HUD与棋盘只读取当前玩家观察投影。友方悬停和焦点状态显示自己的“隐匿”“隐形”“被定位”及剩余TU；被我方定位的隐形敌人显示“被定位（隐形）”和我方定位剩余TU，不公开其隐形来源的真实期限，也不通过观察者姓名泄露未知单位。未知敌人不进入可锁定棋盘单位投影。

战斗面板近期日志与 `RuntimeLogDock` 共同消费 `BattleObservedLogProjection`：只要一行格式化日志包含当前未知单位的展示名或单位ID，就隐藏整行；显示计数按过滤后的行数计算。观察关系改变时日志面板重建可见序列，避免旧行重新出现时乱序或重复。canonical `BattleState.log_entries` 保留完整原始记录，供诊断读取，观察投影不回写或删除原日志。

藏锋与影遁即使没有普通 `effect_defs`，canonical preview仍投影当前已知观察者下的隐匿/隐形成功概率与持续TU；AI把同一概率折算为一次状态收益，不因技能没有伤害或状态effect而丢弃候选。背刺的预计附伤先沿canonical expected分支和共享行动额度计算，AI只叠加相对无背刺基线的HP伤害增量。

十件背刺后置影遁的预览概率表示“本命令获得背刺包且该包本身造成实际HP损失”的估算。它使用平均伤害、正式命中概率、护盾、临时生命与抗性/免疫的expected分支：完全护盾或免疫时为0；多击、多目标和随机链在同一命令中共享一次完成机会；后续不属于该背刺包的直接伤害不能把概率补回。该数值进入命令预览、HUD代理和AI状态收益，只是决策估算，不承诺正式执行时的实际掷骰结果。

## 世界唯一获取与保存

`GameSession.UniqueEquipment` 显式注册 `shadow_assassin_set`。创建新世界时，正式世界唯一池为十件成员各铸造一个传奇、200耐久的稳定实例；实例先留在共享reserve，再由既有商店或掉落流程转移。转移保留 `instance_id`，不会向背包直接补发或重铸。

旧存档缺少世界唯一池字段时保持缺失，不自动补发本套。已有池与其中实例按原保存数据继续转移。装备日用量绑定真实实例；十件形态的每战次数绑定套装的真实徽章锚点。

## 资源引用与回归

十件物品首版复用 `item.storm_walker.head/body/hands/feet/cloak/necklace/ring_1/ring_2/trinket/badge`。技能复用现有目录图标：`warrior_shadow_hide_stance`、`weapon_axe_lunareclipse_eclipse_shadowstep`、`mage_blur`、`warrior_hundred_shadow_final_dance`、`mage_silence_orb`、`warrior_shadow_rope_step`、`mage_generated_force_needle`、`warrior_shadow_chain` 和 `mage_grave_mist`；没有新增媒体文件。

维护本套内容与运行时合同的最小相关读集如下；列入读集只表示它覆盖对应 owner，不自动表示当前工作树已通过：

- `tests/runtime/validation/run_equipment_json_optional_defaults_regression.cs`：装备能力可选字段默认值与严格导入边界。
- `tests/equipment/run_shadow_assassin_acquisition_regression.cs`：批准的十个ID、槽位、价格116000、阈值、技能和能力投影，以及新档铸造、同实例商店转移、重复返回拒绝和旧档不补发。
- `tests/equipment/run_shadow_assassin_runtime_integration_regression.cs`：从生产快照装备真实十件，覆盖2/3/6/9/10阈值来源、掠影步落点与60 TU冷却、影遁重复阻挡、形态每战一次/240 TU和0 AP影步、暗影之匣共享日额度、毒针伤害与中毒，以及钢丝未命中不处决/命中普通致死。
- `tests/equipment/run_shadow_assassin_toolbox_persistence_regression.cs`：真实战斗写回存档、同日还原继续耗尽，以及跨世界日恢复共享工具额度。
- `tests/battle_runtime/runtime/run_equipment_ambush_regression.cs`：皮甲、六件、十件的资格、替换组、每命令/每正常行动额度与后置影遁。
- `tests/battle_runtime/runtime/run_equipment_unit_transit_regression.cs`：普通移动穿单位、终点占用、路径中断及相关邻接约束。
- `tests/battle_runtime/runtime/run_battle_concealment_regression.cs`：隐匿、隐形、搜索、驱散、声音与观察投影。
- `tests/battle_runtime/runtime/run_equipment_ability_fact_contract_regression.cs`：装备能力触发、事实与条件的生产合同。
- `tests/battle_runtime/presentation/run_battle_observed_log_regression.cs`：未知单位日志整行抑制、两个UI入口、可见计数、观察变化后的有序重建及raw日志保留。
- `tests/battle_runtime/presentation/run_battle_hud_typed_projection_regression.cs`：HUD typed状态与preview字段投影。
- `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs`：AI预览、评分不改写正式战斗状态。

### 2026-10-18 已执行证据

本轮按对应修改完成构建与相关验证：最新一次 `dotnet build magic.csproj` 结果为退出码0、0警告、0错误；以下 focused runner 均以进程退出码0结束，打印 `PASS`，且 lifecycle shutdown report 为0 failures。较早完成且未受后续HUD/预览补充影响的邻接项沿用对应修改后的执行结果；受影响的 integration、ambush、观察日志、状态owner、AI与HUD等路径已在对应修改后重跑。

- `run_equipment_json_optional_defaults_regression.cs`
- `run_shadow_assassin_acquisition_regression.cs`
- `run_shadow_assassin_runtime_integration_regression.cs`
- `run_shadow_assassin_toolbox_persistence_regression.cs`
- `run_battle_concealment_regression.cs`
- `run_equipment_ability_fact_contract_regression.cs`
- `run_equipment_ambush_regression.cs`
- `run_equipment_unit_transit_regression.cs`

以上八个核心 headless runner 均已通过。本轮还执行并通过以下八项邻接回归：

- `tests/equipment/run_gear_set_evaluation_regression.cs`
- `tests/progression/core/run_ability_check_service_regression.cs`
- `tests/battle_runtime/runtime/run_battle_facing_regression.cs`
- `tests/battle_runtime/terrain/run_battle_local_illumination_regression.cs`
- `tests/battle_runtime/runtime/run_battle_execute_effect_regression.cs`
- `tests/battle_runtime/runtime/run_battle_counterattack_action_contract_regression.cs`
- `tests/battle_runtime/runtime/run_equipment_direct_effect_bonus_dice_regression.cs`
- `tests/battle_runtime/ai/run_battle_ai_mutation_guard_regression.cs`；其中日志中的 `ERROR` 是故意验证mutation guard的负例，runner本身以0 failures正常退出。

状态codec/owner与新增玩家信息入口的四项回归也已通过：

- `tests/battle_runtime/state_schema/run_battle_unit_state_schema_contract_regression.cs`
- `tests/battle_runtime/state_schema/run_battle_unit_state_owner_api_regression.cs`
- `tests/battle_runtime/presentation/run_battle_observed_log_regression.cs`
- `tests/battle_runtime/presentation/run_battle_hud_typed_projection_regression.cs`

按当前程序集重新导出两个内容schema域后，`tests/runtime/validation/run_content_json_schema_export_regression.cs` 的全域schema校验也以退出码0、`PASS` 和0 lifecycle failures结束。至此本轮共有 **21个不重复的 headless runner** 通过。

最终原生捕获在 Vulkan、NVIDIA GeForce RTX 5090 D v2 上以退出码0和0 lifecycle failures完成，6张画面均为3840×2160并已逐张人工检查：友方隐形半透明且未知敌人不显示；近身定位后的敌人以半透明轮廓出现；浓烟显示清晰灰色格边界；揭示后敌人恢复实色；正式 `BattleMapPanel` 目标悬停显示“被定位（隐形）”且1 AP搜索按钮布局可见；友方悬停显示“隐形：剩余60 TU”和被定位状态，HP 100/100、AP 3/3正常。捕获fixture没有连接 `_runtime_proxy`，因此搜索按钮在该原生场景中为disabled；这组证据只验收按钮布局、文字与观察显示，搜索的实际提交和1 AP消费由headless回归证明，不声称已完成原生点击搜索验收。

完整玩家实战流程、数值 BattleSim 与大规模随机链性能尚未验证；以上 focused runner、内容加载和原生捕获均不能替代这些证据。截图与日志属于临时验收产物，按仓库规则在检查后清理，不作为可链接交付物保留。
