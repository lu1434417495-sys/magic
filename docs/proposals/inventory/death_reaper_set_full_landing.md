# 亡灵收割者套装完整落地方案

> 状态：已落地（2026-10-17 验收通过）。三阶段全部完成；死亡之握按 §3.6-1 延期。全文保留作为设计与验收记录；当前实现口径以 docs/design/ 下两份 current 文档为准。
>
> 审计基线：2026-10-14 当前 checkout；2026-10-15 数值与机制核实；2026-10-17 拓扑裁决（八件化）。已落地套装系统基线为凤凰重生（首个，10 件传奇）、龙鳞铠甲（4 件高阶）与血骑士（6 件高阶），当前实现口径以 `docs/design/progression/equipment_sets.md`、`docs/design/battle/equipment_ability_runtime.md` 为准。
>
> 数值状态：套装按角色 10 级以后的高阶装备审计；本套底盘为 AC8/HP10/MP25（redesign 冻结底盘，见 `docs/content/equipment_sets/existing_set_bonus_redesign_01_34.md` 校准表），是已落地套装中最"轻甲/施法向"的一套，数值验收不得使用初始角色或低阶内容定性。

## 1. 结论

**亡灵收割者（Death Reaper，套装七）是第三个完整套装的推荐落地对象**，身份定位为"以战养战的近战/接触型收割者 + 团队集火指挥（标记）"，与已落地的凤凰重生（重生/团队治疗）、龙鳞铠甲（反龙防御专精）、血骑士（生命偷取/嗜血）互不重叠。

选它的理由：

1. **机制复用率最高**。四档阈值（2/4/6/8，高阶八件拓扑）中，击杀触发（`OnKill` + 击杀归因谓词）、低血百分比起效（`hp_before_percent_bp`）、目标标记（mark + mirror status + 条件攻击加值，血骑士 `prey_taste` 同构先例）、离散抗性 tier、每日授予技能、形态 buff、附伤替换组，全部有已落地 ABI 或同构内容先例。
2. **新增 ABI 少而通用**。全文只有四个通用扩展：reaction TU 冷却、半径进入触发、治疗动作的属性修正值、mark mirror status 的效果字段。前三项被 redesign 文档中多个后续套装（铁壁要塞、大地守护者、霜冻守望者等）反复引用，本套落地后它们成为可复用边界，后续套装不再退回写分支。
3. **内容齐备且已按档位收敛**。redesign 附录 A 的 10 件成员经 2026-10-17 拓扑裁决收敛为 8 件（4 护甲 + 斗篷 + 项链 + 双件饰），单件稿、阈值稿全部存在；8 件总价 101500，落在高阶套区间。

**档位口径（2026-10-17 明确）**：传奇档 = 10 件签名套（凤凰：世界唯一获取 + 改变战局的团队能力）；高阶档 = 4/6/8/9 件套（龙鳞 4、血骑士 6、本套 8）。件数不决定档位——8/9 件套仍是高阶装备，不是传奇。

本套落地不重建任何套装基础设施；它驱动的增量与龙鳞套一样，是"真实内容驱动通用边界"。

## 2. 内容权威与冲突裁决

内容来源：

- 四件护甲：`docs/content/equipment_sets/sets_06_to_10.md:119-209`。
- 饰品（斗篷/项链/戒一/沙漏）：`docs/content/equipment_sets/sets_06_to_10_accessories.md:143-232`。
- 阈值效果与通用合同：`docs/content/equipment_sets/existing_set_bonus_redesign_01_34.md:215-228`（套装七条目）与 `:21-124`（membership / 拓扑 / replacement group / usage / 距离与 save 合同）。
- 单件属性迁移审计：`docs/content/equipment_sets/existing_set_attribute_optimization.md`。

### 2.1 非 canonical 属性的归一化

当前 canonical 属性闭集只有六维与其修正值、资源属性（`hp_max`、`mp_max` 等）与战斗属性（`armor_ac_bonus` 等），owner 为 `AttributeContentRules.IsRecognizedAttributeId`（`scripts/player/progression/AttributeContentRules.cs:65-94`）。旧稿属性按下表归一化；**无 consumer 的伪属性不进运行时**，也不伪装成其他属性（沿用龙鳞套 §2.3 与凤凰文档的边界）：

| 旧稿属性 | 处理 | 目标 owner |
|---|---|---|
| `resistance_necrotic +10`（头盔/长袍/斗篷） | 换算离散 tier | 单件 trait `damage_resistance_entries`: `negative_energy=half` |
| `max_hp +10`（长袍） | 改名 | `hp_max` flat +10 |
| `max_mana +15/+5`（项链/戒一） | 改名 | `mp_max` flat |
| `intelligence_bonus +1`（项链） | 改为六维本体 | `intelligence` flat +1 |
| `spell_attack_bonus +1`（手套/戒一） | 收敛 | `attack_bonus` flat +1（本系统攻击加值为通用命中 owner，法术攻击同样读取） |
| `stealth_bonus`（软靴/斗篷） | **延期**（§13 延期表） | 技能/工具检定加值没有物品 modifier 通道的 typed owner；按属性迁移审计"保留精确检定语义，禁止粗暴折算"的口径，不折算六维、不落无 consumer 数值 |
| `religion_bonus` / `medicine_bonus +2`（沙漏） | **延期**（§13 延期表） | 同上 |
| `wisdom_modifier`（redesign 4 件治疗稿） | 改名 | `willpower_modifier`（六维无 wisdom；redesign 分组表 Set 7 = Willpower，与之一致） |

