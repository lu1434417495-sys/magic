# 水下环境与水域战斗规则设计

> 状态：`Proposal / Design only`。本文定义后续实现合同；当前工作树只有水域移动标签、`underwater`／`water_pressure` facts 查询，以及深渊凝视套装的临时水下呼吸和水压适应来源。缺氧、压强伤害、水下攻击／施法、HUD 与 AI consumer 尚未实现。
>
> 更新日期：2026-10-24

## 1. 目标与现状边界

本设计把岸边入水、水面移动、主动下潜、全水下场景、深度压强和离水恢复接到同一套 typed owner。它必须同时服务玩家命令、canonical preview、正式执行、AI、HUD、保存与 battle clone，不能靠技能、装备或敌人 ID 分支。

当前可复用事实如下：

- `BattleTerrainRules` 已区分 `water`、`shallow_water`、`flowing_water`、`deep_water`。`water_walk` 在水域按普通成本移动；`swim`／`amphibious` 可进入 `deep_water`；`wade` 只改善浅水与流水成本。
- `BattleEdgeFeatureState.climbable` 与 `BattleGridService` 已支持 `climb` 越过明确作者化的可攀边，并支付目标地形正常移动成本。
- `BattleEnvironmentSnapshot` 可冻结 `underwater`、`water_pressure` 等全局环境 tag；`BattleAquaticEnvironmentRules` 目前只投影是否水下、是否有压强、是否可呼吸、是否适应压强，没有玩法后果 consumer。
- `AbilityCheckService` 已提供正式 d20 能力检定；水域主动挣扎使用 `Athletics`，不另造隐藏属性检定。
- `WorldTimeSystem` 每日固定 15 个 `world_step`。战斗使用 TU，二者目前没有逐秒换算。本提案保留现有时间单位；世界日常修炼通过跨日入口 `CharacterManagementModule.ApplyDailyPracticeGrowthTyped(daysElapsed)` 推进，不把冥想 MP 成长改为职业升级奖励。
- 观察由 `BattleObservationRules` 基于目标、作用线、烟雾、光照和局部观察能力查询。水下环境不得扩展成全地图 FOV、探图或跨墙共享。

水深不能由 `BattleCellState.current_height` 推导。该高度表示战术地表与边缘落差，低地不等于深水；压强也不能由 `deep_water` 名称隐式产生。

## 2. 两层水域模型

### 2.1 地格水域资料

在地形／遭遇 authoring 投影后，为每格提供不可变 `BattleAquaticCellProfile`：

```text
water_column: none | wading | deep
can_surface: bool
can_submerge: bool
pressure_band: none | deep | abyssal
turbidity_band: clear | murky | opaque
current_strength: none | mild | strong
```

- 现有 `water`、`shallow_water`、`flowing_water` 默认投影为 `wading`，单位仍在可呼吸的水面层，不触发气息或压强。
- 现有 `deep_water` 默认投影为 `deep + can_surface=true`。它表示二维战场上的水面格，不自动表示单位已经潜水。
- 全水下遭遇可由 terrain profile 把全部合法格投影为 `deep + can_surface=false`，并保留 `underwater` 全局 tag 作为场景摘要。
- `pressure_band` 必须显式作者化。现有 `water_pressure` 全局 tag 在第一阶段严格映射为 `deep`；后续内容可按格覆盖为 `abyssal`。普通 `deep_water` 不自动带压强。
- `turbidity_band` 只影响目标级观察和攻击，不裁剪或揭示地图。

该 profile 进入 `BattleCellState` 的 typed 子状态和 strict codec；terrain generator、固定地图与 battle-start context 最终都投影同一种 profile。全局 tag 只提供默认值，不能在 runtime 逐处猜测地形。

### 2.2 单位浸没状态

每个单位由 `BattleAquaticExposureState` 拥有当前状态：

```text
immersion: dry | wading | surface | submerged
remaining_breath_tu: int
maximum_breath_tu: int
last_evaluated_tu: int
next_suffocation_tick_tu: int
failed_suffocation_pulses: int
next_pressure_tick_tu: int
source_cell: Vector2I
```

`immersion` 是单位状态，不塞进 movement tag：

- `dry`：占用格均非水域。
- `wading`：占用格只含 `wading` 水柱；可正常呼吸。
- `surface`：位于 `deep` 水柱的水面层；可正常呼吸。
- `submerged`：位于 `deep` 水柱的水下层；需要水下呼吸或消耗气息，并接受压强与浑浊规则。

