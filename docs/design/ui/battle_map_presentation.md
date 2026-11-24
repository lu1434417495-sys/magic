# 战斗地图呈现

更新日期：2026-09-20

## 展示边界

影缝及锁向攻击的 detached 接触快照、临时人物朝向、固定防御标记、逐步移动事实和解除松线反馈见[锁向与影缝](../battle/facing_lock.md)。

`BattleMapPanel` 把地图容器的逻辑尺寸换算为物理像素 SubViewport；3840 × 2160 全屏使用 1920 × 1080 的 HUD 逻辑画布，棋盘继续按原生物理像素绘制。相机缩放与鼠标拾取共同消费 `BattleBoardRenderProfile` 的格子尺寸、高度步长和表面形状。

棋盘只消费 detached `BattleBoardRenderSnapshot`，地形、通行、目标合法性和单位战斗状态仍由 runtime 拥有。以下样式不改变格子坐标、占位、存档或输入信号。

## 战场优先的 HUD 布局

- `MapFrame` 和物理 SubViewport 铺满战斗面板；`TopBar` / `BottomPanel` 为透明布局容器。资源、状态和技能栏高度不再回写地图边界，因此它们变化时不改变棋盘分辨率和相机焦点。空白布局区域忽略鼠标，实际操作面板、按钮和技能滚动区拦截自己的输入。
- 顶部保留目标进度、TU、行动队列、技能命运提示与模式 / 视角 / 结算入口；不再绘制横贯屏幕的底板。重复标题、READY 数量与缩放倍数不常驻显示，READY 信息留在 TU 悬停提示中，视角操作说明留在按钮提示中。
- 底部角色卡和技能栏固定从左下角向右排列，按内容收紧，最大逻辑宽度 1360，距左、下边缘各 12；操作提示跟随底栏宽度放在其上方。角色卡把 HP、体力、MP、斗气数值放在各自资源条内；资源可见性继续消费 typed snapshot。姓名悬停包含角色说明。
- 技能图标保持 72 像素。`SkillScroll` 只显示最多两行，多余技能滚动查看；空槽不创建节点，点击继续提交原始槽位索引。没有技能或可用操作时隐藏技能面板，空集合清除旧滚动位置。
- 取消和变体按钮按 `CommandDock` 的可用状态出现，多目标计数沿用当前快照。单行操作提示悬浮在底栏上方；技能摘要、完整预览、屏障摘要与操作说明保留在技能面板悬停提示中，不持续增加底栏高度。
- 当前单位常驻显示前两个状态名称 / 层数，其余合为 `+N`；持续时间、来源数与完整说明保留在相应悬停提示里。状态数量不会无限增加角色卡高度。
- `RuntimeLogDock` 进入战斗时自动折叠成 72 × 36 的日志入口，点击恢复完整日志，再点击收回；世界态继续使用原有日志标题和透明度按钮。折叠 / 展开沿用 `panel_layout_changed`，容器最小尺寸更新后再次通知宿主布局。

所有状态仍由 `BattleHudAdapter` 投影；本节布局不增加战斗规则、持久化字段或存档迁移。场景中的节点和脚本已完成接线，无需在编辑器补接信号。

高度范围由 `BattleCellState` 的 -5～8 层常量拥有，`BattleGridService` 与 `BattleBoardRenderProfile` 共用该范围。场景为全部有符号高度提供地面、墙、效果和 marker 层；数组下标与真实高度分开转换，地面顶点、单位、道具、相机边界和鼠标拾取都使用真实高度。`BattleEdgeService` 的内部落差岩壁连续跨过零层，不在零层截断。

正式地形技能执行时，`BattleGroundEffectService` 经 grid owner 改变高度 / 基础地形、同步 cell columns、标记 edge cache dirty，并把改变的坐标写入 `BattleEventBatch`。`BattlePresentationDeltaFactory` 将其归为 FullBoard，展示重建 snapshot 后释放旧地形、树木、阴影与格线节点，再上传新地形数据；单位和标记随新高度重画。

## 地形材质

- 当前四个 terrain profile 共用 `canyon_iso64`，由 `BattleBoardRenderProfile.PaintedAssetDirectory` 指向 `assets/main/battle/terrain/canyon_painted/` 的手绘砂岩、岩壁、树木与碎石灌木。素材来源和完整生成提示见 `docs/content/ui/battle_canyon_art.md`。
- `BattleBoardController.TerrainArt` 接收同一 detached snapshot，按地图前后对角线及高度建立 `BattleTerrainPaintLayer` 的 retained polygon / stroke commands。顶部、岩壁、效果与 marker TileMap 保留格子占位和 source 记录；实际地面效果和 marker 使用借用相同 atlas texture、region、origin、modulate 与 material 的 Sprite2D，加入统一的前后绘制顺序。显示完成判定同时检查实际手绘表面数。
- 每个表面的顶点来自既有 `MapToLocal` 轴向与 profile 高度步长，UV 使用连续棋盘坐标。地面纹理跨格采样；同一岩壁沿横向和高度方向连续采样。视觉高度步长保持 80，本次没有改变 runtime 高度或通行规则。
- `battle_painted_ground.gdshader` 读取一张每格一个像素的 RGBA8 数据图：水域类型强度、森林、泥地、编码高度。普通水域 / 浅水为 0.8，流水为 0.9，深水独占 1.0；深水呈深蓝色且减弱水底细节，浅水保持明亮青绿并透出沙底。相邻同高度格平滑混合森林与浅滩，跨高度不混合；深浅水颜色依据所在格类型，不能把深水视觉边界模糊进可通行浅水格。水面动画仅在 shader 内使用 TIME，没有逐帧 CPU 地形遍历。
- 东向与南向岩面使用统一手绘岩石材质和不同光照色。`BattleTerrainGenerator` 的正式初始高度范围是 4～8 层，外围岩壁沿用原绘制的 0 层基底，最低 4 层地面必须保留完整四层厚度。底线不能随正高度最低格抬升；只有地面降到 0 或负高度时，视觉剖面才向下延伸到最低地面下一层，保持实体厚度。内部高差完整显示，技能运行时仍可在 -5～8 层范围升降；初始最低 4 层不限制技能下降。外围使用统一深青灰纯色 `#2B4447`，由 `BattleBoardRenderProfile.BackgroundColor` 供棋盘背景与面板 SubViewport 共用；纯色只替代地图之外的背景，地图地面、实体底座与高差岩壁继续绘制。
- 森林格生成树木节点与接地阴影，坐标散布、尺寸和颜色变化由已有确定性坐标 hash 决定。边缘装饰按 cell / edge snapshot 散布；unit delta 保留本代地形节点与数据图。
- 路径素材、shader 和静态材质由 `EngineAssetAccess.ResolveCodeAssetBorrowed` 借用。board 的单一 render-generation lease 额外持有一个可复用 `ImageTexture` 和一个共享 `ShaderMaterial`；上传使用 Request-domain Image 并当场关闭，重新 Configure 使用 `SetImage` 更新既有纹理。Clear / rebind / exit 先释放绘制节点，再关闭资源 owner。
- 新素材启用 mipmap，绘制节点使用 LinearWithMipmaps，在原生 4K 和缩小时维持稳定细节。没有屏幕取样或逐帧素材加载。

## 阻挡地形辨识

`BattleBoardSnapshotBuilder` 通过正式 `BattleEdgeService.IsTraversableBetween` 投影每条内部边的 `BlocksMovement`；不仅保留可见下落岩面，还包含背向镜头的两层以上上坡，以及没有实体渲染的阻挡边特征。展示不自行按高度阈值复制通行规则。

`BattleBoardController.Obstacles` 把橙红断行边线画在这条边两侧的地面内沿，配深色底线和短横刻度；前后视角都能看出哪些边不能跨过。一层可通行台阶不添加该提示。提示使用各自地面绘制段的格线以上、树木以下位置；不会铺满整个可行走高台或拦截输入。

临时墙使用原有手绘砂岩材质，从两侧较高的地面向上绘制墙身、端面、顶盖与砖缝，不再复用地面以下的落差岩壁。墙位于近侧地面格线以上、树木和单位以下。地形完整刷新会释放本代墙体与阻挡边线，临时墙消失或高差恢复可通行时清除旧提示。

深水与浅水使用明显不同的明度和颜色，不显示无条件禁止进入的标记：深水仍允许具备飞行 / 两栖能力的单位进入。森林和零散灌木碎石仍属于可通行地形及装饰；移动结果继续由 runtime 判定。本节不修改移动、寻路、技能或存档规则。

## 前后遮挡

`BattleBoardController.GetCellDrawDepth` 以等距地图的 `coord.X + coord.Y` 对角线分配前后绘制段，并以地图中心为零点。高度决定顶点和贴图向上偏移多少，不再决定整层压住哪些对象。同一段内依次绘制岩面、地面、岩缘、树影、地面效果、格线、地面标记、树木 / 灌木、单位 / 道具。后方高台不能切掉前方树冠，前方岩壁仍能遮挡后方树木和单位。`BattleBoard2D` 的重叠表面拾取使用同一前后对角线顺序。

绘制段由本代 detached snapshot 的地图大小和格子坐标确定，不按相机位置或单位移动重新分配。单位增量只更新人物节点；地形完整重建时释放旧树木、地面效果和标记。格面目标高亮按格贴地绘制于 `GetCellDrawDepth(coord) + 5`（低于树木、单位与前景岩壁），人物血量使用绝对 Z 4094，仅命中率徽标 `HitBadge` 使用绝对 Z 4095；地图外纯色背景使用最低绘制层。