伤害 tag 闭集中无 `necrotic`/`cold`，统一使用 `negative_energy` / `freeze`（`scripts/systems/content/traits/TraitJsonImportContracts.cs:379` 的 closed domain）。

### 2.2 保留全部单件与套装效果

与龙鳞套 §2.1 相同：单件效果与阈值效果语义相近时数值按 replacement group 取最高，不静默删除任何有 typed owner 的效果。单件命中触发的击杀治疗、低血附伤全部进入对应 group（redesign 行 227 已冻结此口径）。

### 2.3 叙事性单件效果

斗篷"附近死亡时变厚重"、项链"看见 undead"、沙漏"感知亡者"、软靴"移动不留痕迹"在当前运行时没有对应 consumer（无侦测的 typed owner）。处理方式不是删除，而是列入 §13 延期表并在物品描述中保留叙事；有 consumer 的近似能力（侦测）由对应系统未来接管。

### 2.4 TU 原生持续时间口径

与龙鳞套 §2.4 相同：所有持续与冷却只按战斗时间线 TU 结算，不映射现实时间。本文所有 TU 值（60/120/180/300）均为纯玩法数值。

## 3. 最终行为合同

### 3.1 套装定义

```text
gear_set_id: death_reaper_set
display_name: 亡灵收割者
member_item_ids: [8]  # 2026-10-17 拓扑裁决：附录 A 10 件收敛为 8 件，见 §5.1
usage_anchor_item_id: armor_death_reaper_body
save_dc_source_ability: willpower   # 内容合同（非 schema 字段），见 §6.4
thresholds: 2 / 4 / 6 / 8（高阶八件拓扑，"至少 N 件"累计保留低档）
```

### 3.2 八件成员

| 物品 | 槽位 | 基础属性（归一化后） | 单件能力（有 owner 部分） | 实现口径 |
|---|---|---|---|---|
| `armor_death_reaper_head` | head | AC+2，max_dex 3 | 对 undead 攻击检定 +2（group `death_target_attack`，prio 200） | binding 条件 `creature_type_tags contains undead` |
| `armor_death_reaper_body` | body | AC+4，`hp_max +10`，max_dex 3 | `negative_energy=half`；击杀后治疗 1D8+4（group `death_kill_heal_amount`，prio 100） | 抗性走 trait；击杀治疗走 OnKill + heal |
| `armor_death_reaper_hands` | hands | AC+1，`attack_bonus +1` | 近战/徒手/接触性法术命中附加 1D6 `negative_energy` | weapon-hit `add_damage_dice`，条件 `weapon_range_type eq melee` |
| `armor_death_reaper_feet` | feet | AC+1 | —（stealth 延期，见 §13） | — |
| `acc_death_reaper_cloak_7` | cloak | — | `negative_energy=half` | 单件 trait |
| `acc_death_reaper_necklace_7` | necklace | `intelligence +1`，`mp_max +15` | —（see-undead 延期） | 属性直落 canonical 域 |
| `acc_death_reaper_ring_1_7` | ring_1 | `attack_bonus +1`，`mp_max +5` | ① 授予动作"生命收割"：触碰 2D6 `negative_energy` 并自疗等量（每日 3 次，跟戒一实例走）；② 击杀后治疗 1D8（group `death_kill_heal_amount`，prio 100） | granted action per_world_day 3；OnKill + heal |
| `acc_death_reaper_trinket_7` | special_trinket | — | 授予动作"释放灵魂"：3 格内单一目标，敌方受 3D10 `negative_energy`，友方恢复 3D10 HP（每日 1 次，跟沙漏实例走） | granted action per_world_day 1，按目标阵营分支（§3.4） |

装备损坏到无效状态或 battle-local 装备视图移除时不再贡献件数与单件能力（已落地口径：耐久 `<= 0` 不计数）。8 件总价 101500（护甲 70500 + 斗篷 10000 + 项链 8000 + 戒一 6000 + 沙漏 7000），落在高阶套区间。

### 3.3 阈值效果

**2 件套 · 亡者的低语**（`gear_set.death_reaper.2.grave_whisper`）

- threshold trait：`negative_energy=half`（`damage_resistance_entries`）。
- 对 undead 攻击检定 +1：binding 条件 `creature_type_tags(target) contains undead`，group `death_target_attack` prio 100。与头盔 +2 同组取最高，完整命中线为 +2。

**4 件套 · 收割者之触**（`gear_set.death_reaper.4.soul_harvest`）

- 击杀 living 或 undead 敌人后，治疗 `1D6 + max(willpower_modifier, 0)`（heal 骰 + 属性修正值，§6.3），冷却 120 TU（reaction `cooldown_tu`，§6.1）。
- 与长袍、戒一的击杀治疗同属 `death_kill_heal_amount` group：一次 kill 只结算最高治疗量（长袍 1D8+4 期望 8.5；戒一 1D8；4 件档 1D6+意志在高意志 build 下可能反超——这正是 group 语义）。
- 全部击杀治疗反应共享同一个 120 TU 冷却语义：任意来源的击杀治疗结算后，全 group 击杀治疗反应进入 120 TU 冷却。保证"一次 kill、一份治疗、一个冷却"，不随单件堆叠变多。
- 残血收割：目标在该段结算前 HP ≤ 50%（`hp_before_percent_bp lte 5000`）时，每个 qualifying melee primary direct segment 额外 +1D4 `negative_energy`。复用龙鳞套落地的 `CollectBonusDamageDiceForEffect` ABI（显式 `negative_energy`，不用 `inherit_primary`）、origin 防递归与逐段查询语义；追加条件 `weapon_range_type(source) eq melee`。group `death_lowhp_die` prio 100。

