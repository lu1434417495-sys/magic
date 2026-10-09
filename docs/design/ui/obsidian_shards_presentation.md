# 黑曜石碎群表现

`mage_obsidian_shards` 使用 `obsidian_shards` 动画预设与 `BattleGroundImpactPresentation`。正式命令冻结原始范围、屏障裁剪后的允许格、逐目标穿刺伤害、豁免、护盾、死亡、破甲条件是否成立以及接触前后参与者快照。展示层只消费 detached 事实，不计算范围、伤害、护甲收益或状态。

## 视觉和时序

法师按目标方向使用正式四向施法帧。充能阶段，法杖端聚拢细小黑玻璃碎屑，允许落区出现稀疏擦痕。释放后，整片落区按照地图投影方向形成斜向推进的低位碎刃前缘：格内碎刃使用各自冻结的地形高度，但开始时间由整片落区在施法方向上的投影位置决定，因此画面呈现一股连续横扫，而不是每格同时长出一撮整齐尖塔。

碎刃轮廓保持贴地。主体由不规则黑色玻璃断面、烟褐矿物夹层、冷白锐边反光和细小内部裂纹组成；运动阶段伴随地表刮痕和低矮砂尘，接触后碎片向前滚落并逐渐沉降。程序绘制使用锯裂外轮廓、多面断口、贝壳状断口纹与软接触阴影，不复用晶簇突刺的紫色直立晶柱轮廓，也不靠圆环代表主体。`battle_obsidian_shards.gdshader` 再以每格绘制节点的局部坐标叠加微粗糙、烟褐杂质和不规则浅裂纹；各格 seed 打散重复，局部坐标使纹理在棋盘平移和缩放时仍固定于碎片表面。材质时间与阶段由 `Seek` 显式传入，不读取 `TIME`、`SCREEN_UV` 或相机矩阵。最高刃尖控制在人物身体下部，地面节点位于对应格绘制深度附近，伤害字幕继续锚定血条上方，避免遮住人物和生命信息。

当前预设在 `0.480` 秒释放。播放器的横扫段为 `0.420 × flight_time_scale`，因此默认唯一接触时刻是 `0.900` 秒；正常结束时刻为接触加 `0.055` 秒停顿与 `1.000` 秒恢复，即 `1.955` 秒。真实未释放分支在 `charge_seconds + 0.240`，即 `0.720` 秒结束。声音复用已登记的 `energy_slash_*` 槽位并降低音高，形成玻璃刮擦和石片坠地的质感；没有新增素材文件。

## 事实和清理

- 每个 `AllowedCells` 条目创建一个绘制画布，并按冻结高度与逐格深度定位；整体 sweep delay 根据所有允许格在正式投影方向上的相对位置计算。`BlockedCells` 不出现碎刃，真实 `BarrierContacts` 只在同一个接触拍产生反弹碎片与阻断字幕。
- 所有碎刃、砂尘、裂痕和落地碎屑共用一次 ground-impact contact，只是该次接触的分层表现，不代表多段攻击。逐目标生命、护盾和死亡在接触时同步 `UnitsAtImpact`，动作结束或取消后投影 `UnitsAfter`。
- 当前正式机制是一次 `physical_pierce` 伤害，全部等级半径为 1。主伤害对已有破甲目标应用当级条件倍率，`BonusConditionMet` 驱动“破甲联动”字幕；不施加 marked，不新增破甲或额外割裂段。
- 技能描述中的“目标带有 armor_break 时追加 40% 割裂伤害”当前没有对应 effect/runtime 事实。播放器不检查既有 `armor_break`、不追加伤害、不制造流血或额外接触，也不把装饰碎片解释为割裂结算。
- 接触前取消不补播伤害反馈；接触后取消保留已提交终态。完成、取消和棋盘清理会释放黑曜碎刃、砂尘、屏障碎片、字幕、音频与震屏，并恢复正式人物姿态、朝向、颜色、生命和可见性。

## 接线与验证

`BattleAnimationTemplate` 在 ground-impact 样式为 `ObsidianShards` 且预设模板为 `ObsidianShards` 时创建 `BattleObsidianShardsPresentationPlayer`。播放器复用公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触和镜头震动组件。程序绘制由 `BattleObsidianShardsEffect` 拥有，不读取运行时状态。每个允许格的局部 `ShaderMaterial` 由播放器的 `NativeLeaseScope` 持有；完成或取消时先释放绘制节点，再关闭材质 lease。

`tests/world_map/runtime/run_obsidian_shards_presentation_regression.cs` 使用正式命令、冻结事实与生产播放器，检查四向、距离、高差、豁免、护盾、死亡、屏障、中断、取消和临时清理。新版检查真实破甲联动字幕、一次主伤害接触和固定半径 1。已执行的版本、命令、退出码和原生证据以当次验收报告为准；该入口是 1280×720 受控场景，不等同自然玩家流程、4K 或全量测试。

设置 `MAGIC_OBSIDIAN_SHARDS_CAPTURE_DIR` 保存阶段 PNG；`MAGIC_OBSIDIAN_SHARDS_SEQUENCE=1` 为 East 向正常释放保存 40 fps 连续帧。`MAGIC_OBSIDIAN_SHARDS_DIRECTIONS_ONLY=1` 与 `MAGIC_OBSIDIAN_SHARDS_BRANCHES_ONLY=1` 分别限制为四向或结果分支。构建、专项原生运行、截图和序列检查必须由共享工作区的集成者串行执行。