## 战术标记

全部战斗格生成边界，包含水域和森林。`TacticalGridH{height}R{row}` 与手绘地面共享完整格子顶点和连续 UV；`battle_tactical_grid.gdshader` 按半整数坐标描边，用深色主线和浅色衬边分离沙地与水面。屏幕导数把线宽固定为物理像素，缩放时不随棋盘一起变粗或消失。格线贴在地面上，位于地面效果上方、地面标记及树木下方；树冠正常遮挡后方格线，地图外装饰不生成格线。该静态材质通过 engine asset owner 借用，格线随地形重建，unit delta 保留原节点。

`BattleBoardRenderProfile.GetMarkerMaterialPath` 按正式 source key 映射选中、可达、预览和目标出口材质。`battle_tactical_marker.gdshader` 用解析菱形边界和屏幕导数生成描边，不放大原 PNG 的像素边框。状态菱形贴近完整格子边界，使用深色衬线和半透明填色；选中为亮青色、较宽描边，可达为蓝色，预览为琥珀色，目标出口为绿色。命中徽标、目标合法性与 marker 坐标继续由 snapshot / runtime 提供。

## 单位呈现

### 普通移动

普通 `Move` 命令继续由 `BattleMovementService` 同步逐格结算通行、屏障、地形接触及费用。命令将 `ExecutedPath` 复制为不可变 `BattleMovementPresentation`，经 `BattleEventBatch` 和 `BattlePresentationDelta` 按执行顺序传到场景；起步即被阻挡的单点路径不生成播放，技能传送 / 跳跃等位移不使用这一普通移动通道。

`WorldMapSystem` 在刷新最终状态前启动 `BattleMapPanel.Movement`。`BattleBoardController.Movement` 使用命令前的 detached board snapshot、实际路径和单位完整 footprint 计算每格画面位置，沿相邻格逐段线性移动，每格约 0.14 秒；高差沿路径插值，深度随经过的格子更新。低帧率时限制单帧播放进度，每个中间格至少保留一帧，避免直接跨到终点。人物、脚底阴影和血条作为同一个 token 移动。

播放期间 panel 每帧请求 SubViewport 更新；`WorldMapRuntimeProxy` 暂停自动推进并拒绝后续操作，hover 查询暂停，场景刷新合并到播放结束。panel 通过 typed 同步请求通知场景重新投影最终 runtime 状态，完整棋盘和 HUD 应用后才解除门控；播放队列不保存 live battle state。移动费用和中途接触仍只由正式 runtime 结算一次。隐藏 / 重新配置棋盘、移除场景和 application shutdown 会清理播放与节点引用；未绑定场景的 headless runtime 保持同步命令行为。该事件由代码订阅与解绑，不需要编辑器接线。

### 闪现位移

`BattleGroundRelocationService` 对真实 `BattleForcedMoveMode.Blink` 建立 `BattleTeleportPresentationCapture`，在边界反应前冻结起点、成功落位后冻结落点，发布 `BattleTeleportPresentation`。事实包含完整人物外观、原有朝向、占地高度与是否实际落位；共同参与者捕获保留边界反应。没有具体技能 ID 分支，普通步行、跳跃与影袭保留各自的动作通道。

共同动作队列将事实交给 `BattleTeleportPresentationPlayer`。成功动作持续 0.56 秒：0–0.10 秒脚下蓝紫符环聚集，0.10–0.20 秒人物晶片溶解，0.20–0.24 秒完全消失，0.24–0.39 秒在真实落点复现，随后符环与光片消散。人物不可见时才切换视觉坐标及绘制深度，两个端点各自使用真实地形高度，不绘制穿过中间地格的移动轨迹。血条、脚底阴影与朝向标记随人物淡出、恢复，不参与溶解。

`BattleTeleportEffect` 只绘制端点地面符环、窄光缝和短碎片；人物材质使用 `battle_teleport_dissolve.gdshader`，显式时间支持暂停与跨帧。四段短音由 `tools/assets/generate_teleport_audio.py` 确定性生成。音源和效果节点由 `BattlePresentationResources` 清理，人物材质实例由播放器的 scene lease 持有。没有成功落位时只显示原地符环消散；扣费前拒绝不会创建动作。

播放不推进 TU、重复扣费或改变防御面向。完成、跳过、隐藏及棋盘重建都会恢复人物材质、可见性和姿态，再沿现有同步屏障投影最终运行态。回归入口为 `tests/world_map/runtime/run_teleport_presentation_regression.cs`；设置 `MAGIC_TELEPORT_CAPTURE_DIR` 可记录原生阶段画面，`MAGIC_TELEPORT_CAPTURE_SEQUENCE=1` 可额外记录连续帧。原生证据使用正式命令与正式渲染的受控场景，不替代完整玩家旅程。

### 影袭与动作队列

影袭通过 `rear_attack_profile.presentation_style = shadow_blink` 显式选择表现。闭集 `BattleBlinkStrikePresentationStyle` 经严格 JSON DTO、import、canonical schema、诊断 fixture 和 `CombatRearAttackDefinition` 投影；未配置时为 `None`。播放层按该枚举选择动作，不根据技能 ID、中文名称或日志猜测表现。

`BattleSkillExecutionOrchestrator` 在成功扣费后建立 `BattleBlinkStrikePresentationCapture`。`BattleMovementService.RearAttack` 只在真实落位成功时通知捕获器；普通攻击的 `resolution_sink` 接收 canonical `AttackEffectResolutionResult`。作用域结束发布一个不可变 `BattleBlinkStrikePresentation`，携带原点 / 落点、朝向、已完成阶段、命中 / 暴击、攻击方位、实际背击追加武器骰事件、HP 伤害与护盾吸收。背击追加事实来自条件伤害事件的 typed `BonusConditionKind`，表现层不重算伤害或按最终位置反推背击。扣费前失败不发布动作；扣费后中断保留已完成的落位阶段，未攻击时不补出手或命中。

单位快照只保存表现需要的独立值：身份与外观、占地、朝向、HP / 护盾、存活状态，以及按先 y 后 x 排列的逐格高度。`SourceBefore` / `TargetBefore` 保留结算前视觉，`TargetAtImpact` 是伤害解析器返回时的目标状态，`SourceAfter` / `TargetAfter` 是技能编排器作用域结束时的状态。外层 reaction boundary 随后仍可能排空预置法术等队列，因此最后的场景刷新必须重新投影正式 runtime，不能把 `After` 快照当作整条命令最终状态。落点的逐格高度在实际落位时单独复制，后续地形变化不改变播放中的大体型单位锚点。

`BattleEventBatch.ActionPresentations` 与 delta 是唯一的事实通道，按预留顺序保存所有动作。每种事实都是 `BattleActionPresentation` 的子 record，自己声明 `PresentedUnitIds`；需要按种类读取时用 `Presentations<T>()` 从同一列表派生，不再另存按种类的列表。技能动作在扣费后预留顺序位置，结束时经 `AddActionPresentation` 填入不可变事实；嵌套聚合作用域只需裁剪这一条列表，合并批次继续保序。`WorldMapSystem` 在最终刷新之前把队列交给 `BattleMapPanel.Movement`；`BattleBoardController.ActionPresentation` 逐个分派普通移动，其余事实由 `CreateActionPlayer` 按事实类型映射到 `IBattleActionPresentationPlayer`，任一时刻只有一个动作播放器工作。播放器只依赖 `IBattlePresentationStage`（摆位、血条、动作帧、临时节点），token 子节点统一经 `BattleUnitTokenParts` 访问。

新增一种动作需要：`core` 下的事实 record（继承 `BattleActionPresentation`）、`runtime` 下的 `*PresentationCapture`、结算调用点、`scripts/ui` 下的播放器，以及 `CreateActionPlayer` 中的一行映射；播放器需要新的棋盘能力时，在 `IBattlePresentationStage` 与 `BattleBoardController.PresentationStage` 各加一项。capture 与共享单位 / 参与者捕获器在 `layer_rules.json` 中归入 `domain_runtime`，只能读 `BattleState` 与调用方传入的定义，引用 `BattleRuntimeModule` 会编译失败。共同的 `IsPresentationBusy` 门控覆盖播放和等待最终投影两个阶段，暂停自动推进、后续战斗命令和 hover。播放不执行战斗逻辑、不推进 TU、不写存档；未绑定场景的 headless 命令仍同步完成。

当前完整跨格影袭为 **0.64 秒**：0.00–0.08 起手、0.08–0.16 化影、0.16–0.23 现身、0.23–0.37 出手、0.37–0.64 命中反馈与收势。原地施放省略化影和跨格现身，0.04 秒调整面向、0.08 秒开始出手、0.20 秒接触，再收势 0.20 秒，共 **0.40 秒**。未落位的已付费动作只保留 0.14 秒起手；已落位但未攻击的动作只播放到现身后的收势。单帧播放推进上限为 0.04 秒，低帧率下仍保留接触节拍，实际墙钟时长可能相应延长。

