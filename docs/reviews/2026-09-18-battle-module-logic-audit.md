# 战斗模块不合理代码逻辑审计（点时）

> 状态：点时审计，非实现真相。仅记录阅读代码得到的结论，未改动任何运行时逻辑。
> 审计日期：2026-09-18
> 范围：`scripts/systems/battle/`（513 个 `.cs`，约 207k 行）及其直接依赖
> （`scripts/player/progression/ActionCadenceContentRules.cs`、`UnitBaseAttributes`、
> `scripts/systems/battle/fate/`、`scripts/systems/content/skills/` 的相关校验器）
> 关联文档：`docs/design/battle/action_cadence.md`、`status_vulnerability.md`、
> `status_tick_advance.md`、`counterattack_system.md`

阅读方式：先按设计文档建立预期口径，再逐个核对实现；每条结论都给出可复现的
调用链而不是模式匹配命中。`catch` 吞异常、除零、浮点等值比较、自比较条件这几类
常见缺陷在本模块中没有命中——所有 `catch` 都是清理后原样重抛，所有除法都有
`Count == 0` / `<= 0` 前置守卫。因此下面的条目集中在**语义层面的不合理**：
同一规则的两份实现、只读查询里的副作用、预览与结算口径不一致、以及只在内容
导入期被守住、运行时不再设防的不变量。

---

## P1 — 真实逻辑缺陷

### 1.1 带权网格上用 FIFO BFS 求路，且首次出队即返回

`scripts/systems/battle/runtime/BattleMovementQueryService.cs:1427`（`FindPath`）

```csharp
var frontier = new Queue<Vector2I>();          // 1427：FIFO
...
if (current == destinationCoord)               // 1438
{
    List<Vector2I> path = ReconstructPath(previous, fromCoord, destinationCoord);
    return PathSearchResult.Success(path, bestCosts[destinationCoord], visitedCount); // 1441
}
```

移动代价**不是**均匀的：`BattleTerrainRules.GetUnitMoveCost`（`BattleTerrainRules.cs:156`）
对浅水返回 2、流水返回更高，再叠加地形效果与状态的 `move_cost_delta`
（`BattleMovementService.GetMoveCostForUnitTarget:413`）。在带权图上用 FIFO 队列
配合"发现即入队、改进即重入队"是 SPFA，`bestCosts` 最终会收敛，但
**在终点第一次出队时就返回**并不安全：终点会按 BFS 层数（步数）而不是按代价
被弹出，此刻 `bestCosts[destinationCoord]` 可能还不是最优值。

失败场景（数字为**进入代价**，四邻接）：

```
y=0:  S   3   3   3   D
y=1:  1   1   1   1   1
```

直行 4 步 = 3+3+3+1 = **10**；经 y=1 绕行 6 步 = **6**。终点在第 4 个 BFS 层就入队
并出队，函数返回代价 10 与那条贵的路径；绕行的松弛还排在队列后面，永远不会被采用。

> 注：四连通网格是二分图，同一对起终点的所有路径长度必须同奇偶，所以"3 步 vs 6 步"
> 这类反例不成立——本条初版写错，2026-09-19 更正。

影响面：`resolve_current_turn_path_target`（`:989`）是"按本回合移动力沿路径走到能
走到的最远格"的入口，其唯一调用者
`BattleAiQueryService.GetCurrentTurnPathToBestAnchor`（`:311`）会对每个候选锚点各求
一次路，再**按 `Cost` 最小挑锚点**（同代价比 `Path.Count`）。所以后果不止"少走几格"：

- 被抬高的代价会让 AI **选错锚点**；
- 更糟的是，若贵路径的第一步就超出本回合移动力，落点等于原点，会被 `:360` 的
  `candidate.TargetCoord == actor.GetAnchorCoord()` 过滤**直接丢弃该锚点**，
  进而选别的目标、回退普通战斗或原地等待。

三个生产调用点在 `BattleAiObjectiveActionEvaluator.cs`：`:235` NodeOperation、
`:374` Control、`:435` Escape/Escort/Intercept。其中 Control 是
`priorities = { opposingOccupancy, Neutral, Contested }` 逐层 `return first`
（`:296`），**层级优先顺序不受影响，但错误寻路既可能改变层内选择，也可能因该层返回
`null` 而使高优先级层被错误跳过**（`:302` 继续尝试下一层）。