**6 件套 · 收割标记**（`gear_set.death_reaper.6.harvest_mark`）

- 授予主动「收割标记」`gear_set_death_reaper_harvest_mark`：1 AP，每场战斗 1 次，选择 6 格内 1 个目标。命中后（`on_granted_skill_used` reaction）施加装备 mark：`state_key: death_reaper_mark`，mirror status `death_reaper_harvest_mark_status`，`mirror_status_heal_multiplier_percent: 50`（§6.5 扩展字段），180 TU，refresh，stack_limit 1，`unique_per_source`，`remove_on_target_defeated`。同一穿戴者同时只能维持 1 个活动标记。
- mark 持续期内：被标记目标受到的一切治疗按 50% 结算（目标侧 `BattleStatusModifierRules.ApplyHealMultiplier` MIN 管道，对技能/装备治疗均生效，`HealFatal` 致死治疗除外——既有口径）；穿戴者对被标记目标攻击检定 +1（`on_hit/before_hit` + `equipment_target_mark_matches` 条件，结构同血骑士 `prey_taste`）。

**8 件套 · 收割者显形**（`gear_set.death_reaper.8.reaper_manifest`）

- 授予主动「收割者显形」`gear_set_death_reaper_reaper_manifest`：2 AP，`per_world_day` 1 次（锚点实例账本，§8），自身目标，进入 300 TU 形态。形态效果：
  1. 4 件套的残血附伤替换为 +1D8 `negative_energy`（同 `death_lowhp_die` group prio 200，条件追加 `has_status(显形)`，形态结束自动回落 +1D4）。
  2. 恐惧光环：2 格内敌人**进入**半径时触发一次光环脉冲（`on_unit_enter_radius` trigger，§6.2），以穿戴者为源施放正式技能 `gear_set_death_reaper_fear_pulse`（0 AP，自身中心 2 格，Willpower save，`save_dc_mode: caster_spell` + `save_dc_source_ability: willpower`，失败 `frightened` 60 TU）；反应冷却 120 TU（§6.1）。部署/开战时已处于半径内的敌人不触发"进入"事件。
  3. ~~形态内解锁「死亡之握」~~（2026-10-17 延期，见 §3.6-1）：4D10 `negative_energy` + Constitution save + 拉近 2 格 + `frightened` 的内容模型表达不存在，不绕路。
- 形态 status 到期或 source 失效即全部关闭；光环与死亡之握不返还次数（既有每日语义）。

### 3.4 授予技能的内容形态

四个授予动作 + 一个触发技能的正式 `SkillDefinition` 内容合同：

| 技能 | AP / 目标 | 用法 | 效果 |
|---|---|---|---|
| `gear_set_death_reaper_harvest_mark` | 1 AP，6 格单体敌人 | per_battle 1 | 无直接效果；装备 reaction `on_granted_skill_used` 施加 mark（§3.3） |
| `gear_set_death_reaper_reaper_manifest` | 2 AP，自身 | per_world_day 1 | 无直接效果；装备 reaction 施加 300 TU 形态 status |
| `gear_set_death_reaper_fear_pulse` | 0 AP，自身中心 2 格 | 仅由光环触发 | Willpower save（caster_spell / willpower）失败 `frightened` 60 TU |
| ~~`gear_set_death_reaper_death_grip`~~ | — | — | 2026-10-17 延期（§3.6-1），不落地 |
| `equipment_death_reaper_ring_drain`（戒一） | 1 AP，触碰单体 | per_world_day 3，跟戒一实例 | 2D6 `negative_energy` + `heal_from_fact`（本动作 `hp_damage` ×100%，MaxAmount 12） |
| `equipment_death_reaper_soul_release`（沙漏） | 1 AP，3 格单体任意阵营 | per_world_day 1，跟沙漏实例 | 敌方 → 3D10 `negative_energy`；友方 → 治疗 3D10 |

沙漏技能按目标阵营分支（2026-10-15 已确认）：单技能双分支——同一技能挂两个效果，伤害效果声明 `effect_target_team_filter: enemy`、治疗效果声明 `effect_target_team_filter: ally`（字段闭集 Inherit/Self/Ally/Enemy/Any，`CombatEffectDef.effect_target_team_filter`，已落地并被 AI 估值消费）。零新增 ABI，无 fallback。

### 3.6 实施修正记录（2026-10-17，内容落地阶段核实）