人物动作复用当前使用者的四向贴图，围绕原有脚底锚点轻微压缩和前探。`battle_shadow_dissolve.gdshader` 使用程序噪声溶解人物；原点残影直接借用角色实际 texture、atlas region 和缩放。`BattleShadowStrikeEffect` 是可定位到任意进度的 draw-only `Node2D`，用程序烟痕、曲线刀光、命中碎屑和护盾弧线绘制局部效果，当前没有新增特效纹理图集。效果使用棋盘坐标、实际占地中心和既有前后绘制深度；接触点根据目标当前贴图的不透明主体范围及实际缩放定位躯干，人物本体不旋转为俯视贴图。

六个原创合成 WAV 位于 `assets/main/battle/effects/shadow_strike/`：`shadow_departure`、`shadow_arrival`、`shadow_strike`、`shadow_impact`、`shadow_rear`、`shadow_shield`，可由 `tools/assets/generate_shadow_strike_audio.py` 以固定种子重建。播放器按化影、现身、出手和实际接触阶段播放，单次音量为 -12 dB；路径 shader / 音频都经 engine asset owner 借用，headless 不创建音频播放。临时 `ShaderMaterial` 由播放器自己的 SceneTree-domain lease 拥有。

接触之前保留目标旧 HP 与存活视觉，接触时读取 `TargetAtImpact` 更新血条和一次合计伤害 / 吸收数字。背击与暴击独立标注并强化同一次刀光；落空只有刀光和破风声，不闪白目标。全部护盾吸收使用护盾效果；零 HP 伤害不触发受伤回弹。击杀在接触后淡出目标，收势结束隐藏 token，随后由 runtime 最终投影移除。程序不因显示动画重新判定攻击结果。

取消播放、隐藏面板、棋盘重新配置 / 清空及场景退出会清空共同队列，幂等恢复人物材质、颜色、位移和缩放，停止并释放临时音频与特效节点，最后关闭材质 lease。底层 controller 只做清理；`BattleMapPanel.Movement` 拥有会话代号、战斗 ID 与结束原因，区分实际播放和等待最终投影。自然完成和可见状态下跳过都发送 `PresentationSynchronizationRequested`，`WorldMapSystem` 校验会话后重新投影完整棋盘、HUD 和选择。panel 在完整应用后解除 busy 并发出 `PresentationPlaybackFinished`；单独更新部分单位不能确认整批同步。旧会话请求不能结束新播放，重复取消也不会重复通知或删掉刚恢复的持续蓄力指示器。

临时隐藏面板或祖先时保留待同步状态，恢复可见后请求最终投影；`ShowBattle` 已准备的新 payload 可直接完成同步，避免可见性通知重入。`HideBattle` 明确结束旧棋盘，退出和 runtime shutdown 只清理并使会话失效，不通过回调重新显示战斗。低层重建中止播放后，panel 下一次处理仍先完成最终同步再解锁。宿主渲染只受实际 `IsPresentationPlaying` 限制，因此等待投影不会阻止投影本身。

影袭、连锁雷电、单次近战及蓄力释放共用 `BattlePresentationParticipantCapture`。捕获器在进入同步反应前冻结小型单位基线，按前导、落位、逐次接触前 / 接触和收尾保存 checkpoint，发布时只选择直接参与者与实际被标记改变的反应参与者。早期不存在的单位以隐藏快照开始，移除单位以缺席状态结束；存活和 HP 独立消费正式结果，后续治疗或复活不被旧死亡渐隐覆盖。事实只携带 detached `BattlePresentationParticipantTimeline`，借用的 runtime 单位在同步捕获作用域内结束。

捕获器先预留父动作位置，再开启公共聚合作用域；只有成功发布覆盖这些状态的父事实，才收拢同步子动作，避免接触时已经扣血、队尾又重播子动作旧血量。近战未形成父动作时保留子事实；作用域之外的独立动作继续按队列播放。播放器按实际阶段应用参与者状态，直接目标保留既有死亡渐隐，锁向施术者接触时保持临时攻击朝向及正式防御标记。基础伤害、追加伤害和内部反应仍聚合到所属阶段，没有拆成独立 VFX 时间线；强制位移也不会伪装为普通 `Move` 路径。播放结束后仍须投影全部外层反应后的 runtime。

公共资源所有权、姿态恢复、受击反馈和时间事件组件见 [战斗播放公共组件](battle_presentation_components.md)。火球、雷电、近战、重击、连击和旋斩共用资源清理；连击与旋斩进一步共用站姿和事件游标，仍保留各自的动作节奏与事实消费顺序。

### 连锁雷电

`BattleChainPresentationCapture` 按已解析的 typed 效果组合（`ChainDamage` 配置与 `lightning` 伤害）选择 `BattleChainPresentationStyle.Lightning`，不比较技能 ID 或中文名称。正式链式闪击使用既有内容配置，不增加内容字段或存档字段。共享的 `BattleActionUnitSnapshot` / `BattleActionUnitSnapshotCapture` 保存单位接触阶段的外观、朝向、HP、护盾、占地和每格高度；影袭同时使用这个共享快照 owner。

手动施放成功付款后预留 `BattleEventBatch.ActionPresentations` 的位置，自动 / 反应施放由实际单位效果入口创建捕获作用域。首击和 `BattleChainDamageService` 的每次实际执行写入不可变 `BattleChainPresentationHop`，包括起点、目标受击前和接触后快照、HP 伤害、护盾吸收、豁免、实际新增感电和施法前导电事实。扣费失败没有动画事实；已付费但未进入效果的动作只有聚电与熄灭。受保护大失败为零跳，反噬仍消费实际加长后的路线。单目标正常施法也保留首击。

屏障阻断点来自实际被 `BattleBarrierService` 选中的屏障，并由 `BattleBarrierGeometryService.FirstBoundaryCrossingPoint` 使用既有投射线的格边界计算。blocked hop 不伤害目标且是最后一跳；展示不会把预备路线中尚未执行的目标接入动画。已倒下的导体仍通过捕获器保存的实际单位引用获得冻结的下一跳发射位置，表现数据发布后不含 live unit 引用。

共同动作队列通过 `IBattleActionPresentationPlayer` 分派影袭和独立的 `BattleChainPresentationPlayer`，保持普通移动、影袭和连锁的批次顺序与统一输入 / 推进门控。连锁先聚电 0.22 秒，每段电弧传播 0.04 秒；相邻接触间隔依次为 0.11、0.095、随后每跳 0.08 秒，末次接触后收尾 0.35 秒。首跳未被屏障阻断时增加一次 0.03 秒接触停顿；包含该停顿，四次接触约 0.925 秒，八次约 1.245 秒。单帧推进上限 0.025 秒，低帧率延长墙钟播放而不跳过完整接触阶段。

施法者通过 `BattleBoardController.AttackArt` 借用朝向首目标的动作帧，仅在该组 Contact 帧包含 `HasCastPoint` 时使用；举杖、聚电、出手和回收保持脚锚，临时人物转身不改变防御方向标记。聚电跟随当前帧水晶锚点，第一段电弧从 `PresentationCastPoint` 发出；没有施法锚点的外观沿用身体中心。后续电弧端点由实际身体轮廓与 detached 占地 / 高度定位，沿既有前后对角线绘制段分段排序；屏障点在已捕获投射线上保留对应高度。

`BattleLightningEffect` 是可定位播放进度的 draw-only `Node2D`：每段预生成三组确定性折线，播放中变换形状、粗细和稀疏短分支，绘制白芯、青色内缘与蓝色柔光；传播后保留 0.15 秒衰减余辉，前后段可以短暂重叠。命中电花使用不同长度的折线射线；肢体余电只在 `ShockApplied` 时出现，导体发射脉冲只消费真实 `OriginWasConductive`。聚电、命中与地面局部光晕借用播放器以 SceneTree-domain `NativeLeaseScope` 拥有的加法材质，地面光晕使用正式地面投影轴。图形不扫描战场、不查询目标合法性、不消费战斗 RNG。

音效为 `assets/main/battle/effects/chain_lightning/` 下六个原创合成 WAV，可用 `tools/assets/generate_chain_lightning_audio.py` 重建：聚电升调、放电脆响、低频接触与余电尾音相互衔接。后续跳数轻微升调并降低音量，同时最多保留六个播放器；声音经 engine asset owner 借用，headless 不创建音频播放器。

每跳接触时只应用对应 `TargetAtImpact` 的展示 HP，并显示独立的实际伤害 / 护盾数字；短暂飘字允许覆盖邻格人物，不增加跨单位避让。豁免成功仍有接触。只有正 HP 伤害触发冷色受伤闪光与沿来电方向、按格宽缩放的衰减抽动；首跳未阻断的接触通过 `SetPresentationShake` 触发一次 0.10 秒轻微棋盘震动。击杀在接触后淡出，下一跳仍可从其身体发出。结束或取消时恢复站姿、脚锚、画布及所有参与单位的最终快照，清除临时电弧、数字和音频节点，解除材质借用后关闭 lease。隐藏、棋盘重建与退出复用同一清理路径。

连锁的前导快照在第一跳之前关闭；每跳开始和 resolver 返回时分别冻结参与者，前跳接触之后的钩子由下一跳开始快照或最终收尾快照承接。零跳中断仍保存前导和收尾反应。不能把整条链的终态提前应用到首跳，后跳改变早先目标也不会触发旧状态重播。单次接触仍可能聚合同步内部反应，没有把每条装备 / 预置法术反应拆成独立 VFX 时间线；播放完成后宿主仍重新投影全部外层反应后的最终 runtime。

### 蓄力重击