多格单位只有在全部占用格可容纳目标浸没层时才能进入。二维棋盘不增加可同时占用同一坐标的垂直槽位：水面与水下仍共用现有 occupancy，避免把本轮扩成 3D 网格。

## 3. 入水、下潜、上浮与离水

所有转移先由纯规则 `BattleAquaticTransitionRules.TryPlan(...)` 生成计划，再由 preview、正式移动和 AI 复用。

1. 陆地进入浅水：沿现有地形移动，结果为 `wading`。
2. 陆地进入深水表面：`swim`、`amphibious` 或 `water_walk` 可主动进入；结果为 `surface`。无这些能力的单位不能把普通 Move 路径主动规划进深水，但击退、坠落、生成等强制路径可把它放到水面并标为 `surface`。
3. 水面下潜：只在全部占用格 `can_submerge=true` 时提供 `Dive` 命令。**提案值：1 AP，不额外支付移动容量**；成功后原地切换为 `submerged`。
4. 水下上浮：只在全部占用格 `can_surface=true` 时提供 `Surface` 命令。**提案值：1 AP**；成功后切回 `surface`。失能、束缚或明确禁止位移时沿现有动作门禁拒绝。
5. 离水上岸：仍走正常相邻移动和 edge 检查。岸高差不超过现有普通阈值时直接离水；明确 `climbable` 的高岸允许具有 `climb` 的单位按正常目标地形成本越过。

`Dive`／`Surface` 是通用 typed battle command，不由具体套装授予。preview 必须展示 AP、浸没变化、开始或停止耗气、即将进入的压强等级；拒绝时不支付 AP。

## 4. 能力标签的唯一语义

| 能力 | 正式语义 | 明确不包含 |
|---|---|---|
| `swim` | 可主动进入深水表面；水面与水下使用游泳移动成本；作为稳定水下攻击姿态来源 | 不提供水下呼吸，不抵抗压强，不允许走在水面上 |
| `water_walk` | 仅在 `surface` 层把水域移动成本降为普通 1；普通移动不会自动下潜 | 不提供游泳、呼吸或压强适应；被强制下潜后不继续生效 |
| `amphibious` | 等价于 `swim` 的移动能力，并持续提供水下呼吸 | 不自动获得压强适应，不忽略浑浊与墙体 |
| `water_pressure_adapted` | 免除 `deep`／`abyssal` 压强脉冲 | 不提供呼吸、游泳、水面步行或攻击稳定性 |
| `climb` | 允许越过明确 `climbable` 的岸边／墙边，仍付正常移动成本 | 不允许在水中推进，不延长气息，不抵抗水流或压强 |
| 临时水下呼吸 | 在来源有效期内停止耗气与窒息脉冲 | 不补满气息，不提供 `swim`、`amphibious` 或压强适应 |

当前深渊凝视足部保留 `water_walk`、`climb`、`water_pressure_adapted`；徽章保留 `swim`；十件仪式只提供临时水下呼吸。各能力不互相替代。

## 5. 移动与水流

以下均为**提案值**，实现前可独立调参：

| 环境／能力 | 每格移动成本 |
|---|---:|
| 浅水／流水，沿现有 `wade`／`swim`／`amphibious` 规则 | 保持当前 1／2／3 |
| 深水表面，`water_walk` | 1 |
| 深水表面或水下，`swim`／`amphibious` | 2 |
| 被迫落水且无游泳能力 | 普通 Move 不可规划；使用下述挣扎命令 |

无游泳能力的落水单位获得 `Struggle Swim`：**提案值：1 AP，Athletics DC 12**。成功可向合法相邻水面格移动一格或原地上浮；失败不移动，AP 已支付。`strong` 水流把 DC 提高到 15，并在失败后由同一 forced-move owner 尝试顺流移动一格。水流方向必须是 authored typed vector，不能由地图坐标或表现动画猜测。

普通 Move、冲锋、技能位移、AI path 与 preview 都从 `BattleAquaticMovementRules` 取得同一入格合法性和成本。水下规则不能只接玩家普通移动。

## 6. 气息与窒息

### 6.1 气息容量

气息只在进入 `submerged` 时初始化；同一次连续水下暴露不会反复初始化。

**提案公式：**

```text
maximum_breath_tu = max(60, 120 + 30 * constitution_modifier)
```

剩余气息随没有水下呼吸能力的 submerged 时间按 1:1 TU 扣减。wading 与 surface 可呼吸，不扣气息。timeline 一次跨越多个检查点时按实际区间切段结算，不能漏掉仪式到期、窒息 tick 或压强 tick。