1. **死亡之握正式延期（内容模型缺口，不绕路）**。技能内容模型禁止"伤害 + airborne_pull 同技能"（`SkillDefinitionCombatProfileValidator.cs:1657-1668`：airborne_pull 为纯控制，不能与独立结算的伤害效果共存）；既有"伤害+forced_move"先例（`warrior_spin_throw_mv`）仅支持远离源的 knockback/retreat，无法反转朝向。装备侧亦无 forced_move 动作可拆分。结论：8 件套第 3 条"形态内死亡之握"不落地，技能与授予动作均不制作，回归 runner 中断言其缺席以防半吊子内容；8 件档实际交付 = 附伤升档 + 恐惧光环（形态每日主动保留，AP 成本不变）。缺口解除条件：技能模型新增"向源拉拽"模式（或允许伤害+pull 复合），届时按 §3.3 原文补落，属独立 ABI 切片。
2. **replacement group 等价落地**。`replacement_group_id/priority` 字段只存在于 add_damage_dice payload（`death_lowhp_die` 字面落地）：
   - `death_target_attack`（头 +2 / 2 件 +1）→ 两个 binding 共享同一 `action_id` + `stack_mode: max` 取最高；
   - `death_kill_heal_amount`（胸 / 戒一 / 4 件）→ marker 被动状态互斥（一次 kill 只结算一档）+ 三个反应各 `cooldown_tu: 120`（互斥后 per-binding 冷却键行为等价于全组共享冷却）。
3. **低血附伤事实切换**。`hp_before_percent_bp` 在 `CollectBonusDamageDiceForEffect` 路径的 fact 上下文恒为 0（`FromDirectDamage` 不携带 hp facts），落地改用 `hp_percent_bp`（subject=target），语义同为"该段结算前目标 HP%"，回归锁定。

### 3.5 save 两轴口径

redesign 行 111-112 的"save ability 固定 Willpower"指 **DC 来源属性**；目标检定的 **save ability** 按各效果原文（恐惧 = Willpower，死亡之握 = Constitution）。两者是正交轴：`save_dc_source_ability = willpower` 决定 `8 + willpower_modifier + proficiency` 的 DC，`save_ability` 决定目标掷哪项豁免。本套所有 `caster_spell` save 的效果都必须声明 `save_dc_source_ability: willpower`（§6.4 内容合同，§12 回归锁定；不设 GearSetDef 字段）。

## 4. 架构裁决

沿用已落地范式，不重做基础设施（与龙鳞套 §4 相同，结论不变）：

| 裁决点 | 结论 |
|---|---|
| 拓扑（2026-10-17 裁决） | **八件（2/4/6/8），不保留 redesign 附录 A 的 10 件**。档位口径：10 件 = 传奇（凤凰），4/6/8/9 件 = 高阶（龙鳞 4、血骑士 6、本套 8）；件数不决定档位。redesign 明确"旧阈值数量不在冻结范围"，被裁 2 件（戒二/徽章）保留为 catalog 内容，不进本套成员（§5.1、§13） |
| 成员归属模型 | set 侧 `GearSetDef.member_item_ids` 为唯一成员真相；不引入 `ItemDef.gear_set_id` |
| 周期 usage owner | `per_world_day` 绑锚点实例的 `ability_usage_periods`（"次数跟装备走"）；单件每日用法（戒一/沙漏）挂各自实例；`per_battle`（6 件标记）归 battle unit 的 set source；无新增顶层存档 key |
| source 失效 | 阈值 source 失效立即撤销静态派生源；形态/光环类 buff 语义上依赖 source，按既有 opt-in `remove_on_source_deactivated` 声明（收割者显形声明 opt-in） |
| 获取定位（2026-10-17 裁决） | **高阶稀少装备，不走世界唯一池**。强度预算与血骑士同级、低于凤凰签名档，遵循龙鳞套"高阶稀少 + 锚点获取唯一性"先例；胸甲（锚点）为结社宝库任务唯一产出，其余 7 件高阶商店/掉落，registry 保留同 id 多实例防护与锚点获取唯一性内容级校验（配合 §8 锚点账本已知边界） |
| mark 语义 | mark 本体不携带数值效果；效果由 mirror status（治疗倍率）与条件化 reaction（攻击加值）承担，结构同血骑士 `prey_taste`，不新增 mark 效果通道 |
|  cooldown 表达 | 不引入现实时间换算；所有冷却为 reaction 级 TU 冷却（§6.1），不挂技能 `cooldown_tu`（光环/标记不是玩家施放的正式技能循环） |

## 5. 内容模型与注册链

### 5.1 成员清单（2026-10-17 拓扑裁决后）

redesign 附录 A 冻结的 10 件中，下列 8 件为本套正式成员：

```text
armor_death_reaper_head, armor_death_reaper_body, armor_death_reaper_hands,
armor_death_reaper_feet, acc_death_reaper_cloak_7, acc_death_reaper_necklace_7,
acc_death_reaper_ring_1_7, acc_death_reaper_trinket_7
```

被裁 2 件（`acc_death_reaper_ring_2_7`、`acc_death_reaper_badge_7`）保留为 catalog 内容，不属于任何套装成员表；其单件稿（与 undead 对话、契约徽章等）留作未来非套装高阶饰品或套装扩容的输入，不在本切片落地。

### 5.2 schema 增量

无。threshold、attribute_modifiers、granted_trait_ids、anchor、mandatory 等 schema 全部沿用已落地定义；save DC 来源属性按 §6.4 走内容合同，不新增 GearSetDef 字段。

### 5.3 registry 校验增量（随本切片）

- mark mirror status id 存在性；`mirror_status_heal_multiplier_percent` 范围 0..100 且必须伴随 `mirror_status_id` 声明（§6.5）。
- 八件成员分别落到 head/body/hands/feet/cloak/necklace/ring_1/special_trinket；8 件阈值在合法槽位组合中可达。
- 其余沿用已落地校验（跨 set 成员唯一性、binding source-kind、modifier 值域等）。

