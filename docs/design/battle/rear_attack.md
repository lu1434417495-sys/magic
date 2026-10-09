# 优先切背的切入攻击与影袭

核对日期：2026-09-19。当前实现使用朝向系统的占地中心与严格背面扇区判定。

## 内容与状态所有权

正式内容为 `data/configs/json/skills/warrior_11.json` 的 `warrior_shadow_strike`，保留 `warrior` 并增加 `rogue` 标签。`rear_attack_profile.maximum_height_delta` 经严格 JSON DTO、plain import model、canonical writer 和 projector 投影为 `CombatRearAttackDefinition`；默认高差为 1，显式 0 不被默认值覆盖。

`CombatRearAttackDefinitionValidationRules` 限定单个敌方单位、单次普通 AC 武器攻击、明确武器类型、配置射程、视线及每等级唯一有效伤害效果。拒绝其他位移/攻击 profile、变体、被动、延迟施法、连锁和 contingency 组合。运行时不按技能 ID 分派，也不新增持久战斗状态或存档字段。

## 落点规则

`BattleRearAttackRules.BuildPlan` 是执行、预览、目标合法性与 AI 的共同只读规则。

1. 目标必须存活、可受攻击且为敌方；检查装备、目标距离和视线。视线按双方占地中的格心连线检查不可通行地形与墙边，穿过角点时检查两侧边。
2. 从施术者位置搜索不超过配置距离的四邻接通道；中途可越过单位，不可越过不可通行地形、墙边、屏障边界或超出原点高差限制的地格。屏障沿用现有创建者通行规则。
3. 落点必须容纳施术者完整占地、不与其他单位重叠，并与目标占地相邻且可进行武器攻击。以双方占地中心判定攻击方位；45° 边界仍属于侧面。背面不是施放前提。
4. 在合法通道范围内按背面、侧面、正面排序，同类位置选择离原点曼哈顿距离最近者，同距离按 Y、X 排序。已在最高优先级的合法位置可原地攻击；定身时只检查当前位置，任意方位的合法相邻攻击都可用。
5. 背面被占据、墙体封住、高差超限或超出切入距离时继续寻找侧面、正面。只有不存在任何合法相邻落点时才因落点拒绝施放，原有目标、装备、视线和施放状态限制仍有效。

通道仅用于校验瞬移，不发布普通逐格移动动画，也不触发中间格的行走接触效果。目标选择距离与通道长度均受配置射程限制，不能靠技能目标在射程内而额外跳到射程外。

## 执行、预览与 AI

`BattleSkillTargetValidationService` 在扣费前拒绝无落点命令。`BattleSkillExecutionOrchestrator` 在扣费前保留计划，扣费与施法反应后由 `BattleMovementService.RearAttack` 重新验证已承诺的原点和落点，落位、发布位置变更事实，再转向目标并进入既有标准武器攻击链。目标转向不会让仍合法的落点失效，按攻击时实际方位决定加成；落位后只验证当前位置，不因新原点出现更优背面而取消攻击或瞬移第二次。位置反应使实际攻击位置失效时取消后续攻击；已支付费用与冷却不返还。命中与否均保留已经完成的落位，受击者不自动转向。

`BattleSkillPreviewService` 创建 detached 施术者副本，把副本放在落点后计算命中、伤害与屏障预览；真实单位、占位、费用、朝向及熟练度不变。`resolved_anchor_coord` 和 `target_coords` 向现有 HUD 提供落点。

`BattleAiTypedActionHelper` 要求此 profile 使用 canonical command preview。`BattleAiScoreService.Effects` 从同一落点副本估算伤害；命中直接消费预览，位置评分使用预览落点。效果缓存签名包括坐标和朝向。未增加影袭专用评分加成。

`BattleAiScoreService.Scoring` 在同一个 detached working set 中顺序预览基础段与条件追加段，追加段通过 `BattleDamageResolver` 的 `conditionalBonusOnly` 入口复用正式条件武器骰、暴击、减伤和护盾结算；完整伤害预览与紧凑 AI 预览共用这一核心，也沿用致死保护的分支续算。条件不成立时不发布伤害事件。平均骰模式逐骰组取整，1D6+1D8 的估值为 9，背击加一组 1D6 后为 13；这与未取整数学期望及 HUD 原始最小/最大区间的含义不同。

## 影袭等级与成长

匕首或短剑限定；目标距离、切入通道均不超过 3 格，高差至多 1。所有等级消耗 1 AP，冷却 80 TU。侧击沿用 AC −1，背击沿用 AC −2；所有等级的真正背击额外 +1W，W 是当前武器的一组基础伤害骰，不含武器固定加值或装备附伤。正面/侧面保留基础伤害，不保证命中或暴击。

