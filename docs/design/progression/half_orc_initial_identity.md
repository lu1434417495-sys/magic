# 半兽人初始身份与动物谱系特性

状态：Current / 生产内容与运行时已接线；构建、25 项定向回归及受控原生场景验证已通过。本文记录当前 JSON、typed 投影、战斗消费者和存档边界。

更新日期：2026-10-09。

## 当前生产范围

`half_orc` 是中型、d10 生命骰的可创建主种族，固定从 18 岁 `adult` 阶段进入建卡。父 race 保留 `darkvision`、`menacing`，共同六维修正只有智力－2；`savage_attacks` 与 `relentless_endurance` 已从父 race 移出。默认亚种是 `rabbit_half_orc`，旧 `standard_half_orc` 已从生产身份目录删除，不提供兼容别名。

八个生产亚种继续使用同一组基础 ROLL，再叠加父 race 与当前亚种来源。表中的“最终净修正”已经包含共同智力－2：

| 亚种 | 亚种正向修正 | 最终净修正 | 出生能力 |
|---|---|---|---|
| `rabbit_half_orc` | 力量＋2、敏捷＋2 | 力量＋2、敏捷＋2、智力－2 | `rabbit_powerful_hindlegs`；授予 `racial_rabbit_leap` |
| `cat_half_orc` | 敏捷＋4 | 敏捷＋4、智力－2 | `cat_light_landing` |
| `wolf_half_orc` | 力量＋2、感知＋2 | 力量＋2、感知＋2、智力－2 | `wolf_pack_tactics` |
| `fox_half_orc` | 敏捷＋2、感知＋2 | 敏捷＋2、感知＋2、智力－2 | `fox_agile_guard` |
| `tiger_half_orc` | 力量＋3、敏捷＋2 | 力量＋3、敏捷＋2、智力－2 | 复用 `savage_attacks` |
| `bear_half_orc` | 力量＋1、体质＋3 | 力量＋1、体质＋3、智力－2 | `bear_thick_build` |
| `bull_half_orc` | 力量＋4、体质＋1 | 力量＋4、体质＋1、智力－2 | `bull_powerful_shove` |
| `boar_half_orc` | 体质＋3、意志＋2 | 体质＋3、意志＋2、智力－2 | 复用 `relentless_endurance` |

父 race 与 subrace 修正都通过正式 `attribute_modifiers` 来源进入共享创建属性上下文。建卡预览、确认、人物属性和战斗工厂读取同一最终属性；切换亚种不重掷基础 ROLL，也不把修正烘焙回原始六维。熊的 HP 百分比来自 trait 的普通 `hp_max` 百分比池，不复制成第二条种族 HP 管线。

共同智力－2只影响读取正式最终智力的属性消费者。当前`PracticeGrowthService`计算练习成长时明确读取成员的RAW基础智力和意志，因此这项身份修正不会降低该服务的学习速度；不能从人物面板的最终智力反推练习成长已经受罚。

## 年龄、成长与授予边界

半兽人保留现有唯一 18 岁 `adult` 建卡入口。本次没有新增 racial growth profile、G 点数、自然年度或事件成长来源，也没有扩写年龄阶段、衰老属性或寿终流程。18 岁开局能力全部来自 race、subrace、trait 与种族授予技能；它们不是成熟阶段奖励。

兔裔由 `RacialSkillGrantService` 在创建时授予 1 级 `racial_rabbit_leap`。该技能 `max_level=1`，没有熟练度触发、晋升、属性成长奖励、职业或装备前置；重复创建、刷新或读档不能再发一份技能或产生等级收益。

At-will 身份技能由 `BattleUnitChargeState` 的独立 typed 技能集合表达，`RaceTraitResolver` / `AscensionTraitResolver` 从正式身份授予定义投影，`PassiveStatusOrchestrator` 每次完整刷新先清空再重建。`BattleRuntimeSkillTurnResolver` 识别该集合后不检查或消耗有限次数，AP、体力、冷却与行动门禁仍正常生效；不使用虚假的大额次数。集合随战斗 clone、read-view 和 AI mutation snapshot 传递，与有限次数一样是战斗派生态，不扩展保存协议。

