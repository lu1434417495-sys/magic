# 力场矛动画

`mage_force_lance` 使用 `sequential_lance` 模板和 `force_lance` 命名预设。四向法师动作聚成蓝紫色半透明长矛；同一支矛从前一接触点继续飞向下一目标。每段独立展示实际命中、暴击、护盾吸收与免疫；落空当场消散，不展示未执行的后续攻击。

画面由青白矛芯、紫蓝透明刃面、柔和光晕和渐隐轨迹组成。聚形跟随实际法杖焦点，发射后按冻结路线前进；命中使用短促定向光芒和压缩波，护盾、落空、遇阻与友方截停各自保留不同的收尾。特效采用普通透明混合保留冷色色相，角色受击闪光固定在短脉冲内衰减。

## 正式数据链

生产技能仍由 `data/configs/json/skills/mage_02.json` 导入。本次只增加 `animation_profile_id`，伤害、射程、目标数、消耗、成长和熟练度保持原定义。

`BattleSequentialLineHitRules` 在原有计划中冻结 typed 停止原因和终点。战场边界 / 屏障边界取实际被拒绝的相邻格交界，友方或非敌对单位在其前方半格停止。该元数据不改变合法性、目标收集或结算。

`BattleSkillExecutionOrchestrator.SequentialLineHit` 在支付后创建 `BattleSequentialLancePresentationCapture`。通用结算入口把屏障或攻击结果交给 capture，每个实际执行段保存目标接触前后快照；参与者以 Prelude、BeforeContact、Contact、Landing、Terminal 保存反应和最终状态。未执行目标不成为接触。

`BattleSequentialLancePresentation` 经公共动作队列交给 `BattleSequentialLancePresentationPlayer`；`BattleSequentialLanceEffect` 只绘制聚形、长矛、接触和碎散。播放器不读取 runtime、不重算目标、命中、路径、伤害或 TU，结束与取消恢复冻结的最终状态并清理瞬时节点和音源。

## 制作与验证

动画预览中的“力场矛”复用正式播放器，可调整四向、距离、高差、1–3 个目标及伤害 / 护盾 / 击倒 / 落空 / 暴击 / 阻断 / 中断样例。预览事实是制作样例，正式命令覆盖由专项回归提供。

相关入口：

- `tests/battle_runtime/skills/run_mage_force_lance_regression.cs`：已有规则、等级、命中续行与预览 / AI 回归。
- `tests/world_map/runtime/run_force_lance_presentation_regression.cs`：正式命令、冻结事实、逐段显示、原生画面与资源清理。
- `scripts/dev_tools/BattleAnimationPreview.cs`：预览面板；`data/configs/json/presentation/battle_animations.json`：可调表现参数。

`sequential_lance` 是无图集的程序绘制模板，声音槽为 charge / flight / impact / blocked / fizzle，引用引擎资源目录中现有法术和投射音效。模板仅支持具有 `sequential_line_hit_profile` 的立即魔法伤害内容，由 `BattleSequentialLanceContentRules` 和表现预设加载器检查资格。