同文件里 `FindNearestDistanceBandPathCost`（`:1492`）、`:1862`、`:1998` 以及
`BattleGridService.ResolveUnitMovePathTyped` 都正确使用了 `PriorityQueue` / 堆，
只有 `FindPath` 和 `CollectReachableAnchors`（`:432`）用普通 `Queue`。
`CollectReachableAnchors` 没有提前返回，SPFA 会收敛，所以结果正确（只是
`coords.Contains` 是 O(n)）；`FindPath` 的提前返回是真缺陷。

同文件里 `FindNearestDistanceBandPathCost`（`:1492`）用的是 `g + h` 的 A*（`:1536`），
不是纯 Dijkstra；可借用的是它"以存储的 g 跳过过期条目"的写法，而非优先级公式。

处置（2026-09-19）：已改为按 `(总代价, 步数)` 字典序的 Dijkstra，并以 `(Y, X)`
把同优先级的出队顺序全序化（`PriorityQueue` 不保证同优先级稳定性）。次级键与上层
`GetCurrentTurnPathToBestAnchor` 的 `Path.Count` 比较对齐。等价性上有两处**不**保持：
`invalid_move_cost` 因终点判断先于邻居检查，触发情况可能**双向**变化（原本会撞到的
非正代价边可能被提前返回避开，反之亦然）——这是对违约输入的行为，不属于需要保持的
合同；`VisitedCount` 从"每次出队"变为"settled 节点数"，仅影响
`MovementReachabilityResult.VisitedCount`，无决策消费。性能未测量：展开节点集合双向
变化，不能断言量级不变。

---

### 1.2 连击逐段伤害倍率有两份实现，结果在深段与非法输入上不一致

- 结算侧：`scripts/systems/battle/rules/BattleRepeatAttackEffectRules.cs:26`
  （`RuntimeParameters.GetStageDamagePercent`），由
  `runtime/BattleRepeatAttackResolver.cs:938` 使用。
- 预览/AI 侧：`scripts/systems/battle/core/BattleRepeatAttackStageSpec.cs:244`
  （`ResolveStageDamageMultiplierPercent`）+ 构造函数 `:61` 的钳制，由
  `rules/BattleHitResolver.cs:160`、`rules/BattleAttackCheckPolicyService.cs:289`
  使用。

```csharp
// BattleRepeatAttackEffectRules.cs:26 —— 无下限
int percent = 100;
for (int stage = 0; stage < stageIndex; stage++)
    percent = percent * FollowUpDamageMultiplierPercent / 100;
return percent;

// BattleRepeatAttackStageSpec.cs:244 —— 乘数与结果都钳到 >= 1
int normalizedMultiplier = Mathf.Max(followUpMultiplierPercent, 1);
for (...)
    percent = (int)Math.Clamp((long)percent * normalizedMultiplier / 100L, 1L, int.MaxValue);
// 构造函数 :61 再来一次
stage_damage_multiplier_percent = Mathf.Max(stageDamageMultiplierPercent, 1);
```

差异：
- `FollowUpDamageMultiplierPercent = 30` 时，结算侧 100→30→9→2→**0**（第 5 段起
  完全不造成伤害），预览侧 100→30→9→2→**1**（永远保底 1%）。
- `FollowUpDamageMultiplierPercent = 0` 时，结算侧第 2 段起为 0，预览侧为 1。

`BattleRepeatAttackEffectRules` 的文件头注释写的是"执行、预览与 AI 评分共用这一份
规则"，但实际有两份。`StageGuard`/`REPEAT_ATTACK_PREVIEW_STAGE_GUARD` 都是 32，
所以深段是可达的（`stop_on_miss` 在内容侧可以关闭）。

建议：删掉其中一份。若保底 1% 是设计意图，把钳制搬进
`BattleRepeatAttackEffectRules.GetStageDamagePercent` 并让 `StageSpec` 调用它；
若允许衰减到 0，则去掉 `StageSpec` 的两处 `Max(..., 1)`。

---

### 1.3 只读查询里掷 d20：AI 威胁估算不确定，且会偷走测试掷骰队列

`scripts/systems/battle/rules/BattleTemporalStatusService.cs:110-131`

