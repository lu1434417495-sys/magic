# 界外遗步·无门之径：虚空行者十件套

> 状态：`Current / Implemented in working tree`
>
> 更新日期：2026-10-22
>
> 本文记录当前生产内容与 typed runtime 合同。内容加载、正式命令、专项回归、原生 HUD 和自然流程的验证范围分别记录于文末。

## 定位与投放

`void_walker_set` 是面向 12–20 级的世界唯一传奇十件套，主适配机动施法法师，盗贼可单独使用提供闪避、隐匿、攻击与位移的部件。套装没有职业硬门槛。

- 主角最高单职业达到 rank 12 后，商店和战利品入口才允许转移本套成员；队友等级、人物总等级和多职业 rank 之和不满足门槛。
- 设计投放节奏为 rank 12 开始出现，单件覆盖 12–16，5/7 件核心成型窗口为 15–18，10 件完整成型窗口为 18–20。当前唯一池只表达统一 rank 12 解锁，不为每个成员另设 rank。
- 当前生产职业配置仍停在 rank 5，因此 12–20 自然取得与后期平衡尚未形成可玩验收入口。这是职业内容缺口，不改变职业设计上限 20 或本套的 rank 12 门槛。
- `GameSession.UniqueEquipment` 只在新世界创建唯一池时登记本套十件物理实例。既有存档不自动补入缺失成员，也没有旧 ID 别名、迁移或普通掉落复制路径。

生产内容入口：

- `data/configs/json/items/void_walker_set.json`
- `data/configs/json/gear_sets/void_walker_set.json`
- `data/configs/json/traits/void_walker_set.json`
- `data/configs/json/equipment_abilities/void_walker_set.json`
- `data/configs/json/skills/equipment_void_walker.json`

## 十件成员

| item_id | 槽位 | 固定收益 | 主动／触发能力 | 买价 |
|---|---|---|---|---:|
| `armor_void_walker_head` | head | 护甲 AC +1、意志 +2、奥秘 +3 | — | 14,000 |
| `armor_void_walker_body` | body | 护甲 AC +2、HP +30、MP +35 | 吞法封印、虚空释能 | 25,000 |
| `armor_void_walker_hands` | hands | 护甲 AC +1、正常法术攻击 +1 | 扭曲之触，每日 3 次 | 11,000 |
| `armor_void_walker_feet` | feet | 护甲 AC +1、隐匿 +2 | 虚空步，每战 2 次 | 11,000 |
| `acc_void_walker_cloak` | cloak | 闪避 +2、隐匿 +3 | 无形帷幕，每日 1 次 | 12,000 |
| `acc_void_walker_necklace` | necklace | 感知 +3、奥秘 +2 | 虚空凝视，每日 1 次 | 10,000 |
| `acc_void_walker_ring_1` | ring_1 | 所有正式攻击 +1 | 虚空吞噬，每日 1 次 | 8,000 |
| `acc_void_walker_ring_2` | ring_2 | 意志 +2 | 虚无之触，每日 1 次 | 8,000 |
| `acc_void_walker_trinket` | special_trinket | MP +30 | 虚空黑洞，每日 1 次；套装 usage anchor | 10,000 |
| `acc_void_walker_badge` | badge | HP +20、奥秘 +1、隐匿 +1 | 界路回声 | 9,000 |

总买价 118,000、基础卖价 59,000。十件无随机词条，成员归属由 `GearSetDefinition.MemberItemIds` 明确声明，不从 tag 推断。

## 3/5/7/10 奖励

### 3 件：现实锚定

`gear_set.void_walker.3.reality_anchor` 同时提供力场伤害减半、敌方强制传送／放逐免疫，以及正常主动法术动态豁免 DC +2。力场减半走 trait damage resistance；位移免疫走 `forced_teleport_immunity` spatial profile，只拒绝敌方强制传送与放逐，不阻止自愿、友方接受式传送或普通推拉。DC 加成只进入正式正常主动法术查询，不把装备主动能力改成职业法术。

### 5 件：虚空闪步

`gear_set.void_walker.5.void_evasion` 每战最多两次，在可观察敌方正常主动根命令即将对持有者进行主直接攻击检定前运行。套装授予 0 AP 的“自动闪步”入口，持有者只能在自己的正常行动中切换开关；关闭时不搜索落点或消耗次数。候选落点使用正式足迹、占格、视线、屏障与传送权限查询。

落点只有满足以下任一条件才构成可消费的改善：

1. 令原攻击因射程或作用线失效；
2. 减少持有者周围已知相邻敌人数。

在满足上述条件后，才以远离攻击者、移动距离更短、Y、X 作为稳定排序。单纯更远不能触发。没有合法改善或正式位移未提交时不扣次数；实际位移提交后再结算落点反应并复核原攻击，不重选目标，也不退还攻击者已支付的成本。