## 6. 战斗 ABI 缺口（四个通用扩展 + 一个内容合同，全非套装专用分支）

### 6.1 reaction TU 冷却（真实缺口）

现状：装备 reaction 无 `cooldown_tu` 字段；TU 冷却唯一表达是 granted action 可用性里的 `current_tu` 门（`twilight_edge` 先例），不能承载"触发后 120 TU 内不再触发"。redesign 多套（本套 4 件击杀治疗与 8 件光环、铁壁 8/10 件、霜冻 10 件）都依赖该语义。

扩展：

```text
EquipmentAbilityReactionDefinition
+ cooldown_tu: int        # 0 = 无冷却（默认）

运行时：battle-local 每 (unit source, binding id, reaction action id) 记录 last_triggered_tu；
触发前检查 current_tu - last_triggered_tu >= cooldown_tu 才允许解析。
```

- 冷却记录在成功触发时写入；preview / AI 估值走同一只读 gate，不写入。
- 必须进入 battle-local `DuplicateState()`、preview candidate、AI stable projection 与 mutation-exact。
- 与 `once_scope`、ability state counter 正交；resolver 内顺序：`once_scope` → `cooldown_tu` → 条件组 → RollGate → 动作。

### 6.2 半径进入触发（真实缺口）

现状：`EquipmentAbilityTriggerKind` 闭集（OnHit/OnKill/…/OnAttackHit）中没有"敌方单位进入半径"触发；`EnemyEnterRadius` 属于冻结 contingency 系统（`ContingencyContractRules.cs:65-86`），装备能力不可复用。

扩展：

```text
EquipmentAbilityTriggerKind.OnUnitEnterRadius

TriggerDefinition 增加：
- radius: int            # 地格
- target_team_filter     # enemy | ally

运行时挂点：
- 正式移动 commit 成功后（BattleMovementService），对进入者检查半径内所有声明该触发的 source；
- forced move（knockback/airborne_pull 等）commit 同样触发；
- 部署/生成不计"进入"（无 enter 事件）；
- trigger fact 暴露 entered_unit_id，动作 target selector 可寻址进入者；
- 频控由 reaction cooldown_tu（§6.1）承担。
```

本套用法：显形形态下 `on_unit_enter_radius(radius 2, enemy)` → `trigger_skill(fear_pulse, target self)`，反应冷却 120 TU，条件 `has_status(reaper_manifest_form)`。效果覆盖半径内全体敌人（不止进入者），语义即"光环震颤"。

### 6.3 heal 动作的属性修正值（真实缺口）

现状：`HealActionPayloadDefinition` 只有 `TargetSelector + Dice`（`EquipmentAbilityRuntimeDefinitions.cs:402-407`），无法表达"1D6 + 意志修正"。`AttackRollBonusActionPayloadDefinition.AttributeModifierId`（`:418-427`）已有同模式先例。

扩展：

```text
HealActionPayloadDefinition
+ attribute_modifier_id: StringName   # 源单位的该修正值加入治疗量
+ clamp_attribute_bonus_at_zero: bool # true 时负修正按 0 计（默认 false）
```

本套 4 件档用 `attribute_modifier_id: willpower_modifier` + clamp true。负意志不反噬是治疗类效果的通用语义，validator 要求 `dice` 与 `attribute_modifier_id` 至少其一非空。

### 6.4 save DC 来源属性 = 内容合同（2026-10-17 裁决：不设 GearSetDef 字段）

初版方案按 redesign 行 112 增设 `GearSetDef.save_dc_source_ability` 字段；实施前核查发现同仓库在审的 `earth_warden_set_detailed_design.md` 明确裁决"**不在 `GearSetDefinition` 虚构DC字段**"。为避免 registry 出现两套矛盾 schema，本套采用同一口径：

- **无 schema 增量**。DC 仍由技能效果的 `save_dc_source_ability` 解析（`CombatEffectDef.save_dc_source_ability`，`:545`），该字段在 `save_dc_mode=caster_spell` 时本就必填且经 `SkillDefinitionExecuteEffectValidator` 校验为合法六维。
- 本套内容合同：所有 `caster_spell` save 的技能效果一律声明 `save_dc_source_ability: willpower`（redesign 行 112 的 Set 7 冻结值）；该一致性由本套 §12 回归用例锁定（逐个技能断言），不新增运行时校验。

### 6.5 mark mirror status 的效果字段（已核实缺口，2026-10-15 代码验证）

设计期曾假设"mark 的 mirror status 引用正式状态定义即可携带其倍率字段"，**代码验证已推翻该假设**：

- mirror status 的施加不经过 canonical 状态定义路径，而是手工构造裸状态：`RefreshTargetMarkMirrorStatus`（`BattleEquipmentTargetMarkResolver.cs:217-235`）只写 `status_id / source_unit_id / power / stacks / duration / stack_behavior / stack_limit / display_label`，从不读取状态定义内容；
- `BattleStatusEffectState.heal_multiplier_percent` 是 `int?`（`:144`），null 即不生效——mirror 路径构造的状态恒为 null；
- `MarkTargetActionPayloadDefinition`（`EquipmentAbilityRuntimeDefinitions.cs:672-686`）没有携带任何效果字段。