```csharp
private static int? ResolveTemporalProgressModifierRatePercent(BattleUnitState unitState, bool actionProgress)
{
    BattleTemporalProgressModifierReadView selected = unitState?.GetSelectedTemporalProgressModifierTyped(actionProgress);
    if (selected == null) return null;
    int roll = RollTemporalProgressD20();        // :122 —— 掷骰
    ...
}
```

`GetActionProgressRatePercent`（`:64`）读起来是个 getter，实际每次调用都掷一次
d20 做豁免检定。调用者有两类：

- `runtime/BattleTimelineDriver.cs:388` → `ConsumeActionProgressGain`：时间线推进，
  每步一掷，属于设计内的行为。
- `ai/BattleAiScoreService.Guard.cs:313` → `ResolveThreatReadyInTu`：**纯只读的
  威胁预估**，用来算"这个威胁还有多少 TU 就能行动"。

后者的后果：
1. 同一局面下 AI 对同一个威胁的评估在两次调用间会变化（rate 随机），打分不可复现；
2. `RollTemporalProgressD20`（`:133`）在测试模式下从静态队列
   `_forcedTemporalProgressRollsForTests` 出队，AI 评估会把时间线本该拿到的
   受控掷骰消耗掉，使回归结果依赖调用顺序；
3. `GetActionProgressRatePercent` 与 `GetCastProgressRatePercent` 各自独立掷骰，
   同一个 modifier 同时影响两条时钟时会得到两个互不相关的结果。

触发条件是单位持有装备来源的 temporal progress modifier（否则 `selected == null`，
不掷骰），所以现阶段影响面受内容限制，但机制本身不成立。

建议：把"本步的 rate"在时间线推进时**求值一次并落到单位状态/本步缓存**，
只读查询读缓存；或给只读路径一个不掷骰的 `Peek` 版本（用期望值或保守值）。

---

### 1.4 连击指数惩罚在深段整数溢出，惩罚会翻成命中加成

`scripts/systems/battle/core/BattleRepeatAttackStageSpec.cs:138`

```csharp
if (exponential_penalty)
    return (int)Mathf.Pow(2, penalizedStageIndex) * follow_up_attack_penalty;
```

`Mathf.Pow` 返回 `float`。`stage_index` 的上界是 `StageGuard = 32`，所以
`penalizedStageIndex` 可达 31，`Mathf.Pow(2, 31) = 2147483648f` 超出 `int` 范围。
C# 中 unchecked 上下文里把越界浮点转 `int` 的结果未定义，x86 上通常得到
`int.MinValue`，再乘 `follow_up_attack_penalty` 二次溢出，结果不可预测。

该返回值走到 `BattleHitResolver.BuildSkillDefinitionAttackCheck` 的
`situationalAttackPenalty`（`BattleHitResolver.cs:412`），最终参与
`requiredRoll = AC - ... + situationalAttackPenalty`。**一个负的惩罚就是命中加成**：
深段不再是"必定失手"，而可能变成"必定命中"。

即使不溢出，2^20 级别的惩罚本身也只是"一定失手"的冗余表达。

建议：用 `long` 做中间计算并钳到一个有意义的上界（例如
`Math.Min(penalty, ATTACK_CHECK_TARGET)`），或把指数惩罚的段数上限与 `StageGuard`
一起收紧；同时把 `Mathf.Pow` 换成整数位移。

---

### 1.5 命中率预览与结算口径不一致（Halfling Luck、context 劣势）

`scripts/systems/battle/rules/BattleHitResolver.cs`

**(a) 天然 1 重投不进预览。** 结算路径在掷出 d20 后调用
`_resolve_natural_one_trait_reroll`（`:920` 附近），由 `TraitTriggerHooks.OnNaturalOne`
驱动 Halfling Luck（`TraitTriggerHooks.cs:46,104`）重投整颗 d20。
但预览侧 `BuildFateAwareAttackCheckPreview`（`:1549` 起）只建模了
gate die、crit threshold、fumble low end 与优/劣势
（`_compute_d20_attack_success_rate_basis_points`），完全不含重投。
持有 Halfling Luck 的单位实际命中率高于 HUD 显示值（约多出
`1/20 × P(重投命中)`），AI 也按低估值打分。

**(b) context 注入的劣势不进预览，且显式 `false` 会静默取消状态劣势。**

```csharp
// 结算：:1310 附近
if (attack_context.HasIsDisadvantage) return attack_context.IsDisadvantage;   // 覆盖
return battleState.IsAttackDisadvantage(source_unit, target_unit);

// 预览：:1542
bool isDisadvantage = battle_state.IsAttackDisadvantage(active_unit, target_unit); // 只有这一路
```