### 6.2 临时呼吸和 300 TU 仪式

能力查询每个时间段都从当前有效来源重算，气息账本本身不记录“由哪件装备呼吸”。深渊仪式在 300 TU 到期时：

1. 先把 `last_evaluated_tu` 推进到来源准确到期点；
2. 仪式有效期间停止耗气和窒息，但不增加 `remaining_breath_tu`；
3. 到期后从原剩余值继续消耗；曾经只剩 20 TU，就仍从 20 TU 开始；曾经已经为 0，就在下一个正式窒息检查点继续；
4. 重穿装备、重复查询、保存读取、preview clone 或同 TU 刷新都不得把气息补满。

如果单位在仪式已经生效时第一次下潜，它会正常建立满额自然气息账本；因为这段时间没有实际屏息，仪式到期后从该满额开始是合法结果，不是刷新漏洞。

### 6.3 恢复与窒息

在 battle 内回到 surface、wading 或 dry 后，气息以**提案值 2 breath TU / 1 elapsed TU**恢复，直至最大值；离水不会瞬间补满。临时魔法呼吸只暂停消耗，不触发这项恢复。战斗结束后，只有结算位置可正常呼吸且没有连续 world 水下暴露时，下一场战斗才从未暴露状态开始。

气息归零后进入 typed `suffocating` 环境状态。**提案值：每 30 TU 进行一次 Constitution save，初始 DC 12，每次失败后 DC +2；失败受到 1D6 `physical_blunt` 环境伤害，成功只免除本次伤害。**重新获得可呼吸环境或有效水下呼吸会暂停 tick 并清除连续失败层数，但不会补回剩余气息。该伤害必须使用正式 damage resolver、environment provenance 和正常死亡链，不直接改 HP。

## 7. 深度压强

压强与气息独立。会呼吸不代表能承受深海，`water_pressure_adapted` 也不代表能呼吸。

**提案值：**

| pressure band | 周期 | Constitution save | 失败伤害 |
|---|---:|---:|---:|
| `none` | 无 | 无 | 无 |
| `deep` | 60 TU | DC 12 | 1D6 `physical_blunt` |
| `abyssal` | 60 TU | DC 15 | 2D6 `physical_blunt` |

每个到期 pulse 独立结算；成功不积累永久免疫。`water_pressure_adapted` 跳过全部 pulse，移除该来源后从当前 TU 建立下一个完整周期，不追补已跳过的伤害，也不免费延长此前已开始的未适应周期。pressure damage 走正式防护／抗性与报告链，但不读取 AC；实现不得添加百分比伤害。

## 8. 水下攻击

新增纯查询 `BattleAquaticCombatRules`，向现有攻击检定、range preview 和 AI 暴露 typed modifier。相同水下来源只产生一次劣势，沿现有优势／劣势归并，不叠成多次掷骰。

以下为**提案值**：

- submerged 且没有 `swim`／`amphibious` 的攻击者，所有武器攻击获得一次劣势。
- `physical_pierce` 近战攻击在具备稳定游泳能力时不受额外水阻；`physical_slash` 与 `physical_blunt` 近战仍获一次劣势，除非武器具有新 typed property `underwater_effective`。
- 物理远程武器在水下的有效射程为 `max(1, floor(base_range / 2))`，并获得一次劣势；`underwater_effective` 可同时免除射程与劣势修正。
- 攻击跨越 air／surface／submerged 边界时仍要求现有作用线；本设计不自动折射、改写命中格或改变伤害骰。
- 水环境不隐式改变 fire、freeze、lightning 等伤害倍率。若将来需要元素与水互动，应作为独立 typed environmental conversion/mitigation 设计和内容预算落地。

判断依据是攻击 delivery、正式武器 profile、damage tag 与 property，不按 skill ID、物品 ID 或文本关键词分支。

## 9. 水下施法

现有技能没有可靠的语言／呼吸组件字段，因此不能从 `spell` tag 或描述推断“能否在水下施法”。在 `SkillDefinition` 增加 strict `aquatic_casting_mode`：

```text
allowed                  # 水下照常施放
requires_underwater_breathing
forbidden_while_submerged
```

兼容边界建议：既有内容默认 `allowed`，只有新内容或明确复核过的技能作者化其他模式。该默认是当前 schema 的明确行为，不读取旧描述做迁移。