`warrior_heavy_blow` 的 `windup_profile.presentation_style = heavy_weapon` 显式选择重武器表现。`BattleWindupPresentationStyle` 只允许 `None / HeavyWeapon`，JSON 对应 `none / heavy_weapon`；严格 DTO、normalizer、import model、canonical schema、诊断 `CombatWindupDef` 和 immutable `CombatWindupDefinition.PresentationStyle` 共用这条边界。省略字段表示无特定表现，未知值、空字符串与显式 null 被拒绝；播放层不从技能 ID、名称、武器伤害或挡位推断样式。

`BattleCastingTimeService` 在真实 pending 建立和中断入口记录 `Started / Interrupted`；`BattleSkillExecutionOrchestrator.ResolvePendingCast` 的同步作用域由 `BattleWindupPresentationCapture` 预留动作顺序，再记录 `Released`。`BattleWindupPresentation` 按 `CastSequence` 关联本次蓄力，保存固定挡位、停止原因、攻击是否执行、命中 / 暴击、HP 伤害、护盾吸收、免疫、攻击方向和独立的施术者 / 目标接触阶段快照。完成目标验证失败只记录未执行攻击的释放事实。事实经 `BattleEventBatch.ActionPresentations` 和 `BattlePresentationDelta` 的共同队列传递，不解析日志，也不重新结算攻击。

持续蓄力由 `BattleBoardUnitSnapshot.Windup` 携带 detached `BattleWindupVisualSnapshot`。`BattleMapPanel.SetupRuntimeContext` 借用 runtime 的 `ISkillCatalog`，完整棋盘和单位增量构建时都将 `ResolveBoardSkillDefinition` 交给 `BattleBoardSnapshotBuilder`，从 pending 的技能定义读取显式样式。快照只保存 cast sequence、固定挡位、总 / 剩余准备进度和当前静滞 / 缓慢标记，不保存 live unit 或 catalog。进度单位与 pending owner 一致，为百分之一 TU；准备量是基础工作量，并非减速后的墙钟或战斗时间 ETA。投影不调用可能触发装备豁免投骰的进度倍率查询。

`BattleBoardController.Windup` 管理单位的 `BattleWindupIndicator`：人物血条上方由 `BattleWindupChargeCells` 绘制方格，每格代表 **5 TU 准备量**，每累计完成 5 TU 整格填亮，不显示半格。格数取开始时冻结的总准备量，填色取总量减剩余量；例如 10 TU 为两格，30 TU 为六格。格子单列竖排、从下向上填充，上下紧贴无空隙；已填格之间只用本色略暗的一行分隔，空格分隔线接近透明，不再画黑色条纹。整列在血条上方居中。普通状态只有格子，静滞 / 缓慢时在上方附短状态文字；静滞停止呼吸且不填格，缓慢按实际完成的准备量填格。进度和颜色只消费已投影值，逐帧呼吸不推进 TU。持续 visual 不加入动作队列，也不计入 `IsPresentationPlaying`，因此其他单位仍可行动。`BattleMapPanel.Movement` 独立刷新这些 visual；短起手结束后由既有刷新恢复 `ChoosingFacing`，正式面向确认继续走原命令流程。重建只恢复当前准备态，不重播起手音。

单格使用 **48 × 5** 的局部显示尺寸，宽度为标准血条的一半；十格总高为 50，呈宽扁叠层。底部与血条间距为 6 单位，列宽不随格数变化，仍按单列无间隙布局。外框为切角细描边加半透明深底，已填部分带左亮右暗的圆管明暗，最上沿一行暖白液面线。

正式 `Released` 事实确认已执行攻击后，播放器按 cast sequence 将当前格子填满并暂挂蓄力姿态，保留到 0.08 秒挥击开始时清除；满格仅表现真实完成事件，不反向发起攻击。中断或目标失效只清除格子并播放原收势。隐藏 / 取消仍走同一幂等清理路径。

蓄力压迫感由 `BattleWindupChargeCells` 的纯显示 `BattleWindupChargeHeat` 分阶段表达：累计完成不足 15 TU 为橙金，达到 15 TU 后已填格一起转为橙红，达到 30 TU 后转深红，并以 1.2 秒周期轻微改变填色亮度及局部外缘光。空格保持暗底；阈值看绝对已完成准备量，不看所选档位、总量百分比或墙钟，因此长蓄力不会提前变红。脉动由既有 `BattleWindupIndicator.Advance` 驱动，不新增逐帧节点或信号；静滞保留当前颜色阶段并停止脉动，缓慢继续按实际完成准备量变色。颜色与光效均不改变格数、攻击时机或战斗状态。

三段配色为琥珀、橙、偏橙的熔炉深红，不用纯饱和红。新填格约 0.16 秒从底向上涨满并闪一次暖白，同一 tick 多格以 0.05 秒错开；换阶段时新颜色约 0.42 秒自底部格扫到液面，外缘改为三层低透明度柔光，从橙红阶段开始出现，深红阶段随脉动呼吸。`FilledCellCount`、`Heat` 与 `IsPulsing` 仍是逻辑值，过渡只存在于绘制。单位 token 每次刷新都会重建，controller 以单位 ID 保存 `BattleWindupCellsMemory`，同一 cast sequence 重建时接续进行中的涨格 / 换色，不重播也不截断；不同 cast sequence 不继承。释放事实到达时剩余格即时填满、只保留闪光。

持续姿态由 `BattleWindupIndicator` 以脚底为轴施加：人物朝面向贴图所看屏幕侧的反方向后仰，同时下沉压缩；随颜色阶段的缓动热度，后仰由 1.8° 加深到 3.4°，纵向压缩由 0.972 加深到 0.958。呼吸周期 1.7 秒、只改变纵向且峰值为 0.4%，横向固定，刷新不会累积。橙红阶段开始有细微颤动，深红阶段约一个像素，不足以离开原格；人物颜色随热度略偏暖。脚边有 2–6 颗土褐尘屑缓慢上飘，热度越高越多。静滞时呼吸、颤动与尘屑一起冻结，后仰保留。面向变化经 `Rebase(facing)` 重取后仰方向。`BattleHeavyBlowVisualProfile.HoldPose / LeanBackSign / PoseBody` 为 indicator 与播放器共用：起手 0.18 秒正好收进低热持平姿态，中断从当前姿态松开；释放先从屏幕上的实际姿态再回拉 0.08 秒，挥击中后仰归零，避免先弹直再挥。原肩部压力短线已移除。

短动作由独立的 `BattleHeavyBlowPresentationPlayer` 实现并通过 `IBattleActionPresentationPlayer` 分派。`BattleHeavyBlowVisualProfile` 规定起手和停止收势各 **0.18 秒**，执行攻击的释放共 **0.65 秒**：0.08 秒开始重挥，0.20 秒应用接触快照，有实际 HP 伤害或护盾吸收的命中保留约 **0.07 秒**局部停顿，再收势。单帧推进最多 0.04 秒；这些时间只属于展示，不参与 pending 时钟或战斗结算。完成时目标验证失败、中断或未执行攻击的释放只用短卸力动作，不补重挥或命中。

人物复用实际使用者的四向静态贴图，围绕脚底小幅压缩、倾斜、前探和回弹；没有新增角色肢体帧或可独立挥动的武器骨骼。`BattleHeavyBlowEffect` 是可定位进度的 draw-only `Node2D`，绘制钢灰 / 暗橙窄弧光、局部接触亮芯、少量土褐碎屑与护盾弧线，沿用实际身体锚点、占地高度和前后深度。视觉强度在三挡以上封顶，格子仍对应完整真实准备量。`SetPresentationAttackFacing` 只临时切换人物画面，保留正式防御面向标记；收势恢复捕获的正式 facing，不写 `BattleUnitState.Facing`。

目标在接触前保留旧 HP / 存活视觉，接触时应用 `TargetAtImpact` 并显示实际伤害或护盾数值。未命中没有目标闪白、碰撞声或虚构扣血；仅护盾吸收不触发身体受伤回弹；免疫和其他零伤害分别显示实际免疫事实或中性“抵消”。暴击增强同一次接触，击杀在接触后淡出。若目标自身正在蓄力，共享 `PreparePresentationToken` 暂挂其持续姿态，保留准备信息；动作结束后 `ResumeWindupVisuals` 恢复姿态，死亡则移除 indicator，避免受击播放器与蓄力呼吸争写同一个 Sprite2D。

六个原创合成 WAV 位于 `assets/main/battle/effects/heavy_blow/`：`prepare`、`swing`、`impact`、`shield`、`interrupt`、`critical`，由 `tools/assets/generate_heavy_blow_audio.py` 使用固定种子重建。短动作通过 `ResolveCodeAssetBorrowed<AudioStream>` 借用 process owner 的 code-owned 音频，不增加内容 catalog 项；持续状态不循环播放声音，headless 不创建音频播放器。取消、隐藏、单位移除、棋盘 Clear / rebind 和退出都恢复姿态并清理临时图形、数字和声音，清理不调用取消施法命令。首版增加的是展示字段和提交事实；费用、伤害、TU、AI 规则与存档结构未随之改变。与其他动作一样，接触快照不代表所有内部反应已经逐段动画化，队列结束仍须重投影完整正式 runtime。

### 人物悬停详情

