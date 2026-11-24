# 战斗播放公共组件

这些组件只操作正式播放器中的临时视觉状态，输入仍来自已冻结的动作事实。它们不访问战斗运行时、不重新结算伤害，也不推进 TU。

持续霜地与沙尘另由棋盘拥有的 `BattleTerrainFieldPresentationController` 维护，消费 `BattleTerrainFieldVisualSnapshot`，独立于短动作队列；接触、刷新、隐藏重建与到期边界见[三种地面技能与持续控制场](../battle/ground_trio_control_fields.md)。

## 临时节点与资源

`BattlePresentationResources` 由一次播放持有。`Add` 将节点加入表现层并登记所有权；`Track` 登记已经挂在角色下面的临时特效。结束或取消时先停音、清除音频和材质借用、移除节点，再释放本地材质 lease。重复释放安全。

火球和雷电继续使用带预设的构造方式，借用配置中的素材并保留音源数量限制、静音和暂停处理。近战、蓄力重击、连击和路径旋斩使用节点所有权部分；各自的音效时机、音高、音量和短音淡出仍由原播放器编排。

## 人物姿态与反馈

`BattlePresentationBodyPose` 保存借用的站立贴图、位移、缩放、旋转、倾斜、翻转、原始颜色以及左右脚点。`Capture` 只在正式快照或攻击朝向投影后记录新的站姿；`Restore` 在动作换帧、下一份状态投影和取消时恢复。它不改变 token 的格位、HP、存活或防御朝向。

连击与路径旋斩共用该组件。连击的后仰使用 `LeanAroundFeet`，保持素材标定的地面点固定；角色的动作帧和脚点由既有 `BattleUnitAttackFrames` / `BattleUnitWhirlFrames` 与棋盘接线提供。恢复后再应用最终快照，所以中途取消不会把已结算的角色位置或朝向倒回动作开始时。

`BattlePresentationHitFeedback` 共用基于原色的闪白和基于原透明度的死亡淡出。连击与旋斩各自保留原有反馈色彩、后仰方式、强度与时间曲线。死亡、复活和是否隐藏仍由播放器根据当前事实决定；组件不持有额外的存活状态。

## 地面单次接触播放器基类

`BattleGroundImpactPresentationPlayerBase` 是消费 `BattleGroundImpactPresentation` 的播放器基类，对应单体法术的 `BattleUnitSpellPresentationPlayerBase`。基类拥有：参与者登记与前 / 接触 / 后快照映射、施法朝向与攻击帧、释放 → 唯一接触 → 结束时间线与时钟钳制、shader 材质 lease、屏障效果去重与"阻断"飘字、接触时的血量 / 姿态投影、目标飘字、受击后仰 / 闪色 / 死亡淡出、震屏与音效，以及取消或结束时复原最终状态。`DurationSeconds` 已进入 `IBattleActionPresentationPlayer` 接口由全部动作播放器统一提供，预览工具 `BattleAnimationPreviewPlayback` 直接读取接口属性，不再按具体类型 switch。测试读取的 `CastFacing`、`AppliedUnitCount`、`VisualCellCoords`、`ContactTime`、`UsesAttackPoses` 也由基类提供。

各技能用 `BattleGroundImpactTiming` 写明自己的接触延迟、施法姿势阈值、施法倾身、受击后仰 / 闪色 / 淡出速率、四段音效、震屏波形及必要的朝向 / 帧过滤 / 飘字选项，基类同时提供 `UpdateCasterPose`、`UpdateTargetHitFeedback`、`DescribeTargetResult`、`OnTargetImpacted`、`OnUnitImpactApplied`、`BarrierCaptionPosition`、`ResolveImpactShake` 等可选覆写点。子类只负责创建效果节点、按 `BattleGroundImpactFrame` 驱动它们，以及必要的材质或自定义姿态处理。

目标飘字默认由 `DescribeResult` 生成：未命中 → 伤害 → 护盾 → 生效（可按 `IncludeStatusOnlyResultLabel` 关闭）→ 免疫 → 抵消；附注依次为暴击、伤害同时被护盾吸收的部分、豁免结果、接触快照上仍可见的状态（`BattleStatusSemanticTable.GetDisplayLabel`）。已死亡目标和接触时已不可见的状态不计入"生效"；需保留既有专有状态文案的播放器通过 `DescribeTargetResult` 覆写。

已迁入：全部 47 个单次地面接触播放器（含原有 14 个、后续收敛的 32 个独立地面播放器与共享 20 项有机材质的 `BattleOrganicBurstPresentationPlayer`，全部 67 项地面回放轨迹基线零差异通过）。`Battle*PresentationPlayer` 与 `Battle*Effect` 按 `scripts/ui/battle_presentation/{ground_impact,unit_spells,actions}/` 子目录归档。仅多阶段状态机驱动的 `BattleFireballPresentationPlayer` 保持独立实现 `IBattleActionPresentationPlayer`。

## 地面播放器回放轨迹基线

`tests/battle_runtime/presentation/run_ground_impact_playback_trace_regression.cs` 用制作预览的样例事实在正式棋盘上按 1/120 秒固定步长回放每个产生地面单次接触事实的预览种类，每种覆盖伤害、豁免、护盾、击杀、屏障阻挡、施法中断、北向高差和无攻击帧施法者（倾身后备路径）八个分支。每个种类的轨迹存为 `tests/battle_runtime/presentation/fixtures/ground_impact_trace/<种类>.trace` 文本：

