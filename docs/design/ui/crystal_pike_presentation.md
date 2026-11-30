# 晶簇突刺表现

`mage_crystal_pike` 使用 `crystal_pike` 动画预设和 `BattleGroundImpactPresentation`。正式命令冻结原始范围格、实际允许格、屏障裁剪及接触点、参与单位接触前后快照、伤害与实际附加状态；展示层只消费这些 detached 事实，不重新计算范围、豁免、伤害、护盾或标记。

## 画面与时序

法师按目标方向使用四向施法动作。蓄势时，实际 `AllowedCells` 上出现青紫色放射裂纹；释放后，半透明尖锐晶簇从各格冻结高度急速破土，在唯一接触拍同步投影生命、护盾、击倒、屏障及状态事实。恢复阶段晶簇碎成短命棱片并完全消散。视觉以地面裂纹、竖直尖刺和向外碎片为主，不留下永久地形或冰壳。

晶簇按根部深度排序，每格包含 3 根主晶、4 根副晶、8 根小晶及 10 块底座碎晶。晶体使用多棱柱身与短尖顶，正面、暗侧面和紫色折光面有独立纵向透光渐变，配合亮棱、窄高光带和内部菱形折光。最高主晶位于后排或侧边，主体以青蓝色为主，避免同色长三角覆盖人物。数量只属于装饰，不增加命中或伤害段数。

`crystal_pike` 默认预设释放时刻为 0.480 秒，接触时刻为 `charge_seconds + 0.34 × flight_time_scale`，即 0.820 秒；正常结束时刻为接触加 `impact_hold_seconds + recovery_seconds`，即 1.585 秒。未释放的真实中断在释放时刻后 0.240 秒结束。charge / flight / impact / blocked / fizzle 五个音效槽复用已登记的寒冰系素材，不新增音频资产。

## 事实分支

- 晶簇只为 `AllowedCells` 创建，并按每格冻结高度定位；`BlockedCells` 不生长晶簇，`BarrierContacts` 在唯一接触拍显示真实阻断。
- 伤害与护盾字幕使用逐目标 `DamagePresentation`，保持真实 `physical_pierce` 类型；豁免提示只来自 `DamageSaveSucceeded`。
- “标记”只在目标结果包含 `marked`、接触快照仍存活且快照确实投影该状态时显示。
- 当前正式技能只有一次穿刺伤害及等级 3 起的 `marked`。技能文案提及的冰冻目标碎裂没有独立运行时结算事实，因此播放器不伪造冰冻、碎裂或第二次伤害。
- 真实施法中断没有范围撞击和目标受击。接触前取消不补播命中反馈；任意阶段取消都恢复已经提交的真实终态。
- 生产内容的 0～6 级为半径 1，7 级为半径 2；画面逐格消费正式范围事实，不自行推断等级。

## 接线与验证

`BattleAnimationTemplate` 在样式为 `CrystalPike` 时创建 `BattleCrystalPikePresentationPlayer`。播放器通过公共动作队列、`BattlePresentationResources`、四向攻击帧、统一伤害字幕、屏障接触和镜头震动组件播放，并在完成或取消时恢复人物姿态、正式朝向、生命显示和存活可见性。

`tests/world_map/runtime/run_crystal_pike_presentation_regression.cs` 从正式技能命令进入原生棋盘播放器，覆盖 0 级半径 1、7 级半径 2、四向、近远距离、高低地形、豁免、护盾、击倒、屏障裁剪、真实中断、长帧和接触前后取消。它检查范围事实、接触前后生命显示、真实标记、单次目标结算、TU 门控、终态恢复与临时资源清理；这是受控运行时场景，不是自然玩家旅程。

设置 `MAGIC_CRYSTAL_PIKE_CAPTURE_DIR` 可保存各分支阶段 PNG。设置 `MAGIC_CRYSTAL_PIKE_SEQUENCE=1` 时，仅为 East 向正常释放保存 40 fps 正常速度连续帧；其他方向和分支保存蓄势、上冲、接触、恢复及结束关键帧。`MAGIC_CRYSTAL_PIKE_DIRECTIONS_ONLY=1` 与 `MAGIC_CRYSTAL_PIKE_BRANCHES_ONLY=1` 可分别只运行四向或结果分支。将截图目录设为 `%TEMP%\magic-animation\<task-id>\captures`，并按[截图保管约定](../../reviews/evidence/README.md)在复核后清理。