鼠标移到人物身体或其脚下格子时，通过现有 `battle_cell_hovered` 信号显示详情；无需选中人物或技能，不改变当前选择。`BattleBoardController.Hover` 使用实际 Sprite2D 的变换、贴图不透明像素和 AtlasTexture margin 识别人物上半身，避免把背后的地格当作悬停目标。前方地面和岩壁仍会挡住后方人物的身体；没有贴图的单位使用现有文字棋子范围。

alpha 位图复用绘制阶段读取贴图主体范围的同一次 `Image` 读取，保存为 managed BitArray；鼠标移动不重新读图或持有额外 native Image。位图和既有贴图范围缓存一起释放。

`BattleHudAdapter` 从当前 battle unit 投影 detached 悬停数据：姓名 / 阵营、HP、已解锁 MP / 斗气、体力、行动点、移动点、六项基础属性，以及全部状态的名称、增益 / 减益、层数、剩余 TU 和独立来源说明。未解锁资源隐藏。基础属性直接来自单位 attribute snapshot；选中技能时继续保留原命中、伤害与 HP 预扣预览。

详情固定在本次悬停人物旁，并夹在屏幕及底部指令栏边界内，不随鼠标在人物内的小幅移动晃动。长状态列表在受限高度内滚动；鼠标进入详情或滚动条后保留面板，离开人物及详情后 0.2 秒收起，退出战斗立即清除。`WorldMapSystem` 在非纯日志的正式展示刷新后调用 `RefreshCurrentHover`，重读当前悬停对象的状态；单位移动或移除后重新拾取 / 清理，不把旧单位数据留在原格子。逐帧工作只处理面板位置与离开计时，不轮询战斗属性或命中预览。

玩家基础站姿使用 `assets/main/battle/units/player/basic_*.png`，由 typed engine asset catalog 登记为 `battle.unit.player.warrior`、`battle.unit.player.mage`、`battle.unit.player.archer`。`BattleBoardSnapshotBuilder` 在没有显式 `battle_sprite_asset_id` 且存在 `source_member_id` 时按当前 weapon family 选择显示外观：bow / crossbow 为弓箭手，staff 为法师，其余为战士。选择只写入 detached 展示快照；正式指定贴图优先，非队员单位继续消费自己的 asset ID。武器变化随同一 unit delta 更新外观，不写回角色、职业或存档。素材与完整提示见 `docs/content/ui/battle_player_art.md`。

`BattleUnitTokenDecoration` 是 draw-only Node2D，由 controller 创建到每个 token 下。它只接收阵营色、地面锚点、缩放后的双脚接触点、当前行动标记和是否绘制文字徽牌，不持有 runtime 或 Godot Resource。人物仅在贴图下方绘制两块小型鞋底接触阴影，随同一双脚标定移动；普通贴图和文字徽牌使用通用椭圆阴影。单位不绘制阵营光圈。

战士、法师、弓箭手、长枪战士、持盾战士、术士、刺客、狂战士、骑士和巨剑战士十种外观各提供四个站姿方向的 `AtlasTexture`，登记为 `battle.unit.player.{kind}.{front_left|front_right|back_left|back_right}`；方向按屏幕左前 / 右前 / 左后 / 右后定义。`BattleUnitFacingArt` 与 controller 按正式朝向选择贴图，四向使用共享归一尺度和各自脚点。十种外观的四向站姿均引用各自攻击图集的对应 Guard 裁剪区，保持既有站姿 asset ID；具体 kind、武器构型、切片及提示见 [基础角色攻击素材](../../content/ui/battle_player_attack_art.md)。

无 sprite asset 的单位显示盾形文字徽牌；有正式 sprite asset 的单位保留原贴图，隐藏替代文字。39 个人物站姿资源使用 `BattleUnitSpriteTexture : AtlasTexture`，在逻辑画布内标定 `LeftFootContact` / `RightFootContact`，controller 将双脚接触点的中点对齐格子表面。武器宽度、袍角和前后脚的高度差不再决定人物的站位；普通 Texture2D 仍以不透明范围底边中点定位。血条顶部根据同一落点与不透明范围顶部计算。范围在每代 board 内按 texture 缓存为 plain `Rect2I`；首读的 `Image` 由 Request-domain `NativeLeaseScope` 当场关闭，unit delta 不重复扫描。血量信息层保持原有绝对 Z 排序，控件忽略鼠标。

sprite 主体范围以 alpha 至少为 0.5 的像素确定，排除柔化阴影与近透明边缘；整张图都低于该阈值时才使用非零 alpha 范围。无贴图单位的文字采用 30 个棋盘本地像素，血量文字为 16 个像素；相机最低 1.25 倍时分别为 37.5 和 20 个物理像素。数值信息只表达 snapshot，不参与命中或伤害计算。

`AtlasTexture.GetImage()` 返回裁取区域而不包含逻辑 margin；controller 为其主体范围加回 margin 偏移，与 Sprite2D 的实际绘制坐标一致。人物的双脚接触点直接保存为含 margin 的逻辑坐标。

人物与动物共用等比缩放：保留原画布宽度上限，同时将不透明主体高度限制为格子宽度的 0.8 倍，避免竖版人物覆盖多行地图。贴图与血条使用同一缩放函数。基础人物导入设置生成 mipmap，Sprite2D 使用 LinearWithMipmaps。

### 火球术与地面爆发

`combat_profile.ground_presentation_style = fireball` 经内容层 `BattleGroundPresentationStyle`、严格 DTO / import / canonical schema / definition 与诊断资源链显式选择火球表现，未配置为 `None`。正式 `mage_fireball` 配置该样式；播放器不检查技能 ID，也不把其他地面火系技能自动解释为火球。该配置限定为当前支持的立即释放、单地格锚点与 target 范围原点，不改变伤害、敌我过滤、费用、TU 或存档。

`BattleGroundImpactPresentationCapture` 在手动施放扣费后、施法反应前建立；自动 / 反应施放从实际 ground 执行入口建立。公共队列提前保留位置，作用域结束填入不可变 `BattleGroundImpactPresentation`。事实区分打断、保护取消与已释放，携带原选中地格、实际反噬落点、高度、法力返还和额外消耗。空地、零数值变化和全屏障裁剪仍保留实际释放；未付款失败不发布成功动画。pending 完成入口也消费同一 capture，但当前内容校验不允许该表现 profile 配置施法时间。

`BattleGroundEffectService` 通过显式 typed sink 读取每个目标的真实 `AttackEffectResolutionResult`。伤害数字取实际 HP 伤害，护盾吸收独立保存；伤害豁免来自伤害事件，灼烧来自本次实际施加状态，两次豁免列表分别保留。capture 在反应前冻结小型视觉快照，输出施法者、直接目标及同步反应实际改变的额外参与者。逐目标解析后状态保存在 `TargetAfterResolution`；`TargetAtImpact`、`UnitsAtImpact` 和 `UnitsAfter` 使用聚合作用域结束后的统一快照，避免较晚反应改变较早目标后出现血条回退。

火球复用 `BattleEventBatch` 的公共动作聚合作用域，预留外层位置后消费同步内部动作，统一在火球接触帧显示。直接伤害数字保持本枚火球的独立结果，额外受影响单位使用中性的“反应”反馈，不重复播放内部火球；作用域结束后发起的独立动作仍正常排队。新建单位在接触时显现，死亡或移除单位在接触后淡出；未释放的反应状态在 0.16 秒熄灭起点应用。宿主在动作结束后重投影正式 runtime。

地面屏障由原有“施术者到每一作用格”的裁剪流程保存允许 / 阻挡格、实际屏障与层、半格交点。表现不从爆心重算遮挡，也不改变锚点。中心允许时正常爆开，外围被挡的格没有贴地火浪；中心被挡时主体在对应交点耗散，其他仍允许的格照常爆发。全部格被挡时只有拦截消散。同一屏障和层的视觉闪光合并，优先使用中心对应接触点。

独立 `BattleFireballPresentationPlayer` 使用已有公共队列和播放门控。聚火 0.26 秒、普通飞行 0.20–0.36 秒、接地压缩 0.04 秒；接触后特效时钟冻结 0.05 秒（hit stop），结果在冻结开始时已全部应用。随后爆发与余烬、单位受击恢复 0.44 秒；结果文字保留到动作结束，常规动作总长 1.25–1.41 秒。同格抛落飞行 0.18 秒。保护或未释放中断只聚火熄灭，共 0.42 秒。单帧推进上限 0.025 秒，接地和接触保持可见；低帧率时实际墙钟时长可能延长。

施术者在播放期间以视觉朝向面对落点（`BattleFacingRules.FaceVector`，保留正式防御朝向标记），结束时恢复快照朝向。外观的 Contact 攻击帧带有 `BattleUnitSpriteTexture.CastPoint` 时，按 Guard → Raise → Backswing → Swing 聚火、Contact 出手、FollowThrough → Retract → Recover 收势，且在接触前回到站姿；火核逐帧跟随 `PresentationCastPoint` 返回的法杖水晶，从出手帧水晶位置发射。没有施法焦点的外观（包括敌人与持弓 / 刀的外观）不借用攻击帧，只做原有的前倾。施法焦点由 `tools/assets/build_player_attack_frames.py` 的 `CAST_TIPS` 按颜色测得，当前只登记法师。

