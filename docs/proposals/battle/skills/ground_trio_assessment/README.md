# 三技能提案的算术证据

日期：2026-09-26。所有参数均为待批准的作者方案；当前生产技能没有据此改变。

`parameters.json` 保存三项完整0–7级表和熟练度曲线；`input.json` / `result.json` 是60个有界算术案例；`mastery.json` 保存保留升级结余、分阶段练习频率的培养估算。没有运行 BattleSim、canonical 新机制探针或游戏内新方案。

## 时间基准核对

全局 `2026-09-15.1` 基准预检返回 `baseline_stale`、退出2，变化文件为 `BattleTimelineDriver.cs` 和 `BattleRuntimeSkillTurnResolver.cs`；没有把这个结果当作数值通过，也未改全局基准。

随后只读核对五个基准owner：`ActionCadenceContentRules` 的普通阈值40TU/粒度5TU未变；`BattleUnitActionClockState.AdvanceAndConsumeThresholds` 累加进度并扣阈值；`BattleUnitCooldownState.AdvanceTo` 只扣真实经过的TU；当前 `BattleTimelineDriver.CollectTimelineReadyUnits`（约370–416行）经TemporalStatusService推进个人行动时钟，跳过静滞/读条；`BattleRuntimeSkillTurnResolver.ConsumeTurnCooldownDelta`（约1559–1610行）仍在turn timer路径按currentTU惰性扣冷却，`AdvanceTimeStasisFrozenTimers`（约2265行）冻结个人冷却anchor。新反应预算/状态维护分支不被本次普通即时、无静滞假设使用。

据此冻结本目录的 `2026-09-26.ground-trio-static-timing` 基准。它只支持静态核对后的普通行动日程，不声称原生时序测试或全局基准升级。以后源码变化必须由工具报stale；生成脚本不重算指纹消除该报告。

## 运行与范围

```powershell
python -X utf8 docs/proposals/battle/skills/ground_trio_assessment/build_assessment.py
```

本次退出0、`status=arithmetic_only`，60个案例。自动检查三项均有8个等级、7段熟练曲线、相邻等级有参数提升、TU为5的倍数。

统一固定160MP、每次激活3AP、无回复或其他MP支出，最多每激活施放一次；中心40TU行动、320TU观察，另有20/30TU与80/160/320TU探针。伤害仅使用D6均值、目标伤害豁免失败、无抗性/护盾/溢出的作者假设；三目标是明确占位假设，不按覆盖格总数计伤害。新地面持续阶段没有额外伤害。

沙暴收益以固定射线始终穿区、每40TU一次攻击、命中率35/60/85%、命中伤害10的普通独立D20算术比较 `p-p²`；排除优势、既有劣势、特殊骰/幸运、暴击、敌人走位及死亡。它不是重写正式命中算法，不能代替未来canonical运行。

冻雾场地覆盖时间只表示可用窗口，未把覆盖自动算成敌方行动损失。移动价值另用路径费用例子说明。友军通过/射击代价、破甲前置技能支出、敌人移出范围、场地被替换或屏障裁剪均须由实施后的固定原生探针测量，不能在这些算术结果中扣一次就宣称完整战斗平衡。

当前没有 `docs/reviews/skill_power/` 已校准同职责锚点。参考的火球、冷霜回响、熔爆与幻身术只提供现行机制/设计结构，不充当价格表。全部结果保留 `requires_role_anchor_comparison`。