detached 预览沿用相同的候选、落点和次数规则；若落点还有地形或入域接触反应，预览会注明后续结果的不确定性，并不预先兑现尚未确定的传送完成增益。正式执行继续完整结算接触与反应链。

### 7 件：界缝行者

`gear_set.void_walker.7.phase_walker` 同时提供：

- 正常主动法术 MP 消耗降低 20%；
- 成功完成自愿传送后取得 60 TU 相位，冷却 120 TU；
- 相位期间可穿过单位，并可越过至多一条显式声明允许相位的临时墙边，提交终点仍须合法；
- 相位期间，正式 damage nature 为非魔法、damage tag 为 `physical_slash / physical_pierce / physical_blunt`、origin 为 `main_direct_effect` 的伤害段减半。

普通基础武器内容和普通徒手投影显式产生 `nonmagical`；自然武器及其他尚未显式声明 damage nature 的武器保持 Unknown，不触发这项防护。运行时不从稀有度、名称或伤害类型反推魔法性质。

成功传送事实必须携带 typed 原因、原格、提交落点和位移 ID，并在落点反应结束后确认来源仍有效且单位仍位于提交落点。敌方放逐、推拉、交换、生成、复活和读档还原不触发。

### 10 件：虚空化身

`gear_set.void_walker.10.void_incarnation` 为每次成功自愿传送准备一次 60 TU 的正常伤害法术强化：下一次合格法术伤害 +30%，使用后消费；纯增益或其他无直接法术伤害的正常法术不会浪费强化。再次传送只刷新同一份状态，不叠加层数。

套装另授予每日一次的 `equipment_void_walker_void_incarnation`：2 AP，持续 300 TU。形态复用七件相位权限组，合格非魔法物理主直接伤害从减半升级为免疫，并在 12 格正常观察路径内识破隐形／隐匿。激活后 TU+120、+240 各进行一次意志 DC15；失败施加正式 `madness` 60 TU。`equipment_void_walker_end_void_incarnation` 以 1 AP 提前结束形态，不返还次数，也不移除已经施加的疯狂。

形态内 `equipment_void_walker_void_touch` 从 4D10、DC20、封锁 60 TU 升级为 6D10、DC22、封锁 120 TU，共用虚无之戒每日一次额度。

## 单件运行时合同

### 吞法封印与虚空释能

长袍的 `spell_absorption_profiles` 绑定准备与释放技能。准备消耗 1 AP 与每日一次额度，持续 120 TU；只处理敌方、单目标指向自身、正常主动法术的首个合格主直接伤害包。吸收点位于豁免、抗性与固定减伤之后、护盾／临时生命／HP 提交之前，父包合计最多吸收 60；0 伤害不消费准备。

实际吸收值成为来源绑定能量，持续 120 TU。虚空释能消耗全部能量，对 4 格内可见敌方造成同值 `force`，敏捷 DC20 成功减半。准备与能量在卸装、损坏、倒下、离场或战斗结束时清除；释放只消费能量，不再次消费每日次数。

### 扭曲之触、虚空凝视与无形帷幕

- 扭曲之触：1 AP、1 格、4D8 `force`，体质 DC20 半伤；失败且存活时复用正式 `knockback` 推离至多 2 格。
- 虚空凝视：2 AP、4 格、6D6 `force`，意志 DC20 半伤；失败且存活时获得 `frightened` 120 TU。
- 无形帷幕：1 AP，自身获得 120 TU 魔法隐形，复用正式发现与攻击破隐规则。

### 虚空吞噬

虚空吞噬以目标当前有效最大 MP 是否大于 0 冻结分支，共用一次 4D8 与一次体质 DC20。

- 有 MP 上限：成功豁免将骰值减半；目标扣除 `min(有效骰值, 目标当前 MP)`，施法者再恢复 `min(目标实际扣除量, 施法者当前 MP 空余量)`。施法者满 MP 时目标仍正常扣除，目标空蓝也不切换分支。
- 无 MP 上限：同骰值造成 `negative_energy`，成功豁免减半；施法者恢复实际 HP 损失的 50%，向下取整且最多 18。

资源分支由 damage effect 的 typed `resource_siphon` 承载，预览与正式提交共用分支规则。命令级防守预览从低、高两个脱离态情景的伤害事件汇总实际扣除和恢复，分别受目标当前 MP 和施法者空余容量限制。只有魔力转移时，摘要显示魔力流失和恢复范围。

### 虚无之触

技能在提交前通过三个正式 cast variant 选择 `attack / spell / move`。一次伤害豁免同时决定半伤与 `command_seal` 是否应用，不重复掷骰。同一目标只保留一种本效果类别锁，新应用替换类别并保留更晚到期；已有读条、独立反应、召唤物与持续领域不追溯取消。

### 虚空黑洞