飞行弧高按距离取 0.10–0.45 格，飞行中地面有随高度变化的投影与暖色地光，落点地光在后半程增强。尾迹是共享顶点、中线向两侧透明衰减的渐细条带，并有叠加混合的外晕与沿途火星。接触帧所有允许格同拍亮起，爆心叠加白热闪光、贴地冲击环、身体高度的明亮爆焰、按等级增加的上升烟团与火星；外圈格的地面火舌沿十字方向向外，按环距延迟 0.03 秒依次翻卷，只是视觉扩散。随后各允许格留下焦痕，在动作结束前淡出，不形成地形状态。受伤单位按格宽从爆心后仰，站在爆心上的单位上跳，并在冻结期间保持闪白峰值；实际灼烧目标脚下有贴身火舌。实际爆开时棋盘以约 0.02 格的幅度短促震动 0.2 秒；震动写入棋盘所在 SubViewport 的 `CanvasTransform`，经 `IBattlePresentationStage.SetPresentationShake` 进入，不改动玩家的平移与缩放，取消、隐藏和重建时统一复位。范围半径（1 / 5 / 9 格）决定火核大小、爆焰、烟团、火星与震动强度。所有随机只用事实坐标生成的本地序列，不消费战斗随机数。

七类动作（普通近战 / 影缝、影袭、连锁雷电、蓄力重击、火球、连击、路径旋斩）的伤害飘字统一由 `BattleDamageCaption` 拥有。`BattleBoardController.PresentationCaptionAnchor` 在接触时冻结目标实际血条顶部的中心位置，不使用刀光接触点、攻击方向或受击身体偏移。主数字使用 44 号近白色文字、8 像素深色描边与统一前景层，初始顶部位于血条上方 112 棋盘单位，最多向上移动 10 单位；短促放大与末段淡出使用相同的归一化曲线。暴击、背击、护盾吸收、减伤和状态说明统一放在数字下方的 22 号说明行。全护盾吸收的数值也使用主数字样式。数字和说明的完整矩形均位于血条上方；连击只允许横向错开，各段起始高度相同。各动作原有接触时刻与结果保留时长由播放器负责，组件不推进战斗规则或改变播放门控，取消 / 结束时随播放器一并清理。

所有直接目标及同步反应参与者在同一个表现接触点更新 HP / 护盾状态，死亡在接触后淡出。正式规则仍按原有次序逐单位提交，动画不重判、不消费战斗随机数、不推进 TU。1 / 5 / 9 格范围消费实际地格列表，大体型单位不按占格重复受击，友军与施术者不会被视觉层排除。实际灼烧只作本次贴身火舌反馈，不新增持续火地或状态 tick 动画。

`assets/main/battle/effects/fireball/fire_atlas.png` 是透明局部火焰图集，4 × 5 个 320 像素格，前 8 帧火核、后 12 帧爆焰与余烬。它由 `tools/assets/process_fireball_atlas.py --input <仓库外原始图路径>` 处理外部原始图得到：清除近透明的纯红噪点，把高饱和红边拉向深橙，并按 alpha 质心整像素重新居中。`BattleFireballEffect` 按 region 取帧；地面类效果按所在格的屏幕基向量绘制在格面上，因此不会溢出到未受影响的格子，镜头转向时也保持一致。尾迹、光晕、投影与焦痕由程序绘制，光晕和火星使用播放器持有的叠加混合 `CanvasItemMaterial`。图集导入保留 mipmap 与透明边缘设置；图集和四个原创 WAV 经 engine asset owner 借用，音效可由 `tools/assets/generate_fireball_audio.py` 重建。飞行、贴地火浪和局部爆焰分别使用真实地格高度与棋盘深度，临时节点到期即释放。隐藏、取消、重建与退出幂等恢复人物、清除视觉和音频节点、释放公共门控。headless 不创建音频播放。

### 连击与重复近战攻击

动作完成仍完整重投影 runtime。`BattleBoard2D.Configure` 只在新战斗强制聚焦；同战斗无几何变化的重建保留相机位置与手动缩放，真实焦点格改变时仍按既有规则跟随。同一焦点格的高度改变时，缓存的局部渲染锚点与本次 fit 前的实际缩放共同计算平移补偿，使目标保持原屏幕位置，然后应用棋盘边界限制；重复 Configure 不重复补偿。非焦点格的升降不强制聚焦。窗口物理尺寸变化及手动重置继续显式居中，ClearBoard 清除锚点缓存。

`BattleRepeatAttackPresentationRules` 按 `RepeatAttackUntilFail` / `FixedRepeatAttack`、武器伤害效果和近战武器选择 `MeleeWeapon` 表现，不检查技能 ID。正式连击沿现有 `BattleRepeatAttackResolver` 同步完成命中、伤害、费用和停止判断；动画不增加随机数、攻击、TU 或位置变化。

`BattleRepeatAttackPresentationCapture` 在公共动作队列提前占位，每个实际出手记录来源 / 目标段前快照、resolver 返回时的接触快照、段末参与者快照及命中、暴击、HP 伤害和护盾吸收。段末快照包含击败钩子；接触快照可能包含 resolver 内的同步反应。伤害数字消费聚合返回值，可能包含被明确合并的触发技能伤害，不声称是纯武器伤害或全部内部接触都有独立动画。来源和目标以及被标记改变的其他参与者一同冻结；fact 不持有 live battle state。

`BattleEventBatch.BeginActionPresentationAggregation` 的嵌套作用域收拢公共队列中的段内动作，保留真实结算、日志、变更标记和参与者。每组连击发布一个动作，避免子动作随后重播旧 HP；组外反应沿现有队列处理，最终由宿主重投影全部结算后的 runtime。当前装备 `trigger_skill` 路径直接执行效果，没有独立捕获器，其状态由段快照体现。

`BattleRepeatAttackPresentationPlayer` 使用事件游标处理开始、接触、段末边界；单帧跨过多段也按顺序消费所有事实，不限制为每帧一个接触。起手 0.12 秒，各段依次为 0.28 / 0.24 / 0.22 秒，第 4–8 段 0.20 秒，第 9 段起 0.16 秒，接触在每段开始后 0.09 秒，收势 0.16 秒。三次命中后第四段未命中为 1.22 秒；三次命中后资源不足为 1.02 秒。

十种已登记基础外观各有四向手绘动作图集，共 40 张 PNG、360 个姿势资源；图中保留各自的剑盾、长枪、长剑、双匕首、战斧、弓或杖书构型。`BattleUnitAttackArt` 共用 `BattleUnitFacingArt` 的外观和方向索引；`BattleBoardController.AttackArt` 从 engine asset catalog 借用贴图，按逐帧双脚接触点对齐地面，同一动作保持固定像素缩放。四向待机贴图引用各自动作首帧，最后的 ReturnGuard 复用 00 绘图；收势与取消显式恢复正式朝向站姿。动作切帧由连击及路径旋斩播放器消费，是否播放仍受上述重复近战攻击条件限制，不表示全部技能或未登记角色已接入。素材、生成提示和帧标定见 [基础角色攻击素材](../../content/ui/battle_player_attack_art.md)。

交替暗红短尾、钢灰弧迹和暖白亮芯由 `BattleRepeatAttackEffect` 绘制，受伤目标仍有轻微回弹。HP / 护盾在接触时取实际快照，段末再应用完整参与者状态；每次接触使用段开始时冻结的方向和位置。命中计数只随真实成功检定递增，单段浮字最多两条。护盾、免疫、未命中和暴击分别消费事实，击杀后淡出；资源不足按真实资源类型提示，不补空挥。零段屏障阻挡只在真实交点反馈；没有交点时只给拒绝提示。

音效借用现有 `heavy_blow` 短音频，交替音高并限制三路短尾并发；跳帧不补播过时音效，headless 不播放音频。人物、血条根节点与地图占位分离，镜头稳定。隐藏、重建、取消和退出幂等清理临时节点并恢复所有参与者终态，包括尚未开始播放的后续段参与者；公共播放门控沿用现有 world / proxy / panel 链。没有新增内容 schema 或存档字段。

## 验证入口

通用架构修复的本次构建、聚焦回归与原生证据见 [2026-09-20 验证记录](../../reviews/animation_framework_repair_2026-09-20.md)。

- `tests/battle_runtime/presentation/run_battle_action_participant_playback_regression.cs`：真实棋盘与四类播放器消费 detached checkpoints，检查接触前 / 接触 / 收尾的 HP、位置和存活；包括新建、移除、治疗、链后跳复活先前目标、接触前取消、无攻击的影袭落位，以及锁向者临时攻击朝向与防御标记。
- `tests/battle_runtime/rendering/run_battle_board_camera_regression.cs`：相同焦点高度变化时保持屏幕位置，覆盖手动缩放 / 平移、重复投影、非焦点变化、新战斗、4K 缩回 720p、重置与清空。

火球的五格距离预览可设置 `MAGIC_FIREBALL_CAPTURE_CASE=distance5`，同一场景入口会只执行 1920 × 1080 的 6 级火球施放，并验证施术者到落点的棋盘距离为 5。配合 `MAGIC_FIREBALL_CAPTURE_SEQUENCE=1` 和捕获目录可导出 `sequence_distance5_1920x1080_*.png`；常规回归仍执行完整分支列表。

- `tests/battle_runtime/skills/run_mage_fireball_presentation_facts_regression.cs`：正式技能内容、独立豁免、冻结快照、空地 / 保护 / 屏障、手动 / 自动施法顺序、同步反应聚合与独立伤害来源、真实已扣费扰咒中断。火球本轮构建、聚焦回归和原生证据见 `docs/reviews/fireball_animation_2026-09-19.md`。