预览看不到技能/装备通过 `AttackContext` 注入的劣势；反过来，结算里
`HasIsDisadvantage` 是**完全覆盖**而不是"或"，一个显式的 `IsDisadvantage = false`
会把 `BattleState` 层面本该生效的劣势抹掉。这两个方向都不对称。

建议：(a) 把重投按"`P(fumble 或 miss)` × `P(重投成功)`"并入
`_compute_d20_attack_success_rate_basis_points`，或在预览文案中明示未计入；
(b) 预览复用 `_resolve_attack_disadvantage`，并把 context 的语义明确为"叠加"
还是"覆盖"（覆盖的话至少要有一条日志）。

---

## P2 — 不变量只在内容导入期被守住，运行时不设防

### 2.1 `MaxTemporalProgressRatePercent` 在运行时声明却从不使用

`scripts/systems/battle/rules/BattleTemporalStatusService.cs:25`

```csharp
// 内容侧允许的最大行动速率，由 ActionCadenceContentRules 从最快阈值与粒度推导。
internal const int MaxTemporalProgressRatePercent = ActionCadenceContentRules.MaxTemporalProgressRatePercent;
```

全仓库对这个常量的引用只有一处，而且是测试
（`tests/battle_runtime/runtime/run_action_threshold_floor_breakpoint_regression.cs:60`）。
同一个文件里 `:130` 的 `return Math.Max(ratePercent, 0);` **只有下限没有上限**。

真正设防的是内容导入校验器
`scripts/player/progression/equipment_abilities/EquipmentAbilityBindingValidator.cs:430`
（`EQA_TEMPORAL_PROGRESS_MODIFIER_RATE_TOO_HIGH`）。任何绕过该校验器构造
modifier 的路径（sim / 运行时构造 / 未来新增来源）都会直接把超限速率送进时间线。

而超限的后果不是"更快"，而是**丢行动**，见 2.2。

建议：`ResolveTemporalProgressModifierRatePercent` 的返回值改为
`Math.Clamp(ratePercent, 0, MaxTemporalProgressRatePercent)`，把常量从"文档"
变成"运行时闭合"。

### 2.2 `AdvanceAndConsumeThresholds` 用 `bool` 吞掉多余行动

`scripts/systems/battle/core/BattleUnitActionClockState.cs:55-71`

```csharp
_actionProgress += progressGain;
bool crossedThreshold = false;
while (_actionProgress >= positiveThreshold)   // :65 循环消耗
{
    _actionProgress -= positiveThreshold;
    crossedThreshold = true;                  // 但只回报"有没有"
}
return crossedThreshold;
```

`while` 明确地把多次跨阈值都扣掉了，返回值却只是一个 bool——单步内第二次
应得的行动被静默丢弃。`docs/design/battle/action_cadence.md` §4 承认并接受了
这条边界，并用 `FLOOR = 10 TU` + 内容校验把速率封在 200%（断点是 201%）。

问题在于这是一条**隐式**契约：代码本身没有任何断言或注释指向那份文档，
维护者调低 `MinDerivedActionThresholdTu` 或新增一条加速来源就会静默丢行动
（现存最强的 `sands_time_pack` 是 200%，只差 1 个百分点）。

建议：返回 `int`（跨越次数）并让调用方显式处理 >1 的情况，或者在
`while` 里对第二次跨越 `GameLog.Error` / 断言，把"丢行动"从静默变成可观测。

### 2.3 战利品数量倍率整数下取整，小幅加成等于无效

`scripts/systems/battle/runtime/BattleEquipmentAttackModifierResolver.cs:1234-1238`

```csharp
multiplierPercent = Math.Max(multiplierPercent * multiplier.Payload.MultiplierPercent / 100, 0);
...
return entry.WithQuantity(Math.Max(entry.Quantity * multiplierPercent / 100, 1));
```

- `Quantity = 1`（装备、稀有掉落的常态）配 `multiplierPercent = 150` →
  `1 * 150 / 100 = 1`，"+50% 掉落"对绝大多数掉落项**完全没有效果**，且不产生任何日志。
- `Math.Max(..., 1)` 让 `multiplierPercent = 0`（意图是"不掉落"）仍然掉 1 个。
- 多个倍率按整数逐个复合（`* p / 100`），每步截断累积误差：两个 133% 得到 176% 而不是 177%。

