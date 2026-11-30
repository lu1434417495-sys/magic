# 重压塌陷表现

`mage_gravity_sink` 使用 `gravity_sink` 动画预设和现有 `BattleGroundImpactPresentation`。正式命令冻结原始范围、实际允许格、屏障裁剪、逐目标伤害、护盾、豁免、状态及接触前后参与者快照。展示层只消费这些 detached 事实，不计算范围、伤害、豁免、控制、位移或高度变化。

## 画面与时序

法师按目标方向使用四向施法帧。充能阶段，允许格地表逐渐开裂、碎石微悬；释放末段轻微预沉，唯一接触拍触发地块快速向下塌落。相邻格共享角点沉降深度，形成中心深、边缘浅的连续临时盆地；只在允许格集合外缘绘制坑壁断面，内部用破碎地表、土层明暗和低矮尘浪突出下沉深度，碎石向共同中心下坠。紫色能量仅作辅助。真实受击者的身体短暂压低后恢复，接触时同步正式生命、护盾、死亡、屏障和状态事实。

`gravity_sink` 预设的释放时刻为 0.520 秒，接触时刻为 `charge_seconds + 0.58 × flight_time_scale`，即 1.100 秒；正常结束时刻为接触加 `impact_hold_seconds + recovery_seconds`，即 1.930 秒。真实中断在释放时刻后 0.240 秒结束。五个音效槽复用已登记的 `energy_slash_*` 素材，以较低音高播放形成沉重吸力，不新增音频资产。

## 事实与清理

- 每个程序特效只对应一个 `AllowedCells` 条目，并按其冻结高度定位；`BlockedCells` 不绘制重力场，屏障仅在真实 `BarrierContacts` 接触拍反馈。
- 临时坑壁、下移地块和碎石共享一次 ground-impact contact，不产生多段结算。凹陷只属于临时绘制，身体下压只修改可恢复的 sprite pose；正式单位坐标和地形高度均不变，收势或取消后清除。
- 同高度、四邻接的允许格形成一个连续绘制片区，各角点围绕片区中心收拢，保持邻格接缝连续；高差或屏障断开的片区单独绘制，窄片区减小下沉深度。外缘断面使用由亮到暗的土层渐变，并拆成防退化三角面。下移面跨越原地砖深度带，因此特效按下移中心跨越的绘制行动态排序，接触参与者临时抬高两个绘制行，兼顾原地砖遮挡与前景角色可读性；结束和取消仍通过正式 pose 投影恢复排序。坑面在恢复前半段保持不透明，后半段淡出。
- 当前正式机制是钝击伤害，并在高等级按事实附加 `marked`。技能描述中的“移动力-1”没有对应 slow/rooted 事实；播放器不得显示减速、定身或持续控制。只有逐目标接触快照仍存活且确实含 `marked` 时，字幕才显示“标记”。伤害类型字幕继续读取 `DamagePresentation`。
- 取消、结束或场景清理会释放重力场、碎石、波纹、字幕、音频和震屏，恢复正式站姿、朝向、生命与可见性。接触前取消不补播命中反馈；任意阶段取消都恢复已经提交的真实终态。

## 接线与验证

`BattleAnimationTemplate` 在 ground-impact 样式为 `GravitySink` 时创建 `BattleGravitySinkPresentationPlayer`。播放器复用公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触与镜头震动。

`tests/world_map/runtime/run_gravity_sink_presentation_regression.cs` 从正式技能命令进入 delta 和原生棋盘播放器，覆盖四方向、0 级半径、近远距离、高低地形、豁免、护盾、击倒、屏障、真实中断、接触前后取消和长帧。它检查 AllowedCells、单次接触、真实 `marked`、禁止伪造 slow/rooted、位置与高度不变、TU 门控、终态恢复和资源清理。这是受控生产渲染场景，不是自然玩家旅程。

设置 `MAGIC_GRAVITY_SINK_CAPTURE_DIR` 保存阶段 PNG；`MAGIC_GRAVITY_SINK_SEQUENCE=1` 为 East 向正常释放保存 40 fps 正常速度帧序列。`MAGIC_GRAVITY_SINK_DIRECTIONS_ONLY=1` 与 `MAGIC_GRAVITY_SINK_BRANCHES_ONLY=1` 分别限制为四向或结果分支。将截图目录设为 `%TEMP%\magic-animation\<task-id>\captures`，并按[截图保管约定](../../reviews/evidence/README.md)在复核后清理。