- `tests/battle_runtime/skills/run_combo_strike_presentation_facts_regression.cs`：正式重复攻击命令的阶段、费用与停止事实，冻结快照、逐段装备反伤、锁向子表现聚合、组后反击以及旁路 movement 聚合。
- `tests/battle_runtime/rendering/run_battle_unit_attack_art_regression.cs`：四向 36 个动作资源、图集范围、不透明脚点、姿势像素差异、首尾与待机一致及 catalog 借用所有权。
- `tests/world_map/runtime/run_combo_strike_presentation_regression.cs`：受控战斗中的正式技能命令 → proxy / delta / panel / player，覆盖四向、接触 HP、护盾 / 暴击 / 击杀、长连击、大体型高差、跳帧、隐藏 / 重建与播放门控；原生入口支持 720p / 4K 渲染。`MAGIC_COMBO_CAPTURE_DIR` 输出原生截图，`MAGIC_COMBO_CAPTURE_FRAMES=1` 逐帧记录，`MAGIC_COMBO_DEMO_SECONDS` 启用原生实时循环演示。该入口不是从正式主页开始的完整应用 E2E，具体结果以本次验证记录为准。

- `tests/world_map/runtime/run_fireball_presentation_regression.cs`：受控战斗中的正式技能命令 → delta → world / proxy / panel / player，覆盖单格、五格 / 九格十字、原地、空地、友军 / 自身、独立豁免、护盾、击杀、大体型高差、部分 / 全屏障、保护取消、反噬、法力返还、混合队列与取消清理。`MAGIC_FIREBALL_CAPTURE_DIR` 保存原生帧，`MAGIC_FIREBALL_CAPTURE_SEQUENCE=720|4k|1` 保存连续播放帧；原生验证使用 720p 窗口与 4K 全屏。这是受控场景集成入口，不是从正式主页开始的完整应用 E2E；具体通过结果以本次验证记录为准。

- `tests/world_map/runtime/run_heavy_blow_presentation_regression.cs`：受控场景中的正式重击命令 → pending TU → delta → world / panel / player，检查四向、挡位、命中 / 落空 / 护盾 / 暴击 / 击杀、体型与高差、受击继续蓄力、时间状态、多单位、接触节拍及隐藏 / 重建清理。原生运行可传 `-- --visual --resolution=3840x2160 --capture-dir=<绝对目录>`；该入口是场景集成回归，不是完整应用 E2E。此处记录入口与断言范围，具体执行和原生验收结果归对应 `docs/reviews/` 报告。
- `tests/battle_runtime/skills/run_warrior_heavy_blow_windup_regression.cs` 保留真实蓄力、费用、武器门禁与中断规则检查；`tests/runtime/validation/run_skill_json_import_contract_regression.cs` 和 `run_skill_canonical_json_schema_regression.cs` 验证展示样式的 typed 投影、闭集拒绝、默认值、诊断 fixture 与 canonical 往返。

- `tests/world_map/runtime/run_chain_lightning_presentation_regression.cs`：真实命令 → delta → world/proxy/panel/player，检查单目标、多跳含友军与施法者、逐跳 HP、豁免、护盾、连续击杀、导电大体型与高差、屏障、大失败、混合动作顺序、输入 / TU 门控和隐藏 / 重建清理。原生 720p 与 4K 渲染可用 `MAGIC_CHAIN_LIGHTNING_CAPTURE_DIR` 保存画面，`MAGIC_CHAIN_LIGHTNING_CAPTURE_SEQUENCE=720|4k|1` 保存逐帧序列；4K 显示器上使用全屏并报告实际尺寸。这是受控场景集成回归，不是从正式主页开始的完整应用 E2E。
- `tests/battle_runtime/skills/run_mage_chain_lightning_regression.cs`：保留技能规则回归，并验证实际首击 / 连锁事实、受击快照冻结、屏障截断、付费前失败与大失败分支，以及 batch / delta 的共同顺序。第二跳经真实伤害反应入口自动施放火球，验证直接 / 反应伤害来源、额外参与者和逐跳状态；另覆盖已付款扰咒中断的零跳前导，以及未发布父事实时保留子动作。`tests/battle_runtime/runtime/run_barrier_geometry_contract_regression.cs` 验证投射入界、出界、穿过与不交叉时的接触点。

- `tests/world_map/runtime/run_shadow_strike_presentation_regression.cs`：受控场景下真实技能命令 → delta → world / panel / player，覆盖四向、背 / 侧 / 正面、原地、落空、护盾、暴击、击杀、大体型和高差，以及接触时血条、混合队列、输入 / 时间门控、取消和失败命令。入口包含 720p / 4K 分辨率及可选原生截图；这是场景集成回归，不代表本节已经完成当前版本的原生视觉验收。
- `tests/battle_runtime/skills/run_shadow_strike_facing_regression.cs`：正式命令的落位 / 伤害与追加段事实、未付款失败无动画事实、detached 快照以及 delta 投影；schema / import 回归另验证表现样式的闭集与默认值。

- `tests/world_map/runtime/run_battle_movement_presentation_regression.cs`：受控战斗前置后，通过真实鼠标点击发起多格绕路，逐帧检查全部中间格、线段插值、费用、播放期间的输入 / 时间推进门禁、最终自动刷新、批次顺序及隐藏 / 重建 / 退出清理。已结算混合队列另覆盖接触前后跳过、自然结束、部分刷新、暂时隐藏恢复和完整替换；取消后不手动调用 Render，检查当前及未播单位的位置、HP、死亡和 HUD、幂等、旧请求失效及退出无回调。包含 720p / 4K 原生交互；`MAGIC_BATTLE_MOVEMENT_CAPTURE_DIR` 可保存起点、途中与终点截图。另由 presentation delta 回归验证路径独立复制 / 合并顺序，barrier move cost 回归验证只发布实际走过的路径。这些是聚焦场景 / runtime 回归，不等同完整玩家旅程或全量回归。

- `tests/world_map/runtime/run_battle_unit_hover_details_regression.cs`：真实鼠标移动到人物上半身，验证友敌详情切换、资源与状态、鼠标静止时 unit delta 更新、移入详情滚动及移出关闭。原生 720p / 4K 检查面板边界；`MAGIC_BATTLE_HUD_CAPTURE_DIR` 可保存画面。使用受控战斗前置，不等同完整应用玩家旅程。

- `tests/battle_runtime/rendering/run_battle_player_sprite_regression.cs`：三种默认玩家贴图实际加载、透明底、显式素材优先、无 runtime 回写、detached 快照与换装 delta，以及十种外观共 40 个方向帧的实际切换、统一画布、脚底标定像素与格子表面 / 接触阴影对齐；同一人物在 -2、3、0 层重建后继续校验落点。原生渲染时可通过绝对路径 `MAGIC_BATTLE_SPRITE_CAPTURE_DIR` 保存默认站姿和四组三人四方向的 720p / 4K 棋盘截图，并在两种分辨率下重做落点断言。
- `tests/battle_runtime/rendering/run_battle_board_regression.cs`：生成地形、实际手绘表面与常驻格线覆盖、格线中心与拾取对齐及森林层级、单位渲染、4K/720p 地图尺寸下的文字可读性和高低差拾取、unit delta 从文字棋子切换到正式 sprite。
- `tests/battle_runtime/rendering/run_battle_tree_occlusion_regression.cs`：固定森林与高台的前后遮挡、森林格拾取、标记材质，以及原生 720p / 4K 下正常、负高度与最高层场景的树冠像素比对；额外升起前方岩壁，验证正常遮挡仍存在。`MAGIC_BATTLE_TREE_CAPTURE_DIR` 可保存两种分辨率的原生截图；headless 明确跳过像素断言。
- `tests/battle_runtime/presentation/run_battle_board_native_lease_regression.cs`：材质借用、重复 redraw、unit delta 不重建手绘地形、clear/rebind/exit 的 owner 回收。
- `tests/battle_runtime/rendering/run_battle_board_terrain_mutation_regression.cs`：正式升墙术 / 化石为泥命令、付费与 FullBoard 信号、连续升降穿过零层并到达 -5 / 8 层、地面 / 格线 / 单位 / marker / 拾取同步、森林升高及替换清理、重复重建 owner 不累积。该入口是 runtime 命令与渲染集成测试，不是技能栏鼠标操作的 application E2E。
- `tests/world_map/runtime/run_battle_height_skill_presentation_regression.cs`：正式生成地图的初始 4～8 层范围、完整 0 层基底；随后在受控最低 4 层地形上通过真实 HUD 输入完成 4→7→逐层降到 -1，检查输入后的 runtime、高度顶点、岩壁与拾取自动更新。原生 720p / 4K 均覆盖，`MAGIC_BATTLE_HUD_CAPTURE_DIR` 可保存画面。
- `tests/battle_runtime/terrain/run_battle_edge_face_service_regression.cs`：包含跨零层岩壁、负高度落差以及地形回升后旧岩壁消失。
- `tests/battle_runtime/runtime/run_battle_map_panel_schema_regression.cs`：4K 物理 SubViewport 与实际鼠标点击，以及缩回 720p 的相机焦点。

视觉验收需使用原生渲染器检查 3840 × 2160 全屏与 1280 × 720 窗口。Headless 断言不证明 shader 的像素效果。

## 面向呈现与选择