扩展（通用，非收割者专用）：

```text
MarkTargetActionPayloadDefinition
+ mirror_status_heal_multiplier_percent: int?   # 0-100；null = 不修改治疗
  （validator：范围 0..100；与 mirror_status_id 同时声明才合法）

RefreshTargetMarkMirrorStatus 构造状态时写入该字段；
mark 刷新/竞争切换（IsPreferredMirrorMark）与过期清除路径全部经由同一构造点，自动跟随。
```

多 mark 竞争时由既有"剩余 TU 最长者胜出"规则选择 payload，胜者字段生效，不回改竞争语义。状态倍率管道（`BattleStatusModifierRules.ApplyHealMultiplier`，MIN 聚合）本身已落地且被技能治疗与装备治疗共同消费，本扩展只是让 mark 能写入它。

### 6.6 直接复用清单

| 效果 | 现有能力 |
|---|---|
| 2 件 `negative_energy=half` | trait `damage_resistance_entries`（离散 tier、stronger-only） |
| 对 undead 攻击 +1/+2 | `attack_roll_bonus` + `creature_type_tags contains` 条件（龙鳞反龙同构） |
| 4 件击杀治疗 | `OnKill` trigger + 归因谓词 + `heal`（§6.3 后可用） |
| 4 件低血附伤 | `CollectBonusDamageDiceForEffect`（龙鳞 ABI）+ `hp_before_percent_bp lte 5000` |
| 6 件标记/攻击加值/治疗压制 | `mark_target` + mirror status（§6.5 效果字段）+ `equipment_target_mark_matches` 条件（血骑士同构） |
| 8 件形态 + 光环 + 死亡之握 | granted action + `on_granted_skill_used`（凤凰 10 件同构）+ `trigger_skill` + `airborne_pull` |
| 单件每日（戒一/沙漏） | granted action per_world_day + 实例账本；沙漏用 `effect_target_team_filter` 双分支 |
| 恐惧 | `frightened` 60 TU 直接先例（mage_04） |

## 7. 数值基线（10/15/20 级审计）

沿用龙鳞套 §2.5 的角色成长基线：基础 AC 8；full BAB 10/15/20 级 = +5/+7/+10；10 级 HP 期望 46–152，20 级 80–298。本节全部数值已对照 2026-10-15 当前 checkout 的生产配置逐条核实（公式与配置出处见各行）。

- **DC 公式**：prof = `2 + (level-1)/4`，clamp 2..6（`AttributeSnapshot.CalculateSpellProficiencyBonus`）→ 10/13/17/20 级 = 4/5/6/6。套装 save DC = 8 + willpower_modifier + prof（`BattleSaveResolver.cs:399-405`）。高意志穿戴者：10 级 will 16 → DC 15；20 级 will 20 → DC 19。目标侧豁免 = d20 + 属性修正（怪物不加 proficiency，`BattleSaveResolver.cs:226-230`）。
- **底盘**：四件护甲 AC 合计 +8（max_dex 3）→ AC = 8 + 8 + min(agility修正, 3)，agility 14-16 时为 18–19，低于龙鳞 20，轻甲/施法向定位自洽；2 件 `negative_energy=half` 与三件单件半伤同 tier 不叠乘。
- **击杀治疗**（4 件 + 长袍/戒一同 group）：长袍档 1D8+4（期望 8.5）/ 120 TU（约 3 个基础行动周期，`BaseActionThresholdTu=40`）。占 10 级 HP 5.6%–18.5%。对标已落地血骑士 2 件：每击吸血 min(武器伤害×20%, 6)（期望 4–6/击，无冷却、无前置条件）——本套续航显著更低且要求击杀，不越位。对 ghoul/骷髅/僵尸群（见下表 HP 16–37）一场 4-6 kill 约回复 34-51 HP，正是"以战养战"设计目标；对单体 boss 战接近 0，属预期 niche 分化。
- **残血附伤**（4 件 +1D4 / 8 件形态内换 +1D8）：仅目标 HP≤50% 的 melee 主直接段，期望 2.5–4.5/段。对标血骑士 4 件（自身 HP≤50% 时无条件 +1 + 1D4、≤25% 时 +2 + 2D4），本套更弱，安全。
- **8 件签名档**：显形 per_world_day 1 次 2 AP（含光环与附伤升档；死亡之握已延期，见 §3.6-1）。标记 180 TU、治疗压制 50% + 攻击 +1，per_battle 1 次 + 1 AP（6 件套）。治疗压制对当前无治疗技能的敌池是面向未来的团队工具，不评估超模。
- **单件每日**：戒一吸血 2D6×3/日（期望 7 伤害+7 自疗/次，MaxAmount 12 封顶）；沙漏释放灵魂 3D10×1/日（期望 16.5）。均为跟装备实例走的小额补充，不改变套装强度结论。
- **恐惧光环**：DC 15（10 级）对低阶 undead 失败率：ghoul 75%（Will -1）、僵尸 80%（-2）、骷髅 70%（0）；120 TU 节流（约 3 行动周期一次）。对高意志目标（+2 以上）失效概率过半，属可接受的控场上限。

### 7.1 已核实的内容边界（undead 克制矩阵）

当前敌池全部 undead 模板核实（`data/configs/json/enemies/templates/*.json`，HP 公式 `EnemyTemplateProjectionRules.DeriveHpMax`，body_size 2 = 1 格）：

