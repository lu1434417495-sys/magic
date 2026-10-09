# 箭雨表现

`archer_arrow_rain` 使用 `arrow_rain` 动画预设和 `BattleGroundImpactPresentation`。战斗运行时在单个地面锚点释放后冻结原始格、可见格、屏障接触点、单位接触前后快照与逐目标武器攻击结果；展示层只消费这些 detached 事实，不重算范围、攻击检定、伤害、护盾或压制时间。

低等级制作样例对应一个 `square2_corner` 的 2×2 四格分布；6 级起的完整范围对应 `radius: 1` 的 3×3 九格。正式范围仍由运行时与实际选中的施放变体决定，预览中的“低级 4 格 / 高级完整范围”只是可重复的制作夹具。

每个真实目标的 `HasAttackRoll`、`Hit` 与 `Critical` 由 GroundImpact target 事实携带。命中、未命中、暴击、护盾、击倒和屏障分别依这些结果和实际屏障接触播放；箭雨没有豁免样例。短暂留在地面的残箭只是瞬时画面，不代表 `arrow_rain_suppression` 的剩余 TU，也不创建、延长或修改该地形效果。

`BattleArrowRainPresentationPlayer` 由 `BattleAnimationTemplate` 在样式为 `ArrowRain` 时选择。它沿公共动作队列播放，使用 `arrow_rain` 预设的 charge / flight / impact / blocked / fizzle 音效槽；完成或取消后由播放器清理临时节点并重投影冻结终态。

已释放动作的 release 时刻为 `charge_seconds`，接触时刻为 `charge_seconds + 0.58 × flight_time_scale`，结束时刻为接触时刻加 `impact_hold_seconds + recovery_seconds`。当前 `arrow_rain` 默认预设因此为 0.480 / 1.060 / 1.955 秒；未释放的失败样例在 release 后 0.240 秒结束。接触时一次性投影所有冻结目标与屏障结果，普通命中轻震，存在真实暴击时增强震动。

制作工具的“箭雨”默认弓箭手，支持四向、距离（最小 2 格）、目标地形高度、目标数与两种覆盖样例。取景会为高空箭轨额外保留上方空间。它生成的是制作事实，不能当作正式命令、命中或伤害回归。

验证入口：

- `tests/battle_runtime/skills/run_archer_arrow_rain_presentation_facts_regression.cs` 通过正式技能命令验证四种角落分布、完整范围、武器结果、屏障裁剪与冻结高差。
- `tests/world_map/runtime/run_arrow_rain_presentation_regression.cs` 从正式命令与 delta 进入原生棋盘播放器，检查四向、高差、接触前后血条、终态姿势、门控、取消和资源清理；这是受控运行时场景，不是自然玩家旅程。
- 原生运行第二个入口时设置 `MAGIC_ARROW_RAIN_CAPTURE_DIR` 可保存四向与完整范围的 60 fps 连续帧，以及结果分支关键帧。`MAGIC_ARROW_RAIN_SAMPLE_ONLY=1` 只跑 East 的四格 / 九格样片；`MAGIC_ARROW_RAIN_BRANCHES_ONLY=1` 只补录落空、暴击、护盾、击倒和屏障。