建议：改成"整数期望 + 余数"或 basis points 累计（与本模块其它地方
`expectedDamageBasisPoints` 的做法一致），把小数部分转成一次概率性进位；
并把"0% = 不掉落"和"floor 1"这两种语义分开表达。

### 2.4 AI 的移动代价回退到另一套规则

`scripts/systems/battle/ai/BattleAiContext.cs:634-649`

```csharp
if (move_cost_callback != null)
    return move_cost_callback.Invoke(target_unit_state, target_coord);
if (grid_service != null && state != null)
    return grid_service.GetUnitMoveCost(state, target_unit_state, target_coord);  // 只有 base_terrain
return 1;
```

权威口径是 `BattleMovementService.GetMoveCostForUnitTarget`（`:413`）
= `base_terrain` + 地形效果 `move_cost_delta` + 状态 `move_cost_delta`。
`BattleGridService.GetUnitMoveCost`（`:1123`）**只读 `cell.base_terrain`**。

生产环境里 `move_cost_callback` 是接好的
（`BattleRuntimeModule.cs:382` → `_movementCommandService._get_move_cost_for_unit_target`），
所以线上一致。但一旦 callback 为 null（sim / 单测 / 未来新入口），AI 会**静默**
低估被减速单位与地形效果区域的移动代价，规划出付不起的移动。
`return 1` 这条兜底同样是静默的。

同类问题：`BattleGridService.ResolveUnitMovePathTyped:1285` 先算一次
`GetUnitMoveCost`，紧接着若 `move_cost_provider != null` 就整个覆盖掉——
既白算（在 A* 内层循环里还带 footprint 遍历 + `GetCell`），又留着一条
口径不同的默认分支。

建议：让 `BattleGridService`/`BattleAiContext` 在缺少 provider 时**失败**而不是
换一套规则；或者把"base terrain only"这条口径彻底删掉，全部收敛到
`GetMoveCostForUnitTarget`。

### 2.5 反击：0% 概率仍然扣费；只有 `candidates[0]` 有机会

`scripts/systems/battle/runtime/BattleCounterattackSystem.cs`

```csharp
BattleCounterattackCapability capability = candidates[0];     // :143
var key = new BattleCounterattackDedupeKey(fact.ActionId, fact.AttackerUnitId, fact.DefenderUnitId);
if (!_dedupe.Add(key)) return;                                // :148 —— 按 (action, 攻方, 守方) 锁死
```

**(a)** 排空时的顺序是 eligibility → `TryCommitCounterattackAttemptCostTyped`
（原子扣反应充能 + 体力）→ chance roll，而 `chancePercent <= 0` 直接
`chancePassed = false`。也就是说一个 0% 概率的反击能力，每次挨到近战攻击都会
**白扣一次反应充能和体力**。`docs/design/battle/counterattack_system.md` 明确写了
"chance 失败仍消耗 attempt 成本；0%/100% 不调用共享 chance RNG"，所以这是有意为之，
但"0% 能力持续抽干体力"作为设计结果值得复核。

**(b)** 捕获时只取优先级最高的 `candidates[0]`，去重键是
`(ActionId, attacker, defender)`。排空时若这个 capability 因为武器族/精确武器类型/
盾牌等第 9 步复核失败，**同一次逻辑攻击里其它候选 capability 永远不会被尝试**——
去重键已经占位。文档只承诺"按稳定优先级选择候选"，没有说明是否应该回退。

建议：(a) 把 0%/100% 的短路移到扣费**之前**（0% 直接视为无机会，不产生 attempt）；
(b) 明确"不回退"是契约的话，在去重键或注释里写清楚。

---

## P3 — 一致性、可维护性与可观测性

### 3.1 同一个空 damage tag，一处 fail-open 一处 fail-closed

`scripts/systems/battle/rules/BattleDamageResolver.Mitigation.cs`

```csharp
private bool StatusAppliesToDamageTag(...)          // :422
{
    if (statusEntry == null || damageTag == "") return true;   // :427 —— 无标签时"适用"
    ...
}

private static bool ShouldBypassMitigationTier(...)  // :388
{
    if (normalizedDamageTag == "" || ... ) return false;       // 无标签时"不可穿透"
    ...
}
```