## 六个 typed trait 参数

trait JSON、DTO、严格导入、validator、schema、不可变 `TraitDefinition` 和诊断 fixture 已贯通以下六个非负整数字段；缺省值均为 0：

- `jump_distance_bonus` 与 `jump_arc_height_bonus`
- `fall_damage_layer_reduction`
- `knockback_distance_bonus`
- `nearby_ally_melee_attack_bonus`
- `directional_ac_penalty_reduction`

`BattleTraitPassiveProjectionService` 对有效 trait 的每个参数取最高值，以 `trait_passive_status` 来源层投影成永久、非负面、不可驱散的战斗状态。`BattleInnateTraitRules` 是 live state 与 `BattleUnitReadView` 的共同读取入口。战斗工厂和装备投影刷新先清理该来源层再按当前有效 trait 重建，因此重复刷新不累计；通用状态 clone、detached read view 与 canonical/strict codec 继续携带相同 typed 状态事实。运行中的战斗遵守既有保存锁，不作为独立战斗存档落盘。

这些规则只按 trait 定义和值工作，运行时不按具体亚种 ID 分支。

## 八支运行时效果

### 兔裔：强健后肢与蹬地跃

`rabbit_powerful_hindlegs` 提供跳跃水平距离＋2、同距离弧高＋1。`BattleGridService` 仍拥有力量、体型、跳跃预算、取整、短跳预算重分配与弧线净空；trait 加成由 `BattleInnateTraitRules` 读入。`BattleRangeService` 同步扩大自主地面 Jump 的外层选点范围，`BattleGroundRelocationService` 使用同一加成计算实际上限和弧线，避免只扩大其中一层或重复加两次。

`racial_rabbit_leap` 是无攻击的自主地面 Jump：基础 `range_value=4`、`forced_move_distance=4`，兔裔最终两层上限均为 6；消耗 1 AP、10 体力、40 TU 冷却，不消耗 MP 或斗气。它复用正式落点、占格、屏障与弧线路障规则。`BattleRuntimeSkillTurnResolver` 与 `BattleGroundSkillValidationService` 在预览和提交前拒绝死亡、倒地或被现有禁止移动状态约束的施法者；落地后正 AP 行动的既有规则会锁定本回合剩余普通移动。Blink、Retreat、GrappleAscent、敌方推拉和 unit-target Jump 不获得这组自主跳跃修正。

### 猫裔：轻身落地

`cat_light_landing` 把真实坠落的计伤层数减少 2，最低为 0。`BattleGroundEffectService` 的地形下沉坠落与 `BattleChargeResolver.ApplyPushFallDamage` 的推落坠落在调用正式伤害链前使用该值。冲锋撞向高地或障碍物虽然复用 `ResolveFallDamageResult` 作为伤害公式，仍按碰撞原参数结算，不应用猫裔减层；trait 不改变真实高差、落点合法性或主动跳崖许可。

### 狼裔：狼群战术

`wolf_pack_tactics` 在自身占格周围 1 格存在至少一名其他、存活、同阵营且未被 `IsHardControlled` 判为硬控的单位时，为自身 `MeleeWeapon` 攻击检定提供＋2。`BattleNearbyAllyRules` 负责当前邻近资格，`BattleAttackCheckPolicyService` 把稳定来源的命中修正放入正式检定；多人不会继续叠加，远程武器、法术、豁免和直接伤害不适用。攻击投送类型按本次实际 effect（包含选中的 cast variant）解析，正式执行按各攻击发生时的位置重算。普通单位目标预览走同一命中输入；ground path-step 预览沿用既有的“初始路径上已有占格单位＋配置阶段位置”估计，不模拟碰撞或随机反应后再重算整条路径。

### 狐裔：灵活护身

