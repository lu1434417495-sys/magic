# 墓雾表现

`mage_grave_mist` 使用 `grave_mist` 动画预设和 `BattleGroundImpactPresentation`。正式命令冻结原始范围格、屏障裁剪后的允许格、真实屏障接触点、每格高度、参与单位接触前后快照、负能量伤害、豁免和实际附加状态；展示层只消费这些 detached 事实，不重新计算范围、伤害、体质/意志豁免、护盾、死亡或 `hex_of_frailty`。

## 画面与时序

法师按目标方向播放四向施法动作。蓄势时，手边的青绿魂流以四股不等宽螺旋向施法方向汇聚，并夹杂细碎冷蓝与磷绿火点。释放后，每个正式允许格建立一层稀薄、贴地的体积墓雾：`battle_grave_mist.gdshader` 在共享场坐标中采样三层湍流，对更浅的密度场做 17 步前到后积分，并沿冷蓝主光计算内部遮蔽、青绿内发光和暗紫深部阴影。相邻格使用相对目标中心的场偏移和向心方向，纹理与流向跨格连续；承载矩形降低到地表附近，透明度不会把范围染成一组方块。

体积层下方只保留很弱的不规则绿色反照、少量磷火和一至两条跨越单格边界的贴地魂丝。魂丝沿真实合法格向范围中心匍匐，接触后短暂回流，替代每格独立的放射爆发。唯一接触拍，仅对本次真实受到生命伤害、护盾吸收或状态影响的目标建立局部攀升雾丝；五股细雾从目标脚边贴身上爬，随后沉降变薄。未受影响、豁免掉状态或范围外单位不显示攀升雾。所有流动仍是同一次已提交接触的装饰，不增加命中或结算次数。

每格位置和深度来自冻结的 `AllowedCells` 高度与棋盘投影。屏障只在 `BarrierContacts` 的实际半格接触坐标产生向施法者方向回卷的魂流与“阻断”字幕；`BlockedCells` 不生成墓雾。动作完成或取消后，雾体、反照、磷火、字幕、音源和每格材质全部清理。墓雾是一次性冲击，不创建、读取或保留持续地形场。

默认预设在 0.560 秒释放，接触时刻为 `charge_seconds + 0.44 × flight_time_scale`，即 1.0352 秒；正常结束为接触加 `impact_hold_seconds + recovery_seconds`，即 2.1452 秒。真实中断在释放时刻后 0.240 秒结束。当前 charge / flight / impact / blocked / fizzle 音效槽复用已登记的 banshee_wail 幽魂素材，音调和音量由播放器下调。shader 的 `elapsed`、形成、推进、接触和消散全部由播放器 `Seek` 推进，不读取全局 `TIME`，暂停、逐帧与重放保持确定。

## 事实分支

- 地面体积载体严格按 `AllowedCells` 创建；低级半径 1、满级半径 2、射程 4/5、高差与屏障裁剪均由正式事实决定，播放器不读取技能等级反推面积。载体只承担合法裁剪，完整方形或菱形轮廓不是视觉主体。
- 逐目标生命值、护盾和负能量类型字幕来自 `BattleGroundImpactTarget` 与 `DamagePresentation`；`DamageSaveSucceeded` 为真时才显示伤害豁免提示。
- “衰弱咒”只在目标结果包含 `hex_of_frailty`、目标在接触快照中存活、且同一接触快照确实投影该状态时显示。播放器不创建状态，也不解释攻击检定惩罚或幻术豁免劣势。
- 真实中断没有范围格和目标受击。接触前取消不补播接触；接触后取消不重复结算。两种取消都会恢复正式终态并关闭本次材质 lease。
- 长帧推进被播放器限制为每次 0.040 秒，唯一接触仍可见且只应用一次；表现播放期间不推进战斗 TU。

## 接线与验证

`BattleAnimationTemplate` 在样式为 `GraveMist` 且预设模板为 `GraveMist` 时创建 `BattleGraveMistPresentationPlayer`。播放器复用公共动作队列、`BattlePresentationResources`、四向攻击帧、伤害字幕、屏障接触和镜头震动组件。shader 通过代码资产路径借用；每格 `ShaderMaterial` 由 SceneTree 域 `NativeLeaseScope` 拥有，清理顺序是先由资源组件释放临时节点及材质 borrower，再关闭材质 lease。

`tests/world_map/runtime/run_grave_mist_presentation_regression.cs` 从正式技能命令进入原生棋盘播放器，覆盖四向、低级/满级半径、近远距离、高低地形、豁免、护盾、死亡、屏障、真实中断、长帧和接触前后取消；同时检查冻结格、单次目标结算、状态字幕、无持续场、TU 门控、终态恢复和临时资源清理。

设置 `MAGIC_GRAVE_MIST_CAPTURE_DIR` 可保存各分支关键帧。设置 `MAGIC_GRAVE_MIST_SEQUENCE=1` 时，仅为 East 向正常释放保存 40 fps 正常速度连续帧；`MAGIC_GRAVE_MIST_DIRECTIONS_ONLY=1` 与 `MAGIC_GRAVE_MIST_BRANCHES_ONLY=1` 可分别只运行四向或结果分支。该入口是 1280×720 受控生产渲染场景，不等同自然玩家流程、4K、性能或全量回归证据。