同一次 `ResolveMitigationTierResult` 调用中，空标签让"标签限定的减伤/免疫"生效，
同时让"穿透该减伤"失效——两者叠加的结果是"无标签伤害被任何标签免疫完全挡住，
且无法穿透"。

当前不可达：直接伤害路径在 `ResolveDamageOutcome`（`DamageOutcome.cs:124`）对空
标签 fail-closed 返回 `BuildInvalidDamageTagOutcome`；时间线路径
（`BattleDamageResolver.cs:2209`）空标签时干脆不调用 mitigation。所以这是潜在
不一致而非现行缺陷，但两个相邻函数对同一输入给出相反的保守方向，属于易踩的坑。

顺带确认：`mitigation_bypass_damage_tags` 与 `mitigation_bypass_tiers` 必须成对出现
这一点，内容校验器是守住的
（`SkillDefinitionDamageEffectValidator.cs:256`，"requires both"）。

### 3.2 detached 预览把 required units 克隆了两次

`scripts/systems/battle/rules/BattleDetachedPreviewState.cs:56-72`

`Create` 先遍历 `sourceState.GetUnitsTyped()` 给**所有**单位 `DuplicateForPreview()`
（`:56`），随后又对 `requiredUnits` 再克隆一遍并 `SetUnit` 覆盖（`:66`）。
当 source/target 本来就在 `sourceState` 里（正常情况），这两个单位被深复制两次，
第一份立即被丢弃。

调用方 `BattleDamagePreviewWorkingSet.CreateDetached` 的注释写的是
"Performance contract: clone each unit once for the whole multi-effect preview
sequence"——实现与自己声明的契约相悖。`BattleUnitState.DuplicateStateCore`
（`core/BattleUnitState.cs:1898`）要复制 attribute snapshot、装备、几何、
状态表等十几个子状态，不是廉价操作，而预览在 AI 打分里是热路径。

建议：先克隆 `requiredUnits` 并记下 id，通用遍历时跳过这些 id。

### 3.3 非 fate-aware 的命中率文案对非零幸运不准

`scripts/systems/battle/rules/BattleHitResolver.cs:1797`（`_compute_hit_rate_percent`）

```csharp
for (int roll = 1; roll <= 20; roll++)
    if (_is_attack_roll_success(roll, required_roll)) successCount += 1;
return successCount * 5;
```

只考虑 `required_roll` + 天然 1/20，**不含** `CalcFumbleLowEnd`（低幸运时可达 3，
即 2、3 也算大失败）与 `CalcCritThreshold`（高幸运时 16+ 无视 AC 直接暴击命中）。
这个值被写进 `BuildSkillDefinitionAttackCheck` 的 `hitRatePercent` /
`successRatePercent` / `previewText`（`:425-441`）。

正常流程会再经过 `BuildFateAwareAttackCheckPreview` 覆盖成 fate-aware 值，
但任何直接消费 `BuildSkillDefinitionAttackCheck` 结果的入口都会拿到并展示
一个对非零幸运单位偏差明显的数字（低幸运偏高，高幸运偏低）。

建议：把非 fate-aware 的字段改名为 `baseHitRatePercent` 并**不**填
`previewText`，强制调用方走 fate-aware 入口。

### 3.4 同一规则在 `BattleUnitState` / `BattleUnitReadView` 两个重载中整段复制

`scripts/systems/battle/rules/BattleExecutionRules.cs:78-129`

`ResolveThreshold` 的两个重载逐行相同，只有取属性的方式不同
（`GetAttributeValue(unit, HpMax)` vs `unitView.GetAttributeValue(HpMax)`）。
`hpFloor` / `rawThreshold` / `cap` 三行算术各出现两次。

这是本模块广泛存在的形态（`BattleGridService.GetUnitMoveCost` 也有
`BattleUnitState` 与 `BattleUnitReadView` 两份、`BattleFateAttackRules.IsAttackCritLocked`
两份）。1.2 的连击倍率分裂就是这种复制在演化中失同步的实例——所以这一条
不是纯风格问题。

建议：把算术抽到一个只吃 `(int skillLevel, int targetMaxHp, params)` 的私有纯函数，
两个重载只负责取值。

### 3.5 缺少 battle state 时静默返回"天然大失败"

`scripts/systems/battle/rules/BattleHitResolver.cs:1161-1168`