| 敌人 | 等级 | HP | Will | Con | negative_energy | frightened |
|---|---:|---:|---:|---:|---|---|
| 骷髅兵 | 2 | 16 | 0 | +1 | — | — |
| 僵尸 | 2 | 30 | -2 | +3 | — | — |
| 食尸鬼 | 4 | 37 | -1 | +2 | — | — |
| 尸妖 | 5 | 46 | +1 | +2 | **immune** | **immune** |
| 幽灵 | 5 | 20 | +1 | 0 | **immune** | **immune** |
| 幽魂 | 6 | 23 | +2 | 0 | **immune** | **immune** |
| 木乃伊守卫 | 7 | 71 | +1 | +2 | — | **immune** |
| 红龙（参照 boss） | 10 | 696 | +2 | +3 | — | **immune** |

结论：**尸妖/幽灵/幽魂（incorporeal 中阶 undead）同时免疫 negative_energy 与 frightened**——本套全部伤害附伤、死亡之握、恐惧光环对它们完全无效；2 件攻击加值、4 件击杀治疗、6 件标记对它们仍然有效。处理口径（2026-10-15 已确认，选项 A）：**接受为既定克制矩阵**，不回改 redesign 冻结的 negative_energy 伤害身份（血骑士 4 件附伤同为 negative_energy，是全系统一致的约定：死灵系伤害被无形 undead 反制，队伍需要物理/光耀互补）。同时这是单件与套装描述必须如实呈现的玩家可见信息（"对无形亡灵无效"），列入 §9 UI 与 §12 回归（immune 矩阵用例）。

正式冻结数值前，须按 baseline_attack 公式对"同等级未穿套角色"复核攻击加值线（本套 +1/+2 命中属低档增益，风险低）；功能完成后再以独立战斗模拟微调。

## 8. 每日用量 owner、存档与 writeback

- `per_world_day`（8 件形态、死亡之握）：锚点实例 `ability_usage_periods`，"次数跟装备走"语义沿用（卸下再穿回不重置、转交他人看装备剩余额度）。套装级锚点 = `armor_death_reaper_body`。
- 单件每日（戒一 3/日、沙漏 1/日）：挂各自装备实例的 `ability_usage_periods`，随实例序列化。
- `per_battle`（6 件标记）：battle unit 的 set source 计数。
- 冷却（§6.1）是 battle-local owner：进 duplicate / preview / AI mutation-exact，不进世界存档。
- 世界存档无 schema 变更（沿用实例 usage 序列化，SaveVersion 不变）；战斗结束 writeback 沿用既有原子链路。

## 9. UI / headless

全部沿用已落地投影：`GearSetGrantedActionSummary`（含 remaining uses / disabled reason）、Party 装备页套装摘要、Battle HUD `gear_set_summaries`。本套新增可见面：

- 6 件标记：HUD 显示当前标记目标与剩余 TU（经 battle snapshot 的 target mark 状态，若现有快照未暴露 mark，按既有 mark 回归补齐字段）。
- 8 件形态：buff 栏显示「收割者显形」与剩余 TU；恐惧光环随形态激活（无独立按钮）。
- 套装与单件描述必须如实呈现 §7.1 克制矩阵（死灵系伤害/恐惧对无形亡灵无效），这是玩家可见信息，不粉饰。
- 击杀治疗与光环冷却不出 UI 数字（冷却属内部时序；伤害/治疗报告正常呈现结算值）。

不向 UI 输出 raw Resource；文本渲染器不新增字段（沿用结构化 snapshot 口径）。

## 10. Preview / AI / ordering

- preview 与正式执行共用 reaction 冷却 gate、mark 状态、`hp_before_percent_bp` 条件与附伤管线；preview/AI 不写冷却、不消费 per_battle/per_day 次数。
- AI 可见：击杀治疗的期望续航（击杀频率 × 治疗量 × 120 TU 节流）、残血附伤对低血目标的期望、标记的集火价值（治疗压制 + 攻击 +1）、显形形态的每日一次投入产出、死亡之握的收割/控制价值、恐惧光环的站位威慑、沙漏的敌/友双分支估值。
- 结算顺序沿用龙鳞套 §11 链；新增 reaction 冷却 gate 位于 once_scope 之后、条件组之前。

## 11. 文件落点

新增内容：

- `data/configs/json/items/death_reaper_set.json`（8 件）
- `data/configs/json/gear_sets/death_reaper_set.json`
- `data/configs/json/traits/death_reaper_set.json`（单件抗性 traits + 4 个阈值 traits）
- `data/configs/json/equipment_abilities/death_reaper_set.json`（bindings + 3 个 group）
- `data/configs/json/skills/equipment_death_reaper.json`（§3.4 五技能）

新增通用 ABI（§6）：

- `EquipmentAbilityReactionDefinition.cooldown_tu` + 运行时 gate。
- `EquipmentAbilityTriggerKind.OnUnitEnterRadius` + trigger 定义字段 + movement/forced-move 挂点。
- `HealActionPayloadDefinition.attribute_modifier_id / clamp_attribute_bonus_at_zero`。
- `MarkTargetActionPayloadDefinition.mirror_status_heal_multiplier_percent` + `RefreshTargetMarkMirrorStatus` 写入（§6.5）。