`fox_agile_guard` 把本次侧面／背面已有的 AC 减罚抵消 1 点。`BattleHitResolver` 在 `BattleFacingRules` 给出的真实方向上应用 `max(方位减罚－1, 0)`：Front 仍为 0，Side 从 1 变 0，Rear 从 2 变 1。真实 `AttackSide` 不会被改写，因此背击附伤、锁向和其他 Rear 条件仍按背面成立；该值不是全局 AC＋1，也不改变正面或直接伤害。

### 虎、熊、牛与猪裔

- 虎裔直接引用既有 `savage_attacks`。只有合格的近身武器暴击伤害段追加 1 枚当前武器骰；不创造天然爪击，也不把法术、非武器骰或不满足现有距离条件的伤害段纳入。
- 熊裔的 `bear_thick_build` 提供普通 `hp_max` 百分比＋20% 和既有 `forced_move_distance_reduction=1`。HP 上限刷新不等于治疗；推拉减距继续由 `BattleForcedMoveResistanceRules` 处理，不减主动移动、传送、碰撞或坠落。
- 牛裔的 `bull_powerful_shove` 只把自身作为来源、原始距离为正的 `Knockback` 请求距离增加 1。`BattleKnockbackDistanceRules` 先加来源值，再由目标抗推和逐格通行裁剪；原始距离 0 不会凭空生成位移，WindPush、AirbornePull、Retreat、Jump 和冲锋碰撞不受影响。正式执行与 AI 控制收益读取同一请求距离规则。
- 猪裔直接引用既有 `relentless_endurance`。每战一次、在正式死亡仲裁允许时把一段合格致死 HP 伤害截到 1 HP；后续伤害段仍可致死，次数不会因 trait 刷新或治疗恢复。

## 技能栏分页

`BattleHudAdapter` 保留全部 canonical 技能槽位，不再截断第 20 项后的已知主动技能。`BattleMapPanel.SkillGrid` 以每页 20 项呈现，提供上一页、下一页和当前页码；切换单位时回到首页，当前选中项位于后续页时自动定位到对应页。1—9 快捷键仍对应首页技能。该分页使靠后授予的 `racial_rabbit_leap` 与已有技能都能通过正式战斗 UI 访问，但不改变学习、装备、费用或技能执行规则。

## 存档兼容

八支替换 `standard_half_orc` 后，owning `SaveVersion` 已从 27 升至 28。`SaveSerializer` 对版本不符返回 `save_version_mismatch`；本次不提供旧亚种别名、身份回填或旧档迁移。v28 保存当前 race/subrace 与授予技能；下次进入战斗时，工厂按当前有效身份重建 trait 被动和身份技能使用策略，不能重复累计。

## 验证状态与证据边界

2026-10-09 完成以下验证：

- `dotnet build magic.csproj --no-restore`：退出 0，0 警告、0 错误。
- 25 项定向 Godot 回归：均完成并退出 0，按输出错误与生命周期错误检查，无失败。包含半兽人身份与 trait 合同、真实身体特性、兔裔重复施放、技能分页、JSON/schema、旧版本存档拒绝，以及跳跃、推拉、方位、矮人、种族技能有限次数、相关攻击变式和 AI mutation guard。
- `run_rabbit_jump_presentation_regression.cs`：独立用户数据目录中的 1280×720 原生场景退出 0，检查正式命令的起跳、空中、落地、清理和技能第二页；保存 28 帧、30 FPS 的受控生产渲染回放并检查阶段截图。
- 两处旧测试基准已同步当前合同：HUD hover 的 `terrain_text` 字段，以及旋风斩路径事实之外合法保留的独立地面屏障阻挡反馈。后者没有修改运行时聚合规则或移除屏障反馈。

这些证据不是完整常规套件、自然玩家建卡到战斗全流程、远程 CI 或数值平衡模拟。狼裔逐段命中预览的占格／碰撞边界见上文；当前六维与特性组合尚未经过实战平衡校准。

详细的公式推导、撤回项和设计取舍保留在[半兽人动物谱系与现有玩法设计](../../proposals/progression/half_orc_race_traits_design.md)。