伤害效果使用通用 `bonus_condition: target_rear` 和 `bonus_weapon_dice_multiplier: 1`。`BattleDamageBonusConditionRules` 读取攻击者与目标的真实占地中心和目标朝向；执行与 AI 的条件伤害调用传入同一来源单位，预览传入最终落点副本。追加骰复用现有条件武器伤害事件，继承本次暴击并独立经过减伤；与基础段汇总为一次技能目标结果，不另发熟练度。`BattleDamagePreviewRangeService` 在选定单目标时计入符合条件的武器骰，所示区间是未暴击、未减伤的基础骰范围。

| 等级 | 武器之外的技能伤害 | 体力 | 技能命中加值 |
|---|---|---:|---:|
| 0–2 | 1D8 | 30 | 0 |
| 3 | 1D8 | 24 | 0 |
| 4 | 2D6 | 24 | 0 |
| 5 | 2D6 | 24 | 1 |
| 6 | 2D6 | 22 | 1 |
| 7 | 2D8 | 22 | 1 |

非核心/绝对上限为 5/7；沿用通用核心与成长解锁规则。`intermediate` 成长预算 120，分配敏捷 80、力量 40。熟练度曲线为 `40,60,100,160,240,330,450`，到 5 级累计 600，到 7 级累计 1380；任务、训练和战斗评级仍按原有独立来源发放。

`damage_dealt` 消费实际 HP 伤害或护盾吸收结果，不要求背击。普通/精英/首领分别获得 1/2/3；本 profile 每次只有一个目标与一次攻击结果，基础段和背击追加段汇总后只记一次。原地攻击也有效；未命中、无实际伤害/吸收、预览和受阻施放无直接熟练度。

## 收益与熟练度节奏边界

以无固定加值的 1D6 武器、无暴击/减伤为受控算术：0–3 级非背击为 1D6+1D8，均值 8，背击为 2D6+1D8，均值 11.5；7 级分别为 1D6+2D8 与 2D6+2D8，均值 12.5/16。两者额外差值都是 3.5，不能再把通用 AC −2 重复算成另一份伤害倍率。实际收益仍受命中、暴击与独立追加段减伤影响。

假定每次行动间隔 40TU、每次激活最多施放一次、无恢复/加速/打断：80/160/320TU 半开窗口内最多 1/2/4 次。320TU、120 体力预算下低级四次消耗 120 体力、4AP，7 级四次消耗 88 体力、4AP。开放侧面/正面提高可用机会，背击增加单次收益，但不改变复施周期；同职责强度尚未校准，没有平衡通过结论。

从 0 级开始，各级累计熟练度为 `40,100,200,360,600,930,1380`。门槛目标仍为约 80–110 场的主力投入；这是设计目标，不是实测结果。假设各等级每场 1/2/4 次普通敌人有效命中，并实际领取独立评级 2/4/6 点，则每场共 3/6/10 点，到 5 级门槛约 200/100/60 场，到 7 级约 460/230/138 场。中频约 100 场满足目标，因此暂保留曲线。各等级费用改善会提高可用性，实际施放频率仍需记录校准；不能把每次施放当成有效命中。无评级且每场两次有效普通命中时到门槛为 300 场；训练和任务作为独立来源按实际入账另计，表中未计入。额外背击段不增加事件次数。

## 回归入口

- `tests/battle_runtime/skills/run_shadow_strike_facing_regression.cs`：生产内容、等级、真实执行/入账、四向背击额外骰、侧面/正面回退、未命中、全落点封堵、障碍、射程、武器、定身、大体型、固定落点重验证、只读预览和 AI 伤害/候选。
- `tests/runtime/validation/run_skill_canonical_json_schema_regression.cs`：字段集合、默认值省略、显式 0、canonical 往返。
- `tests/runtime/validation/run_skill_json_import_contract_regression.cs`：strict DTO 与 plain import graph。
- `tests/battle_runtime/runtime/run_battle_facing_regression.cs`：通用朝向与 AC 规则。
- `tests/battle_runtime/rules/run_battle_damage_resolver_preview_contract_regression.cs`、`run_battle_damage_preview_range_contract_regression.cs`：共享伤害预览与范围契约。
- `tests/battle_runtime/ai/run_battle_ai_score_input_metrics_regression.cs`：通用 AI 伤害评分。
- `tests/battle_runtime/skills/run_warrior_over_shoulder_regression.cs`：既有越肩技能行为。

专项回归不代表全套回归、原生 UI 交互或数值平衡模拟。最初查找结果与其他候选方向保留在 `docs/proposals/battle/skills/assassin_facing_optimization.md`。