当前人物的四向贴图、逐段移动转向、脚边结束面向选择器，以及真实状态和悬停预览边界见 [战斗面向](../battle/facing.md)。`BattleBoardUnitSnapshot.Facing` 驱动静止表现；`BattleHudCommandDockSnapshot.ChoosingFacing` 驱动确认界面。

## 旋风斩与逐格路径攻击

`BattlePathSweepPresentationRules` 从 typed `Charge + PathStepAoe`、`ResolveAsWeaponAttack` 和近战武器选择 `MeleeWhirl`，不按技能 ID 分派。`BattleChargeResolver` 的原有费用、移动、命中、伤害和状态规则仍同步完成；新增捕获器只在这些实际执行点收集演出事实。

`BattlePathSweepPresentationCapture` 预留一个公共动作位置，在栈内借用单位，发布脱离 runtime 的 `BattlePathSweepPresentation`。每步保存开始、推挤完成、进格、AOE 前、AOE 后、整步结束的参与者快照，以及正式候选 / 允许格和地格高度。`Moved` 与 `AttackExecuted` 独立：进格后地形接触阻止移动时没有该格 AOE；普通陷阱则保留已经执行的该格 AOE。逐目标结果保存真实命中、暴击、HP 伤害、护盾吸收及免疫。已移除参与者的快照保留并标为不存活。

范围从完整施术者占地合并；每步按单位去重，跨步保留再次攻击。路径收尾才产生的累计命中状态单独保存为 `AppliedStatuses`。同步内部动作由 `BattleEventBatch` 的公共嵌套聚合作用域收拢，所有真实日志、dirty 标记和结算保持原样；参与者阶段快照包含这些反应，不在队尾重播内部攻击。

`BattlePathSweepPresentation` 沿 `BattlePresentationDelta` 进入已有 panel 门控，`BattleBoardController.ActionPresentation` 按事实类型分派 `BattlePathSweepPresentationPlayer`。事件游标依次消费开始、推挤结束和接触；大帧跨过多步也逐个消费。每步进格用相邻真实位置和高度插值，结果文字和 HP 到接触时更新，取消直接恢复真实最终格位、正式方向与站姿。表现层不持有 `BattleState`，不搜索目标、不调用攻击、不使用战斗随机数，也不推进 TU。

`BattlePathSweepVisualProfile` 定义 0.14 秒起手、每步 0.18 秒推进、0.18 秒收势和 0.20 秒文字尾留；确有前置位移时插入 0.10 秒推挤。正常三格为 1.06 秒，身体一圈 0.36 秒，圈数不代表攻击次数。零进格受阻采用短动作，不增加攻击圈。

七种已登记外观使用独立八相位回旋图集，起手 / 收势使用同外观四向攻击帧，未知回旋外观保持自己的站姿。`BattleBoardController.WhirlArt` 按脚点对齐并保持整组相位固定尺度。正式防御朝向、锁向和血条保持独立，人物 Sprite / token 不做屏幕平面旋转。完整资源登记和生成流程见 [旋风斩素材](../../content/ui/battle_whirlwind_art.md)。

银白与青蓝刀弧由 32 个 `BattleWhirlwindEffect` 片段组成，按冻结格高和世界深度分别排序；刀光高度由人物身体校准，起始角与相位方向一致，被屏障裁剪的格不绘制对应片段。装饰弧不声明地面攻击范围。命中闪光沿用 `BattleRepeatAttackEffect`，数字沿用 `BattleDamageCaption`；同一步多目标实体 / 护盾音分别限一次。临时节点和声音由播放器幂等释放；共享帧缓存随 board 清理。

验证入口：`tests/battle_runtime/skills/run_whirlwind_presentation_facts_regression.cs` 覆盖正式技能命令的 1 / 3 / 6 步四向、空路、护盾、暴击、击杀、跨步去重、大施术者、四击收尾、阻挡、两类陷阱顺序及屏障裁剪；`tests/world_map/runtime/run_whirlwind_presentation_regression.cs` 覆盖正式世界场景、proxy / delta / player 链、延迟 HP、插值、外观、锁向、取消、跳帧、相机与节点清理。`MAGIC_WHIRL_CAPTURE_DIR` 保存原生截图，`MAGIC_WHIRL_CAPTURE_FRAMES=1` 保存 720p 三格演出的 50 fps 逐帧画面。该入口使用受控战斗前置，不等同完整应用 E2E。当前结果见 [验证记录](../../reviews/whirlwind_animation_2026-09-20.md)。

巨剑装备的默认外观由 `BattleBoardSnapshotBuilder.ResolveUnitSpriteAssetId` 选择：队员未指定固定外观且当前武器类型为 `greatsword` 时使用 `battle.unit.player.greatsword_warrior`。四向站姿、普通动作和回旋相位均指向该角色；普通人形仍为 1×1，占地不会随武器绘图变大。显式外观优先，展示选择不写回 runtime / save。新增素材与测试见 [巨剑战士验证](../../reviews/greatsword_warrior_art_2026-09-20.md)。

## 单发远程、精准射击、钉射与破甲箭

正式精准射击使用 `animation_profile_id: aimed_shot`，钉射使用 `pinning_shot`，破甲箭使用 `armor_piercer`。`BattleRangedShotContentRules` 以定义形状限定立即、单目标、单个武器伤害，可追加一个钉足 / 踉跄 / 破甲状态效果，无技能 ID 特判。`BattleSkillExecutionOrchestrator` 在正式命令支付费用后预留捕获，自动技能入口在局部调用创建捕获；原有命中、消耗、屏障和同步反应继续按正式结算运行。未执行攻击且未发生屏障接触时不伪造射击事实，并保留独立反应动作。

`BattleRangedShotPresentationCapture` 保存施术者 / 目标开始、接触和最终快照，实际攻击方向、命中 / 暴击、HP 伤害、护盾吸收及屏障接触格 / 高度。参与者时间线收拢本动作的同步反应；动画不查运行时单位、不重算命中、不推进 TU。弓与天生武器通过冻结的 `UsesArrow` 区分绘图。

公共模板注册将事实交给 `BattleRangedShotPresentationPlayer`，默认 0.48 秒举弓 / 拉弦 / 停准，飞行时长随投影距离限制在 0.12–0.42 秒，再以 0.44 秒回收动作及结果。`BattleUnitSpriteTexture.ProjectilePoint` 保存四向弓箭手 Contact 帧的弓口坐标，与法术的 `CastPoint` 独立，避免把拉弓图误用为施法图。无弓口素材的外观保留自身人物图；天生武器使用短弹道光迹。

命中时才更新血条并创建公共 `BattleDamageCaption`，真实死亡在接触后淡出；落空沿身体侧面越过，护盾 / 屏障呈现蓝白阻挡反馈。准星、箭矢和短促火花由 `BattleRangedShotEffect` 绘制；音效、临时节点、轻震与材质沿用共享组件。结束 / 取消恢复身体、脚锚、透明度和正式方向，再由宿主投影最终棋盘；动画期间输入与时间门控沿用现有队列。

钉射采用 0.34 秒拉弓、0.85 倍飞行时间、0.68 秒收势。按当前已筛选效果记录 `ControlAttempt`，决定脚部瞄准；按本次 `StatusEffectIds`、接触时目标存活及实际状态记录 `ControlApplied` / `ControlDurationTu`。旧状态不能让落空显示为控制成功。低等级钉足绘制插地箭杆与脚边扣痕；满级踉跄绘制破开的短弧并让身体失衡回稳。公共飘字显示实际状态和剩余 TU。护盾吸收伤害不阻止现有钉射施加状态，画面同时显示两种结果；击倒不显示控制。没有改动技能规则、状态持续时间或存档。

破甲箭采用 0.42 秒拉弓、0.75 倍飞行时间、0.62 秒收势，瞄准身体中央的甲缝。细长金属箭头命中后出现短裂纹与甲片碎屑，满级增加碎屑与裂开幅度。`ArmorBreakAttempt` 决定瞄准与箭头，`ArmorBreakAtImpact` 冻结本次实际生效的 AC 减值与持续 TU，护盾吸收伤害时仍按真实状态反馈；落空、屏障和死亡不伪造破甲。减值复用 `BattleHitResolver.GetArmorBreakPenalty` 的既有正式命中口径，UI 不读取状态或自行计算 AC。飘字显示 `破甲 AC −2/−4` 和实际持续时间；金属接触复用已登记的弓箭阻挡音效。

`run_aimed_shot_presentation_regression.cs` 共用正式 world / proxy / command / panel 场景验证三种射击的四向、1 / 3 / 5 格、高差、命中、落空、暴击、护盾、击倒、屏障、锁向、取消、拒绝命令和资源清理，并验证精准射击的天生武器、钉射等级 0 / 3 / 5、破甲箭各成长档及已有状态时落空和刷新。`MAGIC_RANGED_SHOT_CAPTURE_DIR` 保存原生画面，`MAGIC_RANGED_SHOT_CAPTURE_SEQUENCE=1` 保存 50 fps 阶段序列；`MAGIC_RANGED_SHOT_CAPTURE_PROFILE=armor_piercer` 限定破甲箭截图和普通 / 满级序列，省略时录制钉射序列并截图全部动作。录制过滤不跳过其他动作的行为验证。这是受控正式渲染场景，不是自然游戏流程 E2E。制作工具的参数、定位和结果切换由动画预览回归保护。