虚空黑洞冻结 6 格内指定中心和半径 2 的敌方名单。每个目标受到 6D8 `force`，敏捷 DC20 半伤；失败且存活时，`pull_toward_coord` 按正式占格与边规则向冻结中心拉近至多 2 格。目标按稳定 unit ID 处理，拉近不重新收集伤害名单。

### 界路回声

徽章在成功自愿传送的落点反应全部完成后，给自身与落点 2 格内可见存活友方应用 60 TU 力场伤害减半，冷却 120 TU。祝福是来源绑定的定时授予，不是持续随身光环；同类减半不重复折半。

## 状态、保存与清理

- 日次数由物理装备实例或套装 usage anchor 的现有账本持久化。五件反应次数、相位、形态、传送完成去重、短时强化和 120 TU 冷却属于 battle-local typed state。
- 套装锚为 `acc_void_walker_trinket`。五件反应次数与七件相位冷却按佩戴者和套装保存，换锚、卸装再穿不刷新；靴子的每战次数和徽章冷却由 `BattleState` 的物理实例账本保存，转交给另一佩戴者也不刷新。徽章使用 binding/profile 组成的独立 usage ID，分离预览只更新账本副本。
- source loss 清除准备、能量、相位、形态、界路回声和待消费法术强化；已经施加到敌方的类别锁和疯狂按自身生命周期继续。
- preview、AI、clone、runtime transfer 与 mutation-exact snapshot 必须保留位移 ID、权限额度、用量、冷却、选中类别、吸收能量和待消费法术强化，不能在预览时消费或刷新。

## 当前验证边界

新增内容入口 `tests/equipment/run_void_walker_content_regression.cs` 覆盖十成员、总价、无随机词条、3/5/7/10 数值、12 个技能、typed spatial profiles、新世界登记与 rank 12 获取门槛。新增命令整合入口 `tests/battle_runtime/runtime/run_void_walker_runtime_regression.cs` 使用真实生产快照、完整套装投影和正式命令，覆盖吞法准备／蓄能／释放、虚无之触三变体共享日用量与化身升级、黑洞稳定多目标拉近，以及来源移除清理；底层伤害、位移、预览／AI 与生命周期仍由各通用专项回归负责。

2026-10-22 已按修改范围串行完成以下验证，最终运行均正常退出，退出码为 0：

| 范围 | 已执行证据 |
|---|---|
| 构建 | `dotnet build magic.csproj --no-restore -v:q -clp:ErrorsOnly`：0 警告、0 错误；生成合同检查随构建通过。 |
| 新增 5 项专项 | `run_void_walker_content_regression`、`run_void_walker_damage_regression`、`run_void_walker_runtime_regression`、`run_equipment_spatial_runtime_regression`、`run_void_walker_hud_regression` 均 PASS。 |
| 内容与状态 4 项 | `run_content_json_schema_export_regression`、`run_skill_canonical_json_schema_regression`、`run_item_validator_diagnostic_golden_regression`、`run_battle_unit_state_schema_contract_regression` 均 PASS。 |
| 伤害与预览 4 项 | `run_battle_damage_resolver_preview_contract_regression`、`run_battle_damage_preview_range_contract_regression`、`run_equipment_ability_preview_integrity_regression`、`run_equipment_damage_recovery_regression` 均 PASS。 |
| AI 与移动 3 项 | `run_battle_ai_equipment_granted_skill_regression`、`run_battle_ai_mutation_guard_regression`、`run_movement_query_typed_result_regression` 均 PASS。AI mutation guard 中故意制造修改产生的诊断属于预期负例。 |
| 武器投影 3 项 | `run_character_management_weapon_projection_regression`、`run_battle_unit_factory_weapon_projection_regression`、`run_enemy_template_attribute_projection_regression` 均 PASS。 |
| 原生 HUD | Godot 4.6.2 / Vulkan、1920×1080 的正式 `BattleMapPanel` 检查 PASS，已查看实际截图：自动闪步 1/2、形态 300 TU 与穿墙额度、强化 60 TU / +30%、吞法储能 18 / 120 TU、界路回声及技能悬浮说明。长说明使用现有滚动区域。 |

运行时回归明确验证了正式吞法日志、18 点储能、护盾前吸收、释能伤害与日次数；正式命令前的预览不修改真实准备、能量、生命、法力和位置。空间专项还验证徽章同实例转交前后 119/120 TU 冷却边界，以及分离预览不改真实实例账本。过程中修复了攻击结算缺失事件批次、空间状态数组无法导出、技能变体目标模式和技能说明缺失等问题。

本次未执行完整例行套件、BattleSim、12–20 自然成长与获取流程、长期平衡、完整战斗动画或 4K 验收。新世界登记和 rank 12 门槛有聚焦证据，但当前职业 rank 5 配置仍阻止自然达到门槛；普通成长内容未在本次扩展。临时截图与日志已在检查后清理，不作为仓库资产保留。