- `requires_underwater_breathing` 必须在 preview 与 commit 时同时查询有效水下呼吸；自然屏息不满足。
- `forbidden_while_submerged` 在 submerged 时直接拒绝，不支付 AP／MP／次数。
- `allowed` 仍受现有目标、range、作用线、沉默、资源和装备来源门禁约束。
- 技能若产生武器攻击，水下武器修正仍由攻击链处理；纯法术攻击不套用物理武器射程减半。

水下施法不额外发明 MP 百分比、额外伤害或气息刷新。

## 10. 观察、浑浊与局部检定

水下观察只扩展 `BattleObservationRules` 的目标级查询：

- `clear`：保持现有作用线与光照规则。
- `murky`：**提案值：超过 4 格的目标视为环境遮蔽**；4 格内仍需正常作用线。
- `opaque`：**提案值：超过 2 格视为环境遮蔽**；2 格内仍需正常作用线。
- 玩家执行 Search 时可用正式 Perception check 对单个目标建立现有 faction-local observation evidence；**提案值：murky DC 12、opaque DC 15，持续 60 TU**。

环境遮蔽进入现有攻击劣势和目标可见性查询，但不修改地图 discovered/fog，不向阵营公开全图单位，不穿墙、屏障或烟雾。

深渊仪式的 6 格观察能力只忽略 `invisible` 与 `magical darkness`。它不忽略水下浑浊、实体阻挡、烟雾或普通潜行，也不扩大到 6 格外。

## 11. World 时间、冥想与跨层暴露

战斗 TU 与 `world_step` 必须保持两套时钟：

- `WorldTimeSystem.StepsPerDay == 15` 是唯一日历换算；battle start 只冻结当时 `WorldStep`，战斗推进 TU 不推进 world step。
- 不定义“1 world step 等于多少 TU”。普通自然屏息无法覆盖一个 world step，因此没有水下呼吸的角色不能提交需要整步持续潜水的世界旅行；短暂过水应进入 submap／battle，以 TU 规则结算。
- 世界水下路线在每次 `AdvanceWorldTimeBySteps` 前以 typed `WorldAquaticTravelPlan` 检查整段成员能力。缺呼吸时 fail closed 且不推进时间；缺压强适应时可允许行动，但每经过一个压力 step 结算一次对应 band 的 Constitution save 和环境伤害。该数值仍采用 §7 的**提案 DC／骰值**，不把 60 TU 周期硬换算成 world step。
- battle 中的剩余气息不写成 world-step 比例。只有保存中的 active battle 继续保存 `BattleAquaticExposureState`；退出 battle 后由结算位置决定是否建立 world aquatic exposure。
- 水环境本身不直接增长／恢复 MP。world step 跨日时仍由现有 `ApplyDailyPracticeGrowthTyped(daysElapsed)` 唯一结算冥想；水下系统不得在 15-step 边界之外额外调用它。是否将“危险水下旅行”定义为不能冥想属于全局休息系统的另一个产品决策，本提案不暗改当前每日结算语义。

为支持跨保存路线，`WorldRuntimeData` 只需保存正在执行的 authored 水下路线、pressure band、已提交 step 数和成员来源快照；Party 的 HP／状态继续由既有 canonical owner 保存。不要把 battle-only `remaining_breath_tu` 塞进长期角色属性。

## 12. Owner、preview、AI、HUD 与保存

| 合同 | 建议 owner | 消费边界 |
|---|---|---|
| 水域地格资料 | `BattleAquaticCellProfile` + terrain profile projector | strict authoring → immutable battle cell；不从高度猜深度 |
| 单位浸没／气息／pulse 时钟 | `BattleAquaticExposureState` | BattleState codec、duplicate、read view、AI stable snapshot |
| 能力聚合 | `BattleAquaticCapabilityRules` | movement tags、trait、有效仪式来源；每次查询 live source |
| 转移与移动 | `BattleAquaticTransitionRules`、`BattleAquaticMovementRules` | 玩家、AI、preview、正式 Move／forced move 共用 |
| 时间推进与伤害 | `BattleAquaticEnvironmentRuntime` | 按 timeline 区间切段；通过正式 save/damage resolver 提交 batch |
| 攻击／施法 | `BattleAquaticCombatRules`、skill availability/preview | typed attack modifier、effective range、casting gate |
| 观察 | `BattleObservationRules` 的 aquatic query | 单目标、局部作用线；不拥有 fog/FOV |
| 世界路线 | `WorldAquaticTravelService` + `WorldRuntimeData` | world-step 原子预检、推进、伤害和 rollback |
| UI | `BattleHudSnapshot`／preview facts | 浸没层、气息、下次 tick、压强、拒绝原因、来源标签 |