```csharp
protected virtual int RollBattleD20(BattleState battle_state)
{
    if (battle_state == null) return NATURAL_MISS_ROLL;   // = 1
    battle_state.NextAttackRollNonce();
    return TrueRandomSeedService.RandiRange(NATURAL_MISS_ROLL, NATURAL_HIT_ROLL);
}
```

绑定错误（`battle_state == null`）被翻译成一个**合法的游戏结果**：天然 1、
自动失手，低幸运下还会直接进 critical fail 分支。这类错误应该抛异常或走
`GameLog.Error`（本文件在 `BuildSkillDefinitionAttackCheck` 里对缺失
`armor_class` 就是这么做的，`:378`），而不是伪装成掷骰结果。

同一处还有：`NextAttackRollNonce()`（`core/BattleState.cs:326`）递增了一个计数器，
但随机数来自 `TrueRandomSeedService`，**nonce 完全不参与取数**。它只被
`_get_attack_roll_nonce_text`（`:1962`）写进日志文本和 AI mutation snapshot。
`BattleState.seed` 也被 detached 预览复制（`BattleDetachedPreviewState.cs:30`），
容易让人误以为战斗掷骰是可复现的；实际可复现性只来自
`TrueRandomSeedService.ConfigureDeterministicForTests`。建议把 nonce 的注释
写清楚它是审计计数器而非随机源。

### 3.6 `CalcCritGateDieSize` 无内部溢出保护，且劣势分支造成幸运档位平台

`scripts/systems/battle/fate/FateAttackFormula.cs:13-19`

```csharp
public static int CalcCritGateDieSize(int effectiveLuck, bool isDisadvantage)
{
    int growthSteps = Math.Max(0, -effectiveLuck - 3);
    if (isDisadvantage && effectiveLuck <= -5 && growthSteps > 0)
        growthSteps -= 1;
    return D20Size << growthSteps;
}
```

**(a)** `20 << growthSteps` 在 `growthSteps >= 27` 时溢出成负数。目前安全**只**因为
调用方都先钳过 `UnitBaseAttributes.EffectiveLuckMin = -6`
（`UnitBaseAttributes.cs:32`，`growthSteps <= 3`，骰面 160）。这个纯函数自己没有
任何保护，把 `EffectiveLuckMin` 调到 -30 以下就会静默返回负骰面，
而负骰面会让 `critGateDie > 20` 与 `critGateDie == 20` 两个判定同时失败
（`BattleFateAttackRules.cs:23,33`），结果是**暴击彻底消失**而不是报错。

**(b)** 劣势时 `growthSteps -= 1` 是在"减小"大成功门骰（门骰越小越容易掷满）。
配合"劣势取两骰较小值"，净效果仍然是劣势更差，所以这是一次补偿而非反转。
但补偿的门槛是硬编码的 `effectiveLuck <= -5`，产生一个不连续的平台：

| effectiveLuck | 无劣势 P(门骰暴击) | 有劣势 P(门骰暴击) |
|---|---|---|
| −4 | 1/40 | 1/1600 |
| −5 | 1/80 | 1/1600 |
| −6 | 1/160 | 1/6400 |

即**在劣势下，幸运 −4 与 −5 的暴击率完全相同**，幸运这一点差异凭空消失。
需要确认这是刻意的档位设计还是 off-by-one。

顺带：`CalcCombatLuckScore`（`:29`）里 `(int)(positiveFaithLuck / 2.0)` 是
浮点除再截断，等价于 `positiveFaithLuck / 2`，没必要引入浮点。

### 3.7 用 `0` 同时表示三种语义

`scripts/systems/battle/ai/BattleAiMoveToRangeActionEvaluator.cs:2023-2054`

`ResolveCurrentTurnPathMoveCost` 返回 `0` 表示：
(1) 路径长度 ≤ 1（不需要移动）、(2) 移动预算不足（`return 0`，`:2043`）、
(3) `moveTarget` 不在路径上（落到末尾 `return 0`）。调用方无法区分"免费"和"做不到"。

对照同文件 `ResolveCurrentTurnPathTargetImpl`（`:1987`）在预算耗尽时是 `break`
并返回已能到达的最远格，两个函数对同一情形的处理方向不同。

建议：返回 `bool TryResolve(out int cost)`，或用 `-1` 表示不可达。

### 3.8 状态到期时不写回 `duration`

`scripts/systems/battle/rules/BattleStatusSemanticTable.cs:931`