- 可读事件：音效请求（来源、音效类型、音量、音高）、阶段切换、唯一接触帧、飘字主文本与附注、结束帧，以及播放器的接触时刻与总时长。
- 每 0.25 秒一段的状态哈希：人物 token 子树、效果节点子树、飘字、震屏后的画布变换；节点记录可见性、颜色、层级、材质类型、变换、贴图路径、文本，以及游戏脚本节点的值字段（Seek 输入、阶段、种子、色调等）。结束后再记录一次复原状态的哈希。

基线默认逐行比对，差异会报出所在分支、行号和期望 / 实际值。`MAGIC_GROUND_TRACE_RECORD=1` 重录基线（同一进程连放两次，不一致则拒绝写入）；`MAGIC_GROUND_TRACE_KINDS` / `MAGIC_GROUND_TRACE_EXCLUDE` 选择种类；`MAGIC_GROUND_TRACE_DUMP_DIR` 把每个采样帧的完整状态写到外部目录，供逐字段比对。新增地面种类没有基线时测试失败，需要录制后提交。迁移播放器时，基线应在迁移前从旧实现录制；只有确认差异全部属于预期改动后才重录。

轨迹要求回放确定：效果种子只能来自冻结事实（格位、坐标等），不能使用 `StringName.GetHashCode()`、实例 ID 或运行时随机数。音效通过 `BattlePresentationPlaybackOptions.SoundRecord` 观察；它只记录 `BattlePresentationResources.Play` 收到的请求（静音和 headless 也记录），不改变实际播放。

## 时间事件

`BattlePresentationEventCursor<T>` 持有一份固定的、有序事件副本。事件时间必须有限、非负且非递减；相同时间的事件保留声明顺序。`AdvanceTo` 一次消费所有已跨过的边界，不重复执行已消费事件，回调中的重入不会打乱顺序；取消后不再执行剩余事件。

- 连击声明每段的开始、接触和完成事件；前段完成与后段开始同刻时，仍先完成前段。
- 路径旋斩声明每步的边界反应、移动开始和接触事件；零移动时间的阶段仍按原顺序消费。

画面采样独立于事件推进。长帧可以跨过多个接触，仍只展示正式事实；临时音效与特效继续使用原播放器的过期抑制。倒退预览需要从同一事实重建播放器，不逆向触发事件。火球和雷电原有的接触停顿与逐跳可见帧策略保留，不改用连击的时间策略。

## 伤害类型飘字

`BattleDamagePresentation.From` 从本次已结算的 `AttackEffectResolutionResult.DamageEvents` 按 `DamageTagKind` 聚合生命伤害和护盾吸收量，并冻结为只读分量。单次接触动作在动作事实中携带该值，连击、贯穿、范围和链式动作则逐接触携带。播放器只将该值交给 `BattleDamageCaption`，不从技能名称、动画颜色或当前武器反推伤害类型。

`BattleDamageCaption` 保留统一的血条顶部锚点、字号、描边和上浮轨迹。单一类型的生命伤害数字按类型配色，附注显示中文类型名：物理斩击 / 穿刺 / 钝击为浅色，力场为紫色，火焰为橙色，寒冰为青色，闪电为黄色；负能量、心灵、光耀、雷鸣、魔法、强酸和毒素也有各自的配色和文字。类型名让玩家无需只凭颜色辨认。

混合伤害的合计保持中性色，附注列出各类型的实际生命伤害和护盾吸收量；不会将合计伪装为某一种类型。没有造成伤害的免疫分量不改变其他有效分量的颜色。纯护盾吸收的主数字为青蓝色，附注仍保留来袭类型；未命中、免疫和阻断等无正伤害结果保持中性。已有暴击、减伤、状态和护盾说明继续显示。

制作预览显式声明样例类型，生产捕获始终来自真实伤害事件。只有前后快照差值、没有对应伤害事件的路径接触 / 反应提示及屏障穿越累计提示保持中性，不猜测为物理伤害。类型样例和冻结合同的聚焦入口为 `tests/battle_runtime/rendering/run_battle_damage_type_caption_regression.cs`；力场矛专项同时检查正式命令到实际飘字的链路。

## 验证入口

- `tests/battle_runtime/presentation/run_battle_presentation_components_regression.cs`：事件顺序、重复采样、重入、取消、非法时间、姿态恢复、脚点固定、反馈原色、挂在角色下的临时节点清理和地面接触飘字口径。
- `tests/battle_runtime/presentation/run_ground_impact_playback_trace_regression.cs`：全部地面单次接触预览种类的音效、时序、飘字、受击反馈、效果状态、震屏与复原基线。
- `tests/world_map/runtime/run_combo_strike_presentation_regression.cs`：正式命令逐段血量、卡帧、当前十种外观四方向、站姿恢复和取消。
- `tests/world_map/runtime/run_whirlwind_presentation_regression.cs`：正式路径、零步/阻断/推挤、角色帧与脚点、卡帧和取消。
- 近战、蓄力重击、火球、雷电、参与者和预览专项分别保护共享资源组件的现有消费者。