save DC 来源属性无代码增量（§6.4 内容合同）。

修改 owner：`GearSetContentRegistry`（§5.3）、装备能力运行时（冷却 gate、进入触发解析）、装备 JSON DTO/projector（新字段）、snapshot/AI 投影（冷却状态覆盖）。

## 12. 回归矩阵

ABI（通用）：

- 冷却：触发后 120 TU 内不再触发；精确在第 120 TU 边界恢复；preview/AI 不写入；duplicate/mutation-exact 覆盖。
- 进入触发：走进半径触发；forced move 进半径触发；走出再走入重新触发；部署在内不触发；半径外不触发；cooldown_tu 与 once_scope 正交。
- heal 属性修正：正/负/零修正；clamp true 时负修正按 0；validator 拒绝空 heal。

套装内容：

- save DC 合同（§6.4）：本套全部 `caster_spell` 技能效果逐个断言 `save_dc_source_ability: willpower`；死亡之握目标检定轴为 Constitution、恐惧脉冲为 Willpower。
- 0/1/2/4/6/8 件累计阈值与低档保留；耐久归零不计数；换装跨阈值原子刷新。
- 抗性：三件单件 + 2 件的多份 `negative_energy=half` 不叠乘。
- 攻击加值：对 undead +2（满套）/+1（仅 2 件）/0（非 undead）；group 取最高不相加。
- 击杀治疗：一次 kill 只结算最高档；任意来源结算后 120 TU 全 group 冷却；非 living/undead 击杀（构装体等）不触发；过量伤害击杀仍触发。
- 免疫矩阵（§7.1）：恐惧光环对 `negative_energy` immune 目标无伤害效果、对 `frightened` immune 目标不施加恐惧；攻击加值、击杀治疗、标记效果对免疫目标不受影响。
- 残血附伤：仅 melee 主直接段；仅目标 HP≤50%（hp_percent_bp 落地，§3.6-3）；miss 段不触发；`extra_damage_segments`/DOT/反射/装备生成伤害不触发；形态内替换为 1D8、形态结束回落。
- 标记：per_battle 1 次；6 格射程；180 TU；换目标时旧 mark 清除（unique_per_source）；被标记目标技能治疗与装备治疗各减半一次（倍率经 §6.5 字段写入，含多 mark 竞争取剩余 TU 最长者的字段）；mark 过期恢复；穿戴者对标记目标攻击 +1、对非标记目标 +0；标记目标死亡即清除。
- 显形：每日 1 次；300 TU 精确到期；source 失效 opt-in 清 buff；光环 120 TU 节流与"部署不触发"。
- 死亡之握：内容中**断言缺席**（§3.6-1），防半吊子内容回流。
- 单件每日：戒一吸血 3/日独立实例账本（伤害与自疗等量、MaxAmount 12 封顶、满血仍消耗次数）；沙漏敌/友分支（点敌 3D10 伤害、点友 3D10 治疗，同日互斥共用 1 次）。
- 存档：实例 usage strict round-trip 无 SaveVersion 变更；writeback 失败 rollback。
- 邻居：血骑士 mark 回归、凤凰形态回归、龙鳞 direct-dice 回归保持 PASS。

## 13. 单件效果延期表

| 物品 | 延期效果 | 原因 |
|---|---|---|
| 软靴 | `stealth_bonus +3`、无痕移动 | 技能/工具检定加值无物品 modifier typed owner（`AttributeContentRules` 闭集外） |
| 斗篷 | `stealth_bonus +2`、"死亡时变厚重" | 同上；后者无数值条款 |
| 项链 | see-undead（12 格） | 无侦测/反隐 typed owner |
| 沙漏 | religion/medicine +2、"感知亡者" | 检定加值无 owner；感知无数值条款 |

上述条目按属性迁移审计口径保留精确语义，待对应系统（技能检定 bonus 通道、侦测）落地后回迁；物品描述保留叙事文本。

被裁 2 件饰品（戒二/徽章）的延期效果（与 undead 对话、按学派 DC、契约刺痛）随 §5.1 移出本套，保留在 catalog 单件稿中，不进入本切片。

## 14. 实施顺序与完成门槛

1. **通用 ABI**（§6.1-§6.3、§6.5）：冷却、进入触发、heal 修正、mark 治疗倍率字段，全部带 execute/preview/AI parity 与 mutation-exact 回归。
2. **套装内容**（§3）：8 件物品、traits、gear set JSON、bindings、六技能；registry 校验增量。
3. **验收**：§12 全量回归、换装生命周期验收、current design 文档更新（`equipment_sets.md` 补本套、`equipment_ability_runtime.md` 补新 ABI、context units 视需要）。

以下任一项缺失都不能宣称"亡灵收割者已完整落地"：

- 只落静态 modifier，或 4/6/8 件触发效果缺任意一档。
- 用 `special_effect_id` 或具体 set/item/skill ID 写运行时分支。
- 保留无 consumer 的伪属性（`stealth_bonus` 等）进运行时。
- 击杀治疗可叠加结算或冷却绕过（含 preview/AI 写入）。
- 恐惧光环在部署时白嫖触发，或 cooldown_tu 不覆盖 preview/AI。
- 形态的每日用法绕过锚点实例账本。
- preview/AI/save/writeback/UI 任一链路缺失，或为落地本套改动凤凰/龙鳞/血骑士语义使其回归失败。