```csharp
int remainingDuration = Mathf.Max(previousDuration - elapsedTu, 0);
if (remainingDuration <= 0)
    return new BattleStatusDurationAdvanceResult(true, true);   // 没有写 statusEntry.duration = 0
```

正常路径上调用方会立刻擦除状态，所以看不出问题。但
`BattleStatusDurationRules.Advance`（`:64`）有一条**不擦除**的分支：体型覆盖状态
到期时，如果格位被占导致体型恢复失败，`shouldEraseStatus = false`，状态留在单位上，
`duration` 保持在到期前的旧正值。行为上没有卡死（下一次推进会再判定为 Expired
并重试恢复），但 HUD / 快照会一直显示一个过时的非零剩余时长。

建议：`remainingDuration <= 0` 时先 `statusEntry.duration = 0` 再返回。

---

## 复核过但未发现问题的部分

为界定审计范围，以下路径经逐行核对后认为口径自洽，记录在此避免重复审计：

- **易伤（double 档）翻倍链**：`double` 档在 `ResolveDamageOutcome` 阶段只记录不生效
  （`DamageOutcome.cs:292`），由 `ApplyPostSaveVulnerability`
  （`SaveBranch.cs:32`）在豁免之后统一翻倍一次。主段、附加段、装备附伤、
  时间线伤害（`BattleDamageResolver.cs:2249`）、预览双分支
  （`Preview.cs:625,702,1485`）全部经过同一函数，无漏翻也无重复翻倍，
  与 `docs/design/battle/status_vulnerability.md` 的 `7 → 3 → 6` 口径一致。
- **`WithSaveResult` 的事件字段同步**：`DamageOutcomeResult.WithResolvedDamage`
  （`DamageOutcome.cs:26`）同时写 `Event.ResolvedDamage` 与 `ResolvedDamage`，
  无豁免分支也会走到，不存在"事件里是旧值"的问题。
- **`MarkDead()` 与致死拦截的先后**：`MarkDead` 只是 `Hp = 0`
  （`BattleUnitCombatResourceState.cs:117`），`IsAlive` 由 HP 派生（`:86`），
  任何 `SetCurrentHp(>0)` 都能复活。所以 `BattleDamageResolver.cs:2641` 里
  "先 MarkDead 再 TriggerLastStand"不会阻断后续的
  `ResolveFatalIntercept`（该函数也不做前置 `IsAlive` 检查）。
- **护盾吸收取整**：`DamageApplicationProjection.Project`（`:38-51`）对 capacity
  与 drain 都用 `Math.Ceiling`，方向一致，`< 100%` 与 `> 100%` 效率都自洽。
- **`advance_status_ticks` 计划与提交**：`BattleStatusTickAdvanceRules`
  的来源筛选、跨来源共享 `max_ticks`、`ConsumeTick` 先前移 anchor 再造成伤害、
  `int.MaxValue` 溢出守卫，均与 `docs/design/battle/status_tick_advance.md` 一致。
- **`CollectReachableAnchors`**：虽然用 `Queue`（`:432`），但没有提前返回，
  SPFA 会收敛到正确代价。
- **`mitigation_bypass_*` 成对性**、**`TargetVector` 直线技能的斜向目标**
  （`BattleGroundSkillValidationService.cs:953` 已拒绝）等，内容校验器都已闭合。
- **除零与异常吞没**：本模块所有除法都有 `Count == 0` / `<= 0` 守卫
  （`BattleSaveResolver.cs:683`、`PhantasmalKillExecutionRules.cs:370`、
  `BattleSimReportBuilder.cs:290` 等），所有 `catch` 都是清理后 `throw;` 原样重抛。

---

## 建议的处理顺序

1. **1.1**（AI 寻路返回非最短路）——单点修改，`Queue` → `PriorityQueue`，收益最直接。
2. **1.2 / 1.4**（连击倍率两份实现）——合并到一份，顺手补一条预览与结算一致性回归。
3. **1.3 / 2.1 / 2.2**（时序速率）——把 rate 求值搬出只读查询并在运行时钳上限，
   三条是同一块逻辑。
4. **1.5**（预览口径）——决定"预览是否承诺包含 trait 重投"，再决定改代码还是改文案。
5. 其余按 P2 → P3 顺序处理；3.4 这类重复实现建议在动到相关文件时顺手收敛。
