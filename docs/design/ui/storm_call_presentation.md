# 唤雷术表现

`mage_storm_call` 使用 `storm_call` 动画预设和 `BattleGroundImpactPresentation`。正式命令冻结原始范围格、实际允许格、屏障裁剪格与接触点、参与单位接触前后快照、伤害与实际附加状态；展示层只消费这些 detached 事实，不重新计算范围、豁免、伤害、高地加成、护盾、死亡或状态。

## 画面与时序

法师按目标方向使用真实四向施法动作。充能阶段，法杖端汇聚细碎电丝，允许落区上方形成一整片深灰蓝雷云。`BattleStormCloudEffect` 与 `battle_storm_cloud.gdshader` 使用受播放时间驱动的三维密度采样、内部遮蔽和多尺度扰动绘制云层，替代逐格叠圆；雷击时冷光从云内透出。云层位置取允许格投影包围盒，抬高到后排角色之上，厚度不随受击单位数量叠加。恢复阶段的材质坐标沿施法方向平移并从横向裂开，使云体被放电撕散而不是原地降透明度。

释放后，一条细弱先导从云底探向选中目标。唯一接触拍只落下一道近白蓝主雷；主雷沿垂直方向贯穿云与目标中心，实际受影响单位所在格再从主雷中段引出较细侧枝，空格不再复制落雷。主回击与短促余闪共享同一次已提交接触，目标中心仅留下三条稀疏地表电弧。装饰侧枝和余闪不代表多段攻击，也不改变逐目标结算顺序。动作完成或取消后全部清理。

从聚云起，只有实际允许区的外缘格显示断开的冷蓝角线，不再绘制逐格填充色或完整菱形。`BattleStormCallRangeMarker` 使用棋盘真实格尺寸及冻结地形高度，位于地面之上、角色之下；范围不会跟随装饰特效缩放。雷击时角线略微提亮，恢复时淡出；屏障裁剪格不标记为受击范围，未释放的中断没有范围标记。节点由同一临时资源 owner 在结束或取消时清理。

默认预设在 0.580 秒释放，接触时刻为 `charge_seconds + 0.54 × flight_time_scale`，即 1.120 秒；正常结束为接触加 `impact_hold_seconds + recovery_seconds`，即 2.005 秒。未释放的真实中断在释放后 0.240 秒结束。声音复用已登记的连锁雷电 charge / arc / impact / blocked / fizzle 素材。

## 事实分支

- 云层是覆盖允许落区包围盒的气氛表现，不表示额外命中。主雷锚定距已提交目标最近的实际允许格，通常就是选中目标；中心被屏障裁掉时，主雷使用最近允许格的坐标、高度和深度，侧枝也由该焦点引出。侧枝只指向 `Targets` 中实际受影响单位的锚点；保留的 `AllowedCells` 节点只承载冻结坐标映射，空格不绘制侧枝落雷。`BlockedCells` 不出现侧枝，`BarrierContacts` 只在唯一接触拍显示实际阻断。
- 伤害、护盾和豁免字幕来自逐目标 `DamagePresentation` 与 `DamageSaveSucceeded`。
- “感电”只在目标结果包含 `shocked`、接触快照仍存活且快照确实投影该状态时显示。播放器不创建、延长或推断状态。
- 技能描述中的高地或空旷地格 10% 加成目前不由表现层补算；播放器只显示正式伤害事实。
- 真实施法中断没有范围撞击或目标受击。播放中生命/状态在唯一接触拍显示；任何阶段取消均清理临时节点并恢复已经提交的正式终态，不补播未到达的接触反馈。

## 接线与验证

`BattleAnimationTemplate` 在样式和预设模板均为 `StormCall` 时创建 `BattleStormCallPresentationPlayer`。播放器复用公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触与镜头震动组件。云 shader 从 process engine asset cache 借用，实例材质由播放器的 `NativeLeaseScope` 拥有；完成/取消先释放节点再关闭材质 lease。预览暂停和重建不会依赖 shader 全局 `TIME`。

`tests/world_map/runtime/run_storm_call_presentation_regression.cs` 从正式技能命令进入原生棋盘播放器，覆盖四向、近远距离、高低地形、豁免、护盾、击倒、屏障裁剪、真实中断、长帧和接触前后取消，并检查单次结算、TU 门控、终态恢复与资源清理。`MAGIC_STORM_CALL_CAPTURE_DIR` 保存关键帧，`MAGIC_STORM_CALL_SEQUENCE=1` 保存 East 正常释放的 40 fps 连续帧；`MAGIC_STORM_CALL_DIRECTIONS_ONLY=1` 与 `MAGIC_STORM_CALL_BRANCHES_ONLY=1` 可缩小执行范围。将截图目录设为 `%TEMP%\magic-animation\<task-id>\captures`，并按[截图保管约定](../../reviews/evidence/README.md)在复核后清理。取景及制作预览按云层额外高度留出顶部空间；原生截图显式刷新 viewport，避免终态静止后等待下一次重绘信号。
