# 冰雹阵表现

`mage_hail_storm` 使用 `hail_storm` 动画预设和 `BattleGroundImpactPresentation`。正式命令在目标地格释放后冻结原始范围格、实际允许格、屏障裁剪格与接触点、参与单位接触前后快照、伤害与实际附加状态；展示层只消费这些 detached 事实，不重新计算范围、攻击检定、豁免、伤害、护盾、击倒或减速。

## 画面与时序

法师按目标方向使用四向施法动作。充能阶段，一整片有明暗褶皱和冰核反光的薄冰云悬在允许区上方；它由一次施放持有，使用 `battle_hail_cloud.gdshader` 的深度密度积分和偏置光照，不再为每格重复绘制云团。云宽取允许区投影包围盒，厚度固定为约 1.35 格宽，位置高于后排地面，避免把云铺成贴地雾层。释放后，允许格沿疏密不同的雨带落下大小不一的棱角重冰，按下落进度平方加速。接触后的碎冰有短暂弹跳、滑移、暗面与落地阴影；薄雾弱于实体冰屑。所有装饰仍共享唯一接触拍，不代表多段攻击，也不改变正式逐目标结算顺序。接触拍同步生命、护盾、击倒、屏障与状态事实。结束或取消后清除云材质 lease、重冰和碎屑，不留下永久地面或冰封外壳。

`hail_storm` 当前预设释放时刻为 0.560 秒，接触时刻为 `charge_seconds + 0.62 × flight_time_scale`，即 1.2296 秒；正常结束时刻为接触加 `impact_hold_seconds + recovery_seconds`，即 1.9046 秒。未释放的真实中断在释放时刻后 0.240 秒结束。charge / flight / impact / blocked / fizzle 五个音效槽复用已登记的寒冰音效素材。

## 事实分支

- 地面特效只为 `AllowedCells` 创建，按各格冻结高度定位；`BlockedCells` 不落冰雹，`BarrierContacts` 在唯一接触拍显示实际阻断。
- 伤害与护盾数字使用逐目标 `DamagePresentation`，保持真实寒冰伤害类型。豁免提示只来自 `DamageSaveSucceeded`。
- “减速”只在目标结果包含 `slow`、接触快照仍存活且快照确实投影 `slow` 状态时显示。播放器不显示冰封，不延长 slow，也不创建持续地面。
- 真实施法中断没有范围撞击和目标受击；冰雹阵当前正式内容没有法术大失败保护配置，展示不会为它虚构该分支。接触前取消不提前投影结算，接触后取消恢复已经提交的终态。

## 接线与验证

`BattleAnimationTemplate` 在样式为 `HailStorm` 时创建 `BattleHailStormPresentationPlayer`。播放器通过公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触与镜头震动组件播放，并在完成或取消时恢复人物姿态、正式朝向、生命显示和存活可见性。

`tests/world_map/runtime/run_hail_storm_presentation_regression.cs` 从正式技能命令进入原生棋盘播放器，覆盖四向、近远距离、高低地形、豁免、护盾、击倒、屏障裁剪、扰咒箭真实中断、长帧和接触前后取消。它检查范围事实、接触前后生命显示、真实 slow、单次目标结算、TU 门控、终态恢复与临时资源清理；这是受控运行时场景，不是自然玩家旅程。

设置 `MAGIC_HAIL_STORM_CAPTURE_DIR` 可保存各分支阶段 PNG。设置 `MAGIC_HAIL_STORM_SEQUENCE=1` 时，仅为 East 向正常释放保存 40 fps 的正常速度连续帧；其他方向和分支只保存充能、下落、接触、恢复及结束关键帧。`MAGIC_HAIL_STORM_DIRECTIONS_ONLY=1` 与 `MAGIC_HAIL_STORM_BRANCHES_ONLY=1` 可分别只运行四向或结果分支。