preview 使用 detached clone，在 clone 上模拟 Dive／Surface、路径终点、能力精确到期点、气息和下一次环境 pulse；不得写回真实状态、推进真实 RNG 或消费仪式。正式提交必须再次校验当前装备、状态、地格、作用线与来源效期。

AI 只消费同一 legality/preview：

- 没有呼吸时把到达 surface／dry 的预计 TU 与剩余气息比较；无法及时到达时优先 Surface、挣扎或离水。
- 无压强适应时计入下一 pulse 的预期伤害，但不把合法动作禁掉。
- 评价水下攻击时使用正式劣势和有效射程；不能为命中特定技能而绕过通用规则。
- AI path cache key 必须包含 immersion、aquatic capability revision、气息区间和 cell profile revision，避免换装或仪式到期后复用旧路径。

HUD 至少显示：当前层（涉水／水面／水下）、剩余／最大气息、有效水下呼吸来源及到期 TU、压强 band／是否适应、下次窒息与压强 pulse、Dive／Surface preview 后的变化。环境伤害日志区分 `suffocation` 与 `water_pressure` provenance，即使二者暂时共用 `physical_blunt` damage tag。

## 13. 生命周期与不变量

1. 同一 TU 的重复 query、UI render 和 preview 不改变气息或 pulse 锚点。
2. 时间推进按 `[oldTu, newTu]` 内的能力到期点、气息归零点和 hazard tick 排序；同一时点先结束到期能力，再评价该时点开始后的暴露，不能因帧大小不同得到不同结果。
3. 装备移除、来源失效、死亡、召唤物清理和战斗结束都走统一 aquatic refresh/cleanup；移除呼吸能力不会重建气息。
4. `water_pressure_adapted`、呼吸、游泳和水面步行始终是四个正交能力。
5. preview、AI 和正式执行读取同一 pure rules；只有 runtime owner 掷骰和提交伤害。
6. active-battle 保存必须保真 immersion、剩余气息、失败层数与下一 tick；读取后不能以当前最大值覆盖。
7. 观察能力保持目标级、局部、受作用线约束；不得借水下实现全地图 FOV。

## 14. 分阶段落地建议

1. **状态与移动**：strict aquatic cell profile、单位 immersion/codec、Dive／Surface、全部移动入口、preview 与 AI path parity。
2. **气息与压强**：timeline 分段、保存、正式 save/damage batch、仪式到期不刷新、world route 原子预检。
3. **攻击与施法**：weapon property、range/advantage query、`aquatic_casting_mode` strict schema、AI score 与 HUD 原因。
4. **观察与表现**：turbidity 的目标级 observation、Search 检定、HUD、日志和 native 可读性。

每阶段都应独立可回滚；不得先把 `underwater` tag 当作完整功能开关，再逐个补漏。

## 15. 验收矩阵

实现后至少需要以下聚焦证据；本设计文档不预写 PASS：

- shallow／flowing／deep 的入格成本，water-walk、swim、amphibious、climb 及强制落水边界。
- 多格单位 Dive／Surface、不可上浮的全水下地图、高岸普通失败与 climbable 成功。
- 气息按不同 timeline 分块推进结果一致；surface 慢恢复；保存往返；detached preview 不写 live state。
- 临时呼吸从低气息开启、300 TU 精确到期后恢复原余额；0 气息开启再结束不会免费重置。
- deep／abyssal pressure 的成功、失败、适应、移除适应来源与大步长多 pulse。
- 物理穿刺／挥砍／钝击、远程射程、`underwater_effective`、跨水面作用线的 preview／执行／AI 一致性。
- 三种 `aquatic_casting_mode` 的资源不支付、提交时重验与既有技能默认行为。
- clear／murky／opaque 观察，烟雾／墙体，仪式 6 格看破隐形／魔法黑暗但不穿透浑浊或实体阻挡。
- world route 缺呼吸 fail closed、压力 step 原子结算与 rollback；15-step 跨日只触发一次既有冥想结算。
- HUD 气息、到期 TU、压强与拒绝理由的 native 展示；AI 在将窒息时选择合法上浮／离水路径。

BattleSim、长线水下关卡平衡、路线经济与自然 12–20 收集旅程需要另行验收，不能由 schema 或聚焦状态测试代替。
